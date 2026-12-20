using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Conversion;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Infrastructure;
using LinqToDB.Internal.Linq.Builder.Visitors;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq.Translation;
using LinqToDB.Mapping;
using LinqToDB.Metrics;

namespace LinqToDB.Internal.Linq.Builder
{
	internal sealed partial class ExpressionBuilder : IExpressionEvaluator
	{
		#region Sequence

		public bool TryFindBuilder(BuildInfo info, [NotNullWhen(true)] out ISequenceBuilder? builder)
		{
			builder = FindBuilderImpl(info, this);
			return builder != null;
		}

		// Declaring a partial FindBuilderImpl so that the source generator doesn't change semantics
		// and can use `RegisterImplementationSourceOutput` which is less taxing for VS / IDE.
		private static partial ISequenceBuilder? FindBuilderImpl(BuildInfo info, ExpressionBuilder builder);

		#endregion

		#region Pools

		public static readonly ObjectPool<SelectQuery>               QueryPool               = new(() => new SelectQuery(), sq => sq.Cleanup(), 100);
		public static readonly ObjectPool<ParentInfo>                ParentInfoPool           = new(() => new ParentInfo(), pi => pi.Cleanup(), 100);

		static readonly ObjectPool<PlaceholderCollectVisitor> _placeholderCollectorPool = new(() => new PlaceholderCollectVisitor(), sq => sq.Cleanup(), 100);

		#endregion

		#region Init

		readonly          Query                             _query;
		internal readonly IMemberTranslator                 _memberTranslator;
		readonly          ExpressionTreeOptimizationContext _optimizationContext;
		readonly          ParametersContext                 _parametersContext;

		ExpressionBuildVisitor _buildVisitor;

		public ExpressionTreeOptimizationContext   OptimizationContext => _optimizationContext;
		public ParametersContext                   ParametersContext   => _parametersContext;

		public SqlComment?                      Tag;
		public List<SqlQueryExtension>?         SqlQueryExtensions;
		public List<TableBuilder.TableContext>? TablesInScope;

		List<(Expression expr, bool descending, Sql.NullsPosition nulls)>? _currentOrderBy;
		OrderByDrop                                                        _orderByDrop;
		bool                                                               _isOrderByKeptThroughGrouping;

		// Why the captured ordering was dropped; the latest drop decides, so a later drop of another cause replaces it.
		enum OrderByDrop
		{
			None,
			Dropped,
			DroppedInCte,
		}

		/// <summary>
		/// Records an OrderBy clause as it's processed by <see cref="OrderByBuilder"/> so eager-load
		/// strategies (e.g. <c>CteUnion</c>) can recover user-visible ordering when building parent CTEs.
		/// </summary>
		internal void RegisterOrderBy(Expression expr, bool descending, Sql.NullsPosition nulls, bool reset)
		{
			if (reset || _currentOrderBy == null)
			{
				_currentOrderBy               = new();
				_orderByDrop                  = OrderByDrop.None;
				_isOrderByKeptThroughGrouping = false;
			}

			_currentOrderBy.Add((expr, descending, nulls));
		}

		internal IReadOnlyList<(Expression expr, bool descending, Sql.NullsPosition nulls)>? CurrentOrderBy => _currentOrderBy;

		/// <summary>
		/// Whether the sequence had an ordering that a builder could not carry forward (see <see cref="MarkOrderByDropped"/>),
		/// as opposed to never having one. Both leave <see cref="CurrentOrderBy"/> empty.
		/// </summary>
		internal bool IsOrderByDropped => _orderByDrop != OrderByDrop.None;

		/// <summary>
		/// Whether the latest drop (see <see cref="MarkOrderByDropped"/>) cut an ordering written inside a CTE body.
		/// </summary>
		internal bool IsOrderByDroppedInCte => _orderByDrop == OrderByDrop.DroppedInCte;

		/// <summary>
		/// Records that the captured ordering was dropped because it no longer orders the rows (a <c>GroupBy</c> whose source
		/// ordering does not order the groups), and whether an entry anchored inside a CTE body caused it. Cleared by the next
		/// <c>OrderBy</c>.
		/// </summary>
		internal void MarkOrderByDropped(bool inCte = false)
		{
			_orderByDrop = inCte ? OrderByDrop.DroppedInCte : OrderByDrop.Dropped;
		}

		/// <summary>
		/// Whether <see cref="CurrentOrderBy"/> is the ordering a <c>GroupBy</c> kept from its source (see
		/// <see cref="MarkOrderByKeptThroughGrouping"/>), so the source's ORDER BY repeats it. Cleared by the next <c>OrderBy</c>,
		/// after which that ORDER BY is an earlier ordering the new one only resets.
		/// </summary>
		internal bool IsOrderByKeptThroughGrouping => _isOrderByKeptThroughGrouping;

		/// <summary>
		/// Records that the captured ordering is the one a <c>GroupBy</c> kept from its source.
		/// </summary>
		internal void MarkOrderByKeptThroughGrouping()
		{
			_isOrderByKeptThroughGrouping = true;
		}

