using System;
using System.Collections;
using System.Collections.Generic;
using System.Data.Linq;
using System.Globalization;
using System.Linq.Expressions;
using System.Net;
using System.Net.NetworkInformation;
using System.Numerics;
using System.Text;

using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Mapping;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.PostgreSQL
{
	public sealed class PostgreSQLMappingSchema : LockedMappingSchema
	{
#if SUPPORTS_COMPOSITE_FORMAT
		private static readonly CompositeFormat DATE_FORMAT        = CompositeFormat.Parse("'{0:yyyy-MM-dd}'::{1}");
		private static readonly CompositeFormat TIMESTAMP0_FORMAT  = CompositeFormat.Parse("'{0:yyyy-MM-dd HH:mm:ss}'::{1}");
		private static readonly CompositeFormat TIMESTAMP3_FORMAT  = CompositeFormat.Parse("'{0:yyyy-MM-dd HH:mm:ss.fff}'::{1}");
		private static readonly CompositeFormat TIMESTAMPTZ_FORMAT = CompositeFormat.Parse("'{0:yyyy-MM-dd HH:mm:ss.ffffffzzz}'::timestamptz");
#else
		private const string DATE_FORMAT        = "'{0:yyyy-MM-dd}'::{1}";
		private const string TIMESTAMP0_FORMAT  = "'{0:yyyy-MM-dd HH:mm:ss}'::{1}";
		private const string TIMESTAMP3_FORMAT  = "'{0:yyyy-MM-dd HH:mm:ss.fff}'::{1}";
		private const string TIMESTAMPTZ_FORMAT = "'{0:yyyy-MM-dd HH:mm:ss.ffffffzzz}'::timestamptz";
#endif

		PostgreSQLMappingSchema() : base(ProviderName.PostgreSQL)
		{
			ColumnNameComparer = StringComparer.OrdinalIgnoreCase;

			AddScalarType(typeof(IPAddress), DataType.Udt);
			AddScalarType(typeof(PhysicalAddress), DataType.Udt);

			SetValueToSqlConverter(typeof(bool),           (sb, _,_,v) => sb.Append((bool)v));
			SetValueToSqlConverter(typeof(string),         (sb, _,_,v) => ConvertStringToSql(sb, (string)v));
			SetValueToSqlConverter(typeof(char),           (sb, _,_,v) => ConvertCharToSql  (sb, (char)v));
			SetValueToSqlConverter(typeof(byte[]),         (sb, _,_,v) => ConvertBinaryToSql(sb, (byte[])v));
			SetValueToSqlConverter(typeof(Binary),         (sb, _,_,v) => ConvertBinaryToSql(sb, ((Binary)v).ToArray()));
			SetValueToSqlConverter(typeof(Guid),           (sb, _,_,v) => sb.AppendFormat(CultureInfo.InvariantCulture, "'{0:D}'::uuid", (Guid)v));
			SetValueToSqlConverter(typeof(DateTime),       (sb,dt,_,v) => BuildDateTime(sb, dt, (DateTime)v));
			SetValueToSqlConverter(typeof(DateTimeOffset), (sb, _,_,v) => BuildDateTimeOffset(sb, (DateTimeOffset)v));
			SetValueToSqlConverter(typeof(BigInteger),     (sb, _,_,v) => sb.Append(((BigInteger)v).ToString(CultureInfo.InvariantCulture)));

			// adds floating point special values support
			SetValueToSqlConverter(typeof(float) , (sb,_,_,v) =>
			{
				var f = (float)v;
				var quote = float.IsNaN(f) || float.IsInfinity(f);
				if (quote) sb.Append('\'');
				sb.AppendFormat(CultureInfo.InvariantCulture, "{0:G9}", f);
				if (quote) sb.Append("'::float4");
			});
			SetValueToSqlConverter(typeof(double), (sb,_,_,v) =>
			{
				var d = (double)v;
				var quote = double.IsNaN(d) || double.IsInfinity(d);
				if (quote) sb.Append('\'');
				sb.AppendFormat(CultureInfo.InvariantCulture, "{0:G17}", d);
				if (quote) sb.Append("'::float8");
			});

			AddScalarType(typeof(string),    DataType.Text);
			AddScalarType(typeof(TimeSpan),  DataType.Interval);

			// backward compat: npgsql 10 returns TimeOnly instead of DateTime as before. Resolved at runtime because modern
			// runtimes also load the netstandard2.0 build (#6077); built from Ticks as DateTime(DateOnly, TimeOnly) is .NET 8+.
			if (Type.GetType("System.TimeOnly") is { } timeOnly
				&& timeOnly.GetProperty("Ticks") is { } ticks
				&& typeof(DateTime).GetConstructorEx(typeof(long)) is { } dateTimeCtor)
			{
				var value = Expression.Parameter(timeOnly, "value");
				SetConvertExpression(timeOnly, typeof(DateTime), Expression.Lambda(Expression.New(dateTimeCtor, Expression.Property(value, ticks)), value), conversionType: ConversionType.FromDatabase);
			}

#if SUPPORTS_DATEONLY
			SetValueToSqlConverter(typeof(DateOnly), (sb,dt,_,v) => BuildDate(sb, dt, (DateOnly)v));

			AddScalarType(typeof(IPNetwork), new SqlDataType(new DbDataType(typeof(IPNetwork), DataType.Undefined, "cidr")));
			AddScalarType(typeof(IPNetwork[]), new SqlDataType(new DbDataType(typeof(IPNetwork[]), DataType.Array, "cidr[]")));
			AddScalarType(typeof(List<IPNetwork>), new SqlDataType(new DbDataType(typeof(List<IPNetwork>), DataType.Array, "cidr[]")));
			AddScalarType(typeof(IReadOnlyList<IPNetwork>), new SqlDataType(new DbDataType(typeof(IReadOnlyList<IPNetwork>), DataType.Array, "cidr[]")));
#endif

			// npgsql doesn't support unsigned types except byte (and sbyte)
			SetConvertExpression<ushort , DataParameter>(value => new DataParameter(null, (int  )value, DataType.Int32));
			SetConvertExpression<uint   , DataParameter>(value => new DataParameter(null, (long )value, DataType.Int64));

			var ulongType = new SqlDataType(DataType.Decimal, typeof(ulong), 20, 0);
			// set type for proper SQL type generation
			AddScalarType(typeof(ulong ), ulongType);
			AddScalarType(typeof(ulong[]), new SqlDataType(new DbDataType(typeof(ulong[]), DataType.Decimal | DataType.Array).WithPrecisionScale(20, 0)));
			AddScalarType(typeof(List<ulong>), new SqlDataType(new DbDataType(typeof(List<ulong>), DataType.Decimal | DataType.Array).WithPrecisionScale(20, 0)));
			AddScalarType(typeof(IReadOnlyList<ulong>), new SqlDataType(new DbDataType(typeof(IReadOnlyList<ulong>), DataType.Decimal | DataType.Array).WithPrecisionScale(20, 0)));

			SetConvertExpression<ulong , DataParameter>(value => new DataParameter(null, (decimal)value , DataType.Decimal) /*{ Precision = 20, Scale = 0 }*/);

			// PostgreSQL natively supports array types, so we register them as scalar
			// to enable proper query cache key comparison (arrays use reference equality by default) and parameter detection.
			// https://www.npgsql.org/doc/types/basic.html#read-mappings
			AddScalarArray(typeof(bool),            DataType.Boolean);
			AddScalarArray(typeof(char),            DataType.NChar);
			AddScalarArray(typeof(sbyte),           DataType.Int16);
			AddScalarArray(typeof(short),           DataType.Int16);
			AddScalarArray(typeof(int),             DataType.Int32);
			AddScalarArray(typeof(uint),            DataType.UInt32);
			AddScalarArray(typeof(long),            DataType.Int64);
			AddScalarArray(typeof(float),           DataType.Single);
			AddScalarArray(typeof(double),          DataType.Double);
			AddScalarArray(typeof(decimal),         DataType.Decimal);
			AddScalarArray(typeof(string),          DataType.Text);
			AddScalarArray(typeof(Guid),            DataType.Guid);
			AddScalarArray(typeof(DateTime),        DataType.DateTime);
			AddScalarArray(typeof(DateTimeOffset),  DataType.DateTimeOffset);
			AddScalarArray(typeof(TimeSpan),        DataType.Interval);
			AddScalarArray(typeof(BigInteger),      DataType.VarNumeric);
			AddScalarArray(typeof(BitArray),        DataType.BitArray);
			AddScalarArray(typeof(IPAddress),       DataType.Udt);
			AddScalarArray(typeof(PhysicalAddress), DataType.Udt);
#if SUPPORTS_DATEONLY
			AddScalarArray(typeof(DateOnly),        DataType.Date);
			AddScalarArray(typeof(TimeOnly),        DataType.Time);
#endif
			void AddScalarArray(Type type, DataType dataType)
			{
				AddScalarType(type.MakeArrayType(),         DataType.Array | dataType);
				AddScalarType(type.MakeListType(),          DataType.Array | dataType);
				AddScalarType(type.MakeIReadOnlyListType(), DataType.Array | dataType);
			}
		}

		static void BuildDateTime(StringBuilder stringBuilder, SqlDataType dt, DateTime value)
		{
			string dbType;
#if SUPPORTS_COMPOSITE_FORMAT
			CompositeFormat format;
#else
			string format;
#endif

			if (value.Millisecond == 0)
			{
				if (value.Hour == 0 && value.Minute == 0 && value.Second == 0)
				{
					format = DATE_FORMAT;
					dbType = dt.Type.DbType ?? "date";
				}
				else
				{
					format = TIMESTAMP0_FORMAT;
					dbType = dt.Type.DbType ?? "timestamp";
				}
			}
			else
			{
				format = TIMESTAMP3_FORMAT;
				dbType = dt.Type.DbType ?? "timestamp";
			}

			stringBuilder.AppendFormat(CultureInfo.InvariantCulture, format, value, dbType);
		}

		static void BuildDateTimeOffset(StringBuilder stringBuilder, DateTimeOffset value)
		{
			stringBuilder.AppendFormat(CultureInfo.InvariantCulture, TIMESTAMPTZ_FORMAT, value);
		}

#if SUPPORTS_DATEONLY
		static void BuildDate(StringBuilder stringBuilder, SqlDataType dt, DateOnly value)
		{
			stringBuilder.AppendFormat(CultureInfo.InvariantCulture, DATE_FORMAT, value, dt.Type.DbType ?? "date");
		}
#endif

		static void ConvertBinaryToSql(StringBuilder stringBuilder, byte[] value)
		{
			stringBuilder.Append("E'\\\\x");

			stringBuilder.AppendByteArrayAsHexViaLookup32(value);

			stringBuilder.Append("'::bytea");
		}

		static readonly Action<StringBuilder, int> AppendConversionAction = AppendConversion;
		static void AppendConversion(StringBuilder stringBuilder, int value)
		{
			stringBuilder.Append(CultureInfo.InvariantCulture, $"chr({value})");
		}

		// a backslash is an escape in '...' when standard_conforming_strings is off; E'...' with doubled backslashes reads the
		// same in both modes, and text without one is written as before
		static void ConvertStringToSql(StringBuilder stringBuilder, string value)
		{
			if (value.Contains('\\', StringComparison.Ordinal))
				DataTools.ConvertStringToSql(stringBuilder, "||", "E", AppendConversionAction, value.Replace("\\", "\\\\", StringComparison.Ordinal), null);
			else
				DataTools.ConvertStringToSql(stringBuilder, "||", null, AppendConversionAction, value, null);
		}

		static void ConvertCharToSql(StringBuilder stringBuilder, char value)
		{
			if (value == '\\')
				stringBuilder.Append("E'\\\\'");
			else
				DataTools.ConvertCharToSql(stringBuilder, "'", AppendConversionAction, value);
		}

		internal static MappingSchema Instance { get; } = new PostgreSQLMappingSchema();

		public sealed class PostgreSQL92MappingSchema() : LockedMappingSchema(ProviderName.PostgreSQL92, NpgsqlProviderAdapter.GetInstance().MappingSchema, Instance);

		public sealed class PostgreSQL93MappingSchema() : LockedMappingSchema(ProviderName.PostgreSQL93, NpgsqlProviderAdapter.GetInstance().MappingSchema, Instance);

		public sealed class PostgreSQL95MappingSchema() : LockedMappingSchema(ProviderName.PostgreSQL95, NpgsqlProviderAdapter.GetInstance().MappingSchema, Instance);

		public sealed class PostgreSQL11MappingSchema() : LockedMappingSchema(ProviderName.PostgreSQL11, NpgsqlProviderAdapter.GetInstance().MappingSchema, Instance);

		public sealed class PostgreSQL12MappingSchema() : LockedMappingSchema(ProviderName.PostgreSQL12, NpgsqlProviderAdapter.GetInstance().MappingSchema, Instance);

		public sealed class PostgreSQL13MappingSchema() : LockedMappingSchema(ProviderName.PostgreSQL13, NpgsqlProviderAdapter.GetInstance().MappingSchema, Instance);

		public sealed class PostgreSQL15MappingSchema() : LockedMappingSchema(ProviderName.PostgreSQL15, NpgsqlProviderAdapter.GetInstance().MappingSchema, Instance);

		public sealed class PostgreSQL18MappingSchema() : LockedMappingSchema(ProviderName.PostgreSQL18, NpgsqlProviderAdapter.GetInstance().MappingSchema, Instance);

		public sealed class PostgreSQL19MappingSchema() : LockedMappingSchema(ProviderName.PostgreSQL19, NpgsqlProviderAdapter.GetInstance().MappingSchema, Instance);
	}
}
