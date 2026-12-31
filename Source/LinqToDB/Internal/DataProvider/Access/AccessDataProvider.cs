using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB.Data;
using LinqToDB.DataProvider.Access;
using LinqToDB.Internal.DataProvider.Access.Translation;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq.Translation;
using LinqToDB.Mapping;
using LinqToDB.SchemaProvider;

using OdbcType = LinqToDB.Internal.DataProvider.OdbcProviderAdapter.OdbcType;
using OleDbType = LinqToDB.Internal.DataProvider.OleDbProviderAdapter.OleDbType;

namespace LinqToDB.Internal.DataProvider.Access
{
#pragma warning disable MA0048 // File name must match type name
	sealed class AccessJetOleDbDataProvider() : AccessDataProvider(ProviderName.AccessJetOleDb, AccessVersion.Jet, AccessProvider.OleDb);
	sealed class AccessAceOleDbDataProvider() : AccessDataProvider(ProviderName.AccessAceOleDb, AccessVersion.Ace, AccessProvider.OleDb);
	sealed class AccessJetODBCDataProvider()  : AccessDataProvider(ProviderName.AccessJetOdbc , AccessVersion.Jet, AccessProvider.ODBC );
	sealed class AccessAceODBCDataProvider()  : AccessDataProvider(ProviderName.AccessAceOdbc , AccessVersion.Ace, AccessProvider.ODBC );

	// One provider for both file formats: the engine is the same for MDB and ACCDB, and AccessVersion
	// only selects the member translator, whose Jet arm exists because Microsoft's JET driver has no
	// REPLACE — LibRed has it against an MDB file.
	sealed class AccessLibRedDataProvider() : AccessDataProvider(ProviderName.AccessLibRed, AccessVersion.Ace, AccessProvider.LibRed);
#pragma warning restore MA0048 // File name must match type name

