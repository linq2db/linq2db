using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Linq;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB.DataProvider;
using LinqToDB.Internal;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.Infrastructure;
using LinqToDB.Internal.Linq;
using LinqToDB.Internal.Linq.Builder;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.Metrics;

namespace LinqToDB.Data
{
	public partial class DataConnection
	{
		IQueryRunner IDataContext.GetQueryRunner(
			Query query,
			IDataContext parametersContext,
			int queryNumber,
			IQueryExpressions expressions,
			object?[]? parameters,
			object?[]? preambles)
		{
			CheckAndThrowOnDisposed();

			return new QueryRunner(query, queryNumber, this, parametersContext, expressions, parameters, preambles);
		}

		internal sealed class QueryRunner : QueryRunnerBase
		{
			public QueryRunner(Query query, int queryNumber, DataConnection dataConnection, IDataContext parametersContext, IQueryExpressions expressions, object?[]? parameters, object?[]? preambles)
				: base(query, queryNumber, dataConnection, parametersContext, expressions, parameters, preambles)
			{
				_dataConnection    = dataConnection;
				_executionScope    = _dataConnection.DataProvider.ExecuteScope(_dataConnection);
			}

			readonly IExecutionScope? _executionScope;
			readonly DataConnection   _dataConnection;
			readonly DateTime         _startedOn = DateTime.UtcNow;
			readonly Stopwatch        _stopwatch = Stopwatch.StartNew();

			bool        _isAsync;

			public override Expression? MapperExpression
			{
				get;
				set
				{
					field = value;

					if (value != null && DataContext.Options.LinqOptions.TraceMapperExpression && _dataConnection.TraceSwitchConnection.TraceInfo)
					{
						_dataConnection.OnTraceConnection(new TraceInfo(_dataConnection, TraceInfoStep.MapperCreated, TraceOperation.BuildMapping, _isAsync)
						{
							TraceLevel       = TraceLevel.Info,
							MapperExpression = MapperExpression,
							StartTime        = _startedOn,
							ExecutionTime    = _stopwatch.Elapsed,
						});
					}
				}
			}

			public override IReadOnlyList<QuerySql> GetSqlText()
			{
				SetCommand(true);

				return GetSqlTextImpl();
			}

			private IReadOnlyList<QuerySql> GetSqlTextImpl()
			{
				var queries = new QuerySql[_executionQuery!.PreparedQuery.Prepared.Commands.Length];

				for (var index = 0; index < _executionQuery!.PreparedQuery.Prepared.Commands.Length; index++)
				{
					var queryCommand    = _executionQuery.PreparedQuery.Prepared.Commands[index].Concat!;
					var queryParameters = _executionQuery.CommandsParameters[index];

					var parameters = queryParameters == null || queryParameters.Length == 0
						? Array.Empty<DataParameter>()
						: new DataParameter[queryParameters.Length];

					if (queryParameters != null)
					{
						for (var i = 0; i < queryParameters.Length; i++)
						{
							var p            = queryParameters[i];
							var sqlParameter = queryCommand.SqlParameters[i];

							parameters[i] = new DataParameter(p.ParameterName, p.Value, sqlParameter.Type);
						}
					}

					var sql = queryCommand.Command;

					if (index == 0 && _executionQuery.PreparedQuery.QueryHints != null)
					{
						var sqlBuilder = _dataConnection.DataProvider.CreateSqlBuilder(_dataConnection.MappingSchema, _dataConnection.Options);
						sql = sqlBuilder.ApplyQueryHints(sql, _executionQuery.PreparedQuery.QueryHints);
					}

					queries[index] = new QuerySql(sql, parameters);
				}

				return queries;
			}

			public override void Dispose()
			{
				if (_executionScope != null)
					_executionScope.Dispose();

				if (_dataConnection.TraceSwitchConnection.TraceInfo)
				{
					_dataConnection.OnTraceConnection(new TraceInfo(_dataConnection, TraceInfoStep.Completed, TraceOperation.DisposeQuery, _isAsync)
					{
						TraceLevel       = TraceLevel.Info,
						Command          = _dataConnection.CurrentCommand,
						MapperExpression = MapperExpression,
						StartTime        = _startedOn,
						ExecutionTime    = _stopwatch.Elapsed,
						RecordsAffected  = RowsCount,
					});
				}

				base.Dispose();
			}

			public override async ValueTask DisposeAsync()
			{
				if (_executionScope != null)
					await _executionScope.DisposeAsync().ConfigureAwait(false);

				if (_dataConnection.TraceSwitchConnection.TraceInfo)
				{
					_dataConnection.OnTraceConnection(new TraceInfo(_dataConnection, TraceInfoStep.Completed, TraceOperation.DisposeQuery, _isAsync)
					{
						TraceLevel       = TraceLevel.Info,
						Command          = _dataConnection.CurrentCommand,
						MapperExpression = MapperExpression,
						StartTime        = _startedOn,
						ExecutionTime    = _stopwatch.Elapsed,
						RecordsAffected  = RowsCount,
					});
				}

				await base.DisposeAsync().ConfigureAwait(false);
			}

			// Per-execution wrapper: the render cache (Prepared, a statement-free PreparedQuery) plus this call's query
			// hints. For a non-parameter-dependent query the PreparedQuery is cached on QueryInfo.Prepared and reused
			// across runs; a parameter-dependent one is rebuilt each run. Each PreparedCommand carries its group's concat
			// form (Concat, always present for DML) and, when batch-eligible, the per-statement DbBatch templates (Batch);
			// the interpreter picks per run by CanRunDbBatch.
			private sealed record RenderedQuery(PreparedQuery Prepared, IReadOnlyCollection<string>? QueryHints);

			private sealed record ExecutionPreparedQuery(RenderedQuery PreparedQuery, DbParameter[]?[] CommandsParameters, IReadOnlyParameterValues? ParameterValues);

			ExecutionPreparedQuery? _executionQuery;

			static ExecutionPreparedQuery CreateExecutionQuery(
				DataConnection            dataConnection,
				IQueryContext             context,
				IReadOnlyParameterValues? parameterValues,
				bool                      forGetSqlText)
			{
				var preparedQuery      = GetCommand(dataConnection, context, parameterValues, forGetSqlText);
				var commandsParameters = GetParameters(dataConnection, preparedQuery, parameterValues);
				var executionQuery     = new ExecutionPreparedQuery(preparedQuery, commandsParameters, parameterValues);
				return executionQuery;
			}

