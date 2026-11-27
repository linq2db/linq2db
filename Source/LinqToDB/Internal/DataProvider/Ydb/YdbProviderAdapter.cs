using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB.Common;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions.Types;
using System.Runtime.InteropServices;

#if !NET8_0_OR_GREATER
using System.Numerics;
#endif

namespace LinqToDB.Internal.DataProvider.Ydb
{
	/*
	 * Misc notes:
	 * - supported default isolation levels: Unspecified/Serializable (same behavior) === TxMode.SerializableRw
	 * 
	 * Optional/future features:
	 * - TODO: add provider-specific retry policy to support YdbException.IsTransientWhenIdempotent
	 * - TODO: add support for BeginTransaction(TxMode mode)
	 */
	public sealed class YdbProviderAdapter : IDynamicProviderAdapter
	{
		public  const string AssemblyName         = "Ydb.Sdk";
		public  const string ClientNamespace      = "Ydb.Sdk.Ado";

		private const string ProtosAssemblyName   = "Ydb.Protos";

		// custom reader methods
		internal const string GetBytes        = "GetBytes";
		internal const string GetSByte        = "GetSByte";
		internal const string GetUInt16       = "GetUInt16";
		internal const string GetUInt32       = "GetUInt32";
		internal const string GetUInt64       = "GetUInt64";
		internal const string GetInterval     = "GetInterval";

