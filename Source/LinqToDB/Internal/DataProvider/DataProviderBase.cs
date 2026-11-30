using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Data.Common;
using System.Data.Linq;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

using LinqToDB.Data;
using LinqToDB.DataProvider;
using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Infrastructure;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Linq.Translation;
using LinqToDB.Mapping;
using LinqToDB.SchemaProvider;

namespace LinqToDB.Internal.DataProvider
{
	public abstract class DataProviderBase : IDataProvider, IInfrastructure<IServiceProvider>
	{
		#region .ctor

		protected DataProviderBase(string name, MappingSchema mappingSchema)
		{
			Name             = name;
			MappingSchema    = mappingSchema;
			// set default flags values explicitly even for default values
			SqlProviderFlags = new SqlProviderFlags()
			{
				AcceptsTakeAsParameter               = true,
				IsSkipSupported                      = true,
				IsSubQueryTakeSupported              = true,
				IsDerivedTableTakeSupported          = true,
				IsCorrelatedSubQueryTakeSupported    = true,
				IsSupportsJoinWithoutCondition       = true,
				IsSubQuerySkipSupported              = true,
				IsSubQueryColumnSupported            = true,
				IsCountSubQuerySupported             = true,
				IsInsertOrUpdateSupported            = true,
				CanCombineParameters                 = true,
				MaxInListValuesCount                 = int.MaxValue,
				MaxCombinedCommandLength             = 60_000,
				MaxStatementsPerCombinedGroup        = 32,
				MaxCombinedCommandParameters         = int.MaxValue,
				IsCrossJoinSupported                 = true,
				IsDistinctSetOperationsSupported     = true,
				AcceptsOuterExpressionInAggregate    = true,
				IsUpdateFromSupported                = true,
				DefaultMultiQueryIsolationLevel      = IsolationLevel.RepeatableRead,
				RowConstructorSupport                = RowFeature.None,
				IsWindowFunctionsSupported           = true,
				IsDerivedTableOrderBySupported       = true,
				IsOrderByAggregateFunctionSupported  = true,
			};

			SetField<DbDataReader, bool>    ((r,i) => r.GetBoolean (i));
			SetField<DbDataReader, byte>    ((r,i) => r.GetByte    (i));
			SetField<DbDataReader, char>    ((r,i) => r.GetChar    (i));
			SetField<DbDataReader, short>   ((r,i) => r.GetInt16   (i));
			SetField<DbDataReader, int>     ((r,i) => r.GetInt32   (i));
			SetField<DbDataReader, long>    ((r,i) => r.GetInt64   (i));
			SetField<DbDataReader, float>   ((r,i) => r.GetFloat   (i));
			SetField<DbDataReader, double>  ((r,i) => r.GetDouble  (i));
			SetField<DbDataReader, string>  ((r,i) => r.GetString  (i));
			SetField<DbDataReader, decimal> ((r,i) => r.GetDecimal (i));
			SetField<DbDataReader, DateTime>((r,i) => r.GetDateTime(i));
			SetField<DbDataReader, Guid>    ((r,i) => r.GetGuid    (i));
			SetField<DbDataReader, byte[]>  ((r,i) => (byte[])r.GetValue(i));
		}

		#endregion

		#region Public Members

		public          string           Name                  { get; }
		public abstract string?          ConnectionNamespace   { get; }
		public abstract Type             DataReaderType        { get; }
		public virtual  MappingSchema    MappingSchema         { get; }
		public          SqlProviderFlags SqlProviderFlags      { get; }
		public abstract TableOptions     SupportedTableOptions { get; }
		public virtual  bool             TransactionsSupported => true;

		public static Func<IDataProvider, DbConnection, DbConnection>? OnConnectionCreated { get; set; }

		public virtual void InitContext(IDataContext dataContext)
		{
		}

		private int? _id;
		public  int   ID
		{
			get
			{
				if (_id == null)
				{
					using var idBuilder = new IdentifierBuilder(Name);
					_id = idBuilder.CreateID();
				}

				return _id.Value;
			}
		}

		public DbConnection CreateConnection(string connectionString)
		{
			var connection = CreateConnectionInternal(connectionString);

			if (OnConnectionCreated != null)
				connection = OnConnectionCreated(this, connection);

			return connection;
		}

