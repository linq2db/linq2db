using System;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Threading.Tasks;

namespace LinqToDB.Data
{
	public partial class DataConnection
	{
		/// <summary>
		/// Best-effort reset of connection session state that a failed command left behind, e.g. the
		/// <c>SET IDENTITY_INSERT table ON</c> of SQL Server and Sybase, which otherwise stays on for the
		/// lifetime of the physical connection when an error aborted the batch before its own <c>OFF</c> ran,
		/// or the command timed out or was cancelled.
		/// </summary>
		/// <remarks>
		/// <para>
		/// Runs only while the connection is open: closing the connection (returning it to the pool) resets the session
		/// anyway. A failure of the reset itself is traced as a warning and swallowed: callers rethrow the original
		/// exception, which must not be masked.
		/// </para>
		/// <para>
		/// Runs as a separate command that bypasses the command, exception interceptors and the retry policy on purpose:
		/// a command interceptor may answer a command without sending it to the server (the reset must reach it), and an
		/// exception interceptor or a retry would act on the reset's failure as on the user's command, while the caller
		/// is about to rethrow the original exception. The cost: SQL text rewritten by a command interceptor (e.g. a
		/// table name per tenant) is not applied to the reset; it then fails and is only traced.
		/// </para>
		/// </remarks>
		internal void TryResetSessionState(string sql)
		{
			if (_connection is not { State: ConnectionState.Open } connection)
				return;

			var startTime = DateTime.UtcNow;
			var stopwatch = Stopwatch.StartNew();

			DbCommand? command = null;

			try
			{
				command = CreateSessionResetCommand(connection.Connection, sql);

				TraceSessionReset(TraceInfoStep.BeforeExecute, command, startTime, stopwatch, false, null);

				command.ExecuteNonQuery();

				TraceSessionReset(TraceInfoStep.AfterExecute, command, startTime, stopwatch, false, null);
			}
			catch (Exception ex)
			{
				TraceSessionReset(TraceInfoStep.Error, command, startTime, stopwatch, false, ex);
			}
			finally
			{
				if (command != null)
					DataProvider.DisposeCommand(command);
			}
		}

		/// <inheritdoc cref="TryResetSessionState(string)"/>
		internal async Task TryResetSessionStateAsync(string sql)
		{
			if (_connection is not { State: ConnectionState.Open } connection)
				return;

			var startTime = DateTime.UtcNow;
			var stopwatch = Stopwatch.StartNew();

			DbCommand? command = null;

			try
			{
				command = CreateSessionResetCommand(connection.Connection, sql);

				TraceSessionReset(TraceInfoStep.BeforeExecute, command, startTime, stopwatch, true, null);

				// No cancellation token on purpose: the reset typically follows a cancelled command.
				await command.ExecuteNonQueryAsync().ConfigureAwait(false);

				TraceSessionReset(TraceInfoStep.AfterExecute, command, startTime, stopwatch, true, null);
			}
			catch (Exception ex)
			{
				TraceSessionReset(TraceInfoStep.Error, command, startTime, stopwatch, true, ex);
			}
			finally
			{
				if (command != null)
					await DataProvider.DisposeCommandAsync(command).ConfigureAwait(false);
			}
		}

		DbCommand CreateSessionResetCommand(DbConnection connection, string sql)
		{
			var command = connection.CreateCommand();

			command.CommandText = sql;

			if (_commandTimeout.HasValue)
				command.CommandTimeout = _commandTimeout.Value;

			// A transaction the server has already rolled back (e.g. after an error under XACT_ABORT ON) reports no
			// connection; assigning it to the command would fail the reset.
			if (TransactionAsync?.Transaction is { Connection: not null } transaction)
				command.Transaction = transaction;

			return command;
		}

		// The usual BeforeExecute / AfterExecute pair; a failed reset is an Error step at warning level, so that it does not
		// read as a second failure of the user's command (whose own error has been traced already).
		void TraceSessionReset(TraceInfoStep step, DbCommand? command, DateTime startTime, Stopwatch stopwatch, bool isAsync, Exception? exception)
		{
			try
			{
				var traceLevel = step == TraceInfoStep.Error ? TraceLevel.Warning : TraceLevel.Info;

				if (TraceSwitchConnection.Level < traceLevel)
					return;

				OnTraceConnection(new TraceInfo(this, step, TraceOperation.ExecuteNonQuery, isAsync)
				{
					TraceLevel    = traceLevel,
					StartTime     = startTime,
					ExecutionTime = step == TraceInfoStep.BeforeExecute ? null : stopwatch.Elapsed,
					Command       = command,
					Exception     = exception,
				});
			}
			catch
			{
				// a failing trace listener must not mask the exception the caller is about to rethrow
			}
		}
	}
}
