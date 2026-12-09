using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using JetBrains.Annotations;

using LinqToDB.Async;
using LinqToDB.Internal.Async;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Linq;
using LinqToDB.Internal.Reflection;

namespace LinqToDB
{
	public static partial class LinqExtensions
	{
		/// <summary>
		/// Runs several reads as one command and returns their results. Every sequence the selector reads
		/// (<c>ToList()</c>, <c>ToArray()</c>) becomes a statement of its own, every scalar it reads becomes part of one shared
		/// statement, and all statements are sent to the database as one command, or as several when they exceed the
		/// provider's limit on statements or text per command.
		/// </summary>
		/// <remarks>
		/// <para>
		/// The statements are combined whatever <see cref="LinqOptions.UseCombinedCommands"/> is set to, except where the
		/// provider's support for several statements in one command depends on the connection string (MySql.Data), which
		/// combines them only with that option; <see cref="LinqOptions.UseDbBatch"/> chooses how they are sent. When the context
		/// or the provider cannot send them as one command, they run one after another.
		/// </para>
		/// <para>
		/// When the selector reads a collection or holds an <c>InsertWithOutputQuery</c> call, the statements run in a transaction at
		/// <see cref="LinqOptions.EagerLoadingIsolationLevel"/> (by default the provider's level) unless
		/// <see cref="LinqOptions.UseEagerLoadingTransaction"/> is off, the caller already holds one, a <c>TransactionScope</c> is
		/// active or the provider has no transactions; beginning and committing it are round trips of their own. With no
		/// transaction the statements can read different states of the data, combined or not. A remote context opens no
		/// such transaction and sends each statement with a call of its own.
		/// </para>
		/// <para>
		/// The collection statements run before the shared statement that reads the scalars, whatever order the selector
		/// lists them in.
		/// </para>
		/// <para>
		/// Where the context and its provider can combine statements, collections in the selector are loaded with
		/// <see cref="EagerLoadingStrategy.Default"/>, which overrides <see cref="LinqOptions.DefaultEagerLoadingStrategy"/>
		/// and any <c>With*LoadStrategy()</c> call inside the selector; elsewhere the configured strategy applies. Either way
		/// they are explicit loads for <see cref="LinqOptions.ImplicitCollectionLoading"/>.
		/// </para>
		/// <para>
		/// Inside the selector, <c>First()</c> and <c>Single()</c> throw <see cref="InvalidOperationException"/> when they find no
		/// row, also in a query nested in a part.
		/// </para>
		/// <para>
		/// Nested inside another query, a <c>QueryBatch</c> reads as <c>db.Select</c> does there: it is part of the enclosing
		/// command.
		/// </para>
		/// <para>
		/// A provider can refuse a selector whose parts it runs one by one: the parts are read in one statement, which not
		/// every database can express.
		/// </para>
		/// </remarks>
		/// <example>
		/// <code>
		/// var page = db.QueryBatch(() => new
		/// {
		///     Total = products.Count(),
		///     Rows  = products.OrderBy(p => p.Id).Skip(skip).Take(take).ToList(),
		/// });
		/// </code>
		/// </example>
		/// <typeparam name="T">Type of result.</typeparam>
		/// <param name="dataContext">Database connection context.</param>
		/// <param name="selector">The results to read.</param>
		/// <returns>The results.</returns>
		/// <exception cref="LinqToDBException">The context has pending <see cref="IDataContext.QueryHints"/> or <see cref="IDataContext.NextQueryHints"/>, the provider cannot translate the parts as one statement, or an expression in the selector may create a task, which could run a query outside the batch.</exception>
		/// <exception cref="InvalidOperationException">A <c>First()</c> or <c>Single()</c> in the selector found no row, or a part read with <c>Single()</c> or <c>SingleOrDefault()</c> found more than one.</exception>
		/// <seealso cref="CreateQueryBatch(IDataContext)">CreateQueryBatch, for reads added from several call sites.</seealso>
		[Pure]
		public static T QueryBatch<T>(
							this IDataContext dataContext,
			[InstantHandle] Expression<Func<T>> selector)
		{
			ArgumentNullException.ThrowIfNull(dataContext);
			ArgumentNullException.ThrowIfNull(selector);

			var expr = CreateQueryBatchExpression(dataContext, selector);
			var q    = new ExpressionQueryImpl<T>(dataContext, expr);

			return ((IQueryProvider)q).Execute<T>(expr);
		}

