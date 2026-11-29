using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Text;

using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.Options;

namespace LinqToDB.DataProvider.PostgreSQL
{
	/// <param name="BulkCopyType">
	/// Default bulk copy mode, used for PostgreSQL by <see cref="DataContextExtensions.BulkCopy{T}(IDataContext, IEnumerable{T})"/>
	/// methods, if mode is not specified explicitly.
	/// Default value: <see cref="BulkCopyType.MultipleRows"/>.
	/// </param>
	/// <param name="NormalizeTimestampData">
	/// Enables normalization of <see cref="DateTime"/> and <see cref="DateTimeOffset"/> data, passed to query
	/// as parameter or passed to <see cref="DataContextExtensions.BulkCopy{T}(ITable{T}, IEnumerable{T})"/> APIs,
	/// to comform with Npgsql 6 requerements:
	/// <list type="bullet">
	/// <item>convert <see cref="DateTimeOffset"/> value to UTC value with zero <see cref="DateTimeOffset.Offset"/></item>
	/// <item>Use <see cref="DateTimeKind.Utc"/> for <see cref="DateTime"/> timestamptz values</item>
	/// <item>Use <see cref="DateTimeKind.Unspecified"/> for <see cref="DateTime"/> timestamp values with <see cref="DateTimeKind.Utc"/> kind</item>
	/// </list>
	/// Default value: <see langword="true"/>.
	/// </param>
	/// <param name="IdentifierQuoteMode">
	/// Specify identifiers quotation logic for SQL generation.
	/// Default value: <see cref="PostgreSQLIdentifierQuoteMode.Auto"/>.
	/// </param>
	/// <param name="IdentifierEncoding">
	/// The database's server encoding, used to decide which characters a generated alias may keep and how many bytes
	/// a generated name takes. When set, linq2db does not query the database for it; when <see langword="null"/> (the
	/// default) it reads <c>server_encoding</c> once per connection string. The encoding is applied strictly and trusted
	/// as given; <see cref="System.Text.Encoding.ASCII"/> restores ASCII-only aliases.
	/// If that read fails, generated aliases keep to ASCII and the read is not retried; set this option to choose
	/// the encoding instead.
	/// Default value: <see langword="null"/>.
	/// </param>
	public sealed record PostgreSQLOptions
	(
		BulkCopyType                  BulkCopyType           = BulkCopyType.MultipleRows,
		bool                          NormalizeTimestampData = true,
		PostgreSQLIdentifierQuoteMode IdentifierQuoteMode    = PostgreSQLIdentifierQuoteMode.Auto,
		Encoding?                     IdentifierEncoding     = null
		// If you add another parameter here, don't forget to update
		// PostgreSQLOptions copy constructor and CreateID method.
	)
		: DataProviderOptions<PostgreSQLOptions>(BulkCopyType)
	{
		public PostgreSQLOptions() : this(BulkCopyType.MultipleRows)
		{
		}

		PostgreSQLOptions(PostgreSQLOptions original) : base(original)
		{
			NormalizeTimestampData = original.NormalizeTimestampData;
			IdentifierQuoteMode    = original.IdentifierQuoteMode;
			IdentifierEncoding     = original.IdentifierEncoding;
		}

		/// <summary>
		/// Binary-compatibility overload of the record's positional constructor: mirrors the
		/// public ctor signature as it was before <see cref="IdentifierEncoding"/> was added.
		/// </summary>
		// TODO: remove in v7
		[EditorBrowsable(EditorBrowsableState.Never)]
		public PostgreSQLOptions(
			BulkCopyType                  BulkCopyType,
			bool                          NormalizeTimestampData,
			PostgreSQLIdentifierQuoteMode IdentifierQuoteMode)
			: this(BulkCopyType, NormalizeTimestampData, IdentifierQuoteMode, IdentifierEncoding: null)
		{
		}

		/// <summary>
		/// Binary-compatibility overload of the record's <c>Deconstruct</c>: mirrors the
		/// method signature as it was before <see cref="IdentifierEncoding"/> was added.
		/// </summary>
		// TODO: remove in v7
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void Deconstruct(
			out BulkCopyType                  BulkCopyType,
			out bool                          NormalizeTimestampData,
			out PostgreSQLIdentifierQuoteMode IdentifierQuoteMode)
		{
			Deconstruct(out BulkCopyType, out NormalizeTimestampData, out IdentifierQuoteMode, out _);
		}

		protected override IdentifierBuilder CreateID(IdentifierBuilder builder) => builder
			.Add(NormalizeTimestampData)
			.Add(IdentifierQuoteMode)
			.Add(IdentifierEncoding?.CodePage)
			.Add(IdentifierEncoding is { CodePage: 0 } ? IdentifierEncoding : null)
			;

		#region IEquatable implementation

		public bool Equals([NotNullWhen(true)] PostgreSQLOptions? other)
		{
			if (ReferenceEquals(null, other)) return false;
			if (ReferenceEquals(this, other)) return true;

			return ((IOptionSet)this).ConfigurationID == ((IOptionSet)other).ConfigurationID;
		}

		public override int GetHashCode()
		{
			return ((IOptionSet)this).ConfigurationID;
		}

		#endregion
	}
}
