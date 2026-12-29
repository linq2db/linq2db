using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Data;
using LinqToDB.DataProvider;
using LinqToDB.DataProvider.PostgreSQL;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.Internal.DataProvider.PostgreSQL;
using LinqToDB.Internal.DataProvider.SQLite;
using LinqToDB.Internal.DataProvider.Ydb;
using LinqToDB.Internal.Linq;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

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

		// A TAKE/SKIP that is a constant of the query (First/Single, the Expression<Func<int>> overloads with a
		// literal) cannot change between executions, so the command text must be built once and then reused
		// instead of being rendered on every execution.
		[Test, QueryCacheTest]
		public void ConstantTakeSkipReusesCommand([DataSources(false)] string context, [Values] bool parameterizeTakeSkip, [Values] bool inlineParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(parameterizeTakeSkip));
			db.InlineParameters = inlineParameters;

			var persons = db.Person.OrderBy(p => p.ID);

			var expected = Person
				.OrderBy(p => p.ID)
				.Select(p => p.ID)
				.ToArray();

			ShouldReuseCommand(persons, q => q.First(),            r => r.ID.ShouldBe(expected[0]));
			ShouldReuseCommand(persons, q => q.ElementAt(() => 1), r => r.ID.ShouldBe(expected[1]));

			ShouldReuseCommand(
				persons,
				q => q.FirstOrDefault(),
				r => r
					.ShouldNotBeNull()
					.ID
					.ShouldBe(expected[0]));

			ShouldReuseCommand(
				persons,
				q => q
					.Take(() => 1)
					.Single(),
				r => r.ID.ShouldBe(expected[0]));

			ShouldReuseCommand(
				persons,
				q => q
					.Take(() => 1)
					.SingleOrDefault(),
				r => r
					.ShouldNotBeNull()
					.ID
					.ShouldBe(expected[0]));

			ShouldReuseCommand(
				persons
					.Take(() => 2)
					.Select(p => p.ID),
				r => r.ShouldBe(expected.Take(2)));

			var secondAndThird = expected
				.Skip(1)
				.Take(2);

			ShouldReuseCommand(
				persons
					.Skip(() => 1)
					.Take(() => 2)
					.Select(p => p.ID),
				r => r.ShouldBe(secondAndThird));

			// different literals are different queries, not one cached text
			persons
				.Take(() => 3)
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe(expected.Take(3));

			persons
				.Skip(() => 2)
				.Take(() => 1)
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe(expected.Skip(2).Take(1));

			persons
				.ElementAt(() => 2)
				.ID
				.ShouldBe(expected[2]);
		}

		// Access and Informix cannot render a zero TOP/FIRST
		static int[] GetCounts(string context)
		{
			return context.IsAnyOf(TestProvName.AllAccess, TestProvName.AllInformix) ? new[] { 2, 1, 3, 2 } : new[] { 0, 2, 0, 1, 3, 0 };
		}

		// The number of statements rendered into command text on this thread. The rendered commands are cached
		// inside the query and are not reachable from the tests, so reuse is observed as the absence of a render.
		// Only BUGCHECK builds (Debug, Azure) have the counter; elsewhere reuse is not checked.
		static long GetRenderCount()
		{
#if BUGCHECK
			return LinqToDB.Internal.SqlProvider.RenderDiagnostics.BuildSqlCount;
#else
			return 0;
#endif
		}

		// Runs the query twice and checks that the second execution reuses the command built by the first. With reuses
		// false, for a provider that renders the query on every execution, it checks the rows of both executions only.
		static void ShouldReuseCommand<T, TResult>(IQueryable<T> query, Expression<Func<IQueryable<T>, TResult>> execute, Action<TResult> check, bool reuses = true)
		{
			var run = execute.Compile();

			check(run(query));

			var renders = GetRenderCount();

			check(run(query));

			if (reuses)
			{
				GetRenderCount()
					.ShouldBe(renders, "the second execution rendered the command text again");
			}
		}

		// Runs the query twice and checks that the second execution reuses the command built by the first. With reuses
		// false, for a provider that renders the query on every execution, it checks the rows of both executions only.
		static void ShouldReuseCommand<T>(IQueryable<T> query, Action<T[]> check, bool reuses = true)
		{
			check(query.ToArray());

			var renders = GetRenderCount();

			check(query.ToArray());

			if (reuses)
			{
				GetRenderCount()
					.ShouldBe(renders, "the second execution rendered the command text again");
			}
		}

		// A TAKE/SKIP taken from a variable must render its current value on every execution, whether it is
		// sent as a parameter or inlined into the SQL text.
		[Test, QueryCacheTest]
		public void VariableTakeSkipUsesCurrentValue([DataSources] string context, [Values] bool parameterizeTakeSkip, [Values] bool inlineParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(parameterizeTakeSkip));
			db.InlineParameters = inlineParameters;

			var persons  = db.Person.OrderBy(p => p.ID);
			var sqlTexts = new HashSet<string>();

			var expected = Person
				.OrderBy(p => p.ID)
				.Select(p => p.ID)
				.ToArray();

			for (var n = 1; n <= 3; n++)
			{
				persons
					.Take(n)
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe(expected.Take(n));

				if (db is DataConnection dc)
					sqlTexts.Add(dc.LastQuery!);

				persons
					.Take(() => n)
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe(expected.Take(n));

				persons
					.Skip(n)
					.Take(1)
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe(expected.Skip(n).Take(1));

				persons
					.Skip(() => n)
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe(expected.Skip(n));

				persons
					.ElementAt(n)
					.ID
					.ShouldBe(expected[n]);

				persons
					.ElementAt(() => n)
					.ID
					.ShouldBe(expected[n]);

				persons
					.Skip(n)
					.First()
					.ID
					.ShouldBe(expected[n]);

				persons
					.Skip(1)
					.Skip(n)
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe(expected.Skip(1 + n));

				persons
					.Take(3)
					.Take(n)
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe(expected.Take(n));
			}

			if (!parameterizeTakeSkip)
			{
				// the value is inlined into the SQL text, so the text must be rendered per execution
				var query = persons.Take(1);

				query
					.ToArray()
					.Length
					.ShouldBe(1);

				// a remote context marks the statement on the server, not the client's copy
				if (db is DataConnection)
				{
					query
						.GetStatement()
						.IsParameterDependent
						.ShouldBeTrue();

					sqlTexts.Count.ShouldBe(3);
				}
			}
		}

		sealed class CountHolder
		{
			public int Count;
		}

		// Pins a query's cached state after its first run, so later runs can check that they reused it.
		sealed class CachedQueryState
		{
			public CachedQueryState(Func<QueryInfo> getInfo)
			{
				_getInfo = getInfo;
				_info    = getInfo();
			}

			readonly Func<QueryInfo> _getInfo;
			readonly QueryInfo       _info;

			// The same compiled query ran.
			public void ShouldBeReused()
			{
				ShouldBeReused(_getInfo());
			}

			public void ShouldBeReused(QueryInfo info)
			{
				info.ShouldBeSameAs(_info);
			}
		}

		// The count is read when the query runs: re-running the same query after the value it reads has
		// changed, including to and from zero, must use the new value. The runs must reuse the query, so a
		// fresh build cannot hide a stale SQL text.
		[Test, QueryCacheTest]
		public void TakeSkipFollowChangedValue([DataSources] string context, [Values] bool parameterizeTakeSkip, [Values] bool inlineParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(parameterizeTakeSkip));
			db.InlineParameters = inlineParameters;

			var persons = db.Person.OrderBy(p => p.ID);
			var holder  = new CountHolder();
			var count   = 0;

			var expected = Person
				.OrderBy(p => p.ID)
				.Select(p => p.ID)
				.ToArray();

			var takeField = persons
				.Take(() => holder.Count)
				.Select(p => p.ID);

			var skipField = persons
				.Skip(() => holder.Count)
				.Select(p => p.ID);

			var skipTakeField = persons
				.Skip(() => holder.Count)
				.Take(() => holder.Count + 1)
				.Select(p => p.ID);

			var takeLocal = persons
				.Take(() => count)
				.Select(p => p.ID);

			var skipLocal = persons
				.Skip(() => count)
				.Select(p => p.ID);

			CachedQueryState[]? states = null;

			foreach (var n in GetCounts(context))
			{
				holder.Count = n;
				count        = n;

				takeField
					.ToArray()
					.ShouldBe(expected.Take(n));

				skipField
					.ToArray()
					.ShouldBe(expected.Skip(n));

				skipTakeField
					.ToArray()
					.ShouldBe(expected.Skip(n).Take(n + 1));

				takeLocal
					.ToArray()
					.ShouldBe(expected.Take(n));

				skipLocal
					.ToArray()
					.ShouldBe(expected.Skip(n));

				persons
					.ElementAt(() => holder.Count)
					.ID
					.ShouldBe(expected[n]);

				persons
					.Take(n)
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe(expected.Take(n));

				persons
					.Skip(n)
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe(expected.Skip(n));

				persons
					.Skip(n)
					.Take(n + 1)
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe(expected.Skip(n).Take(n + 1));

				persons
					.Skip(n)
					.First()
					.ID
					.ShouldBe(expected[n]);

				persons
					.ElementAt(n)
					.ID
					.ShouldBe(expected[n]);

				if (states == null)
				{
					states = new[]
					{
						new CachedQueryState(() => takeField.GetQueryInfo()),
						new CachedQueryState(() => skipField.GetQueryInfo()),
						new CachedQueryState(() => skipTakeField.GetQueryInfo()),
						new CachedQueryState(() => takeLocal.GetQueryInfo()),
						new CachedQueryState(() => skipLocal.GetQueryInfo()),
						new CachedQueryState(() => persons.GetQueryInfo(q => q.ElementAt(() => holder.Count))),
					};
				}
				else
				{
					foreach (var state in states)
						state.ShouldBeReused();
				}
			}
		}

		// A compiled query returns the built query memoised on its IQueryable, so for the queries returning a
		// sequence the second invocation must return the same built query. First and the queries with a literal
		// lambda count must also not render their command again, as ConstantTakeSkipReusesCommand checks for the
		// LINQ form.
		[Test]
		public void CompiledTakeSkip([DataSources] string context, [Values] bool parameterizeTakeSkip, [Values] bool inlineParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(parameterizeTakeSkip));
			db.InlineParameters = inlineParameters;

			var expected = Person
				.OrderBy(p => p.ID)
				.Select(p => p.ID)
				.ToArray();

			var first = CompiledQuery.Compile((IDataContext dc) => dc
				.GetTable<Person>()
				.OrderBy(p => p.ID)
				.First());

			var single = CompiledQuery.Compile((IDataContext dc) => dc
				.GetTable<Person>()
				.OrderBy(p => p.ID)
				.Take(() => 1)
				.Single());

			var takeConst = CompiledQuery.Compile((IDataContext dc) => dc
				.GetTable<Person>()
				.OrderBy(p => p.ID)
				.Take(2)
				.Select(p => p.ID));

			var takeLambda = CompiledQuery.Compile((IDataContext dc) => dc
				.GetTable<Person>()
				.OrderBy(p => p.ID)
				.Skip(() => 1)
				.Take(() => 2)
				.Select(p => p.ID));

			var take = CompiledQuery.Compile((IDataContext dc, int n) => dc
				.GetTable<Person>()
				.OrderBy(p => p.ID)
				.Take(n)
				.Select(p => p.ID));

			var skip = CompiledQuery.Compile((IDataContext dc, int n) => dc
				.GetTable<Person>()
				.OrderBy(p => p.ID)
				.Skip(n)
				.Select(p => p.ID));

			var skipTake = CompiledQuery.Compile((IDataContext dc, int n) => dc
				.GetTable<Person>()
				.OrderBy(p => p.ID)
				.Skip(n)
				.Take(n + 1)
				.Select(p => p.ID));

			var skipFirst = CompiledQuery.Compile((IDataContext dc, int n) => dc
				.GetTable<Person>()
				.OrderBy(p => p.ID)
				.Skip(n)
				.First());

			CachedQueryState[]? states = null;

			for (var i = 0; i < 2; i++)
			{
				var renders = GetRenderCount();

				first(db)
					.ID
					.ShouldBe(expected[0]);

				single(db)
					.ID
					.ShouldBe(expected[0]);

				// the counts of these two are constants of the query, so their commands are cached from the first run
				if (i > 0)
					GetRenderCount()
						.ShouldBe(renders, "a constant TAKE/SKIP rendered the command text again");

				var takeConstQuery = takeConst(db);

				takeConstQuery
					.ToArray()
					.ShouldBe(expected.Take(2));

				// a plain constant count may still be rendered per execution, so reuse is checked for the lambda form only
				renders = GetRenderCount();

				var takeLambdaQuery = takeLambda(db);

				takeLambdaQuery
					.ToArray()
					.ShouldBe(expected.Skip(1).Take(2));

				if (i > 0)
					GetRenderCount()
						.ShouldBe(renders, "a constant TAKE/SKIP rendered the command text again");

				// a remote context marks the statement on the server, not the client's copy
				if (db is DataConnection)
				{
					if (i == 0)
					{
						states = new[]
						{
							new CachedQueryState(() => GetCompiledCommands(takeConstQuery)),
							new CachedQueryState(() => GetCompiledCommands(takeLambdaQuery)),
						};
					}
					else
					{
						states![0].ShouldBeReused(GetCompiledCommands(takeConstQuery));
						states![1].ShouldBeReused(GetCompiledCommands(takeLambdaQuery));
					}
				}
			}

			CachedQueryState[]? countStates = null;

			foreach (var n in GetCounts(context))
			{
				var takeQuery     = take(db, n);
				var skipQuery     = skip(db, n);
				var skipTakeQuery = skipTake(db, n);

				takeQuery
					.ToArray()
					.ShouldBe(expected.Take(n));

				skipQuery
					.ToArray()
					.ShouldBe(expected.Skip(n));

				skipTakeQuery
					.ToArray()
					.ShouldBe(expected.Skip(n).Take(n + 1));

				skipFirst(db, n)
					.ID
					.ShouldBe(expected[n]);

				if (db is DataConnection)
				{
					if (countStates == null)
					{
						countStates = new[]
						{
							new CachedQueryState(() => GetCompiledCommands(takeQuery)),
							new CachedQueryState(() => GetCompiledCommands(skipQuery)),
							new CachedQueryState(() => GetCompiledCommands(skipTakeQuery)),
						};
					}
					else
					{
						countStates[0].ShouldBeReused(GetCompiledCommands(takeQuery));
						countStates[1].ShouldBeReused(GetCompiledCommands(skipQuery));
						countStates[2].ShouldBeReused(GetCompiledCommands(skipTakeQuery));
					}
				}
			}
		}

		static QueryInfo GetCompiledCommands<T>(IQueryable<T> query)
		{
			return ((Query)query.GetCompiledQueryInfo())
				.GetQueries()
				.Single();
		}

		// Only SQL Server and Access support TakeHints.Percent.
		[Test, QueryCacheTest]
		public void ConstantTakeWithHintsReusesCommand([IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllAccess)] string context, [Values] bool parameterizeTakeSkip, [Values] bool inlineParameters)
		{
			using var db = GetDataContext(context, o => o.UseParameterizeTakeSkip(parameterizeTakeSkip));
			db.InlineParameters = inlineParameters;

			var persons = db.Person.OrderBy(p => p.ID);
			var count   = Person.Count();

			ShouldReuseCommand(persons.Take(() => 50, TakeHints.Percent),  r => r.Length.ShouldBe((count + 1) / 2));
			ShouldReuseCommand(persons.Take(() => 100, TakeHints.Percent), r => r.Length.ShouldBe(count));

			foreach (var percent in new[] { 50, 100 })
			{
				var expected = percent == 100 ? count : (count + 1) / 2;

				persons
					.Take(percent, TakeHints.Percent)
					.ToArray()
					.Length
					.ShouldBe(expected);

				persons
					.Take(() => percent, TakeHints.Percent)
					.ToArray()
					.Length
					.ShouldBe(expected);
			}
		}

		enum NullMappedKind
		{
			[MapValue(null)] None,
			[MapValue("A")]  A,
		}

		// A value type whose converter sends NULL to the database for the default value.
		readonly struct NullMappedCode : IEquatable<NullMappedCode>
		{
			public NullMappedCode(string? value)
			{
				Value = value;
			}

			public string? Value { get; }

			public bool Equals(NullMappedCode other)
			{
				return string.Equals(Value, other.Value, StringComparison.Ordinal);
			}

			public override bool Equals(object? obj)
			{
				return obj is NullMappedCode other && Equals(other);
			}

			public override int GetHashCode()
			{
				return Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);
			}

			public static bool operator ==(NullMappedCode left, NullMappedCode right)
			{
				return left.Equals(right);
			}

			public static bool operator !=(NullMappedCode left, NullMappedCode right)
			{
				return !left.Equals(right);
			}
		}

		sealed class NullMappedCodeConverter() : ValueConverter<NullMappedCode, string?>(
			c => c.Value, s => new NullMappedCode(s), true);

		[Table]
		sealed class NullMappedRow
		{
			[PrimaryKey]                                                         public int            Id   { get; set; }
			[Column(DataType = DataType.VarChar, Length = 10, CanBeNull = true)] public NullMappedKind Kind { get; set; }

			[Column(DataType = DataType.VarChar, Length = 10, CanBeNull = true), ValueConverter(ConverterType = typeof(NullMappedCodeConverter))]
			public NullMappedCode Code { get; set; }
		}

		// A value of a non-nullable type can still be stored as NULL: an enum member mapped to null, or a struct
		// whose converter returns null. A comparison with such a value must become IS NULL / IS NOT NULL when the
		// value maps to NULL, so a run with it cannot reuse a command rendered without the values. Each query
		// runs first with a value that is not NULL and then with NULL, and the other way round.
		[Test]
		public void ValueMappedToNull([DataSources] string context, [Values] bool parameterizeTakeSkip, [Values] bool nullFirst)
		{
			using var db    = GetDataContext(context, o => o.UseParameterizeTakeSkip(parameterizeTakeSkip));
			using var table = db.CreateLocalTable(new NullMappedRow[]
			{
				new() { Id = 1, Kind = NullMappedKind.A,    Code = new NullMappedCode("A") },
				new() { Id = 2, Kind = NullMappedKind.None, Code = default                 },
			});

			var kinds = nullFirst ? new[] { NullMappedKind.None, NullMappedKind.A } : new[] { NullMappedKind.A, NullMappedKind.None };

			var compiledFirst = CompiledQuery.Compile((IDataContext dc, NullMappedKind kind) => dc
				.GetTable<NullMappedRow>()
				.Where(r => r.Kind == kind)
				.Select(r => r.Id)
				.First());

			var compiledNotEqual = CompiledQuery.Compile((IDataContext dc, NullMappedKind kind) => dc
				.GetTable<NullMappedRow>()
				.Where(r => r.Kind != kind)
				.Select(r => r.Id)
				.ToArray());

			foreach (var kind in kinds)
			{
				var id      = kind == NullMappedKind.A ? 1 : 2;
				var otherId = 3 - id;
				var code    = kind == NullMappedKind.A ? new NullMappedCode("A") : default;

				var byKind = table
					.Where(r => r.Kind == kind)
					.Select(r => r.Id);

				var byCode = table
					.Where(r => r.Code == code)
					.Select(r => r.Id);

				byKind
					.First()
					.ShouldBe(id);

				byKind
					.Single()
					.ShouldBe(id);

				byKind
					.Take(() => 1)
					.ToArray()
					.ShouldBe(new[] { id });

				byKind
					.Take(5)
					.ToArray()
					.ShouldBe(new[] { id });

				byKind
					.Skip(0)
					.ToArray()
					.ShouldBe(new[] { id });

				byKind
					.ToArray()
					.ShouldBe(new[] { id });

				byKind
					.Count()
					.ShouldBe(1);

				byKind
					.Any()
					.ShouldBeTrue();

				table
					.Where(r => r.Kind != kind)
					.Select(r => r.Id)
					.First()
					.ShouldBe(otherId);

				table
					.Where(r => r.Kind != kind)
					.Select(r => r.Id)
					.ToArray()
					.ShouldBe(new[] { otherId });

				compiledFirst(db, kind)
					.ShouldBe(id);

				compiledNotEqual(db, kind)
					.ShouldBe(new[] { otherId });

				byCode
					.First()
					.ShouldBe(id);

				byCode
					.Single()
					.ShouldBe(id);

				byCode
					.Take(() => 1)
					.ToArray()
					.ShouldBe(new[] { id });

				byCode
					.ToArray()
					.ShouldBe(new[] { id });

				byCode
					.Count()
					.ShouldBe(1);

				table
					.Where(r => r.Code != code)
					.Select(r => r.Id)
					.First()
					.ShouldBe(otherId);
			}
		}

		enum ConvertedKind
		{
			None,
			A,
		}

		[Table]
		sealed class ConvertedRow
		{
			[PrimaryKey]                                                         public int           Id   { get; set; }
			[Column(DataType = DataType.VarChar, Length = 10, CanBeNull = true)] public NullMappedCode Code { get; set; }
			[Column(DataType = DataType.VarChar, Length = 10, CanBeNull = true)] public ConvertedKind  Kind { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(Id))]
			public List<ConvertedRow> Same { get; set; } = null!;
		}

		// Conversions that send NULL for a value of a type that is not nullable, registered in the mapping schema only. A
		// conversion to DataParameter can send NULL as null or as DBNull.Value.
		static MappingSchema CreateConversionToNullSchema(bool dbNull = false)
		{
			var ms = new MappingSchema();

			ms.SetConvertExpression<NullMappedCode, string?>(c => c.Value);
			ms.SetConvertExpression<string?, NullMappedCode>(s => new NullMappedCode(s));

			ms.SetConvertExpression<ConvertedKind, string?>(k => k == ConvertedKind.None ? null : "A");
			ms.SetConvertExpression<string?, ConvertedKind>(s => s == null ? ConvertedKind.None : ConvertedKind.A);

			if (dbNull)
			{
				ms.SetConvertExpression<NullMappedCode, DataParameter>(c => new DataParameter { Value = c.Value == null ? DBNull.Value : (object)c.Value, DataType = DataType.VarChar });
				ms.SetConvertExpression<ConvertedKind, DataParameter>(k => new DataParameter { Value = k == ConvertedKind.None ? DBNull.Value : (object)"A", DataType = DataType.VarChar });
			}
			else
			{
				ms.SetConvertExpression<NullMappedCode, DataParameter>(c => new DataParameter { Value = c.Value, DataType = DataType.VarChar });
				ms.SetConvertExpression<ConvertedKind, DataParameter>(k => new DataParameter { Value = k == ConvertedKind.None ? null : "A", DataType = DataType.VarChar });
			}

			return ms;
		}

		// The same as ValueMappedToNull for values that only a mapping-schema conversion sends as NULL, with no other
		// sign that they can be NULL. A run with such a value must not reuse a command rendered without the values,
		// including the commands of an eager load, and must compare with IS NULL whether NULL is sent as null or as
		// DBNull.Value.
		[Test]
		public void ConversionToNull([DataSources] string context, [Values] bool nullFirst, [Values] bool dbNull)
		{
			using var db    = GetDataContext(context, CreateConversionToNullSchema(dbNull));
			using var table = db.CreateLocalTable(new ConvertedRow[]
			{
				new() { Id = 1, Code = new NullMappedCode("A"), Kind = ConvertedKind.A    },
				new() { Id = 2, Code = default,                 Kind = ConvertedKind.None },
			});

			var isNull = nullFirst ? new[] { true, false } : new[] { false, true };

			foreach (var n in isNull)
			{
				var id      = n ? 2 : 1;
				var otherId = 3 - id;
				var code    = n ? default : new NullMappedCode("A");
				var kind    = n ? ConvertedKind.None : ConvertedKind.A;

				var byCode = table
					.Where(r => r.Code == code)
					.Select(r => r.Id);

				var byKind = table
					.Where(r => r.Kind == kind)
					.Select(r => r.Id);

				byCode
					.First()
					.ShouldBe(id);

				byCode
					.Single()
					.ShouldBe(id);

				byCode
					.ToArray()
					.ShouldBe(new[] { id });

				byCode
					.Count()
					.ShouldBe(1);

				table
					.Where(r => r.Code != code)
					.Select(r => r.Id)
					.First()
					.ShouldBe(otherId);

				byKind
					.First()
					.ShouldBe(id);

				byKind
					.ToArray()
					.ShouldBe(new[] { id });

				var loaded = table
					.LoadWith(r => r.Same)
					.Where(r => r.Kind == kind)
					.First();

				loaded.Id.ShouldBe(id);

				loaded.Same
					.Select(r => r.Id)
					.ShouldBe(new[] { id });
			}
		}

		// Providers that render a comparison of text with a value on every execution, so a query that compares a column of
		// NullMappedRow or ConvertedRow never reuses its command there: the tests below check only the rows on them.
		// ClickHouse writes the value into the SQL text instead of sending a parameter. Oracle reads an empty string as
		// NULL, so a comparison of text with a parameter depends on the parameter's value.
		const string TextComparisonRendersPerRun = TestProvName.AllClickHouse + "," + TestProvName.AllOracle;

		// The same for an eager load whose commands are combined, into a DbBatch or into one concatenated command, with
		// the filter on the parent and inside LoadWith. A run with NULL renders the commands with its values and caches
		// none of them, whether it is the first run or one after the commands are cached. The next run without NULL
		// caches them, and a later run without NULL reuses them.
		[Test, QueryCacheTest]
		public void ConversionToNullCombinedEagerLoad([DataSources(false)] string context, [Values] bool useDbBatch)
		{
			using var db    = GetDataContext(context, o => o
				.UseMappingSchema(CreateConversionToNullSchema())
				.UseCombinedCommands(true)
				.UseDbBatch(useDbBatch));
			using var table = db.CreateLocalTable(new ConvertedRow[]
			{
				new() { Id = 1, Code = new NullMappedCode("A"), Kind = ConvertedKind.A    },
				new() { Id = 2, Code = default,                 Kind = ConvertedKind.None },
			});

			var kind = ConvertedKind.None;

			var byParent = table
				.LoadWith(r => r.Same)
				.Where(r => r.Kind == kind)
				.OrderBy(r => r.Id);

			var byDetail = table
				.LoadWith(r => r.Same, s => s.Where(r => r.Kind == kind))
				.OrderBy(r => r.Id);

			var kinds  = new[] { ConvertedKind.None, ConvertedKind.A, ConvertedKind.A, ConvertedKind.None, ConvertedKind.A };
			var cached = false;
			var reuses = !context.IsAnyOf(TextComparisonRendersPerRun);

			for (var run = 0; run < kinds.Length; run++)
			{
				kind = kinds[run];

				var id = kind == ConvertedKind.None ? 2 : 1;

				// the first run without NULL caches the commands and every later one reuses them; a run with NULL renders them
				var shouldReuse = reuses && cached && kind != ConvertedKind.None;
				var renders     = GetRenderCount();

				cached |= kind != ConvertedKind.None;

				var parents = byParent.ToArray();

				parents
					.Select(r => r.Id)
					.ShouldBe(new[] { id }, $"run {run}");

				parents[0].Same
					.Select(r => r.Id)
					.ShouldBe(new[] { id }, $"run {run}");

				CheckRenders(run, shouldReuse, renders);

				renders = GetRenderCount();

				var all = byDetail.ToArray();

				all
					.Select(r => r.Id)
					.ShouldBe(new[] { 1, 2 }, $"run {run}");

				all
					.Select(r => r.Same.Count)
					.ShouldBe(id == 1 ? new[] { 1, 0 } : new[] { 0, 1 }, $"run {run}");

				CheckRenders(run, shouldReuse, renders);
			}

			static void CheckRenders(int run, bool shouldReuse, long renders)
			{
				if (shouldReuse)
				{
					GetRenderCount()
						.ShouldBe(renders, $"run {run} rendered the cached commands again");
				}
#if BUGCHECK
				else
				{
					GetRenderCount()
						.ShouldBeGreaterThan(renders, $"run {run} did not render its commands");
				}
#endif
			}
		}

		// A query over a column whose value can be NULL renders its command once, like any other: a run that sends
		// NULL is rendered with its values, and the next run reuses the cached command again.
		[Test, QueryCacheTest]
		public void ValueMappedToNullKeepsCachedCommand([DataSources(false)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new NullMappedRow[]
			{
				new() { Id = 1, Kind = NullMappedKind.A,    Code = new NullMappedCode("A") },
				new() { Id = 2, Kind = NullMappedKind.None, Code = default                 },
			});

			var kind   = NullMappedKind.A;
			var code   = new NullMappedCode("A");
			var reuses = !context.IsAnyOf(TextComparisonRendersPerRun);

			var byKind = table
				.Where(r => r.Kind == kind)
				.Select(r => r.Id);

			var byCode = table
				.Where(r => r.Code == code)
				.Select(r => r.Id);

			ShouldReuseCommand(byKind, q => q.First(), r => r.ShouldBe(1), reuses);
			ShouldReuseCommand(byCode, q => q.First(), r => r.ShouldBe(1), reuses);
			ShouldReuseCommand(byCode, r => r.ShouldBe(new[] { 1 }), reuses);

			kind = NullMappedKind.None;
			code = default;

			byKind
				.First()
				.ShouldBe(2);

			byCode
				.First()
				.ShouldBe(2);

			byCode
				.ToArray()
				.ShouldBe(new[] { 2 });

			kind = NullMappedKind.A;
			code = new NullMappedCode("A");

			var renders = GetRenderCount();

			byKind
				.First()
				.ShouldBe(1);

			byCode
				.First()
				.ShouldBe(1);

			byCode
				.ToArray()
				.ShouldBe(new[] { 1 });

			if (reuses)
			{
				GetRenderCount()
					.ShouldBe(renders, "a run with a value that is not NULL rendered the command again");
			}
		}

		// A query that has only ever run with NULL renders per execution, but it is prepared after its first run like any
		// other: later runs render outside the query lock, and the first run with a value that is not NULL still caches
		// the command.
		[Test, QueryCacheTest]
		public void ValueMappedToNullOnlyIsContinuousRun([DataSources(false)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new NullMappedRow[]
			{
				new() { Id = 1, Kind = NullMappedKind.A,    Code = new NullMappedCode("A") },
				new() { Id = 2, Kind = NullMappedKind.None, Code = default                 },
			});

			var kind   = NullMappedKind.None;
			var reuses = !context.IsAnyOf(TextComparisonRendersPerRun);

			var byKind = table
				.Where(r => r.Kind == kind)
				.Select(r => r.Id);

			byKind
				.First()
				.ShouldBe(2);

			byKind
				.ToArray()
				.ShouldBe(new[] { 2 });

			byKind
				.GetQueryInfo(q => q.First())
				.IsContinuousRun
				.ShouldBeTrue("a run with NULL left the query to be prepared again");

			byKind
				.GetQueryInfo()
				.IsContinuousRun
				.ShouldBeTrue("a run with NULL left the query to be prepared again");

			kind = NullMappedKind.A;

			ShouldReuseCommand(byKind, q => q.First(), r => r.ShouldBe(1), reuses);
			ShouldReuseCommand(byKind, r => r.ShouldBe(new[] { 1 }), reuses);

			kind = NullMappedKind.None;

			byKind
				.First()
				.ShouldBe(2);

			byKind
				.ToArray()
				.ShouldBe(new[] { 2 });
		}

		// The same for a query that has only ever run with query hints, which keep a run from caching its command.
		[Test, QueryCacheTest]
		public void HintedOnlyIsContinuousRun([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context, o => o.UseCombinedCommands(true));
			using var table = db.CreateLocalTable(new NullMappedRow[]
			{
				new() { Id = 1, Kind = NullMappedKind.A, Code = new NullMappedCode("A") },
			});

			var byKind = table
				.Where(r => r.Kind == NullMappedKind.A)
				.Select(r => r.Id)
				.Take(1);

			db.QueryHints.Add("-- hinted run");

			try
			{
				byKind
					.ToArray()
					.ShouldBe(new[] { 1 });

				byKind
					.ToArray()
					.ShouldBe(new[] { 1 });
			}
			finally
			{
				db.QueryHints.Clear();
			}

			byKind
				.GetQueryInfo()
				.IsContinuousRun
				.ShouldBeTrue("a run with query hints left the query to be prepared again");

			ShouldReuseCommand(byKind, r => r.ShouldBe(new[] { 1 }));
		}

		[Table]
		sealed class BinaryRow
		{
			[PrimaryKey]          public int                      Id     { get; set; }
			[Column(Length = 10)] public System.Data.Linq.Binary? Binary { get; set; }
		}

		// YDB has no literal for a Binary constant and sends it as a parameter. The parameter holds a value, so a
		// comparison with it needs no NULL check, whether the command is cached or rendered per execution.
		[Test]
		public void BinaryConstantComparisonSql([IncludeDataSources(TestProvName.AllYdb)] string context, [Values] bool inlineParameters)
		{
			using var db    = GetDataConnection(context);
			using var table = db.CreateLocalTable(new[] { new BinaryRow { Id = 1, Binary = new System.Data.Linq.Binary(new byte[] { 4, 5 }) } });

			db.InlineParameters = inlineParameters;

			table
				.Where(r => r.Binary == new System.Data.Linq.Binary(new byte[] { 4, 5 }))
				.Single()
				.Id
				.ShouldBe(1);

			db.LastQuery!.ShouldNotContain("IS NULL");

			table
				.Where(r => r.Binary == new System.Data.Linq.Binary(new byte[] { 4, 5 }))
				.First()
				.Id
				.ShouldBe(1);

			db.LastQuery!.ShouldNotContain("IS NULL");

			table
				.Where(r => r.Binary == new System.Data.Linq.Binary(new byte[] { 4, 5 }))
				.ToArray()
				.Length
				.ShouldBe(1);

			db.LastQuery!.ShouldNotContain("IS NULL");

			table
				.Where(r => r.Binary != new System.Data.Linq.Binary(new byte[] { 9 }))
				.First()
				.Id
				.ShouldBe(1);

			db.LastQuery!.ShouldNotContain("$value IS NULL");
		}

		[Table]
		sealed class InlinedArgumentRow
		{
			[PrimaryKey] public int      Id          { get; set; }
			[Column]     public int      UserId      { get; set; }
			[Column]     public int?     N           { get; set; }
			[Column]     public bool     IsPermanent { get; set; }
			[Column]     public DateTime EndsOn      { get; set; }

			[Association(ThisKey = nameof(UserId), OtherKey = nameof(UserId))]
			public List<InlinedArgumentRow> SameUser { get; set; } = null!;
		}

		static readonly InlinedArgumentRow[] InlinedArgumentRows =
		[
			new() { Id = 1, UserId = 1, N = null, IsPermanent = true,  EndsOn = new DateTime(2000, 1, 1) },
			new() { Id = 2, UserId = 1, N = 0,    IsPermanent = false, EndsOn = new DateTime(2030, 1, 1) },
			new() { Id = 3, UserId = 2, N = null, IsPermanent = false, EndsOn = new DateTime(2000, 1, 1) },
			new() { Id = 4, UserId = 1, N = 5,    IsPermanent = false, EndsOn = new DateTime(2040, 1, 1) },
			new() { Id = 5, UserId = 2, N = 0,    IsPermanent = true,  EndsOn = new DateTime(2000, 1, 1) },
		];

		// Informix does not accept a parameter below Nvl, so its conversion writes the value into the SQL text. The
		// command of the constant TAKE must then not be reused with the value of another run. The other providers check
		// the rows.
		[Test]
		public void ArgumentInlinedBelowCoalesceFirst([DataSources] string context)
		{
			using var db   = GetDataContext(context);
			using var rows = db.CreateLocalTable(InlinedArgumentRows);

			var userId = 1;

			var query =
				from x in rows
				where x.UserId == userId && (x.N ?? rows.Count(y => y.UserId == userId)) == 0
				orderby x.Id
				select x.Id;

			query
				.First()
				.ShouldBe(2);

			query
				.ToArray()
				.ShouldBe([2]);

			userId = 2;

			query
				.First()
				.ShouldBe(5);

			query
				.ToArray()
				.ShouldBe([5]);

			userId = 1;

			query
				.First()
				.ShouldBe(2);
		}

		// Informix rejects a date/time parameter beside a column in the results of a conditional, so its conversion writes
		// the value into the SQL text there. The other providers check the rows.
		[Test]
		public void DateArgumentInlinedInConditionFirst([DataSources] string context)
		{
			using var db   = GetDataContext(context);
			using var rows = db.CreateLocalTable(InlinedArgumentRows);

			var day = new DateTime(2026, 6, 6);

			var query =
				from x in rows
				where (x.IsPermanent ? day : x.EndsOn) >= day
				orderby x.Id
				select x.Id;

			query
				.First()
				.ShouldBe(1);

			query
				.ToArray()
				.ShouldBe([1, 2, 4, 5]);

			day = new DateTime(2035, 1, 1);

			query
				.First()
				.ShouldBe(1);

			query
				.ToArray()
				.ShouldBe([1, 4, 5]);

			var limit = new DateTime(2045, 1, 1);

			var byLimit =
				from x in rows
				where (x.IsPermanent ? x.EndsOn : limit) > x.EndsOn
				orderby x.Id descending
				select x.Id;

			byLimit
				.First()
				.ShouldBe(4);

			limit = new DateTime(2035, 1, 1);

			byLimit
				.First()
				.ShouldBe(3);
		}

		// SQLite and PostgreSQL providers whose conversion writes every parameter below a coalesce into the SQL text, as
		// Informix does below Nvl. They combine the commands of an eager load, which Informix does not, so they also cover
		// the templates of a combined eager load: the concatenated command on both, DbBatch on PostgreSQL.
		sealed class InliningCoalesceSQLiteProvider : SQLiteDataProvider
		{
			readonly ISqlOptimizer _sqlOptimizer;

			public InliningCoalesceSQLiteProvider(string name, SQLiteProvider provider) : base(name, provider)
			{
				_sqlOptimizer = new InliningCoalesceSqlOptimizer(SqlProviderFlags);
			}

			public override ISqlOptimizer GetSqlOptimizer(DataOptions dataOptions)
			{
				return _sqlOptimizer;
			}
		}

		sealed class InliningCoalesceSqlOptimizer(SqlProviderFlags sqlProviderFlags) : SQLiteSqlOptimizer(sqlProviderFlags)
		{
			public override SqlExpressionConvertVisitor CreateConvertVisitor(bool allowModify)
			{
				return new InliningCoalesceConvertVisitor(allowModify);
			}
		}

		sealed class InliningCoalesceConvertVisitor(bool allowModify) : SQLiteSqlExpressionConvertVisitor(allowModify)
		{
			public override ISqlExpression ConvertCoalesce(SqlCoalesceExpression element)
			{
				return ConvertCoalesceToBinaryFunc(element, "Coalesce", supportsParameters: false);
			}
		}

		sealed class InliningCoalescePostgreSQLProvider : PostgreSQLDataProvider
		{
			readonly ISqlOptimizer _sqlOptimizer;

			public InliningCoalescePostgreSQLProvider(string name) : base(name, PostgreSQLVersion.v15)
			{
				_sqlOptimizer = new InliningCoalescePostgreSQLSqlOptimizer(SqlProviderFlags);
			}

			public override ISqlOptimizer GetSqlOptimizer(DataOptions dataOptions)
			{
				return _sqlOptimizer;
			}
		}

		sealed class InliningCoalescePostgreSQLSqlOptimizer(SqlProviderFlags sqlProviderFlags) : PostgreSQLSqlOptimizer(sqlProviderFlags)
		{
			public override SqlExpressionConvertVisitor CreateConvertVisitor(bool allowModify)
			{
				return new InliningCoalescePostgreSQLConvertVisitor(allowModify);
			}
		}

		sealed class InliningCoalescePostgreSQLConvertVisitor(bool allowModify) : PostgreSQLSqlExpressionConvertVisitor(allowModify)
		{
			public override ISqlExpression ConvertCoalesce(SqlCoalesceExpression element)
			{
				return ConvertCoalesceToBinaryFunc(element, "Coalesce", supportsParameters: false);
			}
		}

		// A command whose conversion writes a value of the query's arguments into the SQL text is not reused with the
		// value of another run: a query with a constant TAKE, a query without TAKE, and the queries of an eager load,
		// separate and combined into one command.
		[Test]
		// SQLite and PostgreSQL only: the test subclasses the provider, and both combine the commands of an eager load,
		// PostgreSQL also with DbBatch
		public void ArgumentInlinedByConversionIsNotReused(
			[IncludeDataSources(false, TestProvName.AllSQLiteBase, TestProvName.AllPostgreSQL15Plus)] string context,
			[Values] bool combined,
			[Values] bool useDbBatch)
		{
			IDataProvider provider = context.IsAnyOf(TestProvName.AllSQLiteBase)
				? new InliningCoalesceSQLiteProvider(context + ".InliningCoalesce", context == ProviderName.SQLiteClassic ? SQLiteProvider.System : SQLiteProvider.Microsoft)
				: new InliningCoalescePostgreSQLProvider(context + ".InliningCoalesce");

			var options = new DataOptions()
				.UseConnectionString(provider, GetConnectionString(context))
				.UseCombinedCommands(combined)
				.UseDbBatch(useDbBatch);

			using var db   = GetDataConnection(options);
			using var rows = db.CreateLocalTable(InlinedArgumentRows);

			var userId = 0;

			var query =
				from x in rows
				where (x.N ?? userId) == 0
				orderby x.Id
				select x.Id;

			var byParent = rows
				.LoadWith(r => r.SameUser)
				.Where(r => (r.N ?? userId) == 0)
				.OrderBy(r => r.Id);

			var byDetail = rows
				.LoadWith(r => r.SameUser, s => s.Where(y => (y.N ?? userId) == 0).OrderBy(y => y.Id))
				.Where(r => r.Id == 1 || r.Id == 3)
				.OrderBy(r => r.Id);

			foreach (var value in new[] { 0, 1, 0, 1 })
			{
				userId = value;

				var expected = value == 0 ? new[] { 1, 2, 3, 5 } : new[] { 2, 5 };

				query
					.First()
					.ShouldBe(expected[0], $"First, {value}");

				query
					.ToArray()
					.ShouldBe(expected, $"ToArray, {value}");

				var parents = byParent.ToArray();

				parents
					.Select(r => r.Id)
					.ShouldBe(expected, $"parents, {value}");

				parents
					.Select(r => r.SameUser.Count)
					.ShouldBe(value == 0 ? new[] { 3, 3, 2, 2 } : new[] { 3, 2 }, $"details of parents, {value}");

				byDetail
					.ToArray()
					.Select(r => string.Join(",", r.SameUser.Select(y => y.Id)))
					.ShouldBe(value == 0 ? new[] { "1,2", "3,5" } : new[] { "2", "5" }, $"filtered details, {value}");
			}
		}

		[Table]
		sealed class CastTextRow
		{
			[PrimaryKey]                                        public int     Id   { get; set; }
			[Column(DataType = DataType.NVarChar, Length = 20)] public string? Text { get; set; }
		}

		// Firebird sizes a cast to text from the value bound to the parameter. A command rendered without the values has no
		// value to size from, so it must render with the values of each run and not be reused.
		[ActiveIssue(Configuration = ProviderName.DB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception",
			ErrorMessage = "SQL0245N{0}The invocation of routine \"CHAR\" is ambiguous",
			Details = "no-issue: DB2 rejects RTrim(Char(@n)) over an untyped parameter with SQL0245N, with or without a cached command, as in ConvertTests.ConvertFromOneToAnother. The placeholder spans the two spaces DB2 pads after the code.")]
		[Test]
		public void ValueSizedTextCastIsNotReused([DataSources] string context)
		{
			using var db   = GetDataContext(context);
			using var rows = db.CreateLocalTable(new[]
			{
				new CastTextRow { Id = 1, Text = "12345"   },
				new CastTextRow { Id = 2, Text = "7"       },
				new CastTextRow { Id = 3, Text = "1234567" },
			});

			var n = 12345;

			var byText = rows
				.Where(x => x.Text == Sql.Convert<string, int>(n))
				.Select(x => x.Id);

			var asText = rows
				.OrderBy(x => x.Id)
				.Select(x => Sql.AsSql(Sql.Convert<string, int>(n)));

			foreach (var (value, id) in new[] { (12345, 1), (7, 2), (1234567, 3) })
			{
				n = value;

				byText
					.First()
					.ShouldBe(id, $"First, {value}");

				byText
					.ToArray()
					.ShouldBe(new[] { id }, $"ToArray, {value}");

				asText
					.First()
					.ShouldBe(value.ToString(CultureInfo.InvariantCulture), $"projection, {value}");
			}
		}

		[Table]
		sealed class CastDecimalRow
		{
			[PrimaryKey]                                                     public int     Id { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 10, Scale = 3)] public decimal M  { get; set; }
		}

		// SQL Server, Sybase and Firebird take the precision and scale of a cast to decimal from the value bound to the
		// parameter only when the cast leaves one unset. A cast that states both writes them, so the parameter is rounded to
		// the declared scale, with First() and ToArray(), in a filter, an aggregate and an update, and the command is reused.
		[Test]
		public void DeclaredDecimalCastRoundsParameter([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSybase, TestProvName.AllFirebird, TestProvName.AllPostgreSQL)] string context)
		{
			using var db      = GetDataContext(context);
			using var rows    = db.CreateLocalTable(new[]
			{
				new CastDecimalRow { Id = 1, M = 1.5m   },
				new CastDecimalRow { Id = 2, M = 1.504m },
				new CastDecimalRow { Id = 3, M = 2m     },
			});
			using var targets = db.CreateLocalTable("CastDecimalTarget", new[] { new CastDecimalRow { Id = 1 } });

			var m = 1.504m;

			var asDecimal = rows
				.OrderBy(x => x.Id)
				.Select(x => Sql.AsSql(Sql.Convert(Sql.Types.Decimal(10, 2), m)));

			var byDecimal = rows
				.Where(x => x.M == Sql.Convert(Sql.Types.Decimal(10, 2), m))
				.Select(x => x.Id);

			foreach (var (value, rounded, id, greater) in new[] { (1.504m, 1.5m, 1, 2), (2.004m, 2m, 3, 0), (1.504m, 1.5m, 1, 2) })
			{
				m = value;

				// Sybase.Managed reads a decimal through double on .NET 11 (#6593)
				Math.Round(asDecimal.First(), 9)
					.ShouldBe(rounded, $"First, {value}");

				asDecimal
					.ToArray()
					.Select(v => Math.Round(v, 9))
					.ShouldBe(new[] { rounded, rounded, rounded }, $"ToArray, {value}");

				byDecimal
					.First()
					.ShouldBe(id, $"filter, First, {value}");

				byDecimal
					.ToArray()
					.ShouldBe(new[] { id }, $"filter, ToArray, {value}");

				rows
					.Count(x => x.M > Sql.Convert(Sql.Types.Decimal(10, 2), m))
					.ShouldBe(greater, $"Count, {value}");

				targets
					.Set(x => x.M, x => Sql.Convert(Sql.Types.Decimal(10, 2), m))
					.Update();

				Math.Round(targets.Single().M, 9)
					.ShouldBe(rounded, $"Update, {value}");
			}
		}

		// a type mapped to a decimal without precision or scale, so a cast to it takes both from the value
		sealed class CastAmount(decimal value)
		{
			public decimal Value { get; } = value;
		}

		// A cast to decimal that leaves the precision or scale unset takes it from the value bound to the parameter on SQL Server,
		// Sybase and Firebird, so First() renders with the values as ToArray() does. The target is a decimal by its CLR type or by
		// the data type of a mapped type; the provider's default facets do not hold 1234567890.5 on Firebird.
		[Test]
		public void ValueSizedDecimalCastIsNotReused([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSybase, TestProvName.AllFirebird)] string context)
		{
			var ms = new MappingSchema();

			ms.AddScalarType(typeof(CastAmount), DataType.Decimal);
			ms.SetConvertExpression<decimal, CastAmount>(v => new CastAmount(v));
			ms.SetConvertExpression<CastAmount, decimal>(v => v.Value);
			ms.SetConvertExpression<string, CastAmount>(v => new CastAmount(decimal.Parse(v, CultureInfo.InvariantCulture)));
			ms.SetConvertExpression<CastAmount, string>(v => v.Value.ToString(CultureInfo.InvariantCulture));

			using var db   = GetDataContext(context, ms);
			using var rows = db.CreateLocalTable(new[] { new CastTextRow { Id = 1 } });

			var d = 1.5m;

			var asDecimal = rows
				.Where(x => x.Id == 1)
				.Select(x => Sql.AsSql(Sql.Convert(Sql.Types.DefaultDecimal, d)));

			var asAmount = rows
				.Where(x => x.Id == 1)
				.Select(x => Sql.AsSql(Sql.Convert<CastAmount, decimal>(d)));

			foreach (var value in new[] { 1.5m, 1234567890.5m, 0.00001m })
			{
				d = value;

				// Sybase.Managed reads a decimal through double on .NET 11 (#6593), and the error grows with the value
				// (1234567890.5 is read as 1234567890.500000069), so the tolerance is relative to it
				var tolerance = value * 0.000000000001m;

				asDecimal
					.First()
					.ShouldBe(value, tolerance, $"First, {value}");

				asDecimal
					.ToArray()
					.ShouldBe(new[] { value }, tolerance, $"ToArray, {value}");

				asAmount
					.First()
					.Value
					.ShouldBe(value, tolerance, $"mapped type, First, {value}");

				asAmount
					.ToArray()
					.Select(v => v.Value)
					.ShouldBe(new[] { value }, tolerance, $"mapped type, ToArray, {value}");
			}
		}

		// A set operation casts a parameter to the type of its other side. On SQL Server and Sybase that type is widened for a
		// decimal value that does not fit it: the default Decimal(18, 10) of the other side does not hold 2147483648.123.
		// Firebird gives the result the largest scale of the sides, and the value does not fit there.
		[Test]
		public void ValueSizedDecimalParameterInSetOperation([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSybase)] string context, [Values] bool inline)
		{
			using var db = GetDataContext(context);
			db.InlineParameters = inline;

			var amount = (decimal?)1m;

			var query = db.Person
				.Where(p => p.ID == 1)
				.Select(p => new { p.ID, Value = (decimal?)p.ID })
				.Concat(db.Person
					.Where(p => p.ID == 2)
					.Select(p => new { p.ID, Value = Sql.AsSql(amount) }));

			foreach (var current in new decimal?[] { 1m, 2147483648.123m, null, 0.00001m })
			{
				amount = current;

				var values = query
					.OrderBy(r => r.ID)
					.Select(r => r.Value)
					.ToArray();

				var first = query
					.OrderByDescending(r => r.ID)
					.Select(r => r.Value)
					.First();

				// Sybase.Managed reads a decimal through double on .NET 11 (#6593), and the error grows with the value
				var tolerance = Math.Abs(current ?? 0m) * 0.000000000001m;

				values.Length.ShouldBe(2);

				values[1]
					.HasValue
					.ShouldBe(current.HasValue, $"ToArray, {current}");

				values[1]
					.GetValueOrDefault()
					.ShouldBe(current.GetValueOrDefault(), tolerance, $"ToArray, {current}");

				first
					.HasValue
					.ShouldBe(current.HasValue, $"First, {current}");

				first
					.GetValueOrDefault()
					.ShouldBe(current.GetValueOrDefault(), tolerance, $"First, {current}");
			}
		}

		[Table]
		sealed class SetOperationAmountRow
		{
			[PrimaryKey]                                                     public int     Id     { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 18, Scale = 2)] public decimal Amount { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 10, Scale = 2)] public decimal Narrow { get; set; }
		}

		// Sybase.Managed reads a decimal through double on .NET 11 (#6593), and the error grows with the value
		static void ShouldBeDecimal(decimal? actual, decimal? expected, string message)
		{
			actual
				.HasValue
				.ShouldBe(expected.HasValue, message);

			actual
				.GetValueOrDefault()
				.ShouldBe(expected.GetValueOrDefault(), Math.Abs(expected.GetValueOrDefault()) * 0.000000000001m, message);
		}

		// A decimal parameter in a set operation keeps the type of the other side when it is NULL: Firebird gives the result the
		// largest scale of the sides, so its default Decimal(18, 10) would not hold 1234567890.12 of the Decimal(18, 2) column.
		// A value that does not fit that type widens it, so a value with more places than the column keeps them. The integer
		// digits of the column come first: Firebird 3 and older have 18 digits, so beside the Decimal(18, 2) column a value keeps
		// only its two places there. Firebird 4 and later keep within the 28 digits that the client reads into a decimal, so beside
		// that column a value keeps twelve places and 0.000000000000001 becomes 0. PostgreSQL does not size such a cast from the
		// value and rounds to the scale of the column; it is the control.
		[Test]
		public void DecimalParameterInSetOperationKeepsTheOtherSide([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSybase, TestProvName.AllFirebird, TestProvName.AllPostgreSQL)] string context, [Values] bool narrow)
		{
			using var db   = GetDataContext(context);
			using var rows = db.CreateLocalTable(new[] { new SetOperationAmountRow { Id = 1, Amount = 1234567890.12m, Narrow = 12345678.12m } });

			var amount = (decimal?)null;

			var column = narrow
				? rows.Select(r => new { r.Id, Value = (decimal?)r.Narrow })
				: rows.Select(r => new { r.Id, Value = (decimal?)r.Amount });

			var query = column
				.Concat(rows
					.Select(r => new { Id = r.Id + 1, Value = Sql.AsSql(amount) }));

			var columnValue = narrow ? 12345678.12m : 1234567890.12m;

			// PostgreSQL casts to the column, which does not hold every value
			var cases = context.IsAnyOf(TestProvName.AllPostgreSQL) && narrow
					? new decimal?[] { null, 1.5m, null, 1.555m, 0.000001m, 0.000000000000001m }
					: new decimal?[] { null, 1.5m, null, 2147483648.12m, 1.555m, 0.000001m, 0.000000000000001m };

			foreach (var current in cases)
			{
				amount = current;

				var expected = current == null
					? current
					: context.IsAnyOf(TestProvName.AllPostgreSQL)
						? decimal.Round(current.Value, 2, MidpointRounding.AwayFromZero)
						: context.IsAnyOf(TestProvName.AllFirebird)
							? CutToPlaces(current.Value, narrow ? 8 : 16, context.IsAnyOf(TestProvName.AllFirebirdLess4) ? 18 : 28)
							: current;

				var values = query
					.OrderBy(r => r.Id)
					.Select(r => r.Value)
					.ToArray();

				values.Length.ShouldBe(2);

				ShouldBeDecimal(values[0], columnValue, $"ToArray, column, {current}");
				ShouldBeDecimal(values[1], expected,    $"ToArray, parameter, {current}");

				var first = query
					.OrderBy(r => r.Id)
					.Select(r => r.Value)
					.First();

				ShouldBeDecimal(first, columnValue, $"First, column, {current}");

				var parameter = query
					.OrderByDescending(r => r.Id)
					.Select(r => r.Value)
					.First();

				ShouldBeDecimal(parameter, expected, $"First, parameter, {current}");
			}
		}

		// The places a decimal value keeps in a cast that holds the integer digits of every side of a set operation and their scale
		// of 2 within the digits of the provider
		static int PlacesKept(decimal value, int integerDigits, int maxDigits)
		{
			var scale = (decimal.GetBits(value)[3] >> 16) & 0x7F;

			return Math.Min(Math.Max(2, scale), maxDigits - integerDigits);
		}

		// The value such a cast keeps; a provider may round where this truncates
		static decimal CutToPlaces(decimal value, int integerDigits, int maxDigits)
		{
			var places = PlacesKept(value, integerDigits, maxDigits);
			var factor = 1m;

			for (var i = 0; i < places; i++)
				factor *= 10m;

			return decimal.Truncate(value * factor) / factor;
		}

		sealed class AmountSide
		{
			public int     Id    { get; set; }
			public decimal Value { get; set; }
		}

		// The middle part of the set operation is a parameter, whose value is set by setValue; the Decimal(18, 2) column holds
		// amount, which has sixteen integer digits at most
		static void ShouldKeepEverySide(string context, IQueryable<AmountSide> query, Action<decimal> setValue, decimal amount)
		{
			var maxDigits = context.IsAnyOf(TestProvName.AllFirebirdLess4)
				? 18
				: context.IsAnyOf(TestProvName.AllFirebird)
					? 28
					: 38;

			foreach (var value in new[] { 1m / 3, 1.555m, 10m / 3 })
			{
				setValue(value);

				var expected = CutToPlaces(value, 16, maxDigits);
				var places   = PlacesKept(value, 16, maxDigits);

				// one unit in the last place, as a provider may round
				var tolerance = 1m;

				for (var i = 0; i < places; i++)
					tolerance /= 10m;

				var values = query
					.OrderBy(r => r.Id)
					.Select(r => r.Value)
					.ToArray();

				values.Length.ShouldBe(3);

				ShouldBeDecimal(values[0], 12345678.12m, $"ToArray, first column, {value}");
				values[1].ShouldBe(expected, tolerance, $"ToArray, parameter, {value}");
				ShouldBeDecimal(values[2], amount, $"ToArray, second column, {value}");

				query
					.Where(r => r.Id == 2)
					.Select(r => r.Value)
					.First()
					.ShouldBe(expected, tolerance, $"First, parameter, {value}");

				var last = query
					.OrderByDescending(r => r.Id)
					.Select(r => r.Value)
					.First();

				ShouldBeDecimal(last, amount, $"First, second column, {value}");
			}
		}

		// A decimal parameter between a Decimal(10, 2) and a Decimal(18, 2) column of a set operation is cast with the integer
		// digits and the scale of all the sides, so 1234567890123456.12 of the wider column fits the result, whichever side the
		// parameter takes its type from. Beside those sixteen integer digits a value keeps 22 places on SQL Server and Sybase,
		// 12 on Firebird 4 and later, which keep within the 28 digits that the client reads into a decimal, and 2 on Firebird 3
		// and older.
		[Test]
		public void DecimalParameterBetweenColumnsOfASetOperationKeepsEverySide([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSybase, TestProvName.AllFirebird)] string context, [Values] bool wide)
		{
			var amount = wide ? 1234567890123456.12m : 1.5m;

			using var db   = GetDataContext(context);
			using var rows = db.CreateLocalTable(new[] { new SetOperationAmountRow { Id = 1, Amount = amount, Narrow = 12345678.12m } });

			var d = 0m;

			var query = rows
				.Select(r => new AmountSide { Id = r.Id, Value = r.Narrow })
				.Concat(rows
					.Select(r => new AmountSide { Id = r.Id + 1, Value = d }))
				.Concat(rows
					.Select(r => new AmountSide { Id = r.Id + 2, Value = r.Amount }));

			ShouldKeepEverySide(context, query, v => d = v, amount);
		}

		// The same when the parameter is in a set operation that is a subquery or a CTE of the outer one
		[Test]
		public void DecimalParameterInNestedSetOperationKeepsEverySide([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus, TestProvName.AllSybase, TestProvName.AllFirebird)] string context, [Values] bool cte)
		{
			if (cte && context.IsAnyOf(TestProvName.AllSybase))
				Assert.Ignore("Sybase has no CTE");

			var amount = 1234567890123456.12m;

			using var db   = GetDataContext(context);
			using var rows = db.CreateLocalTable(new[] { new SetOperationAmountRow { Id = 1, Amount = amount, Narrow = 12345678.12m } });

			var d = 0m;

			var nested = rows
				.Select(r => new AmountSide { Id = r.Id, Value = r.Narrow })
				.Concat(rows
					.Select(r => new AmountSide { Id = r.Id + 1, Value = d }));

			var query = (cte ? nested.AsCte() : nested.AsSubQuery())
				.Concat(rows
					.Select(r => new AmountSide { Id = r.Id + 2, Value = r.Amount }));

			ShouldKeepEverySide(context, query, v => d = v, amount);
		}

		[Table]
		sealed class WideScaleAmountRow
		{
			[PrimaryKey]                                                      public int     Id     { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 38, Scale = 17)] public decimal Amount { get; set; }
		}

		// A cast sized from a value beside a Decimal(38, 17) column keeps within 38 digits: 10^21 has 22 integer digits, which
		// come before the scale of the column. Firebird has no Decimal(38, 17).
		[Test]
		public void DecimalParameterInSetOperationKeepsWithinTheMaximumPrecision([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSybase)] string context)
		{
			using var db   = GetDataContext(context);
			using var rows = db.CreateLocalTable(new[] { new WideScaleAmountRow { Id = 1, Amount = 1m } });

			var amount = 1000000000000000000000m;

			var query = rows
				.Select(r => new { r.Id, Value = r.Amount })
				.Concat(rows
					.Select(r => new { Id = r.Id + 1, Value = Sql.AsSql(amount) }));

			var values = query
				.OrderBy(r => r.Id)
				.Select(r => r.Value)
				.ToArray();

			values.Length.ShouldBe(2);

			ShouldBeDecimal(values[0], 1m,     "ToArray, column");
			ShouldBeDecimal(values[1], amount, "ToArray, parameter");

			var first = query
				.OrderByDescending(r => r.Id)
				.Select(r => r.Value)
				.First();

			ShouldBeDecimal(first, amount, "First");
		}

		sealed class AmountCte
		{
			public int      Id    { get; set; }
			public decimal? Value { get; set; }
		}

		// The anchor and the recursive part of a recursive CTE must have the same types on SQL Server, so a decimal parameter in
		// the recursive part keeps the type of the anchor, for a value and for NULL. On Firebird a NULL cast to its default
		// Decimal(18, 10) would make the column overflow. Sybase has no CTE; PostgreSQL does not size such a cast from the value
		// and is the control.
		[Test]
		public void DecimalParameterInRecursiveCteKeepsTheAnchorType([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus, TestProvName.AllFirebird, TestProvName.AllPostgreSQL)] string context)
		{
			using var db   = GetDataContext(context);
			using var rows = db.CreateLocalTable(new[] { new SetOperationAmountRow { Id = 1, Amount = 1234567890.12m } });

			var amount = (decimal?)null;

			var cte = db.GetCte<AmountCte>(c => rows
				.Select(r => new AmountCte { Id = r.Id, Value = r.Amount })
				.Concat(c
					.Where(r => r.Id < 2)
					.Select(r => new AmountCte { Id = r.Id + 1, Value = Sql.AsSql(amount) })));

			foreach (var current in new decimal?[] { 1.5m, null, 1.5m })
			{
				amount = current;

				var values = cte
					.OrderBy(r => r.Id)
					.Select(r => r.Value)
					.ToArray();

				values.Length.ShouldBe(2);

				ShouldBeDecimal(values[0], 1234567890.12m, $"ToArray, anchor, {current}");
				ShouldBeDecimal(values[1], current,        $"ToArray, recursive part, {current}");

				var first = cte
					.OrderByDescending(r => r.Id)
					.Select(r => r.Value)
					.First();

				ShouldBeDecimal(first, current, $"First, recursive part, {current}");
			}
		}

		[Table]
		sealed class SetOperationTextAmountRow
		{
			[PrimaryKey]                                        public int     Id    { get; set; }
			[Column(DataType = DataType.NVarChar, Length = 20)] public decimal Text  { get; set; }
			[Column(DataType = DataType.Money)]                 public decimal Money { get; set; }
		}

		// the row of SetOperationTextAmountRow written with the text as a string: Sybase does not convert a decimal to text when
		// the rows are copied in
		sealed class SetOperationTextAmountSeed
		{
			[PrimaryKey]                                        public int     Id    { get; set; }
			[Column(DataType = DataType.NVarChar, Length = 20)] public string  Text  { get; set; } = null!;
			[Column(DataType = DataType.Money)]                 public decimal Money { get; set; }
		}

		static TempTable<SetOperationTextAmountRow> CreateTextAmountTable(IDataContext db)
		{
			var rows = db.CreateLocalTable<SetOperationTextAmountRow>();

			db.Insert(new SetOperationTextAmountSeed { Id = 1, Text = "12.25", Money = 12.25m }, tableName: rows.TableName);

			return rows;
		}

		// A decimal parameter beside a decimal stored as text or as money is cast to that type as it is: it has no precision or
		// scale to take from the value. Firebird and PostgreSQL do not size such a cast from the value; the others write no such
		// cast.
		[Test]
		public void DecimalParameterInSetOperationBesideTextKeepsTheTextType([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSybase)] string context, [Values] bool money)
		{
			using var db   = GetDataContext(context);
			using var rows = CreateTextAmountTable(db);

			var amount = 1.5m;

			var column = money
				? rows.Select(r => new { r.Id, Value = r.Money })
				: rows.Select(r => new { r.Id, Value = r.Text });

			var query = column
				.Concat(rows
					.Select(r => new { Id = r.Id + 1, Value = Sql.AsSql(amount) }));

			foreach (var current in new[] { 1.5m, 2147483648.123m })
			{
				amount = current;

				query
					.OrderBy(r => r.Id)
					.Select(r => r.Value)
					.ToArray()
					.ShouldBe(new[] { 12.25m, current }, $"ToArray, {current}");

				query
					.OrderByDescending(r => r.Id)
					.Select(r => r.Value)
					.First()
					.ShouldBe(current, $"First, {current}");
			}
		}

		// A decimal parameter beside a type it is not sized against (text, money) or in the recursive part of a CTE is cast to that
		// type as it is, so its value is not read and the command is rendered once. Firebird sizes a cast to text from the value;
		// Sybase has no CTE. The render counter is per thread, so the test runs without LinqService.
		[Test, QueryCacheTest]
		public void DecimalParameterCastToTheOtherSideReusesCommand([IncludeDataSources(false, TestProvName.AllSqlServer2008Plus, TestProvName.AllSybase, TestProvName.AllFirebird)] string context)
		{
			using var db      = GetDataContext(context);
			using var rows    = CreateTextAmountTable(db);
			using var amounts = db.CreateLocalTable(new[] { new SetOperationAmountRow { Id = 1, Amount = 1234567890.12m } });

			var amount = 1.5m;

			if (!context.IsAnyOf(TestProvName.AllFirebird))
			{
				var text = rows
					.Select(r => new { r.Id, Value = r.Text })
					.Concat(rows
						.Select(r => new { Id = r.Id + 1, Value = Sql.AsSql(amount) }))
					.OrderBy(r => r.Id)
					.Select(r => r.Value);

				ShouldReuseCommand(text, values => values.ShouldBe(new[] { 12.25m, 1.5m }, "text"));

				var money = rows
					.Select(r => new { r.Id, Value = r.Money })
					.Concat(rows
						.Select(r => new { Id = r.Id + 1, Value = Sql.AsSql(amount) }))
					.OrderBy(r => r.Id)
					.Select(r => r.Value);

				ShouldReuseCommand(money, values => values.ShouldBe(new[] { 12.25m, 1.5m }, "money"));
			}

			if (!context.IsAnyOf(TestProvName.AllSybase))
			{
				var cte = db.GetCte<AmountCte>(c => amounts
					.Select(r => new AmountCte { Id = r.Id, Value = r.Amount })
					.Concat(c
						.Where(r => r.Id < 2)
						.Select(r => new AmountCte { Id = r.Id + 1, Value = Sql.AsSql((decimal?)amount) })))
					.OrderBy(r => r.Id)
					.Select(r => r.Value);

				ShouldReuseCommand(cte, values => values.ShouldBe(new decimal?[] { 1234567890.12m, 1.5m }, "recursive CTE"));
			}
		}

		[Table]
		sealed class PlainDecimalRow
		{
			[PrimaryKey] public int     Id    { get; set; }
			[Column]     public decimal Plain { get; set; }
		}

		// A value with more digits than Firebird's 18, such as 10m / 3, gives a cast sized from it 18 digits with the integer digits
		// of the value, Decimal(18, 17). Beside a column the integer digits of the column come first, so its values still fit: on
		// Firebird 3 and older the value keeps the ten places of the default Decimal(18, 10), Firebird 4 and later 28 digits.
		// SQL Server and Sybase hold all 29 digits.
		[Test]
		public void DecimalParameterWiderThanTheProviderIsLimited([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSybase, TestProvName.AllFirebird)] string context, [Values(2, 100)] int columnValue)
		{
			var ms = new MappingSchema();

			ms.AddScalarType(typeof(CastAmount), DataType.Decimal);
			ms.SetConvertExpression<decimal, CastAmount>(v => new CastAmount(v));
			ms.SetConvertExpression<CastAmount, decimal>(v => v.Value);
			ms.SetConvertExpression<string, CastAmount>(v => new CastAmount(decimal.Parse(v, CultureInfo.InvariantCulture)));
			ms.SetConvertExpression<CastAmount, string>(v => v.Value.ToString(CultureInfo.InvariantCulture));

			using var db   = GetDataContext(context, ms);
			using var rows = db.CreateLocalTable(new[] { new PlainDecimalRow { Id = 1, Plain = columnValue } });

			var d = 0m;

			var union = rows
				.Select(r => r.Plain)
				.Union(rows
					.Select(r => d));

			var concat = rows
				.Select(r => new { r.Id, Value = r.Plain })
				.Concat(rows
					.Select(r => new { Id = r.Id + 1, Value = d }));

			var asAmount = rows
				.Select(r => Sql.AsSql(Sql.Convert<CastAmount, decimal>(d)));

			foreach (var value in new[] { 10m / 3, 1m / 3 })
			{
				d = value;

				// Firebird keeps ten places beside the column and seventeen in the cast
				var tolerance = 0.0000000001m;

				union
					.ToArray()
					.OrderBy(v => v)
					.ToArray()
					.ShouldBe(new[] { value, columnValue }.OrderBy(v => v).ToArray(), tolerance, $"Union, {value}");

				concat
					.OrderBy(r => r.Id)
					.Select(r => r.Value)
					.ToArray()
					.ShouldBe(new[] { columnValue, value }, tolerance, $"Concat, ToArray, {value}");

				concat
					.OrderByDescending(r => r.Id)
					.Select(r => r.Value)
					.First()
					.ShouldBe(value, tolerance, $"Concat, First, {value}");

				asAmount
					.ToArray()
					.Select(v => v.Value)
					.ShouldBe(new[] { value }, tolerance, $"cast, ToArray, {value}");

				asAmount
					.First()
					.Value
					.ShouldBe(value, tolerance, $"cast, First, {value}");
			}
		}

		sealed class ClientAmount
		{
			public int     Id    { get; set; }
			public decimal Value { get; set; }
		}

		// Firebird casts every parameter of a client collection to the type of its member, by default Decimal(18, 10), which does
		// not hold 2147483648.123: the cast is sized from the value. SQL Server and Sybase write no such cast.
		[Test]
		public void ParameterizedClientCollectionSizesDecimalToTheValue([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSybase, TestProvName.AllFirebird)] string context)
		{
			using var db = GetDataContext(context);

			var items = new[]
			{
				new ClientAmount { Id = 1, Value = 2147483648.123m },
				new ClientAmount { Id = 2, Value = 0.00001m        },
			};

			var query = items.AsQueryable(db, b => b.Parameterize());

			var values = query
				.OrderBy(r => r.Id)
				.Select(r => r.Value)
				.ToArray();

			values.Length.ShouldBe(2);

			ShouldBeDecimal(values[0], 2147483648.123m, "ToArray, first row");
			ShouldBeDecimal(values[1], 0.00001m,        "ToArray, second row");

			var first = query
				.OrderBy(r => r.Id)
				.Select(r => r.Value)
				.First();

			ShouldBeDecimal(first, 2147483648.123m, "First");
		}

		// types mapped to a decimal with only the scale or only the precision
		sealed class ScaleOnlyAmount(decimal value)
		{
			public decimal Value { get; } = value;
		}

		sealed class PrecisionOnlyAmount(decimal value)
		{
			public decimal Value { get; } = value;
		}

		// A cast that states only the scale keeps it and takes the precision from the integer digits of the value; one that states
		// only the precision takes as many places of the value as are left after its integer digits.
		[Test]
		public void DecimalCastWithOneStatedFacetHoldsTheValue([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSybase, TestProvName.AllFirebird)] string context)
		{
			var ms = new MappingSchema();

			ms.AddScalarType(typeof(ScaleOnlyAmount), new SqlDataType(new DbDataType(typeof(ScaleOnlyAmount), DataType.Decimal, null, null, null, 5)));
			ms.SetConvertExpression<decimal, ScaleOnlyAmount>(v => new ScaleOnlyAmount(v));
			ms.SetConvertExpression<ScaleOnlyAmount, decimal>(v => v.Value);
			ms.SetConvertExpression<string, ScaleOnlyAmount>(v => new ScaleOnlyAmount(decimal.Parse(v, CultureInfo.InvariantCulture)));
			ms.SetConvertExpression<ScaleOnlyAmount, string>(v => v.Value.ToString(CultureInfo.InvariantCulture));

			ms.AddScalarType(typeof(PrecisionOnlyAmount), new SqlDataType(new DbDataType(typeof(PrecisionOnlyAmount), DataType.Decimal, null, null, 3, null)));
			ms.SetConvertExpression<decimal, PrecisionOnlyAmount>(v => new PrecisionOnlyAmount(v));
			ms.SetConvertExpression<PrecisionOnlyAmount, decimal>(v => v.Value);
			ms.SetConvertExpression<string, PrecisionOnlyAmount>(v => new PrecisionOnlyAmount(decimal.Parse(v, CultureInfo.InvariantCulture)));
			ms.SetConvertExpression<PrecisionOnlyAmount, string>(v => v.Value.ToString(CultureInfo.InvariantCulture));

			using var db   = GetDataContext(context, ms);
			using var rows = db.CreateLocalTable(new[] { new CastTextRow { Id = 1 } });

			var d = 0m;

			var withScale = rows
				.Select(r => Sql.AsSql(Sql.Convert<ScaleOnlyAmount, decimal>(d)));

			var withPrecision = rows
				.Select(r => Sql.AsSql(Sql.Convert<PrecisionOnlyAmount, decimal>(d)));

			foreach (var (value, toScale, toPrecision) in new[] { (1.5m, 1.5m, 1.5m), (123.456m, 123.456m, 123m), (1.2345m, 1.2345m, 1.23m), (1.1234512m, 1.12345m, 1.12m) })
			{
				d = value;

				var tolerance = value * 0.000000000001m;

				withScale
					.First()
					.Value
					.ShouldBe(toScale, tolerance, $"scale, First, {value}");

				withScale
					.ToArray()
					.Select(v => v.Value)
					.ShouldBe(new[] { toScale }, tolerance, $"scale, ToArray, {value}");

				withPrecision
					.First()
					.Value
					.ShouldBe(toPrecision, tolerance, $"precision, First, {value}");

				withPrecision
					.ToArray()
					.Select(v => v.Value)
					.ShouldBe(new[] { toPrecision }, tolerance, $"precision, ToArray, {value}");
			}
		}

		// A SQLite provider from outside the library whose builder sizes a cast to text from the value bound to the parameter,
		// as Firebird's does, reading the value through the base builder.
		sealed class ValueSizedTextSQLiteProvider(string name, SQLiteProvider provider) : SQLiteDataProvider(name, provider)
		{
			public override ISqlBuilder CreateSqlBuilder(MappingSchema mappingSchema, DataOptions dataOptions)
			{
				return new ValueSizedTextSQLiteSqlBuilder(this, mappingSchema, dataOptions, GetSqlOptimizer(dataOptions), SqlProviderFlags);
			}
		}

		sealed class ValueSizedTextSQLiteSqlBuilder(IDataProvider? provider, MappingSchema mappingSchema, DataOptions dataOptions, ISqlOptimizer sqlOptimizer, SqlProviderFlags sqlProviderFlags)
			: SQLiteSqlBuilder(provider, mappingSchema, dataOptions, sqlOptimizer, sqlProviderFlags)
		{
			protected override ISqlBuilder CreateSqlBuilder()
			{
				return new ValueSizedTextSQLiteSqlBuilder(DataProvider, MappingSchema, DataOptions, SqlOptimizer, SqlProviderFlags);
			}

			protected override void BuildTypedExpression(DbDataType dataType, ISqlExpression value)
			{
				if (value is SqlParameter parameter && dataType.SystemType == typeof(string))
				{
					var length = GetRenderValue(parameter).ProviderValue?.ToString()?.Length ?? 1;

					StringBuilder.Append("substr(");
					base.BuildTypedExpression(dataType, value);
					StringBuilder.Append(", 1, ");
					StringBuilder.Append(length.ToString(CultureInfo.InvariantCulture));
					StringBuilder.Append(')');

					return;
				}

				base.BuildTypedExpression(dataType, value);
			}
		}

		// A builder outside the library that reads a parameter's value while it renders marks the render as the built-in ones
		// do, so its command is not reused with the text sized for another value.
		[Test]
		public void ValueSizedCastOfExternalBuilderIsNotReused([IncludeDataSources(false, TestProvName.AllSQLiteBase)] string context)
		{
			var provider = new ValueSizedTextSQLiteProvider(context + ".ValueSizedText", context == ProviderName.SQLiteClassic ? SQLiteProvider.System : SQLiteProvider.Microsoft);
			var options  = new DataOptions()
				.UseConnectionString(provider, GetConnectionString(context));

			using var db   = GetDataConnection(options);
			using var rows = db.CreateLocalTable(new[]
			{
				new CastTextRow { Id = 1, Text = "12345" },
				new CastTextRow { Id = 2, Text = "7"     },
				new CastTextRow { Id = 3, Text = "1"     },
			});

			var n = 7;

			var byText = rows
				.Where(x => x.Text == Sql.Convert<string, int>(n))
				.Select(x => x.Id);

			foreach (var (value, id) in new[] { (7, 2), (12345, 1), (7, 2) })
			{
				n = value;

				byText
					.First()
					.ShouldBe(id, $"First, {value}");

				byText
					.ToArray()
					.ShouldBe(new[] { id }, $"ToArray, {value}");
			}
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