		YdbProviderAdapter()
		{
			var assembly = Common.Tools.TryLoadAssembly(AssemblyName, null)
				?? throw new InvalidOperationException($"Cannot load assembly {AssemblyName}.");
			var protosAsembly = Common.Tools.TryLoadAssembly(ProtosAssemblyName, null)
				?? throw new InvalidOperationException($"Cannot load assembly {ProtosAssemblyName}.");

			ConnectionType  = assembly.GetType($"{ClientNamespace}.YdbConnection", true)!;
			CommandType     = assembly.GetType($"{ClientNamespace}.YdbCommand", true)!;
			ParameterType   = assembly.GetType($"{ClientNamespace}.YdbParameter", true)!;
			DataReaderType  = assembly.GetType($"{ClientNamespace}.YdbDataReader", true)!;
			TransactionType = assembly.GetType($"{ClientNamespace}.YdbTransaction", true)!;

			var parameterType = assembly.GetType($"{ClientNamespace}.YdbParameter"           , true)!;
			var dbType        = assembly.GetType($"{ClientNamespace}.YdbType.YdbDbType"      , true)!;
			var bulkCopy      = assembly.GetType("Ydb.Sdk.Ado.BulkUpsert.IBulkUpsertImporter", true)!;

			var ydbValue     = assembly.GetType("Ydb.Sdk.Value.YdbValue", true)!;
			var protoValue   = protosAsembly.GetType("Ydb.Value", true)!;
			var protoType    = protosAsembly.GetType("Ydb.Type", true)!;
			var decimalType  = protosAsembly.GetType("Ydb.DecimalType", true)!;
			// TODO: YdbStruct

			var typeMapper = new TypeMapper();

			typeMapper.RegisterTypeWrapper<YdbConnection>(ConnectionType);
			typeMapper.RegisterTypeWrapper<YdbValue>(ydbValue);
			typeMapper.RegisterTypeWrapper<ProtoValue>(protoValue);
			typeMapper.RegisterTypeWrapper<ProtoType>(protoType);
			typeMapper.RegisterTypeWrapper<DecimalType>(decimalType);
			typeMapper.RegisterTypeWrapper<IBulkUpsertImporter>(bulkCopy);
			typeMapper.RegisterTypeWrapper<YdbParameter>(parameterType);
			typeMapper.RegisterTypeWrapper<YdbDbType>(dbType);

			// schema-provider primary-key support (read from the open connection's gRPC table description)
			var sessionType   = assembly.GetType("Ydb.Sdk.Ado.Session.ISession",            true)!;
			var driverType    = assembly.GetType("Ydb.Sdk.IDriver",                          true)!;
			var ydbSchemaType = assembly.GetType("Ydb.Sdk.Ado.YdbSchema",                    true)!;
			var tableDescType = assembly.GetType("Ydb.Sdk.Ado.Schema.YdbTableDescription",   true)!;
			var settingsType  = assembly.GetType("Ydb.Sdk.Ado.Schema.DescribeTableSettings", true)!;

			typeMapper.RegisterTypeWrapper<ISession>(sessionType);
			typeMapper.RegisterTypeWrapper<IDriver>(driverType);
			typeMapper.RegisterTypeWrapper<YdbSchema>(ydbSchemaType);
			typeMapper.RegisterTypeWrapper<YdbTableDescription>(tableDescType);
			typeMapper.RegisterTypeWrapper<DescribeTableSettings>(settingsType);

			typeMapper.FinalizeMappings();

			_connectionFactory = typeMapper.BuildTypedFactory<string, YdbConnection, DbConnection>(connectionString => new YdbConnection(connectionString));
			ClearAllPools = typeMapper.BuildFunc<Task>(typeMapper.MapLambda(() => YdbConnection.ClearAllPools()));
			ClearPool = typeMapper.BuildFunc<DbConnection, Task>(typeMapper.MapLambda((YdbConnection connection) => YdbConnection.ClearPool(connection)));

			var paramMapper   = typeMapper.Type<YdbParameter>();
			var dbTypeBuilder = paramMapper.Member(p => p.YdbDbType);
			SetDbType = dbTypeBuilder.BuildSetter<DbParameter>();
			GetDbType = dbTypeBuilder.BuildGetter<DbParameter>();

			var makeDecimal = typeMapper.BuildFunc<DecimalValue, object>(
				typeMapper.MapLambda((DecimalValue value) => new YdbValue(
					new ProtoType()
					{
						DecimalType = new DecimalType()
						{
							Precision = value.Precision,
							Scale     = value.Scale,
						},
					},
					new ProtoValue()
					{
						Low128  = value.Low,
						High128 = value.High,
					})));

			MakeDecimalFromString = (value, p, s) => makeDecimal(MakeDecimalValue(value, p, s));

			var pConnection = Expression.Parameter(typeof(DbConnection));
			var pName       = Expression.Parameter(typeof(string));
			var pColumns    = Expression.Parameter(typeof(IReadOnlyList<string>));
			var pToken      = Expression.Parameter(typeof(CancellationToken));

			BeginBulkCopy = Expression.Lambda<Func<DbConnection, string, IReadOnlyList<string>, CancellationToken, IBulkUpsertImporter>>(
				typeMapper.MapExpression((DbConnection conn, string name, IReadOnlyList<string> columns, CancellationToken cancellationToken) => typeMapper.Wrap<IBulkUpsertImporter>(((YdbConnection)(object)conn).BeginBulkUpsertImport(name, columns, cancellationToken)), pConnection, pName, pColumns, pToken),
				pConnection, pName, pColumns, pToken)
				.CompileExpression();

			// Primary-key fetch for the schema provider. YDB exposes no PK metadata via SQL or the public ADO
			// surface (GetSchema "Columns" omits PK); the only source is the gRPC describe, reached through the
			// OPEN connection's internal driver (a connection string may be absent for factory-configured
			// connections, so the public YdbDataSource.DescribeTable isn't usable). The whole chain is mapped
			// type-safely via the wrappers below; the internal-static YdbSchema.DescribeTable is resolved via the
			// [WrappedBindingFlags] opt-in. Only the default `DescribeTableSettings` value (a ctor-less struct the
			// TypeMapper can't construct) is created reflectively, then passed in as a boxed argument.
			// Re-verify the wrapper member signatures on every Ydb.Sdk bump.
			_getDriver = typeMapper.BuildFunc<DbConnection, object>(
				typeMapper.MapLambda((DbConnection conn) => ((YdbConnection)(object)conn).Session.Driver));

			_describePrimaryKey = typeMapper.BuildFunc<object, string, object, IReadOnlyList<string>>(
				typeMapper.MapLambda((object driver, string tableName, object settings) =>
					YdbSchema.DescribeTable((IDriver)driver, tableName, (DescribeTableSettings)settings, default(CancellationToken))
						.GetAwaiter().GetResult().PrimaryKey));

			_defaultDescribeSettings = ActivatorExt.CreateInstance(settingsType);
		}

		[StructLayout(LayoutKind.Auto)]
		record struct DecimalValue(ulong Low, ulong High, uint Precision, uint Scale);

		// YDB's Decimal(35, s); a longer text is padding or an overflow
		const int MaxDecimalPrecision  = 35;
		const int MaxDecimalTextLength = 128;

