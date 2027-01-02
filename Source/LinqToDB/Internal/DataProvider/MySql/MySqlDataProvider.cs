using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB.Data;
using LinqToDB.DataProvider.MySql;
using LinqToDB.Internal.DataProvider.MySql.Translation;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq.Translation;
using LinqToDB.Mapping;
using LinqToDB.SchemaProvider;

namespace LinqToDB.Internal.DataProvider.MySql
{
#pragma warning disable MA0048 // File name must match type name
	sealed class MySql57DataProviderMySqlData()        : MySqlDataProvider(ProviderName.MySql57MySqlData,        MySqlVersion.MySql57,   MySqlProvider.MySqlData     );
	sealed class MySql57DataProviderMySqlConnector()   : MySqlDataProvider(ProviderName.MySql57MySqlConnector,   MySqlVersion.MySql57,   MySqlProvider.MySqlConnector);
	sealed class MySql80DataProviderMySqlData()        : MySqlDataProvider(ProviderName.MySql80MySqlData,        MySqlVersion.MySql80,   MySqlProvider.MySqlData     );
	sealed class MySql80DataProviderMySqlConnector()   : MySqlDataProvider(ProviderName.MySql80MySqlConnector,   MySqlVersion.MySql80,   MySqlProvider.MySqlConnector);
	sealed class MariaDB10DataProviderMySqlData()      : MySqlDataProvider(ProviderName.MariaDB10MySqlData,      MySqlVersion.MariaDB10, MySqlProvider.MySqlData     );
	sealed class MariaDB10DataProviderMySqlConnector() : MySqlDataProvider(ProviderName.MariaDB10MySqlConnector, MySqlVersion.MariaDB10, MySqlProvider.MySqlConnector);
#pragma warning restore MA0048 // File name must match type name

