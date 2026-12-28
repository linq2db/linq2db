using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using JetBrains.Annotations;

using LinqToDB.Internal.Linq;
using LinqToDB.Internal.Reflection;
using LinqToDB.Mapping;

namespace LinqToDB.Tools.Linq
{
	/// <summary>
	/// LINQ extensions for queries shaped by request data: optional filters, a requested subset of the projection's
	/// members and a requested sort order over them. Each method can be used on its own.
	/// </summary>
	/// <remarks>
	/// Methods that take client input (<c>columns</c>, <c>order</c>) report invalid input with an
	/// <see cref="ArgumentException"/> whose <see cref="ArgumentException.ParamName"/> is <c>"columns"</c> or
	/// <c>"order"</c>; the message names the position of the item, never its text (for a path in <c>order</c>, it
	/// also names the segment and the model members matched before it). An <see cref="ArgumentException"/>
	/// with any other parameter name is a programming error.
	/// </remarks>
	public static class ToolsLinqExtensions
	{
		// Limits on client input. They bound the size of the query a single request can produce.
		const int MaxColumns      = 256;
		const int MaxOrderColumns = 8;
		const int MaxNameLength   = 256;
		const int MaxPathSegments = 4;

		/// <summary>
		/// Filters a sequence by <paramref name="predicate"/> only when <paramref name="condition"/> is <see langword="true"/>.
		/// </summary>
		/// <typeparam name="T">Element type.</typeparam>
		/// <param name="source">Source query.</param>
		/// <param name="condition">When <see langword="false"/>, <paramref name="source"/> is returned unchanged
		/// and <paramref name="predicate"/> does not become part of the query.</param>
		/// <param name="predicate">Filter applied when <paramref name="condition"/> is <see langword="true"/>.</param>
		/// <returns>Filtered or unchanged query.</returns>
		/// <remarks>
		/// Projects that also import another <c>WhereIf</c> with the same signature (for example ABP, which declares it in
		/// <c>System.Linq</c>) get an ambiguous call error. Put <c>using LinqToDB.Tools.Linq;</c> inside the file's
		/// namespace declaration, or call <c>ToolsLinqExtensions.WhereIf(...)</c> explicitly.
		/// </remarks>
		[Pure]
		public static IQueryable<T> WhereIf<T>(this IQueryable<T> source, bool condition, Expression<Func<T,bool>> predicate)
		{
			ArgumentNullException.ThrowIfNull(source);
			ArgumentNullException.ThrowIfNull(predicate);

			return condition ? source.Where(predicate) : source;
		}

		/// <summary>
		/// Projects each element like <see cref="Queryable.Select{TSource, TResult}(IQueryable{TSource}, Expression{Func{TSource, TResult}})"/>,
		/// keeping only the members of <paramref name="projection"/> named in <paramref name="columns"/>.
		/// Columns, joins and subqueries needed only by the other members are not part of the generated SQL.
		/// </summary>
		/// <typeparam name="T">Source element type.</typeparam>
		/// <typeparam name="TResult">Projection type.</typeparam>
		/// <param name="source">Source query.</param>
		/// <param name="projection">
		/// Projection whose members are the columns a client may request. When <paramref name="columns"/> names any
		/// member, its body must be an object initializer with a parameterless constructor
		/// (<c>new Dto { A = ..., B = ... }</c>) or an anonymous type (<c>new { o.A, o.B }</c>). A member is kept or
		/// dropped whole, whatever its value is.
		/// </param>
		/// <param name="columns">
		/// Names of the members to keep. Names are the member names of <paramref name="projection"/> (the properties of
		/// the result type), not database column names. Names are matched case-sensitively (ordinal): <c>total</c> does
		/// not match <c>Total</c>; to match them otherwise, use the overload that takes a comparer. <see langword="null"/>
		/// or empty keeps the whole projection and returns <c>source.Select(projection)</c> without checking its form.
		/// Duplicates are ignored, and members keep their order in <paramref name="projection"/>.
		/// </param>
		/// <returns>Query that returns <typeparamref name="TResult"/> with only the requested members set.</returns>
		/// <remarks>
		/// <para>
		/// A member that is not requested is not assigned (class) or is set to <see langword="default"/> (anonymous type).
		/// After <c>SelectColumns</c>, refer only to requested members. linq2db cannot translate a query that uses an
		/// unassigned class member; an unrequested member of an anonymous type equals <see langword="default"/>, so a
		/// filter or sort on it silently gives a wrong result. This includes the <c>thenBy</c> key of
		/// <see cref="OrderByColumns{T, TKey}(IQueryable{T}, IEnumerable{OrderByColumn}?, Expression{Func{T, TKey}}, bool)"/>:
		/// add the row key to a non-empty <paramref name="columns"/> list. Filter by members that may not be requested
		/// before <c>SelectColumns</c>, on the source entity.
		/// </para>
		/// <para>
		/// Every distinct set of columns is a separate compiled query. All sets of one query share one query cache
		/// bucket, which holds at most 16 compiled queries (the bucket capacity of linq2db's query cache). With more
		/// than 16 sets in active use, cached queries are evicted and requests recompile even when
		/// every set is legitimate. Bound the number of sets clients can produce (for example, offer a few column
		/// presets), and rate-limit requests if clients can vary columns freely.
		/// </para>
		/// </remarks>
		/// <exception cref="ArgumentException">
		/// <paramref name="columns"/> names a member that is not in <paramref name="projection"/>, contains
		/// <see langword="null"/>, or exceeds the size limits (256 names, 256 characters) —
		/// <see cref="ArgumentException.ParamName"/> is <c>"columns"</c>;
		/// or <paramref name="columns"/> names members and the body of <paramref name="projection"/> has an unsupported
		/// form — <see cref="ArgumentException.ParamName"/> is <c>"projection"</c>.
		/// </exception>
		[Pure]
		public static IQueryable<TResult> SelectColumns<T,TResult>(
			this IQueryable<T>          source,
			Expression<Func<T,TResult>> projection,
			IEnumerable<string>?        columns)
		{
			return SelectColumns(source, projection, columns, StringComparer.Ordinal);
		}

