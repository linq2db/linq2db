using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq.Builder
{
	partial class ExpressionBuilder
	{
		static readonly ObjectPool<FinalizeExpressionVisitor> _finalizeVisitorPool = new(() => new FinalizeExpressionVisitor(), v => v.Cleanup(), 100);

		public ColumnDescriptor? CurrentDescriptor => _buildVisitor.CurrentDescriptor;

#pragma warning disable RS0059 // Do not add multiple public overloads with optional parameters
		public Expression BuildSqlExpression(IBuildContext? context, Expression expression, BuildPurpose buildPurpose, BuildFlags buildFlags, string? alias = null)
#pragma warning restore RS0059 // Do not add multiple public overloads with optional parameters
		{
			var result = _buildVisitor.BuildExpression(context, expression, buildPurpose, buildFlags, alias);
			return context != null ? UpdateNesting(context, result) : result;
		}

#pragma warning disable RS0059 // Do not add multiple public overloads with optional parameters
		public Expression BuildSqlExpression(IBuildContext? context, Expression expression, BuildFlags buildFlags, string? alias = null)
#pragma warning restore RS0059 // Do not add multiple public overloads with optional parameters
		{
			var result = _buildVisitor.BuildExpression(context, expression, BuildPurpose.Sql, buildFlags, alias);
			return context != null ? UpdateNesting(context, result) : result;
		}

		public Expression BuildSqlExpression(IBuildContext? context, Expression expression)
		{
			var result = _buildVisitor.BuildExpression(context, expression, BuildPurpose.Sql);
			return context != null ? UpdateNesting(context, result) : result;
		}

		public Expression BuildExpression(IBuildContext? context, Expression expression, BuildFlags buildFlags, string? alias = null)
		{
			return _buildVisitor.BuildExpression(context, expression, buildFlags, alias);
		}

		public Expression BuildExpression(IBuildContext context, Expression expression)
		{
			return _buildVisitor.BuildExpression(context, expression);
		}

		public Expression BuildRootExpression(Expression expression)
		{
			return _buildVisitor.BuildExpression(expression, BuildPurpose.Root);
		}

		public Expression BuildExtractExpression(IBuildContext context, Expression expression)
		{
			return _buildVisitor.BuildExpression(context, expression, BuildPurpose.Extract);
		}

		public Expression BuildExtractExpression(IBuildContext context, Expression expression, BuildFlags buildFlags)
		{
			return _buildVisitor.BuildExpression(context, expression, BuildPurpose.Extract, buildFlags);
		}

		public Expression BuildExpandExpression(Expression expression)
		{
			return _buildVisitor.BuildExpression(expression, BuildPurpose.Expand, BuildFlags.None);
		}

		public Expression BuildExpandExpression(IBuildContext context, Expression expression)
		{
			return _buildVisitor.BuildExpression(context, expression, BuildPurpose.Expand, BuildFlags.None);
		}

		public Expression BuildSubqueryExpression(Expression expression)
		{
			return _buildVisitor.BuildExpression(expression, BuildPurpose.SubQuery);
		}

		public Expression BuildTableExpression(Expression expression)
		{
			return _buildVisitor.BuildExpression(expression, BuildPurpose.Table);
		}

		/// <summary>
		/// Finds the context that keeps the LoadWith of <paramref name="expression"/>. It is the table the path leads to,
		/// unless a context on the way keeps a LoadWith of its own.
		/// </summary>
		public Expression BuildLoadWithExpression(Expression expression)
		{
			return _buildVisitor.BuildExpression(expression, BuildPurpose.Table, BuildFlags.ForLoadWith);
		}

		public Expression BuildTraverseExpression(Expression expression)
		{
			return _buildVisitor.BuildExpression(expression, BuildPurpose.Traverse);
		}

		public Expression BuildAggregationRootExpression(Expression expression)
		{
			return _buildVisitor.BuildExpression(expression, BuildPurpose.AggregationRoot);
		}

		public Expression ConvertToExtensionSql(IBuildContext context, Expression expression, ColumnDescriptor? columnDescriptor, bool? inlineParameters)
		{
			return _buildVisitor.ConvertToExtensionSql(context, expression, columnDescriptor, inlineParameters);
		}

		bool _handlingAlias;

		Expression CheckForAlias(IBuildContext context, MemberExpression memberExpression, EntityDescriptor entityDescriptor, string alias)
		{
			if (_handlingAlias)
				return memberExpression;

			var otherProp = entityDescriptor.TypeAccessor.GetMemberByName(alias);

			if (otherProp == null)
				return memberExpression;

			var newPath     = Expression.MakeMemberAccess(memberExpression.Expression, otherProp.MemberInfo);

			_handlingAlias = true;
			var aliasResult = BuildExpression(context, newPath);
			_handlingAlias = false;

			return aliasResult switch
			{
				SqlErrorExpression or DefaultValueExpression => memberExpression,
				_ => aliasResult,
			};
		}

		public bool HandleAlias(IBuildContext context, Expression expression, [NotNullWhen(true)] out Expression? result)
		{
			result = null;

			if (expression is not MemberExpression memberExpression)
				return false;

			var ed = MappingSchema.GetEntityDescriptor(memberExpression.Expression!.Type);

			if (ed.Aliases == null)
				return false;

			var testedColumn = ed.Columns.FirstOrDefault(c =>
				MemberInfoComparer.Instance.Equals(c.MemberInfo, memberExpression.Member));

			if (testedColumn != null)
			{
				var otherColumns = ed.Aliases.Where(a => string.Equals(a.Value, testedColumn.MemberName, System.StringComparison.Ordinal));

				foreach (var other in otherColumns)
				{
					var newResult = CheckForAlias(context, memberExpression, ed, other.Key);
					if (!ReferenceEquals(newResult, memberExpression))
					{
						result = newResult;
						return true;
					}
				}
			}
			else
			{
				if (ed.Aliases.TryGetValue(memberExpression.Member.Name, out var alias))
				{
					var newResult = CheckForAlias(context, memberExpression, ed, alias);
					if (!ReferenceEquals(newResult, memberExpression))
					{
						result = newResult;
						return true;
					}
				}
			}

			return false;
		}
	}
}
