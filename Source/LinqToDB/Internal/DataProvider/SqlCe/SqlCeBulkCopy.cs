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
			finally
			{
				if (options.BulkCopyOptions.KeepIdentity == true)
					helper.DataConnection.Execute("SET IDENTITY_INSERT " + helper.TableName + " OFF");
			}

			if (options.BulkCopyOptions.KeepIdentity == true)
				CloseConnectionIfNecessary(helper.OriginalContext);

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
			finally
			{
				if (options.BulkCopyOptions.KeepIdentity == true)
					await helper.DataConnection.ExecuteAsync("SET IDENTITY_INSERT " + helper.TableName + " OFF", CancellationToken.None)
						.ConfigureAwait(false);
			}

			if (options.BulkCopyOptions.KeepIdentity == true)
				await CloseConnectionIfNecessaryAsync(helper.OriginalContext).ConfigureAwait(false);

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
			finally
			{
				if (options.BulkCopyOptions.KeepIdentity == true)
					await helper.DataConnection.ExecuteAsync("SET IDENTITY_INSERT " + helper.TableName + " OFF", CancellationToken.None)
						.ConfigureAwait(false);
			}

			if (options.BulkCopyOptions.KeepIdentity == true)
				await CloseConnectionIfNecessaryAsync(helper.OriginalContext).ConfigureAwait(false);

			return ret;
		}
	}
}
