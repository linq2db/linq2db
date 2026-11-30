using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.Interceptors;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Infrastructure;
using LinqToDB.Internal.Interceptors;
using LinqToDB.Internal.Linq;
using LinqToDB.Internal.Remote;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq.Translation;
using LinqToDB.Mapping;
using LinqToDB.Metrics;

namespace LinqToDB.Remote
{
	public class LinqService : ILinqService
	{
		private MappingSchema? _serializationMappingSchema;

		public bool    AllowUpdates    { get; set; }
		public string? RemoteClientTag { get; set; }

		public MappingSchema? MappingSchema
		{
			get;
			set
			{
				field = value;
				_serializationMappingSchema = value != null
					? MappingSchema.CombineSchemas(Internal.Remote.SerializationMappingSchema.Instance, value)
					: Internal.Remote.SerializationMappingSchema.Instance;
			}
		}

		internal MappingSchema SerializationMappingSchema => _serializationMappingSchema ??=
			MappingSchema != null
				? MappingSchema.CombineSchemas(Internal.Remote.SerializationMappingSchema.Instance, MappingSchema)
				: Internal.Remote.SerializationMappingSchema.Instance;

		public static Func<string, Type?> TypeResolver = _ => null;

		public LinqService()
		{
		}

		public LinqService(MappingSchema? mappingSchema)
		{
			MappingSchema = mappingSchema;
		}

		public virtual DataConnection CreateDataContext(string? configuration)
		{
			var dc = new DataConnection(configuration) { Tag = RemoteClientTag };
			if (MappingSchema != null)
				dc.AddMappingSchema(MappingSchema);
			return dc;
		}

		protected virtual void ValidateQuery(LinqServiceQuery query)
		{
			if (!AllowUpdates && query.Statement.QueryType != QueryType.Select)
				throw new LinqToDBException("Insert/Update/Delete requests are not allowed by the service policy.");
		}

		protected virtual void HandleException(Exception exception)
		{
		}

		#region ILinqService Members

		public virtual async Task<LinqServiceInfo> GetInfoAsync(string? configuration, CancellationToken cancellationToken = default)
		{
			using var ctx = CreateDataContext(configuration);

			var serviceProvider = ((IInfrastructure<IServiceProvider>)ctx.DataProvider).Instance;

			// the client previews with what the server would execute with
			string? identifierCharsets;

			try
			{
				await ctx.EnsureIdentifierCharsetsAsync(forPreview: false, cancellationToken).ConfigureAwait(false);

				identifierCharsets = ctx.IdentifierCharsets?.ToWireString();
			}
			catch (Exception exception) when (!IsCancelled(cancellationToken))
			{
				// the database is unreachable: the client previews ASCII aliases and asks again after the failure window,
				// GetInfo does not fail
				HandleException(exception);
				identifierCharsets = IdentifierCharsets.Failed.ToWireString();
			}

			return new LinqServiceInfo()
			{
				IdentifierServiceType    = serviceProvider.GetRequiredService<IIdentifierService>().GetType().AssemblyQualifiedName!,
				IdentifierCharsets       = identifierCharsets,
				MappingSchemaType        = ctx.DataProvider.MappingSchema.GetType().AssemblyQualifiedName!,
				MethodCallTranslatorType = serviceProvider.GetRequiredService<IMemberTranslator>().GetType().AssemblyQualifiedName!,
				MemberConverterType      = serviceProvider.GetRequiredService<IMemberConverter>().GetType().AssemblyQualifiedName!,
				DmlServiceType           = serviceProvider.GetService<IDmlService>()?.GetType().AssemblyQualifiedName,
				SqlBuilderType           = ctx.DataProvider.CreateSqlBuilder(ctx.MappingSchema, ctx.Options).GetType().AssemblyQualifiedName!,
				SqlOptimizerType         = ctx.DataProvider.GetSqlOptimizer(ctx.Options).GetType().AssemblyQualifiedName!,
				SqlProviderFlags         = ctx.DataProvider.SqlProviderFlags,
				SupportedTableOptions    = ctx.DataProvider.SupportedTableOptions,
			};
		}

