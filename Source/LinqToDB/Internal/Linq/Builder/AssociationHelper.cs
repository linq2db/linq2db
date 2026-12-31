using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB;
using LinqToDB.Expressions;
using LinqToDB.Interceptors;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Infrastructure;
using LinqToDB.Internal.Interceptors;
using LinqToDB.Internal.Reflection;
using LinqToDB.Mapping;
using LinqToDB.Reflection;

namespace LinqToDB.Internal.Linq.Builder
{
	static class AssociationHelper
	{
		static readonly MethodInfo[] DefaultIfEmptyMethods = new [] { Methods.Queryable.DefaultIfEmpty, Methods.Queryable.DefaultIfEmptyValue };

		// Stands for a predicate member that returned null.
		static readonly Expression _noPredicate = Expression.Constant(null, typeof(LambdaExpression));

		// Returns
		// (ParentType p) => dc.GetTable<ObjectType>().Where(...)
		// (ParentType p) => dc.GetTable<ObjectType>().Where(...).DefaultIfEmpty
		public static LambdaExpression CreateAssociationQueryLambda(
			ExpressionBuilder     builder,
			MappingSchema         mappingSchema,
			AccessorMember        onMember,
			AssociationDescriptor association,
			Type                  parentOriginalType,
			Type                  parentType,
			Type                  objectType,
			Expression?           additionalCondition,
			bool                  inline,
			bool?                 enforceDefault,
			TranslationModifier   modifier,
			LoadWithEntity?       loadWith,
			bool                  parentAlreadyFiltered,
			out bool?             isOptional)
		{
			Expression dataContextExpr = SqlQueryRootExpression.Create(mappingSchema, builder.DataContext.GetType());

			// We are trying to keep fast cache hit behaviour, so cache check should be added only if needed
			//
			bool shouldAddCacheCheck = false;

			bool cacheCheckAdded = false;

			LambdaExpression? definedQueryMethod  = null;
			if (association.HasQueryMethod())
			{
				// Closure should handle only association, objectType and parentType.
				// Here we tell for EqualsToVisitor to compare optimized Association expressions
				definedQueryMethod = (LambdaExpression)builder.ParametersContext.RegisterDynamicExpressionAccessor(Expression.Constant(association), builder.DataContext, mappingSchema, (dc, _, out isFixed) =>
				{
					var associationExpression = association.GetQueryMethod(parentType, objectType) ?? throw new InvalidOperationException();

					if (dc is IInterceptable<IQueryExpressionInterceptor> { Interceptor: { } interceptor })
					{
						associationExpression = (LambdaExpression)interceptor.ProcessExpression(associationExpression,
							new QueryExpressionArgs(dc, associationExpression, QueryExpressionArgs.ExpressionKind.AssociationExpression));
					}

					var optimizationContext = new ExpressionTreeOptimizationContext(dc);
					associationExpression = (LambdaExpression)ExpressionBuilder.ExposeExpression(associationExpression, dc, optimizationContext, optimizeConditions : true, compactBinary : true, out var readsState);

					// a lambda given in the mapping stays the same, a member that returns one is asked for each execution
					isFixed = string.IsNullOrEmpty(association.ExpressionQueryMethod) && !readsState && !dc.HasUntrustedQueryInterceptor();

					return associationExpression;
				});

				cacheCheckAdded = true;

				var parameterMatch = new Dictionary<ParameterExpression, Expression>();

				var queryParameters = definedQueryMethod.Parameters;

				if (queryParameters.Count > 0)
				{
					// preserve first parameter identity (used later for replacement)
					parameterMatch.Add(queryParameters[0], queryParameters[0]);

					var argumentsCount = onMember.Arguments?.Count ?? 0;

					// static method: parameters start from 0
					// instance method: parameter[0] is "this" so start mapping from 1
					var startIndex = 0;
					if (onMember.MemberInfo is MethodInfo { IsStatic: false })
						startIndex = 1;

					for (int qpIndex = startIndex; qpIndex < queryParameters.Count && qpIndex - startIndex < argumentsCount; qpIndex++)
					{
						parameterMatch[queryParameters[qpIndex]] = onMember.Arguments![qpIndex - startIndex];
					}

					var lastParameter = queryParameters[^1];
					if (!parameterMatch.ContainsKey(lastParameter) && typeof(IDataContext).IsSameOrParentOf(lastParameter.Type))
					{
						parameterMatch.Add(lastParameter, dataContextExpr);
					}
				}

				var body = definedQueryMethod.Body.Transform(parameterMatch, static (parameterMatch, e) =>
				{
					if (e.NodeType == ExpressionType.Parameter &&
						parameterMatch.TryGetValue((ParameterExpression)e, out var newExpression))
					{
						return newExpression;
					}

					return e;
				});

				definedQueryMethod = Expression.Lambda(body, definedQueryMethod.Parameters[0]);
			}

			var shouldAddDefaultIfEmpty = enforceDefault == true;

			if (definedQueryMethod == null)
			{
				var parentParam = Expression.Parameter(parentType, "parent");
				var childParam  = Expression.Parameter(objectType, association.GenerateAlias());

				var parentMembers = GetMemberAccessors(parentType, mappingSchema);
				var parentOriginalMembers = GetMemberAccessors(parentOriginalType, mappingSchema);
				var childMembers = GetMemberAccessors(objectType, mappingSchema);

				Expression? predicate = null;
				for (var i = 0; i < association.ThisKey.Length; i++)
				{
					var parentName   = association.ThisKey[i];
					var parentMember = parentMembers.Find(m => string.Equals(m.MemberInfo.Name, parentName, StringComparison.Ordinal));
					var currentParentParam = (Expression)parentParam;

					if (parentMember == null)
					{
						parentMember = parentOriginalMembers.Find(m => string.Equals(m.MemberInfo.Name, parentName, StringComparison.Ordinal));
						currentParentParam = Expression.Convert(currentParentParam, parentOriginalType);
					}

					if (parentMember == null)
						throw new LinqToDBException($"Association key '{parentName}' not found for type '{parentType}'.");

					var childName = association.OtherKey[i];
					var childMember = childMembers.Find(m => string.Equals(m.MemberInfo.Name, childName, StringComparison.Ordinal));

					if (childMember == null)
						throw new LinqToDBException($"Association key '{childName}' not found for type '{objectType}'.");

					var current = ExpressionBuilder.Equal(builder.MappingSchema,
						Expression.MakeMemberAccess(currentParentParam, parentMember.MemberInfo),
						Expression.MakeMemberAccess(childParam, childMember.MemberInfo));

					predicate = predicate == null ? current : Expression.AndAlso(predicate, current);
				}

				var expressionPredicate = GetPredicate(builder, mappingSchema, association, parentType, objectType);

				if (expressionPredicate != null)
				{
					shouldAddDefaultIfEmpty = shouldAddDefaultIfEmpty || (association.CanBeNull && inline);
					shouldAddCacheCheck     = true;

					var replacedBody = expressionPredicate.GetBody(parentParam, childParam);

					predicate = predicate == null ? replacedBody : Expression.AndAlso(predicate, replacedBody);
				}

				if (predicate == null)
					throw new LinqToDBException("Cannot generate Association predicate");

				if (inline && !shouldAddDefaultIfEmpty)
				{
					var ed = builder.MappingSchema.GetEntityDescriptor(objectType, builder.DataOptions.ConnectionOptions.OnEntityDescriptorCreated);
					if (ed.QueryFilters.Count > 0)
					{
						shouldAddDefaultIfEmpty = true;
						shouldAddCacheCheck     = true;
					}
				}

				var queryParam = Expression.Call(Methods.LinqToDB.GetTable.MakeGenericMethod(objectType), dataContextExpr);

				if (additionalCondition != null)
				{
					predicate = Expression.AndAlso(additionalCondition, predicate);
				}

				var filterLambda = Expression.Lambda(predicate, childParam);
				Expression body  = Expression.Call(Methods.Queryable.Where.MakeGenericMethod(objectType), queryParam,
					Expression.Quote(filterLambda));

				definedQueryMethod = Expression.Lambda(body, parentParam);
			}
			else
			{
				shouldAddDefaultIfEmpty = true;
				var bodyExpression = definedQueryMethod.Body.Unwrap();
				if (bodyExpression.NodeType == ExpressionType.Call)
				{
					var mc = (MethodCallExpression)bodyExpression;
					if (mc.IsSameGenericMethod(DefaultIfEmptyMethods))
						shouldAddDefaultIfEmpty = false;
				}

				if (additionalCondition != null)
				{
					var newBody          = definedQueryMethod.Body;
					var objParam         = Expression.Parameter(objectType);
					var additionalLambda = Expression.Lambda(additionalCondition, objParam);
					if (typeof(IQueryable<>).IsSameOrParentOf(definedQueryMethod.Body.Type))
					{
						newBody = Expression.Call(Methods.Queryable.Where.MakeGenericMethod(objectType),
							newBody,
							Expression.Quote(additionalLambda));
					}
					else
					{
						newBody = Expression.Call(Methods.Enumerable.Where.MakeGenericMethod(objectType),
							newBody,
							additionalLambda);
					}

					definedQueryMethod = Expression.Lambda(newBody, definedQueryMethod.Parameters);
				}

			}

			if (!cacheCheckAdded && shouldAddCacheCheck)
			{
				// here we tell for Expression Comparer to compare optimized Association expressions
				//
				var closureExpr        = definedQueryMethod;
				var hasPredicateMember = !string.IsNullOrEmpty(association.ExpressionPredicate);
				definedQueryMethod = (LambdaExpression)builder.ParametersContext.RegisterDynamicExpressionAccessor(closureExpr, builder.DataContext, mappingSchema, (dc, ms, out isFixed) =>
				{
					var optimizationContext = new ExpressionTreeOptimizationContext(dc);
					var optimizedExpr       = ExpressionBuilder.ExposeExpression(closureExpr, dc, optimizationContext, optimizeConditions : true, compactBinary : true, out var readsState);

					optimizedExpr = optimizedExpr.OptimizeExpression(e =>
					{
						// closureExpr holds what the predicate member captured when the query was built: a constant made of it would
						// stay, where a parameter reads the value from the predicate of the executing context
						if (!optimizationContext.CanBeEvaluatedOnClient(e) || hasPredicateMember && ReadsCapturedValue(e, ms))
							return false;

						readsState |= !ExpressionCacheHelpers.IsFixedValue(e);

						return true;
					});

					isFixed = !readsState;

					return optimizedExpr;
				});
			}

			if (loadWith != null)
			{
				var associationLoadWith = loadWith.MembersToLoad?.Find(x => x.MemberInfo.EqualsTo(association.MemberInfo));

				if (associationLoadWith == null)
				{
					loadWith.MembersToLoad ??= new();
					associationLoadWith = new LoadWithMember(association.MemberInfo);
					loadWith.MembersToLoad.Add(associationLoadWith);
				}

				associationLoadWith.Entity ??= new LoadWithEntity();
				associationLoadWith.Entity.Parent = loadWith;

				var body = definedQueryMethod.Body;

				body = Expression.Call(
					Methods.LinqToDB.LoadWithInternal.MakeGenericMethod(body.Type),
					body,
					Expression.Constant(associationLoadWith.Entity));

				definedQueryMethod = Expression.Lambda(body, definedQueryMethod.Parameters);

				if (associationLoadWith.FilterExpression != null || associationLoadWith.FilterFunc != null)
				{
					body = definedQueryMethod.Body.Unwrap();

					var memberFilter = associationLoadWith.FilterExpression;
					if (memberFilter != null)
					{
						var elementType = EagerLoading.GetEnumerableElementType(memberFilter.Parameters[0].Type,
							builder.MappingSchema);
						var filtered   = Expression.Convert(body, typeof(IEnumerable<>).MakeGenericType(elementType));
						var filterBody = memberFilter.GetBody(filtered);
						body = Expression.Call(
							Methods.Queryable.AsQueryable.MakeGenericMethod(objectType), filterBody);
					}

					var loadWithFunc = associationLoadWith.FilterFunc;

					if (loadWithFunc != null)
					{
						loadWithFunc = loadWithFunc.Unwrap();
						if (loadWithFunc is LambdaExpression lambda)
						{
							body = lambda.GetBody(body);
						}
						else
						{
							var filterDelegate = builder.EvaluateExpression<Delegate>(loadWithFunc) ??
							                     throw new LinqToDBException($"Cannot convert filter function '{loadWithFunc}' to Delegate.");

							var argumentType = filterDelegate.GetType().GetGenericArguments()[0].GetGenericArguments()[0];
							// check for fake argument q => q
							if (argumentType.IsSameOrParentOf(objectType))
							{

								var query    = ExpressionQueryImpl.CreateQuery(objectType, builder.DataContext, body);
								var filtered = filterDelegate.DynamicInvokeExt<IQueryable>(query);
								body = filtered.Expression;
							}
						}
					}

					definedQueryMethod = Expression.Lambda(body, definedQueryMethod.Parameters);
				}
			}

			// Resolve the inheritance root from parentType (parentOriginalType is unreliable here — it may
			// be the associated element type). When the association is declared on a derived TPH type, the
			// join must carry that type's discriminator, otherwise a non-matching row whose FK column holds
			// a value (e.g. a key column declared on the base) would spuriously match. Skipped when the
			// parent rows were already narrowed to this type (e.g. via OfType), to avoid a redundant predicate.
			Type? parentRootType = null;
			if (!parentAlreadyFiltered)
			{
				for (var t = parentType.BaseType; t != null && t != typeof(object); t = t.BaseType)
				{
					if (builder.MappingSchema.GetEntityDescriptor(t, builder.DataOptions.ConnectionOptions.OnEntityDescriptorCreated).InheritanceMapping.Count > 0)
					{
						parentRootType = t;
						break;
					}
				}
			}

			if (parentRootType != null)
			{
				// add discriminator filter — a CLR type may carry several discriminator codes, so OR every
				// code mapped to parentType; filtering to only the first would silently drop rows carrying
				// the other codes from the association. Concrete types are matched exactly (Type == parentType):
				// an association declared on an abstract intermediate carries no discriminator code of its own,
				// so no filter is emitted for it and the join is not narrowed to the intermediate's leaf codes
				// (known limitation).
				var ed = builder.MappingSchema.GetEntityDescriptor(parentRootType, builder.DataOptions.ConnectionOptions.OnEntityDescriptorCreated);
				Expression? discriminatorPredicate = null;
				foreach (var inheritanceMapping in ed.InheritanceMapping)
				{
					if (inheritanceMapping.Type == parentType)
					{
						var codeEquals = ExpressionBuilder.Equal(builder.MappingSchema,
							Expression.MakeMemberAccess(definedQueryMethod.Parameters[0], inheritanceMapping.Discriminator.MemberInfo),
							Expression.Constant(inheritanceMapping.Code));

						discriminatorPredicate = discriminatorPredicate == null
							? codeEquals
							: Expression.OrElse(discriminatorPredicate, codeEquals);
					}
				}

				if (discriminatorPredicate != null)
				{
					var objParam     = Expression.Parameter(objectType, "o");
					var filterLambda = Expression.Lambda(discriminatorPredicate, objParam);

					var body = definedQueryMethod.Body.Unwrap();
					body = Expression.Call(Methods.Queryable.Where.MakeGenericMethod(objectType),
						body, Expression.Quote(filterLambda));
					definedQueryMethod = Expression.Lambda(body, definedQueryMethod.Parameters);

					shouldAddDefaultIfEmpty = true;
				}
			}

			if (enforceDefault == false)
			{
				shouldAddDefaultIfEmpty = false;
			}

			isOptional = shouldAddDefaultIfEmpty;

			var bodyWithModifier = Expression.Call(null, Methods.LinqToDB.ApplyModifierInternal.MakeGenericMethod(objectType), definedQueryMethod.Body, Expression.Constant(modifier));
			definedQueryMethod = Expression.Lambda(bodyWithModifier, definedQueryMethod.Parameters);

			if (inline)
			{
				var body = definedQueryMethod.Body.Unwrap();
				body = Expression.Call(
					(shouldAddDefaultIfEmpty ? Methods.LinqToDB.AssociationOptionalRecord : Methods.LinqToDB.AssociationRecord)
					.MakeGenericMethod(objectType), body);

				definedQueryMethod = Expression.Lambda(body, definedQueryMethod.Parameters);
			}

			definedQueryMethod = (LambdaExpression)builder.ConvertExpressionTree(definedQueryMethod);

			return definedQueryMethod;
		}

