using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Linq.Expressions;
using System.Text.RegularExpressions;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider.Oracle;
using LinqToDB.Mapping;
using LinqToDB.Internal.Common;

using NUnit.Framework;

using Shouldly;

namespace Tests.Extensions
{
	public partial class OracleTests : TestBase
	{
		[Table("OracleRowLocks")]
		sealed class LockRow
		{
			[PrimaryKey, Column("LockId")] public int Id    { get; set; }
			[Column]                       public int Value { get; set; }
			[Association(ThisKey = nameof(Id), OtherKey = nameof(LockChild.ParentId))]
			public LockChild[] Children { get; set; } = null!;
		}

		[Table("OracleRowLockChildren")]
		sealed class LockChild
		{
			[PrimaryKey] public int Id       { get; set; }
			[Column]     public int ParentId { get; set; }
		}

		static LockRow[] Rows() => Enumerable.Range(1, 5)
			.Select(i => new LockRow { Id = i, Value = i * 10 })
			.ToArray();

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

		// Oracle-specific locking syntax and driver behavior require an Oracle server.
		[Test]
		public void LockingModes([IncludeDataSources(TestProvName.AllOracle)] string context,
			[Values("Update", "NoWait", "SkipLocked", "Wait")] string mode, [Values] bool columns)
		{
			using var db = GetDataConnection(context);
			using var table = db.CreateLocalTable(Rows());
			using var transaction = db.BeginTransaction();

			var source = table
				.AsQueryable()
				.AsOracle();

			var targets = columns
				? new Expression<Func<LockRow, object?>>[] { r => r.Id, r => r.Value }
				: Array.Empty<Expression<Func<LockRow, object?>>>();

			var query = mode switch
			{
				"Update"     => source.ForUpdateHint(targets),
				"NoWait"     => source.ForUpdateNoWaitHint(targets),
				"SkipLocked" => source.ForUpdateSkipLockedHint(targets),
				"Wait"       => source.ForUpdateWaitHint(1, targets),
				_            => throw new ArgumentOutOfRangeException(nameof(mode)),
			};

			var suffix = mode switch
			{
				"NoWait"     => "NOWAIT",
				"SkipLocked" => "SKIP LOCKED",
				"Wait"       => "WAIT 1",
				_            => columns ? "\"Value\"" : "FOR UPDATE",
			};

			var rows = query.ToArray();

			rows.Length.ShouldBe(5);

			var sql = LastQuery.ShouldNotBeNull();

			sql.ShouldContain(columns ? "FOR UPDATE OF " : "FOR UPDATE");

			if (columns)
				sql.ShouldMatch("FOR UPDATE OF ([A-Za-z0-9_]+)\\.\"LockId\", \\1\\.\"Value\"");

			sql
				.TrimEnd()
				.ShouldEndWith(suffix);
		}

		// This universal case also exercises Native/Devart and LinqService serialization.
		[Test]
		public void ForUpdateProviderQuery([IncludeDataSources(true, TestProvName.AllOracle)] string context,
			[Values("Update", "NoWait", "SkipLocked", "Wait", "Generic")] string mode)
		{
			using var db = GetDataContext(context);
			var parent = db.Parent.Where(r => r.ParentID == 1);
			var source = parent.AsOracle();

			var query = mode switch
			{
				"Update"     => source.ForUpdateHint(r => r.ParentID),
				"NoWait"     => source.ForUpdateNoWaitHint(r => r.ParentID),
				"SkipLocked" => source.ForUpdateSkipLockedHint(r => r.ParentID),
				"Wait"       => source.ForUpdateWaitHint(1, r => r.ParentID),
				"Generic"    => parent.SubQueryHint("FOR UPDATE"),
				_            => throw new ArgumentOutOfRangeException(nameof(mode)),
			};

			var suffix = mode switch
			{
				"NoWait"     => "NOWAIT",
				"SkipLocked" => "SKIP LOCKED",
				"Wait"       => "WAIT 1",
				"Generic"    => "FOR UPDATE",
				_            => "\"ParentID\"",
			};

			var rows = query.ToArray();

			rows.Length.ShouldBe(1);
			rows[0].ParentID.ShouldBe(1);

			var sql = LastQuery.ShouldNotBeNull();

			sql.ShouldContain(mode == "Generic" ? "FOR UPDATE" : "FOR UPDATE OF ");

			sql
				.TrimEnd()
				.ShouldEndWith(suffix);
		}

