using System;
using System.Diagnostics;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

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

			var result = Builder.BuildExpression(SubQuery, corrected);

			// Extract hands the defining expressions of the members upward and lifts only what is already SQL.
			// A window function or an aggregate call is not SQL yet, so it would cross this boundary as a call over
			// lifted columns, alone or inside a conversion or an operator, and be computed over this query's row set
			// (after its WHERE). Translate it in the subquery instead, so it crosses the boundary as a column.
			if (flags.IsExtractProjection())
				result = MaterializeRowSetBoundMembers(corrected, result);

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

		// Walks an extracted projection by path, the way the Expand branch above reads one member: constructors are
		// walked member by member, and any other value (a member, or the whole result when a single member was
		// extracted) goes to MaterializeRowSetBoundValue.
		Expression MaterializeRowSetBoundMembers(Expression path, Expression projection)
		{
			switch (projection)
			{
				case MemberInitExpression memberInit:
				{
					var newExpression = (NewExpression)MaterializeRowSetBoundMembers(path, memberInit.NewExpression);
					var bindings      = memberInit.Bindings
						.Select(b => b is MemberAssignment ma ? ma.Update(MaterializeMember(path, ma.Member, ma.Expression)) : b)
						.ToList();

					return memberInit.Update(newExpression, bindings);
				}

				case NewExpression { Constructor: { } constructor } newExpression:
				{
					// An anonymous type names its members; a positional constructor (a record) is read through the
					// member its parameter maps to, as Project reads it.
					var members    = newExpression.Members;
					var parameters = members == null ? constructor.GetParameters() : null;

					var arguments = newExpression.Arguments
						.Select((a, i) =>
						{
							var member = members != null
								? members[i]
								: SqlGenericConstructorExpression.FindMember(constructor.DeclaringType!, parameters![i]);

							return member == null ? a : MaterializeMember(path, member, a);
						})
						.ToList();

					return newExpression.Update(arguments);
				}

				case SqlGenericConstructorExpression generic:
				{
					var assignments = generic.Assignments
						.Select(a => a.WithExpression(MaterializeMember(path, a.MemberInfo, a.Expression)))
						.ToList();

					var parameters = generic.Parameters
						.Select(p => p.MemberInfo == null ? p : p.WithExpression(MaterializeMember(path, p.MemberInfo, p.Expression)))
						.ToList();

					return generic
						.ReplaceAssignments(assignments.AsReadOnly())
						.ReplaceParameters(parameters.AsReadOnly());
				}
			}

			return MaterializeRowSetBoundValue(path, projection);
		}

		Expression MaterializeMember(Expression path, MemberInfo member, Expression value)
		{
			if (value is SqlPlaceholderExpression || member.DeclaringType?.IsAssignableFrom(path.Type) != true)
				return value;

			return MaterializeRowSetBoundMembers(Expression.MakeMemberAccess(path, member), value);
		}

		// A scalar value holding a call that is not SQL yet - the call itself, or one wrapped in a conversion,
		// arithmetic, a comparison or a condition - is translated in the subquery by its path, and kept as a column
		// when its SQL is bound to the subquery's row set.
		Expression MaterializeRowSetBoundValue(Expression path, Expression value)
		{
			if (value is not SqlPlaceholderExpression
				&& MappingSchema.IsScalarType(value.Type)
				&& value.Find(static e => e is MethodCallExpression) != null
				&& Builder.BuildSqlExpression(SubQuery, path) is SqlPlaceholderExpression placeholder
				&& QueryHelper.ContainsAggregationOrWindowFunction(placeholder.Sql))
			{
				return placeholder;
			}

			return value;
		}

		public virtual  bool NeedsSubqueryForComparison => false;
		public override bool IsOptional                 => SubQuery.IsOptional;
	}
}
