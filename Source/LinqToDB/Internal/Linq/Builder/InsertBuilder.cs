using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq;

namespace LinqToDB.Internal.Linq.Builder
{
	[BuildsMethodCall(
		nameof(LinqExtensions.Insert), 
		nameof(LinqExtensions.InsertWithIdentity), 
		nameof(LinqExtensions.InsertWithOutput), 
		nameof(LinqExtensions.InsertWithOutputInto),
		nameof(LinqExtensions.InsertWithOutputQuery),
		nameof(LinqExtensions.DataModificationSource))]
	sealed class InsertBuilder : MethodCallBuilder
	{
		#region InsertBuilder

		public static bool CanBuildMethod(MethodCallExpression call)
			=> call.IsQueryable && !EntityInsertBuilder.IsEntityInsertShape(call);

		static void ExtractSequence(ref IBuildContext sequence, out InsertContext insertContext)
		{
			if (sequence is InsertContext ic)
			{
				insertContext = ic;
				sequence      = insertContext.QuerySequence;
			}
			else
			{
				insertContext = new InsertContext(sequence, InsertContext.InsertTypeEnum.Insert,
					new SqlInsertStatement(sequence.SelectQuery), outputExpression: null);
			}
		}

		static BuildSequenceResult TryBuildSequenceWithFilter(ExpressionBuilder builder, BuildInfo localBuildInfo, bool shouldDisableFilter)
		{
			if (shouldDisableFilter)
				builder.PushDisabledQueryFilters([]);

			var buildResult = builder.TryBuildSequence(localBuildInfo);

			if (shouldDisableFilter)
				builder.PopDisabledFilter();

			return buildResult;
		}
		protected override BuildSequenceResult BuildMethodCall(ExpressionBuilder builder, MethodCallExpression methodCall, BuildInfo buildInfo)
		{
			// Registered before the source is built, so that it is built once: for the CTE body, not for the reference.
			if (string.Equals(methodCall.Method.Name, nameof(LinqExtensions.InsertWithOutputQuery), StringComparison.Ordinal))
				return BuildDataModificationReference(builder, methodCall, buildInfo);

			if (string.Equals(methodCall.Method.Name, nameof(LinqExtensions.DataModificationSource), StringComparison.Ordinal))
				methodCall = (MethodCallExpression)methodCall.Arguments[0];

			var shouldDisableFilters = typeof(ITable<>).IsSameOrParentOf(methodCall.Method.GetParameters()[0].ParameterType);
			var buildResult          = TryBuildSequenceWithFilter(builder, new BuildInfo(buildInfo, methodCall.Arguments[0]), shouldDisableFilters);

			if (buildResult.BuildContext == null)
				return buildResult;

			var sequence = buildResult.BuildContext;

			ExtractSequence(ref sequence, out var insertContext);

			var insertStatement = insertContext.InsertStatement;

			var insertType = methodCall.Method.Name switch
			{
				nameof(LinqExtensions.Insert)                => InsertContext.InsertTypeEnum.Insert,
				nameof(LinqExtensions.InsertWithIdentity)    => InsertContext.InsertTypeEnum.InsertWithIdentity,
				nameof(LinqExtensions.InsertWithOutput)      => InsertContext.InsertTypeEnum.InsertOutput,
				nameof(LinqExtensions.InsertWithOutputInto)  => InsertContext.InsertTypeEnum.InsertOutputInto,
				nameof(LinqExtensions.InsertWithOutputQuery) => InsertContext.InsertTypeEnum.InsertOutputQuery,
				_ => InsertContext.InsertTypeEnum.Insert,
			};

			insertContext.InsertType = insertType;

			static LambdaExpression BuildDefaultOutputExpression(Type outputType)
			{
				var param = Expression.Parameter(outputType);
				return Expression.Lambda(param, param);
			}

			LambdaExpression? outputExpression = null;

			if (methodCall.Arguments.Count > 0)
			{
				var argument         = methodCall.Arguments[0];
				var genericArguments = methodCall.Method.GetGenericArguments();

				if (typeof(IValueInsertable<>).IsSameOrParentOf(argument.Type) ||
					typeof(ISelectInsertable<,>).IsSameOrParentOf(argument.Type))
				{
					// static int Insert<T>              (this IValueInsertable<T> source)
					// static int Insert<TSource,TTarget>(this ISelectInsertable<TSource,TTarget> source)
					//

					insertContext.Into ??= sequence;

					if (insertContext.SetExpressions.Count == 0 && !insertContext.RequiresSetters)
					{
						var sourceRef = new ContextRefExpression(genericArguments[0], sequence);
						var targetRef = new ContextRefExpression(genericArguments.Skip(1).FirstOrDefault() ?? sourceRef.Type,
								insertContext.Into);

						var sqlExpr = builder.BuildSqlExpression(sequence, sourceRef);

						UpdateBuilder.ParseSetter(builder, targetRef, sourceRef, sqlExpr, insertContext.SetExpressions);
					}
				}
				else if (methodCall.Arguments.Count > 1                  &&
					typeof(IQueryable<>).IsSameOrParentOf(argument.Type) &&
					typeof(ITable<>).IsSameOrParentOf(methodCall.Arguments[1].Type))
				{
					// static int Insert<TSource,TTarget>(this IQueryable<TSource> source, Table<TTarget> target, Expression<Func<TSource,TTarget>> setter)
					//

					var intoResult = TryBuildSequenceWithFilter(builder, new BuildInfo(buildInfo, methodCall.Arguments[1], new SelectQuery()), true);
					if (intoResult.BuildContext == null)
						return intoResult;
					var into = intoResult.BuildContext;

					var tableContext = SequenceHelper.GetTableOrCteContext(builder, new ContextRefExpression(into.ElementType, into));

					if (tableContext == null)
						throw new LinqToDBException("Invalid Into table");

					into = tableContext;

					insertContext.Into = into;

					var setter     = methodCall.GetArgumentByName("setter")!.UnwrapLambda();
					var setterExpr = SequenceHelper.PrepareBody(setter, sequence);

					var targetType = genericArguments[1];
					var contextRef = new ContextRefExpression(targetType, into);
					var sourceRef  = SequenceHelper.CreateRef(sequence);

					UpdateBuilder.ParseSetter(builder, contextRef, sourceRef, setterExpr, insertContext.SetExpressions);
				}
				else if (typeof(ITable<>).IsSameOrParentOf(argument.Type))
				{
					// static int Insert<T>(this Table<T> target, Expression<Func<T>> setter)
					// static TTarget InsertWithOutput<TTarget>(this ITable<TTarget> target, Expression<Func<TTarget>> setter)
					// static TTarget InsertWithOutput<TTarget>(this ITable<TTarget> target, Expression<Func<TTarget>> setter, Expression<Func<TTarget,TOutput>> outputExpression)
					//

					var argIndex   = 1;
					var arg        = methodCall.Arguments[argIndex].Unwrap();
					var targetType = genericArguments[0];

					insertContext.Into = sequence;

					var tableContext = SequenceHelper.GetTableContext(sequence);
					if (tableContext == null)
						throw new InvalidOperationException("Table context not found.");

					var intoContextRef = new ContextRefExpression(targetType, insertContext.Into);

					var setterExpr = arg switch
					{
						LambdaExpression { Parameters.Count: > 0 } lambda =>
							throw new NotSupportedException(),

						LambdaExpression lambda =>
							lambda.Body,

						_ =>
							builder.BuildFullEntityExpression(sequence.MappingSchema, arg, targetType, ProjectFlags.SQL, EntityConstructorBase.FullEntityPurpose.Insert),
					};

					var sourceSequence = new SelectContext(
						builder.GetTranslationModifier(),
						buildInfo.Parent,
						builder,
						innerContext: null,
						setterExpr,
						new SelectQuery(), buildInfo.IsSubQuery);

					var sourceRef = new ContextRefExpression(sourceSequence.ElementType, sourceSequence);

					var redirectedExpression = builder.BuildSqlExpression(
						sourceSequence, sourceRef
					);

					insertContext.QuerySequence = sourceSequence;
					insertContext.InsertStatement.SelectQuery = sourceSequence.SelectQuery;

					UpdateBuilder.ParseSetter(builder,
						intoContextRef,
						sourceRef,
						redirectedExpression,
						insertContext.SetExpressions);
				}

				if (insertType is InsertContext.InsertTypeEnum.InsertOutput or InsertContext.InsertTypeEnum.InsertOutputInto)
				{
					outputExpression =
						methodCall.GetArgumentByName("outputExpression")?.UnwrapLambda()
						?? BuildDefaultOutputExpression(genericArguments[^1]);

					insertStatement.Output = new SqlOutputClause();
					insertContext.OutputExpression = outputExpression;

					SqlTable? insertedTable = null;

					if (insertContext.Into != null)
					{
						insertedTable = SequenceHelper.GetTableContext(insertContext.Into)?.SqlTable;
					}

					if (insertedTable == null)
						throw new InvalidOperationException("Cannot find target table for INSERT statement");

					var outputTableContext = new TableBuilder.TableContext(builder.GetTranslationModifier(), builder, sequence.MappingSchema, new SelectQuery(), insertedTable, false);
					var outputAnchor       = new AnchorContext(buildInfo.Parent, outputTableContext, SqlAnchor.AnchorKindEnum.Inserted);
					insertContext.OutputContext = outputAnchor;

					if (insertType is InsertContext.InsertTypeEnum.InsertOutputInto)
					{
						var outputTable = methodCall.GetArgumentByName("outputTable")!;

						var destinationResult = TryBuildSequenceWithFilter(builder, new BuildInfo(buildInfo, outputTable, new SelectQuery()), true);
						if (destinationResult.BuildContext == null)
							return destinationResult;
						var destination = destinationResult.BuildContext;

						var destinationRef = new ContextRefExpression(outputExpression.Body.Type, destination);
						var sourceRef      = SequenceHelper.CreateRef(sequence);

						var outputExpr   = SequenceHelper.PrepareBody(outputExpression, outputAnchor);

						insertStatement.Output.OutputTable = ((TableBuilder.TableContext)destination).SqlTable;

						var outputSetters = new List<UpdateBuilder.SetExpressionEnvelope>();
						UpdateBuilder.ParseSetter(builder, destinationRef, sourceRef, outputExpr, outputSetters);

						UpdateBuilder.InitializeSetExpressions(builder, outputAnchor, outputAnchor,
							outputSetters, insertStatement.Output.OutputItems, false);
					}
				}
			}

			if (insertContext.RequiresSetters && insertContext.SetExpressions.Count == 0)
				throw new LinqToDBException("Insert query has no setters defined.");

			insertContext.LastBuildInfo = buildInfo;
			insertContext.FinalizeSetters();

			insertStatement.Insert.WithIdentity = insertType is InsertContext.InsertTypeEnum.InsertWithIdentity;

			if (insertType is InsertContext.InsertTypeEnum.InsertOutputQuery)
			{
				var insertedTable = (insertContext.Into == null ? null : SequenceHelper.GetTableContext(insertContext.Into)?.SqlTable)
					?? throw new InvalidOperationException("Cannot find target table for INSERT statement");

				// The output rows of the insert, built as the body of the CTE that DataModificationReference registered.
				var table        = new SqlDataModificationTable(insertedTable, insertStatement, LinqExtensions.GetDataModificationIdentity(methodCall));
				var tableContext = new TableBuilder.TableContext(builder.GetTranslationModifier(), builder, sequence.MappingSchema, new SelectQuery(), table, false);

				return BuildSequenceResult.FromContext(tableContext);
			}

			return BuildSequenceResult.FromContext(insertContext);
		}

