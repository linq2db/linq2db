using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB.Expressions;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq.Translation;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.Translation
{
	public class AggregateFunctionsMemberTranslatorBase : MemberTranslatorBase
	{
		protected virtual bool IsCountDistinctSupported       => true;
		protected virtual bool IsAggregationDistinctSupported => true;
		protected virtual bool IsFilterSupported              => false;
		// Whether MIN/MAX accept a boolean operand directly. Off by default, because most providers reject it
		// (MAX(bit), max(boolean), ...) - see the fold in TranslateMinMaxSumAverage. Providers whose boolean is
		// an integer accept the aggregate as-is and opt in, so they are not given a redundant CASE.
		protected virtual bool IsMinMaxOverBooleanSupported    => false;

		public AggregateFunctionsMemberTranslatorBase()
		{
			Registration.RegisterMethod((IEnumerable<int> e) => e.Count(),          TranslateCount, isGenericTypeMatch: true);
			Registration.RegisterMethod((IEnumerable<int> e) => e.Count(x => true), TranslateCount, isGenericTypeMatch: true);
			Registration.RegisterMethod((IQueryable<int>  e) => e.Count(),          TranslateCount, isGenericTypeMatch: true);
			Registration.RegisterMethod((IQueryable<int>  e) => e.Count(x => true), TranslateCount, isGenericTypeMatch: true);

			Registration.RegisterMethod((IEnumerable<int> e) => e.LongCount(),          TranslateCount, isGenericTypeMatch: true);
			Registration.RegisterMethod((IEnumerable<int> e) => e.LongCount(x => true), TranslateCount, isGenericTypeMatch: true);
			Registration.RegisterMethod((IQueryable<int>  e) => e.LongCount(),          TranslateCount, isGenericTypeMatch: true);
			Registration.RegisterMethod((IQueryable<int>  e) => e.LongCount(x => true), TranslateCount, isGenericTypeMatch: true);
		}

		protected override Expression? TranslateOverrideHandler(ITranslationContext translationContext, Expression memberExpression, TranslationFlags translationFlags)
		{
			if (memberExpression.NodeType == ExpressionType.Call)
			{
				var translated = TranslateMinMaxSumAverage(translationContext, (MethodCallExpression)memberExpression, translationFlags);
				if (translated != null)
					return translated;
			}

			return base.TranslateOverrideHandler(translationContext, memberExpression, translationFlags);
		}

		protected Expression? TranslateCount(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (translationContext.CanBeEvaluatedOnClient(methodCall))
				return null;

			var builder = new AggregateFunctionBuilder()
				.ConfigureAggregate(c => c
					.HasSequenceIndex(0)
					.AllowFilter()
					.AllowDistinct(IsCountDistinctSupported)
					.HasFilterLambda(methodCall.Arguments.Count > 1 ? 1 : null)
					.HasValue(false)
					.OnBuildFunction(composer =>
					{
						var info = composer.BuildInfo;

						if (info.SelectQuery == null)
							return;

						if (!info.IsGroupBy)
						{
							if (methodCall.Arguments.Count > 1)
							{
								// Translate Count with predicate in non-aggregate query to Where + Count

								var lambda           = methodCall.Arguments[1].UnwrapLambda();
								var genericArguments = methodCall.Method.GetGenericArguments();
								var whereCall        = Expression.Call(typeof(Enumerable), nameof(Enumerable.Where), genericArguments, methodCall.Arguments[0], lambda);
								var countCall        = Expression.Call(typeof(Enumerable), methodCall.Method.Name,   genericArguments, whereCall);

								composer.SetFallback(c => c
									.AllowFilter(false)
									.HasFilterLambda(null)
									.FallbackExpression(countCall)
								);

								return;
							}

							if (info.FilterCondition != null)
							{
								composer.SetFallback(c => c
									.AllowFilter(false)
								);

								return;
							}
						}

						var factory   = info.Factory;
						var resultType = factory.GetDbDataType(methodCall.Method.ReturnType);

						SqlSearchCondition? filterCondition = null;
						ISqlExpression      argumentValue;

						if (info.IsDistinct)
						{
							if (info.ValueExpression == null)
							{
								return;
							}

							if (!composer.Translator.TranslateExpression(info.ValueExpression, out var value, out var error))
							{
								composer.SetError(error);
								return;
							}

							var valueType = factory.GetDbDataType(value);

							if (info is { FilterCondition.IsTrue: false })
							{
								if (IsFilterSupported)
								{
									filterCondition = info.FilterCondition;
									argumentValue   = value;
								}
								else
									argumentValue = factory.Condition(info.FilterCondition, value, factory.Null(valueType));
							}
							else
							{
								argumentValue = value;
							}
						}
						else
						{
							if (info is { FilterCondition.IsTrue: false })
							{
								if (IsFilterSupported)
								{
									filterCondition = info.FilterCondition;
									argumentValue   = factory.Fragment("*", factory.Value(info.SelectQuery.SourceID));
								}
								else
									argumentValue = factory.Condition(info.FilterCondition, factory.Value(resultType, 1), factory.Null(resultType));
							}
							else
							{
								argumentValue = factory.Fragment("*", factory.Value(info.SelectQuery.SourceID));
							}
						}

						var aggregateModifier = info.IsDistinct ? Sql.AggregateModifier.Distinct : Sql.AggregateModifier.None;

							var fn = factory.Function(resultType, "COUNT",
								[new SqlFunctionArgument(argumentValue, modifier : aggregateModifier)],
								[true, true],
								canBeNullInAggregationQuery: false,
								isAggregate : true,
								filter: filterCondition,
								canBeAffectedByOrderBy : false
							);

						composer.SetResult(fn);
					}));

			return builder.Build(translationContext, methodCall);
		}

		static TValue CheckNullValue<TValue>(TValue? maybeNull, string context)
			where TValue : struct
		{
			if (maybeNull is null)
			{
				throw new InvalidOperationException(
					$"Function {context} returns non-nullable value, but result is NULL. Use nullable version of the function instead."
				);
			}

			return maybeNull.Value;
		}

		Expression GenerateNullCheckIfNeeded(Expression expression, string methodName)
		{
			// in LINQ Min, Max, Avg aggregates throw exception on empty set(so Sum and Count are exceptions which return 0)

			if (expression.Type.IsNullableOrReferenceType)
				return expression;
			
			var checkExpression = expression.EnsureNullable();

			expression = Expression.Call(
				typeof(AggregateFunctionsMemberTranslatorBase),
				nameof(CheckNullValue),
				[expression.Type],
				checkExpression,
				Expression.Constant(methodName)
			);

			return expression;
		}

		protected virtual Expression? TranslateMinMaxSumAverage(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			// On .NET 11 `new[] { ... }.Max()` binds to MemoryExtensions over an implicit ReadOnlySpan
			// conversion instead of Enumerable - the move .NET 10 already made for Contains, which
			// ExpressionBuildVisitor unwraps the same way. Only Min and Max moved; Sum, Average and Count
			// still bind to Enumerable.
			if (methodCall is
				{
					Method   : { DeclaringType.IsMemoryExtensionsType: true, IsGenericMethod: true, Name: nameof(Enumerable.Min) or nameof(Enumerable.Max) },
					Arguments:
					[
						MethodCallExpression
						{
							Method.Name: "op_Implicit",
							Type.Name  : "ReadOnlySpan`1" or "Span`1",
							Arguments  : [var spanSource],
						}
					],
				})
			{
				methodCall = Expression.Call(
					typeof(Enumerable),
					methodCall.Method.Name,
					methodCall.Method.GetGenericArguments(),
					spanSource.UnwrapConvertToSelf()!);
			}

			if (methodCall.Method.DeclaringType != typeof(Queryable) && methodCall.Method.DeclaringType != typeof(Enumerable))
				return null;

			if (translationContext.CanBeEvaluatedOnClient(methodCall))
				return null;

			var methodName = methodCall.Method.Name;
			if (methodName is not (
					nameof(Enumerable.Min)
					or nameof(Enumerable.Max)
					or nameof(Enumerable.Average)
					or nameof(Enumerable.Sum)
				))
			{
				return null;
			}

			var builder = new AggregateFunctionBuilder()
				.ConfigureAggregate(c => c
					.HasSequenceIndex(0)
					.AllowFilter()
					.AllowDistinct(IsAggregationDistinctSupported)
					.HasValue(false)
					.OnBuildFunction(composer =>
					{
						var info = composer.BuildInfo;

						if (info.SelectQuery == null)
							return;

						var factory = info.Factory;

						SqlSearchCondition? filterCondition = null;
						ISqlExpression      argumentValue;

						if (info.ValueExpression == null)
						{
							return;
						}

						if (!info.IsGroupBy)
						{
							if (info.FilterCondition != null)
							{
								composer.SetFallback(c => c
									.AllowFilter(false)
								);

								return;
							}
						}

						ISqlExpression? value;

						if (methodCall.Arguments.Count > 1)
						{
							if (!composer.AggregationContext.TranslateLambdaExpression(methodCall.Arguments[1].UnwrapLambda(), out value, out var error))
							{
								composer.SetError(error);
								return;
							}

							if (info.IsDistinct)
							{
								if (!composer.Translator.TranslateExpression(info.ValueExpression, out var checkValue, out var checkError)
									|| !value.Equals(checkValue, SqlQuery.SqlExtensions.DefaultComparer))
								{
									composer.SetFallback(c => c.AllowDistinct(false));
									return;
								}
							}
						}
						else
						{
							if (!composer.Translator.TranslateExpression(info.ValueExpression, out value, out var error))
							{
								composer.SetError(error);
								return;
							}
						}

						var valueType  = factory.GetDbDataType(value);
						var resultType = factory.GetDbDataType(methodCall.Method.ReturnType);
						var hasFilter  = false;

						if (info is { FilterCondition.IsTrue: false })
						{
							hasFilter = true;
							if (IsFilterSupported)
							{
								filterCondition = info.FilterCondition;
								argumentValue   = value;
							}
							else
							{
								argumentValue = factory.Condition(info.FilterCondition, value, factory.Null(valueType));
							}
						}
						else
						{
							argumentValue = value;
						}

						var aggregateModifier = info.IsDistinct ? Sql.AggregateModifier.Distinct : Sql.AggregateModifier.None;

						var functionName = methodName switch
						{
							nameof(Enumerable.Average) => "AVG",
							nameof(Enumerable.Sum)     => "SUM",
							nameof(Enumerable.Min)     => "MIN",
							_                          => "MAX",
						};

						if (!info.IsGroupBy && argumentValue.SystemType?.IsNullableOrReferenceType == false && functionName is "AVG" or "MIN" or "MAX")
						{
							// LINQ throws InvalidOperationException for Min/Max/Avg on empty: register
							// a runtime C# check (CheckNullValue) that wraps the materialized read.
							composer.SetMaterializationCheck(p => GenerateNullCheckIfNeeded(p, methodName));
						}

						// Register a SQL-side rewriter for non-nullable SUM. AggregateExecuteContext
						// invokes this AFTER UpdateNesting lifts the inner SUM to a parent-side column
						// reference. The bare SUM stays in the inner SQL tree during provider validation
						// /optimization (so ClickHouse can still reject correlated subqueries) and
						// DefaultIfEmpty's CASE-injection on the SUM argument is unaffected. The lifted
						// reference is wrapped with COALESCE(<ref>, default).
						// Gate on the method *result* type, not just the argument: a nullable-projected
						// Sum (e.g. Sum(x => (decimal?)x)) summing a non-nullable column has a non-nullable
						// argument but a nullable result, so the C# value legitimately allows NULL and needs
						// no guard. Wrapping it built COALESCE(<ref>, NULL) (DefaultValue of a nullable type is
						// null) — a no-op everywhere except providers that fold COALESCE without stripping NULL
						// operands (Informix → Nvl(x, NULL), issue #5531).
						if (!info.IsGroupBy
							&& argumentValue.SystemType?.IsNullableOrReferenceType == false
							&& resultType.SystemType?.IsNullableOrReferenceType    == false
							&& functionName is "SUM")
						{
							var defaultValue = DefaultValue.GetValue(resultType.SystemType);
							var defaultSql   = factory.Value(resultType, defaultValue!);
							composer.SetSqlRewriter(ph => ph.WithSql(factory.Coalesce(ph.Sql, defaultSql)));
						}

						var canBeNull = info is { IsGroupBy: true, IsEmptyGroupBy: false } && !hasFilter ? (bool?)null : true;

						// MIN/MAX over a boolean is invalid well beyond the SupportsBooleanType == false set
						// (MAX(bit), max(boolean), ...), so the flag is folded into 1/0 and the function typed as
						// int. Done here, where the function's semantics are known, rather than late in the
						// convert visitor: the argument then reaches SqlExpressionConvertVisitor as a value
						// expression, so the generic boolean-argument wrapping has nothing left to fold and the
						// two mechanisms cannot interfere.
						//
						// Providers that accept the aggregate over a boolean opt out via
						// IsMinMaxOverBooleanSupported, so they keep the bare operand instead of a redundant CASE.
						//
						var functionType = resultType;

						if (!IsMinMaxOverBooleanSupported && functionName is "MIN" or "MAX" && resultType.SystemType?.ToUnderlying() == typeof(bool))
						{
							var isNullable = resultType.SystemType.IsNullableOrReferenceType;

							functionType = factory.GetDbDataType(isNullable ? typeof(int?) : typeof(int));

							if (argumentValue is ISqlPredicate predicate)
							{
								argumentValue = factory.Condition(predicate, factory.Value(functionType, 1), factory.Value(functionType, 0));
							}
							else
							{
								var flag = factory.Condition(new SqlPredicate.Expr(argumentValue), factory.Value(functionType, 1), factory.Value(functionType, 0));

								// A NULL operand must stay NULL, so that MIN/MAX skip it as they do for any other type:
								// folded into 0 it would win MIN against a true and decide MAX of a group with no value.
								// The IS NULL test is dropped again when the operand cannot be NULL.
								argumentValue = isNullable
									? factory.Condition(factory.IsNull(argumentValue), factory.Null(functionType), flag)
									: flag;
							}
						}

						var fn = factory.Function(functionType, functionName,
							[new SqlFunctionArgument(argumentValue, modifier : aggregateModifier)],
							[true, true],
							canBeNull: canBeNull,
							isAggregate : true,
							filter: filterCondition,
							canBeAffectedByOrderBy : false,
							// MIN and MAX return a row's value unchanged, so the argument's column describes the
							// result completely. SUM answers in the same terms but can outgrow the width that column
							// is declared with. AVG is neither, and COUNT is built elsewhere. Resolved through the
							// shared map because a window function builds these same names on the other surface.
							argumentDomain : SqlArgumentDomains.ForAggregate(functionName)
						);

						composer.SetResult(fn);
					})
				);

			return builder.Build(translationContext, methodCall);
		}

	}
}
