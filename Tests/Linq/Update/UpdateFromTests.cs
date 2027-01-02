using System;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;
using LinqToDB.Tools.Comparers;

using NUnit.Framework;

using Shouldly;

namespace Tests.xUpdate
{
	[TestFixture]
	public partial class UpdateFromTests : TestBase
	{
		[Table]
		public partial class UpdatedEntities
		{
			[PrimaryKey, NotNull] public int id { get; set; }
			[Column] public int Value1 { get; set; }
			[Column] public int Value2 { get; set; }
			[Column] public int Value3 { get; set; }

			[Column] public int? RelationId { get; set; }

			[Association(ThisKey = "RelationId", OtherKey = "id")]
			public UpdateRelation? Relation;

		}

		[Table]
		public class UpdateRelation
		{
			[PrimaryKey, NotNull] public int id { get; set; }
			[Column] public int RelatedValue1 { get; set; }
			[Column] public int RelatedValue2 { get; set; }
			[Column] public int RelatedValue3 { get; set; }
		}

		[Table]
		public partial class NewEntities
		{
			[PrimaryKey, NotNull] public int id { get; set; }
			[Column] public int Value1 { get; set; }
			[Column] public int Value2 { get; set; }
			[Column] public int Value3 { get; set; }
		}

		private UpdatedEntities[] GenerateData()
		{
			return new UpdatedEntities[]
			{
				new UpdatedEntities {id = 0, Value1 = 01, Value2 = 01, Value3 = 03, RelationId = 0},
				new UpdatedEntities {id = 1, Value1 = 11, Value2 = 12, Value3 = 13, RelationId = 1},
				new UpdatedEntities {id = 2, Value1 = 21, Value2 = 22, Value3 = 23, RelationId = 2},
				new UpdatedEntities {id = 3, Value1 = 31, Value2 = 32, Value3 = 33, RelationId = 3},
			};
		}

		private UpdateRelation[] GenerateRelationData()
		{
			return new UpdateRelation[]
			{
				new UpdateRelation {id = 0, RelatedValue1 = 01, RelatedValue2 = 02, RelatedValue3 = 03},
				new UpdateRelation {id = 1, RelatedValue1 = 11, RelatedValue2 = 12, RelatedValue3 = 13},
				new UpdateRelation {id = 2, RelatedValue1 = 21, RelatedValue2 = 22, RelatedValue3 = 23},
				new UpdateRelation {id = 3, RelatedValue1 = 31, RelatedValue2 = 32, RelatedValue3 = 33},
			};
		}

		private NewEntities[] GenerateNewData()
		{
			return new NewEntities[]
			{
				new NewEntities {id = 0, Value1 = 0, Value2 = 0, Value3 = 0},
				new NewEntities {id = 1, Value1 = 1, Value2 = 1, Value3 = 1},
				new NewEntities {id = 2, Value1 = 2, Value2 = 2, Value3 = 2},
				new NewEntities {id = 3, Value1 = 3, Value2 = 3, Value3 = 3},
			};
		}