		/// <summary>
		/// Projects each element like <see cref="Queryable.Select{TSource, TResult}(IQueryable{TSource}, Expression{Func{TSource, TResult}})"/>,
		/// keeping only the members of <paramref name="projection"/> named in <paramref name="columns"/>, matched by
		/// <paramref name="comparer"/>.
		/// Columns, joins and subqueries needed only by the other members are not part of the generated SQL.
		/// </summary>
		/// <typeparam name="T">Source element type.</typeparam>
		/// <typeparam name="TResult">Projection type.</typeparam>
		/// <param name="source">Source query.</param>
		/// <param name="projection">
		/// Projection whose members are the columns a client may request. When <paramref name="columns"/> names any
		/// member, its body must be an object initializer with a parameterless constructor
		/// (<c>new Dto { A = ..., B = ... }</c>) or an anonymous type (<c>new { o.A, o.B }</c>). A member is kept or
		/// dropped whole, whatever its value is.
		/// </param>
		/// <param name="columns">
		/// Names of the members to keep. Names are the member names of <paramref name="projection"/> (the properties of
		/// the result type), not database column names. <see langword="null"/> or empty keeps the whole projection and
		/// returns <c>source.Select(projection)</c> without checking its form. Duplicates (under
		/// <paramref name="comparer"/>) are ignored, and members keep their order in <paramref name="projection"/>.
		/// </param>
		/// <param name="comparer">
		/// Compares each name with the member names of the projection. Typical arguments are
		/// <see cref="StringComparer.OrdinalIgnoreCase"/> and <see cref="StringComparer.Create(CultureInfo, bool)"/> for a
		/// culture. A name must match exactly one member; a name that matches several (<c>Total</c> and <c>total</c> under
		/// <see cref="StringComparer.OrdinalIgnoreCase"/>) is an error, never resolved to one of them. The reduced
		/// projection is built from the projection's own members, never from the requested text, so names that differ
		/// only as the comparer allows give the same query and share one compiled query.
		/// </param>
		/// <returns>Query that returns <typeparamref name="TResult"/> with only the requested members set.</returns>
		/// <remarks>
		/// <para>
		/// A member that is not requested is not assigned (class) or is set to <see langword="default"/> (anonymous type).
		/// After <c>SelectColumns</c>, refer only to requested members. linq2db cannot translate a query that uses an
		/// unassigned class member; an unrequested member of an anonymous type equals <see langword="default"/>, so a
		/// filter or sort on it silently gives a wrong result. This includes the <c>thenBy</c> key of
		/// <see cref="OrderByColumns{T, TKey}(IQueryable{T}, IEnumerable{OrderByColumn}?, Expression{Func{T, TKey}}, IEqualityComparer{string}, bool)"/>:
		/// add the row key to a non-empty <paramref name="columns"/> list. Filter by members that may not be requested
		/// before <c>SelectColumns</c>, on the source entity.
		/// </para>
		/// <para>
		/// Every distinct set of columns is a separate compiled query. All sets of one query share one query cache
		/// bucket, which holds at most 16 compiled queries (the bucket capacity of linq2db's query cache). With more
		/// than 16 sets in active use, cached queries are evicted and requests recompile even when
		/// every set is legitimate. Bound the number of sets clients can produce (for example, offer a few column
		/// presets), and rate-limit requests if clients can vary columns freely.
		/// </para>
		/// </remarks>
		/// <exception cref="ArgumentException">
		/// <paramref name="columns"/> names a member that is not in <paramref name="projection"/>, names a member
		/// ambiguously under <paramref name="comparer"/>, contains <see langword="null"/>, or exceeds the size limits
		/// (256 names, 256 characters) — <see cref="ArgumentException.ParamName"/> is <c>"columns"</c>;
		/// or <paramref name="columns"/> names members and the body of <paramref name="projection"/> has an unsupported
		/// form — <see cref="ArgumentException.ParamName"/> is <c>"projection"</c>.
		/// </exception>
		[Pure]
		public static IQueryable<TResult> SelectColumns<T,TResult>(
			this IQueryable<T>          source,
			Expression<Func<T,TResult>> projection,
			IEnumerable<string>?        columns,
			IEqualityComparer<string>   comparer)
		{
			ArgumentNullException.ThrowIfNull(source);
			ArgumentNullException.ThrowIfNull(projection);
			ArgumentNullException.ThrowIfNull(comparer);

			if (columns == null)
				return source.Select(projection);

			// Requested names under the comparer, each with the position it was first given at.
			var requested = new Dictionary<string,RequestedColumn>(comparer);
			var index     = 0;

			foreach (var column in columns)
			{
				if (index == MaxColumns)
				{
					throw new ArgumentException(
						string.Create(CultureInfo.InvariantCulture, $"columns contains more than {MaxColumns} names."),
						nameof(columns));
				}

				var name = CheckName(column, nameof(columns), index);

				if (!requested.ContainsKey(name))
					requested.Add(name, new RequestedColumn(index));

				index++;
			}

			if (requested.Count == 0)
				return source.Select(projection);

			Expression body;

			if (projection.Body is MemberInitExpression { NewExpression.Arguments.Count: 0 } init
				&& init.Bindings.All(static binding => binding is MemberAssignment))
			{
				var bindings = new List<MemberBinding>(requested.Count);

				foreach (var binding in init.Bindings)
				{
					if (IsRequested(binding.Member))
						bindings.Add(binding);
				}

				body = init.Update(init.NewExpression, bindings);
			}
			else if (projection.Body is NewExpression { Members: { } members } newExpression)
			{
				var arguments = new Expression[members.Count];

				for (var i = 0; i < arguments.Length; i++)
				{
					var argument = newExpression.Arguments[i];

					arguments[i] = IsRequested(members[i]) ? argument : Expression.Default(argument.Type);
				}

				body = newExpression.Update(arguments);
			}
			else
			{
				throw new ArgumentException(
					"The projection must be an object initializer with a parameterless constructor or an anonymous type.",
					nameof(projection));
			}

			foreach (var column in requested.Values)
			{
				if (column.Members == null)
				{
					throw new ArgumentException(
						string.Create(CultureInfo.InvariantCulture, $"columns[{column.Index}] is not a member of the projection."),
						nameof(columns));
				}

				if (column.Members.Count > 1)
					throw MatchesSeveralMembers(nameof(columns), column.Index, column.Members);
			}

			return source.Select(projection.Update(body, projection.Parameters));

			bool IsRequested(MemberInfo member)
			{
				if (!requested.TryGetValue(member.Name, out var column))
					return false;

				(column.Members ??= []).Add(member.Name);

				return true;
			}
		}

