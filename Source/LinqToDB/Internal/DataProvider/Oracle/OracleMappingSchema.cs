using System;
using System.Data.Linq;
using System.Globalization;
using System.Linq.Expressions;
using System.Text;

using LinqToDB.Common;
using LinqToDB.DataProvider.Oracle;
using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Mapping;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.Oracle
{
	public sealed class OracleMappingSchema : LockedMappingSchema
	{
#if SUPPORTS_COMPOSITE_FORMAT
		private static readonly CompositeFormat DATE_FORMAT     = CompositeFormat.Parse("DATE '{0:yyyy-MM-dd}'");
		private static readonly CompositeFormat DATETIME_FORMAT = CompositeFormat.Parse("TO_DATE('{0:yyyy-MM-dd HH:mm:ss}', 'YYYY-MM-DD HH24:MI:SS')");

		private static readonly CompositeFormat TIMESTAMP0_FORMAT = CompositeFormat.Parse("TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss}'");
		private static readonly CompositeFormat TIMESTAMP1_FORMAT = CompositeFormat.Parse("TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.f}'");
		private static readonly CompositeFormat TIMESTAMP2_FORMAT = CompositeFormat.Parse("TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.ff}'");
		private static readonly CompositeFormat TIMESTAMP3_FORMAT = CompositeFormat.Parse("TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.fff}'");
		private static readonly CompositeFormat TIMESTAMP4_FORMAT = CompositeFormat.Parse("TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.ffff}'");
		private static readonly CompositeFormat TIMESTAMP5_FORMAT = CompositeFormat.Parse("TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.fffff}'");
		private static readonly CompositeFormat TIMESTAMP6_FORMAT = CompositeFormat.Parse("TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.ffffff}'");
		private static readonly CompositeFormat TIMESTAMP7_FORMAT = CompositeFormat.Parse("TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.fffffff}'");

		private static readonly CompositeFormat TIMESTAMPTZ0_FORMAT = CompositeFormat.Parse("TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss zzz}'");
		private static readonly CompositeFormat TIMESTAMPTZ1_FORMAT = CompositeFormat.Parse("TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.f zzz}'");
		private static readonly CompositeFormat TIMESTAMPTZ2_FORMAT = CompositeFormat.Parse("TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.ff zzz}'");
		private static readonly CompositeFormat TIMESTAMPTZ3_FORMAT = CompositeFormat.Parse("TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.fff zzz}'");
		private static readonly CompositeFormat TIMESTAMPTZ4_FORMAT = CompositeFormat.Parse("TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.ffff zzz}'");
		private static readonly CompositeFormat TIMESTAMPTZ5_FORMAT = CompositeFormat.Parse("TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.fffff zzz}'");
		private static readonly CompositeFormat TIMESTAMPTZ6_FORMAT = CompositeFormat.Parse("TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.ffffff zzz}'");
		private static readonly CompositeFormat TIMESTAMPTZ7_FORMAT = CompositeFormat.Parse("TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.fffffff zzz}'");
#else
		private const string DATE_FORMAT = "DATE '{0:yyyy-MM-dd}'";

		private const string DATETIME_FORMAT = "TO_DATE('{0:yyyy-MM-dd HH:mm:ss}', 'YYYY-MM-DD HH24:MI:SS')";

		private const string TIMESTAMP0_FORMAT = "TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss}'";
		private const string TIMESTAMP1_FORMAT = "TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.f}'";
		private const string TIMESTAMP2_FORMAT = "TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.ff}'";
		private const string TIMESTAMP3_FORMAT = "TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.fff}'";
		private const string TIMESTAMP4_FORMAT = "TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.ffff}'";
		private const string TIMESTAMP5_FORMAT = "TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.fffff}'";
		private const string TIMESTAMP6_FORMAT = "TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.ffffff}'";
		private const string TIMESTAMP7_FORMAT = "TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.fffffff}'";

		private const string TIMESTAMPTZ0_FORMAT = "TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss zzz}'";
		private const string TIMESTAMPTZ1_FORMAT = "TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.f zzz}'";
		private const string TIMESTAMPTZ2_FORMAT = "TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.ff zzz}'";
		private const string TIMESTAMPTZ3_FORMAT = "TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.fff zzz}'";
		private const string TIMESTAMPTZ4_FORMAT = "TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.ffff zzz}'";
		private const string TIMESTAMPTZ5_FORMAT = "TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.fffff zzz}'";
		private const string TIMESTAMPTZ6_FORMAT = "TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.ffffff zzz}'";
		private const string TIMESTAMPTZ7_FORMAT = "TIMESTAMP '{0:yyyy-MM-dd HH:mm:ss.fffffff zzz}'";
#endif

		OracleMappingSchema() : base(ProviderName.Oracle)
		{
			ColumnNameComparer = StringComparer.OrdinalIgnoreCase;

			SetDataType(typeof(Guid),   DataType.Guid);
			SetDataType(typeof(string),  new SqlDataType(DataType.VarChar, typeof(string), 255));
			SetDataType(typeof(decimal), new SqlDataType(DataType.Decimal, typeof(decimal), 28, 10));

			SetConvertExpression<decimal,TimeSpan>(v => new TimeSpan((long)v));

			SetValueToSqlConverter(typeof(Guid),           (sb, _,_,v) => ConvertBinaryToSql        (sb,     ((Guid)   v).ToByteArray()));
			SetValueToSqlConverter(typeof(DateTime),       (sb,dt,_,v) => ConvertDateTimeToSql      (sb, dt, (DateTime)v));
			SetValueToSqlConverter(typeof(DateTimeOffset), (sb,dt,_,v) => ConvertDateTimeOffsetToSql(sb, dt, (DateTimeOffset)v));
			SetValueToSqlConverter(typeof(string)        , (sb,dt,_,v) => ConvertStringToSql        (sb, dt, (string)v));
			SetValueToSqlConverter(typeof(char)          , (sb, _,_,v) => ConvertCharToSql          (sb,     (char)v));
			SetValueToSqlConverter(typeof(byte[]),         (sb, _,_,v) => ConvertBinaryToSql        (sb,     (byte[])v));
			SetValueToSqlConverter(typeof(Binary),         (sb, _,_,v) => ConvertBinaryToSql        (sb,     ((Binary)v).ToArray()));

#if SUPPORTS_DATEONLY
			SetValueToSqlConverter(typeof(DateOnly),       (sb,dt,_,v) => ConvertDateOnlyToSql(sb, (DateOnly)v));
#endif

			// adds floating point special values support
			SetValueToSqlConverter(typeof(float), (sb,_,_,v) =>
			{
				var f = (float)v;
				if (float.IsNaN(f))
					sb.Append("BINARY_FLOAT_NAN");
				else if (FloatingPointHelper.IsNegativeInfinity(f))
					sb.Append("-BINARY_FLOAT_INFINITY");
				else if (FloatingPointHelper.IsPositiveInfinity(f))
					sb.Append("BINARY_FLOAT_INFINITY");
				else
					sb.AppendFormat(CultureInfo.InvariantCulture, "{0:G9}", f);
			});
			SetValueToSqlConverter(typeof(double), (sb,_,_,v) =>
			{
				var d = (double)v;
				if (double.IsNaN(d))
					sb.Append("BINARY_DOUBLE_NAN");
				else if (FloatingPointHelper.IsNegativeInfinity(d))
					sb.Append("-BINARY_DOUBLE_INFINITY");
				else if (FloatingPointHelper.IsPositiveInfinity(d))
					sb.Append("BINARY_DOUBLE_INFINITY");
				else
					sb.AppendFormat(CultureInfo.InvariantCulture, "{0:G17}D", d);
			});
		}

		static void ConvertBinaryToSql(StringBuilder stringBuilder, byte[] value)
		{
			stringBuilder
				.Append("HEXTORAW('")
				.AppendByteArrayAsHexViaLookup32(value);

			stringBuilder.Append("')");
		}

		static readonly Action<StringBuilder, int> AppendConversionAction = AppendConversion;

		static void AppendConversion(StringBuilder stringBuilder, int value)
		{
			stringBuilder.Append(CultureInfo.InvariantCulture, $"chr({value})");
		}

		internal static void ConvertStringToSql(StringBuilder stringBuilder, SqlDataType type, string value)
		{
			string? prefix = null;
			switch (type.Type.DataType)
			{
				case DataType.Text    : stringBuilder.Append("TO_CLOB(");  break;
				case DataType.NText   : stringBuilder.Append("TO_NCLOB("); break;
				case DataType.NVarChar:
				case DataType.NChar   : prefix = "N"; break;
			}

			if (IsAscii(value))
				DataTools.ConvertStringToSql(stringBuilder, "||", prefix, AppendConversionAction, value, null);
			else
				BuildUnicodeString(stringBuilder, value, national: prefix != null || type.Type.DataType == DataType.NText);

			switch (type.Type.DataType)
			{
				case DataType.Text :
				case DataType.NText: stringBuilder.Append(')'); break;
			}
		}

		static void ConvertCharToSql(StringBuilder stringBuilder, char value)
		{
			if (value < 0x80)
				DataTools.ConvertCharToSql(stringBuilder, "'", AppendConversionAction, value);
			else
				BuildUnicodeString(stringBuilder, value.ToString(), national: false);
		}

		// a string written as PL/SQL text (the argument of EXECUTE IMMEDIATE): no CHAR(n) cast, which PL/SQL refuses and
		// which dynamic SQL text does not need, and VARCHAR2, as Oracle 11 refuses NVARCHAR2 dynamic SQL (PLS-00382)
		internal static void ConvertPlSqlStringToSql(StringBuilder stringBuilder, string value)
		{
			if (IsAscii(value))
				DataTools.ConvertStringToSql(stringBuilder, "||", null, AppendConversionAction, value, null);
			else
				BuildUnicodeString(stringBuilder, value, national: false, castToLiteralType: false);
		}

		static bool IsAscii(string value)
		{
			foreach (var c in value)
				if (c >= 0x80)
					return false;

			return true;
		}

		// On an 8-bit database charset the driver maps a character it cannot encode to a look-alike, and U+FF07 or U+2019
		// can become the apostrophe that ends the literal. Text with a character above ASCII is written through UNISTR, whose
		// argument is ASCII only, and cast back to the CHAR(n) / NCHAR(n) a text literal has, so blank-padded comparison
		// semantics stay those of a literal. UNISTR takes at most 4000 bytes, so longer text is concatenated from parts.
		static void BuildUnicodeString(StringBuilder stringBuilder, string value, bool national, bool castToLiteralType = true)
		{
			const int MaxCastLength = 500; // CHAR(n CHAR) / NCHAR(n) stay under 2000 bytes for any charset
			const int PartLength    = 700; // up to 5 ASCII characters per character, under 4000 per UNISTR argument

			// CHAR(n) counts characters: a surrogate pair is one, or the cast would pad a trailing space
			var length = value.Length;

			for (var i = 1; i < value.Length; i++)
				if (char.IsLowSurrogate(value[i]) && char.IsHighSurrogate(value[i - 1]))
					length--;

			var cast = castToLiteralType && length <= MaxCastLength;

			if (cast)
				stringBuilder.Append("CAST(");
			else if (!national)
				stringBuilder.Append("TO_CHAR(");

			for (var start = 0; start < value.Length; start += PartLength)
			{
				if (start > 0)
					stringBuilder.Append(" || ");

				stringBuilder.Append("UNISTR('");

				for (var i = start; i < Math.Min(start + PartLength, value.Length); i++)
				{
					var c = value[i];

					if (c is '\\' or '\'' or < (char)0x20 or >= (char)0x80)
						stringBuilder.Append('\\').Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
					else
						stringBuilder.Append(c);
				}

				stringBuilder.Append("')");
			}

			if (cast)
				stringBuilder.Append(CultureInfo.InvariantCulture, $" AS {(national ? "NCHAR" : "CHAR")}({length}{(national ? "" : " CHAR")}))");
			else if (!national)
				stringBuilder.Append(')');
		}

		public override LambdaExpression? TryGetConvertExpression(Type from, Type to)
		{
			if (to.IsEnum && from == typeof(decimal))
			{
				var type = Converter.GetDefaultMappingFromEnumType(this, to);

				if (type != null)
				{
					var fromDecimalToType = GetConvertExpression(from, type, false)!;
					var fromTypeToEnum    = GetConvertExpression(type, to,   false)!;

					return Expression.Lambda(
						fromTypeToEnum.GetBody(fromDecimalToType.Body),
						fromDecimalToType.Parameters);
				}
			}

			return base.TryGetConvertExpression(from, to);
		}

		static void ConvertDateTimeToSql(StringBuilder stringBuilder, SqlDataType dataType, DateTime value)
		{
#if SUPPORTS_COMPOSITE_FORMAT
			CompositeFormat format;
#else
			string format;
#endif
			switch (dataType.Type.DataType)
			{
				case DataType.Date:
					format = DATE_FORMAT;
					break;
				case DataType.DateTimeOffset:
					// just use UTC literal
					value = value.ToUniversalTime();
					goto case DataType.DateTime2;
				case DataType.DateTime2:
					format = dataType.Type.Precision switch
					{
						0    => TIMESTAMP0_FORMAT,
						1    => TIMESTAMP1_FORMAT,
						2    => TIMESTAMP2_FORMAT,
						3    => TIMESTAMP3_FORMAT,
						4    => TIMESTAMP4_FORMAT,
						5    => TIMESTAMP5_FORMAT,
						// .net types doesn't support more than 7 digits, so it doesn't make sense to generate 8/9
						>= 7 => TIMESTAMP7_FORMAT,
						_    => TIMESTAMP6_FORMAT,
					};
					break;
				case DataType.DateTime:
				default:
					format = DATETIME_FORMAT;
					break;
			}

			stringBuilder.AppendFormat(CultureInfo.InvariantCulture, format, value);
		}

		static void ConvertDateTimeOffsetToSql(StringBuilder stringBuilder, SqlDataType dataType, DateTimeOffset value)
		{
#if SUPPORTS_COMPOSITE_FORMAT
			CompositeFormat format;
#else
			string format;
#endif
			switch (dataType.Type.DataType)
			{
				case DataType.Date:
				case DataType.DateTime:
				case DataType.DateTime2:
					// zone-less target: normalize to UTC instant (offset cannot be represented in the column)
					ConvertDateTimeToSql(stringBuilder, dataType, value.UtcDateTime);
					return;

				case DataType.DateTimeOffset:
				default:
					format = dataType.Type.Precision switch
					{
						0    => TIMESTAMPTZ0_FORMAT,
						1    => TIMESTAMPTZ1_FORMAT,
						2    => TIMESTAMPTZ2_FORMAT,
						3    => TIMESTAMPTZ3_FORMAT,
						4    => TIMESTAMPTZ4_FORMAT,
						5    => TIMESTAMPTZ5_FORMAT,
						// .net types doesn't support more than 7 digits, so it doesn't make sense to generate 8/9
						>= 7 => TIMESTAMPTZ7_FORMAT,
						_    => TIMESTAMPTZ6_FORMAT,
					};
					break;
			}

			stringBuilder.AppendFormat(CultureInfo.InvariantCulture, format, value);
		}

#if SUPPORTS_DATEONLY
		static void ConvertDateOnlyToSql(StringBuilder stringBuilder, DateOnly value)
		{
			stringBuilder.AppendFormat(CultureInfo.InvariantCulture, DATE_FORMAT, value);
		}
#endif

		internal static readonly OracleMappingSchema Instance = new ();

		public sealed class NativeMappingSchema() : LockedMappingSchema(ProviderName.OracleNative, OracleProviderAdapter.GetInstance(OracleProvider.Native).MappingSchema, Instance);

		public sealed class ManagedMappingSchema() : LockedMappingSchema(ProviderName.OracleManaged, OracleProviderAdapter.GetInstance(OracleProvider.Managed).MappingSchema, Instance);

		public sealed class DevartMappingSchema() : LockedMappingSchema(ProviderName.OracleDevart, OracleProviderAdapter.GetInstance(OracleProvider.Devart).MappingSchema, Instance);

		public sealed class Native11MappingSchema() : LockedMappingSchema(ProviderName.Oracle11Native, OracleProviderAdapter.GetInstance(OracleProvider.Native).MappingSchema, Instance);

		public sealed class Managed11MappingSchema() : LockedMappingSchema(ProviderName.Oracle11Managed, OracleProviderAdapter.GetInstance(OracleProvider.Managed).MappingSchema, Instance);

		public sealed class Devart11MappingSchema() : LockedMappingSchema(ProviderName.Oracle11Devart, OracleProviderAdapter.GetInstance(OracleProvider.Devart).MappingSchema, Instance);

		sealed class OracleRemoteMappingSchema(string configuration) : LockedMappingSchema(configuration, Instance);

		static readonly OracleRemoteMappingSchema _oracleNativeMappingSchema    = new (ProviderName.OracleNative);
		static readonly OracleRemoteMappingSchema _oracleManagedMappingSchema   = new (ProviderName.OracleManaged);
		static readonly OracleRemoteMappingSchema _oracleDevartMappingSchema    = new (ProviderName.OracleDevart);
		static readonly OracleRemoteMappingSchema _oracleNative11MappingSchema  = new (ProviderName.Oracle11Native);
		static readonly OracleRemoteMappingSchema _oracleManaged11MappingSchema = new (ProviderName.Oracle11Managed);
		static readonly OracleRemoteMappingSchema _oracleDevart11MappingSchema  = new (ProviderName.Oracle11Devart);

		internal static MappingSchema GetRemoteMappingSchema(Type type)
		{
			if (type == typeof(NativeMappingSchema))    return _oracleNativeMappingSchema;
			if (type == typeof(ManagedMappingSchema))   return _oracleManagedMappingSchema;
			if (type == typeof(DevartMappingSchema))    return _oracleDevartMappingSchema;
			if (type == typeof(Native11MappingSchema))  return _oracleNative11MappingSchema;
			if (type == typeof(Managed11MappingSchema)) return _oracleManaged11MappingSchema;
			if (type == typeof(Devart11MappingSchema))  return _oracleDevart11MappingSchema;

			throw new InvalidOperationException($"Unknown Oracle mapping schema type: {type.FullName}");
		}
	}
}
