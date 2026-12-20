using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using JetBrains.Annotations;

using LinqToDB.Internal.Linq;
using LinqToDB.Internal.Linq.Builder;
using LinqToDB.Internal.Reflection;
using LinqToDB.Mapping;

namespace LinqToDB
{
	public static partial class LinqExtensions
	{
		/// <summary>
		/// Projects <paramref name="staticSelector"/> and one column per entry of <paramref name="keys"/>, each named by its
		/// key's invariant string form. See
		/// <see cref="SelectDynamic{TSource,TKey,TCell,TResult}(IQueryable{TSource},Expression{Func{TSource,TResult}},IEnumerable{TKey},Expression{Func{TSource,TKey,TCell}},Func{TKey,string})"/>.
		/// </summary>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <typeparam name="TKey">Type of the runtime keys driving the column set.</typeparam>
		/// <typeparam name="TCell">Type of a generated column's value.</typeparam>
		/// <typeparam name="TResult">Result record type; must have a dynamic column setter.</typeparam>
		/// <param name="source">Source query.</param>
		/// <param name="staticSelector">Projection for the statically known members of <typeparamref name="TResult"/>.</param>
		/// <param name="keys">The runtime key set. One output column is generated per key.</param>
		/// <param name="valueTemplate">Per-column value expression, parameterized by the key.</param>
		/// <returns>Query producing <typeparamref name="TResult"/> with one dynamic column per key.</returns>
		// Two overloads rather than an optional name selector: C# before 14 rejects an optional argument in an expression tree (CS0854).
		[Pure, LinqTunnel]
		public static IQueryable<TResult> SelectDynamic<TSource, TKey, TCell, TResult>(
			this            IQueryable<TSource>                    source,
			[InstantHandle] Expression<Func<TSource, TResult>>     staticSelector,
			[InstantHandle] IEnumerable<TKey>                      keys,
			[InstantHandle] Expression<Func<TSource, TKey, TCell>> valueTemplate)
			=> SelectDynamic(source, staticSelector, keys, valueTemplate, null);

		/// <summary>
		/// Projects <paramref name="staticSelector"/> and, in addition, one column per entry of
		/// <paramref name="keys"/> into <typeparamref name="TResult"/>'s dynamic column store. The column set is therefore decided at run
		/// time, while every expression stays statically typed:
		/// <paramref name="valueTemplate"/> is instantiated once per key, with its key parameter replaced by that
		/// key's value.
		/// </summary>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <typeparam name="TKey">Type of the runtime keys driving the column set.</typeparam>
		/// <typeparam name="TCell">Type of a generated column's value.</typeparam>
		/// <typeparam name="TResult">
		/// Result record type; must have a dynamic column setter: a <see cref="DynamicColumnsStoreAttribute"/> member, or a setter
		/// configured through <see cref="DynamicColumnAccessorAttribute"/> or the fluent <c>DynamicPropertyAccessors</c> mapping.
		/// </typeparam>
		/// <param name="source">Source query.</param>
		/// <param name="staticSelector">Projection for the statically known members of <typeparamref name="TResult"/>.</param>
		/// <param name="keys">
		/// The runtime key set. One output column is generated per key.
		/// Written inside a lambda (a sub-query, a compiled query), the keys must be a collection, such as an array, a list or
		/// a set: a query or a deferred sequence (<c>q.AsEnumerable().Select(...)</c>) is refused, and so are keys that read
		/// the outer query's row.
		/// </param>
		/// <param name="valueTemplate">Per-column value expression, parameterized by the key.</param>
		/// <param name="nameSelector">
		/// Maps a key to the store key of the generated column; <see langword="null"/> uses the invariant string form of the key.
		/// Evaluated once per key.
		/// </param>
		/// <returns>Query producing <typeparamref name="TResult"/> with one dynamic column per key.</returns>
		/// <remarks>
		/// <para>
		/// The keys and the names are read once, when <c>SelectDynamic</c> is called. Written inside a lambda of another query,
		/// the call is part of that query, and they are read each time it runs, except in a compiled query (see below).
		/// </para>
		/// <para>
		/// When the branches of a set operation (<c>Concat</c>, <c>Union</c>, ...) select different key sets, every row
		/// carries the union of the sets: a cell its branch did not select is materialized as <c>default(TCell)</c>, not left
		/// out of the store. Use a nullable <typeparamref name="TCell"/> to tell such a cell (<see langword="null"/>) from a
		/// selected value.
		/// </para>
		/// <para>
		/// Branches that put cells of different types under one name are read a branch at a time by <c>Concat</c>, and refused
		/// by <c>Union</c> and <c>Intersect</c>. <c>Except</c> returns the first branch's rows, with that branch's cell type. A
		/// type and its nullable form are not different types here: the branches share one nullable column.
		/// </para>
		/// <para>
		/// In a compiled query, pass <paramref name="keys"/> and whatever <paramref name="nameSelector"/> reads as parameters
		/// of the compiled delegate. They are read when the query is built for the values of those parameters, not on every
		/// call, so a captured variable and a static field or property that can be assigned are refused. What a
		/// <see langword="readonly"/> field, a property without a setter or a static method returns is accepted and must not
		/// change. A parameter that is not itself the key collection is matched by instance: after a change inside it
		/// (<c>s.Keys</c>, what a delegate captures), the first call's column set is reused. The two lambdas,
		/// <paramref name="staticSelector"/> and <paramref name="valueTemplate"/>, cannot be parameters.
		/// </para>
		/// </remarks>
		[Pure, LinqTunnel]
		public static IQueryable<TResult> SelectDynamic<TSource, TKey, TCell, TResult>(
			this            IQueryable<TSource>                    source,
			[InstantHandle] Expression<Func<TSource, TResult>>     staticSelector,
			[InstantHandle] IEnumerable<TKey>                      keys,
			[InstantHandle] Expression<Func<TSource, TKey, TCell>> valueTemplate,
			[InstantHandle] Func<TKey, string>?                    nameSelector)
		{
			ArgumentNullException.ThrowIfNull(source);
			ArgumentNullException.ThrowIfNull(staticSelector);
			ArgumentNullException.ThrowIfNull(keys);
			ArgumentNullException.ThrowIfNull(valueTemplate);

			var currentSource = source.ProcessIQueryable();

			// Another LINQ provider has no setter to call for a dynamic column.
			_ = currentSource.GetLinqToDBSource();

			// A misdeclared result type fails here, at the call, rather than when the query is built.
			if (Internals.GetDataContext(currentSource) is { } dataContext)
				SelectDynamicExpander.EnsureDynamicColumnSetter(dataContext.MappingSchema, typeof(TResult));

			var selector = SelectDynamicExpander.BuildSelector(staticSelector, keys as TKey[] ?? keys.ToArray(), valueTemplate, nameSelector);

			return currentSource.Provider.CreateQuery<TResult>(Expression.Call(
				null,
				Methods.Queryable.Select.MakeGenericMethod(typeof(TSource), typeof(TResult)),
				currentSource.Expression,
				Expression.Quote(selector)));
		}
	}
}
