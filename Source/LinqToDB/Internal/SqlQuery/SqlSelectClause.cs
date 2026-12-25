using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;

using LinqToDB.Common;
using LinqToDB.Internal.SqlQuery.Visitors;

#if BUGCHECK
using System.Linq;
#endif

namespace LinqToDB.Internal.SqlQuery
{
	public sealed class SqlSelectClause : ClauseBase, IQueryElement
	{
		#region Init

		internal SqlSelectClause(SelectQuery selectQuery) : base(selectQuery)
		{
		}

		internal SqlSelectClause(bool isDistinct, ISqlExpression? takeValue, TakeHints? takeHints, ISqlExpression? skipValue, IEnumerable<SqlColumn> columns)
			: this(isDistinct, null, takeValue, takeHints, skipValue, columns)
		{
		}

		internal SqlSelectClause(bool isDistinct, List<ISqlExpression>? distinctOn, ISqlExpression? takeValue, TakeHints? takeHints, ISqlExpression? skipValue, IEnumerable<SqlColumn> columns)
			: base(null)
		{
			IsDistinct = isDistinct;
			DistinctOn = distinctOn;
			TakeValue  = takeValue;
			TakeHints  = takeHints;
			SkipValue  = skipValue;
			Columns.AddRange(columns);
		}

		#endregion

		#region Columns

		public SqlSelectClause Field(SqlField field)
		{
			AddOrFindColumn(new SqlColumn(SelectQuery, field));
			return this;
		}

		public SqlSelectClause Field(SqlField field, string alias)
		{
			AddOrFindColumn(new SqlColumn(SelectQuery, field, alias));
			return this;
		}

		public SqlSelectClause SubQuery(SelectQuery subQuery)
		{
			AddOrFindColumn(new SqlColumn(SelectQuery, subQuery));
			return this;
		}

		public SqlSelectClause SubQuery(SelectQuery selectQuery, string alias)
		{
			AddOrFindColumn(new SqlColumn(SelectQuery, selectQuery, alias));
			return this;
		}

		public SqlSelectClause Expr(ISqlExpression expr)
		{
			AddOrFindColumn(new SqlColumn(SelectQuery, expr));
			return this;
		}

		public SqlSelectClause ExprNew(ISqlExpression expr)
		{
			Columns.Add(new SqlColumn(SelectQuery, expr));
			return this;
		}

		public SqlSelectClause Expr(ISqlExpression expr, string alias)
		{
			AddOrFindColumn(new SqlColumn(SelectQuery, expr, alias));
			return this;
		}

		public SqlSelectClause Expr(DbDataType type, string expr, params ISqlExpression[] values)
		{
			AddOrFindColumn(new SqlColumn(SelectQuery, new SqlExpression(type, expr, values)));
			return this;
		}

		public SqlSelectClause Expr(DbDataType type, string expr, int priority, params ISqlExpression[] values)
		{
			AddOrFindColumn(new SqlColumn(SelectQuery, new SqlExpression(type, expr, priority, values)));
			return this;
		}

		public SqlSelectClause Expr(DbDataType type, string alias, string expr, int priority, params ISqlExpression[] values)
		{
			AddOrFindColumn(new SqlColumn(SelectQuery, new SqlExpression(type, expr, priority, values)) { Alias = alias });
			return this;
		}

		public SqlSelectClause Expr<T>(ISqlExpression expr1, string operation, ISqlExpression expr2)
		{
			AddOrFindColumn(new SqlColumn(SelectQuery, new SqlBinaryExpression(typeof(T), expr1, operation, expr2)));
			return this;
		}

		public SqlSelectClause Expr<T>(ISqlExpression expr1, string operation, ISqlExpression expr2, int priority)
		{
			AddOrFindColumn(new SqlColumn(SelectQuery, new SqlBinaryExpression(typeof(T), expr1, operation, expr2, priority)));
			return this;
		}

		public SqlSelectClause Expr<T>(string alias, ISqlExpression expr1, string operation, ISqlExpression expr2, int priority)
		{
			AddOrFindColumn(new SqlColumn(SelectQuery, new SqlBinaryExpression(typeof(T), expr1, operation, expr2, priority), alias));
			return this;
		}