		/// <summary>
		/// Runs several reads as one command asynchronously and returns their results.
		/// See <see cref="QueryBatch{T}(IDataContext, Expression{Func{T}})"/>.
		/// </summary>
		/// <typeparam name="T">Type of result.</typeparam>
		/// <param name="dataContext">Database connection context.</param>
		/// <param name="selector">The results to read.</param>
		/// <param name="token">Optional asynchronous operation cancellation token.</param>
		/// <returns>The results.</returns>
		/// <exception cref="LinqToDBException">The context has pending <see cref="IDataContext.QueryHints"/> or <see cref="IDataContext.NextQueryHints"/>, the provider cannot translate the parts as one statement, or an expression in the selector may create a task, which could run a query outside the batch.</exception>
		/// <exception cref="InvalidOperationException">A <c>First()</c> or <c>Single()</c> in the selector found no row, or a part read with <c>Single()</c> or <c>SingleOrDefault()</c> found more than one.</exception>
		/// <exception cref="OperationCanceledException"><paramref name="token"/> is cancelled. A token cancelled before the call sends no command.</exception>
		[Pure]
		[AsyncExtensions.ElementAsync]
		public static Task<T> QueryBatchAsync<T>(
							this IDataContext dataContext,
			[InstantHandle] Expression<Func<T>> selector,
							CancellationToken   token = default)
		{
			ArgumentNullException.ThrowIfNull(dataContext);
			ArgumentNullException.ThrowIfNull(selector);

			var expr = CreateQueryBatchExpression(dataContext, selector);
			var q    = new ExpressionQueryImpl<T>(dataContext, expr);

			return ((IQueryProviderAsync)q).ExecuteAsync<T>(expr, token);
		}

		/// <summary>
		/// Runs two reads as one command. See <see cref="QueryBatch{T}(IDataContext, Expression{Func{T}})"/>.
		/// </summary>
		/// <typeparam name="T1">Type of the first result.</typeparam>
		/// <typeparam name="T2">Type of the second result.</typeparam>
		/// <param name="dataContext">Database connection context.</param>
		/// <param name="result1">First result to read.</param>
		/// <param name="result2">Second result to read.</param>
		/// <returns>The results, in argument order.</returns>
		[Pure]
		public static (T1, T2) QueryBatch<T1, T2>(
							this IDataContext    dataContext,
			[InstantHandle] Expression<Func<T1>> result1,
			[InstantHandle] Expression<Func<T2>> result2)
		{
			return dataContext.QueryBatch(Combine<(T1, T2)>(result1, result2));
		}

		/// <summary>
		/// Runs three reads as one command. See <see cref="QueryBatch{T}(IDataContext, Expression{Func{T}})"/>.
		/// </summary>
		/// <typeparam name="T1">Type of the first result.</typeparam>
		/// <typeparam name="T2">Type of the second result.</typeparam>
		/// <typeparam name="T3">Type of the third result.</typeparam>
		/// <param name="dataContext">Database connection context.</param>
		/// <param name="result1">First result to read.</param>
		/// <param name="result2">Second result to read.</param>
		/// <param name="result3">Third result to read.</param>
		/// <returns>The results, in argument order.</returns>
		[Pure]
		public static (T1, T2, T3) QueryBatch<T1, T2, T3>(
							this IDataContext    dataContext,
			[InstantHandle] Expression<Func<T1>> result1,
			[InstantHandle] Expression<Func<T2>> result2,
			[InstantHandle] Expression<Func<T3>> result3)
		{
			return dataContext.QueryBatch(Combine<(T1, T2, T3)>(result1, result2, result3));
		}

		/// <summary>
		/// Runs four reads as one command. See <see cref="QueryBatch{T}(IDataContext, Expression{Func{T}})"/>.
		/// </summary>
		/// <typeparam name="T1">Type of the first result.</typeparam>
		/// <typeparam name="T2">Type of the second result.</typeparam>
		/// <typeparam name="T3">Type of the third result.</typeparam>
		/// <typeparam name="T4">Type of the fourth result.</typeparam>
		/// <param name="dataContext">Database connection context.</param>
		/// <param name="result1">First result to read.</param>
		/// <param name="result2">Second result to read.</param>
		/// <param name="result3">Third result to read.</param>
		/// <param name="result4">Fourth result to read.</param>
		/// <returns>The results, in argument order.</returns>
		[Pure]
		public static (T1, T2, T3, T4) QueryBatch<T1, T2, T3, T4>(
							this IDataContext    dataContext,
			[InstantHandle] Expression<Func<T1>> result1,
			[InstantHandle] Expression<Func<T2>> result2,
			[InstantHandle] Expression<Func<T3>> result3,
			[InstantHandle] Expression<Func<T4>> result4)
		{
			return dataContext.QueryBatch(Combine<(T1, T2, T3, T4)>(result1, result2, result3, result4));
		}

