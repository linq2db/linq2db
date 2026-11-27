using System;
using System.Collections.Generic;
using System.Data.SqlTypes;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

using LinqToDB.Internal.Common;
using LinqToDB.Internal.Extensions;

using ConverterType = System.Action<System.Text.StringBuilder, LinqToDB.DbDataType, LinqToDB.DataOptions, object>;

namespace LinqToDB.Mapping
{
	public class ValueToSqlConverter : IConfigurationID, IEquatable<ValueToSqlConverter>
	{
		public ValueToSqlConverter()
		{
			BaseConverters = [];
		}

		public ValueToSqlConverter(params ValueToSqlConverter[]? converters)
		{
			BaseConverters = converters ?? [];
		}

		public bool CanConvert(Type type)
		{
			type = type.UnwrapNullableType();

			if (_converters?.ContainsKey(type) == true)
				return true;

			for (var i = 0; i < BaseConverters.Length; i++)
				if (BaseConverters[i].CanConvert(type))
					return true;

			// TryConvertImpl writes them through the string converter
			return (type == typeof(SqlString) || type == typeof(SqlChars)) && CanConvert(typeof(string));
		}

		internal void SetDefaults()
		{
			SetConverter(typeof(bool),       (sb,_,_,v) => sb.Append((bool)      v ? '1' : '0'));
			SetConverter(typeof(char),       (sb,_,_,v) => BuildChar(sb, (char)  v));
			SetConverter(typeof(sbyte),      (sb,_,_,v) => sb.Append(((sbyte)    v).ToString(NumberFormatInfo.InvariantInfo)));
			SetConverter(typeof(byte),       (sb,_,_,v) => sb.Append(((byte)     v).ToString(NumberFormatInfo.InvariantInfo)));
			SetConverter(typeof(short),      (sb,_,_,v) => sb.Append(((short)    v).ToString(NumberFormatInfo.InvariantInfo)));
			SetConverter(typeof(ushort),     (sb,_,_,v) => sb.Append(((ushort)   v).ToString(NumberFormatInfo.InvariantInfo)));
			SetConverter(typeof(int),        (sb,_,_,v) => sb.Append(((int)      v).ToString(NumberFormatInfo.InvariantInfo)));
			SetConverter(typeof(uint),       (sb,_,_,v) => sb.Append(((uint)     v).ToString(NumberFormatInfo.InvariantInfo)));
			SetConverter(typeof(long),       (sb,_,_,v) => sb.Append(((long)     v).ToString(NumberFormatInfo.InvariantInfo)));
			SetConverter(typeof(ulong),      (sb,_,_,v) => sb.Append(((ulong)    v).ToString(NumberFormatInfo.InvariantInfo)));
			SetConverter(typeof(float),      (sb,_,_,v) => sb.Append(((float)    v).ToString("G9", _numberFormatInfo)));
			SetConverter(typeof(double),     (sb,_,_,v) => sb.Append(((double)   v).ToString("G17", _numberFormatInfo)));
			SetConverter(typeof(decimal),    (sb,_,_,v) => sb.Append(((decimal)  v).ToString(_numberFormatInfo)));
			SetConverter(typeof(DateTime),   (sb,_,_,v) => BuildDateTime(sb, (DateTime)v));
			SetConverter(typeof(string),     (sb,_,_,v) => BuildString  (sb, (string)v));
			SetConverter(typeof(Guid),       (sb,_,_,v) => sb.Append('\'').Append(((Guid)v).ToString()).Append('\''));

			SetConverter(typeof(SqlBoolean), (sb,_,_,v) => sb.Append((SqlBoolean)v ? '1' : '0'));
			SetConverter(typeof(SqlByte),    (sb,_,_,v) => sb.Append(((SqlByte)   v).ToString()));
			SetConverter(typeof(SqlInt16),   (sb,_,_,v) => sb.Append(v is SqlInt16  { IsNull: false } i16 ? i16.Value.ToString(NumberFormatInfo.InvariantInfo) : "NULL"));
			SetConverter(typeof(SqlInt32),   (sb,_,_,v) => sb.Append(v is SqlInt32  { IsNull: false } i32 ? i32.Value.ToString(NumberFormatInfo.InvariantInfo) : "NULL"));
			SetConverter(typeof(SqlInt64),   (sb,_,_,v) => sb.Append(v is SqlInt64  { IsNull: false } i64 ? i64.Value.ToString(NumberFormatInfo.InvariantInfo) : "NULL"));
			SetConverter(typeof(SqlSingle),  (sb,_,_,v) => sb.Append(v is SqlSingle { IsNull: false } f   ? f  .Value.ToString("G9",  _numberFormatInfo)        : "NULL"));
			SetConverter(typeof(SqlDouble),  (sb,_,_,v) => sb.Append(v is SqlDouble { IsNull: false } d   ? d  .Value.ToString("G17", _numberFormatInfo)        : "NULL"));
			SetConverter(typeof(SqlDecimal), (sb,_,_,v) => sb.Append(((SqlDecimal)v).ToString()));
			SetConverter(typeof(SqlMoney),   (sb,_,_,v) => sb.Append(v is SqlMoney  { IsNull: false } m   ? m  .Value.ToString(_numberFormatInfo)               : "NULL"));
			SetConverter(typeof(SqlDateTime),(sb,_,_,v) => BuildDateTime(sb, (DateTime)(SqlDateTime)v));
			SetConverter(typeof(SqlGuid),    (sb,_,_,v) => sb.Append('\'').Append(((SqlGuid)v).Value.ToString()).Append('\''));

#if SUPPORTS_DATEONLY
			SetConverter(typeof(DateOnly),   (sb,_,_,v) => BuildDateOnly(sb, (DateOnly)v));
#endif
		}

