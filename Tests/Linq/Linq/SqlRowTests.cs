using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

using LinqToDB;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using static LinqToDB.Sql;

using DT = System.DateTime;
using DTO = System.DateTimeOffset;

namespace Tests.Linq
{
	[TestFixture]
	public class SqlRowTests : TestBase
	{
		private TempTable<Ints> SetupIntsTable(IDataContext db, string? tableName = null)
		{
			var data = new[]
			{
				new Ints { Id = 1, One = 1, Two = 2, Three = 3, Four = 4, Five = 5, Nil = (int?)null }
			};

			return db.CreateLocalTable(tableName, data);
		}

		[Test]
		public void ServerSideOnly([DataSources] string context)
		{
			// SqlRow type can't be instantiated client-side,
			// it's purely a LINQ construct that is converted into SQL code.

			using var db   = GetDataContext(context);
			using var ints = SetupIntsTable(db);

			// Top-level select Row() is forbidden. It can be done in subquery only.

			Action selectRow = () => ints.Select(i => Row(i.One, 2)).ToList();
			selectRow.ShouldThrow<LinqToDBException>();
		}

		[Test]
		public void IsNull([DataSources] string context)
		{
			using var db   = GetDataContext(context);
			using var ints = SetupIntsTable(db);

			ints.Count(i => Row(i.One, i.Two, i.Three) == null)
				.ShouldBe(0);

			// Informix doesn't like null literals without casts, so following tests are skipped
			if (context.IsAnyOf(TestProvName.AllInformix)) return;

			ints.Count(i => Row(i.One, i.Nil, (int?)null) == null)
				.ShouldBe(0);

			ints.Count(i => Row(i.Nil, (int?)null) == null)
				.ShouldBe(1);
		}

		[Test]
		public void IsNotNull([DataSources] string context)
		{
			using var db   = GetDataContext(context);
			using var ints = SetupIntsTable(db);

			ints.Count(i => Row(i.One, i.Two, i.Three) != null)
				.ShouldBe(1);

			// Informix doesn't like null literals without casts, so following tests are skipped
			if (context.IsAnyOf(TestProvName.AllInformix)) return;

			ints.Count(i => Row(i.One, i.Nil, (int?)null) != null)
				.ShouldBe(0);

			ints.Count(i => Row(i.Nil, (int?)null) != null)
				.ShouldBe(0);
		}

		[Test]
		public void Equals([DataSources] string context)
		{
			using var db   = GetDataContext(context);
			using var ints = SetupIntsTable(db);

			ints.Count(i => Row(i.One, i.Two, i.Three) == Row(i.One, i.One * 2, i.Four - 1))
				.ShouldBe(1);

			ints.Count(i => Row(i.One, i.Two, i.Four) == Row(i.One, i.Two, i.Three))
				.ShouldBe(0);

			ints.Count(i => Row(i.One, i.Nil, i.Three) == Row(i.One, (int?)i.Two, i.Three))
				.ShouldBe(0);

			ints.Count(i => Row(1, i.Nil, 3) == Row(i.One, i.Nil, i.Three))
				.ShouldBe(0);

			// Informix doesn't like null literals without casts, so following tests are skipped
			if (context.IsAnyOf(TestProvName.AllInformix)) return;

			ints.Count(i => Row(1, (int?)null, 3) == Row(i.One, i.Nil, i.Three))
				.ShouldBe(0);
		}

		[Test]
		public void Caching([DataSources] string context, [Values(1, 2, 3)] int r3)
		{
			using var db   = GetDataContext(context);
			using var ints = SetupIntsTable(db);

			ints.Count(i => Row(i.One, i.Two, i.Three) == Row(i.One, i.One * 2, r3))
				.ShouldBe(r3 == 3 ? 1 : 0);
		}

		[Test]
		public void NotEquals([DataSources] string context)
		{
			using var db   = GetDataContext(context);
			using var ints = SetupIntsTable(db);

			ints.Count(i => Row(i.One, i.Two, i.Three) != Row(i.One, i.One * 2, i.Four - 1))
				.ShouldBe(0);

			ints.Count(i => Row(i.One, i.Two, i.Four) != Row(i.One, i.Two, i.Three))
				.ShouldBe(1);

			ints.Count(i => Row(i.One, i.Nil, i.Three) != Row(i.One, (int?)i.Two, i.Three))
				.ShouldBe(0);

			ints.Count(i => Row(1, i.Nil, 4) != Row(i.One, i.Nil, i.Three))
				.ShouldBe(1);

			// Informix doesn't like null literals without casts, so following tests are skipped
			if (context.IsAnyOf(TestProvName.AllInformix)) return;

			ints.Count(i => Row(1, (int?)null, 4) != Row(i.One, i.Nil, i.Three))
				.ShouldBe(1);
		}

