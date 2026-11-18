using System.Collections.Generic;

using LinqToDB.Internal.SqlQuery;
using LinqToDB.Internal.SqlQuery.Visitors;

namespace LinqToDB.Internal.Remote
{
	/// <summary>
	/// Finds a CTE reference in a deserialized statement that its WITH clause does not declare in scope. The builder renders
	/// such a reference as the bare CTE name, which reads whatever table or view has that name.
	/// </summary>
	/// <remarks>
	/// A clause may reference the clauses declared before it. It may reference itself only when it is recursive, and then
	/// only from a UNION or UNION ALL branch of its body, not from the anchor; where the database reads every branch but the
	/// last as an anchor (DuckDB), only from the last branch. The statement's own query may reference any clause.
	/// </remarks>
	sealed class CteReferenceCheck : QueryElementVisitor
	{
		readonly List<CteClause> _clauses;
		readonly bool            _lastBranchOnly;

		int          _current = -1;
		bool         _selfAllowed;
		SqlCteTable? _invalid;

		CteReferenceCheck(List<CteClause> clauses, bool lastBranchOnly) : base(VisitMode.ReadOnly)
		{
			_clauses        = clauses;
			_lastBranchOnly = lastBranchOnly;
		}

		/// <summary>Returns the first CTE reference of <paramref name="statement"/> outside the scope of its WITH clause.</summary>
		/// <param name="statement">Deserialized statement.</param>
		/// <param name="lastBranchOnly">The database binds a self-reference outside the last branch to a table of that name.</param>
		public static SqlCteTable? FindInvalidReference(SqlStatement statement, bool lastBranchOnly)
		{
			var check = new CteReferenceCheck((statement as SqlStatementWithQueryBase)?.With?.Clauses ?? [], lastBranchOnly);

			for (var i = 0; i < check._clauses.Count && check._invalid == null; i++)
			{
				check._current = i;
				check.Visit(check._clauses[i].Body);
			}

			check._current = -1;

			if (check._invalid == null)
				check.Visit(statement);

			return check._invalid;
		}

		// the clause bodies are walked one by one above, each with its own scope
		protected internal override IQueryElement VisitSqlWithClause(SqlWithClause element) => element;

		protected internal override IQueryElement VisitSqlSetOperator(SqlSetOperator element)
		{
			if (_current < 0 || _selfAllowed || !_clauses[_current].IsRecursive || !IsRecursiveMember(_clauses[_current].Body, element))
				return base.VisitSqlSetOperator(element);

			_selfAllowed = true;

			try
			{
				return base.VisitSqlSetOperator(element);
			}
			finally
			{
				_selfAllowed = false;
			}
		}

		// an INTERSECT or EXCEPT branch is no recursive member: DuckDB binds the name in it to a real table
		bool IsRecursiveMember(SelectQuery? body, SqlSetOperator element)
		{
			if (body == null || element.Operation is not (SetOperation.Union or SetOperation.UnionAll))
				return false;

			var index = body.SetOperators.IndexOf(element);

			return index >= 0 && (!_lastBranchOnly || index == body.SetOperators.Count - 1);
		}

		protected internal override IQueryElement VisitSqlCteTable(SqlCteTable element)
		{
			var index = element.Cte == null ? -1 : _clauses.IndexOf(element.Cte);

			var inScope = index >= 0 && (_current < 0 || index < _current || index == _current && _selfAllowed);

			if (!inScope)
				_invalid ??= element;

			return base.VisitSqlCteTable(element);
		}
	}
}