		/// <summary>
		/// Re-resolves each captured OrderBy body through <paramref name="context"/> so the bodies
		/// become stable <see cref="SqlPlaceholderExpression"/>-based expressions anchored to
		/// concrete SQL columns, instead of transient <see cref="ContextRefExpression"/>s that may
		/// not survive AST cloning. Called by builders (e.g. <see cref="CteContext.InitQuery"/>)
		/// at the moment their inner sequence is finalized, before any later code consumes the
		/// captured state.
		/// </summary>
		internal void ResolveOrderByItems(IBuildContext context)
		{
			if (_currentOrderBy is null || _currentOrderBy.Count == 0)
				return;

			using var outside = UsingOutsideProjectionValue();

			for (var i = 0; i < _currentOrderBy.Count; i++)
			{
				var (expr, descending, nulls) = _currentOrderBy[i];
				var resolved           = BuildSqlExpression(context, expr);
				_currentOrderBy[i]     = (resolved, descending, nulls);
			}
		}

		/// <summary>
		/// What is built within is query structure rather than a value of the projection (<see cref="BuildFlags.ValueOfProjection"/>).
		/// </summary>
		public ExpressionBuildVisitor.StateHolder<BuildFlags> UsingOutsideProjectionValue()
		{
			return _buildVisitor.UsingOutsideProjectionValue();
		}

		/// <summary>
		/// Reads <paramref name="operand"/>, which a calculation consumes, the way the reader reads a value of the projection into
		/// .NET; <paramref name="written"/> is the operand as the query writes it.
		/// </summary>
		public SqlPlaceholderExpression ReadAsTheReaderReads(Expression written, SqlPlaceholderExpression operand)
		{
			return _buildVisitor.ReadAsTheReaderReads(written, operand);
		}

		/// <summary>
		/// Remove captured OrderBy entries matching <paramref name="shouldRemove"/>. Used by
		/// <see cref="DistinctBuilder"/> to drop entries that don't survive a <c>Distinct</c>
		/// projection, so downstream eager-load strategies don't try to use them.
		/// </summary>
		internal void RemoveOrderByEntries(Func<Expression, bool> shouldRemove)
		{
			if (_currentOrderBy is null || _currentOrderBy.Count == 0)
				return;

			_currentOrderBy.RemoveAll(item => shouldRemove(item.expr));

			if (_currentOrderBy.Count == 0)
				_currentOrderBy = null;
		}

		/// <summary>
		/// Save the current OrderBy state and clear it so an independent sub-sequence build (subquery,
		/// set-operation side, join inner, SelectMany collection, a lazily built CTE body) cannot pollute the outer state.
		/// Caller disposes the returned scope to restore; a joined sequence then adds its own ordering
		/// through <see cref="AppendJoinedOrderBy"/>. With <paramref name="publishOnDispose"/> the state built inside the scope
		/// is put ahead of the restored one when the scope closes.
		/// </summary>
		internal IDisposable IsolateOrderBy(bool publishOnDispose = false)
		{
			var saved                     = _currentOrderBy;
			var savedDrop                 = _orderByDrop;
			var savedKept                 = _isOrderByKeptThroughGrouping;
			_currentOrderBy               = null;
			_orderByDrop                  = OrderByDrop.None;
			_isOrderByKeptThroughGrouping = false;
			_orderByScope                 = new IsolateOrderByScope(this, saved, savedDrop, savedKept, _orderByScope, publishOnDispose);
			return _orderByScope;
		}

		IsolateOrderByScope? _orderByScope;

		/// <summary>
		/// The innermost open <see cref="IsolateOrderBy"/> scope, for <see cref="IsWithinOrderByScope"/>.
		/// </summary>
		internal IDisposable? CurrentOrderByScope => _orderByScope;

		/// <summary>
		/// Whether the current OrderBy state was opened inside <paramref name="scope"/> or is that scope itself.
		/// </summary>
		internal bool IsWithinOrderByScope(IDisposable? scope)
		{
			var current = _orderByScope;

			while (current != null && !ReferenceEquals(current, scope))
				current = current.Parent;

			return scope == null || current != null;
		}

		/// <summary>
		/// Builds a sequence joined to the current one (a join inner side, a SelectMany collection) under
		/// <see cref="IsolateOrderBy"/>, returning the OrderBy state it captured for <see cref="AppendJoinedOrderBy"/>.
		/// </summary>
		internal BuildSequenceResult TryBuildJoinedSequence(BuildInfo buildInfo, out IReadOnlyList<(Expression expr, bool descending, Sql.NullsPosition nulls)>? orderBy)
		{
			using (IsolateOrderBy())
			{
				var result = TryBuildSequence(buildInfo);
				orderBy = _currentOrderBy;
				return result;
			}
		}

		/// <inheritdoc cref="TryBuildJoinedSequence"/>
		internal IBuildContext BuildJoinedSequence(BuildInfo buildInfo, out IReadOnlyList<(Expression expr, bool descending, Sql.NullsPosition nulls)>? orderBy)
		{
			using (IsolateOrderBy())
			{
				var context = BuildSequence(buildInfo);
				orderBy = _currentOrderBy;
				return context;
			}
		}

