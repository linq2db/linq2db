using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Reflection;
using LinqToDB.Internal.SqlQuery;

namespace LinqToDB.Internal.Linq.Builder
{
	[BuildsMethodCall("Distinct", nameof(LinqInternalExtensions.SelectDistinct))]
	sealed class DistinctBuilder : MethodCallBuilder
	{
		static readonly MethodInfo[] _supportedMethods = { Methods.Queryable.Distinct, Methods.Enumerable.Distinct, Methods.LinqToDB.SelectDistinct };

		public static bool CanBuildMethod(MethodCallExpression call)
			=> call.IsSameGenericMethod(_supportedMethods);

		protected override BuildSequenceResult BuildMethodCall(ExpressionBuilder builder, MethodCallExpression methodCall, BuildInfo buildInfo)
		{
			var buildResult = builder.TryBuildSequence(new BuildInfo(buildInfo, methodCall.Arguments[0]));
			if (buildResult.BuildContext == null)
				return buildResult;
			var sequence = buildResult.BuildContext;

			var sql      = sequence.SelectQuery;
			if (sql.Select.TakeValue != null || sql.Select.SkipValue != null)
			{
				sequence = new SubQueryContext(sequence);
			}

			var subQueryContext = new SubQueryContext(sequence);

			subQueryContext.SelectQuery.Select.IsDistinct = true;

			var outerSubqueryContext = new SubQueryContext(subQueryContext);

			Expression? projection = null;

			// We do not need all fields for SelectDistinct
			//
			if (methodCall.IsSameGenericMethod(Methods.LinqToDB.SelectDistinct))
			{
				subQueryContext.SelectQuery.Select.OptimizeDistinct = true;
			}
			else
			{
				// create all columns
				var elementType = methodCall.Method.GetGenericArguments()[0];
				var elementRef  = new ContextRefExpression(elementType, subQueryContext);

				// A scalar that translates is its own DISTINCT column. Built as a projection, a comparison such as
				// `x == 1` would stay on the client and leave its operand as the column instead.
				var sqlExpr = builder.MappingSchema.IsScalarType(elementType)
					? builder.BuildSqlExpression(outerSubqueryContext, elementRef)
					: null;

				if (sqlExpr is not SqlPlaceholderExpression)
				{
					sqlExpr = builder.BuildSqlExpression(
						outerSubqueryContext,
						elementRef,
						BuildPurpose.Expression,
						BuildFlags.ForSetProjection
					);

					SequenceHelper.EnsureNoErrors(sqlExpr);

					// DISTINCT over the columns a client-side value reads is not DISTINCT over the value.
					if (FindClientValue(sqlExpr) is { } clientValue)
						return BuildSequenceResult.Error(new SqlErrorExpression(clientValue, null, clientValue.Type, true));

					// An eager-loaded collection is read by its keys, so they are DISTINCT columns too.
					builder.BuildEagerLoadKeys(outerSubqueryContext, sqlExpr);
				}

				projection = builder.UpdateNesting(outerSubqueryContext, sqlExpr);
			}

			// Drop captured OrderBy state entries that don't survive this Distinct projection.
			// Skip the placeholder collection entirely when no OrderBy has been recorded —
			// there's nothing to filter, and the entity-ref build is wasted work.
			var captured = builder.CurrentOrderBy;
			if (captured is { Count: > 0 } && !methodCall.IsSameGenericMethod(Methods.LinqToDB.SelectDistinct))
			{
				// Collect projection placeholders against `sequence` (the Distinct input) so they
				// share a coordinate system with OrderBy bodies — those were captured by
				// OrderByBuilder using PrepareBody on the same sequence, so building them here
				// against `sequence` produces structurally-comparable placeholders.
				var distinctProjection   = builder.BuildSqlExpression(sequence, SequenceHelper.CreateRef(sequence));
				var distinctPlaceholders = ExpressionBuilder.CollectDistinctPlaceholders(distinctProjection, false);

				if (distinctPlaceholders.Count > 0)
				{
					var toDrop = new HashSet<Expression>(Utils.ObjectReferenceEqualityComparer<Expression>.Default);

					foreach (var (expr, _, _) in captured)
					{
						var sqlExpr = builder.BuildSqlExpression(sequence, expr);

						var found = false;
						if (sqlExpr is SqlPlaceholderExpression placeholder)
						{
							foreach (var projected in distinctPlaceholders)
							{
								if (ExpressionEqualityComparer.Instance.Equals(placeholder, projected))
								{
									found = true;
									break;
								}
							}
						}

						if (!found)
							toDrop.Add(expr);
					}

					if (toDrop.Count > 0)
						builder.RemoveOrderByEntries(toDrop.Contains);
				}
			}

			return BuildSequenceResult.FromContext(new DistinctContext(outerSubqueryContext, projection));
		}