		private static DecimalValue MakeDecimalValue(string value, int precision, int scale)
		{
			// the scale pads the text and the text is parsed: both are bounded before either, for any caller
			if (precision is < 1 or > MaxDecimalPrecision || scale is < 0 or > MaxDecimalPrecision || value.Length > MaxDecimalTextLength)
				throw new LinqToDBException(string.Create(CultureInfo.InvariantCulture, $"YDB Decimal({precision}, {scale}) value of {value.Length} characters is out of range: precision 1 to {MaxDecimalPrecision}, scale 0 to {MaxDecimalPrecision}, at most {MaxDecimalTextLength} characters."));

			var dot = value.IndexOf('.', StringComparison.Ordinal);
			var valueScale = dot == -1 ? 0 : value.Length - dot - 1;

			if (valueScale < scale)
			{
				if (dot == -1)
					value += ".";

				value += new string('0', scale - valueScale);
			}

#if SUPPORTS_INT128
			var raw128 = Int128.Parse(value.Replace(".", "", StringComparison.Ordinal), CultureInfo.InvariantCulture);

			var low64 = (ulong)(raw128 & 0xFFFFFFFFFFFFFFFF);
			var high64 = (ulong)(raw128 >> 64);
#else
			var raw128 = BigInteger.Parse(value.Replace(".", "", StringComparison.Ordinal), CultureInfo.InvariantCulture);
			var bytes = raw128.ToByteArray();
			var raw = new byte[16];

			if (raw128 < BigInteger.Zero && bytes.Length < raw.Length)
			{
				for (var i = bytes.Length; i < raw.Length; i++)
					raw[i] = 0xFF;
			}

			Array.Copy(bytes, raw, bytes.Length > 16 ? 16 : bytes.Length);
			var low64 = BitConverter.ToUInt64(raw, 0);
			var high64 = BitConverter.ToUInt64(raw, 8);
#endif

			return new DecimalValue(low64, high64, (uint)precision, (uint)scale);
		}

		static readonly Lazy<YdbProviderAdapter> _lazy    = new (() => new ());
		internal static YdbProviderAdapter Instance => _lazy.Value;

		#region IDynamicProviderAdapter

		public Type ConnectionType  { get; }
		public Type DataReaderType  { get; }
		public Type ParameterType   { get; }
		public Type CommandType     { get; }
		public Type TransactionType { get; }

		readonly Func<string, DbConnection> _connectionFactory;
		public DbConnection CreateConnection(string connectionString) => _connectionFactory(connectionString);

		#endregion

		public Func<Task> ClearAllPools { get; }
		public Func<DbConnection, Task> ClearPool { get; }

		public Action<DbParameter, YdbDbType> SetDbType { get; }
		public Func<DbParameter, YdbDbType> GetDbType { get; }

		internal Func<string, int, int, object> MakeDecimalFromString { get; }

		internal Func<DbConnection, string, IReadOnlyList<string>, CancellationToken, IBulkUpsertImporter> BeginBulkCopy { get; }

		readonly Func<DbConnection, object>                       _getDriver;
		readonly Func<object, string, object, IReadOnlyList<string>> _describePrimaryKey;
		readonly object                                           _defaultDescribeSettings;

		/// <summary>
		/// Returns the ordered primary-key column names per table, read from the open connection's gRPC table
		/// description. The driver is resolved once for the whole batch. Used by <see cref="YdbSchemaProvider"/>
		/// (YDB exposes no PK metadata via SQL or the ADO schema collections).
		/// A table that no longer exists when it is described is left out of the result.
		/// </summary>
		internal IReadOnlyDictionary<string, IReadOnlyList<string>> GetPrimaryKeys(DbConnection connection, IEnumerable<string> tableNames)
		{
			var driver = _getDriver(connection);
			var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

			foreach (var tableName in tableNames)
			{
				try
				{
					result[tableName] = _describePrimaryKey(driver, tableName, _defaultDescribeSettings);
				}
				catch (Exception ex) when (IsSchemeError(ex))
				{
					// The names come from an earlier directory listing, and the listing and the describe calls
					// are not atomic: a table dropped by another connection in between fails here with
					// SchemeError. Treat it as dropped before the listing, as Ydb.Sdk's own
					// GetSchema("Columns") does since 0.37.0.
				}
			}

			return result;
		}

		static bool IsSchemeError(Exception ex)
		{
			return YdbTransientExceptionDetector.TryGetYdbException(ex, out var ydbEx)
				&& YdbTransientExceptionDetector.TryGetCodeAndTransient(ydbEx, out var code, out _)
				&& string.Equals(code, "SchemeError", StringComparison.Ordinal);
		}

		#region wrappers
		[Wrapper]
		internal sealed class YdbConnection
		{
			public YdbConnection(string connectionString) => throw new NotSupportedException();

			public IBulkUpsertImporter BeginBulkUpsertImport(string name, IReadOnlyList<string> columns, CancellationToken cancellationToken) => throw new NotSupportedException();

