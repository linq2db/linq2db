using System;
using System.Linq;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	public partial class ParameterTests
	{
		[Table("AllTypes")]
		sealed class AllTypesWithLength
		{
			[Column("varbinaryDataType",                              Length = 1)]  public byte[]? VarBinaryDataType;
			[Column("varcharDataType",   DataType = DataType.VarChar, Length = 20)] public string? VarcharDataType;
			[Column("nvarcharDataType",                               Length = 20)] public string? NVarcharDataType;
		}

		[Table("AllTypes")]
		sealed class AllTypesCustom
		{
			[Column("varbinaryDataType")] public VarBinary? VarBinaryDataType;
			[Column("varcharDataType")]   public VarChar?   VarcharDataType;
			[Column("nvarcharDataType")]  public NVarChar?  NVarcharDataType;
		}

		[Table("AllTypes")]
		sealed class AllTypesCustomWithLength
		{
			[Column("varbinaryDataType", Length = 1)]  public VarBinary? VarBinaryDataType;
			[Column("varcharDataType",   Length = 20)] public VarChar?   VarcharDataType;
			[Column("nvarcharDataType",  Length = 20)] public NVarChar?  NVarcharDataType;
		}

		sealed class AllTypesCustomMaxLength
		{
			public VarBinary? VarBinary;
			public VarChar?   VarChar;
			public NVarChar?  NVarChar;
		}

		sealed class VarChar : CustomBase<string>
		{
			public override string ToString(IFormatProvider? provider)
			{
				return Value;
			}
		}

		sealed class NVarChar : CustomBase<string>
		{
			public override string ToString(IFormatProvider? provider)
			{
				return Value;
			}
		}

		sealed class VarBinary : CustomBase<byte[]>
		{
			public override object ToType(Type conversionType, IFormatProvider? provider)
			{
				if (conversionType == typeof(byte[]))
					return Value;

				throw new NotImplementedException();
			}
		}

		abstract class CustomBase<TValue> : IConvertible
		{
			public TValue Value { get; set; } = default!;

			TypeCode IConvertible.GetTypeCode()
			{
				throw new NotImplementedException();
			}

			bool IConvertible.ToBoolean(IFormatProvider? provider)
			{
				throw new NotImplementedException();
			}

			byte IConvertible.ToByte(IFormatProvider? provider)
			{
				throw new NotImplementedException();
			}

			char IConvertible.ToChar(IFormatProvider? provider)
			{
				throw new NotImplementedException();
			}

			DateTime IConvertible.ToDateTime(IFormatProvider? provider)
			{
				throw new NotImplementedException();
			}

			decimal IConvertible.ToDecimal(IFormatProvider? provider)
			{
				throw new NotImplementedException();
			}

			double IConvertible.ToDouble(IFormatProvider? provider)
			{
				throw new NotImplementedException();
			}

			short IConvertible.ToInt16(IFormatProvider? provider)
			{
				throw new NotImplementedException();
			}

			int IConvertible.ToInt32(IFormatProvider? provider)
			{
				throw new NotImplementedException();
			}

			long IConvertible.ToInt64(IFormatProvider? provider)
			{
				throw new NotImplementedException();
			}

			sbyte IConvertible.ToSByte(IFormatProvider? provider)
			{
				throw new NotImplementedException();
			}

			float IConvertible.ToSingle(IFormatProvider? provider)
			{
				throw new NotImplementedException();
			}

			public virtual string ToString(IFormatProvider? provider)
			{
				throw new NotImplementedException();
			}

			public virtual object ToType(Type conversionType, IFormatProvider? provider)
			{
				throw new NotImplementedException();
			}

			ushort IConvertible.ToUInt16(IFormatProvider? provider)
			{
				throw new NotImplementedException();
			}

			uint IConvertible.ToUInt32(IFormatProvider? provider)
			{
				throw new NotImplementedException();
			}

			ulong IConvertible.ToUInt64(IFormatProvider? provider)
			{
				throw new NotImplementedException();
			}
		}

		[Test]
		public void SqlServerNVarChar4000ParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);
			var p = "abc";

			var query =  db.GetTable<Person>().Where(t => t.FirstName == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(4000)"));
		}

		[Test]
		public void SqlServerVarChar8000ParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);
			var p = "abc";

			var query =  db.GetTable<AllTypes>().Where(t => t.VarcharDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(8000)"));
		}

		[Test]
		public void SqlServerVarBinary8000ParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);
			var p = new byte[] { 1 };

			var query =  db.GetTable<AllTypes>().Where(t => t.VarBinaryDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(8000)"));
		}

		[Test]
		public void SqlServerNVarCharKnownParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);
			var p = "abc";

			var query =  db.GetTable<AllTypesWithLength>().Where(t => t.NVarcharDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(20)"));
		}

		[Test]
		public void SqlServerVarCharKnownParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);
			var p = "abc";

			var query =  db.GetTable<AllTypesWithLength>().Where(t => t.VarcharDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(20)"));
		}

		[Test]
		public void SqlServerVarBinaryKnownParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);
			var p = new byte[] { 1 };

			var query =  db.GetTable<AllTypesWithLength>().Where(t => t.VarBinaryDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(1)"));
		}

		[Test]
		public void SqlServerNVarCharKnownOverflowParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);
			var p = "abcdeabcdeabcdeabcde1";

			var query =  db.GetTable<AllTypesWithLength>().Where(t => t.NVarcharDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(4000)"));
		}

		[Test]
		public void SqlServerVarCharKnownOverflowParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);
			var p = "abcdeabcdeabcdeabcde1";

			var query =  db.GetTable<AllTypesWithLength>().Where(t => t.VarcharDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(8000)"));
		}

		[Test]
		public void SqlServerVarBinaryKnownOverflowParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);
			var p = new byte[] { 1, 2 };

			var query =  db.GetTable<AllTypesWithLength>().Where(t => t.VarBinaryDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(8000)"));
		}

		[Test]
		public void SqlServerCustomNVarChar4000ParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema);
			var p = new NVarChar() { Value = "abc" };

			var query =  db.GetTable<AllTypesCustom>().Where(t => t.NVarcharDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("NVarChar(max) -- String"));
		}

		[Test]
		public void SqlServerCustomVarChar8000ParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema);
			var p = new VarChar() { Value = "abc" };

			var query =  db.GetTable<AllTypesCustom>().Where(t => t.VarcharDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring(" VarChar(max) -- AnsiString"));
		}

		[Test]
		public void SqlServerCustomVarBinary8000ParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema);
			var p = new VarBinary() { Value = new byte[] { 1 } };

			var query =  db.GetTable<AllTypesCustom>().Where(t => t.VarBinaryDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("VarBinary(max) -- Binary"));
		}

		[Test]
		public void SqlServerCustomNVarCharKnownParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema);
			var p = new NVarChar() { Value = "abc" };

			var query =  db.GetTable<AllTypesCustomWithLength>().Where(t => t.NVarcharDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("NVarChar(max) -- String"));
		}

		[Test]
		public void SqlServerCustomVarCharKnownParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema);
			var p = new VarChar() { Value = "abc" };

			var query =  db.GetTable<AllTypesCustomWithLength>().Where(t => t.VarcharDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring(" VarChar(max) -- AnsiString"));
		}

		[Test]
		public void SqlServerCustomVarBinaryKnownParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema);
			var p = new VarBinary() { Value = new byte[] { 1 } };

			var query =  db.GetTable<AllTypesCustomWithLength>().Where(t => t.VarBinaryDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("VarBinary(max) -- Binary"));
		}

		[Test]
		public void SqlServerCustomNVarCharKnownOverflowParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema);
			var p = new NVarChar() { Value = "abcdeabcdeabcdeabcde1" };

			var query =  db.GetTable<AllTypesCustomWithLength>().Where(t => t.NVarcharDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("NVarChar(max) -- String"));
		}

		[Test]
		public void SqlServerCustomVarCharKnownOverflowParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema);
			var p = new VarChar() { Value = "abcdeabcdeabcdeabcde1" };

			var query =  db.GetTable<AllTypesCustomWithLength>().Where(t => t.VarcharDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring(" VarChar(max) -- AnsiString"));
		}

		[Test]
		public void SqlServerCustomVarBinaryKnownOverflowParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema);
			var p = new VarBinary() { Value = new byte[] { 1, 2 } };

			var query =  db.GetTable<AllTypesCustomWithLength>().Where(t => t.VarBinaryDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("VarBinary(max) -- Binary"));
		}

		[Test]
		public void SqlServerCustomNVarCharMaxOverflowParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema);
			using var table = db.CreateLocalTable<AllTypesCustomMaxLength>();
			var value = new string('я', 5000);
			table.Insert(() => new AllTypesCustomMaxLength()
			{
				NVarChar = new NVarChar() { Value = value }
			});

			var records = table.ToList();
			var p = new NVarChar() { Value = value };

			var query =  table.Where(t => t.NVarChar == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(records, Has.Count.EqualTo(1));
			Assert.That(records[0].NVarChar, Is.Not.Null);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(records[0].NVarChar!.Value, Is.EqualTo(value));
				Assert.That(sql, Does.Contain("NVarChar(max) -- String"));
			}
		}

		[Test]
		public void SqlServerCustomVarCharMaxOverflowParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema);
			using var table = db.CreateLocalTable<AllTypesCustomMaxLength>();
			var value = new string('z', 10000);
			table.Insert(() => new AllTypesCustomMaxLength()
			{
				VarChar = new VarChar() { Value = value }
			});

			var records = table.ToList();
			var p = new VarChar() { Value = value };

			var query =  table.Where(t => t.VarChar == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(records, Has.Count.EqualTo(1));
			Assert.That(records[0].VarChar, Is.Not.Null);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(records[0].VarChar!.Value, Is.EqualTo(value));
				Assert.That(sql, Contains.Substring(" VarChar(max) -- AnsiString"));
			}
		}

		[Test]
		public void SqlServerCustomVarBinaryMaxOverflowParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema);
			using var table = db.CreateLocalTable<AllTypesCustomMaxLength>();
			var value = new byte[10000];
			for (var i = 0; i < value.Length; i++)
				value[i] = (byte)(i % 256);

			table.Insert(() => new AllTypesCustomMaxLength()
			{
				VarBinary = new VarBinary() { Value = value }
			});

			var records = table.ToList();
			var p = new VarBinary() { Value = value };

			var query =  table.Where(t => t.VarBinary == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(records, Has.Count.EqualTo(1));
			Assert.That(records[0].VarBinary, Is.Not.Null);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(records[0].VarBinary!.Value, Is.EqualTo(value));
				Assert.That(sql, Does.Contain("VarBinary(max) -- Binary"));
			}
		}

		[Test]
		public void SqlServerCustomNVarChar4000ParameterSizeAsDataParameter([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema, true);
			var p = new NVarChar() { Value = "abc" };

			var query = db.GetTable<AllTypesCustom>().Where(t => t.NVarcharDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(4000)"));
		}

		[Test]
		public void SqlServerCustomVarChar8000ParameterSizeAsDataParameter([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema, true);
			var p = new VarChar() { Value = "abc" };

			var query = db.GetTable<AllTypesCustom>().Where(t => t.VarcharDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(8000)"));
		}

		[Test]
		public void SqlServerCustomVarBinary8000ParameterSizeAsDataParameter([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema, true);
			var p = new VarBinary() { Value = new byte[] { 1 } };

			var query = db.GetTable<AllTypesCustom>().Where(t => t.VarBinaryDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(8000)"));
		}

		[Test]
		public void SqlServerCustomNVarCharKnownParameterSizeAsDataParameter([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema, true);
			var p = new NVarChar() { Value = "abc" };

			var query = db.GetTable<AllTypesCustomWithLength>().Where(t => t.NVarcharDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(20)"));
		}

		[Test]
		public void SqlServerCustomVarCharKnownParameterSizeAsDataParameter([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema("123"));
			SetupCustomTypes(db.MappingSchema, true);
			var p = new VarChar() { Value = "abc" };

			var query = db.GetTable<AllTypesCustomWithLength>().Where(t => t.VarcharDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(20)"));
		}

		[Test]
		public void SqlServerCustomVarBinaryKnownParameterSizeAsDataParameter([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema, true);
			var p = new VarBinary() { Value = new byte[] { 1 } };

			var query = db.GetTable<AllTypesCustomWithLength>().Where(t => t.VarBinaryDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(1)"));
		}

		[Test]
		public void SqlServerCustomNVarCharKnownOverflowParameterSizeAsDataParameter([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema, true);
			var p = new NVarChar() { Value = "abcdeabcdeabcdeabcde1" };

			var query = db.GetTable<AllTypesCustomWithLength>().Where(t => t.NVarcharDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(4000)"));
		}

		[Test]
		public void SqlServerCustomVarCharKnownOverflowParameterSizeAsDataParameter([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema, true);
			var p = new VarChar() { Value = "abcdeabcdeabcdeabcde1" };

			var query = db.GetTable<AllTypesCustomWithLength>().Where(t => t.VarcharDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(8000)"));
		}

		[Test]
		public void SqlServerCustomVarBinaryKnownOverflowParameterSizeAsDataParameter([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema, true);
			var p = new VarBinary() { Value = new byte[] { 1, 2 } };

			var query = db.GetTable<AllTypesCustomWithLength>().Where(t => t.VarBinaryDataType == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(8000)"));
		}

		[Test]
		public void SqlServerCustomNVarCharMaxOverflowParameterSizeAsDataParameter([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema, true);

			using var table = db.CreateLocalTable<AllTypesCustomMaxLength>();
			var value = new string('я', 5000);
			table.Insert(() => new AllTypesCustomMaxLength()
			{
				NVarChar = new NVarChar() { Value = value }
			});

			var records = table.ToList();
			var p = new NVarChar() { Value = value };

			var query = table.Where(t => t.NVarChar == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(records, Has.Count.EqualTo(1));
			Assert.That(records[0].NVarChar, Is.Not.Null);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(records[0].NVarChar!.Value, Is.EqualTo(value));
				Assert.That(sql, Does.Contain("NVarChar(max) -- String"));
			}
		}

		[Test]
		public void SqlServerCustomVarCharMaxOverflowParameterSizeAsDataParameter([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema, true);
			using var table = db.CreateLocalTable<AllTypesCustomMaxLength>();
			var value = new string('z', 10000);
			table.Insert(() => new AllTypesCustomMaxLength()
			{
				VarChar = new VarChar() { Value = value }
			});

			var records = table.ToList();
			var p = new VarChar() { Value = value };

			var query = table.Where(t => t.VarChar == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(records, Has.Count.EqualTo(1));
			Assert.That(records[0].VarChar, Is.Not.Null);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(records[0].VarChar!.Value, Is.EqualTo(value));
				Assert.That(sql, Does.Contain(" VarChar(max) -- AnsiString"));
			}
		}

		[Test]
		public void SqlServerCustomVarBinaryMaxOverflowParameterSizeAsDataParameter([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			SetupCustomTypes(db.MappingSchema, true);
			using var table = db.CreateLocalTable<AllTypesCustomMaxLength>();
			var value = new byte[10000];
			for (var i = 0; i < value.Length; i++)
				value[i] = (byte)(i % 256);

			table.Insert(() => new AllTypesCustomMaxLength()
			{
				VarBinary = new VarBinary() { Value = value }
			});

			var records = table.ToList();
			var p = new VarBinary() { Value = value };

			var query = table.Where(t => t.VarBinary == p);
			query.ToArray();
			var sql = GetCurrentBaselines();

			Assert.That(records, Has.Count.EqualTo(1));
			Assert.That(records[0].VarBinary, Is.Not.Null);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(records[0].VarBinary!.Value, Is.EqualTo(value));
				Assert.That(sql, Does.Contain("VarBinary(max) -- Binary"));
			}
		}

		sealed class LengthRow
		{
			[Column] public int Length { get; set; }
		}

		// SQL Server only: concatenating two non-max strings gives a non-max result capped at 4000 / 8000;
		// the result keeps all characters only when the parameter is declared (max)
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6648")]
		public void SqlServerNVarCharMaxDataParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context, [Values(-1, int.MaxValue)] int size)
		{
			using var db = GetDataContext(context);
			var p = new DataParameter("p", "abc", DataType.NVarChar) { Size = size };

			var row = db
				.FromSql<LengthRow>("SELECT LEN({0} + REPLICATE(N'x', 4000)) AS [Length]", p)
				.Single();

			row.Length.ShouldBe(4003);
		}

		// SQL Server only: see SqlServerNVarCharMaxDataParameterSize
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6648")]
		public void SqlServerVarCharMaxDataParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context, [Values(-1, int.MaxValue)] int size)
		{
			using var db = GetDataContext(context);
			var p = new DataParameter("p", "abc", DataType.VarChar) { Size = size };

			var row = db
				.FromSql<LengthRow>("SELECT LEN({0} + REPLICATE('x', 8000)) AS [Length]", p)
				.Single();

			row.Length.ShouldBe(8003);
		}

		// SQL Server only: see SqlServerNVarCharMaxDataParameterSize
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6648")]
		public void SqlServerVarBinaryMaxDataParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context, [Values(-1, int.MaxValue)] int size)
		{
			using var db = GetDataContext(context);
			var p = new DataParameter("p", new byte[] { 1, 2, 3 }, DataType.VarBinary) { Size = size };

			var row = db
				.FromSql<LengthRow>("SELECT DATALENGTH({0} + CAST(REPLICATE('x', 8000) AS VARBINARY(8000))) AS [Length]", p)
				.Single();

			row.Length.ShouldBe(8003);
		}

		[Table]
		sealed class MaxLengthColumns
		{
			[PrimaryKey]                                                   public int     ID        { get; set; }
			[Column(DataType = DataType.NVarChar,  Length = int.MaxValue)] public string? NVarChar  { get; set; }
			[Column(DataType = DataType.VarChar,   Length = int.MaxValue)] public string? VarChar   { get; set; }
			[Column(DataType = DataType.VarBinary, Length = int.MaxValue)] public byte[]? VarBinary { get; set; }
		}

		// SQL Server only: its data provider picks the parameter size from the declared length
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6648")]
		public void SqlServerMaxLengthColumnParameterSize([IncludeDataSources(TestProvName.AllSqlServer)] string context, [Values(3, 10000)] int length)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<MaxLengthColumns>();

			var interceptor = new SaveCommandInterceptor();
			db.AddInterceptor(interceptor);

			var str    = new string('a', length);
			var binary = new byte[length];

			_ = table
				.Where(t => t.NVarChar == str)
				.ToList();

			var nVarChar = interceptor.Parameters.ShouldHaveSingleItem();
			nVarChar.Size.ShouldBe(-1);

			_ = table
				.Where(t => t.VarChar == str)
				.ToList();

			var varChar = interceptor.Parameters.ShouldHaveSingleItem();
			varChar.Size.ShouldBe(-1);

			_ = table
				.Where(t => t.VarBinary == binary)
				.ToList();

			var varBinary = interceptor.Parameters.ShouldHaveSingleItem();
			varBinary.Size.ShouldBe(-1);
		}

		// SQL Server only: a returned value is cut at the declared parameter size, so 5000 characters come back whole only through (max)
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6648")]
		public void SqlServerMaxInputOutputParameter([IncludeDataSources(TestProvName.AllSqlServer)] string context, [Values(-1, int.MaxValue)] int size)
		{
			using var db = GetDataConnection(context);

			var p = new DataParameter("p", "abc", DataType.NVarChar)
			{
				Direction = System.Data.ParameterDirection.InputOutput,
				Size      = size,
			};

			db.Execute("SET @p = REPLICATE(CAST(N'x' AS NVARCHAR(MAX)), 5000)", p);

			var value = p.Value.ShouldBeOfType<string>();
			value.Length.ShouldBe(5000);
		}

		// SQL Server only: (max) is its type syntax
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6648")]
		public void SqlServerMaxParameterTrace([IncludeDataSources(TestProvName.AllSqlServer)] string context, [Values] bool isNull)
		{
			using var db = GetDataConnection(context);

			var str    = isNull ? null : "abc";
			var binary = isNull ? null : new byte[] { 1, 2, 3 };

			db.Execute(
				"SELECT @n, @v, @b",
				new DataParameter("n", str,    DataType.NVarChar)  { Size = -1 },
				new DataParameter("v", str,    DataType.VarChar)   { Size = -1 },
				new DataParameter("b", binary, DataType.VarBinary) { Size = -1 });

			var sql = GetCurrentBaselines();

			sql.ShouldContain("DECLARE @n NVarChar(max) -- String");
			sql.ShouldContain("DECLARE @v VarChar(max) -- AnsiString");
			sql.ShouldContain("DECLARE @b VarBinary(max) -- Binary");
		}

		private void SetupCustomTypes(MappingSchema ms, bool asDataParameter = false)
		{
			ms.AddScalarType(typeof(VarBinary), DataType.VarBinary);
			ms.AddScalarType(typeof(VarChar),   DataType.VarChar);
			ms.AddScalarType(typeof(NVarChar),  DataType.NVarChar);

			ms.SetConvertExpression<string, VarChar>  (v => new () { Value = v });
			ms.SetConvertExpression<string, NVarChar> (v => new () { Value = v });
			ms.SetConvertExpression<byte[], VarBinary>(v => new () { Value = v });

			if (!asDataParameter)
			{
				ms.SetConvertExpression<VarChar?,   string?>(v => v == null ? null : v.Value);
				ms.SetConvertExpression<NVarChar?,  string?>(v => v == null ? null : v.Value);
				ms.SetConvertExpression<VarBinary?, byte[]?>(v => v == null ? null : v.Value);
			}
			else
			{
				ms.SetConvertExpression<VarChar?,   DataParameter?>(v => v == null ? null : DataParameter.VarChar  (null, v.Value));
				ms.SetConvertExpression<NVarChar?,  DataParameter?>(v => v == null ? null : DataParameter.NVarChar (null, v.Value));
				ms.SetConvertExpression<VarBinary?, DataParameter?>(v => v == null ? null : DataParameter.VarBinary(null, v.Value));
			}
		}

		[Test]
		public void CombinedTest([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			SqlServerCustomVarCharKnownParameterSizeAsDataParameter(context);
			SqlServerCustomVarCharMaxOverflowParameterSize(context);
		}
	}
}