		/// <summary>
		/// Runs five reads as one command. See <see cref="QueryBatch{T}(IDataContext, Expression{Func{T}})"/>.
		/// </summary>
		/// <typeparam name="T1">Type of the first result.</typeparam>
		/// <typeparam name="T2">Type of the second result.</typeparam>
		/// <typeparam name="T3">Type of the third result.</typeparam>
		/// <typeparam name="T4">Type of the fourth result.</typeparam>
		/// <typeparam name="T5">Type of the fifth result.</typeparam>
		/// <param name="dataContext">Database connection context.</param>
		/// <param name="result1">First result to read.</param>
		/// <param name="result2">Second result to read.</param>
		/// <param name="result3">Third result to read.</param>
		/// <param name="result4">Fourth result to read.</param>
		/// <param name="result5">Fifth result to read.</param>
		/// <returns>The results, in argument order.</returns>
		[Pure]
		public static (T1, T2, T3, T4, T5) QueryBatch<T1, T2, T3, T4, T5>(
							this IDataContext    dataContext,
			[InstantHandle] Expression<Func<T1>> result1,
			[InstantHandle] Expression<Func<T2>> result2,
			[InstantHandle] Expression<Func<T3>> result3,
			[InstantHandle] Expression<Func<T4>> result4,
			[InstantHandle] Expression<Func<T5>> result5)
		{
			return dataContext.QueryBatch(Combine<(T1, T2, T3, T4, T5)>(result1, result2, result3, result4, result5));
		}

		/// <summary>
		/// Runs six reads as one command. See <see cref="QueryBatch{T}(IDataContext, Expression{Func{T}})"/>.
		/// </summary>
		/// <typeparam name="T1">Type of the first result.</typeparam>
		/// <typeparam name="T2">Type of the second result.</typeparam>
		/// <typeparam name="T3">Type of the third result.</typeparam>
		/// <typeparam name="T4">Type of the fourth result.</typeparam>
		/// <typeparam name="T5">Type of the fifth result.</typeparam>
		/// <typeparam name="T6">Type of the sixth result.</typeparam>
		/// <param name="dataContext">Database connection context.</param>
		/// <param name="result1">First result to read.</param>
		/// <param name="result2">Second result to read.</param>
		/// <param name="result3">Third result to read.</param>
		/// <param name="result4">Fourth result to read.</param>
		/// <param name="result5">Fifth result to read.</param>
		/// <param name="result6">Sixth result to read.</param>
		/// <returns>The results, in argument order.</returns>
		[Pure]
		public static (T1, T2, T3, T4, T5, T6) QueryBatch<T1, T2, T3, T4, T5, T6>(
							this IDataContext    dataContext,
			[InstantHandle] Expression<Func<T1>> result1,
			[InstantHandle] Expression<Func<T2>> result2,
			[InstantHandle] Expression<Func<T3>> result3,
			[InstantHandle] Expression<Func<T4>> result4,
			[InstantHandle] Expression<Func<T5>> result5,
			[InstantHandle] Expression<Func<T6>> result6)
		{
			return dataContext.QueryBatch(Combine<(T1, T2, T3, T4, T5, T6)>(result1, result2, result3, result4, result5, result6));
		}