		internal readonly ValueToSqlConverter[] BaseConverters;

		Dictionary<Type,ConverterType>? _converters;

		ConverterType? _booleanConverter;
		ConverterType? _charConverter;
		ConverterType? _sByteConverter;
		ConverterType? _byteConverter;
		ConverterType? _int16Converter;
		ConverterType? _uInt16Converter;
		ConverterType? _int32Converter;
		ConverterType? _uInt32Converter;
		ConverterType? _int64Converter;
		ConverterType? _uInt64Converter;
		ConverterType? _singleConverter;
		ConverterType? _doubleConverter;
		ConverterType? _decimalConverter;
		ConverterType? _dateTimeConverter;
		ConverterType? _stringConverter;

		static readonly NumberFormatInfo _numberFormatInfo = new ()
		{
			CurrencyDecimalDigits    = NumberFormatInfo.InvariantInfo.CurrencyDecimalDigits,
			CurrencyDecimalSeparator = NumberFormatInfo.InvariantInfo.CurrencyDecimalSeparator,
			CurrencyGroupSeparator   = NumberFormatInfo.InvariantInfo.CurrencyGroupSeparator,
			CurrencyGroupSizes       = NumberFormatInfo.InvariantInfo.CurrencyGroupSizes,
			CurrencyNegativePattern  = NumberFormatInfo.InvariantInfo.CurrencyNegativePattern,
			CurrencyPositivePattern  = NumberFormatInfo.InvariantInfo.CurrencyPositivePattern,
			CurrencySymbol           = NumberFormatInfo.InvariantInfo.CurrencySymbol,
			NaNSymbol                = NumberFormatInfo.InvariantInfo.NaNSymbol,
			NegativeInfinitySymbol   = NumberFormatInfo.InvariantInfo.NegativeInfinitySymbol,
			NegativeSign             = NumberFormatInfo.InvariantInfo.NegativeSign,
			NumberDecimalDigits      = NumberFormatInfo.InvariantInfo.NumberDecimalDigits,
			NumberDecimalSeparator   = ".",
			NumberGroupSeparator     = NumberFormatInfo.InvariantInfo.NumberGroupSeparator,
			NumberGroupSizes         = NumberFormatInfo.InvariantInfo.NumberGroupSizes,
			NumberNegativePattern    = NumberFormatInfo.InvariantInfo.NumberNegativePattern,
			PercentDecimalDigits     = NumberFormatInfo.InvariantInfo.PercentDecimalDigits,
			PercentDecimalSeparator  = ".",
			PercentGroupSeparator    = NumberFormatInfo.InvariantInfo.PercentGroupSeparator,
			PercentGroupSizes        = NumberFormatInfo.InvariantInfo.PercentGroupSizes,
			PercentNegativePattern   = NumberFormatInfo.InvariantInfo.PercentNegativePattern,
			PercentPositivePattern   = NumberFormatInfo.InvariantInfo.PercentPositivePattern,
			PercentSymbol            = NumberFormatInfo.InvariantInfo.PercentSymbol,
			PerMilleSymbol           = NumberFormatInfo.InvariantInfo.PerMilleSymbol,
			PositiveInfinitySymbol   = NumberFormatInfo.InvariantInfo.PositiveInfinitySymbol,
			PositiveSign             = NumberFormatInfo.InvariantInfo.PositiveSign,
		};

