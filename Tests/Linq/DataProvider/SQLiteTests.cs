using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

using LinqToDB;
using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.Internal.DataProvider.SQLite;
using LinqToDB.Internal.Logging;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SchemaProvider;
using LinqToDB.Tools.Activity;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

using Binary = System.Data.Linq.Binary;

namespace Tests.DataProvider
{
	[TestFixture]
	public class SQLiteTests : TestBase
	{
		[Test]
		public void TestParameters([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var conn = GetDataContext(context);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<string>("SELECT @p", new { p = 1 }), Is.EqualTo("1"));
				Assert.That(conn.Execute<string>("SELECT @p", new { p = "1" }), Is.EqualTo("1"));
				Assert.That(conn.Execute<int>("SELECT @p", new { p = new DataParameter { Value = 1 } }), Is.EqualTo(1));
				Assert.That(conn.Execute<string>("SELECT @p1", new { p1 = new DataParameter { Value = "1" } }), Is.EqualTo("1"));
				Assert.That(conn.Execute<int>("SELECT @p1 + @p2", new { p1 = 2, p2 = 3 }), Is.EqualTo(5));
				Assert.That(conn.Execute<int>("SELECT @p2 + @p1", new { p2 = 2, p1 = 3 }), Is.EqualTo(5));
			}
		}

		static void TestType<T>(IDataContext connection, string dataTypeName, T value, string tableName = "AllTypes", bool convertToString = false)
			where T : notnull
		{
			Assert.That(connection.Execute<T>(string.Format("SELECT {0} FROM {1} WHERE ID = 1", dataTypeName, tableName)),
				Is.EqualTo(connection.MappingSchema.GetDefaultValue(typeof(T))));

			object actualValue   = connection.Execute<T>(string.Format("SELECT {0} FROM {1} WHERE ID = 2", dataTypeName, tableName))!;
			object expectedValue = value;

			if (convertToString)
			{
				actualValue   = actualValue.  ToString()!;
				expectedValue = expectedValue.ToString()!;
			}

			Assert.That(actualValue, Is.EqualTo(expectedValue));
		}

