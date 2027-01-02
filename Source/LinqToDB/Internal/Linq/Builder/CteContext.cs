using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq.Builder
{
	internal sealed class CteContext : BuildContextBase
	{
		public Expression CteExpression { get; set; }

		public override Expression?   Expression    => CteExpression;
		public override MappingSchema MappingSchema => CteInnerQueryContext?.MappingSchema ?? Builder.MappingSchema;

		public IBuildContext?   CteInnerQueryContext { get; private set; }
		public SubQueryContext? SubQueryContext      { get; private set; }
		public CteClause        CteClause            { get; private set; }

		public CteContext(TranslationModifier translationModifier, ExpressionBuilder builder, IBuildContext? cteInnerQueryContext, CteClause cteClause, Expression cteExpression)
			: this(translationModifier, builder, cteClause.ObjectType, cteInnerQueryContext?.SelectQuery ?? new SelectQuery())
		{
			CteInnerQueryContext = cteInnerQueryContext;
			CteClause            = cteClause;
			CteExpression        = cteExpression;
		}

		CteContext(TranslationModifier translationModifier, ExpressionBuilder builder, Type objectType, SelectQuery selectQuery)
			: base(translationModifier, builder, objectType, selectQuery)
		{
			CteClause     = default!;
			CteExpression = default!;

			_creationOrderByScope = builder.CurrentOrderByScope;
		}

		readonly IDisposable? _creationOrderByScope;

		readonly Dictionary<Expression, SqlPlaceholderExpression>                               _knownMap     = new(ExpressionEqualityComparer.Instance);
		readonly Dictionary<Expression, (SqlCteField field, SqlPlaceholderExpression placeholder)> _fieldsMap    = new(ExpressionEqualityComparer.Instance);
		readonly Dictionary<Expression, SqlPlaceholderExpression>                               _recursiveMap = new(ExpressionEqualityComparer.Instance);
		readonly Dictionary<Expression, SqlPlaceholderExpression>                               _traverseMap  = new(ExpressionEqualityComparer.Instance);
		readonly List<(SqlPlaceholderExpression column, SqlPlaceholderExpression field)>        _columnFields = new();

		readonly Dictionary<MemberExpression, SqlPlaceholderExpression> _virtualFieldToCteFieldPlaceholder = new(ExpressionEqualityComparer.Instance);
		readonly Dictionary<SqlPlaceholderExpression, MemberExpression> _placeholderToVirtualField         = new(ExpressionEqualityComparer.Instance);

		bool _isRecursiveCall;

		public void InitQuery()
		{
			if (CteInnerQueryContext != null)
				return;

			if (_isRecursiveCall)
				return;

			// The body is built on first use, so the ordering current here is never one its builders may touch. Its own ordering
			// leads the sequence when the CTE is in that sequence's chain (read under the scope that created it); on a joined side
			// it is dropped, unless no other ordering exists.
			using var orderByScope = Builder.IsolateOrderBy(
				publishOnDispose: Builder.CurrentOrderBy is not { Count: > 0 } || Builder.IsWithinOrderByScope(_creationOrderByScope));

			var thisRef = new ContextRefExpression(ElementType, this);

			Builder.PushRecursive(thisRef);

			var cteBuildInfo = new BuildInfo((IBuildContext?)null, Expression!, new SelectQuery());

			_isRecursiveCall = true;

			// A CTE body is its own scope: tables built here must not join an enclosing
			// TablesInScopeHint, which would otherwise reach them whenever the body happens to be
			// built before that scope closes.
			//
			var prevTablesInScope = Builder.TablesInScope;

			Builder.TablesInScope = null;

			var cteInnerQueryContext = Builder.BuildSequence(cteBuildInfo);

			Builder.TablesInScope = prevTablesInScope;

			CteInnerQueryContext = cteInnerQueryContext;
			CteClause.Body       = cteInnerQueryContext.SelectQuery;
			SelectQuery          = cteInnerQueryContext.SelectQuery;
			SubQueryContext      = new SubQueryContext(cteInnerQueryContext);

			_isRecursiveCall = false;

			// Resolve any OrderBy items captured by OrderByBuilder during the inner build through
			// the freshly-built CteInnerQueryContext, so their ContextRefs become stable
			// SqlPlaceholder-based expressions. Without this, the bodies still carry transient
			// inner-context references that fail to resolve when consumed later (e.g. by CteUnion's
			// RegisterVirtualField on a ROW_NUMBER OVER clause).
			Builder.ResolveOrderByItems(cteInnerQueryContext);

			if (_recursiveMap.Count > 0)
			{
				var innerQueryContext = new ContextRefExpression(cteInnerQueryContext.ElementType, cteInnerQueryContext);

				var cteExpr = SequenceHelper.CreateRef(this);
				var proxy   = new CteProxy(this, cteExpr, innerQueryContext);

				var all = Builder.BuildSqlExpression(cteInnerQueryContext, SequenceHelper.CreateRef(proxy));
			}

			Builder.PopRecursive(thisRef);
		}

		public override Expression MakeExpression(Expression path, ProjectFlags flags)
		{
			if (flags.IsRoot() || flags.IsAssociationRoot() || flags.IsExtractProjection() || flags.IsExpand())
				return path;

			if (_isRecursiveCall)
			{
				if (SequenceHelper.IsSameContext(path, this) && _recursiveMap.Count > 0)
				{
					if (_recursiveMap.TryGetValue(path, out var value))
						return value;
					return path;
				}

				if (_knownMap.TryGetValue(path, out var alreadyTranslated))
					return alreadyTranslated;

				if (!_recursiveMap.TryGetValue(path, out var newPlaceholder))
				{
					// For recursive CTE we cannot calculate nullability correctly, so based on path.Type
					// Column is null here - will be resolved after body is built
					var field = new SqlCteField(new DbDataType(path.Type), TableLikeHelpers.GenerateColumnAlias(path) ?? "field");

					newPlaceholder = ExpressionBuilder.CreatePlaceholder((SelectQuery?)null, field, path, trackingPath: path);
					_recursiveMap[path] = newPlaceholder;
				}

				return newPlaceholder;
			}

			InitQuery();

			if (SubQueryContext == null || CteInnerQueryContext == null)
				throw new InvalidOperationException();

			if (SequenceHelper.IsSpecialProperty(path, this))
			{
				if (_virtualFieldToCteFieldPlaceholder.TryGetValue((MemberExpression)path, out var placeholder))
					return placeholder;

				// the path RegisterField gives a field that was read without one
				if (_knownMap.TryGetValue(path, out placeholder))
					return placeholder;

				return path;
			}

			var subqueryPath  = SequenceHelper.CorrectExpression(path, this, CteInnerQueryContext);
			var correctedPath = subqueryPath;

			if (!ReferenceEquals(subqueryPath, path))
			{
				_isRecursiveCall = true;

				var proxy = new CteProxy(this, path, subqueryPath);

				var buildExpression = Builder.BuildSqlExpression(CteInnerQueryContext, SequenceHelper.CreateRef(proxy));

				_isRecursiveCall = false;

				return buildExpression;
			}

			return correctedPath;
		}

		public SqlPlaceholderExpression RegisterField(Expression? path, SqlPlaceholderExpression placeholder)
		{
			if (path != null)
			{
				if (_fieldsMap.TryGetValue(path, out var pair))
				{
					return pair.placeholder;
				}

				if (_knownMap.TryGetValue(path, out var knownPlaceholder))
				{
					return knownPlaceholder;
				}
			}

			if (FindColumnField(placeholder) is { } columnField)
				return columnField;

			var bodyPlaceholder = placeholder;

			if (SubQueryContext != null)
				placeholder = Builder.UpdateNesting(SubQueryContext, placeholder);

			var traversed = Builder.BuildTraverseExpression(placeholder.Path);

			if (_traverseMap.TryGetValue(traversed, out var foundPlaceholder))
			{
				return foundPlaceholder;
			}

			if (placeholder.Sql is not SqlColumn column)
				throw new InvalidOperationException("Invalid SQL.");

			SqlCteField? cteField = _fieldsMap
				.Where(pair => pair.Value.field.Column == column)
				.Select(pair => pair.Value.field)
				.FirstOrDefault();

			SqlCteField? recursiveField = null;

			if (cteField == null)
			{
				if (_recursiveMap.TryGetValue(path ?? placeholder.Path, out var recursivePlaceholder))
				{
					recursiveField = (SqlCteField)recursivePlaceholder.Sql;
				}
			}

			if (cteField == null)
			{
				var alias    = TableLikeHelpers.GenerateColumnAlias(path ?? placeholder.Path, placeholder.Sql) ?? "field";
				var dataType = QueryHelper.GetDbDataType(placeholder.Sql, MappingSchema);

				if (recursiveField != null)
				{
					cteField      = recursiveField;
					cteField.Type = dataType;
				}
				else
				{
					cteField = new SqlCteField(dataType, alias);
				}

				cteField.Column = column;

				Utils.MakeUniqueNames([cteField], CteClause.Fields.Where(f => f != null).Select(t => t.Name), f => f.Name, (f, n, a) =>
				{
					f.Name = n;
				}, f => (string.IsNullOrEmpty(f.Name) ? "field" : f.Name) + "_1");

				CteClause.Fields.Add(cteField);
			}

			var columnIndex = CteInnerQueryContext!.SelectQuery.Select.Columns.IndexOf(column);
			var fieldIndex  = CteClause.Fields.IndexOf(cteField);

			if (fieldIndex != columnIndex)
			{
				var newIndex = Math.Min(columnIndex, CteClause.Fields.Count);
				CteClause.Fields.RemoveAt(fieldIndex);
				CteClause.Fields.Insert(newIndex, cteField);
			}

			var newPlaceholderPath = path;

			if (newPlaceholderPath == null)
			{
				var refExpr = SequenceHelper.CreateRef(this);
				newPlaceholderPath = SequenceHelper.CreateSpecialProperty(refExpr, placeholder.Type, "$" + cteField.Name);
			}

			var newPlaceholder = ExpressionBuilder.CreatePlaceholder(SelectQuery, cteField, newPlaceholderPath, index: placeholder.Index);

			_fieldsMap[traversed]         = (cteField, newPlaceholder);
			_knownMap[newPlaceholderPath] = newPlaceholder;

			_traverseMap[traversed] = newPlaceholder;

			_columnFields.Add((ToSourceLevel(bodyPlaceholder), newPlaceholder));

			return newPlaceholder;
		}

		// A column can be read through a derived type, its base class, an override or an interface, and one member can stand for
		// different columns. Two reads are therefore one field of the CTE when they read the same SQL column at the same level of
		// the body, whatever members they name. Only plain columns qualify: two equal expressions can be two values, as random() is.
		SqlPlaceholderExpression? FindColumnField(SqlPlaceholderExpression placeholder)
		{
			placeholder = ToSourceLevel(placeholder);

			if (QueryHelper.GetUnderlyingExpression(placeholder.Sql) is SqlFieldBase)
			{
				foreach (var (column, field) in _columnFields)
				{
					if (column.SelectQuery == placeholder.SelectQuery && column.Sql.Equals(placeholder.Sql))
						return field;
				}
			}

			return null;
		}

		// A column of a sub-query is the value the sub-query selects, so one value can be read inside a sub-query and above it:
		// under a Where after LoadWith the collection reads its key inside, and the row reads the column above. Both are followed
		// down to the same level. A column of a query this one does not select from is an outer value and is left as it is.
		static SqlPlaceholderExpression ToSourceLevel(SqlPlaceholderExpression placeholder)
		{
			while (placeholder is { SelectQuery: { } query, Sql: SqlColumn { Parent: { HasSetOperators: false } subQuery } column }
				&& QueryHelper.EnumerateLevelSources(query).Any(t => t.Source == subQuery))
			{
				placeholder = placeholder
					.WithSql(column.Expression)
					.WithSelectQuery(subQuery);
			}

			return placeholder;
		}

		bool GetPlaceholderBaseExpression(SqlPlaceholderExpression placeholder, [NotNullWhen(true)] out Expression? baseExpression)
		{
			foreach (var map in _fieldsMap)
			{
				if (map.Value.placeholder.Equals(placeholder))
				{
					baseExpression = map.Key;

					if (baseExpression is SqlPathExpression)
					{
						var innerColumn = map.Value.field.Column;
						if (innerColumn != null)
						{
							baseExpression = new SqlPlaceholderExpression(CteInnerQueryContext?.SelectQuery, innerColumn.Expression, baseExpression, placeholder.Type);
						}
					}

					return true;
				}
			}

			baseExpression = null;
			return false;
		}

		/// <summary>
		/// Returns the value of a CTE field as the SQL of the CTE body column that computes it. An expression built over
		/// the field inside the CTE body (such as the ROW_NUMBER OVER clause that CteUnion adds) must reference that value.
		/// Rebuilding the field from its defining expression would inline the definition instead: a window function or an
		/// aggregate computed one level down would be computed again (nested inside the new window), and any other
		/// expression would be evaluated twice.
		/// </summary>
		bool GetPlaceholderColumnExpression(SqlPlaceholderExpression placeholder, [NotNullWhen(true)] out Expression? columnExpression)
		{
			foreach (var map in _fieldsMap)
			{
				if (ReferenceEquals(map.Value.field, placeholder.Sql))
				{
					if (map.Value.field.Column is { } innerColumn)
					{
						columnExpression = new SqlPlaceholderExpression(CteInnerQueryContext?.SelectQuery, innerColumn.Expression, map.Key, placeholder.Type);
						return true;
					}

					break;
				}
			}

			return GetPlaceholderBaseExpression(placeholder, out columnExpression);
		}

		public MemberExpression RegisterVirtualField(Expression expression)
		{
			InitQuery();

			if (SubQueryContext == null)
				throw new InvalidOperationException("Context is not initialized.");

			// A value that is already a field of this CTE is that field. Building its defining expression
			// again in the CTE body would add a second body column for the same value, with no field of its
			// own. Inside a DISTINCT, GROUP BY or set-operation body such a column also changes the rows.
			if (expression is SqlPlaceholderExpression fieldPlaceholder && IsFieldPlaceholder(fieldPlaceholder))
			{
				return GetOrCreateVirtualField(fieldPlaceholder, fieldPlaceholder.Type);
			}

			expression = expression.Transform(1, (ctx, e) =>
			{
				if (SequenceHelper.IsSpecialProperty(e, this))
				{
					if (!_virtualFieldToCteFieldPlaceholder.TryGetValue((MemberExpression)e, out var specialPlaceholder))
					{
						throw new InvalidOperationException("Virtual field placeholder not found.");
					}

					if (!GetPlaceholderColumnExpression(specialPlaceholder, out var baseExpression))
					{
						throw new InvalidOperationException("Field placeholder not found for virtual field.");
					}

					return baseExpression;
				}

				if (e is SqlPlaceholderExpression innerPlaceholder)
				{
					if (GetPlaceholderColumnExpression(innerPlaceholder, out var baseExpression))
					{
						return baseExpression;
					}
				}

				if (e is ContextRefExpression contextRefExpression && contextRefExpression.BuildContext == this)
				{
					return contextRefExpression.WithContext(CteInnerQueryContext!).WithType(contextRefExpression.Type);
				}

				return e;
			});

			var builtExpression = Builder.BuildSqlExpression(CteInnerQueryContext, expression);

			if (builtExpression is not SqlPlaceholderExpression placeholder)
				throw new InvalidOperationException("Expression is not a placeholder.");

			// The same for an expression that resolves to a field of this CTE, such as a member path through it.
			if (IsFieldPlaceholder(placeholder))
			{
				return GetOrCreateVirtualField(placeholder, placeholder.Type);
			}

			if (placeholder.Sql is SqlField or SqlCteField or SqlCteTableField)
			{
				if (GetPlaceholderBaseExpression(placeholder, out var baseExpr))
				{
					builtExpression = Builder.BuildSqlExpression(CteInnerQueryContext, baseExpr);
					if (builtExpression is SqlPlaceholderExpression builtPlaceholder)
					{
						placeholder = builtPlaceholder;
					}
					else
					{
						throw new InvalidOperationException("Built expression is not a placeholder.");
					}
				}
			}

			// Nesting adds a body column for a path it has not seen, also when a field already reads the same column.
			if (FindColumnField(placeholder) == null && Builder.UpdateNesting(SubQueryContext!, placeholder).SelectQuery != SubQueryContext.SelectQuery)
			{
				throw new InvalidOperationException("Placeholder belongs to different context.");
			}

			var resolvedFieldPlaceholder = RegisterField(null, placeholder);
			if (resolvedFieldPlaceholder == null)
				throw new InvalidOperationException();

			return GetOrCreateVirtualField(resolvedFieldPlaceholder.WithType(placeholder.Type), placeholder.Type);
		}

		// A field is identified by its SqlCteField, not by the placeholder: the same field can be read at another
		// CLR type (a projection that converts it), and its placeholder then differs in the type only. Each type
		// gets its own virtual field.
		bool IsFieldPlaceholder(SqlPlaceholderExpression placeholder)
		{
			if (placeholder.Sql is not SqlCteField)
				return false;

			foreach (var map in _fieldsMap.Values)
			{
				if (ReferenceEquals(map.placeholder.Sql, placeholder.Sql))
					return true;
			}

			return false;
		}

		MemberExpression GetOrCreateVirtualField(SqlPlaceholderExpression resolvedFieldPlaceholder, Type type)
		{
			if (_placeholderToVirtualField.TryGetValue(resolvedFieldPlaceholder, out var virtualField))
			{
				return virtualField;
			}

			var cteFieldName = ((SqlCteField)resolvedFieldPlaceholder.Sql).Name;

			var fieldName = $"$v[{_virtualFieldToCteFieldPlaceholder.Count.ToString(CultureInfo.InvariantCulture)}]-{cteFieldName}";

			virtualField = SequenceHelper.CreateSpecialProperty(SequenceHelper.CreateRef(this), type, fieldName);
			_placeholderToVirtualField[resolvedFieldPlaceholder] = virtualField;
			_virtualFieldToCteFieldPlaceholder[virtualField] = resolvedFieldPlaceholder;

			return virtualField;
		}

		sealed class CteProxy : BuildProxyBase<CteContext>
		{
			public CteProxy(CteContext ownerContext, Expression? currentPath, Expression innerExpression)
				: base(ownerContext, ownerContext.CteInnerQueryContext!, currentPath, innerExpression)
			{
				if (ownerContext.CteInnerQueryContext == null)
					throw new InvalidOperationException();
			}

			public override IBuildContext Clone(CloningContext context)
			{
				return new CteProxy(context.CloneContext(OwnerContext), context.CloneExpression(CurrentPath), context.CloneExpression(InnerExpression));
			}

			public override Expression HandleTranslated(Expression? path, SqlPlaceholderExpression placeholder)
			{
				var field = OwnerContext.RegisterField(path, placeholder);
				field = field.WithType(placeholder.Type);

				return field;
			}

			public override BuildProxyBase<CteContext> CreateProxy(CteContext ownerContext, IBuildContext buildContext, Expression? currentPath, Expression innerExpression)
			{
				return new CteProxy(ownerContext, currentPath, innerExpression);
			}
		}

		public override IBuildContext Clone(CloningContext context)
		{
			var newContext = new CteContext(TranslationModifier, Builder, ElementType, SelectQuery);

			context.RegisterCloned(this, newContext);

			foreach (var fm in _fieldsMap)
			{
				newContext._fieldsMap.Add(context.CloneExpression(fm.Key), (field: context.CloneElement(fm.Value.field), placeholder: context.CloneExpression(fm.Value.placeholder)));
			}

			foreach (var km in _knownMap)
			{
				newContext._knownMap.Add(context.CloneExpression(km.Key), context.CloneExpression(km.Value));
			}

			foreach (var rm in _recursiveMap)
			{
				newContext._recursiveMap.Add(context.CloneExpression(rm.Key), context.CloneExpression(rm.Value));
			}

			foreach (var (column, field) in _columnFields)
			{
				newContext._columnFields.Add((context.CloneExpression(column), context.CloneExpression(field)));
			}

			newContext.SelectQuery          = context.CloneElement(SelectQuery);
			newContext.SubQueryContext      = context.CloneContext(SubQueryContext);
			newContext.CteInnerQueryContext = context.CloneContext(CteInnerQueryContext);
			newContext.CteClause            = context.CloneElement(CteClause);
			newContext.CteExpression        = context.CloneExpression(CteExpression);

			return newContext;
		}

		public override void SetRunQuery<T>(Query<T> query, Expression expr)
		{
			throw new InvalidOperationException();
		}

		public override SqlStatement GetResultStatement()
		{
			return new SqlSelectStatement(SelectQuery);
		}

		public SqlPlaceholderExpression GetFieldPlaceholder(SqlCteField cteField)
		{
			foreach (var (field, placeholder) in _fieldsMap.Values)
			{
				if (cteField == field)
				{
					return placeholder;
				}
			}

			throw new InvalidOperationException($"Field placeholder not found for field: {cteField.Name}");
		}
	}
}
