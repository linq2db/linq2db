using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB.Data;
using LinqToDB.Internal.Common;

namespace LinqToDB.Internal.DataProvider.SqlCe
{
	public class SqlCeBulkCopy : BasicBulkCopy
	{
		protected override Func<DataOptions, DbDataType, object?, bool>? MultipleRowsConvertToParameter => _convertToParameter;

		// SQL CE gives a NULL decimal parameter the scale 0 and rounds the other values of the UNION ALL column to it, also when
		// the parameter has a precision and a scale. Such a NULL is written as a literal.
		static readonly Func<DataOptions, DbDataType, object?, bool> _convertToParameter =
			static (options, type, value) => options.BulkCopyOptions.UseParameters
				&& !(value.IsNullValue && type.DataType is DataType.Decimal or DataType.VarNumeric);

		// SQL CE types a column of bare NULLs as varbinary, which it cannot convert to float, real or ntext. Every NULL needs
		// the cast, not only the first one: a bare NULL fails next to any cast in the same column of the UNION ALL.
		static DbDataType? GetNullLiteralCastType(DataOptions options, DbDataType type)
		{
			// Only decimal NULLs are literals here. The column can still be a float, so the NULL needs a cast, and a cast to
			// float or real would round the decimal parameters next to it.
			if (options.BulkCopyOptions.UseParameters)
				return new DbDataType(typeof(string), DataType.NVarChar, null, 1);

			var castType = type.DbType is { } dbType ? FromDbType(dbType) : type.DataType;

			// Without the length or precision of the column: SQL CE accepts neither NText(100) nor Float(53).
			return castType switch
			{
				DataType.Double                                 => new DbDataType(type.SystemType, DataType.Double),
				DataType.Single                                 => new DbDataType(type.SystemType, DataType.Single),
				// SQL CE has no text or xml type
				DataType.NText or DataType.Text or DataType.Xml => new DbDataType(type.SystemType, DataType.NText),
				_                                               => null,
			};

			static DataType FromDbType(string dbType)
			{
				if (dbType.StartsWith("ntext", StringComparison.OrdinalIgnoreCase))
					return DataType.NText;

				if (dbType.StartsWith("float", StringComparison.OrdinalIgnoreCase))
					return DataType.Double;

				if (dbType.StartsWith("real", StringComparison.OrdinalIgnoreCase))
					return DataType.Single;

				return DataType.Undefined;
			}
		}

		protected override BulkCopyRowsCopied MultipleRowsCopy<T>(
			ITable<T> table, DataOptions options, IEnumerable<T> source)
		{
			var helper = new MultipleRowsHelper<T>(table, options, MultipleRowsConvertToParameter);
			helper.SuppressCloseAfterUse  = options.BulkCopyOptions.KeepIdentity == true;
			helper.GetNullLiteralCastType = GetNullLiteralCastType;

			if (options.BulkCopyOptions.KeepIdentity == true)
				helper.DataConnection.Execute("SET IDENTITY_INSERT " + helper.TableName + " ON");

			var ret = MultipleRowsCopy2(helper, source, "");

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
			helper.SuppressCloseAfterUse  = options.BulkCopyOptions.KeepIdentity == true;
			helper.GetNullLiteralCastType = GetNullLiteralCastType;

			if (options.BulkCopyOptions.KeepIdentity == true)
				await helper.DataConnection.ExecuteAsync("SET IDENTITY_INSERT " + helper.TableName + " ON", cancellationToken)
					.ConfigureAwait(false);

			var ret = await MultipleRowsCopy2Async(helper, source, "", cancellationToken)
					.ConfigureAwait(false);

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
			helper.SuppressCloseAfterUse  = options.BulkCopyOptions.KeepIdentity == true;
			helper.GetNullLiteralCastType = GetNullLiteralCastType;

			if (options.BulkCopyOptions.KeepIdentity == true)
				await helper.DataConnection.ExecuteAsync("SET IDENTITY_INSERT " + helper.TableName + " ON", cancellationToken)
					.ConfigureAwait(false);

			var ret = await MultipleRowsCopy2Async(helper, source, "", cancellationToken)
					.ConfigureAwait(false);

			if (options.BulkCopyOptions.KeepIdentity == true)
			{
				await helper.DataConnection.ExecuteAsync("SET IDENTITY_INSERT " + helper.TableName + " OFF", cancellationToken)
					.ConfigureAwait(false);

				await CloseConnectionIfNecessaryAsync(helper.OriginalContext).ConfigureAwait(false);
			}

			return ret;
		}
	}
}
