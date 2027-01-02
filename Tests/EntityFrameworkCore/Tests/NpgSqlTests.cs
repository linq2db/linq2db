using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

using LinqToDB.DataProvider.PostgreSQL;
using LinqToDB.EntityFrameworkCore.Tests.Models.NpgSqlEntities;

using Microsoft.EntityFrameworkCore;

using NodaTime;

using NUnit.Framework;

using Shouldly;

using Tests;

namespace LinqToDB.EntityFrameworkCore.Tests
{
	public class NpgSqlTests : ContextTestBase<NpgSqlEntitiesContext>
	{
		protected override NpgSqlEntitiesContext CreateProviderContext(string provider, DbContextOptions<NpgSqlEntitiesContext> options)
		{
			return new NpgSqlEntitiesContext(options);
		}

		protected override void OnDatabaseCreated(string provider, NpgSqlEntitiesContext context)
		{
			context.Database.ExecuteSqlRaw("create schema \"views\"");
			context.Database.ExecuteSqlRaw("create view \"views\".\"EventsView\" as select \"Name\" from \"Events\"");
		}

		[Test]
		public void TestFunctionsMapping([EFIncludeDataSources(TestProvName.AllPostgreSQL)] string provider)
		{
			using var db = CreateContext(provider);

			var date = TestData.DateTime;

			var query = db.Events.Where(e =>
					e.Duration.Contains(date) || e.Duration.LowerBound == date || e.Duration.UpperBound == date ||
					e.Duration.IsEmpty || e.Duration.Intersect(e.Duration).IsEmpty);

			var efResult = query.ToArray();
			var l2dbResult = query.ToLinqToDB().ToArray();

			var sql = query
				.ToLinqToDB()
				.ToSqlQuery()
				.Sql;

			// the call delimits its argument
			sql.ShouldContain("isempty(e.\"Duration\" * e.\"Duration\")", Case.Insensitive, sql);
		}

		// Npgsql's range operators are + (union), * (intersect) and - (except), which PostgreSQL groups by its own
		// precedence: a nested operator keeps the grouping of the LINQ expression
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6390")]
		public void NestedRangeOperatorsKeepTheirGrouping([EFIncludeDataSources(TestProvName.AllPostgreSQL)] string provider)
		{
			using var db = CreateContext(provider);

			var date = TestData.DateTime;

			var unionThenIntersect = db.Events
				.Where(e => e.Duration.Union(e.Duration).Intersect(e.Duration).Contains(date))
				.ToLinqToDB();

			var exceptOfUnion = db.Events
				.Where(e => e.Duration.Except(e.Duration.Union(e.Duration)).Contains(date))
				.ToLinqToDB();

			var unionOfExcept = db.Events
				.Where(e => e.Duration.Union(e.Duration.Except(e.Duration)).Contains(date))
				.ToLinqToDB();

			var unionOfUnion = db.Events
				.Where(e => e.Duration.Union(e.Duration.Union(e.Duration)).Contains(date))
				.ToLinqToDB();

			unionThenIntersect.ToArray();
			exceptOfUnion.ToArray();
			unionOfExcept.ToArray();
			unionOfUnion.ToArray();

			var unionThenIntersectSql = unionThenIntersect
				.ToSqlQuery()
				.Sql;

			var exceptOfUnionSql = exceptOfUnion
				.ToSqlQuery()
				.Sql;

			var unionOfExceptSql = unionOfExcept
				.ToSqlQuery()
				.Sql;

			var unionOfUnionSql = unionOfUnion
				.ToSqlQuery()
				.Sql;

			unionThenIntersectSql.ShouldContain("(e.\"Duration\" + e.\"Duration\") * e.\"Duration\"", Case.Sensitive, unionThenIntersectSql);
			exceptOfUnionSql.ShouldContain("e.\"Duration\" - (e.\"Duration\" + e.\"Duration\")", Case.Sensitive, exceptOfUnionSql);
			unionOfExceptSql.ShouldContain("e.\"Duration\" + (e.\"Duration\" - e.\"Duration\")", Case.Sensitive, unionOfExceptSql);
			unionOfUnionSql.ShouldContain("e.\"Duration\" + (e.\"Duration\" + e.\"Duration\")", Case.Sensitive, unionOfUnionSql);
		}
		// PostgreSQL reads && and || of two tsquery values at one level, left to right: an OR on the right of an AND
		// needs its brackets
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6390")]
		public void NestedTextSearchOperatorsKeepTheirGrouping([EFIncludeDataSources(TestProvName.AllPostgreSQL)] string provider)
		{
			using var db = CreateContext(provider);

			var query = db.Events
				.Where(e => EF.Functions
					.ToTsVector("simple", e.Name)
					.Matches(EF.Functions.ToTsQuery("fat").And(EF.Functions.ToTsQuery("cat").Or(EF.Functions.ToTsQuery("rat")))))
				.ToLinqToDB();

			query.ToArray();

			var sql = query
				.ToSqlQuery()
				.Sql;

			Regex
				.IsMatch(sql, @"to_tsquery\([^()]+\) && \(to_tsquery\([^()]+\) \|\| to_tsquery\([^()]+\)\)")
				.ShouldBeTrue(sql);
		}

