using System;
using System.Diagnostics;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq.Builder
{
	[DebuggerDisplay("{BuildContextDebuggingHelper.GetContextInfo(this)}")]
	class SubQueryContext : BuildContextBase
	{
		public SubQueryContext(IBuildContext subQuery, SelectQuery selectQuery, bool addToSql)
			: base(subQuery.TranslationModifier, subQuery.Builder, subQuery.ElementType, selectQuery)
		{
			if (selectQuery == subQuery.SelectQuery)
				throw new ArgumentException("Wrong subQuery argument.", nameof(subQuery));

			SubQuery        = subQuery;
			SubQuery.Parent = this;

			if (addToSql)
				selectQuery.From.Table(SubQuery.SelectQuery);
		}

#pragma warning disable RS0060 // API with optional parameter(s) should have the most parameters amongst its public overloads
		public SubQueryContext(IBuildContext subQuery, bool addToSql = true)
#pragma warning restore RS0060 // API with optional parameter(s) should have the most parameters amongst its public overloads
			: this(subQuery, new SelectQuery(), addToSql)
		{
		}

		public          IBuildContext SubQuery      { get; }
		public override MappingSchema MappingSchema => SubQuery.MappingSchema;

		public bool IsSelectWrapper { get; set; }

		public override void SetAlias(string? alias)
		{
			if (alias == null)
				return;

			SubQuery.SetAlias(alias);

			if (alias.Contains('<', StringComparison.Ordinal))
				return;

			var table = SelectQuery.From.Tables.FirstOrDefault();

			if (table is { Alias: null })
				table.Alias = alias;
		}

		public override IBuildContext? GetContext(Expression expression, BuildInfo buildInfo)
		{
			expression = SequenceHelper.CorrectExpression(expression, this, SubQuery);
			return SubQuery.GetContext(expression, buildInfo);
		}

		public override SqlStatement GetResultStatement()
		{
			return new SqlSelectStatement(SelectQuery);
		}

		public override void SetRunQuery<T>(Query<T> query, Expression expr)
		{
			SubQuery.SetRunQuery(query, expr);
		}

		public override IBuildContext Clone(CloningContext context)
		{
			var selectQuery = context.CloneElement(SelectQuery);

			return new SubQueryContext(context.CloneContext(SubQuery), selectQuery, false) { IsSelectWrapper = IsSelectWrapper };
		}

		public override Expression MakeExpression(Expression path, ProjectFlags flags)
		{
			if (flags.IsRoot() && SequenceHelper.IsSameContext(path, this))
				return path;

			var corrected = SequenceHelper.CorrectExpression(path, this, SubQuery);

			// Expand hands a member's defining expression to the caller, and a value bound to this subquery's row set
			// is then evaluated at the caller's level - a window function referenced from the parent lands inside
			// whatever the parent computes. Materialize such a value as a column instead. Everything else keeps
			// expanding below: a member arriving as a placeholder rather than as its own expression is not what the
			// other Expand callers read - the keyed eager-load strategy stops recognizing its dependencies (#5867).
			if (flags.IsExpand()
				&& Builder.BuildSqlExpression(SubQuery, corrected) is SqlPlaceholderExpression sqlValue
				&& QueryHelper.ContainsAggregationOrWindowFunction(sqlValue.Sql))
			{
				return Builder.UpdateNesting(this, sqlValue);
			}

			var result = Builder.BuildExpression(SubQuery, corrected);

			// Extract hands the defining expressions of the members upward and lifts only what is already SQL.
			// A window function or an aggregate call is not SQL yet, so it would cross this boundary as a call over
			// lifted columns and be computed over this query's row set: after its WHERE, where the condition of a join
			// goes. Translate it in the subquery instead, so it crosses the boundary as a column.
			if (flags.IsForJoinedProjection())
				result = new RowSetBoundCallMaterializer(this).Visit(result);

			if (flags.IsTraverse() || flags.IsAggregationRoot() || flags.IsTable() || flags.IsAssociationRoot() || flags.IsRoot() || flags.IsSubquery())
			{
				return result;
			}

			if (ExpressionEqualityComparer.Instance.Equals(corrected, result))
			{
				return path;
			}

			result = SequenceHelper.CorrectTrackingPath(Builder, result, path);

			// correct all placeholders, they should target to appropriate SubQuery.SelectQuery
			//
			result = Builder.UpdateNesting(this, result);
			result = SequenceHelper.CorrectSelectQuery(result, SelectQuery);

			// remap back, especially for Recursive CTE. AssociationRoot already returned above, so the guard
			// this used to carry could never be false.
			result = SequenceHelper.ReplaceContext(result, SubQuery, this);

			return result;
		}

		// Walks an extracted projection innermost call first. A call whose SQL holds a window function or an aggregate
		// at this level becomes a placeholder, and whatever wraps it stays an expression over that placeholder, so a
		// client method or a ToString() around it still runs on the client. Any other translation is dropped and the build
		// cache restored, so it does not hand the caller SQL for a call it would have left on the client. The snapshot
		// covers the cache only: a column or an APPLY that the dropped translation added to the query stays there.
		sealed class RowSetBoundCallMaterializer : ExpressionVisitorBase
		{
			readonly SubQueryContext _context;

			public RowSetBoundCallMaterializer(SubQueryContext context)
			{
				_context = context;
			}

			protected override Expression VisitLambda<T>(Expression<T> node) => node;

			internal override Expression VisitSqlEagerLoadExpression(SqlEagerLoadExpression node) => node;

			protected override Expression VisitMethodCall(MethodCallExpression node)
			{
				var visited = base.VisitMethodCall(node);

				if (!ReferenceEquals(visited, node) || !_context.MappingSchema.IsScalarType(node.Type))
					return visited;

				using var snapshot = _context.Builder.CreateSnapshot();

				if (_context.Builder.BuildSqlExpression(_context.SubQuery, node) is SqlPlaceholderExpression placeholder
					&& QueryHelper.ContainsAggregationOrWindowFunction(placeholder.Sql))
				{
					snapshot.Accept();

					return placeholder.WithType(node.Type);
				}

				return node;
			}
		}

		public virtual  bool NeedsSubqueryForComparison => false;
		public override bool IsOptional                 => SubQuery.IsOptional;
	}
}
