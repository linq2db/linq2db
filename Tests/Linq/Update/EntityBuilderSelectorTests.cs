using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Linq;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;
using Tests.VisualBasic;

namespace Tests.xUpdate
{
	/// <summary>
	/// <c>Set</c> / <c>Ignore</c> selectors of the entity-builder <c>Update</c>, <c>Insert</c> and <c>Upsert</c> that name
	/// the column by a member other than the entity's own: an interface member or the base declaration of a property.
	/// </summary>
	[TestFixture]
	public class EntityBuilderSelectorTests : TestBase
	{
		// Every statement sets Version to SetValue and ignores Revision. The stored row, the item and SetValue
		// all differ, so a selector that is not recognised shows up as the item's value.
		const int StoredValue = 1;
		const int ItemValue   = 7;
		const int SetValue    = 42;

		public interface IVersioned
		{
			int  Version  { get; set; }
			int? Revision { get; set; }
		}

		public abstract class VersionedBase
		{
			public abstract int  Version  { get; set; }
			public virtual  int? Revision { get; set; }
		}

		[Table("EntityBuilderSelector")]
		public interface IEntityRow : IVersioned
		{
			[PrimaryKey]     int     Id       { get; set; }
			[Column]     new int     Version  { get; set; }
			[Column]     new int?    Revision { get; set; }
			[Column]         string? Name     { get; set; }
		}

		[Table("EntityBuilderSelector")]
		public class InterfaceRow : IEntityRow
		{
			[PrimaryKey] public int     Id       { get; set; }
			[Column]     public int     Version  { get; set; }
			[Column]     public int?    Revision { get; set; }
			[Column]     public string? Name     { get; set; }

			public static InterfaceRow Stored(int id) => new() { Id = id, Version = StoredValue, Revision = StoredValue, Name = "stored" };
			public static InterfaceRow Item  (int id) => new() { Id = id, Version = ItemValue,   Revision = ItemValue,   Name = "item"   };
		}

		[Table("EntityBuilderSelector")]
		public class OverrideRow : VersionedBase
		{
			[PrimaryKey] public          int     Id       { get; set; }
			[Column]     public override int     Version  { get; set; }
			[Column]     public override int?    Revision { get; set; }
			[Column]     public          string? Name     { get; set; }

			public static OverrideRow Stored(int id) => new() { Id = id, Version = StoredValue, Revision = StoredValue, Name = "stored" };
			public static OverrideRow Item  (int id) => new() { Id = id, Version = ItemValue,   Revision = ItemValue,   Name = "item"   };
		}

		static void UpdateThroughInterface<T>(ITable<T> table, T item)
			where T : class, IVersioned
		{
			table.Update(
				item,
				b => b
					.Set(x => x.Version, () => SetValue)
					.Ignore(x => x.Revision));
		}

		static void InsertThroughInterface<T>(ITable<T> table, T item)
			where T : class, IVersioned
		{
			table.Insert(
				item,
				b => b
					.Set(x => x.Version, () => SetValue)
					.Ignore(x => x.Revision));
		}

		static Expression<Func<IUpsertSpec<T>, IUpsertSpec<T>>> UpsertRootThroughInterface<T>()
			where T : class, IVersioned
		{
			return u => u
				.Set(x => x.Version, () => SetValue)
				.Ignore(x => x.Revision);
		}

		static Expression<Func<IUpsertSpec<T>, IUpsertSpec<T>>> UpsertBranchesThroughInterface<T>()
			where T : class, IVersioned
		{
			return u => u
				.Insert(i => i
					.Set(x => x.Version, () => SetValue)
					.Ignore(x => x.Revision))
				.Update(v => v
					.Set(x => x.Version, () => SetValue)
					.Ignore(x => x.Revision));
		}

		static readonly Expression<Func<IUpsertSpec<OverrideRow>, IUpsertSpec<OverrideRow>>> UpsertRootOverridden =
			u => u
				.Set(x => x.Version, () => SetValue)
				.Ignore(x => x.Revision);