		static void BuildString(StringBuilder stringBuilder, string value)
		{
			stringBuilder
				.Append('\'')
				.Append(value.Replace("'", "''", StringComparison.Ordinal))
				.Append('\'');
		}

		static void BuildChar(StringBuilder stringBuilder, char value)
		{
			stringBuilder.Append('\'');

			if (value == '\'') stringBuilder.Append("''");
			else               stringBuilder.Append(value);

			stringBuilder.Append('\'');
		}

		static void BuildDateTime(StringBuilder stringBuilder, DateTime value)
		{
			var format = "'{0:yyyy-MM-dd HH:mm:ss.fff}'";

			if (value.Millisecond == 0)
			{
				format = value.Hour == 0 && value.Minute == 0 && value.Second == 0 ?
					"'{0:yyyy-MM-dd}'" :
					"'{0:yyyy-MM-dd HH:mm:ss}'";
			}

			stringBuilder.AppendFormat(CultureInfo.InvariantCulture, format, value);
		}

#if SUPPORTS_DATEONLY
		static void BuildDateOnly(StringBuilder stringBuilder, DateOnly value)
		{
			stringBuilder.Append(CultureInfo.InvariantCulture, $"'{value:yyyy-MM-dd}'");
		}
#endif

		public bool TryConvert(StringBuilder stringBuilder, MappingSchema mappingSchema, DataOptions options, object? value)
		{
			return TryConvert(stringBuilder, mappingSchema, null, options, value);
		}

		public bool TryConvert(StringBuilder stringBuilder, MappingSchema mappingSchema, DbDataType? dataType, DataOptions options, object? value)
		{
			if (value.IsNullValue)
			{
				stringBuilder.Append("NULL");
				return true;
			}

			return TryConvertImpl(stringBuilder, dataType ?? mappingSchema.GetDbDataType(value.GetType()), options, value, true);
		}

		public bool CanConvert(DbDataType dataType, DataOptions options, object? value)
		{
			return TryConvertImpl(null, dataType, options, value, true);
		}

