using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Text.RegularExpressions;
using System.Threading;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	static class ClockExtensions
	{
		[Sql.Extension("MAX(CASE WHEN {left} < {right} THEN 1 ELSE 0 END)", IsAggregate = true, ServerSideOnly = true)]
		public static AnalyticFunctions.IReadyToFunction<int> AnyEarlier(this Sql.ISqlExtension? ext, [ExprParameter] DateTime left, [ExprParameter] DateTime right)
			=> throw new ServerSideOnlyException(nameof(AnyEarlier));

		[Sql.Extension("CURRENT_DATE", ServerSideOnly = true)]
		public static AnalyticFunctions.IReadyToFunction<DateTime> ServerDay => throw new ServerSideOnlyException(nameof(ServerDay));
	}

	[TestFixture]
	public class DateTimeFunctionsTests : TestBase
	{
		const string DevartRoundsDown = "no-declaration: unvalidated: Devart returns the whole-unit difference a hair under the integer (100 as 99.999..., 6000 as 5999.999...), so the (int) truncation loses one unit. The provider cannot be reached from this workstation - it needs a licence key - and Oracle has no GitHub-CI leg, so no failure text was ever harvested to declare against. No issue tracks it; the original attributes named the symptom but not the exception.";

		//This custom comparers allows for an error of 1 millisecond.
		public class CustomIntComparer : IEqualityComparer<int>
		{
			private readonly int _precision;

			public CustomIntComparer(int precision)
			{
				_precision = precision;
			}

			public bool Equals(int x, int y) => (x >= (y - _precision) && x <= (y + _precision));

			public int GetHashCode(int obj) => 0;
		}

		public class CustomNullableIntComparer : IEqualityComparer<int?>
		{
			private readonly int _precision;

			public CustomNullableIntComparer(int precision)
			{
				_precision = precision;
			}

			public bool Equals(int? x, int? y)
			{
				if (!x.HasValue) return false;
				if (!y.HasValue) return false;
				return (x.Value >= (y.Value - _precision) && x.Value <= (y.Value + _precision));
			}

			public int GetHashCode(int? obj) => 0;
		}

		public class CustomNullableDateTimeComparer : IEqualityComparer<DateTime?>
		{
			public bool Equals(DateTime? x, DateTime? y)
			{
				if (!x.HasValue) return false;
				if (!y.HasValue) return false;
				return x.Value.Between(y.Value.AddMilliseconds(-1), y.Value.AddMilliseconds(1));
			}

			public int GetHashCode(DateTime? obj) => 0;
		}

		public class CustomDateTimeComparer : IEqualityComparer<DateTime>
		{
			public bool Equals(DateTime x, DateTime y)
			{
				return x.Between(y.AddMilliseconds(-1), y.AddMilliseconds(1));
			}

			public int GetHashCode(DateTime obj) => 0;
		}

		[Test]
		[NoBaselines("Server-side date generation test")]
		public void GetDate([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.ID == 1 select new { Now = Sql.AsSql(Sql.GetDate()) };
			var sqlNow = q.First().Now;

			// Sql.GetDate() and Sql.CurrentTimestamp emit identical server-side SQL — keep this list aligned with CurrentTimestamp.
			var now    = sqlNow.Kind is DateTimeKind.Utc
					|| context.IsAnyOf(
						TestProvName.AllSapHana,
						ProviderName.ClickHouseMySql, ProviderName.ClickHouseDriver,
						TestProvName.AllInformix,
						TestProvName.AllDB2,
						TestProvName.AllMySql,
						TestProvName.AllSybase,
						TestProvName.AllDuckDB,
						TestProvName.AllFirebirdLess4,
						TestProvName.AllYdb)
				? DateTime.Now.ToUniversalTime()
				: DateTime.Now;

			Assert.That((sqlNow - now).Duration().TotalMinutes, Is.LessThan(5));
		}

		[Test]
		[NoBaselines("Server-side date generation test")]
		public void CurrentTimestamp([DataSources] string context, [Values] bool inline)
		{
			using var db = GetDataContext(context);
			db.InlineParameters = inline;

			var q      = from p in db.Person where p.ID == 1 select new { Now = Sql.CurrentTimestamp };
			var sqlNow = q.First().Now;

			// Sybase, MySQL, MariaDB, DB2 LUW, INFORMIX, SAP HANA return UTC as it doesn't have timezone information
			// ClickHouse returns UTC, but strangely works for Octonica
			var now    = sqlNow.Kind is DateTimeKind.Utc
					|| context.IsAnyOf(
						TestProvName.AllSapHana,
						ProviderName.ClickHouseMySql, ProviderName.ClickHouseDriver,
						TestProvName.AllInformix,
						TestProvName.AllDB2,
						TestProvName.AllMySql,
						TestProvName.AllSybase,
						TestProvName.AllDuckDB,
						TestProvName.AllFirebirdLess4)
				? DateTime.Now.ToUniversalTime()
				: DateTime.Now;

			Assert.That((sqlNow - now).Duration().TotalMinutes, Is.LessThan(5));
		}

		[Test]
		[NoBaselines("Server-side date generation test")]
		public void CurrentTimestamp2([DataSources] string context, [Values] bool inline)
		{
			using var db = GetDataContext(context);
			db.InlineParameters = inline;

			var q      = from p in db.Person where p.ID == 1 select new { Now = Sql.CurrentTimestamp2 };
			var sqlNow = q.First().Now;

			// Sql.CurrentTimestamp2 emits the same server-side SQL as Sql.CurrentTimestamp — keep this list aligned.
			var now    = sqlNow.Kind is DateTimeKind.Utc
					|| context.IsAnyOf(
						TestProvName.AllSapHana,
						ProviderName.ClickHouseMySql, ProviderName.ClickHouseDriver,
						TestProvName.AllInformix,
						TestProvName.AllDB2,
						TestProvName.AllMySql,
						TestProvName.AllSybase,
						TestProvName.AllFirebirdLess4,
						TestProvName.AllDuckDB,
						TestProvName.AllYdb)
				? DateTime.Now.ToUniversalTime()
				: DateTime.Now;

			Assert.That((sqlNow - now).Duration().TotalMinutes, Is.LessThan(5));
		}

		[Test]
		public void CurrentTimestampUtcClientSide()
		{
			var delta = Sql.CurrentTimestampUtc - DateTime.UtcNow;
			using (Assert.EnterMultipleScope())
			{
				Assert.That(delta.Duration().TotalSeconds, Is.LessThan(5));
				Assert.That(Sql.CurrentTimestampUtc.Kind, Is.EqualTo(DateTimeKind.Utc));
			}
		}

		[Test]
		[NoBaselines("Server-side date generation test")]
		public void CurrentTimestampUtc(
			[DataSources(TestProvName.AllNativeAccess, TestProvName.AllFirebird, ProviderName.SqlCe,
				TestProvName.AllSqlServer2005, TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataContext(context);
			var dbUtcNow = db.Select(() => Sql.AsSql(Sql.CurrentTimestampUtc));

			var now   = DateTime.UtcNow;
			var delta = (now - dbUtcNow).Duration();
			Assert.That(
				delta.TotalMinutes, Is.LessThan(5),
				$"{now}, {dbUtcNow}, {delta}");

			// we don't set kind and rely on provider's behavior
			// Most providers return Unspecified, but at least it shouldn't be Local
			if (context.IsAnyOf(ProviderName.ClickHouseOctonica, ProviderName.ClickHouseDriver, TestProvName.AllYdb))
				Assert.That(dbUtcNow.Kind, Is.EqualTo(DateTimeKind.Utc));
			else
				Assert.That(dbUtcNow.Kind, Is.EqualTo(DateTimeKind.Unspecified));
		}

		[Test]
		[NoBaselines("Server-side date generation test")]
		public void CurrentTzTimestamp(
			[IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllOracle, TestProvName.AllPostgreSQL10Plus, TestProvName.AllClickHouse)]
			string context)
		{
			using var db = GetDataContext(context);
			var dbTzNow = db.Select(() => Sql.AsSql(Sql.CurrentTzTimestamp));

			var now   = DateTimeOffset.Now;
			var delta = (now - dbTzNow).Duration();
			Assert.That(
				delta.TotalMinutes, Is.LessThan(5),
				$"{now}, {dbTzNow}, {delta}");
		}

		[Test]
		[NoBaselines("Server-side date generation test")]
		public void DateTimeOffsetNow([DataSources] string context, [Values] bool inline)
		{
			using var db = GetDataContext(context);
			db.InlineParameters = inline;

			var row = db.Person.Where(p => p.ID == 1)
				.Select(_ => Sql.AsSql(DateTimeOffset.Now))
				.Select(v => new { Full = v, v.Year, v.Month, v.Day, v.Hour, v.Minute, v.Second })
				.First();

			// ClickHouse, PGSQL: session timezone used when set explicitly for connection
			// MySql/MariaDB, YDB: returns UTC
			// Oracle used to belong here, because EXTRACT over a TIMESTAMP WITH TIME ZONE answers in UTC. Its
			// components are now read through a cast to TIMESTAMP, which keeps the offset the value carries - so
			// SYSTIMESTAMP's components are the server's local ones, the same shape every offset-preserving
			// provider has.
			var returnsUtc = context.IsAnyOf(
				TestProvName.AllPostgreSQL,
				TestProvName.AllClickHouse,
				TestProvName.AllMySql,
				TestProvName.AllYdb,
				TestProvName.AllDuckDB);
			var kind       = returnsUtc
				? DateTimeKind.Utc
				: DateTimeKind.Local;

			var dbParts = new DateTime(row.Year, row.Month, row.Day, row.Hour, row.Minute, row.Second, kind);
			var now     = DateTimeOffset.Now;

			// Component check — what the server actually generated, no ADO.NET TZ coercion.
			// Most providers return local time + local offset → components match local wall-clock.
			// Postgres / ClickHouse / Ydb / DuckDB normalize to UTC internally → components are UTC.
			var expectedParts = returnsUtc ? DateTime.UtcNow : DateTime.Now;

			Assert.That(
				(expectedParts - dbParts).Duration().TotalMinutes, Is.LessThan(5),
				$"expected {expectedParts:O}, db parts {dbParts:O}");

			// Round-trip instant matches on every provider — on plain-timestamp providers
			// ADO.NET attaches the client's local offset, which equals the server's offset.
			Assert.That(
				(now - row.Full).Duration().TotalMinutes, Is.LessThan(5),
				$"{now}, {row.Full}");

			// Offset preserved on TZ-aware-non-normalized providers
			if (returnsUtc)
				Assert.That(row.Full.Offset, Is.EqualTo(TimeSpan.Zero));
			else
				Assert.That(row.Full.Offset, Is.EqualTo(now.Offset));
		}

		[Test]
		[NoBaselines("Server-side date generation test")]
		public void DateTimeOffsetNowUtc([DataSources] string context, [Values] bool inline)
		{
			using var db = GetDataContext(context);
			db.InlineParameters = inline;

			var row = db.Person.Where(p => p.ID == 1)
				.Select(_ => Sql.AsSql(DateTimeOffset.UtcNow))
				.Select(v => new { Full = v, v.Year, v.Month, v.Day, v.Hour, v.Minute, v.Second })
				.First();

			var dbParts = new DateTime(row.Year, row.Month, row.Day, row.Hour, row.Minute, row.Second);
			var nowUtc  = DateTime.UtcNow;
			var now     = DateTimeOffset.UtcNow;

			// Components are always UTC for UtcNow on every provider — authoritative correctness check.
			Assert.That(
				(nowUtc - dbParts).Duration().TotalMinutes, Is.LessThan(5),
				$"client UTC {nowUtc:O}, db parts {dbParts:O}");

			// Round-trip Full:
			//   TZ-aware providers (offset 0 returned): full is the correct UTC instant.
			//   Plain-timestamp providers (SQL CE, SQL Server 2005) cannot return a zero offset;
			//   ADO.NET attaches the client's local offset to the UTC value, breaking the instant.
			//   The wall-clock part of Full still holds the right UTC value — compare Full.DateTime.
			if (context.IsAnyOf(
				TestProvName.AllSqlServer2005,
				ProviderName.SqlCe,
				TestProvName.AllSapHana,
				TestProvName.AllInformix,
				TestProvName.AllDB2,
				TestProvName.AllMySql,
				TestProvName.AllSQLite,
				TestProvName.AllAccess,
				TestProvName.AllFirebirdLess4))
			{
				Assert.That(
					(nowUtc - row.Full.DateTime).Duration().TotalMinutes, Is.LessThan(5),
					$"client UTC {nowUtc:O}, db full.DateTime {row.Full.DateTime:O}");
			}
			else
			{
				Assert.That(
					(now - row.Full).Duration().TotalMinutes, Is.LessThan(5),
					$"{now}, {row.Full}");
				Assert.That(row.Full.Offset, Is.EqualTo(TimeSpan.Zero));
			}
		}

		[Test]
		[NoBaselines("Server-side date generation test")]
		public void CurrentTimestampUtcClientSideParameter(
			[IncludeDataSources(true, TestProvName.AllFirebird, ProviderName.SqlCe)]
			string context)
		{
			using var db = GetDataContext(context);
			var dbUtcNow = db.Select(() => Sql.AsSql(Sql.CurrentTimestampUtc));

			var delta = (dbUtcNow - DateTime.UtcNow).Duration();
			Assert.That(delta.TotalSeconds, Is.LessThan(5));

			// We don't set kind and rely on provider's behavior
			// UTC is best/correct, most providers return Unspecified,
			// but at least it shouldn't be Local.
			Assert.That(dbUtcNow.Kind, Is.Not.EqualTo(DateTimeKind.Local));
		}

		[Test]
		public void CurrentTimestampUpdate([DataSources] string context)
		{
			using var db = GetDataContext(context);

				(
					from p in db.Types where p.ID == 100000 select p
				)
				.Update(t => new LinqDataTypes
				{
				BoolValue = true,
				DateTimeValue = Sql.CurrentTimestamp,
				});
			}

		[Test]
		public void CurrentTimestamp2Update([DataSources] string context)
		{
			using var db = GetDataContext(context);

			(
				from p in db.Types where p.ID == 100000 select p
			)
			.Update(t => new LinqDataTypes
			{
				BoolValue = true,
				DateTimeValue = Sql.CurrentTimestamp2,
			});
		}

		sealed class ConditionalDateRow
		{
			[PrimaryKey] public int Id { get; set; }

			public DateTime? Date { get; set; }
		}

		[ActiveIssue(5977, Configuration = TestProvName.AllDuckDB, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}1:01:01{1}but was",
			Details = "the TIMESTAMP parameter in a CASE with now() is shifted by the session zone offset; measured on DuckDB with TimeZone Asia/Tokyo.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5977")]
		// DuckDB: now() is TIMESTAMPTZ, so a TIMESTAMP parameter in the same CASE is shifted by the session zone; SQLite is the control
		public void UpdateConditionalParameterOrCurrentTimestamp([IncludeDataSources(TestProvName.AllDuckDB, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataConnection(context);

			// the defect shifts the parameter by the session time zone offset, so pin a non-UTC zone
			if (context.IsAnyOf(TestProvName.AllDuckDB))
				db.Execute("SET TimeZone = 'Asia/Tokyo'");

			using var tb = db.CreateLocalTable(new[] { new ConditionalDateRow { Id = 1, Date = new DateTime(2020, 1, 1) } });

			var test = new DateTime(2026, 6, 6, 1, 1, 1);

			tb.Update(x => new ConditionalDateRow
			{
				Date = x.Date != null ? test : Sql.CurrentTimestamp,
			});

			var stored = tb
				.Select(r => r.Date)
				.Single();

			stored.ShouldBe(test);
		}

		[Test]
		[NoBaselines("Server-side date generation test")]
		public void Now([DataSources] string context, [Values] bool inline)
		{
			using var db = GetDataContext(context);
			db.InlineParameters = inline;

			var row = db.Person.Where(p => p.ID == 1)
				.Select(_ => Sql.AsSql(DateTime.Now))
				.Select(v => new { Full = v, v.Year, v.Month, v.Day, v.Hour, v.Minute, v.Second })
				.First();

			// ClickHouse: requires session time zone set otherwise returns in server timezone
			// YDB: returns UTC
			var isUtc = context.IsAnyOf(TestProvName.AllClickHouse, TestProvName.AllYdb);
			var kind  = isUtc ? DateTimeKind.Utc : DateTimeKind.Local;

			var dbParts = new DateTime(row.Year, row.Month, row.Day, row.Hour, row.Minute, row.Second, kind);
			var now     = isUtc ? DateTime.UtcNow : DateTime.Now;

			// Server-side value correctness, no ADO.NET coercion in the path
			Assert.That(
				(now - dbParts).Duration().TotalMinutes, Is.LessThan(5),
				$"client {now:O}, db parts {dbParts:O}");

			// Round-tripped DateTime carries no offset, so it matches on every provider
			Assert.That(
				(now - row.Full).Duration().TotalMinutes, Is.LessThan(5),
				$"client {now:O}, db full {row.Full:O}");
		}

		[Test]
		[NoBaselines("Server-side date generation test")]
		public void UtcNow([DataSources] string context, [Values] bool inline)
		{
			using var db = GetDataContext(context);
			db.InlineParameters = inline;

			var row = db.Person.Where(p => p.ID == 1)
				.Select(_ => Sql.AsSql(DateTime.UtcNow))
				.Select(v => new { Full = v, v.Year, v.Month, v.Day, v.Hour, v.Minute, v.Second })
				.First();

			var dbParts = new DateTime(row.Year, row.Month, row.Day, row.Hour, row.Minute, row.Second);
			var now     = DateTime.UtcNow;

			Assert.That(
				(now - dbParts).Duration().TotalMinutes, Is.LessThan(5),
				$"client {now:O}, db parts {dbParts:O}");

			Assert.That(
				(now - row.Full).Duration().TotalMinutes, Is.LessThan(5),
				$"client {now:O}, db full {row.Full:O}");

			Assert.That(row.Full.Kind, Is.Not.EqualTo(DateTimeKind.Local));
		}

		// DuckDB has no translation for DateTime.UtcNow, so the client's value is written into the SQL.
		[Test, QueryCacheTest]
		[NoBaselines("Client-side date in the SQL")]
		public void UtcNowOfCachedQuery([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Person
				.Where(p => p.ID == 1)
				.Select(_ => Sql.AsSql(DateTime.UtcNow))
				.Select(v => new { Full = v, v.Year });

			var first  = query.First();
			var misses = query.GetCacheMissCount();

			Thread.Sleep(50);

			query
				.First()
				.Full
				.ShouldBeGreaterThan(first.Full);
			query
				.GetCacheMissCount()
				.ShouldBe(misses);
		}

		// DuckDB, as above: a provider that translates DateTime.UtcNow has no client value to write.
		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void UtcNowAsForcedParameter([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var inlined = db.Person
				.Where(p => p.ID == 1)
				.Select(_ => Sql.AsSql(DateTime.UtcNow));
			var forced = db.Person
				.Where(p => p.ID == 1)
				.Select(_ => Sql.AsSql(Sql.Parameter(DateTime.UtcNow)));

			inlined
				.GetStatement()
				.CollectParameters()
				.Length
				.ShouldBe(0);
			forced
				.GetStatement()
				.CollectParameters()
				.Length
				.ShouldBe(1);
		}

		sealed class Stamp
		{
			[PrimaryKey] public int      Id   { get; set; }
			[Column]     public DateTime Time { get; set; }
		}

		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockBesideColumn([DataSources] string context)
		{
			var today = DateTime.Today;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(
			[
				new Stamp { Id = 1, Time = today.AddDays(-2) },
				new Stamp { Id = 2, Time = today.AddDays(2) },
			]);

			AssertId(1, t => t.Time < DateTime.Now);
			AssertId(1, t => DateTime.UtcNow > t.Time);
			AssertId(2, t => t.Time > DateTime.Today);

			void AssertId(int expected, Expression<Func<Stamp, bool>> predicate)
			{
				table
					.Where(predicate)
					.Select(t => t.Id)
					.ToArray()
					.ShouldBe([expected]);
			}
		}

		sealed class OptionalStamp
		{
			[PrimaryKey] public int       Id   { get; set; }
			[Column]     public DateTime? Time { get; set; }
		}

		// In the projection the column beside the clock gives it a type.
		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockInCoalesce([DataSources] string context)
		{
			var today = DateTime.Today;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([new OptionalStamp { Id = 1, Time = null }]);

			var value = table
				.Select(t => Sql.AsSql(t.Time ?? DateTime.Now))
				.Single();

			value.ShouldBeInRange(today.AddDays(-2), today.AddDays(3));

			table
				.Count(t => (t.Time ?? DateTime.Now) > new DateTime(2000, 1, 1))
				.ShouldBe(1);
			table
				.Count(t => (t.Time ?? DateTime.Today) < new DateTime(2000, 1, 1))
				.ShouldBe(0);
		}

		sealed class ZonedStamp
		{
			[PrimaryKey] public int            Id   { get; set; }
			[Column]     public DateTimeOffset Time { get; set; }
		}

		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockBesideDateTimeOffsetColumn(
			// No column type for DateTimeOffset, and MySql.Data doesn't support it.
			[DataSources(
				TestProvName.AllAccess,
				TestProvName.AllFirebirdLess4,
				ProviderName.DB2,
				TestProvName.AllInformix,
				TestProvName.AllSapHana,
				TestProvName.AllSybase,
				TestProvName.AllMySqlData,
				ProviderName.SqlCe)]
			string context)
		{
			var now = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero);

			using var db = GetDataContext(context);

			// Not every provider takes a DateTimeOffset parameter, and only the clock is tested here.
			db.InlineParameters = true;

			using var table = db.CreateLocalTable(
			[
				new ZonedStamp { Id = 1, Time = now.AddDays(-3) },
				new ZonedStamp { Id = 2, Time = now.AddDays(3) },
			]);

			db.InlineParameters = false;

			AssertId(1, t => t.Time < DateTimeOffset.Now);
			AssertId(1, t => t.Time < DateTimeOffset.UtcNow);
			AssertId(1, t => t.Time < DateTimeOffset.UtcNow.AddDays(-1));
			AssertId(2, t => t.Time > DateTime.Today);

			void AssertId(int expected, Expression<Func<ZonedStamp, bool>> predicate)
			{
				table
					.Where(predicate)
					.Select(t => t.Id)
					.ToArray()
					.ShouldBe([expected]);
			}
		}

		sealed class DateStamp
		{
			[PrimaryKey]                       public int      Id    { get; set; }
			[Column(DataType = DataType.Date)] public DateTime Day   { get; set; }
			[Column(DbType = "date")]          public DateTime DbDay { get; set; }
		}

		// The clock has a time, so the row of today is earlier. Only these providers write the time beside a DATE column.
		// DbType cuts it off even in a literal, so only the missing parameter is checked there.
		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockBesideDateColumn([IncludeDataSources(true, TestProvName.AllPostgreSQL, TestProvName.AllInformix)] string context)
		{
			var today = DateTime.Today;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([new DateStamp { Id = 1, Day = today, DbDay = today }]);

			table
				.Count(t => t.Day < DateTime.Now)
				.ShouldBe(1);
			table
				.Where(t => t.DbDay < DateTime.Now)
				.ToSqlQuery()
				.Parameters
				.ShouldBeEmpty();
		}

		// SQLite compares dates as text, so the clock must be written in the column's format.
		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockInListBesideDateColumn([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			var today = DateTime.Today;

			using var db = GetDataContext(context);

			// A row inserted with parameters is stored with a time.
			db.InlineParameters = true;

			using var table = db.CreateLocalTable([new DateStamp { Id = 1, Day = today, DbDay = today }]);

			db.InlineParameters = false;

			table
				.Count(t => t.Day.In(DateTime.Today, new DateTime(2000, 1, 1)))
				.ShouldBe(1);
		}

		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockWrittenToColumn([DataSources] string context)
		{
			var today = DateTime.Today;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([new Stamp { Id = 1, Time = today.AddDays(-10) }]);

			table.Insert(() => new Stamp { Id = 2, Time = DateTime.Now });

			table
				.Where(t => t.Id == 1)
				.Set(t => t.Time, t => DateTime.UtcNow)
				.Update();

			var times = table
				.Select(t => t.Time)
				.ToArray();

			times.Length.ShouldBe(2);
			times.ShouldAllBe(time => time > today.AddDays(-2) && time < today.AddDays(3));
		}

		sealed class TicksConverter() : ValueConverter<DateTime, long>(v => v.Ticks, v => new DateTime(v), false);

		sealed class ConvertedStamp
		{
			[PrimaryKey]                                                     public int      Id   { get; set; }
			[Column, ValueConverter(ConverterType = typeof(TicksConverter))] public DateTime Time { get; set; }
		}

		// DuckDB has no translation for DateTime.UtcNow, so the client's value goes through the column's converter.
		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockBesideConvertedColumn([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			var today = DateTime.Today;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(
			[
				new ConvertedStamp { Id = 1, Time = today.AddDays(-2) },
				new ConvertedStamp { Id = 2, Time = today.AddDays(2) },
			]);

			table
				.Where(t => t.Time < DateTime.UtcNow)
				.Select(t => t.Id)
				.ToArray()
				.ShouldBe([1]);
		}

		// SQL Server and PostgreSQL don't translate DateTime.Now, and DuckDB doesn't translate DateTime.UtcNow, so the
		// client's value is sent.
		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockBesideColumnIsQueryParameter([IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([new Stamp { Id = 1, Time = DateTime.Today.AddDays(-2) }]);

			var query = context.IsAnyOf(TestProvName.AllDuckDB)
				? table.Where(t => t.Time < DateTime.UtcNow)
				: table.Where(t => t.Time < DateTime.Now);

			query
				.Count()
				.ShouldBe(1);
			query
				.GetStatement()
				.CollectParameters()
				.Length
				.ShouldBe(1);
			table
				.Where(t => t.Time < DateTime.Today)
				.GetStatement()
				.CollectParameters()
				.Length
				.ShouldBe(1);
		}

		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockBesideColumnExpression([DataSources] string context)
		{
			var today = DateTime.Today;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(
			[
				new Stamp { Id = 1, Time = today.AddDays(-5) },
				new Stamp { Id = 2, Time = today.AddDays(5) },
			]);

			AssertId(1, t => t.Time.AddDays(1) < DateTime.Now);
			AssertId(1, t => DateTime.Now > t.Time.AddDays(1));
			AssertId(1, t => t.Time.AddHours(1) < DateTime.UtcNow.AddDays(1));
			AssertId(2, t => t.Time.AddDays(1) > DateTime.Today.AddDays(1));
			AssertId(1, t => t.Time.AddDays(5) == (DateTime?)DateTime.Today);

			void AssertId(int expected, Expression<Func<Stamp, bool>> predicate)
			{
				table
					.Where(predicate)
					.Select(t => t.Id)
					.ToArray()
					.ShouldBe([expected]);
			}
		}

		// SQL Server and PostgreSQL don't translate DateTime.Now, and no provider translates DateTime.Today, so the client's
		// value is sent.
		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockBesideColumnExpressionIsQueryParameter(
			[IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var table = db.GetTable<Stamp>();
			var dates = db.GetTable<DateWithSeconds>();

			if (context.IsAnyOf(TestProvName.AllSqlServer, TestProvName.AllPostgreSQL))
			{
				AssertParameters(1, table.Where(t => t.Time.AddDays(1) < DateTime.Now));
				AssertParameters(1, table.Where(t => DateTime.Now > t.Time.AddDays(1)));

				// The text is the same on every execution.
				var query = table.Where(t => t.Time.AddDays(1) < DateTime.Now);
				var text  = query.ToSqlQuery().Sql;

				Thread.Sleep(50);

				query
					.ToSqlQuery()
					.Sql
					.ShouldBe(text);
			}

			AssertParameters(1, table.Where(t => t.Time.AddDays(1) < DateTime.Today));
			AssertParameters(1, table.Where(t => t.Time.AddDays(1) < DateTime.Today.AddDays(1)));
			AssertParameters(1, table.Where(t => t.Time.AddDays(1) == (DateTime?)DateTime.Today));

			// Equal clocks are one parameter.
			AssertParameters(1, table.Where(t => t.Time.AddDays(1) < DateTime.Today && t.Time.AddDays(9) > DateTime.Today));

			// The value beside a computed DATE stays a literal, and so does one that is asked for.
			AssertParameters(0, dates.Where(t => t.Date.AddDays(1) < DateTime.Today));
			AssertParameters(0, table.Where(t => t.Time.AddDays(1) < Sql.Constant(DateTime.Today)));
			AssertParameters(0, table.Where(t => t.Time.AddDays(1) < (DateTime?)Sql.Constant(DateTime.Today)));
			AssertParameters(0, table.Where(t => t.Time.AddDays(1) < Sql.ToSql(DateTime.Today)));
			AssertParameters(0, table.Where(t => t.Time.AddDays(1) < (DateTime?)Sql.ToSql(DateTime.Today)));

			db.InlineParameters = true;

			AssertParameters(0, table.Where(t => t.Time.AddDays(1) < DateTime.Today));

			static void AssertParameters<T>(int expected, IQueryable<T> query)
			{
				query
					.GetStatement()
					.CollectParameters()
					.Length
					.ShouldBe(expected);
			}
		}

		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockInFilterFunction([DataSources] string context)
		{
			var today = DateTime.Today;
			var past  = new DateTime(2000, 1, 1);
			var far   = today.AddDays(30);

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(
			[
				new Stamp { Id = 1, Time = today.AddDays(-5) },
				new Stamp { Id = 2, Time = today.AddDays(5) },
			]);

			AssertId(2, t => t.Time.Between(DateTime.Now, far));
			AssertId(1, t => t.Time.Between(past, DateTime.UtcNow));
			AssertId(1, t => t.Time.NotBetween(DateTime.Today, far));
			AssertId(1, t => t.Time.AddDays(5).In(DateTime.Today, past));
			AssertId(2, t => t.Time.AddDays(5).NotIn(DateTime.Today, past));
			AssertId(2, t => !t.Time.AddDays(5).In(DateTime.Today, past));
			AssertId(1, t => t.Time.AddDays(5).AddHours(13).Between(DateTime.Today.AddHours(12), DateTime.Today.AddHours(14)));
			AssertId(1, t => t.Time.AddDays(5).AddHours(13).In(DateTime.Today.AddHours(13), past));
			AssertId(1, t => (t.Id == 1 ? t.Time : DateTime.Now) < today.AddDays(-2));
			AssertId(2, t => (t.Id == 1 ? t.Time : t.Id == 2 ? DateTime.Today : past) > today.AddDays(-2));
			AssertId(1, t => (t.Id == 1 ? DateTime.Today : DateTime.Now) > t.Time.AddDays(1));
			AssertId(2, t => t.Time.AddDays(5).IsDistinctFrom(DateTime.Today));

			// Informix has no DateDiff function.
			if (!context.IsAnyOf(TestProvName.AllInformix))
			{
				AssertId(1, t => Sql.DateDiff(Sql.DateParts.Day, t.Time, DateTime.Today) == 5);
				AssertId(1, t => Sql.DateDiff(Sql.DateParts.Hour, t.Time, DateTime.Today.AddHours(13)) == 133);
				AssertId(2, t => Sql.DateDiff(Sql.DateParts.Day, t.Time, DateTime.Now) < -1);
			}

			void AssertId(int expected, Expression<Func<Stamp, bool>> predicate)
			{
				table
					.Where(predicate)
					.Select(t => t.Id)
					.ToArray()
					.ShouldBe([expected]);
			}
		}

		sealed class DateAndTime
		{
			[PrimaryKey]                       public int       Id       { get; set; }
			[Column]                           public DateTime  Time     { get; set; }
			[Column(DataType = DataType.Date)] public DateTime  Date     { get; set; }
			[Column(DataType = DataType.Date)] public DateTime? NullDate { get; set; }
			[Column]                           public DateTime? NullTime { get; set; }
			[Column]                           public DateTime  Expected { get; set; }
			[Column]                           public DateTime  Target   { get; set; }
		}

		// A parameter would take the type of the DATE branch on several providers and lose its time.
		// Firebird and Informix refuse a CASE with a DATE and a date with time, and Sybase makes it a DATE with a literal too.
		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockBesideDateInConditional([DataSources(TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllSybase)] string context)
		{
			var today = DateTime.Today;
			var past  = new DateTime(2000, 1, 1);

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(
			[
				new DateAndTime { Id = 1, Time = today.AddDays(-2).AddHours(5), Date = today.AddDays(-2), NullDate = today.AddDays(-2), Expected = today.AddDays(-2), Target = past },
				new DateAndTime { Id = 2, Time = today.AddHours(1), Date = today, Expected = today.AddHours(13), Target = past },
			]);

			AssertClock(t => (t.Id == 1 ? t.Date : DateTime.Today.AddHours(13)) > t.Time);
			AssertClock(t => t.Time < (t.Id == 2 ? DateTime.Today.AddHours(13) : t.Date));
			AssertClock(t => (t.Id == 1 ? t.Date : t.Id == 2 ? DateTime.Today.AddHours(13) : past) > t.Time);
			AssertClock(t => (t.Id == 2 ? DateTime.Today.AddHours(13) : t.Id == 1 ? t.Date : past) > t.Time);
			AssertClock(t => (t.Id == 1 ? t.NullDate : t.Id == 2 ? DateTime.Today.AddHours(13) : past) > t.Time);
			AssertClock(t => t.NullDate.GetValueOrDefault(DateTime.Today.AddHours(13)) > t.Time);

			// An equal clock before it is a parameter.
			AssertClock(t => t.Time < DateTime.Today.AddHours(13) && (t.Id == 1 ? t.Date : DateTime.Today.AddHours(13)) > t.Time);

			AssertStored(t => t.Id == 1 ? t.Date : DateTime.Today.AddHours(13));

			// YDB refuses a nullable expression, whatever its default is, for a NOT NULL column.
			if (!context.IsAnyOf(TestProvName.AllYdb))
				AssertStored(t => t.NullDate.GetValueOrDefault(DateTime.Today.AddHours(13)));

			void AssertStored(Expression<Func<DateAndTime, DateTime>> value)
			{
				table
					.Set(t => t.Target, past)
					.Update();
				table
					.Set(t => t.Target, value)
					.Update();

				var row = table.Single(t => t.Id == 2);

				row.Target.ShouldBe(row.Expected);
			}

			void AssertClock(Expression<Func<DateAndTime, bool>> predicate)
			{
				table
					.Where(predicate)
					.Select(t => t.Id)
					.ToArray()
					.ShouldBe([2]);
			}
		}

		// Informix doesn't translate TotalDays, with a variable either.
		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockInTimeSpanFilter([DataSources(TestProvName.AllInformix)] string context)
		{
			var today = DateTime.Today;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(
			[
				new Stamp { Id = 1, Time = today.AddDays(-5) },
				new Stamp { Id = 2, Time = today.AddDays(5) },
			]);

			table
				.Where(t => (DateTime.Now - t.Time).TotalDays > 1)
				.Select(t => t.Id)
				.ToArray()
				.ShouldBe([1]);
			table
				.Where(t => (t.Time - DateTime.Today).TotalDays > 1)
				.Select(t => t.Id)
				.ToArray()
				.ShouldBe([2]);
			table
				.Where(t => (DateTime.Today.AddHours(13) - t.Time).TotalHours > 132)
				.Select(t => t.Id)
				.ToArray()
				.ShouldBe([1]);
		}

		// Informix translates neither TotalDays nor DateDiff.
		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockInSelectedDateDifference([DataSources(TestProvName.AllInformix)] string context)
		{
			var today = DateTime.Today;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(
			[
				new Stamp { Id = 1, Time = today.AddDays(-5) },
				new Stamp { Id = 2, Time = today.AddDays(5) },
			]);

			AssertValues([5, -5], t => (DateTime.Today - t.Time).TotalDays);
			AssertValues([-5, 5], t => (t.Time - DateTime.Today).TotalDays);
			AssertValues([133, -107], t => (DateTime.Today.AddHours(13) - t.Time).TotalHours);
			AssertValues([5, -5], t => Sql.DateDiff(Sql.DateParts.Day, t.Time, DateTime.Today)!.Value);
			AssertValues([-5, 5], t => Sql.DateDiff(Sql.DateParts.Day, DateTime.Today, t.Time)!.Value);
			AssertValues([133, -107], t => Sql.DateDiff(Sql.DateParts.Hour, t.Time, DateTime.Today.AddHours(13))!.Value);

			table
				.GroupBy(t => (DateTime.Today - t.Time).TotalDays)
				.Select(g => new { g.Key, Count = g.Count() })
				.ToArray()
				.Select(g => (Math.Round(g.Key, 3), g.Count))
				.OrderBy(g => g)
				.ShouldBe([(-5, 1), (5, 1)]);
			table
				.GroupBy(t => Sql.DateDiff(Sql.DateParts.Day, t.Time, DateTime.Today))
				.Select(g => new { g.Key, Count = g.Count() })
				.ToArray()
				.Select(g => (g.Key, g.Count))
				.OrderBy(g => g)
				.ShouldBe([(-5, 1), (5, 1)]);
			table
				.OrderBy(t => (DateTime.Today - t.Time).TotalDays)
				.Select(t => t.Id)
				.ToArray()
				.ShouldBe([2, 1]);
			table
				.OrderBy(t => Sql.DateDiff(Sql.DateParts.Day, t.Time, DateTime.Today))
				.Select(t => t.Id)
				.ToArray()
				.ShouldBe([2, 1]);

			void AssertValues(double[] expected, Expression<Func<Stamp, double>> selector)
			{
				table
					.OrderBy(t => t.Id)
					.Select(selector)
					.ToArray()
					.Select(value => Math.Round(value, 3))
					.ShouldBe(expected);
			}
		}

		sealed class Duration
		{
			[PrimaryKey] public int      Id     { get; set; }
			[Column]     public DateTime Time   { get; set; }
			[Column]     public int      Days   { get; set; }
			[Column]     public double   Length { get; set; }
		}

		// Informix translates neither TotalDays nor DateDiff.
		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockInDateDifferenceWrittenToColumn([DataSources(TestProvName.AllInformix)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([new Duration { Id = 1, Time = DateTime.Today.AddDays(-5) }]);

			table
				.Set(t => t.Length, t => (DateTime.Today - t.Time).TotalDays)
				.Update();
			table
				.Single()
				.Length
				.ShouldBe(5, 0.001);

			// DateDiff is an optional Int64 on YDB, which refuses it for an int column, without a clock too.
			if (!context.IsAnyOf(TestProvName.AllYdb))
			{
				table
					.Set(t => t.Days, t => Sql.DateDiff(Sql.DateParts.Day, t.Time, DateTime.Today)!.Value)
					.Update();
				table
					.Single()
					.Days
					.ShouldBe(5);
			}
		}

		// SQL Server, PostgreSQL, DuckDB and SQLite stand for the others, except ClickHouse: it keeps the literal.
		// ClockInDateDifferenceWrittenToColumn checks the values on every provider.
		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockInDateDifferenceWrittenToColumnIsQueryParameter(
			[IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([new Duration { Id = 1, Time = DateTime.Today.AddDays(-5) }]);

			var commands = new SaveCommandInterceptor();
			db.AddInterceptor(commands);

			table
				.Set(t => t.Days, t => Sql.DateDiff(Sql.DateParts.Day, t.Time, DateTime.Today)!.Value)
				.Update();
			commands.Parameters.Length.ShouldBe(1);

			table
				.Set(t => t.Length, t => (DateTime.Today - t.Time).TotalDays)
				.Update();
			commands.Parameters.Length.ShouldBe(1);
		}

		[Sql.Expression("CASE WHEN {0} > {1} THEN {0} ELSE {1} END")]
		static DateTime Later(DateTime left, DateTime right) => left > right ? left : right;

		[Sql.Function("LAST_DAY", ServerSideOnly = true)]
		static DateTime LastDay(DateTime date) => throw new ServerSideOnlyException(nameof(LastDay));

		[Sql.Expression("CASE WHEN {0} < {1} THEN 1 ELSE 0 END", ServerSideOnly = true)]
		static int IsEarlier(DateTime left, DateTime right) => throw new ServerSideOnlyException(nameof(IsEarlier));

		[Sql.Extension("CASE WHEN {left} < {right} THEN 1 ELSE 0 END", ServerSideOnly = true)]
		static int IsLess<T>([ExprParameter] T left, [ExprParameter] T right) => throw new ServerSideOnlyException(nameof(IsLess));

		[Sql.Expression("{0}", ServerSideOnly = true)]
		static DateTime Same(DateTime value) => throw new ServerSideOnlyException(nameof(Same));

		[Sql.Expression("({0} + 1)", ServerSideOnly = true)]
		static int Next(int value) => throw new ServerSideOnlyException(nameof(Next));

		// Some databases convert a parameter to the DATE beside it, and its time is lost. Sybase does it with a literal too, and
		// the Access engine has no CASE.
		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockBesideComputedDate([DataSources(TestProvName.AllAccess, TestProvName.AllSybase)] string context)
		{
			var today = DateTime.Today;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(
			[
				new DateAndTime { Id = 1, Time = today.AddHours(12), Date = today, Expected = today, Target = today },
			]);

			AssertRow(t => t.Time.Date < DateTime.Today.AddHours(13));
			AssertRow(t => DateTime.Today.AddHours(13) > t.Time.Date);
			AssertRow(t => !t.Time.Date.Between(DateTime.Today.AddHours(13), DateTime.Today.AddHours(14)));
			AssertRow(t => t.Time.Date.NotIn(DateTime.Today.AddHours(13), DateTime.Today.AddHours(14)));
			AssertRow(t => ((DateTime?)t.Time.Date ?? t.Time) < DateTime.Today.AddHours(13));
			AssertRow(t => ((DateTime?)t.Date ?? t.Time) < DateTime.Today.AddHours(13));
			AssertRow(t => Later(t.Date, t.Date) < DateTime.Today.AddHours(13));
			AssertRow(t => DateTime.Today.AddHours(13) > Later(t.Date, t.Date));
			AssertRow(t => !Later(t.Date, t.Date).Between(DateTime.Today.AddHours(13), DateTime.Today.AddHours(14)));
			AssertRow(t => Later(t.Date, t.Date).NotIn(DateTime.Today.AddHours(13), DateTime.Today.AddHours(14)));
			AssertRow(t => IsEarlier(Later(t.Date, t.Date), DateTime.Today.AddHours(13)) == 1);
			AssertRow(t => t.Time < DateTime.Today.AddHours(13) && t.Time.Date < DateTime.Today.AddHours(13));

			// NULLIF on SAP HANA makes a DATE of a literal too.
			if (!context.IsAnyOf(TestProvName.AllSapHana))
				AssertRow(t => Sql.NullIf<DateTime>(t.Date, DateTime.Today.AddHours(13)) < t.Time);

			// Firebird and Informix refuse a CASE with a DATE and a date with time.
			if (!context.IsAnyOf(TestProvName.AllFirebird, TestProvName.AllInformix))
				AssertRow(t => Later(Later(t.Date, t.Date), DateTime.Today.AddHours(13)) > t.Time);

			void AssertRow(Expression<Func<DateAndTime, bool>> predicate)
			{
				table
					.Where(predicate)
					.Count()
					.ShouldBe(1);
			}
		}

		// The function's result can be a DATE on the server, and only the user knows that. SQL Server, PostgreSQL, DuckDB, SQLite,
		// YDB and DB2 stand for the others: the rule is the same everywhere, and ClockBesideComputedDate checks the rows. The SQL
		// isn't executed.
		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockBesideMappedDateFunctionIsLiteral(
			[IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite, TestProvName.AllYdb, ProviderName.DB2)] string context)
		{
			using var db = GetDataContext(context);

			var table = db.GetTable<Stamp>();
			var dates = db.GetTable<DateWithSeconds>();
			var rows  = db.GetTable<DateAndTime>();
			var past  = new DateTime(2000, 1, 1);

			AssertParameters(0, table.Where(t => Later(t.Time, t.Time) < DateTime.Today));
			AssertParameters(0, table.Where(t => LastDay(t.Time) < DateTime.Today));
			AssertParameters(0, table.Where(t => DateTime.Today > LastDay(t.Time)));
			AssertParameters(0, table.Where(t => LastDay(t.Time).Between(DateTime.Today, new DateTime(2100, 1, 1))));
			AssertParameters(0, table.Where(t => LastDay(t.Time).In(DateTime.Today, new DateTime(2100, 1, 1))));
			AssertParameters(0, table.Where(t => LastDay(t.Time).IsDistinctFrom(DateTime.Today)));
			AssertParameters(0, table.Where(t => LastDay(t.Time).AddDays(1) < DateTime.Today));
			AssertParameters(0, table.Where(t => Later(t.Time, DateTime.Today) > new DateTime(2000, 1, 1)));
			AssertParameters(0, table.Where(t => IsEarlier(t.Time, DateTime.Today) == 1));
			AssertParameters(0, table.Where(t => IsLess(t.Time, DateTime.Today) == 1));
			AssertParameters(0, table.GroupBy(t => t.Id).Having(g => Sql.Ext.AnyEarlier(g.Max(t => t.Time), DateTime.Today).ToValue() == 1).Select(g => g.Key));
			AssertParameters(0, table.Where(t => ClockExtensions.ServerDay.ToValue() < DateTime.Today));
			AssertParameters(0, table.Where(t => Sql.Expr<DateTime>($"LAST_DAY({t.Time})") < DateTime.Today));
			AssertParameters(0, table.Where(t => Sql.Expr<bool>($"CAST({t.Time} AS DATE) < {DateTime.Today}")));
			AssertParameters(0, dates.Select(d => new { Last = Sql.Ext.Max(d.Date).Over().ToValue() }).AsSubQuery().Where(r => r.Last < DateTime.Today));
			AssertParameters(0, table.Where(t => Sql.DateDiff(Sql.DateParts.Day, LastDay(t.Time), DateTime.Today) > 1));
			AssertParameters(0, table.Where(t => (DateTime.Today - LastDay(t.Time)).TotalDays > 1));
			AssertParameters(0, table.Select(t => Sql.DateDiff(Sql.DateParts.Day, LastDay(t.Time), DateTime.Today)));
			AssertParameters(0, table.Select(t => (DateTime.Today - LastDay(t.Time)).TotalDays));
			AssertParameters(0, table.Select(t => new { Day = LastDay(t.Time) }).AsSubQuery().Where(r => r.Day < DateTime.Today));
			AssertParameters(0, db.FromSqlScalar<DateTime>($"SELECT CURRENT_DATE AS value").Where(d => d < DateTime.Today));

			// A column's mapping declares its type, and a function without dates changes nothing.
			AssertParameters(1, table.Where(t => LastDay(t.Time) > new DateTime(2000, 1, 1) && t.Time < DateTime.Today));
			AssertParameters(1, table.Where(t => LastDay(t.Time) > new DateTime(2000, 1, 1) && Sql.DateDiff(Sql.DateParts.Day, t.Time, DateTime.Today) > 1));
			AssertParameters(1, table.Select(t => new { Day = LastDay(t.Time), Days = (DateTime.Today - t.Time).TotalDays }));
			AssertParameters(1, table.Where(t => Next(t.Id) > 1 && t.Time.AddDays(1) < DateTime.Today));
			AssertParameters(1, table.Where(t => Same(t.Time) > new DateTime(2000, 1, 1) && t.Time.AddDays(1) < DateTime.Today));
			AssertParameters(1, table.Select(t => new { Last = Sql.Ext.Max(t.Time).Over().ToValue() }).AsSubQuery().Where(r => r.Last < DateTime.Today));
			AssertParameters(1, db.Person.Where(p => Convert.ToDateTime(p.MiddleName) < DateTime.Today));

			// A variable is a parameter as before.
			AssertParameters(1, table.Where(t => LastDay(t.Time) > past));

			if (!context.IsAnyOf(TestProvName.AllYdb))
			{
				AssertParameters(0, rows.Select(t => Sql.Window.Lag(t.Time, 1, DateTime.Today, w => w.OrderBy(t.Id))));
				AssertParameters(0, rows.Where(t => rows.Max(r => r.Date) < DateTime.Today));
				AssertParameters(1, rows.Where(t => rows.Max(r => r.Time) < DateTime.Today));
			}

			// The column that a function's result is assigned to or compared with says nothing about its operands.
			AssertParameters(0, rows.Select(t => new DateAndTime { Id = t.Id, NullTime = Sql.NullIf<DateTime>(t.Date, DateTime.Today) }));
			AssertParameters(0, rows.Where(t => Sql.NullIf<DateTime>(t.Date, DateTime.Today) < t.Time));

			// A DATE inside a computed value counts too.
			AssertParameters(0, rows.Where(t => (t.Id == 1 ? t.Time : t.Date) < DateTime.Today));
			AssertParameters(0, rows.Where(t => (t.Id == 1 ? t.Time.AddDays(1) : t.Date) < DateTime.Today));
			AssertParameters(1, rows.Where(t => (t.Id == 1 ? t.Time : t.Expected) < DateTime.Today));
			AssertParameters(0, rows.Select(t => t.Time).Concat(rows.Select(t => t.Date)).Where(d => d < DateTime.Today));
			AssertParameters(1, rows.Select(t => t.Time).Concat(rows.Select(t => t.Expected)).Where(d => d < DateTime.Today));
			AssertParameters(0, rows.Select(t => t.Id == 1 ? t.Time : t.Date).AsCte().Where(d => d < DateTime.Today));
			AssertParameters(1, rows.Select(t => t.Id == 1 ? t.Time : t.Expected).AsCte().Where(d => d < DateTime.Today));

			static void AssertParameters<T>(int expected, IQueryable<T> query)
			{
				query
					.GetStatement()
					.CollectParameters()
					.Length
					.ShouldBe(expected);
			}
		}

		// SQL Server, PostgreSQL, DuckDB, SQLite, YDB (DateDiff is a subtraction there) and DB2 (each date has a function of its
		// own there) stand for the others, except ClickHouse: it keeps the literal. ClockInSelectedDateDifference checks the
		// values on every provider.
		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockInSelectedDateDifferenceIsQueryParameter(
			[IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite, TestProvName.AllYdb, ProviderName.DB2)] string context)
		{
			using var db = GetDataContext(context);

			var table  = db.GetTable<Stamp>();
			var dates  = db.GetTable<DateWithSeconds>();
			var times  = db.GetTable<OptionalStamp>();
			var stamps = db.GetTable<DateStamp>();

			AssertParameters(1, table.Select(t => (DateTime.Today - t.Time).TotalDays));
			AssertParameters(1, table.Select(t => (t.Time - DateTime.Today).TotalDays));
			AssertParameters(1, table.Select(t => t.Id == 1 ? (DateTime.Today - t.Time).TotalDays : 0));
			AssertParameters(1, table.GroupBy(t => (DateTime.Today - t.Time).TotalDays).Select(g => new { g.Key, Count = g.Count() }));
			AssertParameters(1, table.OrderBy(t => (DateTime.Today - t.Time).TotalDays));
			AssertParameters(1, table.Select(t => Sql.DateDiff(Sql.DateParts.Day, t.Time, DateTime.Today)));
			AssertParameters(1, table.Select(t => Sql.DateDiff(Sql.DateParts.Day, DateTime.Today, t.Time)));
			AssertParameters(1, table.GroupBy(t => Sql.DateDiff(Sql.DateParts.Day, t.Time, DateTime.Today)).Select(g => new { g.Key, Count = g.Count() }));
			AssertParameters(1, table.OrderBy(t => Sql.DateDiff(Sql.DateParts.Day, t.Time, DateTime.Today)));
			AssertParameters(1, table.Where(t => Sql.DateDiff(Sql.DateParts.Day, t.Time, DateTime.Today) > 1));
			AssertParameters(1, times.Select(t => (DateTime.Today - t.Time)!.Value.TotalDays));
			AssertParameters(1, times.Select(t => Sql.DateDiff(Sql.DateParts.Day, t.Time, DateTime.Today)));

			// The value beside a DATE stays a literal, and so do one that is asked for and one outside a date difference.
			AssertParameters(0, dates.Select(t => (DateTime.Today - t.Date).TotalDays));
			AssertParameters(0, dates.Select(t => Sql.DateDiff(Sql.DateParts.Day, t.Date, DateTime.Today)));
			AssertParameters(0, stamps.Select(t => (DateTime.Today - t.DbDay).TotalDays));
			AssertParameters(0, stamps.Select(t => Sql.DateDiff(Sql.DateParts.Day, t.DbDay, DateTime.Today)));
			AssertParameters(0, table.Select(t => (Sql.ToSql(DateTime.Today) - t.Time).TotalDays));
			AssertParameters(0, table.Select(t => Sql.DateDiff(Sql.DateParts.Day, t.Time, Sql.ToSql(DateTime.Today))));
			AssertParameters(0, table.Select(t => new { t.Id, Today = Sql.AsSql(DateTime.Today) }));
			AssertParameters(0, table.Select(t => Sql.AsSql(t.Id == 1 ? t.Time : DateTime.Today)));
			AssertParameters(0, table.Select(t => Sql.AsSql(Sql.NullIf<DateTime>(t.Time, DateTime.Today))));
			AssertParameters(0, table.Select(t => Sql.AsSql(Later(t.Time, DateTime.Today))));
			AssertParameters(0, table.Select(t => (Later(t.Time, DateTime.Today) - t.Time).TotalDays));

			// The text is the same on every execution.
			if (context.IsAnyOf(TestProvName.AllSqlServer, TestProvName.AllPostgreSQL))
			{
				var query = table.Select(t => new { Days = (DateTime.Now - t.Time).TotalDays, Diff = Sql.DateDiff(Sql.DateParts.Day, t.Time, DateTime.Now) });
				var text  = query.ToSqlQuery().Sql;

				Thread.Sleep(50);

				query
					.ToSqlQuery()
					.Sql
					.ShouldBe(text);
			}

			db.InlineParameters = true;

			AssertParameters(0, table.Select(t => (DateTime.Today - t.Time).TotalDays));
			AssertParameters(0, table.Select(t => Sql.DateDiff(Sql.DateParts.Day, t.Time, DateTime.Today)));

			static void AssertParameters<T>(int expected, IQueryable<T> query)
			{
				query
					.GetStatement()
					.CollectParameters()
					.Length
					.ShouldBe(expected);
			}
		}

		// The key and the filter on it are the same expression in SQL.
		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockInGroupKey([DataSources] string context)
		{
			var today = DateTime.Today;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(
			[
				new Stamp { Id = 1, Time = today.AddDays(-5) },
				new Stamp { Id = 2, Time = today.AddDays(5) },
			]);

			// Informix has no DateDiff function, and the Access engine refuses HAVING on a key computed in a subquery.
			if (!context.IsAnyOf(TestProvName.AllInformix, TestProvName.AllNativeAccess))
			{
				table
					.GroupBy(t => Sql.DateDiff(Sql.DateParts.Day, t.Time, DateTime.Today))
					.Having(g => g.Key > 1)
					.Select(g => new { g.Key, Count = g.Count() })
					.ToArray()
					.ShouldBe([new { Key = (int?)5, Count = 1 }]);
			}

			table
				.GroupBy(t => t.Time < DateTime.Today)
				.Select(g => new { g.Key, Count = g.Count() })
				.OrderBy(g => g.Count)
				.ToArray()
				.Length
				.ShouldBe(2);
			table
				.GroupBy(t => t.Time.AddDays(1) < DateTime.Today)
				.Select(g => new { g.Key, Count = g.Count() })
				.OrderBy(g => g.Count)
				.ToArray()
				.Length
				.ShouldBe(2);
		}

		// No provider translates DateTime.Today, so the client's value is sent. SQL Server, PostgreSQL, DuckDB, SQLite and YDB
		// (DateDiff is a subtraction there) stand for the others, except ClickHouse: it keeps the literal.
		// ClockInFilterFunction checks the rows on every provider.
		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void ClockInFilterFunctionIsQueryParameter(
			[IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);

			var table = db.GetTable<Stamp>();
			var dates = db.GetTable<DateWithSeconds>();
			var times = db.GetTable<OptionalStamp>();
			var pairs = dates.SelectMany(d => table, (d, t) => new { d, t });
			var far   = new DateTime(2100, 1, 1);

			AssertParameters(1, table.Where(t => t.Time.Between(DateTime.Today, new DateTime(2100, 1, 1))));
			AssertParameters(2, table.Where(t => t.Time.Between(DateTime.Today, far)));
			AssertParameters(1, table.Where(t => t.Time.AddDays(1).Between(DateTime.Today, new DateTime(2100, 1, 1))));
			AssertParameters(1, table.Where(t => t.Time.AddDays(1).In(DateTime.Today, new DateTime(2100, 1, 1))));
			AssertParameters(1, table.Where(t => t.Time.AddDays(1).NotIn(DateTime.Today, new DateTime(2100, 1, 1))));

			// Equal clocks are one parameter, in a comparison, an IN list and a function.
			AssertParameters(1, table.Where(t => t.Time.AddDays(1) < DateTime.Today && t.Time.AddDays(1).NotIn(DateTime.Today, new DateTime(2100, 1, 1))));
			AssertParameters(1, table.Where(t => Sql.DateDiff(Sql.DateParts.Day, t.Time, DateTime.Today) > 1 && t.Time.AddDays(1).NotIn(DateTime.Today, new DateTime(2100, 1, 1))));

			AssertParameters(1, table.Where(t => Sql.DateDiff(Sql.DateParts.Day, t.Time, DateTime.Today) > 1));
			AssertParameters(1, table.Where(t => (DateTime.Today - t.Time).TotalDays > 1));
			AssertParameters(1, times.Where(t => (t.Time ?? DateTime.Today) > new DateTime(2000, 1, 1)));
			AssertParameters(1, times.Where(t => t.Time.IsDistinctFrom(DateTime.Today)));
			AssertParameters(1, table.Where(t => t.Time.AddDays(1).IsNotDistinctFrom(DateTime.Today)));

			// The value beside a DATE stays a literal, and so does one that is asked for.
			AssertParameters(0, dates.Where(t => t.Date.Between(DateTime.Today, new DateTime(2100, 1, 1))));
			AssertParameters(0, db.GetTable<DateStamp>().Where(t => t.DbDay.Between(DateTime.Today, new DateTime(2100, 1, 1))));
			AssertParameters(0, dates.Where(t => t.Date.AddDays(1).In(DateTime.Today, new DateTime(2100, 1, 1))));
			AssertParameters(0, dates.Where(t => Sql.DateDiff(Sql.DateParts.Day, t.Date, DateTime.Today) > 1));
			AssertParameters(0, pairs.Where(r => r.d.Date.AddDays(1).Between(r.t.Time.AddDays(1), DateTime.Today)));
			AssertParameters(0, table.Where(t => Sql.DateDiff(Sql.DateParts.Day, t.Time, Sql.ToSql(DateTime.Today)) > 1));
			AssertParameters(0, table.Where(t => t.Time.AddDays(1).Between(Sql.Constant(DateTime.Today), new DateTime(2100, 1, 1))));
			AssertParameters(0, table.Where(t => t.Time.AddDays(1).Between(Sql.ToSql(DateTime.Today), new DateTime(2100, 1, 1))));

			// So does one in a conditional, unless it is compared with a DateTime there.
			AssertParameters(0, table.Where(t => (t.Id == 1 ? t.Time : DateTime.Today) > new DateTime(2000, 1, 1)));
			AssertParameters(0, table.Where(t => (t.Id == 1 ? DateTime.Today : DateTime.Today.AddDays(1)) > t.Time.AddDays(1)));
			AssertParameters(0, pairs.Where(r => (r.t.Id == 1 ? r.d.Date : DateTime.Today) > r.t.Time));
			AssertParameters(0, times.Where(t => t.Time.GetValueOrDefault(DateTime.Today) > new DateTime(2000, 1, 1)));
			AssertParameters(1, table.Where(t => (t.Id == 1 ? 1 : t.Time < DateTime.Today ? 2 : 3) == 2));
			AssertParameters(1, table.Where(t => (t.Id == 1 ? 1 : t.Time.Between(DateTime.Today, new DateTime(2100, 1, 1)) ? 2 : 3) == 2));
			AssertParameters(2, pairs.Where(r => r.t.Time < DateTime.Today && (r.t.Id == 1 ? r.d.Date : Sql.Parameter(DateTime.Today)) > r.t.Time));

			// A literal stays one when an equal clock before it is a parameter.
			AssertParameterAndLiteral(pairs.Where(r => r.t.Time < DateTime.Today && (r.t.Id == 1 ? r.d.Date : DateTime.Today) > r.t.Time));
			AssertParameterAndLiteral(pairs.Where(r => r.t.Time < DateTime.Today.AddHours(1) && (r.t.Id == 1 ? r.d.Date : DateTime.Today.AddHours(1)) > r.t.Time));
			AssertParameterAndLiteral(table.Where(t => t.Time.AddDays(1) < DateTime.Today && Sql.DateDiff(Sql.DateParts.Day, t.Time, Sql.ToSql(DateTime.Today)) > 1));
			AssertParameterAndLiteral(table.Where(t => t.Time.AddDays(1) < DateTime.Today && t.Time.AddDays(2) < Sql.ToSql(DateTime.Today)));
			AssertParameterAndLiteral(table.Where(t => t.Time.AddDays(1) < DateTime.Today && table.Where(o => o.Time.AddDays(2) < DateTime.Today).InlineParameters().Any()));
			AssertParameterAndLiteral(table.Where(t => t.Time < DateTime.Today && table.Where(o => o.Time < DateTime.Today).InlineParameters().Any()));

			// On PostgreSQL, DuckDB and YDB the added interval leaves the Time column's type, and that column decides.
			AssertParameters(
				context.IsAnyOf(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllYdb) ? 1 : 0,
				pairs.Where(r => r.t.Time.AddDays(1).Between(r.d.Date.AddDays(1), DateTime.Today)));

			// The text is the same on every execution.
			if (context.IsAnyOf(TestProvName.AllSqlServer, TestProvName.AllPostgreSQL))
			{
				var query = table.Where(t => (DateTime.Now - t.Time).TotalDays > 1
					&& Sql.DateDiff(Sql.DateParts.Day, t.Time, DateTime.Now) > 1
					&& t.Time.Between(new DateTime(2000, 1, 1), DateTime.Now));
				var text  = query.ToSqlQuery().Sql;

				Thread.Sleep(50);

				query
					.ToSqlQuery()
					.Sql
					.ShouldBe(text);
			}

			db.InlineParameters = true;

			AssertParameters(0, table.Where(t => t.Time.AddDays(1).Between(DateTime.Today, far)));

			static void AssertParameterAndLiteral<T>(IQueryable<T> query)
			{
				AssertParameters(1, query);

				query
					.ToSqlQuery()
					.Sql
					.ShouldMatch($"{DatePattern(DateTime.Today)}|{DatePattern(DateTime.Today.ToUniversalTime())}");
			}

			// YDB writes a literal as UTC.
			static string DatePattern(DateTime date) => date.ToString("yyyy-MM-dd|yyyy, M, d", CultureInfo.InvariantCulture);

			static void AssertParameters<T>(int expected, IQueryable<T> query)
			{
				query
					.GetStatement()
					.CollectParameters()
					.Length
					.ShouldBe(expected);
			}
		}

		sealed class DateWithSeconds
		{
			[Column(DataType = DataType.Date)] public DateTime Date    { get; set; }
			[Column]                           public int      Seconds { get; set; }
		}

		// The value is compared with one computed from a DATE column, so it must keep its time part.
		[Test]
		[NoBaselines("Client-side date in the SQL")]
		public void UtcNowBesideComputedDate([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			var now  = DateTime.UtcNow;
			var date = now.Date.AddDays(-1);

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([new DateWithSeconds { Date = date, Seconds = (int)(now - date).TotalSeconds - 1 }]);

			table
				.Count(t => t.Date.AddSeconds(t.Seconds) < DateTime.UtcNow)
				.ShouldBe(1);
		}

		[Test]
		public void NullabilityCheck([DataSources(false)] string context)
		{
			using var db = (TestDataConnection)GetDataContext(context);
#pragma warning disable CS8073 // The result of the expression is always the same since a value of this type is never equal to 'null'
				var q =
					from p in db.Person
					where p.ID == 1 &&
					      (
						      DateTime.Now != null  &&
							  DateTime.UtcNow != null &&
							  DateTimeOffset.Now != null &&
							  DateTimeOffset.UtcNow != null &&
							  Sql.CurrentTimestamp != null &&
							  Sql.CurrentTimestampUtc != null &&
							  Sql.CurrentTzTimestamp != null
					      )
					select p;
#pragma warning restore CS8073 // The result of the expression is always the same since a value of this type is never equal to 'null'

				var result = q.ToList();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(result, Has.Count.EqualTo(1));
					Assert.That(db.LastQuery, Does.Not.Contain("NULL"));
				}
			}

		[Test]
		public void Parse1([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from d in from t in Types select DateTime.Parse(Sql.ConvertTo<string>.From(t.DateTimeValue)) where d.Day > 0 select d.Date,
					from d in from t in db.Types select DateTime.Parse(Sql.ConvertTo<string>.From(t.DateTimeValue)) where d.Day > 0 select d.Date);
		}

		[Test]
		public void Parse2([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from d in from t in Types select DateTime.Parse(t.DateTimeValue.Year + "-02-24 00:00:00") where d.Day > 0 select d,
					from d in from t in db.Types select Sql.AsSql(DateTime.Parse(t.DateTimeValue.Year + "-02-24 00:00:00")) where d.Day > 0 select d);
		}

		[ActiveIssue(6071, Configuration = TestProvName.AllSQLite, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[2001-01-11T00:00:00.0000000{1}but was",
			Details = "a cast of a cast to text back to Date renders bare and SQLite applies NUMERIC affinity; measured on SQLite.Classic and SQLite.MS.")]
		[ActiveIssue(6071, Configuration = TestProvName.AllYdb, ErrorTypeName = "Ydb.Sdk.Ado.YdbException", ErrorMessage = "Failed to unwrap empty optional",
			Details = "the text to date conversion yields no value, so the select fails to unwrap it; measured on YDB.")]
		[ActiveIssue(6071, Configuration = TestProvName.AllInformix, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "A field in a datetime or interval value is incorrect",
			Details = "the text to date conversion fails on Informix with a datetime field error; measured on CI: Informix.DB2.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6071")]
		// SQLite, Informix and YDB: the cast from text back to a date is wrong or yields no value; DuckDB is the control
		public void DateConvertedThroughTextKeepsValue([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllInformix, TestProvName.AllYdb, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			// the outer type differs from the source type, so the text round trip is not folded away
			var query =
				from t in db.Types
				orderby t.ID
				select Sql.Convert(Sql.Types.Date, Sql.Convert(Sql.Types.VarChar(10), t.DateTimeValue));

			var expected = Types
				.OrderBy(t => t.ID)
				.Select(t => t.DateTimeValue.Date)
				.ToArray();

			var result = query.ToArray();

			result.ShouldBe(expected);
		}

		[Table]
		sealed class TextRoundTripDateTimeRow
		{
			[PrimaryKey]                           public int      Id    { get; set; }
			[Column(DataType = DataType.DateTime)] public DateTime Value { get; set; }
		}

		[ActiveIssue(6071, Configuration = TestProvName.AllInformix, Platforms = TestPlatform.Linux, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "A field in a datetime or interval value is incorrect",
			Details = "The text to date-time conversion fails with a datetime field error; measured on CI: Informix.DB2 on Linux, where the client reports the server text")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6071")]
		// Informix: a cast of text to DateTime2 takes the '%Y-%m-%d %H:%M:%S' To_Date branch, which cannot read the fraction its own To_Char writes; DuckDB is the control
		public void DateTimeConvertedThroughTextKeepsValue([IncludeDataSources(true, TestProvName.AllInformix, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(new[]
			{
				new TextRoundTripDateTimeRow { Id = 1, Value = new DateTime(2001, 1, 11, 13, 14, 15) },
				new TextRoundTripDateTimeRow { Id = 2, Value = new DateTime(2020, 12, 31, 23, 59, 58) },
			});

			// the outer type (DateTime2) differs from the column's DateTime, so the text round trip is not folded away
			var query =
				from t in tb
				orderby t.Id
				select Sql.Convert(Sql.Types.DateTime2, Sql.Convert(Sql.Types.VarChar(30), t.Value));

			var result = query.ToArray();

			result.ShouldBe(
			[
				new DateTime(2001, 1, 11, 13, 14, 15),
				new DateTime(2020, 12, 31, 23, 59, 58),
			]);
		}

		#region DatePart

		[Test]
		public void DatePartYear([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DatePart(Sql.DateParts.Year, t.DateTimeValue),
					from t in db.Types select Sql.AsSql(Sql.DatePart(Sql.DateParts.Year, t.DateTimeValue)));
		}

		[Test]
		public void DatePartQuarter([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DatePart(Sql.DateParts.Quarter, t.DateTimeValue),
					from t in db.Types select Sql.AsSql(Sql.DatePart(Sql.DateParts.Quarter, t.DateTimeValue)));
		}

		[Test]
		public void DatePartMonth([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DatePart(Sql.DateParts.Month, t.DateTimeValue),
					from t in db.Types select Sql.AsSql(Sql.DatePart(Sql.DateParts.Month, t.DateTimeValue)));
		}

		[Test]
		public void DatePartDayOfYear([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DatePart(Sql.DateParts.DayOfYear, t.DateTimeValue),
					from t in db.Types select Sql.AsSql(Sql.DatePart(Sql.DateParts.DayOfYear, t.DateTimeValue)));
		}

		[Test]
		public void DatePartDay([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DatePart(Sql.DateParts.Day, t.DateTimeValue),
					from t in db.Types select Sql.AsSql(Sql.DatePart(Sql.DateParts.Day, t.DateTimeValue)));
		}

		[Test]
		public void DatePartWeek([DataSources] string context)
		{
			using var db = GetDataContext(context);
				(from t in db.Types select Sql.AsSql(Sql.DatePart(Sql.DateParts.Week, t.DateTimeValue))).ToList();
		}

		[Test]
		public void DatePartWeekNumberingType([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);
				var dates = new[]
				{
					new DateTime(2018, 12, 28),
					new DateTime(2018, 12, 29),
					new DateTime(2018, 12, 30),
					new DateTime(2018, 12, 31),
					new DateTime(2019, 1, 1),
					new DateTime(2019, 1, 2),
					new DateTime(2019, 1, 3),
					new DateTime(2019, 1, 4),
					new DateTime(2019, 1, 5),
					new DateTime(2019, 1, 6),
					new DateTime(2019, 1, 7),
					new DateTime(2019, 1, 8)
				};

				// actually 53 should be 1st week of 2019, but..
				var isoWeeks                     = new[] { 52, 52, 52, 53, 1, 1, 1, 1, 1, 1, 2, 2 };
				var sqliteParodyNumbering        = new[] { 52, 52, 52, 53, 0, 0, 0, 0, 0, 0, 1, 1 };
				var isoProperWeeks               = new[] { 52, 52, 52,  1, 1, 1, 1, 1, 1, 1, 2, 2 };
				var usWeeks                      = new[] { 52, 52, 53, 53, 1, 1, 1, 1, 1, 2, 2, 2 };
				var usWeeksZeroBased             = new[] { 51, 51, 52, 52, 0, 0, 0, 0, 0, 1, 1, 1 };
				var muslimWeeks                  = new[] { 52, 53, 53, 53, 1, 1, 1, 1, 2, 2, 2, 2 };
				var primitive                    = new[] { 52, 52, 52, 53, 1, 1, 1, 1, 1, 1, 1, 2 };
				var usWeeksZeroBased_byDayOfYear = new[] { 51, 51, 52, 52, 0, 0, 0, 0, 0, 0, 1, 1 };

				var results = dates
					.Select(date => db.Select(() => Sql.AsSql(Sql.DatePart(Sql.DateParts.Week, Sql.ToSql(date)))))
					.AsEnumerable()
					.Select(_ => _!.Value)
					.ToArray();

				if (isoWeeks.SequenceEqual(results))
				{
					Assert.Pass($"Context {db.DataProvider.Name} uses ISO week numbering schema");
				}
				else if (isoProperWeeks.SequenceEqual(results))
				{
					Assert.Pass($"Context {db.DataProvider.Name} uses PROPER ISO week numbering schema");
				}
				else if (usWeeks.SequenceEqual(results))
				{
					Assert.Pass($"Context {db.DataProvider.Name} uses US week numbering schema");
				}
				else if (muslimWeeks.SequenceEqual(results))
				{
					Assert.Pass($"Context {db.DataProvider.Name} uses Islamic week numbering schema");
				}
				else if (primitive.SequenceEqual(results))
				{
					Assert.Pass($"Context {db.DataProvider.Name} uses PRIMITIVE week numbering schema");
				}
				else if (sqliteParodyNumbering.SequenceEqual(results))
				{
					Assert.Pass($"Context {db.DataProvider.Name} uses SQLite inhuman numbering logic");
				}
				else if (usWeeksZeroBased.SequenceEqual(results))
				{
					Assert.Pass($"Context {db.DataProvider.Name} uses US 0-based week numbering schema");
				}
				else if (usWeeksZeroBased_byDayOfYear.SequenceEqual(results))
				{
					Assert.Pass($"Context {db.DataProvider.Name} uses US 0-based week numbering schema by day of year divided by 7");
				}
				else
				{
					Assert.Fail($"Context {db.DataProvider.Name} uses unknown week numbering schema");
				}
			}

		[Test]
		public void DatePartWeekNumberingTypeCSharp()
		{
			var dates = new[]
			{
					new DateTime(2018, 12, 28),
					new DateTime(2018, 12, 29),
					new DateTime(2018, 12, 30),
					new DateTime(2018, 12, 31),
					new DateTime(2019, 1, 1),
					new DateTime(2019, 1, 2),
					new DateTime(2019, 1, 3),
					new DateTime(2019, 1, 4),
					new DateTime(2019, 1, 5),
					new DateTime(2019, 1, 6),
					new DateTime(2019, 1, 7),
					new DateTime(2019, 1, 8)
				};

				// actually 53 should be 1st week of 2019, but..
				var isoWeeks              = new[] { 52, 52, 52, 53, 1, 1, 1, 1, 1, 1, 2, 2 };
				var sqliteParodyNumbering = new[] { 52, 52, 52, 53, 0, 0, 0, 0, 0, 0, 1, 1 };
				var isoProperWeeks        = new[] { 52, 52, 52,  1, 1, 1, 1, 1, 1, 1, 2, 2 };
				var usWeeks               = new[] { 52, 52, 53, 53, 1, 1, 1, 1, 1, 2, 2, 2 };
				var usWeeksZeroBased      = new[] { 51, 51, 52, 52, 0, 0, 0, 0, 0, 1, 1, 1 };
				var muslimWeeks           = new[] { 52, 53, 53, 53, 1, 1, 1, 1, 2, 2, 2, 2 };
				var primitive             = new[] { 52, 52, 52, 53, 1, 1, 1, 1, 1, 1, 1, 2 };

			var results = dates.Select(date => Sql.DatePart(Sql.DateParts.Week, date)!.Value).ToArray();

			if (isoWeeks.SequenceEqual(results))
			{
				Assert.Pass("Sql.DatePart C# implementation uses ISO week numbering schema");
			}
			else if (isoProperWeeks.SequenceEqual(results))
			{
				Assert.Pass("Sql.DatePart C# implementation uses PROPER ISO week numbering schema");
			}
			else if (usWeeks.SequenceEqual(results))
			{
				Assert.Pass("Sql.DatePart C# implementation uses US week numbering schema");
			}
			else if (muslimWeeks.SequenceEqual(results))
			{
				Assert.Pass("Sql.DatePart C# implementation uses Islamic week numbering schema");
			}
			else if (primitive.SequenceEqual(results))
			{
				Assert.Pass("Sql.DatePart C# implementation uses PRIMITIVE week numbering schema");
			}
			else if (sqliteParodyNumbering.SequenceEqual(results))
			{
				Assert.Pass("Sql.DatePart C# implementation uses SQLite inhuman numbering logic");
			}
			else if (usWeeksZeroBased.SequenceEqual(results))
			{
				Assert.Pass("Sql.DatePart C# implementation uses US 0-based week numbering schema");
			}
			else
			{
				Assert.Fail("Sql.DatePart C# implementation uses unknown week numbering schema");
			}
		}

		[Test]
		public void DatePartWeekDay([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DatePart(Sql.DateParts.WeekDay, t.DateTimeValue),
					from t in db.Types select Sql.AsSql(Sql.DatePart(Sql.DateParts.WeekDay, t.DateTimeValue)));
		}

		[Test]
		public void DatePartHour([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DatePart(Sql.DateParts.Hour, t.DateTimeValue),
					from t in db.Types select Sql.AsSql(Sql.DatePart(Sql.DateParts.Hour, t.DateTimeValue)));
		}

		[Test]
		public void DatePartMinute([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DatePart(Sql.DateParts.Minute, t.DateTimeValue),
					from t in db.Types select Sql.AsSql(Sql.DatePart(Sql.DateParts.Minute, t.DateTimeValue)));
		}

		[Test]
		public void DatePartSecond([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DatePart(Sql.DateParts.Second, t.DateTimeValue),
					from t in db.Types select Sql.AsSql(Sql.DatePart(Sql.DateParts.Second, t.DateTimeValue)));
		}

		[Test]
		public void DatePartMillisecond([DataSources(TestProvName.AllInformix, TestProvName.AllNativeAccess, TestProvName.AllSapHana, TestProvName.AllMySql)] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DatePart(Sql.DateParts.Millisecond, t.DateTimeValue),
					from t in db.Types select Sql.AsSql(Sql.DatePart(Sql.DateParts.Millisecond, t.DateTimeValue)));
		}

		[Test]
		public void DatepartDynamic(
			[DataSources(TestProvName.AllInformix)] string context,
			[Values(
				Sql.DateParts.Day,
				Sql.DateParts.Hour,
				Sql.DateParts.Minute,
				Sql.DateParts.Month,
				Sql.DateParts.Year,
				Sql.DateParts.Second
				)] Sql.DateParts datepart)
		{
			using var db = GetDataContext(context);
				var expected =
					from t in Types select Sql.DatePart(datepart, t.DateTimeValue);
				var result =
					from t in db.Types select Sql.AsSql(Sql.DatePart(datepart, t.DateTimeValue));

				AreEqual(expected, result);
			}

		[Test]
		public void Year([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select t.DateTimeValue.Year,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.Year));
		}

		[Test]
		public void Month([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select t.DateTimeValue.Month,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.Month));
		}

		[Test]
		public void DayOfYear([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select t.DateTimeValue.DayOfYear,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.DayOfYear));
		}

		[Test]
		public void Day([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select t.DateTimeValue.Day,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.Day));
		}

		[Test]
		public void DayOfWeek([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select t.DateTimeValue.DayOfWeek,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.DayOfWeek));
		}

		[Test]
		public void Hour([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select t.DateTimeValue.Hour,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.Hour));
		}

		[Test]
		public void Minute([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select t.DateTimeValue.Minute,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.Minute));
		}

		[Test]
		public void Second([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select t.DateTimeValue.Second,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.Second));
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), [TestProvName.AllInformix, TestProvName.AllNativeAccess], ErrorMessage = "The LINQ expression 't.DateTimeValue.Millisecond' could not be converted to SQL.")]
		public void Millisecond([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select t.DateTimeValue.Millisecond,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.Millisecond));
		}

		[Test]
		public void Date([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.AsSql(t.DateTimeValue.Date),
					from t in db.Types select Sql.AsSql(t.DateTimeValue.Date));
		}

		static TimeSpan TruncMilliseconds(TimeSpan ts)
		{
			return new TimeSpan(ts.Hours, ts.Minutes, ts.Seconds);
		}

		static TimeSpan RoundMilliseconds(TimeSpan ts)
		{
			return new TimeSpan(ts.Hours, ts.Minutes, ts.Seconds + (ts.Milliseconds >= 500 ? 1 : 0));
		}

		[Test]
		[ThrowsCannotBeConverted(TestProvName.AllSqlServer2005)]
		public void TimeOfDay1([DataSources(TestProvName.AllMySqlServer)] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select TruncMilliseconds(Sql.AsSql(t.DateTimeValue.TimeOfDay)),
					from t in db.Types select TruncMilliseconds(Sql.AsSql(t.DateTimeValue.TimeOfDay)));
		}

		[Test]
		public void TimeOfDay2([IncludeDataSources(TestProvName.AllMySqlServer, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select RoundMilliseconds(Sql.AsSql(t.DateTimeValue.TimeOfDay)),
					from t in db.Types select RoundMilliseconds(Sql.AsSql(t.DateTimeValue.TimeOfDay)));
		}

#if SUPPORTS_DATEONLY
		sealed class DoorOpening
		{
			[PrimaryKey] public int Id { get; set; }

			public TimeOnly OpensAt { get; set; }
		}

		// SQLite Classic is out: the driver cannot bind a TimeOnly parameter at all.
		[ActiveIssue(6410, Configuration = ProviderName.SQLiteMS, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1, 2]{1}but was",
			Details = "CAST(x AS Time) comparison keeps only the leading hour under NUMERIC affinity; measured on SQLite.MS.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6410")]
		// SQLite.MS: CAST(x AS Time) has NUMERIC affinity and keeps only the leading hour; Classic cannot bind TimeOnly, DuckDB is the control
		public void TimeOnlyComparisonUsesFullTime([IncludeDataSources(true, ProviderName.SQLiteMS, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(new[]
			{
				new DoorOpening { Id = 1, OpensAt = new TimeOnly(8, 30, 0) },
				new DoorOpening { Id = 2, OpensAt = new TimeOnly(9, 0, 0) },
				new DoorOpening { Id = 3, OpensAt = new TimeOnly(9, 45, 0) },
			});

			var now = new TimeOnly(9, 0, 0);

			var lessOrEqual =
				from d in tb
				where d.OpensAt <= now
				orderby d.Id
				select d.Id;

			var equal =
				from d in tb
				where d.OpensAt == now
				orderby d.Id
				select d.Id;

			var greater =
				from d in tb
				where d.OpensAt > now
				orderby d.Id
				select d.Id;

			var notEqual =
				from d in tb
				where d.OpensAt != now
				orderby d.Id
				select d.Id;

			var lessOrEqualResult = lessOrEqual.ToArray();
			var equalResult       = equal.ToArray();
			var greaterResult     = greater.ToArray();
			var notEqualResult    = notEqual.ToArray();

			lessOrEqualResult.ShouldBe(new[] { 1, 2 });
			equalResult.ShouldBe(new[] { 2 });
			greaterResult.ShouldBe(new[] { 3 });
			notEqualResult.ShouldBe(new[] { 1, 3 });
		}
#endif

		/// <summary>
		/// The time of day is the reading's time alone, with no days. SQL Server 2005 has no <c>time</c> type and
		/// answers it in .NET, which a projection allows.
		/// </summary>
		[Test]
		[ActiveIssue(6493, Configuration = ProviderName.SqlCe, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}10:00:00{1}but was")]
		public void TimeOfDayOfAColumn([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = SeedCoarse(db);

			var timeOfDay = t
				.Select(r => r.Value.TimeOfDay)
				.Single();

			timeOfDay.ShouldBe(CoarseValue.TimeOfDay);
		}

		#endregion

		#region DateAdd

		[Test]
		public void DateAddYear([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DateAdd(Sql.DateParts.Year, 11, t.DateTimeValue)!.Value.Date,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Year, 11, t.DateTimeValue))!.Value.Date);
		}

		[Test]
		public void DateAddQuarter([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DateAdd(Sql.DateParts.Quarter, -1, t.DateTimeValue)!.Value.Date,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Quarter, -1, t.DateTimeValue))!.Value.Date);
		}

		[Test]
		public void DateAddMonth([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DateAdd(Sql.DateParts.Month, 2, t.DateTimeValue)!.Value.Date,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Month, 2, t.DateTimeValue))!.Value.Date);
		}

		[Test]
		public void DateAddDay([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DateAdd(Sql.DateParts.Day, 5, t.DateTimeValue)!.Value.Date,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Day, 5, t.DateTimeValue))!.Value.Date);
		}

		[Test]
		public void DateAddWeek([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DateAdd(Sql.DateParts.Week, -1, t.DateTimeValue)!.Value.Date,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Week, -1, t.DateTimeValue))!.Value.Date);
		}

		[Test]
		public void DateAddHour([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DateAdd(Sql.DateParts.Hour, 1, t.DateTimeValue)!.Value.Hour,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Hour, 1, t.DateTimeValue)!.Value.Hour));
		}

		[Test]
		public void DateAddMinute([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DateAdd(Sql.DateParts.Minute, 5, t.DateTimeValue)!.Value.Minute,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Minute, 5, t.DateTimeValue))!.Value.Minute);
		}

		[Test]
		public void DateAddSecond([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DateAdd(Sql.DateParts.Second, 41, t.DateTimeValue)!.Value.Second,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Second, 41, t.DateTimeValue))!.Value.Second);
		}

		[Test]
		public void DateAddMillisecond([DataSources(TestProvName.AllInformix, TestProvName.AllNativeAccess, TestProvName.AllSapHana, TestProvName.AllMySql)] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
					from t in db.Types select Sql.DateAdd(Sql.DateParts.Millisecond, 226, t.DateTimeValue),
						from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Millisecond, 226, t.DateTimeValue)),
						new CustomNullableDateTimeComparer());
		}

		/// <summary>
		/// The date shapes the millisecond functions have to answer over besides the one
		/// <see cref="Model.LinqDataTypes"/> declares.
		/// </summary>
		/// <remarks>
		/// On ClickHouse, <c>toUnixTimestamp64Milli</c> and <c>toUnixTimestamp64Nano</c> take a <c>DateTime64</c> and
		/// refuse a whole-second <c>DateTime</c> and a <c>Date32</c> by name; <see cref="Model.LinqDataTypes"/>, which
		/// the tests above run over, declares <c>DateTime64(3)</c> and so meets neither refusal.
		/// </remarks>
		[Table]
		sealed class CoarseDateShapesRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.DateTime)] public DateTime Value { get; set; }

			[Column(DataType = DataType.Date)]
			[Column(Configuration = ProviderName.ClickHouse, DataType = DataType.Date32)]
			public DateTime Day { get; set; }

			// The only one of the three that reaches back before 1970 on ClickHouse, which rejects DateTime2 and
			// falls back to its DateTime64(7) default.
			[Column(DataType = DataType.DateTime2, Precision = 3)]
			[Column(Configuration = ProviderName.ClickHouse)]
			public DateTime Wide { get; set; }
		}

		// June, because a whole-second column carries a wall-clock reading the server resolves in its own zone and
		// no daylight-saving transition falls inside this month in either hemisphere.
		static readonly DateTime CoarseValue = new(2026, 6, 1, 10, 0, 0);

		static TempTable<CoarseDateShapesRow> SeedCoarse(IDataContext db, DateTime? wide = null)
		{
			var t = db.CreateLocalTable<CoarseDateShapesRow>();

			try
			{
				db.Insert(new CoarseDateShapesRow
				{
					Id    = 1,
					Value = CoarseValue,
					Day   = CoarseValue.Date,
					Wide  = wide ?? CoarseValue,
				});
			}
			catch
			{
				t.Dispose();
				throw;
			}

			return t;
		}

		[Test]
		[ActiveIssue(5965, Configurations = [TestProvName.AllOracle, TestProvName.AllYdb], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}2026-06-01T10:00:00.2260000{1}but was")]
		public void DateAddMillisecondOverASecondPrecisionColumn([DataSources(TestProvName.AllInformix, TestProvName.AllNativeAccess, TestProvName.AllSapHana, TestProvName.AllMySql)] string context)
		{
			var value = CoarseValue;

			using var db = GetDataContext(context);
			using var t  = SeedCoarse(db);

			var function = t
				.Select(r => Sql.AsSql(Sql.DateAdd(Sql.DateParts.Millisecond, 226, r.Value)))
				.Single();

			function.ShouldBe(value.AddMilliseconds(226), new CustomNullableDateTimeComparer());

			var member = t
				.Select(r => Sql.AsSql(r.Value.AddMilliseconds(226)))
				.Single();

			member.ShouldBe(value.AddMilliseconds(226), new CustomDateTimeComparer());
		}

		/// <summary>
		/// The same two calls over a column stored as a date, which the functions refuse separately from a
		/// whole-second timestamp.
		/// </summary>
		[Test]
		[ActiveIssue(5965, Configuration = TestProvName.AllSqlServer2008Plus, ErrorMessage = "is not supported by date function dateadd for data type date")]
		[ActiveIssue(5965, Configurations = [TestProvName.AllFirebird, TestProvName.AllOracle, TestProvName.AllSybase, TestProvName.AllYdb], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}2026-06-01T00:00:00.2260000{1}but was")]
		[ActiveIssue(5965, Configuration = TestProvName.AllDB2, ErrorMessage = "SQL0182N")]
		public void DateAddMillisecondOverADateColumn([DataSources(TestProvName.AllInformix, TestProvName.AllNativeAccess, TestProvName.AllSapHana, TestProvName.AllMySql)] string context)
		{
			var day = CoarseValue.Date;

			using var db = GetDataContext(context);
			using var t  = SeedCoarse(db);

			var function = t
				.Select(r => Sql.AsSql(Sql.DateAdd(Sql.DateParts.Millisecond, 226, r.Day)))
				.Single();

			function.ShouldBe(day.AddMilliseconds(226), new CustomNullableDateTimeComparer());

			var member = t
				.Select(r => Sql.AsSql(r.Day.AddMilliseconds(226)))
				.Single();

			member.ShouldBe(day.AddMilliseconds(226), new CustomDateTimeComparer());
		}

		[Test]
		[ActiveIssue(5965, Configuration = TestProvName.AllSqlServer2008Plus, ErrorMessage = "is not supported by date function datepart for data type date")]
		[ActiveIssue(5965, Configuration = TestProvName.AllFirebird, ErrorMessage = "Specified EXTRACT part does not exist in input datatype")]
		[ActiveIssue(5965, Configuration = TestProvName.AllOracle, ErrorMessage = "ORA-01821")]
		public void DatePartMillisecondOverADateColumn([DataSources(TestProvName.AllInformix, TestProvName.AllNativeAccess, TestProvName.AllSapHana, TestProvName.AllMySql)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = SeedCoarse(db);

			var function = t
				.Select(r => Sql.AsSql(Sql.DatePart(Sql.DateParts.Millisecond, r.Day)))
				.Single();

			function.ShouldBe(0);

			var member = t
				.Select(r => Sql.AsSql(r.Day.Millisecond))
				.Single();

			member.ShouldBe(0);
		}

		/// <summary>
		/// The millisecond of a timestamp before 1970.
		/// </summary>
		/// <remarks>
		/// The part is taken from the epoch, which is negative there, and a truncating <c>%</c> carries the sign
		/// into the answer. Asked over the wide column because it is the only one of the three that can hold such a
		/// date - a ClickHouse <c>DateTime</c> starts at 1970. YDB is left out because its <c>Timestamp</c> starts there
		/// too and the driver overflows on insert.
		/// </remarks>
		[Test]
		[ActiveIssue(5965, Configuration = TestProvName.AllOracle, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}500{1}but was")]
		public void DatePartMillisecondBeforeTheEpoch([DataSources(TestProvName.AllInformix, TestProvName.AllNativeAccess, TestProvName.AllSapHana, TestProvName.AllMySql, TestProvName.AllYdb)] string context)
		{
			var wide = new DateTime(1969, 1, 1, 0, 0, 0, 500);

			using var db = GetDataContext(context);
			using var t  = SeedCoarse(db, wide);

			var function = t
				.Select(r => Sql.AsSql(Sql.DatePart(Sql.DateParts.Millisecond, r.Wide)))
				.Single();

			function.ShouldBe(wide.Millisecond);

			var member = t
				.Select(r => Sql.AsSql(r.Wide.Millisecond))
				.Single();

			member.ShouldBe(wide.Millisecond);
		}

		/// <summary>
		/// The millisecond part of a column that cannot hold one.
		/// </summary>
		/// <remarks>
		/// The asserted value carries nothing - a whole-second column has no fractional part, so every wrong
		/// coercion answers zero as well. What this pins is that the query runs: without one, the server refuses
		/// <c>toUnixTimestamp64Milli</c> the same way it refuses its nanosecond sibling.
		/// </remarks>
		[Test]
		[ActiveIssue(5965, Configuration = TestProvName.AllOracle, ErrorMessage = "ORA-01821")]
		public void DatePartMillisecondOverASecondPrecisionColumn([DataSources(TestProvName.AllInformix, TestProvName.AllNativeAccess, TestProvName.AllSapHana, TestProvName.AllMySql)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = SeedCoarse(db);

			var function = t
				.Select(r => Sql.AsSql(Sql.DatePart(Sql.DateParts.Millisecond, r.Value)))
				.Single();

			function.ShouldBe(0);

			var member = t
				.Select(r => Sql.AsSql(r.Value.Millisecond))
				.Single();

			member.ShouldBe(0);
		}

		/// <summary>
		/// An explicit conversion applied to the result of a millisecond <c>DateAdd</c> is carried out.
		/// </summary>
		/// <remarks>
		/// The addition goes through the nanosecond epoch, so the whole-second operand is coerced inside the
		/// conversion; the conversion itself must still be emitted, or the milliseconds asked to be dropped survive.
		/// </remarks>
		[Test]
		public void ConvertedDateAddMillisecondHonoursTheRequestedType([IncludeDataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = SeedCoarse(db);

			var converted = t
				.Select(r => Sql.AsSql(Sql.Convert(Sql.Types.DateTime, r.Value.AddMilliseconds(226))))
				.Single();

			converted.ShouldBe(CoarseValue);
		}

		/// <summary>
		/// ClickHouse columns declared through their <c>DbType</c> alone, which the mapping schema types
		/// <c>DateTime64</c> whatever server type the <c>DbType</c> names.
		/// </summary>
		[Table]
		sealed class DbTypeOnlyDateRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DbType = "DateTime")]        public DateTime Value { get; set; }
			[Column(DbType = "DateTime('UTC')")] public DateTime Zoned { get; set; }
		}

		/// <summary>
		/// The epoch functions and an IN list beside a sub-second literal answer over a whole-second column declared
		/// through its <c>DbType</c> alone.
		/// </summary>
		[Test]
		public void DbTypeOnlyDateTimeColumnIsCoerced([IncludeDataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[] { new DbTypeOnlyDateRow { Id = 1, Value = CoarseValue, Zoned = CoarseValue } });

			t.Select(r => Sql.AsSql(r.Value.TimeOfDay)).Single().ShouldBe(CoarseValue.TimeOfDay);
			t.Select(r => Sql.AsSql(r.Zoned.TimeOfDay)).Single().ShouldBe(CoarseValue.TimeOfDay);

			var difference = t
				.Select(r => Sql.AsSql(Sql.DateDiff(Sql.DateParts.Millisecond, r.Value, r.Value.AddMilliseconds(226))))
				.Single();

			difference.ShouldBe(226);

			var inList = t
				.GroupBy(r => r.Id)
				.Where(g => g.Max(r => r.Value).In(CoarseSubSecondBoundary))
				.Count();

			inList.ShouldBe(0);
		}

		sealed class DocumentRow
		{
			[PrimaryKey] public int Id { get; set; }

			public DateTime Written { get; set; }
		}

		[ActiveIssue(6378, Configuration = TestProvName.AllClickHouse, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be empty but had",
			Details = "new DateTime(1951, 1, 1) renders makeDateTime, which cannot go before 1970, so earlier rows match; measured on ClickHouse.Driver and ClickHouse.Octonica.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6378")]
		// ClickHouse: new DateTime renders makeDateTime, which covers only 1970 to 2106; SQLite is the control
		public void NewDateTimeOutside1970To2106Range([IncludeDataSources(true, TestProvName.AllClickHouse, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(new[]
			{
				new DocumentRow { Id = 1, Written = new DateTime(1951, 6, 1) },
				new DocumentRow { Id = 2, Written = new DateTime(1969, 6, 1) },
				new DocumentRow { Id = 3, Written = new DateTime(1990, 6, 1) },
				new DocumentRow { Id = 4, Written = new DateTime(2150, 6, 1) },
			});

			var year = 1951;

			var before =
				from d in tb
				where d.Written < Sql.AsSql(new DateTime(year, 1, 1))
				select d.Id;

			var beforeResult = before.ToArray();

			beforeResult.ShouldBeEmpty();

			var rebuilt =
				from d in tb
				orderby d.Id
				select Sql.AsSql(new DateTime(d.Written.Year, d.Written.Month, 1));

			var rebuiltResult = rebuilt.ToArray();

			rebuiltResult.ShouldBe(new[]
			{
				new DateTime(1951, 6, 1),
				new DateTime(1969, 6, 1),
				new DateTime(1990, 6, 1),
				new DateTime(2150, 6, 1),
			});
		}

		/// <summary>
		/// An Oracle <c>DATE</c> column declared through its <c>DbType</c> alone, so its mapping carries no
		/// <c>DataType</c> that says it is a <c>DATE</c>.
		/// </summary>
		[Table]
		sealed class DbTypeDateRow
		{
			[PrimaryKey]              public int      Id    { get; set; }
			[Column(DbType = "date")] public DateTime Value { get; set; }
		}

		/// <summary>
		/// Month arithmetic over such a column: the sub-second remainder ADD_MONTHS drops is read off the operand,
		/// and the cast that reads it must not take the operand's <c>DbType</c> with it.
		/// </summary>
		[Test]
		public void AddMonthsOverADbTypeDateColumn([IncludeDataSources(TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[] { new DbTypeDateRow { Id = 1, Value = new DateTime(2020, 1, 31, 12, 0, 0) } });

			var shifted = t
				.Select(r => Sql.AsSql(r.Value.AddMonths(1)))
				.Single();

			shifted.ShouldBe(new DateTime(2020, 2, 29, 12, 0, 0));
		}

		[Test]
		public void AddYears([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select t.DateTimeValue.AddYears(1).Date,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.AddYears(1)).Date);
		}

		[Test]
		public void AddMonths([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select t.DateTimeValue.AddMonths(-2).Date,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.AddMonths(-2)).Date);
		}

		sealed class DatedRow
		{
			[PrimaryKey] public int Id { get; set; }

			public DateTime Value { get; set; }
		}

		[ActiveIssue(6407, Configuration = TestProvName.AllSQLite, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[2023-02-28T00:00:00.0000000{1}but was",
			Details = "AddMonths rolls past the month end instead of clamping (2023-01-31 + 1 month = 2023-03-03); measured on SQLite.Classic and SQLite.MS.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6407")]
		// SQLite: AddMonths/AddYears roll past the month end instead of clamping to it; DuckDB is the control
		public void AddMonthsAddYearsClampToMonthEnd([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var data = new[]
			{
				new DatedRow { Id = 1, Value = new DateTime(2023, 1, 31) },
				new DatedRow { Id = 2, Value = new DateTime(2024, 2, 29) },
				new DatedRow { Id = 3, Value = new DateTime(2023, 3, 31) },
			};

			using var tb = db.CreateLocalTable(data);

			var addMonths =
				from r in tb
				orderby r.Id
				select Sql.AsSql(r.Value.AddMonths(1));

			var addYears =
				from r in tb
				orderby r.Id
				select Sql.AsSql(r.Value.AddYears(1));

			var addQuarter =
				from r in tb
				orderby r.Id
				select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Quarter, 1, r.Value));

			var expectedMonths = data
				.Select(r => r.Value.AddMonths(1))
				.ToArray();

			var expectedYears = data
				.Select(r => r.Value.AddYears(1))
				.ToArray();

			var expectedQuarters = data
				.Select(r => (DateTime?)r.Value.AddMonths(3))
				.ToArray();

			var monthsResult   = addMonths.ToArray();
			var yearsResult    = addYears.ToArray();
			var quarterResults = addQuarter.ToArray();

			monthsResult.ShouldBe(expectedMonths);
			yearsResult.ShouldBe(expectedYears);
			quarterResults.ShouldBe(expectedQuarters);
		}

		[Test]
		public void AddDays([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select t.DateTimeValue.AddDays(5).Date,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.AddDays(5)).Date);
		}

		[Test]
		public void AddHours([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select t.DateTimeValue.AddHours(22).Hour,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.AddHours(22).Hour));
		}

		[ActiveIssue(6371, Configuration = TestProvName.AllClickHouse, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}11:54:00{1}but was",
			Details = "addHours with a fractional count truncates it to a whole number; measured on ClickHouse.Driver and ClickHouse.Octonica.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6371")]
		// ClickHouse: the add* functions convert a Float64 count to an integer and drop the fraction; SQLite is the control
		public void AddFractionalCountKeepsFraction([IncludeDataSources(true, TestProvName.AllClickHouse, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(new[] { new DatedRow { Id = 1, Value = new DateTime(2020, 1, 1, 11, 0, 0) } });

			var hours   = 0.9;
			var days    = 0.5;
			var minutes = 1.5;

			var query =
				from r in tb
				select new
				{
					Hours       = Sql.AsSql(r.Value.AddHours(hours)),
					Days        = Sql.AsSql(r.Value.AddDays(days)),
					Minutes     = Sql.AsSql(r.Value.AddMinutes(minutes)),
					DateAddHour = Sql.AsSql(Sql.DateAdd(Sql.DateParts.Hour, 0.5, r.Value)),
					DateAddDay  = Sql.AsSql(Sql.DateAdd(Sql.DateParts.Day, days, r.Value)),
				};

			var result = query.Single();

			result.Hours.ShouldBe(new DateTime(2020, 1, 1, 11, 54, 0));
			result.Days.ShouldBe(new DateTime(2020, 1, 1, 23, 0, 0));
			result.Minutes.ShouldBe(new DateTime(2020, 1, 1, 11, 1, 30));
			result.DateAddHour.ShouldBe(new DateTime(2020, 1, 1, 11, 30, 0));
			result.DateAddDay.ShouldBe(new DateTime(2020, 1, 1, 23, 0, 0));

			var now = new DateTime(2020, 1, 1, 11, 30, 0);

			var matched = tb
				.Where(r => r.Value.AddHours(hours) <= now)
				.Count();

			matched.ShouldBe(0);
		}

		sealed class EmbargoedReport
		{
			[PrimaryKey] public int Id { get; set; }

			public DateTime Submitted    { get; set; }
			public double   EmbargoHours { get; set; }
		}

		[ActiveIssue(6382, Configuration = TestProvName.AllDB2, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}11:45:00{1}but was",
			Details = "AddHours with a fractional column amount drops the fraction (labeled duration); measured on DB2.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6382")]
		// DB2: a fractional amount before a labeled-duration unit is converted to DECIMAL(15,0) and loses its fraction; SQLite is the control
		public void AddFractionalAmountFromColumnKeepsFraction([IncludeDataSources(true, TestProvName.AllDB2, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(new[] { new EmbargoedReport { Id = 1, Submitted = new DateTime(2020, 1, 1, 10, 0, 0), EmbargoHours = 1.75 } });

			var now = new DateTime(2020, 1, 1, 11, 30, 0);

			var query =
				from r in tb
				select new
				{
					Hours       = Sql.AsSql(r.Submitted.AddHours(r.EmbargoHours)),
					Minutes     = Sql.AsSql(r.Submitted.AddMinutes(0.5)),
					Days        = Sql.AsSql(r.Submitted.AddDays(1.5)),
					DateAddHour = Sql.AsSql(Sql.DateAdd(Sql.DateParts.Hour, r.EmbargoHours, r.Submitted)),
				};

			var result = query.Single();

			result.Hours.ShouldBe(new DateTime(2020, 1, 1, 11, 45, 0));
			result.Minutes.ShouldBe(new DateTime(2020, 1, 1, 10, 0, 30));
			result.Days.ShouldBe(new DateTime(2020, 1, 2, 22, 0, 0));
			result.DateAddHour.ShouldBe(new DateTime(2020, 1, 1, 11, 45, 0));

			var matched = tb
				.Where(r => r.Submitted.AddHours(r.EmbargoHours) <= now)
				.Count();

			matched.ShouldBe(0);
		}

		[Test]
		public void AddMinutes([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select t.DateTimeValue.AddMinutes(-8).Minute,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.AddMinutes(-8)).Minute);
		}

		[Test]
		public void AddSeconds([DataSources] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select t.DateTimeValue.AddSeconds(-35).Second,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.AddSeconds(-35)).Second);
		}

		[Test]
		public void AddMilliseconds([DataSources(TestProvName.AllInformix, TestProvName.AllNativeAccess, TestProvName.AllSapHana, TestProvName.AllMySql)]
			string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
					from t in db.Types select (t.DateTimeValue.AddMilliseconds(226)),
					from t in db.Types select Sql.AsSql(t.DateTimeValue.AddMilliseconds(226)),
					new CustomDateTimeComparer());
		}

		[Test]
		// PostgreSQL 9.4+ (make_interval)
		public void AddDaysFromColumnPositive([DataSources(TestProvName.AllInformix, TestProvName.AllPostgreSQL93Minus)] string context)
		{
			using var db = GetDataContext(context);
				db.Insert(new LinqDataTypes { ID = 5000, SmallIntValue = 2, DateTimeValue = new DateTime(2018, 01, 03) });
				try
				{
					var result = db.Types
						.Count(t => t.ID == 5000 && t.DateTimeValue.AddDays(t.SmallIntValue) > new DateTime(2018, 01, 02));
					Assert.That(result, Is.EqualTo(1));
				}
				finally
				{
					db.Types.Delete(t => t.ID == 5000);
				}
			}

		[Test]
		// PostgreSQL 9.4+ (make_interval)
		public void AddDaysFromColumnNegative([DataSources(TestProvName.AllInformix, TestProvName.AllPostgreSQL93Minus)] string context)
		{
			using var db = GetDataContext(context);
				db.Insert(new LinqDataTypes { ID = 5000, SmallIntValue = -2, DateTimeValue = new DateTime(2018, 01, 03) });

				try
				{
					var result = db.Types
						.Count(t => t.ID == 5000 && Sql.AsSql(t.DateTimeValue.AddDays(t.SmallIntValue)) < new DateTime(2018, 01, 02));

					Assert.That(result, Is.EqualTo(1));
				}
				finally
				{
					db.Types.Delete(t => t.ID == 5000);
				}
			}

		[Test]
		public void AddDaysFromColumn([DataSources(TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);
				var needsFix = db.ProviderNeedsTimeFix(context);

				AreEqual(Types.Select(t => TestUtils.StripMilliseconds(t.DateTimeValue.AddDays(t.SmallIntValue), needsFix)),
					db.Types.Select(t => t.DateTimeValue.AddDays(t.SmallIntValue)));
			}

		[Test]
		public void AddWeekFromColumn([DataSources(TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select Sql.DateAdd(Sql.DateParts.Week, t.SmallIntValue, t.DateTimeValue)!.Value.Date,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Week, t.SmallIntValue, t.DateTimeValue))!.Value.Date);
			}

		[Test]
		public void AddQuarterFromColumn([DataSources(TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select Sql.DateAdd(Sql.DateParts.Quarter, t.SmallIntValue, t.DateTimeValue)!.Value.Date,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Quarter, t.SmallIntValue, t.DateTimeValue))!.Value.Date);
			}

		[Test]
		public void AddYearFromColumn([DataSources(TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select Sql.DateAdd(Sql.DateParts.Year, t.SmallIntValue, t.DateTimeValue)!.Value.Date,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Year, t.SmallIntValue, t.DateTimeValue))!.Value.Date);
			}

		private static DateTime Truncate(DateTime date, long resolution)
		{
			return new DateTime(date.Ticks - (date.Ticks % resolution), date.Kind);
		}

		[Test]
		public void AddDynamicFromColumn(
			[DataSources(TestProvName.AllInformix)] string context,
			[Values(
				Sql.DateParts.Day,
				Sql.DateParts.Hour,
				Sql.DateParts.Minute,
				Sql.DateParts.Month,
				Sql.DateParts.Year,
				Sql.DateParts.Second
				)] Sql.DateParts datepart)
		{
			using var db = GetDataContext(context);
				var expected =
					(from t in Types select Sql.DateAdd(datepart, t.SmallIntValue, t.DateTimeValue)).Select(d =>
						Truncate(d!.Value, TimeSpan.TicksPerSecond));
				var result =
					(from t in db.Types select Sql.AsSql(Sql.DateAdd(datepart, t.SmallIntValue, t.DateTimeValue)))
					.ToList().Select(d => Truncate(d!.Value, TimeSpan.TicksPerSecond));

				AreEqual(expected, result);
			}

		#endregion

		#region DateAdd Expression

		[Test]
		public void DateAddYearExpression([DataSources] string context)
		{
			var part1 = 6;
			var part2 = 5;

			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select Sql.DateAdd(Sql.DateParts.Year, 11, t.DateTimeValue)!.Value.Date,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Year, part1 + part2, t.DateTimeValue))!.Value.Date);
		}

		[Test]
		public void DateAddQuarterExpression([DataSources] string context)
		{
			var part1 = 6;
			var part2 = 5;

			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select Sql.DateAdd(Sql.DateParts.Quarter, -1, t.DateTimeValue)!.Value.Date,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Quarter, part2 - part1, t.DateTimeValue))!.Value.Date);
		}

		[Test]
		public void DateAddMonthExpression([DataSources] string context)
		{
			var part1 = 5;
			var part2 = 3;

			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select Sql.DateAdd(Sql.DateParts.Month, 2, t.DateTimeValue)!.Value.Date,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Month, part1 - part2, t.DateTimeValue))!.Value.Date);
		}

		[Test]
		public void DateAddDayExpression([DataSources] string context)
		{
			var part1 = 2;
			var part2 = 3;

			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select Sql.DateAdd(Sql.DateParts.Day, 5, t.DateTimeValue)!.Value.Date,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Day, part1 + part2, t.DateTimeValue))!.Value.Date);
		}

		[Test]
		public void DateAddWeekExpression([DataSources] string context)
		{
			var part1 = 2;
			var part2 = 3;

			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select Sql.DateAdd(Sql.DateParts.Week, -1, t.DateTimeValue)!.Value.Date,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Week, part1 - part2, t.DateTimeValue))!.Value.Date);
		}

		[Test]
		public void DateAddHourExpression([DataSources] string context)
		{
			var part1 = 2;
			var part2 = 3;

			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select Sql.DateAdd(Sql.DateParts.Hour, 1, t.DateTimeValue)!.Value.Hour,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Hour, part2 - part1, t.DateTimeValue)!.Value.Hour));
		}

		[Test]
		public void DateAddMinuteExpression([DataSources] string context)
		{
			var part1 = 2;
			var part2 = 3;

			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select Sql.DateAdd(Sql.DateParts.Minute, 5, t.DateTimeValue)!.Value.Minute,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Minute, part1 + part2, t.DateTimeValue))!.Value.Minute);
		}

		[Test]
		public void DateAddSecondExpression([DataSources] string context)
		{
			var part1 = 20;
			var part2 = 21;

			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select Sql.DateAdd(Sql.DateParts.Second, 41, t.DateTimeValue)!.Value.Second,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Second, part1 + part2, t.DateTimeValue))!.Value.Second);
		}

		[Test]
		public void DateAddMillisecondExpression([DataSources(TestProvName.AllInformix, TestProvName.AllNativeAccess, TestProvName.AllSapHana, TestProvName.AllMySql)] string context)
		{
			var part1 = 200;
			var part2 = 26;

			using var db = GetDataContext(context);
				AreEqual(
						from t in db.Types select Sql.DateAdd(Sql.DateParts.Millisecond, 226, t.DateTimeValue),
						from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Millisecond, part1 + part2, t.DateTimeValue)),
						new CustomNullableDateTimeComparer());
		}

		[Test]
		public void AddYearsExpression([DataSources] string context)
		{
			var part1 = 5;
			var part2 = 4;

			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select t.DateTimeValue.AddYears(1).Date,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.AddYears(part1 - part2)).Date);
		}

		[Test]
		public void AddMonthsExpression([DataSources] string context)
		{
			var part1 = 2;
			var part2 = 4;

			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select t.DateTimeValue.AddMonths(-2).Date,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.AddMonths(part1 - part2)).Date);
		}

		[Test]
		public void AddDaysExpression([DataSources] string context)
		{
			var part1 = 2;
			var part2 = 3;

			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select t.DateTimeValue.AddDays(5).Date,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.AddDays(part1 + part2)).Date);
		}

		[Test]
		public void AddHoursExpression([DataSources] string context)
		{
			var part1 = 11;
			var part2 = 11;

			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select t.DateTimeValue.AddHours(22).Hour,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.AddHours(part1 + part2).Hour));
		}

		[Test]
		public void AddMinutesExpression([DataSources] string context)
		{
			var part1 = 1;
			var part2 = 9;

			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select t.DateTimeValue.AddMinutes(-8).Minute,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.AddMinutes(part1 - part2)).Minute);
		}

		[Test]
		public void AddSecondsExpression([DataSources] string context)
		{
			var part1 = 5;
			var part2 = 40;

			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select t.DateTimeValue.AddSeconds(-35).Second,
					from t in db.Types select Sql.AsSql(t.DateTimeValue.AddSeconds(part1 - part2)).Second);
		}

		[Test]
		public void AddMillisecondsExpression([DataSources(TestProvName.AllInformix, TestProvName.AllNativeAccess, TestProvName.AllSapHana, TestProvName.AllMySql)]
			string context)
		{
			var part1 = 150;
			var part2 = 76;

			using var db = GetDataContext(context);
				AreEqual(
					from t in db.Types select (t.DateTimeValue.AddMilliseconds(226)),
					from t in db.Types select Sql.AsSql(t.DateTimeValue.AddMilliseconds(part1 + part2)),
					new CustomDateTimeComparer());
		}

		[Test]
		// PostgreSQL 9.4+ (make_interval)
		public void AddDaysFromColumnPositiveExpression([DataSources(TestProvName.AllInformix, TestProvName.AllPostgreSQL93Minus)] string context)
		{
			var part1 = 4;
			var part2 = 4;

			using var db = GetDataContext(context);
				db.Insert(new LinqDataTypes { ID = 5000, SmallIntValue = 2, DateTimeValue = new DateTime(2018, 01, 03) });
				try
				{
					var result = db.Types
						.Count(t => t.ID == 5000 && t.DateTimeValue.AddDays(t.SmallIntValue + part1 - part2) > new DateTime(2018, 01, 02));
					Assert.That(result, Is.EqualTo(1));
				}
				finally
				{
					db.Types.Delete(t => t.ID == 5000);
				}
			}

		[Test]
		// PostgreSQL 9.4+ (make_interval)
		public void AddDaysFromColumnNegativeExpression([DataSources(TestProvName.AllInformix, TestProvName.AllPostgreSQL93Minus)] string context)
		{
			var part1 = 4;
			var part2 = 4;

			using var db = GetDataContext(context);
				db.Insert(new LinqDataTypes { ID = 5000, SmallIntValue = -2, DateTimeValue = new DateTime(2018, 01, 03) });

				try
				{
					var result = db.Types
						.Count(t => t.ID == 5000 && Sql.AsSql(t.DateTimeValue.AddDays(t.SmallIntValue + part1 - part2)) < new DateTime(2018, 01, 02));

					Assert.That(result, Is.EqualTo(1));
				}
				finally
				{
					db.Types.Delete(t => t.ID == 5000);
				}
			}

		[Test]
		public void AddDaysFromColumnExpression([DataSources(TestProvName.AllInformix)] string context)
		{
			var part1 = 4;
			var part2 = 4;

			using var db = GetDataContext(context);
				var needsFix = db.ProviderNeedsTimeFix(context);

				AreEqual(Types.Select(t => TestUtils.StripMilliseconds(t.DateTimeValue.AddDays(t.SmallIntValue + part1 - part2), needsFix)),
					db.Types.Select(t => t.DateTimeValue.AddDays(t.SmallIntValue)));
			}

		[Test]
		public void AddWeekFromColumnExpression([DataSources(TestProvName.AllInformix)] string context)
		{
			var part1 = 4;
			var part2 = 4;

			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select Sql.DateAdd(Sql.DateParts.Week, t.SmallIntValue, t.DateTimeValue)!.Value.Date,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Week, t.SmallIntValue + part1 - part2, t.DateTimeValue))!.Value.Date);
			}

		[Test]
		public void AddQuarterFromColumnExpression([DataSources(TestProvName.AllInformix)] string context)
		{
			var part1 = 4;
			var part2 = 4;

			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select Sql.DateAdd(Sql.DateParts.Quarter, t.SmallIntValue, t.DateTimeValue)!.Value.Date,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Quarter, t.SmallIntValue + part1 - part2, t.DateTimeValue))!.Value.Date);
			}

		[Test]
		public void AddYearFromColumnExpression([DataSources(TestProvName.AllInformix)] string context)
		{
			var part1 = 4;
			var part2 = 4;

			using var db = GetDataContext(context);
				AreEqual(
					from t in Types select Sql.DateAdd(Sql.DateParts.Year, t.SmallIntValue, t.DateTimeValue)!.Value.Date,
					from t in db.Types select Sql.AsSql(Sql.DateAdd(Sql.DateParts.Year, t.SmallIntValue + part1 - part2, t.DateTimeValue))!.Value.Date);
			}

		[Test]
		public void AddDynamicFromColumnExpression(
			[DataSources(TestProvName.AllInformix)] string context,
			[Values(
				Sql.DateParts.Day,
				Sql.DateParts.Hour,
				Sql.DateParts.Minute,
				Sql.DateParts.Month,
				Sql.DateParts.Year,
				Sql.DateParts.Second
				)] Sql.DateParts datepart)
		{
			var part1 = 4;
			var part2 = 4;

			using var db = GetDataContext(context);
				var expected =
					(from t in Types select Sql.DateAdd(datepart, t.SmallIntValue, t.DateTimeValue)).Select(d =>
						Truncate(d!.Value, TimeSpan.TicksPerSecond));
				var result =
					(from t in db.Types select Sql.AsSql(Sql.DateAdd(datepart, t.SmallIntValue + part1 - part2, t.DateTimeValue)))
					.ToList().Select(d => Truncate(d!.Value, TimeSpan.TicksPerSecond));

				AreEqual(expected, result);
			}

		#endregion

		#region DateDiff

		[Test]
		public void SubDateDay(
			[DataSources(TestProvName.AllInformix)]
			string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select (int)(t.DateTimeValue.AddHours(100) - t.DateTimeValue).TotalDays,
					from t in db.Types select (int)Sql.AsSql((t.DateTimeValue.AddHours(100) - t.DateTimeValue).TotalDays));
		}

		[Test]
		public void DateDiffDay(
			[DataSources(TestProvName.AllInformix)]
			string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DateDiff(Sql.DateParts.Day, t.DateTimeValue, t.DateTimeValue.AddHours(100)),
					from t in db.Types select Sql.AsSql(Sql.DateDiff(Sql.DateParts.Day, t.DateTimeValue, t.DateTimeValue.AddHours(100))));
		}

		[Test]
		public void SubDateHour(
			[DataSources(TestProvName.AllInformix)]
			string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select (int)(t.DateTimeValue.AddHours(100) - t.DateTimeValue).TotalHours,
					from t in db.Types select (int)Sql.AsSql((t.DateTimeValue.AddHours(100) - t.DateTimeValue).TotalHours));
		}

		[Test]
		public void DateDiffHour(
			[DataSources(TestProvName.AllInformix)]
			string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DateDiff(Sql.DateParts.Hour, t.DateTimeValue, t.DateTimeValue.AddHours(100)),
					from t in db.Types select Sql.AsSql(Sql.DateDiff(Sql.DateParts.Hour, t.DateTimeValue, t.DateTimeValue.AddHours(100))));
		}

		[ActiveIssue(Configuration = TestProvName.AllOracleDevart, Details = DevartRoundsDown)]
		[Test]
		public void SubDateMinute(
			[DataSources(TestProvName.AllInformix)]
			string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select (int)(t.DateTimeValue.AddMinutes(100) - t.DateTimeValue).TotalMinutes,
					from t in db.Types select (int)Sql.AsSql((t.DateTimeValue.AddMinutes(100) - t.DateTimeValue).TotalMinutes));
		}

		[ActiveIssue(Configuration = TestProvName.AllOracleDevart, Details = DevartRoundsDown)]
		[Test]
		public void DateDiffMinute(
			[DataSources(TestProvName.AllInformix)]
			string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DateDiff(Sql.DateParts.Minute, t.DateTimeValue, t.DateTimeValue.AddMinutes(100)),
					from t in db.Types select Sql.AsSql(Sql.DateDiff(Sql.DateParts.Minute, t.DateTimeValue, t.DateTimeValue.AddMinutes(100))));
		}

		[ActiveIssue(Configuration = TestProvName.AllOracleDevart, Details = DevartRoundsDown)]
		[Test]
		public void SubDateSecond(
			[DataSources(TestProvName.AllInformix)]
			string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select (int)(t.DateTimeValue.AddMinutes(100) - t.DateTimeValue).TotalSeconds,
					from t in db.Types select (int)Sql.AsSql((t.DateTimeValue.AddMinutes(100) - t.DateTimeValue).TotalSeconds));
		}

		[ActiveIssue(Configuration = TestProvName.AllOracleDevart, Details = DevartRoundsDown)]
		[Test]
		public void DateDiffSecond(
			[DataSources(TestProvName.AllInformix)]
			string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in Types select Sql.DateDiff(Sql.DateParts.Second, t.DateTimeValue, t.DateTimeValue.AddMinutes(100)),
					from t in db.Types select Sql.AsSql(Sql.DateDiff(Sql.DateParts.Second, t.DateTimeValue, t.DateTimeValue.AddMinutes(100))));
		}

		// This test and DateDiffMillisecond could fail for SQLite.MS due to 1 millisecond difference in
		// expected and returned results
		// This happen only on following conditions:
		// - access provider enabled
		// - tests against run before those tests (at least AddDynamicFromColumn)
		// Possible reason:
		// looks like Access runtime modify some C++ runtime options that affect runtime's rounding behavior
		// used also by SQLite provider's native part
		[Test]
		public void SubDateMillisecond(
			[DataSources(
				TestProvName.AllInformix,
				TestProvName.AllMySql,
				TestProvName.AllNativeAccess)]
			string context)
		{
			using var db = GetDataContext(context);
				if (context.Contains(ProviderName.SQLiteMS))
				{
					AreEqual(
						from t in Types select (int)(t.DateTimeValue.AddMilliseconds(2023456789) - t.DateTimeValue).TotalMilliseconds,
						from t in db.Types select (int)Sql.AsSql((t.DateTimeValue.AddMilliseconds(2023456789) - t.DateTimeValue).TotalMilliseconds),
						new CustomIntComparer(1));
				}
				// used type has precision == 1/300 of second
				else if (context.IsAnyOf(TestProvName.AllSybase)
					|| context.IsAnyOf(ProviderName.SqlCe)
					|| context.IsAnyOf(TestProvName.AllSqlServer))
				{
					AreEqual(
						from t in Types select (int)(t.DateTimeValue.AddMilliseconds(2023456789) - t.DateTimeValue).TotalMilliseconds,
						from t in db.Types select (int)Sql.AsSql((t.DateTimeValue.AddMilliseconds(2023456789) - t.DateTimeValue).TotalMilliseconds),
						new CustomIntComparer(3));
				}
				else
				{
					AreEqual(
						from t in Types select (int)(t.DateTimeValue.AddMilliseconds(2023456789) - t.DateTimeValue).TotalMilliseconds,
						from t in db.Types select (int)Sql.AsSql((t.DateTimeValue.AddMilliseconds(2023456789) - t.DateTimeValue).TotalMilliseconds));
				}
			}

		// see SubDateMillisecond comment for SQLite.MS
		[Test]
		public void DateDiffMillisecond(
			[DataSources(
				TestProvName.AllInformix,
				TestProvName.AllMySql,
				TestProvName.AllNativeAccess)]
			string context)
		{
			using var db = GetDataContext(context);
			if (context.IsAnyOf(ProviderName.SQLiteMS))
			{
					AreEqual(
						from t in Types select Sql.DateDiff(Sql.DateParts.Millisecond, t.DateTimeValue, t.DateTimeValue.AddMilliseconds(2023456789)),
						from t in db.Types select Sql.AsSql(Sql.DateDiff(Sql.DateParts.Millisecond, t.DateTimeValue, t.DateTimeValue.AddMilliseconds(2023456789))),
						new CustomNullableIntComparer(1));
				}
				// used type has precision == 1/300 of second
				else if (context.IsAnyOf(TestProvName.AllSybase)
					|| context.IsAnyOf(ProviderName.SqlCe)
					|| context.IsAnyOf(TestProvName.AllSqlServer))
				{
					AreEqual(
						from t in Types select Sql.DateDiff(Sql.DateParts.Millisecond, t.DateTimeValue, t.DateTimeValue.AddMilliseconds(2023456789)),
						from t in db.Types select Sql.AsSql(Sql.DateDiff(Sql.DateParts.Millisecond, t.DateTimeValue, t.DateTimeValue.AddMilliseconds(2023456789))),
						new CustomNullableIntComparer(3));
				}
				else
				{
					AreEqual(
						from t in Types select Sql.DateDiff(Sql.DateParts.Millisecond, t.DateTimeValue, t.DateTimeValue.AddMilliseconds(2023456789)),
						from t in db.Types select Sql.AsSql(Sql.DateDiff(Sql.DateParts.Millisecond, t.DateTimeValue, t.DateTimeValue.AddMilliseconds(2023456789))));
				}
			}

		#endregion

		#region MakeDateTime

		[Test]
		// PostgreSQL 9.4+ (make_timestamp)
		public void MakeDateTime([DataSources(TestProvName.AllPostgreSQL93Minus)] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in from p in Types select Sql.MakeDateTime(2010, p.ID, 1) where t.Value.Year == 2010 select t,
					from t in from p in db.Types select Sql.MakeDateTime(2010, p.ID, 1) where t.Value.Year == 2010 select t);
		}

		[Test]
		// PostgreSQL 9.4+ (make_timestamp)
		public void MakeDateTimeParameters([DataSources(TestProvName.AllPostgreSQL93Minus)] string context)
		{
			var year = 2010;
			using var db = GetDataContext(context);
				AreEqual(
				from t in from p in Types select Sql.MakeDateTime(year, p.ID, 1) where t.Value.Year == 2010 select t,
					from t in from p in db.Types select Sql.MakeDateTime(year, p.ID, 1) where t.Value.Year == 2010 select t);
		}

		[Test]
		// PostgreSQL 9.4+ (make_timestamp)
		public void MakeDateTimeParametersMonth([DataSources(TestProvName.AllPostgreSQL93Minus)] string context, [Values(1, 10)] int month)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in from p in Types select Sql.MakeDateTime(2010 + p.ID, month, 1) select t,
					from t in from p in db.Types select Sql.MakeDateTime(2010 + p.ID, month, 1) select t);
		}

		[Test]
		// PostgreSQL 9.4+ (make_timestamp)
		public void NewDateTime1([DataSources(TestProvName.AllPostgreSQL93Minus)] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in from p in Types select new DateTime(p.DateTimeValue.Year, 10, 1) where t.Month == 10 select t,
					from t in from p in db.Types select new DateTime(p.DateTimeValue.Year, 10, 1) where t.Month == 10 select t);
		}

		[Test]
		// PostgreSQL 9.4+ (make_timestamp)
		public void NewDateTime2([DataSources(TestProvName.AllPostgreSQL93Minus)] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from p in Types select new DateTime(p.DateTimeValue.Year, 10, 1),
					from p in db.Types select new DateTime(p.DateTimeValue.Year, 10, 1));
		}

		[Test]
		// PostgreSQL 9.4+ (make_timestamp)
		public void MakeDateTime2([DataSources(TestProvName.AllPostgreSQL93Minus)] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in from p in Types select Sql.MakeDateTime(2010, p.ID, 1, 20, 35, 44) where t.Value.Year == 2010 select t,
					from t in from p in db.Types select Sql.MakeDateTime(2010, p.ID, 1, 20, 35, 44) where t.Value.Year == 2010 select t);
		}

		static readonly DateTime SubSecondBoundary = new(2010, 1, 1, 10, 0, 0, 500);

		/// <summary>
		/// A literal compared with a computed date keeps its sub-second part, whatever type the computed side reports.
		/// </summary>
		[Test]
		[ActiveIssue(5998, Configuration = TestProvName.AllAccessOdbc, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}12{1}but was")]
		// PostgreSQL 9.4+ (make_timestamp)
		public void MakeDateTimeComparedWithSubSecondLiteral([DataSources(TestProvName.AllPostgreSQL93Minus)] string context)
		{
			using var db = GetDataContext(context);

			var total = db.Types.Count();

			var below = db.Types.Count(p => Sql.MakeDateTime(2010, 1, 1, 10, 0, p.ID % 1)!.Value < SubSecondBoundary);

			below.ShouldBe(total);

			var notBelow = db.Types.Count(p => Sql.MakeDateTime(2010, 1, 1, 10, 0, p.ID % 1)!.Value >= SubSecondBoundary);

			notBelow.ShouldBe(0);

			var equal = db.Types.Count(p => Sql.MakeDateTime(2010, 1, 1, 10, 0, p.ID % 1)!.Value == SubSecondBoundary);

			equal.ShouldBe(0);
		}

		static readonly DateTime CoarseSubSecondBoundary = CoarseValue.AddMilliseconds(500);

		sealed class YdbDateTime64Row
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.DateTime64)] public DateTime Value { get; set; }
		}

		/// <summary>
		/// <c>Date</c> and the calendar shifts of a YDB <c>Datetime64</c> column, in a projection and in a filter. The
		/// column splits into a 64-bit time structure, which only the 64-bit constructor takes.
		/// </summary>
		[Test]
		public void YdbDateTime64DateAndCalendarShifts([IncludeDataSources(TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[] { new YdbDateTime64Row { Id = 1, Value = CoarseValue } });

			var actual = t
				.Select(r => new
				{
					Date  = Sql.AsSql(r.Value.Date),
					Month = Sql.AsSql(r.Value.AddMonths(1)),
					Year  = Sql.AsSql(r.Value.AddYears(-1)),
				})
				.Single();

			var month = CoarseValue.AddMonths(1);
			var count = t.Count(r => r.Value.Date == CoarseValue.Date && r.Value.AddMonths(1) == month);

			actual.Date.ShouldBe(CoarseValue.Date);
			actual.Month.ShouldBe(month);
			actual.Year.ShouldBe(CoarseValue.AddYears(-1));
			count.ShouldBe(1);
		}

		/// <summary>
		/// A literal beside an aggregate over a YDB <c>Datetime64</c> column keeps its sub-second part in a comparison, an
		/// IN list and a set operation.
		/// </summary>
		/// <remarks>
		/// YDB only: its <c>Datetime64</c> holds whole seconds, while ClickHouse's <c>DateTime64</c> is sub-second.
		/// </remarks>
		[Test]
		public void YdbDateTime64AggregateKeepsLiteralTime([IncludeDataSources(TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[] { new YdbDateTime64Row { Id = 1, Value = CoarseValue } });

			var below = t
				.GroupBy(r => r.Id)
				.Count(g => g.Max(r => r.Value) < CoarseSubSecondBoundary);

			below.ShouldBe(1);

			var subSecond = new[] { CoarseSubSecondBoundary };

			var inList = t
				.GroupBy(r => r.Id)
				.Count(g => subSecond.Contains(g.Max(r => r.Value)));

			inList.ShouldBe(0);

			var union = t
				.GroupBy(r => r.Id)
				.Select(g => g.Max(r => r.Value))
				.Concat(t.Select(r => CoarseSubSecondBoundary))
				.ToArray();

			union.ShouldBe([CoarseValue, CoarseSubSecondBoundary], ignoreOrder: true);
		}

		/// <summary>
		/// A cast that coarsens a column's type is a computed value too: the literal beside it keeps its sub-second part.
		/// </summary>
		[Test]
		[ActiveIssue(5998, Configuration = TestProvName.AllAccessOdbc, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}1{1}but was")]
		public void CoarseningCastComparedWithSubSecondLiteral([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = SeedCoarse(db, CoarseValue.AddMilliseconds(250));

			var below = t.Count(r => Sql.Convert(Sql.Types.DateTime, r.Wide) < CoarseSubSecondBoundary);

			below.ShouldBe(1);

			var notBelow = t.Count(r => Sql.Convert(Sql.Types.DateTime, r.Wide) >= CoarseSubSecondBoundary);

			notBelow.ShouldBe(0);

			var equal = t.Count(r => Sql.Convert(Sql.Types.DateTime, r.Wide) == CoarseSubSecondBoundary);

			equal.ShouldBe(0);
		}

		/// <summary>
		/// An aggregate over a coarse column is a computed value too: the literal beside it keeps its time part.
		/// </summary>
		[Test]
		[ActiveIssue(5998, Configuration = TestProvName.AllAccessOdbc, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}1{1}but was")]
		public void CoarseAggregateComparedWithFinerLiteral([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = SeedCoarse(db);

			var maxDayBelow = t
				.GroupBy(r => r.Id)
				.Where(g => g.Max(r => r.Day) < CoarseValue)
				.Count();

			maxDayBelow.ShouldBe(1);

			var minDayNotBelow = t
				.GroupBy(r => r.Id)
				.Where(g => g.Min(r => r.Day) >= CoarseValue)
				.Count();

			minDayNotBelow.ShouldBe(0);

			var maxValueBelow = t
				.GroupBy(r => r.Id)
				.Where(g => g.Max(r => r.Value) < CoarseSubSecondBoundary)
				.Count();

			maxValueBelow.ShouldBe(1);

			var maxValueEqual = t
				.GroupBy(r => r.Id)
				.Where(g => g.Max(r => r.Value) == CoarseSubSecondBoundary)
				.Count();

			maxValueEqual.ShouldBe(0);
		}

		/// <summary>
		/// A literal in an IN list beside an aggregate over a coarse column keeps its sub-second part, as it does
		/// in a comparison.
		/// </summary>
		[Test]
		[ActiveIssue(5998, Configuration = TestProvName.AllAccessOdbc, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}0{1}but was")]
		[ActiveIssue(6047, Configuration = TestProvName.AllAccessOleDb, ErrorMessage = "Cannot have aggregate function in WHERE clause")]
		public void CoarseAggregateInListKeepsLiteralTime([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = SeedCoarse(db);

			var inList = t
				.GroupBy(r => r.Id)
				.Where(g => g.Max(r => r.Value).In(CoarseSubSecondBoundary))
				.Count();

			inList.ShouldBe(0);

			var arrayContains = t
				.GroupBy(r => r.Id)
				.Where(g => new[] { CoarseSubSecondBoundary }.Contains(g.Max(r => r.Value)))
				.Count();

			arrayContains.ShouldBe(0);

			var sequenceContains = t
				.GroupBy(r => r.Id)
				.Select(g => g.Max(r => r.Value))
				.Contains(CoarseSubSecondBoundary);

			sequenceContains.ShouldBeFalse();
		}

		/// <summary>
		/// The values of a captured collection, written into the IN list when the SQL is built, keep their sub-second
		/// part beside an aggregate over a coarse column too.
		/// </summary>
		[Test]
		[ActiveIssue(5998, Configuration = TestProvName.AllAccessOdbc, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}0{1}but was")]
		public void CoarseAggregateCapturedListKeepsValueTime([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = SeedCoarse(db);

			var subSecond = new[] { CoarseSubSecondBoundary };

			var subSecondCount = t
				.GroupBy(r => r.Id)
				.Where(g => subSecond.Contains(g.Max(r => r.Value)))
				.Count();

			subSecondCount.ShouldBe(0);

			var whole = new[] { CoarseValue };

			var wholeCount = t
				.GroupBy(r => r.Id)
				.Where(g => whole.Contains(g.Max(r => r.Value)))
				.Count();

			wholeCount.ShouldBe(1);
		}

		sealed class CoarseDayPairRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.Date)] public DateTime? ClosedOn { get; set; }
			[Column(DataType = DataType.Date)] public DateTime  OpenedOn { get; set; }

			[Column(DataType = DataType.DateTime)] public DateTime Value { get; set; }
		}

		/// <summary>
		/// An IN list beside a date computed from date columns, or cast to a date, matches the day at midnight and not
		/// a time within it, whether its values are written inline or come from a captured collection.
		/// </summary>
		[Test]
		public void ComputedDateInListMatchesMidnight([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[]
			{
				new CoarseDayPairRow { Id = 1, ClosedOn = null, OpenedOn = CoarseMidnight, Value = CoarseValue },
			});

			var midnight = new[] { CoarseMidnight };
			var withTime = new[] { CoarseValue };

			var coalesceCaptured = t
				.Count(r => midnight.Contains(r.ClosedOn ?? r.OpenedOn));

			coalesceCaptured.ShouldBe(1);

			var coalesceInline = t
				.Count(r => (r.ClosedOn ?? r.OpenedOn).In(CoarseMidnight));

			coalesceInline.ShouldBe(1);

			var castCaptured = t
				.Count(r => midnight.Contains(Sql.Convert(Sql.Types.Date, r.Value)));

			castCaptured.ShouldBe(1);

			var coalesceWithTime = t
				.Count(r => withTime.Contains(r.ClosedOn ?? r.OpenedOn));

			coalesceWithTime.ShouldBe(0);
		}

		/// <summary>
		/// A timestamp tested against date columns in an IN list is compared with its time part, as it is with <c>==</c>.
		/// </summary>
		/// <remarks>
		/// Sybase only: ASE compares a date with a datetime as a date, and the provider compensates on either side.
		/// </remarks>
		[Test]
		public void DateTimeColumnInDateColumnsKeepsTime([IncludeDataSources(TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[]
			{
				new CoarseDayPairRow { Id = 1, ClosedOn = CoarseMidnight, OpenedOn = CoarseMidnight, Value = CoarseValue },
			});

			var equal = t.Count(r => r.Value == r.OpenedOn);

			equal.ShouldBe(0);

			var inList = t.Count(r => r.Value.In(r.OpenedOn, r.ClosedOn!.Value));

			inList.ShouldBe(0);
		}

		/// <summary>
		/// An IN list of date columns beside a date computed from date columns matches the same day.
		/// </summary>
		[Test]
		public void ComputedDateInListOfDateColumns([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[]
			{
				new CoarseDayPairRow { Id = 1, ClosedOn = null, OpenedOn = CoarseMidnight, Value = CoarseValue },
			});

			var count = t
				.Count(r => (r.ClosedOn ?? r.OpenedOn).In(r.OpenedOn));

			count.ShouldBe(1);
		}

		sealed class IdentityDateConverter() : ValueConverter<DateTime, DateTime>(v => v, v => v, false);

		[Table]
		sealed class ConvertedDayPairRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.Date), ValueConverter(ConverterType = typeof(IdentityDateConverter))]
			public DateTime? ClosedOn { get; set; }

			[Column(DataType = DataType.Date), ValueConverter(ConverterType = typeof(IdentityDateConverter))]
			public DateTime OpenedOn { get; set; }
		}

		/// <summary>
		/// An IN list beside a date computed from date columns with a value converter matches the day at midnight.
		/// </summary>
		[Test]
		public void ConvertedComputedDateInListMatchesMidnight([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[] { new ConvertedDayPairRow { Id = 1, ClosedOn = null, OpenedOn = CoarseMidnight } });

			var count = t
				.Count(r => (r.ClosedOn ?? r.OpenedOn).In(CoarseMidnight));

			count.ShouldBe(1);
		}

		/// <summary>
		/// A literal set beside an aggregate over a coarse column in a set operation keeps its time part.
		/// </summary>
		[Test]
		[ActiveIssue(Configuration = TestProvName.AllInformix, Platforms = TestPlatform.Linux, ErrorTypeName = "IBM.Data.Db2.DB2Exception",
			ErrorMessage = "corresponding column data types must be compatible",
			Details = "no-issue: the server rejects a datetime literal set beside a DATETIME YEAR TO DAY aggregate; master fails the same query on To_Date.")]
		[ActiveIssue(Configuration = TestProvName.AllFirebird, ErrorMessage = "Datatypes are not comparable in expression UNION",
			Details = "no-issue: the server rejects a UNION of DATE and TIMESTAMP.")]
		[ActiveIssue(6050, Configuration = TestProvName.AllSybase, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should contain{0}2026-06-01T10:00:00.0000000{1}but")]
		[ActiveIssue(5998, Configuration = TestProvName.AllAccessOdbc, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should contain{0}2026-06-01T10:00:00.5000000{1}but")]
		[ActiveIssue(6049, Configuration = TestProvName.AllMySql, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should contain{0}2026-06-01T10:00:00.5000000{1}but")]
		public void CoarseAggregateSetOperationKeepsLiteralTime([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = SeedCoarse(db);

			var days = t
				.GroupBy(r => r.Id)
				.Select(g => g.Max(r => r.Day))
				.Concat(t.Select(r => CoarseValue))
				.ToArray();

			days.ShouldContain(CoarseValue);

			var values = t
				.GroupBy(r => r.Id)
				.Select(g => g.Max(r => r.Value))
				.Concat(t.Select(r => CoarseSubSecondBoundary))
				.ToArray();

			values.ShouldContain(CoarseSubSecondBoundary);
		}

		/// <summary>
		/// A literal set beside a percentile ordered by a date column keeps its time part: the percentile reaches no
		/// column, and is typed with the schema default as before the coarse-value typing.
		/// </summary>
		/// <remarks>
		/// DB2 is left out: it accepts only a numeric sort key for <c>PERCENTILE_DISC</c>.
		/// </remarks>
		[Test]
		public void PercentileOverDateSetOperationKeepsLiteralTime([IncludeDataSources(TestProvName.AllPostgreSQL95Plus, TestProvName.AllOracle, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[]
			{
				new CoarseDayPairRow { Id = 1, OpenedOn = CoarseMidnight, Value = CoarseValue },
			});

			var values = t
				.GroupBy(r => r.Id)
				.Select(g => g.PercentileDisc(0.5, (e, f) => f.OrderBy(e.OpenedOn)))
				.Concat(t.Select(r => CoarseValue))
				.ToArray();

			values.ShouldContain(CoarseValue);
		}

		/// <summary>
		/// A literal set beside a conditional over date columns keeps its time part: the conditional is a computed
		/// value, not a stored column.
		/// </summary>
		[Test]
		[ActiveIssue(Configuration = TestProvName.AllFirebird, ErrorMessage = "Datatypes are not comparable in expression UNION",
			Details = "no-issue: the server rejects a UNION of DATE and TIMESTAMP; master answered by truncating the literal to 00:00.")]
		[ActiveIssue(Configuration = TestProvName.AllInformix, Platforms = TestPlatform.Linux, ErrorTypeName = "IBM.Data.Db2.DB2Exception",
			ErrorMessage = "corresponding column data types must be compatible",
			Details = "no-issue: the server rejects a datetime literal set beside a DATETIME YEAR TO DAY conditional; master fails the same query.")]
		[ActiveIssue(6050, Configuration = TestProvName.AllSybase, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should contain{0}2026-06-01T10:00:00.0000000{1}but")]
		public void ConditionalOverDateSetOperationKeepsLiteralTime([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[]
			{
				new CoarseDayPairRow { Id = 1, OpenedOn = CoarseMidnight, Value = CoarseValue },
			});

			var values = t
				.Select(r => r.Id > 0 ? r.OpenedOn : r.ClosedOn!.Value)
				.Concat(t.Select(r => CoarseValue))
				.ToArray();

			values.ShouldContain(CoarseValue);
		}

		static readonly DateTime CoarseMidnight = new(2026, 6, 1);

		/// <summary>
		/// A literal beside a cast to a date in a set operation takes the date type, as before the coarse-value typing:
		/// the cast reaches no column, and some servers refuse a set operation over DATE and TIMESTAMP.
		/// </summary>
		[Test]
		public void DateCastSetOperationTypesTheLiteralAsDate([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = SeedCoarse(db);

			var days = t
				.Select(r => r.Value.Date)
				.Concat(t.Select(r => CoarseMidnight))
				.ToArray();

			days.ShouldBe([CoarseMidnight, CoarseMidnight]);
		}

		/// <summary>
		/// A cast to a date shares a result column with a date column, or with the date part of a timestamp, as the
		/// same type.
		/// </summary>
		[Test]
		public void DateCastSharesAResultColumnWithADate([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = SeedCoarse(db);

			var union = t
				.Select(r => Sql.Convert(Sql.Types.Date, r.Value))
				.Concat(t.Select(r => r.Day))
				.ToArray();

			union.ShouldBe([CoarseMidnight, CoarseMidnight]);

			var conditional = t
				.Select(r => r.Id > 0 ? r.Value.Date : Sql.Convert(Sql.Types.Date, r.Value))
				.ToArray();

			conditional.ShouldBe([CoarseMidnight]);
		}

		/// <summary>
		/// A cast to a date compared with a timestamp at that date's midnight is equal to it.
		/// </summary>
		[Test]
		public void DateCastComparedWithMidnightTimestamp([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = SeedCoarse(db);

			var equal = t.Count(r => Sql.Convert(Sql.Types.Date, r.Value) == CoarseMidnight);

			equal.ShouldBe(1);

			var below = t.Count(r => Sql.Convert(Sql.Types.Date, r.Value) < CoarseMidnight);

			below.ShouldBe(0);

			var equalReversed = t.Count(r => CoarseMidnight == Sql.Convert(Sql.Types.Date, r.Value));

			equalReversed.ShouldBe(1);
		}

		/// <summary>
		/// A CTE column computed from a coarse column is a computed value too: the literal beside it keeps its time part.
		/// </summary>
		[Test]
		public void CoarseAggregateCteColumnComparedWithFinerLiteral([CteContextSource] string context)
		{
			using var db = GetDataContext(context);
			using var t  = SeedCoarse(db);

			var cte = t
				.GroupBy(r => r.Id)
				.Select(g => new
				{
					Day   = g.Max(r => r.Day),
					Value = g.Max(r => r.Value),
				})
				.AsCte();

			var dayBelow = cte.Count(c => c.Day < CoarseValue);

			dayBelow.ShouldBe(1);

			var valueBelow = cte.Count(c => c.Value < CoarseSubSecondBoundary);

			valueBelow.ShouldBe(1);

			var valueEqual = cte.Count(c => c.Value == CoarseSubSecondBoundary);

			valueEqual.ShouldBe(0);
		}

		sealed class ShiftHourConverter() : ValueConverter<DateTime, DateTime>(v => v.AddHours(-1), v => v.AddHours(1), false);
		sealed class ShiftDayConverter () : ValueConverter<DateTime, DateTime>(v => v.AddDays(-1),  v => v.AddDays(1),  false);

		[Table]
		sealed class CoarseConvertedRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.DateTime), ValueConverter(ConverterType = typeof(ShiftHourConverter))]
			public DateTime Value { get; set; }

			[Column(DataType = DataType.Date), ValueConverter(ConverterType = typeof(ShiftDayConverter))]
			[Column(Configuration = ProviderName.ClickHouse, DataType = DataType.Date32)]
			public DateTime Day { get; set; }
		}

		static readonly DateTime CoarseConvertedDay = CoarseValue.Date;

		/// <summary>
		/// A value compared with an aggregate over a coarse converted column still goes through the column's converter.
		/// </summary>
		[Test]
		public void CoarseConvertedAggregateComparedWithValue([DataSources] string context)
		{
			var value = CoarseValue;
			var day   = CoarseConvertedDay;

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[] { new CoarseConvertedRow { Id = 1, Value = value, Day = day } });

			var stored = t
				.Select(r => r.Value)
				.Single();

			stored.ShouldBe(value);

			var column = t.Count(r => r.Value == value);

			column.ShouldBe(1);

			var maxValueParameter = t
				.GroupBy(r => r.Id)
				.Where(g => g.Max(r => r.Value) == value)
				.Count();

			maxValueParameter.ShouldBe(1);

			var maxValueLiteral = t
				.GroupBy(r => r.Id)
				.Where(g => g.Max(r => r.Value) == CoarseValue)
				.Count();

			maxValueLiteral.ShouldBe(1);

			var minDayParameter = t
				.GroupBy(r => r.Id)
				.Where(g => g.Min(r => r.Day) == day)
				.Count();

			minDayParameter.ShouldBe(1);

			var minDayLiteral = t
				.GroupBy(r => r.Id)
				.Where(g => g.Min(r => r.Day) == CoarseConvertedDay)
				.Count();

			minDayLiteral.ShouldBe(1);

			var values = new[] { value };

			var maxValueCaptured = t
				.GroupBy(r => r.Id)
				.Where(g => values.Contains(g.Max(r => r.Value)))
				.Count();

			maxValueCaptured.ShouldBe(1);
		}

		/// <summary>
		/// LAG over a converted column reads the column's values through its converter, and its default as written.
		/// </summary>
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Ydb, TestProvName.AllMariaDB, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLagDefault)]
		public void LagWithDefaultOverAConvertedColumn([SupportsAnalyticFunctionsContext] string context)
		{
			var fallback = CoarseValue.AddDays(-7);

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[]
			{
				new CoarseConvertedRow { Id = 1, Value = CoarseValue,             Day = CoarseConvertedDay },
				new CoarseConvertedRow { Id = 2, Value = CoarseValue.AddHours(1), Day = CoarseConvertedDay },
			});

			var lagged = t
				.OrderBy(r => r.Id)
				.Select(r => Sql.Window.Lag(r.Value, 1, fallback, w => w.OrderBy(r.Id)))
				.ToArray();

			lagged.ShouldBe([fallback, CoarseValue]);
		}

		[Test]
		// PostgreSQL 9.4+ (make_timestamp)
		public void NewDateTime3([DataSources(TestProvName.AllPostgreSQL93Minus)] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in from p in Types select new DateTime(p.DateTimeValue.Year, 10, 1, 20, 35, 44) where t.Month == 10 select t,
					from t in from p in db.Types select new DateTime(p.DateTimeValue.Year, 10, 1, 20, 35, 44) where t.Month == 10 select t);
		}

		[Test]
		// PostgreSQL 9.4+ (make_timestamp)
		public void NewDateTime4([DataSources(TestProvName.AllPostgreSQL93Minus)] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from p in Types select new DateTime(p.DateTimeValue.Year, 10, 1, 20, 35, 44),
					from p in db.Types select new DateTime(p.DateTimeValue.Year, 10, 1, 20, 35, 44));
		}

		[Test]
		// PostgreSQL 9.4+ (make_timestamp)
		public void NewDateTime5([DataSources(TestProvName.AllPostgreSQL93Minus)] string context)
		{
			using var db = GetDataContext(context);
				AreEqual(
				from t in from p in Types select new DateTime(p.DateTimeValue.Year + 1, 10, 1) where t.Month == 10 select t,
					from t in from p in db.Types select new DateTime(p.DateTimeValue.Year + 1, 10, 1) where t.Month == 10 select t);
		}

#endregion

		#region DateAddViaTimeSpan

		static TimeSpan?[] TimespansForTest()
		{
			return new TimeSpan?[]
			{
//				TimeSpan.FromMilliseconds(1),
				TimeSpan.FromHours(1),
				TimeSpan.FromMinutes(61),
				TimeSpan.FromMinutes(120),
				TimeSpan.FromSeconds(61),
				TimeSpan.FromHours(24),
				TimeSpan.FromHours(24) + TimeSpan.FromSeconds(1),
				null
			};
		}

		// The same values without the null. Both AddTimeSpan tests are split on it because their gates disagree
		// across it: for DateTimeAddTimeSpan, Access, MySQL and SQLite pass the null case and fail the rest; for
		// DateTimeOffsetAddTimeSpan, MySQL does the same while Oracle fails only the null case.
		static TimeSpan?[] TimespansForTestNonNull()
		{
			return TimespansForTest().Where(_ => _ != null).ToArray();
		}

		class DateTypes
		{
			[Column(CanBeNull = false, IsPrimaryKey = true)]
			public int Id { get; set; }

			[Column(DataType = DataType.DateTime, CanBeNull = false)]
			public DateTime DateTime { get; set; }
			[Column(DataType = DataType.DateTime, CanBeNull = true)]
			public DateTime? DateTimeNullable { get; set; }

			[Column(DataType = DataType.DateTime2, CanBeNull = false)]
			[Column(DataType = DataType.DateTime, CanBeNull = false, Configuration = ProviderName.AccessAceOdbc)]
			[Column(DataType = DataType.DateTime, CanBeNull = false, Configuration = ProviderName.AccessJetOdbc)]
			public DateTime DateTime2 { get; set; }

			[Column(DataType = DataType.DateTime2, CanBeNull = true)]
			[Column(DataType = DataType.DateTime, CanBeNull = true, Configuration = ProviderName.AccessAceOdbc)]
			[Column(DataType = DataType.DateTime, CanBeNull = true, Configuration = ProviderName.AccessJetOdbc)]
			public DateTime? DateTime2Nullable { get; set; }

			public static DateTypes[] Seed()
			{
				return new DateTypes[]
				{
					new DateTypes
					{
						Id = 1,
						DateTime = TestData.DateTime,
						DateTimeNullable = TestData.DateTime,
						DateTime2 = TestData.DateTime,
						DateTime2Nullable = TestData.DateTime,
					},
					new DateTypes
					{
						Id = 2,
						DateTime = TestData.DateTime,
						DateTimeNullable = null,
						DateTime2 = TestData.DateTime,
						DateTime2Nullable = null,
					},
				};
			}
		}

		class DateTypesOffset
		{
			[Column(CanBeNull = false, IsPrimaryKey = true)]
			public int Id { get; set; }

			[Column(DataType = DataType.DateTimeOffset, CanBeNull = false)]
			public DateTimeOffset DateTimeOffset { get; set; }

			[Column(DataType = DataType.DateTimeOffset, CanBeNull = true)]
			public DateTimeOffset? DateTimeOffsetNullable { get; set; }

			public static DateTypesOffset[] Seed()
			{
				return new DateTypesOffset[]
				{
					new DateTypesOffset
					{
						Id = 1,
						DateTimeOffset = TestData.DateTimeOffset,
						DateTimeOffsetNullable = TestData.DateTimeOffset,
					},
					new DateTypesOffset
					{
						Id = 2,
						DateTimeOffset = TestData.DateTimeOffset,
						DateTimeOffsetNullable = null,
					},
				};
			}
		}

		// Split on the null value, measured rather than assumed: with a null interval Access, MySQL and SQLite all
		// pass, so gating them there marked working cases as failing. The two arms also differ in kind on SQL
		// Server - the null one produces only the server's type-mismatch, while the non-null one adds a
		// client-side out-of-bounds TIME, which is why only the non-null arm declares nothing for it.
		[ActiveIssue(Configuration = TestProvName.AllSqlServer,
			Details = "no-declaration: two unrelated failures over the same providers - the server's \"data types datetime and time are incompatible\" and the client's \"TIME value is out-of-bounds\" - and no Configuration separates them.")]
		[ActiveIssue(Configuration = TestProvName.AllAccessOleDb,
			Details = "no-declaration: two unrelated failures - a column-mapping error and the provider failing to determine an Int16 - over the same two providers.")]
		[ActiveIssue(Configuration = TestProvName.AllAccessOdbc, ErrorTypeName = "LinqToDB.Common.LinqToDBConvertException",
			ErrorMessage = "Cannot convert value", Details = "no-issue: Access ODBC returns the sum as a Double the mapper will not take as a DateTime.")]
		[ActiveIssue(Configurations = [TestProvName.AllMySqlConnector, TestProvName.AllMySqlData], ErrorTypeName = "LinqToDB.Common.LinqToDBConvertException",
			ErrorMessage = "Cannot convert value", Details = "no-issue: MySQL returns the sum as a numeric the mapper will not take as a DateTime.")]
		[ActiveIssue(Configuration = TestProvName.AllFirebird, ErrorTypeName = "FirebirdSql.Data.FirebirdClient.FbException",
			ErrorMessage = "Dynamic SQL Error", Details = "no-issue: the server rejects the addition.")]
		[ActiveIssue(Configuration = TestProvName.AllClickHouse, ErrorTypeName = "LinqToDB.LinqToDBException",
			ErrorMessage = "Cannot infer type name from (System.DateTime", Details = "no-issue: no parameter type for the interval, so nothing is sent.")]
		// SkipForLinqService because the test body returns early for remote SQLite, so those cases pass trivially.
		[ActiveIssue(Configuration = TestProvName.AllSQLiteClassic, SkipForLinqService = true, ErrorTypeName = "System.InvalidCastException",
			ErrorMessage = "Unable to cast object of type 'System.TimeSpan'", Details = "no-issue: the Classic driver cannot bind the interval at all.")]
		[ActiveIssue(Configuration = TestProvName.AllSybase, ErrorTypeName = "AdoNetCore.AseClient.AseException",
			ErrorMessage = "Invalid operator for datatype op: ADD", Details = "no-issue: the server rejects the addition.")]
		[ActiveIssue(Configuration = TestProvName.AllDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception",
			ErrorMessage = "SQL0402N{0}The data type of an operand of an arithmetic function or operation", Details = "no-issue: the server rejects the addition.")]
		[ActiveIssue(Configuration = TestProvName.AllInformix, ErrorTypeName = "IBM.Data.Db2.DB2Exception",
			ErrorMessage = "Intervals or datetimes are incompatible for the operation.", Details = "no-issue: the server rejects the addition.")]
		[ActiveIssue(Configuration = TestProvName.AllSapHana, ErrorMessage = "TIMESTAMP and PARAMETER are invalid for addition operator",
			Details = "no-issue: the server rejects the addition. Type-less because the ODBC and native drivers raise their own.")]
		[ActiveIssue(Configuration = ProviderName.SqlCe, ErrorTypeName = "System.ArgumentException",
			ErrorMessage = "No mapping exists from DbType Time to a known", Details = "no-issue: SqlCe has no Time parameter type.")]
		[Test(Description = "https://github.com/linq2db/linq2db/pull/2718")]
		public void DateTimeAddTimeSpan([DataSources(ProviderName.SQLiteMS)] string context, [ValueSource(nameof(TimespansForTestNonNull))] TimeSpan? ts)
		{
			DateTimeAddTimeSpanCore(context, ts);
		}

		// The null arm: Access, MySQL and SQLite are absent because they pass it, and SQL Server declares its one
		// failure because the client-side TIME check never fires without an interval.
		[ActiveIssue(Configuration = TestProvName.AllSqlServer2012Plus,
			ErrorMessage = "The data types datetime and time are incompatible in the add operator.",
			Details = "no-issue: message-only, the two SqlClient packages raising their own.")]
		[ActiveIssue(Configuration = TestProvName.AllSqlServer2005, ErrorTypeName = "System.ArgumentException",
			ErrorMessage = "The version of SQL Server in use does not support datatype 'time'.",
			Details = "no-issue: 2005 has no TIME at all, so the client refuses the parameter before the server sees the add.")]
		[ActiveIssue(Configuration = TestProvName.AllSqlServer2008,
			ErrorMessage = "Operand data type datetime2 is invalid for add operator.",
			Details = "no-issue: 2008 takes the parameter and the server names datetime2 rather than time.")]
		[ActiveIssue(Configuration = TestProvName.AllFirebird, ErrorTypeName = "FirebirdSql.Data.FirebirdClient.FbException",
			ErrorMessage = "Dynamic SQL Error", Details = "no-issue: as the non-null arm.")]
		[ActiveIssue(Configuration = TestProvName.AllClickHouse, ErrorTypeName = "LinqToDB.LinqToDBException",
			ErrorMessage = "Cannot infer type name from (System.DateTime", Details = "no-issue: as the non-null arm.")]
		[ActiveIssue(Configuration = TestProvName.AllSybase, ErrorTypeName = "AdoNetCore.AseClient.AseException",
			ErrorMessage = "Invalid operator for datatype op: ADD", Details = "no-issue: as the non-null arm.")]
		[ActiveIssue(Configuration = TestProvName.AllDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception",
			ErrorMessage = "SQL0402N{0}The data type of an operand of an arithmetic function or operation", Details = "no-issue: as the non-null arm.")]
		[ActiveIssue(Configuration = TestProvName.AllInformix, ErrorTypeName = "IBM.Data.Db2.DB2Exception",
			ErrorMessage = "A syntax error has occurred.", Details = "no-issue: Informix words the null case differently from the non-null one.")]
		[ActiveIssue(Configuration = TestProvName.AllSapHana, ErrorMessage = "TIMESTAMP and PARAMETER are invalid for addition operator",
			Details = "no-issue: as the non-null arm.")]
		[ActiveIssue(Configuration = ProviderName.SqlCe, ErrorTypeName = "System.ArgumentException",
			ErrorMessage = "No mapping exists from DbType Time to a known", Details = "no-issue: as the non-null arm.")]
		[ActiveIssue(Configuration = TestProvName.AllOracle,
			ErrorMessage = "ORA-30087: Adding two datetime values is not allowed",
			Details = "no-issue: without an interval both operands are datetimes and the server rejects the addition - the same refusal DateTimeOffsetAddTimeSpanNull gets. Type-less because the managed and Devart drivers raise their own.")]
		[Test(Description = "https://github.com/linq2db/linq2db/pull/2718")]
		public void DateTimeAddTimeSpanNull([DataSources(ProviderName.SQLiteMS)] string context)
		{
			DateTimeAddTimeSpanCore(context, null);
		}

		void DateTimeAddTimeSpanCore(string context, TimeSpan? ts)
		{
			// something wrong with retrieving DateTime values for SQLite
			if (context.IsAnyOf(TestProvName.AllSQLite) && context.IsRemote())
				return;

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(DateTypes.Seed());

				var query =
					from t in table
					select new
					{
						Id = t.Id,

						DateTime = t.DateTime + ts,
						DateTimeNullable = t.DateTimeNullable + ts,
						DateTime2 = t.DateTime2 + ts,
						DateTime2Nullable = t.DateTime2Nullable + ts,

						M_DateTime = t.DateTime - ts,
						M_DateTimeNullable = t.DateTimeNullable - ts,
						M_DateTime2 = t.DateTime2 - ts,
						M_DateTime2Nullable = t.DateTime2Nullable - ts,

						C_DateTime = ts == null ? null : t.DateTime + Sql.ToSql(ts),
						C_DateTimeNullable = ts == null ? null : t.DateTimeNullable + Sql.ToSql(ts),
						C_DateTime2 = ts == null ? null : t.DateTime2 + Sql.ToSql(ts),
						C_DateTime2Nullable = ts == null ? null : t.DateTime2Nullable + Sql.ToSql(ts),
					};

				var concated = query.Concat(query);

				AssertQuery(concated);
			}

		sealed class LockedUser
		{
			[PrimaryKey] public int Id { get; set; }

			public DateTime LockedAt { get; set; }
		}

		// SQLite Classic is out: the driver cannot bind a TimeSpan parameter at all (see DateTimeAddTimeSpan).
		[ActiveIssue(6408, Configuration = ProviderName.SQLiteMS, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[2]{1}but was",
			Details = "date + captured TimeSpan is rendered as a plain + and the predicate matches every row; measured on SQLite.MS.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6408")]
		// SQLite.MS: date + TimeSpan renders a plain +, which SQLite coerces to numbers; Classic cannot bind TimeSpan, DuckDB is the control
		public void DateTimeAddCapturedTimeSpanInComparison([IncludeDataSources(ProviderName.SQLiteMS, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(new[]
			{
				new LockedUser { Id = 1, LockedAt = new DateTime(2026, 5, 4, 12, 0, 0) },
				new LockedUser { Id = 2, LockedAt = new DateTime(2026, 5, 4, 11, 0, 0) },
			});

			var lockout = TimeSpan.FromMinutes(15);
			var now     = new DateTime(2026, 5, 4, 12, 10, 0);

			var captured =
				from u in tb
				where u.LockedAt + lockout <= now
				orderby u.Id
				select u.Id;

			var constant =
				from u in tb
				where u.LockedAt + TimeSpan.FromMinutes(15) <= now
				orderby u.Id
				select u.Id;

			var shifted =
				from u in tb
				orderby u.Id
				select Sql.AsSql(u.LockedAt + lockout);

			var capturedResult = captured.ToArray();
			var constantResult = constant.ToArray();
			var shiftedResult  = shifted.ToArray();

			capturedResult.ShouldBe(new[] { 2 });
			constantResult.ShouldBe(new[] { 2 });
			shiftedResult.ShouldBe(new[]
			{
				new DateTime(2026, 5, 4, 12, 15, 0),
				new DateTime(2026, 5, 4, 11, 15, 0),
			});
		}

		// Split on the null value, measured rather than assumed: MySQL passes the null arm and fails every other
		// interval, Oracle does the reverse, and SQL Server produces one failure on the null arm and two on the
		// other. [ActiveIssue] cannot target a [ValueSource] argument, so one attribute set cannot say all that.
		//
		// The non-null arm is where SQL Server's two unrelated failures land - the server rejecting datetimeoffset
		// arithmetic, and the client refusing an out-of-bounds TIME - and the axis dividing them is the interval
		// value, so this half declares nothing for it.
		[ActiveIssue(Configuration = TestProvName.AllSqlServer,
			Details = "no-declaration: two unrelated failures over the same providers - \"Operand data type datetimeoffset is invalid for add operator\" from the server for the sub-day intervals, and \"TIME value is out-of-bounds\" from the client for the two 24h ones - and the attribute cannot target the value that divides them.")]
		[ActiveIssue(Configuration = TestProvName.AllClickHouse, ErrorTypeName = "LinqToDB.LinqToDBException",
			ErrorMessage = "Cannot infer type name from (System.DateTimeOffset, DateTimeOffset)",
			Details = "no-issue: ClickHouse has no parameter type for the offset, so the query is never sent.")]
		[ActiveIssue(Configuration = TestProvName.AllMySqlConnector, ErrorTypeName = "LinqToDB.Common.LinqToDBConvertException",
			ErrorMessage = "Mapping of column",
			Details = "no-issue: MySQL accepts the query and fails reading the result back. MySql.Data is excluded from the data sources, so MySqlConnector and MariaDB are the whole reachable set.")]
		[Test(Description = "https://github.com/linq2db/linq2db/pull/2718")]
		public void DateTimeOffsetAddTimeSpan(
			[DataSources(
				TestProvName.AllAccess,
				TestProvName.AllFirebird,
				TestProvName.AllSQLite,
				TestProvName.AllSqlServer2005,
				ProviderName.DB2,
				TestProvName.AllInformix,
				TestProvName.AllSapHana,
				TestProvName.AllSybase,
				TestProvName.AllMySqlData, // TODO: mysql.data doesn't support DateTimeOffset
				ProviderName.SqlCe)]
			string context,
			[ValueSource(nameof(TimespansForTestNonNull))] TimeSpan? ts)
		{
			DateTimeOffsetAddTimeSpanCore(context, ts);
		}

		// The null arm: MySQL is absent because it passes it, Oracle is present because it fails only here - with
		// an interval the addition is a datetime plus an interval, which the server takes - and SQL Server can
		// declare its single failure, the client-side TIME check never firing without an interval.
		[ActiveIssue(Configuration = TestProvName.AllSqlServer,
			ErrorMessage = "Operand data type datetimeoffset is invalid for add operator.",
			Details = "no-issue: message-only, the two SqlClient packages and the WCF transport each raising their own.")]
		[ActiveIssue(Configuration = TestProvName.AllClickHouse, ErrorTypeName = "LinqToDB.LinqToDBException",
			ErrorMessage = "Cannot infer type name from (System.DateTimeOffset, DateTimeOffset)",
			Details = "no-issue: as the non-null arm.")]
		[ActiveIssue(Configuration = TestProvName.AllOracle,
			ErrorMessage = "ORA-30087: Adding two datetime values is not allowed",
			Details = "no-issue: without an interval both operands are datetimes and the server rejects the addition. Type-less because the managed and Devart drivers raise their own.")]
		[Test(Description = "https://github.com/linq2db/linq2db/pull/2718")]
		public void DateTimeOffsetAddTimeSpanNull(
			[DataSources(
				TestProvName.AllAccess,
				TestProvName.AllFirebird,
				TestProvName.AllSQLite,
				TestProvName.AllSqlServer2005,
				ProviderName.DB2,
				TestProvName.AllInformix,
				TestProvName.AllSapHana,
				TestProvName.AllSybase,
				TestProvName.AllMySqlData, // TODO: mysql.data doesn't support DateTimeOffset
				ProviderName.SqlCe)]
			string context)
		{
			DateTimeOffsetAddTimeSpanCore(context, null);
		}

		void DateTimeOffsetAddTimeSpanCore(string context, TimeSpan? ts)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(DateTypesOffset.Seed());

				var query =
					from t in table
					select new
					{
						Id = t.Id,

						DateTimeOffset = t.DateTimeOffset + ts,
						DateTimeOffsetNullable = t.DateTimeOffsetNullable + ts,

						M_DateTimeOffset = t.DateTimeOffset - ts,
						M_DateTimeOffsetNullable = t.DateTimeOffsetNullable - ts,

						C_DateTimeOffset = t.DateTimeOffset + Sql.ToSql(ts),
						C_DateTimeOffsetNullable = t.DateTimeOffsetNullable + Sql.ToSql(ts),
					};

				var concated = query.Concat(query);

				AssertQuery(concated);
			}

		#endregion

		[Test]
		[NoBaselines("Server-side date generation test")]
		public void GetDateTest1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var dates =
				from v in db.Parent
					join s in db.Child on v.ParentID equals s.ParentID
				where v.Value1 > 0
				select Sql.GetDate().Date;

			var countByDates =
				from v in dates
				group v by v into g
				select new { g.Key, Count = g.Count() };

			var _ = countByDates.Take(5).ToList();
		}

		[Test]
		public void GetDateTest2([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var dates =
				from v in db.Parent
					join s in db.Child on v.ParentID equals s.ParentID
				where v.Value1 > 0
				select Sql.CurrentTimestamp.Date;

			var countByDates =
				from v in dates
				group v by v into g
				select new { g.Key, Count = g.Count() };

			_ = countByDates.Take(5).ToList();
		}

		[Test]
		public void DateTimeSum(
			[DataSources(
				TestProvName.AllInformix,
				TestProvName.AllMySql,
				TestProvName.AllSQLite,
				TestProvName.AllNativeAccess)]
			string context)
		{
			using var db = GetDataContext(context);

			AreEqual(
				from t in Types
				group t by t.ID into g
				select new
				{
					ID              = g.Key,
					Count           = g.Count(),
					Duration        = g.Sum(x => Sql.DateDiff(Sql.DateParts.Millisecond, x.DateTimeValue, x.DateTimeValue.AddDays(1)))!.Value,
					HasDuration     = g.Sum(x => Sql.DateDiff(Sql.DateParts.Millisecond, x.DateTimeValue, x.DateTimeValue.AddDays(1))).HasValue,
					LongestDuration = g.Max(x => Sql.DateDiff(Sql.DateParts.Millisecond, x.DateTimeValue, x.DateTimeValue.AddDays(1))!.Value),
				},
				from t in db.Types
				group t by t.ID into g
				select new
				{
					ID              = g.Key,
					Count           = g.Count(),
					Duration        = g.Sum(x => Sql.DateDiff(Sql.DateParts.Millisecond, x.DateTimeValue, x.DateTimeValue.AddDays(1)))!.Value,
					HasDuration     = g.Sum(x => Sql.DateDiff(Sql.DateParts.Millisecond, x.DateTimeValue, x.DateTimeValue.AddDays(1))).HasValue,
					LongestDuration = g.Max(x => Sql.DateDiff(Sql.DateParts.Millisecond, x.DateTimeValue, x.DateTimeValue.AddDays(1))!.Value),
				});
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1615")]
		public void DateAddDayWithCapturedDatePart([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var datePart = Sql.DateParts.Day;
			AreEqual(
				from t in Types select Sql.DateAdd(datePart, 5, t.DateTimeValue)!.Value.Date,
				from t in db.Types select Sql.AsSql(Sql.DateAdd(datePart, 5, t.DateTimeValue))!.Value.Date);
		}

		sealed class DateParameterRow
		{
			[PrimaryKey] public int Id { get; set; }

			public DateTime Dt { get; set; }
		}

		[ActiveIssue(6484, Configuration = TestProvName.AllDuckDB, ErrorTypeName = "DuckDB.NET.Data.DuckDBException", ErrorMessage = "Could not choose a best candidate function for the function call \"date_part(STRING_LITERAL, STRING_LITERAL)\"",
			Details = "a DateTime parameter in EXTRACT is bound untyped and DuckDB cannot resolve date_part; measured on DuckDB.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6484")]
		// DuckDB: a DateTime parameter in date_part or + INTERVAL stays untyped because the overloads differ, so binding fails; SQLite is the control
		public void DateTimeParameterInDatePartAndDateAdd([IncludeDataSources(true, TestProvName.AllDuckDB, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(new[] { new DateParameterRow { Id = 3, Dt = new DateTime(2020, 6, 1) } });

			var local = new DateTime(2020, 5, 17, 13, 45, 10);

			var query =
				from r in tb
				select new
				{
					Hour      = Sql.AsSql(Sql.DatePart(Sql.DateParts.Hour, local)),
					DateAdd   = Sql.AsSql(Sql.DateAdd(Sql.DateParts.Month, r.Id, local)),
					AddMonths = Sql.AsSql(local.AddMonths(r.Id)),
				};

			var result = query.Single();

			result.Hour.ShouldBe(13);
			result.DateAdd.ShouldBe(local.AddMonths(3));
			result.AddMonths.ShouldBe(local.AddMonths(3));

			var matched = tb
				.Where(r => local.AddMonths(r.Id) > r.Dt)
				.Count();

			matched.ShouldBe(1);
		}

		[Table]
		sealed class TimeSpanHoursTable
		{
			[PrimaryKey] public int Id { get; set; }
			[Column(DataType = DataType.Date)] public DateTime? Date { get; set; }
			[Column(DataType = DataType.Time)] public TimeSpan? Time { get; set; }

			public static readonly TimeSpanHoursTable[] Data =
			[
				new TimeSpanHoursTable() { Id = 1 },
				new TimeSpanHoursTable() { Id = 2, Date = TestData.Date },
				new TimeSpanHoursTable() { Id = 3, Date = TestData.Date, Time = TestData.TimeOfDay },
			];
		}

		[ActiveIssue(2950, ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "The LINQ expression 'x.Time.Value.Hours' could not be converted to SQL.",
			Details = "the Hours component of a TimeSpan is not translated on PostgreSQL - #2950's subject.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2950")]
		public void TimeSpanHoursComponent([IncludeDataSources(true, TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(TimeSpanHoursTable.Data);

			var query = from x in tb
						where x.Time!.Value.Hours >= 0
						select new
						{
							Output = x.Time!.Value.Hours
						};

			var result = query.ToArray();

			Assert.That(result, Has.Length.EqualTo(1));
			Assert.That(result[0].Output, Is.EqualTo(TestData.TimeOfDay.Hours));
		}

		// Short name: Oracle 11 (30) and Firebird <= 3 (31) cap identifier length; the 32-char class name overflows both.
		/// <summary>
		/// Providers whose lowering expresses an elapsed date difference in SQL. One name to add as each gains
		/// support - the three tests below read it in opposite directions, so they cannot drift apart.
		/// </summary>
		const string ElapsedDifferenceProviders =
			TestProvName.AllSqlServer         + "," +
			TestProvName.AllPostgreSQL        + "," +
			TestProvName.AllSQLite            + "," +
			TestProvName.AllMySql             + "," +
			TestProvName.AllDuckDB            + "," +
			ProviderName.SqlCe                + "," +
			TestProvName.AllFirebird          + "," +
			TestProvName.AllClickHouse        + "," +
			TestProvName.AllSapHana           + "," +
			TestProvName.AllSybase            + "," +
			TestProvName.AllOracle            + "," +
			TestProvName.AllDB2               + "," +
			TestProvName.AllYdb               + "," +
			TestProvName.AllAccessLibRed;

		[Table("NullableDateTimeSub")]
		sealed class NullableDateTimeSubtractionTable
		{
			[PrimaryKey]
			public int Id { get; set; }

			// No explicit data type: the two values are whole hours apart, so each provider's own default for
			// DateTime carries them, and DateTime2 is not a type Access ODBC or ClickHouse can be handed at all.
			[Column(CanBeNull = false)]
			public DateTime StartedOn { get; set; }

			[Column(CanBeNull = true)]
			public DateTime? FinishedOn { get; set; }

			public static readonly NullableDateTimeSubtractionTable[] Data =
			[
				new() { Id = 1, StartedOn = TestData.DateTime, FinishedOn = TestData.DateTime.AddHours(2) },
				new() { Id = 2, StartedOn = TestData.DateTime, FinishedOn = null },
			];
		}

		[Test]
		public void NullableDateTimeSubtractionProjectionTest([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NullableDateTimeSubtractionTable.Data);

			var result =
				(
					from t in tb
					orderby t.Id
					select new
					{
						Time = t.FinishedOn - t.StartedOn,
					})
				.ToArray();

			result.Length.ShouldBe(2);
			result[0].Time.ShouldNotBeNull();
			result[0].Time!.Value.TotalHours.ShouldBeInRange(1.9, 2.1);
			result[1].Time.ShouldBeNull();

			// Where the provider can express the elapsed interval it is free to compute it server-side, so the
			// contract this test pins is the value. Where it cannot, the subtraction must still not leak into SQL -
			// the value has to come from .NET - and that is what the guard below keeps honest.
			AssertSubtractionStaysClientSide(context, db, "DateTime");
		}

		/// <summary>
		/// Asserts the subtraction was not emitted, on a provider that has no lowering for it.
		/// </summary>
		/// <remarks>
		/// Both column names appear in the SQL either way, since the client-side path still has to read them, so
		/// what is looked for is a subtraction <em>between</em> them. The pattern only catches the operands in the
		/// written order - which is the order the builder emits - and stops at a comma so a function call taking
		/// both dates as arguments does not read as one.
		/// </remarks>
		static void AssertSubtractionStaysClientSide(string context, IDataContext db, string valueType)
		{
			if (context.IsRemote() || context.IsAnyOf(ElapsedDifferenceProviders) || db is not DataConnection dc)
				return;

			Regex.IsMatch(dc.LastQuery!, @"FinishedOn[^,]*-[^,]*StartedOn", RegexOptions.IgnoreCase)
				.ShouldBeFalse($"{valueType} subtraction must not appear in SQL — it is evaluated client-side in .NET");
		}

		// Forced server-side on a provider that has no lowering for date subtraction. The excluded set is the
		// providers that do have one - one name to move as each gains support, rather than a list of the rest.
		[ThrowsCannotBeConverted]
		[Test]
		public void NullableDateTimeSubtractionProjectionSqlTest(
			[DataSources(ElapsedDifferenceProviders)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NullableDateTimeSubtractionTable.Data);

			var query =
				from t in tb
				orderby t.Id
				select new
				{
					Time = Sql.AsSql(t.FinishedOn - t.StartedOn),
				};

			_ = query.ToArray();
		}

		[Test]
		public void NullableDateTimeSubtractionProjectionServerSideTest(
			[IncludeDataSources(true, ElapsedDifferenceProviders)] string context)
		{
			// The same query on a provider that does translate it. Sql.AsSql forces the server side, so this
			// fails outright rather than quietly falling back if the lowering ever stops working.
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NullableDateTimeSubtractionTable.Data);

			var result =
				(
					from t in tb
					orderby t.Id
					select new
					{
						Time = Sql.AsSql(t.FinishedOn - t.StartedOn),
					})
				.ToArray();

			result.Length.ShouldBe(2);
			result[0].Time.ShouldNotBeNull();
			result[0].Time!.Value.TotalHours.ShouldBeInRange(1.9, 2.1);
			result[1].Time.ShouldBeNull();
		}

		// Short name: Oracle 11 caps identifiers at 30 chars.
		[Table("NullableDtOffsetSub")]
		sealed class NullableDateTimeOffsetSubtractionTable
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.DateTimeOffset, CanBeNull = false)]
			public DateTimeOffset StartedOn { get; set; }

			[Column(DataType = DataType.DateTimeOffset, CanBeNull = true)]
			public DateTimeOffset? FinishedOn { get; set; }

			public static readonly NullableDateTimeOffsetSubtractionTable[] Data =
			[
				new() { Id = 1, StartedOn = TestData.DateTimeOffset, FinishedOn = TestData.DateTimeOffset.AddHours(2) },
				new() { Id = 2, StartedOn = TestData.DateTimeOffset, FinishedOn = null },
			];
		}

		[Test]
		public void NullableDateTimeOffsetSubtractionProjectionTest([DataSources(TestProvName.AllAccess, TestProvName.AllFirebird, TestProvName.AllSQLite, TestProvName.AllSqlServer2005, ProviderName.DB2, TestProvName.AllInformix, TestProvName.AllSapHana, TestProvName.AllSybase, TestProvName.AllMySqlData, ProviderName.SqlCe, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NullableDateTimeOffsetSubtractionTable.Data);

			var result =
				(
					from t in tb
					orderby t.Id
					select new
					{
						Time = t.FinishedOn - t.StartedOn,
					})
				.ToArray();

			result.Length.ShouldBe(2);
			result[0].Time.ShouldNotBeNull();
			result[0].Time!.Value.TotalHours.ShouldBeInRange(1.9, 2.1);
			result[1].Time.ShouldBeNull();

			AssertSubtractionStaysClientSide(context, db, "DateTimeOffset");
		}

		[Test]
		public void NullableDateTimeOffsetSubtractionProjectionServerSideTest(
			[IncludeDataSources(true, TestProvName.AllSqlServer2016Plus, TestProvName.AllPostgreSQL)] string context)
		{
			// Sql.AsSql forces the server side, so this fails outright rather than quietly falling back if the
			// lowering ever stops working. There is no Sql.AsSql counterpart for the providers that cannot express
			// it, because the throw comes from the same builder method the DateTime overload already covers.
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NullableDateTimeOffsetSubtractionTable.Data);

			var result =
				(
					from t in tb
					orderby t.Id
					select new
					{
						Time = Sql.AsSql(t.FinishedOn - t.StartedOn),
					})
				.ToArray();

			result.Length.ShouldBe(2);
			result[0].Time.ShouldNotBeNull();
			result[0].Time!.Value.TotalHours.ShouldBeInRange(1.9, 2.1);
			result[1].Time.ShouldBeNull();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1982")]
		[ThrowsCannotBeConverted(TestProvName.AllSqlServer2005)]
		public void TimeOfDayComparedToTimeSpanColumn([IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<TimeOfDayTable>())
			{
				db.GetTable<TimeOfDayTable>()
					.Where(_ => _.Time < _.DateTime.TimeOfDay)
					.Any();
			}
		}

		public class TimeOfDayTable
		{
			[Column(Configuration = ProviderName.ClickHouse, DataType = DataType.Int64)]
			public TimeSpan Time { get; set; }

			public DateTime DateTime { get; set; }
		}

		sealed class TimedVisit
		{
			[PrimaryKey] public int Id { get; set; }

			public DateTime MadeAt { get; set; }
		}

		[ActiveIssue(6372, Configuration = TestProvName.AllClickHouse, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[2, 3, 4]{1}but was",
			Details = "TimeOfDay (ticks) compared with a captured TimeSpan (INTERVAL SECOND) returns wrong rows; measured on ClickHouse.Driver and ClickHouse.Octonica.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6372")]
		// ClickHouse: TimeOfDay is ticks but a captured TimeSpan renders INTERVAL n SECOND; SQL Server 2022 is the control, SQLite compares TimeSpan wrongly
		public void TimeOfDayComparedWithCapturedTimeSpan([IncludeDataSources(true, TestProvName.AllClickHouse, TestProvName.AllSqlServer2022)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(new[]
			{
				new TimedVisit { Id = 1, MadeAt = new DateTime(2020, 1, 1, 8, 0, 0) },
				new TimedVisit { Id = 2, MadeAt = new DateTime(2020, 1, 1, 9, 0, 0) },
				new TimedVisit { Id = 3, MadeAt = new DateTime(2020, 1, 1, 12, 0, 0) },
				new TimedVisit { Id = 4, MadeAt = new DateTime(2020, 1, 1, 18, 0, 0) },
			});

			var opensAt = new TimeSpan(9, 0, 0);

			var capturedAtLeast =
				from v in tb
				where v.MadeAt.TimeOfDay >= opensAt
				orderby v.Id
				select v.Id;

			var constantAtLeast =
				from v in tb
				where v.MadeAt.TimeOfDay >= new TimeSpan(9, 0, 0)
				orderby v.Id
				select v.Id;

			var capturedBefore =
				from v in tb
				where v.MadeAt.TimeOfDay < opensAt
				orderby v.Id
				select v.Id;

			var capturedEqual =
				from v in tb
				where v.MadeAt.TimeOfDay == opensAt
				orderby v.Id
				select v.Id;

			var capturedMirrored =
				from v in tb
				where opensAt <= v.MadeAt.TimeOfDay
				orderby v.Id
				select v.Id;

			var capturedAtLeastResult   = capturedAtLeast.ToArray();
			var constantAtLeastResult   = constantAtLeast.ToArray();
			var capturedBeforeResult    = capturedBefore.ToArray();
			var capturedEqualResult     = capturedEqual.ToArray();
			var capturedMirroredResult  = capturedMirrored.ToArray();

			capturedAtLeastResult.ShouldBe(new[] { 2, 3, 4 });
			constantAtLeastResult.ShouldBe(new[] { 2, 3, 4 });
			capturedBeforeResult.ShouldBe(new[] { 1 });
			capturedEqualResult.ShouldBe(new[] { 2 });
			capturedMirroredResult.ShouldBe(new[] { 2, 3, 4 });
		}

		sealed class TimeOfDayFractionRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.DateTime2)] public DateTime Stamp { get; set; }
			[Column(DataType = DataType.DateTime)]  public DateTime Plain { get; set; }
		}

		[ActiveIssue(6499, Configuration = TestProvName.AllOracle, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}12:00:00.5000000{1}but was",
			Details = "TimeOfDay of a TIMESTAMP drops the fraction of a second (TO_CHAR 'HH24:MI:SS'); measured on Oracle 11 managed.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6499")]
		// Oracle: TimeOfDay is TO_CHAR 'HH24:MI:SS', which drops the fraction and fails against a TimeSpan; SQL Server 2022 is the control
		public void TimeOfDayOfTimestampKeepsFractionAndComparesWithTimeSpan([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllSqlServer2022)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(new[]
			{
				new TimeOfDayFractionRow
				{
					Id    = 1,
					Stamp = new DateTime(2020, 1, 1, 12, 0, 0, 500),
					Plain = new DateTime(2020, 1, 1, 12, 0, 0),
				},
			});

			var stampTime =
				from r in tb
				select Sql.AsSql(r.Stamp.TimeOfDay);

			var stampResult = stampTime.Single();

			stampResult.ShouldBe(new TimeSpan(0, 12, 0, 0, 500));

			var noon = new TimeSpan(12, 0, 0);

			var plainMatches =
				from r in tb
				where r.Plain.TimeOfDay == noon
				select r.Id;

			var plainMatchesResult = plainMatches.ToArray();

			plainMatchesResult.ShouldBe(new[] { 1 });
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3840")]
		public void DateAddMillisecondsFromTimeSpanProperties([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string configuration)
		{
			using var db = GetDataContext(
				configuration,
				new FluentMappingBuilder()
					.Entity<NotificationSchedule>()
						.HasTableName("Common_Topology_Locations")
						.Property(e => e.StartDateTime)
						.Property(e => e.PreNotification)
							.HasDataType(DataType.Int64)
						.Property(e => e.PreNotification2)
						.Property(e => e.PreNotification3)
						.Property(e => e.StrField)
					.Build()
					.MappingSchema);
			using var tbl = db.CreateLocalTable(new[]
			{
				new NotificationSchedule
				{
					StartDateTime    = TestData.DateTimeUtc,
					PreNotification  = TimeSpan.FromSeconds(2000),
					PreNotification2 = TimeSpan.FromSeconds(2000),
					PreNotification3 = TimeSpan.FromSeconds(2000),
					StrField         = TestData.Date,
				}
			});

			var qry =
				from t in db.GetTable<NotificationSchedule>()
				select new
				{
					StartDateTime         = t.StartDateTime,
					PreNotification       = t.PreNotification,
					NotificationDateTime  = Sql.DateAdd(Sql.DateParts.Millisecond, -1 * t.PreNotification!.Value.Milliseconds, t.StartDateTime),
					NotificationDateTime2 = Sql.DateAdd(Sql.DateParts.Millisecond, -1 * t.PreNotification2!.Value.Milliseconds, t.StartDateTime),
					NotificationDateTime3 = Sql.DateAdd(Sql.DateParts.Millisecond, -1 * t.PreNotification3.Milliseconds, t.StartDateTime),
					t.StrField!.Value.Day
				};

			_ = qry.ToList();
		}

		public class NotificationSchedule
		{
			public virtual DateTime? StartDateTime    { get; set; }
			public virtual TimeSpan? PreNotification  { get; set; }
			public virtual TimeSpan? PreNotification2 { get; set; }
			public virtual TimeSpan  PreNotification3 { get; set; }
			public virtual DateTime? StrField         { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/882")]
		public void YearModuloInAsSql([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in Types select t.DateTimeValue.Year % 7,
				from t in db.Types select Sql.AsSql(t.DateTimeValue.Year % 7));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/882")]
		public void MonthModuloInAsSql([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in Types select t.DateTimeValue.Month % 7,
				from t in db.Types select Sql.AsSql(t.DateTimeValue.Month % 7));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/882")]
		public void DayOfYearModuloInAsSql([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in Types select t.DateTimeValue.DayOfYear % 7,
				from t in db.Types select Sql.AsSql(t.DateTimeValue.DayOfYear % 7));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/882")]
		public void DayModuloInAsSql([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in Types select t.DateTimeValue.Day % 7,
				from t in db.Types select Sql.AsSql(t.DateTimeValue.Day % 7));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/882")]
		public void HourModuloInAsSql([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in Types select t.DateTimeValue.Hour % 7,
				from t in db.Types select Sql.AsSql(t.DateTimeValue.Hour % 7));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/882")]
		public void MinuteModuloInAsSql([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in Types select t.DateTimeValue.Minute % 7,
				from t in db.Types select Sql.AsSql(t.DateTimeValue.Minute % 7));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/882")]
		public void SecondModuloInAsSql([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in Types select t.DateTimeValue.Second % 7,
				from t in db.Types select Sql.AsSql(t.DateTimeValue.Second % 7));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/882")]
		public void MillisecondModuloInAsSql([DataSources(
				TestProvName.AllInformix, TestProvName.AllNativeAccess,
				TestProvName.AllSapHana, TestProvName.AllMySql)]
			string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in Types select t.DateTimeValue.Millisecond % 7,
				from t in db.Types select Sql.AsSql(t.DateTimeValue.Millisecond % 7));
		}
	}
}