		// A row is put together from constructors, columns and eager loads. Anything else is computed on the client.
		static Expression? FindClientValue(Expression expression)
		{
			switch (expression)
			{
				case SqlPlaceholderExpression or SqlEagerLoadExpression or ConstantExpression or DefaultExpression:
					return null;

				case SqlGenericConstructorExpression generic:
				{
					foreach (var assignment in generic.Assignments)
					{
						if (FindClientValue(assignment.Expression) is { } found)
							return found;
					}

					foreach (var parameter in generic.Parameters)
					{
						if (FindClientValue(parameter.Expression) is { } found)
							return found;
					}

					return null;
				}

				case SqlDefaultIfEmptyExpression defaultIfEmpty:
					return FindClientValue(defaultIfEmpty.InnerExpression);

				case SqlAdjustTypeExpression adjustType:
					return FindClientValue(adjustType.Expression);

				case UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } convert:
					return FindClientValue(convert.Operand);

				case ConditionalExpression conditional:
					return FindClientValue(conditional.IfTrue) ?? FindClientValue(conditional.IfFalse);

				case NewExpression newExpression:
					return FindClientValue(newExpression.Arguments);

				case NewArrayExpression { NodeType: ExpressionType.NewArrayInit } newArray:
					return FindClientValue(newArray.Expressions);

				case MemberInitExpression memberInit when memberInit.Bindings.All(b => b is MemberAssignment):
					return FindClientValue(memberInit.NewExpression) ?? FindClientValue(memberInit.Bindings.Select(b => ((MemberAssignment)b).Expression));

				case ListInitExpression listInit:
					return FindClientValue(listInit.NewExpression) ?? FindClientValue(listInit.Initializers.SelectMany(i => i.Arguments));

				default:
					// A value that reads no column is the same for every row.
					return ReadsColumn(expression) ? expression : null;
			}
		}

		static Expression? FindClientValue(IEnumerable<Expression> expressions)
		{
			foreach (var expression in expressions)
			{
				if (FindClientValue(expression) is { } found)
					return found;
			}

			return null;
		}

		static bool ReadsColumn(Expression expression)
		{
			var readsColumn = false;

			expression.Visit(e =>
			{
				if (e is SqlPlaceholderExpression)
					readsColumn = true;

				return !readsColumn && e is not SqlEagerLoadExpression;
			});

			return readsColumn;
		}

		sealed class DistinctContext : PassThroughContext, ILoadWithContext
		{
			// The projection the DISTINCT columns were built from. A row is read from it, so that it reads those columns
			// and no others.
			readonly Expression? _projection;

			public DistinctContext(IBuildContext context, Expression? projection) : base(context)
			{
				_projection = projection;
			}

			// What a LoadWith applied after the Distinct asks for. It is loaded for the distinct rows, outside the DISTINCT.
			public LoadWithEntity? LoadWithRoot { get; set; }

			public override Expression MakeExpression(Expression path, ProjectFlags flags)
			{
				if (flags.IsTraverse() || flags.IsRoot() || flags.IsAssociationRoot())
					return path;

				// The distinct entity is what a later LoadWith loads for, not the table its rows came from.
				if (flags.IsTable() && _projection is SqlGenericConstructorExpression && SequenceHelper.IsSameContext(path, this))
					return path;

				// Left as it is, the loaded entity is joined to the distinct rows. Read from the table, it is joined under
				// the DISTINCT and its columns become DISTINCT columns.
				if ((flags.IsSql() || flags.IsExpression()) && IsLoadedEntity(path))
					return path;

				var corrected = SequenceHelper.CorrectExpression(path, this, Context);

				if (flags.IsTable() || flags.IsSubquery())
					return corrected;

				if (_projection != null && flags.IsExpression() && SequenceHelper.IsSameContext(path, this))
				{
					var row = WithLoadedMembers(path, _projection);

					if (row.Type == path.Type)
						return row;
				}

				Expression result;
				if (flags.IsSql() || flags.IsExpression())
				{
					result = Builder.BuildSqlExpression(Context, corrected);
					result = Builder.UpdateNesting(Context, result);
				}
				else
				{
					result = Builder.BuildExpression(Context, corrected);
				}

				return result;
			}

			bool IsLoadedEntity(Expression path)
			{
				return path is MemberExpression { Expression: { } entity } member
					&& SequenceHelper.IsSameContext(entity, this)
					&& LoadWithRoot?.MembersToLoad?.Exists(info => MemberInfoComparer.Instance.Equals(info.MemberInfo, member.Member)) == true
					&& Builder.GetAssociationDescriptor(path, out _) is { IsList: false };
			}

			Expression WithLoadedMembers(Expression path, Expression projection)
			{
				if (LoadWithRoot?.MembersToLoad is not { Count: > 0 } membersToLoad || projection is not SqlGenericConstructorExpression generic)
					return projection;

				foreach (var info in membersToLoad)
				{
					if (!info.ShouldLoad)
						continue;

					var member = path.Type.GetMemberEx(info.MemberInfo);

					if (member == null || generic.Assignments.Any(a => MemberInfoComparer.Instance.Equals(a.MemberInfo, member)))
						continue;

					Expression expression = Expression.MakeMemberAccess(path, member);

					// A collection that cannot be read from the distinct rows is left unloaded, as it is for any other projection.
					if (Builder.GetAssociationDescriptor(expression, out _) is { IsList: true } && !CanBuild(expression))
						continue;

					if (Builder.DataOptions.LinqOptions.ImplicitCollectionLoading == ImplicitCollectionLoading.Throw)
						expression = new MarkerExpression(expression, MarkerType.ExplicitEagerLoad);

					generic = generic.AppendAssignment(new SqlGenericConstructorExpression.Assignment(member, expression, true, true));
				}

				return generic;
			}

			bool CanBuild(Expression collection)
			{
				using var snapshot = Builder.CreateSnapshot();

				var result = Builder.TryBuildSequence(new BuildInfo(this, collection, new SelectQuery())
				{
					CreateSubQuery       = true,
					IsSubqueryExpression = true,
				});

				result.BuildContext?.Detach();

				return result.BuildContext != null;
			}

			public override IBuildContext Clone(CloningContext context)
			{
				return new DistinctContext(context.CloneContext(Context), _projection == null ? null : context.CloneExpression(_projection))
				{
					LoadWithRoot = LoadWithRoot,
				};
			}
		}
	}
}
