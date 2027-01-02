using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.SqlQuery;
using LinqToDB.Mapping;
using System.Globalization;

namespace LinqToDB.Internal.DataProvider
{
	public class MultipleRowsHelper<T> : MultipleRowsHelper
		where T : notnull
	{
		public MultipleRowsHelper(ITable<T> table, DataOptions options, Func<DataOptions, DbDataType, object?, bool>? convertToParameter)
			: base(table.DataContext, options, typeof(T), convertToParameter)
		{
			TableName = BasicBulkCopy.GetTableName(SqlBuilder, options.BulkCopyOptions, table);
		}
	}

	public abstract class MultipleRowsHelper
	{
		protected MultipleRowsHelper(IDataContext dataConnection, DataOptions options, Type entityType, Func<DataOptions, DbDataType, object?, bool>? convertToParameter)
		{
			OriginalContext = dataConnection;
			DataConnection  = dataConnection is DataConnection dc
				? dc
				: dataConnection is DataContext dx
					? dx.GetDataConnection()
					: throw new ArgumentException($"Must be of {nameof(DataConnection)} or {nameof(DataContext)} type but was {dataConnection.GetType()}", nameof(dataConnection));

			MappingSchema   = dataConnection.MappingSchema;
			Options         = options;
			SqlBuilder      = DataConnection.DataProvider.CreateSqlBuilder(MappingSchema, DataConnection.Options);
			Descriptor      = MappingSchema.GetEntityDescriptor(entityType, options.ConnectionOptions.OnEntityDescriptorCreated);
			Columns         = Descriptor.Columns
				.Where(c => !c.SkipOnInsert || (c.IsIdentity && options.BulkCopyOptions.KeepIdentity == true))
				.ToArray();
			//TODO: check how to remove SqlDataType here
			ColumnTypes   = Columns.Select(c => new SqlDataType(c).Type).ToArray();
			ParameterName = "p";
			BatchSize     = Math.Max(10, Options.BulkCopyOptions.MaxBatchSize ?? 1000);

			if (convertToParameter != null)
				ConvertToParameter = convertToParameter;
		}

		public readonly ISqlBuilder         SqlBuilder;
		public readonly IDataContext        OriginalContext;
		public readonly DataConnection      DataConnection;
		public readonly MappingSchema       MappingSchema;
		public readonly DataOptions         Options;
		public readonly EntityDescriptor    Descriptor;
		public readonly ColumnDescriptor[]  Columns;
		public readonly DbDataType[]        ColumnTypes;
		public          string?             TableName;
		public readonly string              ParameterName;

		public readonly List<DataParameter> Parameters    = new ();
		public readonly StringBuilder       StringBuilder = new ();
		public readonly BulkCopyRowsCopied  RowsCopied    = new ();

		public int CurrentCount;
		public int ParameterIndex;
		public int HeaderSize;
		public int BatchSize;
		public int LastRowStringIndex;
		public int LastRowParameterIndex;

		private bool _hasSentText;

		private static readonly Func<DataOptions, DbDataType, object?, bool> _defaultConvertToParameter = (o, _, _) => o.BulkCopyOptions.UseParameters;

		public bool SuppressCloseAfterUse { get; set; }

		/// <summary>
		/// Returns the type a <c>NULL</c> literal of a column must be cast to, or <see langword="null"/> to leave it bare.
		/// </summary>
		internal Func<DataOptions, DbDataType, DbDataType?>? GetNullLiteralCastType { get; set; }

		protected Func<DataOptions, DbDataType, object?, bool> ConvertToParameter { get; } = _defaultConvertToParameter;

		public void SetHeader()
		{
			HeaderSize = StringBuilder.Length;
		}

		public virtual void BuildColumns(
			object                                 item,
			bool                                   castParameters                = false,
			bool                                   castAllRows                   = false,
			bool                                   castFirstRowLiteralOnUnionAll = false,
			Func<ColumnDescriptor, bool>?          castLiteral                   = null)
		{
			for (var i = 0; i < Columns.Length; i++)
			{
				var column = Columns[i];
				var type   = ColumnTypes[i];
				var value  = column.GetProviderValue(item);

				var position = StringBuilder.Length;

				if (ConvertToParameter(Options, type, value) || !MappingSchema.TryConvertToSql(StringBuilder, type, Options, value))
				{
					var name = SqlBuilder.ConvertInline(string.Equals(ParameterName, "?", StringComparison.Ordinal) ? ParameterName : string.Create(CultureInfo.InvariantCulture, $"{ParameterName}{++ParameterIndex}"), ConvertType.NameToQueryParameter);

					if (castParameters && (CurrentCount == 0 || castAllRows))
					{
						AddValueCasted(name, type);
					}
					else
					{
						StringBuilder.Append(name);
					}

					if (value is DataParameter dataParameter)
						value = dataParameter.Value;

					Parameters.Add(new DataParameter(
						SqlBuilder.ConvertInline(string.Equals(ParameterName, "?", StringComparison.Ordinal) ? ParameterName : string.Create(CultureInfo.InvariantCulture, $"p{ParameterIndex}"), ConvertType.NameToQueryParameter),
						value, type.DataType, type.DbType)
					{
						Size      = type.Length,
						Precision = type.Precision,
						Scale     = type.Scale,
					});
				}
				else if (GetNullLiteralCastType != null && IsNullLiteral(position) && GetNullLiteralCastType(Options, type) is { } nullType)
				{
					StringBuilder.Length = position;
					AddValueCasted("NULL", nullType);
				}
				else if (castFirstRowLiteralOnUnionAll && CurrentCount == 0 && castLiteral?.Invoke(Columns[i]) != false)
				{
					var literal          = StringBuilder.ToString(position, StringBuilder.Length - position);
					StringBuilder.Length = position;
					AddValueCasted(literal, type);
				}

				StringBuilder.Append(',');
			}

			StringBuilder.Length--;
		}

