using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB;
using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq.Builder
{
	sealed class EnumerableContext : BuildContextBase
	{
		/// <summary>
		/// A part of the parent keys of a keyed eager load.
		/// </summary>
		/// <param name="IsNullOfAbsentRow">The part is NULL only when the parent row it belongs to is absent.</param>
		/// <param name="ConvertedColumn">The parent column, when it or the mapping schema converts its values.</param>
		internal readonly record struct ParentKeyPart(bool IsNullOfAbsentRow, ColumnDescriptor? ConvertedColumn);

		public override Expression?    Expression    { get; }
		public override MappingSchema  MappingSchema => Builder.MappingSchema;
		public          SqlValuesTable Table         { get; }

		public override bool AutomaticAssociations => false;

		readonly EnumerableParameterizationConfig? _parameterization;

		// Set when the rows are the parent keys of a keyed eager load.
		readonly ParentKeyPart[]? _parentKeys;

		public EnumerableContext(TranslationModifier translationModifier, ExpressionBuilder builder, ISqlExpression source, SelectQuery query, Type elementType, EnumerableParameterizationConfig? parameterization = null, ParentKeyPart[]? parentKeys = null)
			: base(translationModifier, builder, elementType, query)
		{
			Table             = new SqlValuesTable(source);
			_parameterization = parameterization;
			_parentKeys       = parentKeys;

			SelectQuery.From.Table(Table);
		}

		EnumerableContext(TranslationModifier translationModifier, ExpressionBuilder builder, Expression expression, SelectQuery query, SqlValuesTable table, Type elementType, EnumerableParameterizationConfig? parameterization, ParentKeyPart[]? parentKeys)
			: base(translationModifier, builder, elementType, query)
		{
			Parent            = null;
			Table             = table;
			Expression        = expression;
			_parameterization = parameterization;
			_parentKeys       = parentKeys;
		}

		static readonly ConstructorInfo _parameterConstructor =
			MemberHelper.ConstructorOf(() => new SqlParameter(new DbDataType(typeof(object)), "", null));

		static readonly ConstructorInfo _nullRecordExceptionConstructor =
			MemberHelper.ConstructorOf(() => new LinqToDBException(""));

		static readonly ConstructorInfo _sqlValueConstructor =
			MemberHelper.ConstructorOf(() => new SqlValue(new DbDataType(typeof(object)), null));

		List<(Expression path, ColumnDescriptor? descriptor, SqlPlaceholderExpression placeholder)> _fieldsMap = new ();

		static string? GenerateFieldName(Expression expr)
		{
			var     current   = expr;
			string? fieldName = null;
			while (current is MemberExpression memberExpression)
			{
				if (fieldName != null)
					fieldName = memberExpression.Member.Name + "_" + fieldName;
				else
					fieldName = memberExpression.Member.Name;
				current = memberExpression.Expression;
			}

			return fieldName;
		}

		SqlPlaceholderExpression? BuildFieldPlaceholder(MemberExpression memberExpression)
		{
			if (memberExpression.Expression == null)
				return null;

			var parentKey = GetParentKey(memberExpression);

			// A parent key is sent as its own column stores it, whatever column it is compared with.
			var currentDescriptor = parentKey.ConvertedColumn ?? Builder.CurrentDescriptor;

			var isSpecial = SequenceHelper.IsSpecialProperty(memberExpression, memberExpression.Type, "item");

			var checkDescriptor = currentDescriptor != null && isSpecial;

			SqlPlaceholderExpression? foundPlaceholder = null;

			foreach (var (path, descriptor, placeholder) in _fieldsMap)
			{
				if ((!checkDescriptor || descriptor == currentDescriptor) && (ExpressionEqualityComparer.Instance.Equals(path, memberExpression)))
				{
					foundPlaceholder = placeholder;
					break;
				}
			}

			if (foundPlaceholder != null)
			{
				return foundPlaceholder;
			}

			var fieldName = GenerateFieldName(memberExpression) ?? "field1";

			Utils.MakeUniqueNames([fieldName], _fieldsMap.Select(x => ((SqlField)x.placeholder.Sql).Name), x => x, (e, v, s) => fieldName = v);

			var entityDescriptor = MappingSchema.GetEntityDescriptor(memberExpression.Expression.Type, Builder.DataOptions.ConnectionOptions.OnEntityDescriptorCreated);
			var entityColumnDescriptor = parentKey.ConvertedColumn == null ? entityDescriptor.FindColumnDescriptor(memberExpression.Member) : null;

			var dbDataType = currentDescriptor?.GetDbDataType(true)
							 ?? entityColumnDescriptor?.GetDbDataType(true)
							 ?? ColumnDescriptor.CalculateDbDataType(MappingSchema, memberExpression.Type);

			var valueGetter = BuildValueGetter(entityColumnDescriptor, memberExpression, currentDescriptor, dbDataType, out var possibleNull);
			if (valueGetter == null)
			{
				return null;
			}

			var canBeNull        = _parentKeys != null
				? CanParentKeyBeNull(memberExpression)
				: possibleNull || entityColumnDescriptor?.CanBeNull != false;
			var field            = new SqlField(dbDataType, fieldName, canBeNull)
			{
				IsNullOfAbsentRow = canBeNull && parentKey.IsNullOfAbsentRow,
			};

			if (parentKey.ConvertedColumn != null)
				field.ColumnDescriptor = parentKey.ConvertedColumn;

			var fieldPlaceholder = ExpressionBuilder.CreatePlaceholder(this, field, memberExpression);

			_fieldsMap.Add((memberExpression, currentDescriptor, fieldPlaceholder));

			Table.AddFieldWithValueBuilder(field, valueGetter);

			return fieldPlaceholder;
		}

		// A parent key is NULL only when its type can hold null. Over a nullable foreign key a key reported as nullable
		// without need turns the join into `fk = key OR fk IS NULL AND key IS NULL`, which databases run far slower.
		bool CanParentKeyBeNull(Expression keyPart)
		{
			while (keyPart is MemberExpression { Expression: { } owner } member)
			{
				if (MappingSchema.GetCanBeNull(member.Type))
					return true;

				keyPart = owner;
			}

			return MappingSchema.GetCanBeNull(ElementType);
		}

		// A key of one part is a bare value, and one of several is a tuple that keeps the parts from the eighth on in Rest.
		ParentKeyPart GetParentKey(Expression keyPart)
		{
			if (_parentKeys == null)
				return default;

			if (_parentKeys.Length == 1)
				return _parentKeys[0];

			var path = new Stack<string>();

			while (keyPart is MemberExpression { Expression: { } owner } member)
			{
				path.Push(member.Member.Name);
				keyPart = owner;
			}

			var first = 0;

			while (path.Count > 1 && string.Equals(path.Peek(), "Rest", StringComparison.Ordinal))
			{
				first += 7;
				path.Pop();
			}

			return path.Count > 0 && path.Peek() is ['I', 't', 'e', 'm', >= '1' and <= '7' and var number]
				? _parentKeys[first + number - '1']
				: default;
		}

		static Expression BuildNullPropagationGetter(ParameterExpression objectVariable, ParameterExpression resultVariable, List<MemberInfo> members, int memberIndex, Func<Expression, Expression> finalizer)
		{
			var member  = members[memberIndex];
			var objType = member.DeclaringType!;

			var memberAccessExpr = Expression.MakeMemberAccess(Expression.Convert(objectVariable, objType), member);

			Expression thenValue;

			if (memberIndex == members.Count - 1)
			{
				thenValue = Expression.Assign(resultVariable, finalizer(memberAccessExpr));
			}
			else
			{
				var local = new ExpressionGenerator();
				local.Assign(objectVariable, memberAccessExpr);
				local.AddExpression(BuildNullPropagationGetter(objectVariable, resultVariable, members, memberIndex + 1, finalizer));
				thenValue = local.Build();
			}

			return Expression.IfThen(Expression.TypeIs(objectVariable, objType), thenValue);

			// It is what should be generated
			/*
			 ISqlExpression? result = null;
			 objVariable = obj;
			 if (objVariable is objType1)
			 {
				 objVariable = ((objType1)objVariable).Member1;

			    if (objVariable is objType2)
			{
					 var memberValue = ((objType2)objVariable).Member2;
			         result = new SqlValue(dbDataType, finalizer(memberValue))
				}
			 }
			 */
		}

		Func<object, ISqlExpression>? BuildValueGetter(ColumnDescriptor? column, MemberExpression me, ColumnDescriptor? typeDescriptor, DbDataType dbDataType, out bool canBeNull)
		{
			canBeNull = false;
			var generator = new ExpressionGenerator();
			var objParam  = Expression.Parameter(typeof(object), "obj");

			var objectVariable = generator.DeclareVariable(objParam.Type, "currentObj");
			generator.Assign(objectVariable, objParam);

			var descriptor = column ?? typeDescriptor;
			var isSpecial  = SequenceHelper.IsSpecialProperty(me, me.Type, "item");

			if (isSpecial)
			{
				var prepared = (Expression)Expression.Convert(objectVariable, me.Type);
				generator.AddExpression(BuildGetter(prepared));
			}
			else
			{
				// A record of an entity source cannot be null. A NULL element of a scalar source is a NULL value,
				// also when a member of it is read (`string.IsNullOrEmpty(n)` reads `n.Length`): the null propagation
				// below gives NULL for it.
				if (!MappingSchema.IsScalarType(ElementType))
				{
					generator.IfThen(
						Expression.Equal(objectVariable, Expression.Constant(null, objectVariable.Type)),
						Expression.Throw(Expression.New(_nullRecordExceptionConstructor, Expression.Constant(ErrorHelper.Error_EnumerableSource_NullRecord))));
				}

				var resultVariable    = generator.AssignToVariable(Expression.Constant(null, typeof(ISqlExpression)), "result");

				var contextExpression = (Expression)me;
				var members           = new List<MemberInfo>();
				while (contextExpression?.UnwrapConvert() is MemberExpression memberExpression)
				{
					if (memberExpression.Member.DeclaringType == null)
						return null;
					members.Add(memberExpression.Member);
					contextExpression = memberExpression.Expression;
				}

				if (contextExpression?.UnwrapConvert() is not ContextRefExpression)
				{
					return null;
				}

				members.Reverse();

				canBeNull = members.Count > 1;

				var ifThenExpression = BuildNullPropagationGetter(objectVariable, resultVariable, members, 0, BuildGetter);

				generator.AddExpression(ifThenExpression);

				generator.IfThen(Expression.Equal(resultVariable, Expression.Constant(null, resultVariable.Type)), Expression.Assign(resultVariable,
					Expression.New(_sqlValueConstructor,
						Expression.Constant(dbDataType),
						Expression.Constant(null, typeof(object)))));

				generator.AddExpression(resultVariable);
			}

			var body = generator.Build();

			var getterLambda = Expression.Lambda<Func<object, ISqlExpression>>(body, objParam);
			var getterFunc   = getterLambda.CompileExpression();

			return getterFunc;

			Expression BuildGetter(Expression accessor)
			{
				var getter = BuildValue(accessor);

				// The conversions of a parent key are those of its column, which can be not nullable. They have no answer for the
				// NULL of an absent row.
				if (_parentKeys != null && accessor.Type.IsNullableOrReferenceType && descriptor?.ValueConverter?.HandlesNulls != true)
				{
					getter = Expression.Condition(
						Expression.Equal(accessor, Expression.Constant(null, accessor.Type)),
						Expression.New(_sqlValueConstructor, Expression.Constant(dbDataType), Expression.Constant(null, typeof(object))),
						getter,
						typeof(ISqlExpression));
				}

				return getter;
			}

			Expression BuildValue(Expression accessor)
			{
				if (descriptor != null)
					accessor = descriptor.ApplyConversions(accessor, dbDataType, true);
				else
					accessor = ColumnDescriptor.ApplyConversions(MappingSchema, accessor, dbDataType, null, true);

				if (accessor.Type == typeof(DataParameter))
				{
					var localGenerator = new ExpressionGenerator();
					var variable = localGenerator.AssignToVariable(accessor);

					if (_parentKeys != null)
					{
						// A parent key is inlined like the keys that need no conversion: there can be more of them than a command
						// takes parameters, and ClickHouse takes none.
						localGenerator.AddExpression(
							Expression.New(
								_sqlValueConstructor,
								Expression.Property(variable, Reflection.Methods.LinqToDB.DataParameter.DbDataType),
								Expression.Property(variable, Reflection.Methods.LinqToDB.DataParameter.Value)));

						return localGenerator.Build();
					}

					// Columns whose mapping returns DataParameter are always rendered as parameters
					// regardless of EnumerableParameterizationConfig — the DataParameter carries provider
					// metadata (Direction/Size/DbType) that would be lost if inlined as a literal.
					localGenerator.AddExpression(
					Expression.New(
						_parameterConstructor,
							Expression.Property(variable, Reflection.Methods.LinqToDB.DataParameter.DbDataType),
							Expression.Constant(me.Member.Name),
							Expression.Property(variable, Reflection.Methods.LinqToDB.DataParameter.Value)
					));

					return localGenerator.Build();
				}
				else
				{
					accessor = accessor.EnsureType<object>();

					if (_parameterization?.ShouldForceParameter(me) == true)
					{
						return Expression.New(
							_parameterConstructor,
							Expression.Constant(dbDataType),
							Expression.Constant(me.Member.Name),
							accessor);
					}

					var valueExpr = Expression.New(
						_sqlValueConstructor,
						Expression.Constant(dbDataType),
						accessor);

					return valueExpr;
				}
			}
		}

		public override Expression MakeExpression(Expression path, ProjectFlags flags)
		{
			if (flags.IsRoot() || flags.IsMemberRoot())
				return path;

			if (SequenceHelper.IsSameContext(path, this))
			{
				if (flags.IsTable() || flags.IsAssociationRoot() || flags.IsTraverse() || flags.IsAggregationRoot() || flags.IsExtractProjection())
					return path;

				var isScalar = MappingSchema.IsScalarType(ElementType) || _parentKeys is [{ ConvertedColumn: not null }];
				if (isScalar || Builder.CurrentDescriptor != null)
				{
					var dbType = Builder.CurrentDescriptor?.GetDbDataType(true) ?? MappingSchema.GetDbDataType(ElementType);
					if (isScalar || dbType.DataType != DataType.Undefined || ElementType.IsEnum)
					{
						if (path.Type != ElementType)
						{
							// A conversion of the row arrives as a reference of the target type, see SequenceHelper.ReplaceContext.
							var element = SequenceHelper.CreateSpecialProperty(((ContextRefExpression)path).WithType(ElementType), ElementType, "item");
							return Expression.Convert(element, path.Type);
						}

						var specialProp = SequenceHelper.CreateSpecialProperty(path, ElementType, "item");
						return specialProp;
					}
				}

				var result = Builder.BuildFullEntityExpression(MappingSchema, path, ElementType, flags);

				return result;
			}

			if (path is not MemberExpression member)
				return ExpressionBuilder.CreateSqlError(path);

			var placeholder = BuildFieldPlaceholder(member);
			if (placeholder == null)
				return ExpressionBuilder.CreateSqlError(path);

			return placeholder;
		}

		public override IBuildContext Clone(CloningContext context)
		{
			var result = new EnumerableContext(TranslationModifier, Builder, Expression!, context.CloneElement(SelectQuery),
				context.CloneElement(Table), ElementType, _parameterization, _parentKeys);

			context.RegisterCloned(this, result);

			result._fieldsMap = _fieldsMap
				.Select(x => (context.CloneExpression(x.path), x.descriptor, context.CloneExpression(x.placeholder)))
				.ToList();

			return result;
		}

		public override void SetRunQuery<T>(Query<T> query, Expression expr)
		{
			var mapper = Builder.BuildMapper<T>(SelectQuery, expr);

			QueryRunner.SetRunQuery(query, mapper);
		}

		public override void SetAlias(string? alias)
		{
			if (SelectQuery.Select.Columns.Count == 1)
			{
				var sqlColumn = SelectQuery.Select.Columns[0];
				if (sqlColumn.RawAlias == null)
					sqlColumn.Alias = alias;
			}
		}

		public override SqlStatement GetResultStatement()
		{
			return new SqlSelectStatement(SelectQuery);
		}
	}
}
