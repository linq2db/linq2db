using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	public partial class EnumerableSourceTests : TestBase
	{
		#region AsQueryable parameterisation (issue 5424)

		sealed class ParamRow
		{
			public int     Id   { get; set; }
			public string? Data { get; set; }
		}

		static List<ParamRow> BuildParamRows(int count, int seed = 0)
		{
			var list = new List<ParamRow>(count);
			for (var i = 0; i < count; i++)
				list.Add(new ParamRow { Id = i + seed, Data = "Data " + (i + seed) });
			return list;
		}

		[Test]
		public void AsQueryable_Parameterize_AllParameters(
			[DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			var rows  = BuildParamRows(2);
			var query = rows.AsQueryable(db, b => b.Parameterize()).OrderBy(r => r.Id);

			var sql    = query.ToSqlQuery().Sql;
			var result = query.ToList();

			result.Count.ShouldBe(2);
			result[0].Id.ShouldBe(0);
			result[0].Data.ShouldBe("Data 0");

			sql.ShouldNotContain("'Data 0'");
			sql.ShouldNotContain("'Data 1'");
		}

		[Test]
		public void AsQueryable_Inline_AllInlined(
			[DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			var rows  = BuildParamRows(2);
			var query = rows.AsQueryable(db, b => b.Inline()).OrderBy(r => r.Id);

			var sql    = query.ToSqlQuery().Sql;
			var result = query.ToList();

			result.Count.ShouldBe(2);
			result[1].Data.ShouldBe("Data 1");

			sql.ShouldContain("'Data 0'");
			sql.ShouldContain("'Data 1'");
		}

		[Test]
		public void AsQueryable_Parameterize_ExceptId_InlinesId(
			[DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			// Distinctive seed → Ids 7777, 7778 — unlikely to occur incidentally in generated SQL.
			var rows  = BuildParamRows(2, seed: 7777);
			var query = rows.AsQueryable(db, b => b.Parameterize().Except(p => p.Id));

			var sql    = query.ToSqlQuery().Sql;
			var result = query.ToList();

			result.Count.ShouldBe(2);

			// Id is inlined as a literal — must appear directly in the SQL.
			sql.ShouldContain("7777");
			sql.ShouldContain("7778");

			// Data is parameterised — literal must NOT appear in the SQL.
			sql.ShouldNotContain("'Data 7777'");
			sql.ShouldNotContain("'Data 7778'");
		}

		[Test]
		public void AsQueryable_Inline_ExceptData_ParameterisesData(
			[DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			// Distinctive seed → Ids 7777, 7778 — unlikely to occur incidentally in generated SQL.
			var rows  = BuildParamRows(2, seed: 7777);
			var query = rows.AsQueryable(db, b => b.Inline().Except(p => p.Data)).OrderBy(r => r.Id);

			var sql    = query.ToSqlQuery().Sql;
			var result = query.ToList();

			result.Count.ShouldBe(2);
			result[0].Data.ShouldBe("Data 7777");

			// Id is inlined as a literal — must appear directly in the SQL.
			sql.ShouldContain("7777");
			sql.ShouldContain("7778");

			// Data is parameterised — literal must NOT appear in the SQL.
			sql.ShouldNotContain("'Data 7777'");
			sql.ShouldNotContain("'Data 7778'");
		}

		[Test, QueryCacheTest]
		public void AsQueryable_Parameterize_CacheStable_AcrossDataChanges(
			[DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			// First call — populates the cache.
			var firstRows  = BuildParamRows(2, seed: 0);
			var firstQuery = firstRows.AsQueryable(db, b => b.Parameterize()).OrderBy(r => r.Id);
			firstQuery.ToList();

			var cacheMissBefore = firstQuery.GetCacheMissCount();

			// Second call with different content but identical shape — must hit the cache.
			var secondRows  = BuildParamRows(2, seed: 100);
			var secondQuery = secondRows.AsQueryable(db, b => b.Parameterize()).OrderBy(r => r.Id);
			var secondList  = secondQuery.ToList();

			secondQuery.GetCacheMissCount().ShouldBe(cacheMissBefore);

			secondList.Count.ShouldBe(2);
			secondList[0].Id.ShouldBe(100);
			secondList[1].Id.ShouldBe(101);
		}

		[Test, QueryCacheTest]
		public void AsQueryable_Parameterize_CacheHit_AcrossIterations(
			[DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse)] string context,
			[Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);

			// Vary both the row count and the values across iterations — the IR shape stays the
			// same so the compiled query must be reused.
			var rows = BuildParamRows(iteration + 1, seed: iteration * 10);

			var query     = rows.AsQueryable(db, b => b.Parameterize());
			var cacheMiss = query.GetCacheMissCount();

			_ = query.ToArray();

			if (iteration > 1)
				query.GetCacheMissCount().ShouldBe(cacheMiss);
		}

		[Test, QueryCacheTest]
		public void AsQueryable_Inline_CacheHit_AcrossIterations(
			[DataSources(TestProvName.AllNativeAccess)] string context,
			[Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);

			// Even in Inline mode, the LINQ expression tree shape doesn't change with row count or
			// values — the per-row SqlValues are produced from the materialised source at execution
			// time. The compiled query is reused across iterations.
			var rows = BuildParamRows(iteration + 1, seed: iteration * 10);

			var query     = rows.AsQueryable(db, b => b.Inline());
			var cacheMiss = query.GetCacheMissCount();

			_ = query.ToArray();

			if (iteration > 1)
				query.GetCacheMissCount().ShouldBe(cacheMiss);
		}

		[Test, QueryCacheTest]
		public void AsQueryable_Parameterize_ExceptId_CacheHit_AcrossIterations(
			[DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse)] string context,
			[Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);

			// Id is inlined (Except flips it from parameter to literal); Data is parameterised.
			// The IR shape is the same across iterations regardless of row count or values, so the cache hits.
			var rows = BuildParamRows(iteration + 1, seed: iteration * 10);

			var query     = rows.AsQueryable(db, b => b.Parameterize().Except(p => p.Id));
			var cacheMiss = query.GetCacheMissCount();

			_ = query.ToArray();

			if (iteration > 1)
				query.GetCacheMissCount().ShouldBe(cacheMiss);
		}

		[Test]
		public void AsQueryable_Parameterize_ScalarIntList(
			[DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			var values = new[] { 10, 20, 30 };
			var query  = values.AsQueryable(db, b => b.Parameterize());

			var sql    = query.ToSqlQuery().Sql;
			var result = query.ToList();

			result.OrderBy(x => x).ShouldBe(new[] { 10, 20, 30 });

			// Scalar values are parameterised — assert the SQL is non-empty.
			sql.ShouldNotBeNullOrEmpty();
		}

		[Test]
		public void AsQueryable_Parameterize_InlineArray(
			[DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			// Standalone inline-array source: expression-tree preprocessing folds the array literal to a
			// ConstantExpression before EnumerableBuilder sees it, so this is functionally equivalent to
			// passing a materialised IEnumerable<T>. The configured form's NewArrayExpression reject only
			// fires when the array literal is captured inside an outer lambda (e.g. SelectMany).
			var query = new[]
			{
				new ParamRow { Id = 0, Data = "Data 0" },
				new ParamRow { Id = 1, Data = "Data 1" },
			}.AsQueryable(db, b => b.Parameterize());

			var sql    = query.ToSqlQuery().Sql;
			var result = query.ToList();

			result.Count.ShouldBe(2);

			sql.ShouldNotContain("'Data 0'");
			sql.ShouldNotContain("'Data 1'");
		}

		[Test]
		public void AsQueryable_Parameterize_InlineArrayInSelectMany_Throws(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			// Inline array referencing the outer table (`t.ID`, `t.FirstName`) — the configured overload
			// can't materialise this client-side and has no per-element expression machinery. Reject
			// up-front; user should use the 2-arg AsQueryable(IDataContext) overload, which routes
			// through EnumerableContextDynamic for outer-referencing element expressions.
			var query =
				from t in db.Person
				from v in new[] { new ParamRow { Id = t.ID, Data = t.FirstName } }.AsQueryable(db, b => b.Parameterize())
				select t;

			var act = () => query.ToArray();

			act.ShouldThrow<LinqToDBException>().Message.ShouldContain("AsQueryable configure");
		}

		[Test, QueryCacheTest]
		public void AsQueryable_JoinPerson_CacheHit_AcrossIterations(
			[DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse)] string context,
			[Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);

			// Vary both the row count and the values across iterations — the IR shape stays
			// stable, so the compiled query must be reused.
			var rows = BuildParamRows(iteration + 1, seed: iteration * 10);

			var query =
				from p in db.Person
				join r in rows.AsQueryable(db, b => b.Parameterize()) on p.ID equals r.Id
				select p;

			var cacheMiss = query.GetCacheMissCount();
			_ = query.ToArray();

			if (iteration > 1)
				query.GetCacheMissCount().ShouldBe(cacheMiss);
		}

		[Test, QueryCacheTest]
		public void AsQueryable_CrossApply_CacheHit_AcrossIterations(
			[IncludeDataSources(
				TestProvName.AllSqlServer2008Plus,
				TestProvName.AllPostgreSQL93Plus,
				TestProvName.AllOracle12Plus,
				TestProvName.AllMySqlWithApply)] string context,
			[Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);

			var rows = BuildParamRows(iteration + 1, seed: iteration * 10);

			// SelectMany with Where on the outer row → CROSS APPLY shape.
			var query =
				from p in db.Person
				from r in rows.AsQueryable(db, b => b.Parameterize()).Where(r => r.Id == p.ID)
				select p;

			var cacheMiss = query.GetCacheMissCount();
			_ = query.ToArray();

			if (iteration > 1)
				query.GetCacheMissCount().ShouldBe(cacheMiss);
		}

		sealed class NestedAddr
		{
			public string? Zip { get; set; }
		}

		sealed class NestedRow
		{
			public int         Id      { get; set; }
			public NestedAddr? Address { get; set; }
		}

		[Test]
		public void AsQueryable_Parameterize_ExceptNestedMember_InlinesNested(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var rows = new List<NestedRow>
			{
				new() { Id = 7777, Address = new NestedAddr { Zip = "Z7777" } },
				new() { Id = 7778, Address = new NestedAddr { Zip = "Z7778" } },
			};

			// Projection accesses p.Address.Zip so the builder actually visits the nested member —
			// without it the builder only flattens top-level scalars and never asks the parameterization
			// config about the nested path.
			var query = from p in rows.AsQueryable(db, b => b.Parameterize().Except(p => p.Address!.Zip))
						select new { p.Id, Zip = p.Address!.Zip };

			var sql    = query.ToSqlQuery().Sql;
			var result = query.ToList();

			result.Count.ShouldBe(2);

			// Address.Zip is inlined as a literal (Except flips it from parameter to literal);
			// Id stays parameterised under the Parameterize default.
			sql.ShouldContain("'Z7777'");
			sql.ShouldContain("'Z7778'");
		}

		[Test]
		public void AsQueryable_Except_NonMemberSelector_Throws(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var rows = BuildParamRows(2);
			var act  = () => rows.AsQueryable(db, b => b.Parameterize().Except(p => p.Id + 1)).ToSqlQuery();

			act.ShouldThrow<LinqToDBException>().Message.ShouldContain("AsQueryable configure");
		}

		[Test]
		public void AsQueryable_Except_BareParameter_Throws(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var rows = BuildParamRows(2);
			var act  = () => rows.AsQueryable(db, b => b.Parameterize().Except(p => p)).ToSqlQuery();

			act.ShouldThrow<LinqToDBException>().Message.ShouldContain("AsQueryable configure");
		}

		[Test]
		public void AsQueryable_Except_CapturedExternalMember_Throws(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var rows  = BuildParamRows(2);
			var other = new ParamRow { Id = 99, Data = "X" };

			var act = () => rows.AsQueryable(db, b => b.Parameterize().Except(p => other.Id)).ToSqlQuery();

			act.ShouldThrow<LinqToDBException>().Message.ShouldContain("AsQueryable configure");
		}

		// Resolving a captured selector array is provider-independent: SQLite runs it without a server.
		[Test]
		public void AsQueryable_Parameterize_ExceptCapturedArray_InlinesId(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var rows    = BuildParamRows(2, seed: 7777);
			var columns = new Expression<Func<ParamRow, object?>>[] { p => p.Id };
			var query   = rows.AsQueryable(db, b => b
				.Parameterize()
				.Except(columns));

			var sql = query
				.ToSqlQuery()
				.Sql;

			var result = query.ToList();

			result.Count.ShouldBe(2);

			sql.ShouldContain("7777");
			sql.ShouldContain("7778");
			sql.ShouldNotContain("'Data 7777'");
			sql.ShouldNotContain("'Data 7778'");
		}

		// Query-cache behaviour, independent of the provider: SQLite runs it without a server.
		[Test, QueryCacheTest]
		public void AsQueryable_Parameterize_ExceptCapturedArray_MutationRebuilds(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var rows    = BuildParamRows(2, seed: 7777);
			var columns = new Expression<Func<ParamRow, object?>>[] { p => p.Id };
			var query   = rows.AsQueryable(db, b => b
				.Parameterize()
				.Except(columns));

			var idInlined = query
				.ToSqlQuery()
				.Sql;

			var cacheMiss = query.GetCacheMissCount();

			columns[0] = p => p.Data;

			var dataInlined = query
				.ToSqlQuery()
				.Sql;

			query
				.GetCacheMissCount()
				.ShouldBe(cacheMiss + 1);

			idInlined.ShouldContain("7777");
			idInlined.ShouldNotContain("'Data 7777'");
			dataInlined.ShouldContain("'Data 7777'");
		}

		// Query-cache behaviour, independent of the provider: SQLite runs it without a server.
		[Test, QueryCacheTest]
		public void AsQueryable_Parameterize_ExceptCapturedArray_FreshArrayPerCallRebuilds(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var rows = BuildParamRows(2, seed: 7777);

			IQueryable<ParamRow> BuildQuery(Expression<Func<ParamRow, object?>>[] columns) => rows.AsQueryable(db, b => b
				.Parameterize()
				.Except(columns));

			var byId = BuildQuery(new Expression<Func<ParamRow, object?>>[] { p => p.Id })
				.ToSqlQuery()
				.Sql;

			var byDataQuery = BuildQuery(new Expression<Func<ParamRow, object?>>[] { p => p.Data });
			var cacheMiss   = byDataQuery.GetCacheMissCount();

			var byData = byDataQuery
				.ToSqlQuery()
				.Sql;

			byDataQuery
				.GetCacheMissCount()
				.ShouldBe(cacheMiss + 1);

			byId.ShouldNotContain("'Data 7777'");
			byData.ShouldContain("'Data 7777'");
		}

		// Query-cache behaviour, independent of the provider: SQLite runs it without a server.
		[Test, QueryCacheTest]
		public void AsQueryable_Parameterize_ExceptCapturedArray_CacheHit_AcrossIterations(
			[IncludeDataSources(TestProvName.AllSQLite)] string context,
			[Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);

			var rows    = BuildParamRows(iteration + 1, seed: iteration * 10);
			var columns = new Expression<Func<ParamRow, object?>>[] { p => p.Id };

			var query     = rows.AsQueryable(db, b => b
				.Parameterize()
				.Except(columns));
			var cacheMiss = query.GetCacheMissCount();

			_ = query.ToArray();

			if (iteration > 1)
			{
				query
					.GetCacheMissCount()
					.ShouldBe(cacheMiss);
			}
		}

		// Compiled-query reuse, independent of the provider: SQLite runs it without a server.
		[Test]
		public void AsQueryable_Compiled_ExceptCapturedArray_RebuildsOnChange(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var rows    = BuildParamRows(2, seed: 7777);
			var columns = new Expression<Func<ParamRow, object?>>[] { p => p.Id };

			var compiled = CompiledQuery.Compile<IDataContext, IEnumerable<ParamRow>, IQueryable<ParamRow>>(
				(dc, source) => source.AsQueryable(dc, b => b
					.Parameterize()
					.Except(columns)));

			var first     = compiled(db, rows);
			var firstInfo = first.GetCompiledQueryInfo();

			firstInfo.ShouldNotBeNull();

			compiled(db, rows)
				.GetCompiledQueryInfo()
				.ShouldBeSameAs(firstInfo);

			var idInlined = first
				.ToSqlQuery()
				.Sql;

			columns[0] = p => p.Data;

			var changed = compiled(db, rows);

			changed
				.GetCompiledQueryInfo()
				.ShouldNotBeSameAs(firstInfo);

			var dataInlined = changed
				.ToSqlQuery()
				.Sql;

			var result = changed.ToList();

			idInlined.ShouldContain("7777");
			idInlined.ShouldNotContain("'Data 7777'");
			dataInlined.ShouldContain("'Data 7777'");

			result.Count.ShouldBe(2);
			result.ShouldContain(r => r.Id == 7777 && r.Data == "Data 7777");
		}

		// Compiled-query reuse, independent of the provider: SQLite runs it without a server.
		[Test]
		public void AsQueryable_Compiled_ExceptArrayArgument(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var rows = BuildParamRows(2, seed: 7777);

			var compiled = CompiledQuery.Compile<IDataContext, IEnumerable<ParamRow>, Expression<Func<ParamRow, object?>>[], IQueryable<ParamRow>>(
				(dc, source, columns) => source.AsQueryable(dc, b => b
					.Parameterize()
					.Except(columns)));

			var byId      = compiled(db, rows, new Expression<Func<ParamRow, object?>>[] { p => p.Id });
			var byData    = compiled(db, rows, new Expression<Func<ParamRow, object?>>[] { p => p.Data });
			var byIdAgain = compiled(db, rows, new Expression<Func<ParamRow, object?>>[] { p => p.Id });

			var byIdInfo = byId.GetCompiledQueryInfo();

			byIdInfo.ShouldNotBeNull();

			byIdAgain
				.GetCompiledQueryInfo()
				.ShouldBeSameAs(byIdInfo);

			var idInlined = byId
				.ToSqlQuery()
				.Sql;

			var dataInlined = byData
				.ToSqlQuery()
				.Sql;

			idInlined.ShouldContain("7777");
			idInlined.ShouldNotContain("'Data 7777'");
			dataInlined.ShouldContain("'Data 7777'");
		}

		// The refusal is raised before any SQL is built, so it is provider-independent: SQLite runs it without a server.
		[Test]
		public void AsQueryable_Except_CapturedArrayWithNullSelector_Throws(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var rows    = BuildParamRows(2);
			var columns = new Expression<Func<ParamRow, object?>>[] { null! };
			var query   = rows.AsQueryable(db, b => b
				.Parameterize()
				.Except(columns));

			Assert.That(() => query.ToSqlQuery(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("AsQueryable configure"));
		}

		// Resolving a captured selector is provider-independent: SQLite runs it without a server.
		[Test]
		public void AsQueryable_Parameterize_ExceptCapturedSelector_InlinesId(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			Expression<Func<ParamRow, object?>> selector = p => p.Id;

			var rows  = BuildParamRows(2, seed: 7777);
			var query = rows.AsQueryable(db, b => b
				.Parameterize()
				.Except(selector));

			var sql = query
				.ToSqlQuery()
				.Sql;

			var result = query.ToList();

			result.Count.ShouldBe(2);

			sql.ShouldContain("7777");
			sql.ShouldContain("7778");
			sql.ShouldNotContain("'Data 7777'");
		}

		// Query-cache behaviour, independent of the provider: SQLite runs it without a server.
		[Test, QueryCacheTest]
		public void AsQueryable_Parameterize_ExceptCapturedSelector_FreshSelectorPerCallRebuilds(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var rows = BuildParamRows(2, seed: 7777);

			IQueryable<ParamRow> BuildQuery(Expression<Func<ParamRow, object?>> selector) => rows.AsQueryable(db, b => b
				.Parameterize()
				.Except(selector));

			var byId = BuildQuery(p => p.Id)
				.ToSqlQuery()
				.Sql;

			var byDataQuery = BuildQuery(p => p.Data);
			var cacheMiss   = byDataQuery.GetCacheMissCount();

			var byData = byDataQuery
				.ToSqlQuery()
				.Sql;

			byDataQuery
				.GetCacheMissCount()
				.ShouldBe(cacheMiss + 1);

			byId.ShouldNotContain("'Data 7777'");
			byData.ShouldContain("'Data 7777'");
		}

		// Query-cache behaviour, independent of the provider: SQLite runs it without a server.
		[Test, QueryCacheTest]
		public void AsQueryable_Parameterize_ExceptCapturedSelector_FreshEqualSelectorHits(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var rows = BuildParamRows(2, seed: 7777);

			IQueryable<ParamRow> BuildQuery(Expression<Func<ParamRow, object?>> selector) => rows.AsQueryable(db, b => b
				.Parameterize()
				.Except(selector));

			_ = BuildQuery(p => p.Id)
				.ToSqlQuery();

			var second    = BuildQuery(p => p.Id);
			var cacheMiss = second.GetCacheMissCount();

			var sql = second
				.ToSqlQuery()
				.Sql;

			second
				.GetCacheMissCount()
				.ShouldBe(cacheMiss);

			sql.ShouldNotContain("'Data 7777'");
		}

		// Query-cache behaviour, independent of the provider: SQLite runs it without a server.
		[Test, QueryCacheTest]
		public void AsQueryable_Parameterize_ExceptCapturedPropertySelector_FreshEqualNameHits(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var rows = BuildParamRows(2, seed: 7777);

			IQueryable<ParamRow> BuildQuery(string column)
			{
				Expression<Func<ParamRow, object?>> selector = p => Sql.Property<int>(p, column);

				return rows.AsQueryable(db, b => b
					.Parameterize()
					.Except(selector));
			}

			_ = BuildQuery(nameof(ParamRow.Id))
				.ToSqlQuery();

			var second    = BuildQuery(nameof(ParamRow.Id));
			var cacheMiss = second.GetCacheMissCount();

			var sql = second
				.ToSqlQuery()
				.Sql;

			second
				.GetCacheMissCount()
				.ShouldBe(cacheMiss);

			sql.ShouldContain("7777");
			sql.ShouldNotContain("'Data 7777'");
		}

		// Query-cache behaviour, independent of the provider: SQLite runs it without a server.
		[Test, QueryCacheTest]
		public void AsQueryable_Parameterize_ExceptCapturedPropertyArray_FreshEqualNameHits(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var rows = BuildParamRows(2, seed: 7777);

			IQueryable<ParamRow> BuildQuery(string column)
			{
				var columns = new Expression<Func<ParamRow, object?>>[] { p => Sql.Property<int>(p, column) };

				return rows.AsQueryable(db, b => b
					.Parameterize()
					.Except(columns));
			}

			_ = BuildQuery(nameof(ParamRow.Id))
				.ToSqlQuery();

			var second    = BuildQuery(nameof(ParamRow.Id));
			var cacheMiss = second.GetCacheMissCount();

			var sql = second
				.ToSqlQuery()
				.Sql;

			second
				.GetCacheMissCount()
				.ShouldBe(cacheMiss);

			sql.ShouldContain("7777");
			sql.ShouldNotContain("'Data 7777'");
		}

		// Compiled-query reuse, independent of the provider: SQLite runs it without a server.
		[Test]
		public void AsQueryable_Compiled_ExceptSelectorArgument(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var rows = BuildParamRows(2, seed: 7777);

			var compiled = CompiledQuery.Compile<IDataContext, IEnumerable<ParamRow>, Expression<Func<ParamRow, object?>>, IQueryable<ParamRow>>(
				(dc, source, selector) => source.AsQueryable(dc, b => b
					.Parameterize()
					.Except(selector)));

			var byId      = compiled(db, rows, p => p.Id);
			var byData    = compiled(db, rows, p => p.Data);
			var byIdAgain = compiled(db, rows, p => p.Id);

			var byIdInfo = byId.GetCompiledQueryInfo();

			byIdInfo.ShouldNotBeNull();

			byIdAgain
				.GetCompiledQueryInfo()
				.ShouldBeSameAs(byIdInfo);

			var idInlined = byId
				.ToSqlQuery()
				.Sql;

			var dataInlined = byData
				.ToSqlQuery()
				.Sql;

			idInlined.ShouldContain("7777");
			idInlined.ShouldNotContain("'Data 7777'");
			dataInlined.ShouldContain("'Data 7777'");
		}

		// The refusal is raised before any SQL is built, so it is provider-independent: SQLite runs it without a server.
		[Test]
		public void AsQueryable_Except_CapturedNullSelector_Throws(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			Expression<Func<ParamRow, object?>> selector = null!;

			var rows  = BuildParamRows(2);
			var query = rows.AsQueryable(db, b => b
				.Parameterize()
				.Except(selector));

			Assert.That(() => query.ToSqlQuery(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("AsQueryable configure"));
		}

		static Expression<Func<ParamRow, object?>>[] GetIdSelector()
		{
			return new Expression<Func<ParamRow, object?>>[] { p => p.Id };
		}

		// Query-cache behaviour, independent of the provider: SQLite runs it without a server.
		[Test, QueryCacheTest]
		public void AsQueryable_Parameterize_ExceptArrayFromMethodCall(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var rows = BuildParamRows(2, seed: 7777);

			IQueryable<ParamRow> BuildQuery() => rows.AsQueryable(db, b => b
				.Parameterize()
				.Except(GetIdSelector()));

			var first = BuildQuery();

			var sql = first
				.ToSqlQuery()
				.Sql;

			var cacheMiss = first.GetCacheMissCount();
			var second    = BuildQuery();

			_ = second.ToSqlQuery();

			second
				.GetCacheMissCount()
				.ShouldBe(cacheMiss);

			sql.ShouldContain("7777");
			sql.ShouldNotContain("'Data 7777'");
		}

		// Regression coverage for the configured 3-arg overload inside CompiledQuery.Compile with the
		// IEnumerable<T> source supplied as a compiled-query parameter. The configured path's
		// BuildTraverseExpression on sourceArg lets a free ParameterExpression flow through
		// CanBeEvaluatedOnClient, so the chain compiles and executes for any per-iteration enumerable.
		static readonly Func<IDataContext, IEnumerable<ParamRow>, IEnumerable<ParamRow>> _compiledConfiguredAsQueryable =
			CompiledQuery.Compile<IDataContext, IEnumerable<ParamRow>, IEnumerable<ParamRow>>(
				(db, rows) => rows.AsQueryable(db, b => b.Parameterize()).OrderBy(r => r.Id));

		[Test]
		public void AsQueryable_Configured_CompiledQuery_WithEnumerableParam(
			[IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var ctx = GetDataContext(context);

			// First invocation: 2 rows starting at id 0.
			var rows1   = BuildParamRows(2);
			var result1 = _compiledConfiguredAsQueryable(ctx, rows1).ToList();

			result1.Count.ShouldBe(2);
			result1[0].Id.ShouldBe(0);
			result1[0].Data.ShouldBe("Data 0");
			result1[1].Id.ShouldBe(1);
			result1[1].Data.ShouldBe("Data 1");

			// Second invocation through the same compiled delegate, with a different row count and seed.
			// Proves the compiled query is reusable across distinct enumerable arguments — the static
			// field is built once and the rows[] payload flows through as a runtime parameter on each call.
			var rows2   = BuildParamRows(3, seed: 100);
			var result2 = _compiledConfiguredAsQueryable(ctx, rows2).ToList();

			result2.Count.ShouldBe(3);
			result2[0].Id.ShouldBe(100);
			result2[0].Data.ShouldBe("Data 100");
			result2[2].Id.ShouldBe(102);
			result2[2].Data.ShouldBe("Data 102");
		}

		#endregion

		sealed class ConvertedClientRow
		{
			public int       Id   { get; set; }
			public string    Code { get; set; } = null!;
			public List<int> Tags { get; set; } = null!;

			public static readonly ConvertedClientRow[] Data =
			[
				new() { Id = 1, Code = "a", Tags = [1, 2] },
			];
		}

		static MappingSchema ConvertedClientRowSchema()
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<ConvertedClientRow>()
					.Property(x => x.Id)
						.IsPrimaryKey()
					.Property(x => x.Code)
						.HasDataType(DataType.NVarChar)
						.HasLength(20)
						.HasConversion(v => "#" + v, v => v.Substring(1))
					.Property(x => x.Tags)
						.HasDataType(DataType.NVarChar)
						.HasLength(50)
						.HasConversion(v => string.Join(";", v), v => v.Split(new[] { ';' }).Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToList())
				.Build();

			return ms;
		}

		// Native Access is left out: it refuses a client collection without a table (https://github.com/linq2db/linq2db/issues/6740)
		[ActiveIssue(6783,
			Configurations =
			[
				TestProvName.AllSQLite, TestProvName.AllDuckDB, TestProvName.AllAccessLibRed, TestProvName.AllSqlCe,
				TestProvName.AllPostgreSQL, TestProvName.AllSqlServer, TestProvName.AllMySql, TestProvName.AllOracle,
				TestProvName.AllFirebird, TestProvName.AllSybase, TestProvName.AllDB2, TestProvName.AllInformix,
				TestProvName.AllSapHana, TestProvName.AllClickHouse, TestProvName.AllYdb,
			],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "code read from the client collection",
			Details = "The projection returns #a instead of a. Measured on SQLite, DuckDB, Access.LibRed.Accdb, SQL CE, PostgreSQL 9.2 to 9.5, 18 and 19, SQL Server 2017, 2022 and 2025, MySQL 5.7 and 8, MariaDB 11, Oracle 11 to 23 (managed), Firebird 2.5, 3 and 5, Sybase (managed), DB2, Informix (DB2 client), SAP HANA (native client), ClickHouse and YDB; the other versions and clients were not run.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6783")]
		public void ClientCollectionProjectionAppliesColumnValueConverter([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db    = GetDataContext(context, ConvertedClientRowSchema());
			using var table = db.CreateLocalTable(ConvertedClientRow.Data);

			// control: the same row read from a table
			table
				.Select(x => x.Code)
				.Single()
				.ShouldBe("a");

			ConvertedClientRow.Data
				.AsQueryable(db)
				.Select(x => x.Code)
				.Single()
				.ShouldBe("a", "code read from the client collection");
		}

		// Native Access is left out: it refuses a client collection without a table (https://github.com/linq2db/linq2db/issues/6740)
		[ActiveIssue(6783,
			Configurations =
			[
				TestProvName.AllSQLite, TestProvName.AllDuckDB, TestProvName.AllAccessLibRed, TestProvName.AllSqlCe,
				TestProvName.AllPostgreSQL, TestProvName.AllSqlServer, TestProvName.AllMySql, TestProvName.AllOracle,
				TestProvName.AllFirebird, TestProvName.AllSybase, TestProvName.AllDB2, TestProvName.AllInformix,
				TestProvName.AllSapHana, TestProvName.AllClickHouse, TestProvName.AllYdb,
			],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "rows of the filtered client collection",
			Details = "The filter finds no rows instead of one. Measured on SQLite, DuckDB, Access.LibRed.Accdb, SQL CE, PostgreSQL 9.2 to 9.5, 18 and 19, SQL Server 2017, 2022 and 2025, MySQL 5.7 and 8, MariaDB 11, Oracle 11 to 23 (managed), Firebird 2.5, 3 and 5, Sybase (managed), DB2, Informix (DB2 client), SAP HANA (native client), ClickHouse and YDB; the other versions and clients were not run.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6783")]
		public void ClientCollectionFilterAppliesColumnValueConverter([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db    = GetDataContext(context, ConvertedClientRowSchema());
			using var table = db.CreateLocalTable(ConvertedClientRow.Data);

			// control: the same row read from a table
			table
				.Where(x => x.Code == "a")
				.Select(x => x.Id)
				.ToArray()
				.ShouldBe([1]);

			ConvertedClientRow.Data
				.AsQueryable(db)
				.Where(x => x.Code == "a")
				.Select(x => x.Id)
				.ToArray()
				.ShouldBe([1], "rows of the filtered client collection");
		}

		// Native Access is left out: it refuses a client collection without a table (https://github.com/linq2db/linq2db/issues/6740)
		[ActiveIssue(6783,
			Configurations =
			[
				TestProvName.AllSQLite, TestProvName.AllDuckDB, TestProvName.AllAccessLibRed, TestProvName.AllSqlCe,
				TestProvName.AllPostgreSQL, TestProvName.AllSqlServer, TestProvName.AllMySql, TestProvName.AllOracle,
				TestProvName.AllFirebird, TestProvName.AllSybase, TestProvName.AllDB2, TestProvName.AllInformix,
				TestProvName.AllSapHana, TestProvName.AllClickHouse, TestProvName.AllYdb,
			],
			ErrorTypeName = "LinqToDB.Common.LinqToDBConvertException", ErrorMessage = "Cannot convert value '1;2: System.String' to type 'System.Collections.Generic.List`1[[System.Int32",
			Details = "The projection throws instead of returning the list. Measured on SQLite, DuckDB, Access.LibRed.Accdb, SQL CE, PostgreSQL 9.2 to 9.5, 18 and 19, SQL Server 2017, 2022 and 2025, MySQL 5.7 and 8, MariaDB 11, Oracle 11 to 23 (managed), Firebird 2.5, 3 and 5, Sybase (managed), DB2, Informix (DB2 client), SAP HANA (native client), ClickHouse and YDB; the other versions and clients were not run.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6783")]
		public void ClientCollectionListProjectionAppliesColumnValueConverter([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db    = GetDataContext(context, ConvertedClientRowSchema());
			using var table = db.CreateLocalTable(ConvertedClientRow.Data);

			// control: the same row read from a table
			table
				.Select(x => x.Tags)
				.Single()
				.ShouldBe(new[] { 1, 2 });

			ConvertedClientRow.Data
				.AsQueryable(db)
				.Select(x => x.Tags)
				.Single()
				.ShouldBe(new[] { 1, 2 });
		}
	}
}
