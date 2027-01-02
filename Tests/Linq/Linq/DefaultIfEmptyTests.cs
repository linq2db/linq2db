using System.Linq;

using LinqToDB;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	public class DefaultIfEmptyTests : TestBase
	{
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		public void WithoutDefault([DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse, TestProvName.AllInformix, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);

			var children = db.Child
				.Take(0)
				.DefaultIfEmpty()
				.ToList();

			children.Count.ShouldBe(1);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		public void WithDefault([DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse, TestProvName.AllInformix, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);

			var defaultValue = new Child{ Parent1 = new Parent1()};

			var children = db.Child
				.Take(0)
				.DefaultIfEmpty(defaultValue)
				.ToList();

			children.Count.ShouldBe(1);

			children[0].Parent1.ShouldBeSameAs(defaultValue.Parent1);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllMySql57, TestProvName.AllOracle11, TestProvName.AllMariaDB, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void WithDefaultInSubquery([DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent.LoadWith(p => p.Children)
				select new
				{
					Sum = p.Children.DefaultIfEmpty(new Child { ParentID = -100 })
						.Select(c => c.ParentID)
						.Sum()
				};

			AssertQuery(query);
		}

		[Test]
		public void WithDefaultInSelectMany([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent.LoadWith(p => p.Children)
				from c in p.Children.DefaultIfEmpty(new Child { ChildID = -100 })
				select new { Parent = p.ParentID, Child = c }
				into s
				where s.Child.ChildID < 0
				select s;

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6535")]
		public void DefaultIfEmptyCapturedValueWhereNull([DataSources(true)] string context)
		{
			int? local = 77;

			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from v in db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => local)
					.DefaultIfEmpty()
				where v == null
				select new { c.ChildID };

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6539")]
		public void DefaultIfEmptyValueComputedFromOuterSourceIsNullOnMissingRow([DataSources(true)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from v in db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => p.Value1 + 1)
					.DefaultIfEmpty()
				select new { c.ChildID, V = v };

			AssertQuery(query);
		}

		[ActiveIssue(6799, ErrorMessage = "property Count equal to 17{0}But was:  18",
			Details = "The parent without children is returned with K = 1. Measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6799")]
		public void DefaultIfEmptyLiteralBehindRowCheckIsNullOnMissingRow([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var sub =
				from p in db.Parent
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
				select new { p.ParentID, K = c == null ? (int?)null : 1 };

			var query =
				from p in db.Parent
				from d in sub
					.Where(d => d.ParentID == p.ParentID)
					.DefaultIfEmpty()
				where d.K != null
				select new { p.ParentID, d.K };

			AssertQuery(query);
		}

		[ActiveIssue(6799, ErrorMessage = "{ ParentID = 5, K =  } <> { ParentID = {0}Expected: 0{1}But was:  1",
			Details = "The parent without children reads K = 1 instead of NULL. Measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6799")]
		public void DefaultIfEmptyLiteralBehindRowCheckReadsNullOnMissingRow([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var sub =
				from p in db.Parent
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
				select new { p.ParentID, K = c == null ? (int?)null : 1 };

			var query =
				from p in db.Parent
				from d in sub
					.Where(d => d.ParentID == p.ParentID)
					.DefaultIfEmpty()
				select new { p.ParentID, d.K };

			AssertQuery(query);
		}

		[ActiveIssue(6799, ErrorMessage = "property Count equal to 1{0}But was:  0",
			Details = "The parent without children is not returned. Measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6799")]
		public void DefaultIfEmptyLiteralBehindRowCheckMatchesNullFilter([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var sub =
				from p in db.Parent
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
				select new { p.ParentID, K = c == null ? (int?)null : 1 };

			var query =
				from p in db.Parent
				from d in sub
					.Where(d => d.ParentID == p.ParentID)
					.DefaultIfEmpty()
				where d.K == null
				select new { p.ParentID, d.K };

			AssertQuery(query);
		}

		[ActiveIssue(6799, ErrorMessage = "{ ParentID = 5, K = 0 } <> { ParentID = {0}Expected: 0{1}But was:  1",
			Details = "The parent without children reads K = 1 instead of 0. Measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6799")]
		public void DefaultIfEmptyNonNullLiteralsBehindRowCheckFollowMissingRow([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var sub =
				from p in db.Parent
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
				select new { p.ParentID, K = c == null ? 0 : 1 };

			var query =
				from p in db.Parent
				from d in sub
					.Where(d => d.ParentID == p.ParentID)
					.DefaultIfEmpty()
				select new { p.ParentID, d.K };

			AssertQuery(query);
		}

		[ActiveIssue(6799, ErrorMessage = "property Count equal to 17{0}But was:  18",
			Details = "The parent without children is returned with K = 1. Measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6799")]
		public void DefaultIfEmptyCapturedValueBehindRowCheckIsNullOnMissingRow([DataSources] string context)
		{
			var one = 1;

			using var db = GetDataContext(context);

			var sub =
				from p in db.Parent
				from k in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => new { K = one })
					.DefaultIfEmpty()
				select new { p.ParentID, K = k == null ? (int?)null : k.K };

			var query =
				from p in db.Parent
				from d in sub
					.Where(d => d.ParentID == p.ParentID)
					.DefaultIfEmpty()
				where d.K != null
				select new { p.ParentID, d.K };

			AssertQuery(query);
		}

		[ActiveIssue(6799, ErrorMessage = "property Count equal to 17{0}But was:  18",
			Details = "The parent without children is returned with K = 1. Measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6799")]
		public void DefaultIfEmptyLiteralBehindRowCheckIsNullOnMissingRowOfGroupJoin([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var sub =
				from p in db.Parent
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
				select new { p.ParentID, K = c == null ? (int?)null : 1 };

			var query =
				from p in db.Parent
				join d in sub on p.ParentID equals d.ParentID into g
				from d in g.DefaultIfEmpty()
				where d.K != null
				select new { p.ParentID, d.K };

			AssertQuery(query);
		}

		[ActiveIssue(6799, ErrorMessage = "property Count equal to 17{0}But was:  18",
			Details = "The parent without children is returned with K = 1. Measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6799")]
		public void ConstantKeepsNullGuardInNestedDefaultIfEmpty([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var sub =
				from p in db.Parent
				from k in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => new { K = 1 })
					.DefaultIfEmpty()
				select new { p.ParentID, K = k == null ? (int?)null : k.K };

			var query =
				from p in db.Parent
				from d in sub
					.Where(d => d.ParentID == p.ParentID)
					.DefaultIfEmpty()
				where d.K != null
				select new { p.ParentID, d.K };

			AssertQuery(query);
		}

		sealed class JoinedParent
		{
			[PrimaryKey] public int Id { get; set; }
			public int V { get; set; }

			public static readonly JoinedParent[] Data =
			[
				new() { Id = 1, V = 1 },
				new() { Id = 2, V = 2 },
				new() { Id = 3, V = 3 },
			];
		}

		sealed class JoinedChild
		{
			[PrimaryKey] public int ChildId  { get; set; }
			public int ParentId { get; set; }
			public int K        { get; set; }

			public static readonly JoinedChild[] Data =
			[
				new() { ChildId = 11, ParentId = 1, K = 5  },
				new() { ChildId = 12, ParentId = 1, K = 50 },
				new() { ChildId = 13, ParentId = 3, K = 5  },
			];
		}

		[ActiveIssue(6922, ErrorMessage = "property Count equal to 1{0}But was:  3",
			Details = "The parents without a matching child are returned although the filter excludes them. Measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6922")]
		public void WhereAfterDefaultIfEmptyOfGroupAppliesToJoinedRows([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(JoinedParent.Data);
			using var children = db.CreateLocalTable(JoinedChild.Data);

			var query =
				from p in parents
				join c in children on p.Id equals c.ParentId into g
				from c in g
					.DefaultIfEmpty()
					.Where(c => c != null && c.K > 10)
				select new { p.Id, ChildId = c == null ? -1 : c.ChildId };

			AssertQuery(query);
		}

		// Control of JoinInnerDefaultIfEmptyInsideSelectManyKeepsOuterRows: the same Join outside a SelectMany
		// Native Access refuses an ON condition that reads one side only: JOIN expression not supported
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_Join_Without_Condition)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6923")]
		public void JoinInnerDefaultIfEmptyKeepsOuterRows([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(JoinedParent.Data);
			using var children = db.CreateLocalTable(JoinedChild.Data);

			var query = parents
				.Join(
					children
						.Where(c => c.ParentId == 77)
						.DefaultIfEmpty(),
					o => 1,
					c => 1,
					(o, c) => new { o.V, ChildId = c == null ? -1 : c.ChildId });

			AssertQuery(query);
		}

		// Native Access refuses an ON condition that reads one side only: JOIN expression not supported
		// YDB is left out: it refuses the LEFT JOIN of the control, which the corrected query needs too
		[ActiveIssue(6923, Configurations = [TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSqlCe, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllSybase],
			ErrorMessage = "property Count equal to 3{0}But was:  0",
			Details = "No row is returned instead of one per parent. Measured on every local provider of this test; the other versions and clients are not measured. A refusal turns this red too")]
		[ActiveIssue(6923, Configuration = TestProvName.AllAccessLibRed, ErrorMessage = "mismatched input '(' expecting <EOF>",
			Details = "The inner join is sent as a CROSS JOIN that LibRed cannot parse; it runs the LEFT JOIN of the control. Measured on Access.LibRed.Accdb; the mdb file was not run. A refusal turns this red too")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6923")]
		public void JoinInnerDefaultIfEmptyInsideSelectManyKeepsOuterRows([DataSources(TestProvName.AllNativeAccess, TestProvName.AllYdb)] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(JoinedParent.Data);
			using var children = db.CreateLocalTable(JoinedChild.Data);

			var query =
				from p in parents
				from x in parents
					.Where(o => o.Id == p.Id)
					.Join(
						children
							.Where(c => c.ParentId == 77)
							.DefaultIfEmpty(),
						o => 1,
						c => 1,
						(o, c) => new { o.V, ChildId = c == null ? -1 : c.ChildId })
				select new { p.Id, x.V, x.ChildId };

			AssertQuery(query);
		}

		[ActiveIssue(6923, ErrorMessage = "property Count equal to 4{0}But was:  3",
			Details = "The parent without children is lost. Measured on every local provider except YDB, which refuses the query. A refusal turns this red too")]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6923")]
		public void JoinCorrelatedInnerDefaultIfEmptyInsideSelectManyKeepsOuterRows([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(JoinedParent.Data);
			using var children = db.CreateLocalTable(JoinedChild.Data);

			var query =
				from p in parents
				from x in parents
					.Where(o => o.Id == p.Id)
					.Join(
						children
							.Where(c => c.ParentId == p.Id)
							.DefaultIfEmpty(),
						o => 1,
						c => 1,
						(o, c) => new { o.V, ChildId = c == null ? -1 : c.ChildId })
				select new { p.Id, x.V, x.ChildId };

			AssertQuery(query);
		}

		sealed class ValueParent
		{
			[PrimaryKey] public int Id { get; set; }

			public static readonly ValueParent[] Data =
			[
				new() { Id = 1 },
				new() { Id = 2 },
				new() { Id = 3 },
			];
		}

		sealed class ValueChild
		{
			[PrimaryKey] public int Id       { get; set; }
			public int ParentId { get; set; }

			public static readonly ValueChild[] Data =
			[
				new() { Id = 11, ParentId = 1 },
				new() { Id = 12, ParentId = 1 },
				new() { Id = 21, ParentId = 2 },
			];
		}

		// Control of EqualityConditionOnDefaultIfEmptyValueKeepsUnmatchedRow: the forms that the report has right
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6945")]
		public void DefaultIfEmptyValueIsReturnedForUnmatchedRow([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(ValueParent.Data);
			using var children = db.CreateLocalTable(ValueChild.Data);

			AssertQuery(
				from p in parents
				from x in children
					.Where(c => c.ParentId == p.Id)
					.Select(c => c.Id)
					.DefaultIfEmpty()
				select new { p.Id, x });

			AssertQuery(
				from p in parents
				from x in children
					.Where(c => c.ParentId == p.Id)
					.Select(c => c.Id)
					.DefaultIfEmpty()
				select new { p.Id, x = x + 1 });

			AssertQuery(
				from p in parents
				from x in children
					.Where(c => c.ParentId == p.Id)
					.Select(c => c.Id)
					.DefaultIfEmpty()
				where x != 11
				select new { p.Id, x });

			AssertQuery(
				from p in parents
				from x in children
					.Where(c => c.ParentId == p.Id)
					.Select(c => c.Id)
					.DefaultIfEmpty(0)
				where x == 0
				select new { p.Id, x });
		}

		[ActiveIssue(6945, ErrorMessage = "property Count equal to 1{0}But was:  0",
			Details = "The parent without children is lost. Measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6945")]
		public void EqualityConditionOnDefaultIfEmptyValueKeepsUnmatchedRow([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(ValueParent.Data);
			using var children = db.CreateLocalTable(ValueChild.Data);

			var query =
				from p in parents
				from x in children
					.Where(c => c.ParentId == p.Id)
					.Select(c => c.Id)
					.DefaultIfEmpty()
				where x == 0
				select new { p.Id, x };

			AssertQuery(query);
		}

		[ActiveIssue(6945, ErrorMessage = "property Count equal to 1{0}But was:  0",
			Details = "The parent without children is lost. Measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6945")]
		public void RangeConditionOnDefaultIfEmptyValueKeepsUnmatchedRow([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(ValueParent.Data);
			using var children = db.CreateLocalTable(ValueChild.Data);

			var query =
				from p in parents
				from x in children
					.Where(c => c.ParentId == p.Id)
					.Select(c => c.Id)
					.DefaultIfEmpty()
				where x < 5
				select new { p.Id, x };

			AssertQuery(query);
		}

		[ActiveIssue(6945, ErrorMessage = "property Count equal to 1{0}But was:  0",
			Details = "The parent without children is lost. Measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6945")]
		public void ComputedConditionOnDefaultIfEmptyValueKeepsUnmatchedRow([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(ValueParent.Data);
			using var children = db.CreateLocalTable(ValueChild.Data);

			var query =
				from p in parents
				from x in children
					.Where(c => c.ParentId == p.Id)
					.Select(c => c.Id)
					.DefaultIfEmpty()
				where x + 1 == 1
				select new { p.Id, x };

			AssertQuery(query);
		}

		[ActiveIssue(6945, ErrorMessage = "property Count equal to 1{0}But was:  0",
			Details = "The parent without children is lost. Measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6945")]
		public void ConditionOnDefaultIfEmptyValueOfGroupKeepsUnmatchedRow([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(ValueParent.Data);
			using var children = db.CreateLocalTable(ValueChild.Data);

			var query =
				from p in parents
				join c in children on p.Id equals c.ParentId into g
				from x in g
					.Select(c => c.Id)
					.DefaultIfEmpty()
				where x == 0
				select new { p.Id, x };

			AssertQuery(query);
		}

		sealed class FirstParent
		{
			[PrimaryKey] public int Id { get; set; }

			public static readonly FirstParent[] Data =
			[
				new() { Id = 1 },
				new() { Id = 2 },
				new() { Id = 3 },
			];
		}

		sealed class FirstChild
		{
			[PrimaryKey]          public int    Id       { get; set; }
			                      public int    ParentId { get; set; }
			[Column(Length = 20)] public string Name     { get; set; } = null!;

			public static readonly FirstChild[] Data =
			[
				new() { Id = 11, ParentId = 1, Name = "a" },
				new() { Id = 12, ParentId = 1, Name = "b" },
				new() { Id = 31, ParentId = 3, Name = "c" },
			];

			public static readonly FirstChild[] SinglePerParentData =
			[
				new() { Id = 11, ParentId = 1, Name = "a" },
				new() { Id = 31, ParentId = 3, Name = "c" },
			];
		}

		// Control of DefaultIfEmptyValueIsReturnedByFirst
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, TestProvName.AllInformix, TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllOracle11, TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[ThrowsRequiresCorrelatedSubquery]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6967")]
		public void DefaultIfEmptyValueIsReturnedByFirstOrDefault([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(FirstParent.Data);
			using var children = db.CreateLocalTable(FirstChild.Data);

			var query = parents.Select(p => new
			{
				p.Id,
				V = children
					.Where(c => c.ParentId == p.Id)
					.OrderBy(c => c.Id)
					.Select(c => c.Id)
					.DefaultIfEmpty(5)
					.FirstOrDefault(),
			});

			AssertQuery(query);
		}

		[ActiveIssue(6967, Configurations = [TestProvName.AllAccess, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllMySql, TestProvName.AllOracle12Plus, TestProvName.AllPostgreSQL, TestProvName.AllSQLite, TestProvName.AllSqlServer],
			ErrorMessage = "{ Id = 2, V = 5 } <> { Id = 2, V = 0 }",
			Details = "The parent without children reads 0 instead of 5. Measured on every local provider of these families; their other versions and clients are not measured")]
		[ActiveIssue(6967, Configurations = [TestProvName.AllClickHouse, TestProvName.AllInformix, TestProvName.AllOracle11, TestProvName.AllSapHana, TestProvName.AllSqlCe, TestProvName.AllYdb],
			ErrorMessage = "property Count equal to 3{0}But was:  2",
			Details = "The parent without children is lost. Measured on ClickHouse (three clients), Informix.DB2, Oracle.11.Managed, SapHana.Native, SqlCe and YDB; the other clients are not measured")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6967")]
		public void DefaultIfEmptyValueIsReturnedByFirst([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(FirstParent.Data);
			using var children = db.CreateLocalTable(FirstChild.Data);

			var query = parents.Select(p => new
			{
				p.Id,
				V = children
					.Where(c => c.ParentId == p.Id)
					.OrderBy(c => c.Id)
					.Select(c => c.Id)
					.DefaultIfEmpty(5)
					.First(),
			});

			AssertQuery(query);
		}

		[ActiveIssue(6967, Configurations = [TestProvName.AllAccess, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllMySql, TestProvName.AllOracle12Plus, TestProvName.AllPostgreSQL, TestProvName.AllSQLite, TestProvName.AllSqlServer],
			ErrorMessage = "{ Id = 2, V = d } <> { Id = 2, V =  }",
			Details = "The parent without children reads NULL instead of 'd'. Measured on every local provider of these families; their other versions and clients are not measured. A refusal turns this red too")]
		[ActiveIssue(6967, Configurations = [TestProvName.AllClickHouse, TestProvName.AllInformix, TestProvName.AllOracle11, TestProvName.AllSapHana, TestProvName.AllSqlCe, TestProvName.AllYdb],
			ErrorMessage = "property Count equal to 3{0}But was:  2",
			Details = "The parent without children is lost. Measured on ClickHouse (three clients), Informix.DB2, Oracle.11.Managed, SapHana.Native, SqlCe and YDB; the other clients are not measured. A refusal turns this red too")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6967")]
		public void DefaultIfEmptyStringValueIsReturnedByFirst([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(FirstParent.Data);
			using var children = db.CreateLocalTable(FirstChild.Data);

			var query = parents.Select(p => new
			{
				p.Id,
				V = children
					.Where(c => c.ParentId == p.Id)
					.OrderBy(c => c.Id)
					.Select(c => c.Name)
					.DefaultIfEmpty("d")
					.First(),
			});

			AssertQuery(query);
		}

		// Control of DefaultIfEmptyValueIsReturnedBySingle
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllOracle11, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[ThrowsRequiresCorrelatedSubquery]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6967")]
		public void DefaultIfEmptyValueIsReturnedBySingleOrDefault([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(FirstParent.Data);
			using var children = db.CreateLocalTable(FirstChild.SinglePerParentData);

			var query = parents.Select(p => new
			{
				p.Id,
				V = children
					.Where(c => c.ParentId == p.Id)
					.Select(c => c.Id)
					.DefaultIfEmpty(5)
					.SingleOrDefault(),
			});

			AssertQuery(query);
		}

		[ActiveIssue(6967, ErrorMessage = "property Count equal to 3{0}But was:  2",
			Details = "The parent without children is lost. Measured on every local provider; their other versions and clients are not measured")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6967")]
		public void DefaultIfEmptyValueIsReturnedBySingle([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(FirstParent.Data);
			using var children = db.CreateLocalTable(FirstChild.SinglePerParentData);

			var query = parents.Select(p => new
			{
				p.Id,
				V = children
					.Where(c => c.ParentId == p.Id)
					.Select(c => c.Id)
					.DefaultIfEmpty(5)
					.Single(),
			});

			AssertQuery(query);
		}

		[ActiveIssue(6967, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[2]{1}but was",
			Details = "The filter returns no rows instead of the parent without children. Measured on every local provider except Sybase, which refuses the query. A refusal turns this red too")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6967")]
		public void DefaultIfEmptyValueIsSeenByFilterOverFirst([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(FirstParent.Data);
			using var children = db.CreateLocalTable(FirstChild.Data);

			var query = parents.Where(p => children
				.Where(c => c.ParentId == p.Id)
				.OrderBy(c => c.Id)
				.Select(c => c.Id)
				.DefaultIfEmpty(5)
				.First() == 5);

			var ids = query
				.Select(p => p.Id)
				.ToArray();

			ids.ShouldBe([2]);
		}

		[ActiveIssue(6967, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Sequence contains no elements",
			Details = "First() throws instead of returning 5. Measured on every local provider. A refusal turns this red too")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6967")]
		public void DefaultIfEmptyValueIsReturnedByTopLevelFirst([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var children = db.CreateLocalTable(FirstChild.Data);

			var value = children
				.Where(c => c.ParentId == 99)
				.Select(c => c.Id)
				.DefaultIfEmpty(5)
				.First();

			value.ShouldBe(5);
		}

		[ActiveIssue(6539, Configuration = TestProvName.AllSqlServerSystem, ErrorTypeName = "System.Data.SqlClient.SqlException", ErrorMessage = "The multi-part identifier \"p.ParentID\" could not be bound",
			Details = "The derived table references the outer source out of scope; measured on SqlServer.2022")]
		[ActiveIssue(6539, Configuration = TestProvName.AllSqlServerMS, ErrorTypeName = "Microsoft.Data.SqlClient.SqlException", ErrorMessage = "The multi-part identifier \"p.ParentID\" could not be bound",
			Details = "The derived table references the outer source out of scope; measured on SqlServer.2022 (System client), MS client CI-only")]
		[ActiveIssue(6539, Configuration = TestProvName.AllPostgreSQL, ErrorTypeName = "Npgsql.PostgresException", ErrorMessage = "invalid reference to FROM-clause entry for table \"p\"",
			Details = "The derived table references the outer source out of scope; measured on PostgreSQL.18")]
		[ActiveIssue(6539, Configuration = TestProvName.AllSQLiteClassic, ErrorTypeName = "System.Data.SQLite.SQLiteException", ErrorMessage = "no such column: p.ParentID",
			Details = "The derived table references the outer source out of scope; measured on SQLite.Classic")]
		[ActiveIssue(6539, Configuration = ProviderName.SQLiteMS, ErrorTypeName = "Microsoft.Data.Sqlite.SqliteException", ErrorMessage = "no such column: p.ParentID",
			Details = "The derived table references the outer source out of scope; measured on SQLite.MS")]
		[ActiveIssue(6539, Configuration = TestProvName.AllOracleManaged, ErrorTypeName = "Oracle.ManagedDataAccess.Client.OracleException", ErrorMessage = "ORA-00904: \"P\".\"ParentID\": invalid identifier",
			Details = "The derived table references the outer source out of scope; measured on Oracle.11.Managed")]
		[ActiveIssue(6539, Configuration = TestProvName.AllFirebird, ErrorTypeName = "FirebirdSql.Data.FirebirdClient.FbException", ErrorMessage = "Column unknown{0}p.ParentID",
			Details = "The derived table references the outer source out of scope; measured on Firebird.5")]
		[ActiveIssue(6539, Configuration = TestProvName.AllMySqlConnector, ErrorTypeName = "MySqlConnector.MySqlException", ErrorMessage = "Unknown column 'p.ParentID'",
			Details = "The derived table references the outer source out of scope; measured on MySqlConnector.8.0")]
		[ActiveIssue(6539, Configuration = TestProvName.AllAccessOleDb, ErrorTypeName = "System.Data.OleDb.OleDbException", ErrorMessage = "No value given for one or more required parameters",
			Details = "The derived table references the outer source out of scope, so Access reads it as a parameter; measured on Access.Ace.OleDb")]
		[ActiveIssue(6539, Configuration = TestProvName.AllSqlCe, ErrorTypeName = "System.Data.SqlServerCe.SqlCeException", ErrorMessage = "Node name (if any) = p,Column name = ParentID",
			Details = "The derived table references the outer source out of scope; measured on SqlCe")]
		[ActiveIssue(6539, Configuration = TestProvName.AllDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "42704",
			Details = "The derived table references the outer source out of scope (SQLSTATE 42704, undefined name); measured on DB2")]
		[ActiveIssue(6539, Configuration = TestProvName.AllSybase, ErrorTypeName = "AdoNetCore.AseClient.AseException", ErrorMessage = "The column prefix 'sub' does not match",
			Details = "The derived table references a prefix out of scope; measured on Sybase.Managed")]
		[ActiveIssue(6539, Configuration = TestProvName.AllYdb, ErrorTypeName = "Ydb.Sdk.Ado.YdbException", ErrorMessage = "Type annotation",
			Details = "YDB rejects the generated projection at type annotation; measured on YDB")]
		[ActiveIssue(6539, Configuration = TestProvName.AllInformix, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "Column (parentid) not found in any table in the query",
			Details = "The derived table references the outer source out of scope; measured on CI: Informix.DB2")]
		[ActiveIssue(6539, Configuration = TestProvName.AllMySqlData, ErrorTypeName = "MySql.Data.MySqlClient.MySqlException", ErrorMessage = "Unknown column 'p.ParentID'",
			Details = "The derived table references the outer source out of scope; measured on CI: MySql.5.7, MySql.8.0")]
		[ActiveIssue(6539, Configuration = TestProvName.AllSapHana, ErrorMessage = "invalid column name: p.ParentID",
			Details = "The derived table references the outer source out of scope; measured on CI: SapHana.Native, SapHana.Odbc")]
		[ActiveIssue(6539, Configuration = TestProvName.AllAccessLibRed, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Column 'sub.ParentID' was not found",
			Details = "The derived table references the outer source out of scope; measured on CI: Access.LibRed.Accdb/Mdb")]
		[ActiveIssue(6539, Configuration = TestProvName.AllAccessOdbc, ErrorMessage = "Too few parameters. Expected 1",
			Details = "The derived table references the outer source out of scope, so Access reads it as a parameter; measured on CI: Access.Ace.Odbc, Access.Jet.Odbc")]
		[ActiveIssue(6539, Configuration = TestProvName.AllClickHouse, ErrorMessage = "Correlated subqueries are not supported in JOINs",
			Details = "The derived table references the outer source out of scope, which ClickHouse reads as a correlated join; measured on ClickHouse.Driver")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6539")]
		public void DefaultIfEmptyValueComputedFromOuterKeyStaysInScope([DataSources(true)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from v in db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => (int?)(p.ParentID * 2))
					.DefaultIfEmpty()
				select new { c.ChildID, V = v };

			AssertQuery(query);
		}

		[ActiveIssue(6628, ErrorMessage = "property Count equal to 17{0}But was:{1}16", Details = "The unmatched LEFT JOIN row is lost: the later source's != has no IS NULL arm; measured on every local provider that runs it")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6628")]
		// Native Access rejects the generated join ("JOIN expression not supported")
		public void NotEqualOnLeftJoinedMemberInLaterSourceKeepsUnmatchedRows([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
				from p2 in db.Parent.Where(p2 => p2.ParentID == p.ParentID && c.ChildID != 11)
				select new { p2.ParentID, ChildID = (int?)c.ChildID };

			// not AssertQuery: LINQ to Objects throws on the member of a missing child, the database reads it as NULL
			var expected =
				from p in Parent
				from c in Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
				from p2 in Parent.Where(p2 => p2.ParentID == p.ParentID && (c == null ? (int?)null : c.ChildID) != 11)
				select new { p2.ParentID, ChildID = c == null ? (int?)null : c.ChildID };

			AreEqual(expected, query);
		}
	}
}
