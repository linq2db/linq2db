using System.Linq;

using LinqToDB;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	public class SelectQueryOptimizationTests : TestBase
	{
		[Test]
		public void CountFromGroupByShouldIgnoreAllColumnsAndReplaceWithGroupingKey()
		{
			using var db = GetDataConnection();

			var query = db.Child
				.GroupBy(x => x.ChildID)
				.Select(_ => new
				{
					x = _.Key,
					y = _.Average(r => r.ParentID)
				});

			var select = query.GetSelectQuery(q => q.Count());

			var groupingQuery = (SelectQuery)select.Select.From.Tables[0].Source;
			groupingQuery.Select.Columns.Count.ShouldBe(1);
		}

		[Test]
		public void CreateSqlValueKeepsParameterizationWhenUsageIsCastWrapped()
		{
			// A parameter usage wrapped for a per-position cast (SqlParameterCastExpression) must still be
			// recognised as parameter-based by the constant-fold factory. Otherwise folding drops the parameter
			// and inlines its value as a SQL literal - the regression that dropped a bound parameter from 47
			// DB2/Firebird/Informix baselines while this PR was in review.
			var dbDataType  = new DbDataType(typeof(int));
			var parameter   = new SqlParameter(dbDataType, "p", 1) { IsQueryParameter = true };
			var castWrapped = new SqlParameterCastExpression(parameter);

			var folded = QueryHelper.CreateSqlValue(42, dbDataType, castWrapped);

			// The cast-wrapped usage must fold to a cast-wrapped parameter - the parameter is preserved (not
			// inlined as a literal) and keeps its explicit type (CAST(@p AS T)), which Firebird/Informix require.
			var cast = folded.ShouldBeOfType<SqlParameterCastExpression>();
			cast.Parameter.IsQueryParameter.ShouldBeTrue();

			// The re-wrap has to stay conditional on the source usage. Without this assertion the test also
			// passes for an unconditional wrap, which would put a spurious cast around every folded parameter
			// on the providers that wrap parameter usages - visible only as a moved baseline.
			QueryHelper.CreateSqlValue(42, dbDataType, parameter).ShouldBeOfType<SqlParameter>();
		}

		[Test]
		public void MinMaxReportTheirArgumentsTypeRatherThanTheirOwn()
		{
			// MIN, MAX and the value window functions (LAG, LEAD, FIRST_VALUE, LAST_VALUE, NTH_VALUE) return a row's
			// value unchanged, so the argument's column describes the result - the
			// relation SqlArgumentDomain.Element states and GetColumnDescriptor already reads. Without the arm
			// the node matched no case in GetDbDataTypeImpl and fell to the CLR-type catch-all, which the
			// mapping-schema fallback then answered with the default for the system type: a MAX over a column
			// declared DataType.DateTime reported the schema's DateTime64(7), which is the type ClickHouse's
			// epoch functions are then told to expect. (#5960)
			var argumentType = new DbDataType(typeof(string), DataType.VarChar, null, 50, null, null);
			// The length is what tells the declared type from the schema default for string.
			var declaredType = new DbDataType(typeof(string), DataType.NVarChar, null, 100, null, null);
			var argument     = new SqlValue(argumentType, "x");

			foreach (var name in new[] { "MIN", "MAX", "LAG", "LEAD", "FIRST_VALUE", "LAST_VALUE", "NTH_VALUE" })
			{
				var aggregate = new SqlExtendedFunction(declaredType, name, [new SqlFunctionArgument(argument)], [true],
					isAggregate: true, argumentDomain: SqlArgumentDomains.ForAggregate(name));

				var aggregateType = QueryHelper.GetDbDataType(aggregate, MappingSchema.Default);

				aggregateType.ShouldBe(argumentType);
			}

			// SUM answers in the argument's terms but can outgrow the width it is declared with, so it keeps the
			// schema default for its CLR type, as every other extended function does. This half fails for an arm
			// that takes the argument's type for every aggregate.
			var sum = new SqlExtendedFunction(declaredType, "SUM", [new SqlFunctionArgument(argument)], [true],
				isAggregate: true, argumentDomain: SqlArgumentDomains.ForAggregate("SUM"));

			var sumType = QueryHelper.GetDbDataType(sum, MappingSchema.Default);

			sumType.ShouldBe(MappingSchema.Default.GetDbDataType(typeof(string)));
		}

		[Test]
		public void CountFromUnionAllShouldKeepOnlyOneColumn()
		{
			using var db = GetDataConnection();

			var query = db.Child.Concat(db.Child);

			var unionSelect = query.GetSelectQuery();
			unionSelect.Select.Columns.Count.ShouldBe(2);

			var countSelect = query.GetSelectQuery(q => q.Count());

			var countQuery = (SelectQuery)countSelect.Select.From.Tables[0].Source;
			countQuery.Select.Columns.Count.ShouldBe(1);
		}

		[Test]
		public void CountFromUnionShouldKeepAllColumns()
		{
			using var db = GetDataConnection();

			var query = db.Child.Union(db.Child);

			var unionSelect = query.GetSelectQuery();
			unionSelect.Select.Columns.Count.ShouldBe(2);

			var countSelect = query.GetSelectQuery(q => q.Count());

			var countQuery = (SelectQuery)countSelect.Select.From.Tables[0].Source;
			countQuery.Select.Columns.Count.ShouldBe(2);
		}

		[Test]
		public void GroupByWithSelectingGroupingKeysShouldBecomeDistinct()
		{
			using var db = GetDataConnection();

			var query = db.Child
				.GroupBy(x => new { x.ParentID, ChildID = x.ChildID + 1 })
				.Select(x => x.Key);

			var groupingSelect = query.GetSelectQuery();

			groupingSelect.Select.IsDistinct.ShouldBeTrue();
			groupingSelect.GroupBy.IsEmpty.ShouldBeTrue();
		}

		[Test]
		public void GroupByShouldBeRemovedWhenGroupingKeyIsUnique()
		{
			using var db = GetDataConnection();

			var query = db.Child
				.GroupBy(x => new { x.ParentID, ChildID = x.ChildID })
				.Select(x => x.Key);

			var groupingSelect = query.GetSelectQuery();

			groupingSelect.Select.IsDistinct.ShouldBeFalse();
			groupingSelect.GroupBy.IsEmpty.ShouldBeTrue();
		}

		[Test]
		public void GroupByWithSelectingGroupingKeysWithHavingShouldNotOptimize()
		{
			using var db = GetDataConnection();

			var query = db.Child
				.GroupBy(x => new { x.ParentID, x.ChildID })
				.Where(g => g.Count() > 1)
				.Select(x => x.Key);

			var groupingSelect = query.GetSelectQuery();

			groupingSelect.Select.IsDistinct.ShouldBeFalse();
			groupingSelect.GroupBy.IsEmpty.ShouldBeFalse();
			groupingSelect.Having.IsEmpty.ShouldBeFalse();
		}

		[Test]
		public void GroupByWithSelectingGroupingKeysWithOrderByAggregateShouldNotOptimize()
		{
			using var db = GetDataConnection();

			var query = db.Child
				.GroupBy(x => new { x.ParentID, x.ChildID })
				.OrderBy(g => g.Sum(x => x.ChildID))
				.Select(x => x.Key);

			var groupingSelect = query.GetSelectQuery();

			groupingSelect.Select.IsDistinct.ShouldBeFalse();
			groupingSelect.GroupBy.IsEmpty.ShouldBeFalse();
			groupingSelect.OrderBy.IsEmpty.ShouldBeFalse();
		}

		[Test]
		public void PopulatingOrderingFromManyDerivedTables()
		{
			using var db = GetDataConnection();

			var query =
				from p in db.Parent
				orderby p.ParentID
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.OrderBy(c => c.ChildID)
					.ThenBy(c => p.Children.OrderBy(x => x.ChildID).FirstOrDefault()!.ParentID)
				select new { p.ParentID, c.ChildID };

			var selectQuery = query.GetSelectQuery();

			selectQuery.OrderBy.Items.Count.ShouldBe(3);
		}

		[Test]
		public void LeaveOnlyUsedFieldsInCte()
		{
			using var db = GetDataConnection();

			var cteQuery =
				from c in
				(
					from c in db.Child
					select new { c.ChildID, c.ParentID, Computed = c.ChildID + 1 }
				)
				where c.ChildID > 10
				select c;

			cteQuery = cteQuery.AsCte();

			var fullCteStatement = (SqlSelectStatement)cteQuery.GetStatement();
			fullCteStatement.With?.Clauses.Count.ShouldBe(1);

			var fullCteClause = fullCteStatement.With!.Clauses[0];
			fullCteClause.Fields.Count.ShouldBe(3);
			fullCteClause.Body?.Select.Columns.Count.ShouldBe(3);

			var query = 
				from c in cteQuery
				select new { c.ChildID };

			var selectStatement = (SqlSelectStatement)query.GetStatement();
			selectStatement.With?.Clauses.Count.ShouldBe(1);

			var cteClause = selectStatement.With!.Clauses[0];
			cteClause.Fields.Count.ShouldBe(1);
			cteClause.Body?.Select.Columns.Count.ShouldBe(1);
		}

		[Test]
		public void OrderByPromotedFromSubqueryToParentQuery()
		{
			using var db = GetDataConnection();

			var query =
				from p in
					(from p in db.Parent
					orderby p.Value1
					select p)
				from c in db.Child.Where(c => c.ParentID == p.ParentID)
				select new { p.ParentID, c.ChildID };

			var selectQuery = query.GetSelectQuery();

			selectQuery.OrderBy.Items.Count.ShouldBe(1);
		}

		[Test]
		public void OrderByPreservedWhenCountAggregateUsesIt()
		{
			using var db = GetDataConnection();

			var query = db.Parent
				.OrderBy(p => p.ParentID)
				.Select(p => new { p.ParentID, Count = db.Child.Where(c => c.ParentID == p.ParentID).Count() });

			var selectQuery = query.GetSelectQuery();
			
			selectQuery.OrderBy.Items.Count.ShouldBe(1);
		}

		[Test]
		public void OrderByPreservedForAllSelectedColumnsWithDistinct()
		{
			using var db = GetDataConnection();

			var query = db.Child
				.OrderBy(c => c.ParentID)
				.ThenBy(c => c.ChildID)
				.Select(c => new { c.ParentID, c.ChildID })
				.Distinct();

			var selectQuery = query.GetSelectQuery();

			selectQuery.Select.IsDistinct.ShouldBeTrue();
			selectQuery.OrderBy.Items.Count.ShouldBe(2);
		}

		[Test]
		public void OrderByOptimizedToOnlyUsedColumnWithDistinct()
		{
			using var db = GetDataConnection();

			var query = db.Child
				.OrderBy(c => c.ParentID)
				.ThenBy(c => c.ChildID)
				.Select(c => c.ParentID)
				.Distinct();

			var selectQuery = query.GetSelectQuery();

			selectQuery.OrderBy.Items.Count.ShouldBe(1);
			var orderField = QueryHelper.GetUnderlyingField(selectQuery.OrderBy.Items[0].Expression);
			orderField.ShouldNotBeNull();
			orderField!.Name.ShouldBe("ParentID");
		}

		[Test]
		public void OrderByPreservedAfterGroupByWithOrdering()
		{
			using var db = GetDataConnection();

			var query = db.Child
				.GroupBy(c => c.ParentID)
				.OrderBy(g => g.Key)
				.Select(g => new { ParentID = g.Key, Count = g.Count() });

			var selectQuery = query.GetSelectQuery();

			selectQuery.OrderBy.Items.Count.ShouldBe(1);
		}

		[Test]
		public void OrderByRemovedFromBothQueriesInUnion()
		{
			using var db = GetDataConnection();

			var query1 = db.Child.Where(c => c.ParentID < 3).OrderBy(c => c.ChildID);
			var query2 = db.Child.Where(c => c.ParentID >= 3).OrderBy(c => c.ParentID);

			var union = query1.Union(query2);

			var selectQuery = union.GetSelectQuery();

			var setQuery1 = selectQuery;
			var setQuery2 = selectQuery.SetOperators[0].SelectQuery;

			setQuery1.OrderBy.IsEmpty.ShouldBeTrue();
			setQuery2.OrderBy.IsEmpty.ShouldBeTrue();
		}

		[Test]
		public void OrderByKeptInBothQueriesForConcatUnionAll()
		{
			using var db = GetDataConnection();

			var query1 = db.Child.Where(c => c.ParentID < 3).OrderBy(c => c.ChildID);
			var query2 = db.Child.Where(c => c.ParentID >= 3).OrderBy(c => c.ParentID);

			var concat = query1.Concat(query2);

			var selectQuery = concat.GetSelectQuery();

			var setQuery1 = (SelectQuery)selectQuery.From.Tables[0].Source;
			var setQuery2 = (SelectQuery)selectQuery.SetOperators[0].SelectQuery.From.Tables[0].Source;

			setQuery1.OrderBy.Items.Count.ShouldBe(1);
			setQuery2.OrderBy.Items.Count.ShouldBe(1);
		}

		[Test]
		public void OrderByWithBothDirectionsPreservedWithTake()
		{
			using var db = GetDataConnection();

			var query = db.Parent
				.OrderBy(p => p.Value1)
				.ThenByDescending(p => p.ParentID)
				.Take(5);

			var selectQuery = query.GetSelectQuery();

			selectQuery.OrderBy.Items.Count.ShouldBe(2);
			selectQuery.OrderBy.Items[0].IsDescending.ShouldBeFalse();
			selectQuery.OrderBy.Items[1].IsDescending.ShouldBeTrue();
		}

		[Test]
		public void OrderByRequiredForSkipTakePagination()
		{
			using var db = GetDataConnection();

			var query = db.Parent
				.OrderBy(p => p.ParentID)
				.Skip(2)
				.Take(3);

			var selectQuery = query.GetSelectQuery();

			selectQuery.OrderBy.Items.Count.ShouldBe(1);
		}

		[Test]
		public void OrderByPromotedFromMultipleJoinedSources()
		{
			using var db = GetDataConnection();

			var query =
				from p in db.Parent.OrderBy(p => p.ParentID)
				join c in db.Child.OrderBy(c => c.ChildID) on p.ParentID equals c.ParentID
				join g in db.GrandChild.OrderBy(g => g.GrandChildID ?? 0) on c.ChildID equals g.ChildID!.Value
				select new { p.ParentID, c.ChildID, g.GrandChildID };

			var selectQuery = query.GetSelectQuery();

			selectQuery.OrderBy.Items.Count.ShouldBe(3);
		}

		[Test]
		public void OrderByRemovedFromExistsPredicateSubquery()
		{
			using var db = GetDataConnection();

			var query = db.Parent.Where(p => 
				db.Child.OrderBy(c => c.ChildID).Any(c => c.ParentID == p.ParentID));

			query.ToArray();

			var selectQuery = query.GetSelectQuery();
			selectQuery.Where.SearchCondition.Predicates.ShouldNotBeEmpty();
		}

		[Test]
		public void OrderByPreservedInFirstOrDefaultCorrelatedSubquery()
		{
			using var db = GetDataConnection();

			var query = db.Parent
				.Select(p => new
				{
					p.ParentID,
					FirstChild = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.OrderBy(c => c.ChildID)
						.Select(c => c.ChildID)
						.FirstOrDefault()
				});

			var selectQuery = query.GetSelectQuery();
			selectQuery.Select.Columns.Count.ShouldBe(2);
		}

		[Test]
		public void OrderByReplacedWhenQueryingFromCteWithNewOrdering()
		{
			using var db = GetDataConnection();

			var cte = db.Child
				.OrderBy(c => c.ParentID)
				.ThenBy(c => c.ChildID)
				.AsCte();

			var query = cte
				.Where(c => c.ParentID > 1)
				.OrderByDescending(c => c.ChildID);

			var selectQuery = query.GetSelectQuery();

			selectQuery.OrderBy.Items.Count.ShouldBeGreaterThanOrEqualTo(1);
		}

		[Test]
		public void OrderByWithCoalesceAndCalculatedExpressions()
		{
			using var db = GetDataConnection();

			var query = db.Parent
				.OrderBy(p => p.Value1 ?? p.ParentID)
				.ThenByDescending(p => p.Value1.HasValue ? p.Value1.Value * 2 : p.ParentID)
				.Select(p => new { p.ParentID, p.Value1 });

			var selectQuery = query.GetSelectQuery();

			selectQuery.OrderBy.Items.Count.ShouldBe(2);
		}

		[Test]
		public void OrderByDeduplicatesIdenticalOrderingExpressions()
		{
			using var db = GetDataConnection();

			var query = db.Parent
				.OrderBy(p => p.ParentID)
				.ThenBy(p => p.Value1)
				.ThenBy(p => p.ParentID)
				.ThenBy(p => p.Value1);

			var selectQuery = query.GetSelectQuery();

			selectQuery.OrderBy.Items.Count.ShouldBe(2);
		}

		[Test]
		public void OrderByFromSubqueryReplacedByOuterOrdering()
		{
			using var db = GetDataConnection();

			var subQuery = db.Child
				.OrderBy(c => c.ChildID)
				.Select(c => new { c.ParentID, c.ChildID });

			var query = subQuery
				.OrderByDescending(c => c.ParentID)
				.ThenBy(c => c.ChildID);

			var selectQuery = query.GetSelectQuery();

			selectQuery.OrderBy.Items.Count.ShouldBeGreaterThanOrEqualTo(2);
		}

		[Test]
		public void OrderByWithConditionalExpressionInLeftJoin()
		{
			using var db = GetDataConnection();

			var query =
				from p in db.Parent.OrderBy(p => p.ParentID)
				from c in db.Child.Where(c => c.ParentID == p.ParentID).DefaultIfEmpty()
				orderby c == null ? 0 : c.ChildID
				select new { p.ParentID, ChildID = (int?)c.ChildID };

			var selectQuery = query.GetSelectQuery();

			selectQuery.OrderBy.Items.Count.ShouldBeGreaterThanOrEqualTo(1);
		}

		[Test]
		public void OrderByRemovedFromBothQueriesInExceptOperation()
		{
			using var db = GetDataConnection();

			var query1 = db.Child.OrderBy(c => c.ParentID);
			var query2 = db.Child.OrderByDescending(c => c.ChildID);

			var except = query1.Except(query2);

			var selectQuery = except.GetSelectQuery();

			var setQuery1 = selectQuery;
			var setQuery2 = selectQuery.SetOperators[0].SelectQuery;

			setQuery1.OrderBy.IsEmpty.ShouldBeTrue();
			setQuery2.OrderBy.IsEmpty.ShouldBeTrue();
		}

		[Test]
		public void OrderByPreservedInBothQueriesWhenIntersectHasTake()
		{
			using var db = GetDataConnection();

			var query1 = db.Child.OrderBy(c => c.ParentID).Take(10);
			var query2 = db.Child.OrderByDescending(c => c.ChildID).Take(5);

			var intersect = query1.Intersect(query2);

			var selectQuery = intersect.GetSelectQuery();

			var setQuery1 = (SelectQuery)selectQuery.From.Tables[0].Source;
			var setQuery2 = (SelectQuery)selectQuery.SetOperators[0].SelectQuery.From.Tables[0].Source;

			setQuery1.OrderBy.Items.Count.ShouldBe(1);
			setQuery2.OrderBy.Items.Count.ShouldBe(1);
		}

		[Test]
		public void OrderByRequiredForEnumerableSelectWithIndex()
		{
			using var db = GetDataConnection();

			var query = db.Parent
				.OrderBy(p => p.ParentID)
				.Select((p, index) => new { p.ParentID, RowNum = index + 1 });

			var selectQuery = query.GetSelectQuery();

			selectQuery.OrderBy.Items.Count.ShouldBe(1);
		}

		[Test]
		public void OrderByPromotedFromSubqueryUsedInJoinCondition()
		{
			using var db = GetDataConnection();

			var orderedChildren = db.Child
				.OrderBy(c => c.ChildID)
				.Select(c => new { c.ParentID, c.ChildID });

			var query =
				from p in db.Parent
				join c in orderedChildren on p.ParentID equals c.ParentID
				select new { p.ParentID, c.ChildID };

			var selectQuery = query.GetSelectQuery();

			selectQuery.OrderBy.Items.Count.ShouldBe(1);
		}

		[Test]
		public void OrderByAndGroupByConstantAndLimitOrderShouldBeRemoved()
		{
			using var db = GetDataConnection();
			
			var qry =
				from ch in db.Child
				orderby ch.ChildID
				select ch;

			var query =
				from ch in qry
				group ch by 1 into g
				select new
				{
					Count = g.Count(),
					Expr  = 1 + g.Min(c => c.ChildID),
					Max   = g.Max(c => c.ChildID),
				};

			query = query.Take(1);

			var selectQuery = query.GetSelectQuery();
			selectQuery.OrderBy.IsEmpty.ShouldBeTrue();
			selectQuery.IsLimited.ShouldBeTrue();
		}

		[Test]
		public void GroupByShouldBeRemovedOnUniqueKeyGrouping()
		{
			using var db = GetDataConnection();

			var query =
				from ch in db.Child
				group ch by new { ch.ChildID,  ch.ParentID } into g
				select new
				{
					Value = 1,
					Key   = g.Key,
				};

			var selectQuery = query.GetSelectQuery();

			selectQuery.GroupBy.IsEmpty.ShouldBeTrue();
		}

		[Test]
		public void GroupByWithAggregateShouldRemainOnUniqueKeyGrouping()
		{
			using var db = GetDataConnection();

			var query =
				from ch in db.Child
				group ch by new { ch.ChildID,  ch.ParentID } into g
				select new
				{
					Value = g.Count(),
					Key   = g.Key,
				};

			var selectQuery = query.GetSelectQuery();

			selectQuery.GroupBy.IsEmpty.ShouldBeFalse();
		}

		[Test]
		public void GroupByWithGroupingSetsShouldRemain()
		{
			using var db = GetDataConnection();

			var query =
				from ch in db.Child
				group ch by Sql.GroupBy.GroupingSets(new { Set1 = new { ch.ChildID, ch.ParentID }, Set2 = new { ch.ParentID }, Set3 = new {}}) into g
				select new { Key = g.Key.Set1, }
				into s
				select s.Key.ChildID;

			var selectQuery = query.GetSelectQuery();

			selectQuery.GroupBy.IsEmpty.ShouldBeFalse();
			selectQuery.Select.IsDistinct.ShouldBeFalse();
		}

		[Test]
		public void CountOrderByShouldBeRemoved()
		{
			using var db = GetDataConnection();

			var query = db.Parent
				.OrderBy(p => p.ParentID);

			var selectQuery = query.GetSelectQuery(q => q.Count());

			selectQuery.OrderBy.IsEmpty.ShouldBeTrue();
		}

#if BUGCHECK
		[Test]
		public void WholeTreeExpressionPassRunsOnlyInFirstIteration()
		{
			using var db = GetDataConnection();

			var cte = db.Child
				.Where(c => c.ChildID > 10)
				.AsCte();

			var query =
				from c in cte
				select new { c.ChildID };

			// A clone, because the statement belongs to the query cache.
			var statement = query
				.GetStatement()
				.Clone();

			var visitor = new LinqToDB.Internal.SqlQuery.Visitors.SelectQueryOptimizerVisitor();

			visitor.Optimize(
				statement,
				statement,
				db.DataProvider.SqlProviderFlags,
				removeWeakJoins: true,
				db.Options,
				db.MappingSchema,
				new EvaluationContext());

			// Root and CTE body are each reached in both fixpoint iterations; the pass runs only in the first.
			visitor.FirstIterationPassesReached.ShouldBeGreaterThanOrEqualTo(2);
			visitor.LaterIterationPassesReached.ShouldBeGreaterThanOrEqualTo(2);
			visitor.FirstIterationPassesExecuted.ShouldBe(visitor.FirstIterationPassesReached);
			visitor.LaterIterationPassesExecuted.ShouldBe(0);
		}

		// FROM (FROM (FROM Child c JOIN Parent p) s1 JOIN Parent p1) s2 JOIN Parent p2 ... — the self-join chain shape.
		// A finalized statement is already flattened, so the tree is built by hand.
		static (SelectQuery Query, SqlColumn Key) BuildJoinChain(MappingSchema ms, int depth)
		{
			var child  = new SqlTable(ms.GetEntityDescriptor(typeof(Model.Child)));
			var parent = new SqlTable(ms.GetEntityDescriptor(typeof(Model.Parent)));

			var query  = new SelectQuery();
			var source = new SqlTableSource(child, "c");

			source.Joins.Add(new SqlJoinedTable(JoinType.Inner, new SqlTableSource(parent, "p"), false, new SqlSearchCondition()
				.AddEqual(child.FindFieldByMemberName(nameof(Model.Child.ParentID))!, parent.FindFieldByMemberName(nameof(Model.Parent.ParentID))!, CompareNulls.LikeSql)));

			query.From.Tables.Add(source);

			var key = query.Select.AddNewColumn(parent.FindFieldByMemberName(nameof(Model.Parent.ParentID))!);

			for (var i = 1; i <= depth; i++)
			{
				parent = new SqlTable(ms.GetEntityDescriptor(typeof(Model.Parent)));

				var next = new SelectQuery();

				source = new SqlTableSource(query, $"s{i}");

				source.Joins.Add(new SqlJoinedTable(JoinType.Inner, new SqlTableSource(parent, $"p{i}"), false, new SqlSearchCondition()
					.AddEqual(key, parent.FindFieldByMemberName(nameof(Model.Parent.ParentID))!, CompareNulls.LikeSql)));

				next.From.Tables.Add(source);

				key   = next.Select.AddNewColumn(parent.FindFieldByMemberName(nameof(Model.Parent.ParentID))!);
				query = next;
			}

			return (query, key);
		}

		static LinqToDB.Internal.SqlQuery.Visitors.SelectQueryOptimizerVisitor OptimizeStatement(Model.TestDataConnection db, SqlStatement statement)
		{
			var visitor = new LinqToDB.Internal.SqlQuery.Visitors.SelectQueryOptimizerVisitor();

			visitor.Optimize(
				statement,
				statement,
				db.DataProvider.SqlProviderFlags,
				removeWeakJoins: true,
				db.Options,
				db.MappingSchema,
				new EvaluationContext());

			return visitor;
		}

		[Test]
		public void CorrectionWalksSkipPulledUpJoinsInJoinChain()
		{
			using var db = GetDataConnection();

			var (query, _) = BuildJoinChain(db.MappingSchema, 4);

			var visitor = OptimizeStatement(db, new SqlSelectStatement(query));

			visitor.CorrectionWalks.ShouldBeGreaterThan(0);
			visitor.ScopedCorrectionWalks.ShouldBeGreaterThan(0);
		}

		[Test]
		public void CorrectionWalksStayFullWithEnclosingQueryReference()
		{
			using var db = GetDataConnection();

			var (query, key) = BuildJoinChain(db.MappingSchema, 4);

			// OUTER APPLY body referencing a column of the query that encloses it
			var child = new SqlTable(db.MappingSchema.GetEntityDescriptor(typeof(Model.Child)));
			var apply = new SelectQuery();

			apply.From.Table(child);
			apply.Where.SearchCondition.AddEqual(child.FindFieldByMemberName(nameof(Model.Child.ParentID))!, key, CompareNulls.LikeSql);

			var applyColumn = apply.Select.AddNewColumn(child.FindFieldByMemberName(nameof(Model.Child.ChildID))!);

			query.From.Tables[0].Joins.Add(new SqlJoinedTable(JoinType.OuterApply, new SqlTableSource(apply, "a"), false, new SqlSearchCondition()));
			query.Select.AddNew(applyColumn);

			var visitor = OptimizeStatement(db, new SqlSelectStatement(query));

			visitor.CorrectionWalks.ShouldBeGreaterThan(0);
			visitor.ScopedCorrectionWalks.ShouldBe(0);
		}
#endif

		[Table]
		sealed class NullableGuardRow
		{
			[PrimaryKey] public int  Id { get; set; }
			[Column]     public int? N1 { get; set; }
			[Column]     public int? N2 { get; set; }
		}

		[ActiveIssue(6555, ErrorMessage = "Count equal to 12{0}But was:{1}8", Details = "The negated AND list drops the IS NOT NULL guard, losing the rows with N2 NULL (8 of 12 rows); measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6555")]
		public void NegatedNullGuardWithEqualityAndCoalesce([DataSources] string context)
		{
			int?[] values = [null, 0, 3, 5];

			var data = values
				.SelectMany((n1, i) => values.Select((n2, j) => new NullableGuardRow { Id = i * values.Length + j + 1, N1 = n1, N2 = n2 }))
				.ToArray();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var flag = false;

			var query = table
				.Where(r => !(r.N2 != null && (r.N2 == 5 || flag) && (r.N2 ?? 0) > 2));

			AssertQuery(query);
		}
	}
}
