using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Text;

using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.Options;

namespace LinqToDB.DataProvider.Firebird
{
	/// <param name="BulkCopyType">
	/// Default bulk copy mode, used for Firebird by <see cref="DataContextExtensions.BulkCopy{T}(IDataContext, IEnumerable{T})"/>
	/// methods, if mode is not specified explicitly.
	/// Default value: <see cref="BulkCopyType.MultipleRows"/>.
	/// </param>
	/// <param name="IdentifierQuoteMode">
	/// Specifies how identifiers like table and field names should be quoted.
	/// <remarks>
	/// Default value: <see cref="FirebirdIdentifierQuoteMode.Auto"/>.
	/// </remarks>
	/// </param>
	/// <param name="IsLiteralEncodingSupported">
	/// Specifies that Firebird supports literal encoding. Available from version 2.5 and could be used for Dialect 1 databases.
	/// </param>
	/// <param name="IdentifierEncoding">
	/// The connection character set, used to decide which characters a generated alias may keep (the client replaces
	/// the others with <c>?</c>). When <see langword="null"/> (the default) it is taken from the connection string's
	/// <c>charset</c> key, or read from the server when the key is absent. The encoding is applied strictly and trusted
	/// as given; <see cref="System.Text.Encoding.ASCII"/> restores ASCII-only aliases.
	/// If that read fails, generated aliases keep to ASCII and the read is not retried; set this option to choose
	/// the encoding instead.
	/// Default value: <see langword="null"/>.
	/// </param>
	public sealed record FirebirdOptions
	(
		BulkCopyType                BulkCopyType               = BulkCopyType.MultipleRows,
		FirebirdIdentifierQuoteMode IdentifierQuoteMode        = FirebirdIdentifierQuoteMode.Auto,
		bool                        IsLiteralEncodingSupported = true,
		Encoding?                   IdentifierEncoding         = null
		// If you add another parameter here, don't forget to update
		// FirebirdOptions copy constructor and CreateID method.
	)
		: DataProviderOptions<FirebirdOptions>(BulkCopyType)
	{
		public FirebirdOptions() : this(BulkCopyType.MultipleRows)
		{
		}

		FirebirdOptions(FirebirdOptions original) : base(original)
		{
			IdentifierQuoteMode        = original.IdentifierQuoteMode;
			IsLiteralEncodingSupported = original.IsLiteralEncodingSupported;
			IdentifierEncoding         = original.IdentifierEncoding;
		}

		/// <summary>
		/// Binary-compatibility overload of the record's positional constructor: mirrors the
		/// public ctor signature as it was before <see cref="IdentifierEncoding"/> was added.
		/// </summary>
		// TODO: remove in v7
		[EditorBrowsable(EditorBrowsableState.Never)]
		public FirebirdOptions(
			BulkCopyType                BulkCopyType,
			FirebirdIdentifierQuoteMode IdentifierQuoteMode,
			bool                        IsLiteralEncodingSupported)
			: this(BulkCopyType, IdentifierQuoteMode, IsLiteralEncodingSupported, IdentifierEncoding: null)
		{
		}

		/// <summary>
		/// Binary-compatibility overload of the record's <c>Deconstruct</c>: mirrors the
		/// method signature as it was before <see cref="IdentifierEncoding"/> was added.
		/// </summary>
		// TODO: remove in v7
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void Deconstruct(
			out BulkCopyType                BulkCopyType,
			out FirebirdIdentifierQuoteMode IdentifierQuoteMode,
			out bool                        IsLiteralEncodingSupported)
		{
			Deconstruct(out BulkCopyType, out IdentifierQuoteMode, out IsLiteralEncodingSupported, out _);
		}

		protected override IdentifierBuilder CreateID(IdentifierBuilder builder) => builder
			.Add(IdentifierQuoteMode)
			.Add(IsLiteralEncodingSupported)
			.Add(IdentifierEncoding?.CodePage)
			.Add(IdentifierEncoding is { CodePage: 0 } ? IdentifierEncoding : null)
			;

		#region IEquatable implementation

		public bool Equals([NotNullWhen(true)] FirebirdOptions? other)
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
