using System;
using System.Collections.Generic;
using System.Data.SqlTypes;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;

using LinqToDB.Internal.Common;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlQuery.Visitors;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.SqlQuery
{
	public static partial class QueryHelper
	{
		/// <summary>
		/// Resolves the provider's natural <c>NULL</c> placement for the given sort direction, or <see langword="null"/>
		/// when it is <see cref="NullsDefaultOrdering.Unknown"/>.
		/// </summary>
		public static Sql.NullsPosition? GetNaturalNullsPosition(NullsDefaultOrdering ordering, bool descending)
			=> ordering switch
			{
				NullsDefaultOrdering.Smallest    => descending ? Sql.NullsPosition.Last  : Sql.NullsPosition.First,
				NullsDefaultOrdering.Largest     => descending ? Sql.NullsPosition.First : Sql.NullsPosition.Last,
				NullsDefaultOrdering.AlwaysFirst => Sql.NullsPosition.First,
				NullsDefaultOrdering.AlwaysLast  => Sql.NullsPosition.Last,
				_                                => null,
			};

		/// <summary>
		/// Returns <see langword="true"/> when an explicitly requested <paramref name="requested"/> NULLS position is
		/// redundant because it already equals the provider's natural null placement (<paramref name="ordering"/>) for the
		/// given <paramref name="descending"/> direction. In that case the emulation sort key or native <c>NULLS</c> token
		/// can be elided. Returns <see langword="false"/> when the placement is <see cref="NullsDefaultOrdering.Unknown"/>
		/// or the request is <see cref="Sql.NullsPosition.None"/>.
		/// </summary>
		public static bool MatchesNaturalNullsPosition(NullsDefaultOrdering ordering, Sql.NullsPosition requested, bool descending)
			=> requested != Sql.NullsPosition.None
			&& GetNaturalNullsPosition(ordering, descending) == requested;

		internal static ObjectPool<SelectQueryOptimizerVisitor> SelectOptimizer =
			new(() => new SelectQueryOptimizerVisitor(), v => v.Cleanup(), 100);

		internal static ObjectPool<AggregationCheckVisitor> AggregationCheckVisitors =
			new(() => new AggregationCheckVisitor(), v => v.Cleanup(), 100);

		sealed class IsDependsOnSourcesContext(IReadOnlyCollection<ISqlTableSource> onSources, IReadOnlyCollection<IQueryElement>? elementsToIgnore, IReadOnlyCollection<ISqlTableSource>? sourcesToIgnore)
		{
			public readonly IReadOnlyCollection<ISqlTableSource>  OnSources        = onSources;
			public readonly IReadOnlyCollection<IQueryElement>?   ElementsToIgnore = elementsToIgnore;
			public readonly IReadOnlyCollection<ISqlTableSource>? SourcesToIgnore  = sourcesToIgnore;

			public bool DependencyFound;
		}

		public static bool IsDependsOnSource(IQueryElement testedRoot, ISqlTableSource onSource, IReadOnlyCollection<IQueryElement>? elementsToIgnore = null)
		{
			var sources = onSource is SqlTableSource source
				? EnumerateAccessibleSources(source).ToArray()
				: [onSource];

			return IsDependsOnSources(testedRoot, sources, elementsToIgnore);
		}

		public static bool IsDependsOnSources(IQueryElement testedRoot, IReadOnlyCollection<ISqlTableSource> onSources, IReadOnlyCollection<IQueryElement>? elementsToIgnore = null, IReadOnlyCollection<ISqlTableSource>? sourcesToIgnore = null)
		{
			if (onSources.Count == 0)
				return false;

			var ctx = new IsDependsOnSourcesContext(onSources, elementsToIgnore, sourcesToIgnore);

			testedRoot.VisitParentFirst(ctx, static (context, e) =>
			{
				if (context.DependencyFound)
					return false;

				if (context.ElementsToIgnore != null && context.ElementsToIgnore.Contains(e, QueryElement.ReferenceComparer))
					return false;

				if (e is ISqlTableSource source && (context.OnSources.Contains(source, QueryElement.ReferenceComparer) && context.SourcesToIgnore?.Contains(source, QueryElement.ReferenceComparer) != true))
				{
					context.DependencyFound = true;
					return false;
				}

				switch (e.ElementType)
				{
					case QueryElementType.Column:
					{
						var c = (SqlColumn) e;
						if (context.OnSources.Contains(c.Parent!, QueryElement.ReferenceComparer))
							context.DependencyFound = true;
						break;
					}
					case QueryElementType.SqlField:
					{
						var f = (SqlField) e;
						if (context.OnSources.Contains(f.Table!, QueryElement.ReferenceComparer))
							context.DependencyFound = true;
						break;
					}
					case QueryElementType.SqlCteTableField:
					{
						var f = (SqlCteTableField) e;
						if (f.Table != null && context.OnSources.Contains(f.Table, QueryElement.ReferenceComparer))
							context.DependencyFound = true;
						break;
					}
				}

				return !context.DependencyFound;
			});

			return ctx.DependencyFound;
		}

		public static bool IsDependsOnOuterSources(
			IQueryElement                         testedRoot,
			IReadOnlyCollection<IQueryElement>?   elementsToIgnore = null,
			IReadOnlyCollection<ISqlTableSource>? currentSources   = null)
		{
			var dependedOnSources = new List<ISqlTableSource>();
			var foundSources = new List<ISqlTableSource>();

			testedRoot.VisitParentFirst((elementsToIgnore, currentSources, dependedOnSources, foundSources), static (context, e) =>
			{
				if (context.elementsToIgnore?.Contains(e) == true)
					return false;

				switch (e)
				{
					case SqlTableSource ts:
						context.foundSources.Add(ts.Source);
						break;

					case SelectQuery sc:
						context.foundSources.Add(sc);
						break;

					case SqlField field when field.Table != null:
						context.dependedOnSources.Add(field.Table);
						break;

					case SqlCteTableField { Table: not null } cteTableField:
						context.dependedOnSources.Add(cteTableField.Table);
						break;

					case SqlColumn column when column.Parent != null:
						context.dependedOnSources.Add(column.Parent);
						break;
				}

				return true;
			});

			var excepted = dependedOnSources.Except(foundSources);
			if (currentSources != null)
				excepted = excepted.Except(currentSources);

			var result = excepted.Any();
			return result;
		}

		public static bool IsJoinsDependsOnOuterSources(SelectQuery selectQuery)
		{
			var accessibleTableSources = EnumerateAccessibleTableSources(selectQuery).ToList();
			var knownSources       = new HashSet<ISqlTableSource>(accessibleTableSources.Select(x => x.Source));

			foreach (var source in accessibleTableSources)
			{
				foreach (var joined in source.Joins)
				{
					if (IsDependsOnOuterSources(joined.Condition, currentSources: knownSources))
					{
						return true;
					}
				}
			}

			return false;
		}

		public static bool HasTableInQuery(SelectQuery query, ISqlNamedTable table)
		{
			return EnumerateAccessibleTables(query).Any(t => t == table);
		}

		public static bool IsSingleTableInQuery(SelectQuery query, ISqlNamedTable table)
		{
			return query.From.Tables switch
			{
				[{ Joins.Count: 0, Source: var s }] when s == table => true,
				_ => false,
			};
			}

		sealed class IsDependsOnElementContext
		{
			public IsDependsOnElementContext(IQueryElement onElement, HashSet<IQueryElement>? elementsToIgnore)
			{
				OnElement = onElement;
				ElementsToIgnore = elementsToIgnore;
			}

			public readonly IQueryElement           OnElement;
			public readonly HashSet<IQueryElement>? ElementsToIgnore;

			public          bool                    DependencyFound;
		}

		public static bool IsDependsOn(IQueryElement testedRoot, IQueryElement onElement, HashSet<IQueryElement>? elementsToIgnore = null)
		{
			var ctx = new IsDependsOnElementContext(onElement, elementsToIgnore);

			testedRoot.VisitParentFirst(ctx, static (context, e) =>
			{
				if (context.ElementsToIgnore != null && context.ElementsToIgnore.Contains(e))
					return false;

				if (e == context.OnElement)
					context.DependencyFound = true;

				return !context.DependencyFound;
			});

			return ctx.DependencyFound;
		}

		/// <summary>
		/// Returns <see cref="IValueConverter"/> for <paramref name="expr"/>.
		/// </summary>
		/// <param name="expr">Tested SQL Expression.</param>
		/// <returns>Associated converter or <see langword="null"/>.</returns>
		public static IValueConverter? GetValueConverter(ISqlExpression? expr)
		{
			return GetColumnDescriptor(expr)?.ValueConverter;
		}

		/// <summary>
		/// Returns <see cref="ColumnDescriptor"/> for <paramref name="expr"/> - the column an expression's value is
		/// read from, when there is one, which is the descriptor that says how to turn what the database returns
		/// back into the member's value.
		/// </summary>
		/// <param name="expr">Tested SQL Expression.</param>
		/// <returns>Associated column descriptor or <see langword="null"/>.</returns>
		public static ColumnDescriptor? GetColumnDescriptor(ISqlExpression? expr)
		{
			return GetColumnDescriptor(expr, new HashSet<IQueryElement>(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default), forTyping: false);
		}

		/// <summary>
		/// The column whose declared type may be given to a value written down beside this expression, when there
		/// is one.
		/// </summary>
		/// <remarks>
		/// Stricter than <see cref="GetColumnDescriptor(ISqlExpression)"/>: a result that is merely of its
		/// argument's kind rather than one of its argument's values - a <c>SUM</c> - is read through the argument's
		/// column but cannot lend that column's width to anything, because the sum outgrows it.
		/// </remarks>
		public static ColumnDescriptor? GetColumnDescriptorForTyping(ISqlExpression? expr)
		{
			return GetColumnDescriptor(expr, new HashSet<IQueryElement>(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default), forTyping: true);
		}

		/// <summary>
		/// The column a value compared with <paramref name="expr"/> is typed by: the one <paramref name="expr"/> is
		/// read through when it carries a value converter or a duration unit, because the value must take the same
		/// form to be comparable, otherwise the typing lookup's when it carries neither.
		/// </summary>
		/// <remarks>
		/// Both lookups can name a different column for one expression: for a concatenation the typing lookup
		/// skips a non-Unicode column that the read path returns. A converter or unit of the typing lookup's column
		/// would then convert a value the read leaves as it is, so no column is offered.
		/// </remarks>
		internal static ColumnDescriptor? GetColumnDescriptorForComparedValue(ISqlExpression? expr)
		{
			if (GetColumnDescriptor(expr) is { } read && (read.ValueConverter != null || read.DurationUnit != null))
				return read;

			return GetColumnDescriptorForTyping(expr) is { ValueConverter: null, DurationUnit: null } typing ? typing : null;
		}

		/// <summary>
		/// How finely a date/time type resolves an instant; <c>-1</c> for a type that is not one.
		/// </summary>
		/// <remarks>
		/// A <c>DateTime64</c> without a precision may hold whole seconds (YDB's <c>Datetime64</c>) or fractions (ClickHouse's
		/// default), so it takes <paramref name="unknownDateTime64Rank"/>: <see cref="IsCoarserDateTime"/> picks whichever
		/// answers "coarser", which only lets a value beside it keep its own type.
		/// </remarks>
		static int DateTimeRank(DbDataType type, int unknownDateTime64Rank)
		{
			return type.DataType switch
			{
				DataType.Date or DataType.Date32                                      => 0,
				DataType.SmallDateTime                                                => 1,
				DataType.DateTime                                                     => 2,
				DataType.DateTime64                                                   => type.Precision switch { null => unknownDateTime64Rank, > 0 => 3, _ => 2 },
				DataType.DateTime2 or DataType.Timestamp64 or DataType.DateTimeOffset => 3,
				_                                                                     => -1,
			};
		}

		internal static bool IsCoarserDateTime(DbDataType type, DbDataType than)
		{
			var rank = DateTimeRank(type, 2);
			return rank >= 0 && rank < DateTimeRank(than, 3);
		}

		internal static bool IsDecimal(DataType dataType)
		{
			return dataType is DataType.Decimal or DataType.Decimal32 or DataType.Decimal64 or DataType.Decimal128 or DataType.Decimal256;
		}

		internal static bool IsUnicode(DataType dataType)
		{
			return dataType is DataType.NChar or DataType.NVarChar or DataType.NText;
		}

		/// <summary>
		/// The type a decimal value takes beside a computed decimal operand: the operand's own type when it holds the
		/// value, otherwise one with the integer digits and the scale of both.
		/// </summary>
		/// <remarks>
		/// A computed value has no stored scale to narrow the value to, and the provider's default decimal type can be
		/// narrower than the operand in either direction. Precision is capped at DB2's 31, the smallest maximum among the
		/// providers that render it; past the cap the value keeps its own facets, at most 29 digits. ClickHouse decimals
		/// move up a family instead, because a comparison is computed in the wider operand's family and overflows it.
		/// </remarks>
		internal static DbDataType GetDecimalTypeForValue(DbDataType operandType, decimal value)
		{
			if (operandType.Precision is not { } precision || operandType.Scale is not { } scale)
				return operandType;

			// Dividing by 1.000… drops trailing zeros, which would otherwise count as scale.
			var (valuePrecision, valueScale) = DecimalHelper.GetFacets(value / 1.0000000000000000000000000000m);

			var integerDigits = Math.Max(precision - scale, valuePrecision - valueScale);
			var newScale      = Math.Max(scale, valueScale);

			if (integerDigits == precision - scale && newScale == scale)
				return operandType;

			var newPrecision = integerDigits + newScale;

			if (newPrecision > (operandType.DataType == DataType.Decimal ? 31 : 76))
			{
				newPrecision = valuePrecision;
				newScale     = valueScale;
			}

			var dataType = operandType.DataType switch
			{
				DataType.Decimal32  when newPrecision > 9  => newPrecision > 38 ? DataType.Decimal256 : newPrecision > 18 ? DataType.Decimal128 : DataType.Decimal64,
				DataType.Decimal64  when newPrecision > 18 => newPrecision > 38 ? DataType.Decimal256 : DataType.Decimal128,
				DataType.Decimal128 when newPrecision > 38 => DataType.Decimal256,
				var other                                  => other,
			};

			return new DbDataType(operandType.SystemType, dataType, null, operandType.Length, newPrecision, newScale);
		}

		/// <summary>
		/// Whether <paramref name="expr"/> is a stored column's value as it is, rather than one computed from it.
		/// </summary>
		/// <remarks>
		/// Narrower than <see cref="GetColumnDescriptorForTyping"/>, which also finds a column through
		/// COALESCE, MIN/MAX and the value window functions. A cast is transparent to the structural walk because
		/// <see cref="GetColumnDescriptorForTyping"/> already refuses one that changed the database type.
		/// </remarks>
		internal static bool IsStoredColumn(ISqlExpression expr)
		{
			return GetColumnDescriptorForTyping(expr) != null && IsStoredValue(expr);
		}

		internal static bool IsStoredValue(ISqlExpression expr)
		{
			return IsStoredValue(expr, null);
		}

		static bool IsStoredValue(ISqlExpression expr, HashSet<IQueryElement>? visitedCteFields)
		{
			switch (expr)
			{
				case SqlField:
					return true;

				// A CTE column is stored only if what it projects is.
				case SqlCteTableField cteTableField:
				{
					if (cteTableField.CteField is not { Column: { } cteColumn } cteField)
						return true;

					visitedCteFields ??= new HashSet<IQueryElement>(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default);

					// Path-scoped: two branches of a set operation reading the same CTE column are not a recursion. A
					// recursive reference adds no value its other branches do not, so they decide.
					if (!visitedCteFields.Add(cteField))
						return true;

					var stored = IsStoredValue(cteColumn, visitedCteFields);
					visitedCteFields.Remove(cteField);
					return stored;
				}

				case SqlColumn column:
				{
					if (!IsStoredValue(column.Expression, visitedCteFields))
						return false;

					if (column.Parent?.HasSetOperators == true)
					{
						var idx = column.Parent.Select.Columns.IndexOf(column);

						foreach (var setOperator in column.Parent.SetOperators)
						{
							if (idx < 0 || !IsStoredValue(setOperator.SelectQuery.Select.Columns[idx].Expression, visitedCteFields))
								return false;
						}
					}

					return true;
				}

				case SqlNullabilityExpression nullability:
					return IsStoredValue(nullability.SqlExpression, visitedCteFields);

				case SqlExpression { Expr: "{0}", Parameters: [var parameter] }:
					return IsStoredValue(parameter, visitedCteFields);

				case SqlCastExpression cast:
					return IsStoredValue(cast.Expression, visitedCteFields);

				case SelectQuery { Select.Columns: [var singleColumn] }:
					return IsStoredValue(singleColumn, visitedCteFields);

				default:
					return false;
			}
		}

		/// <summary>
		/// Returns <see cref="ColumnDescriptor"/> for <paramref name="expr"/>.
		/// </summary>
		/// <param name="expr">Tested SQL Expression.</param>
		/// <param name="alreadyVisitedElements">Set of already visited elements to avoid infinite recursion.</param>
		/// <param name="forTyping">
		/// What the descriptor is wanted for, which decides how much of an aggregate the walk sees through.
		/// <see langword="false"/> asks how the value is read back - the converter and the unit it is stored in -
		/// and passes through any aggregate answering in its argument's terms. <see langword="true"/> asks for the
		/// column whose declared type may be given to a value written down beside this expression, and stops at an
		/// aggregate that can outgrow its argument's width.
		/// <para>
		/// Threaded through the recursion rather than tested at the top, because the aggregate need not be the
		/// outermost node: a grouped <c>SUM</c> is lifted into a column of the enclosing query, and the walk reaches
		/// it through that column.
		/// </para>
		/// </param>
		/// <returns>Associated column descriptor or <see langword="null"/>.</returns>
		static ColumnDescriptor? GetColumnDescriptor(ISqlExpression? expr, HashSet<IQueryElement> alreadyVisitedElements, bool forTyping)
		{
			if (expr != null && !alreadyVisitedElements.Add(expr))
				return null;

			var result = GetColumnDescriptorCore(expr, alreadyVisitedElements, forTyping);

			// Remove after traversal so the guard only prevents cycles along the current path,
			// not legitimate re-visits from sibling branches (e.g. UNION ALL, CASE, COALESCE).
			if (expr != null)
				alreadyVisitedElements.Remove(expr);

			return result;
		}

		static ColumnDescriptor? GetColumnDescriptorCore(ISqlExpression? expr, HashSet<IQueryElement> alreadyVisitedElements, bool forTyping)
		{
			switch (expr)
			{
				case SqlColumn column:
				{
					var result = GetColumnDescriptor(column.Expression, alreadyVisitedElements, forTyping);

					if (result != null)
						return result;

					if (column.Parent?.HasSetOperators == true)
					{
						var idx = column.Parent.Select.Columns.IndexOf(column);
						if (idx >= 0)
						{
							foreach (var setOperator in column.Parent.SetOperators)
							{
								result = GetColumnDescriptor(setOperator.SelectQuery.Select.Columns[idx].Expression, alreadyVisitedElements, forTyping);
								if (result is not null)
									return result;
							}
						}
					}

					return null;
				}

				case SqlField field:
					return field.ColumnDescriptor;

				case SqlCteTableField cteTableField:
					return GetColumnDescriptor(cteTableField.CteField, alreadyVisitedElements, forTyping);

				case SqlCteField cteField:
					return GetColumnDescriptor(cteField.Column, alreadyVisitedElements, forTyping);

				case SqlExpression sqlExpr when sqlExpr.Parameters.Length == 1 && string.Equals(sqlExpr.Expr, "{0}", StringComparison.Ordinal):
					return GetColumnDescriptor(sqlExpr.Parameters[0], alreadyVisitedElements, forTyping);

				case SelectQuery { Select.Columns: [var singleColumn] }:
					return GetColumnDescriptor(singleColumn, alreadyVisitedElements, forTyping);

				case SqlBinaryExpression binary:
				{
					var found = GetColumnDescriptor(binary.Expr1, alreadyVisitedElements, forTyping) ?? GetColumnDescriptor(binary.Expr2, alreadyVisitedElements, forTyping);
					if (found?.GetDbDataType(true).SystemType != binary.SystemType)
						return null;
					return found;
				}

				case SqlNullabilityExpression nullability:
					return GetColumnDescriptor(nullability.SqlExpression, alreadyVisitedElements, forTyping);

				// Same rule as the binary branch above: the operand's descriptor still describes the result as
				// long as the operation left the type alone. Without this, negating a column with a value
				// converter loses the converter and the value is read as its raw provider representation.
				case SqlUnaryExpression unary:
				{
					var found = GetColumnDescriptor(unary.Expr, alreadyVisitedElements, forTyping);
					if (found?.GetDbDataType(true).SystemType != unary.SystemType)
						return null;
					return found;
				}

				// A cast is transparent on the same terms as the operator above, and it is here because the
				// invariant this walk exists for names one: whatever wraps an expression has to leave the
				// descriptor reachable from the result. The type guard is what makes that safe - a cast that
				// changed the type is describing something else and the operand's column no longer speaks for it,
				// while one that did not is a restatement the reader can see straight through.
				//
				// Ordinary queries reach this, which is worth saying because it was assumed they did not: over the
				// SQLite suite the arm resolves for Convert.ToDecimal and its money variants, for string
				// concatenation and for interpolation - measured by making it throw and counting who arrived.
				// None of them changes answer, because the columns underneath carry no conversion for the
				// descriptor to matter to; what changes is that a column that does carry one is no longer hidden
				// by a cast that kept its type. The failure that guards against is silent by construction: the
				// statement stays valid and the value is read through the wrong conversion.
				case SqlCastExpression cast:
				{
					var found = GetColumnDescriptor(cast.Expression, alreadyVisitedElements, forTyping);
					if (found == null)
						return null;

					var columnType = found.GetDbDataType(true);

					if (columnType.SystemType != cast.SystemType)
						return null;

					// The CLR type surviving is enough to read the value through this column, and not enough to write
					// one down beside it. A cast that keeps the type while changing the database type changes the
					// domain with it - CAST(x AS Date) over a datetime column, where a bound before 1753 fits the
					// column's type and not the cast's - and typing the value from the column then hands the provider
					// a value it cannot represent. Asked of the typing caller only, so the converter and unit the
					// read path comes here for are still found through a cast that narrowed nothing but the type.
					//
					// Compared across precision and scale and not the data type alone, because a cast between two of
					// the same type changes the domain just as much: Decimal(6,2) widened to Decimal(22,9), where a
					// bound needing a third decimal place fits the cast's type and not the column's, and typing it
					// from the column declares a scale too small for its own digits. An absent size counts as a
					// difference - a cast that names a decimal type without sizing it takes whatever the provider
					// makes of it, and the column's own sizing cannot speak for that domain either way.
					//
					// Length is deliberately not compared. It bounds how much of a value is kept rather than which
					// values exist, and a bound beside a cast that renamed a string type has always taken the
					// column's length.
					if (forTyping
						&& (   columnType.DataType  != cast.Type.DataType
							|| columnType.Precision != cast.Type.Precision
							|| columnType.Scale     != cast.Type.Scale))
					{
						return null;
					}

					return found;
				}

				// A single-argument function that keeps its operand's type is transparent for this purpose, the
				// same way a unary operator is. Providers rewrite operators into functions - ClickHouse turns
				// negation into negate(x) - and the remote path resolves the descriptor from the *lowered*
				// statement, so without this the converter is found on the client and lost on the server.
				case SqlFunction { Parameters: [var singleArgument] } function:
				{
					var found = GetColumnDescriptor(singleArgument, alreadyVisitedElements, forTyping);
					if (found?.GetDbDataType(true).SystemType != function.SystemType)
						return null;
					return found;
				}

				// Coalescing a value with nothing is that value, so a two-argument function whose second argument
				// is a null literal describes the same column its first argument does. The shape exists for one
				// reason: a provider that has to state a set-operation column is nullable writes it that way -
				// Informix wraps in NVL(x, NULL) to stop its driver typing the column from the first branch alone.
				// Without this the wrapper hides the column, and every value converter in a set operation is lost
				// there: the stored number is read raw, off by whatever the conversion was worth.
				//
				// Matched by shape rather than by name, deliberately: naming the coalescing functions would add to
				// the string matching that issue #5334 asks to be removed from this method. A null literal as a
				// second argument is not something an ordinary call is built with, and the type guard below is the
				// same one the neighbouring arms rely on.
				case SqlFunction { Parameters: [var coalesced, SqlValue { Value: null }] } function:
				{
					var found = GetColumnDescriptor(coalesced, alreadyVisitedElements, forTyping);
					if (found?.GetDbDataType(true).SystemType != function.SystemType)
						return null;
					return found;
				}

				// The same rule once more for the extended form, which is what an aggregate is built as. The node
				// states how its result relates to its argument, and the two callers want different amounts of it:
				// reading a value goes through the argument's converter whether the aggregate returned one of its
				// values or merely one of the same kind, while typing a value beside it needs the stricter of the
				// two - a SUM outgrows the width its argument is declared with, and a literal typed from that
				// argument would be narrowed to fit a column it never came from.
				//
				// COUNT and AVG stop here either way. The type guard below cannot do this on its own: it separates
				// them only while the result type and the column's member type differ, which over an int column
				// counted into an int they do not.
				case SqlExtendedFunction { Arguments: [var argument, ..] } extendedFunction
					when extendedFunction.ArgumentDomain == SqlArgumentDomain.Element
						|| (extendedFunction.ArgumentDomain == SqlArgumentDomain.SameKind && !forTyping):
				{
					var found = GetColumnDescriptor(argument.Expression, alreadyVisitedElements, forTyping);
					if (found?.GetDbDataType(true).SystemType != extendedFunction.SystemType)
						return null;
					return found;
				}

				// An interval keeps its operand's storage, so the operand's descriptor - and with it the value
				// converter the read path needs - still describes the result. This is why a computed interval
				// needs no converter attached to the expression itself.
				case SqlIntervalExpression interval:
					return GetColumnDescriptor(interval.Value, alreadyVisitedElements, forTyping);

				case SqlCoalesceExpression coalesce:
				{
					foreach (var expression in coalesce.Expressions)
					{
						var descriptor = GetColumnDescriptor(expression, alreadyVisitedElements, forTyping);
						if (descriptor != null)
							return descriptor;
					}

					return null;
				}

				case SqlConditionExpression condition:
					return GetColumnDescriptor(condition.TrueValue, alreadyVisitedElements, forTyping) ??
					       GetColumnDescriptor(condition.FalseValue, alreadyVisitedElements, forTyping);

				// A concatenation is Unicode whenever any operand is, which a non-Unicode column among them does not say: a
				// value typed beside it from that column would be sent as non-Unicode. Only a Unicode column types it.
				case SqlConcatExpression concat:
				{
					foreach (var expression in concat.Expressions)
					{
						var descriptor = GetColumnDescriptor(expression, alreadyVisitedElements, forTyping);
						if (descriptor == null)
							continue;

						if (forTyping && !IsUnicode(descriptor.GetDbDataType(true).DataType))
							continue;

						return descriptor;
					}

					return null;
				}

				case SqlCaseExpression caseExpression:
				{
					foreach (var caseItem in caseExpression.Cases)
					{
						var descriptor = GetColumnDescriptor(caseItem.ResultExpression, alreadyVisitedElements, forTyping);
						if (descriptor != null)
							return descriptor;
					}

					return GetColumnDescriptor(caseExpression.ElseExpression, alreadyVisitedElements, forTyping);
				}

				case SqlAnchor anchor:
					return GetColumnDescriptor(anchor.SqlExpression, alreadyVisitedElements, forTyping);

				// A scalar sub-query lifted into a CTE and referred to as a value still describes what its body
				// projects, exactly as the SelectQuery case above does for the shape before the lowering. A
				// provider with no inline scalar sub-query rewrites one into a bare reference to the CTE, and
				// the read expression is built from the lowered statement - so this is where the walk arrives
				// instead, and without it every value converter on that column is lost.
				//
				// Fields.Count tells the scalar use from a CTE table named in a FROM clause, whose columns answer
				// for themselves through SqlCteTableField - but only once they exist, and CteTableContext builds
				// its table field-less too and fills it later. So a second condition carries the weight: a
				// recursive expression is never a single value, and refusing it here keeps the walk away from a
				// body that names the expression it belongs to. The tempting discriminator - CanBeNull, which
				// SqlCteTable documents as meaning exactly the scalar use - is not safe: neither the Transform
				// nor the Clone visitor copies it, so a rebuilt table silently stops being recognised.
				case SqlCteTable { Fields.Count: 0, Cte: { IsRecursive: false, Body: { Select.Columns: [_] } cteBody } }:
					return GetColumnDescriptor(cteBody, alreadyVisitedElements, forTyping);
			}

			return null;
		}

		public static DbDataType? SuggestDbDataType(ISqlExpression expr)
		{
			return SuggestDbDataType(expr, null);
		}

		static DbDataType? SuggestDbDataType(ISqlExpression expr, HashSet<IQueryElement>? visited)
		{
			if (visited != null && !visited.Add(expr))
				return null;

			var result = SuggestDbDataTypeCore(expr, ref visited);

			visited?.Remove(expr);

			return result;
		}

		static DbDataType? SuggestDbDataTypeCore(ISqlExpression expr, ref HashSet<IQueryElement>? visited)
		{
			switch (expr)
			{
				case SqlColumn column:
				{
					visited ??= new(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default);

					var suggested = SuggestDbDataType(column.Expression, visited);
					if (suggested != null)
						return suggested;

					if (column.Parent?.HasSetOperators == true)
					{
						var idx = column.Parent.Select.Columns.IndexOf(column);
						if (idx >= 0)
						{
							foreach (var setOperator in column.Parent.SetOperators)
							{
								suggested = SuggestDbDataType(setOperator.SelectQuery.Select.Columns[idx].Expression, visited);
								if (suggested != null)
									return suggested;
							}
						}
					}

					break;
				}

				case SqlField field:
					return field.ColumnDescriptor?.GetDbDataType(completeDataType: true);

				case SqlCteTableField { CteField: { } cf }:
				{
					visited ??= new(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default);
					if (cf.Column != null)
						return SuggestDbDataType(cf.Column, visited);
					break;
				}

				case SqlCteField cteField:
				{
					if (cteField.Column != null)
					{
						visited ??= new(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default);
						return SuggestDbDataType(cteField.Column, visited);
					}

					break;
				}

				case SqlExpression { Expr: "{0}", Parameters: [var parameter] }:
					return SuggestDbDataType(parameter, visited);

				case SelectQuery { Select.Columns: [var singleColumn] }:
					return SuggestDbDataType(singleColumn, visited);

				case SqlValue sqlValue when sqlValue.ValueType.DbType != null || sqlValue.ValueType.DataType != DataType.Undefined:
					return sqlValue.ValueType;

				case SqlAnchor anchor:
					return SuggestDbDataType(anchor.SqlExpression, visited);
			}

			return null;
		}

		public static DbDataType GetCommonDbDataType(IEnumerable<ISqlExpression> expressions, MappingSchema mappingSchema)
		{
			DbDataType? commonType = null;
			foreach (var expr in expressions)
			{
				var type = GetDbDataType(expr, mappingSchema);
				if (commonType == null)
				{
					commonType = type;
				}
				else
				{
					commonType = commonType.Value
						.WithLength(commonType.Value.Length > type.Length ? commonType.Value.Length : type.Length);

					var commonIntLength = commonType.Value.Precision - commonType.Value.Scale;
					var newIntLength    = type.Precision - type.Scale;

					commonType = commonType.Value
						.WithScale(commonType.Value.Scale > type.Scale ? commonType.Value.Scale : type.Scale);
					commonType = commonType.Value
						.WithPrecision((commonIntLength > newIntLength ? commonIntLength : newIntLength) + commonType.Value.Scale);

					if (commonType.Value.DataType == DataType.Undefined)
					{
						commonType = commonType.Value.WithDataType(type.DataType);
					}
					else
					{
						var newType = (commonType.Value.DataType, type.DataType) switch
						{
							(_, DataType.NVarChar)            => DataType.NVarChar,
							(DataType.Char, DataType.VarChar) => DataType.VarChar,
							(DataType.Char, DataType.NChar)   => DataType.NChar,
							_                                 => commonType.Value.DataType,
						};

						commonType = commonType.Value.WithDataType(newType);
					}
				}
			}

			return commonType ?? SqlDataType.MakeUndefined(typeof(object)).Type;
		}

		public static DbDataType GetDbDataType(ISqlExpression expr, MappingSchema mappingSchema)
		{
			var result = GetDbDataType(expr);
			if (result.DataType == DataType.Undefined)
			{
				var fromSchema = mappingSchema.GetDbDataType(expr.SystemType ?? typeof(object));

				result = fromSchema
					.WithSystemType(result.SystemType)
					.WithDbType(result.DbType ?? fromSchema.DbType)
					.WithLength(result.Length ?? fromSchema.Length)
					.WithPrecision(result.Precision ?? fromSchema.Precision)
					.WithScale(result.Scale ?? fromSchema.Scale);
			}

			return result;
		}

		public static DbDataType GetDbDataTypeWithoutSchema(ISqlExpression expr)
		{
			var result = GetDbDataType(expr);
			return result;
		}

		static DbDataType GetDbDataType(ISqlExpression? expr)
		{
			return GetDbDataTypeImpl(expr, null);
		}

		static DbDataType GetDbDataTypeImpl(ISqlExpression? expr, HashSet<IQueryElement>? visited)
		{
			return expr switch
			{
				null => DbDataType.Undefined,
				SqlValue { ValueType: var vt } => vt,
				SqlDefaultValueExpression { Type: var t } => t,

				SqlParameter        { Type: var t } => t,
				SqlField            { Type: var t } => t,
				SqlDataType         { Type: var t } => t,
				SqlCastExpression   { Type: var t } => t,
				SqlBinaryExpression { Type: var t } => t,

				// The four interval nodes are deliberately absent. Listing them types a set-operation branch from the
				// node's own storage, which is what InitializeProjections then gives the opposite branch - and where
				// one branch holds a native interval and another a stored number, the two column types no longer
				// match and the server refuses the union outright. Falling through to the CLR-type arm keeps them
				// reconcilable, which is where the units are actually brought together.

				// Listed, unlike the interval nodes above, because the reason they are absent does not apply: this
				// node's Type is an ordinary temporal type rather than a per-provider storage representation, so
				// typing a set-operation branch from it cannot make two branches disagree. Its declared type is also
				// load-bearing - ToWallTime yields a zone-less value whose SQL type differs from its operand's, and
				// answering with the operand's type would let the cast that carries that difference be elided.
				SqlTimeZoneConversionExpression { Type: var t } => t,

				// carries no type of its own - the provider picks one when rendering
				SqlParameterCastExpression { Parameter: var p } => GetDbDataTypeImpl(p, visited),

				SqlParameterizedExpressionBase { Type: var t } => t,

				// MIN, MAX and the value window functions return a row's value unchanged, so the argument's column
				// describes the result completely - the same relation GetColumnDescriptor reads off this node. SUM is
				// excluded: it answers in the argument's terms but can outgrow the width the argument is declared with.
				SqlExtendedFunction { ArgumentDomain: SqlArgumentDomain.Element, Arguments: [var argument, ..] }
				                                    => GetDbDataTypeImpl(argument.Expression, visited),

				SqlCteField cteField                  => GetCteFieldType(cteField, ref visited),
				SqlCteTableField { CteField: { } cf } => GetCteFieldType(cf, ref visited),
				SqlCteTableField                      => DbDataType.Undefined,

				SqlColumn column                                        => GetColumnType(column, ref visited),
				SqlNullabilityExpression { SqlExpression: var e }       => GetDbDataTypeImpl(e, visited),

				SelectQuery { Select.Columns: [{ Expression: var e }] } => GetDbDataTypeImpl(e, visited),
				SelectQuery                                             => DbDataType.Undefined,

				SqlCaseExpression caseExpression           => GetCaseExpressionType(caseExpression, visited),
				SqlConditionExpression conditionExpression => GetConditionExpressionType(conditionExpression, visited),
				SqlCoalesceExpression coalesceExpression   => GetCoalesceExpressionType(coalesceExpression, visited),

				{ SystemType: null }  => DbDataType.Undefined,
				{ SystemType: var t } => new(t),
			};

			static DbDataType GetColumnType(SqlColumn column, ref HashSet<IQueryElement>? visited)
			{
				visited ??= new(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default);

				if (!visited.Add(column))
					return new DbDataType(column.SystemType ?? typeof(object));

				var result = GetDbDataTypeImpl(column.Expression, visited);
				visited.Remove(column);
				return result;
			}

			static DbDataType GetCteFieldType(SqlCteField cteField, ref HashSet<IQueryElement>? visited)
			{
				if (cteField.Column == null)
					return cteField.Type;

				visited ??= new(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default);

				if (!visited.Add(cteField))
					return cteField.Type;

				var result = GetDbDataTypeImpl(cteField.Column, visited);
				visited.Remove(cteField);
				return result.DataType != DataType.Undefined ? result : cteField.Type;
			}

			static DbDataType GetCaseExpressionType(SqlCaseExpression caseExpression, HashSet<IQueryElement>? visited)
			{
				foreach (var caseItem in caseExpression.Cases)
				{
					var caseType = GetDbDataTypeImpl(caseItem.ResultExpression, visited);
					if (caseType.DataType != DataType.Undefined)
						return caseType;
				}

				return GetDbDataTypeImpl(caseExpression.ElseExpression, visited);
			}

			static DbDataType GetConditionExpressionType(SqlConditionExpression sqlCondition, HashSet<IQueryElement>? visited)
			{
				var trueType = GetDbDataTypeImpl(sqlCondition.TrueValue, visited);
				if (trueType.DataType != DataType.Undefined)
					return trueType;

				return GetDbDataTypeImpl(sqlCondition.FalseValue, visited);
			}

			static DbDataType GetCoalesceExpressionType(SqlCoalesceExpression coalesce, HashSet<IQueryElement>? visited)
			{
				// TODO: v7 - type COALESCE by each database's own result-type rule (the new type mapping system), not by operand agreement
				DbDataType? result = null;

				return AgreeOnOperandType(coalesce, ref result, visited) && result != null
					? result.Value
					: new DbDataType(coalesce.SystemType ?? typeof(object));
			}

			// a ?? b ?? c is built as nested COALESCE nodes, and a subquery column can hold one, so a disagreement inside a
			// nested one must reach the outer one
			static bool AgreeOnOperandType(SqlCoalesceExpression coalesce, ref DbDataType? result, HashSet<IQueryElement>? visited)
			{
				foreach (var expression in coalesce.Expressions)
				{
					if (UnwrapToCoalesce(expression) is { } nested)
					{
						if (!AgreeOnOperandType(nested, ref result, visited))
							return false;

						continue;
					}

					var type = GetDbDataTypeImpl(expression, visited);
					if (type.DataType == DataType.Undefined)
						continue;

					if (result == null)
						result = type;
					else if (result.Value.DataType != type.DataType || !string.Equals(result.Value.DbType, type.DbType, StringComparison.Ordinal))
						return false;
				}

				return true;
			}

			static SqlCoalesceExpression? UnwrapToCoalesce(ISqlExpression expression)
			{
				while (true)
				{
					switch (expression)
					{
						case SqlCoalesceExpression coalesce                    : return coalesce;
						case SqlNullabilityExpression { SqlExpression: var e } : expression = e; break;
						case SqlColumn { Expression: var e }                   : expression = e; break;
						default                                                : return null;
					}
				}
			}
		}

		public static void CollectDependencies(IQueryElement root, IEnumerable<ISqlTableSource> sources, HashSet<ISqlExpression> found, IEnumerable<IQueryElement>? ignore = null, bool singleColumnLevel = false)
		{
			var hash       = new HashSet<ISqlTableSource>(sources);
			var hashIgnore = new HashSet<IQueryElement>(ignore ?? Enumerable.Empty<IQueryElement>());

			root.VisitParentFirst((hash, hashIgnore, found, singleColumnLevel), static (context, e) =>
			{
				if ((e is ISqlTableSource source && context.hash.Contains(source)) || context.hashIgnore.Contains(e))
					return false;

				switch (e.ElementType)
				{
					case QueryElementType.Column:
					{
						var c = (SqlColumn) e;
						if (c.Parent != null && context.hash.Contains(c.Parent))
							context.found.Add(c);
						if (context.singleColumnLevel)
							return false;
						break;
					}
					case QueryElementType.SqlField:
					{
						var f = (SqlField) e;
						if (f.Table != null && context.hash.Contains(f.Table))
							context.found.Add(f);
						break;
					}
					case QueryElementType.SqlCteTableField:
					{
						var f = (SqlCteTableField) e;
						if (f.Table != null && context.hash.Contains(f.Table))
							context.found.Add(f);
						break;
					}
				}

				return true;
			});
		}

		public static void CollectUsedSources(IQueryElement root, HashSet<ISqlTableSource> found, IEnumerable<IQueryElement>? ignore = null)
		{
			var hashIgnore = new HashSet<IQueryElement>(ignore ?? Enumerable.Empty<IQueryElement>());

			root.VisitParentFirst((hashIgnore, found), static (context, e) =>
			{
				if (e is SqlTableSource source)
				{
					if (context.hashIgnore.Contains(e))
						return false;
					context.found.Add(source.Source);
				}

				switch (e.ElementType)
				{
					case QueryElementType.Column:
					{
						var c = (SqlColumn) e;
						context.found.Add(c.Parent!);
						return false;
					}
					case QueryElementType.SqlField:
					{
						var f = (SqlField) e;
						context.found.Add(f.Table!);
						return false;
					}
					case QueryElementType.SqlCteTableField:
					{
						var f = (SqlCteTableField) e;
						context.found.Add(f.Table!);
						return false;
					}
				}

				return true;
			});
		}

		static bool IsTransitiveExpression(SqlExpression sqlExpression, bool checkNullability)
		{
			if (sqlExpression is { Parameters: [var p] }
				&& sqlExpression.Expr.AsSpan().Trim() is "{0}"
				&& (!checkNullability || sqlExpression.CanBeNullable(NullabilityContext.NonQuery) == p.CanBeNullable(NullabilityContext.NonQuery)))
			{
				if (p is SqlExpression argExpression)
					return IsTransitiveExpression(argExpression, checkNullability);
				return true;
			}

			return false;
		}

		public static ISqlExpression UnwrapExpression(ISqlExpression expr, bool checkNullability)
		{
			if (expr.ElementType == QueryElementType.SqlExpression)
			{
				var underlying = GetUnderlyingExpressionValue((SqlExpression)expr, checkNullability);
				if (!ReferenceEquals(expr, underlying))
					return UnwrapExpression(underlying, checkNullability);
			}
			else if (!checkNullability && expr.ElementType == QueryElementType.SqlNullabilityExpression)
				return UnwrapExpression(((SqlNullabilityExpression)expr).SqlExpression, checkNullability);

			return expr;
		}

		static ISqlExpression GetUnderlyingExpressionValue(SqlExpression sqlExpression, bool checkNullability)
		{
			if (!IsTransitiveExpression(sqlExpression, checkNullability))
				return sqlExpression;

			if (sqlExpression.Parameters[0] is SqlExpression subExpr)
				return GetUnderlyingExpressionValue(subExpr, checkNullability);

			return sqlExpression.Parameters[0];
		}

		public static bool IsConstantFast(ISqlExpression expr)
		{
			return expr switch
			{
				{ ElementType: QueryElementType.SqlValue or QueryElementType.SqlParameter } =>
					true,

				SqlBinaryExpression { ElementType: QueryElementType.SqlBinaryExpression } be =>
					IsConstantFast(be.Expr1) && IsConstantFast(be.Expr2),

				SqlNullabilityExpression { ElementType: QueryElementType.SqlNullabilityExpression, SqlExpression: { } expression } =>
					IsConstantFast(expression),

				// A cast is as constant as what it wraps. Narrowed to the operands EnsureParameterCast produces:
				// without this, a parameter that carries a cast stops looking constant, and callers such as the
				// builder's constant ORDER BY removal start emitting the item instead of dropping it.
				SqlCastExpression { ElementType: QueryElementType.SqlCast, Expression: SqlParameter or SqlValue } =>
					true,

				SqlParameterCastExpression { ElementType: QueryElementType.SqlParameterCast } =>
					true,

				_ => false,
			};
		}

		/// <summary>
		/// Returns <see langword="true"/> if tested expression is constant during query execution (e.g. value or parameter).
		/// </summary>
		/// <param name="expr">Tested expression.</param>
		/// <returns></returns>
		public static bool IsConstant(ISqlExpression expr)
		{
			switch (expr.ElementType)
			{
				case QueryElementType.SqlValue:
				case QueryElementType.SqlParameter:
				case QueryElementType.SqlParameterCast:
				case QueryElementType.SqlDefaultValueExpression:
					return true;

				case QueryElementType.SqlCast:
				{
					var sqlCast = (SqlCastExpression) expr;

					return IsConstant(sqlCast.Expression);
				}

				case QueryElementType.Column:
				{
					var sqlColumn = (SqlColumn) expr;

					// we can not guarantee order here
					// set operation contains at least two expressions for column
					// (in theory we can test that they are equal, but it is not worth it)
					if (sqlColumn.Parent != null && sqlColumn.Parent.HasSetOperators)
						return false;

					// column can be generated from subquery which can reference to constant expression
					return IsConstant(sqlColumn.Expression);
				}

				case QueryElementType.SqlExpression:
				case QueryElementType.SqlFunction  :
				{
					var sqlExpr = (SqlParameterizedExpressionBase) expr;
					if (!sqlExpr.IsPure || (sqlExpr.Flags & (SqlFlags.IsAggregate | SqlFlags.IsWindowFunction)) != 0)
						return false;
					return sqlExpr.Parameters.All(static p => IsConstant(p));
				}
			}

			return false;
		}

		extension(ISqlExpression expr)
		{
			public bool IsNullValue =>
				expr switch
				{
					SqlValue { Value: null } => true,

					SqlColumn { Parent: { }, Expression.IsNullValue: false } => false,

					SqlColumn { Parent: { HasSetOperators: true } parent } column =>
						parent.IsColumnNullValue(column),

					SqlColumn { Parent: { } } => true,

					_ => false,
				};
		}

#pragma warning disable IDE0051 // false positive https://github.com/dotnet/roslyn/issues/82691
		private static bool IsColumnNullValue(this SelectQuery query, SqlColumn column)
#pragma warning restore IDE0051 // false positive https://github.com/dotnet/roslyn/issues/82691
		{
			var idx = query.Select.Columns.IndexOf(column);
			if (idx < 0)
				return false;

			foreach (var setOperator in query.SetOperators)
			{
				var selectClause = setOperator.SelectQuery.Select;
				if (idx >= selectClause.Columns.Count || !selectClause.Columns[idx].Expression.IsNullValue)
					return false;
			}

			return true;
		}

		public static void ConcatSearchCondition(this SqlWhereClause where, SqlSearchCondition search)
		{
			var sc = where.EnsureConjunction();

			if (search.IsOr)
			{
				sc.Predicates.Add(search);
			}
			else
			{
				sc.Predicates.AddRange(search.Predicates);
			}
		}

		public static void ConcatSearchCondition(this SqlHavingClause where, SqlSearchCondition search)
		{
			var sc = where.EnsureConjunction();

			if (search.IsOr)
			{
				sc.Predicates.Add(search);
			}
			else
			{
				sc.Predicates.AddRange(search.Predicates);
			}
		}

		/// <summary>
		/// Ensures that expression is not A OR B but (A OR B)
		/// Function makes all needed manipulations for that
		/// </summary>
		/// <param name="whereClause"></param>
		public static SqlSearchCondition EnsureConjunction(this SqlWhereClause whereClause)
		{
			if (whereClause.SearchCondition.IsOr)
			{
				var old = whereClause.SearchCondition;
				whereClause.SearchCondition = new SqlSearchCondition(false, canBeUnknown: null, old);
			}

			return whereClause.SearchCondition;
		}

		/// <summary>
		/// Ensures that expression is not A OR B but (A OR B)
		/// Function makes all needed manipulations for that
		/// </summary>
		/// <param name="whereClause"></param>
		static SqlSearchCondition EnsureConjunction(this SqlHavingClause whereClause)
		{
			if (whereClause.SearchCondition.IsOr)
			{
				var old = whereClause.SearchCondition;
				whereClause.SearchCondition = new SqlSearchCondition(false, canBeUnknown: null, old);
			}

			return whereClause.SearchCondition;
		}

		public static bool IsEqualTables([NotNullWhen(true)] ISqlNamedTable? table1, [NotNullWhen(true)] ISqlNamedTable? table2, bool withExtensions = true)
		{
			return IsEqualTables(table1 as SqlTable, table2 as SqlTable, withExtensions);
		}

		public static bool IsEqualTables([NotNullWhen(true)] SqlTable? table1, [NotNullWhen(true)] SqlTable? table2, bool withExtensions = true)
		{
			if (table1 == null || table2 == null)
				return false;

			// TODO: we should introduce better class hierarchy for tables
			if (table1.GetType() != typeof(SqlTable) || table2.GetType() != typeof(SqlTable))
				return false;

			var result =
				table1.ObjectType   == table2.ObjectType &&
				table1.TableName    == table2.TableName  &&
				string.Equals(table1.Expression, table2.Expression, StringComparison.Ordinal);

			if (result && withExtensions)
			{
				result =
					(table1.SqlQueryExtensions == null || table1.SqlQueryExtensions.Count == 0) &&
					(table2.SqlQueryExtensions == null || table2.SqlQueryExtensions.Count == 0);
			}

			return result;
		}

		public static IEnumerable<ISqlTableSource> EnumerateAccessibleSources(SqlTableSource tableSource)
		{
			if (tableSource.Source is SelectQuery q)
			{
				foreach (var ts in EnumerateAccessibleSources(q))
					yield return ts;
			}
			else
				yield return tableSource.Source;

			foreach (var join in tableSource.Joins)
			{
				foreach (var source in EnumerateAccessibleSources(join.Table))
					yield return source;
			}

		}

		/// <summary>
		/// Enumerates table sources recursively based on joins
		/// </summary>
		/// <param name="selectQuery"></param>
		/// <returns></returns>
		public static IEnumerable<SqlTableSource> EnumerateAccessibleTableSources(SelectQuery selectQuery)
		{
			foreach (var tableSource in selectQuery.Select.From.Tables)
			{
				foreach (var source in EnumerateAccessibleTableSources(tableSource))
					yield return source;
			}
		}

		static IEnumerable<SqlTableSource> EnumerateAccessibleTableSources(SqlTableSource tableSource)
		{
			yield return tableSource;

			if (tableSource.Source is SelectQuery q)
			{
				foreach (var ts in EnumerateAccessibleTableSources(q))
					yield return ts;
			}

			foreach (var join in tableSource.Joins)
			{
				foreach (var source in EnumerateAccessibleTableSources(join.Table))
					yield return source;
			}

		}

		/// <summary>
		/// Enumerates table sources recursively based on joins
		/// </summary>
		/// <param name="selectQuery"></param>
		/// <returns></returns>
		public static IEnumerable<ISqlTableSource> EnumerateAccessibleSources(SelectQuery selectQuery)
		{
			yield return selectQuery;

			foreach (var tableSource in selectQuery.Select.From.Tables)
			{
				foreach (var source in EnumerateAccessibleSources(tableSource))
					yield return source;
			}
		}

		public static IEnumerable<ISqlNamedTable> EnumerateAccessibleTables(SelectQuery selectQuery)
		{
			return EnumerateAccessibleSources(selectQuery)
				.OfType<ISqlNamedTable>();
		}

		static IEnumerable<SqlTableSource> EnumerateLevelSources(SqlTableSource tableSource)
		{
			foreach (var j in tableSource.Joins)
			{
				yield return j.Table;

				foreach (var js in EnumerateLevelSources(j.Table))
				{
					yield return js;
				}
			}
		}

		public static IEnumerable<SqlTableSource> EnumerateLevelSources(SelectQuery selectQuery)
		{
			foreach (var tableSource in selectQuery.Select.From.Tables)
			{
				yield return tableSource;

				foreach (var js in EnumerateLevelSources(tableSource))
				{
					yield return js;
				}
			}
		}

		public static IEnumerable<SqlJoinedTable> EnumerateJoins(SelectQuery selectQuery)
		{
			return selectQuery.Select.From.Tables.SelectMany(static t => EnumerateJoins(t));
		}

		static IEnumerable<SqlJoinedTable> EnumerateJoins(SqlTableSource tableSource)
		{
			foreach (var tableSourceJoin in tableSource.Joins)
			{
				yield return tableSourceJoin;
			}

			foreach (var tableSourceJoin in tableSource.Joins)
			{
				foreach (var subJoin in EnumerateJoins(tableSourceJoin.Table))
				{
					yield return subJoin;
				}
			}
		}

		public static string SuggestTableSourceAlias(SelectQuery selectQuery, string alias)
		{
			var aliases = new[] { alias };
			var currentAliases = EnumerateAccessibleTableSources(selectQuery).Where(ts => ts.Alias != null).Select(ts => ts.Alias!);
			Utils.MakeUniqueNames(aliases, currentAliases, s => s, (_, n, _) => aliases[0] = n);

			return aliases[0];
		}

		/// <summary>
		/// Unwraps SqlColumn and returns underlying expression.
		/// </summary>
		/// <param name="expression"></param>
		/// <returns>Underlying expression.</returns>
		public static ISqlExpression? GetUnderlyingExpression(ISqlExpression? expression)
		{
			var current = expression;
			HashSet<ISqlExpression>? visited = null;
			while (current?.ElementType == QueryElementType.Column)
			{
				visited ??= new HashSet<ISqlExpression>();
				if (!visited.Add(current))
					return null;

				var column = (SqlColumn)current;
				if (column.Parent != null && !column.Parent.HasSetOperators)
					current = column.Expression;
				else
					return null;
			}

			return current;
		}

		/// <summary>
		/// Returns SqlField from specific expression. Usually from SqlColumn.
		/// Complex expressions ignored.
		/// </summary>
		/// <param name="expression"></param>
		/// <returns>Field instance associated with expression</returns>
		public static SqlField? GetUnderlyingField(ISqlExpression expression)
		{
			return GetUnderlyingExpression(expression) as SqlField;
		}

		/// <summary>
		/// Returns SqlField from specific expression. Usually from SqlColumn.
		/// Conversion is ignored.
		/// </summary>
		/// <param name="expression"></param>
		/// <returns>Field instance associated with expression</returns>
		public static SqlField? ExtractField(ISqlExpression expression)
		{
			var                      current = expression;
			HashSet<ISqlExpression>? visited = null;
			while (true)
			{
				visited ??= new HashSet<ISqlExpression>();
				if (!visited.Add(current))
					return null;

				if (current is SqlColumn column)
					current = column.Expression;
				else if (current is SqlCastExpression cast)
					current = cast.Expression;
				else if (current is SqlExpression expr)
				{
					if (IsTransitiveExpression(expr, checkNullability: true))
						current = expr.Parameters[0];
					else
						break;
				}
				else
					break;
			}

			return current as SqlField;
		}

		/// <summary>
		/// Returns ISqlNamedTable from specific expression. Usually from SqlColumn.
		/// Conversion is ignored.
		/// </summary>
		/// <param name="expression"></param>
		/// <returns>ISqlNamedTable instance associated with expression</returns>
		public static ISqlNamedTable? ExtractSqlTable(ISqlExpression? expression)
		{
			return expression switch
			{
				SqlTable t => t,

				SqlField { Table: SqlTable t } => t,

				SqlCteTableField { Table: ISqlNamedTable t } => t,

				SqlField { Table: SelectQuery { From.Tables: [{ Source: var s }] } } =>
					ExtractSqlTable(s),

				SqlColumn c => ExtractSqlTable(ExtractField(c)),

				_ => null,
			};
		}

		/// <summary>
		/// Returns table source from specific expression. Usually from SqlColumn or SqlField.
		/// </summary>
		/// <param name="expression">Expression to extract table source from.</param>
		/// <returns>Table source associated with expression.</returns>
		public static ISqlTableSource? ExtractSqlSource(ISqlExpression? expression)
		{
			return expression switch
			{
				SqlTable t  => t,
				SqlField f  => f.Table,
				SqlColumn c => c.Parent,
				_           => null,
			};
		}

		/// <summary>
		/// Retrieves which sources are used in the <paramref name="root"/>expression
		/// </summary>
		/// <param name="root">Expression to analyze.</param>
		/// <param name="foundSources">Output container for detected sources/</param>
		public static void GetUsedSources(ISqlExpression root, HashSet<ISqlTableSource> foundSources)
		{
			ArgumentNullException.ThrowIfNull(foundSources);

			root.Visit(foundSources, static (foundSources, e) =>
			{
				if (e is ISqlTableSource source)
					foundSources.Add(source);
				else
					switch (e.ElementType)
					{
						case QueryElementType.Column:
						{
							var c = (SqlColumn) e;
							foundSources.Add(c.Parent!);
							break;
						}
						case QueryElementType.SqlField:
						{
							var f = (SqlField) e;
							foundSources.Add(f.Table!);
							break;
						}
						case QueryElementType.SqlCteTableField:
						{
							var f = (SqlCteTableField) e;
							foundSources.Add(f.Table!);
							break;
						}
					}
			});
		}

		/// <summary>
		/// Helper function for moving Ordering up in select tree.
		/// </summary>
		/// <param name="queries">Array of queries</param>
		public static void MoveOrderByUp(params SelectQuery[] queries)
		{
			// move order up if possible
			for (int qi = queries.Length - 2; qi >= 0; qi--)
			{
				var prevQuery = queries[qi + 1];
				if (prevQuery.Select.OrderBy.IsEmpty || prevQuery.Select.TakeValue != null || prevQuery.Select.SkipValue != null)
					continue;

				var currentQuery = queries[qi];

				for (var index = 0; index < prevQuery.Select.OrderBy.Items.Count; index++)
				{
					var item = prevQuery.Select.OrderBy.Items[index];
					foreach (var c in prevQuery.Select.Columns)
					{
						if (c.Expression.Equals(item.Expression))
						{
							currentQuery.OrderBy.Items.Add(new SqlOrderByItem(c, item.IsDescending, item.IsPositioned, item.NullsPosition));
							prevQuery.OrderBy.Items.RemoveAt(index--);
							break;
						}
					}
				}
			}
		}

		public static string TransformExpressionIndexes<TContext>(TContext context, string expression, Func<TContext, int, int> transformFunc)
		{
			ArgumentNullException.ThrowIfNull(expression);
			ArgumentNullException.ThrowIfNull(transformFunc);

			var items = FormattableStringHelper.ParseFormatItems(expression);

			if (items == null || items.Count == 0)
				return expression;

			using var sb = Pools.StringBuilder.Allocate();

			var last = 0;

			foreach (var item in items)
			{
				sb.Value
					.Append(expression, last, item.IndexStart - last)
					.Append(transformFunc(context, item.Index).ToString(CultureInfo.InvariantCulture));

				last = item.IndexStart + item.IndexLength;
			}

			sb.Value.Append(expression, last, expression.Length - last);

			return sb.Value.ToString();
		}

		public static ISqlExpression ConvertFormatToConcatenation(string format, IReadOnlyList<ISqlExpression> parameters)
		{
			ArgumentNullException.ThrowIfNull(format);
			ArgumentNullException.ThrowIfNull(parameters);

			var items = FormattableStringHelper.ParseFormatItems(format);

			if (items == null)
				return new SqlValue(typeof(string), format);

			if (items.Count == 0)
				return new SqlValue(typeof(string), FormattableStringHelper.Unescape(format, 0, format.Length));

			var parts = new List<ISqlExpression>();
			var last  = 0;

			foreach (var item in items)
			{
				if (item.Start > last)
					parts.Add(new SqlValue(typeof(string), FormattableStringHelper.Unescape(format, last, item.Start - last)));

				parts.Add(parameters[item.Index]);

				last = item.Start + item.Length;
			}

			if (last < format.Length)
				parts.Add(new SqlValue(typeof(string), FormattableStringHelper.Unescape(format, last, format.Length - last)));

			if (parts.Count == 1)
				return parts[0];

			// PreserveNull: true mirrors the prior `+` chain semantics (null propagates on standard providers).
			return new SqlConcatExpression(preserveNull: true, parts.ToArray());
		}

		public static bool IsAggregationFunction(IQueryElement expr)
		{
			return expr switch
			{
				SqlParameterizedExpressionBase p => p.IsAggregate,
				SqlExtendedFunction func         => func.IsAggregate,
				_                                => false,
			};
		}

		internal sealed class AggregationCheckVisitor : QueryElementVisitor
		{
			public bool IsAggregation          { get; set; }
			public bool IsWindow               { get; set; }
			public bool HasReference           { get; set; }
			public bool CanBeAffectedByOrderBy { get; set; }

			public AggregationCheckVisitor() : base(VisitMode.ReadOnly)
			{
			}

			public override void Cleanup()
			{
				IsAggregation          = false;
				IsWindow               = false;
				HasReference           = false;
				CanBeAffectedByOrderBy = false;

				base.Cleanup();
			}

			[return: NotNullIfNotNull(nameof(element))]
			public override IQueryElement? Visit(IQueryElement? element)
			{
				// if we already found aggregation or window function, we can stop
				if (IsAggregation && IsWindow && HasReference)
					return element;

				return base.Visit(element);
			}

			protected internal override IQueryElement VisitSqlFunction(SqlFunction element)
			{
				var isAggregation = IsAggregationFunction(element);
				var isWindow      = IsWindowFunction(element);

				IsAggregation = IsAggregation || isAggregation;
				IsWindow      = IsWindow      || isWindow;

				if (isAggregation || isWindow)
				{
					return element;
				}

				return base.VisitSqlFunction(element);
			}

			protected internal override IQueryElement VisitSqlExtendedFunction(SqlExtendedFunction element)
			{
				var isAggregation = IsAggregationFunction(element);
				var isWindow      = IsWindowFunction(element);

				if (element.CanBeAffectedByOrderBy)
					CanBeAffectedByOrderBy = true;

				IsAggregation = IsAggregation || isAggregation;
				IsWindow      = IsWindow      || isWindow;

				if (isAggregation || isWindow)
				{
					return element;
				}

				return base.VisitSqlExtendedFunction(element);
			}

			protected internal override IQueryElement VisitSqlExpression(SqlExpression element)
			{
				var isAggregation = IsAggregationFunction(element);
				var isWindow      = IsWindowFunction(element);

				IsAggregation = IsAggregation || isAggregation;
				IsWindow      = IsWindow      || isWindow;

				if (isAggregation || isWindow)
				{
					return element;
				}

				return base.VisitSqlExpression(element);
			}

			protected internal override IQueryElement VisitSqlFieldReference(SqlField element)
			{
				HasReference = true;
				return base.VisitSqlFieldReference(element);
			}

			protected internal override IQueryElement VisitSqlColumnReference(SqlColumn element)
			{
				HasReference = true;
				return base.VisitSqlColumnReference(element);
			}

			protected internal override IQueryElement VisitSqlQuery(SelectQuery selectQuery)
			{
				return selectQuery;
			}
		}

		public static bool IsAggregationQuery(SelectQuery selectQuery)
		{
			return IsAggregationQuery(selectQuery, out _);
		}

		public static bool IsAggregationQuery(SelectQuery selectQuery, out bool needsOrderBy)
		{
			using var visitorRef = AggregationCheckVisitors.Allocate();

			var visitor        = visitorRef.Value;
			var hasAggregation = false;
			foreach (var column in selectQuery.Select.Columns)
			{
				visitor.Cleanup();
				visitor.Visit(column.Expression);

				if (visitor.HasReference)
				{
					needsOrderBy = false;
					return false;
				}

				if (visitor.IsAggregation)
				{
					hasAggregation = true;
				}
			}

			needsOrderBy = visitor.CanBeAffectedByOrderBy;
			return hasAggregation;
		}

		public static bool IsAggregationOrWindowExpression(ISqlExpression expression)
		{
			using var visitorRef = AggregationCheckVisitors.Allocate();

			var visitor = visitorRef.Value;
			visitor.Visit(expression);

			return visitor.IsAggregation || visitor.IsWindow;
		}

		public static bool IsWindowFunction(IQueryElement expr)
		{
			return expr switch
			{
				SqlParameterizedExpressionBase expression => expression.IsWindowFunction,
				SqlExtendedFunction { IsWindowFunction: true } => true,
				_ => false,
			};
		}

		public static bool ContainsAggregationOrWindowFunction(IQueryElement expr)
		{
			return ContainsExpressionInSameLevel(expr, e => IsWindowFunction(e) || IsAggregationFunction(e));
		}

		public static bool ContainsWindowFunction(IQueryElement expr)
		{
			return ContainsExpressionInSameLevel(expr, IsWindowFunction);
		}

		public static bool ContainsAggregationFunction(IQueryElement expr)
		{
			return ContainsExpressionInSameLevel(expr, IsAggregationFunction);
		}

		static bool ContainsExpressionInSameLevel(IQueryElement expr, Func<ISqlExpression, bool> matchFunc)
		{
			var found = false;

			expr.VisitParentFirst(e =>
			{
				if (found)
					return false;

				if (e is SelectQuery)
					return false;

				if (e is ISqlExpression sqlExpr && matchFunc(sqlExpr))
				{
					found = true;
					return false;
				}

				return true;
			});

			return found;
		}

		/// <summary>
		/// Collects unique keys from different sources.
		/// </summary>
		/// <param name="tableSource"></param>
		/// <param name="knownKeys">List with found keys.</param>
		public static void CollectUniqueKeys(SqlTableSource tableSource, List<IList<ISqlExpression>> knownKeys)
		{
			if (tableSource.HasUniqueKeys)
				knownKeys.AddRange(tableSource.UniqueKeys);

			CollectUniqueKeys(tableSource.Source, true, knownKeys);
		}

		/// <summary>
		/// Collects unique keys from different sources.
		/// </summary>
		/// <param name="tableSource"></param>
		/// <param name="includeDistinctAndGrouping"></param>
		/// <param name="knownKeys">List with found keys.</param>
		public static void CollectUniqueKeys(ISqlTableSource tableSource, bool includeDistinctAndGrouping, List<IList<ISqlExpression>> knownKeys)
		{
			switch (tableSource)
			{
				case SqlTable table:
				{
					var keys = table.GetKeys(false);
					if (keys != null && keys.Count > 0)
						knownKeys.Add(keys);

					break;
				}
				case SelectQuery selectQuery:
				{
					if (selectQuery.HasUniqueKeys)
						knownKeys.AddRange(selectQuery.UniqueKeys);

					// DISTINCT ON guarantees uniqueness only on the ON tuple, not on the full projection, so it must
					// not contribute the projected columns as a unique key.
					if (includeDistinctAndGrouping && selectQuery.Select.IsDistinct && !selectQuery.Select.IsDistinctOn)
						knownKeys.Add(selectQuery.Select.Columns.Select(c => c.Expression).ToList());

					if (includeDistinctAndGrouping && !selectQuery.Select.GroupBy.IsEmpty)
					{
						knownKeys.Add(selectQuery.Select.GroupBy.Items);
					}

					if (selectQuery.From.Tables.Count == 1)
					{
						var table = selectQuery.From.Tables[0];
						if (table.HasUniqueKeys && table.Joins.Count == 0)
						{
							knownKeys.AddRange(table.UniqueKeys);
						}
					}

					break;
				}
			}
		}

		sealed class NeedParameterInliningContext
		{
			public bool HasParameter;
			public bool IsQueryParameter;
		}

		public static bool NeedParameterInlining(ISqlExpression expression)
		{
			var ctx = new NeedParameterInliningContext();

			expression.Visit(ctx, static (context, e) =>
			{
				if (e.ElementType == QueryElementType.SqlParameter)
				{
					context.HasParameter     = true;
					context.IsQueryParameter = context.IsQueryParameter || ((SqlParameter)e).IsQueryParameter;
				}
			});

			if (ctx.HasParameter && ctx.IsQueryParameter)
				return false;

			return ctx.HasParameter;
		}

		public static bool ShouldCheckForNull(this ISqlExpression expr, NullabilityContext nullability)
		{
			if (!expr.CanBeNullable(nullability))
				return false;

			if (expr.ElementType == QueryElementType.SqlBinaryExpression)
				return false;

			if (expr.ElementType
					is QueryElementType.SqlField
					or QueryElementType.SqlCteTableField
					or QueryElementType.Column
					or QueryElementType.SqlValue
					or QueryElementType.SqlParameter)
				return true;

			if ((expr.ElementType == QueryElementType.SqlFunction) && ((SqlFunction)expr).Parameters.Length == 1)
				return true;

			if (null != expr.Find(QueryElementType.SqlQuery))
				return false;

			return true;
		}

		/// <summary>
		/// Disables null checks for equality operations.
		/// </summary>
		public static SqlSearchCondition CorrectComparisonForJoin(SqlSearchCondition sc)
		{
			var newSc = new SqlSearchCondition(false);

			for (var index = 0; index < sc.Predicates.Count; index++)
			{
				var predicate = sc.Predicates[index];
				if (predicate is SqlPredicate.ExprExpr exprExpr)
				{
					if (exprExpr.Operator is SqlPredicate.Operator.Equal or SqlPredicate.Operator.NotEqual && exprExpr.UnknownAsValue != null)
					{
						predicate = new SqlPredicate.ExprExpr(exprExpr.Expr1, exprExpr.Operator, exprExpr.Expr2, null);
					}
				}
				else if (predicate is SqlSearchCondition { IsOr: false } subSc)
				{
					predicate = CorrectComparisonForJoin(subSc);
				}

				newSc.Predicates.Add(predicate);
			}

			return newSc;
		}

		internal static bool TypeCanBeNull(Type type)
		{
			return type.IsNullableOrReferenceType || type is INullable;
		}

		public static bool CalcCanBeNull(Type? type, bool? canBeNull, ParametersNullabilityType isNullable, IEnumerable<bool> nullInfo)
		{
			if (canBeNull != null)
				return canBeNull.Value;

			if (isNullable == ParametersNullabilityType.Undefined)
				return type == null ? true : TypeCanBeNull(type);

			switch (isNullable)
			{
				case ParametersNullabilityType.Nullable               : return true;
				case ParametersNullabilityType.NotNullable            : return false;
			}

			var parameters = nullInfo.ToArray();

			bool? isNullableParameters = isNullable switch
			{
				ParametersNullabilityType.SameAsFirstParameter         => SameAs(0),
				ParametersNullabilityType.SameAsSecondParameter        => SameAs(1),
				ParametersNullabilityType.SameAsThirdParameter         => SameAs(2),
				ParametersNullabilityType.SameAsFirstOrSecondParameter => SameAs(0) || SameAs(1),
				ParametersNullabilityType.SameAsLastParameter          => SameAs(parameters.Length - 1),
				ParametersNullabilityType.IfAnyParameterNullable       => parameters.Any(static p => p),
				ParametersNullabilityType.IfAllParametersNullable      => parameters.All(static p => p),
				_ => null,
			};

			bool SameAs(int parameterNumber)
			{
				if (parameterNumber >= 0 && parameters.Length > parameterNumber)
					return parameters[parameterNumber];
				return true;
			}

			return isNullableParameters ?? true;
		}

		public static ISqlExpression CreateSqlValue(object? value, SqlBinaryExpression be, MappingSchema mappingSchema)
		{
			return CreateSqlValue(value, GetDbDataType(be, mappingSchema), be.Expr1, be.Expr2);
		}

		public static ISqlExpression CreateSqlValue(object? value, DbDataType dbDataType, params ISqlExpression[] basedOn)
		{
			SqlParameter? foundParam = null;
			var           foundCast  = false;

			foreach (var element in basedOn)
			{
				var isCast    = element is SqlParameterCastExpression;
				var unwrapped = element is SqlParameterCastExpression parameterCast ? parameterCast.Parameter : element;

				if (unwrapped.ElementType == QueryElementType.SqlParameter)
				{
					var param = (SqlParameter)unwrapped;
					if (param.IsQueryParameter)
					{
						foundParam = param;
						foundCast  = isCast;
					}
					else if (foundParam == null)
					{
						foundParam = param;
						foundCast  = isCast;
					}
				}
			}

			if (foundParam != null)
			{
				var newParam = new SqlParameter(dbDataType, foundParam.Name, value)
				{
					IsQueryParameter = foundParam.IsQueryParameter,
				};

				// A cast-wrapped source usage folds to a cast-wrapped result: the folded parameter still needs its
				// explicit type at this position - a bare parameter here is rejected at prepare time by Firebird and
				// Informix. This mirrors the pre-fold usage's cast (what master carried via SqlParameter.NeedsCast).
				if (foundCast)
					return new SqlParameterCastExpression(newParam);

				return newParam;
			}

			return new SqlValue(dbDataType, value);
		}

		public static ISqlExpression UnwrapNullablity(ISqlExpression expr)
		{
			while (expr is SqlNullabilityExpression nullability)
				expr = nullability.SqlExpression;

			return expr;
		}

		/// <summary>
		/// Marks a single usage of <paramref name="expression"/> as needing an explicit cast in the generated SQL,
		/// without touching the expression itself - so a parameter shared by several usages keeps one instance,
		/// and one DECLARE, while only the positions that need it are cast.
		/// </summary>
		/// <remarks>
		/// A cast that is already there is promoted rather than wrapped: it states a type someone chose
		/// deliberately, and a second cast would render as <c>CAST(CAST(x))</c>, which the optimizer does not
		/// collapse (it only folds casts that are not mandatory). Mandatory is what keeps such a cast alive -
		/// through <c>SqlExpressionOptimizerVisitor.VisitSqlCastExpression</c>, and through
		/// <c>DB2SqlExpressionConvertVisitor</c>, which drops a non-mandatory cast over a same-type parameter.
		/// A bare parameter instead gets a <see cref="SqlParameterCastExpression"/>, which has no type of its
		/// own - see that type for why.
		/// </remarks>
		public static ISqlExpression EnsureParameterCast(ISqlExpression expression)
		{
			if (expression is SqlParameterCastExpression)
				return expression;

			if (expression is SqlCastExpression cast)
				return cast.MakeMandatory();

			return expression is SqlParameter parameter ? new SqlParameterCastExpression(parameter) : expression;
		}

		/// <summary>
		/// Writes <paramref name="between"/> as its two comparisons with SQL's NULL semantics: <c>x &gt;= low AND x &lt;= high</c>,
		/// and for <c>NOT BETWEEN</c> <c>x &lt; low OR x &gt; high</c>.
		/// </summary>
		/// <remarks>
		/// The negated form carries no enclosing <c>NOT</c>: a comparison of two client values is folded per execution, a NULL
		/// operand to FALSE, which a <c>NOT</c> around the comparisons would turn into TRUE where <c>NOT BETWEEN</c> is unknown.
		/// </remarks>
		/// <param name="between">The predicate to write as comparisons.</param>
		/// <returns>The comparisons, joined by AND, or by OR for <c>NOT BETWEEN</c>.</returns>
		public static SqlSearchCondition ConvertBetweenToComparisons(SqlPredicate.Between between)
		{
			return between.IsNot
				? new SqlSearchCondition(true)
					.AddLess(between.Expr1, between.Expr2, CompareNulls.LikeSql)
					.AddGreater(between.Expr1, between.Expr3, CompareNulls.LikeSql)
				: new SqlSearchCondition()
					.AddGreaterOrEqual(between.Expr1, between.Expr2, CompareNulls.LikeSql)
					.AddLessOrEqual(between.Expr1, between.Expr3, CompareNulls.LikeSql);
		}

		/// <summary>
		/// Checks that the value of <paramref name="between"/> is a timestamp query parameter and at least one bound is a date
		/// that is not a parameter. Some servers type such a parameter as the date, dropping its time.
		/// </summary>
		/// <param name="between">The predicate to check.</param>
		/// <param name="mappingSchema">The mapping schema that types an operand carrying no type of its own.</param>
		/// <returns><see langword="true"/> when the value is a timestamp parameter beside a date.</returns>
		public static bool IsTimestampParameterBesideDate(SqlPredicate.Between between, MappingSchema mappingSchema)
		{
			return UnwrapNullablity(between.Expr1) is SqlParameter { IsQueryParameter: true }
				&& GetDbDataType(between.Expr1, mappingSchema).DataType is DataType.DateTime or DataType.DateTime2
				&& (IsDate(between.Expr2, mappingSchema) || IsDate(between.Expr3, mappingSchema));

			static bool IsDate(ISqlExpression expression, MappingSchema mappingSchema)
			{
				return UnwrapNullablity(expression) is not SqlParameter
					&& GetDbDataType(expression, mappingSchema).DataType == DataType.Date;
			}
		}

		public static bool CanBeNullableOrUnknown(this ISqlExpression expr, NullabilityContext nullabilityContext, bool withoutUnknownErased)
		{
			if (expr is ISqlPredicate predicate)
				return predicate.CanBeUnknown(nullabilityContext, withoutUnknownErased);

			return expr.CanBeNullable(nullabilityContext);
		}

		/// <summary>
		/// Folds a boolean into a value that keeps its third state: <c>CASE WHEN p THEN t WHEN &lt;p is false&gt; THEN f END</c>,
		/// so an UNKNOWN reaches ELSE NULL. As the argument of MIN or MAX, the optimizer reduces it to
		/// <c>CASE WHEN p THEN t ELSE f END</c> where the SQL of p cannot be UNKNOWN in its query; in any other slot it stays as
		/// built.
		/// </summary>
		/// <param name="type">The type of the value.</param>
		/// <param name="predicate">The predicate of the true item.</param>
		/// <param name="copy">A copy of the same predicate for the false item, so that a reduction made in place in one of
		/// them does not reach the other.</param>
		/// <param name="trueValue">The value for true.</param>
		/// <param name="falseValue">The value for false.</param>
		/// <returns>The folded value.</returns>
		internal static SqlCaseExpression FoldBooleanKeepingUnknown(DbDataType type, ISqlPredicate predicate, ISqlPredicate copy, ISqlExpression trueValue, ISqlExpression falseValue)
		{
			return new SqlCaseExpression(
				type,
				new SqlCaseExpression.CaseItem[]
				{
					new(predicate, trueValue),
					new(NegateForFold(copy), falseValue),
				},
				new SqlValue(type, null));
		}

		/// <summary>
		/// Whether <paramref name="element"/> has the shape <see cref="FoldBooleanKeepingUnknown"/> builds.
		/// </summary>
		/// <param name="element">The CASE to check.</param>
		/// <returns><see langword="true"/> for a three-valued fold of a boolean.</returns>
		internal static bool IsFoldKeepingUnknown(SqlCaseExpression element)
		{
			return element is { Cases: [var whenTrue, var whenFalse], ElseExpression: null or SqlValue { Value: null } }
				&& whenFalse.Condition.Equals(NegateForFold(whenTrue.Condition), SqlExtensions.DefaultComparer);
		}

		/// <summary>
		/// The false item of the three-valued fold: the predicate is FALSE, so an UNKNOWN still reaches ELSE NULL. A plain
		/// <see cref="SqlPredicate.Not"/> would be inverted with C# semantics, which counts NULL as not true.
		/// </summary>
		/// <param name="predicate">The predicate of the true item.</param>
		/// <returns>The predicate of the false item.</returns>
		internal static ISqlPredicate NegateForFold(ISqlPredicate predicate)
		{
			return predicate switch
			{
				SqlPredicate.IsTrue isTrue                                      => new SqlPredicate.IsTrue(isTrue.Expr1, isTrue.TrueValue, isTrue.FalseValue, isTrue.WithNull, !isTrue.IsNot),
				SqlSearchCondition { Predicates: [SqlPredicate.IsTrue single] } => NegateForFold(single),
				_                                                               => new SqlPredicate.Not(predicate),
			};
		}

		/// <summary>
		/// Folds the boolean operand of MIN or MAX into 1/0, for providers that cannot aggregate a boolean.
		/// </summary>
		/// <remarks>
		/// With <paramref name="keepNull"/> a NULL operand folds to NULL, so the aggregate skips it as it skips a NULL of any
		/// other type; folded into 0 it would win MIN against a true and decide MAX of a group with no value.
		/// <para>
		/// A value is NULL when SQL says so: it gets the IS NULL test of <c>ConvertBooleanToCase</c>, which the optimizer
		/// drops when the value cannot be NULL in its query, and keeps for a NOT NULL column read through an outer join.
		/// </para>
		/// <para>
		/// A predicate is NULL only where its C# expression is: <c>!x.Value</c> over a <c>bool?</c> is, <c>x.Value == true</c>
		/// is not, although its SQL can be UNKNOWN, which in C# is false. This is the line <c>WrapBooleanExpression</c> draws
		/// with <c>withNull</c>. Only a predicate whose C# expression is nullable (<paramref name="predicateCanBeNull"/>) gets
		/// the three-valued fold; the optimizer makes it two-valued where the predicate's SQL cannot be UNKNOWN in its query.
		/// </para>
		/// <para>
		/// A value is not given the three-valued fold: the NOT of its false item would be lowered with C# semantics, which
		/// count NULL as not true.
		/// </para>
		/// </remarks>
		/// <param name="operand">The aggregated boolean: a predicate or a value.</param>
		/// <param name="type">The integer type of the folded operand.</param>
		/// <param name="keepNull">Whether the aggregate's result can be NULL.</param>
		/// <param name="predicateCanBeNull">Whether a predicate operand is nullable in C#.</param>
		/// <returns>The integer operand.</returns>
		internal static ISqlExpression FoldMinMaxBooleanOperand(ISqlExpression operand, DbDataType type, bool keepNull, bool predicateCanBeNull)
		{
			var one  = new SqlValue(type, 1);
			var zero = new SqlValue(type, 0);

			if (operand is ISqlPredicate predicate)
			{
				if (!keepNull || !predicateCanBeNull)
					return new SqlConditionExpression(predicate, one, zero);

				var copy = predicate.Clone(static e => e is not (SqlFieldBase or SqlColumn or ISqlTableSource))!;

				return FoldBooleanKeepingUnknown(type, predicate, copy, one, zero);
			}

			var flag = new SqlConditionExpression(new SqlPredicate.Expr(operand), one, zero);

			if (!keepNull)
				return flag;

			return new SqlConditionExpression(new SqlPredicate.IsNull(operand, false), new SqlValue(type, null), flag);
		}

		public static bool IsPredicate(this ISqlExpression expr)
		{
			return expr is ISqlPredicate or SqlParameterizedExpressionBase { IsPredicate: true };
		}

		public static ISqlExpression UnwrapCast(ISqlExpression expr)
		{
			while (expr is SqlCastExpression { Expression: var sqlCast })
				expr = sqlCast;

			return expr;
		}

		/// <summary>
		/// Returns <see langword="true"/> when <paramref name="expr"/> is already a lower-cased string, i.e. the result of a
		/// <see cref="PseudoFunctions.TO_LOWER"/> call. Looks through case-preserving wrappers (nullability
		/// annotations and string casts) that a translator may insert around the conversion.
		/// </summary>
		internal static bool IsLowerString(ISqlExpression expr) => IsCaseConversion(expr, PseudoFunctions.TO_LOWER);

		/// <summary>
		/// Returns <see langword="true"/> when <paramref name="expr"/> is already an upper-cased string, i.e. the result of a
		/// <see cref="PseudoFunctions.TO_UPPER"/> call. Looks through case-preserving wrappers (nullability
		/// annotations and string casts) that a translator may insert around the conversion.
		/// </summary>
		internal static bool IsUpperString(ISqlExpression expr) => IsCaseConversion(expr, PseudoFunctions.TO_UPPER);

		// Casting an already-cased string to another string type preserves its case, so a string cast (and a
		// nullability annotation) around a TO_LOWER/TO_UPPER call is transparent for case-detection purposes.
		static bool IsCaseConversion(ISqlExpression expr, string caseFunctionName)
		{
			while (true)
			{
				switch (expr)
				{
					case SqlNullabilityExpression nullability:
						expr = nullability.SqlExpression;
						break;
					case SqlCastExpression cast when cast.SystemType.ToUnderlying() == typeof(string):
						expr = cast.Expression;
						break;
					case SqlFunction { Parameters.Length: 1 } func:
						return string.Equals(func.Name, caseFunctionName, StringComparison.Ordinal);
					default:
						return false;
				}
			}
		}

		public static bool SameWithoutNullablity(ISqlExpression expr1, ISqlExpression expr2)
		{
			if (ReferenceEquals(expr1, expr2))
				return true;

			if (ReferenceEquals(UnwrapNullablity(expr1), UnwrapNullablity(expr2)))
				return true;

			return false;
		}

		public static bool HasElement(this IQueryElement root, IQueryElement element)
		{
			return null != root.Find(element, static (tf, e) => ReferenceEquals(tf, e));
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static bool AnyElement(this IQueryElement root, Func<IQueryElement, bool> predicate)
		{
			return null != root.Find(predicate);
		}

		public static bool HasQueryParameter(this IQueryElement root)
		{
			return root.AnyElement(static e =>
			{
				if (e.ElementType == QueryElementType.SqlParameter)
				{
					var param = (SqlParameter)e;
					return param.IsQueryParameter;
				}

				return false;
			});
		}

		public static bool HasParameter(this IQueryElement root)
		{
			return root.AnyElement(static e =>
			{
				if (e.ElementType == QueryElementType.SqlParameter)
				{
					return true;
				}

				return false;
			});
		}

		public static TElement MarkAsNonQueryParameters<TElement>(TElement root)
		where TElement : class, IQueryElement
		{
			var newElement = root.Convert(1, static (_, e) =>
			{
				if (e.ElementType == QueryElementType.SqlParameter)
				{
					var param = (SqlParameter)e;
					return param.WithIsQueryParameter(false);
				}

				return e;
			});

			return (TElement)newElement;
		}

		public static bool? GetBoolValue(IQueryElement element, EvaluationContext evaluationContext)
		{
			if (element.TryEvaluateExpression(evaluationContext, out var value))
				return value as bool?;

			return null;
		}

		internal static void EnsureFindTables(this SqlStatement statement)
		{
			statement.Visit(statement, static (statement, e) =>
			{
				if (e is SqlField f)
				{
					var ts = statement.SelectQuery?.GetTableSource(f.Table!) ?? statement.GetTableSource(f.Table!, out _);

					if (ts == null && f != f.Table!.All)
						throw new LinqToDBException($"Table '{f.Table}' not found.");
				}
				else if (e is SqlCteTableField ctf && ctf.Table != null)
				{
					var ts = statement.SelectQuery?.GetTableSource(ctf.Table) ?? statement.GetTableSource(ctf.Table, out _);

					if (ts == null)
						throw new LinqToDBException($"Table '{ctf.Table}' not found.");
				}
			});
		}

		internal static void EnsureFindTables(this SelectQuery select)
		{
			select.Visit(select, static (query, e) =>
			{
				if (e is SqlField f)
				{
					var ts = query.GetTableSource(f.Table!);

					if (ts == null && f != f.Table!.All)
						throw new LinqToDBException($"Table '{f.Table}' not found.");
				}
				else if (e is SqlCteTableField ctf && ctf.Table != null)
				{
					var ts = query.GetTableSource(ctf.Table);

					if (ts == null)
						throw new LinqToDBException($"Table '{ctf.Table}' not found.");
				}
			});
		}

		public static void CollectParametersAndValues(IQueryElement root, ICollection<SqlParameter> parameters, ICollection<SqlValue> values)
		{
			root.VisitAll(x =>
			{
				if (x is SqlParameter { AccessorId: not null } p)
					parameters.Add(p);
				else if (x is SqlValue v)
					values.Add(v);
			});
		}

		/// <summary>
		/// Merges predicates from <paramref name="child"/> and <paramref name="parent"/> into new or <paramref name="parent"/> condition and return result.
		/// </summary>
		internal static SqlSearchCondition MergeConditions(SqlSearchCondition parent, SqlSearchCondition child)
		{
			if (parent.IsAnd)
			{
				if (child.IsAnd)
					parent.Predicates.InsertRange(0, child.Predicates);
				else
					parent.Predicates.Insert(0, new SqlSearchCondition(true, canBeUnknown: null, child.Predicates));

				return parent;
			}
			else
			{
				if (child.IsAnd)
					return new SqlSearchCondition(false, canBeUnknown: null, [.. child.Predicates, parent]);
				else
					return new SqlSearchCondition(false, canBeUnknown: null, child, parent);
			}
		}

		/// <summary>
		/// Returns <see langword="true"/> if expression typed by predicate (returns SQL BOOLEAN-typed value).
		/// </summary>
		public static bool IsBoolean(ISqlExpression expr, bool includeFields = false)
		{
			expr = UnwrapNullablity(expr);

			if (expr is ISqlPredicate)
				return true;

			if (expr is SqlCaseExpression caseExpr)
			{
				foreach (var cs in caseExpr.Cases)
				{
					if (IsBoolean(cs.ResultExpression))
						return true;
				}

				if (caseExpr.ElseExpression != null && IsBoolean(caseExpr.ElseExpression))
					return true;
			}

			if (expr is SqlConditionExpression condExpr
				&& (IsBoolean(condExpr.TrueValue) || IsBoolean(condExpr.FalseValue)))
			{
				return true;
			}

			if (includeFields && expr is SqlField or SqlCteTableField or SqlColumn)
				return true;

			return false;
		}

		public static bool HasCteClauseReference(IQueryElement element, CteClause? clause)
		{
			if (clause == null)
				return false;
			return null != element.Find(clause, static (c, e) => e.ElementType == QueryElementType.SqlCteTable && ((SqlCteTable)e).Cte == c);
		}

		public static bool IsLimitedToOneRecord(SqlJoinedTable joinedTable)
		{
			if (joinedTable.IsSubqueryExpression || joinedTable.Cardinality.HasFlag(SourceCardinality.One))
				return true;

			if (joinedTable.Table.Source is SelectQuery subQuery)
			{
				if (IsLimitedToOneRecord(subQuery))
					return true;
			}

			if (joinedTable.Condition is { IsTrue: false, IsAnd: true })
			{
				var keys = new List<IList<ISqlExpression>>();
				CollectUniqueKeys(joinedTable.Table, keys);

				var joinedSource = joinedTable.Table.Source;

				if (keys.Count > 0)
				{
					var equalityKeys = new List<ISqlExpression>();
					foreach (var predicate in joinedTable.Condition.Predicates)
					{
						if (predicate is SqlPredicate.ExprExpr { Operator: SqlPredicate.Operator.Equal } exprExpr)
						{
							var leftSource  = ExtractSqlSource(exprExpr.Expr1);
							var rightSource = ExtractSqlSource(exprExpr.Expr2);

							if (leftSource == joinedSource && rightSource != joinedSource)
								equalityKeys.Add(exprExpr.Expr1);
							else if (rightSource == joinedSource && leftSource != joinedSource)
								equalityKeys.Add(exprExpr.Expr2);
						}
					}

					foreach (var key in keys)
					{
						if (key.All(equalityKeys.Contains))
							return true;
					}
				}
			}

			return false;
		}

		public static bool IsLimitedToOneRecord(SelectQuery query)
		{
			// every branch of a set operation contributes rows, whatever limits the first branch
			if (query.HasSetOperators)
			{
				return false;
			}

			if (query.HasNoTables)
			{
				return true;
			}

			if (query is { Select.TakeValue: SqlValue { Value: 1 } })
			{
				return true;
			}

			if (!query.HasGroupBy && IsAggregationQuery(query))
			{
				return true;
			}

			if (query is { From.Tables: [{ Source: SelectQuery subQuery }] })
			{
				return IsLimitedToOneRecord(subQuery);
			}

			return false;
		}

		/// <summary>
		/// Returns true, if type represents signed integer type.
		/// </summary>
		internal static bool IsSignedType(this DbDataType type)
		{
			return type.DataType.IsSignedType();
		}

		/// <summary>
		/// Returns true, if type represents signed integer type.
		/// </summary>
		internal static bool IsUnsignedType(this DbDataType type)
		{
			return type.DataType.IsUnsignedType();
		}

		/// <summary>
		/// Converts signed numeric type to unsigned type.
		/// </summary>
		internal static DbDataType ToUnsigned(this DbDataType type)
		{
			var newType = type.DataType switch
			{
				DataType.SByte => DataType.Byte,
				DataType.Int16 => DataType.UInt16,
				DataType.Int32 => DataType.UInt32,
				DataType.Int64 => DataType.UInt64,
				DataType.Int128 => DataType.UInt128,
				DataType.Int256 => DataType.UInt256,
				_ => throw new InvalidOperationException($"Unsigned DB type expected: {type}"),
			};

			return type.WithDataType(newType);
		}

		/// <summary>
		/// Returns true, if type represents text/string database type.
		/// </summary>
		internal static bool IsTextType(this DbDataType type)
		{
			// TODO: such information should be moved to type system in future probably
			// and if needed handle type names too
			return type.DataType.IsTextType();
		}

		/// <summary>
		/// Returns true, if type represents text/string database type.
		/// </summary>
		internal static bool IsTextType(this DataType type)
		{
			return type is DataType.Char
				or DataType.VarChar
				or DataType.Text
				or DataType.NChar
				or DataType.NVarChar
				or DataType.NText
				;
		}

		/// <summary>
		/// Returns true, if type represents signed integer type.
		/// </summary>
		internal static bool IsSignedType(this DataType type)
		{
			return type is DataType.SByte
				or DataType.Int16
				or DataType.Int32
				or DataType.Int64
				or DataType.Int128
				or DataType.Int256
				;
		}

		/// <summary>
		/// Returns true, if type represents unsigned integer type.
		/// </summary>
		internal static bool IsUnsignedType(this DataType type)
		{
			return type is DataType.Byte
				or DataType.UInt16
				or DataType.UInt32
				or DataType.UInt64
				or DataType.UInt128
				or DataType.UInt256
				;
		}
	}
}
