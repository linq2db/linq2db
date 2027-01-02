using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider.SapHana;
using LinqToDB.Internal.DataProvider.SapHana.Translation;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq.Translation;
using LinqToDB.Mapping;
using LinqToDB.SchemaProvider;

namespace LinqToDB.Internal.DataProvider.SapHana
{
#pragma warning disable MA0048 // File name must match type name
	sealed class SapHanaNativeDataProvider : SapHanaDataProvider { public SapHanaNativeDataProvider() : base(ProviderName.SapHanaNative, SapHanaProvider.Unmanaged) { } }
	sealed class SapHanaOdbcDataProvider   : SapHanaDataProvider { public SapHanaOdbcDataProvider  () : base(ProviderName.SapHanaOdbc  , SapHanaProvider.ODBC     ) { } }
#pragma warning restore MA0048 // File name must match type name

	public abstract class SapHanaDataProvider : DynamicDataProviderBase<SapHanaProviderAdapter>
	{
		protected SapHanaDataProvider(string name, SapHanaProvider provider)
			: base(name, MappingSchemaInstance.Get(provider), SapHanaProviderAdapter.GetInstance(provider))
		{
			Provider = provider;

			SqlProviderFlags.IsSubQueryOrderBySupported = false;
			SqlProviderFlags.IsUnionAllOrderBySupported = true;
			SqlProviderFlags.IsParameterOrderDependent  = true;
			//Exception: Sap.Data.Hana.HanaException
			//Message: single-row query returns more than one row
			//when expression returns more than 1 row
			//mark this as supported, it's better to throw exception
			//instead of replace with left join, in which case returns incorrect data
			SqlProviderFlags.IsCorrelatedSubQueryTakeSupported = false;
			SqlProviderFlags.IsUpdateFromSupported             = false;
			SqlProviderFlags.IsApplyJoinSupported              = true;
			SqlProviderFlags.IsCrossApplyJoinSupportsCondition = true;
			SqlProviderFlags.IsOuterApplyJoinSupportsCondition = true;

			// "feature not supported: correlated projection in LATERAL"
			SqlProviderFlags.IsCorrelatedProjectionInApplySupported = false;

			SqlProviderFlags.IsCommonTableExpressionsSupported = true;
			SqlProviderFlags.IsNullsOrderingSupported          = true;
			SqlProviderFlags.DefaultNullsOrdering              = NullsDefaultOrdering.Smallest; // SAP HANA sorts NULL as the smallest value
			SqlProviderFlags.SupportsBooleanType               = false;
			// SAP HANA's per-SELECT column limit (~1000) caps how wide a CteUnion carrier projection can
			// grow before the eager-loading strategy falls back to KeyedQuery. Not validated against a live
			// HANA engine; verify against the documented limit before relying on it.
			SqlProviderFlags.MaxColumnCount                    = 1000;

			// Native single-statement upsert via HANA's UPSERT … WITH PRIMARY KEY. The statement
			// applies one VALUES list to both branches and has no UPDATE-side predicate, so:
			//   * IsInsertOrUpdateWithPredicateSupported  = false → Update.When falls back to the
			//     3-query SELECT→UPDATE→INSERT orchestration.
			//   * IsInsertOrUpdateRequiresAlignedBranches = true → per-branch SET divergence
			//     (Insert(i => …) / Update(v => …) overrides) falls back to UPDATE→INSERT emulation.
			SqlProviderFlags.IsInsertOrUpdateSupported               = true;
			SqlProviderFlags.IsInsertOrUpdateWithPredicateSupported  = false;
			SqlProviderFlags.IsInsertOrUpdateRequiresAlignedBranches = true;

			// HANA's MERGE is restricted — it rejects the two-branch (WHEN NOT MATCHED + WHEN MATCHED)
			// shape linq2db synthesizes for Upsert's bulk / non-PK-match / conditional-insert paths.
			SqlProviderFlags.IsUpsertWithMergeLoweringSupported = false;

			_sqlOptimizer = new SapHanaSqlOptimizer(SqlProviderFlags);

			if (Adapter.GetDateTimeOffsetMethod != null) SetProviderField(typeof(DateTimeOffset)  , typeof(DateTimeOffset), Adapter.GetDateTimeOffsetMethod, dataReaderType: Adapter.DataReaderType);
			if (Adapter.GetHanaDecimalMethod    != null) SetProviderField(Adapter.HanaDecimalType!, typeof(decimal)       , Adapter.GetHanaDecimalMethod   , dataReaderType: Adapter.DataReaderType);
			if (Adapter.GetRealVectorMethod     != null) SetProviderField(typeof(float[])         , typeof(float[])       , Adapter.GetRealVectorMethod    , dataReaderType: Adapter.DataReaderType);
			if (Adapter.GetTimeSpanMethod       != null) SetProviderField(typeof(TimeSpan)        , typeof(TimeSpan)      , Adapter.GetTimeSpanMethod      , dataReaderType: Adapter.DataReaderType);
		}