		/// <summary>
		/// Runs seven reads as one command. For more reads, pass one selector that returns an anonymous type or a class to
		/// <see cref="QueryBatch{T}(IDataContext, Expression{Func{T}})"/>.
		/// </summary>
		/// <typeparam name="T1">Type of the first result.</typeparam>
		/// <typeparam name="T2">Type of the second result.</typeparam>
		/// <typeparam name="T3">Type of the third result.</typeparam>
		/// <typeparam name="T4">Type of the fourth result.</typeparam>
		/// <typeparam name="T5">Type of the fifth result.</typeparam>
		/// <typeparam name="T6">Type of the sixth result.</typeparam>
		/// <typeparam name="T7">Type of the seventh result.</typeparam>
		/// <param name="dataContext">Database connection context.</param>
		/// <param name="result1">First result to read.</param>
		/// <param name="result2">Second result to read.</param>
		/// <param name="result3">Third result to read.</param>
		/// <param name="result4">Fourth result to read.</param>
		/// <param name="result5">Fifth result to read.</param>
		/// <param name="result6">Sixth result to read.</param>
		/// <param name="result7">Seventh result to read.</param>
		/// <returns>The results, in argument order.</returns>
		[Pure]
		public static (T1, T2, T3, T4, T5, T6, T7) QueryBatch<T1, T2, T3, T4, T5, T6, T7>(
							this IDataContext    dataContext,
			[InstantHandle] Expression<Func<T1>> result1,
			[InstantHandle] Expression<Func<T2>> result2,
			[InstantHandle] Expression<Func<T3>> result3,
			[InstantHandle] Expression<Func<T4>> result4,
			[InstantHandle] Expression<Func<T5>> result5,
			[InstantHandle] Expression<Func<T6>> result6,
			[InstantHandle] Expression<Func<T7>> result7)
		{
			return dataContext.QueryBatch(Combine<(T1, T2, T3, T4, T5, T6, T7)>(result1, result2, result3, result4, result5, result6, result7));
		}

		/// <summary>
		/// Runs two reads as one command asynchronously. See <see cref="QueryBatch{T}(IDataContext, Expression{Func{T}})"/>.
		/// </summary>
		/// <typeparam name="T1">Type of the first result.</typeparam>
		/// <typeparam name="T2">Type of the second result.</typeparam>
		/// <param name="dataContext">Database connection context.</param>
		/// <param name="result1">First result to read.</param>
		/// <param name="result2">Second result to read.</param>
		/// <param name="token">Optional asynchronous operation cancellation token.</param>
		/// <returns>The results, in argument order.</returns>
		[Pure]
		[AsyncExtensions.ElementAsync]
		public static Task<(T1, T2)> QueryBatchAsync<T1, T2>(
							this IDataContext    dataContext,
			[InstantHandle] Expression<Func<T1>> result1,
			[InstantHandle] Expression<Func<T2>> result2,
							CancellationToken    token = default)
		{
			return dataContext.QueryBatchAsync(Combine<(T1, T2)>(result1, result2), token);
		}

		/// <summary>
		/// Runs three reads as one command asynchronously. See <see cref="QueryBatch{T}(IDataContext, Expression{Func{T}})"/>.
		/// </summary>
		/// <typeparam name="T1">Type of the first result.</typeparam>
		/// <typeparam name="T2">Type of the second result.</typeparam>
		/// <typeparam name="T3">Type of the third result.</typeparam>
		/// <param name="dataContext">Database connection context.</param>
		/// <param name="result1">First result to read.</param>
		/// <param name="result2">Second result to read.</param>
		/// <param name="result3">Third result to read.</param>
		/// <param name="token">Optional asynchronous operation cancellation token.</param>
		/// <returns>The results, in argument order.</returns>
		[Pure]
		[AsyncExtensions.ElementAsync]
		public static Task<(T1, T2, T3)> QueryBatchAsync<T1, T2, T3>(
							this IDataContext    dataContext,
			[InstantHandle] Expression<Func<T1>> result1,
			[InstantHandle] Expression<Func<T2>> result2,
			[InstantHandle] Expression<Func<T3>> result3,
							CancellationToken    token = default)
		{
			return dataContext.QueryBatchAsync(Combine<(T1, T2, T3)>(result1, result2, result3), token);
		}

		/// <summary>
		/// Runs four reads as one command asynchronously. See <see cref="QueryBatch{T}(IDataContext, Expression{Func{T}})"/>.
		/// </summary>
		/// <typeparam name="T1">Type of the first result.</typeparam>
		/// <typeparam name="T2">Type of the second result.</typeparam>
		/// <typeparam name="T3">Type of the third result.</typeparam>
		/// <typeparam name="T4">Type of the fourth result.</typeparam>
		/// <param name="dataContext">Database connection context.</param>
		/// <param name="result1">First result to read.</param>
		/// <param name="result2">Second result to read.</param>
		/// <param name="result3">Third result to read.</param>
		/// <param name="result4">Fourth result to read.</param>
		/// <param name="token">Optional asynchronous operation cancellation token.</param>
		/// <returns>The results, in argument order.</returns>
		[Pure]
		[AsyncExtensions.ElementAsync]
		public static Task<(T1, T2, T3, T4)> QueryBatchAsync<T1, T2, T3, T4>(
							this IDataContext    dataContext,
			[InstantHandle] Expression<Func<T1>> result1,
			[InstantHandle] Expression<Func<T2>> result2,
			[InstantHandle] Expression<Func<T3>> result3,
			[InstantHandle] Expression<Func<T4>> result4,
							CancellationToken    token = default)
		{
			return dataContext.QueryBatchAsync(Combine<(T1, T2, T3, T4)>(result1, result2, result3, result4), token);
		}

