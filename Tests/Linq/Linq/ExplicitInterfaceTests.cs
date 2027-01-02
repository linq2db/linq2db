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

		interface IVersioned
		{
			int Version { get; set; }
		}

		[Table("ExplicitNamedRow")]
		[Column("Id", "Tests.Linq.ExplicitInterfaceTests.IVersioned.Version")]
		sealed class ExplicitNamedRow : IVersioned
		{
			int IVersioned.Version { get; set; }

			[Column] public string? Name { get; set; }
		}

		// A mapping rule, independent of the provider: SQLite runs it without a server.
		[ActiveIssue(6792, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Instance property or field with name Tests not found on type Tests.Linq.ExplicitInterfaceTests+ExplicitNamedRow",
			Details = "The full name of the explicit member is refused with an exception. Measured on SQLite.MS and SQLite.Classic, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6792")]
		public void TypeLevelColumnNamesExplicitInterfaceMember([IncludeDataSources(true, TestProvName.AllSQLiteBase)] string context)
		{
			var row = new ExplicitNamedRow { Name = "first" };
			((IVersioned)row).Version = 5;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { row });

			var columns = db.MappingSchema
				.GetEntityDescriptor(typeof(ExplicitNamedRow))
				.Columns;

			columns.ShouldContain(c => c.ColumnName == "Id");

			var actual = table.Single();

			((IVersioned)actual)
				.Version
				.ShouldBe(5);
			actual.Name.ShouldBe("first");
		}

		[Table("ExplicitKeyRow")]
		sealed class ExplicitKeyRow : IVersioned
		{
			[PrimaryKey] int IVersioned.Version { get; set; }

			[Column] public string? Name { get; set; }
		}

		// A mapping rule, independent of the provider: SQLite runs it without a server.
		[ActiveIssue(6793, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should contain an element satisfying the condition{0}but does not",
			Details = "The explicit member with [PrimaryKey] has no column. Measured on SQLite.MS and SQLite.Classic, direct and remote; the update and read after it were not measured. A refusal turns this red too.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6793")]
		public void ExplicitInterfacePrimaryKeyMemberIsNotIgnored([IncludeDataSources(true, TestProvName.AllSQLiteBase)] string context)
		{
			var row = new ExplicitKeyRow { Name = "first" };
			((IVersioned)row).Version = 5;

			using var db = GetDataContext(context);

			var columns = db.MappingSchema
				.GetEntityDescriptor(typeof(ExplicitKeyRow))
				.Columns;

			columns.ShouldContain(c => c.MemberName.EndsWith("Version", StringComparison.Ordinal) && c.IsPrimaryKey);

			using var table = db.CreateLocalTable(new[] { row });

			row.Name = "second";
			db.Update(row);

			var actual = table.Single();

			((IVersioned)actual)
				.Version
				.ShouldBe(5);
			actual.Name.ShouldBe("second");
		}

		[Table("ExplicitIdentityRow")]
		sealed class ExplicitIdentityRow : IVersioned
		{
			[Identity] int IVersioned.Version { get; set; }

			[Column] public string? Name { get; set; }
		}

		// A mapping rule, independent of the provider: SQLite runs it without a server.
		[ActiveIssue(6793, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should contain an element satisfying the condition{0}but does not",
			Details = "The explicit member with [Identity] has no column. Measured on SQLite.MS and SQLite.Classic, direct and remote; the insert and read after it were not measured. A refusal turns this red too.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6793")]
		public void ExplicitInterfaceIdentityMemberIsNotIgnored([IncludeDataSources(true, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);

			var columns = db.MappingSchema
				.GetEntityDescriptor(typeof(ExplicitIdentityRow))
				.Columns;

			columns.ShouldContain(c => c.MemberName.EndsWith("Version", StringComparison.Ordinal) && c.IsIdentity);

			using var table = db.CreateLocalTable<ExplicitIdentityRow>();

			db.Insert(new ExplicitIdentityRow { Name = "first" });

			var actual = table.Single();

			((IVersioned)actual)
				.Version
				.ShouldBe(1);
			actual.Name.ShouldBe("first");
		}

		[Table("ExplicitNullableRow")]
		sealed class ExplicitNullableRow : IVersioned
		{
			[Nullable] int IVersioned.Version { get; set; }

			[Column] public string? Name { get; set; }
		}

		// A mapping rule, independent of the provider: SQLite runs it without a server.
		[ActiveIssue(6793, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should contain an element satisfying the condition{0}but does not",
			Details = "The explicit member with [Nullable] has no column. Measured on SQLite.MS and SQLite.Classic, direct and remote; the read after it was not measured. A refusal turns this red too.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6793")]
		public void ExplicitInterfaceNullableMemberIsNotIgnored([IncludeDataSources(true, TestProvName.AllSQLiteBase)] string context)
		{
			var row = new ExplicitNullableRow { Name = "first" };
			((IVersioned)row).Version = 5;

			using var db = GetDataContext(context);

			var columns = db.MappingSchema
				.GetEntityDescriptor(typeof(ExplicitNullableRow))
				.Columns;

			columns.ShouldContain(c => c.MemberName.EndsWith("Version", StringComparison.Ordinal));

			using var table = db.CreateLocalTable(new[] { row });

			var actual = table.Single();

			((IVersioned)actual)
				.Version
				.ShouldBe(5);
			actual.Name.ShouldBe("first");
		}

		[Table("DottedDynamicRow")]
		sealed class DottedDynamicRow
		{
			[Column] public string? Name { get; set; }

			[DynamicColumnsStore]
			public Dictionary<string, object> Values { get; set; } = new();
		}

		// A mapping rule, independent of the provider: SQLite runs it without a server.
		[ActiveIssue(6793, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should contain an element satisfying the condition{0}but does not",
			Details = "The dynamic column with a dot in its name and only [PrimaryKey] is missing. Measured on SQLite.MS and SQLite.Classic, direct and remote; the read after it was not measured. A refusal turns this red too.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6793")]
		public void DynamicColumnWithDottedNameAndPrimaryKeyIsNotIgnored([IncludeDataSources(true, TestProvName.AllSQLiteBase)] string context)
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.HasAttribute<DottedDynamicRow>(x => Sql.Property<int>(x, "Some.Id"), new PrimaryKeyAttribute())
				.Build();

			using var db = GetDataContext(context, ms);

			var columns = db.MappingSchema
				.GetEntityDescriptor(typeof(DottedDynamicRow))
				.Columns;

			columns.ShouldContain(c => c.MemberName == "Some.Id" && c.IsPrimaryKey);

			var row = new DottedDynamicRow { Name = "first" };
			row.Values["Some.Id"] = 5;

			using var table = db.CreateLocalTable(new[] { row });

			var id = table
				.Select(r => Sql.Property<int>(r, "Some.Id"))
				.Single();

			id.ShouldBe(5);
		}
	}
}
