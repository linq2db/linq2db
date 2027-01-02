using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider.Oracle;
using LinqToDB.Interceptors;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.DataProvider.Informix;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.DataProvider;
using Tests.Model;

namespace Tests.xUpdate
{
	[TestFixture]
	public class BulkCopyTests : TestBase
	{
		// TODO: update Sybase.sql to use proper type for identity. now it uses INT for most of tables, which
		// is silently treated as non-identity field
		[Table("KeepIdentityTest", Configuration = ProviderName.DB2)]
		[Table("KeepIdentityTest", Configuration = ProviderName.Sybase)]
		[Table("KeepIdentityTest", Configuration = ProviderName.MySql)]
		[Table("AllTypes")]
		public class TestTable1
		{
			[Column(Configuration = ProviderName.ClickHouse)]
			[Column(IsIdentity = true)]
			public int ID { get; set; }

			[Column("intDataType")]
			[Column("Value", Configuration = ProviderName.DB2)]
			[Column("Value", Configuration = ProviderName.Sybase)]
			[Column("Value", Configuration = ProviderName.MySql)]
			public int Value { get; set; }
		}

		[Table("KeepIdentityTest", Configuration = ProviderName.DB2)]
		[Table("KeepIdentityTest", Configuration = ProviderName.Sybase)]
		[Table("KeepIdentityTest", Configuration = ProviderName.MySql)]
		[Table("AllTypes")]
		public class TestTable2
		{
			[Column(SkipOnInsert = true, Configuration = ProviderName.ClickHouse)]
			[Column(SkipOnInsert = true, IsIdentity = true)]
			public int ID { get; set; }

			[Column("intDataType")]
			[Column("Value", Configuration = ProviderName.DB2)]
			[Column("Value", Configuration = ProviderName.Sybase)]
			[Column("Value", Configuration = ProviderName.MySql)]
			public int Value { get; set; }
		}

		[Test]
		public async Task KeepIdentity_SkipOnInsertTrue(
			[DataSources(false, TestProvName.AllClickHouse)] string context,
			[Values                                        ] bool? keepIdentity,
			[Values                                        ] BulkCopyType copyType,
			[Values(0, 1, 2)                               ] int asyncMode) // 0 == sync, 1 == async, 2 == async with IAsyncEnumerable
		{
			if ((context == ProviderName.Sybase) && copyType == BulkCopyType.ProviderSpecific && keepIdentity != true)
				Assert.Inconclusive("Sybase native bulk copy doesn't support identity insert (despite documentation)");

			ResetAllTypesIdentity(context);

			if (context.IsAnyOf(TestProvName.AllOracleNative) && copyType == BulkCopyType.ProviderSpecific)
				Assert.Inconclusive("Oracle BulkCopy doesn't support identity triggers");

			if (context.IsAnyOf(TestProvName.AllYdb) && keepIdentity != true && copyType is BulkCopyType.ProviderSpecific or BulkCopyType.Default)
				Assert.Inconclusive("YDB bulk copy is a key-based upsert: it requires all key columns and cannot server-generate identity");

			// don't use transactions as some providers will fallback to non-provider-specific implementation then
			using var db = GetDataConnection(context);
			var lastId = db.InsertWithInt32Identity(new TestTable2());
			try
			{
				var options = new BulkCopyOptions()
				{
					KeepIdentity = keepIdentity,
					BulkCopyType = copyType
				};

				if (!await ExecuteAsync(db, context, perform, keepIdentity, copyType))
					return;

				var data = db.GetTable<TestTable2>().Where(_ => _.ID > lastId).OrderBy(_ => _.ID).ToArray();

				Assert.That(data, Has.Length.EqualTo(2));

				// oracle supports identity insert only starting from version 12c, which is not used yet for tests
				var useGenerated = keepIdentity != true
						|| context.IsAnyOf(TestProvName.AllOracle);
				using (Assert.EnterMultipleScope())
				{
					Assert.That(data[0].ID, Is.EqualTo(lastId + (!useGenerated ? 10 : 1)));
					Assert.That(data[0].Value, Is.EqualTo(200));
					Assert.That(data[1].ID, Is.EqualTo(lastId + (!useGenerated ? 20 : 2)));
					Assert.That(data[1].Value, Is.EqualTo(300));
				}

				async Task perform()
				{
					var values = new[]
							{
								new TestTable2()
								{
									ID = lastId + 10,
									Value = 200
								},
								new TestTable2()
								{
									ID = lastId + 20,
									Value = 300
								}
							};
					if (asyncMode == 0) // synchronous
					{
						db.BulkCopy(
							options,
							values);
					}
					else if (asyncMode == 1) // asynchronous
					{
						await db.BulkCopyAsync(
							options,
							values);
					}
					else // asynchronous with IAsyncEnumerable
					{
						await db.BulkCopyAsync(
							options,
							AsAsyncEnumerable(values));
					}
				}
			}
			finally
			{
				// cleanup
				db.GetTable<TestTable2>().Delete(_ => _.ID >= lastId);
			}
		}

		[Test]
		public async Task KeepIdentity_SkipOnInsertFalse(
			[DataSources(false, TestProvName.AllClickHouse)]
		                      string       context,
			[Values] bool?    keepIdentity,
			[Values]          BulkCopyType copyType,
			[Values(0, 1, 2)] int          asyncMode) // 0 == sync, 1 == async, 2 == async with IAsyncEnumerable
		{
			if ((context == ProviderName.Sybase) && copyType == BulkCopyType.ProviderSpecific && keepIdentity != true)
				Assert.Inconclusive("Sybase native bulk copy doesn't support identity insert (despite documentation)");

			if (context.IsAnyOf(TestProvName.AllYdb) && keepIdentity != true && copyType is BulkCopyType.ProviderSpecific or BulkCopyType.Default)
				Assert.Inconclusive("YDB bulk copy is a key-based upsert: it requires all key columns and cannot server-generate identity");

			ResetAllTypesIdentity(context);

			// don't use transactions as some providers will fallback to non-provider-specific implementation then
			using var db = GetDataConnection(context);
			var lastId = db.InsertWithInt32Identity(new TestTable1());
			try
			{
				var options = new BulkCopyOptions()
				{
					KeepIdentity = keepIdentity,
					BulkCopyType = copyType
				};

				if (!await ExecuteAsync(db, context, perform, keepIdentity, copyType))
					return;

				var data = db.GetTable<TestTable1>().Where(_ => _.ID > lastId).OrderBy(_ => _.ID).ToArray();

				Assert.That(data, Has.Length.EqualTo(2));

				// oracle supports identity insert only starting from version 12c, which is not used yet for tests
				var useGenerated = keepIdentity != true
						|| context.IsAnyOf(TestProvName.AllOracle);
				using (Assert.EnterMultipleScope())
				{
					Assert.That(data[0].ID, Is.EqualTo(lastId + (!useGenerated ? 10 : 1)));
					Assert.That(data[0].Value, Is.EqualTo(200));
					Assert.That(data[1].ID, Is.EqualTo(lastId + (!useGenerated ? 20 : 2)));
					Assert.That(data[1].Value, Is.EqualTo(300));
				}

				async Task perform()
				{
					var values = new[]
							{
								new TestTable1()
								{
									ID = lastId + 10,
									Value = 200
								},
								new TestTable1()
								{
									ID = lastId + 20,
									Value = 300
								}
							};
					if (asyncMode == 0) // synchronous
					{
						db.BulkCopy(
							options,
							values);
					}
					else if (asyncMode == 1) // asynchronous
					{
						await db.BulkCopyAsync(
							options,
							values);
					}
					else // asynchronous with IAsyncEnumerable
					{
						await db.BulkCopyAsync(
							options,
							AsAsyncEnumerable(values));
					}
				}
			}
			finally
			{
				// cleanup
				db.GetTable<TestTable1>().Delete(_ => _.ID >= lastId);
			}
		}

#pragma warning disable CS1998 // Async method lacks 'await' operators and will run synchronously
		private async IAsyncEnumerable<T> AsAsyncEnumerable<T>(IEnumerable<T> enumerable)
#pragma warning restore CS1998 // Async method lacks 'await' operators and will run synchronously
		{
			var enumerator = enumerable.GetEnumerator();
			while (enumerator.MoveNext())
			{
				yield return enumerator.Current;
			}
		}

		private async Task<bool> ExecuteAsync(DataConnection db, string context, Func<Task> perform, bool? keepIdentity, BulkCopyType copyType)
		{
			if (context.IsAnyOf(TestProvName.AllFirebird)
				&& keepIdentity == true
				&& (copyType    == BulkCopyType.Default
					|| copyType == BulkCopyType.MultipleRows
					|| copyType == BulkCopyType.ProviderSpecific))
			{
				await Assert.ThatAsync(async () => await perform(),
					Throws.InstanceOf<LinqToDBException>().With.Message.EqualTo("BulkCopyOptions.KeepIdentity = true is not supported by Firebird provider. If you use generators with triggers, you should disable triggers during BulkCopy execution manually."));
				return false;
			}

			bool notSupported = false;
			if (context.IsAnyOf(TestProvName.AllInformix))
			{
				notSupported = !((InformixDataProvider)db.DataProvider).Adapter.IsIDSProvider
					|| copyType == BulkCopyType.MultipleRows;
			}

			// RowByRow right now uses DataConnection.Insert which doesn't support identity insert
			if ((copyType       == BulkCopyType.RowByRow
					|| context.IsAnyOf(TestProvName.AllAccess)
					|| notSupported
					|| (context.IsAnyOf(TestProvName.AllSapHana)
						&& (copyType == BulkCopyType.MultipleRows || copyType == BulkCopyType.Default))
					|| (context.IsAnyOf(ProviderName.SapHanaOdbc) && copyType == BulkCopyType.ProviderSpecific))
				&& keepIdentity == true)
			{
				await Assert.ThatAsync(async () => await perform(),
					Throws.InstanceOf<LinqToDBException>().With.Message.EqualTo("BulkCopyOptions.KeepIdentity = true is not supported by BulkCopyType.RowByRow mode"));
				return false;
			}

			await perform();
			return true;
		}