			// Finalizes the DML service's synthetic scenario steps (identity SELECT, InsertOrReplace/Upsert emulation).
			// They are built from the already-finalized main statement, so they never went through provider finalization
			// (FinalizeStatement) — most importantly the UPDATE rewrite some providers need (e.g. SqlCe cannot parse a
			// table alias in UPDATE). Steps that reuse the main statement (e.g. truncate reseed) are already finalized and
			// are skipped by reference; the scenario is rebuilt only if a step actually changed.
			static RenderedQuery GetCommand(DataConnection dataConnection, IQueryContext query, IReadOnlyParameterValues? parameterValues, bool forGetSqlText, int startIndent = 0)
			{
				bool aquiredLock = false;
				try
				{
					Monitor.Enter(query, ref aquiredLock);

					var statement = query.Statement;
					var options   = query.DataOptions ?? dataConnection.Options;

					// Query hints apply to one command, so a run that carries them keeps the steps separate, as an eager load
					// does, and renders that plan for this run only.
					var hinted = options.LinqOptions.UseCombinedCommands
						&& (dataConnection.QueryHints.Count > 0 || dataConnection.NextQueryHints.Count > 0);

					if (hinted)
						options = options.WithOptions<LinqOptions>(o => o with { UseCombinedCommands = false });
					else if (query is QueryInfo { Prepared: { } cachedPrepared })
					{
						// A cached command was rendered without values; a run that sends NULL for a parameter of a type that
						// is not nullable renders with its values below instead, and leaves the cache as it is.
						if (!ScenarioCommandRenderer.HasNullForNonNullableType(cachedPrepared.Commands, parameterValues))
							return new RenderedQuery(cachedPrepared, dataConnection.GetNextCommandHints(!forGetSqlText));
					}

					var continuousRun = query.IsContinuousRun;

					if (continuousRun)
					{
						// query will not modify statement, release lock
						Monitor.Exit(query);
						aquiredLock = false;
					}

					var sqlOptimizer = dataConnection.DataProvider.GetSqlOptimizer (options);
					var sqlBuilder   = dataConnection.DataProvider.CreateSqlBuilder(dataConnection.MappingSchema, options);
					var factory      = sqlOptimizer.CreateSqlExpressionFactory(dataConnection.MappingSchema, options);

					var flags           = dataConnection.DataProvider.SqlProviderFlags;
					var serviceProvider = ((IInfrastructure<IServiceProvider>)dataConnection.DataProvider).Instance;

					// custom query handling
					var preprocessContext = new EvaluationContext(parameterValues);
					var newSql            = dataConnection.ProcessQuery(statement, preprocessContext);

					if (!ReferenceEquals(statement, newSql))
					{
						statement                      = newSql;
						statement.IsParameterDependent = true;
					}

					// An emulated InsertOrUpdate runs UPDATE / INSERT / SELECT steps built after the call above. Each used to be a
					// query of its own and went through ProcessQuery, so route them through it too, re-preparing on every run.
					var processSteps = dataConnection.IsProcessQueryOverridden
						&& statement is SqlInsertOrUpdateStatement insertOrUpdate
						&& UpsertBuilder.WillEmulateInsertOrUpdate(insertOrUpdate, flags);

					var processStep = processSteps ? CreateStepProcessor(dataConnection, preprocessContext) : null;

					if (!continuousRun)
					{
						if (!statement.IsParameterDependent)
						{
							if (processSteps || sqlOptimizer.IsParameterDependent(NullabilityContext.NonQuery, dataConnection.MappingSchema, statement, options))
								statement.IsParameterDependent = true;
						}
					}

					// Two independent facts, both required. Nothing is cached yet: this is the query's FIRST preparation, or every
					// earlier run rendered for itself (IsCachePending). !IsParameterDependent: the SQL cannot depend on this run's
					// values, so the structure can be memoized - which is also why those values must be withheld from the contexts
					// below (baking them into the cached structure would make a re-run reuse them).
					var cacheable   = (!continuousRun || query is QueryInfo { IsCachePending: true }) && !statement.IsParameterDependent;
					var prepareOnce = cacheable && !hinted;

					// The memoized structure is rendered without values, so it cannot serve a run that sends NULL for a
					// parameter of a type that is not nullable. Such a run renders with its values and is not cached; a later
					// run may still prepare the structure.
					var nullForNonNullableType = prepareOnce && QueryHelper.HasNullForNonNullableType(statement, parameterValues);

					if (nullForNonNullableType)
						prepareOnce = false;

					// ── Phase S — structural prepare (parameter-independent) ──────────────────────────────────────
					// The whole-query optimize+convert runs before aliasing (a conversion that restructures the AST,
					// e.g. IN->EXISTS, creates nodes the alias context must see; deferring it is the alias-corruption
					// bug). It does NOT apply parameter-value refinements (e.g. narrowing an InsertOrUpdate SET cast, or
					// provider conversions like ClickHouse bitAnd) - those need real values and would bake this run's
					// values into a memoized structure. Parameter-dependent queries instead apply those refinements on the
					// per-run whole-query convert (the else branch below). See ScenarioCommandRenderer.PrepareStructure.
					//
					// Non-parameter-dependent queries prepare the structure ONCE with a null EvaluationContext
					// and render on a SEPARATE null-context (no build-time re-convert); what is then cached is the rendered,
					// statement-free BakedQuery, so neither the structure nor the statement graph outlives this call.
					// Parameter-dependent queries and the other runs that do not build the cache (query hints, NULL for a
					// parameter of a type that is not nullable, a continuous run) prepare with parameter values in Transform
					// (non-mutating) mode on ONE context shared with the render, and are NOT cached - they rebuild per
					// execution. A continuous run still builds the cache when every earlier run rendered for itself
					// (IsCachePending).
					QueryStructure?          structure     = null;
					OptimizationContext?     renderContext = null;
					CommandWithParameters[]? commands      = null;

					using var sb = Pools.StringBuilder.Allocate();

					if (prepareOnce)
					{
						// Phase-S structural context: null EvaluationContext (parameter-independent). Discarded after Phase S:
						// the structure feeds the render below and never outlives this call — what gets cached is the
						// statement-free BakedQuery assembled at the end.
						// Transform (non-mutating) mode: the conversion without values takes every query parameter of a type
						// that is not nullable as never NULL and can expand a comparison on that assumption (`<> @p OR x IS
						// NULL`). A later run that sends NULL for such a parameter renders from the statement with its values,
						// so the statement must stay as built; converted in place, it would keep the expansion.
						var structureContext = new OptimizationContext(
							new EvaluationContext(null),
							options,
							flags,
							dataConnection.MappingSchema,
							sqlOptimizer.CreateOptimizerVisitor(false),
							sqlOptimizer.CreateConvertVisitor(false),
							factory,
							flags.IsParameterOrderDependent,
							parametersNormalizerFactory : dataConnection.DataProvider.GetQueryParameterNormalizer);

						var structureWithoutValues = ScenarioCommandRenderer.PrepareStructure(dataConnection, options, statement, structureContext, processStep);

						// The conversion wrote a value of the query's arguments into the SQL text, where the provider does not
						// accept a parameter: prepared without values, that literal has nothing to write.
						var needsValues = ScenarioCommandRenderer.HasInlinedQueryArgument(structureWithoutValues);

						if (!needsValues)
						{
							// Phase-R render context: null EvaluationContext, no build-time re-convert (structure is already
							// fully converted). Its own parameter normalizer collects this command's parameters during BuildSql.
							var contextWithoutValues  = ScenarioCommandRenderer.CreateRenderContext(dataConnection, sqlOptimizer, factory, parameterValues, withholdParameterValues : true);
							var commandsWithoutValues = ScenarioCommandRenderer.RenderScenarioGroups(structureWithoutValues.Scenario, structureWithoutValues.Plan, structureWithoutValues.MainStatement, structureWithoutValues.Aliases, sqlBuilder, contextWithoutValues, serviceProvider, sb.Value, startIndent);

							// The builder needed a value it did not have, for example to size a cast from the value
							// (Firebird text, the facets of a decimal on SQL Server). Only a statement that is cached because
							// of its constant TAKE or SKIP renders with the values then; one cached for another reason keeps
							// the command rendered without them.
							needsValues = contextWithoutValues.NeededWithheldValue
								&& BasicSqlOptimizer.IsCachedForConstantTakeSkip(statement, flags);

							if (!needsValues)
							{
								structure     = structureWithoutValues;
								renderContext = contextWithoutValues;
								commands      = commandsWithoutValues;
							}
						}

						if (needsValues)
						{
							// The statement depends on the values after all: this run prepares and renders with its values
							// below, and no run caches the command.
							prepareOnce = false;
							cacheable   = false;

							lock (query)
								statement.IsParameterDependent = true;
						}
					}

					if (structure == null || renderContext == null || commands == null)
					{
						// POC (decouple builder from optimizer, milestone 1): ONE context drives the whole-query
						// optimize+convert (PrepareStructure → OptimizeAndConvertAll) AND the render.
						// The whole-query convert applies this run's parameter-value refinements (IN-list expansion,
						// null-fold, TAKE/SKIP) up front, so the builder is a pure renderer with no convert of its own.
						// The render context still keeps the parameter values so render-time evaluation works (IN-list /
						// VALUES BuildRows). Transform (non-mutating) visitors keep the shared statement untouched; the
						// per-run structure is not cached (no baking-into-cache risk).
						var singleContext = new OptimizationContext(
							new EvaluationContext(parameterValues),
							options,
							flags,
							dataConnection.MappingSchema,
							sqlOptimizer.CreateOptimizerVisitor(false),
							sqlOptimizer.CreateConvertVisitor(false),
							factory,
							flags.IsParameterOrderDependent,
							parametersNormalizerFactory : dataConnection.DataProvider.GetQueryParameterNormalizer);

						structure     = ScenarioCommandRenderer.PrepareStructure(dataConnection, options, statement, singleContext, processStep);
						renderContext = singleContext;

						// Render each group as one concat command (shared with the remote GetSqlText path).
						commands = ScenarioCommandRenderer.RenderScenarioGroups(structure.Scenario, structure.Plan, structure.MainStatement, structure.Aliases, sqlBuilder, renderContext, serviceProvider, sb.Value, startIndent);
					}

					CommandWithParameters[]?[]? batchCommands = null;

#if SUPPORTS_DBBATCH
					// Pre-render the per-group DbBatch templates so batch execution binds DbParameters per run instead of
					// re-rendering the SQL each time - only when the connection can actually batch (UseDbBatch on, no command
					// interceptor), else the concat command (Concat) is used. Rendered for BOTH non-parameter-dependent (cached)
					// and parameter-dependent (rebuilt per run) queries so the resulting BakedQuery has every slot materialized
					// and never needs the statement at execution.
					// Skipped outright when the master switch is off: the plan is then all-singleton, so every group would be
					// rejected by the <= 1 step test inside and we would allocate an array of nulls per prepare for nothing.
					if (options.LinqOptions.UseCombinedCommands && options.LinqOptions.UseDbBatch && dataConnection.CanRunDbBatch)
					{
						batchCommands = RenderBatchTemplates(dataConnection, structure.Scenario, structure.Plan, parameterValues, out var batchRenderedWithValues);

						// A DbBatch statement that needed this run's values was rendered with them; such a command is not cached.
						if (prepareOnce && batchRenderedWithValues)
						{
							prepareOnce = false;
							cacheable   = false;

							lock (query)
								statement.IsParameterDependent = true;
						}
					}
#endif

					// Assemble the per-command render list: one PreparedCommand per group, carrying its concat form and, when
					// batch-eligible, the per-statement DbBatch templates.
					var preparedCommands = new PreparedCommand[structure.Plan.Groups.Count];

					for (var g = 0; g < structure.Plan.Groups.Count; g++)
						preparedCommands[g] = new PreparedCommand(structure.Plan.Groups[g].StepIndexes, commands[g], batchCommands?[g]);

					// Project the statement-free ExecutionStep facts and assemble the BakedQuery: every command slot is
					// materialized, so the scenario statement graph is now unreachable from the cache and collectible (the
					// memory win). WasBatch is eager-only; the DML BakedQuery fills both command forms.
					var prepared = new BakedQuery(
						ScenarioCommandRenderer.ProjectExecutionSteps(structure.Scenario),
						structure.Scenario.OutcomeSteps,
						preparedCommands,
						WasBatch: false);

					// Cache the statement-free BakedQuery for a non-parameter-dependent query; a parameter-dependent one is
					// rebuilt each run (its render is parameter-value specific), so it is not cached and is collected after use.
					// Because the cached artifact carries no statement, the SqlStatement / Aliases graph held by the local
					// structure becomes collectible when this call returns - the intended memory win.
					// A run that could have cached but rendered for itself (query hints, NULL for a parameter of a type that is
					// not nullable) leaves the cache to a later run. It still makes the query a continuous run: the statement is
					// prepared, so later runs render without the lock, and only a run that builds the cache or first marks it as
					// pending takes it again.
					if (query is QueryInfo queryInfo && cacheable && (prepareOnce || !queryInfo.IsCachePending))
					{
						lock (query)
						{
							if (prepareOnce)
								queryInfo.Prepared = prepared;

							queryInfo.IsCachePending = queryInfo.Prepared == null;
						}
					}

					query.IsContinuousRun = true;

					return new RenderedQuery(prepared, dataConnection.GetNextCommandHints(!forGetSqlText));
				}
				finally
				{
					if (aquiredLock)
						Monitor.Exit(query);
				}
			}

