using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Text;

using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.Options;

namespace LinqToDB.DataProvider.Informix
{
	/// <param name="BulkCopyType">
	/// Default bulk copy mode, used for Informix by <see cref="DataContextExtensions.BulkCopy{T}(IDataContext, IEnumerable{T})"/>
	/// methods, if mode is not specified explicitly.
	/// Default value: <see cref="BulkCopyType.ProviderSpecific"/>.
	/// </param>
	/// <param name="ExplicitFractionalSecondsSeparator">
	/// Enables use of explicit fractional seconds separator in datetime values. Must be enabled for Informix starting from v11.70.xC8 and v12.10.xC2.
	/// More details at: https://www.ibm.com/support/knowledgecenter/SSGU8G_12.1.0/com.ibm.po.doc/new_features_ce.htm#newxc2__xc2_datetime
	/// </param>
	/// <param name="IdentifierEncoding">
	/// The database locale's code set, used to count how many bytes a generated name takes (Informix aliases are ASCII
	/// regardless). When <see langword="null"/> (the default) linq2db reads the database locale once per connection
	/// string. The encoding is applied strictly and trusted as given.
	/// If that read fails, generated aliases keep to ASCII and the read is not retried; set this option to choose
	/// the encoding instead.
	/// Default value: <see langword="null"/>.
	/// </param>
	public sealed record InformixOptions
	(
		BulkCopyType BulkCopyType                       = BulkCopyType.ProviderSpecific,
		bool         ExplicitFractionalSecondsSeparator = true,
		Encoding?    IdentifierEncoding                 = null
		// If you add another parameter here, don't forget to update
		// InformixOptions copy constructor and CreateID method.
	)
		: DataProviderOptions<InformixOptions>(BulkCopyType)
	{
		public InformixOptions() : this(BulkCopyType.ProviderSpecific)
		{
		}

		InformixOptions(InformixOptions original) : base(original)
		{
			ExplicitFractionalSecondsSeparator = original.ExplicitFractionalSecondsSeparator;
			IdentifierEncoding                 = original.IdentifierEncoding;
		}

		/// <summary>
		/// Binary-compatibility overload of the record's positional constructor: mirrors the
		/// public ctor signature as it was before <see cref="IdentifierEncoding"/> was added.
		/// </summary>
		// TODO: remove in v7
		[EditorBrowsable(EditorBrowsableState.Never)]
		public InformixOptions(
			BulkCopyType BulkCopyType,
			bool         ExplicitFractionalSecondsSeparator)
			: this(BulkCopyType, ExplicitFractionalSecondsSeparator, IdentifierEncoding: null)
		{
		}

		/// <summary>
		/// Binary-compatibility overload of the record's <c>Deconstruct</c>: mirrors the
		/// method signature as it was before <see cref="IdentifierEncoding"/> was added.
		/// </summary>
		// TODO: remove in v7
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void Deconstruct(
			out BulkCopyType BulkCopyType,
			out bool         ExplicitFractionalSecondsSeparator)
		{
			Deconstruct(out BulkCopyType, out ExplicitFractionalSecondsSeparator, out _);
		}

		protected override IdentifierBuilder CreateID(IdentifierBuilder builder) => builder
			.Add(ExplicitFractionalSecondsSeparator)
			.Add(IdentifierEncoding?.CodePage)
			.Add(IdentifierEncoding is { CodePage: 0 } ? IdentifierEncoding : null)
			;

		#region IEquatable implementation

		public bool Equals([NotNullWhen(true)] InformixOptions? other)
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