		protected abstract DbConnection  CreateConnectionInternal (string connectionString);
		public    abstract ISqlBuilder   CreateSqlBuilder(MappingSchema   mappingSchema, DataOptions dataOptions);
		public    abstract ISqlOptimizer GetSqlOptimizer (DataOptions     dataOptions);

		public virtual DbCommand InitCommand(DataConnection dataConnection, DbCommand command, CommandType commandType, string commandText, DataParameter[]? parameters, bool withParameters)
		{
			command.CommandType = commandType;

			ClearCommandParameters(command);

			command.CommandText = commandText;

			return command;
		}

		public virtual void ClearCommandParameters(DbCommand command)
		{
			if (command.Parameters.Count != 0)
				command.Parameters.Clear();
		}

		public virtual void DisposeCommand(DbCommand command)
		{
			ClearCommandParameters(command);
#pragma warning disable RS0030 // Do not use banned APIs
			command.Dispose();
#pragma warning restore RS0030 // Do not use banned APIs
		}

		public virtual ValueTask DisposeCommandAsync(DbCommand command)
		{
			ClearCommandParameters(command);
#pragma warning disable RS0030 // Do not use banned APIs
			return command.DisposeAsync();
#pragma warning restore RS0030 // Do not use banned APIs
		}

		// TODO: Remove in v7
		[Obsolete("This API scheduled for removal in v7"), EditorBrowsable(EditorBrowsableState.Never)]
		public virtual object? GetConnectionInfo(DataConnection dataConnection, string parameterName)
		{
			return null;
		}

		public virtual CommandBehavior GetCommandBehavior(CommandBehavior commandBehavior)
		{
			return commandBehavior;
		}

		/// <summary>
		/// Creates disposable object, which should be disposed by caller after database query execution completed.
		/// Could be used to execute provider's method with scope-specific settings, e.g. with Invariant culture to
		/// workaround incorrect culture handling in provider.
		/// </summary>
		/// <param name="dataConnection">Current data connection object.</param>
		/// <returns>Scoped execution disposable object or <see langword="null"/> if provider doesn't need scoped configuration.</returns>
		public virtual IExecutionScope? ExecuteScope(DataConnection dataConnection) => null;

		#endregion

		#region Helpers

		public readonly ConcurrentDictionary<ReaderInfo,Expression> ReaderExpressions = new ();

		protected void SetCharField(string dataTypeName, Expression<Func<DbDataReader, int,string>> expr)
		{
			ReaderExpressions[new ReaderInfo { FieldType = typeof(string), DataTypeName = dataTypeName }] = expr;
		}

		protected void SetCharFieldToType<T>(string dataTypeName, Expression<Func<DbDataReader, int, string>> expr)
		{
			ReaderExpressions[new ReaderInfo { ToType = typeof(T), FieldType = typeof(string), DataTypeName = dataTypeName }] = expr;
		}

		protected void SetField<TP,T>(Expression<Func<TP,int,T>> expr)
		{
			ReaderExpressions[new ReaderInfo { FieldType = typeof(T) }] = expr;
		}

		protected void SetField<TP,T>(string dataTypeName, Expression<Func<TP,int,T>> expr)
		{
			ReaderExpressions[new ReaderInfo { FieldType = typeof(T), DataTypeName = dataTypeName }] = expr;
		}

		protected void SetField<TP,T>(string dataTypeName, Type fieldType, Expression<Func<TP,int,T>> expr)
		{
			ReaderExpressions[new ReaderInfo { FieldType = fieldType, DataTypeName = dataTypeName }] = expr;
		}

		protected void SetProviderField<TP,T>(Expression<Func<TP,int,T>> expr, string? dataTypeName = null)
		{
			ReaderExpressions[new ReaderInfo { ProviderFieldType = typeof(T), DataTypeName = dataTypeName }] = expr;
		}

		protected void SetProviderField<TP, T>(Type providerFieldType, Expression<Func<TP,int,T>> expr, string? dataTypeName = null)
		{
			ReaderExpressions[new ReaderInfo { ToType = typeof(T), ProviderFieldType = providerFieldType, DataTypeName = dataTypeName }] = expr;
		}

