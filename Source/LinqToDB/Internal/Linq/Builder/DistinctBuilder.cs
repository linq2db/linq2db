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
using LinqToDB.Internal.SqlQuery.Visitors;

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
					? builder.BuildSqlExpression(outerSubqueryContext, elementRef)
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
			var rowColumns = new RowColumns(query);

			WalkRow(builder, expression, rowColumns, collect: true);

			return WalkRow(builder, expression, rowColumns, collect: false);
		}

		// Collecting, puts the columns the row holds into rowColumns. Otherwise, finds a client-side value that reads
		// a column outside of them.
		static Expression? WalkRow(ExpressionBuilder builder, Expression expression, RowColumns rowColumns, bool collect)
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

		static Expression? WalkRow(ExpressionBuilder builder, IEnumerable<Expression> expressions, RowColumns rowColumns, bool collect)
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
		static Expression? WalkTest(ExpressionBuilder builder, Expression test, RowColumns? rowColumns, bool compared = false)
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

				_ => WalkRow(builder, test, rowColumns ?? new RowColumns(null), collect: false),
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

		static Expression? FindOutsideRow(Expression expression, RowColumns rowColumns, bool collect)
		{
			if (collect)
				return null;

			var found = false;

			expression.Visit(e =>
			{
				if (e is SqlPlaceholderExpression placeholder && !IsHeld(placeholder.Sql, rowColumns))
					found = true;

				return !found;
			});

			return found ? expression : null;
		}

		// A constant is the same for every row, and what the DISTINCT is computed over from columns the row holds, such as
		// p.ParentID + 1, has one value for each row.
		static bool IsHeld(ISqlExpression expression, RowColumns rowColumns)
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

			var outside = computed.Find(rowColumns, static (rowColumns, e) => e switch
			{
				SelectQuery                                     => true,
				SqlParameterizedExpressionBase { IsPure: false } => true,
				SqlColumn or SqlFieldBase                       => !rowColumns.Contains((ISqlExpression)e),
				_                                               => false,
			});

			return outside == null;
		}

		// The constant of a joined source is NULL where the join finds no row, so it is the same for every row only where
		// the row decides that.
		static bool ReadsUnmatched(SelectQuery? query, ISqlExpression expression, RowColumns rowColumns)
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

		// The field of a table that a column reads, or the column where it reads none. A column of a set operation reads another
		// field in each of its queries.
		static ISqlExpression GetReadSource(ISqlExpression expression)
		{
			var read = GetReadColumn(expression);

			return read is SqlColumn { Parent.HasSetOperators: false, Expression: SqlFieldBase field } ? field : read;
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

		// Two columns can read the same column of a nested query, as the key of a group does, read on its own and with the
		// group. A column of a set operation reads another column in each of its queries, so it is not looked through.
		static ISqlExpression GetReadColumn(ISqlExpression expression)
		{
			while (expression is SqlColumn { Expression: SqlColumn nested, Parent.HasSetOperators: false })
				expression = nested;

			return expression;
		}

		// The columns a row holds, and those that have one value for each row because the query makes them equal to one of these.
		sealed class RowColumns
		{
			readonly SelectQuery?            _query;
			readonly HashSet<ISqlExpression> _held = [];

			NullabilityContext? _nullability;
			bool                _isCompleted;

			public RowColumns(SelectQuery? query)
			{
				_query = query;
			}

			public void Add(ISqlExpression expression)
			{
				_held.Add(GetReadSource(expression));
			}

			public bool Contains(ISqlExpression expression)
			{
				if (!_isCompleted)
				{
					_isCompleted = true;

					if (_query != null && _held.Count > 0)
						AddEqualColumns(_query);
				}

				return _held.Contains(GetReadSource(expression));
			}

			// Where a join can find no row, whether it does has to be decided by the joined source and the row alone.
			public bool IsMatchHeld(SqlJoinedTable join)
			{
				if (join.JoinType is JoinType.Inner or JoinType.CrossApply)
					return true;

				if (join.JoinType is not (JoinType.Left or JoinType.OuterApply))
					return false;

				var inside = GetInside(join);

				return !ReadsOutside(join.Condition) && !ReadsOutside(join.Table.Source);

				bool ReadsOutside(IQueryElement element)
				{
					var found = false;

					element.VisitParentFirst(e =>
					{
						if (found || IsAlwaysTrue(e))
							return false;

						found = IsOutside(e);

						return !found;
					});

					return found;
				}

				bool IsOutside(IQueryElement element)
				{
					return element is SqlColumn or SqlFieldBase
						&& GetSource((ISqlExpression)element) is { } source
						&& !inside.Contains(source)
						&& !_held.Contains(GetReadSource((ISqlExpression)element));
				}
			}

			// An optional association checks the key of its parent for NULL. Where the parent is there for every row, the check
			// decides nothing, whatever column it reads.
			bool IsAlwaysTrue(IQueryElement element)
			{
				var tested = element switch
				{
					SqlPredicate.IsNull { IsNot: true } isNotNull                                                               => isNotNull.Expr1,
					SqlPredicate.ExprExpr { Operator: SqlPredicate.Operator.NotEqual, Expr2: SqlValue { Value: null } } notNull => notNull.Expr1,
					_                                                                                                           => null,
				};

				if (tested == null)
					return false;

				_nullability ??= NullabilityContext.GetContext(_query);

				return GetSource(QueryHelper.UnwrapNullablity(tested)) is { } source
					&& _nullability.CanBeNullSource(source) == false
					&& !_nullability.CanBeNull(tested);
			}

			void AddEqualColumns(SelectQuery query)
			{
				var equalities = new List<(ISqlExpression Left, ISqlExpression Right)>();
				var outerJoins = new List<OuterJoin>();

				CollectEqualities(query, null, equalities, outerJoins);

				bool added;

				do
				{
					added = false;

					foreach (var (left, right) in equalities)
					{
						if (_held.Contains(left))
							added |= _held.Add(right);
						else if (_held.Contains(right))
							added |= _held.Add(left);
					}

					foreach (var outerJoin in outerJoins)
					{
						if (!outerJoin.Equalities.Exists(e => _held.Contains(e.Outside) && !_held.Contains(e.Inside)) || !IsMatchHeld(outerJoin))
							continue;

						// Not the other way round: where the join finds no row, its column is NULL whatever the other one is.
						foreach (var (inside, outside) in outerJoin.Equalities)
						{
							if (_held.Contains(outside))
								added |= _held.Add(inside);
						}
					}
				}
				while (added);
			}

			bool IsMatchHeld(OuterJoin outerJoin)
			{
				for (var current = outerJoin; current != null; current = current.Parent)
				{
					if (!IsMatchHeld(current.Join))
						return false;
				}

				return true;
			}

			static void CollectEqualities(SelectQuery query, OuterJoin? outerJoin, List<(ISqlExpression Left, ISqlExpression Right)> equalities, List<OuterJoin> outerJoins)
			{
				if (query.HasSetOperators)
					return;

				AddEqualities(query.Where.SearchCondition, outerJoin, equalities);

				foreach (var table in query.From.Tables)
				{
					if (table.Source is SelectQuery source)
						CollectEqualities(source, outerJoin, equalities, outerJoins);

					foreach (var join in table.Joins)
					{
						var joined = outerJoin;

						if (join.JoinType is not (JoinType.Inner or JoinType.CrossApply))
						{
							joined = new OuterJoin(join, GetInside(join), outerJoin);
							outerJoins.Add(joined);
						}

						// A right or a full join returns the rows its condition does not hold for.
						if (join.JoinType is JoinType.Inner or JoinType.CrossApply or JoinType.Left or JoinType.OuterApply)
							AddEqualities(join.Condition, joined, equalities);

						if (join.Table.Source is SelectQuery joinedSource)
							CollectEqualities(joinedSource, joined, equalities, outerJoins);
					}
				}
			}

			static void AddEqualities(SqlSearchCondition condition, OuterJoin? outerJoin, List<(ISqlExpression Left, ISqlExpression Right)> equalities)
			{
				if (condition.IsOr)
					return;

				foreach (var predicate in condition.Predicates)
				{
					if (predicate is SqlSearchCondition nested)
					{
						AddEqualities(nested, outerJoin, equalities);
						continue;
					}

					if (predicate is not SqlPredicate.ExprExpr { Operator: SqlPredicate.Operator.Equal } equal)
						continue;

					var left  = GetReadSource(QueryHelper.UnwrapNullablity(equal.Expr1));
					var right = GetReadSource(QueryHelper.UnwrapNullablity(equal.Expr2));

					if (left is not (SqlColumn or SqlFieldBase) || right is not (SqlColumn or SqlFieldBase))
						continue;

					if (!IsReadAsOneValue(left) || !IsReadAsOneValue(right))
						continue;

					var isLeftInside  = outerJoin == null || outerJoin.IsInside(left);
					var isRightInside = outerJoin == null || outerJoin.IsInside(right);

					// Where the join finds no row, both columns of the joined source are NULL, so they are equal there too.
					if (isLeftInside && isRightInside)
						equalities.Add((left, right));
					else if (isLeftInside)
						outerJoin!.Equalities.Add((left, right));
					else if (isRightInside)
						outerJoin!.Equalities.Add((right, left));
				}
			}

			// Two values that are equal for the server are one value for the client only where what is stored has one way to
			// write it: two strings can be equal in a different case, two decimals in a different scale, two dates with an
			// offset in a different zone.
			static bool IsReadAsOneValue(ISqlExpression expression)
			{
				if (expression.SystemType == null)
					return false;

				if (SqlQueryColumnOptimizerVisitor.IsEqualOnlyToItself(expression.SystemType))
					return true;

				var descriptor = QueryHelper.GetColumnDescriptor(expression);

				if (descriptor?.GetDbDataType(true).DataType == DataType.DateTimeOffset)
					return false;

				var type = (descriptor?.ValueConverter?.ToProviderExpression.Body.Type ?? expression.SystemType).UnwrapNullableType();

				// An enum is stored as a number or as a text.
				if (type.IsEnum && descriptor != null)
					type = descriptor.GetConvertedDbDataType().SystemType.UnwrapNullableType();

				return type == typeof(Guid)
					|| type == typeof(DateTime)
					|| type == typeof(TimeSpan)
#if SUPPORTS_DATEONLY
					|| type == typeof(DateOnly)
					|| type == typeof(TimeOnly)
#endif
					|| SqlQueryColumnOptimizerVisitor.IsEqualOnlyToItself(type);
			}

			static HashSet<ISqlTableSource> GetInside(SqlJoinedTable join) => [.. QueryHelper.EnumerateAccessibleSources(join.Table)];

			static ISqlTableSource? GetSource(ISqlExpression expression)
			{
				return expression switch
				{
					SqlColumn column       => column.Parent,
					SqlField field         => field.Table,
					SqlCteTableField field => field.Table,
					_                      => null,
				};
			}

			// A join that can find no row, with the equalities between a column of the joined source and one outside of it.
			sealed class OuterJoin(SqlJoinedTable join, HashSet<ISqlTableSource> inside, OuterJoin? parent)
			{
				public SqlJoinedTable Join   { get; } = join;
				public OuterJoin?     Parent { get; } = parent;

				public List<(ISqlExpression Inside, ISqlExpression Outside)> Equalities { get; } = [];

				public bool IsInside(ISqlExpression expression) => GetSource(expression) is { } source && inside.Contains(source);
			}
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
