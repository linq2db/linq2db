using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;

using LinqToDB.Internal.Common;
using LinqToDB.Internal.SqlProvider;

namespace LinqToDB.Internal.SqlQuery.Visitors
{
	public class SqlQueryValidatorVisitor : QueryElementVisitor
	{
		SelectQuery?                  _parentQuery;
		SqlJoinedTable?               _fakeJoin;
		SqlProviderFlags              _providerFlags = default!;
		int?                          _columnSubqueryLevel;
		bool                          _isColumnSubqueryEntry;
		Stack<ISqlExpression>?        _ignoredExpressions;
		List<ISqlTableSource>?        _currentSources;

		bool    _isValid;
		bool    _inExpression;
		string? _errorMessage;

		public bool IsValid
		{
			get => _isValid;
		}

		public string? ErrorMessage
		{
			get => _errorMessage;
		}

		public SqlQueryValidatorVisitor() : base(VisitMode.ReadOnly)
		{
		}

		public override void Cleanup()
		{
			_parentQuery            = null;
			_fakeJoin               = null;
			_providerFlags          = default!;
			_isValid                = true;
			_inExpression           = false;
			_columnSubqueryLevel    = default;
			_isColumnSubqueryEntry  = false;
			_errorMessage           = default!;
			_ignoredExpressions     = null;
			_currentSources         = null;

			base.Cleanup();
		}

		public void SetInvalid(string errorMessage)
		{
			_isValid      = false;
			_errorMessage = errorMessage;
		}

		bool IsSubquery(SelectQuery selectQuery)
		{
			if (_parentQuery == null)
				return false;
			if (selectQuery == _parentQuery) 
				return false;

			return true;
		}

		public bool IsValidQuery(IQueryElement element,
			SelectQuery?                       parentQuery,
			SqlJoinedTable?                    fakeJoin,
			int?                               columnSubqueryLevel,
			SqlProviderFlags                   providerFlags,
			out string?                        errorMessage)
		{
			_isValid             = true;
			_inExpression        = false;
			_errorMessage        = default!;
			_parentQuery         = parentQuery;
			_fakeJoin            = fakeJoin;
			_providerFlags       = providerFlags;
			_columnSubqueryLevel = columnSubqueryLevel;

			Visit(element);

			errorMessage = _errorMessage;

			return IsValid;
		}

