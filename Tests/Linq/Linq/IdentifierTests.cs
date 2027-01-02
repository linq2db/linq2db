using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

using LinqToDB;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class IdentifierTests : TestBase
	{
		#region Parameter Name Testing

		// to set parameter name we use two tricks:
		// - for parameter used against column linq2db use property/field name
		// - for parameter used against nested column linq2db use column name
		[Table("testparams")]
		public sealed class Table
		{
			[PrimaryKey] public int Id { get; set; }
			public Nested Component { get; set; } = null!;

			public sealed class Nested
			{
				public int Column1 { get; set; }
			}

			// long ascii identifier (60 chars, we trim parameters to <= 50)
			public int A123456789b123456789c123456789d123456789e123456789f123456789 { get; set; }
		}

		private static readonly IReadOnlyCollection<string> _names = new[]
		{
			// test '-'
			"Test-Name",
			// test non-ascii characters
			"TestИмя",
			// test keywords
			"from",
			// test _
			"p_p",
			// test leading _
			"_p",
			// test leading number
			"1p",
		};

		[Test]
		public void TestParameterCharactersTrimming([DataSources] string context, [ValueSource(nameof(_names))] string identifier)
		{
			var ms = new MappingSchema();
			new FluentMappingBuilder(ms)
				.Entity<Table>()
					.Property(t => t.Component.Column1).HasColumnName(identifier)
					.Build();

			using var db = GetDataContext(context, ms);

			if (context.IsAnyOf(TestProvName.AllYdb) && identifier.Any(c => c > 127))
				Assert.Ignore("YDB does not support non-ASCII column identifiers.");

			using var tb = db.CreateLocalTable<Table>();

			tb
				.Where(t => t.Component.Column1 == 1)
				.Set(t => t.Component.Column1, 2)
				.Update();
		}

		[Test]
		public void TestParameterLength([DataSources] string context)
		{
			var ms = new MappingSchema();
			new FluentMappingBuilder(ms)
				.Entity<Table>()
					.Property(t => t.Component.Column1)
					.Property(t => t.A123456789b123456789c123456789d123456789e123456789f123456789)
						.HasColumnName("col1")
					.Build();

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable<Table>();

			tb
				.Where(t => t.Component.Column1 == 1)
				.Set(t => t.A123456789b123456789c123456789d123456789e123456789f123456789, 2)
				.Update();
		}
		#endregion

		#region Length Tests
		/*
		 * 1. we use identifiers as base name for alias/parameter
		 * 2. .NET metadata limits identifier length to 1023 bytes in UTF-8
		 * 1+2 means => there is no reason for us to test longer names for now till users find a way to generate even longer names :)
		 * 3. we test both latin and non-latin based names as db behavior could differ for them
		 * 4. extended plane characters (surrogate pairs) not tested as Roslyn currently cannot handle them in idetifiers despite being allowed by language spec
		 * https://github.com/dotnet/roslyn/issues/13474 and referenced issues
		 */
		[Test]
		public void TestParameterLengthName_Latin([DataSources] string context)
		{
			var  abcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabc = 1;
			using var db = GetDataContext(context);
			db.Person
				.Where(r => r.ID == abcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabc)
				.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2798")]
		public void TestAliasLengthName_Latin([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.Person
				.Where(abcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabc => abcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabc.ID == 1)
				.ToArray();
		}

		[Test]
		public void TestParameterLengthName_Localized([DataSources] string context)
		{
			var абвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиаz = 1;
			using var db = GetDataContext(context);
			db.Person
				.Where(r => r.ID == абвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиаz)
				.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2798")]
		public void TestAliasLengthName_Localized([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.Person
				.Where(абвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиаz => абвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиабвгдеёжзиаz.ID == 1)
				.ToArray();
		}
		#endregion

		// Only SQLite, SQL CE and Sybase split a dotted table name into parts before delimiting it.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestTableName_QualifiedRendersAsTwoParts([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllSqlCe, TestProvName.AllSybase)] string context)
		{
			// A dotted name is two parts, and each has to be delimited separately. Delimiting the joined
			// string instead lets the delimiter escape the separator, collapsing schema.table into one
			// name - which stays valid SQL and fails later as "no such table". Only these three split a
			// dotted name; SQL Server carries the parts in SqlObjectName and treats a dot as literal.
			using var db = GetDataContext(context);

			var sql = db
				.GetTable<Table>()
				.TableName("a.b")
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("[a].[b]");
		}

		// The same three providers: only they split a dotted table name.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6518")]
		public void TestTableName_QualifiedEscapesEachPart([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllSqlCe, TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);

			var sql = db
				.GetTable<Table>()
				.TableName("a.b]c")
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain(context.IsAnyOf(TestProvName.AllSQLite) ? "[a].\"b]c\"" : "[a].[b]]c]");
		}

		static string GetDelimitedName(string context, string name)
		{
			if (context.IsAnyOf(TestProvName.AllSqlServer, TestProvName.AllSqlCe, TestProvName.AllSybase))
				return $"[{name.Replace("]", "]]")}]";

			if (context.IsAnyOf(TestProvName.AllMySql))
				return $"`{name.Replace("`", "``")}`";

			if (context.IsAnyOf(TestProvName.AllClickHouse))
				return $"`{name.Replace("\\", "\\\\").Replace("`", "``")}`";

			if (context.IsAnyOf(TestProvName.AllYdb))
				return $"`{name.Replace("\\", "\\\\").Replace("`", "\\`")}`";

			return $"\"{name.Replace("\"", "\"\"")}\"";
		}

		// Oracle and Access cannot represent such a name at all - Oracle's quoted identifiers accept every
		// character except the double quote and the null character, and Access has no escape inside brackets - so they
		// are asserted to refuse it rather than being excluded, which keeps this red if that changes. YDB reads the
		// escaped name correctly, but its column names allow only Latin letters, digits, '-' and '_'.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllOracle, ErrorMessage = ErrorHelper.Error_Oracle_IdentifierNotRepresentable)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllAccessOleDb, TestProvName.AllAccessLibRed, ErrorMessage = ErrorHelper.Error_Access_IdentifierNotRepresentable)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllAccessOdbc, ErrorMessage = ErrorHelper.Error_AccessOdbc_IdentifierNotRepresentable)]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = "Invalid name for user column")]
		public void TestColumnName_WithDelimiterCharacter([DataSources] string context)
		{
			// A name carrying the provider's own delimiter has to be escaped rather than closing the
			// delimited name early - SAP HANA, Db2, Firebird and Informix used to emit it raw, and
			// SQLite bracket-quoted it with no way to escape the bracket.
			var ms = new MappingSchema();
			new FluentMappingBuilder(ms)
				.Entity<Table>()
					.Property(t => t.Component.Column1)
						.HasColumnName("qu\"ote`d]name")
					.Build();

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable<Table>();

			db.Insert(new Table { Id = 1, Component = new Table.Nested { Column1 = 2 } });

			var query = tb
				.Where(t => t.Component.Column1 == 2)
				.Select(t => t.Component.Column1);

			query
				.ToArray()
				.ShouldBe([2]);

			query
				.ToSqlQuery()
				.Sql
				.ShouldContain(GetDelimitedName(context, "qu\"ote`d]name"));
		}

		// Several providers delimit a table name in another branch than a column name.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6518")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllOracle, ErrorMessage = ErrorHelper.Error_Oracle_IdentifierNotRepresentable)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllAccessOleDb, TestProvName.AllAccessLibRed, ErrorMessage = ErrorHelper.Error_Access_IdentifierNotRepresentable)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllAccessOdbc, ErrorMessage = ErrorHelper.Error_AccessOdbc_IdentifierNotRepresentable)]
		public void TestTableName_WithDelimiterCharacter([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<Parent>("qu\"ote`d]table");

			tb.Insert(() => new Parent { ParentID = 1, Value1 = 2 });

			var query = tb
				.Where(t => t.Value1 == 2)
				.Select(t => t.ParentID);

			query
				.ToArray()
				.ShouldBe([1]);

			query
				.ToSqlQuery()
				.Sql
				.ShouldContain(GetDelimitedName(context, "qu\"ote`d]table"));
		}

		// The YDB client reads parameter names after a '$' itself and does not know a quoted one.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6518")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllOracle, ErrorMessage = ErrorHelper.Error_Oracle_IdentifierNotRepresentable)]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = "Have empty name parameter")]
		public void TestCteName_WithDelimiterCharacter([CteContextSource] string context)
		{
			using var db = GetDataContext(context);

			var cte = db.Parent.AsCte("qu\"ote`d]cte");

			var query =
				from a in cte
				join b in cte on a.ParentID equals b.ParentID
				where a.ParentID == 2
				select b.ParentID;

			query
				.ToArray()
				.ShouldBe([2]);

			query
				.ToSqlQuery()
				.Sql
				.ShouldContain(GetDelimitedName(context, "qu\"ote`d]cte"));
		}

		// Inside backticks these two read a backslash as an escape character, so a trailing one used to
		// swallow the closing backtick.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6518")]
		public void TestTableName_EndingInBackslash([IncludeDataSources(true, TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<Parent>("table\\");

			tb.Insert(() => new Parent { ParentID = 1, Value1 = 2 });

			var query = tb.Select(t => t.Value1);

			query
				.ToArray()
				.ShouldBe([2]);

			query
				.ToSqlQuery()
				.Sql
				.ShouldContain(GetDelimitedName(context, "table\\"));
		}

		// ACE OLE DB and LibRed accept a double quote inside a bracketed name in DDL and DML. The ACE ODBC driver
		// misreads it, a single one only in some statements, so only ODBC refuses it.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllAccessOdbc, ErrorMessage = ErrorHelper.Error_AccessOdbc_IdentifierNotRepresentable)]
		public void TestColumnName_WithDoubleQuote([IncludeDataSources(TestProvName.AllAccess)] string context, [Values("Say \"Hi\"", "Size \"")] string columnName)
		{
			var ms = new MappingSchema();
			new FluentMappingBuilder(ms)
				.Entity<Table>()
					.Property(t => t.Component.Column1)
						.HasColumnName(columnName)
					.Build();

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable<Table>();

			db.Insert(new Table { Id = 1, Component = new Table.Nested { Column1 = 2 } });

			tb
				.Where(t => t.Component.Column1 == 2)
				.Select(t => t.Id)
				.ToArray()
				.ShouldBe([1]);
		}

		// The other names in this fixture have a lowercase letter, which alone makes Db2 quote them.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6518")]
		public void TestColumnName_UppercaseWithPunctuation([IncludeDataSources(TestProvName.AllDB2)] string context, [Values("A-B", "A.B", "QU\"OTE")] string columnName)
		{
			var ms = new MappingSchema();
			new FluentMappingBuilder(ms)
				.Entity<Table>()
					.Property(t => t.Component.Column1)
						.HasColumnName(columnName)
					.Build();

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable<Table>();

			db.Insert(new Table { Id = 1, Component = new Table.Nested { Column1 = 2 } });

			tb
				.Select(t => t.Component.Column1)
				.ToArray()
				.ShouldBe([2]);
		}

		// Without a lowercase letter only the alphabet makes Db2 quote these.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6518")]
		public void TestTableName_OutsideAlphabet([IncludeDataSources(TestProvName.AllDB2)] string context, [Values("MY-TABLE", "ТАБЛИЦА")] string tableName)
		{
			using var db = GetDataContext(context);

			var sql = db
				.GetTable<Parent>()
				.TableName(tableName)
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain($"\"{tableName}\"");
		}

		// Db2 only: the other providers already quoted such a name.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6518")]
		public void TestTableName_UppercaseWithPunctuation([IncludeDataSources(TestProvName.AllDB2)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<Parent>("MY-TABLE");

			tb.Insert(() => new Parent { ParentID = 1, Value1 = 2 });

			tb
				.Select(t => t.Value1)
				.ToArray()
				.ShouldBe([2]);
		}

		// Control: names Db2 accepts bare keep their SQL, and a dotted name stays two parts, whatever is in them.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6518")]
		public void TestTableName_OrdinaryStaysBare([IncludeDataSources(TestProvName.AllDB2)] string context, [Values("SCHEMA1.TABLE1", "SCHEMA1.\"MY-TABLE\"", "СХЕМА.ТАБЛИЦА", "A#B", "A$B", "A@B", "A_1")] string tableName)
		{
			using var db = GetDataContext(context);

			var sql = db
				.GetTable<Parent>()
				.TableName(tableName)
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain(tableName);
			sql.ShouldNotContain($"\"{tableName}\"");
		}

		// A generally reserved word gets a suffix before quoting is decided, so it is not quoted as an alias. The words
		// that only Informix rejects are quoted, see SelectTests.KeywordRangeVariables.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6518")]
		public void TestTableAlias_ReservedWordNotQuoted([IncludeDataSources(TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from date in db.Parent
				join user in db.Parent on date.ParentID equals user.ParentID
				where date.ParentID == 1
				select user.ParentID;

			query
				.ToArray()
				.ShouldBe([1]);

			var sql = query
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("date_1.ParentID");
			sql.ShouldContain("user_1.ParentID");
			sql.ShouldNotContain("\"");
		}

		// Leading underscores are removed from an alias, so these are just "1" and "2", which Informix used to get
		// unquoted.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6518")]
		public void TestTableAlias_StartingWithDigit([IncludeDataSources(TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from _1 in db.Parent
				join _2 in db.Parent on _1.ParentID equals _2.ParentID
				where _1.ParentID == 1
				select _2.ParentID;

			query
				.ToArray()
				.ShouldBe([1]);

			var sql = query
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("\"1\".ParentID");
			sql.ShouldContain("\"2\".ParentID");
		}

		// The text form only displays the name, so a name the provider refuses must not make it throw.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6518")]
		public void TestTableToString_RefusedName([IncludeDataSources(TestProvName.AllAccess, ProviderName.DuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var table = context.IsAnyOf(TestProvName.AllAccess)
				? db.Person.TableName("a`b")
				: db.Person.SchemaName("");

			table
				.ToString()
				.ShouldBe($"Table({table.TableName})");
		}

		// The expression doesn't use the table's name, so a name the provider refuses must not stop the query.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6518")]
		public void TestTableName_UnusedByTableExpression([IncludeDataSources(TestProvName.AllAccess, ProviderName.DuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var isAccess = context.IsAnyOf(TestProvName.AllAccess);

			var query = db.Person
				.TableName(isAccess ? "a`b" : "")
				.WithTableExpression(isAccess ? "[Person] {1}" : "\"Person\" {1}")
				.Where(p => p.ID == 1)
				.Select(p => p.ID);

			query
				.ToArray()
				.ShouldBe([1]);
		}

		// Control: an expression that does use the name still refuses it.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6518")]
		public void TestTableName_UsedByTableExpression([IncludeDataSources(TestProvName.AllAccess, ProviderName.DuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var isAccess = context.IsAnyOf(TestProvName.AllAccess);

			var query = db.Person
				.TableName(isAccess ? "a`b" : "")
				.WithTableExpression("{0} {1}");

			var message = isAccess
				? string.Format(CultureInfo.InvariantCulture, ErrorHelper.Error_Access_IdentifierNotRepresentable, "a`b")
				: ErrorHelper.Error_EmptyIdentifier;

			Assert.That(() => query.ToSqlQuery(), Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(message));
		}

		// The schema keeps YDB, which joins the parts into one path, from seeing an empty path.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6518")]
		public void TestTableName_Empty([IncludeDataSources(TestProvName.AllPostgreSQL, ProviderName.DuckDB, TestProvName.AllOracle, TestProvName.AllDB2, TestProvName.AllInformix, TestProvName.AllFirebird, TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);

			var query = db
				.GetTable<Parent>()
				.SchemaName("s")
				.TableName("");

			Assert.That(() => query.ToSqlQuery(), Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_EmptyIdentifier));
		}

		// An empty name part cannot be rendered; it used to vanish from the SQL (".Parent") and fail on the
		// server with a syntax error that does not name the cause. Listed: the routed providers (Convert goes
		// through BuildIdentifier) that emit a schema part, and YDB, which joins the parts into one path and checks
		// them there. Firebird and ClickHouse are routed but ignore the schema.
		// Providers that delimit unconditionally keep their output (see the control below).
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestSchemaName_Empty([IncludeDataSources(TestProvName.AllPostgreSQL, ProviderName.DuckDB, TestProvName.AllOracle, TestProvName.AllDB2, TestProvName.AllInformix, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);

			var query = db
				.GetTable<Parent>()
				.SchemaName("");

			Assert.That(() => query.ToSqlQuery(), Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_EmptyIdentifier));
		}

		// The routed providers whose BuildObjectName emits the database part through BuildIdentifier, and YDB.
		// PostgreSQL and DB2 emit it only together with a schema.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestDatabaseName_Empty([IncludeDataSources(TestProvName.AllClickHouse, ProviderName.DuckDB, TestProvName.AllInformix, TestProvName.AllPostgreSQL, TestProvName.AllDB2, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);

			var query = db
				.GetTable<Parent>()
				.SchemaName("s")
				.DatabaseName("");

			Assert.That(() => query.ToSqlQuery(), Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_EmptyIdentifier));
		}

		// The providers of the test above that emit the database part without a schema as well.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6518")]
		public void TestDatabaseName_EmptyWithoutSchema([IncludeDataSources(TestProvName.AllClickHouse, ProviderName.DuckDB, TestProvName.AllInformix, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);

			var query = db
				.GetTable<Parent>()
				.DatabaseName("");

			Assert.That(() => query.ToSqlQuery(), Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_EmptyIdentifier));
		}

		// The routed providers whose object names have a server part. Informix requires a database with it.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6518")]
		public void TestServerName_Empty([IncludeDataSources(TestProvName.AllOracle, TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);

			var query = db
				.GetTable<Parent>()
				.DatabaseName("d")
				.ServerName("");

			Assert.That(() => query.ToSqlQuery(), Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_EmptyIdentifier));
		}

		[Sql.TableFunction("TEST_TABLE_FUNCTION", argIndices: new[] { 1 }, Package = "")]
		static ITable<Parent> EmptyPackageFunction(IDataContext db, int param1)
		{
			return db.GetTable<Parent>(null, (MethodInfo)MethodBase.GetCurrentMethod()!, db, param1);
		}

		// The routed providers whose object names have a package part.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestPackageName_Empty([IncludeDataSources(TestProvName.AllFirebird, TestProvName.AllOracle, ProviderName.DB2)] string context)
		{
			using var db = GetDataContext(context);

			var query = EmptyPackageFunction(db, 1);

			Assert.That(() => query.ToSqlQuery(), Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_EmptyIdentifier));
		}

		// An Access database name is a file path: it is bracketed as on master, not refused like an identifier
		// containing a bracket or backtick. LibRed's BuildObjectName emits no database part, so it is not listed.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestDatabaseName_AccessFilePath([IncludeDataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			var sql = db
				.GetTable<Parent>()
				.DatabaseName(@"C:\dir`x[y\db.mdb")
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain(@"[C:\dir`x[y\db.mdb].");
		}

		// Control: providers that delimit every name unconditionally keep rendering an empty part as an
		// empty delimited name.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestDatabaseName_Empty_UnconditionalDelimiter([IncludeDataSources(ProviderName.SQLiteMS, TestProvName.AllSqlServer2022)] string context)
		{
			using var db = GetDataContext(context);

			var sql = db
				.GetTable<Parent>()
				.DatabaseName("")
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("[].");
		}
	}
}
