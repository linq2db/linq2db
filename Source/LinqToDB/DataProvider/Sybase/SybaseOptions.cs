using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Text;

using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.Options;

namespace LinqToDB.DataProvider.Sybase
{
	/// <param name="BulkCopyType">
	/// Using <see cref="BulkCopyType.ProviderSpecific"/> mode with bit and identity fields could lead to following errors:
	/// - bit: <see langword="false"/> inserted into bit field for first record even if <see langword="true"/> provided;
	/// - identity: bulk copy operation fail with exception: "Bulk insert failed. Null value is not allowed in not null column.".
	/// Those are provider bugs and could be fixed in latest versions.
	/// </param>
	/// <param name="IdentifierEncoding">
	/// The server's default character set, used to decide which characters a generated alias may keep and how many
	/// bytes a generated name takes. When <see langword="null"/> (the default) linq2db reads it once per connection
	/// string. The encoding is applied strictly and trusted as given; <see cref="System.Text.Encoding.ASCII"/> restores
	/// ASCII-only aliases.
	/// If that read fails, generated aliases keep to ASCII and the read is not retried; set this option to choose
	/// the encoding instead.
	/// Default value: <see langword="null"/>.
	/// </param>
	public sealed record SybaseOptions
	(
		// don't set ProviderSpecific as default type while SAP not fix incorrect bit field value
		// insert for first record
		BulkCopyType BulkCopyType       = BulkCopyType.MultipleRows,
		Encoding?    IdentifierEncoding = null
		// If you add another parameter here, don't forget to update
		// SybaseOptions copy constructor and CreateID method.
	)
		: DataProviderOptions<SybaseOptions>(BulkCopyType)
	{
		public SybaseOptions() : this(BulkCopyType.MultipleRows)
		{
		}

		SybaseOptions(SybaseOptions original) : base(original)
		{
			IdentifierEncoding = original.IdentifierEncoding;
		}

		/// <summary>
		/// Binary-compatibility overload of the record's positional constructor: mirrors the
		/// public ctor signature as it was before <see cref="IdentifierEncoding"/> was added.
		/// </summary>
		// TODO: remove in v7
		[EditorBrowsable(EditorBrowsableState.Never)]
		public SybaseOptions(BulkCopyType BulkCopyType)
			: this(BulkCopyType, IdentifierEncoding: null)
		{
		}

		/// <summary>
		/// Binary-compatibility overload of the record's <c>Deconstruct</c>: mirrors the
		/// method signature as it was before <see cref="IdentifierEncoding"/> was added.
		/// </summary>
		// TODO: remove in v7
		[EditorBrowsable(EditorBrowsableState.Never)]
		public new void Deconstruct(out BulkCopyType BulkCopyType)
		{
			Deconstruct(out BulkCopyType, out _);
		}

		protected override IdentifierBuilder CreateID(IdentifierBuilder builder) => builder
			.Add(IdentifierEncoding?.CodePage)
			.Add(IdentifierEncoding is { CodePage: 0 } ? IdentifierEncoding : null)
			;

		#region IEquatable implementation

		public bool Equals([NotNullWhen(true)] SybaseOptions? other)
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