	public abstract class AccessDataProvider : DynamicDataProviderBase<AccessProviderAdapter>
	{
		protected AccessDataProvider(string name, AccessVersion version, AccessProvider provider)
			: base(name, MappingSchemaInstance.Get(version, provider), AccessProviderAdapter.GetInstance(provider))
		{
			Version  = version;
			Provider = provider;

            SqlProviderFlags.IsSubQueryOrderBySupported          = false;
            SqlProviderFlags.IsUnionAllOrderBySupported          = true;
            SqlProviderFlags.DefaultNullsOrdering                = NullsDefaultOrdering.Smallest; // Access sorts NULL as the smallest value
			SqlProviderFlags.AcceptsTakeAsParameter              = false;
			SqlProviderFlags.IsSkipSupported                     = false;
			SqlProviderFlags.IsInsertOrUpdateSupported           = false;
			// Access has no MERGE statement — Upsert configurations that require MERGE lowering
			// surface a descriptive error via Error_Upsert_MergeLowering_NotSupported.
			SqlProviderFlags.IsUpsertWithMergeLoweringSupported  = false;
			SqlProviderFlags.IsSubQuerySkipSupported             = false;
			SqlProviderFlags.IsSupportsJoinWithoutCondition      = false;
			SqlProviderFlags.TakeHintsSupported                  = TakeHints.Percent;
			SqlProviderFlags.IsCrossJoinSupported                = false;
			SqlProviderFlags.IsDistinctSetOperationsSupported    = false;
			SqlProviderFlags.IsOrderByAggregateSubquerySupported = false;
			// should be: provider == AccessProvider.ODBC
			// but OleDb provider has some issues with complex queries
			// see TestPositionedParameters test
			// LibRed binds parameters by name, so the same name may be referenced more than once in one statement
			SqlProviderFlags.IsParameterOrderDependent                             = provider != AccessProvider.LibRed;
			SqlProviderFlags.IsUpdateFromSupported                                 = false;
			SqlProviderFlags.IsWindowFunctionsSupported                            = false;
			SqlProviderFlags.SupportedCorrelatedSubqueriesLevel                    = 1;
			SqlProviderFlags.CalculateSupportedCorrelatedLevelWithAggregateQueries = true;
			SqlProviderFlags.DefaultMultiQueryIsolationLevel                       = IsolationLevel.Unspecified;
			SqlProviderFlags.IsOuterJoinSupportsInnerJoin                          = false;
			SqlProviderFlags.IsNestedJoinsSupported                                = false;
			SqlProviderFlags.IsMultiTablesSupportsJoins                            = false;
			// LibRed's engine NULL-extends a derived table's constant column on an unmatched outer-join row
			SqlProviderFlags.IsAccessBuggyLeftJoinConstantNullability              = provider != AccessProvider.LibRed;
			SqlProviderFlags.SupportsPredicatesComparison                          = true;
			SqlProviderFlags.IsSimpleCoalesceSupported                             = false;
			SqlProviderFlags.IsSubqueryExpressionInsidePredicateSupported          = false;
			SqlProviderFlags.IsSubqueryJoinOnOuterReferenceSupported               = false;
			SqlProviderFlags.IsFromRequiredForSubQueryColumn                       = provider != AccessProvider.LibRed;

			// LibRed's engine accepts a superset of Jet SQL
			if (provider == AccessProvider.LibRed)
			{
				SqlProviderFlags.IsWindowFunctionsSupported       = true;
				SqlProviderFlags.IsSkipSupported                  = true;
				SqlProviderFlags.IsSubQuerySkipSupported          = true;
				SqlProviderFlags.AcceptsTakeAsParameter           = true;
				SqlProviderFlags.IsApplyJoinSupported             = true;
				SqlProviderFlags.IsCrossJoinSupported             = true;
				SqlProviderFlags.IsSupportsJoinWithoutCondition   = true;
				SqlProviderFlags.IsDistinctSetOperationsSupported = true;
				SqlProviderFlags.IsDistinctFromSupported          = true;
				SqlProviderFlags.TakeHintsSupported               = TakeHints.Percent | TakeHints.WithTies;
			}

			if (provider == AccessProvider.OleDb)
			{
				SetCharField("DBTYPE_WCHAR", (r, i) => r.GetString(i).TrimEnd(' '));
				SetCharFieldToType<char>("DBTYPE_WCHAR", DataTools.GetCharExpression);
			}
			else if (provider == AccessProvider.LibRed)
			{
				// LibRed names the store type as the engine spells it
				SetCharField("Char", (r, i) => r.GetString(i).TrimEnd(' '));
				SetCharFieldToType<char>("Char", DataTools.GetCharExpression);
			}
			else
			{
				SetCharField("CHAR", (r, i) => r.GetString(i).TrimEnd(' '));
				SetCharFieldToType<char>("CHAR", DataTools.GetCharExpression);

				SetToType<DbDataReader, sbyte,  int>("INTEGER",    (r, i) => unchecked((sbyte)r.GetInt32(i)));
				SetToType<DbDataReader, uint,   int>("INTEGER",    (r, i) => unchecked((uint)r.GetInt32(i)));
				SetToType<DbDataReader, ulong,  int>("INTEGER",    (r, i) => unchecked((ulong)(uint)r.GetInt32(i)));
				SetToType<DbDataReader, ushort, short>("SMALLINT", (r, i) => unchecked((ushort)r.GetInt16(i)));
			}

			SetProviderField<DbDataReader, TimeSpan, DateTime>((r, i) => r.GetDateTime(i) - new DateTime(1899, 12, 30));

			_sqlOptimizer = provider == AccessProvider.LibRed
				? new AccessLibRedSqlOptimizer(SqlProviderFlags)
				: new AccessSqlOptimizer(SqlProviderFlags);
		}

		private  AccessVersion  Version  { get; }
		internal AccessProvider Provider { get; }

		public override TableOptions SupportedTableOptions => TableOptions.None;

		protected override IMemberTranslator CreateMemberTranslator()
		{
			if (Provider == AccessProvider.LibRed)
				return new AccessLibRedMemberTranslator();

			return Version == AccessVersion.Jet
				? new AccessJetMemberTranslator()
				: new AccessMemberTranslator();
		}

		// Both Jet and ACE cap table and field names at 64 characters.
		protected override IIdentifierService CreateIdentifierService()
		{
			return new AccessIdentifierService();
		}

		protected override IDmlService CreateDmlService() => new AccessDmlService();

		public override ISqlBuilder CreateSqlBuilder(MappingSchema mappingSchema, DataOptions dataOptions)
		{
			return Provider switch
			{
				AccessProvider.OleDb  => new AccessOleDbSqlBuilder (this, mappingSchema, dataOptions, GetSqlOptimizer(dataOptions), SqlProviderFlags),
				AccessProvider.LibRed => new AccessLibRedSqlBuilder(this, mappingSchema, dataOptions, GetSqlOptimizer(dataOptions), SqlProviderFlags),
				_                     => new AccessODBCSqlBuilder  (this, mappingSchema, dataOptions, GetSqlOptimizer(dataOptions), SqlProviderFlags),
			};
		}

