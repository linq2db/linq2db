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

		static IQueryable<LockRow> LockedSource(ITable<LockRow> table, bool generic, string mode = "Update")
		{
			var source = table
				.AsQueryable()
				.AsOracle();

			return (mode, generic) switch
			{
				("Update",     true)  => table.SubQueryHint("FOR UPDATE"),
				("NoWait",     true)  => table.SubQueryHint("FOR UPDATE NOWAIT"),
				("SkipLocked", true)  => table.SubQueryHint("FOR UPDATE SKIP LOCKED"),
				("Wait",       true)  => table.SubQueryHint("FOR UPDATE WAIT 10"),
				("Update",     false) => source.ForUpdateHint(),
				("NoWait",     false) => source.ForUpdateNoWaitHint(),
				("SkipLocked", false) => source.ForUpdateSkipLockedHint(),
				("Wait",       false) => source.ForUpdateWaitHint(10),
				_                     => throw new ArgumentOutOfRangeException(nameof(mode)),
			};
		}

		static string DmlSql(ITable<LockRow> table, IQueryable<LockRow> source, string operation)
		{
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
				_        => throw new ArgumentOutOfRangeException(nameof(operation)),
			};

			return table
				.Provider
				.CreateQuery<int>(expression.Body)
				.ToSqlQuery()
				.Sql;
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

			AssertRejected(() => computed.ToSqlQuery(), ErrorHelper.Oracle.Error_ForUpdateColumns);
		}

		// The selector reads a column of the derived table, which still maps to a field below it.
		[Test]
		public void DerivedTableColumnSelector([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);

			var sql = db
				.GetTable<LockRow>()
				.AsSubQuery()
				.Where(r => r.Id > 0)
				.AsOracle()
				.ForUpdateHint(r => r.Id)
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("r.\"LockId\" as \"Id\"");
			sql.ShouldMatch("FOR UPDATE OF [A-Za-z0-9_]+\\.\"Id\"");
		}

		[Test]
		public void DuplicateLockHintsRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);

			var duplicate = OracleSource(db)
				.ForUpdateHint()
				.ForUpdateNoWaitHint();

			AssertRejected(() => duplicate.ToSqlQuery(), ErrorHelper.Oracle.Error_ForUpdateMultipleClauses);
		}

		[Test]
		public void DuplicateLockHintsInDmlRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);

			var duplicate = OracleSource(db)
				.ForUpdateHint()
				.ForUpdateSkipLockedHint();

			AssertRejected(() => DmlSql(db.GetTable<LockRow>(), duplicate, "Delete"), ErrorHelper.Oracle.Error_ForUpdateMultipleClauses);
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

				(string Ending, Expression<Func<IOracleSpecificQueryable<LockRow>>> Expression)[] overloads =
				{
					("\"",           () => source.ForUpdateHint(columns)),
					(" NOWAIT",      () => source.ForUpdateNoWaitHint(columns)),
					(" SKIP LOCKED", () => source.ForUpdateSkipLockedHint(columns)),
					(" WAIT 5",      () => source.ForUpdateWaitHint(5, columns)),
					("\"",           () => db
						.GetTable<LockRow>()
						.Where(r => r.Id > 0)
						.AsOracle()
						.ForUpdateHint(columns)),
				};

				foreach (var (ending, expression) in overloads)
				{
					var sql = source
						.Provider
						.CreateQuery<LockRow>(expression.Body)
						.ToSqlQuery()
						.Sql;

					sql.ShouldContain("FOR UPDATE OF ");

					var suffix = sql.Substring(sql.IndexOf("FOR UPDATE", StringComparison.Ordinal));

					suffix.ShouldContain($".\"{physicalColumns[i]}\"");

					suffix
						.TrimEnd()
						.ShouldEndWith(ending);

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
		public void DmlOmitsPlainLock([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("Delete", "Update")] string operation, [Values] bool generic)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();

			var sql = DmlSql(table, LockedSource(table, generic), operation);

			sql.ShouldContain(operation.ToUpperInvariant());
			sql.ShouldBe(DmlSql(table, table, operation));
		}

		[Test]
		public void JoinedDmlLockRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("Delete", "Update")] string operation, [Values] bool generic)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();

			var joined =
				from left in table
				join right in table on left.Value equals right.Id
				select left;

			var source = generic
				? joined.SubQueryHint("FOR UPDATE")
				: joined
					.AsOracle()
					.ForUpdateHint();

			DmlSql(table, joined, operation)
				.ShouldContain("EXISTS");

			AssertRejected(() => DmlSql(table, source, operation), ErrorHelper.Oracle.Error_ForUpdateDml);
		}

		[Test]
		public void AssociationDmlLockRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("Delete", "Update")] string operation, [Values] bool targetColumn)
		{
			using var db = CreateConnection(version);

			var children = db.GetTable<Tests.Model.Child>()
				.Where(c => c.ParentID == 1)
				.AsOracle();

			var source = targetColumn
				? children.ForUpdateHint(c => c.ChildID, c => c.Parent!.ParentID)
				: children.ForUpdateHint(c => c.Parent!.ParentID);

			Expression<Func<int>> command = operation == "Delete"
				? () => source.Delete()
				: () => source
					.Set(c => c.ChildID, 7)
					.Update();

			var query = source.Provider.CreateQuery<int>(command.Body);

			AssertRejected(() => query.ToSqlQuery(), ErrorHelper.Oracle.Error_ForUpdateDml);
		}

		[Test]
		public void DifferentTargetUpdateRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values] bool generic)
		{
			using var db = CreateConnection(version);
			var table  = db.GetTable<LockRow>();
			var target = table.TableName("OtherRows");
			var source = LockedSource(table, generic);

#pragma warning disable CS0618 // This overload can update a table absent from the source query.
			Expression<Func<int>> command = () => source.Update(target, r => new LockRow { Value = r.Value });
#pragma warning restore CS0618

			var query = source.Provider.CreateQuery<int>(command.Body);

			AssertRejected(() => query.ToSqlQuery(), ErrorHelper.Oracle.Error_ForUpdateDml);
		}

		static IQueryable<LockRow> JoinedSource(ITable<LockRow> table, string shape)
		{
			return shape switch
			{
				"Table"      => table,
				"InnerJoin"  =>
					from left in table
					join right in table on left.Value equals right.Id
					select left,
				"UnreadJoin" =>
					from left in table
					from right in table
						.HasUniqueKey(r => r.Id)
						.LeftJoin(r => r.Id == left.Value)
					select left,
				_            => throw new ArgumentOutOfRangeException(nameof(shape)),
			};
		}

		// OF limits the lock to the rows of its table, whatever else the query joins.
		[Test]
		public void DmlTargetColumnLock([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("Delete", "Update")] string operation, [Values("Table", "InnerJoin", "UnreadJoin")] string shape)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();
			var joined = JoinedSource(table, shape);

			var source = joined
				.AsOracle()
				.ForUpdateHint(r => r.Id);

			var sql = DmlSql(table, source, operation);

			sql.ShouldContain(operation.ToUpperInvariant());
			sql.ShouldBe(DmlSql(table, joined, operation));
		}

		[Test]
		public void UnreadJoinDmlLockRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("Delete", "Update")] string operation, [Values] bool generic)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();
			var joined = JoinedSource(table, "UnreadJoin");

			var source = generic
				? joined.SubQueryHint("FOR UPDATE")
				: joined
					.AsOracle()
					.ForUpdateHint();

			AssertRejected(() => DmlSql(table, source, operation), ErrorHelper.Oracle.Error_ForUpdateDml);
		}

		static IQueryable<Tests.Model.Child> LockedChildren(DataConnection db, bool? generic, string shape)
		{
			var table   = db.GetTable<Tests.Model.Child>();
			var parents = db.GetTable<Tests.Model.Parent>();
			var values  = new int?[] { 1, 2 };

			return shape switch
			{
				"Table"             => Lock(table),
				"FilterBefore"      => Lock(table.Where(c => c.ParentID == 1)),
				"FilterAfter"       => Lock(table)
					.Where(c => c.ParentID == 1),
				"FilterBoth"        => Lock(table.Where(c => c.ParentID == 1))
					.Where(c => c.ChildID > 0),
				"FilterList"        => Lock(table.Where(c => values.Contains(c.ParentID))),
				"FilterExists"      => Lock(table.Where(c => parents.Any(p => p.Value1 == c.ParentID))),
				"OrderBefore"       => Lock(table.OrderBy(c => c.ChildID)),
				"AssociationBefore" => Lock(table.Where(c => c.Parent!.Value1 == 1)),
				"AssociationAfter"  => Lock(table)
					.Where(c => c.Parent!.Value1 == 1),
				"AssociationLater"  => Lock(table.Where(c => c.ParentID == 1))
					.Where(c => c.Parent!.Value1 == 1),
				"AssociationOrder"  => Lock(table.OrderBy(c => c.Parent!.Value1)),
				"AssociationList"   => Lock(table.Where(c => values.Contains(c.Parent!.Value1))),
				"AssociationExists" => Lock(table.Where(c => parents.Any(p => p.Value1 == c.Parent!.Value1))),
				"AssociationNested" => Lock(table.Where(c => c.Parent!.Children.Any(x => x.ChildID > 5))),
				"RequiredBefore"    => Lock(table.Where(c => c.Parent1!.Value1 == 1)),
				"RequiredList"      => Lock(table.Where(c => values.Contains(c.Parent1!.Value1))),
				"RequiredExists"    => Lock(table.Where(c => parents.Any(p => p.Value1 == c.Parent1!.Value1))),
				_                   => throw new ArgumentOutOfRangeException(nameof(shape)),
			};

			IQueryable<Tests.Model.Child> Lock(IQueryable<Tests.Model.Child> source)
			{
				return PlainLock(source, generic);
			}
		}

		static IQueryable<T> PlainLock<T>(IQueryable<T> source, bool? generic)
			where T : notnull
		{
			return generic switch
			{
				null  => source,
				true  => source.SubQueryHint("FOR UPDATE"),
				false => source
					.AsOracle()
					.ForUpdateHint(),
			};
		}

		static string SetterSql(DataConnection db, IQueryable<Tests.Model.Child> source, string setter)
		{
			var parents = db.GetTable<Tests.Model.Parent>();

			Expression<Func<Tests.Model.Child, int>> value = setter switch
			{
				"Constant"            => c => 7,
				"Count"               => c => parents.Count(p => p.ParentID == c.ParentID),
				"First"               => c => parents
					.Where(p => p.ParentID == c.ParentID)
					.Select(p => p.ParentID)
					.FirstOrDefault(),
				"Association"         => c => c.Parent!.Value1 ?? 0,
				"RequiredAssociation" => c => c.Parent1!.Value1 ?? 0,
				_                     => throw new ArgumentOutOfRangeException(nameof(setter)),
			};

			Expression<Func<int>> command = () => source
				.Set(c => c.ChildID, value)
				.Update();

			return source
				.Provider
				.CreateQuery<int>(command.Body)
				.ToSqlQuery()
				.Sql;
		}

		static readonly string[] _targetOnlyShapes =
		[
			"Table", "FilterBefore", "FilterAfter", "FilterBoth", "FilterList", "FilterExists", "OrderBefore",
		];

		static readonly string[] _associationFilters =
		[
			"AssociationBefore", "AssociationAfter", "AssociationLater",
			"AssociationList", "AssociationExists", "AssociationNested",
			"RequiredBefore", "RequiredList", "RequiredExists",
		];

		static readonly string[] _associationShapes = [.. _associationFilters, "AssociationOrder"];

		// A setter reads another table on its own: the locked query still covers only the target.
		[Test]
		public void SetterSourcesOmitPlainLock([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[ValueSource(nameof(_targetOnlyShapes))] string shape,
			[Values("Count", "First", "Association", "RequiredAssociation")] string setter, [Values] bool generic)
		{
			using var db = CreateConnection(version);

			var sql = SetterSql(db, LockedChildren(db, generic, shape), setter);

			sql.ShouldContain("\"Parent\"");
			sql.ShouldBe(SetterSql(db, LockedChildren(db, null, shape), setter));
		}

		// Here the locked query itself reads Parent, whose rows the UPDATE would leave unlocked.
		[Test]
		public void AssociationReadByLockedQueryRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[ValueSource(nameof(_associationShapes))] string shape,
			[Values("Constant", "Count", "Association")] string setter, [Values] bool generic)
		{
			using var db = CreateConnection(version);
			var source = LockedChildren(db, generic, shape);

			AssertRejected(() => SetterSql(db, source, setter), ErrorHelper.Oracle.Error_ForUpdateDml);
		}

		static string DeleteSql(IQueryable<Tests.Model.Child> source)
		{
			Expression<Func<int>> command = () => source.Delete();

			return source
				.Provider
				.CreateQuery<int>(command.Body)
				.ToSqlQuery()
				.Sql;
		}

		[Test]
		public void FilteredDeleteOmitsPlainLock([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[ValueSource(nameof(_targetOnlyShapes))] string shape, [Values] bool generic)
		{
			using var db = CreateConnection(version);

			var sql = DeleteSql(LockedChildren(db, generic, shape));

			sql.ShouldContain("DELETE");
			sql.ShouldBe(DeleteSql(LockedChildren(db, null, shape)));
		}

		// DELETE ignores ORDER BY, so only a filter can make it read Parent.
		[Test]
		public void AssociationReadByLockedDeleteRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[ValueSource(nameof(_associationFilters))] string shape, [Values] bool generic)
		{
			using var db = CreateConnection(version);
			var source = LockedChildren(db, generic, shape);

			AssertRejected(() => DeleteSql(source), ErrorHelper.Oracle.Error_ForUpdateDml);
		}

		// The user's own join belongs to the locked query even when only the setter reads it.
		[Test]
		public void JoinReadBySetterRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values] bool generic)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();

			var joined =
				from left in table
				from right in table
					.HasUniqueKey(r => r.Id)
					.LeftJoin(r => r.Id == left.Value)
				select new { left, right };

			var source = generic
				? joined.SubQueryHint("FOR UPDATE")
				: joined
					.AsOracle()
					.ForUpdateHint();

			Expression<Func<int>> command = () => source.Update(r => r.left, r => new LockRow { Value = r.right.Value });
			var query = source.Provider.CreateQuery<int>(command.Body);

			AssertRejected(() => query.ToSqlQuery(), ErrorHelper.Oracle.Error_ForUpdateDml);
		}

		sealed class ChildRow
		{
			public Tests.Model.Child Child { get; set; } = null!;
			public int?              Value { get; set; }
		}

		static IQueryable<ChildRow> ProjectedChildren(DataConnection db, bool required)
		{
			var table = db.GetTable<Tests.Model.Child>();

			return required
				? table.Select(c => new ChildRow { Child = c, Value = c.Parent1!.Value1 })
				: table.Select(c => new ChildRow { Child = c, Value = c.Parent!.Value1 });
		}

		static string ProjectedDmlSql(IQueryable<ChildRow> source, string operation)
		{
			Expression<Func<int>> command = operation switch
			{
				"UpdateRead"     => () => source.Update(r => r.Child, r => new Tests.Model.Child { ChildID = r.Value ?? 0 }),
				"UpdateConstant" => () => source.Update(r => r.Child, r => new Tests.Model.Child { ChildID = 7 }),
				"Delete"         => () => source
					.Select(r => r.Child)
					.Delete(),
				_                => throw new ArgumentOutOfRangeException(nameof(operation)),
			};

			return source
				.Provider
				.CreateQuery<int>(command.Body)
				.ToSqlQuery()
				.Sql;
		}

		static void AssertLocksParent<T>(IQueryable<T> locked)
		{
			var sql = locked
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("JOIN \"Parent\"");

			sql
				.TrimEnd()
				.ShouldEndWith("FOR UPDATE");
		}

		// Documented limit: an association read only by the projection looks like one joined by a setter,
		// so the lock that a SELECT puts on its rows is omitted.
		[Test]
		public void ProjectedAssociationOmitsPlainLock([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("UpdateRead", "UpdateConstant", "Delete")] string operation, [Values] bool required, [Values] bool generic)
		{
			using var db = CreateConnection(version);
			var source = ProjectedChildren(db, required);
			var locked = PlainLock(source, generic);

			AssertLocksParent(locked);

			var sql = ProjectedDmlSql(locked, operation);

			sql.ShouldBe(ProjectedDmlSql(source, operation));
		}

		// Documented limit: UPDATE and DELETE do not load associations, so there is no join to reject.
		[Test]
		public void LoadWithOmitsPlainLock([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("Delete", "Update")] string operation, [Values] bool required, [Values] bool generic)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<Tests.Model.Child>();

			IQueryable<Tests.Model.Child> source = required
				? table.LoadWith(c => c.Parent1)
				: table.LoadWith(c => c.Parent);

			var locked = PlainLock(source, generic);

			AssertLocksParent(locked);

			var sql = GetSql(locked);

			sql.ShouldBe(GetSql(source));

			string GetSql(IQueryable<Tests.Model.Child> query)
			{
				return operation == "Delete"
					? DeleteSql(query)
					: SetterSql(db, query, "Constant");
			}
		}

		// A selector can still name the projected association, and then the lock is not dropped silently.
		[Test]
		public void ProjectedAssociationColumnRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("UpdateRead", "UpdateConstant", "Delete")] string operation, [Values] bool required)
		{
			using var db = CreateConnection(version);

			var source = ProjectedChildren(db, required)
				.AsOracle()
				.ForUpdateHint(r => r.Value);

			AssertRejected(() => ProjectedDmlSql(source, operation), ErrorHelper.Oracle.Error_ForUpdateDml);
		}

		// UPDATE and DELETE always wait for locked rows, so dropping the mode would change the rows they touch.
		[Test]
		public void DmlLockModesRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("Delete", "Update", "Insert")] string operation, [Values("NoWait", "SkipLocked", "Wait")] string mode, [Values] bool generic)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();

			AssertRejected(() => DmlSql(table, LockedSource(table, generic, mode), operation), ErrorHelper.Oracle.Error_ForUpdateDml);
		}

		// INSERT ... SELECT does not lock the rows it reads, so even the plain clause would be lost.
		[Test]
		public void InsertFromLockedSourceRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values] bool generic)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();

			AssertRejected(() => DmlSql(table, LockedSource(table, generic), "Insert"), ErrorHelper.Oracle.Error_ForUpdateDml);
		}

		[Test]
		public void GenericDmlLockModesRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("for update nowait", "FOR UPDATE WAIT 0", "FOR UPDATE WAIT 15 /* tail */", "FOR UPDATE WAIT /* middle */ 5 -- tail", "FOR UPDATE OF \"LockId\" NOWAIT")] string hint)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();

			AssertRejected(() => DmlSql(table, table.SubQueryHint(hint), "Delete"), ErrorHelper.Oracle.Error_ForUpdateDml);
		}

		// Comments and column names that look like a mode leave the clause plain.
		[Test]
		public void GenericDmlPlainLocks([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("FOR UPDATE /* NOWAIT */", "FOR UPDATE -- WAIT 5", "FOR UPDATE OF WAIT", "FOR UPDATE OF \"NOWAIT\"", "FOR UPDATE OF \"WAIT\", \"5\"")] string hint)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();

			DmlSql(table, table.SubQueryHint(hint), "Delete")
				.ShouldNotContain("FOR UPDATE");
		}

		static IQueryable<LockRow> SourceWithUnreadLock(ITable<LockRow> table, IQueryable<LockRow> locked, string shape)
		{
			return shape switch
			{
				"Apply"         =>
					from x in table
					from y in locked
						.Where(y => y.Id == x.Id)
						.Take(1)
						.DefaultIfEmpty()
					select x,
				"UniqueKeyJoin" =>
					from x in table
					from y in locked
						.HasUniqueKey(r => r.Id)
						.LeftJoin(y => y.Id == x.Value)
					select x,
				"FalseJoin"     =>
					from x in table
					from y in locked.LeftJoin(y => false)
					select x,
				"FoldedExists"  => table.Where(x => locked.Any(y => y.Id == x.Id) || true),
				_               => throw new ArgumentOutOfRangeException(nameof(shape)),
			};
		}

		// The optimizer drops these sources together with their lock, so the rows would stay unlocked.
		[Test]
		public void LockOnRemovedSourceRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("Apply", "UniqueKeyJoin", "FalseJoin", "FoldedExists")] string shape, [Values] bool generic, [Values] bool lockedRoot)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();
			var query = SourceWithUnreadLock(table, LockedSource(table, generic), shape);

			if (lockedRoot)
				query = query.SubQueryHint("FOR UPDATE");

			AssertRejected(() => query.ToSqlQuery(), ErrorHelper.Oracle.Error_ForUpdateNestedQuery);
		}

		[Test]
		public void LockOnRemovedDmlSourceRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values("Apply", "UniqueKeyJoin", "FalseJoin", "FoldedExists")] string shape, [Values("Delete", "Update", "Insert")] string operation)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();
			var source = SourceWithUnreadLock(table, LockedSource(table, true), shape);

			AssertRejected(() => DmlSql(table, source, operation), ErrorHelper.Oracle.Error_ForUpdateNestedQuery);
		}

		// The lock starts on a subquery in FROM, and the optimizer merges that subquery into the outermost SELECT.
		[Test]
		public void LockMergedIntoOutermostSelect([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values] bool generic)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();

			var joined =
				from x in table
				from y in table
					.HasUniqueKey(r => r.Id)
					.LeftJoin(y => y.Id == x.Value)
				select x;

			var locked = generic
				? joined.SubQueryHint("FOR UPDATE")
				: joined
					.AsOracle()
					.ForUpdateHint();

			var sql = locked
				.Where(x => x.Id > 0)
				.OrderBy(x => x.Id)
				.ToSqlQuery()
				.Sql;

			sql.ShouldNotContain("JOIN");

			sql
				.TrimEnd()
				.ShouldEndWith("FOR UPDATE");
		}

		// Naming a column of the joined table is the way to lock its rows when nothing else reads them.
		[Test]
		public void ColumnSelectorKeepsUnreadJoin([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<LockRow>();

			var joined =
				from x in table
				from y in table
					.HasUniqueKey(r => r.Id)
					.LeftJoin(y => y.Id == x.Value)
				select new { x, y };

			var sql = joined
				.AsOracle()
				.ForUpdateHint(r => r.x.Id, r => r.y.Id)
				.Select(r => r.x.Id)
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("JOIN");
			sql.ShouldMatch("FOR UPDATE OF [A-Za-z0-9_]+\\.\"LockId\", y\\.\"LockId\"");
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

			AssertRejected(() => commented.ToSqlQuery(), ErrorHelper.Oracle.Error_ForUpdateUnsupportedHint);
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

		// Parent has no primary key on Oracle, so the key query keeps its DISTINCT.
		[Test]
		public void KeyedLoadWithoutPrimaryKeyRejected([Values(OracleVersion.v11, OracleVersion.v12)] OracleVersion version,
			[Values] bool generic)
		{
			using var db = CreateConnection(version);
			var table = db.GetTable<Tests.Model.Parent>();

			var locked = generic
				? table.SubQueryHint("FOR UPDATE")
				: table
					.AsQueryable()
					.AsOracle()
					.ForUpdateHint();

			var query = locked
				.LoadWith(r => r.Children)
				.WithKeyedLoadStrategy();

			AssertRejected(() => query.ToSqlQuery(), ErrorHelper.Oracle.Error_ForUpdateAggregation);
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
