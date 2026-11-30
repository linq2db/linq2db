using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.Expressions;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Expressions.Types;
using LinqToDB.Internal.Extensions;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.DataProvider.PostgreSQL
{
	public sealed class NpgsqlProviderAdapter : IDynamicProviderAdapter
	{
		private static readonly Lock _syncRoot = new ();
		private static NpgsqlProviderAdapter? _instance;

		public const string AssemblyName    = "Npgsql";
		public const string ClientNamespace = "Npgsql";
		public const string TypesNamespace  = "NpgsqlTypes";

		// maps mapped enum value to numeric value, defined in currently used provider
		private readonly IDictionary<NpgsqlDbType, int> _knownDbTypes = new Dictionary<NpgsqlDbType, int>();

		private NpgsqlProviderAdapter(
			Type connectionType,
			Type dataReaderType,
			Type parameterType,
			Type commandType,
			Type transactionType,
			Func<string, DbConnection> connectionFactory,

			Type dbTypeType,

			MappingSchema mappingSchema,

			Type? npgsqlDateType,
			Type  npgsqlPointType,
			Type  npgsqlLSegType,
			Type  npgsqlBoxType,
			Type  npgsqlCircleType,
			Type  npgsqlPathType,
			Type  npgsqlPolygonType,
			Type  npgsqlLineType,
			Type  npgsqlInetType,
			Type? npgsqlCidrType,
			Type? npgsqlTimeSpanType,
			Type? npgsqlDateTimeType,
			Type  npgsqlRangeTType,
			Type? npgsqlIntervalType,
			Type? npgsqlCubeType,

			bool supportsBigInteger,

			Expression? npgsqlIntervalReader,

			Action<DbParameter, NpgsqlDbType> dbTypeSetter,
			Func  <DbParameter, NpgsqlDbType> dbTypeGetter,

			Func<DbConnection, string, NpgsqlBinaryImporter>                           beginBinaryImport,
			Func<DbConnection, string, CancellationToken, Task<NpgsqlBinaryImporter>>? beginBinaryImportAsync,

			Func<DbConnection, NpgsqlConnection> wrapConnection)
		{
			ConnectionType     = connectionType;
			DataReaderType     = dataReaderType;
			ParameterType      = parameterType;
			CommandType        = commandType;
			TransactionType    = transactionType;
			_connectionFactory = connectionFactory;

			NpgsqlDateType = npgsqlDateType;
			NpgsqlPointType    = npgsqlPointType;
			NpgsqlLSegType     = npgsqlLSegType;
			NpgsqlBoxType      = npgsqlBoxType;
			NpgsqlCircleType   = npgsqlCircleType;
			NpgsqlPathType     = npgsqlPathType;
			NpgsqlPolygonType  = npgsqlPolygonType;
			NpgsqlLineType     = npgsqlLineType;
			NpgsqlInetType     = npgsqlInetType;
			NpgsqlCidrType     = npgsqlCidrType;
			NpgsqlTimeSpanType = npgsqlTimeSpanType;
			NpgsqlDateTimeType = npgsqlDateTimeType;
			NpgsqlRangeTType   = npgsqlRangeTType;
			NpgsqlIntervalType = npgsqlIntervalType;
			NpgsqlCubeType     = npgsqlCubeType;

			SupportsBigInteger = supportsBigInteger;

			NpgsqlIntervalReader = npgsqlIntervalReader;

			MappingSchema      = mappingSchema;

			SetDbType = dbTypeSetter;
			GetDbType = dbTypeGetter;

			BeginBinaryImport          = beginBinaryImport;
			BeginBinaryImportAsync = beginBinaryImportAsync;

			ConnectionWrapper = wrapConnection;

			// because NpgsqlDbType enumeration changes often (compared to other providers)
			// we should create lookup list of mapped fields, defined in used npgsql version
			var dbTypeKnownNames    = Enum.GetNames(dbTypeType);
			var dbMappedDbTypeNames = Enum.GetNames<NpgsqlDbType>();
			foreach (var knownTypeName in dbTypeKnownNames.Where(n => dbMappedDbTypeNames.Contains(n, StringComparer.Ordinal)))
			{
				// use setter([]) instead of Add() because enum contains duplicate fields with same values
				_knownDbTypes[Enum.Parse<NpgsqlDbType>(knownTypeName)] = (int)Enum.Parse(dbTypeType, knownTypeName);
			}
		}

#region IDynamicProviderAdapter

		public Type ConnectionType  { get; }
		public Type DataReaderType  { get; }
		public Type ParameterType   { get; }
		public Type CommandType     { get; }
		public Type TransactionType { get; }

		readonly Func<string, DbConnection> _connectionFactory;
		public DbConnection CreateConnection(string connectionString) => _connectionFactory(connectionString);

		#endregion

		public Func<DbConnection, NpgsqlConnection> ConnectionWrapper { get; }

		// removed in v7
		public Type? NpgsqlDateType     { get; }
		public Type? NpgsqlTimeSpanType { get; }
		public Type? NpgsqlDateTimeType { get; }

		// added in v6
		public Type?       NpgsqlIntervalType   { get; }
		public Expression? NpgsqlIntervalReader { get; }

		public Type  NpgsqlPointType   { get; }
		public Type  NpgsqlLSegType    { get; }
		public Type  NpgsqlBoxType     { get; }
		public Type  NpgsqlCircleType  { get; }
		public Type  NpgsqlPathType    { get; }
		public Type  NpgsqlPolygonType { get; }
		public Type  NpgsqlLineType    { get; }
		public Type  NpgsqlInetType    { get; }
		public Type? NpgsqlCidrType    { get; }
		public Type  NpgsqlRangeTType  { get; }
		public Type? NpgsqlCubeType    { get; }

		public string? GetIntervalReaderMethod  => NpgsqlTimeSpanType != null ? "GetInterval"  : null;
		public string? GetTimeStampReaderMethod => NpgsqlDateTimeType != null ? "GetTimeStamp" : null;
		public string? GetDateReaderMethod      => NpgsqlDateType     != null ? "GetDate"      : null;

		public string ProviderTypesNamespace => TypesNamespace;

		public Action<DbParameter, NpgsqlDbType> SetDbType { get; }
		public Func  <DbParameter, NpgsqlDbType> GetDbType { get; }

		public bool SupportsBigInteger { get;  }

		public bool IsDbTypeSupported(NpgsqlDbType type) => _knownDbTypes.ContainsKey(type);

		public NpgsqlDbType ApplyDbTypeFlags(NpgsqlDbType type, bool isArray, bool isRange, bool isMultiRange, bool convertAlways)
		{
			// don't apply conversions if flags not applied, otherwise it could return incorrect results
			if (!isArray && !isRange && !isMultiRange)
				return convertAlways ? (NpgsqlDbType)_knownDbTypes[type] : type;

			// a bit of magic to properly handle different numeric values for enums in npgsql 3 and 4
			var result = _knownDbTypes[type];
			if (isArray) result |= _knownDbTypes[NpgsqlDbType.Array];
			if (isRange) result |= _knownDbTypes[NpgsqlDbType.Range];
			if (isMultiRange) result |= _knownDbTypes[NpgsqlDbType.Multirange];

			// because resulting value will not map to any prefefined value, enum conversion will be performed
			// by value
			return (NpgsqlDbType)result;
		}

		public Func<DbConnection, string, NpgsqlBinaryImporter> BeginBinaryImport { get; }
		public Func<DbConnection, string, CancellationToken, Task<NpgsqlBinaryImporter>>? BeginBinaryImportAsync { get; }

		public MappingSchema MappingSchema { get; }

		// https://github.com/npgsql/npgsql/issues/3665
		// 6.0.0
		private static readonly Version MinBigIntegerVersion = new (6, 0);

		public static NpgsqlProviderAdapter GetInstance()
		{
			if (_instance == null)
			{
				lock (_syncRoot)
					_instance ??= GetNpgsqlInstance();
			}

			return _instance;

			static NpgsqlProviderAdapter GetNpgsqlInstance()
			{
				var assembly = Common.Tools.TryLoadAssembly(AssemblyName, null);
				if (assembly == null)
					throw new InvalidOperationException($"Cannot load assembly {AssemblyName}");

				var connectionType     = assembly.GetType($"{ClientNamespace}.NpgsqlConnection"  , true)!;
				var parameterType      = assembly.GetType($"{ClientNamespace}.NpgsqlParameter"   , true)!;
				var dataReaderType     = assembly.GetType($"{ClientNamespace}.NpgsqlDataReader"  , true)!;
				var commandType        = assembly.GetType($"{ClientNamespace}.NpgsqlCommand"     , true)!;
				var transactionType    = assembly.GetType($"{ClientNamespace}.NpgsqlTransaction" , true)!;
				var dbType             = assembly.GetType($"{TypesNamespace}.NpgsqlDbType"       , true)!;
				var npgsqlDateType     = assembly.GetType($"{TypesNamespace}.NpgsqlDate"         , false);
				var npgsqlPointType    = assembly.GetType($"{TypesNamespace}.NpgsqlPoint"        , true)!;
				var npgsqlLSegType     = assembly.GetType($"{TypesNamespace}.NpgsqlLSeg"         , true)!;
				var npgsqlBoxType      = assembly.GetType($"{TypesNamespace}.NpgsqlBox"          , true)!;
				var npgsqlCircleType   = assembly.GetType($"{TypesNamespace}.NpgsqlCircle"       , true)!;
				var npgsqlPathType     = assembly.GetType($"{TypesNamespace}.NpgsqlPath"         , true)!;
				var npgsqlPolygonType  = assembly.GetType($"{TypesNamespace}.NpgsqlPolygon"      , true)!;
				var npgsqlLineType     = assembly.GetType($"{TypesNamespace}.NpgsqlLine"         , true)!;
				var npgsqlInetType     = assembly.GetType($"{TypesNamespace}.NpgsqlInet"         , true)!;
				var npgsqlCidrType     = assembly.GetType($"{TypesNamespace}.NpgsqlCidr"         , false);
				var npgsqlTimeSpanType = assembly.GetType($"{TypesNamespace}.NpgsqlTimeSpan"     , false);
				var npgsqlDateTimeType = assembly.GetType($"{TypesNamespace}.NpgsqlDateTime"     , false);
				var npgsqlRangeTType   = assembly.GetType($"{TypesNamespace}.NpgsqlRange`1"      , true)!;
				var npgsqlIntervalType = assembly.GetType($"{TypesNamespace}.NpgsqlInterval"     , false);
				var npgsqlCubeType     = assembly.GetType($"{TypesNamespace}.NpgsqlCube"         , false);

				var npgsqlBinaryImporterType = assembly.GetType($"{ClientNamespace}.NpgsqlBinaryImporter", true)!;

				var supportsBigInteger = assembly.GetName().Version >= MinBigIntegerVersion;

				var typeMapper = new TypeMapper();
				typeMapper.RegisterTypeWrapper<NpgsqlConnection>(connectionType);
				typeMapper.RegisterTypeWrapper<NpgsqlParameter>(parameterType);
				typeMapper.RegisterTypeWrapper<NpgsqlDbType>(dbType);
				typeMapper.RegisterTypeWrapper<NpgsqlBinaryImporter>(npgsqlBinaryImporterType);
				typeMapper.FinalizeMappings();

				var paramMapper   = typeMapper.Type<NpgsqlParameter>();
				var dbTypeBuilder = paramMapper.Member(p => p.NpgsqlDbType);

				var pConnection = Expression.Parameter(typeof(DbConnection));
				var pCommand    = Expression.Parameter(typeof(string));
				var pToken      = Expression.Parameter(typeof(CancellationToken));

				var beginBinaryImport = Expression
					.Lambda<Func<DbConnection, string, NpgsqlBinaryImporter>>(
						typeMapper.MapExpression((DbConnection conn, string command) => typeMapper.Wrap<NpgsqlBinaryImporter>(((NpgsqlConnection)(object)conn).BeginBinaryImport(command)), pConnection, pCommand),
						pConnection, pCommand
					)
					.CompileExpression();

				Func<DbConnection, string, CancellationToken, Task<NpgsqlBinaryImporter>>? beginBinaryImportAsync = null;
				if (connectionType.GetMethod(nameof(BeginBinaryImportAsync)) != null)
				{
					beginBinaryImportAsync = Expression
						.Lambda<Func<DbConnection, string, CancellationToken, Task<NpgsqlBinaryImporter>>>(
							typeMapper.MapExpression((DbConnection conn, string command, CancellationToken cancellationToken) => typeMapper.WrapTask<NpgsqlBinaryImporter>(((NpgsqlConnection)(object)conn).BeginBinaryImportAsync(command, cancellationToken)), pConnection, pCommand, pToken),
							pConnection, pCommand, pToken
						)
						.CompileExpression();
				}

				// create mapping schema
				var mappingSchema = new MappingSchema();

				// date/time types
				if (npgsqlDateType != null)
					AddScalarType(npgsqlDateType);
				if (npgsqlDateTimeType != null)
					AddScalarType(npgsqlDateTimeType);
				if (npgsqlTimeSpanType != null)
				{
					AddScalarType(npgsqlTimeSpanType, DataType.Interval);
				}

				Expression? npgsqlIntervalReader = null;
				if (npgsqlIntervalType != null)
				{
					AddScalarType(npgsqlIntervalType, DataType.Interval);

					var reader  = Expression.Parameter(typeof(DbDataReader));
					var ordinal = Expression.Parameter(typeof(int));
					var body    = Expression.Call(reader, nameof(DbDataReader.GetFieldValue), [npgsqlIntervalType], [ordinal]);

					npgsqlIntervalReader = Expression.Lambda(body, reader, ordinal);
				}

				// NpgsqlDateTimeType => DateTimeOffset
				if (npgsqlDateTimeType != null)
				{
					var p = Expression.Parameter(npgsqlDateTimeType, "p");
					var pi = p.Type.GetProperty("DateTime");

					Expression expr = pi != null
						// < 3.2.0
						// https://github.com/npgsql/npgsql/commit/3894175f970b611f6428757a932b6393749da958#diff-c792076ac0455dd0f2852822ea38b0aaL166
						? Expression.Property(p, pi)
						// 3.2.0+
						: Expression.Call(p, "ToDateTime", null);

					var npgsqlDateTimeToDateTimeOffsetMapper = Expression
						.Lambda(
							Expression.New(
								MemberHelper.ConstructorOf(() => new DateTimeOffset(new DateTime())),
								expr
							),
							p
						);

					mappingSchema.SetConvertExpression(npgsqlDateTimeType, typeof(DateTimeOffset), npgsqlDateTimeToDateTimeOffsetMapper);
				}

				// inet types
				AddScalarType(npgsqlInetType);
				// npgsql4 obsoletes NpgsqlInetType and returns ValueTuple<IPAddress, int>
				// we should be able to map it properly
				// Note that obsoletion was removed in v8
				// (IPAddress, int) => NpgsqlInet
				{
					var valueTypeType = Type.GetType("System.ValueTuple`2", throwOnError: false);
					if (valueTypeType != null)
					{
						// v8 switched from int to byte for NpgsqlInet.Netmask
						var netmaskType = typeof(byte);
						var ctor = npgsqlInetType.GetConstructorEx(BindingFlags.ExactBinding | BindingFlags.Public | BindingFlags.Instance, new[] { typeof(IPAddress), netmaskType });
						if (ctor == null)
						{
							netmaskType = typeof(int);
							ctor = npgsqlInetType.GetConstructorEx(new[] { typeof(IPAddress), netmaskType })
								?? throw new InvalidOperationException("Cannot find NpgsqlInet constructor");
						}

						var inetTupleType = valueTypeType.MakeGenericType(typeof(IPAddress), typeof(int));
						var p = Expression.Parameter(inetTupleType, "p");

						var tupleToInetTypeMapper = Expression.Lambda(
							Expression.New(
								ctor,
								ExpressionHelper.Field(p, nameof(ValueTuple<,>.Item1)),
								netmaskType == typeof(byte)
									? Expression.Convert(ExpressionHelper.Field(p, nameof(ValueTuple<,>.Item2)), netmaskType)
									: ExpressionHelper.Field(p, nameof(ValueTuple<,>.Item2))
							),
							p);

						mappingSchema.SetConvertExpression(inetTupleType!, npgsqlInetType, tupleToInetTypeMapper);
					}
				}

				// Cidr was extracted from NpgsqlInet in Npgsql 8
				if (npgsqlCidrType != null)
				{
					AddScalarType(npgsqlCidrType);

					// (IPAddress, int) => NpgsqlCidr
					var valueTypeType = Type.GetType("System.ValueTuple`2", false);
					if (valueTypeType != null)
					{
						var ctor = npgsqlCidrType.GetConstructorEx(new[] { typeof(IPAddress), typeof(byte) })
							?? throw new InvalidOperationException("Cannot find NpgsqlCidr constructor");

						var cidrTupleType = valueTypeType.MakeGenericType(typeof(IPAddress), typeof(int));
						var p = Expression.Parameter(cidrTupleType, "p");

						var tupleToCidrTypeMapper = Expression
							.Lambda(
								Expression.New(
									ctor,
									ExpressionHelper.Field(p, nameof(ValueTuple<,>.Item1)),
									Expression.Convert(ExpressionHelper.Field(p, nameof(ValueTuple<,>.Item2)), typeof(byte))
								),
								p
							);

						mappingSchema.SetConvertExpression(cidrTupleType!, npgsqlCidrType, tupleToCidrTypeMapper);
					}
				}

				// ranges
				AddScalarType(npgsqlRangeTType);

				// Range To Parameter conversons
				{
					void SetRangeConversion<T>(string? fromDbType = null, DataType fromDataType = DataType.Undefined, string? toDbType = null, DataType toDataType = DataType.Undefined)
					{
						var rangeType  = npgsqlRangeTType.MakeGenericType(typeof(T));
						var fromType   = new DbDataType(rangeType, fromDataType, fromDbType);
						var toType     = new DbDataType(typeof(DataParameter), toDataType, toDbType);
						var rangeParam = Expression.Parameter(rangeType, "p");

						mappingSchema.SetConvertExpression(fromType, toType,
							Expression.Lambda(
								Expression.New(
									MemberHelper.ConstructorOf(
										() => new DataParameter("", null, DataType.Undefined, toDbType)),
									Expression.Constant(""),
									Expression.Convert(rangeParam, typeof(object)),
									Expression.Constant(toDataType),
									Expression.Constant(toDbType, typeof(string))
								)
								, rangeParam)
						);
					}

					SetRangeConversion<byte>();
					SetRangeConversion<int>();
					SetRangeConversion<double>();
					SetRangeConversion<float>();
					SetRangeConversion<decimal>();

					SetRangeConversion<DateTime>(fromDbType: "daterange", toDbType: "daterange");

					SetRangeConversion<DateTime>(fromDbType: "tsrange", toDbType: "tsrange");
					SetRangeConversion<DateTime>(toDbType: "tsrange");

					SetRangeConversion<DateTime>(fromDbType: "tstzrange", toDbType: "tstzrange");

					SetRangeConversion<DateTimeOffset>("tstzrange");
				}

				// spatial types
				AddScalarType(npgsqlPointType);
				AddScalarType(npgsqlLSegType);
				AddScalarType(npgsqlBoxType);
				AddScalarType(npgsqlPathType);
				AddScalarType(npgsqlCircleType);
				AddScalarType(npgsqlPolygonType);
				AddScalarType(npgsqlLineType);

				if (npgsqlCubeType != null)
					AddScalarType(npgsqlCubeType);

				var connectionFactory = typeMapper.BuildTypedFactory<string, NpgsqlConnection, DbConnection>(connectionString => new NpgsqlConnection(connectionString));

				return new NpgsqlProviderAdapter(
					connectionType,
					dataReaderType,
					parameterType,
					commandType,
					transactionType,
					connectionFactory,

					dbType,

					mappingSchema,

					npgsqlDateType,
					npgsqlPointType,
					npgsqlLSegType,
					npgsqlBoxType,
					npgsqlCircleType,
					npgsqlPathType,
					npgsqlPolygonType,
					npgsqlLineType,
					npgsqlInetType,
					npgsqlCidrType,
					npgsqlTimeSpanType,
					npgsqlDateTimeType,
					npgsqlRangeTType,
					npgsqlIntervalType,
					npgsqlCubeType,

					supportsBigInteger,

					npgsqlIntervalReader,

					dbTypeBuilder.BuildSetter<DbParameter>(),
					dbTypeBuilder.BuildGetter<DbParameter>(),

					beginBinaryImport,
					beginBinaryImportAsync,
					typeMapper.Wrap<NpgsqlConnection>);

				void AddScalarType(Type type, DataType dataType = DataType.Udt)
				{
					if (!type.IsValueType)
					{
						mappingSchema.AddScalarType(type, null, true, dataType);
						mappingSchema.AddScalarType(type.MakeArrayType(), null, true, dataType | DataType.Array);
						mappingSchema.AddScalarType(type.MakeListType(), null, true, dataType | DataType.Array);
						mappingSchema.AddScalarType(type.MakeIReadOnlyListType(), null, true, dataType | DataType.Array);
					}
					else
					{
						mappingSchema.AddScalarType(type, dataType);
						mappingSchema.AddScalarType(type.MakeArrayType(), dataType | DataType.Array);
						mappingSchema.AddScalarType(type.MakeListType(), dataType | DataType.Array);
						mappingSchema.AddScalarType(type.MakeIReadOnlyListType(), dataType | DataType.Array);
					}
				}
			}
		}

		#region Wrappers

		[Wrapper]
		private sealed class NpgsqlParameter
		{
			public NpgsqlDbType NpgsqlDbType { get; set; }
		}

		// Npgsql 4 changed numerical values for fields, so we should be careful when work with
		// flag-like fields Range and Array.
		[Wrapper]
		public enum NpgsqlDbType
		{
			Abstime                        = 33,
			Bigint                         = 1,
			Bit                            = 25,
			Boolean                        = 2,
			Box                            = 3,
			Bytea                          = 4,
			Char                           = 6,
			Cid                            = 43,
			Cidr                           = 44,
			Circle                         = 5,
			/// <summary>
			/// Npgsql 3.0.?.
			/// </summary>
			Citext                         = 51,
			Date                           = 7,
			Double                         = 8,
			/// <summary>
			/// Npgsql 4.0.0+.
			/// </summary>
			Geography                      = 55,
			/// <summary>
			/// Npgsql 3.1.0+.
			/// </summary>
			Geometry                       = 50,
			Hstore                         = 37,
			Inet                           = 24,
			/// <summary>
			/// Npgsql 3.1.0+.
			/// </summary>
			Int2Vector                     = 52,
			Integer                        = 9,
			InternalChar                   = 38,
			Interval                       = 30,
			Json                           = 35,
			Jsonb                          = 36,
			Line                           = 10,
			LSeg                           = 11,
			MacAddr                        = 34,
			/// <summary>
			/// Npgsql 3.2.7+.
			/// </summary>
			MacAddr8                       = 54,
			Money                          = 12,
			Name                           = 32,
			Numeric                        = 13,
			Oid                            = 41,
			Oidvector                      = 29,
			Path                           = 14,
			Point                          = 15,
			Polygon                        = 16,
			Real                           = 17,
			Refcursor                      = 23,
			/// <summary>
			/// Npgsql 4.0.3+.
			/// </summary>
			Regconfig                      = 56,
			/// <summary>
			/// Npgsql 3.0.2.
			/// </summary>
			Regtype                        = 49,
			Smallint                       = 18,
			Text                           = 19,
			/// <summary>
			/// Npgsql 3.1.0+.
			/// </summary>
			Tid                            = 53,
			Time                           = 20,
			Timestamp                      = 21,
			/// <summary>
			/// Added as alias to <see cref="TimestampTZ"/> in npgsql 4.0.0.
			/// Don't use it, as it will not work with 3.x.
			/// </summary>
			// don't remove, both values valid and must be defined
			[Obsolete("Marked obsolete to avoid unintentional use"), EditorBrowsable(EditorBrowsableState.Never)]
			TimestampTz                    = 26,
			// members with same name but different case
			[CLSCompliant(false)]
			TimestampTZ                    = 26,
			/// <summary>
			/// Added as alias to <see cref="TimeTZ"/> in npgsql 4.0.0.
			/// Don't use it, as it will not work with 3.x.
			/// </summary>
			// don't remove, both values valid and must be defined
			[Obsolete("Marked obsolete to avoid unintentional use"), EditorBrowsable(EditorBrowsableState.Never)]
			TimeTz                         = 31,
			// members with same name but different case
			[CLSCompliant(false)]
			TimeTZ                         = 31,
			TsQuery                        = 46,
			TsVector                       = 45,
			Unknown                        = 40,
			Uuid                           = 27,
			Varbit                         = 39,
			Varchar                        = 22,
			Xid                            = 42,
			Xml                            = 28,
			// v5+
			JsonPath                       = 57,
			LQuery                         = 61,
			LTree                          = 60,
			LTxtQuery                      = 62,
			PgLsn                          = 59,
			// v5.0.10+
			Xid8                           = 64,
			// v6.0.0+
			IntegerRange                   = Range | Integer,
			BigIntRange                    = Range | Bigint,
			NumericRange                   = Range | Numeric,
			TimestampRange                 = Range | Timestamp,
			TimestampTzRange               = Range | TimestampTZ,
			DateRange                      = Range | Date,
			IntegerMultirange              = Multirange | Integer,
			BigIntMultirange               = Multirange | Bigint,
			NumericMultirange              = Multirange | Numeric,
			TimestampMultirange            = Multirange | Timestamp,
			TimestampTzMultirange          = Multirange | TimestampTZ,
			DateMultirange                 = Multirange | Date,

			// flags
			Array      = int.MinValue,
			// 3.2.7+
			Range      = 0x40000000,
			// v6.0.0+
			Multirange = 0x20000000,

			// v10
			Cube                           = 63,
		}

		[Wrapper]
		public class NpgsqlConnection : TypeWrapper
		{
			[SuppressMessage("Style", "IDE0051:Remove unused private members", Justification = "Used from reflection")]
			private static object[] Wrappers { get; } =
			{
				// [0]: get PostgreSqlVersion
				(Expression<Func<NpgsqlConnection, Version>>)(this_ => this_.PostgreSqlVersion),
				// [1]: get PostgresParameters
				new Tuple<LambdaExpression, bool>((Expression<Func<NpgsqlConnection, IReadOnlyDictionary<string, string>?>>)(this_ => this_.PostgresParameters), true),
			};

			public NpgsqlConnection(object instance, Delegate[] wrappers) : base(instance, wrappers)
			{
			}

			public NpgsqlConnection(string connectionString) => throw new NotSupportedException();

			public Version PostgreSqlVersion => ((Func<NpgsqlConnection, Version>)CompiledWrappers[0])(this);

			/// <summary>
			/// Server parameters reported at startup (<c>server_encoding</c> among them); <see langword="null"/> when the
			/// loaded Npgsql has no such member.
			/// </summary>
			public IReadOnlyDictionary<string, string>? PostgresParameters => CompiledWrappers[1] is Func<NpgsqlConnection, IReadOnlyDictionary<string, string>?> get ? get(this) : null;

			// not implemented, as it is not called from wrapper
			internal NpgsqlBinaryImporter BeginBinaryImport(string copyFromCommand) => throw new NotSupportedException();
			internal Task<NpgsqlBinaryImporter> BeginBinaryImportAsync(string copyFromCommand, CancellationToken cancellationToken) => throw new NotSupportedException();
		}

		#region BulkCopy
		[Wrapper]
		public sealed class NpgsqlBinaryImporter : TypeWrapper
		{
			[SuppressMessage("Style", "IDE0051:Remove unused private members", Justification = "Used from reflection")]
			private static object[] Wrappers { get; }
				= new object[]
			{
				// depending on npgsql version, [0] or [1] will fail to compile and CompiledWrappers will contain null
				// [0]: Cancel
				new Tuple<LambdaExpression, bool>((Expression<Action<NpgsqlBinaryImporter>>)(this_ => this_.Cancel()), true),
				// [1]: Complete: pre-v5
				new Tuple<LambdaExpression, bool>((Expression<Action<NpgsqlBinaryImporter>>)(this_ => this_.Complete()), true),
				// [2]: Complete: v5+
				new Tuple<LambdaExpression, bool>((Expression<Func<NpgsqlBinaryImporter, ulong>>)(this_ => this_.Complete5()), true),
				// [3]: Dispose
				(Expression<Action<NpgsqlBinaryImporter>>                                  )(this_ => this_.Dispose()),
				// [4]: StartRow
				(Expression<Action<NpgsqlBinaryImporter>>                                  )(this_ => this_.StartRow()),
				// [5]: CompleteAsync
				new Tuple<LambdaExpression, bool>
				((Expression<Func<NpgsqlBinaryImporter, CancellationToken, ValueTask<ulong>>>)((this_, token) => this_.CompleteAsync(token)), true),
				// [6]: DisposeAsync
				new Tuple<LambdaExpression, bool>
				((Expression<Func<NpgsqlBinaryImporter, ValueTask                          >>)(this_ => this_.DisposeAsync()), true),
				// [7]: StartRowAsync
				new Tuple<LambdaExpression, bool>
				((Expression<Func<NpgsqlBinaryImporter, CancellationToken, Task                       >>)((this_, token) => this_.StartRowAsync(token)), true),
				// [8]: WriteAsync
				new Tuple<LambdaExpression, bool>
				((Expression<Func<NpgsqlBinaryImporter, object?, NpgsqlDbType, CancellationToken, Task>>)((this_, value, type, token) => this_.WriteAsync(value, type, token)), true),
				// [9]: Write
				(Expression<Action<NpgsqlBinaryImporter, object?, NpgsqlDbType                        >>)((this_, value, type) => this_.Write(value, type)),
				// [10]: Write
				(Expression<Action<NpgsqlBinaryImporter, object?, string                              >>)((this_, value, dataTypeName) => this_.Write(value, dataTypeName)),
				// [11]: WriteAsync
				new Tuple<LambdaExpression, bool>
				((Expression<Func<NpgsqlBinaryImporter, object?, string      , CancellationToken, Task>>)((this_, value, dataTypeName, token) => this_.WriteAsync(value, dataTypeName, token)), true),
				// [12]: set Timeout
				new Tuple<LambdaExpression, bool>(PropertySetter((NpgsqlBinaryImporter this_) => this_.Timeout), true),
			};

			public NpgsqlBinaryImporter(object instance, Delegate[] wrappers) : base(instance, wrappers)
			{
			}

			[SuppressMessage("Design", "CA1044:Properties should not be write only", Justification = "We need fake setter for mapping API")]
			public TimeSpan Timeout
			{
				private get => throw new InvalidOperationException("Getter doesn't exist on actual property");
				set => ((Action<NpgsqlBinaryImporter, TimeSpan>)CompiledWrappers[12])(this, value);
			}

			/// <summary>
			/// Npgsql 3.x provides Cancel method.
			/// Npgsql 4.x uses Complete method.
			/// https://github.com/npgsql/npgsql/issues/1646.
			/// </summary>
			public void Cancel()   => ((Action<NpgsqlBinaryImporter>)CompiledWrappers[0])(this);
			public void Complete() => ((Action<NpgsqlBinaryImporter>)CompiledWrappers[1])(this);
			[CLSCompliant(false)]
			[TypeWrapperName("Complete")]
			public ulong Complete5() => ((Func<NpgsqlBinaryImporter, ulong>)CompiledWrappers[2])(this);
			public void Dispose()  => ((Action<NpgsqlBinaryImporter>)CompiledWrappers[3])(this);
			public void StartRow() => ((Action<NpgsqlBinaryImporter>)CompiledWrappers[4])(this);
			public void Write<T>(T value, NpgsqlDbType npgsqlDbType) => ((Action<NpgsqlBinaryImporter, object?, NpgsqlDbType>)CompiledWrappers[9])(this, value, npgsqlDbType);
			public void Write<T>(T value, string dataTypeName) => ((Action<NpgsqlBinaryImporter, object?, string>)CompiledWrappers[10])(this, value, dataTypeName);

#pragma warning disable CS3002 // Return type is not CLS-compliant
			public ValueTask<ulong> CompleteAsync(CancellationToken cancellationToken)
				=> ((Func<NpgsqlBinaryImporter, CancellationToken, ValueTask<ulong>>)CompiledWrappers[5])(this, cancellationToken);
#pragma warning restore CS3002 // Return type is not CLS-compliant
			public ValueTask DisposeAsync()
				=> ((Func<NpgsqlBinaryImporter, ValueTask>)CompiledWrappers[6])(this);
			public Task StartRowAsync(CancellationToken cancellationToken)
				=> ((Func<NpgsqlBinaryImporter, CancellationToken, Task>)CompiledWrappers[7])(this, cancellationToken);

			public Task WriteAsync<T>(T value, NpgsqlDbType npgsqlDbType, CancellationToken cancellationToken)
				=> ((Func<NpgsqlBinaryImporter, object?, NpgsqlDbType, CancellationToken, Task>)CompiledWrappers[8])(this, value, npgsqlDbType, cancellationToken);
			public Task WriteAsync<T>(T value, string dataTypeName, CancellationToken cancellationToken)
				=> ((Func<NpgsqlBinaryImporter, object?, string, CancellationToken, Task>)CompiledWrappers[11])(this, value, dataTypeName, cancellationToken);

			public bool HasComplete => CompiledWrappers[1] != null;
			public bool HasComplete5 => CompiledWrappers[2] != null;

			public bool SupportsAsync => CompiledWrappers[5] != null && CompiledWrappers[6] != null && CompiledWrappers[7] != null && CompiledWrappers[8] != null;

			public bool SupportsTimeout => CompiledWrappers[12] != null;
		}

		#endregion
		#endregion
	}
}