		[Test]
		public void TestDataTypes([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var conn = GetDataContext(context);
			TestType(conn, "bigintDataType", 1000000L);
			TestType(conn, "numericDataType", 9999999m);
			TestType(conn, "bitDataType", true);
			TestType(conn, "smallintDataType", (short)25555);
			TestType(conn, "decimalDataType", 2222222m);
			TestType(conn, "intDataType", 7777777);
			TestType(conn, "tinyintDataType", (sbyte)100);
			TestType(conn, "moneyDataType", 100000m);
			TestType(conn, "floatDataType", 20.31d);
			TestType(conn, "realDataType", 16.2f);

			TestType(conn, "datetimeDataType", new DateTime(2012, 12, 12, 12, 12, 12));

			TestType(conn, "charDataType", '1');
			TestType(conn, "varcharDataType", "234");
			TestType(conn, "textDataType", "567");
			TestType(conn, "ncharDataType", "23233");
			TestType(conn, "nvarcharDataType", "3323");
			TestType(conn, "ntextDataType", "111");

			TestType(conn, "binaryDataType", new byte[] { 1 });
			TestType(conn, "varbinaryDataType", new byte[] { 2 });
			TestType(conn, "imageDataType", new byte[] { 0, 0, 0, 3 });

			TestType(conn, "uniqueidentifierDataType", new Guid("{6F9619FF-8B86-D011-B42D-00C04FC964FF}"));
			TestType(conn, "objectDataType", (object)10);
		}

		// this adds type as string using single quotes, but sqlite understands such syntax
		[Sql.Expression("CAST({0} as {1})", ServerSideOnly = true)]
		static TValue Cast<TValue>(TValue value, string type)
		{
			throw new ServerSideOnlyException(nameof(Cast));
		}

		static void TestNumeric<T>(IDataContext conn, T expectedValue, DataType dataType, string skip = "")
		{
			var skipTypes = skip.Split(' ');

			conn.InlineParameters = true;

			foreach (var sqlType in new[]
				{
					"bigint",
					"bit",
					"decimal",
					"int",
					"money",
					"numeric",
					"smallint",
					"tinyint",

					"float",
					"real"
				}.Except(skipTypes))
			{
				var result = conn.Select(() => Cast(expectedValue, sqlType))!;

				// sqlite floating point parser doesn't restore roundtrip values properly
				// and also deviation could differ for different versions of engine
				// see https://system.data.sqlite.org/index.html/tktview/fb9e4b30874d83042e09c2f791d6065fc5e73a4b
				// and TestDoubleRoundTrip test
				if (expectedValue is double doubleValue)
					Assert.That((double)(object)result, Is.EqualTo(doubleValue).Within(Math.Abs(doubleValue) * 1e-15));
				else if (expectedValue is float floatValue)
					Assert.That((float)(object)result, Is.EqualTo(floatValue).Within(Math.Abs(floatValue) * 1e-9));
				else
					Assert.That(result, Is.EqualTo(expectedValue));
			}

			conn.InlineParameters = false;
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<T>("SELECT @p", new DataParameter { Name = "p", DataType = dataType, Value = expectedValue }), Is.EqualTo(expectedValue));
				Assert.That(conn.Execute<T>("SELECT @p", new DataParameter { Name = "p", Value = expectedValue }), Is.EqualTo(expectedValue));
				Assert.That(conn.Execute<T>("SELECT @p", new { p = expectedValue }), Is.EqualTo(expectedValue));
			}
		}

		static void TestSimple<T>(IDataContext conn, T expectedValue, DataType dataType, string skip = "")
			where T : struct
		{
			TestNumeric<T> (conn, expectedValue, dataType, skip);
			TestNumeric<T?>(conn, expectedValue, dataType, skip);
			TestNumeric<T?>(conn, (T?)null,      dataType, skip);
		}

		[Test]
		public void TestNumerics([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			// culture region needed if tests run on system with non-dot decimal separator, e.g. nl-NL
			using (new InvariantCultureRegion())
			using (var conn = GetDataContext(context))
			{
				TestSimple<bool>   (conn, true, DataType.Boolean);
				TestSimple<sbyte>  (conn, 1,    DataType.SByte);
				TestSimple<short>  (conn, 1,    DataType.Int16);
				TestSimple<int>    (conn, 1,    DataType.Int32);
				TestSimple<long>   (conn, 1L,   DataType.Int64);
				TestSimple<byte>   (conn, 1,    DataType.Byte);
				TestSimple<ushort> (conn, 1,    DataType.UInt16);
				TestSimple<uint>   (conn, 1u,   DataType.UInt32);
				TestSimple<ulong>  (conn, 1ul,  DataType.UInt64);
				TestSimple<float>  (conn, 1f,   DataType.Single);
				TestSimple<float>  (conn, 1.1f, DataType.Single,      "bigint int smallint tinyint");
				TestSimple<double> (conn, 1d,   DataType.Double);
				TestSimple<double> (conn, 1.1d, DataType.Double,      "bigint int smallint tinyint");
				TestSimple<decimal>(conn, 1m,   DataType.Decimal);
				//TestSimple<decimal>(conn, 1.1m, DataType.Decimal,     "bigint int smallint tinyint");
				TestSimple<decimal>(conn, 1m,   DataType.VarNumeric);
				//TestSimple<decimal>(conn, 1.1m, DataType.VarNumeric,  "bigint int smallint tinyint");
				TestSimple<decimal>(conn, 1m,   DataType.Money);
				//TestSimple<decimal>(conn, 1.1m, DataType.Money,       "bigint int smallint tinyint");
				TestSimple<decimal>(conn, 1m,   DataType.SmallMoney);
				//TestSimple<decimal>(conn, 1.1m, DataType.SmallMoney,  "bigint int smallint tinyint");

				TestNumeric(conn, sbyte.MinValue,    DataType.SByte);
				TestNumeric(conn, sbyte.MaxValue,    DataType.SByte);
				TestNumeric(conn, short.MinValue,    DataType.Int16);
				TestNumeric(conn, short.MaxValue,    DataType.Int16);
				TestNumeric(conn, int.  MinValue,    DataType.Int32);
				TestNumeric(conn, int.  MaxValue,    DataType.Int32);
				TestNumeric(conn, long. MinValue,    DataType.Int64);
				TestNumeric(conn, long. MaxValue,    DataType.Int64,      "float real");

				TestNumeric(conn, byte.MaxValue,     DataType.Byte);
				TestNumeric(conn, ushort.MaxValue,   DataType.UInt16);
				TestNumeric(conn, uint.MaxValue,     DataType.UInt32);

				if (context != ProviderName.SQLiteMS)
					TestNumeric(conn, ulong.MaxValue,    DataType.UInt64,     "bigint bit decimal int money numeric smallint tinyint float real");

				TestNumeric(conn, -3.40282306E+38f,  DataType.Single,     "bigint int smallint tinyint");
				TestNumeric(conn,  3.40282306E+38f,  DataType.Single,     "bigint int smallint tinyint");
				TestNumeric(conn, decimal.MinValue,  DataType.Decimal,    "bigint bit decimal int money numeric smallint tinyint float real");
				TestNumeric(conn, decimal.MaxValue,  DataType.Decimal,    "bigint bit decimal int money numeric smallint tinyint float real");
				TestNumeric(conn, decimal.MinValue,  DataType.VarNumeric, "bigint bit decimal int money numeric smallint tinyint float real");
				TestNumeric(conn, decimal.MaxValue,  DataType.VarNumeric, "bigint bit decimal int money numeric smallint tinyint float real");
				TestNumeric(conn, -922337203685477m, DataType.Money);
				TestNumeric(conn, +922337203685477m, DataType.Money);
				TestNumeric(conn, -214748m,          DataType.SmallMoney);
				TestNumeric(conn, +214748m,          DataType.SmallMoney);
			}
		}

		[Test]
		public void TestDoubleRoundTrip([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var conn = GetDataContext(context);
			var value = -1.7900000000000002E+308;

			// SELECT CAST(-1.7900000000000002E+308 as real)
			using var rd = conn.ExecuteReader($"SELECT CAST({value:G17} as real)");
			rd.Reader!.Read();
			var valueFromDB = rd.Reader.GetDouble(0);

			// -1.790000000000001E+308d != -1.7900000000000002E+308
			Assert.That(valueFromDB, Is.EqualTo(value));
		}

		[Test]
		public void TestNumericsDouble([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var conn = GetDataContext(context);
			TestNumeric(conn, -1.7900000000000002E+308d, DataType.Double, "bigint int smallint tinyint");
			TestNumeric(conn, -1.7900000000000008E+308d, DataType.Double, "bigint int smallint tinyint");
			TestNumeric(conn, 1.7900000000000002E+308d, DataType.Double, "bigint int smallint tinyint");
			TestNumeric(conn, 1.7900000000000008E+308d, DataType.Double, "bigint int smallint tinyint");
		}

		[Test]
		public void TestDateTime([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var conn = GetDataContext(context);
			var dateTime = new DateTime(2012, 12, 12, 12, 12, 12);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<DateTime>("SELECT '2012-12-12 12:12:12'"), Is.EqualTo(dateTime));
				Assert.That(conn.Execute<DateTime?>("SELECT '2012-12-12 12:12:12'"), Is.EqualTo(dateTime));

				Assert.That(conn.Execute<DateTime>("SELECT @p", DataParameter.DateTime("p", dateTime)), Is.EqualTo(dateTime));
				Assert.That(conn.Execute<DateTime?>("SELECT @p", new DataParameter("p", dateTime)), Is.EqualTo(dateTime));
				Assert.That(conn.Execute<DateTime?>("SELECT @p", new DataParameter("p", dateTime, DataType.DateTime)), Is.EqualTo(dateTime));
			}
		}

		[Test]
		public void TestChar([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var conn = GetDataContext(context);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<char>("SELECT Cast('1' as char)"), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>("SELECT Cast('1' as char)"), Is.EqualTo('1'));
				Assert.That(conn.Execute<char>("SELECT Cast('1' as char(1))"), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>("SELECT Cast('1' as char(1))"), Is.EqualTo('1'));

				Assert.That(conn.Execute<char>("SELECT Cast('1' as varchar)"), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>("SELECT Cast('1' as varchar)"), Is.EqualTo('1'));
				Assert.That(conn.Execute<char>("SELECT Cast('1' as varchar(20))"), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>("SELECT Cast('1' as varchar(20))"), Is.EqualTo('1'));

				Assert.That(conn.Execute<char>("SELECT Cast('1' as nchar)"), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>("SELECT Cast('1' as nchar)"), Is.EqualTo('1'));
				Assert.That(conn.Execute<char>("SELECT Cast('1' as nchar(20))"), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>("SELECT Cast('1' as nchar(20))"), Is.EqualTo('1'));

				Assert.That(conn.Execute<char>("SELECT Cast('1' as nvarchar)"), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>("SELECT Cast('1' as nvarchar)"), Is.EqualTo('1'));
				Assert.That(conn.Execute<char>("SELECT Cast('1' as nvarchar(20))"), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>("SELECT Cast('1' as nvarchar(20))"), Is.EqualTo('1'));
			}

			if (context != ProviderName.SQLiteMS)
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(conn.Execute<char>("SELECT @p", DataParameter.Char("p", '1')), Is.EqualTo('1'));
					Assert.That(conn.Execute<char?>("SELECT @p", DataParameter.Char("p", '1')), Is.EqualTo('1'));
					Assert.That(conn.Execute<char>("SELECT Cast(@p as char)", DataParameter.Char("p", '1')), Is.EqualTo('1'));
					Assert.That(conn.Execute<char?>("SELECT Cast(@p as char)", DataParameter.Char("p", '1')), Is.EqualTo('1'));
					Assert.That(conn.Execute<char>("SELECT Cast(@p as char(1))", DataParameter.Char("p", '1')), Is.EqualTo('1'));
					Assert.That(conn.Execute<char?>("SELECT Cast(@p as char(1))", DataParameter.Char("p", '1')), Is.EqualTo('1'));
				}
			}

			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<char>("SELECT @p", DataParameter.VarChar("p", '1')), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>("SELECT @p", DataParameter.VarChar("p", '1')), Is.EqualTo('1'));
				Assert.That(conn.Execute<char>("SELECT @p", DataParameter.NChar("p", '1')), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>("SELECT @p", DataParameter.NChar("p", '1')), Is.EqualTo('1'));
				Assert.That(conn.Execute<char>("SELECT @p", DataParameter.NVarChar("p", '1')), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>("SELECT @p", DataParameter.NVarChar("p", '1')), Is.EqualTo('1'));
				Assert.That(conn.Execute<char>("SELECT @p", DataParameter.Create("p", '1')), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>("SELECT @p", DataParameter.Create("p", '1')), Is.EqualTo('1'));

				Assert.That(conn.Execute<char>("SELECT @p", new DataParameter { Name = "p", Value = '1' }), Is.EqualTo('1'));
				Assert.That(conn.Execute<char?>("SELECT @p", new DataParameter { Name = "p", Value = '1' }), Is.EqualTo('1'));
			}
		}

		[Test]
		public void TestString([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var conn = GetDataContext(context);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<string>("SELECT Cast('12345' as char)"), Is.EqualTo("12345"));
				Assert.That(conn.Execute<string>("SELECT Cast('12345' as char(20))"), Is.EqualTo("12345"));
				Assert.That(conn.Execute<string>("SELECT Cast(NULL    as char(20))"), Is.Null);

				Assert.That(conn.Execute<string>("SELECT Cast('12345' as varchar)"), Is.EqualTo("12345"));
				Assert.That(conn.Execute<string>("SELECT Cast('12345' as varchar(20))"), Is.EqualTo("12345"));
				Assert.That(conn.Execute<string>("SELECT Cast(NULL    as varchar(20))"), Is.Null);

				Assert.That(conn.Execute<string>("SELECT Cast('12345' as text)"), Is.EqualTo("12345"));
				Assert.That(conn.Execute<string>("SELECT Cast(NULL    as text)"), Is.Null);

				Assert.That(conn.Execute<string>("SELECT Cast('12345' as nchar)"), Is.EqualTo("12345"));
				Assert.That(conn.Execute<string>("SELECT Cast('12345' as nchar(20))"), Is.EqualTo("12345"));
				Assert.That(conn.Execute<string>("SELECT Cast(NULL    as nchar(20))"), Is.Null);

				Assert.That(conn.Execute<string>("SELECT Cast('12345' as nvarchar)"), Is.EqualTo("12345"));
				Assert.That(conn.Execute<string>("SELECT Cast('12345' as nvarchar(20))"), Is.EqualTo("12345"));
				Assert.That(conn.Execute<string>("SELECT Cast(NULL    as nvarchar(20))"), Is.Null);

				Assert.That(conn.Execute<string>("SELECT Cast('12345' as ntext)"), Is.EqualTo("12345"));
				Assert.That(conn.Execute<string>("SELECT Cast(NULL    as ntext)"), Is.Null);

				Assert.That(conn.Execute<string>("SELECT @p", DataParameter.Char("p", "123")), Is.EqualTo("123"));
				Assert.That(conn.Execute<string>("SELECT @p", DataParameter.VarChar("p", "123")), Is.EqualTo("123"));
				Assert.That(conn.Execute<string>("SELECT @p", DataParameter.Text("p", "123")), Is.EqualTo("123"));
				Assert.That(conn.Execute<string>("SELECT @p", DataParameter.NChar("p", "123")), Is.EqualTo("123"));
				Assert.That(conn.Execute<string>("SELECT @p", DataParameter.NVarChar("p", "123")), Is.EqualTo("123"));
				Assert.That(conn.Execute<string>("SELECT @p", DataParameter.NText("p", "123")), Is.EqualTo("123"));
				Assert.That(conn.Execute<string>("SELECT @p", DataParameter.Create("p", "123")), Is.EqualTo("123"));

				Assert.That(conn.Execute<string>("SELECT @p", DataParameter.Create("p", (string?)null)), Is.Null);
				Assert.That(conn.Execute<string>("SELECT @p", new DataParameter { Name = "p", Value = "1" }), Is.EqualTo("1"));
			}
		}

		[Test]
		public void TestBinary([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var arr1 = new byte[] { 1 };
			var arr2 = new byte[] { 2 };

			using var conn = GetDataContext(context);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<byte[]>("SELECT    binaryDataType FROM AllTypes WHERE ID = 2"), Is.EqualTo(arr1));
				Assert.That(conn.Execute<Binary>("SELECT varbinaryDataType FROM AllTypes WHERE ID = 2"), Is.EqualTo(new Binary(arr2)));
				Assert.That(conn.Execute<byte[]>("SELECT    binaryDataType FROM AllTypes WHERE ID = 2"), Is.EqualTo(arr1));
				Assert.That(conn.Execute<Binary>("SELECT varbinaryDataType FROM AllTypes WHERE ID = 2"), Is.EqualTo(new Binary(arr2)));

				Assert.That(conn.Execute<byte[]>("SELECT Cast(NULL as image)"), Is.Null);

				Assert.That(conn.Execute<byte[]>("SELECT @p", DataParameter.Binary("p", arr1)), Is.EqualTo(arr1));
				Assert.That(conn.Execute<byte[]>("SELECT @p", DataParameter.VarBinary("p", arr1)), Is.EqualTo(arr1));
				Assert.That(conn.Execute<byte[]>("SELECT @p", DataParameter.Create("p", arr1)), Is.EqualTo(arr1));
				Assert.That(conn.Execute<byte[]>("SELECT @p", DataParameter.VarBinary("p", null)), Is.Null);
				Assert.That(conn.Execute<byte[]>("SELECT @p", DataParameter.Binary("p", Array.Empty<byte>())), Is.EqualTo(Array.Empty<byte>()));
				Assert.That(conn.Execute<byte[]>("SELECT @p", DataParameter.VarBinary("p", Array.Empty<byte>())), Is.EqualTo(Array.Empty<byte>()));
				Assert.That(conn.Execute<byte[]>("SELECT @p", DataParameter.Image("p", Array.Empty<byte>())), Is.EqualTo(Array.Empty<byte>()));
				Assert.That(conn.Execute<byte[]>("SELECT @p", new DataParameter { Name = "p", Value = arr1 }), Is.EqualTo(arr1));
				Assert.That(conn.Execute<byte[]>("SELECT @p", DataParameter.Create("p", new Binary(arr1))), Is.EqualTo(arr1));
				Assert.That(conn.Execute<byte[]>("SELECT @p", new DataParameter("p", new Binary(arr1))), Is.EqualTo(arr1));
			}
		}

		[Test]
		public void TestGuid([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var conn = GetDataContext(context);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(
								conn.Execute<Guid>("SELECT uniqueidentifierDataType FROM AllTypes WHERE ID = 2"),
								Is.EqualTo(new Guid("6F9619FF-8B86-D011-B42D-00C04FC964FF")));

				Assert.That(
					conn.Execute<Guid?>("SELECT '6F9619FF-8B86-D011-B42D-00C04FC964FF'"),
					Is.EqualTo(new Guid("6F9619FF-8B86-D011-B42D-00C04FC964FF")));
			}

			var guid = TestData.Guid1;
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<Guid>("SELECT @p", DataParameter.Create("p", guid)), Is.EqualTo(guid));
				Assert.That(conn.Execute<Guid>("SELECT @p", new DataParameter { Name = "p", Value = guid }), Is.EqualTo(guid));
			}
		}

		[Test]
		public void TestObject([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var conn = GetDataContext(context);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<object>("SELECT Cast(1 as Object)"), Is.EqualTo(1));
				Assert.That(conn.Execute<int>("SELECT Cast(1 as Object)"), Is.EqualTo(1));
				Assert.That(conn.Execute<int?>("SELECT Cast(1 as Object)"), Is.EqualTo(1));
				Assert.That(conn.Execute<string>("SELECT Cast(1 as Object)"), Is.EqualTo("1"));

				Assert.That(conn.Execute<string>("SELECT @p", DataParameter.Variant("p", 1)), Is.EqualTo("1"));
			}
		}

		[Test]
		public void TestXml([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var conn = GetDataContext(context);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<XDocument>("SELECT '<xml/>'").ToString(), Is.EqualTo("<xml />"));
				Assert.That(conn.Execute<XmlDocument>("SELECT '<xml/>'").InnerXml, Is.EqualTo("<xml />"));
			}

			var xdoc = XDocument.Parse("<xml/>");
			var xml  = Convert<string,XmlDocument>.Lambda("<xml/>");
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<string>("SELECT  @p", DataParameter.Xml("p", "<xml/>")), Is.EqualTo("<xml/>"));
				Assert.That(conn.Execute<XDocument>("SELECT  @p", DataParameter.Xml("p", xdoc)).ToString(), Is.EqualTo("<xml />"));
				Assert.That(conn.Execute<XmlDocument>("SELECT  @p", DataParameter.Xml("p", xml)).InnerXml, Is.EqualTo("<xml />"));
				Assert.That(conn.Execute<XDocument>("SELECT  @p", new DataParameter("p", xdoc)).ToString(), Is.EqualTo("<xml />"));
				Assert.That(conn.Execute<XDocument>("SELECT  @p", new DataParameter("p", xml)).ToString(), Is.EqualTo("<xml />"));
			}
		}

		/// <summary>
		/// Ensure we can pass data as Json parameter type and get
		/// same value back out equivalent in value
		/// </summary>
		[Test]
		public void TestJson([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var conn = GetDataContext(context);
			var testJson = /*lang=json,strict*/ "{\"name\":\"bob\", \"age\":10}";

			Assert.That(conn.Execute<string>("SELECT @p", new DataParameter("p", testJson, DataType.Json)), Is.EqualTo(testJson));
		}

		enum TestEnum
		{
			[MapValue("A")] AA,
			[MapValue("B")] BB,
		}

		[Test]
		public void TestEnum1([IncludeDataSources(TestProvName.AllSQLite)] string context)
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
		public void TestEnum2([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var conn = GetDataContext(context);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(conn.Execute<string>("SELECT @p", new { p = TestEnum.AA }), Is.EqualTo("A"));
				Assert.That(conn.Execute<string>("SELECT @p", new { p = (TestEnum?)TestEnum.BB }), Is.EqualTo("B"));

				Assert.That(conn.Execute<string>("SELECT @p", new { p = ConvertTo<string>.From((TestEnum?)TestEnum.AA) }), Is.EqualTo("A"));
				Assert.That(conn.Execute<string>("SELECT @p", new { p = ConvertTo<string>.From(TestEnum.AA) }), Is.EqualTo("A"));
				Assert.That(conn.Execute<string>("SELECT @p", new { p = conn.MappingSchema.GetConverter<TestEnum?, string>()!(TestEnum.AA) }), Is.EqualTo("A"));
			}
		}

		[Table(Name = "CreateTableTest", Schema = "IgnoreSchema")]
		public class CreateTableTest
		{
			[PrimaryKey, Identity]
			public int Id;
		}

		[Test]
		public void CreateDatabase([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			// per-context database file so the two SQLite providers don't collide on a shared file under parallel execution
			var dbName = $"TestDatabase_{context}";
			var dbFile = $"{dbName}.sqlite";

			try
			{
				SQLiteTools.DropDatabase(dbName);
			}
			catch
			{
			}

			SQLiteTools.CreateDatabase(dbName);
			Assert.That(File.Exists (dbFile), Is.True);

			var provider = context.IsAnyOf(TestProvName.AllSQLiteClassic) ? SQLiteProvider.System : SQLiteProvider.Microsoft;
			using (var db = new DataConnection(new DataOptions().UseConnectionString(SQLiteTools.GetDataProvider(provider), $"Data Source={dbFile}")))
			{
				db.CreateTable<CreateTableTest>();
				db.DropTable  <CreateTableTest>();
			}

			SQLiteTools.ClearAllPools(provider);
			SQLiteTools.DropDatabase (dbName);
			Assert.That(File.Exists  (dbFile), Is.False);
		}

		[Test]
		public void BulkCopyLinqTypes([IncludeDataSources(TestProvName.AllSQLite)] string context)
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
		public async Task BulkCopyLinqTypesAsync([IncludeDataSources(TestProvName.AllSQLite)] string context)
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
					await db.GetTable<LinqDataTypes>().DeleteAsync(p => p.ID >= 4000);
				}
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/784")]
		public void SchemaForeignKeyColumns([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);
			var sp = db.DataProvider.GetSchemaProvider();
			var s  = sp.GetSchema(db);

			var table = s.Tables.FirstOrDefault(_ => _.TableName!.Equals("ForeignKeyTable", StringComparison.OrdinalIgnoreCase))!;
			Assert.That(table, Is.Not.Null);

			Assert.That(table.ForeignKeys, Has.Count.EqualTo(1));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(table.ForeignKeys[0].OtherTable.TableName, Is.EqualTo("PrimaryKeyTable"));
				Assert.That(table.ForeignKeys[0].OtherColumns[0].ColumnName, Is.EqualTo("ID"));
				Assert.That(table.ForeignKeys[0].ThisColumns[0].ColumnName, Is.EqualTo("PrimaryKeyTableID"));
			}
		}

		// there is no date type in sqlite and one of three other types could be used as storage:
		// INTEGER: unixtime (not sure if it supports full 64 bits) without fractional seconds
		// DOUBLE : "the number of days since noon in Greenwich on November 24, 4714 B.C. according to the proleptic Gregorian calendar." whatever it means O_O
		// TEXT   : ISO8601 string ("YYYY-MM-DD HH:MM:SS.SSS"). Not sure why SQLite documentation specify this specific format, maybe they don't support other qualifiers from ISO8601
		public class DateTimeTable
		{
			public DateTime DateTime { get; set; }
		}

		private MappingSchema ConfigureMapping(string columnType)
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<DateTimeTable>()
					.Property(_ => _.DateTime)
						.HasDbType(columnType)
				.Build();

			return ms;
		}

		// Split on two axes, both of them measured rather than assumed. columnType: the TEXT column round-trips
		// where REAL and INTEGER do not. kind: even on TEXT, a Utc value comes back without the local conversion
		// the test expects. What is left - TEXT with a local or unspecified kind - passes and is not gated.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2107")]
		public void DateTimeRoundtrip_Insert(
			[IncludeDataSources(TestProvName.AllSQLite)] string                              context,
			[Values]                                     bool                                inline,
			[Values(DateTimeKind.Local, DateTimeKind.Unspecified)] DateTimeKind               kind)
		{
			DateTimeRoundtrip_InsertCore(context, inline, kind, "TEXT");
		}

		[ActiveIssue(2107, ErrorMessage = "Assert.That(result.DateTime.Kind, Is.EqualTo(DateTimeKind.Local))",
			Details = "Issue number taken from the test's own Description. A Utc value stored in a TEXT column comes back with the wrong Kind; off UTC hosts it also comes back as the stored wall-clock time rather than local time. Both checks share one assert scope, so the Kind failure is reported on any host timezone.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2107")]
		public void DateTimeRoundtrip_InsertUtc(
			[IncludeDataSources(TestProvName.AllSQLite)] string context,
			[Values]                                     bool   inline)
		{
			DateTimeRoundtrip_InsertCore(context, inline, DateTimeKind.Utc, "TEXT");
		}

		[ActiveIssue(2107,
			Details = "no-declaration: Issue number taken from the test's own Description. Which of four failures a case produces depends on inline and kind - a wrong Kind, a wrong value, a wrong local-time value, or a conversion refusal - and no fragment is common to all of them.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2107")]
		public void DateTimeRoundtrip_InsertNumeric(
			[IncludeDataSources(TestProvName.AllSQLite)] string       context,
			[Values]                                     bool         inline,
			[Values]                                     DateTimeKind kind,
			[Values("REAL", "INTEGER")]                  string       columnType)
		{
			DateTimeRoundtrip_InsertCore(context, inline, kind, columnType);
		}

		void DateTimeRoundtrip_InsertCore(string context, bool inline, DateTimeKind kind, string columnType)
		{
			// TODO: retest in V3 with newer provider version
			// in v108 it:
			// - cannot read data from int/double values into DateTime
			// - custom converter could be registered, but it still will not work because provider will return
			// year number instead of full date value (not sure if it is read bug or it is written into db incorrectly)
			if (context.Contains("Classic") && columnType != "TEXT")
				Assert.Inconclusive("System.Data.SQLite doesn't supports only ISO8601 dates as of v1.0.108");

			using var db    = new DataConnection(new DataOptions().UseConfiguration(context, ConfigureMapping(columnType)));
			using var table = db.CreateLocalTable<DateTimeTable>();

			db.InlineParameters = inline;
			// use 2040 to test unixtime don't overflow
			var dt              = new DateTime(2040, 2, 29, 11, 12, 13, 456, kind);

			table
				.Insert(() => new DateTimeTable()
				{
					DateTime = dt
				});

			var sql = db.LastQuery!;

			var result = table.Single();

			var resultDt = result.DateTime;
			if (kind == DateTimeKind.Utc)

				Assert.That(sql.Contains("@"), Is.EqualTo(!inline));

			if (kind == DateTimeKind.Utc)
			{
				// both checks in one scope: off UTC the value check fails too, and must not hide the Kind failure
				using (Assert.EnterMultipleScope())
				{
					// utc values returned as local
					Assert.That(result.DateTime, Is.EqualTo(dt.ToLocalTime()));
					// local/unspecified values returned as unspecified (makes sense)
					Assert.That(result.DateTime.Kind, Is.EqualTo(DateTimeKind.Local));
				}
			}
			else
			{
				Assert.That(result.DateTime, Is.EqualTo(dt));
				// local/unspecified values returned as unspecified (makes sense)
				Assert.That(result.DateTime.Kind, Is.EqualTo(DateTimeKind.Unspecified));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2107")]
		public void DateTimeRoundtrip_BulkCopy(
			[IncludeDataSources(TestProvName.AllSQLite)] string                                context,
			[Values]                                     bool                                  inline,
			[Values(DateTimeKind.Local, DateTimeKind.Unspecified)] DateTimeKind                 kind,
			[Values]                                     BulkCopyType                          copyType)
		{
			DateTimeRoundtrip_BulkCopyCore(context, inline, kind, copyType, "TEXT");
		}

		[ActiveIssue(2107, ErrorMessage = "Assert.That(result.DateTime.Kind, Is.EqualTo(DateTimeKind.Local))",
			Details = "as DateTimeRoundtrip_InsertUtc.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2107")]
		public void DateTimeRoundtrip_BulkCopyUtc(
			[IncludeDataSources(TestProvName.AllSQLite)] string       context,
			[Values]                                     bool         inline,
			[Values]                                     BulkCopyType copyType)
		{
			DateTimeRoundtrip_BulkCopyCore(context, inline, DateTimeKind.Utc, copyType, "TEXT");
		}

		[ActiveIssue(2107,
			Details = "no-declaration: as DateTimeRoundtrip_InsertNumeric.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2107")]
		public void DateTimeRoundtrip_BulkCopyNumeric(
			[IncludeDataSources(TestProvName.AllSQLite)] string       context,
			[Values]                                     bool         inline,
			[Values]                                     DateTimeKind kind,
			[Values]                                     BulkCopyType copyType,
			[Values("REAL", "INTEGER")]                  string       columnType)
		{
			DateTimeRoundtrip_BulkCopyCore(context, inline, kind, copyType, columnType);
		}

		void DateTimeRoundtrip_BulkCopyCore(string context, bool inline, DateTimeKind kind, BulkCopyType copyType, string columnType)
		{
			if (context.Contains("Classic") && columnType != "TEXT")
				Assert.Inconclusive("System.Data.SQLite doesn't supports only ISO8601 dates as of v1.0.108");

			using var db    = new DataConnection(new DataOptions().UseConfiguration(context, ConfigureMapping(columnType)));
			using var table = db.CreateLocalTable<DateTimeTable>();

			db.InlineParameters = inline;
			var dt              = new DateTime(2040, 2, 29, 11, 12, 13, 456, kind);

			db.BulkCopy(
					new BulkCopyOptions { BulkCopyType = copyType },
					new[]
					{
						new DateTimeTable()
						{
							DateTime = dt
						}
					});

			var result = table.Single();

			// don't assert sql, as InlineParameters ignored for some copy types

			if (kind == DateTimeKind.Utc)
			{
				// both checks in one scope: off UTC the value check fails too, and must not hide the Kind failure
				using (Assert.EnterMultipleScope())
				{
					// utc values returned as local
					Assert.That(result.DateTime, Is.EqualTo(dt.ToLocalTime()));
					// local/unspecified values returned as unspecified (makes sense)
					Assert.That(result.DateTime.Kind, Is.EqualTo(DateTimeKind.Local));
				}
			}
			else
			{
				Assert.That(result.DateTime, Is.EqualTo(dt));
				// local/unspecified values returned as unspecified (makes sense)
				Assert.That(result.DateTime.Kind, Is.EqualTo(DateTimeKind.Unspecified));
			}
		}

		// test to make sure our tests work with expected version of sqlite
		// should be updated when we bump dependency
		// also test matrix document should be updated too in that case (Build/Azure/README.md)
		[Explicit("disabled till MDS migration to new runtimes nuget")]
		[Test]
		public void TestDbVersion([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			// Both arms resolve to the same engine because both clients load e_sqlite3 from one
			// native package (SQLitePCLRaw.lib.e_sqlite3). They separate again if MDS moves to its own
			// runtimes nuget — see this test's [Explicit] reason.
			var expectedVersion = context switch
			{
				ProviderName.SQLiteClassic or TestProvName.SQLiteClassicMiniProfilerMapped or TestProvName.SQLiteClassicMiniProfilerUnmapped => "3.53.3",
				ProviderName.SQLiteMS => "3.53.3",

				_ => throw new InvalidOperationException(),
			};

			using var db = GetDataContext(context);
			using var rd = db.ExecuteReader("select sqlite_version()");
		
			rd.Reader!.Read();
			var version = rd.Reader.GetString(0);

			Assert.That(version, Is.EqualTo(expectedVersion));
		}

		[Explicit("disabled till MDS migration to new runtimes nuget")]
		[Test]
		public void TestDbVersion2([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			// second copy of test to ensure that with TestsInitialization runtime resolve code loads right module
			TestDbVersion(context);
		}

		[ActiveIssue(3899, ErrorTypeName = "System.OverflowException", ErrorMessage = "Value was either too large or too small for a UInt64.",
			Details = "One declaration covers both transports: direct throws the OverflowException bare, while LinqService wraps it in Grpc.Core.RpcException whose detail still spells out the same type and text.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3899")]
		public void InsertAndReadUInt64Extremes([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<UInt64ColumnsTable>();

			db.Insert(new UInt64ColumnsTable()
			{
				Value1 = ulong.MinValue,
				Value2 = ulong.MaxValue,
			});

			var res = tb.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Value1, Is.EqualTo(ulong.MinValue));
				Assert.That(res.Value2, Is.EqualTo(ulong.MaxValue));
			}
		}

		sealed class UInt64ColumnsTable
		{
			public ulong  Value1 { get; set; }
			public ulong? Value2 { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3766")]
		public void InsertOrReplaceDateTimeOffsetKey([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] bool inline)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<DateTimeOffsetKeyTable>();
			db.InlineParameters = inline;

			var record = new DateTimeOffsetKeyTable() { Id = TestData.DateTimeOffsetUtc };
			db.InsertOrReplace(record);
			db.InsertOrReplace(record);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3766")]
		public void UpdateDateTimeOffsetKeyInlined([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			UpdateDateTimeOffsetKeyCore(context, inline: true);
		}

		// Split from the inlined case: only the parameterized path fails, and the gate can target a provider but
		// not one value of a [Values] axis - marking the whole method would report its passing half as "test
		// passed but is marked".
		[ActiveIssue(3766, Configuration = TestProvName.AllSQLiteClassic, ErrorMessage = "Assert.That(cnt, Is.EqualTo(1))")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3766")]
		public void UpdateDateTimeOffsetKeyParameterized([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			UpdateDateTimeOffsetKeyCore(context, inline: false);
		}

		void UpdateDateTimeOffsetKeyCore(string context, bool inline)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<DateTimeOffsetKeyTable>();
			db.InlineParameters = inline;

			var record = new DateTimeOffsetKeyTable() { Id = TestData.DateTimeOffsetUtc };
			db.Insert(record);
			var cnt = db.Update(record);

			Assert.That(cnt, Is.EqualTo(1));
		}

		[Table]
		sealed class DateTimeOffsetKeyTable
		{
			[PrimaryKey] public DateTimeOffset Id { get; set; }
			[Column] public int Value { get; set; }
		}

		[ActiveIssue(6031, Configuration = ProviderName.SQLiteMS, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}05:00:00{1}but was",
			Details = "Microsoft.Data.Sqlite reads the DateTimeOffset through GetDateTime, so the +05:00 offset comes back as +00:00; measured on SQLite.MS, SQLite.Classic passes.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6031")]
		// SQLite.MS: Microsoft.Data.Sqlite reads DateTimeOffset via GetDateTime and loses the offset; SQLite.Classic and SQL Server 2022 are controls
		public void DateTimeOffsetRoundTripKeepsOffset([IncludeDataSources(true, TestProvName.AllSQLiteBase, TestProvName.AllSqlServer2022)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<DateTimeOffsetValueTable>();

			var value = new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.FromHours(5));

			db.Insert(new DateTimeOffsetValueTable { Id = 1, Value = value });

			var result = tb
				.Select(t => t.Value)
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.ShouldBe(value);
				result.Offset.ShouldBe(TimeSpan.FromHours(5));
			}
		}

		[ActiveIssue(6031, Configuration = ProviderName.SQLiteClassic, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}9999{0}59:59{1}but was",
			Details = "System.Data.SQLite drops the sub-second part of DateTimeOffset.MaxValue; measured on SQLite.Classic, the MiniProfiler variants are CI-only and not gated.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6031")]
		public void DateTimeOffsetRoundTripMaxValue(
			// SQLite.MS fails here only on a host east of UTC (GetDateTime out of range), so it cannot carry a deterministic gate;
			// DateTimeOffsetRoundTripKeepsOffset pins #6031 on SQLite.MS.
			[IncludeDataSources(true, ProviderName.SQLiteClassic, TestProvName.AllSqlServer2022)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<DateTimeOffsetValueTable>();

			db.Insert(new DateTimeOffsetValueTable { Id = 1, Value = DateTimeOffset.MaxValue });

			var result = tb
				.Select(t => t.Value)
				.Single();

			result.ShouldBe(DateTimeOffset.MaxValue);
		}

		[Table]
		sealed class DateTimeOffsetValueTable
		{
			[PrimaryKey] public int            Id    { get; set; }
			[Column]     public DateTimeOffset Value { get; set; }
		}

		[ActiveIssue(6204, Configuration = ProviderName.SQLiteMS, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}\"SQLite.MS\"{1}but was",
			Details = "AutoDetect picks the provider by assembly presence, so a Microsoft.Data.Sqlite connection gets SQLite.Classic; measured on SQLite.MS.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6204")]
		// SQLite: AutoDetect picks the provider by assembly presence, so a Microsoft.Data.Sqlite connection gets SQLite.Classic; Classic context passes
		public void AutoDetectProviderFromConnectionType([IncludeDataSources(TestProvName.AllSQLiteBase)] string context)
		{
			// the data source's own driver connection: AutoDetect must pick the provider matching the connection type
			var provider = context.IsAnyOf(ProviderName.SQLiteMS)
				? SQLiteTools.GetDataProvider(SQLiteProvider.Microsoft)
				: SQLiteTools.GetDataProvider(SQLiteProvider.System);

			using var connection = provider.CreateConnection("Data Source=:memory:");
			using var db         = SQLiteTools.CreateDataConnection(connection);

			db.DataProvider.Name.ShouldBe(provider.Name);
		}

		[ActiveIssue(6409, Configuration = ProviderName.SQLiteMS, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}2{1}but was",
			Details = "The IN-list DateTimeOffset literal carries .fff while the parameter-written value does not, so Contains finds no row; measured on SQLite.MS.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6409")]
		// SQLite.MS: the IN-list DateTimeOffset literal carries .fff, the parameter-written text does not; DuckDB is the control, Classic not measured
		public void DateTimeOffsetContainsFindsInsertedRow([IncludeDataSources(true, ProviderName.SQLiteMS, ProviderName.DuckDB)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<DateTimeOffsetReading>();

			var whole      = new DateTimeOffset(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);
			var fractional = new DateTimeOffset(2026, 3, 1, 11, 0, 0, TimeSpan.Zero)
				.AddTicks(1234560);

			db.Insert(new DateTimeOffsetReading { Id = 1, At = whole });
			db.Insert(new DateTimeOffsetReading { Id = 2, At = fractional });

			var list = new List<DateTimeOffset> { whole, fractional };

			var found = tb
				.Where(r => list.Contains(r.At))
				.Count();

			var notFound = tb
				.Where(r => !list.Contains(r.At))
				.Count();

			using (Assert.EnterMultipleScope())
			{
				found.ShouldBe(2);
				notFound.ShouldBe(0);
			}
		}

		[Table]
		sealed class DateTimeOffsetReading
		{
			[PrimaryKey] public int            Id { get; set; }
			[Column]     public DateTimeOffset At { get; set; }
		}

		[ActiveIssue(6424, Configuration = TestProvName.AllSQLite, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}0{1}but was",
			Details = "A float literal is written with 9 digits and differs from the same float bound as a parameter; measured on SQLite.MS and SQLite.Classic.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6424")]
		public void FloatLiteralMatchesFloatParameter(
			// SQLite: a float literal is written with 9 digits and differs from the same float bound as a parameter; DuckDB is the control
			[IncludeDataSources(true, TestProvName.AllSQLite, ProviderName.DuckDB)] string context,
			[Values(0.1f, 0.01f, 0.3f, 0.7f)] float level)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<FloatLevelDocument>();

			// row 2 is written as a literal, row 3 as a parameter
			db.InlineParameters = true;
			db.Insert(new FloatLevelDocument { Id = 2, Level = level });
			db.InlineParameters = false;
			db.Insert(new FloatLevelDocument { Id = 3, Level = level });

			var hidden = new List<float> { level };

			var notIn = tb
				.Where(d => !hidden.Contains(d.Level))
				.Count();

			var less = tb
				.Where(d => d.Level < level)
				.Count();

			var equal = tb
				.Where(d => d.Level == level)
				.Count();

			using (Assert.EnterMultipleScope())
			{
				notIn.ShouldBe(0);
				less.ShouldBe(0);
				equal.ShouldBe(2);
			}
		}

		[Table]
		sealed class FloatLevelDocument
		{
			[PrimaryKey] public int   Id    { get; set; }
			[Column]     public float Level { get; set; }
		}

		[ActiveIssue(6428, Configuration = TestProvName.AllSQLite, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}1{1}but was",
			Details = "the literal is rendered as 'a' + char(0) + 'b', which SQLite adds as numbers; measured on SQLite.MS and SQLite.Classic")]
		[ActiveIssue(6661, Configuration = ProviderName.DuckDB, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}1{1}but was",
			Details = "the literal is right, but the inserted parameter is stored cut at the NUL; measured on DuckDB")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6428")]
		// SQLite adds the parts of the literal as numbers, DuckDB's driver cuts the stored parameter at NUL; both fail, so there is no control
		public void StringLiteralWithNulCharacter([IncludeDataSources(true, TestProvName.AllSQLite, ProviderName.DuckDB)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<NulStringTable>();

			db.Insert(new NulStringTable { Id = 1, Value = "a\0b" });

			// a constant-only projection is evaluated on the client; a filter makes the literal reach the SQL
			db.InlineParameters = true;

			var count = tb
				.Where(t => t.Value == "a\0b")
				.Count();

			count.ShouldBe(1);
		}

		[Table]
		sealed class NulStringTable
		{
			[PrimaryKey] public int     Id    { get; set; }
			[Column]     public string? Value { get; set; }
		}

		// Only the parameterised form fails; with inline parameters the same mapping works, so the inline arm
		// stays ungated. Message-only, and it collapses what looked like three causes into one: the MS driver says
		// "SQLite Error 20: 'datatype mismatch'", the Classic driver says "datatype mismatch", and the remote
		// transport wraps the Classic text - all three contain the same phrase.
		[ActiveIssue(2432, ErrorMessage = "datatype mismatch",
			Details = "Issue number taken from the test's own Description, which the bare attribute did not carry. Mapping DateTime to Int64 produces a column the parameterised insert cannot write.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2432")]
		public void InsertUpdateDateTimeAsInt64Parameterized([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			InsertUpdateDateTimeAsInt64Core(context, inline: false);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2432")]
		public void InsertUpdateDateTimeAsInt64Inlined([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			InsertUpdateDateTimeAsInt64Core(context, inline: true);
		}

		void InsertUpdateDateTimeAsInt64Core(string context, bool inline)
		{
			var ms = new MappingSchema();

			ms.SetDataType(typeof(DateTime), DataType.Int64);
			ms.SetConvertExpression(
				(long ticks) => new DateTime(ticks, DateTimeKind.Unspecified)
			);
			ms.SetConvertExpression(
				(DateTime dt) => dt.Ticks
			);
			ms.SetValueToSqlConverter(
				typeof(DateTime),
				(sb, dType, v) => sb.Append(((DateTime)v).Ticks.ToString(CultureInfo.InvariantCulture))
			);

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable<DateTimeInt64Table>();
			db.InlineParameters = inline;

			var record = new DateTimeInt64Table() { DateTime = TestData.DateTime };

			db.Insert(record);
			var cnt = db.Update(record);
			var result = tb.Where(r => r.DateTime == TestData.DateTime).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(cnt, Is.EqualTo(1));
				Assert.That(result.DateTime, Is.EqualTo(TestData.DateTime));
			}
		}

		[ActiveIssue(2432, ErrorMessage = "datatype mismatch",
			Details = "as InsertUpdateDateTimeAsInt64Parameterized.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2432")]
		public void InsertAndReadDateTimeAsInt64Parameterized([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			InsertAndReadDateTimeAsInt64Core(context, inline: false);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2432")]
		public void InsertAndReadDateTimeAsInt64Inlined([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			InsertAndReadDateTimeAsInt64Core(context, inline: true);
		}

		void InsertAndReadDateTimeAsInt64Core(string context, bool inline)
		{
			var ms = new MappingSchema();

			ms.SetDataType(typeof(DateTime), DataType.Int64);
			ms.SetConvertExpression(
				(long ticks) => new DateTime(ticks, DateTimeKind.Unspecified)
			);
			ms.SetConvertExpression(
				(DateTime dt) => dt.Ticks
			);
			ms.SetValueToSqlConverter(
				typeof(DateTime),
				(sb, dType, v) => sb.Append(((DateTime)v).Ticks.ToString(CultureInfo.InvariantCulture))
			);

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable<DateTimeInt64Table>();
			db.InlineParameters = inline;

			var record = new DateTimeInt64Table() { DateTime = TestData.DateTime };

			db.Insert(record);

			var result = tb.Where(r => r.DateTime == TestData.DateTime).Single();
			Assert.That(result.DateTime, Is.EqualTo(TestData.DateTime));
		}

		[Table]
		sealed class DateTimeInt64Table
		{
			[PrimaryKey] public DateTime DateTime { get; set; }
			[Column] public int Field { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2099")]
		public void InsertDefaultValuesIdentityStartsAtOne([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<LongIdentityTable>();

			db.Insert(new LongIdentityTable());
			var result = tb.Single();

			Assert.That(result.Id, Is.EqualTo(1));
		}

		sealed class LongIdentityTable
		{
			[PrimaryKey, Identity] public long Id { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/934")]
		public void SchemaRowidIdentityDetection([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			try
			{
			db.Execute(@"
CREATE TABLE withid_1(x INTEGER PRIMARY KEY ASC, y, z);
CREATE TABLE withid_2(x INTEGER, y, z, PRIMARY KEY(x ASC));
CREATE TABLE withid_3(x INTEGER, y, z, PRIMARY KEY(x DESC));
CREATE TABLE withoutid_1(x INTEGER PRIMARY KEY DESC, y, z);
CREATE TABLE withoutid_2(x INTEGER PRIMARY KEY ASC, y, z) without rowid;
CREATE TABLE withoutid_3(x INTEGER, y, z, PRIMARY KEY(x ASC)) without rowid;
CREATE TABLE withoutid_4(x INTEGER, y, z, PRIMARY KEY(x DESC)) without rowid;
");

				var schema = db.DataProvider.GetSchemaProvider().GetSchema(db);

				AssertIdentity(schema.Tables.FirstOrDefault(t => t.TableName == "withid_1"), true);
				AssertIdentity(schema.Tables.FirstOrDefault(t => t.TableName == "withid_2"), true);
				AssertIdentity(schema.Tables.FirstOrDefault(t => t.TableName == "withid_3"), true);
				AssertIdentity(schema.Tables.FirstOrDefault(t => t.TableName == "withoutid_1"), false);
				AssertIdentity(schema.Tables.FirstOrDefault(t => t.TableName == "withoutid_2"), false);
				AssertIdentity(schema.Tables.FirstOrDefault(t => t.TableName == "withoutid_3"), false);
				AssertIdentity(schema.Tables.FirstOrDefault(t => t.TableName == "withoutid_4"), false);

				static void AssertIdentity(TableSchema? table, bool hasIdentity)
				{
					Assert.That(table, Is.Not.Null);

					var pk = table.Columns.Where(c => c.IsPrimaryKey).ToArray();

					Assert.That(pk, Has.Length.EqualTo(1));
					using (Assert.EnterMultipleScope())
					{
						Assert.That(pk[0].ColumnName, Is.EqualTo("x"));
						Assert.That(pk[0].IsIdentity, Is.EqualTo(hasIdentity));
					}
				}
			}
			finally
			{
				db.Execute(@"
DROP TABLE withid_1;
DROP TABLE withid_2;
DROP TABLE withid_3;
DROP TABLE withoutid_1;
DROP TABLE withoutid_2;
DROP TABLE withoutid_3;
DROP TABLE withoutid_4;
");
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4736")]
		public void SchemaCompositeForeignKey([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			try
			{
				db.Execute(@"
CREATE TABLE FirstTable (PkField1 INT, PkField2 INT, AdditionalField INTEGER, PRIMARY KEY (PkField1, PkField2));
CREATE TABLE SecondTable (FkField1 INT, FkField2 INT, FOREIGN KEY (FkField1, FkField2) REFERENCES FirstTable (PkField1, PkField2));
");

				var schema = db.DataProvider.GetSchemaProvider().GetSchema(db);

				var firstTable = schema.Tables.FirstOrDefault(t => t.TableName == "FirstTable");
				var secondTable = schema.Tables.FirstOrDefault(t => t.TableName == "SecondTable");

				Assert.That(firstTable, Is.Not.Null);

				using (Assert.EnterMultipleScope())
				{
					Assert.That(firstTable.Columns.Count(c => c.IsPrimaryKey), Is.EqualTo(2));

					Assert.That(secondTable, Is.Not.Null);
				}

				Assert.That(secondTable.ForeignKeys, Has.Count.EqualTo(1));

				using (Assert.EnterMultipleScope())
				{
					Assert.That(secondTable.ForeignKeys[0].ThisColumns, Has.Count.EqualTo(2));
					Assert.That(secondTable.ForeignKeys[0].OtherColumns, Has.Count.EqualTo(2));
				}
			}
			finally
			{
				db.Execute(@"
DROP TABLE FirstTable;
DROP TABLE SecondTable;
");
			}
		}

		[Table(nameof(GuidListTable))]
		sealed class GuidListRawTable
		{
			[Column(DataType = DataType.Text)  ] public Guid? ValueText { get; set; }
			[Column(DataType = DataType.Binary)] public Guid? ValueBinary { get; set; }

			public static readonly GuidListRawTable[] Data =
			[
				new GuidListRawTable()
				{
					ValueText = TestData.Guid1,
					ValueBinary = TestData.Guid2,
				}
			];
		}

		[Table]
		sealed class GuidListTable
		{
			[Column(DbType = "TEXT")] public Guid? ValueText { get; set; }
			[Column(DbType = "BINARY")] public Guid? ValueBinary { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4808")]
		public void GuidListContainsOnTextAndBinaryColumns([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] bool inline)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(GuidListRawTable.Data);
			db.InlineParameters = inline;

			var listText = new Guid[] { TestData.Guid1 };
			var listBinary = new Guid[] {TestData.Guid2 };

			using (Assert.EnterMultipleScope())
			{
				Assert.That(db.GetTable<GuidListRawTable>().Where(r => listText.Contains(r.ValueText.GetValueOrDefault())).Count(), Is.EqualTo(1));
				Assert.That(db.GetTable<GuidListRawTable>().Where(r => listBinary.Contains(r.ValueBinary.GetValueOrDefault())).Count(), Is.EqualTo(1));
				Assert.That(db.GetTable<GuidListRawTable>().Where(r => r.ValueText.HasValue && listText.Contains(r.ValueText.Value)).Count(), Is.EqualTo(1));
				Assert.That(db.GetTable<GuidListRawTable>().Where(r => r.ValueBinary.HasValue && listBinary.Contains(r.ValueBinary.Value)).Count(), Is.EqualTo(1));

				Assert.That(db.GetTable<GuidListTable>().Where(r => listText.Contains(r.ValueText.GetValueOrDefault())).Count(), Is.EqualTo(1));
				Assert.That(db.GetTable<GuidListTable>().Where(r => listBinary.Contains(r.ValueBinary.GetValueOrDefault())).Count(), Is.EqualTo(1));
				Assert.That(db.GetTable<GuidListTable>().Where(r => r.ValueText.HasValue && listText.Contains(r.ValueText.Value)).Count(), Is.EqualTo(1));
				Assert.That(db.GetTable<GuidListTable>().Where(r => r.ValueBinary.HasValue && listBinary.Contains(r.ValueBinary.Value)).Count(), Is.EqualTo(1));
			}
		}

		[Sql.TableFunction("pragma_table_info")]
		static ITable<PragmaTableInfoTable> PragmaTableInfo(string tableName) => throw new ServerSideOnlyException(nameof(PragmaTableInfo));

		sealed class PragmaTableInfoTable
		{
			public string Name { get; set; } = null!;
		}

		[Table("sqlite_master")]
		sealed class SQLiteMaster
		{
			[Column] public string Name { get; set; } = null!;
		}

		// Stays a gate rather than joining a ThrowsForProvider: the refusal is a capability gap the discussion asks
		// us to close, not a limitation that is correct to declare.
		[ActiveIssue("https://github.com/linq2db/linq2db/discussions/4985", ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "Provider does not support CROSS/OUTER/LATERAL joins.",
			Details = "no-issue: joining a table-valued function needs APPLY semantics, which SQLite's provider flags refuse.")]
		[Test(Description = "https://github.com/linq2db/linq2db/discussions/4985")]
		public void CrossApplyJoin([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = from sqliteMaster in db.GetTable<SQLiteMaster>()
						from pragmaTableInfo in PragmaTableInfo(sqliteMaster.Name)
						select new
						{
							TableName = sqliteMaster.Name,
							PrimaryKeyColumn = pragmaTableInfo.Name
						};

			_ = query.ToArray();
		}

		sealed record RecordDateTable
		{
			public DateTime RecordDate { get; init; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4904")]
		public void InlineDateTimeMaxValueComparison([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] bool inline)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<RecordDateTable>();

			db.Insert(new RecordDateTable { RecordDate = TestData.DateTime.AddDays(-1) });
			db.Insert(new RecordDateTable { RecordDate = TestData.DateTime });
			db.Insert(new RecordDateTable { RecordDate = TestData.DateTime.AddDays(1) });

			db.InlineParameters = true;

			var records1 = tb.Where(r => r.RecordDate <= DateTime.MaxValue).ToList();
			var records2 = tb.Where(r => r.RecordDate <= DateTime.MaxValue.AddMilliseconds(-1)).ToList();

			using (Assert.EnterMultipleScope())
			{
				Assert.That(records1, Has.Count.EqualTo(3));
				Assert.That(records2, Has.Count.EqualTo(3));
			}
		}

		// TODO: Enable AllSQLite when MSSQLite provider is supported. Related: #4117
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5014")]
		public void SchemaWithoutRowIdPrimaryKey([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			db.Execute("DROP TABLE IF EXISTS WithoutRowIdPkTable");
			db.Execute("""
				CREATE TABLE "WithoutRowIdPkTable" (
					"Id" INTEGER NOT NULL PRIMARY KEY,
					"Name" TEXT NOT NULL
				) without rowid;
				""");

			try
			{
				var provider = new SQLiteSchemaProvider();
				var schema   = provider.GetSchema(db);

				var table = schema.Tables.First(x => x.TableName == "WithoutRowIdPkTable");

				Assert.That(table.Columns.Count(x => x.IsPrimaryKey), Is.EqualTo(1));
			}
			finally
			{
				db.Execute("DROP TABLE IF EXISTS WithoutRowIdPkTable");
			}
		}

		// A dedicated SQLite provider whose IN list limit is preset to one value. Using a separate provider
		// instance keeps the limit off the shared per-provider SqlProviderFlags singleton, which a parallel
		// test run would otherwise observe (each provider instance owns its own SqlProviderFlags).
		sealed class LimitedInListSQLiteProvider : SQLiteDataProvider
		{
			public LimitedInListSQLiteProvider(string name, SQLiteProvider provider, int maxInListValuesCount)
				: base(name, provider)
			{
				SqlProviderFlags.MaxInListValuesCount = maxInListValuesCount;
			}
		}

		// IN list splitting lives in BasicSqlBuilder and is provider-agnostic, so one provider covers it.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/228")]
		public void InListSplitByMaxValuesCount([IncludeDataSources(false, TestProvName.AllSQLiteBase)] string context)
		{
			var sqliteProvider = context == ProviderName.SQLiteClassic ? SQLiteProvider.System : SQLiteProvider.Microsoft;
			var dataProvider   = new LimitedInListSQLiteProvider(context + ".MaxInList1", sqliteProvider, maxInListValuesCount: 1);
			var options        = new DataOptions().UseConnectionString(dataProvider, GetConnectionString(context));

			using var db = GetDataConnection(options);

			var ids = new[] { 1, 2 };
			AreEqualWithinDelta(
				GetTypes(context).Where(_ => !ids.Contains(_.ID)),
				db.Types.Where(_ => !ids.Contains(_.ID)));

			// the split list is semantically identical to a single one, so the results alone cannot tell whether
			// the limit was applied at all
			db.LastQuery!.ShouldContain("NOT IN (1) AND");
			db.LastQuery!.ShouldContain("NOT IN (2)");
		}

		[Table("LinqDataTypes", IsColumnAttributeRequired = false)]
		public class LinqDataTypesDateColumn
		{
			public int      ID;
			public decimal  MoneyValue;
			[Column(DataType = DataType.Date)]
			public DateTime DateTimeValue;
			public bool     BoolValue;
			public Guid     GuidValue;
			public Binary?  BinaryValue;
			public short    SmallIntValue;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/488")]
		public void DateParameterUsesDateDbTypeInJoin([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db = GetDataContext(context);
			var commandInterceptor = new SaveCommandInterceptor();
			db.AddInterceptor(commandInterceptor);

			var date = TestData.Date;
			var q = (from t1 in db.GetTable<LinqDataTypesDateColumn>()
					 join t2 in db.GetTable<LinqDataTypesDateColumn>() on t1.ID equals t2.ID
					 where t2.DateTimeValue == date
					 select t2);

			var _ = q.FirstOrDefault();

			var dc = (DataConnection)db;
			commandInterceptor.Parameters.Length.ShouldBe(1);
			commandInterceptor.Parameters.Where(p => p.DbType == DbType.Date).Count().ShouldBe(1);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/488")]
		public void DateParameterUsesDateDbTypeInWhere([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db = GetDataContext(context);
			var commandInterceptor = new SaveCommandInterceptor();
			db.AddInterceptor(commandInterceptor);

			var date = TestData.Date;
			var q = (from t1 in db.GetTable<LinqDataTypesDateColumn>()
					 where t1.DateTimeValue == date
					 select t1);

			var _ = q.FirstOrDefault();

			var dc = (DataConnection)db;
			commandInterceptor.Parameters.Length.ShouldBe(1);
			commandInterceptor.Parameters.Where(p => p.DbType == DbType.Date).Count().ShouldBe(1);
		}

		public static class SQLiteFtsExtensions
		{
			sealed class MatchBuilder : Sql.IExtensionCallBuilder
			{
				public void Build(Sql.ISqlExtensionBuilder builder)
				{
					var method = (MethodInfo) builder.Member;
					var arg = method.GetGenericArguments().Single();

					builder.AddParameter("table_field", new SqlTable(builder.Mapping.GetEntityDescriptor(arg)));
				}
			}

			// ReSharper disable once UnusedTypeParameter
			[Sql.Extension("{table_field} match {match}", BuilderType = typeof(MatchBuilder), IsPredicate = true)]
			public static bool MatchFts<TEntity>([ExprParameter]string match)
			{
				throw new ServerSideOnlyException(nameof(MatchFts));
			}
		}

		[Table("dataFTS")]
		public partial class FtsDataRow
		{
			[Column] public long    Id        { get; set; }
			[Column] public string? FirstName { get; set; }
			[Column] public string? LastName  { get; set; }
			[Column] public string? MidName   { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/773")]
		public void FtsMatchExtensionWithAnonymousProjection([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			db.Execute(@"
DROP TABLE IF EXISTS dataFTS;
CREATE VIRTUAL TABLE dataFTS USING fts4(`ID` INTEGER, `FirstName` TEXT, `LastName` TEXT, `MidName` TEXT )");

			try
			{
				var data = db.GetTable<FtsDataRow>()
						.Select(result =>
						new
						{
							result.FirstName,
							result.MidName,
							result.LastName,
						});

				var query = data.Where(arg => SQLiteFtsExtensions.MatchFts<FtsDataRow>("John*"));
				_ = query.ToList();
			}
			finally
			{
				// cleanup
				db.Execute("DROP TABLE dataFTS");
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/773")]
		public void FtsMatchExtensionFiltersInsertedRows([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			db.Execute(@"
DROP TABLE IF EXISTS dataFTS;
CREATE VIRTUAL TABLE dataFTS USING fts4(`ID` INTEGER, `FirstName` TEXT, `LastName` TEXT, `MidName` TEXT )");

			try
			{
				var data = db.GetTable<FtsDataRow>()
						.Where(arg => SQLiteFtsExtensions.MatchFts<FtsDataRow>("John*"))
						.Select(result =>
						new
						{
							result.FirstName,
							result.MidName,
							result.LastName,
						});

				var list = data.ToList(); // <=THROWS EXCEPTION

				Assert.That(list, Is.Empty);

				db.GetTable<FtsDataRow>().Insert(() => new FtsDataRow { FirstName = "JohnTheRipper" });
				db.GetTable<FtsDataRow>().Insert(() => new FtsDataRow { FirstName = "DoeJohn" });

				list = data.ToList(); // <=THROWS EXCEPTION

				Assert.That(list, Has.Count.EqualTo(1));
				Assert.That(list[0].FirstName, Is.EqualTo("JohnTheRipper"));
			}
			finally
			{
				// cleanup
				db.Execute("DROP TABLE dataFTS");
			}
		}
	}
}