		protected void SetProviderField<TP,T,TS>(Expression<Func<TP,int,T>> expr, string? dataTypeName = null, Type? dataReaderType = null)
		{
			ReaderExpressions[new ReaderInfo { ToType = typeof(T), ProviderFieldType = typeof(TS), DataTypeName = dataTypeName, DataReaderType = dataReaderType }] = expr;
		}

		protected void SetToType<TP,T,TF>(Expression<Func<TP,int,T>> expr)
		{
			ReaderExpressions[new ReaderInfo { ToType = typeof(T), FieldType = typeof(TF) }] = expr;
		}

		protected void SetToType<TP, T, TF>(string dataTypeName, Expression<Func<TP, int, T>> expr)
		{
			ReaderExpressions[new ReaderInfo { ToType = typeof(T), FieldType = typeof(TF), DataTypeName = dataTypeName }] = expr;
		}

		protected virtual string? NormalizeTypeName(string? typeName)
		{
			return typeName;
		}

		#endregion

		#region GetReaderExpression

		public virtual Expression GetReaderExpression(DbDataReader reader, int idx, Expression readerExpression, Type? toType)
		{
			var fieldType    = reader.GetFieldType(idx);
			var providerType = reader.GetProviderSpecificFieldType(idx);
			var typeName     = reader.GetDataTypeName(idx);

			if (fieldType == null)
			{
				var name = reader.GetName(idx);
				throw new LinqToDBException($"Can't create '{typeName}' type or '{providerType}' specific type for {name}.");
			}

			typeName = NormalizeTypeName(typeName);

			var dataReaderType = readerExpression.Type;

			if (FindExpression(new ReaderInfo { DataReaderType = dataReaderType, ToType = toType, ProviderFieldType = providerType, FieldType = fieldType, DataTypeName = typeName }, out var expr) ||
			    FindExpression(new ReaderInfo { DataReaderType = dataReaderType, ToType = toType, ProviderFieldType = providerType, FieldType = fieldType                          }, out expr) ||
			    FindExpression(new ReaderInfo { DataReaderType = dataReaderType, ToType = toType, ProviderFieldType = providerType,                        DataTypeName = typeName }, out expr) ||
			    FindExpression(new ReaderInfo { DataReaderType = dataReaderType, ToType = toType, ProviderFieldType = providerType                                                 }, out expr) ||
			    FindExpression(new ReaderInfo { DataReaderType = dataReaderType,                  ProviderFieldType = providerType                                                 }, out expr) ||
			    FindExpression(new ReaderInfo { DataReaderType = dataReaderType,                  ProviderFieldType = providerType,                        DataTypeName = typeName }, out expr) ||
			    FindExpression(new ReaderInfo { DataReaderType = dataReaderType,                  ProviderFieldType = providerType, FieldType = fieldType, DataTypeName = typeName }, out expr) ||
			    FindExpression(new ReaderInfo { DataReaderType = dataReaderType,                  ProviderFieldType = providerType, FieldType = fieldType                          }, out expr) ||
			    FindExpression(new ReaderInfo { DataReaderType = dataReaderType, ToType = toType,                                   FieldType = fieldType, DataTypeName = typeName }, out expr) ||
			    FindExpression(new ReaderInfo { DataReaderType = dataReaderType, ToType = toType,                                   FieldType = fieldType                          }, out expr) ||
			    FindExpression(new ReaderInfo { DataReaderType = dataReaderType,                                                    FieldType = fieldType, DataTypeName = typeName }, out expr) ||
			    FindExpression(new ReaderInfo { DataReaderType = dataReaderType, ToType = toType                                                                                   }, out expr) ||
			    FindExpression(new ReaderInfo { DataReaderType = dataReaderType,                                                    FieldType = fieldType                          }, out expr))
				return expr;

			if (FindExpression(new ReaderInfo { ToType = toType, ProviderFieldType = providerType, FieldType = fieldType, DataTypeName = typeName }, out expr) ||
			    FindExpression(new ReaderInfo { ToType = toType, ProviderFieldType = providerType, FieldType = fieldType                          }, out expr) ||
			    FindExpression(new ReaderInfo { ToType = toType, ProviderFieldType = providerType,                        DataTypeName = typeName }, out expr) ||
			    FindExpression(new ReaderInfo { ToType = toType, ProviderFieldType = providerType                                                 }, out expr) ||
			    FindExpression(new ReaderInfo {                  ProviderFieldType = providerType                                                 }, out expr) ||
			    FindExpression(new ReaderInfo {                  ProviderFieldType = providerType,                        DataTypeName = typeName }, out expr) ||
			    FindExpression(new ReaderInfo {                  ProviderFieldType = providerType, FieldType = fieldType, DataTypeName = typeName }, out expr) ||
			    FindExpression(new ReaderInfo {                  ProviderFieldType = providerType, FieldType = fieldType                          }, out expr) ||
			    FindExpression(new ReaderInfo { ToType = toType,                                   FieldType = fieldType, DataTypeName = typeName }, out expr) ||
			    FindExpression(new ReaderInfo { ToType = toType,                                   FieldType = fieldType                          }, out expr) ||
			    FindExpression(new ReaderInfo {                                                    FieldType = fieldType, DataTypeName = typeName }, out expr) ||
			    FindExpression(new ReaderInfo { ToType = toType                                                                                   }, out expr) ||
			    FindExpression(new ReaderInfo {                                                    FieldType = fieldType                          }, out expr))
				return expr;

			var getValueMethodInfo = MemberHelper.MethodOf<DbDataReader>(r => r.GetValue(0));
			return Expression.Convert(
				Expression.Call(readerExpression, getValueMethodInfo, ExpressionInstances.Int32Array(idx)),
				fieldType);
		}

