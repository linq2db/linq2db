using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Diagnostics;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.DataProvider.MySql;
using LinqToDB.Interceptors;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Linq;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class QueryBatchTests : TestBase
	{
		// Jet and ACE refuse a FROM-less SELECT holding a subquery ("Query input must contain at least one table or query"),
		// which a batch with a scalar read over a table builds; SelectScalarTests.SubQueryAggregate excludes it likewise.
		const string NoFromlessSubquery = TestProvName.AllNativeAccess;

		// A local seed gives the tests known page ids and a fixed NULL pattern.
		[Table]
		sealed class BatchItem
		{
			[Column, PrimaryKey]  public int     Id      { get; set; }
			[Column]              public int?    Value   { get; set; }
			[Column]              public int     GroupId { get; set; }
			[Column(Length = 10)] public string? Name    { get; set; }

			public static readonly BatchItem[] Seed = Enumerable
				.Range(1, 10)
				.Select(i => new BatchItem
				{
					Id      = i,
					Value   = i % 3 == 0 ? null : i,
					GroupId = i % 4 + 1,
					Name    = "N" + i,
				})
				.ToArray();
		}

		[Table]
		sealed class BatchGroup
		{
			[Column, PrimaryKey] public int Id { get; set; }

			public static readonly BatchGroup[] Seed = Enumerable
				.Range(1, 4)
				.Select(i => new BatchGroup { Id = i })
				.ToArray();
		}

		sealed class CommandTrace
		{
			public int                  Readers;
			public int                  Begins;
			public bool                 AnyAsync;
			public List<string>         Texts      = new();
			public List<string?>        BeginTexts = new();
			public List<TraceOperation> Operations = new();

			public void Reset()
			{
				Readers  = 0;
				Begins   = 0;
				AnyAsync = false;
				Texts.Clear();
				BeginTexts.Clear();
				Operations.Clear();
			}
		}

		// Round trips are counted from the trace, not from a command interceptor: an interceptor disables DbBatch, so it
		// would hide the backend a test is meant to observe.
		static Func<DataOptions, DataOptions> Traced(CommandTrace trace, bool useCombinedCommands = false) => options => options
			.UseCombinedCommands(useCombinedCommands)
			.UseTracing(TraceLevel.Info, ti =>
			{
				if (ti.TraceInfoStep != TraceInfoStep.BeforeExecute)
					return;

				if (ti.Operation is TraceOperation.ExecuteReader or TraceOperation.ExecuteNonQuery or TraceOperation.ExecuteScalar
					or TraceOperation.BeginTransaction or TraceOperation.CommitTransaction or TraceOperation.RollbackTransaction)
				{
					trace.Operations.Add(ti.Operation);
				}

				if (ti.Operation == TraceOperation.ExecuteReader)
				{
					trace.Readers++;
					trace.AnyAsync |= ti.IsAsync;
					trace.Texts.Add(ti.SqlText);
				}
				else if (ti.Operation == TraceOperation.BeginTransaction)
				{
					trace.Begins++;
					trace.BeginTexts.Add(ti.CommandText);
				}
			});

		static int[] Ids(IEnumerable<BatchItem> items)
		{
			return items
				.Select(i => i.Id)
				.ToArray();
		}

		static int[] PageIds(int skip, int take)
		{
			var page = BatchItem.Seed
				.OrderBy(i => i.Id)
				.Skip(skip)
				.Take(take);

			return Ids(page);
		}

		static InvalidOperationException ThrowOfThePartAlone<T>(Expression<Func<T>> part)
		{
			var alone = part.Compile();

			return Shouldly.Should.Throw<InvalidOperationException>(() => alone());
		}

		// Catches only the LINQ exception, so a provider's refusal to translate the batch reaches a declared Throws*.
		static InvalidOperationException ThrowOfTheBatch(Action batch)
		{
			try
			{
				batch();
			}
			catch (InvalidOperationException ex)
			{
				return ex;
			}

			throw new ShouldAssertException("The batch should throw System.InvalidOperationException but did not.");
		}

		// The message of the LINQ exception the batch throws, or null where it throws none, so that a missing throw and a
		// wrong one fail the same assertion.
		static string? MessageOfTheBatch(Action batch)
		{
			try
			{
				batch();
			}
			catch (InvalidOperationException ex)
			{
				return ex.Message;
			}

			return null;
		}

		static string[] GroupedIds(IEnumerable<(int Id, IEnumerable<BatchItem> Items)> groups)
		{
			return groups
				.Select(g => g.Id + ":" + string.Join(",", Ids(g.Items)))
				.ToArray();
		}

		static string[] ExpectedGroupedIds()
		{
			var groups = BatchGroup.Seed
				.Select(g => (g.Id, BatchItem.Seed.Where(i => i.GroupId == g.Id)));

			return GroupedIds(groups);
		}

		// Traced keeps this test out of the SQL baselines: a remote context runs the batch as separate commands, so its
		// baseline differs from the direct one by design and the harness would reject the pair.
		[Test]
		public void ReturnsTheValuesOfEachPart([DataSources(NoFromlessSubquery)] string context)
		{
			using var db    = GetDataContext(context, Traced(new CommandTrace()));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var (total, page) = db.QueryBatch(
				() => items.Count(),
				() => items
					.OrderBy(i => i.Id)
					.Skip(2)
					.Take(3)
					.ToList());

			total.ShouldBe(BatchItem.Seed.Length);
			Ids(page)
				.ShouldBe(PageIds(2, 3));
		}

		// Every provider but Jet / ACE (NoFromlessSubquery), remote included.
		[Test]
		public void SendsOneCommandWhateverTheOption([DataSources(NoFromlessSubquery)] string context, [Values] bool useCombinedCommands)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace, useCombinedCommands));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			trace.Reset();

			var (total, page) = db.QueryBatch(
				() => items.Count(),
				() => items
					.OrderBy(i => i.Id)
					.Skip(2)
					.Take(3)
					.ToList());

			total.ShouldBe(BatchItem.Seed.Length);
			Ids(page)
				.ShouldBe(PageIds(2, 3));
			trace.Readers.ShouldBe(db.UsesCombinedQueryBatch() ? 1 : 2);
		}

		// SQLite renders no Skip without a Take, so the reader skips the rows; the combined command's reader does too.
		[Test]
		public void SkipWithoutTake([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			trace.Reset();

			var (total, rest) = db.QueryBatch(
				() => items.Count(),
				() => items
					.OrderBy(i => i.Id)
					.Skip(2)
					.ToList());

			total.ShouldBe(BatchItem.Seed.Length);
			Ids(rest)
				.ShouldBe(PageIds(2, BatchItem.Seed.Length));
			trace.Readers.ShouldBe(db.UsesCombinedQueryBatch() ? 1 : 2);
		}

		// Every provider but Jet / ACE (NoFromlessSubquery), remote included.
		[Test]
		public void SelectOfTheSameShapeIsUnchanged([DataSources(NoFromlessSubquery)] string context)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			trace.Reset();

			var result = db.Select(() => new
			{
				Total = items.Count(),
				Page  = items
					.OrderBy(i => i.Id)
					.Skip(2)
					.Take(3)
					.ToList(),
			});

			result.Total.ShouldBe(BatchItem.Seed.Length);
			Ids(result.Page)
				.ShouldBe(PageIds(2, 3));
			trace.Readers.ShouldBe(2);
		}

		// The flag lives on the cached query, so the check needs only one provider that combines; SQLite does.
		[Test]
		public void SelectAndQueryBatchDoNotShareACacheEntry([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			int Run(bool batch)
			{
				trace.Reset();

				if (batch)
				{
					db.QueryBatch(() => new
					{
						Total = items.Count(),
						Page  = items
							.OrderBy(i => i.Id)
							.Take(3)
							.ToList(),
					});
				}
				else
				{
					db.Select(() => new
					{
						Total = items.Count(),
						Page  = items
							.OrderBy(i => i.Id)
							.Take(3)
							.ToList(),
					});
				}

				return trace.Readers;
			}

			var select      = Run(batch: false);
			var queryBatch  = Run(batch: true);
			var selectAgain = Run(batch: false);

			select.ShouldBe(2);
			queryBatch.ShouldBe(1);
			selectAgain.ShouldBe(2);
		}

		// A DataContext combines the batch on the connection it holds, as a DataConnection does; one concat and one DbBatch
		// provider show it.
		[Test]
		public void DataContextRunsTheBatchInOneCommand([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlServer)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var trace = new CommandTrace();

			var options = new DataOptions()
				.UseConfiguration(context);

			using var dc = new DataContext(Traced(trace)(options));

			var table = dc
				.GetTable<BatchItem>()
				.TableName(items.TableName);

			trace.Reset();

			var (total, page) = dc.QueryBatch(
				() => table.Count(),
				() => table
					.OrderBy(i => i.Id)
					.Take(3)
					.ToList());

			total.ShouldBe(BatchItem.Seed.Length);
			Ids(page)
				.ShouldBe(PageIds(0, 3));
			trace.Readers.ShouldBe(1);
		}

		// The refusal comes before any command, so SQLite and SQL Server (concat and DbBatch) stand for every provider.
		[Test]
		public async Task PendingHintsAreRefused(
			[IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllSqlServer)] string context,
			[Values] bool oneShot,
			[Values] bool isAsync)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			await BatchRefusesHints(db, items, trace, oneShot, isAsync);
		}

		// A DataContext takes its hints itself and hands them to a connection only when a command runs. The refusal comes
		// before any command, so SQLite stands for every provider.
		[Test]
		public async Task PendingHintsAreRefusedOnADataContext(
			[IncludeDataSources(TestProvName.AllSQLite)] string context,
			[Values] bool oneShot,
			[Values] bool isAsync)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var trace = new CommandTrace();

			var options = new DataOptions()
				.UseConfiguration(context);

			using var dc = new DataContext(Traced(trace)(options));

			var table = dc
				.GetTable<BatchItem>()
				.TableName(items.TableName);

			await BatchRefusesHints(dc, table, trace, oneShot, isAsync);
		}

		static async Task BatchRefusesHints(IDataContext db, IQueryable<BatchItem> items, CommandTrace trace, bool oneShot, bool isAsync)
		{
			const string hint = "-- query batch hint";

			var hints = oneShot ? db.NextQueryHints : db.QueryHints;

			trace.Reset();
			hints.Add(hint);

			Expression<Func<int>>             total = () => items.Count();
			Expression<Func<List<BatchItem>>> page  = () => items
				.OrderBy(i => i.Id)
				.Take(3)
				.ToList();

			var error = isAsync
				? await Shouldly.Should.ThrowAsync<LinqToDBException>(() => db.QueryBatchAsync(total, page))
				: Shouldly.Should.Throw<LinqToDBException>(() => db.QueryBatch(total, page));

			error.Message.ShouldBe(ErrorHelper.Error_QueryHints_In_QueryBatch);
			trace.Readers.ShouldBe(0);
			trace.Begins.ShouldBe(0);
			hints.ShouldBe([hint]);

			hints.Clear();
		}

		public enum TaskPart
		{
			Returned,
			TupleItem,
			Member,
			AsObject,
			ValueTask,
			PerRow,
			Nested,
			Compiled,
			Operator,
			Property,
			Source,
		}

		static ValueTask<int> CountLater(IQueryable<BatchItem> source)
		{
			return new ValueTask<int>(source.Count());
		}

		// A cast that calls a conversion operator, or a property of a user type, creates the task, although each reads like
		// a held value.
		sealed class CountJob(IQueryable<BatchItem> source)
		{
			readonly IQueryable<BatchItem> _source = source;

			public Task<int> Task => _source.CountAsync(CancellationToken.None);

			public static explicit operator Task<int>(CountJob job)
			{
				return job._source.CountAsync(CancellationToken.None);
			}
		}

		// A completion source the part obtains through a call is not held: the call runs while the row is read.
		static TaskCompletionSource<int> CountingSource(IQueryable<BatchItem> source)
		{
			var completion = new TaskCompletionSource<int>();

			completion.SetResult(source.Count());

			return completion;
		}

		// A part that creates a task starts it while the batch row is read: a query of its own, outside the batch, that
		// nothing observes. The refusal comes before any command, so SQLite and SQL Server stand for every provider.
		[Test]
		public async Task TaskPartsAreRefused(
			[IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllSqlServer)] string context,
			[Values] TaskPart part,
			[Values] bool isAsync)
		{
			var compiled = CompiledQuery.Compile((IDataContext dc) => dc.QueryBatch<object>(() => dc
				.GetTable<BatchItem>()
				.ToListAsync(CancellationToken.None)));

			var compiledAsync = CompiledQuery.Compile((IDataContext dc, CancellationToken token) => dc.QueryBatchAsync(() => dc
				.GetTable<BatchItem>()
				.ToListAsync(CancellationToken.None), token));

			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var job = new CountJob(items);

			trace.Reset();

			var error = part switch
			{
				TaskPart.Returned  => await RefusalOf(db, () => items.ToListAsync(CancellationToken.None), isAsync),
				TaskPart.TupleItem => isAsync
					? await Shouldly.Should.ThrowAsync<LinqToDBException>(() => db.QueryBatchAsync(() => items.Count(), () => items.ToListAsync(CancellationToken.None)))
					: Shouldly.Should.Throw<LinqToDBException>(() => db.QueryBatch(() => items.Count(), () => items.ToListAsync(CancellationToken.None))),
				TaskPart.Member    => await RefusalOf(db, () => new { Total = items.Count(), Rows = items.ToListAsync(CancellationToken.None) }, isAsync),
				TaskPart.AsObject  => await RefusalOf<object>(db, () => items.ToListAsync(CancellationToken.None), isAsync),
				TaskPart.ValueTask => await RefusalOf(db, () => CountLater(items), isAsync),
				TaskPart.PerRow    => await RefusalOf(db, () => items
					.Select(i => Task.FromResult(i.Id))
					.ToList(), isAsync),
				TaskPart.Nested    => isAsync
					? await Shouldly.Should.ThrowAsync<LinqToDBException>(() => db.SelectAsync(() => new { Rows = db.QueryBatch<object>(() => items.ToListAsync(CancellationToken.None)) }))
					: Shouldly.Should.Throw<LinqToDBException>(() => db.Select(() => new { Rows = db.QueryBatch<object>(() => items.ToListAsync(CancellationToken.None)) })),
				TaskPart.Compiled  => isAsync
					? await Shouldly.Should.ThrowAsync<LinqToDBException>(() => compiledAsync(db, CancellationToken.None))
					: Shouldly.Should.Throw<LinqToDBException>(() => compiled(db)),
				TaskPart.Operator  => await RefusalOf(db, () => new { Total = items.Count(), Started = ((Task<int>)job).Result }, isAsync),
				TaskPart.Property  => await RefusalOf(db, () => new { Total = items.Count(), Started = job.Task.Result }, isAsync),
				TaskPart.Source    => await RefusalOf(db, () => new { Total = items.Count(), Started = CountingSource(items).Task.Result }, isAsync),
				_                  => throw new InvalidOperationException($"Unexpected part {part}."),
			};

			error.Message.ShouldBe(ErrorHelper.Error_QueryBatch_TaskPart);
			trace.Readers.ShouldBe(0);
			trace.Begins.ShouldBe(0);
		}

		static async Task<LinqToDBException> RefusalOf<T>(IDataContext db, Expression<Func<T>> selector, bool isAsync)
		{
			return isAsync
				? await Shouldly.Should.ThrowAsync<LinqToDBException>(() => db.QueryBatchAsync(selector))
				: Shouldly.Should.Throw<LinqToDBException>(() => db.QueryBatch(selector));
		}

		public enum HeldTask
		{
			CapturedVariable,
			ContextField,
			CompiledContextField,
			StaticField,
			ArrayElement,
			Cast,
			CompiledArgument,
			CompletionSource,
			CompletedTask,
#if !NETFRAMEWORK
			NonGenericCompletionSource,
			CompletedValueTask,
#endif
			Returned,
		}

		static class HeldTasks
		{
			public static readonly Task<int> Five = Task.FromResult(5);
		}

		sealed class TaskFieldConnection : TestDataConnection
		{
			public TaskFieldConnection(string context) : base(context)
			{
			}

			public readonly Task<int> PendingTask = Task.FromResult(5);
		}

		// A task the selector only reads starts nothing, wherever it is held.
		[Test]
		public void HeldTaskIsRead([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] HeldTask held)
		{
			var compiled = CompiledQuery.Compile((IDataContext dc, Task<int> argument) => dc.QueryBatch(() => new
			{
				Total = dc
					.GetTable<BatchItem>()
					.Count(),
				Held  = argument.Result == 5,
			}));

			var compiledField = CompiledQuery.Compile((TaskFieldConnection dc) => dc.QueryBatch(() => new
			{
				Total = dc
					.GetTable<BatchItem>()
					.Count(),
				Held  = dc.PendingTask.Result == 5,
			}));

			using var db    = held is HeldTask.ContextField or HeldTask.CompiledContextField ? new TaskFieldConnection(context) : GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var fields = db as TaskFieldConnection;

			var    task  = Task.FromResult(5);
			var    tasks = new[] { task };
			object boxed = task;

			var source = new TaskCompletionSource<int>();

			source.SetResult(5);

#if !NETFRAMEWORK
			var nonGeneric = new TaskCompletionSource();

			nonGeneric.SetResult();
#endif

			if (held == HeldTask.Returned)
			{
				db.QueryBatch<object>(() => task)
					.ShouldBeSameAs(task);
				return;
			}

			var result = held switch
			{
				HeldTask.CapturedVariable           => db.QueryBatch(() => new { Total = items.Count(), Held = task.Result == 5 }),
				HeldTask.ContextField               => db.QueryBatch(() => new { Total = items.Count(), Held = fields!.PendingTask.Result == 5 }),
				HeldTask.CompiledContextField       => compiledField(fields!),
				HeldTask.StaticField                => db.QueryBatch(() => new { Total = items.Count(), Held = HeldTasks.Five.Result == 5 }),
				HeldTask.ArrayElement               => db.QueryBatch(() => new { Total = items.Count(), Held = tasks[0].Result == 5 }),
				HeldTask.Cast                       => db.QueryBatch(() => new { Total = items.Count(), Held = ((Task<int>)boxed).Result == 5 }),
				HeldTask.CompiledArgument           => compiled(db, task),
				HeldTask.CompletionSource           => db.QueryBatch(() => new { Total = items.Count(), Held = source.Task.Result == 5 }),
				HeldTask.CompletedTask              => db.QueryBatch(() => new { Total = items.Count(), Held = Task.CompletedTask.IsCompleted }),
#if !NETFRAMEWORK
				HeldTask.NonGenericCompletionSource => db.QueryBatch(() => new { Total = items.Count(), Held = nonGeneric.Task.IsCompleted }),
				HeldTask.CompletedValueTask         => db.QueryBatch(() => new { Total = items.Count(), Held = ValueTask.CompletedTask.IsCompleted }),
#endif
				_                                   => throw new InvalidOperationException($"Unexpected task {held}."),
			};

			result.Total.ShouldBe(BatchItem.Seed.Length);
			result.Held.ShouldBeTrue();
		}

		// A batch sends its parts together, so a token cancelled before the call sends none of them: no command and no load
		// transaction. One concat and one DbBatch provider, with a collection (which opens the transaction) and without, and
		// the compiled path, which enters on its own.
		[Test]
		public async Task CancelledTokenSendsNothing(
			[IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllSqlServer)] string context,
			[Values] bool withCollection,
			[Values] bool compiled)
		{
			var scalars = CompiledQuery.Compile((IDataContext db, CancellationToken token) => db.QueryBatchAsync(
				() => db
					.GetTable<BatchItem>()
					.Count(),
				token));

			var withList = CompiledQuery.Compile((IDataContext db, CancellationToken token) => db.QueryBatchAsync(() => new
			{
				Total = db
					.GetTable<BatchItem>()
					.Count(),
				Page  = db.GetTable<BatchItem>()
					.OrderBy(i => i.Id)
					.Take(3)
					.ToList(),
			}, token));

			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var cancelled = new CancellationToken(true);

			trace.Reset();

			var error = (withCollection, compiled) switch
			{
				(false, false) => await Shouldly.Should.ThrowAsync<OperationCanceledException>(() => db.QueryBatchAsync(() => items.Count(), cancelled)),
				(true,  false) => await Shouldly.Should.ThrowAsync<OperationCanceledException>(() => db.QueryBatchAsync(
					() => items.Count(),
					() => items
						.OrderBy(i => i.Id)
						.Take(3)
						.ToList(),
					cancelled)),
				(false, true)  => await Shouldly.Should.ThrowAsync<OperationCanceledException>(() => scalars(db, cancelled)),
				(true,  true)  => await Shouldly.Should.ThrowAsync<OperationCanceledException>(() => withList(db, cancelled)),
			};

			error.CancellationToken.ShouldBe(cancelled);
			trace.Readers.ShouldBe(0);
			trace.Begins.ShouldBe(0);
		}

		// The up-front token check is the batch's own: a query outside a batch still leaves the token to the provider.
		[Test]
		public async Task CancelledTokenOutsideABatchReachesTheProvider([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			trace.Reset();

			await Shouldly.Should.ThrowAsync<OperationCanceledException>(() => items.CountAsync(new CancellationToken(true)));

			trace.Readers.ShouldBe(1);
		}

		public enum Terminal
		{
			Any,
			All,
			Contains,
			Sum,
			Min,
			Max,
			Average,
			LongCount,
			FirstMember,
			FirstEntity,
			FirstOrDefaultEmpty,
			Single,
			SingleOrDefaultEmpty,
			TwoCollections,
			ScalarsOnly,
		}

		// Every provider but Jet / ACE (NoFromlessSubquery), remote included.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_Join_Without_Condition, AlsoWhenParameter = "terminal", AlsoWhenValue = Terminal.SingleOrDefaultEmpty)]
		public void EveryTerminalReadsItsValue([DataSources(NoFromlessSubquery)] string context, [Values] Terminal terminal)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var seed        = BatchItem.Seed;
			var collections = 1;

			List<BatchItem>? rows = null;

			trace.Reset();

			switch (terminal)
			{
				case Terminal.Any:
				{
					var r = db.QueryBatch(() => new
					{
						X    = items.Any(i => i.Value > 5),
						Rows = items
							.OrderBy(i => i.Id)
							.Take(2)
							.ToList(),
					});

					r.X.ShouldBe(seed.Any(i => i.Value > 5));
					rows = r.Rows;
					break;
				}

				case Terminal.All:
				{
					var r = db.QueryBatch(() => new
					{
						X    = items.All(i => i.Id > 0),
						Rows = items
							.OrderBy(i => i.Id)
							.Take(2)
							.ToList(),
					});

					r.X.ShouldBe(seed.All(i => i.Id > 0));
					rows = r.Rows;
					break;
				}

				case Terminal.Contains:
				{
					var r = db.QueryBatch(() => new
					{
						X    = items
							.Select(i => i.Id)
							.Contains(3),
						Rows = items
							.OrderBy(i => i.Id)
							.Take(2)
							.ToList(),
					});

					r.X.ShouldBeTrue();
					rows = r.Rows;
					break;
				}

				case Terminal.Sum:
				{
					var r = db.QueryBatch(() => new
					{
						X    = items.Sum(i => i.Value),
						Rows = items
							.OrderBy(i => i.Id)
							.Take(2)
							.ToList(),
					});

					r.X.ShouldBe(seed.Sum(i => i.Value));
					rows = r.Rows;
					break;
				}

				case Terminal.Min:
				{
					var r = db.QueryBatch(() => new
					{
						X    = items.Min(i => i.Value),
						Rows = items
							.OrderBy(i => i.Id)
							.Take(2)
							.ToList(),
					});

					r.X.ShouldBe(seed.Min(i => i.Value));
					rows = r.Rows;
					break;
				}

				case Terminal.Max:
				{
					var r = db.QueryBatch(() => new
					{
						X    = items.Max(i => i.Value),
						Rows = items
							.OrderBy(i => i.Id)
							.Take(2)
							.ToList(),
					});

					r.X.ShouldBe(seed.Max(i => i.Value));
					rows = r.Rows;
					break;
				}

				case Terminal.Average:
				{
					var r = db.QueryBatch(() => new
					{
						X    = items.Average(i => (double?)i.Value),
						Rows = items
							.OrderBy(i => i.Id)
							.Take(2)
							.ToList(),
					});

					r.X!.Value.ShouldBe(seed.Average(i => (double?)i.Value)!.Value, 1e-9);
					rows = r.Rows;
					break;
				}

				case Terminal.LongCount:
				{
					var r = db.QueryBatch(() => new
					{
						X    = items.LongCount(),
						Rows = items
							.OrderBy(i => i.Id)
							.Take(2)
							.ToList(),
					});

					r.X.ShouldBe(seed.LongLength);
					rows = r.Rows;
					break;
				}

				case Terminal.FirstMember:
				{
					var r = db.QueryBatch(() => new
					{
						X    = items
							.OrderBy(i => i.Id)
							.First()
							.Id,
						Rows = items
							.OrderBy(i => i.Id)
							.Take(2)
							.ToList(),
					});

					r.X.ShouldBe(1);
					rows = r.Rows;
					break;
				}

				case Terminal.FirstEntity:
				{
					var r = db.QueryBatch(() => new
					{
						X    = items
							.OrderBy(i => i.Id)
							.First(),
						Rows = items
							.OrderBy(i => i.Id)
							.Take(2)
							.ToList(),
					});

					r.X.Id.ShouldBe(1);
					rows = r.Rows;
					break;
				}

				case Terminal.FirstOrDefaultEmpty:
				{
					var run = () => db.QueryBatch(() => new
					{
						X    = items
							.Where(i => i.Id > 100)
							.FirstOrDefault(),
						Rows = items
							.OrderBy(i => i.Id)
							.Take(2)
							.ToList(),
					});

					// The same refusal SelectScalarTests.SubQueryTest declares for a FirstOrDefault in db.Select.
					if (context.IsAnyOf(TestProvName.AllSybase))
					{
						run
							.ShouldThrow<LinqToDBException>()
							.Message
							.ShouldContain(ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid);
						return;
					}

					var r = run();

					r.X.ShouldBeNull();
					rows = r.Rows;
					break;
				}

				case Terminal.Single:
				{
					var r = db.QueryBatch(() => new
					{
						X    = items.Single(i => i.Id == 2),
						Rows = items
							.OrderBy(i => i.Id)
							.Take(2)
							.ToList(),
					});

					r.X.Id.ShouldBe(2);
					rows = r.Rows;
					break;
				}

				case Terminal.SingleOrDefaultEmpty:
				{
					var r = db.QueryBatch(() => new
					{
						X    = items.SingleOrDefault(i => i.Id == 200),
						Rows = items
							.OrderBy(i => i.Id)
							.Take(2)
							.ToList(),
					});

					r.X.ShouldBeNull();
					rows = r.Rows;
					break;
				}

				case Terminal.TwoCollections:
				{
					var r = db.QueryBatch(() => new
					{
						A = items
							.Where(i => i.Id < 3)
							.OrderBy(i => i.Id)
							.ToList(),
						B = items
							.Where(i => i.Id > 8)
							.OrderBy(i => i.Id)
							.ToArray(),
					});

					Ids(r.A)
						.ShouldBe(Ids(seed.Where(i => i.Id < 3)));
					Ids(r.B)
						.ShouldBe(Ids(seed.Where(i => i.Id > 8)));
					collections = 2;
					break;
				}

				case Terminal.ScalarsOnly:
				{
					var r = db.QueryBatch(() => new
					{
						A = items.Count(),
						B = items.Max(i => i.Id),
					});

					r.A.ShouldBe(seed.Length);
					r.B.ShouldBe(seed.Max(i => i.Id));
					collections = 0;
					break;
				}
			}

			if (rows != null)
				Ids(rows)
					.ShouldBe(PageIds(0, 2));

			if (!context.IsRemote())
				trace.Readers.ShouldBe(collections == 0 || db.UsesCombinedQueryBatch() ? 1 : 1 + collections);
		}

		// The results the arity tests take a prefix of, so the sync and async overloads read the same expressions.
		sealed class TupleResults(ITable<BatchItem> items)
		{
			public readonly Expression<Func<int>>             Count     = () => items.Count();
			public readonly Expression<Func<string?>>         Name      = () => items
				.Where(i => i.Id == 3)
				.Select(i => i.Name)
				.First();
			public readonly Expression<Func<List<BatchItem>>> Rows      = () => items
				.OrderBy(i => i.Id)
				.Take(2)
				.ToList();
			public readonly Expression<Func<long>>            LongCount = () => items
				.Where(i => i.Id > 5)
				.LongCount();
			public readonly Expression<Func<bool>>            AnyNull   = () => items.Any(i => i.Value == null);
			public readonly Expression<Func<int?>>            Max       = () => items.Max(i => i.Value);
			public readonly Expression<Func<double?>>         Average   = () => items.Average(i => (double?)i.Value);
		}

		// Tuple positions are assembled before translation, so one provider shows them; distinct types make a swap fail.
		[Test]
		public void TupleArity2([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var (count, rows) = db.QueryBatch(
				() => items.Count(),
				() => items
					.OrderBy(i => i.Id)
					.Take(2)
					.ToList());

			count.ShouldBe(10);
			Ids(rows)
				.ShouldBe(PageIds(0, 2));
		}

		// One provider, as for TupleArity2: the positions are assembled before translation.
		[Test]
		public async Task TupleArity3([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var r = new TupleResults(items);

			var (count, name, rows) = isAsync
				? await db.QueryBatchAsync(r.Count, r.Name, r.Rows)
				: db.QueryBatch(r.Count, r.Name, r.Rows);

			count.ShouldBe(10);
			name.ShouldBe("N3");
			Ids(rows)
				.ShouldBe(PageIds(0, 2));
		}

		// One provider, as for TupleArity2: the positions are assembled before translation.
		[Test]
		public async Task TupleArity4([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var r = new TupleResults(items);

			var (count, name, rows, longCount) = isAsync
				? await db.QueryBatchAsync(r.Count, r.Name, r.Rows, r.LongCount)
				: db.QueryBatch(r.Count, r.Name, r.Rows, r.LongCount);

			count.ShouldBe(10);
			name.ShouldBe("N3");
			Ids(rows)
				.ShouldBe(PageIds(0, 2));
			longCount.ShouldBe(5L);
		}

		// One provider, as for TupleArity2: the positions are assembled before translation.
		[Test]
		public async Task TupleArity5([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var r = new TupleResults(items);

			var (count, name, rows, longCount, anyNull) = isAsync
				? await db.QueryBatchAsync(r.Count, r.Name, r.Rows, r.LongCount, r.AnyNull)
				: db.QueryBatch(r.Count, r.Name, r.Rows, r.LongCount, r.AnyNull);

			count.ShouldBe(10);
			name.ShouldBe("N3");
			Ids(rows)
				.ShouldBe(PageIds(0, 2));
			longCount.ShouldBe(5L);
			anyNull.ShouldBeTrue();
		}

		// One provider, as for TupleArity2: the positions are assembled before translation.
		[Test]
		public async Task TupleArity6([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var r = new TupleResults(items);

			var (count, name, rows, longCount, anyNull, max) = isAsync
				? await db.QueryBatchAsync(r.Count, r.Name, r.Rows, r.LongCount, r.AnyNull, r.Max)
				: db.QueryBatch(r.Count, r.Name, r.Rows, r.LongCount, r.AnyNull, r.Max);

			count.ShouldBe(10);
			name.ShouldBe("N3");
			Ids(rows)
				.ShouldBe(PageIds(0, 2));
			longCount.ShouldBe(5L);
			anyNull.ShouldBeTrue();
			max.ShouldBe(10);
		}

		// One provider, as for TupleArity2: the positions are assembled before translation.
		[Test]
		public async Task TupleArity7([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var r = new TupleResults(items);

			var (count, name, rows, longCount, anyNull, max, average) = isAsync
				? await db.QueryBatchAsync(r.Count, r.Name, r.Rows, r.LongCount, r.AnyNull, r.Max, r.Average)
				: db.QueryBatch(r.Count, r.Name, r.Rows, r.LongCount, r.AnyNull, r.Max, r.Average);

			var expectedAverage = BatchItem.Seed.Average(i => (double?)i.Value)!.Value;

			count.ShouldBe(10);
			name.ShouldBe("N3");
			Ids(rows)
				.ShouldBe(PageIds(0, 2));
			longCount.ShouldBe(5L);
			anyNull.ShouldBeTrue();
			max.ShouldBe(10);
			average!.Value.ShouldBe(expectedAverage, 1e-9);
		}

		// Every provider but Jet / ACE (NoFromlessSubquery), remote included.
		[Test]
		public async Task AsyncMatchesSync([DataSources(NoFromlessSubquery)] string context)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			trace.Reset();

			var (total, page) = await db.QueryBatchAsync(
				() => items.Count(),
				() => items
					.OrderBy(i => i.Id)
					.Skip(2)
					.Take(3)
					.ToList());

			total.ShouldBe(BatchItem.Seed.Length);
			Ids(page)
				.ShouldBe(PageIds(2, 3));
			trace.Readers.ShouldBe(db.UsesCombinedQueryBatch() ? 1 : 2);
			trace.AnyAsync.ShouldBeTrue();

			trace.Reset();

			var named = await db.QueryBatchAsync(() => new
			{
				Total = items.Count(),
				Page  = items
					.OrderBy(i => i.Id)
					.Take(3)
					.ToList(),
			});

			named.Total.ShouldBe(BatchItem.Seed.Length);
			Ids(named.Page)
				.ShouldBe(PageIds(0, 3));
			trace.Readers.ShouldBe(db.UsesCombinedQueryBatch() ? 1 : 2);
		}

		// Direct only: a remote context runs the collection as a command of its own, so its SQL baseline would differ from the
		// direct one.
		[Test]
		public void CollectionsAreExplicitLoads([DataSources(false, NoFromlessSubquery)] string context)
		{
			using var db    = GetDataContext(context, o => o.UseImplicitCollectionLoading(ImplicitCollectionLoading.Throw));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var batch = db.QueryBatch(() => new
			{
				Total = items.Count(),
				Page  = items
					.OrderBy(i => i.Id)
					.Take(3)
					.ToList(),
			});

			batch.Total.ShouldBe(BatchItem.Seed.Length);
			Ids(batch.Page)
				.ShouldBe(PageIds(0, 3));

			Action select = () => db.Select(() => new
			{
				Total = items.Count(),
				Page  = items
					.OrderBy(i => i.Id)
					.Take(3)
					.ToList(),
			});

			select
				.ShouldThrow<LinqToDBException>()
				.Message
				.ShouldStartWith("Implicit eager loading is not allowed");
		}

		// Concat (SQLite) and DbBatch (SQL Server) both bind the new value into the one cached query.
		[Test, QueryCacheTest]
		public void ChangedValuesReuseTheCachedQuery([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlServer)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var take = 2;

			(int, List<BatchItem>) Run()
			{
				return db.QueryBatch(
					() => items.Count(),
					() => items
						.OrderBy(i => i.Id)
						.Take(take)
						.ToList());
			}

			var first  = Run();
			var misses = Query<(int, List<BatchItem>)>.CacheMissCount;

			take = 4;

			var second = Run();

			Query<(int, List<BatchItem>)>.CacheMissCount.ShouldBe(misses);
			Ids(first.Item2)
				.ShouldBe(PageIds(0, 2));
			Ids(second.Item2)
				.ShouldBe(PageIds(0, 4));
		}

		// Direct only: a remote context opens no load transaction.
		[Test]
		public void ReadsInOneTransaction([DataSources(false, NoFromlessSubquery)] string context, [Values] bool useTransaction)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, o => Traced(trace)(o)
				.UseEagerLoadingTransaction(useTransaction));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			trace.Reset();

			db.QueryBatch(
				() => items.Count(),
				() => items
					.OrderBy(i => i.Id)
					.Take(3)
					.ToList());

			// The load transaction's begin and commit are operations of their own around the batch's command; a provider
			// without transactions skips them, and so does LinqOptions.UseEagerLoadingTransaction off.
			TraceOperation[] readers = db.UsesCombinedQueryBatch()
				? [TraceOperation.ExecuteReader]
				: [TraceOperation.ExecuteReader, TraceOperation.ExecuteReader];

			trace.Operations.ShouldBe(useTransaction && ((DataConnection)db).DataProvider.TransactionsSupported
				? [TraceOperation.BeginTransaction, .. readers, TraceOperation.CommitTransaction]
				: readers);
		}

		// The load transaction opens at LinqOptions.EagerLoadingIsolationLevel, by default at the provider's level.
		// SQLite and SQL Server: their default levels (Serializable, RepeatableRead) differ from each other and from the
		// override, so the fallback is told apart from a fixed level.
		[Test]
		public void ReadsAtTheConfiguredIsolationLevel(
			[IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllSqlServer)] string context,
			[Values] bool configured)
		{
			var trace = new CommandTrace();

			System.Data.IsolationLevel? level = configured ? System.Data.IsolationLevel.ReadCommitted : null;

			using var db    = GetDataContext(context, o => Traced(trace)(o)
				.UseEagerLoadingIsolationLevel(level));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			db.SqlProviderFlags.DefaultMultiQueryIsolationLevel
				.ShouldNotBe(System.Data.IsolationLevel.ReadCommitted);

			trace.Reset();

			db.QueryBatch(
				() => items.Count(),
				() => items
					.OrderBy(i => i.Id)
					.Take(3)
					.ToList());

			trace.BeginTexts.ShouldBe([$"BeginTransaction({level ?? db.SqlProviderFlags.DefaultMultiQueryIsolationLevel})"]);
		}

		// Whether a TransactionScope suppresses the load transaction is decided before any provider is involved.
		[Test]
		public void NoTransactionInsideTransactionScope([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlServer)] string context)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			trace.Reset();

			using (new TransactionScope())
			{
				var (total, page) = db.QueryBatch(
					() => items.Count(),
					() => items
						.OrderBy(i => i.Id)
						.Take(3)
						.ToList());

				total.ShouldBe(BatchItem.Seed.Length);
				Ids(page)
					.ShouldBe(PageIds(0, 3));
			}

			trace.Begins.ShouldBe(0);
		}

		// Direct only: a remote context opens no load transaction, inside a transaction or not.
		[Test]
		public void NoTransactionInsideAnExplicitOne([DataSources(false, NoFromlessSubquery)] string context)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var connection = (DataConnection)db;

			using var transaction = connection.BeginTransaction();

			trace.Reset();

			db.QueryBatch(
				() => items.Count(),
				() => items
					.OrderBy(i => i.Id)
					.Take(3)
					.ToList());

			trace.Begins.ShouldBe(0);
		}

		// Every provider but Jet / ACE (NoFromlessSubquery), remote included.
		[Test]
		public void ScalarsOnlyIsOneStatementWithoutTransaction([DataSources(NoFromlessSubquery)] string context)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			trace.Reset();

			var (count, max) = db.QueryBatch(
				() => items.Count(),
				() => items.Max(i => i.Id));

			count.ShouldBe(BatchItem.Seed.Length);
			max.ShouldBe(BatchItem.Seed.Max(i => i.Id));
			trace.Readers.ShouldBe(1);
			trace.Begins.ShouldBe(0);
		}

		// Nesting is decided by the builder, so one provider shows it; the enclosing collection gives the gate a load to combine.
		// The table-free body is the one a client-evaluable call would turn into a parameter, so it shows that check.
		[Test]
		public void NestedQueryBatchDoesNotCombineTheEnclosingQuery([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var trace = new CommandTrace();

			using var db     = GetDataContext(context, Traced(trace));
			using var items  = db.CreateLocalTable(BatchItem.Seed);
			using var groups = db.CreateLocalTable(BatchGroup.Seed);

			trace.Reset();

			var withSelect = groups
				.OrderBy(g => g.Id)
				.Select(g => new
				{
					g.Id,
					N     = db.Select(() => items.Count()),
					One   = db.Select(() => 1),
					Items = items
						.Where(i => i.GroupId == g.Id)
						.ToList(),
				})
				.ToList();

			var selectTexts = trace.Texts.ToArray();

			trace.Reset();

			var withBatch = groups
				.OrderBy(g => g.Id)
				.Select(g => new
				{
					g.Id,
					N     = db.QueryBatch(() => items.Count()),
					One   = db.QueryBatch(() => 1),
					Items = items
						.Where(i => i.GroupId == g.Id)
						.ToList(),
				})
				.ToList();

			var selectCounts = withSelect
				.Select(g => g.N + ":" + g.One)
				.ToArray();

			var batchCounts = withBatch
				.Select(g => g.N + ":" + g.One)
				.ToArray();

			batchCounts.ShouldBe(selectCounts);
			trace.Texts.ShouldBe(selectTexts);
			selectTexts.Length.ShouldBe(2);
		}

		// An empty First empties the one row the batch reads, which reports as First on an empty source does; the element
		// path is provider-independent.
		[Test]
		public async Task EmptyFirstThrowsAsFirst([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var plain = Shouldly.Should.Throw<InvalidOperationException>(() => items
				.Where(i => i.Id > 100)
				.First());

			Expression<Func<BatchItem>>       first = () => items
				.Where(i => i.Id > 100)
				.First();
			Expression<Func<List<BatchItem>>> rows  = () => items.ToList();

			var batch = isAsync
				? await Shouldly.Should.ThrowAsync<InvalidOperationException>(() => db.QueryBatchAsync(first, rows))
				: Shouldly.Should.Throw<InvalidOperationException>(() => db.QueryBatch(first, rows));

			batch.Message.ShouldBe(plain.Message);
		}

		// A nested batch is a scalar subquery of the enclosing row, in both forms; the binding is the builder's, so one
		// provider shows it.
		[Test]
		public void NestedQueryBatchReturnsItsValue([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var trace = new CommandTrace();

			using var db     = GetDataContext(context, Traced(trace));
			using var items  = db.CreateLocalTable(BatchItem.Seed);
			using var groups = db.CreateLocalTable(BatchGroup.Seed);

			trace.Reset();

			var result = groups
				.OrderBy(g => g.Id)
				.Select(g => new
				{
					g.Id,
					Single = db.QueryBatch(() => items.Count()),
					Tuple  = db.QueryBatch(
						() => items.Count(i => i.GroupId == g.Id),
						() => items.Max(i => i.Id)),
				})
				.ToList();

			var actual = result
				.Select(r => $"{r.Id}:{r.Single}:{r.Tuple.Item1}:{r.Tuple.Item2}")
				.ToArray();

			var expected = BatchGroup.Seed
				.OrderBy(g => g.Id)
				.Select(g => $"{g.Id}:{BatchItem.Seed.Length}:{BatchItem.Seed.Count(i => i.GroupId == g.Id)}:{BatchItem.Seed.Max(i => i.Id)}")
				.ToArray();

			actual.ShouldBe(expected);
			trace.Readers.ShouldBe(1);
		}

		// A compiled query runs its element through its own path; both forms are compiled once and run.
		[Test]
		public void CompiledQueryBatch([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var single = CompiledQuery.Compile((IDataContext db, int take) => db.QueryBatch(() => new
			{
				Total = db
					.GetTable<BatchItem>()
					.Count(),
				Page  = db.GetTable<BatchItem>()
					.OrderBy(i => i.Id)
					.Take(take)
					.ToList(),
			}));

			var tuple = CompiledQuery.Compile((IDataContext db, int take) => db.QueryBatch(
				() => db
					.GetTable<BatchItem>()
					.Count(),
				() => db.GetTable<BatchItem>()
					.OrderBy(i => i.Id)
					.Take(take)
					.ToList()));

			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var named      = single(db, 2);
			var positional = tuple(db, 3);

			named.Total.ShouldBe(BatchItem.Seed.Length);
			Ids(named.Page)
				.ShouldBe(PageIds(0, 2));
			positional.Item1.ShouldBe(BatchItem.Seed.Length);
			Ids(positional.Item2)
				.ShouldBe(PageIds(0, 3));
		}

		// CompiledQuery replaces the async call with the sync form; only the call into the compiled table stays async.
		[Test]
		public async Task CompiledQueryBatchAsync([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var single = CompiledQuery.Compile((IDataContext db, int take, CancellationToken token) => db.QueryBatchAsync(() => new
			{
				Total = db
					.GetTable<BatchItem>()
					.Count(),
				Page  = db.GetTable<BatchItem>()
					.OrderBy(i => i.Id)
					.Take(take)
					.ToList(),
			}, token));

			var tuple = CompiledQuery.Compile((IDataContext db, int take, CancellationToken token) => db.QueryBatchAsync(
				() => db
					.GetTable<BatchItem>()
					.Count(),
				() => db.GetTable<BatchItem>()
					.OrderBy(i => i.Id)
					.Take(take)
					.ToList(),
				token));

			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var named      = await single(db, 2, default);
			var positional = await tuple(db, 3, default);

			named.Total.ShouldBe(BatchItem.Seed.Length);
			Ids(named.Page)
				.ShouldBe(PageIds(0, 2));
			positional.Item1.ShouldBe(BatchItem.Seed.Length);
			Ids(positional.Item2)
				.ShouldBe(PageIds(0, 3));
		}

		sealed class ProcessingConnection(DataOptions options) : DataConnection(options)
		{
			protected override SqlStatement ProcessQuery(SqlStatement statement, EvaluationContext context)
			{
				return statement;
			}
		}

		sealed class ProcessingContext(DataOptions options) : DataContext(options)
		{
			protected override DataConnection CreateDataConnection(DataOptions options)
			{
				return new ProcessingConnection(options);
			}
		}

		// Where the statements cannot be combined, forcing Default only adds round trips: a configured CteUnion already reads
		// the nested collection in one statement. A ProcessQuery override keeps a connection from combining, on its own and
		// under a DataContext; the providers that cannot combine are covered by NestedCollectionCombinesWhateverTheDefaultStrategy.
		[Test]
		public void ConfiguredStrategyStaysWhereNothingCombines(
			[IncludeDataSources(TestProvName.AllSQLite)] string context,
			[Values] bool dataContext)
		{
			using var db     = GetDataContext(context);
			using var items  = db.CreateLocalTable(BatchItem.Seed);
			using var groups = db.CreateLocalTable(BatchGroup.Seed);

			var trace = new CommandTrace();

			var configuration = new DataOptions()
				.UseConfiguration(context);

			var options = Traced(trace)(configuration)
				.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion);

			using IDataContext target = dataContext ? new ProcessingContext(options) : new ProcessingConnection(options);

			var itemTable  = target.GetTable<BatchItem>();
			var groupTable = target.GetTable<BatchGroup>();

			trace.Reset();

			var selected = target.Select(() => new
			{
				Total = groupTable.Count(),
				Page  = groupTable
					.OrderBy(g => g.Id)
					.Select(g => new
					{
						g.Id,
						Items = itemTable
							.Where(i => i.GroupId == g.Id)
							.OrderBy(i => i.Id)
							.ToList(),
					})
					.ToList(),
			});

			var selectReaders = trace.Readers;

			trace.Reset();

			var (total, page) = target.QueryBatch(
				() => groupTable.Count(),
				() => groupTable
					.OrderBy(g => g.Id)
					.Select(g => new
					{
						g.Id,
						Items = itemTable
							.Where(i => i.GroupId == g.Id)
							.OrderBy(i => i.Id)
							.ToList(),
					})
					.ToList());

			var batchReaders = trace.Readers;

			var selectedIds = GroupedIds(selected.Page.Select(g => (g.Id, (IEnumerable<BatchItem>)g.Items)));
			var batchIds    = GroupedIds(page.Select(g => (g.Id, (IEnumerable<BatchItem>)g.Items)));

			total.ShouldBe(selected.Total);
			batchIds.ShouldBe(selectedIds);
			batchIds.ShouldBe(ExpectedGroupedIds());
			batchReaders.ShouldBe(selectReaders);
		}

		// Where the batch combines, it loads with the Default strategy whatever the configured one, and KeyedQuery shows the
		// override in the command count. Elsewhere the configured strategy stays, so the batch reads what db.Select reads.
		// Every provider but Jet / ACE (NoFromlessSubquery), remote included.
		[Test]
		public void NestedCollectionCombinesWhateverTheDefaultStrategy(
			[DataSources(NoFromlessSubquery)] string context,
			[Values(EagerLoadingStrategy.KeyedQuery, EagerLoadingStrategy.CteUnion)] EagerLoadingStrategy strategy)
		{
			var trace = new CommandTrace();

			using var db = GetDataContext(context, o => Traced(trace)(o)
				.UseDefaultEagerLoadingStrategy(strategy));

			using var items  = db.CreateLocalTable(BatchItem.Seed);
			using var groups = db.CreateLocalTable(BatchGroup.Seed);

			trace.Reset();

			db.Select(() => new
			{
				Total = groups.Count(),
				Page  = groups
					.OrderBy(g => g.Id)
					.Select(g => new
					{
						g.Id,
						Items = items
							.Where(i => i.GroupId == g.Id)
							.OrderBy(i => i.Id)
							.ToList(),
					})
					.ToList(),
			});

			var selectReaders = trace.Readers;

			trace.Reset();

			var (total, page) = db.QueryBatch(
				() => groups.Count(),
				() => groups
					.OrderBy(g => g.Id)
					.Select(g => new
					{
						g.Id,
						Items = items
							.Where(i => i.GroupId == g.Id)
							.OrderBy(i => i.Id)
							.ToList(),
					})
					.ToList());

			var actual = GroupedIds(page.Select(g => (g.Id, (IEnumerable<BatchItem>)g.Items)));

			total.ShouldBe(BatchGroup.Seed.Length);
			actual.ShouldBe(ExpectedGroupedIds());
			trace.Readers.ShouldBe(db.UsesCombinedQueryBatch() ? 1 : selectReaders);
		}

		// The marker yields to the Default strategy only where the batch combines.
		// Every provider but Jet / ACE (NoFromlessSubquery), remote included.
		[Test]
		public void InnerLoadStrategyIsOverridden([DataSources(NoFromlessSubquery)] string context)
		{
			var trace = new CommandTrace();

			using var db     = GetDataContext(context, Traced(trace));
			using var items  = db.CreateLocalTable(BatchItem.Seed);
			using var groups = db.CreateLocalTable(BatchGroup.Seed);

			trace.Reset();

			db.Select(() => new
			{
				Total = groups.Count(),
				Page  = groups
					.WithKeyedLoadStrategy()
					.OrderBy(g => g.Id)
					.Select(g => new
					{
						g.Id,
						Items = items
							.Where(i => i.GroupId == g.Id)
							.OrderBy(i => i.Id)
							.ToList(),
					})
					.ToList(),
			});

			var selectReaders = trace.Readers;

			trace.Reset();

			var (total, page) = db.QueryBatch(
				() => groups.Count(),
				() => groups
					.WithKeyedLoadStrategy()
					.OrderBy(g => g.Id)
					.Select(g => new
					{
						g.Id,
						Items = items
							.Where(i => i.GroupId == g.Id)
							.OrderBy(i => i.Id)
							.ToList(),
					})
					.ToList());

			var actual = GroupedIds(page.Select(g => (g.Id, (IEnumerable<BatchItem>)g.Items)));

			total.ShouldBe(BatchGroup.Seed.Length);
			actual.ShouldBe(ExpectedGroupedIds());
			trace.Readers.ShouldBe(db.UsesCombinedQueryBatch() ? 1 : selectReaders);
		}

		// Npgsql implements DbBatch on every TFM linq2db batches on; SQL Server's sequential-access contexts register an
		// interceptor, which turns DbBatch off, so only the PostgreSQL contexts assert the backend.
		[Test]
		public void DbBatchRunsWithTheOptionOff([IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllPostgreSQL)] string context)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			trace.Reset();

			var (total, page) = db.QueryBatch(
				() => items.Count(),
				() => items
					.OrderBy(i => i.Id)
					.Take(3)
					.ToList());

			total.ShouldBe(BatchItem.Seed.Length);
			Ids(page)
				.ShouldBe(PageIds(0, 3));
			trace.Readers.ShouldBe(1);

#if !NETFRAMEWORK
			if (context.IsAnyOf(TestProvName.AllPostgreSQL))
				trace.Texts[0].ShouldContain("-- Command ");
#endif
		}

		sealed class CountingInterceptor : CommandInterceptor
		{
			public int Count { get; private set; }

			public override DbCommand CommandInitialized(CommandEventData eventData, DbCommand command)
			{
				Count++;
				return command;
			}
		}

		public enum MySqlDataRoute
		{
			ProviderName,
			ProviderInstance,
			UseMySql,
		}

		// A connection string can refuse several statements in one command, and connections share the provider instance,
		// so without the option a batch on MySql.Data runs them one after another on every route, whichever context runs them
		// and whatever the string says.
		[Test]
		public void MySqlDataRunsStatementsOneAfterAnother(
			[IncludeDataSources(TestProvName.AllMySql80)] string context,
			[Values("", ";AllowBatch=true", ";AllowBatch=false")] string option,
			[Values] MySqlDataRoute route,
			[Values] bool dataContext)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var trace            = new CommandTrace();
			var connectionString = GetConnectionString(context) + option;
			var empty            = new DataOptions();

			var configuration = route switch
			{
				MySqlDataRoute.ProviderName     => empty.UseConnectionString(ProviderName.MySql80MySqlData, connectionString),
				MySqlDataRoute.ProviderInstance => empty.UseConnectionString(MySqlTools.GetDataProvider(MySqlVersion.MySql80, MySqlProvider.MySqlData), connectionString),
				_                               => empty.UseMySql(connectionString, MySqlVersion.MySql80, MySqlProvider.MySqlData),
			};

			var options = Traced(trace)(configuration);

			using IDataContext target = dataContext ? new DataContext(options) : new DataConnection(options);

			var table = target
				.GetTable<BatchItem>()
				.TableName(items.TableName);

			trace.Reset();

			var (total, page) = target.QueryBatch(
				() => table.Count(),
				() => table
					.OrderBy(i => i.Id)
					.Take(3)
					.ToList());

			total.ShouldBe(BatchItem.Seed.Length);
			Ids(page)
				.ShouldBe(PageIds(0, 3));
			trace.Readers.ShouldBe(2);
		}

		// With the option MySql.Data combines as 6.6.0 did, a batch included; a connection string that refuses several
		// statements in one command then fails, and the option off is the remedy.
		[Test]
		public void MySqlDataCombinesWithTheOption(
			[IncludeDataSources(TestProvName.AllMySql80)] string context,
			[Values("", ";AllowBatch=false")] string option,
			[Values] bool batch)
		{
			using var db     = GetDataContext(context);
			using var items  = db.CreateLocalTable(BatchItem.Seed);
			using var groups = db.CreateLocalTable(BatchGroup.Seed);

			var trace = new CommandTrace();

			var configuration = new DataOptions()
				.UseMySql(GetConnectionString(context) + option, MySqlVersion.MySql80, MySqlProvider.MySqlData);

			using var target = new DataConnection(Traced(trace, useCombinedCommands: true)(configuration));

			var itemTable = target
				.GetTable<BatchItem>()
				.TableName(items.TableName);

			var groupTable = target
				.GetTable<BatchGroup>()
				.TableName(groups.TableName);

			trace.Reset();

			Expression<Func<int>> load = () => groupTable
				.OrderBy(g => g.Id)
				.Select(g => new
				{
					g.Id,
					Items = itemTable
						.Where(i => i.GroupId == g.Id)
						.ToList(),
				})
				.ToList()
				.Count;

			Func<int> run = batch
				? () => target.QueryBatch(() => itemTable.Count(), load).Item2
				: load.Compile();

			if (option.Length > 0)
			{
				Shouldly.Should.Throw<DbException>(() => run());
				return;
			}

			run()
				.ShouldBe(BatchGroup.Seed.Length);
			trace.Readers.ShouldBe(1);
		}

		[Test]
		public void MySqlDataSupportDependsOnTheConnection(
			[Values(MySqlVersion.MySql57, MySqlVersion.MySql80, MySqlVersion.MariaDB10)] MySqlVersion version,
			[Values(MySqlProvider.MySqlData, MySqlProvider.MySqlConnector)] MySqlProvider provider)
		{
			var flags = MySqlTools
				.GetDataProvider(version, provider)
				.SqlProviderFlags;

			flags.IsMultiStatementBatchSupported.ShouldBeTrue();
			flags.IsMultiStatementBatchConnectionDependent.ShouldBe(provider == MySqlProvider.MySqlData);
		}

		// A remote context runs each statement on a call of its own, on providers that combine on a direct connection. The test
		// builds that remote context itself from the direct configuration.
		[Test]
		[UsesRemoteContext]
		public void RemoteContextRunsStatementsOneAfterAnother(
			[IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllMySqlConnector)] string context)
		{
			var readers = new List<string>();

			using var db = GetServerContainer()
				.CreateContext(
					(_, o) => o.UseConfiguration(context),
					(configuration, _) => new DataConnection(new DataOptions()
						.UseConfiguration(configuration)
						.UseTracing(TraceLevel.Info, info =>
						{
							if (info.TraceInfoStep == TraceInfoStep.BeforeExecute && info.Operation == TraceOperation.ExecuteReader)
								readers.Add(info.SqlText);
						})));

			using var items = db.CreateLocalTable(BatchItem.Seed);

			readers.Clear();

			var (total, page) = db.QueryBatch(
				() => items.Count(),
				() => items
					.OrderBy(i => i.Id)
					.Take(3)
					.ToList());

			total.ShouldBe(BatchItem.Seed.Length);
			Ids(page)
				.ShouldBe(PageIds(0, 3));
			readers.Count.ShouldBe(2);
		}

		// The providers that combine; an interceptor turns DbBatch off, so each sends one concatenated command.
		[Test]
		public void ConcatRunsWithAnInterceptor([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllPostgreSQL, TestProvName.AllMySqlConnector)] string context)
		{
			var trace       = new CommandTrace();
			var interceptor = new CountingInterceptor();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			db.AddInterceptor(interceptor);
			trace.Reset();

			var (total, page) = db.QueryBatch(
				() => items.Count(),
				() => items
					.OrderBy(i => i.Id)
					.Take(3)
					.ToList());

			total.ShouldBe(BatchItem.Seed.Length);
			Ids(page)
				.ShouldBe(PageIds(0, 3));
			trace.Readers.ShouldBe(1);
			interceptor.Count.ShouldBe(1);
			trace.Texts[0].ShouldNotContain("-- Command ");
		}

		public enum EmptyRead
		{
			FirstValue,
			FirstMember,
			SingleValue,
		}

		// A scalar read is a subquery of the batch row, which SQL reads as NULL when it finds nothing. Direct only: a remote
		// context runs the collection as a command of its own, so its SQL baseline would differ from the direct one.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid, AlsoWhenParameter = "read", AlsoWhenValue = EmptyRead.FirstValue)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_Join_Without_Condition, AlsoWhenParameter = "read", AlsoWhenValue = EmptyRead.SingleValue)]
		public void EmptyScalarReadThrowsAsThePartAlone(
			[DataSources(false, NoFromlessSubquery)] string context,
			[Values] EmptyRead read)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			Expression<Func<int>> part = read switch
			{
				EmptyRead.FirstValue  => () => items
					.Where(i => i.Id > 100)
					.Select(i => i.Id)
					.First(),
				EmptyRead.FirstMember => () => items
					.Where(i => i.Id > 100)
					.OrderBy(i => i.Id)
					.First()
					.Id,
				_                     => () => items
					.Where(i => i.Id > 100)
					.Select(i => i.Id)
					.Single(),
			};

			var alone = ThrowOfThePartAlone(part);
			var batch = ThrowOfTheBatch(() => db.QueryBatch(part, () => items.ToList()));

			batch.Message.ShouldBe(alone.Message);
		}

		// Where the batch does not combine, the configured strategy builds it, and both rebuild the reader of the batch row.
		// SQLite only: a ProcessQuery override stands for any connection that does not combine.
		[Test]
		public void EmptyScalarReadThrowsUnderTheConfiguredStrategy(
			[IncludeDataSources(TestProvName.AllSQLite)] string context,
			[Values(EagerLoadingStrategy.CteUnion, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db     = GetDataContext(context);
			using var items  = db.CreateLocalTable(BatchItem.Seed);
			using var groups = db.CreateLocalTable(BatchGroup.Seed);

			var options = new DataOptions()
				.UseConfiguration(context)
				.UseDefaultEagerLoadingStrategy(strategy);

			using var target = new ProcessingConnection(options);

			var itemTable  = target.GetTable<BatchItem>();
			var groupTable = target.GetTable<BatchGroup>();

			Expression<Func<int>> first = () => itemTable
				.Where(i => i.Id > 100)
				.Select(i => i.Id)
				.First();

			var alone = ThrowOfThePartAlone(first);
			var batch = Shouldly.Should.Throw<InvalidOperationException>(() => target.QueryBatch(
				first,
				() => groupTable
					.OrderBy(g => g.Id)
					.Select(g => new
					{
						g.Id,
						Items = itemTable
							.Where(i => i.GroupId == g.Id)
							.ToList(),
					})
					.ToList()));

			batch.Message.ShouldBe(alone.Message);
		}

		// A NULL the value itself can hold does not mean an empty source, so the part reads what it reads alone. Direct only: a
		// remote context runs the collection as a command of its own, so its SQL baseline would differ from the direct one.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		public void NullValueReadsAsThePartAlone([DataSources(false, NoFromlessSubquery)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			Expression<Func<int>> part = () => items
				.Where(i => i.Id == 3)
				.Select(i => i.Value!.Value)
				.First();

			var alone = part
				.Compile()
				.Invoke();

			var (value, _) = db.QueryBatch(part, () => items.ToList());

			value.ShouldBe(alone);
		}

		// A window value is NULL at a partition edge whatever its arguments, so its NULL is not an empty source either. Not
		// every provider has LAG, and those below read it through the same marker as any computed value. SQL Server has it
		// from 2012.
		[Test]
		public void WindowValueReadsAsThePartAlone(
			[IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlServer2012Plus, TestProvName.AllPostgreSQL)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			Expression<Func<int>> part = () => items
				.OrderBy(i => i.Id)
				.Select(i => Sql.Ext.Lag(i.Id, Sql.Nulls.None).Over().OrderBy(i.Id).ToValue())
				.First();

			var alone = part
				.Compile()
				.Invoke();

			var (value, _) = db.QueryBatch(part, () => items.ToList());

			value.ShouldBe(alone);
		}

		// SQLite reads a division by zero as NULL, where the others raise it.
		[Test]
		public void ComputedNullReadsAsThePartAlone([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			Expression<Func<int>> part = () => items
				.Where(i => i.Id == 1)
				.Select(i => i.Id / (i.Id - 1))
				.First();

			var alone = part
				.Compile()
				.Invoke();

			var (value, _) = db.QueryBatch(part, () => items.ToList());

			value.ShouldBe(alone);
		}

		sealed class NullToMinusSevenAttribute : ValueConverterAttribute
		{
			public NullToMinusSevenAttribute()
			{
				ValueConverter = new ValueConverter<int, int?>(v => v, v => v ?? -7, handlesNulls: true);
			}
		}

		[Table]
		sealed class ConvertedItem
		{
			[Column, PrimaryKey]                         public int Id    { get; set; }
			[Column(CanBeNull = true), NullToMinusSeven] public int Value { get; set; }
		}

		// A converter that handles nulls turns the NULL of an empty source into a value, so only the marker shows the empty
		// source. Direct only: a remote context runs the collection as a command of its own, so its SQL baseline would differ
		// from the direct one.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		public void ConverterDoesNotHideAnEmptySource([DataSources(false, NoFromlessSubquery)] string context)
		{
			using var db   = GetDataContext(context);
			using var rows = db.CreateLocalTable(new[] { new ConvertedItem { Id = 1, Value = 1 } });

			Expression<Func<int>> part = () => rows
				.Where(x => x.Value > 100)
				.Select(x => x.Value)
				.First();

			var alone = ThrowOfThePartAlone(part);
			var batch = ThrowOfTheBatch(() => db.QueryBatch(part, () => rows.ToList()));

			batch.Message.ShouldBe(alone.Message);
		}

		static int ClientValue(int id) => id + 1;

		static int ClientSum(int first, int second) => first + second;

		public enum ComputedRead
		{
			ClientColumn,
			Constant,
			ClientConstant,
			Conditional,
		}

		static Expression<Func<int>> ComputedPart(IQueryable<BatchItem> source, ComputedRead read, bool isSingle)
		{
			return (read, isSingle) switch
			{
				(ComputedRead.ClientColumn,   false) => () => source
					.Select(i => ClientValue(i.Id))
					.First(),
				(ComputedRead.ClientColumn,   true ) => () => source
					.Select(i => ClientValue(i.Id))
					.Single(),
				(ComputedRead.Constant,       false) => () => source
					.Select(i => 2)
					.First(),
				(ComputedRead.Constant,       true ) => () => source
					.Select(i => 2)
					.Single(),
				(ComputedRead.ClientConstant, false) => () => source
					.Select(i => ClientSum(1, 1))
					.First(),
				(ComputedRead.ClientConstant, true ) => () => source
					.Select(i => ClientSum(1, 1))
					.Single(),
				(ComputedRead.Conditional,    false) => () => source
					.Select(i => i.Id > 0 ? ClientValue(i.Id) : ClientValue(i.GroupId))
					.First(),
				_                                    => () => source
					.Select(i => i.Id > 0 ? ClientValue(i.Id) : ClientValue(i.GroupId))
					.Single(),
			};
		}

		// A value that is no column of the row shows no more of the row than a NULL does. Direct only: a remote context runs
		// the collection as a command of its own, so its SQL baseline would differ from the direct one.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid, AlsoWhenParameter = "isSingle", AlsoWhenValue = false)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_Join_Without_Condition, AlsoWhenParameter = "isSingle", AlsoWhenValue = true)]
		public void ComputedValueOverAnEmptySourceThrowsAsThePartAlone(
			[DataSources(false, NoFromlessSubquery)] string context,
			[Values] ComputedRead read,
			[Values] bool isSingle)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var part = ComputedPart(items.Where(i => i.Id > 100), read, isSingle);

			var alone = ThrowOfThePartAlone(part);
			var batch = ThrowOfTheBatch(() => db.QueryBatch(part, () => items.ToList()));

			batch.Message.ShouldBe(alone.Message);
		}

		// Direct only: a remote context runs the collection as a command of its own, so its SQL baseline would differ from the
		// direct one.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid, AlsoWhenParameter = "isSingle", AlsoWhenValue = false)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_Join_Without_Condition, AlsoWhenParameter = "isSingle", AlsoWhenValue = true)]
		public void ComputedValueOfARowReadsAsThePartAlone(
			[DataSources(false, NoFromlessSubquery)] string context,
			[Values] ComputedRead read,
			[Values] bool isSingle)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var part = ComputedPart(items.Where(i => i.Id == 1), read, isSingle);

			var (value, _) = db.QueryBatch(part, () => items.ToList());

			value.ShouldBe(part.Compile()());
		}

		// Direct only: a remote context runs the collection as a command of its own, so its SQL baseline would differ from the
		// direct one.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid, AlsoWhenParameter = "isSingle", AlsoWhenValue = false)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_Join_Without_Condition, AlsoWhenParameter = "isSingle", AlsoWhenValue = true)]
		public void NullableReadOverAnEmptySourceThrowsAsThePartAlone(
			[DataSources(false, NoFromlessSubquery)] string context,
			[Values] bool isSingle)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			if (isSingle)
			{
				Expression<Func<string?>> name = () => items
					.Where(i => i.Id > 100)
					.Select(i => i.Name)
					.Single();

				var aloneName = ThrowOfThePartAlone(name);
				var batchName = ThrowOfTheBatch(() => db.QueryBatch(name, () => items.ToList()));

				batchName.Message.ShouldBe(aloneName.Message);
			}
			else
			{
				Expression<Func<int?>> value = () => items
					.Where(i => i.Id > 100)
					.Select(i => i.Value)
					.First();

				var aloneValue = ThrowOfThePartAlone(value);
				var batchValue = ThrowOfTheBatch(() => db.QueryBatch(value, () => items.ToList()));

				batchValue.Message.ShouldBe(aloneValue.Message);
			}
		}

		// Direct only: a remote context runs the collection as a command of its own, so its SQL baseline would differ from the
		// direct one.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		public void NullInARowReadsNull([DataSources(false, NoFromlessSubquery)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			Expression<Func<int?>> part = () => items
				.Where(i => i.Id == 3)
				.Select(i => i.Value)
				.First();

			var (value, _) = db.QueryBatch(part, () => items.ToList());

			value.ShouldBeNull();
		}

		// The marker joins the rows to the batch row, which is read with Single. Direct only: a remote context runs the
		// collection as a command of its own, so its SQL baseline would differ from the direct one.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_Join_Without_Condition)]
		public void TwoRowNullableSingleThrowsAsThePartAlone([DataSources(false, NoFromlessSubquery)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			Expression<Func<int?>> part = () => items
				.Select(i => i.Value)
				.Single();

			ThrowOfThePartAlone(part);

			ThrowOfTheBatch(() => db.QueryBatch(part, () => items.ToList()));
		}

		// A scalar subquery would leave the second row to the server: an error of its own, or on SQLite the first row. Direct
		// only: a remote context runs the collection as a command of its own, so its SQL baseline would differ from the direct one.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_Join_Without_Condition)]
		public void TwoRowNotNullSingleThrowsAsThePartAlone([DataSources(false, NoFromlessSubquery)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			Expression<Func<int>> part = () => items
				.Select(i => i.Id)
				.Single();

			ThrowOfThePartAlone(part);

			ThrowOfTheBatch(() => db.QueryBatch(part, () => items.ToList()));
		}

		// Direct only: a remote context runs the collection as a command of its own, so its SQL baseline would differ from the
		// direct one.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[ActiveIssue(6289, Configuration = TestProvName.AllYdb, ErrorTypeName = "Ydb.Sdk.Ado.YdbException", ErrorMessage = "YdbDataReader was closed during transaction execution")]
		public void NestedNullableReadKeepsEveryRow([DataSources(false, NoFromlessSubquery)] string context)
		{
			using var db     = GetDataContext(context);
			using var items  = db.CreateLocalTable(BatchItem.Seed);
			using var groups = db.CreateLocalTable(BatchGroup.Seed);

			var (rows, _) = db.QueryBatch(
				() => groups
					.OrderBy(g => g.Id)
					.Select(g => new
					{
						g.Id,
						First = items
							.Where(i => i.GroupId == g.Id)
							.OrderBy(i => i.Id)
							.Select(i => i.Value)
							.First(),
					})
					.ToList(),
				() => items.Count());

			var values = rows
				.Select(r => r.First)
				.ToArray();

			values.ShouldBe(new int?[] { 4, 1, 2, null });

			ThrowOfTheBatch(() => db.QueryBatch(
				() => groups
					.OrderBy(g => g.Id)
					.Select(g => new
					{
						g.Id,
						First = items
							.Where(i => i.GroupId == g.Id && i.Id > 8)
							.OrderBy(i => i.Id)
							.Select(i => i.Value)
							.First(),
					})
					.ToList(),
				() => items.Count()));
		}

		// Only a read that cannot show its row pays for a marker: a First of a NOT NULL column stays a plain scalar subquery. The
		// three providers read a marker by a join, by APPLY and by LATERAL.
		[Test]
		public void NotNullColumnStaysAScalarSubquery(
			[IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllPostgreSQL)] string context)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			trace.Reset();

			var (first, count) = db.QueryBatch(
				() => items
					.Where(i => i.Id > 1)
					.OrderBy(i => i.Id)
					.Select(i => i.Id)
					.First(),
				() => items.Count());

			first.ShouldBe(2);
			count.ShouldBe(10);

			trace.Texts
				.ShouldHaveSingleItem()
				.ShouldNotContain("JOIN");
		}

		// The check stays out of set-operation branches. Direct only: a remote context runs the collection as a command of its
		// own, so its SQL baseline would differ from the direct one.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void SetOperationBranchReadsItsValue([DataSources(false, NoFromlessSubquery)] string context)
		{
			using var db     = GetDataContext(context);
			using var items  = db.CreateLocalTable(BatchItem.Seed);
			using var groups = db.CreateLocalTable(BatchGroup.Seed);

			var (rows, _) = db.QueryBatch(
				() => groups
					.Where(g => g.Id == 1)
					.Select(g => new
					{
						g.Id,
						V = items
							.Where(i => i.GroupId == g.Id)
							.OrderBy(i => i.Id)
							.Select(i => i.Value)
							.First(),
					})
					.Concat(groups
						.Where(g => g.Id == 2)
						.Select(g => new
						{
							g.Id,
							V = items
								.Where(i => i.GroupId == g.Id)
								.OrderBy(i => i.Id)
								.Select(i => i.Value)
								.First(),
						}))
					.ToList(),
				() => items.Count());

			var values = rows
				.OrderBy(r => r.Id)
				.Select(r => r.V)
				.ToArray();

			values.ShouldBe(new int?[] { 4, 1 });
		}

		// Where the batch does not combine, KeyedQuery rebuilds the reader of the batch row, the marker included.
		[Test]
		public void MarkerSurvivesKeyedQuery([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			NullableReadUnderTheConfiguredStrategy(context, EagerLoadingStrategy.KeyedQuery);
		}

		// Where the batch does not combine, CteUnion rebuilds the batch row from its carrier slots, the marker included.
		[Test]
		public void MarkerSurvivesCteUnion([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			NullableReadUnderTheConfiguredStrategy(context, EagerLoadingStrategy.CteUnion);
		}

		void NullableReadUnderTheConfiguredStrategy(string context, EagerLoadingStrategy strategy)
		{
			using var db     = GetDataContext(context);
			using var items  = db.CreateLocalTable(BatchItem.Seed);
			using var groups = db.CreateLocalTable(BatchGroup.Seed);

			var options = new DataOptions()
				.UseConfiguration(context)
				.UseDefaultEagerLoadingStrategy(strategy);

			using var target = new ProcessingConnection(options);

			var itemTable  = target.GetTable<BatchItem>();
			var groupTable = target.GetTable<BatchGroup>();

			Expression<Func<int?>> empty = () => itemTable
				.Where(i => i.Id > 100)
				.Select(i => i.Value)
				.First();

			Expression<Func<int?>> present = () => itemTable
				.Where(i => i.Id == 3)
				.Select(i => i.Value)
				.First();

			Shouldly.Should.Throw<InvalidOperationException>(() => target.QueryBatch(
				empty,
				() => groupTable
					.OrderBy(g => g.Id)
					.Select(g => new
					{
						g.Id,
						Items = itemTable
							.Where(i => i.GroupId == g.Id)
							.ToList(),
					})
					.ToList()));

			var (value, rows) = target.QueryBatch(
				present,
				() => groupTable
					.OrderBy(g => g.Id)
					.Select(g => new
					{
						g.Id,
						Items = itemTable
							.Where(i => i.GroupId == g.Id)
							.ToList(),
					})
					.ToList());

			value.ShouldBeNull();
			rows.Count.ShouldBe(4);
		}

		public enum FromlessShape
		{
			BatchCountAndPage,
			SelectCount,
			SelectFirstOrDefault,
			SelectFirstOrDefaultEntity,
			SelectInWhere,
			ExplicitBatchCount,
		}

		// The shape the other tests keep off Access: it refuses a subquery in a SELECT without FROM, here and in db.Select,
		// before any command, where the driver failed at execution.
		[Test]
		public void FromlessSubqueryIsRefused(
			[IncludeDataSources(TestProvName.AllNativeAccess)] string context,
			[Values] FromlessShape shape)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			trace.Reset();

			Func<object?> run = shape switch
			{
				FromlessShape.BatchCountAndPage          => () => db.QueryBatch(
					() => items.Count(),
					() => items
						.OrderBy(i => i.Id)
						.Take(3)
						.ToList()),
				FromlessShape.SelectCount                => () => db.Select(() => new
				{
					Total = items.Count(),
				}),
				FromlessShape.SelectFirstOrDefault       => () => db.Select(() => items
					.Select(i => i.Id)
					.FirstOrDefault()),
				FromlessShape.SelectFirstOrDefaultEntity => () => db.Select(() => items
					.OrderBy(i => i.Id)
					.FirstOrDefault()),
				FromlessShape.SelectInWhere              => () => items
					.Where(i => i.Id == db.Select(() => items.Max(x => x.Id)))
					.Count(),
				FromlessShape.ExplicitBatchCount         => () =>
				{
					var batch = db.CreateQueryBatch();
					var total = batch.AddRequest(() => items.Count());

					batch.Execute();

					return total.Value;
				},
				_                                        => throw new InvalidOperationException($"Unexpected shape {shape}."),
			};

			var error = Shouldly.Should.Throw<LinqToDBException>(() => run());

			error.Message.ShouldContain(ErrorHelper.Error_Subquery_in_Fromless_Select);
			trace.Readers.ShouldBe(0);
		}

		public enum ConfiguredNestedRead
		{
			NullableValue,
			NullableMember,
			Entity,
		}

		// Where the batch does not combine, the configured strategy reads a nested First too, and an empty one throws what
		// First throws. SQLite only: the strategy and the check are chosen when the batch is built, before any provider code.
		[Test]
		public void NestedEmptyReadThrowsUnderKeyedQuery(
			[IncludeDataSources(TestProvName.AllSQLite)] string context,
			[Values] ConfiguredNestedRead read)
		{
			NestedEmptyReadUnderTheConfiguredStrategy(context, EagerLoadingStrategy.KeyedQuery, read);
		}

		// CteUnion builds a collection's rows as a set-operation branch, which leaves the check out; the entity read then fails
		// as in #6252. SQLite only, as above.
		[ActiveIssue(6497, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}Sequence contains no elements{1}but")]
		[Test]
		public void NestedEmptyReadThrowsUnderCteUnion(
			[IncludeDataSources(TestProvName.AllSQLite)] string context,
			[Values] ConfiguredNestedRead read)
		{
			NestedEmptyReadUnderTheConfiguredStrategy(context, EagerLoadingStrategy.CteUnion, read);
		}

		void NestedEmptyReadUnderTheConfiguredStrategy(string context, EagerLoadingStrategy strategy, ConfiguredNestedRead read)
		{
			using var db     = GetDataContext(context);
			using var items  = db.CreateLocalTable(BatchItem.Seed);
			using var groups = db.CreateLocalTable(BatchGroup.Seed);

			var options = new DataOptions()
				.UseConfiguration(context)
				.UseDefaultEagerLoadingStrategy(strategy);

			using var target = new ProcessingConnection(options);

			var itemTable  = target.GetTable<BatchItem>();
			var groupTable = target.GetTable<BatchGroup>();

			var empty = Shouldly.Should.Throw<InvalidOperationException>(() => Array
				.Empty<int>()
				.First());

			var batch = read switch
			{
				ConfiguredNestedRead.NullableValue  => MessageOfTheBatch(() => target.QueryBatch(
					() => itemTable.Count(),
					() => groupTable
						.OrderBy(g => g.Id)
						.Select(g => itemTable
							.Where(i => i.GroupId == g.Id && i.Id > 8)
							.Select(i => i.Value)
							.First())
						.ToList())),
				ConfiguredNestedRead.NullableMember => MessageOfTheBatch(() => target.QueryBatch(
					() => itemTable.Count(),
					() => groupTable
						.OrderBy(g => g.Id)
						.Select(g => itemTable
							.Where(i => i.GroupId == g.Id && i.Id > 8)
							.First()
							.Value)
						.ToList())),
				ConfiguredNestedRead.Entity         => MessageOfTheBatch(() => target.QueryBatch(
					() => itemTable.Count(),
					() => groupTable
						.OrderBy(g => g.Id)
						.Select(g => new
						{
							g.Id,
							Item = itemTable
								.Where(i => i.GroupId == g.Id && i.Id > 8)
								.First(),
						})
						.ToList())),
				_                                   => throw new InvalidOperationException($"Unexpected read {read}."),
			};

			batch.ShouldBe(empty.Message);
		}

		// A compiled batch combines as the batch does, so a configured strategy costs it no extra command. Three providers that
		// combine stand for the rest: the compiled path is chosen before any provider code.
		[Test]
		public async Task CompiledQueryBatchCombines(
			[IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllPostgreSQL)] string context,
			[Values(EagerLoadingStrategy.KeyedQuery, EagerLoadingStrategy.CteUnion)] EagerLoadingStrategy strategy,
			[Values] bool isAsync)
		{
			var compiled = CompiledQuery.Compile((IDataContext dc) => dc.QueryBatch(() => new
			{
				Total = dc
					.GetTable<BatchGroup>()
					.Count(),
				Page  = dc.GetTable<BatchGroup>()
					.OrderBy(g => g.Id)
					.Select(g => new
					{
						g.Id,
						Items = dc.GetTable<BatchItem>()
							.Where(i => i.GroupId == g.Id)
							.OrderBy(i => i.Id)
							.Select(i => i.Id)
							.ToList(),
					})
					.ToList(),
			}));

			var compiledAsync = CompiledQuery.Compile((IDataContext dc, CancellationToken token) => dc.QueryBatchAsync(() => new
			{
				Total = dc
					.GetTable<BatchGroup>()
					.Count(),
				Page  = dc.GetTable<BatchGroup>()
					.OrderBy(g => g.Id)
					.Select(g => new
					{
						g.Id,
						Items = dc.GetTable<BatchItem>()
							.Where(i => i.GroupId == g.Id)
							.OrderBy(i => i.Id)
							.Select(i => i.Id)
							.ToList(),
					})
					.ToList(),
			}, token));

			var trace = new CommandTrace();

			using var db     = GetDataContext(context, o => Traced(trace)(o)
				.UseDefaultEagerLoadingStrategy(strategy));
			using var items  = db.CreateLocalTable(BatchItem.Seed);
			using var groups = db.CreateLocalTable(BatchGroup.Seed);

			trace.Reset();

			var result = isAsync
				? await compiledAsync(db, CancellationToken.None)
				: compiled(db);

			static string Row(int id, IEnumerable<int> ids) => $"{id}:{string.Join(",", ids)}";

			var actual = result.Page
				.Select(g => Row(g.Id, g.Items))
				.ToArray();

			var expected = BatchGroup.Seed
				.OrderBy(g => g.Id)
				.Select(g => Row(g.Id, BatchItem.Seed
					.Where(i => i.GroupId == g.Id)
					.OrderBy(i => i.Id)
					.Select(i => i.Id)))
				.ToArray();

			result.Total.ShouldBe(BatchGroup.Seed.Length);
			actual.ShouldBe(expected);
			trace.Readers.ShouldBe(1);
		}

		// A compiled batch loads its collections before it reads the row, so the refusal must come first there too. The
		// refusal comes before any command, so SQLite stands for every provider.
		[Test]
		public async Task CompiledQueryBatchRefusesPendingHints(
			[IncludeDataSources(TestProvName.AllSQLite)] string context,
			[Values] bool oneShot,
			[Values] bool isAsync)
		{
			const string hint = "-- query batch hint";

			var batch = CompiledQuery.Compile((IDataContext db) => db.QueryBatch(
				() => db
					.GetTable<BatchItem>()
					.Count(),
				() => db.GetTable<BatchItem>()
					.OrderBy(i => i.Id)
					.ToList()));

			var batchAsync = CompiledQuery.Compile((IDataContext db) => db.QueryBatchAsync(
				() => db
					.GetTable<BatchItem>()
					.Count(),
				() => db.GetTable<BatchItem>()
					.OrderBy(i => i.Id)
					.ToList(),
				default));

			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var hints = oneShot ? db.NextQueryHints : db.QueryHints;

			trace.Reset();
			hints.Add(hint);

			var error = isAsync
				? await Shouldly.Should.ThrowAsync<LinqToDBException>(() => batchAsync(db))
				: Shouldly.Should.Throw<LinqToDBException>(() => batch(db));

			error.Message.ShouldBe(ErrorHelper.Error_QueryHints_In_QueryBatch);

			trace.Readers.ShouldBe(0);
			trace.Begins.ShouldBe(0);
			hints.ShouldBe([hint]);

			hints.Clear();
		}

		static Expression<Func<List<int>>> NestedFirsts(IQueryable<BatchGroup> groups, IQueryable<BatchItem> items)
		{
			return () => groups
				.OrderBy(g => g.Id)
				.Select(g => items
					.Where(i => i.GroupId == g.Id && i.Id > 8)
					.Select(i => i.Id)
					.First())
				.ToList();
		}

		// The same query outside a batch does not throw: it reads the empty source as the default value, or drops the row.
		// Every provider but Jet / ACE (NoFromlessSubquery), remote included.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void NestedEmptyReadOutsideABatchDoesNotThrow([DataSources(NoFromlessSubquery)] string context)
		{
			using var db     = GetDataContext(context);
			using var items  = db.CreateLocalTable(BatchItem.Seed);
			using var groups = db.CreateLocalTable(BatchGroup.Seed);

			var outside = NestedFirsts(groups, items)
				.Compile()
				.Invoke();

			// Where the First is no scalar subquery it is an inner join - CROSS APPLY on SQL CE, a ROW_NUMBER join or
			// INNER JOIN LATERAL elsewhere - which drops the row.
			int[] expected = context.IsAnyOf(
				ProviderName.SqlCe,
				TestProvName.AllClickHouse,
				TestProvName.AllInformix,
				TestProvName.AllOracle11,
				TestProvName.AllSapHana,
				TestProvName.AllYdb)
				? [9, 10]
				: [0, 9, 10, 0];

			outside.ShouldBe(expected);
		}

		// SQLite only: the reporter measured the issue on SQLite.MS and on no other provider.
		[ActiveIssue(6252, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Nullable object must have a value.",
			Details = "A FirstOrDefault without a row beside a CteUnion collection throws; measured on SQLite.MS and SQLite.Classic, direct and remote")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6252")]
		public void ScalarFirstOrDefaultWithoutRowBesideCteUnionCollectionReadsDefault(
			[IncludeDataSources(true, TestProvName.AllSQLiteBase)] string context)
		{
			ScalarFirstOrDefaultWithoutRowBesideCollection(context, EagerLoadingStrategy.CteUnion);
		}

		// The control of the test above: the strategies that the issue reports as right.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6252")]
		public void ScalarFirstOrDefaultWithoutRowBesideCollectionReadsDefault(
			[IncludeDataSources(true, TestProvName.AllSQLite)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			ScalarFirstOrDefaultWithoutRowBesideCollection(context, strategy);
		}

		void ScalarFirstOrDefaultWithoutRowBesideCollection(string context, EagerLoadingStrategy strategy)
		{
			using var db     = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var items  = db.CreateLocalTable(BatchItem.Seed);
			using var groups = db.CreateLocalTable(BatchGroup.Seed);

			var rows = groups
				.OrderBy(g => g.Id)
				.Select(g => new
				{
					g.Id,
					First = items
						.Where(i => i.GroupId == g.Id && i.Id > 8)
						.Select(i => i.Id)
						.FirstOrDefault(),
					Items = items
						.Where(i => i.GroupId == g.Id)
						.ToList(),
				})
				.ToList();

			rows
				.Select(r => FormattableString.Invariant($"{r.Id}:{r.First}:{string.Join(",", r.Items.Select(i => i.Id).OrderBy(i => i))}"))
				.ShouldBe(new[] { "1:0:4,8", "2:9:1,5,9", "3:10:2,6,10", "4:0:3,7" });
		}

		// SQLite only, as above.
		[ActiveIssue(6252, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Nullable object must have a value.",
			Details = "A First without a row beside a CteUnion collection throws; measured on SQLite.MS and SQLite.Classic, direct and remote")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6252")]
		public void ScalarFirstWithoutRowBesideCteUnionCollectionReadsDefault(
			[IncludeDataSources(true, TestProvName.AllSQLiteBase)] string context)
		{
			ScalarFirstWithoutRowBesideCollection(context, EagerLoadingStrategy.CteUnion);
		}

		// The control of the test above, with the KeyedQuery strategy.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6252")]
		public void ScalarFirstWithoutRowBesideCollectionReadsDefault(
			[IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			ScalarFirstWithoutRowBesideCollection(context, EagerLoadingStrategy.KeyedQuery);
		}

		void ScalarFirstWithoutRowBesideCollection(string context, EagerLoadingStrategy strategy)
		{
			using var db     = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var items  = db.CreateLocalTable(BatchItem.Seed);
			using var groups = db.CreateLocalTable(BatchGroup.Seed);

			var rows = groups
				.OrderBy(g => g.Id)
				.Select(g => new
				{
					g.Id,
					First = items
						.Where(i => i.GroupId == g.Id && i.Id > 8)
						.Select(i => i.Id)
						.First(),
					Items = items
						.Where(i => i.GroupId == g.Id)
						.ToList(),
				})
				.ToList();

			rows
				.Select(r => FormattableString.Invariant($"{r.Id}:{r.First}:{string.Join(",", r.Items.Select(i => i.Id).OrderBy(i => i))}"))
				.ShouldBe(new[] { "1:0:4,8", "2:9:1,5,9", "3:10:2,6,10", "4:0:3,7" });
		}

		// SQLite only, as above.
		[ActiveIssue(6252, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Nullable object must have a value.",
			Details = "A First without a row beside a CteUnion collection in a db.Select throws; measured on SQLite.MS and SQLite.Classic, direct and remote")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6252")]
		public void ScalarFirstWithoutRowBesideCteUnionCollectionInSelectReadsDefault(
			[IncludeDataSources(true, TestProvName.AllSQLiteBase)] string context)
		{
			ScalarFirstWithoutRowBesideCollectionInSelect(context, EagerLoadingStrategy.CteUnion);
		}

		// The control of the test above, as for the table projection.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6252")]
		public void ScalarFirstWithoutRowBesideCollectionInSelectReadsDefault(
			[IncludeDataSources(true, TestProvName.AllSQLite)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			ScalarFirstWithoutRowBesideCollectionInSelect(context, strategy);
		}

		void ScalarFirstWithoutRowBesideCollectionInSelect(string context, EagerLoadingStrategy strategy)
		{
			using var db    = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var result = db.Select(() => new
			{
				First = items
					.Where(i => i.Id > 100)
					.Select(i => i.Id)
					.First(),
				Rows = items
					.Where(i => i.GroupId == 1)
					.ToList(),
			});

			result.First.ShouldBe(0);

			result
				.Rows
				.Select(i => i.Id)
				.OrderBy(i => i)
				.ShouldBe(new[] { 4, 8 });
		}

		public enum NestedRead
		{
			ScalarFirst,
			EntityFirst,
			EntitySingle,
		}

		// A batch is new API, so a First or Single nested in one of its parts follows LINQ too, for a value and for an entity.
		// Sybase refuses the outer join a nested First needs; a nested Single translates there and throws as elsewhere. Direct
		// only: a remote context runs the collection as a command of its own, so its SQL baseline would differ from the direct one.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins, AlsoWhenParameter = "read", AlsoWhenValue = NestedRead.ScalarFirst)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins, AlsoWhenParameter = "read", AlsoWhenValue = NestedRead.EntityFirst)]
		[ActiveIssue(6289, Configuration = TestProvName.AllYdb, ErrorTypeName = "Ydb.Sdk.Ado.YdbException", ErrorMessage = "YdbDataReader was closed during transaction execution")]
		public void NestedEmptyReadThrowsInsideTheBatch(
			[DataSources(false, NoFromlessSubquery)] string context,
			[Values] NestedRead read)
		{
			using var db     = GetDataContext(context);
			using var items  = db.CreateLocalTable(BatchItem.Seed);
			using var groups = db.CreateLocalTable(BatchGroup.Seed);

			var empty = Shouldly.Should.Throw<InvalidOperationException>(() => Array
				.Empty<int>()
				.First());

			var batch = read switch
			{
				NestedRead.ScalarFirst  => ThrowOfTheBatch(() => db.QueryBatch(() => items.Count(), NestedFirsts(groups, items))),
				NestedRead.EntityFirst  => ThrowOfTheBatch(() => db.QueryBatch(() => items.Count(), () => groups
					.OrderBy(g => g.Id)
					.Select(g => new
					{
						g.Id,
						Item = items
							.Where(i => i.GroupId == g.Id && i.Id > 8)
							.First(),
					})
					.ToList())),
				NestedRead.EntitySingle => ThrowOfTheBatch(() => db.QueryBatch(() => items.Count(), () => groups
					.OrderBy(g => g.Id)
					.Select(g => new
					{
						g.Id,
						Item = items
							.Where(i => i.GroupId == g.Id && i.Id > 8)
							.Single(),
					})
					.ToList())),
				_                       => throw new InvalidOperationException($"Unexpected read {read}."),
			};

			batch.Message.ShouldBe(empty.Message);
		}

		// An entity Single reads its rows into the batch row, so two rows make two batch rows. Direct only: a remote context
		// runs the collection as a command of its own, so its SQL baseline would differ from the direct one.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_Join_Without_Condition, AlsoWhenParameter = "orDefault", AlsoWhenValue = true)]
		public void TwoRowSingleThrowsAsThePartAlone(
			[DataSources(false, NoFromlessSubquery)] string context,
			[Values] bool orDefault)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			Expression<Func<BatchItem?>> part = orDefault
				? () => items
					.Where(i => i.Id < 3)
					.SingleOrDefault()
				: () => items
					.Where(i => i.Id < 3)
					.Single();

			var alone = ThrowOfThePartAlone(part);
			var batch = ThrowOfTheBatch(() => db.QueryBatch(part, () => items.ToList()));

			batch.Message.ShouldBe(alone.Message);
		}

		// A statement tag inside a collection part goes to the statement that reads the scalars, as in db.Select; the
		// collection's own statement carries none. Run one statement after another, so each is a reader of its own.
		// SQLite only: the statement a tag goes to is chosen when the batch is built, the same for every provider.
		[Test]
		public void TagInsideACollectionPartGoesToTheScalarStatement([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var trace = new CommandTrace();

			var options = Traced(trace)(new DataOptions()
				.UseConfiguration(context));

			using var target = new ProcessingConnection(options);

			var table = target.GetTable<BatchItem>();

			trace.Reset();

			target.QueryBatch(
				() => table.Count(),
				() => table
					.TagQuery("page-tag")
					.OrderBy(i => i.Id)
					.Take(3)
					.ToList());

			trace.Texts.Count.ShouldBe(2);
			trace.Texts
				.Single(t => t.Contains("COUNT", StringComparison.Ordinal))
				.ShouldContain("page-tag");
			trace.Texts
				.Single(t => !t.Contains("COUNT", StringComparison.Ordinal))
				.ShouldNotContain("page-tag");
		}

		// More than seven parts, three of them collections among the scalars: each reads what it reads alone.
		// Every provider but Jet / ACE (NoFromlessSubquery), remote included.
		[Test]
		public void WideSelectorReadsEveryPart([DataSources(NoFromlessSubquery)] string context)
		{
			var trace = new CommandTrace();

			using var db     = GetDataContext(context, Traced(trace));
			using var items  = db.CreateLocalTable(BatchItem.Seed);
			using var groups = db.CreateLocalTable(BatchGroup.Seed);

			trace.Reset();

			var batch = db.QueryBatch(() => new
			{
				Total  = items.Count(),
				First  = items
					.OrderBy(i => i.Id)
					.Take(3)
					.Select(i => i.Id)
					.ToList(),
				MaxId  = items.Max(i => i.Id),
				Groups = groups
					.OrderBy(g => g.Id)
					.Select(g => g.Id)
					.ToList(),
				Valued = items.Count(i => i.Value != null),
				Last   = items
					.OrderByDescending(i => i.Id)
					.Take(2)
					.Select(i => i.Id)
					.ToList(),
				MinId  = items.Min(i => i.Id),
				Rows   = groups.Count(),
			});

			var readers = trace.Readers;

			batch.Total.ShouldBe(items.Count());
			batch.First.ShouldBe(items
				.OrderBy(i => i.Id)
				.Take(3)
				.Select(i => i.Id)
				.ToList());
			batch.MaxId.ShouldBe(items.Max(i => i.Id));
			batch.Groups.ShouldBe(groups
				.OrderBy(g => g.Id)
				.Select(g => g.Id)
				.ToList());
			batch.Valued.ShouldBe(items.Count(i => i.Value != null));
			batch.Last.ShouldBe(items
				.OrderByDescending(i => i.Id)
				.Take(2)
				.Select(i => i.Id)
				.ToList());
			batch.MinId.ShouldBe(items.Min(i => i.Id));
			batch.Rows.ShouldBe(groups.Count());
			readers.ShouldBe(db.UsesCombinedQueryBatch() ? 1 : 4);
		}

		// A batch larger than the provider's group of statements per command takes one more command.
		// SQLite only: CombinedReaderBatch splits the groups before the DbBatch / concatenation choice, by the one limit
		// every provider shares (MaxStatementsPerCombinedGroup, set by DataProviderBase).
		[Test]
		public void BatchOverTheStatementLimitTakesAnotherCommand([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var limit = db.SqlProviderFlags.MaxStatementsPerCombinedGroup;

			// One collection per statement of the group: with the statement that reads the scalars, one more than it holds.
			var parts = Enumerable
				.Range(0, limit)
				.Select(k => ((Expression<Func<List<int>>>)(() => items
					.Where(i => i.Id >= k)
					.Select(i => i.Id)
					.ToList())).Body)
				.ToList();

			Expression<Func<int>> total = () => items.Count();

			var selector = Expression.Lambda<Func<object[]>>(Expression.NewArrayInit(
				typeof(object),
				new[] { total.Body }
					.Concat(parts)
					.Select(e => Expression.Convert(e, typeof(object)))));

			trace.Reset();

			var result = db.QueryBatch(selector);

			result[0].ShouldBe(BatchItem.Seed.Length);
			((List<int>)result[1]).Count
				.ShouldBe(BatchItem.Seed.Length);
			((List<int>)result[2]).Count
				.ShouldBe(BatchItem.Seed.Count(i => i.Id >= 1));
			trace.Readers.ShouldBe(2);
		}

		static async Task Run(QueryBatch batch, bool isAsync)
		{
			if (isAsync)
				await batch.ExecuteAsync();
			else
				batch.Execute();
		}

		// A part's value as its setter delivers it; Count shows how many times the setter ran.
		sealed class Received<T>
		{
			public T   Value = default!;
			public int Count;
		}

		static Received<T> Receive<T>(QueryBatch batch, Expression<Func<T>> query)
		{
			var received = new Received<T>();

			batch.AddRequest(query, value =>
			{
				received.Value = value;
				received.Count++;
			});

			return received;
		}

		// Fifteen parts, so the tuple nests twice; collections and entities sit past the seventh part. No part is a strict First
		// of a value, which Sybase refuses (StrictValueReadsReadAsThePartAlone). Traced keeps the test out of the baselines.
		[Test]
		public async Task ExplicitBatchReadsEachPart([DataSources(NoFromlessSubquery)] string context, [Values] bool isAsync)
		{
			using var db    = GetDataContext(context, Traced(new CommandTrace()));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var batch = db.CreateQueryBatch();

			var count      = Receive(batch, () => items.Count());
			var emptyMax   = Receive(batch, () => items
				.Where(i => i.Id > 100)
				.Max(i => (int?)i.Id));
			var min        = Receive(batch, () => items.Min(i => i.Id));
			var any        = Receive(batch, () => items.Any(i => i.Id == 7));
			var constant   = Receive(batch, () => 42);
			var sum        = Receive(batch, () => items.Sum(i => i.Id));
			var longCount  = Receive(batch, () => items.LongCount(i => i.GroupId == 2));
			var page       = Receive(batch, () => items
				.OrderBy(i => i.Id)
				.Take(3)
				.ToList());
			var entity     = Receive(batch, () => items.First(i => i.Id == 2));
			var array      = Receive(batch, () => items
				.Where(i => i.GroupId == 1)
				.OrderBy(i => i.Id)
				.ToArray());
			var nullCount  = Receive(batch, () => items.Count(i => i.Value == null));
			var maxGroup   = Receive(batch, () => items.Max(i => i.GroupId));
			var values     = Receive(batch, () => items
				.Where(i => i.GroupId == 3)
				.OrderBy(i => i.Id)
				.Select(i => i.Id)
				.ToList());
			var entity2    = Receive(batch, () => items.First(i => i.Id == 9));
			var last       = Receive(batch, () => items
				.Where(i => i.GroupId == 4)
				.OrderBy(i => i.Id)
				.ToList());

			await Run(batch, isAsync);

			var seed = BatchItem.Seed;

			count.Value.ShouldBe(seed.Length);
			emptyMax.Value.ShouldBeNull();
			min.Value.ShouldBe(seed.Min(i => i.Id));
			any.Value.ShouldBeTrue();
			constant.Value.ShouldBe(42);
			sum.Value.ShouldBe(seed.Sum(i => i.Id));
			longCount.Value.ShouldBe(seed.LongCount(i => i.GroupId == 2));
			Ids(page.Value)
				.ShouldBe(PageIds(0, 3));
			entity.Value.Id.ShouldBe(2);
			Ids(array.Value)
				.ShouldBe(Ids(seed.Where(i => i.GroupId == 1)));
			nullCount.Value.ShouldBe(seed.Count(i => i.Value == null));
			maxGroup.Value.ShouldBe(seed.Max(i => i.GroupId));
			values.Value.ShouldBe(Ids(seed.Where(i => i.GroupId == 3)));
			entity2.Value.Id.ShouldBe(9);
			Ids(last.Value)
				.ShouldBe(Ids(seed.Where(i => i.GroupId == 4)));
		}

		// The eighth part is the only value of the nested tuple; one part is a tuple of one. Both are decided before any SQL.
		[Test]
		public void ExplicitBatchOfEightPartsAndOfOne([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var batch = db.CreateQueryBatch();

			var count     = Receive(batch, () => items.Count());
			var min       = Receive(batch, () => items.Min(i => i.Id));
			var max       = Receive(batch, () => items.Max(i => i.Id));
			var sum       = Receive(batch, () => items.Sum(i => i.Id));
			var longCount = Receive(batch, () => items.LongCount(i => i.GroupId == 2));
			var any       = Receive(batch, () => items.Any(i => i.Id == 7));
			var nullCount = Receive(batch, () => items.Count(i => i.Value == null));
			var eighth    = Receive(batch, () => items
				.OrderBy(i => i.Id)
				.Take(2)
				.ToList());

			batch.Execute();

			var seed = BatchItem.Seed;

			count.Value.ShouldBe(seed.Length);
			min.Value.ShouldBe(1);
			max.Value.ShouldBe(seed.Length);
			sum.Value.ShouldBe(seed.Sum(i => i.Id));
			longCount.Value.ShouldBe(seed.LongCount(i => i.GroupId == 2));
			any.Value.ShouldBeTrue();
			nullCount.Value.ShouldBe(seed.Count(i => i.Value == null));
			Ids(eighth.Value)
				.ShouldBe(PageIds(0, 2));

			var single = db.CreateQueryBatch();
			var rows   = Receive(single, () => items
				.OrderBy(i => i.Id)
				.Skip(1)
				.Take(2)
				.ToList());

			single.Execute();

			Ids(rows.Value)
				.ShouldBe(PageIds(1, 2));
		}

		// The trace counts the readers of a remote context's server too: it runs the statements one after another, as
		// db.QueryBatch of the same parts does. Access refuses the FROM-less subquery.
		[Test]
		public void ExplicitBatchSendsOneCommand([DataSources(NoFromlessSubquery)] string context, [Values] bool useCombinedCommands)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace, useCombinedCommands));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			Expression<Func<int>>             totalPart = () => items.Count();
			Expression<Func<List<BatchItem>>> pagePart  = () => items
				.OrderBy(i => i.Id)
				.Skip(2)
				.Take(3)
				.ToList();

			trace.Reset();
			db.QueryBatch(totalPart, pagePart);

			var queryBatchReaders = trace.Readers;

			var batch = db.CreateQueryBatch();
			var total = Receive(batch, totalPart);
			var page  = Receive(batch, pagePart);

			trace.Reset();
			batch.Execute();

			total.Value.ShouldBe(BatchItem.Seed.Length);
			Ids(page.Value)
				.ShouldBe(PageIds(2, 3));
			trace.Readers.ShouldBe(db.UsesCombinedQueryBatch() ? 1 : queryBatchReaders);
		}

		sealed class Page
		{
			public int             Total;
			public List<BatchItem> Rows = null!;
		}

		static Received<int> AddTotal(QueryBatch batch, IQueryable<BatchItem> items)
		{
			return Receive(batch, () => items.Count());
		}

		static Received<List<BatchItem>> AddRows(QueryBatch batch, IQueryable<BatchItem> items, int skip, int take)
		{
			return Receive(batch, () => items
				.OrderBy(i => i.Id)
				.Skip(skip)
				.Take(take)
				.ToList());
		}

		// Where a part is added from makes no difference to the query, so one provider shows it.
		[Test]
		public async Task PartsFromSeveralMethods([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var batch = db.CreateQueryBatch();
			var total = AddTotal(batch, items);
			var rows  = AddRows(batch, items, 4, 3);

			await Run(batch, isAsync);

			var result = new Page { Total = total.Value, Rows = rows.Value };

			result.Total.ShouldBe(BatchItem.Seed.Length);
			Ids(result.Rows)
				.ShouldBe(PageIds(4, 3));
		}

		static QueryBatchResult<int> RequestTotal(QueryBatch batch, IQueryable<BatchItem> items)
		{
			return batch.AddRequest(() => items.Count());
		}

		static QueryBatchResult<List<BatchItem>> RequestRows(QueryBatch batch, IQueryable<BatchItem> items, int skip, int take)
		{
			return batch.AddRequest(() => items
				.OrderBy(i => i.Id)
				.Skip(skip)
				.Take(take)
				.ToList());
		}

		static void RequestMaxId(QueryBatch batch, IQueryable<BatchItem> items, Action<int> setter)
		{
			batch.AddRequest(() => items.Max(i => i.Id), setter);
		}

		// Where a part is added from makes no difference to the query, so one provider shows it.
		[Test]
		public async Task ResultsFromSeveralMethods([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var maxId = 0;

			var batch = db.CreateQueryBatch();
			var total = RequestTotal(batch, items);
			var rows  = RequestRows(batch, items, 4, 3);

			RequestMaxId(batch, items, v => maxId = v);

			trace.Reset();
			await Run(batch, isAsync);

			total.Value.ShouldBe(BatchItem.Seed.Length);
			Ids(rows.Value)
				.ShouldBe(PageIds(4, 3));
			maxId.ShouldBe(BatchItem.Seed.Max(i => i.Id));

			if (db.UsesCombinedQueryBatch())
				trace.Readers.ShouldBe(1);
		}

		// Equal-shaped parts are told apart while the query is built, before any SQL, so one provider shows it.
		[Test]
		public void SameShapedPartsReadTheirOwnValues([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var batch  = db.CreateQueryBatch();
			var counts = new List<Received<int>>();

			foreach (var id in new[] { 1, 2, 3 })
				counts.Add(Receive(batch, () => items.Count(i => i.Id <= id)));

			Expression<Func<int>>             count = () => items.Count(i => i.GroupId == 2);
			Expression<Func<List<BatchItem>>> rows  = () => items
				.Where(i => i.GroupId == 2)
				.OrderBy(i => i.Id)
				.ToList();

			var count1 = Receive(batch, count);
			var count2 = Receive(batch, count);
			var rows1  = Receive(batch, rows);
			var rows2  = Receive(batch, rows);

			batch.Execute();

			counts
				.Select(c => c.Value)
				.ShouldBe([1, 2, 3]);

			var expectedRows = Ids(BatchItem.Seed.Where(i => i.GroupId == 2));

			count1.Value.ShouldBe(expectedRows.Length);
			count2.Value.ShouldBe(expectedRows.Length);
			Ids(rows1.Value)
				.ShouldBe(expectedRows);
			Ids(rows2.Value)
				.ShouldBe(expectedRows);
		}

		// The setters run after the batch's own read, so one provider shows it.
		[Test]
		public async Task SettersRunAfterTheRun([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var order = new List<int>();
			var batch = db.CreateQueryBatch();

			batch.AddRequest(() => items.Count(), _ => order.Add(0));
			batch.AddRequest(() => items.Min(i => i.Id), _ => order.Add(1));
			batch.AddRequest(
				() => items
					.Where(i => i.Id > 100)
					.Select(i => i.Id)
					.First(),
				_ => order.Add(2));

			if (isAsync)
				await Assert.ThatAsync(() => batch.ExecuteAsync(), Throws.InstanceOf<InvalidOperationException>());
			else
				Assert.That(batch.Execute, Throws.InstanceOf<InvalidOperationException>());

			order.ShouldBeEmpty();

			items.Insert(() => new BatchItem { Id = 101, GroupId = 1 });

			await Run(batch, isAsync);

			order.ShouldBe([0, 1, 2]);
		}

		// A setter is user code run after the read, so one provider shows that it ends the run.
		[Test]
		public async Task ThrowingSetterEndsTheRun([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			int? first = null;
			int? third = null;

			var batch = db.CreateQueryBatch();

			batch.AddRequest(() => items.Count(), v => first = v);
			batch.AddRequest(() => items.Min(i => i.Id), _ => throw new InvalidOperationException("The second setter."));
			batch.AddRequest(() => items.Max(i => i.Id), v => third = v);

			trace.Reset();

			var error = isAsync
				? await Shouldly.Should.ThrowAsync<InvalidOperationException>(() => batch.ExecuteAsync())
				: Shouldly.Should.Throw<InvalidOperationException>(batch.Execute);

			error.Message.ShouldBe("The second setter.");
			first.ShouldBe(BatchItem.Seed.Length);
			third.ShouldBeNull();
			trace.Readers.ShouldBe(1);
			Assert.That(
				batch.Execute,
				Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_AlreadyExecuted));
			Assert.That(
				() => batch.AddRequest(() => items.Count(), _ => { }),
				Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_AlreadyExecuted));
		}

		// The direction of each assignment is the compiler's, so one provider shows the usage.
		[Test]
		public void SetterAssignsAWiderTarget([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			IList<BatchItem> rows  = null!;
			long             count = 0;

			var batch = db.CreateQueryBatch();

			batch.AddRequest(
				() => items
					.OrderBy(i => i.Id)
					.Take(2)
					.ToList(),
				v => rows = v);
			batch.AddRequest(() => items.Count(), v => count = v);

			batch.Execute();

			Ids(rows)
				.ShouldBe(PageIds(0, 2));
			count.ShouldBe(BatchItem.Seed.Length);
		}

		// The result's own flag decides this before any command, so one provider shows it.
		[Test]
		public void ValueBeforeExecuteThrows([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			trace.Reset();

			var batch = db.CreateQueryBatch();
			var total = batch.AddRequest(() => items.Count());

			Assert.That(
				() => total.Value,
				Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_NotExecuted));
			trace.Readers.ShouldBe(0);
		}

		// A result read in a predicate throws while the parameters are built, before any reader; one read on the client throws
		// while the row is read. Both come before any setter, so one provider shows it.
		[Test]
		public void ResultReadInsideAPartFails([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			void ShouldFail(string cell, int readers, Action<QueryBatch, QueryBatchResult<int>> addReader)
			{
				var batch = db.CreateQueryBatch();
				var total = batch.AddRequest(() => items.Count());

				addReader(batch, total);
				trace.Reset();

				Assert.That(
					batch.Execute,
					Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_NotExecuted));
				trace.Readers.ShouldBe(readers, cell);
				Assert.That(
					() => total.Value,
					Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_NotExecuted));

				// Still pending: a second run fails the same way, not as an executed batch.
				Assert.That(
					batch.Execute,
					Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_NotExecuted));
			}

			ShouldFail("predicate", 0, (batch, total) => batch.AddRequest(() => items
				.Where(i => i.Id > total.Value)
				.ToList()));
			ShouldFail("projection", 1, (batch, total) => batch.AddRequest(() => items
				.Select(i => new { i.Id, Total = total.Value })
				.ToList()));
			ShouldFail("bare", 1, (batch, total) => batch.AddRequest(() => total.Value));
		}

		// A stream's parameters are built with the batch row's, before any reader: SQLite combines the batch, SqlCe and remote
		// run its streams as queries of their own.
		[Test]
		public async Task ResultReadInAStreamPredicateFails(
			[IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllSqlCe)] string context,
			[Values] bool isCallback,
			[Values] bool isAsync)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);
			using var batch = db.CreateQueryBatch();

			var total    = batch.AddRequest(() => items.Count());
			var received = 0;

			Expression<Func<IQueryable<BatchItem>>> part = () => items.Where(i => i.Id > total.Value);

			if (isCallback)
				batch.AddStreamRequest(part, _ => received++);
			else
				batch.AddStreamRequest(part);

			trace.Reset();

			await Assert.ThatAsync(
				() => Run(batch, isAsync),
				Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_NotExecuted));

			// Still pending: a second run fails the same way, not as an executed batch.
			await Assert.ThatAsync(
				() => Run(batch, isAsync),
				Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_NotExecuted));
			received.ShouldBe(0);
			trace.Readers.ShouldBe(0);
		}

		// The order is the batch's own, after its one read, so one provider shows it.
		[Test]
		public async Task ResultsAreSetBeforeTheSetters([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			// Part k counts k + 1 rows, so every part has its own value; part 8 is read through Rest.
			Expression<Func<int>> Part(int k) => () => items.Count(i => i.Id <= k + 1);

			QueryBatchResult<int> last = null!;

			var secondPart  = Part(1);
			var lastPart    = Part(8);
			var seenByFirst = -1;
			var later       = new List<int>();
			var batch       = db.CreateQueryBatch();

			batch.AddRequest(Part(0), _ => seenByFirst = last.Value);

			var second = batch.AddRequest(secondPart);

			batch.AddRequest(Part(2), _ => throw new InvalidOperationException("The third setter."));

			for (var k = 3; k < 8; k++)
			{
				batch.AddRequest(Part(k), later.Add);
			}

			last = batch.AddRequest(lastPart);

			var error = isAsync
				? await Shouldly.Should.ThrowAsync<InvalidOperationException>(() => batch.ExecuteAsync())
				: Shouldly.Should.Throw<InvalidOperationException>(batch.Execute);

			error.Message.ShouldBe("The third setter.");
			seenByFirst.ShouldBe(lastPart.Compile()());
			second.Value.ShouldBe(secondPart.Compile()());
			last.Value.ShouldBe(lastPart.Compile()());
			later.ShouldBeEmpty();
			Assert.That(
				batch.Execute,
				Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_AlreadyExecuted));
		}

		// The arguments are checked before anything is recorded, so one provider shows it.
		[Test]
		public void AddRequestRefusesNull([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var batch = db.CreateQueryBatch();

			Assert.That(
				() => batch.AddRequest<int>(null!),
				Throws.TypeOf<ArgumentNullException>().With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("query"));
			Assert.That(
				() => batch.AddRequest<int>(null!, _ => { }),
				Throws.TypeOf<ArgumentNullException>().With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("query"));
			Assert.That(
				() => batch.AddRequest(() => items.Count(), null!),
				Throws.TypeOf<ArgumentNullException>().With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("setter"));
			Assert.That(
				() => batch.AddStreamRequest<int>(null!),
				Throws.TypeOf<ArgumentNullException>().With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("query"));
			Assert.That(
				() => batch.AddStreamRequest<int>(null!, _ => { }),
				Throws.TypeOf<ArgumentNullException>().With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("query"));
			Assert.That(
				() => batch.AddStreamRequest<BatchItem>(() => items, null!),
				Throws.TypeOf<ArgumentNullException>().With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("onRow"));
			Assert.That(
				() => LinqExtensions.CreateQueryBatch(null!),
				Throws.TypeOf<ArgumentNullException>().With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("dataContext"));

			// Nothing was recorded, so the batch runs empty.
			trace.Reset();
			batch.Execute();

			trace.Readers.ShouldBe(0);
		}

		// The batch's own state decides this before any command, so one provider shows it.
		[Test]
		public async Task ExecutedBatchRefusesAddRequestAndExecute([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var batch = db.CreateQueryBatch();
			var total = Receive(batch, () => items.Count());

			await Run(batch, isAsync);

			total.Value.ShouldBe(BatchItem.Seed.Length);

			Assert.That(
				() => Receive(batch, () => items.Count()),
				Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_AlreadyExecuted));
			Assert.That(
				() => batch.AddRequest(() => items.Count()),
				Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_AlreadyExecuted));
			Assert.That(
				() => batch.AddStreamRequest(() => items.OrderBy(i => i.Id)),
				Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_AlreadyExecuted));
			Assert.That(
				() => batch.AddStreamRequest(() => items.OrderBy(i => i.Id), _ => { }),
				Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_AlreadyExecuted));

			var again = isAsync
				? await Shouldly.Should.ThrowAsync<InvalidOperationException>(() => batch.ExecuteAsync())
				: Shouldly.Should.Throw<InvalidOperationException>(batch.Execute);

			again.Message.ShouldBe(ErrorHelper.Error_QueryBatch_AlreadyExecuted);
		}

		// An empty batch builds no query, so a pending hint is neither refused nor taken, and a cancelled token is not checked.
		[Test]
		public async Task EmptyBatchSendsNothing([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			const string hint = "-- empty batch hint";

			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			db.NextQueryHints.Add(hint);
			trace.Reset();

			var batch = db.CreateQueryBatch();

			if (isAsync)
			{
				using var cancelled = new CancellationTokenSource();

				cancelled.Cancel();

				await batch.ExecuteAsync(cancelled.Token);
			}
			else
			{
				batch.Execute();
			}

			trace.Readers.ShouldBe(0);
			trace.Begins.ShouldBe(0);
			db.NextQueryHints.ShouldBe([hint]);
			Assert.That(
				() => Receive(batch, () => items.Count()),
				Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_AlreadyExecuted));

			db.NextQueryHints.Clear();
		}

		// Holds the batch's reader until released, so the test can act while ExecuteAsync is in flight.
		sealed class HoldingInterceptor : CommandInterceptor
		{
			public readonly TaskCompletionSource<bool> Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
			public readonly TaskCompletionSource<bool> Release = new(TaskCreationOptions.RunContinuationsAsynchronously);

			public override async Task<Option<DbDataReader>> ExecuteReaderAsync(CommandEventData eventData, DbCommand command, System.Data.CommandBehavior commandBehavior, Option<DbDataReader> result, CancellationToken cancellationToken)
			{
				Entered.TrySetResult(true);

				await Release.Task.ConfigureAwait(false);

				return result;
			}
		}

		// The batch's own state decides this; the interceptor needs a reader to hold, which SQLite gives.
		[Test]
		public async Task RunningBatchRefusesAddRequestAndExecute([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var interceptor = new HoldingInterceptor();

			db.AddInterceptor(interceptor);

			var batch  = db.CreateQueryBatch();
			var total  = Receive(batch, () => items.Count());
			var result = batch.AddRequest(() => items.Min(i => i.Id));

			var running = batch.ExecuteAsync();

			try
			{
				using var timeout = new CancellationTokenSource();

				var entered = await Task.WhenAny(interceptor.Entered.Task, Task.Delay(TimeSpan.FromSeconds(30), timeout.Token));

				timeout.Cancel();
				entered.ShouldBeSameAs(interceptor.Entered.Task);

				Assert.That(
					() => Receive(batch, () => items.Count()),
					Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_Running));
				Assert.That(
					() => batch.AddRequest(() => items.Count()),
					Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_Running));
				Assert.That(
					() => result.Value,
					Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_NotExecuted));
				Assert.That(
					() => batch.AddStreamRequest(() => items.OrderBy(i => i.Id)),
					Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_Running));
				Assert.That(
					() => batch.AddStreamRequest(() => items.OrderBy(i => i.Id), _ => { }),
					Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_Running));
				Assert.That(batch.Execute, Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_Running));

				// The refusal comes before any await; a second run would wait on the held reader instead.
				var second = batch.ExecuteAsync();

				second.IsCompleted.ShouldBeTrue();

				await Assert.ThatAsync(() => second, Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_Running));
				total.Count.ShouldBe(0);
			}
			finally
			{
				interceptor.Release.TrySetResult(true);
			}

			await running;

			total.Value.ShouldBe(BatchItem.Seed.Length);
			result.Value.ShouldBe(1);
		}

		// The refusal comes before any command, so one provider shows that the batch stays retryable.
		[Test]
		public async Task RefusedHintsLeaveTheBatchRetryable([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			const string hint = "-- refused batch hint";

			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var batch = db.CreateQueryBatch();
			var total = Receive(batch, () => items.Count());

			db.NextQueryHints.Add(hint);

			await Assert.ThatAsync(
				() => batch.ExecuteAsync(),
				Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_QueryHints_In_QueryBatch));

			db.NextQueryHints.Clear();

			await batch.ExecuteAsync();

			total.Value.ShouldBe(BatchItem.Seed.Length);
		}

		// The remote case runs the same batch through the server, one statement after another, so Traced keeps the test out
		// of the baselines that would differ from the direct ones.
		[Test]
		public async Task FailedRunLeavesTheBatchRetryable([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			using var db    = GetDataContext(context, Traced(new CommandTrace()));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			Expression<Func<int>> firstPart = () => items
				.Where(i => i.Id > 100)
				.Select(i => i.Id)
				.First();

			Expression<Func<int>> countPart = () => items.Count(i => i.Id > 100);

			var batch = db.CreateQueryBatch();
			var first = Receive(batch, firstPart);
			var page  = Receive(batch, () => items
				.OrderBy(i => i.Id)
				.Take(2)
				.ToList());
			var count = batch.AddRequest(countPart);

			var partAlone = firstPart.Compile();
			var alone     = Shouldly.Should.Throw<InvalidOperationException>(() => partAlone());
			var error     = isAsync
				? await Shouldly.Should.ThrowAsync<InvalidOperationException>(() => batch.ExecuteAsync())
				: Shouldly.Should.Throw<InvalidOperationException>(batch.Execute);

			error.Message.ShouldBe(alone.Message);
			first.Count.ShouldBe(0);
			page.Count.ShouldBe(0);
			Assert.That(
				() => count.Value,
				Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_NotExecuted));

			items.Insert(() => new BatchItem { Id = 101, GroupId = 1 });

			await Run(batch, isAsync);

			first.Value.ShouldBe(101);
			Ids(page.Value)
				.ShouldBe(PageIds(0, 2));
			count.Value.ShouldBe(countPart.Compile()());
		}

		[Table]
		sealed class BatchLater
		{
			[Column, PrimaryKey] public int Id { get; set; }
		}

		// PostgreSQL aborts a transaction on an error, so a retry there shows that the batch's own read transaction was
		// rolled back.
		[Test]
		public void DatabaseErrorLeavesTheBatchRetryable([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllPostgreSQL)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			// A table left behind by an interrupted run on a persistent database would make the first run succeed.
			db.DropTable<BatchLater>(throwExceptionIfNotExists: false);

			var later = db.GetTable<BatchLater>();

			var batch = db.CreateQueryBatch();
			var count = Receive(batch, () => later.Count());
			var page  = Receive(batch, () => items
				.OrderBy(i => i.Id)
				.Take(2)
				.ToList());

			// The failure is the provider's, not a refusal of the batch.
			var error = Shouldly.Should.Throw<Exception>(batch.Execute);

			error.ShouldNotBeAssignableTo<InvalidOperationException>();
			error.ShouldNotBeAssignableTo<LinqToDBException>();

			using var created = db.CreateLocalTable<BatchLater>();

			batch.Execute();

			count.Value.ShouldBe(0);
			Ids(page.Value)
				.ShouldBe(PageIds(0, 2));
		}

		// The LinqExtensions.QueryBatch node checks the token before any command (CancelledTokenSendsNothing); this shows the explicit batch
		// reaches that check and stays retryable. SQLite and SQL Server are the two backends that would otherwise send first.
		[Test]
		public async Task ExplicitBatchCancelledTokenSendsNothing([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlServer)] string context)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var batch = db.CreateQueryBatch();
			var total = Receive(batch, () => items.Count());
			var page  = Receive(batch, () => items
				.OrderBy(i => i.Id)
				.Take(2)
				.ToList());

			using var cancelled = new CancellationTokenSource();

			cancelled.Cancel();
			trace.Reset();

			await Assert.ThatAsync(() => batch.ExecuteAsync(cancelled.Token), Throws.InstanceOf<OperationCanceledException>());

			trace.Readers.ShouldBe(0);
			trace.Begins.ShouldBe(0);

			await batch.ExecuteAsync();

			total.Value.ShouldBe(BatchItem.Seed.Length);
			Ids(page.Value)
				.ShouldBe(PageIds(0, 2));
		}

		// Captured values are read while the parameters are built, before any SQL, so one provider shows it.
		[Test]
		public void CapturedValuesAreReadAtExecute([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var take  = 2;
			var batch = db.CreateQueryBatch();
			var page  = Receive(batch, () => items
				.OrderBy(i => i.Id)
				.Take(take)
				.ToList());

			take = 4;

			batch.Execute();

			Ids(page.Value)
				.ShouldBe(PageIds(0, 4));
		}

		// Query-cache reuse is decided before any SQL, so one provider shows it.
		[Test, QueryCacheTest]
		public void SameCallSitesReuseTheCachedQuery([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			static List<BatchItem> RunBatch(IDataContext dataContext, int take)
			{
				var batch = dataContext.CreateQueryBatch();

				Receive(batch, () => dataContext
					.GetTable<BatchItem>()
					.Count());

				var page = Receive(batch, () => dataContext
					.GetTable<BatchItem>()
					.OrderBy(i => i.Id)
					.Take(take)
					.ToList());

				batch.Execute();

				return page.Value;
			}

			var first  = RunBatch(db, 2);
			var misses = Query<(int, List<BatchItem>)>.CacheMissCount;

			using var other = GetDataContext(context);

			var second = RunBatch(other, 4);

			Query<(int, List<BatchItem>)>.CacheMissCount.ShouldBe(misses);
			Ids(first)
				.ShouldBe(PageIds(0, 2));
			Ids(second)
				.ShouldBe(PageIds(0, 4));
		}

		// The cached query is keyed by its result type: batches of 2 … 17 parts are 16 other tuple types, so they do not evict
		// the one-part batch. The predicate is this test's own, so the first run is a miss.
		[Test, QueryCacheTest]
		public void PartTypesKeyTheCachedQuery([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			void RunBatch(int parts)
			{
				var batch = db.CreateQueryBatch();

				for (var added = 0; added < parts; added++)
					Receive(batch, () => items.Count(i => i.Name != nameof(PartTypesKeyTheCachedQuery)));

				batch.Execute();
			}

			var before = Query<ValueTuple<int>>.CacheMissCount;

			RunBatch(1);

			var afterFirst = Query<ValueTuple<int>>.CacheMissCount;

			for (var parts = 2; parts <= 17; parts++)
				RunBatch(parts);

			var beforeAgain = Query<ValueTuple<int>>.CacheMissCount;

			RunBatch(1);

			(afterFirst - before)
				.ShouldBe(1);
			Query<ValueTuple<int>>.CacheMissCount.ShouldBe(beforeAgain);
		}

		// A cached stream batch reads what its parts capture at each Execute. The handle takes the first part or the second, a
		// callback the other; the order of the kinds is part of the cached query.
		[Test, QueryCacheTest]
		public async Task StreamBatchesReuseTheCachedQuery(
			// SQLite reads the streams from the batch's reader, SqlCe and remote from queries of their own.
			[IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllSqlCe)] string context,
			[Values] bool handleFirst,
			[Values] bool isAsync,
			[Values(1, 2)] int iteration)
		{
			using var db    = GetDataContext(context, Traced(new CommandTrace()));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			// The batch's result type, a tuple of the streams' sources, is internal to the engine.
			var source    = typeof(QueryBatchStream<>).Assembly
				.GetType("LinqToDB.Internal.Linq.QueryBatchStreamSource`1", throwOnError: true)!
				.MakeGenericType(typeof(BatchItem));
			var batchType = typeof(ValueTuple<,>).MakeGenericType(source, source);

			var above = iteration == 1 ? 2 : 5;

			await using var batch = db.CreateQueryBatch();

			Expression<Func<IQueryable<BatchItem>>> first = () => items
				.Where(i => i.Id > above)
				.OrderBy(i => i.Id);
			Expression<Func<IQueryable<BatchItem>>> second = () => items
				.Where(i => i.Id > above + 1)
				.OrderBy(i => i.Id);

			var received = new List<int>();

			QueryBatchStream<BatchItem> handle;

			if (handleFirst)
			{
				handle = batch.AddStreamRequest(first);
				batch.AddStreamRequest(second, item => received.Add(item.Id));
			}
			else
			{
				batch.AddStreamRequest(first, item => received.Add(item.Id));
				handle = batch.AddStreamRequest(second);
			}

			var misses = QueryCache.Default.GetMissCount(batchType);

			await Run(batch, isAsync);

			var read  = Ids(await ReadAll(handle, isAsync));
			var after = QueryCache.Default.GetMissCount(batchType);

			// The counter is the batch's own: a type it never built would read 0 on both sides.
			after.ShouldBeGreaterThan(0);

			if (iteration == 2)
				after.ShouldBe(misses);

			(handleFirst ? read : received.ToArray())
				.ShouldBe(IdsAbove(above));
			(handleFirst ? received.ToArray() : read)
				.ShouldBe(IdsAbove(above + 1));
		}

		// The refusal comes before any command, so one provider shows it; PendingHintsAreRefused covers DbBatch and remote.
		[Test]
		public void PendingHintsAreRefusedAtExecute([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool oneShot)
		{
			const string hint = "-- explicit batch hint";

			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var hints = oneShot ? db.NextQueryHints : db.QueryHints;

			hints.Add(hint);
			trace.Reset();

			var batch = db.CreateQueryBatch();

			Receive(batch, () => items.Count());

			Assert.That(batch.Execute, Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_QueryHints_In_QueryBatch));
			trace.Readers.ShouldBe(0);
			hints.ShouldBe([hint]);

			hints.Clear();
		}

		static Task<int> RefusedPartRuns()
		{
			throw new InvalidOperationException("A refused part was recorded.");
		}

		static Task<int> StartTask(int id)
		{
			return Task.FromResult(id);
		}

		// AddRequest checks the part as written; a task hidden in a captured query appears only when the batch is built, and the
		// LinqExtensions.QueryBatch node refuses it there. The part stays in the batch, so every run is refused.
		[Test]
		public async Task TaskInACapturedQueryIsRefusedAtExecute([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var started = items.Select(i => StartTask(i.Id));
			var batch   = db.CreateQueryBatch();

			Receive(batch, () => started.ToList());

			trace.Reset();

			Assert.That(batch.Execute, Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_TaskPart));
			Assert.That(batch.Execute, Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_TaskPart));
			await Assert.ThatAsync(
				() => batch.ExecuteAsync(),
				Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_TaskPart));
			trace.Readers.ShouldBe(0);
		}

		sealed class TaskHolder
		{
			public Task<int> Pending = null!;
		}

		static TaskHolder HoldTask()
		{
			throw new InvalidOperationException("A refused part was evaluated.");
		}

		static class ReadyTasks
		{
			public static readonly Task<int> Three = Task.FromResult(3);
		}

		// AddRequest refuses the part before any query is built, so one provider shows it.
		[Test]
		public void TaskPartIsRefused([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var batch = db.CreateQueryBatch();

			void ShouldRefuse(Action add)
			{
				Assert.That(add, Throws.TypeOf<ArgumentException>().With.Message.StartsWith(ErrorHelper.Error_QueryBatch_TaskPart));
			}

			ShouldRefuse(() => Receive(batch, () => items.ToListAsync(default)));
			ShouldRefuse(() => batch.AddRequest(() => items.ToListAsync(default)));
			ShouldRefuse(() => Receive<object>(batch, () => items.ToListAsync(default)));
			ShouldRefuse(() => Receive(batch, () => new { Rows = items.ToListAsync(default) }));
			ShouldRefuse(() => Receive(batch, () => new ValueTask<int>(1)));
			ShouldRefuse(() => batch.AddStreamRequest(() => items.Where(i => i.Id <= items.CountAsync(default).Result)));
			ShouldRefuse(() => batch.AddStreamRequest(() => items.Where(i => i.Id <= items.CountAsync(default).Result), _ => { }));

			// Recorded anyway, this part would fail the run below, so it shows that a refused part is not kept.
			ShouldRefuse(() => Receive(batch, () => RefusedPartRuns()));

			var ready = Task.FromResult(2);

			// A field of a value the part computes may hold a task the part has just started.
			ShouldRefuse(() => Receive(batch, () => HoldTask().Pending.Result));

			// A task held by a captured variable, a static field or a constant starts nothing when its result is read.
			var total    = Receive(batch, () => items.Count());
			var filtered = Receive(batch, () => items
				.Where(i => i.Id <= ready.Result)
				.OrderBy(i => i.Id)
				.ToList());
			var fromStatic = Receive(batch, () => items.Count(i => i.Id <= ReadyTasks.Three.Result));
			var asResult   = batch.AddRequest(() => items.Count(i => i.Id <= ready.Result));
			var constant   = Receive(batch, Expression.Lambda<Func<int>>(
				Expression.Property(Expression.Constant(Task.FromResult(4)), nameof(Task<>.Result))));

			// The held task itself is a value like any other, as the LinqExtensions.QueryBatch node allows.
			var heldTask     = Receive(batch, () => ready);
			var heldAsObject = Receive<object>(batch, () => ready);

			trace.Reset();
			batch.Execute();

			total.Value.ShouldBe(BatchItem.Seed.Length);
			Ids(filtered.Value)
				.ShouldBe(PageIds(0, 2));
			fromStatic.Value.ShouldBe(3);
			asResult.Value.ShouldBe(2);
			constant.Value.ShouldBe(4);
			heldTask.Value.ShouldBeSameAs(ready);
			heldAsObject.Value.ShouldBeSameAs(ready);
			trace.Readers.ShouldBe(1);

			// A task field of a captured context is held by the context, as a captured variable holds one.
			using var taskFields = new TaskFieldConnection(context);

			var fieldBatch = taskFields.CreateQueryBatch();
			var fieldTask  = Receive(fieldBatch, () => taskFields.PendingTask.Result);

			fieldBatch.Execute();

			fieldTask.Value.ShouldBe(5);
		}

		// The strict reads of a value join the batch row to their source, which Sybase refuses as the sibling
		// NullValueReadsAsThePartAlone shows; the whole batch reports it.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		public void StrictValueReadsReadAsThePartAlone([DataSources(false, NoFromlessSubquery)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			Expression<Func<int?>>    nullPart = () => items
				.Where(i => i.Id == 3)
				.Select(i => i.Value)
				.First();
			Expression<Func<string?>> namePart = () => items
				.Where(i => i.Id == 5)
				.Select(i => i.Name)
				.First();

			var batch = db.CreateQueryBatch();
			var value = Receive(batch, nullPart);
			var name  = Receive(batch, namePart);
			var row   = Receive(batch, () => items
				.Where(i => i.Id == 4)
				.Select(i => new { i.Id, i.Name })
				.First());
			var total = Receive(batch, () => items.Count());

			batch.Execute();

			var valueAlone = nullPart
				.Compile()
				.Invoke();
			var nameAlone  = namePart
				.Compile()
				.Invoke();

			value.Value.ShouldBe(valueAlone);
			name.Value.ShouldBe(nameAlone);
			row.Value.ShouldBe(new { Id = 4, Name = (string?)"N4" });
			total.Value.ShouldBe(BatchItem.Seed.Length);
		}

		// Every part is read before any setter runs, which the parameters decide before any SQL, so one provider shows it.
		[Test]
		public void PartReadsASetterTargetBeforeExecute([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var             total = -1;
			List<BatchItem> rows  = null!;

			var batch = db.CreateQueryBatch();

			batch.AddRequest(() => items.Count(), v => total = v);
			batch.AddRequest(
				() => items
					.Where(i => i.Id > total)
					.ToList(),
				v => rows = v);

			batch.Execute();

			rows.Count.ShouldBe(BatchItem.Seed.Length);
			total.ShouldBe(BatchItem.Seed.Length);
		}

		static int[] OrderedSeedIds()
		{
			return BatchItem.Seed
				.Select(i => i.Id)
				.OrderBy(id => id)
				.ToArray();
		}

		// Every route: SQL Server, PostgreSQL, SQLite and MySQL read the handles from the batch's reader, the others from
		// queries of their own; remote buffers. Access refuses the FROM-less batch row. Traced keeps the remote pair out of the
		// baselines.
		[Test]
		public async Task StreamHandleReadsEachRow([DataSources(NoFromlessSubquery)] string context, [Values] bool isAsync)
		{
			using var db    = GetDataContext(context, Traced(new CommandTrace()));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			await using var batch = db.CreateQueryBatch();

			var total    = batch.AddRequest(() => items.Count());
			var buffered = batch.AddRequest(() => items
				.OrderBy(i => i.Id)
				.ToList());
			var first    = batch.AddStreamRequest(() => items.OrderBy(i => i.Id));
			var second   = batch.AddStreamRequest(() => items.OrderBy(i => i.Id));

			var firstIds  = new List<int>();
			var secondIds = new List<int>();

			if (isAsync)
			{
				await batch.ExecuteAsync();

				await foreach (var item in first)
				{
					firstIds.Add(item.Id);
				}

				await foreach (var item in second)
				{
					secondIds.Add(item.Id);
				}
			}
			else
			{
				batch.Execute();

				foreach (var item in first)
				{
					firstIds.Add(item.Id);
				}

				foreach (var item in second)
				{
					secondIds.Add(item.Id);
				}
			}

			total.Value.ShouldBe(BatchItem.Seed.Length);
			Ids(buffered.Value)
				.ShouldBe(OrderedSeedIds());
			firstIds.ShouldBe(OrderedSeedIds());
			secondIds.ShouldBe(OrderedSeedIds());
		}

		// As StreamHandleReadsEachRow, for the callback form: the results are set before the first row arrives.
		[Test]
		public async Task StreamCallbackReceivesEachRow([DataSources(NoFromlessSubquery)] string context, [Values] bool isAsync)
		{
			using var db    = GetDataContext(context, Traced(new CommandTrace()));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var rows      = new List<int>();
			var limited   = new List<int>();
			var totalSeen = -1;
			var limit     = 3;

			var batch = db.CreateQueryBatch();
			var total = batch.AddRequest(() => items.Count());

			// The setter runs after every stream, so the stream below reads the limit from before Execute.
			batch.AddRequest(() => items.Count(), v => limit = v);
			batch.AddStreamRequest(
				() => items.OrderBy(i => i.Id),
				item =>
				{
					if (rows.Count == 0)
						totalSeen = total.Value;

					rows.Add(item.Id);
				});
			batch.AddStreamRequest(
				() => items
					.Where(i => i.Id <= limit)
					.OrderBy(i => i.Id),
				item => limited.Add(item.Id));

			await Run(batch, isAsync);

			rows.ShouldBe(OrderedSeedIds());
			totalSeen.ShouldBe(BatchItem.Seed.Length);
			limited.ShouldBe([1, 2, 3]);
			limit.ShouldBe(BatchItem.Seed.Length);
		}

		[Table("BatchItem")]
		sealed class CountingBatchItem
		{
			public static int Materialized;

			int _id;

			[Column, PrimaryKey]
			public int Id
			{
				get => _id;
				set
				{
					_id = value;
					Interlocked.Increment(ref Materialized);
				}
			}
		}

		// Non-parallel: the counter is static.
		[Test, NonParallelizable]
		public async Task StreamIsOneCommandAndUnbuffered(
			// The combining backends show one command and a handle read row by row; SqlCe shows that the callback of a stream
			// run as its own query is fed row by row too.
			[IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllPostgreSQL, TestProvName.AllSqlCe)] string context,
			[Values] bool isAsync)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var counting        = db.GetTable<CountingBatchItem>();
			var inFirstCallback = -1;

			await using var batch = db.CreateQueryBatch();

			var total = batch.AddRequest(() => items.Count());

			batch.AddStreamRequest(
				() => counting.OrderBy(i => i.Id),
				_ =>
				{
					if (inFirstCallback < 0)
						inFirstCallback = CountingBatchItem.Materialized;
				});

			var handle = batch.AddStreamRequest(() => counting.OrderBy(i => i.Id));

			trace.Reset();
			CountingBatchItem.Materialized = 0;

			await Run(batch, isAsync);

			var afterExecute = CountingBatchItem.Materialized;
			int afterFirstRow;

			if (isAsync)
			{
				await using var enumerator = handle.GetAsyncEnumerator();

				var moved = await enumerator.MoveNextAsync();

				moved.ShouldBeTrue();
				afterFirstRow = CountingBatchItem.Materialized;
			}
			else
			{
				using var enumerator = handle.GetEnumerator();

				var moved = enumerator.MoveNext();

				moved.ShouldBeTrue();
				afterFirstRow = CountingBatchItem.Materialized;
			}

			total.Value.ShouldBe(BatchItem.Seed.Length);
			inFirstCallback.ShouldBe(1);

			if (db.UsesCombinedQueryBatch())
			{
				trace.Readers.ShouldBe(1);
				afterFirstRow.ShouldBe(afterExecute + 1);
			}
		}

		static void ShouldRefuse<T>(QueryBatchStream<T> stream, string message, bool isAsync = false)
		{
			if (isAsync)
				Assert.That(() => stream.GetAsyncEnumerator(), Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(message));
			else
				Assert.That(stream.GetEnumerator, Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(message));
		}

		static int[] IdsAbove(int id)
		{
			return OrderedSeedIds()
				.Where(i => i > id)
				.ToArray();
		}

		// The handles' rules are the batch's own; SQLite reads them from its reader, SqlCe from buffers.
		[Test]
		public async Task StreamHandlesReadForward([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllSqlCe)] string context, [Values] bool isAsync)
		{
			using var db    = GetDataContext(context, Traced(new CommandTrace()));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			using var batch = db.CreateQueryBatch();

			var first  = batch.AddStreamRequest(() => items.OrderBy(i => i.Id));
			var second = batch.AddStreamRequest(() => items.OrderBy(i => i.Id));
			var third  = batch.AddStreamRequest(() => items
				.Where(i => i.Id > 5)
				.OrderBy(i => i.Id));

			ShouldRefuse(first, ErrorHelper.Error_QueryBatch_StreamNotReady, isAsync);

			await Run(batch, isAsync);

			Ids(await ReadAll(third, isAsync))
				.ShouldBe(IdsAbove(5));

			ShouldRefuse(first,  ErrorHelper.Error_QueryBatch_StreamAlreadyRead, isAsync);
			ShouldRefuse(second, ErrorHelper.Error_QueryBatch_StreamAlreadyRead, isAsync);
			ShouldRefuse(third,  ErrorHelper.Error_QueryBatch_StreamAlreadyRead, isAsync);
		}

		// Decided before any row is read; SqlCe's handles are buffers and keep the rule.
		[Test]
		public async Task StreamReadModeFollowsTheRun([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlCe)] string context, [Values] bool isAsync)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			await using var batch = db.CreateQueryBatch();

			var handle = batch.AddStreamRequest(() => items.OrderBy(i => i.Id));
			var ids    = new List<int>();

			await Run(batch, isAsync);

			if (isAsync)
			{
				ShouldRefuse(handle, ErrorHelper.Error_QueryBatch_StreamWrongMode);

				await foreach (var item in handle)
				{
					ids.Add(item.Id);
				}
			}
			else
			{
				Assert.That(
					() => handle.GetAsyncEnumerator(),
					Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_StreamWrongMode));

				// AsAsyncEnumerable checks the mode when it is enumerated.
				await using var rows = handle
					.AsAsyncEnumerable()
					.GetAsyncEnumerator();

				await Assert.ThatAsync(
					async () => await rows.MoveNextAsync(),
					Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_StreamWrongMode));

				foreach (var item in handle)
				{
					ids.Add(item.Id);
				}
			}

			ids.ShouldBe(OrderedSeedIds());
		}

		sealed class OpenCounter : ConnectionInterceptor
		{
			public int Opened;

			public override void ConnectionOpened(ConnectionEventData eventData, DbConnection connection)
			{
				Opened++;
			}

			public override Task ConnectionOpenedAsync(ConnectionEventData eventData, DbConnection connection, CancellationToken cancellationToken)
			{
				Opened++;
				return Task.CompletedTask;
			}
		}

		// A DataContext opens a connection per query and keeps the one a combined batch's unread stream holds: SQLite
		// combines; SqlCe runs each stream inside Execute and holds nothing after it.
		[Test]
		public async Task StreamReleasesTheConnection([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlCe)] string context)
		{
			using var setup = GetDataContext(context);
			using var items = setup.CreateLocalTable(BatchItem.Seed);

			var counter = new OpenCounter();
			var db      = new DataContext(new DataOptions()
				.UseConfiguration(context)
				.UseInterceptor(counter));

			var combined = db.UsesCombinedQueryBatch();
			var batch    = db.CreateQueryBatch();
			var handle   = batch.AddStreamRequest(() => db
				.GetTable<BatchItem>()
				.OrderBy(i => i.Id));

			batch.Execute();

			var afterExecute = counter.Opened;

			db.GetTable<BatchItem>()
				.Count()
				.ShouldBe(BatchItem.Seed.Length);

			var refusal = combined ? ErrorHelper.Error_QueryBatch_StreamsOpen : ErrorHelper.Error_QueryBatch_AlreadyExecuted;

			Assert.That(() => batch.AddRequest(() => 1), Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(refusal));
			Assert.That(() => batch.AddRequest(() => 1, _ => { }), Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(refusal));
			Assert.That(
				() => batch.AddStreamRequest(() => items.OrderBy(i => i.Id)),
				Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(refusal));
			Assert.That(
				() => batch.AddStreamRequest(() => items.OrderBy(i => i.Id), _ => { }),
				Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(refusal));
			Assert.That(batch.Execute, Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(refusal));
			await Assert.ThatAsync(() => batch.ExecuteAsync(), Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(refusal));
			counter.Opened.ShouldBe(combined ? afterExecute : afterExecute + 1);

			handle.AsEnumerable()
				.Count()
				.ShouldBe(BatchItem.Seed.Length);

			var afterRead = counter.Opened;

			db.GetTable<BatchItem>()
				.Count()
				.ShouldBe(BatchItem.Seed.Length);
			counter.Opened.ShouldBe(afterRead + 1);

			// A batch disposed after its context releases nothing more and does not throw.
			var second = db.CreateQueryBatch();
			var unread = second.AddStreamRequest(() => db
				.GetTable<BatchItem>()
				.OrderBy(i => i.Id));

			second.Execute();
			db.Dispose();
			second.Dispose();

			if (combined)
				ShouldRefuse(unread, ErrorHelper.Error_QueryBatch_StreamClosed);
		}

		// With callbacks only, no handle ends the reading: the last callback's rows release the reader inside Execute. A
		// DataContext opens a connection per query, which shows it; only the combined route (SQLite) holds a reader.
		[Test]
		public async Task CallbackBatchReleasesTheConnection([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			using var setup = GetDataContext(context);
			using var items = setup.CreateLocalTable(BatchItem.Seed);

			var counter = new OpenCounter();

			using var db = new DataContext(new DataOptions()
				.UseConfiguration(context)
				.UseInterceptor(counter));

			var rows  = new List<int>();
			var batch = db.CreateQueryBatch();

			batch.AddStreamRequest(
				() => db
					.GetTable<BatchItem>()
					.OrderBy(i => i.Id),
				item => rows.Add(item.Id));

			await Run(batch, isAsync);

			var afterExecute = counter.Opened;

			db.GetTable<BatchItem>()
				.Count()
				.ShouldBe(BatchItem.Seed.Length);
			counter.Opened.ShouldBe(afterExecute + 1);
			rows.ShouldBe(OrderedSeedIds());
		}

		// An entity First that finds nothing empties the batch row, which the batch's own Single refuses: no stream took the
		// reader, so the failed run releases it. A DataContext opens a connection per query, which shows it; SQLite combines.
		[Test]
		public async Task EmptyBatchRowReleasesTheReader([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			using var setup = GetDataContext(context);
			using var items = setup.CreateLocalTable(BatchItem.Seed);

			var counter = new OpenCounter();

			using var db = new DataContext(new DataOptions()
				.UseConfiguration(context)
				.UseInterceptor(counter));

			var batch = db.CreateQueryBatch();
			var first = batch.AddRequest(() => db
				.GetTable<BatchItem>()
				.First(i => i.Id > 100));

			batch.AddStreamRequest(() => db
				.GetTable<BatchItem>()
				.OrderBy(i => i.Id));

			var error = await RunAndFail(batch, isAsync);

			error.ShouldBeOfType<InvalidOperationException>();

			var afterFailure = counter.Opened;

			db.GetTable<BatchItem>()
				.Count()
				.ShouldBe(BatchItem.Seed.Length);
			counter.Opened.ShouldBe(afterFailure + 1);
		}

		// A handle read part-way cannot go on once a later one is read, even when it stands at its last row: SQLite reads both
		// from the batch's reader, SqlCe from buffers, and both refuse it the same way.
		[Test]
		public async Task PartlyReadHandleStopsAtALaterOne([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlCe)] string context, [Values] bool isAsync, [Values] bool atLastRow)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			await using var batch = db.CreateQueryBatch();

			var first  = batch.AddStreamRequest(() => items.OrderBy(i => i.Id));
			var second = batch.AddStreamRequest(() => items
				.Where(i => i.Id > 5)
				.OrderBy(i => i.Id));

			await Run(batch, isAsync);

			var rowsRead = atLastRow ? BatchItem.Seed.Length : 1;

			Exception error;

			if (isAsync)
			{
				await using var firstRows = first.GetAsyncEnumerator();

				for (var k = 0; k < rowsRead; k++)
				{
					var moved = await firstRows.MoveNextAsync();

					moved.ShouldBeTrue();
				}

				(await ReadAll(second, isAsync))
					.Select(i => i.Id)
					.ToArray()
					.ShouldBe(IdsAbove(5));
				error = await Shouldly.Should.ThrowAsync<InvalidOperationException>(async () => await firstRows.MoveNextAsync());
			}
			else
			{
				using var firstRows = first.GetEnumerator();

				for (var k = 0; k < rowsRead; k++)
				{
					var moved = firstRows.MoveNext();

					moved.ShouldBeTrue();
				}

				(await ReadAll(second, isAsync))
					.Select(i => i.Id)
					.ToArray()
					.ShouldBe(IdsAbove(5));
				error = Shouldly.Should.Throw<InvalidOperationException>(() => firstRows.MoveNext());
			}

			error.Message.ShouldBe(ErrorHelper.Error_QueryBatch_StreamAlreadyRead);
		}

		// An enumerator disposed before its first move takes nothing: an earlier handle is not skipped, and the handle itself
		// is read afterwards. SQLite reads from the batch's reader, SqlCe from buffers.
		[Test]
		public async Task UnmovedEnumeratorTakesNothing([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlCe)] string context, [Values] bool isAsync)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			await using var batch = db.CreateQueryBatch();

			var first  = batch.AddStreamRequest(() => items.OrderBy(i => i.Id));
			var second = batch.AddStreamRequest(() => items
				.Where(i => i.Id > 5)
				.OrderBy(i => i.Id));

			await Run(batch, isAsync);

			if (isAsync)
			{
				var unmoved = second.GetAsyncEnumerator();

				await unmoved.DisposeAsync();
			}
			else
			{
				var unmoved = second.GetEnumerator();

				unmoved.Dispose();
			}

			(await ReadAll(first, isAsync))
				.Select(i => i.Id)
				.ToArray()
				.ShouldBe(OrderedSeedIds());
			(await ReadAll(second, isAsync))
				.Select(i => i.Id)
				.ToArray()
				.ShouldBe(IdsAbove(5));
		}

		// A batch disposed while a handle reads from its reader closes it: the enumeration stops at its next row with the
		// closed text, not with the reader's own error. SQLite combines; where the batch buffers its handles it holds nothing
		// after Execute and Dispose leaves them readable (StreamReleasesTheConnection).
		[Test]
		public async Task HandleStopsWhenItsBatchIsDisposed([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var batch  = db.CreateQueryBatch();
			var handle = batch.AddStreamRequest(() => items.OrderBy(i => i.Id));

			await Run(batch, isAsync);

			Exception error;

			if (isAsync)
			{
				await using var rows = handle.GetAsyncEnumerator();

				var moved = await rows.MoveNextAsync();

				moved.ShouldBeTrue();
				await batch.DisposeAsync();
				error = await Shouldly.Should.ThrowAsync<InvalidOperationException>(async () => await rows.MoveNextAsync());
			}
			else
			{
				using var rows = handle.GetEnumerator();

				var moved = rows.MoveNext();

				moved.ShouldBeTrue();
				batch.Dispose();
				error = Shouldly.Should.Throw<InvalidOperationException>(() => rows.MoveNext());
			}

			error.Message.ShouldBe(ErrorHelper.Error_QueryBatch_StreamClosed);
		}

		// A handle read whose token is cancelled ends the batch on both routes, before its first row, between rows and after
		// its last row: the read throws and the handles not read yet are closed.
		[Test]
		public async Task CancelledHandleReadClosesTheBatch(
			// SQLite, SQL Server and PostgreSQL read from the batch's reader (the servers in CI), SqlCe from buffers.
			[IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllPostgreSQL, TestProvName.AllSqlCe)] string context,
			// The rows read before the token is cancelled: none, one, every seeded row.
			[Values(0, 1, 10)] int rowsRead,
			[Values] bool asEnumerable)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			await using var batch = db.CreateQueryBatch();

			var first  = batch.AddStreamRequest(() => items.OrderBy(i => i.Id));
			var second = batch.AddStreamRequest(() => items.OrderBy(i => i.Id));

			await batch.ExecuteAsync();

			using var cancellation = new CancellationTokenSource();

			await using var rows = asEnumerable
				? first
					.AsAsyncEnumerable(cancellation.Token)
					.GetAsyncEnumerator()
				: first.GetAsyncEnumerator(cancellation.Token);

			var ids = OrderedSeedIds();

			for (var k = 0; k < rowsRead; k++)
			{
				var moved = await rows.MoveNextAsync();

				moved.ShouldBeTrue();
				rows.Current.Id.ShouldBe(ids[k]);
			}

			cancellation.Cancel();

			await Assert.ThatAsync(async () => await rows.MoveNextAsync(), Throws.InstanceOf<OperationCanceledException>());
			ShouldRefuse(second, ErrorHelper.Error_QueryBatch_StreamClosed);
			ShouldRefuse(second, ErrorHelper.Error_QueryBatch_StreamClosed, isAsync: true);
		}

		// A handle becomes readable once the execution has returned: a stream callback and a setter of the same batch are
		// refused with the being-executed text, and the handle then reads every row. Decided by the batch, so the routes
		// agree; SQLite combines, SqlCe does not.
		[Test]
		public async Task HandleCannotBeReadDuringExecute([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlCe)] string context, [Values] bool isAsync)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(BatchItem.Seed);

			await using var batch = db.CreateQueryBatch();

			QueryBatchStream<BatchItem>? handle = null;

			Exception? fromCallback = null;
			Exception? fromSetter   = null;

			batch.AddStreamRequest(
				() => items.OrderBy(i => i.Id),
				_ => fromCallback ??= TryTake(handle!, isAsync));

			handle = batch.AddStreamRequest(() => items
				.Where(i => i.Id > 5)
				.OrderBy(i => i.Id));

			batch.AddRequest(() => items.Count(), _ => fromSetter = TryTake(handle!, isAsync));

			await Run(batch, isAsync);

			fromCallback.ShouldNotBeNull();
			fromCallback.Message.ShouldBe(ErrorHelper.Error_QueryBatch_Running);
			fromSetter.ShouldNotBeNull();
			fromSetter.Message.ShouldBe(ErrorHelper.Error_QueryBatch_Running);
			(await ReadAll(handle, isAsync))
				.Select(i => i.Id)
				.ToArray()
				.ShouldBe(IdsAbove(5));
		}

		// Takes the handle's enumerator the way the batch ran and returns the refusal, if any.
		static Exception? TryTake<T>(QueryBatchStream<T> stream, bool isAsync)
		{
			try
			{
				if (isAsync)
					_ = stream.GetAsyncEnumerator();
				else
					_ = stream.GetEnumerator();

				return null;
			}
			catch (InvalidOperationException ex)
			{
				return ex;
			}
		}

		[Test]
		public void StreamBeforeANestedCollectionStaysOneCommand(
			// A batch combines with the Default strategy whatever is configured or marked on a part; a stream added before a
			// nested collection keeps the run combined. SQLite combines.
			[IncludeDataSources(TestProvName.AllSQLite)] string context,
			[Values(EagerLoadingStrategy.KeyedQuery, EagerLoadingStrategy.CteUnion)] EagerLoadingStrategy strategy,
			[Values] bool asMarker)
		{
			var trace  = new CommandTrace();
			var traced = Traced(trace);

			using var db = GetDataContext(context, o => asMarker
				? traced(o)
				: traced(o)
					.UseDefaultEagerLoadingStrategy(strategy));

			using var items  = db.CreateLocalTable(BatchItem.Seed);
			using var groups = db.CreateLocalTable(BatchGroup.Seed);

			using var batch = db.CreateQueryBatch();

			var counts = groups
				.OrderBy(g => g.Id)
				.Select(g => new
				{
					g.Id,
					Count = items
						.Where(i => i.GroupId == g.Id)
						.ToList()
						.Count,
				});

			if (asMarker)
				counts = strategy == EagerLoadingStrategy.KeyedQuery ? counts.WithKeyedLoadStrategy() : counts.WithUnionLoadStrategy();

			var handle = batch.AddStreamRequest(() => items.OrderBy(i => i.Id));
			var nested = batch.AddRequest(() => counts.ToList());

			trace.Reset();
			batch.Execute();

			trace.Readers.ShouldBe(1);
			nested.Value.Count.ShouldBe(BatchGroup.Seed.Length);
			handle.AsEnumerable()
				.Select(i => i.Id)
				.ToArray()
				.ShouldBe(OrderedSeedIds());
		}

		// Leaving the last handle early (First, a break) closes its enumerator, which releases the batch's reader; a
		// DataContext shows it, SQLite combines.
		[Test]
		public async Task LastHandleLeftEarlyReleasesTheConnection([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			using var setup = GetDataContext(context);
			using var items = setup.CreateLocalTable(BatchItem.Seed);

			var counter = new OpenCounter();

			using var db = new DataContext(new DataOptions()
				.UseConfiguration(context)
				.UseInterceptor(counter));

			var batch  = db.CreateQueryBatch();
			var handle = batch.AddStreamRequest(() => db
				.GetTable<BatchItem>()
				.OrderBy(i => i.Id));

			await Run(batch, isAsync);

			var firstRow = await ReadFirst(handle, isAsync);

			firstRow.Id.ShouldBe(1);

			var afterFirst = counter.Opened;

			db.GetTable<BatchItem>()
				.Count()
				.ShouldBe(BatchItem.Seed.Length);
			counter.Opened.ShouldBe(afterFirst + 1);
			Assert.That(
				() => batch.AddRequest(() => 1),
				Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_AlreadyExecuted));
		}

		// A batch with a collection opens a read transaction (ReadsInOneTransaction); one with a stream reads while the
		// caller's code runs, so it opens none.
		[Test]
		public void StreamBatchOpensNoTransaction([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllPostgreSQL)] string context)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var rows  = new List<int>();
			var batch = db.CreateQueryBatch();
			var page  = batch.AddRequest(() => items
				.OrderBy(i => i.Id)
				.Take(2)
				.ToList());

			batch.AddStreamRequest(() => items.OrderBy(i => i.Id), item => rows.Add(item.Id));

			trace.Reset();
			batch.Execute();

			trace.Begins.ShouldBe(0);
			Ids(page.Value)
				.ShouldBe(PageIds(0, 2));
			rows.ShouldBe(OrderedSeedIds());
		}

		// Read the way the batch ran.
		static async Task<List<T>> ReadAll<T>(QueryBatchStream<T> stream, bool isAsync)
		{
			var rows = new List<T>();

			if (isAsync)
			{
				await foreach (var row in stream)
				{
					rows.Add(row);
				}
			}
			else
			{
				foreach (var row in stream)
				{
					rows.Add(row);
				}
			}

			return rows;
		}

		// The first row, leaving the enumeration there.
		static async Task<T> ReadFirst<T>(QueryBatchStream<T> stream, bool isAsync)
		{
			if (isAsync)
			{
				await foreach (var row in stream)
				{
					return row;
				}
			}
			else
			{
				foreach (var row in stream)
				{
					return row;
				}
			}

			throw new InvalidOperationException("The stream has no row.");
		}

		static async Task<Exception> RunAndFail(QueryBatch batch, bool isAsync)
		{
			return isAsync
				? await Shouldly.Should.ThrowAsync<Exception>(() => batch.ExecuteAsync())
				: Shouldly.Should.Throw<Exception>(batch.Execute);
		}

		// A failure before the results are set leaves the batch Pending; one after them ends the run with no setter run and
		// every unread stream closed.
		[Test]
		public async Task StreamFailuresFollowTheDeliveryRule(
			// SQLite combines, SqlCe runs each stream as its own query; SQL Server and PostgreSQL report a missing table at its
			// own result set (CI).
			[IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllPostgreSQL, TestProvName.AllSqlCe)] string context,
			[Values] bool isAsync)
		{
			using var db    = GetDataContext(context, Traced(new CommandTrace()));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			db.DropTable<BatchLater>(throwExceptionIfNotExists: false);

			var combined = db.UsesCombinedQueryBatch();

			// A strict First of the batch row: nothing delivered, Pending, and a retry streams.
			var rows   = new List<int>();
			var strict = db.CreateQueryBatch();
			var first  = strict.AddRequest(() => items
				.Where(i => i.Id > 100)
				.Select(i => i.Id)
				.First());

			strict.AddStreamRequest(() => items.OrderBy(i => i.Id), item => rows.Add(item.Id));

			var pending = strict.AddStreamRequest(() => items.OrderBy(i => i.Id));

			var strictError = await RunAndFail(strict, isAsync);

			strictError.ShouldBeOfType<InvalidOperationException>();
			rows.ShouldBeEmpty();
			ShouldRefuse(pending, ErrorHelper.Error_QueryBatch_StreamNotReady);

			items.Insert(() => new BatchItem { Id = 101, GroupId = 1 });

			await Run(strict, isAsync);

			first.Value.ShouldBe(101);
			rows.Count.ShouldBe(BatchItem.Seed.Length + 1);
			await strict.DisposeAsync();

			// A callback that throws on its second row: the results are set, no setter runs, the handle is closed.
			var setters  = 0;
			var throwing = db.CreateQueryBatch();
			var total    = throwing.AddRequest(() => items.Count());

			throwing.AddRequest(() => items.Count(), _ => setters++);
			throwing.AddStreamRequest(
				() => items.OrderBy(i => i.Id),
				item =>
				{
					if (item.Id == 2)
						throw new InvalidOperationException("The second row.");
				});

			var closed = throwing.AddStreamRequest(() => items.OrderBy(i => i.Id));

			var throwingError = await RunAndFail(throwing, isAsync);

			throwingError.Message.ShouldBe("The second row.");
			total.Value.ShouldBe(BatchItem.Seed.Length + 1);
			setters.ShouldBe(0);
			ShouldRefuse(closed, ErrorHelper.Error_QueryBatch_StreamClosed);
			Assert.That(
				throwing.Execute,
				Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_AlreadyExecuted));

			// A handle stream over a missing table: combined, the setters have run and the enumeration fails, closing the
			// handle after it; otherwise Execute fails before the setters. Either way the failure is the provider's, not a
			// refusal of the batch or the stream.
			var missing    = db.CreateQueryBatch();
			var missingSet = 0;

			missing.AddRequest(() => items.Count(), _ => missingSet++);

			var broken = missing.AddStreamRequest(() => db.GetTable<BatchLater>());
			var after  = missing.AddStreamRequest(() => items.OrderBy(i => i.Id));

			Exception missingError;

			if (combined)
			{
				await Run(missing, isAsync);

				missingSet.ShouldBe(1);
				missingError = await Shouldly.Should.ThrowAsync<Exception>(() => ReadAll(broken, isAsync));
			}
			else
			{
				missingError = await RunAndFail(missing, isAsync);

				missingSet.ShouldBe(0);
			}

			missingError.ShouldNotBeAssignableTo<InvalidOperationException>();
			missingError.ShouldNotBeAssignableTo<LinqToDBException>();
			ShouldRefuse(after, ErrorHelper.Error_QueryBatch_StreamClosed);
		}

		// Statements past the provider's group take one more command: the streams after the batch row land in it.
		[Test]
		public async Task StreamsPastTheStatementLimit([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var limit = db.SqlProviderFlags.MaxStatementsPerCombinedGroup;

			await using var batch = db.CreateQueryBatch();

			// One collection per statement of the group, beside the batch row: the group is full before the streams.
			for (var k = 1; k < limit; k++)
			{
				var id = k;

				batch.AddRequest(() => items
					.Where(i => i.Id >= id)
					.Select(i => i.Id)
					.ToList());
			}

			var rows = new List<int>();

			batch.AddStreamRequest(() => items.OrderBy(i => i.Id), item => rows.Add(item.Id));

			var handle = batch.AddStreamRequest(() => items.OrderBy(i => i.Id));

			trace.Reset();
			await Run(batch, isAsync);

			var handleIds = (await ReadAll(handle, isAsync))
				.Select(i => i.Id)
				.ToList();

			rows.ShouldBe(OrderedSeedIds());
			handleIds.ShouldBe(OrderedSeedIds());
			trace.Readers.ShouldBe(2);
		}

		// The values a stream reads are those of Execute: bound before the batch row where it combines (SQLite), read by a
		// query run inside Execute elsewhere (SqlCe); a hint added afterwards stays pending.
		[Test]
		public void StreamReadsTheValuesOfExecute([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllSqlCe)] string context)
		{
			using var db    = GetDataContext(context, Traced(new CommandTrace()));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var minId = 5;

			using var batch = db.CreateQueryBatch();

			var handle = batch.AddStreamRequest(() => items
				.Where(i => i.Id > minId)
				.OrderBy(i => i.Id));

			batch.Execute();

			minId = 0;
			db.NextQueryHints.Add("-- stream hint");

			handle.AsEnumerable()
				.Select(i => i.Id)
				.ToArray()
				.ShouldBe(IdsAbove(5));
			db.NextQueryHints.ShouldBe(["-- stream hint"]);

			db.NextQueryHints.Clear();
		}

		[Test]
		public void StreamKindsKeepTheirOrder(
			// Callbacks precede handles in the command whatever the add order. On SqlCe, where nothing combines, the configured
			// KeyedQuery and CteUnion strategies keep the buffered collection and leave the streams alone.
			[IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlCe)] string context,
			[Values] EagerLoadingStrategy strategy)
		{
			using var db    = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			using var batch = db.CreateQueryBatch();

			var page  = batch.AddRequest(() => items
				.OrderBy(i => i.Id)
				.Take(3)
				.ToList());
			var a     = batch.AddStreamRequest(() => items.OrderBy(i => i.Id));
			var rowsB = new List<int>();

			batch.AddStreamRequest(() => items.OrderBy(i => i.Id), item => rowsB.Add(item.Id));

			var c = batch.AddStreamRequest(() => items
				.Where(i => i.Id > 5)
				.OrderBy(i => i.Id));

			batch.Execute();

			rowsB.ShouldBe(OrderedSeedIds());
			Ids(page.Value)
				.ShouldBe(PageIds(0, 3));
			a.AsEnumerable()
				.Select(i => i.Id)
				.ToArray()
				.ShouldBe(OrderedSeedIds());
			c.AsEnumerable()
				.Select(i => i.Id)
				.ToArray()
				.ShouldBe(IdsAbove(5));
		}

		// Refused before any row is delivered: a collection inside a stream part while the batch is built, a client-side
		// sequence by the marker when it is evaluated. One provider shows both.
		[Test]
		public async Task StreamPartsThatCannotStreamAreRefused([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db     = GetDataContext(context);
			using var items  = db.CreateLocalTable(BatchItem.Seed);
			using var groups = db.CreateLocalTable(BatchGroup.Seed);

			var nested = db.CreateQueryBatch();

			nested.AddStreamRequest(() => groups.Select(g => new
			{
				g.Id,
				Items = items
					.Where(i => i.GroupId == g.Id)
					.ToList(),
			}));

			Assert.That(
				nested.Execute,
				Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_StreamCollectionPart));
			await Assert.ThatAsync(
				() => nested.ExecuteAsync(),
				Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_StreamCollectionPart));

			var list   = new[] { 1, 2, 3 };
			var client = db.CreateQueryBatch();
			var total  = client.AddRequest(() => items.Count());

			client.AddStreamRequest(() => list.AsQueryable());

			Assert.That(
				client.Execute,
				Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_StreamClientPart));
			await Assert.ThatAsync(
				() => client.ExecuteAsync(),
				Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_StreamClientPart));
			Assert.That(
				() => total.Value,
				Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo(ErrorHelper.Error_QueryBatch_NotExecuted));
		}

		static int ClientMinId(ITestDataContext db)
		{
			return db.Person is null ? 0 : 1;
		}

		// The engine reads a captured context of the batch's configuration as the query's root, beside a collection part too.
		// Traced keeps the remote pair out of the baselines.
		[Test, QueryCacheTest]
		public void PartsReadThroughACapturedContext([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, Traced(new CommandTrace()));

			var batch    = db.CreateQueryBatch();
			var count    = Receive(batch, () => db.Person.Count());
			var table    = Receive(batch, () => db
				.GetTable<Person>()
				.Count(p => p.ID > 1));
			var nested   = Receive(batch, () => db.Parent.Count(p => db.Child.Any(c => c.ParentID == p.ParentID)));
			var rows     = Receive(batch, () => db.Person
				.OrderBy(p => p.ID)
				.Select(p => p.ID)
				.ToList());
			var helper   = Receive(batch, () => db.Person.Count(p => p.ID > ClientMinId(db)));
			var extended = Receive(batch, () => db
				.PersonAfter(1)
				.Count());

			batch.Execute();

			count.Value.ShouldBe(db.Person.Count());
			table.Value.ShouldBe(db.Person.Count(p => p.ID > 1));
			nested.Value.ShouldBe(db.Parent.Count(p => db.Child.Any(c => c.ParentID == p.ParentID)));
			rows.Value.ShouldBe(db.Person
				.OrderBy(p => p.ID)
				.Select(p => p.ID)
				.ToList());
			helper.Value.ShouldBe(db.Person.Count(p => p.ID > 1));
			extended.Value.ShouldBe(db.Person.Count(p => p.ID > 1));

			IDataContext wideContext = db;

			var wide      = db.CreateQueryBatch();
			var wideCount = Receive(wide, () => wideContext
				.GetTable<Person>()
				.Count());

			wide.Execute();

			wideCount.Value.ShouldBe(count.Value);

			// A captured argument of a method over the context is read on every run, also on a cache hit.
			int After(int id)
			{
				var after = db.CreateQueryBatch();
				var read  = Receive(after, () => db
					.PersonAfter(id)
					.Count());
				var all   = Receive(after, () => db.Person.ToList());

				after.Execute();

				all.Value.Count.ShouldBe(count.Value);

				return read.Value;
			}

			After(1)
				.ShouldBe(db.Person.Count(p => p.ID > 1));

			var misses = Query<(int, List<Person>)>.CacheMissCount;

			After(3)
				.ShouldBe(db.Person.Count(p => p.ID > 3));
			Query<(int, List<Person>)>.CacheMissCount.ShouldBe(misses);
		}

		sealed class PersonConnection(string configuration) : TestDataConnection(configuration)
		{
			public int MinId { get; set; }

			public IQueryable<Person> PersonAfter(int id)
			{
				return Person.Where(p => p.ID > id);
			}
		}

		// Instance members of a typed connection; a direct context, since a remote one is not a DataConnection.
		[Test]
		public void PartsReadThroughATypedContext([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var one   = new PersonConnection(context) { MinId = 1 };
			using var three = new PersonConnection(context) { MinId = 3 };

			static int AboveMinId(PersonConnection dataContext)
			{
				var batch = dataContext.CreateQueryBatch();
				var read  = Receive(batch, () => dataContext.Person.Count(p => p.ID > dataContext.MinId));
				var all   = Receive(batch, () => dataContext.Person.ToList());

				batch.Execute();

				all.Value.ShouldNotBeEmpty();

				return read.Value;
			}

			AboveMinId(one)
				.ShouldBe(one.Person.Count(p => p.ID > 1));
			AboveMinId(three)
				.ShouldBe(three.Person.Count(p => p.ID > 3));

			var methodBatch = one.CreateQueryBatch();
			var method      = Receive(methodBatch, () => one
				.PersonAfter(2)
				.Count());
			var all         = Receive(methodBatch, () => one.Person.ToList());

			methodBatch.Execute();

			method.Value.ShouldBe(one.Person.Count(p => p.ID > 2));
			all.Value.ShouldNotBeEmpty();
		}

		// A queryable part is loaded with the batch, as a collection; SQLite (concat) and SQL Server (DbBatch) combine it.
		[Test]
		public void QueryablePartReadsInsideTheBatch([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlServer)] string context)
		{
			var trace = new CommandTrace();

			using var db    = GetDataContext(context, Traced(trace));
			using var items = db.CreateLocalTable(BatchItem.Seed);

			var batch = db.CreateQueryBatch();
			var total = Receive(batch, () => items.Count());
			var rows  = Receive(batch, () => items.Where(i => i.Id < 3));

			trace.Reset();
			batch.Execute();

			trace.Readers.ShouldBe(db.UsesCombinedQueryBatch() ? 1 : 2);

			trace.Reset();

			total.Value.ShouldBe(BatchItem.Seed.Length);
			Ids(rows.Value)
				.ShouldBe([1, 2], ignoreOrder: true);
			trace.Readers.ShouldBe(0);
		}
	}

	// A method over the context that a batch part calls on a captured context.
	static class QueryBatchContextExtensions
	{
		public static IQueryable<Person> PersonAfter(this ITestDataContext db, int id)
		{
			return db.Person.Where(p => p.ID > id);
		}
	}
}