			static Func<SqlStatement, SqlStatement> CreateStepProcessor(DataConnection dataConnection, EvaluationContext context)
			{
				return step => dataConnection.ProcessQuery(step, context);
			}

			// Adds an output parameter to the current command for a step that produces its value via an OUT parameter
			// (Oracle/Firebird identity). The step's context result becomes the parameter's value after execution.
			static DbParameter AddOutputParameter(DataConnection dataConnection, ExecutionStep step)
			{
				var p = dataConnection.CurrentCommand!.CreateParameter();

				p.ParameterName = step.OutParameterName!;
				p.Direction     = ParameterDirection.Output;
				p.DbType        = step.OutParameterDbType;

				dataConnection.CurrentCommand!.Parameters.Add(p);

				return p;
			}

			static DbParameter[]?[] GetParameters(DataConnection dataConnection, RenderedQuery pq, IReadOnlyParameterValues? parameterValues)
			{
				DbParameter[]?[] result = new DbParameter[pq.Prepared.Commands.Length][];

				for (var index = 0; index < pq.Prepared.Commands.Length; index++)
					result[index] = ScenarioCommandRenderer.MaterializeDbParameters(dataConnection, pq.Prepared.Commands[index].Concat!.SqlParameters, parameterValues);

				return result;
			}

			internal static DbParameter CreateParameter(DataConnection dataConnection, DbCommand command, SqlParameter parameter, SqlParameterValue parmValue)
			{
				var paramValue = parameter.CorrectParameterValue(parmValue.ProviderValue);

				// Some providers (managed Sybase, YDB's '$' prefix) rewrite the name of the DbParameter we hand them.
				// That name must NOT be written back onto `parameter`: this is the very instance whose Name was
				// rendered into this command's SQL, and for a non-parameter-dependent query it belongs to the CACHED
				// statement - shared by every later execution and by concurrent threads, so the write is a data race.
				// It also buys nothing: nothing here rebinds a parameter by name (GetSqlTextImpl and PrintParameterName
				// both read DbParameter.ParameterName directly), and the rewritten name is stripped back out by the
				// parameters normalizer on the next render anyway.
				return dataConnection.DataProvider.CreateParameter(
					dataConnection,
					command,
					new DataProviderParameterContext(parameter.Name!, parmValue.DbDataType, paramValue, isDbDataTypeExplicit: parmValue.IsDbDataTypeExplicit));
			}

			protected override void SetQuery(IReadOnlyParameterValues parameterValues, bool forGetSqlText)
			{
				_executionQuery = CreateExecutionQuery(_dataConnection, Query.QueryInfo, parameterValues, forGetSqlText);
			}