		/// <summary>
		/// Runs five reads as one command asynchronously. See <see cref="QueryBatch{T}(IDataContext, Expression{Func{T}})"/>.
		/// </summary>
		/// <typeparam name="T1">Type of the first result.</typeparam>
		/// <typeparam name="T2">Type of the second result.</typeparam>
		/// <typeparam name="T3">Type of the third result.</typeparam>
		/// <typeparam name="T4">Type of the fourth result.</typeparam>
		/// <typeparam name="T5">Type of the fifth result.</typeparam>
		/// <param name="dataContext">Database connection context.</param>
		/// <param name="result1">First result to read.</param>
		/// <param name="result2">Second result to read.</param>
		/// <param name="result3">Third result to read.</param>
		/// <param name="result4">Fourth result to read.</param>
		/// <param name="result5">Fifth result to read.</param>
		/// <param name="token">Optional asynchronous operation cancellation token.</param>
		/// <returns>The results, in argument order.</returns>
		[Pure]
		[AsyncExtensions.ElementAsync]
		public static Task<(T1, T2, T3, T4, T5)> QueryBatchAsync<T1, T2, T3, T4, T5>(
							this IDataContext    dataContext,
			[InstantHandle] Expression<Func<T1>> result1,
			[InstantHandle] Expression<Func<T2>> result2,
			[InstantHandle] Expression<Func<T3>> result3,
			[InstantHandle] Expression<Func<T4>> result4,
			[InstantHandle] Expression<Func<T5>> result5,
							CancellationToken    token = default)
		{
			return dataContext.QueryBatchAsync(Combine<(T1, T2, T3, T4, T5)>(result1, result2, result3, result4, result5), token);
		}

		/// <summary>
		/// Runs six reads as one command asynchronously. See <see cref="QueryBatch{T}(IDataContext, Expression{Func{T}})"/>.
		/// </summary>
		/// <typeparam name="T1">Type of the first result.</typeparam>
		/// <typeparam name="T2">Type of the second result.</typeparam>
		/// <typeparam name="T3">Type of the third result.</typeparam>
		/// <typeparam name="T4">Type of the fourth result.</typeparam>
		/// <typeparam name="T5">Type of the fifth result.</typeparam>
		/// <typeparam name="T6">Type of the sixth result.</typeparam>
		/// <param name="dataContext">Database connection context.</param>
		/// <param name="result1">First result to read.</param>
		/// <param name="result2">Second result to read.</param>
		/// <param name="result3">Third result to read.</param>
		/// <param name="result4">Fourth result to read.</param>
		/// <param name="result5">Fifth result to read.</param>
		/// <param name="result6">Sixth result to read.</param>
		/// <param name="token">Optional asynchronous operation cancellation token.</param>
		/// <returns>The results, in argument order.</returns>
		[Pure]
		[AsyncExtensions.ElementAsync]
		public static Task<(T1, T2, T3, T4, T5, T6)> QueryBatchAsync<T1, T2, T3, T4, T5, T6>(
							this IDataContext    dataContext,
			[InstantHandle] Expression<Func<T1>> result1,
			[InstantHandle] Expression<Func<T2>> result2,
			[InstantHandle] Expression<Func<T3>> result3,
			[InstantHandle] Expression<Func<T4>> result4,
			[InstantHandle] Expression<Func<T5>> result5,
			[InstantHandle] Expression<Func<T6>> result6,
							CancellationToken    token = default)
		{
			return dataContext.QueryBatchAsync(Combine<(T1, T2, T3, T4, T5, T6)>(result1, result2, result3, result4, result5, result6), token);
		}