		static readonly Expression<Func<IUpsertSpec<OverrideRow>, IUpsertSpec<OverrideRow>>> UpsertBranchesOverridden =
			u => u
				.Insert(i => i
					.Set(x => x.Version, () => SetValue)
					.Ignore(x => x.Revision))
				.Update(v => v
					.Set(x => x.Version, () => SetValue)
					.Ignore(x => x.Revision));

		// Selector matching is independent of the provider.
		[Test]
		public void Update_InterfaceMember([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { InterfaceRow.Stored(1) });

			UpdateThroughInterface(table, InterfaceRow.Item(1));

			var row = table.Single();

			row.Name    .ShouldBe("item");
			row.Version .ShouldBe(SetValue);
			row.Revision.ShouldBe(StoredValue);
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Update_CastToInterface([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { InterfaceRow.Stored(1) });

			table.Update(
				InterfaceRow.Item(1),
				b => b
					.Set(x => ((IVersioned)x).Version, () => SetValue)
					.Ignore(x => ((IVersioned)x).Revision));

			var row = table.Single();

			row.Name    .ShouldBe("item");
			row.Version .ShouldBe(SetValue);
			row.Revision.ShouldBe(StoredValue);
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Update_AsInterface([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { InterfaceRow.Stored(1) });

			table.Update(
				InterfaceRow.Item(1),
				b => b
					.Set(x => (x as IVersioned)!.Version, () => SetValue)
					.Ignore(x => (x as IVersioned)!.Revision));

			var row = table.Single();

			row.Name    .ShouldBe("item");
			row.Version .ShouldBe(SetValue);
			row.Revision.ShouldBe(StoredValue);
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Update_InterfaceEntity([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { InterfaceRow.Stored(1) });

			UpdateThroughInterface(db.GetTable<IEntityRow>(), InterfaceRow.Item(1));

			var row = table.Single();

			row.Name    .ShouldBe("item");
			row.Version .ShouldBe(SetValue);
			row.Revision.ShouldBe(StoredValue);
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Update_OverriddenProperty([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { OverrideRow.Stored(1) });

			table.Update(
				OverrideRow.Item(1),
				b => b
					.Set(x => x.Version, () => SetValue)
					.Ignore(x => x.Revision));

			var row = table.Single();

			row.Name    .ShouldBe("item");
			row.Version .ShouldBe(SetValue);
			row.Revision.ShouldBe(StoredValue);
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Insert_InterfaceMember([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<InterfaceRow>();

			InsertThroughInterface(table, InterfaceRow.Item(1));

			var row = table.Single();

			row.Name    .ShouldBe("item");
			row.Version .ShouldBe(SetValue);
			row.Revision.ShouldBeNull();
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Insert_OverriddenProperty([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<OverrideRow>();

			table.Insert(
				OverrideRow.Item(1),
				b => b
					.Set(x => x.Version, () => SetValue)
					.Ignore(x => x.Revision));

			var row = table.Single();

			row.Name    .ShouldBe("item");
			row.Version .ShouldBe(SetValue);
			row.Revision.ShouldBeNull();
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Upsert_InterfaceMember([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] bool atRoot)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { InterfaceRow.Stored(1) });

			var configure = atRoot ? UpsertRootThroughInterface<InterfaceRow>() : UpsertBranchesThroughInterface<InterfaceRow>();

			// Id 1 exists and is updated, Id 2 is inserted.
			table.Upsert(InterfaceRow.Item(1), configure);
			table.Upsert(InterfaceRow.Item(2), configure);

			var rows = table
				.OrderBy(r => r.Id)
				.Select(r => new UpsertedValues(r.Name, r.Version, r.Revision))
				.ToArray();

			AssertUpserted(rows);
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Upsert_OverriddenProperty([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] bool atRoot)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { OverrideRow.Stored(1) });

			var configure = atRoot ? UpsertRootOverridden : UpsertBranchesOverridden;

			// Id 1 exists and is updated, Id 2 is inserted.
			table.Upsert(OverrideRow.Item(1), configure);
			table.Upsert(OverrideRow.Item(2), configure);

			var rows = table
				.OrderBy(r => r.Id)
				.Select(r => new UpsertedValues(r.Name, r.Version, r.Revision))
				.ToArray();

			AssertUpserted(rows);
		}

		// Selector matching is independent of the provider. DuckDB runs a bulk Upsert as MERGE, SQLite refuses it.
		[Test]
		public void UpsertAsMerge_InterfaceMember([IncludeDataSources(true, TestProvName.AllDuckDB)] string context, [Values] bool atRoot)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { InterfaceRow.Stored(1) });

			var configure = atRoot ? UpsertRootThroughInterface<InterfaceRow>() : UpsertBranchesThroughInterface<InterfaceRow>();

			table.Upsert(new[] { InterfaceRow.Item(1), InterfaceRow.Item(2) }, configure);

			var rows = table
				.OrderBy(r => r.Id)
				.Select(r => new UpsertedValues(r.Name, r.Version, r.Revision))
				.ToArray();

			AssertUpserted(rows);
		}

		// Selector matching is independent of the provider. DuckDB runs a bulk Upsert as MERGE, SQLite refuses it.
		[Test]
		public void UpsertAsMerge_OverriddenProperty([IncludeDataSources(true, TestProvName.AllDuckDB)] string context, [Values] bool atRoot)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { OverrideRow.Stored(1) });

			var configure = atRoot ? UpsertRootOverridden : UpsertBranchesOverridden;

			table.Upsert(new[] { OverrideRow.Item(1), OverrideRow.Item(2) }, configure);

			var rows = table
				.OrderBy(r => r.Id)
				.Select(r => new UpsertedValues(r.Name, r.Version, r.Revision))
				.ToArray();

			AssertUpserted(rows);
		}

		sealed record UpsertedValues(string? Name, int Version, int? Revision);

		static void AssertUpserted(UpsertedValues[] rows)
		{
			rows.Length.ShouldBe(2);

			rows[0].Name    .ShouldBe("item");
			rows[0].Version .ShouldBe(SetValue);
			rows[0].Revision.ShouldBe(StoredValue);

			rows[1].Name    .ShouldBe("item");
			rows[1].Version .ShouldBe(SetValue);
			rows[1].Revision.ShouldBeNull();
		}

		// The interface is implemented by a base class of another assembly that does not declare it, so the
		// interface map points at a method that belongs to no property.
		[Table("EntityBuilderSelectorExternal")]
		public class ExternalBaseRow : PersonBaseExternal, IMappedId
		{
			[PrimaryKey] public int     Key  { get; set; }
			[Column]     public string? Name { get; set; }
		}

		// The column is not the property that implements IMappedId.Id.
		[Table("EntityBuilderSelectorExternal")]
		public class ExternalBaseHiddenRow : PersonBaseExternal, IMappedId
		{
			[PrimaryKey]         public     int     Key { get; set; }
			[Column("PersonID")] public new string? Id  { get; set; }
		}

		static void UpdateSetId<T>(ITable<T> table, T item)
			where T : class, IMappedId
		{
			table.Update(item, b => b.Set(x => x.Id, () => SetValue));
		}

		static void UpdateIgnoreId<T>(ITable<T> table, T item)
			where T : class, IMappedId
		{
			table.Update(item, b => b.Ignore(x => x.Id));
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Update_InterfaceMemberOfExternalBase([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[]
			{
				new ExternalBaseRow { Key = 1, Id = StoredValue, Name = "stored" },
				new ExternalBaseRow { Key = 2, Id = StoredValue, Name = "stored" },
			});

			UpdateSetId   (table, new ExternalBaseRow { Key = 1, Id = ItemValue, Name = "item" });
			UpdateIgnoreId(table, new ExternalBaseRow { Key = 2, Id = ItemValue, Name = "item" });

			var rows = table
				.OrderBy(r => r.Key)
				.ToArray();

			rows.Length.ShouldBe(2);

			rows[0].Name.ShouldBe("item");
			rows[0].Id  .ShouldBe(SetValue);

			rows[1].Name.ShouldBe("item");
			rows[1].Id  .ShouldBe(StoredValue);
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Update_IgnoreInterfaceMemberBesideHidingColumn([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new ExternalBaseHiddenRow { Key = 1, Id = "stored" } });

			UpdateIgnoreId(table, new ExternalBaseHiddenRow { Key = 1, Id = "item" });

			var row = table.Single();

			row.Id.ShouldBe("item");
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Update_InterfaceMemberImplementedUnderAnotherName([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[]
			{
				new VBTests.RenamedIdRow { Key = 1, PersonNumber = StoredValue, Name = "stored" },
				new VBTests.RenamedIdRow { Key = 2, PersonNumber = StoredValue, Name = "stored" },
			});

			UpdateSetId   (table, new VBTests.RenamedIdRow { Key = 1, PersonNumber = ItemValue, Name = "item" });
			UpdateIgnoreId(table, new VBTests.RenamedIdRow { Key = 2, PersonNumber = ItemValue, Name = "item" });

			var rows = table
				.OrderBy(r => r.Key)
				.ToArray();

			rows.Length.ShouldBe(2);

			rows[0].Name        .ShouldBe("item");
			rows[0].PersonNumber.ShouldBe(SetValue);

			rows[1].Name        .ShouldBe("item");
			rows[1].PersonNumber.ShouldBe(StoredValue);
		}

		public interface IDetails
		{
			int  Version  { get; set; }
			int? Revision { get; set; }
		}

		public class Details : IDetails
		{
			public int  Version  { get; set; }
			public int? Revision { get; set; }

			public int  VersionField;
			public int? RevisionField;
		}

		public interface IHasDetails
		{
			Details Details { get; set; }
		}

		public interface IHasCovariantDetails<out T>
		{
			T Details { get; }
		}

		public abstract class DetailsBase
		{
			public abstract Details Details { get; set; }
		}

		[Table("EntityBuilderSelectorNested")]
		[Column("Version",       "Details.Version")]
		[Column("Revision",      "Details.Revision")]
		[Column("VersionField",  "Details.VersionField")]
		[Column("RevisionField", "Details.RevisionField")]
		public class NestedInterfaceRow : IHasDetails, IHasCovariantDetails<Details>
		{
			[PrimaryKey] public int     Id      { get; set; }
			             public Details Details { get; set; } = new();
		}

		[Table("EntityBuilderSelectorNested")]
		[Column("Version",       "Details.Version")]
		[Column("Revision",      "Details.Revision")]
		[Column("VersionField",  "Details.VersionField")]
		[Column("RevisionField", "Details.RevisionField")]
		public class NestedOverrideRow : DetailsBase
		{
			[PrimaryKey] public          int     Id      { get; set; }
			             public override Details Details { get; set; } = new();
		}

		static Details CreateDetails(int value)
		{
			return new() { Version = value, Revision = value, VersionField = value, RevisionField = value };
		}

		static void UpdateThroughDetailsInterface<T>(ITable<T> table, T item)
			where T : class, IHasDetails
		{
			table.Update(
				item,
				b => b
					.Set(x => x.Details.Version, () => SetValue)
					.Set(x => x.Details.VersionField, () => SetValue)
					.Ignore(x => x.Details.Revision)
					.Ignore(x => x.Details.RevisionField));
		}

		static void UpdateThroughCovariantDetails<T>(ITable<T> table, T item)
			where T : class, IHasCovariantDetails<IDetails>
		{
			table.Update(
				item,
				b => b
					.Set(x => x.Details.Version, () => SetValue)
					.Ignore(x => x.Details.Revision));
		}

		static void AssertDetails(Details details)
		{
			details.Version      .ShouldBe(SetValue);
			details.VersionField .ShouldBe(SetValue);
			details.Revision     .ShouldBe(StoredValue);
			details.RevisionField.ShouldBe(StoredValue);
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Update_NestedColumnOfInterfaceMember([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new NestedInterfaceRow { Id = 1, Details = CreateDetails(StoredValue) } });

			UpdateThroughDetailsInterface(table, new NestedInterfaceRow { Id = 1, Details = CreateDetails(ItemValue) });

			AssertDetails(table.Single().Details);
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Update_NestedColumnOfOverriddenProperty([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new NestedOverrideRow { Id = 1, Details = CreateDetails(StoredValue) } });

			table.Update(
				new NestedOverrideRow { Id = 1, Details = CreateDetails(ItemValue) },
				b => b
					.Set(x => x.Details.Version, () => SetValue)
					.Set(x => x.Details.VersionField, () => SetValue)
					.Ignore(x => x.Details.Revision)
					.Ignore(x => x.Details.RevisionField));

			AssertDetails(table.Single().Details);
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Update_NestedColumnNamedThroughInterface([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new NestedInterfaceRow { Id = 1, Details = CreateDetails(StoredValue) } });

			table.Update(
				new NestedInterfaceRow { Id = 1, Details = CreateDetails(ItemValue) },
				b => b
					.Set(x => ((IDetails)x.Details).Version, () => SetValue)
					.Ignore(x => ((IDetails)x.Details).Revision));

			var details = table.Single().Details;

			details.Version .ShouldBe(SetValue);
			details.Revision.ShouldBe(StoredValue);
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Update_NestedColumnOfCovariantInterfaceMember([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new NestedInterfaceRow { Id = 1, Details = CreateDetails(StoredValue) } });

			UpdateThroughCovariantDetails(table, new NestedInterfaceRow { Id = 1, Details = CreateDetails(ItemValue) });

			var details = table.Single().Details;

			details.Version .ShouldBe(SetValue);
			details.Revision.ShouldBe(StoredValue);
		}

		public class HiddenBase
		{
			public int  Version  { get; set; }
			public int? Revision { get; set; }
		}

		[Table("EntityBuilderSelector")]
		public class HidingRow : HiddenBase
		{
			[PrimaryKey] public     int     Id       { get; set; }
			[Column]     public new int     Version  { get; set; }
			[Column]     public new int?    Revision { get; set; }
			[Column]     public     string? Name     { get; set; }
		}

		static void UpdateThroughHiddenBase<T>(ITable<T> table, T item)
			where T : HiddenBase
		{
			table.Update(
				item,
				b => b
					.Set(x => x.Version, () => SetValue)
					.Ignore(x => x.Revision));
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Update_HiddenProperty([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new HidingRow { Id = 1, Version = StoredValue, Revision = StoredValue, Name = "stored" } });

			UpdateThroughHiddenBase(table, new HidingRow { Id = 1, Version = ItemValue, Revision = ItemValue, Name = "item" });

			var row = table.Single();

			row.Name    .ShouldBe("item");
			row.Version .ShouldBe(SetValue);
			row.Revision.ShouldBe(StoredValue);
		}

		public interface IExplicitRow
		{
			int     Id      { get; set; }
			string? Name    { get; set; }
			int     Version { get; set; }
		}

		// Both rows have a public property of the explicit member's name, mapped to another column.
		[Table("EntityBuilderSelector")]
		public class ExplicitRow : IExplicitRow, IVersioned
		{
			[PrimaryKey]           public int     Id                  { get; set; }
			[Column]               public string? Name                { get; set; }
			[Column("OwnVersion")] public int     Version             { get; set; }
			[Column("Version")]           int     IVersioned.Version  { get; set; }
			[Column("Revision")]          int?    IVersioned.Revision { get; set; }
		}

		public abstract class ExplicitBase : IVersioned
		{
			[Column("Version")]  int  IVersioned.Version  { get; set; }
			[Column("Revision")] int? IVersioned.Revision { get; set; }
		}

		[Table("EntityBuilderSelector")]
		public class InheritedExplicitRow : ExplicitBase, IExplicitRow
		{
			[PrimaryKey]           public int     Id      { get; set; }
			[Column]               public string? Name    { get; set; }
			[Column("OwnVersion")] public int     Version { get; set; }
		}

		static T CreateExplicit<T>(int id, int value, string name)
			where T : class, IExplicitRow, IVersioned, new()
		{
			var row = new T { Id = id, Name = name };

			((IExplicitRow)row).Version = -value;
			((IVersioned)row).Version   = value;
			((IVersioned)row).Revision  = value;

			return row;
		}

		static UpsertedValues[] ReadExplicit<T>(ITable<T> table)
			where T : class, IExplicitRow, IVersioned
		{
			var rows = table.ToArray();

			// No selector names the public Version, so it always holds the item's value.
			rows.ShouldAllBe(r => ((IExplicitRow)r).Version == -ItemValue);

			return rows
				.OrderBy(r => r.Id)
				.Select(r => new UpsertedValues(r.Name, ((IVersioned)r).Version, ((IVersioned)r).Revision))
				.ToArray();
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Update_ExplicitImplementation([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] bool inherited)
		{
			if (inherited)
				UpdateExplicit<InheritedExplicitRow>(context);
			else
				UpdateExplicit<ExplicitRow>(context);
		}

		void UpdateExplicit<T>(string context)
			where T : class, IExplicitRow, IVersioned, new()
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { CreateExplicit<T>(1, StoredValue, "stored") });

			UpdateThroughInterface(table, CreateExplicit<T>(1, ItemValue, "item"));

			ReadExplicit(table)
				.ShouldBe([new UpsertedValues("item", SetValue, StoredValue)]);
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Insert_ExplicitImplementation([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] bool inherited)
		{
			if (inherited)
				InsertExplicit<InheritedExplicitRow>(context);
			else
				InsertExplicit<ExplicitRow>(context);
		}

		void InsertExplicit<T>(string context)
			where T : class, IExplicitRow, IVersioned, new()
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<T>();

			InsertThroughInterface(table, CreateExplicit<T>(1, ItemValue, "item"));

			ReadExplicit(table)
				.ShouldBe([new UpsertedValues("item", SetValue, null)]);
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Upsert_ExplicitImplementation([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] bool inherited)
		{
			if (inherited)
				UpsertExplicit<InheritedExplicitRow>(context);
			else
				UpsertExplicit<ExplicitRow>(context);
		}

		void UpsertExplicit<T>(string context)
			where T : class, IExplicitRow, IVersioned, new()
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { CreateExplicit<T>(1, StoredValue, "stored") });

			var configure = UpsertRootThroughInterface<T>();

			// Id 1 exists and is updated, Id 2 is inserted.
			table.Upsert(CreateExplicit<T>(1, ItemValue, "item"), configure);
			table.Upsert(CreateExplicit<T>(2, ItemValue, "item"), configure);

			AssertUpserted(ReadExplicit(table));
		}

		// Selector matching is independent of the provider. DuckDB runs a bulk Upsert as MERGE, SQLite refuses it.
		[Test]
		public void UpsertAsMerge_ExplicitImplementation([IncludeDataSources(true, TestProvName.AllDuckDB)] string context, [Values] bool inherited)
		{
			if (inherited)
				UpsertExplicitAsMerge<InheritedExplicitRow>(context);
			else
				UpsertExplicitAsMerge<ExplicitRow>(context);
		}

		void UpsertExplicitAsMerge<T>(string context)
			where T : class, IExplicitRow, IVersioned, new()
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { CreateExplicit<T>(1, StoredValue, "stored") });

			table.Upsert(new[] { CreateExplicit<T>(1, ItemValue, "item"), CreateExplicit<T>(2, ItemValue, "item") }, UpsertRootThroughInterface<T>());

			AssertUpserted(ReadExplicit(table));
		}

