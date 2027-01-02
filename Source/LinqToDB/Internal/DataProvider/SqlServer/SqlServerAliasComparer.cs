using System;
using System.Globalization;
using System.Text;

namespace LinqToDB.Internal.DataProvider.SqlServer
{
	/// <summary>
	/// Compares aliases at least as loosely as SQL Server does. The server compares names by the database
	/// collation, which usually ignores case, kana type and character width, reads <c>ß</c> as <c>ss</c>, and
	/// gives letters added to Unicode after the collation no weight at all, so that any two names made of them
	/// are equal. The collation is not known here. A pair this comparer wrongly calls equal only costs a
	/// numeric suffix, while a pair it misses is an error on the server, so combining accents are ignored as well.
	/// Also used for SQL CE and Access: every pair of names tried there that they call equal is equal here too,
	/// final forms of Hebrew letters and some Hangul syllables aside.
	/// </summary>
	sealed class SqlServerAliasComparer : StringComparer
	{
		public static readonly SqlServerAliasComparer Instance = new();

		public override int  Compare    (string? x, string? y) => OrdinalIgnoreCase.Compare(Fold(x), Fold(y));
		public override bool Equals     (string? x, string? y) => OrdinalIgnoreCase.Equals (Fold(x), Fold(y));
		public override int  GetHashCode(string obj)           => OrdinalIgnoreCase.GetHashCode(Fold(obj)!);

		static string? Fold(string? name)
		{
			if (name == null || IsAscii(name))
				return name;

			var sb = new StringBuilder(name.Length);

			foreach (var c in name)
			{
				if (HasWeight(c))
					sb.Append(c);
			}

			// the compatibility form also replaces full- and half-width characters with the ordinary ones; it changes
			// nothing in invariant globalization mode, so full-width ASCII has an arm of its own below
			var decomposed = sb.ToString().Normalize(NormalizationForm.FormKD);

			sb.Clear();

			foreach (var c in decomposed)
			{
				switch (c)
				{
					case 'ß'                  : sb.Append("ss");              break;
					case 'æ' or 'Æ'           : sb.Append("ae");              break;
					case 'œ' or 'Œ'           : sb.Append("oe");              break;
					case 'þ' or 'Þ'           : sb.Append("th");              break;
					case >= 'ァ' and <= 'ヶ'  : sb.Append((char)(c - 0x60));  break; // to hiragana
					case >= '！' and <= '～'  : sb.Append((char)(c - 0xFEE0)); break; // to ASCII
					default:
						if (char.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
							sb.Append(c);
						break;
				}
			}

			return sb.ToString();
		}

		static bool IsAscii(string name)
		{
			foreach (var c in name)
			{
				if (c > 0x7F)
					return false;
			}

			return true;
		}

		// Ranges in which every letter has a weight in the collations of all versions, SQL_Latin1_General_CP1_CI_AS
		// included (measured on SQL Server 2022). Most scripts with gaps are left out as a whole.
		static bool HasWeight(char c) => c is
			<= '\u01F5'                 or // Latin
			>= '\u0250' and <= '\u02A8' or
			>= '\u1E00' and <= '\u1E9A' or
			>= '\u1EA0' and <= '\u1EF9' or
			>= '\u0386' and <= '\u03CE' or // Greek
			>= '\u0401' and <= '\u040C' or // Cyrillic
			>= '\u040E' and <= '\u044F' or
			>= '\u0451' and <= '\u045C' or
			>= '\u045E' and <= '\u0481' or
			>= '\u0490' and <= '\u04CC' or
			>= '\u0531' and <= '\u0556' or // Armenian
			>= '\u0561' and <= '\u0586' or
			>= '\u05D0' and <= '\u05EA' or // Hebrew
			>= '\u0621' and <= '\u063A' or // Arabic
			>= '\u0641' and <= '\u064A' or
			>= '\u0671' and <= '\u06D5' or
			>= '\u0905' and <= '\u0970' or // Devanagari
			>= '\u0E01' and <= '\u0E5B' or // Thai
			>= '\u10D0' and <= '\u10F6' or // Georgian
			>= '\u3005' and <= '\u3007' or // Japanese
			>= '\u3041' and <= '\u3094' or
			>= '\u30A1' and <= '\u30FE' or
			>= '\u4E00' and <= '\u9FA5' or
			>= '\uAC00' and <= '\uD7A3' or // Korean
			>= '\u2102' and <= '\u2138' or // compatibility forms of the letters above
			>= '\uF900' and <= '\uFA2D' or
			>= '\uFB00' and <= '\uFB06' or
			>= '\uFE74' and <= '\uFEF4' or
			>= '\uFF01' and <= '\uFFDC';
	}
}