		protected bool FindExpression(ReaderInfo info, [NotNullWhen(true)] out Expression? expr)
		{
			if (ReaderExpressions.TryGetValue(info, out expr))
			{
				return true;
			}

			return false;
		}

		public virtual bool? IsDBNullAllowed(DataOptions options, DbDataReader reader, int idx)
		{
			var st = reader.GetSchemaTable();
			return st == null || st.Rows[idx].IsNull("AllowDBNull") || (bool)st.Rows[idx]["AllowDBNull"];
		}

		#endregion

		#region SetParameter

		public virtual void SetParameter(DataConnection dataConnection, DbParameter parameter, string name, DbDataType dataType, object? value)
		{
			switch (dataType.DataType)
			{
				case DataType.Char      :
				case DataType.NChar     :
				case DataType.VarChar   :
				case DataType.NVarChar  :
				case DataType.Text      :
				case DataType.NText     :
					if      (value is DateTimeOffset dto) value = dto.ToString("yyyy-MM-ddTHH:mm:ss.ffffff zzz", DateTimeFormatInfo.InvariantInfo);
					else if (value is DateTime dt)
					{
						value = dt.ToString(
							dt.Millisecond == 0
								? dt.Hour == 0 && dt.Minute == 0 && dt.Second == 0
									? "yyyy-MM-dd"
									: "yyyy-MM-ddTHH:mm:ss"
								: "yyyy-MM-ddTHH:mm:ss.fff",
							DateTimeFormatInfo.InvariantInfo);
					}
					else if (value is TimeSpan ts)
					{
						value = ts.ToString(
							ts.Days > 0
								? ts.Milliseconds > 0
									? "d\\.hh\\:mm\\:ss\\.fff"
									: "d\\.hh\\:mm\\:ss"
								: ts.Milliseconds > 0
									? "hh\\:mm\\:ss\\.fff"
									: "hh\\:mm\\:ss",
							DateTimeFormatInfo.InvariantInfo);
					}

					break;
				case DataType.Image     :
				case DataType.Binary    :
				case DataType.Blob      :
				case DataType.VarBinary :
					if (value is Binary binary) value = binary.ToArray();
					break;
				case DataType.Int64     :
					if (value is TimeSpan span) value = span.Ticks;
					break;
				case DataType.Xml       :
					     if (value is XDocument xdoc)       value = xdoc.ToString();
					else if (value is XmlDocument document) value = document.InnerXml;
					break;
			}

			parameter.ParameterName = name;
			SetParameterType(dataConnection, parameter, dataType);
			parameter.Value = value ?? DBNull.Value;
		}

