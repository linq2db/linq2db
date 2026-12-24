using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Expressions.ExpressionVisitors;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Interceptors;
using LinqToDB.Internal.Mapping;
using LinqToDB.Internal.Reflection;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Internal.SqlQuery.Visitors;
using LinqToDB.Mapping;
using LinqToDB.Reflection;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.Linq.Builder
{
	internal partial class ExpressionBuilder
	{
		#region LinqOptions shortcuts

		public CompareNulls CompareNulls => DataOptions.LinqOptions.CompareNulls;

		#endregion

		#region Build Where

		public IBuildContext? BuildWhere(
			IBuildContext sequence,
			LambdaExpression condition,
			bool enforceHaving,
			out Expression? error)
		{
			error = null;

			var buildSequence = sequence;

			if (enforceHaving)
			{
				var root = sequence.Builder.GetRootContext(sequence, true);

				if (root != null && root.BuildContext is GroupByBuilder.GroupByContext groupByContext)
				{
					buildSequence = groupByContext.SubQuery;
				}
			}

			if (!enforceHaving)
			{
				if (buildSequence is not SubQueryContext { NeedsSubqueryForComparison: false } subQuery)
				{
					buildSequence = new SubQueryContext(sequence);
				}

				sequence.SetAlias(condition.Parameters[0].Name);
				sequence = buildSequence;
			}

			var body = SequenceHelper.PrepareBody(condition, sequence);
			var expr = body.Unwrap();

			var sc = new SqlSearchCondition();

			if (!_buildVisitor.BuildSearchCondition(buildSequence, expr, sc, out var errorExpr))
			{
				error = null != errorExpr.Find(e => e is SqlPlaceholderExpression) ? SqlErrorExpression.EnsureError(expr) : errorExpr;

				return null;
			}

			if (!enforceHaving && QueryHelper.ContainsWindowFunction(sc))
			{
				error = new SqlErrorExpression(expr, ErrorHelper.Error_WindowFunctionsInSearchCondition, expr.Type);
				return null;
			}

			if (enforceHaving)
				buildSequence.SelectQuery.Having.ConcatSearchCondition(sc);
			else
				buildSequence.SelectQuery.Where.ConcatSearchCondition(sc);

			if (!enforceHaving)
			{
				return buildSequence;
			}

			return sequence;
		}

		#endregion

		#region Build Skip/Take

		public void BuildTake(IBuildContext sequence, ISqlExpression expr, TakeHints? hints)
		{
			var sql = sequence.SelectQuery;

			if (hints != null && !DataContext.SqlProviderFlags.GetIsTakeHintsSupported(hints.Value))
				throw new LinqToDBException($"TakeHints are {hints} not supported by current database");

			if (hints != null && sql.Select.SkipValue != null)
				throw new LinqToDBException("Take with hints could not be applied with Skip");

			if (sql.Select.TakeValue != null)
			{
				expr = new SqlConditionExpression(
					new SqlPredicate.ExprExpr(sql.Select.TakeValue, SqlPredicate.Operator.Less, expr, null),
					sql.Select.TakeValue,
					expr);
			}

			sql.Select.Take(expr, hints);
		}

		public void BuildSkip(IBuildContext sequence, ISqlExpression expr)
		{
			var sql = sequence.SelectQuery;

			if (sql.Select.TakeHints != null)
				throw new LinqToDBException("Skip could not be applied with Take with hints");

			if (sql.Select.SkipValue != null)
				sql.Select.Skip(new SqlBinaryExpression(typeof(int), sql.Select.SkipValue, "+", expr, Precedence.Additive));
			else
				sql.Select.Skip(expr);

			if (sql.Select.TakeValue != null)
			{
				sql.Select.Take(
					new SqlBinaryExpression(typeof(int), sql.Select.TakeValue, "-", expr, Precedence.Additive),
					sql.Select.TakeHints);
			}
		}

		#endregion

		#region SubQueryToSql

		public static bool NeedsSubqueryValidation(IDataContext dataContext)
		{
			return !dataContext.SqlProviderFlags.IsApplyJoinSupported;
		}

		/// <summary>
		/// Checks that provider can handle limitation inside subquery. This function is tightly coupled with <see cref="SelectQueryOptimizerVisitor.OptimizeApplyJoin"/>
		/// </summary>
		/// <param name="context"></param>
		/// <param name="loadedSeparately">A collection <paramref name="context"/> stands for is read by a query of its own (an eager load), not joined to <paramref name="parent"/>.</param>
		/// <returns></returns>
		public bool IsSupportedSubquery(IBuildContext parent, IBuildContext context, bool loadedSeparately, out string? errorMessage)
		{
			errorMessage = null;

			if (!ValidateSubqueries)
				return true;

			// No check during recursion. Cloning may fail
			if (parent.Builder.IsRecursiveBuild)
				return true;

			if (NeedsSubqueryValidation(context.Builder.DataContext))
			{
				// We are trying to simulate what will be with query after optimizer's work
				//
				var cloningContext = new CloningContext();

				var clonedParentContext = cloningContext.CloneContext(parent);
				var clonedContext       = cloningContext.CloneContext(context);

				cloningContext.UpdateContextParents();

				SqlJoinedTable? fakeJoin = null;

				using var snapshot = _buildVisitor.CreateSnapshot();

				var expr = parent.Builder.BuildSqlExpression(clonedContext, new ContextRefExpression(clonedContext.ElementType, clonedContext));

				// An eager-loaded collection that does not reference the parent never joins it. A join simulated for it would
				// only keep the optimizer from simplifying the parent's own joins.
				if (loadedSeparately && !context.IsSingleElement && !QueryHelper.IsDependsOnOuterSources(clonedContext.SelectQuery))
					return true;

				// add fake join there is no still reference
				if (clonedParentContext.SelectQuery.From.Tables.Count > 0
					&& clonedParentContext.SelectQuery.Find(e => e is SelectQuery sc && sc == clonedContext.SelectQuery) == null)
				{
					fakeJoin = clonedContext.SelectQuery.OuterApply().JoinedTable;

					clonedParentContext.SelectQuery.From.Tables[0].Joins.Add(fakeJoin);
				}

				expr = parent.Builder.ToColumns(clonedParentContext, expr);

				using var visitor = QueryHelper.SelectOptimizer.Allocate();

#if DEBUG

				var sqlText = clonedParentContext.SelectQuery.ToDebugString();

#endif

				var optimizedQuery = (SelectQuery)visitor.Value.Optimize(
					root: clonedParentContext.SelectQuery,
					rootElement: clonedParentContext.SelectQuery,
					providerFlags: parent.Builder.DataContext.SqlProviderFlags,
					removeWeakJoins: false,
					dataOptions: parent.Builder.DataOptions,
					mappingSchema: context.MappingSchema,
					evaluationContext: new EvaluationContext()
				);

				if (!SqlProviderHelper.IsValidQuery(optimizedQuery,
						parentQuery: null,
						fakeJoin: fakeJoin,
						columnSubqueryLevel: null,
						parent.Builder.DataContext.SqlProviderFlags,
						out errorMessage))
				{
					return false;
				}
			}

			return true;
		}

		#endregion

		#region ConvertExpression

		public Expression ConvertExpression(Expression expression)
		{
			using var visitor = _exposeVisitorPool.Allocate();

			var result = visitor.Value.ExposeExpression(DataContext, _optimizationContext, ParameterValues, expression, optimizeConditions : false, compactBinary : false, isSingleConvert: true);

			return result;
		}

		public Expression ConvertSingleExpression(Expression expression)
		{
			// We can convert only these expressions, so it is shortcut to do not allocate visitor

			if (expression.NodeType is ExpressionType.Call
									or ExpressionType.MemberAccess
									or ExpressionType.New
				|| expression is BinaryExpression or UnaryExpression)
			{
				var result = ConvertExpression(expression);

				return result;
			}

			return expression;
		}

		#endregion

		#region BuildExpression

		public bool TryConvertToSql(IBuildContext context, Expression expression, [NotNullWhen(true)] out ISqlExpression? translated)
		{
			var translatedExpr = BuildSqlExpression(context, expression);

			if (translatedExpr is SqlPlaceholderExpression placeholder)
			{
				placeholder = UpdateNesting(context, placeholder);
				translated = placeholder.Sql;
				return true;

			}

			translated = null;
			return false;
		}

		public ISqlExpression ConvertToSql(IBuildContext? context, Expression expression, bool isPureExpression = false)
		{
			var translatedExpr = BuildSqlExpression(context, expression, BuildPurpose.Sql, isPureExpression ? BuildFlags.FormatAsExpression : BuildFlags.None);

			if (translatedExpr is SqlPlaceholderExpression { Sql: var sql })
			{
				return sql;
			}

			throw SqlErrorExpression.EnsureError(translatedExpr, expression.Type).CreateException();
		}

		public IDisposable UsingColumnDescriptor(ColumnDescriptor? columnDescriptor)
		{
			return _buildVisitor.UsingColumnDescriptor(columnDescriptor);
		}

		internal IDisposable UsingColumnDescriptorBeside(ColumnDescriptor? columnDescriptor, ISqlExpression expr)
		{
			return _buildVisitor.UsingColumnDescriptorBeside(columnDescriptor, expr);
		}

#pragma warning disable RS0059 // Do not add multiple public overloads with optional parameters
		public static SqlPlaceholderExpression CreatePlaceholder(IBuildContext? context, ISqlExpression sqlExpression,
#pragma warning restore RS0059 // Do not add multiple public overloads with optional parameters
			Expression path, Type? convertType = null, string? alias = null, int? index = null, Expression? trackingPath = null)
		{
			var placeholder = new SqlPlaceholderExpression(context?.SelectQuery, sqlExpression, path, convertType, alias, index, trackingPath ?? path);
			return placeholder;
		}

#pragma warning disable RS0059 // Do not add multiple public overloads with optional parameters
		public static SqlPlaceholderExpression CreatePlaceholder(SelectQuery? selectQuery, ISqlExpression sqlExpression,
#pragma warning restore RS0059 // Do not add multiple public overloads with optional parameters
			Expression path, Type? convertType = null, string? alias = null, int? index = null, Expression? trackingPath = null)
		{
			var placeholder = new SqlPlaceholderExpression(selectQuery, sqlExpression, path, convertType, alias, index, trackingPath ?? path);
			return placeholder;
		}

		public bool IsForceParameter(Expression expression, ColumnDescriptor? columnDescriptor)
		{
			if (columnDescriptor?.ValueConverter != null)
			{
				return true;
			}

			var converter = MappingSchema.GetConvertExpression(expression.Type, typeof(DataParameter), false, false);
			if (converter != null)
			{
				return true;
			}

			return false;
		}

		public ISqlExpression PosProcessCustomExpression(ISqlExpression sqlExpression, NullabilityContext nullabilityContext)
		{
			if (sqlExpression is SqlExpression { Expr: "{0}", Parameters.Length: 1 } expr)
			{
				var expressionNull = nullabilityContext.CanBeNull(sqlExpression);
				var argNull        = nullabilityContext.CanBeNull(expr.Parameters[0]);

				if (expressionNull != argNull)
					return SqlNullabilityExpression.ApplyNullability(expr.Parameters[0], expressionNull);

				return expr.Parameters[0];
			}

			return sqlExpression;
		}

		#endregion

		#region CanBeConstant

		public bool CanBeConstant(Expression expr)
		{
			if (!ParametersContext.CanBeConstant(expr))
			{
				return false;
			}

			return _optimizationContext.IsImmutable(expr);
		}

		#endregion

		#region CanBeEvaluatedOnClient

		/// <summary>
		/// Check if <paramref name="expr"/> could be evaluated on client side.
		/// </summary>
		public bool CanBeEvaluatedOnClient(Expression expr)
		{
			var result = _optimizationContext.CanBeEvaluatedOnClient(expr);
			return result;
		}

		internal bool IsServerSideOnly(Expression expr)
		{
			return _optimizationContext.IsServerSideOnly(expr);
		}

		Expression? _currentlyTestingForTranslation;

		public bool HasTranslation(Expression expression)
		{
			expression = expression.Unwrap();

			if (expression == _currentlyTestingForTranslation)
				return false;

			var saved = _currentlyTestingForTranslation;
			_currentlyTestingForTranslation = expression;
			try
			{
				if (_buildVisitor.TranslateMember(_buildVisitor.BuildContext, expression, out _))
					return true;

				if (expression is BinaryExpression binary)
					return HasTranslation(binary.Left) || HasTranslation(binary.Right);

				return false;
			}
			finally
			{
				_currentlyTestingForTranslation = saved;
			}
		}

		#endregion

		#region Build Constant

		readonly Dictionary<(Expression, ColumnDescriptor?, int),SqlValue> _constants = new ();

		public SqlValue? BuildConstant(MappingSchema mappingSchema, Expression expr, ColumnDescriptor? columnDescriptor)
		{
			var key = (expr, columnDescriptor, ((IConfigurationID)mappingSchema).ConfigurationID);
			if (_constants.TryGetValue(key, out var sqlValue))
				return sqlValue;

			var dbType = columnDescriptor?.GetDbDataType(true).WithSystemType(expr.Type) ?? mappingSchema.GetDbDataType(expr.Type);

			var unwrapped = expr.Unwrap();
			if (unwrapped != expr && !mappingSchema.ValueToSqlConverter.CanConvert(dbType.SystemType) &&
				mappingSchema.ValueToSqlConverter.CanConvert(unwrapped.Type))
			{
				dbType = dbType.WithSystemType(unwrapped.Type);
				expr = unwrapped;
			}

			dbType = dbType.WithSystemType(expr.Type);

			var hasConverter = false;

			if (columnDescriptor != null)
			{
				expr = columnDescriptor.ApplyConversions(expr, dbType, true);
			}
			else
			{
				if (!mappingSchema.ValueToSqlConverter.CanConvert(dbType.SystemType))
				{
					expr = ColumnDescriptor.ApplyConversions(mappingSchema, expr, dbType, null, true);
				}
				else
				{
					hasConverter = true;
				}
			}

			var value = EvaluateExpression(expr);

			if (dbType.DataType == DataType.Undefined
				&& ((value is not null && value.GetType() != dbType.SystemType)
					 || (value is null && expr.Type != dbType.SystemType)))
			{
				dbType = mappingSchema.GetDbDataType(value?.GetType() ?? expr.Type);
			}

			if (dbType.DataType == DataType.Undefined && !hasConverter)
				return null;

			sqlValue = mappingSchema.GetSqlValue(expr.Type, value, dbType);

			if (columnDescriptor != null)
			{
				sqlValue.ValueType = dbType;
			}

			ParametersContext.RegisterSqlValue(expr, sqlValue);
			_constants.Add(key, sqlValue);

			return sqlValue;
		}

		#endregion

		#region Predicate Converter

		#region ConvertCompare

		public bool TryGenerateComparison(
			IBuildContext? context,
			Expression left,
			Expression right,
			[NotNullWhen(true)] out SqlSearchCondition? searchCondition,
			[NotNullWhen(false)] out SqlErrorExpression? error,
			BuildPurpose? buildPurpose = default)
		{
			return _buildVisitor.TryGenerateComparison(context, left, right, out searchCondition, out error, buildPurpose);
		}

		public SqlSearchCondition GenerateComparison(
			IBuildContext? context,
			Expression left,
			Expression right,
			BuildPurpose? buildPurpose = default)
		{
			return _buildVisitor.GenerateComparison(context, left, right, buildPurpose);
		}

		sealed class PlaceholderCollectVisitor : ExpressionVisitorBase
		{
			readonly List<SqlPlaceholderExpression> _collected = new();
			bool                                    _includeDefaultIfEmpty;

			public IReadOnlyList<SqlPlaceholderExpression> Collected => _collected;

			public override void Cleanup()
			{
				_includeDefaultIfEmpty = false;
				_collected.Clear();
				base.Cleanup();
			}

			public override Expression VisitSqlPlaceholderExpression(SqlPlaceholderExpression node)
			{
				_collected.Add(node);
				return base.VisitSqlPlaceholderExpression(node);
			}

			public override Expression VisitSqlDefaultIfEmptyExpression(SqlDefaultIfEmptyExpression node)
			{
				if (!_includeDefaultIfEmpty)
				{
					// Do not collect placeholders from NotNullExpressions
					Visit(node.InnerExpression);
					return node;
				}

				return base.VisitSqlDefaultIfEmptyExpression(node);
			}

			public IReadOnlyList<SqlPlaceholderExpression> CollectPlaceholders(Expression expression, bool includeDefaultIfEmpty)
			{
				Cleanup();
				_includeDefaultIfEmpty = includeDefaultIfEmpty;
				Visit(expression);
				return Collected;
			}
		}

		public static List<SqlPlaceholderExpression> CollectPlaceholders(Expression expression, bool includeDefaultIfEmpty)
		{
			using var visitor = _placeholderCollectorPool.Allocate();

			return visitor.Value.CollectPlaceholders(expression, includeDefaultIfEmpty).ToList();
		}

		public static List<SqlPlaceholderExpression> CollectDistinctPlaceholders(Expression expression, bool includeDefaultIfEmpty)
		{
			using var visitor = _placeholderCollectorPool.Allocate();

			return visitor.Value.CollectPlaceholders(expression, includeDefaultIfEmpty).Distinct().ToList();
		}

		public bool CollectNullCompareExpressions(IBuildContext context, Expression expression, List<Expression> result)
		{
			switch (expression.NodeType)
			{
				case ExpressionType.Constant:
				case ExpressionType.Default:
				{
					result.Add(expression);
					return true;
				}
			}

			if (expression is SqlPlaceholderExpression or DefaultValueExpression)
			{
				result.Add(expression);
				return true;
			}

			if (expression is SqlGenericConstructorExpression generic)
			{
				foreach (var assignment in generic.Assignments)
				{
					if (!CollectNullCompareExpressions(context, assignment.Expression, result))
						return false;
				}

				foreach (var parameter in generic.Parameters)
				{
					if (!CollectNullCompareExpressions(context, parameter.Expression, result))
						return false;
				}

				return true;
			}

			if (expression is SqlDefaultIfEmptyExpression defaultIfEmptyExpression)
			{
				result.AddRange(defaultIfEmptyExpression.NotNullExpressions);
				return true;
			}

			if (expression is SqlEagerLoadExpression)
				return true;

			return false;
		}

		#endregion

		#region Parameters

		public static DbDataType GetMemberDataType(MappingSchema mappingSchema, MemberInfo member)
		{
			var typeResult = new DbDataType(member.GetMemberType());

			var dta = mappingSchema.GetAttribute<DataTypeAttribute>(member.ReflectedType!, member);
			var ca  = mappingSchema.GetAttribute<ColumnAttribute>  (member.ReflectedType!, member);

			var dataType = ca?.DataType ?? dta?.DataType;

			if (dataType != null)
				typeResult = typeResult.WithDataType(dataType.Value);

			var dbType = ca?.DbType ?? dta?.DbType;
			if (dbType != null)
				typeResult = typeResult.WithDbType(dbType);

			if (ca != null && ca.HasLength())
				typeResult = typeResult.WithLength(ca.Length);

			return typeResult;
		}

		#endregion

		#region MakeIsPredicate

		public ISqlPredicate? MakeIsPredicate(TableBuilder.TableContext table, Type typeOperand)
		{
			return MakeIsPredicate(table, table.InheritanceMapping, typeOperand, static (table, name) => table.SqlTable.FindFieldByMemberName(name) ?? throw new LinqToDBException($"Field {name} not found in table {table.SqlTable}"));
		}

		public ISqlPredicate? MakeIsPredicate<TContext>(
			TContext getSqlContext,
			IReadOnlyList<InheritanceMapping> inheritanceMapping,
			Type toType,
			Func<TContext, string, ISqlExpression> getSql)
		{
			var notEqual       = false;
			var discriminators = new List<object?>(inheritanceMapping.Count);

			foreach (var im1 in inheritanceMapping)
			{
				if (toType.IsAssignableFrom(im1.Type))
				{
					if (im1.IsDefault)
					{
						notEqual = true;
						break;
					}

					discriminators.Add(im1.Code);
				}
			}

			if (notEqual)
			{
				discriminators.Clear();

				foreach (var im2 in inheritanceMapping)
				{
					if (!toType.IsAssignableFrom(im2.Type))
					{
						if (im2.IsDefault)
							throw new InvalidOperationException($"Multiple default inheritance mappings for {toType}");

						discriminators.Add(im2.Code);
					}
				}
			}

			if (discriminators.Count == 0 || discriminators.Count == inheritanceMapping.Count)
			{
				var all = (notEqual && discriminators.Count == 0) || (!notEqual && discriminators.Count == inheritanceMapping.Count);
				if (all)
					return null;

				var allCond = new SqlSearchCondition();
				allCond.Predicates.Add(SqlPredicate.MakeBool(all));
				return allCond;
			}

			var cond = new SqlSearchCondition();

			var m                 = inheritanceMapping[0];
			var values            = new SqlValue[discriminators.Count];
			var dbType            = m.Discriminator.GetDbDataType(true);
			var discriminatorExpr = getSql(getSqlContext, m.DiscriminatorName);
			var idx               = 0;

			foreach (var value in discriminators)
			{
				values[idx] = MappingSchema.GetSqlValue(m.Discriminator.MemberType, value, dbType);
				idx++;
			}

			if (values.Where(v => v.Value != null).Skip(1).Any())
			{
				// for multiple values generate IN predicate
				cond.Predicates.Add(
					new SqlPredicate.InList(
						discriminatorExpr,
						DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeClr ? false : null,
						notEqual,
						values));
			}
			else
			{
				// otherwise plain equals
				foreach (var value in values)
				{
					cond.Predicates.Add(
						CorrectNullability(
							new SqlPredicate.ExprExpr(
								discriminatorExpr,
								notEqual ? SqlPredicate.Operator.NotEqual : SqlPredicate.Operator.Equal,
								value,
								unknownAsValue: true)
						)
					);
				}
			}

			return cond;

			static ISqlPredicate CorrectNullability(SqlPredicate.ExprExpr exprExpr)
			{
				if (exprExpr.Expr2 is SqlValue { Value: null })
					exprExpr.Expr1 = SqlNullabilityExpression.ApplyNullability(exprExpr.Expr1, true);
				else if (exprExpr.Expr1 is SqlValue { Value: null })
					exprExpr.Expr2 = SqlNullabilityExpression.ApplyNullability(exprExpr.Expr2, true);

				return exprExpr;
			}
		}

		Expression MakeIsPredicateExpression(IBuildContext context, TypeBinaryExpression expression)
		{
			var typeOperand = expression.TypeOperand;
			var table       = new TableBuilder.TableContext(context.TranslationModifier, this, context.MappingSchema, new BuildInfo((IBuildContext?)null, ExpressionInstances.UntypedNull, new SelectQuery()), typeOperand);

			if (typeOperand == table.ObjectType)
			{
				var all = true;
				foreach (var m in table.InheritanceMapping)
				{
					if (m.Type == typeOperand)
					{
						all = false;
						break;
					}
				}

				if (all)
					return Expression.Constant(true);
			}

			var mapping = new List<(InheritanceMapping m, int i)>(table.InheritanceMapping.Count);

			for (var i = 0; i < table.InheritanceMapping.Count; i++)
			{
				var m = table.InheritanceMapping[i];
				if (typeOperand.IsAssignableFrom(m.Type) && !m.IsDefault)
					mapping.Add((m, i));
			}

			var isEqual = true;

			if (mapping.Count == 0)
			{
				for (var i = 0; i < table.InheritanceMapping.Count; i++)
				{
					var m = table.InheritanceMapping[i];
					if (!m.IsDefault)
						mapping.Add((m, i));
				}

				isEqual = false;
			}

			Expression? expr = null;

			foreach (var m in mapping)
			{
				var field = table.SqlTable.FindFieldByMemberName(table.InheritanceMapping[m.i].DiscriminatorName) ?? throw new LinqToDBException($"Field {table.InheritanceMapping[m.i].DiscriminatorName} not found in table {table.NamedTable}");
				var ttype = field.ColumnDescriptor.MemberAccessor.TypeAccessor.Type;
				var obj   = expression.Expression;

				if (obj.Type != ttype)
					obj = Expression.Convert(expression.Expression, ttype);

				var left = field.ColumnDescriptor.GetMemberAccessExpression(obj);
				var code = m.m.Code;

				if (code == null)
					code = left.Type.GetDefaultValue();
				else if (left.Type != code.GetType())
					code = Converter.ChangeType(code, left.Type, MappingSchema);

				Expression right = Expression.Constant(code, left.Type);

				var e = isEqual ? Expression.Equal(left, right) : Expression.NotEqual(left, right);

				if (!isEqual)
					expr = expr != null ? Expression.AndAlso(expr, e) : e;
				else
					expr = expr != null ? Expression.OrElse(expr, e) : e;
			}

			return expr!;
		}

		#endregion

		#endregion

		#region Search Condition Builder

		public void BuildSearchCondition(IBuildContext? context, Expression expression, SqlSearchCondition searchCondition)
		{
			_buildVisitor.BuildSearchCondition(context, expression, searchCondition);
		}

		#endregion

		#region Helpers

		bool IsNullConstant(Expression expr)
		{
			// TODO: is it correct to return true for DefaultValueExpression for non-reference type or when default value
			// set to non-null value?
			return expr.UnwrapConvert().IsNullValue;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		Expression RemoveNullPropagationTransformation(Expression expression, bool forSearch)
		{
			return expression.Transform((builder: this, forSearch), static (ctx, e) => ctx.builder.RemoveNullPropagation(e, forSearch: ctx.forSearch));
		}

		public Expression RemoveNullPropagation(Expression expr)
		{
			return _buildVisitor.RemoveNullPropagation(expr, toSql: false);
		}

		public Expression RemoveNullPropagation(Expression expr, bool forSearch)
		{
			bool IsAcceptableType(Type type)
			{
				if (!forSearch)
					return type.IsNullableOrReferenceType;

				return MappingSchema.IsCollectionType(type)
					|| !MappingSchema.IsScalarType(type);
			}

			// Do not modify parameters
			//
			if (CanBeEvaluatedOnClient(expr))
				return expr;

			switch (expr.NodeType)
			{
				case ExpressionType.Conditional:
					var conditional = (ConditionalExpression)expr;
					if (conditional.Test.NodeType == ExpressionType.NotEqual)
					{
						var binary    = (BinaryExpression)conditional.Test;
						var nullRight = IsNullConstant(binary.Right);
						var nullLeft  = IsNullConstant(binary.Left);
						if (nullRight || nullLeft)
						{
							if (nullRight && nullLeft)
							{
								return RemoveNullPropagationTransformation(conditional.IfFalse, forSearch);
							}
							else if (
								IsNullConstant(conditional.IfFalse)
								&& (
									(nullRight && IsAcceptableType(binary.Left.Type)) 
									|| (nullLeft && IsAcceptableType(binary.Right.Type))
								)
							)
							{
								return RemoveNullPropagationTransformation(conditional.IfTrue, forSearch);
							}
						}
					}
					else if (conditional.Test.NodeType == ExpressionType.Equal)
					{
						var binary    = (BinaryExpression)conditional.Test;
						var nullRight = IsNullConstant(binary.Right);
						var nullLeft  = IsNullConstant(binary.Left);
						if (nullRight || nullLeft)
						{
							if (nullRight && nullLeft)
							{
								return RemoveNullPropagationTransformation(conditional.IfTrue, forSearch);
							}
							else if (IsNullConstant(conditional.IfTrue)
									 && (((nullRight && IsAcceptableType(binary.Left.Type)) ||
										  (nullLeft && IsAcceptableType(binary.Right.Type)))))
							{
								return RemoveNullPropagationTransformation(conditional.IfFalse, forSearch);
							}
						}
					}

					break;
			}

			return expr;
		}

		public bool ProcessProjection(MappingSchema mappingSchema, Dictionary<MemberInfo,Expression> members, Expression expression)
		{
			void CollectParameters(Type forType, MethodBase method, ReadOnlyCollection<Expression> arguments)
			{
				var pms = method.GetParameters();

				var typeMembers = TypeAccessor.GetAccessor(forType).Members;

				for (var i = 0; i < pms.Length; i++)
				{
					var param = pms[i];
					MemberAccessor? foundMember = null;
					foreach (var tm in typeMembers)
					{
						if (string.Equals(tm.Name, param.Name, StringComparison.Ordinal))
						{
							foundMember = tm;
							break;
						}
					}

					if (foundMember == null)
					{
						foreach (var tm in typeMembers)
						{
							if (tm.Name.Equals(param.Name, StringComparison.OrdinalIgnoreCase))
							{
								foundMember = tm;
								break;
							}
						}
					}

					if (foundMember == null)
						continue;

					if (members.ContainsKey(foundMember.MemberInfo))
						continue;

					var converted = arguments[i];

					members.Add(foundMember.MemberInfo, converted);
				}
			}

			expression = RemoveNullPropagationTransformation(expression, false);

			switch (expression.NodeType)
			{
				case ExpressionType.Extension:
				{
					if (expression is SqlGenericConstructorExpression generic)
					{
						foreach (var argument in generic.Assignments)
						{
							members.Add(argument.MemberInfo, argument.Expression);
						}
					}

					return true;
				}

				case ExpressionType.Conditional:
				{
					var dicTrue = new Dictionary<MemberInfo, Expression>();
					var dicFalse = new Dictionary<MemberInfo, Expression>();

					var cond = (ConditionalExpression)expression;

					ProcessProjection(mappingSchema, dicTrue, cond.IfFalse);
					ProcessProjection(mappingSchema, dicFalse, cond.IfTrue);

					foreach (var kv in dicTrue)
					{
						if (!members.ContainsKey(kv.Key))
						{
							dicFalse.TryGetValue(kv.Key, out var falseExpr);

							var expr = Expression.Condition(cond.Test, kv.Value, falseExpr ?? new DefaultValueExpression(mappingSchema, kv.Key.GetMemberType(), isNull : true));
							members.Add(kv.Key, expr);
						}
					}

					foreach (var kv in dicFalse)
					{
						if (!members.ContainsKey(kv.Key))
						{
							dicTrue.TryGetValue(kv.Key, out var trueExpr);
							var expr = Expression.Condition(cond.Test, trueExpr ?? new DefaultValueExpression(mappingSchema, kv.Key.GetMemberType(), isNull : true), kv.Value);
							members.Add(kv.Key, expr);
						}
					}

					return true;
				}

				// new { ... }
				//
				case ExpressionType.New        :
					{
						var expr = (NewExpression)expression;

						if (expr.Members != null)
						{
							for (var i = 0; i < expr.Members.Count; i++)
							{
								var member = expr.Members[i];

								var converted = expr.Arguments[i];
								members.Add(member, converted);

								if (member is MethodInfo info)
									members.Add(info.GetPropertyInfo(), converted);
							}
						}

						var isScalar = MappingSchema.IsScalarType(expr.Type);
						if (!isScalar)
							CollectParameters(expr.Type, expr.Constructor!, expr.Arguments);

						return members.Count > 0 || !isScalar;
					}

				// new MyObject { ... }
				//
				case ExpressionType.MemberInit :
					{
						var expr        = (MemberInitExpression)expression;
						var typeMembers = TypeAccessor.GetAccessor(expr.Type).Members;

						var dic  = typeMembers
							.Select(static (m,i) => new { m, i })
							.ToDictionary(static _ => _.m.MemberInfo.Name, static _ => _.i, StringComparer.Ordinal);

						var assignments = new List<(MemberAssignment ma, int order)>();
						foreach (var ma in expr.Bindings.Cast<MemberAssignment>())
							assignments.Add((ma, dic.TryGetValue(ma.Member.Name, out var idx) ? idx : 1000000));

						foreach (var (binding, _) in assignments.OrderBy(static a => a.order))
						{
							var converted = binding.Expression;
							members.Add(binding.Member, converted);

							if (binding.Member is MethodInfo info)
								members.Add(info.GetPropertyInfo(), converted);
						}

						return true;
					}

				case ExpressionType.Call:
					{
						var mc = (MethodCallExpression)expression;

						// process fabric methods

						if (!MappingSchema.IsScalarType(mc.Type))
							CollectParameters(mc.Type, mc.Method, mc.Arguments);

						return members.Count > 0;
					}

				case ExpressionType.NewArrayInit:
				case ExpressionType.ListInit:
					{
						return true;
					}
				// .Select(p => everything else)
				//
				default                        :
					return false;
			}
		}

		#endregion

		#region CTE

		public void RegisterCteContext(CteContext cteContext, Expression cteExpression)
		{
			_buildVisitor.RegisterCteContext(cteContext, cteExpression);
		}

		public CteContext? FindRegisteredCteContext(Expression cteExpression)
		{
			return _buildVisitor.FindRegisteredCteContext(cteExpression);
		}

		#endregion

		#region Query Filter

		TranslationModifier?        _globalModifier;
		Stack<TranslationModifier>? _translationModifiers;
		Stack<Expression>?          _disableFiltersForExpression;

		public void PushTranslationModifier(TranslationModifier modifier, bool isTemporary)
		{
			_translationModifiers ??= new Stack<TranslationModifier>();

			if (!isTemporary && _translationModifiers.Count == 0)
				_globalModifier = modifier;

			_translationModifiers.Push(modifier);
		}

		public void PopTranslationModifier()
		{
			if (_translationModifiers == null)
				throw new InvalidOperationException();
			_ = _translationModifiers.Pop();
		}

		public TranslationModifier GetTranslationModifier()
		{
			if (_translationModifiers is { Count: > 0 })
				return _translationModifiers.Peek();
			return _globalModifier ?? TranslationModifier.Default;
		}

		public void PushDisabledQueryFilters(Type[] disabledFilters)
		{
			PushTranslationModifier(GetTranslationModifier().WithIgnoreQueryFilterScope(new FilterIgnoreScope(null, disabledFilters)), true);
		}

		public void PushDisabledQueryFilters(string[] filterKeys, Type[] entityTypes)
		{
			PushTranslationModifier(GetTranslationModifier().WithIgnoreQueryFilterScope(new FilterIgnoreScope(filterKeys, entityTypes)), true);
		}

		public bool IsFilterDisabled(Type entityType)
		{
			return GetTranslationModifier().IsFilterDisabled(entityType);
		}

		public bool IsFilterDisabled(Type entityType, string filterKey)
		{
			return GetTranslationModifier().IsFilterDisabled(entityType, filterKey);
		}

		public void PopDisabledFilter()
		{
			if (_translationModifiers == null)
				throw new InvalidOperationException();

			_ = _translationModifiers.Pop();
		}

		public void PushDisableFiltersForExpression(Expression expression)
		{
			_disableFiltersForExpression ??= new Stack<Expression>();
			_disableFiltersForExpression.Push(expression);
		}

		public void PopDisableFiltersForExpression()
		{
			if (_disableFiltersForExpression == null)
				throw new InvalidOperationException();
			_ = _disableFiltersForExpression.Pop();
		}

		public bool IsFilterDisabledForExpression(Expression expression)
		{
			if (_disableFiltersForExpression == null)
				return false;
			return _disableFiltersForExpression.Contains(expression);
		}

		#endregion

		#region Grouping Guard

		public bool IsGroupingGuardDisabled { get; set; }

		#endregion

		#region Projection

		public Expression Project(IBuildContext context, Expression? path, List<Expression>? nextPath, int nextIndex, ProjectFlags flags, Expression body, bool strict)
		{
			MemberInfo? member = null;
			Expression? next   = null;

			if (path is MemberExpression memberExpression)
			{
				nextPath ??= new();
				nextPath.Add(memberExpression);

				if (memberExpression.Expression is MemberExpression me)
				{
					// going deeper
					return Project(context, me, nextPath, nextPath.Count - 1, flags, body, strict);
				}

				if (memberExpression.Expression!.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
				{
					var operand = ((UnaryExpression)memberExpression.Expression).Operand;

					// Going deeper preserves a member chain wrapped in Convert (e.g. ((T)foo.bar).baz).
					// Otherwise the Convert wraps the sequence root (ContextRefExpression and friends),
					// so the cast is just a type change — make the path projection so member resolution
					// runs against the body and resolves interface members on the concrete type.
					if (operand is MemberExpression)
						return Project(context, operand, nextPath, nextPath.Count - 1, flags, body, strict);

					return Project(context, null, nextPath, nextPath.Count - 1, flags, body, strict);
				}

				// make path projection
				return Project(context, null, nextPath, nextPath.Count - 1, flags, body, strict);
			}

			if (path is SqlGenericParamAccessExpression accessExpression)
			{
				nextPath ??= new();
				nextPath.Add(accessExpression);

				if (accessExpression.Constructor is SqlGenericParamAccessExpression ae)
				{
					// going deeper
					return Project(context, ae, nextPath, nextPath.Count - 1, flags, body, strict);
				}

				// make path projection
				return Project(context, null, nextPath, nextPath.Count - 1, flags, body, strict);
			}

			if (path == null)
			{
				if (nextPath == null || nextIndex < 0)
				{
					if (body == null)
						throw new InvalidOperationException();

					return body;
				}

				next = nextPath[nextIndex];

				switch (next)
				{
					case MemberExpression me:
						member = me.Member;
						break;

					case SqlGenericParamAccessExpression paramAccess:
					{
						if (body.NodeType == ExpressionType.New)
						{
							var newExpr = (NewExpression)body;
							if (newExpr.Constructor == paramAccess.ParameterInfo.Member && paramAccess.ParamIndex < newExpr.Arguments.Count)
							{
								return Project(context, null, nextPath, nextIndex - 1, flags,
									newExpr.Arguments[paramAccess.ParamIndex], strict);
							}
						}
						else if (body.NodeType == ExpressionType.Call)
						{
							var methodCall = (MethodCallExpression)body;
							if (methodCall.Method == paramAccess.ParameterInfo.Member && paramAccess.ParamIndex < methodCall.Arguments.Count)
							{
								return Project(context, null, nextPath, nextIndex - 1, flags,
									methodCall.Arguments[paramAccess.ParamIndex], strict);
							}
						}

						break;

						// nothing to do right now
					}

					default:
						throw new NotSupportedException($"Invalid Projection `{next.GetType().FullName}`");
				}
			}

			if (flags.HasFlag(ProjectFlags.SQL))
			{
				body = RemoveNullPropagation(body, forSearch: flags.HasFlag(ProjectFlags.Keys));
			}

			if (body is SqlDefaultIfEmptyExpression defaultIfEmpty && next != null)
			{
				var inner = Project(context, path, nextPath, nextIndex, flags, defaultIfEmpty.InnerExpression, strict);
				if (inner is SqlErrorExpression)
					return inner;

				var testCondition = defaultIfEmpty.NotNullExpressions.Select(SequenceHelper.MakeNotNullCondition).Aggregate(Expression.AndAlso);

				var result = Expression.Condition(testCondition, inner, new DefaultValueExpression(MappingSchema, next.Type));
				return result;
			}

			switch (body.NodeType)
			{
				case ExpressionType.Extension:
				{
					if (body is SqlPlaceholderExpression placeholder)
					{
						// Placeholder is a terminal SQL expression. If there are remaining path members
						// (e.g., navigating .Length on a column), it cannot be resolved through projection.
						// Return error so caller falls back to member translation pipeline.
						if (next != null && member != null)
						{
							if (strict)
								return CreateSqlError(nextPath![0]);
							return new DefaultValueExpression(null, nextPath![0].Type, true);
						}

						return placeholder;
					}

					if (body is MarkerExpression marker)
					{
						return Project(context, path, nextPath, nextIndex, flags, marker.InnerExpression, strict);
					}

					if (member != null)
					{
						if (body is ContextRefExpression contextRef)
						{
							var objExpression   = body;
							var memberCorrected = contextRef.Type.GetMemberEx(member);
							if (memberCorrected  is null)
							{
								// inheritance handling
								if (member.DeclaringType != null &&
									contextRef.Type.IsSameOrParentOf(member.DeclaringType))
								{
									memberCorrected = member;
									objExpression   = Expression.Convert(objExpression, member.DeclaringType);
								}
								else if (member.DeclaringType is { IsInterface: false } && member.DeclaringType.IsSameOrParentOf(contextRef.Type))
								{
									// a private member of a base class, such as its explicit interface implementation
									memberCorrected = member;
								}
								else
								{
									return next!;
								}
							}

							var ma      = Expression.MakeMemberAccess(objExpression, memberCorrected);
							var newPath = nextPath![0].Replace(next!, ma);

							return newPath;
						}

						if (body.IsNullValue)
						{
							return new DefaultValueExpression(MappingSchema, member.GetMemberType(), true);
						}

						if (body is SqlAdjustTypeExpression adjustType)
						{
							return Project(context, path, nextPath, nextIndex, flags, adjustType.Expression, strict);
						}

						if (body is SqlGenericConstructorExpression genericConstructor)
						{
							// A dynamic column read through a type the constructed type implements is its column, as in the
							// MemberInit branch.
							if (member is DynamicColumnInfo { DeclaringType: { } readThrough } dynamicColumn && readThrough != genericConstructor.Type && readThrough.IsSameOrParentOf(genericConstructor.Type))
								member = new DynamicColumnInfo(genericConstructor.Type, dynamicColumn.PropertyType, dynamicColumn.Name);

							Expression? bodyExpresion = null;
							for (int i = 0; i < genericConstructor.Assignments.Count; i++)
							{
								var assignment = genericConstructor.Assignments[i];
								if (IsEqualMembers(assignment.MemberInfo, member))
								{
									bodyExpresion = assignment.Expression;
									break;
								}
							}

							if (bodyExpresion == null)
							{
								for (int i = 0; i < genericConstructor.Parameters.Count; i++)
								{
									var parameter = genericConstructor.Parameters[i];
									if (parameter.MemberInfo != null && IsEqualMembers(parameter.MemberInfo, member))
									{
										bodyExpresion = parameter.Expression;
										break;
									}
								}
							}

							if (bodyExpresion == null)
							{
								// search in base class
								for (int i = 0; i < genericConstructor.Assignments.Count; i++)
								{
									var assignment = genericConstructor.Assignments[i];
									if (assignment.MemberInfo.ReflectedType != member.ReflectedType && string.Equals(assignment.MemberInfo.Name, member.Name, StringComparison.Ordinal))
									{
										var mi = assignment.MemberInfo.ReflectedType!.GetMemberEx(member);
										if (mi != null && IsEqualMembers(assignment.MemberInfo, mi))
										{
											if (member is PropertyInfo { ReflectedType.IsInterface: true } propInfo
												&& assignment.MemberInfo is PropertyInfo { ReflectedType.IsClass: true } classPropInfo)
											{
												// Validating that interface property is pointing to the correct class property

												var interfaceMap               = assignment.MemberInfo.ReflectedType.GetInterfaceMapEx(member.ReflectedType);
												var interfacePropertyGetMethod = propInfo.GetGetMethod();
												var classPropertyGetMethod     = classPropInfo.GetGetMethod();

												var methodIndex             = Array.IndexOf(interfaceMap.InterfaceMethods, interfacePropertyGetMethod);
												var classImplementingMethod = interfaceMap.TargetMethods[methodIndex];

												var isBackingProperty = classPropertyGetMethod == classImplementingMethod;

												if (!isBackingProperty)
													continue;
											}

											bodyExpresion = assignment.Expression;
											break;
										}
									}
								}
							}

							if (bodyExpresion is not null)
							{
								return Project(context, path, nextPath, nextIndex - 1, flags, bodyExpresion, strict);
							}

							if (strict)
								return CreateSqlError(nextPath![0]);

							return new DefaultValueExpression(null, nextPath![0].Type, true);
						}
					}

					if (next is SqlGenericParamAccessExpression paramAccessExpression)
					{

						/*
						var projected = Project(context, path, nextPath, nextIndex - 1, flags,
							paramAccessExpression);

						return projected;
						*/

						if (body is SqlGenericConstructorExpression constructorExpression)
						{
							var projected = Project(context, path, nextPath, nextIndex - 1, flags,
								constructorExpression.Parameters[paramAccessExpression.ParamIndex].Expression, strict);
							return projected;
						}

						//throw new InvalidOperationException();
					}

					// Body is a terminal expression (e.g. SqlPathExpression) that cannot be navigated further.
					// If there are remaining path members (e.g., .Length on a column), return error
					// so caller falls back to member translation pipeline.
					if (next != null && member != null && body is SqlPathExpression)
					{
						if (strict)
							return CreateSqlError(nextPath![0]);
						return new DefaultValueExpression(null, nextPath![0].Type, true);
					}

					return body;
				}

				case ExpressionType.MemberAccess:
				{
					if (member != null && nextPath != null)
					{
						if (nextPath[nextIndex] is MemberExpression nextMember
							&& (body.Type.IsSameOrParentOf(nextMember.Expression!.Type) || nextMember.Expression!.Type.IsSameOrParentOf(body.Type)))
						{
							var newMember = body.Type.GetMemberEx(nextMember.Member);
							if (newMember != null)
							{
								var newMemberAccess = Expression.MakeMemberAccess(body, newMember);
								return Project(context, path, nextPath, nextIndex - 1, flags, newMemberAccess, strict);
							}
						}
					}

					break;
				}

				case ExpressionType.New:
				{
					var ne = (NewExpression)body;

					if (DataContext is IInterceptable<IEntityBindingInterceptor> { Interceptor: { } interceptor }
						&& ParseGenericConstructor(ne, flags, null) is SqlGenericConstructorExpression ctor)
					{
						ctor = interceptor.ConvertConstructorExpression(ctor);
						var projected = Project(context, path, nextPath, nextIndex, flags, ctor, strict);

						// set alias
						if (ne.Members != null && member != null && projected is ContextRefExpression contextRef)
						{
							contextRef.BuildContext.SetAlias(member.Name);
						}

						return projected;
					}

					if (ne.Members != null)
					{
						if (member == null)
						{
							break;
						}

						for (var i = 0; i < ne.Members.Count; i++)
						{
							var memberLocal = ne.Members[i];

							if (IsEqualMembers(memberLocal, member))
							{
								var projected = Project(context, path, nextPath, nextIndex - 1, flags, ne.Arguments[i], strict);

								// set alias
								if (projected is ContextRefExpression contextRef)
								{
									contextRef.BuildContext.SetAlias(member.Name);
								}

								return projected;
							}
						}
					}
					else
					{
						var parameters = ne.Constructor!.GetParameters();

						for (var i = 0; i < parameters.Length; i++)
						{
							var parameter     = parameters[i];
							var memberByParam = SqlGenericConstructorExpression.FindMember(ne.Constructor.DeclaringType!, parameter);

							if (memberByParam != null && member != null && IsEqualMembers(memberByParam, member))
							{
								return Project(context, path, nextPath, nextIndex - 1, flags, ne.Arguments[i], strict);
							}
						}
					}

					if (member == null)
						return ne;

					if (strict)
						return CreateSqlError(nextPath![0]);

					return new DefaultValueExpression(null, nextPath![0].Type, true);
				}

				case ExpressionType.MemberInit:
				{
					var mi = (MemberInitExpression)body;
					var ne = mi.NewExpression;

					if (member == null)
					{
						if (next is SqlGenericParamAccessExpression paramAccess)
						{
							if (paramAccess.ParamIndex >= ne.Arguments.Count)
								return CreateSqlError(nextPath![0]);

							return Project(context, path, nextPath, nextIndex - 1, flags, ne.Arguments[paramAccess.ParamIndex], strict);
						}

						// With no member and nothing left in the path, the whole object is what was asked for - the
						// New case above answers with its own body for the same question. Reached when a constructed
						// object is read through `as`, which projects through the conversion rather than round it.
						if (next == null)
							return mi;

						throw new NotImplementedException($"Projecting '{next}' is not supported yet.");
					}

					if (ne.Members != null)
					{

						for (var i = 0; i < ne.Members.Count; i++)
						{
							var memberLocal = ne.Members[i];

							if (IsEqualMembers(memberLocal, member))
							{
								return Project(context, path, nextPath, nextIndex - 1, flags, ne.Arguments[i], strict);
							}
						}
					}

					var memberInType = body.Type.GetMemberEx(member);
					if (memberInType == null)
					{
						// A dynamic column read through a type the store's owner implements - a member typed as an
						// interface - is the owner's column.
						if (member is DynamicColumnInfo { DeclaringType: { } readThrough } dynamicColumn && readThrough != body.Type && readThrough.IsSameOrParentOf(body.Type))
							memberInType = new DynamicColumnInfo(body.Type, dynamicColumn.PropertyType, dynamicColumn.Name);
						else if (member.DeclaringType?.IsSameOrParentOf(body.Type) == true)
							memberInType = member;
					}

					if (memberInType != null)
					{
						for (int index = 0; index < mi.Bindings.Count; index++)
						{
							var binding = mi.Bindings[index];
							switch (binding.BindingType)
							{
								case MemberBindingType.Assignment:
								{
									var assignment = (MemberAssignment)binding;
									if (IsEqualMembers(assignment.Member, memberInType))
									{
										return Project(context, path, nextPath, nextIndex - 1, flags,
											assignment.Expression, strict);
									}

									break;
								}

								case MemberBindingType.MemberBinding:
								{
									var memberMemberBinding = (MemberMemberBinding)binding;
									if (IsEqualMembers(memberMemberBinding.Member, memberInType))
									{
										return Project(context, path, nextPath, nextIndex - 1, flags,
											new SqlGenericConstructorExpression(
												memberMemberBinding.Member.GetMemberType(),
												memberMemberBinding.Bindings), strict);
									}

									break;
								}

								case MemberBindingType.ListBinding:
									throw new NotSupportedException($"Unsupported MemberBindingType `{binding.BindingType}`");

								default:
									throw new InvalidOperationException($"Unsupported MemberBindingType `{binding.BindingType}`");
							}
						}

						if (ne.Constructor != null && ne.Arguments.Count > 0)
						{
							var parameters = ne.Constructor.GetParameters();
							for (int i = 0; i < ne.Arguments.Count; i++)
							{
								var parameter     = parameters[i];
								var memberByParam = SqlGenericConstructorExpression.FindMember(ne.Constructor.DeclaringType!, parameter);

								if (memberByParam != null && IsEqualMembers(memberByParam, member))
								{
									return Project(context, path, nextPath, nextIndex - 1, flags, ne.Arguments[i], strict);
								}

							}
						}
					}

					if (strict)
						return CreateSqlError(nextPath![0]);

					return new DefaultValueExpression(null, nextPath![0].Type, true);

				}
				case ExpressionType.Conditional:
				{
					var cond      = (ConditionalExpression)body;
					var trueExpr  = Project(context, null, nextPath, nextIndex, flags, cond.IfTrue, strict);
					var falseExpr = Project(context, null, nextPath, nextIndex, flags, cond.IfFalse, strict);

					var trueHasError = trueExpr is SqlErrorExpression;
					var falseHasError = falseExpr is SqlErrorExpression;

					if (strict && (trueHasError || falseHasError))
					{
						if (trueHasError == falseHasError)
						{
							return trueExpr;
						}

						trueExpr  = Project(context, null, nextPath, nextIndex, flags, cond.IfTrue, false);
						falseExpr = Project(context, null, nextPath, nextIndex, flags, cond.IfFalse, false);
					}

					if (trueExpr is SqlErrorExpression || falseExpr is SqlErrorExpression)
					{
						break;
					}

					if (trueExpr.Type != falseExpr.Type)
					{
						if (trueExpr.IsNullValue)
							trueExpr = new DefaultValueExpression(MappingSchema, falseExpr.Type, true);
						else if (falseExpr.IsNullValue)
							falseExpr = new DefaultValueExpression(MappingSchema, trueExpr.Type, true);
					}

					var newExpr = (Expression)Expression.Condition(cond.Test, trueExpr, falseExpr);

					return newExpr;
				}

				case ExpressionType.Coalesce:
				{
					var coalesce = (BinaryExpression)body;
					var expr1    = Project(context, null, nextPath, nextIndex, flags, coalesce.Left, strict);
					var expr2    = Project(context, null, nextPath, nextIndex, flags, coalesce.Right, strict);

					if (expr1 is SqlErrorExpression || expr2 is SqlErrorExpression)
					{
						break;
					}

					if (expr1.IsNullValue)
					{
						return expr2;
					}

					if (expr2.IsNullValue)
					{
						return expr1;
					}

					if (expr1.Type != expr2.Type)
					{
						expr2 = Expression.Convert(expr2, expr1.Type);
					}

					var newExpr = Expression.Condition(Expression.NotEqual(coalesce.Left, Expression.Constant(null, coalesce.Left.Type)), expr1, expr2);

					return newExpr;
				}

				case ExpressionType.Constant:
				{
					var cnt = (ConstantExpression)body;
					if (cnt.Value == null)
					{
						var expr = (path ?? next)!;

						return new DefaultValueExpression(MappingSchema, expr.Type, true);
					}

					break;

				}

				case ExpressionType.Default:
				{
					var expr = (path ?? next)!;

					return new DefaultValueExpression(MappingSchema, expr.Type, false);
				}

				case ExpressionType.Call:
				{
					var mc = (MethodCallExpression)body;

					if (mc.Method.IsStatic)
					{
						if (mc.Method.Name is nameof(Sql.Alias) && mc.Method.DeclaringType == typeof(Sql))
						{
							return Project(context, path, nextPath, nextIndex, flags, mc.Arguments[0], strict);
						}

						var parameters = mc.Method.GetParameters();

						for (var i = 0; i < parameters.Length; i++)
						{
							var parameter     = parameters[i];
							var memberByParam = SqlGenericConstructorExpression.FindMember(mc.Method.ReturnType, parameter);

							if (memberByParam != null && member != null && IsEqualMembers(memberByParam, member))
							{
								return Project(context, path, nextPath, nextIndex - 1, flags, mc.Arguments[i], strict);
							}
						}
					}

					/*if (member != null)
					{
						var ma = Expression.MakeMemberAccess(mc, member);
						return Project(context, path, nextPath, nextIndex - 1, flags, ma, strict);
					}*/

					return new SqlErrorExpression(mc);
				}

				case ExpressionType.TypeAs:
				{
					var unary = (UnaryExpression)body;

					var truePath = Project(context, path, nextPath, nextIndex, flags, unary.Operand, strict);

					var isPredicate = MakeIsPredicateExpression(context, Expression.TypeIs(unary.Operand, unary.Type));

					if (isPredicate is ConstantExpression constExpr)
					{
						if (constExpr.Value is true)
						{
							// A set operation pairs its branches by the type the projection is read as, so a
							// projection handed back with its conversion stripped would key by the type it
							// constructs instead and pair with nothing. See issue #5683. Only when the whole
							// object is what was asked for - with a member still to resolve truePath is that
							// member's value, which the cast does not apply to.
							return next == null ? SequenceHelper.EnsureType(truePath, unary.Type) : truePath;
						}

						return new DefaultValueExpression(MappingSchema, truePath.Type, true);
					}

					var falsePath = Expression.Constant(null, truePath.Type);

					var conditional = Expression.Condition(isPredicate, truePath, falsePath);

					return conditional;
				}

				case ExpressionType.Convert:
				case ExpressionType.ConvertChecked:
				{
					var unaryExpression = (UnaryExpression)body;

					if (unaryExpression.Operand is ContextRefExpression contextRef)
					{
						contextRef = contextRef.WithType(unaryExpression.Type);
						return Project(context, path, nextPath, nextIndex, flags, contextRef, strict);
					}

					return Project(context, path, nextPath, nextIndex, flags, unaryExpression.Operand, strict);
				}
			}

			return CreateSqlError(next ?? path!);
		}

		static bool IsEqualMembers(MemberInfo member1, MemberInfo member2)
		{
			if (MemberInfoEqualityComparer.Default.Equals(member1, member2))
				return true;

			if (member1.GetMemberType() != member2.GetMemberType())
				return false;

			if (member1.DeclaringType == null || member2.DeclaringType == null)
				return false;

			if (!string.Equals(member1.Name, member2.Name, StringComparison.Ordinal))
				return false;

			return member1.EqualsTo(member2);
		}

		public Expression ParseGenericConstructor(Expression createExpression, ProjectFlags flags, ColumnDescriptor? columnDescriptor)
		{
			if (createExpression.Type.IsNullableType)
				return createExpression;

			if (MappingSchema.IsScalarType(createExpression.Type))
				return createExpression;

			if (typeof(FormattableString).IsSameOrParentOf(createExpression.Type))
				return createExpression;

			if (typeof(RawSqlString).IsSameOrParentOf(createExpression.Type))
				return createExpression;

			if (flags.IsSql() && IsForceParameter(createExpression, columnDescriptor))
				return createExpression;

			switch (createExpression.NodeType)
			{
				case ExpressionType.New:
				{
					return new SqlGenericConstructorExpression((NewExpression)createExpression);
				}

				case ExpressionType.MemberInit:
				{
					return new SqlGenericConstructorExpression((MemberInitExpression)createExpression);
				}

				case ExpressionType.Call:
				{
					// TODO: Do we still need Alias?
					var mc = (MethodCallExpression)createExpression;
					if (mc.IsSameGenericMethod(Methods.LinqToDB.SqlExt.Alias))
						return ParseGenericConstructor(mc.Arguments[0], flags, columnDescriptor);

					if (mc.IsQueryable)
						return mc;

					if (!mc.Method.IsStatic)
						break;

					if (mc.Method.IsSqlPropertyMethod || mc.IsSqlRow || mc.Method.DeclaringType == typeof(string))
						break;

					return new SqlGenericConstructorExpression(mc);
				}
			}

			return createExpression;
		}

		public SqlPlaceholderExpression MakeColumn(SelectQuery? parentQuery, SqlPlaceholderExpression sqlPlaceholder, bool asNew = false)
		{
			return _buildVisitor.MakeColumn(parentQuery, sqlPlaceholder, asNew);
		}

		#endregion
	}
}
