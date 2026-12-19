using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.Data.RetryPolicy;
using LinqToDB.DataProvider;
using LinqToDB.DataProvider.SqlServer;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Data
{
	[TestFixture]
	public class RetryPolicyTest : TestBase
	{
		sealed class Retry : IRetryPolicy
		{
			public int Count { get; private set; }

			public TResult Execute<TResult>(Func<TResult> operation)
			{
				Count++;

				try
				{
					return operation();
				}
				catch
				{
					throw new TestException();
				}
			}

			public void Execute(Action operation)
			{
				Count++;

				try
				{
					operation();
				}
				catch
				{
					throw new TestException();
				}
			}

			public Task<TResult> ExecuteAsync<TResult>(Func<CancellationToken, Task<TResult>> operation, CancellationToken cancellationToken = default(CancellationToken))
			{
				Count++;
				try
				{
					var res = operation(cancellationToken);
					res.Wait(cancellationToken);
					return res;
				}
				catch
				{
					throw new TestException();
				}
			}

			public Task ExecuteAsync(Func<CancellationToken,Task> operation, CancellationToken cancellationToken = new CancellationToken())
			{
				Count++;
				try
				{
					var res = operation(cancellationToken);
					res.Wait(cancellationToken);
					return res;
				}
				catch
				{
					throw new TestException();
				}
			}
		}

		public sealed class TestException : Exception;

		public class FakeClass;

		sealed class RetryableFailureException : Exception;

		sealed class SingleRetryPolicy() : RetryPolicyBase(1, TimeSpan.FromMilliseconds(1), 1.0, 2.0, TimeSpan.FromMilliseconds(1))
		{
			protected override bool ShouldRetryOn(Exception exception) => exception is RetryableFailureException;
		}

		[ActiveIssue(6569, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}2{1}but was", Details = "A shared retry-policy instance is reset by another connection's execution, so MaxRetryCount = 1 retries 5 times; measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6569")]
		public void RetryPolicyInstanceStateIsNotSharedBetweenConnections([DataSources(false)] string context)
		{
			var policy   = new SingleRetryPolicy();
			var attempts = 0;
			var stop     = false;

			using var requestB = new SemaphoreSlim(0);
			using var doneB    = new SemaphoreSlim(0);
			using var a        = GetDataConnection(context, o => o.UseRetryPolicy(policy));
			using var b        = GetDataConnection(context, o => o.UseRetryPolicy(policy));

			// connection B executes on request, so its start of an execution is sequenced inside A's retry loop
			var worker = Task.Run(() =>
			{
				while (true)
				{
					requestB.Wait();

					if (Volatile.Read(ref stop))
						return;

					try
					{
						_ = b.RetryPolicy!.Execute(() => 0);
					}
					finally
					{
						doneB.Release();
					}
				}
			});

			try
			{
				Assert.That(
					() => a.RetryPolicy!.Execute<int>(() =>
					{
						attempts++;

						if (attempts < 6)
						{
							_ = requestB.Release();
							doneB
								.Wait(TimeSpan.FromSeconds(30))
								.ShouldBeTrue();
						}

						throw new RetryableFailureException();
					}),
					Throws.TypeOf<RetryableFailureException>());
			}
			finally
			{
				Volatile.Write(ref stop, true);
				_ = requestB.Release();
				worker.Wait();
			}

			// MaxRetryCount = 1: the first attempt plus one retry
			attempts.ShouldBe(2);
		}

		[Test]
		public void TestRetryPolicy([DataSources(false)] string context)
		{
			var ret = new Retry();
			Assert.That(() =>
			{
				using var db = GetDataConnection(context, retryPolicy: ret);
				// ReSharper disable once ReturnValueOfPureMethodIsNotUsed
				db.GetTable<FakeClass>().ToList();
			}, Throws.TypeOf<TestException>());

			Assert.That(ret.Count, Is.EqualTo(2)); // 1 - open connection, 1 - execute command
		}

		[Test]
		public void RetryPolicyOptions1([DataSources(false)] string context)
		{
			var ret = new Retry();
			Assert.That(() =>
			{
				using var db = GetDataContext(context, o => o.UseRetryPolicy(ret));
				// ReSharper disable once ReturnValueOfPureMethodIsNotUsed
				db.GetTable<FakeClass>().ToList();
			}, Throws.TypeOf<TestException>());

			Assert.That(ret.Count, Is.EqualTo(2)); // 1 - open connection, 1 - execute command
		}

		[Test]
		public void RetryPolicyOptions2([DataSources(false)] string context)
		{
			var ret = new Retry();
			Assert.That(() =>
			{
				using var db = GetDataContext(context, o => o.UseRetryPolicy(ret));
				// ReSharper disable once ReturnValueOfPureMethodIsNotUsed
				db.GetTable<FakeClass>().ToList();
			}, Throws.TypeOf<TestException>());

			Assert.That(ret.Count, Is.EqualTo(2)); // 1 - open connection, 1 - execute command
		}

		[Test]
		public async Task ExecuteAsync([IncludeDataSources(TestProvName.AllSqlServer2008)] string context)
		{
			using var db = GetDataConnection(context, retryPolicy: new SqlServerRetryPolicy());
			var i = await db.ExecuteAsync("SELECT 1");

			Assert.That(i, Is.EqualTo(-1));
		}

		[Test]
		public async Task ExecuteAsyncOption([IncludeDataSources(TestProvName.AllSqlServer2008)] string context)
		{
			using var db = GetDataContext(context, o => o.UseRetryPolicy(new SqlServerRetryPolicy()));
			var i = await db.ExecuteAsync("SELECT 1");

			Assert.That(i, Is.EqualTo(-1));
		}

		[Test]
		public void RetryPolicyAsync([DataSources(false)] string context)
		{
			var ret = new Retry();

			try
			{
				using var db = GetDataContext(context, o => o.UseRetryPolicy(ret));
				var r = db.GetTable<FakeClass>().ToListAsync();
				r.Wait();
			}
			catch (AggregateException ex)
			{
				Assert.That(ex.InnerExceptions.OfType<TestException>().Single(), Is.Not.Null);
			}

			Assert.That(ret.Count, Is.EqualTo(2)); // 1 - open connection, 1 - execute command
		}

		[Test]
		public void RetryPolicyFactory([DataSources(false)] string context)
		{
			try
			{
				using (var db = GetDataContext(context, o => o.UseFactory(connection => new DummyRetryPolicy())))
				using (db.CreateLocalTable<MyEntity>())
				{
					Assert.Fail("Exception expected");
				}
			}
			catch (NotImplementedException ex)
			{
				Assert.That(ex.Message, Is.EqualTo("Execute"));
			}
		}

		[Test]
		public void RetryPolicyFactoryOption([DataSources(false)] string context)
		{
			try
			{
				using (var db = GetDataContext(context, o => o.UseRetryPolicy(new DummyRetryPolicy())))
				using (db.CreateLocalTable<MyEntity>())
				{
					Assert.Fail("Exception expected");
				}
			}
			catch (NotImplementedException ex)
			{
				Assert.That(ex.Message, Is.EqualTo("Execute"));
			}
		}

		[Test]
		public void ExternalConnection([DataSources(false)] string context)
		{
			using var db1 = GetDataConnection(context);

			var connection = db1.OpenDbConnection();

			try
			{
				using (var db = new DataConnection(new DataOptions().UseConnection(db1.DataProvider, connection).UseFactory(connection => new DummyRetryPolicy())))
				using (db.CreateLocalTable<MyEntity>())
				{
					Assert.Fail("Exception expected");
				}
			}
			catch (NotImplementedException ex)
			{
				Assert.That(ex.Message, Is.EqualTo("ExecuteT"));
			}
		}

		[Test]
		public void ExternalConnectionOption([DataSources(false)] string context)
		{
			using var db1 = GetDataConnection(context);
			var connection = db1.OpenDbConnection();
			try
			{
				using (var db = GetDataContext(context,
					o => o
						.UseConnection(db1.DataProvider, connection)
						.UseRetryPolicy(new DummyRetryPolicy())))

				using (db.CreateLocalTable<MyEntity>())
				{
					Assert.Fail("Exception expected");
				}
			}
			catch (NotImplementedException ex)
			{
				Assert.That(ex.Message, Is.EqualTo("ExecuteT"));
			}
		}

		[Table]
		sealed class MyEntity
		{
			[Column                       ] public long   Id   { get; set; }
			[NotNull, Column(Length = 256)] public string Name { get; set; } = null!;
		}

		sealed class DummyRetryPolicy : IRetryPolicy
		{
			public TResult       Execute<TResult>(Func<TResult> operation)                                                                                              => throw new NotImplementedException("ExecuteT");
			public void          Execute(Action operation)                                                                                                              => throw new NotImplementedException("Execute");
			public Task<TResult> ExecuteAsync<TResult>(Func<CancellationToken, Task<TResult>> operation, CancellationToken cancellationToken = new CancellationToken()) => throw new NotImplementedException("ExecuteAsyncT");
			public Task          ExecuteAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken = new CancellationToken())                   => throw new NotImplementedException("ExecuteAsync");
		}

		// issue reproduced on Open for MySqlConnector
		[ActiveIssue(3431, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Cannot Open when State is Connecting.",
			Details = "the retry policy reopens a connection that is already opening - #3431's subject.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3431")]
		public void RetryPolicyDoesNotReopenConnectionThatIsOpening([IncludeDataSources(TestProvName.AllMySqlConnector)] string context)
		{
			var connectionString = DataConnection.GetConnectionString(context);
			var provider = DataConnection.GetDataProvider(context);

			using var db = GetDataContext(
				context,
				o => o
					.UseRetryPolicy(new RetryOnAnyExceptionPolicy())
					.UseConnectionString(provider, "BAD" + connectionString));

			db.Person.ToArray();
		}

		[ActiveIssue(3431, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Cannot Open when State is Connecting.",
			Details = "as RetryPolicyDoesNotReopenConnectionThatIsOpening, through the async path.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3431")]
		public async Task RetryPolicyDoesNotReopenConnectionThatIsOpeningAsync([IncludeDataSources(TestProvName.AllMySqlConnector)] string context)
		{
			var connectionString = DataConnection.GetConnectionString(context);
			var provider = DataConnection.GetDataProvider(context);

			using var db = GetDataContext(
				context,
				o => o
					.UseRetryPolicy(new RetryOnAnyExceptionPolicy())
					.UseConnectionString(provider, "BAD" + connectionString));

			await db.Person.ToArrayAsync();
		}

		sealed class RetryOnAnyExceptionPolicy : RetryPolicyBase
		{
			public RetryOnAnyExceptionPolicy()
				: base(1, default, 1, 1, default)
			{
			}

			protected override bool ShouldRetryOn(Exception exception) => true;
		}

		sealed class TestDelayRetryPolicy(double expBase) : RetryPolicyBase(
			10,
			Configuration.RetryPolicy.DefaultMaxDelay,
			Configuration.RetryPolicy.DefaultRandomFactor,
			expBase,
			Configuration.RetryPolicy.DefaultCoefficient)
		{
			protected override bool ShouldRetryOn(Exception exception) => exception is InvalidOperationException;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4913")]
		public void GetNextDelay_Invalid_ExpBase()
		{
			Assert.That(() =>
			{
				IRetryPolicy policy = new TestDelayRetryPolicy(0.999);
				policy.Execute(() => throw new InvalidOperationException());
			}, Throws.InstanceOf<ArgumentOutOfRangeException>().With.Property(nameof(ArgumentOutOfRangeException.ParamName)).EqualTo("exponentialBase"));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4913")]
		public void GetNextDelay_MinAllowed_ExpBase()
		{
			Assert.That(() =>
			{
				IRetryPolicy policy = new TestDelayRetryPolicy(1.0);
				policy.Execute(() => throw new InvalidOperationException());
			}, Throws.InstanceOf<InvalidOperationException>());
		}

#if !NETFRAMEWORK
		// not for netfx: GC.GetAllocatedBytesForCurrentThread is not available in .NET Framework 4.6.2

		// The default policy factory creates a policy per connection; a long-lived flow (a console loop, a worker,
		// a UI thread) runs synchronous queries through many such instances.
		[Test]
		public void PolicyPerConnection_SyncExecutions_DoNotGrowExecutionContext()
		{
			Func<int> op     = () => 0;
			Action    action = () => { };

			for (var i = 0; i < 5000; i++)
			{
				new SingleRetryPolicy()
					.Execute(op);
				new SingleRetryPolicy()
					.Execute(action);
			}

			var before = GC.GetAllocatedBytesForCurrentThread();

			for (var i = 0; i < 100; i++)
				new SingleRetryPolicy()
					.Execute(op);

			var perExecution = (GC.GetAllocatedBytesForCurrentThread() - before) / 100;

			// a few hundred bytes, independent of how many policies ran on this flow before
			perExecution.ShouldBeLessThan(2048);
		}

		// The same through DataConnection: a policy per connection from a factory, one synchronous command each.
		[Test]
		public void PolicyFactory_SyncQueries_DoNotGrowExecutionContext([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var first = GetDataConnection(context);

			var options = first.Options.UseFactory(_ => new TransientRetryPolicy());

			for (var i = 0; i < 3000; i++)
			{
				using var db = new DataConnection(options);
				db.Execute<int>("SELECT 1");
			}

			var before = GC.GetAllocatedBytesForCurrentThread();

			for (var i = 0; i < 20; i++)
			{
				using var db = new DataConnection(options);
				db.Execute<int>("SELECT 1");
			}

			var perConnection = (GC.GetAllocatedBytesForCurrentThread() - before) / 20;

			// 15 KB (Microsoft.Data.Sqlite) to 100 KB (System.Data.SQLite) per connection and query without the leak,
			// over 2 MB with an execution context entry left by each of the 3,000 policies before
			perConnection.ShouldBeLessThan(512 * 1024);
		}

		// A policy that exposes the count (for logging or metrics) is read after the execution has returned:
		// the read must not write to the caller's execution context either.
		[Test]
		public void PolicyPerConnection_ExceptionsEncounteredReadAfterExecution_DoesNotGrowExecutionContext()
		{
			Func<int> op = () => 0;

			for (var i = 0; i < 5000; i++)
			{
				var policy = new CountingRetryPolicy();

				policy.Execute(op);
				policy.RetriesSoFar.ShouldBe(0);
			}

			var before = GC.GetAllocatedBytesForCurrentThread();

			for (var i = 0; i < 100; i++)
			{
				var policy = new CountingRetryPolicy();

				policy.Execute(op);
				_ = policy.RetriesSoFar;
			}

			var perExecution = (GC.GetAllocatedBytesForCurrentThread() - before) / 100;

			perExecution.ShouldBeLessThan(2048);
		}

		// The exception list is created on the first failure: an execution that succeeds on its first attempt allocates
		// only what master does (the two writes of Suspended, about 450 bytes), not a list and an execution context entry.
		[Test]
		public async Task SharedPolicy_SuccessfulExecutions_AllocateNoExceptionList([Values] bool async)
		{
			var policy = new SingleRetryPolicy();

			Func<int>                          op      = () => 0;
			Func<CancellationToken, Task<int>> asyncOp = _ => Task.FromResult(0);

			for (var i = 0; i < 1000; i++)
			{
				policy.Execute(op);
				await policy.ExecuteAsync(asyncOp);
			}

			var before = GC.GetAllocatedBytesForCurrentThread();

			for (var i = 0; i < 100; i++)
			{
				if (async)
					policy
						.ExecuteAsync(asyncOp)
						.GetAwaiter()
						.GetResult();
				else
					policy.Execute(op);
			}

			var perExecution = (GC.GetAllocatedBytesForCurrentThread() - before) / 100;

			// 448 bytes on master and with this change; 928 (sync) and 728 (async) with a list per execution
			perExecution.ShouldBeLessThan(600);
		}
#endif

		sealed class RetryableFailureException : Exception;

		sealed class SingleRetryPolicy() : RetryPolicyBase(1, TimeSpan.FromMilliseconds(1), 1.0, 2.0, TimeSpan.FromMilliseconds(1))
		{
			protected override bool ShouldRetryOn(Exception exception) => exception is RetryableFailureException;
		}

		sealed class CountingRetryPolicy() : RetryPolicyBase(1, TimeSpan.FromMilliseconds(1), 1.0, 2.0, TimeSpan.FromMilliseconds(1))
		{
			public int RetriesSoFar => ExceptionsEncountered.Count;

			protected override bool ShouldRetryOn(Exception exception) => exception is RetryableFailureException;
		}

		sealed class OwnFirstExecutionRetryPolicy() : RetryPolicyBase(1, TimeSpan.FromMilliseconds(1), 1.0, 2.0, TimeSpan.FromMilliseconds(1))
		{
			protected override void OnFirstExecution()
			{
			}

			protected override bool ShouldRetryOn(Exception exception) => exception is RetryableFailureException;
		}

		// Runs policy.Execute on its own thread, on request. The thread is started before the execution under test,
		// so it shares the policy instance (as connections created from one DataOptions do) but not the execution flow.
		sealed class SharedPolicyWorker : IDisposable
		{
			readonly SemaphoreSlim _request = new (0);
			readonly SemaphoreSlim _done    = new (0);
			readonly Task          _worker;
			volatile bool          _stop;

			public SharedPolicyWorker(IRetryPolicy policy, bool async)
			{
				_worker = Task.Factory.StartNew(() =>
				{
					while (true)
					{
						_request.Wait();

						if (_stop)
							return;

						try
						{
							if (async)
								policy
									.ExecuteAsync(_ => Task.FromResult(0))
									.GetAwaiter()
									.GetResult();
							else
								policy.Execute(() => 0);
						}
						finally
						{
							_done.Release();
						}
					}
				}, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
			}

			public void RunOnce()
			{
				_request.Release();
				_done
					.Wait(TimeSpan.FromSeconds(30))
					.ShouldBeTrue();
			}

			public void Dispose()
			{
				_stop = true;
				_request.Release();
				_worker.Wait();
				_request.Dispose();
				_done.Dispose();
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6569")]
		public void SharedRetryPolicyInstance_MaxRetryCount([Values] bool otherExecutionAsync)
		{
			var policy   = new SingleRetryPolicy();
			var attempts = 0;

			using var other = new SharedPolicyWorker(policy, otherExecutionAsync);

			Assert.That(
				() => policy.Execute(() =>
				{
					// another connection starts an execution with the same policy instance during each attempt
					if (++attempts < 6)
						other.RunOnce();

					throw new RetryableFailureException();
				}),
				Throws.TypeOf<RetryableFailureException>());

			// MaxRetryCount = 1: the first attempt plus one retry
			attempts.ShouldBe(2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6569")]
		public async Task SharedRetryPolicyInstance_MaxRetryCountAsync([Values] bool otherExecutionAsync)
		{
			var policy   = new SingleRetryPolicy();
			var attempts = 0;

			using var other = new SharedPolicyWorker(policy, otherExecutionAsync);

			await Assert.ThatAsync(
				() => policy.ExecuteAsync<int>(async _ =>
				{
					await Task.Yield();

					if (++attempts < 6)
						other.RunOnce();

					throw new RetryableFailureException();
				}),
				Throws.TypeOf<RetryableFailureException>());

			attempts.ShouldBe(2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6569")]
		public void SharedRetryPolicyInstance_FlowStartedAfterExecution()
		{
			var policy   = new SingleRetryPolicy();
			var attempts = 0;

			// the worker's flow is started after this execution and inherits its execution context
			policy.Execute(() => 0);

			using var other = new SharedPolicyWorker(policy, false);

			Assert.That(
				() => policy.Execute(() =>
				{
					if (++attempts < 6)
						other.RunOnce();

					throw new RetryableFailureException();
				}),
				Throws.TypeOf<RetryableFailureException>());

			attempts.ShouldBe(2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6569")]
		public async Task SharedRetryPolicyInstance_SameFlowAsync()
		{
			var policy        = new SingleRetryPolicy();
			var attempts      = 0;
			var secondStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			var release       = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

			// both executions are started from this flow, as with Task.WhenAll over two connections
			var failing = policy.ExecuteAsync<int>(async _ =>
			{
				if (++attempts > 1)
				{
					secondStarted.TrySetResult(true);
					await release.Task;
				}

				throw new RetryableFailureException();
			});

			await secondStarted.Task;
			await policy.ExecuteAsync(_ => Task.FromResult(0));

			release.SetResult(true);

			await Assert.ThatAsync(() => failing, Throws.TypeOf<RetryableFailureException>());

			attempts.ShouldBe(2);
		}

		sealed class OwnListRetryPolicy() : RetryPolicyBase(1, TimeSpan.FromMilliseconds(1), 1.0, 2.0, TimeSpan.FromMilliseconds(1))
		{
			protected override List<Exception> ExceptionsEncountered { get; } = new ();

			protected override bool ShouldRetryOn(Exception exception) => exception is RetryableFailureException;
		}

		[Test]
		public void OverriddenExceptionsEncountered_ClearedOnFirstExecution()
		{
			var policy = new OwnListRetryPolicy();

			for (var i = 0; i < 2; i++)
			{
				var attempts = 0;

				Assert.That(
					() => policy.Execute<int>(() =>
					{
						attempts++;
						throw new RetryableFailureException();
					}),
					Throws.TypeOf<RetryableFailureException>());

				attempts.ShouldBe(2);
			}
		}

		// OnFirstExecution overridden without a call to the base method: every execution still counts its own retries
		[Test]
		public async Task OverriddenOnFirstExecution_RetriesCountedPerExecution([Values] bool async)
		{
			var policy = new OwnFirstExecutionRetryPolicy();

			for (var i = 0; i < 2; i++)
			{
				var attempts = 0;

				if (async)
				{
					await Assert.ThatAsync(
						() => policy.ExecuteAsync<int>(async _ =>
						{
							attempts++;
							await Task.Yield();
							throw new RetryableFailureException();
						}),
						Throws.TypeOf<RetryableFailureException>());
				}
				else
				{
					Assert.That(
						() => policy.Execute<int>(() =>
						{
							attempts++;
							throw new RetryableFailureException();
						}),
						Throws.TypeOf<RetryableFailureException>());
				}

				attempts.ShouldBe(2);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1174")]
		public async Task ConcurrentAsyncSelectsWithRetryPolicy([IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllClickHouse)] string context)
		{
			var dbFactory = RetryTestConnection.CreateFactory(context, 1, TimeSpan.FromSeconds(1), LinqToDB.Common.Configuration.RetryPolicy.DefaultRandomFactor, LinqToDB.Common.Configuration.RetryPolicy.DefaultExponentialBase, LinqToDB.Common.Configuration.RetryPolicy.DefaultCoefficient);

			var users = new[]
			{
				new RetryUserRecord { Id = TestData.Guid1, Name = "User1" },
				new RetryUserRecord { Id = TestData.Guid2, Name = "User2" }
			};

			// Ensures that concurrent async queries for multiple db instances are handled correctly
			using (var db = dbFactory())
			using (db.CreateLocalTable(users))
			{
				using var db1 = dbFactory();
				using var db2 = dbFactory();
				var user1Task = db1.Users.FirstAsync();
				var user2Task = db2.Users.FirstAsync();

				await Task.WhenAll(user1Task, user2Task);
				using (Assert.EnterMultipleScope())
				{
					Assert.That(user1Task.Result, Is.Not.Null);
					Assert.That(user2Task.Result, Is.Not.Null);
				}
			}
		}

		public class RetryTestConnection : DataConnection
		{
			public static Func<RetryTestConnection> CreateFactory(string configuration, int retryCount, TimeSpan delay, double randomFactor, double exponentialBase, TimeSpan coefficient)
			{
				return () =>
				{
					var db = new RetryTestConnection(new DataOptions().UseConfiguration(configuration).UseRetryPolicy(new SqlServerRetryPolicy(retryCount, delay, randomFactor, exponentialBase, coefficient, null)));
					return db;
				};
			}
			public ITable<RetryUserRecord> Users => this.GetTable<RetryUserRecord>();

			public RetryTestConnection()
			{
			}

			public RetryTestConnection(DataOptions options)
				: base(options)
			{
			}

			public RetryTestConnection(IDataProvider dataProvider, string connectionString) : base(new DataOptions().UseConnectionString(dataProvider, connectionString))
			{
			}
		}

		public class RetryUserRecord
		{
			[PrimaryKey, NotNull] public Guid Id { get; set; }
			[Column, Nullable] public string? Name { get; set; }
		}
	}
}