	public abstract class MySqlDataProvider : DynamicDataProviderBase<MySqlProviderAdapter>
	{
		protected MySqlDataProvider(string name, MySqlVersion version, MySqlProvider provider)
			: base(name, GetMappingSchema(provider, version), MySqlProviderAdapter.GetInstance(provider))
		{
			Provider = provider;
			Version = version;

			SqlProviderFlags.IsSubQueryOrderBySupported = true;
			SqlProviderFlags.IsUnionAllOrderBySupported = true;
			SqlProviderFlags.IsCommonTableExpressionsSupported = version > MySqlVersion.MySql57;
			SqlProviderFlags.IsUpdateFromSupported = false;
			SqlProviderFlags.IsNamingQueryBlockSupported = true;
			SqlProviderFlags.IsDistinctFromSupported = true;
			SqlProviderFlags.SupportsPredicatesComparison = true;
			SqlProviderFlags.IsAllSetOperationsSupported = version > MySqlVersion.MySql57;
			SqlProviderFlags.IsDistinctSetOperationsSupported = version > MySqlVersion.MySql57;
			// MariaDB still lacking it
			// https://jira.mariadb.org/browse/MDEV-6373
			// https://jira.mariadb.org/browse/MDEV-19078
			SqlProviderFlags.IsApplyJoinSupported = version == MySqlVersion.MySql80;
			SqlProviderFlags.IsCrossApplyJoinSupportsCondition = version == MySqlVersion.MySql80;
			SqlProviderFlags.IsOuterApplyJoinSupportsCondition = version == MySqlVersion.MySql80;
			SqlProviderFlags.IsWindowFunctionsSupported = Version >= MySqlVersion.MySql80;

			SqlProviderFlags.IsSubqueryWithParentReferenceInJoinConditionSupported = false;
			SqlProviderFlags.SupportedCorrelatedSubqueriesLevel = version is > MySqlVersion.MySql57 and not MySqlVersion.MariaDB10 ? null : 1;
			SqlProviderFlags.CalculateSupportedCorrelatedLevelWithAggregateQueries = true;
			SqlProviderFlags.RowConstructorSupport = RowFeature.Equality | RowFeature.Comparisons | RowFeature.CompareToSelect | RowFeature.In;

			SqlProviderFlags.IsUpdateTakeSupported = true;
			SqlProviderFlags.IsTakeWithInAllAnySomeSubquerySupported = false;
			SqlProviderFlags.MaxColumnCount = 4096;

			// MySQL runs multiple statements in one command and returns their result sets in order (NextResult),
			// so eager loading combines the main query + child collections into one multi-result-set round-trip.
			// Both connectors accept multi-statement text by default (MySqlConnector always; MySql.Data with its default
			// AllowBatch=true). MySqlConnector also supports DbBatch, so with UseDbBatch on - the default - a combined group
			// runs as a DbBatch there; MySql.Data has no DbBatch and always sends the concatenated text, so a MySql.Data
			// connection string with AllowBatch=false rejects a combined command and needs UseCombinedCommands off.
			SqlProviderFlags.IsMultiStatementBatchSupported = true;
			// That remedy cannot reach a QueryBatch, which combines without the option, so MySql.Data combines only with it.
			SqlProviderFlags.IsMultiStatementBatchConnectionDependent = provider == MySqlProvider.MySqlData;
			SqlProviderFlags.IsMultipleResultSetsSupported  = true;
			// Bounded by max_allowed_packet (server default 16-64 MB, minimum 4 MB); 1 MB stays safe if configured low.
			SqlProviderFlags.MaxCombinedCommandLength       = 1_000_000;

			// MySQL/MariaDB emit InsertOrUpdate as INSERT ... ON DUPLICATE KEY UPDATE, which
			// has no WHERE clause on the UPDATE branch. Route Upsert.Update.When through
			// the alternative UPDATE→INSERT emulation instead.
			SqlProviderFlags.IsInsertOrUpdateWithPredicateSupported  = false;

			// MySQL / MariaDB have no MERGE statement. Upsert configurations that require MERGE
			// lowering (bulk source, non-PK match, Insert.When, SkipInsert/SkipUpdate) surface
			// a descriptive error via Error_Upsert_MergeLowering_NotSupported.
			SqlProviderFlags.IsUpsertWithMergeLoweringSupported      = false;
			// MySQL/MariaDB sort NULL as the smallest value (ascending => NULLS FIRST, descending => NULLS LAST).
			SqlProviderFlags.DefaultNullsOrdering = NullsDefaultOrdering.Smallest;

			_sqlOptimizer = version == MySqlVersion.MariaDB10
				? new MariaDBSqlOptimizer(SqlProviderFlags)
				: new MySqlSqlOptimizer(SqlProviderFlags);

			// configure provider-specific data readers
			if (Adapter.GetMySqlDecimalMethodName != null)
			{
				// SetProviderField is not needed for this type
				SetToTypeField(Adapter.MySqlDecimalType!, Adapter.GetMySqlDecimalMethodName, Adapter.DataReaderType);
			}

			if (Adapter.GetDateTimeOffsetMethodName != null)
			{
				SetProviderField<DateTimeOffset>(Adapter.GetDateTimeOffsetMethodName, Adapter.DataReaderType);
				SetToTypeField(typeof(DateTimeOffset), Adapter.GetDateTimeOffsetMethodName, Adapter.DataReaderType);
			}
			else if (Provider == MySqlProvider.MySqlData)
			{
				SetProviderField<DbDataReader, DateTimeOffset, DateTime>((r, i) => new DateTimeOffset(r.GetDateTime(i), default));
			}

			SetProviderField(Adapter.MySqlDateTimeType, Adapter.GetMySqlDateTimeMethodName, Adapter.DataReaderType);
			SetToTypeField  (Adapter.MySqlDateTimeType, Adapter.GetMySqlDateTimeMethodName, Adapter.DataReaderType);

			if (Adapter.GetTimeSpanMethodName != null) SetProviderField<TimeSpan>(Adapter.GetTimeSpanMethodName, Adapter.DataReaderType);
			if (Adapter.GetSByteMethodName    != null) SetProviderField<sbyte   >(Adapter.GetSByteMethodName   , Adapter.DataReaderType);
			if (Adapter.GetUInt16MethodName   != null) SetProviderField<ushort  >(Adapter.GetUInt16MethodName  , Adapter.DataReaderType);
			if (Adapter.GetUInt32MethodName   != null) SetProviderField<uint    >(Adapter.GetUInt32MethodName  , Adapter.DataReaderType);
			if (Adapter.GetUInt64MethodName   != null) SetProviderField<ulong   >(Adapter.GetUInt64MethodName  , Adapter.DataReaderType);
#if SUPPORTS_DATEONLY
			if (Adapter.GetTimeOnlyMethodName != null) SetProviderField<TimeOnly>(Adapter.GetTimeOnlyMethodName, Adapter.DataReaderType);
			if (Adapter.GetDateOnlyMethodName != null) SetProviderField<DateOnly>(Adapter.GetDateOnlyMethodName, Adapter.DataReaderType);
#endif
		}