		private bool IsNullLiteral(int position)
		{
			return StringBuilder.Length - position == 4
				&& string.Equals(StringBuilder.ToString(position, 4), "NULL", StringComparison.Ordinal);
		}

		private void AddValueCasted(string sql, DbDataType type)
		{
			StringBuilder.Append("CAST(");
			StringBuilder.Append(sql);
			StringBuilder.Append(" AS ");
			SqlBuilder.BuildDataType(StringBuilder, type);
			StringBuilder.Append(')');
		}

		public bool Execute() => ExecuteCore(keepText: false);

		/// <summary>
		/// Same as <see cref="Execute"/>, but leaves the sent text in <see cref="StringBuilder"/>, because cutting a long
		/// builder allocates an array of its whole capacity. The caller must call <see cref="RemoveSentText"/> before it adds
		/// the next row.
		/// </summary>
		internal bool ExecuteBatch() => ExecuteCore(keepText: true);

		/// <summary>
		/// Cuts <see cref="StringBuilder"/> back to the header if <see cref="ExecuteBatch"/> or <see cref="ExecuteBatchAsync"/>
		/// left the text of a sent batch in it.
		/// </summary>
		internal void RemoveSentText()
		{
			if (_hasSentText)
			{
				_hasSentText         = false;
				StringBuilder.Length = HeaderSize;
			}
		}

		private bool ExecuteCore(bool keepText)
		{
			var commandSql = StringBuilder.AppendLine().ToString();
			var parameters = Parameters.ToArray();

			DataConnection.Execute(commandSql, parameters);

			if (Options.BulkCopyOptions.RowsCopiedCallback != null)
			{
				Options.BulkCopyOptions.RowsCopiedCallback(RowsCopied);

				if (RowsCopied.Abort)
					return false;
			}

			Parameters.Clear();
			ParameterIndex        = 0;
			CurrentCount          = 0;
			LastRowParameterIndex = 0;
			LastRowStringIndex    = HeaderSize;
			_hasSentText          = true;

			if (!keepText)
				RemoveSentText();

			return true;
		}

		internal bool ExecuteCustom(Func<DataConnection, string, DataParameter[], int> customExecute)
		{
			var commandSql = StringBuilder.AppendLine().ToString();
			var parameters = Parameters.ToArray();

			customExecute(DataConnection, commandSql, parameters);

			if (Options.BulkCopyOptions.RowsCopiedCallback != null)
			{
				Options.BulkCopyOptions.RowsCopiedCallback(RowsCopied);

				if (RowsCopied.Abort)
					return false;
			}

			Parameters.Clear();
			ParameterIndex        = 0;
			CurrentCount          = 0;
			LastRowParameterIndex = 0;
			LastRowStringIndex    = HeaderSize;
			StringBuilder.Length  = HeaderSize;

			return true;
		}

		public Task<bool> ExecuteAsync(CancellationToken cancellationToken) => ExecuteCoreAsync(keepText: false, cancellationToken);

		/// <summary>
		/// Same as <see cref="ExecuteAsync"/>, but leaves the sent text in <see cref="StringBuilder"/>, see <see cref="ExecuteBatch"/>.
		/// </summary>
		internal Task<bool> ExecuteBatchAsync(CancellationToken cancellationToken) => ExecuteCoreAsync(keepText: true, cancellationToken);

		private async Task<bool> ExecuteCoreAsync(bool keepText, CancellationToken cancellationToken)
		{
			await DataConnection.ExecuteAsync(StringBuilder.AppendLine().ToString(), cancellationToken, Parameters.ToArray())
				.ConfigureAwait(false);

			if (Options.BulkCopyOptions.RowsCopiedCallback != null)
			{
				Options.BulkCopyOptions.RowsCopiedCallback(RowsCopied);

				if (RowsCopied.Abort)
					return false;
			}

			Parameters.Clear();

			ParameterIndex        = 0;
			CurrentCount          = 0;
			LastRowParameterIndex = 0;
			LastRowStringIndex    = HeaderSize;
			_hasSentText          = true;

			if (!keepText)
				RemoveSentText();

			return true;
		}
	}
}
