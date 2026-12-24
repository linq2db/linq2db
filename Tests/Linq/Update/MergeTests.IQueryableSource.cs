using System.Linq;

using LinqToDB;

using NUnit.Framework;

using Shouldly;

namespace Tests.xUpdate
{
	// tests for iqueryable targets (cte, non-cte)
	public partial class MergeTests
	{
		[Test]
		[ActiveIssue(2363, ErrorTypeName = "System.InvalidCastException", ErrorMessage = "Unable to cast object of type 'LinqToDB.Internal.Linq.Builder.SubQueryContext' to type 'LinqToDB.Internal.Linq.Builder.ITableContext'.",
			Details = "an IQueryable merge target reaches the builder as a SubQueryContext, which it cannot treat as a table. #2363 is the PR that introduced the capability.")]
		public void MergeIntoIQueryable([MergeDataContextSource] string context)
		{
			using var db = GetDataContext(context);
			PrepareData(db);

			var table = GetTarget(db);

			var rows = GetSource1(db)
					.MergeInto(table.Where(_ => _.Id >= 1))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.Merge();

			var result = table.OrderBy(_ => _.Id).ToList();

			AssertRowCount(2, rows, context);

			Assert.That(result, Has.Count.EqualTo(6));

			AssertRow(InitialTargetData[0], result[0], null, null);
			AssertRow(InitialTargetData[1], result[1], null, null);
			AssertRow(InitialTargetData[2], result[2], null, 203);
			AssertRow(InitialTargetData[3], result[3], null, null);
			AssertRow(InitialSourceData[2], result[4], null, null);
			AssertRow(InitialSourceData[3], result[5], null, 216);
		}

