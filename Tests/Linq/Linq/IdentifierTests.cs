using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.DataProvider.PostgreSQL;
using LinqToDB.Internal.DataProvider.SQLite;
using LinqToDB.Internal.Infrastructure;
using LinqToDB.Mapping;
using LinqToDB.Remote;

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

		// Names that differ for C#, while SQL Server compares them by the database collation and takes each pair for one
		// name: kana types, character widths, sharp s, and letters its collation gives no weight.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestAliasName_EqualForServerCollation_Tables([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(
				from あ in db.Parent
				from ア in db.Parent.InnerJoin(p => p.ParentID == あ.ParentID)
				from Ａ in db.Parent.InnerJoin(p => p.ParentID == ア.ParentID)
				from a in db.Parent.InnerJoin(p => p.ParentID == Ａ.ParentID)
				from ß in db.Parent.InnerJoin(p => p.ParentID == a.ParentID)
				from ss in db.Parent.InnerJoin(p => p.ParentID == ß.ParentID)
				from ខ in db.Parent.InnerJoin(p => p.ParentID == ss.ParentID)
				from គ in db.Parent.InnerJoin(p => p.ParentID == ខ.ParentID)
				select new { First = あ.ParentID, Last = គ.ParentID });
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/5772")]
		public void TestAliasName_EqualForServerCollation_Columns([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(db.Parent
				.Select(p => new
				{
					あ = p.ParentID + 1,
					ア = p.ParentID + 2,
					Ａ = p.ParentID + 3,
					a  = p.ParentID + 4,
					ß  = p.ParentID + 5,
					ss = p.ParentID + 6,
					ខ  = p.ParentID + 7,
					គ  = p.ParentID + 8,
				})
				.AsSubQuery()
				.Where(x => x.あ > 0 && x.ア > 0 && x.Ａ > 0 && x.a > 0 && x.ß > 0 && x.ss > 0 && x.ខ > 0 && x.គ > 0));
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

		sealed class RewritingRemoteDataContext : RemoteDataContextBase
		{
			readonly DataOptions _backendOptions;
			readonly string      _configuration;
			readonly string      _identifierServiceType;

			// ConfigurationInfo is cached process-wide per configuration string, so each case uses its own
			// name; BackendLinqService ignores it.
			public RewritingRemoteDataContext(DataConnection backend, string configuration, string identifierServiceType)
				: base(new DataOptions()
					.UseConfiguration(configuration))
			{
				_backendOptions        = backend.Options;
				_configuration         = configuration;
				_identifierServiceType = identifierServiceType;
			}

			protected override string ContextIDPrefix => _configuration;

			protected override ILinqService GetClient()
			{
				return new RewritingClient(new BackendLinqService(_backendOptions), _identifierServiceType);
			}

			sealed class BackendLinqService : LinqService
			{
				readonly DataOptions _options;

				public BackendLinqService(DataOptions options)
				{
					_options = options;
				}

				public override DataConnection CreateDataContext(string? configuration) => new (_options);
			}

			sealed class RewritingClient : ILinqService, IDisposable
			{
				readonly ILinqService _inner;
				readonly string       _identifierServiceType;

				public RewritingClient(ILinqService inner, string identifierServiceType)
				{
					_inner                 = inner;
					_identifierServiceType = identifierServiceType;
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