		/// <summary>
		/// Sorts the result of <see cref="SelectColumns{T, TResult}(IQueryable{T}, Expression{Func{T, TResult}}, IEnumerable{string}?)"/>
		/// (or of a <c>Select</c> with an object initializer or an anonymous type) by the requested columns, then by
		/// <paramref name="thenBy"/>.
		/// </summary>
		/// <typeparam name="T">Projection type.</typeparam>
		/// <typeparam name="TKey">Type of the <paramref name="thenBy"/> key.</typeparam>
		/// <param name="source">Query whose last call is <c>SelectColumns</c> or <c>Select</c>.</param>
		/// <param name="order">
		/// Sort items, applied in order. Each name must be a selected scalar member of the projection or, when
		/// <paramref name="allowPaths"/> is <see langword="true"/>, a path that starts at a selected member (see
		/// <paramref name="allowPaths"/>). Names are the member names of the projection (the properties of
		/// <typeparamref name="T"/>), not database column names. Names are matched case-sensitively (ordinal); to match
		/// them otherwise, use the overload that takes a comparer. <see langword="null"/> or empty sorts by
		/// <paramref name="thenBy"/> only.
		/// </param>
		/// <param name="thenBy">
		/// Final key that makes the order deterministic, typically the row key, so that paging with <c>Skip</c>/<c>Take</c>
		/// is stable. It must be a selected member: see the remarks of <c>SelectColumns</c>.
		/// </param>
		/// <param name="allowPaths">
		/// When <see langword="true"/> (the default), a name may be a dotted path such as <c>Customer.Name</c>: it starts
		/// at a selected member and goes on, each segment matched like a name, through the members a nested initializer of
		/// the projection assigns, or the mapped columns and to-one associations of an entity; it must end at a scalar
		/// member. A path lets the caller order by columns of associated tables; linq2db adds the joins it needs
		/// (<c>LEFT JOIN</c> for an association that can be <see langword="null"/>, <c>INNER JOIN</c> otherwise). An
		/// <c>INNER JOIN</c> drops the rows that have no match, so the sort can change the row set and <c>Count()</c> of
		/// the unsorted query can differ: mark an association <c>CanBeNull = false</c> only when a match always exists.
		/// A collection anywhere in the path is an error. When <see langword="false"/>, a
		/// dotted name is matched as a whole, so it matches no member. When the names come from a client, a path reaches
		/// columns that the projection does not return: pass <see langword="false"/>, or select only flat values in the
		/// projection, so that no path can leave it.
		/// </param>
		/// <returns>Ordered query.</returns>
		/// <remarks>
		/// Every distinct order (its columns and directions) is a separate compiled query. Orders with the same number of
		/// items, directions and key types share one query cache bucket of at most 16 compiled queries, together with the
		/// column sets of the projection; see the remarks of <c>SelectColumns</c>.
		/// </remarks>
		/// <exception cref="ArgumentException">
		/// <paramref name="order"/> names a member that is not selected or not scalar, has a path segment that is not a
		/// mapped column, association or assigned member or that follows a scalar member, has a path through a
		/// collection, contains <see langword="null"/> or a <see langword="null"/> name, or exceeds the size limits
		/// (8 items, 256 characters, 4 path segments) —
		/// <see cref="ArgumentException.ParamName"/> is <c>"order"</c>;
		/// or the last call of <paramref name="source"/> is not a supported <c>Select</c> —
		/// <see cref="ArgumentException.ParamName"/> is <c>"source"</c>.
		/// </exception>
		[Pure]
		public static IOrderedQueryable<T> OrderByColumns<T,TKey>(
			this IQueryable<T>          source,
			IEnumerable<OrderByColumn>? order,
			Expression<Func<T,TKey>>    thenBy,
			bool                        allowPaths = true)
		{
			return OrderByColumns(source, order, thenBy, StringComparer.Ordinal, allowPaths);
		}

