using System;
using System.Collections.Generic;
using System.Diagnostics;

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
		/// Makes text safe to write inside a <c>/* */</c> comment: drops NUL, where SQLite stops reading the command, then
		/// removes comment delimiters until none remain, since one pass can leave one behind (<c>**//</c> becomes <c>*/</c>).
		/// </summary>
		internal static string RemoveCommentDelimiters(string text)
		{
			text = text.Replace("\0", "", StringComparison.Ordinal);

			while (text.Contains("/*", StringComparison.Ordinal) || text.Contains("*/", StringComparison.Ordinal))
				text = text.Replace("/*", "", StringComparison.Ordinal).Replace("*/", "", StringComparison.Ordinal);

			return text;
		}
	}
}