		bool TryConvertImpl(StringBuilder? stringBuilder, DbDataType dataType, DataOptions options, object? value, bool tryBase)
		{
			if (value.IsNullValue)
			{
				stringBuilder?.Append("NULL");
				return true;
			}

			var type = value.GetType();

			ConverterType? converter = null;

			if (_converters?.Count > 0)
			{
				if (!_converters.TryGetValue(type, out converter))
				{
					switch (type.TypeCode)
					{
						case TypeCode.DBNull  : stringBuilder?.Append("NULL")  ; return true;
						case TypeCode.Boolean : converter = _booleanConverter ; break;
						case TypeCode.Char    : converter = _charConverter    ; break;
						case TypeCode.SByte   : converter = _sByteConverter   ; break;
						case TypeCode.Byte    : converter = _byteConverter    ; break;
						case TypeCode.Int16   : converter = _int16Converter   ; break;
						case TypeCode.UInt16  : converter = _uInt16Converter  ; break;
						case TypeCode.Int32   : converter = _int32Converter   ; break;
						case TypeCode.UInt32  : converter = _uInt32Converter  ; break;
						case TypeCode.Int64   : converter = _int64Converter   ; break;
						case TypeCode.UInt64  : converter = _uInt64Converter  ; break;
						case TypeCode.Single  : converter = _singleConverter  ; break;
						case TypeCode.Double  : converter = _doubleConverter  ; break;
						case TypeCode.Decimal : converter = _decimalConverter ; break;
						case TypeCode.DateTime: converter = _dateTimeConverter; break;
						case TypeCode.String  : converter = _stringConverter  ; break;
					}
				}
			}

			if (converter != null)
			{
				if (stringBuilder != null)
					converter(stringBuilder, dataType, options, value);
				return true;
			}

			if (tryBase && BaseConverters.Length > 0)
				foreach (var valueConverter in BaseConverters)
					if (valueConverter.TryConvertImpl(stringBuilder, dataType, options, value, false))
						return true;

			// written as the provider writes a string, so its escaping applies (a backslash on ClickHouse, MySQL and YDB)
			if (tryBase)
			{
				switch (value)
				{
					case SqlString sqlString: return TryConvertImpl(stringBuilder, dataType, options, sqlString.Value, true);
					case SqlChars  sqlChars : return TryConvertImpl(stringBuilder, dataType, options, sqlChars.ToSqlString().Value, true);
				}
			}

			return false;
		}

		public StringBuilder Convert(StringBuilder stringBuilder, MappingSchema mappingSchema, DataOptions options, object? value)
		{
			return Convert(stringBuilder, mappingSchema, null, options, value);
		}

		public StringBuilder Convert(StringBuilder stringBuilder, MappingSchema mappingSchema, DbDataType? dataType, DataOptions options, object? value)
		{
			if (!TryConvert(stringBuilder, mappingSchema, dataType, options, value))
				throw new LinqToDBException($"Cannot convert value of type {value?.GetType()} to SQL");

			return stringBuilder;
		}

		public void SetConverter(Type type, ConverterType? converter)
		{
			SetConverter(type, converter, converter);
		}

		// what identifies each type's converter in the configuration ID: the converter, or the delegate it wraps
		Dictionary<Type,Delegate>? _identities;

		/// <summary>
		/// Sets <paramref name="converter"/>, identified in <see cref="IConfigurationID.ConfigurationID"/> by
		/// <paramref name="identity"/>: the user's delegate when <paramref name="converter"/> only adapts it.
		/// </summary>
		internal void SetConverter(Type type, ConverterType? converter, Delegate? identity)
		{
			// before the early returns below: a replaced primitive converter changes the ID too
			_configurationID = null;

			if (converter == null)
			{
				if (_converters?.ContainsKey(type) == true)
					_converters.Remove(type);

				_identities?.Remove(type);
			}
			else
			{
				(_converters ??= new())[type] = converter;
				(_identities ??= new())[type] = identity ?? converter;

				if (!type.IsEnum)
				{
					switch (type.TypeCode)
					{
						case TypeCode.Boolean : _booleanConverter  = converter; return;
						case TypeCode.Char    : _charConverter     = converter; return;
						case TypeCode.SByte   : _sByteConverter    = converter; return;
						case TypeCode.Byte    : _byteConverter     = converter; return;
						case TypeCode.Int16   : _int16Converter    = converter; return;
						case TypeCode.UInt16  : _uInt16Converter   = converter; return;
						case TypeCode.Int32   : _int32Converter    = converter; return;
						case TypeCode.UInt32  : _uInt32Converter   = converter; return;
						case TypeCode.Int64   : _int64Converter    = converter; return;
						case TypeCode.UInt64  : _uInt64Converter   = converter; return;
						case TypeCode.Single  : _singleConverter   = converter; return;
						case TypeCode.Double  : _doubleConverter   = converter; return;
						case TypeCode.Decimal : _decimalConverter  = converter; return;
						case TypeCode.DateTime: _dateTimeConverter = converter; return;
						case TypeCode.String  : _stringConverter   = converter; return;
					}
				}
			}
		}