		internal SapHanaProvider Provider { get; }

		protected override IMemberTranslator CreateMemberTranslator()
		{
			return new SapHanaMemberTranslator();
		}

		// 127 for every kind. A column alias may be up to 255 - IdentifierLimitProbeTests measures that -
		// but a table alias may not: HANA answers a longer one with "identifier is too long ... Maximum
		// length is 127", and a table alias is what aliasing generates most.
		protected override IIdentifierService CreateIdentifierService()
		{
			return new SapHanaIdentifierService();
		}

		protected override IDmlService CreateDmlService()
		{
			return new SapHanaDmlService();
		}

		public override ISchemaProvider GetSchemaProvider()
		{
			return Provider == SapHanaProvider.Unmanaged ? new SapHanaSchemaProvider() : new SapHanaOdbcSchemaProvider();
		}

		public override TableOptions SupportedTableOptions =>
			TableOptions.IsTemporary                |
			TableOptions.IsGlobalTemporaryStructure |
			TableOptions.IsLocalTemporaryStructure  |
			TableOptions.IsLocalTemporaryData;

		public override ISqlBuilder CreateSqlBuilder(MappingSchema mappingSchema, DataOptions dataOptions)
		{
			return Provider switch
			{
			    SapHanaProvider.Unmanaged =>
			        new SapHanaSqlBuilder(this, mappingSchema, dataOptions, GetSqlOptimizer(dataOptions), SqlProviderFlags),
				_ =>
				    new SapHanaOdbcSqlBuilder(this, mappingSchema, dataOptions, GetSqlOptimizer(dataOptions), SqlProviderFlags),
			};
		}

		readonly ISqlOptimizer _sqlOptimizer;

		public override ISqlOptimizer GetSqlOptimizer(DataOptions dataOptions) => _sqlOptimizer;

		public override Type ConvertParameterType(Type type, DbDataType dataType)
		{
			if (type.IsNullableType)
				type = type.ToUnderlying();

#if SUPPORTS_DATEONLY
			if (Provider == SapHanaProvider.Unmanaged && type == typeof(DateOnly))
				type = typeof(DateTime);
#endif

			switch (dataType.DataType)
			{
				case DataType.NChar:
				case DataType.Char:
					if (Provider == SapHanaProvider.Unmanaged)
						type = typeof (string);
					break;
				case DataType.Boolean: if (type == typeof(bool)) return typeof(byte);   break;
				case DataType.Guid   : if (type == typeof(Guid)) return typeof(string); break;
			}

			return base.ConvertParameterType(type, dataType);
		}

		public override void SetParameter(DataConnection dataConnection, DbParameter parameter, string name, DbDataType dataType, object? value)
		{
#if SUPPORTS_DATEONLY
			if (value is DateOnly d)
				value = d.ToDateTime(TimeOnly.MinValue);
#endif

			switch (dataType.DataType)
			{
				case DataType.Boolean:
					dataType = dataType.WithDataType(DataType.Byte);
					if (value is bool b)
						value = b ? (byte)1 : (byte)0;
					break;
				case DataType.Guid:
					if (value != null)
						value = string.Format(CultureInfo.InvariantCulture, "{0}", value);
					dataType = dataType.WithDataType(DataType.Char);
					parameter.Size = 36;
					break;
			}

			base.SetParameter(dataConnection, parameter, name, dataType, value);
		}

		protected override void SetParameterType(DataConnection dataConnection, DbParameter parameter, DbDataType dataType)
		{
			if (parameter is BulkCopyReader.Parameter)
				return;

			if (Provider == SapHanaProvider.Unmanaged)
			{
				SapHanaProviderAdapter.HanaDbType? type = null;
				switch (dataType.DataType)
				{
					case DataType.Text          : type = SapHanaProviderAdapter.HanaDbType.Text;         break;
					case DataType.Image         : type = SapHanaProviderAdapter.HanaDbType.Blob;         break;
					case DataType.Decimal       :
					case DataType.DecFloat      : type = SapHanaProviderAdapter.HanaDbType.Decimal;      break;
					case DataType.SmallDecFloat : type = SapHanaProviderAdapter.HanaDbType.SmallDecimal; break;
					case DataType.Vector32      : type = SapHanaProviderAdapter.HanaDbType.RealVector;   break;
				}

				if (type != null)
				{
					var param = TryGetProviderParameter(dataConnection, parameter);
					if (param != null)
					{
						Adapter.SetDbType!(param, type.Value);
						return;
					}
				}

				switch (dataType.DataType)
				{
					// fallback types
					case DataType.Text : parameter.DbType  = DbType.String; return;
					case DataType.Image: parameter.DbType  = DbType.Binary; return;
					case DataType.NText : parameter.DbType = DbType.Xml;    return;
					case DataType.Binary: parameter.DbType = DbType.Binary; return;
				}
			}
			else
			{
				switch (dataType.DataType)
				{
					case DataType.Boolean  : parameter.DbType = DbType.Byte;     return;
					case DataType.DateTime2: parameter.DbType = DbType.DateTime; return;
				}
			}

			if (dataType.DataType == DataType.UInt32)
			{
				parameter.DbType = DbType.Int64;
				return;
			}

			if (dataType.DataType == DataType.UInt64)
			{
				parameter.DbType = DbType.Decimal;
				return;
			}

			base.SetParameterType(dataConnection, parameter, dataType);
		}

