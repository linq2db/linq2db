using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using JetBrains.Annotations;

using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Linq;
using LinqToDB.Linq;
using LinqToDB.Mapping;

namespace LinqToDB
{
	public static partial class LinqExtensions
	{
		/// <summary>
		/// Rotates a fixed set of columns into rows, producing one output row per (source-row, column).
		/// Lowered to a <c>UNION ALL</c> derived table on every provider. NULL value cells are excluded; use the
		/// <see cref="Unpivot{TSource,TValue,TResult}(IQueryable{TSource},UnpivotNulls,Expression{Func{TSource,string,TValue,TResult}},Expression{Func{TSource,TValue}},Expression{Func{TSource,TValue}}[])"/>
		/// overload to keep them.
		/// </summary>
		/// <typeparam name="TSource">Source table record type.</typeparam>
		/// <typeparam name="TValue">Common type of the unpivoted columns.</typeparam>
		/// <typeparam name="TResult">Result record type.</typeparam>
		/// <param name="source">Source query.</param>
		/// <param name="resultSelector">Projection over the source row, the unpivoted column's name, and its value. The name is the column's mapped name; a column the mapping does not carry - a member of a projected object, a pivot cell - is named by its member or cell name, or by its member path (<c>Total.Y2000</c>) when another unpivoted column would read the same name.</param>
		/// <param name="column">First column to unpivot (at least one is required).</param>
		/// <param name="columns">Additional columns to unpivot.</param>
		/// <returns>Query producing one row per (source-row, unpivoted column).</returns>
		[Pure, LinqTunnel]
		public static IQueryable<TResult> Unpivot<TSource, TValue, TResult>(
			this            IQueryable<TSource>                                source,
			[InstantHandle] Expression<Func<TSource, string, TValue, TResult>> resultSelector,
			[InstantHandle] Expression<Func<TSource, TValue>>                  column,
			[InstantHandle] params Expression<Func<TSource, TValue>>[]         columns)
		{
			return Unpivot(source, UnpivotNulls.ExcludeNulls, resultSelector, column, columns);
		}

		/// <summary>
		/// Rotates a fixed set of columns into rows, producing one output row per (source-row, column), with
		/// explicit control over NULL value cells.
		/// </summary>
		/// <typeparam name="TSource">Source table record type.</typeparam>
		/// <typeparam name="TValue">Common type of the unpivoted columns.</typeparam>
		/// <typeparam name="TResult">Result record type.</typeparam>
		/// <param name="source">Source query.</param>
		/// <param name="nulls">Whether rows with a NULL value cell are excluded (default) or kept.</param>
		/// <param name="resultSelector">Projection over the source row, the unpivoted column's name, and its value. The name is the column's mapped name; a column the mapping does not carry - a member of a projected object, a pivot cell - is named by its member or cell name, or by its member path (<c>Total.Y2000</c>) when another unpivoted column would read the same name.</param>
		/// <param name="column">First column to unpivot (at least one is required).</param>
		/// <param name="columns">Additional columns to unpivot.</param>
		/// <returns>Query producing one row per (source-row, unpivoted column).</returns>
		[Pure, LinqTunnel]
		public static IQueryable<TResult> Unpivot<TSource, TValue, TResult>(
			this                IQueryable<TSource>                                source,
			[SqlQueryDependent] UnpivotNulls                                       nulls,
			[InstantHandle]     Expression<Func<TSource, string, TValue, TResult>> resultSelector,
			[InstantHandle]     Expression<Func<TSource, TValue>>                  column,
			[InstantHandle]     params Expression<Func<TSource, TValue>>[]         columns)
		{
			ArgumentNullException.ThrowIfNull(source);
			ArgumentNullException.ThrowIfNull(resultSelector);
			ArgumentNullException.ThrowIfNull(column);
			ArgumentNullException.ThrowIfNull(columns);

			var currentSource = source.ProcessIQueryable();

			var columnsArray = Expression.NewArrayInit(
				typeof(Expression<Func<TSource, TValue>>),
				columns.Select(static c => (Expression)Expression.Quote(c)));

			var expr = Expression.Call(
				null,
				MethodHelper.GetMethodInfo(Unpivot, source, nulls, resultSelector, column, columns),
				currentSource.Expression,
				Expression.Constant(nulls),
				Expression.Quote(resultSelector),
				Expression.Quote(column),
				columnsArray);

			return currentSource.Provider.CreateQuery<TResult>(expr);
		}

