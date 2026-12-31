using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB.Expressions;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

namespace LinqToDB.Linq.Translation
{
	/// <summary>
	///     Fluent builder to configure aggregate/"plain" aggregation translation using existing BuildAggregationFunction
	///     pipeline.
	/// </summary>
	public sealed class AggregateFunctionBuilder
	{
		readonly ModeConfig _aggregate = new();
		readonly ModeConfig _plain     = new();

		// Set inside Combine when it returns Skipped(); read by Build to distinguish
		// "lenient bail-out — propagate null up" from "framework couldn't extract the array
		// elements; try aggregate mode". Per-Build invocation, reset at the top of Build.
		bool _skipped;

		// Set by Combine when a value of an inline list has no SQL. The aggregate mode takes the same values.
		bool _isListRefused;

		public AggregateFunctionBuilder ConfigureAggregate(Action<AggregateModeBuilder> configAction)
		{
			configAction(new AggregateModeBuilder(_aggregate));
			return this;
		}

		public AggregateFunctionBuilder ConfigurePlain(Action<AggregateModeBuilder> configAction)
		{
			configAction(new AggregateModeBuilder(_plain));
			return this;
		}

		/// <summary>
		/// Builds the aggregate translation. <paramref name="isExpression"/> tells the builder
		/// whether the surrounding visitor is in <see cref="TranslationFlags.Expression"/> mode
		/// (lenient, partial-translation OK) or strict-Sql mode. Combined with
		/// <see cref="ModeConfig.IsServerSideOnly"/> on the per-aggregate config: when both
		/// `!IsServerSideOnly` and <paramref name="isExpression"/> hold, a translation failure
		/// of any argument / item / value expression makes <c>Build</c> return <see langword="null"/>
		/// (so the dispatch chain can cascade to the partial-translation fallback). Otherwise,
		/// failures bubble as <see cref="SqlErrorExpression"/> the same way as before.
		/// </summary>
		public Expression? Build(ITranslationContext ctx, MethodCallExpression functionCall, bool isExpression = false)
		{
			_skipped       = false;
			_isListRefused = false;

			if (_plain.BuildAction != null)
			{
				if (_plain.SequenceIndex == null)
				{
					throw new InvalidOperationException("Sequence index must be specified for plain mode when aggregate mode is configured.");
				}

				var arrayResult = ctx.BuildArrayAggregationFunction(
					_plain.SequenceIndex.Value,
					functionCall,
					_plain.ToAllowedOps(),
					agg => Combine(ctx, agg, functionCall, _plain, _plain.SequenceIndex.Value, true, isExpression));

				if (arrayResult is SqlPlaceholderExpression || _isListRefused)
				{
					return arrayResult;
				}

				if (_skipped)
				{
					// Combine declined to translate (lenient bail-out for partial-translation
					// callers). Propagate null directly so the dispatch chain cascades to the
					// surrounding partial-translation fallback. Don't try the aggregate path
					// after a Skipped from plain mode — the same operands would just trigger
					// the same bail-out.
					return null;
				}
			}

			if (_aggregate.BuildAction != null)
			{
				if (_aggregate.SequenceIndex == null)
				{
					throw new InvalidOperationException("Sequence index must be specified for aggregate mode.");
				}

				_skipped = false;
				var result = ctx.BuildAggregationFunction(
					_aggregate.SequenceIndex.Value,
					functionCall,
					_aggregate.ToAllowedOps(),
					agg => Combine(ctx, agg, functionCall, _aggregate, _aggregate.SequenceIndex.Value, false, isExpression));

				if (_skipped)
					return null;

				return result;
			}

			return null;
		}

