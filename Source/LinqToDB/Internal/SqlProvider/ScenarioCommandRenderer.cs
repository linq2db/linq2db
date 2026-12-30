using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Text;

using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.Infrastructure;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq.Translation;
using LinqToDB.Mapping;
using LinqToDB.Metrics;

#pragma warning disable MA0048 // CommandWithParameters record grouped with its shared renderer

namespace LinqToDB.Internal.SqlProvider
{
	/// <summary>A rendered physical command: its SQL text and the parameters it carries.</summary>
	sealed record CommandWithParameters(string Command, IReadOnlyList<SqlParameter> SqlParameters);

	/// <summary>One rendered statement in an isolated parameter scope (its own bound parameters), as a DbBatch command
	/// carries it. Names are NOT uniquified against sibling statements (unlike a semicolon-concatenated command).</summary>
	sealed record RenderedStatement(string Sql, DbParameter[]? Parameters);

	/// <summary>
	/// One physical combined-execution command covering one or more scenario steps. <see cref="Statements"/> holds either a
	/// single pre-merged (semicolon-concatenated) statement or, on the DbBatch path, one entry per statement (each its own
	/// parameter scope). <see cref="StepIndexes"/> are the scenario step indices it covers, in order.
	/// </summary>
	sealed record CombinedCommand(IReadOnlyList<RenderedStatement> Statements, IReadOnlyList<int> StepIndexes, IReadOnlyCollection<string>? QueryHints);

	/// <summary>
	/// One physical command's cache slot in a <see cref="PreparedScenario"/>, covering a contiguous run of scenario steps
	/// (<see cref="StepIndexes"/>). <see cref="Concat"/> is the universal semicolon-joined form (runs on any backend as one
	/// DbCommand); <see cref="Batch"/> is the optional per-statement isolated-scope form (DbBatch). DML fills BOTH and picks
	/// at runtime by <c>CanRunDbBatch</c>; eager fills exactly ONE (the backend recorded in <see cref="PreparedScenario.WasBatch"/>).
	/// A null <see cref="Concat"/> or a null <see cref="Batch"/> element means "render fresh this run" (parameter-dependent);
	/// a null <see cref="Batch"/> array means the command is not batch-eligible.
	/// </summary>
	sealed record PreparedCommand(IReadOnlyList<int> StepIndexes, CommandWithParameters? Concat, CommandWithParameters?[]? Batch);

	/// <summary>
	/// The render cache for a compiled query's command scenario, stored on <c>QueryInfo.EagerCommandCache</c> and used by the
	/// combined eager-loading executor (the main-query path uses <see cref="PreparedQuery"/> instead). Holds everything that
	/// is parameter-INDEPENDENT, so a warm execution allocates only this run's parameter values and DbParameters:
	/// <see cref="Steps"/> are the statement-free step facts, <see cref="Groups"/> the physical grouping the interpreter
	/// walks (self-executing singletons first, then one group per rendered command), and <see cref="Commands"/> the
	/// per-command rendered templates. <see cref="WasBatch"/> records which backend the templates were rendered for so a run
	/// whose <c>CanUseDbBatch</c> differs re-renders instead of binding a wrong-shaped cache.
	/// </summary>
	sealed record PreparedScenario(ExecutionStep[] Steps, SqlCommandGroup[] Groups, PreparedCommand[] Commands, bool WasBatch);

	/// <summary>
	/// Statement-free per-step facts the scenario interpreter needs at execution (kind, gate, OUT-parameter metadata) — the
	/// projection of <see cref="SqlCommandStep"/> that carries NO <see cref="SqlStatement"/>. Lets a
	/// <see cref="PreparedQuery"/> drive execution after the statement graph has been dropped.
	/// </summary>
	sealed record ExecutionStep(SqlStepKind Kind, SqlStepCondition? RunIf, string? OutParameterName, DbType OutParameterDbType);

