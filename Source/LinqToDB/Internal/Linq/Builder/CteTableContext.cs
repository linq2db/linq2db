using System;
using System.Collections.Generic;
using System.Linq.Expressions;

using LinqToDB.Expressions;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq.Builder
{
	internal sealed class CteTableContext : BuildContextBase, ITableContext
	{
		public override MappingSchema MappingSchema => CteContext.MappingSchema;

		public CteContext CteContext { get; set; }

		public SqlCteTable CteTable
		{
			get => field ??= CteContext switch
			{
				{ CteClause: var clause } => new SqlCteTable(clause, ObjectType),
				_ => throw new InvalidOperationException("CteContext not initialized"),
			};
			set;
		}

		public Type                  ObjectType   { get; }
		ISqlNamedTable ITableContext.NamedTable     => CteTable;
		public LoadWithEntity?       LoadWithRoot { get; set; }

		public CteTableContext(TranslationModifier translationModifier, ExpressionBuilder builder, IBuildContext? parent, Type objectType, SelectQuery selectQuery, CteContext cteContext)
			: this(translationModifier, builder, parent, objectType, selectQuery)
		{
			ObjectType  = objectType;
			Parent      = parent;

			CteContext = cteContext;
			CteTable   = new SqlCteTable(CteContext.CteClause, ObjectType);

			SelectQuery.From.Table(CteTable);
		}

		CteTableContext(TranslationModifier translationModifier, ExpressionBuilder builder, IBuildContext? parent, Type objectType, SelectQuery selectQuery)
			: base(translationModifier, builder, objectType, selectQuery)
		{
			ObjectType  = objectType;
			Parent      = parent;
			CteTable    = default!;
			CteContext  = default!;
		}

		public override void SetRunQuery<T>(Query<T> query, Expression expr)
		{
			var mapper = Builder.BuildMapper<T>(SelectQuery, expr);

			QueryRunner.SetRunQuery(query, mapper);
		}

		public override IBuildContext? GetContext(Expression expression, BuildInfo buildInfo)
		{
			if (!buildInfo.CreateSubQuery)
				return this;

			var expr = Builder.GetSequenceExpression(this);
			if (expr == null)
				return this;

			var context = new CteTableContext(TranslationModifier, Builder, Parent, ObjectType, new SelectQuery(), CteContext);

			return context;
		}

		readonly Dictionary<string, SqlPlaceholderExpression> _fieldsMap = new (StringComparer.Ordinal);

		public override Expression MakeExpression(Expression path, ProjectFlags flags)
		{
			if (flags.IsRoot() || flags.IsAssociationRoot() || flags.IsTable() || flags.IsAggregationRoot() || flags.IsSubquery() || flags.IsTraverse() || flags.IsExpand())
				return path;

			if (flags.IsExtractProjection())
			{
				CteContext.InitQuery();
				return path;
			}

			var ctePath = SequenceHelper.IsSpecialProperty(path, this)
				? SequenceHelper.ChangeSpecialPropertyObject(path, CteContext)
				: SequenceHelper.CorrectExpression(path, this, CteContext);

			if (!ReferenceEquals(ctePath, path))
			{
				CteContext.InitQuery();

				var proxy = new CteTableProxy(this, path, ctePath);

				var translated = Builder.BuildSqlExpression(CteContext, SequenceHelper.CreateRef(proxy));

				var placeholders = ExpressionBuilder.CollectPlaceholders(translated, true);

				translated = RemapFields(translated, placeholders);

				return translated;
			}

			return ctePath;
		}

		public MemberExpression RegisterVirtualField(Expression expression)
		{
			if (expression is SqlPlaceholderExpression placeholder)
			{
				if (placeholder.Sql is SqlCteTableField { CteField: not null } cteTableField)
				{
					foreach (var map in _fieldsMap.Values)
					{
						if (ReferenceEquals(map.Sql, cteTableField))
						{
							expression = CteContext.GetFieldPlaceholder(cteTableField.CteField);
							break;
						}
					}
				}
			}

			// The CTE row read through a reference's proxy, this one's or another reference's to the same CTE, is the proxy's
			// inner expression at the CTE's own level: the proxy maps it to that reference's field only for other queries.
			expression = expression.Transform(CteContext, static (cte, e) =>
				e is ContextRefExpression { BuildContext: CteTableProxy proxy } && proxy.OwnerContext.CteContext == cte
					? proxy.InnerExpression
					: e);

			var corrected    = SequenceHelper.ReplaceContext(expression, this, CteContext);
			var virtualField = CteContext.RegisterVirtualField(corrected);
			return SequenceHelper.ChangeSpecialPropertyObject(virtualField, this);
		}

		sealed class CteTableProxy : BuildProxyBase<CteTableContext>
		{
			public CteTableProxy(CteTableContext ownerContext, Expression? currentPath, Expression innerExpression) : base(ownerContext, ownerContext.CteContext, currentPath, innerExpression)
			{
			}

			public override IBuildContext Clone(CloningContext context)
			{
				return new CteTableProxy(context.CloneContext(OwnerContext), context.CloneExpression(CurrentPath), context.CloneExpression(InnerExpression));
			}

			public override Expression HandleTranslated(Expression? path, SqlPlaceholderExpression placeholder)
			{
				if (path != null)
					placeholder = placeholder.WithPath(path).WithTrackingPath(path);

				// A proxy without a path stands for this reference inside another query (a collection's subquery), which
				// correlates with the reference's field, not the CTE declaration's. RemapFields maps the owner's projection.
				return CurrentPath == null ? OwnerContext.RemapField(placeholder) : placeholder;
			}

			public override BuildProxyBase<CteTableContext> CreateProxy(CteTableContext ownerContext, IBuildContext buildContext, Expression? currentPath, Expression innerExpression)
			{
				return new CteTableProxy(ownerContext, currentPath, innerExpression);
			}
		}

		Expression RemapFields(Expression expression, List<SqlPlaceholderExpression> placeholders)
		{
			if (placeholders.Count == 0)
				return expression;

			var newPlaceholders = new SqlPlaceholderExpression[placeholders.Count];

			for (var index = 0; index < placeholders.Count; index++)
			{
				var placeholder = placeholders[index];

				if (placeholder.TrackingPath == null)
					continue;

				newPlaceholders[index] = RemapField(placeholder);
			}

			var transformed = expression.Transform((placeholders, newPlaceholders), (ctx, e) =>
			{
				if (e.NodeType == ExpressionType.Extension && e is SqlPlaceholderExpression placeholder)
				{
					var index = ctx.placeholders.IndexOf(placeholder);
					if (index >= 0)
					{
						return ctx.newPlaceholders[index];
					}
				}

				return e;
			});

			return transformed;
		}

		SqlPlaceholderExpression RemapField(SqlPlaceholderExpression placeholder)
		{
			if (placeholder.TrackingPath == null)
				return placeholder;

			// The underlying expression can be SqlCteField (from CteContext) or SqlField
			var underlying = QueryHelper.GetUnderlyingExpression(placeholder.Sql);

			string?      fieldName = null;
			SqlCteField? cteField  = null;

			if (underlying is SqlCteField directCteField)
			{
				fieldName = directCteField.Name;
				cteField  = directCteField;
			}
			else if (underlying is SqlField sqlField)
			{
				fieldName = sqlField.Name;
				cteField  = CteContext.CteClause.Fields.Find(f => string.Equals(f.Name, sqlField.Name, StringComparison.Ordinal));
			}

			if (fieldName == null)
				throw new InvalidOperationException($"Could not get field from SQL: {placeholder.Sql}");

			if (!_fieldsMap.TryGetValue(fieldName, out var newPlaceholder))
			{
				var newField = new SqlCteTableField(cteField);

				CteTable.Add(newField);

				// A path over the CTE declaration is the same for every reference to the CTE, and a column is found by its path.
				var fieldPath = SequenceHelper.ReplaceContext(placeholder.Path, CteContext, this);

				newPlaceholder = ExpressionBuilder.CreatePlaceholder(SelectQuery, newField,
					fieldPath,
					index: placeholder.Index);

				newPlaceholder = newPlaceholder.WithType(placeholder.Type);

				_fieldsMap[fieldName] = newPlaceholder;
			}
			else
			{
				newPlaceholder = newPlaceholder.WithType(placeholder.Type);
			}

			return newPlaceholder;
		}

		public override IBuildContext Clone(CloningContext context)
		{
			var newContext = new CteTableContext(TranslationModifier, Builder, Parent, ObjectType, SelectQuery)
			{
				LoadWithRoot = LoadWithRoot,
				CteTable = context.CloneElement(CteTable),
			};

			context.RegisterCloned(this, newContext);

			foreach (var fm in _fieldsMap)
			{
				newContext._fieldsMap.Add(fm.Key, context.CloneExpression(fm.Value));
			}

			newContext.CteContext  = context.CloneContext(CteContext);
			newContext.SelectQuery = context.CloneElement(SelectQuery);

			return newContext;
		}

		public override SqlStatement GetResultStatement()
		{
			return new SqlSelectStatement(SelectQuery);
		}
	}
}
