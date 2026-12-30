using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.xUpdate
{
	/// <summary>
	/// End-to-end tests for the entity-builder Insert overload
	/// <c>Insert&lt;T&gt;(this ITable&lt;T&gt;, T item, Expression&lt;Func&lt;IEntityInsertSpec&lt;T&gt;, IEntityInsertSpec&lt;T&gt;&gt;&gt; configure)</c>
	/// and its async sibling.
	/// </summary>
	[TestFixture]
	public class EntityInsertTests : TestBase
	{
		[Table("EntityInsertTest")]
		public sealed class EntityRow
		{
			[PrimaryKey]                     public int       Id        { get; set; }
			[Column]                         public string    Name      { get; set; } = null!;
			[Column]                         public int       Version   { get; set; }
			[Column]                         public DateTime? CreatedAt { get; set; }
			[Column]                         public string?   CreatedBy { get; set; }
		}

		[Test]
		public void Bare([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var _  = db.CreateLocalTable<EntityRow>();

			db.GetTable<EntityRow>().Insert(
				new EntityRow { Id = 1, Name = "n1", Version = 7, CreatedBy = "u1" },
				b => b);

			var row = db.GetTable<EntityRow>().Single();
			row.Id       .ShouldBe(1);
			row.Name     .ShouldBe("n1");
			row.Version  .ShouldBe(7);
			row.CreatedBy.ShouldBe("u1");
		}

		[Test]
		public void Set_ContextFree([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var _  = db.CreateLocalTable<EntityRow>();

			var stamp = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);

			db.GetTable<EntityRow>().Insert(
				new EntityRow { Id = 1, Name = "n", Version = 1 },
				b => b.Set(x => x.CreatedAt, () => stamp));

			db.GetTable<EntityRow>().Single().CreatedAt.ShouldBe(stamp);
		}

		[Test]
		public void Set_FromSource([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var _  = db.CreateLocalTable<EntityRow>();

			// Pull CreatedBy from item.Name (use the item via the s parameter).
			db.GetTable<EntityRow>().Insert(
				new EntityRow { Id = 1, Name = "alice", Version = 1 },
				b => b.Set(x => x.CreatedBy, s => s.Name));

			db.GetTable<EntityRow>().Single().CreatedBy.ShouldBe("alice");
		}

		[Test]
		public void Ignore([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var _  = db.CreateLocalTable<EntityRow>();

			// Ignored columns are not written; CreatedBy stays at the column's default (NULL).
			db.GetTable<EntityRow>().Insert(
				new EntityRow { Id = 1, Name = "n", Version = 1, CreatedBy = "should-be-skipped" },
				b => b.Ignore(x => x.CreatedBy));

			db.GetTable<EntityRow>().Single().CreatedBy.ShouldBeNull();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void Set_ConvertedSelector([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<EntityRow>();

			table.Insert(new EntityRow { Id = 1, Name = "n", Version = 9 }, b => b.Set(x => Sql.Property<int?>(x, "Version"), () => (int?)5));
			table.Insert(new EntityRow { Id = 2, Name = "n", Version = 9 }, b => b.Set(x => Sql.Property<object>(x, "Version"), () => (object)5));
			table.Insert(new EntityRow { Id = 3, Name = "n", Version = 9 }, b => b.Set(x => Sql.Property<decimal>(x, "Version"), () => 5m));
			table.Insert(new EntityRow { Id = 4, Name = "n", Version = 9 }, b => b.Set(x => (int?)x.Version, () => (int?)5));
			table.Insert(new EntityRow { Id = 5, Name = "n", Version = 4 }, b => b.Set(x => Sql.Property<int?>(x, "Version"), s => s.Version + 1));

			var versions = table
				.OrderBy(r => r.Id)
				.Select(r => r.Version)
				.ToArray();

			versions.ShouldBe([5, 5, 5, 5, 5]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void Set_WiderSelector([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<EntityRow>();

			var version = 5L;
			var big     = 5_000_000_000L;

			table.Insert(new EntityRow { Id = 1, Name = "n", Version = 9 }, b => b.Set(x => Sql.Property<long>(x, "Version"), () => version));
			table.Insert(new EntityRow { Id = 2, Name = "n", Version = 4 }, b => b.Set(x => Sql.Property<long>(x, "Version"), s => (long)s.Version + 1));

			Assert.That(
				() => table.Insert(new EntityRow { Id = 3, Name = "n" }, b => b.Set(x => Sql.Property<long>(x, "Version"), () => big)),
				Throws.InstanceOf<OverflowException>());

			var versions = table
				.OrderBy(r => r.Id)
				.Select(r => r.Version)
				.ToArray();

			versions.ShouldBe([5, 5]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void Ignore_ConvertedSelector([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<EntityRow>();

			var stamp = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

			table.Insert(new EntityRow { Id = 1, Name = "n", CreatedAt = stamp }, b => b.Ignore(x => Sql.Property<DateTime>(x, "CreatedAt")));
			table.Insert(new EntityRow { Id = 2, Name = "n", CreatedAt = stamp }, b => b.Ignore(x => Sql.Property<object>(x, "CreatedAt")));
			table.Insert(new EntityRow { Id = 3, Name = "n", CreatedAt = stamp }, b => b.Ignore(x => (DateTime)x.CreatedAt!));

			var stamps = table
				.OrderBy(r => r.Id)
				.Select(r => r.CreatedAt)
				.ToArray();

			stamps.ShouldBe([null, null, null]);
		}

		[Test]
		public void Multiple_SetAndIgnore([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var _  = db.CreateLocalTable<EntityRow>();

			var stamp = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

			db.GetTable<EntityRow>().Insert(
				new EntityRow { Id = 1, Name = "n", Version = 1, CreatedBy = "raw" },
				b => b
					.Set   (x => x.CreatedAt, () => stamp)
					.Set   (x => x.Version,   s  => s.Version + 100)
					.Ignore(x => x.CreatedBy));

			var row = db.GetTable<EntityRow>().Single();
			row.CreatedAt.ShouldBe(stamp);
			row.Version  .ShouldBe(101);
			row.CreatedBy.ShouldBeNull();
		}

		[Test]
		public async Task Async_Insert([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var _  = db.CreateLocalTable<EntityRow>();

			await db.GetTable<EntityRow>().InsertAsync(
				new EntityRow { Id = 1, Name = "async", Version = 3 },
				b => b);

			db.GetTable<EntityRow>().Single().Name.ShouldBe("async");
		}

		[Table("EntityInsertNoDefaultCtorTest")]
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
			using var db = GetDataContext(context);
			using var _  = db.CreateLocalTable<EntityRowNoDefaultCtor>();

			void Insert(int id)
			{
				var item = new EntityRowNoDefaultCtor(id) { Name = $"n{id}", Version = id };

				db.GetTable<EntityRowNoDefaultCtor>().Insert(
					item,
					b => b.Set(x => x.Version, s => s.Version + 1));
			}

			Insert(1);
			Insert(2);

			var rows = db.GetTable<EntityRowNoDefaultCtor>().OrderBy(r => r.Id).ToArray();
			rows.Length.ShouldBe(2);
			rows[0].Id     .ShouldBe(1);
			rows[0].Name   .ShouldBe("n1");
			rows[0].Version.ShouldBe(2);
			rows[1].Id     .ShouldBe(2);
			rows[1].Name   .ShouldBe("n2");
			rows[1].Version.ShouldBe(3);
		}

		/// <summary>
		/// Verifies that two consecutive entity-builder Inserts with different <c>item</c> values
		/// on the same <see cref="DataContext"/> share the cached query plan — i.e. the second
		/// call does NOT trigger a cache miss. If the entity's columns were inlined as SQL
		/// constants instead of parameters, the second call would generate different SQL and miss.
		/// </summary>
		[Test, QueryCacheTest]
		public void QueryCache_ParameterisesItemValues([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var _  = db.CreateLocalTable<EntityRow>();

			// Prime the cache (first invocation = miss).
			db.GetTable<EntityRow>().Insert(
				new EntityRow { Id = 1, Name = "first", Version = 10, CreatedBy = "u1" },
				b => b.Set(x => x.Version, s => s.Version + 1));

			var missBefore = db.GetTable<EntityRow>().GetCacheMissCount();

			// Second insert with DIFFERENT values on the SAME DataContext → same cache slot.
			db.GetTable<EntityRow>().Insert(
				new EntityRow { Id = 2, Name = "second", Version = 20, CreatedBy = "u2" },
				b => b.Set(x => x.Version, s => s.Version + 1));

			db.GetTable<EntityRow>().GetCacheMissCount().ShouldBe(missBefore);

			var rows = db.GetTable<EntityRow>().OrderBy(r => r.Id).ToArray();
			rows.Length    .ShouldBe(2);
			rows[0].Id     .ShouldBe(1);
			rows[0].Name   .ShouldBe("first");
			rows[0].Version.ShouldBe(11);
			rows[0].CreatedBy.ShouldBe("u1");
			rows[1].Id     .ShouldBe(2);
			rows[1].Name   .ShouldBe("second");
			rows[1].Version.ShouldBe(21);
			rows[1].CreatedBy.ShouldBe("u2");
		}

		#region Nested complex-column setters

		sealed class EntityInsertNestedName
		{
			public string? First { get; set; }
			public string? Last  { get; set; }
		}

		[Table("EntityInsertNestedTest")]
		[Column("First", "Name.First")]
		[Column("Last",  "Name.Last")]
		sealed class EntityInsertNestedRow
		{
			[PrimaryKey] public int                    Id   { get; set; }
			             public EntityInsertNestedName Name { get; set; } = null!;
		}

		// Nested complex-column .Set on entity Insert. EntitySetterBuilder groups nested columns into a
		// MemberMemberBinding so the leaf binds on its own sub-object type (Name.First on Name), not
		// (invalidly) on the entity root. Name.First comes from .Set; Name.Last is auto-derived from the item.
		[Test]
		public void Insert_NestedColumn([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db = GetDataContext(context);
			using var _  = db.CreateLocalTable<EntityInsertNestedRow>();

			db.GetTable<EntityInsertNestedRow>().Insert(
				new EntityInsertNestedRow { Id = 1, Name = new EntityInsertNestedName { First = "ins-first", Last = "seed-last" } },
				b => b.Set(x => x.Name.First, () => "set-first"));

			var row = db.GetTable<EntityInsertNestedRow>().Single();
			row.Name.First.ShouldBe("set-first");
			row.Name.Last .ShouldBe("seed-last");
		}

		#endregion

		#region #3721 — dynamic / Sql.Property columns

		// Dynamic-column store mapped onto the physical EntityInsertDynamicTest table; the "Name" column
		// is a dynamic (non-POCO) property reachable only through Sql.Property.
		[Table("EntityInsertDynamicTest")]
		sealed class EntityInsertDynamicStore
		{
			[PrimaryKey] public int Id { get; set; }

			[DynamicColumnsStore] public Dictionary<string, object> Values { get; set; } = new();
		}

		// Fixed-schema twin (same table name) used to materialise the physical table via CreateLocalTable.
		[Table("EntityInsertDynamicTest")]
		sealed class EntityInsertDynamicFullTable
		{
			[Column] public int     Id   { get; set; }
			[Column] public string? Name { get; set; }
		}

		static MappingSchema ConfigureEntityInsertDynamicSchema()
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<EntityInsertDynamicStore>()
					.HasPrimaryKey(e => e.Id)
					.DynamicColumnsStore(e => e.Values)
					.Property(x => Sql.Property<string?>(x, "Name"))
				.Build();

			return ms;
		}

		// #3721: insert a dynamic / Sql.Property (non-POCO) column value through the entity-builder
		// Insert .Set. The dynamic field resolves via Sql.Property (ColumnDescriptor.GetMemberAccessExpression),
		// and the .Set override now matches because BuildInsertSetter keys the override on the same
		// GetMemberAccessExpression form; the user-supplied value (() => "dyn-insert") is a client
		// constant that parameterises normally.
		[Test]
		public void Insert_Set_DynamicColumn([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db = GetDataContext(context, ConfigureEntityInsertDynamicSchema());
			using var _  = db.CreateLocalTable<EntityInsertDynamicFullTable>();

			var table = db.GetTable<EntityInsertDynamicStore>();

			table.Insert(
				new EntityInsertDynamicStore { Id = 1 },
				b => b.Set(x => Sql.Property<string?>(x, "Name"), () => "dyn-insert"));

			table.Single(r => r.Id == 1).Values["Name"].ShouldBe("dyn-insert");
		}

		// #3721: auto-derive a dynamic column value straight from the in-memory item's store dictionary
		// (no .Set override). The value parameterises as a DynamicColumnInfo member access;
		// ParametersContext.BuildParameter rewrites that access to the column's store-aware getter so the
		// parameter reads from the store dictionary instead of the throwing dummy getter.
		[Test]
		public void Insert_AutoDerive_DynamicColumn([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db = GetDataContext(context, ConfigureEntityInsertDynamicSchema());
			using var _  = db.CreateLocalTable<EntityInsertDynamicFullTable>();

			var table = db.GetTable<EntityInsertDynamicStore>();

			var item = new EntityInsertDynamicStore { Id = 1 };
			item.Values["Name"] = "auto-name";

			table.Insert(item, b => b);

			table.Single(r => r.Id == 1).Values["Name"].ShouldBe("auto-name");
		}

		#endregion
	}
}
