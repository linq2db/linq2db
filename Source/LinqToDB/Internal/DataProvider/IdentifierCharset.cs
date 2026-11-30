using System;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;

namespace LinqToDB.Internal.DataProvider
{
	/// <summary>
	/// A character set the database uses for identifiers: which characters a generated name may contain
	/// and how many bytes each one takes. Encodings are applied strictly - a character the charset cannot
	/// represent is reported as such instead of being replaced by a best-fit or <c>?</c> substitute.
	/// </summary>
	public sealed class IdentifierCharset : IEquatable<IdentifierCharset>
	{
		enum CharsetKind
		{
			Unknown,
			Unicode,
			Cesu8,
			Encoding,
		}

		readonly CharsetKind             _kind;
		readonly Encoding?               _encoding;
		readonly IdentifierCharsetSubset _subset;

		static readonly ConditionalWeakTable<Encoding,IdentifierCharset> _byEncoding = new();

		IdentifierCharset(CharsetKind kind, Encoding? encoding, IdentifierCharsetSubset subset = IdentifierCharsetSubset.None)
		{
			_kind     = kind;
			_encoding = encoding;
			_subset   = subset;
		}

		/// <summary>
		/// The charset is not known: only ASCII is assumed to be representable, and every other character
		/// counts four bytes, the most any supported charset needs for one character.
		/// </summary>
		public static IdentifierCharset Unknown { get; } = new(CharsetKind.Unknown, null);

		/// <summary>
		/// A Unicode charset counted as UTF-8: every character is representable.
		/// </summary>
		public static IdentifierCharset Unicode { get; } = new(CharsetKind.Unicode, null);

		/// <summary>
		/// CESU-8 (Oracle's <c>UTF8</c> character set): every character is representable, and a character
		/// outside the Basic Multilingual Plane takes six bytes instead of UTF-8's four.
		/// </summary>
		public static IdentifierCharset Cesu8 { get; } = new(CharsetKind.Cesu8, null);

		/// <summary>
		/// Code page of the underlying encoding, or <see langword="null"/> when the charset is not a code
		/// page (<see cref="Unknown"/>, <see cref="Unicode"/>, <see cref="Cesu8"/>, or an encoding without a code page).
		/// </summary>
		public int? CodePage => _kind == CharsetKind.Encoding && _encoding!.CodePage != 0 ? _encoding.CodePage : null;

		/// <summary>
		/// Charset for a code page, applied strictly; <see cref="Unknown"/> when the runtime cannot load it.
		/// </summary>
		public static IdentifierCharset FromCodePage(int codePage)
		{
			switch (codePage)
			{
				case 65001 or 1200 or 1201 or 12000 or 12001: return Unicode;
				case <= 0                                    : return Unknown;
			}

			try
			{
				return new(CharsetKind.Encoding, Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback));
			}
			catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
			{
				return Unknown;
			}
		}

		/// <summary>
		/// Charset for a code page restricted to <paramref name="subset"/>: a character whose encoded bytes fall outside the
		/// subset counts as unrepresentable. <see cref="IdentifierCharsetSubset.None"/>, a Unicode code page and a code page
		/// below 1 answer as <see cref="FromCodePage(int)"/>; <see cref="Unknown"/> when the runtime cannot load the code page.
		/// </summary>
		/// <param name="codePage">Code page whose encoder produces the bytes <paramref name="subset"/> is applied to.</param>
		/// <param name="subset">Byte-layout rule for the encoding form <paramref name="codePage"/> produces.</param>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="subset"/> is not a defined value.</exception>
		public static IdentifierCharset FromCodePage(int codePage, IdentifierCharsetSubset subset)
		{
			ValidateSubset(subset);

			var charset = FromCodePage(codePage);

			return subset == IdentifierCharsetSubset.None || charset._kind != CharsetKind.Encoding
				? charset
				: new(CharsetKind.Encoding, charset._encoding, subset);
		}