			// Renders the given (already build-optimized) statements into ONE OR MORE combined multi-statement commands,
			// starting a new command whenever the accumulated SQL would exceed the provider's command-length cap — so a large
			// eager-load group splits across several round-trips instead of one oversized command. Within each command the
			// statements render through a SINGLE shared OptimizationContext (dialect-converted during BuildSql, which
			// never mutates the shared cached statement) whose parameter normalizer uniquifies/dedups names ACROSS that
			// command; each command therefore carries its OWN parameter scope. Returns, per command: the SQL, its unbound
			// SqlParameter list, and how many of the input statements it covers (contiguous, in order) — cacheable for a
			// non-parameter-dependent scenario; DbParameter binding then repeats per execution.
			internal static IReadOnlyList<(string Sql, IReadOnlyList<SqlParameter> SqlParameters, int StatementCount)> RenderCombinedBatchTemplates(
				DataConnection dataConnection, IReadOnlyList<SqlStatement> statements, IReadOnlyParameterValues? parameterValues)
			{
				var options      = dataConnection.Options;
				var sqlOptimizer = dataConnection.DataProvider.GetSqlOptimizer (options);
				var sqlBuilder   = dataConnection.DataProvider.CreateSqlBuilder(dataConnection.MappingSchema, options);
				var factory      = sqlOptimizer.CreateSqlExpressionFactory(dataConnection.MappingSchema, options);

				var serviceProvider = ((IInfrastructure<IServiceProvider>)dataConnection.DataProvider).Instance;

				// Upper bound on ONE combined command's rendered SQL length — provider-dependent (packet / batch / command
				// limit; see SqlProviderFlags.MaxCombinedCommandLength). Soft cap: a command may overshoot by the last
				// statement appended, and a single statement is never split; a group past it splits across round-trips
				// (statement COUNT is separately bounded by PlanScenario's MaxStatementsPerCombinedGroup).
				var maxCommandLength = dataConnection.DataProvider.SqlProviderFlags.MaxCombinedCommandLength;
				var maxParameters    = dataConnection.DataProvider.SqlProviderFlags.MaxCombinedCommandParameters;

				var result = new List<(string, IReadOnlyList<SqlParameter>, int)>();

				// Withhold this run's values only when EVERY statement in the group is value-independent: a combined command
				// shares ONE parameter scope/context, so a single value-dependent statement means the whole scope must keep
				// the values. Run the parameter-dependence WALK, not just the flag (only GetCommand sets the flag, and only
				// for the main query): a child carrying a Rows==null VALUES table is parameter-dependent and must render with
				// its values.
				var valueIndependent = statements.All(s => !s.IsParameterDependent
					&& !sqlOptimizer.IsParameterDependent(NullabilityContext.NonQuery, dataConnection.MappingSchema, s, options)
					&& !QueryHelper.HasNullForNonNullableType(s, parameterValues));

				// The statements share the decision to withhold the values, so a constant TAKE or SKIP in any of them is what
				// lets the group be cached, also when another statement is the one that reads a value.
				var cachedForConstantTakeSkip = valueIndependent
					&& statements.Any(s => BasicSqlOptimizer.IsCachedForConstantTakeSkip(s, dataConnection.DataProvider.SqlProviderFlags));

				using var sb = Pools.StringBuilder.Allocate();

				var i           = 0;
				var renderAgain = false;

				while (i < statements.Count)
				{
					// Each command has its OWN parameter scope (fresh normalizer), so names are uniquified per command.
					var optimizationContext = ScenarioCommandRenderer.CreateRenderContext(dataConnection, sqlOptimizer, factory, parameterValues, withholdParameterValues : valueIndependent);

					optimizationContext.ShareParametersByAccessor = true;

					sb.Value.Length = 0;

					var count = 0;

					// Always at least one statement per command; then keep appending until the SQL reaches the length cap.
					while (i < statements.Count && (count == 0 || sb.Value.Length < maxCommandLength))
					{
						var statement = statements[i];

						// Always convert upfront (parameter-dependent statements too) so the builder never re-converts per element.
						var converted = optimizationContext.OptimizeAndConvertAll(statement, NullabilityContext.GetContext(statement.SelectQuery));

						if (valueIndependent && QueryHelper.HasInlinedQueryArgument(converted))
						{
							// The conversion wrote a value of the query's arguments into the SQL text, which needs the values.
							// The statements share the values of their command, so render them all again with the values, and
							// mark the statement so that the caller does not reuse this render.
							statement.IsParameterDependent = true;

							valueIndependent = false;
							renderAgain      = true;
							break;
						}

						statement = converted;

						// Unlike the length cap, the parameter limit is hard: the provider rejects a command past it, so the
						// statement that would cross it starts the next command instead.
						if (count > 0
							&& maxParameters != int.MaxValue
							&& optimizationContext.GetParameters().Count + CountQueryParameters(statement) > maxParameters)
						{
							break;
						}

						var aliases = ScenarioCommandRenderer.PrepareStepAliases(serviceProvider, statement);

						ScenarioCommandRenderer.AppendConcatenatedStatement(sb.Value, sqlBuilder, optimizationContext, statement, aliases, count == 0, 0);

						// The builder needed a value it did not have, for example to size a cast from the value: render the
						// statements again with the values, as for an inlined value above, when the group is cached because
						// of a constant TAKE or SKIP.
						if (valueIndependent
							&& optimizationContext.NeededWithheldValue
							&& cachedForConstantTakeSkip)
						{
							statements[i].IsParameterDependent = true;

							valueIndependent = false;
							renderAgain      = true;
							break;
						}

						count++;
						i++;
					}

					if (renderAgain)
					{
						renderAgain = false;
						i           = 0;

						result.Clear();

						continue;
					}

					result.Add((sb.Value.ToString(), optimizationContext.GetParameters(), count));
				}

				return result;
			}

			// An upper bound: the render may still merge equal parameters.
			static int CountQueryParameters(SqlStatement statement)
			{
				var parameters = new HashSet<SqlParameter>();

				statement.VisitAll(parameters, static (set, element) =>
				{
					if (element is SqlParameter { IsQueryParameter: true } parameter)
						set.Add(parameter);
				});

				return parameters.Count;
			}

			// The single execution seam for one combined-eager command. A single (pre-merged / concatenated) statement runs
			// as one DbCommand; a multi-statement command runs as a DbBatch (each statement its own parameter scope),
			// attached to the reader wrapper so the batch is released when the reader is disposed. Returns the reader
			// positioned at the first result set: the caller harvests each buffered result set, then for the command holding
			// the main query streams the main's result set — and owns the returned reader for the stream's lifetime, or hands
			// it, with the result sets after the main (an explicit batch's streams), to the batch's stream cursor.
			internal static DataReaderWrapper ExecuteCombined(DataConnection dataConnection, CombinedCommand command, CommandBehavior commandBehavior)
			{
				var statements = command.Statements;

				if (statements.Count == 1)
				{
					var statement = statements[0];

					InitCommand(dataConnection, statement.Sql, statement.Parameters, command.QueryHints);

					return dataConnection.ExecuteDataReader(commandBehavior);
				}

#if SUPPORTS_DBBATCH
				// CanRunDbBatch, not CanUseDbBatch: a remote DML query was rendered as a batch under the client's UseDbBatch,
				// which the server connection's own option must not override.
				if (dataConnection.CanRunDbBatch)
				{
					var batch = dataConnection.CreateBatch(statements);

					try
					{
						var reader = dataConnection.ExecuteBatchDataReader(batch, commandBehavior);

						reader.AdditionalDisposable = batch;

						return reader;
					}
					catch
					{
						// ExecuteBatchDataReader threw before ownership passed to the reader wrapper: release the batch here.
						batch.Dispose();
						throw;
					}
				}
#endif

				// A multi-statement command carries isolated (non-uniquified) parameter scopes, so it can only run as a
				// DbBatch; the eager builder renders a semicolon-concatenated single statement when DbBatch is unavailable,
				// so this path is unreachable.
				throw new InvalidOperationException("A multi-statement combined command requires DbBatch support.");
			}

			// In case of change the logic of this method, DO NOT FORGET to change the sibling method.
			internal static async Task<DataReaderWrapper> ExecuteCombinedAsync(DataConnection dataConnection, CombinedCommand command, CommandBehavior commandBehavior, CancellationToken cancellationToken)
			{
				var statements = command.Statements;

				if (statements.Count == 1)
				{
					var statement = statements[0];

					InitCommand(dataConnection, statement.Sql, statement.Parameters, command.QueryHints);

					// On net462 / netstandard2.0 the DbBatch branch below is compiled out, leaving this the only await, so
					// MA0215 asks for the task to be returned directly - which the method cannot do, since that branch awaits
					// twice where it is compiled in.
#pragma warning disable MA0215
					return await dataConnection.ExecuteDataReaderAsync(commandBehavior, cancellationToken).ConfigureAwait(false);
#pragma warning restore MA0215
				}

#if SUPPORTS_DBBATCH
				if (dataConnection.CanRunDbBatch)
				{
					var batch = dataConnection.CreateBatch(statements);

					try
					{
						var reader = await dataConnection.ExecuteBatchDataReaderAsync(batch, commandBehavior, cancellationToken).ConfigureAwait(false);

						reader.AdditionalDisposable = batch;

						return reader;
					}
					catch
					{
						// ExecuteBatchDataReaderAsync threw before ownership passed to the reader wrapper: release the batch here.
						await batch.DisposeAsync().ConfigureAwait(false);
						throw;
					}
				}
#endif

				throw new InvalidOperationException("A multi-statement combined command requires DbBatch support.");
			}

			#region Scenario interpreter

			// One unified value returned by the sequential scenario interpreter; the public execute methods project the
			// field they need (rows-affected for ExecuteNonQuery, scalar for ExecuteScalar).
			readonly record struct ScenarioOutcome(int RowsAffected, object? Scalar);

