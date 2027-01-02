using System;
using System.Linq;
using System.Reflection;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider.SqlServer;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class TableFunctionTests : TestBase
	{
		[Test]
		public void Func1([IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllSapHana)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in new Model.Functions(db).GetParentByID(1)
					select p;

			q.ToList();
		}

		[Test]
		public void Func2([IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllSapHana)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from c in db.Child
					from p in db.GetParentByID(2)
					select p;

			q.ToList();
		}

		[Test]
		public void Func3([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from c in db.Child
					from p in db.GetParentByID(c.ParentID)
					select p;

			q.ToList();
		}

		readonly Func<DataConnection,int,IQueryable<Parent>> _f1 = CompiledQuery.Compile(
			(DataConnection db, int id) => from p in new Model.Functions(db).GetParentByID(id) select p);

		[Test]
		public void CompiledFunc1([IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllSapHana)] string context)
		{
			using var db = GetDataConnection(context);
			var q = _f1(db, 1);
			q.ToList();
		}

		readonly Func<TestDataConnection,int,IQueryable<Parent>> _f2 = CompiledQuery.Compile(
			(TestDataConnection db, int id) => from c in db.Child from p in db.GetParentByID(id) select p);

		[Test]
		public void CompiledFunc2([IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllSapHana)] string context)
		{
			using var db = GetDataConnection(context);
			var q = _f2(db, 1);
			q.ToList();
		}

		[Test]
		public void WithTabLock([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in new Tests.Model.Functions(db).WithTabLock<Parent>()
					select p;

			q.ToList();
		}

		[Test]
		public void WithTabLock1([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in new Tests.Model.Functions(db).WithTabLock<Parent>().SchemaName("dbo")
					select p;

			q.ToList();
		}

		[Test]
		public void WithTabLock2([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in Functions.WithTabLock1<Parent>(db).SchemaName("dbo")
					select p;

			q.ToList();
		}

		[Test]
		public void WithTabLock3([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.WithTabLock<Parent>().SchemaName("dbo")
					select p;

			q.ToList();
		}

		[Test]
		public void WithTest([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent.SchemaName("dbo").With("TABLOCK,UPDLOCK")
					select p;

			q.ToList();
		}

		[Test]
		public void WithTableExpressionTest([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent.SchemaName("dbo").WithTableExpression("{0} {1} with (UpdLock)")
					select p;

			q.ToList();
		}

		[Table]
		sealed class TextOrderInvoice
		{
			[PrimaryKey, Column("ID")] public int Id       { get; set; }
			[Column("TENANTID")]       public int TenantId { get; set; }
			[Column("AMOUNT")]         public int Amount   { get; set; }

			public static readonly TextOrderInvoice[] Data =
			[
				new () { Id = 1, TenantId = 7, Amount = 9  },
				new () { Id = 2, TenantId = 7, Amount = 12 },
				new () { Id = 3, TenantId = 7, Amount = 8  },
				new () { Id = 4, TenantId = 9, Amount = 7  },
				new () { Id = 5, TenantId = 9, Amount = 20 },
			];
		}

		[Sql.TableExpression("(SELECT * FROM {0} WHERE TENANTID = {4} AND AMOUNT >= {3}) {1}")]
		static ITable<TextOrderInvoice> InvoicesOutOfTextOrder(IDataContext db, int minAmount, int tenantId)
		{
			return db.GetTable<TextOrderInvoice>(null, (MethodInfo)MethodBase.GetCurrentMethod()!, db, minAmount, tenantId);
		}

		[Sql.TableExpression("(SELECT * FROM {0} WHERE (AMOUNT = {3} OR AMOUNT > {3}) AND TENANTID = {4}) {1}")]
		static ITable<TextOrderInvoice> InvoicesRepeatedArgument(IDataContext db, int minAmount, int tenantId)
		{
			return db.GetTable<TextOrderInvoice>(null, (MethodInfo)MethodBase.GetCurrentMethod()!, db, minAmount, tenantId);
		}

		// The issue names SAP HANA and Access over ODBC, and Informix; their other clients run too. SQLite is the named-parameter control.
		// The native client of SAP HANA and Informix (DB2 client) return the right rows for this order.
		[ActiveIssue(6415, Configurations = [TestProvName.AllNativeAccess, ProviderName.SapHanaOdbc], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1, 2]{1}but was",
			Details = "The two argument values are swapped, so the rows of TenantId 9 with Amount >= 7 are returned. Measured on Access ACE over OLE DB and ODBC and on SAP HANA over ODBC; Jet was not run")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6415")]
		public void TableExpressionArgumentsOutOfTextOrder([IncludeDataSources(true, TestProvName.AllSapHana, TestProvName.AllNativeAccess, TestProvName.AllInformix, TestProvName.AllSQLiteBase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TextOrderInvoice.Data);

			var ids = InvoicesOutOfTextOrder(db, 9, 7)
				.ToList()
				.Select(i => i.Id)
				.OrderBy(i => i)
				.ToList();

			ids.ShouldBe(new[] { 1, 2 });
		}

		// The issue names SAP HANA and Access over ODBC, and Informix; their other clients run too. SQLite is the named-parameter control.
		// Access over OLE DB and Informix (DB2 client) return the right rows for the repeated argument.
		[ActiveIssue(6415, Configuration = TestProvName.AllAccessOdbc, ErrorMessage = "COUNT field incorrect",
			Details = "The SQL has three parameter markers and the command two parameters. Measured on Access ACE over ODBC; Jet was not run")]
		[ActiveIssue(6415, Configuration = ProviderName.SapHanaNative, ErrorMessage = "Parameter/Column (3) not bound.",
			Details = "The SQL has three parameter markers and the command two parameters. Measured on SAP HANA with the native client")]
		[ActiveIssue(6415, Configuration = ProviderName.SapHanaOdbc, SkipForLinqService = true, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1, 2]{1}but was",
			Details = "The SQL has three parameter markers and the command two parameters: no rows are returned. Measured on SAP HANA over ODBC, direct")]
		[ActiveIssue(6415, Configuration = ProviderName.SapHanaOdbc, SkipForNonLinqService = true, ErrorMessage = "Parameter/Column (3) not bound",
			Details = "The SQL has three parameter markers and the command two parameters. Measured on SAP HANA over ODBC, remote")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6415")]
		public void TableExpressionArgumentUsedTwice([IncludeDataSources(true, TestProvName.AllSapHana, TestProvName.AllNativeAccess, TestProvName.AllInformix, TestProvName.AllSQLiteBase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TextOrderInvoice.Data);

			var ids = InvoicesRepeatedArgument(db, 9, 7)
				.ToList()
				.Select(i => i.Id)
				.OrderBy(i => i)
				.ToList();

			ids.ShouldBe(new[] { 1, 2 });
		}

		sealed class OfferRow
		{
			public int     Id     { get; set; }
			public string? Seller { get; set; }
			public string? Tags   { get; set; }
		}

		[ActiveIssue(6359, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should not contain{0}\"O''Neil\"",
			Details = "After a DoNotParameterize table-function argument the later captured seller is inlined as a literal; measured on SQL Server 2022")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6359")]
		// SQL Server 2022: SqlFn.OpenJson (SQL Server only) is the table function that carries the DoNotParameterize argument; no control
		public void DoNotParameterizeTableFunctionArgumentKeepsLaterParameters([IncludeDataSources(true, TestProvName.AllSqlServer2022)] string context)
		{
			using var db = GetDataContext(context);

			var seller = "O'Neil";

			var query =
				from offer in db.GetTable<OfferRow>()
				from tag   in SqlFn.OpenJson(offer.Tags, "$.tags")
				where offer.Seller == seller
				select offer.Id;

			var sqlQuery = query.ToSqlQuery();

			sqlQuery.Sql.ShouldNotContain("O'Neil");
			sqlQuery.Sql.ShouldNotContain("O''Neil");
			sqlQuery.Parameters.Count.ShouldBe(1);
		}

		[Test, Category(TestCategory.FTS)]
		public void FreeTextTable1([IncludeDataSources(TestProvName.AllNorthwind)] string context)
		{
			using var db = new NorthwindDB(context);
			var q =
					from c in db.Category
					join t in db.FreeTextTable<Northwind.Category,int>(db.Category, c => c.Description, "sweetest candy bread and dry meat")
					on c.CategoryID equals t.Key
					select c;

			q.ToList();
		}

		[Test, Category(TestCategory.FTS)]
		public void FreeTextTable2([IncludeDataSources(TestProvName.AllNorthwind)] string context)
		{
			using var db = new NorthwindDB(context);
			var q =
					from t in db.FreeTextTable<Northwind.Category,int>(db.Category, c => c.Description, "sweetest candy bread and dry meat")
					join c in db.Category
					on t.Key equals c.CategoryID
					select c;

			q.ToList();
		}

		[Test, Category(TestCategory.FTS)]
		public void FreeText1([IncludeDataSources(TestProvName.AllNorthwind)] string context)
		{
			using var db = new NorthwindDB(context);
			var q =
					from t in db.Category
					where Sql.Ext.SqlServer().FreeText("sweet", t.Description)
					select t;

			var list = q.ToList();

			Assert.That(list, Is.Not.Empty);
		}

		[Test, Category(TestCategory.FTS)]
		public void FreeText2([IncludeDataSources(TestProvName.AllNorthwind)] string context)
		{
			using var db = new NorthwindDB(context);
			var q =
					from t in db.Category
					where Sql.Ext.SqlServer().FreeText("sweet", Sql.AllColumns())
					select t;

			var list = q.ToList();

			Assert.That(list, Is.Not.Empty);
		}

		[Test, Category(TestCategory.FTS)]
		public void FreeText3([IncludeDataSources(TestProvName.AllNorthwind)] string context)
		{
			using var db = new NorthwindDB(context);
			var q =
					from t in db.Category
					where Sql.Ext.SqlServer().FreeText("sweet", t)
					select t;

			var list = q.ToList();

			Assert.That(list, Is.Not.Empty);
		}

		[Test, Category(TestCategory.FTS)]
		public void FreeText4([IncludeDataSources(TestProvName.AllNorthwind)] string context)
		{
			using var db = new NorthwindDB(context);
			var q =
					from t in db.Category
					where !Sql.Ext.SqlServer().FreeText("sweet", t)
					select t;

			var list = q.ToList();

			Assert.That(list, Is.Not.Empty);
		}

		[Test]
		public void WithUpdateLock([IncludeDataSources(TestProvName.AllNorthwind)] string context)
		{
			using var db = new NorthwindDB(context);
			var q =
					from t in db.WithUpdateLock<Northwind.Category>()
					select t;

			q.ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/386"), Category(TestCategory.FTS)]
		public void FreeTextTableInnerJoin([IncludeDataSources(TestProvName.AllNorthwind)] string context)
		{
			using var db = new NorthwindDB(context);
			var q =
					from t in db.Product
					join c in db.FreeTextTable<Northwind.Category, int>(db.Category, c => c.Description, "sweetest candy bread and dry meat") on t.CategoryID equals c.Key
					orderby t.ProductName descending
					select t;
			var list = q.ToList();
			Assert.That(list, Is.Not.Empty);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/386"), Category(TestCategory.FTS)]
		public void FreeTextTableLeftJoin([IncludeDataSources(TestProvName.AllNorthwind)] string context)
		{
			using var db = new NorthwindDB(context);
			var q =
					from t in db.Product
					from c in db.FreeTextTable<Northwind.Category, int>(db.Category, c => c.Description, "sweetest candy bread and dry meat").Where(f => f.Key == t.CategoryID).DefaultIfEmpty()
					orderby t.ProductName descending
					select t;
			var list = q.ToList();
			Assert.That(list, Is.Not.Empty);
		}
	}
}