		/// <summary>
		/// Sorts the result of <see cref="SelectColumns{T, TResult}(IQueryable{T}, Expression{Func{T, TResult}}, IEnumerable{string}?, IEqualityComparer{string})"/>
		/// (or of a <c>Select</c> with an object initializer or an anonymous type) by the requested columns, matched by
		/// <paramref name="comparer"/>, then by <paramref name="thenBy"/>.
		/// </summary>
		/// <typeparam name="T">Projection type.</typeparam>
		/// <typeparam name="TKey">Type of the <paramref name="thenBy"/> key.</typeparam>
		/// <param name="source">Query whose last call is <c>SelectColumns</c> or <c>Select</c>.</param>
		/// <param name="order">
		/// Sort items, applied in order. Each name must be a selected scalar member of the projection or, when
		/// <paramref name="allowPaths"/> is <see langword="true"/>, a path that starts at a selected member (see
		/// <paramref name="allowPaths"/>). Names are the member names of the projection (the properties of
		/// <typeparamref name="T"/>), not database column names. <see langword="null"/> or empty sorts by
		/// <paramref name="thenBy"/> only.
		/// </param>
		/// <param name="thenBy">
		/// Final key that makes the order deterministic, typically the row key, so that paging with <c>Skip</c>/<c>Take</c>
		/// is stable. It must be a selected member: see the remarks of <c>SelectColumns</c>.
		/// </param>
		/// <param name="comparer">
		/// Compares each name with the names of the selected members. Typical arguments are
		/// <see cref="StringComparer.OrdinalIgnoreCase"/> and <see cref="StringComparer.Create(CultureInfo, bool)"/> for a
		/// culture. Pass the comparer given to <c>SelectColumns</c>, so that a column a client can select can also be
		/// sorted by the same name. A name must match exactly one selected member; a name that matches several
		/// (<c>Total</c> and <c>total</c> under <see cref="StringComparer.OrdinalIgnoreCase"/>) is an error, never
		/// resolved to one of them. The sort keys are built from the matched members, never from the requested text, so
		/// names that differ only as the comparer allows give the same query and share one compiled query.
		/// </param>
		/// <param name="allowPaths">
		/// When <see langword="true"/> (the default), a name may be a dotted path such as <c>Customer.Name</c>: it starts
		/// at a selected member and goes on, each segment matched like a name, through the members a nested initializer of
		/// the projection assigns, or the mapped columns and to-one associations of an entity; it must end at a scalar
		/// member. A path lets the caller order by columns of associated tables; linq2db adds the joins it needs
		/// (<c>LEFT JOIN</c> for an association that can be <see langword="null"/>, <c>INNER JOIN</c> otherwise). An
		/// <c>INNER JOIN</c> drops the rows that have no match, so the sort can change the row set and <c>Count()</c> of
		/// the unsorted query can differ: mark an association <c>CanBeNull = false</c> only when a match always exists.
		/// A collection anywhere in the path is an error. When <see langword="false"/>, a
		/// dotted name is matched as a whole, so it matches no member. When the names come from a client, a path reaches
		/// columns that the projection does not return: pass <see langword="false"/>, or select only flat values in the
		/// projection, so that no path can leave it.
		/// </param>
		/// <returns>Ordered query.</returns>
		/// <remarks>
		/// Every distinct order (its columns and directions) is a separate compiled query. Orders with the same number of
		/// items, directions and key types share one query cache bucket of at most 16 compiled queries, together with the
		/// column sets of the projection; see the remarks of <c>SelectColumns</c>.
		/// </remarks>
		/// <exception cref="ArgumentException">
		/// <paramref name="order"/> names a member that is not selected or not scalar, names a selected member or a path
		/// segment ambiguously under <paramref name="comparer"/>, has a path segment that is not a mapped column,
		/// association or assigned member or that follows a scalar member, has a path through a collection, contains
		/// <see langword="null"/> or a <see langword="null"/> name, or exceeds the size limits (8 items, 256 characters,
		/// 4 path segments) —
		/// <see cref="ArgumentException.ParamName"/> is <c>"order"</c>;
		/// or the last call of <paramref name="source"/> is not a supported <c>Select</c> —
		/// <see cref="ArgumentException.ParamName"/> is <c>"source"</c>.
		/// </exception>
		[Pure]
		public static IOrderedQueryable<T> OrderByColumns<T,TKey>(
			this IQueryable<T>          source,
			IEnumerable<OrderByColumn>? order,
			Expression<Func<T,TKey>>    thenBy,
			IEqualityComparer<string>   comparer,
			bool                        allowPaths = true)
		{
			ArgumentNullException.ThrowIfNull(source);
			ArgumentNullException.ThrowIfNull(thenBy);
			ArgumentNullException.ThrowIfNull(comparer);

			// The selected columns are the members the selector of the last Select assigns.
			var body =
				source.Expression is MethodCallExpression { Method.IsGenericMethod: true } call
				&& call.Method.GetGenericMethodDefinition() == Methods.Queryable.Select
				&& call.Arguments[1] is UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression selector }
					? selector.Body
					: null;

