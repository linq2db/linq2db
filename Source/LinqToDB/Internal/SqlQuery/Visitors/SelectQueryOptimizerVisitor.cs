using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Linq.Builder;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.SqlQuery.Visitors
{
	public sealed class SelectQueryOptimizerVisitor : SqlQueryVisitor
	{
		SqlProviderFlags  _providerFlags     = default!;
		DataOptions       _dataOptions       = default!;
		EvaluationContext _evaluationContext = default!;
		IQueryElement     _root              = default!;
		IQueryElement     _rootElement       = default!;
		IQueryElement[]   _dependencies      = default!;
		MappingSchema     _mappingSchema     = default!;
		SelectQuery?      _correcting;
		int               _version;
		bool              _removeWeakJoins;

		SelectQuery?     _parentSelect;
		SqlSetOperator?  _currentSetOperator;
		bool             _isExpression;
		SelectQuery?     _applySelect;
		SqlJoinedTable?  _applyJoin;
		int              _applyDepth;
		SelectQuery?     _outerApplySelect;
		SelectQuery?     _inSubquery;
		CteClause?       _recursiveCteClause;
		CteClause?       _currentCteClause;
		SelectQuery?     _updateQuery;
		ISqlTableSource? _updateTable;
		bool             _isColumnsOptimized;

		HashSet<SelectQuery>? _dedupQueries;

		// Correction-walk scoping for the query whose fixpoint loop is running (#5738).
		bool                                                        _hasAncestorReferences;
		SelectQuery?                                                _loopQuery;
		SelectQuery?                                                _columnsParent;
		HashSet<ISqlTableSource>?                                   _loopSources;
		HashSet<IQueryElement>?                                     _pulledUp;
		HashSet<IQueryElement>?                                     _skipInCorrection;
		readonly List<(ISqlTableSource? Owner, SelectQuery? Level)> _pendingReplacements = new();

		readonly SqlQueryColumnNestingCorrector _columnNestingCorrector      = new();
		readonly SqlQueryOrderByOptimizer       _orderByOptimizer            = new();
		readonly MovingComplexityVisitor        _movingComplexityVisitor     = new();
		readonly SqlExpressionOptimizerVisitor  _expressionOptimizerVisitor  = new(true);
		readonly MovingOuterPredicateVisitor    _movingOuterPredicateVisitor = new();
		readonly SqlQueryColumnOptimizerVisitor _columnOptimizerVisitor      = new();

		public SelectQueryOptimizerVisitor() : base(VisitMode.Modify, null)
		{
		}

#if BUGCHECK
		// ---- Test diagnostics — Release builds don't see these. ----

		/// <summary>Whole-tree expression passes reached at the top of a root or CTE-body query in the first fixpoint iteration.</summary>
		public int FirstIterationPassesReached { get; private set; }

		/// <summary>Whole-tree expression passes reached at the top of a root or CTE-body query in a later fixpoint iteration.</summary>
		public int LaterIterationPassesReached { get; private set; }

		/// <summary>Whole-tree expression passes actually run at the top of a root or CTE-body query in the first fixpoint iteration.</summary>
		public int FirstIterationPassesExecuted { get; private set; }

		/// <summary>Whole-tree expression passes actually run at the top of a root or CTE-body query in a later fixpoint iteration.</summary>
		public int LaterIterationPassesExecuted { get; private set; }

		/// <summary>Reference-correction walks run.</summary>
		public int CorrectionWalks { get; private set; }

		/// <summary>Reference-correction walks that skipped the parts pulled up into the looping query.</summary>
		public int ScopedCorrectionWalks { get; private set; }
#endif

		public IQueryElement Optimize(
			IQueryElement          root,
			IQueryElement          rootElement,
			SqlProviderFlags       providerFlags,
			bool                   removeWeakJoins,
			DataOptions            dataOptions,
			MappingSchema          mappingSchema,
			EvaluationContext      evaluationContext,
			params IQueryElement[] dependencies)
		{
#if DEBUG
			if (root.ElementType == QueryElementType.SelectStatement)
			{

			}
#endif

			_providerFlags      = providerFlags;
			_removeWeakJoins    = removeWeakJoins;
			_dataOptions        = dataOptions;
			_mappingSchema      = mappingSchema;
			_evaluationContext  = evaluationContext;
			_root               = root;
			_rootElement        = rootElement;
			_dependencies       = dependencies;
			_parentSelect       = default!;
			_applySelect        = default!;
			_applyJoin          = null;
			_applyDepth         = 0;
			_outerApplySelect   = null;
			_dedupQueries       = null;
			_inSubquery         = default!;
			_updateQuery        = default!;
			_updateTable        = default!;
			_isExpression       = false;
			_isColumnsOptimized = false;

#if BUGCHECK
			FirstIterationPassesReached  = 0;
			LaterIterationPassesReached  = 0;
			FirstIterationPassesExecuted = 0;
			LaterIterationPassesExecuted = 0;
			CorrectionWalks              = 0;
			ScopedCorrectionWalks        = 0;
#endif

			// OUTER APPLY Queries usually may have wrong nesting in WHERE clause.
			// Making it consistent in LINQ Translator is bad for performance and it is hard to implement task.
			// Function also detects that optimizations is needed
			//
			if (CorrectColumnsNesting())
			{
				_isColumnsOptimized = false;
				var isJoinsUnnested = false;
				do
				{
					var continueOptimization = false;

					ProcessElement(_root);

					_root               = _columnOptimizerVisitor.OptimizeColumns(_root, _mappingSchema);

					if (!_isColumnsOptimized)
					{
						continueOptimization = true;
						_isColumnsOptimized = true;
					}

					continueOptimization = continueOptimization || _columnOptimizerVisitor.IsOptimized;

					if (!isJoinsUnnested)
					{
						if (JoinsOptimizer.UnnestJoins(_root))
							continueOptimization = true;
						isJoinsUnnested = true;
					}

					_orderByOptimizer.OptimizeOrderBy(_root, _providerFlags, _columnNestingCorrector);

					continueOptimization = continueOptimization || _orderByOptimizer.IsOptimized;

					if (!continueOptimization)
						break;

				} while (true);

				// convert remaining nested joins to subqueries
				if (!_providerFlags.IsNestedJoinsSupported)
					_root = JoinsOptimizer.UndoNestedJoins(_root, _columnNestingCorrector, _columnOptimizerVisitor, _mappingSchema);

				if (_providerFlags.IsAccessBuggyLeftJoinConstantNullability)
					GuardAccessOuterJoinedConstantsInTree(_root);
			}

			return _root;
		}

		bool CorrectColumnsNesting()
		{
			_columnNestingCorrector.CorrectColumnNesting(_root);

			_hasAncestorReferences = _columnNestingCorrector.HasAncestorReference;

			return _columnNestingCorrector.HasSelectQuery;
		}

		public override void Cleanup()
		{
			base.Cleanup();

			_providerFlags      = default!;
			_dataOptions        = default!;
			_mappingSchema      = default!;
			_evaluationContext  = default!;
			_root               = default!;
			_rootElement        = default!;
			_dependencies       = default!;
			_parentSelect       = default!;
			_applySelect        = default!;
			_applyJoin          = null;
			_applyDepth         = 0;
			_outerApplySelect   = null;
			_dedupQueries       = null;
			_isExpression       = false;
			_version            = default;
			_recursiveCteClause = null;
			_currentCteClause   = null;
			_updateQuery        = default;
			_updateTable        = default;
			_isColumnsOptimized = false;
			_correcting         = null;
			_currentSetOperator = null;
			_inSubquery         = null;
			_removeWeakJoins    = false;
			_loopQuery          = null;
			_columnsParent      = null;
			_loopSources        = null;
			_pulledUp           = null;
			_skipInCorrection   = null;

			_hasAncestorReferences = false;
			_pendingReplacements.Clear();

#if BUGCHECK
			FirstIterationPassesReached  = 0;
			LaterIterationPassesReached  = 0;
			FirstIterationPassesExecuted = 0;
			LaterIterationPassesExecuted = 0;
			CorrectionWalks              = 0;
			ScopedCorrectionWalks        = 0;
#endif

			_columnNestingCorrector.Cleanup();
			_orderByOptimizer.Cleanup();
			_columnOptimizerVisitor.Cleanup();
			_movingComplexityVisitor.Cleanup();
			_expressionOptimizerVisitor.Cleanup();
			_movingOuterPredicateVisitor.Cleanup();
		}

		public override IQueryElement NotifyReplaced(IQueryElement newElement, IQueryElement oldElement)
		{
			var owner = oldElement switch
			{
				SqlColumn column => column.Parent,
				SqlField  field  => field.Table,
				_                => null,
			};

			_pendingReplacements.Add((owner, _columnsParent ?? _loopQuery));

			++_version;
			return base.NotifyReplaced(newElement, oldElement);
		}

		protected internal override IQueryElement VisitSqlJoinedTable(SqlJoinedTable element)
		{
			if (IsSkippedInCorrection(element))
				return element;

			var saveQuery      = _applySelect;
			var saveApplyJoin  = _applyJoin;
			var saveOuterApply = _outerApplySelect;
			var isApply        = element.JoinType is JoinType.CrossApply or JoinType.OuterApply or JoinType.FullApply or JoinType.RightApply;

			_applySelect = element.JoinType switch
			{
				JoinType.CrossApply or JoinType.OuterApply => element.Table.Source as SelectQuery,
				_ => null,
			};
			_applyJoin = _applySelect != null ? element : null;

			if (isApply)
			{
				if (_applyDepth == 0)
					_outerApplySelect = element.Table.Source as SelectQuery;

				_applyDepth++;
			}

			var newElement = base.VisitSqlJoinedTable(element);

			if (isApply)
				_applyDepth--;

			_outerApplySelect = saveOuterApply;
			_applySelect      = saveQuery;
			_applyJoin        = saveApplyJoin;

			return newElement;
		}

		protected internal override IQueryElement VisitSqlQuery(SelectQuery selectQuery)
		{
			// simplify select query expression
			if (_correcting == null
				&& _isExpression
				&& selectQuery is
				{
					HasNoTables: true,
					IsSingleColumn: true,
					HasSetOperators: false,
					Where.SearchCondition.IsTrue: true,
					HasGroupBy: false,
					HasHaving: false,
					Select.HasModifier: false,
					DoNotRemove: false,
					Select.Columns: [{ Expression: not SqlRowExpression and var columnExpression }, ..],
				})
			{
				return Visit(columnExpression);
			}

			var saveSetOperatorCount  = selectQuery.HasSetOperators ? selectQuery.SetOperators.Count : 0;
			var saveParent            = _parentSelect;

			_parentSelect      = selectQuery;

			if (saveParent == null)
			{
#if DEBUG
				var before = selectQuery.ToDebugString();
#endif
#if BUGCHECK
				if (_isColumnsOptimized)
					LaterIterationPassesReached++;
				else
					FirstIterationPassesReached++;
#endif
				// Only in the first fixpoint iteration: a later one starts from a tree the previous closing pass optimized,
				// and the rewrites since (columns, joins, ORDER BY, set-operator re-entry) were measured to leave this pass
				// nothing to change (#5911).
				if (!_isColumnsOptimized)
				{
#if BUGCHECK
					// Re-checks the guard's flag on purpose: with the guard removed, later-iteration passes land here.
					if (_isColumnsOptimized)
						LaterIterationPassesExecuted++;
					else
						FirstIterationPassesExecuted++;
#endif
					_expressionOptimizerVisitor.Optimize(_evaluationContext, NullabilityContext.GetContext(selectQuery), _dataOptions, _mappingSchema, selectQuery, visitQueries: true, reducePredicates: false);
				}
			}

			var newQuery = (SelectQuery)base.VisitSqlQuery(selectQuery);

			if (_correcting == null)
			{
				_parentSelect = selectQuery;

				if (saveParent != null)
				{
					// the replaced columns belong to this query, so their references live in the parent
					_columnsParent = saveParent;
					OptimizeColumns(selectQuery);
					_columnsParent = null;
				}

				List<SelectQuery>? doNotRemoveQueries = null;

				var saveLoopQuery   = _loopQuery;
				var saveLoopSources = _loopSources;
				var savePulledUp    = _pulledUp;

				_loopQuery   = selectQuery;
				_loopSources = _hasAncestorReferences ? null : CollectLoopSources(selectQuery);
				_pulledUp    = null;

				do
				{
					var currentVersion = _version;
					var isModified     = false;

					if (OptimizeSubQueries(selectQuery, doNotRemoveQueries))
					{
						isModified = true;
					}

					if (OptimizeJoins(selectQuery, ref doNotRemoveQueries))
					{
						isModified = true;
						EnsureReferencesCorrected(selectQuery);
					}

					if (ResolveWeakJoins(selectQuery))
					{
						isModified = true;
						EnsureReferencesCorrected(selectQuery);
					}

					if (OptimizeJoinSubQueries(selectQuery))
					{
						isModified = true;
						EnsureReferencesCorrected(selectQuery);
					}

					if (CorrectRecursiveCteJoins(selectQuery))
					{
						isModified = true;
						EnsureReferencesCorrected(selectQuery);
					}

					if (CorrectLeftJoins(selectQuery))
					{
						isModified = true;
					}

					if (CorrectMultiTables(selectQuery))
					{
						isModified = true;
					}

					if (!_providerFlags.IsComplexJoinConditionSupported && OptimizeJoinConditions(selectQuery))
					{
						isModified = true;
					}

					if (FinalizeAndValidateInternal(selectQuery))
					{
						isModified = true;
					}

					if (currentVersion != _version)
					{
						isModified = true;
						EnsureReferencesCorrected(selectQuery);
					}

					if (!isModified)
					{
						break;
					}

				} while (true);

				_loopQuery   = saveLoopQuery;
				_loopSources = saveLoopSources;
				_pulledUp    = savePulledUp;

				if (saveParent == null)
				{
					// do expression optimization again
#if DEBUG
					var before = selectQuery.ToDebugString();
#endif
					CorrectEmptyInnerJoinsRecursive(selectQuery);

					_expressionOptimizerVisitor.Optimize(
						_evaluationContext,
						NullabilityContext.GetContext(selectQuery),
						_dataOptions,
						_mappingSchema,
						selectQuery,
						visitQueries: true,
						reducePredicates: false
					);
				}

				if (saveSetOperatorCount != (selectQuery.HasSetOperators ? selectQuery.SetOperators.Count : 0))
				{
					// Do it again. Appended new SetOperators. For ensuring how it works check CteTests
					//
					newQuery = (SelectQuery)VisitSqlQuery(selectQuery);
				}

				_parentSelect = saveParent;
			}

			return newQuery;
		}

		protected internal override IQueryElement VisitSqlSetOperator(SqlSetOperator element)
		{
			var saveCurrent = _currentSetOperator;
			var saveIsExpression = _isExpression;

			_currentSetOperator = element;
			_isExpression = false;

			var newElement = base.VisitSqlSetOperator(element);

			_currentSetOperator = saveCurrent;
			_isExpression = saveIsExpression;

			return newElement;
		}

		protected internal override IQueryElement VisitSqlTableSource(SqlTableSource element)
		{
			if (IsSkippedInCorrection(element))
				return element;

			var saveCurrent      = _currentSetOperator;
			var saveIsExpression = _isExpression;

			_currentSetOperator = null;
			_isExpression = false;

			var newElement = base.VisitSqlTableSource(element);

			_currentSetOperator = saveCurrent;
			_isExpression = saveIsExpression;

			return newElement;
		}

		protected internal override IQueryElement VisitInSubQueryPredicate(SqlPredicate.InSubQuery predicate)
		{
			var saveInsubquery = _inSubquery;
			var saveIsExpression = _isExpression;

			_inSubquery = predicate.SubQuery;
			_isExpression = false;

			var newNode = base.VisitInSubQueryPredicate(predicate);
			_inSubquery = saveInsubquery;

			_isExpression = saveIsExpression;

			return newNode;
		}

		protected internal override IQueryElement VisitSqlOrderByClause(SqlOrderByClause element)
		{
			var saveIsExpression = _isExpression;

			_isExpression = true;
			var newElement = (SqlOrderByClause)base.VisitSqlOrderByClause(element);
			_isExpression = saveIsExpression;

			for (int i = newElement.Items.Count - 1; i >= 0; i--)
			{
				var item = newElement.Items[i];
				if (QueryHelper.IsConstantFast(item.Expression))
					newElement.Items.RemoveAt(i);
			}

			return newElement;
		}

		protected internal override IQueryElement VisitSqlGroupByClause(SqlGroupByClause element)
		{
			var saveIsExpression = _isExpression;

			_isExpression = true;
			var newElement = (SqlGroupByClause)base.VisitSqlGroupByClause(element);
			_isExpression = saveIsExpression;

			return newElement;
		}

		protected internal override IQueryElement VisitSqlUpdateStatement(SqlUpdateStatement element)
		{
			_updateQuery = element.SelectQuery;
			_updateTable = element.Update.Table as ISqlTableSource ?? element.Update.TableSource;
			var result = base.VisitSqlUpdateStatement(element);
			_updateQuery = null;
			_updateTable = null;
			return result;
		}

		protected internal override IQueryElement VisitSqlInsertOrUpdateStatement(SqlInsertOrUpdateStatement element)
		{
			_updateQuery = element.SelectQuery;
			_updateTable = element.Update.Table as ISqlTableSource ?? element.Update.TableSource;
			var result = base.VisitSqlInsertOrUpdateStatement(element);
			_updateQuery = null;
			return result;
		}

		protected internal override IQueryElement VisitSqlNullabilityExpression(SqlNullabilityExpression element)
		{
			var sqlExpression = Visit(element.SqlExpression);
			if (sqlExpression is SelectQuery { GroupBy.IsEmpty: true } selectQuery)
			{
				var nullabilityContext = NullabilityContext.GetContext(selectQuery);
				if (selectQuery.Select.Columns.TrueForAll(c => QueryHelper.ContainsAggregationFunction(c.Expression) && !c.Expression.CanBeNullable(nullabilityContext)))
				{
					return sqlExpression;
				}
			}

			element.Modify((ISqlExpression)sqlExpression);

			return element;
		}

		/// <summary>
		/// Dispatcher for the three independent set-operator flattening transformations. Each sub-
		/// transformation is idempotent on its own, so we can OR their "modified" flags — the outer
		/// <see cref="FinalizeAndValidateInternal"/> loop re-runs us until nothing changes.
		/// </summary>
		bool OptimizeUnions(SelectQuery selectQuery)
		{
			var isModified = false;

			if (TryLiftSetOperatorsFromSoleFromSubquery(selectQuery))
				isModified = true;

			if (!selectQuery.HasSetOperators)
				return isModified;

			if (TryCoalescePeerSetOperators(selectQuery))
				isModified = true;

			if (TryLiftSetOperatorsFromOperandFromSubquery(selectQuery))
				isModified = true;

			return isModified;
		}

		/// <summary>
		/// Pattern: <c>SELECT ... FROM (A op B op C) x</c> where the outer query is a thin projection
		/// with no barrier clauses. Promotes the subquery's set operators into the outer query so
		/// the extra wrapping select is eliminated.
		/// <para>
		/// Safety: requires (a) no barrier clauses (WHERE / GROUP BY / HAVING / modifiers) on the
		/// outer, (b) no ORDER BY when the outer has no set operators of its own, (c) operator-
		/// compatibility with the surrounding set context (<see cref="_currentSetOperator"/>), and
		/// (d) all of the subquery's operators sharing a single operation. Associativity of
		/// compatible set operations (<c>A op B op C</c>) guarantees that promoting the legs does
		/// not change the result — the operator joining the last lifted leg with the outer's
		/// existing first operator (if any) is <c>operation</c> by construction.
		/// </para>
		/// </summary>
		bool TryLiftSetOperatorsFromSoleFromSubquery(SelectQuery selectQuery)
		{
			// A join on the sole FROM table references the subquery's columns; lifting the set
			// operators here would orphan that reference (the hazard #5625 guards in IsMovingUpValid).
			if (selectQuery.From.Tables is not [{ Source: SelectQuery { HasSetOperators: true } mainSubquery, HasJoins: false }])
				return false;

			if (HasSetOperatorBarrier(selectQuery))
				return false;

			// ORDER BY and enclosing set-operator compatibility only matter when the lifted legs
			// become direct peers of the outer chain. If selectQuery already has its own set
			// operators, the lifted legs are absorbed into that internal chain and the enclosing
			// operator relationship is unchanged.
			if (!selectQuery.HasSetOperators)
			{
				if (selectQuery.HasOrderBy)
					return false;

				if (_currentSetOperator != null
					&& _currentSetOperator.Operation != mainSubquery.SetOperators[0].Operation)
				{
					return false;
				}
			}

			var operation = selectQuery.HasSetOperators
				? selectQuery.SetOperators[0].Operation
				: mainSubquery.SetOperators[0].Operation;

			// UnionAll can widen mainSubquery's legs by synthesising constant columns for outer
			// positions that don't project a mainSubquery column (TryReorderSetColumns handles it
			// and bails gracefully if a non-constant is missing). Other set operations need strict
			// column alignment because every position is significant.
			if (operation != SetOperation.UnionAll
				&& mainSubquery.Select.Columns.Count != selectQuery.Select.Columns.Count)
			{
				return false;
			}

			if (!TryBuildOuterColumnIndexes(selectQuery.Select.Columns, out var newIndexes))
				return false;

			if (!mainSubquery.SetOperators.TrueForAll(so => so.Operation == operation))
				return false;

			if (!TryReorderSetColumns(newIndexes, mainSubquery, operation, AllowDerivedSetColumns(mainSubquery)))
				return false;

			selectQuery.SetOperators.InsertRange(0, mainSubquery.SetOperators);
			mainSubquery.SetOperators.Clear();

			for (var i = 0; i < selectQuery.Select.Columns.Count; i++)
			{
				selectQuery.Select.Columns[i].Expression = mainSubquery.Select.Columns[i];
			}

			return true;
		}

		/// <summary>
		/// Pattern: <c>A op (B op C)</c> where the right-hand operand itself has set operators
		/// using the same operation. Flattens to <c>A op B op C</c>.
		/// <para>
		/// No barrier check is needed here because we do not collapse the operand's body — the
		/// operand's <see cref="SelectQuery"/> (with any WHERE / GROUP BY etc.) remains as the
		/// first leg of the flattened chain; only its trailing <see cref="SelectQuery.SetOperators"/>
		/// are moved up as siblings.
		/// </para>
		/// </summary>
		static bool TryCoalescePeerSetOperators(SelectQuery selectQuery)
		{
			var isModified = false;

			for (var index = 0; index < selectQuery.SetOperators.Count; index++)
			{
				var setOperator = selectQuery.SetOperators[index];

				if (!setOperator.SelectQuery.HasSetOperators)
					continue;

				if (!setOperator.SelectQuery.SetOperators.TrueForAll(so => so.Operation == setOperator.Operation))
					continue;

				selectQuery.SetOperators.InsertRange(index + 1, setOperator.SelectQuery.SetOperators);
				setOperator.SelectQuery.SetOperators.Clear();
				--index;
				isModified = true;
			}

			return isModified;
		}

		/// <summary>
		/// Pattern: <c>A op (SELECT ... FROM (B op C) x)</c> — an operand is a thin projection over
		/// a set-operation subquery. Lifts the inner set operators up to the outer chain, after
		/// reordering their columns to match the operand's projection.
		/// <para>
		/// Safety: the operand's body must have no barrier clauses (otherwise dropping the wrapper
		/// would change semantics), its sub-operators must all share a single operation matching
		/// the surrounding operator, and for non-UnionAll operations the column widths must agree
		/// (UnionAll can synthesise constants for missing columns; other operations cannot, because
		/// every column is significant for INTERSECT/EXCEPT/UNION).
		/// </para>
		/// </summary>
		bool TryLiftSetOperatorsFromOperandFromSubquery(SelectQuery selectQuery)
		{
			var isModified = false;

			for (var index = 0; index < selectQuery.SetOperators.Count; index++)
			{
				var setOperator = selectQuery.SetOperators[index];

				if (setOperator.SelectQuery.From.Tables is not [{ Source: SelectQuery { HasSetOperators: true } subQuery }])
					continue;

				if (HasSetOperatorBarrier(setOperator.SelectQuery))
					continue;

				if (!subQuery.SetOperators.TrueForAll(so => so.Operation == setOperator.Operation))
					continue;

				if (setOperator.Operation != SetOperation.UnionAll
					&& subQuery.Select.Columns.Count != selectQuery.Select.Columns.Count)
				{
					continue;
				}

				if (!TryBuildOuterColumnIndexes(setOperator.SelectQuery.Select.Columns, out var newIndexes))
					continue;

				if (!TryReorderSetColumns(newIndexes, subQuery, setOperator.Operation, AllowDerivedSetColumns(subQuery)))
					continue;

				setOperator.Modify(subQuery);
				selectQuery.SetOperators.InsertRange(index + 1, subQuery.SetOperators);
				subQuery.SetOperators.Clear();
				--index;

				isModified = true;
			}

			return isModified;
		}

		/// <summary>
		/// Returns <see langword="true" /> when the query has clauses (WHERE, GROUP BY, HAVING, DISTINCT/TOP)
		/// that apply to the entire result set and would break semantics if set operators
		/// were flattened through it.
		/// </summary>
		static bool HasSetOperatorBarrier(SelectQuery query)
		{
			return query.HasWhere || query.HasGroupBy || query.HasHaving || query.Select.HasModifier;
		}

		/// <summary>
		/// Builds a map from each outer column's <see cref="SqlColumn.Expression"/> to its position
		/// in <paramref name="outerColumns"/>. Returns <see langword="false"/> (and a <see langword="null"/> map) when two
		/// outer columns share the same underlying expression - flattening would silently collapse
		/// them, so the caller must bail out instead.
		/// </summary>
		static bool TryBuildOuterColumnIndexes(
			IReadOnlyList<SqlColumn> outerColumns,
			[NotNullWhen(true)] out Dictionary<ISqlExpression, int>? indexes)
		{
			indexes = new Dictionary<ISqlExpression, int>(
				Utils.ObjectReferenceEqualityComparer<ISqlExpression>.Default);

			for (var i = 0; i < outerColumns.Count; i++)
			{
				if (!indexes.TryAdd(outerColumns[i].Expression, i))
				{
					indexes = null;
					return false;
				}
			}

			return true;
		}

		/// <summary>
		/// Where the column for one target position of a set operation comes from: a column the set
		/// query already projects, a shared stateless expression synthesised into every leg, or an
		/// expression each leg recomputes from what it projects itself.
		/// <para>
		/// <see cref="Constant"/> and <see cref="Derived"/> build fresh columns, which carry no alias.
		/// For <see cref="Derived"/> that is invisible while <see cref="AllowDerivedSetColumns"/> confines
		/// it to a recursive CTE body, where result names come from <see cref="CteClause.Fields"/> - widen
		/// that gate and the first leg's aliases start naming the result columns. <see cref="Constant"/> is
		/// not gated and already synthesises alias-less columns for any UnionAll rewrite.
		/// </para>
		/// </summary>
		enum SetColumnSource
		{
			Existing,
			Constant,
			Derived,
		}

		/// <summary>
		/// Reorders (and, for <see cref="SetOperation.UnionAll"/>, trims/augments) the columns of
		/// <paramref name="setQuery"/> and every one of its <see cref="SelectQuery.SetOperators"/>
		/// legs so that column <c>i</c> corresponds to the expression whose target position is
		/// <c>i</c> in <paramref name="newIndexes"/>. Returns <see langword="false"/> — leaving the query
		/// untouched — when the requested layout cannot be realized:
		/// <list type="bullet">
		///   <item>a target expression is missing from <paramref name="setQuery"/> and the operation
		///         forbids synthesis (non-UnionAll) or the expression is neither a constant nor,
		///         when <paramref name="allowDerivedColumns"/> is set, derivable from the legs;</item>
		///   <item>a leg has fewer columns than <paramref name="setQuery"/> for a non-UnionAll
		///         operation (legs must be aligned);</item>
		///   <item>a leg is too short to hold a position that resolved to an existing
		///         <paramref name="setQuery"/> column — for any operation, since widening the leg
		///         would make it read a column of a sibling query;</item>
		///   <item>a derived position reads a <paramref name="setQuery"/> column that one of the legs
		///         does not project at the same index.</item>
		/// </list>
		/// <para>
		/// Runs in O(N + M·L) where N is the setQuery column count, M is the target column count,
		/// and L is the number of set-operator legs — linear per column, no in-place shuffling.
		/// </para>
		/// </summary>
		static bool TryReorderSetColumns(
			Dictionary<ISqlExpression, int> newIndexes,
			SelectQuery                     setQuery,
			SetOperation                    setOperation,
			bool                            allowDerivedColumns)
		{
			var mainColumns = setQuery.Select.Columns;

			// Index current setQuery columns by reference so we can locate each target expression
			// in a single pass rather than an O(N) FindIndex per target.
			var currentByRef = new Dictionary<ISqlExpression, int>(
				mainColumns.Count,
				Utils.ObjectReferenceEqualityComparer<ISqlExpression>.Default);

			for (var i = 0; i < mainColumns.Count; i++)
				currentByRef[mainColumns[i]] = i;

			var targetSize = newIndexes.Count;
			var newMain    = new SqlColumn[targetSize];
			var legs       = setQuery.SetOperators;
			var newLegs    = legs.Count == 0 ? null : new SqlColumn[legs.Count][];

			if (newLegs != null)
			{
				for (var li = 0; li < legs.Count; li++)
					newLegs[li] = new SqlColumn[targetSize];
			}

			// Track which original positions got consumed so we can preserve any unreferenced
			// columns for non-UnionAll operations (the original code left them in place; dropping
			// them would change the leg width and break INTERSECT/EXCEPT semantics).
			var consumedOld = mainColumns.Count == 0 ? null : new bool[mainColumns.Count];

			foreach (var pair in newIndexes)
			{
				var             targetIdx     = pair.Value;
				var             existingIndex = -1;
				SetColumnSource source;

				// Decide once per target position where its column comes from ...
				if (currentByRef.TryGetValue(pair.Key, out var foundIndex))
				{
					source                   = SetColumnSource.Existing;
					existingIndex            = foundIndex;
					consumedOld![foundIndex] = true;
				}
				else if (setOperation == SetOperation.UnionAll && QueryHelper.IsConstantFast(pair.Key))
				{
					// IsConstantFast guarantees no parent-dependent state, so the same ISqlExpression
					// instance can be shared across the synthesised SqlColumns.
					source = SetColumnSource.Constant;
				}
				else if (allowDerivedColumns
					&& setOperation == SetOperation.UnionAll
					&& CanDeriveFromSetColumns(pair.Key, setQuery))
				{
					// Computed from the set operation's own columns, which every leg projects, so each
					// leg can compute it for itself. Costs one copy of the expression per leg, which is
					// why the caller has to ask for it.
					source = SetColumnSource.Derived;
				}
				else
				{
					return false;
				}

				// ... then apply that one decision to the main query and to every leg alike. They have
				// to stay positionally aligned for the set operation to be valid SQL, so this is the
				// only place that walks them.
				var mainColumn = BuildColumn(source, existingIndex, pair.Key, setQuery, mainColumns);

				if (mainColumn == null)
					return false;

				newMain[targetIdx] = mainColumn;

				if (newLegs != null)
				{
					for (var li = 0; li < legs.Count; li++)
					{
						var legQuery  = legs[li].SelectQuery;
						var legColumn = BuildColumn(source, existingIndex, pair.Key, legQuery, legQuery.Select.Columns);

						if (legColumn == null)
							return false;

						newLegs[li][targetIdx] = legColumn;
					}
				}
			}

			// Commit: replace column lists. For UnionAll any unreferenced original columns are
			// dropped (intentional — callers rely on this to prune projections). For other
			// operations we append them to keep the leg width invariant.
			List<SqlColumn>?       preservedMain = null;
			List<SqlColumn>[]?     preservedLegs = null;

			if (setOperation != SetOperation.UnionAll && consumedOld != null)
			{
				for (var i = 0; i < consumedOld.Length; i++)
				{
					if (consumedOld[i])
						continue;

					preservedMain ??= new List<SqlColumn>();
					preservedMain.Add(mainColumns[i]);

					if (newLegs != null)
					{
						preservedLegs ??= new List<SqlColumn>[legs.Count];
						for (var li = 0; li < legs.Count; li++)
						{
							var legCols = legs[li].SelectQuery.Select.Columns;
							if (i >= legCols.Count)
								return false;

							preservedLegs[li] ??= new List<SqlColumn>();
							preservedLegs[li].Add(legCols[i]);
						}
					}
				}
			}

			mainColumns.Clear();
			for (var i = 0; i < targetSize; i++)
				mainColumns.Add(newMain[i]);
			if (preservedMain != null)
				mainColumns.AddRange(preservedMain);

			if (newLegs != null)
			{
				for (var li = 0; li < legs.Count; li++)
				{
					var legCols = legs[li].SelectQuery.Select.Columns;
					legCols.Clear();
					for (var i = 0; i < targetSize; i++)
						legCols.Add(newLegs[li][i]);
					if (preservedLegs?[li] != null)
						legCols.AddRange(preservedLegs[li]);
				}
			}

			return true;

			// Produces the column that owner - the set query itself, or one of its legs - should
			// project at the resolved position. Returns null when that owner cannot supply it, which
			// is always a hard failure for the caller.
			SqlColumn? BuildColumn(SetColumnSource columnSource, int existingIndex, ISqlExpression target, SelectQuery owner, IReadOnlyList<SqlColumn> ownerColumns)
			{
				switch (columnSource)
				{
					case SetColumnSource.Existing:
					{
						// A leg too short to hold this position cannot be widened: reaching Existing means
						// target is one of setQuery's own columns, so projecting it from the leg would make
						// that leg read a sibling query's column - a reference no table source backs, which
						// dies in the SQL builder. Decline the rewrite and leave the query alone.
						return existingIndex < ownerColumns.Count ? ownerColumns[existingIndex] : null;
					}

					case SetColumnSource.Constant:
						return new SqlColumn(owner, target);

					default:
					{
						var expression = BuildSetLegExpression(target, setQuery, currentByRef, ownerColumns);
						return expression == null ? null : new SqlColumn(owner, expression);
					}
				}
			}
		}

		/// <summary>
		/// Whether an outer projection over <paramref name="setQuery"/> may be pushed down into its legs
		/// at the cost of repeating the expression once per leg.
		/// <para>
		/// Only the body of a recursive CTE asks for it: SQL forbids the self-reference from sitting
		/// inside a derived table, so a wrapping projection there is not merely redundant - it makes the
		/// statement invalid ("circular reference" on SQLite, and its equivalents elsewhere), and the
		/// wrapper has to go even when folding it duplicates work. Everywhere else the wrapper renders
		/// fine and is cheaper than N copies of the expression, so derivation stays off.
		/// </para>
		/// <para>
		/// Keyed on the enclosing recursive clause rather than on <see cref="_currentCteClause"/> plus a
		/// separate "is recursive" flag: a single field carries both facts, so they cannot disagree about
		/// which clause the reference is tested against.
		/// </para>
		/// </summary>
		bool AllowDerivedSetColumns(SelectQuery setQuery)
		{
			return QueryHelper.HasCteClauseReference(setQuery, _recursiveCteClause);
		}

		/// <summary>
		/// Tests whether <paramref name="expression"/> - an outer projection with no matching column in
		/// <paramref name="setQuery"/> - can be recomputed inside each leg of that set operation. It must
		/// read nothing but <paramref name="setQuery"/>'s own columns, which every leg supplies at the
		/// same position, and must not be sensitive to what it is evaluated over: an aggregate, a window
		/// function or a subquery means something different per leg than it does over the whole union.
		/// </summary>
		static bool CanDeriveFromSetColumns(ISqlExpression expression, SelectQuery setQuery)
		{
			if (QueryHelper.ContainsAggregationOrWindowFunction(expression))
				return false;

			// GetUsedSources is the AST's own account of what an expression reads from - listing the
			// source-bearing node types here instead would silently pass any type it doesn't know, and
			// a read from elsewhere copied into the legs is wrong SQL rather than a declined rewrite.
			var usedSources = new HashSet<ISqlTableSource>();

			QueryHelper.GetUsedSources(expression, usedSources);

			// Exactly one source, and it is the set operation itself: every leg projects its columns at
			// the same positions, so each can recompute the expression from what it has.
			return usedSources.Count == 1 && usedSources.Contains(setQuery);
		}

		/// <summary>
		/// Rewrites <paramref name="expression"/> for one leg of a set operation: every read of a
		/// <paramref name="setQuery"/> column becomes the expression <paramref name="legColumns"/>
		/// projects at the same position. Returns <see langword="null"/> when the leg is too narrow to
		/// supply one of them.
		/// </summary>
		static ISqlExpression? BuildSetLegExpression(
			ISqlExpression                  expression,
			SelectQuery                     setQuery,
			Dictionary<ISqlExpression, int> setColumnIndexes,
			IReadOnlyList<SqlColumn>        legColumns)
		{
			var isValid = true;

			expression.VisitParentFirstAll(e =>
			{
				if (!isValid)
					return false;

				if (e is SqlColumn column && ReferenceEquals(column.Parent, setQuery))
				{
					if (!setColumnIndexes.TryGetValue(column, out var index) || index >= legColumns.Count)
						isValid = false;

					return false;
				}

				return true;
			});

			if (!isValid)
				return null;

			return expression.Convert((setQuery, setColumnIndexes, legColumns), static (visitor, e) =>
			{
				if (e is SqlColumn column && ReferenceEquals(column.Parent, visitor.Context.setQuery))
					return visitor.Context.legColumns[visitor.Context.setColumnIndexes[column]].Expression;

				return e;
			});
		}

		bool FinalizeAndValidateInternal(SelectQuery selectQuery)
		{
			var isModified = false;

			if (OptimizeGroupBy(selectQuery))
				isModified = true;

			if (OptimizeUnions(selectQuery))
				isModified = true;

			if (OptimizeDistinct(selectQuery))
				isModified = true;

			if (CorrectColumns(selectQuery))
				isModified = true;

			return isModified;
		}

		static bool IsGroupingQueryCanBeOptimized(SelectQuery selectQuery)
		{
			if (selectQuery.HasHaving)
				return false;

			if (selectQuery.GroupBy.GroupingType != GroupingType.Default)
				return false;

			if (QueryHelper.ContainsAggregationOrWindowFunction(selectQuery.Select))
				return false;

			if (selectQuery.HasWhere && QueryHelper.ContainsAggregationOrWindowFunction(selectQuery.Where.SearchCondition))
				return false;

			if (selectQuery.HasOrderBy && QueryHelper.ContainsAggregationOrWindowFunction(selectQuery.OrderBy))
				return false;

			if (selectQuery.GroupBy.Items.Exists(i => i is SqlGroupingSet))
				return false;

			return true;
		}

		static bool ContainsUniqueKey(IEnumerable<ISqlExpression> expressions, List<IList<ISqlExpression>> keys)
		{
			if (keys.Count == 0)
				return false;

			var expressionsSet = new HashSet<ISqlExpression>(expressions);

			foreach (var key in keys)
			{
				var foundUnique = true;
				foreach (var expr in key)
				{
					if (!expressionsSet.Contains(expr))
					{
						foundUnique = false;
						break;
					}
				}

				if (foundUnique)
					return true;

				foundUnique = true;
				foreach (var expr in key)
				{
					var underlyingField = QueryHelper.GetUnderlyingField(expr);
					if (underlyingField == null || !expressionsSet.Contains(underlyingField))
					{
						foundUnique = false;
						break;
					}
				}

				if (foundUnique)
					return true;
			}

			return false;
		}

		bool OptimizeGroupBy(SelectQuery selectQuery)
		{
			var isModified = false;

			if (selectQuery.HasGroupBy)
			{
				// Remove constants.
				//
				for (int i = selectQuery.GroupBy.Items.Count - 1; i >= 0; i--)
				{
					var groupByItem = selectQuery.GroupBy.Items[i];
					if (QueryHelper.IsConstantFast(groupByItem))
					{
						selectQuery.GroupBy.Items.RemoveAt(i);
						isModified = true;
					}
				}

				selectQuery.GroupBy.Items.RemoveDuplicates(item => item);
			}

			if (selectQuery.HasGroupBy)
			{
				// Check if we can remove GROUP BY entirely when there are no aggregations
				if (IsGroupingQueryCanBeOptimized(selectQuery))
				{
					// Check if query is limited to one record
					if (QueryHelper.IsLimitedToOneRecord(selectQuery))
					{
						selectQuery.GroupBy.Items.Clear();
						isModified = true;
					}
					else if (!IsComplexQuery(selectQuery, true) && selectQuery.From.Tables.Count > 0)
					{
						// Check if we're grouping by unique keys
						var keys = new List<IList<ISqlExpression>>();

						QueryHelper.CollectUniqueKeys(selectQuery, includeDistinctAndGrouping: false, keys);
						var table = selectQuery.From.Tables[0];
						QueryHelper.CollectUniqueKeys(table, keys);

						if (ContainsUniqueKey(selectQuery.GroupBy.Items, keys))
						{
							// We have found that group by contains unique key, so we can remove group by
							selectQuery.GroupBy.Items.Clear();
							isModified = true;
						}
					}

					if (selectQuery.HasGroupBy)
					{
						var transformToDistinct = selectQuery.GroupBy.Items.Count == selectQuery.Select.Columns.Count
							&& selectQuery.GroupBy.Items.TrueForAll(gi => selectQuery.Select.Columns.Exists(c => c.Expression.Equals(gi)));

						if (transformToDistinct)
						{
							// All group by items are already in select columns, we can transform to distinct
							//
							selectQuery.GroupBy.Items.Clear();
							selectQuery.Select.OptimizeDistinct = true;
							selectQuery.Select.IsDistinct       = true;
							isModified                          = true;
						}
					}

				}
			}

			return isModified;
		}

		bool CorrectColumns(SelectQuery selectQuery)
		{
			var isModified = false;
			if (selectQuery.HasGroupBy && selectQuery.Select.Columns.Count == 0)
			{
				isModified = true;
				foreach (var item in selectQuery.GroupBy.Items)
				{
					selectQuery.Select.Add(item);
				}
			}

			return isModified;
		}

		void EnsureReferencesCorrected(SelectQuery selectQuery)
		{
			if (_correcting != null)
				throw new InvalidOperationException();

			var scoped = CanScopeCorrection(selectQuery);

#if BUGCHECK
			CorrectionWalks++;
			if (scoped)
				ScopedCorrectionWalks++;
#endif

			_correcting       = selectQuery;
			_skipInCorrection = scoped ? _pulledUp : null;

			Visit(selectQuery);

			_correcting       = null;
			_skipInCorrection = null;

			PrunePendingReplacements(selectQuery, scoped);
		}

		// A walk may skip the parts MoveSubQueryUp pulled into the looping query: they are a merged child's internals, so
		// they reference only sources that came with them. That holds while every pending replacement is owned by the
		// query itself (its references live above) or by a source the query had when its loop started and still has.
		// A reference to an enclosing query's own column (an OUTER APPLY body) breaks that premise for the whole tree.
		bool CanScopeCorrection(SelectQuery selectQuery)
		{
			if (_hasAncestorReferences || _pulledUp == null || _loopSources == null || !ReferenceEquals(selectQuery, _loopQuery))
				return false;

			foreach (var (owner, level) in _pendingReplacements)
			{
				if (ReferenceEquals(owner, selectQuery))
					continue;

				if (owner == null || !ReferenceEquals(level, selectQuery) || !_loopSources.Contains(owner))
					return false;
			}

			return true;
		}

		void PrunePendingReplacements(SelectQuery selectQuery, bool scoped)
		{
			var kept = 0;

			for (var i = 0; i < _pendingReplacements.Count; i++)
			{
				var item = _pendingReplacements[i];

				var corrected = !ReferenceEquals(item.Owner, selectQuery) && (!scoped || ReferenceEquals(item.Level, selectQuery));

				if (!corrected)
					_pendingReplacements[kept++] = item;
			}

			_pendingReplacements.RemoveRange(kept, _pendingReplacements.Count - kept);
		}

		bool IsSkippedInCorrection(IQueryElement element)
		{
			if (_skipInCorrection?.Contains(element) != true)
				return false;

#if BUGCHECK
			var stale = element.Find(this, static (visitor, e) => visitor.GetReplacement(e, out _));
			if (stale != null)
				throw new InvalidOperationException($"Reference correction skipped a pulled-up part that references a replaced element: {stale}");
#endif

			return true;
		}

		void AddPulledUp(SelectQuery parentQuery, IQueryElement part, SqlTableSource partTable)
		{
			if (!ReferenceEquals(parentQuery, _loopQuery))
				return;

			(_pulledUp ??= new(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default)).Add(part);

			RemoveLoopSources(partTable);
		}

		void RemoveLoopSources(SqlTableSource table)
		{
			if (_loopSources == null)
				return;

			_loopSources.Remove(table.Source);

			foreach (var join in table.Joins)
				RemoveLoopSources(join.Table);
		}

		// Scoping needs a FROM subquery at loop start; without one the set stays null and every walk is full, even if a wrap adds one later.
		static HashSet<ISqlTableSource>? CollectLoopSources(SelectQuery selectQuery)
		{
			HashSet<ISqlTableSource>? sources = null;

			foreach (var table in selectQuery.From.Tables)
			{
				if (table.Source is SelectQuery)
				{
					sources = new(Utils.ObjectReferenceEqualityComparer<ISqlTableSource>.Default);
					break;
				}
			}

			if (sources != null)
			{
				foreach (var table in selectQuery.From.Tables)
					Add(sources, table);
			}

			return sources;

			static void Add(HashSet<ISqlTableSource> sources, SqlTableSource table)
			{
				sources.Add(table.Source);

				foreach (var join in table.Joins)
					Add(sources, join.Table);
			}
		}

		bool IsRemovableJoin(SqlJoinedTable join)
		{
			if (join.IsWeak)
				return true;

			if (join.JoinType == JoinType.Left)
			{
				if (join.Condition.IsFalse)
					return true;
			}

			if (join.JoinType is JoinType.Left or JoinType.OuterApply)
			{
				if (join.Cardinality.HasFlag(SourceCardinality.One))
					return true;

				if (join.Table.Source is SelectQuery joinQuery)
				{
					if (joinQuery.Where.SearchCondition.IsFalse)
						return true;

					if (QueryHelper.IsLimitedToOneRecord(joinQuery))
						return true;
				}
			}

			return false;
		}

		internal bool ResolveWeakJoins(SelectQuery selectQuery)
		{
			if (!_removeWeakJoins)
				return false;

			var isModified = false;

			foreach (var table in selectQuery.From.Tables)
			{
				for (var i = table.Joins.Count - 1; i >= 0; i--)
				{
					var join = table.Joins[i];

					if (IsRemovableJoin(join))
					{
						var sources = QueryHelper.EnumerateAccessibleSources(join.Table).ToList();
						var ignore  = new[] { join };

						// Probe the enclosing query before walking the whole statement: 99% of kept joins are
						// referenced from their own query, and reaching them from the statement root wastes the
						// whole descent. selectQuery is reachable from _rootElement without passing through join,
						// so a local hit is necessarily a root hit as well - this changes how quickly the verdict
						// is reached, never the verdict itself.
						var probeLocally = !ReferenceEquals(_rootElement, selectQuery);

						if ((probeLocally && QueryHelper.IsDependsOnSources(selectQuery, sources, ignore))
							|| QueryHelper.IsDependsOnSources(_rootElement, sources, ignore))
						{
							join.IsWeak = false;
							continue;
						}

						var moveNext = false;
						foreach (var d in _dependencies)
						{
							if (QueryHelper.IsDependsOnSources(d, sources, ignore))
							{
								join.IsWeak = false;
								moveNext    = true;
								break;
							}
						}

						if (moveNext)
							continue;

						table.Joins.RemoveAt(i);
						isModified = true;
					}
				}

				for (var i = table.Joins.Count - 1; i >= 0; i--)
				{
					var join = table.Joins[i];

					if (join is { Table.Source: SelectQuery subQuery, JoinType: JoinType.Left or JoinType.OuterApply })
					{
						var canRemoveEmptyJoin = join switch
						{
							{ JoinType: JoinType.Left, Condition.IsFalse: true } => true,
							{ JoinType: JoinType.OuterApply } when subQuery.Where.SearchCondition.IsFalse => true,
							_ => false,
						};

						if (canRemoveEmptyJoin)
						{
							// we can substitute all values by null

							foreach (var column in subQuery.Select.Columns)
							{
								var nullValue = column.Expression as SqlValue;
								if (nullValue is not { Value: null })
								{
									var dbType = QueryHelper.GetDbDataType(column.Expression, _mappingSchema);
									var type   = dbType.SystemType;
									if (!type.IsNullableOrReferenceType)
										type = type.AsNullable();
									nullValue = new SqlValue(dbType.WithSystemType(type), null);
								}

								NotifyReplaced(nullValue, column);
							}

							table.Joins.RemoveAt(i);
							isModified = true;
						}
					}
				}
			}

			return isModified;
		}

		static bool IsComplexQuery(SelectQuery query, bool ignoreGroupBy)
		{
			if (query.From.Tables.Count != 1)
			{
				return true;
			}

			if (!ignoreGroupBy && query.HasGroupBy)
			{
				return false;
			}

			var mainTable = query.From.Tables[0];

			if (mainTable.Joins.Count == 0)
			{
				return false;
			}

			foreach (var join in mainTable.Joins)
			{
				if (join.JoinType is not (JoinType.Inner or JoinType.Left) || join.Table.Joins.Count > 0)
				{
					return true;
				}
			}

			var mainKeys = new List<IList<ISqlExpression>>();
			QueryHelper.CollectUniqueKeys(mainTable.Source, includeDistinctAndGrouping: true, mainKeys);

			foreach (var join in mainTable.Joins)
			{
				if (join.Cardinality.HasFlag(SourceCardinality.One))
					continue;

				var joinKeys = new List<IList<ISqlExpression>>();
				QueryHelper.CollectUniqueKeys(join.Table.Source, includeDistinctAndGrouping: true, joinKeys);

				if (!IsUniqueCondition(mainKeys, joinKeys, join.Condition))
					return true;

			}

			return false;
		}

		static bool IsUniqueCondition(List<IList<ISqlExpression>> keys1, List<IList<ISqlExpression>> keys2, SqlSearchCondition searchCondition)
		{
			if (searchCondition.IsOr)
				return false;

			if (keys1.Count == 0 || keys2.Count == 0)
				return false;

			// Collect all equality pairs (expr1 = expr2) from (AND-only) search condition recursively.
			var equalityPairs = new List<(ISqlExpression Left, ISqlExpression Right)>();

			void CollectCondition(SqlSearchCondition condition)
			{
				if (condition.IsOr)
					return; // OR parts cannot produce unique join detection safely

				foreach (var p in condition.Predicates)
				{
					switch (p)
					{
						case SqlPredicate.ExprExpr { Operator: SqlPredicate.Operator.Equal } ee:
						{
							var left  = QueryHelper.UnwrapNullablity(ee.Expr1);
							var right = QueryHelper.UnwrapNullablity(ee.Expr2);
							if (!ReferenceEquals(left, right))
								equalityPairs.Add((left, right));
							break;
						}
						case SqlSearchCondition nested:
							CollectCondition(nested);
							break;
					}
				}
			}

			CollectCondition(searchCondition);

			if (equalityPairs.Count == 0)
				return false;

			bool SameExpr(ISqlExpression a, ISqlExpression b) =>
				ReferenceEquals(a, b) || QueryHelper.SameWithoutNullablity(a, b);

			// Helper to check that for two keys we have equality predicates covering all columns.
			bool CoversKey(IList<ISqlExpression> keyA, IList<ISqlExpression> keyB)
			{
				if (keyA.Count != keyB.Count)
					return false;

				// Each element from keyA must be paired with exactly one element from keyB via equality
				int matched = 0;

				for (int i = 0; i < keyA.Count; i++)
				{
					var aExpr = keyA[i];
					bool found = false;
					for (int j = 0; j < keyB.Count; j++)
					{
						var bExpr = keyB[j];

						// Search equality pair either direction
						if (equalityPairs.Exists(ep => (SameExpr(ep.Left, aExpr) && SameExpr(ep.Right, bExpr)) ||
													(SameExpr(ep.Left, bExpr) && SameExpr(ep.Right, aExpr))))
						{
							found = true;
							break;
						}
					}

					if (!found)
						return false;

					matched++;
				}

				return matched == keyA.Count;
			}

			// We consider join unique if ANY unique key from side1 fully matches ANY unique key from side2.
			foreach (var k1 in keys1)
			{
				foreach (var k2 in keys2)
				{
					if (CoversKey(k1, k2))
						return true;
				}
			}

			return false;
		}

		bool OptimizeDistinct(SelectQuery selectQuery)
		{
			if (!selectQuery.Select.IsDistinct || !selectQuery.Select.OptimizeDistinct)
				return false;

			// DISTINCT ON is never "redundant": removing it changes which row survives per ON key. Leave it intact.
			if (selectQuery.Select.IsDistinctOn)
				return false;

			if (IsComplexQuery(selectQuery, false))
				return false;

			if (QueryHelper.IsLimitedToOneRecord(selectQuery))
			{
				// we can simplify query if we take only one record
				selectQuery.Select.IsDistinct = false;
				return true;
			}

			if (selectQuery.HasGroupBy)
			{
				if (selectQuery.GroupBy.Items.TrueForAll(gi => selectQuery.Select.Columns.Exists(c => c.Expression.Equals(gi))))
				{
					selectQuery.GroupBy.Items.Clear();
					return true;
				}
			}

			var table = selectQuery.From.Tables[0];

			var keys = new List<IList<ISqlExpression>>();

			QueryHelper.CollectUniqueKeys(selectQuery, includeDistinctAndGrouping: false, keys);
			QueryHelper.CollectUniqueKeys(table,       keys);

			if (ContainsUniqueKey(selectQuery.Select.Columns.Select(static c => c.Expression), keys))
			{
				// We have found that distinct columns has unique key, so we can remove distinct
				selectQuery.Select.IsDistinct = false;
				return true;
			}

			return false;
	}

		static void ApplySubsequentOrder(SelectQuery mainQuery, SelectQuery subQuery)
		{
			if (subQuery.HasOrderBy)
			{
				foreach (var item in subQuery.OrderBy.Items)
				{
					mainQuery.OrderBy.Expr(item.Expression, item.IsDescending, item.IsPositioned, item.NullsPosition);
				}
			}
		}

		static void ApplySubQueryExtensions(SelectQuery mainQuery, SelectQuery subQuery)
		{
			if (subQuery.SqlQueryExtensions is not null)
				(mainQuery.SqlQueryExtensions ??= new()).AddRange(subQuery.SqlQueryExtensions);
		}

		static JoinType ConvertApplyJoinType(JoinType joinType)
		{
			var newJoinType = joinType switch
			{
				JoinType.CrossApply => JoinType.Inner,
				JoinType.OuterApply => JoinType.Left,
				JoinType.FullApply  => JoinType.Full,
				JoinType.RightApply => JoinType.Right,
				_ => throw new InvalidOperationException($"Invalid APPLY Join: {joinType}"),
			};

			return newJoinType;
		}

		bool OptimizeApplyJoin(SelectQuery parentQuery, SqlJoinedTable joinTable, bool doNotEmulate, ref List<SelectQuery>? doNotRemoveQueries)
		{
			var joinSource = joinTable.Table;

			var accessible = QueryHelper.EnumerateAccessibleSources(joinTable.Table).ToList();

			var optimized = false;

			if (!QueryHelper.IsDependsOnOuterSources(joinSource.Source))
			{
				var newJoinType = ConvertApplyJoinType(joinTable.JoinType);

				joinTable.JoinType = newJoinType;
				optimized          = true;
				return optimized;
			}

			if (joinSource.Source.ElementType == QueryElementType.SqlQuery)
			{
				var sql   = (SelectQuery)joinSource.Source;

				if (TryLiftFromLessApplySource(parentQuery, joinTable, sql, out var lifted))
				{
					sql        = lifted;
					joinSource = joinTable.Table;
					accessible = QueryHelper.EnumerateAccessibleSources(joinTable.Table).ToList();
					optimized  = true;
				}

				var isAgg = sql.Select.Columns.Exists(static c => QueryHelper.IsAggregationOrWindowExpression(c.Expression));

				var isApplySupported = _providerFlags.IsApplyJoinSupported;

				if (sql.Select.HasModifier || sql.HasGroupBy)
				{
					if (isApplySupported)
						return optimized;
				}

				if (isApplySupported && isAgg)
					return optimized;

				var skipValue = sql.Select.SkipValue;
				var takeValue = sql.Select.TakeValue;

				if (sql.Select.TakeHints != null)
				{
					return optimized;
				}

				ISqlExpression?       rnExpression = null;
				List<ISqlExpression>? partitionBy  = null;

				if (skipValue != null || takeValue != null)
				{
					if (!_providerFlags.IsWindowFunctionsSupported)
						return optimized;

					if (doNotEmulate)
						return optimized;

					var found   = new HashSet<ISqlExpression>();

					sql.Where.VisitAll(1, (ctx, e) =>
					{
						if (e is SqlPredicate.ExprExpr exprExpr)
						{
							var expr1 = SequenceHelper.UnwrapNullability(exprExpr.Expr1);
							var expr2 = SequenceHelper.UnwrapNullability(exprExpr.Expr2);

							var depended1 = QueryHelper.IsDependsOnOuterSources(expr1, currentSources : accessible);
							var depended2 = QueryHelper.IsDependsOnOuterSources(expr2, currentSources : accessible);

							if (depended1 && !depended2)
							{
								found.Add(expr2);
							}
							else if (!depended1 && depended2)
							{
								found.Add(expr1);
							}
						}
					});

					if (sql.Select.IsDistinct)
					{
						if (found.Count == 0)
						{
							found.AddRange(sql.Select.Columns.Select(c => c.Expression));
						}
						else
						{
							if (!sql.Select.Columns.TrueForAll(c => found.Contains(c.Expression)))
								return optimized;
						}
					}

					if (found.Count > 0)
					{
						partitionBy = found.ToList();
					}

					var orderByItems = sql.OrderBy.Items.ToList();

					if (!sql.HasOrderBy)
					{
						if (partitionBy != null)
						{
							orderByItems.Add(new SqlOrderByItem(partitionBy[0], false, false));
						}
						else if (!_providerFlags.IsRowNumberWithoutOrderBySupported)
						{
							if (sql.Select.Columns.Count == 0)
							{
								throw new InvalidOperationException("OrderBy not specified for limited recordset.");
							}

							orderByItems.Add(new SqlOrderByItem(sql.Select.Columns[0].Expression, false, false));
						}
					}

					var orderItems = orderByItems.Select(o => new SqlWindowOrderItem(o.Expression, o.IsDescending, o.NullsPosition));

					var longType = _mappingSchema.GetDbDataType(typeof(long));
					rnExpression = new SqlExtendedFunction(longType, "ROW_NUMBER", [], [], partitionBy: partitionBy, orderBy: orderItems);
				}

				var whereToIgnore = new List<IQueryElement> { sql.Where, sql.Select };

				if (joinTable.JoinType == JoinType.CrossApply)
				{
					// add join conditions
					// Check SelectManyTests.Basic9 for Access
					foreach (var join in sql.From.Tables.SelectMany(t => t.Joins))
					{
						if (join.JoinType == JoinType.Inner && join.Table.Source is SqlTable)
							whereToIgnore.Add(join.Condition);
						else
							break;
					}
				}

				// we cannot optimize apply because reference to parent sources are used inside the query
				if (QueryHelper.IsDependsOnOuterSources(sql, whereToIgnore))
					return optimized;

				// #6326: a FROM-less DoNotRemove query (AsSubQuery) computes its projection itself. A column that reads an outer
				// source would be out of scope in a plain join, and hoisting it into the parent (CrossApply, below) computes it there
				// instead, so where APPLY can compute it such a query stays an APPLY. A query over tables is joined as before.
				if (sql.DoNotRemove
					&& sql.HasNoTables
					&& isApplySupported
					&& _providerFlags.IsCorrelatedProjectionInApplySupported
					&& sql.Select.Columns.Exists(c => QueryHelper.IsDependsOnOuterSources(c.Expression, currentSources: accessible)))
				{
					return optimized;
				}

				// #6338: the CrossApply conversion hoists every outer-only projection into its references (below). A
				// projection holding a subquery used more than once would be copied into each, so the parent's sources
				// move into a derived table first, and the hoist substitutes the projection once, into its column.
				var                    wrapParent   = false;
				List<ISqlTableSource>? hoistSources = null;

				if (joinTable.JoinType == JoinType.CrossApply
					&& !sql.HasSetOperators
					&& !IsDmlStatementSource(parentQuery))
				{
					hoistSources = QueryHelper.EnumerateAccessibleSources(sql).ToList();

					foreach (var column in sql.Select.Columns)
					{
						if (QueryHelper.IsDependsOnOuterSources(column.Expression, currentSources: hoistSources)
							&& !QueryHelper.IsDependsOnSources(column.Expression, hoistSources)
							&& IsSubqueryColumnUsedMoreThanOnce(parentQuery, column, sql)
							&& IsDerivedTableColumnAllowed(parentQuery, column.Expression))
						{
							wrapParent = true;
							break;
						}
					}
				}

				// #6326: a projection that references a sibling source of the parent FROM is out of scope in a
				// plain join. Usually a later pass merges the joined query into the parent and the reference
				// becomes valid again, but a DoNotRemove query (AsSubQuery) or a set operation is never merged, so it
				// has to stay an APPLY, and a FROM-less query whose merge would copy a subquery (#6338) stays one until
				// MoveSingleOuterJoinToSubQuery deduplicates it. CrossApply hoists projections that depend on outer
				// sources only (see below), so there only a projection that mixes sibling and own sources blocks the
				// conversion - except for a set operation, where nothing is hoisted.
				var siblingSources = sql.DoNotRemove || sql.HasSetOperators || sql.HasNoTables && IsFromLessMergeCloning(parentQuery, sql)
					? QueryHelper.EnumerateAccessibleSources(parentQuery)
						.Where(s => s != parentQuery && !accessible.Contains(s, QueryElement.ReferenceComparer))
						.ToList()
					: [];

				if (siblingSources.Count > 0)
				{
					var hoistsOuterOnly = joinTable.JoinType == JoinType.CrossApply && !sql.HasSetOperators;

					foreach (var column in sql.Select.Columns)
					{
						if (QueryHelper.IsDependsOnSources(column.Expression, siblingSources)
							&& (!hoistsOuterOnly || QueryHelper.IsDependsOnSources(column.Expression, accessible)))
						{
							return optimized;
						}
					}
				}

				var searchCondition = new List<ISqlPredicate>();

				var predicates = sql.Where.SearchCondition.Predicates;

				if (predicates.Count > 0)
				{
					List<ISqlPredicate>? toRemove = null;
					for (var i = predicates.Count - 1; i >= 0; i--)
					{
						var predicate = predicates[i];

						var contains = QueryHelper.IsDependsOnOuterSources(predicate, currentSources: accessible);

						if (contains)
						{
							if (rnExpression != null)
							{
								// we can only optimize equals
								if (predicate is not (SqlPredicate.ExprExpr { Operator: SqlPredicate.Operator.Equal } or SqlPredicate.IsNull))
								{
									return optimized;
								}
							}

							if (sql.HasGroupBy)
							{
								// we can only optimize SqlPredicate.ExprExpr
								if (predicate is not SqlPredicate.ExprExpr expExpr)
								{
									return optimized;
								}

								// check that used key in grouping
								if (!sql.GroupBy.Items.Exists(gi => QueryHelper.SameWithoutNullablity(gi, expExpr.Expr1) || QueryHelper.SameWithoutNullablity(gi, expExpr.Expr2)))
								{
									return optimized;
								}
							}
							else if (isAgg)
							{
								return optimized;
							}

							if (sql.Select.IsDistinct)
							{
								// we can only optimize SqlPredicate.ExprExpr
								if (predicate is not SqlPredicate.ExprExpr expExpr)
								{
									return optimized;
								}

								// check that used key in distinct
								if (!sql.Select.Columns.Exists(c => QueryHelper.SameWithoutNullablity(c.Expression, expExpr.Expr1) || QueryHelper.SameWithoutNullablity(c.Expression, expExpr.Expr2)))
								{
									return optimized;
								}
							}

							toRemove ??= new List<ISqlPredicate>();
							toRemove.Add(predicate);
						}
					}

					if (toRemove != null)
					{
						foreach (var predicate in toRemove)
						{
							searchCondition.Insert(0, predicate);
							predicates.Remove(predicate);
						}
					}
				}

				if (rnExpression != null)
				{
					// processing ROW_NUMBER

					var isLimitedToOneRecord = sql.IsLimitedToOneRecord();

					sql.Select.SkipValue = null;
					sql.Select.TakeValue = null;

					var rnColumn = sql.Select.AddNewColumn(rnExpression);
					rnColumn.RawAlias = "rn";

					// Remove order by items, they are not needed anymore
					if (isLimitedToOneRecord)
						sql.OrderBy.Items.Clear();

					if (skipValue != null)
					{
						searchCondition.Add(new SqlPredicate.ExprExpr(rnColumn, SqlPredicate.Operator.Greater, skipValue, null));

						if (takeValue != null)
						{
							searchCondition.Add(new SqlPredicate.ExprExpr(rnColumn, SqlPredicate.Operator.LessOrEqual, new SqlBinaryExpression(skipValue.SystemType!, skipValue, "+", takeValue), null));
						}
					}
					else if (takeValue != null)
					{
						if (isLimitedToOneRecord)
							searchCondition.Add(new SqlPredicate.ExprExpr(rnColumn, SqlPredicate.Operator.Equal, takeValue, null));
						else
							searchCondition.Add(new SqlPredicate.ExprExpr(rnColumn, SqlPredicate.Operator.LessOrEqual, takeValue, null));
					}
					else if (sql.Select.IsDistinct && !sql.Select.IsDistinctOn)
					{
						sql.Select.IsDistinct = false;
						searchCondition.Add(new SqlPredicate.ExprExpr(rnColumn, SqlPredicate.Operator.Equal, new SqlValue(1), null));
					}
				}

				// after the last refusal above, so a wrapped parent always gets the conversion
				if (wrapParent)
					MoveDuplicateUsageToSubQuery(parentQuery, ref doNotRemoveQueries);

				// the code since hoistSources changes the predicates, columns and paging of sql, never its sources
				var toCheck = hoistSources ?? QueryHelper.EnumerateAccessibleSources(sql).ToList();

				// Hoist correlated SELECT projections to the outer query. A column whose expression references
				// only outer sources (e.g. a group aggregate projected through a `.First()` apply body) cannot
				// remain in the apply body once it becomes a plain join - it would reference a sibling derived
				// table out of scope. Redirect every reference to such a column to its underlying outer expression
				// and drop the column, mirroring the column inlining done in OptimizeJoinSubQueries. Sound only for
				// CrossApply (-> INNER JOIN): the joined row exists only when matched, so the hoisted outer value
				// is always correct. OuterApply/Full/Right (-> LEFT/FULL/RIGHT JOIN) must keep the projection NULL
				// when there is no matching row, so they are left untouched. A set operation is left untouched too:
				// the column belongs to every branch, the expression only to the first one.
				if (joinTable.JoinType == JoinType.CrossApply && !sql.HasSetOperators)
				{
					for (var hi = sql.Select.Columns.Count - 1; hi >= 0; hi--)
					{
						var hoistColumn = sql.Select.Columns[hi];

						if (QueryHelper.IsDependsOnOuterSources(hoistColumn.Expression, currentSources: toCheck)
							&& !QueryHelper.IsDependsOnSources(hoistColumn.Expression, toCheck))
						{
							NotifyReplaced(hoistColumn.Expression, hoistColumn);
							sql.Select.Columns.RemoveAt(hi);
						}
					}
				}

				for (int i = 0; i < searchCondition.Count; i++)
				{
					var predicate = searchCondition[i];

					var newPredicate = _movingOuterPredicateVisitor.CorrectReferences(sql, toCheck, predicate);

					searchCondition[i] = newPredicate;
				}

				var newJoinType = ConvertApplyJoinType(joinTable.JoinType);

				joinTable.JoinType = newJoinType;
				joinTable.Condition.Predicates.AddRange(searchCondition);

				optimized = true;
			}

			return optimized;
		}

		// #6338: `P CROSS APPLY (SELECT f(t.x) FROM (SELECT <subquery> x) t WHERE p(t.x))`, where merging t into the body would
		// copy the subquery, becomes `P CROSS APPLY t` with f substituted into P and p moved to P's WHERE; the CrossApply
		// conversion then moves P's sources into a derived table that computes t.x once.
		bool TryLiftFromLessApplySource(SelectQuery parentQuery, SqlJoinedTable joinTable, SelectQuery sql, [NotNullWhen(true)] out SelectQuery? lifted)
		{
			lifted = null;

			if (joinTable.JoinType is not (JoinType.CrossApply or JoinType.OuterApply)
				|| IsDmlStatementSource(parentQuery)
				|| !IsLiftableFromLessApplyBody(sql, out var fromLess))
			{
				return false;
			}

			var tableSource = sql.From.Tables[0];

			// an OUTER APPLY whose body is never empty is a CROSS APPLY
			if (joinTable.JoinType == JoinType.OuterApply && (sql.HasWhere || !IsNeverEmpty(fromLess)))
				return false;

			if (!HasSubqueryColumnUsedMoreThanOnce(sql, fromLess))
				return false;

			// the body's filter becomes the parent's WHERE, equivalent only when no later join can NULL-extend the parent
			foreach (var table in parentQuery.From.Tables)
			{
				foreach (var join in table.Joins)
				{
					if (join.JoinType is JoinType.Full or JoinType.Right or JoinType.FullApply or JoinType.RightApply)
						return false;
				}
			}

			foreach (var column in sql.Select.Columns)
			{
				NotifyReplaced(column.Expression, column);
			}

			if (sql.HasWhere)
			{
				parentQuery.Where.SearchCondition = QueryHelper.MergeConditions(parentQuery.Where.SearchCondition, sql.Where.SearchCondition);
			}

			joinTable.JoinType = JoinType.CrossApply;
			joinTable.Table    = tableSource;
			lifted             = fromLess;

			// the conversion counts the lifted columns' references in the parent
			EnsureReferencesCorrected(parentQuery);

			return true;
		}

		// An APPLY body that TryLiftFromLessApplySource can replace by its single FROM-less source. That source yields at most
		// one row, so the body's DISTINCT, ORDER BY, a positive TAKE and a zero SKIP change nothing; grouping, aggregates and
		// any other limit do.
		static bool IsLiftableFromLessApplyBody(SelectQuery sql, [NotNullWhen(true)] out SelectQuery? fromLess)
		{
			fromLess = null;

			if (sql.HasSetOperators
				|| sql.DoNotRemove
				|| sql.HasGroupBy
				|| sql.HasHaving
				|| sql.Select.TakeHints != null
				|| sql.From.Tables is not [{ HasJoins: false, Source: SelectQuery { HasNoTables: true, HasSetOperators: false, DoNotRemove: false } source }])
			{
				return false;
			}

			var context = new EvaluationContext();

			if (sql.Select.TakeValue != null
				&& !(sql.Select.TakeValue.TryEvaluateExpression(context, out var take) && take is int and > 0))
			{
				return false;
			}

			if (sql.Select.SkipValue != null
				&& !(sql.Select.SkipValue.TryEvaluateExpression(context, out var skip) && skip is 0))
			{
				return false;
			}

			if (sql.Select.Columns.Exists(static c => QueryHelper.IsAggregationOrWindowExpression(c.Expression)))
				return false;

			fromLess = source;
			return true;
		}

		bool IsColumnExpressionAllowedToMoveUp(SelectQuery parentQuery, NullabilityContext nullability, SqlColumn column, ISqlExpression columnExpression, bool ignoreWhere, bool inGrouping)
		{
			if (columnExpression.ElementType is QueryElementType.Column or QueryElementType.SqlRawSqlTable or QueryElementType.SqlField or QueryElementType.SqlCteTableField or QueryElementType.SqlValue or QueryElementType.SqlParameter)
			{
				return true;
			}

			var underlying = QueryHelper.UnwrapExpression(columnExpression, false);
			if (!ReferenceEquals(underlying, columnExpression))
			{
				return IsColumnExpressionAllowedToMoveUp(parentQuery, nullability, column, underlying, ignoreWhere, inGrouping);
			}

			if (underlying is SqlBinaryExpression binary)
			{
				if (QueryHelper.IsConstantFast(binary.Expr1))
				{
					return IsColumnExpressionAllowedToMoveUp(parentQuery, nullability, column, binary.Expr2, ignoreWhere, inGrouping);
				}

				if (QueryHelper.IsConstantFast(binary.Expr2))
				{
					return IsColumnExpressionAllowedToMoveUp(parentQuery, nullability, column, binary.Expr1, ignoreWhere, inGrouping);
				}
			}
			else if (underlying is SqlConcatExpression concat)
			{
				// All-but-one operands constant — recurse on the unique non-constant.
				// Covers `"prefix-" || col || "-suffix"`-style formatting concats with N >= 2 operands.
				ISqlExpression? nonConstant = null;
				var             multipleNonConstants = false;
				foreach (var expr in concat.Expressions)
				{
					if (!QueryHelper.IsConstantFast(expr))
					{
						if (nonConstant != null)
						{
							multipleNonConstants = true;
							break;
						}

						nonConstant = expr;
					}
				}

				if (!multipleNonConstants && nonConstant != null)
				{
					return IsColumnExpressionAllowedToMoveUp(parentQuery, nullability, column, nonConstant, ignoreWhere, inGrouping);
				}
			}
			else if (underlying is SqlCastExpression castExpression)
			{
				return IsColumnExpressionAllowedToMoveUp(parentQuery, nullability, column, castExpression.Expression, ignoreWhere, inGrouping);
			}

			// #6338: the count below skips an APPLY body's projection, so a derived table made to deduplicate a subquery column
			// would be merged back and the column copied into each read; with APPLY it may stay in a First body (one row by its
			// TAKE), which becomes a column subquery - in any other body it would keep the APPLY the merge turns into a join
			if (_applySelect == parentQuery
				&& _providerFlags.IsApplyJoinSupported
				&& _applyJoin != null
				&& _applyJoin.Cardinality.HasFlag(SourceCardinality.One)
				&& parentQuery.Select.TakeValue != null
				&& column.Parent is { } columnSource
				&& _dedupQueries?.Contains(columnSource) == true
				&& IsSubqueryColumnUsedMoreThanOnce(parentQuery, column, columnSource))
			{
				return false;
			}

			var allowed = _movingComplexityVisitor.IsAllowedToMove(_providerFlags, column, testMode: MovingComplexityVisitor.TestMode.CountUsage, parent : parentQuery,
				// Elements which should be ignored while searching for usage
				column.Parent,
				_applySelect == parentQuery ? parentQuery.Where : null,
				!inGrouping && _applySelect == parentQuery ? parentQuery.Select : null,
				ignoreWhere ? parentQuery.Where : null
			);

			return allowed;
		}

		bool MoveSubQueryUp(SelectQuery parentQuery, SqlTableSource tableSource)
		{
			if (tableSource.Source is not SelectQuery subQuery)
				return false;

			if (subQuery.DoNotRemove)
				return false;

			if (subQuery.From.Tables.Count == 0 && !subQuery.HasSetOperators)
			{
				// optimized in level up function
				return false;
			}

			if (!IsMovingUpValid(parentQuery, tableSource, subQuery, out var havingDetected))
			{
				return false;
			}

			// -------------------------------------------
			// Actual modification starts from this point
			//

			if (subQuery.HasSetOperators)
			{
				Dictionary<ISqlExpression, int>? newIndexes;

				if (parentQuery.Select.Columns.Count == 0)
				{
					// No projection on the parent — align the set-operator layout to the subquery's
					// existing column order. Column identity is SqlColumn references, so we use them
					// directly as keys.
					newIndexes = new Dictionary<ISqlExpression, int>(
						subQuery.Select.Columns.Count,
						Utils.ObjectReferenceEqualityComparer<ISqlExpression>.Default);

					for (var i = 0; i < subQuery.Select.Columns.Count; i++)
						newIndexes[subQuery.Select.Columns[i]] = i;
				}
				else if (!TryBuildOuterColumnIndexes(parentQuery.Select.Columns, out newIndexes))
				{
					return false;
				}

				var operation = subQuery.SetOperators[0].Operation;

				if (!TryReorderSetColumns(newIndexes, subQuery, operation, AllowDerivedSetColumns(subQuery)))
					return false;

				parentQuery.SetOperators.InsertRange(0, subQuery.SetOperators);
				subQuery.SetOperators.Clear();
			}

			parentQuery.QueryName ??= subQuery.QueryName;

			if (subQuery.HasGroupBy)
			{
				parentQuery.GroupBy.Items.InsertRange(0, subQuery.GroupBy.Items);
				parentQuery.GroupBy.GroupingType = subQuery.GroupBy.GroupingType;
			}

			if (havingDetected?.Count > 0)
			{
				// move Where to Having
				parentQuery.Having.SearchCondition = QueryHelper.MergeConditions(parentQuery.Having.SearchCondition, parentQuery.Where.SearchCondition);
				parentQuery.Where.SearchCondition.Predicates.Clear();
			}

			if (subQuery.HasWhere)
			{
				parentQuery.Where.SearchCondition = QueryHelper.MergeConditions(parentQuery.Where.SearchCondition, subQuery.Where.SearchCondition);
			}

			if (subQuery.HasHaving)
			{
				parentQuery.Having.SearchCondition = QueryHelper.MergeConditions(parentQuery.Having.SearchCondition, subQuery.Having.SearchCondition);
			}

			if (subQuery.Select.IsDistinct)
			{
				parentQuery.Select.OptimizeDistinct = parentQuery.Select.OptimizeDistinct || subQuery.Select.OptimizeDistinct;
				parentQuery.Select.IsDistinct       = true;
				// carry DISTINCT ON keys with the modifier so a flattened parent keeps the correct distinct semantics
				if (subQuery.Select.IsDistinctOn)
					parentQuery.Select.DistinctOn = subQuery.Select.DistinctOn;
			}

			if (subQuery.Select.TakeValue != null)
			{
				parentQuery.Select.Take(subQuery.Select.TakeValue, subQuery.Select.TakeHints);
			}

			if (subQuery.Select.SkipValue != null)
			{
				parentQuery.Select.SkipValue = subQuery.Select.SkipValue;
			}

			foreach (var column in subQuery.Select.Columns)
			{
				// populating aliases
				if (column.RawAlias != null && column.Expression is SqlColumn exprColumn)
				{
					exprColumn.RawAlias = column.RawAlias;
				}

				NotifyReplaced(column.Expression, column);
			}

			if (parentQuery.Select.Columns.Count == 0 && (subQuery.Select.IsDistinct || parentQuery.HasSetOperators))
			{
				foreach (var column in subQuery.Select.Columns)
				{
					parentQuery.Select.AddNew(column.Expression);
				}
			}

			// First table processing
			if (subQuery.From.Tables.Count > 0)
			{
				var subQueryTableSource = subQuery.From.Tables[0];

				NotifyReplaced(subQueryTableSource.All, subQuery.All);

				if (subQueryTableSource.Joins.Count > 0)
				{
					foreach (var join in subQueryTableSource.Joins)
						AddPulledUp(parentQuery, join, join.Table);

					tableSource.Joins.InsertRange(0, subQueryTableSource.Joins);
				}

				tableSource.Source = subQueryTableSource.Source;
				_loopSources?.Remove(subQueryTableSource.Source);

				if (subQueryTableSource.HasUniqueKeys)
				{
					tableSource.UniqueKeys.AddRange(subQueryTableSource.UniqueKeys);
				}

				if (subQuery.HasUniqueKeys)
				{
					tableSource.UniqueKeys.AddRange(subQuery.UniqueKeys);
				}
			}

			if (subQuery.From.Tables.Count > 1)
			{
				var idx = parentQuery.From.Tables.IndexOf(tableSource);
				for (var i = subQuery.From.Tables.Count - 1; i >= 1; i--)
				{
					var subQueryTableSource = subQuery.From.Tables[i];
					AddPulledUp(parentQuery, subQueryTableSource, subQueryTableSource);
					parentQuery.From.Tables.Insert(idx + 1, subQueryTableSource);
				}
			}

			ApplySubQueryExtensions(parentQuery, subQuery);

			if (subQuery.HasOrderBy)
			{
				ApplySubsequentOrder(parentQuery, subQuery);
			}

			return true;
		}

		bool IsValidForOrderBy(SelectQuery parentQuery, SelectQuery subQuery, bool forMovingToColumn)
		{
			if (parentQuery.OrderBy.IsEmpty)
			{
				return true;
			}

			if (!_providerFlags.IsOrderBySubQuerySupported)
			{
				if (parentQuery.OrderBy.AnyElement(oi =>
				    {
					    if (oi is SqlColumn column && column.Parent == subQuery)
					    {
						    if (forMovingToColumn)
							    return true;
						    return column.Expression.AnyElement(ce => ce is SelectQuery);
					    }

					    return false;
				    }))
				{
					return false;
				}
			}

			if (!_providerFlags.IsOrderByAggregateFunctionSupported)
			{

				if (parentQuery.OrderBy.AnyElement(e =>
				    {
					    if (e is SqlColumn column && column.Parent == subQuery)
					    {
						    return column.Expression.AnyElement(QueryHelper.IsAggregationFunction);
					    }

					    return false;
				    }))
				{
					return false;
				}
			}

			if (!_providerFlags.IsOrderByAggregateSubquerySupported)
			{
				if (parentQuery.OrderBy.AnyElement(e =>
				    {
					    if (e is SqlColumn column && column.Parent == subQuery)
					    {
						    if (forMovingToColumn)
						    {
							    return IsAggregationQuery(subQuery);
						    }
						    else
						    {
							    return column.Expression.AnyElement(ce =>
							    {
								    if (ce is SelectQuery sq)
								    {
									    return IsAggregationQuery(sq);
								    }

								    return false;
							    });
						    }
					    }

					    return false;
				    }))
				{
					return false;
				}
			}

			return true;

			static bool IsAggregationQuery(SelectQuery query)
			{
				if (!query.GroupBy.IsEmpty)
					return true;
				if (query.Select.Columns.Exists(c => QueryHelper.ContainsAggregationOrWindowFunction(c.Expression)))
					return true;
				return false;
			}
		}

		bool IsMovingUpValid(SelectQuery parentQuery, SqlTableSource tableSource, SelectQuery subQuery, out HashSet<ISqlPredicate>? havingDetected)
		{
			havingDetected = null;

			// Fast path: both queries are trivial SELECTs over a single table with no clauses,
			// no set operators, no query-name pinning, and every outer column is a straight
			// SqlColumn — nothing further can force a rejection, so merging is always safe.
			// IsSimple already covers HasOrderBy/HasSetOperators and the single-table shape
			// (see SelectQueryExtensions.IsSimpleOrSet).
			if (subQuery.IsSimple
				&& parentQuery.IsSimple
				&& subQuery.QueryName == null
				&& parentQuery.Select.Columns.TrueForAll(c => c.Expression is SqlColumn))
			{
				return true;
			}

			if (subQuery.From.Tables.Count > 1)
			{
				if (!_providerFlags.IsMultiTablesSupportsJoins)
				{
					if (QueryHelper.EnumerateJoins(parentQuery).Any())
					{
						// do not allow moving subquery with joins to multitable parent query
						return false;
					}
				}
			}

			// Trying to do not mix query hints
			if (subQuery.SqlQueryExtensions?.Count > 0)
			{
				if (tableSource.HasJoins || parentQuery.From.Tables.Count > 1)
					return false;
			}

			if (!IsValidForOrderBy(parentQuery, subQuery, false))
			{
				return false;
			}

			if (parentQuery.HasGroupBy)
			{
				if (subQuery.HasGroupBy)
					return false;

				if (parentQuery.Select.Columns.Count == 0)
					return false;

				// Check that all grouping columns are simple
				if (
					parentQuery.GroupBy.EnumItems().Any(gi =>
				    {
					    if (gi is not SqlColumn sc)
						    return true;

					    if (QueryHelper.UnwrapNullablity(sc.Expression) is not (SqlColumn or SqlField or SqlCteTableField or SqlParameter or SqlValue))
						    return true;

					    return false;
					})
				)
				{
					return false;
				}
			}

			var nullability = NullabilityContext.GetContext(parentQuery);

			if (subQuery.HasOrderBy)
			{
				if (parentQuery.HasGroupBy
					|| parentQuery.IsDistinct
					|| QueryHelper.ContainsAggregationOrWindowFunction(parentQuery.Select))
				{
					return false;
				}

				if (QueryHelper.IsAggregationQuery(parentQuery, out var needsOrderBy) && needsOrderBy)
					return false;
			}

			if (!subQuery.HasGroupBy && QueryHelper.IsAggregationQuery(subQuery))
			{
				if (parentQuery.HasWhere || parentQuery.HasGroupBy || parentQuery.HasHaving || !parentQuery.IsSingleTableQueryWithoutJoins)
					return false;
			}

			// Check columns
			//

			foreach (var parentColumn in parentQuery.Select.Columns)
			{
				var containsAggregateFunction = false;
				var containsWindowFunction    = false;
				var isNotValid = false;

				parentColumn.Expression.VisitAll(e =>
				{
					if (isNotValid)
						return;

					if (e is ISqlExpression sqlExpr)
					{
						var isWindowFunction = QueryHelper.IsWindowFunction(sqlExpr);
						var isAggregationFunction = QueryHelper.IsAggregationFunction(sqlExpr);

						if (isWindowFunction || isAggregationFunction)
						{
							containsWindowFunction    = containsWindowFunction    || isWindowFunction;
							containsAggregateFunction = containsAggregateFunction || isAggregationFunction;

							sqlExpr.VisitAll(se =>
							{
								if (isNotValid)
									return;

								if (se is SqlColumn column && column.Parent == subQuery)
								{
									if (QueryHelper.ContainsAggregationOrWindowFunction(column.Expression))
									{
										isNotValid = true;
									}
								}
							});
						}
					}
				});

				if (isNotValid)
				{
					// not allowed to move complex expressions
					return false;
				}

				if (containsAggregateFunction)
				{
					if (subQuery.Select.HasModifier || subQuery.HasSetOperators || subQuery.HasGroupBy)
					{
						// not allowed to move to parent if it has aggregates
						return false;
					}
				}

				if (containsWindowFunction)
				{
					if (subQuery.Select.HasModifier || subQuery.HasSetOperators || (parentQuery.HasWhere && subQuery.HasWhere)
							|| (subQuery.HasGroupBy && parentQuery is not { Select.HasModifier: false, HasWhere: false, HasGroupBy: false, HasHaving: false, From.Tables: [{ Joins.Count: 0 }] }))
					{
						// not allowed to break window
						return false;
					}
				}
			}

			List<SqlColumn>? groupingConstants = null;

			foreach (var column in subQuery.Select.Columns)
			{
				if (QueryHelper.ContainsWindowFunction(column.Expression))
				{
					// Window function in a subquery column can only be safely lifted into a
					// plain single-table SELECT with no modifiers / WHERE / GROUP BY / HAVING.
					if (parentQuery.Select.HasModifier
						|| parentQuery.HasWhere
						|| parentQuery.HasGroupBy
						|| parentQuery.HasHaving
						|| !parentQuery.IsSingleTableQueryWithoutJoins)
					{
						return false;
					}
				}

				if (QueryHelper.ContainsAggregationFunction(column.Expression))
				{
					if (parentQuery.From.Tables.Count != 1)
					{
						return false;
					}

					if (parentQuery.Having.HasElement(column) || parentQuery.Select.GroupBy.HasElement(column))
					{
						// aggregate moving not allowed
						return false;
					}

					if (!IsColumnExpressionAllowedToMoveUp(parentQuery, nullability, column, column.Expression, ignoreWhere: true, inGrouping: subQuery.HasGroupBy))
					{
						// Column expression is complex and Column has more than one reference
						return false;
					}
				}
				else
				{
					if (!QueryHelper.HasCteClauseReference(subQuery, _currentCteClause)
						&& !IsColumnExpressionAllowedToMoveUp(parentQuery, nullability, column, column.Expression, ignoreWhere: false, inGrouping: subQuery.HasGroupBy))
					{
						// Column expression is complex and Column has more than one reference
						return false;
					}
				}

				if (QueryHelper.IsConstantFast(column.Expression))
				{
					if (parentQuery.GroupBy.HasElement(column))
					{
						groupingConstants ??= new List<SqlColumn>();
						groupingConstants.Add(column);
					}
				}
			}

			if (groupingConstants != null)
			{
				// All constants in grouping will be optimized to query which produce different query. Optimization will be done in 'OptimizeGroupBy'.
				// See 'GroupByConstantsEmpty' test. It will fail if this check is not performed.
				//
				if (!parentQuery.GroupBy.EnumItems().Except(groupingConstants, Utils.ObjectReferenceEqualityComparer<ISqlExpression>.Default).Any())
				{
					return false;
				}
			}

			HashSet<ISqlExpression>? aggregates = null;

			if (subQuery.HasGroupBy && parentQuery.HasGroupBy)
				return false;

			// Check possible moving Where to Having
			//
			{
				if (parentQuery.HasWhere)
				{
					var searchCondition = parentQuery.Where.SearchCondition;
					if (searchCondition.Predicates is [SqlSearchCondition subCondition])
						searchCondition = subCondition;

					foreach (var subColumn in subQuery.Select.Columns)
					{
						if (QueryHelper.IsAggregationFunction(subColumn.Expression))
						{
							aggregates ??= new(Utils.ObjectReferenceEqualityComparer<ISqlExpression>.Default);
							aggregates.Add(subColumn);

							for (var i = 0; i < searchCondition.Predicates.Count; i++)
							{
								var p = searchCondition.Predicates[i];
								if (p.ElementType == QueryElementType.ExprExprPredicate)
								{
									if (p.HasElement(subColumn))
									{
										havingDetected ??= new(Utils.ObjectReferenceEqualityComparer<ISqlPredicate>.Default);
										havingDetected.Add(p);
									}
								}
								else
								{
									// no optimization allowed
									return false;
								}
							}
						}
					}

					if (havingDetected?.Count != searchCondition.Predicates.Count)
					{
						if (!parentQuery.HasGroupBy && subQuery.HasGroupBy)
						{
							// everything should be moved to having
							return false;
						}

						// do not move to having
						havingDetected = null;
					}
				}
			}

			// named sub-query cannot be removed
			if (subQuery.QueryName != null
				// parent also has name, or has other tables/sub-queries
				&& (parentQuery.QueryName != null || !parentQuery.IsSingleTableQueryWithoutJoins))
			{
				return false;
			}

			if (_currentSetOperator?.SelectQuery == parentQuery || parentQuery.HasSetOperators)
			{
				// processing parent query as part of Set operation
				//

				if (subQuery.Select.HasModifier)
					return false;

				if (subQuery.HasOrderBy)
				{
					return false;
				}
			}

			if (parentQuery.IsDistinct)
			{
				// Common check for Distincts

				if (subQuery.HasHaving)
					return false;

				if (subQuery.HasOrderBy)
				{
					if (subQuery.IsLimited || parentQuery.IsLimited)
						return false;
				}
				else
				{
					if (subQuery.IsLimited)
						return false;
				}

				// Common column check for Distincts

				foreach (var parentColumn in parentQuery.Select.Columns)
				{
					if (parentColumn.Expression is not SqlColumn column || column.Parent != subQuery || QueryHelper.ContainsAggregationOrWindowFunction(parentColumn.Expression))
					{
						return false;
					}
				}
			}

			if (subQuery.IsDistinct)
			{
				// A DISTINCT ON subquery must not be flattened into its parent: moving the modifier up would drop the
				// ON list and break its ORDER BY dependency. Keep it as a nested derived table.
				if (subQuery.Select.IsDistinctOn)
					return false;

				if (parentQuery.HasOrderBy && !parentQuery.OrderBy.Items.TrueForAll(oi => oi.Expression is SqlColumn col && subQuery.Select.Columns.Contains(col)))
				{
					return false;
				}
			}

			if (subQuery.IsDistinct != parentQuery.IsDistinct)
			{
				if (subQuery.IsDistinct)
				{
					// Columns in parent query should match
					//
					if (parentQuery.Select.Columns.Count > 0)
					{
						if (parentQuery.Select.Columns.Count != subQuery.Select.Columns.Count)
						{
							return false;
						}

						if (!subQuery.Select.Columns.TrueForAll(sc => parentQuery.Select.Columns.Exists(pc => ReferenceEquals(QueryHelper.UnwrapNullablity(pc.Expression), sc))))
						{
							return false;
						}
					}
				}
				else
				{
					// handling case when we have two DISTINCT
					// Note, columns already checked above
					//
				}
			}

			if (subQuery.Select.HasModifier)
			{
				// Do not optimize queries for update
				if (_updateQuery == parentQuery
					&& subQuery.Select.HasSomeModifiers(_providerFlags.IsUpdateSkipTakeSupported, _providerFlags.IsUpdateTakeSupported))
					return false;

				if (tableSource.HasJoins)
					return false;
				if (parentQuery.From.Tables.Count > 1)
					return false;

				if (parentQuery.HasOrderBy)
				{
					if (subQuery.IsLimited)
						return false;
				}

				if (parentQuery.HasWhere)
				{
					if (subQuery.Select.TakeValue != null || subQuery.Select.SkipValue != null)
						return false;
				}

				if (parentQuery.Select.Columns.Exists(c => QueryHelper.ContainsAggregationOrWindowFunction(c.Expression)))
				{
					return false;
				}
			}

			if (subQuery.Select.HasModifier || subQuery.HasWhere)
			{
				if (tableSource.Joins.Exists(j => j.JoinType is JoinType.Right or JoinType.RightApply or JoinType.Full or JoinType.FullApply))
				{
					return false;
				}
			}

			if (!_providerFlags.AcceptsOuterExpressionInAggregate)
			{
				if (QueryHelper.EnumerateJoins(subQuery).Any(j => j.JoinType != JoinType.Inner))
				{
					if (subQuery.Select.Columns.Exists(c => IsInsideAggregate(parentQuery, c)))
					{
						if (QueryHelper.IsDependsOnOuterSources(subQuery))
							return false;
					}
				}
			}

			if (!parentQuery.HasGroupBy && subQuery.HasGroupBy)
			{
				if (tableSource.HasJoins)
					return false;

				if (parentQuery.From.Tables.Count > 1)
					return false;

				//throw new NotImplementedException();

				//if (selectQuery.Select.Columns.All(c => QueryHelper.IsAggregationFunction(c.Expression)))
				//	return false;
			}

			if (subQuery.Select.TakeHints != null && parentQuery.Select.TakeValue != null)
				return false;

			if (subQuery.HasSetOperators)
			{
				if (HasSetOperatorBarrier(parentQuery) || parentQuery.HasOrderBy)
					return false;

				if (parentQuery.HasSetOperators)
					return false;

				// A set-operation subquery can only be folded up into a trivial single-table
				// parent: any join or extra FROM table would attach to the first union branch
				// only (keeping a reference to the now-removed subquery column), silently
				// dropping the filter from the other branches. See issue #5625.
				if (!parentQuery.IsSingleTableQueryWithoutJoins)
					return false;

				if (parentQuery.Select.Columns.Count != subQuery.Select.Columns.Count)
				{
					if (subQuery.SetOperators.Exists(so => so.Operation != SetOperation.UnionAll))
						return false;
				}

				var operation = subQuery.SetOperators[0].Operation;

				if (_currentSetOperator != null && _currentSetOperator.Operation != operation)
					return false;
			}

			// Do not optimize t.Field IN (SELECT x FROM o)
			if (parentQuery == _inSubquery && (subQuery.Select.HasModifier || subQuery.HasSetOperators))
			{
				if (_dataOptions.LinqOptions.PreferExistsForScalar || _providerFlags.IsExistsPreferableForContains)
					return false;

				if (!_providerFlags.IsTakeWithInAllAnySomeSubquerySupported && (subQuery.Select.TakeValue != null || subQuery.Select.SkipValue != null))
					return false;

				if (!_providerFlags.IsSubQuerySkipSupported && subQuery.Select.SkipValue != null)
					return false;

				if (!_providerFlags.IsSubQueryTakeSupported && subQuery.Select.TakeValue != null)
					return false;
			}

			return true;
		}

		bool JoinMoveSubQueryUp(SelectQuery selectQuery, SqlJoinedTable joinTable)
		{
			if (joinTable.Table.Source is not SelectQuery subQuery)
				return false;

			if (subQuery.DoNotRemove)
				return false;

			if (subQuery.SqlQueryExtensions?.Count > 0)
				return false;

			if (subQuery.From.Tables.Count != 1)
				return false;

			// named sub-query cannot be removed
			if (subQuery.QueryName != null)
				return false;

			if (subQuery.HasGroupBy)
				return false;

			if (subQuery.Select.HasModifier)
				return false;

			if (subQuery.HasSetOperators)
				return false;

			// Rare case when LEFT join is empty. We move search condition up. See CachingTests.CachedDefaultInJoinKeySelectors test.
			if (joinTable.JoinType == JoinType.Left && subQuery.Where.SearchCondition.IsFalse)
			{
				subQuery.Where.SearchCondition.Predicates.Clear();
				joinTable.Condition.Predicates.Clear();
				joinTable.Condition.Predicates.Add(SqlPredicate.False);

				// Continue in next loop
				return true;
			}

			var moveConditionToQuery = joinTable.JoinType is JoinType.Inner or JoinType.CrossApply;

			List<SqlColumn>? nullGuarded   = null;
			List<SqlColumn>? markerGuarded = null;

			if (joinTable.JoinType != JoinType.Inner)
			{
				// #6208: joins lifted under an APPLY render flat after it (no ON to group them) or as LATERAL ((...)),
				// which changes rows or is invalid SQL - they must stay inside the APPLY subquery.
				if (joinTable.JoinType is JoinType.OuterApply or JoinType.CrossApply
					&& _providerFlags.IsApplyJoinSupported
					&& !subQuery.IsSingleTableQueryWithoutJoins)
				{
					return false;
				}

				if (subQuery.HasWhere)
				{
					if (joinTable.JoinType == JoinType.OuterApply)
					{
						if (!_providerFlags.IsOuterApplyJoinSupportsCondition)
							return false;

						// Should remain LATERAL
						if (QueryHelper.IsDependsOnOuterSources(subQuery, [subQuery.Where]))
							return false;
					}
					else if (joinTable.JoinType == JoinType.CrossApply)
					{
						if (_providerFlags.IsCrossApplyJoinSupportsCondition)
							moveConditionToQuery = false;

						// Should remain LATERAL
						if (QueryHelper.IsDependsOnOuterSources(subQuery, [subQuery.Where]))
							return false;
					}
					else if (joinTable.JoinType == JoinType.Left)
					{
						if (joinTable.Condition.IsTrue)
						{
							// See `PostgreSQLExtensionsTests.GenerateSeries`
							if (subQuery.From.Tables[0].Joins.Count > 0)
							{
								// See 'LeftJoinTests.LeftJoinMethodSubqueriesCrossJoinedOnConstant'
								return false;
							}
						}

						moveConditionToQuery = false;
					}
					else
					{
						return false;
					}
				}

				if (!_providerFlags.IsOuterJoinSupportsInnerJoin)
				{
					// Especially for Access. See ComplexTests.Contains3
					//
					if (QueryHelper.EnumerateJoins(subQuery).Any(j => j.JoinType == JoinType.Inner))
						return false;
				}

				// Check that all columns in sub-query are allowed to move up. Once lifted out of an outer join, a column
				// is evaluated on the NULL-extended row when nothing matches, so it has to come out NULL there as it
				// would inside the subquery - "can be NULL" is not enough (`CASE WHEN x IS NULL THEN 'a' END`). Such a
				// column is lifted behind a NULL guard (below); a joined source that never comes back empty needs none, and
				// neither does the preserved side of a RIGHT join.
				var checkNullPropagation = joinTable.JoinType is not (JoinType.CrossApply or JoinType.Right or JoinType.RightApply)
					&& !(joinTable.Condition.IsTrue && IsNeverEmpty(subQuery));

				NullabilityContext?    nullabilityContext = null;
				List<ISqlTableSource>? ownSources         = null;
				foreach (var c in subQuery.Select.Columns)
				{
					var columnExpression = QueryHelper.UnwrapCast(c.Expression);
					if (columnExpression is not (SqlField or SqlCteTableField or SqlColumn or SqlRowExpression))
					{
						nullabilityContext ??= NullabilityContext.GetContext(subQuery);

						if (!c.Expression.CanBeNullable(nullabilityContext))
						{
							if (QueryHelper.IsDependsOn(selectQuery, c, [joinTable]))
							{
								// NULL on the NULL-extended row only inside the subquery (a constant row marker): lifted only behind
								// a row marker of the source itself, which every database NULL-extends
								if (!checkNullPropagation)
									return false;

								// a WHERE moved into ON could not be pushed back into a body that joins its sources (YDB)
								if (!_providerFlags.IsComplexJoinConditionSupported && subQuery.HasWhere && subQuery.From.Tables[0].Joins.Count > 0)
									return false;

								(markerGuarded ??= []).Add(c);
							}
						}
						else if (checkNullPropagation)
						{
							ownSources ??= QueryHelper.EnumerateAccessibleSources(subQuery).ToList();

							if (!IsNullPropagating(c.Expression, ownSources, _providerFlags) && QueryHelper.IsDependsOn(selectQuery, c, [joinTable]))
								(nullGuarded ??= []).Add(c);
						}
					}
				}
			}

			if (subQuery.Select.Columns.Exists(c => QueryHelper.ContainsAggregationOrWindowFunction(c.Expression)))
				return false;

			if (markerGuarded != null && MustStayInSubQuery(subQuery))
				return false;

			// #5413: only flatten a subquery-expression apply when its source is a single table whose joins
			// are each limited to one record - otherwise flattening could lose the apply one-row bound.
			// With APPLY support such joins are already refused above (#6208).
			if (joinTable.IsSubqueryExpression && !(subQuery.From.Tables is [{ Joins: var joins }] && joins.TrueForAll(QueryHelper.IsLimitedToOneRecord)))
				return false;

			List<ISqlExpression>? rowMarkers = null;

			if (nullGuarded != null || markerGuarded != null)
			{
				if (GetMatchedRowMarker(selectQuery, joinTable, subQuery) is { } matchedRowMarker)
				{
					rowMarkers = [matchedRowMarker];
				}
				else
				{
					rowMarkers = [];

					if (!TryGetRowMarkers(subQuery.From.Tables[0], rowMarkers))
						rowMarkers = null;
				}
			}

			// a constant marker of a new wrapper would be what the subquery already has
			if (markerGuarded != null && rowMarkers == null)
				return false;

			// Actual modification starts from this point
			//

			if (markerGuarded != null)
				(nullGuarded ??= []).AddRange(markerGuarded);

			if (nullGuarded != null)
			{
				// The subquery levels a marker could come from are merged by now, so the FROM gets one back as a subquery
				// with a constant marker. Native Access does not NULL-extend that constant: there the columns are lifted unguarded.
				// Oracle 11 does not either when it merges the wrapper over a table, and reads the column as without it.
				if (rowMarkers == null && !_providerFlags.IsAccessBuggyLeftJoinConstantNullability)
					rowMarkers = [WrapFromWithConstantMarker(subQuery)];

				// NULL when the outer join found no row, as the column was inside the subquery
				if (rowMarkers != null)
					GuardByRowMarkers(nullGuarded, rowMarkers);
			}

			if (subQuery.HasWhere)
			{
				if (moveConditionToQuery)
				{
					selectQuery.Where.EnsureConjunction().Predicates.AddRange(subQuery.Where.SearchCondition.Predicates);
				}
				else
				{
					joinTable.Condition.Predicates.AddRange(subQuery.Where.SearchCondition.Predicates);
				}
			}

			if (selectQuery.Select.Columns.Count == 0)
			{
				foreach (var column in subQuery.Select.Columns)
				{
					selectQuery.Select.AddColumn(column.Expression);
				}
			}

			foreach (var column in subQuery.Select.Columns)
			{
				NotifyReplaced(column.Expression, column);
			}

			if (subQuery.HasOrderBy && !QueryHelper.IsAggregationQuery(selectQuery))
			{
				ApplySubsequentOrder(selectQuery, subQuery);
			}

			var subQueryTableSource = subQuery.From.Tables[0];
			joinTable.Table.Joins.AddRange(subQueryTableSource.Joins);
			joinTable.Table.Source = subQueryTableSource.Source;

			if (joinTable.Table.RawAlias == null && subQueryTableSource.RawAlias != null)
				joinTable.Table.Alias = subQueryTableSource.RawAlias;

			if (!joinTable.Table.HasUniqueKeys && subQueryTableSource.HasUniqueKeys)
				joinTable.Table.UniqueKeys.AddRange(subQueryTableSource.UniqueKeys);

			return true;
		}

		// True when the query yields at least one row whatever the outer row is: no filter, no limit, no set
		// operation, and either no FROM, an aggregate without GROUP BY, or a single source that never comes back empty.
		static bool IsNeverEmpty(SelectQuery query)
		{
			if (query.HasWhere || query.HasHaving || query.HasGroupBy || query.HasSetOperators || query.IsLimited)
				return false;

			if (QueryHelper.IsAggregationQuery(query))
				return true;

			return query.From.Tables switch
			{
				[]                                                => true,
				[{ HasJoins: false, Source: SelectQuery source }] => IsNeverEmpty(source),
				_                                                 => false,
			};
		}

		// Markers of the sources a row of the table source always comes with: its main source, and each RIGHT or FULL
		// joined source, which yields rows without it. A row exists when one of them is not NULL.
		bool TryGetRowMarkers(SqlTableSource tableSource, List<ISqlExpression> rowMarkers)
		{
			if (GetNotNullMarker(tableSource.Source) is not { } marker)
				return false;

			rowMarkers.Add(marker);

			foreach (var join in tableSource.Joins)
			{
				if (join.JoinType is JoinType.Right or JoinType.Full or JoinType.RightApply or JoinType.FullApply
					&& !TryGetRowMarkers(join.Table, rowMarkers))
				{
					return false;
				}
			}

			return true;
		}

		// A column of the joined query that the ON condition of a LEFT join or OUTER APPLY, or the WHERE of the joined
		// query, compares with a value that is never NULL, by `=` or by an ordering operator that does not take UNKNOWN as
		// true: a matched row has it, the NULL-extended row does not. Unlike a constant, every database NULL-extends it.
		static ISqlExpression? GetMatchedRowMarker(SelectQuery selectQuery, SqlJoinedTable joinTable, SelectQuery subQuery)
		{
			if (joinTable.JoinType is not (JoinType.Left or JoinType.OuterApply))
				return null;

			return GetMatchedRowMarker(selectQuery, joinTable.Condition, subQuery);
		}

		// As above, for the ON condition of the join that NULL-extends the query: a LEFT join or OUTER APPLY over it, or a RIGHT
		// join of it.
		static ISqlExpression? GetMatchedRowMarker(SelectQuery selectQuery, SqlSearchCondition joinCondition, SelectQuery subQuery)
		{
			var                 ownSources  = QueryHelper.EnumerateAccessibleSources(subQuery.From.Tables[0]).ToList();
			NullabilityContext? nullability = null;

			return FindMarker(joinCondition) ?? FindMarker(subQuery.Where.SearchCondition);

			ISqlExpression? FindMarker(SqlSearchCondition condition)
			{
				if (condition.IsOr)
					return null;

				foreach (var predicate in condition.Predicates)
				{
					if (predicate is SqlPredicate.ExprExpr compare && IsNullRejecting(compare))
					{
						nullability ??= NullabilityContext.GetContext(selectQuery);

						if (GetOwnColumn(compare.Expr1) is { } column1 && !compare.Expr2.CanBeNullable(nullability))
							return column1;

						if (GetOwnColumn(compare.Expr2) is { } column2 && !compare.Expr1.CanBeNullable(nullability))
							return column2;
					}
				}

				return null;
			}

			// `<>`, and an ordering comparison with UnknownAsValue == true (an inverted one, or one built by the LikeClr
			// factory helpers), reduce under CompareNulls.LikeClr with an `OR a IS NULL` arm, which a NULL column satisfies
			static bool IsNullRejecting(SqlPredicate.ExprExpr compare)
			{
				if (compare.Operator == SqlPredicate.Operator.Equal)
					return true;

				return compare.Operator is SqlPredicate.Operator.Greater or SqlPredicate.Operator.GreaterOrEqual or SqlPredicate.Operator.Less or SqlPredicate.Operator.LessOrEqual
					&& compare.UnknownAsValue != true;
			}

			ISqlExpression? GetOwnColumn(ISqlExpression expression)
			{
				expression = QueryHelper.UnwrapNullablity(expression);

				// a column of the joined query itself is lifted with it: its expression is what stays
				if (expression is SqlColumn column && ReferenceEquals(column.Parent, subQuery))
					expression = QueryHelper.UnwrapNullablity(column.Expression);

				var isOwn = expression switch
				{
					SqlField         { Table:  { } table  } => ownSources.Contains(table,  QueryElement.ReferenceComparer),
					SqlCteTableField { Table:  { } table  } => ownSources.Contains(table,  QueryElement.ReferenceComparer),
					SqlColumn        { Parent: { } parent } sourceColumn =>
						ownSources.Contains(parent, QueryElement.ReferenceComparer)
						&& QueryHelper.UnwrapNullablity(sourceColumn.Expression) is SqlField or SqlCteTableField or SqlColumn,
					_ => false,
				};

				return isOwn ? expression : null;
			}
		}

		// SQL Server and Access reject a nested subquery inside an aggregate, where a lifted column can land; Access, ClickHouse and
		// Oracle 11 reject one in the join condition, where the lifted WHERE lands. A lifted NEWID() is called once per read.
		// SqlExpression is not checked for IsPure: translators build deterministic ones without the flag.
		static bool MustStayInSubQuery(SelectQuery subQuery)
		{
			return subQuery.Where.SearchCondition.Find(static e => e is SelectQuery) != null
				|| subQuery.Select.Columns.Exists(static c =>
					c.Expression.Find(static e => e is SelectQuery or SqlFunction { IsPure: false }) != null);
		}

		// Each column reads NULL where the row markers say there is no row.
		void GuardByRowMarkers(List<SqlColumn> columns, List<ISqlExpression> rowMarkers)
		{
			foreach (var column in columns)
			{
				var dbType = QueryHelper.GetDbDataType(column.Expression, _mappingSchema);
				var type   = dbType.SystemType;

				if (!type.IsNullableOrReferenceType)
					type = type.AsNullable();

				column.Expression = new SqlConditionExpression(
					CreateNoRowPredicate(rowMarkers),
					new SqlValue(dbType.WithSystemType(type), null),
					column.Expression);
			}
		}

		// Native Access evaluates a column of an outer-joined subquery on the NULL-extended row, so a column that is not NULL
		// there - a constant, such as the row marker of DefaultIfEmpty, or a COALESCE - keeps its value on an unmatched row. In a
		// subquery that stays joined such a column takes NULL from a row marker of the subquery's own sources instead. It runs
		// after the optimization, not in it: a subquery lifted later is guarded by the lift, and a marker source added to a
		// subquery would keep it from being lifted.
		void GuardAccessOuterJoinedConstantsInTree(IQueryElement root)
		{
			// a query comes after the queries inside it
			var queries = new List<SelectQuery>();

			root.VisitAll(queries, static (queries, element) =>
			{
				if (element is SelectQuery query)
					queries.Add(query);
			});

			// ACE cannot update a join over a query it evaluates before the join
			var updateSources = _rootElement is SqlUpdateStatement update
				? QueryHelper.EnumerateAccessibleSources(update.SelectQuery).ToList()
				: null;

			foreach (var query in queries)
				GuardAccessOuterJoinedConstants(query, updateSources);
		}

		// Native Access has only INNER, LEFT and RIGHT joins, and none of them is nested.
		void GuardAccessOuterJoinedConstants(SelectQuery selectQuery, List<ISqlTableSource>? updateSources)
		{
			// by index: a wrapped FROM is replaced over the whole tree, these lists included
			for (var i = 0; i < selectQuery.From.Tables.Count; i++)
				GuardTableSource(selectQuery.From.Tables[i]);

			void GuardTableSource(SqlTableSource tableSource)
			{
				// a RIGHT join NULL-extends the main source
				var lastRight = tableSource.Joins.FindLastIndex(static j => j.JoinType == JoinType.Right);

				if (lastRight >= 0 && tableSource.Source is SelectQuery mainQuery)
					GuardColumns(mainQuery, tableSource, tableSource.Joins[lastRight].Condition);

				for (var i = 0; i < tableSource.Joins.Count; i++)
				{
					var join = tableSource.Joins[i];

					if (join is { JoinType: JoinType.Left, Table.Source: SelectQuery subQuery })
						GuardColumns(subQuery, join, join.Condition);
				}
			}

			// joinCondition: the ON condition a matched row of the query meets
			void GuardColumns(SelectQuery subQuery, IQueryElement definition, SqlSearchCondition joinCondition)
			{
				// ACE evaluates a set operation before the join, which NULL-extends its columns
				if (subQuery.HasSetOperators || subQuery.From.Tables.Count == 0
					|| (joinCondition.IsTrue && IsNeverEmpty(subQuery)))
				{
					return;
				}

				NullabilityContext?    nullability = null;
				List<ISqlTableSource>? ownSources  = null;
				List<SqlColumn>?       guarded     = null;

				foreach (var column in subQuery.Select.Columns)
				{
					if (QueryHelper.UnwrapCast(column.Expression) is SqlField or SqlCteTableField or SqlColumn or SqlRowExpression)
						continue;

					nullability ??= NullabilityContext.GetContext(subQuery);
					ownSources  ??= QueryHelper.EnumerateAccessibleSources(subQuery).ToList();

					if (!column.Expression.CanBeNullable(nullability)
						&& !IsNullPropagating(column.Expression, ownSources, _providerFlags)
						&& !QueryHelper.ContainsAggregationOrWindowFunction(column.Expression)
						&& QueryHelper.IsDependsOn(selectQuery, column, [definition]))
					{
						(guarded ??= []).Add(column);
					}
				}

				if (guarded != null && GetKeptRowMarkers(subQuery, joinCondition) is { } rowMarkers)
				{
					GuardByRowMarkers(guarded, rowMarkers);

					// the guarded columns are nullable, so JoinMoveSubQueryUp would lift them when an UPDATE is optimized again
					if (MustStayInSubQuery(subQuery))
						subQuery.DoNotRemove = true;
				}
			}

			List<ISqlExpression>? GetKeptRowMarkers(SelectQuery subQuery, SqlSearchCondition joinCondition)
			{
				// a field of the sources could not be read beside the groups
				if (subQuery.HasGroupBy || QueryHelper.IsAggregationQuery(subQuery))
					return [subQuery.CreateCount(_mappingSchema)];

				if (GetMatchedRowMarker(selectQuery, joinCondition, subQuery) is { } matchedRowMarker)
					return [matchedRowMarker];

				var rowMarkers = new List<ISqlExpression>();

				if (TryGetRowMarkers(subQuery.From.Tables[0], rowMarkers))
					return rowMarkers;

				foreach (var source in GetRowSources(subQuery.From.Tables[0]))
				{
					if (GetNotNullMarker(source) is { } key)
						return [key];
				}

				if (updateSources?.Contains(subQuery, QueryElement.ReferenceComparer) == true)
				{
					// a matched row that holds only NULLs reads as missing
					rowMarkers = GetRowSources(subQuery.From.Tables[0])
						.Select(GetNullableColumns)
						.FirstOrDefault(static columns => columns.Count > 0);

					return rowMarkers;
				}

				return AddEvaluatedRowMarker(subQuery) is { } evaluatedRowMarker ? [evaluatedRowMarker] : null;
			}

			static List<ISqlExpression> GetNullableColumns(ISqlTableSource source)
			{
				return source switch
				{
					SqlTable table    => [.. table.Fields],
					SelectQuery query => [.. query.Select.Columns.Where(static c => QueryHelper.UnwrapNullablity(c.Expression) is SqlField or SqlColumn)],
					_                 => [],
				};
			}
		}

		// For native Access: the sources every row of the table source comes with. A RIGHT join yields rows without the sources
		// before it.
		static IEnumerable<ISqlTableSource> GetRowSources(SqlTableSource tableSource)
		{
			var joins     = tableSource.Joins;
			var lastRight = joins.FindLastIndex(static j => j.JoinType == JoinType.Right);

			if (lastRight < 0)
				yield return tableSource.Source;

			for (var i = Math.Max(lastRight, 0); i < joins.Count; i++)
			{
				if (joins[i].JoinType is JoinType.Right or JoinType.Inner)
					yield return joins[i].Table.Source;
			}
		}

		// The marker is not NULL on a row of its source, but it is on the NULL-extended row: it must not be taken for a
		// non-nullable expression there.
		static ISqlPredicate CreateNoRowPredicate(List<ISqlExpression> rowMarkers)
		{
			if (rowMarkers is [var marker])
				return CreateIsNull(marker);

			return new SqlSearchCondition(false, null, rowMarkers.Select(CreateIsNull));

			static ISqlPredicate CreateIsNull(ISqlExpression marker)
				=> new SqlPredicate.IsNull(SqlNullabilityExpression.ApplyNullability(marker, true), false);
		}

		// Moves the FROM of the query, joins included, into a subquery of its own and returns the constant column that
		// subquery takes, NULL only on the NULL-extended row of an outer join over the query.
		SqlColumn WrapFromWithConstantMarker(SelectQuery query)
		{
			return WrapFrom(query).Select.AddNewColumn(new SqlValue(1));
		}

		SelectQuery WrapFrom(SelectQuery query)
		{
			var tableSource = query.From.Tables[0];
			var wrapper     = new SelectQuery();

			wrapper.From.Tables.Add(tableSource);
			query.From.Tables[0] = new SqlTableSource(wrapper, tableSource.RawAlias);

			var found = new HashSet<ISqlExpression>();

			QueryHelper.CollectDependencies(_rootElement, QueryHelper.EnumerateAccessibleSources(tableSource), found, [wrapper]);

			var toReplace = new Dictionary<IQueryElement, IQueryElement>(found.Count);

			foreach (var expression in found)
				toReplace.Add(expression, wrapper.Select.AddColumn(expression));

			if (toReplace.Count > 0)
				_rootElement.Replace(toReplace, wrapper);

			return wrapper;
		}

		// For native Access: a column that is not NULL on every row of the query, taken from a query ACE evaluates before the
		// join - one with DISTINCT, grouping or a set operation - so it is NULL on the NULL-extended row, unlike a constant of
		// the query. A source that is no such query gives `SELECT DISTINCT 1 FROM <source>`, cross joined to the query: one row
		// whenever the query has any.
		ISqlExpression? AddEvaluatedRowMarker(SelectQuery query)
		{
			if (query.From.Tables is not [var tableSource, ..])
				return null;

			foreach (var source in GetRowSources(tableSource))
			{
				switch (source)
				{
					case SelectQuery subQuery when subQuery.HasSetOperators || subQuery.IsDistinct:
						return AddConstantColumn(subQuery);

					case SelectQuery subQuery when subQuery.HasGroupBy || QueryHelper.IsAggregationQuery(subQuery):
						return subQuery.Select.AddNewColumn(subQuery.CreateCount(_mappingSchema));

					case SelectQuery subQuery:
					{
						if (AddEvaluatedRowMarker(subQuery) is { } subQueryMarker)
							return subQuery.Select.AddNewColumn(subQueryMarker);

						break;
					}

					case SqlTable table:
					{
						var markerSource = table.Clone();
						var markerQuery  = new SelectQuery();

						markerSource.TableOptions = table.TableOptions;

						markerQuery.Select.IsDistinct = true;
						markerQuery.From.Tables.Add(new SqlTableSource(markerSource, null));

						var marker = markerQuery.Select.AddNewColumn(new SqlValue(1));

						// CorrectMultiTableQueries joins to all the FROM tables together, so a RIGHT join would NULL-extend the marker. The
						// wrapper is kept, as an UPDATE can be optimized once more after that.
						if (tableSource.Joins.Exists(static j => j.JoinType == JoinType.Right))
							WrapFrom(query).DoNotRemove = true;

						query.From.Tables.Add(new SqlTableSource(markerQuery, "m"));

						return marker;
					}
				}
			}

			return null;

			// a constant that is the same in every branch keeps the rows of DISTINCT and of a set operation
			static SqlColumn AddConstantColumn(SelectQuery query)
			{
				var column = query.Select.AddNewColumn(new SqlValue(1));

				if (query.HasSetOperators)
				{
					foreach (var setOperator in query.SetOperators)
						AddConstantColumn(setOperator.SelectQuery);
				}

				return column;
			}
		}

		// An expression of the source that is never NULL on a row the source returns: a non-nullable field, or a
		// subquery column referencing one - projected from the subquery's main source when it has none. A constant
		// column is the last resort: native Access does not NULL-extend a constant of an outer-joined subquery, nor does
		// Oracle 11 when it merges the subquery over a table.
		ISqlExpression? GetNotNullMarker(ISqlTableSource source)
		{
			switch (source)
			{
				case SqlTable table:
					return table.Fields.Find(static f => f is { IsPrimaryKey: true, CanBeNull: false })
						?? table.Fields.Find(static f => !f.CanBeNull);

				case SqlCteTable { Cte.Body: { } cteBody } cteTable:
				{
					// the joins of the body decide whether a column of the CTE can be NULL
					var cteNullability = NullabilityContext.GetContext(cteBody);

					return cteTable.Fields.Find(f => !f.CanBeNullable(cteNullability));
				}

				case SelectQuery query:
				{
					var nullabilityContext = NullabilityContext.GetContext(query);

					foreach (var column in query.Select.Columns)
					{
						// the column of a set operation has to be non-nullable in every branch, not only in the first one
						if (QueryHelper.UnwrapNullablity(column.Expression) is SqlField or SqlColumn
							&& !(query.HasSetOperators ? column : column.Expression).CanBeNullable(nullabilityContext))
						{
							return column;
						}
					}

					// a column cannot be added to one branch of a set operation
					if (query.HasSetOperators)
						return null;

					// a new column must not change the rows: no DISTINCT, grouping or aggregate, and every row has to
					// come with a row of the main source
					if (!query.IsDistinct && !query.HasGroupBy && !QueryHelper.IsAggregationQuery(query)
						&& query.From.Tables is [{ Source: var mainSource } mainTable, ..]
						&& mainTable.Joins.TrueForAll(static j => j.JoinType is not (JoinType.Full or JoinType.Right or JoinType.FullApply or JoinType.RightApply))
						&& GetNotNullMarker(mainSource) is { } sourceMarker)
					{
						return query.Select.AddNewColumn(sourceMarker);
					}

					if (_providerFlags.IsAccessBuggyLeftJoinConstantNullability)
						return null;

					return query.Select.AddNewColumn(new SqlValue(1));
				}

				default:
					return null;
			}
		}

		// True when the expression is NULL whenever every column of ownSources is NULL - the NULL-extended row of an
		// outer join over them. Follows the null-propagation rules of ReduceIsNullExpressionVisitor; a conditional
		// qualifies when each branch it can take does. Anything not provably NULL there (a constant, an outer
		// reference, a predicate, an impure function) is false.
		internal static bool IsNullPropagating(ISqlExpression expression, List<ISqlTableSource> ownSources, SqlProviderFlags providerFlags)
		{
			if (expression.IsNullValue)
				return true;

			return expression switch
			{
				SqlField         { Table:  { } table  } => ownSources.Contains(table,  QueryElement.ReferenceComparer),
				SqlCteTableField { Table:  { } table  } => ownSources.Contains(table,  QueryElement.ReferenceComparer),
				SqlColumn        { Parent: { } parent } => ownSources.Contains(parent, QueryElement.ReferenceComparer),

				SqlNullabilityExpression nullability => IsNullPropagating(nullability.SqlExpression, ownSources, providerFlags),
				SqlCastExpression        cast        => IsNullPropagating(cast.Expression,          ownSources, providerFlags),
				SqlUnaryExpression       unary       => IsNullPropagating(unary.Expr,               ownSources, providerFlags),

				SqlBinaryExpression { Operation: "+" or "-" or "*" or "/" or "%" or "&" } binary =>
					IsNullPropagating(binary.Expr1, ownSources, providerFlags) || IsNullPropagating(binary.Expr2, ownSources, providerFlags),

				// Oracle's `||` takes a NULL operand for the empty string: `NULL || 'a'` is 'a'
				SqlBinaryExpression { Operation: "||" } binary when !providerFlags.DoesProviderTreatsEmptyStringAsNull =>
					IsNullPropagating(binary.Expr1, ownSources, providerFlags) || IsNullPropagating(binary.Expr2, ownSources, providerFlags),

				SqlConcatExpression { PreserveNull: true } concat when !providerFlags.DoesProviderTreatsEmptyStringAsNull =>
					concat.Expressions.Any(e => IsNullPropagating(e, ownSources, providerFlags)),

				SqlConditionExpression condition =>
					IsNullPropagating(condition.TrueValue, ownSources, providerFlags) && IsNullPropagating(condition.FalseValue, ownSources, providerFlags),

				SqlCaseExpression caseExpression =>
					caseExpression.Cases.All(c => IsNullPropagating(c.ResultExpression, ownSources, providerFlags))
					&& (caseExpression.ElseExpression == null || IsNullPropagating(caseExpression.ElseExpression, ownSources, providerFlags)),

				SqlCoalesceExpression coalesce =>
					coalesce.Expressions.All(e => IsNullPropagating(e, ownSources, providerFlags)),

				SqlParameterizedExpressionBase { IsAggregate: false, IsPure: true, Parameters: var parameters } function =>
					function.NullabilityType switch
					{
						ParametersNullabilityType.IfAnyParameterNullable       => parameters.Any(p => IsNullPropagating(p, ownSources, providerFlags)),
						ParametersNullabilityType.IfAllParametersNullable      => parameters.Length > 0 && parameters.All(p => IsNullPropagating(p, ownSources, providerFlags)),
						ParametersNullabilityType.SameAsFirstParameter         => parameters.Length > 0 && IsNullPropagating(parameters[0], ownSources, providerFlags),
						ParametersNullabilityType.SameAsSecondParameter        => parameters.Length > 1 && IsNullPropagating(parameters[1], ownSources, providerFlags),
						ParametersNullabilityType.SameAsThirdParameter         => parameters.Length > 2 && IsNullPropagating(parameters[2], ownSources, providerFlags),
						ParametersNullabilityType.SameAsLastParameter          => parameters.Length > 0 && IsNullPropagating(parameters[^1], ownSources, providerFlags),
						ParametersNullabilityType.SameAsFirstOrSecondParameter =>
							(parameters.Length > 0 && IsNullPropagating(parameters[0], ownSources, providerFlags))
							|| (parameters.Length > 1 && IsNullPropagating(parameters[1], ownSources, providerFlags)),
						_ => false,
					},

				_ => false,
			};
		}

		protected internal override IQueryElement VisitSqlFromClause(SqlFromClause element)
		{
			element = (SqlFromClause)base.VisitSqlFromClause(element);
				return element;
		}

		bool OptimizeSubQueries(SelectQuery selectQuery, List<SelectQuery>? doNotRemoveQueries)
		{
			var replaced = false;

			for (var i = 0; i < selectQuery.From.Tables.Count; i++)
			{
				var tableSource = selectQuery.From.Tables[i];

				if (tableSource.Source is SelectQuery innerQuery && doNotRemoveQueries?.Contains(innerQuery) == true)
				{
					continue;
				}

				if (MoveSubQueryUp(selectQuery, tableSource))
				{
					replaced = true;

					EnsureReferencesCorrected(selectQuery);

					--i; // repeat again
				}
			}

			// Removing subqueries which has no tables

			for (var i = 0; i < selectQuery.From.Tables.Count; i++)
			{
				var tableSource = selectQuery.From.Tables[i];
				if (tableSource is { HasJoins: false, Source: SelectQuery { HasSetOperators: false, DoNotRemove: false, HasNoTables: true } subQuery })
				{
					if (selectQuery.From.Tables.Count == 1)
					{
						if (selectQuery.HasGroupBy
							|| selectQuery.HasHaving
							|| selectQuery.HasOrderBy)
						{
							continue;
						}
					}

					if (subQuery.HasWhere)
					{
						if (!QueryHelper.IsAggregationQuery(selectQuery))
							continue;
					}

					// in an APPLY body only where the body can be lifted out (TryLiftFromLessApplySource) or becomes the UPDATE's
					// SET subquery; otherwise the kept derived table would keep the APPLY
					if (IsFromLessMergeCloning(selectQuery, subQuery)
						&& (!ReferenceEquals(_applySelect, selectQuery) || IsFromLessApplyBodyLifted(selectQuery)))
					{
						continue;
					}

					replaced = true;

					foreach (var c in subQuery.Select.Columns)
					{
						NotifyReplaced(c.Expression, c);
					}

					if (subQuery.HasWhere)
					{
						selectQuery.Where.SearchCondition = QueryHelper.MergeConditions(selectQuery.Where.SearchCondition, subQuery.Where.SearchCondition);
					}

					selectQuery.From.Tables.RemoveAt(i);

					--i; // repeat again
				}
			}

			return replaced;
		}

		bool OptimizeJoinSubQueries(SelectQuery selectQuery)
		{
			var replaced = false;

			for (var i = 0; i < selectQuery.From.Tables.Count; i++)
			{
				var tableSource = selectQuery.From.Tables[i];

				if (tableSource.Joins.Count > 0)
				{
					for (var j = 0; j < tableSource.Joins.Count; j++)
					{
						var join = tableSource.Joins[j];

						if (JoinMoveSubQueryUp(selectQuery, join))
							replaced = true;
					}
				}
			}

			for (var i = 0; i < selectQuery.From.Tables.Count; i++)
			{
				var tableSource = selectQuery.From.Tables[i];

				if (tableSource.Joins.Count > 0)
				{
					for (var index = 0; index < tableSource.Joins.Count; index++)
					{
						if (
							tableSource.Joins[index] is
							{
								JoinType: JoinType.Inner or JoinType.Cross or JoinType.Left,
								Condition.IsTrue: true,
								Table:
								{
									Joins.Count: 0,
									Source: SelectQuery { From.Tables.Count: 0, HasSetOperators: false, Select.HasModifier: false, DoNotRemove: false, Where.SearchCondition.IsTrue: true } joinQuery,
								},
							} join
						)
						{
							if (IsFromLessMergeCloning(selectQuery, joinQuery))
								continue;

							replaced = true;

							foreach (var c in joinQuery.Select.Columns)
							{
								NotifyReplaced(c.Expression, c);
							}

							tableSource.Joins.RemoveAt(index);
							--index;
						}
					}
				}
			}

			return replaced;
		}

		private bool OptimizeJoinConditions(SelectQuery selectQuery)
		{
			if (_root is not SqlStatement root)
				return false;

			var modified = false;

			for (var i = 0; i < selectQuery.From.Tables.Count; i++)
			{
				var tableSource = selectQuery.From.Tables[i];

				if (tableSource.Joins.Count > 0)
				{
					for (var j = 0; j < tableSource.Joins.Count; j++)
					{
						var join = tableSource.Joins[j];

						if (join.JoinType is (JoinType.Inner or JoinType.Left) && !join.Condition.IsOr && join.Condition.Predicates.Count != 0)
							modified |= MoveJoinConditionsToWhere(root, join, selectQuery.Where, NullabilityContext.GetContext(selectQuery));
					}
				}
			}

			return modified;

			bool MoveJoinConditionsToWhere(SqlStatement root, SqlJoinedTable join, SqlWhereClause where, NullabilityContext nullabilityContext)
			{
				var moved                      = false;
				var isLeft                     = join.JoinType == JoinType.Left;
				List<ISqlTableSource>? sources = null;
				List<ISqlTableSource>? nestedJoinSources = null;

				SqlSearchCondition? whereCond       = null;
				SqlSearchCondition? nestedWhereCond = null;

				for (var i = 0; i < join.Condition.Predicates.Count; i++)
				{
					var predicate = join.Condition.Predicates[i];

					var move = predicate is not SqlPredicate.ExprExpr { Operator: SqlPredicate.Operator.Equal } exprExpr
						|| exprExpr.Reduce(nullabilityContext.WithJoinSource(join.Table.Source), _evaluationContext, false, _dataOptions.LinqOptions) is not SqlPredicate.ExprExpr
						|| exprExpr.Expr1 is SqlValue || exprExpr.Expr2 is SqlValue;

					if (move && isLeft)
					{
						sources ??= QueryHelper.EnumerateAccessibleSources(join.Table).ToList();

						// Moving a LEFT JOIN predicate to WHERE would filter out the outer rows the join must keep (#6148),
						// so one that reads the outer side stays in ON and the provider may reject it.
						move = false;

						// Push into the right derived table only when the predicate does not depend on the outer side.
						// The derived table wraps join.Table.Source alone: a nested RIGHT/FULL join keeps its rows past an
						// emptied source, and a predicate on a nested join's table would lose its reference.
						nestedJoinSources ??= join.Table.Joins.SelectMany(static j => QueryHelper.EnumerateAccessibleSources(j.Table)).ToList();

						if (!QueryHelper.IsDependsOnOuterSources(predicate, currentSources: sources)
							&& !join.Table.Joins.Exists(static j => j.JoinType is JoinType.Right or JoinType.Full or JoinType.RightApply or JoinType.FullApply)
							&& !QueryHelper.IsDependsOnSources(predicate, nestedJoinSources))
						{
							if (nestedWhereCond == null)
							{
								if (join.Table.Source is SelectQuery sq)
								{
									QueryHelper.WrapQuery(root, sq, true, doNotRemove: true);
									nestedWhereCond = ((SelectQuery)join.Table.Source).Where.EnsureConjunction();
									moved = true;
								}
								else if (join.Table.Source is SqlTable t)
								{
									var subQuery      = new SelectQuery() { DoNotRemove = true };
									join.Table.Source = subQuery;
									nestedWhereCond = subQuery.Where.EnsureConjunction();
									subQuery.From.Table(t);

									var tableSources = new HashSet<ISqlTableSource>() { t };
									var foundFields  = new HashSet<ISqlExpression>();

									QueryHelper.CollectDependencies(_rootElement, tableSources, foundFields, ignore: join.Table.Joins);

									if (foundFields.Count > 0)
									{
										var toReplace = new Dictionary<IQueryElement, IQueryElement>(foundFields.Count);
										foreach (var expr in foundFields)
											toReplace.Add(expr, subQuery.Select.AddColumn(expr));

										_rootElement.Replace(toReplace, subQuery.Select);
									}

									moved = true;
								}
							}

							if (nestedWhereCond != null)
							{
								// update references
								var foundFields = new HashSet<ISqlExpression>();
								QueryHelper.CollectDependencies(predicate, [join.Table.Source], foundFields);

								if (foundFields.Count > 0)
								{
									var toReplace = new Dictionary<IQueryElement, IQueryElement>(foundFields.Count);
									foreach (var expr in foundFields)
										toReplace.Add(expr, ((SqlColumn)expr).Expression);
									predicate.Replace(toReplace);
								}

								nestedWhereCond.Predicates.Add(predicate);
								join.Condition.Predicates.RemoveAt(i);
								i--;
								continue;
							}
						}
					}

					if (move)
					{
						(whereCond ??= where.EnsureConjunction()).Predicates.Add(predicate);
						join.Condition.Predicates.RemoveAt(i);
						i--;
					}
				}

				// this could result in empty condition, but it is fine - user created unsupported query
				return moved;
			}
		}

		bool CorrectRecursiveCteJoins(SelectQuery selectQuery)
		{
			var isModified = false;

			if (!_providerFlags.IsRecursiveCTEJoinWithConditionSupported && _recursiveCteClause != null)
			{
				for (int i = 0; i < selectQuery.From.Tables.Count; i++)
				{
					var ts = selectQuery.From.Tables[i];
					if (ts.Joins.Count > 0)
					{
						var join = ts.Joins[0];

						if (join.JoinType != JoinType.Inner)
							break;

						isModified = true;
						selectQuery.From.Tables.Insert(i + 1, join.Table);
						selectQuery.Where.ConcatSearchCondition(join.Condition);
						ts.Joins.RemoveAt(0);
						--i;
					}
				}
			}

			return isModified;
		}

		/// <summary>
		/// Transforms LEFT JOINs to INNER JOINs if possible.
		/// </summary>
		/// <param name="selectQuery"></param>
		/// <returns></returns>
		bool CorrectLeftJoins(SelectQuery selectQuery)
		{
			var joins = selectQuery.Select.From.Tables.SelectMany(t => t.Joins)
				.Where(j => j.JoinType is JoinType.Left or JoinType.Inner)
				.ToList();

			if (joins.Count == 0)
				return false;

			var isModified  = false;
			var nullability = NullabilityContext.GetContext(selectQuery);

			for (var i = 0; i < joins.Count; i++)
			{
				var join = joins[i];
				if (join.JoinType != JoinType.Left)
					continue;

				var hasStrictCondition = IsStrictCondition(nullability, selectQuery.Where.SearchCondition, join.Table.Source);
				if (!hasStrictCondition)
				{
					for (var j = i + 1; j < joins.Count; j++)
					{
						var nextJoin = joins[j];
						if (nextJoin.JoinType == JoinType.Inner)
						{
							if (IsStrictCondition(nullability, nextJoin.Condition, join.Table.Source))
							{
								hasStrictCondition = true;
								break;
							}
						}
					}
				}

				if (hasStrictCondition)
				{
					join.JoinType = JoinType.Inner;
					join.IsWeak   = false;
					isModified    = true;
					// reset nullability
					nullability = NullabilityContext.GetContext(selectQuery);
				}

			}

			return isModified;
		}

		bool IsStrictCondition(NullabilityContext nullability, SqlSearchCondition condition, ISqlTableSource testedSource)
		{
			if (condition.IsOr || condition.Predicates.Count > 10)
				return false;

			foreach (var predicate in condition.Predicates)
			{
				switch (predicate)
				{
					case SqlPredicate.IsNull isNullPredicate:
					{
						if (isNullPredicate.IsNot)
						{
							var source = ExtractSource(isNullPredicate.Expr1);
							if (source == testedSource)
							{
								var local = NullabilityContext.GetContext(source as SelectQuery);
								return local.CanBeNull(isNullPredicate.Expr1);
							}
						}

						break;
					}
					case SqlPredicate.ExprExpr exprExPredicate:
					{
						// an ordering comparison with UnknownAsValue == true (an inverted one, string.Compare, the LikeClr factory helpers)
						// reduces under CompareNulls.LikeClr with an `OR a IS NULL` arm, which a NULL satisfies
						if (exprExPredicate.Operator == SqlPredicate.Operator.Equal
							|| (exprExPredicate.Operator is SqlPredicate.Operator.Greater or SqlPredicate.Operator.Less or SqlPredicate.Operator.GreaterOrEqual or SqlPredicate.Operator.LessOrEqual
								&& (exprExPredicate.UnknownAsValue != true || _dataOptions.LinqOptions.CompareNulls != CompareNulls.LikeClr)))
						{
							var source = ExtractSource(exprExPredicate.Expr1);
							if (source == testedSource)
							{
								var local = NullabilityContext.GetContext(source as SelectQuery);
								if (!local.CanBeNull(exprExPredicate.Expr1) && IsNotNullable(exprExPredicate.Expr2) == true)
									return true;
							}

							source = ExtractSource(exprExPredicate.Expr2);
							if (source == testedSource)
							{
								var local = NullabilityContext.GetContext(source as SelectQuery);
								if (!local.CanBeNull(exprExPredicate.Expr2) && IsNotNullable(exprExPredicate.Expr1) == true)
									return true;
							}
						}

						break;
					}
				}

				bool? IsNotNullable(ISqlExpression expr)
				{
					if (expr is SqlValue value)
					{
						return value.Value != null;
					}

					var isValid = true;
					expr.VisitAll(e =>
					{
						if (!isValid)
							return;

						var exprSource = ExtractSource(expr);
						if (exprSource == null)
							return;

						if (nullability.CanBeNullSource(exprSource) == null)
							isValid = false;
					});

					if (!isValid)
						return null;

					return !nullability.CanBeNull(expr);
				}
			}

			return false;

			static ISqlTableSource? ExtractSource(ISqlExpression expr)
			{
				return expr switch
				{
					SqlColumn column          => column.Parent,
					SqlField field            => field.Table,
					SqlCteTableField cteField => cteField.Table,
					ISqlTableSource ts        => ts,
					_                         => null,
				};
			}
		}

		SelectQuery MoveMultiTablesToSubquery(SelectQuery selectQuery)
		{
			var joins = new List<SqlJoinedTable>(selectQuery.From.Tables.Count);
			foreach (var t in selectQuery.From.Tables)
			{
				joins.AddRange(t.Joins);
				t.Joins.Clear();
			}

			var subQuery = new SelectQuery();

			var tables = selectQuery.From.Tables.ToArray();
			selectQuery.From.Tables.Clear();

			var baseTable = new SqlTableSource(subQuery, "cross");
			baseTable.Joins.AddRange(joins);
			selectQuery.Select.From.Tables.Add(baseTable);
			subQuery.From.Tables.AddRange(tables);

			var sources     = new HashSet<ISqlTableSource>(tables.Select(static t => t.Source));
			var foundFields = new HashSet<ISqlExpression>();

			QueryHelper.CollectDependencies(_rootElement, sources, foundFields);

			var toReplace = new Dictionary<IQueryElement, IQueryElement>(foundFields.Count);
			foreach (var expr in foundFields)
				toReplace.Add(expr, subQuery.Select.AddColumn(expr));

			if (toReplace.Count > 0)
			{
				_rootElement.Replace(toReplace, subQuery.Select);
			}

			subQuery.DoNotRemove = true;

			return subQuery;
		}

		bool CorrectMultiTables(SelectQuery selectQuery)
		{
			if (_providerFlags.IsMultiTablesSupportsJoins)
				return false;

			var isModified = false;

			if (selectQuery.From.Tables.Count > 1)
			{
				if (QueryHelper.EnumerateJoins(selectQuery).Any())
				{
					MoveMultiTablesToSubquery(selectQuery);

					isModified = true;
				}
			}

			return isModified;
		}

		bool OptimizeColumns(SelectQuery selectQuery)
		{
			if (_parentSelect == null)
				return false;

			if (_currentSetOperator != null)
				return false;

			if (selectQuery.HasSetOperators)
				return false;

			var isModified = false;

			for (var index = 0; index < selectQuery.Select.Columns.Count; index++)
			{
				var c = selectQuery.Select.Columns[index];
				for (var nextIndex = index + 1; nextIndex < selectQuery.Select.Columns.Count; nextIndex++)
				{
					var nc = selectQuery.Select.Columns[nextIndex];

					if (ReferenceEquals(c.Expression, nc.Expression))
					{
						selectQuery.Select.Columns.RemoveAt(nextIndex);
						--nextIndex;

						NotifyReplaced(c, nc);

						isModified = true;
					}
				}
			}

			return isModified;
		}

		bool OptimizeJoins(SelectQuery selectQuery, ref List<SelectQuery>? doNotRemoveQueries)
		{
			var isModified = false;

			for (var i = selectQuery.From.Tables.Count - 1; i >= 0; i--)
			{
				var table = selectQuery.From.Tables[i];

				for (var index = 0; index < table.Joins.Count; index++)
				{
					var join = table.Joins[index];

					if (join.JoinType is JoinType.CrossApply or JoinType.OuterApply or JoinType.FullApply or JoinType.RightApply)
					{
						if (OptimizeApplyJoin(selectQuery, join, doNotEmulate: true, ref doNotRemoveQueries))
						{
							isModified = true;

							// the parent's sources moved into a derived table (#6338)
							if (!selectQuery.From.Tables.Contains(table))
								return true;
						}
					}

					// First run
					if (
						MoveSingleOuterJoinToSubQuery(
							selectQuery,
							join,
							ref doNotRemoveQueries,
							processMultiColumn: false,
							deduplicate: join.JoinType is JoinType.OuterApply && !_providerFlags.IsApplyJoinSupported,
							out var modified
						)
					)
					{
						table.Joins.RemoveAt(index);

						isModified = true;

						--index;
						continue;
					}

					isModified = isModified || modified;

					if (_isColumnsOptimized && join.JoinType is JoinType.CrossApply or JoinType.OuterApply or JoinType.FullApply or JoinType.RightApply)
					{
						if (OptimizeApplyJoin(selectQuery, join, doNotEmulate: false, ref doNotRemoveQueries))
						{
							isModified = true;

							// the parent's sources moved into a derived table (#6338)
							if (!selectQuery.From.Tables.Contains(table))
								return true;
						}
					}

					if (!_providerFlags.IsApplyJoinSupported && join.JoinType is JoinType.OuterApply || !_providerFlags.IsSupportsJoinWithoutCondition && join.Condition.IsTrue)
					{
						// last chance to remove apply join before finalizing query.
						if (MoveSingleOuterJoinToSubQuery(selectQuery, join, ref doNotRemoveQueries, processMultiColumn: _isColumnsOptimized, deduplicate: true, out modified))
						{
							table.Joins.RemoveAt(index);
							OptimizeInnerQueries(selectQuery, doNotRemoveQueries);

							isModified = true;

							--index;
							continue;
						}

						// A conditionless INNER JOIN renders as `JOIN ON 1=1`, which providers with
						// IsSupportsJoinWithoutCondition == false reject. Where the provider supports CROSS
						// JOIN, express it as one (the validator accepts CROSS). INNER ON 1=1 is always
						// equivalent to CROSS; LEFT ON 1=1 only when the joined source is guaranteed non-empty
						// (an aggregate without GROUP BY, e.g. a scalar COUNT carrier, yields exactly one row).
						// A HAVING clause breaks that guarantee — a no-GROUP BY aggregate with HAVING yields
						// zero rows when the predicate fails, so the LEFT JOIN is not equivalent to CROSS.
						if (join.Condition.IsTrue && _providerFlags.IsCrossJoinSupported
							&& (join.JoinType == JoinType.Inner
								|| (join is { JoinType: JoinType.Left, Table.Source: SelectQuery { HasGroupBy: false, HasHaving: false } aggSrc } && QueryHelper.IsAggregationQuery(aggSrc))))
						{
							join.JoinType = JoinType.Cross;

							if (join.Table.Joins.Count > 0)
							{
								// CROSS JOIN can't carry the joined subquery's own joins; lift them to the parent level
								for (var ij = 0; ij < join.Table.Joins.Count; ij++)
									table.Joins.Insert(index + ij + 1, join.Table.Joins[ij]);

								join.Table.Joins.Clear();
							}

							isModified = true;
						}

						isModified = isModified || modified;
					}
				}
			}

			if (isModified)
			{
				EnsureReferencesCorrected(selectQuery);
				_columnNestingCorrector.CorrectColumnNesting(selectQuery);

				OptimizeInnerQueries(selectQuery, doNotRemoveQueries);
			}

			return isModified;
		}

		void RemoveNonUsedOuterJoins(SelectQuery selectQuery)
		{
			for (var i = selectQuery.From.Tables.Count - 1; i >= 0; i--)
			{
				var table = selectQuery.From.Tables[i];

				for (var index = table.Joins.Count - 1; index >= 0; index--)
				{
					var join = table.Joins[index];

					if (join.JoinType is not (JoinType.Left or JoinType.OuterApply))
					{
						continue;
					}

					if (!QueryHelper.IsDependsOnSource(selectQuery, join.Table, [join]) && IsRemovableJoin(join))
					{
						table.Joins.RemoveAt(index);
					}
				}
			}
		}

		void CorrectEmptyInnerJoinsRecursive(SelectQuery selectQuery)
		{
			selectQuery.Visit(e =>
			{
				if (e is SelectQuery sq)
					CorrectEmptyInnerJoinsInQuery(sq);
			});
		}

		bool CorrectEmptyInnerJoinsInQuery(SelectQuery selectQuery)
		{
			var isModified = false;

			for (var queryTableIndex = 0; queryTableIndex < selectQuery.From.Tables.Count; queryTableIndex++)
			{
				var table = selectQuery.From.Tables[queryTableIndex];
				for (var joinIndex = 0; joinIndex < table.Joins.Count; joinIndex++)
				{
					var join = table.Joins[joinIndex];
					if (join is { JoinType: JoinType.Inner, Condition.IsTrue: true })
					{
						if (_providerFlags.IsCrossJoinSupported
							&& (table.Joins.Count > (_providerFlags.IsCrossJoinSyntaxRequired ? 0 : 1)
								|| !QueryHelper.IsDependsOnSource(selectQuery.Where, join.Table.Source)))
						{
							join.JoinType = JoinType.Cross;
							if (join.Table.Joins.Count > 0)
							{
								// move joins to the same level as parent table
								for (var ij = 0; ij < join.Table.Joins.Count; ij++)
								{
									table.Joins.Insert(joinIndex + ij + 1, join.Table.Joins[ij]);
								}

								join.Table.Joins.Clear();
							}

							isModified = true;
						}
						else
						{
							selectQuery.From.Tables.Insert(queryTableIndex + 1, join.Table);
							table.Joins.RemoveAt(joinIndex);

							// move joins INNER JOIN table from parent
							for (var ij = 0; ij < table.Joins.Count; ij++)
							{
								join.Table.Joins.Insert(ij, table.Joins[ij]);
							}

							table.Joins.Clear();

							--joinIndex;
							isModified = true;
						}
					}
				}
			}

			// Providers that require explicit CROSS JOIN syntax can't emit the comma (implicit
			// cartesian) FROM list, so fold any extra top-level FROM tables into CROSS JOINs on the
			// first table (e.g. YDB rejects `FROM a, b`).
			if (_providerFlags.IsCrossJoinSyntaxRequired && selectQuery.From.Tables.Count > 1)
			{
				var mainTable = selectQuery.From.Tables[0];

				while (selectQuery.From.Tables.Count > 1)
				{
					var crossTable = selectQuery.From.Tables[1];
					selectQuery.From.Tables.RemoveAt(1);

					mainTable.Joins.Add(new SqlJoinedTable(JoinType.Cross, crossTable, false));

					// a folded table's own joins must follow its CROSS JOIN, flat on the main table
					for (var ij = 0; ij < crossTable.Joins.Count; ij++)
						mainTable.Joins.Add(crossTable.Joins[ij]);
					crossTable.Joins.Clear();

					isModified = true;
				}
			}

			return isModified;
		}

		protected override ISqlExpression VisitSqlColumnExpression(SqlColumn column, ISqlExpression expression)
		{
			var saveIsExpression = _isExpression;

			_isExpression = true;
			expression = base.VisitSqlColumnExpression(column, expression);
			_isExpression = saveIsExpression;

			return expression;
		}

		protected internal override IQueryElement VisitSqlSearchCondition(SqlSearchCondition element)
		{
			var saveIsExpression = _isExpression;

			_isExpression = true;
			var result = base.VisitSqlSearchCondition(element);
			_isExpression = saveIsExpression;

			return result;
		}

		protected internal override IQueryElement VisitSqlSetExpression(SqlSetExpression element)
		{
			var saveIsExpression = _isExpression;

			_isExpression = true;
			var result = base.VisitSqlSetExpression(element);
			_isExpression = saveIsExpression;

			return result;
		}

		static bool IsLimitedToOneRecord(SelectQuery parentQuery, SelectQuery selectQuery, EvaluationContext context)
		{
			// every branch of a set operation contributes rows, whatever limits the first branch
			if (selectQuery.HasSetOperators)
				return false;

			if (selectQuery.Select.TakeValue != null &&
			    selectQuery.Select.TakeValue.TryEvaluateExpression(context, out var takeValue))
			{
				if (takeValue is int intValue)
				{
					return intValue == 1;
				}
			}

			if (QueryHelper.IsAggregationQuery(selectQuery))
				return true;

			// a query without FROM yields at most one row, whatever its column count (#6326)
			if (selectQuery.HasNoTables)
				return true;

			if (selectQuery.HasWhere)
			{
				var keys = new List<IList<ISqlExpression>>();
				QueryHelper.CollectUniqueKeys(selectQuery, true, keys);

				if (keys.Count > 0)
				{
					var outerSources = QueryHelper.EnumerateAccessibleSources(parentQuery)
						.Where(s => s != selectQuery)
						.ToList();

					var innerSources = QueryHelper.EnumerateAccessibleSources(selectQuery).ToList();

					var toIgnore = new List<ISqlTableSource>() { selectQuery };

					var foundEquality = new List<ISqlExpression>();
					foreach (var p in selectQuery.Where.SearchCondition.Predicates)
					{
						if (p is SqlPredicate.ExprExpr { Operator: SqlPredicate.Operator.Equal } equality)
						{
							var left  = QueryHelper.UnwrapNullablity(equality.Expr1);
							var right = QueryHelper.UnwrapNullablity(equality.Expr2);

							if (!left.Equals(right))
							{
								if (QueryHelper.IsDependsOnSources(left, outerSources, toIgnore) && QueryHelper.IsDependsOnSources(right, innerSources))
									foundEquality.Add(right);
								else if (QueryHelper.IsDependsOnSources(right, outerSources, toIgnore) && QueryHelper.IsDependsOnSources(left, innerSources))
									foundEquality.Add(left);
							}
						}
					}

					// all keys should be matched
					if (keys.Exists(kl => kl.All(k => foundEquality.Contains(k))))
						return true;
				}
			}

			return false;
		}

		int CountUsage(SelectQuery rootQuery, SqlColumn column)
		{
			IQueryElement root = rootQuery;
			if (_rootElement is not SqlSelectStatement)
			{
				root = _rootElement;
			}

			var counter = 1;

			if (!_movingComplexityVisitor.IsAllowedToMove(_providerFlags, column, MovingComplexityVisitor.TestMode.CountUsage, root, [column.Parent]))
			{
				counter = 2;
			}

			return counter;
		}

		// A plain reference count, unlike CountUsage, which also refuses a single use the provider cannot place
		// (a subquery in ORDER BY or in a predicate); same root as CountUsage, so DML setters count.
		int CountReferences(SelectQuery consumer, SqlColumn column, IQueryElement source)
		{
			IQueryElement root = consumer;
			if (_rootElement is not SqlSelectStatement)
			{
				root = _rootElement;
			}

			var count = 0;

			root.VisitParentFirstAll(e =>
			{
				if (ReferenceEquals(e, source))
					return false;

				if (ReferenceEquals(e, column))
				{
					++count;
					return false;
				}

				return true;
			});

			return count;
		}

		bool IsSubqueryColumnUsedMoreThanOnce(SelectQuery consumer, SqlColumn column, IQueryElement source)
		{
			return column.Expression.Find(QueryElementType.SqlQuery) != null
				&& CountReferences(consumer, column, source) > 1;
		}

		bool HasSubqueryColumnUsedMoreThanOnce(SelectQuery consumer, SelectQuery source)
		{
			foreach (var column in source.Select.Columns)
			{
				if (IsSubqueryColumnUsedMoreThanOnce(consumer, column, source))
					return true;
			}

			return false;
		}

		// BasicSqlOptimizer chooses the UPDATE / DELETE form from the shape of the statement's query and of the queries it selects
		// from, where it looks for the target (FindTableSource).
		bool IsDmlStatementSource(SelectQuery query)
		{
			return DmlStatementQuery is { } statementQuery
				&& EnumerateSelectedFrom(statementQuery).Any(q => ReferenceEquals(q, query));
		}

		SelectQuery? DmlStatementQuery => _rootElement is SqlStatement and not SqlSelectStatement ? ((SqlStatement)_rootElement).SelectQuery : null;

		// an APPLY body is not selected from: the UPDATE's own APPLY body becomes its SET subquery
		static IEnumerable<SelectQuery> EnumerateSelectedFrom(SelectQuery query)
		{
			yield return query;

			foreach (var table in query.From.Tables)
			{
				foreach (var selected in EnumerateSelectedFrom(table))
					yield return selected;
			}
		}

		static IEnumerable<SelectQuery> EnumerateSelectedFrom(SqlTableSource table)
		{
			if (table.Source is SelectQuery source)
			{
				foreach (var selected in EnumerateSelectedFrom(source))
					yield return selected;
			}

			foreach (var join in table.Joins)
			{
				if (join.JoinType is JoinType.CrossApply or JoinType.OuterApply or JoinType.RightApply or JoinType.FullApply)
					continue;

				foreach (var selected in EnumerateSelectedFrom(join.Table))
					yield return selected;
			}
		}

		// #6338: merging a FROM-less query substitutes its column expressions at every reference, so a column holding a
		// subquery used more than once would run that subquery once per reference. The merge is refused where the kept
		// derived table is valid: with APPLY, or with unlimited correlation outside an APPLY body - inside one, a provider
		// without APPLY needs the FROM-less body to remove the APPLY, except the UPDATE's own APPLY, which becomes the SET
		// subquery.
		bool IsFromLessMergeCloning(SelectQuery consumer, SelectQuery fromLess)
		{
			if (IsDmlStatementSource(consumer))
				return false;

			return IsCorrelatedDerivedTableAllowed() && HasSubqueryColumnUsedMoreThanOnce(consumer, fromLess);
		}

		bool IsCorrelatedDerivedTableAllowed()
		{
			if (_providerFlags.IsApplyJoinSupported)
				return true;

			if (_providerFlags.SupportedCorrelatedSubqueriesLevel != null)
				return false;

			return _applyDepth == 0 || (_applyDepth == 1 && IsJoinedToUpdateQuery(_outerApplySelect));
		}

		// A derived table over the query's own sources is correlated when its column reads a row outside the query. Outside an
		// APPLY body (EXISTS, IN) it stays there, so a limited correlation level rejects it even with APPLY (Access LibRed).
		bool IsDerivedTableColumnAllowed(SelectQuery query, ISqlExpression expression)
		{
			if (!QueryHelper.IsDependsOnOuterSources(expression, currentSources: QueryHelper.EnumerateAccessibleSources(query).ToList()))
				return true;

			return _applyDepth == 0
				? _providerFlags.SupportedCorrelatedSubqueriesLevel == null
				: IsCorrelatedDerivedTableAllowed();
		}

		// A FROM-less source that MoveSingleOuterJoinToSubQuery inlines at every reference (never empty, no aggregate) and
		// whose subquery column is used more than once.
		bool IsClonedNeverEmptyFromLessSource(SelectQuery parentQuery, SqlJoinedTable join, SelectQuery joinQuery)
		{
			if (!joinQuery.HasNoTables
				|| !join.Condition.IsTrue
				|| IsDmlStatementSource(parentQuery)
				|| QueryHelper.IsAggregationQuery(joinQuery)
				|| !IsNeverEmpty(joinQuery))
			{
				return false;
			}

			return HasSubqueryColumnUsedMoreThanOnce(parentQuery, joinQuery);
		}

		bool IsJoinedToUpdateQuery(SelectQuery? source)
		{
			return source != null
				&& _updateQuery != null
				&& _updateQuery.From.Tables.Exists(t => t.Joins.Exists(j => ReferenceEquals(j.Table.Source, source)));
		}

		// TryLiftFromLessApplySource does not lift an APPLY of a query a DML statement selects from; of those only the UPDATE's
		// APPLY still goes away, as the SET subquery
		bool IsFromLessApplyBodyLifted(SelectQuery body)
		{
			if (!IsLiftableFromLessApplyBody(body, out _))
				return false;

			return !IsJoinedToDmlStatementSource(body) || IsJoinedToUpdateQuery(body);
		}

		bool IsJoinedToDmlStatementSource(SelectQuery source)
		{
			return DmlStatementQuery is { } statementQuery
				&& EnumerateSelectedFrom(statementQuery).Any(q => q.From.Tables.Exists(t => t.Joins.Exists(j => ReferenceEquals(j.Table.Source, source))));
		}

		static bool IsInSelectPart(SelectQuery rootQuery, SqlColumn column)
		{
			var result = rootQuery.Select.HasElement(column);
			return result;
		}

		static bool IsInOrderByPart(SelectQuery rootQuery, SqlColumn column)
		{
			var result = rootQuery.OrderBy.HasElement(column);
			return result;
		}

		static bool IsInsideAggregate(IQueryElement testedElement, SqlColumn column)
		{
			bool result = false;

			testedElement.VisitParentFirstAll(e =>
			{
				// do not search in the same query
				if (QueryHelper.IsAggregationFunction(e))
				{
					result = result || null != e.Find(1, (_, te) => ReferenceEquals(te, column));
					return false;
				}

				return !result;
			});

			return result;
		}

		void MoveDuplicateUsageToSubQuery(SelectQuery query, ref List<SelectQuery>? doNotRemoveQueries)
		{
			var subQuery = new SelectQuery();

			doNotRemoveQueries ??= new();
			doNotRemoveQueries.Add(subQuery);

			_dedupQueries ??= new();
			_dedupQueries.Add(subQuery);

			subQuery.From.Tables.AddRange(query.From.Tables);

			query.Select.From.Tables.Clear();
			_ = query.Select.From.Table(subQuery);

			_columnNestingCorrector.CorrectColumnNesting(query);
		}

		void MoveToSubQuery(SelectQuery query)
		{
			var subQuery = MoveTablesToSubQuery(query);
		}

		SelectQuery MoveTablesToSubQuery(SelectQuery query)
		{
			var subQuery = new SelectQuery();

			subQuery.From.Tables.AddRange(query.From.Tables);

			query.Select.From.Tables.Clear();
			_ = query.Select.From.Table(subQuery);

			if (query.HasOrderBy)
			{
				subQuery.OrderBy.Items.AddRange(query.OrderBy.Items);
				query.OrderBy.Items.Clear();
			}

			if (query.HasGroupBy)
			{
				subQuery.GroupBy.Items.AddRange(query.GroupBy.Items);
				query.GroupBy.Items.Clear();
			}

			if (query.HasWhere)
			{
				subQuery.Where.SearchCondition.Predicates.AddRange(query.Where.SearchCondition.Predicates);
				subQuery.Where.SearchCondition.IsOr = query.Where.SearchCondition.IsOr;
				query.Where.SearchCondition.Predicates.Clear();
			}

			if (query.HasHaving)
			{
				subQuery.Having.SearchCondition.Predicates.AddRange(query.Having.SearchCondition.Predicates);
				subQuery.Having.SearchCondition.IsOr = query.Having.SearchCondition.IsOr;
				query.Having.SearchCondition.Predicates.Clear();
			}

			if (query.IsDistinct)
			{
				subQuery.Select.IsDistinct = true;
				query.Select.IsDistinct    = false;
				// move DISTINCT ON keys down with the modifier and clear them from the source query
				subQuery.Select.DistinctOn = query.Select.DistinctOn;
				query.Select.DistinctOn    = null;
			}

			_columnNestingCorrector.CorrectColumnNesting(query);

			return subQuery;
		}

		bool MoveSingleOuterJoinToSubQuery(SelectQuery parentQuery, SqlJoinedTable join, ref List<SelectQuery>? doNotRemoveQueries, bool processMultiColumn, bool deduplicate, out bool isModified)
		{
			isModified = false;

			if (
				join.JoinType is not (
					JoinType.OuterApply or
					JoinType.Left or
					JoinType.CrossApply or
					JoinType.Inner
				)
			)
			{
				return false;
			}

			if (join.Table.HasJoins)
			{
				return false;
			}

			if (join.Table.Source is not SelectQuery { HasNoColumns: false } joinQuery)
			{
				return false;
			}

			// #6326: a FROM-less DoNotRemove query (AsSubQuery) would be replaced by its expressions, computed at every reference;
			// where APPLY can compute them it stays the APPLY that does it once
			if (joinQuery is { DoNotRemove: true, HasNoTables: true }
				&& join.JoinType is JoinType.OuterApply or JoinType.CrossApply
				&& _providerFlags is { IsApplyJoinSupported: true, IsCorrelatedProjectionInApplySupported: true })
			{
				return false;
			}

			bool? isSingleRecord = null;

			if (join.Cardinality.HasFlag(SourceCardinality.One))
				isSingleRecord = true;

			if (join.JoinType is JoinType.CrossApply or JoinType.Inner)
			{
				if (!join.IsSubqueryExpression)
				{
					return false;
				}

				isSingleRecord = true;
			}

			var evaluationContext = new EvaluationContext();

			// #6338: deduplicated through a derived table below whatever its column count, instead of staying an APPLY
			var dedupeFromLess = IsClonedNeverEmptyFromLessSource(parentQuery, join, joinQuery);

			if (!joinQuery.IsSingleColumn && !dedupeFromLess)
			{
				if (!processMultiColumn)
					return false;

				if (join.JoinType == JoinType.Left)
				{
					if (_providerFlags.IsSupportsJoinWithoutCondition || join.Condition.Predicates.Count > 0)
						return false;
				}

				if (_providerFlags.IsApplyJoinSupported)
				{
					// provider can handle this query
					return false;
				}
			}

			if (!(isSingleRecord == true || IsLimitedToOneRecord(parentQuery, joinQuery, evaluationContext)))
				return false;

			// do not move to subquery expression if update table in the query.
			if (_updateTable != null && joinQuery.HasElement(_updateTable))
				return false;

			if (!joinQuery.HasNoTables)
			{
				if (!SqlProviderHelper.IsValidQuery(joinQuery, parentQuery: parentQuery, fakeJoin: null, columnSubqueryLevel: 0, _providerFlags, out _))
					return false;
			}

			if (join.JoinType is JoinType.OuterApply)
			{
				foreach (var column in joinQuery.Select.Columns)
				{
					if (!_movingComplexityVisitor.IsAllowedToMove(_providerFlags, column, MovingComplexityVisitor.TestMode.TestingSubqueryExpression, parentQuery, [joinQuery]) || !IsValidForOrderBy(parentQuery, joinQuery, true))
					{
						if (!deduplicate && !dedupeFromLess)
							return false;

						if (!SqlProviderHelper.IsValidQuery(joinQuery, parentQuery : parentQuery, fakeJoin : null, columnSubqueryLevel : 0, _providerFlags, out _))
							return false;

						MoveDuplicateUsageToSubQuery(parentQuery, ref doNotRemoveQueries);
						isModified = true;

						break;
					}
				}
			}

			if (joinQuery.Select.Columns.Count > 1 && joinQuery.Select.IsDistinct && !joinQuery.Select.IsDistinctOn)
			{
				if (!SqlProviderHelper.IsValidQuery(joinQuery, parentQuery: parentQuery, fakeJoin: null, columnSubqueryLevel: 1, _providerFlags, out _))
					return false;

				MoveToSubQuery(joinQuery);
				isModified = true;
			}

			foreach (var testedColumn in joinQuery.Select.Columns)
			{
				// where we can start analyzing that we can move join to subquery

				// a FROM-less query is one row, so its columns are not counted - except a subquery used more than once (#6338),
				// which is deduplicated through a derived table on every run, APPLY or not; no correlation-level / APPLY-depth
				// gate as in IsFromLessMergeCloning: deduplication checks IsValidQuery first
				var usageCount = !joinQuery.HasNoTables
					? CountUsage(parentQuery, testedColumn)
					: !IsDmlStatementSource(parentQuery)
						&& IsSubqueryColumnUsedMoreThanOnce(parentQuery, testedColumn, joinQuery)
						? 2
						: 1;
				var isUnique   = usageCount <= 1;

				if (!isUnique && !deduplicate && !joinQuery.HasNoTables)
				{
					return false;
				}

				if (!isUnique)
				{
					if (join.JoinType == JoinType.Left)
					{
						if (_providerFlags.IsSupportsJoinWithoutCondition || !join.Condition.IsTrue)
							return false;
					}

					if (_updateQuery != parentQuery)
					{
						if (SqlProviderHelper.IsValidQuery(joinQuery, parentQuery: parentQuery, fakeJoin: null, columnSubqueryLevel: 0, _providerFlags, out _))
						{
							MoveDuplicateUsageToSubQuery(parentQuery, ref doNotRemoveQueries);

							// will be processed in the next step
							isModified = true;
						}
					}
				}
				else
				{
					if (!IsInSelectPart(parentQuery, testedColumn))
					{
						var moveToSubquery = IsInOrderByPart(parentQuery, testedColumn) && !_providerFlags.IsSubQueryOrderBySupported;
						if (moveToSubquery)
						{
							MoveToSubQuery(parentQuery);
							isModified = true;
						}
					}
					else
					{
						// Handling Update case, when column used several times in Update statement. Check StringJoinAssociationSubqueryUpdate1 test for details.
						if (_providerFlags.IsApplyJoinSupported && _updateQuery != null)
						{
							if (_updateQuery.Find(testedColumn, (tc, e) => e is SqlColumn col && col.Expression.AnyElement(ce => ReferenceEquals(ce, tc))) is SqlColumn found)
							{
								var updateUsage = CountUsage(_updateQuery, found);
								if (updateUsage > 1)
									return false;
							}
						}
					}
				}

				if (QueryHelper.IsAggregationFunction(testedColumn.Expression))
				{
					if (!_providerFlags.AcceptsOuterExpressionInAggregate && IsInsideAggregate(parentQuery.Select, testedColumn))
					{
						if (_providerFlags.IsApplyJoinSupported)
						{
							return false;
						}

						MoveToSubQuery(parentQuery);
						isModified = true;
					}

					if (!_providerFlags.IsCountSubQuerySupported)
					{
						return false;
					}
				}

			}

			// a never-empty FROM-less query without an aggregate is exactly one row: its columns are the expressions
			// themselves, no subquery needed (Access rejects a FROM-less subquery)
			if (join.Condition.IsTrue && joinQuery.HasNoTables && IsNeverEmpty(joinQuery) && !QueryHelper.IsAggregationQuery(joinQuery))
			{
				foreach (var column in joinQuery.Select.Columns)
				{
					NotifyReplaced(column.Expression, column);
				}

				isModified = true;

				return true;
			}

			// moving whole join to subquery

			joinQuery.Where.ConcatSearchCondition(join.Condition);

			// replacing column with subquery

			for (var index = joinQuery.Select.Columns.Count - 1; index >= 0; index--)
			{
				var queryToReplace = joinQuery;
				var testedColumn   = joinQuery.Select.Columns[index];

				// cloning if there are many columns
				if (index > 0)
				{
					queryToReplace = joinQuery.Clone();
				}

				if (queryToReplace.Select.Columns.Count > 1)
				{
					var sourceColumn = queryToReplace.Select.Columns[index];
					queryToReplace.Select.Columns.Clear();
					queryToReplace.Select.Columns.Add(sourceColumn);
				}

				isModified = true;

				NotifyReplaced(queryToReplace, testedColumn);
			}

			return true;
		}

		void OptimizeInnerQueries(SelectQuery selectQuery, List<SelectQuery>? doNotRemoveQueries)
		{
			var queries = QueryHelper.EnumerateAccessibleSources(selectQuery).OfType<SelectQuery>().ToList();
			foreach (var sq in queries)
			{
				var nullabilityContext = NullabilityContext.GetContext(sq);
				foreach (var column in sq.Select.Columns)
				{
					var optimized = _expressionOptimizerVisitor.Optimize(_evaluationContext, nullabilityContext, _dataOptions, _mappingSchema, column.Expression, visitQueries: false, reducePredicates: false);

					if (!ReferenceEquals(optimized, column.Expression))
					{
						column.Expression = (ISqlExpression)optimized;
						doNotRemoveQueries?.Clear();
					}
				}
			}
		}

		protected override IQueryElement VisitNestedStatement(SqlStatement statement)
		{
			// The statement of a data-modifying table source is a root of its own, not a subquery of the CTE body that reads it.
			var saveParent = _parentSelect;
			_parentSelect = null;

			var newElement = base.VisitNestedStatement(statement);

			_parentSelect = saveParent;

			return newElement;
		}

		protected internal override IQueryElement VisitCteClause(CteClause element)
		{
			var saveRecursiveCte     = _recursiveCteClause;
			var saveCurrentCteClause = _currentCteClause;
			if (element.IsRecursive)
				_recursiveCteClause = element;

			var saveParent = _parentSelect;
			_parentSelect = null;
			_currentCteClause = element;

			var newElement = base.VisitCteClause(element);

			_parentSelect = saveParent;

			_currentCteClause   = saveCurrentCteClause;
			_recursiveCteClause = saveRecursiveCte;

			return newElement;
		}

		protected internal override IQueryElement VisitExistsPredicate(SqlPredicate.Exists predicate)
		{
			var saveInExpression = _isExpression;
			_isExpression = false;

			var result = base.VisitExistsPredicate(predicate);

			_isExpression = saveInExpression;

			if (!ReferenceEquals(result, predicate))
				return Visit(predicate);

			var sq = predicate.SubQuery;

			// We can safely optimize out Distinct (but not DISTINCT ON — clearing only IsDistinct would leave the ON
			// list dangling; EXISTS ignores distinctness/ordering anyway, so leaving it intact is harmless).
			if (sq.Select.IsDistinct && !sq.Select.IsDistinctOn)
			{
				sq.Select.IsDistinct = false;
			}

			if (!sq.HasGroupBy && !sq.HasSetOperators)
			{
				// non aggregation columns can be removed
				for (int i = sq.Select.Columns.Count - 1; i >= 0; i--)
				{
					var colum = sq.Select.Columns[i];
					if (!QueryHelper.ContainsAggregationFunction(colum.Expression))
					{
						sq.Select.Columns.RemoveAt(i);
					}
				}
			}

			RemoveNonUsedOuterJoins(sq);

			return predicate;
		}

		#region Helpers

		sealed class MovingComplexityVisitor : QueryElementVisitor
		{
			ISqlExpression   _expressionToCheck = default!;
			IQueryElement?[] _ignore            = default!;
			SqlProviderFlags _sqlProviderFlags  = default!;
			int              _foundCount;
			int              _multiplier;
			bool             _notAllowedScope;
			TestMode         _testMode;
			bool             _isSubqueryInsideCondition;

			[Flags]
			public enum TestMode
			{
				None                      = 0,
				CountUsage                = 1 << 0,
				TestingSubqueryExpression = 1 << 2,
			}

			public bool DoNotAllow { get; private set; }

			public MovingComplexityVisitor() : base(VisitMode.ReadOnly)
			{
			}

			public override void Cleanup()
			{
				_ignore            = default!;
				_expressionToCheck = default!;
				DoNotAllow         = default;
				_sqlProviderFlags  = default!;
				_multiplier        = 1;
				_testMode          = TestMode.None;

				_notAllowedScope           = false;
				_isSubqueryInsideCondition = false;

				_foundCount = 0;

				base.Cleanup();
			}

			public bool IsAllowedToMove(SqlProviderFlags sqlProviderFlags, ISqlExpression testExpression, TestMode testMode, IQueryElement parent, params IQueryElement?[] ignore)
			{
				Cleanup();

				_sqlProviderFlags  = sqlProviderFlags;
				_ignore            = ignore;
				_expressionToCheck = testExpression;
				_testMode          = testMode;

				Visit(parent);

				return !DoNotAllow;
			}

			public override IQueryElement? Visit(IQueryElement? element)
			{
				if (element == null)
					return null;

				if (DoNotAllow)
					return element;

				if (_ignore.Contains(element, Utils.ObjectReferenceEqualityComparer<IQueryElement?>.Default))
					return element;

				if (ReferenceEquals(element, _expressionToCheck))
				{
					if (_notAllowedScope)
					{
						DoNotAllow = true;
						return element;
					}

					if (!_sqlProviderFlags.IsSubqueryExpressionInsidePredicateSupported && _isSubqueryInsideCondition)
					{
						if (_testMode.HasFlag(TestMode.TestingSubqueryExpression) || _expressionToCheck is SqlColumn { Expression: SelectQuery })
						{
							DoNotAllow = true;
							return element;
						}
					}

					_foundCount += _multiplier;

					if (_testMode.HasFlag(TestMode.CountUsage) && _foundCount > 1)
					{
						DoNotAllow = true;
						return element;
					}

					return element;
				}

				return base.Visit(element);
			}

			protected internal override IQueryElement VisitSqlOrderByItem(SqlOrderByItem element)
			{
				if (element.IsPositioned)
				{
					// do not count complexity for positioned order item
					if (ReferenceEquals(element.Expression, _expressionToCheck))
						return element;
				}

				if (!_sqlProviderFlags.IsOrderByAggregateSubquerySupported)
				{
					using (DoNotAllowScope(true))
					{
						return base.VisitSqlOrderByItem(element);
					}
				}

				return base.VisitSqlOrderByItem(element);
			}

			protected internal override IQueryElement VisitInListPredicate(SqlPredicate.InList predicate)
			{
				using var scope = DoNotAllowScope(predicate.Expr1.ElementType == QueryElementType.SqlObjectExpression);
				return base.VisitInListPredicate(predicate);
			}

			protected internal override IQueryElement VisitSqlCoalesceExpression(SqlCoalesceExpression element)
			{
				if (!_sqlProviderFlags.IsSimpleCoalesceSupported)
					++_multiplier;

				var saveIsSubqueryInsideCondition = _isSubqueryInsideCondition;

				_isSubqueryInsideCondition = true;

				base.VisitSqlCoalesceExpression(element);

				_isSubqueryInsideCondition = saveIsSubqueryInsideCondition;

				if (!_sqlProviderFlags.IsSimpleCoalesceSupported)
					--_multiplier;

				return element;
			}

			protected internal override IQueryElement VisitSqlConcatExpression(SqlConcatExpression element)
			{
				var saveIsSubqueryInsideCondition = _isSubqueryInsideCondition;

				_isSubqueryInsideCondition = true;

				base.VisitSqlConcatExpression(element);

				_isSubqueryInsideCondition = saveIsSubqueryInsideCondition;

				return element;
			}

			protected internal override IQueryElement VisitIsNullPredicate(SqlPredicate.IsNull predicate)
			{
				var saveIsSubqueryInsideCondition = _isSubqueryInsideCondition;
				_isSubqueryInsideCondition = true;

				base.VisitIsNullPredicate(predicate);

				_isSubqueryInsideCondition = saveIsSubqueryInsideCondition;
				return predicate;
			}

			protected internal override IQueryElement VisitExprExprPredicate(SqlPredicate.ExprExpr predicate)
			{
				var saveIsSubqueryInsideCondition = _isSubqueryInsideCondition;
				_isSubqueryInsideCondition = predicate.Expr1.IsNullValue || predicate.Expr2.IsNullValue;

				base.VisitExprExprPredicate(predicate);

				_isSubqueryInsideCondition = saveIsSubqueryInsideCondition;
				return predicate;
			}

			readonly struct DoNotAllowScopeStruct : IDisposable
			{
				readonly MovingComplexityVisitor _visitor;
				readonly bool                    _saveValue;

				public DoNotAllowScopeStruct(MovingComplexityVisitor visitor, bool? doNotAllow)
				{
					_visitor   = visitor;
					_saveValue = visitor._notAllowedScope;
					if (doNotAllow != null)
						visitor._notAllowedScope = doNotAllow.Value;
				}

				public void Dispose()
				{
					_visitor._notAllowedScope = _saveValue;
				}
			}

			DoNotAllowScopeStruct DoNotAllowScope(bool? doNotAllow)
			{
				return new DoNotAllowScopeStruct(this, doNotAllow);
			}
		}

		sealed class MovingOuterPredicateVisitor : QueryElementVisitor
		{
			SelectQuery                          _forQuery       = default!;
			ISqlPredicate                        _predicate      = default!;
			IReadOnlyCollection<ISqlTableSource> _currentSources = default!;

			public MovingOuterPredicateVisitor() : base(VisitMode.Transform)
			{
			}

			public ISqlPredicate CorrectReferences(SelectQuery forQuery, IReadOnlyCollection<ISqlTableSource> currentSources, ISqlPredicate predicate)
			{
				_forQuery       = forQuery;
				_predicate      = predicate;
				_currentSources = currentSources;

				return (ISqlPredicate)Visit(predicate);
			}

			public override void Cleanup()
			{
				_forQuery       = default!;
				_predicate      = default!;
				_currentSources = default!;

				base.Cleanup();
			}

			[return: NotNullIfNotNull(nameof(element))]
			public override IQueryElement? Visit(IQueryElement? element)
			{
				if (ReferenceEquals(element, _predicate))
					return base.Visit(element);

				// SelectQuery is an ISqlExpression too (e.g. the operand of an IN/EXISTS subquery), but it must not be
				// hoisted into a column - recurse into it so only the inner-only leaves get corrected.
				if (element is ISqlExpression sqlExpr and not SqlSearchCondition and not SelectQuery)
				{
					if (QueryHelper.IsDependsOnSources(sqlExpr, _currentSources) && !QueryHelper.IsDependsOnOuterSources(sqlExpr, currentSources: _currentSources))
					{
						if (sqlExpr is SqlColumn column && column.Parent == _forQuery)
							return sqlExpr;

						var withoutNullabilityCheck = sqlExpr;

						var nullabilityExpression = sqlExpr as SqlNullabilityExpression;
						if (nullabilityExpression != null)
							withoutNullabilityCheck = nullabilityExpression.SqlExpression;

						var newExpr = (ISqlExpression)_forQuery.Select.AddColumn(withoutNullabilityCheck);

						if (nullabilityExpression != null)
							newExpr = SqlNullabilityExpression.ApplyNullability(newExpr, nullabilityExpression.CanBeNull);

						return newExpr;
					}

					return element;
				}

				return base.Visit(element);
			}

			protected internal override IQueryElement VisitExistsPredicate(SqlPredicate.Exists predicate)
			{
				// JoinOptimizeTests.OuterApplyOptimizationWithOrPredicateAndAnySubquery test
				return predicate;
			}
		}

		#endregion

	}
}