			// internal property on the real connection (resolved via the MemberAccess NonPublic lookup)
			public ISession Session => throw new NotSupportedException();

			public static Task ClearAllPools() => throw new NotSupportedException();

			public static Task ClearPool(YdbConnection connection) => throw new NotSupportedException();
		}

		[Wrapper]
		internal sealed class IBulkUpsertImporter : TypeWrapper
		{
			[SuppressMessage("Style", "IDE0051:Remove unused private members", Justification = "Used from reflection")]
			private static LambdaExpression[] Wrappers { get; } =
{
				// [0]: AddRowAsync
				(Expression<Func<IBulkUpsertImporter, object?[], ValueTask>>)((this_, row) => this_.AddRowAsync(row)),
				// [1]: FlushAsync
				(Expression<Func<IBulkUpsertImporter, ValueTask>>)(this_ => this_.FlushAsync()),
			};

			public IBulkUpsertImporter(object instance, Delegate[] wrappers) : base(instance, wrappers)
			{
			}

			public ValueTask AddRowAsync(object?[] row) => ((Func<IBulkUpsertImporter, object?[], ValueTask>)CompiledWrappers[0])(this, row);

			public ValueTask FlushAsync() => ((Func<IBulkUpsertImporter, ValueTask>)CompiledWrappers[1])(this);
		}

		[Wrapper]
		internal sealed class YdbValue
		{
			// access internal .ctor
			[WrappedBindingFlags(BindingFlags.Instance | BindingFlags.NonPublic)]
			public YdbValue(ProtoType type, ProtoValue value) => throw new NotSupportedException();
		}

		[Wrapper("Value")]
		internal sealed class ProtoValue
		{
			public ProtoValue() => throw new NotSupportedException();

			public ulong High128
			{
				get => throw new NotSupportedException();
				set => throw new NotSupportedException();
			}

			public ulong Low128
			{
				get => throw new NotSupportedException();
				set => throw new NotSupportedException();
			}
		}

		[Wrapper("Type")]
		internal sealed class ProtoType
		{
			public ProtoType() => throw new NotSupportedException();

			public DecimalType DecimalType
			{
				get => throw new NotSupportedException();
				set => throw new NotSupportedException();
			}
		}

		[Wrapper]
		internal sealed class DecimalType
		{
			public DecimalType() => throw new NotSupportedException();

			public uint Scale
			{
				get => throw new NotSupportedException();
				set => throw new NotSupportedException();
			}

			public uint Precision
			{
				get => throw new NotSupportedException();
				set => throw new NotSupportedException();
			}
		}

		[Wrapper]
		private sealed class YdbParameter
		{
			public YdbDbType YdbDbType { get; set; }
		}

		[Wrapper]
		public enum YdbDbType
		{
			Unspecified  = 1,
			Bool         = 2,
			Int8         = 3,
			Int16        = 4,
			Int32        = 5,
			Int64        = 6,
			Uint8        = 7,
			Uint16       = 8,
			Uint32       = 9,
			Uint64       = 10,
			Float        = 11,
			Double       = 12,
			Decimal      = 13,
			Bytes        = 14,
			Text         = 15,
			Yson         = 16,
			Json         = 17,
			JsonDocument = 18,
			Uuid         = 19,
			Date         = 20,
			Datetime     = 21,
			Timestamp    = 22,
			Interval     = 23,
			Date32       = 24,
			Datetime64   = 25,
			Timestamp64  = 26,
			Interval64   = 27,
			List         = int.MinValue,

			// missing simple types:
			// DyNumber

			// missing simple non-column types:
			// TzDate
			// TzDateTime
			// TzTimestamp
		}

		// schema-provider primary-key wrappers (read from the open connection's gRPC table description)
		[Wrapper]
		internal sealed class ISession
		{
			// public member on the internal ISession interface
			public IDriver Driver => throw new NotSupportedException();
		}

		[Wrapper]
		internal sealed class IDriver;

		[Wrapper]
		internal sealed class YdbSchema
		{
			// internal-static on the SDK; resolved via the [WrappedBindingFlags] opt-in in TypeMapper
			[WrappedBindingFlags(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)]
			public static Task<YdbTableDescription> DescribeTable(IDriver driver, string tableName, DescribeTableSettings settings, CancellationToken cancellationToken) => throw new NotSupportedException();
		}

		[Wrapper]
		internal sealed class YdbTableDescription
		{
			public IReadOnlyList<string> PrimaryKey => throw new NotSupportedException();
		}

		[Wrapper]
		internal struct DescribeTableSettings;

		#endregion
	}
}