			static object? ResolveOutcome(IReadOnlyList<int> outcomeSteps, SqlCommandExecutionContext context)
			{
				object? outcome = null;

				foreach (var index in outcomeSteps)
				{
					if (context.WasExecuted(index))
						outcome = context.GetResult(index);
				}

				return outcome;
			}

			// Executes one step as its own command. stepIndex indexes the logical step (context / gate / result);
			// commandIndex indexes the pre-rendered physical command (Commands[commandIndex]) — the two differ once steps
			// are grouped (for the legacy bridge they are equal).
			static void ExecuteSingleStep(DataConnection dataConnection, ExecutionPreparedQuery executionQuery, IReadOnlyList<ExecutionStep> steps, int stepIndex, int commandIndex, SqlCommandExecutionContext context)
			{
				var step = steps[stepIndex];

				if (step.RunIf is { } gate && !gate.Evaluate(context))
					return;

				InitCommand(dataConnection, executionQuery, commandIndex);

				switch (step.Kind)
				{
					case SqlStepKind.NonQuery:
					{
						var outParam = step.OutParameterName is null ? null : AddOutputParameter(dataConnection, step);
						var n        = dataConnection.ExecuteNonQuery();
						context.SetResult      (stepIndex, outParam != null ? outParam.Value : n);
						context.SetRowsAffected(stepIndex, n);
						break;
					}
					case SqlStepKind.Scalar:
						context.SetResult(stepIndex, dataConnection.ExecuteScalar());
						break;
					// Reader / SelfExecuting are eager-loading kinds the eager executor dispatches itself (a self-executing
					// harvester through its own runSingleton, a Reader step only as part of a combined command). Reaching
					// them here means a scenario was built with a kind this interpreter cannot run - fail loudly rather than
					// initialize a command and silently execute nothing.
					default:
						throw new InvalidOperationException($"Step kind '{step.Kind}' cannot be executed as a single DML command.");
				}
			}

			// Shared combined-command harvest walk (sync): over one open reader, invokes the per-step harvest callback for the
			// FIRST harvestCount entries of stepIndexes in order, then advances to the next result set for every
			// result-producing step (a pure non-query step yields no result set, so no advance). A caller that streams a step
			// itself (the eager main) passes that step's position in the group as the count instead of slicing the list.
			// DML harvests scalar / rows-affected into the execution context; eager loading plugs its own materializer in.
			//
			// "A pure non-query step yields no result set" is a DRIVER behaviour, not a SQL one, and no capability flag says
			// it: SqlClient reports a batched INSERT as a DONE token, which is what makes the identity group INSERT; SELECT
			// <id> harvest correctly, while Npgsql surfaces one result per statement in a multi-statement command and would
			// need an extra advance. The premise holds for everything reachable today - PostgreSQL registers no IDmlService
			// override, so an identity insert renders RETURNING and becomes a single DefaultScenario step, and the eager path
			// is all Reader steps, so no NonQuery-then-Scalar group forms on a per-statement-result-set provider. It becomes
			// live the moment such a provider gains a multi-step DML scenario, and the failure would be quiet: the Scalar step
			// would read the INSERT's empty result set and its value would come back null. The shortfall check below does not
			// catch it - that fires on too FEW result sets, this trap is one too many.
			//
			// Left as a premise rather than a check on purpose. A SqlProviderFlags capability is the honest fix but adds
			// public, wire-serialized surface for a path nothing reaches and no provider can be validated against yet;
			// advancing unconditionally instead would break SqlClient, where it would skip the very result set the next step
			// reads; and throwing when a Scalar step finds no row would break the InsertOrUpdate emulation, whose EXISTS
			// probe is a Scalar step for which an empty result set is the legitimate "no row" answer. Whoever adds that first
			// multi-step scenario has to decide here.
			internal static void WalkCombinedResultSets(DbDataReader dr, IReadOnlyList<int> stepIndexes, int harvestCount, IReadOnlyList<ExecutionStep> steps, Action<int, DbDataReader> harvest)
			{
				for (var k = 0; k < harvestCount; k++)
				{
					var i = stepIndexes[k];

					harvest(i, dr);

					if (steps[i].Kind != SqlStepKind.NonQuery)
					{
						var advanced = dr.NextResult();

						// The last harvested step legitimately has nothing to advance to when the group carries no
						// terminal, so only a shortfall with steps still pending is a real misalignment.
						if (!advanced && k + 1 < harvestCount)
							throw new InvalidOperationException(ErrorHelper.Error_CombinedCommand_FewerResultSets);
					}
				}
			}

			// Executes a combined group as ONE pre-rendered command (Commands[commandIndex]) and harvests its result sets in
			// step order: a Scalar step reads the first cell of the current result set; a pure non-query step yields no
			// result set (RecordsAffected only).
#if SUPPORTS_DBBATCH
			// The static part of batch-eligibility (independent of the connection / hints): a group can run as a DbBatch (isolated
			// per-statement scopes) only when no step needs cross-statement binding the batch can't do - a step producing its
			// value through an OUT parameter (Oracle/Firebird identity) must stay in the single concatenated command.
			static bool IsGroupStructurallyBatchEligible(IReadOnlyList<SqlCommandStep> steps, SqlCommandGroup group)
			{
				foreach (var i in group.StepIndexes)
				{
					if (steps[i].OutParameterName != null)
						return false;
				}

				return true;
			}

			// Renders the per-group DbBatch templates (each statement's isolated-scope SQL + unbound SqlParameter list) for the
			// batch-eligible multi-statement groups of a plan, so a cacheable scenario renders them once; a null slot marks a group
			// that always runs concat (a single step, or a step needing OUT-param / forwarded-binding). Execution binds DbParameters.
			static CommandWithParameters[]?[] RenderBatchTemplates(DataConnection dataConnection, SqlCommandScenario scenario, SqlCommandGroupPlan plan, IReadOnlyParameterValues? parameterValues, out bool anyRenderedWithValues)
			{
				var steps  = scenario.Steps;
				var result = new CommandWithParameters[plan.Groups.Count][];

				anyRenderedWithValues = false;

				for (var g = 0; g < plan.Groups.Count; g++)
				{
					var group = plan.Groups[g];

					if (group.StepIndexes.Count <= 1 || !IsGroupStructurallyBatchEligible(steps, group))
						continue;

					var groupStatements = new SqlStatement[group.StepIndexes.Count];

					for (var k = 0; k < group.StepIndexes.Count; k++)
						groupStatements[k] = steps[group.StepIndexes[k]].Statement!;

					// Pass the run's parameter values so a parameter-dependent group renders correctly (a non-parameter-dependent
					// group converts with a null context and ignores them). Names stay unbound SqlParameters, bound per execution.
					var renderedWithValues = new bool[groupStatements.Length];

					result[g] = ScenarioCommandRenderer.RenderStatementTemplates(dataConnection, groupStatements, parameterValues, renderedWithValues);

					anyRenderedWithValues |= Array.IndexOf(renderedWithValues, true) >= 0;
				}

				return result;
			}

#endif

			// Builds the physical command for a combined group: a DbBatch of isolated per-statement scopes when eligible,
			// otherwise the single pre-rendered semicolon-concatenated command (Concat) as one DbCommand. Both flow through
			// the same ExecuteCombined seam. A BakedQuery pre-renders every slot (Concat always; Batch for batch-eligible
			// groups when the build-time connection could batch), so this never re-renders and needs no statement.
			static CombinedCommand BuildCombinedGroupCommand(DataConnection dataConnection, ExecutionPreparedQuery executionQuery, int commandIndex)
			{
				var pq          = executionQuery.PreparedQuery;
				var command     = pq.Prepared.Commands[commandIndex];
				var stepIndexes = command.StepIndexes;

#if SUPPORTS_DBBATCH
				// Batch (isolated per-statement scopes) when the pre-rendered templates exist for this group (Batch != null
				// means a batch-eligible multi-statement group rendered at build), the connection can batch, and no command-0
				// query hints apply (those can't ride a DbBatch). Else fall back to the always-present concat command.
				if (command.Batch != null
					&& dataConnection.CanRunDbBatch
					&& !(commandIndex == 0 && pq.QueryHints != null))
				{
					var templates = command.Batch;
					var rendered  = new RenderedStatement[templates.Length];

					// DML batch templates are always fully rendered (no per-statement volatility), so every element is non-null.
					for (var k = 0; k < templates.Length; k++)
						rendered[k] = new RenderedStatement(templates[k]!.Command, ScenarioCommandRenderer.MaterializeDbParameters(dataConnection, templates[k]!.SqlParameters, executionQuery.ParameterValues));

					return new CombinedCommand(rendered, stepIndexes, null);
				}
#endif

				return new CombinedCommand(
					[new RenderedStatement(command.Concat!.Command, executionQuery.CommandsParameters[commandIndex])],
					stepIndexes,
					commandIndex == 0 ? pq.QueryHints : null);
			}

