using System;
using System.Collections.Generic;
using System.Linq.Expressions;

using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.Expressions;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Infrastructure;
using LinqToDB.Internal.Reflection;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.Linq.Builder
{
	sealed class ParametersContext
	{
		readonly        IUniqueIdGenerator<ParameterAccessor> _accessorIdGenerator = new UniqueIdGenerator<ParameterAccessor>();
		public readonly ExpressionCacheManager                CacheManager;

		public ParametersContext(IQueryExpressions parametersExpression, ExpressionTreeOptimizationContext optimizationContext, IDataContext dataContext)
		{
			ParametersExpression = parametersExpression;
			OptimizationContext  = optimizationContext;
			DataContext          = dataContext;
			CacheManager         = new ExpressionCacheManager(parametersExpression.MainExpression, new UniqueIdGenerator<ExpressionCacheManager>());
		}

		public IQueryExpressions                 ParametersExpression { get; }
		public ExpressionTreeOptimizationContext OptimizationContext  { get; }
		public IDataContext                      DataContext          { get; }
		public MappingSchema                     MappingSchema        => DataContext.MappingSchema;

		public static readonly ParameterExpression ItemParameter = Expression.Parameter(typeof(object));

		static readonly ParameterExpression[] AccessorParameters =
		{
			ExpressionBuilder.QueryExpressionContainerParam,
			ExpressionConstants.DataContextParam,
			ExpressionBuilder.ParametersParam,
			ExpressionBuilder.ExecutionContextParam,
		};

		public readonly List<ParameterAccessor>           CurrentSqlParameters = new();

		#region Build Parameter

		internal Dictionary<int, SqlParameter>? _parametersById;

		/// <summary>
		/// Used for comparing query in cache to resolve whether generated expressions are equal.
		/// </summary>
		/// <param name="forExpression">Expression which is used as key to do not generate duplicate comparers.</param>
		/// <param name="dataContext">DataContext which is used to execute <paramref name="accessorFunc"/>.</param>
		/// <param name="accessorFunc">Function, which will used for retrieving current expression during cache comparison.</param>
		/// <returns>Result of execution of accessorFunc</returns>
		public Expression RegisterDynamicExpressionAccessor(Expression forExpression, IDataContext dataContext, MappingSchema mappingSchema, QueryCacheCompareInfo.ExpressionAccessorFunc accessorFunc)
		{
			var result = CacheManager.RegisterDynamicExpressionAccessor(forExpression, dataContext, mappingSchema, accessorFunc);
			return result;
		}

		internal void RegisterNonQueryParameter(SqlParameter parameter)
		{
			CacheManager.RegisterNonQueryParameter(parameter);
		}

		internal enum BuildParameterType
		{
			Default,
			Bool,
			InPredicate,
		}

		public Expression SimplifyConversion(Expression expression)
		{
			if (expression.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
			{
				var unary = (UnaryExpression)expression;
				if (unary.Operand.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
				{
					var unaryOperand = (UnaryExpression)unary.Operand;
					if (unary.Type == unaryOperand.Operand.Type)
						return unaryOperand.Operand;
				}
				else if (unary.Operand is MemberExpression memberExpression && memberExpression.Member.IsNullableValueMember() && memberExpression.Expression?.Type == expression.Type)
				{
					return memberExpression.Expression!;
				}
			}

			var unwrapped = SequenceHelper.UnwrapConstantAndParameter(expression);
			if (!ReferenceEquals(unwrapped, expression))
				return SimplifyConversion(unwrapped);

			return expression;
		}

		public SqlParameter? BuildParameter(
			IBuildContext?     context,
			Expression         expr,
			ColumnDescriptor?  columnDescriptor,
			bool               doNotCheckCompatibility = false,
			string?            alias                   = null,
			BuildParameterType buildParameterType      = BuildParameterType.Default)
		{
			if (columnDescriptor is null && expr is ConstantExpression { Value: null })
				return null;

			if (expr.Type == typeof(void))
				return null;

			expr = SimplifyConversion(expr);

			var suggested     = ExpressionCacheManager.SuggestParameterDisplayName(expr);
			var parameterName = suggested ?? alias;

			if (parameterName == null && columnDescriptor != null)
			{
				if (columnDescriptor.MemberName.Contains('.', StringComparison.Ordinal))
					parameterName = columnDescriptor.ColumnName;
				else
					parameterName = columnDescriptor.MemberName;
			}

			parameterName ??= "p";

			var mappingSchema = context?.MappingSchema ?? MappingSchema;

			// A dynamic ([DynamicColumnsStore]) column read compiles to the throwing dummy getter when the
			// parameter value is extracted from an in-memory entity (e.g. the entity Insert/Update/Upsert
			// auto-derive path). Rewrite such member accesses to the column's store-aware getter so the
			// value is read from the store dictionary instead.
			expr = ReplaceDynamicColumnGetters(expr, mappingSchema);

			var entry       = PrepareParameterCacheEntry(mappingSchema, expr, parameterName, columnDescriptor, doNotCheckCompatibility, buildParameterType);

			if (entry is null)
				return null;

			var finalParameterId = entry.ParameterId;

			var unwrapped = expr.UnwrapConvert();
			var forceNew  = false;

			if (unwrapped.NodeType == ExpressionType.Constant)
				forceNew = CanBeConstant(unwrapped);

			if (forceNew)
				CacheManager.RegisterParameterEntry(expr, entry);
			else
			{
				// The evaluator lets registration confirm that two occurrences of the same expression really
				// produce the same value before they share a parameter. That check matters for every kind of
				// value, so supply it whenever a builder is available - including collection parameters of an
				// IN predicate, where two calls returning different collections must not be merged. The
				// by-parameter-path-name lookup, on the other hand, compares occurrences that are not
				// structurally equal and stays limited to scalars.
				Func<Expression, object?>? evaluator = context?.Builder != null ? context.Builder.EvaluateExpression : null;

				var allowNameLookup = evaluator != null && mappingSchema.IsScalarType(expr.Type);

				// No try/catch here: registration handles an occurrence it cannot evaluate by leaving the two
				// parameters separate, so a throw from the user's own expression is never turned into "this is
				// not a parameter" - which the caller would report as "the LINQ expression could not be
				// converted to SQL", hiding the real cause. The exception surfaces from the accessor instead.
				CacheManager.RegisterParameterEntry(expr, entry, evaluator, allowNameLookup, out finalParameterId);
			}

			_parametersById ??= new();

			if (_parametersById.TryGetValue(finalParameterId, out var sqlParameter))
				return sqlParameter;

			sqlParameter = new SqlParameter(entry.DbDataType, entry.ParameterName, null)
			{
				AccessorId       = finalParameterId,
				IsQueryParameter = !(context != null ? context.Builder.GetTranslationModifier().InlineParameters : DataContext.InlineParameters),
			};

			_parametersById[finalParameterId] = sqlParameter;

			return sqlParameter;
		}

		// Rewrites every dynamic-column ([DynamicColumnsStore]) member access in a parameter-value
		// expression to the column's store-aware getter (reads the store dictionary on the instance),
		// because a plain dynamic-column member access compiles to DynamicColumnInfo's throwing dummy
		// getter. The Find guard keeps the common (no dynamic column) case to a single cheap traversal.
		static Expression ReplaceDynamicColumnGetters(Expression expr, MappingSchema mappingSchema)
		{
			if (expr.Find(static e => e is MemberExpression { Expression: not null } m && m.Member.IsDynamicColumnProperty) == null)
				return expr;

			return expr.Transform(mappingSchema, static (ms, e) =>
			{
				if (e is MemberExpression { Expression: { } inst } me && me.Member.IsDynamicColumnProperty)
				{
					var ed = ms.GetEntityDescriptor(inst.Type);
					foreach (var c in ed.Columns)
					{
						if (c.MemberInfo.IsDynamicColumnProperty && string.Equals(c.MemberName, me.Member.Name, StringComparison.Ordinal))
							return c.MemberAccessor.GetGetterExpression(inst);
					}
				}

				return e;
			});
		}

		ParameterCacheEntry? PrepareParameterCacheEntry(MappingSchema mappingSchema, Expression paramExpression, string parameterName, ColumnDescriptor? columnDescriptor, bool doNotCheckCompatibility, BuildParameterType buildParameterType)
		{
			Type? elementType     = null;
			var   isParameterList = buildParameterType == BuildParameterType.InPredicate;

			if (isParameterList)
			{
				elementType = paramExpression.Type.GetItemType()
				              ?? paramExpression.UnwrapConvert().Type.GetItemType()
				              ?? columnDescriptor?.MemberType;

				if (elementType == null)
					return null;
			}

			var originalAccessor = paramExpression;
			var valueType        = elementType ?? paramExpression.Type;
			var paramType        = elementType ?? paramExpression.UnwrapConvertToNotObject().Type;

			var paramDataType = columnDescriptor?.GetDbDataType(true) ?? mappingSchema.GetDbDataType(paramType);
			if (paramDataType.EqualsDbOnly(SqlDataType.MakeUndefined(paramType).Type))
				paramDataType = mappingSchema.GetUnderlyingDataType(paramType, out _).Type;

			var        objParam                   = ItemParameter;
			Expression defaultProviderValueGetter = Expression.Convert(objParam, valueType);
			var        providerValueGetter        = defaultProviderValueGetter;

			if (!typeof(DataParameter).IsSameOrParentOf(paramExpression.Type))
			{
				if (columnDescriptor != null && originalAccessor is not BinaryExpression)
				{
					if (paramType.IsNullableType && !paramDataType.SystemType.IsNullableType)
						paramDataType = paramDataType.WithSystemType(paramDataType.SystemType.MakeNullable());
					else if (!paramType.IsNullableOrReferenceType && paramDataType.SystemType.IsNullableType)
						paramDataType = paramDataType.WithSystemType(paramDataType.SystemType.UnwrapNullableType());

					var updateType = true;

					// Set when a value of a registered enum is cast to the column's enum below.
					var castFromRegistered = false;

					// Behind Distinct or Concat the column is the projected member: a value of S cast to its registered enum E keeps S's value and type.
					var keepsSourceTerms = false;

					if (valueType != columnDescriptor.MemberType)
					{
						var memberType = columnDescriptor.MemberType;
						var noConvert  = providerValueGetter.UnwrapConvert();

						if (noConvert.Type != typeof(object))
						{
							providerValueGetter = noConvert;
						}
						else if (!isParameterList && providerValueGetter.Type != paramExpression.Type)
						{
							providerValueGetter = Expression.Convert(noConvert, paramExpression.Type);
						}
						else if (providerValueGetter.Type == typeof(object))
						{
							var convertLambda = GenerateConvertFromObject(mappingSchema, memberType);
							if (convertLambda == null)
								return null;

							providerValueGetter = InternalExtensions.ApplyLambdaToExpression(convertLambda, noConvert);
						}

						if (providerValueGetter.Type != memberType
							&& !(providerValueGetter.Type.IsNullableType && providerValueGetter.Type.UnwrapNullableType() == memberType.UnwrapNullableType()))
						{
							if (memberType.IsValueType ||
								!memberType.IsSameOrParentOf(providerValueGetter.Type))
							{
								var convertLambda = MappingSchema.GetConvertExpression(providerValueGetter.Type, memberType, checkNull: true, createDefault: false);
								if (convertLambda != null)
								{
									providerValueGetter = InternalExtensions.ApplyLambdaToExpression(convertLambda, providerValueGetter);
									updateType = false;
								}
							}

							keepsSourceTerms = providerValueGetter.Type.IsEnum
								&& providerValueGetter.Type == Converter.GetDefaultMappingFromEnumType(mappingSchema, memberType.UnwrapNullableType())?.UnwrapNullableType();

							if ((providerValueGetter.Type.IsNullableType && providerValueGetter.Type.UnwrapNullableType() != memberType)
								|| (!keepsSourceTerms && providerValueGetter.Type.IsEnum && memberType.UnwrapNullableType().IsEnum && providerValueGetter.Type != memberType.UnwrapNullableType()))
							{
								var toType = !memberType.IsNullableOrReferenceType
									? memberType.MakeNullable()
									: memberType;

								// An enum registered onto the column's enum takes C#'s numeric cast, refusing a value the column's enum cannot hold.
								// A value that cannot be null stays non-nullable: cast to S?, an enum stored by name through a schema default was written as its number.
								if (providerValueGetter.Type.UnwrapNullableType() is { IsEnum: true } fromEnum
									&& toType.UnwrapNullableType() is { IsEnum: true } toEnum
									&& fromEnum != toEnum
									&& Converter.GetDefaultMappingFromEnumType(mappingSchema, fromEnum)?.UnwrapNullableType() == toEnum)
								{
									providerValueGetter = !providerValueGetter.Type.IsNullableType && !memberType.IsNullableType
										? Expression.Call(ExpressionBuildVisitor.CastEnumMethod.MakeGenericMethod(fromEnum, toEnum), providerValueGetter)
										: Expression.Call(
											ExpressionBuildVisitor.CastNullableEnumMethod.MakeGenericMethod(fromEnum, toEnum),
											providerValueGetter.Type.IsNullableType ? providerValueGetter : Expression.Convert(providerValueGetter, fromEnum.MakeNullable()));

									castFromRegistered = true;
								}
								else
								{
									var convertLambda   = MappingSchema.GenerateSafeConvert(providerValueGetter.Type, toType);
									providerValueGetter = InternalExtensions.ApplyLambdaToExpression(convertLambda, providerValueGetter);
								}
							}
						}
					}
					else if (valueType != providerValueGetter.Type)
					{
						providerValueGetter = Expression.Convert(providerValueGetter, valueType);
					}

					if (updateType && paramDataType.SystemType.UnwrapNullableType() != paramType.UnwrapNullableType() && paramType != typeof(object))
					{
						var newType = mappingSchema.GetDbDataType(paramType);
						if (!newType.EqualsDbOnly(SqlDataType.MakeUndefined(paramType).Type))
							paramDataType = newType;
						else if (keepsSourceTerms)
							paramDataType = mappingSchema.GetUnderlyingDataType(paramType, out _).Type.WithSystemType(paramType);
					}

					// A registered E? cast to S? beside a non-nullable S column, where S? is not written as that column is. Refused, as master does.
					if (!columnDescriptor.MemberType.IsNullableType
						&& providerValueGetter.Type.IsNullableType
						&& providerValueGetter.Type.UnwrapNullableType() is { IsEnum: true } storedEnum
						&& QueryHelper.WritesNullableEnumDifferently(mappingSchema, columnDescriptor, storedEnum)
						&& (castFromRegistered || paramExpression.Find(static e => e is MethodCallExpression { Method.IsGenericMethod: true } call && call.Method.GetGenericMethodDefinition() == ExpressionBuildVisitor.CastNullableEnumMethod.GetGenericMethodDefinition()) != null))
					{
						return null;
					}

					providerValueGetter = columnDescriptor.ApplyConversions(providerValueGetter, paramDataType, true);
				}
				else
				{
					if (buildParameterType == BuildParameterType.Bool)
					{
						// right now, do nothing
					}
					else
					{
						// Try GetConvertExpression<.., DataParameter>() first.
						//
						if (providerValueGetter.Type != typeof(DataParameter))
						{
							LambdaExpression? convertExpr = null;
							if (buildParameterType == BuildParameterType.Default
								&& !HasDbMapping(MappingSchema, providerValueGetter.Type, out convertExpr))
							{
								if (!doNotCheckCompatibility)
									return null;
							}

							if (columnDescriptor != null)
								providerValueGetter = columnDescriptor.ApplyConversions(providerValueGetter, paramDataType, true);

							providerValueGetter = convertExpr != null
								? InternalExtensions.ApplyLambdaToExpression(convertExpr, providerValueGetter)
								: ColumnDescriptor.ApplyConversions(MappingSchema, providerValueGetter, paramDataType, null, true);
						}
						else
						{
							providerValueGetter = ColumnDescriptor.ApplyConversions(MappingSchema, providerValueGetter, paramDataType, null, true);
						}
					}
				}
			}

			if (typeof(DataParameter).IsSameOrParentOf(paramExpression.Type))
			{
				if (OptimizationContext.CanBeEvaluatedOnClient(paramExpression))
				{
					var nameExpr = Expression.Property(paramExpression, Methods.LinqToDB.DataParameter.Name);
					if (nameExpr.EvaluateExpression() is string { Length: > 0 } currentName)
						parameterName = currentName;
				}
			}

			Expression? dbDataTypeExpression = null;

			if (typeof(DataParameter).IsSameOrParentOf(providerValueGetter.Type))
			{
				dbDataTypeExpression = Expression.Property(providerValueGetter, Methods.LinqToDB.DataParameter.DbDataType);

				if (columnDescriptor != null)
				{
					var dbDataType = columnDescriptor.GetDbDataType(false);
					paramDataType = dbDataType.WithSystemType(valueType);

					dbDataTypeExpression = Expression.Call(Expression.Constant(dbDataType),
						DbDataType.WithSetValuesMethodInfo, dbDataTypeExpression);

					dbDataTypeExpression = Expression.Call(dbDataTypeExpression, DbDataType.WithSystemTypeMethodInfo, Expression.Constant(valueType));
				}

				providerValueGetter = Expression.Property(providerValueGetter, Methods.LinqToDB.DataParameter.Value);
			}

			if (ReferenceEquals(providerValueGetter, defaultProviderValueGetter))
			{
				providerValueGetter = null;
			}
			else
			{
				if (providerValueGetter.Type != typeof(object))
					providerValueGetter = Expression.Convert(providerValueGetter, typeof(object));
			}

			var parameterCacheEntry = new ParameterCacheEntry(
				_accessorIdGenerator.GetNext(),
				parameterName,
				paramDataType,
				paramExpression,
				isParameterList ? null : providerValueGetter,
				isParameterList ? providerValueGetter : null,
				dbDataTypeExpression);

			return parameterCacheEntry;
		}

		static LambdaExpression? GenerateConvertFromObject(MappingSchema mappingSchema, Type toType)
		{
			var param = Expression.Parameter(typeof(object), "p");
			var continuation = Expression.Parameter(toType, "cont");

			Expression convertBody = Expression.Condition(Expression.Equal(param, Expression.Constant(null)),
				Expression.Default(toType),
				continuation
			);

			var underlying = toType.UnwrapNullableType();

			if (underlying != toType)
			{
				convertBody = Inject(convertBody, Expression.Condition(Expression.TypeIs(param, underlying),
					Expression.Convert(param, toType),
					continuation));
			}

			if (underlying.IsEnum)
			{
				var intConverter = mappingSchema.GetConvertExpression(new DbDataType(typeof(int)), new DbDataType(toType), checkNull : false, createDefault : true);

				if (intConverter != null)
				{
					convertBody = Inject(convertBody, Expression.Condition(
						Expression.TypeIs(param, typeof(int)),
						Expression.Invoke(intConverter, Expression.Convert(param, typeof(int))), 
						continuation));
				}

				var stringConverter = mappingSchema.GetConvertExpression(new DbDataType(typeof(string)), new DbDataType(toType), checkNull : false, createDefault : true);

				if (stringConverter != null)
				{
					convertBody = Inject(convertBody, Expression.Condition(
						Expression.TypeIs(param, typeof(string)),
						Expression.Invoke(stringConverter, Expression.Convert(param, typeof(string))),
						continuation));
				}
			}

			var defaultConverter = mappingSchema.GetConvertExpression(new DbDataType(typeof(object)), new DbDataType(toType), checkNull : false, createDefault : true);

			convertBody = Inject(convertBody, Expression.Invoke(defaultConverter!, param));

			return Expression.Lambda(convertBody, param);

			// --- helper method ---
			Expression Inject(Expression expr, Expression addition)
			{
				return expr.Replace(continuation, addition);
			}
		}

		static bool HasDbMapping(MappingSchema mappingSchema, Type testedType, out LambdaExpression? convertExpr)
		{
			if (mappingSchema.IsScalarType(testedType) && testedType != typeof(object))
			{
				convertExpr = null;
				return true;
			}

			convertExpr = mappingSchema.GetConvertExpression(testedType, typeof(DataParameter), false, false);

			if (convertExpr != null)
				return true;

			if (testedType == typeof(object))
				return false;

			var dataType = mappingSchema.GetDataType(testedType);
			if (dataType.Type.DataType != DataType.Undefined)
				return true;

			var notNullable = testedType.UnwrapNullableType();

			if (notNullable != testedType)
				return HasDbMapping(mappingSchema, notNullable, out convertExpr);

			if (!testedType.IsEnum)
				return false;

			var defaultMapping = Converter.GetDefaultMappingFromEnumType(mappingSchema, testedType);
			if (defaultMapping != null && defaultMapping != testedType)
				return HasDbMapping(mappingSchema, defaultMapping, out convertExpr);

			var enumDefault = mappingSchema.GetDefaultFromEnumType(testedType);
			if (enumDefault != null && enumDefault != testedType)
				return HasDbMapping(mappingSchema, enumDefault, out convertExpr);

			return false;
		}

		public Expression ApplyAccessors(Expression expression)
		{
			return CacheManager.ApplyAccessors(expression);
		}

		#endregion

		internal static ParameterAccessor CreateParameterAccessor(
			IUniqueIdGenerator         accessorIdGenerator,
			IDataContext               dataContext,
			Expression                 clientAccessorExpression,
			Func<object?, object?>?    providerConvertFunc,
			Func<object?, object?>?    itemProviderConvertFunc,
			DbDataType                 dbDataType,
			Func<object?, DbDataType>? dbDataTypeAccessorFunc,
			Expression                 expression,
			Expression?                parametersExpression,
			string?                    name)
		{
			// Extracting name for parameter
			//
			if (name == null && expression.Type == typeof(DataParameter))
			{
				var dp = expression.EvaluateExpression<DataParameter>();
				if (dp != null && !string.IsNullOrEmpty(dp.Name))
					name = dp.Name;
			}

			name ??= "p";

			// see #820
			clientAccessorExpression = CorrectAccessorExpression(clientAccessorExpression, dataContext);

			var clientValueMapper = Expression.Lambda<Func<IQueryExpressions,IDataContext?,object?[]?,SqlCommandExecutionContext?,object?>>(
				Expression.Convert(clientAccessorExpression, typeof(object)), AccessorParameters);

			var clientValueFunc = clientValueMapper.CompileExpression();

			var accessorId = accessorIdGenerator.GetNext();
			return new ParameterAccessor(
					accessorId,
					clientValueFunc,
					providerConvertFunc,
					itemProviderConvertFunc,
					dbDataTypeAccessorFunc,
					new SqlParameter(dbDataType, name, null)
					{
						AccessorId = accessorId,
						IsQueryParameter = !dataContext.InlineParameters,
					}
				)
#if DEBUG
				{
					AccessorExpr     = clientValueMapper,
				}
#endif
				;
		}

		public static Expression CorrectAccessorExpression(Expression accessorExpression, IDataContext dataContext)
		{
			// see #820
			accessorExpression = accessorExpression.Transform(dataContext, static (context, e) =>
			{
				switch (e.NodeType)
				{
					case ExpressionType.MemberAccess:
					{
						var ma = (MemberExpression) e;

						if (ma.Member.IsNullableValueMember())
						{
							return Expression.Condition(
								Expression.Equal(ma.Expression!, Expression.Constant(null, ma.Expression!.Type)),
								Expression.Default(e.Type),
								e);
						}

						return e;
					}
					case ExpressionType.Convert       :
					case ExpressionType.ConvertChecked:
					{
						var ce = (UnaryExpression) e;
						if (ce.Operand.Type.IsNullableType && !ce.Type.IsNullableType)
						{
							return Expression.Condition(
								Expression.Equal(ce.Operand, Expression.Constant(null, ce.Operand.Type)),
								Expression.Default(e.Type),
								e);
						}

						return e;
					}

					case ExpressionType.Extension:
					{
						if (e is SqlQueryRootExpression root)
						{
							var newExpr = (Expression)ExpressionConstants.DataContextParam;
							if (newExpr.Type != e.Type)
								newExpr = Expression.Convert(newExpr, e.Type);
							return newExpr;
						}

						return e;
					}
					default:
						return e;
				}
			})!;

			return accessorExpression;
		}

		public bool CanBeConstant(Expression expr)
		{
			if (CacheManager.TryFindParameterEntry(expr, out _))
				return false;
			return true;
		}

		public void MarkAsValue(Expression expression, object? value)
		{
			CacheManager.MarkAsValue(expression, value);
		}

		public void RegisterSqlValue(Expression constantExpr, SqlValue value)
		{
			CacheManager.RegisterSqlValue(constantExpr, value);
		}
	}
}