		static readonly MethodInfo _dataModificationSourceMethod =
			typeof(LinqExtensions).GetMethod(nameof(LinqExtensions.DataModificationSource), BindingFlags.Static | BindingFlags.NonPublic)!;

		/// <summary>
		/// A reference to the output of an <c>InsertWithOutputQuery</c> call: an ordinary CTE, registered once per call
		/// identity, whose body is built from <c>DataModificationSource(call)</c>.
		/// </summary>
		static BuildSequenceResult BuildDataModificationReference(ExpressionBuilder builder, MethodCallExpression methodCall, BuildInfo buildInfo)
		{
			if (!builder.DataContext.SqlProviderFlags.IsInsertOutputQuerySupported)
				throw new LinqToDBException(ErrorHelper.Error_OutputQuery_NotSupported);

			var call        = builder.IdentifyDataModificationCall(methodCall);
			var elementType = call.Method.GetGenericArguments()[^1];
			var cteContext  = builder.FindRegisteredCteContext(call);

			if (cteContext == null)
			{
				var cteClause = new CteClause(null, elementType, true, null);

				cteContext = new CteContext(builder.GetTranslationModifier(), builder, null, cteClause, null!)
				{
					CteExpression = Expression.Call(_dataModificationSourceMethod.MakeGenericMethod(elementType), call),
				};

				builder.RegisterCteContext(cteContext, call);
				builder.RegisterDataModificationCte(LinqExtensions.GetDataModificationIdentity(call)!, cteContext);
			}

			return BuildSequenceResult.FromContext(new CteTableContext(cteContext.TranslationModifier, builder, buildInfo.Parent, elementType, buildInfo.SelectQuery, cteContext));
		}