		[Table("BulkCopyIdentityInsertLeak")]
		sealed class IdentityInsertLeak
		{
			[PrimaryKey, Identity] public int     Id    { get; set; }
			[Column              ] public string? Value { get; set; }
		}

		public enum IdentityInsertLeakTransaction
		{
			None,
			Transaction,
			// the duplicate key error rolls the transaction back on the server
			XactAbortTransaction,
		}

		// MultipleRows with KeepIdentity turns IDENTITY_INSERT on for the copy; a failed insert must not leave it on for
		// the session, or every later insert relying on the identity fails. SQL Server and SQL CE are the providers that
		// emit SET IDENTITY_INSERT for it.
		[Test]
		public async Task KeepIdentity_MultipleRowsFailure_ResetsIdentityInsert(
			[IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllSqlCe)] string context,
			[Values(0, 1, 2)] int asyncMode, // 0 == sync, 1 == async, 2 == async with IAsyncEnumerable
			[Values] IdentityInsertLeakTransaction transaction)
		{
			if (transaction == IdentityInsertLeakTransaction.XactAbortTransaction && context.IsAnyOf(TestProvName.AllSqlCe))
				Assert.Ignore("SQL CE has no XACT_ABORT");

			using var db    = GetDataConnection(context);
			using var table = db.CreateLocalTable<IdentityInsertLeak>();

			if (transaction == IdentityInsertLeakTransaction.XactAbortTransaction)
				db.Execute("SET XACT_ABORT ON");

			if (transaction != IdentityInsertLeakTransaction.None)
				db.BeginTransaction();

			var options = new BulkCopyOptions { BulkCopyType = BulkCopyType.MultipleRows, KeepIdentity = true };

			// duplicate primary key
			var rows = new[]
			{
				new IdentityInsertLeak { Id = 10, Value = "a" },
				new IdentityInsertLeak { Id = 10, Value = "b" },
			};

			switch (asyncMode)
			{
				case 0:
					Assert.That(() => table.BulkCopy(options, rows), Throws.InstanceOf<DbException>());
					break;
				case 1:
					await Assert.ThatAsync(() => table.BulkCopyAsync(options, rows), Throws.InstanceOf<DbException>());
					break;
				default:
					await Assert.ThatAsync(() => table.BulkCopyAsync(options, AsAsyncEnumerable(rows)), Throws.InstanceOf<DbException>());
					break;
			}

			if (transaction != IdentityInsertLeakTransaction.None)
				db.RollbackTransaction();

			if (transaction == IdentityInsertLeakTransaction.XactAbortTransaction)
				db.Execute("SET XACT_ABORT OFF");

			table.Insert(() => new IdentityInsertLeak { Value = "after" });

			table
				.Count(r => r.Value == "after")
				.ShouldBe(1);
		}

		// DB2:
		[Test]
		public void ReuseOptionTest([DataSources(false, ProviderName.DB2)] string context)
		{
			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			using (db.BeginTransaction())
			{
				var options = GetDefaultBulkCopyOptions(context);

				db.Parent.BulkCopy(options, new[] { new Parent { ParentID = 111001 } });
				db.Child .BulkCopy(options, new[] { new Child { ParentID = 111001 } });
			}
		}

		// ClickHouse: parameters support not implemented (yet?)
		[Test]
		public void UseParametersTest([DataSources(false, TestProvName.AllClickHouse)] string context)
		{
			using var db = new TestDataConnection(context);
			using var _ = new RestoreBaseTables(db);
			using var tr = db.BeginTransaction();
			var options = new BulkCopyOptions(){ UseParameters = true, MaxBatchSize = 50, BulkCopyType = BulkCopyType.MultipleRows };
			var start   = 111001;

			var rowsToInsert = Enumerable.Range(start, 149)
				.Select(r => new Parent() {ParentID = r, Value1 = r-start}).ToList();

			db.Parent.BulkCopy(options, rowsToInsert);

			Assert.That(db.Parent.Where(r =>
					r.ParentID >= rowsToInsert[0].ParentID && r.ParentID <= rowsToInsert.Last().ParentID).Count(), Is.EqualTo(rowsToInsert.Count));
		}

		[Table]
		public class SimpleBulkCopyTable
		{
			[PrimaryKey] public int Id { get; set; }
		}

		[Table]
		public class WideBulkCopyTable
		{
			[PrimaryKey]           public int     Id    { get; set; }
			[Column(Length = 200)] public string? Value { get; set; }
		}