			var members = new List<MemberInfo>();

			// What the selector assigns to each selected member: a path walks into a nested initializer by it.
			var values = new Dictionary<MemberInfo,Expression>();

			if (body is MemberInitExpression { NewExpression.Arguments.Count: 0 } init
				&& init.Bindings.All(static binding => binding is MemberAssignment))
			{
				foreach (var binding in init.Bindings)
				{
					members.Add(binding.Member);
					values[binding.Member] = ((MemberAssignment)binding).Expression;
				}
			}
			else if (body is NewExpression { Members: { } newMembers } newExpression)
			{
				for (var i = 0; i < newMembers.Count; i++)
				{
					// SelectColumns sets an anonymous type member it did not keep to a DefaultExpression. The C# compiler
					// represents default in a lambda as a constant, so a projection written in code never contains one.
					if (newExpression.Arguments[i] is not DefaultExpression)
					{
						members.Add(newMembers[i]);
						values[newMembers[i]] = newExpression.Arguments[i];
					}
				}
			}
			else
			{
				throw new ArgumentException(
					"OrderByColumns must directly follow SelectColumns, or a Select with an object initializer or an anonymous type.",
					nameof(source));
			}

			// Selected members by name under the comparer; null marks a name that several members share.
			var selected = new Dictionary<string,MemberInfo?>(members.Count, comparer);

