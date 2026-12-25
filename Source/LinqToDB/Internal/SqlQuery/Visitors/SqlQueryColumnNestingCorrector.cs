using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

using LinqToDB.Internal.Common;

namespace LinqToDB.Internal.SqlQuery.Visitors
{
	public sealed class SqlQueryColumnNestingCorrector : QueryElementVisitor
	{
		[DebuggerDisplay("QN(S:{TableSource.SourceID})")]
		sealed class QueryNesting
		{
			public QueryNesting(QueryNesting? parent, ISqlTableSource tableSource)
			{
				TableSource = tableSource;
				Parent      = parent;
				if (parent != null)
					parent.AddSource(this);
			}

			public QueryNesting?       Parent      { get; }
			public ISqlTableSource     TableSource { get; }
			public List<QueryNesting>? Sources     { get; private set; }

			void AddSource(QueryNesting source)
			{
				Sources ??= new();

				if (!Sources.Contains(source))
					Sources.Add(source);
			}

			public QueryNesting? FindNesting(ISqlTableSource tableSource)
			{
				if (Sources != null)
				{
					foreach (var s in Sources)
					{
						if (s.TableSource == tableSource)
							return this;
						var result = s.FindNesting(tableSource);
						if (result != null) 
							return result;
					}
				}

				return null;
			}

			public static bool UpdateNesting(QueryNesting upTo, QueryNesting current, ISqlExpression element, out ISqlExpression newElement)
			{
				while (upTo != current)
				{
					newElement = current.UpdateNesting(element);

					if (current.Parent == null)
						throw new InvalidOperationException("Invalid nesting tree.");

					current = current.Parent;
					element = newElement;
				}

				newElement = element;
				return true;
			}

			public ISqlExpression UpdateNesting(ISqlExpression element)
			{
				if (TableSource is SelectQuery selectQuery)
				{
					element = UpdateNestingInQuery(selectQuery, element);
				}

				if (element is SqlColumn column)
				{
					if (Parent is { TableSource: SqlTableLikeSource tableLike } && tableLike.SourceQuery != null)
					{
						var columnIndex = tableLike.SourceQuery.Select.Columns.IndexOf(column);
						if (columnIndex >= 0 && tableLike.SourceFields.Count > columnIndex)
						{
							return tableLike.SourceFields[columnIndex];
						}

						SqlField? field            = null;
						var       columnDescriptor = QueryHelper.GetColumnDescriptor(element);
						if (columnDescriptor != null)
						{
							field = new SqlField(columnDescriptor) { Name = "field" };
						}
						else
						{
							var dbDataType = QueryHelper.GetDbDataTypeWithoutSchema(element);
							field = new SqlField(dbDataType, "field", true);
						}

						var nullability = NullabilityContext.GetContext(tableLike.SourceQuery);
						var canBeNull   = nullability.CanBeNull(element);
						field.CanBeNull = canBeNull;

						Utils.MakeUniqueNames([field], tableLike.SourceFields.Select(f => f.Name), f => f.Name, (f, n, _) => f.Name = n);

						tableLike.AddField(field);

						return field;
					}
				}

				return element;
			}

			public ISqlExpression UpdateNestingInQuery(SelectQuery selectQuery, ISqlExpression element)
			{
				if (Parent is { TableSource: SelectQuery { HasSetOperators: true } parentSelectQuery })
				{
					if (parentSelectQuery.SetOperators.Exists(so => so.SelectQuery == selectQuery))
					{
						var saveCount      = selectQuery.Select.Columns.Count;
						var setColumnIndex = selectQuery.Select.Add(element);

						// Column found, just return column from parent query.
						if (saveCount == selectQuery.Select.Columns.Count)
							return parentSelectQuery.Select.Columns[setColumnIndex];

						var dbDataType   = QueryHelper.GetDbDataTypeWithoutSchema(element);
						var resultColumn = parentSelectQuery.Select.AddNewColumn(new SqlValue(dbDataType, null));

						foreach (var so in parentSelectQuery.SetOperators)
						{
							if (so.SelectQuery != selectQuery)
							{
								so.SelectQuery.Select.AddNew(new SqlValue(dbDataType, null));
							}
						}

						return resultColumn.Expression;
					}
				}

				return selectQuery.Select.AddColumn(element);
			}
		}

