using System;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class ConditionalTests : TestBase
	{
		class ConditionalData
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column]
			public string? StringProp { get; set; }

			public static ConditionalData[] Seed()
			{
				return Enumerable.Range(1, 10)
					.Select(x => new ConditionalData { Id = x, StringProp = x % 3 == 0 ? null : "String" + x })
					.Concat([new ConditionalData { Id = 11, StringProp = "-1" }])
					.ToArray();
			}
		}

		class TestChildClass
		{
			public int?    IntProp    { get; set; }
			public string? StringProp { get; set; }
		}

		[Test]
		public void ViaConditionWithNull1([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var data = ConditionalData.Seed();

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
					from p in table
					select new { Id = p.Id, child = p.StringProp == "1" ? null : new TestChildClass { StringProp = p.StringProp } };

			query = query.Where(x => x.child.StringProp!.Contains("2"));

			AssertQuery(query);
		}

		[Test]
		public void ViaConditionWithNull2([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var data = ConditionalData.Seed();

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
					from p in table
					select new { Id = p.Id, child = p.StringProp == "1" ? new TestChildClass { StringProp = p.StringProp } : null };

			query = query.Where(x => x.child.StringProp!.Contains("2"));

			AssertQuery(query);
		}

		[Test]
		public void ViaCondition([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var data = ConditionalData.Seed();

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
					from p in table
					select new
					{
						Id = p.Id,
						child = p.StringProp == "1"
							? new TestChildClass { StringProp = "2" }
							: new TestChildClass { StringProp = p.StringProp }
					};

			query = query.Where(x => x.child.StringProp!.Contains("2"));

			AssertQuery(query);
		}

		[Test]
		public void ViaConditionDeep([DataSources(false)] string context)
		{
			var data = ConditionalData.Seed();

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
					from p in table
					select new
					{
						Id = p.Id,
						child = p.StringProp == "1" || p.StringProp == null ? new TestChildClass { StringProp = "2" }
							: p.StringProp == "2" ? new TestChildClass { StringProp                           = p.StringProp, IntProp       = 1 }
							: new TestChildClass { StringProp                                                 = p.StringProp + "2", IntProp = 2 }
					};

			query = query.Where(x => x.child.StringProp!.EndsWith("2") && x.child.IntProp == 2);

			AssertQuery(query);
		}

		[Test]
		public void ViaConditionDeepFail([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var data = ConditionalData.Seed();

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
					from p in table
					select new
					{
						Id = p.Id,
						child = p.StringProp == "1" ? new TestChildClass { StringProp = "2" }
							: p.StringProp   == "2" ? new TestChildClass { StringProp = p.StringProp }
							: new TestChildClass { StringProp                         = p.StringProp + "2" }
					};

			query = query.Where(m => m.child.StringProp!.Contains("2") && m.child.IntProp == 1);

			var act = () => query.ToArray();
			act.ShouldThrow<LinqToDBException>().Message.ShouldContain("m.child.IntProp");
		}

		[Test]
		public void ViaConditionNull([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var data = ConditionalData.Seed();

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
					from p in table
					from p2 in table.Where(p2 => p2.StringProp != null && p2.Id == p.Id).DefaultIfEmpty()
					select new
					{
						Id = p.Id,
						child = p2 == null
							? new TestChildClass { StringProp = "-1" }
							: new TestChildClass { StringProp = p2.StringProp }
					};

			query = query.Where(x => x.child.StringProp == "-1");

			AssertQuery(query);
		}

		[Test]
		public void NestedProperties([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var data = ConditionalData.Seed();

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
					from p in table
					select new
					{
						Id = p.Id,
						Sub = p == null
							? new { Prop = new { V = "-1" } }
							: new { Prop = p.StringProp!.Contains("1") ? new { V = "1" } : new { V = "2" } }
					};

			query = query.Where(x => x.Sub.Prop.V == "-1");

			AssertQuery(query);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void CrossToOuterApply([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent.LoadWith(p => p.Children)
				select p.ParentID == 2
					// this must be promoted to outer join
					? p.Children.OrderBy(c => c.ChildID).First()
					: p.Children.OrderBy(c => c.ChildID).FirstOrDefault();

			AssertQuery(query);
		}

		[ExpressionMethod(nameof(DivideExpr))]
		static double Divide(double value, double divisor) => divisor == 0 ? value : value / divisor;

		static Expression<Func<double, double, double>> DivideExpr() => (value, divisor) => divisor == 0 ? value : value / divisor;

		[Test]
		public void Conditional_DoNotEvalueBothBranches([DataSources] string context)
		{
			using var db = GetDataContext(context);

			// Sql.AsSql to force ExpressionMethod translation
			var result = db.Select(() => Divide(Sql.AsSql(20D), Sql.AsSql(0D)));

			Assert.That(result, Is.EqualTo(20D));
		}

		[Test]
		public void ConditionInsideCondition_BoolWrapping([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent.LoadWith(p => p.Children)
				select new
				{
					Value = (p.ParentID % 2 == 0)
						? (p.ParentID   % 3 == 0)
						: (p.ParentID   % 4 == 0)
							? (p.ParentID   > 0)
							: (p.ParentID   < 5)
				};

			AssertQuery(query);
		}

		[Test]
		public void ConditionInsideCondition_BoolWrappingFilter([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent.LoadWith(p => p.Children)
				select new
				{
					Value = (p.ParentID % 2 == 0)
						? (p.ParentID   % 3 == 0)
						: (p.ParentID   % 4 == 0)
							? (p.ParentID   > 0)
							: (p.ParentID   < 5)
				}
				into s
				where s.Value
				select s;

			AssertQuery(query);
		}

		[Table]
		sealed class NestedConditionData
		{
			[PrimaryKey] public int   Id { get; set; }
			[Column    ] public bool? F  { get; set; }
			[Column    ] public int?  A  { get; set; }
			[Column    ] public int?  B  { get; set; }
			[Column    ] public int?  C  { get; set; }

			public static readonly NestedConditionData[] Data =
			[
				new NestedConditionData { Id = 1, A = 1,    B = 2,    C = null },
				new NestedConditionData { Id = 2, A = 1,    B = 1,    C = null },
				new NestedConditionData { Id = 3, A = 2,    B = 1,    C = null },
				new NestedConditionData { Id = 4, A = 1,    B = 2,    C = 1    },
				new NestedConditionData { Id = 5, A = 2,    B = 2,    C = 1    },
				new NestedConditionData { Id = 6, A = null, B = 1,    C = 1    },
				new NestedConditionData { Id = 7, A = 1,    B = null, C = 1    },
			];
		}

		[Test]
		public void NestedConditionWithSwappedValues([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NestedConditionData.Data);

			AssertQuery(tb.Select(r => new { r.Id, V = (r.C == null ? r.A == 1 : r.B == 1) ? r.B == 1 : r.A == 1 }));
			AssertQuery(tb.Where(r => (r.C == null ? r.A == 1 : r.B == 1) ? r.B == 1 : r.A == 1));
		}

		[Test]
		public void NestedConditionWithSameValues([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NestedConditionData.Data);

			AssertQuery(tb.Select(r => new { r.Id, V = (r.C == null ? r.A == 1 : r.B == 1) ? r.A == 1 : r.B == 1 }));
		}

		[Test]
		public void NestedConditionWithSwappedValuesAsSetValue([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NestedConditionData.Data);

			var expected = NestedConditionData.Data
				.OrderBy(r => r.Id)
				.Select(r => (bool?)((r.C == null ? r.A == 1 : r.B == 1) ? r.B == 1 : r.A == 1))
				.ToArray();

			tb
				.Set(r => r.F, r => (r.C == null ? r.A == 1 : r.B == 1) ? r.B == 1 : r.A == 1)
				.Update();

			tb
				.OrderBy(r => r.Id)
				.Select(r => r.F)
				.ToArray()
				.ShouldBe(expected);
		}

		public class TernaryInvoice
		{
			public long InvoiceID { get; set; }
			public long? InvoiceReferenceNumberID { get; set; }
			public decimal? SettlementTotalOnIssue { get; set; }
		}

		public class TernaryInvoiceLine
		{
			public long InvoiceLineItemID { get; set; }
			public decimal BillingAmountOverride { get; set; }
			public bool Suppressed { get; set; }
			public long OwningInvoiceID { get; set; }
		}

		public class TernaryInvoiceRef
		{
			public long    InvoiceReferenceNumberID { get; set; }
			public string? ReferenceNumber          { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1838")]
		public void NestedTernaryWithSubqueryProjection([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var invoices = new TernaryInvoice[]{new TernaryInvoice
			{
				InvoiceID = 1,
				InvoiceReferenceNumberID = 10,
				SettlementTotalOnIssue = 3
			}};

			using (var db = GetDataContext(context))
			using ( db.CreateLocalTable<TernaryInvoice>(invoices))
			using ( db.CreateLocalTable<TernaryInvoiceLine>())
			using ( db.CreateLocalTable<TernaryInvoiceRef>())
			{
				var invoiceAmount =
					from i in db.GetTable<TernaryInvoice>()
					from ili in  db.GetTable<TernaryInvoiceLine>().Where(x => x.OwningInvoiceID == i.InvoiceID && !x.Suppressed)
					group new { i.InvoiceID, ili.BillingAmountOverride } by new { i.InvoiceID } into g
					select new
					{
						InvoiceId = g.Key.InvoiceID,
						Total = g.Sum(x => x.BillingAmountOverride)
					};

				var query = from i in  db.GetTable<TernaryInvoice>()
					from r in db.GetTable<TernaryInvoiceRef>().Where(x => x.InvoiceReferenceNumberID == i.InvoiceReferenceNumberID).DefaultIfEmpty()
					from ia in invoiceAmount.Where(x => x.InvoiceId == i.InvoiceID).DefaultIfEmpty()
					select new 
					{
						InvoiceId = i.InvoiceID,
						ReferenceNumber = r == null ? null : r.ReferenceNumber,
						TotalSettlementAmount = i.SettlementTotalOnIssue != null ? i.SettlementTotalOnIssue : ia != null ? (decimal?)ia.Total : null
					};

				var query2 = from i in  db.GetTable<TernaryInvoice>()
					from r in db.GetTable<TernaryInvoiceRef>().Where(x => x.InvoiceReferenceNumberID == i.InvoiceReferenceNumberID).DefaultIfEmpty()
					from ia in invoiceAmount.Where(x => x.InvoiceId == i.InvoiceID).DefaultIfEmpty()
					select new 
					{
						InvoiceId = i.InvoiceID,
						ReferenceNumber = r == null ? null : r.ReferenceNumber,
						TotalSettlementAmount = i.SettlementTotalOnIssue != null ? i.SettlementTotalOnIssue : null
					};

				var query3 = from i in  db.GetTable<TernaryInvoice>()
					from r in db.GetTable<TernaryInvoiceRef>().Where(x => x.InvoiceReferenceNumberID == i.InvoiceReferenceNumberID).DefaultIfEmpty()
					from ia in invoiceAmount.Where(x => x.InvoiceId == i.InvoiceID).DefaultIfEmpty()
					select new 
					{
						InvoiceId = i.InvoiceID,
						ReferenceNumber = r == null ? null : r.ReferenceNumber,
						TotalSettlementAmount = ia != null ? (decimal?)ia.Total : null
					};

				var resut = query.ToArray();
				var resut2 = query2.ToArray();
				var resut3 = query3.ToArray();
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2787")]
		public void ConditionalInProjectionOverJoinGeneratesCase([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query  = (from pers in db.Person
						  from patient in db.Patient.Where(x => x.PersonID == pers.ID)
						  select new
						  {
							  Pers    = pers,
							  Patient = patient
						  });

			var res = query.Select(x => new {a = x.Pers.ID == 3 ? x.Pers.FirstName : string.Empty}).ToList();

			var lastQuery = ((DataConnection)db).LastQuery;

			Assert.That(lastQuery?.ToLower().Contains("case"), Is.True);
		}

		[Table]
		sealed class BetweenTernaryEntity
		{
			[Column] public int Id    { get; set; }
			[Column] public int? Value { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2797")]
		public void BetweenInTernaryIsNotComparedToBoolean([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = (DataConnection)GetDataContext(context);
			using var table = db.CreateLocalTable<BetweenTernaryEntity>();
			table.Select(e => Sql.AsSql(Sql.Between(e.Value, 2, 5) ? 0 : 1))
				.ToList();
			Assert.That(db.LastQuery, Does.Not.Contain(" = "));
		}

		[Test]
		public void CaseOverNullableConditionEqual([DataSources] string context, [Values(1, 2, 3)] int value)
		{
			using var db = GetDataContext(context);

			db.InlineParameters = true;

			// Value1 is NULL for two parents: no WHEN matches them, so they take the ELSE.
			var query = db.Parent
				.Where(p => (p.Value1 > 4 ? 1 : p.Value1 > 2 ? 2 : 3) == value);

			AssertQuery(query);
		}

		[Test]
		public void CaseOverNullableConditionEqualLikeSql([DataSources] string context, [Values(1, 2, 3)] int value)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(CompareNulls.LikeSql));

			db.InlineParameters = true;

			var query = db.Parent
				.Where(p => (p.Value1 > 4 ? 1 : p.Value1 > 2 ? 2 : 3) == value);

			AssertQuery(query);
		}

		[Test]
		public void CaseWithNullResultNotEqual([DataSources] string context, [Values(1, 2, 3)] int value)
		{
			using var db = GetDataContext(context);

			db.InlineParameters = true;

			var query = db.Parent
				.Where(p => (p.ParentID > 4 ? 1 : p.ParentID > 2 ? 2 : (int?)null) != value);

			AssertQuery(query);
		}

		[Test]
		public void ConditionalResultIsComparedValue([DataSources] string context, [Values] bool inline, [Values(1, 2)] int value)
		{
			using var db = GetDataContext(context);

			db.InlineParameters = inline;

			// The other result can be equal to the value too.
			var equal = db.Parent
				.Where(p => (p.ParentID > 2 ? value : 1) == value);

			AssertQuery(equal);

			var notEqual = db.Parent
				.Where(p => (p.ParentID > 2 ? 1 : value) != value);

			AssertQuery(notEqual);
		}

		[Test]
		public void ConditionalResultIsComparedNullValue([DataSources] string context, [Values(CompareNulls.LikeClr, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			var ids = SelectConditionalComparedWithNull(context, compareNulls);

			// LikeSqlExceptParameters compares with a NULL parameter as IS NOT NULL.
			ids.ShouldBe([6, 7]);
		}

		// Split from the other modes because a gate targets a provider, not one value of a [Values] axis.
		[ActiveIssue(6684, Configuration = TestProvName.AllInformix, ErrorMessage = "A syntax error has occurred",
			Details = "The inlined NULL parameter is rendered as `<> NULL`; measured on CI: Informix.DB2")]
		[ActiveIssue(6720, Configuration = TestProvName.AllNativeAccess, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be empty",
			Details = "Access reads `<> NULL` as IS NOT NULL; measured locally on Access.Ace.OleDb/Odbc and on CI on all four native Access legs")]
		[Test]
		public void ConditionalResultIsComparedNullValueLikeSql([DataSources] string context)
		{
			var ids = SelectConditionalComparedWithNull(context, CompareNulls.LikeSql);

			ids.ShouldBeEmpty();
		}

		int[] SelectConditionalComparedWithNull(string context, CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			db.InlineParameters = true;

			int? value = null;

			return db.Parent
				.Where(p => p.ParentID <= 7 && (p.ParentID > 5 ? 1 : value) != value)
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToArray();
		}

		[Test]
		public void ConditionalNullResultNotEqualColumn([DataSources] string context, [Values] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			var ids = db.Parent
				.Where(p => p.ParentID <= 7 && (p.ParentID > 2 ? p.ParentID : (int?)null) != p.ParentID)
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToArray();

			ids.ShouldBe(compareNulls == CompareNulls.LikeClr ? [1, 2] : []);
		}

		[Test]
		public void CaseOverNegatedNullableCondition([DataSources] string context, [Values] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			db.InlineParameters = true;

			var value = 3;

			var ids = db.Parent
				.Where(p => p.ParentID <= 7 && (!(p.Value1 > 4) ? 1 : p.Value1 > 2 ? 2 : 3) == value)
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToArray();

			// Value1 is NULL for parents 2 and 4: NOT (NULL > 4) is true in C# and UNKNOWN in SQL, where they take the ELSE.
			ids.ShouldBe(compareNulls == CompareNulls.LikeClr ? [] : [2, 4]);
		}

		[Test]
		public void CaseWithNullResultNotEqualInsideNot([DataSources] string context, [Values] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			db.InlineParameters = true;

			var value = 2;

			// NULL <> 2 is true in C# and UNKNOWN in SQL: NOT gives no rows for the NULL result in either.
			var query = db.Parent
				.Where(p => !((p.ParentID > 4 ? (int?)null : p.ParentID > 2 ? 2 : 1) != value && p.ParentID > 0));

			AssertQuery(query);
		}

		[Test]
		public void ConditionalNullResultNegatedOrdering([DataSources] string context, [Values(4, 5)] int value)
		{
			using var db = GetDataContext(context);

			db.InlineParameters = true;

			// NULL >= value is false in C#, so NOT keeps the rows with the NULL result.
			var query = db.Parent
				.Where(p => !((p.ParentID > 3 ? (int?)null : 5) >= value));

			AssertQuery(query);
		}

		[Test]
		public void CaseConditionUsedByTwoBranches([DataSources] string context)
		{
			using var db = GetDataContext(context);

			db.InlineParameters = true;

			var value = 2;

			// The first condition is negated for both the NULL result and the ELSE.
			var query = db.Parent
				.Where(p => (!(p.Value1 > 2) ? 2 : p.Value1 != null ? (int?)null : 0) != value);

			AssertQuery(query);
		}

		[Test]
		public void ConditionalNullableColumnResultNegatedOrdering([DataSources] string context)
		{
			using var db = GetDataContext(context);

			db.InlineParameters = true;

			var value = 3;

			var query = db.Parent
				.Where(p => !((p.ParentID > 1 ? p.Value1 : 5) > value));

			AssertQuery(query);
		}

		// The SQL shape doesn't depend on the provider, so SQLite stands for all.
		[Test]
		public void ConditionalNullResultFoldsOutsidePredicate(
			[IncludeDataSources(TestProvName.AllSQLite)] string context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			var equal = db.Parent
				.Where(p => (p.ParentID > 2 ? p.Value1 : null) == 3);

			AssertQuery(equal);

			var equalSql = equal.ToSqlQuery().Sql;
			equalSql.ShouldNotContain("CASE");

			var ordering = db.Parent
				.Where(p => (p.ParentID > 2 ? p.Value1 : null) >= 3);

			AssertQuery(ordering);

			var orderingSql = ordering.ToSqlQuery().Sql;
			orderingSql.ShouldNotContain("CASE");
		}

		// The SQL shape doesn't depend on the provider, so SQLite stands for all.
		[Test]
		public void CaseWithAllResultsMatchedFoldsInsideNot(
			[IncludeDataSources(TestProvName.AllSQLite)] string context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			// The first condition is UNKNOWN for a NULL Value1, but every result is less than or equal to 5.
			var query = db.Parent
				.Where(p => !((p.Value1 > 4 ? 5 : p.ParentID > 3 ? 3 : 1) <= 5 && p.ParentID > 2));

			AssertQuery(query);

			var sql = query.ToSqlQuery().Sql;
			sql.ShouldNotContain("CASE");
		}

		[Test]
		public void ConditionalClearingColumnValueInsideNot([DataSources] string context)
		{
			using var db = GetDataContext(context);

			// A NULL Value1 stays NULL, so it is unchanged and NOT keeps its row.
			var unchanged = db.Parent
				.Where(p => !((p.Value1 == 3 ? null : p.Value1) != p.Value1));

			AssertQuery(unchanged);

			var nested = db.Parent
				.Where(p => !((p.Value1 == 3 ? null : p.Value1) != p.Value1 && p.ParentID > 0));

			AssertQuery(nested);
		}

		// SQLite only: providers without a boolean type write the comparison as CASE WHEN ... THEN 1 ELSE 0 END, which loses UNKNOWN.
		[Test]
		public void ComparisonWithNullResultAsConditionalResult(
			[IncludeDataSources(true, TestProvName.AllSQLite)] string context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			db.InlineParameters = true;

			var value = 2;

			// NULL = 2 is UNKNOWN for parents 5 and 7, and NOT keeps it.
			var ids = db.Parent
				.Where(p => p.ParentID <= 7 && !(p.ParentID > 4 ? (p.ParentID % 2 == 0 ? 2 : (int?)null) == value : false))
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToArray();

			ids.ShouldBe([1, 2, 3, 4]);

			var equalToFalse = db.Parent
				.Where(p => p.ParentID <= 7 && (p.ParentID > 4 ? (p.ParentID % 2 == 0 ? 2 : (int?)null) == value : false) == false)
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToArray();

			equalToFalse.ShouldBe([1, 2, 3, 4]);

			var onlyFalse = new[] { false };

			var inList = db.Parent
				.Where(p => p.ParentID <= 7 && onlyFalse.Contains(p.ParentID > 4 ? (p.ParentID % 2 == 0 ? 2 : (int?)null) == value : false))
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToArray();

			inList.ShouldBe([1, 2, 3, 4]);

			// In a CASE condition UNKNOWN is FALSE again, so the comparison there still folds.
			db.Parent
				.Where(p => !(p.ParentID > 0 ? ((p.ParentID % 2 == 0 ? 2 : (int?)null) == value ? 5 : 6) == p.Value1 : false))
				.ToSqlQuery().Sql
				.ShouldNotContain("NULL");
		}

		// A CASE condition takes UNKNOWN as FALSE, so the parent with a NULL Value1 gets 0.
		[Test]
		public void ConditionalOverConditionalComparisonWithNull(
			[DataSources] string context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			var column = db.Parent
				.Where(p => ((p.ParentID > 0 ? p.Value1 == 1 : false) ? 1 : 0) == 0);

			AssertQuery(column);

			var value = 1;

			var conditional = db.Parent
				.Where(p => ((p.ParentID > 2 ? (p.ParentID % 2 == 0 ? 1 : (int?)null) == value : false) ? 1 : 0) == 0);

			AssertQuery(conditional);
		}

		[Test]
		public void ConditionalResultIsComparedColumn([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Where(p => (p.ParentID > 2 ? p.Value1 : 1) == p.Value1);

			AssertQuery(query);
		}
	}
}
