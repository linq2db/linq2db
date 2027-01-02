using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Data;
using LinqToDB.Internal.DataProvider.Ydb;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class TakeSkipTests : TestBase
	{

		static void CheckTakeGlobalParams(IDataContext dc, int additional = 0)
		{
			CheckTakeSkipParams(dc, !LinqToDB.Common.Configuration.Linq.ParameterizeTakeSkip, additional);
		}

		static void CheckTakeSkipParams(IDataContext dc, bool inline, int additional = 0)
		{
			if (!(dc is DataConnection db))
				return;

			var commandInterceptor = new SaveCommandInterceptor();
			db.AddInterceptor(commandInterceptor);

			// check only strong providers
			if (!inline && db.DataProvider.SqlProviderFlags.AcceptsTakeAsParameter && db.DataProvider.SqlProviderFlags.AcceptsTakeAsParameterIfSkip)
				Assert.That(commandInterceptor.Parameters, Has.Length.GreaterThan(additional));
		}

		static void CheckTakeSkipParameterized(IDataContext dc, int additional = 0)
		{
			CheckTakeSkipParams(dc, false, additional);
		}

		[Test, QueryCacheTest]
		public void Take1([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			for (var i = 2; i <= 3; i++)
			{
				Assert.That((from ch in db.Child select ch).Take(i).ToList(), Has.Count.EqualTo(i));
				CheckTakeGlobalParams(db);
			}

			var currentCacheMissCount = db.Child.GetCacheMissCount();

			for (var i = 2; i <= 3; i++)
			{
				Assert.That((from ch in db.Child select ch).Take(i).ToList(), Has.Count.EqualTo(i));
				CheckTakeGlobalParams(db);
			}

			Assert.That(db.Child.GetCacheMissCount(), Is.EqualTo(currentCacheMissCount));
		}

		[Test, QueryCacheTest]
		public async Task Take1Async([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			for (var i = 2; i <= 3; i++)
			{
				Assert.That((from ch in db.Child select ch).Take(i).ToList(), Has.Count.EqualTo(i));
				CheckTakeGlobalParams(db);
			}

			var currentCacheMissCount = db.Child.GetCacheMissCount();

			for (var i = 2; i <= 3; i++)
			{
				Assert.That((await (from ch in db.Child select ch).Take(i).ToListAsync()), Has.Count.EqualTo(i));
				CheckTakeGlobalParams(db);
			}

			Assert.That(db.Child.GetCacheMissCount(), Is.EqualTo(currentCacheMissCount));
		}

		static void TakeParam(ITestDataContext dc, int n)
		{
			dc.Child.Take(() => n).ToList().Count.ShouldBe(n);

			CheckTakeSkipParameterized(dc);
		}

		static async Task TakeParamAsync(ITestDataContext dc, int n)
		{
			(await dc.Child.Take(() => n).ToListAsync()).Count.ShouldBe(n);

			CheckTakeSkipParameterized(dc);
		}

		[Test]
		public void Take2([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			TakeParam(db, 1);
		}

		[Test]
		public async Task Take2Async([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			await TakeParamAsync(db, 1);
		}

		[Test]
		public void Take3([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			(from ch in db.Child where ch.ChildID > 3 || ch.ChildID < 4 select ch)
				.Take(3)
				.ToList()
				.Count.ShouldBe(3);

			CheckTakeGlobalParams(db);
		}

		[Test]
		public async Task Take3Async([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			(await (from ch in db.Child where ch.ChildID > 3 || ch.ChildID < 4 select ch)
				.Take(3)
				.ToListAsync())
				.Count.ShouldBe(3);

			CheckTakeGlobalParams(db);
		}

		[Test]
		public void Take4([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			(from ch in db.Child where ch.ChildID >= 0 && ch.ChildID <= 100 select ch)
				.Take(3)
				.ToList()
				.Count.ShouldBe(3);

			CheckTakeGlobalParams(db);
		}

		[Test]
		public async Task Take4Async([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			(await (from ch in db.Child where ch.ChildID >= 0 && ch.ChildID <= 100 select ch)
				.Take(3)
				.ToListAsync())
				.Count.ShouldBe(3);

			CheckTakeGlobalParams(db);
		}

		[Test]
		public void Take5([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			db.Child
				.Take(3)
				.ToList()
				.Count.ShouldBe(3);

			CheckTakeGlobalParams(db);
		}

		[Test]
		public async Task Take5Async([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			(await db.Child
				.Take(3)
				.ToListAsync())
				.Count.ShouldBe(3);

			CheckTakeGlobalParams(db);
		}

		[Test]
		public void Take6([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			var expected =    Child.OrderBy(c => c.ChildID).Take(3);
			var result   = db.Child.OrderBy(c => c.ChildID).Take(3);
			Assert.That(result.ToList().SequenceEqual(expected), Is.True);
			CheckTakeGlobalParams(db);
		}

		[Test]
		public void Take7([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			Assert.That(db.Child.Take(() => 3).ToList(), Has.Count.EqualTo(3));
		}

		[Test]
		public void Take8([DataSources] string context, [Values] bool withParameters)
		{
			var n = 3;
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			Assert.That(db.Child.Take(() => n).ToList(), Has.Count.EqualTo(3));
		}

		[Test]
		public void TakeCount([DataSources(TestProvName.AllSybase)] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			Assert.That(
				db.Child.Take(5).Count(), Is.EqualTo(Child.Take(5).Count()));
			CheckTakeGlobalParams(db);
		}

		[Test, QueryCacheTest]
		public void Skip1([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			AreEqual(Child.OrderBy(_ => _.ChildID).Skip(3), db.Child.OrderBy(_ => _.ChildID).Skip(3));

			var currentCacheMissCount = db.Child.GetCacheMissCount();

			AreEqual(Child.OrderBy(_ => _.ChildID).Skip(4), db.Child.OrderBy(_ => _.ChildID).Skip(4));

			Assert.That(db.Child.GetCacheMissCount(), Is.EqualTo(currentCacheMissCount));
		}

		[Test]
		public void Skip2([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			AreEqual(
				(from ch in Child where ch.ChildID > 3 || ch.ChildID < 4 select ch).OrderBy(_ => _.ParentID).ThenBy(_ => _.ChildID).Skip(3),
				(from ch in db.Child where ch.ChildID > 3 || ch.ChildID < 4 select ch).OrderBy(_ => _.ParentID).ThenBy(_ => _.ChildID).Skip(3));
		}

		[Test]
		public void Skip3([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			AreEqual(
				(from ch in Child where ch.ChildID >= 0 && ch.ChildID <= 100 select ch).OrderBy(_ => _.ParentID).ThenBy(_ => _.ChildID).Skip(3),
				(from ch in db.Child where ch.ChildID >= 0 && ch.ChildID <= 100 select ch).OrderBy(_ => _.ParentID).ThenBy(_ => _.ChildID).Skip(3));
		}

		[Test]
		public void Skip4([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			var expected = Child.OrderByDescending(c => c.ChildID).Skip(3);
			var result   = db.Child.OrderByDescending(c => c.ChildID).Skip(3);
			Assert.That(result.ToList().SequenceEqual(expected), Is.True);
		}

		[Test]
		public void Skip5([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			AreEqual(
				   Child.OrderByDescending(c => c.ChildID).ThenBy(c => c.ParentID + 1).Skip(3),
				db.Child.OrderByDescending(c => c.ChildID).ThenBy(c => c.ParentID + 1).Skip(3));
		}

		[Test]
		public void Skip6([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			AreEqual(Child.OrderBy(_ => _.ChildID).Skip(3), db.Child.OrderBy(_ => _.ChildID).Skip(() => 3));
		}

		[Test]
		public void Skip7([DataSources] string context, [Values] bool withParameters)
		{
			var n = 3;
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			AreEqual(Child.OrderBy(_ => _.ChildID).Skip(n), db.Child.OrderBy(_ => _.ChildID).Skip(() => n));
		}

		[Test]
		public void SkipCount([DataSources(
			TestProvName.AllSybase,
			TestProvName.AllSQLite,
			TestProvName.AllYdb,
			TestProvName.AllNativeAccess)]
			string context,
			[Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			Assert.That(
				db.Child.Skip(2).Count(), Is.EqualTo(Child.Skip(2).Count()));
		}

		[Test]
		public void SkipTake1([DataSources] string context, [Values] bool withParameters)
		{
			// repeat needed for providers with positional parameters with skip parameter first
			execute(context, withParameters);
			execute(context, withParameters);

			void execute(string context, bool withParameters)
			{
				using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
				var expected =    Child.OrderByDescending(c => c.ChildID).Skip(2).Take(5);
				var result   = db.Child.OrderByDescending(c => c.ChildID).Skip(2).Take(5);
				Assert.That(result.ToList().SequenceEqual(expected), Is.True);
				CheckTakeGlobalParams(db);
			}
		}

		[ActiveIssue(6436, ErrorMessage = "Expected and result lists are different. Length:{0}But was:  8",
			Details = "Skip/Take after a projection over Take(8) are merged into the inner query and all 8 rows come back; measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6436")]
		public void SkipTakeAfterProjectionOverTake(
			[DataSources] string context,
			[Values(0, 6, 8)] int skip,
			[Values(3, 5)] int take)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.OrderBy(c => c.ChildID)
				.Take(8)
				.Select(c => new { c.ChildID })
				.Skip(skip)
				.Take(take);

			AssertQuery(query);
		}

		[ActiveIssue(6436, ErrorMessage = "Expected: property Count equal to 6{0}But was:  8",
			Details = "Skip(2) after a projection over Take(8) is merged into the inner query and all 8 rows come back; measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6436")]
		public void SkipOnlyAfterProjectionOverTake([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.OrderBy(c => c.ChildID)
				.Take(8)
				.Select(c => c.ChildID)
				.Skip(2);

			AssertQuery(query);
		}

		[Table]
		sealed class RnOrder
		{
			[PrimaryKey] public int Id     { get; set; }
			[Column]     public int Amount { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(RnOrderLine.OrderId))]
			public List<RnOrderLine> Lines { get; set; } = null!;

			public static RnOrder[] Seed()
			{
				return Enumerable
					.Range(1, 10)
					.Select(i => new RnOrder { Id = i, Amount = i * 10 })
					.ToArray();
			}
		}

		[Table]
		sealed class RnOrderLine
		{
			[PrimaryKey] public int Id      { get; set; }
			[Column]     public int OrderId { get; set; }
			[Column]     public int Qty     { get; set; }
			[Column]     public int Price   { get; set; }

			// two lines per order, Qty * Price adds up to OrderId * 10
			public static RnOrderLine[] Seed()
			{
				return Enumerable
					.Range(1, 10)
					.SelectMany(i => new[]
					{
						new RnOrderLine { Id = i * 2 - 1, OrderId = i, Qty = i, Price = 4 },
						new RnOrderLine { Id = i * 2,     OrderId = i, Qty = i, Price = 6 },
					})
					.ToArray();
			}
		}

		// SQL Server 2005/2008 and Oracle 11 are the dialects the issue reports; SQLite is its unaffected control.
		[ActiveIssue(6721, Configurations = [TestProvName.AllOracle11, TestProvName.AllSqlServer2008Minus], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[8, 7, 6, 5]{1}but was{2}order key not selected",
			Details = "The page has the right rows in the order 5, 6, 7, 8. Measured on Oracle 11 (managed client); the other clients were not run. SQL Server 2005 and 2008 are reported by the issue and not measured here")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6721")]
		public void PagingKeepsOrderByKeyNotInProjection([IncludeDataSources(true, TestProvName.AllSqlServer2008Minus, TestProvName.AllOracle11, TestProvName.AllSQLite)] string context)
		{
			using var db     = GetDataContext(context);
			using var orders = db.CreateLocalTable(RnOrder.Seed());

			var withKey = orders
				.OrderByDescending(o => o.Amount)
				.ThenBy(o => o.Id)
				.Skip(2)
				.Take(4)
				.Select(o => new { o.Id, o.Amount })
				.ToList();

			withKey
				.Select(o => o.Id)
				.ShouldBe(new[] { 8, 7, 6, 5 });

			var ids = orders
				.OrderByDescending(o => o.Amount)
				.ThenBy(o => o.Id)
				.Skip(2)
				.Take(4)
				.Select(o => o.Id)
				.ToList();

			ids.ShouldBe(new[] { 8, 7, 6, 5 }, ignoreOrder: false, customMessage: "order key not selected");
		}

		// SQL Server 2005/2008 and Oracle 11 are the dialects the issue reports; SQLite is its unaffected control.
		[ActiveIssue(6721, Configurations = [TestProvName.AllOracle11, TestProvName.AllSqlServer2008Minus], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[8, 7, 6, 5]{1}but was",
			Details = "The page has the right rows in the order 5, 6, 7, 8. Measured on Oracle 11 (managed client); the other clients were not run. SQL Server 2005 and 2008 are reported by the issue and not measured here")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6721")]
		public void PagingKeepsOrderByExpressionNotInProjection([IncludeDataSources(true, TestProvName.AllSqlServer2008Minus, TestProvName.AllOracle11, TestProvName.AllSQLite)] string context)
		{
			using var db     = GetDataContext(context);
			using var orders = db.CreateLocalTable(RnOrder.Seed());
			using var lines  = db.CreateLocalTable(RnOrderLine.Seed());

			var ids = orders
				.OrderByDescending(o => o.Lines.Sum(l => l.Qty * l.Price))
				.ThenBy(o => o.Id)
				.Skip(2)
				.Take(4)
				.Select(o => o.Id)
				.ToList();

			ids.ShouldBe(new[] { 8, 7, 6, 5 });
		}

		// Oracle 11 is the dialect the issue reports for Take without Skip; SQLite is its unaffected control.
		[ActiveIssue(6721, Configuration = TestProvName.AllOracle11, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[10, 9, 8, 7]{1}but was",
			Details = "The right rows are returned in the order 7, 8, 9, 10. Measured on Oracle 11 (managed client); the other clients were not run")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6721")]
		public void TakeKeepsOrderByKeyNotInProjection([IncludeDataSources(true, TestProvName.AllOracle11, TestProvName.AllSQLite)] string context)
		{
			using var db     = GetDataContext(context);
			using var orders = db.CreateLocalTable(RnOrder.Seed());

			var ids = orders
				.OrderByDescending(o => o.Amount)
				.ThenBy(o => o.Id)
				.Take(4)
				.Select(o => o.Id)
				.ToList();

			ids.ShouldBe(new[] { 10, 9, 8, 7 });
		}

		[Test]
		public void SkipTake2([DataSources] string context, [Values] bool withParameters)
		{
			// repeat needed for providers with positional parameters with skip parameter first
			execute(context, withParameters);
			execute(context, withParameters);

			void execute(string context, bool withParameters)
			{
				using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
				var expected =    Child.OrderByDescending(c => c.ChildID).Take(7).Skip(2);
				var result   = db.Child.OrderByDescending(c => c.ChildID).Take(7).Skip(2);
				Assert.That(result.ToList().SequenceEqual(expected), Is.True);
				CheckTakeGlobalParams(db);
			}
		}

		[Test]
		public void SkipTake3([DataSources] string context, [Values] bool withParameters)
		{
			// repeat needed for providers with positional parameters with skip parameter first
			execute(context, withParameters);
			execute(context, withParameters);

			void execute(string context, bool withParameters)
			{
				using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
				var expected = Child.OrderBy(c => c.ChildID).Skip(1).Take(7).Skip(2);
				var result   = db.Child.OrderBy(c => c.ChildID).Skip(1).Take(7).Skip(2);
				Assert.That(result.ToList().SequenceEqual(expected), Is.True);
				CheckTakeGlobalParams(db);
			}
		}

		[Test]
		public void SkipTake21([DataSources] string context, [Values] bool withParameters)
		{
			// repeat needed for providers with positional parameters with skip parameter first
			execute(context, withParameters);
			execute(context, withParameters);

			void execute(string context, bool withParameters)
			{
				using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
				var skip = 2;
				var take = 5;
				var expected =    Child.OrderByDescending(c => c.ChildID).Skip(skip).Take(take);
				var result   = db.Child.OrderByDescending(c => c.ChildID).Skip(skip).Take(take);
				Assert.That(result.ToList().SequenceEqual(expected), Is.True);
				CheckTakeGlobalParams(db);
			}
		}

		[Test]
		public void SkipTake22([DataSources] string context, [Values] bool withParameters)
		{
			// repeat needed for providers with positional parameters with skip parameter first
			execute(context, withParameters);
			execute(context, withParameters);

			void execute(string context, bool withParameters)
			{
				using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
				var skip = 2;
				var take = 7;
				var expected =    Child.OrderByDescending(c => c.ChildID).Take(take).Skip(skip);
				var result   = db.Child.OrderByDescending(c => c.ChildID).Take(take).Skip(skip);
				Assert.That(result.ToList().SequenceEqual(expected), Is.True);
				CheckTakeGlobalParams(db);
			}
		}

		[Test]
		public void SkipTake23([DataSources] string context, [Values] bool withParameters)
		{
			// repeat needed for providers with positional parameters with skip parameter first
			execute(context, withParameters);
			execute(context, withParameters);

			void execute(string context, bool withParameters)
			{
				using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
				var skip1 = 1;
				var skip2 = 2;
				var take = 7;
				var expected = Child.OrderBy(c => c.ChildID).Skip(skip1).Take(take).Skip(skip2);
				var result   = db.Child.OrderBy(c => c.ChildID).Skip(skip1).Take(take).Skip(skip2);
				Assert.That(result.ToList().SequenceEqual(expected), Is.True);
				CheckTakeGlobalParams(db);
			}
		}

		[Test]
		public void SkipTake31([DataSources(false)] string context, [Values] bool inline)
		{
			// repeat needed for providers with positional parameters with skip parameter first
			execute(context, inline);
			execute(context, inline);

			void execute(string context, bool inline)
			{
				using var db = GetDataContext(context);
				db.InlineParameters = inline;
				var skip = 2;
				var take = 5;
				var expected =    Child.OrderByDescending(c => c.ChildID).Skip(skip).Take(take);
				var result   = db.Child.OrderByDescending(c => c.ChildID).Skip(skip).Take(take);

				Assert.That(result.ToList().SequenceEqual(expected), Is.True);

				CheckTakeSkipParams(db, inline);
			}
		}

		[Test]
		public void SkipTake32([DataSources(false)] string context, [Values] bool inline)
		{
			// repeat needed for providers with positional parameters with skip parameter first
			execute(context, inline);
			execute(context, inline);

			void execute(string context, bool inline)
			{
				using var db = GetDataContext(context);
				db.InlineParameters = inline;
				var skip = 2;
				var take = 7;
				var expected =    Child.OrderByDescending(c => c.ChildID).Take(take).Skip(skip);
				var result   = db.Child.OrderByDescending(c => c.ChildID).Take(take).Skip(skip);

				Assert.That(result.ToList().SequenceEqual(expected), Is.True);

				CheckTakeSkipParams(db, inline);
			}
		}

		[Test]
		public void SkipTake33([DataSources(false)] string context, [Values] bool inline)
		{
			// repeat needed for providers with positional parameters with skip parameter first
			execute(context, inline);
			execute(context, inline);

			void execute(string context, bool inline)
			{
				using var db = GetDataContext(context);
				db.InlineParameters = inline;
				var skip1 = 1;
				var skip2 = 2;
				var take = 7;
				var expected = Child.OrderBy(c => c.ChildID).Skip(skip1).Take(take).Skip(skip2);
				var result   = db.Child.OrderBy(c => c.ChildID).Skip(skip1).Take(take).Skip(skip2);

				Assert.That(result.ToList().SequenceEqual(expected), Is.True);

				CheckTakeSkipParams(db, inline);
			}
		}

		[Test]
		public void SkipTake4([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllSybase,
			TestProvName.AllNativeAccess)]
			string context,
			[Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			var expected =    Child.OrderByDescending(c => c.ChildID).Skip(1).Take(7).OrderBy(c => c.ChildID).Skip(2);
			var result   = db.Child.OrderByDescending(c => c.ChildID).Skip(1).Take(7).OrderBy(c => c.ChildID).Skip(2);
			Assert.That(result.ToList().SequenceEqual(expected), Is.True);
			CheckTakeGlobalParams(db);
		}

		[Test]
		public void SkipTake5([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			var list = db.Child.Skip(2).Take(5).ToList();
			Assert.That(list, Has.Count.EqualTo(5));
			CheckTakeGlobalParams(db);
		}

		void SkipTake6Internal(ITestDataContext db, bool doSkip)
		{
			var q1 = from g in db.GrandChild select g;

			if (doSkip)
				q1 = q1.Skip(12);
			q1 = q1.Take(3);

			var q2 =
				from c in db.Child
				from p in q1
				where c.ParentID == p.ParentID
				select c;

			var q3 = from g in GrandChild select g;

			if (doSkip)
				q3 = q3.Skip(12);
			q3 = q3.Take(3);

			var q4 =
				from c in Child
				from p in q3
				where c.ParentID == p.ParentID
				select c;

			AreEqual(q4, q2);
		}

		[Test]
		public void SkipTake6([DataSources(
			ProviderName.SqlCe,
			TestProvName.AllSybase,
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess)]
			string context,
			[Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			SkipTake6Internal(db, false);
			CheckTakeGlobalParams(db);

			SkipTake6Internal(db, true);
			CheckTakeGlobalParams(db);
		}

		[Test]
		public void SkipTakeCount([DataSources(
			ProviderName.SqlCe,
			TestProvName.AllSybase,
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess)]
			string context,
			[Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			Assert.That(
				db.Child.Skip(2).Take(5).Count(), Is.EqualTo(Child.Skip(2).Take(5).Count()));
			CheckTakeGlobalParams(db);
		}

		[Test]
		public void SkipFirst([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			var expected = (from p in Parent where p.ParentID > 1 select p).OrderBy(_ => _.ParentID).Skip(1).First();
			var result = from p in db.GetTable<Parent>() select p;
			result = from p in result where p.ParentID > 1 select p;
			var b = result.OrderBy(_ => _.ParentID).Skip(1).First();

			Assert.That(b, Is.EqualTo(expected));
			CheckTakeGlobalParams(db);
		}

		[Test]
		public void ElementAt1([DataSources] string context, [Values(2, 3)] int at, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			Assert.That(
				(from p in db.Parent where p.ParentID > 1 select p).OrderBy(_ => _.ParentID).ElementAt(at), Is.EqualTo((from p in Parent where p.ParentID > 1 select p).OrderBy(_ => _.ParentID).ElementAt(at)));
			CheckTakeGlobalParams(db);
		}

		[Test]
		public void ElementAt2([DataSources] string context, [Values] bool withParameters)
		{
			var n = 3;
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			Assert.That(
				(from p in db.Parent where p.ParentID > 1 select p).OrderBy(_ => _.ParentID).ElementAt(() => n), Is.EqualTo((from p in Parent where p.ParentID > 1 select p).OrderBy(_ => _.ParentID).ElementAt(n)));
		}

		[Test]
		public async Task ElementAt2Async([DataSources] string context, [Values] bool withParameters)
		{
			var n = 3;
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			Assert.That(
				await (from p in db.Parent where p.ParentID > 1 select p).OrderBy(_ => _.ParentID).ElementAtAsync(() => n), Is.EqualTo((from p in Parent where p.ParentID > 1 select p).OrderBy(_ => _.ParentID).ElementAt(n)));
			CheckTakeSkipParameterized(db);
		}

		[Test]
		public void ElementAtDefault1([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			Assert.That(
				(from p in db.Parent where p.ParentID > 1 select p).OrderBy(_ => _.ParentID).ElementAtOrDefault(3), Is.EqualTo((from p in Parent where p.ParentID > 1 select p).OrderBy(_ => _.ParentID).ElementAtOrDefault(3)));
			CheckTakeGlobalParams(db);
		}

		[Test]
		public void ElementAtDefault2([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			Assert.That((from p in db.Parent where p.ParentID > 1 select p).ElementAtOrDefault(300000), Is.Null);
			CheckTakeGlobalParams(db);
		}

		[Test]
		public void ElementAtDefault3([DataSources] string context, [Values] bool withParameters)
		{
			var n = 3;
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			Assert.That(
				(from p in db.Parent where p.ParentID > 1 select p).OrderBy(_ => _.ParentID).ElementAtOrDefault(() => n), Is.EqualTo((from p in Parent where p.ParentID > 1 select p).OrderBy(_ => _.ParentID).ElementAtOrDefault(n)));
			CheckTakeSkipParameterized(db);
		}

		[Test]
		public async Task ElementAtDefault3Async([DataSources] string context, [Values] bool withParameters)
		{
			var n = 3;
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			Assert.That(
				await (from p in db.Parent where p.ParentID > 1 select p).OrderBy(_ => _.ParentID).ElementAtOrDefaultAsync(() => n), Is.EqualTo((from p in Parent where p.ParentID > 1 select p).OrderBy(_ => _.ParentID).ElementAtOrDefault(n)));
			CheckTakeSkipParameterized(db);
		}

		[Test]
		public void ElementAtDefault4([DataSources] string context, [Values] bool withParameters)
		{
			var n = 300000;
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			Assert.That((from p in db.Parent where p.ParentID > 1 select p).ElementAtOrDefault(() => n), Is.Null);
			CheckTakeSkipParameterized(db);
		}

		[Test, QueryCacheTest]
		public void ElementAtDefault5([DataSources] string context, [Values(2,3)] int idx, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));

			// Warm the compiled query so the measured re-run below is a cache hit whichever case NUnit ran
			// first. The assertion used to rely on idx == 2 having run before idx == 3. [QueryCacheTest]
			// already makes this test globally exclusive and lifts the cache-entry cap for its duration.
			db.Person.OrderBy(p => p.LastName).ElementAtOrDefault(idx);

			var missCount = db.Person.GetCacheMissCount();
			Assert.That(
				db.Person.OrderBy(p => p.LastName).ElementAtOrDefault(idx), Is.EqualTo(Person.OrderBy(p => p.LastName).ElementAtOrDefault(idx)));
			CheckTakeGlobalParams(db);

			// idx == 3 only: [QueryCacheTest] lifts the cache-entry cap, so entries survive between cases
			// and only the first case for a provider compiles anything. That first execution registers two
			// misses, not one - the initial literal-inlined variant and then the parametrised one - so its
			// delta is nonzero however it is warmed. Later cases find the shape cached and see zero.
			if (idx == 3)
				Assert.That(missCount, Is.EqualTo(db.Person.GetCacheMissCount()));
		}

		[Test]
		public void TakeWithPercent([IncludeDataSources(true, TestProvName.AllAccess, TestProvName.AllSqlServer)] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			var q = db.Person.Take(50, TakeHints.Percent).Select(_ => _);

			Assert.That(q, Is.Not.Empty);

			var sql = q.ToSqlQuery().Sql;
			Assert.That(sql, Does.Contain("PERCENT"));
			CheckTakeGlobalParams(db);

		}

		[Test]
		public void TakeWithPercent1([IncludeDataSources(TestProvName.AllAccess, TestProvName.AllSqlServer)] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			var q = db.Person.Take(() => 50, TakeHints.Percent).Select(_ => _);

			Assert.That(q, Is.Not.Empty);

			var sql = q.ToSqlQuery().Sql;
			Assert.That(sql, Does.Contain("PERCENT"));

		}

		[Test]
		public void TakeWithTies([IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllAccessLibRed)] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			var q = db.Person.OrderBy(_ => _.FirstName).Take(50, TakeHints.WithTies | TakeHints.Percent).Select(_ => _);

			Assert.That(q, Is.Not.Empty);

			var sql = q.ToSqlQuery().Sql;
			Assert.That(sql, Does.Contain("PERCENT"));
			Assert.That(sql, Does.Contain("WITH"));
			CheckTakeGlobalParams(db);

		}

		[Test]
		public void TakeWithTies2([IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllAccessLibRed)] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			var q = db.Person.OrderBy(_ => _.FirstName).Take(() => 50, TakeHints.WithTies | TakeHints.Percent).Select(_ => _);

			Assert.That(q, Is.Not.Empty);

			var sql = q.ToSqlQuery().Sql;
			Assert.That(sql, Does.Contain("PERCENT"));
			Assert.That(sql, Does.Contain("WITH"));

		}

		[Test]
		public void SkipTakeWithTies([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(() => db.Person.Skip(1).Take(() => 50, TakeHints.WithTies | TakeHints.Percent).Select(_ => _).ToList(), Throws.TypeOf<LinqToDBException>());

			Assert.That(() => db.Person.Take(() => 50, TakeHints.WithTies | TakeHints.Percent).Skip(1).Select(_ => _).ToList(), Throws.TypeOf<LinqToDBException>());
		}

		[Test]
		public void TakeWithHintsFails([IncludeDataSources(ProviderName.SqlCe, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(() => db.Parent.Take(10, TakeHints.Percent).ToList(), Throws.TypeOf<LinqToDBException>());
		}

		[ActiveIssue("https://github.com/ydb-platform/ydb/issues/46197", Configuration = TestProvName.AllYdb, ErrorTypeName = "Ydb.Sdk.Ado.YdbException", ErrorMessage = "dq_opt_phy_finalizing.cpp",
			Details = "YDB 26.1.1.20 server optimizer assertion (dq_opt_phy_finalizing.cpp:540 'requirement false failed') on a LEFT JOIN of two LIMIT-ed UNION ALL subqueries; regression from the release's Shuffle Elimination.")]
		[Test]
		public void TakeSkipJoin([DataSources(TestProvName.AllSybase)] string context, [Values] bool withParameters)
		{
			// orderby needed to preserve stable test results
			// but access returns wrong number of records if orderby applied to subquery with take
			var orderUnsupported = context.IsAnyOf(TestProvName.AllAccess);

			// The YDB server drops the session after the #46197 assertion, so the next case can draw it dead from the
			// pool and fail BadSession instead of the gated error; the YDB policy retries that on a fresh session.
			using var db = GetDataContext(context, o =>
			{
				o = o.UseParameterizeTakeSkip(withParameters);
				return context.IsAnyOf(TestProvName.AllYdb) ? o.UseRetryPolicy(new YdbRetryPolicy()) : o;
			});
			var types = db.Types.ToList();

			var q1 = types.Concat(types).Take(15);
			var q2 = db.Types.Concat(db.Types).Take(15);

			if (!orderUnsupported)
			{
				q1 = q1.OrderBy(_ => _.ID);
				q2 = q2.OrderBy(_ => _.ID);
			}

			AreEqual(
				from e in q1
				from p in q1.Where(_ => _.ID == e.ID).DefaultIfEmpty()
				select new { e.ID, p.SmallIntValue },
				from e in q2
				from p in q2.Where(_ => _.ID == e.ID).DefaultIfEmpty()
				select new { e.ID, p.SmallIntValue }
				);
			CheckTakeGlobalParams(db);
		}

		public class Batch
		{
			[PrimaryKey]
			public int Id { get; set; }
			[Column]
			public string? Value { get; set; }

			[Association(ThisKey = "Id", OtherKey = "BatchId", CanBeNull = false)]
			public List<Confirmation> Confirmations { get; set; } = null!;
		}

		public class Confirmation
		{
			[Column]
			public int BatchId { get; set; }
			[Column]
			public DateTime Date { get; set; }
		}

		[Test]
		public void FirstOrDefaultInSubQuery([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllAccess, TestProvName.AllSqlServer)] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			using (db.CreateLocalTable(new[]
			{
				new Batch { Id = 1, Value = "V1" },
				new Batch { Id = 2, Value = "V2" },
				new Batch { Id = 3, Value = "V3" },
			}))
			using (db.CreateLocalTable(new[]
			{
				new Confirmation { BatchId = 1, Date = DateTime.Parse("09 Apr 2019 14:30:00 GMT", DateTimeFormatInfo.InvariantInfo) },
				new Confirmation { BatchId = 2, Date = DateTime.Parse("09 Apr 2019 14:30:20 GMT", DateTimeFormatInfo.InvariantInfo) },
				new Confirmation { BatchId = 2, Date = DateTime.Parse("09 Apr 2019 14:30:25 GMT", DateTimeFormatInfo.InvariantInfo) },
				new Confirmation { BatchId = 3, Date = DateTime.Parse("09 Apr 2019 14:30:35 GMT", DateTimeFormatInfo.InvariantInfo) },
			}))
			{

				var query = db.GetTable<Batch>()
					.OrderByDescending(x => x.Id)
					.Select(x => new
					{
						BatchId = x.Id,
						CreationDate = x.Confirmations.FirstOrDefault()!.Date,
						x.Value,
					})
					.Take(2)
					.OrderBy(x => x.BatchId);

				var res = query.ToList();

				Assert.That(res, Has.Count.EqualTo(2));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(res[0].BatchId, Is.EqualTo(2));
					Assert.That(res[0].Value, Is.EqualTo("V2"));
					Assert.That(res[1].BatchId, Is.EqualTo(3));
					Assert.That(res[1].Value, Is.EqualTo("V3"));
					Assert.That(res[0].CreationDate, Is.EqualTo(DateTime.Parse("09 Apr 2019 14:30:20 GMT", DateTimeFormatInfo.InvariantInfo)));
					Assert.That(res[1].CreationDate, Is.EqualTo(DateTime.Parse("09 Apr 2019 14:30:35 GMT", DateTimeFormatInfo.InvariantInfo)));
				}

				CheckTakeGlobalParams(db);
			}
		}

		sealed class TakeSkipClass
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.VarChar, Length = 10)]
			public string? Value { get; set; }

			private bool Equals(TakeSkipClass other)
			{
				return string.Equals(Value, other.Value, StringComparison.Ordinal);
			}

			public override bool Equals(object? obj)
			{
				if (ReferenceEquals(null, obj)) return false;
				if (ReferenceEquals(this, obj)) return true;
				if (obj.GetType() != typeof(TakeSkipClass)) return false;
				return Equals((TakeSkipClass)obj);
			}

			public override int GetHashCode()
			{
				return (Value != null ? Value.GetHashCode() : 0);
			}

			public static TakeSkipClass[] TestData1 =
			[
				new TakeSkipClass { Id = 1, Value = "PIPPO" },
				new TakeSkipClass { Id = 2, Value = "PLUTO" },
				new TakeSkipClass { Id = 3, Value = "PLUTO" },
				new TakeSkipClass { Id = 4, Value = "BOLTO" },
			];

			public static TakeSkipClass[] TestData2 =
			[
				new TakeSkipClass { Id = 1, Value = "Value1" },
				new TakeSkipClass { Id = 2, Value = "Value2" },
				new TakeSkipClass { Id = 3, Value = "Value3" },
				new TakeSkipClass { Id = 4, Value = "Value4" },
				new TakeSkipClass { Id = 5, Value = "Value5" },
				new TakeSkipClass { Id = 6, Value = "Value6" },
				new TakeSkipClass { Id = 7, Value = "Value7" },
				new TakeSkipClass { Id = 8, Value = "Value8" },
			];
		}

		// Sybase, Informix: doesn't support TOP/FIRST in subqueries
		[Test]
		public void GroupTakeAnyTest([DataSources(TestProvName.AllSybase, TestProvName.AllInformix)] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			using var tempTable = db.CreateLocalTable(TakeSkipClass.TestData1);

			var actual = tempTable
					.GroupBy(item => item.Value)
					.Where(group => group.Count() > 1)
					.Select(item => item.Key)
					.Take(1)
					.Any();

			var expected = TakeSkipClass.TestData1
					.GroupBy(item => item.Value)
					.Where(group => group.Count() > 1)
					.Select(item => item.Key)
					.Take(1)
					.Any();

			Assert.That(actual, Is.EqualTo(expected));
			CheckTakeGlobalParams(db);
		}

		[Test]
		public void DistinctTakeTest([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			using var tempTable = db.CreateLocalTable(TakeSkipClass.TestData1);

			var actual = tempTable.Select(r => r.Value)
					.Distinct()
					.Take(3)
					.ToArray();

			var expected = TakeSkipClass.TestData1.Select(r => r.Value)
					.Distinct()
					.Take(3)
					.ToArray();

			AreEqual(expected, actual);
			CheckTakeGlobalParams(db);
		}

		[Test]
		public void OrderByTakeTest([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			using var tempTable = db.CreateLocalTable(TakeSkipClass.TestData1);

			var actual = tempTable
					.OrderBy(t => t.Value)
					.Take(2)
					.ToArray();

			var expected = TakeSkipClass.TestData1
					.OrderBy(t => t.Value)
					.Take(2)
					.ToArray();

			Assert.That(actual, Is.EqualTo(expected));
			CheckTakeGlobalParams(db);
		}

		[Test]
		public void MultipleTake1([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			using var tempTable = db.CreateLocalTable(TakeSkipClass.TestData1);

			var actual = tempTable
					.OrderBy(t => t.Value)
					.Take(3)
					.Take(2)
					.ToArray();

			var expected = TakeSkipClass.TestData1
					.OrderBy(t => t.Value)
					.Take(3)
					.Take(2)
					.ToArray();

			Assert.That(actual, Is.EqualTo(expected));

			if (db is TestDataConnection cn)
			{
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("iif"));
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("case"));
			}

			CheckTakeGlobalParams(db);
		}

		[Test]
		public void MultipleTake2([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			using var tempTable = db.CreateLocalTable(TakeSkipClass.TestData1);

			var actual = tempTable
					.OrderBy(t => t.Value)
					.Take(2)
					.Take(3)
					.ToArray();

			var expected = TakeSkipClass.TestData1
					.OrderBy(t => t.Value)
					.Take(2)
					.Take(3)
					.ToArray();

			Assert.That(actual, Is.EqualTo(expected));

			if (db is TestDataConnection cn)
			{
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("iif"));
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("case"));
			}

			CheckTakeGlobalParams(db);
		}

		[Test]
		public void MultipleTake3([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			using var tempTable = db.CreateLocalTable(TakeSkipClass.TestData2);

			var actual = tempTable
					.OrderBy(t => t.Value)
					.Take(1)
					.Take(3)
					.Take(2)
					.ToArray();

			var expected = TakeSkipClass.TestData2
					.OrderBy(t => t.Value)
					.Take(1)
					.Take(3)
					.Take(2)
					.ToArray();

			Assert.That(actual, Is.EqualTo(expected));

			if (db is TestDataConnection cn)
			{
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("iif"));
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("case"));
			}

			CheckTakeGlobalParams(db);
		}

		[Test]
		public void MultipleTake4([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			using var tempTable = db.CreateLocalTable(TakeSkipClass.TestData2);

			var actual = tempTable
					.OrderBy(t => t.Value)
					.Take(2)
					.Take(3)
					.Take(1)
					.ToArray();

			var expected = TakeSkipClass.TestData2
					.OrderBy(t => t.Value)
					.Take(2)
					.Take(3)
					.Take(1)
					.ToArray();

			Assert.That(actual, Is.EqualTo(expected));

			if (db is TestDataConnection cn)
			{
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("iif"));
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("case"));
			}

			CheckTakeGlobalParams(db);
		}

		[Test]
		public void MultipleSkip1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tempTable = db.CreateLocalTable(TakeSkipClass.TestData1);

			var actual = tempTable
					.OrderBy(t => t.Value)
					.Skip(1)
					.Skip(2)
					.ToArray();

			var expected = TakeSkipClass.TestData1
					.OrderBy(t => t.Value)
					.Skip(1)
					.Skip(2)
					.ToArray();

			Assert.That(actual, Is.EqualTo(expected));

			if (db is TestDataConnection cn)
			{
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("iif"));
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("case"));
			}
		}

		[Test]
		public async Task MultipleSkip1Async([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tempTable = db.CreateLocalTable(TakeSkipClass.TestData1);

			var actual = await tempTable
					.OrderBy(t => t.Value)
					.Skip(1)
					.Skip(2)
					.ToArrayAsync();

			var expected = TakeSkipClass.TestData1
					.OrderBy(t => t.Value)
					.Skip(1)
					.Skip(2)
					.ToArray();

			Assert.That(actual, Is.EqualTo(expected));

			if (db is TestDataConnection cn)
			{
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("iif"));
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("case"));
			}
		}

		[Test, QueryCacheTest]
		public void MultipleSkip2([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			using var tempTable = db.CreateLocalTable(TakeSkipClass.TestData1);
			for (int i = 1; i <= 2; i++)
			{
				var missCount = tempTable.GetCacheMissCount();

				var actual = tempTable
						.OrderBy(t => t.Value)
						.Skip(2)
						.Skip(i)
						.ToArray();

				var expected = TakeSkipClass.TestData1
						.OrderBy(t => t.Value)
						.Skip(2)
						.Skip(i)
						.ToArray();

				Assert.That(actual, Is.EqualTo(expected));

				if (db is TestDataConnection cn)
				{
					Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("iif"));
					Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("case"));
				}

				if (i == 2)
					Assert.That(missCount, Is.EqualTo(tempTable.GetCacheMissCount()));

			}
		}

		[Test]
		public void MultipleSkip3([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			using var tempTable = db.CreateLocalTable(TakeSkipClass.TestData2);

			var actual = tempTable
					.OrderBy(t => t.Value)
					.Skip(2)
					.Skip(3)
					.Skip(1)
					.ToArray();

			var expected = TakeSkipClass.TestData2
					.OrderBy(t => t.Value)
					.Skip(2)
					.Skip(3)
					.Skip(1)
					.ToArray();

			Assert.That(actual, Is.EqualTo(expected));

			if (db is TestDataConnection cn)
			{
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("iif"));
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("case"));
			}
		}

		[Test]
		public void MultipleSkip4([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			using var tempTable = db.CreateLocalTable(TakeSkipClass.TestData2);

			var actual = tempTable
					.OrderBy(t => t.Value)
					.Skip(1)
					.Skip(3)
					.Skip(2)
					.ToArray();

			var expected = TakeSkipClass.TestData2
					.OrderBy(t => t.Value)
					.Skip(1)
					.Skip(3)
					.Skip(2)
					.ToArray();

			Assert.That(actual, Is.EqualTo(expected));

			if (db is TestDataConnection cn)
			{
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("iif"));
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("case"));
			}
		}

		[Test]
		public void MultipleTakeSkip1([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			using var tempTable = db.CreateLocalTable(TakeSkipClass.TestData2);

			var actual = tempTable
					.OrderBy(t => t.Value)
					.Take(6)
					.Skip(2)
					.Take(2)
					.Skip(1)
					.ToArray();

			var expected = TakeSkipClass.TestData2
					.OrderBy(t => t.Value)
					.Take(6)
					.Skip(2)
					.Take(2)
					.Skip(1)
					.ToArray();

			Assert.That(actual, Is.EqualTo(expected));

			if (db is TestDataConnection cn)
			{
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("iif"));
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("case"));
			}

			CheckTakeGlobalParams(db);
		}

		[Test]
		public void MultipleTakeSkip2([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			using var tempTable = db.CreateLocalTable(TakeSkipClass.TestData2);

			var actual = tempTable
					.OrderBy(t => t.Value)
					.Skip(2)
					.Take(5)
					.Skip(1)
					.Take(2)
					.ToArray();

			var expected = TakeSkipClass.TestData2
					.OrderBy(t => t.Value)
					.Skip(2)
					.Take(5)
					.Skip(1)
					.Take(2)
					.ToArray();

			Assert.That(actual, Is.EqualTo(expected));

			if (db is TestDataConnection cn)
			{
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("iif"));
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("case"));
			}

			CheckTakeGlobalParams(db);
		}

		[Test]
		public void MultipleTakeSkip3([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			using var tempTable = db.CreateLocalTable(TakeSkipClass.TestData2);

			var actual = tempTable
					.OrderBy(t => t.Value)
					.Take(8)
					.Skip(1)
					.Take(4)
					.Skip(1)
					.Take(2)
					.Skip(1)
					.ToArray();

			var expected = TakeSkipClass.TestData2
					.OrderBy(t => t.Value)
					.Take(8)
					.Skip(1)
					.Take(4)
					.Skip(1)
					.Take(2)
					.Skip(1)
					.ToArray();

			Assert.That(actual, Is.EqualTo(expected));

			if (db is TestDataConnection cn)
			{
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("iif"));
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("case"));
			}

			CheckTakeGlobalParams(db);
		}

		[Test]
		public void MultipleTakeSkip4([DataSources] string context, [Values] bool withParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(withParameters));
			using var tempTable = db.CreateLocalTable(TakeSkipClass.TestData2);

			var actual = tempTable
					.OrderBy(t => t.Value)
					.Skip(1)
					.Take(8)
					.Skip(1)
					.Take(4)
					.Skip(1)
					.Take(2)
					.ToArray();

			var expected = TakeSkipClass.TestData2
					.OrderBy(t => t.Value)
					.Skip(1)
					.Take(8)
					.Skip(1)
					.Take(4)
					.Skip(1)
					.Take(2)
					.ToArray();

			Assert.That(actual, Is.EqualTo(expected));

			if (db is TestDataConnection cn)
			{
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("iif"));
				Assert.That(cn.LastQuery!.ToLowerInvariant(), Does.Not.Contain("case"));
			}

			CheckTakeGlobalParams(db);
		}

		[Test, QueryCacheTest]
		public void SkipTakeCaching([DataSources] string context, [Values(1, 2)] int skip, [Values(1, 2)] int take)
		{
			using var db = GetDataContext(context);

			// Warm with a baseline combo so the parametrised (skip, take) below reuses the same compiled
			// query - verifying skip/take are parametrised, not baked into SQL - whichever case NUnit ran
			// first. The assertion used to rely on (1, 1) having run before the others, which case ordering
			// no longer guarantees. [QueryCacheTest] already routes this test to the globally-exclusive lane
			// and lifts the cache-entry cap for its duration, so no other lane can perturb the counters and
			// nothing can be evicted meanwhile.
			db.Parent.OrderBy(t => t.Value1).Skip(1).Take(1).ToArray();

			var cacheMissCount = db.Parent.GetCacheMissCount();

			var result = db.Parent
				.OrderBy(t => t.Value1)
				.Skip(skip)
				.Take(take)
				.ToArray();

			// Skips the (1, 1) case for the same reason ElementAtDefault5 skips idx == 2: it is the first
			// case to run, and a first execution registers more than one miss.
			if (skip > 1 || take > 1)
				db.Parent.GetCacheMissCount().ShouldBe(cacheMissCount);
		}

		[AttributeUsage(AttributeTargets.Parameter)]
		sealed class CorrelatedSubqueryDataSourcesAttribute : DataSourcesAttribute
		{
			public static string[] Unsupported = new[]
			{
				TestProvName.AllNativeAccess,
				TestProvName.AllSQLite,
				TestProvName.AllOracle,
				TestProvName.AllMySql,
				TestProvName.AllSybase,
				TestProvName.AllSqlServer,
				ProviderName.DB2,
				ProviderName.SqlCe,
				TestProvName.AllSapHana,
			}.SelectMany(_ => _.Split(',')).ToArray();

			public CorrelatedSubqueryDataSourcesAttribute(params string[] except) : base(
				Unsupported.Concat(except.SelectMany(_ => _.Split(','))).ToArray())
			{
			}
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/269")]
		public void CorrelatedSubqueryTakeAny([CorrelatedSubqueryDataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var q = db.Patient
					.Where(pat => db.Person
						.Where(per => per.ID == pat.PersonID)
						.OrderByDescending(per => per.FirstName)
						.Select(c => c.Patient!.Diagnosis)
						.Take(1)
						.Any(_ => _.Contains("with")));

			var e = Patient
					.Where(pat => Person
						.Where(per => per.ID == pat.PersonID)
						.OrderByDescending(per => per.FirstName)
						.Select(c => c.Patient!.Diagnosis)
						.Take(1)
						.Any(_ => _.Contains("with")));

			AreEqual(e, q);
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/269")]
		public void CorrelatedSubqueryDistinctAny([CorrelatedSubqueryDataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var q = db.Patient
					.Where(pat => db.Person
						.Where(per => per.ID == pat.PersonID)
						.OrderByDescending(per => per.FirstName)
						.Select(c => c.Patient!.Diagnosis)
						.Distinct()
						.Any(_ => _.Contains("with")));

			// DISTINCT should be optimized out
			Assert.That(q.EnumQueries().All(x => !x.Select.IsDistinct), Is.True);

			var e = Patient
					.Where(pat => Person
						.Where(per => per.ID == pat.PersonID)
						.OrderByDescending(per => per.FirstName)
						.Select(c => c.Patient!.Diagnosis)
						.Distinct()
						.Any(_ => _.Contains("with")));

			AreEqual(e, q);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/269")]
		public void CorrelatedSubquerySkipThenDistinctAny([CorrelatedSubqueryDataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);
			var q = db.Patient
					.Where(pat => db.Person
						.Where(per => per.ID == pat.PersonID)
						.OrderByDescending(per => per.FirstName)
						.Select(c => c.Patient!.Diagnosis)
						.Skip(0)
						.Distinct()
						.Any(_ => _.Contains("with")));

			var e = Patient
					.Where(pat => Person
						.Where(per => per.ID == pat.PersonID)
						.OrderByDescending(per => per.FirstName)
						.Select(c => c.Patient!.Diagnosis)
						.Skip(0)
						.Distinct()
						.Any(_ => _.Contains("with")));

			AreEqual(e, q);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/269")]
		public void CorrelatedSubqueryDistinctThenSkipAny([CorrelatedSubqueryDataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);
			var q = db.Patient
					.Where(pat => db.Person
						.Where(per => per.ID == pat.PersonID)
						.OrderByDescending(per => per.FirstName)
						.Select(c => c.Patient!.Diagnosis)
						.Distinct()
						.Skip(0)
						.Any(_ => _.Contains("with")));

			var e = Patient
					.Where(pat => Person
						.Where(per => per.ID == pat.PersonID)
						.OrderByDescending(per => per.FirstName)
						.Select(c => c.Patient!.Diagnosis)
						.Distinct()
						.Skip(0)
						.Any(_ => _.Contains("with")));

			AreEqual(e, q);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/269")]
		public void CorrelatedSubquerySkipAny([CorrelatedSubqueryDataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);
			var q = db.Patient
					.Where(pat => db.Person
						.Where(per => per.ID == pat.PersonID)
						.OrderByDescending(per => per.FirstName)
						.Select(c => c.Patient!.Diagnosis)
						.Skip(0)
						.Any(_ => _.Contains("with")));

			var e = Patient
					.Where(pat => Person
						.Where(per => per.ID == pat.PersonID)
						.OrderByDescending(per => per.FirstName)
						.Select(c => c.Patient!.Diagnosis)
						.Skip(0)
						.Any(_ => _.Contains("with")));

			AreEqual(e, q);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2785")]
		public void TakeOnSelfJoinProjection([IncludeDataSources(TestProvName.AllOracle, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var query = from a in db.Person
						join b in  db.Person on a.ID equals b.ID
						select new { Id = a.ID, Id2 = b.ID };

			var res = query.Take(10).ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2785")]
		public void OrderByAfterTakeOnSelfJoinProjection([IncludeDataSources(TestProvName.AllOracle, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var query = from a in db.Person
						join b in  db.Person on a.ID equals b.ID
						select new { Id = a.ID, Id2 = b.ID };

			query.Take(10).OrderBy(_ => _.Id2).ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/817")]
		public void TakeWithoutOrderEmptyProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var result = db.GetTable<Person>().Take(1).Select(_ => new { }).ToList();

			Assert.That(result, Has.Count.EqualTo(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/817")]
		public void SkipWithoutOrderEmptyProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var cnt = db.GetTable<Person>().Count();

			var result = db.GetTable<Person>().Skip(1).Select(_ => new { }).ToList();

			Assert.That(result, Has.Count.EqualTo(cnt - 1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/817")]
		public void SkipTakeWithoutOrderEmptyProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var result = db.GetTable<Person>().Skip(1).Take(1).Select(_ => new { }).ToList();

			Assert.That(result, Has.Count.EqualTo(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/817")]
		public void SkipZeroTakeWithoutOrderEmptyProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var result = db.GetTable<Person>().Skip(0).Take(1).Select(_ => new { }).ToList();

			Assert.That(result, Has.Count.EqualTo(1));
		}
	}
}
