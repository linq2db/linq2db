using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Text;

using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.Options;

namespace LinqToDB.DataProvider.DB2
{
	/// <param name="BulkCopyType">
	/// Default bulk copy mode, used for DB2 by <see cref="DataContextExtensions.BulkCopy{T}(IDataContext, IEnumerable{T})"/>
	/// methods, if mode is not specified explicitly.
	/// Default value: <see cref="BulkCopyType.MultipleRows"/>.
	/// </param>
	/// <param name="IdentifierQuoteMode">
	/// Identifier quotation logic for SQL generation.
	/// Default value: <see cref="DB2IdentifierQuoteMode.Auto"/>.
	/// </param>
	/// <param name="IdentifierEncoding">
	/// The database code page's encoding, used to decide which characters a generated alias may keep and how many
	/// bytes a generated name takes. When <see langword="null"/> (the default) linq2db reads the LUW database
	/// configuration (<c>codepage</c>) once per connection string; DB2 for z/OS is not read and keeps ASCII aliases
	/// unless this is set. The encoding is applied strictly and trusted as given.
	/// If that read fails, generated aliases keep to ASCII and the read is not retried; set this option to choose
	/// the encoding instead.
	/// Default value: <see langword="null"/>.
	/// </param>
	public sealed record DB2Options
	(
		BulkCopyType           BulkCopyType        = BulkCopyType.MultipleRows,
		DB2IdentifierQuoteMode IdentifierQuoteMode = DB2IdentifierQuoteMode.Auto,
		Encoding?              IdentifierEncoding  = null
		// If you add another parameter here, don't forget to update
		// DB2Options copy constructor and CreateID method.
	)
		: DataProviderOptions<DB2Options>(BulkCopyType)
	{
		public DB2Options() : this(BulkCopyType.MultipleRows)
		{
		}

		DB2Options(DB2Options original) : base(original)
		{
			IdentifierQuoteMode = original.IdentifierQuoteMode;
			IdentifierEncoding  = original.IdentifierEncoding;
		}

		/// <summary>
		/// Binary-compatibility overload of the record's positional constructor: mirrors the
		/// public ctor signature as it was before <see cref="IdentifierEncoding"/> was added.
		/// </summary>
		// TODO: remove in v7
		[EditorBrowsable(EditorBrowsableState.Never)]
		public DB2Options(
			BulkCopyType           BulkCopyType,
			DB2IdentifierQuoteMode IdentifierQuoteMode)
			: this(BulkCopyType, IdentifierQuoteMode, IdentifierEncoding: null)
		{
		}

		/// <summary>
		/// Binary-compatibility overload of the record's <c>Deconstruct</c>: mirrors the
		/// method signature as it was before <see cref="IdentifierEncoding"/> was added.
		/// </summary>
		// TODO: remove in v7
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void Deconstruct(
			out BulkCopyType           BulkCopyType,
			out DB2IdentifierQuoteMode IdentifierQuoteMode)
		{
			Deconstruct(out BulkCopyType, out IdentifierQuoteMode, out _);
		}

		protected override IdentifierBuilder CreateID(IdentifierBuilder builder) => builder
			.Add(IdentifierQuoteMode)
			.Add(IdentifierEncoding?.CodePage)
			.Add(IdentifierEncoding is { CodePage: 0 } ? IdentifierEncoding : null)
			;

		#region IEquatable implementation

		public bool Equals([NotNullWhen(true)] DB2Options? other)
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