		private BuildAggregationFunctionResult Combine(
			ITranslationContext  ctx,
			IAggregationContext  raw,
			MethodCallExpression functionCall,
			ModeConfig           config,
			int                  sequenceExpressionIndex,
			bool                 plainMode,
			bool                 isExpression)
		{
			var factory = ctx.ExpressionFactory;

			var translatedArgs = new ISqlExpression?[config.ArgumentIndexes.Length];
			for (var i = 0; i < config.ArgumentIndexes.Length; i++)
			{
				var argIndex = config.ArgumentIndexes[i];
				if (argIndex < 0 || argIndex >= functionCall.Arguments.Count)
				{
					return BuildAggregationFunctionResult.Error(ctx.CreateErrorExpression(functionCall, $"Argument index {argIndex.ToString(CultureInfo.InvariantCulture)} out of range", functionCall.Type));
				}

				var argExpr = functionCall.Arguments[argIndex];
				if (!raw.TranslateExpression(argExpr, out var argSql, out var argErr))
				{
					if (!config.IsServerSideOnly && isExpression)
					{
						_skipped = true;
						return BuildAggregationFunctionResult.Skipped();
					}

					_isListRefused = plainMode;

					return BuildAggregationFunctionResult.Error(argErr);
				}

				translatedArgs[i] = argSql!;
			}

			ISqlExpression? valueSql = null;
			if (raw.ValueExpression != null && config.HasValue)
			{
				var valueExpr = raw.ValueExpression;
				if (config.ValueTransform != null)
					valueExpr = config.ValueTransform(valueExpr);

				if (!raw.TranslateExpression(valueExpr, out valueSql, out var vErr))
				{
					if (!config.IsServerSideOnly && isExpression)
					{
						_skipped = true;
						return BuildAggregationFunctionResult.Skipped();
					}

					return BuildAggregationFunctionResult.Error(vErr);
				}
			}

			var itemsSql = Array.Empty<ISqlExpression>();
			if (plainMode && raw.Items != null)
			{
				itemsSql = new ISqlExpression[raw.Items.Length];
				for (var i = 0; i < raw.Items.Length; i++)
				{
					var itemExpr = raw.Items[i];
					if (config.ItemTransform != null)
						itemExpr = config.ItemTransform(itemExpr);

					if (!raw.TranslateExpression(itemExpr, out var itemSql, out var itemErr))
					{
						if (!config.IsServerSideOnly && isExpression)
						{
							_skipped = true;
							return BuildAggregationFunctionResult.Skipped();
						}

						_isListRefused = true;

						return BuildAggregationFunctionResult.Error(itemErr);
					}

					itemsSql[i] = itemSql!;
				}
			}

			var orderNullability = NullabilityContext.GetContext(raw.SelectQuery);

			var orderSql = new (ISqlExpression expr, bool desc, Sql.NullsPosition nulls)[raw.OrderBy.Length];
			for (var i = 0; i < raw.OrderBy.Length; i++)
			{
				var obInfo = raw.OrderBy[i];
				if (!raw.TranslateExpression(obInfo.Expr, out var obSql, out var obErr))
				{
					return BuildAggregationFunctionResult.Error(obErr);
				}

				// NULLS positioning is a no-op for an ordering key that cannot be null — drop it (SQL-level check).
				var nulls = obInfo.Nulls != Sql.NullsPosition.None && obSql!.CanBeNullable(orderNullability)
					? obInfo.Nulls
					: Sql.NullsPosition.None;

				orderSql[i] = (obSql!, obInfo.IsDescending, nulls);
			}

			SqlSearchCondition? filterSql         = null;
			List<Expression>?   filterExpressions = null;
			var                 isNullFiltered    = false;

			if (raw.FilterExpressions != null)
			{
				if (raw is { Items: not null, ValueParameter: not null })
				{
					filterExpressions = new List<Expression>(raw.FilterExpressions.Length);
					filterExpressions.AddRange(raw.FilterExpressions);
					var alreadySpottedNullCheck = false;

					if (config.AllowNotNullCheckMode != null)
					{
						for (int i = 0; i < filterExpressions.Count; i++)
						{
							var expr = filterExpressions[i];
							if (expr.NodeType == ExpressionType.Equal)
								continue;

							var binary = (BinaryExpression)expr;

							if ((binary.Left == raw.ValueParameter && binary.Right.IsNullValue) || (binary.Right == raw.ValueParameter && binary.Left.IsNullValue))
							{
								if (alreadySpottedNullCheck || config.AllowNotNullCheckMode == true)
								{
									filterExpressions.RemoveAt(i);
									isNullFiltered = true;
									i++;
								}

								alreadySpottedNullCheck = true;
							}
						}

						if (filterExpressions.Count == 0)
						{
							filterExpressions = null;
						}
					}
				}
				else
				{
					var filterCondition = raw.FilterExpressions.Aggregate(Expression.AndAlso);

					if (!raw.TranslateExpression(filterCondition, out var filterExprSql, out var fErr))
					{
						return BuildAggregationFunctionResult.Error(fErr);
					}

					filterSql = filterExprSql as SqlSearchCondition ?? new SqlSearchCondition().Add(new SqlPredicate.Expr(filterExprSql!));
				}
			}

			if (config.FilterLambdaIndex != null)
			{
				var lambdaIndex  = config.FilterLambdaIndex.Value;
				var filterLambda = functionCall.Arguments[lambdaIndex].UnwrapLambda();

				if (!raw.TranslateLambdaExpression(filterLambda, out var filterExprSql, out var error))
				{
					return BuildAggregationFunctionResult.Error(error);
				}

				filterSql ??= new SqlSearchCondition();

				if (filterExprSql is not ISqlPredicate predicate)
				{
					predicate = new SqlPredicate.Expr(filterExprSql);
				}

				filterSql.Predicates.Add(predicate);
			}

			if (filterSql != null && valueSql != null && config.AllowNotNullCheckMode.HasValue && filterSql is { IsAnd: true })
			{
				var isNotNull = filterSql.Predicates.Find(p => p is SqlPredicate.IsNull { IsNot: true } isNull && isNull.Expr1.Equals(valueSql));
				if (isNotNull != null)
				{
					isNullFiltered = true;
					if (config.AllowNotNullCheckMode.Value)
					{
						filterSql.Predicates.Remove(isNotNull);
						if (filterSql.Predicates.Count == 0)
						{
							filterSql = null;
						}
					}
				}
			}

			var info = new AggregateBuildInfo(
				factory,
				valueSql,
				raw.ValueExpression,
				itemsSql,
				filterSql,
				raw.SelectQuery,
				filterExpressions,
				raw.ValueParameter,
				orderSql,
				translatedArgs,
				raw.IsGroupBy,
				raw.IsEmptyGroupBy,
				raw.IsDistinct,
				isNullFiltered,
				plainMode
			);

			var composer = new AggregateComposer(factory, info, raw);
			config.BuildAction?.Invoke(composer);

			if (composer.Error != null)
			{
				return BuildAggregationFunctionResult.Error(composer.Error);
			}

			if (composer.Fallback != null)
			{
				var fallbackConfig = config.Clone();
				fallbackConfig.FallbackExpression = null;

				var fallbackBuilder = new AggregateFallbackModeBuilder(fallbackConfig);
				composer.Fallback(fallbackBuilder);

				var newCall = fallbackConfig.FallbackExpression ?? functionCall;

				var fallbackResult = ctx.BuildAggregationFunction(
					sequenceExpressionIndex,
					newCall,
					fallbackConfig.ToAllowedOps(),
					agg => Combine(ctx, agg, functionCall, fallbackConfig, sequenceExpressionIndex, true, isExpression));

				return fallbackResult switch
				{
					SqlPlaceholderExpression placeholder =>
						BuildAggregationFunctionResult.FromSqlExpression(placeholder.Sql),

					SqlAggregateLifterExpression { InnerExpression: SqlPlaceholderExpression liftedPlaceholder } lifterExpression =>
						BuildAggregationFunctionResult.FromSqlExpression(liftedPlaceholder.Sql, lifterExpression.MaterializationCheck, lifterExpression.SqlRewriter),

					SqlErrorExpression errorExpression =>
						BuildAggregationFunctionResult.Error(errorExpression),

					_ => BuildAggregationFunctionResult.FromFallback(fallbackResult),
				};
			}

			if (composer.Result == null)
				return BuildAggregationFunctionResult.Error(ctx.CreateErrorExpression(functionCall, "Aggregate builder produced no result", functionCall.Type));

			return BuildAggregationFunctionResult.FromSqlExpression(composer.Result, composer.MaterializationCheck, composer.SqlRewriter);
		}

