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
		public override Expression?    Expression    { get; }
		public override MappingSchema  MappingSchema => Builder.MappingSchema;
		public          SqlValuesTable Table         { get; }

		public override bool AutomaticAssociations => false;

		readonly EnumerableParameterizationConfig? _parameterization;

		public EnumerableContext(TranslationModifier translationModifier, ExpressionBuilder builder, ISqlExpression source, SelectQuery query, Type elementType, EnumerableParameterizationConfig? parameterization = null)
			: base(translationModifier, builder, elementType, query)
		{
			Table             = new SqlValuesTable(source);
			_parameterization = parameterization;

			SelectQuery.From.Table(Table);
		}

		EnumerableContext(TranslationModifier translationModifier, ExpressionBuilder builder, Expression expression, SelectQuery query, SqlValuesTable table, Type elementType, EnumerableParameterizationConfig? parameterization)
			: base(translationModifier, builder, elementType, query)
		{
			Parent            = null;
			Table             = table;
			Expression        = expression;
			_parameterization = parameterization;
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

			var currentDescriptor = Builder.CurrentDescriptor;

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
			var entityColumnDescriptor = entityDescriptor.FindColumnDescriptor(memberExpression.Member);

			var dbDataType = currentDescriptor?.GetDbDataType(true)
							 ?? entityColumnDescriptor?.GetDbDataType(true)
							 ?? ColumnDescriptor.CalculateDbDataType(MappingSchema, memberExpression.Type);

			var valueGetter = BuildValueGetter(entityColumnDescriptor, memberExpression, currentDescriptor, dbDataType, out var possibleNull, out var inColumnTerms);
			if (valueGetter == null)
			{
				return null;
			}

			var canBeNull        = possibleNull || entityColumnDescriptor?.CanBeNull != false;
			var field            = new SqlField(dbDataType, fieldName, canBeNull);

			// The rows hold the column's stored form, so they are read and compared as that column is.
			if (inColumnTerms)
				field.ColumnDescriptor = currentDescriptor!;
			var fieldPlaceholder = ExpressionBuilder.CreatePlaceholder(this, field, memberExpression);

			_fieldsMap.Add((memberExpression, currentDescriptor, fieldPlaceholder));

			Table.AddFieldWithValueBuilder(field, valueGetter);

			return fieldPlaceholder;
		}

		bool TakesColumnEnum(Type valueType, Type memberType)
		{
			return valueType.UnwrapNullableType() is { IsEnum: true } valueEnum
				&& memberType.UnwrapNullableType() is { IsEnum: true } columnEnum
				&& valueEnum != columnEnum
				&& Converter.GetDefaultMappingFromEnumType(MappingSchema, valueEnum)?.UnwrapNullableType() == columnEnum
				&& !QueryHelper.HasDataParameterConverter(MappingSchema, valueEnum);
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

		Func<object, ISqlExpression>? BuildValueGetter(ColumnDescriptor? column, MemberExpression me, ColumnDescriptor? typeDescriptor, DbDataType dbDataType, out bool canBeNull, out bool inColumnTerms)
		{
			canBeNull = false;
			var generator = new ExpressionGenerator();
			var objParam  = Expression.Parameter(typeof(object), "obj");

			var objectVariable = generator.DeclareVariable(objParam.Type, "currentObj");
			generator.Assign(objectVariable, objParam);

			// Rows of an enum registered onto the enum of the column they meet are written in that column's terms, through C#'s
			// numeric cast, as a value compared with it is: the row's own descriptor would write the registered enum's ordinal.
			// Only a column its entity descriptor names: the remote server finds the field's descriptor by that name.
			var columnEnum = typeDescriptor != null
				&& ReferenceEquals(typeDescriptor.EntityDescriptor[typeDescriptor.MemberName], typeDescriptor)
				&& TakesColumnEnum(me.Type, typeDescriptor.MemberType)
					? typeDescriptor.MemberType.UnwrapNullableType()
					: null;

			inColumnTerms = columnEnum != null;

			var descriptor = columnEnum != null ? typeDescriptor : column ?? typeDescriptor;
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
				if (columnEnum != null)
				{
					var valueEnum = accessor.Type.UnwrapNullableType();

					accessor = accessor.Type.IsNullableType
						? Expression.Call(ExpressionBuildVisitor.CastNullableEnumMethod.MakeGenericMethod(valueEnum, columnEnum), accessor)
						: Expression.Call(ExpressionBuildVisitor.CastEnumMethod.MakeGenericMethod(valueEnum, columnEnum), accessor);
				}

				if (descriptor != null)
					accessor = descriptor.ApplyConversions(accessor, dbDataType, true);
				else
					accessor = ColumnDescriptor.ApplyConversions(MappingSchema, accessor, dbDataType, null, true);

				if (accessor.Type == typeof(DataParameter))
				{
					// Columns whose mapping returns DataParameter are always rendered as parameters
					// regardless of EnumerableParameterizationConfig — the DataParameter carries provider
					// metadata (Direction/Size/DbType) that would be lost if inlined as a literal.
					var localGenerator = new ExpressionGenerator();
					var variable = localGenerator.AssignToVariable(accessor);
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

				var isScalar = MappingSchema.IsScalarType(ElementType);
				if (isScalar || Builder.CurrentDescriptor != null)
				{
					var dbType = Builder.CurrentDescriptor?.GetDbDataType(true) ?? MappingSchema.GetDbDataType(ElementType);
					if (isScalar || dbType.DataType != DataType.Undefined || ElementType.IsEnum)
					{
						if (path.Type != ElementType)
						{
							path = ((ContextRefExpression)path).WithType(ElementType);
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
				context.CloneElement(Table), ElementType, _parameterization);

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