		public interface IUnrelated
		{
			int Version { get; set; }
		}

		public class Unrelated
		{
			public int Version { get; set; }
		}

		public interface INamed<out T>
		{
			T Name { get; }
		}

		[Table("EntityBuilderSelector")]
		public class PartlyMappedRow : INamed<string?>
		{
			[PrimaryKey]                  public int     Id        { get; set; }
			[Column]                      public int     Version   { get; set; }
			[Column]                      public string? Name      { get; set; }
			[Column(SkipOnInsert = true)] public int?    Generated { get; set; }
			[NotColumn]                   public int     NotMapped { get; set; }
			[NotColumn]                   public int[]   Numbers   { get; set; } = [];
		}

		public interface IReadVersion
		{
			int Version { get; }
		}

		public class ReadVersionBase : IReadVersion
		{
			public virtual int Version { get; set; }
		}

		// The getter that implements the interface belongs to no property this type exposes.
		[Table("EntityBuilderSelector")]
		public class SetterOverrideRow : ReadVersionBase
		{
			[PrimaryKey] public          int     Id      { get; set; }
			[NotColumn]  public override int     Version { set => base.Version = value; }
			[Column]     public          string? Name    { get; set; }
		}

		static void UpdateIgnoreReadVersion<T>(ITable<T> table, T item)
			where T : class, IReadVersion
		{
			table.Update(item, b => b.Ignore(x => x.Version));
		}