		// A database charset given as a code page; the CJK pages .NET implements wider than the vendor charset are restricted.
		internal static IdentifierCharset FromVendorCodePage(int codePage)
		{
			return codePage switch
			{
				932   => FromCodePage(932,   IdentifierCharsetSubset.JisX0208ShiftJis),
				950   => FromCodePage(950,   IdentifierCharsetSubset.Big5),
				51932 => FromCodePage(51932, IdentifierCharsetSubset.JisX0208Euc),
				51936 => FromCodePage(936,   IdentifierCharsetSubset.Gb2312),
				_     => FromCodePage(codePage),
			};
		}

		static void ValidateSubset(IdentifierCharsetSubset subset)
		{
			if (subset is < IdentifierCharsetSubset.None or > IdentifierCharsetSubset.Big5)
				throw new ArgumentOutOfRangeException(nameof(subset), subset, "Undefined identifier charset subset.");
		}

		/// <summary>
		/// Whether the first <paramref name="count"/> bytes of <paramref name="bytes"/> - one encoded character - belong to
		/// <paramref name="subset"/>. <see cref="IdentifierCharsetSubset.None"/> and an empty sequence always do; one byte
		/// does when below <c>0x80</c> (or half-width katakana <c>0xA1</c>-<c>0xDF</c> for
		/// <see cref="IdentifierCharsetSubset.JisX0208ShiftJis"/>); three or more bytes never do.
		/// </summary>
		/// <param name="subset">Byte-layout rule to apply.</param>
		/// <param name="bytes">Encoded character.</param>
		/// <param name="count">Number of bytes of <paramref name="bytes"/> the character takes.</param>
		/// <exception cref="ArgumentNullException"><paramref name="bytes"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative or larger than
		/// <paramref name="bytes"/>, or <paramref name="subset"/> is not a defined value.</exception>
		public static bool IsInSubset(IdentifierCharsetSubset subset, byte[] bytes, int count)
		{
			ArgumentNullException.ThrowIfNull(bytes);
			ValidateSubset(subset);

			if (count < 0 || count > bytes.Length)
				throw new ArgumentOutOfRangeException(nameof(count), count, "Count is outside the byte array.");

			if (subset == IdentifierCharsetSubset.None || count == 0)
				return true;

			if (count == 1)
				return bytes[0] < 0x80 || subset == IdentifierCharsetSubset.JisX0208ShiftJis && bytes[0] is >= 0xA1 and <= 0xDF;

			if (count > 2)
				return false;

			var lead  = bytes[0];
			var trail = bytes[1];

			return subset switch
			{
				IdentifierCharsetSubset.Gb2312           => IsGb2312(lead, trail),
				IdentifierCharsetSubset.JisX0208Euc      => IsJisX0208Euc(lead, trail),
				IdentifierCharsetSubset.JisX0208ShiftJis => IsJisX0208ShiftJis(lead, trail),
				_                                        => IsBig5(lead, trail),
			};
		}

		// GB2312 rows 1-9 as defined (row 1 A1A1-A1FE ... row 9 A9A4-A9EF), rows 16-87 in full.
		static readonly ushort[] _gb2312Ranges =
		[
			0xA1A1, 0xA1FE,
			0xA2B1, 0xA2E2,
			0xA2E5, 0xA2EE,
			0xA2F1, 0xA2FC,
			0xA3A1, 0xA3FE,
			0xA4A1, 0xA4F3,
			0xA5A1, 0xA5F6,
			0xA6A1, 0xA6B8,
			0xA6C1, 0xA6D8,
			0xA7A1, 0xA7C1,
			0xA7D1, 0xA7F1,
			0xA8A1, 0xA8BA,
			0xA8C5, 0xA8E9,
			0xA9A4, 0xA9EF,
		];

		static bool IsGb2312(byte lead, byte trail)
		{
			if (trail is < 0xA1 or > 0xFE)
				return false;

			if (lead is >= 0xB0 and <= 0xF7)
				return true;

			var value = (lead << 8) | trail;

			for (var i = 0; i < _gb2312Ranges.Length; i += 2)
				if (value >= _gb2312Ranges[i] && value <= _gb2312Ranges[i + 1])
					return true;

			return false;
		}

