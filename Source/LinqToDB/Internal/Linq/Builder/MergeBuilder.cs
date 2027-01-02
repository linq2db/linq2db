using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB.Expressions;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.SqlQuery;

using static LinqToDB.Internal.Reflection.Methods.LinqToDB.Merge;

namespace LinqToDB.Internal.Linq.Builder
{
	[BuildsMethodCall(
		nameof(LinqExtensions.Merge), 
		nameof(LinqExtensions.MergeWithOutput), 
		nameof(LinqExtensions.MergeWithOutputInto))]
	internal sealed partial class MergeBuilder : MethodCallBuilder
	{
		static readonly MethodInfo[] _supportedMethods =
		{
			ExecuteMergeMethodInfo,
			MergeWithOutput,
			MergeWithOutputSource,
			MergeWithOutputInto,
			MergeWithOutputIntoSource,
		};

		public static bool CanBuildMethod(MethodCallExpression call)
			=> call.IsSameGenericMethod(_supportedMethods);

		enum MergeKind
		{
			Merge,
			MergeWithOutput,
			MergeWithOutputSource,
			MergeWithOutputInto,
			MergeWithOutputIntoSource,
		}

		protected override BuildSequenceResult BuildMethodCall(ExpressionBuilder builder, MethodCallExpression methodCall, BuildInfo buildInfo)
		{
			var mergeContext = (MergeContext)builder.BuildSequence(new BuildInfo(buildInfo, methodCall.Arguments[0]));

			var kind =
				methodCall.IsSameGenericMethod(MergeWithOutput)           ? MergeKind.MergeWithOutput :
				methodCall.IsSameGenericMethod(MergeWithOutputSource)     ? MergeKind.MergeWithOutputSource :
				methodCall.IsSameGenericMethod(MergeWithOutputInto)       ? MergeKind.MergeWithOutputInto :
				methodCall.IsSameGenericMethod(MergeWithOutputIntoSource) ? MergeKind.MergeWithOutputIntoSource :
				                                                            MergeKind.Merge;

			mergeContext.Kind = kind;

			if (kind != MergeKind.Merge)
			{
				var actionField   = SqlField.FakeField(new DbDataType(typeof(string)), PseudoFunctions.MERGE_ACTION);

				var (deletedContext, insertedContext) = UpdateBuilder.CreateDeletedInsertedContexts(builder, mergeContext.TargetContext, out var outputContext);

				mergeContext.Merge.Output = new SqlOutputClause();

				mergeContext.OutputContext = outputContext;

				var selectQuery        = outputContext.SelectQuery;
				var actionFieldContext = new SingleExpressionContext(builder.GetTranslationModifier(), builder, actionField, selectQuery);

				IBuildContext? sourceTableContext = null;

				if (kind is MergeKind.MergeWithOutputSource or MergeKind.MergeWithOutputIntoSource)
					sourceTableContext = mergeContext.SourceContext;

				if (kind is MergeKind.MergeWithOutput or MergeKind.MergeWithOutputSource)
				{
					var outputLambda = methodCall.Arguments[1].UnwrapLambda();
					var outputExpression = SequenceHelper.PrepareBody(outputLambda, actionFieldContext, deletedContext, insertedContext);

					// source
					if (outputLambda.Parameters.Count > 3)
					{
						outputExpression = outputExpression.Replace(outputLambda.Parameters[3],
							mergeContext.SourceContext.SourcePropAccess);
					}

					mergeContext.OutputExpression = outputExpression;
				}
				else
				{
					var outputLambda = methodCall.Arguments[2].UnwrapLambda();
					var outputExpression = SequenceHelper.PrepareBody(outputLambda, actionFieldContext, deletedContext, insertedContext);
					// source
					if (outputLambda.Parameters.Count > 3)
					{
						outputExpression = outputExpression.Replace(outputLambda.Parameters[3],
							mergeContext.SourceContext.SourcePropAccess);
					}

					var outputTable = methodCall.Arguments[1];
					var destination = builder.BuildSequence(new BuildInfo(buildInfo, outputTable, new SelectQuery()));
					var destinationRef = new ContextRefExpression(methodCall.Method.GetGenericArguments()[2], destination);

					var outputSetters = new List<UpdateBuilder.SetExpressionEnvelope>();
					UpdateBuilder.ParseSetter(builder, destinationRef, destinationRef, outputExpression, outputSetters);
					UpdateBuilder.InitializeSetExpressions(builder, mergeContext.SourceContext,
						mergeContext.TargetContext, outputSetters, mergeContext.Merge.Output.OutputItems, createColumns : false);

					mergeContext.Merge.Output.OutputTable = ((TableBuilder.TableContext)destination).SqlTable;
					mergeContext.OutputExpression = outputExpression;
				}
			}

			return BuildSequenceResult.FromContext(mergeContext);
		}

		/// <summary>
		/// Builds the merge target. Only the target table loses its query filter: tables read through its associations keep theirs.
		/// </summary>
		static IBuildContext BuildTarget(ExpressionBuilder builder, BuildInfo targetInfo)
		{
			builder.PushDisableFiltersForExpression(GetTableExpression(targetInfo.Expression));
			var target = builder.BuildSequence(targetInfo);
			builder.PopDisableFiltersForExpression();

			return target;

			// Finds the table under its options, hints and tags. The body of a CTE is built later, so its tables stay filtered.
			static Expression GetTableExpression(Expression expression)
			{
				while (expression is MethodCallExpression { Arguments.Count: > 0 } call && typeof(IQueryable).IsAssignableFrom(call.Arguments[0].Type))
				{
					expression = call.Arguments[0];
				}

				return expression;
			}
		}

