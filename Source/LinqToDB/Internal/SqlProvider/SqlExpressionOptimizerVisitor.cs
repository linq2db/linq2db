using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;

using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Internal.SqlQuery.Visitors;
using LinqToDB.Mapping;

using static LinqToDB.Internal.Common.Utils;

namespace LinqToDB.Internal.SqlProvider
{
	public class SqlExpressionOptimizerVisitor : SqlQueryVisitor
	{
		ICollection<ISqlPredicate>? _allowOptimizeList;
		ISqlPredicate?              _allowOptimize;
		bool                        _doNotOptimizeNulls;

		/// <summary>
		/// Runs the CompareNulls null-guard reduce during an <b>optimize-only</b> pass. Off by default, and
		/// <see cref="SqlExpressionConvertVisitor"/> never turns it on: the reduce is a lowering step, so on the render path it
		/// runs in the convert, <i>after</i> a node is lowered. The one caller that needs it here is the aggregation builder
		/// (<c>ExpressionBuilder.Aggregation</c>), which normalizes a bare <see cref="SqlSearchCondition"/> at build time with
		/// no <see cref="OptimizationContext"/> available.
		/// </summary>
		bool                        _reducePredicates;

		// Shared with SqlExpressionConvertVisitor, which derives from this visitor so that one traversal both optimizes and
		// lowers each node. Protected rather than private for that reason.
		protected NullabilityContext NullabilityContext { get; set; } = default!;
		protected bool               VisitQueries       { get; set; }
		protected bool               IsInsidePredicate  { get; set; }

		/// <summary>
		/// Set while a value slot visits its value. A predicate found there is not reduced yet: the slot decides first whether
		/// to fold it into a CASE, where it is reduced as a condition, and otherwise reduces it in place.
		/// </summary>
		protected bool               DeferPredicateReduce { get; set; }

		// Set in a value a predicate uses: a CASE result or an operand. Visit resets IsInsidePredicate there, but the predicate
		// around the value still tells UNKNOWN from FALSE.
		bool _isValueInsidePredicate;

		// Whether UNKNOWN can't be replaced with FALSE at the current position.
		bool IsUnknownDistinct => IsInsidePredicate || _isValueInsidePredicate;

		// DeferPredicateReduce as it was before Visit reset it for the element being visited; read by VisitReplacement.
		bool _enclosingDeferPredicateReduce;

		protected DataOptions       DataOptions       { get; private set; } = default!;
		protected EvaluationContext EvaluationContext { get; private set; } = default!;
		protected MappingSchema     MappingSchema     { get; private set; } = default!;

		public SqlExpressionOptimizerVisitor(bool allowModify) : base(allowModify ? VisitMode.Modify : VisitMode.Transform, null)
		{
		}

		/// <summary>
		/// Optimize-only entry point, over the <b>un-lowered</b> AST. Used by the query-build phase
		/// (<c>SelectQueryOptimizerVisitor</c>) and by callers that have no <see cref="OptimizationContext"/>. The render
		/// pipeline instead runs <see cref="SqlExpressionConvertVisitor.Convert"/>, which is this visitor plus the lowering.
		/// </summary>
		public virtual IQueryElement Optimize(
			EvaluationContext           evaluationContext,
			NullabilityContext          nullabilityContext,
			DataOptions                 dataOptions,
			MappingSchema               mappingSchema,
			IQueryElement               element,
			bool                        visitQueries,
			bool                        reducePredicates = false)
		{
			Cleanup();
			InitState(evaluationContext, nullabilityContext, null, dataOptions, mappingSchema, visitQueries);

			// Deliberately NOT part of InitState: SqlExpressionConvertVisitor.Convert shares InitState and must leave this off
			// (it reduces after lowering instead). Only an optimize-only pass may turn it on.
			_reducePredicates = reducePredicates;

			return ProcessElement(element);
		}

		/// <summary>
		/// Seeds the per-pass state. Shared with <see cref="SqlExpressionConvertVisitor.Convert"/>, which sources the same
		/// values from its <see cref="OptimizationContext"/>. Call after <see cref="Cleanup"/>.
		/// </summary>
		protected void InitState(
			EvaluationContext           evaluationContext,
			NullabilityContext          nullabilityContext,
			IVisitorTransformationInfo? transformationInfo,
			DataOptions                 dataOptions,
			MappingSchema               mappingSchema,
			bool                        visitQueries)
		{
			EvaluationContext = evaluationContext;
			DataOptions       = dataOptions;
			MappingSchema     = mappingSchema;
			VisitQueries      = visitQueries;

			SetTransformationInfo(transformationInfo);

			NullabilityContext = nullabilityContext.WithTransformationInfo(GetTransformationInfo());
		}

		public override void Cleanup()
		{
			base.Cleanup();
			VisitQueries                   = default;
			IsInsidePredicate              = default;
			DeferPredicateReduce           = default;
			_enclosingDeferPredicateReduce = default;
			_isValueInsidePredicate        = default;
			_foldCopyVisitor               = default;
			_reducePredicates              = default;
			EvaluationContext              = default!;
			NullabilityContext             = default!;
			DataOptions                    = default!;
			MappingSchema                  = default!;
			_allowOptimize                 = default;
			_allowOptimizeList             = default;
			// Balanced by the save/restore in VisitSqlSearchCondition, so normal flow never leaves it set — but this visitor
			// instance is shared and pooled, so an exception unwinding out of that scope would latch `true` for every later
			// query on it, silently suppressing the IS NULL constant fold. Cleanup is the "reset to initial state" contract.
			_doNotOptimizeNulls = default;
		}

		[return: NotNullIfNotNull(nameof(element))]
		public override IQueryElement? Visit(IQueryElement? element)
		{
			if (element == null)
				return element;

			var saveIsInsidePredicate    = IsInsidePredicate;
			var saveDeferPredicateReduce = DeferPredicateReduce;
			var saveEnclosingDefer       = _enclosingDeferPredicateReduce;
			var saveIsValue              = _isValueInsidePredicate;

			_enclosingDeferPredicateReduce = saveDeferPredicateReduce;

			if (element is not SqlNullabilityExpression and not ISqlPredicate)
			{
				_isValueInsidePredicate = element is not SelectQuery && IsUnknownDistinct;
				IsInsidePredicate       = false;
				DeferPredicateReduce    = false;
			}

			var newElement = base.Visit(element);

			IsInsidePredicate              = saveIsInsidePredicate;
			DeferPredicateReduce           = saveDeferPredicateReduce;
			_enclosingDeferPredicateReduce = saveEnclosingDefer;
			_isValueInsidePredicate        = saveIsValue;

			return newElement;
		}

		/// <summary>
		/// Re-visits a replacement of the element being visited with the <see cref="DeferPredicateReduce"/> its slot gave that
		/// element. <see cref="Visit"/> resets the flag for a non-predicate element, so a conditional that collapses to a
		/// predicate result would otherwise hand its slot that predicate already reduced.
		/// </summary>
		protected IQueryElement VisitReplacement(IQueryElement element)
		{
			var saveDeferPredicateReduce = DeferPredicateReduce;
			DeferPredicateReduce         = _enclosingDeferPredicateReduce;
			var result                   = Visit(element);
			DeferPredicateReduce         = saveDeferPredicateReduce;

			return result;
		}

		#region Helper functions

		protected bool CanBeEvaluateNoParameters(IQueryElement expr)
		{
			if (expr.HasQueryParameter())
			{
				return false;
			}

			return expr.CanBeEvaluated(EvaluationContext);
		}

		protected bool TryEvaluateNoParameters(IQueryElement expr, out object? result)
		{
			if (expr.HasQueryParameter())
			{
				result = null;
				return false;
			}

			return TryEvaluate(expr, out result);
		}

		// A client enum never equals a mapped literal or another enum type, while its provider value can. Values that mix an enum
		// with other values or with another enum type are compared as provider values, and only when those come out as one type:
		// an enum literal kept by a value-to-SQL converter stays an enum on the server too.
		bool ReconcileEnumValues(IQueryElement?[] expressions, bool[] evaluated, object?[] values, SqlPredicate.Operator op)
		{
			Type? enumType = null;
			var   mixed    = false;
			var   hasOther = false;

			for (var i = 0; i < values.Length; i++)
			{
				if (!evaluated[i] || values[i] == null)
					continue;

				if (values[i] is Enum)
				{
					var valueType = values[i]!.GetType();

					if (enumType == null)
						enumType = valueType;
					else if (enumType != valueType)
						mixed = true;
				}
				else
					hasOther = true;
			}

			if (enumType == null || (!mixed && !hasOther))
				return true;

			Type? type = null;

			for (var i = 0; i < values.Length; i++)
			{
				// a missing ELSE is a NULL
				if (!evaluated[i] || expressions[i] == null)
					continue;

				if (!expressions[i]!.TryEvaluateExpressionForServer(EvaluationContext, out var value))
					return false;

				values[i] = value;

				if (value == null)
					continue;

				if (type == null)
					type = value.GetType();
				else if (type != value.GetType())
					return false;
			}

			return op is SqlPredicate.Operator.Equal or SqlPredicate.Operator.NotEqual || !QueryHelper.IsOrderedByCollation(type);
		}

		protected bool TryEvaluate(IQueryElement expr, out object? result)
		{
			if (expr.TryEvaluateExpression(EvaluationContext, out result))
				return true;

			return false;
		}

		#endregion

		protected internal override IQueryElement VisitSqlJoinedTable(SqlJoinedTable element)
		{
			var saveNullabilityContext = NullabilityContext;
			NullabilityContext = NullabilityContext.WithJoinSource(element.Table.Source);

			var newElement = base.VisitSqlJoinedTable(element);

			NullabilityContext = saveNullabilityContext;

			return newElement;
		}

		protected internal override IQueryElement VisitIsTruePredicate(SqlPredicate.IsTrue predicate)
		{
			// Unwrapped before the operand is visited: its comparisons must be handled knowing whether they sit under a NOT.
			if (predicate.Expr1 is SqlSearchCondition searchCondition)
				return Visit(searchCondition.MakeNot(predicate.IsNot));

			var saveIsValue         = _isValueInsidePredicate;
			_isValueInsidePredicate = saveIsValue || predicate.IsNot;
			var newElement          = base.VisitIsTruePredicate(predicate);
			_isValueInsidePredicate = saveIsValue;

			if (!ReferenceEquals(newElement, predicate))
				return Visit(newElement);

			var optimized = OptimizeIsTruePredicate(predicate);
			if (!ReferenceEquals(optimized, predicate))
				return Visit(optimized);

			return predicate;
		}

		protected internal override IQueryElement VisitSqlConditionExpression(SqlConditionExpression element)
		{
			var saveAllowOptimize = _allowOptimize;
			_allowOptimize = element.Condition;

			var newExpr = VisitConditionChildren(element);

			_allowOptimize = saveAllowOptimize;

			if (!ReferenceEquals(newExpr, element))
				return VisitReplacement(newExpr);

			if (TryEvaluate(element.Condition, out var value) && value is bool boolValue)
			{
				return boolValue ? element.TrueValue : element.FalseValue;
			}

			if (element.Condition is SqlPredicate.TruePredicate)
				return element.TrueValue;

			if (element.Condition is SqlPredicate.FalsePredicate)
				return element.FalseValue;

			if (element.TrueValue is SqlConditionExpression trueConditional)
			{
				if (trueConditional.Condition.Equals(element.Condition, SqlQuery.SqlExtensions.DefaultComparer))
				{
					var newConditionExpression = new SqlConditionExpression(element.Condition, trueConditional.TrueValue, element.FalseValue);
					return VisitReplacement(NotifyReplaced(newConditionExpression, element));
				}
			}

			if (element.FalseValue is SqlConditionExpression falseConditional)
			{
				var newCaseExpression = new SqlCaseExpression(QueryHelper.GetDbDataType(element.TrueValue, MappingSchema),
					new SqlCaseExpression.CaseItem[]
					{
						new(element.Condition, element.TrueValue),
						new(falseConditional.Condition, falseConditional.TrueValue),
					}, falseConditional.FalseValue);

				return VisitReplacement(NotifyReplaced(newCaseExpression, element));
			}

			if (element.FalseValue is SqlCaseExpression falseCase)
			{
				var caseItems = new List<SqlCaseExpression.CaseItem>(falseCase.Cases.Count + 1)
				{
					new(element.Condition, element.TrueValue),
				};

				caseItems.AddRange(falseCase.Cases);

				var newCaseExpression = new SqlCaseExpression(falseCase.Type, caseItems, falseCase.ElseExpression);

				return VisitReplacement(NotifyReplaced(newCaseExpression, element));
			}

			if (element.Condition is SqlPredicate.IsNull isNullPredicate)
			{
				var unwrapped = QueryHelper.UnwrapNullablity(isNullPredicate.Expr1);

				if (isNullPredicate.IsNot)
				{
					if (unwrapped.Equals(element.TrueValue, SqlQuery.SqlExtensions.DefaultComparer) && element.FalseValue is SqlValue { Value: null })
					{
						return isNullPredicate.Expr1;
					}
				}
				else if (unwrapped.Equals(element.FalseValue, SqlQuery.SqlExtensions.DefaultComparer) && element.TrueValue is SqlValue { Value: null })
				{
					return isNullPredicate.Expr1;
				}
			}

			SqlConditionExpression? nestedCondition = null;
			if (element.Condition is SqlPredicate.Expr { ElementType: QueryElementType.ExprPredicate, Expr1: SqlConditionExpression nestedCondition1 })
				nestedCondition = nestedCondition1;
			else if (element.Condition is SqlPredicate.ExprExpr { Operator: SqlPredicate.Operator.Equal, Expr1: SqlConditionExpression nestedCondition2, UnknownAsValue: null, Expr2: SqlValue { Value: true } })
				nestedCondition = nestedCondition2;

			if (nestedCondition is { TrueValue: SqlValue { Value: bool trueValue }, FalseValue: SqlValue { Value: bool falseValue } })
			{
				var newConditionExpression = new SqlConditionExpression(nestedCondition.Condition,
					trueValue  ? element.TrueValue : element.FalseValue,
					falseValue ? element.TrueValue : element.FalseValue);

				return VisitReplacement(NotifyReplaced(newConditionExpression, element));
			}

			return element;
		}