		/// <summary>
		/// Rotates a set of columns named at query-build time into rows, so the column set can be runtime data
		/// rather than a list of member selectors. Equivalent to the selector overload with one
		/// <see cref="Sql.Property{T}(object,string)"/> selector per name.
		/// </summary>
		/// <remarks>
		/// <typeparamref name="TValue"/> has nothing to be inferred from here, so write the result selector's
		/// parameters explicitly: <c>(Sales row, string name, decimal? amount) =&gt; …</c>.
		/// </remarks>
		/// <typeparam name="TSource">Source table record type.</typeparam>
		/// <typeparam name="TValue">Common type of the unpivoted columns.</typeparam>
		/// <typeparam name="TResult">Result record type.</typeparam>
		/// <param name="source">Source query.</param>
		/// <param name="resultSelector">Projection over the source row, the unpivoted column's name, and its value.</param>
		/// <param name="columnNames">Names of the columns to unpivot; at least one is required.</param>
		/// <returns>Query producing one row per (source-row, unpivoted column).</returns>
		[Pure, LinqTunnel]
		public static IQueryable<TResult> Unpivot<TSource, TValue, TResult>(
			this                IQueryable<TSource>                                source,
			[InstantHandle]     Expression<Func<TSource, string, TValue, TResult>> resultSelector,
			[SqlQueryDependent] params string[]                                    columnNames)
			=> Unpivot(source, UnpivotNulls.ExcludeNulls, resultSelector, columnNames);

		/// <summary>
		/// Rotates a set of columns named at query-build time into rows, with explicit control over NULL value
		/// cells. See
		/// <see cref="Unpivot{TSource,TValue,TResult}(IQueryable{TSource},Expression{Func{TSource,string,TValue,TResult}},string[])"/>.
		/// </summary>
		/// <typeparam name="TSource">Source table record type.</typeparam>
		/// <typeparam name="TValue">Common type of the unpivoted columns.</typeparam>
		/// <typeparam name="TResult">Result record type.</typeparam>
		/// <param name="source">Source query.</param>
		/// <param name="nulls">Whether rows with a NULL value cell are excluded (default) or kept.</param>
		/// <param name="resultSelector">Projection over the source row, the unpivoted column's name, and its value.</param>
		/// <param name="columnNames">Names of the columns to unpivot; at least one is required.</param>
		/// <returns>Query producing one row per (source-row, unpivoted column).</returns>
		[Pure, LinqTunnel]
		public static IQueryable<TResult> Unpivot<TSource, TValue, TResult>(
			this                IQueryable<TSource>                                source,
			[SqlQueryDependent] UnpivotNulls                                       nulls,
			[InstantHandle]     Expression<Func<TSource, string, TValue, TResult>> resultSelector,
			[SqlQueryDependent] params string[]                                    columnNames)
		{
			ArgumentNullException.ThrowIfNull(source);
			ArgumentNullException.ThrowIfNull(resultSelector);
			ArgumentNullException.ThrowIfNull(columnNames);

			if (columnNames.Length == 0)
				throw new ArgumentException(ErrorHelper.Pivot.Error_UnpivotNeedsColumn, nameof(columnNames));

			var property  = _sqlPropertyMethodInfo.MakeGenericMethod(typeof(TValue));
			var selectors = new Expression<Func<TSource, TValue>>[columnNames.Length];

			for (var i = 0; i < columnNames.Length; i++)
			{
				if (string.IsNullOrEmpty(columnNames[i]))
					throw new ArgumentException(string.Format(CultureInfo.InvariantCulture, ErrorHelper.Pivot.Error_UnpivotEmptyColumnName, i), nameof(columnNames));

				var row = Expression.Parameter(typeof(TSource), "row");

				selectors[i] = Expression.Lambda<Func<TSource, TValue>>(
					Expression.Call(property, row, Expression.Constant(columnNames[i])),
					row);
			}

			// Called directly, the names reach the query as constants inside quoted lambdas, which the cache compares
			// structurally. Written inline in a query, this method never runs; [SqlQueryDependent] keys the names there.
			return Unpivot(source, nulls, resultSelector, selectors[0], selectors.Skip(1).ToArray());
		}

		static readonly MethodInfo _sqlPropertyMethodInfo = typeof(Sql)
			.GetMethods(BindingFlags.Static | BindingFlags.Public)
			.Single(m => string.Equals(m.Name, nameof(Sql.Property), StringComparison.Ordinal) && m.IsGenericMethodDefinition);