	/// <summary>
	/// The Phase-R render cache: everything the scenario interpreter needs to execute a compiled query, with NO
	/// <see cref="SqlStatement"/> retained. <see cref="Steps"/> are the statement-free step facts; <see cref="Commands"/>
	/// are the rendered physical commands (each covering a contiguous run of steps, replacing the separate
	/// <c>SqlCommandGroupPlan</c>); <see cref="OutcomeSteps"/> are the candidate outcome step indices. Used on the
	/// main-query path (<c>QueryInfo.Prepared</c>); the eager path keeps its own <see cref="PreparedScenario"/>, which now
	/// caches the same structural content (steps + groups + command templates) but needs no <see cref="OutcomeSteps"/> and
	/// records the backend its templates were rendered for.
	/// </summary>
	abstract record PreparedQuery(ExecutionStep[] Steps, IReadOnlyList<int> OutcomeSteps, PreparedCommand[] Commands, bool WasBatch)
	{
		SqlCommandGroup[]? _groups;

		/// <summary>
		/// The physical grouping the scenario interpreter walks, projected from <see cref="Commands"/> (each command covers
		/// one contiguous run of steps — the grouping folded into <see cref="PreparedCommand"/> replaces the separate
		/// <see cref="SqlCommandGroupPlan"/>). Built once per prepared query rather than per execution, so a cached
		/// (non-parameter-dependent) query reuses it on every run.
		/// <para>
		/// Built <b>on demand</b>, not at construction: the great majority of queries are a single simple command and take
		/// <c>IsSingleSimpleCommand</c>'s fast path, which never walks groups — so building eagerly spent an array plus a
		/// record per prepare on nothing. It showed up as a measurable allocation increase on the prepare-heavy benchmarks
		/// (<c>Render_ValueDependent</c>, whose parameter-dependent query is rebuilt every run, and <c>Prepare_Cold</c>).
		/// The <c>??=</c> race is benign: concurrent readers produce equivalent arrays.
		/// </para>
		/// <para>
		/// The backing field participates in the record's synthesized equality, so two otherwise-identical prepared queries
		/// compare unequal once only one of them has materialized its groups. Nothing compares these records today (the
		/// <see cref="Steps"/> / <see cref="Commands"/> arrays already made equality reference-based); if that ever changes,
		/// this field has to be excluded.
		/// </para>
		/// </summary>
		public SqlCommandGroup[] Groups => _groups ??= BuildGroups(Commands);

		static SqlCommandGroup[] BuildGroups(PreparedCommand[] commands)
		{
			var groups = new SqlCommandGroup[commands.Length];

			for (var i = 0; i < commands.Length; i++)
				groups[i] = new SqlCommandGroup { StepIndexes = commands[i].StepIndexes };

			return groups;
		}
	}

	/// <summary>
	/// A fully-rendered <see cref="PreparedQuery"/>: every <see cref="PreparedCommand"/> slot is materialized (concat
	/// always; batch for batch-eligible groups when the connection can batch), so execution never re-renders and needs
	/// no <see cref="SqlStatement"/>. That the statement is gone is guaranteed by the <em>type</em> — a
	/// <see cref="BakedQuery"/> carries no structural graph. A non-parameter-dependent query bakes once and is cached; a
	/// parameter-dependent query bakes per execution (its render is parameter-value specific) and is not cached.
	/// </summary>
	sealed record BakedQuery(ExecutionStep[] Steps, IReadOnlyList<int> OutcomeSteps, PreparedCommand[] Commands, bool WasBatch)
		: PreparedQuery(Steps, OutcomeSteps, Commands, WasBatch);

