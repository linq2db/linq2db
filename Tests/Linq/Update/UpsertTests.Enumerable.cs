using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.xUpdate
{
	/// <summary>
	/// End-to-end Upsert scenarios for the bulk overload
	/// <c>Upsert&lt;T&gt;(ITable&lt;T&gt;, IEnumerable&lt;T&gt;, configure)</c>.
	/// Sources are client-side lists / arrays; the builder lowers to MERGE.
	/// </summary>
	public partial class UpsertTests
	{
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException),
			TestProvName.AllSapHana, TestProvName.AllSqlServer2005, TestProvName.AllSQLite, TestProvName.AllPostgreSQL14Minus,
			TestProvName.AllMySql, TestProvName.AllSqlCe, TestProvName.AllAccess,
			ErrorMessage = ErrorHelper.Error_Upsert_MergeLowering_NotSupported)]
		public void Enumerable_Upsert([InsertOrUpdateDataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new UpsertRow { Id = 1, Name = "old", Version = 1 } });

			var payload = new[]
			{
				new UpsertRow { Id = 1, Name = "one", Version = 2 },   // update existing
				new UpsertRow { Id = 2, Name = "two", Version = 1 },   // insert new
			};

			table.Upsert(payload, u => u.Match((t, s) => t.Id == s.Id));

			var rows = table.OrderBy(r => r.Id).ToArray();
			rows.Length .ShouldBe(2);
			rows[0].Name.ShouldBe("one");
			rows[1].Name.ShouldBe("two");
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException),
			TestProvName.AllSapHana, TestProvName.AllSqlServer2005, TestProvName.AllSQLite, TestProvName.AllPostgreSQL14Minus,
			TestProvName.AllMySql, TestProvName.AllSqlCe, TestProvName.AllAccess,
			ErrorMessage = ErrorHelper.Error_Upsert_MergeLowering_NotSupported)]
		public void Enumerable_Update_Set_UsesBothTargetAndSource([InsertOrUpdateDataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new UpsertRow { Id = 1, Name = "seed", Version = 10 } });

			var payload = new[]
			{
				new UpsertRow { Id = 1, Name = "inc", Version = 3  }, // update: 10 + 3 = 13
				new UpsertRow { Id = 2, Name = "new", Version = 7  }, // insert: just 7
			};

			// UPDATE setter references BOTH target and source — exercises the (t, s) Set overload
			// through the bulk-MERGE path.
			table.Upsert(payload, u => u
				.Match((t, s) => t.Id == s.Id)
				.Update(v => v.Set(x => x.Version, (t, s) => t.Version + s.Version)));

			var rows = table.OrderBy(r => r.Id).ToArray();
			rows.Length    .ShouldBe(2);
			rows[0].Version.ShouldBe(13);
			rows[1].Version.ShouldBe(7);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException),
			TestProvName.AllSapHana, TestProvName.AllSqlServer2005, TestProvName.AllSQLite, TestProvName.AllPostgreSQL14Minus,
			TestProvName.AllMySql, TestProvName.AllSqlCe, TestProvName.AllAccess,
			ErrorMessage = ErrorHelper.Error_Upsert_MergeLowering_NotSupported)]
		public async Task Enumerable_Async_Upsert([InsertOrUpdateDataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new UpsertRow { Id = 1, Name = "old", Version = 1 } });

			var payload = new[]
			{
				new UpsertRow { Id = 1, Name = "one", Version = 2 },
				new UpsertRow { Id = 2, Name = "two", Version = 1 },
			};

			await table.UpsertAsync(payload, u => u.Match((t, s) => t.Id == s.Id));

			var rows = table.OrderBy(r => r.Id).ToArray();
			rows.Length .ShouldBe(2);
			rows[0].Name.ShouldBe("one");
			rows[1].Name.ShouldBe("two");
		}

		[Table("UpsertDynamicSource")]
		sealed class UpsertDynamicSource
		{
			[PrimaryKey]          public int                         Id     { get; set; }
			[DynamicColumnsStore] public Dictionary<string, object?> Values { get; set; } = new();
		}

		// The same table with real members: shows what is stored, a converted value included.
		[Table("UpsertDynamicSource")]
		sealed class UpsertDynamicSourceStored
		{
			[PrimaryKey] public int     Id       { get; set; }
			[Column]     public int     Number   { get; set; }
			[Column]     public int?    Optional { get; set; }
			[Column]     public string? Code     { get; set; }
		}

		static MappingSchema ConfigureUpsertDynamicSourceSchema()
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<UpsertDynamicSource>()
					.Property(x => Sql.Property<int>(x, "Number"))
					.Property(x => Sql.Property<int?>(x, "Optional"))
					.Property(x => Sql.Property<string?>(x, "Code")).HasConversion(v => "#" + v, v => v.Substring(1))
				.Build();

			return ms;
		}

		static void AssertStored(ITable<UpsertDynamicSourceStored> stored, params (int Id, int Number, int? Optional, string? Code)[] expected)
		{
			var actual = stored
				.OrderBy(r => r.Id)
				.AsEnumerable()
				.Select(r => (r.Id, r.Number, r.Optional, r.Code))
				.ToArray();

			actual.ShouldBe(expected);
		}

		// The rows of the source are read before a provider writes the statement: one provider with MERGE is enough.
		[Test]
		public void Enumerable_DynamicColumns([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db     = GetDataContext(context, ConfigureUpsertDynamicSourceSchema());
			using var stored = db.CreateLocalTable(new[]
			{
				new UpsertDynamicSourceStored { Id = 1, Number = 7, Optional = 7, Code = "#old" },
				new UpsertDynamicSourceStored { Id = 2, Number = 7, Optional = 7, Code = "#old" },
			});

			var payload = new[]
			{
				new UpsertDynamicSource { Id = 1, Values = { ["Number"] = 10, ["Optional"] = 100, ["Code"] = "a" } },
				new UpsertDynamicSource { Id = 2 },
				new UpsertDynamicSource { Id = 3, Values = { ["Number"] = 30, ["Optional"] = null, ["Code"] = null } },
				new UpsertDynamicSource { Id = 4 },
			};

			var expected = new (int, int, int?, string?)[]
			{
				(1, 10, 100,  "#a"),
				(2, 0,  null, null),
				(3, 30, null, null),
				(4, 0,  null, null),
			};

			db
				.GetTable<UpsertDynamicSource>()
				.Upsert(payload, u => u);

			AssertStored(stored, expected);

			// Insert is the reference for a value that is not in the store
			stored.Delete();

			foreach (var item in payload)
				db.Insert(item);

			AssertStored(stored, expected);
		}

		// Match by another column than the key turns the upsert of one row into MERGE. Its source is read before a provider
		// writes the statement: one provider with MERGE is enough.
		[Test]
		public void Single_AsMerge_DynamicColumns([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db     = GetDataContext(context, ConfigureUpsertDynamicSourceSchema());
			using var stored = db.CreateLocalTable(new[]
			{
				new UpsertDynamicSourceStored { Id = 1, Number = 10, Optional = 7, Code = "#old" },
			});

			var table = db.GetTable<UpsertDynamicSource>();

			table.Upsert(
				new UpsertDynamicSource { Id = 1, Values = { ["Number"] = 10, ["Optional"] = 100, ["Code"] = "a" } },
				u => u.Match((t, s) => Sql.Property<int>(t, "Number") == Sql.Property<int>(s, "Number")));

			if (db is DataConnection dc)
				dc.LastQuery!.ShouldContain("MERGE");

			table.Upsert(
				new UpsertDynamicSource { Id = 2, Values = { ["Number"] = 20 } },
				u => u.Match((t, s) => Sql.Property<int>(t, "Number") == Sql.Property<int>(s, "Number")));

			AssertStored(stored, (1, 10, 100, "#a"), (2, 20, null, null));
		}
	}
}