		/// <summary>
		/// Adds the OrderBy state captured while building a sequence joined to the current one (a join inner side,
		/// a SelectMany collection) under <see cref="IsolateOrderBy"/>. Joined rows are ordered by the current sequence
		/// first, or by the joined one first when <paramref name="joinedFirst"/> is set, as a right join enumerates it.
		/// </summary>
		internal void AppendJoinedOrderBy(IReadOnlyList<(Expression expr, bool descending, Sql.NullsPosition nulls)>? joined, bool joinedFirst)
		{
			if (joined is not { Count: > 0 })
				return;

			_currentOrderBy = _currentOrderBy is not { Count: > 0 } current
				? [.. joined]
				: joinedFirst
					? [.. joined, .. current]
					: [.. current, .. joined];
		}

		sealed class IsolateOrderByScope : IDisposable
		{
			readonly ExpressionBuilder                          _builder;
			readonly List<(Expression expr, bool descending, Sql.NullsPosition nulls)>? _saved;
			readonly OrderByDrop                                                        _savedDrop;
			readonly bool                                                               _savedKept;

			readonly bool                                                               _publishOnDispose;

			public IsolateOrderByScope? Parent { get; }

			public IsolateOrderByScope(ExpressionBuilder builder, List<(Expression expr, bool descending, Sql.NullsPosition nulls)>? saved, OrderByDrop savedDrop, bool savedKept, IsolateOrderByScope? parent, bool publishOnDispose)
			{
				_builder          = builder;
				_saved            = saved;
				_savedDrop        = savedDrop;
				_savedKept        = savedKept;
				Parent            = parent;
				_publishOnDispose = publishOnDispose;
			}

			public void Dispose()
			{
				var built     = _builder._currentOrderBy;
				var builtDrop = _builder._orderByDrop;
				var builtKept = _builder._isOrderByKeptThroughGrouping;

				_builder._orderByScope                 = Parent;
				_builder._currentOrderBy               = _saved;
				_builder._orderByDrop                  = _savedDrop;
				_builder._isOrderByKeptThroughGrouping = _savedKept;

				if (!_publishOnDispose)
					return;

				_builder.AppendJoinedOrderBy(built, joinedFirst: true);

				if (builtDrop != OrderByDrop.None)
					_builder._orderByDrop = builtDrop;

				if (builtKept)
					_builder.MarkOrderByKeptThroughGrouping();
			}
		}

		public bool ValidateSubqueries { get; }

		public bool CombinedCommandsRequested { get; set; }

		public readonly DataOptions DataOptions;

		public ExpressionBuilder(
			Query                             query,
			bool                              validateSubqueries,
			ExpressionTreeOptimizationContext optimizationContext,
			ParametersContext                 parametersContext,
			IDataContext                      dataContext,
			Expression                        expression,
			object?[]?                        parameterValues)
		{
			_query             = query;
			ValidateSubqueries = validateSubqueries;

			ParameterValues    = parameterValues;
			DataContext        = dataContext;
			DataOptions        = dataContext.Options;

			_memberTranslator = ((IInfrastructure<IServiceProvider>)dataContext).Instance.GetRequiredService<IMemberTranslator>();

			_buildVisitor = new ExpressionBuildVisitor(this);

			_globalModifier = TranslationModifier.Default.WithInlineParameters(dataContext.InlineParameters);

			if (DataOptions.DataContextOptions.MemberTranslators != null)
			{
				// register overriden translators first
				_memberTranslator = new CombinedMemberTranslator(DataOptions.DataContextOptions.MemberTranslators.Concat(new[] { _memberTranslator }));
			}

			_optimizationContext = optimizationContext;
			_parametersContext   = parametersContext;
			Expression           = expression;
		}

		#endregion

		#region Public Members

		public readonly IDataContext           DataContext;
		public readonly Expression             Expression;
		public readonly object?[]?             ParameterValues;

		public static readonly ParameterExpression QueryRunnerParam              = Expression.Parameter(typeof(IQueryRunner), "qr");
		public static readonly ParameterExpression DataReaderParam               = Expression.Parameter(typeof(DbDataReader), "rd");
		public static readonly ParameterExpression ParametersParam               = Expression.Parameter(typeof(object[]),     "ps");
		public static readonly ParameterExpression QueryExpressionContainerParam = Expression.Parameter(typeof(IQueryExpressions), "container");
		public static readonly ParameterExpression RowCounterParam               = Expression.Parameter(typeof(int),          "counter");

		// The data context's live schema. A step with a source in reach reads the source's instead (LINQ2DB0010):
		// a handle created before UseMappingSchema keeps the schema it was created under.
		public MappingSchema MappingSchema => DataContext.MappingSchema;