		static bool IsJisX0208Euc(byte lead, byte trail)
		{
			if (lead == 0x8E)
				return trail is >= 0xA1 and <= 0xDF;

			return (lead is >= 0xA1 and <= 0xA8 or >= 0xB0 and <= 0xF4) && (trail is >= 0xA1 and <= 0xFE);
		}

		static bool IsJisX0208ShiftJis(byte lead, byte trail)
		{
			int pair;

			if (lead is >= 0x81 and <= 0x9F)
				pair = lead - 0x81;
			else if (lead is >= 0xE0 and <= 0xEF)
				pair = lead - 0xC1;
			else
				return false;

			if (trail is < 0x40 or > 0xFC or 0x7F)
				return false;

			// each lead covers two JIS rows: trail 0x40-0x9E the odd one, 0x9F-0xFC the even one
			var row = pair * 2 + (trail >= 0x9F ? 2 : 1);

			return row is >= 1 and <= 8 or >= 16 and <= 84;
		}

		static bool IsBig5(byte lead, byte trail)
		{
			if (trail is not (>= 0x40 and <= 0x7E or >= 0xA1 and <= 0xFE))
				return false;

			var value = (lead << 8) | trail;

			return value is >= 0xA140 and <= 0xA3BF or >= 0xA440 and <= 0xC67E or >= 0xC940 and <= 0xF9D5;
		}

		/// <summary>
		/// Charset for a .NET encoding, applied strictly whatever fallback <paramref name="encoding"/> carries.
		/// </summary>
		public static IdentifierCharset FromEncoding(Encoding encoding)
		{
			ArgumentNullException.ThrowIfNull(encoding);

			if (encoding.CodePage != 0)
			{
				var byCodePage = FromCodePage(encoding.CodePage);

				if (!ReferenceEquals(byCodePage, Unknown))
					return byCodePage;
			}

			// one charset per caller's instance: equality of a code-page-0 charset is the clone's identity
			return _byEncoding.GetValue(encoding, static e =>
			{
				var clone = (Encoding)e.Clone();

				clone.EncoderFallback = EncoderFallback.ExceptionFallback;
				clone.DecoderFallback = DecoderFallback.ExceptionFallback;

				return new(CharsetKind.Encoding, clone);
			});
		}

		/// <summary>
		/// Number of bytes the character (or surrogate pair) starting at <paramref name="index"/> takes, and
		/// whether the charset can represent it at all; <paramref name="charCount"/> is 2 for a surrogate pair.
		/// An unrepresentable character counts four bytes.
		/// </summary>
		internal int GetByteCount(string value, int index, out int charCount, out bool encodable)
		{
			var c = value[index];

			charCount = index + 1 < value.Length && char.IsHighSurrogate(c) && char.IsLowSurrogate(value[index + 1]) ? 2 : 1;

			if (c < 0x80)
			{
				encodable = true;
				return 1;
			}

			switch (_kind)
			{
				case CharsetKind.Unicode:
					encodable = true;
					return charCount == 2 ? 4 : c < 0x800 ? 2 : 3;

				case CharsetKind.Cesu8:
					encodable = true;
					return charCount == 2 ? 6 : c < 0x800 ? 2 : 3;

				case CharsetKind.Encoding:
				{
					var count = charCount == 1 && char.IsSurrogate(c) ? -1 : MeasureCodePoint(charCount == 2 ? char.ConvertToUtf32(c, value[index + 1]) : c);

					encodable = count >= 0;
					return encodable ? count : 4;
				}

				default:
					encodable = false;
					return 4;
			}
		}

		ConcurrentDictionary<int,int>? _byteCounts;

		// Byte count of one code point, -1 when unencodable; remembered, so a strict encoder throws once per code point.
		int MeasureCodePoint(int codePoint)
		{
			var byteCounts = LazyInitializer.EnsureInitialized(ref _byteCounts)!;

			if (byteCounts.TryGetValue(codePoint, out var count))
				return count;

			try
			{
				if (_subset == IdentifierCharsetSubset.None)
				{
					count = _encoding!.GetByteCount(char.ConvertFromUtf32(codePoint));
				}
				else
				{
					var bytes = _encoding!.GetBytes(char.ConvertFromUtf32(codePoint));

					count = IsInSubset(_subset, bytes, bytes.Length) ? bytes.Length : -1;
				}
			}
			catch (EncoderFallbackException)
			{
				count = -1;
			}

			byteCounts.TryAdd(codePoint, count);

			return count;
		}