		// Collection eager loading nests the hinted parent source in its child query.
		[Test]
		public void ForUpdateLoadWith([IncludeDataSources(TestProvName.AllOracle)] string context,
			[Values] bool generic)
		{
			var readers = 0;

			using var db = GetDataConnection(context, options => options.UseTracing(TraceLevel.Info, info =>
			{
				DataConnection.DefaultOnTraceConnection(info);
				if (info.TraceInfoStep == TraceInfoStep.BeforeExecute && info.Operation == TraceOperation.ExecuteReader)
					readers++;
			}));

			using var parents = db.CreateLocalTable(Rows());
			using var children = db.CreateLocalTable(new[] { new LockChild { Id = 1, ParentId = 1 } });
			using var transaction = db.BeginTransaction();

			var query = LockedSource(parents, generic)
				.LoadWith(r => r.Children)
				.WithSeparateLoadStrategy();

			readers = 0;

			AssertRejected(() => query.ToArray(), ErrorHelper.Oracle.Error_ForUpdateNestedQuery);
			readers.ShouldBe(0);
		}

		// The keyed strategy loads children by the keys of the locked rows, so the hinted query stays outermost.
		[Test]
		public void ForUpdateKeyedLoadWith([IncludeDataSources(TestProvName.AllOracle)] string context,
			[Values] bool generic)
		{
			var commands = new List<string>();

			using var db = GetDataConnection(context, options => options.UseTracing(TraceLevel.Info, info =>
			{
				DataConnection.DefaultOnTraceConnection(info);
				if (info.TraceInfoStep == TraceInfoStep.BeforeExecute && info.Operation == TraceOperation.ExecuteReader)
					commands.Add(info.SqlText);
			}));

			using var parents = db.CreateLocalTable(Rows());

			using var children = db.CreateLocalTable(new[]
			{
				new LockChild { Id = 1, ParentId = 1 },
				new LockChild { Id = 2, ParentId = 3 },
				new LockChild { Id = 3, ParentId = 3 },
			});

			using var transaction = db.BeginTransaction();

			var query = LockedSource(parents, generic)
				.LoadWith(r => r.Children)
				.WithKeyedLoadStrategy();

			commands.Clear();

			var rows = query.ToArray();

			rows
				.OrderBy(r => r.Id)
				.Select(r => r.Children.Length)
				.ToArray()
				.ShouldBe(new[] { 1, 0, 2, 0, 0 });

			commands.Count.ShouldBe(2);

			commands
				.Count(c => c
					.TrimEnd()
					.EndsWith("FOR UPDATE", StringComparison.Ordinal))
				.ShouldBe(1);
		}

		// Both Oracle dialects must support the implicit limits used by these terminal operators.
		[Test]
		public void LimitedLockingQuery([IncludeDataSources(TestProvName.AllOracle)] string context,
			[Values("First", "Single", "FirstOrDefault", "SingleOrDefault", "Take")] string operation,
			[Values("Update", "NoWait", "Wait")] string mode)
		{
			using var db = GetDataConnection(context);
			using var table = db.CreateLocalTable(Rows());
			using var transaction = db.BeginTransaction();

			var oracle = table
				.AsQueryable()
				.AsOracle();

			var locked = mode switch
			{
				"Update" => oracle.ForUpdateHint(),
				"NoWait" => oracle.ForUpdateNoWaitHint(),
				"Wait"   => oracle.ForUpdateWaitHint(1),
				_        => throw new ArgumentOutOfRangeException(nameof(mode)),
			};

			var source = locked.Where(r => r.Id == 1);

			var suffix = mode switch
			{
				"NoWait" => "NOWAIT",
				"Wait"   => "WAIT 1",
				_        => "FOR UPDATE",
			};

			var row = operation switch
			{
				"First"           => source.First(),
				"Single"          => source.Single(),
				"FirstOrDefault"  => source.FirstOrDefault(),
				"SingleOrDefault" => source.SingleOrDefault(),
				"Take"            => source
					.Take(1)
					.ToArray()[0],
				_                 => throw new ArgumentOutOfRangeException(nameof(operation)),
			};

			row
				.ShouldNotBeNull()
				.Value
				.ShouldBe(10);

			var sql = LastQuery.ShouldNotBeNull();

			sql.ShouldContain("FOR UPDATE");
			sql.ShouldContain("ROWNUM");
			sql.ShouldNotContain("FETCH NEXT");

			sql
				.TrimEnd()
				.ShouldEndWith(suffix);
		}