		[Test]
		public void Greater([DataSources] string context)
		{
			using var db   = GetDataContext(context);
			using var ints = SetupIntsTable(db);

			ints.Count(i => Row(i.One, i.Two, i.Three) > Row(i.One, i.One * 2, i.Four - 1))
				.ShouldBe(0);

			ints.Count(i => Row(i.One, i.Two, i.Four) > Row(i.One, i.Two, i.Three))
				.ShouldBe(1);

			ints.Count(i => Row(i.One, i.Two, i.Four) > Row(i.One, i.Five, i.Three))
				.ShouldBe(0);

			ints.Count(i => Row(i.One, i.Nil, i.Four) > Row(i.One, (int?)i.Two, i.Three))
				.ShouldBe(0);

			// Informix doesn't like null literals without casts, so following tests are skipped
			if (context.IsAnyOf(TestProvName.AllInformix)) return;

			ints.Count(i => Row(2, (int?)null, 3) > Row(i.One, (int?)i.Two, i.Three))
				.ShouldBe(1);
		}

		[Test]
		public void GreaterEquals([DataSources] string context)
		{
			using var db   = GetDataContext(context);
			using var ints = SetupIntsTable(db);

			ints.Count(i => Row(i.One, i.Two, i.Three) >= Row(i.One, i.One * 2, i.Four - 1))
				.ShouldBe(1);

			ints.Count(i => Row(i.One, i.Two, i.Four) >= Row(i.One, i.Two, i.Three))
				.ShouldBe(1);

			ints.Count(i => Row(i.One, i.Two, i.Four) >= Row(i.One, i.Five, i.Three))
				.ShouldBe(0);

			ints.Count(i => Row(i.One, i.Nil, i.Four) >= Row(i.One, (int?)i.Two, i.Three))
				.ShouldBe(0);

			// Informix doesn't like null literals without casts, so following tests are skipped
			if (context.IsAnyOf(TestProvName.AllInformix)) return;

			ints.Count(i => Row(2, (int?)null, 3) >= Row(i.One, (int?)i.Two, i.Three))
				.ShouldBe(1);
		}

		[Test]
		public void Less([DataSources] string context)
		{
			using var db   = GetDataContext(context);
			using var ints = SetupIntsTable(db);

			ints.Count(i => Row(i.One, i.Two, i.Three) < Row(i.One, i.One * 2, i.Four - 1))
				.ShouldBe(0);

			ints.Count(i => Row(i.One, i.Two, i.Four) < Row(i.One, i.Two, i.Three))
				.ShouldBe(0);

			ints.Count(i => Row(i.One, i.Two, i.Four) < Row(i.One, i.Five, i.Three))
				.ShouldBe(1);

			ints.Count(i => Row(i.One, i.Nil, i.One) < Row(i.One, (int?)i.Two, i.Three))
				.ShouldBe(0);

			// Informix doesn't like null literals without casts, so following tests are skipped
			if (context.IsAnyOf(TestProvName.AllInformix)) return;

			ints.Count(i => Row(0, (int?)null, 3) < Row(i.One, (int?)i.Two, i.Three))
				.ShouldBe(1);
		}

		[Test]
		public void LessEquals([DataSources] string context)
		{
			using var db   = GetDataContext(context);
			using var ints = SetupIntsTable(db);

			ints.Count(i => Row(i.One, i.Two, i.Three) <= Row(i.One, i.One * 2, i.Four - 1))
				.ShouldBe(1);

			ints.Count(i => Row(i.One, i.Two, i.Four) <= Row(i.One, i.Two, i.Three))
				.ShouldBe(0);

			ints.Count(i => Row(i.One, i.Two, i.Four) <= Row(i.One, i.Five, i.Three))
				.ShouldBe(1);

			ints.Count(i => Row(i.One, i.Nil, i.One) <= Row(i.One, (int?)i.Two, i.Three))
				.ShouldBe(0);

			// Informix doesn't like null literals without casts, so following tests are skipped
			if (context.IsAnyOf(TestProvName.AllInformix)) return;

			ints.Count(i => Row(0, (int?)null, 3) <= Row(i.One, (int?)i.Two, i.Three))
				.ShouldBe(1);
		}

