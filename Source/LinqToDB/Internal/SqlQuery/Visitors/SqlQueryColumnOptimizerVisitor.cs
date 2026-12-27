using System;
using System.Collections.Generic;
using System.Linq;

using LinqToDB.Internal.Common;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.SqlQuery.Visitors
{
	/// <summary>
	/// Two-pass visitor that removes unused columns from SelectQuery.
	/// Pass 1: Collects all column references (read-only behavior)
	/// Pass 2: Removes unused columns (modify)
	/// </summary>
	public sealed class SqlQueryColumnOptimizerVisitor() : QueryElementVisitor(VisitMode.Modify)
	{
		// Maps each SelectQuery to its set of used columns
		readonly Dictionary<SelectQuery, HashSet<SqlColumn>> _usedColumnsByQuery = new();

		MappingSchema _mappingSchema = default!;

		// Current pass: true = collecting, false = removing
		bool _isCollecting;

		bool _inExpression;

		SelectQuery?         _currentUpdateQuery;
		SqlPredicate.Exists? _currentExistsPredicate;
		SqlTableLikeSource?  _currentSqlTableLikeSource;

		public bool IsOptimized { get; private set; }

		public override void Cleanup()
		{
			base.Cleanup();
			_usedColumnsByQuery.Clear();

			_mappingSchema             = default!;
			_currentUpdateQuery        = null;
			_currentExistsPredicate    = null;
			_currentSqlTableLikeSource = null;
			_inExpression              = true;
			_isCollecting              = false;
			IsOptimized                = false;
		}

		/// <summary>
		/// Optimizes column usage in two passes:
		/// Pass 1: Collect all column references (no modifications)
		/// Pass 2: Remove unused columns (modify)
		/// </summary>
		public IQueryElement OptimizeColumns(IQueryElement root, MappingSchema mappingSchema)
		{
			Cleanup();
			_mappingSchema = mappingSchema;

			// Pass 1: Collect all column references (no modifications, just collection)
			_inExpression = true; // Start in expression context
			_isCollecting = true;
			Visit(root);

			// Pass 2: Remove unused columns (modify)
			_inExpression = true;
			_isCollecting = false;
			return Visit(root);
		}

		#region Core Visitor Methods

		protected internal override IQueryElement VisitCteClause(CteClause element)
		{
			var prevInExpression = _inExpression;
			_inExpression = false;

			List<SqlColumn>? originalColumns = null;

			// In modify pass, store original columns for tracking
			if (!_isCollecting && element.Body != null)
			{
				originalColumns = element.Body.Select.Columns.ToList();
			}

			// Visit the CTE body
			var result = (CteClause)base.VisitCteClause(element);

			// In modify pass, synchronize fields based on what columns remain
			if (!_isCollecting && originalColumns != null && result.Body != null)
			{
				SynchronizeCteFields(result, originalColumns, result.Body.Select.Columns);
			}

			_inExpression = prevInExpression;

			return result;
		}

		protected override IQueryElement VisitNestedStatement(SqlStatement statement)
		{
			// Visited as a statement root: INSERT ... SELECT maps select columns to target columns by position,
			// so none of them may be removed.
			var prevInExpression = _inExpression;
			_inExpression = true;

			var result = base.VisitNestedStatement(statement);

			_inExpression = prevInExpression;

			return result;
		}

		protected internal override IQueryElement VisitSqlOrderByClause(SqlOrderByClause element)
		{
			var prevInExpression = _inExpression;
			_inExpression = true;
			var result = base.VisitSqlOrderByClause(element);
			_inExpression = prevInExpression;
			return result;
		}

		// It will handle predicates and their expressions
		protected internal override IQueryElement VisitSqlSearchCondition(SqlSearchCondition element)
		{
			var prevInExpression = _inExpression;
			_inExpression = true;
			var result = base.VisitSqlSearchCondition(element);
			_inExpression = prevInExpression;
			return result;
		}

		protected internal override IQueryElement VisitSqlGroupByClause(SqlGroupByClause element)
		{
			var prevInExpression = _inExpression;
			_inExpression = true;
			var result = base.VisitSqlGroupByClause(element);
			_inExpression = prevInExpression;
			return result;
		}

		protected internal override IQueryElement VisitSqlFromClause(SqlFromClause element)
		{
			var prevInExpression = _inExpression;
			_inExpression = false;
			var result = base.VisitSqlFromClause(element);
			_inExpression = prevInExpression;
			return result;
		}

		protected internal override IQueryElement VisitSqlQuery(SelectQuery selectQuery)
		{
			if (_isCollecting)
			{
				if (_inExpression || selectQuery.Select.IsDistinct || (selectQuery.HasSetOperators && HasNonUnionAllSetOperators(selectQuery)))
				{
					// A column that the other columns of a DISTINCT decide has one value for each distinct row, so it is left
					// to those that read it.
					var decided = !_inExpression && CanHaveDecidedColumns(selectQuery)
						? FindDecidedColumns(selectQuery)
						: null;

					// Collect columns when query is used in expression context or has non-UNION-ALL set operators
					foreach (var column in selectQuery.Select.Columns)
					{
						if (decided?.Contains(column) == true)
							continue;

						MarkColumnUsed(column);
					}
				}
			}

			// In modify pass, process this query's columns BEFORE visiting children
			// since all usage info was already collected in Phase 1
			if (!_isCollecting)
			{
				ProcessQueryColumns(selectQuery);
			}

			// Visit all children
			var result = (SelectQuery)base.VisitSqlQuery(selectQuery);

			if (_isCollecting)
			{
				// mark at least one column as used
				if (selectQuery.Select.Columns.Count > 0 
				    && !selectQuery.Select.Columns.Exists(IsColumnUsed) 
				    && (selectQuery.HasSetOperators || QueryHelper.IsAggregationQuery(selectQuery)))	
				{
					MarkColumnUsed(selectQuery.Select.Columns[0]);
				}
			}

			return result;
		}

		protected override ISqlExpression VisitSqlColumnExpression(SqlColumn column, ISqlExpression expression)
		{
			if (_isCollecting)
				return expression;
			return (ISqlExpression)Visit(expression);
		}

		protected internal override IQueryElement VisitSqlColumnReference(SqlColumn element)
		{
			if (_isCollecting)
			{
				// Collecting pass: track that this column is being used
				MarkColumnUsed(element);
				return base.VisitSqlColumnReference(element);
			}

			// In Phase 2, don't visit column expressions - usage already collected
			return element;
		}

		protected internal override IQueryElement VisitSqlFieldReference(SqlField element)
		{
			if (_isCollecting)
			{
				// Handle CTE field references — mark the corresponding body column as used
				if (element.Table is SqlCteTable cte)
				{
					for (var i = 0; i < cte.Cte!.Fields.Count; i++)
					{
						if (string.Equals(cte.Cte.Fields[i].Name, element.PhysicalName, System.StringComparison.Ordinal))
						{
							if (i < cte.Cte.Body!.Select.Columns.Count)
							{
								MarkColumnUsed(cte.Cte.Body!.Select.Columns[i]);
							}

							break;
						}
					}
				}

				return base.VisitSqlFieldReference(element);
			}
			
			// In Phase 2, don't visit field references - usage already collected
			return element;
		}

		protected internal override IQueryElement VisitSqlCteTableField(SqlCteTableField element)
		{
			if (_isCollecting)
			{
				// Mark the corresponding CTE body column as used via direct reference
				if (element.CteField?.Column is { } bodyColumn)
				{
					MarkColumnUsed(bodyColumn);
				}
			}

			return element;
		}

		protected internal override IQueryElement VisitSqlTableLikeSource(SqlTableLikeSource element)
		{
			var saveTableLikeSource = _currentSqlTableLikeSource;
			_currentSqlTableLikeSource = element;

			var result = (SqlTableLikeSource)base.VisitSqlTableLikeSource(element);

			_currentSqlTableLikeSource = saveTableLikeSource;

			if (!_isCollecting && result.SourceEnumerable != null)
				SynchronizeEnumerableFields(result);
			
			return result;
		}

		protected internal override IQueryElement VisitExistsPredicate(SqlPredicate.Exists predicate)
		{
			var saveExists = _currentExistsPredicate;
			_currentExistsPredicate = predicate;
			
			var result = (SqlPredicate.Exists)base.VisitExistsPredicate(predicate);

			_currentExistsPredicate = saveExists;
			return result;
		}

		protected internal override IQueryElement VisitSqlUpdateStatement(SqlUpdateStatement element)
		{
			var saveUpdateQuery = _currentUpdateQuery;
			_currentUpdateQuery = element.SelectQuery;

			var result = base.VisitSqlUpdateStatement(element);

			_currentUpdateQuery = saveUpdateQuery;
			return result;
		}

		protected internal override IQueryElement VisitSqlInsertOrUpdateStatement(SqlInsertOrUpdateStatement element)
		{
			var saveUpdateQuery = _currentUpdateQuery;
			_currentUpdateQuery = element.SelectQuery;

			var result = base.VisitSqlInsertOrUpdateStatement(element);

			_currentUpdateQuery = saveUpdateQuery;
			return result;
		}

		#endregion

		#region Column Processing Logic

		void ProcessQueryColumns(SelectQuery selectQuery)
		{
			// Build list of column indices to keep
			var indicesToKeep = new List<int>();
			
			for (var i = 0; i < selectQuery.Select.Columns.Count; i++)
			{
				var column = selectQuery.Select.Columns[i];
				
				if (IsColumnUsed(column))
				{
					indicesToKeep.Add(i);
				}
			}
			
			// Ensure at least one column remains if we have set operators
			if (selectQuery.HasSetOperators && indicesToKeep.Count == 0)
			{
				// Keep the first column to maintain set operator alignment
				indicesToKeep.Add(0);
			}
			
			// Remove columns not in the keep list
			if (indicesToKeep.Count < selectQuery.Select.Columns.Count)
			{
				// Build new column list
				var newColumns = new List<SqlColumn>();
				foreach (var index in indicesToKeep)
				{
					IsOptimized = true;
					newColumns.Add(selectQuery.Select.Columns[index]);
				}
				
				// Replace columns
				selectQuery.Select.Columns.Clear();
				foreach (var column in newColumns)
				{
					selectQuery.Select.Columns.Add(column);
				}
				
				// For set operators, only remove columns if all are UNION ALL
				// For UNION/INTERSECT/EXCEPT, columns must stay aligned
				if (selectQuery.HasSetOperators)
				{
					RemoveColumnsFromSetOperators(selectQuery.SetOperators, indicesToKeep);
				}
			}
			
			// Ensure non-empty SELECT
			if (selectQuery.Select.Columns.Count == 0 && AllowEmptyColumns(selectQuery))
			{
				if (selectQuery.GroupBy is { IsEmpty: false, GroupingType: GroupingType.Default })
				{
					var nonGroupingSet = selectQuery.GroupBy.Items.Find(it => it is not SqlGroupingSet);
					if (nonGroupingSet != null)
						selectQuery.Select.AddColumn(nonGroupingSet);
					else
						AddDummyColumn(selectQuery);
				}
				else
				{
					AddDummyColumn(selectQuery);
				}
				
				// If we added a dummy column and have set operators, add dummy to them too
				if (selectQuery.HasSetOperators)
				{
					foreach (var setOp in selectQuery.SetOperators)
					{
						if (setOp.SelectQuery.Select.Columns.Count == 0)
						{
							AddDummyColumn(setOp.SelectQuery);
						}
					}
				}
			}
		}

		bool AllowEmptyColumns(SelectQuery selectQuery)
		{
			return _currentExistsPredicate?.SubQuery != selectQuery 
			       && _currentSqlTableLikeSource?.SourceQuery != selectQuery
			       && _currentUpdateQuery != selectQuery;
		}

		static bool CanHaveDecidedColumns(SelectQuery selectQuery)
		{
			return selectQuery.Select.IsDistinct
				&& !selectQuery.Select.IsDistinctOn
				&& !selectQuery.HasSetOperators
				&& selectQuery.OrderBy.IsEmpty
				&& selectQuery.GroupBy.IsEmpty
				&& selectQuery.Select.Columns.Count > 1;
		}

		/// <summary>
		/// The columns of a DISTINCT query that its other columns decide, for a query whose columns are read by reference.
		/// </summary>
		internal HashSet<SqlColumn>? FindDecidedColumns(SelectQuery selectQuery, MappingSchema mappingSchema)
		{
			if (!CanHaveDecidedColumns(selectQuery))
				return null;

			var saveMappingSchema = _mappingSchema;

			_mappingSchema = mappingSchema;

			var decided = FindDecidedColumns(selectQuery);

			_mappingSchema = saveMappingSchema;

			return decided;
		}

		// The columns of a DISTINCT query that its other columns decide: a column the query makes equal to one of them, and
		// an expression over what they select. Taken in order, so that of two equal columns one stays.
		HashSet<SqlColumn>? FindDecidedColumns(SelectQuery selectQuery)
		{
			var equalities = new List<(ISqlExpression Left, ISqlExpression Right)>();
			var outerJoins = new List<(SqlJoinedTable Join, HashSet<ISqlTableSource> Inside, List<(ISqlExpression Inside, ISqlExpression Outside)> Equalities)>();

			CollectEqualities(selectQuery.Where.SearchCondition, null, equalities, null);

			foreach (var table in selectQuery.From.Tables)
			{
				foreach (var join in table.Joins)
				{
					// What a nested join, a right or a full join leaves equal is not followed.
					if (join.Table.Joins.Count > 0 || join.JoinType is JoinType.Right or JoinType.Full or JoinType.RightApply or JoinType.FullApply)
						return null;

					if (join.JoinType == JoinType.Inner)
					{
						CollectEqualities(join.Condition, null, equalities, null);
					}
					else if (join.JoinType == JoinType.Left)
					{
						var inside       = new HashSet<ISqlTableSource>(QueryHelper.EnumerateAccessibleSources(join.Table));
						var ofOuterJoin  = new List<(ISqlExpression Inside, ISqlExpression Outside)>();

						CollectEqualities(join.Condition, inside, equalities, ofOuterJoin);

						outerJoins.Add((join, inside, ofOuterJoin));
					}
				}
			}

			if (equalities.Count == 0 && outerJoins.Count == 0 && selectQuery.Select.Columns.TrueForAll(static c => QueryHelper.UnwrapNullablity(c.Expression) is SqlColumn or SqlFieldBase))
				return null;

			HashSet<SqlColumn>? decided = null;

			var held = new HashSet<ISqlExpression>(Utils.ObjectReferenceEqualityComparer<ISqlExpression>.Default);

			foreach (var column in selectQuery.Select.Columns)
			{
				held.Clear();

				foreach (var other in selectQuery.Select.Columns)
				{
					if (!ReferenceEquals(other, column)
						&& decided?.Contains(other) != true
						&& QueryHelper.UnwrapNullablity(other.Expression) is var selected and (SqlColumn or SqlFieldBase))
					{
						held.Add(selected);
					}
				}

				if (held.Count == 0)
					continue;

				AddEqual(held, equalities, outerJoins);

				if (IsDecided(column, held))
					(decided ??= new(Utils.ObjectReferenceEqualityComparer<SqlColumn>.Default)).Add(column);
			}

			return decided;
		}

		bool IsDecided(SqlColumn column, HashSet<ISqlExpression> held)
		{
			var expression = QueryHelper.UnwrapNullablity(column.Expression);

			if (expression is SqlColumn or SqlFieldBase)
				return held.Contains(expression);

			if (QueryHelper.ContainsAggregationOrWindowFunction(expression))
				return false;

			var readsColumn = false;

			var outside = expression.Find(e =>
			{
				switch (e)
				{
					case SelectQuery:
					case SqlParameterizedExpressionBase { IsPure: false }:
						return true;

					case SqlColumn or SqlFieldBase:
					{
						readsColumn = true;

						return !held.Contains((ISqlExpression)e)
							|| !IsEqualOnlyToItself(QueryHelper.GetDbDataType((ISqlExpression)e, _mappingSchema).SystemType);
					}

					default:
						return false;
				}
			});

			return outside == null && readsColumn;
		}

		// Where a left join finds no row, its column is NULL whatever the other one is. So it is decided by the other one
		// only where whether the join finds a row is, and never the other way round.
		static void AddEqual(
			HashSet<ISqlExpression>                                                                                                              held,
			List<(ISqlExpression Left, ISqlExpression Right)>                                                                                    equalities,
			List<(SqlJoinedTable Join, HashSet<ISqlTableSource> Inside, List<(ISqlExpression Inside, ISqlExpression Outside)> Equalities)> outerJoins)
		{
			bool added;

			do
			{
				added = false;

				foreach (var (left, right) in equalities)
				{
					if (held.Contains(left))
						added |= held.Add(right);
					else if (held.Contains(right))
						added |= held.Add(left);
				}

				foreach (var (join, inside, ofOuterJoin) in outerJoins)
				{
					if (!ofOuterJoin.Exists(e => held.Contains(e.Outside) && !held.Contains(e.Inside)))
						continue;

					var unheld = join.Condition.Find(e => e is SqlColumn or SqlFieldBase
						&& !held.Contains((ISqlExpression)e)
						&& (GetSource((ISqlExpression)e) is not { } source || !inside.Contains(source)));

					if (unheld != null)
						continue;

					foreach (var (insideColumn, outsideColumn) in ofOuterJoin)
					{
						if (held.Contains(outsideColumn))
							added |= held.Add(insideColumn);
					}
				}
			}
			while (added);
		}

		void CollectEqualities(
			SqlSearchCondition                                      condition,
			HashSet<ISqlTableSource>?                               inside,
			List<(ISqlExpression Left, ISqlExpression Right)>       equalities,
			List<(ISqlExpression Inside, ISqlExpression Outside)>? ofOuterJoin)
		{
			if (condition.IsOr)
				return;

			foreach (var predicate in condition.Predicates)
			{
				if (predicate is SqlSearchCondition nested)
				{
					CollectEqualities(nested, inside, equalities, ofOuterJoin);
					continue;
				}

				if (predicate is not SqlPredicate.ExprExpr { Operator: SqlPredicate.Operator.Equal } equal)
					continue;

				var left  = QueryHelper.UnwrapNullablity(equal.Expr1);
				var right = QueryHelper.UnwrapNullablity(equal.Expr2);

				if (left is not (SqlColumn or SqlFieldBase) || right is not (SqlColumn or SqlFieldBase))
					continue;

				// Two strings of different collations are equal here and still two values for the DISTINCT.
				if (!IsEqualOnlyToItself(QueryHelper.GetDbDataType(left, _mappingSchema).SystemType)
					|| !IsEqualOnlyToItself(QueryHelper.GetDbDataType(right, _mappingSchema).SystemType))
				{
					continue;
				}

				var isLeftInside  = inside == null || (GetSource(left)  is { } leftSource  && inside.Contains(leftSource));
				var isRightInside = inside == null || (GetSource(right) is { } rightSource && inside.Contains(rightSource));

				// Where the join finds no row, both columns of the joined source are NULL, so they are equal there too.
				if (isLeftInside && isRightInside)
					equalities.Add((left, right));
				else if (isLeftInside)
					ofOuterJoin!.Add((left, right));
				else if (isRightInside)
					ofOuterJoin!.Add((right, left));
			}
		}

		static ISqlTableSource? GetSource(ISqlExpression expression)
		{
			return expression switch
			{
				SqlColumn column       => column.Parent,
				SqlField field         => field.Table,
				SqlCteTableField field => field.Table,
				_                      => null,
			};
		}

		// A DISTINCT takes values that are equal for one. A string can be equal to another in a different case, a decimal
		// in a different scale, and an expression over them tells such values apart.
		static bool IsEqualOnlyToItself(Type type)
		{
			type = Nullable.GetUnderlyingType(type) ?? type;

			return !type.IsEnum && Type.GetTypeCode(type) is
				TypeCode.Boolean or
				TypeCode.SByte   or TypeCode.Byte   or
				TypeCode.Int16   or TypeCode.UInt16 or
				TypeCode.Int32   or TypeCode.UInt32 or
				TypeCode.Int64   or TypeCode.UInt64;
		}

		private bool HasNonUnionAllSetOperators(SelectQuery selectQuery)
		{
			if (!selectQuery.HasSetOperators)
				return false;
			
			// Check this level
			if (selectQuery.SetOperators.Exists(so => so.Operation != SetOperation.UnionAll))
				return true;
			
			// Check recursively in all set operator branches
			foreach (var setOp in selectQuery.SetOperators)
			{
				if (HasNonUnionAllSetOperators(setOp.SelectQuery))
					return true;
			}
			
			return false;
		}

		private void RemoveColumnsFromSetOperators(List<SqlSetOperator> setOperators, List<int> indicesToKeep)
		{
			foreach (var setOp in setOperators)
			{
				var setQuery = setOp.SelectQuery;
				
				// Build new column list keeping only columns at the specified indices
				var newColumns = new List<SqlColumn>();
				for (var i = 0; i < setQuery.Select.Columns.Count; i++)
				{
					if (indicesToKeep.Contains(i))
					{
						newColumns.Add(setQuery.Select.Columns[i]);
					}
				}
				
				// Ensure we don't remove the last column from set operator query
				if (newColumns.Count == 0 && setQuery.Select.Columns.Count > 0)
				{
					// Keep the first column as fallback
					newColumns.Add(setQuery.Select.Columns[0]);
				}
				
				// Replace columns
				setQuery.Select.Columns.Clear();
				foreach (var column in newColumns)
				{
					setQuery.Select.Columns.Add(column);
				}
				
				// Recursively handle nested set operators
				// Only if they are also all UNION ALL
				if (setQuery.HasSetOperators && !HasNonUnionAllSetOperators(setQuery))
				{
					RemoveColumnsFromSetOperators(setQuery.SetOperators, indicesToKeep);
				}
			}
		}

		private void SynchronizeCteFields(CteClause cte, List<SqlColumn> originalColumns, IReadOnlyList<SqlColumn> currentColumns)
		{
			if (cte.Fields.Count == 0 || originalColumns.Count == 0)
				return;

			// Build a set of columns that still exist
			var remainingColumns = new HashSet<SqlColumn>(
				currentColumns,
				Utils.ObjectReferenceEqualityComparer<SqlColumn>.Default
			);

			// Keep fields whose corresponding body columns still exist.
			var fieldsToKeep = new List<SqlCteField>();

			for (var i = 0; i < cte.Fields.Count; i++)
			{
				var field = cte.Fields[i];

				// Prefer direct Column reference; fall back to index-based matching
				var bodyColumn = field.Column ?? (i < originalColumns.Count ? originalColumns[i] : null);

				if (bodyColumn != null && remainingColumns.Contains(bodyColumn))
				{
					fieldsToKeep.Add(field);
				}
			}

			// Ensure at least one field remains
			if (fieldsToKeep.Count == 0)
			{
				// Try to keep first available field via direct reference
				for (var i = 0; i < cte.Fields.Count; i++)
				{
					var bodyColumn = cte.Fields[i].Column ?? (i < originalColumns.Count ? originalColumns[i] : null);
					if (bodyColumn != null && remainingColumns.Contains(bodyColumn))
					{
						fieldsToKeep.Add(cte.Fields[i]);
						break;
					}
				}

				// If still no field, create one connected to the first remaining body column
				if (fieldsToKeep.Count == 0 && currentColumns.Count > 0)
				{
					var firstColumn = currentColumns[0];
					var dataType    = QueryHelper.GetDbDataType(firstColumn.Expression, _mappingSchema);
					fieldsToKeep.Add(new SqlCteField(dataType, firstColumn.Alias ?? "c1") { Column = firstColumn });
				}
			}

			// Replace fields
			if (fieldsToKeep.Count != cte.Fields.Count)
				IsOptimized = true;

			cte.Fields.Clear();
			foreach (var field in fieldsToKeep)
			{
				cte.Fields.Add(field);
			}
		}

		private void MarkColumnUsed(SqlColumn column)
		{
			if (column.Parent == null)
				return;
			
			// Get or create the set for this query
			if (!_usedColumnsByQuery.TryGetValue(column.Parent, out var usedColumns))
			{
				usedColumns = new HashSet<SqlColumn>(Utils.ObjectReferenceEqualityComparer<SqlColumn>.Default);
				_usedColumnsByQuery[column.Parent] = usedColumns;
			}
			
			if (usedColumns.Add(column))
			{
				// For set operators, mark corresponding columns by position
				if (column.Parent.HasSetOperators)
				{
					var idx = column.Parent.Select.Columns.IndexOf(column);
					if (idx >= 0)
					{
						foreach (var setOp in column.Parent.SetOperators)
						{
							if (idx < setOp.SelectQuery.Select.Columns.Count)
							{
								MarkColumnUsed(setOp.SelectQuery.Select.Columns[idx]);
							}
						}
					}
				}
				
				// Visit the column's expression to find dependent columns
				// Only during Phase 1 collection
				var saveInExpression = _inExpression;
				_inExpression = true;

				Visit(column.Expression);

				_inExpression = saveInExpression;
			}
		}

		private bool IsColumnUsed(SqlColumn column)
		{
			if (column.Parent == null)
				return false;
			
			return _usedColumnsByQuery.TryGetValue(column.Parent, out var usedColumns) 
				&& usedColumns.Contains(column);
		}

		#endregion

		#region Helper Methods

		private void AddDummyColumn(SelectQuery selectQuery)
		{
			var needsName = selectQuery.From.Tables.Count == 0 
				|| !selectQuery.GroupBy.IsEmpty;
			
			selectQuery.Select.AddNew(
				new SqlValue(1), 
				alias: needsName ? "c1" : null
			);
		}

		private void SynchronizeEnumerableFields(SqlTableLikeSource tableSource)
		{
			var enumSource = tableSource.SourceEnumerable!;
			
			// Remove unreferenced fields
			for (var i = enumSource.Fields.Count - 1; i >= 0; i--)
			{
				var field = enumSource.Fields[i];
				if (tableSource.SourceFields.TrueForAll(sf => sf.BasedOn != field))
				{
					IsOptimized = true;
					enumSource.RemoveField(i);
				}
			}
			
			// Reorder if all have BasedOn
			if (tableSource.SourceFields.TrueForAll(sf => sf.BasedOn != null))
			{
				var orderedFields = tableSource.SourceFields
					.OrderBy(f => enumSource.Fields.IndexOf(f.BasedOn!))
					.ToList();
				
				tableSource.SourceFields.Clear();
				foreach (var field in orderedFields)
					tableSource.SourceFields.Add(field);
			}
		}

		#endregion
	}
}