		/// <summary>
		/// Multi-value UNPIVOT (two value columns per group): rotates named groups of two columns into rows.
		/// Each group contributes one output row per source row carrying the group's name and the two column
		/// values. Lowered to a portable <c>UNION ALL</c> derived table on every provider. A group whose values
		/// are all NULL is excluded; use the overload taking <see cref="UnpivotNulls"/> to keep it.
		/// </summary>
		/// <typeparam name="TSource">Source table record type.</typeparam>
		/// <typeparam name="TValue">Common type of the unpivoted columns.</typeparam>
		/// <typeparam name="TResult">Result record type.</typeparam>
		/// <param name="source">Source query.</param>
		/// <param name="resultSelector">Projection over the source row, the group name, and the two column values.</param>
		/// <param name="groups">The named column groups; each contributes one output row per source row.</param>
		/// <returns>Query producing one row per (source row, column group).</returns>
		[Pure, LinqTunnel]
		public static IQueryable<TResult> Unpivot<TSource, TValue, TResult>(
			this            IQueryable<TSource>                                        source,
			[InstantHandle] Expression<Func<TSource, string, TValue, TValue, TResult>> resultSelector,
			[InstantHandle] params (string name, Expression<Func<TSource, TValue>> column1, Expression<Func<TSource, TValue>> column2)[] groups)
			=> Unpivot(source, UnpivotNulls.ExcludeNulls, resultSelector, groups);

		/// <summary>
		/// Multi-value UNPIVOT (two value columns per group), with explicit control over groups whose values are
		/// all NULL.
		/// </summary>
		/// <typeparam name="TSource">Source table record type.</typeparam>
		/// <typeparam name="TValue">Common type of the unpivoted columns.</typeparam>
		/// <typeparam name="TResult">Result record type.</typeparam>
		/// <param name="source">Source query.</param>
		/// <param name="nulls">Whether a group whose values are all NULL is excluded (default) or kept. A group with at least one non-NULL value is always kept.</param>
		/// <param name="resultSelector">Projection over the source row, the group name, and the two column values.</param>
		/// <param name="groups">The named column groups; each contributes one output row per source row.</param>
		/// <returns>Query producing one row per (source row, column group).</returns>
		[Pure, LinqTunnel]
		public static IQueryable<TResult> Unpivot<TSource, TValue, TResult>(
			this                IQueryable<TSource>                                        source,
			[SqlQueryDependent] UnpivotNulls                                               nulls,
			[InstantHandle]     Expression<Func<TSource, string, TValue, TValue, TResult>> resultSelector,
			[InstantHandle]     params (string name, Expression<Func<TSource, TValue>> column1, Expression<Func<TSource, TValue>> column2)[] groups)
		{
			ArgumentNullException.ThrowIfNull(source);
			ArgumentNullException.ThrowIfNull(resultSelector);
			ArgumentNullException.ThrowIfNull(groups);

			return BuildMultiValueUnpivot<TSource, TValue, TResult>(source, nulls, resultSelector,
				groups.Select(static g => (g.name, new LambdaExpression[] { g.column1, g.column2 })).ToArray());
		}

		/// <summary>
		/// Multi-value UNPIVOT (three value columns per group): rotates named groups of three columns into rows.
		/// Lowered to a portable <c>UNION ALL</c> derived table on every provider. A group whose values are all
		/// NULL is excluded; use the overload taking <see cref="UnpivotNulls"/> to keep it.
		/// </summary>
		/// <typeparam name="TSource">Source table record type.</typeparam>
		/// <typeparam name="TValue">Common type of the unpivoted columns.</typeparam>
		/// <typeparam name="TResult">Result record type.</typeparam>
		/// <param name="source">Source query.</param>
		/// <param name="resultSelector">Projection over the source row, the group name, and the three column values.</param>
		/// <param name="groups">The named column groups; each contributes one output row per source row.</param>
		/// <returns>Query producing one row per (source row, column group).</returns>
		[Pure, LinqTunnel]
		public static IQueryable<TResult> Unpivot<TSource, TValue, TResult>(
			this            IQueryable<TSource>                                                source,
			[InstantHandle] Expression<Func<TSource, string, TValue, TValue, TValue, TResult>> resultSelector,
			[InstantHandle] params (string name, Expression<Func<TSource, TValue>> column1, Expression<Func<TSource, TValue>> column2, Expression<Func<TSource, TValue>> column3)[] groups)
			=> Unpivot(source, UnpivotNulls.ExcludeNulls, resultSelector, groups);

