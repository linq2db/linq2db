using System;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

using JetBrains.Annotations;

using LinqToDB.Internal.Linq;
using LinqToDB.Linq;

namespace LinqToDB
{
	public static partial class LinqExtensions
	{
		#region Entity Update

		// ---------------------------------------------------------------------
		// Entity-shaped Update (issue #2558 follow-up):
		//   db.Users.Update(user, b => b.Set(x => x.UpdatedAt, () => DateTime.UtcNow));
		//
		// Match is by primary key — the entity's PK column values supply the WHERE.
		// Chain methods (.Set with 3 overloads, .Ignore, .UseConcurrencyField, .Fetch) live on
		// IEntityUpdateSpec<T>; captured as Expression<Func<IEntityUpdateSpec<T>, IEntityUpdateSpec<T>>>
		// and walked by EntityUpdateBuilder
		// (Source/LinqToDB/Internal/Linq/Builder/EntityUpdateBuilder.cs), which synthesises
		// the existing q.Update(predicate, setter) shape and defers to UpdateBuilder.
		//
		// Statement-shape selection, execution and the Fetch read-back live in
		// Source/LinqToDB/Internal/Linq/EntityUpdateExecutor.cs; the methods below are argument
		// validation plus delegation.
		//
		// Async overloads embed the SYNC MethodInfo into the captured expression
		// tree (not UpdateAsync) — async-ness is handled by ExecuteAsync.
		// ---------------------------------------------------------------------

		/// <summary>
		/// Updates a single entity in the target table by primary-key match, configured by a fluent builder.
		/// Whole-object defaults (every non-PK, non-skip-on-update column) are written from
		/// <paramref name="item"/>; user-supplied <c>.Set</c> overrides and <c>.Ignore</c> exclusions
		/// overlay on top.
		/// </summary>
		/// <typeparam name="T">Target table record type. Must declare at least one primary-key column.</typeparam>
		/// <param name="target">Target table.</param>
		/// <param name="item">Entity to update. Its PK columns identify the row to update.</param>
		/// <param name="configure">Fluent configuration expression.</param>
		/// <returns>Number of affected records.</returns>
		/// <exception cref="LinqToDBConcurrencyException">
		/// The configuration declares <see cref="IEntityUpdateSpec{TTarget}.UseConcurrencyField{TV}"/> and no record was updated.
		/// </exception>
		/// <exception cref="LinqToDBException">
		/// The configuration declares <see cref="IEntityUpdateSpec{TTarget}.UseConcurrencyField{TV}"/> or
		/// <see cref="IEntityUpdateSpec{TTarget}.Fetch{TV}"/>, and it is not supported for this table or database (nothing was sent),
		/// or the database did not report the number of affected records (the record may already be updated).
		/// </exception>
		public static int Update<T>(
			                this ITable<T>                                               target,
			                T                                                            item,
			[InstantHandle] Expression<Func<IEntityUpdateSpec<T>, IEntityUpdateSpec<T>>> configure)
			where T : notnull
		{
			ArgumentNullException.ThrowIfNull(target);
			ArgumentNullException.ThrowIfNull(item);
			ArgumentNullException.ThrowIfNull(configure);

			return EntityUpdateExecutor.Update(target, item, configure);
		}

		/// <summary>
		/// Asynchronously updates a single entity in the target table by primary-key match, configured by a fluent builder.
		/// </summary>
		/// <typeparam name="T">Target table record type. Must declare at least one primary-key column.</typeparam>
		/// <param name="target">Target table.</param>
		/// <param name="item">Entity to update.</param>
		/// <param name="configure">Fluent configuration expression.</param>
		/// <param name="token">Optional asynchronous operation cancellation token.</param>
		/// <returns>Task yielding the number of affected records.</returns>
		/// <inheritdoc cref="Update{T}(ITable{T}, T, Expression{Func{IEntityUpdateSpec{T}, IEntityUpdateSpec{T}}})" path="/exception"/>
		public static Task<int> UpdateAsync<T>(
			                this ITable<T>                                               target,
			                T                                                            item,
			[InstantHandle] Expression<Func<IEntityUpdateSpec<T>, IEntityUpdateSpec<T>>> configure,
			                CancellationToken                                            token = default)
			where T : notnull
		{
			ArgumentNullException.ThrowIfNull(target);
			ArgumentNullException.ThrowIfNull(item);
			ArgumentNullException.ThrowIfNull(configure);

			return EntityUpdateExecutor.UpdateAsync(target, item, configure, token);
		}

		// Marker roots for EntityUpdateExecutor, never invoked: each one stands for a statement that EntityUpdateBuilder
		// lowers. The public Update cannot carry Fetch / UseConcurrencyField itself, because a compiled or nested query
		// translates the call without running the method that writes values back.
		internal static int UpdateEntity<T>(this ITable<T> target, T item, Expression<Func<IEntityUpdateSpec<T>, IEntityUpdateSpec<T>>> configure)
			where T : notnull
			=> throw new InvalidOperationException();

		internal static IQueryable<T> UpdateEntityWithOutput<T>(this ITable<T> target, T item, Expression<Func<IEntityUpdateSpec<T>, IEntityUpdateSpec<T>>> configure)
			where T : notnull
			=> throw new InvalidOperationException();

		internal static IQueryable<T> UpdateEntityReadBack<T>(this ITable<T> target, T item, Expression<Func<IEntityUpdateSpec<T>, IEntityUpdateSpec<T>>> configure)
			where T : notnull
			=> throw new InvalidOperationException();

		#endregion
	}
}
