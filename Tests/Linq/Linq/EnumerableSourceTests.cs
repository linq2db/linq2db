using System;
using System.Collections.Generic;
using System.Linq;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public partial class EnumerableSourceTests : TestBase
	{
		[Test, QueryCacheTest]
		public void ApplyJoinArray(
			[IncludeDataSources(
				TestProvName.AllSqlServer2008Plus,
				TestProvName.AllPostgreSQL93Plus,
				TestProvName.AllOracle12Plus,
				TestProvName.AllMySqlWithApply)]
			string context, [Values(1, 2)] int iteration)
		{
			var doe = "Doe";
			using var db = GetDataContext(context);
			for (var i = 0; i < 2; i++)
			{
				if (i > 0)
					doe += i;

				var cacheMiss = db.Person.GetCacheMissCount();

				var q =
						from p in db.Person
						from n in new[] { p.FirstName, p.LastName, "John", doe }
						select n;

				var result = q.ToList();

				if (iteration > 1)
					db.Person.GetCacheMissCount().ShouldBe(cacheMiss);

				var expected =
						from p in Person
						from n in new[] { p.FirstName, p.LastName, "John", doe }
						select n;

				AreEqual(expected, result);
			}
		}

		[Test, QueryCacheTest]
		public void InnerJoinArray(
			[DataSources(TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllInformix)] string context, [Values(1, 2)] int iteration)
		{
			var doe = "Doe";
			using var db = GetDataContext(context);
			var cacheMiss = db.Person.GetCacheMissCount();

			var q =
					from p in db.Person
					join n in new[] { "Janet", "Doe", "John", doe }.AsQueryable() on p.LastName equals n
					select p;

			var result = q.ToList();

			if (iteration > 1)
				db.Person.GetCacheMissCount().ShouldBe(cacheMiss);

			var expected =
					from p in Person
					join n in new[] { "Janet", "Doe", "John", doe }.AsQueryable() on p.LastName equals n
					select p;

			AreEqual(expected, result);
		}

		[Test, QueryCacheTest]
		public void InnerJoinArray2(
			[DataSources(TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllInformix)] string context, [Values(1, 2)] int iteration)
		{
			var doe = "Doe";
			using var db = GetDataContext(context);
			var cacheMiss = db.Person.GetCacheMissCount();

			var q =
					from p in db.Person
					join n in new[] { "Janet", "Doe", "John", doe } on p.LastName equals n
					select p;

			var result = q.ToList();

			if (iteration > 1)
				db.Person.GetCacheMissCount().ShouldBe(cacheMiss);

			var expected =
					from p in Person
					join n in new[] { "Janet", "Doe", "John", doe } on p.LastName equals n
					select p;

			AreEqual(expected, result);
		}

		[Test, QueryCacheTest]
		public void InnerJoinArray3(
			[DataSources(TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllInformix)] string context, [Values(1, 2)] int iteration)
		{
			var doe = "Doe";

			using var db = GetDataContext(context);
			for (var i = 0; i < 2; i++)
			{
				if (i > 0)
					doe += i;

				var cacheMiss = db.Person.GetCacheMissCount();

				var q =
						from p in db.Person
						join n in new[] { "Janet", "Doe", "John", doe } on p.LastName equals n
						select p;

				var result = q.ToList();

				if (iteration > 1)
					db.Person.GetCacheMissCount().ShouldBe(cacheMiss);

				var expected =
						from p in Person
						join n in new[] { "Janet", "Doe", "John", doe } on p.LastName equals n
						select p;

				AreEqual(expected, result);
			}
		}

		[Test, QueryCacheTest]
		public void InnerJoinArray4(
			[DataSources(TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllInformix)] string context, [Values(1, 2)] int iteration)
		{
			var doe = "Doe";
			var arr = new[] { "Janet", "Doe", "John", doe };

			using var db = GetDataContext(context);
			for (var i = 0; i < 2; i++)
			{
				if (i > 0)
					arr[1] += i;

				var cacheMiss = db.Person.GetCacheMissCount();

				var q =
						from p in db.Person
						join n in arr on p.LastName equals n
						select p;

				var result = q.ToList();

				if (iteration > 1)
					db.Person.GetCacheMissCount().ShouldBe(cacheMiss);

				var expected =
						from p in Person
						join n in arr on p.LastName equals n
						select p;

				AreEqual(expected, result);
			}
		}

		[Test, QueryCacheTest]
		public void InnerJoinArray5(
			[DataSources(TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllInformix)] string context, [Values(1, 2)] int iteration)
		{
			var doe = "Doe";

			using var db = GetDataContext(context);
			var cacheMiss = db.Person.GetCacheMissCount();

			var q =
					from n in new[] { "Janet", "Doe", "John", doe }.AsQueryable(db)
					join p in db.Person on n equals p.LastName
					select p;

			var result = q.ToList();
			var sql    = q.ToSqlQuery().Sql;

			if (iteration > 1)
				db.Person.GetCacheMissCount().ShouldBe(cacheMiss);

			Assert.That(sql, Contains.Substring("JOIN"));

			var expected =
					from n in new[] { "Janet", "Doe", "John", doe }.AsQueryable()
					join p in Person on n equals p.LastName
					select p;

			AreEqual(expected, result);
		}

		[Test, QueryCacheTest]
		public void InnerJoinArray6(
			[DataSources(TestProvName.AllNativeAccess, TestProvName.AllPostgreSQL9)] string context, [Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);
			var cacheMiss = db.Person.GetCacheMissCount();

			var q =
					from p in db.Person
					join n in new[] { "Doe" } on p.LastName equals n
					select p;

			var result = q.ToList();

			if (iteration > 1)
				db.Person.GetCacheMissCount().ShouldBe(cacheMiss);

			var expected =
					from p in Person
					join n in new[] { "Doe" } on p.LastName equals n
					select p;

			AreEqual(expected, result);
		}

		[Test, QueryCacheTest]
		public void InnerJoinArray6Postgres([IncludeDataSources(TestProvName.AllPostgreSQL9, TestProvName.AllClickHouse)] string context, [Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);
			var cacheMiss = db.Person.GetCacheMissCount();

			var q =
					from p in db.Person
					join n in new[] { "Doe" } on p.LastName equals n
					select p;

			var result = q.ToList();

			if (iteration > 1)
				db.Person.GetCacheMissCount().ShouldBe(cacheMiss);

			var expected =
					from p in Person
					join n in new[] { "Doe" } on p.LastName equals n
					select p;

			AreEqual(expected, result);
		}

		[Test, QueryCacheTest]
		public void ApplyJoinAnonymousClassArray(
			[IncludeDataSources(
				TestProvName.AllSqlServer2008Plus,
				TestProvName.AllPostgreSQL93Plus,
				TestProvName.AllOracle12Plus)]
			string context, [Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);
			var cacheMiss = db.Person.GetCacheMissCount();

			var q =
					from p in db.Person
					from n in (new[]
					{
						new { ID = 1, Name = "Janet", Sub = p.LastName },
						new { ID = 1, Name = "Doe", Sub   = p.LastName },
					}).Where(n => p.LastName == n.Name)
					select p;

			var result = q.ToList();

			if (iteration > 1)
				db.Person.GetCacheMissCount().ShouldBe(cacheMiss);

			var expected =
					from p in Person
					from n in (new[]
					{
						new { ID = 1, Name = "Janet", Sub = p.LastName },
						new { ID = 1, Name = "Doe", Sub   = p.LastName },
					}).Where(n => p.LastName == n.Name)
					select p;

			AreEqual(expected, result);
		}

		[Test, QueryCacheTest]
		public void ApplyJoinAnonymousClassArray2(
			[IncludeDataSources(
				TestProvName.AllSqlServer2008Plus,
				TestProvName.AllPostgreSQL93Plus,
				TestProvName.AllOracle12Plus)]
			string context, [Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);
			var cacheMiss = db.Person.GetCacheMissCount();

			var q =
					from p in db.Person
					from n in (new[]
					{
						new { ID = 1, Name = "Janet", Sub = p.LastName },
						new { ID = 1, Name = "Doe", Sub   = p.LastName },
					}).Where(n => p.LastName == n.Name)
					select n.Name;

			var result = q.ToList();

			if (iteration > 1)
				db.Person.GetCacheMissCount().ShouldBe(cacheMiss);

			var expected =
					from p in Person
					from n in (new[]
					{
						new { ID = 1, Name = "Janet", Sub = p.LastName },
						new { ID = 1, Name = "Doe", Sub   = p.LastName },
					}).Where(n => p.LastName == n.Name)
					select n.Name;

			AreEqual(expected, result);
		}

		[Test, QueryCacheTest]
		public void ApplyJoinClassArray(
			[IncludeDataSources(
				TestProvName.AllSqlServer2008Plus,
				TestProvName.AllPostgreSQL93Plus,
				TestProvName.AllOracle12Plus)]
			string context, [Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);
			var cacheMiss = db.Person.GetCacheMissCount();

			var q =
					from p in db.Person
					from n in new Person[]
					{
						new() { ID = 1, LastName = "Janet", FirstName = p.FirstName },
						new() { ID = 2, LastName = "Doe", },
					}.Where(n => p.LastName == n.LastName)
					select p;

			var result = q.ToList();

			if (iteration > 1)
				db.Person.GetCacheMissCount().ShouldBe(cacheMiss);

			var expected =
					from p in Person
					from n in new Person[]
					{
						new() { ID = 1, LastName = "Janet", FirstName = p.FirstName },
						new() { ID = 2, LastName = "Doe", },
					}.Where(n => p.LastName == n.LastName)
					select p;

			AreEqual(expected, result);
		}

		[Test, QueryCacheTest]
		public void OuterApplyJoinClassArray(
			[IncludeDataSources(
				TestProvName.AllSqlServer2008Plus,
				TestProvName.AllPostgreSQL93Plus,
				TestProvName.AllOracle12Plus)]
			string context, [Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);

			var cacheMiss = db.Person.GetCacheMissCount();

			var q =
				from p in db.Person
				from n in new Person[]
				{
					new() { ID = 1, LastName = "Janet", FirstName = p.FirstName },
					new() { ID = 2, LastName = "Doe", },
				}.Where(n => p.LastName == n.LastName).DefaultIfEmpty()
				select p;

			var result = q.ToList();

			if (iteration > 1)
				db.Person.GetCacheMissCount().ShouldBe(cacheMiss);

			var expected =
				from p in Person
				from n in new Person[]
				{
					new() { ID = 1, LastName = "Janet", FirstName = p.FirstName },
					new() { ID = 2, LastName = "Doe", },
				}.Where(n => p.LastName == n.LastName).DefaultIfEmpty()
				select p;

			AreEqual(expected, result);
		}

		[Test, QueryCacheTest]
		public void InnerJoinClassArray(
			[DataSources(TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllInformix)] string context, [Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);
			var cacheMiss = db.Person.GetCacheMissCount();

			var q =
					from p in db.Person
					join n in new[] { new { ID = 1, Name = "Janet" }, new { ID = 1, Name = "Doe" }, } on p.LastName
						equals n.Name
					select p;

			var result = q.ToList();

			if (iteration > 1)
				db.Person.GetCacheMissCount().ShouldBe(cacheMiss);

			var expected =
					from p in Person
					join n in new[] { new { ID = 1, Name = "Janet" }, new { ID = 1, Name = "Doe" }, } on p.LastName
						equals n.Name
					select p;

			AreEqual(expected, result);
		}

		[Test, QueryCacheTest]
		public void InnerJoinAnonymousClassRecords(
			[DataSources(TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllInformix)] string context, [Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);
			var cacheMiss = db.Person.GetCacheMissCount();

			var records   = new[] { new { ID = 1, Name = "Janet" }, new { ID = 1, Name = "Doe" }, };

			var q =
					from p in db.Person
					join n in records on p.LastName equals n.Name
					select p;

			var result = q.ToList();

			if (iteration > 1)
				db.Person.GetCacheMissCount().ShouldBe(cacheMiss);

			var expected =
					from p in Person
					join n in records on p.LastName equals n.Name
					select p;

			AreEqual(expected, result);
		}

		[Test, QueryCacheTest]
		public void InnerJoinClassRecords(
			[DataSources(TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllInformix)] string context, [Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);
			var cacheMiss = db.Person.GetCacheMissCount();

			var records = new Person[]
				{
					new() { ID = 1, FirstName = "Janet" }, new() { ID = 2, FirstName = "Doe" },
				};

			var q =
					from p in db.Person
					join n in records on p equals n
					select p;

			var result = q.ToList();

			if (iteration > 1)
				db.Person.GetCacheMissCount().ShouldBe(cacheMiss);

			var expected =
					from p in Person
					join n in records on p.ID equals n.ID
					select p;

			AreEqual(expected, result);
		}

		[Test, QueryCacheTest]
		public void InnerJoinClassRecordsCache(
			[DataSources(TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllInformix)] string context,
			[Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);
			var records1 = new Person[]
				{
					new() { ID = 1 + iteration, FirstName = "Janet" },
					new() { ID = 2 + iteration, FirstName = "Doe" },
				};

			var cacheMiss = db.Person.GetCacheMissCount();

			var q1 =
					from p in db.Person
					join n in records1 on p.ID equals n.ID
					select p;

			var result1 = q1.ToList();

			if (iteration > 1)
				db.Person.GetCacheMissCount().ShouldBe(cacheMiss);

			cacheMiss = db.Person.GetCacheMissCount();

			var records2 = new Person[]
				{
					new() { ID = 3 + iteration, FirstName = "Janet" },
					new() { ID = 4 + iteration, FirstName = "Doe" },
				};

			var q2 =
					from p in db.Person
					join n in records2 on p.ID equals n.ID
					select p;

			var result2 = q2.ToList();

			db.Person.GetCacheMissCount().ShouldBe(cacheMiss);

			result2.Count.ShouldNotBe(result1.Count);
		}

		[Test, QueryCacheTest]
		public void Projection(
			[DataSources(TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllInformix)] string context,
			[Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);
			var records = new Person[]
				{
					new() { ID = 1 + iteration, FirstName = "Janet" },
					new() { ID = 2 + iteration, FirstName = "Doe" },
				};

			var cacheMiss = db.Person.GetCacheMissCount();

			var result = records.AsQueryable(db).ToArray();

			if (iteration > 1)
				db.Person.GetCacheMissCount().ShouldBe(cacheMiss);
		}

		[Test, QueryCacheTest]
		public void NestingProperties(
			[DataSources(TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllInformix)] string context,
			[Values(1, 2)]                                                                    int    iteration)
		{
			using var db = GetDataContext(context);
			var records = new Person[]
				{
					new() { ID = 1 + iteration, FirstName = "Janet", Patient = new Patient() { PersonID = 1 }},
					new() { ID = 2 + iteration, FirstName = "Doe" },
				};

			var cacheMiss = db.Person.GetCacheMissCount();

			var result = records.AsQueryable(db).Where(x => x.Patient!.PersonID == 1).ToArray();

			result.Length.ShouldBe(1);

			if (iteration > 1)
				db.Person.GetCacheMissCount().ShouldBe(cacheMiss);
		}

		[Test]
		public void ExpressionProjection(
			[DataSources(TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllInformix)] string context,
			[Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);
			var query =
					from p in db.Person
					from n in new Person[]
					{
						new() { ID = 1 + iteration, FirstName = "Janet" },
						new() { ID = 2 + iteration, FirstName = "Doe" },
					}.Where(n => p.ID == n.ID)
					select n;

			var result = query.OrderBy(x => x.ID).ToArray();

			result.Length.ShouldBe(2);

			result.All(x => x.LastName == null).ShouldBeTrue();

			result[0].ID.ShouldBe(1 + iteration);
			result[0].FirstName.ShouldBe("Janet");

			result[1].ID.ShouldBe(2 + iteration);
			result[1].FirstName.ShouldBe("Doe");
		}

		sealed class TableToInsert
		{
			[PrimaryKey]
			public int     Id    { get; set; }
			[Column]
			public string? Value { get; set; }

			private bool Equals(TableToInsert other)
			{
				return Id == other.Id && Value == other.Value;
			}

			public override bool Equals(object? obj)
			{
				if (ReferenceEquals(null, obj))
				{
					return false;
				}

				if (ReferenceEquals(this, obj))
				{
					return true;
				}

				if (obj.GetType() != typeof(TableToInsert))
				{
					return false;
				}

				return Equals((TableToInsert)obj);
			}

			public override int GetHashCode()
			{
				return HashCode.Combine(Id, Value);
			}
		}

		[Test, QueryCacheTest]
		public void InsertTest([DataSources(TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllInformix)] string context, [Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<TableToInsert>();
			var cacheMiss = table.GetCacheMissCount();

			var records = new TableToInsert[]
				{
					new() { Id = 1 + iteration, Value = "Janet" },
					new() { Id = 2 + iteration, Value = "Doe" },
				};

			var queryToInsert =
					from r in records.AsQueryable(db)
					from t in table.LeftJoin(t => t.Id == r.Id)
					where t == null
					select r;

			var cnt = table.Insert(queryToInsert);
			if (context.SupportsRowcount())
				Assert.That(cnt, Is.EqualTo(2));
			cnt = table.Insert(queryToInsert);
			if (context.SupportsRowcount())
				Assert.That(cnt, Is.Zero);

			if (iteration > 1)
				table.GetCacheMissCount().ShouldBe(cacheMiss);
		}

		[Test, QueryCacheTest]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UpdateTest(
			[DataSources(
				TestProvName.AllNativeAccess,
				TestProvName.AllClickHouse,
				ProviderName.DB2,
				TestProvName.AllSybase,
				ProviderName.SqlCe,
				TestProvName.AllInformix)]
			string context, [Values(1, 2)] int iteration)
		{
			var records = new TableToInsert[]
			{
				new() { Id = 1 + iteration, Value = "Janet" },
				new() { Id = 2 + iteration, Value = "Doe" },
			};

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(records);
			var cacheMiss = table.GetCacheMissCount();

			var upadedValue = new TableToInsert[]
				{
					new() { Id = 1 + iteration, Value = "Janet Updated" },
					new() { Id = 2 + iteration, Value = "Doe Updated" },
				};

			var queryToUpdate =
					from t in table
					join r in upadedValue on t.Id equals r.Id
					select new { t, r };

			queryToUpdate.Set(u => u.t.Value, u => u.r.Value)
				.Update().ShouldBe(2);

			if (iteration > 1)
				table.GetCacheMissCount().ShouldBe(cacheMiss);

			AreEqual(table, upadedValue);
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test, QueryCacheTest]
		public void DeleteTest(
			[DataSources(TestProvName.AllNativeAccess, TestProvName.AllSybase, TestProvName.AllSybase, TestProvName.AllInformix, TestProvName.AllClickHouse)] string context,
			[Values(1, 2)] int iteration)
		{
			var records = new TableToInsert[]
			{
				new() { Id = 1 + iteration, Value = "Janet" },
				new() { Id = 2 + iteration, Value = "Doe" },
			};

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(records);

			var cacheMiss   = table.GetCacheMissCount();
			var deleteValue = new TableToInsert[]
			{
				new () { Id = 1 + iteration },
				new () { Id = 2 + iteration },
			};

			var queryToDelete =
				from t in table
				join r in deleteValue on t.Id equals r.Id
				select t;

			queryToDelete.Delete().ShouldBe(2);

			if (iteration > 1)
				table.GetCacheMissCount().ShouldBe(cacheMiss);
		}

		[Test, QueryCacheTest]
		public void CTETest([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values(1, 2)] int iteration)
		{
			var records = new TableToInsert[]
			{
				new() { Id = 1 + iteration, Value = "Janet" },
				new() { Id = 2 + iteration, Value = "Doe" },
			};

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(records);
			var cacheMiss = table.GetCacheMissCount();

			var queryToSelect =
					from r in records.AsQueryable(db).AsCte()
					from t in table.InnerJoin(t => t.Id == r.Id && t.Value == r.Value)
					select t;

			var result = queryToSelect.ToArray();

			AreEqual(table, result);

			if (iteration > 1)
				table.GetCacheMissCount().ShouldBe(cacheMiss);
		}

		[Test, QueryCacheTest]
		public void EmptyValues([DataSources(TestProvName.AllClickHouse, TestProvName.AllAccess, ProviderName.DB2, TestProvName.AllSybase, TestProvName.AllSybase, TestProvName.AllInformix)] string context, [Values(1, 2)] int iteration)
		{
			var records = Array.Empty<TableToInsert>();

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<TableToInsert>();
			var cacheMiss = table.GetCacheMissCount();

			var queryToSelect =
					from t in table
					join r in records on new {t.Id, t.Value} equals new {r.Id, r.Value}
					select t;

			queryToSelect.ToArray().Length.ShouldBe(0);

			if (iteration > 1)
				table.GetCacheMissCount().ShouldBe(cacheMiss);
		}
		
		[Test]
		public void EmptyValuesWithTypeSpecificUsage([DataSources(TestProvName.AllClickHouse, TestProvName.AllAccess, ProviderName.DB2, TestProvName.AllSybase, TestProvName.AllInformix)] string context, [Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);
			var records = Array.Empty<TableToInsert>().AsQueryable(db);

			var queryToSelect =
					from r in records
					group r by r.Id into g
					select new
					{
						Id = g.Key,
						Count = g.Sum(r => r.Id)
					};

			queryToSelect.ToArray().Length.ShouldBe(0);
		}

		[ActiveIssue(6548, Configuration = TestProvName.AllDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "ERROR [42601]", Details = "An empty in-memory source renders SELECT ... WHERE 1 = 0 without FROM SYSIBM.SYSDUMMY1; measured on DB2 LUW")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6548")]
		// DB2: an empty in-memory source renders SELECT ... WHERE 1 = 0 without FROM SYSIBM.SYSDUMMY1, which DB2 rejects; SQLite is the control
		public void EmptyCollectionAsQuerySourceRendersFrom([IncludeDataSources(true, TestProvName.AllDB2, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);
			var records = Array
				.Empty<TableToInsert>()
				.AsQueryable(db);

			var query =
				from r in records
				select new { r.Id, r.Value };

			query
				.ToArray()
				.ShouldBeEmpty();
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test, QueryCacheTest]
		public void SubQuery([DataSources(TestProvName.AllClickHouse, TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllSybase, TestProvName.AllSybase, TestProvName.AllInformix)] string context, [Values(1, 2)] int iteration)
		{
			var records = new TableToInsert[]
			{
				new() { Id = 1 + iteration, Value = "Janet" },
				new() { Id = 2 + iteration, Value = "Doe" },
			};

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(records);
			var cacheMiss = table.GetCacheMissCount();

			var queryToSelect =
					from t in table
					where records.Any(r => t.Id == r.Id && t.Value == r.Value)
					select t;

			var result = queryToSelect.ToArray();

			AreEqual(table, result);

			if (iteration > 1)
				table.GetCacheMissCount().ShouldBe(cacheMiss);
		}

		[Test, QueryCacheTest]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void EmptySubQuery([DataSources(TestProvName.AllClickHouse, TestProvName.AllAccess, ProviderName.DB2, TestProvName.AllSybase, TestProvName.AllSybase, TestProvName.AllInformix)] string context, [Values(1, 2)] int iteration)
		{
			var records = Array.Empty<TableToInsert>();

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<TableToInsert>();
			var cacheMiss = table.GetCacheMissCount();

			var queryToSelect =
					from t in table
					where records.Any(r => t.Id == r.Id && t.Value == r.Value)
					select t;

			queryToSelect.ToArray().Length.ShouldBe(0);

			if (iteration > 1)
				table.GetCacheMissCount().ShouldBe(cacheMiss);
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test, QueryCacheTest]
		public void StringSubQuery(
			[DataSources(
				TestProvName.AllNativeAccess,
				TestProvName.AllClickHouse,
				ProviderName.DB2,
				TestProvName.AllSybase,
				TestProvName.AllSybase,
				TestProvName.AllInformix)]
			string context, [Values(1, 2)] int iteration)
		{
			string searchStr = "john";

			using var db = GetDataContext(context);
			var cacheMiss = db.Person.GetCacheMissCount();

			var queryToSelect =
					from t in db.Person
					where searchStr.Any(x => t.FirstName.IndexOf(x) > 0)
					select t;

			queryToSelect.ToArray().Length.ShouldBeGreaterThan(0);

			if (iteration > 1)
				db.Person.GetCacheMissCount().ShouldBe(cacheMiss);
		}

		static int[] IdValues = new[] { 1, 2, 3 };

		[Test]
		public void ExceptContains([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var result = db.Person
					.Select(r => new
					{
						IsActive = IdValues.Contains(r.ID)
					});
			Assert.That(result, Is.Not.Empty);
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test]
		public void StaticEnumerable([DataSources(TestProvName.AllClickHouse, TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllSybase, TestProvName.AllSybase, TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);
			var query = db.Person.Where(p => IdValues.Any(v => v == p.ID));
			AssertQuery(query);
		}

		sealed class PersonListProjection
		{
			public int        Id      { get; set; }
			public string?    Name    { get; set; }
			public List<int>? SomeList { get; set; }
		}

		[Test]
		public void NullConstantProjection(
			[DataSources(TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllSybase,
				TestProvName.AllSybase, TestProvName.AllInformix)]
			string context, [Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);
			var personWithList = db.GetTable<Person>()
					.OrderBy(p => p.ID)
					.Select(p =>
						new PersonListProjection
						{
							Id   = p.ID,
							Name = p.Name,
							SomeList = null
						}
					).ToList();

			personWithList.Count.ShouldBeGreaterThan(0);
			personWithList.All(p => p.SomeList == null).ShouldBeTrue();
		}

		[Test]
		public void ConstantProjection(
			[DataSources(TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllSybase,
				TestProvName.AllSybase, TestProvName.AllInformix)]
			string context, [Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);
			var personWithList = db.GetTable<Person>()
					.OrderBy(p => p.ID)
					.Select(p =>
						new PersonListProjection
						{
							Id       = p.ID,
							Name     = p.Name,
							SomeList = new List<int>()
						}
					).ToList();

			personWithList.Count.ShouldBeGreaterThan(0);
			personWithList.All(p => p.SomeList!.Count == 0).ShouldBeTrue();
		}

#if NET8_0_OR_GREATER
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3665")]
		public void EnumValuesArrayCrossJoin([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			var values = Enum.GetValues<Gender>();

			var query =
				from x in db.Person
				from y in values
				select x.ID + y;

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3665")]
		public void EnumValuesInlineCrossJoin([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from x in db.Person
				from y in Enum.GetValues<Gender>()
				select x.ID + y;

			AssertQuery(query);
		}

		enum UnmappedEnum
		{
			Value1 = 1,
			Value3 = 3
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3665")]
		public void UnmappedEnumValuesArrayCrossJoin([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			var values = Enum.GetValues<UnmappedEnum>();

			var query =
				from x in db.Person
				from y in values
				select x.ID + y;

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3665")]
		public void UnmappedEnumValuesInlineCrossJoin([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from x in db.Person
				from y in Enum.GetValues<UnmappedEnum>()
				select x.ID + y;

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3665")]
		public void EnumValuesCrossJoinSelectValue([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from x in db.Person
				from y in Enum.GetValues<Gender>()
				select y;

			AssertQuery(query);
		}
#endif

		sealed class NullableRow
		{
			public int     Id    { get; set; }
			public int?    Value { get; set; }
			public string? Name  { get; set; }
		}

		// a NULL in the first row is what a VALUES source takes its column type from on some engines
		[Test]
		public void NullInFirstRow([DataSources(TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllInformix)] string context)
		{
			NullableRow[] rows =
			[
				new() { Id = 1, Value = null, Name = "a"  },
				new() { Id = 2, Value = 2,    Name = null },
			];

			using var db = GetDataContext(context);

			var query =
				from p in db.Person
				join r in rows on p.ID equals r.Id
				orderby r.Id
				select new { r.Id, r.Value, r.Name };

			AssertQuery(query);
		}

		sealed class MemberlessRow;

		// a VALUES source over an element type with no mapped members has no columns: the empty-source /
		// header row and the derived column list need a placeholder column, like the VALUES rows have.
		// Native Access has no FROM-less SELECT; DB2 renders the empty source without FROM (#6548).
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6102")]
		public void MemberlessElementCrossJoin([DataSources(TestProvName.AllNativeAccess, ProviderName.DB2)] string context, [Values(0, 1, 2)] int count)
		{
			var rows = Enumerable
				.Range(0, count)
				.Select(_ => new MemberlessRow())
				.ToList();

			using var db = GetDataContext(context);

			var query =
				from p in db.Person
				from r in rows
				select p.ID;

			AssertQuery(query);
		}

		// Native Access has no FROM-less SELECT; DB2 renders the empty source without FROM (#6548).
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6102")]
		public void MemberlessElementCorrelatedAny([DataSources(TestProvName.AllNativeAccess, ProviderName.DB2)] string context, [Values(0, 1)] int count)
		{
			var rows = Enumerable
				.Range(0, count)
				.Select(_ => new MemberlessRow())
				.ToList();

			using var db = GetDataContext(context);

			var query = db.Person
				.Where(p => rows.AsQueryable().Any(r => p.ID > 0))
				.Select(p => p.ID);

			AssertQuery(query);
		}

		// Native Access has no FROM-less SELECT; DB2 renders the empty source without FROM (#6548).
		[ThrowsRequiresCorrelatedSubquery]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6102")]
		public void MemberlessElementCorrelatedCount([DataSources(TestProvName.AllNativeAccess, ProviderName.DB2)] string context, [Values(0, 1, 2)] int count)
		{
			var rows = Enumerable
				.Range(0, count)
				.Select(_ => new MemberlessRow())
				.ToList();

			using var db = GetDataContext(context);

			var query = db.Person
				.Where(p => rows.Count(r => p.ID > 0) == count)
				.Select(p => p.ID);

			AssertQuery(query);
		}

		// a projection that reads no element leaves the VALUES source without columns, whatever the element type.
		// Native Access has no FROM-less SELECT; DB2 renders the empty source without FROM (#6548).
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6102")]
		public void ArrayProjectionReadsNoElement([DataSources(TestProvName.AllNativeAccess, ProviderName.DB2)] string context, [Values(0, 1, 2)] int count)
		{
			var source = Enumerable
				.Range(1, count)
				.ToArray();

			using var db = GetDataContext(context);

			var query = source
				.AsQueryable(db)
				.Select(i => 5);

			AssertQuery(query);
		}

		// A NULL element is a NULL value of the source column, not a missing record. `k == null` must stay a test on
		// that column: folding it to false would silently drop the NULL rows.
		// Native Access rejects the FROM-less SELECTs the source rows are built from: "Query input must contain at least one
		// table or query".
		[Test]
		public void NullableScalarSourceWithNull([DataSources(TestProvName.AllNativeAccess)] string context, [Values] bool nullFirst)
		{
			int?[] keys = nullFirst ? [null, 1, 3] : [1, null, 3];

			using var db = GetDataContext(context);

			var result =
				(
					from k in keys.AsQueryable(db)
					from p in db.Parent.Where(p => p.Value1 == k || k == null)
					select new { k, p.ParentID }
				)
				.ToList()
				.OrderBy(r => r.k)
				.ThenBy(r => r.ParentID)
				.ToList();

			var expected =
				(
					from k in keys
					from p in Parent.Where(p => p.Value1 == k || k == null)
					select new { k, p.ParentID }
				)
				.OrderBy(r => r.k)
				.ThenBy(r => r.ParentID)
				.ToList();

			result.ShouldBe(expected);
		}

		// Native Access rejects the FROM-less SELECTs the source rows are built from: "Query input must contain at least one
		// table or query".
		[Test]
		public void NullableScalarSourceAllNull([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			int?[] keys = [null, null];

			using var db = GetDataContext(context);

			var result =
				(
					from k in keys.AsQueryable(db)
					from p in db.Parent.Where(p => p.Value1 == k || k == null)
					select p.ParentID
				)
				.ToList()
				.OrderBy(id => id)
				.ToList();

			var expected = keys
				.SelectMany(_ => Parent.Select(p => p.ParentID))
				.OrderBy(id => id)
				.ToList();

			result.ShouldBe(expected);
		}

		// Native Access rejects the FROM-less SELECTs the source rows are built from: "Query input must contain at least one
		// table or query".
		[Test]
		public void StringScalarSourceWithNull([DataSources(TestProvName.AllNativeAccess)] string context, [Values] bool nullFirst)
		{
			string?[] names = nullFirst ? [null, "John", "Jane"] : ["John", null, "Jane"];

			using var db = GetDataContext(context);

			var result =
				(
					from n in names.AsQueryable(db)
					from p in db.Person.Where(p => p.FirstName == n || n == null)
					select new { n, p.ID }
				)
				.ToList()
				.OrderBy(r => r.n, StringComparer.Ordinal)
				.ThenBy(r => r.ID)
				.ToList();

			var expected =
				(
					from n in names
					from p in Person.Where(p => p.FirstName == n || n == null)
					select new { n, p.ID }
				)
				.OrderBy(r => r.n, StringComparer.Ordinal)
				.ThenBy(r => r.ID)
				.ToList();

			result.ShouldBe(expected);
		}

		// Native Access rejects the FROM-less SELECTs the source rows are built from: "Query input must contain at least one
		// table or query".
		[Test]
		public void NullableScalarSourceCount([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			int?[] keys = [null, 1, null];

			using var db = GetDataContext(context);

			// No column of the source is read here: each element is still a row.
			keys
				.AsQueryable(db)
				.Count()
				.ShouldBe(3);
			keys
				.AsQueryable(db)
				.Count(k => k == null)
				.ShouldBe(2);
		}

		[ActiveIssue(Configuration = ProviderName.InformixDB2, ErrorMessage = "-2147483648",
			Details = "no-issue: Informix through the DB2 driver reads this COUNT(*) over the UNION ALL source as int.MinValue; the cause is not established.")]
		// Native Access rejects the FROM-less SELECTs the source rows are built from: "Query input must contain at least one
		// table or query".
		[Test]
		public void StringScalarSourceIsNullOrEmpty([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			string?[] names = ["a", null, ""];

			using var db = GetDataContext(context);

			// string.IsNullOrEmpty(n) reads n.Length: a member read of a NULL element gives NULL, not an error.
			names
				.AsQueryable(db)
				.Count(n => string.IsNullOrEmpty(n))
				.ShouldBe(2);
		}

		[Test]
		public void EntitySourceWithNullRecord([DataSources] string context)
		{
			NullableRow[] rows =
			[
				new() { Id = 1, Value = 1 },
				null!,
			];

			using var db = GetDataContext(context);

			var query =
				from p in db.Person
				join r in rows on p.ID equals r.Id
				select new { r.Id, r.Value };

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("cannot hold null records"));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3847")]
		public void DictionaryAsQueryableInProjectionSubqueries([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllPostgreSQL)] string configuration)
		{
			using var db = GetDataContext(
				configuration,
				new FluentMappingBuilder()
					.Entity<DictionaryLookupOrder>()
						.HasTableName("DictionaryLookupOrder")
					.Build()
					.MappingSchema);
			using (db.CreateLocalTable<DictionaryLookupOrder>())
			{
				var _lastCheck = new Dictionary<Guid, DateTime>();
				var _nextCheck = new Dictionary<Guid, DateTime>();
				_lastCheck.Add(TestData.Guid1, TestData.DateTime);
				_lastCheck.Add(TestData.Guid2, TestData.DateTime);
				_lastCheck.Add(TestData.Guid3, TestData.DateTime);
				_nextCheck.Add(TestData.Guid4, TestData.DateTime);
				_nextCheck.Add(TestData.Guid5, TestData.DateTime);
				IQueryable<KeyValuePair<Guid, DateTime>> lastcheckquery = _lastCheck.AsQueryable();
				IQueryable<KeyValuePair<Guid, DateTime>> nextcheckquery = _nextCheck.AsQueryable();

				var qry = from outfeed in db.GetTable<DictionaryLookupOrder>()
						  select new
						  {
							  OutfeedTransportOrder = outfeed,
							  LastCheck = lastcheckquery.Where(x => x.Key == outfeed.Id).Select(x => (DateTime?)x.Value).FirstOrDefault(),
							  NextCheck = nextcheckquery.Where(x => x.Key == outfeed.Id).Select(x => (DateTime?)x.Value).FirstOrDefault(),

						  };

				var d = qry.ToList();
				var sql = ((DataConnection)db).LastQuery;
			}
		}

		public class DictionaryLookupOrder
		{
			public virtual Guid Id { get; set; }
		}
	}
}
