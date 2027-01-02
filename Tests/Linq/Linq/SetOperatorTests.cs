using System;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;
using LinqToDB.Tools.Comparers;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class SetOperatorTests : TestBase
	{
		[Table]
		sealed class SampleData
		{
			[PrimaryKey]
			[Column] public int Id     { get; set; }
			[Column] public int Value1 { get; set; }
			[Column] public int Value2 { get; set; }
			[Column] public int Value3 { get; set; }
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void TestExcept([DataSources] string context)
		{
			var isDistinct = !context.IsAnyOf(TestProvName.AllClickHouse);

			var testData = GenerateTestData();
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(testData);
			var rs1 = table.Where(t => t.Id % 2 == 0);
			rs1 = rs1.Concat(rs1);
			var rs2 = table.Where(t => t.Id % 4 == 0);
			var query = rs1.Except(rs2);

			var e1 = testData.Where(t => t.Id % 2 == 0);
			e1 = e1.Concat(e1);
			var e2 = testData.Where(t => t.Id % 4 == 0);
			var expected = e1.Except(e2).ToArray();

			if (!isDistinct)
				query = query.Distinct();

			var actual = query.ToArray();

			AreEqual(expected, actual, ComparerBuilder.GetEqualityComparer<SampleData>());
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void TestExceptAll([DataSources(TestProvName.AllClickHouse)] string context)
		{
			var testData = GenerateTestData();
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(testData);
			var rs1 = table.Where(t => t.Id % 2 == 0);
			rs1 = rs1.Concat(rs1);
			var rs2 = table.Where(t => t.Id % 4 == 0);
			var query = rs1.ExceptAll(rs2);

			var e1 = testData.Where(t => t.Id % 2 == 0);
			e1 = e1.Concat(e1);
			var e2 = testData.Where(t => t.Id % 4 == 0);
			var expected = e1.Where(e => !e2.Contains(e, ComparerBuilder.GetEqualityComparer<SampleData>())).ToArray();
			var actual = query.ToArray();

			// TODO: emulation is not correct, but pgsql and mysql native implementation working properly
			if (!context.IsAnyOf(TestProvName.AllPostgreSQL, TestProvName.AllMySql8Plus, TestProvName.AllDuckDB))
				AreEqual(expected, actual, ComparerBuilder.GetEqualityComparer<SampleData>());
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void TestIntersectAll([DataSources(TestProvName.AllClickHouse)] string context)
		{
			var testData = GenerateTestData();
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(testData);
			var rs1 = table.Where(t => t.Id % 2 == 0);
			rs1 = rs1.Concat(rs1);
			var rs2 = table.Where(t => t.Id % 4 == 0);
			var query = rs1.IntersectAll(rs2);

			var e1 = testData.Where(t => t.Id % 2 == 0);
			e1 = e1.Concat(e1);
			var e2 = testData.Where(t => t.Id % 4 == 0);
			var expected = e1.Where(e => e2.Contains(e, ComparerBuilder.GetEqualityComparer<SampleData>())).ToArray();
			var actual = query.ToArray();

			// TODO: emulation is not correct, but pgsql and mysql native implementation working properly
			if (!context.IsAnyOf(TestProvName.AllPostgreSQL, TestProvName.AllMySql8Plus, TestProvName.AllDuckDB))
				AreEqual(expected, actual, ComparerBuilder.GetEqualityComparer<SampleData>());
		}

		[Table]
		sealed class DuplicateValueRow
		{
			[PrimaryKey]
			[Column] public int Id    { get; set; }
			[Column] public int Value { get; set; }
		}

		[ActiveIssue(6457, ErrorMessage = "Expected: property Count equal to 1{0}But was:  2",
			Details = "AssertQuery's ExceptAll replay drops every duplicate left row, so it expects 1 row where the native EXCEPT ALL returns 2; measured on PostgreSQL 18 and DuckDB")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6457")]
		// PostgreSQL and DuckDB run native EXCEPT ALL; AssertQuery's expected side drops duplicates, so both fail and there is no control
		public void ExceptAllIntersectAllMultisetSemantics([IncludeDataSources(true, TestProvName.AllPostgreSQL, ProviderName.DuckDB)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(
			[
				new DuplicateValueRow { Id = 1, Value = 1 },
				new DuplicateValueRow { Id = 2, Value = 1 },
				new DuplicateValueRow { Id = 3, Value = 2 },
			]);

			var left  = table.Select(t => t.Value);
			var right = table
				.Where(t => t.Id == 1)
				.Select(t => t.Value);

			// multiset difference: {1, 1, 2} - {1} = {1, 2}
			var except = left.ExceptAll(right);

			AssertQuery(except);

			// multiset intersection: {1, 1, 2} & {1} = {1}
			var intersect = left.IntersectAll(right);

			AssertQuery(intersect);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void TestExceptProjection([DataSources] string context)
		{
			var testData = GenerateTestData();
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(testData);
			var rs1 = table.Select(r => new { r.Id, Value = r.Value1 }).Where(t => t.Id % 2 == 0);
			var rs2 = table.Select(r => new { r.Id, Value = r.Value2 / 10 }).Where(t => t.Id % 4 == 0);
			var rs3 = table.Select(r => new { r.Id, Value = r.Value1 }).Where(t => t.Id % 6 == 0);
			var query = rs1.Except(rs2).Except(rs3);

			var e1 = testData.Select(r => new { r.Id, Value = r.Value1 }).Where(t => t.Id % 2 == 0);
			var e2 = testData.Select(r => new { r.Id, Value = r.Value2 / 10 }).Where(t => t.Id % 4 == 0);
			var e3 = testData.Select(r => new { r.Id, Value = r.Value1 }).Where(t => t.Id % 6 == 0);
			var expectedQuery = e1.Except(e2).Except(e3);

			var actual   = query.Select(r => new { r.Value }).ToArray();
			var expected = expectedQuery.Select(r => new { r.Value }).ToArray();

			AreEqual(expected, actual);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void TestIntersect([DataSources] string context)
		{
			var isDistinct = !context.IsAnyOf(TestProvName.AllClickHouse);

			var testData = GenerateTestData();
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(testData);
			var rs1 = table.Where(t => t.Id % 2 == 0);
			rs1 = rs1.Concat(rs1);
			var rs2 = table.Where(t => t.Id % 4 == 0);
			var query = rs1.Intersect(rs2);

			var e1 = testData.Where(t => t.Id % 2 == 0);
			e1 = e1.Concat(e1);
			var e2 = testData.Where(t => t.Id % 4 == 0);
			var expected = e1.Intersect(e2).ToArray();

			if (!isDistinct)
				query = query.Distinct();

			var actual = query.ToArray();

			AreEqual(expected, actual, ComparerBuilder.GetEqualityComparer<SampleData>());
		}

		[Test]
		public void TestUnionAll([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var testData = GenerateTestData();
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(testData);
			var rs1 = table.Where(t => t.Id % 2 == 0);
			var rs2 = table.Where(t => t.Id % 4 == 0);
			var query = rs1.UnionAll(rs2);

			var e1 = testData.AsQueryable().Where(t => t.Id % 2 == 0);
			var e2 = testData.AsQueryable().Where(t => t.Id % 4 == 0);
			var expected = e1.UnionAll(e2).ToArray();
			var actual = query.ToArray();

			AreEqual(expected, actual, ComparerBuilder.GetEqualityComparer<SampleData>());
		}

		[Test]
		public void TestUnionAllExpr([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var testData = GenerateTestData();
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(testData);
			var query = from s in table
						from u in table.Where(t => t.Id % 2 == 0).UnionAll(table.Where(t => t.Id % 4 == 0))
						.InnerJoin(u => u.Id == s.Id)
						select u;

			var e1 = testData.AsQueryable().Where(t => t.Id % 2 == 0);
			var e2 = testData.AsQueryable().Where(t => t.Id % 4 == 0);
			var expected = e1.UnionAll(e2).ToArray();
			var actual = query.ToArray();

			AreEqual(expected, actual, ComparerBuilder.GetEqualityComparer<SampleData>());
		}

		private SampleData[] GenerateTestData()
		{
			return Enumerable.Range(1, 10)
				.Select(i => new SampleData
				{
					Id = i,
					Value1 = i * 10,
					Value2 = i * 100,
					Value3 = i * 1000
				})
				.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3132")]
		public async Task ManyUnionAllOfGroupedQuery([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var query1 = db.Person
					.Where(x => x.MiddleName != null)
					.GroupBy(x => x.MiddleName)
					.Select(grp => new
					{
						grp.Key,
						Count = grp.Count()
					});

			var unionResult = await query1
					.UnionAll(query1).UnionAll(query1).UnionAll(query1).UnionAll(query1).UnionAll(query1)
					.UnionAll(query1).UnionAll(query1).UnionAll(query1).UnionAll(query1).UnionAll(query1)
					.UnionAll(query1).UnionAll(query1).UnionAll(query1).UnionAll(query1).UnionAll(query1)
					.UnionAll(query1).UnionAll(query1).UnionAll(query1).UnionAll(query1).UnionAll(query1)
					.ToArrayAsync();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1412")]
		public void UnionOfTableNamesGroupJoinedToTypeMatchesClientResult([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var typeId = TestData.Guid1;

			var resources = new[]{ new UnionedResourceType{Depth = 256, Height = 110, Id = typeId, Name = "Resource Name", ShortName = "RN", Width = 333 } };

			var carriersA = new[] { new UnionedLoadCarrier { Id = TestData.Guid2, TypeID = typeId } };
			var carriersB = new[] { new UnionedLoadCarrier { Id = TestData.Guid3, TypeID = typeId } };

			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<UnionedResourceType>(resources))
			using (db.CreateLocalTable<UnionedLoadCarrier>(carriersA))
			using (db.CreateLocalTable<UnionedLoadCarrier>("UnionedLoadCarrierB", carriersB))
			{
				var qryUnion = from res in db.GetTable<UnionedLoadCarrier>().Union(db.GetTable<UnionedLoadCarrier>().TableName("UnionedLoadCarrierB"))
					join type in db.GetTable<UnionedResourceType>() on res.TypeID equals type.Id into tpList
					from tp in tpList.DefaultIfEmpty()
					select new UnionedLoadCarrierWithType { LoadCarrier = res, ResourceType = tp };

				var staticResult = from res in carriersA.Union(carriersB)
					join type in resources on res.TypeID equals type.Id into tpList
					from tp in tpList.DefaultIfEmpty()
					select new UnionedLoadCarrierWithType { LoadCarrier = res, ResourceType = tp };

				var actual   = qryUnion.ToArray();
				var expected = staticResult.ToArray();

				AreEqualWithComparer(expected, actual);
			}
		}

		public class CarrierDtoWithId : CarrierDtoRoot
		{
			public Guid Id { get; set; }
		}

		public class CarrierDtoWithExtension : CarrierDtoWithId;

		public class CarrierDtoRoot;

		public abstract class CarrierDtoWms<T> : CarrierDtoNoCustomFields<T>;

		public abstract class CarrierDtoNoCustomFields<T> : CarrierDtoWithExtension;

		public enum CarrierResourceStatus
		{
			Undefined = 0,
			Captured = 10
		}

		public class UnionedLoadCarrier : CarrierDtoWms<UnionedLoadCarrier>
		{
			public CarrierResourceStatus Status { get; set; }

			public string? ResourceLabel { get; set; }

			public string? ResourceLabelNVE { get; set; }

			public Guid? ParentResourceID { get; set; }

			public Guid? TypeID { get; set; }

			public int? HeightClass { get; set; }

			public Decimal? CurrentWeightOfResource { get; set; }

			public int? WidthClass { get; set; }

			public int? LengthClass { get; set; }

			public Guid? OriginalResourceID { get; set; }

			public Guid? LastGlobalTaskID { get; set; }

			public DateTime? WashingDate { get; set; }

			public Guid? ResourcePointID { get; set; }

			public decimal? Height { get; set; }

			public decimal? Width { get; set; }

			public decimal? Length { get; set; }

			public string? TechnicalValues { get; set; }

			public int RearrangementCount { get; set; }

			public bool IsVirtual { get; set; }

			public string? ErrorMessage { get; set; }

			public decimal? FillingDegree { get; set; }

			public DateTime? LastInventoryCheckTimeStamp { get; set; }

			public string? Segmentation { get; set; }

			public bool DontTouch { get; set; }

			protected bool Equals(UnionedLoadCarrier other)
			{
				return Id.Equals(other.Id) && TypeID.Equals(other.TypeID);
			}

			public override bool Equals(object? obj)
			{
				if (ReferenceEquals(null, obj)) return false;
				if (ReferenceEquals(this, obj)) return true;
				if (obj.GetType() != GetType()) return false;
				return Equals((UnionedLoadCarrier)obj);
			}

			public override int GetHashCode()
			{
				return HashCode.Combine(Id, TypeID);
			}
		}

		public class UnionedLoadCarrierWithType 
		{
			public UnionedLoadCarrier? LoadCarrier { get; set; }

			public UnionedResourceType? ResourceType { get; set; }
		}

		public class UnionedResourceType : CarrierDtoWithExtension
		{
			public string? Name { get; set; }

			public string? ShortName { get; set; }

			public int Height { get; set; }

			public int Depth { get; set; }

			public int Width { get; set; }

			protected bool Equals(UnionedResourceType other)
			{
				return Id.Equals(other.Id) && string.Equals(Name, other.Name) && string.Equals(ShortName, other.ShortName) && Height == other.Height && Depth == other.Depth && Width == other.Width;
			}

			public override bool Equals(object? obj)
			{
				if (ReferenceEquals(null, obj)) return false;
				if (ReferenceEquals(this, obj)) return true;
				if (obj.GetType() != GetType()) return false;
				return Equals((UnionedResourceType)obj);
			}

			public override int GetHashCode()
			{
				return HashCode.Combine(
					Id,
					Name,
					ShortName,
					Height,
					Depth,
					Width
				);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2619")]
		public void OrderByDroppedInUnion([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var persons = db.Person
				.OrderBy (c => c.LastName);

			var union = persons
				.Union (persons);

			var sql = union.ToSqlQuery().Sql;

			sql.ShouldNotContain("ORDER");

			union.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2619")]
		public void OrderByKeptWithTakeInUnion([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var persons = db.Person
				.OrderBy (c => c.LastName).Take(1);

			var union = persons
				.Union (persons);

			var sql = union.ToSqlQuery().Sql;

			sql.ShouldContain("ORDER", Exactly.Twice());

			union.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2619")]
		public void OrderByKeptInConcat([DataSources(ProviderName.SqlCe, TestProvName.AllSqlServer, TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var persons = db.Person
				.OrderBy (c => c.LastName);

			var concat = persons
				.Concat(persons);

			var sql = concat.ToSqlQuery().Sql;

			sql.ShouldContain("ORDER", Exactly.Twice());

			concat.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2619")]
		public void OrderByKeptWithTakeInConcat([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var persons = db.Person
				.OrderBy (c => c.LastName).Take(1);

			var concat = persons
				.Concat(persons);

			var sql = concat.ToSqlQuery().Sql;

			sql.ShouldContain("ORDER", Exactly.Twice());

			concat.ToArray();
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2619")]
		public void OrderByDroppedInExcept([DataSources(TestProvName.AllSybase, TestProvName.AllSqlServer, TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			var persons = db.Person
				.OrderBy (c => c.LastName);

			var concat = persons
				.Except(persons);

			var sql = concat.ToSqlQuery().Sql;

			if (!sql.Contains("EXISTS"))
				sql.ShouldNotContain("ORDER");

			concat.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2619")]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void OrderByKeptWithTakeInExcept([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var persons = db.Person
				.OrderBy (c => c.LastName)
				.Take(1);

			var except = persons
				.Except(persons);

			var sql = except.ToSqlQuery().Sql;

			sql.ShouldContain("ORDER");

			except.ToArray();
		}

		[Table]
		sealed class OrderedTakeRow
		{
			[Column, PrimaryKey] public int Id  { get; set; }
			[Column]             public int Grp { get; set; }

			public static readonly OrderedTakeRow[] Data =
			{
				new() { Id = 1, Grp = 30 },
				new() { Id = 2, Grp = 10 },
				new() { Id = 3, Grp = 20 },
				new() { Id = 4, Grp = 30 },
				new() { Id = 5, Grp = 20 },
				new() { Id = 6, Grp = 30 },
			};
		}

		[ActiveIssue(6751, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}[{ Id = 6, Grp = 30 }, { Id = 5, Grp = 20 }, { Id = 1, Grp = 1 }]{1}but",
			Details = "The limited query has no ORDER BY and returns other rows. Measured on every local provider. A refusal turns this red too: Sybase ASE does not accept ORDER BY in a derived table.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6751")]
		public void TakeOverOrderedSubqueryKeepsOrderInSetOperation([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(OrderedTakeRow.Data);

			var query = table
				.OrderByDescending(x => x.Id)
				.Select(x => new { x.Id, x.Grp })
				.AsSubQuery()
				.Take(2)
				.Union(table
					.Where(x => x.Id == 1)
					.Select(x => new { x.Id, Grp = x.Id }));

			query
				.ToList()
				.ShouldBe([new { Id = 6, Grp = 30 }, new { Id = 5, Grp = 20 }, new { Id = 1, Grp = 1 }], ignoreOrder: true);
		}

		[ActiveIssue(6751, Configurations = [TestProvName.AllSqlCe, TestProvName.AllSqlServer, TestProvName.AllSybase], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}[{ Id = 6, Grp = 30 }, { Id = 5, Grp = 20 }, { Id = 1, Grp = 1 }]{1}but",
			Details = "The limited query has no ORDER BY and returns other rows. Measured on SqlCe, SQL Server 2017, 2022 and 2025 (MS client) and Sybase.Managed; the other SQL Server versions and clients and the native Sybase client are untested. A refusal turns this red too: Sybase ASE does not accept ORDER BY in a derived table.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6751")]
		public void TakeOverOrderedSubqueryKeepsOrderInConcat([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(OrderedTakeRow.Data);

			var query = table
				.OrderByDescending(x => x.Id)
				.Select(x => new { x.Id, x.Grp })
				.AsSubQuery()
				.Take(2)
				.Concat(table
					.Where(x => x.Id == 1)
					.Select(x => new { x.Id, Grp = x.Id }));

			query
				.ToList()
				.ShouldBe([new { Id = 6, Grp = 30 }, new { Id = 5, Grp = 20 }, new { Id = 1, Grp = 1 }], ignoreOrder: true);
		}

		// Sybase ASE does not accept ORDER BY in a derived table (the issue).
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OrderBy_in_Derived)]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ActiveIssue(6751, Configurations = [TestProvName.AllAccessLibRed, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllInformix, TestProvName.AllMySql8Plus, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSQLite, TestProvName.AllSqlServer], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}[{ Id = 6, Grp = 30 }, { Id = 5, Grp = 20 }]{1}but",
			Details = "The limited query has no ORDER BY and returns other rows. Measured on Access.LibRed.Accdb, ClickHouse, DB2, DuckDB, Informix.DB2, MariaDB 11, MySQL 8 (MySqlConnector), Oracle 11-23 (Managed), PostgreSQL 9.2, 9.3, 9.5, 18 and 19, SAP HANA (native), SQLite and SQL Server 2017, 2022 and 2025 (MS client); the other versions and clients of these families are untested.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6751")]
		public void TakeOverOrderedSubqueryKeepsOrderInExcept([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(OrderedTakeRow.Data);

			var query = table
				.OrderByDescending(x => x.Id)
				.Select(x => new { x.Id, x.Grp })
				.AsSubQuery()
				.Take(2)
				.Except(table
					.Where(x => x.Id == 1)
					.Select(x => new { x.Id, Grp = x.Id }));

			query
				.ToList()
				.ShouldBe([new { Id = 6, Grp = 30 }, new { Id = 5, Grp = 20 }], ignoreOrder: true);
		}

		// Sybase ASE does not accept ORDER BY in a derived table (the issue).
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OrderBy_in_Derived)]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ActiveIssue(6751, Configurations = [TestProvName.AllAccessLibRed, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllInformix, TestProvName.AllMySql8Plus, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSQLite, TestProvName.AllSqlServer], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}[{ Id = 6, Grp = 30 }, { Id = 5, Grp = 20 }]{1}but",
			Details = "The limited query has no ORDER BY and returns other rows. Measured on Access.LibRed.Accdb, ClickHouse, DB2, DuckDB, Informix.DB2, MariaDB 11, MySQL 8 (MySqlConnector), Oracle 11-23 (Managed), PostgreSQL 9.2, 9.3, 9.5, 18 and 19, SAP HANA (native), SQLite and SQL Server 2017, 2022 and 2025 (MS client); the other versions and clients of these families are untested.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6751")]
		public void TakeOverOrderedSubqueryKeepsOrderInIntersect([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(OrderedTakeRow.Data);

			var query = table
				.OrderByDescending(x => x.Id)
				.Select(x => new { x.Id, x.Grp })
				.AsSubQuery()
				.Take(2)
				.Intersect(table
					.Where(x => x.Id > 1)
					.Select(x => new { x.Id, x.Grp }));

			query
				.ToList()
				.ShouldBe([new { Id = 6, Grp = 30 }, new { Id = 5, Grp = 20 }], ignoreOrder: true);
		}

		[ActiveIssue(6751, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}[{ Id = 6, Grp = 30 }, { Id = 5, Grp = 20 }, { Id = 1, Grp = 1 }]{1}but",
			Details = "The limited query has no ORDER BY and returns other rows. Measured on every local provider. A refusal turns this red too: Sybase ASE does not accept ORDER BY in a derived table.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6751")]
		public void TakeOverOrderedSubqueryKeepsOrderAsSecondOfUnion([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(OrderedTakeRow.Data);

			var query = table
				.Where(x => x.Id == 1)
				.Select(x => new { x.Id, Grp = x.Id })
				.Union(table
					.OrderByDescending(x => x.Id)
					.Select(x => new { x.Id, x.Grp })
					.AsSubQuery()
					.Take(2));

			query
				.ToList()
				.ShouldBe([new { Id = 6, Grp = 30 }, new { Id = 5, Grp = 20 }, new { Id = 1, Grp = 1 }], ignoreOrder: true);
		}

		[ActiveIssue(6751, Configurations = [TestProvName.AllSqlCe, TestProvName.AllSqlServer, TestProvName.AllSybase], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}[{ Id = 6, Grp = 30 }, { Id = 5, Grp = 20 }, { Id = 1, Grp = 1 }]{1}but",
			Details = "The limited query has no ORDER BY and returns other rows. Measured on SqlCe, SQL Server 2017, 2022 and 2025 (MS client) and Sybase.Managed; the other SQL Server versions and clients and the native Sybase client are untested. A refusal turns this red too: Sybase ASE does not accept ORDER BY in a derived table.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6751")]
		public void TakeOverOrderedSubqueryKeepsOrderAsSecondOfConcat([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(OrderedTakeRow.Data);

			var query = table
				.Where(x => x.Id == 1)
				.Select(x => new { x.Id, Grp = x.Id })
				.Concat(table
					.OrderByDescending(x => x.Id)
					.Select(x => new { x.Id, x.Grp })
					.AsSubQuery()
					.Take(2));

			query
				.ToList()
				.ShouldBe([new { Id = 6, Grp = 30 }, new { Id = 5, Grp = 20 }, new { Id = 1, Grp = 1 }], ignoreOrder: true);
		}

		// Both directions, because without ORDER BY a database may pick the two expected groups of one direction by chance.
		[ActiveIssue(6751, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}[{ Key = 30, Count = 3 }, { Key = 20, Count = 2 }, { Key = 10, Count = 1 }]{1}but",
			Details = "The limited query has no ORDER BY and returns other rows. Measured on every local provider. A refusal turns this red too: Sybase ASE does not accept ORDER BY in a derived table.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6751")]
		public void TakeOverOrderedGroupByKeepsOrderInSetOperation([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(OrderedTakeRow.Data);

			var query = table
				.OrderByDescending(x => x.Grp)
				.GroupBy(x => x.Grp)
				.Select(g => new { g.Key, Count = g.Count() })
				.Take(2)
				.Union(table
					.OrderBy(x => x.Grp)
					.GroupBy(x => x.Grp)
					.Select(g => new { g.Key, Count = g.Count() })
					.Take(2));

			query
				.ToList()
				.ShouldBe([new { Key = 30, Count = 3 }, new { Key = 20, Count = 2 }, new { Key = 10, Count = 1 }], ignoreOrder: true);
		}

		// Both directions, because without ORDER BY a database may pick the two expected values of one direction by chance.
		[ActiveIssue(6751, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}[30, 20, 10]{1}but",
			Details = "The limited query has no ORDER BY and returns other rows. Measured on every local provider. A refusal turns this red too: Sybase ASE does not accept ORDER BY in a derived table.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6751")]
		public void TakeOverOrderedDistinctKeepsOrderInSetOperation([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(OrderedTakeRow.Data);

			var query = table
				.OrderByDescending(x => x.Grp)
				.Select(x => x.Grp)
				.Distinct()
				.Take(2)
				.Union(table
					.OrderBy(x => x.Grp)
					.Select(x => x.Grp)
					.Distinct()
					.Take(2));

			query
				.ToList()
				.ShouldBe([30, 20, 10], ignoreOrder: true);
		}

		[ActiveIssue(6935, ErrorMessage = "property Count equal to 151{0}But was:  144",
			Details = "The parent excluded by the filter of the first part also loses the rows of the second part. Measured on every local provider. A refusal turns this red too, and is the expected answer of a database without APPLY / LATERAL.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6935")]
		public void SetOperationFilterReadingOuterRow([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in db.Child
					.Where(c => p.ParentID > 1)
					.Select(c => c.ChildID)
					.Concat(db.Parent.Select(x => x.ParentID))
				select new { p.ParentID, r };

			AssertQuery(query);
		}

		[ActiveIssue(6935, ErrorTypeName = "System.ArgumentOutOfRangeException", ErrorMessage = "Index was out of range",
			Details = "The query fails before it is sent to the database. Measured on every local provider. A refusal turns this red too, and is the expected answer of a database without APPLY / LATERAL.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6935")]
		public void SetOperationFilterReadingBothRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => c.ChildID)
					.Concat(db.Parent.Select(x => x.ParentID))
				select new { p.ParentID, r };

			AssertQuery(query);
		}

		[ActiveIssue(6935, ErrorMessage = "property Count equal to 151{0}But was:  144",
			Details = "The parent excluded by the filter of the first part also loses the rows of the second part. Measured on every local provider. A refusal turns this red too, and is the expected answer of a database without APPLY / LATERAL.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6935")]
		public void UnionFilterReadingOuterRow([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in db.Child
					.Where(c => p.ParentID > 1)
					.Select(c => c.ChildID)
					.Union(db.Parent.Select(x => x.ParentID))
				select new { p.ParentID, r };

			AssertQuery(query);
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ThrowsRequiredOuterJoins(TestProvName.AllFirebirdLess4, TestProvName.AllMySql57, TestProvName.AllNativeAccess, TestProvName.AllSybase)]
		[ActiveIssue(6935, Configurations = [TestProvName.AllAccessLibRed, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllInformix, TestProvName.AllMySql8Plus, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSQLite, TestProvName.AllSqlServer], ErrorTypeName = "System.ArgumentOutOfRangeException", ErrorMessage = "Index was out of range",
			Details = "The query fails before it is sent to the database. Measured on every local provider of this list; Firebird 5 and SqlCe return the right rows, Firebird 4 is untested. A refusal turns this red too.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6935")]
		public void ExceptFilterReadingBothRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => c.ChildID)
					.Except(db.Child
						.Where(x => x.ChildID > 30)
						.Select(x => x.ChildID))
				select new { p.ParentID, r };

			AssertQuery(query);
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ThrowsRequiredOuterJoins(TestProvName.AllFirebirdLess4, TestProvName.AllMySql57, TestProvName.AllNativeAccess, TestProvName.AllSybase)]
		[ActiveIssue(6935, Configurations = [TestProvName.AllAccessLibRed, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllInformix, TestProvName.AllMySql8Plus, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSQLite, TestProvName.AllSqlServer], ErrorTypeName = "System.ArgumentOutOfRangeException", ErrorMessage = "Index was out of range",
			Details = "The query fails before it is sent to the database. Measured on every local provider of this list; Firebird 5 and SqlCe return the right rows, Firebird 4 is untested. A refusal turns this red too.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6935")]
		public void IntersectFilterReadingBothRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => c.ChildID)
					.Intersect(db.Child
						.Where(x => x.ChildID > 20)
						.Select(x => x.ChildID))
				select new { p.ParentID, r };

			AssertQuery(query);
		}

		[ActiveIssue(6935, Configurations = [TestProvName.AllAccessLibRed, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSqlCe, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllSybase], ErrorMessage = "property Count equal to 151{0}But was:  145",
			Details = "The parent excluded by the filter of the first part gets one empty row instead of the rows of the second part. Measured on every local provider of this list; the other versions and clients of these families are untested. A refusal turns this red too, and is the expected answer of a database without APPLY / LATERAL.")]
		[ActiveIssue(6935, Configuration = TestProvName.AllNativeAccess, ErrorMessage = "JOIN expression not supported",
			Details = "The filter of the first part is in the ON clause of the LEFT JOIN, which Access rejects. Measured on Access ACE (OLE DB, ODBC); Jet is untested. A refusal by LINQ To DB turns this red too, and is the expected answer of a database without APPLY / LATERAL.")]
		[ActiveIssue(6935, Configuration = TestProvName.AllYdb, ErrorMessage = "JOIN ON expression must be a conjunction of equality predicates",
			Details = "The filter of the first part is in the ON clause of the LEFT JOIN, which YDB rejects. Measured on YDB. A refusal by LINQ To DB turns this red too, and is the expected answer of a database without APPLY / LATERAL.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6935")]
		public void OuterApplySetOperationFilterReadingOuterRow([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in db.Child
					.Where(c => p.ParentID > 1)
					.Select(c => c.ChildID)
					.Concat(db.Parent.Select(x => x.ParentID))
					.DefaultIfEmpty()
				select new { p.ParentID, r };

			AssertQuery(query);
		}

		[Table]
		sealed class ClientMemberRow
		{
			[PrimaryKey]                             public int    Id    { get; set; }
			[Column]                                 public int    Score { get; set; }
			[Column(Length = 20, CanBeNull = false)] public string Name  { get; set; } = null!;

			public static readonly ClientMemberRow[] Data =
			{
				new() { Id = 1, Score = 3, Name = "aa" },
				new() { Id = 2, Score = 7, Name = "bb" },
			};
		}

		static int Client(int value) => value;

		static string ClientText(string value) => value;

		static bool ClientAbove(int value, int limit) => value > limit;

		// Sybase ASE fails every query of this shape for another reason: a BIT column cannot hold the NULL of the other part (the issue).
		[ActiveIssue(6946, Configurations = [TestProvName.AllDuckDB, TestProvName.AllPostgreSQL, TestProvName.AllSqlCe, TestProvName.AllSqlServer, TestProvName.AllYdb], ErrorMessage = "{ Id = 1, F = False } <> { Id = 1, F = True }",
			Details = "Score 3 is reported as greater than 5. Measured on DuckDB, PostgreSQL 9.2, 9.3, 9.5, 18 and 19, SqlCe, SQL Server 2017, 2022 and 2025 (MS client) and YDB; the other versions and clients of these families are untested.")]
		[ActiveIssue(6946, Configuration = TestProvName.AllFirebird3Plus, ErrorMessage = "conversion error from string \"5\"",
			Details = "The query fails on the literal. Measured on Firebird 3 and 5; Firebird 4 is untested.")]
		[ActiveIssue(6946, Configuration = TestProvName.AllClickHouse, ErrorTypeName = "LinqToDB.Common.LinqToDBConvertException", ErrorMessage = "Unsupported Int32 type mapping: Boolean",
			Details = "The query fails on the literal before it is sent to the database. Measured on all three ClickHouse clients.")]
		[ActiveIssue(6946, Configuration = ProviderName.InformixDB2, ErrorMessage = "ERROR [IX000]",
			Details = "The server rejects the literal. Measured on Informix.DB2, whose client lost the server text to a codepage error, so only the SQLSTATE is pinned.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6946")]
		public void ClientMemberLiteralInSetOperation([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ClientMemberRow.Data);

			var query = table
				.Select(r => new { r.Id, F = Client(r.Score) > 5 })
				.Concat(table.Select(r => new { r.Id, F = false }));

			AssertQuery(query);
		}

		// Sybase ASE fails every query of this shape for another reason: a BIT column cannot hold the NULL of the other part (the issue).
		[ActiveIssue(6946, Configurations = [TestProvName.AllMySql, TestProvName.AllSQLite], ErrorMessage = "{ Id = 2, F = True } <> { Id = 2, F = False }",
			Details = "The name \"bb\" is reported as different from \"bb\". Measured on MySQL 5.7 and 8 (MySqlConnector), MariaDB 11 and SQLite; the MySql.Data client and the MiniProfiler configurations of SQLite are untested.")]
		[ActiveIssue(6946, Configuration = TestProvName.AllClickHouse, ErrorMessage = "Cannot parse boolean value here: 'bb'",
			Details = "The server rejects the literal. Measured on all three ClickHouse clients.")]
		[ActiveIssue(6946, Configuration = TestProvName.AllDB2, ErrorMessage = "ERROR [22018]",
			Details = "The server rejects the literal. Measured on DB2 LUW, whose client lost the server text to a codepage error, so only the SQLSTATE is pinned.")]
		[ActiveIssue(6946, Configuration = TestProvName.AllDuckDB, ErrorMessage = "Could not convert string 'bb' to BOOL",
			Details = "The database rejects the literal. Measured on DuckDB.")]
		[ActiveIssue(6946, Configuration = ProviderName.Firebird25, ErrorMessage = "string right truncation",
			Details = "The server rejects the literal. Measured on Firebird 2.5.")]
		[ActiveIssue(6946, Configuration = TestProvName.AllFirebird3Plus, ErrorMessage = "conversion error from string \"bb\"",
			Details = "The server rejects the literal. Measured on Firebird 3 and 5; Firebird 4 is untested.")]
		[ActiveIssue(6946, Configuration = ProviderName.InformixDB2, ErrorMessage = "ERROR [IX000]",
			Details = "The server rejects the literal. Measured on Informix.DB2, whose client lost the server text to a codepage error, so only the SQLSTATE is pinned.")]
		[ActiveIssue(6946, Configuration = TestProvName.AllOracle, ErrorMessage = "ORA-01722",
			Details = "The server rejects the literal. Measured on Oracle 11, 12, 18, 19, 21 and 23 (Managed); the native and Devart clients are untested.")]
		[ActiveIssue(6946, Configuration = TestProvName.AllPostgreSQL, ErrorMessage = "invalid input syntax for type boolean: \"bb\"",
			Details = "The server rejects the literal. Measured on PostgreSQL 9.2, 9.3, 9.5, 18 and 19; the versions in between are untested.")]
		[ActiveIssue(6946, Configuration = TestProvName.AllSapHana, ErrorMessage = "not a valid number string 'bb'",
			Details = "The server rejects the literal. Measured on SAP HANA (native client); ODBC is untested.")]
		[ActiveIssue(6946, Configuration = TestProvName.AllSqlCe, ErrorMessage = "Data conversion failed",
			Details = "The database rejects the literal. Measured on SqlCe.")]
		[ActiveIssue(6946, Configuration = TestProvName.AllSqlServer, ErrorMessage = "Conversion failed when converting the nvarchar value 'bb' to data type bit",
			Details = "The server rejects the literal. Measured on SQL Server 2017, 2022 and 2025 (MS client); the other versions and clients are untested.")]
		[ActiveIssue(6946, Configuration = TestProvName.AllYdb, ErrorMessage = "Failed to unwrap empty optional",
			Details = "The server rejects the literal. Measured on YDB.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6946")]
		public void ClientTextMemberLiteralInSetOperation([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ClientMemberRow.Data);

			var query = table
				.Select(r => new { r.Id, F = ClientText(r.Name) == "bb" })
				.Concat(table.Select(r => new { r.Id, F = false }));

			AssertQuery(query);
		}

		// Sybase ASE fails every query of this shape for another reason: a BIT column cannot hold the NULL of the other part (the issue).
		[ActiveIssue(6946, Configuration = TestProvName.AllFirebird3Plus, ErrorMessage = "conversion error from string \"0\"",
			Details = "The query fails on the literal. Measured on Firebird 3 and 5; Firebird 4 is untested.")]
		[ActiveIssue(6946, Configuration = TestProvName.AllClickHouse, ErrorTypeName = "LinqToDB.Common.LinqToDBConvertException", ErrorMessage = "Unsupported Int32 type mapping: Boolean",
			Details = "The query fails on the literal before it is sent to the database. Measured on all three ClickHouse clients.")]
		[ActiveIssue(6946, Configuration = ProviderName.InformixDB2, ErrorMessage = "ERROR [IX000]",
			Details = "The server rejects the literal. Measured on Informix.DB2, whose client lost the server text to a codepage error, so only the SQLSTATE is pinned.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6946")]
		public void ClientMemberZeroLiteralInSetOperation([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ClientMemberRow.Data);

			var query = table
				.Select(r => new { r.Id, F = Client(r.Score) > 0 })
				.Concat(table.Select(r => new { r.Id, F = false }));

			AssertQuery(query);
		}

		// Sybase ASE fails every query of this shape for another reason: a BIT column cannot hold the NULL of the other part (the issue).
		[ActiveIssue(6946, Configurations = [TestProvName.AllDuckDB, TestProvName.AllPostgreSQL, TestProvName.AllSqlCe, TestProvName.AllSqlServer, TestProvName.AllYdb], ErrorMessage = "{ Id = 1, F = False } <> { Id = 1, F = True }",
			Details = "Score 3 is reported as greater than 5. Measured on DuckDB, PostgreSQL 9.2, 9.3, 9.5, 18 and 19, SqlCe, SQL Server 2017, 2022 and 2025 (MS client) and YDB; the other versions and clients of these families are untested.")]
		[ActiveIssue(6946, Configuration = TestProvName.AllFirebird3Plus, ErrorMessage = "conversion error from string \"5\"",
			Details = "The query fails on the literal. Measured on Firebird 3 and 5; Firebird 4 is untested.")]
		[ActiveIssue(6946, Configuration = TestProvName.AllClickHouse, ErrorTypeName = "LinqToDB.Common.LinqToDBConvertException", ErrorMessage = "Unsupported Int32 type mapping: Boolean",
			Details = "The query fails on the literal before it is sent to the database. Measured on all three ClickHouse clients.")]
		[ActiveIssue(6946, Configuration = ProviderName.InformixDB2, ErrorMessage = "ERROR [IX000]",
			Details = "The server rejects the literal. Measured on Informix.DB2, whose client lost the server text to a codepage error, so only the SQLSTATE is pinned.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6946")]
		public void ClientMemberLiteralArgumentInSetOperation([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ClientMemberRow.Data);

			var query = table
				.Select(r => new { r.Id, F = ClientAbove(r.Score, 5) })
				.Concat(table.Select(r => new { r.Id, F = false }));

			AssertQuery(query);
		}

		// Sybase ASE fails every query of this shape for another reason: a BIT column cannot hold the NULL of the other part (the issue).
		[ActiveIssue(6946, Configurations = [TestProvName.AllDuckDB, TestProvName.AllPostgreSQL, TestProvName.AllSqlCe, TestProvName.AllSqlServer, TestProvName.AllYdb], ErrorMessage = "Expected: 0{0}But was:  1",
			Details = "Score 3 is reported as greater than 5. Measured on DuckDB, PostgreSQL 9.2, 9.3, 9.5, 18 and 19, SqlCe, SQL Server 2017, 2022 and 2025 (MS client) and YDB; the other versions and clients of these families are untested.")]
		[ActiveIssue(6946, Configuration = TestProvName.AllFirebird3Plus, ErrorMessage = "conversion error from string \"5\"",
			Details = "The query fails on the literal. Measured on Firebird 3 and 5; Firebird 4 is untested.")]
		[ActiveIssue(6946, Configuration = TestProvName.AllClickHouse, ErrorTypeName = "LinqToDB.Common.LinqToDBConvertException", ErrorMessage = "Unsupported Int32 type mapping: Boolean",
			Details = "The query fails on the literal before it is sent to the database. Measured on all three ClickHouse clients.")]
		[ActiveIssue(6946, Configuration = ProviderName.InformixDB2, ErrorMessage = "ERROR [IX000]",
			Details = "The server rejects the literal. Measured on Informix.DB2, whose client lost the server text to a codepage error, so only the SQLSTATE is pinned.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6946")]
		public void ClientMemberLiteralInUnion([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ClientMemberRow.Data);

			// The two parts have different Ids, so UNION has no duplicates to remove.
			var query = table
				.Select(r => new { r.Id, F = Client(r.Score) > 5 })
				.Union(table.Select(r => new { Id = r.Id + 10, F = false }));

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/395")]
		public void UnionedProjectionsGroupedBySum([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var first  = db.Order.Where(x => x.ShipVia == 1).Select(x => new {x.ShipCountry, Via1 = x.Freight, Via2 = 0M,        Via3 = 0M});
			var second = db.Order.Where(x => x.ShipVia == 2).Select(x => new {x.ShipCountry, Via1 = 0M,        Via2 = x.Freight, Via3 = 0M});
			var third  = db.Order.Where(x => x.ShipVia == 3).Select(x => new {x.ShipCountry, Via1 = 0M,        Via2 = 0M,        Via3 = x.Freight});

			var allData = first.Union(second).Union(third)
					.GroupBy(x => x.ShipCountry)
					.Select(x => new
					{
						ShipCountry = x.Key,
						Via1 = x.Select(y => y.Via1).Sum(),
						Via2 = x.Select(y => y.Via2).Sum(),
						Via3 = x.Select(y => y.Via3).Sum(),
					});

			var data = allData.First();
			using (Assert.EnterMultipleScope())
			{
				// ok
				Assert.That(data.Via1,
							Is.EqualTo(first.Where(x => x.ShipCountry == data.ShipCountry).Sum(x => x.Via1)),
							"first aggregation sum mismatch");

				// ok
				Assert.That(data.Via2,
							Is.EqualTo(second.Where(x => x.ShipCountry == data.ShipCountry).Sum(x => x.Via2)),
							"second aggregation sum mismatch");

				// asserts
				Assert.That(data.Via3,
							Is.EqualTo(third.Where(x => x.ShipCountry == data.ShipCountry).Sum(x => x.Via3)),
							"third aggregation sum mismatch");
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5684")]
		public void NestedUnionAllWithOrderBy([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NestedUnionRow.Data);

			var query1 = table.Where(x => x.IsVisible);
			var query2 = table.Where(x => !x.IsVisible);
			var query3 = table.Where(x => x.Name.Length > 10);
			var query4 = table.Where(x => x.Name.Length < 1000);

			var union1 = query1.UnionAll(query2);
			var union2 = query3.UnionAll(query4);

			var unionAll = union1.UnionAll(union2);

			var ordered = unionAll.OrderByDescending(x => x.Name);

			var result = ordered.ToList();

			// Expected multiset via LINQ to Objects (order-independent: OrderBy(Name) is not a stable key with duplicates).
			var expected = NestedUnionRow.Data.Where(x => x.IsVisible)
				.Concat(NestedUnionRow.Data.Where(x => !x.IsVisible))
				.Concat(NestedUnionRow.Data.Where(x => x.Name.Length > 10))
				.Concat(NestedUnionRow.Data.Where(x => x.Name.Length < 1000))
				.Select(x => (x.Id, x.Name, x.IsVisible))
				.OrderBy(x => x.Id)
				.ToList();

			result.Select(x => (x.Id, x.Name, x.IsVisible))
				.OrderBy(x => x.Id)
				.ShouldBe(expected);
		}

		[Table]
		sealed class NestedUnionRow
		{
			[Column, PrimaryKey] public int    Id        { get; set; }
			[Column]             public string Name      { get; set; } = null!;
			[Column]             public bool   IsVisible { get; set; }

			public static readonly NestedUnionRow[] Data =
			{
				new() { Id = 1, Name = "Alpha", IsVisible = true  },
				new() { Id = 2, Name = "Beta",  IsVisible = false },
				new() { Id = 3, Name = "Gamma", IsVisible = true  },
			};
		}
	}
}
