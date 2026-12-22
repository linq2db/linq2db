using System;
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
	/// <c>"order"</c>; the message names the position of the item, never its text. An <see cref="ArgumentException"/>
	/// with any other parameter name is a programming error.
	/// </remarks>
	public static class ToolsLinqExtensions
	{
		// Limits on client input. They bound the size of the query a single request can produce.
		const int MaxColumns      = 256;
		const int MaxOrderColumns = 8;
		const int MaxPathSegments = 5;
		const int MaxNameLength   = 256;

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
		public static IQueryable<T> WhereIf<T>(this IQueryable<T> source, bool condition, Expression<Func<T, bool>> predicate)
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
		/// Projection whose members are the columns a client may request. Its body must be an object initializer with a
		/// parameterless constructor (<c>new Dto { A = ..., B = ... }</c>) or an anonymous type (<c>new { o.A, o.B }</c>);
		/// a member whose value is such an initializer is a nested projection, addressed by a dot-separated path
		/// (<c>Customer.Name</c>).
		/// </param>
		/// <param name="columns">
		/// Names of the members to keep, or dot-separated paths into nested projections. Names are matched
		/// case-sensitively (ordinal): <c>total</c> does not match <c>Total</c>; to match them otherwise, use the
		/// overload that takes a comparer. <see langword="null"/> or empty
		/// keeps the whole projection. Duplicates are ignored, and members keep their order in <paramref name="projection"/>.
		/// Naming a nested projection keeps it whole; a member whose value is not a nested projection cannot be entered by a path.
		/// </param>
		/// <returns>Query that returns <typeparamref name="TResult"/> with only the requested members set.</returns>
		/// <remarks>
		/// <para>
		/// A member that is not requested is not assigned (class) or is set to <see langword="default"/> (anonymous type).
		/// After <c>SelectColumns</c>, refer only to requested members. linq2db cannot translate a query that uses an
		/// unassigned class member; an unrequested member of an anonymous type equals <see langword="default"/>, so a
		/// filter or sort on it silently gives a wrong result. This includes the <c>thenBy</c> key of
		/// <see cref="OrderByColumns{T, TKey}(IQueryable{T}, IEnumerable{OrderByColumn}?, Expression{Func{T, TKey}})"/>:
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
		/// <paramref name="columns"/> names a member that is not in <paramref name="projection"/>, enters a member that is
		/// not a nested projection, contains <see langword="null"/>, or exceeds the size limits (256 names, 256 characters,
		/// 5 path segments) — <see cref="ArgumentException.ParamName"/> is <c>"columns"</c>;
		/// or the body of <paramref name="projection"/> has an unsupported form —
		/// <see cref="ArgumentException.ParamName"/> is <c>"projection"</c>.
		/// </exception>
		[Pure]
		public static IQueryable<TResult> SelectColumns<T, TResult>(
			this IQueryable<T>           source,
			Expression<Func<T, TResult>> projection,
			IEnumerable<string>?         columns)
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
		/// Projection whose members are the columns a client may request. Its body must be an object initializer with a
		/// parameterless constructor (<c>new Dto { A = ..., B = ... }</c>) or an anonymous type (<c>new { o.A, o.B }</c>);
		/// a member whose value is such an initializer is a nested projection, addressed by a dot-separated path
		/// (<c>Customer.Name</c>).
		/// </param>
		/// <param name="columns">
		/// Names of the members to keep, or dot-separated paths into nested projections. <see langword="null"/> or empty
		/// keeps the whole projection. Duplicates (under <paramref name="comparer"/>) are ignored, and members keep their
		/// order in <paramref name="projection"/>. Naming a nested projection keeps it whole; a member whose value is not
		/// a nested projection cannot be entered by a path.
		/// </param>
		/// <param name="comparer">
		/// Compares each name, or each segment of a path, with the member names of the projection. Typical arguments are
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
		/// <see cref="OrderByColumns{T, TKey}(IQueryable{T}, IEnumerable{OrderByColumn}?, Expression{Func{T, TKey}}, IEqualityComparer{string})"/>:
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
		/// ambiguously under <paramref name="comparer"/>, enters a member that is not a nested projection, contains
		/// <see langword="null"/>, or exceeds the size limits (256 names, 256 characters, 5 path segments) —
		/// <see cref="ArgumentException.ParamName"/> is <c>"columns"</c>;
		/// or the body of <paramref name="projection"/> has an unsupported form —
		/// <see cref="ArgumentException.ParamName"/> is <c>"projection"</c>.
		/// </exception>
		[Pure]
		public static IQueryable<TResult> SelectColumns<T, TResult>(
			this IQueryable<T>           source,
			Expression<Func<T, TResult>> projection,
			IEnumerable<string>?         columns,
			IEqualityComparer<string>    comparer)
		{
			ArgumentNullException.ThrowIfNull(source);
			ArgumentNullException.ThrowIfNull(projection);
			ArgumentNullException.ThrowIfNull(comparer);

			var members = GetMembers(projection.Body)
				?? throw new ArgumentException(
					"The projection must be an object initializer with a parameterless constructor or an anonymous type.",
					nameof(projection));

			if (columns == null)
				return source.Select(projection);

			var selection = new MemberSelection();
			var index     = 0;

			foreach (var column in columns)
			{
				if (index == MaxColumns)
				{
					throw new ArgumentException(
						string.Create(CultureInfo.InvariantCulture, $"columns contains more than {MaxColumns} names."),
						nameof(columns));
				}

				var path    = SplitPath(column, nameof(columns), index);
				var level   = selection;
				var current = members;

				for (var i = 0; i < path.Length; i++)
				{
					var member = FindMember(current, path[i], comparer, nameof(columns), index)
						?? throw new ArgumentException(
							string.Create(CultureInfo.InvariantCulture, $"columns[{index}] is not a member of the projection."),
							nameof(columns));

					// The selection is keyed by the member's own name, so names that differ only as the comparer
					// allows produce the same projection.
					var name = member.Member.Name;

					if (i == path.Length - 1)
					{
						level?.Members[name] = null;
						break;
					}

					current = GetMembers(member.Value)
						?? throw new ArgumentException(
							string.Create(CultureInfo.InvariantCulture, $"columns[{index}] is not a member of the projection."),
							nameof(columns));

					// A member already requested whole stays whole; the rest of the path is only validated.
					if (level != null)
					{
						if (!level.Members.TryGetValue(name, out var next))
							level.Members[name] = next = new MemberSelection();

						level = next;
					}
				}

				index++;
			}

			if (index == 0)
				return source.Select(projection);

			return source.Select(projection.Update(ReduceProjection(projection.Body, selection), projection.Parameters));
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
		/// Sort items, applied in order. Each name must be a selected scalar member of the projection, or a dot-separated
		/// path to one in a nested projection. Names are matched case-sensitively (ordinal); to match them otherwise,
		/// use the overload that takes a comparer.
		/// <see langword="null"/> or empty sorts by <paramref name="thenBy"/> only.
		/// </param>
		/// <param name="thenBy">
		/// Final key that makes the order deterministic, typically the row key, so that paging with <c>Skip</c>/<c>Take</c>
		/// is stable. It must be a selected member: see the remarks of <c>SelectColumns</c>.
		/// </param>
		/// <returns>Ordered query.</returns>
		/// <remarks>
		/// Every distinct order (its columns and directions) is a separate compiled query. Orders with the same number of
		/// items, directions and key types share one query cache bucket of at most 16 compiled queries, together with the
		/// column sets of the projection; see the remarks of <c>SelectColumns</c>.
		/// </remarks>
		/// <exception cref="ArgumentException">
		/// <paramref name="order"/> names a member that is not selected or not scalar, contains <see langword="null"/> or
		/// a <see langword="null"/> name, or exceeds the size limits (8 items, 256 characters, 5 path segments) —
		/// <see cref="ArgumentException.ParamName"/> is <c>"order"</c>;
		/// or the last call of <paramref name="source"/> is not a supported <c>Select</c> —
		/// <see cref="ArgumentException.ParamName"/> is <c>"source"</c>.
		/// </exception>
		[Pure]
		public static IOrderedQueryable<T> OrderByColumns<T, TKey>(
			this IQueryable<T>          source,
			IEnumerable<OrderByColumn>? order,
			Expression<Func<T, TKey>>   thenBy)
		{
			return OrderByColumns(source, order, thenBy, StringComparer.Ordinal);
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
		/// Sort items, applied in order. Each name must be a selected scalar member of the projection, or a dot-separated
		/// path to one in a nested projection. <see langword="null"/> or empty sorts by <paramref name="thenBy"/> only.
		/// </param>
		/// <param name="thenBy">
		/// Final key that makes the order deterministic, typically the row key, so that paging with <c>Skip</c>/<c>Take</c>
		/// is stable. It must be a selected member: see the remarks of <c>SelectColumns</c>.
		/// </param>
		/// <param name="comparer">
		/// Compares each name, or each segment of a path, with the names of the selected members. Typical arguments are
		/// <see cref="StringComparer.OrdinalIgnoreCase"/> and <see cref="StringComparer.Create(CultureInfo, bool)"/> for a
		/// culture. Pass the comparer given to <c>SelectColumns</c>, so that a column a client can select can also be
		/// sorted by the same name. A name must match exactly one selected member; a name that matches several
		/// (<c>Total</c> and <c>total</c> under <see cref="StringComparer.OrdinalIgnoreCase"/>) is an error, never
		/// resolved to one of them. The sort keys are built from the matched members, never from the requested text, so
		/// names that differ only as the comparer allows give the same query and share one compiled query.
		/// </param>
		/// <returns>Ordered query.</returns>
		/// <remarks>
		/// Every distinct order (its columns and directions) is a separate compiled query. Orders with the same number of
		/// items, directions and key types share one query cache bucket of at most 16 compiled queries, together with the
		/// column sets of the projection; see the remarks of <c>SelectColumns</c>.
		/// </remarks>
		/// <exception cref="ArgumentException">
		/// <paramref name="order"/> names a member that is not selected or not scalar, names a selected member
		/// ambiguously under <paramref name="comparer"/>, contains <see langword="null"/> or a <see langword="null"/>
		/// name, or exceeds the size limits (8 items, 256 characters, 5 path segments) —
		/// <see cref="ArgumentException.ParamName"/> is <c>"order"</c>;
		/// or the last call of <paramref name="source"/> is not a supported <c>Select</c> —
		/// <see cref="ArgumentException.ParamName"/> is <c>"source"</c>.
		/// </exception>
		[Pure]
		public static IOrderedQueryable<T> OrderByColumns<T, TKey>(
			this IQueryable<T>          source,
			IEnumerable<OrderByColumn>? order,
			Expression<Func<T, TKey>>   thenBy,
			IEqualityComparer<string>   comparer)
		{
			ArgumentNullException.ThrowIfNull(source);
			ArgumentNullException.ThrowIfNull(thenBy);
			ArgumentNullException.ThrowIfNull(comparer);

			// The selected columns are the members the selector of the last Select assigns.
			var members =
				source.Expression is MethodCallExpression { Method.IsGenericMethod: true } call
				&& call.Method.GetGenericMethodDefinition() == Methods.Queryable.Select
				&& call.Arguments[1] is UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression selector }
					? GetMembers(selector.Body)
					: null;

			if (members == null)
			{
				throw new ArgumentException(
					"OrderByColumns must directly follow SelectColumns, or a Select with an object initializer or an anonymous type.",
					nameof(source));
			}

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

					var path    = SplitPath(column.Name, nameof(order), index);
					var current = members;
					var key     = (Expression)parameter;

					for (var i = 0; i < path.Length; i++)
					{
						var member = FindMember(current, path[i], comparer, nameof(order), index)
							?? throw new ArgumentException(
								string.Create(CultureInfo.InvariantCulture, $"order[{index}] is not a selected column."),
								nameof(order));

						// The value may be built as a type derived from the declared one (a nested object, or the whole
						// projection typed as its base class or interface); its own members need the derived type.
						var declaringType = member.Member.DeclaringType!;

						if (!declaringType.IsAssignableFrom(key.Type))
							key = Expression.Convert(key, declaringType);

						key = Expression.MakeMemberAccess(key, member.Member);

						var nested = GetMembers(member.Value);

						if (i < path.Length - 1)
						{
							current = nested
								?? throw new ArgumentException(
									string.Create(CultureInfo.InvariantCulture, $"order[{index}] is not a selected column."),
									nameof(order));
						}
						else if (nested != null || !mappingSchema.IsScalarType(key.Type))
						{
							throw new ArgumentException(
								string.Create(CultureInfo.InvariantCulture, $"order[{index}] is not a scalar column."),
								nameof(order));
						}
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
		/// A member of a projection body: the member it sets and the expression it is set to.
		/// </summary>
		readonly record struct ProjectionMember(MemberInfo Member, Expression Value);

		/// <summary>
		/// Requested members of one projection level; a <see langword="null"/> value means the member is kept whole.
		/// </summary>
		sealed class MemberSelection
		{
			public readonly Dictionary<string, MemberSelection?> Members = new(StringComparer.Ordinal);
		}

		/// <summary>
		/// Returns the members a projection body sets, or <see langword="null"/> when the body is not an object initializer
		/// with a parameterless constructor or an anonymous type. An anonymous type member set to a
		/// <see cref="DefaultExpression"/> is one <c>SelectColumns</c> did not keep and is not returned; the C# compiler
		/// represents <see langword="default"/> in a lambda as a constant, so a projection written in code never contains one.
		/// </summary>
		static List<ProjectionMember>? GetMembers(Expression body)
		{
			if (body is MemberInitExpression init)
			{
				if (init.NewExpression.Arguments.Count > 0)
					return null;

				var members = new List<ProjectionMember>(init.Bindings.Count);

				foreach (var binding in init.Bindings)
				{
					if (binding is not MemberAssignment assignment)
						return null;

					members.Add(new ProjectionMember(assignment.Member, assignment.Expression));
				}

				return members;
			}

			if (body is NewExpression { Members: { } newMembers } newExpression)
			{
				var members = new List<ProjectionMember>(newMembers.Count);

				for (var i = 0; i < newMembers.Count; i++)
				{
					var argument = newExpression.Arguments[i];

					if (argument is DefaultExpression)
						continue;

					members.Add(new ProjectionMember(newMembers[i], argument));
				}

				return members;
			}

			return null;
		}

		/// <summary>
		/// Returns the member whose name <paramref name="comparer"/> equates with <paramref name="name"/>, or
		/// <see langword="null"/> when there is none. Throws when several members match: the request is ambiguous and
		/// picking one would depend on the declaration order.
		/// </summary>
		static ProjectionMember? FindMember(List<ProjectionMember> members, string name, IEqualityComparer<string> comparer, string parameterName, int index)
		{
			ProjectionMember? found      = null;
			List<string>?     candidates = null;

			foreach (var member in members)
			{
				if (!comparer.Equals(member.Member.Name, name))
					continue;

				if (found == null)
				{
					found = member;
				}
				else
				{
					candidates ??= [found.Value.Member.Name];
					candidates.Add(member.Member.Name);
				}
			}

			if (candidates != null)
			{
				// The candidates are member names of the projection, not client text.
				throw new ArgumentException(
					string.Create(CultureInfo.InvariantCulture, $"{parameterName}[{index}] matches several members: {string.Join(", ", candidates)}."),
					parameterName);
			}

			return found;
		}

		static string[] SplitPath(string? name, string parameterName, int index)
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

			var path = name.Split('.');

			if (path.Length > MaxPathSegments)
			{
				throw new ArgumentException(
					string.Create(CultureInfo.InvariantCulture, $"{parameterName}[{index}] has more than {MaxPathSegments} path segments."),
					parameterName);
			}

			return path;
		}

		/// <summary>
		/// Removes the members of a projection body that are not in <paramref name="selection"/>: object initializer
		/// bindings are dropped, anonymous type arguments become <see langword="default"/>. Kept members stay in their
		/// original order, so one set of columns always produces the same expression.
		/// </summary>
		static Expression ReduceProjection(Expression body, MemberSelection selection)
		{
			if (body is MemberInitExpression init)
			{
				var bindings = new List<MemberBinding>(selection.Members.Count);

				foreach (var binding in init.Bindings)
				{
					if (selection.Members.TryGetValue(binding.Member.Name, out var nested))
					{
						var assignment = (MemberAssignment)binding;

						bindings.Add(nested == null ? assignment : assignment.Update(ReduceProjection(assignment.Expression, nested)));
					}
				}

				return init.Update(init.NewExpression, bindings);
			}

			var newExpression = (NewExpression)body;
			var arguments     = new Expression[newExpression.Arguments.Count];

			for (var i = 0; i < arguments.Length; i++)
			{
				var argument = newExpression.Arguments[i];
				var name     = newExpression.Members![i].Name;

				arguments[i] = !selection.Members.TryGetValue(name, out var nested) ? Expression.Default(argument.Type)
					: nested == null                                               ? argument
					:                                                                 ReduceProjection(argument, nested);
			}

			return newExpression.Update(arguments);
		}
	}
}