		public async Task<int> ExecuteNonQueryAsync(
			string?           configuration,
			string            queryData,
			CancellationToken cancellationToken = default)
		{
			try
			{
				var db = CreateDataContext(configuration);
				await using var _1 = db.ConfigureAwait(false);

				var query = LinqServiceSerializer.Deserialize(SerializationMappingSchema, db.MappingSchema, db.Options, queryData);

				ValidateQuery(query);

				await using var _2 = (db.DataProvider.ExecuteScope(db) ?? EmptyIAsyncDisposable.Instance).ConfigureAwait(false);

				if (query.QueryHints?.Count > 0) db.NextQueryHints.AddRange(query.QueryHints);

				return await DataConnection.QueryRunner.ExecuteNonQueryAsync(
					db,
					new QueryContext(query.Statement, query.DataOptions),
					new SqlParameterValues(),
					cancellationToken
				).ConfigureAwait(false);
			}
			catch (Exception exception)
			{
				HandleException(exception);
				throw;
			}
		}

		public async Task<string?> ExecuteScalarAsync(
			string? configuration,
			string queryData,
			CancellationToken cancellationToken = default)
		{
			try
			{
				var db = CreateDataContext(configuration);
				await using var _1 = db.ConfigureAwait(false);

				var query = LinqServiceSerializer.Deserialize(SerializationMappingSchema, db.MappingSchema, db.Options, queryData);

				ValidateQuery(query);

				await using var _2 = (db.DataProvider.ExecuteScope(db) ?? EmptyIAsyncDisposable.Instance).ConfigureAwait(false);

				if (query.QueryHints?.Count > 0) db.NextQueryHints.AddRange(query.QueryHints);

				var scalar = await DataConnection.QueryRunner.ExecuteScalarAsync(
					db,
					new QueryContext(query.Statement, query.DataOptions),
					parameterValues: null,
					cancellationToken
				).ConfigureAwait(false);

				var result = ProcessScalar(scalar);

				return result;
			}
			catch (Exception exception)
			{
				HandleException(exception);
				throw;
			}
		}

		private string? ProcessScalar(object? scalar)
		{
			string? result = null;

			if (!scalar.IsNullValue)
			{
				var lsr = new LinqServiceResult
				{
					QueryID    = Guid.NewGuid(),
					FieldCount = 1,
					RowCount   = 1,
					FieldNames = ["scalar"],
					FieldTypes = [scalar.GetType()],
					Data       =
					[
						[
							SerializationConverter.Serialize(SerializationMappingSchema, scalar),
						],
					],
				};

				result = LinqServiceSerializer.Serialize(SerializationMappingSchema, lsr);
			}

			return result;
		}

		public async Task<string> ExecuteReaderAsync(
			string?           configuration,
			string            queryData,
			CancellationToken cancellationToken = default)
		{
			try
			{
				var db = CreateDataContext(configuration);
				await using var _1 = db.ConfigureAwait(false);

				var query = LinqServiceSerializer.Deserialize(SerializationMappingSchema, db.MappingSchema, db.Options, queryData);

				ValidateQuery(query);

				await using var _2 = (db.DataProvider.ExecuteScope(db) ?? EmptyIAsyncDisposable.Instance).ConfigureAwait(false);

				if (query.QueryHints?.Count > 0) db.NextQueryHints.AddRange(query.QueryHints);

				var rd = await DataConnection.QueryRunner.ExecuteReaderAsync(
					db,
					new QueryContext(query.Statement, query.DataOptions),
					SqlParameterValues.Empty,
					cancellationToken
				).ConfigureAwait(false);

				await using var _3 = rd.ConfigureAwait(false);

				LinqServiceResult ret;

				try
				{
					ret = ProcessDataReaderWrapper(query, db, rd, cancellationToken);
				}
				catch (Exception) when (IsCancelled(cancellationToken))
				{
					// Stop the command before the reader is disposed: some providers otherwise read the
					// remaining rows to the end on dispose, which is exactly the work the caller cancelled.
					CancelCommand(rd);
					throw;
				}

				return LinqServiceSerializer.Serialize(SerializationMappingSchema, ret);
			}
			catch (Exception exception)
			{
				HandleException(exception);

				// A provider may report the command it stopped for the caller's token with an error of its own, from a
				// read or from the disposal of the reader (MySqlConnector kills the query, and the next Read fails with
				// "Query execution was interrupted"): the caller cancelled, so the call ends as cancelled.
				if (exception is not OperationCanceledException && IsCancelled(cancellationToken))
					throw new OperationCanceledException(exception.Message, exception, cancellationToken);

				throw;
			}
		}

