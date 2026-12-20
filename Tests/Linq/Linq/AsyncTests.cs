using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.DataProvider.DuckDB;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.Internal.Async;
using LinqToDB.Interceptors;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Linq.Helpers.InExpression;
using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class AsyncTests : TestBase
	{
		[Test]
		[UsesRemoteContext]
		public async Task Test([DataSources(false)] string context)
		{
			await TestImpl(context);
		}

		async Task TestImpl(string context)
		{
			Test1(context);

			if (TestConfiguration.DisableRemoteContext)
				Assert.Inconclusive("Remote context disabled");

			using var db = GetDataContext(context + LinqServiceSuffix);
			var list = await db.Parent.ToArrayAsync();
			Assert.That(list, Is.Not.Empty);
		}

		[Test]
		[UsesRemoteContext]
		public void Test1([DataSources(false)] string context)
		{
			if (TestConfiguration.DisableRemoteContext)
				Assert.Inconclusive("Remote context disabled");

			using var db = GetDataContext(context + LinqServiceSuffix);
			var list = db.Parent.ToArrayAsync().Result;
			Assert.That(list, Is.Not.Empty);
		}

		[Test]
		[UsesRemoteContext]
		public async Task TestForEach([DataSources(false)] string context)
		{
			await TestForEachImpl(context);
		}

		async Task TestForEachImpl(string context)
		{
			if (TestConfiguration.DisableRemoteContext)
				Assert.Inconclusive("Remote context disabled");

			using var db = GetDataContext(context + LinqServiceSuffix);
			var list = new List<Parent>();

			await db.Parent.ForEachAsync(list.Add);

			Assert.That(list, Is.Not.Empty);
		}

		[Test]
		public async Task TestExecute1([DataSources(false)] string context)
		{
			await TestExecute1Impl(context);
		}

		async Task TestExecute1Impl(string context)
		{
			using var conn = GetDataContext(context);
			conn.InlineParameters = true;

			var sql = conn.Person
					.Where(p => p.ID == 1)
					.Select(p => p.FirstName)
					.Take(1)
					.ToSqlQuery().Sql;

			var res = await conn.SetCommand(sql).ExecuteAsync<string>();

			Assert.That(res, Is.EqualTo("John"));
		}

		[Test]
		public void TestExecute2([DataSources(false)] string context)
		{
			using var conn = GetDataContext(context);
			conn.InlineParameters = true;

			var sql = conn.Person
					.Where(p => p.ID == 1)
					.Select(p => p.FirstName)
					.Take(1)
					.ToSqlQuery().Sql;

			var res = conn.SetCommand(sql).ExecuteAsync<string>().Result;

			Assert.That(res, Is.EqualTo("John"));
		}

		[Test]
		public async Task TestQueryToArray([DataSources(false)] string context)
		{
			await TestQueryToArrayImpl(context);
		}

		async Task TestQueryToArrayImpl(string context)
		{
			using var conn = GetDataContext(context);
			conn.InlineParameters = true;

			var sql = conn.Person
					.Where(p => p.ID == 1)
					.Select(p => p.FirstName)
					.Take(1)
					.ToSqlQuery().Sql;

			await using var rd = await conn.SetCommand(sql).ExecuteReaderAsync();
			var list = await rd.QueryToArrayAsync<string>();

			Assert.That(list[0], Is.EqualTo("John"));
		}

		[Test]
		public async Task TestQueryToAsyncEnumerable([DataSources(false)] string context)
		{
			await TestQueryToAsyncEnumerableImpl(context);
		}

		async Task TestQueryToAsyncEnumerableImpl(string context)
		{
			using var conn = GetDataContext(context);
			conn.InlineParameters = true;

			var sql = conn.Person.Where(p => p.ID == 1).Select(p => p.Name).Take(1).ToSqlQuery().Sql;

			var list = await AsyncEnumerableToListAsync(
					conn.SetCommand(sql)
						.QueryToAsyncEnumerable<string>());

			Assert.That(list[0], Is.EqualTo("John"));
		}

		[Test]
		public async Task FirstAsyncTest([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var person = await db.Person.FirstAsync(p => p.ID == 1);

			Assert.That(person.ID, Is.EqualTo(1));
		}

		[Test]
		public async Task ContainsAsyncTest([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var p = new Person { ID = 1 };

			var r = await db.Person.ContainsAsync(p);

			Assert.That(r, Is.True);
		}

		[Test]
		public async Task TestFirstOrDefault([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var param = 4;
			var resultQuery =
						from o in db.Parent
						where Sql.Ext.In(o.ParentID, 1, 2, 3, (int?)null) || o.ParentID == param
						select o;

			var _ = await resultQuery.FirstOrDefaultAsync();
		}

		[Test]
		public async Task TakeSkipTest([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var resultQuery = db.Parent.OrderBy(p => p.ParentID).Skip(1).Take(2);

			AreEqual(
				resultQuery.ToArray(),
				await resultQuery.ToArrayAsync());
		}

		[Test]
		public async Task AsAsyncEnumerable1Test([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var resultQuery = db.Parent.AsAsyncEnumerable();
			var list = new List<Parent>();
			await foreach (var row in resultQuery)
				list.Add(row);

			AreEqual(Parent, list);
		}

		[Test]
		public async Task AsAsyncEnumerable2Test([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var resultQuery = db.Parent.Where(x => x.ParentID > 1).AsAsyncEnumerable();
			var list = new List<Parent>();
			await foreach (var row in resultQuery)
				list.Add(row);

			AreEqual(Parent.Where(x => x.ParentID > 1), list);
		}

		[Test]
		public async Task AsyncEnumerableCast1Test([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var resultQuery = (IAsyncEnumerable<Parent>)db.Parent;
			var list = new List<Parent>();
			await foreach (var row in resultQuery)
				list.Add(row);

			AreEqual(Parent, list);
		}

		[Test]
		public async Task AsyncEnumerableCast2Test([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var resultQuery = (IAsyncEnumerable<Parent>)db.Parent.Where(x => x.ParentID > 1);
			var list = new List<Parent>();
			await foreach (var row in resultQuery)
				list.Add(row);

			AreEqual(Parent.Where(x => x.ParentID > 1), list);
		}

		[Test]
		[NoBaselines("With a cancelled token, whether the SQL is captured depends on the driver and its connection pool")]
		public async Task CancellableAsyncEnumerableTest([DataSources] string context)
		{
			using var cts = new CancellationTokenSource();
			var cancellationToken = cts.Token;
			cts.Cancel();

			using var db = GetDataContext(context);

			var resultQuery = db.Parent.AsAsyncEnumerable().WithCancellation(cancellationToken);

			await Assert.ThatAsync(async () =>
			{
				try
				{
					await foreach (var row in resultQuery)
					{ }
				}
				catch (OperationCanceledException)
				{
					// this casts any exception that inherits from OperationCanceledException
					//   to a OperationCanceledException to pass the assert check above
					//   (needed for TaskCanceledException)
					throw new OperationCanceledException();
				}
				catch (Exception ex) when (ex.Message.Contains("ORA-01013") && context.IsAnyOf(TestProvName.AllOracleManaged))
				{
					// ~Aliens~ Oracle
					throw new OperationCanceledException();
				}
			}, Throws.TypeOf<OperationCanceledException>());

			// the cancelled token leaves a pending server-side cancel on a Firebird attachment (#6012)
			TestUtils.DiscardFirebirdConnection(db);
		}

		// The enumerator for a linq2db query creates its underlying enumerator lazily, on the first
		// MoveNextAsync, so disposing before that must be a no-op.
		// https://github.com/linq2db/linq2db/discussions/5891
		[Test]
		public async Task DisposeAsyncWithoutMoveNextTest([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var enumerator = db.Parent.AsAsyncEnumerable().GetAsyncEnumerator();

			await enumerator.DisposeAsync();
		}

		[Test]
		public async Task DisposeAsyncTwiceWithoutMoveNextTest([DataSources] string context)
		{
			using var db = GetDataContext(context);

			await using var enumerator = db.Parent.AsAsyncEnumerable().GetAsyncEnumerator();

			await enumerator.DisposeAsync();
		}

		[Test]
		public async Task DisposeAsyncTwiceAfterEnumerationTest([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var enumerator = db.Parent.AsAsyncEnumerable().GetAsyncEnumerator();

			var count = 0;
			while (await enumerator.MoveNextAsync())
				count++;

			count.ShouldBe(Parent.Count());

			await enumerator.DisposeAsync();
			await enumerator.DisposeAsync();
		}

		[Test]
		public async Task CurrentBeforeMoveNextTest([DataSources] string context)
		{
			using var db = GetDataContext(context);

			await using var enumerator = db.Parent.AsAsyncEnumerable().GetAsyncEnumerator();

			Action act = () => { _ = enumerator.Current; };
			act.ShouldThrow<InvalidOperationException>();
		}

		// MaskingChild maps to a table that does not exist, so the eager-load preamble fails inside the
		// enumerator's initializer while its inner enumerator is still null. A query without preambles
		// runs nothing there that can fail, so it cannot reach this path.
		[Test]
		public async Task DisposeAsyncDoesNotMaskInitFailureTest([DataSources] string context)
		{
			using var db = GetDataContext(context);

			Func<Task> act = async () =>
			{
				await using var enumerator = db.GetTable<MaskingParent>()
					.LoadWith(p => p.Children)
					.AsAsyncEnumerable()
					.GetAsyncEnumerator();

				await enumerator.MoveNextAsync();
			};

			var ex = await act.ShouldThrowAsync<Exception>();
			ex.ShouldNotBeOfType<NullReferenceException>();
		}

		// ForEachUntilAsync stops when the callback returns false, per its own documentation and per
		// the non-linq2db source path asserted here as the control.
		[Test]
		public async Task ForEachUntilAsyncStopsOnFalseTest([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected = new List<int>();
			await Parent.OrderBy(p => p.ParentID).AsQueryable().ForEachUntilAsync(p =>
			{
				expected.Add(p.ParentID);
				return expected.Count < 2;
			});

			var all = new List<int>();
			await db.Parent.OrderBy(p => p.ParentID).ForEachUntilAsync(p =>
			{
				all.Add(p.ParentID);
				return true;
			});

			var stopped = new List<int>();
			await db.Parent.OrderBy(p => p.ParentID).ForEachUntilAsync(p =>
			{
				stopped.Add(p.ParentID);
				return stopped.Count < 2;
			});

			// an implementation that always stopped on the first row would satisfy `stopped` by
			// accident, so pin that the two arms can differ at all
			expected.Count.ShouldBe(2);
			all.Count.ShouldBeGreaterThan(expected.Count);

			stopped.ShouldBe(expected);
		}

		[Test]
		public async Task ForEachUntilAsyncEagerLoadTest([DataSources] string context)
		{
			using var db = GetDataContext(context);

			// each arm must build its own query: sharing one lets the second arm read the preamble
			// results the first one cached, hiding whether it initializes them itself
			var expected = await db.Parent.LoadWith(p => p.Children).OrderBy(p => p.ParentID).ToListAsync();

			var actual = new List<Parent>();
			await db.Parent.LoadWith(p => p.Children).OrderBy(p => p.ParentID).ForEachUntilAsync(p =>
			{
				actual.Add(p);
				return true;
			});

			// without eager-loaded children the child-count comparison below could not fail
			expected.Sum(p => p.Children.Count).ShouldBeGreaterThan(0);

			actual.Select(p => p.ParentID).ShouldBe(expected.Select(p => p.ParentID));
			actual.Select(p => p.Children.Count).ShouldBe(expected.Select(p => p.Children.Count));
		}

		[Test]
		public async Task ToLookupAsyncTest([DataSources] string context)
		{
			await using var db = GetDataContext(context);

			var q =
				from c in db.Child
				orderby c.ParentID, c.ChildID
				select c;

			var g1 = (await q.ToListAsync()).ToLookup(c => c.ParentID);
			var g2 = await db.Child.ToLookupAsync(c => c.ParentID);

			Assert.That(g1, Has.Count.EqualTo(g2.Count));

			foreach (var g in g1)
				AreEqual(g1[g.Key], g2[g.Key]);
		}

		[Test]
		public async Task ToLookupElementAsyncTest([DataSources] string context)
		{
			await using var db = GetDataContext(context);

			var q =
				from c in db.Child
				orderby c.ParentID, c.ChildID
				select c;

			var g1 = (await q.ToListAsync()).ToLookup(c => c.ParentID, c => c.ChildID);
			var g2 = await db.Child.ToLookupAsync(c => c.ParentID, c => c.ChildID);

			Assert.That(g1, Has.Count.EqualTo(g2.Count));

			foreach (var g in g1)
				AreEqual(g1[g.Key], g2[g.Key]);
		}

		// Queries, returned by LoadWith/database-specific extensions or by temporary table creation, are wrappers
		// over linq2db query. Materialization extensions below must recognize them, otherwise query is executed
		// synchronously on a thread pool thread instead of using async ADO.NET API.
		[Test]
		public async Task LoadWithQueryMaterializedAsynchronously([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var interceptor = new DataReaderApiInterceptor();

			using var db = GetDataConnection(context, interceptor: interceptor);

			var records = await db.Child.LoadWith(c => c.Parent).ToListAsync();

			records.ShouldNotBeEmpty();
			records.ShouldAllBe(c => c.Parent != null);

			interceptor.AsyncCalls.ShouldBeGreaterThan(0);
			interceptor.SyncCalls.ShouldBe(0);
		}

		[Test]
		public async Task TempTableMaterializedAsynchronously([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var interceptor = new DataReaderApiInterceptor();

			using var db    = GetDataConnection(context, interceptor: interceptor);
			using var table = db.CreateLocalTable(new[] { new AsyncMaterializationRecord { Id = 1 } });

			interceptor.Reset();

			var records = await table.ToListAsync();

			records.ShouldHaveSingleItem();

			var asyncRecords = new List<AsyncMaterializationRecord>();

			await foreach (var record in table.AsAsyncEnumerable())
				asyncRecords.Add(record);

			asyncRecords.ShouldHaveSingleItem();

			interceptor.AsyncCalls.ShouldBeGreaterThan(0);
			interceptor.SyncCalls.ShouldBe(0);
		}

		[Test]
		public async Task DatabaseSpecificTableMaterializedAsynchronously([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var interceptor = new DataReaderApiInterceptor();

			using var db = GetDataConnection(context, interceptor: interceptor);

			var records = await db.Child.AsSQLite().ToListAsync();

			records.ShouldNotBeEmpty();

			interceptor.AsyncCalls.ShouldBeGreaterThan(0);
			interceptor.SyncCalls.ShouldBe(0);
		}

		// AsDuckDB over IQueryable (rather than ITable) is the only shape that produces
		// DatabaseSpecificQueryable; SQLite has no such overload.
		[Test]
		public async Task DatabaseSpecificQueryableMaterializedAsynchronously([IncludeDataSources(TestProvName.AllDuckDB)] string context)
		{
			var interceptor = new DataReaderApiInterceptor();

			using var db = GetDataConnection(context, interceptor: interceptor);

			var records = await db.Child.Where(c => c.ChildID > 0).AsDuckDB().ToListAsync();

			records.ShouldNotBeEmpty();

			interceptor.AsyncCalls.ShouldBeGreaterThan(0);
			interceptor.SyncCalls.ShouldBe(0);
		}

		[Table]
		sealed class AsyncMaterializationRecord
		{
			[PrimaryKey] public int Id { get; set; }
		}

		[Table("Parent")]
		sealed class MaskingParent
		{
			[PrimaryKey] public int ParentID { get; set; }

			[Association(ThisKey = "ParentID", OtherKey = "ParentID")]
			public List<MaskingChild> Children { get; set; } = null!;
		}

		[Table("NoSuchTable")]
		sealed class MaskingChild
		{
			[PrimaryKey] public int ParentID { get; set; }
		}

		sealed class DataReaderApiInterceptor : CommandInterceptor
		{
			public int SyncCalls  { get; private set; }
			public int AsyncCalls { get; private set; }

			public void Reset()
			{
				SyncCalls  = 0;
				AsyncCalls = 0;
			}

			public override Option<DbDataReader> ExecuteReader(CommandEventData eventData, DbCommand command, CommandBehavior commandBehavior, Option<DbDataReader> result)
			{
				SyncCalls++;
				return base.ExecuteReader(eventData, command, commandBehavior, result);
			}

			public override Task<Option<DbDataReader>> ExecuteReaderAsync(CommandEventData eventData, DbCommand command, CommandBehavior commandBehavior, Option<DbDataReader> result, CancellationToken cancellationToken)
			{
				AsyncCalls++;
				return base.ExecuteReaderAsync(eventData, command, commandBehavior, result, cancellationToken);
			}
		}
	}
}