		// Window values must remain based on all rows; a ROWNUM limit would change them.
		[Test]
		public void ForUpdateWindowFunctionValues([IncludeDataSources(TestProvName.AllOracle)] string context,
			[Values] bool generic)
		{
			using var db = GetDataConnection(context);
			using var table = db.CreateLocalTable(Rows());
			using var transaction = db.BeginTransaction();

			var projection = table.Select(r => new
			{
				r.Id,
				Count  = Sql.Window.Count(w => w),
				Number = Sql.Window.RowNumber(w => w.OrderByDesc(r.Id)),
			});

			var source = generic
				? projection.SubQueryHint("FOR UPDATE")
				: projection
					.AsOracle()
					.ForUpdateHint();

			var rows = source.ToArray();

			rows.Length.ShouldBe(5);

			foreach (var row in rows)
			{
				row.Count.ShouldBe(5);
				row.Number.ShouldBe(6 - row.Id);
			}
		}

		// A ROWNUM limit would change the window values, so locked limits over them are rejected.
		[Test]
		public void ForUpdateWindowFunctionLimitsRejected([IncludeDataSources(TestProvName.AllOracle)] string context,
			[Values] bool generic, [Values("Take", "First")] string operation)
		{
			using var db = GetDataConnection(context);
			using var table = db.CreateLocalTable(Rows());
			using var transaction = db.BeginTransaction();

			var projection = table.Select(r => new
			{
				r.Id,
				Count = Sql.Window.Count(w => w),
			});

			var source = generic
				? projection.SubQueryHint("FOR UPDATE")
				: projection
					.AsOracle()
					.ForUpdateHint();

			if (operation == "Take")
			{
				var limited = source.Take(2);

				AssertRejected(() => limited.ToArray(), ErrorHelper.Oracle.Error_ForUpdateWindowLimit);
			}
			else
			{
				// First over a window projection already requires nesting, which cannot carry the lock.
				AssertRejected(() => source.First(), ErrorHelper.Oracle.Error_ForUpdateNestedQuery);
			}
		}

		// OF must select a qualified, mapped column when both joined tables have LockId.
		[Test]
		public void QualifiedJoinColumns([IncludeDataSources(TestProvName.AllOracle)] string context)
		{
			using var db = GetDataConnection(context);
			using var table = db.CreateLocalTable(Rows());
			using var other = db.CreateLocalTable("OracleRowLocksOther", Rows());
			using var transaction = db.BeginTransaction();

			var query =
				from left in table
				join right in other on left.Id equals right.Id
				select new { left, right };

			var rows = query
				.AsOracle()
				.ForUpdateHint(r => r.left.Id)
				.ToArray();

			rows.Length.ShouldBe(5);

			var sql = LastQuery.ShouldNotBeNull();

			sql.ShouldContain("FOR UPDATE OF ");
			sql.ShouldContain("JOIN");

			var leftAlias = Regex
				.Match(sql, "\"OracleRowLocks\"\\s+([A-Za-z0-9_]+)")
				.Groups[1]
				.Value;

			leftAlias.Length.ShouldBeGreaterThan(0);
			sql.ShouldContain($"FOR UPDATE OF {leftAlias}.\"LockId\"");
		}