		/// <summary>
		/// Runs seven reads as one command asynchronously. For more reads, pass one selector that returns an anonymous type or a
		/// class to <see cref="QueryBatchAsync{T}(IDataContext, Expression{Func{T}}, CancellationToken)"/>.
		/// </summary>
		/// <typeparam name="T1">Type of the first result.</typeparam>
		/// <typeparam name="T2">Type of the second result.</typeparam>
		/// <typeparam name="T3">Type of the third result.</typeparam>
		/// <typeparam name="T4">Type of the fourth result.</typeparam>
		/// <typeparam name="T5">Type of the fifth result.</typeparam>
		/// <typeparam name="T6">Type of the sixth result.</typeparam>
		/// <typeparam name="T7">Type of the seventh result.</typeparam>
		/// <param name="dataContext">Database connection context.</param>
		/// <param name="result1">First result to read.</param>
		/// <param name="result2">Second result to read.</param>
		/// <param name="result3">Third result to read.</param>
		/// <param name="result4">Fourth result to read.</param>
		/// <param name="result5">Fifth result to read.</param>
		/// <param name="result6">Sixth result to read.</param>
		/// <param name="result7">Seventh result to read.</param>
		/// <param name="token">Optional asynchronous operation cancellation token.</param>
		/// <returns>The results, in argument order.</returns>
		[Pure]
		[AsyncExtensions.ElementAsync]
		public static Task<(T1, T2, T3, T4, T5, T6, T7)> QueryBatchAsync<T1, T2, T3, T4, T5, T6, T7>(
							this IDataContext    dataContext,
			[InstantHandle] Expression<Func<T1>> result1,
			[InstantHandle] Expression<Func<T2>> result2,
			[InstantHandle] Expression<Func<T3>> result3,
			[InstantHandle] Expression<Func<T4>> result4,
			[InstantHandle] Expression<Func<T5>> result5,
			[InstantHandle] Expression<Func<T6>> result6,
			[InstantHandle] Expression<Func<T7>> result7,
							CancellationToken    token = default)
		{
			return dataContext.QueryBatchAsync(Combine<(T1, T2, T3, T4, T5, T6, T7)>(result1, result2, result3, result4, result5, result6, result7), token);
		}

		/// <summary>
		/// Creates a batch that collects reads from any number of call sites and runs them as one command, as one
		/// <see cref="QueryBatch{T}(IDataContext, Expression{Func{T}})"/> call. See <see cref="QueryBatchBuilder"/>.
		/// </summary>
		/// <example>
		/// <code>
		/// var page  = new Page&lt;Product&gt;();
		/// var batch = db.CreateQueryBatch();
		///
		/// var total = batch.AddRequest(() => db.Products.Count());
		/// batch.AddRequest(() => db.Products.OrderBy(p => p.Id).Skip(skip).Take(take).ToList(), v => page.Rows = v);
		///
		/// await batch.ExecuteAsync(cancellationToken);
		///
		/// page.Total = total.Value;
		/// </code>
		/// </example>
		/// <param name="dataContext">Database connection context the parts are read through.</param>
		/// <returns>An empty batch.</returns>
		[Pure]
		public static QueryBatchBuilder CreateQueryBatch(this IDataContext dataContext)
		{
			ArgumentNullException.ThrowIfNull(dataContext);

			return new QueryBatchBuilder(dataContext);
		}

		internal static MethodCallExpression CreateQueryBatchExpression(IDataContext dataContext, LambdaExpression selector)
		{
			return Expression.Call(
				null,
				Methods.LinqToDB.QueryBatch.MakeGenericMethod(selector.ReturnType),
				SqlQueryRootExpression.Create(dataContext), Expression.Quote(selector));
		}

		static Expression<Func<TTuple>> Combine<TTuple>(params LambdaExpression[] results)
		{
			for (var i = 0; i < results.Length; i++)
			{
				if (results[i] == null)
					throw new ArgumentNullException("result" + (i + 1).ToString(CultureInfo.InvariantCulture));
			}

			return Expression.Lambda<Func<TTuple>>(NewQueryBatchTuple(typeof(TTuple), results.Select(static r => r.Body)));
		}

		// A tuple literal is not allowed in an expression tree (CS8143), so the tuple is built here: one body that
		// constructs the ValueTuple from the result bodies, bound to its Item fields like any projection.
		internal static NewExpression NewQueryBatchTuple(Type tupleType, IEnumerable<Expression> bodies)
		{
			var itemTypes = tupleType.GetGenericArguments();
			var members   = new MemberInfo[itemTypes.Length];

			for (var i = 0; i < members.Length; i++)
				members[i] = tupleType.GetField("Item" + (i + 1).ToString(CultureInfo.InvariantCulture))!;

			return Expression.New(tupleType.GetConstructorEx(itemTypes)!, bodies, members);
		}
	}
}