		public override BulkCopyRowsCopied BulkCopy<T>(DataOptions options, ITable<T> table, IEnumerable<T> source)
		{
			return Provider switch
			{
				SapHanaProvider.ODBC => base.BulkCopy(options, table, source),

				_ => new SapHanaBulkCopy(this).BulkCopy(
					options.BulkCopyOptions.BulkCopyType == BulkCopyType.Default ?
						options.FindOrDefault(SapHanaOptions.Default).BulkCopyType :
						options.BulkCopyOptions.BulkCopyType,
					table,
					options,
					source
				),
			};
		}

		public override Task<BulkCopyRowsCopied> BulkCopyAsync<T>(DataOptions options, ITable<T> table, IEnumerable<T> source, CancellationToken cancellationToken)
		{
			return Provider switch
			{
				SapHanaProvider.ODBC => base.BulkCopyAsync(options, table, source, cancellationToken),

				_ => new SapHanaBulkCopy(this).BulkCopyAsync(
					options.BulkCopyOptions.BulkCopyType == BulkCopyType.Default ?
						options.FindOrDefault(SapHanaOptions.Default).BulkCopyType :
						options.BulkCopyOptions.BulkCopyType,
					table,
					options,
					source,
					cancellationToken
				),
			};
		}

		public override Task<BulkCopyRowsCopied> BulkCopyAsync<T>(DataOptions options, ITable<T> table, IAsyncEnumerable<T> source, CancellationToken cancellationToken)
		{
			return Provider switch
			{
				SapHanaProvider.ODBC => base.BulkCopyAsync(options, table, source, cancellationToken),

				_ => new SapHanaBulkCopy(this).BulkCopyAsync(
					options.BulkCopyOptions.BulkCopyType == BulkCopyType.Default ?
						options.FindOrDefault(SapHanaOptions.Default).BulkCopyType :
						options.BulkCopyOptions.BulkCopyType,
					table,
					options,
					source,
					cancellationToken
				),
			};
		}

		public override bool? IsDBNullAllowed(DataOptions options, DbDataReader reader, int idx)
		{
			if (Provider == SapHanaProvider.Unmanaged)
			{
				// provider fails to set AllowDBNull for some results
				return true;
			}

			try
			{
				return base.IsDBNullAllowed(options, reader, idx);
			}
			catch (OverflowException)
			{
				// https://github.com/dotnet/runtime/issues/40654
				return true;
			}
		}

		public override IExecutionScope? ExecuteScope(DataConnection dataConnection) => Provider == SapHanaProvider.ODBC ? new InvariantCultureRegion(null) : null;

		public override DbCommand InitCommand(DataConnection dataConnection, DbCommand command, CommandType commandType, string commandText, DataParameter[]? parameters, bool withParameters)
		{
			if (Provider == SapHanaProvider.ODBC && commandType == CommandType.StoredProcedure)
			{
				commandText = $"{{ CALL {commandText} ({string.JoinStrings(',', (parameters ?? []).Select(x => "?"))}) }}";
				commandType = CommandType.Text;
			}

			return base.InitCommand(dataConnection, command, commandType, commandText, parameters, withParameters);
		}

		public override IQueryParametersNormalizer GetQueryParameterNormalizer() => Provider == SapHanaProvider.ODBC ? NoopQueryParametersNormalizer.Instance : base.GetQueryParameterNormalizer();

		static class MappingSchemaInstance
		{
			static MappingSchema NativeMappingSchema => field ??= new SapHanaMappingSchema.NativeMappingSchema();
			static MappingSchema OdbcMappingSchema   => field ??= new SapHanaMappingSchema.OdbcMappingSchema();

			public static MappingSchema Get(SapHanaProvider provider) => provider == SapHanaProvider.Unmanaged ? NativeMappingSchema : OdbcMappingSchema;
		}
	}
}