		/// <summary>
		/// The schema snapshot of the source <paramref name="expression"/> was built from: walks the source argument
		/// chain down to its <see cref="SqlQueryRootExpression"/>. <see langword="null"/> when there is no root.
		/// </summary>
		public static MappingSchema? TryGetRootMappingSchema(Expression? expression)
		{
			while (true)
			{
				switch (expression)
				{
					case SqlQueryRootExpression root:
						return root.MappingSchema;

					case MethodCallExpression mc:
						expression = mc.Object ?? (mc.Arguments.Count > 0 ? mc.Arguments[0] : null);
						break;

					case NewExpression { Arguments.Count: > 0 } ne:
						expression = ne.Arguments[0];
						break;

					case UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked or ExpressionType.Quote } unary:
						expression = unary.Operand;
						break;

					default:
						return null;
				}
			}
		}

		TranslationProviderFlags? _translationProviderFlags;
		// Cached per query so member translators don't allocate a TranslationProviderFlags on each ProviderFlags access.
		public TranslationProviderFlags TranslationProviderFlags => _translationProviderFlags ??= CreateTranslationProviderFlags();

		TranslationProviderFlags CreateTranslationProviderFlags()
		{
			// The interval capabilities are asked of the convert visitor rather than declared a second time,
			// because that is where the lowering lives. It runs long after this point - by then the read
			// expression is bound to its columns - so a translator that needs a client-side fallback has to
			// know here, while it can still decline to build the node.
			var convertVisitor = DataContext.GetSqlOptimizer(DataContext.Options).CreateConvertVisitor(false);

			return new TranslationProviderFlags(
				DataContext.SqlProviderFlags.DefaultNullsOrdering,
				DataContext.SqlProviderFlags.IsNullsOrderingSupported,
				convertVisitor.CanLowerIntervalDifference,
				convertVisitor.CanLowerIntervalPart,
				convertVisitor.CanLowerIntervalShift,
				convertVisitor.IntervalResolution,
				convertVisitor.CanMeasureDifferenceInTicks,
				convertVisitor.CanLowerTimeZoneConversion(SqlTimeZoneConversionKind.AttachZone),
				convertVisitor.CanLowerTimeZoneConversion(SqlTimeZoneConversionKind.ConvertZone),
				convertVisitor.CanLowerTimeZoneConversion(SqlTimeZoneConversionKind.ToWallTime),
				convertVisitor.RequiresConstantTimeZone,
				convertVisitor.CanLowerFixedOffsetConversion(SqlTimeZoneConversionKind.AttachZone),
				convertVisitor.CanLowerFixedOffsetConversion(SqlTimeZoneConversionKind.ConvertZone),
				convertVisitor.CanLowerFixedOffsetConversion(SqlTimeZoneConversionKind.ToWallTime));
		}

		#endregion

		#region Builder SQL

		public Query<T> Build<T>(ref IQueryExpressions expressions)
		{
			using var m = ActivityService.Start(ActivityID.Build);

			var sequence = BuildSequence(new BuildInfo((IBuildContext?)null, Expression, new SelectQuery()));

			using var mq = ActivityService.Start(ActivityID.BuildQuery);

			_query.Init(sequence);

			var param = Expression.Parameter(typeof(Query<T>), "info");

			List<Harvester>? harvesters = null;
			BuildQuery((Query<T>)_query, sequence, param, ref harvesters, []);

			if (_query.ErrorExpression == null)
			{
				CheckDataModificationSources(harvesters);

				var q = _query.QueryInfo;

				if (Tag?.Lines.Count > 0)
				{
					(q.Statement.Tag ??= new()).Lines.AddRange(Tag.Lines);
				}

				if (SqlQueryExtensions != null)
				{
					(q.Statement.SqlQueryExtensions ??= new()).AddRange(SqlQueryExtensions);
				}

				_query.SetHarvesters(harvesters);
				_query.CombinedCommandsRequested = CombinedCommandsRequested;
				_query.HasInsertOutputQuery      = HasInsertOutputQuery;

				expressions = FinalizeQueryCacheInformation((Query<T>)_query, harvesters);
			}

			return (Query<T>)_query;
		}

		bool                                                        _dataModificationCallsCollected;
		Dictionary<DataModificationIdentity, MethodCallExpression>? _dataModificationCalls;
		Dictionary<DataModificationIdentity, CteContext>?           _dataModificationCtes;
		Dictionary<MethodCallExpression, MethodCallExpression>?     _identifiedDataModificationCalls;

		/// <summary>
		/// The <c>InsertWithOutputQuery</c> calls of the query expression by identity, or <see langword="null"/> when there are none.
		/// </summary>
		Dictionary<DataModificationIdentity, MethodCallExpression>? DataModificationCalls
		{
			get
			{
				if (!_dataModificationCallsCollected)
				{
					_dataModificationCallsCollected = true;
					_dataModificationCalls          = CollectDataModificationCalls();
				}

				return _dataModificationCalls;
			}
		}

		/// <summary>
		/// Query contains a data-modifying CTE: its output must not be re-queried by eager loading.
		/// </summary>
		public bool HasInsertOutputQuery => DataModificationCalls != null;

		static bool IsInsertOutputQueryCall(Expression expression)
		{
			return expression is MethodCallExpression { Method.Name: nameof(LinqExtensions.InsertWithOutputQuery) } mc
				&& mc.Method.DeclaringType == typeof(LinqExtensions);
		}