		public async Task<int> ExecuteBatchAsync(string? configuration, string queryData, CancellationToken cancellationToken = default)
		{
			try
			{
				var db = CreateDataContext(configuration);
				await using var _1 = db.ConfigureAwait(false);

				var data    = LinqServiceSerializer.DeserializeStringArray(SerializationMappingSchema, db.MappingSchema, db.Options, queryData);
				var queries = data.Select(r => LinqServiceSerializer.Deserialize(SerializationMappingSchema, db.MappingSchema, db.Options, r)).ToArray();

				foreach (var query in queries)
					ValidateQuery(query);

				await using var _2 = (db.DataProvider.ExecuteScope(db) ?? EmptyIAsyncDisposable.Instance).ConfigureAwait(false);

				await db.BeginTransactionAsync(cancellationToken)
					.ConfigureAwait(false);

				foreach (var query in queries)
				{
					if (query.QueryHints?.Count > 0) db.NextQueryHints.AddRange(query.QueryHints);

					await DataConnection.QueryRunner.ExecuteNonQueryAsync(db, new QueryContext(query.Statement, query.DataOptions), null, cancellationToken)
						.ConfigureAwait(false);
				}

				await db.CommitTransactionAsync(cancellationToken)
					.ConfigureAwait(false);

				return queryData.Length;
			}
			catch (Exception exception)
			{
				HandleException(exception);
				throw;
			}
		}

		#endregion

		// Whether a failure came after the caller cancelled the call, which then decides how the failure is reported.
		static bool IsCancelled(CancellationToken cancellationToken)
		{
#pragma warning disable RS0030 // The cancellation has happened already: there is nothing to throw here, only a failure to classify.
			return cancellationToken.IsCancellationRequested;
#pragma warning restore RS0030
		}

		static void CancelCommand(DataReaderWrapper rd)
		{
			try
			{
				rd.Command?.Cancel();
			}
			catch
			{
				// Best effort: the read is already being abandoned with OperationCanceledException, and a
				// provider that cannot cancel a command must not replace that with its own error.
			}
		}