		public MySqlVersion  Version  { get; }
		public MySqlProvider Provider { get; }

		protected override IMemberTranslator CreateMemberTranslator()
		{
			return Version switch
			{
				MySqlVersion.MariaDB10 => new MariaDBMemberTranslator(),
				MySqlVersion.MySql80   => new MySql80MemberTranslator(),
				MySqlVersion.MySql57   => new MySql57MemberTranslator(),
				_                      => new MySqlMemberTranslator(),
			};
		}

		protected override IIdentifierService CreateIdentifierService()
		{
			return new MySqlIdentifierService();
		}

		protected override IDmlService CreateDmlService()
		{
			return new MySqlDmlService();
		}

		public override ISchemaProvider GetSchemaProvider()
		{
			return new MySqlSchemaProvider(this);
		}

		public override TableOptions SupportedTableOptions =>
			TableOptions.IsTemporary               |
			TableOptions.IsLocalTemporaryStructure |
			TableOptions.IsLocalTemporaryData      |
			TableOptions.CreateIfNotExists         |
			TableOptions.DropIfExists;

		public override ISqlBuilder CreateSqlBuilder(MappingSchema mappingSchema, DataOptions dataOptions)
		{
			return Version switch
			{
				MySqlVersion.MySql57 => new MySql57SqlBuilder(this, mappingSchema, dataOptions, GetSqlOptimizer(dataOptions), SqlProviderFlags),
				MySqlVersion.MySql80 => new MySql80SqlBuilder(this, mappingSchema, dataOptions, GetSqlOptimizer(dataOptions), SqlProviderFlags),
				_ => new MariaDBSqlBuilder(this, mappingSchema, dataOptions, GetSqlOptimizer(dataOptions), SqlProviderFlags),
			};
		}

		private static MappingSchema GetMappingSchema(MySqlProvider provider, MySqlVersion version)
		{
			return (provider, version) switch
			{
				(MySqlProvider.MySqlData, MySqlVersion.MySql57)        => new MySqlMappingSchema.MySqlData57MappingSchema(),
				(MySqlProvider.MySqlData, MySqlVersion.MySql80)        => new MySqlMappingSchema.MySqlData80MappingSchema(),
				(MySqlProvider.MySqlData, MySqlVersion.MariaDB10)      => new MySqlMappingSchema.MySqlDataMariaDB10MappingSchema(),
				(MySqlProvider.MySqlConnector, MySqlVersion.MySql57)   => new MySqlMappingSchema.MySqlConnector57MappingSchema(),
				(MySqlProvider.MySqlConnector, MySqlVersion.MySql80)   => new MySqlMappingSchema.MySqlConnector80MappingSchema(),
				(MySqlProvider.MySqlConnector, MySqlVersion.MariaDB10) => new MySqlMappingSchema.MySqlConnectorMariaDB10MappingSchema(),
				_                                                      => new MySqlMappingSchema.MySqlConnector57MappingSchema(),
			};
		}

		readonly ISqlOptimizer _sqlOptimizer;

		public override ISqlOptimizer GetSqlOptimizer(DataOptions dataOptions)
		{
			return _sqlOptimizer;
		}

