using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider.Oracle;
using LinqToDB.Mapping;
using LinqToDB.Internal.Common;

using NUnit.Framework;

using Shouldly;

namespace Tests.Extensions
{
	// Deliberate database-free probes cover both dialects, query caching and malformed raw SQL;
	// provider-backed OracleTests.ForUpdate cases cover execution and remote serialization.
	[TestFixture]
	public class OracleForUpdateTests
	{
		[Table("LockRows")]
		sealed class LockRow
		{
			[Column("LockId")] public int Id    { get; set; }
			[Column]           public int Value { get; set; }
		}

		static DataConnection CreateConnection(OracleVersion version)
		{
			var provider = OracleTools.GetDataProvider(version, OracleProvider.Managed);
			var options = new DataOptions()
				.UseConnectionString(provider, "Data Source=unused");
			return new DataConnection(options);
		}

		static IOracleSpecificQueryable<LockRow> OracleSource(DataConnection db)
		{
			return db
				.GetTable<LockRow>()
				.AsQueryable()
				.AsOracle();
		}

		static IQueryable<LockRow> LockedSource(ITable<LockRow> table, bool generic)
		{
			return generic
				? table.SubQueryHint("FOR UPDATE")
				: table
					.AsQueryable()
					.AsOracle()
					.ForUpdateHint();
		}

		static void AssertRejected(Action action, string message)
		{
			Assert.That(() => action(), Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(message));
		}

		[TestCase(OracleVersion.v11)]
		[TestCase(OracleVersion.v12)]
		public void GenericSubQueryHint(OracleVersion version)
		{
			using var db = CreateConnection(version);

			var sql = db
				.GetTable<LockRow>()
				.Where(r => r.Id > 0)
				.OrderBy(r => r.Id)
				.SubQueryHint("FOR UPDATE")
				.ToSqlQuery()
				.Sql;

			sql
				.TrimEnd()
				.ShouldEndWith("FOR UPDATE");
			var orderPosition = sql.IndexOf("ORDER BY", StringComparison.Ordinal);
			sql
				.IndexOf("FOR UPDATE", StringComparison.Ordinal)
				.ShouldBeGreaterThan(orderPosition);
		}

		static string LockSql(ITable<LockRow> table, string mode, params Expression<Func<LockRow, object?>>[] columns)
		{
			var source = table
				.AsQueryable()
				.AsOracle();

			IQueryable<LockRow> query;
			if (mode == "Expression")
			{
				Expression<Func<IOracleSpecificQueryable<LockRow>>> expression = () => source.ForUpdateHint(columns);
				query = source.Provider.CreateQuery<LockRow>(expression.Body);
			}
			else
				query = mode == "Wait"
					? source.ForUpdateWaitHint(5, columns)
					: source.ForUpdateHint(columns);

			return query
				.ToSqlQuery()
				.Sql;
		}

		[Test, QueryCacheTest]
		public void ColumnSelectorsReuseCachedQuery([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("Update", "Wait", "Expression")] string mode)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();
			table.ClearCache();

			LockSql(table, mode, r => r.Id);
			var misses = table.GetCacheMissCount();

			for (var i = 0; i < 3; i++)
			{
				LockSql(table, mode, r => r.Id);
				table
					.GetCacheMissCount()
					.ShouldBe(misses);
			}
		}

		[Test, QueryCacheTest]
		public void ChangedColumnSelectorsMissCache([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("Update", "Wait", "Expression")] string mode)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();
			table.ClearCache();

			LockSql(table, mode, r => r.Id);
			var misses = table.GetCacheMissCount();

			LockSql(table, mode, r => r.Value)
				.ShouldMatch("FOR UPDATE OF [A-Za-z0-9_]+\\.\"Value\"");
			table
				.GetCacheMissCount()
				.ShouldBe(misses + 1);

			LockSql(table, mode, r => r.Value);
			table
				.GetCacheMissCount()
				.ShouldBe(misses + 1);

			LockSql(table, mode, r => r.Id, r => r.Value);
			table
				.GetCacheMissCount()
				.ShouldBe(misses + 2);