		public bool IsValidSubQuery(SelectQuery selectQuery, [NotNullWhen(false)] out string? errorMessage)
		{
			bool? isDependedOnOuterSources = null;

			bool IsDependsOnOuterSources()
			{
				isDependedOnOuterSources ??= QueryHelper.IsDependsOnOuterSources(selectQuery);

				return isDependedOnOuterSources.Value;
			}

			// Expression-position correlated subqueries. VisitSqlSearchCondition nulls
			// _columnSubqueryLevel, so the column-position block below never sees subqueries
			// embedded in WHERE/HAVING/ON expressions (EXISTS, IN, scalar comparisons). Level-0
			// non-APPLY providers (ClickHouse, YDB) don't support general correlated subqueries
			// and have no APPLY fallback, so reject here regardless of slot — except the simple
			// correlated forms the provider explicitly allows (IsSupportedSimpleCorrelatedSubqueries).
			if (_inExpression
				&& _providerFlags.SupportedCorrelatedSubqueriesLevel == 0
				&& !_providerFlags.IsApplyJoinSupported
				&& IsDependsOnOuterSources()
				&& !(_providerFlags.IsSupportedSimpleCorrelatedSubqueries && IsSimpleCorrelatedSubquery(selectQuery)))
			{
				errorMessage = ErrorHelper.Error_Correlated_Subqueries;
				return false;
			}

			if (_columnSubqueryLevel != null)
			{
				if (!_providerFlags.IsSubQueryColumnSupported)
				{
					errorMessage = ErrorHelper.Error_Subquery_in_Column;
					return false;
				}

				if (_providerFlags.IsFromRequiredForSubQueryColumn && _parentQuery?.From.Tables.Count == 0)
				{
					errorMessage = ErrorHelper.Error_Subquery_in_Fromless_Select;
					return false;
				}

				if (!_providerFlags.IsSubQueryTakeSupported && selectQuery.Select.TakeValue != null)
				{
					errorMessage = ErrorHelper.Error_Take_in_Subquery;
					return false;
				}

				if (!_providerFlags.IsCorrelatedSubQueryTakeSupported && selectQuery.Select.TakeValue != null)
				{
					if (IsDependsOnOuterSources())
					{
						errorMessage = ErrorHelper.Error_Take_in_Correlated_Subquery;
						return false;
					}
				}

				// The level limit constrains column-position correlated subqueries. On
				// APPLY-supporting providers the renderer expresses FROM-correlated derived
				// tables as APPLY (lateral) joins — those aren't "correlated subqueries" in
				// the provider's sense, so the limit shouldn't apply. Skipping the check here
				// (rather than suppressing the FROM-clause level-bump) keeps `_columnSubqueryLevel`
				// reflecting actual nesting depth while moving the policy next to where it's enforced.
				if (_providerFlags.SupportedCorrelatedSubqueriesLevel != null
					&& !_providerFlags.IsApplyJoinSupported)
				{
					if (_columnSubqueryLevel >= _providerFlags.SupportedCorrelatedSubqueriesLevel)
					{
						if (IsDependsOnOuterSources())
						{
							var isValied = false;
							if (_providerFlags.IsSupportedSimpleCorrelatedSubqueries && IsSimpleCorrelatedSubquery(selectQuery))
							{
								isValied = true;
							}

							if (!isValied)
							{
								if (_providerFlags.SupportedCorrelatedSubqueriesLevel == 0)
									errorMessage = ErrorHelper.Error_Correlated_Subqueries;
								else
								{
									errorMessage = string.Format(CultureInfo.InvariantCulture, ErrorHelper.Error_Correlated_Subqueries_Level, _providerFlags.SupportedCorrelatedSubqueriesLevel.Value);
								}

								return false;
							}
						}
					}
				}

				if (!_providerFlags.IsSubqueryJoinOnOuterReferenceSupported)
				{
					if (QueryHelper.IsJoinsDependsOnOuterSources(selectQuery))
					{
						errorMessage = ErrorHelper.Error_JoinOnOuterReferenceNotSupported;
						return false;
					}
				}

				if (!_providerFlags.IsSubQueryTakeSupported && selectQuery.Select.TakeValue != null && IsDependsOnOuterSources())
				{
					if (_parentQuery?.From.Tables.Count > 0 || IsDependsOnOuterSources())
					{
						errorMessage = ErrorHelper.Error_Take_in_Subquery;
						return false;
					}
				}

				if (!_providerFlags.IsSubQuerySkipSupported && selectQuery.Select.SkipValue != null && IsDependsOnOuterSources())
				{
					if (_parentQuery?.From.Tables.Count > 0 || IsDependsOnOuterSources())
					{
						errorMessage = ErrorHelper.Error_Skip_in_Subquery;
						return false;
					}
				}

				if (!_providerFlags.IsSubQueryOrderBySupported && !selectQuery.OrderBy.IsEmpty && !selectQuery.IsLimited && IsDependsOnOuterSources())
				{
					var checkOrderBy = true;

					if (_parentQuery != null && QueryHelper.IsAggregationQuery(_parentQuery, out var needsOrderBy))
					{
						checkOrderBy = !needsOrderBy;
					}

					if (checkOrderBy && (_parentQuery?.From.Tables.Count > 0 || IsDependsOnOuterSources()))
					{
						errorMessage = ErrorHelper.Error_OrderBy_in_Subquery;
						return false;
					}
				}

				if (!_providerFlags.IsSubqueryWithParentReferenceInJoinConditionSupported)
				{
					var current = QueryHelper.EnumerateAccessibleSources(selectQuery).ToList();

					foreach (var innerJoin in QueryHelper.EnumerateJoins(selectQuery))
					{
						if (QueryHelper.IsDependsOnOuterSources(innerJoin.Condition, currentSources: current))
						{
							errorMessage = ErrorHelper.Error_Join_ParentReference_Condition;
							return false;
						}
					}
				}

				// IsColumnSubqueryShouldNotContainParentIsNotNull is enforced inline in
				// VisitIsNullPredicate, against the sources tracked in _currentSources. Doing it here
				// would walk every nested subquery's tree once per ancestor (O(N^2) on depth).

				var shouldCheckNesting = selectQuery.Select.TakeValue != null && !_providerFlags.IsColumnSubqueryWithParentReferenceAndTakeSupported;

				if (shouldCheckNesting)
				{
					if (IsDependsOnOuterSources())
					{
						errorMessage = ErrorHelper.Error_Correlated_Subqueries;
						return false;
					}
				}

			}
			else
			{
				var isDerived = _parentQuery != null && _parentQuery.From.Tables.Exists(t => t.Source == selectQuery);

				if (isDerived)
				{
					if (!_providerFlags.IsDerivedTableOrderBySupported && !selectQuery.OrderBy.IsEmpty)
					{
						errorMessage = ErrorHelper.Error_OrderBy_in_Derived;
						return false;
					}

					if (!_providerFlags.IsDerivedTableTakeSupported && selectQuery.Select.TakeValue != null)
					{
						errorMessage = ErrorHelper.Error_Take_in_Derived;
						return false;
					}
				}
			}

			errorMessage = null;
			return true;
		}