		#endregion

		#region InsertContext

		public sealed class InsertContext : PassThroughContext
		{
			public SqlInsertStatement InsertStatement { get; }

			public enum InsertTypeEnum
			{
				Insert,
				InsertWithIdentity,
				InsertOutput,
				InsertOutputInto,
				InsertOutputQuery,
			}

			public InsertContext(IBuildContext querySequence, InsertTypeEnum insertType, SqlInsertStatement insertStatement, LambdaExpression? outputExpression)
				: base(querySequence, querySequence.SelectQuery)
			{
				QuerySequence    = querySequence;
				InsertType       = insertType;
				InsertStatement  = insertStatement;
				OutputExpression = outputExpression;
			}

			public InsertTypeEnum InsertType { get; set; }

			public List<UpdateBuilder.SetExpressionEnvelope> SetExpressions { get; } = new ();

			public IBuildContext     QuerySequence    { get; set; }
			public IBuildContext?    Into             { get; set; }
			public BuildInfo?        LastBuildInfo    { get; set; }
			public LambdaExpression? OutputExpression { get; set; }
			public IBuildContext?    OutputContext    { get; set; }
			public bool              RequiresSetters  { get; set; }

			public override Expression MakeExpression(Expression path, ProjectFlags flags)
			{
				if (SequenceHelper.IsSameContext(path, this) && flags.HasFlag(ProjectFlags.Expression))
				{
					FinalizeSetters();

					if (InsertType == InsertTypeEnum.InsertOutput)
					{
						if (OutputExpression == null || OutputContext == null || LastBuildInfo == null)
							throw new InvalidOperationException();

						var outputSelectQuery = OutputContext.SelectQuery;

						IBuildContext selectContext = OutputContext is AnchorContext 
							? new SelectContext(Parent, OutputExpression, false, OutputContext)
							: new AnchorContext(Parent, new SelectContext(Parent, OutputExpression, false, OutputContext), SqlAnchor.AnchorKindEnum.Inserted);

						var outputRef = new ContextRefExpression(path.Type, selectContext);
						var sourceRef = SequenceHelper.CreateRef(QuerySequence);

						var outputExpressions = new List<UpdateBuilder.SetExpressionEnvelope>();

						var sqlExpr = Builder.BuildSqlExpression(selectContext, outputRef);
						sqlExpr = SequenceHelper.CorrectSelectQuery(sqlExpr, outputSelectQuery);

						if (sqlExpr is SqlPlaceholderExpression)
							outputExpressions.Add(new UpdateBuilder.SetExpressionEnvelope(sqlExpr, sqlExpr, false));
						else
							UpdateBuilder.ParseSetter(Builder, outputRef, sourceRef, sqlExpr, outputExpressions);

						var setItems = new List<SqlSetExpression>();
						UpdateBuilder.InitializeSetExpressions(Builder, selectContext, selectContext, outputExpressions, setItems, false);

						InsertStatement.Output!.OutputColumns = setItems.Select(c => c.Expression!).ToList();

						return sqlExpr;

					}

					return Expression.Default(path.Type);
				}

				return base.MakeExpression(path, flags);
			}