		[Obsolete("Remove test after API removed")]
		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UpdateTestWhereOld(
			[DataSources(TestProvName.AllMySql, ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllClickHouse)]
			string context)
		{
			var data = GenerateData();
			var newData = GenerateNewData();
			using var db = GetDataContext(context);
			using var forUpdates = db.CreateLocalTable(data);
			using var tempTable = db.CreateLocalTable(newData);
			var someId = 100;

			var recordsToUpdate =
					from c in forUpdates
					from t in tempTable
					where t.id == c.id && t.id != someId
					select new {c, t};

			var int1 = 11;
			var int2 = 22;
			var int3 = 33;

			recordsToUpdate.Update(forUpdates, v => new UpdatedEntities()
			{
				Value1 = v.c.Value1 * v.t.Value1 * int1,
				Value2 = v.c.Value2 * v.t.Value2 * int2,
				Value3 = v.c.Value3 * v.t.Value3 * int3,
			});

			var actual = forUpdates.Select(v => new
			{
				Id = v.id,
				Value1 = v.Value1,
				Value2 = v.Value2,
				Value3 = v.Value3,
			});

			var expected = data.Join(newData, c => c.id, t => t.id, (c, t) => new { c, t })
					.Select(v => new
					{
						Id = v.c.id,
						Value1 = v.c.Value1 * v.t.Value1 * int1,
						Value2 = v.c.Value2 * v.t.Value2 * int2,
						Value3 = v.c.Value3 * v.t.Value3 * int3,
					});

			AreEqual(expected, actual);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UpdateTestWhere(
			[DataSources(TestProvName.AllMySql, ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllClickHouse)]
			string context)
		{
			var data = GenerateData();
			var newData = GenerateNewData();
			using var db = GetDataContext(context);
			using var forUpdates = db.CreateLocalTable(data);
			using var tempTable = db.CreateLocalTable(newData);
			var someId = 100;

			var recordsToUpdate =
					from c in forUpdates
					from t in tempTable
					where t.id == c.id && t.id != someId
					select new {c, t};

			var int1 = 11;
			var int2 = 22;
			var int3 = 33;

			recordsToUpdate.Update(q => q.c, v => new UpdatedEntities()
			{
				Value1 = v.c.Value1 * v.t.Value1 * int1,
				Value2 = v.c.Value2 * v.t.Value2 * int2,
				Value3 = v.c.Value3 * v.t.Value3 * int3,
			});

			var actual = forUpdates.Select(v => new
			{
				Id = v.id,
				Value1 = v.Value1,
				Value2 = v.Value2,
				Value3 = v.Value3,
			});

			var expected = data.Join(newData, c => c.id, t => t.id, (c, t) => new { c, t })
					.Select(v => new
					{
						Id = v.c.id,
						Value1 = v.c.Value1 * v.t.Value1 * int1,
						Value2 = v.c.Value2 * v.t.Value2 * int2,
						Value3 = v.c.Value3 * v.t.Value3 * int3,
					});

			AreEqual(expected, actual);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UpdateTestJoin(
			[DataSources(ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllClickHouse)]
			string context)
		{
			var data = GenerateData();
			var newData = GenerateNewData();
			using var db = GetDataContext(context);
			using var forUpdates = db.CreateLocalTable(data);
			using var tempTable = db.CreateLocalTable(newData);
			var someId = 100;

			var recordsToUpdate =
					from c in forUpdates
					from t in tempTable.InnerJoin(t => t.id == c.id)
					where t.id != someId
					select new {c, t};

			var int1 = 11;
			var int2 = 22;
			var int3 = 33;

			recordsToUpdate
				.Set(v => v.c.Value1, v => v.c.Value1 * v.t.Value1 * int1)
				.Set(v => v.c.Value2, v => v.c.Value2 * v.t.Value2 * int2)
				.Set(v => v.c.Value3, v => v.c.Value3 * v.t.Value3 * int3)
				.Update();

			var actual = forUpdates.Select(v => new
			{
				Id = v.id,
				Value1 = v.Value1,
				Value2 = v.Value2,
				Value3 = v.Value3,
			});

			var expected = data.Join(newData, c => c.id, t => t.id, (c, t) => new { c, t })
					.Select(v => new
					{
						Id = v.c.id,
						Value1 = v.c.Value1 * v.t.Value1 * int1,
						Value2 = v.c.Value2 * v.t.Value2 * int2,
						Value3 = v.c.Value3 * v.t.Value3 * int3,
					});

			AreEqual(expected, actual);
		}

		[Test]
		public void UpdateTestJoinSkip(
			[IncludeDataSources(
				TestProvName.AllSqlServer,
				TestProvName.AllPostgreSQL)]
			string context)
		{
			var data = GenerateData();
			var newData = GenerateNewData();
			using var db = GetDataContext(context);
			using var forUpdates = db.CreateLocalTable(data);
			using var tempTable = db.CreateLocalTable(newData);
			var someId = 100;

			var recordsToUpdate =
					from c in forUpdates
					from t in tempTable.InnerJoin(t => t.id == c.id)
					where t.id != someId
					select new {c, t};

			var int1 = 11;
			var int2 = 22;
			var int3 = 33;

			recordsToUpdate.OrderBy(v => v.c.id).Skip(2)
				.Set(v => v.c.Value1, v => v.c.Value1 * v.t.Value1 * int1)
				.Set(v => v.c.Value2, v => v.c.Value2 * v.t.Value2 * int2)
				.Set(v => v.c.Value3, v => v.c.Value3 * v.t.Value3 * int3)
				.Update();

			var actual = forUpdates.Select(v => new
			{
				Id = v.id,
				Value1 = v.Value1,
				Value2 = v.Value2,
				Value3 = v.Value3,
			});

			var expected = data.Join(newData, c => c.id, t => t.id, (c, t) => new { c, t })
					.Select(v => new
					{
						Id = v.c.id,
						Value1 = v.c.id > 1 ? v.c.Value1 * v.t.Value1 * int1 : v.c.Value1,
						Value2 = v.c.id > 1 ? v.c.Value2 * v.t.Value2 * int2 : v.c.Value2,
						Value3 = v.c.id > 1 ? v.c.Value3 * v.t.Value3 * int3 : v.c.Value3,
					});

			AreEqual(expected, actual);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_UpdateWithTopOrderBy)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllMySql, ErrorMessage = ErrorHelper.MySql.Error_SkipInUpdate)]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UpdateTestJoinSkipTake(
			[DataSources(TestProvName.AllAccess, TestProvName.AllClickHouse, ProviderName.SqlCe)]
			string context)
		{
			var data = GenerateData();
			var newData = GenerateNewData();
			using var db = GetDataContext(context);
			using var forUpdates = db.CreateLocalTable(data);
			using var tempTable = db.CreateLocalTable(newData);
			var someId = 100;

			var recordsToUpdate =
					from c in forUpdates
					from t in tempTable.InnerJoin(t => t.id == c.id)
					where t.id != someId
					select new {c, t};

			var int1 = 11;
			var int2 = 22;
			var int3 = 33;

			recordsToUpdate.OrderBy(v => v.c.id).Skip(1).Take(2)
				.Set(v => v.c.Value1, v => v.c.Value1 * v.t.Value1 * int1)
				.Set(v => v.c.Value2, v => v.c.Value2 * v.t.Value2 * int2)
				.Set(v => v.c.Value3, v => v.c.Value3 * v.t.Value3 * int3)
				.Update();

			var actual = forUpdates.Select(v => new
			{
				Id = v.id,
				Value1 = v.Value1,
				Value2 = v.Value2,
				Value3 = v.Value3,
			});

			var expected = data.Join(newData, c => c.id, t => t.id, (c, t) => new { c, t })
					.Select(v => new
					{
						Id = v.c.id,
						Value1 = v.c.id > 0 && v.c.id < 3 ? v.c.Value1 * v.t.Value1 * int1 : v.c.Value1,
						Value2 = v.c.id > 0 && v.c.id < 3 ? v.c.Value2 * v.t.Value2 * int2 : v.c.Value2,
						Value3 = v.c.id > 0 && v.c.id < 3 ? v.c.Value3 * v.t.Value3 * int3 : v.c.Value3,
					});

			AreEqual(expected, actual);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UpdateTestJoinTake(
			[DataSources(TestProvName.AllAccess, TestProvName.AllSqlServer2005, TestProvName.AllMySql, TestProvName.AllClickHouse, ProviderName.SqlCe)]
			string context)
		{
			var data = GenerateData();
			var newData = GenerateNewData();
			using var db = GetDataContext(context);
			using var forUpdates = db.CreateLocalTable(data);
			using var tempTable = db.CreateLocalTable(newData);
			var someId = 100;

			var recordsToUpdate =
					from c in forUpdates
					from t in tempTable.InnerJoin(t => t.id == c.id)
					where t.id != someId
					select new {c, t};

			var int1 = 11;
			var int2 = 22;
			var int3 = 33;

			recordsToUpdate.Take(2)
				.Set(v => v.c.Value1, v => v.c.Value1 * v.t.Value1 * int1)
				.Set(v => v.c.Value2, v => v.c.Value2 * v.t.Value2 * int2)
				.Set(v => v.c.Value3, v => v.c.Value3 * v.t.Value3 * int3)
				.Update();

			var actual = forUpdates.Select(v => new
			{
				Id = v.id,
				Value1 = v.Value1,
				Value2 = v.Value2,
				Value3 = v.Value3,
			});

			var expected = data.Join(newData, c => c.id, t => t.id, (c, t) => new { c, t })
					.Select(v => new
					{
						Id = v.c.id,
						Value1 = v.c.id < 2 ? v.c.Value1 * v.t.Value1 * int1 : v.c.Value1,
						Value2 = v.c.id < 2 ? v.c.Value2 * v.t.Value2 * int2 : v.c.Value2,
						Value3 = v.c.id < 2 ? v.c.Value3 * v.t.Value3 * int3 : v.c.Value3,
					});

			AreEqual(expected, actual);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UpdateTestAssociation(
			[DataSources(ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllClickHouse)]
			string context)
		{
			var data = GenerateData();
			using var db = GetDataContext(context);
			using var forUpdates = db.CreateLocalTable(data);
			using var relations = db.CreateLocalTable(GenerateRelationData());

			var affected = forUpdates
					.Where(v => v.Relation!.RelatedValue1 == 11)
					.Set(v => v.Value1, v => v.Relation!.RelatedValue3)
					.Update();

			Assert.That(affected, Is.EqualTo(1));

			var updatedValue = forUpdates.Where(v => v.Relation!.RelatedValue1 == 11).Select(v => v.Value1).First();

			Assert.That(updatedValue, Is.EqualTo(13));
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UpdateTestAssociationAsUpdatable(
			[DataSources(ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllClickHouse)]
			string context)
		{
			var data = GenerateData();
			using var db = GetDataContext(context);
			using var forUpdates = db.CreateLocalTable<UpdatedEntities>(data);
			using var relations = db.CreateLocalTable(GenerateRelationData());

			var query = forUpdates
					.Where(v => v.Relation!.RelatedValue1 == 11);

			var updatable = query.AsUpdatable();
			updatable = updatable.Set(v => v.Value1, v => v.Relation!.RelatedValue3);

			var affected = updatable.Update();

			Assert.That(affected, Is.EqualTo(1));

			var updatedValue = forUpdates.Where(v => v.Relation!.RelatedValue1 == 11).Select(v => v.Value1).First();

			Assert.That(updatedValue, Is.EqualTo(13));
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UpdateTestAssociationSimple(
			[DataSources(TestProvName.AllInformix, TestProvName.AllClickHouse)]
			string context)
		{
			var data = GenerateData();
			using var db = GetDataContext(context);
			using var forUpdates = db.CreateLocalTable<UpdatedEntities>(data);
			using var relations = db.CreateLocalTable(GenerateRelationData());

			var affected = forUpdates
					.Where(v => v.Relation!.RelatedValue1 == 11)
					.Set(v => v.Value1, v => v.Value1 + v.Value2 + v.Value3)
					.Set(v => v.Value2, v => v.Value1 + v.Value2 + v.Value3)
					.Set(v => v.Value3, v => 1)
					.Update();

			Assert.That(affected, Is.EqualTo(1));

			var updatedValue = forUpdates.Where(v => v.Relation!.RelatedValue1 == 11)
					.Select(v => new {v.Value1, v.Value2, v.Value3})
					.First();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(updatedValue.Value1, Is.EqualTo(36));
				Assert.That(updatedValue.Value2, Is.EqualTo(36));
				Assert.That(updatedValue.Value3, Is.EqualTo(1));
			}
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UpdateTestAssociationSimpleAsUpdatable(
			[DataSources(TestProvName.AllInformix, TestProvName.AllClickHouse)]
			string context)
		{
			var data = GenerateData();
			using var db = GetDataContext(context);
			using var forUpdates = db.CreateLocalTable<UpdatedEntities>(data);
			using var relations = db.CreateLocalTable(GenerateRelationData());

			var query = forUpdates
					.Where(v => v.Relation!.RelatedValue1 == 11);

			var updatable = query.AsUpdatable();
			updatable = updatable.Set(v => v.Value1, v => v.Value1 + v.Value2 + v.Value3);
			updatable = updatable.Set(v => v.Value2, v => v.Value1 + v.Value2 + v.Value3);
			updatable = updatable.Set(v => v.Value3, v => 1);

			var affected = updatable.Update();

			Assert.That(affected, Is.EqualTo(1));

			var updatedValue = forUpdates.Where(v => v.Relation!.RelatedValue1 == 11)
					.Select(v => new {v.Value1, v.Value2, v.Value3})
					.First();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(updatedValue.Value1, Is.EqualTo(36));
				Assert.That(updatedValue.Value2, Is.EqualTo(36));
				Assert.That(updatedValue.Value3, Is.EqualTo(1));
			}
		}

		sealed class ParentTable
		{
			[PrimaryKey] public int Id { get; set; }
			public int Value { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(ChildTable.ParentId))]
			public ChildTable[] Children { get; set; } = null!;
		}

		sealed class ChildTable
		{
			[PrimaryKey] public int Id { get; set; }
			public int? ParentId { get; set; }
			public int Value { get; set; }

			[Association(ThisKey = nameof(ParentId), OtherKey = nameof(ParentTable.Id), CanBeNull = true)]
			public ParentTable? Parent { get; set; }
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UpdateParentTableFromChild(
			[DataSources(TestProvName.AllInformix, TestProvName.AllClickHouse)]
			string context)
		{
			using var db = GetDataContext(context);

			using var parents = db.CreateLocalTable(
			[
				new ParentTable { Id = 1, Value = 1 },
				new ParentTable { Id = 2, Value = 2 },
				new ParentTable { Id = 3, Value = 3 }
			]);

			using var children = db.CreateLocalTable(
			[
				new ChildTable { Id = 1, ParentId = 1, Value = 1 },
				new ChildTable { Id = 2, ParentId = 2, Value = 2 },
				new ChildTable { Id = 3, ParentId = 3, Value = 3 }
			]);

			var query =
				from c in children
				where c.Parent!.Id == 2
				select c.Parent;

			var updated  = query
				.Set(p => p.Value, p => p.Value * 10)
				.Update();

			Assert.That(updated, Is.EqualTo(1));

			var parentRecord = parents.First(p => p.Id == 2);
			Assert.That(parentRecord.Value, Is.EqualTo(20));
		}

		sealed class InsertFromWithConstantsTable
		{
			[PrimaryKey]
			public int Id { get; set; }
			public int? Value { get; set; }
			public string? Value1 { get; set; }
			public string? Value2 { get; set; }
			public string? Value3 { get; set; }
			public string? Value4 { get; set; }
		}

		[Test(Description = "Tests that client/duplicate columns not removed (v6.2.0 regression)")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		public void UpdateFromWithDuplicateSubqueryColumn_SingleOrDefault([DataSources(TestProvName.AllSqlCe, TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<InsertFromWithConstantsTable>();

			var id1 = 1;

			tb
				.Select(r => new
				{
					r,
					Value1 = tb.Where(r => r.Id == id1).Select(r => r.Value3).SingleOrDefault(),
					Value2 = "string 1",
				})
				.Update(
					x => x.r,
					x => new InsertFromWithConstantsTable()
					{
						Value1 = x.Value1,
						Value2 = x.Value1,
						Value3 = x.Value2,
						Value4 = x.Value2,
					});
		}

		[Test(Description = "Tests that client/duplicate columns not removed (v6.2.0 regression)")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		public void UpdateFromWithDuplicateSubqueryColumn_FirstOrDefault([DataSources(TestProvName.AllSqlCe, TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<InsertFromWithConstantsTable>();

			var id1 = 1;

			tb
				.Select(r => new
				{
					r,
					Value1 = tb.Where(r => r.Id == id1).Select(r => r.Value3).FirstOrDefault(),
					Value2 = "string 1",
				})
				.Update(
					x => x.r,
					x => new InsertFromWithConstantsTable()
					{
						Value1 = x.Value1,
						Value2 = x.Value1,
						Value3 = x.Value2,
						Value4 = x.Value2,
					});
		}

		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5413")]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UpdateFromSubqueryShouldBeOptimized([DataSources(TestProvName.AllSqlCe)] string context)
		{
			using var db = GetDataContext(context);

			using var _ = new DeletePerson(db);

			using var sourceTable = db.CreateLocalTable(
			[
				new UpdateSubquerySourceTable { Id = 1, FirstName = "FirstTooth", LastName  = "FirstFairy" },
				new UpdateSubquerySourceTable { Id = 2, FirstName = "SecondTooth", LastName = "SecondFairy" },
				new UpdateSubquerySourceTable { Id = 3, FirstName = "ThirdTooth", LastName  = "ThirdFairy" }
			]);

			var updateQuery =
				from x in sourceTable
				where x.Id == 1
				from canChange in sourceTable.Where(t => t.Id == x.Id + 1).DefaultIfEmpty()
				select new
				{
					record = x,
					NewValues = new
					{
						NewFirstName = canChange != null ? canChange.FirstName! : x.FirstName,
						NewLastName  = canChange != null ? canChange.LastName! : x.LastName
					}
				};

			var affectedCount = updateQuery
				.Set(x => x.record.FirstName, x => x.NewValues.NewFirstName)
				.Set(x => x.record.LastName,  x => x.NewValues.NewLastName)
				.Update();

			affectedCount.ShouldBe(1);

			var records = sourceTable.OrderBy(x => x.Id).ToList();

			records[0].FirstName.ShouldBe("SecondTooth");
			records[0].LastName.ShouldBe("SecondFairy");

			records[1].FirstName.ShouldBe("SecondTooth");
			records[1].LastName.ShouldBe("SecondFairy");

			records[2].FirstName.ShouldBe("ThirdTooth");
			records[2].LastName.ShouldBe("ThirdFairy");
		}

		static readonly UpdateSubquerySourceTable[] UnmatchedSourceData =
		[
			new UpdateSubquerySourceTable { Id = 1, FirstName = "FirstTooth",  LastName = "FirstFairy"  },
			new UpdateSubquerySourceTable { Id = 2, FirstName = "SecondTooth", LastName = null          },
			new UpdateSubquerySourceTable { Id = 3, FirstName = "ThirdTooth",  LastName = "ThirdFairy"  },
		];

		static string[] DumpSourceTable(ITable<UpdateSubquerySourceTable> table)
		{
			return table
				.OrderBy(x => x.Id)
				.ToList()
				.Select(x => $"{x.FirstName ?? "-"}:{x.LastName ?? "-"}")
				.ToArray();
		}

		// Row 3 has no Id 4 neighbour: its setter falls back to the row's own value. SQL CE rejects the statement.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6241")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", ProviderName.SqlCe, ErrorMessage = "error parsing the query")]
		public void UpdateFromSubqueryScalarCorrelatedValueKeepsUnmatched([DataSources] string context)
		{
			using var db          = GetDataContext(context);
			using var sourceTable = db.CreateLocalTable(UnmatchedSourceData);

			sourceTable
				.Where(x => x.Id == 1 || x.Id == 3)
				.Set(
					x => x.FirstName,
					x => (
						from s in db.SelectQuery(() => 1)
						from canChange in sourceTable
							.Where(t => t.Id == x.Id + 1)
							.DefaultIfEmpty()
						select canChange != null ? canChange.FirstName : x.FirstName
					)
					.Single())
				.Update();

			DumpSourceTable(sourceTable)
				.ShouldBe(["SecondTooth:FirstFairy", "SecondTooth:-", "ThirdTooth:ThirdFairy"]);
		}

		public enum LeftJoinSetterFallback
		{
			CoalesceToTarget,
			Constant,
			Concat,
			SecondJoin,
		}

		// Each setter computes a value that is not NULL when the first LEFT JOIN finds no row: row 3 has no Id 4 neighbour,
		// row 1 has one. SecondJoin reads a second LEFT JOIN that finds Id 2 for row 3. SQL CE rejects the statement.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6421")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", ProviderName.SqlCe, ErrorMessage = "error parsing the query")]
		// Informix stores the concatenation blank-padded (#6645)
		[ThrowsForProvider("Shouldly.ShouldAssertException", TestProvName.AllInformix,
			ErrorMessage = "[\"FirstTooth:SecondTooth! {0}\", \"SecondTooth:-\", \"ThirdTooth:! ",
			AlsoWhenParameter = "fallback", AlsoWhenValue = LeftJoinSetterFallback.Concat)]
		public void UpdateFromLeftJoinKeepsSetterValueWithoutMatch([DataSources] string context, [Values] LeftJoinSetterFallback fallback)
		{
			using var db          = GetDataContext(context);
			using var sourceTable = db.CreateLocalTable(UnmatchedSourceData);

			var query =
				from x in sourceTable
				from a in sourceTable.LeftJoin(a => a.Id == x.Id + 1)
				where x.Id == 1 || x.Id == 3
				select new { x, a };

			switch (fallback)
			{
				case LeftJoinSetterFallback.CoalesceToTarget:
				{
					query
						.Set(r => r.x.FirstName, r => r.a.FirstName ?? r.x.FirstName)
						.Set(r => r.x.LastName,  r => r.a.LastName  ?? r.x.LastName)
						.Update();
					break;
				}

				case LeftJoinSetterFallback.Constant:
				{
					query
						.Set(r => r.x.FirstName, r => r.a != null ? r.a.FirstName : "none")
						.Update();
					break;
				}

				case LeftJoinSetterFallback.Concat:
				{
					query
						.Set(r => r.x.LastName, r => r.a.FirstName + "!")
						.Update();
					break;
				}

				case LeftJoinSetterFallback.SecondJoin:
				{
					var twoJoins =
						from x in sourceTable
						from a in sourceTable.LeftJoin(a => a.Id == x.Id + 1)
						from b in sourceTable.LeftJoin(b => b.Id == x.Id - 1)
						where x.Id == 1 || x.Id == 3
						select new { x, a, b };

					twoJoins
						.Set(r => r.x.LastName, r => r.a.FirstName ?? r.b.FirstName)
						.Update();
					break;
				}
			}

			// ASE stores the empty string the NULL operand becomes as a single space
			var emptyConcat = context.IsAnyOf(TestProvName.AllSybase) ? " !" : "!";

			string[] expected = fallback switch
			{
				LeftJoinSetterFallback.CoalesceToTarget => ["SecondTooth:FirstFairy", "SecondTooth:-", "ThirdTooth:ThirdFairy"],
				LeftJoinSetterFallback.Constant         => ["SecondTooth:FirstFairy", "SecondTooth:-", "none:ThirdFairy"],
				LeftJoinSetterFallback.Concat           => ["FirstTooth:SecondTooth!", "SecondTooth:-", $"ThirdTooth:{emptyConcat}"],
				_                                       => ["FirstTooth:SecondTooth", "SecondTooth:-", "ThirdTooth:SecondTooth"],
			};

			DumpSourceTable(sourceTable)
				.ShouldBe(expected);
		}

		[Table]
		sealed class SetterSubqueryParent
		{
			[PrimaryKey] public int  Id { get; set; }
			[Column]     public int? N  { get; set; }

			public static readonly SetterSubqueryParent[] Data =
			[
				new() { Id = 1 },
				new() { Id = 2 },
				new() { Id = 6 },
			];
		}

		[Table]
		sealed class SetterSubqueryChild
		{
			[PrimaryKey] public int Id       { get; set; }
			[Column]     public int ParentId { get; set; }

			public static readonly SetterSubqueryChild[] Data =
			[
				new() { Id = 11, ParentId = 1 },
				new() { Id = 21, ParentId = 2 },
				new() { Id = 22, ParentId = 2 },
				new() { Id = 61, ParentId = 6 },
			];
		}

		[Table]
		sealed class SetterSubqueryGrandChild
		{
			[PrimaryKey]      public int Id       { get; set; }
			[Column]          public int ParentId { get; set; }
			[Column, NotNull] public int ChildId  { get; set; }

			public static readonly SetterSubqueryGrandChild[] Data =
			[
				new() { Id = 111, ParentId = 1, ChildId = 11 },
				new() { Id = 221, ParentId = 2, ChildId = 22 },
			];
		}

		// Parent 6 has no grandchild. The SQL CE server and the Microsoft Access drivers reject a sub-query in SET, as in
		// UpdateFromScalarSettersSharingCorrelatedTakeSubquery. ClickHouse and YDB refuse a correlated sub-query; in a setter
		// the error names no reason (#5590). Sybase refuses an aggregate over columns of both queries.
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", ProviderName.SqlCe, ErrorMessage = "error parsing the query")]
		[ThrowsForProvider("AdoNetCore.AseClient.AseException", ProviderName.SybaseManaged, ErrorMessage = "Cannot perform an aggregate function on a column from a table not declared in the same subquery")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "Operation must use an updateable query")]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "Operation must use an updateable query")]
		[ThrowsCannotBeConverted(TestProvName.AllClickHouse, TestProvName.AllYdb)]
		[ActiveIssue(6988, Configurations = [TestProvName.AllSQLite, TestProvName.AllDuckDB, TestProvName.AllPostgreSQL], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "is missing{0}[{ Id = 6, N = 68 }]{1}is missing{2}[{ Id = 6, N =  }]",
			Details = "NULL is stored instead of 68 for the parent without a grandchild. Measured on SQLite.MS, SQLite.Classic, DuckDB and PostgreSQL 9.2, 9.3, 9.5, 18 and 19, direct and remote; PostgreSQL 10 to 17 and the MiniProfiler configurations are not measured.")]
		[ActiveIssue(6993, Configuration = TestProvName.AllSqlServer, ErrorMessage = "Multiple columns are specified in an aggregated expression containing an outer reference",
			Details = "The server refuses an aggregate over a column of the sub-query and a column of the outer row. Measured on SQL Server 2017, 2022 and 2025 with Microsoft.Data.SqlClient, direct and remote; other versions and System.Data.SqlClient were not run.")]
		[ActiveIssue(6993, Configuration = TestProvName.AllSapHana, ErrorMessage = "because the GROUP BY clause or an aggregation function does not contain it",
			Details = "The server refuses an aggregate over a column of the sub-query and a column of the outer row. Measured on SAP HANA with the native client, direct and remote; ODBC was not run.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6988")]
		public void UpdateSetterSubqueryKeepsFallbackWithoutMatch([DataSources] string context)
		{
			using var db            = GetDataContext(context);
			using var parents       = db.CreateLocalTable(SetterSubqueryParent.Data);
			using var children      = db.CreateLocalTable(SetterSubqueryChild.Data);
			using var grandChildren = db.CreateLocalTable(SetterSubqueryGrandChild.Data);

			var query =
				from p in parents
				from g in grandChildren.LeftJoin(g => g.ParentId == p.Id)
				select new { p, g };

			query
				.Set(
					x => x.p.N,
					x => children
						.Where(c => c.ParentId == x.p.Id)
						.Max(c => c.Id + ((int?)x.g.ChildId ?? 7)))
				.Update();

			var rows = parents
				.Select(p => new { p.Id, p.N })
				.ToList();

			var expected = new[]
			{
				new { Id = 1, N = (int?)22 },
				new { Id = 2, N = (int?)44 },
				new { Id = 6, N = (int?)68 },
			};

			rows.ShouldBe(expected, ignoreOrder: true);
		}

		// Parent 6 has no grandchild. SQL CE, Access, ClickHouse and YDB refuse the statement, as in
		// UpdateSetterSubqueryKeepsFallbackWithoutMatch.
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", ProviderName.SqlCe, ErrorMessage = "error parsing the query")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "Operation must use an updateable query")]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "Operation must use an updateable query")]
		[ThrowsCannotBeConverted(TestProvName.AllClickHouse, TestProvName.AllYdb)]
		[ActiveIssue(6988, Configurations = [TestProvName.AllSQLite, TestProvName.AllDuckDB, TestProvName.AllPostgreSQL], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "is missing{0}[{ Id = 6, N = 1 }]{1}is missing{2}[{ Id = 6, N = 0 }]",
			Details = "0 is stored instead of 1 for the parent without a grandchild. Measured on SQLite.MS, SQLite.Classic, DuckDB and PostgreSQL 9.2, 9.3, 9.5, 18 and 19, direct and remote; PostgreSQL 10 to 17 and the MiniProfiler configurations are not measured.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6988")]
		public void UpdateSetterSubqueryKeepsNullCheckWithoutMatch([DataSources] string context)
		{
			using var db            = GetDataContext(context);
			using var parents       = db.CreateLocalTable(SetterSubqueryParent.Data);
			using var children      = db.CreateLocalTable(SetterSubqueryChild.Data);
			using var grandChildren = db.CreateLocalTable(SetterSubqueryGrandChild.Data);

			var query =
				from p in parents
				from g in grandChildren.LeftJoin(g => g.ParentId == p.Id)
				select new { p, g };

			query
				.Set(
					x => x.p.N,
#pragma warning disable CS0472 // comparison of non-null int? with null
					x => children.Count(c => c.ParentId == x.p.Id && (int?)x.g.ChildId == null))
#pragma warning restore CS0472
				.Update();

			var rows = parents
				.Select(p => new { p.Id, p.N })
				.ToList();

			var expected = new[]
			{
				new { Id = 1, N = (int?)0 },
				new { Id = 2, N = (int?)0 },
				new { Id = 6, N = (int?)1 },
			};

			rows.ShouldBe(expected, ignoreOrder: true);
		}

		// Parent 6 has no grandchild. SQL CE rejects the statement, as in UpdateFromLeftJoinKeepsSetterValueWithoutMatch.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6988")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", ProviderName.SqlCe, ErrorMessage = "error parsing the query")]
		public void UpdateSetterWithoutSubqueryKeepsFallbackWithoutMatch([DataSources] string context)
		{
			using var db            = GetDataContext(context);
			using var parents       = db.CreateLocalTable(SetterSubqueryParent.Data);
			using var grandChildren = db.CreateLocalTable(SetterSubqueryGrandChild.Data);

			var query =
				from p in parents
				from g in grandChildren.LeftJoin(g => g.ParentId == p.Id)
				select new { p, g };

			query
				.Set(x => x.p.N, x => (int?)x.g.ChildId ?? 7)
				.Update();

			var rows = parents
				.Select(p => new { p.Id, p.N })
				.ToList();

			var expected = new[]
			{
				new { Id = 1, N = (int?)11 },
				new { Id = 2, N = (int?)22 },
				new { Id = 6, N = (int?)7  },
			};

			rows.ShouldBe(expected, ignoreOrder: true);
		}

		// The Max subquery of UpdateSetterSubqueryKeepsFallbackWithoutMatch, read in a Select over the same join
		[ActiveIssue(6993, Configuration = TestProvName.AllSqlServer, ErrorMessage = "Multiple columns are specified in an aggregated expression containing an outer reference",
			Details = "The server refuses an aggregate over a column of the sub-query and a column of the outer row. Measured on SQL Server 2017, 2022 and 2025 with Microsoft.Data.SqlClient, direct and remote; other versions and System.Data.SqlClient were not run.")]
		[ActiveIssue(6993, Configuration = TestProvName.AllSapHana, ErrorMessage = "because the GROUP BY clause or an aggregation function does not contain it",
			Details = "The server refuses an aggregate over a column of the sub-query and a column of the outer row. Measured on SAP HANA with the native client, direct and remote; ODBC was not run.")]
		[ActiveIssue(6993, Configuration = ProviderName.SqlCe, ErrorMessage = "Aggregates on the right side of an APPLY cannot reference columns from the left side",
			Details = "The server refuses an aggregate over a column of the sub-query and a column of the outer row. Measured on SqlCe, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6988")]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsForProvider("AdoNetCore.AseClient.AseException", ProviderName.SybaseManaged, ErrorMessage = "Cannot perform an aggregate function on a column from a table not declared in the same subquery")]
		public void SetterSubqueryInSelectKeepsFallbackWithoutMatch([DataSources] string context)
		{
			using var db            = GetDataContext(context);
			using var parents       = db.CreateLocalTable(SetterSubqueryParent.Data);
			using var children      = db.CreateLocalTable(SetterSubqueryChild.Data);
			using var grandChildren = db.CreateLocalTable(SetterSubqueryGrandChild.Data);

			var query =
				from p in parents
				from g in grandChildren.LeftJoin(g => g.ParentId == p.Id)
				select new
				{
					p.Id,
					Highest = children
						.Where(c => c.ParentId == p.Id)
						.Max(c => c.Id + ((int?)g.ChildId ?? 7)),
				};

			var expected = new[]
			{
				new { Id = 1, Highest = 22 },
				new { Id = 2, Highest = 44 },
				new { Id = 6, Highest = 68 },
			};

			query
				.ToList()
				.ShouldBe(expected, ignoreOrder: true);
		}

		// The Count subquery of UpdateSetterSubqueryKeepsNullCheckWithoutMatch, read in a Select over the same join
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6988")]
		[ThrowsRequiresCorrelatedSubquery]
		public void SetterSubqueryInSelectKeepsNullCheckWithoutMatch([DataSources] string context)
		{
			using var db            = GetDataContext(context);
			using var parents       = db.CreateLocalTable(SetterSubqueryParent.Data);
			using var children      = db.CreateLocalTable(SetterSubqueryChild.Data);
			using var grandChildren = db.CreateLocalTable(SetterSubqueryGrandChild.Data);

			var query =
				from p in parents
				from g in grandChildren.LeftJoin(g => g.ParentId == p.Id)
				select new
				{
					p.Id,
#pragma warning disable CS0472 // comparison of non-null int? with null
					Missing = children.Count(c => c.ParentId == p.Id && (int?)g.ChildId == null),
#pragma warning restore CS0472
				};

			var expected = new[]
			{
				new { Id = 1, Missing = 0 },
				new { Id = 2, Missing = 0 },
				new { Id = 6, Missing = 1 },
			};

			query
				.ToList()
				.ShouldBe(expected, ignoreOrder: true);
		}

		[Table]
		sealed class UpdateKeylessTarget
		{
			[Column] public int     Id        { get; set; }
			[Column] public string? FirstName { get; set; }
			[Column] public string? LastName  { get; set; }
		}

		// A keyless target is matched to its own row on every column, NULLs included, under every CompareNulls mode: row 1
		// has a NULL there and a neighbour, row 3 has neither, and the two Id 5 rows differ only by a NULL. SQL CE rejects
		// the statement. YDB is left out: it needs a primary key on every table, and this target must have none.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6421")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", ProviderName.SqlCe, ErrorMessage = "error parsing the query")]
		public void UpdateFromLeftJoinKeylessTargetRowWithNull([DataSources(TestProvName.AllYdb)] string context, [Values] CompareNulls compareNulls)
		{
			using var db          = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var sourceTable = db.CreateLocalTable(UnmatchedSourceData);
			using var targets     = db.CreateLocalTable(
			[
				new UpdateKeylessTarget { Id = 1, FirstName = "One",   LastName = null },
				new UpdateKeylessTarget { Id = 3, FirstName = "Three", LastName = "B"  },
				new UpdateKeylessTarget { Id = 5, FirstName = "P",     LastName = null },
				new UpdateKeylessTarget { Id = 5, FirstName = "P",     LastName = "B"  },
			]);

			var query =
				from x in targets
				from a in sourceTable.LeftJoin(a => a.Id == x.Id + 1)
				select new { x, a };

			query
				.Set(r => r.x.FirstName, r => r.a.FirstName ?? r.x.LastName)
				.Update();

			var records = targets
				.ToList()
				.Select(x => $"{x.Id}:{x.FirstName ?? "-"}:{x.LastName ?? "-"}")
				.OrderBy(x => x, StringComparer.Ordinal)
				.ToArray();

			records.ShouldBe(["1:SecondTooth:-", "3:B:B", "5:-:-", "5:B:B"]);
		}

		// The same keyless match with the target second in FROM: the later join reads it, so the target is joined back to
		// its own rows. YDB is left out, as above.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6421")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", ProviderName.SqlCe, ErrorMessage = "error parsing the query")]
		public void UpdateFromJoinedKeylessTargetRowWithNull([DataSources(TestProvName.AllYdb)] string context, [Values] CompareNulls compareNulls)
		{
			using var db          = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var sourceTable = db.CreateLocalTable(UnmatchedSourceData);
			using var targets     = db.CreateLocalTable(
			[
				new UpdateKeylessTarget { Id = 1, FirstName = "One",   LastName = null },
				new UpdateKeylessTarget { Id = 3, FirstName = "Three", LastName = "B"  },
			]);

			var query =
				from s in sourceTable
				from x in targets.InnerJoin(x => x.Id == s.Id)
				from a in sourceTable.LeftJoin(a => a.Id == x.Id + 1)
				select new { x, a };

			query
				.Set(r => r.x.FirstName, r => r.a.FirstName ?? r.x.LastName)
				.Update();

			var records = targets
				.ToList()
				.Select(x => $"{x.Id}:{x.FirstName ?? "-"}:{x.LastName ?? "-"}")
				.OrderBy(x => x, StringComparer.Ordinal)
				.ToArray();

			records.ShouldBe(["1:SecondTooth:-", "3:B:B"]);
		}

		// The same keyless match under DISTINCT, which keeps the target out of a plain UPDATE: it is joined back to its own
		// rows. Access rejects the statement; ClickHouse is sent an UPDATE it cannot parse, where the other shapes get the
		// correlated-update error. YDB is left out, as above.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6421")]
		[ActiveIssue(6641, Configuration = ProviderName.ClickHouseDriver, ErrorTypeName = "ClickHouse.Driver.ClickHouseServerException", ErrorMessage = "Syntax error")]
		[ActiveIssue(6641, Configuration = ProviderName.ClickHouseOctonica, ErrorTypeName = "Octonica.ClickHouseClient.Exceptions.ClickHouseServerException", ErrorMessage = "Syntax error")]
		[ActiveIssue(6641, Configuration = ProviderName.ClickHouseMySql, ErrorTypeName = "MySqlConnector.MySqlException", ErrorMessage = "Syntax error")]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", ProviderName.SqlCe, ErrorMessage = "error parsing the query")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "updateable query")]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "updateable query")]
		public void UpdateFromDistinctKeylessTargetRowWithNull([DataSources(TestProvName.AllYdb)] string context, [Values] CompareNulls compareNulls)
		{
			using var db          = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var sourceTable = db.CreateLocalTable(UnmatchedSourceData);
			using var targets     = db.CreateLocalTable(
			[
				new UpdateKeylessTarget { Id = 1, FirstName = "One",   LastName = null },
				new UpdateKeylessTarget { Id = 3, FirstName = "Three", LastName = "B"  },
			]);

			var query =
				from x in targets
				from a in sourceTable.LeftJoin(a => a.Id == x.Id + 1)
				select new { x, a };

			query
				.Distinct()
				.Set(r => r.x.FirstName, r => r.a.FirstName ?? r.x.LastName)
				.Update();

			var records = targets
				.ToList()
				.Select(x => $"{x.Id}:{x.FirstName ?? "-"}:{x.LastName ?? "-"}")
				.OrderBy(x => x, StringComparer.Ordinal)
				.ToArray();

			records.ShouldBe(["1:SecondTooth:-", "3:B:B"]);
		}

		[Table]
		sealed class UpdateAllNullableTarget
		{
			[Column] public int?    Id   { get; set; }
			[Column] public string? Name { get; set; }
		}

		// The target on the NULL-extended side of a LEFT JOIN, every column nullable: parent 1 finds its row, which is
		// updated; parent 2 finds none, and the all-NULL row must not stand in for that missing row. The LikeSql modes only:
		// under LikeClr the WHERE EXISTS rewrite (Oracle, DB2, Firebird, SAP HANA) updates that row, as it does on master.
		// YDB is left out, as above.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		public void UpdateOuterJoinedKeylessTargetKeepsAllNullRow(
			[DataSources(TestProvName.AllYdb)]                                   string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db      = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var targets = db.CreateLocalTable(
			[
				new UpdateAllNullableTarget { Id = null, Name = null },
				new UpdateAllNullableTarget { Id = 1,    Name = "B"  },
			]);

			var query =
				from p in db.Parent
				from t in targets.LeftJoin(t => t.Id == p.ParentID)
				where p.ParentID == 1 || p.ParentID == 2
				select t;

			query
				.Set(t => t.Name, "x")
				.Update();

			var records = targets
				.ToList()
				.Select(t => $"{t.Id?.ToString() ?? "-"}:{t.Name ?? "-"}")
				.OrderBy(x => x, StringComparer.Ordinal)
				.ToArray();

			records.ShouldBe(["-:-", "1:x"]);
		}

		// The same under DISTINCT, which keeps the target out of a plain UPDATE: it is joined back to its own rows. The LikeSql
		// modes only: under LikeClr that match takes the all-NULL row for the missing one on every provider, as on master.
		// Access rejects the statement; ClickHouse is sent one it cannot parse. YDB is left out, as above.
		[Test]
		[ActiveIssue(6641, Configuration = ProviderName.ClickHouseDriver, ErrorTypeName = "ClickHouse.Driver.ClickHouseServerException", ErrorMessage = "Syntax error")]
		[ActiveIssue(6641, Configuration = ProviderName.ClickHouseOctonica, ErrorTypeName = "Octonica.ClickHouseClient.Exceptions.ClickHouseServerException", ErrorMessage = "Syntax error")]
		[ActiveIssue(6641, Configuration = ProviderName.ClickHouseMySql, ErrorTypeName = "MySqlConnector.MySqlException", ErrorMessage = "Syntax error")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "updateable query")]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "updateable query")]
		public void UpdateOuterJoinedDistinctKeylessTargetKeepsAllNullRow(
			[DataSources(TestProvName.AllYdb)]                                   string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db      = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var targets = db.CreateLocalTable(
			[
				new UpdateAllNullableTarget { Id = null, Name = null },
				new UpdateAllNullableTarget { Id = 1,    Name = "B"  },
			]);

			var query =
				from p in db.Parent
				from t in targets.LeftJoin(t => t.Id == p.ParentID)
				where p.ParentID == 1 || p.ParentID == 2
				select t;

			query
				.Distinct()
				.Set(t => t.Name, "x")
				.Update();

			var records = targets
				.ToList()
				.Select(t => $"{t.Id?.ToString() ?? "-"}:{t.Name ?? "-"}")
				.OrderBy(x => x, StringComparer.Ordinal)
				.ToArray();

			records.ShouldBe(["-:-", "1:x"]);
		}

		// A setter that is NULL whenever the LEFT JOIN finds no row keeps the correlated SET subquery: no WHERE EXISTS on
		// the providers that rewrite UPDATE FROM through it. SQL CE rejects the statement.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6421")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", ProviderName.SqlCe, ErrorMessage = "error parsing the query")]
		public void UpdateFromLeftJoinNullPropagatingSettersKeepFold([DataSources] string context)
		{
			using var db          = GetDataContext(context);
			using var sourceTable = db.CreateLocalTable(UnmatchedSourceData);

			var query =
				from x in sourceTable
				from a in sourceTable.LeftJoin(a => a.Id == x.Id + 1)
				where x.Id == 1 || x.Id == 3
				select new { x, a };

			query
				.Set(r => r.x.FirstName, r => r.a.FirstName)
				.Set(r => r.x.LastName,  r => r.a.FirstName!.ToUpper())
				.Update();

			if (context.IsAnyOf(TestProvName.AllOracle, TestProvName.AllFirebird, TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllSybase))
				LastQuery!.ShouldNotContain("EXISTS");

			DumpSourceTable(sourceTable)
				.ShouldBe(["SecondTooth:SECONDTOOTH", "SecondTooth:-", "-:-"]);
		}

		[Table]
		sealed class LicenceRow
		{
			[PrimaryKey] public int      Id        { get; set; }
			[Column]     public int      Seats     { get; set; }
			[Column]     public DateTime ExpiresOn { get; set; }
		}

		[Table]
		sealed class PromoRow
		{
			[PrimaryKey, NotNull]                     public string    Code      { get; set; } = null!;
			[Column]                                  public int?      Seats     { get; set; }
			[Column]                                  public DateTime? ExpiresOn { get; set; }
		}

		// the SQL CE server rejects any sub-query in SET
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6421")]
		public void UpdateFromLeftJoinOnKeyKeepsSetterFallbackForUnmatched(
			// Oracle, DB2, Firebird, Informix, SAP HANA: UPDATE FROM goes through GetAlternativeUpdate; SQLite is the control
			[IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllDB2, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllSapHana, TestProvName.AllSqlCe, TestProvName.AllSQLiteBase)] string context)
		{
			var originalEnd = new DateTime(2026, 1, 1, 0, 0, 0);
			var trialEnd    = new DateTime(2026, 6, 1, 0, 0, 0);
			var trialSeats  = 3;
			var promoCode   = "unknown";

			using var db       = GetDataContext(context);
			using var licences = db.CreateLocalTable(
			[
				new LicenceRow { Id = 1, Seats = 5, ExpiresOn = originalEnd },
				new LicenceRow { Id = 2, Seats = 7, ExpiresOn = originalEnd },
			]);
			using var promos = db.CreateLocalTable(
			[
				new PromoRow { Code = "other", Seats = 10, ExpiresOn = new DateTime(2027, 1, 1, 0, 0, 0) },
			]);

			var query =
				from licence in licences
				from promo in promos.LeftJoin(p => p.Code == promoCode)
				where licence.Id == 1
				select new { licence, promo };

			query
				.Set(x => x.licence.Seats,     x => x.promo.Seats     ?? trialSeats)
				.Set(x => x.licence.ExpiresOn, x => x.promo.ExpiresOn ?? trialEnd)
				.Update();

			var updated = licences
				.Where(l => l.Id == 1)
				.Single();

			updated.Seats.ShouldBe(trialSeats);
			updated.ExpiresOn.ShouldBe(trialEnd);

			var untouched = licences
				.Where(l => l.Id == 2)
				.Single();

			untouched.Seats.ShouldBe(7);
			untouched.ExpiresOn.ShouldBe(originalEnd);
		}