		static bool IsSimpleCorrelatedSubquery(SelectQuery selectQuery)
		{
			if (selectQuery.Where.SearchCondition.IsOr)
				return false;

			if (selectQuery.Select.HasModifier)
				return false;

			if (selectQuery.Select.Columns.Exists(c => QueryHelper.IsAggregationFunction(c.Expression)))
				return false;

			if (selectQuery.Where.SearchCondition.Predicates.Exists(p => p is SqlSearchCondition))
				return false;

			if (QueryHelper.IsDependsOnOuterSources(selectQuery, elementsToIgnore : new[] { selectQuery.Where }))
				return false;

			return true;
		}

		protected internal override IQueryElement VisitSqlSearchCondition(SqlSearchCondition element)
		{
			var saveColumnSubqueryLevel = _columnSubqueryLevel;
			var saveInExpression        = _inExpression;
			_columnSubqueryLevel = null;
			_inExpression        = true;

			var result = base.VisitSqlSearchCondition(element);

			_columnSubqueryLevel = saveColumnSubqueryLevel;
			_inExpression        = saveInExpression;
			return result;
		}

		public override IQueryElement? Visit(IQueryElement? element)
		{
			if (!IsValid)
				return element;

			return base.Visit(element);
		}

		protected internal override IQueryElement VisitSqlJoinedTable(SqlJoinedTable element)
		{
			if (!_providerFlags.IsApplyJoinSupported)
			{
				// No apply joins are allowed
				if (element.JoinType
						is JoinType.CrossApply 
						or JoinType.OuterApply
						or JoinType.FullApply
						or JoinType.RightApply)
				{
					if (_providerFlags.SupportedCorrelatedSubqueriesLevel == 0)
					{
						SetInvalid(ErrorHelper.Error_Correlated_Subqueries);
					}
					else
					{
						SetInvalid(ErrorHelper.Error_OUTER_Joins);
					}

					return element;
				}
			}

			if (element != _fakeJoin)
			{
				if (!_providerFlags.IsSupportsJoinWithoutCondition && element.JoinType is JoinType.Left or JoinType.Inner)
				{
					if (element.Condition.IsTrue || element.Condition.IsFalse)
					{
						SetInvalid(ErrorHelper.Error_Join_Without_Condition);
						return element;
					}
				}
			}

			if (_providerFlags.IsJoinDerivedTableWithTakeInvalid && element.Table.Source is SelectQuery { Select.TakeValue: not null })
			{
				SetInvalid(ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid);
				return element;
			}

			var result = base.VisitSqlJoinedTable(element);

			return result;
		}

		protected internal override IQueryElement VisitIsNullPredicate(SqlPredicate.IsNull predicate)
		{
			// The Oracle 11 bug modeled by IsColumnSubqueryShouldNotContainParentIsNotNull is about a
			// column-list *scalar subquery* whose body contains IS NOT NULL with a parent reference.
			// IS NOT NULL in WHERE / ON / HAVING positions is unaffected, and CASE-WHEN style IS NOT
			// NULL directly in a top-level projection (no scalar subquery) is also unaffected — only
			// flag predicates inside a column subquery that reference a source outside of it.
			if (predicate.IsNot
				&& _currentSources != null
				&& QueryHelper.IsDependsOnOuterSources(predicate, currentSources: _currentSources))
			{
				SetInvalid(ErrorHelper.Oracle.Error_ColumnSubqueryShouldNotContainParentIsNotNull);
			}

			return base.VisitIsNullPredicate(predicate);
		}