			LockSql(table, mode, r => r.Value, r => r.Id)
				.ShouldMatch("FOR UPDATE OF [A-Za-z0-9_]+\\.\"Value\", [A-Za-z0-9_]+\\.\"LockId\"");
			table
				.GetCacheMissCount()
				.ShouldBe(misses + 3);
		}

		[Test, QueryCacheTest]
		public void MutatedSelectorArrayRendersNewColumn([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("Update", "Wait", "Expression")] string mode)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();
			table.ClearCache();

			var reused = new Expression<Func<LockRow, object?>>[] { r => r.Id };
			LockSql(table, mode, reused);
			var misses = table.GetCacheMissCount();

			reused[0] = r => r.Value;

			LockSql(table, mode, reused)
				.ShouldMatch("FOR UPDATE OF [A-Za-z0-9_]+\\.\"Value\"");
			table
				.GetCacheMissCount()
				.ShouldBe(misses + 1);
		}

		static IQueryable<LockRow> WindowSource(ITable<LockRow> table, bool generic, bool rowNumber)
		{
			var projection = table.Select(r => new LockRow
			{
				Id    = r.Id,
				Value = rowNumber ? (int)Sql.Window.RowNumber(w => w.OrderByDesc(r.Id)) : Sql.Window.Count(w => w),
			});

			return generic
				? projection.SubQueryHint("FOR UPDATE")
				: projection
					.AsOracle()
					.ForUpdateHint();
		}

		[Test]
		public void WindowFunctionTakeRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values] bool generic, [Values] bool rowNumber)
		{
			using var db = CreateConnection(version);
			var limited = WindowSource(db.GetTable<LockRow>(), generic, rowNumber)
				.Take(2);

			AssertRejected(() => limited.ToSqlQuery(), ErrorHelper.Oracle.Error_ForUpdateWindowLimit);
		}

		// First over a window projection already requires nesting, which cannot carry the lock.
		[Test]
		public void WindowFunctionFirstRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values] bool generic, [Values] bool rowNumber)
		{
			using var db = CreateConnection(version);
			var source = WindowSource(db.GetTable<LockRow>(), generic, rowNumber);

			AssertRejected(() => source.First(), ErrorHelper.Oracle.Error_ForUpdateNestedQuery);
		}

		[Test]
		public void WindowFunctionWithoutLimit([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values] bool generic, [Values] bool rowNumber)
		{
			using var db = CreateConnection(version);

			var sql = WindowSource(db.GetTable<LockRow>(), generic, rowNumber)
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("OVER");
			sql.ShouldContain("FOR UPDATE");
		}

		[Test]
		public void UnlockedWindowFunctionTakeUsesFetchNext()
		{
			using var db = CreateConnection(OracleVersion.v12);

			var sql = db
				.GetTable<LockRow>()
				.Select(r => Sql.Window.Count(w => w))
				.Take(2)
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("FETCH NEXT");
		}

		[Test]
		public void WindowFunctionInScalarSubquery([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();
			var inner = table.Select(r => Sql.Window.Count(w => w));

			var sql = table
				.Select(r => new LockRow { Id = r.Id, Value = inner.FirstOrDefault() })
				.AsOracle()
				.ForUpdateHint()
				.Take(2)
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("OVER");
			sql.ShouldContain("ROWNUM");
			sql.ShouldContain("FOR UPDATE");
		}

		[Test]
		public void LockingModeSuffix([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("Update", "NoWait", "SkipLocked", "Wait")] string mode)
		{
			using var db = CreateConnection(version);
			var source = OracleSource(db);
			var query = mode switch
			{
				"Update"     => source.ForUpdateHint(),
				"NoWait"     => source.ForUpdateNoWaitHint(),
				"SkipLocked" => source.ForUpdateSkipLockedHint(),
				"Wait"       => source.ForUpdateWaitHint(5),
				_            => throw new ArgumentOutOfRangeException(nameof(mode)),
			};
			var suffix = mode switch
			{
				"NoWait"     => "FOR UPDATE NOWAIT",
				"SkipLocked" => "FOR UPDATE SKIP LOCKED",
				"Wait"       => "FOR UPDATE WAIT 5",
				_            => OracleHints.ForUpdate,
			};

			query
				.ToSqlQuery()
				.Sql
				.TrimEnd()
				.ShouldEndWith(suffix);
		}

		[Test]
		public void ColumnSelectorsRenderOfList([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);

			var sql = OracleSource(db)
				.ForUpdateHint(r => r.Id, r => r.Value)
				.ToSqlQuery()
				.Sql;

			sql.ShouldMatch("FOR UPDATE OF [A-Za-z0-9_]+\\.\"LockId\", [A-Za-z0-9_]+\\.\"Value\"");
		}

		[Test]
		public void JoinColumnSelectorsQualifyEachTable([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);
			var query =
				from left in db.GetTable<LockRow>()
				join right in db.GetTable<LockRow>() on left.Id equals right.Id
				select new { left, right };

			var sql = query
				.AsOracle()
				.ForUpdateNoWaitHint(r => r.left.Id, r => r.right.Id)
				.ToSqlQuery()
				.Sql;

			var match = Regex.Match(sql, "FOR UPDATE OF ([A-Za-z0-9_]+)\\.\"LockId\", ([A-Za-z0-9_]+)\\.\"LockId\" NOWAIT");
			match
				.Success
				.ShouldBeTrue(sql);
			match
				.Groups[1]
				.Value
				.ShouldNotBe(match.Groups[2].Value);
		}

		[Test]
		public void ComputedColumnSelectorRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);
			var computed = OracleSource(db)
				.ForUpdateHint(r => r.Id + 1);

			Assert.That(() => computed.ToSqlQuery(), Throws.TypeOf<LinqToDBException>());
		}

		[Test]
		public void DuplicateLockHintsRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);
			var duplicate = OracleSource(db)
				.ForUpdateHint()
				.ForUpdateNoWaitHint();

			Assert.That(() => duplicate.ToSqlQuery(), Throws.TypeOf<LinqToDBException>());
		}

		[Test]
		public void ExpressionOverloads([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);
			var source = OracleSource(db);
			Expression<Func<LockRow, object?>>[][] targets =
			{
				new Expression<Func<LockRow, object?>>[] { r => r.Id },
				new Expression<Func<LockRow, object?>>[] { r => r.Value },
				new Expression<Func<LockRow, object?>>[] { r => r.Id, r => r.Value },
			};
			var physicalColumns = new[] { "LockId", "Value", "LockId" };

			for (var i = 0; i < targets.Length; i++)
			{
				var columns = targets[i];
				Expression<Func<IOracleSpecificQueryable<LockRow>>>[] expressions =
				{
					() => source.ForUpdateHint(columns),
					() => source.ForUpdateNoWaitHint(columns),
					() => source.ForUpdateSkipLockedHint(columns),
					() => source.ForUpdateWaitHint(5, columns),
					() => db
						.GetTable<LockRow>()
						.Where(r => r.Id > 0)
						.AsOracle()
						.ForUpdateHint(columns),
				};

				foreach (var expression in expressions)
				{
					var sql = source
						.Provider
						.CreateQuery<LockRow>(expression.Body)
						.ToSqlQuery()
						.Sql;

					sql.ShouldContain("FOR UPDATE OF ");
					var suffix = sql.Substring(sql.IndexOf("FOR UPDATE", StringComparison.Ordinal));
					suffix.ShouldContain($".\"{physicalColumns[i]}\"");
					if (i == 1)
						suffix.ShouldNotContain("\"LockId\"");
				}
			}
		}

		[Test]
		public void QueryDependentArguments([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);
			var source = OracleSource(db);

			foreach (var seconds in new[] { 0, 5, 10 })
			{
				Expression<Func<IOracleSpecificQueryable<LockRow>>> expression = () => source.ForUpdateWaitHint(seconds, r => r.Id);

				var sql = source
					.Provider
					.CreateQuery<LockRow>(expression.Body)
					.ToSqlQuery()
					.Sql;

				sql
					.TrimEnd()
					.ShouldEndWith($"WAIT {seconds}");
			}
		}

		[Test]
		public void NegativeWaitHintRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);
			var source = OracleSource(db);
			var negative = -1;
			Expression<Func<IOracleSpecificQueryable<LockRow>>> invalid = () => source.ForUpdateWaitHint(negative);
			var invalidQuery = source.Provider.CreateQuery<LockRow>(invalid.Body);

			Assert.That(() => invalidQuery.ToSqlQuery(), Throws.TypeOf<ArgumentOutOfRangeException>());
			Assert.That(() => source.ForUpdateWaitHint(-1), Throws.TypeOf<ArgumentOutOfRangeException>());
		}

		[Test]
		public void CompiledLockingQuery([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);
			var compiled = CompiledQuery.Compile((DataConnection connection, int seconds) => connection
				.GetTable<LockRow>()
				.AsQueryable()
				.AsOracle()
				.ForUpdateWaitHint(seconds, r => r.Id)
				.Where(r => r.Value >= 0));

			foreach (var seconds in new[] { 0, 5, 10 })
			{
				var sql = compiled(db, seconds)
					.ToSqlQuery()
					.Sql;

				sql
					.TrimEnd()
					.ShouldEndWith($"WAIT {seconds}");
			}
		}

		// The selectors are read on every execution: a compiled query must not keep locking the columns of its first one.
		[Test]
		public void CompiledQueryRendersChangedCapturedSelectors([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);
			var columns  = new Expression<Func<LockRow, object?>>[] { r => r.Id };
			var compiled = CompiledQuery.Compile<DataConnection, IQueryable<LockRow>>(connection => connection
				.GetTable<LockRow>()
				.AsQueryable()
				.AsOracle()
				.ForUpdateHint(columns));

			compiled(db)
				.ToSqlQuery()
				.Sql
				.ShouldMatch("FOR UPDATE OF [A-Za-z0-9_]+\\.\"LockId\"");

			columns[0] = r => r.Value;

			compiled(db)
				.ToSqlQuery()
				.Sql
				.ShouldMatch("FOR UPDATE OF [A-Za-z0-9_]+\\.\"Value\"");

			columns = new Expression<Func<LockRow, object?>>[] { r => r.Value, r => r.Id };

			compiled(db)
				.ToSqlQuery()
				.Sql
				.ShouldMatch("FOR UPDATE OF [A-Za-z0-9_]+\\.\"Value\", [A-Za-z0-9_]+\\.\"LockId\"");
		}

		[Test]
		public void NullColumnSelectorRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);
			var table   = db.GetTable<LockRow>();
			var columns = new Expression<Func<LockRow, object?>>[] { null! };

			Assert.That(() => LockSql(table, "Expression", columns), Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
		}

		static IOracleSpecificQueryable<LockRow> OptimizedSource(DataConnection db)
		{
			return OracleSource(db)
				.QueryHint(OracleHints.Hint.AllRows);
		}

		[Test]
		public void OptimizerHintWithoutLock([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);

			var sql = OptimizedSource(db)
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("SELECT /*+ ALL_ROWS */");
			sql.ShouldNotContain("FOR UPDATE");
		}

		[Test]
		public void OptimizerHintWithLock([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);

			var sql = OptimizedSource(db)
				.ForUpdateHint()
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("SELECT /*+ ALL_ROWS */");
			sql
				.TrimEnd()
				.ShouldEndWith("FOR UPDATE");
		}

		[Test]
		public void OptimizerHintInNestedQuery([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);
			var nested = OptimizedSource(db)
				.AsSubQuery();

			var sql = db
				.GetTable<LockRow>()
				.Where(r => nested.Any(s => s.Id == r.Id))
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("ALL_ROWS");
			sql.ShouldNotContain("FOR UPDATE");
		}

		[Test]
		public void RejectUnsupportedShapes(
			[Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("Join", "Exists", "Scalar", "Contains", "Apply", "Cte", "Concat", "Union", "Distinct", "DistinctBeforeHint", "OrderedTake", "OrderedTakeBeforeHint", "Skip", "SkipBeforeHint", "Group")] string shape)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();
			var locked = table.SubQueryHint("FOR UPDATE");
			var values = locked.Select(y => y.Value);
			var ids = locked.Select(y => y.Id);
			IQueryable<LockRow> query = shape switch
			{
				"Join"        =>
					from x in locked.AsSubQuery()
					join y in table on x.Id equals y.Id
					select x,
				"Exists"      => table.Where(x => locked.Any(y => y.Id == x.Id)),
				"Scalar"      => table.Select(x => new LockRow { Id = x.Id, Value = values.FirstOrDefault() }),
				"Contains"    => table.Where(x => ids.Contains(x.Id)),
				"Apply"       =>
					from x in table
					from y in locked.Where(y => y.Id == x.Id)
					select y,
				"Cte"         => locked.AsCte(),
				"Concat"      => locked.Concat(table),
				"Union"       => locked.Union(table),
				"Distinct"    => locked.Distinct(),
				"DistinctBeforeHint" => table
					.Distinct()
					.SubQueryHint("FOR UPDATE"),
				"OrderedTake" => locked
					.OrderBy(x => x.Id)
					.Take(1),
				"OrderedTakeBeforeHint" => table
					.OrderBy(x => x.Id)
					.Take(1)
					.SubQueryHint("FOR UPDATE"),
				"Skip"        => locked
					.Skip(1)
					.Take(1),
				"SkipBeforeHint" => table
					.Skip(1)
					.Take(1)
					.SubQueryHint("FOR UPDATE"),
				"Group"       => locked
					.GroupBy(r => r.Id)
					.Select(g => new LockRow { Id = g.Key, Value = g.Count() }),
				_             => throw new ArgumentOutOfRangeException(nameof(shape)),
			};
			var message = shape switch
			{
				"Distinct" or "DistinctBeforeHint" or "Group"                          => ErrorHelper.Oracle.Error_ForUpdateAggregation,
				"OrderedTake" or "OrderedTakeBeforeHint" or "Skip" or "SkipBeforeHint" => ErrorHelper.Oracle.Error_ForUpdateLimit,
				_                                                                      => ErrorHelper.Oracle.Error_ForUpdateNestedQuery,
			};

			AssertRejected(() => query.ToSqlQuery(), message);
		}

		[Test]
		public void SimpleLockedTake([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);

			var sql = db
				.GetTable<LockRow>()
				.Where(x => x.Id == 1 || x.Value == 2)
				.SubQueryHint("FOR UPDATE")
				.Take(2)
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("ROWNUM");
			sql.ShouldNotContain("FETCH NEXT");
		}

		[Test]
		public void SkipLockedLimits([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values] bool generic, [Values("Take", "First", "FirstOrDefault", "Single", "SingleOrDefault")] string operation)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();
			var source = generic
				? table.SubQueryHint("  for\tupdate skip\tlocked  ")
				: table
					.AsQueryable()
					.AsOracle()
					.ForUpdateSkipLockedHint();
			Expression<Func<object?>> expression = operation switch
			{
				"Take"            => () => source.Take(2),
				"First"           => () => source.First(),
				"FirstOrDefault"  => () => source.FirstOrDefault(),
				"Single"          => () => source.Single(),
				"SingleOrDefault" => () => source.SingleOrDefault(),
				_                 => throw new ArgumentOutOfRangeException(nameof(operation)),
			};
			var query = source.Provider.CreateQuery<LockRow>(expression.Body);

			AssertRejected(() => query.ToSqlQuery(), ErrorHelper.Oracle.Error_ForUpdateSkipLockedLimit);
		}

		[Test]
		public void GenericSkipLockedLimits([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("FOR UPDATE SKIP LOCKED /* tail */", "FOR UPDATE SKIP /* middle */ LOCKED -- tail", "FOR UPDATE OF \"SKIP\"\" LOCKED\" SKIP LOCKED")] string hint,
			[Values(0, 1, 5)] int count, [Values] bool hintFirst)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();
			var limited = hintFirst
				? table
					.SubQueryHint(hint)
					.Take(count)
				: table
					.Take(count)
					.SubQueryHint(hint);

			AssertRejected(() => limited.ToSqlQuery(), ErrorHelper.Oracle.Error_ForUpdateSkipLockedLimit);
		}

		[Test]
		public void GenericSkipLockedWithoutLimit([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("FOR UPDATE SKIP LOCKED /* tail */", "FOR UPDATE SKIP /* middle */ LOCKED -- tail", "FOR UPDATE OF \"SKIP\"\" LOCKED\" SKIP LOCKED")] string hint)
		{
			using var db = CreateConnection(version);

			var sql = db
				.GetTable<LockRow>()
				.SubQueryHint(hint)
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain(hint);
		}

		[Test]
		public void GenericLockColumnNames([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("FOR UPDATE OF SKIP, LOCKED", "FOR UPDATE OF \"SKIP LOCKED\"", "FOR UPDATE OF \"SKIP\"\" LOCKED\"")] string hint)
		{
			using var db = CreateConnection(version);

			var sql = db
				.GetTable<LockRow>()
				.SubQueryHint(hint)
				.Take(1)
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("ROWNUM");
			sql.ShouldContain(hint);
		}

		[Test]
		public void NegativeWait()
		{
			Assert.That(() => OracleHints.Wait(-1), Throws.TypeOf<ArgumentOutOfRangeException>());
		}

		[Test]
		public void TerminalOperators([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("First", "Single", "FirstOrDefault", "SingleOrDefault")] string operation,
			[Values("Update", "NoWait", "Wait")] string mode)
		{
			using var db = CreateConnection(version);
			var table = OracleSource(db);
			var locked = mode switch
			{
				"Update" => table.ForUpdateHint(),
				"NoWait" => table.ForUpdateNoWaitHint(),
				"Wait"   => table.ForUpdateWaitHint(1),
				_        => throw new ArgumentOutOfRangeException(nameof(mode)),
			};
			var source = locked.Where(r => r.Id == 1);
			Expression<Func<LockRow?>> expression = operation switch
			{
				"First"           => () => source.First(),
				"Single"          => () => source.Single(),
				"FirstOrDefault"  => () => source.FirstOrDefault(),
				"SingleOrDefault" => () => source.SingleOrDefault(),
				_                 => throw new ArgumentOutOfRangeException(nameof(operation)),
			};
			var suffix = mode switch
			{
				"NoWait" => "NOWAIT",
				"Wait"   => "WAIT 1",
				_        => "FOR UPDATE",
			};

			var sql = source
				.Provider
				.CreateQuery<LockRow>(expression.Body)
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("ROWNUM");
			sql.ShouldNotContain("FETCH NEXT");
			sql
				.TrimEnd()
				.ShouldEndWith(suffix);
		}

		[Test]
		public void DmlSql([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("Delete", "Update", "Insert")] string operation, [Values] bool generic)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();
			var source = LockedSource(table, generic);
			Expression<Func<int>> expression = operation switch
			{
				"Delete" => () => source
					.Where(r => r.Id == 1)
					.Delete(),
				"Update" => () => source
					.Where(r => r.Id == 1)
					.Set(r => r.Value, 42)
					.Update(),
				"Insert" => () => source
					.Insert(table, r => new LockRow { Id = r.Id + 10, Value = r.Value }),
				_ => throw new ArgumentOutOfRangeException(nameof(operation)),
			};

			var sql = table
				.Provider
				.CreateQuery<int>(expression.Body)
				.ToSqlQuery()
				.Sql;

			sql.ShouldNotContain("FOR UPDATE");
			sql.ShouldContain(operation.ToUpperInvariant());
		}

		[Test]
		public void GenericHintRecognition([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);

			var sql = db
				.GetTable<LockRow>()
				.SubQueryHint("  for\t\u00a0update NOWAIT")
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("for\t\u00a0update NOWAIT");
		}

		[Test]
		public void GenericNonLockingHintsRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("FOR SHARE", "FOR KEY SHARE", "FOR NO KEY UPDATE", "FORUPDATE", "FOR UPDATE_X", "FOR UPDAT")] string hint)
		{
			using var db = CreateConnection(version);
			var query = db
				.GetTable<LockRow>()
				.SubQueryHint(hint);

			AssertRejected(() => query.ToSqlQuery(), ErrorHelper.Oracle.Error_ForUpdateUnsupportedHint);
		}

		[Test]
		public void GenericCommentedHintRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);
			var commented = db
				.GetTable<LockRow>()
				.SubQueryHint("/* FOR UPDATE */");

			Assert.That(() => commented.ToSqlQuery(), Throws.TypeOf<LinqToDBException>());
		}

		[Test]
		public void LoadWithSql([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);
			var query = db
				.GetTable<Tests.Model.Parent>()
				.AsQueryable()
				.AsOracle()
				.ForUpdateHint()
				.LoadWith(r => r.Children)
				.WithSeparateLoadStrategy();

			AssertRejected(() => query.ToSqlQuery(), ErrorHelper.Oracle.Error_ForUpdateNestedQuery);
		}

		[Test]
		public void MergeLockedSource([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values] bool generic)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();
			var merge = table
				.Merge()
				.Using(LockedSource(table, generic))
				.On((target, row) => target.Id == row.Id)
				.UpdateWhenMatched();

			// Rejection must happen while building MERGE, before opening the unused connection.
			AssertRejected(() => merge.Merge(), ErrorHelper.Oracle.Error_ForUpdateNestedQuery);
		}

		[Test]
		public void AggregateLockingQueries([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values] bool generic, [Values("Count", "Max")] string operation)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();
			var source = LockedSource(table, generic);
			Expression<Func<int>> expression = operation == "Count"
				? () => source.Count()
				: () => source.Max(r => r.Value);
			var query = table.Provider.CreateQuery<int>(expression.Body);

			AssertRejected(() => query.ToSqlQuery(), ErrorHelper.Oracle.Error_ForUpdateAggregation);
		}

		[Test]
		public void MultiInsertLockedSource([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values] bool generic)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();
			var insert = LockedSource(table, generic)
				.MultiInsert()
				.Into(table, r => new LockRow { Id = r.Id + 10, Value = r.Value });

			AssertRejected(() => insert.Insert(), ErrorHelper.Oracle.Error_ForUpdateNestedQuery);
		}

		[Test]
		public void GenericParameterizedHints([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("Single", "Null", "Array")] string form)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();
			var query = form switch
			{
				"Single" => table.SubQueryHint("FOR UPDATE", hintParameter: 1),
				"Null"   => table.SubQueryHint("FOR UPDATE", hintParameter: (object?)null),
				"Array"  => table.SubQueryHint("FOR UPDATE", hintParameters: new[] { 1, 2 }),
				_        => throw new ArgumentOutOfRangeException(nameof(form)),
			};

			AssertRejected(() => query.ToSqlQuery(), ErrorHelper.Oracle.Error_ForUpdateHintParameters);
		}

		// The empty array runs again after the non-empty ones to show it still locks.
		[Test]
		public void GenericEmptyHintParameters([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();

			foreach (var parameters in new[] { Array.Empty<int>(), new[] { 1 }, new[] { 1, 2 }, Array.Empty<int>() })
			{
				var query = table
					.SubQueryHint("FOR UPDATE", hintParameters: parameters)
					.Take(1);

				if (parameters.Length != 0)
				{
					AssertRejected(() => query.ToSqlQuery(), ErrorHelper.Oracle.Error_ForUpdateHintParameters);
					continue;
				}

				var sql = query
					.ToSqlQuery()
					.Sql;

				sql.ShouldContain("ROWNUM");
				sql
					.TrimEnd()
					.ShouldEndWith("FOR UPDATE");
			}
		}

		[Test]
		public void TakeArguments([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values(0, 1, 5)] int count)
		{
			using var db = CreateConnection(version);

			var sql = db
				.GetTable<LockRow>()
				.SubQueryHint("FOR UPDATE")
				.Take(count)
				.ToSqlQuery(new SqlGenerationOptions { InlineParameters = true })
				.Sql;

			sql.ShouldNotContain("FETCH NEXT");
			sql.ShouldContain("FOR UPDATE");
			if (count > 0)
				sql.ShouldContain($"ROWNUM <= {count}");
		}

		[Test]
		public void UnlockedTakeUsesFetchNext()
		{
			using var db = CreateConnection(OracleVersion.v12);

			var sql = db
				.GetTable<LockRow>()
				.Take(2)
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("FETCH NEXT");
		}
	}
}