		Dictionary<DataModificationIdentity, MethodCallExpression>? CollectDataModificationCalls()
		{
			if (Expression.Find(static e => IsInsertOutputQueryCall(e)) == null)
				return null;

			var calls = new List<MethodCallExpression>();

			Expression.Visit(calls, static (calls, e) =>
			{
				if (IsInsertOutputQueryCall(e))
					calls.Add((MethodCallExpression)e);
			});

			if (calls.Count == 0)
				return null;

			var lambdaParameters = new HashSet<ParameterExpression>();

			Expression.Visit(lambdaParameters, static (lambdaParameters, e) =>
			{
				if (e is LambdaExpression lambda)
					lambdaParameters.UnionWith(lambda.Parameters);
			});

			var result = new Dictionary<DataModificationIdentity, MethodCallExpression>();

			foreach (var call in calls)
			{
				if (IsCorrelated(call, lambdaParameters))
					throw new LinqToDBException(ErrorHelper.Error_OutputQuery_Correlated);

				var identified = IdentifyDataModificationCall(call);

				result.TryAdd(LinqExtensions.GetDataModificationIdentity(identified)!, identified);
			}

			return result;
		}

		// A parameter used inside the call but declared by a lambda outside it belongs to an enclosing query.
		static bool IsCorrelated(MethodCallExpression call, HashSet<ParameterExpression> lambdaParameters)
		{
			var used     = new HashSet<ParameterExpression>();
			var declared = new HashSet<ParameterExpression>();

			call.Visit((used, declared), static (ctx, e) =>
			{
				if (e is ParameterExpression parameter)
					ctx.used.Add(parameter);
				else if (e is LambdaExpression lambda)
					ctx.declared.UnionWith(lambda.Parameters);
			});

			used.ExceptWith(declared);

			return used.Overlaps(lambdaParameters);
		}

		/// <summary>
		/// Returns the identified form of an <c>InsertWithOutputQuery</c> call. Expose identifies every call; a call that
		/// reached the builder another way gets one identity per call node.
		/// </summary>
		internal MethodCallExpression IdentifyDataModificationCall(MethodCallExpression call)
		{
			if (LinqExtensions.GetDataModificationIdentity(call) != null)
				return call;

			_identifiedDataModificationCalls ??= new(Utils.ObjectReferenceEqualityComparer<MethodCallExpression>.Default);

			if (!_identifiedDataModificationCalls.TryGetValue(call, out var identified))
			{
				identified = LinqExtensions.IdentifyDataModificationCall(call, new DataModificationIdentity());
				_identifiedDataModificationCalls.Add(call, identified);
			}

			return identified;
		}

		internal void RegisterDataModificationCte(DataModificationIdentity identity, CteContext cteContext)
		{
			if (!(_dataModificationCtes ??= new()).TryAdd(identity, cteContext))
				throw new LinqToDBException(ErrorHelper.Error_OutputQuery_Duplicated);
		}

		/// <summary>
		/// Builds the CTE of every call the query did not translate (an unread output, a pruned member) and puts every
		/// data-modifying CTE into the WITH clause of the statement: each call runs once, whether or not it is read.
		/// </summary>
		void EnsureDataModificationSources(Query query)
		{
			if (DataModificationCalls is not { } calls)
				return;

			foreach (var pair in calls)
			{
				if (_dataModificationCtes == null || !_dataModificationCtes.ContainsKey(pair.Key))
					BuildSequence(new BuildInfo((IBuildContext?)null, pair.Value, new SelectQuery()));
			}

			if (_dataModificationCtes == null || query.QueryInfo is not { Statement: SqlStatementWithQueryBase statement })
				return;

			foreach (var cteContext in _dataModificationCtes.Values)
			{
				cteContext.InitQuery();

				statement.With ??= new SqlWithClause();

				if (!statement.With.Clauses.Contains(cteContext.CteClause))
					statement.With.Clauses.Add(cteContext.CteClause);
			}
		}

		/// <summary>
		/// Every call must have exactly one data-modifying source across the statements the query executes, including
		/// harvesters: none would skip the insert and two would run it twice.
		/// </summary>
		void CheckDataModificationSources(List<Harvester>? harvesters)
		{
			if (DataModificationCalls is not { } calls)
				return;

			var statements = new HashSet<SqlStatement>(Utils.ObjectReferenceEqualityComparer<SqlStatement>.Default);

			statements.Add(_query.QueryInfo.Statement);

			if (harvesters != null)
			{
				foreach (var harvester in harvesters)
					statements.UnionWith(harvester.GetStatements());
			}

			var counts = new Dictionary<object, int>();

			foreach (var statement in statements)
			{
				statement.VisitAll(counts, static (counts, e) =>
				{
					if (e is SqlDataModificationTable { Identity: { } identity })
						counts[identity] = counts.TryGetValue(identity, out var count) ? count + 1 : 1;
				});
			}

			foreach (var pair in counts)
			{
				if (pair.Value > 1 || pair.Key is not DataModificationIdentity known || !calls.ContainsKey(known))
					throw new LinqToDBException(ErrorHelper.Error_OutputQuery_Duplicated);
			}

			foreach (var identity in calls.Keys)
			{
				if (!counts.ContainsKey(identity))
					throw new LinqToDBException(ErrorHelper.Error_OutputQuery_NotTranslated);
			}
		}