		public interface IStamped
		{
			int? Stamp { get; set; }
		}

		public abstract class StampedBase : IStamped
		{
			[Column("Stamp", SkipOnInsert = true, SkipOnUpdate = true)] int? IStamped.Stamp { get; set; }
		}

		// The Stamp column belongs to a private member of the base class and is listed before the nested column.
		[Table("EntityBuilderSelectorStamped")]
		[Column("Version", "Details.Version")]
		public class StampedRow : StampedBase
		{
			[PrimaryKey] public int     Id        { get; set; }
			[NotColumn]  public int     NotMapped { get; set; }
			             public Details Details   { get; set; } = new();
		}

		[Table("EntityBuilderSelectorInheritance")]
		[InheritanceMapping(Code = 1, Type = typeof(InheritedRow), IsDefault = true)]
		public abstract class InheritanceRow
		{
			[PrimaryKey]                     public int Id        { get; set; }
			[Column(IsDiscriminator = true)] public int Kind      { get; set; }
			[Column]                         public int Version   { get; set; }
			[NotColumn]                      public int NotMapped { get; set; }
		}

		// Revision is a column of InheritanceRow too, which has no such member.
		[Column("Revision", "Details.Revision", SkipOnInsert = true, SkipOnUpdate = true)]
		public class InheritedRow : InheritanceRow
		{
			public Details Details { get; set; } = new();

