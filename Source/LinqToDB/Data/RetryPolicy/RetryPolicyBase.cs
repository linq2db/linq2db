// BASEDON: https://github.com/aspnet/EntityFramework/blob/dev/src/EFCore/Storage/ExecutionStrategy.cs

// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace LinqToDB.Data.RetryPolicy
{
	public abstract class RetryPolicyBase : IRetryPolicy
	{

		/// <summary>
		/// Creates a new instance of <see cref="RetryPolicyBase" />.
		/// </summary>
		/// <param name="maxRetryCount">The maximum number of retry attempts. </param>
		/// <param name="maxRetryDelay">The maximum delay in milliseconds between retries. </param>
		/// <param name="randomFactor">The maximum random factor. </param>
		/// <param name="exponentialBase">The base for the exponential function used to compute the delay between retries. </param>
		/// <param name="coefficient">The coefficient for the exponential function used to compute the delay between retries. </param>
		protected RetryPolicyBase(int maxRetryCount, TimeSpan maxRetryDelay, double randomFactor, double exponentialBase, TimeSpan coefficient)
		{
			ArgumentOutOfRangeException.ThrowIfNegative(maxRetryCount);
			ArgumentOutOfRangeException.ThrowIfNegative(maxRetryDelay.TotalMilliseconds, nameof(maxRetryDelay));
			ArgumentOutOfRangeException.ThrowIfLessThan(randomFactor, 1.0);
			ArgumentOutOfRangeException.ThrowIfLessThan(exponentialBase, 1.0);
			ArgumentOutOfRangeException.ThrowIfNegative(coefficient.TotalMilliseconds, nameof(coefficient));

			MaxRetryCount   = maxRetryCount;
			MaxRetryDelay   = maxRetryDelay;
			RandomFactor    = randomFactor;
			ExponentialBase = exponentialBase;
			Coefficient     = coefficient;

			Random          = new Random();
		}

		// One instance can be shared by every connection created from the same options (UseRetryPolicy(instance)),
		// so the per-execution state lives in the current execution flow, not in the instance.
		readonly AsyncLocal<List<Exception>?> _exceptionsEncountered = new ();

		// What ExceptionsEncountered returns when no execution is in progress on the current flow (a derived policy reads
		// the count after a query, or runs its own retry loop): a list of the instance, as before, so that reading the
		// property never writes to the caller's execution context and nothing added to the list is lost.
		List<Exception>? _exceptionsOutsideExecution;

		List<Exception> GetExceptionsOutsideExecution()
		{
			var exceptions = Volatile.Read(ref _exceptionsOutsideExecution);

			if (exceptions == null)
			{
				exceptions = new List<Exception>();
				exceptions = Interlocked.CompareExchange(ref _exceptionsOutsideExecution, exceptions, null) ?? exceptions;
			}

			return exceptions;
		}

		/// <summary>
		/// The maximum random factor, must not be lesser than 1.
		/// </summary>
		public double   RandomFactor    { get; }

		/// <summary>
		/// The base for the exponential function used to compute the delay between retries, must not be lesser than 1.
		/// </summary>
		public double   ExponentialBase { get; }

		/// <summary>
		/// The coefficient for the exponential function used to compute the delay between retries, must be nonnegative.
		/// </summary>
		public TimeSpan Coefficient     { get; }

		/// <summary>
		/// The list of exceptions that caused the operation to be retried so far, for the execution in progress
		/// on the current execution flow.
		/// It is meaningful only inside <see cref="ShouldRetryOn"/>, <see cref="GetNextDelay"/> and <see cref="OnRetry"/>
		/// of that execution: once <c>Execute</c> or <c>ExecuteAsync</c> has returned, it is not the list of the last execution.
		/// </summary>
		protected virtual List<Exception> ExceptionsEncountered => _exceptionsEncountered.Value ?? GetExceptionsOutsideExecution();

		/// <summary>
		/// A pseudo-random number generator that can be used to vary the delay between retries.
		/// One instance is used by all executions of the policy, which can run concurrently, so a derived policy
		/// has to lock it before using it (as <see cref="GetNextDelay"/> does).
		/// </summary>
		protected virtual Random Random { get; }

		/// <summary>
		/// The maximum number of retry attempts.
		/// </summary>
		protected virtual int MaxRetryCount { get; }

		/// <summary>
		/// The maximum delay in milliseconds between retries.
		/// </summary>
		protected virtual TimeSpan MaxRetryDelay { get; }

		static readonly AsyncLocal<bool> _suspended = new ();

		/// <summary>
		/// Indicates whether the strategy is suspended. The strategy is typically suspending while executing to avoid
		/// recursive execution from nested operations.
		/// </summary>
		protected static bool Suspended
		{
			get => _suspended.Value;
			set => _suspended.Value = value;
		}

		/// <summary>
		/// Executes the specified operation and returns the result.
		/// </summary>
		/// <param name="operation">
		/// A delegate representing an executable operation that returns the result of type <typeparamref name="TResult" />.
		/// </param>
		/// <typeparam name="TResult">The return type of <paramref name="operation" />.</typeparam>
		/// <returns>The result from the operation. </returns>
		public virtual TResult Execute<TResult>(Func<TResult> operation)
		{
			if (Suspended)
				return operation();

			var outer = _exceptionsEncountered.Value;

			try
			{
				StartExecution();

				return ExecuteImplementation(operation);
			}
			finally
			{
				// leave the caller's execution context as it was found: with a policy per connection it would otherwise keep an entry per instance
				_exceptionsEncountered.Value = outer;
			}
		}

		public virtual void Execute(Action operation)
		{
			if (Suspended)
			{
				operation();
			}
			else
			{
				var outer = _exceptionsEncountered.Value;

				try
				{
					StartExecution();

					ExecuteImplementation(() => { operation(); return 0; });
				}
				finally
				{
					// leave the caller's execution context as it was found: with a policy per connection it would otherwise keep an entry per instance
					_exceptionsEncountered.Value = outer;
				}
			}
		}

		TResult ExecuteImplementation<TResult>(Func<TResult> operation)
		{
			while (true)
			{
				TimeSpan? delay;

				try
				{
					Suspended = true;
					var result = operation();
					Suspended = false;
					return result;
				}
				catch (Exception ex)
				{
					Suspended = false;
					if (!ShouldRetryOn(ex))
						throw;

					ExceptionsEncountered.Add(ex);

					delay = GetNextDelay(ex);
					if (delay == null)
						throw;

					OnRetry();
				}

				using var waitEvent = new ManualResetEventSlim(false);
				waitEvent.WaitHandle.WaitOne(delay.Value);
			}
		}

		/// <summary>
		///     Executes the specified asynchronous operation and returns the result.
		/// </summary>
		/// <param name="operation">
		///     A function that returns a started task of type <typeparamref name="TResult" />.
		/// </param>
		/// <param name="cancellationToken">
		///     A cancellation token used to cancel the retry operation, but not operations that are already in flight
		///     or that already completed successfully.
		/// </param>
		/// <typeparam name="TResult"> The result type of the <see cref="Task{TResult}" /> returned by <paramref name="operation" />. </typeparam>
		/// <returns>
		///     A task that will run to completion if the original task completes successfully (either the
		///     first time or after retrying transient failures). If the task fails with a non-transient error or
		///     the retry limit is reached, the returned task will become faulted and the exception must be observed.
		/// </returns>
		public virtual Task<TResult> ExecuteAsync<TResult>(Func<CancellationToken, Task<TResult>> operation,
			CancellationToken cancellationToken = default(CancellationToken))
		{
			if (Suspended)
				return operation(cancellationToken);

			return ExecuteImplementationAsync(operation, cancellationToken);
		}

		public async Task ExecuteAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken = new CancellationToken())
		{
			if (Suspended)
			{
				await operation(cancellationToken).ConfigureAwait(false);
				return;
			}

			await ExecuteImplementationAsync(async ct => { await operation(ct).ConfigureAwait(false); return 0; }, cancellationToken).ConfigureAwait(false);
		}

		async Task<TResult> ExecuteImplementationAsync<TResult>(
			Func<CancellationToken,
			Task<TResult>> operation,
			CancellationToken cancellationToken)
		{
			// inside the async method, so the write stays in this execution's context and never reaches the caller's
			StartExecution();

			while (true)
			{
				cancellationToken.ThrowIfCancellationRequested();

				TimeSpan? delay;

				try
				{
					Suspended = true;
					var result = await operation(cancellationToken).ConfigureAwait(false);
					Suspended = false;
					return result;
				}
				catch (Exception ex)
				{
					Suspended = false;

					if (!ShouldRetryOn(ex))
						throw;

					ExceptionsEncountered.Add(ex);

					delay = GetNextDelay(ex);
					if (delay == null)
						throw;

					OnRetry();
				}

				await Task.Delay(delay.Value, cancellationToken).ConfigureAwait(false);
			}
		}

		void StartExecution()
		{
			// a new list, not Clear(): a flow started from another execution's flow inherits that execution's list.
			// Set here and not in OnFirstExecution, so that an override without a call to the base method still gets its own list
			_exceptionsEncountered.Value = new List<Exception>();

			OnFirstExecution();
		}

		/// <summary>
		///     Method called before the first operation execution
		/// </summary>
		protected virtual void OnFirstExecution()
		{
			// the list of this execution is new and empty; a derived policy that overrides ExceptionsEncountered
			// with its own list gets it cleared here
			ExceptionsEncountered.Clear();
		}

		/// <summary>
		///     Method called before retrying the operation execution
		/// </summary>
		protected virtual void OnRetry()
		{}

		/// <summary>
		///     Determines whether the operation should be retried and the delay before the next attempt.
		/// </summary>
		/// <param name="lastException"> The exception thrown during the last execution attempt. </param>
		/// <returns>
		///     Returns the delay indicating how long to wait for before the next execution attempt if the operation should be retried;
		///     <see langword="null"/> otherwise
		/// </returns>
		protected virtual TimeSpan? GetNextDelay(Exception lastException)
		{
			var currentRetryCount = ExceptionsEncountered.Count - 1;

			if (currentRetryCount < MaxRetryCount)
			{
				var    random = Random;
				double randomValue;

				// System.Random is not thread-safe and the policy instance can be shared between connections
				lock (random)
					randomValue = random.NextDouble();

				var delta =
					(Math.Pow(ExponentialBase, currentRetryCount) - 1.0) *
					(1.0 + randomValue * (RandomFactor - 1.0));

				var delay = Math.Min(
					Coefficient.TotalMilliseconds * delta,
					MaxRetryDelay.TotalMilliseconds);

				return TimeSpan.FromMilliseconds(delay);
			}

			return null;
		}

		/// <summary>
		///     Determines whether the specified exception represents a transient failure that can be compensated by a retry.
		/// </summary>
		/// <param name="exception"> The exception object to be verified. </param>
		/// <returns>
		///     <see langword="true"/> if the specified exception is considered as transient, otherwise <see langword="false"/>.
		/// </returns>
		protected abstract bool ShouldRetryOn(Exception exception);
	}
}