		[Test]
		public void TestViewMapping([EFIncludeDataSources(TestProvName.AllPostgreSQL)] string provider)
		{
			using var db = CreateContext(provider);

			var query = db.Set<EventView>().Where(e => e.Name.StartsWith("any"));

			var efResult = query.ToArray();
			var l2dbResult = query.ToLinqToDB().ToArray();
		}

		[Test]
		public void TestArray([EFIncludeDataSources(TestProvName.AllPostgreSQL)] string provider)
		{
			using var db = CreateContext(provider);

			var guids = new Guid[] { Guid.Parse("271425b1-ebe8-400d-b71d-a6e47a460ae3"),
					Guid.Parse("b75de94e-6d7b-4c70-bfa1-f8639a6a5b35") };

			var query =
						from m in db.EntityWithArrays.ToLinqToDBTable()
						where Sql.Ext.PostgreSQL().Overlaps(m.Guids, guids)
						select m;

			query.ToArray();
		}

		[Test]
		public void TestConcurrencyToken([EFIncludeDataSources(TestProvName.AllPostgreSQL)] string provider)
		{
			using var db = CreateContext(provider);

			var toInsert = Enumerable.Range(1, 10)
				.Select(i => new EntityWithXmin { Value = string.Create(CultureInfo.InvariantCulture, $"Str{i}") })
				.ToArray();

			db.BulkCopy(toInsert);
		}

		[Test]
		public void TestUnnest([EFIncludeDataSources(TestProvName.AllPostgreSQL)] string provider)
		{
			using var db = CreateContext(provider);
			using var dc = db.CreateLinqToDBConnection();

			var guids = new Guid[] { Guid.Parse("271425b1-ebe8-400d-b71d-a6e47a460ae3"),
				Guid.Parse("b75de94e-6d7b-4c70-bfa1-f8639a6a5b35") };

			var query =
				from m in db.EntityWithArrays.ToLinqToDBTable()
				from g in dc.Unnest(m.Guids)
				where Sql.Ext.PostgreSQL().Overlaps(m.Guids, guids)
				select m;

			query.ToArray();
		}

		[Test]
		public void TestDateTimeKind([EFIncludeDataSources(TestProvName.AllPostgreSQL)] string provider, [Values] DateTimeKind kind)
		{
			using var db = CreateContext(provider);
			using var dc = db.CreateLinqToDBConnection();

			var dt  = new DateTime(TestData.DateTime.Ticks, kind);
			var dto = TestData.DateTimeOffset;
			var ins = Instant.FromDateTimeOffset(dto);
			var ldt = LocalDateTime.FromDateTime(TestData.DateTime);

			db.TimeStamps.Where(e => e.Timestamp1 == dt).ToLinqToDB().ToArray();
			db.TimeStamps.Where(e => e.Timestamp2 == ldt).ToLinqToDB().ToArray();
			db.TimeStamps.Where(e => e.TimestampTZ1 == dt).ToLinqToDB().ToArray();
			db.TimeStamps.Where(e => e.TimestampTZ2 == dto).ToLinqToDB().ToArray();
			db.TimeStamps.Where(e => e.TimestampTZ3 == ins).ToLinqToDB().ToArray();
		}

	}
}
