using System;
using System.Collections.Generic;
using System.Linq;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class ExplicitInterfaceTests : TestBase
	{
		interface IDate
		{
			DateTime? Date { get; }
		}

		interface IDate2
		{
			DateTime? Date { get; set; }
		}

		[Table("LinqDataTypes")]
		sealed class TestTable : IDate
		{
			[Column("GuidValue")] Guid? GuidValue { get; set; }
			[Column("BoolValue")] public bool? Bit { get; set; }

			private DateTime? _date;

			[Column("DateTimeValue", Storage = "_date")]
			DateTime? IDate.Date
			{
				get { return _date; }
			}
		}

		[Table("LinqDataTypes")]
		public class TestTable2 : IDate
		{
			[Column("GuidValue")] Guid?  GuidValue { get; set; }
			[Column("BoolValue")] public bool? Bit { get; set; }

			private DateTime? _date;

			[Column("DateTimeValue", Storage = "_date")]
			DateTime? IDate.Date => _date;
		}

		[Table("LinqDataTypes")]
		public class TestTable3 : IDate2
		{
			[Column("GuidValue")]     Guid?     GuidValue   { get; set; }
			[Column("BoolValue")]     public    bool? Bit   { get; set; }
			[Column("DateTimeValue")] DateTime? IDate2.Date { get; set; }
		}

		[Table("LinqDataTypes")]
		public class TestTable4 : IDate2
		{
			[Column("GuidValue")]            Guid?     GuidValue     { get; set; }
			[Column("BoolValue")]     public bool?     Bit           { get; set; }
			[Column("DateTimeValue")] public DateTime? DateTimeValue { get; set; }

			[ColumnAlias("DateTimeValue")]
			public DateTime? Date { get; set; }
		}

		static IQueryable<T> SelectNoDate<T>(IQueryable<T> items) where T : IDate
		{
			return items.Where(i => i.Date == null);
		}

		static IQueryable<T> SelectNoDate2<T>(IQueryable<T> items) where T : IDate2
		{
			return items.Where(i => i.Date == null);
		}

		[Test]
		public void ExplicitInterface1()
		{
			using var db = new DataConnection();
			var result = SelectNoDate(db.GetTable<TestTable>()).ToList();
		}

		[Test]
		public void ExplicitInterface2()
		{
			using var db = new DataConnection();
			var result = SelectNoDate(db.GetTable<TestTable2>()).ToList();
		}

		[Test]
		public void ExplicitInterface3()
		{
			using var db = new DataConnection();
			var result = SelectNoDate2(db.GetTable<TestTable3>()).ToList();
		}

		[Test]
		public void ExplicitInterface4()
		{
			using var db = new DataConnection();
			var result = SelectNoDate2(db.GetTable<TestTable4>()).ToList();
		}

		interface IKeyed
		{
			int Key { get; set; }
		}

		interface ITenant
		{
			int TenantId { get; set; }
		}

		[Table("ExplicitKey")]
		class ExplicitKeyRow : IKeyed
		{
			[PrimaryKey, Column("Id")] int            IKeyed.Key { get; set; }
			[Column]                   public string? Name       { get; set; }
		}

		[Table("ExplicitKey")]
		sealed class InheritedKeyRow : ExplicitKeyRow;

		[Table("ExplicitIdentity")]
		class ExplicitIdentityRow : IKeyed
		{
			[PrimaryKey, Identity, Column("Id")] int            IKeyed.Key { get; set; }
			[Column]                             public string? Name       { get; set; }
		}

		[Table("ExplicitIdentity")]
		sealed class InheritedIdentityRow : ExplicitIdentityRow;

		[Table("TenantRow")]
		sealed class PlainTenantRow
		{
			[PrimaryKey(0), Column] public int     Id       { get; set; }
			[PrimaryKey(1), Column] public int     TenantId { get; set; }
			[Column]                public string? Name     { get; set; }

			public static readonly PlainTenantRow[] Data =
			[
				new() { Id = 1, TenantId = 10, Name = "a" },
				new() { Id = 1, TenantId = 20, Name = "b" },
				new() { Id = 2, TenantId = 10, Name = "c" },
			];
		}

		[Table("TenantRow")]
		class ExplicitTenantRow : ITenant
		{
			[PrimaryKey(0), Column]             public int     Id               { get; set; }
			[PrimaryKey(1), Column("TenantId")] int            ITenant.TenantId { get; set; }
			[Column]                            public string? Name             { get; set; }
		}

		[Table("TenantRow")]
		sealed class InheritedTenantRow : ExplicitTenantRow;

		sealed class Details
		{
			[PrimaryKey, Identity] public int Version { get; set; }
		}

		[Table]
		[Column("Version", "Details.Version")]
		sealed class NestedByTypeRow
		{
			public Details Details { get; set; } = new();
		}

		[Table]
		sealed class NestedByMemberRow
		{
			[Column("Version", ".Version")] public Details Details { get; set; } = new();
		}

		static ColumnDescriptor GetColumn(Type entityType, string columnName)
		{
			return MappingSchema.Default
				.GetEntityDescriptor(entityType)
				.Columns
				.Single(c => c.ColumnName == columnName);
		}

		static T CreateKeyRow<T>(int id, string name)
			where T : ExplicitKeyRow, new()
		{
			var row = new T { Name = name };

			((IKeyed)row).Key = id;

			return row;
		}

		static T CreateTenantRow<T>(int id, int tenantId, string name)
			where T : ExplicitTenantRow, new()
		{
			var row = new T { Id = id, Name = name };

			((ITenant)row).TenantId = tenantId;

			return row;
		}

		static List<string> ReadTenantRows(IQueryable<PlainTenantRow> table)
		{
			var query =
				from r in table
				orderby r.Id, r.TenantId
				select r;

			return query
				.ToList()
				.ConvertAll(r => $"{r.Id}/{r.TenantId}/{r.Name}");
		}

		[TestCase(typeof(ExplicitTenantRow))]
		[TestCase(typeof(InheritedTenantRow))]
		public void PrimaryKeyOnExplicitMember(Type entityType)
		{
			var column = GetColumn(entityType, "TenantId");

			column.IsPrimaryKey.ShouldBeTrue();
			column.PrimaryKeyOrder.ShouldBe(1);
		}

		[TestCase(typeof(ExplicitIdentityRow))]
		[TestCase(typeof(InheritedIdentityRow))]
		public void IdentityOnExplicitMember(Type entityType)
		{
			var column = GetColumn(entityType, "Id");

			column.IsIdentity.ShouldBeTrue();
			column.SkipOnInsert.ShouldBeTrue();
			column.SkipOnUpdate.ShouldBeTrue();
		}

		[TestCase(typeof(NestedByTypeRow))]
		[TestCase(typeof(NestedByMemberRow))]
		public void KeyAndIdentityOfNestedMemberAreIgnored(Type entityType)
		{
			var column = GetColumn(entityType, "Version");

			column.IsPrimaryKey.ShouldBeFalse();
			column.IsIdentity.ShouldBeFalse();
		}

		[Test]
		public void UpdateByExplicitKey([DataSources] string context, [Values] bool inherited)
		{
			using var db = GetDataContext(context);

			if (inherited)
				Check<InheritedKeyRow>();
			else
				Check<ExplicitKeyRow>();

			void Check<T>()
				where T : ExplicitKeyRow, new()
			{
				using var tb = db.CreateLocalTable([CreateKeyRow<T>(1, "a"), CreateKeyRow<T>(2, "b")]);

				db.Update(CreateKeyRow<T>(1, "z"));

				var rows = tb
					.ToList()
					.Select(r => $"{((IKeyed)r).Key}/{r.Name}");

				rows.ShouldBe(["1/z", "2/b"], ignoreOrder: true);
			}
		}

		[Test]
		public void DeleteByExplicitKey([DataSources] string context, [Values] bool inherited)
		{
			using var db = GetDataContext(context);

			if (inherited)
				Check<InheritedKeyRow>();
			else
				Check<ExplicitKeyRow>();

			void Check<T>()
				where T : ExplicitKeyRow, new()
			{
				using var tb = db.CreateLocalTable([CreateKeyRow<T>(1, "a"), CreateKeyRow<T>(2, "b")]);

				db.Delete(CreateKeyRow<T>(1, "z"));

				var rows = tb
					.ToList()
					.Select(r => $"{((IKeyed)r).Key}/{r.Name}");

				rows.ShouldBe(["2/b"]);
			}
		}

		[Test]
		public void UpdateByExplicitKeyPart([DataSources] string context, [Values] bool inherited)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(PlainTenantRow.Data);

			if (inherited)
				db.Update(CreateTenantRow<InheritedTenantRow>(1, 20, "z"));
			else
				db.Update(CreateTenantRow<ExplicitTenantRow>(1, 20, "z"));

			var rows = ReadTenantRows(tb);

			rows.ShouldBe(["1/10/a", "1/20/z", "2/10/c"]);
		}

		[Test]
		public void DeleteByExplicitKeyPart([DataSources] string context, [Values] bool inherited)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(PlainTenantRow.Data);

			if (inherited)
				db.Delete(CreateTenantRow<InheritedTenantRow>(1, 10, "a"));
			else
				db.Delete(CreateTenantRow<ExplicitTenantRow>(1, 10, "a"));

			var rows = ReadTenantRows(tb);

			rows.ShouldBe(["1/20/b", "2/10/c"]);
		}

		// Needs a provider that joins the limited rows back to the updated table by its key, as SQLite and DuckDB do.
		[Test]
		public void UpdateLimitedRowsByExplicitKeyPart([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context, [Values] bool inherited)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(PlainTenantRow.Data);

			if (inherited)
				Update<InheritedTenantRow>();
			else
				Update<ExplicitTenantRow>();

			var rows = ReadTenantRows(tb);

			rows.ShouldBe(["1/10/z", "1/20/b", "2/10/c"]);

			void Update<T>()
				where T : ExplicitTenantRow
			{
				db.GetTable<T>()
					.Where(r => r.Id == 1)
					.OrderBy(r => r.Name)
					.Take(1)
					.Set(r => r.Name, "z")
					.Update();
			}
		}

		[Test]
		public void LeftJoinByPartOfExplicitKey([DataSources] string context, [Values] bool inherited)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(PlainTenantRow.Data);

			if (inherited)
				Check<InheritedTenantRow>();
			else
				Check<ExplicitTenantRow>();

			void Check<T>()
				where T : ExplicitTenantRow
			{
				// Id alone is not unique, so the join multiplies the rows and cannot be removed.
				var query =
					from a in db.GetTable<T>()
					from b in db.GetTable<T>()
						.LeftJoin(b => b.Id == a.Id)
					select a.Name;

				AssertQuery(query);
			}
		}

		// ClickHouse has no identity columns.
		[Test]
		public void InsertWithExplicitIdentity([DataSources(TestProvName.AllClickHouse)] string context, [Values] bool inherited)
		{
			using var db = GetDataContext(context);

			if (inherited)
				Check<InheritedIdentityRow>();
			else
				Check<ExplicitIdentityRow>();

			void Check<T>()
				where T : ExplicitIdentityRow, new()
			{
				using var tb = db.CreateLocalTable<T>();

				var id1 = db.InsertWithInt32Identity(new T { Name = "a" });
				var id2 = db.InsertWithInt32Identity(new T { Name = "b" });

				id2.ShouldNotBe(id1);

				var rows = tb
					.ToList()
					.Select(r => $"{((IKeyed)r).Key}/{r.Name}");

				rows.ShouldBe([$"{id1}/a", $"{id2}/b"], ignoreOrder: true);
			}
		}
	}
}
