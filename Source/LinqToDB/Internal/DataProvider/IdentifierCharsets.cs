using System;

namespace LinqToDB.Internal.DataProvider
{
	/// <summary>
	/// The charsets a database applies to generated identifiers.
	/// </summary>
	/// <param name="Transport">Decides which characters an alias may keep: the charset the name travels in to
	/// the server (the database charset, or the connection charset on Firebird).</param>
	/// <param name="Length">Decides how many bytes a name takes for limits counted in bytes.</param>
	public sealed record IdentifierCharsets(IdentifierCharset Transport, IdentifierCharset Length)
	{
		/// <summary>
		/// Both charsets <see cref="IdentifierCharset.Unknown"/>.
		/// </summary>
		public static IdentifierCharsets Unknown { get; } = new(IdentifierCharset.Unknown, IdentifierCharset.Unknown);

		// Equal to Unknown, told apart by reference: no answer for this render only (a preview on a cold key, no key yet).
		internal static IdentifierCharsets Provisional { get; } = new(IdentifierCharset.Unknown, IdentifierCharset.Unknown);

		/// <summary>
		/// Both charsets <see cref="IdentifierCharset.Unicode"/>.
		/// </summary>
		public static IdentifierCharsets Unicode { get; } = new(IdentifierCharset.Unicode, IdentifierCharset.Unicode);

		/// <summary>
		/// Same charset for both roles.
		/// </summary>
		public static IdentifierCharsets Of(IdentifierCharset charset) => new(charset, charset);

		internal string ToWireString() => Transport.ToWireString() + ";" + Length.ToWireString();

		internal static IdentifierCharsets? FromWireString(string? value)
		{
			if (value == null)
				return null;

			var idx = value.IndexOf(';', StringComparison.Ordinal);

			if (idx < 0)
				return Unknown;

			return new(IdentifierCharset.FromWireString(value.Substring(0, idx)), IdentifierCharset.FromWireString(value.Substring(idx + 1)));
		}
	}
}
