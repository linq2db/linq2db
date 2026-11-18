using System;
using System.Text;

namespace LinqToDB.Internal.SqlProvider
{
	/// <summary>
	/// Identifier text shared by the SQL builders. A name reaches the builder from mappings, from <c>TableName</c> /
	/// <c>DropTable(tableName:)</c> arguments and from <c>Sql.Property</c>, so it can hold any text the caller passes.
	/// </summary>
	static class IdentifierQuoting
	{
		/// <summary>
		/// Writes <paramref name="value"/> as a quoted identifier with every closing delimiter inside doubled. A name the caller
		/// quoted already (one well-formed quoted part, or several separated by dots, as <c>[dbo].[T]</c>) is written as is.
		/// </summary>
		internal static StringBuilder Quote(StringBuilder sb, string value, char open, char close)
		{
			return IsQuotedName(value, open, close) ? sb.Append(value) : AppendQuoted(sb, value, open, close);
		}

		/// <summary>
		/// Like <see cref="Quote"/>, for builders that write a dotted name (<c>db.schema</c>) as separately quoted parts.
		/// </summary>
		internal static StringBuilder QuoteParts(StringBuilder sb, string value, char open, char close)
		{
			if (IsQuotedName(value, open, close) || value.IndexOf('.', StringComparison.Ordinal) <= 0)
				return Quote(sb, value, open, close);

			var parts = value.Split('.');

			for (var i = 0; i < parts.Length; i++)
			{
				if (i > 0)
					sb.Append('.');

				Quote(sb, parts[i], open, close);
			}

			return sb;
		}

		/// <summary>
		/// Writes a name the builder does not quote. Only text that cannot end or change the statement is accepted: letters,
		/// digits, <c>_ $ # . @</c>, and <c>/</c> where the provider names objects by path.
		/// </summary>
		internal static StringBuilder AppendBare(StringBuilder sb, string value, bool allowSlash = false)
		{
			foreach (var c in value)
				if (!IsBareCharacter(c, allowSlash))
					throw new LinqToDBException($"Name '{value}' cannot be written without quotes: it holds the character '{c}'.");

			return sb.Append(value);
		}

		/// <summary>Whether <paramref name="value"/> can be written without quotes (see <see cref="AppendBare"/>).</summary>
		internal static bool IsBareName(string value, bool allowSlash = false)
		{
			foreach (var c in value)
				if (!IsBareCharacter(c, allowSlash))
					return false;

			return true;
		}

		static bool IsBareCharacter(char c, bool allowSlash)
		{
			return char.IsLetterOrDigit(c) || c is '_' or '$' or '#' or '.' or '@' || allowSlash && c == '/';
		}

		/// <summary>
		/// The fallback of a builder's <c>Convert</c>: a name kind the builder does not quote is written through
		/// <see cref="AppendBare"/>, anything else (parameters, error conversions) as is.
		/// </summary>
		internal static StringBuilder AppendUnhandled(StringBuilder sb, string value, ConvertType convertType, bool allowSlash = false)
		{
			return IsNameKind(convertType) ? AppendBare(sb, value, allowSlash) : sb.Append(value);
		}

		static bool IsNameKind(ConvertType convertType)
		{
			return convertType is
				ConvertType.NameToQueryField or ConvertType.NameToQueryFieldAlias or ConvertType.NameToServer       or
				ConvertType.NameToDatabase   or ConvertType.NameToSchema          or ConvertType.NameToPackage      or
				ConvertType.NameToProcedure  or ConvertType.NameToQueryTable      or ConvertType.NameToCteName      or
				ConvertType.NameToQueryTableAlias or ConvertType.SequenceName     or ConvertType.TriggerName;
		}

		static StringBuilder AppendQuoted(StringBuilder sb, string value, char open, char close)
		{
			// SQLite stops reading the command at a NUL, wherever it stands
			if (value.Contains('\0', StringComparison.Ordinal))
				throw new LinqToDBException("A name cannot hold the NUL character.");

			sb.Append(open);

			foreach (var c in value)
			{
				if (c == close)
					sb.Append(close);

				sb.Append(c);
			}

			return sb.Append(close);
		}

		/// <summary>Whether <paramref name="value"/> is one or more well-formed quoted parts separated by dots.</summary>
		internal static bool IsQuotedName(string value, char open, char close)
		{
			var i = 0;

			while (true)
			{
				if (i >= value.Length || value[i] != open)
					return false;

				i++;

				// the part ends at a closing delimiter that is not doubled
				while (true)
				{
					if (i >= value.Length || value[i] == '\0')
						return false;

					if (value[i] == close)
					{
						if (i + 1 < value.Length && value[i + 1] == close)
						{
							i += 2;
							continue;
						}

						i++;
						break;
					}

					i++;
				}

				if (i == value.Length)
					return true;

				if (value[i] != '.')
					return false;

				i++;
			}
		}
	}
}