		bool BuildQuery<T>(
			Query<T>             query,
			IBuildContext        sequence,
			ParameterExpression  queryParameter,
			ref List<Harvester>? harvesters,
			Expression[]         previousKeys)
		{
			// Track harvester start index so buffer materialization only processes
			// harvesters added at this BuildQuery level (not outer levels).
			var harvesterStartIndex = harvesters?.Count ?? 0;

			var expr = _buildVisitor.BuildExpression(sequence, new ContextRefExpression(typeof(T), sequence), buildPurpose: BuildPurpose.Expression, buildFlags: BuildFlags.ValueOfProjection);

			var finalized = FinalizeProjection<T>(sequence, expr, queryParameter, ref harvesters, previousKeys);

			var error = SequenceHelper.FindError(finalized);
			if (error != null)
			{
				query.ErrorExpression = error;
				return false;
			}

			// eager-load child, key and union queries re-enter BuildQuery with their own query: only the main one owns the inserts
			if (ReferenceEquals(query, _query))
				EnsureDataModificationSources(query);

			using (ActivityService.Start(ActivityID.FinalizeQuery))
			{
				if (!query.IsFinalized && _eagerLoadState?.QueryFinalizedRequested != true)
				{
					var queryInfo = query.QueryInfo;

					queryInfo.Statement = query.SqlOptimizer.Finalize(query.MappingSchema, queryInfo.Statement, query.DataOptions);

					if (queryInfo.Statement.SelectQuery != null)
					{
						if (!SqlProviderHelper.IsValidQuery(queryInfo.Statement, parentQuery: null, fakeJoin: null, columnSubqueryLevel: null, DataContext.SqlProviderFlags, out var errorMessage))
						{
							query.ErrorExpression = new SqlErrorExpression(Expression, errorMessage, Expression.Type);
							return false;
						}
					}

					// A row setter no lift took can still read a sub-query column that FinalizeSelect expanded away. A remote context
					// cannot serialize that column, so the SQL builder's refusal of the row setter is given here for both contexts.
					if (queryInfo.Statement is SqlUpdateStatement updateStatement)
					{
						foreach (var setter in updateStatement.Update.Items)
						{
							if (setter.Expression is SqlColumn { Parent: { } parent } column
								&& !parent.Select.Columns.Contains(column)
								&& SqlProviderHelper.GetUnsupportedRowSetterError(setter, DataContext.SqlProviderFlags) is { } rowError)
							{
								query.ErrorExpression = new SqlErrorExpression(Expression, rowError, Expression.Type);
								return false;
							}
						}
					}
				}

				// Applying accessors to all found constants in mapping expression
				finalized = ParametersContext.ApplyAccessors(finalized);

				query.IsFinalized = true;

				var eagerLoadState = _eagerLoadState;
				_eagerLoadState    = null;

				if (eagerLoadState?.HasCteUnionQuery == true && eagerLoadState.CteUnionInfo != null && harvesters != null)
				{
					SetRunQueryWithCteUnion(query, sequence, finalized, harvesters, harvesterStartIndex, queryParameter, eagerLoadState.CteUnionInfo);
				}
				else if (eagerLoadState?.HasKeyedQueryHarvesters == true && harvesters != null)
				{
					SetRunQueryWithKeyedQueryBuffer(query, sequence, finalized, harvesters, harvesterStartIndex);
				}
				else
				{
					sequence.SetRunQuery(query, finalized);
				}

				FinalizeQueryCacheInformation(query, harvesters);
			}

			return true;
		}

		IQueryExpressions FinalizeQueryCacheInformation<T>(Query<T> query, List<Harvester>? harvesters)
		{
			List<SqlParameter>? builtParameters = null;
			List<SqlValue>?     builtValues     = null;

			if (ParametersContext.CacheManager.HasParameters || ParametersContext.CacheManager.HasConstants)
			{
				var usedParameters = new HashSet<SqlParameter>();
				var usedValues     = new HashSet<SqlValue>();

				QueryHelper.CollectParametersAndValues(query.QueryInfo.Statement, usedParameters, usedValues);

				if (harvesters?.Count > 0)
				{
					foreach (var harvester in harvesters)
					{
						harvester.GetUsedParametersAndValues(usedParameters, usedValues);
					}
				}

				builtParameters = usedParameters.ToList();
				builtValues     = usedValues.ToList();
			}

			ParametersContext.CacheManager.RegisterCteConstantsPattern();

			var (compareInfo, parameterAccessors, expressions) = ParametersContext.CacheManager.BuildQueryCacheCompareInfo(this, DataContext, ParametersContext.ParametersExpression, builtParameters, builtValues);
			
			query.ParameterAccessors = parameterAccessors;
			query.CompareInfo        = compareInfo;
			query.BuiltParameters    = builtParameters;

			return expressions;
		}

