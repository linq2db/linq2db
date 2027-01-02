using System;
using System.Data.Linq;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

using LinqToDB;
using LinqToDB.Common;
using LinqToDB.Configuration;
using LinqToDB.Data;
using LinqToDB.DataProvider;
using LinqToDB.DataProvider.Access;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.DataProvider
{
	[TestFixture]
	public class AccessTests : DataProviderTestBase
	{
		[Test]
		public void TestParameters([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			var param  = context.Contains("Odbc") ? "?" : "@p";
			var param1 = context.Contains("Odbc") ? "?" : "@p1";
			var param2 = context.Contains("Odbc") ? "?" : "@p2";

			using var conn = GetDataContext(context);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<string>($"SELECT {param}", new { p = 1 }), Is.EqualTo("1"));
				Assert.That(conn.Execute<string>($"SELECT {param}", new { p = "1" }), Is.EqualTo("1"));
				Assert.That(conn.Execute<int>($"SELECT {param}", new { p = new DataParameter { Value = 1 } }), Is.EqualTo(1));
				Assert.That(conn.Execute<string>($"SELECT {param1}", new { p1 = new DataParameter { Value = "1" } }), Is.EqualTo("1"));
				// doesn't really test ODBC parameters
				Assert.That(conn.Execute<int>($"SELECT {param1} + {param2}", new { p1 = 2, p2 = 3 }), Is.EqualTo(5));
				Assert.That(conn.Execute<int>($"SELECT {param2} + {param1}", new { p2 = 2, p1 = 3 }), Is.EqualTo(5));
			}
		}

		protected override string? PassNullSql(DataConnection dc, out int paramCount)
		{
			paramCount = dc.DataProvider.Name.IsAnyOf(TestProvName.AllAccessOdbc) ? 3 : 1;
			return dc.DataProvider.Name.IsAnyOf(TestProvName.AllAccessOdbc)
				? "SELECT ID FROM {1} WHERE ? IS NULL AND {0} IS NULL OR ? IS NOT NULL AND {0} = ?"
				: base.PassNullSql(dc, out paramCount);
		}
		protected override string PassValueSql(DataConnection dc) =>
			dc.DataProvider.Name.IsAnyOf(TestProvName.AllAccessOdbc)
				? "SELECT ID FROM {1} WHERE {0} = ?"
				: base.PassValueSql(dc);

		[Test]
		public void TestDataTypes([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			using var conn = GetDataConnection(context);
			var isODBC = conn.DataProvider.Name.IsAnyOf(TestProvName.AllAccessOdbc);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(TestType<bool>(conn, "bitDataType", DataType.Boolean, skipDefaultNull: isODBC), Is.True);
				Assert.That(TestType<short?>(conn, "smallintDataType", DataType.Int16, skipDefaultNull: isODBC), Is.EqualTo(25555));
				Assert.That(TestType<decimal?>(conn, "decimalDataType", DataType.Decimal, skipDefaultNull: isODBC), Is.EqualTo(2222222m));
				Assert.That(TestType<int?>(conn, "intDataType", DataType.Int32, skipDefaultNull: isODBC), Is.EqualTo(7777777));
				Assert.That(TestType<sbyte?>(conn, "tinyintDataType", DataType.SByte, skipDefaultNull: isODBC), Is.EqualTo(100));
				Assert.That(TestType<decimal?>(conn, "moneyDataType", DataType.Money, skipDefaultNull: isODBC), Is.EqualTo(100000m));
				Assert.That(TestType<double?>(conn, "floatDataType", DataType.Double, skipDefaultNull: isODBC), Is.EqualTo(20.31d));
				Assert.That(TestType<float?>(conn, "realDataType", DataType.Single, skipDefaultNull: isODBC), Is.EqualTo(16.2f));

				Assert.That(TestType<DateTime?>(conn, "datetimeDataType", DataType.DateTime, skipDefaultNull: isODBC), Is.EqualTo(new DateTime(2012, 12, 12, 12, 12, 12)));

				Assert.That(TestType<char?>(conn, "charDataType", DataType.Char, skipDefaultNull: isODBC), Is.EqualTo('1'));
				Assert.That(TestType<string>(conn, "varcharDataType", DataType.VarChar, skipDefaultNull: isODBC), Is.EqualTo("234"));
				Assert.That(TestType<string>(conn, "textDataType", DataType.Text, skipDefaultNull: isODBC), Is.EqualTo("567"));
				Assert.That(TestType<string>(conn, "ncharDataType", DataType.NChar, skipDefaultNull: isODBC), Is.EqualTo("23233"));
				Assert.That(TestType<string>(conn, "nvarcharDataType", DataType.NVarChar, skipDefaultNull: isODBC), Is.EqualTo("3323"));
				Assert.That(TestType<string>(conn, "ntextDataType", DataType.NText, skipDefaultNull: isODBC), Is.EqualTo("111"));

				Assert.That(TestType<byte[]>(conn, "binaryDataType", DataType.Binary, skipDefaultNull: isODBC), Is.EqualTo(new byte[] { 1, 2, 3, 4, 0, 0, 0, 0, 0, 0 }));
				Assert.That(TestType<byte[]>(conn, "varbinaryDataType", DataType.VarBinary, skipDefaultNull: isODBC), Is.EqualTo(new byte[] { 1, 2, 3, 5 }));
				Assert.That(TestType<byte[]>(conn, "imageDataType", DataType.Image, skipDefaultNull: isODBC), Is.EqualTo(new byte[] { 3, 4, 5, 6 }));
				Assert.That(TestType<byte[]>(conn, "oleobjectDataType", DataType.Variant, skipDefined: true, skipDefaultNull: isODBC), Is.EqualTo(new byte[] { 5, 6, 7, 8 }));

				Assert.That(TestType<Guid?>(conn, "uniqueidentifierDataType", DataType.Guid, skipDefaultNull: isODBC), Is.EqualTo(new Guid("{6F9619FF-8B86-D011-B42D-00C04FC964FF}")));
			}
		}

		static void TestNumeric<T>(DataConnection conn, T expectedValue, DataType dataType, string skip = "cbool", bool isODBCNull = false)
		{
			var param = conn.DataProvider.Name.Contains("Odbc") ? "?" : "@p";

			var skipTypes = skip.Split(' ');

			if (expectedValue != null)
				foreach (var sqlType in new[]
					{
						"cbool",
						"cbyte",
						"clng",
						"cint",
						"ccur",
						"cdbl",
						"csng"
					}.Except(skipTypes))
				{
					var sqlValue = expectedValue is bool ? (bool)(object)expectedValue ? 1 : 0 : (object)expectedValue;

					var sql = string.Format(CultureInfo.InvariantCulture, "SELECT {0}({1})", sqlType, sqlValue);

					Assert.That(conn.Execute<T>(sql), Is.EqualTo(expectedValue));
				}

			var querySql = isODBCNull ? $"SELECT CVar({param})" : $"SELECT {param}";
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<T>(querySql, new DataParameter { Name = "p", DataType = dataType, Value = expectedValue }), Is.EqualTo(expectedValue));
				Assert.That(conn.Execute<T>(querySql, new DataParameter { Name = "p", Value = expectedValue }), Is.EqualTo(expectedValue));
				Assert.That(conn.Execute<T>(querySql, new { p = expectedValue }), Is.EqualTo(expectedValue));
			}
		}

		static void TestSimple<T>(DataConnection conn, T expectedValue, DataType dataType, bool isODBCNull)
			where T : struct
		{
			TestNumeric<T>(conn, expectedValue, dataType);
			TestNumeric<T?>(conn, expectedValue, dataType);

			TestNumeric<T?>(conn, (T?)null, dataType, isODBCNull: isODBCNull);
		}

		[Test]
		public void TestNumerics([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			using var conn = GetDataConnection(context);
			// ODBC driver doesn't support null parameter in select
			var isODBC = conn.DataProvider.Name.IsAnyOf(TestProvName.AllAccessOdbc);

			TestSimple<bool>(conn, true, DataType.Boolean, isODBC);
			TestSimple<sbyte>(conn, 1, DataType.SByte, isODBC);
			TestSimple<short>(conn, 1, DataType.Int16, isODBC);
			TestSimple<int>(conn, 1, DataType.Int32, isODBC);
			TestSimple<long>(conn, 1L, DataType.Int64, isODBC);
			TestSimple<byte>(conn, 1, DataType.Byte, isODBC);
			TestSimple<ushort>(conn, 1, DataType.UInt16, isODBC);
			TestSimple<uint>(conn, 1u, DataType.UInt32, isODBC);
			TestSimple<ulong>(conn, 1ul, DataType.UInt64, isODBC);
			TestSimple<float>(conn, 1, DataType.Single, isODBC);
			TestSimple<double>(conn, 1d, DataType.Double, isODBC);
			TestSimple<decimal>(conn, 1m, DataType.Decimal, isODBC);
			TestSimple<decimal>(conn, 1m, DataType.VarNumeric, isODBC);
			TestSimple<decimal>(conn, 1m, DataType.Money, isODBC);
			TestSimple<decimal>(conn, 1m, DataType.SmallMoney, isODBC);

			TestNumeric(conn, sbyte.MinValue, DataType.SByte, "cbool cbyte");
			TestNumeric(conn, sbyte.MaxValue, DataType.SByte);
			TestNumeric(conn, short.MinValue, DataType.Int16, "cbool cbyte");
			TestNumeric(conn, short.MaxValue, DataType.Int16, "cbool cbyte");
			TestNumeric(conn, int.MinValue, DataType.Int32, "cbool cbyte cint");
			TestNumeric(conn, int.MaxValue, DataType.Int32, "cbool cbyte cint csng");

			if (!isODBC)
			{
				// TODO: it is not clear if ODBC driver doesn't support 64-numbers at all or we just need
				// ACE 16 database
				TestNumeric(conn, long.MinValue, DataType.Int64, "cbool cbyte cint clng ccur");
				TestNumeric(conn, long.MaxValue, DataType.Int64, "cbool cbyte cint clng ccur cdbl csng");
				TestNumeric(conn, ulong.MaxValue, DataType.UInt64, "cbool cbyte cint clng csng ccur cdbl");
			}

			TestNumeric(conn, (long)int.MinValue, DataType.Int64, "cbool cbyte cint clng ccur");
			TestNumeric(conn, (long)int.MaxValue, DataType.Int64, "cbool cbyte cint clng ccur cdbl csng");
			TestNumeric(conn, (ulong)uint.MaxValue, DataType.UInt64, "cbool cbyte cint clng csng ccur cdbl");

			TestNumeric(conn, byte.MaxValue, DataType.Byte);
			TestNumeric(conn, ushort.MaxValue, DataType.UInt16, "cbool cbyte cint");
			TestNumeric(conn, uint.MaxValue, DataType.UInt32, "cbool cbyte cint clng csng");

			TestNumeric(conn, -3.40282306E+38f, DataType.Single, "cbool cbyte clng cint ccur");
			TestNumeric(conn, 3.40282306E+38f, DataType.Single, "cbool cbyte clng cint ccur");
			TestNumeric(conn, -1.79E+308d, DataType.Double, "cbool cbyte clng cint ccur csng");
			TestNumeric(conn, 1.79E+308d, DataType.Double, "cbool cbyte clng cint ccur csng");
			TestNumeric(conn, decimal.MinValue, DataType.Decimal, "cbool cbyte clng cint ccur cdbl csng");
			TestNumeric(conn, decimal.MaxValue, DataType.Decimal, "cbool cbyte clng cint ccur cdbl csng");
			TestNumeric(conn, 1.123456789m, DataType.Decimal, "cbool cbyte clng cint ccur cdbl csng");
			TestNumeric(conn, -1.123456789m, DataType.Decimal, "cbool cbyte clng cint ccur cdbl csng");
			TestNumeric(conn, -922337203685477m, DataType.Money, "cbool cbyte clng cint csng");
			TestNumeric(conn, +922337203685477m, DataType.Money, "cbool cbyte clng cint csng");
			TestNumeric(conn, -214748m, DataType.SmallMoney, "cbool cbyte cint");
			TestNumeric(conn, +214748m, DataType.SmallMoney, "cbool cbyte cint");
		}

		[Test]
		public void TestDateTime([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			var param = context.Contains("Odbc") ? "?" : "@p";

			using var conn = GetDataContext(context);
			var dateTime = new DateTime(2012, 12, 12, 12, 12, 12);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<DateTime>("SELECT cdate('2012-12-12 12:12:12')"), Is.EqualTo(dateTime));
				Assert.That(conn.Execute<DateTime?>("SELECT CDate('2012-12-12 12:12:12')"), Is.EqualTo(dateTime));

				Assert.That(conn.Execute<DateTime>($"SELECT {param}", DataParameter.DateTime("p", dateTime)), Is.EqualTo(dateTime));
				Assert.That(conn.Execute<DateTime?>($"SELECT {param}", new DataParameter("p", dateTime)), Is.EqualTo(dateTime));
				Assert.That(conn.Execute<DateTime?>($"SELECT {param}", new DataParameter("p", dateTime, DataType.DateTime)), Is.EqualTo(dateTime));
			}
		}

		[Test]
		public void TestChar([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			var param = context.Contains("Odbc") ? "?" : "@p";

			using var conn = GetDataContext(context);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<char>("SELECT CStr('1')"), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>("SELECT CStr('1')"), Is.EqualTo('1'));

				Assert.That(conn.Execute<char>($"SELECT {param}", DataParameter.Char("p", '1')), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>($"SELECT {param}", DataParameter.Char("p", '1')), Is.EqualTo('1'));
				Assert.That(conn.Execute<char>($"SELECT CStr({param})", DataParameter.Char("p", '1')), Is.EqualTo('1'));

				Assert.That(conn.Execute<char>($"SELECT {param}", DataParameter.VarChar("p", '1')), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>($"SELECT {param}", DataParameter.VarChar("p", '1')), Is.EqualTo('1'));
				Assert.That(conn.Execute<char>($"SELECT {param}", DataParameter.NChar("p", '1')), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>($"SELECT {param}", DataParameter.NChar("p", '1')), Is.EqualTo('1'));
				Assert.That(conn.Execute<char>($"SELECT {param}", DataParameter.NVarChar("p", '1')), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>($"SELECT {param}", DataParameter.NVarChar("p", '1')), Is.EqualTo('1'));
				Assert.That(conn.Execute<char>($"SELECT {param}", DataParameter.Create("p", '1')), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>($"SELECT {param}", DataParameter.Create("p", '1')), Is.EqualTo('1'));

				Assert.That(conn.Execute<char>($"SELECT {param}", new DataParameter { Name = "p", Value = '1' }), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>($"SELECT {param}", new DataParameter { Name = "p", Value = '1' }), Is.EqualTo('1'));
			}
		}

		[Test]
		public void TestString([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			// ODBC driver doesn't support null parameter in select
			var isODBC = context.Contains("Odbc");
			var param = isODBC ? "?" : "@p";

			using var conn = GetDataContext(context);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<string>("SELECT CStr('12345')"), Is.EqualTo("12345"));
				Assert.That(conn.Execute<string>("SELECT NULL"), Is.Null);

				Assert.That(conn.Execute<string>($"SELECT {param} & 1", DataParameter.Char("p", "123")), Is.EqualTo("1231"));
				Assert.That(conn.Execute<string>($"SELECT {param}", DataParameter.VarChar("p", "123")), Is.EqualTo("123"));
				Assert.That(conn.Execute<string>($"SELECT {param}", DataParameter.Text("p", "123")), Is.EqualTo("123"));
				Assert.That(conn.Execute<string>($"SELECT {param}", DataParameter.NChar("p", "123")), Is.EqualTo("123"));
				Assert.That(conn.Execute<string>($"SELECT {param}", DataParameter.NVarChar("p", "123")), Is.EqualTo("123"));
				Assert.That(conn.Execute<string>($"SELECT {param}", DataParameter.NText("p", "123")), Is.EqualTo("123"));
				Assert.That(conn.Execute<string>($"SELECT {param}", DataParameter.Create("p", "123")), Is.EqualTo("123"));
			}

			if (isODBC) // ODBC provider doesn't return type for NULL value
				Assert.That(conn.Execute<string>($"SELECT CVar({param})", DataParameter.Create("p", (string?)null)), Is.Null);
			else
				Assert.That(conn.Execute<string>($"SELECT {param}", DataParameter.Create("p", (string?)null)), Is.Null);

			Assert.That(conn.Execute<string>($"SELECT {param}", new DataParameter { Name = "p", Value = "1" }), Is.EqualTo("1"));
		}

		[Test]
		public void TestBinary([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			var isODBC = context.Contains("Odbc");
			var param = isODBC ? "?" : "@p";

			var arr1 = new byte[] { 48, 57 };
			using var conn = GetDataContext(context);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<byte[]>($"SELECT {param}", DataParameter.Binary("p", arr1)), Is.EqualTo(arr1));
				Assert.That(conn.Execute<byte[]>($"SELECT {param}", DataParameter.VarBinary("p", arr1)), Is.EqualTo(arr1));
				Assert.That(conn.Execute<byte[]>($"SELECT {param}", DataParameter.Create("p", arr1)), Is.EqualTo(arr1));
			}

			if (isODBC) // ODBC provider doesn't return type for NULL value
				Assert.That(conn.Execute<byte[]>($"SELECT CVar({param})", DataParameter.VarBinary("p", null)), Is.Null);
			else
				Assert.That(conn.Execute<byte[]>($"SELECT {param}", DataParameter.VarBinary("p", null)), Is.Null);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<byte[]>($"SELECT {param}", DataParameter.VarBinary("p", Array.Empty<byte>())), Is.EqualTo(Array.Empty<byte>()));
				Assert.That(conn.Execute<byte[]>($"SELECT {param}", DataParameter.Image("p", Array.Empty<byte>())), Is.EqualTo(Array.Empty<byte>()));
				Assert.That(conn.Execute<byte[]>($"SELECT {param}", new DataParameter { Name = "p", Value = arr1 }), Is.EqualTo(arr1));
				Assert.That(conn.Execute<byte[]>($"SELECT {param}", DataParameter.Create("p", new Binary(arr1))), Is.EqualTo(arr1));
				Assert.That(conn.Execute<byte[]>($"SELECT {param}", new DataParameter("p", new Binary(arr1))), Is.EqualTo(arr1));
			}
		}

		[Test]
		public void TestGuid([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			var param = context.Contains("Odbc") ? "?" : "@p";

			using var conn = GetDataContext(context);
			var guid = TestData.Guid1;
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<Guid>($"SELECT {param}", DataParameter.Create("p", guid)), Is.EqualTo(guid));
				Assert.That(conn.Execute<Guid>($"SELECT {param}", new DataParameter { Name = "p", Value = guid }), Is.EqualTo(guid));
			}
		}

		[Test]
		public void TestSqlVariant([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			var isODBC = context.Contains("Odbc");
			var param = isODBC ? "?" : "@p";

			using var conn = GetDataContext(context);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<object>("SELECT CVar(1)"), Is.EqualTo("1"));
				Assert.That(conn.Execute<int>("SELECT CVar(1)"), Is.EqualTo(1));
				Assert.That(conn.Execute<int?>("SELECT CVar(1)"), Is.EqualTo(1));
				Assert.That(conn.Execute<string>("SELECT CVar(1)"), Is.EqualTo("1"));
			}

			// ODBC doesn't have variant type and maps it to Binary
			if (!isODBC)
				Assert.That(conn.Execute<string>($"SELECT {param}", DataParameter.Variant("p", 1)), Is.EqualTo("1"));
		}

		[Test]
		public void TestXml([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			var param = context.Contains("Odbc") ? "?" : "@p";

			using var conn = GetDataContext(context);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<string>("SELECT '<xml/>'"), Is.EqualTo("<xml/>"));
				Assert.That(conn.Execute<XDocument>("SELECT '<xml/>'").ToString(), Is.EqualTo("<xml />"));
				Assert.That(conn.Execute<XmlDocument>("SELECT '<xml/>'").InnerXml, Is.EqualTo("<xml />"));
			}

			var xdoc = XDocument.Parse("<xml/>");
			var xml = Convert<string, XmlDocument>.Lambda("<xml/>");
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<string>($"SELECT {param}", DataParameter.Xml("p", "<xml/>")), Is.EqualTo("<xml/>"));
				Assert.That(conn.Execute<XDocument>($"SELECT {param}", DataParameter.Xml("p", xdoc)).ToString(), Is.EqualTo("<xml />"));
				Assert.That(conn.Execute<XmlDocument>($"SELECT {param}", DataParameter.Xml("p", xml)).InnerXml, Is.EqualTo("<xml />"));
				Assert.That(conn.Execute<XDocument>($"SELECT {param}", new DataParameter("p", xdoc)).ToString(), Is.EqualTo("<xml />"));
				Assert.That(conn.Execute<XDocument>($"SELECT {param}", new DataParameter("p", xml)).ToString(), Is.EqualTo("<xml />"));
			}
		}

		enum TestEnum
		{
			[MapValue("A")] AA,
			[MapValue("B")] BB,
		}

		[Test]
		public void TestEnum1([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			using var conn = GetDataContext(context);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<TestEnum>("SELECT 'A'"), Is.EqualTo(TestEnum.AA));
				Assert.That(conn.Execute<TestEnum?>("SELECT 'A'"), Is.EqualTo(TestEnum.AA));
				Assert.That(conn.Execute<TestEnum>("SELECT 'B'"), Is.EqualTo(TestEnum.BB));
				Assert.That(conn.Execute<TestEnum?>("SELECT 'B'"), Is.EqualTo(TestEnum.BB));
			}
		}

		[Test]
		public void TestEnum2([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			var param = context.Contains("Odbc") ? "?" : "@p";

			using var conn = GetDataContext(context);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Query<string>($"SELECT {param}", new { p = TestEnum.AA }).First(), Is.EqualTo("A"));
				Assert.That(conn.Query<string>($"SELECT {param}", new { p = (TestEnum?)TestEnum.BB }).First(), Is.EqualTo("B"));
				Assert.That(conn.Query<string>($"SELECT {param}", new { p = ConvertTo<string>.From((TestEnum?)TestEnum.AA) }).First(), Is.EqualTo("A"));
				Assert.That(conn.Query<string>($"SELECT {param}", new { p = ConvertTo<string>.From(TestEnum.AA) }).First(), Is.EqualTo("A"));
				Assert.That(conn.Query<string>($"SELECT {param}", new { p = conn.MappingSchema.GetConverter<TestEnum?, string>()!(TestEnum.AA) }).First(), Is.EqualTo("A"));
			}
		}

		[Table(Name = "CreateTableTest", Schema = "IgnoreSchema", Database = "TestDatabase")]
		public class CreateTableTest
		{
			[PrimaryKey, Identity]
			public int Id;
		}

		// The two OLE DB contexts this runs for do not share a file: AccessTools.CreateDatabase appends
		// .mdb for Jet and .accdb for ACE, and DropDatabase removes the matching extension. So there is no
		// filename clash to serialize against, despite what the NonParallelizable here used to claim. The
		// remaining question is whether concurrent ADOX create/drop conflicts inside the ACE and Jet
		// engines, which share one engine core - if the Access legs go red here, that is the reason.
		[Test]
		public void CreateDatabase([IncludeDataSources(TestProvName.AllAccessOleDb)] string context)
		{
			var cs = DataConnection.GetConnectionString(context);
			AccessVersion version;
			string providerName;

			string expectedName;
			string? expectedExtension = null;
			if (cs.Contains("Microsoft.Jet.OLEDB.4.0"))
			{
				version = AccessVersion.Jet;
				providerName = "Microsoft.Jet.OLEDB.4.0";
				expectedName = "TestDatabase.mdb";
			}
			else
			{
				version = AccessVersion.Ace;
				providerName = "Microsoft.ACE.OLEDB.12.0";
				expectedName = "TestDatabase.accdb";
				expectedExtension = ".accdb";
			}

			AccessTools.CreateDatabase("TestDatabase", deleteIfExists: true, version: version);
			Assert.That(File.Exists(expectedName), Is.True);

			var connectionString = $"Provider={providerName};Data Source={expectedName};Locale Identifier=1033;Persist Security Info=True";
			using (var db = new DataConnection(new DataOptions().UseConnectionString(AccessTools.GetDataProvider(version, AccessProvider.AutoDetect, connectionString), connectionString)))
			{
				db.CreateTable<SqlCeTests.CreateTableTest>();
				db.DropTable<SqlCeTests.CreateTableTest>();
			}

			AccessTools.DropDatabase("TestDatabase", expectedExtension);
			Assert.That(File.Exists(expectedName), Is.False);
		}

		// one file per context and format: the two LibRed configurations run in parallel lanes
		[Test]
		public void CreateDatabaseLibRed([IncludeDataSources(TestProvName.AllAccessLibRed)] string context, [Values] AccessVersion version)
		{
			var name             = $"TestDatabase.{context}.{version}";
			var extension        = version == AccessVersion.Ace ? ".accdb" : ".mdb";
			var provider         = AccessTools.GetDataProvider(provider: AccessProvider.LibRed);
			var options          = new DataOptions()
				.UseConnectionString(provider, $"Data Source={name}{extension}");

			AccessTools.CreateDatabase(name, AccessProvider.LibRed, deleteIfExists: true, version: version);
			File.Exists(name + extension)
				.ShouldBeTrue();

			using (var db = new DataConnection(options))
				db.CreateTable<SqlCeTests.CreateTableTest>();

			// without deleteIfExists the file is kept, table included
			AccessTools.CreateDatabase(name, AccessProvider.LibRed, version: version);

			using (var db = new DataConnection(options))
				db.DropTable<SqlCeTests.CreateTableTest>();

			using (var db = new DataConnection(options))
				db.CreateTable<SqlCeTests.CreateTableTest>();

			// with deleteIfExists an existing file is replaced, so the table can be created again
			AccessTools.CreateDatabase(name, AccessProvider.LibRed, deleteIfExists: true, version: version);

			using (var db = new DataConnection(options))
			{
				db.CreateTable<SqlCeTests.CreateTableTest>();
				db.DropTable<SqlCeTests.CreateTableTest>();
			}

			AccessTools.DropDatabase(name, AccessProvider.LibRed, extension);
			File.Exists(name + extension)
				.ShouldBeFalse();
		}

		// the factory a .config <dataProvider> entry names; it is internal, so it is reached by name as a configuration
		// would. Limited to the LibRed contexts, the only ones where LibRed.Ado is referenced
		[Test]
		public void FactoryResolvesAssemblyName([IncludeDataSources(TestProvName.AllAccessLibRed)] string context)
		{
			var factory = (IDataProviderFactory)Activator.CreateInstance(typeof(AccessTools).Assembly.GetType("LinqToDB.DataProvider.Access.AccessFactory", true)!, nonPublic: true)!;

			string Resolve(string assemblyName) => factory
				.GetDataProvider([new NamedValue { Name = "assemblyName", Value = assemblyName }, new NamedValue { Name = "version", Value = "ACE" }])
				.Name;

			Resolve("LibRed.Ado")
				.ShouldBe(ProviderName.AccessLibRed);
			Resolve("System.Data.Odbc")
				.ShouldBe(ProviderName.AccessAceOdbc);

			// OLE DB exists on Windows only
			if (OperatingSystem.IsWindows())
				Resolve("System.Data.OleDb")
					.ShouldBe(ProviderName.AccessAceOleDb);
		}

		// LibRed has a single data provider, so UseAccess must not open a connection to probe for a version, whether
		// LibRed is passed to UseAccess or resolved from the provider name
		[Test]
		public void UseAccessLibRed([IncludeDataSources(TestProvName.AllAccessLibRed)] string context, [Values] bool accdb, [Values] bool byProviderName)
		{
			// a file of its own: the detector caches its probe per connection string
			var name             = $"UseAccessLibRed.{context}.{(accdb ? "Ace" : "Jet")}.{(byProviderName ? "Name" : "Argument")}";
			var extension        = accdb ? ".accdb" : ".mdb";
			var connectionString = $"Data Source={name}{extension}";
			var opens            = 0;

			AccessTools.CreateDatabase(name, AccessProvider.LibRed, deleteIfExists: true, version: accdb ? AccessVersion.Ace : AccessVersion.Jet);

			try
			{
				var options = byProviderName
					? new DataOptions()
						.UseConnectionString(ProviderName.AccessLibRed, connectionString)
						.UseAccess(o => o)
					: new DataOptions()
						.UseAccess(connectionString, AccessProvider.LibRed);

				// the callback sees the detector's probe connection as well as the DataConnection's own
				options = options.UseBeforeConnectionOpened(_ => opens++);

				using (var db = new DataConnection(options))
				{
					db.DataProvider.Name
						.ShouldBe(ProviderName.AccessLibRed);
					db.Execute<int>("SELECT 1")
						.ShouldBe(1);
				}

				opens
					.ShouldBe(1);
			}
			finally
			{
				AccessTools.DropDatabase(name, AccessProvider.LibRed, extension);
			}
		}

		[Test]
		public void BulkCopyLinqTypes([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			foreach (var bulkCopyType in new[] { BulkCopyType.MultipleRows, BulkCopyType.ProviderSpecific })
			{
				using var db = GetDataContext(context);
				try
				{
					db.BulkCopy(
						new BulkCopyOptions { BulkCopyType = bulkCopyType },
						Enumerable.Range(0, 10).Select(n =>
							new LinqDataTypes
							{
								ID = 4000 + n,
								MoneyValue = 1000m + n,
								DateTimeValue = new DateTime(2001, 1, 11, 1, 11, 21, 100),
								BoolValue = true,
								GuidValue = TestData.SequentialGuid(n),
								SmallIntValue = (short)n
							}
						));
				}
				finally
				{
					db.GetTable<LinqDataTypes>().Delete(p => p.ID >= 4000);
				}
			}
		}

		[Test]
		public async Task BulkCopyLinqTypesAsync([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			foreach (var bulkCopyType in new[] { BulkCopyType.MultipleRows, BulkCopyType.ProviderSpecific })
			{
				using var db = GetDataContext(context);
				try
				{
					await db.BulkCopyAsync(
						new BulkCopyOptions { BulkCopyType = bulkCopyType },
						Enumerable.Range(0, 10).Select(n =>
							new LinqDataTypes
							{
								ID = 4000 + n,
								MoneyValue = 1000m + n,
								DateTimeValue = new DateTime(2001, 1, 11, 1, 11, 21, 100),
								BoolValue = true,
								GuidValue = TestData.SequentialGuid(n),
								SmallIntValue = (short)n
							}
						));
				}
				finally
				{
					db.GetTable<LinqDataTypes>().Delete(p => p.ID >= 4000);
				}
			}
		}

		[Test]
		[Explicit("Long running test. Run explicitly.")]
		//		[Timeout(60000)]
		public void DataConnectionTest([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			var cs = DataConnection.GetConnectionString(context);

			for (var i = 0; i < 1000; i++)
			{
				using var db = AccessTools.CreateDataConnection(cs);
				var list = db.GetTable<Person>().Where(p => p.ID > 0).ToList();
			}
		}

		public class DateTable
		{
			[Column] public int      ID   { get; set; }
			[Column] public DateTime Date { get; set; }
		}

		[Test]
		public void TestZeroDate([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<DateTable>();
			table.Insert(() => new DateTable() { ID = 1, Date = new DateTime(1899, 12, 29) });
			table.Insert(() => new DateTable() { ID = 2, Date = new DateTime(1899, 12, 30) });
			table.Insert(() => new DateTable() { ID = 3, Date = new DateTime(1899, 12, 31) });
			table.Insert(() => new DateTable() { ID = 4, Date = new DateTime(1900, 1, 1) });

			var res = table.OrderBy(_ => _.ID).ToArray();

			Assert.That(res, Has.Length.EqualTo(4));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].ID, Is.EqualTo(1));
				Assert.That(res[0].Date, Is.EqualTo(new DateTime(1899, 12, 29)));
				Assert.That(res[1].ID, Is.EqualTo(2));
				Assert.That(res[1].Date, Is.EqualTo(new DateTime(1899, 12, 30)));
				Assert.That(res[2].ID, Is.EqualTo(3));
				Assert.That(res[2].Date, Is.EqualTo(new DateTime(1899, 12, 31)));
				Assert.That(res[3].ID, Is.EqualTo(4));
				Assert.That(res[3].Date, Is.EqualTo(new DateTime(1900, 1, 1)));
			}
		}

		[Table]
		sealed class DateTimeOffsetAsDateTimeRow
		{
			[Column, PrimaryKey]                   public int            Id    { get; set; }
			[Column(DataType = DataType.DateTime)] public DateTimeOffset Value { get; set; }
		}

		[ActiveIssue(6360, Configuration = TestProvName.AllAccess, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1]{1}but was",
			Details = "DateTimeOffset parameters bind dto.DateTime, so one instant with two offsets stores two values; measured on Access.Ace.OleDb")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6360")]
		// Access: DateTimeOffset parameters bind dto.DateTime and drop the offset; SQL CE, the issue's other provider, is covered in SqlCeTests; no control
		public void DateTimeOffsetSameInstantDifferentOffsetsStoreSameValue([IncludeDataSources(true, TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<DateTimeOffsetAsDateTimeRow>();

			// the same instant (09:00 UTC) written with two different offsets
			db.Insert(new DateTimeOffsetAsDateTimeRow { Id = 1, Value = new DateTimeOffset(2026, 1, 1, 23, 0, 0, TimeSpan.FromHours(14)) });
			db.Insert(new DateTimeOffsetAsDateTimeRow { Id = 2, Value = new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero) });

			var query =
				from a in table
				from b in table
				where a.Id == 1 && b.Id == 2 && a.Value == b.Value
				select a.Id;

			var ids = query.ToList();

			ids.ShouldBe([1]);
		}

		[ActiveIssue(6360, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1]{1}but was", Details = "The literal keeps the clock reading and drops the offset; measured on Access.Ace.OleDb and Access.LibRed")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6360")]
		// Access: the DateTimeOffset literal drops the offset (DateTime) while a stored value of the same instant must compare equal; no control
		public void DateTimeOffsetLiteralOfSameInstantMatchesStoredValue([IncludeDataSources(true, TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<DateTimeOffsetAsDateTimeRow>();

			// 23:00 at +14:00 is the instant 09:00 UTC; the 14-hour offset is far from any usual host offset, so any
			// convention that drops the offset without converting stores a different clock reading
			db.Insert(new DateTimeOffsetAsDateTimeRow { Id = 1, Value = new DateTimeOffset(2026, 1, 1, 23, 0, 0, TimeSpan.FromHours(14)) });

			var sameInstant = new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);

			db.InlineParameters = true;

			var ids = table
				.Where(r => r.Value == sameInstant)
				.Select(r => r.Id)
				.ToList();

			ids.ShouldBe([1]);
		}

		[Test]
		public void TestParametersWrapping(
			[IncludeDataSources(TestProvName.AllAccessOdbc)] string context,
			[Values] bool hasDistinct,
			[Values] bool hasFrom,
			[Values] bool hasValue,
			[Values] bool isParameter)
		{
			var needsWrap = hasDistinct && hasFrom
				// should be parameter or NULL literal
				&& (isParameter || !hasValue);

			using var db = GetDataConnection(context);

			int? value = hasValue ? 5 : null;

			if (hasFrom)
			{
				var query = isParameter
					? db.Person.Select(r => new { Value = value })
					: hasValue
						? db.Person.Select(r => new { Value = (int?)5 })
						: db.Person.Select(r => new { Value = (int?)null });

				if (hasDistinct)
					query = query.Distinct();

				query.ToList();

				if (isParameter)
					Assert.That(db.LastQuery, needsWrap ? Does.Contain("CVar") : Does.Not.Contain("CVar"));
				else
					Assert.That(db.LastQuery, needsWrap ? Does.Contain("IIF(False") : Does.Not.Contain("IIF(False"));
			}
			else
			{
				// all those should pass as we don't have FROM clause
				if (!hasDistinct)
				{
					db.Select(() => new { Value = value });

					Assert.That(db.LastQuery, Does.Not.Contain("CVar"));
				}
				else if (isParameter)
				{
					db.ExecuteReader("SELECT DISTINCT ?", new DataParameter() { Value = value });
					db.ExecuteReader("SELECT DISTINCT CVar(?)", new DataParameter() { Value = value });
				}
				else if (hasValue)
				{
					db.ExecuteReader("SELECT DISTINCT 3");
					db.ExecuteReader("SELECT DISTINCT CVar(3)");

				}
				else
				{
					db.ExecuteReader("SELECT DISTINCT NULL");
					db.ExecuteReader("SELECT DISTINCT CVar(NULL)");
				}
			}
		}

		public class CtqResultModel
		{
			[Column, PrimaryKey, Identity]
			public int ResultId { get; set; }

			[Column, NotNull]
			public int DefinitionId { get; set; }

			[Association(ThisKey = nameof(DefinitionId), OtherKey = nameof(CtqDefinitionModel.DefinitionId), CanBeNull = false)]
			public CtqDefinitionModel Definition { get; set; } = null!;
		}

		public class CtqDefinitionModel
		{
			[Column, PrimaryKey, Identity]
			public int DefinitionId { get; set; }

			[Column, NotNull]
			public int SetId { get; set; }

			[Association(ThisKey = nameof(SetId), OtherKey = nameof(CtqSetModel.SetId), CanBeNull = true)]
			public CtqSetModel? Set { get; set; }
		}

		public class CtqSetModel
		{
			[Column, PrimaryKey, Identity]
			public int SetId { get; set; }

			[Column, NotNull]
			public int SectorId { get; set; }

			[Association(ThisKey = nameof(SectorId), OtherKey = nameof(FtqSectorModel.Id), CanBeNull = false)]
			public FtqSectorModel Sector { get; set; } = null!;
		}

		public class FtqSectorModel
		{
			[Column, PrimaryKey, Identity]
			public int Id { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1906")]
		public void LoadWithNestedInnerJoinInsideLeftJoin([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<CtqResultModel>())
			using (db.CreateLocalTable<CtqDefinitionModel>())
			using (db.CreateLocalTable<CtqSetModel>())
			using (db.CreateLocalTable<FtqSectorModel>())
			{
				db.GetTable<CtqResultModel>()
					.LoadWith(f => f.Definition.Set!.Sector)
					.ToList();
			}
		}

		// use characters from https://learn.microsoft.com/en-us/office/troubleshoot/access/error-using-special-characters
		// Split three ways by what Access actually does with each identifier: a gate cannot target a ValueSource
		// argument, and one gate over all 33 marked the 21 that work as failing.
		private static readonly string[] _identifiers =
		[
			"char >",
			"char <",
			"char *",
			"char :",
			"char ^",
			"char +",
			"char \\",
			"char /",
			"char =",
			"char &",
			"char '",
			"char \"",
			"char @",
			"char #",
			"char %",
			"char $",
			"char ;",
			"char }",
			"char -",
			"char ~",
			"char |",
		];

		private static readonly string[] _identifiersRejected =
		[
			" leading_space",
			"char `",
			"char !",
			"char .",
			"char ]",
			"char [",
			"char \r",
			"char \t",
			"char \b",
			"char \n",
		];

		// These two divide the drivers: OleDb accepts both, ODBC rejects 'char ?' by name and reads 'char {'
		// back as something else.
		private static readonly string[] _identifiersRejectedByOdbc =
		[
			"char ?",
			"char {",
		];

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3893")]
		public void SpecialCharactersInColumnName([IncludeDataSources(TestProvName.AllAccess)] string context, [ValueSource(nameof(_identifiers))] string columName)
		{
			SpecialCharactersInColumnNameCore(context, columName);
		}

		[ActiveIssue(3893, Details = "no-declaration: Access rejects these outright, but not uniformly enough to declare: most give \"'<name>' is not a valid name\" through both drivers, while the control characters produce 'Syntax error in field definition' and one an ODBC 'COUNT field incorrect'. LibRed raises an ArgumentException naming the column, except for the brackets, which its lexer refuses outright.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3893")]
		public void SpecialCharactersInColumnName_Rejected([IncludeDataSources(TestProvName.AllAccess)] string context, [ValueSource(nameof(_identifiersRejected))] string columName)
		{
			SpecialCharactersInColumnNameCore(context, columName);
		}

		[ActiveIssue(3893, Configuration = TestProvName.AllAccessOdbc,
			Details = "no-declaration: the two arms fail differently and neither can be targeted by argument: 'char ?' is rejected by name, while 'char {' is created and then read back under a different name, so it fails the assertion rather than throwing. OleDb accepts both, which is why this is scoped to the ODBC driver - both of them, Jet as well as ACE.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3893")]
		public void SpecialCharactersInColumnName_RejectedByOdbc([IncludeDataSources(TestProvName.AllAccess)] string context, [ValueSource(nameof(_identifiersRejectedByOdbc))] string columName)
		{
			SpecialCharactersInColumnNameCore(context, columName);
		}

		void SpecialCharactersInColumnNameCore(string context, string columName)
		{
			var builder = new FluentMappingBuilder(new MappingSchema())
				.Entity<SpecialCharColumnNameTable>()
					.Property(x => x.Id)
					.HasColumnName(columName)
				.Build();

			using var db = GetDataConnection(context, builder.MappingSchema);

			using var tb = db.CreateLocalTable<SpecialCharColumnNameTable>();

			var schema = db.DataProvider.GetSchemaProvider().GetSchema(db);
			var table = schema.Tables.Single(t => t.TableName == nameof(SpecialCharColumnNameTable));
			var column = table.Columns.Single();

			Assert.That(column.ColumnName, Is.EqualTo(columName));
		}

		[Table]
		sealed class SpecialCharColumnNameTable
		{
			public int Id { get; set; }
		}

		#region Type Convert With Null

		[Table("AllTypes")]
		public class AllTypesTable
		{
			// nullable in db with null values
			[Column("datetimeDataType")] public DateTime? DateTime { get; set; }
		}

		[Test]
		public void TestConvertToDate_Nullable([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);

			db.GetTable<AllTypesTable>().Select(r => Sql.AsSql(r.DateTime!.Value.Date)).ToArray();
		}

		[Test]
		public void TestConvertToDate_WithNull([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.GetTable<AllTypesTable>()
				.Select(r => Sql.AsSql(Sql.AsNotNull(r.DateTime!.Value).Date));

			// the Microsoft drivers reject DateValue over the NULL row; LibRed evaluates it
			if (context.IsAnyOf(TestProvName.AllAccessLibRed))
				query
					.ToArray()
					.ShouldNotBeEmpty();
			else
				Assert.That(() => query.ToArray(), Throws.Exception);
		}

		#endregion

		[Table("BoolAsIntegerTable")]
		sealed class BoolAsIntegerTable
		{
			[PrimaryKey                       ] public int  Id        { get; set; }
			[Column(DataType = DataType.Byte) ] public bool ByteFlag  { get; set; }
			[Column(DataType = DataType.Int16)] public bool Int16Flag { get; set; }
			[Column(DataType = DataType.Int32)] public bool Int32Flag { get; set; }
		}

		[Table("BoolAsIntegerTable")]
		sealed class BoolAsIntegerRawTable
		{
			[PrimaryKey] public int   Id        { get; set; }
			[Column    ] public byte  ByteFlag  { get; set; }
			[Column    ] public short Int16Flag { get; set; }
			[Column    ] public int   Int32Flag { get; set; }
		}

		// True is -1 in Access SQL, but a bool bound to an integer column is stored as 1 by every driver, so a parameter
		// compare against it finds the row
		[Test]
		public void BoolStoredAsInteger([IncludeDataSources(true, TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<BoolAsIntegerTable>();

			db.Insert(new BoolAsIntegerTable { Id = 1, ByteFlag = true,  Int16Flag = true,  Int32Flag = true  });
			db.Insert(new BoolAsIntegerTable { Id = 2, ByteFlag = false, Int16Flag = false, Int32Flag = false });

			db.GetTable<BoolAsIntegerRawTable>()
				.OrderBy(r => r.Id)
				.ToArray()
				.Select(r => (r.Id, r.ByteFlag, r.Int16Flag, r.Int32Flag))
				.ToArray()
				.ShouldBe([(1, (byte)1, (short)1, 1), (2, (byte)0, (short)0, 0)]);

			table
				.OrderBy(r => r.Id)
				.ToArray()
				.Select(r => (r.Id, r.ByteFlag, r.Int16Flag, r.Int32Flag))
				.ToArray()
				.ShouldBe([(1, true, true, true), (2, false, false, false)]);

			var flag = true;

			table
				.Where(r => r.ByteFlag == flag)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			table
				.Where(r => r.Int16Flag == flag)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			table
				.Where(r => r.Int32Flag == flag)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);
		}

		[Table]
		sealed class LongTextTable
		{
			[PrimaryKey                       ] public int     Id    { get; set; }
			[Column(DataType = DataType.NText)] public string? Value { get; set; }
		}

		[Table]
		sealed class LongAnsiTextTable
		{
			[PrimaryKey                      ] public int     Id    { get; set; }
			[Column(DataType = DataType.Text)] public string? Value { get; set; }
		}

		// past the 255 characters a Text parameter can carry; the second row shares the first 300 characters, so '='
		// has to compare the whole memo value, not a prefix
		[Test]
		public void LongTextParameter([IncludeDataSources(true, TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<LongTextTable>();

			var value = new string('x', 1000);
			var other = new string('x', 300) + new string('y', 700);

			db.Insert(new LongTextTable { Id = 1, Value = value });
			db.Insert(new LongTextTable { Id = 2, Value = other });

			table
				.Single(r => r.Id == 1)
				.Value
				.ShouldBe(value);

			table
				.Where(r => r.Value == value)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);
		}

		[Test]
		public void LongAnsiTextParameter([IncludeDataSources(true, TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<LongAnsiTextTable>();

			var value = new string('x', 1000);
			var other = new string('x', 300) + new string('y', 700);

			db.Insert(new LongAnsiTextTable { Id = 1, Value = value });
			db.Insert(new LongAnsiTextTable { Id = 2, Value = other });

			table
				.Single(r => r.Id == 1)
				.Value
				.ShouldBe(value);

			table
				.Where(r => r.Value == value)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db.LINQPad/issues/10")]
		public void AccessOleDbSchemaRepeatedCallKeepsConnectionUsable([IncludeDataSources(ProviderName.AccessAceOleDb)] string context)
		{
			var cs = DataConnection.GetConnectionString(context);
			using var db = new DataConnection(new DataOptions().UseConnectionString(AccessTools.GetDataProvider(provider: AccessProvider.OleDb, connectionString: cs), "Provider=Microsoft.ACE.OLEDB.12.0;Data Source=Database\\issue_10_linqpad.accdb;"));
			var schemaProvider = db.DataProvider.GetSchemaProvider();

			// call twice to ensure connection is still in good shape after call
			var schema = schemaProvider.GetSchema(db);
			schema = schemaProvider.GetSchema(db);

			// and query known table to be completely sure connection is not broken
			db.Execute("SELECT * FROM CLONECODE");

			// all returned primary keys are defined on system/access tables
			Assert.That(schema.Tables.Any(t => t.Columns.Any(c => c.IsPrimaryKey)), Is.True);
		}

		[Test(Description = "https://github.com/linq2db/linq2db.LINQPad/issues/10")]
		public void AccessOdbcSchemaRepeatedCallKeepsConnectionUsable([IncludeDataSources(ProviderName.AccessAceOdbc)] string context)
		{
			var cs = DataConnection.GetConnectionString(context);
			using var db = new DataConnection(new DataOptions().UseConnectionString(AccessTools.GetDataProvider(provider: AccessProvider.ODBC, connectionString: cs), "Driver={Microsoft Access Driver (*.mdb, *.accdb)};Dbq=Database\\issue_10_linqpad.accdb;"));
			var schemaProvider = db.DataProvider.GetSchemaProvider();

			// call twice to ensure connection is still in good shape after call
			var schema = schemaProvider.GetSchema(db);
			schema = schemaProvider.GetSchema(db);

			// and query known table to be completely sure connection is not broken
			db.Execute("SELECT * FROM CLONECODE");

			// PKs not available from ODBC
			// all returned primary keys are defined on system/access tables
			// Assert.True(schema.Tables.Any(t => t.Columns.Any(c => c.IsPrimaryKey)));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1164")]
		public void AccessOleDbSchemaLoadsForUserDatabase([IncludeDataSources(TestProvName.AllAccessOleDb)] string context)
		{
			var cs = DataConnection.GetConnectionString(context).Replace("TestData", "issue_1164");

			using var db = new DataConnection(new DataOptions().UseConnectionString(AccessTools.GetDataProvider(provider: AccessProvider.OleDb, connectionString: cs), cs));
			var schemaProvider = db.DataProvider.GetSchemaProvider();

			var schema = schemaProvider.GetSchema(db);

			Assert.That(schema, Is.Not.Null);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1164")]
		public void AccessOdbcSchemaLoadsForUserDatabase([IncludeDataSources(TestProvName.AllAccessOdbc)] string context)
		{
			var cs = DataConnection.GetConnectionString(context).Replace("TestData.ODBC", "issue_1164");
			using var db = new DataConnection(new DataOptions().UseConnectionString(AccessTools.GetDataProvider(provider: AccessProvider.ODBC, connectionString: cs), cs));
			var schemaProvider = db.DataProvider.GetSchemaProvider();

			var schema = schemaProvider.GetSchema(db);

			Assert.That(schema, Is.Not.Null);
		}

		static void CheckFalseCasts(string? sql, int expectedCasts)
		{
			var parts = sql!.Split(["CBool(False)"], StringSplitOptions.None);

			parts.Length.ShouldBe(expectedCasts + 1);
		}

		static void CheckFalseCasts<T>(IQueryable<T> query, int expectedCasts, params T[] expected)
		{
			var sql  = query.ToSqlQuery().Sql;
			var rows = query.ToArray();

			CheckFalseCasts(sql, expectedCasts);
			rows.ShouldBe(expected);
		}

		// Jet and ACE misread a DISTINCT list with a constant zero and a constant False. LibRed does not.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6955")]
		public void DistinctFalseBesideZeroIsCast([IncludeDataSources(true, TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);

			var casts = context.IsAnyOf(TestProvName.AllNativeAccess) ? 1 : 0;

			CheckFalseCasts(
				db.Parent
					.Select(p => new { B = false, A = 0 })
					.Distinct(),
				casts,
				new { B = false, A = 0 });

			CheckFalseCasts(
				db.Parent
					.Select(p => new { B = false, A = 0 })
					.Take(2)
					.Distinct(),
				casts,
				new { B = false, A = 0 });

			CheckFalseCasts(
				db.Parent
					.Select(p => new { B = (bool?)false, A = 0 })
					.Take(2)
					.Distinct(),
				casts,
				new { B = (bool?)false, A = 0 });
		}

		// Access-only: the cast works around a Jet / ACE defect.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6955")]
		public void DistinctFalseBesideZeroIsCastInLeftJoin([IncludeDataSources(true, TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);

			var falses = db.Parent
				.Select(x => new { x.ParentID, Value = false })
				.Take(2);

			var query =
				(
					from p in db.Parent
					from s in falses.LeftJoin(x => x.ParentID == p.ParentID)
					select new { A = 0, B = s.Value }
				)
				.Distinct();

			var sql = query.ToSqlQuery().Sql;

			CheckFalseCasts(sql, context.IsAnyOf(TestProvName.AllNativeAccess) ? 1 : 0);

			// LibRed reads NULL, not False, for an unmatched row, so it returns two rows
			query
				.ToArray()
				.Distinct()
				.ShouldBe([new { A = 0, B = false }]);
		}

		// Access-only: the cast works around a Jet / ACE defect, and these lists do not trigger it.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6955")]
		public void DistinctFalseWithoutConstantZeroIsNotCast([IncludeDataSources(true, TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);

			var zero = 0;
			var no   = false;

			CheckFalseCasts(
				db.Parent
					.Select(p => new { A = 1, B = false })
					.Distinct(),
				0,
				new { A = 1, B = false });

			CheckFalseCasts(
				db.Parent
					.Select(p => new { A = 0, B = true })
					.Distinct(),
				0,
				new { A = 0, B = true });

			CheckFalseCasts(
				db.Parent
					.Where(p => p.ParentID == 1)
					.Select(p => new { A = 0, B = false }),
				0,
				new { A = 0, B = false });

			CheckFalseCasts(
				db.Parent
					.Select(p => new { A = zero, B = false })
					.Distinct(),
				0,
				new { A = 0, B = false });

			CheckFalseCasts(
				db.Parent
					.Select(p => new { A = 0, B = no })
					.Distinct(),
				0,
				new { A = 0, B = false });
		}

		// Access-only: set operations cast the constant already, so the workaround must not add a second cast.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6955")]
		public void DistinctFalseOfSetOperationIsCastOnce([IncludeDataSources(true, TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Select(p => new { A = 0, B = false })
				.Concat(db.Parent.Select(p => new { A = 0, B = false }))
				.Distinct();

			CheckFalseCasts(query, 2, new { A = 0, B = false });

			// here the DISTINCT list reads the cast itself
			var source = db.Parent
				.Select(p => new { A = 0, B = false })
				.Distinct();

			CheckFalseCasts(source.Concat(source), 2, new { A = 0, B = false }, new { A = 0, B = false });
		}

		[Table]
		sealed class DistinctConstantsTable
		{
			[PrimaryKey] public int  Id { get; set; }
			[Column]     public int  A  { get; set; }
			[Column]     public bool B  { get; set; }
		}

		// Access-only: these queries work on Jet / ACE without the cast and must keep their rows with it.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6955")]
		public void DistinctFalseBesideZeroReadByOtherQuery([IncludeDataSources(true, TestProvName.AllAccess)] string context)
		{
			using var db     = GetDataContext(context);
			using var target = db.CreateLocalTable<DistinctConstantsTable>();

			var casts  = context.IsAnyOf(TestProvName.AllNativeAccess) ? 1 : 0;
			var source = db.Parent
				.Where(p => p.ParentID <= 2)
				.Select(p => new { Id = p.ParentID, A = 0, B = false });

			source
				.Distinct()
				.Count()
				.ShouldBe(2);

			CheckLastQuery();

			source
				.Distinct()
				.Insert(target, r => new DistinctConstantsTable { Id = r.Id, A = r.A, B = r.B })
				.ShouldBe(2);

			CheckLastQuery();

			target
				.OrderBy(r => r.Id)
				.Select(r => new { r.Id, r.A, r.B })
				.ToArray()
				.ShouldBe([new { Id = 1, A = 0, B = false }, new { Id = 2, A = 0, B = false }]);

			// the ORDER BY key is a second column of the sub-query
			CheckFalseCasts(
				source
					.Take(2)
					.Distinct()
					.OrderBy(r => r.B)
					.ThenBy(r => r.Id),
				casts * 2,
				new { Id = 1, A = 0, B = false },
				new { Id = 2, A = 0, B = false });

			// a remote context does not expose the SQL of its last command
			void CheckLastQuery()
			{
				if (db is DataConnection dc)
					CheckFalseCasts(dc.LastQuery, casts);
			}
		}
	}
}
