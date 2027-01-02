using System;
using System.Collections;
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
			var buildResult = builder.TryBuildSequence(new BuildInfo(buildInfo, methodCall.Arguments[0]) { IsExistenceTest = buildInfo.IsExistenceTest });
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
				var isReadable  = true;

				// A scalar that translates is its own DISTINCT column. Built as a projection, a comparison such as
				// `x == 1` would stay on the client and leave its operand as the column instead.
				var sqlExpr = builder.MappingSchema.IsScalarType(elementType)
					? builder.BuildSqlExpression(outerSubqueryContext, elementRef, BuildPurpose.Sql, BuildFlags.ForSetProjection | BuildFlags.ClientCanCalculate)
					: null;

				if (sqlExpr is not SqlPlaceholderExpression)
				{
					sqlExpr = builder.BuildSqlExpression(
						outerSubqueryContext,
						elementRef,
						BuildPurpose.Expression,
						BuildFlags.ForSetProjection | BuildFlags.RowReadLater
					);

					SequenceHelper.EnsureNoErrors(sqlExpr);

					// What the row holds by reference, such as a group, is told apart by its keys, so they are DISTINCT
					// columns too. Such a row cannot be read from the projection.
					var keyedRow = BuildReferenceKeys(builder, outerSubqueryContext, sqlExpr);

					isReadable = keyedRow == null;

					// An eager-loaded collection is read by its keys, so they are DISTINCT columns too.
					var columnRow = builder.BuildEagerLoadKeys(outerSubqueryContext, keyedRow ?? sqlExpr);

					// DISTINCT over the columns a client-side value reads is not DISTINCT over the value. Whether a row exists
					// is the same over either.
					if (!buildInfo.IsExistenceTest && FindClientValue(builder, subQueryContext.SelectQuery, columnRow) is { } clientValue)
						return BuildSequenceResult.Error(new SqlErrorExpression(clientValue, ErrorHelper.Error_Distinct_ClientValue, clientValue.Type, true));
				}

				if (isReadable)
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

		// Returns the row with the keys in place of the references, or null when it holds none.
		static Expression? BuildReferenceKeys(ExpressionBuilder builder, IBuildContext context, Expression expression)
		{
			var found = false;

			var keyed = expression.Transform(e =>
			{
				if (e is ContextRefExpression reference)
				{
					found = true;

					var keys = builder.BuildSqlExpression(context, reference, BuildPurpose.Sql, BuildFlags.ForKeys);

					return new TransformInfo(new SqlAdjustTypeExpression(keys, reference.Type, builder.MappingSchema), true);
				}

				return new TransformInfo(e, e is SqlEagerLoadExpression);
			});

			return found ? keyed : null;
		}

		// A row is put together from constructors, columns and eager loads. Anything else is computed on the client. Such
		// a value is refused unless the row holds every column it reads: there it tells no two rows apart, and makes no
		// two rows equal, that the columns do not.
		static Expression? FindClientValue(ExpressionBuilder builder, SelectQuery query, Expression expression)
		{
			var rowColumns = new HeldColumns(query);

			WalkRow(builder, expression, rowColumns, collect: true);

			return WalkRow(builder, expression, rowColumns, collect: false);
		}

		// Collecting, puts the columns the row holds into rowColumns. Otherwise, finds a client-side value that reads
		// a column outside of them.
		static Expression? WalkRow(ExpressionBuilder builder, Expression expression, HeldColumns rowColumns, bool collect)
		{
			switch (expression)
			{
				case SqlPlaceholderExpression placeholder:
				{
					if (collect)
						rowColumns.Add(placeholder.Sql);

					return null;
				}

				case ConstantExpression or DefaultExpression:
					return null;

				// A method that returns an object computes it, as any other method does, unless each argument is a member
				// of that object.
				case SqlGenericConstructorExpression { ConstructType: SqlGenericConstructorExpression.CreateType.MethodCall } generic when generic.Parameters.Any(p => p.MemberInfo == null):
					return FindOutsideRow(expression, rowColumns, collect);

				// So does a constructor, unless it builds a collection, which is compared by reference.
				case SqlGenericConstructorExpression { ConstructType: SqlGenericConstructorExpression.CreateType.New or SqlGenericConstructorExpression.CreateType.MemberInit } generic
					when generic.Parameters.Any(p => p.MemberInfo == null) && !typeof(IEnumerable).IsAssignableFrom(generic.Type):
					return FindOutsideRow(expression, rowColumns, collect);

				// A collection constructed from a loaded one is another object for each row, as the loaded one is.
				case NewExpression constructed when GetCollectionSource(constructed) is { } loaded && IsLoadedCollection(loaded):
					return WalkRow(builder, loaded, rowColumns, collect);

				case NewExpression or MemberInitExpression when builder.ParseGenericConstructor(expression, ProjectFlags.SQL, null) is SqlGenericConstructorExpression parsed:
					return WalkRow(builder, parsed, rowColumns, collect);

				case SqlGenericConstructorExpression generic:
				{
					foreach (var assignment in generic.Assignments)
					{
						if (WalkRow(builder, assignment.Expression, rowColumns, collect) is { } found)
							return found;
					}

					foreach (var parameter in generic.Parameters)
					{
						if (WalkRow(builder, parameter.Expression, rowColumns, collect) is { } found)
							return found;
					}

					return null;
				}

				case SqlDefaultIfEmptyExpression defaultIfEmpty:
					return WalkRow(builder, defaultIfEmpty.InnerExpression, rowColumns, collect);

				// The keys of a load are DISTINCT columns, also one that the load only tests for null.
				case SqlAdjustTypeExpression { Expression: NewArrayExpression keys }:
				{
					foreach (var key in keys.Expressions)
					{
						if (WalkRow(builder, GetTestedForNull(key.UnwrapConvert()) ?? key, rowColumns, collect) is { } found)
							return found;
					}

					return null;
				}

				case SqlAdjustTypeExpression adjustType:
					return WalkRow(builder, adjustType.Expression, rowColumns, collect);

				// A checked read is the column it reads.
				case MarkerExpression { MarkerType: MarkerType.CheckedRead } checkedRead:
				{
					if (collect)
					{
						foreach (var placeholder in ExpressionBuilder.CollectDistinctPlaceholders(checkedRead.InnerExpression, false))
							rowColumns.Add(placeholder.Sql);
					}

					return null;
				}

				case MarkerExpression marker:
					return WalkRow(builder, marker.InnerExpression, rowColumns, collect);

				case UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } convert:
					return WalkRow(builder, convert.Operand, rowColumns, collect);

				case UnaryExpression { NodeType: ExpressionType.TypeAs } typeAs:
					return WalkRow(builder, typeAs.Operand, rowColumns, collect);

				case BinaryExpression { NodeType: ExpressionType.Coalesce, Conversion: null } coalesce:
				{
					// Either side is the value, so neither is held by the row for certain.
					if (collect)
						return null;

					// A left side computed on the client hides which side a row takes, as the test of a conditional does, so
					// a column of the right side is compared where the value does not read it.
					if (!IsRowValue(coalesce.Left) && FindOutsideRow(coalesce.Right, rowColumns, collect) != null)
						return coalesce;

					return WalkRow(builder, coalesce.Left, rowColumns, collect) ?? WalkRow(builder, coalesce.Right, rowColumns, collect);
				}

				case ConditionalExpression conditional:
				{
					if (collect)
					{
						// Where the row is NULL as a whole, so is every column of it.
						if (IsNullCheck(builder, conditional))
						{
							WalkRow(builder, conditional.IfTrue,  rowColumns, collect);
							WalkRow(builder, conditional.IfFalse, rowColumns, collect);
						}

						return null;
					}

					if (WalkTest(builder, conditional.Test, rowColumns) is { } inTest)
						return inTest;

					// A test left to the client hides which branch a row takes, so a column of a branch is compared where
					// the value does not read it.
					if (!IsSqlTest(conditional.Test)
						&& (FindOutsideRow(conditional.IfTrue, rowColumns, collect) ?? FindOutsideRow(conditional.IfFalse, rowColumns, collect)) != null)
					{
						return conditional;
					}

					return WalkRow(builder, conditional.IfTrue,  rowColumns, collect)
						?? WalkRow(builder, conditional.IfFalse, rowColumns, collect);
				}

				case NewArrayExpression { NodeType: ExpressionType.NewArrayInit } newArray:
					return WalkRow(builder, newArray.Expressions, rowColumns, collect);

				case ListInitExpression listInit:
					return WalkRow(builder, listInit.NewExpression, rowColumns, collect)
						?? WalkRow(builder, listInit.Initializers.SelectMany(i => i.Arguments), rowColumns, collect);

				// A collection made from a loaded one is another object for each row, as the loaded one is.
				case MethodCallExpression call when GetCollectionSource(call) is { } source && IsLoadedCollection(source):
				{
					if (WalkRow(builder, source, rowColumns, collect) is { } found)
						return found;

					foreach (var argument in call.Arguments)
					{
						if (argument != source && FindOutsideRow(argument, rowColumns, collect) is { } outside)
							return outside;
					}

					return null;
				}

				default:
					return FindOutsideRow(expression, rowColumns, collect);
			}
		}

		static Expression? WalkRow(ExpressionBuilder builder, IEnumerable<Expression> expressions, HeldColumns rowColumns, bool collect)
		{
			foreach (var expression in expressions)
			{
				if (WalkRow(builder, expression, rowColumns, collect) is { } found)
					return found;
			}

			return null;
		}

		// The test of a conditional decides the value as much as its branches do. A test in SQL is a column. One left to
		// the client is checked as the row is, and a column it compares has to be a column the row holds. So does a column it
		// puts together with a value computed on the client: the DISTINCT compares the column, not the result.
		static Expression? WalkTest(ExpressionBuilder builder, Expression test, HeldColumns? rowColumns, bool compared = false)
		{
			return test switch
			{
				BinaryExpression { NodeType: ExpressionType.AndAlso or ExpressionType.OrElse, Method: null } binary
					=> WalkTest(builder, binary.Left, rowColumns, compared || !IsSqlTest(binary)) ?? WalkTest(builder, binary.Right, rowColumns, compared || !IsSqlTest(binary)),

				BinaryExpression { NodeType: ExpressionType.Equal or ExpressionType.NotEqual, Method: null } binary
					=> WalkTest(builder, binary.Left, rowColumns, compared: true) ?? WalkTest(builder, binary.Right, rowColumns, compared: true),

				UnaryExpression { NodeType: ExpressionType.Not, Method: null } unary
					=> WalkTest(builder, unary.Operand, rowColumns, compared),

				UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } unary
					=> WalkTest(builder, unary.Operand, rowColumns, compared),

				SqlPlaceholderExpression placeholder
					=> !compared || rowColumns == null || IsHeld(placeholder.Sql, rowColumns) ? null : test,

				// What is compared on the client becomes DISTINCT columns too: the columns of an entity, the keys of a collection.
				_ when compared && rowColumns != null
					=> FindOutsideRow(test, rowColumns, collect: false),

				_ => WalkRow(builder, test, rowColumns ?? new HeldColumns(null), collect: false),
			};
		}

		// Whether a test is made of columns only. The null test of a collection stays on the client, but computes nothing there.
		static bool IsSqlTest(Expression test)
		{
			return test switch
			{
				SqlPlaceholderExpression or ConstantExpression => true,

				BinaryExpression { NodeType: ExpressionType.AndAlso or ExpressionType.OrElse, Method: null } binary
					=> IsSqlTest(binary.Left) && IsSqlTest(binary.Right),

				BinaryExpression { NodeType: ExpressionType.Equal or ExpressionType.NotEqual, Method: null } binary
					=> (binary.Left.IsNullValue && IsLoadedCollection(binary.Right)) || (binary.Right.IsNullValue && IsLoadedCollection(binary.Left)),

				UnaryExpression { NodeType: ExpressionType.Not or ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } unary
					=> IsSqlTest(unary.Operand),

				_ => false,
			};
		}

		// Whether a value is a column, an object put together from the row or a load, and not computed on the client.
		static bool IsRowValue(Expression expression)
		{
			return expression switch
			{
				SqlPlaceholderExpression or SqlGenericConstructorExpression or SqlEagerLoadExpression => true,
				ConstantExpression or DefaultExpression or NewExpression or MemberInitExpression      => true,
				SqlDefaultIfEmptyExpression defaultIfEmpty                                            => IsRowValue(defaultIfEmpty.InnerExpression),
				SqlAdjustTypeExpression adjustType                                                    => IsRowValue(adjustType.Expression),
				MarkerExpression marker                                                               => IsRowValue(marker.InnerExpression),

				UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked or ExpressionType.TypeAs, Method: null } unary
					=> IsRowValue(unary.Operand),

				BinaryExpression { NodeType: ExpressionType.Coalesce, Conversion: null } coalesce
					=> IsRowValue(coalesce.Left) && IsRowValue(coalesce.Right),

				_ => false,
			};
		}

		static bool IsNullCheck(ExpressionBuilder builder, ConditionalExpression conditional)
		{
			return (conditional.IfTrue.IsNullValue || conditional.IfFalse.IsNullValue)
				&& WalkTest(builder, conditional.Test, null) == null;
		}

		static Expression? FindOutsideRow(Expression expression, HeldColumns rowColumns, bool collect)
		{
			if (collect)
				return null;

			var found = false;

			expression.Visit(e =>
			{
				// A test for null asks only whether the row the column belongs to is there.
				if (GetTestedForNull(e) is { } tested && rowColumns.IsRowTestHeld(tested.Sql))
					return false;

				if (e is SqlPlaceholderExpression placeholder && !IsHeld(placeholder.Sql, rowColumns))
					found = true;

				return !found;
			});

			return found ? expression : null;
		}

		// The column that a test left to the client compares with null.
		static SqlPlaceholderExpression? GetTestedForNull(Expression expression)
		{
			if (expression is not BinaryExpression { NodeType: ExpressionType.Equal or ExpressionType.NotEqual, Method: null } test)
				return null;

			return (test.Right.IsNullValue ? test.Left : test.Left.IsNullValue ? test.Right : null)?.UnwrapConvert() as SqlPlaceholderExpression;
		}

		// A constant is the same for every row, and what the DISTINCT is computed over from columns the row holds, such as
		// p.ParentID + 1, has one value for each row.
		static bool IsHeld(ISqlExpression expression, HeldColumns rowColumns)
		{
			if (rowColumns.Contains(expression))
				return true;

			if (QueryHelper.IsConstant(expression))
				return !ReadsUnmatched(null, expression, rowColumns);

			if (expression is not SqlColumn { Parent.Select.IsDistinct: true, Expression: var computed })
				return false;

			// The DISTINCT query selects from the query its row is put together in, possibly under a Where, an OrderBy, a Take,
			// another Select or a join that leaves the values of that query as they are.
			var query = ((SqlColumn)expression).Parent!;

			while (computed is SqlColumn { Parent: { HasSetOperators: false } source, Expression: var nested }
				&& query.From.Tables is [{ } table]
				&& table.Joins.TrueForAll(static j => j.JoinType is JoinType.Inner or JoinType.Left or JoinType.CrossApply or JoinType.OuterApply)
				&& ReferenceEquals(table.Source, source))
			{
				computed = nested;
				query    = source;
			}

			if (computed is SqlColumn or SqlFieldBase || QueryHelper.ContainsAggregationOrWindowFunction(computed))
				return false;

			var isOutside = false;

			computed.VisitParentFirst(e =>
			{
				if (isOutside || rowColumns.IsRowTestHeld(e))
					return false;

				isOutside = e switch
				{
					SelectQuery                                      => true,
					SqlParameterizedExpressionBase { IsPure: false } => true,
					SqlColumn or SqlFieldBase                        => !rowColumns.Contains((ISqlExpression)e),
					_                                                => false,
				};

				return !isOutside;
			});

			return !isOutside;
		}

		// The constant of a joined source is NULL where the join finds no row, so it is the same for every row only where
		// the row decides that.
		static bool ReadsUnmatched(SelectQuery? query, ISqlExpression expression, HeldColumns rowColumns)
		{
			return expression.Find(e => e is SqlColumn { Parent: { } source } column
				&& (IsUnmatched(source) || ReadsUnmatched(source, column.Expression, rowColumns))) != null;

			bool IsUnmatched(SelectQuery source)
			{
				if (query == null)
					return false;

				foreach (var join in QueryHelper.EnumerateJoins(query))
				{
					// A right or a full join leaves the other sources without a row too.
					if (join.JoinType is not (JoinType.Inner or JoinType.Left or JoinType.CrossApply or JoinType.OuterApply))
						return true;

					if (join.Table.Source == source && !rowColumns.IsMatchHeld(join))
						return true;
				}

				return false;
			}
		}

		// The collection that a method of Enumerable or List<T> makes another collection from.
		static Expression? GetCollectionSource(MethodCallExpression call)
		{
			if (call.Type == typeof(string) || !typeof(IEnumerable).IsAssignableFrom(call.Type))
				return null;

			if (call.Object != null)
				return call.Object.Type.IsGenericType && call.Object.Type.GetGenericTypeDefinition() == typeof(List<>) ? call.Object : null;

			return call.Method.DeclaringType == typeof(Enumerable) && call.Arguments.Count > 0 ? call.Arguments[0] : null;
		}

		// The collection that a constructor makes another collection from. A string is compared by its characters, so it is
		// not such a collection.
		static Expression? GetCollectionSource(NewExpression constructed)
		{
			return constructed is { Arguments: [var source] } && IsCollection(constructed.Type)
				? source
				: null;
		}

		static bool IsCollection(Type type) => type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type);

		// An eager load or a group, standing as its keys, under any conversions and such methods and constructors.
		static bool IsLoadedCollection(Expression expression)
		{
			return expression switch
			{
				SqlAdjustTypeExpression { Expression: NewArrayExpression }                                        => true,
				SqlGenericConstructorExpression { ConstructType: SqlGenericConstructorExpression.CreateType.New, Parameters: [var parameter], Assignments.Count: 0 }
					when IsCollection(expression.Type)                                                            => IsLoadedCollection(parameter.Expression),
				SqlAdjustTypeExpression or SqlGenericConstructorExpression                                        => typeof(IGrouping<,>).IsSameOrParentOf(expression.Type),
				UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.TypeAs, Method: null } unary => IsLoadedCollection(unary.Operand),
				MarkerExpression marker                                                                           => IsLoadedCollection(marker.InnerExpression),
				MethodCallExpression call                                                                         => GetCollectionSource(call) is { } source && IsLoadedCollection(source),
				NewExpression constructed                                                                         => GetCollectionSource(constructed) is { } source && IsLoadedCollection(source),
				_                                                                                                 => false,
			};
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
				if (flags.IsTable() && flags.IsForLoadWith() && _projection is SqlGenericConstructorExpression && SequenceHelper.IsSameContext(path, this))
					return path;

				// Left as it is, the loaded entity is joined to the distinct rows. Read from the table, it is joined under
				// the DISTINCT and its columns become DISTINCT columns.
				if (IsLoadedEntity(path))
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
					&& Builder.GetAssociationDescriptor(path, out _) != null;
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
