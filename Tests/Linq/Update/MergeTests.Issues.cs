using System;
using System.Collections.Generic;
using System.Linq;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.xUpdate
{
	[TestFixture]
	public partial class MergeTests : TestBase
	{
		[Table(Name = "AllTypes2")]
		sealed class AllTypes2
		{
			[Column(DbType = "int"), PrimaryKey, Identity]
			public int ID { get; set; }

			[Column(DbType = "datetimeoffset(7)"), Nullable]
			public DateTimeOffset? datetimeoffsetDataType { get; set; }

			[Column(DbType = "datetime2(7)", DataType = DataType.DateTime2), Nullable]
			public DateTime? datetime2DataType { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/200")]
		public void MergeDateTimePrecisionInSource([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.BeginTransaction())
			{
				db.GetTable<AllTypes2>().Delete();

				var testData = new[]
				{
					new AllTypes2()
					{
						ID = 1,
						datetimeoffsetDataType = TestData.DateTimeOffset,
						datetime2DataType = TestData.DateTime
					},
					new AllTypes2()
					{
						ID = 2,
						datetimeoffsetDataType = TestData.DateTimeOffset.AddTicks(1),
						datetime2DataType = TestData.DateTime.AddTicks(1)
					}
				};

				var cnt = db.GetTable<AllTypes2>()
					.Merge()
					.Using(testData)
					.OnTargetKey()
					.InsertWhenNotMatched()
					.Merge();

				var result = db.GetTable<AllTypes2>().OrderBy(_ => _.ID).ToArray();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(cnt, Is.EqualTo(2));
					Assert.That(result, Has.Length.EqualTo(2));
					Assert.That(result[0].datetime2DataType, Is.EqualTo(testData[0].datetime2DataType));
					Assert.That(result[0].datetimeoffsetDataType, Is.EqualTo(testData[0].datetimeoffsetDataType));

					Assert.That(result[1].datetime2DataType, Is.EqualTo(testData[1].datetime2DataType));
					Assert.That(result[1].datetimeoffsetDataType, Is.EqualTo(testData[1].datetimeoffsetDataType));
				}
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/200")]
		public void MergeDateTimePrecisionInOnEqualityPredicate([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.BeginTransaction())
			{
				db.GetTable<AllTypes2>().Delete();

				var testData = new[]
				{
					new AllTypes2()
					{
						datetimeoffsetDataType = TestData.DateTimeOffset,
						datetime2DataType = TestData.DateTime
					},
					new AllTypes2()
					{
						datetimeoffsetDataType = TestData.DateTimeOffset.AddTicks(1),
						datetime2DataType = TestData.DateTime.AddTicks(1)
					}
				};

				var cnt = db.GetTable<AllTypes2>()
					.Merge()
					.Using(testData)
					.On((t, s) => s.datetime2DataType == testData[0].datetime2DataType && s.datetimeoffsetDataType == testData[0].datetimeoffsetDataType)
					.InsertWhenNotMatched()
					.Merge();

				var result = db.GetTable<AllTypes2>().OrderBy(_ => _.ID).ToArray();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(cnt, Is.EqualTo(2));
					Assert.That(result, Has.Length.EqualTo(2));
					Assert.That(result[0].datetime2DataType, Is.EqualTo(testData[0].datetime2DataType));
					Assert.That(result[0].datetimeoffsetDataType, Is.EqualTo(testData[0].datetimeoffsetDataType));

					Assert.That(result[1].datetime2DataType, Is.EqualTo(testData[1].datetime2DataType));
					Assert.That(result[1].datetimeoffsetDataType, Is.EqualTo(testData[1].datetimeoffsetDataType));
				}
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/200")]
		public void MergeDateTimePrecisionInOnInequalityPredicate([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.BeginTransaction())
			{
				db.GetTable<AllTypes2>().Delete();

				var dt = TestData.DateTime.AddTicks(-2);
				var dto = TestData.DateTimeOffset.AddTicks(-2);

				var testData = new[]
				{
					new AllTypes2()
					{
						ID = 1,
						datetimeoffsetDataType = dto,
						datetime2DataType = dt
					},
					new AllTypes2()
					{
						ID = 2,
						datetimeoffsetDataType = dto.AddTicks(1),
						datetime2DataType = dt.AddTicks(1)
					}
				};

				var cnt = db.GetTable<AllTypes2>()
					.Merge()
					.Using(testData)
					.On((t, s) => s.datetime2DataType != TestData.DateTime && s.datetimeoffsetDataType != TestData.DateTimeOffset)
					.InsertWhenNotMatched()
					.Merge();

				var result = db.GetTable<AllTypes2>().OrderBy(_ => _.ID).ToArray();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(cnt, Is.EqualTo(2));
					Assert.That(result, Has.Length.EqualTo(2));
					Assert.That(result[0].datetime2DataType, Is.EqualTo(testData[0].datetime2DataType));
					Assert.That(result[0].datetimeoffsetDataType, Is.EqualTo(testData[0].datetimeoffsetDataType));

					Assert.That(result[1].datetime2DataType, Is.EqualTo(testData[1].datetime2DataType));
					Assert.That(result[1].datetimeoffsetDataType, Is.EqualTo(testData[1].datetimeoffsetDataType));
				}
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/200")]
		public void MergeDateTimePrecisionInInsertSetter([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.BeginTransaction())
			{
				db.GetTable<AllTypes2>().Delete();

				var dto = TestData.DateTimeOffset;

				var testData = new[]
				{
					new AllTypes2()
					{
						ID = 1,
						datetimeoffsetDataType = dto,
						datetime2DataType = TestData.DateTime
					},
					new AllTypes2()
					{
						ID = 2,
						datetimeoffsetDataType = dto.AddTicks(1),
						datetime2DataType = TestData.DateTime.AddTicks(1)
					}
				};

				var dt2 = TestData.DateTime.AddTicks(3);
				var dto2 = dto.AddTicks(3);

				var cnt = db.GetTable<AllTypes2>()
					.Merge()
					.Using(testData)
					.On((t, s) => s.datetime2DataType == testData[0].datetime2DataType && s.datetimeoffsetDataType == testData[0].datetimeoffsetDataType)
					.InsertWhenNotMatched(s => new AllTypes2()
					{
						ID = s.ID,
						datetimeoffsetDataType = dto2,
						datetime2DataType = dt2
					})
					.Merge();

				var result = db.GetTable<AllTypes2>().OrderBy(_ => _.ID).ToArray();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(cnt, Is.EqualTo(2));
					Assert.That(result, Has.Length.EqualTo(2));
					Assert.That(result[0].ID, Is.EqualTo(testData[0].ID));
					Assert.That(result[0].datetime2DataType, Is.EqualTo(dt2));
					Assert.That(result[0].datetimeoffsetDataType, Is.EqualTo(dto2));

					Assert.That(result[1].ID, Is.EqualTo(testData[1].ID));
					Assert.That(result[1].datetime2DataType, Is.EqualTo(dt2));
					Assert.That(result[1].datetimeoffsetDataType, Is.EqualTo(dto2));
				}
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/200")]
		public void MergeDateTimePrecisionInUpdateSetter([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.BeginTransaction())
			{
				db.GetTable<AllTypes2>().Delete();

				var dto = TestData.DateTimeOffset;

				var testData = new[]
				{
					new AllTypes2()
					{
						datetimeoffsetDataType = dto,
						datetime2DataType = TestData.DateTime
					},
					new AllTypes2()
					{
						datetimeoffsetDataType = dto.AddTicks(1),
						datetime2DataType = TestData.DateTime.AddTicks(1)
					}
				};

				db.GetTable<AllTypes2>()
					.Merge()
					.Using(testData)
					.OnTargetKey()
					.InsertWhenNotMatched()
					.Merge();

				var dt2 = TestData.DateTime.AddTicks(3);
				var dto2 = dto.AddTicks(3);
				var cnt = db.GetTable<AllTypes2>()
					.Merge()
					.Using(testData)
					.On((t, s) => t.datetime2DataType == s.datetime2DataType
						&& t.datetimeoffsetDataType == s.datetimeoffsetDataType
						&& t.datetime2DataType == testData[0].datetime2DataType
						&& t.datetimeoffsetDataType == testData[0].datetimeoffsetDataType)
					.UpdateWhenMatched((t, s) => new AllTypes2()
					{
						datetimeoffsetDataType = dto2,
						datetime2DataType = dt2
					})
					.Merge();

				var result = db.GetTable<AllTypes2>().OrderBy(_ => _.ID).ToArray();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(cnt, Is.EqualTo(1));
					Assert.That(result, Has.Length.EqualTo(2));
					Assert.That(result[0].datetime2DataType, Is.EqualTo(dt2));
					Assert.That(result[0].datetimeoffsetDataType, Is.EqualTo(dto2));

					Assert.That(result[1].datetime2DataType, Is.EqualTo(testData[1].datetime2DataType));
					Assert.That(result[1].datetimeoffsetDataType, Is.EqualTo(testData[1].datetimeoffsetDataType));
				}
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1007")]
		public void MergeInsertAndUpdateOnIdentityTable([IdentityInsertMergeDataContextSource] string context)
		{
			using var db = GetDataContext(context);
			var table = db.GetTable<TestMappingWithIdentity>();
			table.Delete();

			db.Insert(new TestMappingWithIdentity());

			var lastId = table.Select(_ => _.Id).Max();

			var source = new[]
				{
					new TestMappingWithIdentity()
					{
						Field = 10
					}
				};

			var rows = table
					.Merge()
					.Using(source)
					.On((s, t) => s.Field == null)
					.InsertWhenNotMatched()
					.UpdateWhenMatched()
					.Merge();

			var result = table.OrderBy(_ => _.Id).ToList();

			AssertRowCount(1, rows, context);

			Assert.That(result, Has.Count.EqualTo(1));

			var newRecord = new TestMapping1();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result[0].Id, Is.EqualTo(lastId));
				Assert.That(result[0].Field, Is.EqualTo(10));
			}
		}

		[Test]
		public void TestDB2NullsInSource([IncludeDataSources(true, ProviderName.DB2)] string context)
		{
			using var db = GetDataContext(context);
			db.GetTable<MergeTypes>()
				.TableName("TestMerge1")
				.Merge()
				.Using(new[] { new MergeTypes() { Id = 1 }, new MergeTypes() { Id = 2 } })
				.OnTargetKey()
				.InsertWhenNotMatched()
				.Merge();
		}

		#region issue 2388
		public interface IReviewIndex
		{
			int       Id   { get; set; }
			string?   Value   { get; set; }
		}

		[Table("ReviewIndexes")]
		public class ReviewIndex : IReviewIndex
		{
			[PrimaryKey] public int     Id    { get; set; }
			[Column    ] public string? Value { get; set; }

			public static readonly IReviewIndex[] Data = new IReviewIndex[]
			{
				new ReviewIndex()
				{
					Id = 1,
					Value = "2"
				}
			};
		}

		[Test]
		public void TestMergeWithInterfaces1([MergeDataContextSource] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using(ReviewIndex.Data)
					.On(x => new { x.Id }, x => new { x.Id })
					.UpdateWhenMatched()
					.InsertWhenNotMatched()
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces2([MergeDataContextSource(TestProvName.AllSybase)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.On(x => new { x.Id }, x => new { x.Id })
					.UpdateWhenMatched()
					.InsertWhenNotMatched()
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces3([MergeDataContextSource] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using(ReviewIndex.Data)
					.On((t, s) => t.Id == s.Id)
					.UpdateWhenMatched()
					.InsertWhenNotMatched()
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces4([MergeDataContextSource] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using(ReviewIndex.Data)
					.OnTargetKey()
					.UpdateWhenMatched()
					.InsertWhenNotMatched()
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces5([MergeDataContextSource(TestProvName.AllSybase)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.OnTargetKey()
					.UpdateWhenMatched()
					.InsertWhenNotMatched()
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces6([MergeDataContextSource(TestProvName.AllInformix, ProviderName.Firebird25)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using(ReviewIndex.Data)
					.On(x => new { x.Id }, x => new { x.Id })
					.InsertWhenNotMatchedAnd(s => s.Id > 1)
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces7([MergeDataContextSource] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using(ReviewIndex.Data)
					.OnTargetKey()
					.InsertWhenNotMatched(s => new ReviewIndex()
					{
						Id    = 2,
						Value = "3"
					})
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces8([MergeDataContextSource(TestProvName.AllInformix, ProviderName.Firebird25)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using(ReviewIndex.Data)
					.On(x => new { x.Id }, x => new { x.Id })
					.InsertWhenNotMatchedAnd(
						s => s.Id > 1,
						s => new ReviewIndex()
						{
							Id = 2,
							Value = "3"
						})
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces9([MergeDataContextSource(TestProvName.AllInformix, ProviderName.Firebird25)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using(ReviewIndex.Data)
					.On(x => new { x.Id }, x => new { x.Id })
					.UpdateWhenMatchedAnd((t, s) => t.Id != s.Id)
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces10([MergeDataContextSource(TestProvName.AllOracle)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using(ReviewIndex.Data)
					.OnTargetKey()
					.UpdateWhenMatched((t, s) => new ReviewIndex()
					{
						Id    = 2,
						Value = "3"
					})
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces11([MergeDataContextSource(TestProvName.AllInformix, ProviderName.Firebird25, TestProvName.AllOracle)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using(ReviewIndex.Data)
					.OnTargetKey()
					.UpdateWhenMatchedAnd(
						(t, s) => t.Id != s.Id,
						(t, s) => new ReviewIndex()
						{
							Id = 2,
							Value = "3"
						})
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces12([IncludeDataSources(TestProvName.AllOracle)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using(ReviewIndex.Data)
					.OnTargetKey()
					.UpdateWhenMatchedThenDelete((s, t) => s.Id != t.Id)
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces13([IncludeDataSources(TestProvName.AllOracle)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using(ReviewIndex.Data)
					.OnTargetKey()
					.UpdateWhenMatchedAndThenDelete((s, t) => s.Id != t.Id, (s, t) => s.Id != t.Id)
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces14([IncludeDataSources(TestProvName.AllOracle)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using(ReviewIndex.Data)
					.OnTargetKey()
					.UpdateWhenMatchedThenDelete((s, t) => new ReviewIndex() { Value = "3" }, (s, t) => s.Value != t.Value)
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces15([IncludeDataSources(TestProvName.AllOracle)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using(ReviewIndex.Data)
					.OnTargetKey()
					.UpdateWhenMatchedAndThenDelete((s, t) => s.Value != t.Value, (s, t) => new ReviewIndex() { Value = "3" }, (s, t) => s.Value != t.Value)
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces16([MergeDataContextSource(ProviderName.Firebird25, TestProvName.AllOracle, TestProvName.AllSybase)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using(ReviewIndex.Data)
					.OnTargetKey()
					.DeleteWhenMatched()
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces17([MergeDataContextSource(ProviderName.Firebird25, TestProvName.AllInformix, TestProvName.AllOracle, TestProvName.AllSybase)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using(ReviewIndex.Data)
					.OnTargetKey()
					.DeleteWhenMatchedAnd((t, s) => t.Id == s.Id)
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces18([MergeNotMatchedBySourceDataContextSource] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using(ReviewIndex.Data)
					.OnTargetKey()
					.UpdateWhenNotMatchedBySource(t =>  new ReviewIndex() { Id = 2, Value = "3" })
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces19([MergeNotMatchedBySourceDataContextSource] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using(ReviewIndex.Data)
					.OnTargetKey()
					.UpdateWhenNotMatchedBySourceAnd(t => t.Id == 3, t => new ReviewIndex() { Id = 2, Value = "3" })
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces20([MergeNotMatchedBySourceDataContextSource] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using(ReviewIndex.Data)
					.OnTargetKey()
					.DeleteWhenNotMatchedBySource()
					.Merge();
			}
		}

		[Test]
		public void TestMergeWithInterfaces21([MergeNotMatchedBySourceDataContextSource] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ReviewIndex>())
			{
				((ITable<IReviewIndex>)db.GetTable<ReviewIndex>())
					.Merge()
					.Using(ReviewIndex.Data)
					.OnTargetKey()
					.DeleteWhenNotMatchedBySourceAnd(t => t.Id == 3)
					.Merge();
			}
		}
		#endregion

		#region https://github.com/linq2db/linq2db/issues/2377
		sealed class CacheTestTable
		{
			[PrimaryKey] public int Id;
			[Column    ] public int Value;
		}

		[Test(Description = "")]
		public void TestEnumerableSourceCaching([MergeDataContextSource] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<CacheTestTable>();
			var source = new List<CacheTestTable>()
				{
					new CacheTestTable() { Id = 1, Value = 1 },
					new CacheTestTable() { Id = 2, Value = 2 },
				};

			table
				.Merge()
				.Using(source)
				.OnTargetKey()
				.UpdateWhenMatched()
				.InsertWhenNotMatched()
				.Merge();

			var res = table.OrderBy(_ => _.Id).ToArray();

			Assert.That(res, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].Id, Is.EqualTo(1));
				Assert.That(res[0].Value, Is.EqualTo(1));
				Assert.That(res[1].Id, Is.EqualTo(2));
				Assert.That(res[1].Value, Is.EqualTo(2));
			}

			source[1].Value = 4;
			source.Add(new CacheTestTable() { Id = 3, Value = 3 });

			table
				.Merge()
				.Using(source)
				.OnTargetKey()
				.UpdateWhenMatched()
				.InsertWhenNotMatched()
				.Merge();

			res = table.OrderBy(_ => _.Id).ToArray();

			Assert.That(res, Has.Length.EqualTo(3));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].Id, Is.EqualTo(1));
				Assert.That(res[0].Value, Is.EqualTo(1));
				Assert.That(res[1].Id, Is.EqualTo(2));
				Assert.That(res[1].Value, Is.EqualTo(4));
				Assert.That(res[2].Id, Is.EqualTo(3));
				Assert.That(res[2].Value, Is.EqualTo(3));
			}
		}

		#endregion

		#region TestNullableParameterInSourceQuery
		[Table]
		public class TestNullableParameterTarget
		{
			[PrimaryKey] public int Id1 { get; set; }
			[PrimaryKey] public int Id2 { get; set; }
		}

		[Table]
		public class TestNullableParameterSource
		{
			[PrimaryKey] public int Id { get; set; }
		}

		[Test]
		public void TestNullableParameterInSourceQuery([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus, TestProvName.AllPostgreSQL15Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var target = db.CreateLocalTable<TestNullableParameterTarget>();
			using var source = db.CreateLocalTable<TestNullableParameterSource>();
			run(null);
			run(1);

			void run(int? id)
			{
				target
					.Merge()
					.Using(source
						.Where(_ => _.Id == id)
						.Select(_ => new TestNullableParameterTarget()
						{
							Id1 = 2,
							Id2 = _.Id
						}))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.Merge();
			}
		}
		#endregion

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3729")]
		public void MergeKeepsQueryFilterOnSourceNotTarget([MergeDataContextSource] string context)
		{
			// prepare data before fiters applied
			using (var db1 = GetDataContext(context))
				PrepareData(db1);

			var ms = new MappingSchema();
			new FluentMappingBuilder(ms).Entity<TestMapping1>().HasQueryFilter((t, _) => t.Id > 5).Build();

			using var db = GetDataContext(context, ms);

			var table = GetTarget(db);

			var rows = table
				.Merge()
				.Using(GetSource1(db))
				.OnTargetKey()
				.InsertWhenNotMatched()
				.Merge();

			var result = table.IgnoreFilters().OrderBy(_ => _.Id).ToList();

			AssertRowCount(1, rows, context);

			Assert.That(result, Has.Count.EqualTo(5));

			AssertRow(InitialTargetData[0], result[0], null, null);
			AssertRow(InitialTargetData[1], result[1], null, null);
			AssertRow(InitialTargetData[2], result[2], null, 203);
			AssertRow(InitialTargetData[3], result[3], null, null);
			AssertRow(InitialSourceData[3], result[4], null, 216);
		}

		[Test]
		public void MergeIntoKeepsQueryFilterOnSourceNotTarget([MergeDataContextSource] string context, [Values] bool queryableTarget)
		{
			// prepare data before filters applied
			using (var db1 = GetDataContext(context))
				PrepareData(db1);

			// the filter leaves source rows 4 and 6 and no target row
			var ms = new MappingSchema();
			new FluentMappingBuilder(ms)
				.Entity<TestMapping1>()
				.HasQueryFilter((t, _) => t.Field4 > 210)
				.Build();

			using var db = GetDataContext(context, ms);

			var table  = GetTarget(db);
			var source = GetSource1(db);

			// no filter has this key, the call only makes the target a query over the table
			var merge = queryableTarget
				? source.MergeInto(table.IgnoreFilters(["Other"]))
				: source.MergeInto(table);

			var rows = merge
				.OnTargetKey()
				.UpdateWhenMatched((t, s) => new TestMapping1()
				{
					Field2 = s.Field2
				})
				.InsertWhenNotMatched()
				.Merge();

			var result = table
				.IgnoreFilters()
				.OrderBy(_ => _.Id)
				.ToList();

			AssertRowCount(2, rows, context);

			result.Count.ShouldBe(5);

			AssertRow(InitialTargetData[0], result[0], null, null);
			AssertRow(InitialTargetData[1], result[1], null, null);
			AssertRow(InitialTargetData[2], result[2], null, 203);
			AssertRow(InitialSourceData[1], result[3], null, null);
			AssertRow(InitialSourceData[3], result[4], null, 216);
		}

		static readonly RecordDetail[] _filteredDetails =
		[
			new() { Id = 1, Status = 1 },
			new() { Id = 2, Status = 0 },
		];

		static readonly RecordWithDetail[] _recordsWithDetail =
		[
			new() { Id = 1, DetailId = 1, Field = 10 },
			new() { Id = 2, DetailId = 2, Field = 20 },
		];

		[Test]
		public void MergeKeepsQueryFilterOfTargetAssociation([MergeDataContextSource] string context, [Values] bool filterTarget, [Values] bool mergeInto)
		{
			var ms = new MappingSchema();
			var mb = new FluentMappingBuilder(ms);

			mb
				.Entity<RecordDetail>()
				.HasQueryFilter((d, _) => d.Status == 1);

			if (filterTarget)
			{
				mb
					.Entity<RecordWithDetail>()
					.HasQueryFilter((t, _) => t.Field > 100);
			}

			mb.Build();

			using var db      = GetDataContext(context, ms);
			using var details = db.CreateLocalTable(_filteredDetails);
			using var target  = db.CreateLocalTable(_recordsWithDetail);

			var source = details.IgnoreFilters();

			var merge = mergeInto
				? source.MergeInto(target)
				: target
					.Merge()
					.Using(source);

			// detail 2 is hidden by its filter, so the target row that refers to it gets NULL
			var rows = merge
				.On((t, s) => t.Id == s.Id)
				.UpdateWhenMatched((t, s) => new RecordWithDetail()
				{
					Field = t.Detail!.Id
				})
				.Merge();

			var result = target
				.IgnoreFilters()
				.OrderBy(t => t.Id)
				.Select(t => t.Field)
				.ToArray();

			AssertRowCount(2, rows, context);

			result.ShouldBe([1, null]);
		}

		static MappingSchema GetFilteredDetailSchema()
		{
			var ms = new MappingSchema();
			new FluentMappingBuilder(ms)
				.Entity<RecordDetail>()
				.HasQueryFilter((d, _) => d.Status == 1)
				.Build();

			return ms;
		}

		// DB2 and Sybase accept no subquery in ON, and an association in ON is one
		[Test]
		public void MergeKeepsQueryFilterOfTargetAssociationInOn(
			[MergeDataContextSource(TestProvName.AllDB2, TestProvName.AllSybase)] string context,
			[Values] bool mergeInto)
		{
			using var db      = GetDataContext(context, GetFilteredDetailSchema());
			using var details = db.CreateLocalTable(_filteredDetails);
			using var target  = db.CreateLocalTable(_recordsWithDetail);

			var source = details.IgnoreFilters();

			var merge = mergeInto
				? source.MergeInto(target)
				: target
					.Merge()
					.Using(source);

			var rows = merge
				.On((t, s) => t.Id == s.Id && t.Detail!.Id > 0)
				.UpdateWhenMatched((t, s) => new RecordWithDetail()
				{
					Field = s.Id
				})
				.Merge();

			var result = target
				.OrderBy(t => t.Id)
				.Select(t => t.Field)
				.ToArray();

			AssertRowCount(1, rows, context);

			result.ShouldBe([1, 20]);
		}

		[Test]
		public void MergeKeepsQueryFilterOfTargetAssociationBySource([MergeNotMatchedBySourceDataContextSource(TestProvName.AllPostgreSQL17Plus)] string context, [Values] bool mergeInto)
		{
			using var db      = GetDataContext(context, GetFilteredDetailSchema());
			using var details = db.CreateLocalTable(_filteredDetails);
			using var target  = db.CreateLocalTable(_recordsWithDetail);

			var source = details.IgnoreFilters();

			var merge = mergeInto
				? source.MergeInto(target)
				: target
					.Merge()
					.Using(source);

			var rows = merge
				.On((t, s) => t.Id == s.Id + 10)
				.DeleteWhenNotMatchedBySourceAnd(t => t.Detail!.Id > 0)
				.Merge();

			var result = target
				.Select(t => t.Id)
				.ToArray();

			AssertRowCount(1, rows, context);

			result.ShouldBe([2]);
		}

		[Test]
		public void MergeUsingTargetKeepsQueryFilterOfAssociation([MergeDataContextSource] string context)
		{
			using var db      = GetDataContext(context, GetFilteredDetailSchema());
			using var details = db.CreateLocalTable(_filteredDetails);
			using var target  = db.CreateLocalTable(_recordsWithDetail);

			var rows = target
				.Merge()
				.UsingTarget()
				.OnTargetKey()
				.UpdateWhenMatched((t, s) => new RecordWithDetail()
				{
					Field = s.Detail!.Id
				})
				.Merge();

			var result = target
				.OrderBy(t => t.Id)
				.Select(t => t.Field)
				.ToArray();

			AssertRowCount(2, rows, context);

			result.ShouldBe([1, null]);
		}

		[Test]
		public void MergeIgnoreFiltersReachesTargetAssociation([MergeDataContextSource] string context, [Values] bool mergeInto)
		{
			using var db      = GetDataContext(context, GetFilteredDetailSchema());
			using var details = db.CreateLocalTable(_filteredDetails);
			using var table   = db.CreateLocalTable(_recordsWithDetail);

			var target = table.IgnoreFilters();

			var merge = mergeInto
				? table.MergeInto(target)
				: target
					.Merge()
					.Using(table);

			var rows = merge
				.On((t, s) => t.Id == s.Id)
				.UpdateWhenMatched((t, s) => new RecordWithDetail()
				{
					Field = t.Detail!.Id
				})
				.Merge();

			var result = table
				.OrderBy(t => t.Id)
				.Select(t => t.Field)
				.ToArray();

			AssertRowCount(2, rows, context);

			result.ShouldBe([1, 2]);
		}

		[Test]
		public void MergeFilteredTargetByInterface([MergeDataContextSource] string context, [Values] bool mergeInto)
		{
			var ms = new MappingSchema();
			new FluentMappingBuilder(ms)
				.Entity<ReviewIndex>()
				.HasQueryFilter((t, _) => t.Id > 100)
				.Build();

			using var db    = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(
			[
				new ReviewIndex { Id = 1, Value = "1" },
				new ReviewIndex { Id = 2, Value = "2" },
			]);

			var target = (ITable<IReviewIndex>)db.GetTable<ReviewIndex>();
			var source = new[]
				{
					new ReviewIndex { Id = 1, Value = "3" },
					new ReviewIndex { Id = 2, Value = "4" },
				}
				.AsQueryable(db);

			var merge = mergeInto
				? source.MergeInto(target)
				: target
					.Merge()
					.Using(source);

			var rows = merge
				.On(t => t.Id, s => s.Id)
				.UpdateWhenMatched((t, s) => new ReviewIndex()
				{
					Value = s.Value
				})
				.Merge();

			var result = table
				.IgnoreFilters()
				.OrderBy(t => t.Id)
				.Select(t => t.Value)
				.ToArray();

			AssertRowCount(2, rows, context);

			result.ShouldBe(["3", "4"]);
		}

		[Test]
		public void MergeBySourceIgnoresQueryFilterOfTarget(
			[MergeNotMatchedBySourceDataContextSource] string context,
			[Values] bool mergeInto,
			[Values("none", "On", "operation")] string condition)
		{
			// prepare data before filters applied
			using (var db1 = GetDataContext(context))
				PrepareData(db1);

			// the source has row 3, the filter leaves target rows 1 and 3
			var ms = new MappingSchema();
			new FluentMappingBuilder(ms)
				.Entity<TestMapping1>()
				.HasQueryFilter((t, _) => t.Id == 1 || t.Id == 3)
				.Build();

			using var db = GetDataContext(context, ms);

			var table  = GetTarget(db);
			var source = GetSource1(db);

			var merge = mergeInto
				? source.MergeInto(table)
				: table
					.Merge()
					.Using(source);

			var on = condition == "On"
				? merge.On((t, s) => t.Id == s.Id && (t.Id == 1 || t.Id == 3))
				: merge.OnTargetKey();

			// only a condition of the operation keeps the rows that the filter hides
			var rows = condition == "operation"
				? on
					.DeleteWhenNotMatchedBySourceAnd(t => t.Id == 1 || t.Id == 3)
					.Merge()
				: on
					.DeleteWhenNotMatchedBySource()
					.Merge();

			var result = table
				.IgnoreFilters()
				.OrderBy(t => t.Id)
				.Select(t => t.Id)
				.ToArray();

			int[] expected = condition == "operation" ? [2, 3, 4] : [3];

			AssertRowCount(4 - expected.Length, rows, context);

			result.ShouldBe(expected);
		}

		// merge into CTE supported only by SQL Server
		[Test]
		public void MergeCteKeepsQueryFilterOnTarget(
			[IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string context,
			[Values] bool mergeInto,
			[Values("AsCte", "AsCte with builder", "operator over AsCte")] string shape)
		{
			// prepare data before filters applied
			using (var db1 = GetDataContext(context))
				PrepareData(db1);

			// source rows 3 and 4 have a target row, the filter leaves only target row 4
			var ms = new MappingSchema();
			new FluentMappingBuilder(ms)
				.Entity<TestMapping1>()
				.HasQueryFilter((t, _) => t.Field2 > 5)
				.Build();

			using var db = GetDataContext(context, ms);

			var table  = GetTarget(db);
			var source = GetSource1(db)
				.IgnoreFilters();

			var cte = shape switch
			{
				"AsCte"              => table.AsCte(),
				"AsCte with builder" => table.AsCte(b => b.HasName("FilteredTarget")),
				_                    => table
					.AsCte()
					.TagQuery("filtered target"),
			};

			var merge = mergeInto
				? source.MergeInto(cte)
				: cte
					.Merge()
					.Using(source);

			var rows = merge
				.OnTargetKey()
				.UpdateWhenMatched((t, s) => new TestMapping1()
				{
					Field2 = s.Field2 + 100
				})
				.Merge();

			var result = table
				.IgnoreFilters()
				.OrderBy(t => t.Id)
				.Select(t => t.Field2)
				.ToArray();

			AssertRowCount(1, rows, context);

			result.ShouldBe([null, null, 3, 107]);
		}

		// HANA: Syntax error or access violation;257 sql syntax error: incorrect syntax near "WHEN MATCHED "
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3589")]
		public void MergeWithAlwaysTrueOnCondition([MergeDataContextSource(TestProvName.AllSapHana)] string context)
		{
			// prepare data before fiters applied
			using (var db1 = GetDataContext(context))
				PrepareData(db1);

			using var db = GetDataContext(context);

			GetTarget(db)
				.Merge()
				// otherwise most databases will complain about multiple matches
				.Using(GetSource1(db).Where(r => r.Id == 1))
				.On((a, b) => true)
				.InsertWhenNotMatched()
				.UpdateWhenMatched()
				.Merge();
		}

		// merge into CTE supported only by SQL Server
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4338")]
		public void MergeIntoCteWithAssociationFilter([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string context)
		{
			// prepare data before fiters applied
			using (var db1 = GetDataContext(context))
				PrepareData(db1);

			using var db = GetDataContext(context);

			var values = new int[] { 11, 22 };

			db
				.GetTable<Child>()
				.Where(ai => ai.Parent!.Value1 == -99)
				.AsCte()
				.Merge()
				.Using(values.Select(u => new { Value1 = u }))
				.On((dst, src) => dst.ParentID == src.Value1)
				.InsertWhenNotMatchedAnd(
					s => s.Value1 == -123,
					s => new()
					{
						ParentID = 10,
						ChildID = s.Value1
					})
				.Merge();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2918")]
		public void MergeUsingSourceWithStringAggregate([MergeDataContextSource(TestProvName.AllSqlServer2016Minus, TestProvName.AllSybase, TestProvName.AllInformix)] string context)
		{
			// prepare data before fiters applied
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable<PatentAssessment>();
			using var t2 = db.CreateLocalTable<PatentAssessmentTechnicalReviewer>();
			using var t3 = db.CreateLocalTable<User>();

			var userId = 1;

			var query = from pa in t1
						where t2.Any(patr => patr.UserId == userId && patr.PatentId == pa.PatentId)
						select new PatentAssessment
						{
							PatentId = pa.PatentId,
							TechnicalReviewersText = t2.LoadWith(patr => patr.User)
														.Where(patr => patr.PatentId == pa.PatentId)
														.StringAggregate("; ", patr => patr.User.DisplayName)
														.OrderBy(patr => patr.User.DisplayName)
														.ToValue()
						};

			t1
				.Merge()
				.Using(query)
				.OnTargetKey()
				.UpdateWhenMatched((target, source) => new PatentAssessment()
				{
					TechnicalReviewersText = source.TechnicalReviewersText
				})
				.Merge();
		}

		[Table]
		sealed class PatentAssessment
		{
			[PrimaryKey] public int PatentId { get; set; }
			[Column(Length = 1000)] public string? TechnicalReviewersText { get; set; }

			[Association(ThisKey = nameof(PatentId), OtherKey = nameof(PatentAssessmentTechnicalReviewer.PatentId))]
			public List<PatentAssessmentTechnicalReviewer> TechnicalReviewers { get; set; } = null!;
		}

		// use shorter name
		[Table("PatentAssessmentReviewer")]
		sealed class PatentAssessmentTechnicalReviewer
		{
			[Column] public int PatentId { get; set; }
			[Column] public int UserId { get; set; }

			[Association(ThisKey = nameof(PatentId), OtherKey = nameof(PatentAssessment.PatentId))]
			public PatentAssessment PatentAssessment { get; set; } = null!;

			[Association(ThisKey = nameof(UserId), OtherKey = nameof(User.Id))]
			public User User { get; set; } = null!;
		}

		[Table]
		sealed class User
		{
			[PrimaryKey] public int Id { get; set; }
			[Column(CanBeNull = false, Length = 1000)] public string DisplayName { get; set; } = null!;
		}

		// Blanket, plus the two providers that never get as far as the assertion: Firebird 2.5 and Informix reject
		// the statement outright.
		[ActiveIssue(4584, ErrorMessage = "Assert.That(db.LastQuery!.Count(_ => _ == GetParameterToken(context)), Is.EqualTo(6))",
			Details = "Issue number taken from the test's own Description, which the bare attribute did not carry. The merge emits fewer parameters than the source rows require - #4584's subject.")]
		[ActiveIssue(4584, Configuration = TestProvName.AllFirebirdLess3, ErrorTypeName = "FirebirdSql.Data.FirebirdClient.FbException",
			ErrorMessage = "Dynamic SQL Error", Details = "Firebird 2.5 refuses the generated statement before any parameter can be counted.")]
		[ActiveIssue(4584, Configuration = ProviderName.InformixDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception",
			ErrorMessage = "A syntax error has occurred.", Details = "as Firebird 2.5 - refused before the assertion is reached.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4584")]
		public void MergeInsertFromClientRecordsParameterCount([MergeDataContextSource(false)] string context)
		{
			using var db = GetDataConnection(context);

			var records = new Person[]
			{
				new Person() { ID = 123, FirstName = "first name", LastName = "last name" }
			};

			db
				.Person
				.Merge()
				.Using(records)
				.OnTargetKey()
				.InsertWhenNotMatchedAnd(
					s => s.ID == -123,
					s => new()
					{
						FirstName = s.FirstName,
						LastName = s.LastName,
						Gender = s.Gender,
					})
				.Merge();

			Assert.That(db.LastQuery!.Count(_ => _ == GetParameterToken(context)), Is.EqualTo(6));
		}

		[Test, QueryCacheTest]
		public void MergeSubquery([MergeDataContextSource(false, TestProvName.AllOracle, TestProvName.AllFirebird, TestProvName.AllSybase)] string context, [Values(1, 2)] int iteration)
		{
			using var db  = GetDataContext(context);

			db.BeginTransaction();

			using var tmp = db.CreateTempTable(
				"MergeTemp",
				[new { ID = 1, Name = "John" }],
				mb => mb
					.Property(t => t.ID)
						.IsPrimaryKey()
					.Property(t => t.Name)
						.HasLength(20));

			var cacheMiss = tmp.GetCacheMissCount();

			tmp.InsertOrUpdate(
				() => new
				{
					ID   = (from t in tmp where t.Name == "John" select t.ID).Single(),
					Name = "John II"
				},
				s => new { s.ID, s.Name });

			if (iteration == 2)
			{
				Assert.That(tmp.GetCacheMissCount(), Is.EqualTo(cacheMiss));
			}
		}

		class MyBaseClass
		{
			[Column, PrimaryKey]
			public int Id { get; set; }
		}

		[Table]
		sealed class MyChildClass : MyBaseClass
		{
			[Column]
			public int Value { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4584")]
		public void MergeEnumerableSourceDuplicateColumnAlias([MergeDataContextSource(true)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<MyChildClass>();

			List<MyChildClass> items =
			[
				new MyChildClass { Id = 1, Value = 10 },
				new MyChildClass { Id = 2, Value = 20 },
				new MyChildClass { Id = 3, Value = 30 },
				new MyChildClass { Id = 4, Value = 40 },
			];

			tb
				.Merge()
				.Using(items)
				.OnTargetKey()
				.InsertWhenNotMatched()
				.Merge();
		}

		public class UnusedSourceTable
		{
			[PrimaryKey]
			public int Id    { get; set; }
			public int Value { get; set; }

			public static readonly UnusedSourceTable[] Data =
			[
				new UnusedSourceTable() { Id = 1, Value = 2 }
			];
		}

		// Sybase excluded, not gated: this MERGE segfaults the ASE session ("Internal error: SIGSEGV happened"), and
		// the dead connection goes back to the pool and fails whichever test draws it next. Last checked on
		// ASE 16.1 SP00 PL01 (EBF 31157); re-test when the CI image moves to a newer ASE.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5181")]
		public void UnusedSource_Query([MergeDataContextSource(TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(UnusedSourceTable.Data);

			tb.Merge()
				.UsingTarget()
				.On((x, y) => x.Value == 5)
				.InsertWhenNotMatched(x => new UnusedSourceTable { Id = 2, Value = 5 })
				.Merge();

			var record = tb.Where(r => r.Id != 1).SingleOrDefault();

			Assert.That(record, Is.Not.Null);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.Id, Is.EqualTo(2));
				Assert.That(record.Value, Is.EqualTo(5));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5181")]
		public void UnusedSource_Enumerable([MergeDataContextSource] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<UnusedSourceTable>();

			tb.Merge()
				.Using(UnusedSourceTable.Data)
				.On((x, y) => x.Value == 5)
				.InsertWhenNotMatched(x => new UnusedSourceTable { Id = 2, Value = 5 })
				.Merge();

			var record = tb.Where(r => r.Id != 1).SingleOrDefault();

			Assert.That(record, Is.Not.Null);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.Id, Is.EqualTo(2));
				Assert.That(record.Value, Is.EqualTo(5));
			}
		}

		// Oracle adds record ignoring fact that source set is empty
		// this is a bug in oracle implementation as inserted data comes from source records without matching target record
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5181")]
		public void UnusedSource_EmptyEnumerable([MergeDataContextSource(TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<UnusedSourceTable>();

			tb.Merge()
				.Using(Array.Empty<UnusedSourceTable>())
				.On((x, y) => x.Value == 5)
				.InsertWhenNotMatched(x => new UnusedSourceTable { Id = 2, Value = 5 })
				.Merge();

			var record = tb.Where(r => r.Id != 1).SingleOrDefault();

			Assert.That(record, Is.Null);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1238")]
		public void MergeOnTargetKeyWithNullKeyColumn([MergeDataContextSource(false)] string context)
		{
			using (var db = GetDataConnection(context))
			using (db.BeginTransaction())
			{
				db.GetTable<NullableKeyRecord>().Delete();

				var record = new NullableKeyRecord()
				{
					Key1 = 143,
					Key2 = null,
					Data = 1
				};

				db.GetTable<NullableKeyRecord>()
					.Merge()
					.Using(new[] { record })
					.OnTargetKey()
					.UpdateWhenMatched()
					.InsertWhenNotMatched()
					.Merge();

				Assert.That(db.GetTable<NullableKeyRecord>().Count(), Is.EqualTo(1));

				db.GetTable<NullableKeyRecord>()
					.Merge()
					.Using(new[] { record })
					.OnTargetKey()
					.UpdateWhenMatched()
					.InsertWhenNotMatched()
					.Merge();

				Assert.That(db.GetTable<NullableKeyRecord>().Count(), Is.EqualTo(1));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1238")]
		public void MergeOnExplicitKeyWithNullKeyColumn([MergeDataContextSource(false)] string context)
		{
			using (var db = GetDataConnection(context))
			using (db.BeginTransaction())
			{
				db.GetTable<NullableKeyRecord>().Delete();

				var record = new NullableKeyRecord()
				{
					Key1 = 143,
					Key2 = null,
					Data = 1
				};

				db.GetTable<NullableKeyRecord>()
					.Merge()
					.Using(new[] { record })
					.On((t, s) => t.Key1 == s.Key1 && t.Key2 == s.Key2)
					.UpdateWhenMatched()
					.InsertWhenNotMatched()
					.Merge();

				Assert.That(db.GetTable<NullableKeyRecord>().Count(), Is.EqualTo(1));

				db.GetTable<NullableKeyRecord>()
					.Merge()
					.Using(new[] { record })
					.On((t, s) => t.Key1 == s.Key1 && t.Key2 == s.Key2)
					.UpdateWhenMatched()
					.InsertWhenNotMatched()
					.Merge();

				Assert.That(db.GetTable<NullableKeyRecord>().Count(), Is.EqualTo(1));
			}
		}

		[Table("InheritanceParent")]
		public class NullableKeyRecord
		{
			[Column("InheritanceParentId"), PrimaryKey]           public int     Key1;
			[Column("Name"),                PrimaryKey, Nullable] public string? Key2;
			[Column("TypeDiscriminator")]                         public int?    Data;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3304")]
		public void MergeInsertWithClassValueConvertedToIntParameter([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			var ms = new MappingSchema();
			ms.SetConverter<VersionedMergeTarget.RowVersion, int>(c => c?.Version ?? 0);
			ms.SetConverter<VersionedMergeTarget.RowVersion, DataParameter>(version => new DataParameter()
			{
				DataType = DataType.Int32,
				Value    = version?.Version ?? 0
			});
			ms.SetConverter<int, VersionedMergeTarget.RowVersion>(v => new VersionedMergeTarget.RowVersion() { Version = v });

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable<VersionedMergeTarget>();
			var data = new VersionedMergeTarget()
			{
				UserId = TestData.Guid1
			};

			var query = tb.Merge()
					.Using(new[] {data })
					.OnTargetKey()
					.InsertWhenNotMatched();

			query.Merge();
		}

		[Table]
		public class VersionedMergeTarget
		{
			[Column    ] public RowVersion Version   { get; set; } = null!;
			[Column    ] public DateTime?    UpdatedOn { get; set; }
			[PrimaryKey] public Guid         UserId    { get; set; }
			[Column    ] public Guid?        Value     { get; set; }

			public class RowVersion
			{
				public int Version { get; set; }
			}
		}
	}
}