		/// <summary>
		/// Visits a CASE / IIF result value: a value slot, unlike the condition beside it.
		/// </summary>
		protected virtual ISqlExpression? VisitConditionalResult(ISqlExpression? expression)
		{
			return (ISqlExpression?)Visit(expression);
		}

		// A CASE condition takes UNKNOWN as FALSE, wherever the CASE is used.
		ISqlPredicate VisitConditionalCondition(ISqlPredicate condition)
		{
			var saveIsValue         = _isValueInsidePredicate;
			_isValueInsidePredicate = false;
			var newCondition        = (ISqlPredicate)Visit(condition);
			_isValueInsidePredicate = saveIsValue;

			return newCondition;
		}

		// QueryElementVisitor's child visit, with the result children routed through VisitConditionalResult.
		IQueryElement VisitConditionChildren(SqlConditionExpression element)
		{
			switch (GetVisitMode(element))
			{
				case VisitMode.ReadOnly:
				{
					VisitConditionalCondition(element.Condition);
					VisitConditionalResult(element.TrueValue);
					VisitConditionalResult(element.FalseValue);

					break;
				}
				case VisitMode.Modify:
				{
					element.Modify(
						VisitConditionalCondition(element.Condition),
						VisitConditionalResult(element.TrueValue)!,
						VisitConditionalResult(element.FalseValue)!
					);

					break;
				}
				case VisitMode.Transform:
				{
					var predicate  = VisitConditionalCondition(element.Condition);
					var trueValue  = VisitConditionalResult(element.TrueValue)!;
					var falseValue = VisitConditionalResult(element.FalseValue)!;

					if (ShouldReplace(element)                         ||
					    element.Condition != predicate                 ||
					    !ReferenceEquals(element.TrueValue, trueValue) ||
					    !ReferenceEquals(element.FalseValue, falseValue))
					{
						return NotifyReplaced(new SqlConditionExpression(predicate, trueValue, falseValue), element);
					}

					break;
				}
				default:
					return ThrowInvalidVisitModeException();
			}

			return element;
		}

		protected override SqlCaseExpression.CaseItem VisitCaseItem(SqlCaseExpression.CaseItem element)
		{
			var newElement = element.Update(VisitConditionalCondition(element.Condition), VisitConditionalResult(element.ResultExpression)!);

			if (TryEvaluate(newElement.Condition, out var result) && result is bool boolValue)
			{
				return new SqlCaseExpression.CaseItem(SqlPredicate.MakeBool(boolValue), newElement.ResultExpression);
			}

			return newElement;
		}

		// QueryElementVisitor's child visit, with the ELSE routed through VisitConditionalResult (the items go through VisitCaseItem).
		IQueryElement VisitCaseChildren(SqlCaseExpression element)
		{
			switch (GetVisitMode(element))
			{
				case VisitMode.ReadOnly:
				{
					VisitElements(element._cases, VisitMode.ReadOnly, VisitCaseItem);
					VisitConditionalResult(element.ElseExpression);

					break;
				}
				case VisitMode.Modify:
				{
					var newElements = VisitElements(element._cases, VisitMode.Modify, VisitCaseItem);
					var defaultExpr = VisitConditionalResult(element.ElseExpression);

					element.Modify(newElements, defaultExpr);

					break;
				}
				case VisitMode.Transform:
				{
					var newElements = VisitElements(element._cases, VisitMode.Transform, VisitCaseItem);
					var elseExpr    = VisitConditionalResult(element.ElseExpression);

					if (ShouldReplace(element)                        ||
					    !ReferenceEquals(element._cases, newElements) ||
					    !ReferenceEquals(element.ElseExpression, elseExpr))
					{
						return NotifyReplaced(new SqlCaseExpression(element.Type, element._cases != newElements ? newElements : element._cases.ToList(), elseExpr), element);
					}

					break;
				}
				default:
					return ThrowInvalidVisitModeException();
			}

			return element;
		}

		protected internal override IQueryElement VisitSqlCaseExpression(SqlCaseExpression element)
		{
			var newExpr = VisitCaseChildren(element);

			if (!ReferenceEquals(newExpr, element))
				return VisitReplacement(newExpr);

			HashSet<ISqlPredicate>? seen = null;

			if (GetVisitMode(element) == VisitMode.Modify)
			{
				for (int i = 0; i < element._cases.Count; i++)
				{
					var caseItem = element._cases[i];
					if (caseItem.Condition == SqlPredicate.True)
					{
						element._cases.RemoveRange(i, element._cases.Count - i);
						element.Modify(caseItem.ResultExpression);
						break;
					}

					if (caseItem.Condition == SqlPredicate.False
						|| !(seen ??= new HashSet<ISqlPredicate>(ISqlPredicateEqualityComparer.Instance)).Add(caseItem.Condition))
					{
						element._cases.RemoveAt(i);
						--i;
					}
				}
			}
			else
			{
				for (int i = 0; i < element._cases.Count; i++)
				{
					var caseItem = element._cases[i];
					if (caseItem.Condition == SqlPredicate.True)
					{
						var newCases = new List<SqlCaseExpression.CaseItem>(element._cases.Count - i);
						newCases.AddRange(element._cases.Take(i));

						var newCaseExpression = new SqlCaseExpression(element.Type, newCases, caseItem.ResultExpression);
						NotifyReplaced(newCaseExpression, element);

						return VisitReplacement(newCaseExpression);
					}

					if (caseItem.Condition == SqlPredicate.False
						|| !(seen ??= new HashSet<ISqlPredicate>(ISqlPredicateEqualityComparer.Instance)).Add(caseItem.Condition))
					{
						var newCases = new List<SqlCaseExpression.CaseItem>(element._cases.Count);
						newCases.AddRange(element._cases);

						newCases.RemoveAt(i);

						var newCaseExpression = new SqlCaseExpression(element.Type, newCases, element.ElseExpression);
						NotifyReplaced(newCaseExpression, element);

						return VisitReplacement(newCaseExpression);
					}
				}
			}

			return element.Cases switch
			{
				[{ } c] => VisitReplacement(new SqlConditionExpression(c.Condition, c.ResultExpression, element.ElseExpression ?? new SqlValue(element.Type, null))),
				[] => element.ElseExpression ?? new SqlValue(element.Type, null),
				_ => element,
			};
		}

		bool IsAllowedToOptimizePredicate(ISqlPredicate testPredicate, ISqlPredicate replacement)
		{
			if (replacement is SqlSearchCondition)
				return true;

			if (_allowOptimize == testPredicate)
				return true;
			if (_allowOptimizeList?.Contains(testPredicate) == true)
				return true;

			return false;
		}

		protected internal override IQueryElement VisitSqlSearchCondition(SqlSearchCondition element)
		{
			var saveAllowToOptimize = _allowOptimizeList;
			_allowOptimizeList = element.Predicates;

			// Null folding is deferred to a second traversal only so OptimizeSimilarFlat sees unfolded
			// siblings; with a single predicate it is a no-op, so fold in the first traversal instead.
			var singlePredicate = element.Predicates.Count <= 1;

			var saveDoNotOptimizeNulls = _doNotOptimizeNulls;
			if (!singlePredicate)
				_doNotOptimizeNulls = true;

			var newElement = base.VisitSqlSearchCondition(element);

			_doNotOptimizeNulls = saveDoNotOptimizeNulls;

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			newElement = OptimizeSimilarFlat(element);
			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			if (!singlePredicate && !_doNotOptimizeNulls && !NullabilityContext.IsEmpty)
			{
				// run again to optimize possible new IS [NOT] NULL predicates with nullability context updated with previous optimizations
				newElement = base.VisitSqlSearchCondition(element);
			}

			_allowOptimizeList = saveAllowToOptimize;

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			if (element.Predicates.Count == 0)
				return element;

			if (element.Predicates.Count == 1)
			{
				if (IsAllowedToOptimizePredicate(element, element.Predicates[0]))
				{
					return element.Predicates[0];
				}
			}

			if (GetVisitMode(element) == VisitMode.Modify)
			{
				for (var i = 0; i < element.Predicates.Count; i++)
				{
					var predicate = element.Predicates[i];
					// unnesting search conditions
					//
					if (predicate is SqlSearchCondition sc && (sc.IsOr == element.IsOr || sc.Predicates.Count <= 1))
					{
						element.Predicates.RemoveAt(i);
						element.Predicates.InsertRange(i, sc.Predicates);
						--i;
						continue;
					}

					if (TryEvaluate(predicate, out var value))
					{
						if (value is true)
						{
							if (element.IsAnd)
							{
								// ignore
								if (element.Predicates.Count == 1 && predicate is SqlPredicate.TruePredicate)
									break;

								element.Predicates.RemoveAt(i);

								if (element.Predicates.Count == 0)
									element.Predicates.Add(SqlPredicate.True);

								// RemoveAt shifts the next predicate into slot i; step back so the loop re-examines it instead
								// of skipping it (else a second adjacent TRUE survives as a residual AND 1 = 1). Matches the
								// unnesting branch above.
								--i;
								continue;
							}

							if (element.Predicates.Count > 1 || predicate is not SqlPredicate.TruePredicate)
							{
								element.Predicates.Clear();
								element.Predicates.Add(SqlPredicate.True);
								break;
							}
						}
						else if (value is false)
						{
							if (element.IsOr)
							{
								// ignore
								if (element.Predicates.Count == 1 && predicate is SqlPredicate.FalsePredicate)
									break;

								element.Predicates.RemoveAt(i);

								if (element.Predicates.Count == 0)
									element.Predicates.Add(SqlPredicate.False);

								// See the TRUE branch above: step back so the shifted predicate is not skipped.
								--i;
								continue;
							}

							if (element.Predicates.Count > 1 || predicate is not SqlPredicate.FalsePredicate)
							{
								element.Predicates.Clear();
								element.Predicates.Add(SqlPredicate.False);
								break;
							}
						}
						else if (value is null)
						{
							return new SqlSearchCondition(element.IsOr, canBeUnknown: element.CanReturnUnknown, new SqlPredicate.Expr(new SqlValue(typeof(bool?), null)));
						}
					}
				}
			}
			else
			{
				List<ISqlPredicate>? newPredicates = null;

				void EnsureCopied(int count)
				{
					if (newPredicates == null)
					{
						newPredicates = new List<ISqlPredicate>(element.Predicates.Count);
						newPredicates.AddRange(element.Predicates.Take(count));
					}
				}

				void EnsureCleared()
				{
					if (newPredicates == null)
					{
						newPredicates = new List<ISqlPredicate>();
					}
					else
					{
						newPredicates.Clear();
					}
				}

				for (var i = 0; i < element.Predicates.Count; i++)
				{
					var predicate = element.Predicates[i];
					// unnesting search conditions
					//
					if (predicate is SqlSearchCondition sc && (sc.IsOr == element.IsOr || sc.Predicates.Count <= 1))
					{
						EnsureCopied(i);
						newPredicates!.AddRange(sc.Predicates);
						continue;
					}

					if (TryEvaluate(predicate, out var value) &&
					    value is bool boolValue)
					{
						if (boolValue)
						{
							if (element.IsAnd)
							{
								if (element.Predicates.Count == 1 && predicate is SqlPredicate.TruePredicate)
									continue;

								// ignore
								EnsureCopied(i);

								if (element.Predicates.Count == 1)
									newPredicates!.Add(SqlPredicate.True);

								continue;
							}

							if (element.Predicates.Count > 1 || predicate is not SqlPredicate.TruePredicate)
							{
								EnsureCleared();
								newPredicates!.Add(SqlPredicate.True);
								break;
							}
						}
						else
						{
							if (element.IsOr)
							{
								if (element.Predicates.Count == 1 && predicate is SqlPredicate.FalsePredicate)
									continue;

								// ignore
								EnsureCopied(i);

								if (element.Predicates.Count == 1)
									newPredicates!.Add(SqlPredicate.False);

								continue;
							}

							if (element.Predicates.Count > 1 || predicate is not SqlPredicate.FalsePredicate)
							{
								EnsureCleared();
								newPredicates!.Add(SqlPredicate.False);
								break;
							}
						}
					}

					newPredicates?.Add(predicate);
				}

				if (newPredicates != null)
				{
					newElement = new SqlSearchCondition(element.IsOr, canBeUnknown: element.CanReturnUnknown, newPredicates);
					NotifyReplaced(newElement, element);

					return newElement;
				}
			}
			// propagade IS [NOT] NULL checks to nullability context to get rid of unnecessary nested null checks
			if (element.Predicates.Count > 1)
			{
				Dictionary<ISqlExpression, bool>? notNullOverrides = null;
				bool[]? duplicates = null;

				for (var i = 0; i < element.Predicates.Count; i++)
				{
					var predicate = element.Predicates[i];

					if (predicate is SqlPredicate.IsNull isNull && isNull.IsNot != element.IsOr)
					{
						var isDuplicate = false;
						isDuplicate = !(notNullOverrides ??= new(ISqlExpressionEqualityComparer.Instance)).TryAdd(isNull.Expr1, false);

						// limited duplicates detection for some IsNull predicates only
						// TODO: for full implementation we need ISqlPredicate comparer
						if (isDuplicate)
							(duplicates ??= new bool[element.Predicates.Count])[i] = true;
					}
				}

				if (notNullOverrides != null && notNullOverrides.Count < element.Predicates.Count)
				{
					List<ISqlPredicate>? newPredicates = null;

					var modify = GetVisitMode(element) == VisitMode.Modify;

					var oldContext     = NullabilityContext;
					NullabilityContext = new NullabilityContext(NullabilityContext, notNullOverrides);

					var modified = false;
					var indexOffset = 0;
					for (var i = 0; i < element.Predicates.Count; i++)
					{
						if (duplicates?[i + indexOffset] == true)
						{
							if (modify)
							{
								element.Predicates.RemoveAt(i);
								i--;
								indexOffset++;
								modified = true;
								continue;
							}
							else
							{
								newPredicates ??= [.. element.Predicates.Take(i)];
								continue;
							}
						}

						var predicate = element.Predicates[i];

						if (predicate is SqlPredicate.IsNull isNull && isNull.IsNot != element.IsOr)
						{
							newPredicates?.Add(predicate);
							continue;
						}

						var nestedCountBefore = predicate is SqlSearchCondition nestedBefore ? nestedBefore.Predicates.Count : -1;

						var newPredicate = (ISqlPredicate)Visit(predicate);

						if (!ReferenceEquals(newPredicate, predicate))
						{
							if (modify)
							{
								element.Predicates[i] = newPredicate;
								modified = true;
							}
							else
							{
								newPredicates ??= [.. element.Predicates.Take(i)];
							}
						}
						else if (modify && predicate is SqlSearchCondition nestedAfter && nestedAfter.Predicates.Count != nestedCountBefore)
						{
							// A nested SearchCondition reduced IN PLACE under the not-null context keeps the same reference,
							// so the ReferenceEquals check above misses it; force the parent re-visit so the now-single-element
							// wrapper gets unnested (reaching the fixed point the double-convert / remote path reaches on its own).
							modified = true;
						}

						if (newPredicates != null)
						{
							newPredicates.Add(newPredicate);
						}
					}

					NullabilityContext = oldContext;

					if (!modify && newPredicates != null)
						return Visit(new SqlSearchCondition(element.IsOr, canBeUnknown: element.CanReturnUnknown, newPredicates));
					else if (modified)
						return Visit(element);
				}
			}

			// removing duplicates
			if (element.Predicates.Count > 1)
			{
				var                     visitMode  = GetVisitMode(element);
				HashSet<ISqlPredicate>? seen       = null;
				List<ISqlPredicate>?    filtered   = null;
				var                     predicates = element.Predicates;
				for (int i = 0; i < predicates.Count; i++)
				{
					var p = predicates[i];
					if ((seen ??= new HashSet<ISqlPredicate>(ObjectReferenceEqualityComparer<ISqlPredicate>.Default)).Add(p))
					{
						if (filtered != null)
							filtered.Add(p);
					}
					else
					{
						// duplicate found
						if (visitMode == VisitMode.Modify)
						{
							predicates.RemoveAt(i);
							i--;
						}
						else
						{
							filtered ??= new List<ISqlPredicate>(predicates.Count - 1);
							filtered.AddRange(predicates.Take(i));
						}
					}
				}

				if (visitMode == VisitMode.Transform && filtered != null)
				{
					var newSearchCondition = new SqlSearchCondition(element.IsOr, canBeUnknown: element.CanReturnUnknown, filtered);
					return Visit(NotifyReplaced(newSearchCondition, element));
				}
			}

			/* TODO: it is buggy.

			// Optimizations: PREDICATE vs (GROUP)
			// 1. A OR (A AND B) => A
			// 2. A AND (A OR B) => A
			// 3. A OR (!A AND B) => A OR B
			// 4. A AND (!A OR B) => A AND B
			newElement = OptimizeSimilarForSinglePredicate(element);
			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			*/

			return element;
		}