		[Test]
		public void MergeIntoCte([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db = GetDataContext(context);
			PrepareData(db);

			var table = GetTarget(db);

			var rows = GetSource1(db)
					.MergeInto(table.Where(_ => _.Id >= 1).AsCte())
					.OnTargetKey()
					.InsertWhenNotMatched()
					.Merge();

			var result = table.OrderBy(_ => _.Id).ToList();

			AssertRowCount(2, rows, context);

			Assert.That(result, Has.Count.EqualTo(6));

			AssertRow(InitialTargetData[0], result[0], null, null);
			AssertRow(InitialTargetData[1], result[1], null, null);
			AssertRow(InitialTargetData[2], result[2], null, 203);
			AssertRow(InitialTargetData[3], result[3], null, null);
			AssertRow(InitialSourceData[2], result[4], null, null);
			AssertRow(InitialSourceData[3], result[5], null, 216);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4107")]
		public void MergeIntoCteWithInferredColumns([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db = GetDataContext(context);

			var updatedCount = db.Person.Where(x => x.FirstName == "unknown").AsCte()
				.Merge()
					.Using(db.Child)
					.On((dest, src) => dest.ID == src.ChildID)
						.UpdateWhenMatched((dest, temp) => new Model.Person()
						{
							MiddleName = "unpdated"
						})
					.Merge();
		}

		[Test]
		[ActiveIssue(2363, ErrorTypeName = "System.InvalidCastException", ErrorMessage = "Unable to cast object of type 'LinqToDB.Internal.Linq.Builder.SubQueryContext' to type 'LinqToDB.Internal.Linq.Builder.ITableContext'.",
			Details = "as MergeIntoIQueryable, from the source side.")]
		public void MergeFromIQueryable([MergeDataContextSource] string context)
		{
			using var db = GetDataContext(context);
			PrepareData(db);

			var table = GetTarget(db);

			var rows = table.Where(_ => _.Id >= 1)
					.Merge().Using(GetSource1(db))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.Merge();

			var result = table.OrderBy(_ => _.Id).ToList();

			AssertRowCount(2, rows, context);

			Assert.That(result, Has.Count.EqualTo(6));

			AssertRow(InitialTargetData[0], result[0], null, null);
			AssertRow(InitialTargetData[1], result[1], null, null);
			AssertRow(InitialTargetData[2], result[2], null, 203);
			AssertRow(InitialTargetData[3], result[3], null, null);
			AssertRow(InitialSourceData[2], result[4], null, null);
			AssertRow(InitialSourceData[3], result[5], null, 216);
		}

		[Test]
		public void MergeFromCte([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db = GetDataContext(context);
			PrepareData(db);

			var table = GetTarget(db);

			var rows = table.Where(s => s.Id >= 1).AsCte()
					.Merge().Using(GetSource1(db))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.Merge();

			var result = table.OrderBy(t => t.Id).ToList();

			AssertRowCount(2, rows, context);

			Assert.That(result, Has.Count.EqualTo(6));

			AssertRow(InitialTargetData[0], result[0], null, null);
			AssertRow(InitialTargetData[1], result[1], null, null);
			AssertRow(InitialTargetData[2], result[2], null, 203);
			AssertRow(InitialTargetData[3], result[3], null, null);
			AssertRow(InitialSourceData[2], result[4], null, null);
			AssertRow(InitialSourceData[3], result[5], null, 216);
		}

		[Test]
		// One attribute per provider: all five reject the CTE-driven merge, each in its own words. Oracle has no
		// CI leg, so it declares nothing.
		[ActiveIssue(3015, Configuration = TestProvName.AllFirebird, ErrorTypeName = "FirebirdSql.Data.FirebirdClient.FbException",
			ErrorMessage = "Dynamic SQL Error", Details = "CTE-driven MERGE is unsupported.")]
		[ActiveIssue(3015, Configuration = ProviderName.InformixDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception",
			ErrorMessage = "A syntax error has occurred.", Details = "CTE-driven MERGE is unsupported.")]
		[ActiveIssue(3015, Configuration = ProviderName.DB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception",
			ErrorMessage = "SQL0104N{0}An unexpected token", Details = "CTE-driven MERGE is unsupported - the WITH clause lands ahead of the MERGE.")]
		[ActiveIssue(3015, Configuration = TestProvName.AllSapHana, ErrorMessage = "sql syntax error: incorrect syntax",
			Details = "CTE-driven MERGE is unsupported. Type-less because the ODBC and native HANA drivers raise their own.")]
		[ActiveIssue(3015, Configuration = TestProvName.AllOracle, ErrorMessage = "ORA-00928",
			Details = "CTE-driven MERGE is unsupported. Code-only: 11-21 say \"missing SELECT keyword\" and 23 reorders it to \"SELECT keyword missing\".")]
		public void MergeUsingCteJoin([MergeDataContextSource(TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			PrepareData(db);

			var table = GetTarget(db);

			var rows = table
					.Merge().Using(GetSource1(db).Where(_ => _.Id >= 1).AsCte())
					.On(t => t.Id, s => s.Id)
					.InsertWhenNotMatched()
					.Merge();

			var result = table.OrderBy(_ => _.Id).ToList();

			AssertRowCount(2, rows, context);

			Assert.That(result, Has.Count.EqualTo(6));

			AssertRow(InitialTargetData[0], result[0], null, null);
			AssertRow(InitialTargetData[1], result[1], null, null);
			AssertRow(InitialTargetData[2], result[2], null, 203);
			AssertRow(InitialTargetData[3], result[3], null, null);
			AssertRow(InitialSourceData[2], result[4], null, null);
			AssertRow(InitialSourceData[3], result[5], null, 216);
		}

		[Test]
		// One attribute per provider: all five reject the CTE-driven merge, each in its own words. Oracle has no
		// CI leg, so it declares nothing.
		[ActiveIssue(3015, Configuration = TestProvName.AllFirebird, ErrorTypeName = "FirebirdSql.Data.FirebirdClient.FbException",
			ErrorMessage = "Dynamic SQL Error", Details = "CTE-driven MERGE is unsupported.")]
		[ActiveIssue(3015, Configuration = ProviderName.InformixDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception",
			ErrorMessage = "A syntax error has occurred.", Details = "CTE-driven MERGE is unsupported.")]
		[ActiveIssue(3015, Configuration = ProviderName.DB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception",
			ErrorMessage = "SQL0104N{0}An unexpected token", Details = "CTE-driven MERGE is unsupported - the WITH clause lands ahead of the MERGE.")]
		[ActiveIssue(3015, Configuration = TestProvName.AllSapHana, ErrorMessage = "sql syntax error: incorrect syntax",
			Details = "CTE-driven MERGE is unsupported. Type-less because the ODBC and native HANA drivers raise their own.")]
		[ActiveIssue(3015, Configuration = TestProvName.AllOracle, ErrorMessage = "ORA-00928",
			Details = "CTE-driven MERGE is unsupported. Code-only: 11-21 say \"missing SELECT keyword\" and 23 reorders it to \"SELECT keyword missing\".")]
		public void MergeUsingCteWhere([MergeDataContextSource(TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			PrepareData(db);

			var table = GetTarget(db);

			var rows = table
					.Merge().Using(GetSource1(db).Where(_ => _.Id >= 1).AsCte())
					.On((t, s) => t.Id == s.Id)
					.InsertWhenNotMatched()
					.Merge();

			var result = table.OrderBy(_ => _.Id).ToList();

			AssertRowCount(2, rows, context);

			Assert.That(result, Has.Count.EqualTo(6));

			AssertRow(InitialTargetData[0], result[0], null, null);
			AssertRow(InitialTargetData[1], result[1], null, null);
			AssertRow(InitialTargetData[2], result[2], null, 203);
			AssertRow(InitialTargetData[3], result[3], null, null);
			AssertRow(InitialSourceData[2], result[4], null, null);
			AssertRow(InitialSourceData[3], result[5], null, 216);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6496")]
		public void MergeUsingOrderedGroups([MergeDataContextSource] string context)
		{
			using var db = GetDataContext(context);
			PrepareData(db);

			var table = GetTarget(db);

			var source = GetSource1(db)
				.GroupBy(r => r.Id)
				.OrderByDescending(g => g.Key)
				.Select(g => new { Id = g.Max(r => r.Id), Count = g.Count() });

			var rows = table
				.Merge()
				.Using(source)
				.On((t, s) => t.Id == s.Id)
				.InsertWhenNotMatched(s => new TestMapping1 { Id = s.Id, Field1 = s.Count })
				.Merge();

			AssertRowCount(2, rows, context);

			table
				.Where(r => r.Id > 4)
				.OrderBy(r => r.Id)
				.Select(r => new { r.Id, r.Field1 })
				.ToList()
				.ShouldBe(new[] { new { Id = 5, Field1 = (int?)1 }, new { Id = 6, Field1 = (int?)1 } });
		}
	}
}
