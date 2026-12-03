using System;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class PivotTests : TestBase
	{
		[Table]
		sealed class QuarterlySales
		{
			// YDB requires every table to have a primary key
			[PrimaryKey(Configuration = ProviderName.Ydb)]
			[Column] public int      Id     { get; set; }
			[Column] public string   Region { get; set; } = null!;
			[Column] public decimal? Q1     { get; set; }
			[Column] public decimal? Q2     { get; set; }
			[Column] public decimal? Q3     { get; set; }
			[Column] public decimal? Q4     { get; set; }

			public static readonly QuarterlySales[] Data =
			{
				new() { Id = 1, Region = "EU", Q1 = 10m, Q2 = 20m,   Q3 = 30m, Q4 = null },
				new() { Id = 2, Region = "US", Q1 = 5m,  Q2 = null,   Q3 = 15m, Q4 = 25m  },
			};
		}

		[Test]
		public void UnpivotExcludeNulls([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			var result = t
				.Unpivot(
					(row, quarter, amount) => new { row.Id, Quarter = quarter, Amount = amount },
					x => x.Q1, x => x.Q2, x => x.Q3, x => x.Q4)
				.OrderBy(r => r.Id)
				.ThenBy(r => r.Quarter)
				.ToArray();

			// 2 rows x 4 quarters - 2 NULL cells excluded = 6, each quarter name carrying its own column's value
			result
				.Select(r => (r.Id, r.Quarter, r.Amount))
				.ShouldBe(new (int, string, decimal?)[]
				{
					(1, "Q1", 10m), (1, "Q2", 20m), (1, "Q3", 30m),
					(2, "Q1", 5m),  (2, "Q3", 15m), (2, "Q4", 25m),
				});
		}

		[Test]
		public void UnpivotIncludeNulls([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			var result = t
				.Unpivot(
					UnpivotNulls.IncludeNulls,
					(row, quarter, amount) => new { row.Id, Quarter = quarter, Amount = amount },
					x => x.Q1, x => x.Q2, x => x.Q3, x => x.Q4)
				.ToArray();

			// 2 rows x 4 quarters, NULLs kept = 8
			result.Length.ShouldBe(8);
			result
				.Count(r => r.Amount == null)
				.ShouldBe(2);
		}

		/// <summary>
		/// The unpivoted columns can be named by value rather than by a compile-time member reference:
		/// Sql.Property is rewritten to member access before UnpivotBuilder sees the selectors.
		/// </summary>
		[Test]
		public void UnpivotWithRuntimeColumnNames([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			string q1 = "Q1", q2 = "Q2", q3 = "Q3", q4 = "Q4";

			var result = t
				.Unpivot(
					(row, quarter, amount) => new { row.Id, Quarter = quarter, Amount = amount },
					row => Sql.Property<decimal?>(row, q1),
					row => Sql.Property<decimal?>(row, q2),
					row => Sql.Property<decimal?>(row, q3),
					row => Sql.Property<decimal?>(row, q4))
				.OrderBy(r => r.Id)
				.ThenBy(r => r.Quarter)
				.ToArray();

			result.Length.ShouldBe(6);
			result.ShouldAllBe(r => r.Amount != null);
			result
				.Select(r => r.Quarter)
				.Distinct()
				.OrderBy(q => q)
				.ShouldBe(new[] { "Q1", "Q2", "Q3", "Q4" });
		}

		// The same table, mapped without its quarter columns - the shape a per-tenant or per-period table has.
		[Table("QuarterlySales")]
		sealed class QuarterlyKeys
		{
			[Column] public int    Id     { get; set; }
			[Column] public string Region { get; set; } = null!;
		}

		/// <summary>
		/// The column set arrives as a <see cref="string"/> array, which the selector overload cannot take at
		/// all - there is no way to spread N runtime names into N lambda arguments.
		/// </summary>
		[Test]
		public void UnpivotByColumnNames([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			var columns = new[] { "Q1", "Q2", "Q3", "Q4" };

			var result = t
				.Unpivot((QuarterlySales row, string quarter, decimal? amount) => new { row.Id, Quarter = quarter, Amount = amount }, columns)
				.OrderBy(r => r.Id)
				.ThenBy(r => r.Quarter)
				.ToArray();

			result.Length.ShouldBe(6);
			result.ShouldAllBe(r => r.Amount != null);
			result
				.Select(r => r.Quarter)
				.Distinct()
				.OrderBy(q => q)
				.ShouldBe(new[] { "Q1", "Q2", "Q3", "Q4" });

			var kept = t
				.Unpivot(UnpivotNulls.IncludeNulls, (QuarterlySales row, string quarter, decimal? amount) => new { row.Id, Quarter = quarter, Amount = amount }, columns)
				.ToArray();

			kept.Length.ShouldBe(8);
		}

		/// <summary>A narrower name set is a different query, not a cache hit on the wider one.</summary>
		// Query-cache identity, independent of the provider: SQLite runs it without a server.
		[Test, QueryCacheTest]
		public void UnpivotByColumnNamesDiscriminatesQueryCache([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			IQueryable<int> Build(string[] columns) => t
				.Unpivot((QuarterlySales row, string quarter, decimal? amount) => new { row.Id, Quarter = quarter, Amount = amount }, columns)
				.Select(r => r.Id);

			var probe = Build(new[] { "Q1" });

			probe.ClearCache();

			var start = probe.GetCacheMissCount();

			_ = Build(new[] { "Q1" })
				.ToArray();
			_ = Build(new[] { "Q1" })
				.ToArray();
			(probe.GetCacheMissCount() - start)
				.ShouldBe(1, "the same column set must reuse the compiled query");

			_ = Build(new[] { "Q2" })
				.ToArray();
			(probe.GetCacheMissCount() - start)
				.ShouldBe(2, "a different column must not reuse it");

			_ = Build(new[] { "Q1", "Q2" })
				.ToArray();
			(probe.GetCacheMissCount() - start)
				.ShouldBe(3, "a wider column set must not reuse it");
		}

		/// <summary>
		/// The unpivoted columns are not members of the mapped type at all, so the fields do not exist until the
		/// table context creates them lazily.
		/// </summary>
		[Test]
		public void UnpivotWithColumnsAbsentFromTheMapping([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			string q1 = "Q1", q2 = "Q2", q3 = "Q3", q4 = "Q4";

			var result = db.GetTable<QuarterlyKeys>()
				.Unpivot(
					(row, quarter, amount) => new { row.Id, Quarter = quarter, Amount = amount },
					row => Sql.Property<decimal?>(row, q1),
					row => Sql.Property<decimal?>(row, q2),
					row => Sql.Property<decimal?>(row, q3),
					row => Sql.Property<decimal?>(row, q4))
				.OrderBy(r => r.Id)
				.ThenBy(r => r.Quarter)
				.ToArray();

			result.Length.ShouldBe(6);
			result.ShouldAllBe(r => r.Amount != null);
			result
				.Select(r => r.Quarter)
				.Distinct()
				.OrderBy(q => q)
				.ShouldBe(new[] { "Q1", "Q2", "Q3", "Q4" });
		}

		// Asserts SQL text, on the providers with a native UNPIVOT keyword (DuckDB, SQL Server, Oracle) and on SQLite.
		[Test]
		public void UnpivotLowersToUnionAll([IncludeDataSources(TestProvName.AllSQLite, ProviderName.DuckDB, TestProvName.AllSqlServer, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			_ = t
				.Unpivot((row, quarter, amount) => new { row.Id, Quarter = quarter, Amount = amount }, x => x.Q1, x => x.Q2, x => x.Q3, x => x.Q4)
				.ToArray();

			var sql = LastQuery!.ToUpperInvariant();
			sql.ShouldNotContain("UNPIVOT");
			sql.ShouldContain("UNION ALL");
		}

		[Table]
		sealed class OuterParent
		{
			[PrimaryKey(Configuration = ProviderName.Ydb)]
			[Column] public int Id { get; set; }
		}

		[Table]
		sealed class OuterChild
		{
			[PrimaryKey(Configuration = ProviderName.Ydb)]
			[Column] public int ParentId { get; set; }
			[Column] public int Jan      { get; set; }
			[Column] public int Feb      { get; set; }
		}

		/// <summary>
		/// A non-nullable member can still read NULL from SQL when it comes from the outer side of a join; such a
		/// cell is excluded like any other NULL cell, rather than read as <c>default(TValue)</c>.
		/// </summary>
		[Test]
		public void UnpivotExcludeNullsOverAnOuterJoin([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(new[] { new OuterParent { Id = 1 }, new OuterParent { Id = 2 } });
			using var children = db.CreateLocalTable(new[] { new OuterChild { ParentId = 1, Jan = 3, Feb = 4 } });

			var source =
				from p in parents
				from c in children
					.Where(c => c.ParentId == p.Id)
					.DefaultIfEmpty()
				select new { p.Id, c.Jan, c.Feb };

			var result = source
				.Unpivot((row, month, amount) => new { row.Id, Month = month, Amount = amount }, x => x.Jan, x => x.Feb)
				.OrderBy(r => r.Month)
				.ToArray();

			result
				.Select(r => (r.Id, r.Month, r.Amount))
				.ShouldBe(new[] { (1, "Feb", 4), (1, "Jan", 3) });
		}

		// Call-site guards: each throws while the query is built, before any SQL.
		[Test]
		public void ArgumentGuardsThrow([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			System.Action noColumnName = () => t
				.Unpivot((QuarterlySales row, string name, decimal? value) => new { row.Id, name, value })
				.ToArray();

			System.Action emptyColumnName = () => t
				.Unpivot((QuarterlySales row, string name, decimal? value) => new { row.Id, name, value }, "Q1", "")
				.ToArray();

			System.Action computedColumn = () => t
				.Unpivot((row, name, value) => new { row.Id, name, value }, x => x.Q1 * 2)
				.ToArray();

			var noGroups = System.Array.Empty<(string name, System.Linq.Expressions.Expression<System.Func<QuarterlySales, decimal?>> column1, System.Linq.Expressions.Expression<System.Func<QuarterlySales, decimal?>> column2)>();

			System.Action noColumnGroup = () => t
				.Unpivot((row, half, a, b) => new { row.Id, half, a, b }, noGroups)
				.ToArray();

			System.Action emptyGroupName = () => t
				.Unpivot((row, half, a, b) => new { row.Id, half, a, b }, ("H1", x => x.Q1, x => x.Q2), ("", x => x.Q3, x => x.Q4))
				.ToArray();

			System.Action nullGroupColumn = () => t
				.Unpivot((row, half, a, b) => new { row.Id, half, a, b }, ("H1", x => x.Q1, null!))
				.ToArray();

			Assert.That(() => noColumnName(), Throws.TypeOf<System.ArgumentException>().With.Message.Contains("at least one column").IgnoreCase);
			Assert.That(() => emptyColumnName(), Throws.TypeOf<System.ArgumentException>().With.Message.Contains("index 1 is empty").IgnoreCase);
			Assert.That(() => computedColumn(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("must be a member access").IgnoreCase);
			Assert.That(() => noColumnGroup(), Throws.TypeOf<System.ArgumentException>().With.Message.Contains("at least one column group").IgnoreCase);
			Assert.That(() => emptyGroupName(), Throws.TypeOf<System.ArgumentException>().With.Message.Contains("group name at index 1 is empty").IgnoreCase);
			Assert.That(() => nullGroupColumn(), Throws.TypeOf<System.ArgumentException>().With.Message.Contains("'H1' has a null column selector").IgnoreCase);
		}

		/// <summary>An unpivot over a projected source, built as a sub-query: under <c>Any</c> and on the collection side of a join.</summary>
		[Test]
		public void UnpivotOverAProjectionInASubQuery([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			var source = t.Select(x => new { x.Id, x.Q1, x.Q2 });

			source
				.Unpivot((r, quarter, amount) => new { r.Id, Quarter = quarter, Amount = amount }, x => x.Q1, x => x.Q2)
				.Any(r => r.Amount > 15)
				.ShouldBeTrue();

			var joined =
				from p in t
				from u in source
					.Unpivot((r, quarter, amount) => new { r.Id, Quarter = quarter, Amount = amount }, x => x.Q1, x => x.Q2)
					.Where(u => u.Id == p.Id)
				select new { p.Region, u.Quarter, u.Amount };

			joined
				.OrderBy(r => r.Region)
				.ThenBy(r => r.Quarter)
				.ToArray()
				.Select(r => (r.Region, r.Quarter, r.Amount))
				.ShouldBe(new (string, string, decimal?)[] { ("EU", "Q1", 10m), ("EU", "Q2", 20m), ("US", "Q1", 5m) });
		}

		/// <summary>An unpivot written inline in a sub-query, over a source that is itself a query rather than a captured local.</summary>
		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UnpivotInlineInASubQuery([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			var regions =
				from p in t
				where t.Where(x => x.Id > 0)
					.Unpivot((r, quarter, amount) => new { r.Id, Quarter = quarter, Amount = amount }, x => x.Q1, x => x.Q2)
					.Any(u => u.Id == p.Id && u.Amount > 15)
				select p.Region;

			regions
				.ToArray()
				.ShouldBe(new[] { "EU" });
		}

		/// <summary>
		/// Written inline in a sub-query, the operator is built after the query cache key was taken, so a captured
		/// argument has to take part in the query's identity: a changed value is a new query, not a cache hit.
		/// </summary>
		// Query-cache identity, independent of the provider: SQLite runs it without a server.
		[Test]
		public void InlineUnpivotRereadsCapturedColumns([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			var cols = new System.Linq.Expressions.Expression<System.Func<QuarterlySales, decimal?>>[] { x => x.Q2 };

			string[] Regions() =>
				(from p in t
				 where t.Where(x => x.Id > 0)
					.Unpivot((r, q, a) => new { r.Id, Quarter = q, Amount = a }, x => x.Q1, cols)
					.Any(u => u.Id == p.Id && u.Quarter == "Q2")
				 select p.Region)
				.ToArray();

			Regions()
				.ShouldBe(new[] { "EU" });

			cols = new System.Linq.Expressions.Expression<System.Func<QuarterlySales, decimal?>>[] { x => x.Q3 };
			Regions()
				.ShouldBeEmpty();

			cols = new System.Linq.Expressions.Expression<System.Func<QuarterlySales, decimal?>>[] { x => x.Q2 };
			Regions()
				.ShouldBe(new[] { "EU" });

			// The same array, mutated in place: compared by the contents it had when the query was built.
			cols[0] = x => x.Q3;
			Regions()
				.ShouldBeEmpty();
		}

		// Query-cache identity, independent of the provider: SQLite runs it without a server.
		[Test]
		public void InlineUnpivotRereadsCapturedColumnNames([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			var names = new[] { "Q1", "Q2" };

			string[] Regions() =>
				(from p in t
				 where t.Where(x => x.Id > 0)
					.Unpivot((QuarterlySales r, string q, decimal? a) => new { r.Id, Quarter = q, Amount = a }, names)
					.Any(u => u.Id == p.Id && u.Quarter == "Q2")
				 select p.Region)
				.ToArray();

			Regions()
				.ShouldBe(new[] { "EU" });

			names = new[] { "Q1", "Q3" };
			Regions()
				.ShouldBeEmpty();

			names = new[] { "Q1", "Q2" };
			Regions()
				.ShouldBe(new[] { "EU" });

			// The same array, mutated in place: compared by the contents it had when the query was built.
			names[1] = "Q3";
			Regions()
				.ShouldBeEmpty();
		}

		/// <summary>The marker overload written inline, with its params array passed as a variable.</summary>
		// Query-cache identity, independent of the provider: SQLite runs it without a server.
		[Test]
		public void InlineUnpivotWithAColumnArrayVariable([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			System.Linq.Expressions.Expression<System.Func<QuarterlySales, decimal?>> first = x => x.Q1;

			var extra = new System.Linq.Expressions.Expression<System.Func<QuarterlySales, decimal?>>[] { x => x.Q2 };

			string[] Regions() =>
				(from p in t
				 where t.Where(x => x.Id > 0)
					.Unpivot(UnpivotNulls.ExcludeNulls, (r, q, a) => new { r.Id, Quarter = q, Amount = a }, first, extra)
					.Any(u => u.Id == p.Id && u.Quarter == "Q2")
				 select p.Region)
				.ToArray();

			Regions()
				.ShouldBe(new[] { "EU" });

			extra = new System.Linq.Expressions.Expression<System.Func<QuarterlySales, decimal?>>[] { x => x.Q3 };
			Regions()
				.ShouldBeEmpty();

			first = x => x.Q2;
			Regions()
				.ShouldBe(new[] { "EU" });
		}

		sealed class ColumnSource
		{
			public string[] Columns = null!;

			public string[] GetColumns() => Columns;
		}

		/// <summary>A column set read through a method call is compared by its result, not by the call.</summary>
		// Query-cache identity, independent of the provider: SQLite runs it without a server.
		[Test]
		public void InlineUnpivotRereadsColumnNamesFromAMethod([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			var source = new ColumnSource { Columns = new[] { "Q1", "Q2" } };

			string[] Regions() =>
				(from p in t
				 where t.Where(x => x.Id > 0)
					.Unpivot((QuarterlySales r, string q, decimal? a) => new { r.Id, Quarter = q, Amount = a }, source.GetColumns())
					.Any(u => u.Id == p.Id && u.Quarter == "Q2")
				 select p.Region)
				.ToArray();

			Regions()
				.ShouldBe(new[] { "EU" });

			source.Columns = new[] { "Q1", "Q3" };
			Regions()
				.ShouldBeEmpty();
		}

		/// <summary>A value the result selector captures is a parameter, not part of the query's identity.</summary>
		// Query-cache identity, independent of the provider: SQLite runs it without a server.
		[Test, QueryCacheTest]
		public void UnpivotSelectorCaptureReusesTheCachedQuery([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			IQueryable<decimal?> Build(decimal rate) => t
				.Unpivot((r, q, a) => new { r.Id, Quarter = q, Amount = a * rate }, x => x.Q1, x => x.Q2)
				.Where(u => u.Id == 1 && u.Quarter == "Q1")
				.Select(u => u.Amount);

			var probe = Build(1m);

			probe.ClearCache();

			var start = probe.GetCacheMissCount();

			Build(2m)
				.ToArray()
				.ShouldBe(new decimal?[] { 20m });
			Build(3m)
				.ToArray()
				.ShouldBe(new decimal?[] { 30m });
			(probe.GetCacheMissCount() - start)
				.ShouldBe(1);
		}

		// Query-cache identity, independent of the provider: SQLite runs it without a server.
		[Test, QueryCacheTest]
		public void InlineUnpivotSelectorCaptureReusesTheCachedQuery([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			IQueryable<string> Build(decimal rate) =>
				from p in t
				where t.Where(x => x.Id > 0)
					.Unpivot((r, q, a) => new { r.Id, Quarter = q, Amount = a * rate }, x => x.Q1, x => x.Q2)
					.Any(u => u.Id == p.Id && u.Amount > 30)
				select p.Region;

			var probe = Build(1m);

			probe.ClearCache();

			var start = probe.GetCacheMissCount();

			Build(2m)
				.ToArray()
				.ShouldBe(new[] { "EU" });
			Build(1m)
				.ToArray()
				.ShouldBeEmpty();
			(probe.GetCacheMissCount() - start)
				.ShouldBe(1);
		}

		// Gated for now: SAP HANA rejects a set operator inside LATERAL — linq2db#6034 decorrelates it away.
		[Test]
		[ThrowsRequiredOuterJoins(TestProvName.AllSQLite, TestProvName.AllNativeAccess, TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllFirebirdLess4, ProviderName.PostgreSQL92, TestProvName.AllOracle11, TestProvName.AllDB2, TestProvName.AllInformix, TestProvName.AllSybase)]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "SET operator in LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "SET operator in LATERAL")]
		public void UnpivotOverACorrelatedSource([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			var joined =
				from p in t
				from u in t.Where(x => x.Id == p.Id)
					.Unpivot((r, quarter, amount) => new { r.Id, Quarter = quarter, Amount = amount }, x => x.Q1, x => x.Q2)
				select new { p.Region, u.Quarter, u.Amount };

			joined
				.OrderBy(r => r.Region)
				.ThenBy(r => r.Quarter)
				.ToArray()
				.Select(r => (r.Region, r.Quarter, r.Amount))
				.ShouldBe(new (string, string, decimal?)[] { ("EU", "Q1", 10m), ("EU", "Q2", 20m), ("US", "Q1", 5m) });
		}

		/// <summary>
		/// The source is built once per branch, as a hand-written <c>Concat</c> builds it, and no more: a tag ahead of
		/// an N-column unpivot appears N times.
		/// </summary>
		// Asserts SQL text: the tag count does not depend on the provider, and SQLite runs it without a server.
		[Test]
		public void UnpivotBuildsTheSourceOncePerBranch([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			_ = t
				.TagQuery("unpivot-tag")
				.Unpivot((row, quarter, amount) => new { row.Id, Quarter = quarter, Amount = amount }, x => x.Q1)
				.ToArray();

			LastQuery!
				.Split(new[] { "unpivot-tag" }, System.StringSplitOptions.None)
				.Length
				.ShouldBe(2);

			_ = t
				.TagQuery("unpivot-tag")
				.Unpivot((row, quarter, amount) => new { row.Id, Quarter = quarter, Amount = amount }, x => x.Q1, x => x.Q2)
				.ToArray();

			LastQuery!
				.Split(new[] { "unpivot-tag" }, System.StringSplitOptions.None)
				.Length
				.ShouldBe(3);
		}

		// Q1 and Q3 are set on both rows, so a source operator lost in one branch shows in either NULL mode.
		[Test]
		public void UnpivotKeepsTheSourceFilter([DataSources] string context, [Values] UnpivotNulls nulls)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			var result = t
				.Where(x => x.Id == 1)
				.Unpivot(
					nulls,
					(row, quarter, amount) => new { row.Id, Quarter = quarter, Amount = amount },
					x => x.Q1, x => x.Q3)
				.ToArray();

			result
				.Select(r => r.Id)
				.Distinct()
				.ShouldBe(new[] { 1 });
			result.Length.ShouldBe(2);
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllSybase], ErrorMessage = ErrorHelper.Error_OrderBy_in_Derived)]
		[Test]
		public void UnpivotKeepsTheSourcePage([DataSources] string context, [Values] UnpivotNulls nulls)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			var result = t
				.OrderByDescending(x => x.Id)
				.Take(1)
				.Unpivot(
					nulls,
					(row, quarter, amount) => new { row.Id, Quarter = quarter, Amount = amount },
					x => x.Q1, x => x.Q3)
				.ToArray();

			result
				.Select(r => r.Id)
				.Distinct()
				.ShouldBe(new[] { 2 });
			result.Length.ShouldBe(2);
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllSybase],       ErrorMessage = ErrorHelper.Error_OrderBy_in_Derived)]
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllNativeAccess], ErrorMessage = ErrorHelper.Error_Skip_in_Subquery)]
		[Test]
		public void UnpivotKeepsTheSourceSkippedPage([DataSources] string context, [Values] UnpivotNulls nulls)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			var result = t
				.OrderByDescending(x => x.Id)
				.Skip(1)
				.Take(1)
				.Unpivot(
					nulls,
					(row, quarter, amount) => new { row.Id, Quarter = quarter, Amount = amount },
					x => x.Q1, x => x.Q3)
				.ToArray();

			result
				.Select(r => r.Id)
				.Distinct()
				.ShouldBe(new[] { 1 });
			result.Length.ShouldBe(2);
		}

		// An operator after the unpivot moves it off the root, where the source is still reused.
		[Test]
		public void UnpivotKeepsTheSourceFilterUnderALaterOperator([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			var result = t
				.Where(x => x.Id == 1)
				.Unpivot((row, quarter, amount) => new { row.Id, Quarter = quarter, Amount = amount }, x => x.Q1, x => x.Q3)
				.Where(r => r.Amount > 0)
				.OrderBy(r => r.Quarter)
				.ToArray();

			result
				.Select(r => r.Id)
				.Distinct()
				.ShouldBe(new[] { 1 });
			result.Length.ShouldBe(2);
		}

		[Table]
		sealed class MonthlySales
		{
			[PrimaryKey(Configuration = ProviderName.Ydb)]
			[Column] public int      Id  { get; set; }
			[Column] public decimal? Jan { get; set; }
			[Column] public decimal? Feb { get; set; }
			[Column] public decimal? Mar { get; set; }
			[Column] public decimal? Apr { get; set; }
			[Column] public decimal? May { get; set; }
			[Column] public decimal? Jun { get; set; }

			public static readonly MonthlySales[] Data =
			{
				new() { Id = 1, Jan = 10m, Feb = 20m, Mar = 30m, Apr = 40m, May = 50m, Jun = 60m },
			};

			// Second groups entirely NULL; the second row's first group NULL in all but one value.
			public static readonly MonthlySales[] WithNullGroups =
			{
				new() { Id = 1, Jan = 10m,  Feb = 20m, Mar = 30m,  Apr = null, May = null, Jun = null },
				new() { Id = 2, Jan = null, Feb = 5m,  Mar = null, Apr = null, May = null, Jun = null },
			};
		}

		[Test]
		public void UnpivotMultiValue([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(MonthlySales.Data);

			// Multi-value UNPIVOT: two column-groups of three columns each -> two rows with three value columns.
			var result = t
				.Unpivot(
					(row, quarter, m1, m2, m3) => new { row.Id, Quarter = quarter, M1 = m1, M2 = m2, M3 = m3 },
					("Q1", x => x.Jan, x => x.Feb, x => x.Mar),
					("Q2", x => x.Apr, x => x.May, x => x.Jun))
				.OrderBy(r => r.Quarter)
				.ToArray();

			result.Length.ShouldBe(2);
			result[0].Quarter.ShouldBe("Q1");
			result[0].M1.ShouldBe(10m);
			result[0].M2.ShouldBe(20m);
			result[0].M3.ShouldBe(30m);
			result[1].Quarter.ShouldBe("Q2");
			result[1].M1.ShouldBe(40m);
			result[1].M3.ShouldBe(60m);
		}

		[Test]
		public void UnpivotMultiValueTwoColumns([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(MonthlySales.Data);

			var result = t
				.Unpivot(
					(row, half, a, b) => new { row.Id, Half = half, A = a, B = b },
					("H1", x => x.Jan, x => x.Feb),
					("H2", x => x.Mar, x => x.Apr),
					("H3", x => x.May, x => x.Jun))
				.OrderBy(r => r.Half)
				.ToArray()
				.Select(r => (r.Id, r.Half, r.A, r.B));

			result.ShouldBe(new (int, string, decimal?, decimal?)[]
			{
				(1, "H1", 10m, 20m),
				(1, "H2", 30m, 40m),
				(1, "H3", 50m, 60m),
			});
		}

		/// <summary>
		/// A group is excluded only when every one of its values is NULL, and by default, as a single-value unpivot
		/// excludes a NULL cell by default.
		/// </summary>
		[Test]
		public void UnpivotMultiValueExcludesAllNullGroups([DataSources] string context, [Values] UnpivotNulls? nulls)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(MonthlySales.WithNullGroups);

			var query = nulls == null
				? t.Unpivot(
					(row, quarter, m1, m2, m3) => new { row.Id, Quarter = quarter, M1 = m1, M2 = m2, M3 = m3 },
					("Q1", x => x.Jan, x => x.Feb, x => x.Mar),
					("Q2", x => x.Apr, x => x.May, x => x.Jun))
				: t.Unpivot(
					nulls.Value,
					(row, quarter, m1, m2, m3) => new { row.Id, Quarter = quarter, M1 = m1, M2 = m2, M3 = m3 },
					("Q1", x => x.Jan, x => x.Feb, x => x.Mar),
					("Q2", x => x.Apr, x => x.May, x => x.Jun));

			var expected = nulls == UnpivotNulls.IncludeNulls
				? new (int, string, decimal?, decimal?, decimal?)[] { (1, "Q1", 10m, 20m, 30m), (1, "Q2", null, null, null), (2, "Q1", null, 5m, null), (2, "Q2", null, null, null) }
				: new (int, string, decimal?, decimal?, decimal?)[] { (1, "Q1", 10m, 20m, 30m), (2, "Q1", null, 5m, null) };

			query
				.ToArray()
				.Select(r => (r.Id, r.Quarter, r.M1, r.M2, r.M3))
				.OrderBy(r => r.Id)
				.ThenBy(r => r.Quarter, StringComparer.Ordinal)
				.ToArray()
				.ShouldBe(expected);
		}

		/// <summary>
		/// The two-value overload written inline in a sub-query, with <see cref="UnpivotNulls"/> captured: each value is
		/// its own query, not a cache hit on the other.
		/// </summary>
		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void UnpivotMultiValueInlineReadsCapturedNulls([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(MonthlySales.WithNullGroups);

			// An expression tree cannot hold a tuple literal, so inline the groups are a captured array.
			var groups = new (string, Expression<Func<MonthlySales, decimal?>>, Expression<Func<MonthlySales, decimal?>>)[]
			{
				("H1", x => x.Jan, x => x.Feb),
				("H2", x => x.Apr, x => x.May),
			};

			int[] IdsWithASecondHalf(UnpivotNulls nulls) =>
				(from p in t
				 where t
					.Unpivot(nulls, (r, half, a, b) => new { r.Id, Half = half, A = a, B = b }, groups)
					.Any(u => u.Id == p.Id && u.Half == "H2")
				 select p.Id)
				.ToArray()
				.OrderBy(id => id)
				.ToArray();

			IdsWithASecondHalf(UnpivotNulls.ExcludeNulls)
				.ShouldBeEmpty();
			IdsWithASecondHalf(UnpivotNulls.IncludeNulls)
				.ShouldBe(new[] { 1, 2 });
			IdsWithASecondHalf(UnpivotNulls.ExcludeNulls)
				.ShouldBeEmpty();
		}

		[Table]
		sealed class AliasedQuarterly
		{
			[PrimaryKey(Configuration = ProviderName.Ydb)]
			[Column]            public int      Id { get; set; }
			[Column("Q_ONE")]   public decimal? Q1 { get; set; }
			[Column("Q_TWO")]   public decimal? Q2 { get; set; }

			public static readonly AliasedQuarterly[] Data =
			{
				new() { Id = 1, Q1 = 10m, Q2 = 20m },
			};
		}

		/// <summary>
		/// The name column carries the physical column name, so a renamed member reads as its column name rather
		/// than as the member it was written with.
		/// </summary>
		[Test]
		public void UnpivotNameColumnUsesPhysicalName([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(AliasedQuarterly.Data);

			var result = t
				.Unpivot((row, name, value) => new { row.Id, Name = name, Value = value }, x => x.Q1, x => x.Q2)
				.OrderBy(r => r.Name)
				.ToArray();

			result.Length.ShouldBe(2);
			result[0].Name.ShouldBe("Q_ONE");
			result[0].Value.ShouldBe(10m);
			result[1].Name.ShouldBe("Q_TWO");
			result[1].Value.ShouldBe(20m);
		}

		sealed class AmountHolder
		{
			public decimal? Amount { get; set; }
		}

		[Table]
		[Column("SHIP_AMT", "Ship.Amount")]
		[Column("BILL_AMT", "Bill.Amount")]
		sealed class NestedAmounts
		{
			[PrimaryKey(Configuration = ProviderName.Ydb)]
			[Column]             public int          Id     { get; set; }
			[Column("ROOT_AMT")] public decimal?     Amount { get; set; }
			                     public AmountHolder Ship   { get; set; } = null!;
			                     public AmountHolder Bill   { get; set; } = null!;

			public static readonly NestedAmounts[] Data =
			{
				new() { Id = 1, Amount = 10m, Ship = new() { Amount = 20m }, Bill = new() { Amount = 30m } },
			};
		}

		/// <summary>
		/// A nested member reads as its own column's physical name, not as a root member sharing its leaf name.
		/// </summary>
		[Test]
		public void UnpivotNameColumnUsesTheNestedColumnsName([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(NestedAmounts.Data);

			var result = t
				.Unpivot((row, name, value) => new { row.Id, Name = name, Value = value }, x => x.Amount, x => x.Ship.Amount, x => x.Bill.Amount)
				.ToArray()
				.OrderBy(r => r.Value)
				.Select(r => (r.Name, r.Value));

			result.ShouldBe(new (string, decimal?)[] { ("ROOT_AMT", 10m), ("SHIP_AMT", 20m), ("BILL_AMT", 30m) });
		}

		/// <summary>
		/// A member of a projected object has no column of its own in the source's mapping, so it reads as its member
		/// name rather than as the path that reaches it.
		/// </summary>
		[Test]
		public void UnpivotNameColumnOfAProjectedMemberUsesTheMemberName([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			var result = t
				.Select(x => new { x.Id, Inner = new { x.Q1, x.Q2 } })
				.Unpivot((row, name, value) => new { row.Id, Name = name, Value = value }, x => x.Inner.Q1, x => x.Inner.Q2)
				.ToArray()
				.Where(r => r.Id == 1)
				.OrderBy(r => r.Name, StringComparer.Ordinal)
				.Select(r => (r.Name, r.Value));

			result.ShouldBe(new (string, decimal?)[] { ("Q1", 10m), ("Q2", 20m) });
		}

		/// <summary>
		/// A table captured before a <c>UseMappingSchema</c> scope keeps the schema it was created with - the
		/// contract <c>UseMappingSchemaTests.Test2</c> pins. The name column therefore has to be resolved through
		/// the source sequence's schema: taking it from the context's labels the value with a column name the
		/// query never reads.
		/// </summary>
		[Test]
		public void UnpivotNameColumnUsesTheSourcesSchema([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			var renaming = new FluentMappingBuilder(new MappingSchema())
				.Entity<QuarterlySales>()
					.Property(e => e.Q1)
						.HasColumnName("Q_RENAMED")
				.Build()
				.MappingSchema;

			using (db.UseMappingSchema(renaming))
			{
				var result = t
					.Unpivot((row, name, value) => new { row.Id, Name = name, Value = value }, x => x.Q1)
					.ToArray();

				result.Length.ShouldBe(2);
				result.ShouldAllBe(r => r.Name == "Q1");
			}
		}

		/// <summary>
		/// The multi-value overload used to pass its groups as a single array constant, which the query cache
		/// compares by reference - so every execution rebuilt the query. The groups now travel as a
		/// query-dependent name array plus quoted column lambdas, both of which compare by value.
		/// </summary>
		// Query-cache identity, independent of the provider: SQLite runs it without a server.
		[Test, QueryCacheTest]
		public void UnpivotMultiValueQueryCache([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(MonthlySales.Data);

			var probe = t.Unpivot(
				(row, quarter, m1, m2, m3) => new { row.Id, Quarter = quarter, M1 = m1, M2 = m2, M3 = m3 },
				("Q1", x => x.Jan, x => x.Feb, x => x.Mar));

			probe.ClearCache();
			var start = probe.GetCacheMissCount();

			for (var i = 0; i < 3; i++)
			{
				_ = t.Unpivot(
						(row, quarter, m1, m2, m3) => new { row.Id, Quarter = quarter, M1 = m1, M2 = m2, M3 = m3 },
						("Q1", x => x.Jan, x => x.Feb, x => x.Mar),
						("Q2", x => x.Apr, x => x.May, x => x.Jun))
					.ToSqlQuery();
			}

			(probe.GetCacheMissCount() - start)
				.ShouldBe(1, "the same groups must reuse the compiled query");

			// A different group name is a different query - the names must discriminate.
			_ = t.Unpivot(
					(row, quarter, m1, m2, m3) => new { row.Id, Quarter = quarter, M1 = m1, M2 = m2, M3 = m3 },
					("Q1", x => x.Jan, x => x.Feb, x => x.Mar),
					("Q3", x => x.Apr, x => x.May, x => x.Jun))
				.ToSqlQuery();

			(probe.GetCacheMissCount() - start)
				.ShouldBe(2);
		}

		/// <summary>A compiled query reads an inline unpivot's column names from its argument, per call.</summary>
		// Compiled-query build identity, independent of the provider: SQLite runs it without a server.
		[Test]
		public void CompiledUnpivotReadsItsColumnNames([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			var byNames = CompiledQuery.Compile((IDataContext dc, string[] names) =>
				dc.GetTable<QuarterlySales>()
					.Unpivot((QuarterlySales row, string name, decimal? value) => new { row.Id, Name = name, Value = value }, names));

			byNames(db, ["Q1"])
				.ToList()
				.Select(r => (r.Id, r.Name, r.Value))
				.OrderBy(r => r.Id)
				.ShouldBe(new (int, string, decimal?)[] { (1, "Q1", 10m), (2, "Q1", 5m) });

			byNames(db, ["Q4", "Q2"])
				.ToList()
				.Select(r => (r.Id, r.Name, r.Value))
				.OrderBy(r => r.Id)
				.ShouldBe(new (int, string, decimal?)[] { (1, "Q2", 20m), (2, "Q4", 25m) });

			byNames(db, ["Q1"])
				.ToList()
				.Select(r => (r.Id, r.Name, r.Value))
				.OrderBy(r => r.Id)
				.ShouldBe(new (int, string, decimal?)[] { (1, "Q1", 10m), (2, "Q1", 5m) });
		}

		/// <summary>A compiled query reads an inline unpivot's NULL handling from its argument, per call.</summary>
		// Compiled-query build identity, independent of the provider: SQLite runs it without a server.
		[Test]
		public void CompiledUnpivotReadsItsNullHandling([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			var byNulls = CompiledQuery.Compile((IDataContext dc, UnpivotNulls nulls) =>
				dc.GetTable<QuarterlySales>()
					.Unpivot(nulls, (row, name, value) => new { row.Id, Name = name, Value = value }, x => x.Q4));

			byNulls(db, UnpivotNulls.ExcludeNulls)
				.ToList()
				.Count
				.ShouldBe(1);

			byNulls(db, UnpivotNulls.IncludeNulls)
				.ToList()
				.Count
				.ShouldBe(2);

			byNulls(db, UnpivotNulls.ExcludeNulls)
				.ToList()
				.Count
				.ShouldBe(1);
		}

		/// <summary>
		/// A compiled query reads the NULL handling of every inline overload that takes it from its argument, per call: the
		/// name overload and both column-group overloads.
		/// </summary>
		// Compiled-query build identity, independent of the provider: SQLite runs it without a server.
		[Test]
		public void CompiledUnpivotReadsItsNullHandlingOnEveryOverload([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var q  = db.CreateLocalTable(QuarterlySales.Data);
			using var m  = db.CreateLocalTable(MonthlySales.WithNullGroups);

			var byNames = CompiledQuery.Compile((IDataContext dc, UnpivotNulls nulls) =>
				dc.GetTable<QuarterlySales>()
					.Unpivot(nulls, (QuarterlySales row, string name, decimal? value) => new { row.Id, Name = name, Value = value }, "Q4"));

			var groups2 = new (string, Expression<Func<MonthlySales, decimal?>>, Expression<Func<MonthlySales, decimal?>>)[]
			{
				("H2", x => x.Apr, x => x.May),
			};

			var byPairs = CompiledQuery.Compile((IDataContext dc, UnpivotNulls nulls) =>
				dc.GetTable<MonthlySales>()
					.Unpivot(nulls, (r, half, a, b) => new { r.Id, Half = half, A = a, B = b }, groups2));

			var groups3 = new (string, Expression<Func<MonthlySales, decimal?>>, Expression<Func<MonthlySales, decimal?>>, Expression<Func<MonthlySales, decimal?>>)[]
			{
				("H2", x => x.Apr, x => x.May, x => x.Jun),
			};

			var byTriples = CompiledQuery.Compile((IDataContext dc, UnpivotNulls nulls) =>
				dc.GetTable<MonthlySales>()
					.Unpivot(nulls, (r, half, a, b, c) => new { r.Id, Half = half, A = a, B = b, C = c }, groups3));

			foreach (var nulls in new[] { UnpivotNulls.ExcludeNulls, UnpivotNulls.IncludeNulls, UnpivotNulls.ExcludeNulls })
			{
				var keep = nulls == UnpivotNulls.IncludeNulls;

				byNames(db, nulls)
					.ToList()
					.Count
					.ShouldBe(keep ? 2 : 1);
				byPairs(db, nulls)
					.ToList()
					.Count
					.ShouldBe(keep ? 2 : 0);
				byTriples(db, nulls)
					.ToList()
					.Count
					.ShouldBe(keep ? 2 : 0);
			}
		}

		/// <summary>A compiled query cannot pass an unpivot's column groups, which are read when the query is built.</summary>
		// Call-site guard: throws while the query is built, before any SQL.
		[Test]
		public void CompiledUnpivotCannotReadItsColumnGroups([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(MonthlySales.WithNullGroups);

			var byGroups = CompiledQuery.Compile((IDataContext dc, (string, Expression<Func<MonthlySales, decimal?>>, Expression<Func<MonthlySales, decimal?>>)[] groups) =>
				dc.GetTable<MonthlySales>()
					.Unpivot((r, half, a, b) => new { r.Id, Half = half, A = a, B = b }, groups));

			var argument = new (string, Expression<Func<MonthlySales, decimal?>>, Expression<Func<MonthlySales, decimal?>>)[]
			{
				("H1", x => x.Jan, x => x.Feb),
			};

			Assert.That(
				() => byGroups(db, argument)
					.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.Pivot.Error_UnpivotReadsCompiledArgument));
		}

		/// <summary>A compiled query cannot pass an unpivot's column selectors, which are read when the query is built.</summary>
		// Call-site guard: throws while the query is built, before any SQL.
		[Test]
		public void CompiledUnpivotCannotReadItsColumnSelectors([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(QuarterlySales.Data);

			var byColumns = CompiledQuery.Compile((IDataContext dc, Expression<Func<QuarterlySales, decimal?>>[] columns) =>
				dc.GetTable<QuarterlySales>()
					.Unpivot((row, name, value) => new { row.Id, Name = name, Value = value }, x => x.Q1, columns));

			Assert.That(
				() => byColumns(db, new Expression<Func<QuarterlySales, decimal?>>[] { x => x.Q2 })
					.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.Pivot.Error_UnpivotReadsCompiledArgument));
		}
	}
}