		Stack<Expression>? _recursiveBuildItems;

		internal void PushRecursive(Expression expression)
		{
			_recursiveBuildItems ??= new();
			_recursiveBuildItems.Push(expression);
		}

		internal void PopRecursive(Expression expression)
		{
			if (_recursiveBuildItems == null || _recursiveBuildItems.Count == 0 || !ReferenceEquals(expression, _recursiveBuildItems.Pop()))
				throw new InvalidOperationException("Wrong Push/Pop for Recursive Build");
		}

		internal bool IsUnderRecursiveBuild(Expression expression)
		{
			if (_recursiveBuildItems == null || _recursiveBuildItems.Count == 0)
				return false;

			if (!_recursiveBuildItems.Contains(expression, ExpressionEqualityComparer.Instance))
				return false;

			return true;
		}

		/// <summary>
		/// Used internally to avoid RecursiveCTE build failing
		/// </summary>
		internal bool IsRecursiveBuild => _recursiveBuildItems?.Count > 0;

		/// <summary>
		/// Contains information from which expression sequence were built. Used for Eager Loading.
		/// </summary>
		readonly Dictionary<IBuildContext, Expression> _sequenceExpressions = new();

		public Expression? GetSequenceExpression(IBuildContext sequence)
		{
			if (_sequenceExpressions.TryGetValue(sequence, out var expr))
				return expr;

			return sequence switch
			{
				SubQueryContext sc => GetSequenceExpression(sc.SubQuery),
				ScopeContext sc => GetSequenceExpression(sc.Context),
				_ => null,
			};
		}

		public void RegisterSequenceExpression(IBuildContext sequence, Expression expression)
		{
			if (!_sequenceExpressions.ContainsKey(sequence))
			{
				_sequenceExpressions[sequence] = expression;
			}
		}

		Expression UnwrapSequenceExpression(Expression expression)
		{
			var result = expression.Unwrap();

			if (result is SqlDefaultIfEmptyExpression defaultIfEmpty)
				result = UnwrapSequenceExpression(defaultIfEmpty.InnerExpression);

			if (result.NodeType is ExpressionType.Conditional)
			{
				var newResult = RemoveNullPropagation(result, forSearch: true);

				if (!ReferenceEquals(newResult, result))
					return UnwrapSequenceExpression(newResult);
			}

			return result;
		}

		Expression ExpandToRoot(Expression expression, BuildInfo buildInfo)
		{
			expression = UnwrapSequenceExpression(expression);
			Expression result;
			do
			{
				result = buildInfo.IsAggregation ? BuildAggregationRootExpression(expression) : BuildSubqueryExpression(expression);
				result = UnwrapSequenceExpression(result);

				if (ExpressionEqualityComparer.Instance.Equals(expression, result))
					break;

				expression = result;

			} while (true);

			return result;
		}

		public BuildSequenceResult TryBuildSequence(BuildInfo buildInfo)
		{
			using var m = ActivityService.Start(ActivityID.BuildSequence);

			using var outside = _buildVisitor.UsingOutsideProjectionValue();

			var originalExpression = buildInfo.Expression;

			var expanded = ExpandToRoot(buildInfo.Expression, buildInfo);

			if (!ReferenceEquals(expanded, originalExpression))
				buildInfo = new BuildInfo(buildInfo, expanded);

			if (!TryFindBuilder(buildInfo, out var builder))
				return BuildSequenceResult.NotSupported();

			using var mb = ActivityService.Start(ActivityID.BuildSequenceBuild);

			#if DEBUG

			var printer = new ExpressionPrinter();
			printer.Visit(buildInfo.Expression);

			System.Diagnostics.Debug.WriteLine($"Building {builder.GetType().Name} : {printer}");

			#endif

			var result = builder.BuildSequence(this, buildInfo);

			if (result.BuildContext != null)
			{
				RegisterSequenceExpression(result.BuildContext, originalExpression);
			}

			if (!result.IsSequence)
				return BuildSequenceResult.Error(originalExpression);

			return result;
		}

		public IBuildContext BuildSequence(BuildInfo buildInfo)
		{
			var buildResult = TryBuildSequence(buildInfo);
			if (buildResult.BuildContext == null)
			{
				var errorExpr = buildResult.ErrorExpression ?? buildInfo.Expression;

				if (errorExpr is SqlErrorExpression error)
					throw error.CreateException();

				throw SqlErrorExpression.CreateException(errorExpr, buildResult.AdditionalDetails);
			}

			return buildResult.BuildContext;
		}

		public bool IsSequence(IBuildContext? parent, Expression expression)
		{
			using var query = QueryPool.Allocate();
			return IsSequence(new BuildInfo(parent, expression, query.Value));
		}

		public bool IsSequence(BuildInfo buildInfo)
		{
			var originalExpression = buildInfo.Expression;

			buildInfo.Expression = ExpandToRoot(originalExpression, buildInfo);

			if (!TryFindBuilder(buildInfo, out var builder))
				return false;
			
			return builder.IsSequence(this, buildInfo);
		}

		#endregion

		#region ConvertExpression