			public static InheritedRow Create(int value) => new() { Id = 1, Kind = 1, Version = value };
		}

		static void AssertSetWithoutColumn(string selector, string entity, Action execute)
		{
			Assert.That(
				() => execute(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains($"The Set selector '{selector}' does not name a column of '{entity}'."));
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Set_WithoutColumn_Throws([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new PartlyMappedRow { Id = 1, Version = StoredValue } });

			var item = new PartlyMappedRow { Id = 1, Version = ItemValue };

			AssertThrows("x.NotMapped", () => table.Update(item, b => b.Set(x => x.NotMapped, () => SetValue)));
			AssertThrows("x.NotMapped", () => table.Insert(item, b => b.Set(x => x.NotMapped, () => SetValue)));

			AssertThrows("x.NotMapped", () => table.Upsert(item, u => u.Set(x => x.NotMapped, () => SetValue)));
			AssertThrows("x.NotMapped", () => table.Upsert(item, u => u.Insert(b => b.Set(x => x.NotMapped, () => SetValue))));
			AssertThrows("x.NotMapped", () => table.Upsert(item, u => u.Update(b => b.Set(x => x.NotMapped, () => SetValue))));

			AssertThrows("x.Unknown",                       () => table.Update(item, b => b.Set(x => Sql.Property<int>(x, "Unknown"), () => SetValue)));
			AssertThrows("((IUnrelated)(object)x).Version", () => table.Update(item, b => b.Set(x => ((IUnrelated)(object)x).Version, () => SetValue)));
			AssertThrows("((Unrelated)(object)x).Version",  () => table.Update(item, b => b.Set(x => ((Unrelated)(object)x).Version, () => SetValue)));

			object? name = "name";

			AssertThrows("((INamed<object>)x).Name", () => table.Update(item, b => b.Set(x => ((INamed<object?>)x).Name, () => name)));

			var row = table.Single();

			row.Version.ShouldBe(StoredValue);

			void AssertThrows(string selector, Action execute)
			{
				AssertSetWithoutColumn(selector, nameof(PartlyMappedRow), execute);
			}
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Set_BesidePrivateColumnOfBaseClass([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new StampedRow { Id = 1, Details = CreateDetails(StoredValue) } });

			var item = new StampedRow { Id = 1, Details = CreateDetails(ItemValue) };

			table.Update(item, b => b.Set(x => x.Details.Version, () => SetValue));

			var version = table
				.Select(r => r.Details.Version)
				.Single();

			version.ShouldBe(SetValue);

			AssertSetWithoutColumn("x.NotMapped", nameof(StampedRow), () => table.Update(item, b => b.Set(x => x.NotMapped, () => SetValue)));
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Set_BesideColumnOfDerivedType([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<InheritanceRow>();

			table.Insert(InheritedRow.Create(StoredValue), b => b);
			table.Update(InheritedRow.Create(ItemValue), b => b.Set(x => x.Version, () => SetValue));

			var version = table
				.Select(r => r.Version)
				.Single();

			version.ShouldBe(SetValue);

			AssertSetWithoutColumn(
				"x.NotMapped",
				nameof(InheritanceRow),
				() => table.Update(InheritedRow.Create(ItemValue), b => b.Set(x => x.NotMapped, () => SetValue)));
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Ignore_WithoutColumn([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new PartlyMappedRow { Id = 1, Version = StoredValue } });

			table.Update(
				new PartlyMappedRow { Id = 1, Version = ItemValue },
				b => b
					.Ignore(x => x.NotMapped)
					.Ignore(x => ((ICollection<int>)x.Numbers).IsReadOnly));

			var row = table.Single();

			row.Version.ShouldBe(ItemValue);
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Ignore_InterfaceMemberWithoutColumnAndGetter([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new SetterOverrideRow { Id = 1, Name = "stored" } });

			UpdateIgnoreReadVersion(table, new SetterOverrideRow { Id = 1, Name = "item" });

			var row = table.Single();

			row.Name.ShouldBe("item");
		}

		// Selector matching is independent of the provider.
		[Test]
		public void Set_ColumnTheStatementSkips([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new PartlyMappedRow { Id = 1, Version = StoredValue } });

			// UPDATE does not write the key, INSERT does not write a SkipOnInsert column.
			table.Update(new PartlyMappedRow { Id = 1, Version = ItemValue }, b => b.Set(x => x.Id, () => SetValue));
			table.Upsert(new PartlyMappedRow { Id = 2, Version = ItemValue }, u => u.Set(x => x.Generated, () => SetValue));

			var rows = table
				.OrderBy(r => r.Id)
				.ToArray();

			rows.Length.ShouldBe(2);

			rows[0].Id     .ShouldBe(1);
			rows[0].Version.ShouldBe(ItemValue);

			rows[1].Id       .ShouldBe(2);
			rows[1].Version  .ShouldBe(ItemValue);
			rows[1].Generated.ShouldBeNull();
		}
	}
}