		protected internal override IQueryElement VisitSqlQuery(SelectQuery selectQuery)
		{
			if (IsSubquery(selectQuery))
			{
				string? errorMessage;
				if (!IsValidSubQuery(selectQuery, out errorMessage))
				{
					SetInvalid(errorMessage);
					return selectQuery;
				}
			}

			var saveParent       = _parentQuery;
			var saveInExpression = _inExpression;
			_parentQuery  = selectQuery;
			_inExpression = false;

			// A query entered directly from a column expression starts a new column-subquery scope;
			// every query visited inside it adds its accessible sources, so references to them are not
			// parent references for the IS-NOT-NULL gate in VisitIsNullPredicate.
			var isColumnSubqueryEntry = _isColumnSubqueryEntry;
			var saveSources           = _currentSources;
			var sourcesCount          = 0;

			_isColumnSubqueryEntry = false;

			if (_providerFlags.IsColumnSubqueryShouldNotContainParentIsNotNull)
			{
				if (isColumnSubqueryEntry)
					_currentSources = new List<ISqlTableSource>();

				if (_currentSources != null)
				{
					sourcesCount = _currentSources.Count;
					_currentSources.AddRange(QueryHelper.EnumerateAccessibleSources(selectQuery));
				}
			}

			base.VisitSqlQuery(selectQuery);

			if (_currentSources != null && _currentSources == saveSources)
				_currentSources.RemoveRange(sourcesCount, _currentSources.Count - sourcesCount);

			_currentSources        = saveSources;
			_isColumnSubqueryEntry = isColumnSubqueryEntry;
			_inExpression          = saveInExpression;
			_parentQuery           = saveParent;

			return selectQuery;
		}

		// Companion to the joined-side rule in VisitSqlJoinedTable: the provider applies a limited derived
		// table's TOP to the whole multi-source result, so the FROM side and a comma-separated FROM break
		// exactly the way a JOIN to one does.
		static bool HasJoinedLimitedDerivedTable(SqlFromClause element)
		{
			var hasSiblingSource = element.Tables.Count > 1;

			foreach (var table in element.Tables)
			{
				if ((hasSiblingSource || table.Joins.Count > 0) && table.Source is SelectQuery source && source.IsLimited)
					return true;
			}

			return false;
		}

		protected internal override IQueryElement VisitSqlFromClause(SqlFromClause element)
		{
			var appendLevel = _providerFlags.CalculateSupportedCorrelatedLevelWithAggregateQueries || !QueryHelper.IsAggregationQuery(element.SelectQuery);

			// A `SELECT * FROM (<inner>) AS alias` wrapper carries no operation of its own.
			// The optimizer inlines such wrappers into <inner>, so the emitted SQL has the
			// same correlation depth as <inner>, not <inner>+1. Treat the wrapper as transparent
			// for column-subquery-level depth so the validator matches the post-optimization shape.
			if (appendLevel && element.SelectQuery?.IsTrivialFromWrapper == true)
				appendLevel = false;

			if (_columnSubqueryLevel != null && appendLevel)
				_columnSubqueryLevel += 1;

			base.VisitSqlFromClause(element);

			if (_columnSubqueryLevel != null && appendLevel)
				_columnSubqueryLevel -= 1;

			// After the descent, so a source that is already refused for its own reason - an unsupported
			// APPLY, ORDER BY in a derived table - keeps reporting that reason instead of this one.
			if (IsValid && _providerFlags.IsJoinDerivedTableWithTakeInvalid && HasJoinedLimitedDerivedTable(element))
				SetInvalid(ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid);

			return element;
		}

		protected override ISqlExpression VisitSqlColumnExpression(SqlColumn column, ISqlExpression expression)
		{
			if (_ignoredExpressions != null && _ignoredExpressions.Contains(expression))
				return expression;

			var saveLevel                 = _columnSubqueryLevel;
			var saveInExpression          = _inExpression;
			var saveIsColumnSubqueryEntry = _isColumnSubqueryEntry;

			_columnSubqueryLevel   = 0;
			_inExpression          = true;
			_isColumnSubqueryEntry = true;

			base.VisitSqlColumnExpression(column, expression);

			_isColumnSubqueryEntry = saveIsColumnSubqueryEntry;
			_columnSubqueryLevel   = saveLevel;
			_inExpression          = saveInExpression;

			return expression;
		}

		protected internal override IQueryElement VisitSqlUpdateStatement(SqlUpdateStatement element)
		{
			_ignoredExpressions ??= new Stack<ISqlExpression>();

			foreach (var item in element.Update.Items)
			{
				if (item.Expression != null)
					_ignoredExpressions.Push(item.Expression);
			}

			var result = base.VisitSqlUpdateStatement(element);

			foreach (var item in element.Update.Items)
			{
				if (item.Expression != null)
					_ignoredExpressions.Pop();
			}

			return result;
		}

		protected internal override IQueryElement VisitSqlInsertOrUpdateStatement(SqlInsertOrUpdateStatement element)
		{
			_ignoredExpressions ??= new Stack<ISqlExpression>();

			foreach (var item in element.Update.Items)
			{
				if (item.Expression != null)
					_ignoredExpressions.Push(item.Expression);
			}

			var result = base.VisitSqlInsertOrUpdateStatement(element);

			foreach (var item in element.Update.Items)
			{
				if (item.Expression != null)
					_ignoredExpressions.Pop();
			}

			return result;
		}
	}
}