		// MaxSqlLengthForBatch is honored in shared BasicBulkCopy code, so it does not need the whole provider
		// matrix. These three cover every distinct statement shape the splitter has to survive:
		//   SQLite     - MultipleRowsCopy1, plain INSERT INTO ... VALUES (row), (row) (same path as SqlServer/MySql/ClickHouse)
		//   PostgreSQL - MultipleRowsCopy1 plus a GetMultipleRowsSuffix (ON CONFLICT DO NOTHING, which only
		//                ConflictAction.Ignore turns on) that must be re-emitted on every batch.
		//                9.5+ only: ON CONFLICT does not exist before that, and this test always asks for it
		//   Firebird   - MultipleRowsCopy2 (SELECT ... UNION ALL) and the only provider with Cast*OnUnionAll,
		//                where the first row of each batch renders differently from the rest
		// Oracle has its own coverage in OracleTests.BulkCopyMultipleRowsCrossesSqlLengthLimit.
		[Test]
		[NoBaselines("generated statement volume is the subject of the test")]
		public void MaxSqlLengthForBatchSplitsStatements(
			[IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllPostgreSQL95Plus, TestProvName.AllFirebird)] string context,
			[Values]                                                                                                 bool   useParameters,
			[Values]                                                                                                 bool   viaDataOptions)
		{
			const int maxSqlLength = 4096;
			const int rowCount     = 1000;
			const int valueLength  = 200;

			var       queries = new SaveQueriesInterceptor();

			// the limit is reachable both per-call and connection-wide; cover both entry points
			using var db = viaDataOptions
				? GetDataConnection(context, o => o
					.UseBulkCopyType(BulkCopyType.MultipleRows)
					.UseBulkCopyMaxSqlLengthForBatch(maxSqlLength)
					.UseBulkCopyMaxBatchSize(rowCount * 10)
					.UseBulkCopyUseParameters(useParameters)
					.UseBulkCopyConflictAction(ConflictAction.Ignore))
				: GetDataConnection(context);

			db.AddInterceptor(queries);

			using var table = db.CreateLocalTable<WideBulkCopyTable>();

			var rows = Enumerable.Range(1, rowCount)
				.Select(i => new WideBulkCopyTable { Id = i, Value = new string((char)('a' + i % 26), valueLength) })
				.ToList();

			// MaxBatchSize is deliberately larger than rowCount, but it is not the only clamp: Firebird's
			// MaxMultipleRows (254; 127 on 2.5) overrides it inside MultipleRowsCopy2, and with useParameters the
			// batch is additionally capped at MaxParameters/columns (499 on SQLite).
			BulkCopyRowsCopied copied;

			if (viaDataOptions)
			{
				copied = table.BulkCopy(rows);
			}
			else
			{
				copied = db.BulkCopy(
					new BulkCopyOptions
					{
						BulkCopyType         = BulkCopyType.MultipleRows,
						MaxBatchSize         = rowCount * 10,
						MaxSqlLengthForBatch = maxSqlLength,
						UseParameters        = useParameters,
						ConflictAction       = ConflictAction.Ignore,
					},
					rows);
			}

			var loaded = table.OrderBy(r => r.Id).ToArray();

			// the splitter rewinds the overflowing row out of the flushed batch and re-adds it to the next one;
			// a rewind that leaves the row behind writes it twice, which ConflictAction.Ignore swallows and the
			// round-trip assertions below cannot see. RowsCopied counts rows emitted into statements, so it can.
			copied.RowsCopied.ShouldBe(rowCount);

			loaded.Select(r => r.Id).   ShouldBe(rows.Select(r => r.Id));
			loaded.Select(r => r.Value).ShouldBe(rows.Select(r => r.Value));

			var inserts = queries.Queries
				.Where(q => q.Contains("INSERT", StringComparison.OrdinalIgnoreCase))
				.ToList();

			// the option must actually split. Decisive only on PostgreSQL and on SQLite in literal mode - see the
			// clamps noted above, which already split the batch on the other legs.
			inserts.Count.ShouldBeGreaterThan(1);
			// the overflowing row is rewound out of the flushed batch, so a statement exceeds the cap only by the
			// trailing separator plus any GetMultipleRowsSuffix (~25 chars). The unbounded case is the opposite
			// one: a single row longer than the cap is emitted whole.
			inserts.Max(q => q.Length).ShouldBeLessThan(maxSqlLength + 4 * valueLength);

			// PostgreSQL is the only provider here with a GetMultipleRowsSuffix; the suffix is appended after the
			// length check, so a batch could lose it without any of the assertions above noticing
			if (context.IsAnyOf(TestProvName.AllPostgreSQL))
			{
				inserts.Count(q => q.Contains("ON CONFLICT", StringComparison.OrdinalIgnoreCase)).ShouldBe(inserts.Count);
			}
		}

		// MaxParametersForBatch is substituted into the per-row guard, not only into the initial batch-size
		// estimate, so it overrides the provider limit in both directions. SQLiteBulkCopy.MaxParameters is 998:
		// without the option 1000 rows x 2 columns close a batch every 499 rows, and raising it packs them into
		// one statement of 2000 parameters.
		[Test]
		[NoBaselines("generated statement volume is the subject of the test")]
		public void MaxParametersForBatchRaisesProviderLimit([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			const int rowCount = 1000;

			using var db = GetDataConnection(context);

			var queries = new SaveQueriesInterceptor();
			db.AddInterceptor(queries);

			using var table = db.CreateLocalTable<WideBulkCopyTable>();

			var rows = Enumerable.Range(1, rowCount)
				.Select(i => new WideBulkCopyTable { Id = i, Value = "v" })
				.ToList();

			var copied = db.BulkCopy(
				new BulkCopyOptions
				{
					BulkCopyType          = BulkCopyType.MultipleRows,
					MaxBatchSize          = rowCount * 10,
					UseParameters         = true,
					MaxParametersForBatch = 4000,
				},
				rows);

			copied.RowsCopied.ShouldBe(rowCount);
			table.OrderBy(r => r.Id).Select(r => r.Id).ToArray().ShouldBe(rows.Select(r => r.Id));

			queries.Queries.Count(q => q.Contains("INSERT", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
		}

		public enum BulkCopyLoop
		{
			Sync,
			Async,
			AsyncEnumerable,
		}

		// Passes a helper created by the test to the shared loops, so the test can look at its builder after the copy.
		private sealed class SharedLoopBulkCopy : BasicBulkCopy
		{
			public BulkCopyRowsCopied Copy(MultipleRowsHelper helper, IEnumerable<WideBulkCopyTable> rows)
				=> MultipleRowsCopy1(helper, rows);

			public Task<BulkCopyRowsCopied> CopyAsync(MultipleRowsHelper helper, IEnumerable<WideBulkCopyTable> rows)
				=> MultipleRowsCopy1Async(helper, rows, default);

			public Task<BulkCopyRowsCopied> CopyAsync(MultipleRowsHelper helper, IAsyncEnumerable<WideBulkCopyTable> rows)
				=> MultipleRowsCopy1Async(helper, rows, default);
		}

		private async Task<BulkCopyRowsCopied> CopyWithSharedLoop(BulkCopyLoop loop, MultipleRowsHelper helper, IEnumerable<WideBulkCopyTable> rows)
		{
			var bulkCopy = new SharedLoopBulkCopy();

			return loop switch
			{
				BulkCopyLoop.Sync  => bulkCopy.Copy(helper, rows),
				BulkCopyLoop.Async => await bulkCopy.CopyAsync(helper, rows),
				_                  => await bulkCopy.CopyAsync(helper, AsAsyncEnumerable(rows)),
			};
		}

		private static WideBulkCopyTable[] CreateWideRows(int count)
		{
			return Enumerable
				.Range(1, count)
				.Select(i => new WideBulkCopyTable { Id = i, Value = new string((char)('a' + i % 26), 20) })
				.ToArray();
		}

		// SQLite only: the loops and the builder are the same for all providers.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6567")]
		public async Task BuilderIsNotCutAfterLastBatch(
			[IncludeDataSources(false, TestProvName.AllSQLite)] string       context,
			[Values]                                            BulkCopyLoop loop,
			[Values(5, 10)]                                     int          rowCount)
		{
			using var db    = GetDataConnection(context);
			using var table = db.CreateLocalTable<WideBulkCopyTable>();

			// 10 rows fill the batch and are sent from inside the loop, 5 rows are sent by the flush after it
			var rows    = CreateWideRows(rowCount);
			var options = db.Options.UseBulkCopyMaxBatchSize(10);
			var helper  = new MultipleRowsHelper<WideBulkCopyTable>(table, options, null);

			await CopyWithSharedLoop(loop, helper, rows);

			// cutting the text of a sent batch allocates an array of the whole builder capacity
			helper.StringBuilder.Length.ShouldBeGreaterThan(helper.HeaderSize);

			AreEqualWithComparer(rows, table);
		}

		// SQLite only: the loops and the builder are the same for all providers.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6567")]
		public async Task EachBatchHasOnlyItsOwnRows(
			[IncludeDataSources(false, TestProvName.AllSQLite)] string       context,
			[Values]                                            BulkCopyLoop loop,
			[Values]                                            bool         limitSqlLength)
		{
			using var db    = GetDataConnection(context);
			using var table = db.CreateLocalTable<WideBulkCopyTable>();

			var queries = new SaveQueriesInterceptor();
			db.AddInterceptor(queries);

			// The row that crosses the length limit is taken back and added again to the next batch.
			// 365 characters hold 10 rows with both LF and CRLF line ends, so the baselines are the same on every system.
			var options = limitSqlLength
				? db.Options.UseBulkCopyMaxSqlLengthForBatch(365)
				: db.Options.UseBulkCopyMaxBatchSize(10);

			var rows   = CreateWideRows(25);
			var helper = new MultipleRowsHelper<WideBulkCopyTable>(table, options, null);
			var copied = await CopyWithSharedLoop(loop, helper, rows);

			copied.RowsCopied.ShouldBe(25);

			var inserts = queries.Queries.Count(q => q.Contains("INSERT INTO", StringComparison.Ordinal));
			inserts.ShouldBe(3);

			// a row sent twice violates the primary key, a lost row is missing here
			AreEqualWithComparer(rows, table);
		}

		// SQLite only: the loops and the builder are the same for all providers.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6567")]
		public async Task AbortStopsCopyAfterSentBatch(
			[IncludeDataSources(false, TestProvName.AllSQLite)] string       context,
			[Values]                                            BulkCopyLoop loop)
		{
			using var db    = GetDataConnection(context);
			using var table = db.CreateLocalTable<WideBulkCopyTable>();

			var queries = new SaveQueriesInterceptor();
			db.AddInterceptor(queries);

			var options = db.Options
				.UseBulkCopyMaxBatchSize(10)
				.UseBulkCopyRowsCopiedCallback(c => c.Abort = c.RowsCopied >= 20);

			var rows   = CreateWideRows(35);
			var helper = new MultipleRowsHelper<WideBulkCopyTable>(table, options, null);
			var copied = await CopyWithSharedLoop(loop, helper, rows);

			copied.RowsCopied.ShouldBe(20);

			var inserts = queries.Queries.Count(q => q.Contains("INSERT INTO", StringComparison.Ordinal));
			inserts.ShouldBe(2);

			AreEqualWithComparer(rows.Take(20), table);
		}

		// SQLite only: the loops and the builder are the same for all providers.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6567")]
		public async Task ExecuteCutsBuilderForOwnLoop(
			[IncludeDataSources(false, TestProvName.AllSQLite)] string context,
			[Values]                                            bool   isAsync)
		{
			using var db    = GetDataConnection(context);
			using var table = db.CreateLocalTable<WideBulkCopyTable>();

			// Oracle array binding and providers outside this repository run a loop like this one
			var rows   = CreateWideRows(2);
			var helper = new MultipleRowsHelper<WideBulkCopyTable>(table, db.Options, null);

			helper.StringBuilder.Append($"INSERT INTO {helper.TableName} (Id, Value) VALUES ");
			helper.SetHeader();

			foreach (var row in rows)
			{
				helper.StringBuilder.Append('(');
				helper.BuildColumns(row);
				helper.StringBuilder.Append(')');

				if (isAsync)
					await helper.ExecuteAsync(default);
				else
					helper.Execute();

				helper.StringBuilder.Length.ShouldBe(helper.HeaderSize);
			}

			AreEqualWithComparer(rows, table);
		}

#if SUPPORTS_DATEONLY
		[Table]
		public class DateOnlyTable
		{
			// Use the DateOnly value as the (natural, supplied) key. The test only checks the DateOnly
			// round-trip and needs no identity; a supplied key is also required by YDB's BulkUpsert, which
			// can't auto-generate one (and YDB promotes a sole integer PK to an auto SERIAL).
			[PrimaryKey] public DateOnly Date { get; set; }
		}
#endif

		[Table]
		public class IdentitySimpleBulkCopyTable
		{
			[PrimaryKey, Identity] public int Id { get; set; }
		}

		[Test]
		public void BulkCopyWithDataContext(
			[DataSources(false)]        string       context,
			[Values]                    BulkCopyType copyType)
		{
			using var db = new DataContext(context);
			using var table = db.CreateLocalTable<SimpleBulkCopyTable>();
			var options = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType };
			db.DataProvider.BulkCopy(db.Options.WithOptions(options), table, new[] { new SimpleBulkCopyTable() { Id = 1 } });
		}

		[Test]
		public async Task BulkCopyWithDataContextAsync(
			[DataSources(false)] string context,
			[Values] BulkCopyType copyType)
		{
			using var db = new DataContext(context);
			using var table = db.CreateLocalTable<SimpleBulkCopyTable>();
			var options = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType };
			await db.DataProvider.BulkCopyAsync(db.Options.WithOptions(options), table, new[] { new SimpleBulkCopyTable() { Id = 1 } }, default);

			options = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType };
			await db.DataProvider.BulkCopyAsync(db.Options.WithOptions(options), table, AsyncEnumerableData(2, 1), default);
		}

		[Test]
		public void BulkCopyWithDataContextFromTable(
			[DataSources(false)] string context,
			[Values] BulkCopyType copyType)
		{
			using var db = new DataContext(context);
			using var table = db.CreateLocalTable<SimpleBulkCopyTable>();
			var options = GetDefaultBulkCopyOptions(context);
			table.BulkCopy(options, new[] { new SimpleBulkCopyTable() { Id = 1 } });

			options = GetDefaultBulkCopyOptions(context) with { MaxBatchSize = 5 };
			table.BulkCopy(options, new[] { new SimpleBulkCopyTable() { Id = 2 } });

			options = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType };
			table.BulkCopy(options, new[] { new SimpleBulkCopyTable() { Id = 3 } });
		}

		[Test]
		public async Task BulkCopyWithDataContextFromTableAsync(
			[DataSources(false)] string context,
			[Values] BulkCopyType copyType)
		{
			using var db = new DataContext(context);
			using var table = db.CreateLocalTable<SimpleBulkCopyTable>();
			var options = GetDefaultBulkCopyOptions(context);
			await table.BulkCopyAsync(options, new[] { new SimpleBulkCopyTable() { Id = 1 } });

			options = GetDefaultBulkCopyOptions(context) with { MaxBatchSize = 5 };
			await table.BulkCopyAsync(options, new[] { new SimpleBulkCopyTable() { Id = 2 } });

			options = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType };
			await table.BulkCopyAsync(options, new[] { new SimpleBulkCopyTable() { Id = 3 } });

			options = GetDefaultBulkCopyOptions(context);
			await table.BulkCopyAsync(options, AsyncEnumerableData(10, 1));

			options = GetDefaultBulkCopyOptions(context) with { MaxBatchSize = 5 };
			await table.BulkCopyAsync(options, AsyncEnumerableData(20, 1));

			options = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType };
			await table.BulkCopyAsync(options, AsyncEnumerableData(30, 1));
		}