		[Obsolete("Remove test after API removed")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2330")]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UpdateFromJoinWithMaxSubqueryOld([DataSources(TestProvName.AllClickHouse, ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);

			var q = from w in db.Parent
					join b in db.Child on w.ParentID equals b.ParentID
					where b.ChildID == (from b2 in db.Child select b2.ParentID).Max()
						// to avoid actual update
						&& b.ChildID == -1
					select new { w, b };

			q.Update(db.Parent, obj => new Model.Parent()
			{
				Value1 = obj.b.ChildID
			});
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2330")]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UpdateFromJoinWithMaxSubquery([DataSources(TestProvName.AllClickHouse, ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);

			var q = from w in db.Parent
					join b in db.Child on w.ParentID equals b.ParentID
					where b.ChildID == (from b2 in db.Child select b2.ParentID).Max()
						// to avoid actual update
						&& b.ChildID == -1
					select new { w, b };

			q.Update(q => q.w, obj => new Model.Parent()
			{
				Value1 = obj.b.ChildID
			});
		}

		[ActiveIssue(2815, Configuration = TestProvName.AllClickHouse, ErrorTypeName = "LinqToDB.LinqToDBException",
			ErrorMessage = "Feature not supported by database: Correlated UPDATE",
			Details = "ClickHouse is refused by linq2db before any SQL is sent, so it is the one provider here with a stable message. Does not collide with the co-sited ThrowsRequiresCorrelatedSubquery(simple: true), which covers YDB only.")]
		[ActiveIssue(2815, Configurations = [ TestProvName.AllSqlServer, TestProvName.AllSQLite, ProviderName.SqlCe, TestProvName.AllPostgreSQL, TestProvName.AllOracle11, TestProvName.AllMySql, TestProvName.AllDuckDB, TestProvName.AllNativeAccess ],
			Details = "no-declaration: one mechanism - the generated UPDATE references a table that is not in scope for it - reported eight ways: 'The multi-part identifier \"u.Id\" could not be bound', 'no such column: UpdateFromTarget.Id', 'Unknown column u.Id in on clause', ORA-00904 invalid identifier, 42P01 invalid reference to FROM-clause entry, a SqlCe parse error, a DuckDB binder error, and Access splitting between an ODBC 42000 and an OleDb 'Syntax error in JOIN operation'. LibRed parses the form and is excluded.")]
		[Obsolete("Remove test after API removed")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2815")]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UpdateFromChainedLeftJoinsOld([DataSources(false)] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable<UpdateFromTarget>();
			using var t2 = db.CreateLocalTable<UpdateFromIsoLookup>();
			using var t3 = db.CreateLocalTable<UpdateFromChannelLookup>();

			var query = (from ext in t1
						 from source in t2.LeftJoin(c => c.ISO == ext.SRC_BIC)
						 from destination in t2.LeftJoin(c => c.ISO == ext.DES_BIC)
						 let sepa = source.SEPA && destination.SEPA
							? source.ISO == destination.ISO
								? EnumType.Sepa
								: EnumType.SepaCrossBorder
							: EnumType.Foreign
						 from channel in t3.LeftJoin(c => c.TreasuryCenter == ext.TREA_CENT
							&& c.BIC == ext.SRC_BIC
							&& c.Sepa == sepa)
						 where ext.NOT_HANDLED == 2 && ext.TRANS_CHANNEL == null
						 select channel);

			query.Update(t1, x => new UpdateFromTarget()
			{
				TRANS_CHANNEL = ((TransChannel?)x.Trans_Channel) ?? TransChannel.Swift,
				IDF = x.Idf
			});
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2815")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UpdateFromChainedLeftJoins([DataSources(false, ProviderName.SqlCe, TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable(UpdateFromTarget.Data);
			using var t2 = db.CreateLocalTable(UpdateFromIsoLookup.Data);
			using var t3 = db.CreateLocalTable(UpdateFromChannelLookup.Data);

			var query = (from ext in t1
						 from source in t2.LeftJoin(c => c.ISO == ext.SRC_BIC)
						 from destination in t2.LeftJoin(c => c.ISO == ext.DES_BIC)
						 let sepa = source.SEPA && destination.SEPA
							? source.ISO == destination.ISO
								? EnumType.Sepa
								: EnumType.SepaCrossBorder
							: EnumType.Foreign
						 from channel in t3.LeftJoin(c => c.TreasuryCenter == ext.TREA_CENT
							&& c.BIC == ext.SRC_BIC
							&& c.Sepa == sepa)
						 where ext.NOT_HANDLED == 2 && ext.TRANS_CHANNEL == null
						 select new {channel, ext });

			var cnt = query.Update(q => q.ext, x => new UpdateFromTarget()
			{
				TRANS_CHANNEL = ((TransChannel?)x.channel.Trans_Channel) ?? TransChannel.Swift,
				IDF = (int?)x.channel.Idf ?? 0
			});

			Assert.That(cnt, Is.EqualTo(8));

			var res = t1.OrderBy(r => r.SRC_BIC).ThenBy(r => r.DES_BIC).ToArray();

			AreEqual(res, UpdateFromTarget.Expected, ComparerBuilder.GetEqualityComparer<UpdateFromTarget>());
		}