			// Executes one combined command and harvests the given result-producing steps into the execution context via the
			// shared WalkCombinedResultSets, returning the open reader for the caller to dispose. A non-terminal group disposes
			// it immediately (DML, eager child-only commands); the eager main-carrying group streams its trailing main result
			// set from it first. Disposes the reader itself only if harvesting throws. The reader-lifecycle seam shared by the
			// DML interpreter and the eager enumerator.
			internal static DataReaderWrapper ExecuteCombinedHarvest(DataConnection dataConnection, CombinedCommand command, IReadOnlyList<ExecutionStep> steps, IReadOnlyList<int> stepIndexes, int harvestCount, Action<int, DbDataReader> harvest)
			{
				var rd = ExecuteCombined(dataConnection, command, CommandBehavior.Default);

				try
				{
					WalkCombinedResultSets(rd.DataReader!, stepIndexes, harvestCount, steps, harvest);
				}
				catch
				{
					rd.Dispose();
					throw;
				}

				return rd;
			}

			// Shared group-plan driver for the DML interpreter (this file) and the eager enumerator (Linq/QueryRunner):
			// walks the groups in order and harvests each group's results into the context. A group for which isSingleton holds
			// is dispatched to runSingleton (DML: a one-step group runs NonQuery/Scalar via ExecuteSingleStep; eager: a
			// self-executing preamble runs its own query); every other group runs as one combined command via
			// ExecuteCombinedHarvest with harvestCombined. When a group carries terminalStepIndex (the eager main), the steps
			// before it are harvested, the still-open reader positioned at the terminal is returned for the caller to stream, and
			// terminalGroup reports the group's index; steps after the terminal (an explicit batch's streams) and later groups
			// are left to the caller. Otherwise every reader is disposed here and the method returns null. getCommand supplies
			// each combined group's physical command (DML builds it per group from the prepared query; eager already holds it).
			internal static DataReaderWrapper? RunGroups(
				DataConnection                              dataConnection,
				IReadOnlyList<ExecutionStep>                steps,
				IReadOnlyList<SqlCommandGroup>              groups,
				Func<SqlCommandGroup, int, CombinedCommand> getCommand,
				Func<SqlCommandGroup, bool>                 isSingleton,
				Action<int, int>                            runSingleton,
				Action<int, DbDataReader>                   harvestCombined,
				int                                         terminalStepIndex,
				Action<int>?                                terminalGroup = null)
			{
				for (var g = 0; g < groups.Count; g++)
				{
					var group = groups[g];

					if (isSingleton(group))
					{
						runSingleton(group.StepIndexes[0], g);
						continue;
					}

					var stepIndexes      = group.StepIndexes;
					var terminalPosition = IndexOfStep(stepIndexes, terminalStepIndex);
					// The terminal step (the eager main) is streamed by the caller, not harvested here, so stop at it -
					// expressed as a count so no sub-list is materialized per execution.
					var harvestCount     = terminalPosition >= 0 ? terminalPosition : stepIndexes.Count;

					var rd = ExecuteCombinedHarvest(dataConnection, getCommand(group, g), steps, stepIndexes, harvestCount, harvestCombined);

					if (terminalPosition >= 0)
					{
						terminalGroup?.Invoke(g);
						return rd;
					}

					rd.Dispose();
				}

				return null;
			}

			static int IndexOfStep(IReadOnlyList<int> stepIndexes, int stepIndex)
			{
				if (stepIndex >= 0)
				{
					for (var i = 0; i < stepIndexes.Count; i++)
					{
						if (stepIndexes[i] == stepIndex)
							return i;
					}
				}

				return -1;
			}

			// Interpreter (sync). Walks the physical commands (each a group of steps) via the shared RunGroups: a singleton
			// group runs as its own command (ExecuteSingleStep); a combined group runs as one command whose result sets are
			// harvested per step. DML has no streaming terminal, so RunGroups always returns null here.
			static ScenarioOutcome ExecuteScenario(DataConnection dataConnection, ExecutionPreparedQuery executionQuery)
			{
				var prepared = executionQuery.PreparedQuery.Prepared;
				var steps    = prepared.Steps;
				var context  = new SqlCommandExecutionContext(steps.Length);
				var groups   = prepared.Groups;

				var terminalReader = RunGroups(
					dataConnection, steps, groups,
					(group, commandIndex) => BuildCombinedGroupCommand(dataConnection, executionQuery, commandIndex),
					group => group.StepIndexes.Count == 1,
					(stepIndex, commandIndex) => ExecuteSingleStep(dataConnection, executionQuery, steps, stepIndex, commandIndex, context),
					(i, dr) =>
					{
						switch (steps[i].Kind)
						{
							case SqlStepKind.Scalar:
								context.SetResult(i, dr.Read() ? dr.GetValue(0) : null);
								break;
							// A combined group's NonQuery rows-affected is the reader's cumulative count, reliable only once the
							// reader is fully consumed; no current combined group gates/outcomes on a NonQuery step, so it is
							// stored but unused. A future combined scenario consuming it must harvest per-statement counts.
							case SqlStepKind.NonQuery:
								context.SetResult      (i, dr.RecordsAffected);
								context.SetRowsAffected(i, dr.RecordsAffected);
								break;
						}
					},
					terminalStepIndex: -1);

				// DML scenarios have no streaming terminal (terminalStepIndex = -1), so terminalReader is always null.
				terminalReader?.Dispose();

				// ExecuteNonQuery's rows-affected is the last-executed outcome branch's count (the UPDATE or INSERT that
				// actually ran in the InsertOrReplace/Upsert emulation; step 0 for a plain single statement; 0 when a
				// gate skipped every outcome branch, e.g. SELECT-exists found the row). See ResolveOutcome.
				var resolved = ResolveOutcome(prepared.OutcomeSteps, context);
				return new ScenarioOutcome(resolved is int rowsAffected ? rowsAffected : 0, resolved);
			}

			// In case of change the logic of this method, DO NOT FORGET to change the sibling method.
			static async Task ExecuteSingleStepAsync(DataConnection dataConnection, ExecutionPreparedQuery executionQuery, IReadOnlyList<ExecutionStep> steps, int stepIndex, int commandIndex, SqlCommandExecutionContext context, CancellationToken cancellationToken)
			{
				var step = steps[stepIndex];

				if (step.RunIf is { } gate && !gate.Evaluate(context))
					return;

				InitCommand(dataConnection, executionQuery, commandIndex);

				switch (step.Kind)
				{
					case SqlStepKind.NonQuery:
					{
						var outParam = step.OutParameterName is null ? null : AddOutputParameter(dataConnection, step);
						var n        = await dataConnection.ExecuteNonQueryDataAsync(cancellationToken).ConfigureAwait(false);
						context.SetResult      (stepIndex, outParam != null ? outParam.Value : n);
						context.SetRowsAffected(stepIndex, n);
						break;
					}
					case SqlStepKind.Scalar:
						context.SetResult(stepIndex, await dataConnection.ExecuteScalarDataAsync(cancellationToken).ConfigureAwait(false));
						break;
					// See the sync sibling: Reader / SelfExecuting are eager-loading kinds this interpreter cannot run.
					default:
						throw new InvalidOperationException($"Step kind '{step.Kind}' cannot be executed as a single DML command.");
				}
			}