		readonly ISqlOptimizer _sqlOptimizer;

		public override ISqlOptimizer GetSqlOptimizer(DataOptions dataOptions)
		{
			return _sqlOptimizer;
		}

		public override ISchemaProvider GetSchemaProvider()
		{
			return Provider switch
			{
				AccessProvider.OleDb  => new AccessOleDbSchemaProvider(this),
				AccessProvider.LibRed => new AccessLibRedSchemaProvider(),
				_                     => new AccessODBCSchemaProvider(),
			};
		}

		public override IQueryParametersNormalizer GetQueryParameterNormalizer()
		{
			// ODBC has no parameter names at all; both other flavours emit @name placeholders
			return Provider == AccessProvider.ODBC
				? NoopQueryParametersNormalizer.Instance
				: base.GetQueryParameterNormalizer();
		}

		public override void SetParameter(DataConnection dataConnection, DbParameter parameter, string name, DbDataType dataType, object? value)
		{
#if SUPPORTS_DATEONLY
			if (value is DateOnly d)
				value = d.ToDateTime(TimeOnly.MinValue);
#endif

			if (value is DateTimeOffset dto)
				value = dto.DateTime;

			if (Provider == AccessProvider.ODBC)
			{
				switch (dataType.DataType)
				{
					case DataType.SByte:
						if (value is sbyte sbyteVal)
							value = unchecked((byte)sbyteVal);
						break;
					case DataType.UInt16:
						if (value is ushort ushortVal)
							value = unchecked((short)ushortVal);
						break;
					case DataType.UInt32:
						if (value is uint uintVal)
							value = unchecked((int)uintVal);
						break;
					case DataType.Int64:
						if (value is long longValue)
							value = checked((int)longValue);
						break;
					case DataType.UInt64:
						if (value is ulong ulongValue)
							value = unchecked((int)checked((uint)ulongValue));
						break;
				}
			}
			else if (Provider == AccessProvider.LibRed && value is bool b)
			{
				// LibRed binds a bool to an integer column as -1 (and overflows a Byte); ACE binds 1, and a
				// parameter predicate compares the stored value exactly
				value = dataType.DataType switch
				{
					DataType.Byte  => b ? (byte)1  : (byte)0,
					DataType.Int16 => b ? (short)1 : (short)0,
					DataType.Int32 => b ? 1 : 0,
					_              => value,
				};
			}

			base.SetParameter(dataConnection, parameter, name, dataType, value);
		}

		protected override void SetParameterType(DataConnection dataConnection, DbParameter parameter, DbDataType dataType)
		{
			if (Provider == AccessProvider.OleDb)
			{
				OleDbType? type = null;
				switch (dataType.DataType)
				{
					case DataType.DateTimeOffset:
					case DataType.DateTime      :
					case DataType.DateTime2     : type = OleDbType.Date; break;
					case DataType.Text          : type = OleDbType.LongVarChar; break;
					case DataType.NText         : type = OleDbType.LongVarWChar; break;
				}

				if (type != null)
				{
					var param = TryGetProviderParameter(dataConnection, parameter);
					if (param != null)
					{
						Adapter.SetOleDbDbType!(param, type.Value);
						return;
					}
				}

				switch (dataType.DataType)
				{
					// "Data type mismatch in criteria expression" fix for culture-aware number decimal separator
					// unfortunately, regular fix using ExecuteScope=>InvariantCultureRegion
					// doesn't work for all situations
					case DataType.Decimal   :
					case DataType.VarNumeric: parameter.DbType = DbType.AnsiString; return;
					case DataType.DateTime  :
					case DataType.DateTime2 : parameter.DbType = DbType.DateTime; return;
					case DataType.Text      : parameter.DbType = DbType.AnsiString; return;
					case DataType.NText     : parameter.DbType = DbType.String; return;
				}
			}
			else if (Provider == AccessProvider.ODBC)
			{
				// https://docs.microsoft.com/en-us/sql/odbc/microsoft/microsoft-access-data-types?view=sql-server-ver15
				// https://docs.microsoft.com/en-us/sql/odbc/microsoft/data-type-limitations?view=sql-server-ver15
				OdbcType? type = null;
				switch (dataType.DataType)
				{
					case DataType.Variant: type = OdbcType.Binary; break;
					case DataType.Text   : type = OdbcType.Text;   break;
					case DataType.NText  : type = OdbcType.NText;  break;
				}

				if (type != null)
				{
					var param = TryGetProviderParameter(dataConnection, parameter);
					if (param != null)
					{
						Adapter.SetOdbcDbType!(param, type.Value);
						return;
					}
				}

				switch (dataType.DataType)
				{
					case DataType.DateTime2     :
					case DataType.DateTimeOffset: parameter.DbType = DbType.DateTime; return;
					case DataType.SByte         : parameter.DbType = DbType.Byte; return;
					case DataType.UInt16        : parameter.DbType = DbType.Int16; return;
					case DataType.UInt32        :
					case DataType.UInt64        :
					case DataType.Int64         : parameter.DbType = DbType.Int32; return;
					case DataType.Money         :
					case DataType.SmallMoney    :
					case DataType.VarNumeric    :
					case DataType.Decimal       : parameter.DbType = DbType.AnsiString; return;
					// fallback
					case DataType.Variant       : parameter.DbType = DbType.Binary; return;
				}
			}

			base.SetParameterType(dataConnection, parameter, dataType);
		}