		enum EnumType
		{
			Sepa,
			SepaCrossBorder,
			Foreign
		}

		enum TransChannel
		{
			Tardy,
			Swift,

		}

		[Table]
		sealed class UpdateFromTarget
		{
			[PrimaryKey] public int Id { get; set; }
			[Column] public int SRC_BIC { get; set; }
			[Column] public int DES_BIC { get; set; }
			[Column] public int IDF { get; set; }
			[Column] public int TREA_CENT { get; set; }
			[Column] public int NOT_HANDLED { get; set; }
			[Column] public TransChannel? TRANS_CHANNEL { get; set; }

			public static readonly UpdateFromTarget[] Data =
			[
				new UpdateFromTarget() { Id = 1, SRC_BIC = 1, DES_BIC = 1, IDF = 1, TREA_CENT = 1, NOT_HANDLED = 1, TRANS_CHANNEL = null },
				new UpdateFromTarget() { Id = 2, SRC_BIC = 2, DES_BIC = 3, IDF = 1, TREA_CENT = 1, NOT_HANDLED = 2, TRANS_CHANNEL = TransChannel.Swift },
				new UpdateFromTarget() { Id = 3, SRC_BIC = 4, DES_BIC = 4, IDF = 1, TREA_CENT = 1, NOT_HANDLED = 1, TRANS_CHANNEL = null },
				new UpdateFromTarget() { Id = 4, SRC_BIC = 5, DES_BIC = 6, IDF = 1, TREA_CENT = 1, NOT_HANDLED = 2, TRANS_CHANNEL = null },
				new UpdateFromTarget() { Id = 5, SRC_BIC = 7, DES_BIC = 7, IDF = 1, TREA_CENT = 1, NOT_HANDLED = 2, TRANS_CHANNEL = null },
				new UpdateFromTarget() { Id = 6, SRC_BIC = 8, DES_BIC = 8, IDF = 1, TREA_CENT = 1, NOT_HANDLED = 2, TRANS_CHANNEL = null },
				new UpdateFromTarget() { Id = 7, SRC_BIC = 9, DES_BIC = 9, IDF = 1, TREA_CENT = 1, NOT_HANDLED = 2, TRANS_CHANNEL = null },
				new UpdateFromTarget() { Id = 8, SRC_BIC = 9, DES_BIC = 10, IDF = 1, TREA_CENT = 1, NOT_HANDLED = 2, TRANS_CHANNEL = null },
				new UpdateFromTarget() { Id = 9, SRC_BIC = 11, DES_BIC = 11, IDF = 1, TREA_CENT = 1, NOT_HANDLED = 1, TRANS_CHANNEL = TransChannel.Swift },
				new UpdateFromTarget() { Id = 10, SRC_BIC = 12, DES_BIC = 12, IDF = 1, TREA_CENT = 1, NOT_HANDLED = 2, TRANS_CHANNEL = null },
				new UpdateFromTarget() { Id = 11, SRC_BIC = 12, DES_BIC = 13, IDF = 1, TREA_CENT = 1, NOT_HANDLED = 1, TRANS_CHANNEL = null },
				new UpdateFromTarget() { Id = 12, SRC_BIC = 13, DES_BIC = 13, IDF = 1, TREA_CENT = 1, NOT_HANDLED = 2, TRANS_CHANNEL = null },
				new UpdateFromTarget() { Id = 13, SRC_BIC = 14, DES_BIC = 14, IDF = 1, TREA_CENT = 1, NOT_HANDLED = 2, TRANS_CHANNEL = null },
			];