		public int Add(ISqlExpression expr)
		{
			if (expr is SqlColumn column && column.Parent == SelectQuery)
				throw new InvalidOperationException();

			return AddOrFindColumn(new SqlColumn(SelectQuery, expr));
		}

		public SqlColumn AddColumn(ISqlExpression expr)
		{
			return SelectQuery.Select.Columns[Add(expr)];
		}

		public int AddNew(ISqlExpression expr, string? alias = default)
		{
			if (expr is SqlColumn column && column.Parent == SelectQuery)
				throw new InvalidOperationException();

			Columns.Add(new SqlColumn(SelectQuery, expr, alias));
			return Columns.Count - 1;
		}

		public SqlColumn AddNewColumn(ISqlExpression expr)
		{
			return Columns[AddNew(expr)];
		}

		public int Add(ISqlExpression expr, string? alias)
		{
			return AddOrFindColumn(new SqlColumn(SelectQuery, expr, alias));
		}

		/// <summary>
		/// Adds column if it is not added yet.
		/// </summary>
		/// <returns>Returns index of column in Columns list.</returns>
		int AddOrFindColumn(SqlColumn col)
		{
			var colUnderlying = col.UnderlyingExpression(out var colQuery);
			var colExpression = col.Expression;

			for (var i = 0; i < Columns.Count; i++)
			{
				var column           = Columns[i];
				var columnExpression = column.Expression;
				var underlying       = column.UnderlyingExpression(out var query);

				if (underlying.Equals(colUnderlying))
				{
					if (underlying.ElementType == QueryElementType.SqlValue &&
						colExpression.ElementType == QueryElementType.Column)
					{
						// avoid suppressing constant columns
						continue;
					}

					// equal expressions of different queries can be different values: SUM(1) of two sources
					if (!ReferenceEquals(query, colQuery))
						continue;

					return i;
				}
			}

#if BUGCHECK

			switch (col.Expression.ElementType)
			{
				case QueryElementType.SqlField :
					{
						var table = ((SqlField)col.Expression).Table;

						//if (SqlQuery.From.GetFromTables().Any(_ => _ == table))
						//	throw new InvalidOperationException("Wrong field usage.");

						break;
					}

				case QueryElementType.Column :
					{
						var query = ((SqlColumn)col.Expression).Parent;

						//if (!SqlQuery.From.GetFromQueries().Any(_ => _ == query))
						//	throw new InvalidOperationException("Wrong column usage.");

						if (SelectQuery.HasSetOperators)
						{
							if (SelectQuery.SetOperators.Exists(u => u.SelectQuery == query))
							{

							}
						}

						break;
					}

				case QueryElementType.SqlQuery :
					{
						if (col.Expression == SelectQuery)
							throw new InvalidOperationException("Wrong query usage.");
						break;
					}
			}

#endif
			Columns.Add(col);

			return Columns.Count - 1;
		}

		public List<SqlColumn> Columns { get; } = new List<SqlColumn>();

		#endregion

		#region HasModifier

		public bool HasModifier => IsDistinct || SkipValue != null || TakeValue != null;

		#endregion

		#region Distinct

		public bool IsDistinct       { get; set; }
		public bool OptimizeDistinct { get; set; }

		/// <summary>
		/// When non-empty, marks the clause as a <c>DISTINCT ON (...)</c> query (PostgreSQL, DuckDB): the listed
		/// expressions form the distinct key and, per key, the row that sorts first under the query's <c>ORDER BY</c>
		/// (which must begin with these expressions) is kept. Honored only by providers that support <c>DISTINCT ON</c>.
		/// Callers that populate this must also set <see cref="IsDistinct"/> to <see langword="true"/>.
		/// </summary>
		public List<ISqlExpression>? DistinctOn { get; set; }

		/// <summary>
		/// Returns <see langword="true"/> when <see cref="DistinctOn"/> carries one or more expressions.
		/// </summary>
		public bool IsDistinctOn => DistinctOn is { Count: > 0 };

		#endregion

		#region Take

		public SqlSelectClause Take(int value, TakeHints? hints)
		{
			TakeValue = new SqlValue(value);
			TakeHints = hints;
			return this;
		}

		public SqlSelectClause Take(ISqlExpression? value, TakeHints? hints)
		{
			TakeHints = hints;
			TakeValue = value;
			return this;
		}