		private LinqServiceResult ProcessDataReaderWrapper(LinqServiceQuery query, DataConnection db, DataReaderWrapper rd, CancellationToken cancellationToken)
		{
			DbDataReader reader;

			if (db is IInterceptable<IUnwrapDataObjectInterceptor> { Interceptor: { } interceptor })
			{
				using (ActivityService.Start(ActivityID.UnwrapDataObjectInterceptorUnwrapDataReader))
					reader = interceptor.UnwrapDataReader(db, rd.DataReader!);
			}
			else
			{
				reader = rd.DataReader!;
			}

			var ret = new LinqServiceResult
			{
				QueryID    = Guid.NewGuid(),
				FieldCount = rd.DataReader!.FieldCount,
				FieldNames = new string[rd.DataReader!.FieldCount],
				FieldTypes = new Type  [rd.DataReader!.FieldCount],
				Data       = new List<string?[]>(),
			};

			var names             = new HashSet<string>(StringComparer.Ordinal);
			var selectExpressions = query.Statement.QueryType switch
			{
				QueryType.Select => query.Statement.SelectQuery!.Select.Columns.Select(c => c.Expression).ToList(),
				QueryType.Insert => ((SqlInsertStatement)query.Statement).Output!.OutputColumns!,
				QueryType.Delete => ((SqlDeleteStatement)query.Statement).Output!.OutputColumns!,
				QueryType.Update => ((SqlUpdateStatement)query.Statement).Output!.OutputColumns!,
				QueryType.Merge  => ((SqlMergeStatement )query.Statement).Output!.OutputColumns!,
				_ => throw new NotSupportedException($"Query type not supported: {query.Statement.QueryType}"),
			};

			for (var i = 0; i < ret.FieldCount; i++)
			{
				var name = rd.DataReader!.GetName(i);
				var idx  = 0;

				if (names.Contains(name))
				{
					while (names.Contains(name = string.Create(CultureInfo.InvariantCulture, $"c{++idx}")))
					{
					}
				}

				names.Add(name);

				ret.FieldNames[i] = name;
				// ugh...
				// still if it fails here due to empty columns - it is a bug in columns generation

				var fieldType      = selectExpressions[i].SystemType!;
				var valueConverter = QueryHelper.GetValueConverter(selectExpressions[i]);
				if (valueConverter != null)
				{
					// value converter applied on client side for both directions
					// here on read we need to prepare expected by converter type
					fieldType = valueConverter.FromProviderExpression.Parameters[0].Type;
				}

				// async compiled query support
				if (fieldType.IsGenericType && fieldType.GetGenericTypeDefinition() == typeof(Task<>))
					fieldType = fieldType.GetGenericArguments()[0];

				if (fieldType.IsEnum || (fieldType.IsNullableType && fieldType.UnwrapNullableType().IsEnum))
				{
					var stringConverter = db.MappingSchema.GetConverter(new DbDataType(typeof(string)), new DbDataType(fieldType), false, ConversionType.Common);
					if (stringConverter != null)
						fieldType = typeof(string);
					else
					{
						var type = Converter.GetDefaultMappingFromEnumType(db.MappingSchema, fieldType);
						if (type != null)
						{
							fieldType = type;
						}
					}
				}

				ret.FieldTypes[i] = fieldType;
			}

			var columnReaders = new ConvertFromDataReaderExpression.ColumnReader[rd.DataReader!.FieldCount];

			for (var i = 0; i < ret.FieldCount; i++)
				columnReaders[i] = new ConvertFromDataReaderExpression.ColumnReader(db.MappingSchema,
					// converter must be null, see notes above
					ret.FieldTypes[i], i, converter: null, true);

			while (rd.DataReader!.Read())
			{
				// The rows are read synchronously, so this is the only point where a cancelled call stops
				// reading a large result.
				cancellationToken.ThrowIfCancellationRequested();

				var data = new string[rd.DataReader!.FieldCount];

				ret.RowCount++;

				for (var i = 0; i < ret.FieldCount; i++)
				{
					if (!reader.IsDBNull(i))
					{
						var value = columnReaders[i].GetValue(db, reader);

						if (value != null)
							data[i] = SerializationConverter.Serialize(SerializationMappingSchema, value);
					}
				}

				ret.Data.Add(data);
			}

			return ret;
		}

		#region private classes

		sealed class QueryContext(SqlStatement statement, DataOptions dataOptions) : IQueryContext
		{
			public SqlStatement    Statement       { get; } = statement;
			public object?         Context         { get; set; }
			public bool            IsContinuousRun { get; set; }
			public SqlParameter[]? Parameters      { get; set; }
			public AliasesContext? Aliases         { get; set; }
			public DataOptions     DataOptions     { get; } = dataOptions;
		}

		#endregion
	}
}
