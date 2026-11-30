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

		/// <summary>
		/// No answer for this render only - an SQL preview on a cold key, or no connection key yet: ASCII aliases, and the
		/// rendered SQL is not cached. Equal to <see cref="Unknown"/> by value and told apart by reference, which holds
		/// only on the value a provider or detector returns (a <c>with</c> copy or a value-keyed cache gives an equal
		/// instance that is not this one).
		/// </summary>
		public static IdentifierCharsets Provisional { get; } = new(IdentifierCharset.Unknown, IdentifierCharset.Unknown);

		/// <summary>
		/// Reading the charsets failed: ASCII aliases. Equal to <see cref="Unknown"/> by value and told apart by reference,
		/// as <see cref="Provisional"/>.
		/// </summary>
		public static IdentifierCharsets Failed { get; } = new(IdentifierCharset.Unknown, IdentifierCharset.Unknown);

		/// <summary>
		/// Both charsets <see cref="IdentifierCharset.Unicode"/>.
		/// </summary>
		public static IdentifierCharsets Unicode { get; } = new(IdentifierCharset.Unicode, IdentifierCharset.Unicode);

		/// <summary>
		/// Same charset for both roles.
		/// </summary>
		public static IdentifierCharsets Of(IdentifierCharset charset) => new(charset, charset);

		// A trailing ";!" marks an unreliable answer (a failed read, no answer yet): the remote client keeps it only for the
		// failure window.
		const string UnreliableMarker = ";!";

		internal string ToWireString()
		{
			var value = Transport.ToWireString() + ";" + Length.ToWireString();

			return ReferenceEquals(this, Failed) || ReferenceEquals(this, Provisional) ? value + UnreliableMarker : value;
		}

		internal static IdentifierCharsets? FromWireString(string? value) => FromWireString(value, out _);

		internal static IdentifierCharsets? FromWireString(string? value, out bool unreliable)
		{
			unreliable = false;

			if (value == null)
				return null;

			if (value.EndsWith(UnreliableMarker, StringComparison.Ordinal))
			{
				unreliable = true;
				value      = value.Substring(0, value.Length - UnreliableMarker.Length);
			}

			var idx = value.IndexOf(';', StringComparison.Ordinal);

			if (idx < 0)
				return Unknown;

			return new(IdentifierCharset.FromWireString(value.Substring(0, idx)), IdentifierCharset.FromWireString(value.Substring(idx + 1)));
		}
	}
}
