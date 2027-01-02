using System;
using System.Collections.Generic;
#if NETFRAMEWORK
using System.Data.Linq.SqlClient;
#else
using System.Data;
#endif

using System.Data.Odbc;
using System.Data.OleDb;
using System.Linq;
using System.Linq.Dynamic.Core;

using Shouldly;

using LinqToDB;
using LinqToDB.Common;
using LinqToDB.Mapping;
using LinqToDB.Internal.SqlQuery;

using NUnit.Framework;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class StringFunctionTests : TestBase
	{
		#region Non-Database tests

		[Test]
		public void Length()
		{
			using (Assert.EnterMultipleScope())
			{
				Assert.That(Sql.Length((string)null!), Is.Null);
				Assert.That(Sql.Length(string.Empty), Is.Zero);
				Assert.That(Sql.Length("test"), Is.EqualTo(4));
			}
		}

		[Test]
		public void Substring()
		{
			using (Assert.EnterMultipleScope())
			{
				Assert.That(Sql.Substring(null, 0, 0), Is.Null);
				Assert.That(Sql.Substring("test", null, 0), Is.Null);
				Assert.That(Sql.Substring("test", -1, 0), Is.Null);
				Assert.That(Sql.Substring("test", 5, 0), Is.Null);
				Assert.That(Sql.Substring("test", 0, null), Is.Null);
				Assert.That(Sql.Substring("test", 0, -1), Is.Null);

				Assert.That(Sql.Substring("test", 3, 0), Is.EqualTo(""));
				Assert.That(Sql.Substring("test", 3, 1), Is.EqualTo("s"));
				Assert.That(Sql.Substring("test", 3, 2), Is.EqualTo("st"));
				Assert.That(Sql.Substring("test", 3, 3), Is.EqualTo("st"));
			}
		}

		[Test]
		public void Like()
		{
#if !NETFRAMEWORK
			Assert.That(() => Sql.Like(null, null), Throws.TypeOf<ServerSideOnlyException>());
			Assert.That(() => Sql.Like(null, null, null), Throws.TypeOf<ServerSideOnlyException>());
#else
			Assert.Pass("We don't test server-side method here.");
#endif
		}

		[Test]
		public void CharIndex1()
		{
			using (Assert.EnterMultipleScope())
			{
				Assert.That(Sql.CharIndex("", null), Is.Null);
				Assert.That(Sql.CharIndex((string)null!, "test"), Is.Null);

				Assert.That(Sql.CharIndex("", "test"), Is.Zero);
				Assert.That(Sql.CharIndex("g", "test"), Is.Zero);
				Assert.That(Sql.CharIndex("st", "test"), Is.EqualTo(3));
			}
		}

		[Test]
		public void CharIndex2()
		{
			using (Assert.EnterMultipleScope())
			{
				Assert.That(Sql.CharIndex("", null, 0), Is.Null);
				Assert.That(Sql.CharIndex((string)null!, "test", 0), Is.Null);
				Assert.That(Sql.CharIndex("st", "test", null), Is.Null);

				Assert.That(Sql.CharIndex("", "test", 0), Is.Zero);
				Assert.That(Sql.CharIndex("g", "test", 0), Is.Zero);
				Assert.That(Sql.CharIndex("st", "test", -1), Is.EqualTo(3));
				Assert.That(Sql.CharIndex("st", "test", 2), Is.EqualTo(3));
				Assert.That(Sql.CharIndex("st", "test", 4), Is.Zero);
				Assert.That(Sql.CharIndex("st", "test", 5), Is.Zero);
			}
		}

		[Test]
		public void CharIndex3()
		{
			using (Assert.EnterMultipleScope())
			{
				Assert.That(Sql.CharIndex('t', null), Is.Null);
				Assert.That(Sql.CharIndex((char?)null!, "test"), Is.Null);

				Assert.That(Sql.CharIndex(Char.MinValue, "test"), Is.Zero);
				Assert.That(Sql.CharIndex('g', "test"), Is.Zero);
				Assert.That(Sql.CharIndex('s', "test"), Is.EqualTo(3));
			}
		}

		[Test]
		public void CharIndex4()
		{
			using (Assert.EnterMultipleScope())
			{
				Assert.That(Sql.CharIndex('t', null, 0), Is.Null);
				Assert.That(Sql.CharIndex((char?)null!, "test", 0), Is.Null);
				Assert.That(Sql.CharIndex('t', "test", null), Is.Null);

				Assert.That(Sql.CharIndex(Char.MinValue, "test", 0), Is.Zero);
				Assert.That(Sql.CharIndex('g', "test", 0), Is.Zero);
				Assert.That(Sql.CharIndex('s', "test", -1), Is.EqualTo(3));
				Assert.That(Sql.CharIndex('s', "test", 2), Is.EqualTo(3));
				Assert.That(Sql.CharIndex('s', "test", 4), Is.Zero);
				Assert.That(Sql.CharIndex('s', "test", 5), Is.Zero);
			}
		}

		[Test]
		public void Reverse()
		{
			using (Assert.EnterMultipleScope())
			{
				Assert.That(Sql.Reverse(null), Is.Null);
				Assert.That(Sql.Reverse(string.Empty), Is.EqualTo(string.Empty));
				Assert.That(Sql.Reverse("abcd"), Is.EqualTo("dcba"));
			}
		}

		[Test]
		public void Left()
		{
			using (Assert.EnterMultipleScope())
			{
				Assert.That(Sql.Left(null, 0), Is.Null);
				Assert.That(Sql.Left("test", null), Is.Null);
				Assert.That(Sql.Left("test", -1), Is.Null);
				Assert.That(Sql.Left("test", 0), Is.EqualTo(""));
				Assert.That(Sql.Left("test", 2), Is.EqualTo("te"));
				Assert.That(Sql.Left("test", 5), Is.EqualTo("test"));
			}
		}

		[Test]
		public void Right()
		{
			using (Assert.EnterMultipleScope())
			{
				Assert.That(Sql.Right(null, 0), Is.Null);
				Assert.That(Sql.Right("test", null), Is.Null);
				Assert.That(Sql.Right("test", -1), Is.Null);
				Assert.That(Sql.Right("test", 0), Is.EqualTo(""));
				Assert.That(Sql.Right("test", 2), Is.EqualTo("st"));
				Assert.That(Sql.Right("test", 5), Is.EqualTo("test"));
			}
		}

		[Test]
		public void Stuff1()
		{
			using (Assert.EnterMultipleScope())
			{
				// Disallowed null parameters
				Assert.That(Sql.Stuff((string)null!, 1, 1, "test"), Is.Null);
				Assert.That(Sql.Stuff("test", null, 1, "test"), Is.Null);
				Assert.That(Sql.Stuff("test", 1, null, "test"), Is.Null);
				Assert.That(Sql.Stuff("test", 1, 1, null), Is.Null);

				// Disallowed start
				Assert.That(Sql.Stuff("test", 0, 1, "test"), Is.Null);
				Assert.That(Sql.Stuff("test", 5, 1, "test"), Is.Null);

				// Disallowed length
				Assert.That(Sql.Stuff("test", 1, -1, "test"), Is.Null);

				// Correct start and length
				Assert.That(Sql.Stuff("1234", 1, 4, "5678"), Is.EqualTo("5678"));

				// Correct start
				Assert.That(Sql.Stuff("1234", 4, 0, "5678"), Is.EqualTo("12356784"));

				// Correct length
				Assert.That(Sql.Stuff("1234", 3, 5, "5678"), Is.EqualTo("125678"));
			}
		}

		[Test]
		public void Stuff2Fail()
		{
			var expression = Enumerable.Empty<string>();
			Assert.That(() => Sql.Stuff(expression, 1, 1, ""), Throws.TypeOf<ServerSideOnlyException>()); // ServerSideOnly
		}

		[Test]
		public void Space()
		{
			using (Assert.EnterMultipleScope())
			{
				Assert.That(Sql.Space(null), Is.Null);
				Assert.That(Sql.Space(-1), Is.Null);
				Assert.That(Sql.Space(0), Is.EqualTo(""));
				Assert.That(Sql.Space(1), Is.EqualTo(" "));
			}
		}

		[Test]
		public void PadLeft()
		{
			using (Assert.EnterMultipleScope())
			{
				Assert.That(Sql.PadLeft(null, 1, '.'), Is.Null);
				Assert.That(Sql.PadLeft("test", null, '.'), Is.Null);
				Assert.That(Sql.PadLeft("test", 1, null), Is.Null);

				Assert.That(Sql.PadLeft("test", -1, '.'), Is.Null);
				Assert.That(Sql.PadLeft("test", 0, '.'), Is.EqualTo(""));
				Assert.That(Sql.PadLeft("test", 3, '.'), Is.EqualTo("tes"));
				Assert.That(Sql.PadLeft("test", 4, '.'), Is.EqualTo("test"));
				Assert.That(Sql.PadLeft("test", 5, '.'), Is.EqualTo(".test"));
			}
		}

		[Test]
		public void PadRight()
		{
			using (Assert.EnterMultipleScope())
			{
				Assert.That(Sql.PadRight(null, 1, '.'), Is.Null);
				Assert.That(Sql.PadRight("test", null, '.'), Is.Null);
				Assert.That(Sql.PadRight("test", 1, null), Is.Null);

				Assert.That(Sql.PadRight("test", -1, '.'), Is.Null);
				Assert.That(Sql.PadRight("test", 0, '.'), Is.EqualTo(""));
				Assert.That(Sql.PadRight("test", 3, '.'), Is.EqualTo("tes"));
				Assert.That(Sql.PadRight("test", 4, '.'), Is.EqualTo("test"));
				Assert.That(Sql.PadRight("test", 5, '.'), Is.EqualTo("test."));
			}
		}

		[Test]
		public void Replace1()
		{
			using (Assert.EnterMultipleScope())
			{
				Assert.That(Sql.Replace(null, "e", "oa"), Is.Null);
				Assert.That(Sql.Replace("test", null, "oa"), Is.Null);
				Assert.That(Sql.Replace("test", "e", null), Is.Null);

				Assert.That(Sql.Replace("", "e", "oa"), Is.EqualTo(""));
				Assert.That(Sql.Replace("test", "", "oa"), Is.EqualTo("test"));
				Assert.That(Sql.Replace("test", "g", "oa"), Is.EqualTo("test"));
				Assert.That(Sql.Replace("test", "e", "oa"), Is.EqualTo("toast"));
			}
		}

		[Test]
		public void Replace2()
		{
			using (Assert.EnterMultipleScope())
			{
				Assert.That(Sql.Replace(null, 'e', 'o'), Is.Null);
				Assert.That(Sql.Replace("test", null, 'o'), Is.Null);
				Assert.That(Sql.Replace("test", 'e', null), Is.Null);

				Assert.That(Sql.Replace("", 'e', 'o'), Is.EqualTo(""));
				Assert.That(Sql.Replace("test", 'g', 'o'), Is.EqualTo("test"));
				Assert.That(Sql.Replace("test", 'e', 'o'), Is.EqualTo("tost"));
			}
		}

		#endregion

		[Test]
		public void Length([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.Length == "John".Length && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		class TestLengthModel
		{
			[PrimaryKey] public int    Id  { get; set; }
			[Column] public string Str { get; set; } = string.Empty;
		}

		[Test]
		public void LengthWhiteSpace([DataSources(TestProvName.AllSybase)] string context, [Values("abc ", " ", " abc ")] string stringValue)
		{
			var data = new[] { new TestLengthModel { Str = stringValue } };

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var result = table.Select(t =>
				new
				{
					Str = t.Str,
					Len = t.Str.Length,
				}).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result.Str, Is.EqualTo(stringValue));
				Assert.That(result.Len, Is.EqualTo(stringValue.Length));
			}
		}

		static string CorrectValue(string value)
		{
			return value.Trim();
		}

		[Test]
		public void LengthFromNonTranslatable([DataSources(TestProvName.AllSybase)] string context, [Values("abc ", " ", " abc ")] string stringValue)
		{
			var data = new[] { new TestLengthModel { Str = stringValue } };

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				let str = CorrectValue(t.Str)
				select new
				{
					OldStr = t.Str,
					Str = str,
					IsChanged = str.Length != t.Str.Length,
					Condition = str.Length < t.Str.Length ? "corrected-" + str : "original-" + t.Str
				};

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6227")]
		// SQL Server: Length rendered LEN(x + N'.') - 1 and the nvarchar marker truncated a VarChar over 4000; fixed; SQLite is the control
		public void LengthOfLongVarCharColumn([IncludeDataSources(true, TestProvName.AllSqlServer2022, TestProvName.AllSQLiteBase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new LongVarCharRow { Id = 1, Notes = new string('a', 6000) } });

			var length = table
				.Select(t => Sql.AsSql(t.Notes.Length))
				.Single();

			length.ShouldBe(6000);
		}

		[Test]
		public void ContainsConstant([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.Person.Count(p => p.FirstName.Contains("jOh") && p.ID == 1).ShouldBe(IsCaseSensitiveComparison(context) ? 0 : 1);
			db.Person.Count(p => !p.FirstName.Contains("jOh") && p.ID == 1).ShouldBe(IsCaseSensitiveComparison(context) ? 1 : 0);
		}

#if NET8_0_OR_GREATER
		[Test]
		public void ContainsConstantWithCase1([DataSources(ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			//db.Person.Count(p =>  p.FirstName.Contains("Joh", StringComparison.Ordinal) && p.ID == 1).ShouldBe(1);
			db.Person.Count(p => !p.FirstName.Contains("Joh", StringComparison.Ordinal) && p.ID == 1).ShouldBe(0);

			// db.Person.Count(p =>  p.FirstName.Contains("joh", StringComparison.Ordinal) && p.ID == 1).ShouldBe(0);
			// db.Person.Count(p => !p.FirstName.Contains("joh", StringComparison.Ordinal) && p.ID == 1).ShouldBe(1);
		}
#endif
		[Test]
		public void ContainsConstantWithCase2([DataSources(ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			db.Person.Count(p => p.FirstName.Contains("Joh") && p.ID == 1).ShouldBe(1);
			db.Person.Count(p => !p.FirstName.Contains("Joh") && p.ID == 1).ShouldBe(0);
		}

		[Test]
		public void ContainsConstant2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.Person.Count(p => p.FirstName.Contains("o%h") && p.ID == 1).ShouldBe(0);
			db.Person.Count(p => !p.FirstName.Contains("o%h") && p.ID == 1).ShouldBe(1);
		}

		[Test]
		public void ContainsConstant3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var arr = new[] { "oh", "oh'", "oh\\" };

			var q = from p in db.Person where  arr.Contains(p.FirstName) select p;
			Assert.That(q.Count(), Is.Zero);
		}

		[Test]
		public void ContainsConstant4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var s = "123[456";

			db.Person.Count(p => p.ID == 1 && s.Contains("[")).ShouldBe(1);
			db.Person.Count(p => p.ID == 1 && !s.Contains("[")).ShouldBe(0);
		}

		[Test]
		public void ContainsConstant5([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.Person.Count(p => p.ID == 1 && "123[456".Contains("[")).ShouldBe(1);
		}

		[Test]
		public void ContainsConstant41([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var s  = "123[456";
			var ps = "[";

			db.Person.Count(p => p.ID == 1 && s.Contains(ps)).ShouldBe(1);
		}

		[Test]
		public void ContainsValueAll([DataSources] string context,
			[Values("n", "-", "*", "?", "#", "%", "[", "]", "[]", "[[", "]]")] string toTest)
		{
			using var db = GetDataContext(context);
			db.InlineParameters = true;

			var s  = "123" + toTest + "456";

			db.Person.Count(p => p.ID == 1 && s.Contains(Sql.ToSql(toTest))).ShouldBe(1);
			db.Person.Count(p => p.ID == 1 && !s.Contains(Sql.ToSql(toTest))).ShouldBe(0);
		}

		[Test]
		public void ContainsParameterAll([DataSources] string context,
			[Values("n", "-", "*", "?", "#", "%", "[", "]", "[]", "[[", "]]")]string toTest)
		{
			using var db = GetDataContext(context);
			db.InlineParameters = false;

			var s  = "123" + toTest + "456";

			db.Person.Count(p => p.ID == 1 && s.Contains(toTest)).ShouldBe(1);
		}

		[Test]
		public void ContainsConstant51([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var ps = "[";

			db.Person.Count(p => p.ID == 1 && "123[456".Contains(ps)).ShouldBe(1);
		}

		[Test]
		public void ContainsParameter1([DataSources] string context)
		{
			var str = "oh";

			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.Contains(str) && p.ID == 1 select new { p, str };
			var r = q.ToList().First();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(r.p.ID, Is.EqualTo(1));
				Assert.That(r.str, Is.EqualTo(str));
			}
		}

		[Test]
		public void ContainsParameter2([DataSources] string context)
		{
			var str = "o%h";

			using var db = GetDataContext(context);
			var q = from p in db.Person where !p.FirstName.Contains(str) && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void ContainsParameter3()
		{
			var str = "o";

			using var db = new TestDataConnection();
			var q =
					from d in db.Doctor
					join p in db.Person.Where(p => p.FirstName.Contains(str))
					on d.PersonID equals p.ID
					select p;

			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void ContainsParameter4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Person
				select new
				{
					p,
					Field1 = p.FirstName.Contains("Jo")
				} into p
				where p.Field1
				orderby p.Field1
				select p,
				from p in db.Person
				select new
				{
					p,
					Field1 = p.FirstName.Contains("Jo")
				} into p
				where p.Field1
				orderby p.Field1
				select p);
		}

		[Test]
		public void ContainsNull([DataSources] string context)
		{
			using var db = GetDataContext(context);
			string? firstName = null;
			int?    id        = null;

			var _ =
				(
					from p in db.Person
					where
						(int?)p.ID == id &&
						(string.IsNullOrEmpty(firstName) || p.FirstName.Contains(firstName))
					select p
				).ToList();
		}

		[Test]
		public void StartsWithCacheCheck([DataSources] string context, [Values(StringComparison.OrdinalIgnoreCase, StringComparison.Ordinal, StringComparison.InvariantCultureIgnoreCase, StringComparison.InvariantCulture)] StringComparison comparison)
		{
			using var db = GetDataContext(context);
			var firstName = db.Person.Where(p => p.ID == 1).Select(p => p.FirstName).Single();
			var nameToCheck = firstName.Substring(0, 3);
			switch (comparison)
			{
				case StringComparison.OrdinalIgnoreCase:
				case StringComparison.InvariantCultureIgnoreCase:
				case StringComparison.CurrentCultureIgnoreCase:
					nameToCheck = nameToCheck.ToUpperInvariant();
					break;
			}

			db.Person.Count(p => p.FirstName.StartsWith(nameToCheck, comparison) && p.ID == 1).ShouldBe(1);
			db.Person.Count(p => !p.FirstName.StartsWith(nameToCheck, comparison) && p.ID == 1).ShouldBe(0);

			switch (comparison)
			{
				case StringComparison.Ordinal:
				case StringComparison.CurrentCulture:
				case StringComparison.InvariantCulture:
				{
					nameToCheck = firstName.Substring(0, 3);
					nameToCheck = nameToCheck.ToUpperInvariant();

					db.Person.Count(p => p.FirstName.StartsWith(nameToCheck, comparison) && p.ID == 1).ShouldBe(0);
					db.Person.Count(p => !p.FirstName.StartsWith(nameToCheck, comparison) && p.ID == 1).ShouldBe(1);

					break;
				}
			}
		}

		[Test]
		public void StartsWith1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.StartsWith("Jo") && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void StartsWith1IgnoreCase([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.Person.Count(p => p.FirstName.StartsWith("joH", StringComparison.OrdinalIgnoreCase) && p.ID == 1).ShouldBe(1);
			db.Person.Count(p => !p.FirstName.StartsWith("joH", StringComparison.OrdinalIgnoreCase) && p.ID == 1).ShouldBe(0);
		}

		[Test]
		public void StartsWith1Case([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.Person.Count(p => p.FirstName.StartsWith("Jo", StringComparison.Ordinal) && p.ID == 1).ShouldBe(1);
			db.Person.Count(p => p.FirstName.StartsWith("jo", StringComparison.Ordinal) && p.ID == 1).ShouldBe(0);

			db.Person.Count(p => !p.FirstName.StartsWith("Jo", StringComparison.Ordinal) && p.ID == 1).ShouldBe(0);
		}

		[Test]
		public void StartsWith2([DataSources(ProviderName.DB2, TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Person where "John123".StartsWith(p.FirstName) select p,
				from p in db.Person where "John123".StartsWith(p.FirstName) select p);
		}

		[Test]
		public void StartsWith3([DataSources(ProviderName.DB2, TestProvName.AllNativeAccess)] string context)
		{
			var str = "John123";

			using var db = GetDataContext(context);
			AreEqual(
				from p in Person where str.StartsWith(p.FirstName) select p,
				from p in db.Person where str.StartsWith(p.FirstName) select p);
		}

		[Test]
		public void StartsWith4([DataSources(ProviderName.DB2, TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p1 in Person
				from p2 in Person
				where p1.ID == p2.ID && p1.FirstName.StartsWith(p2.FirstName)
				select p1,
				from p1 in db.Person
				from p2 in db.Person
				where p1.ID == p2.ID &&
					Sql.Like(p1.FirstName, p2.FirstName.Replace("%", "~%"), '~')
				select p1);
		}

		[Test]
		public void StartsWith5([DataSources(ProviderName.DB2, TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p1 in Person
				from p2 in Person
				where p1.ID == p2.ID && p1.FirstName.Replace("J", "%").StartsWith(p2.FirstName.Replace("J", "%"))
				select p1,
				from p1 in db.Person
				from p2 in db.Person
				where p1.ID == p2.ID && p1.FirstName.Replace("J", "%").StartsWith(p2.FirstName.Replace("J", "%"))
				select p1);
		}

		[Test]
		public void EndsWithIgnoreCase([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.Person.Count(p => p.FirstName.EndsWith("JOHN") && p.ID == 1).ShouldBe(IsCaseSensitiveComparison(context) ? 0 : 1);
			db.Person.Count(p => !p.FirstName.EndsWith("JOHN") && p.ID == 1).ShouldBe(IsCaseSensitiveComparison(context) ? 1 : 0);
		}

		[Table]
		sealed class StringTypesTable
		{
			[PrimaryKey]                                                          public int    Id             { get; set; }
			[Column(Length = 50, CanBeNull = true, DataType = DataType.Char)]     public string CharColumn     { get; set; } = null!;
			[Column(Length = 50, CanBeNull = true, DataType = DataType.NChar)]    public string NCharColumn    { get; set; } = null!;
			[Column(Length = 50, CanBeNull = true, DataType = DataType.VarChar)]  public string VarCharColumn  { get; set; } = null!;
			[Column(Length = 50, CanBeNull = true, DataType = DataType.NVarChar)] public string NVarCharColumn { get; set; } = null!;
		}

		[Test]
		public void StartsWithDataType1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var str   = "some";
			var table = db.GetTable<StringTypesTable>();
			var sqlExpr = table.Where(t => t.VarCharColumn.StartsWith(str)).GetSelectQuery()
					.Find(e => e.ElementType == QueryElementType.SqlParameter);

			sqlExpr.ShouldNotBeNull();

			var param = (SqlParameter)sqlExpr!;

			param.Type.DataType.ShouldBe(DataType.VarChar);
		}

		[Test]
		public void StartsWithDataType2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var str   = "some";
			var table = db.GetTable<StringTypesTable>();
			var sqlExpr = table.Where(t => t.NVarCharColumn.StartsWith(str)).GetSelectQuery()
					.Find(e => e.ElementType == QueryElementType.SqlParameter);

			sqlExpr.ShouldNotBeNull();

			var param = (SqlParameter)sqlExpr!;

			param.Type.DataType.ShouldBe(DataType.NVarChar);
		}

		[Test]
		public void StartsWithDataType3([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			var str   = "some";
			var table = db.GetTable<StringTypesTable>();
			var sqlExpr = table.Where(t => str.StartsWith(t.NVarCharColumn)).GetSelectQuery()
					.Find(e => e.ElementType == QueryElementType.SqlParameter);

			sqlExpr.ShouldNotBeNull();

			var param = (SqlParameter)sqlExpr!;

			param.Type.DataType.ShouldBe(DataType.NVarChar);
		}

		[Test]
		public void LikeWithDataType1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var str   = "some";
			var table = db.GetTable<StringTypesTable>();
			var sqlExpr = table.Where(t => Sql.Like(t.VarCharColumn, str)).GetSelectQuery()
					.Find(e => e.ElementType == QueryElementType.SqlParameter);

			sqlExpr.ShouldNotBeNull();

			var param = (SqlParameter)sqlExpr!;

			param.Type.DataType.ShouldBe(DataType.VarChar);
		}

		[Test]
		public void LikeWithDataType2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var str   = "some";
			var table = db.GetTable<StringTypesTable>();
			var sqlExpr = table.Where(t => Sql.Like(t.NVarCharColumn, str)).GetSelectQuery()
					.Find(e => e.ElementType == QueryElementType.SqlParameter);

			sqlExpr.ShouldNotBeNull();

			var param = (SqlParameter)sqlExpr!;

			param.Type.DataType.ShouldBe(DataType.NVarChar);
		}

		[Test]
		public void LikeWithDataType3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var str   = "some";
			var table = db.GetTable<StringTypesTable>();
			var sqlExpr = table.Where(t => Sql.Like(str, t.NVarCharColumn)).GetSelectQuery()
					.Find(e => e.ElementType == QueryElementType.SqlParameter);

			sqlExpr.ShouldNotBeNull();

			var param = (SqlParameter)sqlExpr!;

			param.Type.DataType.ShouldBe(DataType.NVarChar);
		}

		[Test]
		public void StartWithByTypes([DataSources] string context)
		{
			var dataStr = "someString";
			var data = new StringTypesTable[]
			{
				new()
				{
					Id             = 1,
					CharColumn     = dataStr,
					NCharColumn    = dataStr,
					NVarCharColumn = dataStr,
					VarCharColumn  = dataStr,
				}
			};

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var str   = "some";

			var result = table.Where(t =>
					t.CharColumn.StartsWith(str)    &&
					t.NCharColumn.StartsWith(str)   &&
						t.VarCharColumn.StartsWith(str) &&
						t.NVarCharColumn.StartsWith(str)
					);

			result.ToList().Count.ShouldBe(1);
		}

		static readonly StringTypesTable[] UnicodeArgumentData =
		[
			new() { Id = 1, CharColumn = "A-100", NCharColumn = "A-100", VarCharColumn = "A-100", NVarCharColumn = "A-100Жук" },
			new() { Id = 2, CharColumn = "B?200", NCharColumn = "B?200", VarCharColumn = "B?200", NVarCharColumn = "B?200"    },
			new() { Id = 3, CharColumn = "B-200", NCharColumn = "B-200", VarCharColumn = "B-200", NVarCharColumn = "B-200"    },
		];

		// Informix: excluded for the Cyrillic seed values, as in StringConcatTests.TestStringConcatenation (the Informix.DB2
		// CI container's code page rejects them at insert time).
		[Test]
		[ThrowsCannotBeConverted(TestProvName.AllAccessJet)]
		public void ComputedArgumentBesideVarCharKeepsUnicode([DataSources(TestProvName.AllInformix)] string context)
		{
			var suffix = "Жук";
			var search = "Ж";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(UnicodeArgumentData);

			var query = table
				.Select(t => new
				{
					t.Id,
					Replaced = Sql.AsSql(t.VarCharColumn.Replace("A", suffix)),
					Function = Sql.AsSql(Sql.Replace(t.VarCharColumn, "A", suffix)),
					Searched = Sql.AsSql(t.VarCharColumn.Replace(search, "-")),
				});

			AssertQuery(query);
		}

		// Informix: excluded for the Cyrillic seed values.
		[Test]
		[ThrowsCannotBeConverted(TestProvName.AllAccessJet)]
		public void ComputedLiteralBesideVarCharKeepsUnicode([DataSources(TestProvName.AllInformix)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(UnicodeArgumentData);

			var query = table
				.Select(t => new
				{
					t.Id,
					Chars         = Sql.AsSql(t.VarCharColumn.Replace('A', 'Ж')),
					FunctionChars = Sql.AsSql(Sql.Replace(t.VarCharColumn, 'A', 'Ж')),
				});

			AssertQuery(query);
		}

		// Informix: excluded for the Cyrillic seed values.
		[Test]
		[ActiveIssue(Configuration = TestProvName.AllClickHouse + "," + TestProvName.AllDB2, ErrorMessage = "Assert.That(exceptExpected, Is.Zero)",
			Details = "no-issue: ClickHouse's LPAD and DB2's LPAD over a VARCHAR count bytes, so a two-byte padding character pads short")]
		[ActiveIssue(Configuration = TestProvName.AllYdb, ErrorTypeName = "Ydb.Sdk.Ado.YdbException", ErrorMessage = "Not 1 symbol in paddingSymbol",
			Details = "no-issue: YDB's String::LeftPad takes a one-byte padding symbol")]
		public void PaddingCharBesideVarCharKeepsUnicode([DataSources(TestProvName.AllInformix)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(UnicodeArgumentData);

			var query = table
				.Select(t => new
				{
					t.Id,
					Padded = Sql.AsSql(t.VarCharColumn.PadLeft(8, 'Ж')),
				});

			AssertQuery(query);
		}

		// Informix: excluded for the Cyrillic seed values.
		[Test]
		[ThrowsCannotBeConverted(TestProvName.AllAccessJet)]
		public void ComputedArgumentBesideCharKeepsUnicode([DataSources(TestProvName.AllInformix)] string context)
		{
			var suffix = "Жук";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(UnicodeArgumentData);

			var query = table
				.Select(t => new
				{
					t.Id,
					Replaced = Sql.AsSql(t.CharColumn.Replace("A", suffix).TrimEnd()),
					Chars    = Sql.AsSql(t.CharColumn.Replace('A', 'Ж').TrimEnd()),
				});

			AssertQuery(query);
		}

		// SQL Server: a Unicode argument cast to the VarChar(50) value lost its characters; PostgreSQL: a Text argument cast
		// to VarChar(50) was cut to 50 characters.
		[Test]
		public void ComputedArgumentBesideVarCharKeepsLength([IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllPostgreSQL)] string context)
		{
			var suffix = new string('Ж', 60);

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(UnicodeArgumentData);

			var query = table
				.Select(t => new
				{
					t.Id,
					Replaced = Sql.AsSql(t.VarCharColumn.Replace("A", suffix)),
				});

			AssertQuery(query);
		}

		[Test]
		public void ComputedArgumentInComparisonKeepsComparedColumnType([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			var dash = "-";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(UnicodeArgumentData);

			var query =
				from a in table
				from b in table
				where b.VarCharColumn == a.VarCharColumn.Replace("?", dash)
					&& b.VarCharColumn == a.VarCharColumn.PadLeft(5, '0')
				select new { A = a.Id, B = b.Id };

			AssertQuery(query);

			// An nvarchar value would turn the comparison into nvarchar and convert the compared column.
			var baselines = GetCurrentBaselines();

			baselines.ShouldContain("DECLARE @dash VarChar");
			baselines.ShouldContain("REPLICATE('0'");
		}

		// Informix: excluded for the Cyrillic seed values.
		[Test]
		[ThrowsCannotBeConverted(TestProvName.AllAccessJet)]
		public void ComputedArgumentBesideCharInComparisonIsNotPadded([DataSources(TestProvName.AllInformix)] string context)
		{
			var dash = "-";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(UnicodeArgumentData);

			var query =
				from a in table
				from b in table
				where b.VarCharColumn == a.CharColumn.Replace("?", dash).TrimEnd()
				select new { A = a.Id, B = b.Id };

			AssertQuery(query);

			// A cast to the Char column's type would pad the search value and the replacement to its length.
			if (context.IsAnyOf(TestProvName.AllSqlServer))
			{
				GetCurrentBaselines()
					.ShouldNotContain("AS Char(");
			}
		}

		static readonly StringTypesTable[] FixedLengthSearchData =
		[
			new() { Id = 1, CharColumn = "A-100", NCharColumn = "A-100", VarCharColumn = "-", NVarCharColumn = "A-100" },
			new() { Id = 2, CharColumn = "B?200", NCharColumn = "B?200", VarCharColumn = "?", NVarCharColumn = "B?200" },
		];

		[Test]
		[ThrowsCannotBeConverted(TestProvName.AllAccessJet)]
		[ActiveIssue(Configuration = TestProvName.AllYdb, ErrorTypeName = "Ydb.Sdk.Ado.YdbException",
			ErrorMessage = "Mismatch type argument #2, type diff: Utf8!=Optional<Utf8>",
			Details = "no-issue: YDB Unicode.ReplaceAll (the Replace UDF) requires a non-nullable search value; a nullable column passed as that argument is Optional<Utf8>. Needs nullable-argument coercion in the YDB Replace translation.")]
		[ActiveIssue(Configuration = TestProvName.AllClickHouse,
			ErrorMessage = "Illegal column FixedString(50) of first argument of function replaceAll",
			Details = "no-issue: ClickHouse replaceAll rejects a FixedString value when the search value is a column. Needs a String cast of a FixedString value in the ClickHouse Replace translation.")]
		public void ColumnArgumentBesideFixedLengthValueIsNotPadded([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(FixedLengthSearchData);

			var result = table
				.OrderBy(t => t.Id)
				.Select(t => new
				{
					NChar = Sql.AsSql(t.NCharColumn.Replace(t.VarCharColumn, "x").TrimEnd()),
					Char  = Sql.AsSql(t.CharColumn.Replace(t.VarCharColumn, "x").TrimEnd()),
				})
				.ToArray();

			result
				.Select(r => r.NChar)
				.ShouldBe(["Ax100", "Bx200"]);

			result
				.Select(r => r.Char)
				.ShouldBe(["Ax100", "Bx200"]);

			// A cast to the fixed-length value's type would pad the one-character search value to that length.
			if (context.IsAnyOf(TestProvName.AllSqlServer))
			{
				var baselines = GetCurrentBaselines();

				baselines.ShouldNotContain("AS NChar(");
				baselines.ShouldNotContain("AS Char(");
			}
		}

		// Access: the concatenation loops (#6193) and grows the expression past a gigabyte, enough to run the 32-bit test
		// host out of memory, so it is not run there rather than gated. Informix: excluded for the Cyrillic seed values.
		[Test]
		[ActiveIssue(6195, Configuration = TestProvName.AllDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "CLI0109E")]
		public void ComparedConcatBesideVarCharKeepsUnicode([DataSources(TestProvName.AllInformix, TestProvName.AllAccess)] string context)
		{
			var suffix = "Жук";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(UnicodeArgumentData);

			var query = table
				.Select(t => new
				{
					t.Id,
					Compared = Sql.AsSql((t.VarCharColumn + suffix).CompareTo(t.NVarCharColumn)),
					Trimmed  = Sql.AsSql((t.VarCharColumn + suffix).TrimEnd()),
				});

			AssertQuery(query);

			// A suffix sent as non-Unicode arrives as '???', so every row would then contain '?'.
			var unliked = table
				.Where(t => !Sql.Like(t.VarCharColumn + suffix, "%?%"))
				.Select(t => t.Id)
				.OrderBy(id => id)
				.ToArray();

			unliked.ShouldBe([1, 3]);
		}

		// SQL Server: the provider whose VarChar-typed pattern turns 'Ж' into '?', the case the cast must not lend to.
		[Test]
		public void ComparedCastBesideVarCharKeepsUnicode([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			var pattern = "%Ж%";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(UnicodeArgumentData);

			var liked = table
				.Where(t => Sql.Like(Sql.Convert(Sql.Types.NVarChar(50), t.VarCharColumn), pattern))
				.Select(t => t.Id)
				.ToArray();

			liked.ShouldBeEmpty();
		}

		[Table]
		sealed class LongVarCharRow
		{
			[PrimaryKey]                                                            public int    Id    { get; set; }
			[Column(DataType = DataType.VarChar, Length = 8000, CanBeNull = false)] public string Notes { get; set; } = default!;
		}

		// SQL Server: the nvarchar(4000) conversion that cuts a long varchar value is SQL Server's.
		[Test]
		public void ReplaceBesideLongVarCharKeepsLength([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			var replacement = "b";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new LongVarCharRow { Id = 1, Notes = new string('a', 6000) } });

			var result = table
				.Select(t => new
				{
					Literal   = Sql.AsSql(t.Notes.Replace("a", "Ж")),
					Parameter = Sql.AsSql(t.Notes.Replace("a", replacement)),
				})
				.Single();

			new[] { result.Literal.Length, result.Parameter.Length }
				.ShouldBe([6000, 6000]);
		}

		// SQL Server: as ReplaceBesideLongVarCharKeepsLength.
		[Test]
		public void PadLeftBesideLongVarCharKeepsLength([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new LongVarCharRow { Id = 1, Notes = new string('a', 6000) } });

			var result = table
				.Select(t => Sql.AsSql(t.Notes.PadLeft(7000, 'Ж')))
				.Single();

			result.Length
				.ShouldBe(7000);
		}

		[Table]
		sealed class ReplaceInConcatRow
		{
			[PrimaryKey]                                                            public int    Id     { get; set; }
			[Column(DataType = DataType.VarChar, Length = 50,   CanBeNull = false)] public string Short  { get; set; } = default!;
			[Column(DataType = DataType.VarChar, Length = 8000, CanBeNull = false)] public string Notes  { get; set; } = default!;
			[Column(DataType = DataType.VarChar, Length = 8000, CanBeNull = false)] public string Notes2 { get; set; } = default!;
		}

		// SQL Server: as ReplaceBesideLongVarCharKeepsLength.
		[Test]
		public void ReplaceWithUnicodeArgumentInConcatKeepsLongVarChar([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			var suffix = "x";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new ReplaceInConcatRow { Id = 1, Short = "abc", Notes = new string('n', 6000), Notes2 = new string('m', 6000) } });

			var result = table
				.Select(t => new
				{
					Parameter = Sql.AsSql(t.Short.Replace("a", suffix) + t.Notes),
					Literal   = Sql.AsSql(t.Short.Replace("a", "Ж") + t.Notes),
					Long      = Sql.AsSql(t.Notes.Replace("n", suffix) + t.Notes2),
					Trimmed   = Sql.AsSql(t.Short.Replace("a", suffix).TrimEnd() + t.Notes),
				})
				.Single();

			new[] { result.Parameter.Length, result.Literal.Length, result.Long.Length, result.Trimmed.Length }
				.ShouldBe([6003, 6003, 12000, 6003]);
		}

		[Table]
		sealed class SplitReplaceRow
		{
			[PrimaryKey]                                                            public int     Id     { get; set; }
			[Column(DataType = DataType.VarChar, Length = 3000, CanBeNull = false)] public string  Left   { get; set; } = default!;
			[Column(DataType = DataType.VarChar, Length = 3000, CanBeNull = false)] public string  Right  { get; set; } = default!;
			[Column(DataType = DataType.VarChar, Length = 3000, CanBeNull = true )] public string? NLeft  { get; set; }
			[Column(DataType = DataType.VarChar, Length = 3000, CanBeNull = true )] public string? NRight { get; set; }
		}

		static readonly SplitReplaceRow[] SplitReplaceData =
		[
			new()
			{
				Id     = 1,
				Left   = new string('b', 3000),
				Right  = new string('c', 3000),
				NLeft  = new string('b', 3000),
				NRight = new string('c', 3000),
			},
		];

		// SQL Server: a Unicode argument turns REPLACE over a VarChar value nvarchar(4000), so a concatenation of two of them
		// is cut at 4000 characters unless widened; SQLite runs as a control.
		[Test]
		public void ReplaceWithUnicodeArgumentOnBothSidesOfConcatKeepsLength([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSQLite)] string context)
		{
			var replacement = "e";
			var other       = "f";
			var suffix      = "x";
			var expected    = new string('e', 6000);

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(SplitReplaceData);

			var result = table
				.Select(t => new
				{
					Both     = Sql.AsSql(t.Left.Replace("b", replacement) + t.Right.Replace("c", replacement)),
					Nullable = Sql.AsSql(t.NLeft!.Replace("b", replacement) + t.NRight!.Replace("c", replacement)),
					Nested   = Sql.AsSql(t.Left.Replace("b", replacement).Replace("e", other) + t.Right.Replace("c", replacement).Replace("e", other)),
					Trimmed  = Sql.AsSql(t.Left.Replace("b", replacement).TrimEnd() + t.Right.Replace("c", replacement).TrimEnd()),
					Upper    = Sql.AsSql(t.Left.ToUpper().Replace("B", "Ж") + t.Right.ToUpper().Replace("C", "Ж")),
					Literal  = Sql.AsSql(t.Left.Replace("b", "Ж") + t.Right.Replace("c", "Ж")),
					Suffixed = Sql.AsSql(t.Left.Replace("b", replacement) + t.Right.Replace("c", replacement) + suffix),
				})
				.Single();

			var distinct = table
				.Select(t => new
				{
					L = t.Left.Replace("b", replacement),
					R = t.Right.Replace("c", replacement),
				})
				.Distinct()
				.Select(t => Sql.AsSql(t.L + t.R))
				.Single();

			var matched = table
				.Count(t => t.Left.Replace("b", replacement) + t.Right.Replace("c", replacement) == expected);

			new[] { result.Both.Length, result.Nullable!.Length, result.Nested.Length, result.Trimmed.Length, result.Upper.Length, result.Literal.Length, result.Suffixed.Length, distinct.Length, matched }
				.ShouldBe([6000, 6000, 6000, 6000, 6000, 6000, 6001, 6000, 1]);
		}

		[Table]
		sealed class DbTypeOnlyVarCharRow
		{
			[PrimaryKey]                                                                       public int    Id    { get; set; }
			[Column(DbType = "varchar(3000)", DataType = DataType.VarChar, CanBeNull = false)] public string Left  { get; set; } = default!;
			[Column(DbType = "varchar(3000)", DataType = DataType.VarChar, CanBeNull = false)] public string Right { get; set; } = default!;
		}

		// SQL Server: as ReplaceWithUnicodeArgumentOnBothSidesOfConcatKeepsLength, over columns mapped without a length.
		[Test]
		public void ReplaceWithUnicodeArgumentOverVarCharWithoutLengthInConcatKeepsLength([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSQLite)] string context)
		{
			var replacement = "e";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new DbTypeOnlyVarCharRow { Id = 1, Left = new string('b', 3000), Right = new string('c', 3000) } });

			var result = table
				.Select(t => new
				{
					Beside = Sql.AsSql(t.Left.Replace("b", replacement) + t.Right),
					Both   = Sql.AsSql(t.Left.Replace("b", replacement) + t.Right.Replace("c", replacement)),
				})
				.Single();

			new[] { result.Beside.Length, result.Both.Length }
				.ShouldBe([6000, 6000]);
		}

		[Table]
		sealed class ShortVarCharRow
		{
			[PrimaryKey]                                                            public int    Id  { get; set; }
			[Column(DataType = DataType.VarChar, Length = 4000, CanBeNull = false)] public string V4  { get; set; } = default!;
			[Column(DataType = DataType.VarChar, Length = 50,   CanBeNull = false)] public string V50 { get; set; } = default!;
		}

		// SQL Server: a non-MAX nvarchar result stops at 4000 characters, a varchar one at 8000; SQLite runs as a control.
		[Test]
		public void ReplaceLiteralGrowingPast4000BesideVarChar([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new ShortVarCharRow { Id = 1, V4 = new string('a', 4000), V50 = "abc" } });

			table
				.Select(t => Sql.AsSql(t.V4.Replace("a", "bb")))
				.Single()
				.Length
				.ShouldBe(8000);
		}

		// SQL Server: scoped as ReplaceLiteralGrowingPast4000BesideVarChar.
		[Test]
		[ActiveIssue(6236, Configuration = TestProvName.AllSqlServer, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}8000{1}but was")]
		public void ReplaceParameterGrowingPast4000BesideVarChar([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSQLite)] string context)
		{
			var replacement = "bb";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new ShortVarCharRow { Id = 1, V4 = new string('a', 4000), V50 = "abc" } });

			table
				.Select(t => Sql.AsSql(t.V4.Replace("a", replacement)))
				.Single()
				.Length
				.ShouldBe(8000);
		}

		[Table]
		sealed class NestedReplaceRow
		{
			[Column(DataType = DataType.VarChar, Length = 50, CanBeNull = false)] public string Value   { get; set; } = default!;
			[Column(DataType = DataType.VarChar, Length = 50, CanBeNull = false)] public string OldText { get; set; } = default!;
			[Column(DataType = DataType.VarChar, Length = 50, CanBeNull = false)] public string NewText { get; set; } = default!;
		}

		static LinqToDB.Data.DataConnection OfflineSqlServer()
		{
			return new LinqToDB.Data.DataConnection(new DataOptions()
				.UseSqlServer("Server=offline", LinqToDB.DataProvider.SqlServer.SqlServerVersion.v2022, LinqToDB.DataProvider.SqlServer.SqlServerProvider.MicrosoftDataSqlClient));
		}

		static string NestedReplaceSql(LinqToDB.Data.DataConnection db, int depth)
		{
			var row     = System.Linq.Expressions.Expression.Parameter(typeof(NestedReplaceRow), "r");
			var replace = typeof(string).GetMethod(nameof(string.Replace), [typeof(string), typeof(string)])!;

			System.Linq.Expressions.Expression body = System.Linq.Expressions.Expression.Property(row, nameof(NestedReplaceRow.Value));

			for (var i = 0; i < depth; i++)
			{
				body = System.Linq.Expressions.Expression.Call(
					body,
					replace,
					System.Linq.Expressions.Expression.Property(row, nameof(NestedReplaceRow.OldText)),
					System.Linq.Expressions.Expression.Property(row, nameof(NestedReplaceRow.NewText)));
			}

			var selector = System.Linq.Expressions.Expression.Lambda<Func<NestedReplaceRow, string>>(body, row);

			return db.GetTable<NestedReplaceRow>()
				.Select(selector)
				.ToSqlQuery()
				.Sql;
		}

		// SQL Server only: the REPLACE operand measure is SQL Server's convert visitor. Varchar arguments throughout, so no
		// level turns Unicode and stops the measure early. Built offline: rendering the SQL is the whole test.
		[Test, SkipCI, Performance]
		public void NestedReplaceOverVarCharDoesNotDoublePerLevel([Values(3, 24, 40)] int depth)
		{
			using var db = OfflineSqlServer();

			// the first query of the process pays for provider and mapping setup, which is not what is timed
			NestedReplaceSql(db, 1);

			var stopwatch = System.Diagnostics.Stopwatch.StartNew();

			NestedReplaceSql(db, depth);

			stopwatch.Stop();

			stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
		}

		[Test]
		public void NestedReplaceOverVarCharKeepsItsSql()
		{
			using var db = OfflineSqlServer();

			NestedReplaceSql(db, 3)
				.ShouldContain("Replace(Replace(Replace([r].[Value], [r].[OldText], [r].[NewText]), [r].[OldText], [r].[NewText]), [r].[OldText], [r].[NewText])");
		}

		// SQL Server: scoped as ReplaceLiteralGrowingPast4000BesideVarChar.
		[Test]
		public void PadLeftPast4000BesideVarChar([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new ShortVarCharRow { Id = 1, V4 = "", V50 = "abc" } });

			table
				.Select(t => Sql.AsSql(t.V50.PadLeft(6000, 'b')))
				.Single()
				.Length
				.ShouldBe(6000);
		}

		[ActiveIssue(6238, Configuration = TestProvName.AllSqlServer2022, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[6000, 6000]{1}but was",
			Details = "REPLICATE over N'b' returns non-MAX nvarchar, cutting PadRight / Sql.PadLeft at 4000; measured on SQL Server 2022")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6238")]
		// SQL Server: REPLICATE over N'b' returns a non-MAX nvarchar, cutting PadRight and Sql.PadLeft at 4000; SQLite is the control
		public void PadRightAndSqlPadLeftPast4000BesideVarChar([IncludeDataSources(true, TestProvName.AllSqlServer2022, TestProvName.AllSQLiteBase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new ShortVarCharRow { Id = 1, V4 = "", V50 = "abc" } });

			var result = table
				.Select(t => new
				{
					PadRight = Sql.AsSql(t.V50.PadRight(6000, 'b')),
					PadLeft  = Sql.AsSql(Sql.PadLeft(t.V50, 6000, 'b')),
				})
				.Single();

			new[] { result.PadRight.Length, result.PadLeft!.Length }
				.ShouldBe([6000, 6000]);
		}

		sealed class PrefixConverter() : ValueConverter<string?, string?>(v => v == null ? null : "x:" + v, v => v == null ? null : v.Substring(2), true);

		[Table]
		sealed class PrefixedCodeTable
		{
			[PrimaryKey]                                                                                                 public int     Id   { get; set; }
			[Column(DataType = DataType.VarChar, Length = 20), ValueConverter(ConverterType = typeof(PrefixConverter))] public string? Code { get; set; }
		}

		[Test]
		public void ComparedCastOfConvertedColumnKeepsConverter([DataSources] string context)
		{
			var bound = "A";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new PrefixedCodeTable { Id = 1, Code = "A" } });

			// DB2 casts to a blank-padded CHAR(40), which only a trailing % matches.
			table
				.Count(t => Sql.Like(Sql.Convert(Sql.Types.NVarChar(40), t.Code), "A%"))
				.ShouldBe(1);

			table
				.Count(t => Sql.Convert(Sql.Types.NVarChar(40), t.Code)!.CompareTo(bound) == 0)
				.ShouldBe(1);
		}

		[Table]
		sealed class ShortTextRow
		{
			[PrimaryKey]                                                                      public int    Id   { get; set; }
			[Column(Length = 20), ValueConverter(ConverterType = typeof(ShortTextConverter))] public string Text { get; set; } = default!;
		}

		// Direct connection only: the issue reports the constant condition in the SQL of a direct connection.
		[ActiveIssue(6833,
			Configurations = [ProviderName.Firebird25, TestProvName.AllOracle, TestProvName.AllSapHana, TestProvName.AllSqlCe, TestProvName.AllSqlServer, TestProvName.AllSybase],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should not contain (case insensitive comparison){0}\"1 = 0\"",
			Details = "The UPDATE keeps a constant 1 = 0 condition; the assertions after it were not reached. Measured on Firebird 2.5, Oracle 11-23 Managed, SAP HANA native client, SqlCe, SQL Server 2017, 2022 and 2025 (MS client) and Sybase Managed; other versions and clients of these databases were not measured")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6833")]
		public void ConstantConditionFoldedFromParametersIsRemoved([DataSources(false)] string context)
		{
			var text = "John Smith";
			var len  = 2;

			using var db    = GetDataConnection(context);
			using var table = db.CreateLocalTable(new[] { new ShortTextRow { Id = 1, Text = "x" } });

			table
				.Where(r => r.Id == 1)
				.Set(r => r.Text, r => text.Substring(0, len))
				.Update();

			var sql = db.LastQuery!;

			sql.ShouldNotContain("1 = 0");
			sql.ShouldNotContain("1 = 1");

			table
				.Select(r => r.Text)
				.Single()
				.ShouldBe("Jo");
		}

		[Table]
		sealed class PrefixedCodeWithTitleTable
		{
			[PrimaryKey]                                                                                                public int     Id    { get; set; }
			[Column(DataType = DataType.VarChar, Length = 20), ValueConverter(ConverterType = typeof(PrefixConverter))] public string? Code  { get; set; }
			[Column(DataType = DataType.NVarChar, Length = 20)]                                                         public string? Title { get; set; }
		}

		// The typing lookup skips the non-Unicode Code and names Title, but the concatenation is read through Code's
		// converter, so the compared value must go through it too.
		[Test]
		public void ComparedConcatOfConvertedAndUnicodeColumnKeepsConverter([DataSources] string context)
		{
			var bound = "AT";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new PrefixedCodeWithTitleTable { Id = 1, Code = "A", Title = "T" } });

			table
				.Count(t => Sql.Like(t.Code + t.Title, "AT"))
				.ShouldBe(1);

			table
				.Count(t => (t.Code + t.Title).CompareTo(bound) == 0)
				.ShouldBe(1);

			table
				.Count(t => t.Code + t.Title == bound)
				.ShouldBe(1);
		}

		[Table]
		sealed class PlainAndConvertedUnicodeTable
		{
			[PrimaryKey]                                                                public int    Id    { get; set; }
			[Column(DataType = DataType.VarChar, Length = 20, CanBeNull = false)]       public string Plain { get; set; } = default!;
			[Column(DataType = DataType.NVarChar, Length = 20, CanBeNull = false)]
			[ValueConverter(ConverterType = typeof(PrefixConverter))]                   public string Conv  { get; set; } = default!;
		}

		// The typing lookup names the converted Conv, but the concatenation is read through the plain Plain, so the
		// compared value must not go through Conv's converter.
		[Test]
		public void LikeAndCompareToOverConcatWithConvertedColumn([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[]
			{
				new PlainAndConvertedUnicodeTable { Id = 1, Plain = "A-", Conv = "n1" },
				new PlainAndConvertedUnicodeTable { Id = 2, Plain = "zz", Conv = "yy" },
			});

			var read = table
				.OrderBy(r => r.Id)
				.Select(r => r.Plain + r.Conv)
				.First();

			table
				.Count(r => Sql.Like(r.Plain + r.Conv, read))
				.ShouldBe(1);

			table
				.Count(r => (r.Plain + r.Conv).CompareTo(read) == 0)
				.ShouldBe(1);
		}

		[Test]
		public void ComputedArgumentBesideNVarCharKeepsColumnType([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			var suffix = "Жук";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(UnicodeArgumentData);

			var query = table
				.Select(t => new
				{
					t.Id,
					Replaced = Sql.AsSql(t.NVarCharColumn.Replace("A", suffix)),
				});

			AssertQuery(query);

			GetCurrentBaselines()
				.ShouldContain("DECLARE @suffix NVarChar(50)");
		}

		[Test]
		public void ComputedArgumentBesideNCharKeepsColumnType([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			var suffix = "Жук";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(UnicodeArgumentData);

			var query = table
				.Select(t => new
				{
					t.Id,
					Replaced = Sql.AsSql(t.NCharColumn.Replace("A", suffix).TrimEnd()),
				});

			AssertQuery(query);

			GetCurrentBaselines()
				.ShouldContain("DECLARE @suffix NChar(");
		}

		[Test]
		public void ComparedArgumentBesideVarCharKeepsColumnType([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			var bound = "A";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(UnicodeArgumentData);

			var query = table
				.Where(t => t.VarCharColumn.CompareTo(bound) > 0)
				.Select(t => t.Id);

			AssertQuery(query, EqualityComparer<int>.Default);

			GetCurrentBaselines()
				.ShouldContain("DECLARE @bound VarChar");
		}

		[Test]
		public void EndsWithWithCase([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.Patient.Count(p => p.Diagnosis.EndsWith("Persecution", StringComparison.Ordinal) && p.PersonID == 2).ShouldBe(1);
			db.Patient.Count(p => !p.Diagnosis.EndsWith("Persecution", StringComparison.Ordinal) && p.PersonID == 2).ShouldBe(0);

			db.Patient.Count(p => p.Diagnosis.EndsWith("persecution", StringComparison.Ordinal) && p.PersonID == 2).ShouldBe(0);
			db.Patient.Count(p => !p.Diagnosis.EndsWith("persecution", StringComparison.Ordinal) && p.PersonID == 2).ShouldBe(1);
		}

#if NETFRAMEWORK
		[Test]
		public void Like11([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where SqlMethods.Like(p.FirstName, "%hn%") && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void Like12([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where !SqlMethods.Like(p.FirstName, @"%h~%n%", '~') && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}
#endif

		[Test]
		public void Like21([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where Sql.Like(p.FirstName, "%hn%") && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void Like22([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where !Sql.Like(p.FirstName, @"%h~%n%", '~') && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void Like23([DataSources] string context)
		{
			var pattern = @"%h~%n%";
			using var db = GetDataContext(context);
			var q = from p in db.Person where !Sql.Like(p.FirstName, pattern, '~') && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void IndexOf11([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.IndexOf("oh") == 1 && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void IndexOf12([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.IndexOf("") == 0 && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void IndexOf2([DataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.LastName.IndexOf("e", 2) == 4 && p.ID == 2 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(2));
		}

		[Table]
		sealed class TextValueRow
		{
			[PrimaryKey] public int     Id    { get; set; }
			[Column]     public string? Value { get; set; }
		}

		[ActiveIssue(6403, Configurations = [TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSybase], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[-1, -1, -1]{1}but was",
			Details = "IndexOf(value, startIndex) adds the start offset to a miss and reports 0 instead of -1; measured on PostgreSQL 18, DuckDB and Sybase.Managed")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6403")]
		// PostgreSQL, DuckDB, Sybase: IndexOf(value, start) adds the start offset to a miss; SQL Server 2022 is the control, SQLite lacks the 3-argument CharIndex
		public void IndexOfWithStartIndexNotFound([IncludeDataSources(true, TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSybase, TestProvName.AllSqlServer2022)] string context)
		{
			var start = 1;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[]
			{
				new TextValueRow { Id = 1, Value = "abcabc" },
				new TextValueRow { Id = 2, Value = "xyz" },
				new TextValueRow { Id = 3, Value = "abcd" },
			});

			var result = table
				.OrderBy(t => t.Id)
				.Select(t => new
				{
					Missing   = Sql.AsSql(t.Value!.IndexOf("q", 1)),
					LastChar  = Sql.AsSql(t.Value!.IndexOf("d", 0)),
					CharIndex = Sql.AsSql(Sql.CharIndex("q", t.Value, 2)),
				})
				.ToArray();

			var found = table
				.Count(t => t.Value!.IndexOf("q", start) >= 0);

			using (Assert.EnterMultipleScope())
			{
				result
					.Select(r => r.Missing)
					.ShouldBe([-1, -1, -1]);
				result
					.Select(r => r.LastChar)
					.ShouldBe([-1, -1, 3]);
				result
					.Select(r => r.CharIndex)
					.ShouldBe([0, 0, 0]);
				found.ShouldBe(0);
			}
		}

		[ActiveIssue(6412, Configurations = [TestProvName.AllSQLite, TestProvName.AllDuckDB], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[0, 0, null]{1}but was",
			Details = "INSTR(s, '') / Position('' in s) return 1 for an empty substring where the client returns 0; measured on SQLite MS/Classic and DuckDB")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6412")]
		// SQLite and DuckDB: INSTR(s, '') and Position('' in s) return 1 for an empty substring, the client returns 0; SQL Server 2022 is the control
		public void CharIndexEmptySubstring([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB, TestProvName.AllSqlServer2022)] string context)
		{
			var value = "";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[]
			{
				new TextValueRow { Id = 1, Value = "test" },
				new TextValueRow { Id = 2, Value = "abc" },
				new TextValueRow { Id = 3, Value = null },
			});

			var positions = table
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql(Sql.CharIndex(value, t.Value)))
				.ToArray();

			var matching = table
				.Count(t => Sql.CharIndex(value, t.Value) > 0);

			using (Assert.EnterMultipleScope())
			{
				positions.ShouldBe([0, 0, null]);
				matching.ShouldBe(0);
			}
		}

		// Seven families answer an empty result set; SQLite has no CharIndex function at all and refuses outright.
		// Oracle keeps no declaration - it has no CI leg, so nothing was harvested for it.
		[ActiveIssue(ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Sequence contains no elements",
			Configurations =
			[
				TestProvName.AllClickHouse,
				TestProvName.AllInformix,
				TestProvName.AllMySql,
				TestProvName.AllPostgreSQL,
				TestProvName.AllSqlServer,
				TestProvName.AllSybase,
				TestProvName.AllDuckDB,
			],
			Details = "no-issue: Sql.CharIndex(string, string, int) have incorrect SQL logic for all providers (except HANA)")]
		[ActiveIssue(Configuration = TestProvName.AllSQLite, ErrorMessage = "no such function: CharIndex",
			Details = "no-issue: as above; SQLite has no such function, so it refuses instead of answering nothing. Message-only because the two SQLite drivers put the detail on different lines.")]
		[ActiveIssue(Configurations = [TestProvName.AllOracle, TestProvName.AllAccessLibRed], ErrorTypeName = "System.InvalidOperationException",
			ErrorMessage = "Sequence contains no elements",
			Details = "no-issue: as above - Oracle and LibRed answer nothing rather than refusing, so the assertion runs out of rows. One wording over both transports, the failure being ours and not the driver's.")]
		[Test]
		public void IndexOf3([DataSources(
			ProviderName.DB2, TestProvName.AllFirebird,
			ProviderName.SqlCe, TestProvName.AllNativeAccess)]
			string context)
		{
			var s  = "e";
			var n1 = 2;
			var n2 = 5;

			using var db = GetDataContext(context);
			var q = from p in db.Person where p.LastName.IndexOf(s, n1, n2) == 4 && p.ID == 2 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(2));
		}

		[Test]
		public void LastIndexOf1([DataSources(
			ProviderName.DB2,
			ProviderName.SqlCe, TestProvName.AllNativeAccess, TestProvName.AllSapHana, TestProvName.AllSQLite)]
			string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.LastName.LastIndexOf("p") == 2 && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[ActiveIssue(6426, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}0{1}but was",
			Details = "LastIndexOf(value, startIndex) searches forward from startIndex and returns 8; measured on CI: Access LibRed, DuckDB, Firebird, Informix, MariaDB, MySql, Oracle, PostgreSQL, SQL Server, Sybase, YDB")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6426")]
		public void LastIndexOf2([DataSources(
			// no Reverse function (same exclusions as the Reverse test)
			ProviderName.DB2,
			ProviderName.SqlCe, TestProvName.AllNativeAccess, TestProvName.AllSapHana, TestProvName.AllSQLite)]
			string context)
		{
			using var db = GetDataContext(context);

			// "123John012345".LastIndexOf("123", 5) searches backwards from index 5 and finds the prefix at 0.
			var query =
				from p in db.Person
				where p.ID == 1
				select Sql.AsSql(("123" + p.FirstName + "012345").LastIndexOf("123", 5));

			query
				.Single()
				.ShouldBe(0);
		}

		[ActiveIssue(6426, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}0{1}but was",
			Details = "LastIndexOf(value, startIndex, count) searches the count characters after startIndex and returns 8; measured on CI: Access LibRed, Firebird, Informix, MariaDB, Oracle, PostgreSQL, SQL Server, Sybase")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6426")]
		public void LastIndexOf3([DataSources(
			// no Reverse function (same exclusions as the Reverse test)
			ProviderName.DB2,
			ProviderName.SqlCe, TestProvName.AllNativeAccess, TestProvName.AllSapHana, TestProvName.AllSQLite)]
			string context)
		{
			using var db = GetDataContext(context);

			// "123John0123451234".LastIndexOf("123", 5, 6) searches indexes 5..0 and finds the prefix at 0.
			var query =
				from p in db.Person
				where p.ID == 1
				select Sql.AsSql(("123" + p.FirstName + "0123451234").LastIndexOf("123", 5, 6));

			query
				.Single()
				.ShouldBe(0);
		}

		[Test]
		public void CharIndex1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where Sql.CharIndex("oh", p.FirstName) == 2 && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void CharIndex2([DataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where Sql.CharIndex("p", p.LastName, 2) == 3 && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void Left([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where Sql.Left(p.FirstName, 2) == "Jo" && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void Right([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where Sql.Right(p.FirstName, 3) == "ohn" && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void RightInSelect([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.ID == 1 select Sql.Right(p.FirstName, 3);
			Assert.That(q.ToList().First(), Is.EqualTo("ohn"));
		}

		sealed class RightValues
		{
			[PrimaryKey          ] public int     Id { get; set; }
			[Column(Length = 10) ] public string? S  { get; set; }
			[Column              ] public int?    N  { get; set; }
		}

		// In-range lengths and nulls, where every provider must answer as the client does. Trailing blanks catch a length
		// taken with a function that ignores them. Left out: the zero length on Oracle, Sybase and Informix, which answer NULL;
		// both null rows on Jet and ACE, which fail on them; the null length on LibRed, which refuses it.
		[Test]
		public void RightInRange([DataSources] string context)
		{
			var data = new List<RightValues>
			{
				new() { Id = 2, S = "John", N = 3 },
				new() { Id = 3, S = "John", N = 4 },
				new() { Id = 4, S = "ab  ", N = 2 },
			};

			if (!context.IsAnyOf(TestProvName.AllOracle, TestProvName.AllSybase, TestProvName.AllInformix))
				data.Add(new() { Id = 1, S = "John", N = 0 });

			if (!context.IsAnyOf(TestProvName.AllNativeAccess))
				data.Add(new() { Id = 5, S = null,   N = 2    });

			if (!context.IsAnyOf(TestProvName.AllAccess))
				data.Add(new() { Id = 6, S = "John", N = null });

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var projection = t
				.OrderBy(r => r.Id)
				.Select(r => new { r.Id, Right = Sql.Right(r.S, r.N) });

			AssertQuery(projection);

			var predicate = t
				.Where(r => Sql.Right(r.S, r.N) == "ohn");

			AssertQuery(predicate);
		}

		// The providers without a plain RIGHT, and Informix. A negative substr start counts from the right on Oracle, SQLite and
		// Informix, which returned a part of the string. Every other provider keeps its engine's own answer.
		[Test]
		public void RightLongerThanString([IncludeDataSources(true,
			TestProvName.AllOracle, TestProvName.AllSQLite, TestProvName.AllInformix, TestProvName.AllPostgreSQL, ProviderName.SqlCe, TestProvName.AllYdb)]
			string context)
		{
			var data = new[]
			{
				new RightValues { Id = 1, S = "John", N = 5 },
				new RightValues { Id = 2, S = "John", N = 6 },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var query = t
				.OrderBy(r => r.Id)
				.Select(r => new { r.Id, Right = Sql.Right(r.S, r.N) });

			AssertQuery(query);
		}

		static string AppendMark(string? s) => s + "!";
		static int    PlusOne(int n)        => n + 1;

		// An argument the server cannot evaluate leaves a projected Sql.Right to the client.
		[Test]
		public void RightUntranslatableArgumentIsClientSide([DataSources] string context)
		{
			using var db = GetDataContext(context);

			db.Person
				.Where(p => p.ID == 1)
				.Select(p => Sql.Right(AppendMark(p.FirstName), 2))
				.ToList()
				.ShouldBe(["n!"]);

			db.Person
				.Where(p => p.ID == 1)
				.Select(p => Sql.Right(p.FirstName, PlusOne(p.ID)))
				.ToList()
				.ShouldBe(["hn"]);

			// the client runs Sql.Right's own body: a zero length is empty, a length beyond the string is the whole string
			var zero = db.Person
				.Where(p => p.ID == 1)
				.Select(p => Sql.Right(AppendMark(p.FirstName), 0))
				.Single();

			var beyond = db.Person
				.Where(p => p.ID == 1)
				.Select(p => Sql.Right(AppendMark(p.FirstName), 9))
				.Single();

			zero.ShouldBe("");
			beyond.ShouldBe("John!");
		}

		sealed class ShortTextConverter() : ValueConverter<string, string>(v => v.Length > 5 ? v.Substring(0, 5) : v, v => v, false);

		sealed class RightTarget
		{
			[PrimaryKey                                                                     ] public int     Id   { get; set; }
			[Column(Length = 20), ValueConverter(ConverterType = typeof(ShortTextConverter))] public string? Text { get; set; }
		}

		// The converter of the column beside the call must not change the string that is cut.
		[Test]
		public void RightComparedWithConverterColumn([DataSources] string context)
		{
			var data = new[]
			{
				new RightTarget { Id = 1, Text = "th" },
				new RightTarget { Id = 2, Text = "n"  },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var text  = "John Smith";
			var query = t.Where(r => r.Text == Sql.Right(text, 2));

			AssertQuery(query);
		}

		[Test]
		[ActiveIssue(6833, Configurations = [TestProvName.AllSqlServer, ProviderName.SqlCe, TestProvName.AllOracle, TestProvName.AllSapHana, TestProvName.AllSybase, TestProvName.AllFirebirdLess3], BaselinesMismatch = true)]
		public void RightAssignedToConverterColumn([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable([new RightTarget { Id = 1, Text = "old" }]);

			var text = "John Smith";

			t
				.Where(r => r.Id == 1)
				.Set(r => r.Text, r => Sql.Right(text, 2))
				.Update();

			t
				.Value(r => r.Id, 2)
				.Value(r => r.Text, () => Sql.Right(text, 3))
				.Insert();

			t
				.OrderBy(r => r.Id)
				.Select(r => r.Text)
				.ToList()
				.ShouldBe(["th", "ith"]);
		}

		sealed class RightVarChar
		{
			[PrimaryKey                                      ] public int     Id   { get; set; }
			[Column(DataType = DataType.VarChar, Length = 10)] public string? Text { get; set; }
		}

		// SQL Server only: a VarChar literal there loses the characters outside the database's code page.
		[Test]
		public void RightKeepsUnicodeLiteralBesideVarChar([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			var data = new[]
			{
				new RightVarChar { Id = 1, Text = "one" },
				new RightVarChar { Id = 2, Text = "two" },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var query = t
				.OrderBy(r => r.Id)
				.Select(r => new { r.Id, Right = Sql.Right(r.Id == 1 ? "жщ" : r.Text, 1) });

			AssertQuery(query);
		}

		// Sql.Stuff reaches Sql.Right through AltStuff, and Sql.Substring on SQLite and Oracle; with constant arguments and the
		// option on, the result is the client's either way.
		[Test]
		public void InsertConstantArgumentsWithPreferClientCalculation([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.UsePreferClientCalculation(true));

			db.Person
				.Where(p => p.ID == 1)
				.Select(p => "John".Insert(1, "x"))
				.ToList()
				.ShouldBe(["Jxohn"]);
		}

		// A captured length is a parameter, which the substring emulations reference more than once; the second run takes
		// the cached query with a new value.
		[Test]
		public void RightCapturedLength([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var id     = 1;
			var length = 3;

			var query = db.Person
				.Where(p => p.ID == id)
				.Select(p => Sql.Right(p.FirstName, length));

			query
				.ToList()
				.ShouldBe(["ohn"]);

			length = 2;

			query
				.ToList()
				.ShouldBe(["hn"]);
		}

		// Sql.Right prefers the server: with constant arguments it still becomes SQL rather than a client call, also when
		// the context prefers client calculation.
		[Test]
		public void RightConstantArgumentIsServerSide([DataSources] string context, [Values] bool preferClient)
		{
			using var db = GetDataContext(context, o => o.UsePreferClientCalculation(preferClient));

			var query = db.Person
				.Where(p => p.ID == 1)
				.Select(p => Sql.Right("John", 3));

			query
				.ToList()
				.ShouldBe(["ohn"]);

			var sql = query
				.ToSqlQuery()
				.Sql;

			(sql.Contains("right", StringComparison.OrdinalIgnoreCase) || sql.Contains("substr", StringComparison.OrdinalIgnoreCase))
				.ShouldBeTrue(sql);
		}

		[Test]
		public void Substring1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.Substring(1) == "ohn" && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void Substring2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.Substring(1, 2) == "oh" && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		// Firebird: the issue reports the error for a variable start in a filter; SQLite is the control.
		[ActiveIssue(6818, Configuration = TestProvName.AllFirebird, ErrorMessage = "expression evaluation not supported",
			Details = "The filter with a variable start fails on the server, after both control queries passed. Measured on Firebird 2.5, 3 and 5; Firebird 4 was not measured")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6818")]
		public void SubstringWithVariableStartInFilter([IncludeDataSources(true, TestProvName.AllFirebird, TestProvName.AllSQLiteBase)] string context)
		{
			var start  = 1;
			var length = 1;

			using var db = GetDataContext(context);

			AssertQuery(db.Person.Where(p => p.FirstName.Substring(1, length) == "o"));

			AssertQuery(
				db.Person
					.Select(p => new
					{
						p.ID,
						Value = Sql.AsSql(p.FirstName.Substring(start, length)),
					}));

			AssertQuery(db.Person.Where(p => p.FirstName.Substring(start, 1) == "o"));
		}

		[ActiveIssue(6262, Configuration = TestProvName.AllYdb, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be null but was",
			Details = "Unicode::Substring treats a NULL length as 'to the end' and returns the string instead of NULL; measured on YDB (local and CI)")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6262")]
		// YDB: Unicode::Substring reads a NULL length as 'to the end', so Substring and Left return the string; SQLite is the control
		public void SubstringAndLeftWithNullLengthReturnNull([IncludeDataSources(true, TestProvName.AllYdb, TestProvName.AllSQLiteBase)] string context)
		{
			int? length = null;

			using var db = GetDataContext(context);

			var result = db.Person
				.Where(p => p.ID == 1)
				.Select(p => new
				{
					Substring = Sql.AsSql(Sql.Substring(p.FirstName, 1, length)),
					Left      = Sql.AsSql(Sql.Left(p.FirstName, length)),
				})
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.Substring.ShouldBeNull();
				result.Left.ShouldBeNull();
			}
		}

		[Test]
		public void Reverse([DataSources(
			ProviderName.DB2, ProviderName.SqlCe,
			TestProvName.AllNativeAccess, TestProvName.AllSapHana,
			TestProvName.AllSQLite)]
			string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where Sql.Reverse(p.FirstName) == "nhoJ" && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void Stuff1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where Sql.Stuff(p.FirstName, 3, 1, "123") == "Jo123n" && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		sealed class StuffValues
		{
			[PrimaryKey          ] public int    Id     { get; set; }
			[Column(Length = 10) ] public string S      { get; set; } = null!;
			[Column              ] public int    Start  { get; set; }
			[Column              ] public int    Length { get; set; }
		}

		// Only SQLite and Oracle take the rest of the string with Sql.Substring. Its start is never below 1, so it needs no clamp.
		[Test]
		public void StuffTailIsNotClamped([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllOracle)] string context)
		{
			var data = new[]
			{
				new StuffValues { Id = 1, S = "John", Start = 1, Length = 0  },
				new StuffValues { Id = 2, S = "John", Start = 2, Length = 1  },
				new StuffValues { Id = 3, S = "John", Start = 4, Length = 1  },
				new StuffValues { Id = 4, S = "John", Start = 1, Length = 4  },
				new StuffValues { Id = 5, S = "John", Start = 2, Length = 10 },
				new StuffValues { Id = 6, S = "ab  ", Start = 1, Length = 1  },
			};

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(data);

			var query = t
				.OrderBy(r => r.Id)
				.Select(r => new { r.Id, Text = Sql.Stuff(r.S, r.Start, r.Length, "xy") });

			// Literal values: AssertQuery would run the same mapped expression on the client.
			query
				.ToArray()
				.Select(r => r.Text)
				.ShouldBe(["xyJohn", "Jxyhn", "Johxy", "xy", "Jxy", "xyb  "]);

			var sql = query
				.ToSqlQuery()
				.Sql;

			sql.ShouldNotContain("MAX(");
			sql.ShouldNotContain("GREATEST(");

			t
				.Where(r => r.Id == 2)
				.Select(r => Sql.Stuff(AppendMark(r.S), 2, 1, "xy"))
				.ToList()
				.ShouldBe(["Jxyhn!"]);
		}

		sealed class Category
		{
			[PrimaryKey, Identity] public int     Id;
			[Column, NotNull]      public string? Name;
		}

		sealed class Task
		{
			[PrimaryKey, Identity] public int     Id;
			[Column, NotNull]      public string? Name;
		}

		sealed class TaskCategory
		{
			[Column, NotNull] public int Id;
			[Column, NotNull] public int TaskId;
			[Column, NotNull] public int CategoryId;
		}

		[Test]
		public void Stuff2([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable<Task>();
			using var t2 = db.CreateLocalTable<TaskCategory>();
			using var t3 = db.CreateLocalTable<Category>();

			var q =
					from t in db.GetTable<Task>()
					join tc in db.GetTable<TaskCategory>() on t.Id equals tc.TaskId into g
					from tc in g.DefaultIfEmpty()
					select new
					{
						t.Id,
						t.Name,
						Categories = Sql.Stuff(
							from c in db.GetTable<Category>()
							where c.Id == tc.CategoryId
							select "," + c.Name, 1, 1, "")
					};

			_ = q.ToArray();
		}

		[ActiveIssue(6414,
			Configurations = [TestProvName.AllSQLite, TestProvName.AllPostgreSQL, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllFirebird],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[\"****mnop\", null]{1}but was",
			Details = "AltStuff concatenates a NULL string as empty and returns \"****\"; measured on SQLite MS/Classic, PostgreSQL 18, MySqlConnector 8.0, Oracle 11 Managed and Firebird 5")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6414")]
		// SQLite, PostgreSQL, MySQL, Oracle, Firebird: AltStuff concatenates a NULL string as empty; DuckDB has its own Stuff and is the control
		public void StuffNullArgumentReturnsNull([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllPostgreSQL, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllFirebird, TestProvName.AllDuckDB)] string context)
		{
			string? replacement = null;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[]
			{
				new TextValueRow { Id = 1, Value = "abcdefghijklmnop" },
				new TextValueRow { Id = 2, Value = null },
			});

			var stuffed = table
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql(Sql.Stuff(t.Value, 1, 12, "****")))
				.ToArray();

			var withNullReplacement = table
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql(Sql.Stuff(t.Value, 1, 12, replacement)))
				.ToArray();

			var equalToReplacement = table
				.Where(t => Sql.Stuff(t.Value, 1, 12, "****") == "****")
				.Select(t => t.Id)
				.ToArray();

			var notNull = table
				.Where(t => Sql.Stuff(t.Value, 1, 12, "****") != null)
				.Select(t => t.Id)
				.ToArray();

			using (Assert.EnterMultipleScope())
			{
				stuffed.ShouldBe(["****mnop", null]);
				withNullReplacement.ShouldBe([null, null]);
				equalToReplacement.ShouldBeEmpty();
				notNull.ShouldBe([1]);
			}
		}

		[ActiveIssue(6966, Configuration = TestProvName.AllPostgreSQL, ErrorMessage = "negative substring length not allowed",
			Details = "The query fails on the server with error 22011. Measured on PostgreSQL 9.2, 9.3, 9.5, 18 and 19; versions 10 to 17 were not measured")]
		[ActiveIssue(6966, Configuration = TestProvName.AllFirebird, ErrorMessage = "Invalid length parameter -3 to SUBSTRING",
			Details = "The query fails on the server. Measured on Firebird 2.5, 3 and 5; Firebird 4 was not measured")]
		[ActiveIssue(6966, Configuration = TestProvName.AllDB2, ErrorMessage = "ERROR [22011]",
			Details = "The query fails on the server with SQLSTATE 22011. Measured on DB2 LUW")]
		[ActiveIssue(6966, Configuration = TestProvName.AllAccess, ErrorMessage = "Invalid procedure call",
			Details = "The query fails in the database engine. Measured on Access ACE (OLE DB and ODBC) and LibRed (accdb); Jet and LibRed over mdb were not measured")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6966")]
		public void StuffLengthPastEndOfString([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new TextValueRow { Id = 1, Value = "a" } });

			table
				.Select(t => Sql.AsSql(Sql.Stuff(t.Value, 1, 4, "XY")))
				.Single()
				.ShouldBe("XY");
		}

		[Test]
		public void Insert([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.Insert(2, "123") == "Jo123hn" && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void Remove1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.Remove(2) == "Jo" && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void Remove2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.Remove(1, 2) == "Jn" && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[ActiveIssue(6261, Configuration = TestProvName.AllSqlServer, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[5999, 6000]{1}but was",
			Details = "STUFF(..., N'') returns nvarchar(4000), cutting Remove over a 6000-char VarChar at 4000; measured on SQL Server 2022")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6261")]
		// SQL Server: Remove renders STUFF with N'', which returns nvarchar(4000) and cuts a long VarChar; SQLite is the control
		public void RemoveOfLongVarChar([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSQLiteBase)] string context)
		{
			var suffix = "x";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new LongVarCharRow { Id = 1, Notes = new string('a', 6000) } });

			var result = table
				.Select(t => new
				{
					Removed  = Sql.AsSql(t.Notes.Remove(0, 1)),
					Appended = Sql.AsSql(suffix + t.Notes.Remove(0, 1)),
				})
				.Single();

			new[] { result.Removed.Length, result.Appended.Length }
				.ShouldBe([5999, 6000]);
		}

		[Test]
		public void Space([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName + Sql.Space(p.ID + 1) + "123" == "John  123" && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Table]
		sealed class ZeroPadRow
		{
			[PrimaryKey] public int  Id     { get; set; }
			[Column]     public int? Number { get; set; }
			[Column]     public int  Width  { get; set; }
		}

		[ActiveIssue(6405, Configuration = TestProvName.AllSQLite, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[\"00042\", \"00007\", null]{1}but was",
			Details = "printf('%0@digitsd', ...) puts the width parameter inside the format literal and returns NULL; measured on SQLite.MS and SQLite.Classic")]
		[ActiveIssue(6405, Configuration = TestProvName.AllSqlServer2012Plus, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[\"00042\", \"00007\", null]{1}but was",
			Details = "format(x, 'd@digits') puts the width parameter inside the format literal and returns the format text; measured on SQL Server 2022 and on CI: SQL Server 2012-2025")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6405")]
		// SQLite and SQL Server 2012+: ZeroPad pastes a parameter or column width into the format literal; DuckDB is the control
		public void ZeroPadNonConstantWidth([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllSqlServer2012Plus, TestProvName.AllDuckDB)] string context)
		{
			var digits = 5;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[]
			{
				new ZeroPadRow { Id = 1, Number = 42,   Width = 5 },
				new ZeroPadRow { Id = 2, Number = 7,    Width = 3 },
				new ZeroPadRow { Id = 3, Number = null, Width = 5 },
			});

			var parameterWidth = table
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql(Sql.ZeroPad(t.Number, digits)))
				.ToArray();

			var columnWidth = table
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql(Sql.ZeroPad(t.Number, t.Width)))
				.ToArray();

			using (Assert.EnterMultipleScope())
			{
				parameterWidth.ShouldBe(["00042", "00007", null]);
				columnWidth.ShouldBe(["00042", "007", null]);
			}
		}

		[ActiveIssue(6416,
			Configurations =
			[
				TestProvName.AllPostgreSQL, TestProvName.AllOracle, TestProvName.AllMySql, TestProvName.AllFirebird,
				TestProvName.AllDuckDB, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllSqlCe,
			],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[\"123456\", \"12345\", \"00012\"]{1}but was",
			Details = "Lpad-style padding cuts 123456 to the width 5 and returns \"12345\"; measured on PostgreSQL 18, Oracle 11 Managed, MySqlConnector 8.0, Firebird 5, DuckDB, ClickHouse Driver/Octonica, DB2 and SqlCe; confirmed on CI (all families incl. MariaDB)")]
		[ActiveIssue(6416, Configuration = TestProvName.AllSybase, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[\"123456\", \"12345\", \"00012\"]{1}but was",
			Details = "Sybase keeps the rightmost 5 characters of 123456 and returns \"23456\"; measured on Sybase.Managed (local and CI)")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6416")]
		public void ZeroPadNumberLongerThanWidth([IncludeDataSources(true,
			TestProvName.AllPostgreSQL, TestProvName.AllOracle, TestProvName.AllMySql, TestProvName.AllFirebird,
			TestProvName.AllDuckDB, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllSybase,
			TestProvName.AllSqlCe, TestProvName.AllSQLiteBase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[]
			{
				new ZeroPadRow { Id = 1, Number = 123456 },
				new ZeroPadRow { Id = 2, Number = 12345 },
				new ZeroPadRow { Id = 3, Number = 12 },
			});

			var padded = table
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql(Sql.ZeroPad(t.Number, 5)))
				.ToArray();

			var matching = table
				.Where(t => Sql.ZeroPad(t.Number, 5) == "12345")
				.Select(t => t.Id)
				.ToArray();

			using (Assert.EnterMultipleScope())
			{
				padded.ShouldBe(["123456", "12345", "00012"]);
				matching.ShouldBe([2]);
			}
		}

		[Test]
		public void PadRight([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where Sql.PadRight(p.FirstName, 6, ' ') + "123" == "John  123" && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void PadRight1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.PadRight(6) + "123" == "John  123" && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void PadRight2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.PadRight(6, '*') + "123" == "John**123" && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void PadLeft([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where "123" + Sql.PadLeft(p.FirstName, 6, ' ') == "123  John" && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void PadLeft1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where "123" + p.FirstName.PadLeft(6) == "123  John" && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void PadLeft2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where "123" + p.FirstName.PadLeft(6, '*') == "123**John" && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4799")]
		public void String_PadLeft_Translation([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(db.Select(() => Sql.AsSql("test".PadLeft(0, '.'))),  Is.EqualTo("test"));
				Assert.That(db.Select(() => Sql.AsSql("test".PadLeft(3, '.'))),  Is.EqualTo("test"));
				Assert.That(db.Select(() => Sql.AsSql("test".PadLeft(4, '.'))),  Is.EqualTo("test"));
				Assert.That(db.Select(() => Sql.AsSql("test".PadLeft(5, '.'))),  Is.EqualTo(".test"));
				Assert.That(db.Select(() => Sql.AsSql("test".PadLeft(6, ' '))),  Is.EqualTo("  test"));
				Assert.That(db.Select(() => Sql.AsSql("test".PadLeft(6))),       Is.EqualTo("  test"));
				Assert.That(db.Select(() => Sql.AsSql("test".PadLeft(16, '.'))), Is.EqualTo("............test"));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4799")]
		public void String_PadLeft_TranslationExpressionArguments([DataSources] string context)
			{
			using var db = GetDataContext(context);

			var query =
				from p in db.Person
				select new
				{
					p.ID,
					FirstName = p.FirstName.PadLeft(p.ID, '.')
				} into s
				where s.FirstName != ""
				select s;

			AssertQuery(query);
		}

		[ActiveIssue(4799, Configurations = [TestProvName.AllClickHouse, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllYdb],
			ErrorMessage = "Sql.AsSql(\"test\".PadRight(0, '.'))",
			Details = "padding to a width below the input's own length returns an empty string instead of the input - the trimming #4799 reports, in the PadRight direction. That issue is closed; this shape is the residue. Narrowed from an unconditional gate: Access, DB2, SqlCe, SQLite, SQL Server and Sybase all pass, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4799")]
		public void String_PadRight_Translation([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(db.Select(() => Sql.AsSql("test".PadRight(0, '.'))), Is.EqualTo("test"));
				Assert.That(db.Select(() => Sql.AsSql("test".PadRight(3, '.'))), Is.EqualTo("test"));
				Assert.That(db.Select(() => Sql.AsSql("test".PadRight(4, '.'))), Is.EqualTo("test"));
				Assert.That(db.Select(() => Sql.AsSql("test".PadRight(5, '.'))), Is.EqualTo("test."));
				Assert.That(db.Select(() => Sql.AsSql("test".PadRight(6, '.'))), Is.EqualTo("test.."));
			}
		}

		[Test]
		public void Replace([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Person
					where p.FirstName.Replace("hn", "lie") == "Jolie" && p.ID == 1
					select p;

			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void Trim([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Person
					where p.ID == 1
					select new { p.ID, Name = "  " + p.FirstName + " " } into pp
					where pp.Name.Trim() == "John"
					select pp;

			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void TrimLeft([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Person
					where p.ID == 1
					select new { p.ID, Name = "  " + p.FirstName + " " } into pp
					where pp.Name.TrimStart() == "John "
					select pp;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void TrimRight([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Person
					where p.ID == 1
					select new { p.ID, Name = "  " + p.FirstName + " " } into pp
					where pp.Name.TrimEnd() == "  John"
					select pp;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		// for disabled providers see notes on implementation at
		// Expressions.TrimLeft/TrimRight
		[Test]
		public void TrimLeftCharacters([DataSources(
			TestProvName.AllFirebird,
			TestProvName.AllMySql,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllSqlServer2019Minus,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var q =
				from p in db.Person
				where p.ID == 1
				select new { p.ID, Name = "  " + p.FirstName + " " } into pp
				where pp.Name.TrimStart(new char[]{ ' ', 'J' }) == "ohn "
				select pp;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void TrimRightCharacters([DataSources(
			TestProvName.AllFirebird,
			TestProvName.AllMySql,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllSqlServer2019Minus,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var q =
				from p in db.Person
				where p.ID == 1
				select new { p.ID, Name = "  " + p.FirstName + " " } into pp
				where pp.Name.TrimEnd(new char[]{ ' ', 'n' }) == "  Joh"
				select pp;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		// for disabled providers see notes on implementation at
		// Expressions.TrimLeft/TrimRight
		[Test]
		public void TrimLeftCharacter([DataSources(
			TestProvName.AllFirebird,
			TestProvName.AllMySql,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllSqlServer2019Minus,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var q =
				from p in db.Person
				where p.ID == 1
				select new { p.ID, Name = "  " + p.FirstName + " " } into pp
				where pp.Name.TrimStart(' ') == "John "
				select pp;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void TrimRightCharacter([DataSources(
			TestProvName.AllFirebird,
			TestProvName.AllMySql,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllSqlServer2019Minus,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var q =
				from p in db.Person
				where p.ID == 1
				select new { p.ID, Name = "  " + p.FirstName + " " } into pp
				where pp.Name.TrimEnd(' ') == "  John"
				select pp;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void ToLower([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.ToLower() == "john" && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void ToLowerParameter([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var param = "JOHN";
			var q     = from p in db.Person where p.FirstName.ToLower() == param.ToLower() && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void ToUpper([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.ToUpper() == "JOHN" && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void ToUpperParam([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var param = "john";
			var q     = from p in db.Person where p.FirstName.ToUpper() == param.ToUpper() && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void CompareTo([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.CompareTo("John") == 0 && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void CompareToNotEqual1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.CompareTo("Jo") != 0 && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void CompareToNotEqual2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where 0 != p.FirstName.CompareTo("Jo") && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void CompareTo1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.CompareTo("Joh") > 0 && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void CompareTo2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.CompareTo("Johnn") < 0 && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void CompareTo21([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.CompareTo("Johnn") <= 0 && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void CompareTo22([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where 0 >= p.FirstName.CompareTo("Johnn") && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void CompareTo3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.CompareTo(55) > 0 && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void CompareTo31([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.FirstName.CompareTo(55) >= 0 && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void CompareTo32([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where 0 <= p.FirstName.CompareTo(55) && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void CompareOrdinal1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where string.CompareOrdinal(p.FirstName, "Joh") > 0 && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void CompareOrdinal2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where string.CompareOrdinal(p.FirstName, 1, "Joh", 1, 2) == 0 && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Table]
		sealed class OrdinalCompareRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(Configuration = ProviderName.SqlServer, DbType = "nvarchar(50) COLLATE Latin1_General_CI_AS", CanBeNull = false)]
			[Column(Length = 50, CanBeNull = false)]
			public string Name { get; set; } = default!;
		}

		static OrdinalCompareRow[] OrdinalCompareRows =>
		[
			new() { Id = 1, Name = "Bob"   },
			new() { Id = 2, Name = "apple" },
		];

		// SQL Server: the column gets an explicit case-insensitive collation; SQLite compares binary and is the control.
		[ActiveIssue(5927, Configuration = TestProvName.AllSqlServer, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1]{1}but was",
			Details = "The filter does not find 'Bob' as ordinally less than 'apple'; the assertion on the projected sign was not reached. Measured on SQL Server 2017, 2022 and 2025 (MS client); other versions and clients were not measured. A refusal turns this red too")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5927")]
		public void CompareOrdinalIgnoresColumnCollation([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(OrdinalCompareRows);

			var less = table
				.Where(r => string.CompareOrdinal(r.Name, "apple") < 0)
				.Select(r => r.Id)
				.ToArray();

			var signs = table
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(string.CompareOrdinal(r.Name, "apple")))
				.ToArray()
				.Select(Math.Sign)
				.ToArray();

			less.ShouldBe([1]);
			signs.ShouldBe([-1, 0]);
		}

		// SQL Server: the column gets an explicit case-insensitive collation; SQLite compares binary and is the control.
		[ActiveIssue(5927, Configuration = TestProvName.AllSqlServer, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1]{1}but was",
			Details = "The filter does not find 'B' as ordinally less than 'a'; the assertion on the projected sign was not reached. Measured on SQL Server 2017, 2022 and 2025 (MS client); other versions and clients were not measured. A refusal turns this red too")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5927")]
		public void CompareOrdinalOfSubstringsIgnoresColumnCollation([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(OrdinalCompareRows);

			var less = table
				.Where(r => string.CompareOrdinal(r.Name, 0, "apple", 0, 1) < 0)
				.Select(r => r.Id)
				.ToArray();

			var signs = table
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(string.CompareOrdinal(r.Name, 0, "apple", 0, 1)))
				.ToArray()
				.Select(Math.Sign)
				.ToArray();

			less.ShouldBe([1]);
			signs.ShouldBe([-1, 0]);
		}

		// SQL Server: the column gets an explicit case-insensitive collation; SQLite compares binary and is the control.
		[ActiveIssue(5927, Configuration = TestProvName.AllSqlServer, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1]{1}but was",
			Details = "The filter does not find 'Bob' as ordinally less than 'apple'; the assertion on the projected sign was not reached. Measured on SQL Server 2017, 2022 and 2025 (MS client); other versions and clients were not measured. A refusal turns this red too")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5927")]
		public void CompareWithStringComparisonOrdinalIgnoresColumnCollation([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(OrdinalCompareRows);

			var less = table
				.Where(r => string.Compare(r.Name, "apple", StringComparison.Ordinal) < 0)
				.Select(r => r.Id)
				.ToArray();

			var signs = table
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(string.Compare(r.Name, "apple", StringComparison.Ordinal)))
				.ToArray()
				.Select(Math.Sign)
				.ToArray();

			less.ShouldBe([1]);
			signs.ShouldBe([-1, 0]);
		}

		[Test]
		public void Compare1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where string.Compare(p.FirstName, "Joh") > 0 && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void Compare2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where string.Compare(p.FirstName, "joh", true) > 0 && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void Compare3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where string.Compare(p.FirstName, 1, "Joh", 1, 2) == 0 && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void Compare4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where string.Compare(p.FirstName, 1, "Joh", 1, 2, true) == 0 && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void IsNullOrEmpty1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where !string.IsNullOrEmpty(p.FirstName) && p.ID == 1 select p;
			Assert.That(q.ToList().First().ID, Is.EqualTo(1));
		}

		[Test]
		public void IsNullOrEmpty2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = from p in db.Person where p.ID == 1 select string.IsNullOrEmpty(p.FirstName);
			Assert.That(q.ToList().First(), Is.False);
		}

		[Table]
		sealed class CollatedTable
		{
			[Column, PrimaryKey] public int    Id              { get; set; }
			[Column            ] public string CaseSensitive   { get; set; } = null!;
			[Column            ] public string CaseInsensitive { get; set; } = null!;

			public static readonly CollatedTable TestData = new () { Id = 1, CaseSensitive = "TestString", CaseInsensitive = "TestString" };
		}

#if NET8_0_OR_GREATER
		[Test]
		public void ExplicitOrdinalIgnoreCase_Contains([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.GetTable<CollatedTable>().Delete();
			db.Insert(CollatedTable.TestData);

			db.GetTable<CollatedTable>()
				.Count(r => r.CaseSensitive.Contains("stSt", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseInsensitive.Contains("stSt", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseSensitive.Contains("stst", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseInsensitive.Contains("stst", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
		}

		// Placeholders because Shouldly breaks the expectation over lines, and matched no further than "but was":
		// remote loses the source expression, so Shouldly renders "but was not" where the direct case ends "but was" / "1".
		[ActiveIssue(3444, Configuration = ProviderName.SqlCe, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}0{1}but was")]
		[Test]
		public void ExplicitOrdinal_Contains([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.GetTable<CollatedTable>().Delete();
			db.Insert(CollatedTable.TestData);

			db.GetTable<CollatedTable>()
				.Count(r => r.CaseSensitive.Contains("stSt", StringComparison.Ordinal)).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseInsensitive.Contains("stSt", StringComparison.Ordinal)).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseSensitive.Contains("stst", StringComparison.Ordinal)).ShouldBe(0);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseInsensitive.Contains("stst", StringComparison.Ordinal)).ShouldBe(0);
		}

		// Placeholders because Shouldly breaks the expectation over lines, and matched no further than "but was":
		// remote loses the source expression, so Shouldly renders "but was not" where the direct case ends "but was" / "1".
		[ActiveIssue(3444, Configuration = ProviderName.SqlCe, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}0{1}but was")]
		[Test]
		public void Explicit_Contains([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.Patient
				.Count(r => r.Diagnosis.Contains("Paranoid", StringComparison.Ordinal)).ShouldBe(1);
			db.Patient
				.Count(r => r.Diagnosis.Contains("paranoid", StringComparison.Ordinal)).ShouldBe(0);
			db.Patient
				.Count(r => r.Diagnosis.Contains("paranoid", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
			db.Patient
				.Count(r => r.Diagnosis.Contains("Paranoid", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
		}

		[ActiveIssue(6375, Configuration = TestProvName.AllClickHouse, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1]{1}but was",
			Details = "positionCaseInsensitive folds only ASCII, so the Cyrillic OrdinalIgnoreCase Contains finds no row; measured on ClickHouse.Driver and ClickHouse.Octonica")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6375")]
		// ClickHouse: positionCaseInsensitive folds ASCII only; DuckDB is the control, SQLite's lower() and LIKE are ASCII-only too
		public void ExplicitOrdinalIgnoreCase_ContainsNonAscii([IncludeDataSources(true, TestProvName.AllClickHouse, TestProvName.AllDuckDB)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[]
			{
				new TextValueRow { Id = 1, Value = "КАЗИНО бонус" },
				new TextValueRow { Id = 2, Value = "GLÜCKSSPIEL online" },
				new TextValueRow { Id = 3, Value = "other" },
			});

			var cyrillic = table
				.Where(t => t.Value!.Contains("казино", StringComparison.OrdinalIgnoreCase))
				.Select(t => t.Id)
				.OrderBy(id => id)
				.ToArray();

			var umlaut = table
				.Where(t => t.Value!.Contains("glücksspiel", StringComparison.OrdinalIgnoreCase))
				.Select(t => t.Id)
				.OrderBy(id => id)
				.ToArray();

			var negated = table
				.Where(t => !t.Value!.Contains("казино", StringComparison.OrdinalIgnoreCase))
				.Select(t => t.Id)
				.OrderBy(id => id)
				.ToArray();

			using (Assert.EnterMultipleScope())
			{
				cyrillic.ShouldBe([1]);
				umlaut.ShouldBe([2]);
				negated.ShouldBe([2, 3]);
			}
		}
#endif

		[Test]
		public void Default_Contains([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.GetTable<CollatedTable>().Delete();
			db.Insert(CollatedTable.TestData);

			db.GetTable<CollatedTable>()
				.Count(r => r.CaseSensitive.Contains("stSt")).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseInsensitive.Contains("stSt")).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseSensitive.Contains("stst")).ShouldBe(IsCollatedTableConfigured(context) || IsCaseSensitiveComparison(context) ? 0 : 1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseInsensitive.Contains("stst")).ShouldBe(IsCollatedTableConfigured(context) || !IsCaseSensitiveComparison(context) ? 1 : 0);
		}

		[Test]
		public void ExplicitOrdinalIgnoreCase_StartsWith([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.GetTable<CollatedTable>().Delete();
			db.Insert(CollatedTable.TestData);

			db.GetTable<CollatedTable>()
				.Count(r => r.CaseSensitive.StartsWith("TestSt", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseInsensitive.StartsWith("TestSt", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseSensitive.StartsWith("testst", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseInsensitive.StartsWith("testst", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
		}

		[Test]
		public void ExplicitOrdinal_StartsWith([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.GetTable<CollatedTable>().Delete();
			db.Insert(CollatedTable.TestData);

			db.GetTable<CollatedTable>()
				.Count(r => r.CaseSensitive.StartsWith("TestSt", StringComparison.Ordinal)).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseInsensitive.StartsWith("TestSt", StringComparison.Ordinal)).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseSensitive.StartsWith("testst", StringComparison.Ordinal)).ShouldBe(0);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseInsensitive.StartsWith("testst", StringComparison.Ordinal)).ShouldBe(0);
		}

		[Test]
		public void Default_StartsWith([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.GetTable<CollatedTable>().Delete();
			db.Insert(CollatedTable.TestData);

			db.GetTable<CollatedTable>()
				.Count(r => r.CaseSensitive.StartsWith("TestSt")).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseInsensitive.StartsWith("TestSt")).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseSensitive.StartsWith("testst")).ShouldBe(IsCollatedTableConfigured(context) || IsCaseSensitiveComparison(context) ? 0 : 1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseInsensitive.StartsWith("testst")).ShouldBe(IsCollatedTableConfigured(context) || !IsCaseSensitiveComparison(context) ? 1 : 0);
		}

		[Test]
		public void Explicit_StartsWith([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.Patient
				.Count(r => r.Diagnosis.StartsWith("Hall", StringComparison.Ordinal)).ShouldBe(1);
			db.Patient
				.Count(r => r.Diagnosis.StartsWith("hall", StringComparison.Ordinal)).ShouldBe(0);
			db.Patient
				.Count(r => r.Diagnosis.StartsWith("hall", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
			db.Patient
				.Count(r => r.Diagnosis.StartsWith("Hall", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
		}

		[Test]
		public void ExplicitOrdinalIgnoreCase_EndsWith([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.GetTable<CollatedTable>().Delete();
			db.Insert(CollatedTable.TestData);

			db.GetTable<CollatedTable>()
				.Count(r => r.CaseSensitive.EndsWith("stString", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseInsensitive.EndsWith("stString", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseSensitive.EndsWith("ststring", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseInsensitive.EndsWith("ststring", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
		}

		[Test]
		public void ExplicitOrdinal_EndsWith([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.GetTable<CollatedTable>().Delete();
			db.Insert(CollatedTable.TestData);

			db.GetTable<CollatedTable>()
				.Count(r => r.CaseSensitive.EndsWith("stString", StringComparison.Ordinal)).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseInsensitive.EndsWith("stString", StringComparison.Ordinal)).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseSensitive.EndsWith("ststring", StringComparison.Ordinal)).ShouldBe(0);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseInsensitive.EndsWith("ststring", StringComparison.Ordinal)).ShouldBe(0);
		}

		[Test]
		public void Default_EndsWith([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.GetTable<CollatedTable>().Delete();
			db.Insert(CollatedTable.TestData);

			db.GetTable<CollatedTable>()
				.Count(r => r.CaseSensitive.EndsWith("stString")).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseInsensitive.EndsWith("stString")).ShouldBe(1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseSensitive.EndsWith("ststring")).ShouldBe(IsCollatedTableConfigured(context) || IsCaseSensitiveComparison(context) ? 0 : 1);
			db.GetTable<CollatedTable>()
				.Count(r => r.CaseInsensitive.EndsWith("ststring")).ShouldBe(IsCollatedTableConfigured(context) || !IsCaseSensitiveComparison(context) ? 1 : 0);
		}

		[Test]
		public void Explicit_EndsWith([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.Patient
				.Count(r => r.Diagnosis.EndsWith("Persecution", StringComparison.Ordinal)).ShouldBe(1);
			db.Patient
				.Count(r => r.Diagnosis.EndsWith("persecution", StringComparison.Ordinal)).ShouldBe(0);
			db.Patient
				.Count(r => r.Diagnosis.EndsWith("persecution", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
			db.Patient
				.Count(r => r.Diagnosis.EndsWith("Persecution", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
		}

		public abstract class MySpecialBaseClass : IConvertible, IEquatable<MySpecialBaseClass>
		{
			[NotNull]
			public string Value { get; set; }

			protected MySpecialBaseClass(string value)
			{
				ArgumentNullException.ThrowIfNull(value);
				Value = value;
			}

			public static bool operator ==(MySpecialBaseClass? leftSide, string? rightSide)
				=> leftSide?.Value == rightSide;

			public static bool operator !=(MySpecialBaseClass? leftSide, string? rightSide)
				=> leftSide?.Value != rightSide;

			public override string ToString() => Value;

			public override int GetHashCode() => Value.GetHashCode();

			public override bool Equals(object? obj)
			{
				if (obj == null)
					return false;

				if (obj is string str)
					return Value.Equals(str);

				if (obj.GetType() == GetType())
					return string.Equals(((MySpecialBaseClass)obj).Value, Value);

				return base.Equals(obj);
			}

			public bool Equals(MySpecialBaseClass? other)
			{
				if (other?.GetType() != GetType())
					return false;

				return string.Equals(other.Value, Value);
			}

			#region IConvertible
			public TypeCode GetTypeCode() => TypeCode.String;

			public string ToString(IFormatProvider? provider) => Value;

			public object ToType(Type conversionType, IFormatProvider? provider)
			{
				if (conversionType.IsSubclassOf(typeof(MySpecialBaseClass))
					|| conversionType == typeof(MySpecialBaseClass))
					return this;

				return Value;
			}

			public bool     ToBoolean (IFormatProvider? provider) { throw new NotImplementedException(); }
			public char     ToChar    (IFormatProvider? provider) { throw new NotImplementedException(); }
			public sbyte    ToSByte   (IFormatProvider? provider) { throw new NotImplementedException(); }
			public byte     ToByte    (IFormatProvider? provider) { throw new NotImplementedException(); }
			public short    ToInt16   (IFormatProvider? provider) { throw new NotImplementedException(); }
			public ushort   ToUInt16  (IFormatProvider? provider) { throw new NotImplementedException(); }
			public int      ToInt32   (IFormatProvider? provider) { throw new NotImplementedException(); }
			public uint     ToUInt32  (IFormatProvider? provider) { throw new NotImplementedException(); }
			public long     ToInt64   (IFormatProvider? provider) { throw new NotImplementedException(); }
			public ulong    ToUInt64  (IFormatProvider? provider) { throw new NotImplementedException(); }
			public float    ToSingle  (IFormatProvider? provider) { throw new NotImplementedException(); }
			public double   ToDouble  (IFormatProvider? provider) { throw new NotImplementedException(); }
			public decimal  ToDecimal (IFormatProvider? provider) { throw new NotImplementedException(); }
			public DateTime ToDateTime(IFormatProvider? provider) { throw new NotImplementedException(); }
			#endregion
		}

		public class MyClass : MySpecialBaseClass
		{
			public MyClass(string value)
				: base(value)
			{
			}

			public static implicit operator MyClass?(string? value)
			{
				if (value == null)
					return null;
				return new MyClass(value);
			}

			public static implicit operator string?(MyClass? auswahlliste)
				=> auswahlliste?.Value;
		}

		[Table]
		sealed class SampleClass
		{
			[PrimaryKey]                                        public int      Id     { get; set; }
			[Column(DataType = DataType.NVarChar, Length = 50)] public MyClass? Value  { get; set; }
			[Column]                                            public string?  Value2 { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3002")]
		public void IConvertibleStringTypeInComparisonParameter([DataSources(
			// providers doesn't support IConvertible parameter coercion
			ProviderName.SQLiteMS,
			ProviderName.DB2,
			TestProvName.AllClickHouse,
			TestProvName.AllMySqlConnector,
			TestProvName.AllPostgreSQL,
			TestProvName.AllInformix,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<SampleClass>();
			table.Insert(() => new SampleClass()
			{
				Id = 1,
				Value = "Test",
				Value2 = "SampleClass"
			});
			table.Insert(() => new SampleClass()
			{
				Id = 2,
				Value = "Value",
				Value2 = "SomeTest"
			});

			var test = "Test";
			using (Assert.EnterMultipleScope())
			{
				Assert.That(table.Any(sampleClass => sampleClass.Value == test || sampleClass.Value2!.Contains(test)), Is.True);
				Assert.That(table.Count(sampleClass => sampleClass.Value == test || sampleClass.Value2!.Contains(test)), Is.EqualTo(2));
			}

			test = "Value";
			using (Assert.EnterMultipleScope())
			{
				Assert.That(table.Any(sampleClass => sampleClass.Value == test || sampleClass.Value2!.Contains(test)), Is.True);
				Assert.That(table.Count(sampleClass => sampleClass.Value == test || sampleClass.Value2!.Contains(test)), Is.EqualTo(1));
			}

			test = "Class";
			using (Assert.EnterMultipleScope())
			{
				Assert.That(table.Any(sampleClass => sampleClass.Value == test || sampleClass.Value2!.Contains(test)), Is.True);
				Assert.That(table.Count(sampleClass => sampleClass.Value == test || sampleClass.Value2!.Contains(test)), Is.EqualTo(1));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1925")]
		public void BracketWildcardsInContainsAndLike([IncludeDataSources(TestProvName.AllAccess, TestProvName.AllSqlServer, ProviderName.Sybase, TestProvName.AllClickHouse)]  string context)
		{
			var data = new[]
			{
				new LikeWildcardRow() { Id = 1, Value = "6" }, 
				new LikeWildcardRow() { Id = 2, Value = "x[0-9]x" },
				new LikeWildcardRow() { Id = 3, Value = "x[0x" },
				new LikeWildcardRow() { Id = 4, Value = "x[]x" },
				new LikeWildcardRow() { Id = 5, Value = "x]" },
				new LikeWildcardRow() { Id = 6, Value = "]x" },
			};

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var asParam = "[0-9]";
			var asParamUnterm = "[0";
			using (Assert.EnterMultipleScope())
			{
				Assert.That(table.Where(r => r.Value!.EndsWith("]")).Select(r => r.Id).Single(), Is.EqualTo(5));
				Assert.That(table.Where(r => r.Value!.StartsWith("]")).Select(r => r.Id).Single(), Is.EqualTo(6));

				Assert.That(table.Where(r => r.Value!.Contains("-")).Select(r => r.Id).Single(), Is.EqualTo(2));

				Assert.That(table.Where(r => r.Value!.Contains("[]")).ToList(), Has.Count.EqualTo(1));

				Assert.That(table.Where(r => r.Value!.Contains("[0")).ToList(), Has.Count.EqualTo(2));

				Assert.That(table.Where(r => r.Value!.Contains(asParamUnterm)).ToList(), Has.Count.EqualTo(2));

				Assert.That(table.Where(r => r.Value!.Contains("[0-9]")).ToList(), Has.Count.EqualTo(1));

				Assert.That(table.Where(r => r.Value!.Contains("6")).ToList(), Has.Count.EqualTo(1));
			}

			if (context.IsAnyOf(TestProvName.AllAccessOleDb))
			{
#pragma warning disable CA1416 // windows-specific API
				Assert.That(() => table.Where(r => Sql.Like(r.Value, "[0")).ToList(), Throws.TypeOf<OleDbException>());
				Assert.That(() => table.Where(r => Sql.Like(r.Value, asParamUnterm)).ToList(), Throws.TypeOf<OleDbException>());
#pragma warning restore CA1416
			}
			else if (context.IsAnyOf(TestProvName.AllAccessOdbc))
			{
				Assert.That(() => table.Where(r => Sql.Like(r.Value, "[0")).ToList(), Throws.TypeOf<OdbcException>());
				Assert.That(() => table.Where(r => Sql.Like(r.Value, asParamUnterm)).ToList(), Throws.TypeOf<OdbcException>());
			}
			// LibRed rejects the unterminated bracket as the Microsoft drivers do, with its own exception
			else if (context.IsAnyOf(TestProvName.AllAccessLibRed))
			{
				Assert.That(
					() => table
						.Where(r => Sql.Like(r.Value, "[0"))
						.ToList(),
					Throws.TypeOf<ArgumentException>());
				Assert.That(
					() => table
						.Where(r => Sql.Like(r.Value, asParamUnterm))
						.ToList(),
					Throws.TypeOf<ArgumentException>());
			}
			else
			{
				table.Where(r => Sql.Like(r.Value, "[0")).ToList();
				table.Where(r => Sql.Like(r.Value, asParamUnterm)).ToList();
			}

			var expected = context.IsAnyOf(TestProvName.AllClickHouse) ? 0 : 1;
			using (Assert.EnterMultipleScope())
			{
				Assert.That(table.Where(r => Sql.Like(r.Value, "[0-9]")).ToList(), Has.Count.EqualTo(expected));
				Assert.That(table.Where(r => Sql.Like(r.Value, asParam)).ToList(), Has.Count.EqualTo(expected));
			}
		}

		[Table]
		sealed class LikeWildcardRow
		{
			[Column] public int     Id    { get; set; }
			[Column] public string? Value { get; set; }
		}

		/*
		 * IsNullOrWhiteSpace takes into account non-surrogate codepoints from unicode with White_Space property
		 * Per latest Unicode 13 version those are (https://www.unicode.org/Public/13.0.0/ucd/PropList.txt):
		 */
		// use int for readable test name
		private static readonly int[] WhiteSpaceChars = new int[]
		{
			0x09,
			0x0A,
			0x0B,
			0x0C,
			0x0D,
			0x20,
			0x85,
			0xA0,
			0x1680,
			0x2000,
			0x2001,
			0x2002,
			0x2003,
			0x2004,
			0x2005,
			0x2006,
			0x2007,
			0x2008,
			0x2009,
			0x200A,
			0x2028,
			0x2029,
			0x202F,
			0x205F,
			0x3000,
		};

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2816")]
		public void BasicValues([DataSources] string context)
		{
			var cnt = 0;

			var testData = new[]
			{
				new WhiteSpaceTextRow() { Id = cnt++, Text = "" },
				new WhiteSpaceTextRow() { Id = cnt++, Text = "a" },
				new WhiteSpaceTextRow() { Id = cnt++, Text = " m " },
				new WhiteSpaceTextRow() { Id = cnt++, Text = " " },
				new WhiteSpaceTextRow() { Id = cnt++, Text = "  " },
				new WhiteSpaceTextRow() { Id = cnt++, Text = null }
			};

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(testData);
			var query = from p in table
						where string.IsNullOrWhiteSpace(p.Text)
						select p;

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2816")]
		public void UnicodeWhiteSpaceCharacters([DataSources] string context, [ValueSource(nameof(WhiteSpaceChars))] int character)
		{
			if (!string.IsNullOrWhiteSpace(((char)character).ToString()))
				Assert.Inconclusive($"Character {(char)character} not supported by runtime");

			var testData = GetTestCase((char)character, GetProviderName(context, out var isRemoteContext), out var supported);
			if (!supported)
				Assert.Inconclusive($"Character {(char)character} not supported by database");

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(testData);
			var query = (from p in table
						 where !string.IsNullOrWhiteSpace(p.Text)
						 select p).ToArray();

			if (supported)
			{
				Assert.That(query, Has.Length.EqualTo(1));
				Assert.That(query[0].Id, Is.EqualTo(3));
			}
			else
			{
				Assert.That(query, Has.Length.EqualTo(3));
			}
		}

		private static WhiteSpaceTextRow[] GetTestCase(char character, string providerName, out bool supported)
		{
			supported = IsSupported(character, providerName);

			return new[]
			{
				new WhiteSpaceTextRow()
				{
					Id = 1,
					Text = $"{character}"
				},
				new WhiteSpaceTextRow()
				{
					Id = 2,
					Text = $" {character} "
				},
				new WhiteSpaceTextRow()
				{
					Id = 3,
					Text = $" {character}x "
				}
			};
		}

		private static bool IsSupported(char character, string providerName)
		{
			return providerName switch
			{
				string when providerName.IsAnyOf(TestProvName.AllAccess) =>
					// only 4 characters including space supported
					character is (char)0x20 or (char)0x1680 or (char)0x205F or (char)0x3000,

#if AZURE
				ProviderName.InformixDB2 =>
					// TODO: fix azure instance locale
					// currently fails on test data insert with
					// ERROR [IX000] [IBM][IDS/UNIX64] Code-set conversion function failed due to illegal sequence or invalid value.
					character <= 0xA0,
#endif

				_ => true,
			};
		}

		[Table("WhiteSpaceTextRow")]
		sealed class WhiteSpaceTextRow
		{
			[PrimaryKey]
			public int Id { get; set; }
			[Column]
			public string? Text { get; set; }
		}
	}
}