		#region BulkCopy

		public override BulkCopyRowsCopied BulkCopy<T>(DataOptions options, ITable<T> table, IEnumerable<T> source)
		{
			return new AccessBulkCopy().BulkCopy(
				options.BulkCopyOptions.BulkCopyType == BulkCopyType.Default ?
					options.FindOrDefault(AccessOptions.Default).BulkCopyType :
					options.BulkCopyOptions.BulkCopyType,
				table,
				options,
				source);
		}

		public override Task<BulkCopyRowsCopied> BulkCopyAsync<T>(DataOptions options, ITable<T> table,
			IEnumerable<T> source, CancellationToken cancellationToken)
		{
			return new AccessBulkCopy().BulkCopyAsync(
				options.BulkCopyOptions.BulkCopyType == BulkCopyType.Default ?
					options.FindOrDefault(AccessOptions.Default).BulkCopyType :
					options.BulkCopyOptions.BulkCopyType,
				table,
				options,
				source,
				cancellationToken);
		}

		public override Task<BulkCopyRowsCopied> BulkCopyAsync<T>(DataOptions options, ITable<T> table,
			IAsyncEnumerable<T> source, CancellationToken cancellationToken)
		{
			return new AccessBulkCopy().BulkCopyAsync(
				options.BulkCopyOptions.BulkCopyType == BulkCopyType.Default ?
					options.FindOrDefault(AccessOptions.Default).BulkCopyType :
					options.BulkCopyOptions.BulkCopyType,
				table,
				options,
				source,
				cancellationToken);
		}

		#endregion

		static class MappingSchemaInstance
		{
			public static readonly MappingSchema JetOleDbMappingSchema  = new AccessMappingSchema.JetOleDbMappingSchema();
			public static readonly MappingSchema JetOdbcDbMappingSchema = new AccessMappingSchema.JetOdbcDbMappingSchema();
			public static readonly MappingSchema AceOleDbMappingSchema  = new AccessMappingSchema.AceOleDbMappingSchema();
			public static readonly MappingSchema AceOdbcDbMappingSchema = new AccessMappingSchema.AceOdbcDbMappingSchema();

			public static readonly MappingSchema LibRedMappingSchema = new AccessMappingSchema.LibRedMappingSchema();

			public static MappingSchema Get(AccessVersion version, AccessProvider provider)
			{
				return (version, provider) switch
				{
					(AccessVersion.Jet, AccessProvider.OleDb) => JetOleDbMappingSchema,
					(AccessVersion.Ace, AccessProvider.OleDb) => AceOleDbMappingSchema,
					(AccessVersion.Jet, AccessProvider.ODBC)  => JetOdbcDbMappingSchema,
					(AccessVersion.Ace, AccessProvider.ODBC)  => AceOdbcDbMappingSchema,
					(_                , AccessProvider.LibRed) => LibRedMappingSchema,
					_                                         => throw new InvalidOperationException(),
				};
			}
		}
	}
}