			public void FinalizeSetters()
			{
				var insert = InsertStatement.Insert;

				if (insert.Items.Count > 0 || LastBuildInfo == null)
					return;

				if (Into == null)
				{
					throw new LinqToDBException("Insert query has no defined target table.");
				}

				var tableContext = SequenceHelper.GetTableContext(Into);

				insert.Into = tableContext?.SqlTable;

				if (tableContext == null || insert.Into == null)
					throw new LinqToDBException("Insert query has no setters defined.");

				SetExpressions.RemoveDuplicatesFromTail((s1, s2) =>
					ExpressionEqualityComparer.Instance.Equals(s1.FieldExpression, s2.FieldExpression));

				UpdateBuilder.InitializeSetExpressions(Builder, tableContext, QuerySequence, SetExpressions, insert.Items, true);

				var q = insert.Into.IdentityFields
					.Except(insert.Items.Select(e => e.Column).OfType<SqlField>());

				ISqlExpression? expr = null;
				foreach (var field in q)
				{
					expr ??= Builder.DataContext.CreateSqlBuilder().GetIdentityExpression(insert.Into);

					if (expr != null)
					{
						var identitySet = new SqlSetExpression(field, expr);
						insert.Items.Insert(0, identitySet);

						QuerySequence.SelectQuery.Select.Columns.Insert(0, new SqlColumn(QuerySequence.SelectQuery, identitySet.Expression!));
					}
				}

			}