		public sealed class ModeConfig
		{
			public bool        AllowDistinctFlag     { get; set; }
			public bool        AllowFilterFlag       { get; set; }
			public bool?       AllowNotNullCheckMode { get; set; }
			public bool        AllowOrderByFlag      { get; set; }
			public int[]       ArgumentIndexes       { get; set; } = Array.Empty<int>();
			public bool        HasValue              { get; set; } = true;
			public int?        SequenceIndex         { get; set; }
			public int?        FilterLambdaIndex     { get; set; }
			public Expression? FallbackExpression    { get; set; }

			/// <summary>
			/// When <see langword="false"/> (default), allows <see cref="AggregateFunctionBuilder.Build"/>
			/// to bail out gracefully (return <see langword="null"/>) on a translation failure
			/// of any argument / item / value expression — but only when the caller passed
			/// <c>isExpression: true</c> to <c>Build</c>. Set to <see langword="true"/> for strict
			/// server-side-only aggregates that must error rather than fall through to a
			/// partial-translation cascade.
			/// </summary>
			public bool IsServerSideOnly { get; set; }

			/// <summary>Plain-mode hook: rewrite each unpacked item LINQ-expression before SQL translation.</summary>
			public Func<Expression, Expression>? ItemTransform  { get; set; }

			/// <summary>Aggregate-mode hook: rewrite the per-row value LINQ-expression before SQL translation.</summary>
			public Func<Expression, Expression>? ValueTransform { get; set; }

