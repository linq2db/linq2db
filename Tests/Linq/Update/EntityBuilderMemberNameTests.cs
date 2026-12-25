using System.Collections.Generic;
using System.Linq;

using LinqToDB;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.xUpdate
{
	/// <summary>
	/// Entity-builder <c>Update</c>, <c>Insert</c> and <c>Upsert</c> of a column whose member name contains a dot without
	/// being a path to a nested member: an explicit interface implementation or a dynamic column.
	/// </summary>
	[TestFixture]
	public class EntityBuilderMemberNameTests : TestBase
	{
		const int StoredValue = 1;
		const int ItemValue   = 7;

		// The type argument puts more dots into the names of the explicit members.
		public interface IVersioned<T>
		{
			int Version { get; set; }
		}

		public interface IRow
		{
			int     Id      { get; set; }
			int     Version { get; set; }
			Details Details { get; set; }
		}

		public class Details
		{
			public int Revision { get; set; }
		}

		// Both rows have a public property of the explicit member's name, mapped to another column.
		[Table("EntityBuilderMemberName")]
		[Column("Revision", "Details.Revision")]
		public class ExplicitRow : IRow, IVersioned<Details>
		{
			[PrimaryKey]           public int     Id                          { get; set; }
			[Column("OwnVersion")] public int     Version                     { get; set; }
			[Column("Version")]           int     IVersioned<Details>.Version { get; set; }
			                       public Details Details                     { get; set; } = new();
		}

		public abstract class ExplicitBase : IVersioned<Details>
		{
			[Column("Version")] int IVersioned<Details>.Version { get; set; }
		}

		[Table("EntityBuilderMemberName")]
		[Column("Revision", "Details.Revision")]
		public class InheritedExplicitRow : ExplicitBase, IRow
		{
			[PrimaryKey]           public int     Id      { get; set; }
			[Column("OwnVersion")] public int     Version { get; set; }
			                       public Details Details { get; set; } = new();
		}

		static T Create<T>(int id, int value)
			where T : class, IRow, IVersioned<Details>, new()
		{
			var row = new T
			{
				Id      = id,
				Details = new Details { Revision = value * 10 },
			};

			((IRow)row).Version                = -value;
			((IVersioned<Details>)row).Version = value;

			return row;
		}

		static void AssertRows<T>(ITable<T> table, params (int Id, int Value)[] expected)
			where T : class, IRow, IVersioned<Details>
		{
			var rows = table.ToArray();

			rows
				.OrderBy(r => r.Id)
				.Select(r => (r.Id, ((IVersioned<Details>)r).Version, ((IRow)r).Version, r.Details.Revision))
				.ShouldBe(expected.Select(e => (e.Id, e.Value, -e.Value, e.Value * 10)));
		}

		// Finding the column's member is independent of the provider.
		[Test]
		public void Update_ExplicitMember([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] bool inherited)
		{
			if (inherited)
				Update<InheritedExplicitRow>(context);
			else
				Update<ExplicitRow>(context);
		}

		void Update<T>(string context)
			where T : class, IRow, IVersioned<Details>, new()
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { Create<T>(1, StoredValue), Create<T>(2, StoredValue) });

			table.Update(Create<T>(1, ItemValue), b => b);

			AssertRows(table, (1, ItemValue), (2, StoredValue));
		}

		// Finding the column's member is independent of the provider.
		[Test]
		public void Insert_ExplicitMember([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] bool inherited)
		{
			if (inherited)
				Insert<InheritedExplicitRow>(context);
			else
				Insert<ExplicitRow>(context);
		}

		void Insert<T>(string context)
			where T : class, IRow, IVersioned<Details>, new()
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { Create<T>(1, StoredValue) });

			table.Insert(Create<T>(2, ItemValue), b => b);

			AssertRows(table, (1, StoredValue), (2, ItemValue));
		}

		// Finding the column's member is independent of the provider.
		[Test]
		public void Upsert_ExplicitMember([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] bool inherited)
		{
			if (inherited)
				Upsert<InheritedExplicitRow>(context);
			else
				Upsert<ExplicitRow>(context);
		}

		void Upsert<T>(string context)
			where T : class, IRow, IVersioned<Details>, new()
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { Create<T>(1, StoredValue) });

			table.Upsert(Create<T>(1, ItemValue), b => b);
			table.Upsert(Create<T>(2, ItemValue), b => b);

			AssertRows(table, (1, ItemValue), (2, ItemValue));
		}

		// Finding the column's member is independent of the provider. DuckDB runs a bulk Upsert as MERGE, SQLite refuses it.
		[Test]
		public void UpsertAsMerge_ExplicitMember([IncludeDataSources(true, TestProvName.AllDuckDB)] string context, [Values] bool inherited)
		{
			if (inherited)
				UpsertAsMerge<InheritedExplicitRow>(context);
			else
				UpsertAsMerge<ExplicitRow>(context);
		}

		void UpsertAsMerge<T>(string context)
			where T : class, IRow, IVersioned<Details>, new()
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { Create<T>(1, StoredValue) });

			table.Upsert(new[] { Create<T>(1, ItemValue), Create<T>(2, ItemValue) }, b => b);

			AssertRows(table, (1, ItemValue), (2, ItemValue));
		}

		// Merge() is not an entity-builder statement, but it finds the column's member by the same method, independent of
		// the provider. DuckDB: SQLite has no MERGE.
		[Test]
		public void Merge_ExplicitMember([IncludeDataSources(true, TestProvName.AllDuckDB)] string context, [Values] bool inherited)
		{
			if (inherited)
				Merge<InheritedExplicitRow>(context);
			else
				Merge<ExplicitRow>(context);
		}

		void Merge<T>(string context)
			where T : class, IRow, IVersioned<Details>, new()
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { Create<T>(1, StoredValue) });

			table
				.Merge()
				.Using(new[] { Create<T>(1, ItemValue), Create<T>(2, ItemValue) })
				.OnTargetKey()
				.UpdateWhenMatched()
				.InsertWhenNotMatched()
				.Merge();

			AssertRows(table, (1, ItemValue), (2, ItemValue));
		}

		const string DottedName = "Details.Version";

		[Table("EntityBuilderDottedColumn")]
		public class DynamicRow
		{
			[PrimaryKey]          public int                         Id     { get; set; }
			[DynamicColumnsStore] public IDictionary<string, object> Values { get; set; } = new Dictionary<string, object>();

			public static DynamicRow Create(int id, int value)
			{
				return new DynamicRow
				{
					Id     = id,
					Values = { [DottedName] = value },
				};
			}
		}

		static MappingSchema CreateDynamicColumnSchema()
		{
			return new FluentMappingBuilder()
				.Entity<DynamicRow>()
					.Property(x => Sql.Property<int>(x, DottedName))
				.Build()
				.MappingSchema;
		}

		// Finding the column's member is independent of the provider.
		[Test]
		public void Update_DynamicColumnWithDottedName([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context, CreateDynamicColumnSchema());
			using var table = db.CreateLocalTable(new[] { DynamicRow.Create(1, StoredValue) });

			table.Update(DynamicRow.Create(1, ItemValue), b => b);

			table.Single().Values[DottedName].ShouldBe(ItemValue);
		}

		// Finding the column's member is independent of the provider.
		[Test]
		public void Insert_DynamicColumnWithDottedName([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context, CreateDynamicColumnSchema());
			using var table = db.CreateLocalTable<DynamicRow>();

			table.Insert(DynamicRow.Create(1, ItemValue), b => b);

			table.Single().Values[DottedName].ShouldBe(ItemValue);
		}
	}
}