		public virtual DbParameter CreateParameter(DataConnection dataConnection, DbCommand command, DataProviderParameterContext context)
		{
			var parameter = command.CreateParameter();
			var dataType  = InferParameterDataType(dataConnection, context.DbDataType, context.Value);

			if (context.Direction  != null) parameter.Direction = context.Direction.Value;

			if (context.IsDbDataTypeExplicit)
			{
				if (dataType.Length    != null) parameter.Size      =       dataType.Length   .Value;
				if (dataType.Precision != null) parameter.Precision = (byte)dataType.Precision.Value;
				if (dataType.Scale     != null) parameter.Scale     = (byte)dataType.Scale    .Value;
			}

			SetParameter(dataConnection, parameter, context.Name, dataType, context.Value);

			return parameter;
		}

		public virtual Type ConvertParameterType(Type type, DbDataType dataType)
		{
			switch (dataType.DataType)
			{
				case DataType.Char      :
				case DataType.NChar     :
				case DataType.VarChar   :
				case DataType.NVarChar  :
				case DataType.Text      :
				case DataType.NText     :
					if (type == typeof(DateTimeOffset)) return typeof(string);
					break;
				case DataType.Image     :
				case DataType.Binary    :
				case DataType.Blob      :
				case DataType.VarBinary :
					if (type == typeof(Binary)) return typeof(byte[]);
					break;
				case DataType.Int64     :
					if (type == typeof(TimeSpan)) return typeof(long);
					break;
				case DataType.Xml       :
					if (type == typeof(XDocument) ||
						type == typeof(XmlDocument)) return typeof(string);
					break;
			}

			return type;
		}

		public abstract ISchemaProvider GetSchemaProvider     ();

		protected virtual void SetParameterType(DataConnection dataConnection, DbParameter parameter, DbDataType dataType)
		{
			DbType dbType;

			switch (dataType.DataType)
			{
				case DataType.Char           : dbType = DbType.AnsiStringFixedLength; break;
				case DataType.VarChar        : dbType = DbType.AnsiString;            break;
				case DataType.NChar          : dbType = DbType.StringFixedLength;     break;
				case DataType.NVarChar       : dbType = DbType.String;                break;
				case DataType.Blob           :
				case DataType.Binary         : dbType = DbType.Binary;                break;
				case DataType.VarBinary      : dbType = DbType.Binary;                break;
				case DataType.Boolean        : dbType = DbType.Boolean;               break;
				case DataType.SByte          : dbType = DbType.SByte;                 break;
				case DataType.Int16          : dbType = DbType.Int16;                 break;
				case DataType.Int32          : dbType = DbType.Int32;                 break;
				case DataType.Int64          : dbType = DbType.Int64;                 break;
				case DataType.Byte           : dbType = DbType.Byte;                  break;
				case DataType.UInt16         : dbType = DbType.UInt16;                break;
				case DataType.UInt32         : dbType = DbType.UInt32;                break;
				case DataType.UInt64         : dbType = DbType.UInt64;                break;
				case DataType.Single         : dbType = DbType.Single;                break;
				case DataType.Double         : dbType = DbType.Double;                break;
				case DataType.Decimal        : dbType = DbType.Decimal;               break;
				case DataType.Guid           : dbType = DbType.Guid;                  break;
				case DataType.Date           : dbType = DbType.Date;                  break;
				case DataType.Time           : dbType = DbType.Time;                  break;
				case DataType.DateTime       : dbType = DbType.DateTime;              break;
				case DataType.DateTime2      : dbType = DbType.DateTime2;             break;
				case DataType.DateTimeOffset : dbType = DbType.DateTimeOffset;        break;
				case DataType.Variant        : dbType = DbType.Object;                break;
				case DataType.VarNumeric     : dbType = DbType.VarNumeric;            break;
				case DataType.SmallDecFloat  : dbType = DbType.Decimal;               break;
				case DataType.DecFloat       : dbType = DbType.Decimal;               break;
				default                      : return;
			}

			parameter.DbType = dbType;
		}

		protected virtual DbDataType InferParameterDataType(DataConnection dataConnection, DbDataType dbDataType, object? paramValue)
		{
			if (dbDataType.DataType != DataType.Undefined)
				return dbDataType;

			var newDataType = dbDataType.SystemType != typeof(object)
				? dataConnection.MappingSchema.GetDbDataType(dbDataType.SystemType).DataType
				: DataType.Undefined;

			if (newDataType == DataType.Undefined && paramValue != null)
				newDataType = dataConnection.MappingSchema.GetDbDataType(paramValue.GetType()).DataType;

			return dbDataType.WithDataType(newDataType);
		}