			// Shared combined-command harvest walk (async sibling). In case of change the logic of this method, DO NOT
			// FORGET to change the sibling method.
			internal static async Task WalkCombinedResultSetsAsync(DbDataReader dr, IReadOnlyList<int> stepIndexes, int harvestCount, IReadOnlyList<ExecutionStep> steps, Func<int, DbDataReader, Task> harvest, CancellationToken cancellationToken)
			{
				for (var k = 0; k < harvestCount; k++)
				{
					var i = stepIndexes[k];

					await harvest(i, dr).ConfigureAwait(false);

					if (steps[i].Kind != SqlStepKind.NonQuery)
					{
						var advanced = await dr.NextResultAsync(cancellationToken).ConfigureAwait(false);

						// The last harvested step legitimately has nothing to advance to when the group carries no
						// terminal, so only a shortfall with steps still pending is a real misalignment.
						if (!advanced && k + 1 < harvestCount)
							throw new InvalidOperationException(ErrorHelper.Error_CombinedCommand_FewerResultSets);
					}
				}
			}

			// In case of change the logic of this method, DO NOT FORGET to change the sibling method.
			internal static async Task<DataReaderWrapper> ExecuteCombinedHarvestAsync(DataConnection dataConnection, CombinedCommand command, IReadOnlyList<ExecutionStep> steps, IReadOnlyList<int> stepIndexes, int harvestCount, Func<int, DbDataReader, Task> harvest, CancellationToken cancellationToken)
			{
				var rd = await ExecuteCombinedAsync(dataConnection, command, CommandBehavior.Default, cancellationToken).ConfigureAwait(false);

				try
				{
					await WalkCombinedResultSetsAsync(rd.DataReader!, stepIndexes, harvestCount, steps, harvest, cancellationToken).ConfigureAwait(false);
				}
				catch
				{
					await rd.DisposeAsync().ConfigureAwait(false);
					throw;
				}

				return rd;
			}

			// In case of change the logic of this method, DO NOT FORGET to change the sibling method.
			internal static async Task<DataReaderWrapper?> RunGroupsAsync(
				DataConnection                              dataConnection,
				IReadOnlyList<ExecutionStep>                steps,
				IReadOnlyList<SqlCommandGroup>              groups,
				Func<SqlCommandGroup, int, CombinedCommand> getCommand,
				Func<SqlCommandGroup, bool>                 isSingleton,
				Func<int, int, Task>                        runSingleton,
				Func<int, DbDataReader, Task>               harvestCombined,
				int                                         terminalStepIndex,
				CancellationToken                           cancellationToken,
				Action<int>?                                terminalGroup = null)
			{
				for (var g = 0; g < groups.Count; g++)
				{
					var group = groups[g];

					if (isSingleton(group))
					{
						await runSingleton(group.StepIndexes[0], g).ConfigureAwait(false);
						continue;
					}

					var stepIndexes      = group.StepIndexes;
					var terminalPosition = IndexOfStep(stepIndexes, terminalStepIndex);
					// See the sync sibling: a count, not a sliced list, so the walk allocates nothing per execution.
					var harvestCount     = terminalPosition >= 0 ? terminalPosition : stepIndexes.Count;

					var rd = await ExecuteCombinedHarvestAsync(dataConnection, getCommand(group, g), steps, stepIndexes, harvestCount, harvestCombined, cancellationToken).ConfigureAwait(false);

					if (terminalPosition >= 0)
					{
						terminalGroup?.Invoke(g);
						return rd;
					}

					await rd.DisposeAsync().ConfigureAwait(false);
				}

				return null;
			}

			// Interpreter (async sibling). In case of change the logic of this method, DO NOT FORGET to change the sibling method.
			static async Task<ScenarioOutcome> ExecuteScenarioAsync(DataConnection dataConnection, ExecutionPreparedQuery executionQuery, CancellationToken cancellationToken)
			{
				var prepared = executionQuery.PreparedQuery.Prepared;
				var steps    = prepared.Steps;
				var context  = new SqlCommandExecutionContext(steps.Length);
				var groups   = prepared.Groups;

				var terminalReader = await RunGroupsAsync(
					dataConnection, steps, groups,
					(group, commandIndex) => BuildCombinedGroupCommand(dataConnection, executionQuery, commandIndex),
					group => group.StepIndexes.Count == 1,
					(stepIndex, commandIndex) => ExecuteSingleStepAsync(dataConnection, executionQuery, steps, stepIndex, commandIndex, context, cancellationToken),
					async (i, dr) =>
					{
						switch (steps[i].Kind)
						{
							case SqlStepKind.Scalar:
								context.SetResult(i, await dr.ReadAsync(cancellationToken).ConfigureAwait(false) ? dr.GetValue(0) : null);
								break;
							// A combined group's NonQuery rows-affected is the reader's cumulative count, reliable only once the
							// reader is fully consumed; no current combined group gates/outcomes on a NonQuery step, so it is
							// stored but unused. A future combined scenario consuming it must harvest per-statement counts.
							case SqlStepKind.NonQuery:
								context.SetResult      (i, dr.RecordsAffected);
								context.SetRowsAffected(i, dr.RecordsAffected);
								break;
						}
					},
					terminalStepIndex: -1,
					cancellationToken).ConfigureAwait(false);

				// DML scenarios have no streaming terminal (terminalStepIndex = -1), so terminalReader is always null.
				if (terminalReader != null)
					await terminalReader.DisposeAsync().ConfigureAwait(false);

				// ExecuteNonQuery's rows-affected is the last-executed outcome branch's count (the UPDATE or INSERT that
				// actually ran in the InsertOrReplace/Upsert emulation; step 0 for a plain single statement; 0 when a
				// gate skipped every outcome branch, e.g. SELECT-exists found the row). See ResolveOutcome.
				var resolved = ResolveOutcome(prepared.OutcomeSteps, context);
				return new ScenarioOutcome(resolved is int rowsAffected ? rowsAffected : 0, resolved);
			}

			#endregion

			#region ExecuteNonQuery

			// In case of change the logic of this method, DO NOT FORGET to change the sibling method.
			static async Task<int> ExecuteNonQueryImplAsync(
				DataConnection         dataConnection,
				ExecutionPreparedQuery executionQuery,
				CancellationToken      cancellationToken)
			{
				if (IsSingleSimpleCommand(executionQuery))
				{
					InitFirstCommand(dataConnection, executionQuery);

					return await dataConnection.ExecuteNonQueryDataAsync(cancellationToken)
						.ConfigureAwait(false);
				}

				return (await ExecuteScenarioAsync(dataConnection, executionQuery, cancellationToken).ConfigureAwait(false)).RowsAffected;
			}

			// In case of change the logic of this method, DO NOT FORGET to change the sibling method.
			static int ExecuteNonQueryImpl(DataConnection dataConnection, ExecutionPreparedQuery executionQuery)
			{
				if (IsSingleSimpleCommand(executionQuery))
				{
					InitFirstCommand(dataConnection, executionQuery);

					return dataConnection.ExecuteNonQuery();
				}

				return ExecuteScenario(dataConnection, executionQuery).RowsAffected;
			}

			public override int ExecuteNonQuery()
			{
				SetCommand(false);
				return ExecuteNonQueryImpl(_dataConnection, _executionQuery!);
			}

			// In case of change the logic of this method, DO NOT FORGET to change the sibling method.
			public static Task<int> ExecuteNonQueryAsync(
				DataConnection            dataConnection,
				IQueryContext             context,
				IReadOnlyParameterValues? parameterValues,
				CancellationToken         cancellationToken)
			{
				var preparedQuery      = GetCommand(dataConnection, context, parameterValues, false);
				var commandsParameters = GetParameters(dataConnection, preparedQuery, parameterValues);
				var executionQuery     = new ExecutionPreparedQuery(preparedQuery, commandsParameters, parameterValues);

				return ExecuteNonQueryImplAsync(dataConnection, executionQuery, cancellationToken);
			}

			// In case of change the logic of this method, DO NOT FORGET to change the sibling method.
			public static int ExecuteNonQuery(DataConnection dataConnection, IQueryContext context, IReadOnlyParameterValues? parameterValues)
			{
				var preparedQuery      = GetCommand(dataConnection, context, parameterValues, false);
				var commandsParameters = GetParameters(dataConnection, preparedQuery, parameterValues);
				var executionQuery     = new ExecutionPreparedQuery(preparedQuery, commandsParameters, parameterValues);

				return ExecuteNonQueryImpl(dataConnection, executionQuery);
			}