		// The member the predicate comes from can capture another value, or return another lambda or none, for another
		// execution. It is asked again when a cached query is looked up, as the member of a query method is.
		static LambdaExpression? GetPredicate(ExpressionBuilder builder, MappingSchema mappingSchema, AssociationDescriptor association, Type parentType, Type objectType)
		{
			if (string.IsNullOrEmpty(association.ExpressionPredicate))
				return association.GetPredicate(parentType, objectType);

			return builder.ParametersContext.RegisterDynamicExpressionAccessor(Expression.Constant(association), builder.DataContext, mappingSchema, (dc, _, out isFixed) =>
			{
				isFixed = false;

				var predicate = association.GetPredicate(parentType, objectType);

				return predicate == null
					? _noPredicate
					: ExpressionBuilder.ExposeExpression(predicate, dc, new ExpressionTreeOptimizationContext(dc), null, optimizeConditions : true, compactBinary : true);
			}) as LambdaExpression;
		}

		static bool ReadsCapturedValue(Expression expression, MappingSchema mappingSchema)
		{
			return expression.Find(mappingSchema, static (ms, e) => e is ConstantExpression constant && ExpressionCacheHelpers.ShouldRemoveConstantFromCache(constant, ms)) != null;
		}

		public static Expression BuildAssociationQuery(ExpressionBuilder builder, ContextRefExpression tableContext,
			AccessorMember onMember, AssociationDescriptor descriptor, Expression? additionalCondition, bool inline, TranslationModifier modifier, LoadWithEntity? loadwith,
			bool parentAlreadyFiltered,
			ref bool? isOptional)
		{
			var elementType     = descriptor.GetElementType();
			var parentExactType = descriptor.GetParentElementType();

			var queryMethod = CreateAssociationQueryLambda(
				builder, tableContext.BuildContext.MappingSchema, onMember, descriptor, elementType /*tableContext.OriginalType*/, parentExactType, elementType,
				additionalCondition,
				inline, isOptional, modifier, loadwith, parentAlreadyFiltered, out isOptional);

			var correctedContext = tableContext.WithType(queryMethod.Parameters[0].Type);

			var body = queryMethod.GetBody(correctedContext);

			return body;
		}

		static List<MemberAccessor> GetMemberAccessors(Type type, MappingSchema mappingSchema)
		{
			var typeAccessor = TypeAccessor.GetAccessor(type);

			var dynamicColumnAccessors = mappingSchema.GetDynamicColumns(type)
				.Select(it => new MemberAccessor(typeAccessor, it, mappingSchema.GetEntityDescriptor(type)));

			return typeAccessor.Members.Concat(dynamicColumnAccessors).ToList();
		}
	}
}
