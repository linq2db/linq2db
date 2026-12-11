using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB.Data;

namespace LinqToDB.Internal.DataProvider.SqlCe
{
	public class SqlCeBulkCopy : BasicBulkCopy
	{
		protected override BulkCopyRowsCopied MultipleRowsCopy<T>(
			ITable<T> table, DataOptions options, IEnumerable<T> source)
		{
			var helper = new MultipleRowsHelper<T>(table, options, MultipleRowsConvertToParameter);
			helper.SuppressCloseAfterUse = options.BulkCopyOptions.KeepIdentity == true;

			if (options.BulkCopyOptions.KeepIdentity == true)
				helper.DataConnection.Execute("SET IDENTITY_INSERT " + helper.TableName + " ON");

			BulkCopyRowsCopied ret;

			try
			{
				ret = MultipleRowsCopy2(helper, source, "");
			}
			catch when (options.BulkCopyOptions.KeepIdentity == true)
			{
				TurnIdentityInsertOff(helper.DataConnection, helper.TableName);
				throw;
			}

			if (options.BulkCopyOptions.KeepIdentity == true)
			{
				helper.DataConnection.Execute("SET IDENTITY_INSERT " + helper.TableName + " OFF");

				CloseConnectionIfNecessary(helper.OriginalContext);
			}

			return ret;
		}

		protected override async Task<BulkCopyRowsCopied> MultipleRowsCopyAsync<T>(
			ITable<T> table, DataOptions options, IEnumerable<T> source, CancellationToken cancellationToken)
		{
			var helper = new MultipleRowsHelper<T>(table, options, MultipleRowsConvertToParameter);
			helper.SuppressCloseAfterUse = options.BulkCopyOptions.KeepIdentity == true;

			if (options.BulkCopyOptions.KeepIdentity == true)
				await helper.DataConnection.ExecuteAsync("SET IDENTITY_INSERT " + helper.TableName + " ON", cancellationToken)
					.ConfigureAwait(false);

			BulkCopyRowsCopied ret;

			try
			{
				ret = await MultipleRowsCopy2Async(helper, source, "", cancellationToken)
					.ConfigureAwait(false);
			}
			catch when (options.BulkCopyOptions.KeepIdentity == true)
			{
				await TurnIdentityInsertOffAsync(helper.DataConnection, helper.TableName).ConfigureAwait(false);
				throw;
			}

			if (options.BulkCopyOptions.KeepIdentity == true)
			{
				await helper.DataConnection.ExecuteAsync("SET IDENTITY_INSERT " + helper.TableName + " OFF", cancellationToken)
					.ConfigureAwait(false);

				await CloseConnectionIfNecessaryAsync(helper.OriginalContext).ConfigureAwait(false);
			}

			return ret;
		}

		protected override async Task<BulkCopyRowsCopied> MultipleRowsCopyAsync<T>(
			ITable<T> table, DataOptions options, IAsyncEnumerable<T> source, CancellationToken cancellationToken)
		{
			var helper = new MultipleRowsHelper<T>(table, options, MultipleRowsConvertToParameter);
			helper.SuppressCloseAfterUse = options.BulkCopyOptions.KeepIdentity == true;

			if (options.BulkCopyOptions.KeepIdentity == true)
				await helper.DataConnection.ExecuteAsync("SET IDENTITY_INSERT " + helper.TableName + " ON", cancellationToken)
					.ConfigureAwait(false);

			BulkCopyRowsCopied ret;

			try
			{
				ret = await MultipleRowsCopy2Async(helper, source, "", cancellationToken)
					.ConfigureAwait(false);
			}
			catch when (options.BulkCopyOptions.KeepIdentity == true)
			{
				await TurnIdentityInsertOffAsync(helper.DataConnection, helper.TableName).ConfigureAwait(false);
				throw;
			}

			if (options.BulkCopyOptions.KeepIdentity == true)
			{
				await helper.DataConnection.ExecuteAsync("SET IDENTITY_INSERT " + helper.TableName + " OFF", cancellationToken)
					.ConfigureAwait(false);

				await CloseConnectionIfNecessaryAsync(helper.OriginalContext).ConfigureAwait(false);
			}

			return ret;
		}

		// The rows are copied by commands of their own between SET IDENTITY_INSERT ON and OFF. When the copy fails,
		// IDENTITY_INSERT is turned off before the error is rethrown, or it would stay on for the rest of the session.
		// A failure of that command is ignored, so that it cannot hide the copy's own error.
		static void TurnIdentityInsertOff(DataConnection dataConnection, string? tableName)
		{
			try
			{
				dataConnection.Execute("SET IDENTITY_INSERT " + tableName + " OFF");
			}
			catch
			{
				// the copy's error is rethrown by the caller
			}
		}

		// No cancellation token: the copy may have failed because it was cancelled.
		static async Task TurnIdentityInsertOffAsync(DataConnection dataConnection, string? tableName)
		{
			try
			{
				await dataConnection.ExecuteAsync("SET IDENTITY_INSERT " + tableName + " OFF", CancellationToken.None)
					.ConfigureAwait(false);
			}
			catch
			{
				// the copy's error is rethrown by the caller
			}
		}
	}
}