	/// <summary>
	/// The memoized <b>structural</b> (parameter-independent) artifact for a compiled query, produced once by Phase S
	/// (<see cref="ScenarioCommandRenderer.PrepareStructure"/>): the whole-query optimize+convert (with a null
	/// <see cref="EvaluationContext"/>), aliasing, command-scenario build, synthetic-step finalization and physical
	/// grouping. Immutable, and consumed by the Phase-R render in the same <c>GetCommand</c> call that produced it (what
	/// outlives the call is the rendered, statement-free <see cref="BakedQuery"/>); the
	/// parameter-value-level build-time convert is deferred to the per-execution render (Phase R). This is distinct from
	/// <see cref="PreparedScenario"/>, which is the <em>rendered</em> (Phase R) physical commands.
	/// <see cref="MainStatement"/> is the optimized+converted main statement (the one <see cref="Aliases"/> is keyed to),
	/// retained so the render can reuse the main statement's aliases instead of re-aliasing it.
	/// </summary>
	sealed record QueryStructure(
		SqlCommandScenario  Scenario,
		SqlCommandGroupPlan Plan,
		SqlStatement        MainStatement,
		AliasesContext      Aliases);

#if BUGCHECK
	/// <summary>
	/// Test diagnostics — Release builds don't see this (BUGCHECK-gated). It is <c>public</c> so BUGCHECK tests that have no
	/// <c>InternalsVisibleTo</c> can read it, mirroring <see cref="LinqToDB.Internal.Linq.QueryCache"/>'s BUGCHECK hooks.
	/// </summary>
	public static class RenderDiagnostics
	{
		/// <summary>
		/// Count of top-level statement renders on the current thread (one per <c>ISqlBuilder.BuildSql</c> entry). Used by
		/// EagerRenderCacheTests to prove a non-parameter-dependent command is rendered once and not re-rendered on reuse.
		/// <see cref="ThreadStaticAttribute"/> keeps the count clean under parallel test execution.
		/// </summary>
		[ThreadStatic] public static long BuildSqlCount;
	}
#endif

	/// <summary>
	/// Shared rendering of a <see cref="SqlCommandScenario"/> into physical commands (one per <see cref="SqlCommandGroup"/>).
	/// Used by the direct runner (<c>DataConnection.QueryRunner.GetCommand</c>) and the remote <c>GetSqlText</c> path so
	/// both produce identical grouped commands from the same scenario + plan.
	/// </summary>
	static class ScenarioCommandRenderer
	{
		/// <summary>
		/// Runs provider finalization <b>and</b> the whole-query optimize+convert on the synthetic step statements built by
		/// the DML service (identity SELECT, the InsertOrReplace/Upsert UPDATE/INSERT/SELECT emulation). Those statements
		/// are built <b>after</b> the main statement was optimized+converted, so they never received that pass — and since
		/// the builder is a pure renderer (it no longer optimizes per element), they must get it here. Finalization runs
		/// first (per-provider transforms, e.g. SqlCe rewrites its UPDATE into the alias-free form it accepts), matching
		/// the order the main statement went through. Steps reusing the already-prepared main statement are skipped.
		/// <paramref name="processStep"/>, when given, runs on each step before finalization, as ProcessQuery runs on the
		/// main statement before its own.
		/// </summary>
		public static SqlCommandScenario FinalizeScenarioSteps(SqlCommandScenario scenario, SqlStatement mainStatement, ISqlOptimizer sqlOptimizer, DataOptions options, MappingSchema mappingSchema, OptimizationContext optimizationContext, Func<SqlStatement, SqlStatement>? processStep = null)
		{
			SqlCommandStep[]? finalized = null;

			for (var i = 0; i < scenario.Steps.Count; i++)
			{
				var step = scenario.Steps[i];

				// A self-executing step (eager self-executing preamble) carries no rendered statement to finalize.
				if (step.Statement is not { } statement)
					continue;

				if (ReferenceEquals(statement, mainStatement))
					continue;

				var finalStatement = sqlOptimizer.Finalize(mappingSchema, processStep?.Invoke(statement) ?? statement, options);

				// The pass the main statement got in PrepareStructure. Without it the emulation's key comparison against a
				// NULL parameter value stays `x = @p` instead of reducing to `x IS NULL`, so the UPDATE matches no rows and
				// the emulation falls through to an INSERT that violates the primary key (Informix / Access InsertOrReplace).
				finalStatement = optimizationContext.OptimizeAndConvertAll(finalStatement, NullabilityContext.GetContext(finalStatement.SelectQuery));

				if (ReferenceEquals(finalStatement, statement))
					continue;

				if (finalized == null)
				{
					finalized = new SqlCommandStep[scenario.Steps.Count];

					for (var j = 0; j < scenario.Steps.Count; j++)
						finalized[j] = scenario.Steps[j];
				}

				finalized[i] = step with { Statement = finalStatement };
			}

			return finalized == null ? scenario : scenario with { Steps = finalized };
		}