		#endregion

		#region BulkCopy

		public virtual BulkCopyRowsCopied BulkCopy<T>(DataOptions options, ITable<T> table, IEnumerable<T> source)
			where T : notnull
		{
			return new BasicBulkCopy().BulkCopy(options.BulkCopyOptions.BulkCopyType, table, options, source);
		}

		public virtual Task<BulkCopyRowsCopied> BulkCopyAsync<T>(DataOptions options, ITable<T> table,
			IEnumerable<T> source, CancellationToken cancellationToken)
			where T : notnull
		{
			return new BasicBulkCopy().BulkCopyAsync(options.BulkCopyOptions.BulkCopyType, table, options, source, cancellationToken);
		}

		public virtual Task<BulkCopyRowsCopied> BulkCopyAsync<T>(DataOptions options, ITable<T> table,
			IAsyncEnumerable<T> source, CancellationToken cancellationToken)
			where T: notnull
		{
			return new BasicBulkCopy().BulkCopyAsync(options.BulkCopyOptions.BulkCopyType, table, options, source, cancellationToken);
		}

		#endregion

		public virtual IQueryParametersNormalizer GetQueryParameterNormalizer() => new UniqueParametersNormalizer();

		protected abstract IMemberTranslator  CreateMemberTranslator();
		protected virtual  IMemberConverter   CreateMemberConverter()   => new LegacyMemberConverterBase();
		protected virtual  IIdentifierService CreateIdentifierService() => new DefaultIdentifierService();

		/// <summary>
		/// Charsets the database behind <paramref name="dataConnection"/> applies to generated identifiers, asked before
		/// the context's first SQL render. A provider whose aliases depend on them typically answers its options'
		/// encoding when set, else its detector's
		/// <see cref="ProviderDetectorBase{TProvider,TVersion}.GetIdentifierCharsets(DataConnection, bool)"/>.
		/// </summary>
		/// <param name="dataConnection">The context about to render SQL.</param>
		/// <param name="probe"><see langword="false"/> for an SQL preview, which must not open a connection: answer
		/// <see cref="IdentifierCharsets.Provisional"/> when nothing is known yet.</param>
		/// <returns><see langword="null"/> (the default) when the provider's identifiers do not depend on a database
		/// charset; <see cref="IdentifierCharsets.Provisional"/> for no answer in this render; else the answer, which the
		/// context keeps for its life.</returns>
		protected internal virtual IdentifierCharsets? ResolveIdentifierCharsets(DataConnection dataConnection, bool probe) => null;

		// The provider's IdentifierEncoding option; UseOptions re-resolves the charsets only when it changes.
		internal virtual Encoding? GetIdentifierEncoding(DataOptions options) => null;

		/// <summary>
		/// Creates the provider's <see cref="IDmlService"/> (command-scenario construction, physical grouping, and
		/// "table not found" detection used by <c>DropTable(throwExceptionIfNotExists: false)</c>). The default
		/// <see cref="BasicDmlService"/> supplies standard single-step scenarios and no table-not-found detection;
		/// providers override to add identity/truncate/batching behavior and/or table-not-found detection.
		/// </summary>
		protected virtual IDmlService CreateDmlService() => new BasicDmlService();

		protected virtual void InitServiceProvider(SimpleServiceProvider serviceProvider)
		{
			serviceProvider.AddService(CreateMemberTranslator());
			serviceProvider.AddService(CreateIdentifierService());
			serviceProvider.AddService(CreateMemberConverter());
			serviceProvider.AddService(CreateDmlService());
		}

		readonly Lock _guard = new();

		IServiceProvider IInfrastructure<IServiceProvider>.Instance
		{
			get
			{
				if (field == null)
				{
					lock (_guard)
					{
						if (field == null)
						{
							var serviceProvider = new SimpleServiceProvider();
							InitServiceProvider(serviceProvider);
							field = serviceProvider;
						}
					}
				}

				return field;
			}
		}

	}
}