			public Action<AggregateComposer>? BuildAction  { get; set; }

			internal ITranslationContext.AllowedAggregationOperators ToAllowedOps()
			{
				var ops = ITranslationContext.AllowedAggregationOperators.None;
				if (AllowOrderByFlag)
				{
					ops |= ITranslationContext.AllowedAggregationOperators.OrderBy;
				}

				if (AllowFilterFlag)
				{
					ops |= ITranslationContext.AllowedAggregationOperators.Filter;
				}

				if (AllowDistinctFlag)
				{
					ops |= ITranslationContext.AllowedAggregationOperators.Distinct;
				}

				return ops;
			}

			/// <summary>
			/// Creates a shallow copy of current configuration.
			/// Arrays are cloned, delegates are referenced.
			/// </summary>
			public ModeConfig Clone()
			{
				return new ModeConfig
				{
					AllowDistinctFlag     = AllowDistinctFlag,
					AllowFilterFlag       = AllowFilterFlag,
					AllowNotNullCheckMode = AllowNotNullCheckMode,
					AllowOrderByFlag      = AllowOrderByFlag,
					ArgumentIndexes       = ArgumentIndexes.Length == 0 ? Array.Empty<int>() : (int[])ArgumentIndexes.Clone(),
					BuildAction           = BuildAction,
					HasValue              = HasValue,
					FilterLambdaIndex     = FilterLambdaIndex,
					SequenceIndex         = SequenceIndex,
					FallbackExpression    = FallbackExpression,
					IsServerSideOnly      = IsServerSideOnly,
					ItemTransform         = ItemTransform,
					ValueTransform        = ValueTransform,
				};
			}
		}

		public class AggregateModeBuilderBase<TFinalBuilder>
		where TFinalBuilder : AggregateModeBuilderBase<TFinalBuilder>
		{
			protected readonly ModeConfig Config;
			internal AggregateModeBuilderBase(ModeConfig config) => Config = config;

			public TFinalBuilder AllowOrderBy(bool allow = true)
			{
				Config.AllowOrderByFlag = allow;
				return (TFinalBuilder)this;
			}

			public TFinalBuilder AllowFilter(bool allow = true)
			{
				Config.AllowFilterFlag = allow;
				return (TFinalBuilder)this;
			}

			public TFinalBuilder AllowDistinct(bool allow = true)
			{
				Config.AllowDistinctFlag = allow;
				return (TFinalBuilder)this;
			}

			public TFinalBuilder AllowNotNullCheck(bool? removeFromFilter)
			{
				Config.AllowNotNullCheckMode = removeFromFilter;
				return (TFinalBuilder)this;
			}

			public TFinalBuilder HasValue(bool hasValue = true)
			{
				Config.HasValue = hasValue;
				return (TFinalBuilder)this;
			}

			public TFinalBuilder HasFilterLambda(int? argumentIndex)
			{
				Config.FilterLambdaIndex = argumentIndex;
				return (TFinalBuilder)this;
			}
			
			public TFinalBuilder HasSequenceIndex(int? argumentIndex)
			{
				Config.SequenceIndex = argumentIndex;
				return (TFinalBuilder)this;
			}
		}