		// A charset made from a caller's encoding without a code page: equal only to itself, alive with that encoding.
		internal bool IsInstanceBound => _kind == CharsetKind.Encoding && _encoding!.CodePage == 0;

		/// <summary>
		/// Whether the charset can represent <paramref name="c"/>.
		/// </summary>
		internal bool CanEncode(char c)
		{
			if (c < 0x80)
				return true;

			return _kind switch
			{
				CharsetKind.Unicode or CharsetKind.Cesu8 => true,
				CharsetKind.Encoding                     => !char.IsSurrogate(c) && MeasureCodePoint(c) >= 0,
				_                                        => false,
			};
		}

		internal string ToWireString()
		{
			return _kind switch
			{
				CharsetKind.Unicode  => "u",
				CharsetKind.Cesu8    => "cesu8",
				CharsetKind.Encoding => CodePage is { } cp ? cp.ToString(CultureInfo.InvariantCulture) + SubsetWireSuffix(_subset) : string.Empty,
				_                    => string.Empty,
			};
		}

		// <codepage>:<name>; the names are matched ordinally, lower case.
		static string SubsetWireSuffix(IdentifierCharsetSubset subset)
		{
			return subset switch
			{
				IdentifierCharsetSubset.Gb2312           => ":gb2312",
				IdentifierCharsetSubset.JisX0208Euc      => ":jisx0208euc",
				IdentifierCharsetSubset.JisX0208ShiftJis => ":jisx0208sjis",
				IdentifierCharsetSubset.Big5             => ":big5",
				_                                        => string.Empty,
			};
		}

		internal static IdentifierCharset FromWireString(string value)
		{
			switch (value)
			{
				case "u"    : return Unicode;
				case "cesu8": return Cesu8;
			}

			var idx  = value.IndexOf(':', StringComparison.Ordinal);
			var page = idx < 0 ? value : value.Substring(0, idx);

			if (!int.TryParse(page, NumberStyles.None, CultureInfo.InvariantCulture, out var cp))
				return Unknown;

			if (idx < 0)
				return FromCodePage(cp);

			return value.Substring(idx + 1) switch
			{
				"gb2312"       => FromCodePage(cp, IdentifierCharsetSubset.Gb2312),
				"jisx0208euc"  => FromCodePage(cp, IdentifierCharsetSubset.JisX0208Euc),
				"jisx0208sjis" => FromCodePage(cp, IdentifierCharsetSubset.JisX0208ShiftJis),
				"big5"         => FromCodePage(cp, IdentifierCharsetSubset.Big5),
				_              => Unknown,
			};
		}

		/// <inheritdoc />
		public bool Equals([NotNullWhen(true)] IdentifierCharset? other)
		{
			if (other is null)
				return false;

			if (ReferenceEquals(this, other))
				return true;

			if (_kind != other._kind)
				return false;

			if (_kind != CharsetKind.Encoding)
				return true;

			if (_subset != other._subset)
				return false;

			return _encoding!.CodePage != 0 ? _encoding.CodePage == other._encoding!.CodePage : ReferenceEquals(_encoding, other._encoding);
		}

		/// <inheritdoc />
		public override bool Equals([NotNullWhen(true)] object? obj) => Equals(obj as IdentifierCharset);

		/// <inheritdoc />
		public override int GetHashCode()
		{
			return _kind != CharsetKind.Encoding
				? (int)_kind
				: _encoding!.CodePage != 0 ? _encoding.CodePage * 8 + (int)_subset : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_encoding);
		}

		/// <inheritdoc />
		public override string ToString()
		{
			return _kind == CharsetKind.Encoding
				? _subset == IdentifierCharsetSubset.None ? _encoding!.WebName : _encoding!.WebName + "/" + _subset
				: _kind.ToString();
		}
	}
}