		public Expression ConvertExpressionTree(Expression expression)
		{
			var expr = ExposeExpression(expression, DataContext, _optimizationContext, ParameterValues, optimizeConditions:false, compactBinary:true);

			return expr;
		}

		#endregion

		#region ExposeExpression

		static readonly ObjectPool<ExposeExpressionVisitor> _exposeVisitorPool = new(() => new ExposeExpressionVisitor(), v => v.Cleanup(), 100);

		public static Expression ExposeExpression(Expression expression, IDataContext dataContext, ExpressionTreeOptimizationContext optimizationContext, object?[]? parameterValues, bool optimizeConditions, bool compactBinary)
		{
			return ExposeExpression(expression, dataContext, optimizationContext, parameterValues, optimizeConditions, compactBinary, out _);
		}

		/// <summary>
		/// Same as the overload without <paramref name="materializedArgumentSlots"/>, additionally reporting which
		/// <paramref name="parameterValues"/> slots this pass baked into the returned tree. A caller that caches
		/// the result needs them in its key, and cannot derive them beforehand: expansion runs recursively, so a
		/// dependent position can appear only after several rewrites.
		/// </summary>
		public static Expression ExposeExpression(Expression expression, IDataContext dataContext, ExpressionTreeOptimizationContext optimizationContext, object?[]? parameterValues, bool optimizeConditions, bool compactBinary, out int[] materializedArgumentSlots)
		{
			using var visitor = _exposeVisitorPool.Allocate();

			var result = visitor.Value.ExposeExpression(dataContext, optimizationContext, parameterValues, expression, optimizeConditions, compactBinary, isSingleConvert: false);

			materializedArgumentSlots = visitor.Value.MaterializedArgumentSlots;

			return result;
		}

		#endregion

		#region OptimizeExpression

		public static readonly ILookup<string, MethodInfo> EnumerableMethods = 
			typeof(Enumerable).GetMethods().ToLookup(m => m.Name, StringComparer.Ordinal);

		#endregion

		#region ConvertElementAt

		#endregion

		#region Set Context Helpers

		Dictionary<int, int>? _generatedSetIds;

		public int GenerateSetId(int sourceId)
		{
			_generatedSetIds ??= new ();

			if (_generatedSetIds.TryGetValue(sourceId, out var setId))
				return setId;

			setId = _generatedSetIds.Count;
			_generatedSetIds.Add(sourceId, setId);
			return setId;
		}

		#endregion

		#region Helpers

#if DEBUG
		int _contextCounter;

		public int GenerateContextId()
		{
			var nextId = ++_contextCounter;
			return nextId;
		}
#endif

		/// <summary>
		/// Gets Expression.Equal if <paramref name="left"/> and <paramref name="right"/> expression types are not same
		/// <paramref name="right"/> would be converted to <paramref name="left"/>
		/// </summary>
		/// <param name="mappingSchema"></param>
		/// <param name="left"></param>
		/// <param name="right"></param>
		/// <returns></returns>
		public static BinaryExpression Equal(MappingSchema mappingSchema, Expression left, Expression right)
		{
			var leftType  = left.Type;
			leftType = leftType.UnwrapNullableType();
			var rightType = right.Type;
			rightType = rightType.UnwrapNullableType();

			if (leftType != rightType)
			{
				if (rightType.CanConvertTo(leftType))
					right = Expression.Convert(right, leftType);
				else if (leftType.CanConvertTo(rightType))
					left = Expression.Convert(left, rightType);
				else
				{
					var (_, rightConvert, _) = ConvertBuilder.GetConverter(mappingSchema, rightType, leftType);
					var (_, leftConvert, _)  = ConvertBuilder.GetConverter(mappingSchema, leftType, rightType);

					var leftIsPrimitive  = leftType.IsPrimitive;
					var rightIsPrimitive = rightType.IsPrimitive;

					if (leftIsPrimitive && !rightIsPrimitive && rightConvert != null)
						right = rightConvert.GetBody(right);
					else if (!leftIsPrimitive && rightIsPrimitive && leftConvert != null)
						left = leftConvert.GetBody(left);
					else if (rightConvert != null)
						right = rightConvert.GetBody(right);
					else if (leftConvert != null)
						left = leftConvert.GetBody(left);
				}
			}

			if (left.Type != right.Type)
			{
				if (left.Type.IsNullableType)
					right = Expression.Convert(right, left.Type);
				else
					left = Expression.Convert(left, right.Type);
			}

			return Expression.Equal(left, right);
		}

		public object? EvaluateExpression(Expression? expression)
		{
			return EvaluationHelper.EvaluateExpression(expression, DataContext, ParameterValues);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public T? EvaluateExpression<T>(Expression? expr)
			where T : class
		{
			return EvaluateExpression(expr) as T;
		}

		#endregion

		#region IExpressionEvaluator

		public bool CanBeEvaluated(Expression expression)
		{
			return CanBeEvaluatedOnClient(expression);
		}

		public object? Evaluate(Expression expression)
		{
			return EvaluateExpression(expression);
		}

		#endregion
	}
}
