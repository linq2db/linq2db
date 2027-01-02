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

		// Firebird and DB2 fail in the issue's report; Informix gets the same SQL and is not reported as failing; SQLite is the control.
		[ActiveIssue(6335, Configuration = TestProvName.AllFirebird, ErrorMessage = "Data type unknown",
			Details = "The server refuses the CASE whose results are all parameters. Measured on Firebird 2.5, 3 and 5, direct and remote; Firebird 4 was not run")]
		[ActiveIssue(6335, Configuration = TestProvName.AllDB2, ErrorMessage = "ERROR [42610]",
			Details = "The server refuses the CASE whose results are all parameters (SQL0418N in the issue's report). Measured on DB2 LUW, direct and remote, where only the SQLSTATE of the server text was readable")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6335")]
		public void CaseWithAllParameterResultsIsTyped(
			[IncludeDataSources(true, TestProvName.AllFirebird, TestProvName.AllDB2, TestProvName.AllInformix, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);

			var male   = Model.Gender.Male;
			var female = Model.Gender.Female;
			var gender = Model.Gender.Male;

			var query = db.Person
				.Where(p => (p.ID > 2 ? male : female) == gender);

			AssertQuery(query);
		}

		[Table]
		sealed class IntOrDecimalRow
		{
			[PrimaryKey                       ] public int     Id       { get; set; }
			[Column                           ] public int     Whole    { get; set; }
			[Column(Precision = 10, Scale = 2)] public decimal Fraction { get; set; }
		}

		// Access loses the fraction over a remote context in the issue's report; SQLite is the control.
		[ActiveIssue(6864, Configuration = TestProvName.AllAccess, SkipForNonLinqService = true, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[7m, 20.5m]{1}but was",
			Details = "The remote context returns 20 instead of 20.5; the direct one is right. Measured on Access ACE (OLE DB, ODBC) and LibRed accdb; Jet and LibRed mdb were not run")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6864")]
		public void ConditionalOfIntAndDecimalKeepsFraction(
			[IncludeDataSources(true, TestProvName.AllAccess, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[]
			{
				new IntOrDecimalRow { Id = 1, Whole = 7, Fraction = 10.5m },
				new IntOrDecimalRow { Id = 2, Whole = 8, Fraction = 20.5m },
			});

			var result = t
				.OrderBy(x => x.Id)
				.Select(x => Sql.AsSql(x.Id == 1 ? x.Whole : x.Fraction))
				.ToArray();

			result.ShouldBe([7m, 20.5m]);
		}

		[Table]
		sealed class PaddedTextRow
		{
			[PrimaryKey         ] public int    Id   { get; set; }
			[Column             ] public int    N    { get; set; }
			[Column(Length = 20)] public string Name { get; set; } = null!;

			public static readonly PaddedTextRow[] Data =
			[
				new PaddedTextRow { Id = 1, N = 1, Name = "abc"   },
				new PaddedTextRow { Id = 2, N = 3, Name = "one"   },
				new PaddedTextRow { Id = 3, N = 9, Name = "three" },
			];
		}

		// Firebird pads in the issue's report; SAP HANA, Access and YDB are named there as not tested; SQLite is the control.
		[ActiveIssue(6947, Configuration = TestProvName.AllFirebird, ErrorMessage = "Expected: property Count equal to 1{0}But was:  3",
			Details = "The filter also returns the two rows it should exclude. Measured on Firebird 2.5, 3 and 5, direct and remote; Firebird 4 was not run")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6947")]
		public void ConditionalTextIsNotPaddedInNotEqual(
			[IncludeDataSources(true, TestProvName.AllFirebird, TestProvName.AllSapHana, TestProvName.AllAccess, TestProvName.AllYdb, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(PaddedTextRow.Data);

			AssertQuery(tb.Where(r => (r.N > 2 ? "a" : "long") + "!" != "a!"));
		}

		// Firebird pads in the issue's report; SAP HANA, Access and YDB are named there as not tested; SQLite is the control.
		[ActiveIssue(6947, Configuration = TestProvName.AllFirebird, ErrorMessage = "Expected: property Count equal to 1{0}But was:  3",
			Details = "The filter also returns the two rows it should exclude. Measured on Firebird 2.5, 3 and 5, direct and remote; Firebird 4 was not run")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6947")]
		public void ConditionalTextIsNotPaddedInEndsWith(
			[IncludeDataSources(true, TestProvName.AllFirebird, TestProvName.AllSapHana, TestProvName.AllAccess, TestProvName.AllYdb, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(PaddedTextRow.Data);

			AssertQuery(tb.Where(r => !(r.N > 2 ? "a" : "long").EndsWith("a")));
		}

		// Firebird pads in the issue's report; SAP HANA, Access and YDB are named there as not tested; SQLite is the control.
		[ActiveIssue(6947, Configuration = TestProvName.AllFirebird, ErrorMessage = "Expected: property Count equal to 2{0}But was:  0",
			Details = "The filter finds no rows. Measured on Firebird 2.5, 3 and 5, direct and remote; Firebird 4 was not run")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6947")]
		public void ConditionalTextIsNotPaddedInEqual(
			[IncludeDataSources(true, TestProvName.AllFirebird, TestProvName.AllSapHana, TestProvName.AllAccess, TestProvName.AllYdb, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(PaddedTextRow.Data);

			AssertQuery(tb.Where(r => (r.N > 2 ? "a" : "long") + "!" == "a!"));
		}

		// Firebird pads in the issue's report; SAP HANA, Access and YDB are named there as not tested; SQLite is the control.
		[ActiveIssue(6947, Configuration = TestProvName.AllFirebird, ErrorMessage = "Expected: property Count equal to 2{0}But was:  0",
			Details = "The filter finds no rows. Measured on Firebird 2.5, 3 and 5, direct and remote; Firebird 4 was not run")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6947")]
		public void ConditionalTextIsNotPaddedInLength(
			[IncludeDataSources(true, TestProvName.AllFirebird, TestProvName.AllSapHana, TestProvName.AllAccess, TestProvName.AllYdb, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(PaddedTextRow.Data);

			AssertQuery(tb.Where(r => (r.N > 2 ? "a" : "long").Length == 1));
		}

		// Firebird pads in the issue's report; SAP HANA, Access and YDB are named there as not tested; SQLite is the control.
		[ActiveIssue(6947, Configuration = TestProvName.AllFirebird, ErrorMessage = "Expected: property Count equal to 2{0}But was:  0",
			Details = "The filter finds no rows. Measured on Firebird 2.5, 3 and 5, direct and remote; Firebird 4 was not run")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ErrorMessage = "Access does not support `Replace` function which is required for such query.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6947")]
		public void ConditionalTextIsNotPaddedInContains(
			[IncludeDataSources(true, TestProvName.AllFirebird, TestProvName.AllSapHana, TestProvName.AllAccess, TestProvName.AllYdb, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(PaddedTextRow.Data);

			AssertQuery(tb.Where(r => r.Name.Contains(r.N > 2 ? "e" : "long")));
		}

		// Firebird pads in the issue's report; SAP HANA, Access and YDB are named there as not tested; SQLite is the control.
		[ActiveIssue(6947, Configuration = TestProvName.AllFirebird, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[\"long!\", \"a!\", \"a!\"]{1}but was",
			Details = "The shorter text is returned with three added spaces. Measured on Firebird 2.5, 3 and 5, direct and remote; Firebird 4 was not run")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6947")]
		public void ConditionalTextIsNotPaddedInSelect(
			[IncludeDataSources(true, TestProvName.AllFirebird, TestProvName.AllSapHana, TestProvName.AllAccess, TestProvName.AllYdb, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(PaddedTextRow.Data);

			var result = tb
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql((r.N > 2 ? "a" : "long") + "!"))
				.ToArray();

			result.ShouldBe(["long!", "a!", "a!"]);
		}

		// Firebird pads in the issue's report; SAP HANA, Access and YDB are named there as not tested; SQLite is the control.
		[ActiveIssue(6947, Configuration = TestProvName.AllFirebird, ErrorMessage = "Expected: property Count equal to 1{0}But was:  0",
			Details = "The filter finds no rows. Measured on Firebird 2.5, 3 and 5, direct and remote; Firebird 4 was not run")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6947")]
		public void EnumTextIsNotPadded(
			[IncludeDataSources(true, TestProvName.AllFirebird, TestProvName.AllSapHana, TestProvName.AllAccess, TestProvName.AllYdb, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(db.Person.Where(p => p.Gender.ToString() + "!" == "Female!"));
		}

		// Firebird and Informix pad under Coalesce in the issue's report; SAP HANA, Access and YDB are named there as not tested; SQLite is the control.
		[ActiveIssue(6947, Configurations = [TestProvName.AllFirebird, TestProvName.AllInformix], ErrorMessage = "Expected: property Count equal to 2{0}But was:  0",
			Details = "The filter finds no rows. Measured on Firebird 2.5, 3 and 5 and on Informix 14 with the DB2 client, direct and remote; Firebird 4 and the Informix client were not run")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6947")]
		public void CoalescedConditionalTextIsNotPadded(
			[IncludeDataSources(true, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllSapHana, TestProvName.AllAccess, TestProvName.AllYdb, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(PaddedTextRow.Data);

			AssertQuery(tb.Where(r => ((r.N > 2 ? "a" : null) ?? "long") + "!" == "a!"));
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
	}
}