		public sealed class AggregateFallbackModeBuilder : AggregateModeBuilderBase<AggregateFallbackModeBuilder>
		{
			internal AggregateFallbackModeBuilder(ModeConfig config) : base(config)
			{
			}

			public void FallbackExpression(Expression? fallbackExpression)
			{
				Config.FallbackExpression = fallbackExpression;
			}
		}

		public sealed class AggregateModeBuilder : AggregateModeBuilderBase<AggregateModeBuilder>
		{
			internal AggregateModeBuilder(ModeConfig config) : base(config)
			{
			}

			public AggregateModeBuilder TranslateArguments(params int[] indexes)
			{
				Config.ArgumentIndexes = indexes;
				return this;
			}

			public AggregateModeBuilder OnBuildFunction(Action<AggregateComposer> build)
			{
				Config.BuildAction = build;
				return this;
			}

			/// <summary>
			/// Opt in to strict server-side translation. When called with <see langword="true"/>
			/// the aggregate raises an error expression on a translation failure regardless of the
			/// caller's <c>isExpression</c> flag. Default <see langword="false"/> = lenient: when
			/// the caller passes <c>isExpression: true</c> to <see cref="AggregateFunctionBuilder.Build"/>
			/// (the surrounding visitor is willing to partition the projection for client-side
			/// evaluation), the aggregate returns <see langword="null"/> instead of an error and
			/// the dispatch chain cascades to the partial-translation fallback. Use the strict
			/// opt-in for aggregates without a viable C# / BCL fallback body.
			/// </summary>
			public AggregateModeBuilder IsServerSideOnly(bool isServerSideOnly)
			{
				Config.IsServerSideOnly = isServerSideOnly;
				return this;
			}

			/// <summary>
			/// Plain mode only: transform each unpacked item LINQ-expression before SQL translation.
			/// Use to rewrite e.g. <c>(object)guid</c> args into <c>guid.ToString()</c> calls so they
			/// reach the type-specific translator instead of falling through to <c>CAST AS VarChar</c>.
			/// No-op in aggregate mode (the per-row column expression goes through <see cref="TransformValue"/>).
			/// </summary>
			public AggregateModeBuilder TransformItems(Func<Expression, Expression> transformer)
			{
				Config.ItemTransform = transformer;
				return this;
			}

			/// <summary>
			/// Aggregate mode only: transform the per-row value LINQ-expression before SQL translation.
			/// Same purpose as <see cref="TransformItems"/> but for the column expression of an
			/// aggregate-over-grouping (e.g. <c>g.Select(x =&gt; x.GuidCol)</c> rewritten to
			/// <c>g.Select(x =&gt; x.GuidCol.ToString())</c>).
			/// </summary>
			public AggregateModeBuilder TransformValue(Func<Expression, Expression> transformer)
			{
				Config.ValueTransform = transformer;
				return this;
			}
		}

		public sealed record AggregateBuildInfo(
			ISqlExpressionFactory                                       Factory,
			ISqlExpression?                                             Value,
			Expression?                                                 ValueExpression,
			ISqlExpression[]                                            Values,
			SqlSearchCondition?                                         FilterCondition,
			SelectQuery?                                                SelectQuery,
			IReadOnlyList<Expression>?                                  FilterExpressions,
			ParameterExpression?                                        ValueParameter,
			(ISqlExpression expr, bool desc, Sql.NullsPosition nulls)[] OrderBySql,
			ISqlExpression?[]                                           Arguments,
			bool                                                        IsGroupBy,
			bool                                                        IsEmptyGroupBy,
			bool                                                        IsDistinct,
			bool                                                        IsNullFiltered,
			bool                                                        PlainMode)
		{
			public ISqlExpression? Argument(int index) => index >= 0 && index < Arguments.Length ? Arguments[index] : null;
		}

		public sealed class AggregateComposer
		{
			public AggregateComposer(ISqlExpressionFactory factory, AggregateBuildInfo buildInfo, IAggregationContext aggregationContext)
			{
				Factory            = factory;
				BuildInfo          = buildInfo;
				AggregationContext = aggregationContext;
			}

