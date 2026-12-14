using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

using LinqToDB.DataProvider.Oracle;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.Oracle
{
	static partial class OracleForUpdateHelper
	{
		static bool IsForUpdate(SqlQueryExtension extension)
		{
			if (extension.BuilderType == typeof(OracleHints.ForUpdateHintExtensionBuilder))
				return true;
			// These builders append parentheses, which a FOR UPDATE clause cannot accept.
			if (extension.BuilderType == typeof(HintWithParameterExtensionBuilder)
				|| (extension.BuilderType == typeof(HintWithParametersExtensionBuilder)
					&& extension.Arguments["hintParameters.Count"] is SqlValue { Value: int count } && count > 0))
				throw new LinqToDBException(ErrorHelper.Oracle.Error_ForUpdateHintParameters);
			if (!extension.Arguments.TryGetValue("hint", out var hint) || hint is not SqlValue { Value: string text })
				return false;

			var offset = 0;
			return ConsumeKeyword(text, "FOR", ref offset) && ConsumeKeyword(text, "UPDATE", ref offset);
		}

		static bool ConsumeKeyword(string text, string keyword, ref int offset)
		{
			while (offset < text.Length && char.IsWhiteSpace(text[offset]))
				offset++;

			if (text.Length - offset < keyword.Length)
				return false;

			var end = offset + keyword.Length;
			if ((end < text.Length && !char.IsWhiteSpace(text[end]))
				|| string.Compare(text, offset, keyword, 0, keyword.Length, StringComparison.OrdinalIgnoreCase) != 0)
				return false;

			offset = end;
			return true;
		}

		static SqlQueryExtension? FindLockHint(List<SqlQueryExtension> extensions, out int count)
		{
			SqlQueryExtension? first = null;
			count = 0;
			foreach (var extension in extensions)
			{
				if (extension.Scope != Sql.QueryExtensionScope.SubQueryHint)
					continue;
				if (!IsForUpdate(extension))
					throw new LinqToDBException(ErrorHelper.Oracle.Error_ForUpdateUnsupportedHint);

				first ??= extension;
				count++;
			}

			return first;
		}

		internal static void ValidateNestedQuery(List<SqlQueryExtension> extensions)
		{
			if (FindLockHint(extensions, out _) != null)
				throw new LinqToDBException(ErrorHelper.Oracle.Error_ForUpdateNestedQuery);
		}

		/// <summary>
		/// Rejects locks that cannot reach the outermost SELECT, before the optimizer removes an unread source together with its lock.
		/// Only subqueries in FROM are merged into the outermost SELECT with their hints.
		/// </summary>
		internal static void ValidateLockSources(SqlStatement statement)
		{
			statement.VisitParentFirst(statement, static (stmt, e) =>
			{
				if (e is SelectQuery { SqlQueryExtensions: { Count: > 0 } extensions } query)
				{
					if (!IsFromSource(stmt.SelectQuery, query))
						ValidateNestedQuery(extensions);
					else if (stmt is SqlUpdateStatement or SqlDeleteStatement
						&& FindLockHint(extensions, out var count) is { } hint && count == 1)
						ValidateDmlTarget(stmt, hint);
				}

				return true;
			});
		}

		static bool IsFromSource(SelectQuery? root, SelectQuery query)
		{
			return root != null
				&& (ReferenceEquals(root, query)
					|| root.From.Tables.Exists(table => IsFromSource(table.Source as SelectQuery, query)));
		}

		// Check before join elimination. A lock can cover a table even when no selected value reads it.
		static void ValidateDmlTarget(SqlStatement statement, SqlQueryExtension hint)
		{
			var target = statement switch
			{
				SqlUpdateStatement update => update.Update.Table,
				SqlDeleteStatement delete => delete.Table,
				_                         => null,
			};

			var query = statement.SelectQuery;
			while (query is { HasSetOperators: false, From.Tables: [{ Joins.Count: 0, Source: SelectQuery inner }] })
				query = inner;

			if (query is not { HasSetOperators: false, From.Tables: [{ Joins.Count: 0, Source: SqlTable table }] }
				|| !ReferenceEquals(table, target))
				throw new LinqToDBException(ErrorHelper.Oracle.Error_ForUpdateDml);

			if (hint.Arguments.TryGetValue("columns.Count", out var columns) && columns is SqlValue { Value: int count })
			{
				for (var i = 0; i < count; i++)
				{
					var column = hint.Arguments[string.Create(CultureInfo.InvariantCulture, $"columns.{i}")];
					if (!ReferenceEquals(QueryHelper.GetUnderlyingField(QueryHelper.UnwrapNullablity(column))?.Table, target))
						throw new LinqToDBException(ErrorHelper.Oracle.Error_ForUpdateDml);
				}
			}
		}

		internal static void PrepareRootQuery(SqlStatement statement, MappingSchema mappingSchema)
		{
			if (statement.SelectQuery is not { SqlQueryExtensions: { Count: > 0 } extensions } query
				|| FindLockHint(extensions, out var count) is not { } hint)
				return;

			if (count != 1)
				throw new LinqToDBException(ErrorHelper.Oracle.Error_ForUpdateMultipleClauses);

			if (statement is not SqlSelectStatement)
			{
				// ValidateDmlTarget already checked the source before optimization.
				if (statement is not (SqlUpdateStatement or SqlDeleteStatement) || HasWaitMode(hint))
					throw new LinqToDBException(ErrorHelper.Oracle.Error_ForUpdateDml);

				extensions.RemoveAll(static extension => extension.Scope == Sql.QueryExtensionScope.SubQueryHint);
				return;
			}

			if (query.HasSetOperators)
				throw new LinqToDBException(ErrorHelper.Oracle.Error_ForUpdateNestedQuery);
			if (query.Select.IsDistinct || !query.GroupBy.IsEmpty || QueryHelper.IsAggregationQuery(query))
				throw new LinqToDBException(ErrorHelper.Oracle.Error_ForUpdateAggregation);

			var take = query.Select.TakeValue;
			if (take != null && IsSkipLocked(hint))
				throw new LinqToDBException(ErrorHelper.Oracle.Error_ForUpdateSkipLockedLimit);
			if (query.Select.SkipValue != null || (take != null && !query.OrderBy.IsEmpty))
				throw new LinqToDBException(ErrorHelper.Oracle.Error_ForUpdateLimit);
			if (take != null && QueryHelper.ContainsWindowFunction(query.Select))
				throw new LinqToDBException(ErrorHelper.Oracle.Error_ForUpdateWindowLimit);
			if (take == null)
				return;

			// FETCH NEXT is incompatible with FOR UPDATE, including First/Single's implicit Take.
			// Match Oracle 11's simple-limit lowering on every Oracle dialect.
			var rownum = Oracle11SqlOptimizer.GetRowNumExpr(mappingSchema);
			query.Where.EnsureConjunction().AddLessOrEqual(rownum, take, CompareNulls.LikeSql);
			query.Select.Take(null, null);
		}

		const string HintTokenPattern = "--[^\\r\\n]*|/\\*[\\s\\S]*?\\*/|\"(?:\"\"|[^\"])*\"|[A-Za-z_][A-Za-z_0-9$#]*|[0-9]+|\\S";

#if SUPPORTS_REGEX_GENERATORS
		[GeneratedRegex(HintTokenPattern, RegexOptions.ExplicitCapture)]
		private static partial Regex HintTokenRegex();
#else
		static Regex? _hintTokenRegex;
		static Regex HintTokenRegex() => _hintTokenRegex ??= new(HintTokenPattern, RegexOptions.ExplicitCapture | RegexOptions.Compiled);
#endif

		static bool IsSkipLocked(SqlQueryExtension extension)
		{
			var (previous, last) = GetLastTokens(extension);

			return IsKeyword(previous, "SKIP") && IsKeyword(last, "LOCKED");
		}

		/// <summary>Checks for NOWAIT, SKIP LOCKED or WAIT n at the end of the hint.</summary>
		static bool HasWaitMode(SqlQueryExtension extension)
		{
			var (previous, last) = GetLastTokens(extension);

			return IsKeyword(last, "NOWAIT") || IsKeyword(previous, "WAIT") || IsSkipLocked(extension);
		}

		static bool IsKeyword(string? token, string keyword) => string.Equals(token, keyword, StringComparison.OrdinalIgnoreCase);

		static (string? Previous, string? Last) GetLastTokens(SqlQueryExtension extension)
		{
			if (!extension.Arguments.TryGetValue("hint", out var hint) || hint is not SqlValue { Value: string text })
				return default;

			string? previous = null;
			string? last = null;

			// Keep quoted identifiers and punctuation intact, but ignore SQL comments.
			foreach (Match token in HintTokenRegex().Matches(text))
			{
				var value = token.Value;
				if (value.StartsWith("--", StringComparison.Ordinal) || value.StartsWith("/*", StringComparison.Ordinal))
					continue;
				previous = last;
				last = value;
			}

			return (previous, last);
		}
	}
}