		/// <summary>
		/// Projects a scenario's steps to the statement-free <see cref="ExecutionStep"/> facts the interpreter needs, so a
		/// <see cref="BakedQuery"/> can drive execution without retaining the <see cref="SqlStatement"/> graph.
		/// </summary>
		public static ExecutionStep[] ProjectExecutionSteps(SqlCommandScenario scenario)
		{
			var steps  = scenario.Steps;
			var result = new ExecutionStep[steps.Count];

			for (var i = 0; i < steps.Count; i++)
			{
				var s = steps[i];
				result[i] = new ExecutionStep(s.Kind, s.RunIf, s.OutParameterName, s.OutParameterDbType);
			}

			return result;
		}

		/// <summary>
		/// Phase S — the parameter-independent structural prepare, run once per query preparation.
		/// Runs the whole-query optimize+convert through <paramref name="optimizationContext"/>
		/// (the caller supplies a null-<see cref="EvaluationContext"/> structural context for a cacheable query, or the
		/// shared render context for a parameter-dependent one), then aliases the corrected statement, builds the command
		/// scenario, finalizes synthetic steps and plans the physical groups. The whole-query convert must run <b>before</b>
		/// aliasing: a conversion that restructures the AST (e.g. IN-&gt;EXISTS clones its sub-query) creates nodes the
		/// alias context must see, so deferring it corrupts aliases. Parameter-value-level refinements are NOT applied here
		/// (they need real values and would bake this run's values into a memoized structure); for a parameter-dependent
		/// query the per-run whole-query convert (with values) applies them instead.
		/// </summary>
		public static QueryStructure PrepareStructure(
			DataConnection                    dataConnection,
			DataOptions                       options,
			SqlStatement                      statement,
			OptimizationContext               optimizationContext,
			Func<SqlStatement, SqlStatement>? processStep = null)
		{
			var sqlOptimizer    = dataConnection.DataProvider.GetSqlOptimizer(options);
			var serviceProvider = ((IInfrastructure<IServiceProvider>)dataConnection.DataProvider).Instance;

			var nullability = NullabilityContext.GetContext(statement.SelectQuery);
			statement = optimizationContext.OptimizeAndConvertAll(statement, nullability);

			// correct aliases if needed
			AliasesHelper.PrepareQueryAndAliases(serviceProvider.GetRequiredService<IIdentifierService>(), statement, out var aliases);

			var dmlService = serviceProvider.GetRequiredService<IDmlService>();
			var scenario   = dmlService.BuildCommandScenario(statement, dataConnection.DataProvider.SqlProviderFlags, optimizationContext.Factory);

			// BuildCommandScenario always returns a scenario now (DmlServiceBase supplies a default single-step one);
			// a custom IDmlService returning null is a contract violation.
			if (scenario == null)
				throw new InvalidOperationException($"'{dmlService.GetType().Name}.BuildCommandScenario' returned null; it must always produce a scenario.");

			// The DML service builds synthetic step statements (identity SELECT, the InsertOrReplace/Upsert
			// UPDATE/INSERT/SELECT emulation) after the main statement was finalized AND optimized+converted above, so
			// they miss both — run finalization and the whole-query optimize+convert on them now. Steps reusing the
			// already-prepared main statement are skipped.
			scenario = FinalizeScenarioSteps(scenario, statement, sqlOptimizer, options, dataConnection.MappingSchema, optimizationContext, processStep);

			// Plan: group the scenario's steps into physical commands (round-trips), size-aware. The master switch is
			// checked here rather than inside the provider's PlanScenario, because that method answers "what can this
			// provider merge" (capability) while this answers "should we merge at all" (policy) — conflating them would
			// have a provider misreport its own abilities.
			var plan = options.LinqOptions.UseCombinedCommands
				? dmlService.PlanScenario(scenario, dataConnection.DataProvider.SqlProviderFlags)
				: SqlCommandGroupPlan.Sequential(scenario.Steps.Count);

			return new QueryStructure(scenario, plan, statement, aliases);
		}