			foreach (var member in members)
				selected[member.Name] = selected.ContainsKey(member.Name) ? null : member;

			var mappingSchema = source is IExpressionQuery query ? query.DataContext.MappingSchema : MappingSchema.Default;
			var parameter     = Expression.Parameter(typeof(T), "column");
			var expression    = source.Expression;
			var index         = 0;

			if (order != null)
			{
				foreach (var column in order)
				{
					if (index == MaxOrderColumns)
					{
						throw new ArgumentException(
							string.Create(CultureInfo.InvariantCulture, $"order contains more than {MaxOrderColumns} items."),
							nameof(order));
					}

					if (column == null)
					{
						throw new ArgumentException(
							string.Create(CultureInfo.InvariantCulture, $"order[{index}] is null."),
							nameof(order));
					}

					var name     = CheckName(column.Name, nameof(order), index);
					var segments = allowPaths ? name.Split('.') : [name];

					if (segments.Length > MaxPathSegments)
					{
						throw new ArgumentException(
							string.Create(CultureInfo.InvariantCulture, $"order[{index}] has more than {MaxPathSegments} path segments."),
							nameof(order));
					}

					var first = segments[0];

					if (!selected.TryGetValue(first, out var member))
					{
						throw new ArgumentException(
							string.Create(CultureInfo.InvariantCulture, $"order[{index}] is not a selected column."),
							nameof(order));
					}

					if (member == null)
					{
						throw MatchesSeveralMembers(
							nameof(order),
							index,
							members.Where(m => comparer.Equals(m.Name, first)).Select(static m => m.Name));
					}

					// The projection may be built as a type derived from T (typed as its base class or interface);
					// a member of the derived type needs a cast.
					var        declaringType = member.DeclaringType!;
					Expression instance      = parameter;

					if (!declaringType.IsAssignableFrom(typeof(T)))
						instance = Expression.Convert(parameter, declaringType);

					// The rest of a path walks the members the projection assigns in a nested initializer, or the mapped
					// columns and associations of an entity; linq2db joins the associations it passes. Any other member
					// would fail only when the query runs. Messages name the members matched so far (model names), never
					// the requested text.
					Expression  key   = Expression.MakeMemberAccess(instance, member);
					Expression? value = values[member];
					var         path  = member.Name;

					for (var segment = 1; ; segment++)
					{
						var isScalar = mappingSchema.IsScalarType(key.Type);

						if (!isScalar && typeof(IEnumerable).IsAssignableFrom(key.Type))
						{
							throw new ArgumentException(
								string.Create(CultureInfo.InvariantCulture, $"order[{index}] reaches the collection {path}: cannot order by a collection."),
								nameof(order));
						}

						if (segment == segments.Length)
							break;

						if (isScalar)
						{
							throw new ArgumentException(
								string.Create(CultureInfo.InvariantCulture, $"order[{index}] segment {segment + 1} follows the scalar column {path}."),
								nameof(order));
						}

						List<(MemberInfo Member, Expression? Value)> available;

						if (value is MemberInitExpression nestedInit)
						{
							available = nestedInit.Bindings
								.OfType<MemberAssignment>()
								.Select(static binding => (binding.Member, (Expression?)binding.Expression))
								.ToList();
						}
						else if (value is NewExpression { Members: { } nestedMembers } nestedNew)
						{
							available = nestedMembers
								.Select((nestedMember, i) => (nestedMember, (Expression?)nestedNew.Arguments[i]))
								.ToList();
						}
						else
						{
							// A complex column ("Address.City") is mapped on the entity, not on the type of its first member.
							var descriptor = mappingSchema.GetEntityDescriptor(key.Type);

							available = descriptor.Columns
								.Where(static c => string.Equals(c.MemberName, c.MemberInfo.Name, StringComparison.Ordinal))
								.Select(static c => (c.MemberInfo, (Expression?)null))
								.Concat(descriptor.Associations.Select(static a => (a.MemberInfo, (Expression?)null)))
								.ToList();
						}

						var segmentName = segments[segment];
						var candidates  = available
							.Where(a => comparer.Equals(a.Member.Name, segmentName))
							.ToList();

						if (candidates.Count == 0)
						{
							throw new ArgumentException(
								string.Create(
									CultureInfo.InvariantCulture,
									$"order[{index}] segment {segment + 1} is not a column, association or assigned member of {path}."),
								nameof(order));
						}

						if (candidates.Count > 1)
						{
							throw new ArgumentException(
								string.Create(
									CultureInfo.InvariantCulture,
									$"order[{index}] segment {segment + 1} matches several members of {path}: {string.Join(", ", candidates.Select(static a => a.Member.Name))}."),
								nameof(order));
						}

						var next = candidates[0].Member;

						// A nested initializer may build a type derived from the member's type.
						if (!next.DeclaringType!.IsAssignableFrom(key.Type))
							key = Expression.Convert(key, next.DeclaringType);

						key   = Expression.MakeMemberAccess(key, next);
						value = candidates[0].Value;
						path  = string.Create(CultureInfo.InvariantCulture, $"{path}.{next.Name}");
					}

					if (!mappingSchema.IsScalarType(key.Type))
					{
						throw new ArgumentException(
							string.Create(CultureInfo.InvariantCulture, $"order[{index}] is not a scalar column: {path}."),
							nameof(order));
					}

					var method = index == 0
						? column.Descending ? Methods.Queryable.OrderByDescending : Methods.Queryable.OrderBy
						: column.Descending ? Methods.Queryable.ThenByDescending  : Methods.Queryable.ThenBy;

					expression = Expression.Call(
						method.MakeGenericMethod(typeof(T), key.Type),
						expression,
						Expression.Quote(Expression.Lambda(key, parameter)));

					index++;
				}
			}