			public override void SetRunQuery<T>(Query<T> query, Expression expr)
			{
				switch (InsertType)
				{
					case InsertTypeEnum.Insert:
					{
						QueryRunner.SetNonQueryQuery(query);
						break;
					}
					case InsertTypeEnum.InsertWithIdentity:
					{
						QueryRunner.SetScalarQuery(query);
						break;
					}
					case InsertTypeEnum.InsertOutput:
					{
						var mapper = Builder.BuildMapper<T>(SelectQuery, expr);
						QueryRunner.SetRunQuery(query, mapper);
						break;
					}
					case InsertTypeEnum.InsertOutputInto:
					{
						QueryRunner.SetNonQueryQuery(query);
						break;
					}
					default:
						throw new InvalidOperationException($"Unexpected insert type: {InsertType}");
				}
			}

			public override SqlStatement GetResultStatement()
			{
				return InsertStatement;
			}

			public override IBuildContext Clone(CloningContext context)
			{
				return new InsertContext(context.CloneContext(QuerySequence), InsertType, context.CloneElement(InsertStatement), context.CloneExpression(OutputExpression));
			}
		}

		#endregion

		#region Into

		[BuildsMethodCall("Into")]
		internal sealed class Into : MethodCallBuilder
		{
			public static bool CanBuildMethod(MethodCallExpression call)
				=> call.IsQueryable;