		/// <summary>
		/// Whether a statement of <paramref name="structure"/> writes a value of the query's arguments into the SQL text (see
		/// <see cref="QueryHelper.HasInlinedQueryArgument"/>). A structure prepared without values that does cannot be
		/// rendered without them.
		/// </summary>
		internal static bool HasInlinedQueryArgument(QueryStructure structure)
		{
			if (QueryHelper.HasInlinedQueryArgument(structure.MainStatement))
				return true;

			foreach (var step in structure.Scenario.Steps)
			{
				if (step.Statement is { } statement && !ReferenceEquals(statement, structure.MainStatement) && QueryHelper.HasInlinedQueryArgument(statement))
					return true;
			}

			return false;
		}

		public static AliasesContext PrepareStepAliases(IServiceProvider serviceProvider, SqlStatement statement)
		{
			AliasesHelper.PrepareQueryAndAliases(serviceProvider.GetRequiredService<IIdentifierService>(), statement, out var aliases);
			return aliases;
		}

		/// <summary>
		/// A per-statement / per-command render scope: a fresh parameter normalizer (names uniquified within this scope
		/// only) over already build-optimized statements (no whole-query optimize/convert pass). Shared by
		/// <c>RenderStatementTemplates</c> (one scope per DbBatch statement) and <c>RenderCombinedBatchTemplates</c> (one scope per
		/// length-split concatenated command); the caller sets <see cref="OptimizationContext.ShareParametersByAccessor"/>
		/// when several statements share one scope.
		/// </summary>
		/// <param name="withholdParameterValues">
		/// Hides this run's parameter values from the context (a null <see cref="EvaluationContext"/>). Pass
		/// <see langword="true"/> for a value-independent statement: its SQL cannot depend on the values, and the render may be
		/// reused, so the values must not be baked into it. Pass <see langword="false"/> when the render needs them (e.g. a
		/// VALUES table whose rows are enumerated at render time).
		/// </param>
		internal static OptimizationContext CreateRenderContext(DataConnection dataConnection, ISqlOptimizer sqlOptimizer, ISqlExpressionFactory factory, IReadOnlyParameterValues? parameterValues, bool withholdParameterValues) =>
			new(
				// A reusable render must NOT see this run's parameter values: baking them into a cached statement would
				// make a re-run reuse them. A value-dependent render keeps the values so render-time evaluation
				// works — e.g. a VALUES table's BuildRows enumerating its source collection. Mirrors DataConnection.QueryRunner.GetCommand.
				new EvaluationContext(withholdParameterValues ? null : parameterValues),
				dataConnection.Options,
				dataConnection.DataProvider.SqlProviderFlags,
				dataConnection.MappingSchema,
				// ALWAYS Transform (non-mutating) mode, even when converting all upfront: the eager render cache is populated
				// by several concurrent first-run threads over the SAME shared scenario statement. A Modify-mode convert would
				// mutate that shared statement in place on multiple threads at once ("Collection was modified; enumeration
				// operation may not execute"). Transform produces a fresh converted statement per render, leaving the shared
				// one untouched; aliasing then runs over that fresh copy.
				sqlOptimizer.CreateOptimizerVisitor(false),
				sqlOptimizer.CreateConvertVisitor(false),
				factory,
				dataConnection.DataProvider.SqlProviderFlags.IsParameterOrderDependent,
				parametersNormalizerFactory : dataConnection.DataProvider.GetQueryParameterNormalizer);

		/// <summary>
		/// Whether this run's values break the assumption of commands rendered without values that a query parameter of a
		/// type that is not nullable is never <see langword="null"/> (see <see cref="QueryHelper.IsNullForNonNullableType"/>).
		/// Such a run is rendered with its values instead of reusing the cached commands.
		/// </summary>
		internal static bool HasNullForNonNullableType(PreparedCommand[] commands, IReadOnlyParameterValues? parameterValues)
		{
			if (parameterValues == null)
				return false;

			foreach (var command in commands)
			{
				if (command.Concat != null && HasNullForNonNullableType(command.Concat.SqlParameters, parameterValues))
					return true;

				if (command.Batch != null)
				{
					foreach (var slot in command.Batch)
					{
						if (slot != null && HasNullForNonNullableType(slot.SqlParameters, parameterValues))
							return true;
					}
				}
			}

			return false;
		}