			expression = Expression.Call(
				(index == 0 ? Methods.Queryable.OrderBy : Methods.Queryable.ThenBy).MakeGenericMethod(typeof(T), typeof(TKey)),
				expression,
				Expression.Quote(thenBy));

			return (IOrderedQueryable<T>)source.Provider.CreateQuery<T>(expression);
		}

		/// <summary>
		/// A name requested by <c>SelectColumns</c>: the position it was first given at and the names of the members it
		/// matched.
		/// </summary>
		sealed class RequestedColumn(int index)
		{
			public readonly int           Index = index;
			public          List<string>? Members;
		}

		static string CheckName(string? name, string parameterName, int index)
		{
			if (name == null)
			{
				throw new ArgumentException(
					string.Create(CultureInfo.InvariantCulture, $"{parameterName}[{index}] is null."),
					parameterName);
			}

			if (name.Length > MaxNameLength)
			{
				throw new ArgumentException(
					string.Create(CultureInfo.InvariantCulture, $"{parameterName}[{index}] is longer than {MaxNameLength} characters."),
					parameterName);
			}

			return name;
		}

		/// <summary>
		/// The error for a name that the comparer equates with several members: picking one would depend on the
		/// declaration order. The candidates are member names of the projection, not client text.
		/// </summary>
		static ArgumentException MatchesSeveralMembers(string parameterName, int index, IEnumerable<string> candidates)
		{
			return new ArgumentException(
				string.Create(CultureInfo.InvariantCulture, $"{parameterName}[{index}] matches several members: {string.Join(", ", candidates)}."),
				parameterName);
		}
	}
}