		// looks like ClickHouse treats IN as correlated subquery and cannot handle outer column references
		[Test]
		public void In([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db   = GetDataContext(context);
			using var ints = SetupIntsTable(db);

			ints.Count(i => Row(i.One, i.Two).In(Row(1, i.One * 2)))
			    .ShouldBe(1);

			// Informix doesn't like null literals without casts, so following tests are skipped
			if (context.IsAnyOf(TestProvName.AllInformix)) return;

			ints.Count(i => Row((int?)i.One, i.Two, i.Three).In(
					Row((int?)i.One, i.One * 2, i.Four - 1),
					Row((int?)0, 7, 9),
					Row((int?)null, -1, i.Four)))
				.ShouldBe(1);

			ints.Count(i => Row((int?)i.One, i.Two, i.Four).In(
					Row((int?)i.One, i.One * 2, i.Four - 1),
					Row((int?)0, 7, 9),
					Row((int?)null, 2, i.Four)))
				.ShouldBe(0);

			ints.Count(i => Row(i.Nil, i.Two, i.Four).In(
					Row((int?)i.One, i.One * 2, i.Four - 1),
					Row((int?)0, 7, 9),
					Row((int?)null, 2, i.Four)))
				.ShouldBe(0);
		}

		[Test]
		public void NotIn([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db   = GetDataContext(context);
			using var ints = SetupIntsTable(db);

			ints.Count(i => Row(i.One, i.Two).NotIn(Row(1, i.One * 2)))
			    .ShouldBe(0);

			// Informix doesn't like null literals without casts, so following tests are skipped
			if (context.IsAnyOf(TestProvName.AllInformix)) return;

			ints.Count(i => Row((int?)i.One, i.Two, i.Three).NotIn(
					Row((int?)i.One, i.One * 2, i.Four - 1),
					Row((int?)0, 7, 9),
					Row((int?)null, -1, i.Four)))
				.ShouldBe(0);

			ints.Count(i => Row((int?)i.One, i.Three, i.Four).NotIn(
					Row((int?)i.One, i.One * 2, i.Four - 1),
					Row((int?)0, 7, 9),
					Row((int?)null, 2, i.Four)))
				.ShouldBe(1);

			ints.Count(i => Row((int?)i.One, i.Two, i.Four).NotIn(
					Row((int?)i.One, i.One * 2, i.Four - 1),
					Row((int?)0, 7, 9),
					Row((int?)null, 2, i.Four)))
				.ShouldBe(0);

			ints.Count(i => Row(i.Nil, i.Two, i.Four).NotIn(
					Row((int?)i.One, i.One * 2, i.Four - 1),
					Row((int?)0, 7, 9),
					Row((int?)null, 2, i.Four)))
				.ShouldBe(0);
		}

		[Test]
		public void Between([DataSources] string context)
		{
			using var db   = GetDataContext(context);
			using var ints = SetupIntsTable(db);

			ints.Count(i => Row(i.One, i.Two).Between(
					Row(i.One, i.One * 2),
					Row(i.One, i.One + i.One)))
				.ShouldBe(1);

			ints.Count(i => Row(i.One, i.Three).Between(
					Row(i.One, i.One),
					Row(i.One, i.Four)))
				.ShouldBe(1);

			ints.Count(i => Row(i.One, i.Two).Between(
					Row(i.One, i.Three),
					Row(i.One, i.Two)))
				.ShouldBe(0);

			ints.Count(i => Row(i.Two, i.Five).Between(
					Row(i.One, i.One),
					Row(i.Three, i.Two)))
				.ShouldBe(1);

			ints.Count(i => Row(i.Two, i.Five).Between(
					Row(i.One, i.One),
					Row(i.Two, i.Two)))
				.ShouldBe(0);

			ints.Count(i => Row(i.Two, i.Nil).Between(
					Row<int, int?>(i.One, i.One),
					Row<int, int?>(i.Three, i.One)))
				.ShouldBe(1);

			ints.Count(i => Row(i.Two, i.Nil).Between(
					Row<int, int?>(i.Two, i.One),
					Row<int, int?>(i.Two, i.Three)))
				.ShouldBe(0);

			ints.Count(i => Row<int, int?>(i.Two, i.Five).Between(
					Row(i.One, i.Nil),
					Row(i.Three, i.Nil)))
				.ShouldBe(1);

			ints.Count(i => Row(i.Two, i.Nil).Between(
					Row(i.One, i.Nil),
					Row(i.Three, i.Nil)))
				.ShouldBe(1);

			ints.Count(i => Row<int?, int>(i.Two, i.Two).Between(
					Row(i.Nil, i.One),
					Row<int?, int>(i.Three, i.Five)))
				.ShouldBe(0);
		}

		[Test]
		public void NotBetween([DataSources] string context)
		{
			using var db   = GetDataContext(context);
			using var ints = SetupIntsTable(db);

			ints.Count(i => Row(i.One, i.Two).NotBetween(
					Row(i.One, i.One * 2),
					Row(i.One, i.One + i.One)))
				.ShouldBe(0);

			ints.Count(i => Row(i.One, i.Three).NotBetween(
					Row(i.One, i.One),
					Row(i.One, i.Four)))
				.ShouldBe(0);

			ints.Count(i => Row(i.One, i.Two).NotBetween(
					Row(i.One, i.Three),
					Row(i.One, i.Two)))
				.ShouldBe(1);

			ints.Count(i => Row(i.Two, i.Five).NotBetween(
					Row(i.One, i.One),
					Row(i.Three, i.Two)))
				.ShouldBe(0);

			ints.Count(i => Row(i.Two, i.Five).NotBetween(
					Row(i.One, i.One),
					Row(i.Two, i.Two)))
				.ShouldBe(1);

			ints.Count(i => Row(i.Two, i.Nil).NotBetween(
					Row<int, int?>(i.One, i.One),
					Row<int, int?>(i.Three, i.One)))
				.ShouldBe(0);

			ints.Count(i => Row(i.Two, i.Nil).NotBetween(
					Row<int, int?>(i.Two, i.One),
					Row<int, int?>(i.Two, i.Three)))
				.ShouldBe(0);

			ints.Count(i => Row<int, int?>(i.Two, i.Five).NotBetween(
					Row(i.One, i.Nil),
					Row(i.Three, i.Nil)))
				.ShouldBe(0);

			ints.Count(i => Row(i.Two, i.Nil).NotBetween(
					Row(i.One, i.Nil),
					Row(i.Three, i.Nil)))
				.ShouldBe(0);

			ints.Count(i => Row<int?, int>(i.Two, i.Two).NotBetween(
					Row(i.Nil, i.One),
					Row<int?, int>(i.Three, i.Five)))
				.ShouldBe(0);
		}

		[Test]
		public void Overlaps(
			[IncludeDataSources(true, TestProvName.AllOracle/*, TestProvName.AllClickHouse, TestProvName.AllPostgreSQL, ProviderName.DB2 */)] string context)
		{
			// Postgre and DB2 have support but needs to know the type of parameters explicitely,
			// so this test wouldn't work without adding casts at every constant.

			using var db   = GetDataContext(context);
			using var ints = SetupIntsTable(db);

			// OVERLAPS is neither client-evaluated, nor converted in providers without native support.
			// So tests are short because we don't want to test all edge cases of provider implementation.
			// We simply want to check if valid SQL is generated for all basic support types

			ints.Count(i => Row(DT.Parse("2020-10-01"), DT.Parse("2020-10-05"))
				  .Overlaps(Row(DT.Parse("2020-10-03"), DT.Parse("2020-11-09"))))
				.ShouldBe(1);

			ints.Count(i => Row(DTO.Parse("2020-10-05"), DTO.Parse("2020-10-01"))
				  .Overlaps(Row(DTO.Parse("2020-10-03"), DTO.Parse("2020-11-09"))))
				.ShouldBe(1);

			ints.Count(i => Row(DT.Parse("2020-10-03"), TimeSpan.Parse("6"))
				  .Overlaps(Row(DT.Parse("2020-10-05"), TimeSpan.Parse("1"))))
				.ShouldBe(1);

			ints.Count(i => Row(DT.Parse("2020-10-03"), (TimeSpan?)TimeSpan.Parse("6"))
				  .Overlaps(Row(DT.Parse("2020-10-05"), (TimeSpan?)null)))
				.ShouldBe(1);
		}

		[Test]
		public void EqualToSelect(
			[IncludeDataSources(true,
				TestProvName.AllMySql,
				TestProvName.AllOracle,
				TestProvName.AllPostgreSQL,
				TestProvName.AllSQLite)] string context)
		{
			// This feature is not emulated when there's no native support.
			// So tests are not exhaustive, we just want to check that correct SQL is generated.
			using var db   = GetDataContext(context);
			using var ints = SetupIntsTable(db);
			using var ints2 = SetupIntsTable(db, "Ints2");

			ints.Count(x => Row(x.One, x.Two, x.Three) ==
				(from y in ints2
				 where y.Nil == null
				 select Row(y.One, y.One + 1, 3)).Single())
				.ShouldBe(1);

			// Because operator == is defined for `object`, .Single() is not required
			ints.Count(x => Row(x.One, x.Two, x.Three) ==
				(from y in ints2
				 where y.Nil == null
				 select Row(y.One, y.One + 1, 3)))
				.ShouldBe(1);

			ints.Count(x => (from y in ints2
					where y.Nil == null
					select Row(y.One, y.One + 1, 3)) == Row(x.One, x.Two, x.Three))
				.ShouldBe(1);

			ints.Count(x => Row(x.One, x.Two, x.Three) !=
				(from y in ints2
				 where y.Nil == null
				 select Row(y.One, y.One + 1, 4)).Single())
				.ShouldBe(1);

			// Because operator != is defined for `object`, .Single() is not required
			ints.Count(x => Row(x.One, x.Two, x.Three) !=
				(from y in ints2
				 where y.Nil == null
				 select Row(y.One, y.One + 1, 4)))
				.ShouldBe(1);
		}

		[Test]
		public void CompareToSelect(
			[IncludeDataSources(true,
				TestProvName.AllMySql,
				TestProvName.AllPostgreSQL,
				TestProvName.AllSQLite)] string context)
		{
			// This feature is not emulated when there's no native support.
			// So tests are not exhaustive, we just want to check that correct SQL is generated.
			using var db   = GetDataContext(context);
			using var ints = SetupIntsTable(db);
			using var ints2 = SetupIntsTable(db, "Ints2");

			ints.Count(x => Row(x.One, x.Two, x.Nil) >
				(from y in ints2
				 where y.Nil == null
				 select Row(y.One, y.One, (int?)3)).Single())
				.ShouldBe(1);

			ints.Count(x => Row(x.One, x.Two, x.Three) >=
				(from y in ints2
				 where y.Nil == null
				 select Row(y.One, y.One + 1, 3)).Single())
				.ShouldBe(1);

			ints.Count(x => Row(x.One, x.Two, x.Nil) <
				(from y in ints2
				 where y.Nil == null
				 select Row(y.One, y.Three, (int?)3)).Single())
				.ShouldBe(1);

			ints.Count(x => Row(x.One, x.Two, x.Three) <=
				(from y in ints2
				 where y.Nil == null
				 select Row(y.One, y.One + 1, 3)).Single())
				.ShouldBe(1);
		}

		[ActiveIssue(5590, Configuration = TestProvName.AllYdb, ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "The LINQ expression could not be converted to SQL.",
			Details = "YDB does not support correlated subqueries (IsSupportedSimpleCorrelatedSubqueries=false); surfaces as a generic conversion error pending reason-propagation.")]
		[Test]
		public void MixedTypes([DataSources(TestProvName.AllClickHouse)] string context)
		{
			var data = new[]
			{
				new Mixed { Id = 1, Int = 1, Str = "One", Date = new DateTime(2001, 1, 1), Double = 1.0, Bool = true },
				new Mixed { Id = 2, Int = 2, Str = "Two", Date = new DateTime(2002, 2, 2), Double = 2.0, Bool = false },
			};

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			table.Count(t =>
					t.Int > 0 &&
					Row(t.Str, t.Double, t.Bool) == Row("One", 1.0, true) &&
					table.Any(u => Row(2, u.Date) > Row(u.Int, t.Date)))
				.ShouldBe(1);
		}

		// SQL Server, MySQL, MariaDB, Access and ClickHouse cannot put a row on the left of SET.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), [TestProvName.AllSqlServer, TestProvName.AllMySql, TestProvName.AllMariaDB, TestProvName.AllAccess, TestProvName.AllClickHouse], ErrorMessage = ErrorHelper.Error_SqlRow_in_Update)]
		public void UpdateRowLiteral(
			[DataSources] string context)
		{
			var data = new[]
			{
				new Ints { Id = 1, One = 1,  Two = 2,  Three = 3,  Four = 4,  Five = 5,  Nil = (int?)null },
				new Ints { Id = 2, One = 10, Two = 20, Three = 30, Four = 40, Five = 50, Nil = (int?)null },
			};

			using var db   = GetDataContext(context);
			using var ints = db.CreateLocalTable(data);

			ints.Where(i => i.One == 10)
				.Set(i => i.One, i => i.Two * 5)
				.Set(i => Row(i.Two, i.Three), i => Row(200, i.Three * 10))
				.Set(i => Row(i.Four, i.Nil), i => Row(i.One * i.Four, (int?)600))
				.Update();

			ints.OrderBy(i => i.One)
				.ToArray()
				.ShouldBeEquivalentTo(
				new Ints[]
				{
					new Ints { Id = 1, One = 1,   Two = 2,   Three = 3,   Four = 4,   Five = 5,  Nil = (int?)null },
					new Ints { Id = 2, One = 100, Two = 200, Three = 300, Four = 400, Five = 50, Nil = 600 }
				});
		}

		// TODO: this test should be rewritten to use different table as values source as currently update optimizer removes subquery for most of providers
		// SQL Server, MySQL, MariaDB and Access cannot put a row on the left of SET, and ClickHouse refuses a correlated UPDATE.
		// The YDB server does not assign a scalar sub-query to a NOT NULL column, and the SQL CE server rejects any sub-query
		// in SET.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), [TestProvName.AllSqlServer, TestProvName.AllMySql, TestProvName.AllMariaDB, TestProvName.AllAccess], ErrorMessage = ErrorHelper.Error_SqlRow_in_Update)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = "Can't set NULL or optional value to not null column")]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		public void UpdateRowSelect(
			[DataSources] string context)
		{
			var data = new[]
			{
				new Ints { Id = 1, One = 1,  Two = 2,  Three = 3,  Four = 4,  Five = 5,  Nil = (int?)null },
				new Ints { Id = 2, One = 10, Two = 20, Three = 30, Four = 40, Five = 50, Nil = (int?)null },
			};

			using var db   = GetDataContext(context);
			using var ints = db.CreateLocalTable(data);

			ints.Where(i => i.One == 10)
				.Set(i => i.One, i => i.Two * 5)
				.Set(
					i => Row(i.Two, i.Three),
					i => (from j in ints
						  where j.One == 1
						  select Row(i.Two * 10, j.Three * 100))
						 .Single())
				.Set(
					i => Row(i.Four, i.Nil),
					i => db.SelectQuery(() => Row(i.One * i.Four, (int?)600))
					       .Single())
				.Update();

			ints.OrderBy(i => i.One)
				.ToArray()
				.ShouldBeEquivalentTo(
				new Ints[]
				{
					new Ints { Id = 1, One = 1,   Two = 2,   Three = 3,   Four = 4,   Five = 5,  Nil = (int?)null },
					new Ints { Id = 2, One = 100, Two = 200, Three = 300, Four = 400, Five = 50, Nil = 600 }
				});
		}

		// Oracle 12+: the report's provider (measured on Oracle only by the reporter); the assertion looks for the extra SELECT of its SQL.
		[ActiveIssue(6339, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}False{1}the applied sub-query is wrapped in another SELECT",
			Details = "The applied sub-query is wrapped in another SELECT. Measured on the managed client of Oracle 12, 18, 19, 21 and 23; the native and Devart clients are not measured. The assertions on the updated rows are not measured")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6339")]
		public void UpdateRowSelectDoesNotWrapSelectQuerySubQuery(
			[IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			var data = new[]
			{
				new RowUpdateTarget { Key = 1, Fatal = false, Error = "initial" },
				new RowUpdateTarget { Key = 2, Fatal = false, Error = "initial" },
			};

			using var db     = GetDataContext(context);
			using var target = db.CreateLocalTable(data);

			target
				.Set(
					n => Row(n.Fatal, n.Error),
					n => (
						from _ in db.SelectQuery(() => 1)
						from duplicate in db
							.SelectQuery(() => true)
							.Where(_ => target.Any(d => d.Key == n.Key))
							.DefaultIfEmpty()
						select Row(
							duplicate,
							duplicate ? null : "Duplicate found")
						)
						.Single())
				.Update();

			// APPLY (SELECT ... FROM (SELECT ...
			var isWrapped = Regex.IsMatch(LastQuery!, @"APPLY\s*\(\s*SELECT\s[^()]*\bFROM\s*\(\s*SELECT\b", RegexOptions.IgnoreCase);

			isWrapped.ShouldBeFalse("the applied sub-query is wrapped in another SELECT");

			var rows = target
				.OrderBy(r => r.Key)
				.ToArray();

			rows.Length.ShouldBe(2);
			rows.ShouldAllBe(r => r.Fatal && r.Error == null);
		}

		sealed class RowUpdateTarget
		{
			[PrimaryKey]          public int     Key   { get; set; }
			[Column]              public bool    Fatal { get; set; }
			[Column(Length = 30)] public string? Error { get; set; }
		}

		// SQL Server, MySQL, MariaDB and Access cannot put a row on the left of SET, YDB cannot translate the correlation, and
		// ClickHouse refuses a correlated UPDATE. The SQL CE server rejects any sub-query in SET.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), [TestProvName.AllSqlServer, TestProvName.AllMySql, TestProvName.AllMariaDB, TestProvName.AllAccess], ErrorMessage = ErrorHelper.Error_SqlRow_in_Update)]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		public void UpdateRowWithConverters(
			[DataSources] string context)
		{
			var data = new ConvertedInts[]
			{
				// Note: linq2db applied *100 conversion when inserting into db
				new() { Id = 1, Cents = 1, Ints = 2 },
				new() { Id = 2, Cents = 81, Ints = 82 },
			};

			using var db   = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			// Assignment between SQL expressions doesn't go through converters.
			// The second element used to be `src.Ints * src.Cents`, which is now refused: one column stores what
			// it holds and the other a hundred times it, so the product counts neither. Asserted as its own rule
			// in ValueConversionTests.DivergentConversionsRefuseToCombine; the literal keeps the value the same.
			int count = table
				.Where(x => x.Id == 2)
				.Set(
					x => Row(x.Cents, x.Ints),
					x => (
						from src in table
						where src.Id == x.Id - 1
						// Note: linq2db applies *100 conversion to constant `1` in `Cents + 1`,
						// so Cents = Cents + 100.
						select Row(src.Cents + 1, src.Ints * 100)
					).Single()
				)
				.Update();

			var updated = table.Single(x => x.Id == 2);

			count.ShouldBe(1);
			updated.Cents.ShouldBe(2);   // Conversion /100 when read back from db
			updated.Ints.ShouldBe(200);  // Was computed as 2 * 100 in SQL update

			// Literal values should be converted but this isn't supported yet
			// because column context is lost in Row when building parameters.
			Shouldly.Should.Throw<LinqToDBException>(() =>
				table
					.Where(x => x.Id == 2)
					.Set(
						x => Row(x.Cents, x.Ints),
						x => (
							from src in table
							where src.Id == x.Id - 1
							select Row(3, src.Ints * 100)
						).Single()
					)
					.Update());

			// Parameters values should be converted as well, and aren't supported either.
			int i = 4;
			Shouldly.Should.Throw<LinqToDBException>(() =>
				table
					.Where(x => x.Id == 2)
					.Set(
						x => Row(x.Cents, x.Ints),
						x => (
							from src in table
							where src.Id == x.Id - 1
							select Row(i, src.Ints * 100)
						).Single()
					)
					.Update());
		}

		sealed class Ints : IEquatable<Ints>
		{
			[PrimaryKey]
			public int  Id   { get; set; }
			public int  One { get; set; }
			public int  Two   { get; set; }
			public int  Three { get; set; }
			public int  Four  { get; set; }
			public int  Five  { get; set; }
			public int? Nil   { get; set; }

			public bool Equals(Ints? other)
			{
				return other       != null
					&& other.One   == One
					&& other.Two   == Two
					&& other.Three == Three
					&& other.Four  == Four
					&& other.Five  == Five
					&& other.Nil   == Nil;
			}
		}

		sealed class Mixed
		{
			[PrimaryKey] public int Id { get; set; }
			public int      Int    { get; set; }
			public string?  Str    { get; set; }
			public DateTime Date   { get; set; }
			public double   Double { get; set; }
			public bool     Bool   { get; set; }
		}

		sealed class ConvertedInts
		{
			[PrimaryKey]
			public int Id { get; set; }

			[ValueConverter(ConverterType = typeof(CentsConverter))]
			public int Cents { get; set; }
			public int Ints { get; set; }
		}

		// Stores values in cents
		sealed class CentsConverter() : ValueConverter<int, int>(net => 100 * net, sql => sql / 100, false);

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3631")]
		public void RowInConstantRows([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(CountryStateTable.Data);

			var result = tb
					.Where(x => Row(x.Country, x.State).In(Row("US", "CA"), Row("US", "NY")))
					.ToList();
		}

		// The blanket declaration is linq2db's own refusal; the rest are providers that get past it and then break
		// in genuinely different places - a driver cast, a parameter-type refusal, a server operand error. Those
		// per-provider ones describe the direct path only: over a remote context the row value fails to serialize
		// before any provider is reached, so the same set shares one remote declaration at the end.
		[ActiveIssue(3631, ErrorTypeName = "LinqToDB.LinqToDBException",
			ErrorMessage = "Inappropriate SqlRow expression, only Sql.Row() and sub-selects are valid.",
			Details = "Issue number taken from the test's own Description, which the bare attribute did not carry. A row built from a local collection is not accepted where Sql.Row() is.")]
		[ActiveIssue(3631, Configuration = TestProvName.AllPostgreSQL, ErrorTypeName = "System.InvalidCastException",
			ErrorMessage = "Writing values of 'LinqToDB.Sql+SqlRow", SkipForLinqService = true,
			Details = "Npgsql has no writer for the row type.")]
		[ActiveIssue(3631, Configuration = TestProvName.AllClickHouse, ErrorTypeName = "LinqToDB.LinqToDBException",
			ErrorMessage = "Parameters not supported for ClickHouse provider", SkipForLinqService = true,
			Details = "ClickHouse takes no parameters here at all, so it never reaches the row type.")]
		[ActiveIssue(3631, Configuration = TestProvName.AllMySqlConnector, ErrorTypeName = "System.NotSupportedException",
			ErrorMessage = "Parameter type SqlRow", SkipForLinqService = true, Details = "MySqlConnector refuses the parameter type by name.")]
		[ActiveIssue(3631, Configuration = TestProvName.AllMySqlData, ErrorTypeName = "MySql.Data.MySqlClient.MySqlException",
			ErrorMessage = "Operand should contain", SkipForLinqService = true, Details = "MySql.Data sends it and the server rejects the operand arity - the one provider that gets as far as the server.")]
		[ActiveIssue(3631, Configuration = ProviderName.InformixDB2, ErrorTypeName = "System.InvalidCastException",
			ErrorMessage = "Specified cast is not valid.", SkipForLinqService = true, Details = "Informix fails inside the driver instead.")]
		[ActiveIssue(3631, Configuration = TestProvName.AllYdb, ErrorTypeName = "System.InvalidOperationException",
			ErrorMessage = "Writing value of 'LinqToDB.Sql+SqlRow", SkipForLinqService = true, Details = "as the PostgreSQL half, in YDB's wording.")]
		[ActiveIssue(3631, Configuration = TestProvName.AllOracle, ErrorTypeName = "System.ArgumentException",
			ErrorMessage = "ORA-50028", SkipForLinqService = true,
			Details = "no-declaration: Oracle binds the row parameter and the driver rejects the binding - reached only on the direct path.")]
		[ActiveIssue(3631, Configurations = [TestProvName.AllClickHouse, ProviderName.InformixDB2, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllYdb],
			ErrorTypeName = "LinqToDB.Common.LinqToDBConvertException",
			ErrorMessage = "Cannot convert value 'LinqToDB.Sql+SqlRow", SkipForNonLinqService = true,
			Details = "no-declaration: over a remote context the SqlRow value does not round-trip, so every provider that gets past linq2db's own refusal fails here instead of in its own driver.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3631")]
		public void RowInMaterializedRowList([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(CountryStateTable.Data);

			var items = new List<(string Country, string State)>();
			items.Add(("US", "CA"));
			items.Add(("US", "NY"));
			var rows = items.Select(item => Row(item.Country, item.State)).ToList();

			var result = tb
					.Where(x => Row(x.Country, x.State).In(rows))
					.ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3631")]
		public void RowInInlineProjectionOfLocalCollection([DataSources(TestProvName.AllAccess, TestProvName.AllSqlServer, TestProvName.AllSybase, ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(CountryStateTable.Data);

			var items = new List<(string Country, string State)>();
			items.Add(("US", "CA"));
			items.Add(("US", "NY"));

			var result = tb
					.Where(x => Row(x.Country, x.State).In(items.Select(item => Row(item.Country, item.State))))
					.ToList();
		}

		// missing API
		//[Test(Description = "https://github.com/linq2db/linq2db/issues/3631")]
		//public void RowInLocalCollection([DataSources] string context)
		//{
		//	using var db = GetDataContext(context);
		//	using var tb = db.CreateLocalTable(CountryStateTable.Data);

		//	var items = new List<(string Country, string State)>();
		//	items.Add(("US", "CA"));
		//	items.Add(("US", "NY"));

		//	var result = tb
		//			.Where(x => Row(x.Country, x.State).In(items))
		//			.ToList();
		//}

		[Table]
		sealed class CountryStateTable
		{
			[PrimaryKey] public int Id { get; set; }
			[Column(Length = 2), NotNull] public string Country { get; set; } = null!;
			[Column(Length = 2), NotNull] public string State { get; set; } = null!;

			public static readonly CountryStateTable[] Data = new[]
			{
				new CountryStateTable() { Id = 1, Country = "US", State = "AL" },
				new CountryStateTable() { Id = 2, Country = "US", State = "AZ" },
				new CountryStateTable() { Id = 3, Country = "US", State = "CA" },
				new CountryStateTable() { Id = 4, Country = "US", State = "FL" },
				new CountryStateTable() { Id = 5, Country = "US", State = "IN" },
				new CountryStateTable() { Id = 6, Country = "US", State = "OH" },
				new CountryStateTable() { Id = 7, Country = "US", State = "NY" },
				new CountryStateTable() { Id = 8, Country = "CA", State = "AB" },
				new CountryStateTable() { Id = 9, Country = "CA", State = "ON" },
			};
		}
	}
}
