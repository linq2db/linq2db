using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Linq;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.xUpdate
{
	/// <summary>
	/// End-to-end tests for the entity-builder Update overload
	/// <c>Update&lt;T&gt;(this ITable&lt;T&gt;, T item, Expression&lt;Func&lt;IEntityUpdateSpec&lt;T&gt;, IEntityUpdateSpec&lt;T&gt;&gt;&gt; configure)</c>
	/// and its async sibling. Match is by primary key.
	/// </summary>
	[TestFixture]
	public class EntityUpdateTests : TestBase
	{
		[Table("EntityUpdateTest")]
		public sealed class EntityRow
		{
			[PrimaryKey]                     public int       Id        { get; set; }
			[Column]                         public string    Name      { get; set; } = null!;
			[Column]                         public int       Version   { get; set; }
			[Column]                         public DateTime? UpdatedAt { get; set; }
			[Column]                         public string?   UpdatedBy { get; set; }
		}

		[Table("EntityUpdateTestNoPk")]
		public sealed class EntityRowNoPk
		{
			[Column] public int    Id   { get; set; }
			[Column] public string Name { get; set; } = null!;
		}

		static EntityRow Seed(int id = 1, string name = "seed", int version = 1)
			=> new() { Id = id, Name = name, Version = version };

		[Test]
		public void Bare([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { Seed() });

			table.Update(
				new EntityRow { Id = 1, Name = "updated", Version = 2 },
				b => b);

			var row = table.Single();
			row.Name   .ShouldBe("updated");
			row.Version.ShouldBe(2);
		}

		[Test]
		public void Set_ContextFree([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { Seed() });

			var stamp = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

			table.Update(
				new EntityRow { Id = 1, Name = "x", Version = 5 },
				b => b.Set(x => x.UpdatedAt, () => stamp));

			table.Single().UpdatedAt.ShouldBe(stamp);
		}

		[Test]
		public void Set_FromSource([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { Seed() });

			table.Update(
				new EntityRow { Id = 1, Name = "alice", Version = 1 },
				b => b.Set(x => x.UpdatedBy, s => s.Name));

			table.Single().UpdatedBy.ShouldBe("alice");
		}

		[Test]
		public void Set_FromTargetAndSource([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { Seed(version: 10) });

			// Add the source-row's Version to the target's Version: 10 + 3 = 13.
			table.Update(
				new EntityRow { Id = 1, Name = "n", Version = 3 },
				b => b.Set(x => x.Version, (t, s) => t.Version + s.Version));

			table.Single().Version.ShouldBe(13);
		}

		[Test]
		public void Ignore([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { Seed(name: "old", version: 1) });

			// Ignore Name — only Version updates, Name keeps its existing value.
			table.Update(
				new EntityRow { Id = 1, Name = "should-not-write", Version = 99 },
				b => b.Ignore(x => x.Name));

			var row = table.Single();
			row.Name   .ShouldBe("old");
			row.Version.ShouldBe(99);
		}

		[Test]
		public async Task Async_Update([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { Seed() });

			await table.UpdateAsync(
				new EntityRow { Id = 1, Name = "async", Version = 3 },
				b => b);

			table.Single().Name.ShouldBe("async");
		}

		// YDB excluded: it rejects keyless tables outright (CreateLocalTable fails before the Update under test runs).
		[Test]
		public void NoPrimaryKey_Throws([DataSources(TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new EntityRowNoPk { Id = 1, Name = "x" } });

			// Translator should refuse with a build-time error since the entity has no PK column.
			Action act = () => table.Update(new EntityRowNoPk { Id = 1, Name = "y" }, b => b);
			act.ShouldThrow<LinqToDBException>();
		}

		[Table("EntityUpdateNoDefaultCtorTest")]
		public sealed class EntityRowNoDefaultCtor
		{
			public EntityRowNoDefaultCtor(int id)
			{
				Id = id;
			}

			[PrimaryKey] public int    Id      { get; set; }
			[Column]     public string Name    { get; set; } = null!;
			[Column]     public int    Version { get; set; }
		}

		[Test]
		public void NoDefaultConstructor([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db    = GetDataContext(context);

			using var table = db.CreateLocalTable(new[]
			{
				new EntityRowNoDefaultCtor(1) { Name = "old1", Version = 1 },
				new EntityRowNoDefaultCtor(2) { Name = "old2", Version = 2 },
			});

			void Update(int id)
			{
				var item = new EntityRowNoDefaultCtor(id) { Name = $"new{id}", Version = id };

				table.Update(
					item,
					b => b.Set(x => x.Version, (t, s) => t.Version + s.Version));
			}

			Update(1);
			Update(2);

			var rows = table.OrderBy(r => r.Id).ToArray();
			rows.Length.ShouldBe(2);
			rows[0].Id     .ShouldBe(1);
			rows[0].Name   .ShouldBe("new1");
			rows[0].Version.ShouldBe(2);
			rows[1].Id     .ShouldBe(2);
			rows[1].Name   .ShouldBe("new2");
			rows[1].Version.ShouldBe(4);
		}

		/// <summary>
		/// Verifies that two consecutive entity-builder Updates with different <c>item</c> values
		/// on the same <see cref="DataContext"/> share the cached query plan — i.e. the second
		/// call does NOT trigger a cache miss. If the entity's columns (including the PK used in
		/// the WHERE predicate) were inlined as SQL constants instead of parameters, the second
		/// call would generate different SQL and miss.
		/// </summary>
		[Test, QueryCacheTest]
		public void QueryCache_ParameterisesItemValues([DataSources] string context)
		{
			using var db    = GetDataContext(context);

			using var table = db.CreateLocalTable(new[]
			{
				new EntityRow { Id = 1, Name = "old1", Version = 1 },
				new EntityRow { Id = 2, Name = "old2", Version = 2 },
			});

			// Prime the cache (first invocation = miss).
			table.Update(
				new EntityRow { Id = 1, Name = "new1", Version = 5 },
				b => b.Set(x => x.Version, (t, s) => t.Version + s.Version));

			var missBefore = table.GetCacheMissCount();

			// Second update with DIFFERENT values on the SAME DataContext → same cache slot.
			table.Update(
				new EntityRow { Id = 2, Name = "new2", Version = 10 },
				b => b.Set(x => x.Version, (t, s) => t.Version + s.Version));

			table.GetCacheMissCount().ShouldBe(missBefore);

			var rows = table.OrderBy(r => r.Id).ToArray();
			rows.Length    .ShouldBe(2);
			rows[0].Id     .ShouldBe(1);
			rows[0].Name   .ShouldBe("new1");
			rows[0].Version.ShouldBe(1 + 5);
			rows[1].Id     .ShouldBe(2);
			rows[1].Name   .ShouldBe("new2");
			rows[1].Version.ShouldBe(2 + 10);
		}

		#region #3721 — dynamic / Sql.Property columns

		// Dynamic-column store mapped onto the physical EntityUpdateDynamicTest table; the "Name" column
		// is a dynamic (non-POCO) property reachable only through Sql.Property.
		[Table("EntityUpdateDynamicTest")]
		sealed class EntityUpdateDynamicStore
		{
			[PrimaryKey] public int Id { get; set; }

			[DynamicColumnsStore] public Dictionary<string, object> Values { get; set; } = new();
		}

		// Fixed-schema twin (same table name) used to materialise + seed the physical table.
		[Table("EntityUpdateDynamicTest")]
		sealed class EntityUpdateDynamicFullTable
		{
			[Column] public int     Id   { get; set; }
			[Column] public string? Name { get; set; }
		}

		static MappingSchema ConfigureEntityUpdateDynamicSchema()
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<EntityUpdateDynamicStore>()
					.HasPrimaryKey(e => e.Id)
					.DynamicColumnsStore(e => e.Values)
					.Property(x => Sql.Property<string?>(x, "Name"))
				.Build();

			return ms;
		}

		// #3721: update a dynamic / Sql.Property (non-POCO) column value through the entity-builder
		// Update .Set — match is by primary key. The .Set override now matches because BuildUpdateSetter
		// keys it on GetMemberAccessExpression (same Sql.Property form as the user selector); the value
		// (() => "dyn-update") is a client constant that parameterises normally.
		[Test]
		public void Update_Set_DynamicColumn([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db    = GetDataContext(context, ConfigureEntityUpdateDynamicSchema());
			using var table = db.CreateLocalTable(new[] { new EntityUpdateDynamicFullTable { Id = 1, Name = "seed" } });

			var store = db.GetTable<EntityUpdateDynamicStore>();

			store.Update(
				new EntityUpdateDynamicStore { Id = 1 },
				b => b.Set(x => Sql.Property<string?>(x, "Name"), () => "dyn-update"));

			store.Single(r => r.Id == 1).Values["Name"].ShouldBe("dyn-update");
		}

		// #3721: auto-derive a dynamic column value straight from the in-memory item's store dictionary
		// (no .Set override). The DynamicColumnInfo member-access parameter accessor is rewritten to the
		// store-aware getter by ParametersContext.BuildParameter. See Insert_AutoDerive_DynamicColumn.
		[Test]
		public void Update_AutoDerive_DynamicColumn([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db    = GetDataContext(context, ConfigureEntityUpdateDynamicSchema());
			using var table = db.CreateLocalTable(new[] { new EntityUpdateDynamicFullTable { Id = 1, Name = "seed" } });

			var store = db.GetTable<EntityUpdateDynamicStore>();

			var item = new EntityUpdateDynamicStore { Id = 1 };
			item.Values["Name"] = "auto-update";

			store.Update(item, b => b);

			store.Single(r => r.Id == 1).Values["Name"].ShouldBe("auto-update");
		}

		#endregion

		#region Nested complex-column setters

		sealed class EntityUpdateNestedName
		{
			public string? First { get; set; }
			public string? Last  { get; set; }
		}

		[Table("EntityUpdateNestedTest")]
		[Column("First", "Name.First")]
		[Column("Last",  "Name.Last")]
		sealed class EntityUpdateNestedRow
		{
			[PrimaryKey] public int                    Id   { get; set; }
			             public EntityUpdateNestedName Name { get; set; } = null!;
		}

		// Nested complex-column .Set on entity Update (match by PK). Name.First comes from .Set;
		// Name.Last is auto-derived from the item. EntitySetterBuilder groups nested columns into a
		// MemberMemberBinding so the leaf binds on its own sub-object type, not (invalidly) on the root.
		[Test]
		public void Update_NestedColumn([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db    = GetDataContext(context);

			using var table = db.CreateLocalTable(new[]
			{
				new EntityUpdateNestedRow { Id = 1, Name = new EntityUpdateNestedName { First = "old-first", Last = "old-last" } }
			});

			table.Update(
				new EntityUpdateNestedRow { Id = 1, Name = new EntityUpdateNestedName { First = "ignored", Last = "upd-last" } },
				b => b.Set(x => x.Name.First, () => "upd-first"));

			var row = table.Single();
			row.Name.First.ShouldBe("upd-first");
			row.Name.Last .ShouldBe("upd-last");
		}

		#endregion

		static MappingSchema BuildSchema<T>(bool hasTriggers, Action<EntityMappingBuilder<T>>? configure = null)
		{
			var ms      = new MappingSchema();
			var builder = new FluentMappingBuilder(ms);
			var entity  = builder.Entity<T>();

			entity.HasTriggers(hasTriggers);
			configure?.Invoke(entity);
			builder.Build();

			return ms;
		}

		static string Message(string format, params object[] args) => string.Format(CultureInfo.InvariantCulture, format, args);

		static void AssertRefused(SaveQueriesInterceptor queries, Func<int> update, string message)
		{
			queries.Queries.Clear();

			Assert.That(() => update(), Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(message));

			queries.Queries.ShouldBeEmpty();
		}

		[Table("EntityUpdateVersion")]
		sealed class VersionRow
		{
			[PrimaryKey]                                                    public int     Id       { get; set; }
			[Column(Length = 50)]                                           public string? Name     { get; set; }
			[Column, OptimisticLockProperty(VersionBehavior.AutoIncrement)] public int     Version  { get; set; }
			[NotColumn]                                                     public int     Unmapped { get; set; }
		}

		static VersionRow[] VersionData(int version) => [new() { Id = 1, Name = "row", Version = version }];

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5650")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.Error_EntityUpdate_NotSupported)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_EntityUpdate_RowCountRequired,
			AlsoWhenParameter = "hasTriggers", AlsoWhenValue = true)]
		public void FetchCopiesUpdatedValue([DataSources] string context, [Values] bool hasTriggers)
		{
			using var db    = GetDataContext(context, BuildSchema<VersionRow>(hasTriggers));
			using var table = db.CreateLocalTable(VersionData(10));

			var item = new VersionRow { Id = 1, Name = "item", Version = 3 };

			var affected = table.Update(item, b => b
				.Ignore(x => x.Name)
				.Set(x => x.Version, (t, s) => t.Version + s.Version)
				.Fetch(x => x.Version));

			affected.ShouldBe(1);
			item.Version.ShouldBe(13);
			item.Name.ShouldBe("item", "only the fetched column is copied");

			var row = table.Single();

			row.Version.ShouldBe(13);
			row.Name.ShouldBe("row");
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.Error_EntityUpdate_NotSupported)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_EntityUpdate_RowCountRequired,
			AlsoWhenParameter = "hasTriggers", AlsoWhenValue = true)]
		public async Task FetchCopiesUpdatedValueAsync([DataSources] string context, [Values] bool hasTriggers)
		{
			using var db    = GetDataContext(context, BuildSchema<VersionRow>(hasTriggers));
			using var table = db.CreateLocalTable(VersionData(10));

			var item = new VersionRow { Id = 1, Name = "item", Version = 3 };

			var affected = await table.UpdateAsync(item, b => b
				.Ignore(x => x.Name)
				.Set(x => x.Version, (t, s) => t.Version + s.Version)
				.Fetch(x => x.Version));

			affected.ShouldBe(1);
			item.Version.ShouldBe(13);
			item.Name.ShouldBe("item", "only the fetched column is copied");

			var row = table.Single();

			row.Version.ShouldBe(13);
			row.Name.ShouldBe("row");
		}

		// SQL Server returns updated rows and MariaDB reads them back; DataContext may use another connection for each command.
		[Test]
		public void FetchThroughDataContext([IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllMariaDB)] string context, [Values] bool hasTriggers)
		{
			using var setup = GetDataConnection(context);
			using var table = setup.CreateLocalTable(VersionData(5));

			using var db    = new DataContext(new DataOptions()
				.UseConfiguration(context)
				.UseMappingSchema(BuildSchema<VersionRow>(hasTriggers)));

			var item = new VersionRow { Id = 1, Name = "item", Version = 5 };

			db
				.GetTable<VersionRow>()
				.Update(item, b => b
					.UseConcurrencyField(x => x.Version)
					.Fetch(x => x.Version));

			item.Version.ShouldBe(6);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.Error_EntityUpdate_NotSupported)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_EntityUpdate_RowCountRequired,
			AlsoWhenParameter = "hasTriggers", AlsoWhenValue = true)]
		public async Task FetchWithoutUpdatedRowKeepsItem([DataSources] string context, [Values] bool hasTriggers, [Values] bool isAsync)
		{
			var queries = new SaveQueriesInterceptor();

			using var db    = GetDataContext(context, BuildSchema<VersionRow>(hasTriggers), interceptor: queries);
			using var table = db.CreateLocalTable(VersionData(10));

			var item = new VersionRow { Id = 2, Name = "item", Version = 3 };

			queries.Queries.Clear();

			var affected = isAsync
				? await table.UpdateAsync(item, b => b.Fetch(x => x.Version))
				: table.Update(item, b => b.Fetch(x => x.Version));

			affected.ShouldBe(0);
			item.Version.ShouldBe(3);
			queries.Queries.Count.ShouldBe(1, "nothing to read back");
		}

		// SQLite writes RETURNING and SQL Server OUTPUT; every other provider that returns updated rows writes RETURNING.
		[Test]
		public void FetchReturnsOnlyFetchedColumns([IncludeDataSources(true, ProviderName.SQLiteMS, TestProvName.AllSqlServer)] string context)
		{
			var queries = new SaveQueriesInterceptor();

			using var db    = GetDataContext(context, interceptor: queries);
			using var table = db.CreateLocalTable(VersionData(10));

			var item = new VersionRow { Id = 1, Name = "item", Version = 3 };

			queries.Queries.Clear();
			table.Update(item, b => b.Fetch(x => x.Version));

			var sql    = queries.Queries.ShouldHaveSingleItem();

			var output = context.IsAnyOf(TestProvName.AllSqlServer)
				? sql[sql.IndexOf("OUTPUT", StringComparison.Ordinal)..sql.IndexOf("WHERE", StringComparison.Ordinal)]
				: sql[sql.IndexOf("RETURNING", StringComparison.Ordinal)..];

			output.ShouldContain("[Version]");
			output.ShouldNotContain("[Name]");
		}

		// SQLite reads back because of the mapping, MySQL because it cannot return updated rows.
		[Test]
		public void FetchReadsBackByPrimaryKey([IncludeDataSources(true, ProviderName.SQLiteMS, TestProvName.AllMySql)] string context)
		{
			var queries = new SaveQueriesInterceptor();

			using var db    = GetDataContext(context, BuildSchema<VersionRow>(true), interceptor: queries);
			using var table = db.CreateLocalTable(VersionData(5));

			var item = new VersionRow { Id = 1, Name = "item", Version = 5 };

			queries.Queries.Clear();

			table.Update(item, b => b
				.UseConcurrencyField(x => x.Version)
				.Fetch(x => x.Version));

			item.Version.ShouldBe(6);

			queries.Queries.Count.ShouldBe(2);
			queries.Queries[0].ShouldStartWith("UPDATE");
			queries.Queries[1].ShouldStartWith("SELECT");

			var condition = queries.Queries[1][queries.Queries[1].IndexOf("WHERE", StringComparison.Ordinal)..];

			condition.ShouldContain("Id");
			condition.ShouldNotContain("Version", Case.Sensitive, "the guard holds the old token");
		}

		// SQL Server rejects OUTPUT on a table with triggers, SQLite returns the value from before the trigger.
		[Test]
		public void FetchReadsTriggerValue([IncludeDataSources(ProviderName.SQLiteMS, TestProvName.AllSqlServer)] string context)
		{
			using var db    = GetDataConnection(context, BuildSchema<VersionRow>(true));
			using var table = db.CreateLocalTable(VersionData(10));

			db.Execute(context.IsAnyOf(TestProvName.AllSqlServer)
				? """
					CREATE TRIGGER TR_EntityUpdateVersion ON EntityUpdateVersion AFTER UPDATE AS
					BEGIN
						SET NOCOUNT ON;
						UPDATE t SET Version = 777 FROM EntityUpdateVersion t INNER JOIN inserted i ON i.Id = t.Id WHERE t.Version <> 777;
					END
					"""
				: """
					CREATE TRIGGER TR_EntityUpdateVersion AFTER UPDATE ON EntityUpdateVersion
					BEGIN
						UPDATE EntityUpdateVersion SET Version = 777 WHERE Id = NEW.Id;
					END
					""");

			var item     = new VersionRow { Id = 1, Name = "item", Version = 3 };
			var affected = table.Update(item, b => b.Fetch(x => x.Version));

			affected.ShouldBe(1);
			item.Version.ShouldBe(777);
		}

		// The trigger's own rows are added to the affected-rows count, so it must write none for a failed guard.
		[Test]
		public void GuardWithTriggerThatReportsRows([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db    = GetDataConnection(context, BuildSchema<VersionRow>(true));
			using var table = db.CreateLocalTable(VersionData(5));

			db.Execute(
				"""
				CREATE TRIGGER TR_EntityUpdateVersion ON EntityUpdateVersion AFTER UPDATE AS
				BEGIN
					DECLARE @log TABLE (Id int);
					INSERT INTO @log SELECT Id FROM inserted;
				END
				""");

			var stale = new VersionRow { Id = 1, Name = "stale", Version = 99 };

			Assert.That(
				() => table.Update(stale, b => b
					.UseConcurrencyField(x => x.Version)
					.Fetch(x => x.Version)),
				Throws.TypeOf<LinqToDBConcurrencyException>());

			stale.Version.ShouldBe(99);

			var item = new VersionRow { Id = 1, Name = "item", Version = 5 };

			var affected = table.Update(item, b => b
				.UseConcurrencyField(x => x.Version)
				.Fetch(x => x.Version));

			affected.ShouldBe(2, "the updated row and the row written by the trigger");
			item.Version.ShouldBe(6);
		}

		// SQLite and PostgreSQL run both statement shapes; the projection is the same for every provider.
		[Test]
		public void FetchNestedColumn([IncludeDataSources(true, ProviderName.SQLiteMS, TestProvName.AllPostgreSQL)] string context, [Values] bool hasTriggers)
		{
			using var db    = GetDataContext(context, BuildSchema<EntityUpdateNestedRow>(hasTriggers));

			using var table = db.CreateLocalTable(new[]
			{
				new EntityUpdateNestedRow { Id = 1, Name = new EntityUpdateNestedName { First = "first", Last = "last" } }
			});

			var item = new EntityUpdateNestedRow { Id = 1, Name = new EntityUpdateNestedName { First = "stale", Last = "item" } };

			table.Update(item, b => b
				.Ignore(x => x.Name.First)
				.Fetch(x => x.Name.First));

			item.Name.First.ShouldBe("first");
			item.Name.Last .ShouldBe("item");
		}

		// SQLite and PostgreSQL run both statement shapes; the projection is the same for every provider.
		[Test]
		public void FetchNestedColumnCreatesParent([IncludeDataSources(true, ProviderName.SQLiteMS, TestProvName.AllPostgreSQL)] string context, [Values] bool hasTriggers)
		{
			using var db    = GetDataContext(context, BuildSchema<EntityUpdateNestedRowWithValue>(hasTriggers));

			using var table = db.CreateLocalTable(new[]
			{
				new EntityUpdateNestedRowWithValue { Id = 1, Value = 1, Name = new EntityUpdateNestedName { First = "first", Last = "last" } }
			});

			var item = new EntityUpdateNestedRowWithValue { Id = 1, Value = 2 };

			table.Update(item, b => b
				.Ignore(x => x.Name!.First)
				.Ignore(x => x.Name!.Last)
				.Fetch(x => x.Name!.First));

			var name = item.Name.ShouldNotBeNull();

			name.First.ShouldBe("first");
			name.Last .ShouldBeNull();
		}

		[Table("EntityUpdateNestedV")]
		[Column("First", "Name.First")]
		[Column("Last",  "Name.Last")]
		sealed class EntityUpdateNestedRowWithValue
		{
			[PrimaryKey] public int                     Id    { get; set; }
			[Column]     public int                     Value { get; set; }
			             public EntityUpdateNestedName? Name  { get; set; }
		}

		[Table("EntityUpdateDyn")]
		sealed class DynamicRow
		{
			[PrimaryKey]          public int                         Id     { get; set; }
			[Column]              public int                         Value  { get; set; }
			[DynamicColumnsStore] public Dictionary<string, object?> Values { get; set; } = new();
		}

		[Table("EntityUpdateDyn")]
		sealed class DynamicRowWithoutStore
		{
			[PrimaryKey] public int Id    { get; set; }
			[Column]     public int Value { get; set; }
		}

		[Table("EntityUpdateDyn")]
		sealed class DynamicRowTable
		{
			[PrimaryKey]          public int     Id    { get; set; }
			[Column]              public int     Value { get; set; }
			[Column(Length = 50)] public string? Name  { get; set; }
			[Column]              public int     Token { get; set; }
		}

		static DynamicRowTable[] DynamicData() => [new() { Id = 1, Value = 1, Name = "row", Token = 5 }];

		// SQLite runs both statement shapes; the projection is the same for every provider.
		[Test]
		public void FetchDynamicColumn([IncludeDataSources(true, ProviderName.SQLiteMS)] string context, [Values] bool hasTriggers)
		{
			using var db    = GetDataContext(context, BuildSchema<DynamicRow>(hasTriggers, e => e.Property(x => Sql.Property<string?>(x, "Name"))));
			using var table = db.CreateLocalTable(DynamicData());

			var item = new DynamicRow { Id = 1, Value = 2 };

			db
				.GetTable<DynamicRow>()
				.Update(item, b => b
					.Ignore(x => Sql.Property<string?>(x, "Name"))
					.Fetch(x => Sql.Property<string?>(x, "Name")));

			item.Values["Name"].ShouldBe("row");
		}

		// SQLite only: the call is refused before any SQL is built.
		[Test]
		public void FetchDynamicColumnWithoutStoreThrows([IncludeDataSources(true, ProviderName.SQLiteMS)] string context, [Values] bool hasTriggers)
		{
			var queries = new SaveQueriesInterceptor();

			using var db    = GetDataContext(context, BuildSchema<DynamicRowWithoutStore>(hasTriggers, e => e.Property(x => Sql.Property<string?>(x, "Name"))), interceptor: queries);
			using var table = db.CreateLocalTable(DynamicData());

			queries.Queries.Clear();

			Assert.That(
				() => db
					.GetTable<DynamicRowWithoutStore>()
					.Update(new DynamicRowWithoutStore { Id = 1, Value = 2 }, b => b
						.Ignore(x => Sql.Property<string?>(x, "Name"))
						.Fetch(x => Sql.Property<string?>(x, "Name"))),
				Throws.TypeOf<InvalidOperationException>().With.Message.Contains("has no dynamic column setter"));

			queries.Queries.ShouldBeEmpty();

			var row = table.Single();

			row.Value.ShouldBe(1);
		}

		// Parameters are declared in the reverse of the column order, and Name rejects a missing value.
		[Table("EntityUpdateCtor")]
		sealed class ConstructorRow
		{
			public ConstructorRow(int second, int first, string name, int id)
			{
				Second = second;
				First  = first;
				Name   = name ?? throw new ArgumentNullException(nameof(name));
				Id     = id;
			}

			[PrimaryKey]          public int    Id     { get; }
			[Column(Length = 50)] public string Name   { get; }
			[Column]              public int    First  { get; set; }
			[Column]              public int    Second { get; set; }
			[Column]              public int    Value  { get; set; }
		}

		// SQLite, SQL Server and PostgreSQL return updated rows, so without HasTriggers only the class makes them read back.
		[Test]
		public void FetchIntoClassWithoutDefaultConstructor(
			[IncludeDataSources(true, ProviderName.SQLiteMS, TestProvName.AllSqlServer, TestProvName.AllPostgreSQL)] string context,
			[Values] bool hasTriggers)
		{
			using var db    = GetDataContext(context, BuildSchema<ConstructorRow>(hasTriggers));
			using var table = db.CreateLocalTable(new[] { new ConstructorRow(second: 20, first: 10, name: "row", id: 1) });

			var item = new ConstructorRow(second: 2, first: 1, name: "item", id: 1) { Value = 5 };

			var affected = table.Update(item, b => b
				.Ignore(x => x.Name)
				.Ignore(x => x.First)
				.Ignore(x => x.Second)
				.Fetch(x => x.First)
				.Fetch(x => x.Second));

			affected.ShouldBe(1);
			item.First .ShouldBe(10);
			item.Second.ShouldBe(20);
			item.Name  .ShouldBe("item");
		}

		[Table("EntityUpdateSkipFetch")]
		sealed class SkipOnFetchRow
		{
			[PrimaryKey]                                    public int     Id    { get; set; }
			[Column]                                        public int     Value { get; set; }
			[Column(Length = 50, SkipOnEntityFetch = true)] public string? Large { get; set; }
			[Column(Length = 50, SkipOnEntityFetch = true)] public string? Other { get; set; }
		}

		// SQLite runs both statement shapes; the projection is the same for every provider.
		[Test]
		public void FetchSkipOnEntityFetchColumn([IncludeDataSources(true, ProviderName.SQLiteMS)] string context, [Values] bool hasTriggers)
		{
			using var db    = GetDataContext(context, BuildSchema<SkipOnFetchRow>(hasTriggers));
			using var table = db.CreateLocalTable(new[] { new SkipOnFetchRow { Id = 1, Value = 1, Large = "large", Other = "other" } });

			var item = new SkipOnFetchRow { Id = 1, Value = 2, Large = "stale", Other = "item" };

			table.Update(item, b => b
				.Ignore(x => x.Large)
				.Fetch(x => x.Large));

			item.Large.ShouldBe("large");
			item.Other.ShouldBe("item");
		}

		[Table("EntityUpdateConverted")]
		sealed class ConvertedRow
		{
			[PrimaryKey] public int     Id      { get; set; }
			[Column]     public int     Value   { get; set; }
			[Column]     public Version Release { get; set; } = null!;
		}

		// SQLite and PostgreSQL run both statement shapes; the projection is the same for every provider.
		[Test]
		public void FetchConvertedColumn([IncludeDataSources(true, ProviderName.SQLiteMS, TestProvName.AllPostgreSQL)] string context, [Values] bool hasTriggers)
		{
			var ms = BuildSchema<ConvertedRow>(hasTriggers, e => e
				.Property(x => x.Release)
				.HasDataType(DataType.VarChar)
				.HasLength(20)
				.HasConversion(v => v.ToString(), s => Version.Parse(s)));

			using var db    = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(new[] { new ConvertedRow { Id = 1, Value = 1, Release = new Version(1, 2) } });

			var item = new ConvertedRow { Id = 1, Value = 2, Release = new Version(9, 9) };

			table.Update(item, b => b
				.Ignore(x => x.Release)
				.Fetch(x => x.Release));

			item.Release.ShouldBe(new Version(1, 2));
		}

		[Table("EntityUpdateDeleted")]
		sealed class SoftDeletedRow
		{
			[PrimaryKey] public int  Id        { get; set; }
			[Column]     public bool IsDeleted { get; set; }
			[Column]     public int  Version   { get; set; }
		}

		// SQLite runs both statement shapes; the projection is the same for every provider.
		[Test]
		public void FetchWhenUpdateHidesRowBehindFilter([IncludeDataSources(true, ProviderName.SQLiteMS)] string context, [Values] bool hasTriggers)
		{
			using var db    = GetDataContext(context, BuildSchema<SoftDeletedRow>(hasTriggers, e => e.HasQueryFilter(x => !x.IsDeleted)));
			using var table = db.CreateLocalTable(new[] { new SoftDeletedRow { Id = 1, Version = 10 } });

			var item = new SoftDeletedRow { Id = 1, IsDeleted = true, Version = 3 };

			table.Update(item, b => b
				.Set(x => x.Version, (t, s) => t.Version + s.Version)
				.Fetch(x => x.Version));

			item.Version.ShouldBe(13);
		}

		// SQLite runs both statement shapes; the projection is the same for every provider.
		[Test]
		public void FetchHonoursTableName([IncludeDataSources(true, ProviderName.SQLiteMS)] string context, [Values] bool hasTriggers)
		{
			using var db      = GetDataContext(context, BuildSchema<VersionRow>(hasTriggers));
			using var mapped  = db.CreateLocalTable(VersionData(500));
			using var renamed = db.CreateLocalTable("EntityUpdateRenamed", VersionData(10));

			var item = new VersionRow { Id = 1, Name = "item", Version = 3 };

			db
				.GetTable<VersionRow>()
				.TableName("EntityUpdateRenamed")
				.Update(item, b => b
					.Set(x => x.Version, (t, s) => t.Version + s.Version)
					.Fetch(x => x.Version));

			item.Version.ShouldBe(13);

			var untouched = mapped.Single();

			untouched.Version.ShouldBe(500);
		}

		// SQLite runs both statement shapes; the cache key does not depend on the provider.
		[Test, QueryCacheTest]
		public void FetchReusesCachedQuery([IncludeDataSources(true, ProviderName.SQLiteMS)] string context, [Values] bool hasTriggers)
		{
			using var db    = GetDataContext(context, BuildSchema<VersionRow>(hasTriggers));

			using var table = db.CreateLocalTable(new[]
			{
				new VersionRow { Id = 1, Name = "row1", Version = 5 },
				new VersionRow { Id = 2, Name = "row2", Version = 8 },
			});

			VersionRow Update(int id, int version)
			{
				var item = new VersionRow { Id = id, Name = "item", Version = version };

				table.Update(item, b => b
					.UseConcurrencyField(x => x.Version)
					.Fetch(x => x.Version));

				return item;
			}

			var first      = Update(1, 5);
			var missBefore = table.GetCacheMissCount();
			var second     = Update(2, 8);
			var missAfter  = table.GetCacheMissCount();

			missAfter.ShouldBe(missBefore);
			first .Version.ShouldBe(6);
			second.Version.ShouldBe(9);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.Error_EntityUpdate_NotSupported)]
		public void ConcurrencyFieldGuardsUpdate([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(VersionData(5));

			var item = new VersionRow { Id = 1, Name = "first", Version = 5 };

			var affected = table.Update(item, b => b.UseConcurrencyField(x => x.Version));

			affected.ShouldBe(1);
			item.Version.ShouldBe(5, "the item is updated only by Fetch");

			// The item still holds the old token.
			item.Name = "second";

			Assert.That(
				() => table.Update(item, b => b.UseConcurrencyField(x => x.Version)),
				Throws.TypeOf<LinqToDBConcurrencyException>().With.Message.EqualTo(Message(ErrorHelper.Error_EntityUpdate_ConcurrencyConflict, "VersionRow")));

			var row = table.Single();

			row.Name.ShouldBe("first");
			row.Version.ShouldBe(6);

			TestUtils.DiscardFirebirdConnection(db);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.Error_EntityUpdate_NotSupported)]
		public async Task ConcurrencyFieldGuardsUpdateAsync([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(VersionData(5));

			var item = new VersionRow { Id = 1, Name = "first", Version = 5 };

			var affected = await table.UpdateAsync(item, b => b.UseConcurrencyField(x => x.Version));

			affected.ShouldBe(1);

			// The item still holds the old token.
			item.Name = "second";

			await Assert.ThatAsync(
				() => table.UpdateAsync(item, b => b.UseConcurrencyField(x => x.Version)),
				Throws.TypeOf<LinqToDBConcurrencyException>());

			var row = table.Single();

			row.Name.ShouldBe("first");
			row.Version.ShouldBe(6);

			TestUtils.DiscardFirebirdConnection(db);
		}

		[Table("EntityUpdateGuid")]
		sealed class GuidRow
		{
			[PrimaryKey]                                           public int     Id    { get; set; }
			[Column(Length = 50)]                                  public string? Name  { get; set; }
			[Column, OptimisticLockProperty(VersionBehavior.Guid)] public Guid    Token { get; set; }
		}

		[Test]
		[NoBaselines("guid used")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.Error_EntityUpdate_NotSupported)]
		public void FetchedTokenAllowsNextUpdate([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new GuidRow { Id = 1, Name = "row", Token = TestData.Guid1 } });

			var item = new GuidRow { Id = 1, Name = "first", Token = TestData.Guid1 };

			void Update() => table.Update(item, b => b
				.UseConcurrencyField(x => x.Token)
				.Fetch(x => x.Token));

			Update();

			var token = item.Token;

			token.ShouldNotBe(TestData.Guid1);

			item.Name = "second";
			Update();

			item.Token.ShouldNotBe(token);

			var row = table.Single();

			row.Token.ShouldBe(item.Token);
			row.Name.ShouldBe("second");

			TestUtils.DiscardFirebirdConnection(db);
		}

		// SQLite only: the chain is resolved before any SQL is built.
		[Test]
		public void NextValueReadsStoredColumn([IncludeDataSources(true, ProviderName.SQLiteMS)] string context)
		{
			var queries = new SaveQueriesInterceptor();

			using var db    = GetDataContext(context, interceptor: queries);
			using var table = db.CreateLocalTable(VersionData(5));

			queries.Queries.Clear();
			table.Update(new VersionRow { Id = 1, Name = "item", Version = 5 }, b => b.UseConcurrencyField(x => x.Version));

			var sql = queries.Queries.ShouldHaveSingleItem();

			sql.ShouldContain("[Version] + 1");
		}

		sealed class PerCallValueAttribute : OptimisticLockPropertyBaseAttribute
		{
			int _calls;

			public override LambdaExpression? GetNextValue(ColumnDescriptor column, ParameterExpression record)
				=> Expression.Lambda(Expression.Constant(100 + ++_calls), record);
		}

		[Table("EntityUpdateAuto")]
		sealed class AutoRow
		{
			[PrimaryKey]                                           public int Id      { get; set; }
			[Column]                                               public int Value   { get; set; }
			[Column, OptimisticLockProperty(VersionBehavior.Auto)] public int Version { get; set; }
		}

		static AutoRow[] AutoData() => [new() { Id = 1, Value = 1, Version = 5 }];

		[Table("EntityUpdatePerCall")]
		sealed class PerCallRow
		{
			[PrimaryKey] public int Id    { get; set; }
			[Column]     public int Token { get; set; }
		}

		// SQLite only: the chain is resolved before any SQL is built.
		[Test]
		public void NextValueIsAskedForOnEveryCall([IncludeDataSources(true, ProviderName.SQLiteMS)] string context)
		{
			using var db    = GetDataContext(context, BuildSchema<PerCallRow>(false, e => e
				.Property(x => x.Token)
				.HasAttribute(new PerCallValueAttribute())));

			using var table = db.CreateLocalTable(new[] { new PerCallRow { Id = 1, Token = 5 } });

			var tokens = new List<int>();

			for (var i = 0; i < 3; i++)
			{
				var item = table.Single();

				table.Update(item, b => b.UseConcurrencyField(x => x.Token));

				var row = table.Single();

				tokens.Add(row.Token);
			}

			tokens
				.Distinct()
				.Count()
				.ShouldBe(3);
		}

		// SQL Server generates rowversion itself and rejects a value for it in SET.
		[Test]
		[NoBaselines("timestamp used")]
		public void FetchRowVersion([IncludeDataSources(true, TestProvName.AllSqlServer)] string context, [Values] bool hasTriggers)
		{
			var queries = new SaveQueriesInterceptor();

			var ms      = BuildSchema<RowVersionRow>(hasTriggers, e => e
				.Property(x => x.Token)
				.HasDataType(DataType.Timestamp)
				.HasSkipOnInsert());

			using var db    = GetDataContext(context, ms, interceptor: queries);
			using var table = db.CreateLocalTable(new[] { new RowVersionRow { Id = 1, Value = 1 } });

			var item   = table.Single();
			var before = item.Token.ShouldNotBeNull();

			item.Value = 2;

			queries.Queries.Clear();

			table.Update(item, b => b
				.UseConcurrencyField(x => x.Token)
				.Fetch(x => x.Token));

			var update = queries.Queries[0];
			var set    = update[update.IndexOf("SET", StringComparison.Ordinal)..update.IndexOf(hasTriggers ? "WHERE" : "OUTPUT", StringComparison.Ordinal)];

			set.ShouldNotContain("[Token]");

			var row = table.Single();

			row.Value.ShouldBe(2);
			item.Token.ShouldNotBe(before);
			item.Token.ShouldBe(row.Token);
		}

		[Table("EntityUpdateRowVersion")]
		sealed class RowVersionRow
		{
			[PrimaryKey]                                           public int     Id    { get; set; }
			[Column]                                               public int     Value { get; set; }
			[Column, OptimisticLockProperty(VersionBehavior.Auto)] public byte[]? Token { get; set; }
		}

		// SQLite only: the chain is resolved before any SQL is built.
		[Test]
		public void ExplicitSetReplacesNextValue([IncludeDataSources(true, ProviderName.SQLiteMS)] string context, [Values] bool setFirst)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(VersionData(5));

			var item = new VersionRow { Id = 1, Name = "item", Version = 5 };

			if (setFirst)
			{
				table.Update(item, b => b
					.Set(x => x.Version, () => 42)
					.UseConcurrencyField(x => x.Version));
			}
			else
			{
				table.Update(item, b => b
					.UseConcurrencyField(x => x.Version)
					.Set(x => x.Version, () => 42));
			}

			var row = table.Single();

			row.Version.ShouldBe(42);
		}

		// SQLite only: the chain is resolved before any SQL is built.
		[Test]
		public void ExplicitSetOfDatabaseGeneratedToken(
			[IncludeDataSources(true, ProviderName.SQLiteMS)] string context,
			[Values] bool setFirst,
			[Values] bool useSqlProperty)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(AutoData());

			var item = new AutoRow { Id = 1, Value = 2, Version = 5 };

			_ = (setFirst, useSqlProperty) switch
			{
				(true, false) => table.Update(item, b => b
					.Set(x => x.Version, () => 42)
					.UseConcurrencyField(x => x.Version)),
				(false, false) => table.Update(item, b => b
					.UseConcurrencyField(x => x.Version)
					.Set(x => x.Version, () => 42)),
				(true, true) => table.Update(item, b => b
					.Set(x => Sql.Property<int>(x, "Version"), () => 42)
					.UseConcurrencyField(x => x.Version)),
				(false, true) => table.Update(item, b => b
					.UseConcurrencyField(x => x.Version)
					.Set(x => Sql.Property<int>(x, "Version"), () => 42)),
			};

			var row = table.Single();

			row.Value.ShouldBe(2);
			row.Version.ShouldBe(42);
		}

		// SQLite only: the chain is resolved before any SQL is built.
		[Test]
		public void DatabaseGeneratedTokenIsNotWritten([IncludeDataSources(true, ProviderName.SQLiteMS)] string context)
		{
			var queries = new SaveQueriesInterceptor();

			using var db    = GetDataContext(context, interceptor: queries);
			using var table = db.CreateLocalTable(AutoData());

			queries.Queries.Clear();
			table.Update(new AutoRow { Id = 1, Value = 2, Version = 5 }, b => b.UseConcurrencyField(x => x.Version));

			var sql = queries.Queries.ShouldHaveSingleItem();
			var set = sql[..sql.IndexOf("WHERE", StringComparison.Ordinal)];

			set.ShouldContain("[Value]");
			set.ShouldNotContain("[Version]");
		}

		// SQLite only: the chain is resolved before any SQL is built.
		[Test]
		public void ExplicitSetOfDynamicToken([IncludeDataSources(true, ProviderName.SQLiteMS)] string context, [Values] bool setFirst)
		{
			using var db    = GetDataContext(context, BuildSchema<DynamicRow>(false, e => e
				.Property(x => Sql.Property<int>(x, "Token"))
				.HasAttribute(new OptimisticLockPropertyAttribute(VersionBehavior.Auto))));

			using var table = db.CreateLocalTable(DynamicData());

			var rows = db.GetTable<DynamicRow>();
			var item = new DynamicRow { Id = 1, Value = 2, Values = { ["Token"] = 5 } };

			if (setFirst)
			{
				rows.Update(item, b => b
					.Set(x => Sql.Property<int>(x, "Token"), () => 42)
					.UseConcurrencyField(x => Sql.Property<int>(x, "Token")));
			}
			else
			{
				rows.Update(item, b => b
					.UseConcurrencyField(x => Sql.Property<int>(x, "Token"))
					.Set(x => Sql.Property<int>(x, "Token"), () => 42));
			}

			var row = table.Single();

			row.Value.ShouldBe(2);
			row.Token.ShouldBe(42);
		}

		// SQLite only: the chain is resolved before any SQL is built.
		[Test]
		public void IgnoredTokenIsStillChecked([IncludeDataSources(true, ProviderName.SQLiteMS)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(VersionData(5));

			void Update(string name, int version) => table.Update(new VersionRow { Id = 1, Name = name, Version = version }, b => b
				.UseConcurrencyField(x => x.Version)
				.Ignore(x => x.Version));

			Update("item", 5);

			Assert.That(() => Update("stale", 4), Throws.TypeOf<LinqToDBConcurrencyException>());

			var row = table.Single();

			row.Name.ShouldBe("item");
			row.Version.ShouldBe(5);
		}

		[Table("EntityUpdateSkipToken")]
		sealed class SkipOnUpdateRow
		{
			[PrimaryKey]                                                                         public int Id    { get; set; }
			[Column]                                                                             public int Value { get; set; }
			[Column(SkipOnUpdate = true), OptimisticLockProperty(VersionBehavior.AutoIncrement)] public int Token { get; set; }
		}

		// SQLite only: the chain is resolved before any SQL is built.
		[Test]
		public void TokenExcludedFromUpdatesIsStillChecked([IncludeDataSources(true, ProviderName.SQLiteMS)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new SkipOnUpdateRow { Id = 1, Value = 1, Token = 5 } });

			void Update(int value, int token) => table.Update(new SkipOnUpdateRow { Id = 1, Value = value, Token = token }, b => b.UseConcurrencyField(x => x.Token));

			Update(2, 5);

			Assert.That(() => Update(3, 4), Throws.TypeOf<LinqToDBConcurrencyException>());

			var row = table.Single();

			row.Value.ShouldBe(2);
			row.Token.ShouldBe(5);
		}

		[Table("EntityUpdateTokens")]
		sealed class TwoTokensRow
		{
			[PrimaryKey]                                                    public int Id     { get; set; }
			[Column]                                                        public int Value  { get; set; }
			[Column, OptimisticLockProperty(VersionBehavior.AutoIncrement)] public int First  { get; set; }
			[Column, OptimisticLockProperty(VersionBehavior.AutoIncrement)] public int Second { get; set; }
		}

		// SQLite only: the chain is resolved before any SQL is built.
		[Test]
		public void EveryConcurrencyFieldIsChecked([IncludeDataSources(true, ProviderName.SQLiteMS)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new TwoTokensRow { Id = 1, Value = 1, First = 5, Second = 8 } });

			void Update(int value, int first, int second) => table.Update(new TwoTokensRow { Id = 1, Value = value, First = first, Second = second }, b => b
				.UseConcurrencyField(x => x.First)
				.UseConcurrencyField(x => x.Second));

			Assert.That(() => Update(2, 4, 8), Throws.TypeOf<LinqToDBConcurrencyException>());
			Assert.That(() => Update(3, 5, 7), Throws.TypeOf<LinqToDBConcurrencyException>());

			Update(4, 5, 8);

			var row = table.Single();

			row.Value .ShouldBe(4);
			row.First .ShouldBe(6);
			row.Second.ShouldBe(9);
		}

		[Table("EntityUpdateNull")]
		sealed class NullTokenRow
		{
			[PrimaryKey]                                                         public int     Id    { get; set; }
			[Column]                                                             public int     Value { get; set; }
			[Column(Length = 50), OptimisticLockProperty(VersionBehavior.Guid)]  public string? Token { get; set; }
		}

		// SQLite and PostgreSQL: null semantics are applied by the engine, not by the provider.
		[Test, QueryCacheTest]
		[NoBaselines("guid used")]
		public void NullToken([IncludeDataSources(true, ProviderName.SQLiteMS, TestProvName.AllPostgreSQL)] string context, [Values] CompareNulls compareNulls)
		{
			using var db    = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			using var table = db.CreateLocalTable(new[]
			{
				new NullTokenRow { Id = 1, Token = "token" },
				new NullTokenRow { Id = 2 },
				new NullTokenRow { Id = 3, Token = "token" },
				new NullTokenRow { Id = 4 },
			});

			int Update(int id, string? token) => table.Update(new NullTokenRow { Id = id, Value = 1, Token = token }, b => b.UseConcurrencyField(x => x.Token));

			var affected = Update(1, "token");

			affected.ShouldBe(1);

			var missBefore = table.GetCacheMissCount();

			if (compareNulls == CompareNulls.LikeSql)
			{
				Assert.That(() => Update(2, null), Throws.TypeOf<LinqToDBConcurrencyException>());
			}
			else
			{
				affected = Update(2, null);

				affected.ShouldBe(1);
			}

			Assert.That(() => Update(3, null),    Throws.TypeOf<LinqToDBConcurrencyException>());
			Assert.That(() => Update(4, "token"), Throws.TypeOf<LinqToDBConcurrencyException>());

			var missAfter = table.GetCacheMissCount();

			missAfter.ShouldBe(missBefore);
		}

		struct TokenHolder
		{
			[OptimisticLockProperty(VersionBehavior.AutoIncrement)] public int Token { get; set; }
		}

		[Table("EntityUpdateStruct")]
		[Column("Token", "Holder.Token")]
		sealed class StructMemberRow
		{
			[PrimaryKey] public int         Id     { get; set; }
			[Column]     public int         Value  { get; set; }
			             public TokenHolder Holder { get; set; }
		}

		static StructMemberRow[] StructMemberData() => [new() { Id = 1, Value = 1, Holder = new TokenHolder { Token = 5 } }];

		[Table("EntityUpdateStruct")]
		[Column("Token", "Holder.Token")]
		sealed class StructMemberTokenRow
		{
			[PrimaryKey] public int             Id     { get; set; }
			[Column]     public int             Value  { get; set; }
			             public GuidTokenHolder Holder { get; set; }
		}

		struct GuidTokenHolder
		{
			[OptimisticLockProperty(VersionBehavior.Guid)] public Guid Token { get; set; }
		}

		// SQLite only: the chain is resolved before any SQL is built.
		[Test]
		[NoBaselines("guid used")]
		public void ConcurrencyFieldInsideStruct([IncludeDataSources(true, ProviderName.SQLiteMS)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new StructMemberTokenRow { Id = 1, Value = 1, Holder = new GuidTokenHolder { Token = TestData.Guid1 } } });

			void Update(int value) => table.Update(new StructMemberTokenRow { Id = 1, Value = value, Holder = new GuidTokenHolder { Token = TestData.Guid1 } }, b => b
				.UseConcurrencyField(x => x.Holder.Token));

			Update(2);

			// The first update has replaced the token.
			Assert.That(() => Update(3), Throws.TypeOf<LinqToDBConcurrencyException>());

			var row = table.Single();

			row.Value.ShouldBe(2);
			row.Holder.Token.ShouldNotBe(TestData.Guid1);
		}

		struct ValueRow
		{
			[PrimaryKey] public int Id      { get; set; }
			[Column]     public int Version { get; set; }
		}

		// GetTable and CreateTable accept only classes; this is the way a table of structs can be reached.
		[Sql.TableFunction("EntityUpdateVersion")]
		static ITable<ValueRow> ValueRows() => throw new InvalidOperationException();

		// SQLite only: the call is refused before any SQL is built.
		[Test]
		public void FetchIntoUnsupportedTargetThrows([IncludeDataSources(true, ProviderName.SQLiteMS)] string context, [Values] bool hasTriggers)
		{
			var queries = new SaveQueriesInterceptor();

			var ms = MappingSchema.CombineSchemas(BuildSchema<StructMemberRow>(hasTriggers), BuildSchema<ConstructorRow>(hasTriggers));

			using var db          = GetDataContext(context, ms, interceptor: queries);
			using var structs     = db.CreateLocalTable(StructMemberData());
			using var constructor = db.CreateLocalTable(new[] { new ConstructorRow(second: 20, first: 10, name: "row", id: 1) });

			AssertRefused(
				queries,
				() => db
					.TableFromExpression(() => ValueRows())
					.Update(new ValueRow { Id = 1, Version = 3 }, b => b.Fetch(x => x.Version)),
				Message(ErrorHelper.Error_EntityUpdate_FetchValueType, "ValueRow"));

			AssertRefused(
				queries,
				() => structs.Update(new StructMemberRow { Id = 1, Value = 2 }, b => b.Fetch(x => x.Holder.Token)),
				Message(ErrorHelper.Error_EntityUpdate_FetchValueTypeMember, "StructMemberRow", "Holder.Token", "Holder"));

			AssertRefused(
				queries,
				() => constructor.Update(new ConstructorRow(second: 2, first: 1, name: "item", id: 1), b => b
					.Ignore(x => x.Name)
					.Fetch(x => x.Name)),
				Message(ErrorHelper.Error_EntityUpdate_FetchReadOnlyMember, "ConstructorRow", "Name"));

			var structRow      = structs.Single();
			var constructorRow = constructor.Single();

			structRow.Value.ShouldBe(1);
			constructorRow.First.ShouldBe(10);
		}

		// SQLite only: the call is refused before any SQL is built.
		[Test]
		public void WrongColumnThrows([IncludeDataSources(true, ProviderName.SQLiteMS)] string context)
		{
			var queries = new SaveQueriesInterceptor();

			using var db    = GetDataContext(context, interceptor: queries);
			using var table = db.CreateLocalTable(VersionData(5));

			var item = new VersionRow { Id = 1, Name = "item", Version = 5 };

			AssertRefused(
				queries,
				() => table.Update(item, b => b.UseConcurrencyField(x => x.Name)),
				Message(ErrorHelper.Error_EntityUpdate_ConcurrencyNoAttribute, "VersionRow", "Name"));

			AssertRefused(
				queries,
				() => table.Update(item, b => b.UseConcurrencyField(x => x.Id)),
				Message(ErrorHelper.Error_EntityUpdate_ConcurrencyPrimaryKey, "VersionRow", "Id"));

			AssertRefused(
				queries,
				() => table.Update(item, b => b.UseConcurrencyField(x => x.Unmapped)),
				Message(ErrorHelper.Error_EntityUpdate_ConcurrencySelector, "x.Unmapped", "VersionRow"));

			AssertRefused(
				queries,
				() => table.Update(item, b => b.Fetch(x => x.Unmapped)),
				Message(ErrorHelper.Error_EntityUpdate_FetchSelector, "x.Unmapped", "VersionRow"));

			var row = table.Single();

			row.Name.ShouldBe("row");
		}

		// SQLite only: the call is refused before any SQL is built.
		[Test]
		public void CompiledQueryThrows([IncludeDataSources(true, ProviderName.SQLiteMS)] string context)
		{
			var queries = new SaveQueriesInterceptor();

			using var db    = GetDataContext(context, interceptor: queries);
			using var table = db.CreateLocalTable(VersionData(5));

			var item = new VersionRow { Id = 1, Name = "item", Version = 5 };

			var fetch = CompiledQuery.Compile((IDataContext d, VersionRow i) => d
				.GetTable<VersionRow>()
				.Update(i, b => b.Fetch(x => x.Version)));

			var guard = CompiledQuery.Compile((IDataContext d, VersionRow i) => d
				.GetTable<VersionRow>()
				.Update(i, b => b.UseConcurrencyField(x => x.Version)));

			var set = CompiledQuery.Compile((IDataContext d, VersionRow i) => d
				.GetTable<VersionRow>()
				.Update(i, b => b.Set(x => x.Name, () => "compiled")));

			queries.Queries.Clear();

			Assert.That(() => fetch(db, item), Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.Error_EntityUpdate_CompiledQuery));
			Assert.That(() => guard(db, item), Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.Error_EntityUpdate_CompiledQuery));

			queries.Queries.ShouldBeEmpty();

			set(db, item);

			var row = table.Single();

			row.Name.ShouldBe("compiled");
		}

		// SQLite only: the call is refused before any SQL is built.
		[Test]
		public void NestedUpdateIsNotRunOnClient([IncludeDataSources(true, ProviderName.SQLiteMS)] string context)
		{
			var queries = new SaveQueriesInterceptor();

			using var db    = GetDataContext(context, interceptor: queries);
			using var table = db.CreateLocalTable(VersionData(5));

			var item = new VersionRow { Id = 1, Name = "item", Version = 5 };

			queries.Queries.Clear();

			Assert.That(
				() => db.Select(() => db
					.GetTable<VersionRow>()
					.Update(item, b => b.Fetch(x => x.Version))),
				Throws.TypeOf<NotSupportedException>());

			queries.Queries.ShouldBeEmpty();
		}

		// SQLite only: the call is refused before any SQL is built.
		[Test]
		public void NothingToSetThrows([IncludeDataSources(true, ProviderName.SQLiteMS)] string context)
		{
			var queries = new SaveQueriesInterceptor();

			using var db    = GetDataContext(context, interceptor: queries);
			using var table = db.CreateLocalTable(AutoData());

			var item = new AutoRow { Id = 1, Value = 2, Version = 5 };

			AssertRefused(
				queries,
				() => table.Update(item, b => b
					.Ignore(x => x.Value)
					.UseConcurrencyField(x => x.Version)),
				"Update query has no setters defined.");

			AssertRefused(
				queries,
				() => table.Update(item, b => b
					.Ignore(x => x.Value)
					.Ignore(x => x.Version)
					.Fetch(x => x.Value)),
				"Update query has no setters defined.");
		}

		// Only ClickHouse neither returns updated rows nor reports their number.
		[Test]
		public void UnsupportedProviderThrows([IncludeDataSources(true, TestProvName.AllClickHouse)] string context)
		{
			var queries = new SaveQueriesInterceptor();

			using var db    = GetDataContext(context, interceptor: queries);
			using var table = db.CreateLocalTable(VersionData(5));

			var item = new VersionRow { Id = 1, Name = "item", Version = 5 };

			AssertRefused(queries, () => table.Update(item, b => b.Fetch(x => x.Version)),               ErrorHelper.Error_EntityUpdate_NotSupported);
			AssertRefused(queries, () => table.Update(item, b => b.UseConcurrencyField(x => x.Version)), ErrorHelper.Error_EntityUpdate_NotSupported);

			var row = table.Single();

			row.Name.ShouldBe("row");
		}

		// Only YDB returns updated rows without reporting their number.
		[Test]
		public void ReadBackWithoutRowCountThrows([IncludeDataSources(true, TestProvName.AllYdb)] string context)
		{
			var queries = new SaveQueriesInterceptor();

			using var db          = GetDataContext(context, BuildSchema<VersionRow>(true), interceptor: queries);
			using var table       = db.CreateLocalTable(VersionData(5));
			using var constructor = db.CreateLocalTable(new[] { new ConstructorRow(second: 20, first: 10, name: "row", id: 1) });

			AssertRefused(
				queries,
				() => table.Update(new VersionRow { Id = 1, Name = "item", Version = 5 }, b => b.Fetch(x => x.Version)),
				Message(ErrorHelper.Error_EntityUpdate_RowCountRequired, "VersionRow"));

			AssertRefused(
				queries,
				() => constructor.Update(new ConstructorRow(second: 2, first: 1, name: "item", id: 1), b => b
					.Ignore(x => x.Name)
					.Fetch(x => x.First)),
				Message(ErrorHelper.Error_EntityUpdate_RowCountRequired, "ConstructorRow"));

			AssertRefused(
				queries,
				() => db
					.GetTable<AbstractRow>()
					.Update(new AbstractRowItem { Id = 1, Version = 5 }, b => b.UseConcurrencyField(x => x.Version)),
				Message(ErrorHelper.Error_EntityUpdate_RowCountRequired, "AbstractRow"));

			var row            = table.Single();
			var constructorRow = constructor.Single();

			row.Name.ShouldBe("row");
			constructorRow.First.ShouldBe(10);
		}

		public enum NoCountShape
		{
			Fetch,
			Guard,
			GuardAndFetch,
			GuardWithoutTriggers,
		}

		// SET NOCOUNT is specific to SQL Server.
		[Test]
		public async Task UnknownRowCountThrows([IncludeDataSources(TestProvName.AllSqlServer)] string context, [Values] NoCountShape shape, [Values] bool isStale, [Values] bool isAsync)
		{
			var queries = new SaveQueriesInterceptor();

			using var db    = GetDataConnection(context, BuildSchema<VersionRow>(shape != NoCountShape.GuardWithoutTriggers), queries);
			using var table = db.CreateLocalTable(VersionData(10));

			var version = isStale ? 3 : 10;
			var item    = new VersionRow { Id = 1, Name = "item", Version = version };

			Expression<Func<IEntityUpdateSpec<VersionRow>, IEntityUpdateSpec<VersionRow>>> configure = shape switch
			{
				NoCountShape.Fetch => b => b
					.Ignore(x => x.Version)
					.Fetch(x => x.Version),
				NoCountShape.GuardAndFetch => b => b
					.UseConcurrencyField(x => x.Version)
					.Fetch(x => x.Version),
				_ => b => b.UseConcurrencyField(x => x.Version),
			};

			async Task<int> Update() => isAsync
				? await table.UpdateAsync(item, configure)
				: table.Update(item, configure);

			db.Execute("SET NOCOUNT ON");
			queries.Queries.Clear();

			await Assert.ThatAsync(Update, Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(Message(ErrorHelper.Error_EntityUpdate_RowCountUnknown, "VersionRow")));

			queries.Queries.Count.ShouldBe(1, "a read-back could return another writer's token");
			item.Version.ShouldBe(version);

			db.Execute("SET NOCOUNT OFF");

			var row = table.Single();

			// The statement was sent, so everything but a stale guard has changed the row.
			row.Name.ShouldBe(isStale && shape != NoCountShape.Fetch ? "row" : "item");
		}

		// SET NOCOUNT is specific to SQL Server.
		[Test]
		public void FetchWithoutTriggersIgnoresNoCount([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db    = GetDataConnection(context);
			using var table = db.CreateLocalTable(VersionData(10));

			var item = new VersionRow { Id = 1, Name = "item", Version = 10 };

			db.Execute("SET NOCOUNT ON");

			var affected = table.Update(item, b => b
				.UseConcurrencyField(x => x.Version)
				.Fetch(x => x.Version));

			db.Execute("SET NOCOUNT OFF");

			affected.ShouldBe(1);
			item.Version.ShouldBe(11);
		}

		// UseAffectedRows is an option of MySqlConnector: with it the server counts changed rows, so an update that changes nothing looks like no row was found.
		[Test]
		public void UnchangedRowIsNotCounted([IncludeDataSources(TestProvName.AllMySqlConnector)] string context)
		{
			using var setup = GetDataConnection(context);
			using var table = setup.CreateLocalTable(AutoData());

			using var db = new DataConnection(new DataOptions()
				.UseConnectionString(setup.DataProvider, GetConnectionString(context) + ";UseAffectedRows=true"));

			var rows = db.GetTable<AutoRow>();
			var item = new AutoRow { Id = 1, Value = 1, Version = 99 };

			var affected = rows.Update(item, b => b
				.Ignore(x => x.Version)
				.Fetch(x => x.Version));

			affected.ShouldBe(0);
			item.Version.ShouldBe(99);

			item.Version = 5;

			Assert.That(() => rows.Update(item, b => b.UseConcurrencyField(x => x.Version)), Throws.TypeOf<LinqToDBConcurrencyException>());
		}

		// SQLite only: the item is written by linq2db after the statement has completed.
		[Test]
		public async Task CancelledFetchKeepsItem([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var cts = new CancellationTokenSource();

			// Cancels while the first row is being read.
			var ms = BuildSchema<VersionRow>(false, e => e
				.Property(x => x.Version)
				.HasConversionFunc(
					v => v,
					v =>
					{
						cts.Cancel();
						return v;
					}));

			using var setup = GetDataConnection(context);
			using var table = setup.CreateLocalTable(VersionData(5));
			using var db    = GetDataConnection(context, ms);

			var rows = db.GetTable<VersionRow>();
			var item = new VersionRow { Id = 1, Name = "item", Version = 5 };

			await Assert.ThatAsync(
				() => rows.UpdateAsync(
					item,
					b => b
						.UseConcurrencyField(x => x.Version)
						.Fetch(x => x.Version),
					cts.Token),
				Throws.InstanceOf<OperationCanceledException>());

			item.Version.ShouldBe(5);
		}

		[Table("EntityUpdateSharedKey")]
		sealed class SharedKeyData
		{
			[PrimaryKey] public int Key   { get; set; }
			[Column]     public int Id    { get; set; }
			[Column]     public int Value { get; set; }
			[Column]     public int Kept  { get; set; }
		}

		[Table("EntityUpdateSharedKey")]
		sealed class SharedKeyRow
		{
			[PrimaryKey] public int Id    { get; set; }
			[Column]     public int Value { get; set; }
			[Column]     public int Kept  { get; set; }
		}

		// SQLite only: the item is written by linq2db after the statement has completed.
		[Test]
		public async Task FailedFetchKeepsItem([IncludeDataSources(ProviderName.SQLiteMS)] string context, [Values] bool isAsync)
		{
			// The mapped key is not unique in the table, so two rows come back and reading the second one fails.
			var ms = BuildSchema<SharedKeyRow>(false, e => e
				.Property(x => x.Kept)
				.HasConversionFunc(
					v => v,
					v => v == 1 ? v : throw new InvalidOperationException("second row")));

			using var setup = GetDataConnection(context);

			using var table = setup.CreateLocalTable(new[]
			{
				new SharedKeyData { Key = 1, Id = 1, Value = 1, Kept = 1 },
				new SharedKeyData { Key = 2, Id = 1, Value = 1, Kept = 2 },
			});

			using var db = GetDataConnection(context, ms);

			var rows = db.GetTable<SharedKeyRow>();
			var item = new SharedKeyRow { Id = 1, Value = 9, Kept = 5 };

			Expression<Func<IEntityUpdateSpec<SharedKeyRow>, IEntityUpdateSpec<SharedKeyRow>>> configure = b => b
				.Ignore(x => x.Kept)
				.Fetch(x => x.Kept);

			async Task<int> Update() => isAsync
				? await rows.UpdateAsync(item, configure)
				: rows.Update(item, configure);

			await Assert.ThatAsync(Update, Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo("second row"));

			item.Kept.ShouldBe(5);
		}

		[Table("EntityUpdateNestedCtor")]
		[Column("First", "Name.First")]
		[Column("Last",  "Name.Last")]
		sealed class NestedConstructorRow
		{
			public NestedConstructorRow(int id, EntityUpdateNestedName name)
			{
				Id   = id;
				Name = name ?? throw new ArgumentNullException(nameof(name));
			}

			[PrimaryKey] public int                    Id    { get; }
			             public EntityUpdateNestedName Name  { get; }
			[Column]     public int                    Value { get; set; }
		}

		// SQLite only: the constructor arguments are chosen before any SQL is built.
		[Test]
		public void FetchIntoClassWithNestedConstructorParameter([IncludeDataSources(true, ProviderName.SQLiteMS)] string context)
		{
			using var db    = GetDataContext(context);

			using var table = db.CreateLocalTable(new[]
			{
				new NestedConstructorRow(1, new EntityUpdateNestedName { First = "first", Last = "last" }) { Value = 1 }
			});

			var item = new NestedConstructorRow(1, new EntityUpdateNestedName { First = "stale", Last = "item" }) { Value = 2 };

			table.Update(item, b => b
				.Set(x => x.Value, (t, s) => t.Value + s.Value)
				.Fetch(x => x.Value));

			item.Value.ShouldBe(3);
			item.Name.First.ShouldBe("stale", "only the fetched column is copied");
		}

		[Table("EntityUpdateSameName")]
		[Column("NameFirst", "Name.First")]
		sealed class SameNameRow
		{
			[PrimaryKey]          public int                     Id    { get; set; }
			[Column(Length = 50)] public string?                 First { get; set; }
			                      public EntityUpdateNestedName? Name  { get; set; }
		}

		// SQLite runs both statement shapes; the projection is the same for every provider.
		[Test]
		public void FetchNestedColumnBySqlProperty([IncludeDataSources(true, ProviderName.SQLiteMS)] string context, [Values] bool hasTriggers)
		{
			using var db    = GetDataContext(context, BuildSchema<SameNameRow>(hasTriggers));

			using var table = db.CreateLocalTable(new[]
			{
				new SameNameRow { Id = 1, First = "root", Name = new EntityUpdateNestedName { First = "nested" } }
			});

			var item = new SameNameRow { Id = 1, First = "item", Name = new EntityUpdateNestedName { First = "stale" } };

			table.Update(item, b => b
				.Ignore(x => x.Name!.First)
				.Fetch(x => Sql.Property<string?>(x.Name, "First")));

			var name = item.Name.ShouldNotBeNull();

			name.First.ShouldBe("nested");
			item.First.ShouldBe("item");
		}

		class BaseRow
		{
			[PrimaryKey] public         int Id      { get; set; }
			[Column]     public virtual int Version { get; set; }
		}

		[Table("EntityUpdateVersion")]
		sealed class OverrideRow : BaseRow
		{
			[Column, OptimisticLockProperty(VersionBehavior.AutoIncrement)] public override int Version { get; set; }
			[NotColumn]                                                     public int          Extra   { get; set; }
		}

		interface IVersionRow
		{
			int Version { get; set; }
		}

		[Table("EntityUpdateVersion")]
		sealed class InterfaceRow : IVersionRow
		{
			[PrimaryKey]                                                    public int     Id      { get; set; }
			[Column(Length = 50)]                                           public string? Name    { get; set; }
			[Column, OptimisticLockProperty(VersionBehavior.AutoIncrement)] public int     Version { get; set; }
		}

		[Table("EntityUpdateVersion")]
		sealed class InterfaceAutoRow : IVersionRow
		{
			[PrimaryKey]                                           public int     Id      { get; set; }
			[Column(Length = 50)]                                  public string? Name    { get; set; }
			[Column, OptimisticLockProperty(VersionBehavior.Auto)] public int     Version { get; set; }
		}

		static int UpdateVersioned<T>(IDataContext db, T item)
			where T : class, IVersionRow
			=> db
				.GetTable<T>()
				.Update(item, b => b
					.UseConcurrencyField(x => x.Version)
					.Fetch(x => x.Version));

		static int SetVersioned<T>(IDataContext db, T item, int version)
			where T : class, IVersionRow
			=> db
				.GetTable<T>()
				.Update(item, b => b
					.UseConcurrencyField(x => x.Version)
					.Set(x => x.Version, () => version));

		static int SetAndFetchVersioned<T>(IDataContext db, T item, int version)
			where T : class, IVersionRow
			=> db
				.GetTable<T>()
				.Update(item, b => b
					.Set(x => x.Version, () => version)
					.Fetch(x => x.Version));

		static int IgnoreVersioned<T>(IDataContext db, T item)
			where T : class, IVersionRow
			=> db
				.GetTable<T>()
				.Update(item, b => b
					.UseConcurrencyField(x => x.Version)
					.Ignore(x => x.Version));

		// SQLite only: the column is found before any SQL is built.
		[Test]
		public void ColumnSelectedThroughOverriddenMember([IncludeDataSources(true, ProviderName.SQLiteMS)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(VersionData(5));

			var item = new OverrideRow { Id = 1, Version = 5 };

			db
				.GetTable<OverrideRow>()
				.Update(item, b => b
					.UseConcurrencyField(x => x.Version)
					.Fetch(x => x.Version));

			item.Version.ShouldBe(6);
		}

		// SQLite only: the column is found before any SQL is built.
		[Test]
		public void ColumnSelectedThroughInterface([IncludeDataSources(true, ProviderName.SQLiteMS)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(VersionData(5));

			var item = new InterfaceRow { Id = 1, Version = 5 };

			UpdateVersioned(db, item);

			item.Version.ShouldBe(6);
		}

		// SQLite only: the column is found before any SQL is built.
		[Test]
		public void ExplicitSetThroughInterface([IncludeDataSources(true, ProviderName.SQLiteMS)] string context, [Values] bool hasTriggers)
		{
			using var db    = GetDataContext(context, BuildSchema<InterfaceRow>(hasTriggers));
			using var table = db.CreateLocalTable(VersionData(5));

			SetVersioned(db, new InterfaceRow { Id = 1, Version = 5 }, 40);

			var set = table.Single();

			set.Version.ShouldBe(40);

			SetVersioned(db, new InterfaceAutoRow { Id = 1, Version = 40 }, 50);

			var setAuto = table.Single();

			setAuto.Version.ShouldBe(50);

			IgnoreVersioned(db, new InterfaceRow { Id = 1, Name = "ignored", Version = 50 });

			var ignored = table.Single();

			ignored.Name.ShouldBe("ignored");
			ignored.Version.ShouldBe(50);

			var item = new InterfaceRow { Id = 1, Version = 1 };

			SetAndFetchVersioned(db, item, 60);

			item.Version.ShouldBe(60);
		}

		// SQLite only: the column is found before any SQL is built.
		[Test]
		public void ExplicitSetThroughOverriddenMember([IncludeDataSources(true, ProviderName.SQLiteMS)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(VersionData(5));

			db
				.GetTable<OverrideRow>()
				.Update(new OverrideRow { Id = 1, Version = 5 }, b => b
					.UseConcurrencyField(x => x.Version)
					.Set(x => x.Version, () => 40));

			var row = table.Single();

			row.Version.ShouldBe(40);
		}

		// SQLite only: the call is refused before any SQL is built.
		[Test]
		public void ColumnSelectedThroughOtherTypeThrows([IncludeDataSources(true, ProviderName.SQLiteMS)] string context)
		{
			var queries = new SaveQueriesInterceptor();

			using var db = GetDataContext(context, interceptor: queries);

			Expression<Func<BaseRow, int>> notImplemented = x => ((IVersionRow)x).Version;
			Expression<Func<BaseRow, int>> derived        = x => ((OverrideRow)x).Extra;

			var rows = db.GetTable<BaseRow>();
			var item = new BaseRow { Id = 1, Version = 5 };

			AssertRefused(
				queries,
				() => rows.Update(item, b => b.Fetch(x => ((IVersionRow)x).Version)),
				Message(ErrorHelper.Error_EntityUpdate_FetchSelector, notImplemented.Body, "BaseRow"));

			AssertRefused(
				queries,
				() => rows.Update(item, b => b.UseConcurrencyField(x => ((OverrideRow)x).Extra)),
				Message(ErrorHelper.Error_EntityUpdate_ConcurrencySelector, derived.Body, "BaseRow"));
		}

		[Table("EntityUpdateVersion")]
		abstract class AbstractRow
		{
			[PrimaryKey]                                                    public int Id      { get; set; }
			[Column, OptimisticLockProperty(VersionBehavior.AutoIncrement)] public int Version { get; set; }
		}

		sealed class AbstractRowItem : AbstractRow;

		// SQLite only: the call is refused before any SQL is built.
		[Test]
		public void FetchIntoAbstractClassThrows([IncludeDataSources(true, ProviderName.SQLiteMS)] string context, [Values] bool hasTriggers)
		{
			var queries = new SaveQueriesInterceptor();

			using var db    = GetDataContext(context, BuildSchema<AbstractRow>(hasTriggers), interceptor: queries);
			using var table = db.CreateLocalTable(VersionData(5));

			AssertRefused(
				queries,
				() => db
					.GetTable<AbstractRow>()
					.Update(new AbstractRowItem { Id = 1, Version = 6 }, b => b.Fetch(x => x.Version)),
				Message(ErrorHelper.Error_EntityUpdate_FetchAbstractType, "AbstractRow"));
		}
	}
}