		/// <summary>
		/// Multi-value UNPIVOT (three value columns per group), with explicit control over groups whose values
		/// are all NULL.
		/// </summary>
		/// <typeparam name="TSource">Source table record type.</typeparam>
		/// <typeparam name="TValue">Common type of the unpivoted columns.</typeparam>
		/// <typeparam name="TResult">Result record type.</typeparam>
		/// <param name="source">Source query.</param>
		/// <param name="nulls">Whether a group whose values are all NULL is excluded (default) or kept. A group with at least one non-NULL value is always kept.</param>
		/// <param name="resultSelector">Projection over the source row, the group name, and the three column values.</param>
		/// <param name="groups">The named column groups; each contributes one output row per source row.</param>
		/// <returns>Query producing one row per (source row, column group).</returns>
		[Pure, LinqTunnel]
		public static IQueryable<TResult> Unpivot<TSource, TValue, TResult>(
			this                IQueryable<TSource>                                                source,
			[SqlQueryDependent] UnpivotNulls                                                       nulls,
			[InstantHandle]     Expression<Func<TSource, string, TValue, TValue, TValue, TResult>> resultSelector,
			[InstantHandle]     params (string name, Expression<Func<TSource, TValue>> column1, Expression<Func<TSource, TValue>> column2, Expression<Func<TSource, TValue>> column3)[] groups)
		{
			ArgumentNullException.ThrowIfNull(source);
			ArgumentNullException.ThrowIfNull(resultSelector);
			ArgumentNullException.ThrowIfNull(groups);

			return BuildMultiValueUnpivot<TSource, TValue, TResult>(source, nulls, resultSelector,
				groups.Select(static g => (g.name, new LambdaExpression[] { g.column1, g.column2, g.column3 })).ToArray());
		}

		static readonly MethodInfo _unpivotMultiMethodInfo =
			typeof(LinqExtensions).GetMethod(nameof(UnpivotMulti), BindingFlags.Static | BindingFlags.NonPublic)!;

		// Emits the UnpivotMulti marker call; UnpivotBuilder rewrites it to a UNION ALL derived table.
		//
		// The groups are split into a name array and a flat, quoted column array rather than passed as one
		// constant: a constant holding an array is compared by reference in the query cache, so a single
		// constant would miss on every execution. Quoted lambdas compare structurally and the names are
		// query-dependent, so both halves take part in the cache key.
		static IQueryable<TResult> BuildMultiValueUnpivot<TSource, TValue, TResult>(
			IQueryable<TSource>                         source,
			UnpivotNulls                                nulls,
			LambdaExpression                            resultSelector,
			(string name, LambdaExpression[] columns)[] groups)
		{
			if (groups.Length == 0)
				throw new ArgumentException(ErrorHelper.Pivot.Error_UnpivotNeedsColumnGroup, nameof(groups));

			for (var i = 0; i < groups.Length; i++)
			{
				if (string.IsNullOrEmpty(groups[i].name))
					throw new ArgumentException(string.Format(CultureInfo.InvariantCulture, ErrorHelper.Pivot.Error_UnpivotEmptyGroupName, i), nameof(groups));

				if (Array.Exists(groups[i].columns, static c => c == null))
					throw new ArgumentException(string.Format(CultureInfo.InvariantCulture, ErrorHelper.Pivot.Error_UnpivotNullGroupColumn, groups[i].name), nameof(groups));
			}

			var currentSource = source.ProcessIQueryable();

			var names   = groups.Select(static g => g.name).ToArray();
			var columns = groups.SelectMany(static g => g.columns).Select(static c => (Expression)Expression.Quote(c));

			var expr = Expression.Call(
				null,
				_unpivotMultiMethodInfo.MakeGenericMethod(typeof(TSource), typeof(TValue), typeof(TResult)),
				currentSource.Expression,
				Expression.Constant(nulls),
				Expression.Quote(resultSelector),
				Expression.Constant(names),
				Expression.NewArrayInit(typeof(Expression<Func<TSource, TValue>>), columns));

			return currentSource.Provider.CreateQuery<TResult>(expr);
		}

		// Query marker for multi-value UNPIVOT — never executed; recognized by UnpivotBuilder.
		// Columns are flattened group-major; the group size is the result selector's arity minus two.
		internal static IQueryable<TResult> UnpivotMulti<TSource, TValue, TResult>(
			IQueryable<TSource>                 source,
			UnpivotNulls                        nulls,
			LambdaExpression                    resultSelector,
			[SqlQueryDependent] string[]        names,
			Expression<Func<TSource, TValue>>[] columns)
			=> throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture, ErrorHelper.Error_QueryMarkerInvoked, nameof(UnpivotMulti)));
	}
}
