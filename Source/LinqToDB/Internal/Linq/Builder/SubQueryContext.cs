using System;
using System.Diagnostics;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB.Expressions;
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

			// A DISTINCT is the same kind of boundary for every computed value it projects. Its row set is defined by
			// the values in its list, so whatever reads a value of a DISTINCT row - the final projection, an eager-load
			// key, an outer join's null check, a member of a nested object, a CTE field built again from its path -
			// must read that value, not re-evaluate it above the boundary from its operands: an operand pulled up
			// through the DISTINCT becomes one more DISTINCT column and changes which rows it keeps (#6541).
			//
			// So the identity of a value of a DISTINCT row (Traverse), and the root of a member path into one, is the
			// DISTINCT row itself: descending below it hands the caller the inner projection to evaluate (x.A.K).
			if (SelectQuery.Select.IsDistinct && (flags.IsTraverse() || (flags.IsRoot() && path is MemberExpression)))
			{
				return path;
			}

			var result = Builder.BuildExpression(SubQuery, corrected);

			// And every computed value in an answer that carries values becomes its DISTINCT column. A plain column is
			// left as it is: its operand is the value itself, and the keyed eager-load strategy reads it as a member.
			if (SelectQuery.Select.IsDistinct && !IsStructuralRequest(flags))
			{
				result = new ComputedDistinctValueVisitor(this).Visit(result)!;
			}

			if (flags.IsTraverse() || flags.IsAggregationRoot() || flags.IsTable() || flags.IsAssociationRoot() || flags.IsRoot() || flags.IsSubquery())
			{
				return result;
			}

			if (ExpressionEqualityComparer.Instance.Equals(corrected, result))
			{
				return path;
			}

			result = SequenceHelper.CorrectTrackingPath(Builder, result, path);

			// A computed DISTINCT value is identified by its member here, not by its path below: a caller that builds
			// the value again from the path (a CTE field) then reads the column too.
			if (SelectQuery.Select.IsDistinct)
			{
				result = result.Transform(this, static (owner, e) =>
				{
					if (e is SqlPlaceholderExpression { TrackingPath: MemberExpression trackingPath } placeholder
						&& placeholder.Path is not SqlPathExpression
						&& owner.IsComputedDistinctValue(placeholder.Sql))
					{
						return placeholder.WithPath(trackingPath);
					}

					return e;
				});
			}

			// correct all placeholders, they should target to appropriate SubQuery.SelectQuery
			//
			result = Builder.UpdateNesting(this, result);
			result = SequenceHelper.CorrectSelectQuery(result, SelectQuery);

			// remap back, especially for Recursive CTE. AssociationRoot already returned above, so the guard
			// this used to carry could never be false.
			result = SequenceHelper.ReplaceContext(result, SubQuery, this);

			return result;
		}

		static bool IsStructuralRequest(ProjectFlags flags)
		{
			return flags.IsTraverse() || flags.IsAggregationRoot() || flags.IsTable() || flags.IsAssociationRoot() || flags.IsRoot() || flags.IsSubquery();
		}

		bool IsComputedDistinctValue(ISqlExpression sql)
		{
			if (!SelectQuery.Select.IsDistinct || QueryHelper.IsConstantFast(sql))
			{
				return false;
			}

			var underlying = QueryHelper.GetUnderlyingExpression(QueryHelper.UnwrapNullablity(sql));

			if (underlying != null)
			{
				underlying = QueryHelper.UnwrapNullablity(underlying);
			}

			return underlying is not SqlField;
		}

		// A self-contained scalar sub-expression over this subquery's source (it references a context and binds no
		// lambda parameter of its own) whose value is computed rather than a plain column.
		bool TryBuildComputedDistinctValue(Expression expression, out SqlPlaceholderExpression placeholder)
		{
			placeholder = null!;

			if (expression is ContextRefExpression or SqlPlaceholderExpression or LambdaExpression
				|| !Builder.MappingSchema.IsScalarType(expression.Type))
			{
				return false;
			}

			if (expression.Find(static e => e is ContextRefExpression) == null
				|| expression.Find(static e => e is ParameterExpression) != null)
			{
				return false;
			}

			if (Builder.BuildSqlExpression(SubQuery, expression) is not SqlPlaceholderExpression sqlValue
				|| !IsComputedDistinctValue(sqlValue.Sql))
			{
				return false;
			}

			// The value has no member of its own here: give it a path anchored at this subquery, so that whoever
			// rebuilds it from the path reads the column too.
			placeholder = sqlValue.WithPath(new SqlPathExpression([SequenceHelper.CreateRef(this), expression], expression.Type));

			return true;
		}

		sealed class ComputedDistinctValueVisitor(SubQueryContext owner) : ExpressionVisitorBase
		{
			public override Expression? Visit(Expression? node)
			{
				if (node != null && owner.TryBuildComputedDistinctValue(node, out var placeholder))
				{
					return placeholder;
				}

				return base.Visit(node);
			}
		}

		public virtual  bool NeedsSubqueryForComparison => false;
		public override bool IsOptional                 => SubQuery.IsOptional;
	}
}