		// Optimizations: PREDICATE vs PREDICATE:
		// 1. A IS NOT NULL AND A = B => A = B, when B is not nullable
		// 2. A OR B OR A => A OR B
		// 3. A AND B AND A => A AND B
		// 4. A AND !A => false
		// 4. A OR !A => true
		IQueryElement OptimizeSimilarFlat(SqlSearchCondition element)
		{
			if (element.Predicates.Count <= 1)
				return element;

			// We should not slowdown translation with dynamically generate conditions.
			if (element.Predicates.Count > 100)
				return element;

			var predicatesToCompare = element.Predicates
				.SelectMany(p => SimilarityMerger.Instance.GetSimilarityCodes(p).Select(code => (predicate : p, code)))
				.GroupBy(x => x.code)
				.Select(g => g.Select(x => x.predicate).Distinct().ToList())
				.Where(p => p.Count > 1)
				.ToList();

			var isOptimized = false;

			if (predicatesToCompare.Count > 0)
			{
				List<ISqlPredicate>? newPredicates     = null;
				var                  visitedPredicates = new HashSet<ISqlPredicate>(ObjectReferenceEqualityComparer<ISqlPredicate>.Default);

				for (var i = 0; i < predicatesToCompare.Count; i++)
				{
					var group = predicatesToCompare[i];
					for (var j = 0; j < group.Count; j++)
					{
						var predicate1 = group[j];
						if (visitedPredicates.Contains(predicate1))
							continue;

						for (var k = j + 1; k < group.Count; k++)
						{
							var predicate2 = group[k];
							if (visitedPredicates.Contains(predicate2))
								continue;

							if (SimilarityMerger.Instance.TryMerge(NullabilityContext, IsInsidePredicate, predicate1, predicate2, element.IsOr, out var mergedPredicate) ||
								SimilarityMerger.Instance.TryMerge(NullabilityContext, IsInsidePredicate, predicate2, predicate1, element.IsOr, out mergedPredicate))
							{
								var predicatesList = element.Predicates;

								if (GetVisitMode(element) == VisitMode.Transform)
								{
									newPredicates  ??= [..element.Predicates];
									predicatesList =   newPredicates;
								}

								group.RemoveAt(k);
								group.RemoveAt(j);

								var idx1 = predicatesList.IndexOf(predicate1);
								var idx2 = predicatesList.IndexOf(predicate2);

								visitedPredicates.Add(predicate1);
								visitedPredicates.Add(predicate2);

								predicatesList.Remove(predicate1);
								predicatesList.Remove(predicate2);

								if (mergedPredicate != null)
								{
									var insertIndex = idx1;
									if (insertIndex < 0 || insertIndex > idx2)
										insertIndex = idx2;

									if (insertIndex < 0)
										insertIndex = 0;

									predicatesList.Insert(insertIndex, mergedPredicate);
									group.Insert(j, mergedPredicate);
								}

								isOptimized = true;

								j--;

								break;
							}
						}
					}
				}

				if (newPredicates != null)
				{
					var newSearchCondition = new SqlSearchCondition(element.IsOr, canBeUnknown: element.CanReturnUnknown, newPredicates);
					return NotifyReplaced(newSearchCondition, element);
				}
					
				if (isOptimized)
				{
					return Visit(element);
				}
			}

			return element;
		}

		public IQueryElement OptimizeSimilarForSinglePredicate(SqlSearchCondition element)
		{
			if (element.Predicates.Count < 2)
				return element;

			// We should not slowdown translation with dynamically generate conditions.
			if (element.Predicates.Count > 100)
				return element;

			for (var i = 0; i < element.Predicates.Count - 1; i++)
			{
				for (var j = i + 1; j < element.Predicates.Count; j++)
				{
					if (element.Predicates[i] is SqlSearchCondition search)
					{
						if (OptimizeSimilarForSearch(element.Predicates[j], search, out var newCondition, out var newPredicate))
						{
							return Optimize(element, newCondition, newPredicate, false);
						}
					}
					else if (element.Predicates[j] is SqlSearchCondition search2)
					{
						if (OptimizeSimilarForSearch(element.Predicates[i], search2, out var newCondition, out var newPredicate))
						{
							return Optimize(element, newCondition, newPredicate, true);
						}
					}
				}
			}

			return element;

			IQueryElement Optimize(SqlSearchCondition element, ISqlPredicate newCondition, ISqlPredicate? newPredicate, bool reverse)
			{
				if (newPredicate == null)
					return newCondition;

				IEnumerable<ISqlPredicate> newPredicates = reverse ? [newPredicate, newCondition] : [newCondition, newPredicate];

				if (GetVisitMode(element) == VisitMode.Transform)
				{
					var newElement = new SqlSearchCondition(element.IsOr, canBeUnknown: element.CanReturnUnknown, newPredicates);
					NotifyReplaced(newElement, element);
					return newElement;
				}

				element.Predicates.Clear();
				element.Predicates.AddRange(newPredicates);
				return Visit(element);
			}
		}

		public bool OptimizeSimilarForSearch(ISqlPredicate predicate, SqlSearchCondition searchCondition, out ISqlPredicate newCondition, out ISqlPredicate? newPredicate)
		{
			newCondition = searchCondition;
			newPredicate = predicate;

			// We should not slowdown translation with dynamically generate conditions.
			if (searchCondition.Predicates.Count > 100)
				return false;

			var predicateCodes = SimilarityMerger.Instance.GetSimilarityCodes(predicate).ToArray();

			if (predicateCodes.Length == 0)
				return false;

			var predicatesToCompare = searchCondition.Predicates
				.Where(p => SimilarityMerger.Instance.GetSimilarityCodes(p).Any(code => predicateCodes.Contains(code)))
				.ToList();

			if (predicatesToCompare.Count == 0)
				return false;

			List<ISqlPredicate>? newPredicates = null;
			var visitedPredicates = new HashSet<ISqlPredicate>(ObjectReferenceEqualityComparer<ISqlPredicate>.Default);

			var isOptimized = false;

			for (var i = 0; i < predicatesToCompare.Count; i++)
			{
				var conditionPredicate = predicatesToCompare[i];

				if (visitedPredicates.Contains(conditionPredicate))
					continue;

				if (SimilarityMerger.Instance.TryMerge(NullabilityContext, IsInsidePredicate, predicate, conditionPredicate, !searchCondition.IsOr, out var mergedSingle, out var mergedConditional))
				{
					isOptimized = true;

					if (!ReferenceEquals(mergedConditional, conditionPredicate))
					{
						var predicatesList = searchCondition.Predicates;
						if (GetVisitMode(searchCondition) == VisitMode.Transform)
						{
							newPredicates  ??= [.. searchCondition.Predicates];
							predicatesList =   newPredicates;
						}

						var ixd = predicatesList.IndexOf(conditionPredicate);

						if (mergedConditional == null)
							predicatesList.RemoveAt(ixd);
						else
							predicatesList[ixd] = mergedConditional;

						visitedPredicates.Add(conditionPredicate);
					}

					// is it even needed?
					if (!ReferenceEquals(mergedSingle, mergedConditional))
					{
						newPredicate = mergedSingle;
						break;
					}
				}
			}

			if (newPredicates != null)
			{
				newCondition = new SqlSearchCondition(searchCondition.IsOr, canBeUnknown: searchCondition.CanReturnUnknown, newPredicates);
				NotifyReplaced(newCondition, searchCondition);
				return true;
			}

			return isOptimized;
		}

		protected internal override IQueryElement VisitIsDistinctPredicate(SqlPredicate.IsDistinct predicate)
		{
			var saveIsValue         = _isValueInsidePredicate;
			_isValueInsidePredicate = true;
			var newElement          = base.VisitIsDistinctPredicate(predicate);
			_isValueInsidePredicate = saveIsValue;

			if (!ReferenceEquals(newElement, predicate))
				return Visit(newElement);

			if (NullabilityContext.IsEmpty)
				return predicate;

			// Here, several optimisations would already have occured:
			// - If both expressions could be evaluated, Sql.IsDistinct would have been evaluated client-side.
			// - If both expressions could not be null, an Equals expression would have been used instead.

			// The only remaining case that we'd like to simplify is when one expression is the constant null.
			if (TryEvaluate(predicate.Expr1, out var value1) && value1 == null)
			{
				return new SqlPredicate.IsNull(predicate.Expr2, !predicate.IsNot);
			}

			if (TryEvaluate(predicate.Expr2, out var value2) && value2 == null)
			{
				return new SqlPredicate.IsNull(predicate.Expr1, !predicate.IsNot);
			}

			return predicate;
		}

		protected internal override IQueryElement VisitSqlQuery(SelectQuery selectQuery)
		{
			var saveNullabilityContext = NullabilityContext;
			NullabilityContext = NullabilityContext.WithQuery(selectQuery);

			var result = base.VisitSqlQuery(selectQuery);

			NullabilityContext = saveNullabilityContext;

			return result;
		}

		protected internal override IQueryElement VisitSqlTableSource(SqlTableSource element)
		{
			if (!VisitQueries)
				return element;

			return base.VisitSqlTableSource(element);
		}

		/// <summary>
		/// Visits the operand of <paramref name="predicate"/> the way <see cref="VisitNotPredicate"/> does: nested in a
		/// predicate, and allowed to be optimized into a different predicate kind.
		/// </summary>
		protected ISqlPredicate VisitNotOperand(SqlPredicate.Not predicate)
		{
			var saveInsidePredicate = IsInsidePredicate;
			var saveAllow           = _allowOptimize;

			IsInsidePredicate = true;
			_allowOptimize    = predicate.Predicate;
			var newInner      = (ISqlPredicate)Visit(predicate.Predicate);
			IsInsidePredicate = saveInsidePredicate;
			_allowOptimize    = saveAllow;

			return newInner;
		}