		QueryNesting? _parentQueryNesting;

		readonly HashSet<SelectQuery> _enclosingQueries = new(Utils.ObjectReferenceEqualityComparer<SelectQuery>.Default);

		public bool HasSelectQuery { get; private set; }

		/// <summary>
		/// Set when the last <see cref="CorrectColumnNesting"/> walk met a column of the reference's own query or of a query enclosing it.
		/// </summary>
		public bool HasAncestorReference { get; private set; }

		public SqlQueryColumnNestingCorrector() : base(VisitMode.Modify)
		{
		}

		// Expression-shaped nodes may be shared across query scopes; visit them in Transform
		// mode so a changed child produces a fresh instance instead of mutating the shared
		// child slot in place and corrupting sibling scopes (see #5125 / PR #5556).
		//
		// Container-shaped nodes (statements, SelectQuery, clauses, table sources, etc.)
		// stay in Modify so the corrector's own side effects — AddColumn / AddField on
		// subquery clauses during the walk — remain visible to the eight existing callers
		// that ignore the visitor's return value. Transform on a clause with a mutable list
		// (Columns, OrderBy.Items, ...) would copy the list before the side-effect mutation
		// reaches it and drop the appended entries.
		public override VisitMode GetVisitMode(IQueryElement element) => element.ElementType switch
		{
			// raw templates
			QueryElementType.SqlExpression            or
			QueryElementType.SqlFragment              or
			// functions
			QueryElementType.SqlFunction              or
			QueryElementType.SqlExtendedFunction      or
			// structured expressions
			QueryElementType.SqlBinaryExpression      or
			QueryElementType.SqlUnaryExpression       or
			QueryElementType.SqlNullabilityExpression or
			QueryElementType.SqlCase                  or
			QueryElementType.SqlCoalesce              or
			QueryElementType.SqlCast                  or
			QueryElementType.SqlCondition             or
			QueryElementType.SqlConcat                or
			QueryElementType.CompareTo                or
			QueryElementType.SqlRow                   or
			// intervals
			QueryElementType.SqlInterval              or
			QueryElementType.SqlIntervalDifference    or
			QueryElementType.SqlIntervalPart          or
			QueryElementType.SqlTemporalArithmetic    or
			// time zones
			QueryElementType.SqlTimeZoneConversion    or
			// predicates / search conditions
			QueryElementType.SearchCondition          or
			QueryElementType.NotPredicate             or
			QueryElementType.ExprPredicate            or
			QueryElementType.ExprExprPredicate        or
			QueryElementType.LikePredicate            or
			QueryElementType.SearchStringPredicate    or
			QueryElementType.BetweenPredicate         or
			QueryElementType.IsNullPredicate          or
			QueryElementType.IsDistinctPredicate      or
			QueryElementType.IsTruePredicate          or
			QueryElementType.InSubQueryPredicate      or
			QueryElementType.InListPredicate          or
			QueryElementType.ExistsPredicate          => VisitMode.Transform,
			_                                         => base.GetVisitMode(element),
		};

		public override void Cleanup()
		{
			_parentQueryNesting  = null;
			HasSelectQuery       = false;
			HasAncestorReference = false;

			_enclosingQueries.Clear();

			base.Cleanup();
		}

		public IQueryElement CorrectColumnNesting(IQueryElement element)
		{
			Cleanup();
			HasSelectQuery       = false;
			HasAncestorReference = false;

			#if DEBUG
			var beforeText = element.ToDebugString();
			#endif

			var result = Visit(element);
			return result;
		}