#if SUPPORTS_DATEONLY
		[Test]
		public void BulkCopyDateOnly(
			[DataSources(false)] string context,
			[Values(BulkCopyType.RowByRow, BulkCopyType.MultipleRows, BulkCopyType.ProviderSpecific)] BulkCopyType copyType)
		{
			using var db    = new DataConnection(context);
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType };
			using var table = db.CreateLocalTable<DateOnlyTable>();

			db.DataProvider.BulkCopy(
				db.Options.WithOptions(options),
				table,
				new[] { new DateOnlyTable() { Date = new DateOnly(2021, 1, 1) } });

			Assert.That(table.Single().Date, Is.EqualTo(new DateOnly(2021, 1, 1)));
		}

		[Test]
		public void BulkCopyDateOnlyArrayBound(
			[IncludeDataSources(TestProvName.AllOracle)] string context
		)
		{
			// This makes use of array-bound parameters, which is a unique code-path in OracleBulkCopy (issue #4385)
			using var db    = new DataConnection(new DataOptions().UseConfiguration(context).UseOracle(o => o with { AlternativeBulkCopy = AlternativeBulkCopy.InsertInto }));
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = BulkCopyType.MultipleRows };
			using var table = db.CreateLocalTable<DateOnlyTable>();

			db.DataProvider.BulkCopy(
				db.Options.WithOptions(options),
				table,
				new[] { new DateOnlyTable() { Date = new DateOnly(2021, 1, 1) } });

			Assert.That(table.Single().Date, Is.EqualTo(new DateOnly(2021, 1, 1)));
		}
#endif

#pragma warning disable CS1998 // Async method lacks 'await' operators and will run synchronously
		private async IAsyncEnumerable<SimpleBulkCopyTable> AsyncEnumerableData(int start, int count)
#pragma warning restore CS1998 // Async method lacks 'await' operators and will run synchronously
		{
			for (var i = 0; i < count; i++)
				yield return new SimpleBulkCopyTable() { Id = start + i };
		}

#pragma warning disable CS1998 // Async method lacks 'await' operators and will run synchronously
		private async IAsyncEnumerable<IdentitySimpleBulkCopyTable> IdentityAsyncEnumerableData(int start, int count)