		protected internal override IQueryElement VisitNotPredicate(SqlPredicate.Not predicate)
		{
			if (predicate.Predicate.CanInvert(NullabilityContext))
			{
				return Visit(predicate.Predicate.Invert(NullabilityContext));
			}

			var saveInsidePredicate = IsInsidePredicate;
			var saveAllow           = _allowOptimize;

			IsInsidePredicate     = true;
			_allowOptimize        = predicate.Predicate;
			var newInnerPredicate = (ISqlPredicate)Visit(predicate.Predicate);
			IsInsidePredicate     = saveInsidePredicate;
			_allowOptimize        = saveAllow;

			if (newInnerPredicate.CanInvert(NullabilityContext))
			{
				return Visit(newInnerPredicate.Invert(NullabilityContext));
			}

			if (!ReferenceEquals(newInnerPredicate, predicate.Predicate))
			{
				if (GetVisitMode(predicate) == VisitMode.Transform)
				{
					return new SqlPredicate.Not(newInnerPredicate);
				}

				predicate.Modify(newInnerPredicate);
			}

			return predicate;
		}

		/// <summary>
		/// Cancels a shift against the difference it was built from: <c>start + (end - start)</c> is <c>end</c>.
		/// </summary>
		/// <remarks>
		/// Worth doing here rather than leaving to each provider, because it removes the arithmetic entirely - the
		/// result needs no interval type, no date addition and no lowering at all, so it works even where the
		/// provider could express none of those. Both operands have to be the same expression for the terms to
		/// cancel, which is what the comparison checks.
		/// </remarks>
		protected internal override IQueryElement VisitSqlTemporalArithmeticExpression(SqlTemporalArithmeticExpression element)
		{
			var newElement = base.VisitSqlTemporalArithmeticExpression(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			if (QueryHelper.UnwrapNullablity(element.Interval) is SqlIntervalDifferenceExpression difference)
			{
				var temporal = QueryHelper.UnwrapNullablity(element.Temporal);

				// start + (end - start) is end, and end - (end - start) is start. Both operands have to be the
				// same expression for the terms to cancel, which is what the comparison checks.
				var remaining =
					!element.IsSubtract && difference.Start.Equals(temporal, SqlQuery.SqlExtensions.DefaultComparer) ? difference.End
					: element.IsSubtract && difference.End.Equals(temporal, SqlQuery.SqlExtensions.DefaultComparer)  ? difference.Start
					: null;

				if (remaining != null)
				{
					// The term that cancels is the shifted value itself, and the expression was NULL whenever it
					// was - while the endpoint left standing need not be. So its absence is carried by a condition
					// rather than dropped with it; where it cannot be absent, nothing needs carrying.
					//
					// Kept as a fold in both cases because that is the whole point of this rule: what replaces the
					// expression needs no interval type, no date addition and no lowering, so it still works on a
					// provider that could express none of those. Blocking the fold instead would refuse the query
					// there - and refuse a shape that was answered before durations were translated at all.
					if (!element.Temporal.CanBeNullable(NullabilityContext))
						return Visit(remaining);

					return Visit(new SqlConditionExpression(
						new SqlPredicate.IsNull(element.Temporal, false),
						new SqlValue(element.Type, null),
						remaining));
				}
			}

			return newElement;
		}

		protected internal override IQueryElement VisitSqlBinaryExpression(SqlBinaryExpression element)
		{
			var newElement = base.VisitSqlBinaryExpression(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			if (TryEvaluateNoParameters(element, out var evaluatedValue))
				return new SqlValue(QueryHelper.GetDbDataType(element, MappingSchema), evaluatedValue);

			switch (element.Operation)
			{
				case "+":
				{
					var v1 = TryEvaluateNoParameters(element.Expr1, out var value1);
					if (v1)
					{
						switch (value1)
						{
							case short   h when h == 0  :
							case int     i when i == 0  :
							case long    l when l == 0  :
							case decimal d when d == 0  :
							{
								var elementType = QueryHelper.GetDbDataType(element, MappingSchema);
								var expr2Type   = QueryHelper.GetDbDataType(element.Expr2, MappingSchema);
								if (!elementType.EqualsDbOnly(expr2Type))
									return new SqlCastExpression(element.Expr2, elementType, null);
								return element.Expr2;
							}
						}
					}

					var v2 = TryEvaluateNoParameters(element.Expr2, out var value2);
					if (v2)
					{
						switch (value2)
						{
							case int vi when vi == 0 : return element.Expr1;
							case int vi when
								element.Expr1    is SqlBinaryExpression be1                             &&
								TryEvaluateNoParameters(be1.Expr2, out var be1v2) &&
								                        be1v2 is int be1v2i :
							{
								switch (be1.Operation)
								{
									case "+":
									{
										var value = be1v2i + vi;

										if (value == 0) return be1.Expr1;

										var oper  = be1.Operation;

										if (value < 0)
										{
											value = -value;
											oper  = "-";
										}

										return new SqlBinaryExpression(element.SystemType, be1.Expr1, oper, QueryHelper.CreateSqlValue(value, element, MappingSchema), element.Precedence);
									}

									case "-":
									{
										var value = be1v2i - vi;

										if (value == 0) return be1.Expr1;

										var oper  = be1.Operation;

										if (value < 0)
										{
											value = -value;
											oper  = "+";
										}

										return new SqlBinaryExpression(element.SystemType, be1.Expr1, oper, QueryHelper.CreateSqlValue(value, element, MappingSchema), element.Precedence);
									}
								}

								break;
							}
						}
					}

					if (v1 && v2)
					{
						if (value1 is int i1 && value2 is int i2) return QueryHelper.CreateSqlValue(i1 + i2, element, MappingSchema);
					}

					break;
				}

				case "-":
				{
					var v2 = TryEvaluateNoParameters(element.Expr2, out var value2);
					if (v2)
					{
						switch (value2)
						{
							case int vi when vi == 0 : return element.Expr1;
							case int vi when
								element.Expr1 is SqlBinaryExpression be1 &&
								TryEvaluateNoParameters(be1.Expr2, out var be1v2) &&
								be1v2 is int be1v2i :
							{
								switch (be1.Operation)
								{
									case "+":
									{
										var value = be1v2i - vi;

										if (value == 0) return be1.Expr1;

										var oper  = be1.Operation;

										if (value < 0)
										{
											value = -value;
											oper  = "-";
										}

										return new SqlBinaryExpression(element.SystemType, be1.Expr1, oper, QueryHelper.CreateSqlValue(value, element, MappingSchema), element.Precedence);
									}

									case "-":
									{
										var value = be1v2i + vi;

										if (value == 0) return be1.Expr1;

										var oper  = be1.Operation;

										if (value < 0)
										{
											value = -value;
											oper  = "+";
										}

										return new SqlBinaryExpression(element.SystemType, be1.Expr1, oper, QueryHelper.CreateSqlValue(value, element, MappingSchema), element.Precedence);
									}
								}

								break;
							}
						}
					}

					if (v2 && TryEvaluateNoParameters(element.Expr1, out var value1))
					{
						if (value1 is int i1 && value2 is int i2) return QueryHelper.CreateSqlValue(i1 - i2, element, MappingSchema);
					}

					break;
				}

				case "*":
				{
					var v1 = TryEvaluateNoParameters(element.Expr1, out var value1);
					if (v1)
					{
						switch (value1)
						{
							case int i when i == 0 : return QueryHelper.CreateSqlValue(0, element, MappingSchema);
							case int i when i == 1 : return element.Expr2;
							case int i when
								element.Expr2    is SqlBinaryExpression be2 &&
string.Equals(be2.Operation, "*", StringComparison.Ordinal) &&
								TryEvaluateNoParameters(be2.Expr1, out var be2v1)  &&
								be2v1 is int bi :
							{
								return new SqlBinaryExpression(be2.SystemType, QueryHelper.CreateSqlValue(i * bi, element, MappingSchema), "*", be2.Expr2);
							}
						}
					}

					var v2 = TryEvaluateNoParameters(element.Expr2, out var value2);
					if (v2)
					{
						switch (value2)
						{
							case int i when i == 0 : return QueryHelper.CreateSqlValue(0, element, MappingSchema);
							case int i when i == 1 : return element.Expr1;
						}
					}

					if (v1 && v2)
					{
						switch (value1)
						{
							case int    i1 when value2 is int    i2 : return QueryHelper.CreateSqlValue(i1 * i2, element, MappingSchema);
							case int    i1 when value2 is double d2 : return QueryHelper.CreateSqlValue(i1 * d2, element, MappingSchema);
							case double d1 when value2 is int    i2 : return QueryHelper.CreateSqlValue(d1 * i2, element, MappingSchema);
							case double d1 when value2 is double d2 : return QueryHelper.CreateSqlValue(d1 * d2, element, MappingSchema);
						}
					}

					break;
				}
			}

			return element;
		}

		protected internal override IQueryElement VisitSqlConcatExpression(SqlConcatExpression element)
		{
			var newElement = base.VisitSqlConcatExpression(element);
			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			var operands = element.Expressions;

			if (!ConcatNeedsFolding(operands))
				return element;

			List<ISqlExpression>? folded = null;
			string?               pending = null;

			void EnsureFolded(int upTo)
			{
				if (folded != null)
					return;
				folded = new List<ISqlExpression>(operands.Length);
				for (var j = 0; j < upTo; j++)
					folded.Add(operands[j]);
			}

			void FlushPending()
			{
				if (pending == null || folded == null)
					return;
				folded.Add(new SqlValue(pending));
				pending = null;
			}

			for (var i = 0; i < operands.Length; i++)
			{
				var operand = operands[i];

				if (TryEvaluateNoParameters(operand, out var value))
				{
					if (value == null)
					{
						if (element.PreserveNull)
							return new SqlValue(QueryHelper.GetDbDataType(element, MappingSchema), null);

						// PreserveNull=false: ConvertConcat wraps each operand in Coalesce(.., '')
						// to match string.Concat null-as-empty semantics — an evaluated NULL is
						// functionally an empty string. Drop.
						EnsureFolded(i);
						continue;
					}

					if (value is string s)
					{
						if (s.Length == 0)
						{
							EnsureFolded(i);
							continue;
						}

						EnsureFolded(i);
						pending = pending == null ? s : pending + s;
						continue;
					}

					// Non-string evaluable constant — leave as-is so the SQL builder emits the
					// correct CAST. (Pre-stringifying changes the emitted literal's SQL type.)
				}

				if (folded != null)
				{
					FlushPending();
					folded.Add(operand);
				}
			}

			if (folded == null)
				return element;

			FlushPending();

			if (folded.Count == 0)
				return new SqlValue(QueryHelper.GetDbDataType(element, MappingSchema), string.Empty);

			if (folded.Count == 1)
				return folded[0];

			return NotifyReplaced(new SqlConcatExpression(element.PreserveNull, folded.ToArray()), element);
		}

		static readonly DbDataType _concatLiteralType = new(typeof(string));

		// Mirrors the fold loop in VisitSqlConcatExpression: true when it would emit anything other than the
		// same operands. Without it a lone literal is rebuilt on every pass and the fold never reaches a fixpoint.
		bool ConcatNeedsFolding(ISqlExpression[] operands)
		{
			var previousIsLiteral = false;

			foreach (var operand in operands)
			{
				if (TryEvaluateNoParameters(operand, out var value))
				{
					if (value is null)
						return true;

					if (value is string s)
					{
						if (s.Length == 0 || previousIsLiteral || operands.Length == 1)
							return true;

						if (operand is not SqlValue { Value: string } literal || literal.ValueType != _concatLiteralType)
							return true;

						previousIsLiteral = true;
						continue;
					}
				}

				previousIsLiteral = false;
			}

			return false;
		}

		protected internal override IQueryElement VisitSqlCastExpression(SqlCastExpression element)
		{
			if (!element.IsMandatory)
			{
				var from = element.FromType?.Type ?? QueryHelper.GetDbDataType(element.Expression, MappingSchema);

				if (element.SystemType == typeof(object) || from.EqualsDbOnly(element.Type))
					return element.Expression;

				if (element.Expression is SqlCastExpression { IsMandatory: false } castOther)
				{
					var dbType = castOther.FromType?.Type ?? QueryHelper.GetDbDataType(castOther.Expression, MappingSchema);
					if (element.Type.EqualsDbOnly(dbType) && IsLosslessConversion(dbType, castOther.Type))
						return castOther.Expression;
				}
			}

			if (element.Expression is not SelectQuery { Select.Columns: [{ Expression: var columnExpression }] } selectQuery)
				return base.VisitSqlCastExpression(element);

			var newExpression = (ISqlExpression)Visit(new SqlCastExpression(columnExpression, element.ToType, element.FromType, isMandatory: element.IsMandatory));

			if (GetVisitMode(selectQuery) == VisitMode.Modify)
			{
				selectQuery.Select.Columns[0].Expression = newExpression;

				return selectQuery;
			}
			else
			{
				NotifyReplaced(newExpression, columnExpression);

				// newExpression was built from columnExpression, so it CONTAINS it. The mapping above rewrites every
				// columnExpression to newExpression — including the one nested inside newExpression, which would make
				// newExpression its own descendant (an AST cycle). Under the old two-visitor design the optimizer and the
				// convert held separate replacement maps, so this rewrite never reached the convert-produced innards of
				// newExpression; the merged single-map visitor needs the guard made explicit. Mark newExpression terminal so
				// the map is not re-applied inside it — it was already fully visited when built above.
				NotifyReplaced(newExpression, newExpression);

				var query = VisitSqlQuery(selectQuery);

				return query;
			}
		}

		// A cast pair folds back to its operand only when the round trip keeps every value: (double)(int)x truncates. An unknown
		// pair keeps both casts, and the provider's casts then decide its value.
		static bool IsLosslessConversion(DbDataType from, DbDataType to)
		{
			if (from.EqualsDbOnly(to))
				return true;

			if (to.DataType.IsTextType())
			{
				// A value's round trip through text is the identity, whatever the text's declared length: a provider's casts need
				// not read their own text back (#6071), and SQL Server writes a float with 6 digits.
				if (!from.DataType.IsTextType())
					return true;

				return (to.Length == null || from.Length is int fromLength && to.Length >= fromLength)
					&& (!IsUnicode(from.DataType) || IsUnicode(to.DataType));
			}

			if (IntegerDigits(from.DataType) is int fromDigits)
			{
				// An unchecked C# conversion keeps the low-order bits, so a round trip through an integer as wide is the identity
				// whatever the signs: (int)(uint)x == x.
				if (IntegerDigits(to.DataType) != null)
					return IntegerWidth(to.DataType) >= IntegerWidth(from.DataType);

				if (to.DataType == DataType.Double)
					return IntegerWidth(from.DataType) <= 32;

				if (to.DataType == DataType.Single)
					return IntegerWidth(from.DataType) <= 16;

				// A C# conversion to decimal is typed with the mapping's default (Decimal(18,10) on SQL Server), which says nothing
				// about the value: a decimal holds any integer of up to 28 digits.
				return IsDecimal(to.DataType) && (fromDigits <= 28 || to.Precision is int precision && precision - (to.Scale ?? 0) >= fromDigits);
			}

			// As for an integer, (decimal) of a floating value is typed with the mapping's default; folding answers the value
			// itself, as master did, where C# would round it to 15 / 7 significant digits.
			if (from.DataType is DataType.Double or DataType.Single && IsDecimal(to.DataType))
				return true;

			if (from.DataType == DataType.Single)
				return to.DataType == DataType.Double;

			if (IsDecimal(from.DataType) && IsDecimal(to.DataType))
			{
				return from.Precision is int fromPrecision && from.Scale is int fromScale
					&& to.Precision   is int toPrecision   && to.Scale   is int toScale
					&& toScale >= fromScale && toPrecision - toScale >= fromPrecision - fromScale;
			}

			return false;

			static int IntegerWidth(DataType type) => type switch
			{
				DataType.SByte  or DataType.Byte    => 8,
				DataType.Int16  or DataType.UInt16  => 16,
				DataType.Int32  or DataType.UInt32  => 32,
				DataType.Int64  or DataType.UInt64  => 64,
				DataType.Int128 or DataType.UInt128 => 128,
				_                                   => 256,
			};

			static int? IntegerDigits(DataType type) => type switch
			{
				DataType.SByte   or DataType.Byte    => 3,
				DataType.Int16   or DataType.UInt16  => 5,
				DataType.Int32   or DataType.UInt32  => 10,
				DataType.Int64                       => 19,
				DataType.UInt64                      => 20,
				DataType.Int128  or DataType.UInt128 => 39,
				DataType.Int256                      => 77,
				DataType.UInt256                     => 78,
				_                                    => null,
			};

			static bool IsDecimal(DataType type) => type is DataType.Decimal or DataType.Money or DataType.SmallMoney
				or DataType.Decimal32 or DataType.Decimal64 or DataType.Decimal128 or DataType.Decimal256;

			static bool IsUnicode(DataType type) => type is DataType.NChar or DataType.NVarChar or DataType.NText;
		}

		protected internal override IQueryElement VisitExistsPredicate(SqlPredicate.Exists predicate)
		{
			var optimized = base.VisitExistsPredicate(predicate);

			if (!ReferenceEquals(optimized, predicate))
				return Visit(optimized);

			var query = predicate.SubQuery;

			if (query.Select.Columns.Count > 0)
			{
				if (query.GroupBy.IsEmpty)
				{
					if (QueryHelper.IsAggregationQuery(query))
						return SqlPredicate.True;
				}
			}

			if (predicate.SubQuery is { HasNoTables: true, HasSetOperators: false, Where.SearchCondition.IsTrue: true, HasGroupBy: false, HasHaving: false, IsLimited: false })
			{
				return predicate.IsNot ? SqlPredicate.False : SqlPredicate.True;
			}

			if (query.Where.SearchCondition.Predicates is [SqlPredicate.FalsePredicate firstPredicate])
			{
				return firstPredicate.MakeNot(predicate.IsNot);
			}

			return predicate;
		}

		protected internal override IQueryElement VisitSqlFunction(SqlFunction element)
		{
			var newElement = base.VisitSqlFunction(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			if (element.DoNotOptimize)
				return element;

			if (TryEvaluate(element, out var value))
			{
				return QueryHelper.CreateSqlValue(value, QueryHelper.GetDbDataType(element, MappingSchema), element.Parameters);
			}

			newElement = OptimizeFunction(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			return element;
		}

		protected virtual IQueryElement OptimizeFunction(SqlFunction function)
		{
			if (function.Parameters.Length == 1 && function.Name is PseudoFunctions.TO_LOWER or PseudoFunctions.TO_UPPER)
			{
				var argument = function.Parameters[0];

				// Adjacent nested case conversion (Lower(Lower(x)), Lower(Upper(x)), …): the outer call wins.
				if (argument is SqlFunction { Parameters.Length: 1, Name: PseudoFunctions.TO_LOWER or PseudoFunctions.TO_UPPER } func)
				{
					return func.WithName(function.Name);
				}

				// Redundant outer wrap: the argument is already produced by the same case conversion,
				// possibly through case-preserving layers (nullability annotations, string casts) that a
				// provider's Guid→string translator inserts between the two calls, e.g.
				//   Lower(Cast(Lower(x) AS VarChar(36))) -> Cast(Lower(x) AS VarChar(36))   (Firebird)
				//   Lower(«not-null»(Lower(x)))          -> «not-null»(Lower(x))            (Access)
				if (string.Equals(function.Name, PseudoFunctions.TO_LOWER, StringComparison.Ordinal) ? QueryHelper.IsLowerString(argument) : QueryHelper.IsUpperString(argument))
				{
					return argument;
				}
			}

			return function;
		}

		protected internal override IQueryElement VisitSqlCoalesceExpression(SqlCoalesceExpression element)
		{
			var newElement = base.VisitSqlCoalesceExpression(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			List<ISqlExpression>? newExpressions = null;

			for (var i = 0; i < element.Expressions.Length; i++)
			{
				var expr = element.Expressions[i];

				if (QueryHelper.UnwrapNullablity(expr) is SqlCoalesceExpression inner)
				{
					if (newExpressions == null)
					{
						newExpressions = new List<ISqlExpression>(element.Expressions.Length + inner.Expressions.Length - 1);
						newExpressions.AddRange(element.Expressions.Take(i));
					}

					newExpressions.AddRange(inner.Expressions);
				}
				else if (!NullabilityContext.IsEmpty && !expr.CanBeNullable(NullabilityContext) && i != element.Expressions.Length - 1)
				{
					if (newExpressions == null)
					{
						newExpressions = new List<ISqlExpression>(element.Expressions.Length);
						newExpressions.AddRange(element.Expressions.Take(i));
					}

					newExpressions.Add(expr);

					// chain terminated early
					break;
				}
				else 
				{
					newExpressions?.Add(expr);
				}
			}

			return newExpressions switch
			{
				[{ } expr] => expr,
				{ Count: > 1 } => Visit(new SqlCoalesceExpression([.. newExpressions])),
				_ => element,
			};
		}

		protected internal override IQueryElement VisitIsNullPredicate(SqlPredicate.IsNull predicate)
		{
			var newPredicate = base.VisitIsNullPredicate(predicate);

			if (!ReferenceEquals(newPredicate, predicate))
				return Visit(newPredicate);

			if (NullabilityContext.IsEmpty)
				return predicate;

			if (!_doNotOptimizeNulls && !predicate.Expr1.CanBeNullableOrUnknown(NullabilityContext, false))
			{
				//TODO: Exception for Row, find time to analyze why it's needed
				if (predicate.Expr1.ElementType != QueryElementType.SqlRow)
					return SqlPredicate.MakeBool(predicate.IsNot);
			}

			if (TryEvaluate(predicate.Expr1, out var value))
			{
				return SqlPredicate.MakeBool((value == null) != predicate.IsNot);
			}

			using (var reducer = ReduceIsNullExpressionVisitor.Pool.Allocate())
			{
				newPredicate = reducer.Value.Reduce(NullabilityContext, predicate);
			}

			if (!ReferenceEquals(newPredicate, predicate))
				return Visit(newPredicate);

			return predicate;
		}

		protected internal override IQueryElement VisitSqlOrderByItem(SqlOrderByItem element)
		{
			var newElement = (SqlOrderByItem)base.VisitSqlOrderByItem(element);

			// A non-nullable ordering key has no NULLs, so the requested NULLS FIRST/LAST position is a no-op.
			// Dropping it keeps generated SQL clean and avoids the CASE-WHEN emulation key on providers that
			// lack native NULLS ordering.
			if (newElement.NullsPosition != Sql.NullsPosition.None
				&& !NullabilityContext.IsEmpty
				&& !newElement.Expression.CanBeNullable(NullabilityContext))
			{
				return new SqlOrderByItem(newElement.Expression, newElement.IsDescending, newElement.IsPositioned, Sql.NullsPosition.None);
			}

			return newElement;
		}

		protected internal override IQueryElement VisitSqlNullabilityExpression(SqlNullabilityExpression element)
		{
			var newNode = base.VisitSqlNullabilityExpression(element);

			if (!ReferenceEquals(newNode, element))
				return Visit(newNode);

			if (element.SqlExpression is SqlNullabilityExpression nullabilityExpression)
			{
				return SqlNullabilityExpression.ApplyNullability(nullabilityExpression.SqlExpression,
					element.CanBeNullable(NullabilityContext));
			}

			var inner = element.SqlExpression;
			while (inner is SqlCastExpression cast)
			{
				inner = cast.Expression;
			}

			if (inner is SqlValue or SqlParameter or SqlSearchCondition)
				return element.SqlExpression;

			return element;
		}

		protected internal override IQueryElement VisitExprPredicate(SqlPredicate.Expr predicate)
		{
			var result = base.VisitExprPredicate(predicate);

			if (!ReferenceEquals(result, predicate))
				return Visit(result);

			if (predicate.Expr1 is ISqlPredicate inner)
				return inner;

			return predicate;
		}

		protected internal override IQueryElement VisitExprExprPredicate(SqlPredicate.ExprExpr predicate)
		{
			var saveInsidePredicate = IsInsidePredicate;
			IsInsidePredicate       = true;
			var newElement          = base.VisitExprExprPredicate(predicate);
			IsInsidePredicate       = saveInsidePredicate;

			if (!ReferenceEquals(newElement, predicate))
				return Visit(newElement);

			// With this run's parameter values, as an enclosing search condition or CASE folds it: a provider lowers the comparison
			// right after (SQLite's strftime), and the lowered form no longer evaluates. Under LikeSql the fold ignores the
			// UnknownAsValue an inverted ordering comparison carries, as Reduce does, so a NULL operand folds to FALSE.
			var evaluated = predicate.UnknownAsValue != null && DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeSql
				? new SqlPredicate.ExprExpr(predicate.Expr1, predicate.Operator, predicate.Expr2, null)
				: predicate;

			if (TryEvaluate(evaluated, out var value) && value is bool boolValue)
			{
				return SqlPredicate.MakeBool(boolValue);
			}

			// Optimize-only passes that opt in (the aggregation builder). On the render path this is off, and
			// SqlExpressionConvertVisitor.VisitExprExprPredicate reduces AFTER lowering instead — the reduce needs converted
			// structure, which is what made the old late reduce pass necessary in the first place.
			if (_reducePredicates)
			{
				var reduced = ReduceExprExprPredicate(predicate);

				if (!ReferenceEquals(reduced, predicate))
					return Visit(reduced);
			}

			var expr = predicate;

			if (expr.Operator is SqlPredicate.Operator.Equal or SqlPredicate.Operator.NotEqual)
			{
				// A parameter's value is bound only on a per-run render, which BasicSqlOptimizer.IsParameterDependedElement
				// selects for this comparison, so the fold reads it there. Where it is not bound, the `is not SqlParameter`
				// guards keep the parameter out of a predicate: that would lower `(A = B) = @p` to an inverted comparison on
				// engines with no boolean type (Firebird 2.5).
				if (expr.UnknownAsValue == null)
				{
					if (expr.Expr2 is ISqlPredicate expr2Predicate)
					{
						var boolValue1 = QueryHelper.GetBoolValue(expr.Expr1, EvaluationContext);
						if (boolValue1 != null)
						{
							var isNot       = boolValue1.Value != (expr.Operator == SqlPredicate.Operator.Equal);
							var transformed = expr2Predicate.MakeNot(isNot);

							return transformed;
						}
						else if (expr.Expr1 is not ISqlPredicate && QueryHelper.UnwrapNullablity(expr.Expr1) is not SqlParameter)
						{
							return new SqlPredicate.ExprExpr(new SqlSearchCondition(false, canBeUnknown: null, new SqlPredicate.Expr(expr.Expr1)), expr.Operator, expr.Expr2, expr.UnknownAsValue);
						}
					}

					if (expr.Expr1 is ISqlPredicate expr1Predicate)
					{
						var boolValue2 = QueryHelper.GetBoolValue(expr.Expr2, EvaluationContext);
						if (boolValue2 != null)
						{
							var isNot       = boolValue2.Value != (expr.Operator == SqlPredicate.Operator.Equal);
							var transformed = expr1Predicate.MakeNot(isNot);
							return transformed;
						}
						else if (expr.Expr2 is not ISqlPredicate && QueryHelper.UnwrapNullablity(expr.Expr2) is not SqlParameter)
						{
							return new SqlPredicate.ExprExpr(expr.Expr1, expr.Operator, new SqlSearchCondition(false, canBeUnknown: null, new SqlPredicate.Expr(expr.Expr2)), expr.UnknownAsValue);
						}
					}
				}

				if (QueryHelper.UnwrapNullablity(predicate.Expr1) is SqlValue { Value: null })
				{
					return Visit(new SqlPredicate.IsNull(predicate.Expr2, expr.Operator == SqlPredicate.Operator.NotEqual));
				}

				if (QueryHelper.UnwrapNullablity(predicate.Expr2) is SqlValue { Value: null })
				{
					return Visit(new SqlPredicate.IsNull(predicate.Expr1, expr.Operator == SqlPredicate.Operator.NotEqual));
				}
			}

			switch (expr.Operator)
			{
				case SqlPredicate.Operator.Equal          :
				case SqlPredicate.Operator.NotEqual       :
				case SqlPredicate.Operator.Greater        :
				case SqlPredicate.Operator.GreaterOrEqual :
				case SqlPredicate.Operator.Less           :
				case SqlPredicate.Operator.LessOrEqual    :
				{
					var newPredicate = OptimizeExpExprPredicate(expr);
					if (!ReferenceEquals(newPredicate, expr))
						return Visit(newPredicate);

					break;
				}
			}

			return predicate;
		}

		protected internal override IQueryElement VisitSqlWhereClause(SqlWhereClause element)
		{
			var newElement = base.VisitSqlWhereClause(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			// Ensure top level is always AND

			if (element.SearchCondition.IsOr)
			{
				SqlSearchCondition newSearchCondition = element.SearchCondition.Predicates switch
				{
					[]       => new SqlSearchCondition(false, canBeUnknown: null),
					[var p0] => new SqlSearchCondition(false, canBeUnknown: null, p0),
					_        => new SqlSearchCondition(false, canBeUnknown: null, element.SearchCondition),
				};

				if (GetVisitMode(element) == VisitMode.Modify)
				{
					element.SearchCondition = newSearchCondition;
				}
				else
				{
					return new SqlWhereClause(newSearchCondition);
				}
			}

			return element;
		}

		protected internal override IQueryElement VisitInSubQueryPredicate(SqlPredicate.InSubQuery predicate)
		{
			var saveIsValue         = _isValueInsidePredicate;
			_isValueInsidePredicate = true;
			var optmimized          = base.VisitInSubQueryPredicate(predicate);
			_isValueInsidePredicate = saveIsValue;

			if (!ReferenceEquals(optmimized, predicate))
				return Visit(optmimized);

			if (predicate.SubQuery.Where.SearchCondition.Predicates is [SqlPredicate.FalsePredicate firstPredicate])
			{
				return firstPredicate.MakeNot(predicate.IsNot);
			}

			return predicate;
		}

		protected internal override IQueryElement VisitInListPredicate(SqlPredicate.InList predicate)
		{
			var saveIsValue         = _isValueInsidePredicate;
			_isValueInsidePredicate = true;
			var newElement          = base.VisitInListPredicate(predicate);
			_isValueInsidePredicate = saveIsValue;

			if (!ReferenceEquals(newElement, predicate))
				return Visit(newElement);

			if (_reducePredicates)
			{
				var reduced = ReduceInListPredicate(predicate);

				if (!ReferenceEquals(reduced, predicate))
					return Visit(reduced);
			}

			if (EvaluationContext.ParameterValues == null)
			{
				return predicate;
			}

			if (predicate.Values is [SqlParameter valuesParam] && EvaluationContext.ParameterValues!.TryGetValue(valuesParam, out var parameterValue))
			{
				switch (parameterValue.ProviderValue)
				{
					case null:
						return SqlPredicate.MakeBool(predicate.IsNot);

					// Be careful that string is IEnumerable, we don't want to handle x.In(string) here
					case string:
						break;
					case IEnumerable items:
					{
						if (predicate.Expr1 is not ISqlTableSource)
						{
							bool noValues = !items.Cast<object?>().Any();
							if (noValues)
								return SqlPredicate.MakeBool(predicate.IsNot);
						}

						break;
					}
				}
			}

			return predicate;
		}

		#region OptimizeExpExprPredicate

		static bool Compare(int v1, int v2, SqlPredicate.Operator op)
		{
			return op switch
			{
				SqlPredicate.Operator.Equal          => v1 == v2,
				SqlPredicate.Operator.NotEqual       => v1 != v2,
				SqlPredicate.Operator.Greater        => v1 > v2,
				SqlPredicate.Operator.NotLess or
				SqlPredicate.Operator.GreaterOrEqual => v1 >= v2,
				SqlPredicate.Operator.Less           => v1 < v2,
				SqlPredicate.Operator.NotGreater or
				SqlPredicate.Operator.LessOrEqual    => v1 <= v2,
				_                                    => throw new InvalidOperationException(),
			};
		}

		// The result of <> when exactly one side is NULL. LikeSqlExceptParameters reads only a NULL compared value as IS NOT NULL.
		bool IsNotEqualToNull(object? comparedValue)
		{
			return DataOptions.LinqOptions.CompareNulls switch
			{
				CompareNulls.LikeClr => true,
				CompareNulls.LikeSql => false,
				_                    => comparedValue is null,
			};
		}

		bool Compare(object? value1, object? value2, SqlPredicate.Operator op, out bool result)
		{
			if (op is SqlPredicate.Operator.NotEqual && (value1 is null) != (value2 is null))
			{
				result = IsNotEqualToNull(value2);

				// FALSE stands for UNKNOWN here, which an enclosing NOT must not turn into TRUE.
				return result || !IsUnknownDistinct;
			}

			if (value1 is IComparable comparable1 && value1.GetType() == value2?.GetType())
			{
				switch (op)
				{
					case SqlPredicate.Operator.Equal:          result = comparable1.CompareTo(value2) == 0; break;
					case SqlPredicate.Operator.NotEqual:       result = comparable1.CompareTo(value2) != 0; break;
					case SqlPredicate.Operator.Greater:        result = comparable1.CompareTo(value2) >  0; break;
					case SqlPredicate.Operator.GreaterOrEqual: result = comparable1.CompareTo(value2) >= 0; break;
					case SqlPredicate.Operator.Less:           result = comparable1.CompareTo(value2) <  0; break;
					case SqlPredicate.Operator.LessOrEqual:    result = comparable1.CompareTo(value2) <= 0; break;

					default:
					{
						result = false;
						return false;
					}
				}

				return true;
			}

			result = false;
			return false;
		}

		static void CombineOperator(ref SqlPredicate.Operator? current, SqlPredicate.Operator additional)
		{
			if (current == null)
			{
				current = additional;
				return;
			}

			if (current == additional)
				return;

			current = (current, additional) switch
			{
				(SqlPredicate.Operator.Equal, SqlPredicate.Operator.Greater) => 
					SqlPredicate.Operator.GreaterOrEqual,

				(SqlPredicate.Operator.Equal, SqlPredicate.Operator.Less) => 
					SqlPredicate.Operator.LessOrEqual,

				(SqlPredicate.Operator.Greater, SqlPredicate.Operator.Equal) => 
					SqlPredicate.Operator.GreaterOrEqual,

				(SqlPredicate.Operator.Less, SqlPredicate.Operator.Equal) => 
					SqlPredicate.Operator.LessOrEqual,

				(SqlPredicate.Operator.Greater, SqlPredicate.Operator.Less) => 
					SqlPredicate.Operator.NotEqual,

				(SqlPredicate.Operator.Less, SqlPredicate.Operator.Greater) => 
					SqlPredicate.Operator.NotEqual,

				_ => throw new InvalidOperationException(
					$"Operators `{current}` and `{additional}` cannot be combined."
				),
			};
		}

		static SqlPredicate.Operator SwapOperator(SqlPredicate.Operator op)
		{
			return op switch
			{
				SqlPredicate.Operator.Equal          => op,
				SqlPredicate.Operator.NotEqual       => op,
				SqlPredicate.Operator.Greater        => SqlPredicate.Operator.Less,
				SqlPredicate.Operator.NotLess        => SqlPredicate.Operator.NotGreater,
				SqlPredicate.Operator.GreaterOrEqual => SqlPredicate.Operator.LessOrEqual,
				SqlPredicate.Operator.Less           => SqlPredicate.Operator.Greater,
				SqlPredicate.Operator.NotGreater     => SqlPredicate.Operator.NotLess,
				SqlPredicate.Operator.LessOrEqual    => SqlPredicate.Operator.GreaterOrEqual,
				_                                    => throw new InvalidOperationException(),
			};
		}

		FoldCopyVisitor? _foldCopyVisitor;

		private protected ISqlPredicate CopyForFold(ISqlPredicate predicate)
		{
			_foldCopyVisitor ??= new FoldCopyVisitor();

			var copy = (ISqlPredicate)_foldCopyVisitor.Clone(predicate, static e => e is not (SqlFieldBase or SqlColumn or ISqlTableSource));
			_foldCopyVisitor.Cleanup();

			return copy;
		}

		/// <summary>
		/// Copies a predicate for a fold without entering its subqueries: a subquery reduces the same way whichever fold reaches
		/// it first, and copying one would leave the copies sharing its table sources.
		/// </summary>
		sealed class FoldCopyVisitor : SqlQueryCloneVisitor
		{
			protected internal override IQueryElement VisitSqlQuery(SelectQuery selectQuery) => selectQuery;
		}

		ISqlPredicate? ProcessComparisonWithCase(ISqlExpression other, ISqlExpression valueExpression, SqlPredicate.Operator op, bool? comparisonUnknownAsValue)
		{
			var unwrappedOther = QueryHelper.UnwrapNullablity(other);
			var unwrappedValue = QueryHelper.UnwrapNullablity(valueExpression);

			var isNot = op == SqlPredicate.Operator.NotEqual;

			if (unwrappedOther is SqlConditionExpression sqlConditionExpression)
			{
				var otherEvaluated = TryEvaluateNoParameters(unwrappedValue, out var otherVal);
				var trueEvaluated  = TryEvaluateNoParameters(sqlConditionExpression.TrueValue, out var trueVal);
				var falseEvaluated = TryEvaluateNoParameters(sqlConditionExpression.FalseValue, out var falseVal);

				if (otherEvaluated && (trueEvaluated || falseEvaluated))
				{
					var values = new[] { otherVal, trueVal, falseVal };

					if (ReconcileEnumValues([unwrappedValue, sqlConditionExpression.TrueValue, sqlConditionExpression.FalseValue], [otherEvaluated, trueEvaluated, falseEvaluated], values, op))
					{
						otherVal = values[0];
						trueVal  = values[1];
						falseVal = values[2];
					}
					else
					{
						otherEvaluated = false;
					}
				}

				var likeClr = DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeClr;

				// Outside CLR semantics a comparison with NULL is UNKNOWN, which a fold by values doesn't give. The exception is
				// LikeSqlExceptParameters, which reads = and <> with a NULL compared value as a null check.
				var nullsAsValues = likeClr
					|| otherEvaluated && otherVal == null && op is SqlPredicate.Operator.Equal or SqlPredicate.Operator.NotEqual
						&& DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeSqlExceptParameters;

				// Where nothing encloses the comparison, UNKNOWN filters rows as FALSE does. <> is excluded: over a NULL literal it
				// would become a null check.
				var foldByValues = nullsAsValues
					|| !IsUnknownDistinct && !isNot && !(otherEvaluated && otherVal == null)
					|| !(otherEvaluated && otherVal == null || trueEvaluated && trueVal == null || falseEvaluated && falseVal == null);

				// An inverted ordering comparison is true for a NULL operand: !(NULL >= 5) became NULL < 5.
				var isInvertedOrdering = op is not (SqlPredicate.Operator.Equal or SqlPredicate.Operator.NotEqual) && comparisonUnknownAsValue == true;

				bool? unknownAsValue = nullsAsValues ? isNot || isInvertedOrdering : null;

				if (foldByValues && otherEvaluated && trueEvaluated && falseEvaluated
					&& !Equals(otherVal, trueVal) && !Equals(otherVal, falseVal))
				{
					if (op == SqlPredicate.Operator.Equal)
					{
						return SqlPredicate.False;
					}
					else if (op == SqlPredicate.Operator.NotEqual)
					{
						return SqlPredicate.True;
					}
				}

				if (foldByValues && !CanConditionBeUnknown(sqlConditionExpression.Condition))
				{
					// A NULL equals itself only in CLR.
					if (op is SqlPredicate.Operator.Equal or SqlPredicate.Operator.NotEqual
						&& (likeClr || !valueExpression.CanBeNullable(NullabilityContext)))
					{
						if (sqlConditionExpression.TrueValue.Equals(unwrappedValue) && falseEvaluated)
						{
							return CompareWithSameValue(isNot, sqlConditionExpression.FalseValue, falseVal);
						}

						if (sqlConditionExpression.FalseValue.Equals(unwrappedValue) && trueEvaluated)
						{
							return CompareWithSameValue(!isNot, sqlConditionExpression.TrueValue, trueVal);
						}

						// One result is the compared value itself. The other one can still be equal to it.
						ISqlPredicate CompareWithSameValue(bool negateCondition, ISqlExpression otherResult, object? otherResultValue)
						{
							var condition = sqlConditionExpression.Condition.MakeNot(negateCondition);

							// The null check of a NULL result adds nothing to a condition that already gives its answer for a NULL value.
							if (otherResultValue == null && (!valueExpression.CanBeNullable(NullabilityContext) || GetResultForNull(condition, unwrappedValue) == !isNot))
								return condition;

							return new SqlSearchCondition(!isNot)
								.Add(condition)
								.Add(new SqlPredicate.ExprExpr(otherResult, op, valueExpression, unknownAsValue));
						}
					}

					if (otherEvaluated)
					{
						var convert = false;

						if (trueEvaluated)
						{
							if ((trueVal != null || op is SqlPredicate.Operator.Equal or SqlPredicate.Operator.NotEqual)
								&& Equals(otherVal, trueVal))
							{
								if (ReduceOp(op))
								{
									var sc = new SqlSearchCondition(true)
									.Add(sqlConditionExpression.Condition)
									.Add(new SqlPredicate.ExprExpr(sqlConditionExpression.FalseValue, op, valueExpression, unknownAsValue));

									return sc;
								}
								else
								{
									var sc = new SqlSearchCondition(false)
									.Add(sqlConditionExpression.Condition.MakeNot())
									.Add(new SqlPredicate.ExprExpr(sqlConditionExpression.FalseValue, op, valueExpression, unknownAsValue));

									return sc;
								}
							}

							convert = true;
						}

						if (falseEvaluated)
						{
							if ((falseVal != null || op is SqlPredicate.Operator.Equal or SqlPredicate.Operator.NotEqual)
								&& Equals(otherVal, falseVal))
							{
								if (ReduceOp(op))
								{
									var sc = new SqlSearchCondition(true)
									.Add(sqlConditionExpression.Condition.MakeNot())
									.Add(new SqlPredicate.ExprExpr(sqlConditionExpression.TrueValue, op, valueExpression, unknownAsValue));

									return sc;
								}
								else
								{
									var sc = new SqlSearchCondition(false)
									.Add(sqlConditionExpression.Condition)
									.Add(new SqlPredicate.ExprExpr(sqlConditionExpression.TrueValue, op, valueExpression, unknownAsValue));

									return sc;
								}
							}

							convert = true;
						}

						if (convert)
						{
							var sc = new SqlSearchCondition(true)
							.AddAnd( sub =>
								sub
									.Add(new SqlPredicate.ExprExpr(sqlConditionExpression.TrueValue, op, valueExpression, unknownAsValue))
									.Add(sqlConditionExpression.Condition)
							)
							.AddAnd( sub =>
								sub
									.Add(new SqlPredicate.ExprExpr(sqlConditionExpression.FalseValue, op, valueExpression, unknownAsValue))
									.Add(CopyForFold(sqlConditionExpression.Condition).MakeNot())
								);

							return sc;
						}

						static bool ReduceOp(SqlPredicate.Operator op)
						{
							// return A op A result
							return op switch
							{
								SqlPredicate.Operator.Equal => true,
								SqlPredicate.Operator.GreaterOrEqual => true,
								SqlPredicate.Operator.LessOrEqual => true,
								SqlPredicate.Operator.NotEqual => false,
								SqlPredicate.Operator.Greater => false,
								SqlPredicate.Operator.Less => false,
								_ => throw new InvalidOperationException($"Unexpected binary operator {op}"),
							};
						}
					}
				}
			}
			else if (unwrappedOther is SqlCaseExpression sqlCaseExpression)
			{
				// Try comparing by values

				if (TryEvaluateNoParameters(unwrappedValue, out var value))
				{
					var count          = sqlCaseExpression._cases.Count;
					var caseMatch      = new bool [count];
					var allEvaluatable = true;
					var elseMatch      = false;

					// [0] the compared value, [1..count] the CASE results, [count + 1] the ELSE
					var expressions = new IQueryElement?[count + 2];
					var evaluated   = new bool          [count + 2];
					var values      = new object?       [count + 2];

					expressions[0] = unwrappedValue;
					evaluated  [0] = true;
					values     [0] = value;

					for (var index = 0; index < count && allEvaluatable; index++)
					{
						expressions[index + 1] = sqlCaseExpression._cases[index].ResultExpression;
						evaluated  [index + 1] = allEvaluatable = TryEvaluateNoParameters(sqlCaseExpression._cases[index].ResultExpression, out values[index + 1]);
					}

					if (allEvaluatable)
					{
						expressions[count + 1] = sqlCaseExpression.ElseExpression;
						evaluated  [count + 1] = allEvaluatable = sqlCaseExpression.ElseExpression == null || sqlCaseExpression.ElseExpression.TryEvaluateExpression(EvaluationContext, out values[count + 1]);
					}

					allEvaluatable = allEvaluatable && ReconcileEnumValues(expressions, evaluated, values, op);

					if (allEvaluatable)
					{
						value = values[0];

						for (var index = 0; index < count; index++)
						{
							if (Compare(values[index + 1], value, op, out var result))
							{
								caseMatch[index] = result;
							}
							else
							{
								allEvaluatable = false;
								break;
							}
						}

						if (allEvaluatable)
						{
							if (Compare(values[count + 1], value, op, out var compareResult))
								elseMatch = compareResult;
							else
								allEvaluatable = false;
						}
					}

					if (allEvaluatable)
					{
						if (caseMatch.All(c => !c) && !elseMatch)
							return SqlPredicate.False;

						if (caseMatch.All(c => c) && elseMatch)
							return SqlPredicate.True;

						var resultCondition = new SqlSearchCondition(true);

						var notMatches = new List<ISqlPredicate>();
						for (int index = 0; index < caseMatch.Length; index++)
						{
							if (caseMatch[index])
							{
								// Nested in a predicate, the UNKNOWN of a matched condition isn't the FALSE the comparison gives.
								if (IsUnknownDistinct && CanConditionBeUnknown(sqlCaseExpression._cases[index].Condition))
									return null;

								var condition = new SqlSearchCondition(false)
									.Add(sqlCaseExpression._cases[index].Condition);

								if (notMatches.Count > 0)
								{
									var noneMatched = MakeNoneMatched(notMatches);
									if (noneMatched == null)
										return null;

									condition.Add(noneMatched);
								}

								resultCondition.Add(condition);
							}
							else
							{
								notMatches.Add(sqlCaseExpression._cases[index].Condition);
							}
						}

						if (elseMatch)
						{
							if (notMatches.Count == 0)
								return SqlPredicate.True;

							var noneMatched = MakeNoneMatched(notMatches);
							if (noneMatched == null)
								return null;

							resultCondition.Add(noneMatched);
						}

						return resultCondition;
					}
				}

			}

			return null;

			// An inverted ordering comparison carries UnknownAsValue in every mode, but only LikeClr applies it to nullable operands.
			// A CASE doesn't report the UNKNOWN of a predicate it returns.
			bool CanConditionBeUnknown(ISqlPredicate condition)
			{
				return condition.CanBeUnknown(NullabilityContext, false) || HasUnreportedUnknown(condition, NullabilityContext, false);
			}

			bool HasUnreportedUnknown(IQueryElement condition, NullabilityContext nullability, bool isNegated)
			{
				if (condition is SqlSearchCondition search)
				{
					// As in SqlSearchCondition.CanBeUnknown: x IS NOT NULL in an AND, or x IS NULL in an OR, decides the result for a NULL x.
					var notNull = new Dictionary<ISqlExpression, bool>(ISqlExpressionEqualityComparer.Instance);

					foreach (var predicate in search.Predicates)
					{
						if (predicate is SqlPredicate.IsNull isNull && isNull.IsNot != search.IsOr)
							notNull[isNull.Expr1] = false;
					}

					if (notNull.Count > 0)
						nullability = new NullabilityContext(nullability, notNull);
				}

				var found = false;

				condition.VisitParentFirst(e =>
				{
					// EXISTS is never UNKNOWN.
					if (found || e is SqlPredicate.Exists)
						return false;

					if (e is SqlSearchCondition nested && !ReferenceEquals(nested, condition))
					{
						found = HasUnreportedUnknown(nested, nullability, isNegated);
						return false;
					}

					if (e is SqlPredicate.Not not)
					{
						found = HasUnreportedUnknown(not.Predicate, nullability, !isNegated);
						return false;
					}

					if (e is SqlPredicate.IsTrue { IsNot: true } isNotTrue)
					{
						found = HasUnreportedUnknown(isNotTrue.Expr1, nullability, !isNegated);
						return false;
					}

					found = e switch
					{
						SqlConditionExpression conditional => IsUnknownResult(conditional.TrueValue) || IsUnknownResult(conditional.FalseValue),
						SqlCaseExpression caseExpression   => caseExpression.Cases.Any(c => IsUnknownResult(c.ResultExpression)) || IsUnknownResult(caseExpression.ElseExpression),
						SqlPredicate.ExprExpr { UnknownAsValue: not null } comparison
							=> DataOptions.LinqOptions.CompareNulls != CompareNulls.LikeClr
								&& (comparison.Expr1.CanBeNullable(nullability) || comparison.Expr2.CanBeNullable(nullability)),
						_                                  => false,
					};

					return !found;
				});

				return found;

				bool IsUnknownResult(ISqlExpression? result)
				{
					return result != null
						&& QueryHelper.UnwrapNullablity(result) is ISqlPredicate predicate
						&& predicate.CanBeUnknown(nullability, false)
						&& (DataOptions.LinqOptions.CompareNulls != CompareNulls.LikeClr || IsUnknownFalse(predicate, isNegated));
				}

				// In C# a predicate over NULL is false, so under a negation its UNKNOWN stands for TRUE. A CASE would take it for FALSE.
				bool IsUnknownFalse(ISqlPredicate predicate, bool negated)
				{
					return predicate switch
					{
						SqlPredicate.Not not                     => IsUnknownFalse(not.Predicate, !negated),
						SqlSearchCondition nested                => nested.Predicates.Exists(p => p.CanBeUnknown(nullability, false) && IsUnknownFalse(p, negated)),
						SqlPredicate.BaseNotExpr { IsNot: true } => negated,
						_                                        => !negated,
					};
				}
			}

			// The result of a condition that can't be UNKNOWN when the value is NULL, or null when the value doesn't decide it.
			bool? GetResultForNull(ISqlPredicate condition, ISqlExpression value)
			{
				switch (condition)
				{
					case SqlPredicate.Not not:
						return !GetResultForNull(not.Predicate, value);

					case SqlPredicate.IsNull isNull when IsValue(isNull.Expr1):
						return !isNull.IsNot;

					case SqlPredicate.ExprExpr { NotNullableExpr1: false, NotNullableExpr2: false } comparison
						when IsValue(comparison.Expr1) && !comparison.Expr2.CanBeNullable(NullabilityContext)
							|| IsValue(comparison.Expr2) && !comparison.Expr1.CanBeNullable(NullabilityContext):
					{
						return comparison.Operator switch
						{
							SqlPredicate.Operator.Equal    => false,
							SqlPredicate.Operator.NotEqual => true,
							_                              => comparison.UnknownAsValue,
						};
					}

					case SqlSearchCondition search:
					{
						var results = search.Predicates.ConvertAll(p => GetResultForNull(p, value));

						if (results.Contains(search.IsOr))
							return search.IsOr;

						return results.Contains(null) ? null : !search.IsOr;
					}

					default:
						return null;
				}

				bool IsValue(ISqlExpression expression) => QueryHelper.UnwrapNullablity(expression).Equals(value);
			}

			// CASE goes on to the next branch after an UNKNOWN condition, while NOT over it stays UNKNOWN.
			// Returns null when the conditions can't be negated without an UNKNOWN.
			// The conditions are copied: several branches use them, and reducing one in place would change the others.
			ISqlPredicate? MakeNoneMatched(List<ISqlPredicate> conditions)
			{
				if (conditions.TrueForAll(c => !CanConditionBeUnknown(c)))
					return new SqlSearchCondition(true, canBeUnknown: null, conditions.ConvertAll(CopyForFold)).MakeNot();

				// Only LikeClr replaces the UNKNOWN of an inverted comparison of nullable operands.
				if (DataOptions.LinqOptions.CompareNulls != CompareNulls.LikeClr)
					return null;

				var result = new SqlSearchCondition(false);

				foreach (var condition in conditions.ConvertAll(CopyForFold))
				{
					var inverted = condition.CanInvert(NullabilityContext) ? condition.Invert(NullabilityContext) : condition.MakeNot();

					if (inverted.CanBeUnknown(NullabilityContext, false))
						return null;

					result.Add(inverted);
				}

				return result;
			}
		}

		ISqlPredicate OptimizeIsTruePredicate(SqlPredicate.IsTrue isTrue)
		{
			if (TryEvaluateNoParameters(isTrue.Expr1, out var result) && result is bool boolValue)
			{
				return SqlPredicate.MakeBool(boolValue != isTrue.IsNot);
			}

			if (isTrue.Expr1 is SqlConditionExpression or SqlCaseExpression)
			{
				if (!isTrue.IsNot)
				{
					ISqlPredicate? predicate;

					// WithNull: X != false is true for a NULL X, while X = true isn't.
					if (isTrue.WithNull != true || !isTrue.Expr1.CanBeNullable(NullabilityContext))
						predicate = ProcessComparisonWithCase(isTrue.Expr1, isTrue.TrueValue, SqlPredicate.Operator.Equal, null);
					else if (!HasPredicateResult(isTrue.Expr1))
						predicate = ProcessComparisonWithCase(isTrue.Expr1, isTrue.FalseValue, SqlPredicate.Operator.NotEqual, true);
					// The UNKNOWN of a predicate result is false in C#, but both <> and IS NULL over the CASE would take it for a NULL.
					else
						return new SqlPredicate.IsTrue(ReplaceNullResults(isTrue.Expr1), isTrue.TrueValue, isTrue.FalseValue, false, false);

					if (predicate != null)
						return predicate.MakeNot(isTrue.IsNot);
				}
			}

			bool HasPredicateResult(ISqlExpression? expression)
			{
				if (expression == null)
					return false;

				return QueryHelper.UnwrapNullablity(expression) switch
				{
					SqlConditionExpression conditional => HasPredicateResult(conditional.TrueValue) || HasPredicateResult(conditional.FalseValue),
					SqlCaseExpression caseExpression   => caseExpression.Cases.Any(c => HasPredicateResult(c.ResultExpression)) || HasPredicateResult(caseExpression.ElseExpression),
					ISqlPredicate                      => !TryEvaluateNoParameters(expression, out _),
					_                                  => false,
				};
			}

			// Makes the NULL results true and keeps the predicates.
			ISqlExpression ReplaceNullResults(ISqlExpression? expression)
			{
				if (expression == null || TryEvaluateNoParameters(expression, out var value) && value == null)
					return isTrue.TrueValue;

				return QueryHelper.UnwrapNullablity(expression) switch
				{
					SqlConditionExpression conditional => new SqlConditionExpression(conditional.Condition, ReplaceNullResults(conditional.TrueValue), ReplaceNullResults(conditional.FalseValue)),
					SqlCaseExpression caseExpression   => new SqlCaseExpression(
						caseExpression.Type,
						caseExpression.Cases.Select(c => new SqlCaseExpression.CaseItem(c.Condition, ReplaceNullResults(c.ResultExpression))).ToList(),
						ReplaceNullResults(caseExpression.ElseExpression)),
					ISqlPredicate predicate                             => GetNullableOperand(predicate) is { } operand
						? new SqlSearchCondition(true, canBeUnknown: null, predicate, new SqlPredicate.IsNull(operand, false))
						: expression,
					_ when expression.CanBeNullable(NullabilityContext) => new SqlSearchCondition(false, canBeUnknown: null, new SqlPredicate.IsTrue(expression, isTrue.TrueValue, isTrue.FalseValue, true, false)),
					_                                                   => expression,
				};
			}

			// A bool? value as a predicate, also under a NOT: unlike a comparison, it is NULL in C# too.
			ISqlExpression? GetNullableOperand(ISqlPredicate predicate)
			{
				return predicate switch
				{
					SqlSearchCondition { Predicates: [var single] }                                           => GetNullableOperand(single),
					SqlPredicate.Not not                                                                      => GetNullableOperand(not.Predicate),
					SqlPredicate.IsTrue { WithNull: null, Expr1: var value } when IsNullableValue(value)      => value,
					{ ElementType: QueryElementType.ExprPredicate } and SqlPredicate.Expr { Expr1: var value }
						when IsNullableValue(value)                                                           => value,
					_                                                                                         => null,
				};

				bool IsNullableValue(ISqlExpression value)
				{
					return value is not SqlParameterizedExpressionBase { IsPredicate: true }
						&& !HasPredicateResult(value)
						&& value.CanBeNullable(NullabilityContext);
				}
			}

			if (_reducePredicates)
			{
				var reduced = ReduceIsTruePredicate(isTrue);

				if (!ReferenceEquals(reduced, isTrue))
					return (ISqlPredicate)Visit(reduced);
			}

			return isTrue;
		}

		/// <summary>
		/// The CompareNulls null-guard rewrite for a comparison. Shared: an opt-in optimize-only pass calls it via
		/// <c>_reducePredicates</c>, and <see cref="SqlExpressionConvertVisitor"/> calls it after lowering the node.
		/// </summary>
		protected ISqlPredicate ReduceExprExprPredicate(SqlPredicate.ExprExpr predicate)
		{
			return predicate.Reduce(NullabilityContext, EvaluationContext, IsInsidePredicate, DataOptions.LinqOptions);
		}

		/// <summary>
		/// The CompareNulls null-guard rewrite for an IS TRUE predicate. See <see cref="ReduceExprExprPredicate"/>.
		/// </summary>
		protected ISqlPredicate ReduceIsTruePredicate(SqlPredicate.IsTrue isTrue)
		{
			return isTrue.Reduce(NullabilityContext, IsInsidePredicate);
		}

		/// <summary>
		/// The CompareNulls null-item rewrite for an IN list. See <see cref="ReduceExprExprPredicate"/>.
		/// </summary>
		protected ISqlPredicate ReduceInListPredicate(SqlPredicate.InList predicate)
		{
			// Under CompareNulls.LikeClr (WithNull set) an item NULL in the row must equal a NULL tested value, and a negated test
			// must keep a row whose item is NULL; IN cannot say either, so such a list is the LikeClr comparisons it stands for.
			// Inside another predicate a missed NULL item makes IN unknown where C# answers false, so it is rewritten there too.
			// Constant and parameter items alone do not call for it: the builder already splits a NULL value out of the list.
			if (predicate.WithNull != null
				&& !NullabilityContext.IsEmpty
				&& predicate.Expr1.ElementType != QueryElementType.SqlRow
				&& (predicate.IsNot || IsInsidePredicate || predicate.Expr1.CanBeNullableOrUnknown(NullabilityContext, false))
				&& predicate.Values.Exists(v => v is not (SqlValue or SqlParameter) && v.CanBeNullableOrUnknown(NullabilityContext, false)))
			{
				var search = new SqlSearchCondition(true);

				foreach (var value in predicate.Values)
					search.Add(new SqlPredicate.ExprExpr(predicate.Expr1, SqlPredicate.Operator.Equal, value, true));

				return search.MakeNot(predicate.IsNot);
			}

			return predicate;
		}

		ISqlPredicate OptimizeExpExprPredicate(SqlPredicate.ExprExpr exprExpr)
		{
			var unwrapped1 = QueryHelper.UnwrapNullablity(exprExpr.Expr1);

			if (unwrapped1 is SqlCompareToExpression compareTo1)
			{
				if (TryEvaluateNoParameters(exprExpr.Expr2, out var result) && result is int intValue)
				{
					SqlPredicate.Operator? current = null;

					if (Compare(1, intValue, exprExpr.Operator))
						CombineOperator(ref current, SqlPredicate.Operator.Greater);

					if (Compare(0, intValue, exprExpr.Operator))
						CombineOperator(ref current, SqlPredicate.Operator.Equal);

					if (Compare(-1, intValue, exprExpr.Operator))
						CombineOperator(ref current, SqlPredicate.Operator.Less);

					if (current == null)
						return SqlPredicate.False;

					return ConvertStringCompare(compareTo1, current.Value);
				}
			}

			var unwrapped2 = QueryHelper.UnwrapNullablity(exprExpr.Expr2);

			if (unwrapped2 is SqlCompareToExpression compareTo2)
			{
				if (TryEvaluateNoParameters(exprExpr.Expr1, out var result) && result is int intValue)
				{
					SqlPredicate.Operator? current = null;

					if (Compare(1, intValue, exprExpr.Operator))
						CombineOperator(ref current, SqlPredicate.Operator.Less);

					if (Compare(0, intValue, exprExpr.Operator))
						CombineOperator(ref current, SqlPredicate.Operator.Equal);

					if (Compare(-1, intValue, exprExpr.Operator))
						CombineOperator(ref current, SqlPredicate.Operator.Greater);

					if (current == null)
						return SqlPredicate.False;

					return ConvertStringCompare(compareTo2, current.Value);
				}
			}

			var processed = ProcessComparisonWithCase(exprExpr.Expr1, exprExpr.Expr2, exprExpr.Operator, exprExpr.UnknownAsValue)
			                ?? ProcessComparisonWithCase(exprExpr.Expr2, exprExpr.Expr1, SwapOperator(exprExpr.Operator), exprExpr.UnknownAsValue);

			if (processed != null)
				return processed;

			var left  = QueryHelper.UnwrapNullablity(exprExpr.Expr1);
			var right = QueryHelper.UnwrapNullablity(exprExpr.Expr2);

			if (!exprExpr.Expr1.CanBeNullable(NullabilityContext) && left.Equals(right))
			{
				if (exprExpr.Operator is SqlPredicate.Operator.Equal or SqlPredicate.Operator.GreaterOrEqual or SqlPredicate.Operator.LessOrEqual or SqlPredicate.Operator.NotGreater or SqlPredicate.Operator.NotLess)
				{
					return SqlPredicate.True;
				}

				if (exprExpr.Operator is SqlPredicate.Operator.NotEqual or SqlPredicate.Operator.Greater or SqlPredicate.Operator.Less)
				{
					return SqlPredicate.False;
				}
			}

			if (!NullabilityContext.IsEmpty                       &&
			    !exprExpr.Expr1.CanBeNullable(NullabilityContext) &&
			    !exprExpr.Expr2.CanBeNullable(NullabilityContext) &&
			    exprExpr.Expr1.SystemType!.IsSignedNumberType      &&
			    exprExpr.Expr2.SystemType!.IsSignedNumberType)
			{
				var unwrapped = (left, exprExpr.Operator, right);

				var newExpr = unwrapped switch
				{
					(SqlBinaryExpression binary, var op, var v) when CanBeEvaluateNoParameters(v) =>

						// binary < v
						binary switch
						{
							// e + some < v ===> some < v - e
							(var e, "+", var some) when CanBeEvaluateNoParameters(e) => new SqlPredicate.ExprExpr(some, op, SqlBinaryExpressionHelper.CreateWithTypeInferred(v.SystemType!, v, "-", e), null),
							// e - some < v ===>  e - v < some
							(var e, "-", var some) when CanBeEvaluateNoParameters(e) => new SqlPredicate.ExprExpr(SqlBinaryExpressionHelper.CreateWithTypeInferred(v.SystemType!, e, "-", v), op, some, null),

							// some + e < v ===> some < v - e
							(var some, "+", var e) when CanBeEvaluateNoParameters(e) => new SqlPredicate.ExprExpr(some, op, SqlBinaryExpressionHelper.CreateWithTypeInferred(v.SystemType!, v, "-", e), null),
							// some - e < v ===> some < v + e
							(var some, "-", var e) when CanBeEvaluateNoParameters(e) => new SqlPredicate.ExprExpr(some, op, SqlBinaryExpressionHelper.CreateWithTypeInferred(v.SystemType!, v, "+", e), null),

							_ => null,
						},

					(var v, var op, SqlBinaryExpression binary) when CanBeEvaluateNoParameters(v) =>

						// v < binary
						binary switch
						{
							// v < e + some ===> v - e < some
							(var e, "+", var some) when CanBeEvaluateNoParameters(e) => new SqlPredicate.ExprExpr(SqlBinaryExpressionHelper.CreateWithTypeInferred(v.SystemType!, v, "-", e), op, some, null),
							// v < e - some ===> some < e - v
							(var e, "-", var some) when CanBeEvaluateNoParameters(e) => new SqlPredicate.ExprExpr(some, op, SqlBinaryExpressionHelper.CreateWithTypeInferred(v.SystemType!, e, "-", v), null),

							// v < some + e ===> v - e < some
							(var some, "+", var e) when CanBeEvaluateNoParameters(e) => new SqlPredicate.ExprExpr(SqlBinaryExpressionHelper.CreateWithTypeInferred(v.SystemType!, v, "-", e), op, some, null),
							// v < some - e ===> v + e < some
							(var e, "-", var some) when CanBeEvaluateNoParameters(e) => new SqlPredicate.ExprExpr(SqlBinaryExpressionHelper.CreateWithTypeInferred(v.SystemType!, v, "+", e), op, some, null),

							_ => null,
						},

					_ => null,
				};

				exprExpr = newExpr ?? exprExpr;
			}

			return exprExpr;

			ISqlPredicate ConvertStringCompare(SqlCompareToExpression compare, SqlPredicate.Operator @operator)
			{
				var expr1Nullable = NullabilityContext.CanBeNull(compare.Expression1);
				var expr2Nullable = NullabilityContext.CanBeNull(compare.Expression2);

				var expr1IsNull = TryEvaluateNoParameters(compare.Expression1, out var result) && result is null;
				var expr2IsNull = TryEvaluateNoParameters(compare.Expression2, out     result) && result is null;

				ISqlPredicate? predicate = null;

				if (expr1IsNull && expr2IsNull)
				{
					return @operator is SqlPredicate.Operator.LessOrEqual or SqlPredicate.Operator.GreaterOrEqual or SqlPredicate.Operator.Equal
						? SqlPredicate.True
						: SqlPredicate.False;
				}
				else if (expr1IsNull)
				{
					if (@operator is SqlPredicate.Operator.Less)
						return SqlPredicate.True;
					if (@operator is SqlPredicate.Operator.GreaterOrEqual)
						return SqlPredicate.False;

					predicate = new SqlPredicate.IsNull(compare.Expression2, @operator is SqlPredicate.Operator.NotEqual or SqlPredicate.Operator.Greater);
				}
				else if (expr2IsNull)
				{
					if (@operator is SqlPredicate.Operator.Less)
						return SqlPredicate.False;
					if (@operator is SqlPredicate.Operator.GreaterOrEqual)
						return SqlPredicate.True;

					predicate = new SqlPredicate.IsNull(compare.Expression1, @operator is SqlPredicate.Operator.NotEqual or SqlPredicate.Operator.Greater);
				}

				if (predicate == null)
				{
					bool? unknownValue =  null;
					if (expr1Nullable && expr2Nullable)
					{
						// corrected by additional checks
						unknownValue = false;
					}
					else if (expr1Nullable)
					{
						unknownValue = @operator is SqlPredicate.Operator.Less or SqlPredicate.Operator.LessOrEqual;
					}
					else if (expr2Nullable)
					{
						unknownValue = @operator is SqlPredicate.Operator.Greater or SqlPredicate.Operator.GreaterOrEqual;
					}

					predicate = new SqlPredicate.ExprExpr(compare.Expression1, @operator, compare.Expression2, unknownValue);
				}

				if (expr1Nullable && expr2Nullable)
				{
					predicate = @operator switch
					{
						SqlPredicate.Operator.Less           => new SqlSearchCondition(true, true, predicate, new SqlSearchCondition(false, false, new SqlPredicate.IsNull(compare.Expression1, false), new SqlPredicate.IsNull(compare.Expression2, true))),
						SqlPredicate.Operator.Greater        => new SqlSearchCondition(true, true, predicate, new SqlSearchCondition(false, false, new SqlPredicate.IsNull(compare.Expression1, true), new SqlPredicate.IsNull(compare.Expression2, false))),
						SqlPredicate.Operator.LessOrEqual    => new SqlSearchCondition(true, true, predicate, new SqlPredicate.IsNull(compare.Expression1, false)),
						SqlPredicate.Operator.GreaterOrEqual => new SqlSearchCondition(true, true, predicate, new SqlPredicate.IsNull(compare.Expression2, false)),
						_                                    => predicate,
					};
				}

				return predicate;
			}
		}

		#endregion
	}
}
