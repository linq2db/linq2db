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

		readonly CharsetKind _kind;
		readonly Encoding?   _encoding;

		static readonly ConditionalWeakTable<Encoding,IdentifierCharset> _byEncoding = new();

		IdentifierCharset(CharsetKind kind, Encoding? encoding)
		{
			_kind     = kind;
			_encoding = encoding;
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
				count = _encoding!.GetByteCount(char.ConvertFromUtf32(codePoint));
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
				CharsetKind.Encoding => CodePage?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
				_                    => string.Empty,
			};
		}

		internal static IdentifierCharset FromWireString(string value)
		{
			return value switch
			{
				"u"     => Unicode,
				"cesu8" => Cesu8,
				_       => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var cp) ? FromCodePage(cp) : Unknown,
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

			return _encoding!.CodePage != 0 ? _encoding.CodePage == other._encoding!.CodePage : ReferenceEquals(_encoding, other._encoding);
		}

		/// <inheritdoc />
		public override bool Equals([NotNullWhen(true)] object? obj) => Equals(obj as IdentifierCharset);

		/// <inheritdoc />
		public override int GetHashCode()
		{
			return _kind != CharsetKind.Encoding
				? (int)_kind
				: _encoding!.CodePage != 0 ? _encoding.CodePage : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_encoding);
		}

		/// <inheritdoc />
		public override string ToString()
		{
			return _kind == CharsetKind.Encoding ? _encoding!.WebName : _kind.ToString();
		}
	}
}