		// A subquery compared in an outer join moves to a derived table, and Oracle does not lock a table through that one.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		[ThrowsForProvider("Oracle.ManagedDataAccess.Client.OracleException", ProviderName.Oracle11Managed, ErrorMessage = "ORA-01799")]
		[ActiveIssue(6886, Configuration = TestProvName.AllOracle18, ErrorMessage = "Assert.That(exceptExpected, Is.Zero)", Details = "The server joins every parent with the child that the subquery finds for the first one")]
		public void LockedTableStaysOutOfDerivedTable([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ChildID == db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID))
				select new { p, c };

			// OF keeps the joined table unlocked, so Oracle 12 and later accept the subquery in the condition
			var lockedParent = query
				.AsOracle()
				.ForUpdateHint(r => r.p.ParentID);

			lockedParent
				.ToSqlQuery()
				.Sql
				.ShouldNotContain("NO_MERGE");

			// without OF the lock covers both tables, which Oracle refuses with and without the derived table
			query
				.AsOracle()
				.ForUpdateHint()
				.ToSqlQuery()
				.Sql
				.ShouldNotContain("NO_MERGE");

			// this subquery reads the joined table, so that one would move
			var readsJoined =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == db.GrandChild
						.Where(x => x.ChildID == c.ChildID)
						.Max(x => x.ParentID))
				select new { p, c };

			readsJoined
				.AsOracle()
				.ForUpdateHint(r => r.c.ChildID)
				.ToSqlQuery()
				.Sql
				.ShouldNotContain("NO_MERGE");