		ISqlExpression ProcessNesting(ISqlTableSource elementSource, ISqlExpression element)
		{
			if (_parentQueryNesting == null)
				return element;

			var current = _parentQueryNesting;
			while (current != null)
			{
				var found = current.FindNesting(elementSource);

				if (found != null)
				{
					if (!QueryNesting.UpdateNesting(current, found, element, out var newElement))
						throw new InvalidOperationException();

#if DEBUG
					if (!ReferenceEquals(newElement, element))
					{
						Debug.WriteLine($"Corrected nesting: {element} -> {newElement}");
					}
#endif
					return newElement;
				}

				current = current.Parent;
			}

			return element;
		}

		protected internal override IQueryElement VisitSqlFieldReference(SqlField element)
		{
			var newElement = base.VisitSqlFieldReference(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			if (element.Table != null)
			{
				if (element.Table is SqlTableLikeSource tableLikeSource && tableLikeSource.SourceQuery != null)
				{
					var current = _parentQueryNesting?.Parent;
					while (current != null)
					{
						if (current.TableSource == element.Table)
						{
							var fieldIndex = tableLikeSource.SourceFields.IndexOf(element);
							if (fieldIndex < 0)
								throw new InvalidOperationException($"Invalid field for {nameof(SqlTableLikeSource)}");
							var fieldExpression = tableLikeSource.SourceQuery.Select.Columns[fieldIndex].Expression;
							return Visit(fieldExpression);
						}

						current = current.Parent;
					}
				}

				newElement = ProcessNesting(element.Table, element);
			}

			return newElement;
		}

		protected internal override IQueryElement VisitSqlCteTableField(SqlCteTableField element)
		{
			var newElement = base.VisitSqlCteTableField(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			if (element.Table != null)
			{
				newElement = ProcessNesting(element.Table, element);
			}

			return newElement;
		}

		protected internal override IQueryElement VisitSqlColumnReference(SqlColumn element)
		{
			var newElement = base.VisitSqlColumnReference(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			if (element.Parent != null)
			{
				if (_enclosingQueries.Contains(element.Parent))
					HasAncestorReference = true;

				newElement = ProcessNesting(element.Parent, element);
			}

			return newElement;
		}

		protected internal override IQueryElement VisitSqlQuery(SelectQuery selectQuery)
		{
			HasSelectQuery = true;

			var saveQueryNesting = _parentQueryNesting;

			_parentQueryNesting = new QueryNesting(saveQueryNesting, selectQuery);

			var entered = _enclosingQueries.Add(selectQuery);

			var newQuery = base.VisitSqlQuery(selectQuery);

			if (entered)
				_enclosingQueries.Remove(selectQuery);

			_parentQueryNesting = saveQueryNesting;

			return newQuery;
		}

		protected override IQueryElement VisitNestedStatement(SqlStatement statement)
		{
			// A nested statement is corrected as a root: its queries are not subqueries of the query that reads its table.
			var saveQueryNesting = _parentQueryNesting;
			_parentQueryNesting = null;

			var newElement = base.VisitNestedStatement(statement);

			_parentQueryNesting = saveQueryNesting;

			return newElement;
		}

		protected internal override IQueryElement VisitSqlTableSource(SqlTableSource element)
		{
			_ = new QueryNesting(_parentQueryNesting, element.Source);

			var newElement = base.VisitSqlTableSource(element);

			return newElement;
		}

		protected internal override IQueryElement VisitSqlTableLikeSource(SqlTableLikeSource element)
		{
			var saveQueryNesting = _parentQueryNesting;
			_parentQueryNesting = new QueryNesting(saveQueryNesting, element);

			var newElement = base.VisitSqlTableLikeSource(element);

			if (saveQueryNesting != null)
				_parentQueryNesting = saveQueryNesting;

			return newElement;
		}
	}
}