			public static readonly UpdateFromTarget[] Expected =
			[
				new UpdateFromTarget() { Id = 1, SRC_BIC = 1, DES_BIC = 1, IDF = 1, TREA_CENT = 1, NOT_HANDLED = 1, TRANS_CHANNEL = null },
				new UpdateFromTarget() { Id = 2, SRC_BIC = 2, DES_BIC = 3, IDF = 1, TREA_CENT = 1, NOT_HANDLED = 2, TRANS_CHANNEL = TransChannel.Swift },
				new UpdateFromTarget() { Id = 3, SRC_BIC = 4, DES_BIC = 4, IDF = 1, TREA_CENT = 1, NOT_HANDLED = 1, TRANS_CHANNEL = null },
				new UpdateFromTarget() { Id = 4, SRC_BIC = 5, DES_BIC = 6, IDF = 5, TREA_CENT = 1, NOT_HANDLED = 2, TRANS_CHANNEL = TransChannel.Swift },
				new UpdateFromTarget() { Id = 5, SRC_BIC = 7, DES_BIC = 7, IDF = 4, TREA_CENT = 1, NOT_HANDLED = 2, TRANS_CHANNEL = TransChannel.Swift },
				new UpdateFromTarget() { Id = 6, SRC_BIC = 8, DES_BIC = 8, IDF = 0, TREA_CENT = 1, NOT_HANDLED = 2, TRANS_CHANNEL =  TransChannel.Swift },
				new UpdateFromTarget() { Id = 7, SRC_BIC = 9, DES_BIC = 9, IDF = 6, TREA_CENT = 1, NOT_HANDLED = 2, TRANS_CHANNEL = TransChannel.Tardy },
				new UpdateFromTarget() { Id = 8, SRC_BIC = 9, DES_BIC = 10, IDF = 6, TREA_CENT = 1, NOT_HANDLED = 2, TRANS_CHANNEL = TransChannel.Tardy },
				new UpdateFromTarget() { Id = 9, SRC_BIC = 11, DES_BIC = 11, IDF = 1, TREA_CENT = 1, NOT_HANDLED = 1, TRANS_CHANNEL = TransChannel.Swift },
				new UpdateFromTarget() { Id = 10, SRC_BIC = 12, DES_BIC = 12, IDF = 9, TREA_CENT = 1, NOT_HANDLED = 2, TRANS_CHANNEL = TransChannel.Swift },
				new UpdateFromTarget() { Id = 11, SRC_BIC = 12, DES_BIC = 13, IDF = 1, TREA_CENT = 1, NOT_HANDLED = 1, TRANS_CHANNEL = null },
				new UpdateFromTarget() { Id = 12, SRC_BIC = 13, DES_BIC = 13, IDF = 0, TREA_CENT = 1, NOT_HANDLED = 2, TRANS_CHANNEL =  TransChannel.Swift },
				new UpdateFromTarget() { Id = 13, SRC_BIC = 14, DES_BIC = 14, IDF = 0, TREA_CENT = 1, NOT_HANDLED = 2, TRANS_CHANNEL =  TransChannel.Swift },
			];
		}

