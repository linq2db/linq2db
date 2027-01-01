using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;

using LinqToDB.Common;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Linq;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Internal.SqlQuery.Visitors;
using LinqToDB.Linq.Translation;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.SqlProvider
{
	/// <summary>
	/// Lowers the SQL AST into provider-concrete form, and — by deriving from <see cref="SqlExpressionOptimizerVisitor"/> —
	/// optimizes each node in the same traversal. Every <c>VisitXxx</c> here calls <c>base.VisitXxx</c> first, so a node's
	/// children are visited and the node is optimized before it is lowered.
	/// <para>
	/// That is why the render pipeline needs only ONE pass: <see cref="OptimizationContext.OptimizeAndConvertAll"/> calls
	/// <see cref="Convert"/> and nothing else. Optimization over the <b>un-lowered</b> AST (the rules that match abstract
	/// nodes — nested case-conversion collapse, coalesce flattening, <c>SqlCompareToExpression</c>) already happened during
	/// query build, in <c>SelectQueryOptimizerVisitor</c>.
	/// </para>
	/// </summary>
	public class SqlExpressionConvertVisitor : SqlExpressionOptimizerVisitor
	{
		protected OptimizationContext OptimizationContext = default!;

		bool              _finishingDeferred;
		FoldCopyVisitor? _foldCopyVisitor;

		protected ISqlExpressionFactory Factory          => OptimizationContext.Factory;
		protected SqlProviderFlags      SqlProviderFlags => OptimizationContext.SqlProviderFlags;

		public SqlExpressionConvertVisitor(bool allowModify) : base(allowModify)
		{
		}

		protected virtual bool SupportsBooleanInColumn => false;
		protected virtual bool SupportsNullInColumn => true;
		protected virtual bool SupportsDistinctAsExistsIntersect => false;
		protected virtual bool SupportsNullIf => true;

		/// <summary>
		/// Whether a boolean SET value is always folded into a CASE, for a provider whose SET value cannot be a predicate.
		/// </summary>
		protected virtual bool ForceConvertSetValue => false;

		/// <summary>
		/// Optimize-and-lower entry point: the whole render-time pipeline in one traversal.
		/// </summary>
		public virtual IQueryElement Convert(OptimizationContext optimizationContext, NullabilityContext nullabilityContext, IQueryElement element)
		{
			Cleanup();

			OptimizationContext = optimizationContext;

			InitState(
				optimizationContext.EvaluationContext,
				nullabilityContext,
				optimizationContext.TransformationInfoConvert,
				optimizationContext.DataOptions,
				optimizationContext.MappingSchema,
				visitQueries: true);

			return ProcessElement(element);
		}

		public override void Cleanup()
		{
			base.Cleanup();

			OptimizationContext = default!;
			_finishingDeferred  = false;
		}

		protected internal override IQueryElement VisitSqlValuesTable(SqlValuesTable element)
		{
			// A client-enumerable values source (a MERGE source built from an in-memory sequence) defers its
			// rows to render time (SqlValuesTable.BuildRows runs the value builders). Materialize them here in
			// the whole-query convert - once execution parameter values are available - so the convert converts
			// each value (e.g. parameterizes the query-parameter values the merge-source type check inspects)
			// and the builder later renders already-converted rows without converting anything itself.
			// A source that is not enumerable (a null collection) is left unmaterialized: the table can sit in a
			// branch this same traversal folds away (`list == null || list.Any(...)`), and a table that survives
			// still reports the missing source when it is rendered.
			if (element.Rows == null && element.ValueBuilders != null && EvaluationContext.ParameterValues != null
				&& element.Source?.EvaluateExpression(EvaluationContext) is IEnumerable sourceValue)
			{
				var materialized = element.BuildRows(sourceValue);

				switch (GetVisitMode(element))
				{
					case VisitMode.Modify:
						element.Rows = materialized;
						break;

					case VisitMode.Transform:
					{
						var rows      = VisitListOfLists(materialized, VisitMode.Transform);
						var source    = Visit(element.Source) as ISqlExpression;
						var newFields = CopyFields(element.Fields);
						var newTable  = new SqlValuesTable(source, element.ValueBuilders, newFields, rows);

						return NotifyReplaced(newTable, element);
					}
				}
			}

			return base.VisitSqlValuesTable(element);
		}

		// NOTE: the IsInsidePredicate save/restore that used to live in a Visit override here is inherited from
		// SqlExpressionOptimizerVisitor.Visit — the two were byte-identical apart from the field name.

		/// <summary>
		/// The column's nullability for the value <paramref name="newExpression"/> its visit produced. The column still holds the
		/// expression it had before the visit, so a conditional the visit collapsed to a non-null branch would otherwise keep
		/// reporting the dropped NULL branch.
		/// </summary>
		bool CanColumnValueBeNull(SqlColumn column, ISqlExpression expression, ISqlExpression newExpression)
		{
			if (!column.CanBeNullable(NullabilityContext))
				return false;

			if (ReferenceEquals(newExpression, expression) || column.Parent == null || column.Parent.HasSetOperators)
				return true;

			return NullabilityContext.CanBeNullSource(column.Parent) == true || newExpression.CanBeNullable(NullabilityContext);
		}

		protected override ISqlExpression VisitSqlColumnExpression(SqlColumn column, ISqlExpression expression)
		{
			var saveDeferPredicateReduce = BeginDeferPredicateReduce();
			var newElement = base.VisitSqlColumnExpression(column, expression);
			DeferPredicateReduce = saveDeferPredicateReduce;

			newElement = FoldValuePredicate(newElement, includeFields: false, withNull: CanColumnValueBeNull(column, expression, newElement));
			if (!ReferenceEquals(newElement, expression))
				expression = (ISqlExpression)VisitFinishing(newElement);

			newElement = WrapColumnExpression(expression);
			if (!ReferenceEquals(newElement, expression))
			{
				expression = (ISqlExpression)Visit(newElement);
			}

			return expression;
		}

		protected internal override IQueryElement VisitSqlOutputClause(SqlOutputClause element)
		{
			var saveDeferPredicateReduce = BeginDeferPredicateReduce();
			var result = (SqlOutputClause)base.VisitSqlOutputClause(element);
			DeferPredicateReduce = saveDeferPredicateReduce;

			if (result.OutputColumns == null)
				return result;

			var newElements = VisitElements(result.OutputColumns, GetVisitMode(element), e => FoldValuePredicate(e, includeFields : false));
			if (!ReferenceEquals(newElements, result.OutputColumns))
			{
				return new SqlOutputClause()
				{
					OutputTable = result.OutputTable,
					OutputItems = result.OutputItems,
					OutputColumns = newElements,
				};
			}

			return result;
		}

		protected override ISqlExpression? VisitConditionalResult(ISqlExpression? expression)
		{
			var saveDeferPredicateReduce = BeginDeferPredicateReduce();
			var result                   = base.VisitConditionalResult(expression);
			DeferPredicateReduce         = saveDeferPredicateReduce;

			return result;
		}

		protected internal override IQueryElement VisitSqlConditionExpression(SqlConditionExpression element)
		{
			var newElement = base.VisitSqlConditionExpression(element);

			if (!ReferenceEquals(newElement, element))
				return VisitReplacement(newElement);

			newElement = ConvertSqlCondition(element);

			if (!ReferenceEquals(newElement, element))
			{
				return Visit(NotifyReplaced(newElement, element));
			}

			if (SupportsNullIf)
			{
				if (element.Condition is SqlPredicate.ExprExpr { Operator: SqlPredicate.Operator.Equal } exprExpr
					&& element.TrueValue.IsNullValue)
				{
					if (element.FalseValue.Equals(exprExpr.Expr1, SqlQuery.SqlExtensions.DefaultComparer))
						return NotifyReplaced(new SqlFunction(QueryHelper.GetDbDataType(element.FalseValue, MappingSchema), "NULLIF", false, true, exprExpr.Expr1, exprExpr.Expr2), element);

					if (element.FalseValue.Equals(exprExpr.Expr2, SqlQuery.SqlExtensions.DefaultComparer))
						return NotifyReplaced(new SqlFunction(QueryHelper.GetDbDataType(element.FalseValue, MappingSchema), "NULLIF", false, true, exprExpr.Expr2, exprExpr.Expr1), element);
				}
			}

			return element;
		}

		protected override SqlCaseExpression.CaseItem VisitCaseItem(SqlCaseExpression.CaseItem element)
		{
			var newElement = base.VisitCaseItem(element);

			newElement = ConvertCaseItem(newElement);

			return newElement;
		}

		protected internal override IQueryElement VisitSqlCaseExpression(SqlCaseExpression element)
		{
			var newElement = base.VisitSqlCaseExpression(element);

			if (!ReferenceEquals(newElement, element))
				return VisitReplacement(newElement);

			newElement = ConvertSqlCaseExpression(element);

			if (!ReferenceEquals(newElement, element))
			{
				return Visit(NotifyReplaced(newElement, element));
			}

			return element;
		}

		protected internal override IQueryElement VisitSqlQuery(SelectQuery selectQuery)
		{
			if (!VisitQueries)
				return selectQuery;

			var saveNullabilityContext = NullabilityContext;
			// Push the query onto the nullability scope, matching SqlExpressionOptimizerVisitor.VisitSqlQuery. This used to
			// call WithJoinSource, which is the helper for evaluating a JOIN condition (it excludes the joined source from the
			// nullable-sources check) — it does not enter a query scope, so `Queries` never grew past the root and every
			// CanBeNull the convert asked was answered under a different regime than the optimizer's.
			NullabilityContext = NullabilityContext.WithQuery(selectQuery);

			var newQuery = base.VisitSqlQuery(selectQuery);

			NullabilityContext = saveNullabilityContext;

			return newQuery;
		}

		protected internal override IQueryElement VisitSqlSelectClause(SqlSelectClause element)
		{
			var result = base.VisitSqlSelectClause(element);

			// Finalize paging (TAKE/SKIP) into render-ready form as part of the whole-query convert, so the SQL builder
			// renders it without calling the optimizer.
			if (result is not SqlSelectClause select || (select.TakeValue == null && select.SkipValue == null))
				return result;

			var (take, skip) = ResolveSkipTakeValues(select, element.SelectQuery);

			if (ReferenceEquals(take, select.TakeValue) && ReferenceEquals(skip, select.SkipValue))
				return result;

			// Write the resolved values back respecting the visit mode of the clause BASE handed back — not of the one it was
			// given. GetVisitMode answers "may I mutate this in place", and it says Modify for an element we created: base
			// registers the fresh clause as ours when it replaces it during a Transform pass, so the resolved TAKE/SKIP go
			// straight in and the clause keeps the column expressions base just converted. Only an unchanged, still-shared
			// clause comes back as Transform and needs a fresh instance.
			//
			// Asking GetVisitMode(element) was the bug: IsReplaced() means "is this an element WE created", and the ORIGINAL
			// clause never is — so a Transform pass always fell through to the rebuild branch, which reconstructs the clause
			// from element.Columns and discards every column expression base had converted. A boolean column folded to a literal
			// came back out as its raw search condition and rendered as a bare `1 = 1` in the projection — a syntax error on
			// providers with no boolean type (Sybase, DB2, Informix, Access).
			switch (GetVisitMode(select))
			{
				case VisitMode.Modify:
				{
					select.TakeValue = take;
					select.SkipValue = skip;

					return select;
				}

				case VisitMode.Transform:
				{
					// base returned the shared source clause unchanged — build a new one instead of mutating it
					// (mirroring base's reconstruction, which re-parents the columns).
					var newColumns = new SqlColumn[element.Columns.Count];

					for (var i = 0; i < newColumns.Length; i++)
					{
						var column = element.Columns[i];
						newColumns[i] = new SqlColumn(element.SelectQuery, column.Expression, column.RawAlias);
						NotifyReplaced(newColumns[i], column);
					}

					var distinctOn = element.DistinctOn != null ? new List<ISqlExpression>(element.DistinctOn) : null;

					return NotifyReplaced(
						new SqlSelectClause(element.IsDistinct, distinctOn, take, element.TakeHints, skip, newColumns) { OptimizeDistinct = element.OptimizeDistinct },
						element);
				}

				default:
					// ReadOnly (not used by the convert visitor) — do not alter the tree.
					return result;
			}
		}

		/// <summary>
		/// Computes the render-ready TAKE/SKIP for <paramref name="select"/> without mutating it: optimizes each value, then
		/// per provider flags either evaluates it to a literal (<see cref="SqlValue"/>) or mints a <c>take</c>/<c>skip</c>
		/// <see cref="SqlParameter"/>. A value/parameter is already resolved and returned unchanged (repeated visits are idempotent).
		/// </summary>
		(ISqlExpression? take, ISqlExpression? skip) ResolveSkipTakeValues(SqlSelectClause select, SelectQuery selectQuery)
		{
			var nullability = NullabilityContext.GetContext(selectQuery);

			var takeExpr = OptimizationContext.Optimize(select.TakeValue, nullability);
			var skipExpr = OptimizationContext.Optimize(select.SkipValue, nullability);

			if (takeExpr != null)
			{
				var supportsParameter = SqlProviderFlags.GetAcceptsTakeAsParameterFlag(selectQuery);

				if (supportsParameter)
				{
					if (takeExpr.ElementType is not QueryElementType.SqlParameter and not QueryElementType.SqlValue)
					{
						var takeValue = takeExpr.EvaluateExpression(EvaluationContext)!;
						takeExpr = new SqlParameter(new DbDataType(takeValue.GetType()), "take", takeValue)
						{
							IsQueryParameter = DataOptions.LinqOptions.ParameterizeTakeSkip && !QueryHelper.NeedParameterInlining(takeExpr),
						};
					}
				}
				else if (takeExpr.ElementType != QueryElementType.SqlValue)
					takeExpr = new SqlValue(takeExpr.EvaluateExpression(EvaluationContext)!);
			}

			if (skipExpr != null)
			{
				var supportsParameter = SqlProviderFlags.GetIsSkipSupportedFlag(select.TakeValue)
										&& SqlProviderFlags.AcceptsTakeAsParameter;

				if (supportsParameter)
				{
					if (skipExpr.ElementType is not QueryElementType.SqlParameter and not QueryElementType.SqlValue)
					{
						var skipValue = skipExpr.EvaluateExpression(EvaluationContext)!;
						skipExpr = new SqlParameter(new DbDataType(skipValue.GetType()), "skip", skipValue)
						{
							IsQueryParameter = DataOptions.LinqOptions.ParameterizeTakeSkip && !QueryHelper.NeedParameterInlining(skipExpr),
						};
					}
				}
				else if (skipExpr.ElementType != QueryElementType.SqlValue)
					skipExpr = new SqlValue(skipExpr.EvaluateExpression(EvaluationContext)!);
			}

			return (takeExpr, skipExpr);
		}

		protected internal override IQueryElement VisitExprPredicate(SqlPredicate.Expr predicate)
		{
			var result = base.VisitExprPredicate(predicate);

			if (!ReferenceEquals(result, predicate))
				return Visit(result);

			var newResult = result;

			if (predicate.Expr1 is ISqlPredicate)
			{
				result = predicate.Expr1;
			}
			else
			{
				if (!SqlProviderFlags.SupportsBooleanType || QueryHelper.GetColumnDescriptor(predicate.Expr1)?.ValueConverter != null)
				{
					var unwrapped = QueryHelper.UnwrapNullablity(predicate.Expr1);
					if (unwrapped is SqlCastExpression castExpression)
					{
						newResult = ConvertCastToPredicate(castExpression);
					}
					else if (unwrapped is SqlParameterizedExpressionBase { IsPredicate: true } or SqlValue { Value: null })
					{
						// do nothing
					}
					else
					{
						newResult = ConvertToBooleanSearchCondition(predicate.Expr1);
					}
				}
			}

			if (!ReferenceEquals(newResult, result))
			{
				result = Visit(Optimize(NotifyReplaced(newResult, result)));
			}

			return result;
		}

		public virtual IQueryElement ConvertCastToPredicate(SqlCastExpression castExpression)
		{
			return ConvertToBooleanSearchCondition(castExpression.Expression);
		}

		protected internal override IQueryElement VisitSqlFieldReference(SqlField element)
		{
			var newElement = base.VisitSqlFieldReference(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			return element;
		}

		protected internal override IQueryElement VisitSqlColumnReference(SqlColumn element)
		{
			var newElement = base.VisitSqlColumnReference(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			return element;
		}

		protected internal override IQueryElement VisitNotPredicate(SqlPredicate.Not predicate)
		{
			var saveInner    = predicate.Predicate;

			// The inner predicate is inverted before it is reduced: NOT (x IS TRUE) becomes x IS FALSE, not NOT (x = 1).
			// Also while finishing: a NOT a finish produces (a reduced NOT IN) gets the same text as one in a WHERE.
			var saveInsidePredicate      = IsInsidePredicate;
			IsInsidePredicate            = true;
			var saveDeferPredicateReduce = DeferPredicateReduce;
			DeferPredicateReduce         = true;
			var newPredicate             = base.VisitNotPredicate(predicate);
			DeferPredicateReduce         = saveDeferPredicateReduce;
			IsInsidePredicate            = saveInsidePredicate;

			if (!ReferenceEquals(newPredicate, predicate) || !ReferenceEquals(saveInner, predicate.Predicate))
			{
				newPredicate = Optimize(newPredicate);
				return Visit(newPredicate);
			}

			if (!DeferPredicateReduce && newPredicate is SqlPredicate.Not notPredicate)
			{
				var inner             = notPredicate.Predicate;
				var saveFinishing     = _finishingDeferred;
				_finishingDeferred    = true;
				var reducedInner      = VisitNotOperand(notPredicate);
				_finishingDeferred    = saveFinishing;

				// Checked on the result, not on a changed reference: a Modify-mode reduce rewrites the operand in place.
				if (reducedInner.CanInvert(NullabilityContext))
					return Visit(reducedInner.Invert(NullabilityContext));

				if (!ReferenceEquals(reducedInner, inner))
				{
					if (GetVisitMode(notPredicate) == VisitMode.Transform)
						return new SqlPredicate.Not(reducedInner);

					notPredicate.Modify(reducedInner);
				}
			}

			return newPredicate;
		}

		protected internal override IQueryElement VisitSqlValue(SqlValue element)
		{
			var newElement = base.VisitSqlValue(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			if (element.Value is Sql.SqlID)
				return element;

			if (!MappingSchema.ValueToSqlConverter.CanConvert(element.ValueType, DataOptions, element.Value))
			{
				// we cannot generate SQL literal, so just convert to parameter
				var param = OptimizationContext.SuggestDynamicParameter(element.ValueType, element.Value);
				return param;
			}

			return element;
		}

		protected internal override IQueryElement VisitSqlDefaultValueExpression(SqlDefaultValueExpression element)
		{
			var newElement = ConvertDefaultValue(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(Optimize(newElement));

			return element;
		}

		/// <summary>
		/// Re-visits <paramref name="element"/>. Kept for source compatibility with provider convert visitors that call it.
		/// <para>
		/// This used to spin up a full sub-traversal on the <i>shared</i> optimizer instance (a <c>ProcessElement</c> walk
		/// plus its <c>Replacer</c> fix-up walk) and the caller then re-visited the same subtree with the convert — three
		/// traversals where one does. Now that this visitor IS an optimizer, <c>Visit</c> optimizes and lowers in one
		/// pass, so the whole round-trip collapses to a single re-visit.
		/// </para>
		/// </summary>
		protected IQueryElement Optimize(IQueryElement element)
		{
			return Visit(element);
		}

		protected internal override IQueryElement VisitExprExprPredicate(SqlPredicate.ExprExpr predicate)
		{
			// base is the optimizer: it visits the children and optimizes this node (it also owns the IsInsidePredicate
			// save/restore, so IsInsidePredicate is back to the enclosing value by the time we read it below).
			// Operands are value slots: ConvertExprExprPredicate decides whether a predicate operand becomes a CASE first.
			// A provider with boolean values that compares predicates folds one only against a boolean value, so its operands
			// reduce at once, unless the comparison itself is deferred (a NOT or a value slot still has to decide on it). A
			// folding comparison keeps its operand unreduced: it becomes the predicate in this comparison's place.
			var deferOperands            = DeferPredicateReduce || (!_finishingDeferred && (!SqlProviderFlags.SupportsBooleanType || !SqlProviderFlags.SupportsPredicatesComparison || FoldsToPredicateOperand(predicate)));
			var saveDeferPredicateReduce = DeferPredicateReduce;
			DeferPredicateReduce         = deferOperands;
			var newElement               = base.VisitExprExprPredicate(predicate);
			DeferPredicateReduce         = saveDeferPredicateReduce;

			if (!ReferenceEquals(newElement, predicate))
				return Visit(newElement);

			var newPredicate = ConvertExprExprPredicate(predicate);

			if (!ReferenceEquals(newPredicate, predicate))
				return Visit(NotifyReplaced(newPredicate, predicate));

			if (deferOperands)
			{
				// Visited again so the comparison is optimized over its reduced operands.
				if (FinishDeferredOperands(ref predicate))
					return VisitFinishing(predicate);
			}

			if (DeferPredicateReduce)
				return predicate;

			// The CompareNulls null-guard reduce. It is LOWERING, not optimization — it has to see the converted predicate,
			// which is why it used to run in a separate late pass gated by a `reducePredicates` flag (and why relocating that
			// pass cost 13 cross-provider regressions). Here it runs in the same traversal, immediately after this node is
			// converted, and Visit re-enters to lower whatever it rewrites the predicate into.
			var reduced = ReduceExprExprPredicate(predicate);

			if (!ReferenceEquals(reduced, predicate))
				return Visit(reduced);

			return predicate;
		}

		// The fold in SqlExpressionOptimizerVisitor.VisitExprExprPredicate: a predicate compared with a known boolean value.
		bool FoldsToPredicateOperand(SqlPredicate.ExprExpr predicate)
		{
			return predicate is { Operator: SqlPredicate.Operator.Equal or SqlPredicate.Operator.NotEqual, UnknownAsValue: null }
				&& (predicate.Expr1 is ISqlPredicate && QueryHelper.GetBoolValue(predicate.Expr2, EvaluationContext) != null
					|| predicate.Expr2 is ISqlPredicate && QueryHelper.GetBoolValue(predicate.Expr1, EvaluationContext) != null);
		}

		/// <summary>
		/// Reduces the predicate operands <see cref="ConvertExprExprPredicate"/> left unwrapped, in the context the reduce had
		/// before it was deferred: nested in a predicate.
		/// </summary>
		bool FinishDeferredOperands(ref SqlPredicate.ExprExpr predicate)
		{
			var saveInsidePredicate = IsInsidePredicate;
			IsInsidePredicate = true;
			var expr1 = FinishDeferredPredicate(predicate.Expr1);
			var expr2 = FinishDeferredPredicate(predicate.Expr2);
			IsInsidePredicate = saveInsidePredicate;

			if (ReferenceEquals(expr1, predicate.Expr1) && ReferenceEquals(expr2, predicate.Expr2))
				return false;

			if (GetVisitMode(predicate) == VisitMode.Modify)
			{
				predicate.Expr1 = expr1;
				predicate.Expr2 = expr2;
			}
			else
			{
				predicate = (SqlPredicate.ExprExpr)NotifyReplaced(new SqlPredicate.ExprExpr(expr1, predicate.Operator, expr2, predicate.UnknownAsValue, predicate.NotNullableExpr1, predicate.NotNullableExpr2), predicate);
			}

			return true;
		}

		/// <summary>
		/// Reduces a predicate a value slot visited with <see cref="SqlExpressionOptimizerVisitor.DeferPredicateReduce"/> set and
		/// did not fold into a CASE. A folded one was already reduced as a condition by the fold's own visit.
		/// </summary>
		ISqlExpression FinishDeferredPredicate(ISqlExpression expression)
		{
			if (!QueryHelper.UnwrapNullablity(expression).IsPredicate())
				return expression;

			var saveDeferPredicateReduce = DeferPredicateReduce;
			DeferPredicateReduce = false;
			var finished = (ISqlExpression)VisitFinishing(expression);
			DeferPredicateReduce = saveDeferPredicateReduce;

			return finished;
		}

		/// <summary>
		/// Visits a subtree whose fold decisions were already made: nothing in it is deferred again, so nested comparisons and
		/// NOTs are re-visited once rather than once per enclosing level.
		/// </summary>
		IQueryElement VisitFinishing(IQueryElement element)
		{
			var saveFinishing  = _finishingDeferred;
			_finishingDeferred = true;
			var result         = Visit(element);
			_finishingDeferred = saveFinishing;

			return result;
		}

		/// <summary>
		/// Folds a value slot's predicate into a CASE where the provider needs it, and otherwise reduces it in place.
		/// </summary>
		protected ISqlExpression FoldValuePredicate(ISqlExpression expression, bool includeFields, bool forceConvert = false, bool withNull = true)
		{
			return FinishDeferredPredicate(WrapBooleanExpression(expression, includeFields, forceConvert, withNull));
		}

		/// <summary>
		/// Turns <see cref="SqlExpressionOptimizerVisitor.DeferPredicateReduce"/> on for a value slot's visit and returns the
		/// value to restore afterwards. A finish re-visit defers nothing: its fold decisions were made on the first visit.
		/// </summary>
		bool BeginDeferPredicateReduce()
		{
			var save = DeferPredicateReduce;
			if (!_finishingDeferred)
				DeferPredicateReduce = true;
			return save;
		}

		protected internal override IQueryElement VisitIsTruePredicate(SqlPredicate.IsTrue predicate)
		{
			var newElement = base.VisitIsTruePredicate(predicate);

			if (newElement is not SqlPredicate.IsTrue isTrue || DeferPredicateReduce)
				return newElement;

			// Same story as VisitExprExprPredicate: the null-guard reduce is lowering, so it runs here rather than in the
			// optimizer, over converted structure.
			var reduced = ReduceIsTruePredicate(isTrue);

			if (!ReferenceEquals(reduced, isTrue))
				return Visit(reduced);

			return isTrue;
		}

		protected internal override IQueryElement VisitSqlCompareToExpression(SqlCompareToExpression element)
		{
			var newElement = base.VisitSqlCompareToExpression(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			var caseExpression = new SqlCaseExpression(
				new DbDataType(typeof(int)),
				[
					new(new SqlSearchCondition().AddGreater(element.Expression1, element.Expression2, DataOptions.LinqOptions.CompareNulls), new SqlValue(1)),
					new(new SqlSearchCondition().AddEqual(element.Expression1, element.Expression2, DataOptions.LinqOptions.CompareNulls), new SqlValue(0)),
				],
				new SqlValue(-1));

			return Visit(Optimize(NotifyReplaced(caseExpression, element)));
		}

		protected internal override IQueryElement VisitIsDistinctPredicate(SqlPredicate.IsDistinct predicate)
		{
			var newPredicate = base.VisitIsDistinctPredicate(predicate);

			if (!ReferenceEquals(newPredicate, predicate))
				return Visit(newPredicate);

			if (!SqlProviderFlags.IsDistinctFromSupported)
			{
				var converted = SupportsDistinctAsExistsIntersect
					? ConvertIsDistinctPredicateAsIntersect(predicate)
					: ConvertIsDistinctPredicate(predicate);

				if (!ReferenceEquals(converted, predicate))
				{
					return Visit(Optimize(NotifyReplaced(converted, predicate)));
				}
			}

			return predicate;
		}

		public IQueryElement ConvertIsDistinctPredicate(SqlPredicate.IsDistinct predicate)
		{
			/*
				(value1 IS NULL AND value2 IS NOT NULL) OR
				(value1 IS NOT NULL AND value2 IS NULL) OR
				(value1 <> value2)
			 */

			var searchCondition = new SqlSearchCondition(true);

			searchCondition
				.AddAnd(sc => sc
					.Add(new SqlPredicate.IsNull(predicate.Expr1, false))
					.Add(new SqlPredicate.IsNull(predicate.Expr2, true))
				)
				.AddAnd(sc => sc
					.Add(new SqlPredicate.IsNull(predicate.Expr1, true))
					.Add(new SqlPredicate.IsNull(predicate.Expr2, false))
				)
				.Add(
					new SqlPredicate.ExprExpr(predicate.Expr1, SqlPredicate.Operator.NotEqual, predicate.Expr2, null)
				);

			return searchCondition.MakeNot(predicate.IsNot);
		}

		protected virtual IQueryElement ConvertIsDistinctPredicateAsIntersect(SqlPredicate.IsDistinct predicate)
		{
			/*
				EXISTS(value1 INTERSECT value2)
			 */

			var expr1 = new SelectQuery();
			expr1.Select.AddColumn(predicate.Expr1);

			var expr2 = new SelectQuery();
			expr2.Select.AddColumn(predicate.Expr2);

			expr1.SetOperators.Add(new SqlSetOperator(expr2, SetOperation.Intersect));

			return new SqlPredicate.Exists(!predicate.IsNot, expr1);
		}

		public virtual IQueryElement ConvertExprExprPredicate(SqlPredicate.ExprExpr predicate)
		{
			var unwrapped = QueryHelper.UnwrapNullablity(predicate.Expr1);
			if (unwrapped.ElementType == QueryElementType.SqlRow)
			{
				var newPredicate = ConvertRowExprExpr(predicate, EvaluationContext);
				if (!ReferenceEquals(newPredicate, predicate))
				{
					return Visit(Optimize(NotifyReplaced(newPredicate, predicate)));
				}
			}

			var expr1IsNullable = predicate.Expr1.CanBeNullableOrUnknown(NullabilityContext, false);
			var expr2IsNullable = predicate.Expr2.CanBeNullableOrUnknown(NullabilityContext, false);

			// ExprExpr optimization over complex arguments
			// to avoid "complex_expression IS NULL" checks when possible by reducing NULL to UnknownAsValue
			if (predicate.UnknownAsValue != null && (expr1IsNullable || expr2IsNullable))
			{
				var expr1IsComplexWithUnknown = IsComplexNullable(predicate.Expr1);
				var expr2IsComplexWithUnknown = IsComplexNullable(predicate.Expr2);

				if (expr1IsComplexWithUnknown || expr2IsComplexWithUnknown)
				{
					switch (predicate.Operator)
					{
						case SqlPredicate.Operator.Equal:
						{
							if (IsInsidePredicate && (expr1IsNullable ^ expr2IsNullable))
							{
								// convert A == B where only A or B is null (and complex expression) to
								// IIF(A == B, true, false)
								return WrapCondition(false);
							}

							break;
						}

						case SqlPredicate.Operator.NotEqual:
						{
							if (expr1IsNullable ^ expr2IsNullable)
							{
								// convert A != B where only A or B is null (and complex expression) to
								// IIF(A == B, false, true)
								return WrapCondition(true);
							}

							break;
						}

						default:
						{
							if ((IsInsidePredicate || predicate.UnknownAsValue == true) && (expr1IsNullable || expr2IsNullable))
							{
								// convert A == B where only A or B is null (and complex expression) to
								// IIF(A op B, true, false)
								// or
								// IIF(A inverted_op B, false, true)
								return WrapCondition(predicate.UnknownAsValue.Value);
							}

							break;
						}
					}
				}

				ISqlPredicate WrapCondition(bool invert)
				{
					var trueValue  = new SqlValue(true);
					var falseValue = new SqlValue(false);

					var exprExpr = new SqlPredicate.ExprExpr(predicate.Expr1, predicate.Operator, predicate.Expr2, null);
					var condition = !invert
						? new SqlConditionExpression(exprExpr, trueValue, falseValue)
						// plain Invert will restore UnknownAsValue for comparison operators
						: new SqlConditionExpression(exprExpr.InvertWithoutNull(), falseValue, trueValue);

					if (!SqlProviderFlags.SupportsBooleanType)
						return new SqlPredicate.IsTrue(condition, trueValue, falseValue, null, false);
					else
						return new SqlPredicate.Expr(condition);
				}

				bool IsComplexNullable(ISqlExpression expr)
				{
					if (!QueryHelper.CanBeNullableOrUnknown(expr, NullabilityContext, false))
						return false;

					// decide on level of condition complexity to use IIF(cond, true, false)
					// istead of IS NULL checks
					return null != predicate.Find(static e =>
					{
						return e.ElementType is QueryElementType.SqlQuery;
					});
				}
			}

			// convert bool_exp_1 == bool_expr_2 to (x ? 1 : 0) == (y ? 1 : 0)
			// for providers that doesn't support boolean(predicate) comparison
			// or for predicates that could return UNKNOWN
			// Alternative could be to use IS [NOT] DISTINCT FROM predicate
			if (!SqlProviderFlags.SupportsPredicatesComparison
				// Operator check added as we perform optimization only for boolean operands, which cannot be used with non-equality operators
				|| (predicate.Operator is SqlPredicate.Operator.Equal or SqlPredicate.Operator.NotEqual && (expr1IsNullable || expr2IsNullable)))
			{
				var expr1IsPredicate = QueryHelper.UnwrapNullablity(predicate.Expr1).IsPredicate();
				var expr2IsPredicate = QueryHelper.UnwrapNullablity(predicate.Expr2).IsPredicate();

				var expr1IsConstant = QueryHelper.UnwrapNullablity(predicate.Expr1) is (SqlValue or SqlParameter { IsQueryParameter: false });
				var expr2IsConstant = QueryHelper.UnwrapNullablity(predicate.Expr2) is (SqlValue or SqlParameter { IsQueryParameter: false });

				var expr1 = expr1IsPredicate && !expr2IsConstant
					? WrapBooleanExpression(predicate.Expr1, includeFields : true, forceConvert: !SqlProviderFlags.SupportsPredicatesComparison)
					: predicate.Expr1;
				var expr2 = expr2IsPredicate && !expr1IsConstant
					? WrapBooleanExpression(predicate.Expr2, includeFields : true, forceConvert: !SqlProviderFlags.SupportsPredicatesComparison)
					: predicate.Expr2;

				if (!ReferenceEquals(expr1, predicate.Expr1) || !ReferenceEquals(expr2, predicate.Expr2))
				{
					return new SqlPredicate.ExprExpr(expr1, predicate.Operator, expr2, predicate.UnknownAsValue);
				}
			}

			return predicate;
		}

		static SqlField ExpectsUnderlyingField(ISqlExpression expr)
		{
			var result = QueryHelper.GetUnderlyingField(expr);
			if (result == null)
				throw new InvalidOperationException($"Cannot retrieve underlying field for '{expr.ToDebugString()}'.");
			return result;
		}

		protected internal override IQueryElement VisitInListPredicate(SqlPredicate.InList predicate)
		{
			var newElement = base.VisitInListPredicate(predicate);

			if (!ReferenceEquals(newElement, predicate))
				return Visit(newElement);

			// Same story as VisitExprExprPredicate: the null-item reduce is lowering, so it runs here rather than in the optimizer.
			var reduced = DeferPredicateReduce ? predicate : ReduceInListPredicate(predicate);

			if (!ReferenceEquals(reduced, predicate))
				return Visit(reduced);

			if (predicate.Expr1.ElementType == QueryElementType.SqlRow)
			{
				var converted = ConvertRowInList(predicate);
				if (!ReferenceEquals(converted, predicate))
				{
					converted = (ISqlPredicate)Optimize(NotifyReplaced(converted, predicate));
					converted = (ISqlPredicate)Visit(converted);
					return converted;
				}
			}

			if (predicate.Values.Count == 0)
				return SqlPredicate.MakeBool(predicate.IsNot);

			if (predicate.Values is [SqlParameter parameter])
			{
				var paramValue = parameter.GetParameterValue(EvaluationContext.ParameterValues);

				if (paramValue.ProviderValue == null)
					return SqlPredicate.MakeBool(predicate.IsNot);

				if (paramValue.ProviderValue is IEnumerable items)
				{
					if (predicate.Expr1 is ISqlTableSource table)
					{
						var keys  = table.GetKeys(true);

						if (keys == null || keys.Count == 0)
							throw new LinqToDBException("Cant create IN expression.");

						if (keys.Count == 1)
						{
							var values = new List<ISqlExpression>();
							var field  = ExpectsUnderlyingField(keys[0]);
							var cd     = field.ColumnDescriptor;

							foreach (var item in items)
							{
								values.Add(cd.GetSqlValueFromObject(item!));
							}

							if (values.Count == 0)
								return SqlPredicate.MakeBool(predicate.IsNot);

							return new SqlPredicate.InList(keys[0], null, predicate.IsNot, values);
						}

						{
							var sc = new SqlSearchCondition(true);

							foreach (var item in items)
							{
								var itemCond = new SqlSearchCondition();

								foreach (var key in keys)
								{
									var field    = ExpectsUnderlyingField(key);
									var cd       = field.ColumnDescriptor;
									var sqlValue = cd.GetSqlValueFromObject(item!);
									//TODO: review
									ISqlPredicate p = sqlValue.Value == null ?
										new SqlPredicate.IsNull  (field, false) :
										new SqlPredicate.ExprExpr(field, SqlPredicate.Operator.Equal, sqlValue, null);

									itemCond.Add(p);
								}

								sc.Add(itemCond);
							}

							if (sc.Predicates.Count == 0)
								return SqlPredicate.MakeBool(predicate.IsNot);

							return Optimize(sc.MakeNot(predicate.IsNot));
						}
					}

					if (predicate.Expr1 is SqlObjectExpression expr)
					{
						var parameters = expr.InfoParameters;
						if (parameters.Length == 1)
						{
							var values = new List<ISqlExpression>();

							foreach (var item in items)
								values.Add(expr.GetSqlValue(item!, 0));

							if (values.Count == 0)
								return SqlPredicate.MakeBool(predicate.IsNot);

							return new SqlPredicate.InList(parameters[0].Sql, null, predicate.IsNot, values);
						}

						var sc = new SqlSearchCondition(true);

						foreach (var item in items)
						{
							var itemCond = new SqlSearchCondition();

							for (var i = 0; i < parameters.Length; i++)
							{
								var sql   = parameters[i].Sql;
								var value = expr.GetSqlValue(item!, i);
								ISqlPredicate cond  = value == null ?
									new SqlPredicate.IsNull  (sql, false) :
									new SqlPredicate.ExprExpr(sql, SqlPredicate.Operator.Equal, value, null);

								itemCond.Predicates.Add(cond);
							}

							sc.Add(itemCond);
						}

						if (sc.Predicates.Count == 0)
							return SqlPredicate.MakeBool(predicate.IsNot);

						return Optimize(sc.MakeNot(predicate.IsNot));
					}
				}
			}

			return predicate;
		}

		protected internal override IQueryElement VisitSearchStringPredicate(SqlPredicate.SearchString predicate)
		{
			var newElement = base.VisitSearchStringPredicate(predicate);

			if (!ReferenceEquals(newElement, predicate))
				return Visit(newElement);

			var newPredicate = (IQueryElement)ConvertSearchStringPredicate(predicate);
			if (!ReferenceEquals(newPredicate, predicate))
			{
				newPredicate = Optimize(newPredicate);
				newPredicate = Visit(newPredicate);
			}

			return newPredicate;
		}

		public virtual ISqlPredicate ConvertSearchStringPredicate(SqlPredicate.SearchString predicate)
		{
			if (predicate.CaseSensitive.EvaluateBoolExpression(EvaluationContext) == false)
			{
				predicate = new SqlPredicate.SearchString(
					PseudoFunctions.MakeToLower(predicate.Expr1, MappingSchema),
					predicate.IsNot,
					PseudoFunctions.MakeToLower(predicate.Expr2, MappingSchema),
					predicate.Kind,
					new SqlValue(false));
			}

			return ConvertSearchStringPredicateViaLike(predicate);
		}

		#region LIKE support

		/// <summary>
		/// Escape sequence/character to escape special characters in LIKE predicate (defined by <see cref="LikeCharactersToEscape"/>).
		/// Default: <c>"~"</c>.
		/// </summary>
		public virtual string LikeEscapeCharacter => "~";
		public virtual string LikeWildcardCharacter => "%";
		public virtual bool LikePatternParameterSupport => true;
		public virtual bool LikeValueParameterSupport => true;
		/// <summary>
		/// Should be <see langword="true"/> for provider with <c>LIKE ... ESCAPE</c> modifier support.
		/// Default: <see langword="true"/>.
		/// </summary>
		public virtual bool LikeIsEscapeSupported => true;

		public virtual ISqlExpression CreateLikeEscapeCharacter() => new SqlValue(LikeEscapeCharacter);

		protected static readonly string[] StandardLikeCharactersToEscape = {"%", "_", "?", "*", "#", "[", "]"};

		/// <summary>
		/// Characters with special meaning in LIKE predicate (defined by <see cref="LikeCharactersToEscape"/>) that should be escaped to be used as matched character.
		/// Default: <c>["%", "_", "?", "*", "#", "[", "]"]</c>.
		/// </summary>
		public virtual string[] LikeCharactersToEscape => StandardLikeCharactersToEscape;

		public virtual string EscapeLikeCharacters(string str, string escape)
		{
			var newStr = str;

			newStr = newStr.Replace(escape, escape + escape, StringComparison.Ordinal);

			var toEscape = LikeCharactersToEscape;
			foreach (var s in toEscape)
			{
				newStr = newStr.Replace(s, escape + s, StringComparison.Ordinal);
			}

			return newStr;
		}

		ISqlExpression GenerateEscapeReplacement(ISqlExpression expression, ISqlExpression character, ISqlExpression escapeCharacter)
		{
			var result = PseudoFunctions.MakeReplace(expression, character, new SqlConcatExpression(true, escapeCharacter, character), MappingSchema);
			return result;
		}

		/// <summary>
		/// Implements LIKE pattern escaping logic for provider without ESCAPE clause support (<see cref="LikeIsEscapeSupported"/> is <see langword="false"/>).
		/// Default logic prefix characters from <see cref="LikeCharactersToEscape"/> with <see cref="LikeEscapeCharacter"/>.
		/// </summary>
		/// <param name="str">Raw pattern value.</param>
		/// <returns>Escaped pattern value.</returns>
		protected virtual string EscapeLikePattern(string str)
		{
			foreach (var s in LikeCharactersToEscape)
				str = str.Replace(s, LikeEscapeCharacter + s, StringComparison.Ordinal);

			return str;
		}

		public virtual ISqlExpression EscapeLikeCharacters(ISqlExpression expression, ref ISqlExpression? escape)
		{
			var newExpr = expression;

			escape ??= CreateLikeEscapeCharacter();

			newExpr = GenerateEscapeReplacement(newExpr, escape, escape);

			var toEscape = LikeCharactersToEscape;
			foreach (var s in toEscape)
			{
				newExpr = GenerateEscapeReplacement(newExpr, new SqlValue(s), escape);
			}

			return newExpr;
		}

		protected ISqlPredicate ConvertSearchStringPredicateViaLike(SqlPredicate.SearchString predicate)
		{
			if (predicate.Expr2.TryEvaluateExpression(EvaluationContext, out var patternRaw)
				&& Converter.TryConvertToString(patternRaw, out var patternRawValue))
			{
				if (patternRawValue == null)
					return new SqlPredicate.IsTrue(new SqlValue(true), new SqlValue(true), new SqlValue(false), null, predicate.IsNot);

				var patternValue = LikeIsEscapeSupported
					? EscapeLikeCharacters(patternRawValue, LikeEscapeCharacter)
					: EscapeLikePattern(patternRawValue);

				patternValue = predicate.Kind switch
				{
					SqlPredicate.SearchString.SearchKind.StartsWith => patternValue + LikeWildcardCharacter,
					SqlPredicate.SearchString.SearchKind.EndsWith => LikeWildcardCharacter + patternValue,
					SqlPredicate.SearchString.SearchKind.Contains => LikeWildcardCharacter + patternValue + LikeWildcardCharacter,
					_ => throw new InvalidOperationException($"Unexpected predicate kind: {predicate.Kind}"),
				};

				var patternExpr = LikePatternParameterSupport
					? QueryHelper.CreateSqlValue(patternValue, QueryHelper.GetDbDataType(predicate.Expr2, MappingSchema), predicate.Expr2)
					: new SqlValue(patternValue);

				var valueExpr = predicate.Expr1;
				if (!LikeValueParameterSupport)
				{
					predicate.Expr1.VisitAll(static e =>
					{
						if (e is SqlParameter p)
							p.IsQueryParameter = false;
					});
				}

				return new SqlPredicate.Like(valueExpr, predicate.IsNot, patternExpr,
					LikeIsEscapeSupported && (!string.Equals(patternValue, patternRawValue, StringComparison.Ordinal)) ? CreateLikeEscapeCharacter() : null);
			}
			else
			{
				ISqlExpression? escape = null;

				var patternExpr = EscapeLikeCharacters(predicate.Expr2, ref escape);

				var anyCharacterExpr = new SqlValue(LikeWildcardCharacter);

				patternExpr = predicate.Kind switch
				{
					SqlPredicate.SearchString.SearchKind.StartsWith => new SqlConcatExpression(true, patternExpr, anyCharacterExpr),
					SqlPredicate.SearchString.SearchKind.EndsWith   => new SqlConcatExpression(true, anyCharacterExpr, patternExpr),
					SqlPredicate.SearchString.SearchKind.Contains   => new SqlConcatExpression(true, anyCharacterExpr, patternExpr, anyCharacterExpr),
					_ => throw new InvalidOperationException($"Unexpected predicate kind: {predicate.Kind}"),
				};

				return new SqlPredicate.Like(predicate.Expr1, predicate.IsNot, patternExpr, LikeIsEscapeSupported ? escape : null);
			}
		}

		#endregion

		#region Visitor overrides

		protected internal override IQueryElement VisitIsNullPredicate(SqlPredicate.IsNull predicate)
		{
			var newElement = base.VisitIsNullPredicate(predicate);

			if (!ReferenceEquals(newElement, predicate))
				return Visit(newElement);

			if (NullabilityContext.IsEmpty)
				return predicate;

			if (QueryHelper.UnwrapNullablity(predicate.Expr1) is SqlRowExpression sqlRow)
			{
				if (ConvertRowIsNullPredicate(sqlRow, predicate.IsNot, out var rowIsNullFallback))
				{
					return Visit(rowIsNullFallback);
				}
			}

			return predicate;
		}

		protected internal override IQueryElement VisitSqlFunction(SqlFunction element)
		{
			var newElement = base.VisitSqlFunction(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			newElement = ConvertSqlFunction(element);
			if (!ReferenceEquals(newElement, element))
				return Visit(Optimize(NotifyReplaced(newElement, element)));

			return element;
		}

		protected internal override IQueryElement VisitSqlExtendedFunction(SqlExtendedFunction element)
		{
			var newElement = base.VisitSqlExtendedFunction(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			newElement = ConvertSqlExtendedFunction(element);
			if (!ReferenceEquals(newElement, element))
				return Visit(Optimize(NotifyReplaced(newElement, element)));

			// After the provider had its say, so a renamed function is normalized under the name it will be
			// emitted with. Idempotent - a re-visit of the rewritten node finds nothing left to change.
			newElement = NormalizeWindowOrderBy(element);
			if (!ReferenceEquals(newElement, element))
				return Visit(Optimize(newElement));

			return element;
		}

		protected internal override IQueryElement VisitSqlFunctionArgument(SqlFunctionArgument element)
		{
			var saveDeferPredicateReduce = BeginDeferPredicateReduce();
			var newElement = (SqlFunctionArgument)base.VisitSqlFunctionArgument(element);
			DeferPredicateReduce = saveDeferPredicateReduce;

			// Arguments are value positions, so a predicate passed as one (COUNT(x.Id == 2), LAG(x.Id == 2), ...)
			// has to be folded into a value, like ORDER BY / PARTITION BY items are.
			//
			var wrapped = FoldValuePredicate(newElement.Expression, includeFields : false, forceConvert : !SqlProviderFlags.SupportsPredicateInFunctionValuePosition);

			if (!ReferenceEquals(wrapped, newElement.Expression))
			{
				if (GetVisitMode(newElement) == VisitMode.Modify)
				{
					newElement.Modify(wrapped, newElement.Suffix);
				}
				else
				{
					newElement = new SqlFunctionArgument(wrapped, newElement.Modifier, newElement.Suffix);
				}
			}

			return newElement;
		}

		/// <summary>
		/// Brings a window's <c>ORDER BY</c> to a form every dialect accepts.
		/// </summary>
		/// <remarks>
		/// A sort key that holds the same value for every row orders nothing - all rows tie - so it is dropped, the
		/// same treatment <see cref="BasicSqlBuilder.BuildOrderByClause"/> gives a statement's <c>ORDER BY</c>. That
		/// alone settles the dialects that refuse a constant there (SQL Server and SAP HANA reject any constant;
		/// MySQL 8 reads an integer one as a legacy column position), because none of them ever sees one inside
		/// <c>OVER</c>. Only that ordering is rewritten here: the same node's <c>WITHIN GROUP</c> and <c>KEEP</c>
		/// order lists are built elsewhere and still carry a constant through verbatim.
		/// <para>
		/// Dropping can empty the clause, which is a problem of its own: on some providers a ranking function needs
		/// an <c>ORDER BY</c>, and so does a frame. <see cref="IsWindowOrderByRequired"/> says
		/// when that is the case, and the first key the caller wrote comes back wrapped by
		/// <see cref="WrapWindowOrderByConstant"/> - keeping the value, the direction and the NULLS position it was
		/// given - rather than being replaced by an invented one. Only a window that arrived with no <c>ORDER BY</c>
		/// at all has nothing to carry over, and that one gets a plain <c>1</c>; <c>Sql.Window.DefineWindow</c> with
		/// only a <c>PARTITION BY</c> reaches a ranking function that way.
		/// </para>
		/// </remarks>
		protected ISqlExpression NormalizeWindowOrderBy(SqlExtendedFunction func)
		{
			if (!func.IsWindowFunction)
				return func;

			var orderBy = func.OrderBy;

			var kept = orderBy == null || orderBy.TrueForAll(static i => !QueryHelper.IsConstantFast(i.Expression))
				? orderBy
				: orderBy.Where(static i => !QueryHelper.IsConstantFast(i.Expression)).ToList();

			if (kept is not { Count: > 0 } && IsWindowOrderByRequired(func))
			{
				// Where the stand-in cannot be parsed, the caller's key is what keeps the clause alive, so the node
				// is left exactly as it came - which is also what keeps this rewrite a fixed point, since a constant
				// handed back unwrapped would be dropped again on the next pass.
				if (orderBy is { Count: > 0 } && !CanWrapWindowOrderByConstant)
					return func;

				// Every row ties on a constant, so the first key decides the whole clause - the ones behind it never
				// get to break a tie, and are the only part actually dropped here.
				var original = orderBy is { Count: > 0 } ? orderBy[0] : null;

				kept =
				[
					new SqlWindowOrderItem(
						WrapWindowOrderByConstant(original?.Expression ?? new SqlValue(1)),
						original?.IsDescending  ?? false,
						original?.NullsPosition ?? Sql.NullsPosition.None),
				];
			}

			if (ReferenceEquals(kept, orderBy))
				return func;

			return func.WithOrderBy(kept is { Count: > 0 } ? kept : null);
		}

		/// <summary>
		/// Whether the provider insists on an <c>ORDER BY</c> inside this function's <c>OVER</c> clause. The default
		/// is <see langword="false"/>: standard SQL leaves the ordering optional, and most providers follow it.
		/// </summary>
		/// <remarks>
		/// Two things are answered here. <c>ROW_NUMBER</c>, from the flag that already states this very thing for the
		/// row-number paging emulation. And a frame whose boundaries are read off the sort key - a <c>GROUPS</c> frame,
		/// or a <c>RANGE</c> frame with a value offset - which the standard defines in terms of that key, so every
		/// dialect enforces it and no provider may opt out. Which <em>functions</em> carry the requirement is another
		/// matter entirely: providers disagree, so that part is left to the overrides, and PostgreSQL, SQLite, DuckDB,
		/// Firebird, YDB and MySQL 8 add nothing at all. YDB in particular must stay that way, since it cannot parse a
		/// scalar subquery as a sort key - it is safe here only because it rejects <c>RANGE</c> and <c>GROUPS</c> frames
		/// at translation, so the frame arm below can never fire for it.
		/// </remarks>
		protected virtual bool IsWindowOrderByRequired(SqlExtendedFunction func)
			=> (!SqlProviderFlags.IsRowNumberWithoutOrderBySupported && func.FunctionName is "ROW_NUMBER")
				|| func.FrameClause is { FrameType: SqlFrameClause.FrameTypeKind.Groups }
					or { FrameType: SqlFrameClause.FrameTypeKind.Range, Start.BoundaryType: SqlFrameBoundary.FrameBoundaryType.Offset }
					or { FrameType: SqlFrameClause.FrameTypeKind.Range, End.BoundaryType  : SqlFrameBoundary.FrameBoundaryType.Offset };

		/// <summary>
		/// The window functions no provider will order implicitly: a rank has to know what it is ranking, and
		/// <c>LAG</c>/<c>LEAD</c> have to know which row counts as the neighbour. Every provider that enforces an
		/// <c>ORDER BY</c> requirement at all covers at least these.
		/// </summary>
		/// <remarks>
		/// <c>NTILE</c> and <c>FIRST_VALUE</c>/<c>LAST_VALUE</c> are deliberately left out, because providers genuinely
		/// disagree on them: SQL Server and SAP HANA demand an ordering for all three, Oracle, DB2 and Informix for
		/// <c>NTILE</c> alone, ClickHouse for <c>NTILE</c> and nothing else, MariaDB for none of them. So is
		/// <c>ROW_NUMBER</c>, which <see cref="IsWindowOrderByRequired"/> answers from a provider flag. Each override
		/// adds the ones its own dialect needs.
		/// </remarks>
		protected static bool IsOrderDependentWindowFunction(string functionName)
			=> functionName is "RANK" or "DENSE_RANK" or "PERCENT_RANK" or "CUME_DIST" or "LAG" or "LEAD";

		/// <summary>
		/// Whether the scalar subquery <see cref="WrapWindowOrderByConstant"/> builds is parseable as a window sort
		/// key here. DuckDB is the exception: it takes one in a plain window but not inside a <c>RANGE</c> frame,
		/// and it accepts the bare constant there instead, so it keeps the caller's key rather than the stand-in.
		/// </summary>
		protected virtual bool CanWrapWindowOrderByConstant => true;

		/// <summary>
		/// Restates a constant window sort key as a scalar subquery, for a provider that demands an <c>ORDER BY</c>
		/// but refuses a constant one.
		/// </summary>
		/// <remarks>
		/// <c>(SELECT 1)</c> is constant in value but is not a constant <em>expression</em>, and that is the
		/// distinction the strict dialects draw: it is the documented T-SQL spelling of "no meaningful ordering",
		/// and Oracle and SAP HANA take it too, once their builders supply the dummy <c>FROM</c> a table-less query
		/// needs there. Wrapping rather than substituting keeps whatever the caller passed - <c>OrderBy(5)</c> stays
		/// a 5, and a captured local stays the parameter it became instead of vanishing from the command.
		/// <see cref="SelectQuery.DoNotRemove"/> stops query optimization from folding the subquery away.
		/// </remarks>
		protected virtual ISqlExpression WrapWindowOrderByConstant(ISqlExpression expression)
		{
			var query = new SelectQuery { DoNotRemove = true };

			query.Select.AddNewColumn(expression);

			return query;
		}

		protected internal override IQueryElement VisitSqlJoinedTable(SqlJoinedTable element)
		{
			var saveNullabilityContext = NullabilityContext;
			NullabilityContext = NullabilityContext.WithJoinSource(element.Table.Source);

			var newElement = base.VisitSqlJoinedTable(element);

			NullabilityContext = saveNullabilityContext;

			return newElement;
		}

		protected internal override IQueryElement VisitSqlExpression(SqlExpression element)
		{
			var newElement = base.VisitSqlExpression(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			newElement = ConvertSqlExpression(element);
			if (!ReferenceEquals(newElement, element))
			{
				newElement = Visit(Optimize(NotifyReplaced(newElement, element)));
			}

			return newElement;
		}

		protected internal override IQueryElement VisitLikePredicate(SqlPredicate.Like predicate)
		{
			var newElement = base.VisitLikePredicate(predicate);

			if (!ReferenceEquals(newElement, predicate))
				return Visit(newElement);

			newElement = ConvertLikePredicate(predicate);
			if (!ReferenceEquals(newElement, predicate))
			{
				newElement = Visit(Optimize(NotifyReplaced(newElement, predicate)));
			}

			return newElement;
		}

		protected internal override IQueryElement VisitSqlBinaryExpression(SqlBinaryExpression element)
		{
			// before the operands: a ~ is rewritten without knowing the operator above it
			var newElement = (IQueryElement)KeepNegatedBits(element);
			if (!ReferenceEquals(newElement, element))
				return Visit(NotifyReplaced(newElement, element));

			newElement = base.VisitSqlBinaryExpression(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			// before the dispatch: providers rewrite & | ^ into functions or other operators in their overrides
			newElement = TypeUnsignedBitwiseLiterals(element);
			if (!ReferenceEquals(newElement, element))
				return Visit(Optimize(NotifyReplaced(newElement, element)));

			newElement = ConvertSqlBinaryExpression(element);
			if (!ReferenceEquals(newElement, element))
			{
				newElement = Visit(Optimize(NotifyReplaced(newElement, element)));
			}

			return newElement;
		}

		protected internal override IQueryElement VisitSqlUnaryExpression(SqlUnaryExpression element)
		{
			var newElement = base.VisitSqlUnaryExpression(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			// before the dispatch: providers lower ~ in their overrides
			if (ConvertUnsignedNegation(element) is { } unsignedNegation)
				return Visit(Optimize(NotifyReplaced(unsignedNegation, element)));

			newElement = ConvertSqlUnaryExpression(element);
			if (!ReferenceEquals(newElement, element))
			{
				newElement = Visit(Optimize(NotifyReplaced(newElement, element)));
			}

			return newElement;
		}

		protected internal override IQueryElement VisitSqlInlinedSqlExpression(SqlInlinedSqlExpression element)
		{
			var newElement = base.VisitSqlInlinedSqlExpression(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			newElement = element.GetSqlExpression(EvaluationContext);
			if (!ReferenceEquals(newElement, element))
			{
				newElement = Visit(Optimize(NotifyReplaced(newElement, element)));
			}

			return newElement;
		}

		protected internal override IQueryElement VisitSqlInlinedToSqlExpression(SqlInlinedToSqlExpression element)
		{
			var newElement = base.VisitSqlInlinedToSqlExpression(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			newElement = element.GetSqlExpression(EvaluationContext);
			if (!ReferenceEquals(newElement, element))
			{
				newElement = Visit(Optimize(NotifyReplaced(newElement, element)));
			}

			return newElement;
		}

		protected internal override IQueryElement VisitBetweenPredicate(SqlPredicate.Between predicate)
		{
			var newElement = base.VisitBetweenPredicate(predicate);

			if (!ReferenceEquals(newElement, predicate))
				return Visit(newElement);

			if (!SqlProviderFlags.RowConstructorSupport.HasFlag(RowFeature.Between) && QueryHelper.UnwrapNullablity(predicate.Expr1) is SqlRowExpression)
			{
				return Visit(Optimize(NotifyReplaced(ConvertBetweenPredicate(predicate), predicate)));
			}

			return newElement;
		}

		protected internal override IQueryElement VisitInSubQueryPredicate(SqlPredicate.InSubQuery predicate)
		{
			if (predicate.DoNotConvert)
				return base.VisitInSubQueryPredicate(predicate);

			var newPredicate = base.VisitInSubQueryPredicate(predicate);

			if (!ReferenceEquals(newPredicate, predicate))
				return Visit(newPredicate);

			var reconciled = ReconcileDurationUnits(predicate);
			if (reconciled != null)
				return Visit(reconciled);

			var doNotSupportCorrelatedSubQueries = SqlProviderFlags.SupportedCorrelatedSubqueriesLevel == 0;

			var testExpression  = predicate.Expr1;
			var valueExpression = predicate.SubQuery.Select.Columns[0].Expression;

			if (NullabilityContext.CanBeNull(testExpression) && NullabilityContext.CanBeNull(valueExpression))
			{
				if (doNotSupportCorrelatedSubQueries)
				{
					newPredicate = EmulateNullability(predicate);

					if (!ReferenceEquals(newPredicate, predicate))
						return Visit(newPredicate);
				}
				else
				{
					return Visit(ConvertToExists(predicate));
				}
			}

			if (!doNotSupportCorrelatedSubQueries && (DataOptions.LinqOptions.PreferExistsForScalar || SqlProviderFlags.IsExistsPreferableForContains))
			{
				return Visit(ConvertToExists(predicate));
			}

			if (NullabilityContext.CanBeNull(testExpression) && !NullabilityContext.CanBeNull(valueExpression) && predicate.IsNot)
			{
				var withoutNull = new SqlPredicate.InSubQuery(testExpression, predicate.IsNot, predicate.SubQuery, true);

				var sc = new SqlSearchCondition(predicate.IsNot)
					.Add(new SqlPredicate.IsNull(testExpression, false))
					.Add(withoutNull);

				return Visit(sc);
			}

			return predicate;
		}

		protected internal override IQueryElement VisitSqlOrderByItem(SqlOrderByItem element)
		{
			var saveDeferPredicateReduce = BeginDeferPredicateReduce();
			var newElement = (SqlOrderByItem)base.VisitSqlOrderByItem(element);
			DeferPredicateReduce = saveDeferPredicateReduce;

			var wrapped = FoldValuePredicate(newElement.Expression, includeFields : false);

			if (!ReferenceEquals(wrapped, newElement.Expression))
			{
				if (GetVisitMode(newElement) == VisitMode.Modify)
				{
					newElement.Expression = wrapped;
				}
				else
				{
					newElement = new SqlOrderByItem(wrapped, newElement.IsDescending, newElement.IsPositioned, newElement.NullsPosition);
				}
			}

			return newElement;
		}

		protected internal override IQueryElement VisitSqlWindowOrderItem(SqlWindowOrderItem element)
		{
			var saveDeferPredicateReduce = BeginDeferPredicateReduce();
			var newElement = (SqlWindowOrderItem)base.VisitSqlWindowOrderItem(element);
			DeferPredicateReduce = saveDeferPredicateReduce;

			var wrapped = FoldValuePredicate(newElement.Expression, includeFields : false);

			if (!ReferenceEquals(wrapped, newElement.Expression))
			{
				if (GetVisitMode(newElement) == VisitMode.Modify)
				{
					newElement.Modify(wrapped);
				}
				else
				{
					newElement = new SqlWindowOrderItem(wrapped, newElement.IsDescending, newElement.NullsPosition);
				}
			}

			return newElement;
		}

		protected internal override IQueryElement VisitSqlSetExpression(SqlSetExpression element)
		{
			var saveDeferPredicateReduce = BeginDeferPredicateReduce();
			var newElement = (SqlSetExpression)base.VisitSqlSetExpression(element);
			DeferPredicateReduce = saveDeferPredicateReduce;

			while (newElement.Column is SqlCastExpression cast)
			{
				var newColumn = cast.Expression;
				var newValue  = newElement.Expression == null ? null : new SqlCastExpression(newElement.Expression, QueryHelper.GetDbDataType(newColumn, MappingSchema), null, false);

				if (GetVisitMode(newElement) == VisitMode.Modify)
				{
					newElement.Column = newColumn;
					newElement.Expression = newValue;
				}
				else
				{
					newElement = new SqlSetExpression(newColumn, newValue);
				}
			}

			var wrapped = newElement.Expression == null ? null : FoldValuePredicate(newElement.Expression, includeFields : false, forceConvert: ForceConvertSetValue, withNull: newElement.Column.CanBeNullable(NullabilityContext));

			if (!ReferenceEquals(wrapped, newElement.Expression))
			{
				if (wrapped != null)
					wrapped = (ISqlExpression)Optimize(wrapped);
				if (GetVisitMode(newElement) == VisitMode.Modify)
				{
					newElement.Expression = wrapped;
				}
				else
				{
					newElement = new SqlSetExpression(newElement.Column, wrapped);
				}
			}

			return newElement;
		}

		protected override ISqlExpression VisitSqlGroupByItem(ISqlExpression element)
		{
			var saveDeferPredicateReduce = BeginDeferPredicateReduce();
			var newItem = base.VisitSqlGroupByItem(element);
			DeferPredicateReduce = saveDeferPredicateReduce;

			return FoldValuePredicate(newItem, includeFields: false);
		}

		protected override ISqlExpression VisitSqlExtendedFunctionPartition(SqlExtendedFunction function, ISqlExpression partition)
		{
			var saveDeferPredicateReduce = BeginDeferPredicateReduce();
			var newItem = base.VisitSqlExtendedFunctionPartition(function, partition);
			DeferPredicateReduce = saveDeferPredicateReduce;

			return FoldValuePredicate(newItem, includeFields: false, forceConvert: !SqlProviderFlags.SupportsPredicateInFunctionValuePosition);
		}

		/// <summary>
		/// A cast is re-derived on each visit rather than replayed from the transformation map: its conversion is
		/// frequently lowered and then reduced further, so a replayed intermediate would resurface in its un-reduced form.
		/// </summary>
		protected override bool IsReplaceable(IQueryElement element) => element is not SqlCastExpression;

		/// <remarks>
		/// Over integral storage an interval is its stored amount, so the node simply disappears here. The read path
		/// turns the amount back into a <see cref="TimeSpan"/> through the operand's column descriptor, which
		/// <see cref="QueryHelper.GetColumnDescriptor(ISqlExpression)"/> reaches by looking through this node.
		/// <para>
		/// Which makes reaching that descriptor an invariant rather than a convenience: past this point the SQL value
		/// no longer says what unit it counts, so whatever wraps or rewrites it - a cast, a function, a projection
		/// into a derived table, a branch of a set operation - has to leave the descriptor reachable from the result.
		/// Where it does not, the statement stays valid and the value is read through the wrong conversion, which is
		/// the one failure the lowering cannot see for itself. <see cref="BasicSqlBuilder"/> refuses this node rather
		/// than rendering its operand for the same reason: a provider that never lowered it away should say so, not
		/// quietly emit a bare number where a duration was meant.
		/// </para>
		/// </remarks>
		protected internal override IQueryElement VisitSqlIntervalExpression(SqlIntervalExpression element)
		{
			return Visit(element.Value);
		}

		/// <summary>
		/// Whether an elapsed date difference can be lowered to a value here.
		/// </summary>
		/// <remarks>
		/// Declared beside the lowering it describes, and read by the member translator through
		/// <c>ITranslationContext.ProviderFlags</c>. The translator has to ask before it builds anything, because
		/// a difference it does not build stays an ordinary .NET subtraction and is computed on materialisation -
		/// and by the time this visitor runs, the read expression is already bound to its columns, so there is no
		/// going back.
		/// </remarks>
		public virtual bool CanLowerIntervalDifference => false;

		/// <summary>
		/// Whether a member of an elapsed date difference can be lowered. Defaults to whatever the difference
		/// itself can do.
		/// </summary>
		/// <remarks>
		/// Separate because one provider has only this half: Access counts elapsed units well enough to answer
		/// <c>TotalHours</c>, but its <c>DateDiff</c> is a 32-bit count that overflows once scaled to ticks, so
		/// the interval never becomes a value there.
		/// </remarks>
		public virtual bool CanLowerIntervalPart => CanLowerIntervalDifference;

		/// <summary>
		/// The finest unit this provider can actually resolve when it measures elapsed time. Defaults to
		/// <see cref="SqlIntervalUnit.Tick"/> - no loss.
		/// </summary>
		/// <remarks>
		/// Distinct from <see cref="FinestDateUnit"/>, which names the finest unit the provider's own difference
		/// function counts in. A provider may measure elapsed time some other way and still be limited: SQLite goes
		/// through <c>julianday</c>, whose double holds about 47 microseconds of a Julian day number, so its
		/// measurement is rounded to the millisecond however the value is stored.
		/// <para>
		/// Read by the member translator, which declines to build a <em>component</em> in a unit finer than this.
		/// Such a component is not merely less precise - it is identically zero, because the count it is taken
		/// from was rounded to a coarser unit first. Declining leaves the member to .NET, which has both dates and
		/// can answer exactly.
		/// </para>
		/// </remarks>
		public virtual SqlIntervalUnit IntervalResolution => SqlIntervalUnit.Tick;

		/// <summary>
		/// Whether an elapsed date difference can become a tick count here. Defaults to yes.
		/// </summary>
		/// <remarks>
		/// A provider answering no has no way to reach a unit finer than <see cref="IntervalResolution"/> at all:
		/// <see cref="ElapsedTicks"/> leaves it nothing to divide, and its own difference function cannot name such
		/// a unit either. Access is the case - its <c>DateDiff</c> is a 32-bit count that overflows once scaled to
		/// ticks.
		/// <para>
		/// Read by the member translator, which declines to build a <em>total</em> in a unit finer than the
		/// resolution when this is false. Left to be built, that node reaches the SQL builder, which can only
		/// throw - and a throw there takes with it the projection's fall back to .NET, the one place the member can
		/// still be answered exactly. A total is otherwise left alone, because a coarser measurement makes one
		/// quantised rather than meaningless, which is why this is asked rather than the resolution alone.
		/// </para>
		/// </remarks>
		public virtual bool CanMeasureDifferenceInTicks => true;

		/// <summary>
		/// Whether <see cref="LowerTemporalArithmetic"/> can express a date shifted by an interval at all.
		/// </summary>
		/// <remarks>
		/// Read by the member translator so a declared duration added to a date is declined while the expression is
		/// still being built, rather than reaching the builder as a node nothing can render - a refusal there has no
		/// client-side fallback left. The default follows what the base implementation needs: it spends the amount
		/// through <see cref="ShiftDate"/> at <see cref="FinestDateUnit"/>, so a provider that names no finest unit
		/// cannot lower one.
		/// <para>
		/// Only the <em>declared</em> half is declined early. A shift by a computed difference is left to be built,
		/// because <c>start + (end - start)</c> cancels against the difference it came from and asks the provider
		/// for nothing - refusing it here would sink a query that works everywhere.
		/// </para>
		/// </remarks>
		public virtual bool CanLowerIntervalShift => FinestDateUnit != null;

		protected internal override IQueryElement VisitSqlTemporalArithmeticExpression(SqlTemporalArithmeticExpression element)
		{
			var lowered = LowerTemporalArithmetic(element);
			// Optimized before it is visited, like every other rewrite here: the statement-level optimizer has already
			// run, so the redundant casts a lowering builds would otherwise stay in the SQL - and a remote query, which is
			// optimized again on the server, would drop them and render differently from the same query run directly.
			if (lowered != null)
				return Visit(Optimize(lowered));

			return base.VisitSqlTemporalArithmeticExpression(element);
		}

		/// <summary>
		/// Lowers a date/time value shifted by an interval.
		/// </summary>
		/// <remarks>
		/// There is no default. A provider with a native interval type applies the operator directly; one that
		/// lowered the interval to a tick count has to spend that count through its own <c>DATEADD</c>, whose
		/// argument is usually a 32-bit integer and so cannot take ticks in one step.
		/// <para>
		/// Left alone, the node reaches the builder and is refused by name. That is the point of it existing: the
		/// generic binary handling would otherwise put a plain operator between a date and a number, which a
		/// database evaluates into something that still looks like a date.
		/// </para>
		/// </remarks>
		/// <returns><see langword="null"/> when the provider cannot express the shift.</returns>
		protected virtual ISqlExpression? LowerTemporalArithmetic(SqlTemporalArithmeticExpression element)
		{
			if (FinestDateUnit is not { } finest)
				return null;

			if (!SqlIntervalUnits.TryGetTicksRatio(finest, out var ticksPerFine, out var fineDenominator))
				return null;

			var longType = Factory.GetDbDataType(typeof(long));
			var ticks    = element.IsSubtract ? Factory.Multiply(longType, element.Interval, -1L) : element.Interval;

			// Days, then seconds within the day, then the sub-second part in the finest unit the provider counts.
			// Split this way because DATEADD and its equivalents take a 32-bit amount: a tick count overflows it
			// within minutes, while a day count covers millennia and each remainder is bounded by its own unit.
			var days      = TruncateDivide(ticks, TimeSpan.TicksPerDay);
			var seconds   = TruncateDivide(TruncateRemainder(ticks, TimeSpan.TicksPerDay), TimeSpan.TicksPerSecond);
			var remainder = TruncateRemainder(ticks, TimeSpan.TicksPerSecond);

			// A fine unit may be finer than a tick, in which case the remainder scales up rather than divides.
			var fine = fineDenominator != 1
				? Factory.Multiply(longType, remainder, fineDenominator)
				: TruncateDivide(remainder, ticksPerFine);

			var shifted = ShiftDate(SqlIntervalUnit.Day, days, element.Temporal);
			if (shifted == null)
				return null;

			shifted = ShiftDate(SqlIntervalUnit.Second, seconds, shifted);
			if (shifted == null)
				return null;

			return ShiftDate(finest, fine, shifted);
		}

		protected internal override IQueryElement VisitSqlIntervalDifferenceExpression(SqlIntervalDifferenceExpression element)
		{
			var lowered = LowerIntervalDifference(element);
			if (lowered != null)
				return Visit(Optimize(lowered));

			return base.VisitSqlIntervalDifferenceExpression(element);
		}

		protected internal override IQueryElement VisitSqlTimeZoneConversionExpression(SqlTimeZoneConversionExpression element)
		{
			var lowered = LowerTimeZoneConversion(element);
			if (lowered != null)
				return Visit(lowered);

			return base.VisitSqlTimeZoneConversionExpression(element);
		}

		/// <summary>
		/// The SQL of a lowered time zone conversion, which is NULL where the value is.
		/// </summary>
		/// <remarks>
		/// The zone counts only when it is computed, as a column is. A captured name always counts as nullable, so it
		/// would add a NULL check to every comparison.
		/// </remarks>
		protected static ISqlExpression ZoneConversion(DbDataType type, int precedence, string expression, ISqlExpression value, ISqlExpression zone)
		{
			var nullability = QueryHelper.UnwrapNullablity(zone) is SqlValue or SqlParameter
				? ParametersNullabilityType.SameAsFirstParameter
				: ParametersNullabilityType.IfAnyParameterNullable;

			return new SqlExpression(type, expression, precedence, SqlFlags.None, nullability, value, zone);
		}

		/// <summary>
		/// Whether this provider can render the given time zone conversion. Answered before the node is built, so a
		/// provider that cannot express one is refused by name at translation time rather than reaching the builder
		/// and throwing.
		/// </summary>
		/// <remarks>
		/// The three kinds are separate capabilities. A provider whose offset-carrying type keeps the instant and
		/// nothing else can often still read the wall clock in a named zone and attach a zone to a wall clock, so it
		/// answers <see langword="true"/> for <see cref="SqlTimeZoneConversionKind.ToWallTime"/> and
		/// <see cref="SqlTimeZoneConversionKind.AttachZone"/> and <see langword="false"/> for
		/// <see cref="SqlTimeZoneConversionKind.ConvertZone"/>.
		/// </remarks>
		public virtual bool CanLowerTimeZoneConversion(SqlTimeZoneConversionKind kind) => false;

		/// <summary>
		/// Whether this provider can render the given conversion when the zone is a fixed offset - a
		/// <see cref="TimeSpan"/> or the literal <c>'UTC'</c> - rather than a zone name.
		/// </summary>
		/// <remarks>
		/// Answers <see cref="CanLowerTimeZoneConversion"/> by default, since a dialect that converts to a named zone
		/// usually converts to an offset too. Override it where the two differ: a dialect with offset functions but
		/// no zone database answers <see langword="true"/> here alone, and one that cannot spell an offset where a
		/// zone name goes answers <see langword="false"/>.
		/// </remarks>
		public virtual bool CanLowerFixedOffsetConversion(SqlTimeZoneConversionKind kind) => CanLowerTimeZoneConversion(kind);

		/// <summary>
		/// Whether the provider's grammar demands a constant in the time zone position rather than accepting a bind.
		/// </summary>
		/// <remarks>
		/// Oracle rejects a bind there outright - <c>AT TIME ZONE :p</c> raises ORA-02000 while the same statement
		/// with a literal answers - so the zone is written into the SQL. The statement then depends on its parameters and
		/// is rebuilt for each execution, which is what keeps two different zones from sharing one SQL text.
		/// </remarks>
		public virtual bool RequiresConstantTimeZone => false;

		/// <summary>
		/// The <c>±HH:mm</c> spelling of a zone operand that names a fixed offset rather than a zone, for the
		/// dialects that take the two in different syntax.
		/// </summary>
		/// <remarks>
		/// Only a value or a parameter already demoted to a constant is read. A bound one is refused rather than
		/// spelled out, because its offset would be baked into SQL the query cache then serves for a different one.
		/// An offset <see cref="DateTimeOffset"/> itself rejects throws, as the CLR does, rather than being rounded
		/// into one the server accepts.
		/// </remarks>
		/// <exception cref="LinqToDBException">The offset is not whole minutes, or lies beyond 14 hours.</exception>
		protected bool TryGetZoneOffset(ISqlExpression zone, [NotNullWhen(true)] out string? text)
		{
			text = null;

			var unwrapped = QueryHelper.UnwrapNullablity(zone);

			if (unwrapped is not (SqlValue or SqlParameter { IsQueryParameter: false }))
				return false;

			if (!unwrapped.TryEvaluateExpression(EvaluationContext, out var evaluated) || evaluated is not TimeSpan offset)
				return false;

			if (offset.Ticks % TimeSpan.TicksPerMinute != 0 || offset.Duration() > TimeSpan.FromHours(14))
				throw new LinqToDBException(string.Format(CultureInfo.InvariantCulture, ErrorHelper.Error_TimeZone_InvalidOffset, offset));

			text = string.Create(
				CultureInfo.InvariantCulture,
				$"{(offset < TimeSpan.Zero ? '-' : '+')}{Math.Abs(offset.Hours):00}:{Math.Abs(offset.Minutes):00}");

			return true;
		}

		/// <summary>
		/// Lowers a time zone conversion into this provider's spelling of it - an infix <c>AT TIME ZONE</c>, a
		/// function such as <c>CONVERT_TZ</c> or <c>toTimeZone</c>, or a cast around either.
		/// </summary>
		/// <remarks>
		/// An infix form writes its own parentheses rather than asking for them through <c>Precedence</c>, because
		/// that one number plays both roles: it decides whether the parent wraps this fragment <em>and</em> serves as
		/// the parent precedence its own operands are rendered against. <c>Unknown</c> buys the outer parentheses -
		/// which PostgreSQL's postfix <c>::</c> needs, since it binds tighter than <c>AT TIME ZONE</c> - at the cost
		/// of the inner ones, so <c>ToWallTime(a - b, z)</c> comes out as <c>a - b AT TIME ZONE z</c>.
		/// </remarks>
		/// <returns><see langword="null"/> when the provider has no form for this kind.</returns>
		protected virtual ISqlExpression? LowerTimeZoneConversion(SqlTimeZoneConversionExpression element)
		{
			return null;
		}

		/// <summary>
		/// Lowers <c>End - Start</c> into the elapsed time as a value, in whatever form the read path turns back
		/// into a <see cref="TimeSpan"/>.
		/// </summary>
		/// <remarks>
		/// Over integral storage that form is the tick count, which is the default. A provider with a native
		/// interval type overrides this to produce one instead - the value is the same duration either way, and
		/// which representation is used is exactly the provider's business.
		/// </remarks>
		/// <returns><see langword="null"/> when the provider has no exact form, leaving the expression untranslated.</returns>
		protected virtual ISqlExpression? LowerIntervalDifference(SqlIntervalDifferenceExpression element)
		{
			return ElapsedTicks(element);
		}

		/// <summary>
		/// Elapsed ticks between two date/time values, exactly.
		/// </summary>
		/// <remarks>
		/// The one quantity that has to be a tick count rather than any equivalent duration, because
		/// <see cref="TimeSpan.Ticks"/> asks for it by name. Unlike the other members it is not a count of whole
		/// units that anchoring can correct, so a provider answers it or does not - one that cannot produce it
		/// <em>exactly</em>, at the resolution its own date type stores, returns <see langword="null"/> rather than
		/// approximating.
		/// <para>
		/// The default derives it from the counting primitives, so a provider that has those needs nothing more:
		/// whole elapsed days, plus the remainder counted in <see cref="FinestDateUnit"/>. Neither part can
		/// overflow - the day count is small for any range a <see cref="TimeSpan"/> can hold, and the remainder is
		/// measured across a window shorter than one day - which is what makes this preferable to counting the
		/// whole range in a fine unit. A provider with a single exact expression for the difference overrides it
		/// with that instead.
		/// </para>
		/// </remarks>
		/// <returns><see langword="null"/> when the provider has no exact form, leaving the expression untranslated.</returns>
		protected virtual ISqlExpression? ElapsedTicks(SqlIntervalDifferenceExpression element)
		{
			if (FinestDateUnit is not { } finest)
				return null;

			if (!SqlIntervalUnits.TryGetTicksRatio(finest, out var ticksPerFine, out var fineDenominator))
				return null;

			// Deliberately the raw boundary count, uncorrected: whatever it lands on, the remainder is measured
			// from that exact point, so an overshoot comes back as a negative remainder of the same size and the
			// two telescope. Correcting it here would only duplicate the count through a CASE for no gain.
			//
			// Days, not seconds, and the choice is what makes the whole CLR range reachable. A shift takes a
			// 32-bit amount on the providers that come through here, so the anchor's unit sets the ceiling: in
			// seconds that is 2^31 seconds, which is 68 years - close enough to ordinary that a person's age
			// crosses it - while in days it is far past what a date can hold. Nothing else grows in exchange: the
			// remainder spans at most one day, so counting it even in nanoseconds stays four orders below the
			// 64-bit limit, and the whole part reaches about 3.2e18 ticks against a limit of 9.2e18.
			var days = CountDateBoundaries(SqlIntervalUnit.Day, element.Start, element.End);
			if (days == null)
				return null;

			var anchor = ShiftDate(SqlIntervalUnit.Day, days, element.Start);
			if (anchor == null)
				return null;

			var remainder = CountDateBoundaries(finest, anchor, element.End);
			if (remainder == null)
				return null;

			var longType = Factory.GetDbDataType(typeof(long));

			// A fine unit may be finer than a tick - a nanosecond is a hundredth of one - so the ratio is applied
			// as a fraction. Plain division, not the truncating helper: the count is a whole number of ticks by
			// construction, so no rounding rule can disagree about the result.
			if (ticksPerFine != 1)
				remainder = Factory.Multiply(longType, remainder, ticksPerFine);

			if (fineDenominator != 1)
				remainder = Factory.Div(longType, remainder, Factory.Value(longType, fineDenominator));

			// Scaled in two steps rather than by the tick count of a day directly, and the reason is the type a
			// literal takes rather than arithmetic: 864000000000 is past the 32-bit range, and a provider that
			// reads such a literal as decimal makes the whole product decimal with it - the value stays right and
			// arrives as the wrong CLR type, which the reader then refuses. Both factors here fit in 32 bits, so
			// the product stays integral wherever the day count already is.
			var wholeTicks = Factory.Multiply(longType,
				Factory.Multiply(longType, days, (long)TimeSpan.TicksPerDay / TimeSpan.TicksPerSecond),
				TimeSpan.TicksPerSecond);

			return Factory.Add(longType, wholeTicks, remainder);
		}

		/// <summary>
		/// Shifts a date/time value by a whole number of units - the provider's <c>DATEADD</c>.
		/// </summary>
		/// <remarks>
		/// Must be exact: the anchor correction in <see cref="IntervalLowering"/> shifts by a computed count and
		/// compares the result against the original, so an approximate shift would produce an off-by-one count.
		/// </remarks>
		protected virtual ISqlExpression? ShiftDate(SqlIntervalUnit unit, ISqlExpression amount, ISqlExpression date)
		{
			return null;
		}

		/// <summary>
		/// Counts unit boundaries crossed between two date/time values - the provider's <c>DATEDIFF</c>.
		/// </summary>
		/// <remarks>
		/// Boundary counting, not elapsed time. It is deliberately the wrong answer on its own: it is the cheap
		/// starting estimate that the anchor correction turns into the elapsed count, and being a count of whole
		/// units it cannot overflow the way a fine-grained difference over the same range would.
		/// </remarks>
		protected virtual ISqlExpression? CountDateBoundaries(SqlIntervalUnit unit, ISqlExpression start, ISqlExpression end)
		{
			return null;
		}

		/// <summary>
		/// Finest unit this provider can count date boundaries in, used for the fractional part of a
		/// <c>Total*</c> member. <see langword="null"/> means totals of a date difference are not supported.
		/// </summary>
		/// <remarks>
		/// Only ever applied to a window shorter than one of the requested units, so it cannot overflow however
		/// far apart the two dates are - which is what makes a total expressible at all. Taking the whole
		/// difference in this unit would overflow: a century in ticks is more than <see cref="long"/> holds.
		/// </remarks>
		protected virtual SqlIntervalUnit? FinestDateUnit => null;

		/// <summary>
		/// Whether <see cref="ElapsedTicks"/> is fine enough to answer the individual members, or only the
		/// difference taken as a whole. Defaults to yes.
		/// </summary>
		/// <remarks>
		/// A tick count answers every member with far less SQL, but only where it resolves what the provider
		/// stores. Access counts seconds while an OLE Automation date holds fractions of one, so its count can sit
		/// a second from the truth - enough to move <c>Hours</c> across a boundary - and counting each unit with
		/// the correction against the actual dates stays exact there. The tick count still answers the difference
		/// itself, which has no other form.
		/// </remarks>
		protected virtual bool ElapsedTicksResolveMembers => true;

		protected internal override IQueryElement VisitSqlIntervalPartExpression(SqlIntervalPartExpression element)
		{
			// Lower before visiting children: the child interval carries the unit this needs, and visiting it
			// first would unwrap it to a bare amount.
			var lowered = LowerIntervalPart(element);
			if (lowered != null)
				return Visit(Optimize(lowered));

			return base.VisitSqlIntervalPartExpression(element);
		}

		/// <summary>
		/// Lowers an interval part to SQL. The default uses <see cref="IntervalLowering"/>'s integral-storage
		/// strategy; providers with a native interval type override this to use it instead.
		/// </summary>
		/// <returns><see langword="null"/> when the part cannot be produced exactly, leaving it untranslated.</returns>
		protected virtual ISqlExpression? LowerIntervalPart(SqlIntervalPartExpression element)
		{
			// A part of a computed difference is answered by counting elapsed units directly. .NET defines the
			// member as _ticks / TicksPerUnit, and the anchor count reproduces that quotient exactly - forming a
			// tick count first would only reintroduce the overflow and precision limits it exists to avoid.
			// Unwrap first: the translator's placeholder may carry a nullability wrapper around the difference.
			if (QueryHelper.UnwrapNullablity(element.Interval) is SqlIntervalDifferenceExpression difference)
			{
				// Ticks is the exception: it is the whole difference, not a count of units, so counting cannot
				// answer it. It is the same quantity the provider produces for a bare difference over integral
				// storage.
				if (element is { Unit: SqlIntervalUnit.Tick, Kind: SqlIntervalPartKind.Total })
				{
					var ticks = ElapsedTicks(difference);

					return ticks == null ? null : Factory.Cast(ticks, element.Type);
				}

				// Every member follows from the tick count, and .NET defines them that way, so where the count is
				// fine enough this is both the shorter SQL and the closer reading of the CLR.
				if (ElapsedTicksResolveMembers && ElapsedTicks(difference) is { } exact)
					return IntervalLowering.FromTicks(Factory, exact, element, TruncateDivide, TruncateRemainder);

				// The two ask for different counts. A component is the whole number itself, so it needs the
				// corrected one - nothing follows it to absorb an overshoot. A total is followed by its leftover,
				// which is measured from wherever the anchor landed and cancels the overshoot, so it takes the raw
				// count and leaves the correction out of the expression entirely.
				if (element.Kind == SqlIntervalPartKind.Component)
				{
					var whole = IntervalLowering.ElapsedUnits(Factory, difference, element.Unit, CountDateBoundaries, ShiftDate);

					if (whole != null)
						return Factory.Cast(IntervalLowering.WrapComponent(Factory, whole, element.Unit, element.Within, TruncateRemainder), element.Type);
				}
				else
				{
					var total = IntervalLowering.ElapsedTotal(
						Factory, difference, element.Unit, FinestDateUnit, CountDateBoundaries, ShiftDate);

					if (total != null)
						return Factory.Cast(total, element.Type);
				}

				// Counting could not reach this unit either. A coarse tick count still beats leaving the member
				// untranslated, which is what it would have been before any of this existed.
				var elapsed = ElapsedTicks(difference);

				return elapsed == null ? null : IntervalLowering.FromTicks(Factory, elapsed, element, TruncateDivide, TruncateRemainder);
			}

			return IntervalLowering.LowerPart(Factory, element, TruncateDivide, TruncateRemainder);
		}

		/// <summary>
		/// Integer division truncating toward zero, as CLR integer division is, or <see langword="null"/> when the
		/// dialect's <c>/</c> already is that between two integers.
		/// </summary>
		/// <remarks>
		/// Called for every <c>/</c> whose result and operands are all integer types, and by
		/// <see cref="TruncateDivide"/>. A provider whose <c>/</c> returns a fraction between two integers overrides
		/// it. The result is re-visited, so it must not itself be an integer-typed <c>/</c>: a function, a
		/// template, another operator, or a <c>/</c> typed fractional under a truncating function or cast.
		/// </remarks>
		protected virtual ISqlExpression? IntegerDivide(DbDataType type, ISqlExpression dividend, ISqlExpression divisor)
		{
			// a ulong is stored as a decimal where the dialect has no 64-bit unsigned integer, so its / keeps the fraction;
			// both operands are non-negative, so FLOOR truncates
			if (!DividesUnsignedNatively && type.SystemType.ToUnderlying() == typeof(ulong))
			{
				var division = Factory.Div(Factory.GetDbDataType(typeof(decimal)), dividend, divisor);

				return Factory.Function(type, "Floor", ParametersNullabilityType.IfAnyParameterNullable, division);
			}

			return null;
		}

		/// <summary>
		/// Whether the dialect has unsigned integer types, so an unsigned C# value keeps its type and its operators on the
		/// server.
		/// </summary>
		protected virtual bool HasNativeUnsignedIntegers => false;

		/// <summary>
		/// Whether the dialect's <c>/</c> already truncates a <see cref="ulong"/> division (an integer storage, or a decimal
		/// division of scale 0); otherwise <see cref="IntegerDivide"/> truncates it with <c>FLOOR</c>.
		/// </summary>
		protected virtual bool DividesUnsignedNatively => HasNativeUnsignedIntegers;

		/// <summary>
		/// Whether <c>~</c> and a large literal of the given unsigned type (<see cref="uint"/> or <see cref="ulong"/>) need no
		/// help: the dialect computes them in that type, or cannot hold the rewritten form either.
		/// </summary>
		protected virtual bool IsNativeUnsigned(Type unsignedType) => HasNativeUnsignedIntegers;

		/// <summary>
		/// <c>~x</c> of an unsigned C# type for a dialect that computes it in a wider signed type, whose negative result
		/// overflows the unsigned value on read.
		/// </summary>
		/// <remarks>
		/// A <see cref="uint"/> keeps the low 32 bits of the wider <c>~</c>, so an operand that is itself negative there
		/// (<c>(uint)-1</c>) still gives the CLR's result. A <see cref="ulong"/> is stored as a decimal, which has no bits to
		/// mask, and becomes <c>Max - x</c>, except under another bitwise operator (<see cref="KeepNegatedBits"/>). Both are
		/// bracketed by their own template, because T-SQL groups <c>&amp; | ^</c> with <c>-</c>.
		/// </remarks>
		ISqlExpression? ConvertUnsignedNegation(SqlUnaryExpression element)
		{
			if (element.Operation != SqlUnaryOperation.BitwiseNegation || element.SystemType?.ToUnderlying() is not { } type)
				return null;

			if ((type != typeof(uint) && type != typeof(ulong)) || IsNativeUnsigned(type))
				return null;

			var typeDbType = MappingSchema.GetDbDataType(type);

			if (type == typeof(uint))
			{
				// typed as what the server computes, so it is not taken for an unsigned ~ again
				var wideType = Factory.GetDbDataType(IsNativeUnsigned(typeof(ulong)) ? typeof(ulong) : typeof(long));
				var operand  = CastNonIntegerStorage(element.Expr);

				// T-SQL types a literal past the signed range as numeric, and with it the sum it is in
				if (ReferenceEquals(operand, element.Expr) && ReadsStorage(operand, static _ => false, static e => e is SqlValue { Value: uint and > int.MaxValue }))
					operand = Factory.Cast(operand, typeDbType.WithSystemType(operand.SystemType!), true);

				var wide     = new SqlUnaryExpression(wideType, operand, element.Operation, element.Precedence);
				var masked   = new SqlBinaryExpression(typeDbType.WithSystemType(element.SystemType!), wide, "&", new SqlValue(typeDbType, uint.MaxValue), Precedence.Bitwise);

				return new SqlExpression(element.Type, "({0})", Precedence.Primary, ParametersNullabilityType.IfAnyParameterNullable, masked);
			}

			return new SqlExpression(element.Type, "({0} - {1})", Precedence.Primary, ParametersNullabilityType.IfAnyParameterNullable, new SqlValue(typeDbType, ulong.MaxValue), element.Expr);
		}

		/// <summary>
		/// Whether <c>&amp; | ^</c> compute a decimal as large as 2^64 - 1.
		/// </summary>
		protected virtual bool HasDecimalBitwiseOperators => false;

		/// <summary>
		/// A <see cref="ulong"/> <c>~x</c> directly under <c>&amp; | ^</c>, typed as the signed integer the server computes,
		/// so <see cref="ConvertUnsignedNegation"/> leaves it: its bits are right, and <c>Max - x</c> is a decimal, which the
		/// operator above rejects or clamps.
		/// </summary>
		SqlBinaryExpression KeepNegatedBits(SqlBinaryExpression element)
		{
			if (element.Operation is not ("&" or "|" or "^") || element.SystemType?.ToUnderlying() != typeof(ulong) || IsNativeUnsigned(typeof(ulong)) || HasDecimalBitwiseOperators)
				return element;

			var expr1 = KeepBits(element.Expr1);
			var expr2 = KeepBits(element.Expr2);

			if (ReferenceEquals(expr1, element.Expr1) && ReferenceEquals(expr2, element.Expr2))
				return element;

			return new SqlBinaryExpression(element.Type, expr1, element.Operation, expr2, element.Precedence);

			ISqlExpression KeepBits(ISqlExpression operand)
			{
				if (operand is SqlNullabilityExpression nullability)
				{
					var inner = KeepBits(nullability.SqlExpression);

					return ReferenceEquals(inner, nullability.SqlExpression) ? operand : new SqlNullabilityExpression(inner, nullability.CanBeNull);
				}

				if (operand is not SqlUnaryExpression { Operation: SqlUnaryOperation.BitwiseNegation } negation || negation.SystemType?.ToUnderlying() != typeof(ulong))
					return operand;

				return new SqlUnaryExpression(Factory.GetDbDataType(typeof(long)), KeepBits(negation.Expr), negation.Operation, negation.Precedence);
			}
		}

		/// <summary>
		/// The literal operands of an unsigned <c>&amp; | ^</c> typed as the operator: a literal can carry the type of the
		/// column the other operand converts (<c>(uint)p.ID &amp; 4294967289u</c> gets the column's <c>Int32</c>), and T-SQL types
		/// a literal past the signed range of its width as numeric, which a bitwise operator rejects.
		/// </summary>
		SqlBinaryExpression TypeUnsignedBitwiseLiterals(SqlBinaryExpression element)
		{
			if (element.Operation is not ("&" or "|" or "^")
				|| element.SystemType?.ToUnderlying() is not { } type
				|| (type != typeof(uint) && type != typeof(ulong)))
			{
				return element;
			}

			var typeDbType = MappingSchema.GetDbDataType(type);

			var expr1 = TypeUnsignedLiteral(element.Expr1, type, typeDbType);
			var expr2 = TypeUnsignedLiteral(element.Expr2, type, typeDbType);

			if (ReferenceEquals(expr1, element.Expr1) && ReferenceEquals(expr2, element.Expr2))
				return element;

			return new SqlBinaryExpression(element.Type, expr1, element.Operation, expr2, element.Precedence);
		}

		ISqlExpression TypeUnsignedLiteral(ISqlExpression operand, Type type, DbDataType typeDbType)
		{
			// only a C# operand converted to the operator's type; a provider's own operator over other operands is left
			if (operand is not SqlValue { Value: not null } value || value.ValueType.SystemType.ToUnderlying() != type)
				return operand;

			ISqlExpression result = value;

			if (value.ValueType.DataType != typeDbType.DataType)
				result = new SqlValue(typeDbType.WithSystemType(value.ValueType.SystemType), value.Value);

			var exceedsSigned = type == typeof(uint)
				? System.Convert.ToUInt64(value.Value, CultureInfo.InvariantCulture) > int.MaxValue
				: System.Convert.ToUInt64(value.Value, CultureInfo.InvariantCulture) > long.MaxValue;

			if (exceedsSigned && !IsNativeUnsigned(type))
				result = Factory.Cast(result, typeDbType.WithSystemType(value.ValueType.SystemType), true);

			return result;
		}

		/// <summary>
		/// An operand of an integer division that reads an integer member stored as a non-integer type (<c>DECIMAL</c>,
		/// <c>FLOAT</c>, ...), cast to its integer type: the server would otherwise divide the stored type and keep, round or
		/// floor the fraction.
		/// </summary>
		ISqlExpression CastNonIntegerStorage(ISqlExpression operand)
		{
			var operandType = operand.SystemType?.ToUnderlying();

			if (operandType == null || operandType == typeof(ulong) || !operandType.IsIntegerType)
				return operand;

			var integerType = MappingSchema.GetDbDataType(operandType).WithSystemType(operand.SystemType!);

			// a literal lent the storage type of the column beside it is retyped rather than cast
			if (operand is SqlValue { Value: { } literal } value && literal.GetType().IsIntegerType && IsNonIntegerStorage(value.ValueType))
				return new SqlValue(integerType, literal);

			if (!ReadsStorage(operand, IsNonIntegerStorage, IsNonIntegerAggregate))
				return operand;

			return Factory.Cast(operand, integerType, true);
		}

		/// <summary>
		/// Whether an integer member is stored as a type that can hold a fraction.
		/// </summary>
		internal static bool IsNonIntegerStorage(DbDataType type)
		{
			return type.SystemType.IsIntegerType
				&& type.DataType is DataType.Decimal or DataType.Money or DataType.SmallMoney or DataType.VarNumeric
					or DataType.DecFloat or DataType.Double or DataType.Single;
		}

		/// <summary>
		/// Whether the dialect returns a non-integer type from an aggregate that the C# side types as an integer, whatever
		/// its argument is stored as.
		/// </summary>
		protected virtual bool IsNonIntegerAggregate(ISqlExpression aggregate) => false;

		/// <summary>
		/// Whether an unsigned C# value can come from a member stored as a signed integer, so that a dialect with unsigned
		/// integers still computes it as a signed one.
		/// </summary>
		protected static bool ReadsSignedStorage(ISqlExpression expression)
		{
			return ReadsStorage(expression, static type => type.SystemType.ToUnderlying() is var systemType
				&& (systemType == typeof(uint) || systemType == typeof(ulong))
				&& type.DataType is DataType.SByte or DataType.Int16 or DataType.Int32 or DataType.Int64);
		}

		/// <summary>
		/// Whether the value can come from a member whose storage matches: through columns, CTE fields, every branch of a set
		/// operation, conditional results, operators and functions. Not looked through: a cast, which has its own type, and an
		/// aggregate other than SUM / MIN / MAX.
		/// </summary>
		protected internal static bool ReadsStorage(ISqlExpression expression, Func<DbDataType, bool> isStorage, Func<ISqlExpression, bool>? isComputed = null)
		{
			// a column seen before did not match, or the walk would have ended there: skipping it also ends a recursive CTE
			HashSet<IQueryElement>? visited = null;

			return Reads(expression);

			bool Reads(ISqlExpression? expr)
			{
				if (expr == null)
					return false;

				if (isComputed?.Invoke(expr) == true)
					return true;

				return expr switch
				{
					SqlField                   field       => isStorage(field.Type),
					SqlParameter               parameter   => isStorage(parameter.Type),
					SqlParameterCastExpression parameter   => isStorage(parameter.Parameter.Type),
					SqlCteTableField           cteField    => ReadsCteField(cteField),
					SqlColumn                  column      => ReadsColumn(column),
					SelectQuery                query       => query.Select.Columns is [var single] && Reads(single),
					SqlNullabilityExpression   nullability => Reads(nullability.SqlExpression),
					SqlBinaryExpression        binary      => Reads(binary.Expr1) || Reads(binary.Expr2),
					SqlUnaryExpression         unary       => Reads(unary.Expr),
					SqlConditionExpression     condition   => Reads(condition.TrueValue) || Reads(condition.FalseValue),
					SqlCaseExpression          caseExpr    => caseExpr.Cases.Any(c => Reads(c.ResultExpression)) || Reads(caseExpr.ElseExpression),
					SqlCoalesceExpression      coalesce    => coalesce.Expressions.Any(Reads),

					SqlFunction { IsAggregate: false } function => function.Parameters.Any(Reads),
					SqlFunction { Name: "Sum" or "Min" or "Max" } function => function.Parameters.Any(Reads),

					SqlExtendedFunction { IsAggregate: false } function => function.Arguments.Exists(a => Reads(a.Expression)),
					SqlExtendedFunction { FunctionName: "SUM" or "MIN" or "MAX" or "Sum" or "Min" or "Max" } function
						=> function.Arguments.Exists(a => Reads(a.Expression)),

					_ => false,
				};
			}

			bool ReadsCteField(SqlCteTableField field)
			{
				return field.CteField is { Column: { } column }
					? Reads(column)
					: isStorage(field.Type);
			}

			bool ReadsColumn(SqlColumn column)
			{
				visited ??= new HashSet<IQueryElement>(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default);

				if (!visited.Add(column))
					return false;

				if (Reads(column.Expression))
					return true;

				if (column.Parent is not { HasSetOperators: true } parent)
					return false;

				var index = parent.Select.Columns.IndexOf(column);

				return index >= 0 && parent.SetOperators.Exists(o => index < o.SelectQuery.Select.Columns.Count && Reads(o.SelectQuery.Select.Columns[index]));
			}
		}

		/// <summary>
		/// Integer division of an interval component by a constant, truncating toward zero.
		/// </summary>
		/// <remarks>
		/// Goes through <see cref="IntegerDivide"/>; overridden only where an interval needs more than that.
		/// </remarks>
		protected virtual ISqlExpression TruncateDivide(ISqlExpression value, long divisor)
		{
			var longType     = Factory.GetDbDataType(typeof(long));
			var divisorValue = Factory.Value(longType, divisor);

			return IntegerDivide(longType, value, divisorValue) ?? Factory.Div(longType, value, divisorValue);
		}

		static bool IsIntegerDivision(SqlBinaryExpression element)
		{
			return element.SystemType?.IsIntegerType == true
				&& element.Expr1.SystemType?.IsIntegerType == true
				&& element.Expr2.SystemType?.IsIntegerType == true;
		}

		/// <summary>
		/// Remainder of the same truncating division, which is what <c>%</c> means on integers in most databases
		/// and what the CLR operator means.
		/// </summary>
		/// <remarks>
		/// Kept separate from <see cref="TruncateDivide"/> because composing it out of one - as
		/// <c>value - trunc(value / divisor) * divisor</c> - repeats the value three times, and the components of
		/// an interval nest two of these, so the repetition multiplies. A provider whose remainder disagrees on
		/// negatives, or that spells it as a function, overrides this.
		/// </remarks>
		protected virtual ISqlExpression TruncateRemainder(ISqlExpression value, long divisor)
		{
			var longType = Factory.GetDbDataType(typeof(long));

			return Factory.Mod(longType, value, Factory.Value(longType, divisor));
		}

		protected internal override IQueryElement VisitSqlCastExpression(SqlCastExpression element)
		{
			var newElement = base.VisitSqlCastExpression(element);

			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			var converted = ConvertConversion(element);
			if (!ReferenceEquals(converted, element))
			{
				// Register the conversion so it is written into the transformation cache: otherwise only the
				// base operand-reconstruction is recorded and a second Visit of the same cast (e.g. an
				// InsertOrUpdate's projection column and its SET clause carry the same cast) is served the
				// un-converted reconstruction from the cache instead of this refined result.
				return Visit(Optimize(NotifyReplaced(converted, element)));
			}

			return element;
		}

		protected internal override IQueryElement VisitSqlCoalesceExpression(SqlCoalesceExpression element)
		{
			var saveDeferPredicateReduce = BeginDeferPredicateReduce();
			var newElement = base.VisitSqlCoalesceExpression(element);
			DeferPredicateReduce = saveDeferPredicateReduce;
			if (!ReferenceEquals(newElement, element))
				return VisitReplacement(newElement);

			var wrappedElement = WrapBooleanCoalesceItems(element, newElement);
			if (wrappedElement != null)
				return Visit(wrappedElement);

			if (CastItemsToText(element) is { } textElement)
				return Visit(Optimize(NotifyReplaced(textElement, element)));

			var converted = ConvertCoalesce(element);

			if (!ReferenceEquals(converted, element))
				return Visit(Optimize(NotifyReplaced(converted, element)));

			return element;
		}

		protected internal override IQueryElement VisitSqlConcatExpression(SqlConcatExpression element)
		{
			var newElement = base.VisitSqlConcatExpression(element);
			if (!ReferenceEquals(newElement, element))
				return Visit(newElement);

			var converted = ConvertConcat(element);

			if (!ReferenceEquals(converted, element))
				return Visit(Optimize(NotifyReplaced(converted, element)));

			return element;
		}

		/// <summary>
		/// Whether <c>COALESCE(number, '')</c> returns text. Otherwise the server converts the <c>''</c> to the number's
		/// type, which gives 0 or a conversion error.
		/// </summary>
		protected virtual bool CoalesceMixesNumberAndText => false;

		/// <summary>
		/// The non-text items of a <c>COALESCE(item, '')</c> cast to text, or <see langword="null"/> when there is nothing to
		/// cast. Decided here rather than where the <c>''</c> is added, because only a nullable item keeps its
		/// <c>COALESCE</c>.
		/// </summary>
		SqlCoalesceExpression? CastItemsToText(SqlCoalesceExpression element)
		{
			if (CoalesceMixesNumberAndText || !IsEmptyText(element.Expressions[^1]))
				return null;

			ISqlExpression[]? items = null;

			for (var i = 0; i < element.Expressions.Length - 1; i++)
			{
				if (!IsNonText(element.Expressions[i]))
					continue;

				items  ??= [.. element.Expressions];
				items[i] = Factory.Cast(element.Expressions[i], Factory.GetDbDataType(typeof(string)));
			}

			if (items == null)
				return null;

			items[^1] = Factory.Value(Factory.GetDbDataType(typeof(string)), string.Empty);

			return new SqlCoalesceExpression(items);
		}

		/// <summary>
		/// Whether the value is a <c>''</c> typed as text. One with another type stands beside an item that is read as that
		/// type, so the item is not cast.
		/// </summary>
		protected static bool IsEmptyText(ISqlExpression item)
		{
			return item is SqlValue { Value: "" } empty && empty.ValueType.SystemType == typeof(string);
		}

		/// <summary>
		/// Whether the server holds the value as something other than text.
		/// </summary>
		protected bool IsNonText(ISqlExpression item)
		{
			var type = item.SystemType?.ToUnderlying();

			// an enum or a bool can be stored as text
			return type != null && type != typeof(string) && type != typeof(char) && type != typeof(object) && type != typeof(byte[])
				&& !QueryHelper.GetDbDataType(item, MappingSchema).DataType.IsTextType();
		}

		protected virtual SqlCoalesceExpression? WrapBooleanCoalesceItems(SqlCoalesceExpression element, IQueryElement newElement, bool forceConvert = false)
		{
			var isWrapped = false;
			ISqlExpression[]? wrappedExpressions = null;

			for (var i = 0; i < element.Expressions.Length; i++)
			{
				var wrapped = FoldValuePredicate(element.Expressions[i], includeFields : false, forceConvert: forceConvert);

				if (!ReferenceEquals(wrapped, element.Expressions[i]))
				{
					isWrapped = true;

					if (GetVisitMode(newElement) == VisitMode.Modify)
					{
						element.Expressions[i] = wrapped;
					}
					else
					{
						if (wrappedExpressions == null)
						{
							wrappedExpressions = new ISqlExpression[element.Expressions.Length];
							Array.Copy(element.Expressions, wrappedExpressions, wrappedExpressions.Length);
						}

						wrappedExpressions[i] = wrapped;
					}
				}
			}

			if (isWrapped)
			{
				return GetVisitMode(newElement) == VisitMode.Modify
					? element
					: new SqlCoalesceExpression(wrappedExpressions!);
			}

			return null;
		}

		#endregion Visitor overrides

		public virtual ISqlExpression ConvertCoalesce(SqlCoalesceExpression element)
		{
			var reduced = RemoveNullValues(element);
			if (reduced is not SqlCoalesceExpression coalesce)
				return reduced;

			var type = QueryHelper.GetDbDataType(coalesce.Expressions[0], MappingSchema);
			return new SqlFunction(type, "Coalesce", parametersNullability: ParametersNullabilityType.IfAllParametersNullable, coalesce.Expressions);
		}

		/// <summary>
		/// Removes NULL-literal operands from a COALESCE operand list — a literal NULL can never be the
		/// value COALESCE returns, so it is redundant. Returns the sole surviving operand when only one
		/// remains, a reduced <see cref="SqlCoalesceExpression"/> over the survivors when several remain,
		/// or the last operand when every operand is a NULL literal. Returns <paramref name="element"/>
		/// unchanged when it has no NULL-literal operands.
		/// Shared so providers that fold COALESCE into a native construct (Informix <c>Nvl</c>, Access
		/// <c>IIF</c>) apply the same normalization the base <see cref="ConvertCoalesce"/> does before
		/// folding; otherwise a no-op guard such as <c>Coalesce(x, NULL)</c> folds to <c>Nvl(x, NULL)</c>
		/// / <c>IIF(x IS NULL, NULL, x)</c> (issue #5531).
		/// </summary>
		protected ISqlExpression RemoveNullValues(SqlCoalesceExpression element)
		{
			List<ISqlExpression>? kept = null;

			for (var i = 0; i < element.Expressions.Length; i++)
			{
				if (element.Expressions[i] is SqlValue { Value: null })
				{
					if (kept == null)
					{
						kept = new List<ISqlExpression>(element.Expressions.Length - 1);
						for (var j = 0; j < i; j++)
							kept.Add(element.Expressions[j]);
					}
				}
				else
				{
					kept?.Add(element.Expressions[i]);
				}
			}

			if (kept == null)
				return element;

			if (kept.Count == 0)
				return element.Expressions[^1];

			if (kept.Count == 1)
				return kept[0];

			return new SqlCoalesceExpression(kept.ToArray());
		}

		/// <summary>
		/// When <see langword="true"/> (default), <see cref="ConvertConcat"/> wraps every non-string
		/// operand in an explicit <c>CAST(... AS VARCHAR(N))</c> before adding it to the concat chain.
		/// Required for providers whose concat operator is <c>+</c> (SQL Server pre-2025, SqlCe,
		/// Access) — SQL-standard data-type precedence would otherwise try to coerce
		/// string operands to the non-string side's type. Most providers whose final concat operator
		/// is <c>||</c> (PostgreSQL / Oracle / SQLite / SAP HANA / DuckDB / Firebird / DB2 / Informix /
		/// SQL Server 2025+) or <c>CONCAT(...)</c> function (MySQL / ClickHouse) auto-coerce
		/// non-string operands and override this to <see langword="false"/> for cleaner SQL.
		/// Sybase ASE is the exception: it emits <c>||</c> but keeps this <see langword="true"/>,
		/// since ASE requires an explicit <c>convert()</c> for non-character operands under both
		/// <c>+</c> and <c>||</c>.
		/// </summary>
		protected virtual bool ConcatRequiresExplicitStringCast => true;

		public virtual ISqlExpression ConvertConcat(SqlConcatExpression element)
		{
			// Single-operand concat is identity — no transformation needed.
			if (element.Expressions.Length == 1)
				return element.Expressions[0];

			// Flatten same-semantic nested SqlConcatExpression operands. `string + string + string`
			// arrives as `Add(Add(a, b), c)` and `TranslateBinaryStringConcat` recurses via
			// `string.Concat(left, right)`, producing a nested SqlConcatExpression. The SqlBuilder
			// emits each operand verbatim, so a nested operand would render as nested CONCAT(...)
			// (Function style) or as redundantly-parenthesised `||` / `+` chains. Flatten before
			// the cast / coalesce pass so each operand reaches the wrap logic individually.
			// Different `PreserveNull` semantics don't compose this way (a strict-null inner
			// inside a null-as-empty outer can't be flattened without changing observable
			// nullability), so only matching-semantic children fold in.
			element = FlattenNestedConcat(element);

			if (element.Expressions.Length == 1)
				return element.Expressions[0];

			ISqlExpression[]? transformed = null;

			for (var i = 0; i < element.Expressions.Length; i++)
			{
				var original = element.Expressions[i];
				var item     = original;

				// Cast non-string operands to string when the provider's concat operator
				// requires an explicit string type (SQL Server pre-2025 / SqlCe / Access `+`).
				// `||` / `CONCAT(...)` providers override `ConcatRequiresExplicitStringCast` to
				// false and let SQL auto-coerce. The cast result has SystemType == string, so
				// re-entry from `Visit` is naturally idempotent here.
				var systemType = item.SystemType;
				if (systemType != typeof(string) && ConcatRequiresExplicitStringCast)
				{
					var len = systemType == null || systemType == typeof(object)
						? 100
						: GetMaxDisplaySize(MappingSchema.GetDataType(systemType).Type) ?? 100;
					item = PseudoFunctions.MakeCast(item, new DbDataType(typeof(string), DataType.VarChar, null, len));
				}

				// For null-as-empty semantic, wrap each *nullable* operand in Coalesce(item, '').
				// Non-nullable operands don't need the wrap, and skipping them also avoids an
				// infinite re-entry loop: `SqlExpressionOptimizerVisitor.VisitSqlCoalesceExpression`
				// collapses `Coalesce(non_null, '')` straight back to `non_null` (the '' fallback
				// is unreachable), so a wrapped non-nullable operand would re-appear as a "naked"
				// operand on the next `Visit(converted)` pass and get wrapped again.
				// The remaining idempotence check (`IsConcatCoalesceWrap`) handles nullable
				// operands whose Coalesce wrap survived the optimizer pass (the base
				// `VisitSqlCoalesceExpression` lowers it to `SqlFunction("Coalesce", _, '')`).
				if (!element.PreserveNull
					&& item.CanBeNullable(NullabilityContext)
					&& !IsConcatCoalesceWrap(item))
				{
					var itemType = QueryHelper.GetDbDataType(item, MappingSchema);
					item = new SqlCoalesceExpression(item, new SqlValue(itemType, string.Empty));
				}

				if (!ReferenceEquals(item, original))
				{
					if (transformed == null)
					{
						transformed = new ISqlExpression[element.Expressions.Length];
						Array.Copy(element.Expressions, transformed, i);
					}
				}

				if (transformed != null)
					transformed[i] = item;
			}

			if (transformed == null)
				return element;

			return new SqlConcatExpression(element.PreserveNull, transformed);
		}

		static SqlConcatExpression FlattenNestedConcat(SqlConcatExpression element)
		{
			var hasNested = false;
			for (var i = 0; i < element.Expressions.Length; i++)
			{
				if (element.Expressions[i] is SqlConcatExpression sub && sub.PreserveNull == element.PreserveNull)
				{
					hasNested = true;
					break;
				}
			}

			if (!hasNested)
				return element;

			var flat = new List<ISqlExpression>(element.Expressions.Length);
			foreach (var op in element.Expressions)
			{
				if (op is SqlConcatExpression sub && sub.PreserveNull == element.PreserveNull)
					flat.AddRange(sub.Expressions);
				else
					flat.Add(op);
			}

			return new SqlConcatExpression(element.PreserveNull, flat.ToArray());
		}

		static bool IsConcatCoalesceWrap(ISqlExpression expr)
		{
			// `SqlCoalesceExpression(item, '')` is the shape we add. Between visits the base
			// `VisitSqlCoalesceExpression` lowers it to `SqlFunction("Coalesce", item, '')`,
			// Access (which has no `COALESCE`) further rewrites that to
			// `SqlConditionExpression(IsNull(item), '', item)`, and the SqlExpressionOptimizer
			// fuses the condition with a nested SqlConditionExpression into a SqlCaseExpression
			// whose leading WHEN-clause result is the `''` fallback. Detect all four —
			// otherwise a re-entrant pass would wrap the already-Coalesce'd operand in another
			// Coalesce and recurse forever (exponential expression growth on Access).
			return expr switch
			{
				SqlCoalesceExpression          { Expressions: [_, SqlValue { Value: "" }] } => true,
				SqlFunction { Name: "Coalesce", Parameters:   [_, SqlValue { Value: "" }] } => true,
				SqlConditionExpression
				{
					Condition:  SqlPredicate.IsNull { IsNot: false },
					TrueValue:  SqlValue { Value: "" },
				} => true,
				SqlCaseExpression { Cases: [{ ResultExpression: SqlValue { Value: "" } }, ..] } => true,
				_                                                                           => false,
			};
		}

		public virtual ISqlExpression ConvertSqlExpression(SqlExpression element) => element;

		public virtual ISqlExpression ConvertSqlExtendedFunction(SqlExtendedFunction func) => func;

		public virtual ISqlExpression ConvertSqlFunction(SqlFunction func)
		{
			switch (func.Name)
			{
				case "MAX":
				case "MIN":
				{
					if (func.SystemType == typeof(bool) || func.SystemType == typeof(bool?))
					{
						if (func.Parameters[0] is not ISqlPredicate predicate)
						{
							predicate = new SqlPredicate.Expr(func.Parameters[0]);
						}

						return new SqlFunction(MappingSchema.GetDbDataType(typeof(int)), func.Name, new SqlConditionExpression(predicate, new SqlValue(1), new SqlValue(0)));
					}

					break;
				}

				case PseudoFunctions.CONVERT_FORMAT:
				{
					return new SqlFunction(func.Type, "Convert", func.Parameters[0], func.Parameters[2], func.Parameters[3]);
				}

				case PseudoFunctions.TO_LOWER: return func.WithName("Lower");
				case PseudoFunctions.TO_UPPER: return func.WithName("Upper");
				case PseudoFunctions.REPLACE: return func.WithName("Replace");
				case PseudoFunctions.LENGTH: return func.WithName("Length");
			}

			return func;
		}

		/// <summary>
		/// Writes the default a reader substitutes for a NULL: as its value here, and as the least value of the column's type where a
		/// provider's type cannot hold it.
		/// </summary>
		/// <param name="expression">The default to write.</param>
		/// <returns>The expression the default is written as.</returns>
		public virtual ISqlExpression ConvertDefaultValue(SqlDefaultValueExpression expression)
		{
			// TODO: #5999 - once the mapping schema holds a default per database type, take it from there and drop the provider overrides.
			return new SqlValue(expression.Type, expression.Value);
		}

		/// <summary>
		/// The default's value raised to <paramref name="least"/> when it is an earlier date, otherwise <see langword="null"/>.
		/// </summary>
		private protected static SqlValue? RaiseDefaultDate(SqlDefaultValueExpression expression, DateTime least)
		{
			// At offset zero a DateTimeOffset reads the same through DateTime and UtcDateTime, whichever one a provider writes.
			object? raised = expression.Value switch
			{
				DateTime       dateTime       when dateTime                < least => least,
				DateTimeOffset dateTimeOffset when dateTimeOffset.DateTime < least => new DateTimeOffset(least, TimeSpan.Zero),
#if SUPPORTS_DATEONLY
				DateOnly       dateOnly       when dateOnly < DateOnly.FromDateTime(least) => DateOnly.FromDateTime(least),
#endif
				_ => null,
			};

			return raised == null ? null : new SqlValue(expression.Type, raised);
		}

		public virtual ISqlPredicate ConvertLikePredicate(SqlPredicate.Like predicate)
		{
			return predicate;
		}

		ISqlPredicate EmulateNullability(SqlPredicate.InSubQuery inPredicate)
		{
			var sc = new SqlSearchCondition(true);

			var testExpr = inPredicate.Expr1;

			var intTestSubQuery = inPredicate.SubQuery.CloneQuery();
			intTestSubQuery = WrapIfNeeded(intTestSubQuery);
			var inSubqueryExpr = intTestSubQuery.Select.Columns[0].Expression;

			intTestSubQuery.Select.Columns.Clear();
			intTestSubQuery.Select.AddNewColumn(new SqlValue(1));
			intTestSubQuery.Where.SearchCondition.AddIsNull(inSubqueryExpr);

			// The non-null branch tests `testExpr IN (subQuery)`. A NULL row in the subquery makes that IN
			// return UNKNOWN for a value not otherwise present (SQL three-valued logic), dropping the row —
			// but LINQ's Contains treats a NULL element as simply non-matching (the null testExpr case is
			// handled by the branch above). When the subquery column is nullable, filter the NULLs out so the
			// membership test is a clean TRUE/FALSE. Matters for providers without correlated subqueries,
			// which can't fall back to NOT EXISTS.
			var valueSubQuery = inPredicate.SubQuery.CloneQuery();
			valueSubQuery = WrapIfNeeded(valueSubQuery);

			if (NullabilityContext.CanBeNull(inPredicate.SubQuery.Select.Columns[0].Expression))
				valueSubQuery.Where.SearchCondition.AddIsNotNull(valueSubQuery.Select.Columns[0].Expression);

			sc.AddAnd(sub => sub
					.AddIsNull(testExpr)
					.Add(new SqlPredicate.InSubQuery(new SqlValue(1), false, intTestSubQuery, doNotConvert: true))
				)
				.AddAnd(sub => sub
					.AddIsNotNull(testExpr)
					.Add(new SqlPredicate.InSubQuery(testExpr, false, valueSubQuery, doNotConvert: true))
				);

			var result = Optimize(sc.MakeNot(inPredicate.IsNot));

			return (ISqlPredicate)result;
		}

		static SelectQuery WrapIfNeeded(SelectQuery selectQuery)
		{
			if (selectQuery.Select.HasModifier || selectQuery.HasGroupBy || selectQuery.HasSetOperators || QueryHelper.IsAggregationQuery(selectQuery))
			{
				var newQuery = new SelectQuery();
				newQuery.From.Tables.Add(new SqlTableSource(selectQuery, null));

				foreach (var column in selectQuery.Select.Columns)
				{
					newQuery.Select.AddNew(column);
				}

				selectQuery = newQuery;
			}

			return selectQuery;
		}

		/// <summary>
		/// Brings a membership test between two declared durations to common terms, or returns <see langword="null"/>
		/// when there is nothing to reconcile.
		/// </summary>
		/// <remarks>
		/// A comparison is reconciled while it is translated, because both operands are still expressions there. A
		/// membership test is not: it becomes a predicate over one expression and a sub-query, and the two numbers
		/// are then compared as they stand - 1800 against 18000000000 is the same ninety minutes written twice.
		/// Neither value is known while the query is built, so no conversion of a constant can bridge them.
		/// <para>
		/// Both sides go to ticks rather than one side to the other's unit: converting the test down to a coarser
		/// unit would truncate it, and a duration that the column cannot represent would then match a stored value
		/// it does not equal.
		/// </para>
		/// <para>
		/// The sub-query is cloned before its column is rewritten unless this visitor owns it outright, the same
		/// query-level check <see cref="ConvertToExists"/> applies for the same reason - it may be shared, and a
		/// statement reached through the query cache must not be edited in place. Only the query is checked here:
		/// a transformed query always has its own columns.
		/// </para>
		/// </remarks>
		ISqlPredicate? ReconcileDurationUnits(SqlPredicate.InSubQuery predicate)
		{
			if (predicate.SubQuery.Select.Columns is not [var singleColumn])
				return null;

			var testDescriptor   = QueryHelper.GetColumnDescriptor(predicate.Expr1);
			var columnDescriptor = QueryHelper.GetColumnDescriptor(singleColumn.Expression);

			if (testDescriptor?.DurationUnit is not { } testUnit || columnDescriptor?.DurationUnit is not { } columnUnit || testUnit == columnUnit)
				return null;

			// The two meet in the finer of their units, not in ticks. Either way the coarser one is the one that
			// moves - a coarser unit converts into a finer exactly, while the other direction has a remainder to
			// drop - so the finer column keeps the amount it was stored as and stays a column an index can be
			// walked by, and only one side is multiplied rather than both.
			//
			// Ticks are the fallback and were the whole rule before: they are finer than every unit a column can be
			// declared in but one, so meeting there is nearly always safe and is simply further than the two need to
			// go. The exception is DurationUnit.Nanosecond, which is finer still - a tick is a hundred of them - so
			// the meeting below can land under a tick, and no lowering takes a sub-tick amount. What reaches the
			// builder then is a node it refuses, and the refusal it gives names an interval member although this is
			// a membership test. Recorded rather than worked around: bringing such a column to any coarser unit is
			// the division that DurationUnit.Nanosecond documents as unavailable, so there is no meeting to move to.
			var meeting = SqlIntervalUnits.IsFinerThan(SqlIntervalType.ToIntervalUnit(columnUnit), SqlIntervalType.ToIntervalUnit(testUnit))
				? columnUnit
				: testUnit;

			var subQuery = predicate.SubQuery;

			if (GetVisitMode(subQuery) == VisitMode.Transform)
				subQuery = subQuery.CloneQuery();

			var subQueryColumn = subQuery.Select.Columns[0];

			subQueryColumn.Expression = TotalIn(subQueryColumn.Expression, columnDescriptor, columnUnit, meeting);

			return new SqlPredicate.InSubQuery(
				TotalIn(predicate.Expr1, testDescriptor, testUnit, meeting),
				predicate.IsNot,
				subQuery,
				predicate.DoNotConvert);
		}

		/// <summary>
		/// A declared duration counted in <paramref name="meeting"/> rather than in the unit it is stored as. Where
		/// the two are the same the count is the stored amount, and the column is left as it is.
		/// </summary>
		ISqlExpression TotalIn(ISqlExpression expression, ColumnDescriptor descriptor, DurationUnit unit, DurationUnit meeting)
		{
			var interval = new SqlIntervalExpression(expression, descriptor.GetDbDataType(true), SqlIntervalType.ForDuration(unit));

			return new SqlIntervalPartExpression(interval, SqlIntervalType.ToIntervalUnit(meeting), SqlIntervalPartKind.Total, Factory.GetDbDataType(typeof(long)));
		}

		ISqlPredicate ConvertToExists(SqlPredicate.InSubQuery inPredicate)
		{
			ISqlExpression[] testExpressions;
			if (inPredicate.Expr1 is SqlRowExpression sqlRow)
			{
				testExpressions = sqlRow.Values;
			}
			else
			{
				testExpressions = [inPredicate.Expr1];
			}

			var subQuery = inPredicate.SubQuery;

			if (inPredicate.SubQuery.Where.SearchCondition.IsOr)
				throw new InvalidOperationException("Not expected root SearchCondition.");

			// This rewrite CLEARS subQuery.Select.Columns and injects correlation predicates into subQuery.Where below.
			// Cloning was gated on GetVisitMode(subQuery) == Transform, but Modify is not licence: it is also returned for a
			// subquery this pass created that still SHARES structure with the cached statement, and the writes below then
			// reach the cache. Always clone — the rewrite is destructive.
			subQuery = subQuery.CloneQuery();
			subQuery.Where.EnsureConjunction();

			subQuery = WrapIfNeeded(subQuery);

			var predicates = new List<ISqlPredicate>(testExpressions.Length);

			var sc = new SqlSearchCondition(false);

			for (var i = 0; i < testExpressions.Length; i++)
			{
				var testValue = testExpressions[i];
				var expr      = subQuery.Select.Columns[i].Expression;

				predicates.Add(new SqlPredicate.ExprExpr(
					testValue,
					SqlPredicate.Operator.Equal,
					expr,
					DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeClr ? true : null));
			}

			subQuery.Select.Columns.Clear();
			subQuery.Where.SearchCondition.AddRange(predicates);

			sc.AddExists(subQuery, inPredicate.IsNot);

			var result = Optimize(sc);

			result = Visit(result);

			return (ISqlPredicate)result;
		}

		public virtual ISqlPredicate ConvertBetweenPredicate(SqlPredicate.Between between)
		{
			var newPredicate = new SqlSearchCondition()
				.AddGreaterOrEqual(between.Expr1, between.Expr2, CompareNulls.LikeSql)
				.AddLessOrEqual(between.Expr1, between.Expr3, CompareNulls.LikeSql)
				.MakeNot(between.IsNot);

			return newPredicate;
		}

		public virtual IQueryElement ConvertSqlBinaryExpression(SqlBinaryExpression element)
		{
			switch (element.Operation)
			{
				case "+":
				{
					if (element.Expr2 is SqlUnaryExpression { Operation: SqlUnaryOperation.Negation, Expr: var expr2 })
					{
						return new SqlBinaryExpression(
							element.Type,
							element.Expr1,
							"-",
							expr2,
							element.Precedence);
					}

					break;
				}

				case "-":
				{
					if (element.Expr2 is SqlUnaryExpression { Operation: SqlUnaryOperation.Negation, Expr: var expr2 })
					{
						return new SqlBinaryExpression(
							element.Type,
							element.Expr1,
							"+",
							expr2,
							element.Precedence);
					}

					break;
				}

				case "*":
				{
					if (element.Expr2 is SqlValue { Value: -1 })
					{
						return new SqlUnaryExpression(
							element.Type,
							element.Expr1,
							SqlUnaryOperation.Negation,
							Precedence.Unary);
					}

					if (element.Expr1 is SqlValue { Value: -1 })
					{
						return new SqlUnaryExpression(
							element.Type,
							element.Expr2,
							SqlUnaryOperation.Negation,
							Precedence.Unary);
					}

					break;
				}

				case "/":
				{
					if (element.Expr2 is SqlValue { Value: -1 })
					{
						return new SqlUnaryExpression(
							element.Type,
							element.Expr1,
							SqlUnaryOperation.Negation,
							Precedence.Unary);
					}

					if (IsIntegerDivision(element))
					{
						var dividend = CastNonIntegerStorage(element.Expr1);
						var divisor  = CastNonIntegerStorage(element.Expr2);

						if (IntegerDivide(element.Type, dividend, divisor) is { } divided)
							return divided;

						// the dialect's / truncates integers; the cast operands make it an integer division (a provider
						// that strips integer casts overrides IntegerDivide, so it never gets here with a cast to strip)
						if (!ReferenceEquals(dividend, element.Expr1) || !ReferenceEquals(divisor, element.Expr2))
							return new SqlBinaryExpression(element.Type, dividend, "/", divisor, element.Precedence);
					}

					break;
				}
			}

			return element;
		}

		public virtual ISqlExpression ConvertSqlUnaryExpression(SqlUnaryExpression element)
		{
			if (element is
				{
					Operation: SqlUnaryOperation.Negation,
					Expr: SqlUnaryExpression
					{
						Operation: SqlUnaryOperation.Negation,
						Expr: var expr,
					},
				})
			{
				return expr;
			}

			return element;
		}

		protected virtual ISqlExpression ConvertSqlCondition(SqlConditionExpression element)
		{
			var trueValue  = FoldValuePredicate(element.TrueValue, includeFields : false);
			var falseValue = FoldValuePredicate(element.FalseValue, includeFields : false);

			if (!ReferenceEquals(trueValue, element.TrueValue) || !ReferenceEquals(falseValue, element.FalseValue))
			{
				return new SqlConditionExpression(element.Condition, trueValue, falseValue);
			}

			return element;
		}

		protected virtual ISqlExpression ConvertSqlCaseExpression(SqlCaseExpression element)
		{
			if (element.ElseExpression != null)
			{
				var elseExpression = FoldValuePredicate(element.ElseExpression, includeFields : true);

				if (!ReferenceEquals(elseExpression, element.ElseExpression))
				{
					return new SqlCaseExpression(element.Type, element.Cases, elseExpression);
				}
			}

			return element;
		}

		protected virtual SqlCaseExpression.CaseItem ConvertCaseItem(SqlCaseExpression.CaseItem newElement)
		{
			var resultExpr = FoldValuePredicate(newElement.ResultExpression, includeFields : true);

			if (!ReferenceEquals(resultExpr, newElement.ResultExpression))
			{
				newElement = new SqlCaseExpression.CaseItem(newElement.Condition, resultExpr);
			}

			return newElement;
		}

		protected virtual ISqlExpression WrapBooleanExpression(ISqlExpression expr, bool includeFields, bool forceConvert = false, bool withNull = true)
		{
			if (expr.SystemType == typeof(bool)
				|| expr.SystemType == typeof(bool?))
			{
				var unwrapped = QueryHelper.UnwrapNullablity(expr);

				var wrap           = includeFields && unwrapped.ElementType is QueryElementType.Column or QueryElementType.SqlField or QueryElementType.SqlCteTableField;
				var unknownAsFalse = false;

				if (!wrap && unwrapped.IsPredicate())
				{
					if (unwrapped.TryEvaluateExpression(EvaluationContext, out var res))
					{
						if (res is bool booleanValue)
						{
							return new SqlValue(booleanValue);
						}
						else if (res is null)
						{
							return new SqlValue(typeof(bool?), null);
						}
					}

					// UNKNOWN would reach the slot as NULL, where the slot cannot hold one or the predicate is never NULL in C#
					// (a LikeClr comparison of nullable operands).
					unknownAsFalse = unwrapped.CanBeNullableOrUnknown(NullabilityContext, withoutUnknownErased: true)
						&& (!withNull || !unwrapped.CanBeNullableOrUnknown(NullabilityContext, withoutUnknownErased: false));

					wrap = !SqlProviderFlags.SupportsBooleanType || unknownAsFalse || forceConvert;
				}

				if (wrap)
				{
					var predicate = unwrapped switch
					{
						SqlParameterizedExpressionBase { IsPredicate: true } => new SqlPredicate.Expr(expr),
						ISqlPredicate isp                                    => isp,
						_                                                    => ConvertToBooleanSearchCondition(expr),
					};

					var trueValue  = new SqlValue(true);
					var falseValue = new SqlValue(false);

					if ((forceConvert || !SqlProviderFlags.SupportsBooleanType) && withNull && expr.CanBeNullableOrUnknown(NullabilityContext, false))
					{
						var toType = QueryHelper.GetDbDataType(expr, MappingSchema);

						// Each item reduces its own copy: reducing one in place would leave the other, and any other slot holding
						// the same instance (an UPDATE's SET value is also a column of its inner query), folding a reduced predicate.
						expr = new SqlCaseExpression(
							toType,
							new SqlCaseExpression.CaseItem[]
							{
								new(CopyForFold(predicate), trueValue),
								new(NegateForFold(CopyForFold(predicate)), falseValue),
							},
							new SqlValue(toType, null));
					}
					else if (!withNull || unknownAsFalse || !SqlProviderFlags.SupportsBooleanType || forceConvert)
					{
						expr = new SqlConditionExpression(CopyForFold(predicate), trueValue, falseValue);
					}

					expr = (ISqlExpression)Visit(expr);
				}
			}

			return expr;
		}

		/// <summary>
		/// The false item of the three-valued fold: the predicate is FALSE, so an UNKNOWN still reaches ELSE NULL. A plain
		/// <see cref="SqlPredicate.Not"/> would be inverted with C# semantics, which counts NULL as not true.
		/// </summary>
		static ISqlPredicate NegateForFold(ISqlPredicate predicate)
		{
			return predicate switch
			{
				SqlPredicate.IsTrue isTrue                                      => new SqlPredicate.IsTrue(isTrue.Expr1, isTrue.TrueValue, isTrue.FalseValue, isTrue.WithNull, !isTrue.IsNot),
				SqlSearchCondition { Predicates: [SqlPredicate.IsTrue single] } => NegateForFold(single),
				_                                                               => new SqlPredicate.Not(predicate),
			};
		}

		ISqlPredicate CopyForFold(ISqlPredicate predicate)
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

		protected virtual ISqlExpression WrapColumnExpression(ISqlExpression expr)
		{
			if (!SupportsNullInColumn)
			{
				var unwrappedExpr = QueryHelper.UnwrapNullablity(expr);

				if (unwrappedExpr is SqlValue sqlValue && sqlValue.Value == null)
				{
					return new SqlCastExpression(sqlValue, QueryHelper.GetDbDataType(sqlValue, MappingSchema), null, true);
				}
				else if (unwrappedExpr is SqlParameter { IsQueryParameter: false } sqlParameter)
				{
					var paramValue = sqlParameter.GetParameterValue(EvaluationContext.ParameterValues);

					if (paramValue.ProviderValue == null)
						return new SqlCastExpression(sqlParameter, QueryHelper.GetDbDataType(sqlParameter, MappingSchema), null, true);
				}
			}

			return expr;
		}

		#region DataTypes

		protected virtual int? GetMaxLength(DbDataType type) { return SqlDataType.GetMaxLength(type.DataType); }
		protected virtual int? GetMaxPrecision(DbDataType type) { return SqlDataType.GetMaxPrecision(type.DataType); }
		protected virtual int? GetMaxScale(DbDataType type) { return SqlDataType.GetMaxScale(type.DataType); }
		protected virtual int? GetMaxDisplaySize(DbDataType type) { return SqlDataType.GetMaxDisplaySize(type.DataType); }

		/// <summary>
		/// Implements <see cref="SqlCastExpression"/> conversion.
		/// </summary>
		protected virtual ISqlExpression ConvertConversion(SqlCastExpression cast)
		{
			var toDataType = cast.ToType;

			if (!cast.IsMandatory && cast.SystemType == typeof(string))
			{
				object? value = cast.Expression is SqlValue sqlValue
					? sqlValue.Value
					: cast.Expression is SqlParameter { IsQueryParameter: false } param
						? param.GetParameterValue(EvaluationContext.ParameterValues).ProviderValue
						: null;

				if (value is char charValue)
					return new SqlValue(cast.Type, charValue.ToString());
				if (value is string stringValue)
					return new SqlValue(cast.Type, stringValue);
			}

			var fromDbType = QueryHelper.GetDbDataType(cast.Expression, MappingSchema);

			if (toDataType.Length > 0)
			{
				var maxLength = toDataType.SystemType == typeof(string) ? GetMaxDisplaySize(fromDbType) : GetMaxLength(fromDbType);
				var newLength = maxLength is not null and >= 0 ? Math.Min(toDataType.Length ?? 0, maxLength.Value) : fromDbType.Length;

				var newDataType = toDataType.WithLength(newLength);
				if (!newDataType.EqualsDbOnly(toDataType))
				{
					return new SqlCastExpression(cast.Expression, newDataType, cast.FromType);
				}
			}
			else if (!cast.IsMandatory && fromDbType.SystemType == typeof(short) && toDataType.SystemType == typeof(int))
			{
				return cast.Expression;
			}

			return cast;
		}

		#endregion

		#region SqlRow

		protected ISqlPredicate ConvertRowExprExpr(SqlPredicate.ExprExpr predicate, EvaluationContext context)
		{
			var op = predicate.Operator;
			var feature = op is SqlPredicate.Operator.Equal or SqlPredicate.Operator.NotEqual
				? RowFeature.Equality
				: op is SqlPredicate.Operator.Overlaps
					? RowFeature.Overlaps
					: RowFeature.Comparisons;

			var expr2 = QueryHelper.UnwrapNullablity(predicate.Expr2);

			switch (expr2)
			{
				// ROW(a, b) IS [NOT] NULL
				case SqlValue { Value: null }:
				{
					if (op is not (SqlPredicate.Operator.Equal or SqlPredicate.Operator.NotEqual))
						throw new LinqToDBException("Null SqlRow is only allowed in equality comparisons");

					if (ConvertRowIsNullPredicate((SqlRowExpression)predicate.Expr2, op is SqlPredicate.Operator.NotEqual, out var rowIsNullFallback))
					{
						return rowIsNullFallback;
					}

					break;
				}

				// ROW(a, b) operator ROW(c, d)
				case SqlRowExpression rhs:
				{
					if (!SqlProviderFlags.RowConstructorSupport.HasFlag(feature))
						return RowComparisonFallback(op, (SqlRowExpression)predicate.Expr1, rhs, context);
					break;
				}

				// ROW(a, b) operator (SELECT c, d)
				case SelectQuery:
				{
					if (!SqlProviderFlags.RowConstructorSupport.HasFlag(feature) ||
						!SqlProviderFlags.RowConstructorSupport.HasFlag(RowFeature.CompareToSelect))
						throw new LinqToDBException("SqlRow comparisons to SELECT are not supported by this DB provider");
					break;
				}

				default:
					throw new LinqToDBException("Inappropriate SqlRow expression, only Sql.Row() and sub-selects are valid.");
			}

			// Default ExprExpr translation is ok
			// We always disable CompareNullsAsValues behavior when comparing SqlRow.
			return predicate.UnknownAsValue == null
				? predicate
				: new SqlPredicate.ExprExpr(predicate.Expr1, predicate.Operator, expr2, unknownAsValue: null);
		}

		bool ConvertRowIsNullPredicate(SqlRowExpression sqlRow, bool IsNot, [NotNullWhen(true)] out ISqlPredicate? rowIsNullFallback)
		{
			if (!SqlProviderFlags.RowConstructorSupport.HasFlag(RowFeature.IsNull))
			{
				rowIsNullFallback = RowIsNullFallback(sqlRow, IsNot);
				return true;
			}

			rowIsNullFallback = null;
			return false;
		}

		protected virtual ISqlPredicate ConvertRowInList(SqlPredicate.InList predicate)
		{
			if (!SqlProviderFlags.RowConstructorSupport.HasFlag(RowFeature.In))
			{
				var left    = predicate.Expr1;
				var op      = predicate.IsNot ? SqlPredicate.Operator.NotEqual : SqlPredicate.Operator.Equal;
				var isOr    = !predicate.IsNot;
				var rewrite = new SqlSearchCondition(isOr);
				foreach (var item in predicate.Values)
					rewrite.Predicates.Add(new SqlPredicate.ExprExpr(left, op, item, unknownAsValue: null));
				return rewrite;
			}

			// Default InList translation is ok
			// We always disable CompareNullsAsValues behavior when comparing SqlRow.
			return predicate.WithNull == null
				? predicate
				: new SqlPredicate.InList(predicate.Expr1, withNull: null, predicate.IsNot, predicate.Values);
		}

		protected ISqlPredicate RowIsNullFallback(SqlRowExpression row, bool isNot)
		{
			var rewrite = new SqlSearchCondition();
			// (a, b) is null     => a is null     and b is null
			// (a, b) is not null => a is not null and b is not null
			foreach (var value in row.Values)
				rewrite.Predicates.Add(new SqlPredicate.IsNull(value, isNot));
			return rewrite;
		}

		protected ISqlPredicate RowComparisonFallback(SqlPredicate.Operator op, SqlRowExpression row1, SqlRowExpression row2, EvaluationContext context)
		{
			if (op is SqlPredicate.Operator.Equal or SqlPredicate.Operator.NotEqual)
			{
				// (a1, a2) =  (b1, b2) => a1 =  b1 and a2 = b2
				// (a1, a2) <> (b1, b2) => a1 <> b1 or  a2 <> b2
				bool isOr = op == SqlPredicate.Operator.NotEqual;

				var rewrite = new SqlSearchCondition(isOr);

				var compares = row1.Values.Zip(row2.Values, (a, b) =>
				{
					// There is a trap here, neither `a` nor `b` should be a constant null value,
					// because ExprExpr reduces `a == null` to `a is null`,
					// which is not the same and not equivalent to the Row expression.
					// We use `a >= null` instead, which is equivalent (always evaluates to `unknown`) but is never reduced by ExprExpr.
					// Reducing to `false` is an inaccuracy that causes problems when composed in more complicated ways,
					// e.g. the NOT IN SqlRow tests fail.
					SqlPredicate.Operator nullSafeOp = (a.TryEvaluateExpression(context, out var val) && val == null) ||
													   (b.TryEvaluateExpression(context, out     val) && val == null)
						? SqlPredicate.Operator.GreaterOrEqual
						: op;
					return new SqlPredicate.ExprExpr(a, nullSafeOp, b, unknownAsValue: null);
				});

				foreach (var comp in compares)
					rewrite.Predicates.Add(comp);

				return rewrite;
			}

			if (op is SqlPredicate.Operator.Greater or SqlPredicate.Operator.GreaterOrEqual or SqlPredicate.Operator.Less or SqlPredicate.Operator.LessOrEqual)
			{
				var rewrite = new SqlSearchCondition(true);

				// (a1, a2, a3) >  (b1, b2, b3) => a1 > b1 or (a1 = b1 and a2 > b2) or (a1 = b1 and a2 = b2 and a3 >  b3)
				// (a1, a2, a3) >= (b1, b2, b3) => a1 > b1 or (a1 = b1 and a2 > b2) or (a1 = b1 and a2 = b2 and a3 >= b3)
				// (a1, a2, a3) <  (b1, b2, b3) => a1 < b1 or (a1 = b1 and a2 < b2) or (a1 = b1 and a2 = b2 and a3 <  b3)
				// (a1, a2, a3) <= (b1, b2, b3) => a1 < b1 or (a1 = b1 and a2 < b2) or (a1 = b1 and a2 = b2 and a3 <= b3)
				var strictOp = op is SqlPredicate.Operator.Greater or SqlPredicate.Operator.GreaterOrEqual ? SqlPredicate.Operator.Greater : SqlPredicate.Operator.Less;
				var values1 = row1.Values;
				var values2 = row2.Values;

				for (int i = 0; i < values1.Length; ++i)
				{
					var sub = new SqlSearchCondition();
					for (int j = 0; j < i; j++)
					{
						sub.Add(new SqlPredicate.ExprExpr(values1[j], SqlPredicate.Operator.Equal, values2[j], unknownAsValue: null));
					}

					sub.Add(new SqlPredicate.ExprExpr(values1[i], i == values1.Length - 1 ? op : strictOp, values2[i], unknownAsValue: null));

					rewrite.Add(sub);
				}

				return rewrite;
			}

			if (op is SqlPredicate.Operator.Overlaps)
			{
				//TODO:: retest

				/*if (row1.Values.Length == 2 && row2.Values.Length == 2)
				{
					var rewrite = new SqlSearchCondition(true);

					static void AddCase(SqlSearchCondition condition, (ISqlExpression start, ISqlExpression end) caseRow1, (ISqlExpression start, ISqlExpression end) caseRow2)
					{
						// (s1 <= e1) and (s2 <= e2) and ((s2 < e1 and e2 > s1) or (s1 < e2 and e1 > s2))

						condition.AddAnd(subCase =>
							subCase
								.AddLessOrEqual(caseRow1.start, caseRow1.end, false)
								.AddLessOrEqual(caseRow2.start, caseRow2.end, false)
								.AddOr(x =>
									x
										.AddAnd(sub =>
											sub
												.AddLess(caseRow2.start, caseRow1.end, false)
												.AddGreater(caseRow2.end, caseRow1.start, false)
										)
										.AddAnd(sub =>
											sub
												.AddLess(caseRow1.start, caseRow2.end, false)
												.AddGreater(caseRow1.end, caseRow2.start, false)
										)
								));
					}

					// add possible permutations

					AddCase(rewrite, (row1.Values[0], row1.Values[1]), (row2.Values[0], row2.Values[1]));
					AddCase(rewrite, (row1.Values[0], row1.Values[1]), (row2.Values[1], row2.Values[0]));
					AddCase(rewrite, (row1.Values[1], row1.Values[0]), (row2.Values[0], row2.Values[1]));
					AddCase(rewrite, (row1.Values[1], row1.Values[0]), (row2.Values[1], row2.Values[0]));

					return rewrite;
				}*/
			}

			throw new LinqToDBException($"Unsupported SqlRow operator: {op}");
		}

		#endregion

		#region Helper functions

		public ISqlExpression Add(ISqlExpression expr1, ISqlExpression expr2, Type type)
		{
			return new SqlBinaryExpression(type, expr1, "+", expr2, Precedence.Additive);
		}

		public ISqlExpression Add<T>(ISqlExpression expr1, ISqlExpression expr2)
		{
			return Add(expr1, expr2, typeof(T));
		}

		public ISqlExpression Add(ISqlExpression expr1, int value)
		{
			return Add<int>(expr1, new SqlValue(value));
		}

		public ISqlExpression Inc(ISqlExpression expr1)
		{
			return Add(expr1, 1);
		}

		public ISqlExpression Sub(ISqlExpression expr1, ISqlExpression expr2, Type type)
		{
			return new SqlBinaryExpression(type, expr1, "-", expr2, Precedence.Subtraction);
		}

		public ISqlExpression Sub<T>(ISqlExpression expr1, ISqlExpression expr2)
		{
			return Sub(expr1, expr2, typeof(T));
		}

		public ISqlExpression Sub(ISqlExpression expr1, int value)
		{
			return Sub<int>(expr1, new SqlValue(value));
		}

		public ISqlExpression Dec(ISqlExpression expr1)
		{
			return Sub(expr1, 1);
		}

		/// <summary>
		/// The 1-based <c>CharIndex</c> result of a search run over the tail of the string that begins at <paramref name="start"/>:
		/// a position in that tail is moved by <c>start - 1</c>, while 0 (no match) stays 0 and NULL stays NULL.
		/// </summary>
		/// <param name="type">The result type.</param>
		/// <param name="positionInTail">The 1-based position of the match in the tail, 0 when there is none.</param>
		/// <param name="start">The 1-based start of the tail in the whole string.</param>
		protected ISqlExpression PositionFromStart(DbDataType type, ISqlExpression positionInTail, ISqlExpression start)
		{
			return Factory.Condition(
				Factory.Equal(positionInTail, Factory.Value(type, 0), unknownValue: null),
				Factory.Value(type, 0),
				Add<int>(positionInTail, Sub(start, 1)));
		}

		/// <summary>
		/// <paramref name="search"/>, or NULL when one of <paramref name="arguments"/> that can be NULL is: for a native search
		/// whose NULL argument does not propagate (the server ignores it, answers 0, or rejects it).
		/// </summary>
		/// <param name="type">The result type.</param>
		/// <param name="search">The search expression.</param>
		/// <param name="arguments">The arguments of the search a NULL of which must be a NULL result.</param>
		protected ISqlExpression NullWhenArgumentIsNull(DbDataType type, ISqlExpression search, params ISqlExpression[] arguments)
		{
			var condition = Factory.SearchCondition(isOr: true);

			foreach (var argument in arguments)
				if (argument.CanBeNullable(NullabilityContext))
					condition.Add(Factory.IsNull(argument));

			return condition.Predicates.Count == 0
				? search
				: Factory.Condition(condition, Factory.Null(type), search);
		}

		public ISqlExpression Mul(ISqlExpression expr1, ISqlExpression expr2, Type type)
		{
			return new SqlBinaryExpression(type, expr1, "*", expr2, Precedence.Multiplicative);
		}

		public ISqlExpression Mul<T>(ISqlExpression expr1, ISqlExpression expr2)
		{
			return Mul(expr1, expr2, typeof(T));
		}

		public ISqlExpression Mul(ISqlExpression expr1, int value)
		{
			return Mul<int>(expr1, new SqlValue(value));
		}

		public ISqlExpression Div(ISqlExpression expr1, ISqlExpression expr2, Type type)
		{
			return new SqlBinaryExpression(type, expr1, "/", expr2, Precedence.Multiplicative);
		}

		public ISqlExpression Div<T>(ISqlExpression expr1, ISqlExpression expr2)
		{
			return Div(expr1, expr2, typeof(T));
		}

		public ISqlExpression Div(ISqlExpression expr1, int value)
		{
			return Div<int>(expr1, new SqlValue(value));
		}

		protected SqlSearchCondition ConvertToBooleanSearchCondition(ISqlExpression expression)
		{
			var sc = new SqlSearchCondition();

			ISqlPredicate predicate;
			var dbType = QueryHelper.GetDbDataType(expression, MappingSchema);
			if (dbType.SystemType.UnwrapNullableType() == typeof(bool) || dbType.DataType == DataType.Boolean)
			{
				predicate = new SqlPredicate.IsTrue(expression, new SqlValue(true), new SqlValue(false), DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeClr ? false : null, false);
			}
			else
			{
				predicate = new SqlPredicate.ExprExpr(expression, SqlPredicate.Operator.Equal, new SqlValue(0), DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeClr ? true : null)
					.MakeNot();
			}

			sc.Add(predicate);

			return sc;
		}

		protected ISqlExpression ConvertBooleanToCase(ISqlExpression expr, DbDataType toType)
		{
			var caseExpr = new SqlCaseExpression(
				toType,
				[
					new(new SqlPredicate.IsNull(expr, false), new SqlValue(toType, null)),
					new(new SqlPredicate.ExprExpr(expr, SqlPredicate.Operator.NotEqual, new SqlValue(0), null), new SqlValue(toType, true)),
				],
				new SqlValue(toType, false)
			);

			return caseExpr;
		}

		protected ISqlExpression ConvertCoalesceToBinaryFunc(SqlCoalesceExpression coalesce, string funcName, bool supportsParameters = true)
		{
			var count = coalesce.Expressions.Length;

			// An inlined parameter renders its bound value, so a non-null one decides the result and the operands after
			// it are dead. Inlining makes the statement parameter-dependent, so this is re-decided on every execution.
			if (!supportsParameters)
			{
				for (var i = 0; i < count - 1; i++)
				{
					var parameter = coalesce.Expressions[i] switch
					{
						SqlParameter p                                  => p,
						SqlParameterCastExpression { Parameter: var p } => p,
						_                                               => null,
					};

					if (parameter != null && parameter.GetParameterValue(EvaluationContext.ParameterValues).ProviderValue != null)
					{
						count = i + 1;
						break;
					}
				}
			}

			var last = coalesce.Expressions[count - 1];
			MarkParameters(last);

			if (count == 1)
				return last;

			for (int i = count - 2; i >= 0; i--)
			{
				var param = coalesce.Expressions[i];
				MarkParameters(param);

				last = new SqlFunction(QueryHelper.GetDbDataType(coalesce, MappingSchema), funcName, ParametersNullabilityType.IfAllParametersNullable, param, last);
			}

			return last;

			void MarkParameters(ISqlExpression expr)
			{
				if (supportsParameters)
					return;

				expr.VisitAll(e =>
				{
					if (e is SqlParameter param)
						param.IsQueryParameter = false;
				});
			}
		}

		protected static bool IsDateDataType(DbDataType dataType, string typeName)
		{
			return dataType.DataType == DataType.Date || string.Equals(dataType.DbType, typeName, StringComparison.Ordinal);
		}

		protected static bool IsSmallDateTimeType(DbDataType dataType, string typeName)
		{
			return dataType.DataType == DataType.SmallDateTime || string.Equals(dataType.DbType, typeName, StringComparison.Ordinal);
		}

		protected static bool IsDateTime2Type(DbDataType dataType, string typeName)
		{
			return dataType.DataType == DataType.DateTime2 || string.Equals(dataType.DbType, typeName, StringComparison.Ordinal);
		}

		protected static bool IsDateTimeType(DbDataType dataType, string typeName)
		{
			return dataType.DataType == DataType.DateTime2 || string.Equals(dataType.DbType, typeName, StringComparison.Ordinal);
		}

		protected static bool IsDateDataOffsetType(DbDataType dataType)
		{
			return dataType.DataType == DataType.DateTimeOffset;
		}

		protected static bool IsTimeDataType(DbDataType dataType)
		{
			return dataType.DataType == DataType.Time || string.Equals(dataType.DbType, "Time", StringComparison.Ordinal);
		}

		protected SqlCastExpression FloorBeforeConvert(SqlCastExpression cast)
		{
			return cast switch
			{
				{
					Expression: { SystemType.IsFloatType: true } and not SqlFunction { Name: "Floor" },
					SystemType.IsIntegerType: true,
				} => cast.WithExpression(new SqlFunction(QueryHelper.GetDbDataType(cast.Expression, MappingSchema), "Floor", cast.Expression)),

				_ => cast,
			};
		}

		protected ISqlExpression TryConvertToValue(ISqlExpression expr, EvaluationContext context)
		{
			if (expr.ElementType != QueryElementType.SqlValue)
			{
				if (expr.TryEvaluateExpression(context, out var value))
					expr = new SqlValue(QueryHelper.GetDbDataType(expr, MappingSchema), value);
			}

			return expr;
		}

		#endregion
	}
}