			public ISqlExpression?                                            Result               { get; private set; }
			public SqlErrorExpression?                                        Error                { get; private set; }
			public Func<Expression, Expression>?                              MaterializationCheck { get; private set; }
			public Func<SqlPlaceholderExpression, SqlPlaceholderExpression>?  SqlRewriter          { get; private set; }
			public ISqlExpressionFactory                                      Factory              { get; }
			public AggregateBuildInfo                                         BuildInfo            { get; }
			public ISqlExpressionTranslator                                   Translator           => AggregationContext;
			public IAggregationContext                                        AggregationContext   { get; }
			public Action<AggregateFallbackModeBuilder>?                      Fallback             { get; private set; }

			public void SetResult(ISqlExpression    sql)   => Result = sql;
			public void SetError(SqlErrorExpression error) => Error  = error;

			/// <summary>
			/// Register a runtime C# check (e.g. <c>CheckNullValue</c>) that wraps the materialized
			/// aggregate read. Used by non-nullable Min/Max/Avg, which throw on empty input per LINQ.
			/// Invoked by <c>AggregateExecuteContext.MakeExpression</c> when materializing.
			/// The returned expression must evaluate to the value it is given, or throw: <c>Distinct()</c>
			/// takes it for that value.
			/// </summary>
			public void SetMaterializationCheck(Func<Expression, Expression> check) => MaterializationCheck = check;

			/// <summary>
			/// Register a SQL-side rewrite that runs at OUTER APPLY lift time, after
			/// <c>UpdateNesting</c> has promoted the inner aggregate to a parent-side column reference
			/// — or eagerly at construction for grouped aggregates. Used by non-nullable Sum /
			/// StringJoin family to wrap the lifted reference with <c>COALESCE(&lt;ref&gt;, default)</c>.
			/// The bare aggregate stays in the inner SQL tree during provider validation/optimization.
			/// </summary>
			public void SetSqlRewriter(Func<SqlPlaceholderExpression, SqlPlaceholderExpression> rewriter) => SqlRewriter = rewriter;

			public void SetFallback(Action<AggregateFallbackModeBuilder> fallback)
			{
				Fallback = fallback;
			}

			public bool GetFilteredToNullValues([NotNullWhen(true)] out ICollection<ISqlExpression>? values, [NotNullWhen(false)] out SqlErrorExpression? error)
			{
				return GetFilteredValues((expression, predicate) => Factory.Condition(predicate, expression, Factory.Null(Factory.GetDbDataType(expression))), out values, out error);
			}

			private bool GetFilteredValues(Func<ISqlExpression, ISqlPredicate, ISqlExpression> decorator, [NotNullWhen(true)] out ICollection<ISqlExpression>? values, [NotNullWhen(false)] out SqlErrorExpression? error)
			{
				values = null;
				error  = null;

				if (BuildInfo.ValueParameter == null)
				{
					throw new InvalidOperationException("Parameter expression is required for filtering.");
				}

				if (BuildInfo.Values.Length == 0)
				{
					error = new SqlErrorExpression("No translated array values", typeof(void));
					return false;
				}

				if (BuildInfo.FilterExpressions is null or [])
				{
					values = BuildInfo.Values;
					return true;
				}

				var resultValues = new List<ISqlExpression>(BuildInfo.Values.Length);

				foreach (var val in BuildInfo.Values)
				{
					SqlSearchCondition searchCondition = new();

					foreach (var filterExpr in BuildInfo.FilterExpressions)
					{
						var placeholder  = new SqlPlaceholderExpression(BuildInfo.SelectQuery, val, filterExpr, convertType: BuildInfo.ValueParameter.Type);
						var replacedExpr = filterExpr.Replace(BuildInfo.ValueParameter, placeholder);

						if (!Translator.TranslateExpression(replacedExpr, out var filterSql, out var filterErr))
						{
							error = filterErr;
							return false;
						}

						searchCondition.Predicates.Add((ISqlPredicate)filterSql);
					}

					var decoratedValue = decorator(val, searchCondition);
					resultValues.Add(decoratedValue);
				}

				values = resultValues;
				return true;
			}
		}
	}
}
