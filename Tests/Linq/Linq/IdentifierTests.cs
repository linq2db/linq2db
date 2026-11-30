using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Data;
using LinqToDB.DataProvider;
using LinqToDB.DataProvider.PostgreSQL;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.DataProvider.SqlServer;
using LinqToDB.Interceptors;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.DataProvider.PostgreSQL;
using LinqToDB.Internal.DataProvider.SQLite;
using LinqToDB.Internal.Infrastructure;
using LinqToDB.Internal.Linq;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.Metrics;
using LinqToDB.Remote;
using LinqToDB.Tools.Activity;

using NUnit.Framework;

using Shouldly;

using StackExchange.Profiling.Data;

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

		/* The tests above use a single long name, so truncating it can never produce a duplicate.
		 * The ones below use several names that differ only past the truncation point, which is what
		 * actually breaks: a server that silently truncates (PostgreSQL, at 63 bytes) collapses them
		 * into one and rejects the query. Aliases have to be uniquified *after* truncation.
		 */
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void LongAliasNameTest([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var parentId = Parent.First().ParentID;

			var parentsQry =
					from longLongLongLongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParent in db.Parent
					from longLongLongLongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestChild in db.Child.InnerJoin(_ => _.ParentID == longLongLongLongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParent.ParentID)
					where longLongLongLongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParent.ParentID == parentId
					select longLongLongLongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParent;

			AssertQuery(parentsQry);
		}

		/* C# accepts any Unicode character in an identifier, so the same long name can carry non-ASCII
		 * characters well before the truncation point rather than only in the tail. CorrectAlias keeps
		 * letters and digits whatever the script, so those characters reach the length check and are
		 * measured in the unit the provider actually counts - three UTF-8 bytes each here, which is
		 * what makes these names collide at a byte limit that their character count would clear.
		 */
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void LongAliasNameTest_Localized([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var parentId = Parent.First().ParentID;

			var parentsQry =
					from long親Long子Long孫LongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParent in db.Parent
					from long親Long子Long孫LongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestChild in db.Child.InnerJoin(_ => _.ParentID == long親Long子Long孫LongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParent.ParentID)
					where long親Long子Long孫LongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParent.ParentID == parentId
					select long親Long子Long孫LongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParent;

			AssertQuery(parentsQry);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestAliasLengthName_ThreeWayCollision([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var parentId = Parent.First().ParentID;

			// three sources sharing a prefix longer than the shortest provider limit, so the
			// uniquifier has to hand out more than one suffix
			var actual =
					from longLongLongLongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParent in db.Parent
					from longLongLongLongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestChild in db.Child.InnerJoin(_ => _.ParentID == longLongLongLongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParent.ParentID)
					from longLongLongLongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestGrand in db.GrandChild.InnerJoin(_ => _.ChildID == longLongLongLongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestChild.ChildID)
					where longLongLongLongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParent.ParentID == parentId
					select longLongLongLongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParent;

			AssertQuery(actual);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestAliasLengthName_ColumnAliasCollision([DataSources] string context)
		{
			using var db = GetDataContext(context);

			// Long member names over bare root fields: a bare field at the root keeps its physical column
			// name as the alias (AliasesHelper.GetColumnAliasSeed), so these never reach the column
			// uniquifier; TestAliasLengthName_DerivedColumnCollision covers that.
			var actual =
					from p in db.Parent
					select new
					{
						longLongLongLongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParentId = p.ParentID,
						longLongLongLongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestValueOne = p.Value1,
					};

			AssertQuery(actual);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestAliasName_NonAsciiOnly([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var parentId = Parent.First().ParentID;

			// A name with no ASCII at all is the shape that decides whether a provider quotes the
			// alias: a mixed name like long親Long carries lowercase ASCII, which some builders use
			// as their quoting trigger, so it would pass even where a bare 顧客 does not.
			var actual =
					from 親 in db.Parent
					from 子 in db.Child.InnerJoin(_ => _.ParentID == 親.ParentID)
					where 親.ParentID == parentId
					select 親;

			AssertQuery(actual);

			// Informix keeps aliases ASCII (InformixIdentifierService), so the alias degrades to t1 there.
			if (!context.IsAnyOf(TestProvName.AllInformix))
			{
				actual
					.ToSqlQuery()
					.Sql
					.ShouldContain("親");
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestAliasLengthName_ThreeWayCollision_Localized([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var parentId = Parent.First().ParentID;

			var actual =
					from long親Long子Long孫LongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParent in db.Parent
					from long親Long子Long孫LongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestChild in db.Child.InnerJoin(_ => _.ParentID == long親Long子Long孫LongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParent.ParentID)
					from long親Long子Long孫LongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestGrand in db.GrandChild.InnerJoin(_ => _.ChildID == long親Long子Long孫LongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestChild.ChildID)
					where long親Long子Long孫LongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParent.ParentID == parentId
					select long親Long子Long孫LongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParent;

			AssertQuery(actual);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestAliasLengthName_ColumnAliasCollision_Localized([DataSources] string context)
		{
			using var db = GetDataContext(context);

			// the Japanese characters sit ahead of the truncation point in both member names; as above,
			// bare root fields keep their physical names, so this covers the seed, not the uniquifier
			var actual =
					from p in db.Parent
					select new
					{
						long親Long子Long孫LongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParentId = p.ParentID,
						long親Long子Long孫LongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestValueOne = p.Value1,
					};

			AssertQuery(actual);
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

		// Oracle and Access cannot represent such a name at all - Oracle's quoted identifiers accept every
		// character except the double quote and the null character, and Access has no escape inside brackets - so they
		// are asserted to refuse it rather than being excluded, which keeps this red if that changes.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllOracle, TestProvName.AllAccess, ErrorMessage = "cannot represent the identifier")]
		public void TestColumnName_WithDelimiterCharacter([DataSources] string context)
		{
			// A name carrying the provider's own delimiter has to be escaped rather than closing the
			// delimited name early - SAP HANA, Db2, Firebird and Informix used to emit it raw, and
			// SQLite bracket-quoted it with no way to escape the bracket.
			var ms = new MappingSchema();
			new FluentMappingBuilder(ms)
				.Entity<Table>()
					.Property(t => t.Component.Column1).HasColumnName("qu\"ote`d]name")
					.Build();

			if (context.IsAnyOf(TestProvName.AllYdb))
				Assert.Ignore("YDB does not support non-ASCII or delimiter characters in column identifiers.");

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable<Table>();

			tb
				.Where(t => t.Component.Column1 == 1)
				.ToArray();
		}

		// ACE OLE DB and LibRed accept a double quote inside a bracketed name in DDL and DML; the ACE ODBC
		// driver rewrites it before parsing ([Say "Hi"] arrives as [Say [Hi]]), so only ODBC refuses it.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllAccessOdbc, ErrorMessage = "cannot represent the identifier")]
		public void TestColumnName_WithDoubleQuote([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			var ms = new MappingSchema();
			new FluentMappingBuilder(ms)
				.Entity<Table>()
					.Property(t => t.Component.Column1).HasColumnName("Say \"Hi\"")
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

		// An empty name part cannot be rendered; it used to vanish from the SQL (".Parent") and fail on the
		// server with a syntax error that does not name the cause. Listed: the routed providers (Convert goes
		// through BuildIdentifier) that emit a schema part; Firebird, ClickHouse and YDB are routed but ignore it.
		// Providers that delimit unconditionally keep their output (see the control below).
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestSchemaName_Empty([IncludeDataSources(TestProvName.AllPostgreSQL, ProviderName.DuckDB, TestProvName.AllOracle, TestProvName.AllDB2, TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);

			var query = db
				.GetTable<Parent>()
				.SchemaName("");

			Assert.That(() => query.ToSqlQuery(), Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_EmptyIdentifier));
		}

		// The routed providers whose BuildObjectName emits the database part through BuildIdentifier.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestDatabaseName_Empty([IncludeDataSources(TestProvName.AllClickHouse, ProviderName.DuckDB, TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);

			var query = db
				.GetTable<Parent>()
				.DatabaseName("");

			Assert.That(() => query.ToSqlQuery(), Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_EmptyIdentifier));
		}

		[Sql.TableFunction("TEST_TABLE_FUNCTION", argIndices: new[] { 1 }, Package = "")]
		static ITable<Parent> EmptyPackageFunction(IDataContext db, int param1)
		{
			return db.GetTable<Parent>(null, (MethodInfo)MethodBase.GetCurrentMethod()!, db, param1);
		}

		// Firebird stands in for the routed providers whose object names carry a package part (Oracle and DB2 LUW
		// reach BuildIdentifier with it too).
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestPackageName_Empty([IncludeDataSources(TestProvName.AllFirebird)] string context)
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

		static IQueryable<int> SelectParentIdAs(IQueryable<Parent> source, string rangeVariable)
		{
			var p = Expression.Parameter(typeof(Parent), rangeVariable);

			return source.Select(Expression.Lambda<Func<Parent, int>>(Expression.Property(p, nameof(Model.Parent.ParentID)), p));
		}

		// SQL generation of two sources sharing one alias; a uniquifier that cannot produce a fitting name
		// never returns, so the build runs on a separate thread under a timeout. The query then runs, so the
		// server sees the limit-hugging aliases too.
		string BuildDuplicatedAliasSql(IDataContext db, string rangeVariable)
		{
			var query = SelectParentIdAs(db.GetTable<Parent>(), rangeVariable)
				.Concat(SelectParentIdAs(db.GetTable<Parent>(), rangeVariable));

			ResolveCharsets(db);

			var build = Task.Run(() => query.ToSqlQuery().Sql);

			build
				.Wait(TimeSpan.FromSeconds(30))
				.ShouldBeTrue("SQL generation did not finish");

			AssertQuery(query);

			return build.Result;
		}

		static int AliasLimit(string context)
		{
			if (context.IsAnyOf(TestProvName.AllPostgreSQL)) return 63;
			if (context.IsAnyOf(TestProvName.AllOracle11))   return 30;
			return 128;
		}

		// A duplicated alias that fits the limit but has fewer than four units to spare: the "_1" seed of the
		// uniquifier used to overflow the limit, so no candidate fitted and SQL generation never finished.
		// The alias is now cut to leave room for a three-digit suffix.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestAliasLengthName_DuplicateNearLimit([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllSQLite, TestProvName.AllOracle11)] string context, [Values(0, 1, 2, 3)] int spare)
		{
			using var db = GetDataContext(context);

			var limit = AliasLimit(context);
			var alias = new string('a', limit - spare);

			var sql = BuildDuplicatedAliasSql(db, alias);

			sql.ShouldContain(alias);
			sql.ShouldContain(new string('a', limit - 4) + "_1");
			sql.ShouldNotContain(alias + "_1");
		}

		// A cut that removes the alias's trailing '_' must still separate the counter: gluing it onto a digit
		// made the uniquifier read that digit as part of the counter (ASCII digits) or fail to parse it
		// (Arabic-Indic digits, which char.IsDigit accepts and int.Parse does not). SQLite counts characters,
		// which keeps the cut arithmetic below exact.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestAliasLengthName_DuplicateNearLimit_TrailingSeparator([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values("12_", "٣٣_")] string tail)
		{
			using var db = GetDataContext(context);

			// 126 of 128 characters; the probe with "_999" needs 130, so the last two characters are cut
			var sql = BuildDuplicatedAliasSql(db, new string('a', 123) + tail);

			sql.ShouldContain(new string('a', 123) + tail[0] + "_1");
		}

		// PostgreSQL counts its limit in bytes, so a multi-byte alias reaches it sooner than its length says.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestAliasLengthName_DuplicateNearLimit_Localized([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);

			// 31 two-byte characters, 62 of PostgreSQL's 63 bytes; with "_999" the probe needs 66, so three
			// characters are cut and the twin is 28 characters + "_1" (58 bytes)
			var alias = new string('ж', 31);

			var sql = BuildDuplicatedAliasSql(db, alias);

			sql.ShouldContain(alias);
			sql.ShouldContain(new string('ж', 28) + "_1");
			sql.ShouldNotContain(new string('ж', 29) + "_1");
		}

		// An alias the truncation already cut keeps its four spare units, so its duplicate renders as before.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestAliasLengthName_TruncatedDuplicateUnchanged([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);

			// 70 ASCII characters truncate to 59; the twin is those 59 + "_1"
			var ascii = BuildDuplicatedAliasSql(db, new string('a', 70));

			ascii.ShouldContain(new string('a', 59) + "_1");
			ascii.ShouldNotContain(new string('a', 60));

			// 40 two-byte characters (80 bytes) truncate to 27 (54 bytes); the twin is those 27 + "_1"
			var localized = BuildDuplicatedAliasSql(db, new string('ж', 40));

			localized.ShouldContain(new string('ж', 27) + "_1");
			localized.ShouldNotContain(new string('ж', 28));
		}

		// Derived-table columns whose member names collide only after truncation: both names are longer than
		// every provider's alias limit (255 at most) and share their first 256 characters.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestAliasLengthName_DerivedColumnCollision([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Select(p => new
				{
					abcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefFirst  = p.ParentID + 1,
					abcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefSecond = p.ParentID + 2,
				})
				.AsSubQuery()
				.Where(x => x.abcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefFirst > 0
					&& x.abcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefSecond > 0);

			var service   = GetIdentifierService(db);
			var aliasBase = IdentifiersHelper.TruncateIdentifier(
				service,
				IdentifierKind.Alias,
				service.CorrectAlias("abcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefghijabcdefFirst"));

			var sql = query
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain(aliasBase);
			sql.ShouldContain(aliasBase + "_1");

			query
				.ToList()
				.Count
				.ShouldBe(Parent.Count());
		}

		static IIdentifierService GetIdentifierService(IDataContext db)
		{
			var serviceProvider = db switch
			{
				DataConnection dc => ((IInfrastructure<IServiceProvider>)dc.DataProvider).Instance,
				DataContext    dx => ((IInfrastructure<IServiceProvider>)dx.DataProvider).Instance,
				_                 => ((IInfrastructure<IServiceProvider>)db).Instance,
			};

			return (IIdentifierService)serviceProvider.GetService(typeof(IIdentifierService))!;
		}

		// Table pairs whose PK_<table> names exceed the limit and differ only within its last four units: the
		// alias truncation kept those four units in reserve and cut them off, so both tables got one PK name.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestPrimaryKeyName_LongTableNamesStayDistinct([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllOracle11, TestProvName.AllFirebirdLess4)] string context)
		{
			using var db = GetDataContext(context);

			var shared = context.IsAnyOf(TestProvName.AllPostgreSQL) ? 57 : context.IsAnyOf(TestProvName.AllOracle11) ? 24 : 25;
			var prefix = new string('a', shared);

			using (db.CreateLocalTable<Child>(prefix + "xxxxx"))
			using (db.CreateLocalTable<Child>(prefix + "yyyyy"))
			{
			}

			if (context.IsAnyOf(TestProvName.AllPostgreSQL))
			{
				// 31 two-byte characters: PK_<table> is 65 bytes, the shared part ends at byte 61
				var localized = new string('ж', 29);

				using (db.CreateLocalTable<Child>(localized + "аю"))
				using (db.CreateLocalTable<Child>(localized + "бю"))
				{
				}
			}
		}

		sealed class SQLiteWithParameterisedIdentifierService : SQLiteDataProvider
		{
			public SQLiteWithParameterisedIdentifierService() : base(ProviderName.SQLiteMS, SQLiteProvider.Microsoft)
			{
			}

			protected override IIdentifierService CreateIdentifierService()
			{
				return new IdentifierServiceSimple(31);
			}
		}

		const string FortyCharacterAlias = "aaaaaaaaaabbbbbbbbbbccccccccccdddddddddd";

		// A server whose provider service has no parameterless constructor: the client cannot create it by
		// name, previews with its default service, and queries still run.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		[UsesRemoteContext]
		public void TestRemote_ServerIdentifierServiceWithoutDefaultConstructor([IncludeDataSources(false, ProviderName.SQLiteMS)] string context)
		{
			const string configuration = nameof(TestRemote_ServerIdentifierServiceWithoutDefaultConstructor);

			DataConnection.AddConfiguration(configuration, GetConnectionString(context), new SQLiteWithParameterisedIdentifierService());

			using var db = GetDataContext(configuration + LinqServiceSuffix);

			var query =
				from aaaaaaaaaabbbbbbbbbbccccccccccdddddddddd in db.Parent
				where aaaaaaaaaabbbbbbbbbbccccccccccdddddddddd.ParentID == 1
				select aaaaaaaaaabbbbbbbbbbccccccccccdddddddddd;

			query
				.ToList()
				.Count
				.ShouldBe(1);

			query
				.ToSqlQuery()
				.Sql
				.ShouldContain(FortyCharacterAlias);
		}

		// A server identifier-service type the client cannot load (0) or that is not an identifier service (1).
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		[UsesRemoteContext]
		public void TestRemote_ServerIdentifierServiceTypeUnusable([IncludeDataSources(false, ProviderName.SQLiteMS)] string context, [Values(0, 1)] int kind)
		{
			var typeName = kind == 0 ? "Missing.Type, Missing" : typeof(object).AssemblyQualifiedName!;

			using var backend = GetDataConnection(context);
			using var db      = new RewritingRemoteDataContext(backend, $"Test.{nameof(TestRemote_ServerIdentifierServiceTypeUnusable)}{kind}", typeName);

			var query =
				from aaaaaaaaaabbbbbbbbbbccccccccccdddddddddd in db.GetTable<Parent>()
				where aaaaaaaaaabbbbbbbbbbccccccccccdddddddddd.ParentID == 1
				select aaaaaaaaaabbbbbbbbbbccccccccccdddddddddd;

			query
				.ToList()
				.Count
				.ShouldBe(1);

			query
				.ToSqlQuery()
				.Sql
				.ShouldContain(FortyCharacterAlias);
		}

		// The remote client previews with the server's service: PostgreSQL's 63-byte limit, not the default 128.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestRemote_PreviewUsesServerIdentifierService([IncludeDataSources(true, TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from longLongLongLongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParent in db.Parent
				select longLongLongLongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParent;

			query
				.ToSqlQuery()
				.Sql
				.ShouldNotContain("longLongLongLongVeryLongVeryVeryLongVeryVeryLongLongAliasNameTestParent");

			if (context.IsRemote())
			{
				((IInfrastructure<IServiceProvider>)db)
					.Instance
					.GetService(typeof(IIdentifierService))
					.ShouldBeOfType<PostgreSQLIdentifierService>();
			}
		}

		// One process-wide counting factory, gated per test: ActivityService cannot remove a factory.
		static readonly Lock   _probeCounterGate = new();
		static          bool _probeCounterAdded;
		static          int  _probeCount;
		static          int  _countProbes;

		sealed class ProbeCounter : IDisposable
		{
			public ProbeCounter()
			{
				lock (_probeCounterGate)
				{
					if (!_probeCounterAdded)
					{
						ActivityService.AddFactory(static id =>
						{
							if (id == ActivityID.DetectDatabaseInfo && Volatile.Read(ref _countProbes) != 0)
								Interlocked.Increment(ref _probeCount);

							return null;
						});

						_probeCounterAdded = true;
					}
				}

				Volatile.Write(ref _probeCount, 0);
				Volatile.Write(ref _countProbes, 1);
			}

			public int Count => Volatile.Read(ref _probeCount);

			public void Dispose() => Volatile.Write(ref _countProbes, 0);
		}

		// A connection string no earlier probe can have cached.
		string FreshKey(string context)
		{
			var builder = new DbConnectionStringBuilder { ConnectionString = GetConnectionString(context) };

			var suffix = Guid
				.NewGuid()
				.ToString("N");

			builder["Application Name"] = "l2d-" + suffix.Remove(12);

			return builder.ConnectionString;
		}

		string CreatePostgreSQLDatabase(string context, string name, string encoding)
		{
			using (var admin = GetDataConnection(context))
			{
				admin.Execute($"DROP DATABASE IF EXISTS {name}");
				admin.Execute($"CREATE DATABASE {name} ENCODING '{encoding}' LC_COLLATE 'C' LC_CTYPE 'C' TEMPLATE template0");
			}

			var builder = new DbConnectionStringBuilder { ConnectionString = GetConnectionString(context) };

			builder["Database"] = name;
			builder["Pooling"]  = "false";
			builder.Remove("MinPoolSize");
			builder.Remove("MaxPoolSize");

			return builder.ConnectionString;
		}

		DataOptions OptionsFor(string context, string connectionString)
		{
			using var db = GetDataConnection(context);

			return new DataOptions()
				.UseConnectionString(db.DataProvider, connectionString);
		}

		static List<int> RunAliasQuery(DataConnection db, ITable<Child> table, bool unicodeAlias)
		{
			var query = unicodeAlias
				? from 親 in table
				  from 子 in table.Where(x => x.ChildID >= 親.ChildID)
				  select 親.ChildID
				: from é in table
				  from x in table.Where(x => x.ChildID >= é.ChildID)
				  select é.ChildID;

			return query.ToList();
		}

		static TempTable<Child> SeedChild(DataConnection db, string? tableName = null)
		{
			var table = db.CreateLocalTable<Child>(tableName);

			table.Insert(() => new Child { ParentID = 1, ChildID = 1 });

			return table;
		}

		// TO-1: a LATIN1 database rejects 親 (22P05 at af357b3d6); é is representable and kept.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestAliasName_Latin1Database([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			var cs = CreatePostgreSQLDatabase(context, "l2d_latin1_alias", "LATIN1");

			using var db    = new DataConnection(OptionsFor(context, cs));
			using var table = SeedChild(db);

			RunAliasQuery(db, table, unicodeAlias: true)
				.Count
				.ShouldBe(1);
			db.LastQuery
				.ShouldNotBeNull()
				.ShouldNotContain("親");

			RunAliasQuery(db, table, unicodeAlias: false)
				.Count
				.ShouldBe(1);
			db.LastQuery
				.ShouldNotBeNull()
				.ShouldContain("é");
		}

		// TO-2: in EUC_JP, é is 3 bytes (JIS X 0212, absent from every .NET EUC-JP) and 親 is 2.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestAliasName_EucJpDatabase([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			var cs = CreatePostgreSQLDatabase(context, "l2d_eucjp_alias", "EUC_JP");

			using var db    = new DataConnection(OptionsFor(context, cs));
			using var table = SeedChild(db);

			// 25×é + a / b: 51 UTF-8 bytes, 76 EUC-JP bytes; 42712 at af357b3d6
			var query =
				from éééééééééééééééééééééééééa in table
				from éééééééééééééééééééééééééb in table.Where(x => x.ChildID >= éééééééééééééééééééééééééa.ChildID)
				select éééééééééééééééééééééééééa.ChildID;

			query
				.ToList()
				.Count
				.ShouldBe(1);

			var eucJpLoads = IdentifierCharset.FromCodePage(51932) != IdentifierCharset.Unknown;

			const string Kanji31 = "親親親親親親親親親親親親親親親親親親親親親親親親親親親親親親親";

			var kanji =
				from 親親親親親親親親親親親親親親親親親親親親親親親親親親親親親親親 in table
				from x in table.Where(x => x.ChildID >= 親親親親親親親親親親親親親親親親親親親親親親親親親親親親親親親.ChildID)
				select 親親親親親親親親親親親親親親親親親親親親親親親親親親親親親親親.ChildID;

			kanji
				.ToList()
				.Count
				.ShouldBe(1);

			if (eucJpLoads)
				db.LastQuery
					.ShouldNotBeNull()
					.ShouldContain(Kanji31);
			else
				db.LastQuery
					.ShouldNotBeNull()
					.ShouldNotContain("親");
		}

		// TO-45, A-7: a CJK database keeps only its standard set - 們 is GBK-only (22P05 on EUC_CN at 15750d726), 髙 an IBM
		// extension - while a letter of each script row the set admits is kept. Where the code page does not load (net8+
		// without a registered code-pages provider), every non-ASCII character is dropped.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestIdentifierCharsetCjkDatabase([IncludeDataSources(TestProvName.AllPostgreSQL)] string context, [Values("EUC_CN", "EUC_JP")] string encoding)
		{
			var cs = CreatePostgreSQLDatabase(context, "l2d_" + encoding.ToLowerInvariant() + "_subset", encoding);

			using var db    = new DataConnection(OptionsFor(context, cs));
			using var table = SeedChild(db);

			var loads = IdentifierCharset.FromCodePage(encoding == "EUC_CN" ? 936 : 51932) != IdentifierCharset.Unknown;

			if (encoding == "EUC_CN")
			{
				(
					from 們 in table
					from 人 in table.Where(x => x.ChildID >= 們.ChildID)
					select 人.ChildID
				)
				.ToList()
				.Count
				.ShouldBe(1);

				db.LastQuery
					.ShouldNotBeNull()
					.ShouldNotContain("們");
			}
			else
			{
				(
					from 髙 in table
					from 人 in table.Where(x => x.ChildID >= 髙.ChildID)
					select 人.ChildID
				)
				.ToList()
				.Count
				.ShouldBe(1);

				db.LastQuery
					.ShouldNotBeNull()
					.ShouldNotContain("髙");
			}

			if (loads)
				db.LastQuery
					.ShouldNotBeNull()
					.ShouldContain("人");

			// the chain's first source is aliased t1 whatever its name, so it is not a witness
			(
				from first in table
				from あ in table.Where(x => x.ChildID >= first.ChildID)
				from ア in table.Where(x => x.ChildID >= あ.ChildID)
				from α in table.Where(x => x.ChildID >= ア.ChildID)
				from ж in table.Where(x => x.ChildID >= α.ChildID)
				select ж.ChildID
			)
			.ToList()
			.Count
			.ShouldBe(1);

			if (loads)
			{
				var sql = db.LastQuery.ShouldNotBeNull();

				sql.ShouldContain("あ");
				sql.ShouldContain("ア");
				sql.ShouldContain("α");
				sql.ShouldContain("ж");
			}
		}

		// TO-45(d), A-7: the server sends the subset with the charsets - a remote preview over an EUC_CN database drops 們.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		[UsesRemoteContext]
		public void TestRemote_SubsetCharsetsEmitted([IncludeDataSources(false, TestProvName.AllPostgreSQL)] string context)
		{
			var cs = CreatePostgreSQLDatabase(context, "l2d_euc_cn_remote", "EUC_CN");

			using var backend = new DataConnection(OptionsFor(context, cs));
			using var remote  = new RewritingRemoteDataContext(backend, NewName("Test.Subset."), typeof(PostgreSQLIdentifierService).AssemblyQualifiedName!);

			var sql =
			(
				from 們 in remote.GetTable<Parent>()
				from 人 in remote.GetTable<Child>()
				where 人.ParentID >= 們.ParentID
				select 人.ParentID
			)
			.ToSqlQuery()
			.Sql;

			sql.ShouldNotContain("們");

			if (IdentifierCharset.FromCodePage(936) != IdentifierCharset.Unknown)
				sql.ShouldContain("人");
		}

#if NETFRAMEWORK
		// TO-45(c), A-7: a Firebird SJIS_0208 connection keeps JIS X 0208 letters and drops an IBM extension. .NET Framework
		// only: on net8+ FirebirdClient cannot encode SJIS_0208 without a registered code-pages provider.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestIdentifierCharsetFirebirdSjisConnection([IncludeDataSources(TestProvName.AllFirebird)] string context)
		{
			var builder = new DbConnectionStringBuilder { ConnectionString = GetConnectionString(context) };

			builder["charset"] = "SJIS_0208";

			using var db    = new DataConnection(OptionsFor(context, builder.ConnectionString));
			using var table = SeedChild(db, "ChildSjis");

			(
				from 髙 in table
				from 親 in table.Where(x => x.ChildID >= 髙.ChildID)
				select 親.ChildID
			)
			.ToList()
			.Count
			.ShouldBe(1);

			var sql = db.LastQuery.ShouldNotBeNull();

			sql.ShouldNotContain("髙");
			sql.ShouldContain("親");
		}
#endif

		// TO-3: the Firebird client substitutes '?' for characters its connection charset lacks.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestAliasName_FirebirdConnectionCharset([IncludeDataSources(TestProvName.AllFirebird)] string context)
		{
			var builder = new DbConnectionStringBuilder { ConnectionString = GetConnectionString(context) };

			builder["charset"] = "ISO8859_1";

			using var db    = new DataConnection(OptionsFor(context, builder.ConnectionString));
			using var table = SeedChild(db, "ChildCharset");

			RunAliasQuery(db, table, unicodeAlias: true)
				.Count
				.ShouldBe(1);
			db.LastQuery
				.ShouldNotBeNull()
				.ShouldNotContain("親");
			db.LastQuery
				.ShouldNotBeNull()
				.ShouldNotContain("子");

			RunAliasQuery(db, table, unicodeAlias: false)
				.Count
				.ShouldBe(1);
			db.LastQuery
				.ShouldNotBeNull()
				.ShouldContain("é");
		}

		// TO-5: an explicit IdentifierEncoding is used without a probe, and splits the query cache.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierEncodingOption([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			var key = FreshKey(context);

			var asciiOptions = OptionsFor(context, key)
				.WithOptions<PostgreSQLOptions>(o => o with { IdentifierEncoding = Encoding.ASCII });

			var utf8Options = OptionsFor(context, key)
				.WithOptions<PostgreSQLOptions>(o => o with { IdentifierEncoding = Encoding.UTF8 });

			// after OptionsFor: building its context may probe the default connection string
			using var counter = new ProbeCounter();

			using (var ascii = new DataConnection(asciiOptions))
			{
				AliasSql(ascii)
					.ShouldNotContain("親");
			}

			using (var utf8 = new DataConnection(utf8Options))
			{
				AliasSql(utf8)
					.ShouldContain("親");
			}

			counter.Count.ShouldBe(0);
		}

		// TO-29, A-4: under AutoDetect an explicit IdentifierEncoding keeps the charset read out of the version probe; a
		// later context without the option reads the charsets alone, once, and the detected version stays cached.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierEncodingVersionProbeSkipsCharsets([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			var key = FreshKey(context);

			using var counter = new ProbeCounter();

			var asciiOptions = AutoDetectOptions(key)
				.WithOptions<PostgreSQLOptions>(o => o with { IdentifierEncoding = Encoding.ASCII });

			using (var ascii = new DataConnection(asciiOptions))
			{
				AliasSql(ascii)
					.ShouldNotContain("親");
			}

			counter.Count.ShouldBe(1);

			for (var i = 0; i < 2; i++)
			{
				using var db = new DataConnection(AutoDetectOptions(key));

				AliasSql(db)
					.ShouldContain("親");
			}

			// a third probe if the charset-only entry dropped the version: the second loop's AutoDetect would probe it again
			counter.Count.ShouldBe(2);
		}

		// TO-29(b), A-4: the reverse order - a version-only probe replacing a charset-only entry keeps its charsets.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierEncodingVersionProbeKeepsCharsets([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			var key = FreshKey(context);

			var explicitOptions = OptionsFor(context, key);

			using var counter = new ProbeCounter();

			using (var db = new DataConnection(explicitOptions))
			{
				AliasSql(db)
					.ShouldContain("親");
			}

			var asciiOptions = AutoDetectOptions(key)
				.WithOptions<PostgreSQLOptions>(o => o with { IdentifierEncoding = Encoding.ASCII });

			using (var ascii = new DataConnection(asciiOptions))
			{
				AliasSql(ascii)
					.ShouldNotContain("親");
			}

			counter.Count.ShouldBe(2);

			// the first context's options have the same ID: without this its prepared SQL would answer
			Query.ClearCaches();

			using (var db = new DataConnection(AutoDetectOptions(key)))
			{
				AliasSql(db)
					.ShouldContain("親");
			}

			counter.Count.ShouldBe(2);
		}

		// TO-30, A-5: constructing a context does not probe; its first executed query does - the combined eager load too.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetResolvedAtFirstQuery([IncludeDataSources(TestProvName.AllPostgreSQL)] string context, [Values] bool combined)
		{
			var cs = combined ? CreatePostgreSQLDatabase(context, "l2d_latin1_lazy", "LATIN1") : FreshKey(context);

			using var setup    = new DataConnection(OptionsFor(context, cs));
			using var parents  = combined ? setup.CreateLocalTable<Parent>() : null;
			using var children = combined ? setup.CreateLocalTable<Child>() : null;

			parents?.Insert(() => new Parent { ParentID = 1 });
			children?.Insert(() => new Child { ParentID = 1, ChildID = 1 });

			DatabaseInfoCache.ClearAll();

			var options = OptionsFor(context, cs)
				.UseCombinedCommands(combined);

			using var counter = new ProbeCounter();
			using var db      = new DataConnection(options);

			counter.Count.ShouldBe(0);

			if (combined)
			{
				// 親 has no LATIN1 form: an unresolved context would keep it and fail with 22P05
				var withChildren = db
					.GetTable<Parent>()
					.LoadWith(p => p.Children);

				var loaded =
					(
						from 親 in withChildren
						where 親.ParentID == 1
						select 親
					)
					.ToList();

				loaded
					.Single()
					.Children
					.Count
					.ShouldBe(1);
				db.LastQuery
					.ShouldNotBeNull()
					.ShouldNotContain("親");
			}
			else
			{
				ResolveCharsets(db);
			}

			counter.Count.ShouldBe(1);
		}

		// TO-31, A-5: a cold-key preview neither probes nor fixes the query's rendering; executed queries then reuse one render.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetPreviewDoesNotProbe([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			var options = OptionsFor(context, FreshKey(context));

			using var counter = new ProbeCounter();
			using var db      = new RenderCountingConnection(options);

			var query = AliasQuery(db);

			query
				.ToSqlQuery()
				.Sql
				.ShouldNotContain("親");

			counter.Count.ShouldBe(0);

			query.ToList();

			counter.Count.ShouldBe(1);
			db.LastQuery
				.ShouldNotBeNull()
				.ShouldContain("親");

			var renders = db.Renders;

			for (var i = 0; i < 3; i++)
				query.ToList();

			db.Renders.ShouldBe(renders);

			query
				.ToSqlQuery()
				.Sql
				.ShouldContain("親");
		}

		sealed class RenderCountingConnection(DataOptions options) : DataConnection(options)
		{
			public int Renders;

			protected override SqlStatement ProcessQuery(SqlStatement statement, EvaluationContext context)
			{
				Renders++;
				return base.ProcessQuery(statement, context);
			}
		}

		// One factory delegate serving two databases, chosen per context by Tenant.
		sealed class TenantFactory(IDataProvider provider)
		{
			public string Tenant = null!;

			public DataOptions Options(bool combined) => new DataOptions()
				.UseConnectionFactory(provider, _ => provider.CreateConnection(Tenant))
				.UseCombinedCommands(combined);
		}

		// TO-32, A-5: two databases behind one factory keep their own aliases for one query shape.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetFactoryTenants([IncludeDataSources(TestProvName.AllPostgreSQL)] string context, [Values] bool combined)
		{
			var latin1 = CreatePostgreSQLDatabase(context, "l2d_latin1_tenant", "LATIN1");
			var utf8   = FreshKey(context);

			using var setup    = new DataConnection(OptionsFor(context, latin1));
			using var parents  = setup.CreateLocalTable<Parent>();
			using var children = setup.CreateLocalTable<Child>();

			parents.Insert(() => new Parent { ParentID = 1 });
			children.Insert(() => new Child { ParentID = 1, ChildID = 1 });

			var sql     = new List<string>();
			var factory = new TenantFactory(setup.DataProvider);
			var options = factory.Options(combined)
				.UseTracing(info =>
				{
					DataConnection.DefaultOnTraceConnection(info);

					if (info.TraceInfoStep == TraceInfoStep.BeforeExecute && info.SqlText is { } text)
						sql.Add(text);
				});

			foreach (var tenant in new[] { utf8, latin1, utf8, latin1 })
			{
				factory.Tenant = tenant;
				sql.Clear();

				using var db = new DataConnection(options);

				var withChildren = db
					.GetTable<Parent>()
					.LoadWith(p => p.Children);

				(
					from 親 in withChildren
					where 親.ParentID == 1
					select 親
				)
				.ToList()
				.Count
				.ShouldBe(1);

				if (ReferenceEquals(tenant, utf8))
					sql.ShouldContain(text => text.Contains("親", StringComparison.Ordinal));
				else
					sql.ShouldNotContain(text => text.Contains("親", StringComparison.Ordinal));
			}
		}

		// TO-38, A-5: the second database's rendering is stored too - its later executions do not render again.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetSecondSetStored([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			var latin1 = CreatePostgreSQLDatabase(context, "l2d_latin1_second", "LATIN1");
			var utf8   = FreshKey(context);

			using var setup    = new DataConnection(OptionsFor(context, latin1));
			using var parents  = setup.CreateLocalTable<Parent>();
			using var children = setup.CreateLocalTable<Child>();

			var factory = new TenantFactory(setup.DataProvider);
			var options = factory.Options(combined: false);

			foreach (var tenant in new[] { utf8, latin1 })
			{
				factory.Tenant = tenant;

				using var db = new RenderCountingConnection(options);

				AliasQuery(db)
					.ToList();
			}

			using (var db = new RenderCountingConnection(options))
			{
				ResolveCharsets(db);

				var renders = db.Renders;

				for (var i = 0; i < 2; i++)
					AliasQuery(db)
						.ToList();

				db.Renders.ShouldBe(renders);
				db.LastQuery
					.ShouldNotBeNull()
					.ShouldNotContain("親");
			}
		}

		// TO-33, A-6: a probe that fails on a busy connection is that context's failure - the next idle context reads again.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetBusyConnectionNotCached([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			var key      = FreshKey(context);
			var provider = OptionsFor(context, key).ConnectionOptions.DataProvider!;

			using var raw = provider.CreateConnection(key);

			raw.Open();

			// a wrapper is not an NpgsqlConnection, so the read takes SHOW server_encoding, which a busy connection rejects
			using var wrapped = new ProfiledDbConnection(raw, null);

			var supplied = new DataOptions()
				.UseConnection(provider, wrapped);

			var expiration = DatabaseInfoCache.FailedDetectionExpiration;

			using var counter = new ProbeCounter();

			try
			{
				DatabaseInfoCache.FailedDetectionExpiration = TimeSpan.FromHours(1);

				using (var command = raw.CreateCommand())
				{
					command.CommandText = "SELECT 1";

					using var reader = command.ExecuteReader();

					reader.Read();

					using var busy = new DataConnection(supplied);

					Assert.That(() => ResolveCharsets(busy), Throws.Exception);

					PreviewAliasSql(busy)
						.ShouldNotContain("親");
				}

				// the window is still an hour: a busy-connection failure was not cached for the key
				using (var idle = new DataConnection(supplied))
					AliasSql(idle)
						.ShouldContain("親");

				counter.Count.ShouldBe(2);
			}
			finally
			{
				DatabaseInfoCache.FailedDetectionExpiration = expiration;
			}
		}

		// Supplies the password only on the async open, as an access-token interceptor would.
		sealed class AsyncPasswordInterceptor(string password) : ConnectionInterceptor
		{
			public override Task ConnectionOpeningAsync(ConnectionEventData eventData, DbConnection connection, CancellationToken cancellationToken)
			{
				if (!connection.ConnectionString.Contains("Password=", StringComparison.OrdinalIgnoreCase))
					connection.ConnectionString += ";Password=" + password;

				return Task.CompletedTask;
			}
		}

		// A fresh key whose password only AsyncPasswordInterceptor supplies.
		(string Key, string Password) KeyWithoutPassword(string context)
		{
			var builder  = new DbConnectionStringBuilder { ConnectionString = FreshKey(context) };
			var password = (string)builder["Password"];

			builder.Remove("Password");

			return (builder.ConnectionString, password);
		}

		static DataOptions TracingSql(DataOptions options, List<string> sql)
		{
			return options.UseTracing(info =>
			{
				DataConnection.DefaultOnTraceConnection(info);

				if (info.TraceInfoStep == TraceInfoStep.BeforeExecute && info.SqlText is { } text)
					lock (sql)
						sql.Add(text);
			});
		}

		// TO-39, A-6: every async entry opens asynchronously before probing a cold key, so an async-only interceptor works
		// (PostgreSQL: a password the interceptor supplies, a UTF8 database whose aliases show the probe ran).
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		[UsesRemoteContext]
		public async Task TestIdentifierCharsetAsyncEntries(
			[IncludeDataSources(TestProvName.AllPostgreSQL)] string context,
			[Values("ToList", "Insert", "Identity", "Eager", "EagerNoTransaction", "RemoteToList", "RemoteInsert", "RemoteIdentity")] string entry)
		{
			using var setup    = GetDataConnection(context);
			using var children = setup.CreateLocalTable<Child>("ChildAsyncEntry");
			using var persons  = setup.CreateLocalTable<Person>("PersonAsyncEntry");

			var (key, password) = KeyWithoutPassword(context);

			var sql     = new List<string>();
			var options = TracingSql(OptionsFor(context, key), sql)
				.UseInterceptor(new AsyncPasswordInterceptor(password))
				.UseCombinedCommands(entry.StartsWith("Eager", StringComparison.Ordinal))
				// the load transaction opens the connection before the eager runner; without it the runner meets it closed
				.UseEagerLoadingTransaction(entry != "EagerNoTransaction");

			if (entry.StartsWith("Remote", StringComparison.Ordinal))
			{
				using var backend = new DataConnection(options);
				using var remote  = new RewritingRemoteDataContext(backend, NewName("Test.AsyncEntry."), typeof(PostgreSQLIdentifierService).AssemblyQualifiedName!);

				// GetInfo resolves the key; cleared, the server's own async entry meets it cold
				PreviewAliasSql(remote);
				DatabaseInfoCache.ClearAll();

				await RunAsyncEntry(remote, entry.Substring("Remote".Length));
			}
			else
			{
				using var db = new DataConnection(options);

				await RunAsyncEntry(db, entry);
			}

			lock (sql)
				sql.ShouldContain(text => text.Contains("親", StringComparison.Ordinal));
		}

		static async Task RunAsyncEntry(IDataContext db, string entry)
		{
			var parents = db.GetTable<Parent>();

			switch (entry)
			{
				case "ToList":
					await AliasQuery(db)
						.ToListAsync();
					break;

				case "Insert":
					await
					(
						from 親 in parents
						where 親.ParentID == 1
						select 親
					)
					.InsertAsync(db.GetTable<Child>().TableName("ChildAsyncEntry"), 親 => new Child { ParentID = 親.ParentID, ChildID = 9001 });
					break;

				case "Identity":
					await
					(
						from 親 in db.GetTable<Person>()
						where 親.ID == 1
						select 親
					)
					.InsertWithInt32IdentityAsync(db.GetTable<Person>().TableName("PersonAsyncEntry"), 親 => new Person { FirstName = 親.FirstName, LastName = 親.LastName, Gender = 親.Gender });
					break;

				case "Eager":
				case "EagerNoTransaction":
				{
					var withChildren = parents
						.LoadWith(p => p.Children);

					await
					(
						from 親 in withChildren
						where 親.ParentID == 1
						select 親
					)
					.ToListAsync();
					break;
				}
			}
		}

		// TO-39, A-6: a read that fails after the async open is the database's - it backs off for the failure window.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public async Task TestIdentifierCharsetAsyncFailedReadBacksOff([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			var key      = FreshKey(context);
			var provider = OptionsFor(context, key).ConnectionOptions.DataProvider!;
			var options  = FailingReadOptions(provider, key, new FailingCharsetReadProfiler());

			var expiration = DatabaseInfoCache.FailedDetectionExpiration;

			using var counter = new ProbeCounter();

			try
			{
				DatabaseInfoCache.FailedDetectionExpiration = TimeSpan.FromHours(1);

				for (var i = 0; i < 2; i++)
				{
					using var db = new DataConnection(options);

					await AliasQuery(db)
						.ToListAsync();

					db.LastQuery
						.ShouldNotBeNull()
						.ShouldNotContain("親");
				}

				counter.Count.ShouldBe(1);
			}
			finally
			{
				DatabaseInfoCache.FailedDetectionExpiration = expiration;
			}
		}

		// A context whose render throws after the charset probe ran.
		sealed class RenderRefusingConnection(DataOptions options) : DataConnection(options)
		{
			protected override SqlStatement ProcessQuery(SqlStatement statement, EvaluationContext context)
				=> throw new InvalidOperationException("render refused");
		}

		// TO-43, A-7: an async probe leaves a supplied connection as it found it, though the render after it throws
		// (PostgreSQL: a closed NpgsqlConnection supplied to the context, the probe the first thing to open it).
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public async Task TestIdentifierCharsetAsyncProbeRestoresConnection(
			[IncludeDataSources(TestProvName.AllPostgreSQL)] string context,
			[Values("ToList", "Insert", "Identity")]          string entry)
		{
			using var setup    = GetDataConnection(context);
			using var children = setup.CreateLocalTable<Child>("ChildAsyncEntry");
			using var persons  = setup.CreateLocalTable<Person>("PersonAsyncEntry");

			var key      = FreshKey(context);
			var provider = OptionsFor(context, key).ConnectionOptions.DataProvider!;

			using var connection = provider.CreateConnection(key);

			var options = new DataOptions()
				.UseConnection(provider, connection);

			using var counter = new ProbeCounter();

			var db = new RenderRefusingConnection(options);

			try
			{
				await Assert.ThatAsync(() => RunAsyncEntry(db, entry), Throws.InvalidOperationException);

				connection.State.ShouldBe(ConnectionState.Closed);

				// the context must not close a connection the caller opened after the failed query
				connection.Open();
			}
			finally
			{
				db.Dispose();
			}

			connection.State.ShouldBe(ConnectionState.Open);

			connection.Close();

			using (var plain = new DataConnection(options))
			{
				AliasSql(plain)
					.ShouldContain("親");
			}

			counter.Count.ShouldBe(1);
		}

		// TO-40, A-7: a server answer that is a failure is kept by the remote client for the failure window, then asked
		// again; a reliable answer is kept for good.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		[UsesRemoteContext]
		public void TestRemote_UnreliableAnswerKeptForWindow([IncludeDataSources(false, TestProvName.AllPostgreSQL)] string context, [Values] bool failedRead)
		{
			var key           = FreshKey(context);
			var provider      = OptionsFor(context, key).ConnectionOptions.DataProvider!;
			var profiler      = new FailingCharsetReadProfiler();
			var configuration = NewName("Test.Unreliable.");
			var infos         = 0;
			var failNext      = true;

			// (a) the server's probe open refused once; (b) the server's read refused until switched off
			var options = failedRead
				? FailingReadOptions(provider, key, profiler)
				: OptionsFor(context, key)
					.UseBeforeConnectionOpened(_ =>
					{
						if (failNext)
						{
							failNext = false;
							throw new InvalidOperationException("probe open refused");
						}
					});

			var expiration = DatabaseInfoCache.FailedDetectionExpiration;

			try
			{
				DatabaseInfoCache.FailedDetectionExpiration = TimeSpan.FromHours(1);

				using var backend = new DataConnection(options);

				string Preview()
				{
					using var remote = new RewritingRemoteDataContext(backend, configuration, typeof(PostgreSQLIdentifierService).AssemblyQualifiedName!, _ => infos++);

					return PreviewAliasSql(remote);
				}

				Preview()
					.ShouldNotContain("親");

				infos.ShouldBe(1);

				// inside the window the client keeps the marked answer
				Preview()
					.ShouldNotContain("親");

				infos.ShouldBe(1);

				profiler.Fail                               = false;
				DatabaseInfoCache.FailedDetectionExpiration = TimeSpan.Zero;

				Preview()
					.ShouldContain("親");

				infos.ShouldBe(2);

				// a reliable answer does not expire
				Preview()
					.ShouldContain("親");

				infos.ShouldBe(2);
			}
			finally
			{
				DatabaseInfoCache.FailedDetectionExpiration = expiration;
			}
		}

		// TO-40(c), A-6: a marked answer is parsed whole - its Length charset counts the alias - and, with the failure
		// window at zero (A-7), not kept.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		[UsesRemoteContext]
		public void TestRemote_MarkedAnswerParsed([IncludeDataSources(false, TestProvName.AllPostgreSQL)] string context)
		{
			using var backend = new DataConnection(OptionsFor(context, GetConnectionString(context)));

			var configuration = NewName("Test.Marked.");
			var infos         = 0;
			var expiration    = DatabaseInfoCache.FailedDetectionExpiration;

			// 20 Latin-1 bytes: kept whole when Length is Latin-1, cut when it is Unknown (4 bytes each, 80 > 63)
			const string Alias = "éééééééééééééééééééé";

			try
			{
				DatabaseInfoCache.FailedDetectionExpiration = TimeSpan.Zero;

				for (var i = 0; i < 2; i++)
				{
					using var remote = new RewritingRemoteDataContext(backend, configuration, typeof(PostgreSQLIdentifierService).AssemblyQualifiedName!, info =>
					{
						infos++;
						info.IdentifierCharsets = "28591;28591;!";
					});

					(
						from éééééééééééééééééééé in remote.GetTable<Parent>()
						from x in remote.GetTable<Child>()
						where x.ParentID >= éééééééééééééééééééé.ParentID
						select éééééééééééééééééééé.ParentID
					)
					.ToSqlQuery()
					.Sql
					.ShouldContain(Alias);
				}

				infos.ShouldBe(2);
			}
			finally
			{
				DatabaseInfoCache.FailedDetectionExpiration = expiration;
			}
		}

		// TO-46, A-7: the client parses each subset name on the wire, ordinally; an unknown or differently cased name is
		// Unknown (ASCII). Where the base code page does not load, every arm previews ASCII. PostgreSQL: the client applies
		// the answer to PostgreSQLIdentifierService, whose limit no alias here reaches.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		[UsesRemoteContext]
		public void TestRemote_SubsetCharsetsParsed(
			[IncludeDataSources(false, TestProvName.AllPostgreSQL)] string context,
			[Values("936:gb2312", "936:gbk", "936:GB2312", "932:jisx0208sjis", "51932:jisx0208euc", "950:big5")] string charset)
		{
			using var backend = new DataConnection(OptionsFor(context, GetConnectionString(context)));
			using var remote  = new RewritingRemoteDataContext(backend, NewName("Test.SubsetWire."), typeof(PostgreSQLIdentifierService).AssemblyQualifiedName!, info =>
			{
				info.IdentifierCharsets = charset + ";" + charset;
			});

			var sql =
			(
				from 們 in remote.GetTable<Parent>()
				from 人 in remote.GetTable<Child>()
				from 髙 in remote.GetTable<Parent>()
				from 親 in remote.GetTable<Child>()
				from 碁 in remote.GetTable<Parent>()
				from ｱ in remote.GetTable<Child>()
				where 人.ParentID >= 們.ParentID && 親.ParentID >= 髙.ParentID && ｱ.ParentID >= 碁.ParentID
				select 人.ParentID
			)
			.ToSqlQuery()
			.Sql;

			var codePage = int.Parse(charset.Split(':')[0], CultureInfo.InvariantCulture);

			if (IdentifierCharset.FromCodePage(codePage) == IdentifierCharset.Unknown || charset is "936:gbk" or "936:GB2312")
			{
				sql.ShouldNotContain("人");
				sql.ShouldNotContain("親");
				return;
			}

			switch (charset)
			{
				case "936:gb2312":
					sql.ShouldNotContain("們");
					sql.ShouldContain("人");
					break;

				case "932:jisx0208sjis":
					sql.ShouldNotContain("髙");
					sql.ShouldContain("親");
					sql.ShouldContain("ｱ");
					break;

				case "51932:jisx0208euc":
					sql.ShouldNotContain("髙");
					sql.ShouldContain("親");
					break;

				case "950:big5":
					sql.ShouldNotContain("碁");
					sql.ShouldContain("人");
					break;
			}
		}

		// TO-41, A-6: a provider outside linq2db wires its own detector through the public members.
		sealed class Latin1Detector : ProviderDetectorBase<Latin1Detector.Provider, Latin1Detector.Version>
		{
			public enum Provider { Default }
			public enum Version  { AutoDetect, V1 }

			public Latin1Detector() : base(Version.AutoDetect, Version.V1)
			{
			}

			public override IDataProvider? DetectProvider(ConnectionOptions options)                                          => null;
			public override IDataProvider  GetDataProvider(ConnectionOptions options, Provider provider, Version version)      => throw new NotSupportedException();
			protected override Version?    DetectServerVersion(DbConnection connection, DbTransaction? transaction)           => Version.V1;
			protected override DbConnection CreateConnection(Provider provider, string connectionString)                     => throw new NotSupportedException();

			protected override IdentifierCharsets? DetectIdentifierCharsets(DbConnection connection, DbTransaction? transaction, Version? serverVersion)
				=> IdentifierCharsets.Of(IdentifierCharset.FromCodePage(28591));
		}

		sealed class ExternalPostgreSQLProvider() : PostgreSQLDataProvider("ExternalPostgreSQL", PostgreSQLVersion.v15)
		{
			static readonly Latin1Detector _detector = new();

			protected override IdentifierCharsets? ResolveIdentifierCharsets(DataConnection dataConnection, bool probe)
				=> _detector.GetIdentifierCharsets(dataConnection, probe);
		}

		// TO-41, A-6: a provider outside linq2db (a PostgreSQL subclass) answers through the public detector API.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetExternalProvider([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			var options = new DataOptions()
				.UseConnectionString(new ExternalPostgreSQLProvider(), FreshKey(context));

			using var counter = new ProbeCounter();
			using var db      = new DataConnection(options);

			PreviewAliasSql(db)
				.ShouldNotContain("親");

			counter.Count.ShouldBe(0);

			ResolveCharsets(db);

			counter.Count.ShouldBe(1);

			var sql =
				(
					from é in db.GetTable<Parent>()
					from 親 in db.GetTable<Child>()
					where 親.ParentID >= é.ParentID
					select é.ParentID
				)
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("é");
			sql.ShouldNotContain("親");
		}

		// TO-34, A-5: a cold-key probe inside the context's own transaction reads the startup parameters, no SQL.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetProbeInsideTransaction([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			using var setup = GetDataConnection(context);
			using var table = setup.CreateLocalTable<Child>("ChildTx");

			var options  = OptionsFor(context, FreshKey(context));
			var commands = new List<string>();

			using var listener = new ActivityListener
			{
				ShouldListenTo  = source => source.Name == "Npgsql",
				Sample          = (ref _) => ActivitySamplingResult.AllDataAndRecorded,
				ActivityStopped = activity =>
				{
					// Npgsql 8 tags the text as db.statement, Npgsql 10 as db.query.text
					if ((activity.GetTagItem("db.query.text") ?? activity.GetTagItem("db.statement")) is string text)
						lock (commands)
							commands.Add(text);
				},
			};

			ActivitySource.AddActivityListener(listener);

			using var counter = new ProbeCounter();

			using (var db = new DataConnection(options))
			{
				using var transaction = db.BeginTransaction();

				db
					.GetTable<Child>()
					.TableName("ChildTx")
					.Insert(() => new Child { ParentID = 1, ChildID = 1 });

				PreviewAliasSql(db)
					.ShouldContain("親");

				transaction.Commit();
			}

			counter.Count.ShouldBe(1);

			lock (commands)
			{
				commands.ShouldContain(c => c.Contains("INSERT", StringComparison.OrdinalIgnoreCase));
				commands.ShouldNotContain(c => c.Contains("server_encoding", StringComparison.OrdinalIgnoreCase));
			}

			table
				.Count()
				.ShouldBe(1);
		}

		// TO-37, A-5: a wrapped connection (MiniProfiler without the unwrap interceptor) reads through SHOW.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetWrappedConnection([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			var key      = FreshKey(context);
			var provider = OptionsFor(context, key).ConnectionOptions.DataProvider!;
			var options  = new DataOptions()
				.UseConnectionFactory(provider, _ => new ProfiledDbConnection(provider.CreateConnection(key), null));

			using var db = new DataConnection(options);

			AliasSql(db)
				.ShouldContain("親");
		}

		static IQueryable<int> AliasQuery(IDataContext db)
		{
			return
				from 親 in db.GetTable<Parent>()
				from x in db.GetTable<Child>()
				where x.ParentID >= 親.ParentID
				select 親.ParentID;
		}

		// A preview never probes, so the context's charsets are resolved by an executed query first.
		static void ResolveCharsets(IDataContext db) => db.Select(() => 1);

		static string AliasSql(IDataContext db)
		{
			ResolveCharsets(db);

			return PreviewAliasSql(db);
		}

		static string PreviewAliasSql(IDataContext db)
		{
			return
				(
					from 親 in db.GetTable<Parent>()
					from x in db.GetTable<Child>()
					where x.ParentID >= 親.ParentID
					select 親.ParentID
				)
				.ToSqlQuery()
				.Sql;
		}

		static DataOptions AutoDetectOptions(string connectionString)
		{
			return new DataOptions()
				.UsePostgreSQL(connectionString);
		}

		static string NewName(string prefix)
		{
			var suffix = Guid
				.NewGuid()
				.ToString("N");

			return prefix + suffix;
		}

		// TO-8: one probe per connection key while cached, on the connection-string, configuration-string and
		// supplied-connection routes.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetDetectedOnce([IncludeDataSources(TestProvName.AllPostgreSQL)] string context, [Values(0, 1, 2, 3)] int route)
		{
			DatabaseInfoCache.ClearAll();

			var key     = FreshKey(context);
			var options = OptionsFor(context, key);

			using var counter = new ProbeCounter();

			switch (route)
			{
				case 0:
					for (var i = 0; i < 3; i++)
						using (var db = new DataConnection(options))
							AliasSql(db)
								.ShouldContain("親");
					break;

				case 1:
				{
					var configuration = NewName("l2d-charset-");

					DataConnection.AddConfiguration(configuration, key, options.ConnectionOptions.DataProvider);

					for (var i = 0; i < 3; i++)
						using (var db = new DataConnection(configuration))
							AliasSql(db)
								.ShouldContain("親");
					break;
				}

				case 2:
				{
					var provider = options.ConnectionOptions.DataProvider!;

					using var connection = provider.CreateConnection(key);

					var supplied = new DataOptions()
						.UseConnection(provider, connection);

					for (var i = 0; i < 3; i++)
						using (var db = new DataConnection(supplied))
							AliasSql(db)
								.ShouldContain("親");
					break;
				}

				// AutoDetect over a closed supplied connection: the version route keys on the string before the first
				// open, the charset route on the one Npgsql rewrites it to.
				case 3:
				{
					using var connection = options.ConnectionOptions.DataProvider!.CreateConnection(key);

					for (var i = 0; i < 3; i++)
					{
						var detected = PostgreSQLTools.GetDataProvider(PostgreSQLVersion.AutoDetect, connection: connection);

						var supplied = new DataOptions()
							.UseConnection(detected, connection);

						using var db = new DataConnection(supplied);

						AliasSql(db)
							.ShouldContain("親");
					}

					break;
				}
			}

			counter.Count.ShouldBe(1);
		}

		// TO-8(d), A-1: the supplied-connection key reads ConnectionString and Database of a closed connection; on these
		// drivers a throwing getter would end silently in ASCII aliases. All three test databases are Unicode.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetSuppliedConnection([IncludeDataSources(TestProvName.AllOracle11, TestProvName.AllSybase, TestProvName.AllFirebird)] string context)
		{
			DatabaseInfoCache.ClearAll();

			using var db0        = GetDataConnection(context);
			using var connection = db0.DataProvider.CreateConnection(GetConnectionString(context));
			using var counter    = new ProbeCounter();

			var supplied = new DataOptions()
				.UseConnection(db0.DataProvider, connection);

			for (var i = 0; i < 2; i++)
				using (var db = new DataConnection(supplied))
					AliasSql(db)
						.ShouldContain("親");

			counter.Count.ShouldBe(1);
		}

		// Debug test runs register ActivityStatistics.Factory globally, Release runs only with metrics on: this gated
		// copy covers both, and records whether the factory threw (the probe swallows it into ASCII aliases).
		static          bool       _statisticsAdded;
		static          int        _statisticsOn;
		static          Exception? _statisticsError;

		// TO-22: a probe runs under LinqToDB.Tools' ActivityStatistics factory.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetProbeUnderActivityStatistics([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			lock (_probeCounterGate)
			{
				if (!_statisticsAdded)
				{
					ActivityService.AddFactory(static id =>
					{
						if (Volatile.Read(ref _statisticsOn) == 0)
							return null;

						try
						{
							return ActivityStatistics.Factory(id);
						}
						catch (Exception ex)
						{
							_statisticsError = ex;
							throw;
						}
					});

					_statisticsAdded = true;
				}
			}

			_statisticsError = null;
			Volatile.Write(ref _statisticsOn, 1);

			try
			{
				var options = OptionsFor(context, FreshKey(context));

				using var counter = new ProbeCounter();
				using var db      = new DataConnection(options);

				AliasSql(db)
					.ShouldContain("親");

				counter.Count.ShouldBe(1);
			}
			finally
			{
				Volatile.Write(ref _statisticsOn, 0);
			}

			_statisticsError.ShouldBeNull();
		}

		// TO-25: the cached version of a supplied connection follows ChangeDatabase (SQL Server's version is the
		// current database's compatibility level).
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestSuppliedConnectionVersionFollowsDatabase([IncludeDataSources(TestProvName.AllSqlServer2022)] string context)
		{
			(string name, int level)[] databases = [("l2d_compat_110", 110), ("l2d_compat_160", 160)];

			using var db = GetDataConnection(context);

			foreach (var (name, level) in databases)
			{
				db.Execute($"IF DB_ID('{name}') IS NULL CREATE DATABASE [{name}]");
				db.Execute($"ALTER DATABASE [{name}] SET COMPATIBILITY_LEVEL = {level}");
			}

			var client = context.Contains(".MS", StringComparison.Ordinal)
				? SqlServerProvider.MicrosoftDataSqlClient
				: SqlServerProvider.SystemDataSqlClient;

			using var connection = db.DataProvider.CreateConnection(GetConnectionString(context));

			connection.Open();

			DatabaseInfoCache.ClearAll();

			connection.ChangeDatabase(databases[0].name);

			SqlServerTools.GetDataProvider(SqlServerVersion.AutoDetect, client, connection: connection)
				.ShouldBeSameAs(SqlServerTools.GetDataProvider(SqlServerVersion.v2012, client));

			connection.ChangeDatabase(databases[1].name);

			SqlServerTools.GetDataProvider(SqlServerVersion.AutoDetect, client, connection: connection)
				.ShouldBeSameAs(SqlServerTools.GetDataProvider(SqlServerVersion.v2022, client));
		}

		// TO-9: providers whose identifiers do not depend on a database charset never probe.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetNotDetectedOutOfScope([IncludeDataSources(ProviderName.SQLiteMS, TestProvName.AllSqlServer2022)] string context)
		{
			using var counter = new ProbeCounter();
			using var db      = GetDataConnection(context);

			AliasSql(db)
				.ShouldContain("親");

			counter.Count.ShouldBe(0);
		}

		// TO-12a, A-7: a refused probe open is the query's one open attempt - it throws, nothing is cached, the next context
		// reads again. The factory arm refuses the connection itself, which the probe creates on the factory route.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetRefusedOpenNotCached([IncludeDataSources(TestProvName.AllPostgreSQL)] string context, [Values] bool factory)
		{
			var key      = FreshKey(context);
			var provider = OptionsFor(context, key).ConnectionOptions.DataProvider!;
			var attempts = 0;
			var failNext = true;

			void Attempt()
			{
				attempts++;

				if (failNext)
				{
					failNext = false;
					throw new InvalidOperationException("probe open refused");
				}
			}

			var options = factory
				? new DataOptions()
					.UseConnectionFactory(provider, _ =>
					{
						Attempt();
						return provider.CreateConnection(key);
					})
				: OptionsFor(context, key)
					.UseBeforeConnectionOpened(_ => Attempt());

			var expiration = DatabaseInfoCache.FailedDetectionExpiration;

			using var counter = new ProbeCounter();

			try
			{
				DatabaseInfoCache.FailedDetectionExpiration = TimeSpan.FromHours(1);

				using (var db = new DataConnection(options))
				{
					Assert.That(() => AliasSql(db), Throws.InvalidOperationException);

					attempts.ShouldBe(1);
				}

				using (var db = new DataConnection(options))
				{
					AliasSql(db)
						.ShouldContain("親");
				}

				// the factory arm fails before the probe starts
				counter.Count.ShouldBe(factory ? 1 : 2);
			}
			finally
			{
				DatabaseInfoCache.FailedDetectionExpiration = expiration;
			}
		}

		// Fails the SHOW server_encoding read of a wrapped connection - a read the database refuses.
		sealed class FailingCharsetReadProfiler : IDbProfiler
		{
			public bool Fail = true;

			public bool IsActive => true;

			public void ExecuteStart(IDbCommand profiledDbCommand, SqlExecuteType executeType)
			{
				if (Fail && profiledDbCommand is DbCommand command && command.CommandText.Contains("server_encoding", StringComparison.Ordinal))
					throw new InvalidOperationException("server_encoding read refused");
			}

			public void ExecuteFinish(IDbCommand profiledDbCommand, SqlExecuteType executeType, DbDataReader? reader) { }
			public void ReaderFinish (IDataReader reader)                                                              { }
			public void OnError      (IDbCommand profiledDbCommand, SqlExecuteType executeType, Exception exception)  { }
		}

		static DataOptions FailingReadOptions(IDataProvider provider, string key, FailingCharsetReadProfiler profiler)
		{
			return new DataOptions()
				.UseConnectionFactory(provider, _ => new ProfiledDbConnection(provider.CreateConnection(key), profiler));
		}

		// TO-12b, A-6: a read the database refuses on a connection the probe opened backs off for the failure window.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetFailedReadBacksOff([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			var key      = FreshKey(context);
			var provider = OptionsFor(context, key).ConnectionOptions.DataProvider!;
			var profiler = new FailingCharsetReadProfiler();
			var options  = FailingReadOptions(provider, key, profiler);

			var expiration = DatabaseInfoCache.FailedDetectionExpiration;

			using var counter = new ProbeCounter();

			try
			{
				DatabaseInfoCache.FailedDetectionExpiration = TimeSpan.FromHours(1);

				for (var i = 0; i < 2; i++)
				{
					using var db = new DataConnection(options);

					AliasSql(db)
						.ShouldNotContain("親");
				}

				counter.Count.ShouldBe(1);

				profiler.Fail                               = false;
				DatabaseInfoCache.FailedDetectionExpiration = TimeSpan.Zero;

				using (var db = new DataConnection(options))
				{
					AliasSql(db)
						.ShouldContain("親");
				}

				counter.Count.ShouldBe(2);
			}
			finally
			{
				DatabaseInfoCache.FailedDetectionExpiration = expiration;
			}
		}

		// TO-13: primary-key names count Latin-1 bytes on a LATIN1 database.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestPrimaryKeyName_Latin1Database([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			var cs = CreatePostgreSQLDatabase(context, "l2d_latin1_pk", "LATIN1");

			using var db = new DataConnection(OptionsFor(context, cs));

			// 62 characters, identical in the first 40: Latin-1 keeps PK_ + 60, UTF-8 would cut both to PK_ + 30×é
			var shared = new string('é', 40);

			using (db.CreateLocalTable<Child>(shared + "a" + new string('é', 21)))
			using (db.CreateLocalTable<Child>(shared + "b" + new string('é', 21)))
			{
			}
		}

		// TO-14: the eager-load alias sites use the connection's charsets, as the main statement does:
		// 0 - sequential eager load, 1 - combined commands over DbBatch, 2 - combined commands as one concatenated text.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestAliasSites_UseConnectionCharset([IncludeDataSources(TestProvName.AllPostgreSQL)] string context, [Values(0, 1, 2)] int site)
		{
			var sql = new List<string>();

			var options = OptionsFor(context, GetConnectionString(context))
				.WithOptions<PostgreSQLOptions>(o => o with { IdentifierEncoding = Encoding.ASCII })
				.UseCombinedCommands(site != 0)
				.UseDbBatch(site == 1)
				.UseTracing(info =>
				{
					DataConnection.DefaultOnTraceConnection(info);

					if (info.TraceInfoStep == TraceInfoStep.BeforeExecute && info.SqlText is { } text)
						sql.Add(text);
				});

			using var db = new DataConnection(options);

			var parents = db
				.GetTable<Parent>()
				.LoadWith(p => p.Children);

			var result =
				(
					from 親 in parents
					where 親.ParentID == 1
					select 親
				)
				.ToList();

			result.Count.ShouldBe(1);
			sql.Count.ShouldBeGreaterThan(0);

			foreach (var text in sql)
				text.ShouldNotContain("親");
		}

		// TO-14(c): an emulated InsertOrUpdate renders its UPDATE as a non-main scenario step; a subquery in the setter
		// carries its range variable there. PostgreSQL 9.2 / 9.3 emulate the upsert and run locally.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestAliasSites_EmulatedUpsertStep([IncludeDataSources(TestProvName.AllPostgreSQL93Minus)] string context)
		{
			var sql = new List<string>();

			var options = OptionsFor(context, GetConnectionString(context))
				.WithOptions<PostgreSQLOptions>(o => o with { IdentifierEncoding = Encoding.ASCII })
				.UseTracing(info =>
				{
					DataConnection.DefaultOnTraceConnection(info);

					if (info.TraceInfoStep == TraceInfoStep.BeforeExecute && info.SqlText is { } text)
						sql.Add(text);
				});

			using var db    = new DataConnection(options);
			using var table = db.CreateLocalTable<Patient>("l2d_upsert_patient");

			sql.Clear();

			for (var i = 0; i < 2; i++)
				table.InsertOrUpdate(
					() => new Patient { PersonID = 1, Diagnosis = "a" },
					p => new Patient
					{
						Diagnosis = table
							.Where(孫 => 孫.PersonID == p.PersonID)
							.Select(孫 => 孫.Diagnosis)
							.First() + "b",
					});

			table
				.Single()
				.Diagnosis
				.ShouldBe("ab");
			sql.Count.ShouldBeGreaterThan(0);

			foreach (var text in sql)
				text.ShouldNotContain("孫");
		}

		// TO-16: two option sets built from one base differ in charsets.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierEncodingOption_SharedBaseOptions([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			var baseOptions = OptionsFor(context, FreshKey(context));
			var ascii       = baseOptions
				.WithOptions<PostgreSQLOptions>(o => o with { IdentifierEncoding = Encoding.ASCII });
			var utf8        = baseOptions
				.WithOptions<PostgreSQLOptions>(o => o with { IdentifierEncoding = Encoding.UTF8 });

			for (var i = 0; i < 2; i++)
			{
				using (var db = new DataConnection(ascii))
					AliasSql(db)
						.ShouldNotContain("親");

				using (var db = new DataConnection(utf8))
					AliasSql(db)
						.ShouldContain("親");
			}
		}

		// TO-17: a charset-only entry from an explicit-version context never stands in for a detected version.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetEntryDoesNotSupplyVersion([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			DatabaseInfoCache.ClearAll();

			string expected;

			using (var independent = new DataConnection(AutoDetectOptions(FreshKey(context))))
				expected = independent.DataProvider.Name;

			var key = FreshKey(context);

			var explicitVersion = new DataOptions()
				.UseConnectionString(PostgreSQLTools.GetDataProvider(PostgreSQLVersion.v95), key);

			// the first query, not the construction, leaves the charset-only entry
			using (var db = new DataConnection(explicitVersion))
				ResolveCharsets(db);

			using var counter = new ProbeCounter();

			using (var detected = new DataConnection(AutoDetectOptions(key)))
				detected.DataProvider.Name.ShouldBe(expected);

			counter.Count.ShouldBe(1);
		}

		// TO-18: a failed version probe is not cached - the next construction probes again and succeeds.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestVersionProbeFailureIsNotCached([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			var unreachable = AutoDetectOptions("Server=localhost;Port=1;Database=x;User Id=x;Password=x;Timeout=2");

			Assert.That(() => new DataConnection(unreachable), Throws.Exception);

			string expected;

			using (var independent = new DataConnection(AutoDetectOptions(FreshKey(context))))
				expected = independent.DataProvider.Name;

			var failNext = true;
			var options  = AutoDetectOptions(FreshKey(context))
				.UseBeforeConnectionOpened(_ =>
			{
				if (failNext)
				{
					failNext = false;
					throw new InvalidOperationException("probe open refused");
				}
			});

			Assert.That(() => new DataConnection(options), Throws.InvalidOperationException);

			using var db = new DataConnection(options);

			db.DataProvider.Name.ShouldBe(expected);
		}

		// TO-19: UseOptions changes the charsets inside its scope and restores them on dispose.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestIdentifierEncodingUseOptions([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			using var db = new DataConnection(OptionsFor(context, GetConnectionString(context)));

			AliasSql(db)
				.ShouldContain("親");

			using (db.UseOptions(o => o.WithOptions<PostgreSQLOptions>(p => p with { IdentifierEncoding = Encoding.ASCII })))
				AliasSql(db)
					.ShouldNotContain("親");

			AliasSql(db)
				.ShouldContain("親");
		}

		// TO-19(b), A-3: UseOptions without an IdentifierEncoding change keeps the charsets - no probe on a connection
		// that may be busy.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetUseOptionsDoesNotProbe([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			using var db = new DataConnection(OptionsFor(context, FreshKey(context)));

			ResolveCharsets(db);
			DatabaseInfoCache.ClearAll();

			using var counter = new ProbeCounter();

			using (db.UseOptions(o => o.UseCommandTimeout(5)))
				AliasSql(db)
					.ShouldContain("親");

			counter.Count.ShouldBe(0);
		}

		// TO-20(b), A-5: the factory route probes on the context's own connection - one factory call per context, none
		// for a preview. TO-20(c), A-7: the same on async entries, whose probe opens and closes that connection first.
		// PostgreSQL: the factory route keys on the connection Npgsql creates.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public async Task TestIdentifierCharsetFactoryCalls(
			[IncludeDataSources(TestProvName.AllPostgreSQL)] string context,
			[Values("Sync", "ToList", "Insert")]              string entry)
		{
			using var setup    = GetDataConnection(context);
			using var children = setup.CreateLocalTable<Child>("ChildAsyncEntry");

			var key      = FreshKey(context);
			var provider = OptionsFor(context, key).ConnectionOptions.DataProvider!;
			var calls    = 0;
			var options  = new DataOptions()
				.UseConnectionFactory(provider, _ =>
				{
					calls++;
					return provider.CreateConnection(key);
				});

			using var db = new DataConnection(options);

			PreviewAliasSql(db)
				.ShouldNotContain("親");

			calls.ShouldBe(0);

			if (entry == "Sync")
				ResolveCharsets(db);
			else
				await RunAsyncEntry(db, entry);

			PreviewAliasSql(db)
				.ShouldContain("親");

			calls.ShouldBe(1);
		}

		// TO-20: the factory route probes once per database, and leaves a shared connection undisposed.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetConnectionFactory([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			DatabaseInfoCache.ClearAll();

			var key      = FreshKey(context);
			var provider = OptionsFor(context, key).ConnectionOptions.DataProvider!;

			using (var counter = new ProbeCounter())
			{
				for (var i = 0; i < 3; i++)
					using (var db = new DataConnection(FactoryOptions(provider, key)))
						AliasSql(db)
							.ShouldContain("親");

				counter.Count.ShouldBe(1);
			}

			var shared   = provider.CreateConnection(FreshKey(context));
			var disposed = false;

			shared.Disposed += (_, _) => disposed = true;

			try
			{
				var options = new DataOptions()
					.UseConnectionFactory(provider, _ => shared)
					.WithOptions<ConnectionOptions>(o => o with { DisposeConnection = false });

				using (var db = new DataConnection(options))
					AliasSql(db)
						.ShouldContain("親");

				disposed.ShouldBeFalse();
			}
			finally
			{
				shared.Dispose();
			}
		}

		static DataOptions FactoryOptions(IDataProvider provider, string connectionString)
		{
			// a new delegate per call, as a per-context capturing lambda over one data source would be
			return new DataOptions()
				.UseConnectionFactory(provider, _ => provider.CreateConnection(connectionString));
		}

		// TO-21: the default-configuration route resolves the default configuration's database charset.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetDefaultConfiguration([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			var cs            = CreatePostgreSQLDatabase(context, "l2d_latin1_default", "LATIN1");
			var configuration = NewName("l2d-default-");
			var saved         = DataConnection.DefaultConfiguration;

			using (var probe = GetDataConnection(context))
				DataConnection.AddConfiguration(configuration, cs, probe.DataProvider);

			try
			{
				DataConnection.DefaultConfiguration = configuration;

				using var db    = new DataConnection();
				using var table = SeedChild(db);

				RunAliasQuery(db, table, unicodeAlias: true)
					.Count
					.ShouldBe(1);
				db.LastQuery
					.ShouldNotBeNull()
					.ShouldNotContain("親");
			}
			finally
			{
				DataConnection.DefaultConfiguration = saved;
			}
		}

		// TO-23: the probe runs the context's own connection interceptors, so one that supplies credentials works.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetProbeRunsUseInterceptor([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			var builder  = new DbConnectionStringBuilder { ConnectionString = FreshKey(context) };
			var password = (string)builder["Password"];

			builder.Remove("Password");

			var options = OptionsFor(context, builder.ConnectionString)
				.UseInterceptor(new PasswordInterceptor(password));

			using var counter = new ProbeCounter();
			using var db      = new DataConnection(options);

			AliasSql(db)
				.ShouldContain("親");

			counter.Count.ShouldBe(1);
		}

		sealed class PasswordInterceptor(string password) : ConnectionInterceptor
		{
			public override void ConnectionOpening(ConnectionEventData eventData, DbConnection connection)
			{
				if (!connection.ConnectionString.Contains("Password=", StringComparison.OrdinalIgnoreCase))
					connection.ConnectionString += ";Password=" + password;
			}
		}

		// TO-27: a cold-key probe inside an ambient TransactionScope does not break the user's transaction.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772"), NonParallelizable]
		public void TestIdentifierCharsetProbeInsideTransactionScope([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllOracle11)] string context, [Values] bool factory)
		{
			using var setup = GetDataConnection(context);
			using var table = setup.CreateLocalTable<Child>("ChildScope");

			DatabaseInfoCache.ClearAll();
			Query.ClearCaches();

			using (var scope = new TransactionScope())
			{
				var provider         = setup.DataProvider;
				var connectionString = GetConnectionString(context);

				// A-5: on the factory route the probe opens and closes the context's own connection object
				var options = factory
					? new DataOptions()
						.UseConnectionFactory(provider, _ => provider.CreateConnection(connectionString))
					: new DataOptions()
						.UseConnectionString(provider, connectionString);

				using (var db = new DataConnection(options))
				{
					db
						.GetTable<Child>()
						.TableName("ChildScope")
						.Insert(() => new Child { ParentID = 1, ChildID = 1 });

					TestContext.Out.WriteLine($"Promoted: {Transaction.Current!.TransactionInformation.DistributedIdentifier != Guid.Empty}");
				}

				scope.Complete();
			}

			table
				.Count()
				.ShouldBe(1);
		}

		// TO-7: the remote client previews with the server's database charsets.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		[UsesRemoteContext]
		public void TestRemote_PreviewUsesServerCharset([IncludeDataSources(false, TestProvName.AllPostgreSQL)] string context)
		{
			var cs = CreatePostgreSQLDatabase(context, "l2d_latin1_remote", "LATIN1");

			using var backend = new DataConnection(OptionsFor(context, cs));
			using var db      = new RewritingRemoteDataContext(backend, $"Test.{nameof(TestRemote_PreviewUsesServerCharset)}", typeof(PostgreSQLIdentifierService).AssemblyQualifiedName!);

			var unicode =
				(
					from 親 in db.GetTable<Parent>()
					from x in db.GetTable<Child>()
					where x.ParentID >= 親.ParentID
					select 親.ParentID
				)
				.ToSqlQuery()
				.Sql;

			unicode.ShouldNotContain("親");

			var latin =
				(
					from é in db.GetTable<Parent>()
					from x in db.GetTable<Child>()
					where x.ParentID >= é.ParentID
					select é.ParentID
				)
				.ToSqlQuery()
				.Sql;

			latin.ShouldContain("é");
		}

		sealed class RewritingRemoteDataContext : RemoteDataContextBase
		{
			readonly DataOptions _backendOptions;
			readonly string      _configuration;
			readonly string      _identifierServiceType;

			readonly Action<LinqServiceInfo>? _onInfo;

			// ConfigurationInfo is cached process-wide per configuration string, so each case uses its own
			// name; BackendLinqService ignores it. onInfo sees (and may rewrite) each GetInfo answer.
			public RewritingRemoteDataContext(DataConnection backend, string configuration, string identifierServiceType, Action<LinqServiceInfo>? onInfo = null)
				: base(new DataOptions()
					.UseConfiguration(configuration))
			{
				_backendOptions        = backend.Options;
				_configuration         = configuration;
				_identifierServiceType = identifierServiceType;
				_onInfo                = onInfo;
			}

			protected override string ContextIDPrefix => _configuration;

			protected override ILinqService GetClient()
			{
				return new RewritingClient(new BackendLinqService(_backendOptions), _identifierServiceType, _onInfo);
			}

			sealed class BackendLinqService : LinqService
			{
				readonly DataOptions _options;

				public BackendLinqService(DataOptions options)
				{
					_options     = options;
					AllowUpdates = true;
				}

				public override DataConnection CreateDataContext(string? configuration) => new (_options);
			}

			sealed class RewritingClient : ILinqService, IDisposable
			{
				readonly ILinqService             _inner;
				readonly string                   _identifierServiceType;
				readonly Action<LinqServiceInfo>? _onInfo;

				public RewritingClient(ILinqService inner, string identifierServiceType, Action<LinqServiceInfo>? onInfo)
				{
					_inner                 = inner;
					_identifierServiceType = identifierServiceType;
					_onInfo                = onInfo;
				}

				public string? RemoteClientTag { get => _inner.RemoteClientTag; set => _inner.RemoteClientTag = value; }

				public void Dispose()
				{
				}

				public async Task<LinqServiceInfo> GetInfoAsync(string? configuration, CancellationToken cancellationToken = default)
				{
					var info = await _inner
						.GetInfoAsync(configuration, cancellationToken)
						.ConfigureAwait(false);

					info.IdentifierServiceType = _identifierServiceType;

					_onInfo?.Invoke(info);

					return info;
				}

				public Task<int>     ExecuteNonQueryAsync(string? configuration, string queryData, CancellationToken cancellationToken = default) => _inner.ExecuteNonQueryAsync(configuration, queryData, cancellationToken);
				public Task<string?> ExecuteScalarAsync  (string? configuration, string queryData, CancellationToken cancellationToken = default) => _inner.ExecuteScalarAsync(configuration, queryData, cancellationToken);
				public Task<string>  ExecuteReaderAsync  (string? configuration, string queryData, CancellationToken cancellationToken = default) => _inner.ExecuteReaderAsync(configuration, queryData, cancellationToken);
				public Task<int>     ExecuteBatchAsync   (string? configuration, string queryData, CancellationToken cancellationToken = default) => _inner.ExecuteBatchAsync(configuration, queryData, cancellationToken);
			}
		}
	}
}
