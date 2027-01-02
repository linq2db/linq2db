using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Interceptors;
using LinqToDB.Internal.Async;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.Tools.Comparers;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	// Runs twice: once with combined multi-statement execution off (the 6.x default) and once with it on. Eager loading on
	// the Default strategy is the combinable one, so this is where both shapes need real coverage — the engine must not go
	// untested just because it does not ship enabled.
	[TestFixture(false)]
	[TestFixture(true)]
	public class EagerLoadingTests(bool combinedCommands) : TestBase
	{
		// Overrides the base helper by overload resolution — the base declares GetDataContext(string, MappingSchema? = null,
		// ...), so this exact-arity one wins for every plain GetDataContext(context) call and the fixture parameter reaches
		// all ~70 of them without editing any. The two sites passing their own options builder or mapping schema keep their
		// existing behaviour.
		protected ITestDataContext GetDataContext(string configuration)
		{
			// Eager loads do not combine on a remote context, so with it on the remote context runs the same eager load as
			// separate commands. Same SQL, different physical grouping — which would make the remote baseline differ from
			// the direct one for every test in this fixture, for a reason that is not a SQL divergence. Suppressing the
			// baseline for that leg keeps the direct-vs-remote gate STRICT for the whole suite instead of loosening the
			// comparison to tolerate the difference.
			//
			// The leg still RUNS: skipping it with Assert.Ignore breaks the tests whose expected failure is declared by
			// attribute ([ThrowsForProvider] and friends), because the IgnoreException arrives before the exception they
			// require and is reported as the wrong type.
			if (combinedCommands && configuration.IsRemote())
				CustomTestContext.Get().Set(CustomTestContext.BASELINE_DISABLED, true);

			return base.GetDataContext(configuration, o => o.UseCombinedCommands(combinedCommands));
		}

		[Table]
		sealed class MasterClass
		{
			[Column][PrimaryKey] public int Id1 { get; set; }
			[Column][PrimaryKey] public int Id2 { get; set; }
			[Column] public string? Value { get; set; }

			[Column] public byte[]? ByteValues { get; set; }

			[Association(ThisKey = nameof(Id1), OtherKey = nameof(DetailClass.MasterId))]
			public List<DetailClass> Details { get; set; } = null!;

			[Association(QueryExpressionMethod = nameof(DetailsQueryImpl))]
			public DetailClass[] DetailsQuery { get; set; } = null!;

			static Expression<Func<MasterClass, IDataContext, IQueryable<DetailClass>>> DetailsQueryImpl()
			{
				return (m, dc) => dc.GetTable<DetailClass>().Where(d => d.MasterId == m.Id1 && d.MasterId == m.Id2 && d.DetailId % 2 == 0);
			}

			// Value equality by key so the in-memory AssertQuery reference groups by master the same way
			// SQL does (by key), rather than by object reference.
			public override bool Equals(object? obj) => obj is MasterClass other && other.Id1 == Id1 && other.Id2 == Id2;
			public override int GetHashCode()         => (Id1, Id2).GetHashCode();
		}

		[Table]
		sealed class MasterManyId
		{
			[Column] public int Id1 { get; set; }
			[Column] public int Id2 { get; set; }
			[Column] public int Id3 { get; set; }
			[Column] public int Id4 { get; set; }
			[Column] public int Id5 { get; set; }
			[Column] public int Id6 { get; set; }
			[Column] public int Id7 { get; set; }
			[Column] public int Id8 { get; set; }
			[Column] public int Id9 { get; set; }

			[Column] public string? Value { get; set; }

			public List<DetailClass> Details { get; set; } = null!;
		}

		[Table]
		sealed class DetailClass
		{
			[Column][PrimaryKey] public int DetailId { get; set; }
			[Column] public int? MasterId { get; set; }
			[Column] public string? DetailValue { get; set; }

			[Association(ThisKey = nameof(MasterId), OtherKey = nameof(MasterClass.Id1))]
			public MasterClass? Master { get; set; }

			[Association(ThisKey = nameof(DetailId), OtherKey = nameof(SubDetailClass.DetailId))]
			public SubDetailClass[] SubDetails { get; set; } = null!;
		}

		[Table]
		sealed class SubDetailClass
		{
			[Column][PrimaryKey] public int SubDetailId { get; set; }
			[Column] public int? DetailId { get; set; }
			[Column] public string? SubDetailValue { get; set; }

			[Association(ThisKey = nameof(DetailId), OtherKey = nameof(DetailClass.DetailId))]
			public SubDetailClass? Detail { get; set; }

		}

		sealed class SubDetailDTO
		{
			public int SubDetailId { get; set; }
			public int? DetailId { get; set; }
			public string? SubDetailValue { get; set; }
		}

		static IQueryable<SubDetailDTO> MakeDTO(IQueryable<SubDetailClass> details)
		{
			return details.Select(d => new SubDetailDTO
			{
				//DetailId = d.DetailId,
				//SubDetailId = d.SubDetailId,
				SubDetailValue = d.SubDetailValue + "_Projected"
			});
		}

		(MasterClass[], DetailClass[]) GenerateData()
		{
			var master = Enumerable.Range(1, 10).Select(i => new MasterClass { Id1 = i, Id2 = i, Value = "Str" + i })
				.ToArray();

			var detail = master.SelectMany(m => m.Id1 % 2 == 0 ? Enumerable.Empty<DetailClass>() : Enumerable.Range(1, m.Id1)
					.Select(i => new DetailClass
					{
						DetailId = m.Id1 * 1000 + i,
						DetailValue = "DetailValue" + m.Id1 * 1000 + i,
						MasterId = m.Id1
					}))
				.ToArray();

			return (master, detail);
		}

		(MasterClass[], DetailClass[], SubDetailClass[]) GenerateDataWithSubDetail()
		{
			var (masterRecords, detailRecords) = GenerateData();

			var subdetail = detailRecords
				.SelectMany(m => Enumerable.Range(1, m.DetailId / 100)
					.Select(i => new SubDetailClass
					{
						DetailId = m.DetailId,
						SubDetailValue = "SubDetailValue" + m.DetailId * 1000 + i,
						SubDetailId = m.DetailId * 1000 + i
					}))
				.ToArray();

			return (masterRecords, detailRecords, subdetail);
		}

		(MasterManyId[], DetailClass[]) GenerateDataManyId()
		{
			var master = Enumerable.Range(1, 10)
				.Select(i => new MasterManyId
				{
					Id1 = i,
					Id2 = i + 2,
					Id3 = i + 3,
					Id4 = i + 4,
					Id5 = i + 5,
					Id6 = i + 6,
					Id7 = i + 7,
					Id8 = i + 8,
					Id9 = i + 9,
					Value = "Str" + i
				})
				.ToArray();

			var detail = master
				.SelectMany(m => Enumerable.Range(1, m.Id1)
					.Select(i => new DetailClass
					{
						DetailId = m.Id1 * 1000 + i,
						DetailValue = "DetailValue" + m.Id1 * 1000 + i,
						MasterId = m.Id1
					}))
				.ToArray();

			return (master, detail);
		}

		[Test]
		public void TestLoadWith([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();
			var intParam = 0;

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query =
				from m in master.LoadWith(m => m.Details).LoadWith(m => m.DetailsQuery)
				where m.Id1 >= intParam
				select m;

			var expectedQuery =
				from m in masterRecords
				where m.Id1 >= intParam
				select new MasterClass
				{
					Id1          = m.Id1,
					Id2          = m.Id2,
					Value        = m.Value,
					Details      = detailRecords.Where(d => d.MasterId == m.Id1).ToList(),
					DetailsQuery = detailRecords.Where(d => d.MasterId == m.Id1 && d.MasterId == m.Id2 && d.DetailId % 2 == 0).ToArray(),
				};

			var result = query.ToList();

			var expected = expectedQuery.ToList();

			foreach (var item in result.Concat(expected))
			{
				item.Details = item.Details.OrderBy(_ => _.DetailId).ToList();
				item.DetailsQuery = item.DetailsQuery.OrderBy(_ => _.DetailId).ToArray();
			}

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2442")]
		public async Task TestLoadWithAsyncEnumerator([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();
			var intParam = 0;

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query =
				from m in master.LoadWith(m => m.Details).LoadWith(m => m.DetailsQuery)
				where m.Id1 >= intParam
				select m;

			var expectedQuery =
				from m in masterRecords
				where m.Id1 >= intParam
				select new MasterClass
				{
					Id1          = m.Id1,
					Id2          = m.Id2,
					Value        = m.Value,
					Details      = detailRecords.Where(d => d.MasterId == m.Id1).ToList(),
					DetailsQuery = detailRecords.Where(d => d.MasterId == m.Id1 && d.MasterId == m.Id2 && d.DetailId % 2 == 0).ToArray(),
				};

			var result = new List<MasterClass>();

			await foreach (var item in (IAsyncEnumerable<MasterClass>)query)
				result.Add(item);

			var expected = expectedQuery.ToList();

			foreach (var item in result.Concat(expected))
			{
				item.Details = item.Details.OrderBy(_ => _.DetailId).ToList();
				item.DetailsQuery = item.DetailsQuery.OrderBy(_ => _.DetailId).ToArray();
			}

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Test]
		public void TestLoadWithAndExtensions([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var (masterRecords, detailRecords, subDetailRecords) = GenerateDataWithSubDetail();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);
			using var subDetail = db.CreateLocalTable(subDetailRecords);

			var query =
				from d in detail
				from m in master.InnerJoin(m => m.Id1 == d.MasterId)
				where m.Id1.In(1, 2)
				select d;

			query = query.LoadWith(d => d.SubDetails).ThenLoad(sd => sd.Detail);
			var result = query.ToArray();

			Assert.That(result, Has.Length.EqualTo(1));
			Assert.That(result[0].SubDetails, Has.Length.EqualTo(100));
			Assert.That(result[0].SubDetails[0].Detail, Is.Not.Null);
		}

		[Test]
		public void TestLoadWithAndDuplications([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query =
				from m in master
				from d in detail.InnerJoin(d => m.Id1 == d.MasterId)
				select m;

			query = query.LoadWith(d => d.Details);

			var expectedQuery =
				from m in masterRecords
				join dd in detailRecords on m.Id1 equals dd.MasterId
				select new MasterClass
				{
					Id1 = m.Id1,
					Id2 = m.Id2,
					Value = m.Value,
					Details = detailRecords.Where(d => m.Id1 == d.MasterId).ToList(),
				};

			var result = query.ToList();
			var expected = expectedQuery.ToList();

			foreach (var item in result.Concat(expected))
				item.Details = item.Details.OrderBy(_ => _.DetailId).ToList();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Test]
		public void TestLoadWithFromProjection([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var (masterRecords, detailRecords, subDetailRecords) = GenerateDataWithSubDetail();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);
			using var subDetail = db.CreateLocalTable(subDetailRecords);

			var subQuery =
				from m in master
				from d in detail.InnerJoin(d => m.Id1 == d.MasterId)
				select new {m, d};

			var query = subQuery.Select(r => new { One = r, Two = r.d });

			query = query
				.LoadWith(a => a.One.m.Details).ThenLoad(d => d.SubDetails)
				.LoadWith(a => a.One.d.SubDetails)
				.LoadWith(b => b.Two.SubDetails).ThenLoad(sd => sd.Detail);

			var result = query.ToArray();

			foreach (var item in result)
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(ReferenceEquals(item.One.d, item.Two), Is.True);
					Assert.That(item.Two.SubDetails, Is.Not.Empty);
				}

				Assert.That(item.Two.SubDetails[0].Detail, Is.Not.Null);
			}
		}

		[Test]
		public void TestLoadWithToString1([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			var query = db.Parent.LoadWith(p => p.Children);
			query.ToArray();

			var sql = query.ToSqlQuery().Sql;

			Assert.That(sql, Does.Not.Contain("LoadWithQueryable"));

			// two queries generated, now returns sql for main query
			CompareSql(
				"""
				SELECT
					[t1].[ParentID],
					[t1].[Value1]
				FROM
					[Parent] [t1]
				""",
				sql
			);
		}

		[Test]
		public void TestLoadWithToString2([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Person.LoadWith(p => p.Patient).AsQueryable();
			query.ToArray();

			var sql = query.ToSqlQuery().Sql;

			sql.ShouldNotContain("LoadWithQueryable");

			var select = query.GetSelectQuery();

			// one query with join generated

			select.From.Tables.Count.ShouldBe(1);
			select.From.Tables[0].Joins.Count.ShouldBe(1);
			select.From.Tables[0].Joins[0].JoinType.ShouldBe(JoinType.Left);
		}

		[Test]
		public void TestLoadWithDeep([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords, subDetailRecords) = GenerateDataWithSubDetail();
			var intParam = 1;

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);
			using var subDetail = db.CreateLocalTable(subDetailRecords);

			var query =
				from m in master.LoadWith(m => m.Details).LoadWith(m => m.Details[0].SubDetails)
				where m.Id1 >= intParam
				select m;

			var expectedQuery =
				from m in masterRecords
				where m.Id1 >= intParam
				select new MasterClass
				{
					Id1 = m.Id1,
					Id2 = m.Id2,
					Value = m.Value,
					Details = detailRecords.Where(d => d.MasterId == m.Id1).Select(d => new DetailClass
					{
						DetailId = d.DetailId,
						DetailValue = d.DetailValue,
						MasterId = d.MasterId,
						SubDetails = subDetailRecords.Where(s => s.DetailId == d.DetailId).ToArray()
					}).ToList(),
				};

			var result = query.ToList();
			var expected = expectedQuery.ToList();

			foreach (var item in result.Concat(expected))
			{
				item.Details = item.Details.OrderBy(_ => _.DetailId).ToList();

				foreach (var subItem in item.Details)
					subItem.SubDetails = subItem.SubDetails.OrderBy(_ => _.SubDetailId).ToArray();
			}

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Test]
		public void TestMethodMappedProjection([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords, subDetailRecords) = GenerateDataWithSubDetail();
			var intParam = 1;

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);
			using var subDetail = db.CreateLocalTable(subDetailRecords);

			var query =
				from m in master
				where m.Id1 >= intParam
				select new
				{
					Id1 = m.Id1,
					Id2 = m.Id2,
					Value = m.Value,
					Details = m.Details.Select(d => new
					{
						DetailId = d.DetailId,
						DetailValue = d.DetailValue,
						MasterId = d.MasterId,
						SubDetails = MakeDTO(d.SubDetails.AsQueryable()).ToArray()
					}).ToList(),
				};

			var result = query.ToList();
		}

		[Test]
		public void TestSelectProjectionList([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();
			var intParam = 0;

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query =
				from m in master
				where m.Id1 >= intParam
				select new
				{
					MId = m.Id1,
					Details1 = detail.InnerJoin(d => d.MasterId == m.Id1 && d.MasterId == m.Id2).ToList(),
					Details2 = detail.InnerJoin(d => d.MasterId == m.Id1 && d.MasterId % 2 == 0).ToList()
				};

			var result = query.ToArray();
		}

		[Test]
		public async Task TestSelectProjectionListAsync([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();
			var intParam = 0;

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query =
				from m in master
				where m.Id1 >= intParam
				select new
				{
					MId = m.Id1,
					MId2 = m.Id2,
					Details1 = detail.InnerJoin(d => d.MasterId == m.Id1 && d.MasterId == m.Id2).ToList(),
					Details2 = detail.InnerJoin(d => d.MasterId == m.Id1 && d.MasterId % 2 == 0).ToArray(),
				};

			var result = await query.ToArrayAsync();
		}

		[Test]
		public async Task TestSelectAssociationProjectionListAsync([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();
			var intParam = 0;

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query =
				from m in master
				orderby m.Id2 descending
				where m.Id1 >= intParam
				select new
				{
					IdSum = m.Id1 + 100,
					Association1 = m.Details.ToArray(),
					Association2 = m.Details.Where(d => d.DetailId % 2 == 0).ToArray(),
					Association3 = m.Details.Where(d => d.DetailId % 2 == 0).Select(d => d.DetailId).ToArray(),
					Association4 = m.Details.Where(d => d.DetailId % 2 == 0).ToDictionary(d => d.DetailId),
				};

			var result = await query.ToArrayAsync();
		}

		[Test]
		public void TestWhenMasterConnectedViaExpression([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var (masterRecords, detailRecords) = GenerateDataManyId();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var masterQuery =
				from m in master
				group m by m.Id1 into g
				select new
				{
					Count = g.Count(),
					Details1 = detail.Where(d => d.MasterId == g.Key).ToArray(),
					Details2 = detail.Where(d => d.MasterId > g.Key).ToArray()
				};

			var result = masterQuery.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4624")]
		public void TestGroupByEntityKeyEagerLoad([DataSources] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query =
				from d in detail.LoadWith(x => x.Master!.Details)
				group d by d.Master into g
				select new
				{
					g.Key!.Id1,
					Details = g.Key!.Details.Select(x => x.DetailId).OrderBy(x => x).ToList()
				};

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4624 - anonymous (non-scalar) composite key, member-root column read off g.Key")]
		public void TestGroupByCompositeKeyEagerLoad([DataSources] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query =
				from d in detail
				group d by new { d.MasterId } into g
				select new
				{
					g.Key.MasterId,
					Details = detail.Where(x => x.MasterId == g.Key.MasterId).Select(x => x.DetailId).OrderBy(x => x).ToList()
				};

			AssertQuery(query);
		}

		[Test]
		public void TestQueryableAssociation([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var masterQuery =
				from m in master
				where m.Id1 > 5
				select new
				{
					m.Id1,
					Details1 = m.DetailsQuery,
					Details2 = m.DetailsQuery.Where(d => d.DetailId % 2 == 0).ToArray(),
					Details3 = m.DetailsQuery.Where(d => d.DetailId % 2 == 0).Select(c => c.DetailValue).ToArray(),
				};

			var result = masterQuery.ToArray();
		}

		[Test]
		public void TestRecursive([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords, subDetailRecords) = GenerateDataWithSubDetail();

			var masterFilter = 5;
			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);
			using var subDetail = db.CreateLocalTable(subDetailRecords);

			var masterQuery =
				from master_1 in master
				where master_1.Id1 > masterFilter
				select new
				{
					master_1.Id1,
					Details = detail.Where(d_1 => d_1.MasterId == master_1.Id1).Select(masterP_1 => new
					{
						SubDetails = subDetail.Where(d_b => d_b.DetailId == masterP_1.DetailId).ToArray(),
						Another = masterP_1.SubDetails
					}).ToArray()
				};

			var expectedQuery =
				from master_1 in masterRecords
				where master_1.Id1 > masterFilter
				select new
				{
					master_1.Id1,
					Details = detailRecords.Where(d_1 => d_1.MasterId == master_1.Id1).Select(masterP_1 => new
					{
						SubDetails = subDetailRecords.Where(d_b => d_b.DetailId == masterP_1.DetailId).ToArray(),
						Another = subDetailRecords.Where(d_b => d_b.DetailId == masterP_1.DetailId).ToArray()
					}).ToArray()
				};

			var result   = masterQuery.ToArray();
			var expected = expectedQuery.ToArray();

			result = result.Select(_ => new { _.Id1, Details = _.Details.Select(_ => new { SubDetails = _.SubDetails.OrderBy(_ => _.SubDetailId).ToArray(), Another = _.Another.OrderBy(_ => _.SubDetailId).ToArray() }).OrderBy(_ => _.SubDetails.First().DetailId).ToArray() }).ToArray();
			expected = expected.Select(_ => new { _.Id1, Details = _.Details.Select(_ => new { SubDetails = _.SubDetails.OrderBy(_ => _.SubDetailId).ToArray(), Another = _.Another.OrderBy(_ => _.SubDetailId).ToArray() }).OrderBy(_ => _.SubDetails.First().DetailId).ToArray() }).ToArray();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(expected));
		}

		[Test]
		public void TestWhenMasterIsNotConnected([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords) = GenerateDataManyId();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var masterQuery =
				from m in master.Take(11)
				group m by m.Id1 into g
				select new
				{
					Count = g.Count(),
					Details = detail.ToArray()
				};

			var expectedQuery =
				from m in masterRecords.Take(11)
				group m by m.Id1 into g
				select new
				{
					Count = g.Count(),
					Details = detailRecords.ToArray()
				};

			var result = masterQuery.ToArray();
			var expected = expectedQuery.ToArray();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(result));
		}

		[Test]
		public void TestSelectMany([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords, subDetailRecords) = GenerateDataWithSubDetail();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);
			using var subDetails = db.CreateLocalTable(subDetailRecords);

			var query =
				from m in master.Take(20)
				from d in detail
				select new
				{
					Detail = d,
					SubDetails = subDetails.Where(sd => sd.DetailId == d.DetailId).ToArray(),
					SubDetailsAssocaited = d.SubDetails
				};

			var expectedQuery =
				from m in masterRecords.Take(20)
				from d in detailRecords
				select new
				{
					Detail = d,
					SubDetails = subDetailRecords.Where(sd => sd.DetailId == d.DetailId).ToArray(),
					SubDetailsAssocaited = subDetailRecords.Where(sd => sd.DetailId == d.DetailId).ToArray()
				};

			var result   = query.ToArray();
			var expected = expectedQuery.ToArray();

			result = result.Select(_ => new { _.Detail, SubDetails = _.SubDetails.OrderBy(_ => _.SubDetailId).ToArray(), SubDetailsAssocaited = _.SubDetailsAssocaited.OrderBy(_ => _.SubDetailId).ToArray() }).ToArray();
			expected = expected.Select(_ => new { _.Detail, SubDetails = _.SubDetails.OrderBy(_ => _.SubDetailId).ToArray(), SubDetailsAssocaited = _.SubDetailsAssocaited.OrderBy(_ => _.SubDetailId).ToArray() }).ToArray();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(result));
		}

		[Test]
		public void TestJoin([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query =
				from m in master.Take(20)
				join d in detail on m.Id1 equals d.MasterId
				select new
				{
					Detail = d,
					Masters = master.Where(mm => m.Id1 == d.MasterId).ToArray()
				};

			var expectedQuery =
				from m in masterRecords.Take(20)
				join d in detailRecords on m.Id1 equals d.MasterId
				select new
				{
					Detail = d,
					Masters = masterRecords.Where(mm => m.Id1 == d.MasterId).ToArray()
				};

			var result   = query.ToArray();
			var expected = expectedQuery.ToArray();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(result));
		}

		[Test]
		public void TestPureGroupJoin([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query = master
				.Take(20)
				.GroupJoin(
				detail, m => m.Id1, d => d.MasterId,
					(m1, d) => new { Master = m1, Details = d.ToArray() }
				);

			var expectedQuery = masterRecords
				.Take(20)
				.GroupJoin(
					detailRecords, m => m.Id1, d => d.MasterId,
					(m1, d) => new { Master = m1, Details = d.ToArray() }
				);

			var result   = query.ToArray();
			var expected = expectedQuery.ToArray();

			expected = expected.Select(_ => new { _.Master, Details = _.Details.OrderBy(_ => _.DetailId).ToArray() }).ToArray();
			result = result.Select(_ => new { _.Master, Details = _.Details.OrderBy(_ => _.DetailId).ToArray() }).ToArray();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(result));
		}

		[ActiveIssue(3619, Configuration = TestProvName.AllClickHouse, ErrorMessage = "Expected Was")]
		[Test]
		public void TestGroupJoin([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords, subDetailRecords) = GenerateDataWithSubDetail();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);
			using var subDetail = db.CreateLocalTable(subDetailRecords);

			var query =
				from m in master.OrderByDescending(m => m.Id2).Take(20)
				join d in detail on m.Id1 equals d.MasterId into j
				from dd in j
				select new
				{
					Master = m,
					Detail = dd,
					DetailAssociated = dd.SubDetails,
					DetailAssociatedFiltered = dd.SubDetails.OrderBy(sd => sd.SubDetailValue).Take(10).ToArray(),
					Masters = master.Where(mm => mm.Id1 == dd.MasterId).OrderBy(mm => mm.Value).Take(10).ToArray()
				};

			var expectedQuery =
				from m in masterRecords.OrderByDescending(m => m.Id2).Take(20)
				join d in detailRecords on m.Id1 equals d.MasterId into j
				from dd in j
				select new
				{
					Master = m,
					Detail = dd,
					DetailAssociated = subDetailRecords.Where(sd => sd.DetailId == dd.DetailId).ToArray(),
					DetailAssociatedFiltered = subDetailRecords.OrderBy(sd => sd.SubDetailValue).Where(sd => sd.DetailId == dd.DetailId).Take(10).ToArray(),
					Masters = masterRecords.Where(mm => mm.Id1 == dd.MasterId).OrderBy(mm => mm.Value).Take(10).ToArray()
				};

			var result   = query.ToArray();
			var expected = expectedQuery.ToArray();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(result));
		}

		[Test]
		public void TestDeepGroupJoin([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords, subDetailRecords) = GenerateDataWithSubDetail();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);
			using var subDetail = db.CreateLocalTable(subDetailRecords);

			var query = master
				.OrderByDescending(m => m.Id2)
				.Take(20)
				.GroupJoin(detail, m => m.Id1, d => d.MasterId, (m, ds) => new { m, ds })
				.GroupJoin(
					master, dd => dd.m.Id1, mm => mm.Id1, (dd, mm) =>
					new
					{
						dd.m.Id1,
						Details = dd.ds.ToArray(),
						Masters = mm.ToArray()
					}
				);

			var expectedQuery = masterRecords
				.OrderByDescending(m => m.Id2)
				.Take(20)
				.GroupJoin(detailRecords, m => m.Id1, d => d.MasterId, (m, ds) => new { m, ds })
				.GroupJoin(
					masterRecords, dd => dd.m.Id1, mm => mm.Id1, (dd, mm) =>
					new
					{
						dd.m.Id1,
						Details = dd.ds.ToArray(),
						Masters = mm.ToArray()
					}
				);

			var result   = query.ToArray();
			var expected = expectedQuery.ToArray();

			expected = expected.Select(_ => new { _.Id1, Details = _.Details.OrderBy(_ => _.DetailId).ToArray(), Masters = _.Masters.OrderBy(_ => _.Id2).ToArray() }).ToArray();
			result = result.Select(_ => new { _.Id1, Details = _.Details.OrderBy(_ => _.DetailId).ToArray(), Masters = _.Masters.OrderBy(_ => _.Id2).ToArray() }).ToArray();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(result));
		}

		[Test]
		public void TestDeepJoin([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords, subDetailRecords) = GenerateDataWithSubDetail();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);
			using var subDetail = db.CreateLocalTable(subDetailRecords);

			var query = master
				.OrderByDescending(m => m.Id2)
				.Take(20)
				.GroupJoin(detail, m => m.Id1, d => d.MasterId, (m, ds) => new { m, ds })
				.Join(
					master, dd => dd.m.Id1, mm => mm.Id1, (dd, mm) =>
					new
					{
						dd.m.Id1,
						Details = dd.ds.ToArray(),
						Master = mm
					}
				);

			var expectedQuery = masterRecords
				.OrderByDescending(m => m.Id2)
				.Take(20)
				.GroupJoin(detailRecords, m => m.Id1, d => d.MasterId, (m, ds) => new { m, ds })
				.Join(
					masterRecords, dd => dd.m.Id1, mm => mm.Id1, (dd, mm) =>
					new
					{
						dd.m.Id1,
						Details = dd.ds.ToArray(),
						Master = mm
					}
				);

			var result   = query.ToArray();
			var expected = expectedQuery.ToArray();

			expected = expected.Select(_ => new { _.Id1, Details = _.Details.OrderBy(_ => _.DetailId).ToArray(), _.Master }).ToArray();
			result = result.Select(_ => new { _.Id1, Details = _.Details.OrderBy(_ => _.DetailId).ToArray(), _.Master }).ToArray();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(result));
		}

		[Test]
		public void TestSubSelect([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords, subDetailRecords) = GenerateDataWithSubDetail();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query = master
				.OrderByDescending(m => m.Id2)
				.Take(20)
				.Select(m => new { Master = m })
				.Distinct();

			var result = query
				.Select(e => new
				{
					e.Master,
					Details = e.Master.Details.Select(d => new { d.DetailId, d.DetailValue }).ToArray()
				})
				.ToArray();

			var expectedQuery = masterRecords
				.OrderByDescending(m => m.Id2)
				.Take(20)
				.Select(m => new { Master = m })
				.Distinct();

			var expected = expectedQuery
				.Select(e => new
				{
					e.Master,
					Details = detailRecords.Where(dr => dr.MasterId == e.Master.Id1).Select(d => new { d.DetailId, d.DetailValue }).ToArray()
				})
				.ToArray();

			result = result.Select(_ => new { _.Master, Details = _.Details.OrderBy(_ => _.DetailId).ToArray() }).ToArray();
			expected = expected.Select(_ => new { _.Master, Details = _.Details.OrderBy(_ => _.DetailId).ToArray() }).ToArray();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(result));
		}

		[Test]
		public void TestSelectGroupBy([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query =
				from m in master.OrderByDescending(m => m.Id2).Take(20)
				join d in detail on m.Id1 equals d.MasterId into j
				from dd in j
				select new
				{
					Master = m,
					Detail = dd,
					FirstMaster = master
						.Where(mm => mm.Id1 == dd.MasterId)
						.AsEnumerable()
						.GroupBy(_ => _.Id1)
						.Select(_ => _.OrderBy(mm => mm.Id1).First())
				};

			var expectedQuery =
				from m in masterRecords.OrderByDescending(m => m.Id2).Take(20)
				join d in detailRecords on m.Id1 equals d.MasterId into j
				from dd in j
				select new
				{
					Master = m,
					Detail = dd,
					FirstMaster = masterRecords
						.Where(mm => mm.Id1 == dd.MasterId)
						.GroupBy(_ => _.Id1)
						.Select(_ => _.OrderBy(mm => mm.Id1).First())
				};

			var result   = query.ToArray();
			var expected = expectedQuery.ToArray();

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer(result));
		}

		[Test]
		public void TestTupleQueryingFabric([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query1 =
				from m in master
				select Tuple.Create(m, m.Id1);

			var query2 =
				from q in query1
				where q.Item2 > 5 && q.Item1.Id2 > 5
				select q.Item1;

			var result = query2.ToArray();
		}

		[Test]
		public void TestTupleQueryingNew([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query1 =
				from m in master
				select new Tuple<MasterClass, int>(m, m.Id1);

			var query2 =
				from q in query1
				where q.Item2 > 5 && q.Item1.Id2 > 5
				select q.Item1;

			var result = query2.ToArray();
		}

		[Test]
		public void TestCorrectFilteringMembers([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);

			var query1 = master.Select(e => new { e.Id1, e.Value, e.ByteValues });
			var query2 = master.Select(e => new { e.Id1, Value = (string?)"Str", e.ByteValues });

			var concated = query1.Concat(query2);

			var query = concated.Select(e1 => new
			{
				e1.Id1,
				e1.Value,
				e1.ByteValues
			});

			var result = query.ToArray();

			var equery1 = masterRecords.Select(e => new { e.Id1, e.Value, e.ByteValues });
			var equery2 = masterRecords.Select(e => new { e.Id1, Value = (string?)"Str", e.ByteValues });

			var econcated = equery1.Concat(equery2);

			var equery = econcated.Select(e1 => new
			{
				e1.Id1,
				e1.Value,
				e1.ByteValues
			});

			var expected = equery.ToArray();

			AreEqual(expected, result);
		}

		private static X InitData<X>(X entity) => entity; // for simplicity

		[Test]
		public void ProjectionWithExtension([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var result = master
				.LoadWith(x => x.Details).Select(x => InitData(x))
				.ToArray();

			var result2 = master
				.LoadWith(x => x.Details).Select(x => InitData(x)).Select(x => new { x = InitData(x)})
				.ToArray();

			Assert.That(result, Has.Length.EqualTo(result2.Length));
		}

		[Test]
		public void ProjectionWithoutClass([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query = master.Select(x => new
			{
				Details = x.Details.Select(d => d.DetailValue)
			});

			var result = query.Select(m => m.Details).ToList();

			var expectedQuery = masterRecords.Select(x => new
			{
				Details = detailRecords.Where(d => d.MasterId == x.Id1).Select(d => d.DetailValue)
			});

			var expected = expectedQuery.Select(m => m.Details).ToList();

			AreEqual(expected, result);
		}

		[Test]
		public void FirstSingleWithFilter([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query = master.Select(x => new
			{
				x.Id1,
				Details = x.Details.Select(d => d.DetailValue)
			});

			query.FirstOrDefault(x => x.Id1 == 1);
			query.First(x => x.Id1 == 1);
			query.Single(x => x.Id1 == 1);
		}

		[Test]
		public async Task FirstSingleWithFilterAsync([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query = master.Select(x => new
			{
				x.Id1,
				Details = x.Details.Select(d => d.DetailValue)
			});

			_ = await query.FirstOrDefaultAsync(x => x.Id1 == 1);
			_ = await query.FirstAsync(x => x.Id1 == 1);
			_ = await query.SingleAsync(x => x.Id1 == 1);
		}

		[Test]
		public void TestSkipTake([DataSources] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query =
				from m in master.LoadWith(m => m.Details)
				select new
				{
					m,
					details = m.Details.OrderBy(d => d.DetailId).Skip(1).Take(2).ToList()
				};

			AssertQuery(query);
		}

		[Table]
		sealed class LimitParent
		{
			[PrimaryKey] public int Id { get; set; }
		}

		[Table]
		sealed class LimitChild
		{
			[PrimaryKey] public int Id       { get; set; }
			[Column]     public int ParentId { get; set; }
		}

		// parent 1 has three children, parent 2 one, parent 3 none; inserted out of Id order so that ordering decides the row
		static LimitParent[] LimitParents() =>
		[
			new LimitParent { Id = 1 },
			new LimitParent { Id = 2 },
			new LimitParent { Id = 3 },
		];

		static LimitChild[] LimitChildren() =>
		[
			new LimitChild { Id = 12, ParentId = 1 },
			new LimitChild { Id = 20, ParentId = 2 },
			new LimitChild { Id = 11, ParentId = 1 },
			new LimitChild { Id = 10, ParentId = 1 },
		];

		static string FormatLimited(int parentId, IEnumerable<int> childIds)
		{
			return parentId + ":" + string.Join(",", childIds.OrderBy(id => id));
		}

		[ActiveIssue(6936, Configurations = [TestProvName.AllSybase, TestProvName.AllMySql57, ProviderName.Firebird25],
			ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "There is no method '{0}' on type 'LinqToDB.LinqExtensions' that matches the specified arguments",
			Details = "Take(() => n) and Skip(() => 1) throw, Take(n) and Skip(1) return the rows. Measured on Sybase.Managed, MySqlConnector 5.7 and Firebird 2.5; untested: the native Sybase client and MySql.Data 5.7. A refusal turns this red too.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6936")]
		// Sybase ASE, MySQL 5.7 and Firebird 2.5 are the reported providers; SQLite is the control from the report.
		public void EagerLoadTakeSkipByExpression(
			[IncludeDataSources(true, TestProvName.AllSybase, TestProvName.AllMySql57, ProviderName.Firebird25, TestProvName.AllSQLiteBase)] string context,
			[Values] bool skip)
		{
			var n = 1;

			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(LimitParents());
			using var children = db.CreateLocalTable(LimitChildren());

			var expected = skip
				? new[] { "1:11,12", "2:", "3:" }
				: new[] { "1:10",    "2:20", "3:" };

			// control: the overloads with a value
			var controlQuery = skip
				? parents
					.Select(p => new
					{
						p.Id,
						Items = children
							.Where(c => c.ParentId == p.Id)
							.OrderBy(c => c.Id)
							.Skip(1)
							.ToList(),
					})
				: parents
					.Select(p => new
					{
						p.Id,
						Items = children
							.Where(c => c.ParentId == p.Id)
							.OrderBy(c => c.Id)
							.Take(n)
							.ToList(),
					});

			controlQuery
				.ToArray()
				.OrderBy(r => r.Id)
				.Select(r => FormatLimited(r.Id, r.Items.Select(c => c.Id)))
				.ShouldBe(expected);

			var query = skip
				? parents
					.Select(p => new
					{
						p.Id,
						Items = children
							.Where(c => c.ParentId == p.Id)
							.OrderBy(c => c.Id)
							.Skip(() => 1)
							.ToList(),
					})
				: parents
					.Select(p => new
					{
						p.Id,
						Items = children
							.Where(c => c.ParentId == p.Id)
							.OrderBy(c => c.Id)
							.Take(() => n)
							.ToList(),
					});

			query
				.ToArray()
				.OrderBy(r => r.Id)
				.Select(r => FormatLimited(r.Id, r.Items.Select(c => c.Id)))
				.ShouldBe(expected);
		}

		public enum TakeOneShape
		{
			Entity,
			OneColumn,
			TwoColumns,
			WithoutOrderBy,
			KeyedStrategy,
			SkipThenTake,
			ByExpression,
			ByVariable,
			Two,
		}

		[ActiveIssue(6937, Configurations = [ProviderName.Firebird25, TestProvName.AllMySql57, TestProvName.AllNativeAccess],
			ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = ErrorHelper.Error_OUTER_Joins,
			Details = "Take(1) is refused, Take(one) returns the rows. Measured on Firebird 2.5, MySqlConnector 5.7, Access ACE ODBC and ACE OLE DB; untested: MySql.Data 5.7 and Access Jet.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6937")]
		// Firebird 2.5, MySQL 5.7 and Access are the reported providers; Sybase ASE and SQLite are the controls from the report.
		public void EagerLoadTakeOne(
			[IncludeDataSources(true, ProviderName.Firebird25, TestProvName.AllMySql57, TestProvName.AllNativeAccess, TestProvName.AllSybase, TestProvName.AllSQLiteBase)] string context,
			[Values(TakeOneShape.Entity, TakeOneShape.OneColumn, TakeOneShape.TwoColumns, TakeOneShape.WithoutOrderBy)] TakeOneShape shape)
		{
			AssertTakeOne(context, shape);
		}

		[ActiveIssue(6937, Configurations = [ProviderName.Firebird25, TestProvName.AllMySql57],
			ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = ErrorHelper.Error_OUTER_Joins,
			Details = "Take(1) is refused with the KeyedQuery strategy. Measured on Firebird 2.5 and MySqlConnector 5.7; untested: MySql.Data 5.7.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6937")]
		// The providers of EagerLoadTakeOne. Native Access is left out although it is reported: it would still refuse the list of keys (https://github.com/linq2db/linq2db/issues/6740).
		public void EagerLoadTakeOneKeyedStrategy(
			[IncludeDataSources(true, ProviderName.Firebird25, TestProvName.AllMySql57, TestProvName.AllSybase, TestProvName.AllSQLiteBase)] string context)
		{
			AssertTakeOne(context, TakeOneShape.KeyedStrategy);
		}

		[ActiveIssue(6937, Configurations = [ProviderName.Firebird25, TestProvName.AllMySql57],
			ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = ErrorHelper.Error_OUTER_Joins,
			Details = "Skip(1).Take(1) is refused. Measured on Firebird 2.5 and MySqlConnector 5.7; untested: MySql.Data 5.7.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6937")]
		// The providers of EagerLoadTakeOne; Access returns the rows here.
		public void EagerLoadTakeOneAfterSkip(
			[IncludeDataSources(true, ProviderName.Firebird25, TestProvName.AllMySql57, TestProvName.AllNativeAccess, TestProvName.AllSybase, TestProvName.AllSQLiteBase)] string context)
		{
			AssertTakeOne(context, TakeOneShape.SkipThenTake);
		}

		[Table]
		sealed class LimitValue
		{
			[PrimaryKey] public int Id       { get; set; }
			[Column]     public int ParentId { get; set; }
			[Column]     public int Value    { get; set; }

			// parent 1 has a repeated value and a smaller one, parent 2 one value, parent 3 none
			public static readonly LimitValue[] Data =
			[
				new() { Id = 10, ParentId = 1, Value = 5 },
				new() { Id = 11, ParentId = 1, Value = 5 },
				new() { Id = 12, ParentId = 1, Value = 3 },
				new() { Id = 20, ParentId = 2, Value = 7 },
			];
		}

		[ActiveIssue(6937, Configurations = [ProviderName.Firebird25, TestProvName.AllMySql57, TestProvName.AllNativeAccess],
			ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = ErrorHelper.Error_OUTER_Joins,
			Details = "Take(1) after Distinct() is refused. Measured on Firebird 2.5, MySqlConnector 5.7, Access ACE ODBC and ACE OLE DB; untested: MySql.Data 5.7 and Access Jet.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6937")]
		// Firebird 2.5, MySQL 5.7 and Access are the reported providers, Sybase ASE is the control from the report; SQLite is not covered here.
		public void EagerLoadTakeOneAfterDistinct(
			[IncludeDataSources(true, ProviderName.Firebird25, TestProvName.AllMySql57, TestProvName.AllNativeAccess, TestProvName.AllSybase)] string context)
		{
			using var db      = GetDataContext(context);
			using var parents = db.CreateLocalTable(LimitParents());
			using var values  = db.CreateLocalTable(LimitValue.Data);

			parents
				.Select(p => new
				{
					p.Id,
					Items = values
						.Where(c => c.ParentId == p.Id)
						.Select(c => new { c.Value })
						.Distinct()
						.OrderBy(c => c.Value)
						.Take(1)
						.ToList(),
				})
				.ToArray()
				.OrderBy(r => r.Id)
				.Select(r => FormatLimited(r.Id, r.Items.Select(c => c.Value)))
				.ShouldBe(new[] { "1:3", "2:7", "3:" });
		}

		[ActiveIssue(6937, Configurations = [ProviderName.Firebird25, TestProvName.AllMySql57, TestProvName.AllNativeAccess],
			ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = ErrorHelper.Error_OUTER_Joins,
			Details = "Take(() => 1) is refused; the rows need #6936 as well. Measured on Firebird 2.5, MySqlConnector 5.7, Access ACE ODBC and ACE OLE DB; untested: MySql.Data 5.7 and Access Jet.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6937")]
		// The providers of EagerLoadTakeOne; EagerLoadTakeSkipByExpression covers this limit on Sybase ASE.
		public void EagerLoadTakeOneByExpression(
			[IncludeDataSources(true, ProviderName.Firebird25, TestProvName.AllMySql57, TestProvName.AllNativeAccess, TestProvName.AllSQLiteBase)] string context)
		{
			AssertTakeOne(context, TakeOneShape.ByExpression);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6937")]
		// The providers of EagerLoadTakeOne. Control: a limit in a variable and a limit of two return the rows.
		public void EagerLoadTakeOneControl(
			[IncludeDataSources(true, ProviderName.Firebird25, TestProvName.AllMySql57, TestProvName.AllNativeAccess, TestProvName.AllSybase, TestProvName.AllSQLiteBase)] string context,
			[Values(TakeOneShape.ByVariable, TakeOneShape.Two)] TakeOneShape shape)
		{
			AssertTakeOne(context, shape);
		}

		void AssertTakeOne(string context, TakeOneShape shape)
		{
			var one = 1;

			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(LimitParents());
			using var children = db.CreateLocalTable(LimitChildren());

			if (shape == TakeOneShape.WithoutOrderBy)
			{
				var unordered = parents
					.Select(p => new
					{
						p.Id,
						Items = children
							.Where(c => c.ParentId == p.Id)
							.Take(1)
							.ToList(),
					})
					.ToArray()
					.OrderBy(r => r.Id)
					.ToArray();

				unordered
					.Select(r => r.Items.Count)
					.ShouldBe(new[] { 1, 1, 0 });
				unordered
					.SelectMany(r => r.Items, (r, c) => c.ParentId == r.Id)
					.ShouldAllBe(isOwnChild => isOwnChild);

				return;
			}

			var result = shape switch
			{
				TakeOneShape.Entity => parents
					.Select(p => new
					{
						p.Id,
						Items = children
							.Where(c => c.ParentId == p.Id)
							.OrderBy(c => c.Id)
							.Take(1)
							.ToList(),
					})
					.ToArray()
					.Select(r => (r.Id, Items: FormatLimited(r.Id, r.Items.Select(c => c.Id)))),

				TakeOneShape.OneColumn => parents
					.Select(p => new
					{
						p.Id,
						Items = children
							.Where(c => c.ParentId == p.Id)
							.OrderBy(c => c.Id)
							.Select(c => c.Id)
							.Take(1)
							.ToList(),
					})
					.ToArray()
					.Select(r => (r.Id, Items: FormatLimited(r.Id, r.Items))),

				TakeOneShape.TwoColumns => parents
					.Select(p => new
					{
						p.Id,
						Items = children
							.Where(c => c.ParentId == p.Id)
							.OrderBy(c => c.Id)
							.Select(c => new { c.Id, c.ParentId })
							.Take(1)
							.ToList(),
					})
					.ToArray()
					.Select(r => (r.Id, Items: FormatLimited(r.Id, r.Items.Select(c => c.Id)))),

				TakeOneShape.KeyedStrategy => parents
					.Select(p => new
					{
						p.Id,
						Items = children
							.Where(c => c.ParentId == p.Id)
							.OrderBy(c => c.Id)
							.Take(1)
							.ToList(),
					})
					.WithKeyedLoadStrategy()
					.ToArray()
					.Select(r => (r.Id, Items: FormatLimited(r.Id, r.Items.Select(c => c.Id)))),

				TakeOneShape.SkipThenTake => parents
					.Select(p => new
					{
						p.Id,
						Items = children
							.Where(c => c.ParentId == p.Id)
							.OrderBy(c => c.Id)
							.Skip(1)
							.Take(1)
							.ToList(),
					})
					.ToArray()
					.Select(r => (r.Id, Items: FormatLimited(r.Id, r.Items.Select(c => c.Id)))),

				TakeOneShape.ByExpression => parents
					.Select(p => new
					{
						p.Id,
						Items = children
							.Where(c => c.ParentId == p.Id)
							.OrderBy(c => c.Id)
							.Take(() => 1)
							.ToList(),
					})
					.ToArray()
					.Select(r => (r.Id, Items: FormatLimited(r.Id, r.Items.Select(c => c.Id)))),

				TakeOneShape.ByVariable => parents
					.Select(p => new
					{
						p.Id,
						Items = children
							.Where(c => c.ParentId == p.Id)
							.OrderBy(c => c.Id)
							.Take(one)
							.ToList(),
					})
					.ToArray()
					.Select(r => (r.Id, Items: FormatLimited(r.Id, r.Items.Select(c => c.Id)))),

				TakeOneShape.Two => parents
					.Select(p => new
					{
						p.Id,
						Items = children
							.Where(c => c.ParentId == p.Id)
							.OrderBy(c => c.Id)
							.Take(2)
							.ToList(),
					})
					.ToArray()
					.Select(r => (r.Id, Items: FormatLimited(r.Id, r.Items.Select(c => c.Id)))),

				_ => throw new InvalidOperationException(),
			};

			var expected = shape switch
			{
				TakeOneShape.SkipThenTake => new[] { "1:11",    "2:",   "3:" },
				TakeOneShape.Two          => new[] { "1:10,11", "2:20", "3:" },
				_                         => new[] { "1:10",    "2:20", "3:" },
			};

			result
				.OrderBy(r => r.Id)
				.Select(r => r.Items)
				.ShouldBe(expected);
		}

		// SQLite only: the defect is in the expression build passes, not in any provider's SQL.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6643")]
		public void AssociationFilterIsNullOrWhiteSpace([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();

			// null, blank and real values, so the filter has rows to drop and rows to keep
			foreach (var d in detailRecords)
			{
				d.DetailValue = (d.DetailId % 3) switch
				{
					0 => null,
					1 => "  ",
					_ => d.DetailValue,
				};
			}

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query =
				from m in master.LoadWith(m => m.Details)
				select new
				{
					m.Id1,
					Details = m.Details
						.Where(d => !string.IsNullOrWhiteSpace(d.DetailValue))
						.ToList()
				};

			AssertQuery(query);
		}

		// SQLite only: the defect is in the expression build passes, not in any provider's SQL.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6643")]
		public void AssociationFilterSqlLike([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var result = master
				.Select(m => new
				{
					m.Id1,
					Details = m.Details
						.Where(d => Sql.Like(d.DetailValue, "%1"))
						.ToList()
				})
				.ToList();

			// Sql.Like has no client-side implementation, so the expected rows come from the source data
			var actual = result
				.SelectMany(r => r.Details, (r, d) => (r.Id1, d.DetailId))
				.OrderBy(p => p.DetailId)
				.ToArray();

			var expected = detailRecords
				.Where(d => d.DetailValue!.EndsWith('1'))
				.Select(d => (Id1: d.MasterId!.Value, d.DetailId))
				.OrderBy(p => p.DetailId)
				.ToArray();

			result.Count.ShouldBe(masterRecords.Length);
			actual.ShouldBe(expected);
		}

		[Table]
		sealed class TextNotesParent
		{
			[Column, PrimaryKey              ] public int     Id    { get; set; }
			[Column(DataType = DataType.Text)] public string? Notes { get; set; }
		}

		[Table(nameof(TextNotesParent))]
		sealed class TextNotesParentNoKey
		{
			[Column                          ] public int     Id    { get; set; }
			[Column(DataType = DataType.Text)] public string? Notes { get; set; }
		}

		[Table]
		sealed class TextNotesChild
		{
			[Column, PrimaryKey] public int Id       { get; set; }
			[Column            ] public int ParentId { get; set; }
		}

		// The keys of an eager load are read with SELECT DISTINCT, which SQL Server (text) and Oracle (CLOB) refuse on a
		// large-text column: a child filter that reads such a column of the parent must key on the filter, not on the column.
		[Test]
		public void ChildFilterOnParentTextColumn([IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllOracle, TestProvName.AllSQLite)] string context)
		{
			TextNotesParent[] parents =
			[
				new() { Id = 1, Notes = "example" },
				new() { Id = 2, Notes = "other"   },
				new() { Id = 3, Notes = "sample"  },
				new() { Id = 4, Notes = null      },
			];

			TextNotesChild[] children =
			[
				new() { Id = 10, ParentId = 1 },
				new() { Id = 11, ParentId = 1 },
				new() { Id = 20, ParentId = 2 },
				new() { Id = 30, ParentId = 3 },
			];

			using var db          = GetDataContext(context);
			using var parentTable = db.CreateLocalTable(parents);
			using var childTable  = db.CreateLocalTable(children);

			var byParent = parentTable
				.Select(p => new
				{
					p.Id,
					Children = childTable
						.Where(c => Sql.Like(p.Notes, "%amp%"))
						.Select(c => c.Id)
						.ToList(),
				})
				.ToList();

			// No primary key on the parent, so the eager load cannot key on it.
			var byParentAndLink = db.GetTable<TextNotesParentNoKey>()
				.Select(p => new
				{
					p.Id,
					Children = childTable
						.Where(c => Sql.Like(p.Notes, "%amp%") && c.ParentId == p.Id)
						.Select(c => c.Id)
						.ToList(),
				})
				.ToList();

			// Sql.Like has no client-side implementation, so the expected rows come from the source data
			bool Matches(string? notes) => notes?.Contains("amp", StringComparison.Ordinal) == true;

			byParent
				.OrderBy(r => r.Id)
				.Select(r => (r.Id, Children: string.Join(",", r.Children.OrderBy(id => id))))
				.ShouldBe(parents.Select(p => (p.Id, Children: Matches(p.Notes) ? "10,11,20,30" : "")));

			byParentAndLink
				.OrderBy(r => r.Id)
				.Select(r => (r.Id, Children: string.Join(",", r.Children.OrderBy(id => id))))
				.ShouldBe(parents.Select(p => (p.Id, Children: string.Join(",", children.Where(c => Matches(p.Notes) && c.ParentId == p.Id).Select(c => c.Id)))));
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, TestProvName.AllMySql57, TestProvName.AllSybase, TestProvName.AllOracle11, TestProvName.AllMariaDB, TestProvName.AllDB2, TestProvName.AllInformix, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void TestAggregate([DataSources] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query =
				from m in master.LoadWith(m => m.Details)
				select new
				{
					Sum = m.Details
						.Select(x => x.DetailId)
						.Distinct()
						.OrderBy(x => x)
						.Skip(1).Take(5)
						.Sum(),

					Count = m.Details
						.Select(x => x.DetailValue)
						.Distinct()
						.OrderBy(x => x)
						.Skip(1).Take(2)
						.Count()
				};

			AssertQuery(query);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, TestProvName.AllMySql57, TestProvName.AllSybase, TestProvName.AllOracle11, TestProvName.AllMariaDB, TestProvName.AllDB2, TestProvName.AllInformix, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void TestAggregateAverage([DataSources] string context)
		{
			var (masterRecords, detailRecords) = GenerateData();

			using var db = GetDataContext(context);
			using var master = db.CreateLocalTable(masterRecords);
			using var detail = db.CreateLocalTable(detailRecords);

			var query =
				from m in master.LoadWith(m => m.Details)
				where m.Details.Count() > 1
				select new
				{
					Average = m.Details.Select(x => x.DetailId)
							.Distinct()
							.OrderBy(x => x)
							.Skip(1).Take(5)
							.Average(x => (double)x),
				};

			AssertQuery(query);
		}

		[Table]
		public partial class Blog
		{
			[Column] public int     Id     { get; set; }
			[Column] public string? Title  { get; set; }
			[Column] public string? Slogan { get; set; }
			[Column] public string? UserId { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(Post.BlogId))]
			public virtual ICollection<Post> Posts { get; set; } = null!;

			public static readonly Blog[] Data = new[]
			{
				new Blog() { Id = 1, Title = "Another .NET Core Guy", Slogan = "Doing .NET Core Stuff", UserId = TestData.Guid1.ToString("N") }
			};
		}

		[Table]
		public partial class Post
		{
			[Column] public int     Id          { get; set; }
			[Column] public int     BlogId      { get; set; }
			[Column] public string? Title       { get; set; }
			[Column] public string? PostContent { get; set; }
			[Column] public bool    IsDeleted   { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(PostTag.PostId), CanBeNull = true)]
			public virtual ICollection<PostTag> PostTags { get; set; } = null!;

			public static readonly Post[] Data = new[]
			{
				new Post() { Id = 1, BlogId = 1, Title = "Post 1", PostContent = "Content 1 is about EF Core and Razor page", IsDeleted = false },
				new Post() { Id = 2, BlogId = 1, Title = "Post 2", PostContent = "Content 2 is about Dapper", IsDeleted = false },
				new Post() { Id = 3, BlogId = 1, Title = "Post 3", PostContent = "Content 3", IsDeleted = true },
				new Post() { Id = 4, BlogId = 1, Title = "Post 4", PostContent = "Content 4", IsDeleted = false },
			};
		}

		[Table]
		public partial class Tag
		{
			[Column] public int     Id        { get; set; }
			[Column] public string? Name      { get; set; }
			[Column] public bool    IsDeleted { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(PostTag.TagId), CanBeNull = true)]
			public virtual ICollection<PostTag> PostTags { get; set; } = null!;

			public static readonly Tag[] Data = new[]
			{
				new Tag() { Id = 1, Name = "Razor Page", IsDeleted = false },
				new Tag() { Id = 2, Name = "EF Core", IsDeleted = false },
				new Tag() { Id = 3, Name = "Dapper", IsDeleted = false },
				new Tag() { Id = 4, Name = "Slapper Dapper", IsDeleted = false },
				new Tag() { Id = 5, Name = "SqlKata", IsDeleted = true },
			};
		}

		[Table]
		public partial class PostTag
		{
			[Column] public int  Id        { get; set; }
			[Column] public int  PostId    { get; set; }
			[Column] public int  TagId     { get; set; }
			[Column] public bool IsDeleted { get; set; }

			[Association(ThisKey = nameof(PostId), OtherKey = nameof(EagerLoadingTests.Post.Id), CanBeNull = false)]
			public virtual Post Post { get; set; } = null!;
			[Association(ThisKey = nameof(TagId), OtherKey = nameof(EagerLoadingTests.Tag.Id), CanBeNull = false)]
			public virtual Tag  Tag  { get; set; } = null!;

			public static readonly PostTag[] Data = new[]
			{
				new PostTag() { Id = 1, PostId = 1, TagId = 1, IsDeleted = false },
				new PostTag() { Id = 2, PostId = 1, TagId = 2, IsDeleted = false },
				new PostTag() { Id = 3, PostId = 2, TagId = 3, IsDeleted = false },
				new PostTag() { Id = 4, PostId = 4, TagId = 5, IsDeleted = false },
			};
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1862")]
		public void NestedCollectionProjectionsOrdered([IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var blog = db.CreateLocalTable(Blog.Data);
			using var post = db.CreateLocalTable(Post.Data);
			using var tage = db.CreateLocalTable(Tag.Data);
			using var postTag = db.CreateLocalTable(PostTag.Data);

			var blogId = 1;
			var query = blog
				.Where(b => b.Id == blogId)
				.Select(b => new
				{
					b.Id,
					b.Title,
					Posts = b.Posts.Select(p => new
					{
						p.Id,
						p.Title,
						p.PostContent,
						Tags = p.PostTags.Where(pp => !pp.IsDeleted).Select(t => new
						{
							Id = t.TagId,
							t.Tag.Name
						}).OrderBy(t => t.Id).ToArray()
					}).OrderBy(op => op.Id).ToArray()
				});

			var result = new
			{
				Blog = query.ToArray()
			};

			Assert.That(result.Blog, Has.Length.EqualTo(1));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result.Blog[0].Id, Is.EqualTo(1));
				Assert.That(result.Blog[0].Title, Is.EqualTo("Another .NET Core Guy"));
				Assert.That(result.Blog[0].Posts, Has.Length.EqualTo(4));
				Assert.That(result.Blog[0].Posts[0].Id, Is.EqualTo(1));
				Assert.That(result.Blog[0].Posts[0].Title, Is.EqualTo("Post 1"));
				Assert.That(result.Blog[0].Posts[0].PostContent, Is.EqualTo("Content 1 is about EF Core and Razor page"));
				Assert.That(result.Blog[0].Posts[0].Tags, Has.Length.EqualTo(2));
				Assert.That(result.Blog[0].Posts[0].Tags[0].Id, Is.EqualTo(1));
				Assert.That(result.Blog[0].Posts[0].Tags[0].Name, Is.EqualTo("Razor Page"));
				Assert.That(result.Blog[0].Posts[0].Tags[1].Id, Is.EqualTo(2));
				Assert.That(result.Blog[0].Posts[0].Tags[1].Name, Is.EqualTo("EF Core"));

				Assert.That(result.Blog[0].Posts[1].Id, Is.EqualTo(2));
				Assert.That(result.Blog[0].Posts[1].Title, Is.EqualTo("Post 2"));
				Assert.That(result.Blog[0].Posts[1].PostContent, Is.EqualTo("Content 2 is about Dapper"));
				Assert.That(result.Blog[0].Posts[1].Tags, Has.Length.EqualTo(1));
				Assert.That(result.Blog[0].Posts[1].Tags[0].Id, Is.EqualTo(3));
				Assert.That(result.Blog[0].Posts[1].Tags[0].Name, Is.EqualTo("Dapper"));

				Assert.That(result.Blog[0].Posts[2].Id, Is.EqualTo(3));
				Assert.That(result.Blog[0].Posts[2].Title, Is.EqualTo("Post 3"));
				Assert.That(result.Blog[0].Posts[2].PostContent, Is.EqualTo("Content 3"));
				Assert.That(result.Blog[0].Posts[2].Tags, Is.Empty);

				Assert.That(result.Blog[0].Posts[3].Id, Is.EqualTo(4));
				Assert.That(result.Blog[0].Posts[3].Title, Is.EqualTo("Post 4"));
				Assert.That(result.Blog[0].Posts[3].PostContent, Is.EqualTo("Content 4"));
				Assert.That(result.Blog[0].Posts[3].Tags, Has.Length.EqualTo(1));
				Assert.That(result.Blog[0].Posts[3].Tags[0].Id, Is.EqualTo(5));
				Assert.That(result.Blog[0].Posts[3].Tags[0].Name, Is.EqualTo("SqlKata"));
			}
		}

		public class EventScheduleItemBase
		{
			public EventScheduleItemBase()
			{
			}

			[PrimaryKey]
			[Column] public int  Id                        { get; set; }
			[Column] public int  EventId                   { get; set; }
			[Column] public bool IsActive                  { get; set; } = true;
			[Column] public int? ParentEventScheduleItemId { get; set; }
		}

		[Table]
		public class EventScheduleItem : EventScheduleItemBase
		{
			public EventScheduleItem()
			{
				Persons = new List<EventScheduleItemPerson>();
				ChildSchedules = new List<EventScheduleItem>();
			}

			[Association(ThisKey = nameof(ParentEventScheduleItemId), OtherKey = nameof(Id))]
			public virtual EventScheduleItem? ParentSchedule { get; set; }
			[Association(ThisKey = nameof(Id), OtherKey = nameof(ParentEventScheduleItemId))]
			public virtual List<EventScheduleItem> ChildSchedules { get; set; } = null!;
			[Association(ThisKey = nameof(Id), OtherKey = nameof(EventScheduleItemPerson.EventScheduleItemId))]
			public virtual List<EventScheduleItemPerson> Persons { get; set; } = null!;

			public static EventScheduleItem[] Items { get; } =
				new[]
				{
					new EventScheduleItem() { Id = 1, EventId = 1, IsActive = true, ParentEventScheduleItemId = 1 },
					new EventScheduleItem() { Id = 2, EventId = 2, IsActive = true, ParentEventScheduleItemId = 2 }
				};
		}

		[Table]
		public class EventScheduleItemPerson
		{
			[Column] public int Id                    { get; set; }
			[Column] public int EventSchedulePersonId { get; set; }
			[Column] public int EventScheduleItemId   { get; set; }

			[Association(ThisKey = nameof(EventSchedulePersonId), OtherKey = nameof(EventSchedulePerson.Id))]
			public virtual EventSchedulePerson Person { get; set; } = null!;
			[Association(ThisKey = nameof(EventScheduleItemId), OtherKey = nameof(EventScheduleItem.Id))]
			public virtual EventScheduleItem ScheduleItem { get; set; } = null!;

			public static EventScheduleItemPerson[] Items { get; } =
				new[]
				{
					new EventScheduleItemPerson() { Id = 1, EventSchedulePersonId = 1, EventScheduleItemId = 1 },
					new EventScheduleItemPerson() { Id = 2, EventSchedulePersonId = 2, EventScheduleItemId = 2 }
				};
		}

		[Table]
		public class EventSchedulePerson
		{
			public EventSchedulePerson()
			{
				EventScheduleItemPersons = new List<EventScheduleItemPerson>();
			}

			[Column] public int  Id             { get; set; }
			[Column] public int? TicketNumberId { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(EventScheduleItemPerson.EventSchedulePersonId))]
			public virtual ICollection<EventScheduleItemPerson> EventScheduleItemPersons { get; set; }

			public static EventSchedulePerson[] Items { get; } =
				new[]
				{
					new EventSchedulePerson() { Id = 1, TicketNumberId = 1 },
					new EventSchedulePerson() { Id = 2, TicketNumberId = 2 }
				};
		}

		public class EventScheduleListModel : EventScheduleItemBase
		{
			public List<EventScheduleListPersonModel> Persons { get; set; } = new List<EventScheduleListPersonModel>();
		}

		public class EventScheduleListPersonModel
		{
			public int  Id                    { get; set; }
			public int  EventSchedulePersonId { get; set; }
			public int? TicketNumberId        { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2196")]
		public void ProjectedNestedCollectionWithAssociation([IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(EventScheduleItem.Items))
			using (db.CreateLocalTable(EventScheduleItemPerson.Items))
			using (db.CreateLocalTable(EventSchedulePerson.Items))
			{
				var eventId = 1;

				var query = db.GetTable<EventScheduleItem>()
					.Where(p => p.EventId == eventId && p.IsActive)
					.Select(p => new EventScheduleListModel()
					{
						Id      = p.Id,
						Persons = p.Persons.Select(pp => new EventScheduleListPersonModel()
						{
							EventSchedulePersonId = pp.EventSchedulePersonId,
							Id                    = pp.Id,
							TicketNumberId        = pp.Person.TicketNumberId
						}).ToList()
					});

				var result = query.ToList();

				Assert.That(result, Has.Count.EqualTo(1));
				Assert.That(result[0].Persons, Has.Count.EqualTo(1));
			}
		}

		[Table]
		sealed class AttendanceSheet
		{
			[PrimaryKey]
			[Column] public int Id;

			public static AttendanceSheet[] Items { get; } =
				new[]
				{
					new AttendanceSheet() { Id = 1 },
					new AttendanceSheet() { Id = 2 }
				};
		}

		[Table]
		sealed class AttendanceSheetRow
		{
			[Column] public int Id;
			[Column] public int AttendanceSheetId;

			public static AttendanceSheetRow[] Items { get; } =
				new[]
				{
					new AttendanceSheetRow() { Id = 1, AttendanceSheetId = 1 },
					new AttendanceSheetRow() { Id = 2, AttendanceSheetId = 2 },
					new AttendanceSheetRow() { Id = 3, AttendanceSheetId = 1 },
					new AttendanceSheetRow() { Id = 4, AttendanceSheetId = 2 },
				};
		}

		sealed class AttendanceSheetDTO
		{
			public List<AttendanceSheetRowListModel> Rows = null!;
		}

		sealed class AttendanceSheetRowListModel
		{
			public AttendanceSheetRowListModel(AttendanceSheetRow row)
			{
				AttendanceSheetId = row.AttendanceSheetId;
			}

			public int AttendanceSheetId;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2307")]
		public void GroupJoinProjectedToConstructedList([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var sheets = db.CreateLocalTable(AttendanceSheet.Items);
			using var sheetRows = db.CreateLocalTable(AttendanceSheetRow.Items);

			var query =
				from sheet in sheets
				join row in sheetRows on sheet.Id equals row.AttendanceSheetId into rows
				select new AttendanceSheetDTO()
				{
					Rows = rows.Select(x => new AttendanceSheetRowListModel(x)).ToList(),
				};

			query.ToList();
		}

		[Table("MixedParent")]
		sealed class MixedKeyParentRow
		{
			[Column, PrimaryKey] public int Id   { get; set; }
			[Column]             public int Kind { get; set; }
		}

		[Table("MixedChild")]
		sealed class MixedKeyChildRow
		{
			[Column, PrimaryKey] public int Id   { get; set; }
			[Column]             public int Kind { get; set; }
		}

		[Table("MixedParent", IsColumnAttributeRequired = true)]
		sealed class MixedKeyParent
		{
			[Column, PrimaryKey] public int Id { get; set; }
		}

		[Table("MixedChild", IsColumnAttributeRequired = true)]
		sealed class MixedKeyChild
		{
			[Column, PrimaryKey] public int Id { get; set; }
		}

#if NETFRAMEWORK
		[ActiveIssue(6926, ErrorTypeName = "System.Security.VerificationException", ErrorMessage = "Operation could destabilize the runtime",
			Details = "The filter runs on the client, and .NET Framework refuses the compiled call of the dynamic column getter. Measured on SQLite.Classic, SqlCe and Access.Ace.OleDb. A refusal turns this red too.")]
#else
		[ActiveIssue(6926, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Dynamic column getter is not to be called",
			Details = "The query throws for a converter on either side, with both strategies. Measured on every local provider. A refusal turns this red too.")]
#endif
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6926")]
		public void EagerLoadSqlPropertyKeyWithOneSidedConverter(
			[DataSources] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy,
			[Values] bool converterOnParent)
		{
			var converter = new ValueConverterAttribute { ValueConverter = new ValueConverter<int, int>(v => v - 100, v => v + 100, false) };

			var ms      = new MappingSchema();
			var builder = new FluentMappingBuilder(ms);

			if (converterOnParent)
			{
				builder
					.Entity<MixedKeyParent>()
					.HasAttribute(p => Sql.Property<int>(p, "Kind"), converter);
			}
			else
			{
				builder
					.Entity<MixedKeyChild>()
					.HasAttribute(c => Sql.Property<int>(c, "Kind"), converter);
			}

			builder.Build();

			// stored values: the side with the converter holds model value - 100
			var parentKind = converterOnParent ? -99 : 1;
			var childKind  = converterOnParent ? 1 : -99;

			using var db      = GetDataContext(context, ms);
			using var parents = db.CreateLocalTable(
			[
				new MixedKeyParentRow { Id = 1, Kind = parentKind },
			]);
			using var children = db.CreateLocalTable(
			[
				new MixedKeyChildRow { Id = 11, Kind = childKind     },
				new MixedKeyChildRow { Id = 12, Kind = childKind + 1 },
			]);

			var query = db.GetTable<MixedKeyParent>()
				.Select(p => new
				{
					p.Id,
					Children = db.GetTable<MixedKeyChild>()
						.Where(c => Sql.Property<int>(c, "Kind") == Sql.Property<int>(p, "Kind"))
						.ToList(),
				});

			if (strategy == EagerLoadingStrategy.KeyedQuery)
				query = query.WithKeyedLoadStrategy();

			var result = query.ToList();

			result.Count.ShouldBe(1);
			result[0].Id.ShouldBe(1);
			result[0].Children
				.Select(c => c.Id)
				.ShouldBe(new[] { 11 });
		}

		[Table]
		sealed class LoadAsTableUser
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(LoadAsTableUserDetails.UserId), CanBeNull = true)]
			public LoadAsTableUserDetails? Details { get; set; }
		}

		[Table]
		sealed class LoadAsTableUserDetails
		{
			[PrimaryKey] public int UserId { get; set; }
			[Column] public int Age { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3128")]
		public void TableExpressionAfterLoadWithTable([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<LoadAsTableUser>())
			using (db.CreateLocalTable<LoadAsTableUserDetails>())
			{
				db.Insert(new LoadAsTableUser { Id = 10 });
				db.Insert(new LoadAsTableUserDetails { UserId = 10, Age = 18 });

				var result = db.GetTable<LoadAsTableUser>()
					.LoadWithAsTable( _ => _.Details)
					.WithTableExpression("{0} {1}")
					.ToList();

				Assert.That(result, Has.Count.EqualTo(1));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3128")]
		public void TableExpressionFirst([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<LoadAsTableUser>())
			using (db.CreateLocalTable<LoadAsTableUserDetails>())
			{
				db.Insert(new LoadAsTableUser { Id = 10 });
				db.Insert(new LoadAsTableUserDetails { UserId = 10, Age = 18 });

				var result = db.GetTable<LoadAsTableUser>()
					.WithTableExpression("{0} {1}")
					.LoadWithAsTable( _ => _.Details)
					.ToList();

				Assert.That(result, Has.Count.EqualTo(1));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3128")]
		public void WithTableAttributeMethods([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<LoadAsTableUser>())
			using (db.CreateLocalTable<LoadAsTableUserDetails>())
			{
				db.Insert(new LoadAsTableUser { Id = 10 });
				db.Insert(new LoadAsTableUserDetails { UserId = 10, Age = 18 });

				db.Person.Where(p => db.GetTable<LoadAsTableUser>()
					.LoadWithAsTable(_ => _.Details)
					.SchemaName(null).Count() > 0).ToList();
			}
		}

		[Table]
		public class LoadWithFilterRecord
		{
			[PrimaryKey] public int Id { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(LoadWithFilterRecordItem.TestId))]
			public List<LoadWithFilterRecordItem> Items { get; set; } = null!;
		}

		[Table]
		public class LoadWithFilterRecordItem
		{
			[PrimaryKey] public int Id     { get; set; }
			[Column    ] public int TestId { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3664")]
		public void LoadWithFilterUsingChangingVariable([DataSources] string context)
		{
			using var db = GetDataContext(context);

			using var records = db.CreateLocalTable<LoadWithFilterRecord>();
			db.Insert(new LoadWithFilterRecord() { Id = 1 });

			using var items = db.CreateLocalTable(new[]
			{
				new LoadWithFilterRecordItem() { Id = 11, TestId = 1 },
				new LoadWithFilterRecordItem() { Id = 12, TestId = 1 }
			});

			var id = 11;
			var result = records.LoadWith(a => a.Items, a => a.Where(a => a.Id == id)).ToList();
			Assert.That(result, Has.Count.EqualTo(1));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result[0].Id, Is.EqualTo(1));
				Assert.That(result[0].Items, Has.Count.EqualTo(1));
			}

			Assert.That(result[0].Items[0].Id, Is.EqualTo(11));

			id = 12;
			result = records.LoadWith(a => a.Items, a => a.Where(a => a.Id == id)).ToList();

			Assert.That(result, Has.Count.EqualTo(1));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result[0].Id, Is.EqualTo(1));
				Assert.That(result[0].Items, Has.Count.EqualTo(1));
			}

			Assert.That(result[0].Items[0].Id, Is.EqualTo(12));
		}

		[Table(IsColumnAttributeRequired = false)]
		public class LoadWithJoinTable
		{
			[PrimaryKey] public int Id { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(LoadWithJoinItemTable.AssociationKey))]
			public IEnumerable<LoadWithJoinItemTable> Items { get; set; } = null!;
		}

		[Table(IsColumnAttributeRequired = false)]
		public class LoadWithJoinItemTable
		{
			[PrimaryKey] public int Id             { get; set; }
			[Column    ] public int Value          { get; set; }
			[Column    ] public int AssociationKey { get; set; }
		}

		[ActiveIssue(3806, ErrorMessage = "Assert.That(queries.Queries, Has.Count.EqualTo(1))",
			Details = "the association is fetched as a second query instead of an inner join - #3806's subject.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3806")]
		public void LoadWithAssociationSingleQuery([DataSources(false)] string context)
		{
			var queries = new SaveQueriesInterceptor();
			using var db = GetDataContext(context);

			// Combining runs the association query in the main query's command, so the count passes without #3806 being fixed.
			if (db.UsesCombinedEagerLoading())
				Assert.Ignore("The command count is not #3806's subject when eager loading is combined.");

			db.AddInterceptor(queries);

			using var table = db.CreateLocalTable<LoadWithJoinTable>();
			using var items = db.CreateLocalTable<LoadWithJoinItemTable>();

			queries.Queries.Clear();
			table.LoadWith(a => a.Items).Where(a => a.Id != 0).ToList();

			Assert.That(queries.Queries, Has.Count.EqualTo(1));
		}

		[Table]
		public class RecursiveChildrenItem
		{
			[PrimaryKey     ] public int    Id       { get; set; }
			[Column         ] public int?   ParentId { get; set; }
			[Column, NotNull] public string Name     { get; set; } = null!;

			[Association(ThisKey = nameof(Id), OtherKey = nameof(ParentId), CanBeNull = true)]
			public IEnumerable<RecursiveChildrenItem> Children { get; set; } = null!;

			public static RecursiveChildrenItem[] TestData = new[]
			{
				new RecursiveChildrenItem() { Id = 1, ParentId = null, Name = "root"      },
				new RecursiveChildrenItem() { Id = 2, ParentId = 1   , Name = "child 1"   },
				new RecursiveChildrenItem() { Id = 3, ParentId = 2   , Name = "child 1.1" },
				new RecursiveChildrenItem() { Id = 4, ParentId = 2   , Name = "child 1.2" },
				new RecursiveChildrenItem() { Id = 5, ParentId = 1   , Name = "child 2"   },
				new RecursiveChildrenItem() { Id = 6, ParentId = 5   , Name = "child 2.1" },
				new RecursiveChildrenItem() { Id = 7, ParentId = 5   , Name = "child 2.1" },
			};
		}

		public sealed class FirstChildProjection
		{
			public string              Name          { get; set; } = null!;
			public IEnumerable<string> ChildrenNames { get; set; } = null!;

			internal static Expression<Func<RecursiveChildrenItem, FirstChildProjection>> Selector = item => new FirstChildProjection
			{
				Name          = item.Name,
				ChildrenNames = item.Children.AsQueryable().Select(x => x.Name).ToList(),
			};
		}

		public sealed class ItemWithFirstChildProjection
		{
			public string                   Name       { get; set; } = null!;
			public FirstChildProjection? FirstChild { get; set; }

			internal static Expression<Func<RecursiveChildrenItem, ItemWithFirstChildProjection>> Selector = item => new ItemWithFirstChildProjection()
			{
				Name       = item.Name,
				FirstChild = item.Children.AsQueryable().Select(FirstChildProjection.Selector).FirstOrDefault(),
			};
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3799")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void NestedSelectorWithAsQueryableChildren([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<RecursiveChildrenItem>(RecursiveChildrenItem.TestData);

			var result = table.Select(ItemWithFirstChildProjection.Selector).ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4057")]
		public async Task LoadWithKeepConnectionAliveAsync([DataSources] string context)
		{
			DataOptions options;

			await using (var db = GetDataContext(context))
			{
				options = db.Options;
				await db.GetTable<Parent>()
					.LoadWith(x => x.Children)
					.FirstOrDefaultAsync(x => x.ParentID == 3);
			}

			await using (var db = new DataContext(options))
			{
				await db.SetKeepConnectionAliveAsync(true);

				await db.GetTable<Parent>()
					.LoadWith(x => x.Children)
					.FirstOrDefaultAsync(x => x.ParentID == 3);
			}

			await using (var db = new DataContext(options))
			{
				await db.SetKeepConnectionAliveAsync(false);

				await db.GetTable<Parent>()
					.LoadWith(x => x.Children)
					.FirstOrDefaultAsync(x => x.ParentID == 3);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4057")]
		public void LoadWithKeepConnectionAliveSync([DataSources] string context)
		{
			DataOptions options;
			using (var db = GetDataContext(context))
			{
				options = db.Options;

				db.GetTable<Parent>()
					.LoadWith(x => x.Children)
					.FirstOrDefault(x => x.ParentID == 3);
			}

			using (var db = new DataContext(options))
			{
				db.SetKeepConnectionAlive(true);

				db.GetTable<Parent>()
					.LoadWith(x => x.Children)
					.FirstOrDefault(x => x.ParentID == 3);
			}

			using (var db = new DataContext(options))
			{
				db.SetKeepConnectionAlive(false);

				db.GetTable<Parent>()
					.LoadWith(x => x.Children)
					.FirstOrDefault(x => x.ParentID == 3);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4057")]
		public async Task LoadWithKeepConnectionAliveAsyncExplicitTransaction([DataSources] string context)
		{
			DataOptions options;

			await using (var db = GetDataContext(context))
			{
				using var _ = db.BeginTransaction();
				options = db.Options;
				await db.GetTable<Parent>()
					.LoadWith(x => x.Children)
					.FirstOrDefaultAsync(x => x.ParentID == 3);
			}

			await using (var db = new DataContext(options))
			{
				db.SetKeepConnectionAlive(true);

				using var _ = db.BeginTransaction();
				await db.GetTable<Parent>()
					.LoadWith(x => x.Children)
					.FirstOrDefaultAsync(x => x.ParentID == 3);
			}

			await using (var db = new DataContext(options))
			{
				db.SetKeepConnectionAlive(false);

				using var _ = db.BeginTransaction();
				await db.GetTable<Parent>()
					.LoadWith(x => x.Children)
					.FirstOrDefaultAsync(x => x.ParentID == 3);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4057")]
		public void LoadWithKeepConnectionAliveSyncExplicitTransaction([DataSources] string context)
		{
			DataOptions options;
			using (var db = GetDataContext(context))
			{
				options = db.Options;

				using var _ = db.BeginTransaction();
				db.GetTable<Parent>()
					.LoadWith(x => x.Children)
					.FirstOrDefault(x => x.ParentID == 3);
			}

			using (var db = new DataContext(options))
			{
				db.SetKeepConnectionAlive(true);

				using var _ = db.BeginTransaction();
				db.GetTable<Parent>()
					.LoadWith(x => x.Children)
					.FirstOrDefault(x => x.ParentID == 3);
			}

			using (var db = new DataContext(options))
			{
				db.SetKeepConnectionAlive(false);

				using var _ = db.BeginTransaction();
				db.GetTable<Parent>()
					.LoadWith(x => x.Children)
					.FirstOrDefault(x => x.ParentID == 3);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4060")]
		public void LoadWithAfterConcat([DataSources] string context)
		{
			using var db = GetDataContext(context);

			db.Person.Where(p => p.ID == 2)
				.Concat(db.Person.Where(p => p.ID == 3))
				.LoadWith(p => p.Patient)
				.ToList();
		}

		const string LoadWithAfterSetOperationMeasuredAll =
			"Measured on every local provider. A refusal turns this red too.";

		const string LoadWithAfterSetOperationMeasuredExcept =
			"Measured on SQLite, DuckDB, Access.LibRed.Accdb, PostgreSQL 9.2, 9.3, 9.5, 18 and 19, SQL Server 2017, 2022 and 2025 (MS client), MySqlConnector 8.0, MariaDB 11, Oracle 11 to 23 (managed), DB2, Informix.DB2, SapHana.Native and all ClickHouse clients; "
			+ "untested: SQLite MiniProfiler, Access.LibRed.Mdb, PostgreSQL 10 to 17, the other SQL Server versions, databases and client, MySql.Data 8.0, Oracle native and Devart, Informix and SapHana.Odbc. A refusal turns this red too.";

		[ActiveIssue(6804, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "(2, 22, )",
			Details = "Parent stays null. " + LoadWithAfterSetOperationMeasuredAll)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6804")]
		public void LoadWithAfterSetOperationLoadsAssociation(
			[DataSources] string context,
			[Values(SetOperation.Union, SetOperation.UnionAll)] SetOperation operation)
		{
			AssertSetOperationLoadsAssociation(context, operation);
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ActiveIssue(6804, Configurations = [TestProvName.AllAccessLibRed, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllInformix, TestProvName.AllMySql8Plus, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSQLite, TestProvName.AllSqlServer],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "(2, 22, )",
			Details = "Parent stays null. " + LoadWithAfterSetOperationMeasuredExcept)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6804")]
		public void LoadWithAfterSetOperationLoadsAssociationExceptIntersect(
			[DataSources] string context,
			[Values(SetOperation.Except, SetOperation.Intersect)] SetOperation operation)
		{
			AssertSetOperationLoadsAssociation(context, operation);
		}

		void AssertSetOperationLoadsAssociation(string context, SetOperation operation)
		{
			using var db = GetDataContext(context);

			var children = CombineChildren(db, operation)
				.LoadWith(c => c.Parent)
				.ToList();

			AssertChildrenWithParent(children, ExpectedCombinedChildren(operation));
		}

		[ActiveIssue(6804, ErrorTypeName = "System.ArgumentNullException", ErrorMessage = "Value cannot be null.{0}source",
			Details = "Children stays null. " + LoadWithAfterSetOperationMeasuredAll)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6804")]
		public void LoadWithAfterSetOperationLoadsCollectionThenLoad(
			[DataSources] string context,
			[Values(SetOperation.Union, SetOperation.UnionAll)] SetOperation operation)
		{
			AssertSetOperationLoadsCollectionThenLoad(context, operation);
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ActiveIssue(6804, Configurations = [TestProvName.AllAccessLibRed, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllInformix, TestProvName.AllMySql8Plus, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSQLite, TestProvName.AllSqlServer],
			ErrorTypeName = "System.ArgumentNullException", ErrorMessage = "Value cannot be null.{0}source",
			Details = "Children stays null. " + LoadWithAfterSetOperationMeasuredExcept)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6804")]
		public void LoadWithAfterSetOperationLoadsCollectionThenLoadExceptIntersect(
			[DataSources] string context,
			[Values(SetOperation.Except, SetOperation.Intersect)] SetOperation operation)
		{
			AssertSetOperationLoadsCollectionThenLoad(context, operation);
		}

		void AssertSetOperationLoadsCollectionThenLoad(string context, SetOperation operation)
		{
			using var db = GetDataContext(context);

			var parents = CombineParents(db, operation)
				.LoadWith(p => p.Children)
				.ThenLoad(c => c.GrandChildren)
				.ToList();

			var actual = parents
				.OrderBy(p => p.ParentID)
				.Select(p => p.ParentID + ":" + string.Join(";", p.Children
					.OrderBy(c => c.ChildID)
					.Select(c => c.ChildID + "=" + string.Join(",", c.GrandChildren
						.Select(g => g.GrandChildID)
						.OrderBy(id => id)))));

			var expected = new[] { 1, 2, 3 }
				.Select(parentId => parentId + ":" + string.Join(";", Child
					.Where(c => c.ParentID == parentId)
					.OrderBy(c => c.ChildID)
					.Select(c => c.ChildID + "=" + string.Join(",", GrandChild
						.Where(g => g.ParentID == c.ParentID && g.ChildID == c.ChildID)
						.Select(g => g.GrandChildID)
						.OrderBy(id => id)))));

			actual.ShouldBe(expected);
		}

		[ActiveIssue(6804, ErrorTypeName = "System.ArgumentNullException", ErrorMessage = "Value cannot be null.{0}source",
			Details = "Children stays null. " + LoadWithAfterSetOperationMeasuredAll)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6804")]
		public void LoadWithAfterSetOperationLoadsFilteredCollection(
			[DataSources] string context,
			[Values(SetOperation.Union, SetOperation.UnionAll)] SetOperation operation)
		{
			AssertSetOperationLoadsFilteredCollection(context, operation);
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ActiveIssue(6804, Configurations = [TestProvName.AllAccessLibRed, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllInformix, TestProvName.AllMySql8Plus, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSQLite, TestProvName.AllSqlServer],
			ErrorTypeName = "System.ArgumentNullException", ErrorMessage = "Value cannot be null.{0}source",
			Details = "Children stays null. " + LoadWithAfterSetOperationMeasuredExcept)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6804")]
		public void LoadWithAfterSetOperationLoadsFilteredCollectionExceptIntersect(
			[DataSources] string context,
			[Values(SetOperation.Except, SetOperation.Intersect)] SetOperation operation)
		{
			AssertSetOperationLoadsFilteredCollection(context, operation);
		}

		void AssertSetOperationLoadsFilteredCollection(string context, SetOperation operation)
		{
			using var db = GetDataContext(context);

			var parents = CombineParents(db, operation)
				.LoadWith(p => p.Children, q => q.Where(c => c.ChildID > 21))
				.ToList();

			var actual = parents
				.OrderBy(p => p.ParentID)
				.Select(p => p.ParentID + ":" + string.Join(",", p.Children
					.Select(c => c.ChildID)
					.OrderBy(id => id)));

			var expected = new[] { 1, 2, 3 }
				.Select(parentId => parentId + ":" + string.Join(",", Child
					.Where(c => c.ParentID == parentId && c.ChildID > 21)
					.Select(c => c.ChildID)
					.OrderBy(id => id)));

			actual.ShouldBe(expected);
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ActiveIssue(6804, Configurations = [TestProvName.AllAccessLibRed, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllInformix, TestProvName.AllMySql8Plus, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSQLite, TestProvName.AllSqlServer],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "(2, 22, )",
			Details = "Parent stays null. " + LoadWithAfterSetOperationMeasuredExcept)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6804")]
		public void LoadWithAfterFilteredSetOperationLoadsAssociation(
			[DataSources] string context,
			[Values] bool asSubQuery)
		{
			using var db = GetDataContext(context);

			var query = db.Child.Except(db.Child.Where(c => c.ParentID == 1));

			query = asSubQuery
				? query.AsSubQuery()
				: query.Where(c => c.ChildID > 21);

			var children = query
				.LoadWith(c => c.Parent)
				.ToList();

			var expected = Child.Where(c => c.ParentID != 1 && (asSubQuery || c.ChildID > 21));

			AssertChildrenWithParent(children, expected);
		}

		// Native Access is left out: it refuses the list of keys that these strategies send (https://github.com/linq2db/linq2db/issues/6740)
		[ActiveIssue(6804, Configurations = [TestProvName.AllAccessLibRed, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSqlCe, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllSybase, TestProvName.AllYdb],
			ErrorTypeName = "System.ArgumentNullException", ErrorMessage = "Value cannot be null.{0}source",
			Details = "Children stays null. " + LoadWithAfterSetOperationMeasuredAll)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6804")]
		public void LoadWithAfterSetOperationLoadsCollectionWithStrategy(
			[DataSources(TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.KeyedQuery, EagerLoadingStrategy.CteUnion)] EagerLoadingStrategy strategy)
		{
			AssertSetOperationLoadsCollectionWithStrategy(context, SetOperation.UnionAll, strategy);
		}

		// Native Access is left out: it refuses the list of keys that these strategies send (https://github.com/linq2db/linq2db/issues/6740)
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ActiveIssue(6804, Configurations = [TestProvName.AllAccessLibRed, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllInformix, TestProvName.AllMySql8Plus, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSQLite, TestProvName.AllSqlServer],
			ErrorTypeName = "System.ArgumentNullException", ErrorMessage = "Value cannot be null.{0}source",
			Details = "Children stays null. " + LoadWithAfterSetOperationMeasuredExcept)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6804")]
		public void LoadWithAfterSetOperationLoadsCollectionWithStrategyExcept(
			[DataSources(TestProvName.AllNativeAccess)] string context,
			[Values(EagerLoadingStrategy.KeyedQuery, EagerLoadingStrategy.CteUnion)] EagerLoadingStrategy strategy)
		{
			AssertSetOperationLoadsCollectionWithStrategy(context, SetOperation.Except, strategy);
		}

		void AssertSetOperationLoadsCollectionWithStrategy(string context, SetOperation operation, EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context);

			IQueryable<Parent> query = CombineParents(db, operation)
				.LoadWith(p => p.Children);

			query = strategy == EagerLoadingStrategy.KeyedQuery
				? query.WithKeyedLoadStrategy()
				: query.WithUnionLoadStrategy();

			var actual = query
				.ToList()
				.OrderBy(p => p.ParentID)
				.Select(p => p.ParentID + ":" + string.Join(",", p.Children
					.Select(c => c.ChildID)
					.OrderBy(id => id)));

			var expected = new[] { 1, 2, 3 }
				.Select(parentId => parentId + ":" + string.Join(",", Child
					.Where(c => c.ParentID == parentId)
					.Select(c => c.ChildID)
					.OrderBy(id => id)));

			actual.ShouldBe(expected);
		}

		[ActiveIssue(6804, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "(2, 22, )",
			Details = "Parent stays null. " + LoadWithAfterSetOperationMeasuredAll)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6804")]
		public void LoadWithAfterTwoSetOperationsLoadsAssociation([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var children = db.Child.Where(c => c.ParentID == 1)
				.Concat(db.Child.Where(c => c.ParentID == 2))
				.Union(db.Child.Where(c => c.ParentID == 3))
				.LoadWith(c => c.Parent)
				.ToList();

			AssertChildrenWithParent(children, Child.Where(c => c.ParentID <= 3));
		}

		[ActiveIssue(6804, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "(2, 22, )",
			Details = "Parent stays null. " + LoadWithAfterSetOperationMeasuredAll)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6804")]
		public void LoadWithAfterConcatThenOrderByTakeLoadsAssociation([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var children = db.Child.Where(c => c.ParentID == 2)
				.Concat(db.Child.Where(c => c.ParentID == 3))
				.LoadWith(c => c.Parent)
				.OrderBy(c => c.ChildID)
				.Take(3)
				.ToList();

			var expected = Child
				.Where(c => c.ParentID == 2 || c.ParentID == 3)
				.OrderBy(c => c.ChildID)
				.Take(3);

			AssertChildrenWithParent(children, expected);
		}

		[ActiveIssue(6804, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "(2, 22, )",
			Details = "Parent stays null. " + LoadWithAfterSetOperationMeasuredAll)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6804")]
		public void LoadWithAfterConcatUsedInJoinLoadsAssociation([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var loaded = db.Child.Where(c => c.ParentID == 2)
				.Concat(db.Child.Where(c => c.ParentID == 3))
				.LoadWith(c => c.Parent);

			var query =
				from c in loaded
				join p in db.Parent on c.ParentID equals p.ParentID
				select c;

			var children = query.ToList();

			AssertChildrenWithParent(children, Child.Where(c => c.ParentID == 2 || c.ParentID == 3));
		}

		static IQueryable<Child> CombineChildren(ITestDataContext db, SetOperation operation)
		{
			return operation switch
			{
				SetOperation.Union     => db.Child
					.Where(c => c.ParentID <= 2)
					.Union(db.Child.Where(c => c.ParentID >= 2 && c.ParentID <= 3)),
				SetOperation.UnionAll  => db.Child
					.Where(c => c.ParentID <= 2)
					.Concat(db.Child.Where(c => c.ParentID == 3)),
				SetOperation.Except    => db.Child.Except(db.Child.Where(c => c.ParentID == 1)),
				SetOperation.Intersect => db.Child.Intersect(db.Child.Where(c => c.ParentID != 1)),
				_                      => throw new InvalidOperationException(),
			};
		}

		IEnumerable<Child> ExpectedCombinedChildren(SetOperation operation)
		{
			return operation is SetOperation.Union or SetOperation.UnionAll
				? Child.Where(c => c.ParentID <= 3)
				: Child.Where(c => c.ParentID != 1);
		}

		// every operation leaves parents 1, 2 and 3
		static IQueryable<Parent> CombineParents(ITestDataContext db, SetOperation operation)
		{
			return operation switch
			{
				SetOperation.Union     => db.Parent
					.Where(p => p.ParentID <= 2)
					.Union(db.Parent.Where(p => p.ParentID >= 2 && p.ParentID <= 3)),
				SetOperation.UnionAll  => db.Parent
					.Where(p => p.ParentID <= 2)
					.Concat(db.Parent.Where(p => p.ParentID == 3)),
				SetOperation.Except    => db.Parent
					.Where(p => p.ParentID <= 4)
					.Except(db.Parent.Where(p => p.ParentID == 4)),
				SetOperation.Intersect => db.Parent
					.Where(p => p.ParentID <= 3)
					.Intersect(db.Parent.Where(p => p.ParentID >= 1)),
				_                      => throw new InvalidOperationException(),
			};
		}

		static void AssertChildrenWithParent(IEnumerable<Child> actual, IEnumerable<Child> expected)
		{
			var actualRows = actual
				.Select(c => (c.ParentID, c.ChildID, LoadedParentID: c.Parent == null ? (int?)null : c.Parent.ParentID))
				.OrderBy(r => r.ChildID);

			var expectedRows = expected
				.Select(c => (c.ParentID, c.ChildID, LoadedParentID: (int?)c.ParentID))
				.OrderBy(r => r.ChildID);

			actualRows.ShouldBe(expectedRows);
		}

		[Table]
		sealed class Item
		{
			[PrimaryKey] public int Id { get; set; }
			[Column] public string? Text { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(ItemValue.ItemId), CanBeNull = true)]
			public IEnumerable<ItemValue> Values { get; set; } = null!;
		}

		[Table]
		sealed class ItemValue
		{
			[PrimaryKey] public int Id { get; set; }
			[Column] public int ItemId { get; set; }
			[Column] public decimal Value { get; set; }
		}

		[ThrowsRequiresCorrelatedSubquery]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3226")]
		public void OrderByAssociationSum([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable<Item>();
			using var t2 = db.CreateLocalTable<ItemValue>();

			t1
				.OrderBy(x => x.Values.Sum(y => y.Value))
				.Select(x => new
				{
					Id = x.Id,
					Text = x.Text
				})
				.ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3226")]
		public void SelectAssociationAsEnumerableProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable<Item>();
			using var t2 = db.CreateLocalTable<ItemValue>();

			t1
				.Select(x => new
				{
					Id = x.Id,
					Text = x.Text,
					Summary = x.Values.Select(y => new { Total = y.Value }).AsEnumerable()
				})
				.ToList();
		}

		[ThrowsRequiresCorrelatedSubquery]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3226")]
		public void OrderByAssociationSumWithAsEnumerableProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable<Item>();
			using var t2 = db.CreateLocalTable<ItemValue>();

			t1
				.OrderBy(x => x.Values.Sum(y => y.Value))
				.Select(x => new
				{
					Id = x.Id,
					Text = x.Text,
					Summary = x.Values.Select(y => new { Total = y.Value }).AsEnumerable()
				})
				.ToList();
		}

		[ThrowsRequiresCorrelatedSubquery]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3226")]
		public void OrderByNullableAssociationSumWithAsEnumerableProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable<Item>();
			using var t2 = db.CreateLocalTable<ItemValue>();

			t1
				.OrderBy(x => x.Values.Sum(y => (decimal?)y.Value) ?? 0m)
				.Select(x => new
				{
					Id = x.Id,
					Text = x.Text,
					Summary = x.Values.Select(y => new { Total = y.Value }).AsEnumerable()
				})
				.ToList();
		}

		abstract class EntityBase
		{
			[PrimaryKey] public int Id { get; set; }
			[Column] public int? FK { get; set; }
		}

		[Table]
		class EntityA : EntityBase
		{
			[Association(ThisKey = nameof(FK), OtherKey = nameof(Id), CanBeNull = false)]
			public EntityB ObjectB { get; private set; } = null!;

			[Association(ThisKey = nameof(FK), OtherKey = nameof(Id), CanBeNull = true)]
			public EntityB? ObjectBOptional { get; private set; } = null!;

			[Association(ThisKey = nameof(FK), OtherKey = nameof(Id), CanBeNull = false)]
			public EntityB ObjectBRO => throw new NotImplementedException();

			public static EntityA[] Data =
			[
				new () { Id = 10, FK = 20 },
				new () { Id = 11, FK = 21 },
				new () { Id = 12, FK = 22 },
				new () { Id = 13, FK = 20 },
				new () { Id = 14, FK = null },
				new () { Id = 15, FK = null },
				new () { Id = 16, FK = 25 },
				new () { Id = 17, FK = 26 },
				new () { Id = 18, FK = 29 },
			];
		}

		[Table]
		class EntityB : EntityBase
		{
			[Association(ThisKey = nameof(FK), OtherKey = nameof(Id), CanBeNull = true)]
			public EntityC? ObjectC { get; private set; }

			[Association(ThisKey = nameof(FK), OtherKey = nameof(Id), CanBeNull = false)]
			public EntityC ObjectCRequired { get; private set; } = null!;

			[Association(ThisKey = nameof(Id), OtherKey = nameof(FK), CanBeNull = true)]
			public EntityD[]? ObjectsD { get; private set; }

			public static EntityB[] Data =
			[
				new () { Id = 20, FK = 30 },
				new () { Id = 21, FK = 31 },
				new () { Id = 22, FK = 30 },
				new () { Id = 23, FK = 31 },
				new () { Id = 24, FK = 31 },
				new () { Id = 25, FK = null },
				new () { Id = 26, FK = null },
				new () { Id = 27, FK = null },
				new () { Id = 28, FK = 39 },
			];
		}

		[Table]
		class EntityC : EntityBase
		{
			public static EntityC[] Data =
			[
				new () { Id = 30 },
				new () { Id = 31 },
				new () { Id = 32 },
				new () { Id = 33 },
				new () { Id = 34 },
			];
		}

		[Table]
		class EntityD : EntityBase
		{
			public static EntityD[] Data =
			[
				new () { Id = 40, FK = 20 },
				new () { Id = 41, FK = 21 },
				new () { Id = 42, FK = 21 },
				new () { Id = 43, FK = 21 },
				new () { Id = 44, FK = 25 },
				new () { Id = 45, FK = 26 },
				new () { Id = 46, FK = 26 },
				new () { Id = 47, FK = null },
				new () { Id = 48, FK = null },
				new () { Id = 401, FK = 29 },
			];
		}

		[Table]
		class EntityMA : EntityBase
		{
			[Association(ThisKey = nameof(Id), OtherKey = nameof(FK), CanBeNull = false)]
			public EntityMB[] ObjectsB { get; private set; } = null!;

			[Association(ThisKey = nameof(Id), OtherKey = nameof(FK), CanBeNull = true)]
			public EntityMB[] ObjectsBOptional { get; private set; } = null!;

			[Association(ThisKey = nameof(Id), OtherKey = nameof(FK), CanBeNull = false)]
			public EntityMB[] ObjectsBRO => throw new NotImplementedException();

			public static EntityMA[] Data =
			[
				new () { Id = 10 },
				new () { Id = 11 },
				new () { Id = 12 },
				new () { Id = 13 },
			];
		}

		[Table]
		class EntityMB : EntityBase
		{
			[Column] public int? FKD { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(FK), CanBeNull = true)]
			public EntityMC[] ObjectsC { get; private set; } = null!;

			[Association(ThisKey = nameof(FKD), OtherKey = nameof(Id), CanBeNull = true)]
			public EntityMD? ObjectD { get; private set; }

			public static EntityMB[] Data =
			[
				new () { Id = 20, FK = 10, FKD = 40 },
				new () { Id = 21, FK = 11, FKD = null },
				new () { Id = 22, FK = 11, FKD = 40 },
				new () { Id = 23, FK = 19, FKD = 49 },
				new () { Id = 24, FK = 19, FKD = null },
				new () { Id = 25, FK = null, FKD = 49 },
				new () { Id = 26, FK = null, FKD = 40 },
				new () { Id = 27, FK = 19, FKD = 41 },
				new () { Id = 28, FK = 10, FKD = null },
			];
		}

		[Table]
		class EntityMC : EntityBase
		{
			public static EntityMC[] Data =
			[
				new () { Id = 30, FK = 20 },
				new () { Id = 31, FK = 24 },
				new () { Id = 32, FK = 21 },
				new () { Id = 33, FK = 21 },
				new () { Id = 34, FK = 23 },
				new () { Id = 35, FK = null },
				new () { Id = 36, FK = null },
				new () { Id = 37, FK = 29 },
			];
		}

		[Table]
		class EntityMD : EntityBase
		{
			public static EntityMD[] Data =
			[
				new () { Id = 40 },
				new () { Id = 41 },
				new () { Id = 42 },
			];
		}

		[Test]
		public void TestReadOnlyAssociationSingle([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var ta = db.CreateLocalTable(EntityA.Data);
			using var tb = db.CreateLocalTable(EntityB.Data);
			using var tc = db.CreateLocalTable(EntityC.Data);
			using var td = db.CreateLocalTable(EntityD.Data);

			var query = db.GetTable<EntityA>().LoadWith(e => e.ObjectBRO.ObjectC).LoadWith(e => e.ObjectBRO.ObjectsD);

			Assert.That(() => query.ToList(), Throws.InvalidOperationException.With.Message.EqualTo("Cannot construct object 'Tests.Linq.EagerLoadingTests+EntityA'. Following members are not assignable: ObjectBRO."));
		}

		[Test]
		public void TestReadOnlyAssociationMany([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var ta = db.CreateLocalTable(EntityMA.Data);
			using var tb = db.CreateLocalTable(EntityMB.Data);
			using var tc = db.CreateLocalTable(EntityMC.Data);
			using var td = db.CreateLocalTable(EntityMD.Data);

			var query = db.GetTable<EntityMA>()
				.LoadWith(e => e.ObjectsBRO).ThenLoad(e => e.ObjectsC)
				.LoadWith(e => e.ObjectsBRO).ThenLoad(e => e.ObjectD);

			Assert.That(() => query.ToList(), Throws.InvalidOperationException.With.Message.EqualTo("Cannot construct object 'Tests.Linq.EagerLoadingTests+EntityMA'. Following members are not assignable: ObjectsBRO."));
		}

		[Test]
		public void TestReadOnlyAssociationSingleNoData([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var ta = db.CreateLocalTable<EntityA>();
			using var tb = db.CreateLocalTable<EntityB>();
			using var tc = db.CreateLocalTable<EntityC>();
			using var td = db.CreateLocalTable<EntityD>();

			var query = db.GetTable<EntityA>().LoadWith(e => e.ObjectBRO.ObjectC).LoadWith(e => e.ObjectBRO.ObjectsD);

			Assert.That(() => query.ToList(), Throws.InvalidOperationException.With.Message.EqualTo("Cannot construct object 'Tests.Linq.EagerLoadingTests+EntityA'. Following members are not assignable: ObjectBRO."));
		}

		[Test]
		public void TestReadOnlyAssociationManyNoData([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var ta = db.CreateLocalTable<EntityMA>();
			using var tb = db.CreateLocalTable<EntityMB>();
			using var tc = db.CreateLocalTable<EntityMC>();
			using var td = db.CreateLocalTable<EntityMD>();

			var query = db.GetTable<EntityMA>()
				.LoadWith(e => e.ObjectsBRO).ThenLoad(e => e.ObjectsC)
				.LoadWith(e => e.ObjectsBRO).ThenLoad(e => e.ObjectD);

			Assert.That(() => query.ToList(), Throws.InvalidOperationException.With.Message.EqualTo("Cannot construct object 'Tests.Linq.EagerLoadingTests+EntityMA'. Following members are not assignable: ObjectsBRO."));
		}

		[Test]
		public void TestCardinalityEagerLoad1([DataSources] string context, [Values(1, 2, 3)] int testCase)
		{
			using var db = GetDataContext(context);
			using var ta = db.CreateLocalTable(EntityA.Data);
			using var tb = db.CreateLocalTable(EntityB.Data);
			using var tc = db.CreateLocalTable(EntityC.Data);
			using var td = db.CreateLocalTable(EntityD.Data);

			var result = testCase == 1
				? db.GetTable<EntityA>().LoadWith(e => e.ObjectB.ObjectC).ToList()
				: testCase == 2
					? db.GetTable<EntityA>().LoadWith(e => e.ObjectB.ObjectsD).ToList()
					: db.GetTable<EntityA>().LoadWith(e => e.ObjectB.ObjectC).LoadWith(e => e.ObjectB.ObjectsD).ToList();

			var expected = new int?[][]
			{
				[10, 20, 30],
				[11, 21, 31],
				[12, 22, 30],
				[13, 20, 30],
				[16, 25, null],
				[17, 26, null],
			};

			var expectedD = new Dictionary<int, HashSet<int>>()
			{
				{ 20, [40] },
				{ 21, [41,42,43] },
				{ 22, [] },
				{ 25, [44] },
				{ 26, [45,46] },
			};

			Assert.That(result, Has.Count.EqualTo(expected.Length));

			foreach (var set in expected)
			{
				var obj = result.SingleOrDefault(o => o.Id == set[0]);
				Assert.That(obj, Is.Not.Null);
				Assert.That(obj.ObjectB.Id, Is.EqualTo(set[1]));

				if (testCase is 1 or 3)
				{
					if (set[2] is null)
					{
						Assert.That(obj.ObjectB.ObjectC, Is.Null);
					}
					else
					{
						Assert.That(obj.ObjectB.ObjectC, Is.Not.Null);
						Assert.That(obj.ObjectB.ObjectC.Id, Is.EqualTo(set[2]));
					}
				}
				else
				{
					Assert.That(obj.ObjectB.ObjectC, Is.Null);
				}

				if (testCase is 2 or 3)
				{
					Assert.That(obj.ObjectB.ObjectsD, Is.Not.Null);

					var ids = expectedD[obj.ObjectB.Id];
					Assert.That(obj.ObjectB.ObjectsD, Has.Length.EqualTo(ids.Count));
					foreach (var id in ids)
					{
						var recordD = obj.ObjectB.ObjectsD.SingleOrDefault(r => r.Id == id);
						Assert.That(recordD, Is.Not.Null);
					}

				}
				else
				{
					Assert.That(obj.ObjectB.ObjectsD, Is.Null);
				}
			}
		}

		[Test]
		public void TestCardinalityProjected1([DataSources] string context, [Values(1, 2, 3)] int testCase)
		{
			using var db = GetDataContext(context);
			using var ta = db.CreateLocalTable(EntityA.Data);
			using var tb = db.CreateLocalTable(EntityB.Data);
			using var tc = db.CreateLocalTable(EntityC.Data);
			using var td = db.CreateLocalTable(EntityD.Data);

			var result = testCase == 1
				? db.GetTable<EntityA>().Select(e => new { e.Id, ObjectB = new { e.ObjectB.Id, e.ObjectB.ObjectC, ObjectsD = (EntityD[]?)null } }).ToList()
				: testCase == 2
					? db.GetTable<EntityA>().Select(e => new { e.Id, ObjectB = new { e.ObjectB.Id, ObjectC = (EntityC?)null, e.ObjectB.ObjectsD } }).ToList()
					: db.GetTable<EntityA>().Select(e => new { e.Id, ObjectB = new { e.ObjectB.Id, e.ObjectB.ObjectC, e.ObjectB.ObjectsD } }).ToList();

			var expected = new int?[][]
			{
				[10, 20, 30],
				[11, 21, 31],
				[12, 22, 30],
				[13, 20, 30],
				[16, 25, null],
				[17, 26, null],
			};

			var expectedD = new Dictionary<int, HashSet<int>>()
			{
				{ 20, [40] },
				{ 21, [41,42,43] },
				{ 22, [] },
				{ 25, [44] },
				{ 26, [45,46] },
			};

			Assert.That(result, Has.Count.EqualTo(expected.Length));

			foreach (var set in expected)
			{
				var obj = result.SingleOrDefault(o => o.Id == set[0]);
				Assert.That(obj, Is.Not.Null);
				Assert.That(obj.ObjectB.Id, Is.EqualTo(set[1]));

				if (testCase is 1 or 3)
				{
					if (set[2] is null)
					{
						Assert.That(obj.ObjectB.ObjectC, Is.Null);
					}
					else
					{
						Assert.That(obj.ObjectB.ObjectC, Is.Not.Null);
						Assert.That(obj.ObjectB.ObjectC.Id, Is.EqualTo(set[2]));
					}
				}
				else
				{
					Assert.That(obj.ObjectB.ObjectC, Is.Null);
				}

				if (testCase is 2 or 3)
				{
					Assert.That(obj.ObjectB.ObjectsD, Is.Not.Null);

					var ids = expectedD[obj.ObjectB.Id];
					Assert.That(obj.ObjectB.ObjectsD, Has.Length.EqualTo(ids.Count));
					foreach (var id in ids)
					{
						var recordD = obj.ObjectB.ObjectsD.SingleOrDefault(r => r.Id == id);
						Assert.That(recordD, Is.Not.Null);
					}
				}
				else
				{
					Assert.That(obj.ObjectB.ObjectsD, Is.Null);
				}
			}
		}

		[Test]
		public void TestCardinalityEagerLoad2([DataSources] string context, [Values(1, 2, 3)] int testCase)
		{
			using var db = GetDataContext(context);
			using var ta = db.CreateLocalTable(EntityMA.Data);
			using var tb = db.CreateLocalTable(EntityMB.Data);
			using var tc = db.CreateLocalTable(EntityMC.Data);
			using var td = db.CreateLocalTable(EntityMD.Data);

			var result = testCase == 1
				? db.GetTable<EntityMA>().LoadWith(e => e.ObjectsB).ThenLoad(e => e.ObjectsC).ToList()
				: testCase == 2
					? db.GetTable<EntityMA>().LoadWith(e => e.ObjectsB).ThenLoad(e => e.ObjectD).ToList()
					: db.GetTable<EntityMA>().LoadWith(e => e.ObjectsB).ThenLoad(e => e.ObjectsC).LoadWith(e => e.ObjectsB).ThenLoad(e => e.ObjectD).ToList();

			var expected = new Dictionary<int, Dictionary<int, (int? IdD, HashSet<int> IdsC)>>()
			{
				{ 10, new Dictionary<int, (int?, HashSet<int>)>()
					{
						{ 20, (40, [ 30 ]) },
						{ 28, (null, []) }
					}
				},
				{ 11, new Dictionary<int, (int?, HashSet<int>)>()
					{
						{ 21, (null, [ 32, 33 ]) },
						{ 22, (40, []) }
					}
				},
				{ 12, [] },
				{ 13, [] }
			};

			Assert.That(result, Has.Count.EqualTo(expected.Count));

			foreach (var kvp in expected)
			{
				var obj = result.SingleOrDefault(o => o.Id == kvp.Key);
				Assert.That(obj, Is.Not.Null);
				Assert.That(obj.ObjectsB, Has.Length.EqualTo(kvp.Value.Count));

				foreach (var kvp2 in kvp.Value)
				{
					var objB = obj.ObjectsB.SingleOrDefault(o => o.Id == kvp2.Key);
					Assert.That(objB, Is.Not.Null);

					if (testCase is 1 or 3)
					{
						Assert.That(objB.ObjectsC, Has.Length.EqualTo(kvp2.Value.IdsC.Count));

						foreach (var id in kvp2.Value.IdsC)
						{
							var objC = objB.ObjectsC.SingleOrDefault(o => o.Id == id);
							Assert.That(objC, Is.Not.Null);
						}
					}
					else
					{
						Assert.That(objB.ObjectsC, Is.Null);
					}

					if (testCase is 2 or 3 && kvp2.Value.IdD != null)
					{
						Assert.That(objB.ObjectD, Is.Not.Null);
						Assert.That(objB.ObjectD.Id, Is.EqualTo(kvp2.Value.IdD));
					}
					else
					{
						Assert.That(objB.ObjectD, Is.Null);
					}
				}
			}
		}

		[Test]
		public void TestCardinalityProjected2([DataSources] string context, [Values(1, 2, 3)] int testCase)
		{
			using var db = GetDataContext(context);
			using var ta = db.CreateLocalTable(EntityMA.Data);
			using var tb = db.CreateLocalTable(EntityMB.Data);
			using var tc = db.CreateLocalTable(EntityMC.Data);
			using var td = db.CreateLocalTable(EntityMD.Data);

			var result = testCase switch
			{
				1 => db.GetTable<EntityMA>().Select(e => new { e.Id, ObjectsB = e.ObjectsB.Select(e => new { e.Id, e.ObjectsC, ObjectD = (EntityMD?)null }).ToArray() }).ToList(),
				2 => db.GetTable<EntityMA>().Select(e => new { e.Id, ObjectsB = e.ObjectsB.Select(e => new { e.Id, ObjectsC            = (EntityMC[])null!, e.ObjectD }).ToArray() }).ToList(),
				_ => db.GetTable<EntityMA>().Select(e => new { e.Id, ObjectsB = e.ObjectsB.Select(e => new { e.Id, e.ObjectsC, e.ObjectD }).ToArray() }).ToList()
			};

			var expected = new Dictionary<int, Dictionary<int, (int? IdD, HashSet<int> IdsC)>>()
			{
				{ 10, new Dictionary<int, (int?, HashSet<int>)>()
					{
						{ 20, (40, [ 30 ]) },
						{ 28, (null, []) }
					}
				},
				{ 11, new Dictionary<int, (int?, HashSet<int>)>()
					{
						{ 21, (null, [ 32, 33 ]) },
						{ 22, (40, []) }
					}
				},
				{ 12, [] },
				{ 13, [] }
			};

			Assert.That(result, Has.Count.EqualTo(expected.Count));

			foreach (var kvp in expected)
			{
				var obj = result.SingleOrDefault(o => o.Id == kvp.Key);
				Assert.That(obj, Is.Not.Null);
				Assert.That(obj.ObjectsB, Has.Length.EqualTo(kvp.Value.Count));

				foreach (var kvp2 in kvp.Value)
				{
					var objB = obj.ObjectsB.SingleOrDefault(o => o.Id == kvp2.Key);
					Assert.That(objB, Is.Not.Null);

					if (testCase is 1 or 3)
					{
						Assert.That(objB.ObjectsC, Has.Length.EqualTo(kvp2.Value.IdsC.Count));

						foreach (var id in kvp2.Value.IdsC)
						{
							var objC = objB.ObjectsC.SingleOrDefault(o => o.Id == id);
							Assert.That(objC, Is.Not.Null);
						}
					}
					else
					{
						Assert.That(objB.ObjectsC, Is.Null);
					}

					if (testCase is 2 or 3 && kvp2.Value.IdD != null)
					{
						Assert.That(objB.ObjectD, Is.Not.Null);
						Assert.That(objB.ObjectD.Id, Is.EqualTo(kvp2.Value.IdD));
					}
					else
					{
						Assert.That(objB.ObjectD, Is.Null);
					}
				}
			}
		}

		[Test]
		public void TestCardinalityEagerLoadOptional1([DataSources] string context, [Values(1, 2, 3)] int testCase)
		{
			using var db = GetDataContext(context);
			using var ta = db.CreateLocalTable(EntityA.Data);
			using var tb = db.CreateLocalTable(EntityB.Data);
			using var tc = db.CreateLocalTable(EntityC.Data);
			using var td = db.CreateLocalTable(EntityD.Data);

			var result = testCase == 1
				? db.GetTable<EntityA>().LoadWith(e => e.ObjectBOptional!.ObjectC).ToList()
				: testCase == 2
					? db.GetTable<EntityA>().LoadWith(e => e.ObjectBOptional!.ObjectsD).ToList()
					: db.GetTable<EntityA>().LoadWith(e => e.ObjectBOptional!.ObjectC).LoadWith(e => e.ObjectBOptional!.ObjectsD).ToList();

			var expected = new int?[][]
			{
				[10, 20, 30],
				[11, 21, 31],
				[12, 22, 30],
				[13, 20, 30],
				[14, null, null],
				[15, null, null],
				[16, 25, null],
				[17, 26, null],
				[18, null, null],
			};

			var expectedD = new Dictionary<int, HashSet<int>>()
			{
				{ 20, [40] },
				{ 21, [41,42,43] },
				{ 22, [] },
				{ 25, [44] },
				{ 26, [45,46] },
			};

			Assert.That(result, Has.Count.EqualTo(expected.Length));

			foreach (var set in expected)
			{
				var obj = result.SingleOrDefault(o => o.Id == set[0]);
				Assert.That(obj, Is.Not.Null);
				if (set[1] is null)
				{
					Assert.That(obj.ObjectBOptional, Is.Null);
				}
				else
				{
					Assert.That(obj.ObjectBOptional, Is.Not.Null);
					Assert.That(obj.ObjectBOptional.Id, Is.EqualTo(set[1]));

					if (testCase is 1 or 3)
					{
						if (set[2] is null)
						{
							Assert.That(obj.ObjectBOptional.ObjectC, Is.Null);
						}
						else
						{
							Assert.That(obj.ObjectBOptional.ObjectC, Is.Not.Null);
							Assert.That(obj.ObjectBOptional.ObjectC.Id, Is.EqualTo(set[2]));
						}
					}
					else
					{
						Assert.That(obj.ObjectBOptional.ObjectC, Is.Null);
					}

					if (testCase is 2 or 3)
					{
						Assert.That(obj.ObjectBOptional.ObjectsD, Is.Not.Null);

						var ids = expectedD[obj.ObjectBOptional.Id];
						Assert.That(obj.ObjectBOptional.ObjectsD, Has.Length.EqualTo(ids.Count));
						foreach (var id in ids)
						{
							var recordD = obj.ObjectBOptional.ObjectsD.SingleOrDefault(r => r.Id == id);
							Assert.That(recordD, Is.Not.Null);
						}
					}
					else
					{
						Assert.That(obj.ObjectBOptional.ObjectsD, Is.Null);
					}
				}
			}
		}

		[Test]
		public void TestCardinalityProjectedOptional1([DataSources] string context, [Values(1, 2, 3)] int testCase)
		{
			using var db = GetDataContext(context);
			using var ta = db.CreateLocalTable(EntityA.Data);
			using var tb = db.CreateLocalTable(EntityB.Data);
			using var tc = db.CreateLocalTable(EntityC.Data);
			using var td = db.CreateLocalTable(EntityD.Data);

			var query = testCase switch
			{
				1 => db.GetTable<EntityA>().Select(e => new { e.Id, ObjectBOptional = e.ObjectBOptional == null ? null : new { e.ObjectBOptional.Id, e.ObjectBOptional.ObjectC, ObjectsD = (EntityD[]?)null } }),
				2 => db.GetTable<EntityA>().Select(e => new { e.Id, ObjectBOptional = e.ObjectBOptional == null ? null : new { e.ObjectBOptional.Id, ObjectC = (EntityC?)null, e.ObjectBOptional.ObjectsD } }),
				_ => db.GetTable<EntityA>().Select(e => new { e.Id, ObjectBOptional = e.ObjectBOptional == null ? null : new { e.ObjectBOptional.Id, e.ObjectBOptional.ObjectC, e.ObjectBOptional.ObjectsD } })
			};

			var result = query.ToList();

			var expected = new int?[][]
			{
				[10, 20, 30],
				[11, 21, 31],
				[12, 22, 30],
				[13, 20, 30],
				[14, null, null],
				[15, null, null],
				[16, 25, null],
				[17, 26, null],
				[18, null, null],
			};

			var expectedD = new Dictionary<int, HashSet<int>>()
			{
				{ 20, [40] },
				{ 21, [41,42,43] },
				{ 22, [] },
				{ 25, [44] },
				{ 26, [45,46] },
			};

			Assert.That(result, Has.Count.EqualTo(expected.Length));

			foreach (var set in expected)
			{
				var obj = result.SingleOrDefault(o => o.Id == set[0]);
				Assert.That(obj, Is.Not.Null);
				if (set[1] is null)
				{
					Assert.That(obj.ObjectBOptional, Is.Null);
				}
				else
				{
					Assert.That(obj.ObjectBOptional, Is.Not.Null);
					Assert.That(obj.ObjectBOptional.Id, Is.EqualTo(set[1]));

					if (testCase is 1 or 3)
					{
						if (set[2] is null)
						{
							Assert.That(obj.ObjectBOptional.ObjectC, Is.Null);
						}
						else
						{
							Assert.That(obj.ObjectBOptional.ObjectC, Is.Not.Null);
							Assert.That(obj.ObjectBOptional.ObjectC.Id, Is.EqualTo(set[2]));
						}
					}
					else
					{
						Assert.That(obj.ObjectBOptional.ObjectC, Is.Null);
					}

					if (testCase is 2 or 3)
					{
						Assert.That(obj.ObjectBOptional.ObjectsD, Is.Not.Null);

						var ids = expectedD[obj.ObjectBOptional.Id];
						Assert.That(obj.ObjectBOptional.ObjectsD, Has.Length.EqualTo(ids.Count));
						foreach (var id in ids)
						{
							var recordD = obj.ObjectBOptional.ObjectsD.SingleOrDefault(r => r.Id == id);
							Assert.That(recordD, Is.Not.Null);
						}
					}
					else
					{
						Assert.That(obj.ObjectBOptional.ObjectsD, Is.Null);
					}
				}
			}
		}

		[Test]
		public void TestCardinalityEagerLoadOptional2([DataSources] string context, [Values(1, 2, 3)] int testCase)
		{
			using var db = GetDataContext(context);
			using var ta = db.CreateLocalTable(EntityMA.Data);
			using var tb = db.CreateLocalTable(EntityMB.Data);
			using var tc = db.CreateLocalTable(EntityMC.Data);
			using var td = db.CreateLocalTable(EntityMD.Data);

			var result = testCase == 1
				? db.GetTable<EntityMA>().LoadWith(e => e.ObjectsBOptional).ThenLoad(e => e.ObjectsC).ToList()
				: testCase == 2
					? db.GetTable<EntityMA>().LoadWith(e => e.ObjectsBOptional).ThenLoad(e => e.ObjectD).ToList()
					: db.GetTable<EntityMA>().LoadWith(e => e.ObjectsBOptional).ThenLoad(e => e.ObjectsC).LoadWith(e => e.ObjectsBOptional).ThenLoad(e => e.ObjectD).ToList();

			var expected = new Dictionary<int, Dictionary<int, (int? IdD, HashSet<int> IdsC)>>()
			{
				{ 10, new Dictionary<int, (int?, HashSet<int>)>()
					{
						{ 20, (40, [ 30 ]) },
						{ 28, (null, []) }
					}
				},
				{ 11, new Dictionary<int, (int?, HashSet<int>)>()
					{
						{ 21, (null, [ 32, 33 ]) },
						{ 22, (40, []) }
					}
				},
				{ 12, [] },
				{ 13, [] }
			};

			Assert.That(result, Has.Count.EqualTo(expected.Count));

			foreach (var kvp in expected)
			{
				var obj = result.SingleOrDefault(o => o.Id == kvp.Key);
				Assert.That(obj, Is.Not.Null);
				Assert.That(obj.ObjectsBOptional, Has.Length.EqualTo(kvp.Value.Count));

				foreach (var kvp2 in kvp.Value)
				{
					var objB = obj.ObjectsBOptional.SingleOrDefault(o => o.Id == kvp2.Key);
					Assert.That(objB, Is.Not.Null);

					if (testCase is 1 or 3)
					{
						Assert.That(objB.ObjectsC, Has.Length.EqualTo(kvp2.Value.IdsC.Count));

						foreach (var id in kvp2.Value.IdsC)
						{
							var objC = objB.ObjectsC.SingleOrDefault(o => o.Id == id);
							Assert.That(objC, Is.Not.Null);
						}
					}
					else
					{
						Assert.That(objB.ObjectsC, Is.Null);
					}

					if (testCase is 2 or 3 && kvp2.Value.IdD != null)
					{
						Assert.That(objB.ObjectD, Is.Not.Null);
						Assert.That(objB.ObjectD.Id, Is.EqualTo(kvp2.Value.IdD));
					}
					else
					{
						Assert.That(objB.ObjectD, Is.Null);
					}
				}
			}
		}

		[Test]
		public void TestCardinalityProjectedOptional2([DataSources] string context, [Values(1, 2, 3)] int testCase)
		{
			using var db = GetDataContext(context);
			using var ta = db.CreateLocalTable(EntityMA.Data);
			using var tb = db.CreateLocalTable(EntityMB.Data);
			using var tc = db.CreateLocalTable(EntityMC.Data);
			using var td = db.CreateLocalTable(EntityMD.Data);

			var result = testCase == 1
				? db.GetTable<EntityMA>().Select(e => new { e.Id, ObjectsBOptional = e.ObjectsBOptional.Select(e => new { e.Id, e.ObjectsC, ObjectD = (EntityMD?)null }).ToArray() }).ToList()
				: testCase == 2
					? db.GetTable<EntityMA>().Select(e => new { e.Id, ObjectsBOptional = e.ObjectsBOptional.Select(e => new { e.Id, ObjectsC = (EntityMC[])null!, e.ObjectD }).ToArray() }).ToList()
					: db.GetTable<EntityMA>().Select(e => new { e.Id, ObjectsBOptional = e.ObjectsBOptional.Select(e => new { e.Id, e.ObjectsC, e.ObjectD }).ToArray() }).ToList();

			var expected = new Dictionary<int, Dictionary<int, (int? IdD, HashSet<int> IdsC)>>()
			{
				{ 10, new Dictionary<int, (int?, HashSet<int>)>()
					{
						{ 20, (40, [ 30 ]) },
						{ 28, (null, []) }
					}
				},
				{ 11, new Dictionary<int, (int?, HashSet<int>)>()
					{
						{ 21, (null, [ 32, 33 ]) },
						{ 22, (40, []) }
					}
				},
				{ 12, [] },
				{ 13, [] }
			};

			Assert.That(result, Has.Count.EqualTo(expected.Count));

			foreach (var kvp in expected)
			{
				var obj = result.SingleOrDefault(o => o.Id == kvp.Key);
				Assert.That(obj, Is.Not.Null);
				Assert.That(obj.ObjectsBOptional, Has.Length.EqualTo(kvp.Value.Count));

				foreach (var kvp2 in kvp.Value)
				{
					var objB = obj.ObjectsBOptional.SingleOrDefault(o => o.Id == kvp2.Key);
					Assert.That(objB, Is.Not.Null);

					if (testCase is 1 or 3)
					{
						Assert.That(objB.ObjectsC, Has.Length.EqualTo(kvp2.Value.IdsC.Count));

						foreach (var id in kvp2.Value.IdsC)
						{
							var objC = objB.ObjectsC.SingleOrDefault(o => o.Id == id);
							Assert.That(objC, Is.Not.Null);
						}
					}
					else
					{
						Assert.That(objB.ObjectsC, Is.Null);
					}

					if (testCase is 2 or 3 && kvp2.Value.IdD != null)
					{
						Assert.That(objB.ObjectD, Is.Not.Null);
						Assert.That(objB.ObjectD.Id, Is.EqualTo(kvp2.Value.IdD));
					}
					else
					{
						Assert.That(objB.ObjectD, Is.Null);
					}
				}
			}
		}

		[Test]
		public void TestCardinalityEagerLoadOptional3([DataSources] string context, [Values(1, 2, 3)] int testCase)
		{
			using var db = GetDataContext(context);
			using var ta = db.CreateLocalTable(EntityA.Data);
			using var tb = db.CreateLocalTable(EntityB.Data);
			using var tc = db.CreateLocalTable(EntityC.Data);
			using var td = db.CreateLocalTable(EntityD.Data);

			var query = testCase switch
			{
				1 => db.GetTable<EntityA>().LoadWith(e => e.ObjectBOptional!.ObjectCRequired).AsQueryable(),
				2 => db.GetTable<EntityA>().LoadWith(e => e.ObjectBOptional!.ObjectsD),
				_ => db.GetTable<EntityA>().LoadWith(e => e.ObjectBOptional!.ObjectCRequired).LoadWith(e => e.ObjectBOptional!.ObjectsD)
			};

			var result = query.ToList();

			var expected = new int?[][]
			{
				[10, 20, 30],
				[11, 21, 31],
				[12, 22, 30],
				[13, 20, 30],
				[14, null, null],
				[15, null, null],
				[16, 25, null],
				[17, 26, null],
				[18, null, null],
			};

			var expectedD = new Dictionary<int, HashSet<int>>()
			{
				{ 20, [40] },
				{ 21, [41,42,43] },
				{ 22, [] },
				{ 25, [44] },
				{ 26, [45,46] },
			};

			Assert.That(result, Has.Count.EqualTo(expected.Length));

			for (var index = 0; index < expected.Length; index++)
			{
				var set = expected[index];
				var obj = result.SingleOrDefault(o => o.Id == set[0]);
				Assert.That(obj, Is.Not.Null);
				if (set[1] is null)
				{
					Assert.That(obj.ObjectBOptional, Is.Null);
				}
				else
				{
					Assert.That(obj.ObjectBOptional, Is.Not.Null);
					Assert.That(obj.ObjectBOptional.Id, Is.EqualTo(set[1]));

					if (testCase is 1 or 3)
					{
						if (set[2] is null)
						{
							Assert.That(obj.ObjectBOptional.ObjectCRequired, Is.Null);
						}
						else
						{
							Assert.That(obj.ObjectBOptional.ObjectCRequired, Is.Not.Null);
							Assert.That(obj.ObjectBOptional.ObjectCRequired.Id, Is.EqualTo(set[2]));
						}
					}
					else
					{
						Assert.That(obj.ObjectBOptional.ObjectCRequired, Is.Null);
					}

					if (testCase is 2 or 3)
					{
						Assert.That(obj.ObjectBOptional.ObjectsD, Is.Not.Null);

						var ids = expectedD[obj.ObjectBOptional.Id];
						Assert.That(obj.ObjectBOptional.ObjectsD, Has.Length.EqualTo(ids.Count));
						foreach (var id in ids)
						{
							var recordD = obj.ObjectBOptional.ObjectsD.SingleOrDefault(r => r.Id == id);
							Assert.That(recordD, Is.Not.Null);
						}
					}
					else
					{
						Assert.That(obj.ObjectBOptional.ObjectsD, Is.Null);
					}
				}
			}
		}

		[Test]
		public void TestCardinalityProjectedOptional3([DataSources] string context, [Values(1, 2, 3)] int testCase)
		{
			using var db = GetDataContext(context);
			using var ta = db.CreateLocalTable(EntityA.Data);
			using var tb = db.CreateLocalTable(EntityB.Data);
			using var tc = db.CreateLocalTable(EntityC.Data);
			using var td = db.CreateLocalTable(EntityD.Data);

			var query = testCase switch
			{
				1 => db.GetTable<EntityA>().Select(e => new { e.Id, ObjectBOptional = e.ObjectBOptional == null ? null : new { e.ObjectBOptional.Id, e.ObjectBOptional.ObjectCRequired, ObjectsD = (EntityD[]?)null } }),
				2 => db.GetTable<EntityA>().Select(e => new { e.Id, ObjectBOptional = e.ObjectBOptional == null ? null : new { e.ObjectBOptional.Id, ObjectCRequired                             = (EntityC)null!, e.ObjectBOptional.ObjectsD } }),
				_ => db.GetTable<EntityA>().Select(e => new { e.Id, ObjectBOptional = e.ObjectBOptional == null ? null : new { e.ObjectBOptional.Id, e.ObjectBOptional.ObjectCRequired, e.ObjectBOptional.ObjectsD } })
			};

			var result = query.ToList();

			var expected = new int?[][]
			{
				[10, 20, 30],
				[11, 21, 31],
				[12, 22, 30],
				[13, 20, 30],
				[14, null, null],
				[15, null, null],
				[16, 25, null],
				[17, 26, null],
				[18, null, null],
			};

			var expectedD = new Dictionary<int, HashSet<int>>()
			{
				{ 20, [40] },
				{ 21, [41,42,43] },
				{ 22, [] },
				{ 25, [44] },
				{ 26, [45,46] },
			};

			Assert.That(result, Has.Count.EqualTo(expected.Length));

			foreach (var set in expected)
			{
				var obj = result.SingleOrDefault(o => o.Id == set[0]);
				Assert.That(obj, Is.Not.Null);
				if (set[1] is null)
				{
					Assert.That(obj.ObjectBOptional, Is.Null);
				}
				else
				{
					Assert.That(obj.ObjectBOptional, Is.Not.Null);
					Assert.That(obj.ObjectBOptional.Id, Is.EqualTo(set[1]));

					if (testCase is 1 or 3)
					{
						if (set[2] is null)
						{
							Assert.That(obj.ObjectBOptional.ObjectCRequired, Is.Null);
						}
						else
						{
							Assert.That(obj.ObjectBOptional.ObjectCRequired, Is.Not.Null);
							Assert.That(obj.ObjectBOptional.ObjectCRequired.Id, Is.EqualTo(set[2]));
						}
					}
					else
					{
						Assert.That(obj.ObjectBOptional.ObjectCRequired, Is.Null);
					}

					if (testCase is 2 or 3)
					{
						Assert.That(obj.ObjectBOptional.ObjectsD, Is.Not.Null);

						var ids = expectedD[obj.ObjectBOptional.Id];
						Assert.That(obj.ObjectBOptional.ObjectsD, Has.Length.EqualTo(ids.Count));
						foreach (var id in ids)
						{
							var recordD = obj.ObjectBOptional.ObjectsD.SingleOrDefault(r => r.Id == id);
							Assert.That(recordD, Is.Not.Null);
						}
					}
					else
					{
						Assert.That(obj.ObjectBOptional.ObjectsD, Is.Null);
					}
				}
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4497")]
		public void LeftJoinRightKeyFilterKeepsNullCheck([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			db.Person
				.LeftJoin(
					db.Patient,
					(join, p) => join.ID == p.PersonID,
					(join, p) => new { join, p })
				.Where(i => i.p.PersonID != 0)
				.ToList();

			Assert.That(db.LastQuery, Does.Contain("LEFT JOIN"));
			Assert.That(db.LastQuery, Does.Contain("IS NULL"));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4497")]
		public void LoadWithAssociationFilterKeepsNullCheck([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			db.Person
				.LoadWith(p => p.Patient)
				.Where(i => i.Patient!.PersonID != 0)
				.ToList();

			Assert.That(db.LastQuery, Does.Contain("LEFT JOIN"));
			Assert.That(db.LastQuery, Does.Contain("IS NULL"));
		}

		// As ComplexTests.LoadWithNestedAssociationThroughComplexColumn: the fragment starts after the per-run TableContext id.
		[ActiveIssue(4585, ErrorTypeName = "LinqToDB.LinqToDBException",
			ErrorMessage = "FluentInheritanceDerived).Nested' is not an association.",
			Details = "Issue number taken from the test's own Description, which the bare attribute did not carry. The fluently-mapped nested association is not recognised as one.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4585")]
		public void FluentInheritanceWithNestedAssociation([DataSources] string context)
		{
			var fluentMappingBuilder = new FluentMappingBuilder(new MappingSchema());

			fluentMappingBuilder
				.Entity<FluentInheritanceNested>()
				.Property(x => x.Id).IsPrimaryKey()
				.Property(x => x.Code);

			fluentMappingBuilder
				.Entity<FluentInheritanceBase>()
				.Inheritance(x => x.TypeId, HierarchyType.Type1, typeof(FluentInheritanceDerived))
				.Property(t => t.Data).HasColumnName("data")
				.Property(t => t.Id).IsPrimaryKey()
				.Property(t => t.TypeId).IsDiscriminator()
				.Build();

			fluentMappingBuilder.Entity<FluentInheritanceDerived>()
				.Property(x => x.SomeField)
				.Property(x => x.NestedTypeId)
				.Association(x => x.Nested, x => x.NestedTypeId, x => x!.Id);

			using var db = GetDataContext(context, fluentMappingBuilder.MappingSchema);

			using var table = db.CreateLocalTable<FluentInheritanceBase>();
			using var table1 = db.CreateLocalTable<FluentInheritanceNested>();

			var list      = db.GetTable<FluentInheritanceDerived>()
				.LoadWith(x => x.Nested)
				.ToList();
		}

		class FluentInheritanceBase
		{
			public int Id { get; set; }
			public string Data { get; set; } = null!;
			public HierarchyType TypeId { get; set; }
		}

		enum HierarchyType
		{
			Type1 = 0,
			Type2 = 1
		}

		sealed class FluentInheritanceDerived : FluentInheritanceBase
		{
			public string? SomeField { get; set; }
			public int? NestedTypeId { get; set; }
			public FluentInheritanceNested? Nested { get; set; }
		}

		sealed class FluentInheritanceNested
		{
			public int Id { get; set; }
			public string Code { get; set; } = null!;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3140")]
		public void NestedProjectionSingleSelectAndJoin([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);
			using var t1 = db.CreateLocalTable<NestedProjectionParent>();
			using var t2 = db.CreateLocalTable<NestedProjectionChild>();

			var query = from p in t1
						select new NestedProjectionParent()
						{
							Id = p.Id,
							Child = new NestedProjectionChild()
							{
								Id = p.Child!.Id,
								Name = p.Child!.Name,
							}
						};

			query.ToArray();

			var selects = db.LastQuery!.Split(["SELECT"], StringSplitOptions.None).Length - 1;
			var joins = db.LastQuery.Split(["LEFT JOIN"], StringSplitOptions.None).Length - 1;
			using (Assert.EnterMultipleScope())
			{
				Assert.That(selects, Is.EqualTo(1));
				Assert.That(joins, Is.EqualTo(1));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3140")]
		public void LoadWithProjectionSingleSelectAndJoin([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);
			using var t1 = db.CreateLocalTable<NestedProjectionParent>();
			using var t2 = db.CreateLocalTable<NestedProjectionChild>();

			var query = t1
				.LoadWith(
					p => p.Child,
					c => c.Select(x => new NestedProjectionChild() { Id = x.Id, Name = x.Name }));

			query.ToArray();

			var selects = db.LastQuery!.Split(["SELECT"], StringSplitOptions.None).Length - 1;
			var joins = db.LastQuery.Split(["LEFT JOIN"], StringSplitOptions.None).Length - 1;
			using (Assert.EnterMultipleScope())
			{
				Assert.That(selects, Is.EqualTo(1));
				Assert.That(joins, Is.EqualTo(1));
			}
		}

		sealed class NestedProjectionParent
		{
			[PrimaryKey] public int Id { get; set; }
			public int ChildId { get; set; }
			[Association(ThisKey = nameof(ChildId), OtherKey = nameof(NestedProjectionChild.Id))] public NestedProjectionChild? Child { get; set; }
		}

		sealed class NestedProjectionChild
		{
			[PrimaryKey] public int Id { get; set; }
			public string? Name { get; set; }
		}

		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ErrorMessage = ErrorHelper.Error_Skip_in_Subquery)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OrderBy_in_Derived)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4588")]
		public void LoadWithThenLoadSkipTake([DataSources(false)] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable<Order>();
			using var t2 = db.CreateLocalTable<SubOrder>();
			using var t3 = db.CreateLocalTable<SubOrderDetail>();

			db.GetTable<Order>()
				.Where(x => x.Name!.StartsWith("cat"))
				.LoadWith(x => x.SubOrders)
				.ThenLoad(x => x.SubOrderDetails)
				.OrderBy(x => x.Id)
				.Skip(100)
				.Take(10)
				.ToArray();
		}

		sealed class Order
		{
			[PrimaryKey] public int Id { get; set; }
			public string? Name { get; set; }
			[Association(ThisKey = nameof(Id), OtherKey = nameof(SubOrder.OrderId))]
			public List<SubOrder> SubOrders { get; set; } = null!;
		}

		sealed class SubOrder
		{
			[PrimaryKey] public int Id { get; set; }
			public int OrderId { get; set; }
			[Association(ThisKey = nameof(OrderId), OtherKey = nameof(Order.Id))]
			public Order? Order { get; set; }
			[Association(ThisKey = nameof(Id), OtherKey = nameof(SubOrderDetail.SubOrderId))]
			public List<SubOrderDetail> SubOrderDetails { get; set; } = null!;
		}

		sealed class SubOrderDetail
		{
			[PrimaryKey] public int Id { get; set; }
			public int SubOrderId { get; set; }
			[Association(ThisKey = nameof(SubOrderId), OtherKey = nameof(SubOrder.Id))]
			public SubOrder? SubOrder { get; set; }
			public string? Code { get; set; }
			public DateTime Date { get; set; }
			public bool IsActive { get; set; }
		}

		#region Issue : CTE cloning

		class CteTable
		{
			[PrimaryKey]
			public int Id { get; set; }
			public int Value1 { get; set; }
			public int Value2 { get; set; }
			public int Value3 { get; set; }
			public int Value4 { get; set; }
			public int Value5 { get; set; }
		}

		class CteChildTable
		{
			[PrimaryKey]
			public int Id { get; set; }
			public int Value { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(CteTable.Value3))]
			public CteTable[]? MainRecords { get; set; }
		}

		sealed record CteRecord(int Id, int Value1, int Value2, int Value4, int Value5);

		[Test]
		public void CteCloning_Original([RecursiveCteContextSource] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<CteTable>();
			using var tc = db.CreateLocalTable<CteChildTable>();

			var cte = db.GetCte<CteTable>(cte =>
			{
				return (
				from r in tb
				select new CteTable() { Id = r.Id, Value1 = r.Value1, Value2 = r.Value2, Value3 = r.Value3, Value4 = r.Value4, Value5 = r.Value5 }
				).Concat(
					from c in cte
					join r in tb on c.Value2 equals r.Value3
					select new CteTable() { Id = r.Id, Value1 = r.Value1, Value2 = r.Value2, Value3 = r.Value3, Value4 = r.Value4, Value5 = r.Value5 }
					);
			});

			var query = (from r in cte
						 join c in tc on r.Value4 equals c.Id into ds
						 from d in ds.DefaultIfEmpty()
						 select new
						 {
							 r.Id,
							 r.Value1,
							 r.Value2,
							 r.Value3,
							 r.Value4,
							 r.Value5,
							 Children = d.MainRecords!.ToArray()
						 }
						);

			query.ToArray();
		}

		[Test]
		public void CteCloning_Simple([CteContextSource] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<CteTable>();
			using var tc = db.CreateLocalTable<CteChildTable>();

			var cte = (
				from r in tb
				select new CteTable() { Id = r.Id, Value1 = r.Value1, Value2 = r.Value2, Value3 = r.Value3, Value4 = r.Value4, Value5 = r.Value5 }
				).AsCte();

			var query = (from r in cte
						 join c in tc on r.Value4 equals c.Id into ds
						 from d in ds.DefaultIfEmpty()
						 select new
						 {
							 r.Id,
							 r.Value1,
							 r.Value2,
							 r.Value3,
							 r.Value4,
							 r.Value5,
							 Children = d.MainRecords!.ToArray()
						 }
						);

			query.ToArray();
		}

		[Test]
		public void CteCloning_SimpleChain([CteContextSource] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<CteTable>();
			using var tc = db.CreateLocalTable<CteChildTable>();

			var cte1 = (
				from r in tb
				select new CteTable() { Id = r.Id, Value1 = r.Value1, Value2 = r.Value2, Value3 = r.Value3, Value4 = r.Value4, Value5 = r.Value5 }
				).AsCte();

			var cte2 = (
				from r in cte1
				select new CteTable() { Id = r.Id, Value1 = r.Value2, Value2 = r.Value2, Value3 = r.Value5, Value4 = r.Value4, Value5 = r.Value3 }
				).AsCte();

			var cte3 = (
				from r in cte2
				select new CteTable() { Id = r.Value1, Value1 = r.Value3, Value2 = r.Value5, Value3 = r.Value2, Value4 = r.Id, Value5 = r.Value4 }
				).AsCte();

			var query = (from r in cte3
						 join c in tc on r.Value4 equals c.Id into ds
						 from d in ds.DefaultIfEmpty()
						 select new
						 {
							 r.Id,
							 r.Value1,
							 r.Value2,
							 r.Value3,
							 r.Value4,
							 r.Value5,
							 Children = d.MainRecords!.ToArray()
						 }
						);

			query.ToArray();
		}

		[Test]
		public void CteCloning_RecursiveChain([RecursiveCteContextSource(TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<CteTable>();
			using var tc = db.CreateLocalTable<CteChildTable>();

			var cte1 = db.GetCte<CteTable>(cte =>
			{
				return (
				from r in tb
				select new CteTable() { Id = r.Id, Value1 = r.Value1, Value2 = r.Value2, Value3 = r.Value3, Value4 = r.Value4, Value5 = r.Value5 }
				).Concat(
					from c in cte
					join r in tb on c.Value2 equals r.Value3
					select new CteTable() { Id = r.Id, Value1 = r.Value1, Value2 = r.Value1, Value3 = r.Value3, Value4 = r.Value1, Value5 = r.Value5 }
					);
			});

			var cte2 = db.GetCte<CteTable>(cte =>
			{
				return (
				from r in tb
				select new CteTable() { Id = r.Id, Value1 = r.Value1, Value2 = r.Value2, Value3 = r.Value3, Value4 = r.Value4, Value5 = r.Id }
				)
				.Concat(
					from c in cte1
					join r in tb on c.Value2 equals r.Value3
					select new CteTable() { Id = r.Id, Value1 = r.Value1, Value2 = r.Value2, Value3 = r.Value2, Value4 = r.Id, Value5 = r.Value5 }
					)
				.Concat(
					from c in cte
					join r in tb on c.Value2 equals r.Value3
					select new CteTable() { Id = r.Id, Value1 = r.Value1, Value2 = r.Value2, Value3 = r.Id, Value4 = r.Value2, Value5 = r.Value5 }
					)
				;
			});

			var cte3 = db.GetCte<CteTable>(cte =>
			{
				return (
				from r in tb
				select new CteTable() { Id = r.Value4, Value1 = r.Value1, Value2 = r.Value2, Value3 = r.Value3, Value4 = r.Value4, Value5 = r.Value5 }
				)
				.Concat(
					from c in cte2
					join r in tb on c.Value2 equals r.Value3
					select new CteTable() { Id = r.Id, Value1 = r.Value1, Value2 = r.Value2, Value3 = r.Value3, Value4 = r.Id, Value5 = r.Value4 }
					)
				.Concat(
					from c in cte1
					join r in tb on c.Value2 equals r.Value3
					select new CteTable() { Id = r.Id, Value1 = r.Value4, Value2 = r.Id, Value3 = r.Value3, Value4 = r.Value4, Value5 = r.Value5 }
					)
				.Concat(
					from c in cte
					join r in tb on c.Value2 equals r.Value3
					select new CteTable() { Id = r.Id, Value1 = r.Value1, Value2 = r.Value2, Value3 = r.Id, Value4 = r.Value4, Value5 = r.Value5 }
					);
			});

			var query = (from r in cte3
						 join c in tc on r.Value4 equals c.Id into ds
						 from d in ds.DefaultIfEmpty()
						 select new
						 {
							 r.Id,
							 r.Value1,
							 r.Value2,
							 r.Value3,
							 r.Value4,
							 r.Value5,
							 Children = d.MainRecords!.ToArray()
						 }
						);

			query.ToArray();
		}

		#endregion

		[Table]
		public class CircularLoadWithParent
		{
			[Column]
			public int Id { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(CircularLoadWithChild.ParentId))]
			public CircularLoadWithChild[]? Children { get; set; }

			public static readonly CircularLoadWithParent[] Data =
			[
				new CircularLoadWithParent() { Id = 1 }
			];
		}

		[Table]
		public class CircularLoadWithChild
		{
			[Column]
			public int Id { get; set; }

			[Column]
			public int? ParentId { get; set; }

			[Association(ThisKey = nameof(ParentId), OtherKey = nameof(CircularLoadWithParent.Id))]
			public CircularLoadWithParent? Parent { get; set; }

			public static readonly CircularLoadWithChild[] Data =
			[
				new CircularLoadWithChild() { Id = 1, ParentId = 1 },
				new CircularLoadWithChild() { Id = 2, ParentId = 1 },
			];
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4797")]
		public void LoadWithCircularAssociation([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var pt = db.CreateLocalTable(CircularLoadWithParent.Data);
			using var ct = db.CreateLocalTable(CircularLoadWithChild.Data);

			var result = pt
				.LoadWith(
					x => x.Children,
					x => x.LoadWith(y => y.Parent, y => y.LoadWith(z => z.Children)))
				.ToArray();

			Assert.That(result, Has.Length.EqualTo(1));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result[0].Id, Is.EqualTo(1));
				Assert.That(result[0].Children, Is.Not.Null);
			}

			Assert.That(result[0].Children, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result[0].Children.Count(r => r.Id == 1), Is.EqualTo(1));
				Assert.That(result[0].Children.Count(r => r.Id == 2), Is.EqualTo(1));
			}

			Assert.That(result[0].Children![0].Parent, Is.Not.Null);
			Assert.That(result[0].Children![0].Parent!.Children, Is.Not.Null);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result[0].Children![0].Parent!.Children, Has.Length.EqualTo(2));
				Assert.That(result[0].Children![1].Parent, Is.Not.Null);
			}

			Assert.That(result[0].Children![1].Parent!.Children, Is.Not.Null);
			Assert.That(result[0].Children![1].Parent!.Children, Has.Length.EqualTo(2));

			// TODO: right now we create separate objects for same record on different levels
			// if we want to change this behavior - it makes sense to add object equality asserts
		}

		#region LoadWith/ThenLoad on non-linq2db IQueryable source

		sealed class LoadWithPassthroughRoot
		{
			public LoadWithPassthroughChild  Child    { get; set; } = null!;
			public LoadWithPassthroughChild[] Children { get; set; } = null!;
		}

		sealed class LoadWithPassthroughChild
		{
			public LoadWithPassthroughLeaf  Leaf   { get; set; } = null!;
			public LoadWithPassthroughLeaf[] Leaves { get; set; } = null!;
		}

		sealed class LoadWithPassthroughLeaf;

		static readonly LoadWithPassthroughRoot _passthroughRoot = new()
		{
			Child    = new LoadWithPassthroughChild(),
			Children = [new LoadWithPassthroughChild()],
		};

		static readonly IQueryable<LoadWithPassthroughRoot> _passthroughQuery =
			new[] { _passthroughRoot }.AsQueryable();

		// The non-linq2db source is enumerated as-is (the LoadWith/ThenLoad directive is a
		// no-op passthrough), so the original element instance must come through unchanged.
		static void AssertPassthrough(IQueryable<LoadWithPassthroughRoot> query)
		{
			var result = query.ToList();
			Assert.That(result,    Has.Count.EqualTo(1));
			Assert.That(result[0], Is.SameAs(_passthroughRoot));
		}

		// LoadWith overload 1: single selector
		[Test]
		public void LoadWith_NonLinqToDBSource_Single()
		{
			AssertPassthrough(_passthroughQuery.LoadWith(a => a.Child));
		}

		// LoadWith overload 2: collection selector + loadFunc
		[Test]
		public void LoadWith_NonLinqToDBSource_Collection_LoadFunc()
		{
			AssertPassthrough(_passthroughQuery.LoadWith(a => a.Children, q => q));
		}

		// LoadWith overload 3: single selector + loadFunc
		[Test]
		public void LoadWith_NonLinqToDBSource_Single_LoadFunc()
		{
			AssertPassthrough(_passthroughQuery.LoadWith(a => a.Child, q => q));
		}

		// ThenLoad overload 1: from single, single selector
		[Test]
		public void ThenLoad_NonLinqToDBSource_FromSingle_Single()
		{
			AssertPassthrough(_passthroughQuery.LoadWith(a => a.Child).ThenLoad(b => b.Leaf));
		}

		// ThenLoad overload 2: from collection, single selector
		[Test]
		public void ThenLoad_NonLinqToDBSource_FromCollection_Single()
		{
			AssertPassthrough(_passthroughQuery.LoadWith(a => a.Children).ThenLoad(b => b.Leaf));
		}

		// ThenLoad overload 3: from single, collection selector + loadFunc
		[Test]
		public void ThenLoad_NonLinqToDBSource_FromSingle_Collection_LoadFunc()
		{
			AssertPassthrough(_passthroughQuery.LoadWith(a => a.Child).ThenLoad(b => b.Leaves, q => q));
		}

		// ThenLoad overload 4: from single, single selector + loadFunc
		[Test]
		public void ThenLoad_NonLinqToDBSource_FromSingle_Single_LoadFunc()
		{
			AssertPassthrough(_passthroughQuery.LoadWith(a => a.Child).ThenLoad(b => b.Leaf, q => q));
		}

		// ThenLoad overload 5: from collection, single selector + loadFunc
		[Test]
		public void ThenLoad_NonLinqToDBSource_FromCollection_Single_LoadFunc()
		{
			AssertPassthrough(_passthroughQuery.LoadWith(a => a.Children).ThenLoad(b => b.Leaf, q => q));
		}

		// ThenLoad overload 6: from collection, collection selector + loadFunc
		[Test]
		public void ThenLoad_NonLinqToDBSource_FromCollection_Collection_LoadFunc()
		{
			AssertPassthrough(_passthroughQuery.LoadWith(a => a.Children).ThenLoad(b => b.Leaves, q => q));
		}

		// The passthrough wrapper over a non-linq2db source is not an async source —
		// async enumeration must throw a clear LinqToDBException, not silently no-op.
		[Test]
		public void LoadWith_NonLinqToDBSource_AsyncEnumeration_Throws()
		{
			var query = (IAsyncEnumerable<LoadWithPassthroughRoot>)_passthroughQuery.LoadWith(a => a.Child);
			Assert.That(() => query.GetAsyncEnumerator(), Throws.TypeOf<LinqToDBException>());
		}

		#endregion

		#region Heterogeneous combinable eager children (keyed correlated + non-keyed detached) in one query

		[Table]
		internal sealed class MixedMaster
		{
			[Column, PrimaryKey] public int     Id   { get; set; }
			[Column]             public string? Name { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(MixedCorrelatedChild.MasterId))]
			public List<MixedCorrelatedChild> CorrelatedChildren { get; set; } = null!;
		}

		// FK-correlated to MixedMaster: each master sees only its own rows. Under the Default
		// eager-loading strategy this becomes a combinable Harvester<TKey,T> (IStepMaterializer).
		[Table]
		internal sealed class MixedCorrelatedChild
		{
			[Column, PrimaryKey] public int     Id       { get; set; }
			[Column]             public int     MasterId { get; set; }
			[Column]             public string? Name     { get; set; }
		}

		// Not correlated to MixedMaster at all — the eager-loaded expression references no master
		// field, so the same full set attaches to every master. Under the Default strategy this
		// becomes a DetachedHarvester<T>: a non-keyed but combinable child (IStepMaterializer), so its
		// standalone SELECT merges into the same combined command as the keyed correlated child.
		[Table]
		internal sealed class MixedDetachedChild
		{
			[Column, PrimaryKey] public int     Id   { get; set; }
			[Column]             public string? Name { get; set; }
		}

		internal sealed class CombinedCommandCounter : CommandInterceptor
		{
			public int Count { get; set; }

			public override DbCommand CommandInitialized(CommandEventData eventData, DbCommand command)
			{
				var sql = command.CommandText;

				if (sql.Contains("SELECT", StringComparison.OrdinalIgnoreCase)
					&& !sql.Contains("CREATE", StringComparison.OrdinalIgnoreCase)
					&& !sql.Contains("DROP", StringComparison.OrdinalIgnoreCase)
					&& !sql.Contains("INSERT", StringComparison.OrdinalIgnoreCase))
				{
					Count++;
				}

				return command;
			}
		}

		// A type rather than a fixture method: CombinedEagerLoadTests shares the data, and a fixture's non-test methods stay private.
		internal static class MixedEagerData
		{
			public static (MixedMaster[], MixedCorrelatedChild[], MixedDetachedChild[]) Generate()
			{
				var masters = Enumerable.Range(1, 3)
					.Select(i => new MixedMaster { Id = i, Name = "Master" + i })
					.ToArray();

				var correlated = masters
					.SelectMany(m => Enumerable.Range(1, 2 + m.Id)
						.Select(k => new MixedCorrelatedChild
						{
							Id       = m.Id * 100 + k,
							MasterId = m.Id,
							Name     = $"Corr{m.Id}_{k}",
						}))
					.ToArray();

				var detached = Enumerable.Range(1, 4)
					.Select(k => new MixedDetachedChild { Id = k, Name = "Det" + k })
					.ToArray();

				return (masters, correlated, detached);
			}
		}

		// SQLite cannot render OFFSET without LIMIT, so a Skip without Take is applied while the rows are read; a child read
		// from the combined command has to apply it as well.
		[Test]
		public void ChildrenSkipWithoutTake([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var (masters, correlated, detached) = MixedEagerData.Generate();

			using var db          = GetDataContext(context);
			using var tMaster     = db.CreateLocalTable(masters);
			using var tCorrelated = db.CreateLocalTable(correlated);
			using var tDetached   = db.CreateLocalTable(detached);

			var result = tMaster
				.OrderBy(m => m.Id)
				.Select(m => new
				{
					m.Id,
					Correlated = tCorrelated
						.Where(c => c.MasterId == m.Id)
						.OrderBy(c => c.Id)
						.Skip(1)
						.ToList(),
					Detached = tDetached
						.OrderBy(d => d.Id)
						.Skip(2)
						.ToList(),
				})
				.ToList();

			var expectedDetached = detached
				.OrderBy(d => d.Id)
				.Skip(2)
				.Select(d => d.Id)
				.ToArray();

			result.Count.ShouldBe(masters.Length);

			foreach (var m in result)
			{
				var expectedCorrelated = correlated
					.Where(c => c.MasterId == m.Id)
					.OrderBy(c => c.Id)
					.Skip(1)
					.Select(c => c.Id)
					.ToArray();

				var correlatedIds = m.Correlated
					.Select(c => c.Id)
					.ToArray();

				var detachedIds = m.Detached
					.Select(d => d.Id)
					.ToArray();

				correlatedIds.ShouldBe(expectedCorrelated);
				detachedIds.ShouldBe(expectedDetached);
			}
		}

		static int NotTranslatable(int id) => id * 7;

		// A detached child whose query fails to build reports its error, not a NullReferenceException on execution.
		[Test]
		public void DetachedChildThatFailsToBuildReportsItsError([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Ids = db.Child
						.Select(c => Sql.AsSql(NotTranslatable(c.ChildID)))
						.ToList(),
				});

			var error = Shouldly.Should.Throw<LinqToDBException>(() => query.ToList());

			error.Message.ShouldContain("could not be converted to SQL");
		}

		static FormattableString DetachedInList(string tableName, IEnumerable<int> values)
		{
			var arguments = values
				.Cast<object>()
				.ToArray();

			var placeholders = Enumerable
				.Range(0, arguments.Length)
				.Select(k => "{" + k + "}");

			var format = $"SELECT * FROM [{tableName}] WHERE [Id] IN ({string.Join(",", placeholders)})";

			return System.Runtime.CompilerServices.FormattableStringFactory.Create(format, arguments);
		}

		// SQL Server rejects a request with more than 2100 parameters, sp_executesql spends two of them on the statement and
		// its parameter list, and semicolon-joined statements share one request - so children whose parameters add up past
		// 2098 have to go in separate commands. The interceptor forces the joined command; each child alone stays under the
		// limit.
		[Test]
		public void CombinedChildrenStayUnderTheParameterLimit(
			[IncludeDataSources(TestProvName.AllSqlServer)] string context,
			[Values(2098, 2099, 2100, 2101)]                int    total)
		{
			var (_, _, detached) = MixedEagerData.Generate();

			using var db        = GetDataContext(context);
			using var tDetached = db.CreateLocalTable(detached);

			var counter = new CombinedCommandCounter();
			db.AddInterceptor(counter);

			var firstCount  = total / 2;
			var secondCount = total - firstCount;

			var first  = DetachedInList(tDetached.TableName, new[] { 1, 2 }.Concat(Enumerable.Range(10_001, firstCount  - 2)));
			var second = DetachedInList(tDetached.TableName, new[] { 3, 4 }.Concat(Enumerable.Range(20_001, secondCount - 2)));

			var result = db.Select(() => new
			{
				First  = db.FromSql<MixedDetachedChild>(first)
					.ToList(),
				Second = db.FromSql<MixedDetachedChild>(second)
					.ToList(),
			});

			var firstIds = result.First
				.Select(d => d.Id)
				.OrderBy(id => id)
				.ToArray();

			var secondIds = result.Second
				.Select(d => d.Id)
				.OrderBy(id => id)
				.ToArray();

			firstIds.ShouldBe(new[] { 1, 2 });
			secondIds.ShouldBe(new[] { 3, 4 });

			if (combinedCommands && !context.IsRemote())
				counter.Count.ShouldBe(total <= 2098 ? 1 : 2);
		}

		// The main query of a combined command is read through the same reader path as its children, so its emulated Skip
		// has to survive too. Only a detached child here: a correlated one reads the main query as a subquery, and SQLite
		// refuses a Skip without Take there whatever the execution path.
		[Test]
		public void MainQuerySkipWithoutTake([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var (masters, _, detached) = MixedEagerData.Generate();

			using var db        = GetDataContext(context);
			using var tMaster   = db.CreateLocalTable(masters);
			using var tDetached = db.CreateLocalTable(detached);

			var result = tMaster
				.OrderBy(m => m.Id)
				.Skip(1)
				.Select(m => new
				{
					m.Id,
					Detached = tDetached
						.OrderBy(d => d.Id)
						.ToList(),
				})
				.ToList();

			var expectedMasters = masters
				.OrderBy(m => m.Id)
				.Skip(1)
				.Select(m => m.Id)
				.ToArray();

			var masterIds = result
				.Select(m => m.Id)
				.ToArray();

			masterIds.ShouldBe(expectedMasters);
			result[0].Detached.Count.ShouldBe(detached.Length);
		}

		#endregion

		#region Writes during an eager load

		[Table]
		sealed class ExportInvoice
		{
			[PrimaryKey] public int  Id       { get; set; }
			[Column    ] public bool Exported { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(ExportInvoiceLine.InvoiceId))]
			public List<ExportInvoiceLine> Lines { get; set; } = null!;
		}

		[Table]
		sealed class ExportInvoiceLine
		{
			[PrimaryKey] public int Id        { get; set; }
			[Column    ] public int InvoiceId { get; set; }
		}

		static readonly ExportInvoice[] ExportInvoices =
		{
			new() { Id = 1 },
			new() { Id = 2 },
		};

		static readonly ExportInvoiceLine[] ExportInvoiceLines =
		{
			new() { Id = 10, InvoiceId = 1 },
			new() { Id = 20, InvoiceId = 2 },
		};

		// Each invoice is marked exported on the same connection while its eager load is still being enumerated. The load's
		// implicit read-consistency transaction must not take these writes in.
		[Test]
		public void WritesDuringEagerLoadEnumerationPersist([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db       = GetDataContext(context);
			using var invoices = db.CreateLocalTable(ExportInvoices);
			using var lines    = db.CreateLocalTable(ExportInvoiceLines);

			var withLines = invoices
				.LoadWith(i => i.Lines);

			foreach (var invoice in withLines)
			{
				invoices
					.Where(i => i.Id == invoice.Id)
					.Set(i => i.Exported, true)
					.Update();
			}

			invoices
				.Count(i => i.Exported)
				.ShouldBe(ExportInvoices.Length);
		}

		[Test]
		public async Task WritesDuringEagerLoadEnumerationPersistAsync([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db       = GetDataContext(context);
			using var invoices = db.CreateLocalTable(ExportInvoices);
			using var lines    = db.CreateLocalTable(ExportInvoiceLines);

			var withLines = invoices
				.LoadWith(i => i.Lines)
				.AsAsyncEnumerable();

			await foreach (var invoice in withLines)
			{
				await invoices
					.Where(i => i.Id == invoice.Id)
					.Set(i => i.Exported, true)
					.UpdateAsync();
			}

			var exported = await invoices.CountAsync(i => i.Exported);

			exported.ShouldBe(ExportInvoices.Length);
		}

		static int FailOnSecondInvoice(int id)
		{
			if (id == 2)
				throw new InvalidOperationException("second invoice");

			return id;
		}

		// The main rows are read to the end before the implicit transaction commits, so a failure of the projection surfaces
		// before the loop body sees a row, and nothing the caller does can be enlisted in that transaction.
		[Test]
		public void EagerLoadProjectionFailureSurfacesBeforeTheFirstRow([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db       = GetDataContext(context);
			using var invoices = db.CreateLocalTable(ExportInvoices);
			using var lines    = db.CreateLocalTable(ExportInvoiceLines);

			var withLines = invoices
				.OrderBy(i => i.Id)
				.Select(i => new { i.Id, Check = FailOnSecondInvoice(i.Id), Lines = i.Lines.ToList() });

			var seen = 0;

			Shouldly.Should.Throw<InvalidOperationException>(() =>
			{
				foreach (var _ in withLines)
					seen++;
			});

			seen.ShouldBe(0);
		}

		[Test]
		public async Task EagerLoadProjectionFailureSurfacesBeforeTheFirstRowAsync([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db       = GetDataContext(context);
			using var invoices = db.CreateLocalTable(ExportInvoices);
			using var lines    = db.CreateLocalTable(ExportInvoiceLines);

			var withLines = invoices
				.OrderBy(i => i.Id)
				.Select(i => new { i.Id, Check = FailOnSecondInvoice(i.Id), Lines = i.Lines.ToList() })
				.AsAsyncEnumerable();

			var seen = 0;

			await Shouldly.Should.ThrowAsync<InvalidOperationException>(async () =>
			{
				await foreach (var _ in withLines)
					seen++;
			});

			seen.ShouldBe(0);
		}

		[Test]
		public void WritesBeforeEagerLoadLoopFailurePersist([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db       = GetDataContext(context);
			using var invoices = db.CreateLocalTable(ExportInvoices);
			using var lines    = db.CreateLocalTable(ExportInvoiceLines);

			var withLines = invoices
				.LoadWith(i => i.Lines)
				.OrderBy(i => i.Id);

			Shouldly.Should.Throw<InvalidOperationException>(() =>
			{
				foreach (var invoice in withLines)
				{
					FailOnSecondInvoice(invoice.Id);

					invoices
						.Where(i => i.Id == invoice.Id)
						.Set(i => i.Exported, true)
						.Update();
				}
			});

			invoices
				.Count(i => i.Exported)
				.ShouldBe(1);
		}

		[Test]
		public async Task WritesBeforeEagerLoadLoopFailurePersistAsync([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db       = GetDataContext(context);
			using var invoices = db.CreateLocalTable(ExportInvoices);
			using var lines    = db.CreateLocalTable(ExportInvoiceLines);

			var withLines = invoices
				.LoadWith(i => i.Lines)
				.OrderBy(i => i.Id)
				.AsAsyncEnumerable();

			await Shouldly.Should.ThrowAsync<InvalidOperationException>(async () =>
			{
				await foreach (var invoice in withLines)
				{
					FailOnSecondInvoice(invoice.Id);

					await invoices
						.Where(i => i.Id == invoice.Id)
						.Set(i => i.Exported, true)
						.UpdateAsync();
				}
			});

			var exported = await invoices.CountAsync(i => i.Exported);

			exported.ShouldBe(1);
		}

		[Test]
		public void TransactionPerItemDuringEagerLoadEnumeration([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db       = GetDataConnection(context, o => o.UseCombinedCommands(combinedCommands));
			using var invoices = db.CreateLocalTable(ExportInvoices);
			using var lines    = db.CreateLocalTable(ExportInvoiceLines);

			var withLines = invoices
				.LoadWith(i => i.Lines);

			foreach (var invoice in withLines)
			{
				using var tr = db.BeginTransaction();

				invoices
					.Where(i => i.Id == invoice.Id)
					.Set(i => i.Exported, true)
					.Update();

				tr.Commit();
			}

			invoices
				.Count(i => i.Exported)
				.ShouldBe(ExportInvoices.Length);
		}

		[Test]
		public void WritesDuringEagerLoadEnumerationAreVisibleToAnotherConnection([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db       = GetDataContext(context);
			using var invoices = db.CreateLocalTable(ExportInvoices);
			using var lines    = db.CreateLocalTable(ExportInvoiceLines);

			var withLines = invoices
				.LoadWith(i => i.Lines);

			var seen = new List<bool>();

			foreach (var invoice in withLines)
			{
				invoices
					.Where(i => i.Id == invoice.Id)
					.Set(i => i.Exported, true)
					.Update();

				using var other = GetDataConnection(context);

				seen.Add(other
					.GetTable<ExportInvoice>()
					.Where(i => i.Id == invoice.Id)
					.Select(i => i.Exported)
					.Single());
			}

			seen.ShouldBe(new[] { true, true });
		}

		[Test]
		public async Task TransactionPerItemDuringEagerLoadEnumerationAsync([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db       = GetDataConnection(context, o => o.UseCombinedCommands(combinedCommands));
			using var invoices = db.CreateLocalTable(ExportInvoices);
			using var lines    = db.CreateLocalTable(ExportInvoiceLines);

			var withLines = invoices
				.LoadWith(i => i.Lines)
				.AsAsyncEnumerable();

			await foreach (var invoice in withLines)
			{
				await using var tr = await db.BeginTransactionAsync();

				await invoices
					.Where(i => i.Id == invoice.Id)
					.Set(i => i.Exported, true)
					.UpdateAsync();

				await tr.CommitAsync();
			}

			var exported = await invoices.CountAsync(i => i.Exported);

			exported.ShouldBe(ExportInvoices.Length);
		}

		[Test]
		public async Task WritesDuringEagerLoadEnumerationAreVisibleToAnotherConnectionAsync([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db       = GetDataContext(context);
			using var invoices = db.CreateLocalTable(ExportInvoices);
			using var lines    = db.CreateLocalTable(ExportInvoiceLines);

			var withLines = invoices
				.LoadWith(i => i.Lines)
				.AsAsyncEnumerable();

			var seen = new List<bool>();

			await foreach (var invoice in withLines)
			{
				await invoices
					.Where(i => i.Id == invoice.Id)
					.Set(i => i.Exported, true)
					.UpdateAsync();

				using var other = GetDataConnection(context);

				seen.Add(other
					.GetTable<ExportInvoice>()
					.Where(i => i.Id == invoice.Id)
					.Select(i => i.Exported)
					.Single());
			}

			seen.ShouldBe(new[] { true, true });
		}

		[Test]
		public async Task WritesDuringEagerLoadForEachAsyncPersist([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db       = GetDataContext(context);
			using var invoices = db.CreateLocalTable(ExportInvoices);
			using var lines    = db.CreateLocalTable(ExportInvoiceLines);

			await invoices
				.LoadWith(i => i.Lines)
				.ForEachAsync(invoice => invoices
					.Where(i => i.Id == invoice.Id)
					.Set(i => i.Exported, true)
					.Update());

			var exported = await invoices.CountAsync(i => i.Exported);

			exported.ShouldBe(ExportInvoices.Length);
		}

		// More main rows than the buffer's first array holds, so the buffer grows.
		static readonly ExportInvoice[] ManyExportInvoices = Enumerable
			.Range(1, 40)
			.Select(id => new ExportInvoice { Id = id })
			.ToArray();

		static readonly ExportInvoiceLine[] ManyExportInvoiceLines = Enumerable
			.Range(1, 40)
			.Select(id => new ExportInvoiceLine { Id = id * 10, InvoiceId = id })
			.ToArray();

		static int OwnLineId(ExportInvoice invoice)
		{
			invoice.Lines
				.Single()
				.InvoiceId
				.ShouldBe(invoice.Id);

			return invoice.Id;
		}

		// A second Dispose must not return the buffer's array to the pool again: the two buffers opened afterwards would
		// both rent that array, and the first would read the second's rows.
		[Test]
		public void EagerLoadBuffersStayApartAfterADoubleDispose([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db       = GetDataConnection(context, o => o.UseCombinedCommands(combinedCommands));
			using var invoices = db.CreateLocalTable(ManyExportInvoices);
			using var lines    = db.CreateLocalTable(ManyExportInvoiceLines);

			var withLines = invoices
				.LoadWith(i => i.Lines);

			withLines
				.ToList()
				.Select(OwnLineId)
				.ShouldBe(Enumerable.Range(1, 40), ignoreOrder: true);

			var disposedTwice = withLines
				.Where(i => i.Id <= 10)
				.GetEnumerator();

			disposedTwice
				.MoveNext()
				.ShouldBeTrue();

			disposedTwice.Dispose();
			disposedTwice.Dispose();

			using var first = withLines
				.Where(i => i.Id <= 10)
				.GetEnumerator();

			using var second = withLines
				.Where(i => i.Id > 30)
				.GetEnumerator();

			var firstIds  = new List<int>();
			var secondIds = new List<int>();

			bool hasFirst, hasSecond;

			do
			{
				hasFirst  = first.MoveNext();
				hasSecond = second.MoveNext();

				if (hasFirst)
					firstIds.Add(OwnLineId(first.Current));

				if (hasSecond)
					secondIds.Add(OwnLineId(second.Current));
			}
			while (hasFirst || hasSecond);

			firstIds.ShouldBe(Enumerable.Range(1, 10), ignoreOrder: true);
			secondIds.ShouldBe(Enumerable.Range(31, 10), ignoreOrder: true);
		}

		[Test]
		public async Task EagerLoadBuffersStayApartAfterADoubleDisposeAsync([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db       = GetDataConnection(context, o => o.UseCombinedCommands(combinedCommands));
			using var invoices = db.CreateLocalTable(ManyExportInvoices);
			using var lines    = db.CreateLocalTable(ManyExportInvoiceLines);

			var withLines = invoices
				.LoadWith(i => i.Lines);

			// ExecuteAsyncEnumerable buffers before it returns and hands out the buffer's own enumerator. The public
			// GetAsyncEnumerator wraps it, buffers lazily and ignores a second DisposeAsync, so it cannot show the guard.
			static async Task<IAsyncEnumerator<ExportInvoice>> BufferAsync(IQueryable<ExportInvoice> query)
			{
				var rows = await ((IQueryProviderAsync)query.Provider)
					.ExecuteAsyncEnumerable<ExportInvoice>(query.Expression, CancellationToken.None);

				return rows.GetAsyncEnumerator();
			}

			var allIds = new List<int>();

			await using (var all = await BufferAsync(withLines))
			{
				while (await all.MoveNextAsync())
					allIds.Add(OwnLineId(all.Current));
			}

			allIds.ShouldBe(Enumerable.Range(1, 40), ignoreOrder: true);

			var disposedTwice = await BufferAsync(withLines.Where(i => i.Id <= 10));

			var moved = await disposedTwice.MoveNextAsync();

			moved.ShouldBeTrue();

			await disposedTwice.DisposeAsync();
			await disposedTwice.DisposeAsync();

			await using var first  = await BufferAsync(withLines.Where(i => i.Id <= 10));
			await using var second = await BufferAsync(withLines.Where(i => i.Id > 30));

			var firstIds  = new List<int>();
			var secondIds = new List<int>();

			bool hasFirst, hasSecond;

			do
			{
				hasFirst  = await first.MoveNextAsync();
				hasSecond = await second.MoveNextAsync();

				if (hasFirst)
					firstIds.Add(OwnLineId(first.Current));

				if (hasSecond)
					secondIds.Add(OwnLineId(second.Current));
			}
			while (hasFirst || hasSecond);

			firstIds.ShouldBe(Enumerable.Range(1, 10), ignoreOrder: true);
			secondIds.ShouldBe(Enumerable.Range(31, 10), ignoreOrder: true);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6152")]
		public void UnionLoadStrategyComputedDetailColumn(
			[DataSources(true)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Children = p.Children
						.Select(c => c.ChildID + 1)
						.ToList(),
				})
				.WithUnionLoadStrategy();

			var expected = Parent
				.Select(p => new
				{
					p.ParentID,
					Children = p.Children
						.Select(c => c.ChildID + 1)
						.ToList(),
				})
				.ToList();

			var result = query.ToList();

			result.Count.ShouldBe(expected.Count);

			foreach (var parent in result)
			{
				var expectedChildren = expected
					.Single(e => e.ParentID == parent.ParentID)
					.Children;

				parent.Children.ShouldBe(expectedChildren, ignoreOrder: true);
			}
		}

		[Table]
		sealed class ConcatBranchParent
		{
			[Column, PrimaryKey] public int Id { get; set; }

			public static ConcatBranchParent[] Data =>
			[
				new() { Id = 1 },
				new() { Id = 2 },
				new() { Id = 3 },
			];
		}

		[Table]
		sealed class ConcatBranchChild
		{
			[Column, PrimaryKey] public int Id       { get; set; }
			[Column]             public int ParentId { get; set; }

			public static ConcatBranchChild[] Data =>
			[
				new() { Id = 10, ParentId = 1 },
				new() { Id = 11, ParentId = 1 },
				new() { Id = 12, ParentId = 1 },
				new() { Id = 20, ParentId = 2 },
				new() { Id = 21, ParentId = 2 },
				new() { Id = 30, ParentId = 3 },
			];
		}

		[ActiveIssue(6653, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}[20, 21, 10]{1}is missing", Details = "A row of the uncorrelated branch goes only to the parent it references; measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6653")]
		public void ConcatWithUncorrelatedBranchGivesItsRowsToEveryParent([DataSources(true)] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(ConcatBranchParent.Data);
			using var children = db.CreateLocalTable(ConcatBranchChild.Data);

			var query = parents
				.OrderBy(p => p.Id)
				.Select(p => new
				{
					p.Id,
					Children = children
						.Where(c => c.ParentId == p.Id)
						.Concat(children.Where(c => c.Id == 10))
						.ToList(),
				});

			var expected = ConcatBranchParent.Data
				.OrderBy(p => p.Id)
				.Select(p => new
				{
					p.Id,
					Children = ConcatBranchChild.Data
						.Where(c => c.ParentId == p.Id)
						.Concat(ConcatBranchChild.Data.Where(c => c.Id == 10))
						.Select(c => c.Id)
						.ToList(),
				})
				.ToList();

			var result = query.ToList();

			result.Count.ShouldBe(expected.Count);

			foreach (var parent in result)
			{
				parent.Children
					.Select(c => c.Id)
					.ShouldBe(expected.Single(e => e.Id == parent.Id).Children, ignoreOrder: true);
			}
		}

		[ActiveIssue(6654, ErrorTypeName = "System.ArgumentOutOfRangeException", ErrorMessage = "Index was out of range", Details = "The query fails while it is built; measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6654")]
		public void ProjectedConcatInCollectionLoads([DataSources(true)] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(ConcatBranchParent.Data);
			using var children = db.CreateLocalTable(ConcatBranchChild.Data);

			var query = parents
				.Select(p => new
				{
					p.Id,
					Ids = children
						.Where(c => c.ParentId == p.Id)
						.Select(c => c.Id)
						.Concat(children.Where(c => c.Id == 10).Select(c => c.Id))
						.ToList(),
				});

			var expected = ConcatBranchParent.Data
				.Select(p => new
				{
					p.Id,
					Ids = ConcatBranchChild.Data
						.Where(c => c.ParentId == p.Id)
						.Select(c => c.Id)
						.Concat(ConcatBranchChild.Data.Where(c => c.Id == 10).Select(c => c.Id))
						.ToList(),
				})
				.ToList();

			var result = query.ToList();

			result.Count.ShouldBe(expected.Count);

			foreach (var parent in result)
			{
				parent.Ids.ShouldBe(expected.Single(e => e.Id == parent.Id).Ids, ignoreOrder: true);
			}
		}

		#endregion

		[Table]
		sealed class OptionalRowParent
		{
			[PrimaryKey] public int Id { get; set; }
		}

		[Table]
		sealed class OptionalRowChild
		{
			[PrimaryKey] public int Id       { get; set; }
			[Column]     public int ParentId { get; set; }
		}

		[Table]
		sealed class OptionalRowGrandChild
		{
			[PrimaryKey] public int Id       { get; set; }
			[Column]     public int ParentId { get; set; }
			[Column]     public int ChildId  { get; set; }
		}

		sealed class OptionalRowDto
		{
			public int? Key   { get; set; }
			public int? Value { get; set; }
		}

		// the first digit of a key names its parent; parent 6 has a child and no grandchild
		static OptionalRowParent[] OptionalRowParents() =>
		[
			new OptionalRowParent { Id = 1 },
			new OptionalRowParent { Id = 2 },
			new OptionalRowParent { Id = 6 },
		];

		static OptionalRowChild[] OptionalRowChildren() =>
		[
			new OptionalRowChild { Id = 11, ParentId = 1 },
			new OptionalRowChild { Id = 21, ParentId = 2 },
			new OptionalRowChild { Id = 22, ParentId = 2 },
			new OptionalRowChild { Id = 61, ParentId = 6 },
		];

		static OptionalRowGrandChild[] OptionalRowGrandChildren() =>
		[
			new OptionalRowGrandChild { Id = 111, ParentId = 1, ChildId = 11 },
			new OptionalRowGrandChild { Id = 221, ParentId = 2, ChildId = 22 },
		];

		static string FormatOptionalRow<T>(int parentId, IEnumerable<T> items)
		{
			return parentId + ":" + string.Join(",", items
				.OrderBy(i => i)
				.Select(i => i?.ToString() ?? "null"));
		}

		// Native Access and Oracle 11 are left out: they return a joined constant for a missing row also from a derived table (#6534).
		[ActiveIssue(6982, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[\"1:14\", \"2:24,25\", \"6:68\"]{1}but was",
			Details = "The constant is read as 3 instead of NULL for the parent without a grandchild, so its item is 64 instead of 68. Measured on every local provider of this test")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6982")]
		public void ClientSelectOverLoadedItemsReadsLeftJoinedConstant([DataSources(TestProvName.AllNativeAccess, TestProvName.AllOracle11)] string context)
		{
			using var db            = GetDataContext(context);
			using var parents       = db.CreateLocalTable(OptionalRowParents());
			using var children      = db.CreateLocalTable(OptionalRowChildren());
			using var grandChildren = db.CreateLocalTable(OptionalRowGrandChildren());

			var constants = grandChildren
				.Select(g => new { g.ParentId, Value = (int?)3 });

			var query =
				from p in parents
				from v in constants.LeftJoin(v => v.ParentId == p.Id)
				select new
				{
					p.Id,
					Items = children
						.Where(c => c.ParentId == p.Id)
						.ToList()
						.Select(c => c.Id + (v!.Value ?? 7))
						.ToList(),
				};

			query
				.ToList()
				.OrderBy(r => r.Id)
				.Select(r => FormatOptionalRow(r.Id, r.Items))
				.ShouldBe(new[] { "1:14", "2:24,25", "6:68" });
		}

		// Native Access and Oracle 11 are left out: they return a joined constant for a missing row also from a derived table (#6534).
		[ActiveIssue(6982, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[\"1:\", \"2:\", \"6:61\"]{1}but was",
			Details = "The constant is read as 3 instead of NULL for the parent without a grandchild, so its item is filtered out. Measured on every local provider of this test")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6982")]
		public void ClientWhereOverLoadedItemsReadsLeftJoinedConstant([DataSources(TestProvName.AllNativeAccess, TestProvName.AllOracle11)] string context)
		{
			using var db            = GetDataContext(context);
			using var parents       = db.CreateLocalTable(OptionalRowParents());
			using var children      = db.CreateLocalTable(OptionalRowChildren());
			using var grandChildren = db.CreateLocalTable(OptionalRowGrandChildren());

			var constants = grandChildren
				.Select(g => new { g.ParentId, Value = (int?)3 });

			var query =
				from p in parents
				from v in constants.LeftJoin(v => v.ParentId == p.Id)
				select new
				{
					p.Id,
					Items = children
						.Where(c => c.ParentId == p.Id)
						.ToList()
						.Where(c => v!.Value == null)
						.Select(c => c.Id)
						.ToList(),
				};

			query
				.ToList()
				.OrderBy(r => r.Id)
				.Select(r => FormatOptionalRow(r.Id, r.Items))
				.ShouldBe(new[] { "1:", "2:", "6:61" });
		}

		// control: the value is a column of the joined table
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6982")]
		public void ClientSelectOverLoadedItemsReadsLeftJoinedColumn([DataSources] string context)
		{
			using var db            = GetDataContext(context);
			using var parents       = db.CreateLocalTable(OptionalRowParents());
			using var children      = db.CreateLocalTable(OptionalRowChildren());
			using var grandChildren = db.CreateLocalTable(OptionalRowGrandChildren());

			var columns = grandChildren
				.Select(g => new { g.ParentId, Value = (int?)g.ChildId });

			var query =
				from p in parents
				from v in columns.LeftJoin(v => v.ParentId == p.Id)
				select new
				{
					p.Id,
					Items = children
						.Where(c => c.ParentId == p.Id)
						.ToList()
						.Select(c => c.Id + (v!.Value ?? 7))
						.ToList(),
				};

			query
				.ToList()
				.OrderBy(r => r.Id)
				.Select(r => FormatOptionalRow(r.Id, r.Items))
				.ShouldBe(new[] { "1:22", "2:43,44", "6:68" });
		}

		// SQLite.MS only: the query fails while it is built, before a provider is involved, and a failing case takes 15 seconds on Linux.
		[ActiveIssue(6983, ErrorTypeName = "System.InsufficientExecutionStackException", ErrorMessage = "Too many stack hops (> 5). Recursion cannot safely continue.",
			Details = "The query fails while it is built. Measured on SQLite.MS")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6983")]
		public void LoadedItemsReadSourceWithDefaultValueUnderOrderBy([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db            = GetDataContext(context);
			using var parents       = db.CreateLocalTable(OptionalRowParents());
			using var children      = db.CreateLocalTable(OptionalRowChildren());
			using var grandChildren = db.CreateLocalTable(OptionalRowGrandChildren());

			var query =
				from p in parents
				from v in grandChildren
					.Where(g => g.ParentId == p.Id)
					.Select(g => new OptionalRowDto { Key = g.ParentId, Value = g.ChildId })
					.DefaultIfEmpty(new OptionalRowDto { Key = 0, Value = 9 })
				orderby p.Id
				select new
				{
					p.Id,
					Items = children
						.Where(c => c.ParentId == p.Id)
						.Select(c => v.Value)
						.ToList(),
				};

			query
				.ToList()
				.Select(r => FormatOptionalRow(r.Id, r.Items))
				.ShouldBe(new[] { "1:11", "2:22,22", "6:9" });
		}

		// SQLite.MS only: the query fails while it is built, before a provider is involved, and a failing case takes 15 seconds on Linux.
		[ActiveIssue(6983, ErrorTypeName = "System.InsufficientExecutionStackException", ErrorMessage = "Too many stack hops (> 5). Recursion cannot safely continue.",
			Details = "The query fails while it is built. Measured on SQLite.MS")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6983")]
		public void LoadedItemsReadSourceWithDefaultValue([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db            = GetDataContext(context);
			using var parents       = db.CreateLocalTable(OptionalRowParents());
			using var children      = db.CreateLocalTable(OptionalRowChildren());
			using var grandChildren = db.CreateLocalTable(OptionalRowGrandChildren());

			var query =
				from p in parents
				from v in grandChildren
					.Where(g => g.ParentId == p.Id)
					.Select(g => new OptionalRowDto { Key = g.ParentId, Value = g.ChildId })
					.DefaultIfEmpty(new OptionalRowDto { Key = 0, Value = 9 })
				select new
				{
					p.Id,
					Items = children
						.Where(c => c.ParentId == p.Id)
						.Select(c => v.Value)
						.ToList(),
				};

			query
				.ToList()
				.OrderBy(r => r.Id)
				.Select(r => FormatOptionalRow(r.Id, r.Items))
				.ShouldBe(new[] { "1:11", "2:22,22", "6:9" });
		}

		// SQLite.MS only: the query fails while it is built, before a provider is involved, and a failing case takes 15 seconds on Linux.
		[ActiveIssue(6983, ErrorTypeName = "System.InsufficientExecutionStackException", ErrorMessage = "Too many stack hops (> 5). Recursion cannot safely continue.",
			Details = "The query fails while it is built. Measured on SQLite.MS")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6983")]
		public void LoadedItemsReadSourceWithDefaultValueUnderWhere([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db            = GetDataContext(context);
			using var parents       = db.CreateLocalTable(OptionalRowParents());
			using var children      = db.CreateLocalTable(OptionalRowChildren());
			using var grandChildren = db.CreateLocalTable(OptionalRowGrandChildren());

			var query =
				from p in parents
				from v in grandChildren
					.Where(g => g.ParentId == p.Id)
					.Select(g => new OptionalRowDto { Key = g.ParentId, Value = g.ChildId })
					.DefaultIfEmpty(new OptionalRowDto { Key = 0, Value = 9 })
				where p.Id > 0
				select new
				{
					p.Id,
					Items = children
						.Where(c => c.ParentId == p.Id)
						.Select(c => v.Value)
						.ToList(),
				};

			query
				.ToList()
				.OrderBy(r => r.Id)
				.Select(r => FormatOptionalRow(r.Id, r.Items))
				.ShouldBe(new[] { "1:11", "2:22,22", "6:9" });
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6983")]
		public void LoadedItemsBesideSourceWithDefaultValueControls([DataSources] string context)
		{
			using var db            = GetDataContext(context);
			using var parents       = db.CreateLocalTable(OptionalRowParents());
			using var children      = db.CreateLocalTable(OptionalRowChildren());
			using var grandChildren = db.CreateLocalTable(OptionalRowGrandChildren());

			var withoutValue =
				from p in parents
				from v in grandChildren
					.Where(g => g.ParentId == p.Id)
					.Select(g => new OptionalRowDto { Key = g.ParentId, Value = g.ChildId })
					.DefaultIfEmpty()
				orderby p.Id
				select new
				{
					p.Id,
					Items = children
						.Where(c => c.ParentId == p.Id)
						.Select(c => v!.Value)
						.ToList(),
				};

			withoutValue
				.ToList()
				.Select(r => FormatOptionalRow(r.Id, r.Items))
				.ShouldBe(new[] { "1:11", "2:22,22", "6:null" }, ignoreOrder: false, "DefaultIfEmpty() without a value");

			var entityValue =
				from p in parents
				from v in grandChildren
					.Where(g => g.ParentId == p.Id)
					.DefaultIfEmpty(new OptionalRowGrandChild { ChildId = 9 })
				orderby p.Id
				select new
				{
					p.Id,
					Items = children
						.Where(c => c.ParentId == p.Id)
						.Select(c => v.ChildId)
						.ToList(),
				};

			entityValue
				.ToList()
				.Select(r => FormatOptionalRow(r.Id, r.Items))
				.ShouldBe(new[] { "1:11", "2:22,22", "6:9" }, ignoreOrder: false, "default value of an entity");

			var besideItems =
				from p in parents
				from v in grandChildren
					.Where(g => g.ParentId == p.Id)
					.Select(g => new OptionalRowDto { Key = g.ParentId, Value = g.ChildId })
					.DefaultIfEmpty(new OptionalRowDto { Key = 0, Value = 9 })
				orderby p.Id
				select new
				{
					p.Id,
					v.Value,
					Items = children
						.Where(c => c.ParentId == p.Id)
						.Select(c => c.Id)
						.ToList(),
				};

			besideItems
				.ToList()
				.Select(r => r.Value + "/" + FormatOptionalRow(r.Id, r.Items))
				.ShouldBe(new[] { "11/1:11", "22/2:21,22", "9/6:61" }, ignoreOrder: false, "value beside the collection");
		}
	}
}