		[Table]
		sealed class UpdateFromIsoLookup
		{
			[PrimaryKey] public int Id { get; set; }
			[Column] public int ISO { get; set; }
			[Column] public bool SEPA { get; set; }

			public static readonly UpdateFromIsoLookup[] Data =
			[
				new UpdateFromIsoLookup() { Id = 1, ISO = 2, SEPA = true },
				new UpdateFromIsoLookup() { Id = 2, ISO = 3 },
				new UpdateFromIsoLookup() { Id = 3, ISO = 4, SEPA = true },
				new UpdateFromIsoLookup() { Id = 4, ISO = 5, SEPA = true },
				new UpdateFromIsoLookup() { Id = 5, ISO = 6, SEPA = true },
				new UpdateFromIsoLookup() { Id = 6, ISO = 7, SEPA = true },
				new UpdateFromIsoLookup() { Id = 7, ISO = 8, SEPA = true },
				new UpdateFromIsoLookup() { Id = 8, ISO = 9 },
				new UpdateFromIsoLookup() { Id = 9, ISO = 10, SEPA = true },
				new UpdateFromIsoLookup() { Id = 10, ISO = 11 },
				new UpdateFromIsoLookup() { Id = 11, ISO = 12, SEPA = true },
				new UpdateFromIsoLookup() { Id = 12, ISO = 13 },
				new UpdateFromIsoLookup() { Id = 13, ISO = 14, SEPA = true },
			];
		}

