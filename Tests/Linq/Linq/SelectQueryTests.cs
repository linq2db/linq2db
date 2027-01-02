using System;
using System.Linq;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class SelectQueryTests : TestBase
	{
		[Table]
		sealed class SampleClass
		{
			[PrimaryKey] public int Id    { get; set; }
			[Column] public int Value { get; set; }
		}

		[ActiveIssue(Configuration = TestProvName.AllInformix, ErrorTypeName = "IBM.Data.Db2.DB2Exception",
			ErrorMessage = "Non-numeric character in datetime or interval.",
			Details = "no-issue: Informix interval cannot be created from non-literal value")]
		[Test]
		public void UnionTest([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<SampleClass>();
			var values1 = from t in db.GetTable<SampleClass>()
						  where t.Value == 1
						  select new
						  {
							  Value1 = Sql.DateAdd(Sql.DateParts.Day, t.Value, Sql.CurrentTimestamp),
							  Value2 = Sql.DateAdd(Sql.DateParts.Day, 2, Sql.CurrentTimestamp)
						  };

			var values2 = db.SelectQuery(() => new
			{
				Value1 = Sql.DateAdd(Sql.DateParts.Day, 3, Sql.CurrentTimestamp),
				Value2 = Sql.DateAdd(Sql.DateParts.Day, 4, Sql.CurrentTimestamp)
			});

			var query = values1.Union(values2);
			var result = query.ToArray();

			var result2 = query.Select(v => v.Value2).ToArray();
		}

		[ActiveIssue(Configuration = TestProvName.AllInformix, ErrorTypeName = "IBM.Data.Db2.DB2Exception",
			ErrorMessage = "Non-numeric character in datetime or interval.",
			Details = "no-issue: Informix interval cannot be created from non-literal value")]
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		public void SubQueryTest([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			var data = GenerateData();
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(data))
			{
				var values1 = from t in db.GetTable<SampleClass>()
					where t.Value == 1
					select new
					{
						Value1 = Sql.DateAdd(Sql.DateParts.Day, t.Value, Sql.CurrentTimestamp),
						Value2 = Sql.DateAdd(Sql.DateParts.Day, 2, Sql.CurrentTimestamp)
					};

				var values2 = db.SelectQuery(() => new
				{
					Value1 = Sql.DateAdd(Sql.DateParts.Day, 3, Sql.CurrentTimestamp),
					Value2 = Sql.DateAdd(Sql.DateParts.Day, 4, Sql.CurrentTimestamp)
				});

				var queryUnion = values1.Union(values2);

				var query = from t in db.GetTable<SampleClass>()
					select new
					{
						t,
						subQuery = queryUnion.FirstOrDefault()
					};

				var result = query.ToArray();
			}
		}

		[Test]
		public void SubQueryAggregate([DataSources(TestProvName.AllNativeAccess)]
			string context)
		{
			using var db = GetDataContext(context);

			var result = db.SelectQuery(() => new
			{
				Parents  = db.Parent.Count(),
				Children = db.Child.Count()
			}).Single();

			result.Parents.ShouldBe(Parent.Count());
			result.Children.ShouldBe(Child.Count());
		}

		[Test]
		public void JoinTest([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			var data = GenerateData();
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(data))
			{
				var query = from t in db.GetTable<SampleClass>()
					from s in db.SelectQuery(() => new { Key = Sql.AsSql(1), SecondValue = Sql.AsSql(3)}).InnerJoin(s => s.Key == t.Id)
					select new
					{
						t,
						s
					};

				var actual = query.ToArray();

				var expectedQuery = from t in data
					from s in new []{ new { Key = 1, SecondValue = 3}}.Where(s => s.Key == t.Id)
					select new
					{
						t,
						s
					};

				var expected = expectedQuery.ToArray();

				//TODO: Enable when merging new CompareBuilder
				//AreEqual(expected, actual);
			}
		}

		[Test]
		public void JoinScalarTest([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			var data = GenerateData();
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(data))
			{
				var query = from t in db.GetTable<SampleClass>()
					from s in db.SelectQuery(() => Sql.AsSql(1)).InnerJoin(s => s == t.Id)
					select new
					{
						t,
						s
					};

				var actual = query.ToArray();

				var expectedQuery = from t in data
					from s in new[] { 1 }.Where(s => s == t.Id)
					select new
					{
						t,
						s
					};

				var expected = expectedQuery.ToArray();

				//TODO: Enable when merging new CompareBuilder
				//AreEqual(expected, actual);
			}
		}

		private static SampleClass[] GenerateData()
		{
			return Enumerable.Range(1, 1).Select(i => new SampleClass() { Id = i, Value = i * 100 }).ToArray();
		}

		[Test]
		public void FirstTest([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<SampleClass>();
			var values = db.SelectQuery(() => new
			{
				Value1 = Sql.DateAdd(Sql.DateParts.Day, 1, Sql.CurrentTimestamp),
				Value2 = Sql.DateAdd(Sql.DateParts.Day, 2, Sql.CurrentTimestamp)
			}).First();
		}

		[Test]
		public void TestAliasesCollision([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var query = db.Child.Where(child => child.ChildID == -1);
			query.ToArray();
			var sql = query.ToSqlQuery().Sql;
			Assert.That(sql, Does.Contain("child_1"));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4284")]
		public void Select_GroupBy_SelectAgain([DataSources(ProviderName.Firebird25, TestProvName.AllNativeAccess, TestProvName.AllSqlServer2017, ProviderName.SqlCe, TestProvName.AllMySql57, TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var query = db.Person
					.GroupBy(g => g.LastName)
					.Select(group => new
					{
						LastName         = group.Key,
						Count            = group.Count(),
						HighestFirstName = group.Max(x => x.FirstName)
					})
					.Where(summary => summary.Count > 5)
					.Skip(1).Take(1)
					.Select(x => new { Count = Sql.Ext.Count().Over().ToValue(), Value = x });

			query.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2494")]
		public void SelectQueryConditionalInsertSkippedWhenConditionFalse([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<ConditionalInsertTable>();

			var query = db.SelectQuery(() => tb.Any()
				? db.Insert(new ConditionalInsertTable() { Value = 1 }, null, null, null, null, default)
				: 0);

			var res = query.ToArray();
			Assert.That(res[0], Is.Zero);
			res = query.ToArray();
			Assert.That(res[0], Is.Zero);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2494")]
		public void SelectQueryConditionalInsertRunsOnceWhenConditionTrue([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<ConditionalInsertTable>();

			var query = db.SelectQuery(() => !tb.Any()
				? db.Insert(new ConditionalInsertTable() { Value = 1 }, null, null, null, null, default)
				: 0);

			var res = query.ToArray();
			Assert.That(res[0], Is.EqualTo(1));
			res = query.ToArray();
			Assert.That(res[0], Is.Zero);
		}

		[Table]
		sealed class ConditionalInsertTable
		{
			[Column] public int Value { get; set; }
		}

		[ActiveIssue(6363, Configuration = TestProvName.AllNativeAccess, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[False, True]{1}but was",
			Details = "AccessSqlOptimizer.CorrectExistsAndIn drops the Concat operand of a SelectQuery(Any); measured on Access.Ace.OleDb, LibRed skips that rewrite.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6363")]
		// Access: CorrectExistsAndIn drops the Where and Concat of a SelectQuery over Any(); native Access fails, LibRed skips that rewrite, SQLite is the control
		public void SelectQueryAnyKeepsWhereAndSetOperators([IncludeDataSources(true, TestProvName.AllAccess, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);

			// set operator must survive: first Any is false, second is true
			var concat = db
				.SelectQuery(() => db.Child.Any(c => c.ChildID == -1))
				.Concat(db.SelectQuery(() => db.Parent.Any(p => p.ParentID == 1)));

			concat
				.ToArray()
				.OrderBy(x => x)
				.ToArray()
				.ShouldBe([false, true]);

			// Where must survive: the predicate is false, so no rows
			var filtered = db
				.SelectQuery(() => db.Child.Any(c => c.ChildID == -1))
				.Where(x => db.Parent.Any(p => p.ParentID == -1));

			filtered
				.ToArray()
				.ShouldBeEmpty();
		}

		[ActiveIssue(6494, Configuration = TestProvName.AllSybase, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}{ ParentID = 5, A = b }{1}but was",
			Details = "The NULL check on the DefaultIfEmpty SelectQuery source is folded to 'a' for every row; measured on Sybase.Managed.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6494")]
		// Sybase: the NULL check on a DefaultIfEmpty SelectQuery source is folded to a constant; SQLite is the control
		public void DefaultIfEmptyOverCorrelatedSelectQueryNullCheck([IncludeDataSources(true, TestProvName.AllSybase, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from x in db
					.SelectQuery(() => db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => (int?)c.ChildID)
						.FirstOrDefault())
					.DefaultIfEmpty()
				orderby p.ParentID
				select new
				{
					p.ParentID,
					A = x != null ? "a" : "b",
				};

			// expected evaluated over the in-memory model data: 'a' only for parents that have children
			var expected =
				from p in Parent
				orderby p.ParentID
				select new
				{
					p.ParentID,
					A = Child.Any(c => c.ParentID == p.ParentID) ? "a" : "b",
				};

			query
				.ToArray()
				.ShouldBe(expected.ToArray());
		}

		[ActiveIssue(6552, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be null but was",
			Details = "Take(0) is lost under FirstOrDefault over a FROM-less SelectQuery and a row comes back; measured on every local provider.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6552")]
		public void TakeZeroOverSelectQueryWithFirstOrDefault([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var result = db
				.SelectQuery(() => new { X = 1 })
				.Take(0)
				.FirstOrDefault();

			result.ShouldBeNull();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2779")]
		public void FromSqlScalarSimpleValue([DataSources(false,
			TestProvName.AllNativeAccess,
			TestProvName.AllFirebird,
			TestProvName.AllOracle,
			TestProvName.AllSapHana,
			TestProvName.AllDB2
			)] string context)
		{
			using var db = GetDataContext(context);

			var res = db.FromSqlScalar<int>($"SELECT 1 as value").ToArray();

			Assert.That(res, Has.Length.EqualTo(1));
			Assert.That(res[0], Is.EqualTo(1));
		}

		// FromSql<int>("SELECT 1") emits SELECT [t1].[value] FROM (SELECT 1) [t1], naming a column the inner
		// constant never had. Servers that reject it do so at their own stage, so the gate is grouped by that.
		// DuckDB, SqlServer.2022 and PostgreSQL.16 accept it and are deliberately not gated.
		[ActiveIssue(2779, Configuration = TestProvName.AllSQLite, ErrorMessage = "no such column: t1.value",
			Details = "One fragment covers both drivers: System.Data.SQLite reports 'SQL logic error' with this on the next line, Microsoft.Data.Sqlite as 'SQLite Error 1'. Verified on Classic, MS, MPU and MPM.")]
		[ActiveIssue(2779, Configuration = ProviderName.SqlCe,
			ErrorMessage = "Column names must be specified for constants, expressions or aggregate functions when they occur in a FROM sub query.")]
		[ActiveIssue(2779, Configuration = TestProvName.AllClickHouse,
			ErrorMessage = "Identifier 't1.value' cannot be resolved from subquery with name t1",
			Details = "All three drivers surface the same server text under three different exception types, so the message alone is the portable declaration.")]
		[ActiveIssue(2779, Configuration = TestProvName.AllYdb, ErrorTypeName = "Ydb.Sdk.Ado.YdbException",
			ErrorMessage = "Column value is not in source column set")]
		[ActiveIssue(2779, Configurations = [TestProvName.AllNativeAccess, TestProvName.AllSapHana, TestProvName.AllOracle,
			TestProvName.AllFirebird, TestProvName.AllMySql57, ProviderName.DB2],
			Details = "no-declaration: these still fail. Sybase, Informix and the 8.0/MariaDB MySQL servers were dropped once CI exercised them - only 5.7 is left of the MySQL family.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2779")]
		public void FromSqlSimpleValue([DataSources(false)] string context)
		{
			using var db = GetDataContext(context);

			var res = db.FromSql<int>("SELECT 1").ToArray();

			Assert.That(res, Has.Length.EqualTo(1));
			Assert.That(res[0], Is.EqualTo(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2779")]
		public void QuerySimpleValue([DataSources(false, TestProvName.AllDB2, TestProvName.AllFirebird, TestProvName.AllOracle21Minus, TestProvName.AllSapHana)] string context)
		{
			using var db = GetDataContext(context);

			var res = db.Query<int>("SELECT 1").ToArray();

			Assert.That(res, Has.Length.EqualTo(1));
			Assert.That(res[0], Is.EqualTo(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2779")]
		public void FromSqlScalarInSubquery([DataSources(false,
			TestProvName.AllNativeAccess,
			TestProvName.AllFirebird,
			TestProvName.AllOracle,
			TestProvName.AllSapHana,
			TestProvName.AllDB2
			)] string context)
		{
			using var db = GetDataContext(context);

			var res = (from x in db.Person
					  where db.FromSqlScalar<int>($"SELECT 1 as value").Contains(x.ID)
					  select x).ToArray();

			Assert.That(res, Has.Length.EqualTo(1));
			Assert.That(res[0].ID, Is.EqualTo(1));
		}

		// A SelectQuery kept as its own query by AsSubQuery and correlated to sibling sources stays one APPLY that computes the
		// whole expression, read by the parent as a column, or is inlined where APPLY is unsupported or cannot compute it (SAP
		// HANA): as a plain LEFT JOIN it would reference those sources out of scope. Without AsSubQuery it is inlined everywhere.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6326")]
		public void CorrelatedSelectQueryDefaultIfEmpty([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var subQuery =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from error in db.SelectQuery(() =>
						c.ChildID.IsDistinctFrom(p.ParentID * 10 + 1) || p.Value1.IsDistinctFrom(c.ParentID)
							? "bad"
							: null)
					.AsSubQuery()
					.DefaultIfEmpty()
				select new { c.ChildID, Status = error != null ? 5 : 3, Error = error };

			AssertQuery(subQuery);

			// `error` is read twice: once in the APPLY, or once per read where it is inlined
			AssertShape(context, subQuery, "* 10 + 1", withApply: 1, withoutApply: 2);
			AssertApplyCount(context, subQuery, withApply: 1);

			var inlined =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from error in db.SelectQuery(() =>
						c.ChildID.IsDistinctFrom(p.ParentID * 10 + 1) || p.Value1.IsDistinctFrom(c.ParentID)
							? "bad"
							: null)
					.DefaultIfEmpty()
				select new { c.ChildID, Status = error != null ? 5 : 3, Error = error };

			AssertQuery(inlined);
			AssertNoApply(context, inlined);
		}

		// Whatever the expression - a boolean method a member translator translates, a comparison, arithmetic - an AsSubQuery
		// SelectQuery computes its whole projection itself: one APPLY that the parent reads through its column, here twice.
		// Without APPLY the expression is inlined at each read; native Access then rejects the empty FROM-less query left
		// joined, as before this fix.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6326")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "Query input must contain at least one table or query")]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "Query input must contain at least one table or query")]
		public void CorrelatedSelectQueryKeepsProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var translated =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from b in db.SelectQuery(() => c.ChildID.IsDistinctFrom(p.ParentID * 10 + 1))
					.AsSubQuery()
				select new { c.ChildID, Status = b ? 5 : 3, Error = b ? "bad" : null };

			var compared =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from error in db.SelectQuery(() => c.ChildID != p.ParentID * 10 + 1 || p.Value1 != c.ParentID ? "bad" : null)
					.AsSubQuery()
				select new { c.ChildID, Status = error != null ? 5 : 3, Error = error };

			var computed =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from e in db.SelectQuery(() => c.ChildID + p.ParentID * 10 + 1)
					.AsSubQuery()
				select new { c.ChildID, E = e, Twice = e * 2 };

			AssertQuery(translated);
			AssertQuery(compared);
			AssertQuery(computed);

			AssertShape(context, translated, "* 10 + 1", withApply: 1, withoutApply: 2);
			AssertShape(context, compared,   "* 10 + 1", withApply: 1, withoutApply: 2);
			AssertShape(context, computed,   "* 10 + 1", withApply: 1, withoutApply: 2);

			AssertApplyCount(context, translated, withApply: 1);
			AssertApplyCount(context, compared,   withApply: 1);
			AssertApplyCount(context, computed,   withApply: 1);
		}

		// The same projections under DefaultIfEmpty: an OUTER APPLY. As a plain LEFT JOIN the arithmetic one referenced the
		// parent's sources out of scope.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6326")]
		public void CorrelatedSelectQueryKeepsProjectionDefaultIfEmpty([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var translated =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from b in db.SelectQuery(() => c.ChildID.IsDistinctFrom(p.ParentID * 10 + 1))
					.AsSubQuery()
					.DefaultIfEmpty()
				select new { c.ChildID, Status = b ? 5 : 3, Error = b ? "bad" : null };

			var compared =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from error in db.SelectQuery(() => c.ChildID != p.ParentID * 10 + 1 || p.Value1 != c.ParentID ? "bad" : null)
					.AsSubQuery()
					.DefaultIfEmpty()
				select new { c.ChildID, Status = error != null ? 5 : 3, Error = error };

			var computed =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from e in db.SelectQuery(() => c.ChildID + p.ParentID * 10 + 1)
					.AsSubQuery()
					.DefaultIfEmpty()
				select new { c.ChildID, E = e, Twice = e * 2 };

			AssertQuery(translated);
			AssertQuery(compared);
			AssertQuery(computed);

			AssertShape(context, translated, "* 10 + 1", withApply: 1, withoutApply: 2);
			AssertShape(context, compared,   "* 10 + 1", withApply: 1, withoutApply: 2);
			AssertShape(context, computed,   "* 10 + 1", withApply: 1, withoutApply: 2);

			AssertApplyCount(context, translated, withApply: 1);
			AssertApplyCount(context, compared,   withApply: 1);
			AssertApplyCount(context, computed,   withApply: 1);
		}

		// Only a FROM-less query keeps its projection in an APPLY: an AsSubQuery query over a table, correlated only in its
		// filter, is still joined, and its column that reads the parent alone is computed by the parent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6326")]
		public void CorrelatedAsSubQueryOuterOnlyColumnIsJoined([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from x in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => new { c.ChildID, PX = p.ParentID * 3 })
					.AsSubQuery()
				select new { p.ParentID, x.ChildID, x.PX, Again = x.PX + 1 };

			AssertQuery(query);

			if (!context.IsRemote())
			{
				query.ToSqlQuery().Sql
					.ShouldNotContainAny("APPLY", "LATERAL");
			}
		}

		// SQL shape is asserted on the provider families it was measured on; the others check rows only.
		static int? ExpectedShape(string context, int withApply, int withoutApply)
		{
			if (context.IsRemote())
				return null;

			if (context.IsAnyOf(TestProvName.AllSQLite))
				return withoutApply;

			if (context.IsAnyOf(TestProvName.AllSqlServer, TestProvName.AllPostgreSQL93Plus, TestProvName.AllOracle12Plus, TestProvName.AllMySql80, TestProvName.AllFirebird4Plus, TestProvName.AllAccessLibRed))
				return withApply;

			return null;
		}

		static void AssertShape<T>(string context, IQueryable<T> query, string fragment, int withApply, int withoutApply)
		{
			AssertShape(context, () => query.ToSqlQuery().Sql, fragment, withApply, withoutApply);
		}

		static void AssertShape(string context, Func<string> getSql, string fragment, int withApply, int withoutApply)
		{
			if (ExpectedShape(context, withApply, withoutApply) is int expected)
			{
				getSql()
					.ShouldContain(fragment, Exactly.Times(expected));
			}
		}

		static void AssertNoApply<T>(string context, IQueryable<T> query)
		{
			AssertNoApply(context, () => query.ToSqlQuery().Sql);
		}

		static void AssertNoApply(string context, Func<string> getSql)
		{
			if (ExpectedShape(context, 0, 0) != null)
			{
				getSql()
					.ShouldNotContainAny("APPLY", "LATERAL");
			}
		}

		// APPLY / LATERAL joins: the given number where the provider has them, none where it has not
		static void AssertApplyCount<T>(string context, IQueryable<T> query, int withApply)
		{
			if (ExpectedShape(context, withApply, 0) is int expected)
			{
				var sql     = query.ToSqlQuery().Sql;
				var applies = sql.Split(["APPLY", "LATERAL"], StringSplitOptions.None).Length - 1;

				applies.ShouldBe(expected);
			}
		}

		// the table name as the provider quotes it, so neither a ChildID column nor the GrandChild table counts as Child
		static string QuotedTable<T>(IDataContext db)
			where T : class
		{
			return db
				.CreateSqlBuilder()
				.ConvertInline(db.GetTable<T>().TableName, ConvertType.NameToQueryTable);
		}

		// A `let` over an OUTER APPLY of a FROM-less anchor: the search subquery must run once, not once per use of the `let`.
		// Oracle 11, Sybase and Informix cannot translate the limited correlated source; SAP HANA rejects the nested LATERAL, with and
		// without this fix.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsCannotBeConverted(TestProvName.AllOracle11, TestProvName.AllSybase, ProviderName.InformixDB2)]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "nested LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "nested LATERAL")]
		public void LetOverApplyInFromlessQueryIsNotCopied([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Child = (
						from _ in db.SelectQuery(() => 1)
						from c in db.Child
							.Where(c => c.ParentID == p.ParentID)
							.Take(1)
							.DefaultIfEmpty()
						let hasChild = Sql.ToNullable(c.ChildID) != null
						select new
						{
							A = hasChild ? "a" : "b",
							B = hasChild ? "c" : "d",
						}
					)
					.Single(),
				};

			// not AssertQuery: its expected side sends the FROM-less body to the database, and native Access rejects that SQL
			var expected =
				from p in Parent
				let hasChild = Child.Any(c => c.ParentID == p.ParentID)
				select new
				{
					p.ParentID,
					Child = new
					{
						A = hasChild ? "a" : "b",
						B = hasChild ? "c" : "d",
					},
				};

			AreEqual(expected, query);

			// without APPLY a multi-column Single() in a projection needs one scalar subquery per column
			AssertShape(context, query, QuotedTable<Child>(db), withApply: 1, withoutApply: 2);
			AssertNoApply(context, query);
		}

		// The same body with DISTINCT: over a one-row source it changes nothing, so the body is lifted the same way.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsCannotBeConverted(TestProvName.AllOracle11, TestProvName.AllSybase, ProviderName.InformixDB2)]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "nested LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "nested LATERAL")]
		public void LetOverApplyInFromlessDistinctQueryIsNotCopied([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Child = (
						from _ in db.SelectQuery(() => 1)
						from c in db.Child
							.Where(c => c.ParentID == p.ParentID)
							.Take(1)
							.DefaultIfEmpty()
						let hasChild = Sql.ToNullable(c.ChildID) != null
						select new
						{
							A = hasChild ? "a" : "b",
							B = hasChild ? "c" : "d",
						}
					)
					.Distinct()
					.Single(),
				};

			// not AssertQuery: its expected side sends the FROM-less body to the database, and native Access rejects that SQL
			var expected =
				from p in Parent
				let hasChild = Child.Any(c => c.ParentID == p.ParentID)
				select new
				{
					p.ParentID,
					Child = new
					{
						A = hasChild ? "a" : "b",
						B = hasChild ? "c" : "d",
					},
				};

			AreEqual(expected, query);

			AssertShape(context, query, QuotedTable<Child>(db), withApply: 1, withoutApply: 2);
			AssertNoApply(context, query);
		}

		// The same body through FirstOrDefault(): an OUTER APPLY with TAKE 1 whose body is never empty, lifted the same way.
		// Oracle 11, Sybase and Informix cannot translate the limited correlated source; SAP HANA rejects the nested LATERAL; on
		// SQLite, MariaDB, DB2, Firebird 3 and PostgreSQL 9.2 linq2db renders invalid SQL for this body - with and without this fix.
		// Native Access has no subquery in a SELECT without FROM.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsCannotBeConverted(TestProvName.AllOracle11, TestProvName.AllSybase, ProviderName.InformixDB2)]
		[ThrowsForProvider("Npgsql.PostgresException", ProviderName.PostgreSQL92, ErrorMessage = "invalid reference to FROM-clause entry")]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "nested LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "nested LATERAL")]
		[ThrowsForProvider("Microsoft.Data.Sqlite.SqliteException", ProviderName.SQLiteMS, ErrorMessage = "no such column")]
		[ThrowsForProvider("System.Data.SQLite.SQLiteException", TestProvName.AllSQLiteClassic, ErrorMessage = "no such column")]
		[ThrowsForProvider("MySqlConnector.MySqlException", TestProvName.AllMariaDB, ErrorMessage = "SQL syntax")]
		[ThrowsForProvider("IBM.Data.Db2.DB2Exception", TestProvName.AllDB2, ErrorMessage = "SQL0104N")]
		[ThrowsForProvider("FirebirdSql.Data.FirebirdClient.FbException", ProviderName.Firebird3, ErrorMessage = "Dynamic SQL Error")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ErrorMessage = ErrorHelper.Error_Subquery_in_Fromless_Select)]
		public void LetOverOuterApplyInFromlessQueryIsNotCopied([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Child = (
						from _ in db.SelectQuery(() => 1)
						from c in db.Child
							.Where(c => c.ParentID == p.ParentID)
							.Take(1)
							.DefaultIfEmpty()
						let hasChild = Sql.ToNullable(c.ChildID) != null
						select new
						{
							A = hasChild ? "a" : "b",
							B = hasChild ? "c" : "d",
						}
					)
					.FirstOrDefault(),
				};

			AssertQuery(query);
			AssertShape(context, query, QuotedTable<Child>(db), withApply: 1, withoutApply: 2);
			AssertNoApply(context, query);
		}

		// The same source behind a `let` used once is still merged into its consumer.
		// Oracle 11 and Sybase cannot translate the limited correlated source; SAP HANA rejects the nested LATERAL, with and without this fix.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsCannotBeConverted(TestProvName.AllOracle11, TestProvName.AllSybase)]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "nested LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "nested LATERAL")]
		public void LetOverApplyInFromlessQueryUsedOnceIsMerged([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Child = (
						from _ in db.SelectQuery(() => 1)
						from c in db.Child
							.Where(c => c.ParentID == p.ParentID)
							.Take(1)
							.DefaultIfEmpty()
						let hasChild = Sql.ToNullable(c.ChildID) != null
						select hasChild ? "a" : "b"
					)
					.Single(),
				};

			// not AssertQuery: its expected side sends the FROM-less body to the database, and native Access rejects that SQL
			var expected =
				from p in Parent
				select new
				{
					p.ParentID,
					Child = Child.Any(c => c.ParentID == p.ParentID) ? "a" : "b",
				};

			AreEqual(expected, query);

			AssertShape(context, query, "SELECT", withApply: 2, withoutApply: 2);
		}

		// SAP HANA rejects the nested LATERAL; Sybase returns a constant for the NULL check - with and without this fix.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "nested LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "nested LATERAL")]
		[ActiveIssue(6494, Configuration = TestProvName.AllSybase)]
		public void CorrelatedSelectQuerySourceUsedTwiceIsNotCopied([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from x in db
					.SelectQuery(() => db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => (int?)c.ChildID)
						.FirstOrDefault())
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					A = x != null ? "a" : "b",
					B = x != null ? "c" : "d",
				};

			AssertQuery(query);
			AssertShape(context, query, QuotedTable<Child>(db), withApply: 1, withoutApply: 1);
			AssertNoApply(context, query);
		}

		// The same source with two columns, one of them used twice.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsRequiresCorrelatedSubquery]
		public void CorrelatedMultiColumnSelectQuerySourceUsedTwiceIsNotCopied([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from x in db
					.SelectQuery(() => new
					{
						Max = db.Child
							.Where(c => c.ParentID == p.ParentID)
							.Max(c => (int?)c.ChildID),
						Min = db.Child
							.Where(c => c.ParentID == p.ParentID)
							.Min(c => (int?)c.ChildID),
					})
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					A = x.Max != null ? "a" : "b",
					B = x.Max != null ? "c" : "d",
					x.Min,
				};

			AssertQuery(query);
			AssertShape(context, query, "MAX(", withApply: 1, withoutApply: 1);
			AssertNoApply(context, query);

			query
				.GetSelectQuery()
				.Select.Columns.Count
				.ShouldBe(4);
		}

		// Sybase cannot translate the correlated source; SAP HANA rejects the nested LATERAL, with and without this fix.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsCannotBeConverted(TestProvName.AllSybase)]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "nested LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "nested LATERAL")]
		public void CorrelatedSelectQueryCrossSourceUsedTwiceIsNotCopied([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from x in db.SelectQuery(() => db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.FirstOrDefault())
				select new
				{
					p.ParentID,
					A = x != null ? "a" : "b",
					B = x != null ? "c" : "d",
				};

			AssertQuery(query);
			AssertShape(context, query, QuotedTable<Child>(db), withApply: 1, withoutApply: 1);
			AssertNoApply(context, query);
		}

		// A table source projecting a correlated subquery, the projected column used twice.
		// Oracle 11, Sybase and Informix cannot translate the limited correlated source; SAP HANA rejects the nested LATERAL, with and
		// without this fix.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsCannotBeConverted(TestProvName.AllOracle11, TestProvName.AllSybase, ProviderName.InformixDB2)]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "nested LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "nested LATERAL")]
		public void CorrelatedColumnOfTableCrossSourceUsedTwiceIsNotCopied([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
					.Where(c => c.ParentID > 2)
					.Select(c => new
					{
						c.ChildID,
						GrandChildID = db.GrandChild
							.Where(gc => gc.ParentID == p.ParentID)
							.Select(gc => gc.GrandChildID)
							.FirstOrDefault(),
					})
				select new
				{
					p.ParentID,
					c.ChildID,
					A = c.GrandChildID != null ? "a" : "b",
					B = c.GrandChildID != null ? "c" : "d",
				};

			AssertQuery(query);
			AssertShape(context, query, QuotedTable<GrandChild>(db), withApply: 1, withoutApply: 1);
			AssertNoApply(context, query);
		}

		// A filtered FROM-less source holding a correlated subquery, the value used twice.
		// Oracle 11, Sybase and Informix cannot translate the limited correlated source; SAP HANA rejects the nested LATERAL; Access
		// (Jet, ACE) rejects the subquery in the join condition - with and without this fix.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsCannotBeConverted(TestProvName.AllOracle11, TestProvName.AllSybase, ProviderName.InformixDB2)]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "nested LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "nested LATERAL")]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "in query expression")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "in query expression")]
		public void FilteredCorrelatedSelectQueryCrossSourceUsedTwiceIsNotCopied([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from x in db
					.SelectQuery(() => db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => (int?)c.ChildID)
						.FirstOrDefault())
					.Where(v => v != null)
				select new
				{
					p.ParentID,
					A = x > 20 ? "a" : "b",
					B = x > 30 ? "c" : "d",
				};

			AssertQuery(query);
			AssertShape(context, query, QuotedTable<Child>(db), withApply: 1, withoutApply: 2);
			AssertNoApply(context, query);
		}

		// The cross source inside a column subquery, correlated with the outer query's row. Oracle 11 and Informix reject the outer
		// reference two levels down, SAP HANA the correlated projection in LATERAL, and Sybase cannot translate the limited
		// subquery - with and without this fix.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsCannotBeConverted(TestProvName.AllSybase)]
		[ThrowsForProvider("Oracle.ManagedDataAccess.Client.OracleException", ProviderName.Oracle11Managed, ErrorMessage = "ORA-00904")]
		[ThrowsForProvider("IBM.Data.Db2.DB2Exception", ProviderName.InformixDB2, ErrorMessage = "not found in any table")]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "correlated projection in LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "correlated projection in LATERAL")]
		public void CorrelatedSelectQueryInColumnSubqueryUsedTwiceIsNotCopied([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Value = (
						from c in db.Child.Where(c => c.ParentID == p.ParentID)
						from x in db.SelectQuery(() => db.GrandChild
							.Where(g => g.ParentID == p.ParentID)
							.Max(g => (int?)g.GrandChildID))
						select x + x
					)
					.FirstOrDefault(),
				};

			AssertQuery(query);

			// without APPLY the copies stay: Access and Oracle 11 cannot convert the correlated derived table in the column subquery
			AssertShape(context, query, QuotedTable<GrandChild>(db), withApply: 1, withoutApply: 2);
			AssertNoApply(context, query);
		}

		// A table-backed source whose subquery column a SelectMany body reads twice: no FROM-less source is involved, so the
		// body stays a join, not an APPLY.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsRequiresCorrelatedSubquery]
		public void TableSourceSubqueryColumnUsedTwiceInApplyBodyIsJoined([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in (
					from c in db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => new { c.ChildID, Count = db.GrandChild.Count(g => g.ChildID == c.ChildID) })
					from g in db.GrandChild.Where(g => g.ChildID == c.ChildID)
					select new { A = c.Count + g.GrandChildID, B = c.Count * 2 }
				)
				select new { p.ParentID, r.A, r.B };

			AssertQuery(query);
			AssertNoApply(context, query);
		}

		// The column subquery's body of CorrelatedSelectQueryInColumnSubqueryUsedTwiceIsNotCopied as a SelectMany source: it has
		// many rows per parent, so it stays a join instead of an APPLY around one copy.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsRequiresCorrelatedSubquery]
		public void CorrelatedSelectQueryInSelectManyBodyUsedTwiceIsJoined([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in (
					from c in db.Child.Where(c => c.ParentID == p.ParentID)
					from x in db.SelectQuery(() => db.GrandChild
						.Where(g => g.ParentID == p.ParentID)
						.Max(g => (int?)g.GrandChildID))
					select new { c.ChildID, Value = x + x }
				)
				select new { p.ParentID, r.ChildID, r.Value };

			AssertQuery(query);
			AssertNoApply(context, query);
		}

		// The same body under DISTINCT, which a derived table inside the body cannot be merged through: a provider without APPLY
		// needs the copies to make it a join. SAP HANA rejects the correlated projection in LATERAL, with and without this fix.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "correlated projection in LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "correlated projection in LATERAL")]
		public void CorrelatedSelectQueryInDistinctBodyUsedTwice([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in (
					from c in db.Child.Where(c => c.ParentID == p.ParentID)
					from x in db.SelectQuery(() => db.GrandChild
						.Where(g => g.ParentID == p.ParentID)
						.Max(g => (int?)g.GrandChildID))
					select new { c.ParentID, Value = x + x }
				)
				.Distinct()
				select new { p.ParentID, r.Value };

			AssertQuery(query);
		}

		// The same body in EXISTS: a derived table there would read the outer query's row, which MariaDB, DB2 and Access LibRed reject.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsRequiresCorrelatedSubquery]
		public void CorrelatedSelectQueryInExistsUsedTwice([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Where(p => (
					from c in db.Child.Where(c => c.ParentID == p.ParentID)
					from x in db.SelectQuery(() => db.GrandChild
						.Where(g => g.ParentID == p.ParentID)
						.Max(g => (int?)g.GrandChildID))
					select x + x
				)
				.Any(v => v > 5));

			AssertQuery(query);
		}

		// The same body behind a one-row first source: the body still has many rows, so it stays a join.
		// Sybase cannot translate the limited source, with and without this fix.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsCannotBeConverted(TestProvName.AllSybase)]
		public void CorrelatedSelectQueryInSelectManyBodyAfterTakeIsJoined([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in (
					from t in db.Child
						.OrderBy(c => c.ChildID)
						.Take(1)
					from c in db.Child.Where(c => c.ParentID == p.ParentID)
					from x in db.SelectQuery(() => db.GrandChild
						.Where(g => g.ParentID == p.ParentID)
						.Max(g => (int?)g.GrandChildID))
					select new { First = t.ChildID, c.ChildID, Value = x + x }
				)
				select new { p.ParentID, r.First, r.ChildID, r.Value };

			AssertQuery(query);
			AssertNoApply(context, query);
		}

		// The same body under Single(): a subquery Single() carries no TAKE, so the body is not limited to one row and
		// stays a join.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsRequiresCorrelatedSubquery]
		public void CorrelatedSelectQueryInSingleBodyUsedTwiceIsJoined([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				where db.Child.Any(c => c.ChildID == p.ParentID * 10 + 1)
				let r = (
					from c in db.Child.Where(c => c.ChildID == p.ParentID * 10 + 1)
					from x in db.SelectQuery(() => db.GrandChild
						.Where(g => g.ParentID == p.ParentID)
						.Max(g => (int?)g.GrandChildID))
					select new { A = x + 1, B = x * 2 }
				)
				.Single()
				select new { p.ParentID, r.A, r.B };

			AssertQuery(query);
			AssertNoApply(context, query);
		}

		// LetOverApplyInFromlessQueryIsNotCopied's query as an INSERT source: an APPLY of the INSERT's own query is not
		// lifted, so its FROM-less source is merged into the body as usual instead of keeping the APPLY around one copy.
		// Oracle 11, Sybase, ClickHouse and YDB cannot translate the limited correlated source; SAP HANA rejects the nested LATERAL,
		// with and without this fix.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsCannotBeConverted(TestProvName.AllOracle11, TestProvName.AllSybase, TestProvName.AllClickHouse, TestProvName.AllYdb)]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "nested LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "nested LATERAL")]
		public void LetOverApplyInFromlessInsertSourceKeepsNoApply([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var target = db.CreateLocalTable<Parent>("InsertedParent");

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Child = (
						from _ in db.SelectQuery(() => 1)
						from c in db.Child
							.Where(c => c.ParentID == p.ParentID)
							.Take(1)
							.DefaultIfEmpty()
						let hasChild = Sql.ToNullable(c.ChildID) != null
						select new
						{
							A = hasChild ? 1 : 2,
							B = hasChild ? 10 : 20,
						}
					)
					.Single(),
				};

			query.Insert(target, r => new Parent { ParentID = r.ParentID, Value1 = r.Child.A + r.Child.B });

			AssertNoApply(context, () => LastQuery!);

			var expected =
				from p in Parent
				let hasChild = Child.Any(c => c.ParentID == p.ParentID)
				select new { p.ParentID, Value1 = (int?)(hasChild ? 11 : 22) };

			AreEqual(expected, target.Select(t => new { t.ParentID, t.Value1 }));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		public void JoinedSelectQuerySourceUsedTwiceIsNotCopied([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from x in db.SelectQuery(() => db.Child.Max(c => (int?)c.ChildID))
				select new
				{
					p.ParentID,
					A = x + p.ParentID,
					B = x * p.Value1,
				};

			AssertQuery(query);
			AssertShape(context, query, QuotedTable<Child>(db), withApply: 1, withoutApply: 1);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		public void JoinedSelectQueryDefaultIfEmptySourceUsedTwiceIsNotCopied([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from x in db
					.SelectQuery(() => db.Child.Max(c => (int?)c.ChildID))
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					A = x + p.ParentID,
					B = x * p.Value1,
				};

			AssertQuery(query);
			AssertShape(context, query, QuotedTable<Child>(db), withApply: 1, withoutApply: 1);
		}

		// A FROM-less source referenced once is still merged into its consumer.
		// SAP HANA rejects the nested LATERAL; Sybase returns a constant for the NULL check - with and without this fix.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "nested LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "nested LATERAL")]
		[ActiveIssue(6494, Configuration = TestProvName.AllSybase)]
		public void SelectQuerySourceUsedOnceIsMerged([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var projected =
				from p in db.Parent
				from x in db
					.SelectQuery(() => db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => (int?)c.ChildID)
						.FirstOrDefault())
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					A = x != null ? "a" : "b",
				};

			AssertQuery(projected);
			AssertSelects(context, projected, withApply: 2, withoutApply: 2);

			var ordered =
				from p in db.Parent
				from x in db
					.SelectQuery(() => db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => (int?)c.ChildID)
						.FirstOrDefault())
					.DefaultIfEmpty()
				orderby x, p.ParentID
				select p.ParentID;

			AssertQuery(ordered);
			AssertSelects(context, ordered, withApply: 2, withoutApply: 2, accessLibRed: 3);

			var filtered =
				from p in db.Parent
				from x in db
					.SelectQuery(() => db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => (int?)c.ChildID)
						.FirstOrDefault())
					.DefaultIfEmpty()
				where x == null
				select p.ParentID;

			AssertQuery(filtered);
			AssertSelects(context, filtered, withApply: 2, withoutApply: 2, accessLibRed: 3);

			var behindLet =
				from p in db.Parent
				from x in db
					.SelectQuery(() => db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => (int?)c.ChildID)
						.FirstOrDefault())
					.DefaultIfEmpty()
				let y = x
				select new
				{
					p.ParentID,
					A = y != null ? "a" : "b",
				};

			AssertQuery(behindLet);
			AssertSelects(context, behindLet, withApply: 2, withoutApply: 2, accessLibRed: 3);

			var crossApplied =
				from p in db.Parent
				from x in db.SelectQuery(() => db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.FirstOrDefault())
				select new
				{
					p.ParentID,
					A = x != null ? "a" : "b",
				};

			AssertQuery(crossApplied);
			AssertSelects(context, crossApplied, withApply: 2, withoutApply: 2);

			static void AssertSelects<T>(string context, IQueryable<T> query, int withApply, int withoutApply, int? accessLibRed = null)
			{
				// Access LibRed wraps a source read in ORDER BY, a predicate or behind a `let` in a derived table, with and without this fix
				if (accessLibRed != null && context.IsAnyOf(TestProvName.AllAccessLibRed))
					withApply = accessLibRed.Value;

				AssertShape(context, query, "SELECT", withApply, withoutApply);
			}
		}

		// A FROM-less source holding no subquery is still merged into every use.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		public void SelectQuerySourceWithoutSubqueryIsMerged([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from x in db
					.SelectQuery(() => p.Value1 + 1)
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					A = x,
					B = x * 2,
				};

			AssertQuery(query);
			AssertShape(context, query, "SELECT", withApply: 1, withoutApply: 1);
		}
	}
}