		public override void SetParameter(DataConnection dataConnection, DbParameter parameter, string name, DbDataType dataType, object? value)
		{
			// facepalm, MySql.Data needs byte[] as parameter value
			if (value is float[] vector && Provider is MySqlProvider.MySqlData)
			{
				var bytes = new byte[vector.Length * 4];
				Buffer.BlockCopy(vector, 0, bytes, 0, bytes.Length);
				value = bytes;
			}

			// mysql.data bugs workaround
			if (Adapter.MySqlDecimalType != null && Adapter.MySqlDecimalGetter != null && value?.GetType() == Adapter.MySqlDecimalType)
			{
				value    = Adapter.MySqlDecimalGetter(value);
				// yep, MySql.Data just crash here on large decimals even for string value as it tries to convert it back
				// to decimal for DataType.Decimal just to convert it back to string ¯\_(ツ)_/¯
				// https://github.com/mysql/mysql-connector-net/blob/8.0/MySQL.Data/src/Types/MySqlDecimal.cs#L103
				dataType = dataType.WithDataType(DataType.VarChar);
			}

#if SUPPORTS_DATEONLY
			if (!Adapter.IsDateOnlySupported && value is DateOnly d)
			{
				value = d.ToDateTime(TimeOnly.MinValue);
			}
#endif

			base.SetParameter(dataConnection, parameter, name, dataType, value);
		}

		protected override void SetParameterType(DataConnection dataConnection, DbParameter parameter, DbDataType dataType)
		{
			// VarNumeric - mysql.data trims fractional part
			// Date/DateTime2 - mysql.data trims time part
			switch (dataType.DataType)
			{
				case DataType.VarNumeric: parameter.DbType = DbType.Decimal;  return;
				case DataType.Date:
				case DataType.DateTime2 : parameter.DbType = DbType.DateTime; return;
				case DataType.BitArray  : parameter.DbType = DbType.UInt64;   return;
			}

			object? type = null;
			switch (dataType.DataType)
			{
				case DataType.Vector32:
					type = Provider == MySqlProvider.MySqlConnector
						? MySqlProviderAdapter.MySqlConnector.MySqlDbType.Vector
						: MySqlProviderAdapter.MySqlData.MySqlDbType.Vector;
					break;
			}

			if (type != null)
			{
				var param = TryGetProviderParameter(dataConnection, parameter);
				if (param != null)
				{
					Adapter.SetDbType(param, type);
					return;
				}
			}

			base.SetParameterType(dataConnection, parameter, dataType);
		}

		#region BulkCopy

		public override BulkCopyRowsCopied BulkCopy<T>(DataOptions options, ITable<T> table, IEnumerable<T> source)
		{
			ArgumentNullException.ThrowIfNull(source);

			return new MySqlBulkCopy(this).BulkCopy(
				options.BulkCopyOptions.BulkCopyType == BulkCopyType.Default ?
					options.FindOrDefault(MySqlOptions.Default).BulkCopyType :
					options.BulkCopyOptions.BulkCopyType,
				table,
				options,
				source);
		}

		public override Task<BulkCopyRowsCopied> BulkCopyAsync<T>(DataOptions options, ITable<T> table,
			IEnumerable<T> source, CancellationToken cancellationToken)
		{
			ArgumentNullException.ThrowIfNull(source);

			return new MySqlBulkCopy(this).BulkCopyAsync(
				options.BulkCopyOptions.BulkCopyType == BulkCopyType.Default ?
					options.FindOrDefault(MySqlOptions.Default).BulkCopyType :
					options.BulkCopyOptions.BulkCopyType,
				table,
				options,
				source,
				cancellationToken);
		}

		public override Task<BulkCopyRowsCopied> BulkCopyAsync<T>(DataOptions options, ITable<T> table,
			IAsyncEnumerable<T> source, CancellationToken cancellationToken)
		{
			ArgumentNullException.ThrowIfNull(source);

			return new MySqlBulkCopy(this).BulkCopyAsync(
				options.BulkCopyOptions.BulkCopyType == BulkCopyType.Default ?
					options.FindOrDefault(MySqlOptions.Default).BulkCopyType :
					options.BulkCopyOptions.BulkCopyType,
				table,
				options,
				source,
				cancellationToken);
		}

		#endregion
	}
}