			// AssertQuery cannot evaluate a provider hint on the client
			AreEqual(
				Parent
					.Select(p => new
					{
						p.ParentID,
						ChildID = Child
							.Where(x => x.ParentID == p.ParentID)
							.Max(x => (int?)x.ChildID),
					}),
				lockedParent
					.ToList()
					.Select(r => new { r.p.ParentID, r.c?.ChildID }));
		}

		// Only Oracle moves the subquery to a derived table. The locked table is outside of it here. Without the lock Oracle 12+
		// keeps the subquery beside an equality of the two sides, but with it the server refuses that SQL (ORA-02014)
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LockedTableIsJoinedToDerivedTable([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ChildID == db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID))
				select new { p, c };

			var lockedChild = query
				.AsOracle()
				.ForUpdateHint(r => r.c.ChildID);

			lockedChild
				.ToSqlQuery()
				.Sql
				.ShouldContain("NO_MERGE");

			var withEquality =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && c.ChildID == db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID))
				select new { p, c };

			var lockedChildWithEquality = withEquality
				.AsOracle()
				.ForUpdateHint(r => r.c.ChildID);

			lockedChildWithEquality
				.ToSqlQuery()
				.Sql
				.ShouldContain("NO_MERGE");

			// AssertQuery cannot evaluate a provider hint on the client
			var expected = Parent
				.Select(p => new
				{
					p.ParentID,
					ChildID = Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID),
				})
				.ToList();

			AreEqual(
				expected,
				lockedChild
					.ToList()
					.Select(r => new { r.p.ParentID, r.c?.ChildID }));

			AreEqual(
				expected,
				lockedChildWithEquality
					.ToList()
					.Select(r => new { r.p.ParentID, r.c?.ChildID }));
		}

		// UPDATE and DELETE lock the rows they change and cannot carry a SELECT locking suffix.
		[Test]
		public void DmlOverLockedSource([IncludeDataSources(TestProvName.AllOracle)] string context,
			[Values("Update", "Delete")] string operation, [Values] bool generic)
		{
			using var db = GetDataConnection(context);
			using var table = db.CreateLocalTable(Rows());
			var source = LockedSource(table, generic);

			var affected = operation switch
			{
				"Update" => source
					.Where(r => r.Id == 1)
					.Set(r => r.Value, 42)
					.Update(),
				"Delete" => source
					.Where(r => r.Id == 2)
					.Delete(),
				_        => throw new ArgumentOutOfRangeException(nameof(operation)),
			};

			affected.ShouldBe(1);

			LastQuery
				.ShouldNotBeNull()
				.ShouldNotContain("FOR UPDATE");
		}

		// Oracle runs both: only the setter reads the children here, and OF limits the lock to the deleted rows there.
		[Test]
		public void DmlReadsAnotherTable([IncludeDataSources(TestProvName.AllOracle)] string context)
		{
			using var db = GetDataConnection(context);
			using var parents = db.CreateLocalTable(Rows());

			using var children = db.CreateLocalTable(new[]
			{
				new LockChild { Id = 1, ParentId = 1 },
				new LockChild { Id = 2, ParentId = 3 },
				new LockChild { Id = 3, ParentId = 3 },
			});

			var updated = LockedSource(parents, false)
				.Where(r => r.Id == 3)
				.Set(r => r.Value, r => children.Count(c => c.ParentId == r.Id))
				.Update();

			updated.ShouldBe(1);

			parents
				.Single(r => r.Id == 3)
				.Value
				.ShouldBe(2);

			var childrenOfFirst =
				from c in children
				join r in parents on c.ParentId equals r.Id
				where r.Value == 10
				select c;

			var deleted = childrenOfFirst
				.AsOracle()
				.ForUpdateHint(c => c.Id)
				.Delete();

			deleted.ShouldBe(1);

			children
				.Select(c => c.Id)
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe(new[] { 2, 3 });
		}

		// Row 1 is locked by another session: a DML that lost SKIP LOCKED would wait for it and then change it.
		[Test]
		public void DmlOverSkipLockedSourceRejected([IncludeDataSources(TestProvName.AllOracle)] string context,
			[Values("Update", "Insert", "Delete")] string operation, [Values] bool generic)
		{
			using var first = GetDataConnection(context);
			using var second = GetDataConnection(context);
			second.CommandTimeout = 5;
			using var table = first.CreateLocalTable(Rows());
			using var firstTransaction = first.BeginTransaction();

			var locked = table
				.Where(r => r.Id == 1)
				.AsOracle()
				.ForUpdateHint()
				.ToArray();

			locked.Length.ShouldBe(1);

			var other = second
				.GetTable<LockRow>()
				.TableName(table.TableName);

			var source = generic
				? other.SubQueryHint("FOR UPDATE SKIP LOCKED")
				: other
					.AsQueryable()
					.AsOracle()
					.ForUpdateSkipLockedHint();

			Action action = operation switch
			{
				"Update" => () => source
					.Set(r => r.Value, 42)
					.Update(),
				"Insert" => () => source
					.Insert(other, r => new LockRow { Id = r.Id + 10, Value = r.Value }),
				"Delete" => () => source.Delete(),
				_        => throw new ArgumentOutOfRangeException(nameof(operation)),
			};

			AssertRejected(action, ErrorHelper.Oracle.Error_ForUpdateDml);

			table
				.OrderBy(r => r.Id)
				.Select(r => r.Value)
				.ToArray()
				.ShouldBe(new[] { 10, 20, 30, 40, 50 });
		}

		// A missing locking clause makes the second query succeed and this assertion fail.
		[Test]
		public void NoWaitHonorsOtherTransaction([IncludeDataSources(TestProvName.AllOracle)] string context)
		{
			using var first = GetDataConnection(context);
			using var second = GetDataConnection(context);
			second.CommandTimeout = 30;
			using var table = first.CreateLocalTable(Rows());
			using var firstTransaction = first.BeginTransaction();
			using var secondTransaction = second.BeginTransaction();

			var locked = table
				.Where(r => r.Id == 1)
				.AsOracle()
				.ForUpdateHint()
				.ToArray();

			locked.Length.ShouldBe(1);

			var contended = second
				.GetTable<LockRow>()
				.TableName(table.TableName)
				.Where(r => r.Id == 1)
				.AsOracle()
				.ForUpdateNoWaitHint();

			Assert.That(() => contended.ToArray(), Throws.Exception.With.Message.Contains("ORA-00054"));
		}

		// Keep row 1 locked while the second session reads all remaining unlocked rows.
		[Test]
		public void SkipLockedHonorsOtherTransaction([IncludeDataSources(TestProvName.AllOracle)] string context,
			[Values] bool generic)
		{
			using var first = GetDataConnection(context);
			using var second = GetDataConnection(context);
			second.CommandTimeout = 30;
			using var table = first.CreateLocalTable(Rows());
			using var firstTransaction = first.BeginTransaction();
			using var secondTransaction = second.BeginTransaction();

			var locked = table
				.Where(r => r.Id == 1)
				.AsOracle()
				.ForUpdateHint()
				.ToArray();

			locked.Length.ShouldBe(1);

			var other = second
				.GetTable<LockRow>()
				.TableName(table.TableName);

			var source = generic
				? other.SubQueryHint("FOR UPDATE SKIP LOCKED")
				: other
					.AsQueryable()
					.AsOracle()
					.ForUpdateSkipLockedHint();

			var rows = source.ToArray();

			rows
				.Select(r => r.Id)
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe(new[] { 2, 3, 4, 5 });
		}

		// Oracle limits the candidate rows before it skips locked ones, so SKIP LOCKED rejects every row limit.
		[Test]
		public void SkipLockedLimitsRejected([IncludeDataSources(TestProvName.AllOracle)] string context,
			[Values] bool generic, [Values("Take", "First", "FirstOrDefault", "Single", "SingleOrDefault")] string operation)
		{
			using var db = GetDataConnection(context);
			using var table = db.CreateLocalTable(Rows());

			var source = generic
				? table.SubQueryHint("FOR UPDATE SKIP LOCKED")
				: table
					.AsQueryable()
					.AsOracle()
					.ForUpdateSkipLockedHint();

			var limited = source.Take(2);

			Action action = operation switch
			{
				"Take"            => () => limited.ToArray(),
				"First"           => () => source.First(),
				"FirstOrDefault"  => () => source.FirstOrDefault(),
				"Single"          => () => source.Single(),
				"SingleOrDefault" => () => source.SingleOrDefault(),
				_                 => throw new ArgumentOutOfRangeException(nameof(operation)),
			};

			AssertRejected(action, ErrorHelper.Oracle.Error_ForUpdateSkipLockedLimit);
		}

		// Unsupported nesting must fail before invalid Oracle SQL is sent to the server.
		[Test]
		public void UnsupportedComposition([IncludeDataSources(TestProvName.AllOracle)] string context,
			[Values("Join", "Exists", "Cte", "Concat", "OrderedTake", "Skip", "UnreadJoin", "UnreadApply")] string shape, [Values] bool generic)
		{
			using var db = GetDataConnection(context);
			using var table = db.CreateLocalTable(Rows());
			var locked = LockedSource(table, generic);

			IQueryable<LockRow> query = shape switch
			{
				"Join"        =>
					from x in locked.AsSubQuery()
					join y in table on x.Id equals y.Id
					select x,
				"Exists"      => table.Where(x => locked.Any(y => y.Id == x.Id)),
				"Cte"         => locked.AsCte(),
				"Concat"      => locked.Concat(table),
				"OrderedTake" => locked
					.OrderBy(r => r.Id)
					.Take(1),
				"Skip"        => locked
					.Skip(1)
					.Take(1),
				"UnreadJoin"  =>
					from x in table
					from y in locked
						.HasUniqueKey(r => r.Id)
						.LeftJoin(y => y.Id == x.Value)
					select x,
				"UnreadApply" =>
					from x in table
					from y in locked
						.Where(y => y.Id == x.Id)
						.Take(1)
						.DefaultIfEmpty()
					select x,
				_             => throw new ArgumentOutOfRangeException(nameof(shape)),
			};

			Assert.That(() => query.ToArray(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("FOR UPDATE"));
		}
	}
}