		static bool HasNullForNonNullableType(IReadOnlyList<SqlParameter> sqlParameters, IReadOnlyParameterValues parameterValues)
		{
			for (var p = 0; p < sqlParameters.Count; p++)
			{
				if (QueryHelper.IsNullForNonNullableType(sqlParameters[p], parameterValues))
					return true;
			}

			return false;
		}

		/// <summary>
		/// Binds a rendered scope's <paramref name="sqlParameters"/> into <see cref="DbParameter"/>s (<see langword="null"/>
		/// when there are none). Every parameter is created on the connection's shared command instance (used only as a
		/// <see cref="DbParameter"/> factory), matching the single-command path.
		/// </summary>
		internal static DbParameter[]? MaterializeDbParameters(DataConnection dataConnection, IReadOnlyList<SqlParameter> sqlParameters, IReadOnlyParameterValues? parameterValues)
		{
			if (sqlParameters.Count == 0)
				return null;

			var dbCommand    = dataConnection.GetOrCreateCommand();
			var dbParameters = new DbParameter[sqlParameters.Count];

			for (var p = 0; p < sqlParameters.Count; p++)
			{
				var sqlp = sqlParameters[p];
				dbParameters[p] = DataConnection.QueryRunner.CreateParameter(dataConnection, dbCommand, sqlp, sqlp.GetParameterValue(parameterValues));
			}

			return dbParameters;
		}

		/// <summary>
		/// Appends one statement to <paramref name="sb"/> as part of a semicolon-concatenated command: writes the separator
		/// (when not the first statement), renders through the shared <paramref name="optimizationContext"/>, then promotes its
		/// parameters into the cross-statement sharing set. Shared by RenderScenarioGroups (compile-time, per plan group) and
		/// RenderCombinedBatchTemplates (execute-time, length-split) so both concatenate statements identically.
		/// </summary>
		internal static void AppendConcatenatedStatement(
			StringBuilder sb, ISqlBuilder sqlBuilder, OptimizationContext optimizationContext,
			SqlStatement statement, AliasesContext aliases, bool first, int startIndent)
		{
			if (!first)
				sb.Append(";\n");

#if BUGCHECK
			RenderDiagnostics.BuildSqlCount++;
#endif
			using (ActivityService.Start(ActivityID.BuildSql))
				sqlBuilder.BuildSql(statement, sb, optimizationContext, aliases, null, startIndent);

			optimizationContext.PromoteParametersForSharing();
		}