			#endregion

			#region ExecuteScalar

			// In case of change the logic of this method, DO NOT FORGET to change the sibling method.
			static async Task<object?> ExecuteScalarImplAsync(
				DataConnection         dataConnection,
				ExecutionPreparedQuery executionQuery,
				CancellationToken      cancellationToken)
			{
				if (IsSingleSimpleCommand(executionQuery))
				{
					InitFirstCommand(dataConnection, executionQuery);

					return await dataConnection.ExecuteScalarDataAsync(cancellationToken).ConfigureAwait(false);
				}

				return (await ExecuteScenarioAsync(dataConnection, executionQuery, cancellationToken).ConfigureAwait(false)).Scalar;
			}

			// In case of change the logic of this method, DO NOT FORGET to change the sibling method.
			static object? ExecuteScalarImpl(DataConnection dataConnection, ExecutionPreparedQuery executionQuery)
			{
				if (IsSingleSimpleCommand(executionQuery))
				{
					InitFirstCommand(dataConnection, executionQuery);

					return dataConnection.ExecuteScalar();
				}

				return ExecuteScenario(dataConnection, executionQuery).Scalar;
			}

			// In case of change the logic of this method, DO NOT FORGET to change the sibling method.
			public static Task<object?> ExecuteScalarAsync(
				DataConnection            dataConnection,
				IQueryContext             context,
				IReadOnlyParameterValues? parameterValues,
				CancellationToken         cancellationToken)
			{
				var preparedQuery      = GetCommand(dataConnection, context, parameterValues, false);
				var commandsParameters = GetParameters(dataConnection, preparedQuery, parameterValues);
				var executionQuery     = new ExecutionPreparedQuery(preparedQuery, commandsParameters, parameterValues);

				return ExecuteScalarImplAsync(dataConnection, executionQuery, cancellationToken);
			}

			// In case of change the logic of this method, DO NOT FORGET to change the sibling method.
			public static object? ExecuteScalar(DataConnection dataConnection, IQueryContext context, IReadOnlyParameterValues? parameterValues)
			{
				var preparedQuery      = GetCommand(dataConnection, context, parameterValues, false);
				var commandsParameters = GetParameters(dataConnection, preparedQuery, parameterValues);
				var executionQuery     = new ExecutionPreparedQuery(preparedQuery, commandsParameters, parameterValues);

				return ExecuteScalarImpl(dataConnection, executionQuery);
			}

			public override object? ExecuteScalar()
			{
				SetCommand(false);
				return ExecuteScalarImpl(_dataConnection, _executionQuery!);
			}

			#endregion

			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			static void InitFirstCommand(DataConnection dataConnection, ExecutionPreparedQuery executionQuery)
			{
				InitCommand(dataConnection, executionQuery, 0);
			}

			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			// A single physical command that is NOT a combined (multi-statement) group can be executed directly (the fast
			// path). A lone COMBINED group must instead go through the scenario interpreter so its result sets are read via
			// the NextResult walk — ExecuteScalar/ExecuteNonQuery over a batch is the cross-provider footgun the walk avoids.
			static bool IsSingleSimpleCommand(ExecutionPreparedQuery executionQuery)
			{
				var prepared = executionQuery.PreparedQuery.Prepared;

				if (prepared.Commands.Length != 1 || prepared.Commands[0].StepIndexes.Count != 1)
					return false;

				// A lone OUT-parameter step (Firebird/Oracle identity built as a scenario) must run through the interpreter
				// so AddOutputParameter creates the output parameter; the fast path would execute the command directly with
				// no output parameter. Every other single-command scenario takes the fast path.
				if (prepared.Steps is [{ OutParameterName: not null }])
					return false;

				return true;
			}

			static void InitCommand(DataConnection dataConnection, ExecutionPreparedQuery executionQuery, int index)
			{
				InitCommand(dataConnection,
					executionQuery.PreparedQuery.Prepared.Commands[index].Concat!.Command,
					executionQuery.CommandsParameters[index],
					index == 0 ? executionQuery.PreparedQuery.QueryHints : null);
			}

			// Takes the command TEXT rather than a CommandWithParameters: the DbParameters are already materialized and passed
			// separately, so a caller that only has the rendered SQL (a combined command's statement) needs no wrapper object.
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			static void InitCommand(DataConnection dataConnection, string commandText, DbParameter[]? dbParameters, IReadOnlyCollection<string>? queryHints)
			{
				var hasParameters = dbParameters?.Length > 0;

				dataConnection.InitCommand(CommandType.Text, commandText, null, queryHints, hasParameters);

				if (hasParameters)
				{
					foreach (var p in dbParameters!)
						dataConnection.CurrentCommand!.Parameters.Add(p);
				}

				dataConnection.CommitCommandInit();
			}

			#region ExecuteReader

			// In case of change the logic of this method, DO NOT FORGET to change the sibling method.
			public static Task<DataReaderWrapper> ExecuteReaderAsync(
				DataConnection            dataConnection,
				IQueryContext             context,
				IReadOnlyParameterValues? parameterValues,
				CancellationToken         cancellationToken)
			{
				var executionQuery = CreateExecutionQuery(dataConnection, context, parameterValues, false);

				InitFirstCommand(dataConnection, executionQuery);

				return dataConnection.ExecuteDataReaderAsync(CommandBehavior.Default, cancellationToken);
			}

			// In case of change the logic of this method, DO NOT FORGET to change the sibling method.
			public static DataReaderWrapper ExecuteReader(DataConnection dataConnection, IQueryContext context, IReadOnlyParameterValues? parameterValues)
			{
				var executionQuery = CreateExecutionQuery(dataConnection, context, parameterValues, false);

				InitFirstCommand(dataConnection, executionQuery);

				return dataConnection.ExecuteDataReader(CommandBehavior.Default);
			}

			public override IDataReaderAsync ExecuteReader()
			{
				SetCommand(false);

				InitFirstCommand(_dataConnection, _executionQuery!);

				var dataReader = _dataConnection.ExecuteDataReader(CommandBehavior.Default);

				return new DataReaderAsync(dataReader);
			}

			#endregion

			sealed class DataReaderAsync : IDataReaderAsync
			{
				readonly DataReaderWrapper _dataReader;

				public DataReaderAsync(DataReaderWrapper dataReader)
				{
					_dataReader = dataReader;
				}

				DbDataReader IDataReaderAsync.DataReader => _dataReader.DataReader!;

				bool IDataReaderAsync.Read() => _dataReader.DataReader!.Read();

				Task<bool> IDataReaderAsync.ReadAsync(CancellationToken cancellationToken) => _dataReader.DataReader!.ReadAsync(cancellationToken);

				void IDisposable.Dispose() => _dataReader.Dispose();

				ValueTask IAsyncDisposable.DisposeAsync() => _dataReader.DisposeAsync();
			}

			public override async Task<IDataReaderAsync> ExecuteReaderAsync(CancellationToken cancellationToken)
			{
				_isAsync = true;

				SetCommand(false);

				InitFirstCommand(_dataConnection, _executionQuery!);

				var dataReader = await _dataConnection.ExecuteDataReaderAsync(CommandBehavior.Default, cancellationToken).ConfigureAwait(false);

				return new DataReaderAsync(dataReader);
			}

			public override async Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken)
			{
				_isAsync = true;

				SetCommand(false);

				if (IsSingleSimpleCommand(_executionQuery!))
				{
					InitFirstCommand(_dataConnection, _executionQuery!);

					return await _dataConnection.ExecuteNonQueryDataAsync(cancellationToken).ConfigureAwait(false);
				}

				return (await ExecuteScenarioAsync(_dataConnection, _executionQuery!, cancellationToken).ConfigureAwait(false)).RowsAffected;
			}

			public override Task<object?> ExecuteScalarAsync(CancellationToken cancellationToken)
			{
				_isAsync = true;

				SetCommand(false);

				return ExecuteScalarImplAsync(_dataConnection, _executionQuery!, cancellationToken);
			}
		}
	}
}