		public static void BuildMatchCondition(ExpressionBuilder builder, Expression condition, TableLikeQueryContext source,
			SqlSearchCondition searchCondition)
		{
			BuildMatchCondition(builder, condition, null, null, source, searchCondition);
		}

		public static void BuildMatchCondition(ExpressionBuilder builder, Expression targetKeySelector, Expression sourceKeySelector, TableLikeQueryContext source,
			SqlSearchCondition searchCondition)
		{
			BuildMatchCondition(builder, null, targetKeySelector, sourceKeySelector, source, searchCondition);
		}

		static void BuildMatchCondition(ExpressionBuilder builder, Expression? condition, Expression? targetKeySelector, Expression? sourceKeySelector, TableLikeQueryContext source, SqlSearchCondition searchCondition)
		{
			if (condition == null)
			{
				if (targetKeySelector == null || sourceKeySelector == null)
					throw new InvalidOperationException();

				if (!source.IsTargetAssociation(targetKeySelector))
				{
					var compareSearchCondition = builder.GenerateComparison(source.SourceContextRef.BuildContext, targetKeySelector, sourceKeySelector, BuildPurpose.Sql);
					searchCondition.Predicates.AddRange(compareSearchCondition.Predicates);
				}
				else
				{
					var cloningContext      = new CloningContext();
					var targetContext       = source.TargetContextRef.BuildContext;
					var clonedTargetContext = cloningContext.CloneContext(targetContext);
					var clonedContextRef    = source.TargetContextRef.WithContext(clonedTargetContext);

					var correctedTargetKeySelector = targetKeySelector.Replace(source.TargetPropAccess, clonedContextRef);

					var compareSearchCondition = builder.GenerateComparison(clonedTargetContext, correctedTargetKeySelector, sourceKeySelector, BuildPurpose.Sql);

					var selectQuery = clonedTargetContext.SelectQuery;

					selectQuery.Where.SearchCondition.Predicates.AddRange(compareSearchCondition.Predicates);

					var targetTable = GetTargetTable(targetContext);
					if (targetTable == null)
						throw new NotImplementedException("Currently, only CTEs are supported as the target of a merge. You can fix by calling .AsCte() before calling .Merge()");

					var clonedTargetTable = GetTargetTable(clonedTargetContext);

					if (clonedTargetTable == null)
						throw new InvalidOperationException();

					var cleanQuery = ReplaceSourceInQuery(selectQuery, clonedTargetTable, targetTable);

					searchCondition.AddExists(cleanQuery);
				}
			}
			else if (!source.IsTargetAssociation(condition))
			{
				builder.BuildSearchCondition(source.SourceContextRef.BuildContext, condition, searchCondition);
			}
			else
			{
				var cloningContext      = new CloningContext();
				var targetContext       = source.TargetContextRef.BuildContext;
				var clonedTargetContext = cloningContext.CloneContext(targetContext);
				var clonedContextRef    = source.TargetContextRef.WithContext(clonedTargetContext);

				var correctedCondition = condition.Replace(source.TargetPropAccess, clonedContextRef);

				builder.BuildSearchCondition(clonedTargetContext, correctedCondition,
					clonedTargetContext.SelectQuery.Where.EnsureConjunction());

				var targetTable = GetTargetTable(targetContext);
				if (targetTable == null)
					throw new NotImplementedException("Currently, only CTEs are supported as the target of a merge. You can fix by calling .AsCte() before calling .Merge()");

				var clonedTargetTable = GetTargetTable(clonedTargetContext);

				if (clonedTargetTable == null)
					throw new InvalidOperationException();

				var cleanQuery = ReplaceSourceInQuery(clonedTargetContext.SelectQuery, clonedTargetTable, targetTable);

				searchCondition.AddExists(cleanQuery);
			}
		}

		public static SelectQuery ReplaceSourceInQuery(SelectQuery query, ISqlTableSource toReplace, ISqlTableSource replaceBy)
		{
			var clonedTableSource = query.From.Tables[0];
			while (clonedTableSource.Joins.Count > 0)
			{
				var join = clonedTableSource.Joins[0];
				query.From.Tables.Add(join.Table);
				clonedTableSource.Joins.RemoveAt(0);
			}

			query.From.Tables.RemoveAt(0);

			query = query.Convert((toReplace, replaceBy), allowMutation: true, static (visitor, e) =>
			{
				if (e is SqlField field)
				{
					if (field.Table == visitor.Context.toReplace)
					{
						if (visitor.Context.replaceBy is SqlTable sqlTable)
							return sqlTable.FindFieldByMemberName(field.Name) ?? throw new InvalidOperationException();
					}
				}

				if (e is SqlCteTableField cteField)
				{
					if (cteField.Table == visitor.Context.toReplace && visitor.Context.replaceBy is SqlCteTable cteTable)
					{
						return cteTable.Fields.Find(f => ReferenceEquals(f.CteField, cteField.CteField))
							?? throw new InvalidOperationException();
					}
				}

				return e;
			});

			return query;
		}

		public static ISqlTableSource? GetTargetTable(IBuildContext target)
		{
			var tableContext = SequenceHelper.GetTableOrCteContext(target);
			if (tableContext is CteTableContext cteTableContext)
				return cteTableContext.CteTable;
			return tableContext?.NamedTable;
		}
	}
}