#pragma warning restore CS1998 // Async method lacks 'await' operators and will run synchronously
		{
			for (var i = 0; i < count; i++)
				yield return new IdentitySimpleBulkCopyTable() { Id = start + i };
		}

		#region CloseAfterUse
		private sealed class TestDataContextInterceptor : DataContextInterceptor
		{
			public int Closed      { get; private set; }
			public int ClosedAsync { get; private set; }
			public int ClosedCtx      { get; private set; }
			public int ClosedAsyncCtx { get; private set; }

			public override void OnClosed(DataContextEventData eventData)
			{
				if (eventData.Context is DataConnection)
					Closed++;
				else
					ClosedCtx++;
			}

			public override Task OnClosedAsync(DataContextEventData eventData)
			{
				if (eventData.Context is DataConnection)
					ClosedAsync++;
				else
					ClosedAsyncCtx++;

				return Task.CompletedTask;
			}
		}

		[Test]
		public void BulkCopyWithCloseAfterUseDataContext(
			[DataSources(false)] string context,
			[Values(BulkCopyType.RowByRow, BulkCopyType.MultipleRows, BulkCopyType.ProviderSpecific)] BulkCopyType copyType)
		{
			var interceptor = new TestDataContextInterceptor();
			using var db    = new DataContext(context);
			using var table = db.CreateLocalTable<SimpleBulkCopyTable>();
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType };

			((IDataContext)db).Close();
			// TODO: uncomment after DataConnectionExtensions refactored to work with IDataContext
			//MySqlTestUtils.EnableNativeBulk(db.GetDataContext(), context);
			db.CloseAfterUse = true;
			db.AddInterceptor(interceptor);
			db.DataProvider.BulkCopy(db.Options.WithOptions(options), table, new[] { new SimpleBulkCopyTable() { Id = 1 } });

			if (context.IsAnyOf(ProviderName.ClickHouseDriver) && copyType is BulkCopyType.ProviderSpecific)
			{
				using (Assert.EnterMultipleScope())
				{
					// provider-specific bulk copy doesn't support sync API
					Assert.That(interceptor.Closed, Is.Zero);
					Assert.That(interceptor.ClosedAsync, Is.EqualTo(1));
					Assert.That(interceptor.ClosedCtx, Is.Zero);
					Assert.That(interceptor.ClosedAsyncCtx, Is.EqualTo(1).Or.Zero);
				}
			}
			else
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(interceptor.Closed, Is.EqualTo(1));
					Assert.That(interceptor.ClosedAsync, Is.Zero);
					Assert.That(interceptor.ClosedCtx, Is.EqualTo(1).Or.Zero);
					Assert.That(interceptor.ClosedAsyncCtx, Is.Zero);
				}
			}
		}

		[Test]
		public async Task BulkCopyAsyncWithCloseAfterUseDataContext(
			[DataSources(false)] string context,
			[Values(BulkCopyType.RowByRow, BulkCopyType.MultipleRows, BulkCopyType.ProviderSpecific)] BulkCopyType copyType)
		{
			var interceptor = new TestDataContextInterceptor();
			using var db    = new DataContext(context);
			using var table = db.CreateLocalTable<SimpleBulkCopyTable>();
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType };

			((IDataContext)db).Close();
			// TODO: uncomment after DataConnectionExtensions refactored to work with IDataContext
			//MySqlTestUtils.EnableNativeBulk(db.GetDataContext(), context);
			db.CloseAfterUse = true;
			db.AddInterceptor(interceptor);
			await db.DataProvider.BulkCopyAsync(db.Options.WithOptions(options), table, new[] { new SimpleBulkCopyTable() { Id = 1 } }, default);

			if (context.IsAnyOf(TestProvName.AllInformix, ProviderName.DB2, ProviderName.Sybase, TestProvName.AllOracle)
				&& copyType is BulkCopyType.ProviderSpecific)
			{
				using (Assert.EnterMultipleScope())
				{
					// provider-specific bulk copy doesn't support async API
					Assert.That(interceptor.Closed, Is.EqualTo(1));
					Assert.That(interceptor.ClosedAsync, Is.Zero);
					Assert.That(interceptor.ClosedCtx, Is.EqualTo(1).Or.Zero);
					Assert.That(interceptor.ClosedAsyncCtx, Is.Zero);
				}
			}
			else
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(interceptor.Closed, Is.Zero);
					Assert.That(interceptor.ClosedAsync, Is.EqualTo(1));
					Assert.That(interceptor.ClosedCtx, Is.Zero);
					Assert.That(interceptor.ClosedAsyncCtx, Is.EqualTo(1).Or.Zero);
				}
			}
		}

		[Test]
		public async Task BulkCopyAsyncEnumerableWithCloseAfterUseDataContext(
			[DataSources(false)] string context,
			[Values(BulkCopyType.RowByRow, BulkCopyType.MultipleRows, BulkCopyType.ProviderSpecific)] BulkCopyType copyType)
		{
			var interceptor = new TestDataContextInterceptor();
			using var db    = new DataContext(context);
			using var table = db.CreateLocalTable<SimpleBulkCopyTable>();
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType };

			((IDataContext)db).Close();
			// TODO: uncomment after DataConnectionExtensions refactored to work with IDataContext
			//MySqlTestUtils.EnableNativeBulk(db.GetDataContext(), context);
			db.CloseAfterUse = true;
			db.AddInterceptor(interceptor);
			await db.DataProvider.BulkCopyAsync(db.Options.WithOptions(options), table, AsyncEnumerableData(2, 1), default);

			if (context.IsAnyOf(TestProvName.AllInformix, ProviderName.DB2, ProviderName.Sybase, TestProvName.AllOracle)
				&& copyType is BulkCopyType.ProviderSpecific)
			{
				using (Assert.EnterMultipleScope())
				{
					// provider-specific bulk copy doesn't support async API
					Assert.That(interceptor.Closed, Is.EqualTo(1));
					Assert.That(interceptor.ClosedAsync, Is.Zero);
					Assert.That(interceptor.ClosedCtx, Is.EqualTo(1).Or.Zero);
					Assert.That(interceptor.ClosedAsyncCtx, Is.Zero);
				}
			}
			else
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(interceptor.Closed, Is.Zero);
					Assert.That(interceptor.ClosedAsync, Is.EqualTo(1));
					Assert.That(interceptor.ClosedCtx, Is.Zero);
					Assert.That(interceptor.ClosedAsyncCtx, Is.EqualTo(1).Or.Zero);
				}
			}
		}

		[Test]
		public void BulkCopyWithCloseAfterUseDataConnection(
			[DataSources(false)] string context,
			[Values(BulkCopyType.RowByRow, BulkCopyType.MultipleRows, BulkCopyType.ProviderSpecific)] BulkCopyType copyType)
		{
			var interceptor = new TestDataContextInterceptor();
			using var db    = new DataConnection(context);
			using var table = db.CreateLocalTable<SimpleBulkCopyTable>();
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType };

			((IDataContext)db).Close();
			MySqlTestUtils.EnableNativeBulk(db, context);
			((IDataContext)db).CloseAfterUse = true;
			db.AddInterceptor(interceptor);

			db.DataProvider.BulkCopy(db.Options.WithOptions(options), table, new[] { new SimpleBulkCopyTable() { Id = 1 } });

			if (context.IsAnyOf(ProviderName.ClickHouseDriver) && copyType is BulkCopyType.ProviderSpecific)
			{
				using (Assert.EnterMultipleScope())
				{
					// provider-specific bulk copy doesn't support sync API
					Assert.That(interceptor.Closed, Is.Zero);
					Assert.That(interceptor.ClosedAsync, Is.EqualTo(1));
				}
			}
			else
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(interceptor.Closed, Is.EqualTo(1));
					Assert.That(interceptor.ClosedAsync, Is.Zero);
				}
			}
		}

		[Test]
		public async Task BulkCopyAsyncWithCloseAfterUseDataConnection(
			[DataSources(false)] string context,
			[Values(BulkCopyType.RowByRow, BulkCopyType.MultipleRows, BulkCopyType.ProviderSpecific)] BulkCopyType copyType)
		{
			var interceptor = new TestDataContextInterceptor();
			using var db    = new DataConnection(context);
			using var table = db.CreateLocalTable<SimpleBulkCopyTable>();
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType };

			((IDataContext)db).Close();
			MySqlTestUtils.EnableNativeBulk(db, context);
			((IDataContext)db).CloseAfterUse = true;
			db.AddInterceptor(interceptor);

			await db.DataProvider.BulkCopyAsync(db.Options.WithOptions(options), table, new[] { new SimpleBulkCopyTable() { Id = 1 } }, default);

			if (context.IsAnyOf(TestProvName.AllInformix, ProviderName.DB2, ProviderName.Sybase, TestProvName.AllOracle)
				&& copyType is BulkCopyType.ProviderSpecific)
			{
				using (Assert.EnterMultipleScope())
				{
					// provider-specific bulk copy doesn't support async API
					Assert.That(interceptor.Closed, Is.EqualTo(1));
					Assert.That(interceptor.ClosedAsync, Is.Zero);
				}
			}
			else
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(interceptor.Closed, Is.Zero);
					Assert.That(interceptor.ClosedAsync, Is.EqualTo(1));
				}
			}
		}

		[Test]
		public async Task BulkCopyAsyncEnumerableWithCloseAfterUseDataConnection(
			[DataSources(false)] string context,
			[Values(BulkCopyType.RowByRow, BulkCopyType.MultipleRows, BulkCopyType.ProviderSpecific)] BulkCopyType copyType)
		{
			var interceptor = new TestDataContextInterceptor();
			using var db    = new DataConnection(context);
			using var table = db.CreateLocalTable<SimpleBulkCopyTable>();
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType };

			((IDataContext)db).Close();
			MySqlTestUtils.EnableNativeBulk(db, context);
			((IDataContext)db).CloseAfterUse = true;
			db.AddInterceptor(interceptor);

			await db.DataProvider.BulkCopyAsync(db.Options.WithOptions(options), table, AsyncEnumerableData(2, 1), default);

			if (context.IsAnyOf(TestProvName.AllInformix, ProviderName.DB2, ProviderName.Sybase, TestProvName.AllOracle)
				&& copyType is BulkCopyType.ProviderSpecific)
			{
				using (Assert.EnterMultipleScope())
				{
					// provider-specific bulk copy doesn't support async API
					Assert.That(interceptor.Closed, Is.EqualTo(1));
					Assert.That(interceptor.ClosedAsync, Is.Zero);
				}
			}
			else
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(interceptor.Closed, Is.Zero);
					Assert.That(interceptor.ClosedAsync, Is.EqualTo(1));
				}
			}
		}

		[Test]
		public void BulkCopyWithCloseAfterUseDataContextKeepIdentity(
			[IncludeDataSources(TestProvName.AllSqlServer, ProviderName.SqlCe)] string context,
			[Values(BulkCopyType.MultipleRows, BulkCopyType.ProviderSpecific)] BulkCopyType copyType)
		{
			var interceptor = new TestDataContextInterceptor();
			using var db    = new DataContext(context);
			using var table = db.CreateLocalTable<IdentitySimpleBulkCopyTable>();
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType, KeepIdentity = true };

			((IDataContext)db).Close();
			db.CloseAfterUse = true;
			db.AddInterceptor(interceptor);
			db.DataProvider.BulkCopy(db.Options.WithOptions(options), table, new[] { new IdentitySimpleBulkCopyTable() { Id = 1 } });
			using (Assert.EnterMultipleScope())
			{
				Assert.That(interceptor.Closed, Is.EqualTo(1));
				Assert.That(interceptor.ClosedAsync, Is.Zero);
				Assert.That(interceptor.ClosedCtx, Is.EqualTo(1).Or.Zero);
				Assert.That(interceptor.ClosedAsyncCtx, Is.Zero);
			}
		}

		[Test]
		public async Task BulkCopyAsyncWithCloseAfterUseDataContextKeepIdentity(
			[IncludeDataSources(TestProvName.AllSqlServer, ProviderName.SqlCe)] string context,
			[Values(BulkCopyType.MultipleRows, BulkCopyType.ProviderSpecific)] BulkCopyType copyType)
		{
			var interceptor = new TestDataContextInterceptor();
			using var db    = new DataContext(context);
			using var table = db.CreateLocalTable<IdentitySimpleBulkCopyTable>();
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType, KeepIdentity = true };

			((IDataContext)db).Close();
			db.CloseAfterUse = true;
			db.AddInterceptor(interceptor);
			await db.DataProvider.BulkCopyAsync(db.Options.WithOptions(options), table, new[] { new IdentitySimpleBulkCopyTable() { Id = 1 } }, default);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(interceptor.Closed, Is.Zero);
				Assert.That(interceptor.ClosedAsync, Is.EqualTo(1));
				Assert.That(interceptor.ClosedCtx, Is.Zero);
				Assert.That(interceptor.ClosedAsyncCtx, Is.EqualTo(1).Or.Zero);
			}
		}

		[Test]
		public async Task BulkCopyAsyncEnumerableWithCloseAfterUseDataContextKeepIdentity(
			[IncludeDataSources(TestProvName.AllSqlServer, ProviderName.SqlCe)] string context,
			[Values(BulkCopyType.MultipleRows, BulkCopyType.ProviderSpecific)] BulkCopyType copyType)
		{
			var interceptor = new TestDataContextInterceptor();
			using var db    = new DataContext(context);
			using var table = db.CreateLocalTable<IdentitySimpleBulkCopyTable>();
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType, KeepIdentity = true };

			((IDataContext)db).Close();
			db.CloseAfterUse = true;
			db.AddInterceptor(interceptor);
			await db.DataProvider.BulkCopyAsync(db.Options.WithOptions(options), table, IdentityAsyncEnumerableData(2, 1), default);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(interceptor.Closed, Is.Zero);
				Assert.That(interceptor.ClosedAsync, Is.EqualTo(1));
				Assert.That(interceptor.ClosedCtx, Is.Zero);
				Assert.That(interceptor.ClosedAsyncCtx, Is.EqualTo(1).Or.Zero);
			}
		}

		[Test]
		public void BulkCopyWithCloseAfterUseDataConnectionKeepIdentity(
			[IncludeDataSources(TestProvName.AllSqlServer, ProviderName.SqlCe)] string context,
			[Values(BulkCopyType.MultipleRows, BulkCopyType.ProviderSpecific)] BulkCopyType copyType)
		{
			var interceptor = new TestDataContextInterceptor();
			using var db    = new DataConnection(context);
			using var table = db.CreateLocalTable<IdentitySimpleBulkCopyTable>();
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType, KeepIdentity = true };

			((IDataContext)db).Close();
			((IDataContext)db).CloseAfterUse = true;
			db.AddInterceptor(interceptor);

			db.DataProvider.BulkCopy(db.Options.WithOptions(options), table, new[] { new IdentitySimpleBulkCopyTable() { Id = 1 } });
			using (Assert.EnterMultipleScope())
			{
				Assert.That(interceptor.Closed, Is.EqualTo(1));
				Assert.That(interceptor.ClosedAsync, Is.Zero);
			}
		}

		[Test]
		public async Task BulkCopyAsyncWithCloseAfterUseDataConnectionKeepIdentity(
			[IncludeDataSources(TestProvName.AllSqlServer, ProviderName.SqlCe)] string context,
			[Values(BulkCopyType.MultipleRows, BulkCopyType.ProviderSpecific)] BulkCopyType copyType)
		{
			var interceptor = new TestDataContextInterceptor();
			using var db    = new DataConnection(context);
			using var table = db.CreateLocalTable<IdentitySimpleBulkCopyTable>();
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType, KeepIdentity = true };

			((IDataContext)db).Close();
			((IDataContext)db).CloseAfterUse = true;
			db.AddInterceptor(interceptor);

			await db.DataProvider.BulkCopyAsync(db.Options.WithOptions(options), table, new[] { new IdentitySimpleBulkCopyTable() { Id = 1 } }, default);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(interceptor.Closed, Is.Zero);
				Assert.That(interceptor.ClosedAsync, Is.EqualTo(1));
			}
		}

		[Test]
		public async Task BulkCopyAsyncEnumerableWithCloseAfterUseDataConnectionKeepIdentity(
			[IncludeDataSources(TestProvName.AllSqlServer, ProviderName.SqlCe)] string context,
			[Values(BulkCopyType.MultipleRows, BulkCopyType.ProviderSpecific)] BulkCopyType copyType)
		{
			var interceptor = new TestDataContextInterceptor();
			using var db    = new DataConnection(context);
			using var table = db.CreateLocalTable<IdentitySimpleBulkCopyTable>();
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType, KeepIdentity = true };

			((IDataContext)db).Close();
			((IDataContext)db).CloseAfterUse = true;
			db.AddInterceptor(interceptor);

			await db.DataProvider.BulkCopyAsync(db.Options.WithOptions(options), table, IdentityAsyncEnumerableData(2, 1), default);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(interceptor.Closed, Is.Zero);
				Assert.That(interceptor.ClosedAsync, Is.EqualTo(1));
			}
		}

		[Test]
		public void BulkCopyWithCloseAfterUseDataContextOracleAlternative(
			[IncludeDataSources(TestProvName.AllOracle)] string context,
			[Values(AlternativeBulkCopy.InsertDual, AlternativeBulkCopy.InsertInto)] AlternativeBulkCopy alternateCopyType)
		{
			var interceptor = new TestDataContextInterceptor();
			using var db    = new DataContext(new DataOptions().UseConfiguration(context).UseOracle(o => o with { AlternativeBulkCopy = alternateCopyType }));
			using var table = db.CreateLocalTable<SimpleBulkCopyTable>();
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = BulkCopyType.MultipleRows };

			((IDataContext)db).Close();
			db.CloseAfterUse = true;
			db.AddInterceptor(interceptor);
			db.DataProvider.BulkCopy(db.Options.WithOptions(options), table, new[] { new SimpleBulkCopyTable() { Id = 1 } });
			using (Assert.EnterMultipleScope())
			{
				Assert.That(interceptor.Closed, Is.EqualTo(1));
				Assert.That(interceptor.ClosedAsync, Is.Zero);
				Assert.That(interceptor.ClosedCtx, Is.EqualTo(1).Or.Zero);
				Assert.That(interceptor.ClosedAsyncCtx, Is.Zero);
			}
		}

		[Test]
		public async Task BulkCopyAsyncWithCloseAfterUseDataContextOracleAlternative(
			[IncludeDataSources(TestProvName.AllOracle)] string context,
			[Values(AlternativeBulkCopy.InsertDual, AlternativeBulkCopy.InsertInto)] AlternativeBulkCopy alternateCopyType)
		{
			var interceptor = new TestDataContextInterceptor();
			using var db    = new DataContext(new DataOptions().UseConfiguration(context).UseOracle(o => o with { AlternativeBulkCopy = alternateCopyType }));
			using var table = db.CreateLocalTable<SimpleBulkCopyTable>();
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = BulkCopyType.MultipleRows };

			((IDataContext)db).Close();
			db.CloseAfterUse = true;
			db.AddInterceptor(interceptor);
			await db.DataProvider.BulkCopyAsync(db.Options.WithOptions(options), table, new[] { new SimpleBulkCopyTable() { Id = 1 } }, default);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(interceptor.Closed, Is.Zero);
				Assert.That(interceptor.ClosedAsync, Is.EqualTo(1));
				Assert.That(interceptor.ClosedCtx, Is.Zero);
				Assert.That(interceptor.ClosedAsyncCtx, Is.EqualTo(1).Or.Zero);
			}
		}

		[Test]
		public async Task BulkCopyAsyncEnumerableWithCloseAfterUseDataContextOracleAlternative(
			[IncludeDataSources(TestProvName.AllOracle)] string context,
			[Values(AlternativeBulkCopy.InsertDual, AlternativeBulkCopy.InsertInto)] AlternativeBulkCopy alternateCopyType)
		{
			var interceptor = new TestDataContextInterceptor();
			using var db    = new DataContext(new DataOptions().UseConfiguration(context).UseOracle(o => o with { AlternativeBulkCopy = alternateCopyType }));
			using var table = db.CreateLocalTable<SimpleBulkCopyTable>();
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = BulkCopyType.MultipleRows };

			((IDataContext)db).Close();
			db.CloseAfterUse = true;
			db.AddInterceptor(interceptor);
			await db.DataProvider.BulkCopyAsync(db.Options.WithOptions(options), table, AsyncEnumerableData(2, 1), default);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(interceptor.Closed, Is.Zero);
				Assert.That(interceptor.ClosedAsync, Is.EqualTo(1));
				Assert.That(interceptor.ClosedCtx, Is.Zero);
				Assert.That(interceptor.ClosedAsyncCtx, Is.EqualTo(1).Or.Zero);
			}
		}

		[Test]
		public void BulkCopyWithCloseAfterUseDataConnectionOracleAlternative(
			[IncludeDataSources(TestProvName.AllOracle)] string context,
			[Values(AlternativeBulkCopy.InsertDual, AlternativeBulkCopy.InsertInto)] AlternativeBulkCopy alternateCopyType)
		{
			var interceptor = new TestDataContextInterceptor();
			using var db    = new DataConnection(new DataOptions().UseConfiguration(context).UseOracle(o => o with { AlternativeBulkCopy = alternateCopyType }));
			using var table = db.CreateLocalTable<SimpleBulkCopyTable>();
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = BulkCopyType.MultipleRows };

			((IDataContext)db).Close();
			((IDataContext)db).CloseAfterUse = true;
			db.AddInterceptor(interceptor);

			db.DataProvider.BulkCopy(db.Options.WithOptions(options), table, new[] { new SimpleBulkCopyTable() { Id = 1 } });
			using (Assert.EnterMultipleScope())
			{
				Assert.That(interceptor.Closed, Is.EqualTo(1));
				Assert.That(interceptor.ClosedAsync, Is.Zero);
			}
		}

		[Test]
		public async Task BulkCopyAsyncWithCloseAfterUseDataConnectionOracleAlternative(
			[IncludeDataSources(TestProvName.AllOracle)] string context,
			[Values(AlternativeBulkCopy.InsertDual, AlternativeBulkCopy.InsertInto)] AlternativeBulkCopy alternateCopyType)
		{
			var interceptor = new TestDataContextInterceptor();
			using var db    = new DataConnection(new DataOptions().UseConfiguration(context).UseOracle(o => o with { AlternativeBulkCopy = alternateCopyType }));
			using var table = db.CreateLocalTable<SimpleBulkCopyTable>();
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = BulkCopyType.MultipleRows };

			((IDataContext)db).Close();
			((IDataContext)db).CloseAfterUse = true;
			db.AddInterceptor(interceptor);

			await db.DataProvider.BulkCopyAsync(db.Options.WithOptions(options), table, new[] { new SimpleBulkCopyTable() { Id = 1 } }, default);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(interceptor.Closed, Is.Zero);
				Assert.That(interceptor.ClosedAsync, Is.EqualTo(1));
			}
		}

		[Test]
		public async Task BulkCopyAsyncEnumerableWithCloseAfterUseDataConnectionOracleAlternative(
			[IncludeDataSources(TestProvName.AllOracle)] string context,
			[Values(AlternativeBulkCopy.InsertDual, AlternativeBulkCopy.InsertInto)] AlternativeBulkCopy alternateCopyType)
		{
			var interceptor = new TestDataContextInterceptor();
			using var db    = GetDataConnection(context, o => o.UseOracle(o => o with { AlternativeBulkCopy = alternateCopyType }));
			using var table = db.CreateLocalTable<SimpleBulkCopyTable>();
			var options     = GetDefaultBulkCopyOptions(context) with { BulkCopyType = BulkCopyType.MultipleRows };

			((IDataContext)db).Close();
			((IDataContext)db).CloseAfterUse = true;
			db.AddInterceptor(interceptor);

			await db.DataProvider.BulkCopyAsync(db.Options.WithOptions(options), table, AsyncEnumerableData(2, 1), default);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(interceptor.Closed, Is.Zero);
				Assert.That(interceptor.ClosedAsync, Is.EqualTo(1));
			}
		}
		#endregion

		[Table("TPHTable")]
		[InheritanceMapping(Code = 1, Type = typeof(Inherited1))]
		[InheritanceMapping(Code = 2, Type = typeof(Inherited2))]
		[InheritanceMapping(Code = 3, Type = typeof(Inherited3))]
		abstract class BaseClass
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(IsDiscriminator = true)]
			public abstract int Discriminator { get; }
		}

		sealed class Inherited1 : BaseClass
		{
			public override int Discriminator => 1;

			[Column(Length = 50)]
			public string? Value1 { get; set; }
		}

		sealed class Inherited2 : BaseClass
		{
			public override int Discriminator => 2;

			[Column(Length = 50)]
			public string? Value2 { get; set; }
		}

		sealed class Inherited3 : BaseClass
		{
			public override int Discriminator => 3;

			[Column(Length = 50)]
			public string? Value3 { get; set; }

			public bool? NullableBool { get; set; }
		}

		[Test]
		public void BulkCopyTPH(
			[DataSources(false)] string context,
			[Values] BulkCopyType copyType)
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<Inherited3>()
				.Property(e => e.NullableBool)
				.HasDataType(DataType.VarChar)
				.HasLength(1)
				.HasConversion(b => b.HasValue ? b.Value ? "Y" : "N" : null, s => s != null ? s == "Y" : null, true)
				.Build();

			var data = new BaseClass[]
			{
				new Inherited1 { Id = 1, Value1 = "Str1" },
				new Inherited2 { Id = 2, Value2 = "Str2" },
				new Inherited3 { Id = 3, Value3 = "Str3", NullableBool = true },
			};

			using var db = new DataConnection(new DataOptions().UseConfiguration(context, ms));
			using var table = db.CreateLocalTable<BaseClass>();
			var options = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType };
			table.BulkCopy(options, data);

			var items = table.OrderBy(_ => _.Id).ToArray();

			items[0].Id.ShouldBe(1);
			items[0].Discriminator.ShouldBe(1);
			((Inherited1)items[0]).Value1.ShouldBe("Str1");

			items[1].Id.ShouldBe(2);
			items[1].Discriminator.ShouldBe(2);
			((Inherited2)items[1]).Value2.ShouldBe("Str2");

			items[2].Id.ShouldBe(3);
			items[2].Discriminator.ShouldBe(3);
			((Inherited3)items[2]).Value3.ShouldBe("Str3");

			table.Single(x => x is Inherited1).ShouldBeOfType<Inherited1>();
			table.Single(x => x is Inherited2).ShouldBeOfType<Inherited2>();
			table.Single(x => x is Inherited3).ShouldBeOfType<Inherited3>();

			table.Single(x => ((Inherited1)x).Value1 == "Str1").ShouldBeOfType<Inherited1>();
			table.Single(x => ((Inherited2)x).Value2 == "Str2").ShouldBeOfType<Inherited2>();
			table.Single(x => ((Inherited3)x).Value3 == "Str3").ShouldBeOfType<Inherited3>();
		}

		readonly record struct ElapsedValue(TimeSpan Offset);

		[Table("BulkCopyElapsedRow")]
		sealed class ElapsedRow
		{
			[PrimaryKey, Column] public int          Id      { get; set; }
			[Column]             public ElapsedValue Elapsed { get; set; }
		}

		[ActiveIssue(6366, Configuration = ProviderName.SQLiteMS, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}\"00:01:30.500\"{1}but was",
			Details = "BulkCopy drops the converter's DataType.VarChar and Microsoft.Data.Sqlite writes the raw TimeSpan; measured on SQLite.MS.")]
		[ActiveIssue(6366, Configuration = TestProvName.AllSQLiteClassic, ErrorTypeName = "System.InvalidCastException", ErrorMessage = "Unable to cast object of type 'System.TimeSpan' to type 'System.IConvertible'",
			Details = "BulkCopy drops the converter's DataType.VarChar, so System.Data.SQLite is handed a raw TimeSpan it cannot bind; measured on SQLite.Classic.")]
		[ActiveIssue(6366, Configuration = ProviderName.DuckDB, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}\"00:01:30.5000000\"{1}but was",
			Details = "BulkCopy drops the converter's DataType.VarChar and DuckDB stores the TimeSpan as an interval text; measured on DuckDB.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6366")]
		// SQLite and DuckDB: BulkCopy drops the DataType of the converter's DataParameter, unlike Insert; all measured affected, direct only, no control
		public void BulkCopyHonorsConverterDataParameterType([IncludeDataSources(false, TestProvName.AllSQLite, ProviderName.DuckDB)] string context)
		{
			var ms = new MappingSchema();

			ms.SetConverter<ElapsedValue, DataParameter>(v => new DataParameter(null, v.Offset, DataType.VarChar));

			using var db = new DataConnection(new DataOptions().UseConfiguration(context, ms));

			db.Execute("DROP TABLE IF EXISTS BulkCopyElapsedRow");
			db.Execute("CREATE TABLE BulkCopyElapsedRow (Id INT NOT NULL PRIMARY KEY, Elapsed VARCHAR(50) NOT NULL)");

			try
			{
				var value   = new ElapsedValue(new TimeSpan(0, 0, 1, 30, 500));
				var options = GetDefaultBulkCopyOptions(context) with { BulkCopyType = BulkCopyType.MultipleRows };

				db.Insert(new ElapsedRow { Id = 1, Elapsed = value });
				db.BulkCopy(options, new[] { new ElapsedRow { Id = 2, Elapsed = value } });

				var inserted = db.Execute<string>("SELECT Elapsed FROM BulkCopyElapsedRow WHERE Id = 1");
				var copied   = db.Execute<string>("SELECT Elapsed FROM BulkCopyElapsedRow WHERE Id = 2");

				copied.ShouldBe(inserted);
			}
			finally
			{
				db.Execute("DROP TABLE IF EXISTS BulkCopyElapsedRow");
			}
		}

		[Table("TPHTableDefault")]
		[InheritanceMapping(Code = 1, Type = typeof(InheritedDefault1))]
		[InheritanceMapping(Code = 2, Type = typeof(InheritedDefault2))]
		[InheritanceMapping(Code = 3, Type = typeof(InheritedDefault3))]
		abstract class BaseDefaultDiscriminator
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(IsDiscriminator = true)]
			public int Discriminator { get; set; }
		}

		sealed class InheritedDefault1 : BaseDefaultDiscriminator
		{
			[Column(Length = 50)]
			public string? Value1 { get; set; }
		}

		sealed class InheritedDefault2 : BaseDefaultDiscriminator
		{
			[Column(Length = 50)]
			public string? Value2 { get; set; }
		}

		sealed class InheritedDefault3 : BaseDefaultDiscriminator
		{
			[Column(Length = 50)]
			public string? Value3 { get; set; }
		}

		[Test]
		public void BulkCopyTPHDefault(
			[IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context,
			[Values] BulkCopyType copyType)
		{
			var data = new BaseDefaultDiscriminator[]
			{
				new InheritedDefault1 { Id = 1, Value1 = "Str1" },
				new InheritedDefault2 { Id = 2, Value2 = "Str2" },
				new InheritedDefault3 { Id = 3, Value3 = "Str3" },
			};

			using var db = new DataConnection(context);
			using var table = db.CreateLocalTable<BaseDefaultDiscriminator>();
			var options = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType };
			table.BulkCopy(options, data);

			var items = table.OrderBy(_ => _.Id).ToArray();

			items[0].Id.ShouldBe(1);
			items[0].Discriminator.ShouldBe(1);
			((InheritedDefault1)items[0]).Value1.ShouldBe("Str1");

			items[1].Id.ShouldBe(2);
			items[1].Discriminator.ShouldBe(2);
			((InheritedDefault2)items[1]).Value2.ShouldBe("Str2");

			items[2].Id.ShouldBe(3);
			items[2].Discriminator.ShouldBe(3);
			((InheritedDefault3)items[2]).Value3.ShouldBe("Str3");

			table.Single(x => x is InheritedDefault1).ShouldBeOfType<InheritedDefault1>();
			table.Single(x => x is InheritedDefault2).ShouldBeOfType<InheritedDefault2>();
			table.Single(x => x is InheritedDefault3).ShouldBeOfType<InheritedDefault3>();

			table.Single(x => ((InheritedDefault1)x).Value1 == "Str1").ShouldBeOfType<InheritedDefault1>();
			table.Single(x => ((InheritedDefault2)x).Value2 == "Str2").ShouldBeOfType<InheritedDefault2>();
			table.Single(x => ((InheritedDefault3)x).Value3 == "Str3").ShouldBeOfType<InheritedDefault3>();
		}

		[Table]
		sealed class IdentityOnlyField
		{
			[PrimaryKey, Identity] public int Id { get; set; }
		}

		[Table]
		sealed class SkipOnlyField
		{
			[Column(SkipOnInsert = true)] public int? Id { get; set; }
		}

		// No per-provider split is possible here, and the reason is worth recording. The generated statement has
		// an empty column list, so almost every provider reports a syntax error at the closing parenthesis - in
		// its own words - while SQL Server, ClickHouse and MySqlConnector ALSO produce a second, unrelated
		// failure over the same providers ("Sequence contains no elements", "SourceOrdinal is an invalid value").
		// The two axes overlap, so no Configuration separates them.
		//
		// The copy modes do separate them, and a gate cannot target a [Values] argument, so each mode gets its own
		// method: DB2 answers its native path, and Informix answers everything except the batched one.
		[ActiveIssue(4615, Configurations = [TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllFirebird, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, ProviderName.SqlCe, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllSybase, TestProvName.AllDuckDB, TestProvName.AllYdb],
			Details = "no-declaration: Issue number taken from the test's own Description, which the bare attribute did not carry. Twenty-two wordings over two overlapping failure modes; see the comment above. Informix is absent: it inserts the row on the default path.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4615")]
		public void BulkCopyAutoOnlyDefault([DataSources(false)] string context)
		{
			BulkCopyAutoOnlyCore(context, BulkCopyType.Default);
		}

		[ActiveIssue(4615, Configurations = [TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, ProviderName.SqlCe, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllSybase, TestProvName.AllDuckDB, TestProvName.AllYdb],
			Details = "no-declaration: as BulkCopyAutoOnlyDefault - the batched mode is the one every named provider still gets wrong.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4615")]
		public void BulkCopyAutoOnlyMultipleRows([DataSources(false)] string context)
		{
			BulkCopyAutoOnlyCore(context, BulkCopyType.MultipleRows);
		}

		[ActiveIssue(4615, Configurations = [TestProvName.AllClickHouse, TestProvName.AllFirebird, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, ProviderName.SqlCe, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllSybase, TestProvName.AllDuckDB, TestProvName.AllYdb],
			Details = "no-declaration: as BulkCopyAutoOnlyDefault, minus DB2 and Informix - both answer their native bulk-copy path.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4615")]
		public void BulkCopyAutoOnlyProviderSpecific([DataSources(false)] string context)
		{
			BulkCopyAutoOnlyCore(context, BulkCopyType.ProviderSpecific);
		}

		// RowByRow inserts a row at a time, but with nothing to insert it still emits DEFAULT VALUES - the same
		// gap as the batched modes, in a different spelling. The providers that take DEFAULT VALUES pass; these
		// do not, and ClickHouse needs a declaration-free gate because its three drivers word it two ways.
		[ActiveIssue(4615, Configuration = TestProvName.AllClickHouse,
			Details = "no-declaration: a server syntax error on the MySql and Driver clients, a dropped connection on Octonica.")]
		[ActiveIssue(4615, Configuration = TestProvName.AllSapHana,
			ErrorMessage = "incorrect syntax near \"VALUES\"",
			Details = "no-issue: HANA has no DEFAULT VALUES. Type-less because the ODBC and native drivers raise their own.")]
		[ActiveIssue(4615, Configuration = TestProvName.AllYdb, ErrorTypeName = "Ydb.Sdk.Ado.YdbException",
			ErrorMessage = "Status: GenericError", Details = "no-issue: as the HANA half.")]
		[ActiveIssue(4615, Configuration = TestProvName.AllInformix, ErrorTypeName = "IBM.Data.Db2.DB2Exception",
			ErrorMessage = "A syntax error has occurred.", Details = "no-issue: as the HANA half.")]
		[ActiveIssue(4615, Configuration = ProviderName.SqlCe, ErrorTypeName = "System.Data.SqlServerCe.SqlCeException",
			ErrorMessage = "There was an error parsing the query.", Details = "no-issue: as the HANA half; the token offset differs per test, so the message stops before it.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4615")]
		public void BulkCopyAutoOnlyRowByRow([DataSources(false)] string context)
		{
			BulkCopyAutoOnlyCore(context, BulkCopyType.RowByRow);
		}

		void BulkCopyAutoOnlyCore(string context, BulkCopyType copyType)
		{
			var data = new IdentityOnlyField[]
			{
				new IdentityOnlyField()
			};

			using var db = new DataConnection(context);
			using var table = db.CreateLocalTable<IdentityOnlyField>();

			var options = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType };
			table.BulkCopy(options, data);

			var item = table.Single();

			Assert.That(item.Id, Is.EqualTo(1));
		}

		[ActiveIssue(4615, Configurations = [TestProvName.AllYdb, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, ProviderName.SqlCe, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllSybase, TestProvName.AllDuckDB],
			Details = "no-declaration: as BulkCopyAutoOnly - the same empty column list, the same overlapping pair of failure modes.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4615")]
		public void BulkCopySkipOnly(
			[DataSources(false)] string context,
			[Values(BulkCopyType.Default, BulkCopyType.MultipleRows)] BulkCopyType copyType)
		{
			BulkCopySkipOnlyCore(context, copyType);
		}

		// ProviderSpecific splits off for the same reason as its BulkCopyAutoOnly sibling: DB2's native path
		// inserts the row rather than building the empty column list, and a gate cannot target a [Values] argument.
		[ActiveIssue(4615, Configurations = [TestProvName.AllYdb, TestProvName.AllClickHouse, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, ProviderName.SqlCe, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllSybase, TestProvName.AllDuckDB],
			Details = "no-declaration: as BulkCopySkipOnly, minus DB2.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4615")]
		public void BulkCopySkipOnlyProviderSpecific([DataSources(false)] string context)
		{
			BulkCopySkipOnlyCore(context, BulkCopyType.ProviderSpecific);
		}

		[ActiveIssue(4615, Configuration = TestProvName.AllClickHouse,
			Details = "no-declaration: as BulkCopyAutoOnlyRowByRow.")]
		[ActiveIssue(4615, Configuration = TestProvName.AllSapHana,
			ErrorMessage = "incorrect syntax near \"VALUES\"", Details = "no-issue: as BulkCopyAutoOnlyRowByRow.")]
		[ActiveIssue(4615, Configuration = TestProvName.AllYdb, ErrorTypeName = "Ydb.Sdk.Ado.YdbException",
			ErrorMessage = "Status: GenericError", Details = "no-issue: as BulkCopyAutoOnlyRowByRow.")]
		[ActiveIssue(4615, Configuration = TestProvName.AllInformix, ErrorTypeName = "IBM.Data.Db2.DB2Exception",
			ErrorMessage = "A syntax error has occurred.", Details = "no-issue: as BulkCopyAutoOnlyRowByRow.")]
		[ActiveIssue(4615, Configuration = ProviderName.SqlCe, ErrorTypeName = "System.Data.SqlServerCe.SqlCeException",
			ErrorMessage = "There was an error parsing the query.", Details = "no-issue: as BulkCopyAutoOnlyRowByRow.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4615")]
		public void BulkCopySkipOnlyRowByRow([DataSources(false)] string context)
		{
			BulkCopySkipOnlyCore(context, BulkCopyType.RowByRow);
		}

		void BulkCopySkipOnlyCore(string context, BulkCopyType copyType)
		{
			var data = new SkipOnlyField[]
			{
				new SkipOnlyField()
			};

			using var db = new DataConnection(context);
			using var table = db.CreateLocalTable<SkipOnlyField>();

			var options = GetDefaultBulkCopyOptions(context) with { BulkCopyType = copyType };
			table.BulkCopy(options, data);

			var item = table.Single();

			Assert.That(item.Id, Is.Null);
		}

		// add more test cases
		sealed class MultipleRowsTable
		{
			[PrimaryKey]
			public int Id { get; set; }

			public decimal? DecimalValue1 { get; set; }

			public decimal? DecimalValue2 { get; set; }

			public static readonly MultipleRowsTable[] Data =
			[
				new MultipleRowsTable() { Id = 1, DecimalValue1 = null, DecimalValue2 = 1M },
				new MultipleRowsTable() { Id = 2, DecimalValue1 = 1.5M, DecimalValue2 = -2.6M },
			];
		}

		[Test(Description = "Test we type first row values properly")]
		public void MultipleRows_TestTyping([DataSources(false)] string context)
		{
			using var db = new DataConnection(context);
			using var table = db.CreateLocalTable<MultipleRowsTable>();

			var options = GetDefaultBulkCopyOptions(context) with { BulkCopyType = BulkCopyType.MultipleRows };
			table.BulkCopy(options, MultipleRowsTable.Data);

			var item = table.OrderBy(r => r.Id).ToArray();

			using (Assert.EnterMultipleScope())
			{
				for (var i = 0; i < 2; i++)
				{
					Assert.That(item[i].DecimalValue1, Is.EqualTo(MultipleRowsTable.Data[i].DecimalValue1).Within(FloatingPointDeltaPercent).Percent);
					Assert.That(item[i].DecimalValue2, Is.EqualTo(MultipleRowsTable.Data[i].DecimalValue2).Within(FloatingPointDeltaPercent).Percent);
				}
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1107")]
		public void BulkCopyDateTimeDiscriminatorColumn([DataSources(false)] string configuration)
		{
			using var db = GetDataContext(configuration);
			using (db.CreateLocalTable<DateTimeDiscriminatorRecord>())
			{
				((DataConnection)db).BulkCopy(GetDefaultBulkCopyOptions(configuration), new[] { new DateTimeDiscriminatorRecord() { TestDate = new DateTime(2018, 1, 1) } });
			}
		}

		[Table(Name = "DateTimeDiscriminator")]
		sealed class DateTimeDiscriminatorRecord
		{
			[Column(IsPrimaryKey = true)]
			public int Id { get; set; }

			[Column(IsDiscriminator = true)]
			public DateTime TestDate { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2433")]
		public void ProviderSpecificBulkCopyOfEnumColumn(
			[IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllPostgreSQL, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var itb = db.CreateLocalTable<BulkCopyResourceRecord>();
			var dto1 = new BulkCopyResourceRecord
			{
				ResourceID        = TestData.Guid1,
				Status            = BulkCopyResourceStatus.Used,
				ModifiedTimeStamp = TestData.DateTime - TimeSpan.FromHours(2),
				Id                = TestData.Guid2
			};

			var options = GetDefaultBulkCopyOptions(context) with
			{
				CheckConstraints       = true,
				BulkCopyType           = BulkCopyType.ProviderSpecific,
				MaxBatchSize           = 5000,
				UseInternalTransaction = false,
				NotifyAfter            = 2000,
				BulkCopyTimeout        = 0,
				RowsCopiedCallback     = i => { }
			};

			((DataConnection)db).BulkCopy(options, new[] { dto1 });
		}

		public enum BulkCopyResourceStatus
		{
			Undefined = 0,
			Used = 40,
			Finished = 88
		}

		[Table]
		public class BulkCopyResourceRecord
		{
			[Column]
			public Guid Id { get; set; }

			[Column]
			public BulkCopyResourceStatus Status { get; set; }

			[Column]
			public Guid ResourceID { get; set; }

			[Column]
			public DateTime? ModifiedTimeStamp { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3056")]
		public void BulkCopyDynamicColumnsStoreRowsToSchemaQualifiedTable([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var mappingSchema = new MappingSchema();
			var fm            = new FluentMappingBuilder(mappingSchema);

			fm.Entity<DynamicTableRow>()
				//.HasIdentity(x => Sql.Property<int>(x, "Id"))
				.Property(x => Sql.Property<string>(x, "Name"))
				.Property(x => Sql.Property<string>(x, "Description"))
				.Build();

			var rows = new List<DynamicTableRow>();
			var drow = new DynamicTableRow();
			drow.Properties.Add("Id", 1);
			drow.Properties.Add("Name", "n1");
			drow.Properties.Add("Description", "d0");
			rows.Add(drow);
			drow = new DynamicTableRow();
			drow.Properties.Add("Id", 2);
			drow.Properties.Add("Name", "n2");
			drow.Properties.Add("Description", "d00");
			rows.Add(drow);
			using (var db = (DataConnection)GetDataContext(context, mappingSchema))
			using (db.CreateLocalTable<DynamicBulkCopyTarget>())
			{
				var options = GetDefaultBulkCopyOptions(context) with
				{
					TableName    = DynamicBulkCopyTableName,
					SchemaName   = "dbo",
					MaxBatchSize = 100
				};

				db.BulkCopy(options, rows);
			}
		}

		private const string DynamicBulkCopyTableName = "Table_3056";
		[Table(DynamicBulkCopyTableName, Schema = "dbo")]
		sealed class DynamicBulkCopyTarget
		{
			[PrimaryKey, Identity]
			public int Id;

			[Column(DataType = DataType.VarChar, Length = 100)]
			public string? Name;

			[Column(DataType = DataType.VarChar, Length = 200)]
			public string? Description;

		}

		[Table]
		public class DynamicTableRow
		{
			[DynamicColumnsStore]
			public Dictionary<string, object> Properties = new Dictionary<string, object>();
		}
	}
}