			protected override BuildSequenceResult BuildMethodCall(ExpressionBuilder builder,
				MethodCallExpression                                                 methodCall, BuildInfo buildInfo)
			{
				var source = methodCall.Arguments[0].Unwrap();
				var into   = methodCall.Arguments[1].Unwrap();

				IBuildContext      sequence;
				IBuildContext      destinationSequence;
				SqlInsertStatement insertStatement;
				InsertContext      insertContext;

				// static IValueInsertable<T> Into<T>(this IDataContext dataContext, Table<T> target)
				//
				if (source.IsNullValue || typeof(IDataContext).IsSameOrParentOf(source.Type))
				{
					var buildResult = TryBuildSequenceWithFilter(builder, new BuildInfo((IBuildContext?)null, into, new SelectQuery()), true);
					if (buildResult.BuildContext == null)
						return buildResult;

					sequence            = buildResult.BuildContext;
					destinationSequence = sequence;
				}
				// static ISelectInsertable<TSource,TTarget> Into<TSource,TTarget>(this IQueryable<TSource> source, Table<TTarget> target)
				//
				else
				{
					sequence = builder.BuildSequence(new BuildInfo(buildInfo, source));

					var buildResult = TryBuildSequenceWithFilter(builder, new BuildInfo((IBuildContext?)null, into, new SelectQuery()), true);
					if (buildResult.BuildContext == null)
						return buildResult;
					destinationSequence = buildResult.BuildContext;
				}

				insertStatement = new SqlInsertStatement(sequence.SelectQuery);
				insertContext = new InsertContext(sequence, InsertContext.InsertTypeEnum.Insert, insertStatement, outputExpression: null)
				{
					Into = destinationSequence,
					LastBuildInfo = buildInfo,
				};

				return BuildSequenceResult.FromContext(insertContext);
			}
		}

		#endregion

		#region Value

		[BuildsMethodCall("Value")]
		internal sealed class Value : MethodCallBuilder
		{
			public static bool CanBuildMethod(MethodCallExpression call)
				=> call.IsQueryable;

			protected override BuildSequenceResult BuildMethodCall(ExpressionBuilder builder,
				MethodCallExpression                                                 methodCall, BuildInfo buildInfo)
			{
				var buildResult = TryBuildSequenceWithFilter(builder, new BuildInfo(buildInfo, methodCall.Arguments[0]), true);
				if (buildResult.BuildContext == null)
					return buildResult;

				var sequence = buildResult.BuildContext;
				var extract  = methodCall.Arguments[1].UnwrapLambda();
				var update   = methodCall.Arguments[2].Unwrap();

				ExtractSequence(ref sequence, out var insertContext);

				insertContext.Into ??= sequence;

				if (ReferenceEquals(insertContext.Into, sequence))
				{
					// there is no source: a sub-query in a value must not join to the target, which would insert a row per target row
					sequence = new SelectContext(buildInfo.Parent, SequenceHelper.CreateRef(sequence), sequence, new SelectQuery(), buildInfo.IsSubQuery);

					insertContext.QuerySequence               = sequence;
					insertContext.InsertStatement.SelectQuery = sequence.SelectQuery;
				}

				var tableType  = methodCall.Method.GetGenericArguments()[1];
				var contextRef = new ContextRefExpression(tableType, insertContext.Into);

				var extractExp = SequenceHelper.PrepareBody(extract, insertContext.Into);
				var updateExpr = update;

				var forceParameters = true;
				if (updateExpr is LambdaExpression updateLambda)
				{
					updateExpr      = SequenceHelper.PrepareBody(updateLambda, sequence);
					forceParameters = false;
				}

				UpdateBuilder.ParseSet(contextRef, sequence, extractExp, updateExpr, insertContext.SetExpressions, forceParameters);
				insertContext.LastBuildInfo = buildInfo;

				return BuildSequenceResult.FromContext(insertContext);
			}
		}

		#endregion
	}
}