		public ISqlExpression? TakeValue { get; internal set; }
		public TakeHints?      TakeHints { get; private set; }

		#endregion

		#region Skip

		public SqlSelectClause Skip(int value)
		{
			SkipValue = new SqlValue(value);
			return this;
		}

		public SqlSelectClause Skip(ISqlExpression value)
		{
			SkipValue = value;
			return this;
		}

		public ISqlExpression? SkipValue { get; set; }

		#endregion

		#region Overrides

		public override int GetElementHashCode()
		{
			var hash = new HashCode();
			hash.Add(ElementType);
			hash.Add(IsDistinct);
			hash.Add(SkipValue?.GetElementHashCode());
			hash.Add(TakeValue?.GetElementHashCode());
			hash.Add(TakeHints);

			if (DistinctOn != null)
				foreach (var on in DistinctOn)
					hash.Add(on.GetElementHashCode());

			foreach (var column in Columns)
				hash.Add(column.GetElementHashCode());

			return hash.ToHashCode();
		}

		[DebuggerStepThrough]
		public override IQueryElement Accept(QueryElementVisitor visitor) => visitor.VisitSqlSelectClause(this);

		#endregion

		#region QueryElement overrides

		public override QueryElementType ElementType => QueryElementType.SelectClause;

		public override QueryElementTextWriter ToString(QueryElementTextWriter writer)
		{
			if (!writer.AddVisited(this))
				return writer.Append("...");

			writer.Append("SELECT ");

			if (IsDistinct) writer.Append("DISTINCT ");

			if (IsDistinctOn)
			{
				writer.Append("ON (");
				for (var i = 0; i < DistinctOn!.Count; i++)
				{
					if (i > 0)
						writer.Append(", ");
					writer.AppendElement(DistinctOn[i]);
				}

				writer.Append(") ");
			}

			if (SkipValue != null)
			{
				writer
					.Append("SKIP ")
					.AppendElement(SkipValue);
				writer.Append(' ');
			}

			if (TakeValue != null)
			{
				writer
					.Append("TAKE ")
					.AppendElement(TakeValue)
					.Append(' ');

				if (TakeHints != null)
				{
					if (TakeHints.Value.HasFlag(LinqToDB.TakeHints.Percent))
						writer.Append("PERCENT ");

					if (TakeHints.Value.HasFlag(LinqToDB.TakeHints.WithTies))
						writer.Append("WITH TIES ");
				}
			}

			writer.AppendLine();

			if (Columns.Count == 0)
			{
				using(writer.IndentScope())
					writer.AppendLine("*");
			}
			else
			{
				var columnNames = new List<string>();
				var csb         = new QueryElementTextWriter(writer.Nullability);
				var maxLength   = 0;
				for (var i = 0; i < Columns.Count; i++)
				{
					csb.Length = 0;
					var c = Columns[i];

					csb
						.Append('t')
						.Append((c.Parent?.SourceID ?? -1).ToString(NumberFormatInfo.InvariantInfo))
#if DEBUG
						.Append('[').Append(c.Number).Append(']')
#endif
						.Append('.')
						.Append(c.Alias ?? string.Create(CultureInfo.InvariantCulture, $"c{i + 1}"));

					var columnName = csb.ToString();
					columnNames.Add(columnName);
					maxLength = Math.Max(maxLength, columnName.Length);
				}

				using (writer.IndentScope())
				{
					for (var index = 0; index < Columns.Count; index++)
					{
						var c          = Columns[index];
						var columnName = columnNames[index];
						writer.Append(columnName)
							.Append(' ', maxLength - columnName.Length)
							.Append(" = ");

						using (writer.IndentScope())
							writer.AppendElement(c.Expression);

						if (!string.Equals(writer.ToString(writer.Length - 1, 1), "?", StringComparison.Ordinal) && c.Expression.CanBeNullable(writer.Nullability))
							writer.Append('?');

						if (index < Columns.Count - 1)
							writer.AppendLine(",");
						else
							writer.AppendLine();
					}
				}
			}

			writer.RemoveVisited(this);

			return writer;
		}

		#endregion

		public void Cleanup()
		{
			IsDistinct       = false;
			OptimizeDistinct = false;
			DistinctOn       = null;
			TakeValue        = null;
			TakeHints        = null;
			SkipValue        = null;
			Columns.Clear();
		}
	}
}
