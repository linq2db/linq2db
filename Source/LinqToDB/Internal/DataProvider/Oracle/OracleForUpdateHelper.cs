using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
			statement.VisitParentFirst(statement.SelectQuery, static (root, e) =>
			{
				if (e is SelectQuery { SqlQueryExtensions: { Count: > 0 } extensions } query && !IsFromSource(root, query))
					ValidateNestedQuery(extensions);

				return true;
			});

			if (statement is not SqlSelectStatement)
				RemoveDmlLock(statement);
		}

		static bool IsFromSource(SelectQuery? root, SelectQuery query)
		{
			return root != null
				&& (ReferenceEquals(root, query)
					|| root.From.Tables.Exists(table => IsFromSource(table.Source as SelectQuery, query)));
		}

		static IEnumerable<SelectQuery> EnumerateFromSources(SelectQuery? root)
		{
			return root == null
				? []
				: [root, .. root.From.Tables.SelectMany(static table => EnumerateFromSources(table.Source as SelectQuery))];
		}

		// UPDATE and DELETE wait for the rows they change and lock them, so a plain lock on these rows adds nothing.
		// Removed before optimization, it leaves the same SQL as a query without the hint.
		static void RemoveDmlLock(SqlStatement statement)
		{
			SqlQueryExtension? lockHint = null;
			var total = 0;

			foreach (var query in EnumerateFromSources(statement.SelectQuery))
			{
				if (query.SqlQueryExtensions is not { Count: > 0 } extensions || FindLockHint(extensions, out var count) is not { } hint)
					continue;

				lockHint ??= hint;
				total     += count;
				extensions.RemoveAll(static extension => extension.Scope == Sql.QueryExtensionScope.SubQueryHint);
			}

			if (lockHint == null)
				return;
			if (total != 1)
				throw new LinqToDBException(ErrorHelper.Oracle.Error_ForUpdateMultipleClauses);
			if (HasWaitMode(lockHint) || !LocksOnlyTarget(statement, lockHint))
				throw new LinqToDBException(ErrorHelper.Oracle.Error_ForUpdateDml);
		}

		// Runs before join elimination: a lock can cover a table even when no selected value reads it.
		static bool LocksOnlyTarget(SqlStatement statement, SqlQueryExtension hint)
		{
			var target = statement switch
			{
				SqlUpdateStatement update => update.Update.Table,
				SqlDeleteStatement delete => delete.Table,
				_                         => null,
			};

			var queries = new HashSet<ISqlTableSource>();
			var joins   = new List<SqlJoinedTable>();

			ISqlTableSource? source = statement.SelectQuery;
			while (source is SelectQuery { HasSetOperators: false, From.Tables: [{ } from] } query)
			{
				queries.Add(query);
				joins.AddRange(from.Joins);
				source = from.Source;
			}

			if (source is not SqlTable || target == null)
				return false;

			// OF locks only the tables it names, so the other joined tables do not matter.
			return hint.Arguments.TryGetValue("columns.Count", out var columns) && columns is SqlValue { Value: int count and > 0 }
				? HasOnlyColumnsOf(target, hint, count)
				: ReferenceEquals(source, target) && AreJoinedBySetters(joins, queries);
		}

		static bool HasOnlyColumnsOf(ISqlTableSource target, SqlQueryExtension hint, int count)
		{
			for (var i = 0; i < count; i++)
			{
				if (!ReferenceEquals(GetColumnTable(hint, i), target))
					return false;
			}

			return true;
		}

		static ISqlTableSource? GetColumnTable(SqlQueryExtension hint, int index)
		{
			var column = hint.Arguments[string.Create(CultureInfo.InvariantCulture, $"columns.{index}")];
			return QueryHelper.GetUnderlyingField(QueryHelper.UnwrapNullablity(column))?.Table;
		}

		/// <summary>
		/// Returns the sources that the lock of the outermost SELECT covers: the tables named by OF, or all of them.
		/// </summary>
		internal static List<ISqlTableSource> GetLockedSources(SqlStatement statement)
		{
			if (statement is not SqlSelectStatement { SelectQuery: { SqlQueryExtensions: { Count: > 0 } extensions } query }
				|| FindLockHint(extensions, out _) is not { } hint)
				return [];

			if (hint.Arguments.TryGetValue("columns.Count", out var columns) && columns is SqlValue { Value: int count and > 0 })
			{
				var tables = Enumerable.Range(0, count)
					.Select(i => GetColumnTable(hint, i))
					.OfType<ISqlTableSource>()
					.ToList();

				if (tables.Count == count)
					return tables;
			}

			return QueryHelper.EnumerateAccessibleSources(query).ToList();
		}

		/// <summary>
		/// A setter joins the association or subquery it reads to the locked query. Unlike the joins of the query itself,
		/// it is read only by the select lists, which carry the setter values.
		/// An association that only the projection of the locked query reads looks the same, so its lock is omitted too.
		/// </summary>
		static bool AreJoinedBySetters(List<SqlJoinedTable> joins, HashSet<ISqlTableSource> queries)
		{
			if (joins.Count == 0)
				return true;

			// Joins written by the user have neither mark.
			if (!joins.TrueForAll(static join => join.IsWeak || join.Cardinality != SourceCardinality.Unknown))
				return false;

			// The locked query can also read a source nested inside the joined one.
			var joined = joins
				.SelectMany(static join => QueryHelper.EnumerateAccessibleSources(join.Table))
				.ToList();

			return queries
				.Cast<SelectQuery>()
				.All(query => !ReadsJoin(query.Where, queries, joined) && !ReadsJoin(query.OrderBy, queries, joined));
		}

		static bool ReadsJoin(IQueryElement element, HashSet<ISqlTableSource> queries, List<ISqlTableSource> joined)
		{
			return QueryHelper.IsDependsOnSources(element, joined)
				|| element.Find((queries, joined), static (context, e) =>
					e is SqlColumn { Parent: { } parent } column
						&& context.queries.Contains(parent)
						&& ReadsJoin(column.Expression, context.queries, context.joined)) != null;
		}

		internal static void PrepareRootQuery(SqlStatement statement, MappingSchema mappingSchema)
		{
			if (statement is not SqlSelectStatement { SelectQuery: { SqlQueryExtensions: { Count: > 0 } extensions } query }
				|| FindLockHint(extensions, out var count) is not { } hint)
				return;

			if (count != 1)
				throw new LinqToDBException(ErrorHelper.Oracle.Error_ForUpdateMultipleClauses);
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