		/// <summary>
		/// Renders each physical group as ONE command through the group-scoped shared context: a group's step statements
		/// render into one command text (the shared param normalizer within the group yields unique/deduped names);
		/// parameters are cleared at each group boundary so every command carries only its own params.
		/// </summary>
		public static CommandWithParameters[] RenderScenarioGroups(
			SqlCommandScenario  scenario,
			SqlCommandGroupPlan plan,
			SqlStatement        mainStatement,
			AliasesContext      mainAliases,
			ISqlBuilder         sqlBuilder,
			OptimizationContext optimizationContext,
			IServiceProvider    serviceProvider,
			StringBuilder       sb,
			int                 startIndent)
		{
			var commands = new CommandWithParameters[plan.Groups.Count];

			// A combined group renders as one command; share a parameter across its statements (match the remote
			// separate-command path) instead of minting @p_1. Single-step groups have no prior statement, so no-op.
			optimizationContext.ShareParametersByAccessor = true;

			for (var g = 0; g < plan.Groups.Count; g++)
			{
				var stepIndexes = plan.Groups[g].StepIndexes;

				sb.Length = 0;

				for (var k = 0; k < stepIndexes.Count; k++)
				{
					var step        = scenario.Steps[stepIndexes[k]];
					var statement   = step.Statement!; // combined-group steps always carry a statement (self-executing steps are singletons)
					var stepAliases = ReferenceEquals(statement, mainStatement) ? mainAliases : PrepareStepAliases(serviceProvider, statement);

					AppendConcatenatedStatement(sb, sqlBuilder, optimizationContext, statement, stepAliases, k == 0, startIndent);
				}

				commands[g] = new CommandWithParameters(sb.ToString(), optimizationContext.GetParameters());
				optimizationContext.ClearParameters();
			}

			return commands;
		}

#if SUPPORTS_DBBATCH
		/// <summary>
		/// Renders each statement's SQL and collects its (unbound)
		/// <see cref="SqlParameter"/> list into a <see cref="CommandWithParameters"/> (fresh normalizer per statement, so
		/// names are independent). For a non-parameter-dependent scenario the result is stable and can be cached across
		/// executions; only DbParameter binding (<see cref="MaterializeDbParameters"/>) then repeats per execution.
		/// </summary>
		/// <param name="renderedWithValues">
		/// When given, receives for each statement whether it was rendered with this run's values; such a render must not
		/// be reused by another run.
		/// </param>
		internal static CommandWithParameters[] RenderStatementTemplates(
			DataConnection dataConnection, IReadOnlyList<SqlStatement> statements, IReadOnlyParameterValues? parameterValues, bool[]? renderedWithValues = null)
		{
			var options      = dataConnection.Options;
			var sqlOptimizer = dataConnection.DataProvider.GetSqlOptimizer (options);
			var sqlBuilder   = dataConnection.DataProvider.CreateSqlBuilder(dataConnection.MappingSchema, options);
			var factory      = sqlOptimizer.CreateSqlExpressionFactory(dataConnection.MappingSchema, options);

			var serviceProvider = ((IInfrastructure<IServiceProvider>)dataConnection.DataProvider).Instance;

			var result = new CommandWithParameters[statements.Count];

			using var sb = Pools.StringBuilder.Allocate();

			for (var i = 0; i < statements.Count; i++)
			{
				var statement = statements[i];

				// Withhold this run's values from a value-independent statement (its SQL cannot depend on them) so the
				// rendered template stays reusable; a value-dependent one keeps them for render-time evaluation.
				// Run the parameter-dependence WALK, not just the flag: the flag is
				// only set by GetCommand for the main query, so an eager child (e.g. one carrying a Rows==null VALUES
				// table, whose rows are enumerated at render) would otherwise look non-dependent and lose its values.
				// Each DbBatch statement is its own command/scope, so the decision is per statement.
				var valueIndependent = !statement.IsParameterDependent
					&& !sqlOptimizer.IsParameterDependent(NullabilityContext.NonQuery, dataConnection.MappingSchema, statement, options)
					&& !QueryHelper.HasNullForNonNullableType(statement, parameterValues);

				while (true)
				{
					// Fresh normalizer per statement => each statement's parameters are named independently.
					var optimizationContext = CreateRenderContext(dataConnection, sqlOptimizer, factory, parameterValues, withholdParameterValues : valueIndependent);

					sb.Value.Length = 0;

					// Always convert upfront (parameter-dependent statements too) so the builder never re-converts per element.
					var converted = optimizationContext.OptimizeAndConvertAll(statement, NullabilityContext.GetContext(statement.SelectQuery));

					// The conversion wrote a value of the query's arguments into the SQL text, which needs the values: render
					// with them, and mark the statement so that the caller does not reuse this render.
					if (valueIndependent && QueryHelper.HasInlinedQueryArgument(converted))
					{
						statement.IsParameterDependent = true;
						valueIndependent               = false;

						continue;
					}

					var aliases = PrepareStepAliases(serviceProvider, converted);

#if BUGCHECK
					RenderDiagnostics.BuildSqlCount++;
#endif
					using (ActivityService.Start(ActivityID.BuildSql))
						sqlBuilder.BuildSql(converted, sb.Value, optimizationContext, aliases, null, 0);

					// The builder needed a value it did not have, for example to size a cast from the value: the same, when
					// the statement is cached because of its constant TAKE or SKIP.
					if (valueIndependent
						&& optimizationContext.NeededWithheldValue
						&& BasicSqlOptimizer.HasConstantTakeSkipAsParameter(statement, dataConnection.DataProvider.SqlProviderFlags))
					{
						statement.IsParameterDependent = true;
						valueIndependent               = false;

						continue;
					}

					result[i] = new CommandWithParameters(sb.Value.ToString(), optimizationContext.GetParameters());

					break;
				}

				if (renderedWithValues != null)
					renderedWithValues[i] = !valueIndependent;
			}

			return result;
		}
#endif
	}
}