		int? _configurationID;

		Delegate? IdentityOf(Type type, ConverterType converter)
			=> _identities != null && _identities.TryGetValue(type, out var identity) ? identity : converter;

		/// <summary>
		/// Unique configuration identifier. For internal use only.
		/// </summary>
		int IConfigurationID.ConfigurationID
		{
			get
			{
				if (_configurationID == null)
				{
					var idBuilder = new IdentifierBuilder();

					// a converter is identified by its instance too (IdentifierBuilder.AddInstance): one lambda capturing
					// different values renders differently
					if (_booleanConverter  != null) idBuilder.Add(typeof(bool)).    AddInstance(IdentityOf(typeof(bool),     _booleanConverter));
					if (_charConverter     != null) idBuilder.Add(typeof(char)).    AddInstance(IdentityOf(typeof(char),     _charConverter));
					if (_sByteConverter    != null) idBuilder.Add(typeof(sbyte)).   AddInstance(IdentityOf(typeof(sbyte),    _sByteConverter));
					if (_byteConverter     != null) idBuilder.Add(typeof(byte)).    AddInstance(IdentityOf(typeof(byte),     _byteConverter));
					if (_int16Converter    != null) idBuilder.Add(typeof(short)).   AddInstance(IdentityOf(typeof(short),    _int16Converter));
					if (_uInt16Converter   != null) idBuilder.Add(typeof(ushort)).  AddInstance(IdentityOf(typeof(ushort),   _uInt16Converter));
					if (_int32Converter    != null) idBuilder.Add(typeof(int)).     AddInstance(IdentityOf(typeof(int),      _int32Converter));
					if (_uInt32Converter   != null) idBuilder.Add(typeof(uint)).    AddInstance(IdentityOf(typeof(uint),     _uInt32Converter));
					if (_int64Converter    != null) idBuilder.Add(typeof(long)).    AddInstance(IdentityOf(typeof(long),     _int64Converter));
					if (_uInt64Converter   != null) idBuilder.Add(typeof(ulong)).   AddInstance(IdentityOf(typeof(ulong),    _uInt64Converter));
					if (_singleConverter   != null) idBuilder.Add(typeof(float)).   AddInstance(IdentityOf(typeof(float),    _singleConverter));
					if (_doubleConverter   != null) idBuilder.Add(typeof(double)).  AddInstance(IdentityOf(typeof(double),   _doubleConverter));
					if (_decimalConverter  != null) idBuilder.Add(typeof(decimal)). AddInstance(IdentityOf(typeof(decimal),  _decimalConverter));
					if (_dateTimeConverter != null) idBuilder.Add(typeof(DateTime)).AddInstance(IdentityOf(typeof(DateTime), _dateTimeConverter));
					if (_stringConverter   != null) idBuilder.Add(typeof(string)).  AddInstance(IdentityOf(typeof(string),   _stringConverter));

					if (_converters != null)
						foreach (var kvp in _converters)
							idBuilder.Add(kvp.Key).AddInstance(IdentityOf(kvp.Key, kvp.Value));

					// the converters a value falls back to render it too
					foreach (var baseConverter in BaseConverters)
						idBuilder.Add(baseConverter);

					_configurationID = idBuilder.CreateID();
				}

				return _configurationID.Value;
			}
		}

		public bool Equals([NotNullWhen(true)] ValueToSqlConverter? other)
		{
			if (other is null)                return false;
			if (ReferenceEquals(this, other)) return true;

			return ((IConfigurationID)this).ConfigurationID == ((IConfigurationID)other).ConfigurationID;
		}

		public override bool Equals([NotNullWhen(true)] object? obj)
		{
			if (obj is null)                return false;
			if (ReferenceEquals(this, obj)) return true;
			if (obj.GetType() != GetType()) return false;

			return ((IConfigurationID)this).ConfigurationID == ((IConfigurationID)obj).ConfigurationID;
		}

		public override int GetHashCode()
		{
			return ((IConfigurationID)this).ConfigurationID;
		}
	}
}
