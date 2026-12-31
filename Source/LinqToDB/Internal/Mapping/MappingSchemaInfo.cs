using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

using LinqToDB.Common;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Conversion;
using LinqToDB.Internal.Extensions;
using LinqToDB.Mapping;
using LinqToDB.Metadata;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.Mapping
{
	[DebuggerDisplay("ID={_configurationID}, Configuration={Configuration}")]
	class MappingSchemaInfo(string configuration) : IConfigurationID
	{
		public   string          Configuration = configuration;
		readonly Lock            _syncRoot = new();

		public MetadataReader? MetadataReader
		{
			get;
			set
			{
				field = value;
				ResetID();
			}
		}

		#region Default Values

		volatile ConcurrentDictionary<Type,object?>? _defaultValues;

		// Values MappingSchema derived from the mapping (enum map values); kept apart from the configured ones, so that
		// Query.ClearCaches drops only these.
		volatile ReflectionCache<Type,object?>? _computedDefaultValues;

		public Option<object?> GetDefaultValue(Type type)
		{
			if (_defaultValues != null && _defaultValues.TryGetValue(type, out var o))
				return Option<object?>.Some(o);

			if (_computedDefaultValues != null && _computedDefaultValues.TryGetValue(type, out o))
				return Option<object?>.Some(o);

			return Option<object?>.None;
		}

		public void SetDefaultValue(Type type, object? value)
		{
			if (_defaultValues == null)
				lock (_syncRoot)
					_defaultValues ??= new ();

			_defaultValues[type] = value;

			ResetID();
		}

		public void SetComputedDefaultValue(Type type, object? value)
		{
			if (_computedDefaultValues == null)
				lock (_syncRoot)
					_computedDefaultValues ??= new ();

			_computedDefaultValues[type] = value;
		}

		#endregion

		#region CanBeNull

		volatile ConcurrentDictionary<Type,bool>? _canBeNull;

		// Derived from the mapping, as the computed default values are.
		volatile ReflectionCache<Type,bool>? _computedCanBeNull;

		public Option<bool> GetCanBeNull(Type type)
		{
			if (_canBeNull != null && _canBeNull.TryGetValue(type, out var o))
				return Option<bool>.Some(o);

			if (_computedCanBeNull != null && _computedCanBeNull.TryGetValue(type, out o))
				return Option<bool>.Some(o);

			return Option<bool>.None;
		}

		public void SetCanBeNull(Type type, bool value)
		{
			if (_canBeNull == null)
				lock (_syncRoot)
					_canBeNull ??= new ();

			_canBeNull[type] = value;

			ResetID();
		}

		public void SetComputedCanBeNull(Type type, bool value)
		{
			if (_computedCanBeNull == null)
				lock (_syncRoot)
					_computedCanBeNull ??= new ();

			_computedCanBeNull[type] = value;
		}

		#endregion

		#region GenericConvertProvider

		// Query.ClearCaches does not clear the instantiation lists: each instantiation has configured the schema through
		// IGenericInfoProvider.SetInfo, and that configuration keeps the type arguments whatever the list holds. Clearing the
		// list would only make the provider configure the same types again.
		volatile Dictionary<Type,List<Type[]>>? _genericConvertProviders;

		public bool InitGenericConvertProvider(Type[] types)
		{
			var changed = false;

			if (_genericConvertProviders != null)
			{
				lock (_genericConvertProviders)
				{
					foreach (var type in _genericConvertProviders)
					{
						var args = type.Key.GetGenericArguments();

						if (args.Length == types.Length)
						{
							var stop = false;
							foreach (var value in type.Value)
								if (value.SequenceEqual(types))
								{
									stop = true;
									break;
								}

							if (stop)
								continue;

							var gtype    = type.Key.MakeGenericType(types);
							var provider = ActivatorExt.CreateInstance<IGenericInfoProvider>(gtype);

							provider.SetInfo(new MappingSchema(this));

							type.Value.Add(types);

							changed = true;
						}
					}
				}
			}

			return changed;
		}

		public void SetGenericConvertProvider(Type type)
		{
			if (_genericConvertProviders == null)
				lock (_syncRoot)
					_genericConvertProviders ??= new Dictionary<Type,List<Type[]>>();

			if (!_genericConvertProviders.ContainsKey(type))
				lock (_genericConvertProviders)
					if (!_genericConvertProviders.ContainsKey(type))
						_genericConvertProviders[type] = new List<Type[]>();
		}

		#endregion

		#region ConvertInfo

		ConvertInfo? _convertInfo;

		// Conversions MappingSchema compiled or built from the configured ones. A computed conversion takes precedence over a
		// configured one with the same key, which it was made from, and configuring the key again drops it.
		volatile ReflectionCache<(DbDataType From, DbDataType To, ConversionType ConversionType),ConvertInfo.LambdaInfo>? _computedConvertInfo;

		public void SetConvertInfo(DbDataType from, DbDataType to, ConversionType conversionType, ConvertInfo.LambdaInfo expr, bool resetId)
		{
			_convertInfo ??= new ();
			_convertInfo.Set(from, to, conversionType, expr);

			_computedConvertInfo?.TryRemove((from, to, conversionType), out _);

			if (resetId)
				ResetID();
		}

		public void SetComputedConvertInfo(DbDataType from, DbDataType to, ConversionType conversionType, ConvertInfo.LambdaInfo expr)
		{
			if (_computedConvertInfo == null)
				lock (_syncRoot)
					_computedConvertInfo ??= new ();

			_computedConvertInfo[(from, to, conversionType)] = expr;
		}

		public void SetConvertInfo(Type from, Type to, ConversionType conversionType, ConvertInfo.LambdaInfo expr)
		{
			SetConvertInfo(new DbDataType(from), new DbDataType(to), conversionType, expr, true);
		}

		public ConvertInfo.LambdaInfo? GetConvertInfo(DbDataType from, DbDataType to, ConversionType conversionType)
		{
			var computed = _computedConvertInfo;

			if (computed == null)
				return _convertInfo?.Get(from, to, conversionType);

			// The same order ConvertInfo.Get uses, the conversion type first and then the common one, with a computed
			// conversion ahead of the configured one it was made from.
			if (conversionType != ConversionType.Common)
			{
				if (computed.TryGetValue((from, to, conversionType), out var li))
					return li;

				li = _convertInfo?.GetExact(from, to, conversionType);

				if (li != null)
					return li;
			}

			return computed.TryGetValue((from, to, ConversionType.Common), out var common) ? common : _convertInfo?.GetExact(from, to, ConversionType.Common);
		}

		private ReflectionCache<object,Func<object,object>>? _converters;
		public  ReflectionCache<object,Func<object,object>>   Converters => _converters ??= new ();

		#endregion

		#region Scalar Types

		volatile ConcurrentDictionary<Type,bool>? _scalarTypes;

		public Option<bool> GetScalarType(Type type)
		{
			if (_scalarTypes != null && _scalarTypes.TryGetValue(type, out var isScalarType))
				return Option<bool>.Some(isScalarType);

			return Option<bool>.None;
		}

		public void SetScalarType(Type type, bool isScalarType = true)
		{
			if (_scalarTypes == null)
				lock (_syncRoot)
					_scalarTypes ??= new ();

			_scalarTypes[type] = isScalarType;

			ResetID();
		}

		#endregion

		#region DataTypes

		volatile ConcurrentDictionary<Type,SqlDataType>? _dataTypes;

		public Option<SqlDataType> GetDataType(Type type)
		{
			if (_dataTypes != null)
			{
				if (_dataTypes.TryGetValue(type, out var dataType))
					return Option<SqlDataType>.Some(dataType);
			}

			return Option<SqlDataType>.None;
		}

		public void SetDataType(Type type, DataType dataType)
		{
			SetDataType(type, new SqlDataType(dataType, type, null, null, null, null));
		}

		public void SetDataType(Type type, SqlDataType dataType)
		{
			if (_dataTypes == null)
				lock (_syncRoot)
					_dataTypes ??= new ();

			_dataTypes[type] = dataType;

			var nullableType = type.MakeNullable();
			if (nullableType != type)
				_dataTypes[nullableType] = new SqlDataType(dataType.Type.WithSystemType(dataType.Type.SystemType.MakeNullable()));

			ResetID();
		}

		#endregion

		#region Comparers

		public StringComparer? ColumnNameComparer
		{
			get;
			set
			{
				field = value;
				ResetID();
			}
		}

		#endregion

		#region Enum

		volatile ConcurrentDictionary<Type,Type>? _defaultFromEnumTypes;

		public Type? GetDefaultFromEnumType(Type enumType)
		{
			if (_defaultFromEnumTypes == null)
				return null;

			_defaultFromEnumTypes.TryGetValue(enumType, out var defaultFromType);
			return defaultFromType;
		}

		public void SetDefaultFromEnumType(Type enumType, Type defaultFromType)
		{
			if (_defaultFromEnumTypes == null)
				lock (_syncRoot)
					_defaultFromEnumTypes ??= new ();

			_defaultFromEnumTypes[enumType] = defaultFromType;

			ResetID();
		}

		#endregion

		#region EntityDescriptor

		/// <summary>
		/// Enumerates types, registered by FluentMetadataBuilder.
		/// </summary>
		/// <returns>
		/// Returns array with all types, mapped by fluent mappings.
		/// </returns>
		public IEnumerable<Type> GetRegisteredTypes() => MetadataReader?.GetRegisteredTypes() ?? [];

		#endregion

		#region ConfigurationID

		int? _configurationID;

		internal bool HasConfigurationID => _configurationID != null;

		public virtual void ResetID()
		{
			_configurationID = null;
		}

		/// <summary>
		/// Unique schema configuration identifier. For internal use only.
		/// </summary>
		public int ConfigurationID
		{
			get          => _configurationID ??= GenerateID();
			internal set => _configurationID = value;
		}

		protected virtual int GenerateID()
		{
			using var idBuilder = new IdentifierBuilder(Configuration);

			ProcessDictionary(_defaultValues);
			ProcessDictionary(_canBeNull);
			ProcessDictionary(_scalarTypes);
			ProcessDictionary(_dataTypes);
			ProcessDictionary(_defaultFromEnumTypes);

			return idBuilder
				.Add(_convertInfo?.GetConfigurationID())
				.Add(IdentifierBuilder.GetObjectID(ColumnNameComparer))
				.Add(MetadataReader?.GetObjectID())
				.CreateID()
				;

			void ProcessDictionary<T>(ConcurrentDictionary<Type,T>? dic)
			{
				idBuilder.Add(dic?.Count);

				if (dic?.Count > 0)
				{
					foreach (var (id, value) in dic
						.Select(t => (id: IdentifierBuilder.GetObjectID(t.Key), t.Value))
						.OrderBy(t => t.id, StringComparer.Ordinal))
					{
						idBuilder
							.Add(id)
							.Add(IdentifierBuilder.GetObjectID(value))
							;
					}
				}
			}
		}

		public virtual bool IsLocked => false;

		#endregion
	}
}