		[Table]
		sealed class UpdateFromChannelLookup
		{
			[PrimaryKey] public int Id { get; set; }
			[Column] public int TreasuryCenter { get; set; }
			[Column] public int BIC { get; set; }
			[Column] public EnumType Sepa { get; set; }
			[Column] public TransChannel Trans_Channel { get; set; }
			[Column] public int Idf { get; set; }

			public static readonly UpdateFromChannelLookup[] Data =
			[
				new UpdateFromChannelLookup() { Id = 1, TreasuryCenter = 1, BIC = 1, Sepa = EnumType.Sepa, Trans_Channel = TransChannel.Swift, Idf = 1 },
				new UpdateFromChannelLookup() { Id = 2, TreasuryCenter = 2, BIC = 2, Sepa = EnumType.SepaCrossBorder, Trans_Channel = TransChannel.Tardy, Idf = 2 },
				new UpdateFromChannelLookup() { Id = 3, TreasuryCenter = 1, BIC = 3, Sepa = EnumType.Foreign, Trans_Channel = TransChannel.Swift, Idf = 3 },
				new UpdateFromChannelLookup() { Id = 4, TreasuryCenter = 2, BIC = 4, Sepa = EnumType.Sepa, Trans_Channel = TransChannel.Tardy, Idf = 4 },
				new UpdateFromChannelLookup() { Id = 5, TreasuryCenter = 1, BIC = 5, Sepa = EnumType.SepaCrossBorder, Trans_Channel = TransChannel.Swift, Idf = 5 },
				new UpdateFromChannelLookup() { Id = 6, TreasuryCenter = 2, BIC = 6, Sepa = EnumType.Foreign, Trans_Channel = TransChannel.Tardy, Idf = 6 },
				new UpdateFromChannelLookup() { Id = 7, TreasuryCenter = 1, BIC = 7, Sepa = EnumType.Sepa, Trans_Channel = TransChannel.Swift, Idf = 4 },
				new UpdateFromChannelLookup() { Id = 8, TreasuryCenter = 1, BIC = 9, Sepa = EnumType.Foreign, Trans_Channel = TransChannel.Tardy, Idf = 6 },
				new UpdateFromChannelLookup() { Id = 9, TreasuryCenter = 1, BIC = 10, Sepa = EnumType.Sepa, Trans_Channel = TransChannel.Swift, Idf = 7 },
				new UpdateFromChannelLookup() { Id = 10, TreasuryCenter = 1, BIC = 11, Sepa = EnumType.Foreign, Trans_Channel = TransChannel.Tardy, Idf = 8 },
				new UpdateFromChannelLookup() { Id = 11, TreasuryCenter = 1, BIC = 12, Sepa = EnumType.Sepa, Trans_Channel = TransChannel.Swift, Idf = 9 },
				new UpdateFromChannelLookup() { Id = 12, TreasuryCenter = 1, BIC = 13, Sepa = EnumType.Sepa, Trans_Channel = TransChannel.Tardy, Idf = 10 },
				new UpdateFromChannelLookup() { Id = 13, TreasuryCenter = 1, BIC = 14, Sepa = EnumType.Foreign, Trans_Channel = TransChannel.Swift, Idf = 11 },
				new UpdateFromChannelLookup() { Id = 14, TreasuryCenter = 1, BIC = 15, Sepa = EnumType.Sepa, Trans_Channel = TransChannel.Tardy, Idf = 11 },
			];
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3186")]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UpdateThroughChainedInnerJoinsTargetSecond([DataSources(TestProvName.AllInformix, TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(ElementServiceRow.TestData()))
			using (db.CreateLocalTable(ComponentCategoryRow.TestData()))
			using (db.CreateLocalTable(ComponentRow.TestData()))
			{
				var query = db.GetTable<ElementServiceRow>()
					.Where(ie => ie.id == "TestProcessService")
					.InnerJoin(db.GetTable<ComponentCategoryRow>(),
						(sr, ctg) => sr.id == ctg.service_id,
						(sr, ctg) => ctg);

				query.InnerJoin(db.GetTable<ComponentRow>(),
						(ct, cm) => ct.id == cm.category_id && !cm.is_deleted,
						(ct, cm) => ct
					).Set(r => r.is_deleted, true)
					.Update();

				db.GetTable<ComponentCategoryRow>().Where(x => x.is_deleted && x.service_id == "TestProcessService").ToList().Count.ShouldBe(2);
				db.GetTable<ComponentCategoryRow>().Where(x => !x.is_deleted && x.service_id != "TestProcessService").ToList().Count.ShouldBe(2);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3186")]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UpdateThroughChainedInnerJoinsTargetFirst([DataSources(TestProvName.AllInformix, TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(ElementServiceRow.TestData()))
			using (db.CreateLocalTable(ComponentCategoryRow.TestData()))
			using (db.CreateLocalTable(ComponentRow.TestData()))
			{
				var query = db.GetTable<ComponentCategoryRow>()
					.InnerJoin(db.GetTable<ElementServiceRow>()
							.Where(ie => ie.id == "TestProcessService"),
						(ctg, sr) => sr.id == ctg.service_id,
						(ctg, sr) => ctg);

				query.InnerJoin(db.GetTable<ComponentRow>(),
						(ct, cm) => ct.id == cm.category_id && !cm.is_deleted,
						(ct, cm) => ct
					).Set(r => r.is_deleted, true)
					.Update();

				db.GetTable<ComponentCategoryRow>().Where(x => x.is_deleted && x.service_id == "TestProcessService").ToList().Count.ShouldBe(2);
				db.GetTable<ComponentCategoryRow>().Where(x => !x.is_deleted && x.service_id != "TestProcessService").ToList().Count.ShouldBe(2);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3186")]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UpdateThroughInnerThenLeftJoinTargetFirst([DataSources(TestProvName.AllInformix, TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(ElementServiceRow.TestData()))
			using (db.CreateLocalTable(ComponentCategoryRow.TestData()))
			using (db.CreateLocalTable(ComponentRow.TestData()))
			{
				var query = db.GetTable<ComponentCategoryRow>()
					.InnerJoin(db.GetTable<ElementServiceRow>()
							.Where(ie => ie.id == "TestProcessService"),
						(ctg, sr) => sr.id == ctg.service_id,
						(ctg, sr) => ctg);

				query.LeftJoin(db.GetTable<ComponentRow>(),
						(ct, cm) => ct.id == cm.category_id && !cm.is_deleted,
						(ct, cm) => ct
					).Set(r => r.is_deleted, true)
					.Update();

				db.GetTable<ComponentCategoryRow>().Where(x => x.is_deleted && x.service_id == "TestProcessService").ToList().Count.ShouldBe(2);
				db.GetTable<ComponentCategoryRow>().Where(x => !x.is_deleted && x.service_id != "TestProcessService").ToList().Count.ShouldBe(2);
			}
		}

		[Table]
		sealed class ElementServiceRow
		{
			[Column(IsPrimaryKey = true, Length = 100, CanBeNull = false)]
			public string id { get; set; } = null!;

			[Column(CanBeNull = false)] 
			public bool is_process_service { get; set; }

			[Column(CanBeNull = false)] 
			public bool is_deleted { get; set; }

			public static ElementServiceRow[] TestData()
			{
				return new[]
				{
					new ElementServiceRow { id = "TestProcessService", is_process_service = true },
					new ElementServiceRow { id = "TestElementService", is_process_service = false }
				};
			}
		}

		[Table]
		sealed class ComponentCategoryRow
		{
			[Column(IsPrimaryKey = true, Length = 100, CanBeNull = false)]
			public string id { get; set; } = null!;

			[Column(Length = 100, CanBeNull = false)]
			public string service_id { get; set; } = null!;

			[Column(CanBeNull = false)] 
			public bool is_deleted { get; set; }

			public static ComponentCategoryRow[] TestData()
			{
				return new[]
				{
					new ComponentCategoryRow { id = "TestProcessCategory1", service_id = "TestProcessService" },
					new ComponentCategoryRow { id = "TestProcessCategory2", service_id = "TestProcessService" },
					new ComponentCategoryRow { id = "TestElementCategory1", service_id = "TestElementService" },
					new ComponentCategoryRow { id = "TestElementCategory2", service_id = "TestElementService" },
				};
			}
		}

		[Table]
		sealed class ComponentRow
		{
			[Column(IsPrimaryKey = true, Length = 100, CanBeNull = false)]
			public string id { get; set; } = null!;

			[Column(Length = 100, CanBeNull = false)]
			public string category_id { get; set; } = null!;

			[Column(Length = 100, CanBeNull = false)]
			public string service_id { get; set; } = null!;

			[Column(CanBeNull = false)] 
			public bool is_deleted { get; set; }

			public static ComponentRow[] TestData()
			{
				return new []
				{
					new ComponentRow{ id = "TestProcessComponent1", category_id = "TestProcessCategory1", service_id = "TestProcessService" },
					new ComponentRow{ id = "TestProcessComponent2", category_id = "TestProcessCategory2", service_id = "TestProcessService" },
					new ComponentRow{ id = "TestElementComponent1", category_id = "TestElementCategory1", service_id = "TestElementService" },
					new ComponentRow{ id = "TestElementComponent2", category_id = "TestElementCategory2", service_id = "TestElementService" },
				};
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3649")]
		public async Task UpdateFromGroupedSourceViaSet([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			using var db      = (DataConnection)GetDataContext(context);
			using var totals  = db.CreateLocalTable<GroupedUpdateTotal>();
			using var entries = db.CreateLocalTable<GroupedUpdateEntry>();

			await totals.InnerJoin(
					entries
						.GroupBy(e => e.TotalId, (totalId, en) => new { TotalId = totalId, SumAggr = en.Sum(i => i.Sum) }),
					(t, eg) => t.Id == eg.TotalId, (t, eg) => new { t, eg }
				)
				.Set(r => r.t.Sum, r => r.t.Sum + r.eg.SumAggr)
				.UpdateAsync();

			db.LastQuery!.ShouldNotContain("JOIN");
		}

		[Obsolete("Remove test after API removed")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3649")]
		public async Task UpdateTargetJoinedToGroupedSourceOld([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			using var db      = (DataConnection)GetDataContext(context);
			using var totals  = db.CreateLocalTable<GroupedUpdateTotal>();
			using var entries = db.CreateLocalTable<GroupedUpdateEntry>();

			await totals.InnerJoin(
					entries
						.GroupBy(e => e.TotalId,
							(totalId, en) => new { TotalId = totalId, SumAggr = en.Sum(i => i.Sum) }),
					(t, eg) => t.Id == eg.TotalId, (t, eg) => new { OldSum = t.Sum, eg.SumAggr, t.Label }
				)
				.Where(r => r.Label == "spendings")
				.UpdateAsync(totals, g =>
					new GroupedUpdateTotal { Sum = g.OldSum + g.SumAggr });

				db.LastQuery!.ShouldNotContain("JOIN");
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3649")]
		public async Task UpdateTargetJoinedToGroupedSource([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			using var db      = (DataConnection)GetDataContext(context);
			using var totals  = db.CreateLocalTable<GroupedUpdateTotal>();
			using var entries = db.CreateLocalTable<GroupedUpdateEntry>();

			await totals.InnerJoin(
					entries
						.GroupBy(e => e.TotalId,
							(totalId, en) => new { TotalId = totalId, SumAggr = en.Sum(i => i.Sum) }),
					(t, eg) => t.Id == eg.TotalId, (t, eg) => new { t, eg.SumAggr }
				)
				.Where(r => r.t.Label == "spendings")
				.UpdateAsync(q => q.t, g =>
					new GroupedUpdateTotal { Sum = g.t.Sum + g.SumAggr });

			db.LastQuery!.ShouldNotContain("JOIN");
		}

		[Obsolete("Remove test after API removed")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3649")]
		public async Task UpdateGroupedSourceJoinedToTargetOld([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			using var db      = (DataConnection)GetDataContext(context);
			using var totals  = db.CreateLocalTable<GroupedUpdateTotal>();
			using var entries = db.CreateLocalTable<GroupedUpdateEntry>();

			await
				entries
					.GroupBy(e => e.TotalId, (totalId, en) => new { TotalId = totalId, SumAggr = en.Sum(i => i.Sum) })
					.InnerJoin(totals, (eg, t) =>
						t.Id == eg.TotalId, (eg, t) => new { OldSum = t.Sum, eg.SumAggr, t.Label })
					.Where(r => r.Label == "spendings")
					.UpdateAsync(totals, g =>
						new GroupedUpdateTotal
						{
							Sum = g.OldSum + g.SumAggr
						});

			db.LastQuery!.ShouldNotContain("JOIN");
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3649")]
		public async Task UpdateGroupedSourceJoinedToTarget([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			using var db      = (DataConnection)GetDataContext(context);
			using var totals  = db.CreateLocalTable<GroupedUpdateTotal>();
			using var entries = db.CreateLocalTable<GroupedUpdateEntry>();

			await
				entries
					.GroupBy(e => e.TotalId, (totalId, en) => new { TotalId = totalId, SumAggr = en.Sum(i => i.Sum) })
					.InnerJoin(totals, (eg, t) =>
						t.Id == eg.TotalId, (eg, t) => new { t, eg.SumAggr })
					.Where(r => r.t.Label == "spendings")
					.UpdateAsync(q => q.t, g =>
						new GroupedUpdateTotal
						{
							Sum = g.t.Sum + g.SumAggr
						});

			db.LastQuery!.ShouldNotContain("JOIN");
		}

		[Table]
		sealed class GroupedUpdateTotal
		{
			[Column]              public int     Id    { get; set; }
			[Column]              public int     Sum   { get; set; }
			[Column(Length = 50)] public string? Label { get; set; }
		}

		[Table]
		sealed class GroupedUpdateEntry
		{
			[Column] public int Id    { get; set; }
			[Column] public int TotalId    { get; set; }
			[Column] public int Sum   { get; set; }
		}
	}
}
