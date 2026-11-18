using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

using LinqToDB.Internal.SqlQuery.Visitors;

namespace LinqToDB.Internal.SqlQuery
{
	public sealed class SqlComment : QueryElement
	{
		public override QueryElementType ElementType => QueryElementType.Comment;

		public List<string> Lines { get; }

		public SqlComment()
		{
			Lines = new List<string>();
		}

		internal SqlComment(List<string> lines)
		{
			Lines = lines;
		}

		public override QueryElementTextWriter ToString(QueryElementTextWriter writer)
		{
			foreach (var part in Lines)
				writer
					.Append("-- ")
					.AppendLine(part);
			return writer;
		}

		public override int GetElementHashCode()
		{
			var hash = new HashCode();

			foreach (var line in Lines)
				hash.Add(line);

			return hash.ToHashCode();
		}

		[DebuggerStepThrough]
		public override IQueryElement Accept(QueryElementVisitor visitor) => visitor.VisitSqlComment(this);

		/// <summary>
		/// Makes text safe to write inside a <c>/* */</c> comment: drops NUL, where SQLite stops reading the command, writes a
		/// character above ASCII as <c>?</c>, since a driver can map one to an ASCII delimiter on a single-byte connection
		/// charset (FULLWIDTH SOLIDUS to <c>/</c>), and removes comment delimiters until none remain (<c>**//</c> becomes
		/// <c>*/</c> after one removal). One pass: a delimiter is removed as soon as the output ends with one.
		/// </summary>
		internal static string RemoveCommentDelimiters(string text)
		{
			if (!NeedsSanitizing(text))
				return text;

			var sb = new StringBuilder(text.Length);

			foreach (var c in text)
			{
				if (c == '\0')
					continue;

				sb.Append(c > '\x7F' ? '?' : c);

				var length = sb.Length;

				if (length >= 2 && (sb[length - 2] == '/' && sb[length - 1] == '*' || sb[length - 2] == '*' && sb[length - 1] == '/'))
					sb.Length = length - 2;
			}

			return sb.ToString();
		}

		static bool NeedsSanitizing(string text)
		{
			foreach (var c in text)
				if (c is '\0' or '/' or '*' or > '\x7F')
					return true;

			return false;
		}
	}
}
