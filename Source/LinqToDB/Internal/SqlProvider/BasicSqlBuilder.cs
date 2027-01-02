using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Data.Linq;
using System.Data.SqlTypes;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

using LinqToDB.DataProvider;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Infrastructure;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.SqlProvider
{
	public abstract partial class BasicSqlBuilder : ISqlBuilder
	{
		#region Init

		protected BasicSqlBuilder(IDataProvider? provider, MappingSchema mappingSchema, DataOptions dataOptions, ISqlOptimizer sqlOptimizer, SqlProviderFlags sqlProviderFlags)
		{
			DataProvider       = provider;
			MappingSchema      = mappingSchema;
			DataOptions        = dataOptions;
			SqlOptimizer       = sqlOptimizer;
			SqlProviderFlags   = sqlProviderFlags;
			NullabilityContext = NullabilityContext.NonQuery;
		}

		protected BasicSqlBuilder(BasicSqlBuilder parentBuilder)
		{
			DataProvider       = parentBuilder.DataProvider;
			MappingSchema      = parentBuilder.MappingSchema;
			DataOptions        = parentBuilder.DataOptions;
			SqlOptimizer       = parentBuilder.SqlOptimizer;
			SqlProviderFlags   = parentBuilder.SqlProviderFlags;
			TablePath          = parentBuilder.TablePath;
			QueryName          = parentBuilder.QueryName;
			TableIDs           = parentBuilder.TableIDs ??= new(StringComparer.Ordinal);
			NullabilityContext = parentBuilder.NullabilityContext;
			// Nested builders (subqueries, CTE bodies, set-operation parts) must share the parent's
			// finalized aliases: names live in this context, not on the AST nodes, so a fresh empty
			// context would make every name resolve to its raw node value.
			AliasesContext     = parentBuilder.AliasesContext;
		}

		// Default to an empty context (all accessors fall back to the node's own value) so that any
		// SQL-rendering path that runs before BuildSql assigns the real one still resolves names.
		public AliasesContext           AliasesContext      { get; protected set; } = new();
		public ISqlBuilderRenderContext RenderContext       { get; protected set; } = null!;
		public MappingSchema            MappingSchema       { get;                }
		public StringBuilder            StringBuilder       { get; set;           } = null!;
		public SqlProviderFlags         SqlProviderFlags    { get;                }
		public DataOptions              DataOptions         { get;                }
		public NullabilityContext       NullabilityContext  { get; set; }

		protected IDataProvider?      DataProvider;
		protected ValueToSqlConverter ValueToSqlConverter => MappingSchema.ValueToSqlConverter;
		protected SqlStatement        Statement = null!;
		protected int                 Indent;
		protected Step                BuildStep;
		protected ISqlOptimizer       SqlOptimizer;
		protected ColumnAliasMode     AliasMode;

		#endregion

		#region Build Flags

		bool _disableAlias;

		#endregion

		#region Support Flags

		public virtual bool IsNestedJoinSupported           => true;
		public virtual bool IsNestedJoinParenthesisRequired => false;

		/// <summary>
		/// Identifies CTE clause location:
		/// <list type="bullet">
		/// <item><see langword="true" /> (default): WITH clause goes first in query</item>
		/// <item><see langword="false" />: WITH clause goes before SELECT</item>
		/// </list>
		/// </summary>
		public virtual bool CteFirst => true;

		/// <summary>
		/// <see langword="true" /> if it is needed to wrap join condition with ()
		/// </summary>
		/// <example>
		/// <code>
		/// INNER JOIN Table2 t2 ON (t1.Value = t2.Value)
		/// </code>
		/// </example>
		public virtual bool WrapJoinCondition => false;

		/// <summary>
		/// <see langword="true" /> if provider requires <c>OVER ()</c> clause to be present in window function <c>WITHIN GROUP</c>.
		/// Currently only SQL Server
		/// </summary>
		protected virtual bool IsOverRequiredWithinGroup => false;

		protected virtual bool CanSkipRootAliases(SqlStatement statement)
		{
			// Providers whose final SELECT can't carry two columns with the same name - SqlCe / YDB reject
			// it at the server, Access' reader can't map the duplicate back by name so a raw
			// ToSqlQuery -> Query<T> round-trip returns defaults - must emit final aliases when the root
			// SELECT has a name collision, so the aliasing-pass-uniquified names (PersonID / PersonID_1) are
			// rendered. Non-colliding selects are unaffected. #5599 / #5657.
			if (RequiresUniqueRootColumnNames && RootSelectHasDuplicateColumnNames(statement))
				return false;

			return true;
		}

		/// <summary>
		/// <see langword="true" /> when the provider's final SELECT cannot contain two columns that render
		/// with the same result-set name. Such providers force final aliases for a root column-name
		/// collision (see <see cref="CanSkipRootAliases"/>) instead of skipping root aliases.
		/// </summary>
		protected virtual bool RequiresUniqueRootColumnNames => false;

		// True when the root SELECT projects two columns that render with the same result-set name: bare
		// fields sharing a physical column name (e.g. `select new { p.ID, d.PersonID }` where both map to
		// PersonID), or a derived-subquery column colliding with such a field (e.g. the same name reached via
		// `db.Doctor.Select(x => x.PersonID).AsSubQuery()` joined to a table exposing PersonID). The aliasing
		// pass already uniquified the collision in the context (PersonID / PersonID_1); this detects it so
		// CanSkipRootAliases can force those aliases to be emitted for providers that can't tolerate duplicate
		// result-column names.
		bool RootSelectHasDuplicateColumnNames(SqlStatement statement)
		{
			var select = statement.SelectQuery?.Select;
			if (select is null || select.Columns.Count < 2)
				return false;

			HashSet<string>? names = null;
			foreach (var column in select.Columns)
			{
				// The result-set name a column renders with when its alias is skipped: a bare field renders
				// its finalized field name, a reference to a sub-query / derived-table column renders that
				// column's finalized alias. Computed columns render without a usable name and carry unique
				// synthetic aliases, so they never collide by name.
				var name = column.Expression switch
				{
					SqlFieldBase field => AliasesContext.GetFieldName(field),
					SqlColumn nested   => AliasesContext.GetColumnAlias(nested),
					_                  => null,
				};

				if (!string.IsNullOrEmpty(name))
				{
					names ??= new(StringComparer.OrdinalIgnoreCase);
					if (!names.Add(name!))
						return true;
				}
			}

			return false;
		}

		/// <summary>
		/// Placement of the optional <c>WHERE &lt;predicate&gt;</c> that guards the UPDATE branch of
		/// an <c>InsertOrUpdate</c>-as-MERGE rendering:
		/// <list type="bullet">
		///   <item><see langword="false" /> (default, SQL Server / PostgreSQL 15+) — emits
		///     <c>WHEN MATCHED AND &lt;predicate&gt; THEN UPDATE SET …</c>.</item>
		///   <item><see langword="true" /> (Oracle) — emits
		///     <c>WHEN MATCHED THEN UPDATE SET … WHERE &lt;predicate&gt;</c>.</item>
		/// </list>
		/// </summary>
		protected virtual bool IsUpsertUpdateWhereAfterSet => false;

		#endregion

		#region Formatting
		/// <summary>
		/// Inline comma separator.
		/// Default value: <code>", "</code>
		/// </summary>
		protected virtual string InlineComma => ", ";

		// some providers could define different separator, e.g. DB2 iSeries OleDb provider needs ", " as separator
		/// <summary>
		/// End-of-line comma separator.
		/// Default value: <code>","</code>
		/// </summary>
		protected virtual string Comma => ",";

		/// <summary>
		/// End-of-line open parentheses element.
		/// Default value: <code>"("</code>
		/// </summary>
		protected virtual string OpenParens => "(";

		protected StringBuilder RemoveInlineComma()
		{
			StringBuilder.Length -= InlineComma.Length;
			return StringBuilder;
		}

		#endregion

		[Flags]
		public enum ColumnAliasMode
		{
			None              = 0,
			SkipAlias         = 1 << 0,
			CompareFieldNames = 1 << 1,
		}

		#region BuildSql

		public void BuildSql(SqlStatement statement, StringBuilder sb, ISqlBuilderRenderContext renderContext, AliasesContext aliases, NullabilityContext? nullabilityContext,
			int startIndent = 0)
		{
			AliasesContext = aliases;

			var columnAliasMode = ColumnAliasMode.CompareFieldNames;
			if (!DataOptions.SqlOptions.GenerateFinalAliases && CanSkipRootAliases(statement))
				columnAliasMode |= ColumnAliasMode.SkipAlias;

			BuildSql(statement, sb, renderContext, startIndent, columnAliasMode, nullabilityContext: nullabilityContext);
		}

		protected virtual void BuildSetOperation(SetOperation operation, StringBuilder sb)
		{
			sb.Append(
				operation switch
				{
					SetOperation.Union        => "UNION",
					SetOperation.UnionAll     => "UNION ALL",
					SetOperation.Except       => "EXCEPT",
					SetOperation.ExceptAll    => "EXCEPT ALL",
					SetOperation.Intersect    => "INTERSECT",
					SetOperation.IntersectAll => "INTERSECT ALL",
					_ => throw new ArgumentOutOfRangeException(nameof(operation), operation, message: null),
				}
			);
		}

		protected virtual void BuildSql(
			SqlStatement statement,
			StringBuilder sb,
			ISqlBuilderRenderContext renderContext,
			int indent,
			ColumnAliasMode aliasMode,
			NullabilityContext? nullabilityContext
		)
		{
			Statement           = statement;
			StringBuilder       = sb;
			RenderContext       = renderContext;
			Indent              = indent;
			AliasMode           = aliasMode;
			_setOperatorsBuilt  = false;

			NullabilityContext = nullabilityContext ?? NullabilityContext.GetContext(statement.SelectQuery);
			if (statement.SelectQuery != null)
				NullabilityContext = NullabilityContext.WithQuery(statement.SelectQuery);

			BuildSql();

			if (!_setOperatorsBuilt)
				BuildSetOperators(statement, indent, aliasMode);

			switch (statement.QueryType)
			{
				case QueryType.Select:
				case QueryType.Delete:
				case QueryType.Update:
				case QueryType.Insert:
					BuildStep = Step.QueryExtensions;
					BuildQueryExtensions(statement);
					break;
			}

			FinalizeBuildQuery(statement);
		}

		protected virtual void MergeSqlBuilderData(BasicSqlBuilder sqlBuilder)
		{
		}

		List<Action>? _finalBuilders;

		protected virtual void FinalizeBuildQuery(SqlStatement statement)
		{
			if (_finalBuilders != null)
				foreach (var builder in _finalBuilders)
					builder();
		}

		#endregion

		#region Overrides

		protected virtual void BuildSqlBuilder(SelectQuery selectQuery, int indent, ColumnAliasMode aliasMode)
		{
			// TAKE/SKIP were resolved into Select.TakeValue/SkipValue during render-prep (SqlExpressionConvertVisitor.ResolveSkipTakeValues),
			// so the builder reads them directly instead of calling the optimizer at render.
			var takeExpr = selectQuery.Select.TakeValue;
			var skipExpr = selectQuery.Select.SkipValue;

			if (!SqlProviderFlags.GetIsSkipSupportedFlag(takeExpr)
				&& skipExpr != null)
				throw new LinqToDBException(ErrorHelper.Error_Skip_in_Subquery);

			var sqlBuilder = (BasicSqlBuilder)CreateSqlBuilder();
			sqlBuilder.BuildSql(
				new SqlSelectStatement(selectQuery) { ParentStatement = Statement }, StringBuilder, RenderContext, indent, aliasMode, NullabilityContext);
			MergeSqlBuilderData(sqlBuilder);
		}

		protected abstract ISqlBuilder CreateSqlBuilder();

		protected string WithStringBuilderBuildExpression(ISqlExpression expr)
		{
			using var sb = Pools.StringBuilder.Allocate();

			var current   = StringBuilder;
			StringBuilder = sb.Value;

			BuildExpression(expr);

			StringBuilder = current;

			return sb.Value.ToString();
		}

		/// <summary>
		/// Renders an argument of a template of the <see cref="Precedence"/> class <paramref name="precedence"/> (any other
		/// value means the nearest constant), with parentheses when this dialect needs them there.
		/// </summary>
		protected string WithStringBuilderBuildExpression(int precedence, ISqlExpression expr)
		{
			using var sb = Pools.StringBuilder.Allocate();

			var current          = StringBuilder;
			var exposedPrefix    = _exposedPrefix;
			var templateArgument = _templateArgument;

			StringBuilder     = sb.Value;
			_templateArgument = true;

			BuildOperand(PrecedenceTable.ForTemplate(precedence), null, rightOperand: true, expr);

			StringBuilder     = current;
			_exposedPrefix    = exposedPrefix;
			_templateArgument = templateArgument;

			return sb.Value.ToString();
		}

		/// <summary>
		/// Set while a template placeholder argument renders: a negative literal there is left bare, because a
		/// template may put the placeholder where only a literal is accepted (<c>INTERVAL {0} DAY</c>).
		/// </summary>
		bool _templateArgument;

		protected string WithStringBuilder<TContext>(Action<TContext> func, TContext context)
		{
			using var sb = Pools.StringBuilder.Allocate();

			var current   = StringBuilder;
			StringBuilder = sb.Value;

			func(context);

			StringBuilder = current;

			return sb.Value.ToString();
		}

		void WithStringBuilder<TContext>(StringBuilder sb, Action<TContext> func, TContext context)
		{
			var current = StringBuilder;

			StringBuilder = sb;

			func(context);

			StringBuilder = current;
		}

		protected virtual bool ParenthesizeJoin(List<SqlJoinedTable> joins)
		{
			return false;
		}

		protected virtual void BuildSql()
		{
			BuildSqlImpl();
		}

		void BuildSqlImpl()
		{
			switch (Statement.QueryType)
			{
				case QueryType.Select        : BuildSelectQuery((SqlSelectStatement)Statement);                                                                 break;
				case QueryType.Delete        : BuildDeleteQuery((SqlDeleteStatement)Statement);                                                                 break;
				case QueryType.Update        : BuildUpdateQuery((SqlUpdateStatement)Statement, Statement.SelectQuery!, ((SqlUpdateStatement)Statement).Update); break;
				case QueryType.Insert        : BuildInsertQuery((SqlInsertStatement)Statement, ((SqlInsertStatement)Statement).Insert, false);                  break;
				case QueryType.InsertOrUpdate: BuildInsertOrUpdateQuery((SqlInsertOrUpdateStatement)Statement);                                                 break;
				case QueryType.CreateTable   : BuildCreateTableStatement((SqlCreateTableStatement)Statement);                                                   break;
				case QueryType.DropTable     : BuildDropTableStatement((SqlDropTableStatement)Statement);                                                       break;
				case QueryType.TruncateTable : BuildTruncateTableStatement((SqlTruncateTableStatement)Statement);                                               break;
				case QueryType.Merge         : BuildMergeStatement((SqlMergeStatement)Statement);                                                               break;
				case QueryType.MultiInsert   : BuildMultiInsertQuery((SqlMultiInsertStatement)Statement);                                                       break;
				case QueryType.Raw           : BuildRawStatement((SqlRawStatement)Statement);                                                                   break;
				default                      : BuildUnknownQuery();                                                                                             break;
			}
		}

		protected virtual void BuildRawStatement(SqlRawStatement statement)
		{
			BuildExpression(statement.Expression);
		}

		bool _setOperatorsBuilt;

		/// <summary>
		/// Renders the set operators of the statement's query. An insert calls it right after its source, ahead of
		/// <c>RETURNING</c> or the identity clause; a statement that does not call it gets them after the whole statement.
		/// </summary>
		protected void BuildSetOperators(SqlStatement statement, int indent, ColumnAliasMode aliasMode)
		{
			if (statement.SelectQuery is not { HasSetOperators: true } selectQuery)
				return;

			_setOperatorsBuilt = true;

			foreach (var union in selectQuery.SetOperators)
			{
				AppendIndent();
				BuildSetOperation(union.Operation, StringBuilder);
				StringBuilder.AppendLine();

				var sqlBuilder = ((BasicSqlBuilder)CreateSqlBuilder());
				sqlBuilder.BuildSql(
					new SqlSelectStatement(union.SelectQuery) { ParentStatement = statement }, StringBuilder,
					RenderContext, indent,
					aliasMode, NullabilityContext);
				MergeSqlBuilderData(sqlBuilder);
			}
		}

		protected void BuildSqlForUnion()
		{
			if (Statement.SelectQuery?.SqlQueryExtensions is not null)
			{
				var isUnion =
					Statement.SelectQuery is { HasSetOperators: true } ||
					(Statement.ParentStatement?.SelectQuery is { HasSetOperators: true } sq && sq.SetOperators.Exists(s => s.SelectQuery == Statement.SelectQuery));

				if (isUnion)
				{
					AppendIndent().AppendLine("(");
					Indent++;
					BuildSqlImpl();
					Indent--;
					AppendIndent().AppendLine(")");

					return;
				}
			}

			BuildSqlImpl();
		}

		protected virtual void BuildDeleteQuery(SqlDeleteStatement deleteStatement)
		{
			BuildStep = Step.Tag;               BuildTag(deleteStatement);
			BuildStep = Step.WithClause;        BuildWithClause(deleteStatement.With);
			BuildStep = Step.DeleteClause;      BuildDeleteClause(deleteStatement);
			BuildStep = Step.FromClause;        BuildDeleteFromClause(deleteStatement);
			BuildStep = Step.AlterDeleteClause; BuildAlterDeleteClause(deleteStatement);
			BuildStep = Step.WhereClause;       BuildWhereClause(deleteStatement.SelectQuery);
			BuildStep = Step.GroupByClause;     BuildGroupByClause(deleteStatement.SelectQuery);
			BuildStep = Step.HavingClause;      BuildHavingClause(deleteStatement.SelectQuery);
			BuildStep = Step.OrderByClause;     BuildOrderByClause(deleteStatement.SelectQuery);
			BuildStep = Step.OffsetLimit;       BuildOffsetLimit(deleteStatement.SelectQuery);
			BuildStep = Step.Output;            BuildOutputSubclause(deleteStatement.OutputClause);
			BuildStep = Step.QueryExtensions;   BuildSubQueryExtensions(deleteStatement);
		}

		protected void BuildDeleteQuery2(SqlDeleteStatement deleteStatement)
		{
			BuildStep = Step.Tag;          BuildTag(deleteStatement);
			BuildStep = Step.DeleteClause; BuildDeleteClause(deleteStatement);

			while (StringBuilder[StringBuilder.Length - 1] == ' ')
				StringBuilder.Length--;

			StringBuilder.AppendLine();
			AppendIndent().AppendLine(OpenParens);

			++Indent;

			var selectStatement = new SqlSelectStatement(deleteStatement.SelectQuery)
			{ ParentStatement = deleteStatement, With = deleteStatement.WithClause };

			var sqlBuilder = (BasicSqlBuilder)CreateSqlBuilder();
			sqlBuilder.BuildSql(selectStatement, StringBuilder, RenderContext, AliasesContext, NullabilityContext, Indent);
			MergeSqlBuilderData(sqlBuilder);

			--Indent;

			AppendIndent().AppendLine(")");
		}

		protected virtual void BuildUpdateQuery(SqlStatement statement, SelectQuery selectQuery, SqlUpdateClause updateClause)
		{
			BuildStep = Step.Tag;          BuildTag(statement);
			BuildStep = Step.WithClause;   BuildWithClause(statement.WithClause);
			BuildStep = Step.UpdateClause; BuildUpdateClause(Statement, selectQuery, updateClause);

			if (SqlProviderFlags.IsUpdateFromSupported)
			{
				BuildStep = Step.FromClause; BuildFromClause(Statement, selectQuery);
			}

			BuildStep = Step.WhereClause;     BuildUpdateWhereClause(selectQuery);
			BuildStep = Step.GroupByClause;   BuildGroupByClause(selectQuery);
			BuildStep = Step.HavingClause;    BuildHavingClause(selectQuery);
			BuildStep = Step.OrderByClause;   BuildOrderByClause(selectQuery);
			BuildStep = Step.OffsetLimit;     BuildOffsetLimit(selectQuery);
			BuildStep = Step.Output;          BuildOutputSubclause(statement.OutputClause);
			BuildStep = Step.QueryExtensions; BuildSubQueryExtensions(statement);
		}

		protected virtual void BuildSelectQuery(SqlSelectStatement selectStatement)
		{
			var queryName = QueryName;
			var tablePath = TablePath;

			if (selectStatement.SelectQuery.QueryName is not null && SqlProviderFlags.IsNamingQueryBlockSupported)
			{
				QueryName = selectStatement.SelectQuery.QueryName;
				TablePath = null;
			}

			BuildStep = Step.Tag;             BuildTag(selectStatement);
			BuildStep = Step.WithClause;      BuildWithClause(selectStatement.With);
			BuildStep = Step.SelectClause;    BuildSelectClause(selectStatement.SelectQuery);
			BuildStep = Step.FromClause;      BuildFromClause(selectStatement, selectStatement.SelectQuery);
			BuildStep = Step.WhereClause;     BuildWhereClause(selectStatement.SelectQuery);
			BuildStep = Step.GroupByClause;   BuildGroupByClause(selectStatement.SelectQuery);
			BuildStep = Step.HavingClause;    BuildHavingClause(selectStatement.SelectQuery);
			BuildStep = Step.OrderByClause;   BuildOrderByClause(selectStatement.SelectQuery);
			BuildStep = Step.OffsetLimit;     BuildOffsetLimit(selectStatement.SelectQuery);
			BuildStep = Step.QueryExtensions; BuildSubQueryExtensions(selectStatement);

			TablePath = tablePath;
			QueryName = queryName;
		}

		protected virtual void BuildCteBody(SelectQuery selectQuery)
		{
			if (selectQuery.From.Tables is [{ Source: SqlDataModificationTable dataModification }])
			{
				BuildDataModificationCteBody(selectQuery, dataModification);
				return;
			}

			var sqlBuilder = (BasicSqlBuilder)CreateSqlBuilder();
			sqlBuilder.BuildSql(new SqlSelectStatement(selectQuery), StringBuilder, RenderContext, Indent, AliasMode, NullabilityContext);
			MergeSqlBuilderData(sqlBuilder);
		}

		SqlOutputClause? _dataModificationOutput;

		// A CTE body over a data-modifying table renders as that statement, returning the body columns. The output list is
		// built here from the body, which is the only representation of it, so the cached statement is left unchanged.
		void BuildDataModificationCteBody(SelectQuery body, SqlDataModificationTable table)
		{
			var target  = table.Statement switch
			{
				SqlInsertStatement insert => insert.Insert.Into!,
				_                         => throw new LinqToDBException(ErrorHelper.Error_OutputQuery_NotSupported),
			};

			var context = (table, target, special: SqlProviderFlags.OutputInsertUseSpecialTable);
			var columns = body.Select.Columns.Select(column => column.Expression.Convert(context, static (visitor, e) =>
			{
				if (e is SqlField field && field.Table == visitor.Context.table)
				{
					var targetField = visitor.Context.target.Fields.Find(f => string.Equals(f.Name, field.Name, StringComparison.Ordinal))
						?? (field.IsDynamic ? new SqlField(field) { Table = visitor.Context.target } : null)
						?? throw new InvalidOperationException($"Field '{field.Name}' not found in table '{visitor.Context.target}'.");

					return visitor.Context.special
						? new SqlAnchor(targetField, SqlAnchor.AnchorKindEnum.Inserted)
						: targetField;
				}

				return e;
			})).ToList();

			var sqlBuilder = (BasicSqlBuilder)CreateSqlBuilder();

			sqlBuilder._dataModificationOutput = new SqlOutputClause { OutputColumns = columns.Count > 0 ? columns : null };
			sqlBuilder.BuildSql(table.Statement, StringBuilder, RenderContext, Indent, AliasMode, NullabilityContext);

			MergeSqlBuilderData(sqlBuilder);
		}

		protected virtual void BuildInsertQuery(SqlStatement statement, SqlInsertClause insertClause, bool addAlias)
		{
			if (!CteFirst && statement is SqlStatementWithQueryBase withQuery && withQuery.With?.Clauses.Count > 0)
			{
				BuildInsertQuery2(statement, insertClause, addAlias);
				return;
			}

			BuildStep = Step.Tag;          BuildTag(statement);
			BuildStep = Step.WithClause;   BuildWithClause(statement.WithClause);
			BuildStep = Step.InsertClause; BuildInsertClause(statement, insertClause, addAlias);

			if (statement.QueryType == QueryType.Insert && statement.SelectQuery!.From.Tables.Count != 0)
			{
				BuildStep = Step.SelectClause;    BuildSelectClause(statement.SelectQuery);
				BuildStep = Step.FromClause;      BuildFromClause(statement, statement.SelectQuery);
				BuildStep = Step.WhereClause;     BuildWhereClause(statement.SelectQuery);
				BuildStep = Step.GroupByClause;   BuildGroupByClause(statement.SelectQuery);
				BuildStep = Step.HavingClause;    BuildHavingClause(statement.SelectQuery);
				BuildStep = Step.OrderByClause;   BuildOrderByClause(statement.SelectQuery);
				BuildStep = Step.OffsetLimit;     BuildOffsetLimit(statement.SelectQuery);
				BuildStep = Step.QueryExtensions; BuildSubQueryExtensions(statement);

				BuildSetOperators(statement, Indent, AliasMode);
			}

			if (insertClause.WithIdentity)
				BuildGetIdentity(insertClause);
			else
			{
				BuildStep = Step.Output;
				BuildOutputSubclause(_dataModificationOutput ?? statement.OutputClause);
			}
		}

		protected void BuildInsertQuery2(SqlStatement statement, SqlInsertClause insertClause, bool addAlias)
		{
			BuildStep = Step.Tag;          BuildTag(statement);
			BuildStep = Step.InsertClause; BuildInsertClause(statement, insertClause, addAlias);

			BuildStep = Step.WithClause;   BuildWithClause(statement.WithClause);

			if (statement.QueryType == QueryType.Insert && statement.SelectQuery!.From.Tables.Count != 0)
			{
				BuildStep = Step.SelectClause;    BuildSelectClause(statement.SelectQuery);
				BuildStep = Step.FromClause;      BuildFromClause(statement, statement.SelectQuery);
				BuildStep = Step.WhereClause;     BuildWhereClause(statement.SelectQuery);
				BuildStep = Step.GroupByClause;   BuildGroupByClause(statement.SelectQuery);
				BuildStep = Step.HavingClause;    BuildHavingClause(statement.SelectQuery);
				BuildStep = Step.OrderByClause;   BuildOrderByClause(statement.SelectQuery);
				BuildStep = Step.OffsetLimit;     BuildOffsetLimit(statement.SelectQuery);
				BuildStep = Step.QueryExtensions; BuildSubQueryExtensions(statement);

				BuildSetOperators(statement, Indent, AliasMode);
			}

			if (insertClause.WithIdentity)
				BuildGetIdentity(insertClause);
			else
				BuildOutputSubclause(_dataModificationOutput ?? statement.OutputClause);
		}

		protected virtual void BuildMultiInsertQuery(SqlMultiInsertStatement statement)
			=> throw new LinqToDBException(ErrorHelper.Error_MutiTable_Insert);

		protected virtual void BuildUnknownQuery()
		{
			throw new LinqToDBException($"Unknown query type '{Statement.QueryType}'.");
		}

		// Default implementation. Doesn't generate linked server and package name components.
		public virtual StringBuilder BuildObjectName(
			StringBuilder sb,
			SqlObjectName name,
			ConvertType objectType = ConvertType.NameToQueryTable,
			bool escape = true,
			TableOptions tableOptions = TableOptions.NotSet,
			bool withoutSuffix = false
		)
		{
			if (name.Database != null)
			{
				(escape ? Convert(sb, name.Database, ConvertType.NameToDatabase) : sb.Append(name.Database))
					.Append('.');
				if (name.Schema == null)
					sb.Append('.');
			}

			if (name.Schema != null)
			{
				(escape ? Convert(sb, name.Schema, ConvertType.NameToSchema) : sb.Append(name.Schema))
					.Append('.');
			}

			return escape ? Convert(sb, name.Name, objectType) : sb.Append(name.Name);
		}

		protected virtual StringBuilder BuildObjectNameSuffix(StringBuilder sb, SqlObjectName name, bool escape)
		{
			return sb;
		}

		public string ConvertInline(string value, ConvertType convertType)
		{
			using var sb = Pools.StringBuilder.Allocate();
			return Convert(sb.Value, value, convertType).ToString();
		}

		public virtual StringBuilder Convert(StringBuilder sb, string value, ConvertType convertType)
		{
			sb.Append(value);
			return sb;
		}

		#endregion

		#region Build CTE

		protected virtual bool IsRecursiveCteKeywordRequired => false;
		protected virtual bool IsCteColumnListSupported      => true;

		/// <summary>
		/// Providers that understand <c>WITH cte AS MATERIALIZED (...)</c> override this to
		/// <see langword="true"/>. Currently: PostgreSQL 12+, SQLite 3.35+, ClickHouse 26.3+.
		/// </summary>
		protected virtual bool SupportsMaterializedCteHint => false;

		/// <summary>
		/// Providers that understand <c>WITH cte AS NOT MATERIALIZED (...)</c> override this to
		/// <see langword="true"/>. Defaults to <see cref="SupportsMaterializedCteHint"/> because most
		/// engines support both polarities; ClickHouse is an exception (no <c>NOT MATERIALIZED</c>).
		/// </summary>
		protected virtual bool SupportsNotMaterializedCteHint => SupportsMaterializedCteHint;

		bool ShouldEmitMaterializedCteHint(CteClause cte, out bool isMaterialized)
		{
			if (cte.Annotations.FindAnnotation(CteAnnotationNames.Materialized) is { Value: bool mat })
			{
				isMaterialized = mat;

				return mat
					? SupportsMaterializedCteHint
					: SupportsNotMaterializedCteHint;
			}

			isMaterialized = false;
			return false;
		}

		/// <summary>
		/// Lets a provider replace the default <c>AS</c> keyword emitted between the CTE header and body,
		/// for example to emit <c>AS MATERIALIZED</c> via <see cref="BuildCteHeaderHint"/>.
		/// </summary>
		protected virtual bool SuppressCteAsKeyword(CteClause cte)
			=> ShouldEmitMaterializedCteHint(cte, out _);

		/// <summary>
		/// Emitted between the CTE name / column list and the opening parenthesis of the CTE body.
		/// Default implementation emits <c>AS MATERIALIZED</c> / <c>AS NOT MATERIALIZED</c> when
		/// the corresponding support flag is <see langword="true"/> and a <see cref="CteAnnotationNames.Materialized"/>
		/// annotation is present on the CTE. Providers with non-ANSI hint syntax (e.g. Oracle <c>/*+ MATERIALIZE */</c>)
		/// override this method fully.
		/// </summary>
		protected virtual void BuildCteHeaderHint(CteClause cte)
		{
			if (ShouldEmitMaterializedCteHint(cte, out var isMaterialized))
			{
				AppendIndent();
				StringBuilder.AppendLine(isMaterialized ? "AS MATERIALIZED" : "AS NOT MATERIALIZED");
			}
		}

		protected virtual void BuildWithClause(SqlWithClause? with)
		{
			if (with == null || with.Clauses.Count == 0)
				return;

			var first = true;

			foreach (var cte in with.Clauses)
			{
				if (first)
				{
					AppendIndent();
					StringBuilder.Append("WITH ");

					if (IsRecursiveCteKeywordRequired && with.Clauses.Exists(c => c.IsRecursive))
						StringBuilder.Append("RECURSIVE ");

					first = false;
				}
				else
				{
					StringBuilder.AppendLine(Comma);
					AppendIndent();
				}

				BuildObjectName(StringBuilder, new(cte.Name!), ConvertType.NameToCteName, true, TableOptions.NotSet);

				if (IsCteColumnListSupported)
				{
					if (cte.Fields.Count > 3)
					{
						StringBuilder.AppendLine();
						AppendIndent(); StringBuilder.AppendLine(OpenParens);
						++Indent;

						var firstField = true;
						foreach (var field in cte.Fields)
						{
							if (!firstField)
								StringBuilder.AppendLine(Comma);
							firstField = false;
							AppendIndent();
							Convert(StringBuilder, AliasesContext.GetFieldName(field), ConvertType.NameToQueryField);
						}

						--Indent;
						StringBuilder.AppendLine();
						AppendIndent(); StringBuilder.AppendLine(")");
					}
					else if (cte.Fields.Count > 0)
					{
						StringBuilder.Append(" (");

						var firstField = true;
						foreach (var field in cte.Fields)
						{
							if (!firstField)
								StringBuilder.Append(InlineComma);
							firstField = false;
							Convert(StringBuilder, AliasesContext.GetFieldName(field), ConvertType.NameToQueryField);
						}

						StringBuilder.AppendLine(")");
					}
					else
						StringBuilder.Append(' ');
				}
				else
					StringBuilder.Append(' ');

				BuildCteHeaderHint(cte);

				if (!SuppressCteAsKeyword(cte))
				{
					AppendIndent();
					StringBuilder.AppendLine("AS");
				}

				AppendIndent();
				StringBuilder.AppendLine(OpenParens);

				Indent++;

				BuildCteBody(cte.Body!);

				Indent--;

				AppendIndent();
				StringBuilder.Append(')');
			}

			StringBuilder.AppendLine();
		}

		#endregion

		#region Build Select

		protected virtual void BuildSelectClause(SelectQuery selectQuery)
		{
			AppendIndent();
			StringBuilder.Append("SELECT");

			StartStatementQueryExtensions(selectQuery);

			if (selectQuery.Select.IsDistinct)
				BuildDistinctModifier(selectQuery);

			BuildSkipFirst(selectQuery);

			StringBuilder.AppendLine();
			BuildColumns(selectQuery);
		}

		/// <summary>
		/// Emits the <c>DISTINCT</c> modifier. Overridden by providers that support <c>DISTINCT ON (...)</c>
		/// (see <see cref="SqlProviderFlags.IsDistinctOnSupported"/>); the base emits a plain <c>DISTINCT</c>.
		/// </summary>
		protected virtual void BuildDistinctModifier(SelectQuery selectQuery)
		{
			StringBuilder.Append(" DISTINCT");
		}

		/// <summary>
		/// Renders the <c>ON (expr, ...)</c> part of a <c>DISTINCT ON</c> clause. Called from a
		/// <see cref="BuildDistinctModifier"/> override on providers that support the syntax, right after the
		/// <c>DISTINCT</c> keyword. Expressions are rendered exactly as in <c>ORDER BY</c> so the leading-prefix
		/// match PostgreSQL/DuckDB require holds.
		/// </summary>
		protected void BuildDistinctOnExpressions(SelectQuery selectQuery)
		{
			var select = selectQuery.Select;
			if (select.DistinctOn is not { Count: > 0 } onExpressions)
				return;

			StringBuilder.Append(" ON (");
			for (var i = 0; i < onExpressions.Count; i++)
			{
				if (i > 0)
					StringBuilder.Append(InlineComma);
				BuildExpressionForOrderBy(onExpressions[i]);
			}

			StringBuilder.Append(')');
		}

		protected virtual void StartStatementQueryExtensions(SelectQuery? selectQuery)
		{
			if (selectQuery?.QueryName is { } queryName)
				StringBuilder
					.Append(" /* ")
					.Append(queryName)
					.Append(" */")
					;
		}

		protected virtual void BuildColumns(SelectQuery selectQuery)
		{
			Indent++;

			var first = true;

			var select = selectQuery.Select;

			// Column aliases are stored in the object-identity-keyed AliasesContext, not on the SqlColumn node, so each
			// column's alias is looked up via GetColumnAlias(column) below. The builder renders the AST as-is - the
			// convert pass ran earlier, in structural prepare - so these columns are never rebuilt here.
			for (var i = 0; i < select.Columns.Count; i++)
			{
				var col = select.Columns[i];

				if (!first)
					StringBuilder.AppendLine(Comma);

				first = false;

				var addAlias = true;
				var expr     = col.Expression;
				var colAlias = AliasesContext.GetColumnAlias(col);

				AppendIndent();
				BuildColumnExpression(selectQuery, expr, colAlias, ref addAlias);

				if (!AliasMode.HasFlag(ColumnAliasMode.SkipAlias) && addAlias && !string.IsNullOrEmpty(colAlias))
				{
					StringBuilder.Append(" as ");
					Convert(StringBuilder, colAlias!, ConvertType.NameToQueryFieldAlias);
				}
			}

			if (first)
				AppendIndent().Append('*');

			Indent--;

			StringBuilder.AppendLine();
		}

		protected virtual void BuildOutputColumnExpressions(IReadOnlyList<ISqlExpression> expressions)
		{
			Indent++;

			var first = true;

			foreach (var expr in expressions)
			{
				if (!first)
					StringBuilder.AppendLine(Comma);

				first = false;

				var addAlias  = true;

				AppendIndent();
				BuildColumnExpression(null, expr, null, ref addAlias);
			}

			Indent--;

			StringBuilder.AppendLine();
		}

		protected virtual void BuildColumnExpression(SelectQuery? selectQuery, ISqlExpression expr, string? alias, ref bool addAlias)
		{
			BuildExpression(expr, true, true, alias, ref addAlias, true);
		}

		#endregion

		#region Build Delete

		protected virtual void BuildAlterDeleteClause(SqlDeleteStatement deleteStatement)
		{
		}

		protected virtual void BuildDeleteClause(SqlDeleteStatement deleteStatement)
		{
			AppendIndent();
			StringBuilder.Append("DELETE");
			StartStatementQueryExtensions(deleteStatement.SelectQuery);
			BuildSkipFirst(deleteStatement.SelectQuery);
			StringBuilder.Append(' ');
		}

		#endregion

		#region Build Update

		protected virtual void BuildUpdateWhereClause(SelectQuery selectQuery)
		{
			BuildWhereClause(selectQuery);
		}

		protected virtual void BuildUpdateClause(SqlStatement statement, SelectQuery selectQuery, SqlUpdateClause updateClause)
		{
			BuildUpdateTable(selectQuery, updateClause);
			BuildUpdateSet  (selectQuery, updateClause);
		}

		protected virtual void BuildUpdateTable(SelectQuery selectQuery, SqlUpdateClause updateClause)
		{
			AppendIndent().Append(UpdateKeyword);

			StartStatementQueryExtensions(selectQuery);
			BuildSkipFirst(selectQuery);

			StringBuilder.AppendLine().Append('\t');
			BuildUpdateTableName(selectQuery, updateClause);
			StringBuilder.AppendLine();
		}

		protected virtual void BuildUpdateTableName(SelectQuery selectQuery, SqlUpdateClause updateClause)
		{
			if (updateClause.Table != null && (selectQuery.From.Tables.Count == 0 || updateClause.Table != selectQuery.From.Tables[0].Source))
			{
				BuildPhysicalTable(updateClause.Table, null);
			}
			else
			{
				if (selectQuery.From.Tables[0].Source is SelectQuery)
					StringBuilder.Length--;

				BuildTableName(selectQuery.From.Tables[0], true, true);
			}
		}

		protected virtual string UpdateKeyword => "UPDATE";
		protected virtual string UpdateSetKeyword => "SET";

		protected virtual void BuildUpdateSet(SelectQuery? selectQuery, SqlUpdateClause updateClause)
		{
			AppendIndent()
				.AppendLine(UpdateSetKeyword);

			Indent++;

			var first = true;

			foreach (var expr in updateClause.Items)
			{
				if (!first)
					StringBuilder.AppendLine(Comma);

				first = false;

				AppendIndent();

				if (SqlProviderHelper.GetUnsupportedRowSetterError(expr, SqlProviderFlags) is { } rowError)
					throw new LinqToDBException(rowError);

				BuildExpression(expr.Column, updateClause.TableSource != null, true, false);

				var updateSet = expr;

				if (updateSet.Expression != null)
				{
					var updateExpression = updateSet.Expression;

					StringBuilder.Append(" = ");

					var addAlias = false;

					BuildColumnExpression(selectQuery, updateExpression, null, ref addAlias);
				}
			}

			Indent--;

			StringBuilder.AppendLine();
		}

		#endregion

		#region Build Insert
		protected virtual string OutputKeyword       => "RETURNING";
		// don't change case, override in specific db builder, if database needs other case
		protected virtual string DeletedOutputTable  => "OLD";
		protected virtual string InsertedOutputTable => "NEW";

		protected void BuildInsertClause(SqlStatement statement, SqlInsertClause insertClause, bool addAlias)
		{
			BuildInsertClause(statement, insertClause, "INSERT INTO ", true, addAlias);
		}

		protected virtual void BuildEmptyInsert(SqlInsertClause insertClause)
		{
			StringBuilder.AppendLine("DEFAULT VALUES");
		}

		protected virtual void BuildOutputSubclause(SqlStatement statement, SqlInsertClause insertClause)
		{
		}

		protected virtual void BuildInsertValuesOverrideClause(SqlStatement statement, SqlInsertClause insertClause)
		{
		}

		protected virtual void BuildOutputSubclause(SqlOutputClause? output)
		{
			if (output?.HasOutput == true)
			{
				AppendIndent()
					.AppendLine(OutputKeyword);

				++Indent;

				var first = true;

				if (output.HasOutputItems)
				{
					foreach (var oi in output.OutputItems)
					{
						if (!first)
							StringBuilder.AppendLine(Comma);
						first = false;

						AppendIndent();

						BuildExpression(oi.Expression!);
					}

					StringBuilder
						.AppendLine();
				}

				--Indent;

				if (output.OutputColumns != null)
				{
					BuildOutputColumnExpressions(output.OutputColumns);
				}

				if (output.OutputTable != null)
				{
					AppendIndent()
						.Append("INTO ");

					BuildObjectName(StringBuilder, new(output.OutputTable.TableName.Name), ConvertType.NameToQueryTable,
						escape : true,
						tableOptions : output.OutputTable is SqlTable sqlTable ? sqlTable.TableOptions : TableOptions.NotSet);

					StringBuilder
						.AppendLine();

					AppendIndent()
						.AppendLine(OpenParens);

					++Indent;

					var firstColumn = true;
					if (output.HasOutputItems)
					{
						foreach (var oi in output.OutputItems)
						{
							if (!firstColumn)
								StringBuilder.AppendLine(Comma);
							firstColumn = false;

							AppendIndent();

							BuildExpression(oi.Column, false, true);
						}
					}

					StringBuilder
						.AppendLine();

					--Indent;

					AppendIndent()
						.AppendLine(")");
				}
			}
		}

		protected virtual void BuildInsertClause(SqlStatement statement, SqlInsertClause insertClause, string? insertText, bool appendTableName, bool addAlias)
		{
			AppendIndent().Append(insertText);

			StartStatementQueryExtensions(statement.SelectQuery);

			if (appendTableName)
			{
				if (insertClause.Into != null)
				{
					BuildPhysicalTable(insertClause.Into, null);

					if (addAlias)
					{
						var ts    = Statement.SelectQuery!.GetTableSource(insertClause.Into!);
						var alias = GetTableAlias(ts!);

						if (alias != null)
						{
							StringBuilder
								.Append(" AS ");
							Convert(StringBuilder, alias, ConvertType.NameToQueryTableAlias);
						}
					}
				}
			}

			if (insertClause.Items.Count == 0)
			{
				StringBuilder.Append(' ');

				BuildOutputSubclause(statement, insertClause);

				BuildInsertValuesOverrideClause(statement, insertClause);

				BuildEmptyInsert(insertClause);
			}
			else
			{
				StringBuilder.AppendLine();

				AppendIndent().AppendLine(OpenParens);

				Indent++;

				var first = true;

				foreach (var expr in insertClause.Items)
				{
					if (!first)
						StringBuilder.AppendLine(Comma);
					first = false;

					AppendIndent();
					BuildExpression(expr.Column, false, true);
				}

				Indent--;

				StringBuilder.AppendLine();
				AppendIndent().AppendLine(")");

				BuildOutputSubclause(statement, insertClause);

				BuildInsertValuesOverrideClause(statement, insertClause);

				if (statement.QueryType == QueryType.InsertOrUpdate ||
					statement.QueryType == QueryType.MultiInsert ||
					statement.EnsureQuery().From.Tables.Count == 0)
				{
					AppendIndent().AppendLine("VALUES");
					AppendIndent().AppendLine(OpenParens);

					Indent++;

					first = true;

					foreach (var expr in insertClause.Items)
					{
						if (!first)
							StringBuilder.AppendLine(Comma);
						first = false;

						AppendIndent();
						BuildExpression(expr.Expression!);
					}

					Indent--;

					StringBuilder.AppendLine();
					AppendIndent().AppendLine(")");
				}
			}
		}

		protected virtual void BuildGetIdentity(SqlInsertClause insertClause)
		{
			//throw new LinqToDBException($"Insert with identity is not supported by the '{Name}' sql provider.");
		}

		#endregion

		#region Build InsertOrUpdate

		protected virtual void BuildInsertOrUpdateQuery(SqlInsertOrUpdateStatement insertOrUpdate)
		{
			throw new LinqToDBException($"InsertOrUpdate query type is not supported by {Name} provider.");
		}

		protected void BuildInsertOrUpdateQueryAsOnConflictUpdateOrNothing(SqlInsertOrUpdateStatement insertOrUpdate)
		{
			BuildInsertQuery(insertOrUpdate, insertOrUpdate.Insert, true);

			AppendIndent();
			StringBuilder.Append("ON CONFLICT (");

			var firstKey = true;
			foreach (var expr in insertOrUpdate.Update.Keys)
			{
				if (!firstKey)
					StringBuilder.Append(InlineComma);
				firstKey = false;

				BuildExpression(expr.Column, false, true);
			}

			if (insertOrUpdate.Update.Items.Count > 0)
			{
				StringBuilder.AppendLine(") DO UPDATE SET");

				Indent++;

				var first = true;

				foreach (var expr in insertOrUpdate.Update.Items)
				{
					if (!first)
						StringBuilder.AppendLine(Comma);
					first = false;

					var updateItem = expr;

					AppendIndent();
					BuildExpression(updateItem.Column, false, true);
					StringBuilder.Append(" = ");
					BuildExpression(updateItem.Expression!, true, true);
				}

				Indent--;

				StringBuilder.AppendLine();

				if (insertOrUpdate.UpdateWhere is { Predicates.Count: > 0 })
				{
					AppendIndent().AppendLine("WHERE");
					Indent++;
					AppendIndent();
					BuildSearchCondition(Precedence.Unknown, insertOrUpdate.UpdateWhere, wrapCondition: true);
					Indent--;
					StringBuilder.AppendLine();
				}
			}
			else
			{
				StringBuilder.AppendLine(") DO NOTHING");
			}
		}

		protected virtual void BuildInsertOrUpdateQueryAsMerge(SqlInsertOrUpdateStatement insertOrUpdate, string? fromDummyTable)
		{
			AliasMode = ColumnAliasMode.None;

			var table       = insertOrUpdate.Insert.Into;
			var targetAlias = ConvertInline(AliasesContext.GetTableAlias(insertOrUpdate.SelectQuery.From.Tables[0])!, ConvertType.NameToQueryTableAlias);
			var sourceAlias = ConvertInline(GetTempAliases(1, "s")[0],                        ConvertType.NameToQueryTableAlias);
			var keys        = insertOrUpdate.Update.Keys;

			BuildTag(insertOrUpdate);
			AppendIndent().Append("MERGE INTO ");
			BuildPhysicalTable(table!, null);
			StringBuilder.Append(' ').AppendLine(targetAlias);

			AppendIndent().Append("USING (SELECT ");

			for (var i = 0; i < keys.Count; i++)
			{
				BuildExpression(keys[i].Expression!, false, false);
				StringBuilder.Append(" AS ");
				BuildExpression(keys[i].Column, false, false);

				if (i + 1 < keys.Count)
					StringBuilder.Append(InlineComma);
			}

			if (!string.IsNullOrEmpty(fromDummyTable))
				StringBuilder.Append(' ').Append(fromDummyTable);

			StringBuilder.Append(") ").Append(sourceAlias).AppendLine(" ON");

			AppendIndent().AppendLine(OpenParens);

			Indent++;

			for (var i = 0; i < keys.Count; i++)
			{
				var key = keys[i];

				AppendIndent();

				if (key.Column.CanBeNullable(NullabilityContext))
				{
					StringBuilder.Append('(');

					StringBuilder.Append(targetAlias).Append('.');
					BuildExpression(key.Column, false, false);
					StringBuilder.Append(" IS NULL AND ");

					StringBuilder.Append(sourceAlias).Append('.');
					BuildExpression(key.Column, false, false);
					StringBuilder.Append(" IS NULL OR ");
				}

				StringBuilder.Append(targetAlias).Append('.');
				BuildExpression(key.Column, false, false);

				StringBuilder.Append(" = ").Append(sourceAlias).Append('.');
				BuildExpression(key.Column, false, false);

				if (key.Column.CanBeNullable(NullabilityContext))
					StringBuilder.Append(')');

				if (i + 1 < keys.Count)
					StringBuilder.Append(" AND");

				StringBuilder.AppendLine();
			}

			Indent--;

			AppendIndent().AppendLine(")");

			if (insertOrUpdate.Update.Items.Count > 0)
			{
				var hasUpdateWhere = insertOrUpdate.UpdateWhere is { Predicates.Count: > 0 };

				AppendIndent();

				if (hasUpdateWhere && !IsUpsertUpdateWhereAfterSet)
				{
					// SQL Server / PG 15+ style: WHEN MATCHED AND <cond> THEN UPDATE SET ...
					StringBuilder.Append("WHEN MATCHED AND ");
					BuildSearchCondition(Precedence.Unknown, insertOrUpdate.UpdateWhere!, wrapCondition: false);
					StringBuilder.AppendLine(" THEN");
				}
				else
				{
					StringBuilder.AppendLine("WHEN MATCHED THEN");
				}

				Indent++;
				AppendIndent().AppendLine("UPDATE ");
				BuildUpdateSet(insertOrUpdate.SelectQuery, insertOrUpdate.Update);

				if (hasUpdateWhere && IsUpsertUpdateWhereAfterSet)
				{
					// Oracle / DB2 / Firebird style: WHEN MATCHED THEN UPDATE SET ... WHERE <cond>
					AppendIndent().Append("WHERE ");
					BuildSearchCondition(Precedence.Unknown, insertOrUpdate.UpdateWhere!, wrapCondition: false);
					StringBuilder.AppendLine();
				}

				Indent--;
			}

			AppendIndent().AppendLine("WHEN NOT MATCHED THEN");

			Indent++;
			BuildInsertClause(insertOrUpdate, insertOrUpdate.Insert, "INSERT", false, false);
			Indent--;

			while (EndLine.Contains(StringBuilder[StringBuilder.Length - 1]))
				StringBuilder.Length--;
		}

		protected static readonly char[] EndLine = { ' ', '\r', '\n' };

		protected void BuildInsertOrUpdateQueryAsUpdateInsert(SqlInsertOrUpdateStatement insertOrUpdate)
		{
			// This emitter's UPDATE-then-IF-ROWCOUNT=0-INSERT shape cannot honor an UPDATE predicate:
			// AND-ing the predicate into the UPDATE's WHERE would conflate "predicate rejected the match"
			// with "row missing" and incorrectly trigger the INSERT branch (duplicate-key violation).
			// Callers routing through Upsert.Update.When on such providers must use the 3-query
			// SetIfExistsUpdateElseInsert orchestration instead. If this invariant is ever broken,
			// fail loudly rather than silently drop the user's predicate.
			if (insertOrUpdate.UpdateWhere is { Predicates.Count: > 0 })
				throw new LinqToDBException(ErrorHelper.Error_Internal_UpdateInsertEmitter_CannotEmitUpdatePredicate);

			BuildTag(insertOrUpdate);

			var buildUpdate = insertOrUpdate.Update.Items.Count > 0;
			if (buildUpdate)
			{
				BuildUpdateQuery(insertOrUpdate, insertOrUpdate.SelectQuery, insertOrUpdate.Update);
			}
			else
			{
				AppendIndent().Append("IF NOT EXISTS").AppendLine(OpenParens);
				Indent++;
				AppendIndent().AppendLine("SELECT 1 ");
				BuildFromClause(insertOrUpdate, insertOrUpdate.SelectQuery);
			}

			AppendIndent().AppendLine("WHERE");

			var alias = ConvertInline(AliasesContext.GetTableAlias(insertOrUpdate.SelectQuery.From.Tables[0])!, ConvertType.NameToQueryTableAlias);
			var exprs = insertOrUpdate.Update.Keys;

			Indent++;

			for (var i = 0; i < exprs.Count; i++)
			{
				var expr = exprs[i];

				AppendIndent();

				if (expr.Column.CanBeNullable(NullabilityContext))
				{
					StringBuilder.Append('(');

					StringBuilder.Append(alias).Append('.');
					BuildExpression(expr.Column, false, false);
					StringBuilder.Append(" IS NULL OR ");
				}

				StringBuilder.Append(alias).Append('.');
				BuildExpression(expr.Column, false, false);

				StringBuilder.Append(" = ");
				BuildExpression(Precedence.Comparison, expr.Expression!);

				if (expr.Column.CanBeNullable(NullabilityContext))
					StringBuilder.Append(')');

				if (i + 1 < exprs.Count)
					StringBuilder.Append(" AND");

				StringBuilder.AppendLine();
			}

			Indent--;

			if (buildUpdate)
			{
				StringBuilder.AppendLine();
				AppendIndent().AppendLine("IF @@ROWCOUNT = 0");
			}
			else
			{
				Indent--;
				AppendIndent().AppendLine(")");
			}

			AppendIndent().AppendLine("BEGIN");

			Indent++;

			BuildInsertQuery(insertOrUpdate, insertOrUpdate.Insert, false);

			Indent--;

			AppendIndent().AppendLine("END");

			StringBuilder.AppendLine();
		}

		#endregion

		#region Build DDL

		protected virtual void BuildTruncateTableStatement(SqlTruncateTableStatement truncateTable)
		{
			BuildTag(truncateTable);

			var table = truncateTable.Table;

			AppendIndent();

			BuildTruncateTable(truncateTable);

			BuildPhysicalTable(table!, null);
			StringBuilder.AppendLine();
		}

		protected virtual void BuildTruncateTable(SqlTruncateTableStatement truncateTable)
		{
			//StringBuilder.Append("TRUNCATE TABLE ");
			StringBuilder.Append("DELETE FROM ");
		}

		protected virtual void BuildDropTableStatement(SqlDropTableStatement dropTable)
		{
			BuildTag(dropTable);
			AppendIndent().Append("DROP TABLE ");
			BuildPhysicalTable(dropTable.Table!, null);
			StringBuilder.AppendLine();
		}

		protected void BuildDropTableStatementIfExists(SqlDropTableStatement dropTable)
		{
			BuildTag(dropTable);
			AppendIndent().Append("DROP TABLE ");

			if (dropTable.Table.TableOptions.HasDropIfExists())
				StringBuilder.Append("IF EXISTS ");

			BuildPhysicalTable(dropTable.Table!, null);
			StringBuilder.AppendLine();
		}

		protected virtual void BuildCreateTableCommand(SqlTable table)
		{
			StringBuilder
				.Append("CREATE TABLE ");
		}

		protected virtual void BuildStartCreateTableStatement(SqlCreateTableStatement createTable)
		{
			if (createTable.StatementHeader == null)
			{
				AppendIndent();
				BuildCreateTableCommand(createTable.Table!);
				BuildPhysicalTable(createTable.Table!, null);
			}
			else
			{
				var name = WithStringBuilder(
					static ctx =>
					{
						ctx.this_.BuildPhysicalTable(ctx.createTable.Table!, null);
					}, (this_: this, createTable));

				AppendIndent().AppendFormat(CultureInfo.InvariantCulture, createTable.StatementHeader, name);
			}
		}

		protected virtual void BuildEndCreateTableStatement(SqlCreateTableStatement createTable)
		{
			if (createTable.StatementFooter != null)
				AppendIndent().Append(createTable.StatementFooter);
		}

		sealed class CreateFieldInfo
		{
			public SqlField      Field = null!;
			public StringBuilder StringBuilder = null!;
			public string        Name = null!;
			public string?       Type;
			public string        Identity = null!;
			public string?       Null;
		}

		protected virtual void BuildCreateTableStatement(SqlCreateTableStatement createTable)
		{
			var table = createTable.Table;

			BuildStartCreateTableStatement(createTable);

			StringBuilder.AppendLine();
			AppendIndent().Append(OpenParens);
			Indent++;

			// Order columns by the Order field. Positive first then negative.
			var orderedFields = table.Fields.OrderBy(_ => _.CreateOrder >= 0 ? 0 : (_.CreateOrder == null ? 1 : 2)).ThenBy(_ => _.CreateOrder);
			var fields = orderedFields.Select(f => new CreateFieldInfo { Field = f, StringBuilder = new StringBuilder() }).ToList();
			var maxlen = 0;

			var isAnyCreateFormat = false;

			// Build field name.
			//
			foreach (var field in fields)
			{
				Convert(field.StringBuilder, field.Field.PhysicalName, ConvertType.NameToQueryField);

				if (maxlen < field.StringBuilder.Length)
					maxlen = field.StringBuilder.Length;

				if (field.Field.CreateFormat != null)
					isAnyCreateFormat = true;
			}

			AppendToMax(fields, maxlen, true);

			if (isAnyCreateFormat)
				foreach (var field in fields)
					if (field.Field.CreateFormat != null)
						field.Name = field.StringBuilder.ToString() + ' ';

			// Build field type.
			//
			foreach (var field in fields)
			{
				field.StringBuilder.Append(' ');

				if (!string.IsNullOrEmpty(field.Field.Type.DbType))
					field.StringBuilder.Append(field.Field.Type.DbType);
				else
				{
					var sb = StringBuilder;
					StringBuilder = field.StringBuilder;

					BuildCreateTableFieldType(field.Field);

					StringBuilder = sb;
				}

				if (maxlen < field.StringBuilder.Length)
					maxlen = field.StringBuilder.Length;
			}

			AppendToMax(fields, maxlen, true);

			if (isAnyCreateFormat)
			{
				foreach (var field in fields)
				{
					if (field.Field.CreateFormat != null)
					{
						var sb = field.StringBuilder;
						sb.Remove(0, field.Name.Length);
						sb.Append(' ');

						field.Type = sb.ToString();
						sb.Length = 0;
					}
				}
			}

			var hasIdentity = fields.Exists(f => f.Field.IsIdentity);

			// Build identity attribute.
			//
			if (hasIdentity)
			{
				foreach (var field in fields)
				{
					if (field.Field.CreateFormat == null)
						field.StringBuilder.Append(' ');

					if (field.Field.IsIdentity)
						WithStringBuilder(field.StringBuilder, static ctx => ctx.this_.BuildCreateTableIdentityAttribute1(ctx.field.Field), (this_: this, field));

					if (field.Field.CreateFormat != null)
					{
						field.Identity = field.StringBuilder.ToString();

						if (field.Identity.Length != 0)
							field.Identity += ' ';

						field.StringBuilder.Length = 0;
					}
					else if (maxlen < field.StringBuilder.Length)
					{
						maxlen = field.StringBuilder.Length;
					}
				}

				AppendToMax(fields, maxlen, false);
			}

			// Build nullable attribute.
			//
			foreach (var field in fields)
			{
				if (field.Field.CreateFormat == null)
					field.StringBuilder.Append(' ');

				WithStringBuilder(
					field.StringBuilder,
					static ctx => ctx.this_.BuildCreateTableNullAttribute(ctx.field.Field, ctx.createTable.DefaultNullable),
					(this_: this, field, createTable));

				if (field.Field.CreateFormat != null)
				{
					field.Null = field.StringBuilder.ToString() + ' ';
					field.StringBuilder.Length = 0;
				}
				else if (maxlen < field.StringBuilder.Length)
				{
					maxlen = field.StringBuilder.Length;
				}
			}

			AppendToMax(fields, maxlen, false);

			// Build identity attribute.
			//
			if (hasIdentity)
			{
				foreach (var field in fields)
				{
					if (field.Field.CreateFormat == null)
						field.StringBuilder.Append(' ');

					if (field.Field.IsIdentity)
						WithStringBuilder(field.StringBuilder, static ctx => ctx.this_.BuildCreateTableIdentityAttribute2(ctx.field.Field), (this_: this, field));

					if (field.Field.CreateFormat != null)
					{
						if (field.Identity.Length == 0)
						{
							field.Identity = field.StringBuilder.ToString() + ' ';
							field.StringBuilder.Length = 0;
						}
					}
					else if (maxlen < field.StringBuilder.Length)
					{
						maxlen = field.StringBuilder.Length;
					}
				}

				AppendToMax(fields, maxlen, false);
			}

			// Build fields.
			//
			for (var i = 0; i < fields.Count; i++)
			{
				while (fields[i].StringBuilder.Length > 0 && fields[i].StringBuilder[fields[i].StringBuilder.Length - 1] == ' ')
					fields[i].StringBuilder.Length--;

				StringBuilder.AppendLine(i == 0 ? "" : Comma);
				AppendIndent();

				var field = fields[i];

				if (field.Field.CreateFormat != null)
				{
					StringBuilder.AppendFormat(CultureInfo.InvariantCulture, field.Field.CreateFormat, field.Name, field.Type, field.Null, field.Identity);

					while (StringBuilder.Length > 0 && StringBuilder[StringBuilder.Length - 1] == ' ')
						StringBuilder.Length--;
				}
				else
				{
					StringBuilder.AppendBuilder(field.StringBuilder);
				}
			}

			var pk =
			(
				from f in fields
				where f.Field.IsPrimaryKey
				orderby f.Field.PrimaryKeyOrder
				select f
			).ToList();

			if (pk.Count > 0)
			{
				StringBuilder.AppendLine(Comma).AppendLine();

				var pkName = "PK_" + createTable.Table.TableName.Name;

				if (DataProvider != null)
				{
					var iIdentifierService = ((IInfrastructure<IServiceProvider>)DataProvider).Instance.GetRequiredService<IIdentifierService>();

					pkName = IdentifiersHelper.TruncateIdentifier(iIdentifierService, IdentifierKind.PrimaryKey, pkName);
				}

				BuildCreateTablePrimaryKey(createTable, ConvertInline(pkName, ConvertType.NameToQueryTable),
					pk.Select(f => ConvertInline(f.Field.PhysicalName, ConvertType.NameToQueryField)));
			}

			Indent--;
			StringBuilder.AppendLine();
			AppendIndent().AppendLine(")");

			BuildEndCreateTableStatement(createTable);

			static void AppendToMax(IEnumerable<CreateFieldInfo> fields, int maxlen, bool addCreateFormat)
			{
				foreach (var field in fields)
					if (addCreateFormat || field.Field.CreateFormat == null)
						while (maxlen > field.StringBuilder.Length)
							field.StringBuilder.Append(' ');
			}
		}

		internal void BuildTypeName(StringBuilder sb, DbDataType type)
		{
			StringBuilder = sb;
			BuildDataType(type, forCreateTable: true, canBeNull: true);
		}

		protected virtual void BuildCreateTableFieldType(SqlField field)
		{
			BuildDataType(QueryHelper.GetDbDataType(field, MappingSchema), forCreateTable: true, field.CanBeNull);
		}

		protected virtual void BuildCreateTableNullAttribute(SqlField field, DefaultNullable defaultNullable)
		{
			if (defaultNullable == DefaultNullable.Null && field.CanBeNull)
				return;

			if (defaultNullable == DefaultNullable.NotNull && !field.CanBeNull)
				return;

			StringBuilder.Append(field.CanBeNull ? "    NULL" : "NOT NULL");
		}

		protected virtual void BuildCreateTableIdentityAttribute1(SqlField field)
		{
		}

		protected virtual void BuildCreateTableIdentityAttribute2(SqlField field)
		{
		}

		protected virtual void BuildCreateTablePrimaryKey(SqlCreateTableStatement createTable, string pkName, IEnumerable<string> fieldNames)
		{
			AppendIndent();
			StringBuilder.Append("CONSTRAINT ").Append(pkName).Append(" PRIMARY KEY (");
			StringBuilder.AppendJoinStrings(InlineComma, fieldNames);
			StringBuilder.Append(')');
		}

		#endregion

		#region Build From

		protected virtual void BuildDeleteFromClause(SqlDeleteStatement deleteStatement)
		{
			BuildFromClause(Statement, deleteStatement.SelectQuery);
		}

		protected virtual void BuildFromClause(SqlStatement statement, SelectQuery selectQuery)
		{
			if (selectQuery.From.Tables.Count == 0 || string.Equals(AliasesContext.GetTableAlias(selectQuery.From.Tables[0]), "$F", StringComparison.Ordinal))
				return;

			AppendIndent();

			StringBuilder.Append("FROM").AppendLine();

			Indent++;
			AppendIndent();

			var first = true;

			foreach (var ts in selectQuery.From.Tables)
			{
				if (!first)
				{
					StringBuilder.AppendLine(Comma);
					AppendIndent();
				}

				first = false;

				var jn = ParenthesizeJoin(ts.Joins) ? ts.GetJoinNumber() : 0;

				if (jn > 0)
				{
					jn--;
					for (var i = 0; i < jn; i++)
						StringBuilder.Append('(');
				}

				BuildTableName(ts, true, true);

				foreach (var jt in ts.Joins)
					BuildJoinTable(selectQuery, ts, jt, ref jn);
			}

			BuildFromExtensions(selectQuery);

			Indent--;

			StringBuilder.AppendLine();
		}

		protected virtual void BuildFromExtensions(SelectQuery selectQuery)
		{
		}

		private const string SelectPattern = /* lang=regex */ @"^[\W\r\n]*select\b";
#if SUPPORTS_REGEX_GENERATORS
		[GeneratedRegex(SelectPattern, RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase)]
		private static partial Regex SelectRegex();
#else
		private static readonly Regex _selectDetector = new (SelectPattern, RegexOptions.Compiled | RegexOptions.IgnoreCase);
		private static Regex SelectRegex() => _selectDetector;
#endif

		protected virtual bool? BuildPhysicalTable(ISqlTableSource table, string? alias, string? defaultDatabaseName = null)
		{
			var tablePath = TablePath;

			if (alias != null)
			{
				if (TablePath is { Length: > 0 })
					TablePath += '.';
				TablePath += alias;
			}

			bool? buildAlias = null;

			switch (table.ElementType)
			{
				case QueryElementType.SqlTable:
				case QueryElementType.TableSource:
				{
					var name = GetPhysicalTableName(table, alias, defaultDatabaseName : defaultDatabaseName);

					StringBuilder.Append(name);

					if (alias != null && table is SqlTable { ID: { } id })
					{
						var path = TablePath;

						if (QueryName is not null)
							path += $"@{QueryName}";

						(TableIDs ??= new(StringComparer.Ordinal))[id] = new(alias, name, path!);
					}

					break;
				}

				case QueryElementType.SqlQuery:
				{
					StringBuilder.AppendLine(OpenParens);
					BuildSqlBuilder((SelectQuery)table, Indent + 1, ColumnAliasMode.CompareFieldNames);
					AppendIndent().Append(')');
					break;
				}

				case QueryElementType.SqlCteTable:
				case QueryElementType.SqlTableLikeSource:
				{
					StringBuilder.Append(GetPhysicalTableName(table, alias));
					break;
				}

				case QueryElementType.SqlDataModificationTable:
					throw new LinqToDBException(ErrorHelper.Error_OutputQuery_NotSupported);

				case QueryElementType.SqlRawSqlTable:
				{
					var rawSqlTable = (SqlRawSqlTable)table;

					var appendParentheses = SelectRegex().IsMatch(rawSqlTable.SQL);
					var multiLine         = appendParentheses || rawSqlTable.SQL.Contains('\n', StringComparison.Ordinal);

					if (appendParentheses)
						StringBuilder.AppendLine(OpenParens);
					else if (multiLine)
						StringBuilder.AppendLine();

					var parameters = rawSqlTable.Parameters;
					if (rawSqlTable.Parameters.Any(e => e.ElementType == QueryElementType.SqlAliasPlaceholder))
					{
						buildAlias = false;
						var aliasExpr = new SqlFragment(ConvertInline(alias!, ConvertType.NameToQueryTableAlias));
						parameters = rawSqlTable.Parameters.Select(e =>
								e.ElementType == QueryElementType.SqlAliasPlaceholder ? aliasExpr : e)
							.ToArray();
					}

					var format = IdentText(rawSqlTable.SQL, multiLine ? Indent + 1 : 0);

					// positional parameters bind in the order they appear in the text, not in argument order
					if (SqlProviderFlags.IsParameterOrderDependent)
						(format, parameters) = OrderFormatValues(format, parameters);

					BuildFormatValues(format, parameters, Precedence.Primary);

					if (multiLine)
						StringBuilder.AppendLine();
					if (appendParentheses)
						AppendIndent().Append(')');

					if (rawSqlTable.IsScalar && alias != null && SupportsColumnAliasesInScalarSource && buildAlias != false)
					{
						StringBuilder.Append(' ');
						BuildObjectName(StringBuilder, new(alias), ConvertType.NameToQueryFieldAlias, true, TableOptions.NotSet);
						StringBuilder.Append('(');
						BuildExpression(rawSqlTable.Fields[0], buildTableName: false, checkParentheses: false);
						StringBuilder.Append(')');
						buildAlias = false;
					}

					break;
				}

				case QueryElementType.SqlValuesTable:
				{
					if (alias == null)
						throw new LinqToDBException("Alias required for SqlValuesTable.");
					BuildSqlValuesTable((SqlValuesTable)table, alias, out var aliasBuilt);
					buildAlias = !aliasBuilt;
					break;
				}

				default:
					throw new InvalidOperationException($"Unexpected table type {table.ElementType}");
			}

			TablePath = tablePath;

			return buildAlias;
		}

		protected virtual void BuildSqlValuesTable(SqlValuesTable valuesTable, string alias, out bool aliasBuilt)
		{
			var rows    = valuesTable.BuildRows(RenderContext.EvaluationContext);
			var isEmpty = !(rows?.Count > 0);
			if (!isEmpty)
			{
				StringBuilder.Append(OpenParens);

				if (IsValuesSyntaxSupported)
					BuildValues(valuesTable, rows!);
				else
					BuildValuesAsSelectsUnion(valuesTable.Fields, valuesTable, rows!);

				StringBuilder.Append(')');
			}
			else if (IsEmptyValuesSourceSupported)
			{
				StringBuilder.Append(OpenParens);
				BuildEmptyValues(valuesTable);
				StringBuilder.Append(')');
			}
			else
				throw new LinqToDBException($"{Name} doesn't support values with empty source");

			aliasBuilt = IsValuesSyntaxSupported;
			if (aliasBuilt)
			{
				// The empty source renders as a scalar SELECT (... WHERE 1 = 0) whose columns are already
				// named, so its derived column list follows the scalar-source rule, not the VALUES rule.
				BuildSqlValuesAlias(valuesTable, alias, isEmpty ? SupportsColumnAliasesInScalarSource : SupportsColumnAliasesInSource);
			}
		}

		// name of the placeholder column rendered for a source without columns
		private const string PlaceholderColumnName = "Unused";

		private void BuildSqlValuesAlias(SqlValuesTable valuesTable, string alias, bool supportsColumnAliases)
		{
			StringBuilder.Append(' ');

			BuildObjectName(StringBuilder, new(alias), ConvertType.NameToQueryFieldAlias, true, TableOptions.NotSet);

			if (supportsColumnAliases)
			{
				StringBuilder.Append(OpenParens);

				// a source without columns renders a placeholder column, which needs a name too
				if (valuesTable.Fields.Count == 0)
					Convert(StringBuilder, PlaceholderColumnName, ConvertType.NameToQueryField);

				var first = true;
				foreach (var field in valuesTable.Fields)
				{
					if (!first)
						StringBuilder.Append(Comma).Append(' ');

					first = false;
					Convert(StringBuilder, AliasesContext.GetFieldName(field), ConvertType.NameToQueryField);
				}

				StringBuilder.Append(')');
			}
		}

		protected void BuildEmptyValues(SqlValuesTable valuesTable, bool useTypedExpression = true)
		{
			StringBuilder.Append("SELECT ");

			// a source without columns still needs a select list, as in BuildValues, and a name for it
			// for providers that don't name the source's columns in a derived column list
			if (valuesTable.Fields.Count == 0)
			{
				StringBuilder.Append("1 ");
				Convert(StringBuilder, PlaceholderColumnName, ConvertType.NameToQueryField);
			}

			for (var i = 0; i < valuesTable.Fields.Count; i++)
			{
				if (i > 0)
					StringBuilder.Append(InlineComma);
				var field = valuesTable.Fields[i];
				if (useTypedExpression)
					BuildTypedExpression(QueryHelper.GetDbDataType(field, MappingSchema), new SqlValue(field.Type, null));
				else
					BuildExpression(new SqlValue(field.Type, null));
				StringBuilder.Append(' ');
				Convert(StringBuilder, AliasesContext.GetFieldName(field), ConvertType.NameToQueryField);
			}

			BuildEmptyValuesFrom();

			StringBuilder
				.Append(" WHERE 1 = 0");
		}

		/// <summary>
		/// Appends the optional FROM clause for an empty-values source (a <c>SELECT ... WHERE 1 = 0</c>).
		/// Defaults to the provider's <see cref="FakeTable"/>; providers that reject a WHERE without a FROM
		/// and have no DUAL-like table override this to supply a one-row dummy source.
		/// </summary>
		protected virtual void BuildEmptyValuesFrom()
		{
			if (FakeTable != null)
			{
				StringBuilder.Append(" FROM ");
				BuildFakeTableName();
			}
		}

		protected void BuildTableName(SqlTableSource ts, bool buildName, bool buildAlias)
		{
			string? alias = null;

			if (buildName)
			{
				alias = GetTableAlias(ts);
				var isBuildAlias = BuildPhysicalTable(ts.Source, alias);
				if (isBuildAlias is false)
					buildAlias = false;
			}

			if (buildAlias)
			{
				if (ts.SqlTableType != SqlTableType.Expression)
				{

					if (buildName)
					{
						if (ts.Source is SqlTable { SqlQueryExtensions: not null } t)
						{
							BuildTableNameExtensions(t);
						}

					}
					else
					{
						alias = GetTableAlias(ts);
					}

					if (!string.IsNullOrEmpty(alias))
					{
						if (buildName)
							StringBuilder.Append(' ');
						Convert(StringBuilder, alias!, ConvertType.NameToQueryTableAlias);
					}
				}
			}

			if (buildName && buildAlias && ts.Source is SqlTable { SqlQueryExtensions: not null } table)
			{
				BuildTableExtensions(table, alias!);
			}
		}

		protected virtual void BuildTableExtensions(SqlTable table, string alias)
		{
		}

		protected virtual void BuildTableNameExtensions(SqlTable table)
		{
		}

		static readonly ConcurrentDictionary<Type,ISqlExtensionBuilder> _extensionBuilders = new()
		{
			[typeof(NoneExtensionBuilder)]               = new NoneExtensionBuilder(),
			[typeof(HintExtensionBuilder)]               = new HintExtensionBuilder(),
			[typeof(HintWithParameterExtensionBuilder)]  = new HintWithParameterExtensionBuilder(),
			[typeof(HintWithParametersExtensionBuilder)] = new HintWithParametersExtensionBuilder(),
		};

		protected static ISqlExtensionBuilder GetExtensionBuilder(Type builderType)
		{
			return _extensionBuilders.GetOrAdd(builderType, ActivatorExt.CreateInstance<ISqlExtensionBuilder>);
		}

		protected void BuildTableExtensions(
			StringBuilder sb,
			SqlTable table, string alias,
			string? prefix, string delimiter, string? suffix)
		{
			BuildTableExtensions(sb,
				table, alias,
				prefix, delimiter, suffix,
				ext =>
					ext.Scope is
						Sql.QueryExtensionScope.TableHint or
						Sql.QueryExtensionScope.IndexHint or
						Sql.QueryExtensionScope.TablesInScopeHint);
		}

		protected void BuildTableExtensions(
			StringBuilder sb,
			SqlTable table, string alias,
			string? prefix, string delimiter, string? suffix,
			Func<SqlQueryExtension, bool> tableExtensionFilter)
		{
			if (table.SqlQueryExtensions?.Any(tableExtensionFilter) == true)
			{
				if (prefix != null)
					sb.Append(prefix);

				foreach (var ext in table.SqlQueryExtensions.Where(tableExtensionFilter))
				{
					if (ext.BuilderType != null)
					{
						var extensionBuilder = GetExtensionBuilder(ext.BuilderType);

						switch (extensionBuilder)
						{
							case ISqlQueryExtensionBuilder queryExtensionBuilder:
								queryExtensionBuilder.Build(NullabilityContext, this, sb, ext);
								break;
							case ISqlTableExtensionBuilder tableExtensionBuilder:
								tableExtensionBuilder.Build(NullabilityContext, this, sb, ext, table, alias);
								break;
							default:
								throw new LinqToDBException($"Type '{ext.BuilderType.FullName}' must implement either '{typeof(ISqlQueryExtensionBuilder).FullName}' or '{typeof(ISqlTableExtensionBuilder).FullName}' interface.");
						}
					}

					sb.Append(delimiter);
				}

				sb.Length -= delimiter.Length;

				if (suffix != null)
					sb.Append(suffix);
			}
		}

		protected void BuildQueryExtensions(
			StringBuilder           sb,
			List<SqlQueryExtension> sqlQueryExtensions,
			string?                 prefix,
			string                  delimiter,
			string?                 suffix,
			Sql.QueryExtensionScope scope)
		{
			if (sqlQueryExtensions.Exists(ext => ext.Scope == scope))
			{
				if (prefix != null)
					sb.Append(prefix);

				foreach (var ext in sqlQueryExtensions!)
				{
					var convertedExt = ext;
					if (convertedExt.BuilderType != null)
					{
						var extensionBuilder = GetExtensionBuilder(convertedExt.BuilderType!);

						switch (extensionBuilder)
						{
							case ISqlQueryExtensionBuilder queryExtensionBuilder:
								queryExtensionBuilder.Build(NullabilityContext, this, sb, convertedExt);
								break;
							default:
								throw new LinqToDBException($"Type '{convertedExt.BuilderType.FullName}' must implement either '{typeof(ISqlQueryExtensionBuilder).FullName}' or '{typeof(ISqlTableExtensionBuilder).FullName}' interface.");
						}
					}

					sb.Append(delimiter);
				}

				sb.Length -= delimiter.Length;

				if (suffix != null)
					sb.Append(suffix);
			}
		}

		protected void BuildJoinTable(SelectQuery selectQuery, SqlTableSource tableSource, SqlJoinedTable join, ref int joinCounter)
		{
			StringBuilder.AppendLine();
			Indent++;
			AppendIndent();

			var condition = join.Condition;
			var buildOn   = BuildJoinType (join, condition);

			if (IsNestedJoinParenthesisRequired && join.Table.Joins.Count != 0)
				StringBuilder.Append('(');

			BuildTableName(join.Table, true, true);

			if (IsNestedJoinSupported && join.Table.Joins.Count != 0)
			{
				foreach (var jt in join.Table.Joins)
					BuildJoinTable(selectQuery, tableSource, jt, ref joinCounter);

				if (IsNestedJoinParenthesisRequired && join.Table.Joins.Count != 0)
					StringBuilder.Append(')');

				if (buildOn)
				{
					StringBuilder.AppendLine();
					AppendIndent();
					StringBuilder.Append("ON ");
				}
			}
			else if (buildOn)
				StringBuilder.Append(" ON ");

			if (WrapJoinCondition && condition.Predicates.Count > 0)
				StringBuilder.Append('(');

			if (buildOn)
			{
				if (!condition.IsTrue)
				{
					var saveNullability = NullabilityContext;
					NullabilityContext = NullabilityContext.WithJoinSource(join.Table.Source).WithQuery(selectQuery);

					BuildSearchCondition(Precedence.Unknown, condition, wrapCondition: false);

					NullabilityContext = saveNullability;
				}
				else
					StringBuilder.Append("1=1");
			}

			if (WrapJoinCondition && condition.Predicates.Count > 0)
				StringBuilder.Append(')');

			if (joinCounter > 0)
			{
				joinCounter--;
				StringBuilder.Append(')');
			}

			if (!IsNestedJoinSupported)
				foreach (var jt in join.Table.Joins)
					BuildJoinTable(selectQuery, tableSource, jt, ref joinCounter);

			Indent--;
		}

		protected virtual bool BuildJoinType(SqlJoinedTable join, SqlSearchCondition condition)
		{
			switch (join.JoinType)
			{
				case JoinType.Cross     : StringBuilder.Append("CROSS JOIN ");  return false;
				case JoinType.Inner     : StringBuilder.Append("INNER JOIN ");  return true;
				case JoinType.Left      : StringBuilder.Append("LEFT JOIN ");   return true;
				case JoinType.CrossApply: StringBuilder.Append("CROSS APPLY "); return false;
				case JoinType.OuterApply: StringBuilder.Append("OUTER APPLY "); return false;
				case JoinType.Right     : StringBuilder.Append("RIGHT JOIN ");  return true;
				case JoinType.Full      : StringBuilder.Append("FULL JOIN ");   return true;
				default: throw new InvalidOperationException();
			}
		}

		#endregion

		#region Where Clause

		protected virtual bool ShouldBuildWhere(SelectQuery selectQuery, out SqlSearchCondition condition)
		{
			condition = selectQuery.Where.SearchCondition;

			return !condition.IsTrue;
		}

		protected virtual void BuildWhereClause(SelectQuery selectQuery)
		{
			if (!ShouldBuildWhere(selectQuery, out var searchCondition))
				return;

			AppendIndent();

			StringBuilder.Append("WHERE").AppendLine();

			Indent++;
			AppendIndent();
			BuildWhereSearchCondition(selectQuery, searchCondition);
			Indent--;

			StringBuilder.AppendLine();
		}

		#endregion

		#region GroupBy Clause

		protected virtual void BuildGroupByClause(SelectQuery selectQuery)
		{
			if (selectQuery.GroupBy.Items.Count == 0)
				return;

			BuildGroupByBody(selectQuery.GroupBy.GroupingType, selectQuery.GroupBy.Items);
		}

		protected virtual void BuildGroupByBody(GroupingType groupingType, List<ISqlExpression> items)
		{
			AppendIndent();

			StringBuilder.Append("GROUP BY");

			switch (groupingType)
			{
				case GroupingType.Default:
					break;
				case GroupingType.GroupBySets:
					StringBuilder.Append(" GROUPING SETS");
					break;
				case GroupingType.Rollup:
					StringBuilder.Append(" ROLLUP");
					break;
				case GroupingType.Cube:
					StringBuilder.Append(" CUBE");
					break;
				default:
					throw new InvalidOperationException($"Unexpected grouping type: {groupingType}");
			}

			if (groupingType != GroupingType.Default)
				StringBuilder.Append(' ').AppendLine(OpenParens);
			else
				StringBuilder.AppendLine();

			Indent++;

			for (var i = 0; i < items.Count; i++)
			{
				AppendIndent();

				var expr = items[i];
				BuildExpression(expr);

				if (i + 1 < items.Count)
					StringBuilder.AppendLine(Comma);
				else
					StringBuilder.AppendLine();
			}

			Indent--;

			if (groupingType != GroupingType.Default)
			{
				AppendIndent();
				StringBuilder.Append(')').AppendLine();
			}
		}

		#endregion

		#region Having Clause

		protected virtual void BuildHavingClause(SelectQuery selectQuery)
		{
			var condition = selectQuery.Having.SearchCondition;
			if (condition.IsTrue)
				return;

			AppendIndent();

			StringBuilder.Append("HAVING").AppendLine();

			Indent++;
			AppendIndent();
			BuildWhereSearchCondition(selectQuery, condition);
			Indent--;

			StringBuilder.AppendLine();
		}

		#endregion

		#region OrderBy Clause

		protected virtual void BuildOrderByClause(SelectQuery selectQuery)
		{
			if (selectQuery.OrderBy.Items.Count == 0)
				return;

			var orderBy = selectQuery.OrderBy;

			IReadOnlyList<SqlOrderByItem> nonConstant = orderBy.Items.TrueForAll(i => !QueryHelper.IsConstantFast(i.Expression))
				? orderBy.Items
				: orderBy.Items.Where(i => !QueryHelper.IsConstantFast(i.Expression))
					.ToList();

			if (nonConstant.Count == 0)
				return;

			AppendIndent();

			StringBuilder.Append("ORDER BY").AppendLine();

			Indent++;

			for (var i = 0; i < nonConstant.Count; i++)
			{
				AppendIndent();

				var item            = nonConstant[i];
				var orderExpression = item.Expression;

				if (item.IsPositioned)
				{
					var idx = selectQuery.Select.Columns.FindIndex(c => c.Expression.Equals(item.Expression));
					if (idx >= 0)
					{
						orderExpression = new SqlFragment((idx + 1).ToString(CultureInfo.InvariantCulture));
					}
				}

				BuildExpressionForOrderBy(orderExpression);

				if (item.IsDescending)
					StringBuilder.Append(" DESC");

				// For providers without native NULLS ordering the position is lowered to a CASE sort key in the
				// AST (see SqlNullsOrderingLoweringVisitor), so any position left here is provider-supported.
				// Skip the token when it already matches the provider's natural null ordering for this direction.
				if (item.NullsPosition != Sql.NullsPosition.None
					&& !QueryHelper.MatchesNaturalNullsPosition(SqlProviderFlags.DefaultNullsOrdering, item.NullsPosition, item.IsDescending))
				{
					StringBuilder.Append(" NULLS ");
					StringBuilder.Append(item.NullsPosition == Sql.NullsPosition.First ? "FIRST" : "LAST");
				}

				if (i + 1 < nonConstant.Count)
					StringBuilder.AppendLine(Comma);
				else
					StringBuilder.AppendLine();
			}

			Indent--;
		}

		protected virtual void BuildExpressionForOrderBy(ISqlExpression expr)
		{
			BuildExpression(expr);
		}

		#endregion

		#region Skip/Take

		protected virtual bool   SkipFirst    => true;
		protected virtual string? SkipFormat  => null;
		protected virtual string? FirstFormat (SelectQuery selectQuery) => null;
		protected virtual string? LimitFormat (SelectQuery selectQuery) => null;
		protected virtual string? OffsetFormat(SelectQuery selectQuery) => null;
		protected virtual bool   OffsetFirst  => false;
		protected virtual string TakePercent  => "PERCENT";
		protected virtual string TakeTies     => "WITH TIES";

		protected bool NeedSkip(ISqlExpression? takeExpression, ISqlExpression? skipExpression)
			=> skipExpression != null && SqlProviderFlags.GetIsSkipSupportedFlag(takeExpression);

		protected bool NeedTake(ISqlExpression? takeExpression)
			=> takeExpression != null;

		protected virtual void BuildSkipFirst(SelectQuery selectQuery)
		{
			// TAKE/SKIP were resolved into Select.TakeValue/SkipValue during render-prep (SqlExpressionConvertVisitor.ResolveSkipTakeValues),
			// so the builder reads them directly instead of calling the optimizer at render.
			var takeExpr = selectQuery.Select.TakeValue;
			var skipExpr = selectQuery.Select.SkipValue;

			if (SkipFirst && NeedSkip(takeExpr, skipExpr) && SkipFormat != null)
				StringBuilder.Append(' ').AppendFormat(
					CultureInfo.InvariantCulture, SkipFormat, WithStringBuilderBuildExpression(skipExpr!));

			if (NeedTake(takeExpr) && FirstFormat(selectQuery) != null)
			{
				var saveStep = BuildStep;
				BuildStep = Step.OffsetLimit;

				StringBuilder.Append(' ').AppendFormat(
					CultureInfo.InvariantCulture, FirstFormat(selectQuery)!, WithStringBuilderBuildExpression(takeExpr!));

				BuildStep = saveStep;

				BuildTakeHints(selectQuery);
			}

			if (!SkipFirst && NeedSkip(takeExpr, skipExpr) && SkipFormat != null)
				StringBuilder.Append(' ').AppendFormat(
					CultureInfo.InvariantCulture, SkipFormat, WithStringBuilderBuildExpression(skipExpr!));
		}

		protected virtual void BuildTakeHints(SelectQuery selectQuery)
		{
			if (selectQuery.Select.TakeHints == null)
				return;

			if (selectQuery.Select.TakeHints.Value.HasFlag(TakeHints.Percent))
				StringBuilder.Append(' ').Append(TakePercent);

			if (selectQuery.Select.TakeHints.Value.HasFlag(TakeHints.WithTies))
				StringBuilder.Append(' ').Append(TakeTies);
		}

		protected virtual void BuildOffsetLimit(SelectQuery selectQuery)
		{
			// TAKE/SKIP were resolved into Select.TakeValue/SkipValue during render-prep (SqlExpressionConvertVisitor.ResolveSkipTakeValues),
			// so the builder reads them directly instead of calling the optimizer at render.
			var takeExpr = selectQuery.Select.TakeValue;
			var skipExpr = selectQuery.Select.SkipValue;

			var doSkip = NeedSkip(takeExpr, skipExpr) && OffsetFormat(selectQuery) != null;
			var doTake = NeedTake(takeExpr)           && LimitFormat(selectQuery)  != null;

			if (doSkip || doTake)
			{
				AppendIndent();

				if (doSkip && OffsetFirst)
				{
					StringBuilder.AppendFormat(
						CultureInfo.InvariantCulture, OffsetFormat(selectQuery)!, WithStringBuilderBuildExpression(skipExpr!));

					if (doTake)
						StringBuilder.Append(' ');
				}

				if (doTake)
				{
					StringBuilder.AppendFormat(
						CultureInfo.InvariantCulture, LimitFormat(selectQuery)!, WithStringBuilderBuildExpression(takeExpr!));

					if (doSkip)
						StringBuilder.Append(' ');
				}

				if (doSkip && !OffsetFirst)
					StringBuilder.AppendFormat(
						CultureInfo.InvariantCulture, OffsetFormat(selectQuery)!, WithStringBuilderBuildExpression(skipExpr!));

				StringBuilder.AppendLine();
			}
		}

		#endregion

		#region Builders

		#region BuildSearchCondition

		protected virtual void BuildWhereSearchCondition(SelectQuery selectQuery, SqlSearchCondition condition)
		{
			// The optimizer keeps a top-level OR wrapped in a one-predicate AND; a nested condition never breaks lines,
			// so render the OR itself as the top-level condition.
			while (condition.Predicates is [SqlSearchCondition inner])
				condition = inner;

			BuildSearchCondition(Precedence.Unknown, condition, wrapCondition: true);
		}

		protected virtual void BuildSearchCondition(SqlSearchCondition condition, bool wrapCondition)
		{
			var len = StringBuilder.Length;
			var parentPrecedence = condition.Precedence;

			if (condition.Predicates.Count == 0)
			{
				BuildPredicate(parentPrecedence, parentPrecedence,
					new SqlPredicate.ExprExpr(
						new SqlValue(true),
						SqlPredicate.Operator.Equal,
						new SqlValue(true), false));
			}

			var isFirst = true;

			foreach (var predicate in condition.Predicates)
			{
				if (!isFirst)
				{
					StringBuilder.Append(condition.IsOr ? " OR" : " AND");

					if ((condition.Predicates.Count < 4 && StringBuilder.Length - len < 50) || !wrapCondition)
					{
						StringBuilder.Append(' ');
					}
					else
					{
						StringBuilder.AppendLine();
						AppendIndent();
						len = StringBuilder.Length;
					}
				}
				else
					isFirst = false;

				var precedence = GetPrecedence(predicate);

				BuildPredicate(parentPrecedence, condition.Predicates.Count == 1 ? parentPrecedence : precedence, predicate);
			}
		}

		protected virtual void BuildSearchCondition(int parentPrecedence, SqlSearchCondition condition, bool wrapCondition)
		{
			var wrap = Wrap(GetPrecedence(condition as ISqlExpression), parentPrecedence);

			if (wrap) StringBuilder.Append('(');
			BuildSearchCondition(condition, wrapCondition);
			if (wrap) StringBuilder.Append(')');
		}

		#endregion

		#region BuildPredicate

		protected virtual void BuildPredicate(ISqlPredicate predicate)
		{
			switch (predicate.ElementType)
			{
				case QueryElementType.ExprExprPredicate:
					BuildExprExprPredicate((SqlPredicate.ExprExpr)predicate);
					break;

				case QueryElementType.LikePredicate:
					BuildLikePredicate((SqlPredicate.Like)predicate);
					break;

				case QueryElementType.BetweenPredicate:
				{
					var between    = (SqlPredicate.Between)predicate;
					var precedence = PrecedenceTable[SqlPrecedenceKeys.Between];

					BuildOperand(precedence, SqlPrecedenceKeys.Between, rightOperand: false, between.Expr1);

					if (between.IsNot)
						StringBuilder.Append(" NOT");

					StringBuilder.Append(" BETWEEN ");
					BuildOperand(precedence, SqlPrecedenceKeys.Between, rightOperand: false, between.Expr2);
					StringBuilder.Append(" AND ");
					BuildOperand(precedence, SqlPrecedenceKeys.Between, rightOperand: true, between.Expr3);

					break;
				}

				case QueryElementType.IsNullPredicate:
				{
					BuildExpression(GetPrecedence((SqlPredicate.IsNull)predicate), ((SqlPredicate.IsNull)predicate).Expr1);
					StringBuilder.Append(((SqlPredicate.IsNull)predicate).IsNot ? " IS NOT NULL" : " IS NULL");

					break;
				}

				case QueryElementType.IsDistinctPredicate:
					BuildIsDistinctPredicate((SqlPredicate.IsDistinct)predicate);
					break;

				case QueryElementType.InSubQueryPredicate:
					BuildInSubQueryPredicate((SqlPredicate.InSubQuery)predicate);
					break;

				case QueryElementType.InListPredicate:
					BuildInListPredicate((SqlPredicate.InList)predicate);
					break;

				case QueryElementType.ExistsPredicate:
					StringBuilder.Append(((SqlPredicate.Exists)predicate).IsNot ? "NOT EXISTS" : "EXISTS");
					BuildExpression(GetPrecedence((SqlPredicate.Exists)predicate), ((SqlPredicate.Exists)predicate).SubQuery);
					break;

				case QueryElementType.SearchCondition:
					BuildSearchCondition(predicate.Precedence, (SqlSearchCondition)predicate, wrapCondition: false);
					break;

				case QueryElementType.NotPredicate:
				{
					var p = (SqlPredicate.Not)predicate;

					StringBuilder.Append("NOT ");

					BuildPredicate(p.Precedence, GetPrecedence(p.Predicate), p.Predicate);

					break;
				}

				case QueryElementType.ExprPredicate:
				{
					var p = (SqlPredicate.Expr)predicate;

					if (p.Expr1 is SqlValue sqlValue)
					{
						var value = sqlValue.Value;

						if (value is bool b)
						{
							StringBuilder.Append(b ? "1 = 1" : "1 = 0");
							return;
						}
					}

					// the predicate takes its expression's precedence, so it is no parent of its own: its placement among
					// other predicates is decided where it is built
					BuildExpression(Precedence.Unknown, p.Expr1);

					break;
				}

				case QueryElementType.TruePredicate:
				{
					StringBuilder.Append("1 = 1");
					break;
				}

				case QueryElementType.FalsePredicate:
				{
					StringBuilder.Append("1 = 0");
					break;
				}

				default:
					throw new InvalidOperationException($"Unexpected predicate type {predicate.ElementType}");
			}
		}

		protected virtual void BuildExprExprPredicateOperator(SqlPredicate.ExprExpr expr)
		{
			StringBuilder.Append(
				expr.Operator switch
				{
					SqlPredicate.Operator.Equal          => " = " ,
					SqlPredicate.Operator.NotEqual       => " <> ",
					SqlPredicate.Operator.Greater        => " > " ,
					SqlPredicate.Operator.GreaterOrEqual => " >= ",
					SqlPredicate.Operator.NotGreater     => " !> ",
					SqlPredicate.Operator.Less           => " < " ,
					SqlPredicate.Operator.LessOrEqual    => " <= ",
					SqlPredicate.Operator.NotLess        => " !< ",
					SqlPredicate.Operator.Overlaps       => " OVERLAPS ",
					_ => "",
				}
			);
		}

		protected virtual void BuildExprExprPredicate(SqlPredicate.ExprExpr expr)
		{
			BuildExpression(GetPrecedence(expr), expr.Expr1);

			BuildExprExprPredicateOperator(expr);

			BuildExpression(GetPrecedence(expr), expr.Expr2);
		}

		protected virtual void BuildIsDistinctPredicate(SqlPredicate.IsDistinct expr)
		{
			BuildExpression(GetPrecedence(expr), expr.Expr1);
			StringBuilder.Append(expr.IsNot ? " IS NOT DISTINCT FROM " : " IS DISTINCT FROM ");
			BuildExpression(GetPrecedence(expr), expr.Expr2);
		}

		protected void BuildIsDistinctPredicateFallback(SqlPredicate.IsDistinct expr)
		{
			// This is the fallback implementation of IS DISTINCT FROM
			// for all providers that don't support the standard syntax
			// nor have a proprietary alternative
			expr.Expr1.ShouldCheckForNull(NullabilityContext);
			StringBuilder.Append("CASE WHEN ");
			BuildExpression(Precedence.Comparison, expr.Expr1);
			StringBuilder.Append(" = ");
			BuildExpression(Precedence.Comparison, expr.Expr2);
			StringBuilder.Append(" OR ");
			BuildExpression(Precedence.Comparison, expr.Expr1);
			StringBuilder.Append(" IS NULL AND ");
			BuildExpression(Precedence.Comparison, expr.Expr2);
			StringBuilder
				.Append(" IS NULL THEN 0 ELSE 1 END = ")
				.Append(expr.IsNot ? '0' : '1');
		}

		static SqlField GetUnderlayingField(ISqlExpression expr)
		{
			return expr.ElementType switch
			{
				QueryElementType.SqlField => (SqlField)expr,
				QueryElementType.Column	  => GetUnderlayingField(((SqlColumn)expr).Expression),
				_                         => throw new InvalidOperationException(),
			};
		}

		protected virtual void BuildInSubQueryPredicate(SqlPredicate.InSubQuery predicate)
		{
			BuildExpression(GetPrecedence(predicate), predicate.Expr1);
			StringBuilder.Append((predicate).IsNot ? " NOT IN " : " IN ");
			BuildExpression(GetPrecedence(predicate), predicate.SubQuery);
		}

		/// <summary>
		/// The type an IN-list value is written with: the tested expression's, except beside a value computed from a
		/// coarse date/time column - MIN/MAX, COALESCE, a value window function - where it takes the mapping schema's
		/// type for the value, and beside a computed decimal, where it is widened to hold the value.
		/// </summary>
		/// <remarks>
		/// A computed value has no stored width or scale to match, so narrowing the value to the column's would only
		/// lose its sub-second part, its time part or its decimal digits. A value converter does not change that: the
		/// values are already in its stored terms, and a decimal one is still a decimal. Any other column type still
		/// lends itself, because it may name how the value is stored - a <see cref="Guid"/> as text or as binary.
		/// </remarks>
		internal DbDataType GetInListValueType(ISqlExpression expr1, DbDataType expr1Type, object? value)
		{
			if (value != null
				&& (QueryHelper.IsCoarserDateTime(expr1Type, new DbDataType(typeof(DateTime), DataType.DateTime2)) || QueryHelper.IsDecimal(expr1Type.DataType))
				&& !QueryHelper.IsStoredColumn(expr1))
			{
				if (value is decimal decimalValue && QueryHelper.IsDecimal(expr1Type.DataType))
					return QueryHelper.GetDecimalTypeForValue(expr1Type, decimalValue);

				var valueType = MappingSchema.GetDbDataType(value.GetType());

				if (QueryHelper.IsCoarserDateTime(expr1Type, valueType))
					return valueType;
			}

			return expr1Type;
		}

		protected virtual void BuildInListPredicate(SqlPredicate.InList predicate)
		{
			var values = predicate.Values;

			// Handle x.In(IEnumerable variable)
			if (values is [SqlParameter pr])
			{
				var prValue = pr.GetParameterValue(RenderContext.EvaluationContext.ParameterValues).ProviderValue;
				switch (prValue)
				{
					case null:
						BuildPredicate(SqlPredicate.False);
						return;
					// Be careful that string is IEnumerable, we don't want to handle x.In(string) here
					case string:
						break;
					case IEnumerable items:
						if (predicate.Expr1 is ISqlTableSource table)
							TableSourceIn(table, items);
						else
							InValues(items);
						return;
				}
			}

			// Handle x.In(val1, val2, val3)
			InValues(values);
			return;

			void TableSourceIn(ISqlTableSource table, IEnumerable items)
			{
				var keys = table.GetKeys(true);
				if (keys is null or { Count: 0 })
					throw new LinqToDBException("Cannot create IN expression.");

				var firstValue = true;

				if (keys.Count == 1)
				{
					foreach (var item in items)
					{
						if (firstValue)
						{
							firstValue = false;
							BuildExpression(GetPrecedence(predicate), keys[0]);
							StringBuilder.Append(predicate.IsNot ? " NOT IN (" : " IN (");
						}

						var field = GetUnderlayingField(keys[0]);
						var value = field.ColumnDescriptor.MemberAccessor.GetValue(item!);

						if (value is ISqlExpression expression)
							BuildExpression(expression);
						else
							BuildValue(field.Type, value);

						StringBuilder.Append(InlineComma);
					}
				}
				else
				{
					var len = StringBuilder.Length;
					var rem = 1;

					foreach (var item in items)
					{
						if (firstValue)
						{
							firstValue = false;
							StringBuilder.Append('(');
						}

						foreach (var key in keys)
						{
							var field = GetUnderlayingField(key);
							var value = field.ColumnDescriptor.MemberAccessor.GetValue(item!);

							BuildExpression(GetPrecedence(predicate), key);

							if (value == null)
							{
								StringBuilder.Append(" IS NULL");
							}
							else
							{
								StringBuilder.Append(" = ");
								BuildValue(field.Type, value);
							}

							StringBuilder.Append(" AND ");
						}

						StringBuilder.Remove(StringBuilder.Length - 4, 4).Append("OR ");

						if (StringBuilder.Length - len >= 50)
						{
							StringBuilder.AppendLine();
							AppendIndent();
							StringBuilder.Append(' ');
							len = StringBuilder.Length;
							rem = 5 + Indent;
						}
					}

					if (!firstValue)
						StringBuilder.Remove(StringBuilder.Length - rem, rem);
				}

				if (firstValue)
					BuildPredicate(SqlPredicate.MakeBool(predicate.IsNot));
				else
					StringBuilder.Remove(StringBuilder.Length - 2, 2).Append(')');
			}

			void InValues(IEnumerable values)
			{
				var firstValue    = true;
				var len           = StringBuilder.Length;
				var checkNull     = predicate.WithNull != null;
				var hasNull       = false;
				var count         = 0;
				var multipleParts = false;

				var dbDataType = QueryHelper.GetDbDataType(predicate.Expr1, MappingSchema);

				foreach (object? value in values)
				{
					if (++count > SqlProviderFlags.MaxInListValuesCount)
					{
						count = 1;
						multipleParts = true;

						// start building next bucket
						firstValue = true;
						RemoveInlineComma()
							.Append(')')
							.Append(predicate.IsNot ? " AND " : " OR ");
					}

					object? val = value;

					if (checkNull)
					{
						if (val is ISqlExpression sqlExpr && sqlExpr.TryEvaluateExpression(RenderContext.EvaluationContext, out var evaluated))
							val = evaluated;

						if (val == null)
						{
							hasNull = true;
							continue;
						}
					}

					if (firstValue)
					{
						firstValue = false;
						BuildExpression(GetPrecedence(predicate), predicate.Expr1);
						StringBuilder.Append(predicate.IsNot ? " NOT IN (" : " IN (");
					}

					if (value is ISqlExpression expression)
						BuildExpression(expression);
					else
						BuildValue(GetInListValueType(predicate.Expr1, dbDataType, value), value);

					StringBuilder.Append(InlineComma);
				}

				if (firstValue)
				{
					// Nothing was built, because the values contained only null values, or nothing at all.
					BuildPredicate(hasNull ?
						new SqlPredicate.IsNull(predicate.Expr1, predicate.IsNot) :
						SqlPredicate.MakeBool(predicate.IsNot));
				}
				else
				{
					RemoveInlineComma().Append(')');

					if (hasNull)
					{
						StringBuilder.Append(predicate.IsNot ? " AND " : " OR ");
						BuildPredicate(new SqlPredicate.IsNull(predicate.Expr1, predicate.IsNot));
						multipleParts = true;
					}
					else if (predicate.WithNull == true && predicate.Expr1.ShouldCheckForNull(NullabilityContext))
					{
						StringBuilder.Append(" OR ");
						BuildPredicate(new SqlPredicate.IsNull(predicate.Expr1, false));
						multipleParts = true;
					}
				}

				if (multipleParts)
					StringBuilder.Insert(len, '(').Append(')');
			}
		}

		protected void BuildPredicate(int parentPrecedence, int precedence, ISqlPredicate predicate)
		{
			var wrap = Wrap(precedence, parentPrecedence);

			if (wrap) StringBuilder.Append('(');
			BuildPredicate(predicate);
			if (wrap) StringBuilder.Append(')');
		}

		protected virtual void BuildLikePredicate(SqlPredicate.Like predicate)
		{
			var precedence = GetPrecedence(predicate);

			BuildExpression(precedence, predicate.Expr1);
			StringBuilder
				.Append(predicate.IsNot ? " NOT " : " ")
				.Append(predicate.FunctionName ?? "LIKE")
				.Append(' ');
			BuildExpression(precedence, predicate.Expr2);

			if (predicate.Escape != null)
			{
				StringBuilder.Append(" ESCAPE ");
				BuildExpression(predicate.Escape);
			}
		}

		#endregion

		#region BuildExpression

		/// <summary>
		/// Used to disable field table name (alias) generation.
		/// </summary>
		protected virtual bool BuildFieldTableAlias(SqlField field) => true;

		protected virtual StringBuilder BuildExpression(
			ISqlExpression     expr,
			bool               buildTableName,
			bool               checkParentheses,
			string?            alias,
			ref bool           addAlias,
			bool               throwExceptionIfTableNotFound = true)
		{
			switch (expr.ElementType)
			{
				case QueryElementType.SqlCteTableField:
				{
					var cteTableField = (SqlCteTableField)expr;
					var fieldName     = AliasesContext.GetFieldName(cteTableField);

					if (_disableAlias)
					{
						Convert(StringBuilder, fieldName, ConvertType.NameToQueryField);
						break;
					}

					if (buildTableName && cteTableField.Table != null)
					{
						var ts = Statement.SelectQuery?.GetTableSource(cteTableField.Table);

						if (ts == null)
						{
							var current = Statement;

							do
							{
								ts = current.GetTableSource(cteTableField.Table, out _);
								if (ts != null)
									break;
								current = current.ParentStatement;
							}
							while (current != null);
						}

						if (ts != null)
						{
							var table = GetTableAlias(ts);
							var len   = StringBuilder.Length;

							if (table != null)
								Convert(StringBuilder, table, ConvertType.NameToQueryTableAlias);
							else
								StringBuilder.Append(GetPhysicalTableName(cteTableField.Table, null, ignoreTableExpression: true));

							if (len == StringBuilder.Length)
								throw new LinqToDBException($"Table {cteTableField.Table} should have an alias.");

							addAlias =
								!string.Equals(alias, fieldName, StringComparison.Ordinal)
								|| !AliasMode.HasFlag(ColumnAliasMode.CompareFieldNames);

							StringBuilder
								.Append('.');
						}
					}

					Convert(StringBuilder, fieldName, ConvertType.NameToQueryField);

					break;
				}

				case QueryElementType.SqlField:
				{
					var field     = (SqlField)expr;
					var fieldName = AliasesContext.GetFieldName(field);

					if (_disableAlias)
					{
						Convert(StringBuilder, fieldName, ConvertType.NameToQueryField);
						break;
					}

					SqlObjectName? suffixName = null;

					if (BuildFieldTableAlias(field) && buildTableName && field.Table != null)
					{
						var ts = field.Table.SqlTableType == SqlTableType.SystemTable
							? field.Table
							: Statement.SelectQuery?.GetTableSource(field.Table);

						var noAlias = false;
						if (ts == null)
						{
							var current = Statement;

							do
							{
								ts = current.GetTableSource(field.Table, out noAlias);
								if (ts != null)
									break;
								current = current.ParentStatement;
							}
							while (current != null);
						}

						if (ts == null)
						{
							if (field != field.Table.All)
							{
#if DEBUG
								//SqlQuery.GetTableSource(field.Table);
#endif
								if (throwExceptionIfTableNotFound)
									throw new LinqToDBException($"Table '{field.Table.ToDebugString()}' not found.");
							}
						}
						else
						{
							var table = noAlias ? null : GetTableAlias(ts);
							var len   = StringBuilder.Length;

							if (table == null)
							{
								if (field.Table is SqlTable tbl)
									suffixName = tbl.TableName;
								StringBuilder.Append(GetPhysicalTableName(field.Table, null, ignoreTableExpression: true, withoutSuffix: suffixName != null));
							}
							else
								Convert(StringBuilder, table, ConvertType.NameToQueryTableAlias);

							if (len == StringBuilder.Length)
								throw new LinqToDBException($"Table {field.Table} should have an alias.");

							addAlias =
								!string.Equals(alias, fieldName, StringComparison.Ordinal)
								|| !AliasMode.HasFlag(ColumnAliasMode.CompareFieldNames);

							StringBuilder
								.Append('.');
						}
					}

					if (field == field.Table?.All)
						StringBuilder.Append('*');
					else
						Convert(StringBuilder, fieldName, ConvertType.NameToQueryField);

					if (suffixName != null)
						BuildObjectNameSuffix(StringBuilder, suffixName.Value, true);

					break;
				}

				case QueryElementType.Column:
				{
					var column      = (SqlColumn)expr;
					var columnAlias = AliasesContext.GetColumnAlias(column);

#if DEBUG
					var sql = Statement.SqlText;
#endif
					if (_disableAlias)
					{
						Convert(StringBuilder, columnAlias!, ConvertType.NameToQueryField);
						break;
					}

					ISqlTableSource? table;
					var currentStatement = Statement;
					var noAlias = false;

					do
					{
						table = currentStatement.GetTableSource(column.Parent!, out noAlias);
						if (table != null)
							break;
						currentStatement = currentStatement.ParentStatement;
					}
					while (currentStatement != null);

					if (table == null)
					{
#if DEBUG
						table = Statement.GetTableSource(column.Parent!, out noAlias);
#endif

						throw new LinqToDBException($"Table not found for '{column}'.");
					}

					var tableAlias = (noAlias ? null : GetTableAlias(table)) ?? GetPhysicalTableName(column.Parent!, null, ignoreTableExpression : true);

					if (string.IsNullOrEmpty(tableAlias))
						throw new LinqToDBException($"Table `{column.Parent}` should have an alias.");

					addAlias =
						!string.Equals(alias, columnAlias, StringComparison.Ordinal)
						|| !AliasMode.HasFlag(ColumnAliasMode.CompareFieldNames);

					Convert(StringBuilder, tableAlias, ConvertType.NameToQueryTableAlias);
					StringBuilder.Append('.');
					Convert(StringBuilder, columnAlias!, ConvertType.NameToQueryField);

					break;
				}

				case QueryElementType.SqlQuery:
				{
					var hasParentheses = checkParentheses && StringBuilder.Length > 0 && StringBuilder[^1] == '(';

					if (!hasParentheses)
						StringBuilder.AppendLine(OpenParens);
					else
						StringBuilder.AppendLine();

					var aliasMode = ColumnAliasMode.CompareFieldNames;
					if (BuildStep != Step.FromClause)
						aliasMode |= ColumnAliasMode.SkipAlias;

					BuildSqlBuilder((SelectQuery)expr, Indent + 1, aliasMode);

					AppendIndent();

					if (!hasParentheses)
						StringBuilder.Append(')');

					break;
				}

				case QueryElementType.SqlValue:
					var sqlval = (SqlValue)expr;

					BuildSqlValue(sqlval);
					break;

				case QueryElementType.SqlDefaultValueExpression:
				{
					var defaultValue = (SqlDefaultValueExpression)expr;

					BuildSqlValue(new SqlValue(defaultValue.Type, defaultValue.Value));
					break;
				}

				case QueryElementType.SqlExpression:
				{
					var e = (SqlExpression)expr;

					if (string.Equals(e.Expr, "{0}", StringComparison.Ordinal))
						BuildExpression(e.Parameters[0], buildTableName, checkParentheses, alias, ref addAlias, throwExceptionIfTableNotFound);
					else
						BuildFormatValues(e.Expr, e.Parameters, GetPrecedence(e));

					break;
				}

				case QueryElementType.SqlObjectNameExpression:
				{
					var e = (SqlObjectNameExpression)expr;

					if (e.InsideStringLiteral)
					{
						// The placeholder sits inside a SQL string literal whose delimiters come from the fragment's own
						// format string, so identifier quoting is not enough on its own: an apostrophe inside the quoted
						// identifier would close that literal early and the remainder would be parsed as code. Escape the
						// rendered name the way a literal body is escaped - the delimiters are not ours to add here.
						using var buffer = Pools.StringBuilder.Allocate();

						BuildObjectName(buffer.Value, e.Name, e.ConvertType, escape: true, e.TableOptions);

						StringBuilder.Append(buffer.Value.ToString().Replace("'", "''", StringComparison.Ordinal));
					}
					else
					{
						BuildObjectName(StringBuilder, e.Name, e.ConvertType, escape: true, e.TableOptions);
					}

					break;
				}

				case QueryElementType.SqlFragment:
				{
					var e = (SqlFragment)expr;

					if (string.Equals(e.Expr, "{0}", StringComparison.Ordinal))
						BuildExpression(e.Parameters[0], buildTableName, checkParentheses, alias, ref addAlias, throwExceptionIfTableNotFound);
					else
						BuildFormatValues(e.Expr, e.Parameters, GetPrecedence(e));

					break;
				}

				case QueryElementType.SqlNullabilityExpression:
					BuildExpression(((SqlNullabilityExpression)expr).SqlExpression, buildTableName, checkParentheses, alias, ref addAlias, throwExceptionIfTableNotFound);
					break;

				case QueryElementType.SqlAnchor:
					BuildAnchor((SqlAnchor)expr);
					break;

				case QueryElementType.SqlBinaryExpression:
					BuildBinaryExpression((SqlBinaryExpression)expr);
					break;

				case QueryElementType.SqlConcat:
					BuildSqlConcatExpression((SqlConcatExpression)expr);
					break;

				case QueryElementType.SqlUnaryExpression:
					BuildUnaryExpression((SqlUnaryExpression)expr);
					break;

				case QueryElementType.SqlFunction:
					BuildFunction((SqlFunction)expr);
					break;

				case QueryElementType.SqlParameter:
				{
					var parm     = (SqlParameter)expr;
					var inlining = !parm.IsQueryParameter;

					if (inlining)
					{
						var paramValue = parm.GetParameterValue(RenderContext.EvaluationContext.ParameterValues);
						if (!TryConvertParameterToSql(paramValue))
							inlining = false;
					}

					if (!inlining)
					{
						BuildParameter(parm);
					}

					break;
				}

				case QueryElementType.SqlDataType:
					BuildDataType(((SqlDataType)expr).Type, forCreateTable: false, canBeNull: true);
					break;

				case QueryElementType.SearchCondition:
					BuildSearchCondition(expr.Precedence, (SqlSearchCondition)expr, wrapCondition: false);
					break;

				case QueryElementType.SqlTable:
				case QueryElementType.SqlRawSqlTable:
				case QueryElementType.TableSource:
				case QueryElementType.SqlCteTable:
				{
					var table = (ISqlTableSource) expr;
					var tableAlias = GetTableAlias(table) ?? GetPhysicalTableName(table, null, ignoreTableExpression : true);
					StringBuilder.Append(tableAlias);

					break;
				}

				case QueryElementType.SqlDataModificationTable:
					throw new LinqToDBException(ErrorHelper.Error_OutputQuery_NotSupported);

				case QueryElementType.GroupingSet:
				{
					var groupingSet = (SqlGroupingSet) expr;
					StringBuilder.Append('(');
					for (var index = 0; index < groupingSet.Items.Count; index++)
					{
						var setItem = groupingSet.Items[index];
						BuildExpression(setItem, buildTableName, checkParentheses, throwExceptionIfTableNotFound);
						if (index < groupingSet.Items.Count - 1)
							StringBuilder.Append(InlineComma);
					}

					StringBuilder.Append(')');

					break;
				}

				case QueryElementType.SqlRow:
					BuildSqlRow((SqlRowExpression)expr, buildTableName, checkParentheses, throwExceptionIfTableNotFound);
					break;

				case QueryElementType.SqlCast:
					BuildSqlCastExpression((SqlCastExpression)expr);
					break;

				case QueryElementType.SqlParameterCast:
					BuildSqlParameterCastExpression((SqlParameterCastExpression)expr);
					break;

				case QueryElementType.SqlCase:
					BuildSqlCaseExpression((SqlCaseExpression)expr);
					break;

				case QueryElementType.SqlCondition:
					BuildSqlConditionExpression((SqlConditionExpression)expr);
					break;

				case QueryElementType.SqlExtendedFunction:
					BuildSqlExtendedFunction((SqlExtendedFunction)expr);
					break;

				case QueryElementType.SqlInterval:
					BuildSqlIntervalExpression((SqlIntervalExpression)expr);
					break;

				case QueryElementType.SqlIntervalDifference:
					BuildSqlIntervalDifferenceExpression((SqlIntervalDifferenceExpression)expr);
					break;

				case QueryElementType.SqlIntervalPart:
					BuildSqlIntervalPartExpression((SqlIntervalPartExpression)expr);
					break;

				case QueryElementType.SqlTemporalArithmetic:
					BuildSqlTemporalArithmeticExpression((SqlTemporalArithmeticExpression)expr);
					break;

				case QueryElementType.SqlTimeZoneConversion:
					BuildSqlTimeZoneConversionExpression((SqlTimeZoneConversionExpression)expr);
					break;

				default:
					throw new InvalidOperationException($"Unexpected expression type {expr.ElementType}");
			}

			return StringBuilder;
		}

		/// <summary>
		/// Renders an interval that survived to the builder. There is no portable form, so the default reports the
		/// operation as unsupported; a provider with a native <c>INTERVAL</c> type overrides these to render it,
		/// and a provider without one lowers the node away in its <c>SqlExpressionConvertVisitor</c> first.
		/// </summary>
		protected virtual void BuildSqlIntervalExpression(SqlIntervalExpression element)
		{
			throw new LinqToDBException(ErrorHelper.Error_Interval_Operation);
		}

		/// <inheritdoc cref="BuildSqlIntervalExpression"/>
		protected virtual void BuildSqlIntervalDifferenceExpression(SqlIntervalDifferenceExpression element)
		{
			throw new LinqToDBException(ErrorHelper.Error_Interval_Difference);
		}

		/// <inheritdoc cref="BuildSqlIntervalExpression"/>
		protected virtual void BuildSqlIntervalPartExpression(SqlIntervalPartExpression element)
		{
			throw new LinqToDBException(ErrorHelper.Error_Interval_Member);
		}

		/// <summary>
		/// A safety net, not a rendering path. Every provider lowers this node away in its
		/// <c>SqlExpressionConvertVisitor</c>, and the translator refuses by name before building one a provider
		/// cannot lower - so reaching here means a provider claimed a conversion kind it does not implement.
		/// </summary>
		protected virtual void BuildSqlTimeZoneConversionExpression(SqlTimeZoneConversionExpression element)
		{
			throw new LinqToDBException(ErrorHelper.Error_TimeZone_Conversion);
		}

		/// <inheritdoc cref="BuildSqlIntervalExpression"/>
		protected virtual void BuildSqlTemporalArithmeticExpression(SqlTemporalArithmeticExpression element)
		{
			throw new LinqToDBException(ErrorHelper.Error_Interval_Shift);
		}

		protected virtual void BuildSqlCastExpression(SqlCastExpression castExpression)
		{
			// This cast already states the operand's type, so a per-usage cast marker under it is redundant - and
			// the provider overrides of BuildTypedExpression match on SqlValue / SqlParameter, so a marker takes
			// their unknown-expression path instead: Firebird drops this cast entirely for a string target and
			// skips CorrectDecimalFacets for a numeric one. Unwrap for the same reason the two callers in
			// BasicSqlBuilder.Merge.cs do.
			var expression = castExpression.Expression is SqlParameterCastExpression parameterCast
				? parameterCast.Parameter
				: castExpression.Expression;

			BuildTypedExpression(castExpression.ToType, expression);
		}

		/// <summary>
		/// Renders a parameter usage that was marked as needing an explicit type. The node states no type of its
		/// own, so the type comes from <see cref="GetParameterCastType"/>; a <see langword="null"/> from there
		/// means this provider wants no cast at this position after all.
		/// </summary>
		protected virtual void BuildSqlParameterCastExpression(SqlParameterCastExpression parameterCast)
		{
			// A parameter that is no longer a query parameter renders as its literal value, and a literal states
			// its own type - Informix writes booleans as `'t'::BOOLEAN`, so casting it would say BOOLEAN twice.
			// The marker is placed before conversion runs, and a conversion may inline a parameter afterwards
			// (Informix's Nvl does, via supportsParameters: false), so this can only be decided here.
			var castType = parameterCast.Parameter.IsQueryParameter
				? GetParameterCastType(parameterCast.Parameter)
				: null;

			if (castType == null)
			{
				BuildExpression(parameterCast.Parameter);
				return;
			}

			BuildTypedExpression(castType.Value, parameterCast.Parameter);
		}

		/// <summary>
		/// Type used to render a <see cref="SqlParameterCastExpression"/> over <paramref name="parameter"/>, or
		/// <see langword="null"/> to render the parameter bare. Defaults to the parameter's own type; providers
		/// that must state exact facets override it, typically via <see cref="GetValueBasedParameterCastType"/>.
		/// </summary>
		protected virtual DbDataType? GetParameterCastType(SqlParameter parameter)
		{
			return parameter.Type;
		}

		/// <summary>
		/// Whether <see cref="GetValueBasedParameterCastType"/> resolves an undefined parameter type through the
		/// mapping schema before inspecting the value.
		/// </summary>
		protected virtual bool ParameterCastResolvesUndefinedType => true;

		/// <summary>
		/// Length above which <see cref="GetValueBasedParameterCastType"/> renders no cast, or <see langword="null"/>
		/// for no limit.
		/// </summary>
		protected virtual int? ParameterCastMaxLength => null;

		/// <summary>
		/// Whether decimal facets are only filled in where the parameter type leaves them unset, rather than
		/// always taken from the value.
		/// </summary>
		protected virtual bool ParameterCastDecimalNullsOnly => false;

		/// <summary>
		/// Cast type derived from the value bound to <paramref name="parameter"/> for this execution: length from
		/// the actual string / byte[], facets from the actual decimal. A statement is re-rendered per execution
		/// whenever it carries such a cast (see <c>BasicSqlOptimizer.IsParameterDependedElement</c>), which is what
		/// keeps these facets correct as values change.
		/// </summary>
		protected DbDataType? GetValueBasedParameterCastType(SqlParameter parameter)
		{
			var paramValue = parameter.GetParameterValue(RenderContext.EvaluationContext.ParameterValues);
			var dbDataType = paramValue.DbDataType;

			if (ParameterCastResolvesUndefinedType && dbDataType.DataType == DataType.Undefined)
			{
				// TODO: We should avoid such tricks, proper TypeMapping required
				dbDataType = MappingSchema.GetDataType(dbDataType.SystemType).Type;
			}

			if (paramValue.ProviderValue is byte[] bytes)
				dbDataType = dbDataType.WithLength(bytes.Length);
			else if (paramValue.ProviderValue is string str)
				dbDataType = dbDataType.WithLength(str.Length);
			else if (paramValue.ProviderValue is decimal decValue)
				dbDataType = CorrectDecimalFacets(dbDataType, decValue, ParameterCastDecimalNullsOnly);

			if (ParameterCastMaxLength is int maxLength && dbDataType.Length > maxLength)
				return null;

			// temporary guard against cast to unknown type (Variant)
			if (dbDataType.DataType == DataType.Undefined)
				return null;

			return dbDataType;
		}

		/// <summary>How the <c>IGNORE NULLS</c> modifier of a value/offset window function is emitted relative to the argument list.</summary>
		protected enum WindowNullsPlacement
		{
			/// <summary>Keyword after the closing parenthesis: <c>FUNC(args) IGNORE NULLS</c> (Oracle, SQL Server 2022+, Informix).</summary>
			AfterClose,
			/// <summary>Keyword inside the parentheses, after the last argument: <c>FUNC(..., expr IGNORE NULLS)</c> (DuckDB).</summary>
			AfterLastArgument,
			/// <summary>Quoted string as the last argument: <c>FUNC(args, 'IGNORE NULLS')</c> (DB2).</summary>
			StringArgument,
		}

		/// <summary>
		/// Returns where the <c>IGNORE NULLS</c> modifier is emitted for the given value/offset window function.
		/// Defaults to <see cref="WindowNullsPlacement.AfterClose"/>; providers override for non-standard placement.
		/// </summary>
		protected virtual WindowNullsPlacement GetWindowNullsPlacement(SqlExtendedFunction extendedFunction)
			=> WindowNullsPlacement.AfterClose;

		/// <summary>
		/// When <see langword="true"/> for the given function, that value window function defaults to IGNORE NULLS on
		/// this provider, so an explicit <c>RESPECT NULLS</c> token must be emitted for null-respecting behavior (e.g.
		/// ClickHouse FIRST_VALUE/LAST_VALUE/NTH_VALUE). Most providers default to RESPECT NULLS, so the token is
		/// omitted; functions that reject the token (e.g. ClickHouse LEAD/LAG) must return <see langword="false"/>.
		/// </summary>
		protected virtual bool WindowFunctionRespectNullsRequired(SqlExtendedFunction extendedFunction) => false;

		protected virtual void BuildSqlExtendedFunction(SqlExtendedFunction extendedFunction)
		{
			var nullsPlacement = GetWindowNullsPlacement(extendedFunction);
			var nullsToken     = extendedFunction.NullTreatment switch
			{
				Sql.Nulls.Ignore                                                            => "IGNORE NULLS",
				Sql.Nulls.Respect when WindowFunctionRespectNullsRequired(extendedFunction) => "RESPECT NULLS",
				_                                                                           => null,
			};

			StringBuilder.Append(extendedFunction.FunctionName);
			StringBuilder.Append('(');

			if (extendedFunction.Arguments.Count > 0)
			{
				for (var i = 0; i < extendedFunction.Arguments.Count; i++)
				{
					if (i > 0)
						StringBuilder.Append(", ");
					var argument = extendedFunction.Arguments[i];
					if (argument.Modifier != Sql.AggregateModifier.None)
					{
						switch (argument.Modifier)
						{
							case Sql.AggregateModifier.All:
								StringBuilder.Append("ALL");
								break;
							case Sql.AggregateModifier.Distinct:
								StringBuilder.Append("DISTINCT");
								break;
							default:
								throw new InvalidOperationException($"Unexpected aggregate modifier: {argument.Modifier}");
						}

						StringBuilder.Append(' ');
					}

					BuildExpression(argument.Expression, true, i > 0);

					if (argument.Suffix != null)
					{
						StringBuilder.Append(' ');
						BuildExpression(argument.Suffix);
					}

					// NULLS treatment emitted inside the parentheses after the last argument: as a keyword (DuckDB)
					// or as a quoted string argument (DB2).
					if (nullsToken != null && i == extendedFunction.Arguments.Count - 1)
					{
						if (nullsPlacement == WindowNullsPlacement.AfterLastArgument)
							StringBuilder.Append(' ').Append(nullsToken);
						else if (nullsPlacement == WindowNullsPlacement.StringArgument)
							StringBuilder.Append(", '").Append(nullsToken).Append('\'');
					}
				}
			}

			StringBuilder.Append(')');

			// Function-level modifiers for value/offset functions: FUNC(args) [FROM FIRST|LAST] [IGNORE|RESPECT NULLS].
			// FROM FIRST is the SQL default and is not emitted. RESPECT NULLS is emitted only where the provider
			// needs it explicitly (WindowFunctionsRespectNullsRequired); elsewhere it is the default and omitted.
			if (extendedFunction.FromPosition == Sql.From.Last)
				StringBuilder.Append(" FROM LAST");

			if (nullsToken != null && nullsPlacement == WindowNullsPlacement.AfterClose)
				StringBuilder.Append(' ').Append(nullsToken);

			if (extendedFunction.WithinGroup?.Count > 0)
			{
				StringBuilder.Append(" WITHIN GROUP (");
				BuildOrderBy(extendedFunction.WithinGroup!);
				StringBuilder.Append(')');
			}

			if (extendedFunction.KeepClause != null)
			{
				StringBuilder.Append(" KEEP (DENSE_RANK ");
				StringBuilder.Append(extendedFunction.KeepClause.Type == SqlKeepClause.KeepType.First ? "FIRST " : "LAST ");
				BuildOrderBy(extendedFunction.KeepClause.OrderBy);
				StringBuilder.Append(')');
			}

			if (extendedFunction.Filter != null)
			{
				StringBuilder.Append(" FILTER (WHERE ");
				BuildSearchCondition(extendedFunction.Filter, false);
				StringBuilder.Append(')');
			}

			if (extendedFunction.IsWindowFunction           ||
			    extendedFunction.PartitionBy?.Count > 0     ||
			    extendedFunction.OrderBy?.Count     > 0     ||
			    extendedFunction.FrameClause        != null ||
			    (extendedFunction.WithinGroup?.Count > 0 && IsOverRequiredWithinGroup && extendedFunction.IsWindowFunction))
			{
				StringBuilder.Append(" OVER (");
				if (extendedFunction.PartitionBy?.Count > 0)
				{
					StringBuilder.Append("PARTITION BY ");
					for (var i = 0; i < extendedFunction.PartitionBy.Count; i++)
					{
						if (i > 0)
							StringBuilder.Append(", ");
						BuildExpression(extendedFunction.PartitionBy[i]);
					}
				}

				if (extendedFunction.OrderBy?.Count > 0)
				{
					if (extendedFunction.PartitionBy?.Count > 0)
						StringBuilder.Append(' ');
					BuildOrderBy(extendedFunction.OrderBy!);
				}

				if (extendedFunction.FrameClause != null)
				{
					var frame = extendedFunction.FrameClause;

					StringBuilder.Append(' ');

					switch (frame.FrameType)
					{
						case SqlFrameClause.FrameTypeKind.Rows:
							StringBuilder.Append("ROWS");
							break;
						case SqlFrameClause.FrameTypeKind.Groups:
							StringBuilder.Append("GROUPS");
							break;
						case SqlFrameClause.FrameTypeKind.Range:
							StringBuilder.Append("RANGE");
							break;
						default:
							throw new InvalidOperationException($"Unexpected window frame type: {frame.FrameType}");
					}

					StringBuilder.Append(" BETWEEN ");

					switch (frame.Start.BoundaryType)
					{
						case SqlFrameBoundary.FrameBoundaryType.Unbounded:
							StringBuilder.Append("UNBOUNDED PRECEDING");
							break;
						case SqlFrameBoundary.FrameBoundaryType.CurrentRow:
							StringBuilder.Append("CURRENT ROW");
							break;
						case SqlFrameBoundary.FrameBoundaryType.Offset:
							BuildExpression(frame.Start.Offset!);
							StringBuilder.Append(frame.Start.IsPreceding ? " PRECEDING" : " FOLLOWING");
							break;
						default:
							throw new InvalidOperationException($"Unexpected window frame boundary type: {frame.Start.BoundaryType}");
					}

					StringBuilder.Append(" AND ");

					switch (frame.End.BoundaryType)
					{
						case SqlFrameBoundary.FrameBoundaryType.Unbounded:
							StringBuilder.Append("UNBOUNDED FOLLOWING");
							break;
						case SqlFrameBoundary.FrameBoundaryType.CurrentRow:
							StringBuilder.Append("CURRENT ROW");
							break;
						case SqlFrameBoundary.FrameBoundaryType.Offset:
							BuildExpression(frame.End.Offset!);
							StringBuilder.Append(frame.End.IsPreceding ? " PRECEDING" : " FOLLOWING");
							break;
						default:
							throw new InvalidOperationException($"Unexpected window frame boundary type: {frame.End.BoundaryType}");
					}

					switch (frame.Exclusion)
					{
						case SqlFrameClause.FrameExclusionKind.None:
							break;
						case SqlFrameClause.FrameExclusionKind.CurrentRow:
							StringBuilder.Append(" EXCLUDE CURRENT ROW");
							break;
						case SqlFrameClause.FrameExclusionKind.Group:
							StringBuilder.Append(" EXCLUDE GROUP");
							break;
						case SqlFrameClause.FrameExclusionKind.Ties:
							StringBuilder.Append(" EXCLUDE TIES");
							break;
						default:
							throw new InvalidOperationException($"Unexpected frame exclusion: {frame.Exclusion}");
					}
				}

				StringBuilder.Append(')');
			}

			void BuildOrderBy(List<SqlWindowOrderItem> orderBy)
			{
				StringBuilder.Append("ORDER BY ");
				for (var i = 0; i < orderBy.Count; i++)
				{
					if (i > 0)
						StringBuilder.Append(", ");

					var orderItem = orderBy[i];

					// NULLS positioning is a no-op for an expression that can't be null, or when the requested position
					// already matches the provider's natural null ordering for this direction — skip emulation and token.
					var hasNulls = orderItem.NullsPosition != Sql.NullsPosition.None
						&& orderItem.Expression.CanBeNullable(NullabilityContext)
						&& !QueryHelper.MatchesNaturalNullsPosition(SqlProviderFlags.DefaultNullsOrdering, orderItem.NullsPosition, orderItem.IsDescending);

					// Emulate NULLS positioning inside OVER (...)/WITHIN GROUP for providers without native support
					// by prepending a CASE sort key. OVER ordering has no select-list constraint, so this is safe here.
					if (hasNulls && !SqlProviderFlags.IsNullsOrderingSupported)
					{
						var nullsLast = orderItem.NullsPosition == Sql.NullsPosition.Last;
						BuildExpression(new SqlConditionExpression(
							new SqlPredicate.IsNull(orderItem.Expression, false),
							new SqlValue(nullsLast ? 1 : 0),
							new SqlValue(nullsLast ? 0 : 1)));
						StringBuilder.Append(", ");
					}

					BuildExpression(orderItem.Expression);
					if (orderItem.IsDescending)
						StringBuilder.Append(" DESC");

					if (hasNulls && SqlProviderFlags.IsNullsOrderingSupported)
					{
						StringBuilder.Append(" NULLS ");
						StringBuilder.Append(orderItem.NullsPosition == Sql.NullsPosition.First ? "FIRST" : "LAST");
					}
				}
			}
		}

		protected virtual void BuildSqlConditionExpression(SqlConditionExpression conditionExpression)
		{
			StringBuilder.Append("CASE").AppendLine();

			Indent++;

			AppendIndent().Append("WHEN ");

			var len = StringBuilder.Length;

			BuildPredicate(0, GetPrecedence(conditionExpression.Condition), conditionExpression.Condition);

			if (StringBuilder.Length - len > 50)
			{
				StringBuilder.AppendLine();
				AppendIndent().Append("\tTHEN ");
			}
			else
				StringBuilder.Append(" THEN ");

			BuildExpression(conditionExpression.TrueValue);
			StringBuilder.AppendLine();

			AppendIndent().Append("ELSE ");
			BuildExpression(conditionExpression.FalseValue);
			StringBuilder.AppendLine();

			Indent--;

			AppendIndent().Append("END");
		}

		protected void BuildSqlConditionExpressionAsFunction(string funcName, SqlConditionExpression conditionExpression)
		{
			StringBuilder
				.Append(funcName)
				.Append('(');

			BuildPredicate(0, GetPrecedence(conditionExpression.Condition), conditionExpression.Condition);

			StringBuilder.Append(", ");
			BuildExpression(conditionExpression.TrueValue);

			StringBuilder.Append(", ");
			BuildExpression(conditionExpression.FalseValue);

			StringBuilder.Append(')');
		}

		protected virtual void BuildSqlCaseExpression(SqlCaseExpression caseExpression)
		{
			StringBuilder.Append("CASE").AppendLine();

			Indent++;

			foreach (var caseItem in caseExpression.Cases)
			{
				AppendIndent().Append("WHEN ");

				var len = StringBuilder.Length;

				BuildPredicate(0, GetPrecedence(caseItem.Condition), caseItem.Condition);

				if (StringBuilder.Length - len > 50)
				{
					StringBuilder.AppendLine();
					AppendIndent().Append("\tTHEN ");
				}
				else
					StringBuilder.Append(" THEN ");

				BuildExpression(caseItem.ResultExpression);
				StringBuilder.AppendLine();
			}

			if (caseExpression.ElseExpression != null)
			{
				AppendIndent().Append("ELSE ");
				BuildExpression(caseExpression.ElseExpression);
				StringBuilder.AppendLine();
			}

			Indent--;

			AppendIndent().Append("END");
		}

		protected virtual void BuildAnchor(SqlAnchor anchor)
		{
			var addAlias = false;
			switch (anchor.AnchorKind)
			{
				case SqlAnchor.AnchorKindEnum.Deleted:
				{
					StringBuilder.Append(DeletedOutputTable)
						.Append('.');
					break;
				}
				case SqlAnchor.AnchorKindEnum.Inserted:
				{
					StringBuilder.Append(InsertedOutputTable)
						.Append('.');
					break;
				}
				case SqlAnchor.AnchorKindEnum.TableSource:
				{
					if (anchor.SqlExpression is not SqlFieldBase { NamedTable: { } fieldTable })
						throw new LinqToDBException("Cannot find Table or Column associated with expression");

					var ts = Statement.GetTableSource(fieldTable, out var noAlias);
					if (ts == null)
						throw new LinqToDBException("Cannot find Table Source for table.");

					var table = noAlias ? null : GetTableAlias(ts);

					if (table == null)
						StringBuilder.Append(GetPhysicalTableName(fieldTable, null, ignoreTableExpression: true));
					else
						Convert(StringBuilder, table, ConvertType.NameToQueryTableAlias);

					return;
				}
				case SqlAnchor.AnchorKindEnum.TableName:
				{
					if (anchor.SqlExpression is not SqlFieldBase { NamedTable: { } fieldTable })
						throw new LinqToDBException("Cannot find Table or Column associated with expression");

					BuildPhysicalTable(fieldTable, null);
					return;
				}
				case SqlAnchor.AnchorKindEnum.TableAsSelfColumn:
				{
					if (anchor.SqlExpression is not SqlFieldBase { NamedTable: { } fieldTable })
						throw new LinqToDBException("Cannot find Table or Column associated with expression");

					var table = FindTable(fieldTable);
					if (table == null)
						throw new LinqToDBException("Cannot find table.");

					BuildExpression(new SqlField(table, table.TableName.Name));

					return;
				}
				case SqlAnchor.AnchorKindEnum.TableAsSelfColumnOrField:
				{
					if (anchor.SqlExpression is not SqlFieldBase { NamedTable: { } fieldTable })
						throw new LinqToDBException("Cannot find Table or Column associated with expression");

					if (FindTable(fieldTable) is not { } table)
						throw new LinqToDBException("Cannot find table.");

					if (anchor.SqlExpression is SqlField sqlField
						&& (   (fieldTable is SqlTable    sqlTable && sqlField == sqlTable.All)
						    || (fieldTable is SqlCteTable cte      && sqlField == cte     .All)))
					{
						BuildExpression(new SqlField(table, table.TableName.Name));
					}
					else
					{
						BuildExpression(anchor.SqlExpression);
					}

					return;
				}
				default:
					throw new ArgumentOutOfRangeException(anchor.AnchorKind.ToString());
			}

			var saveDisableAlias = _disableAlias;
			_disableAlias = true;
			BuildExpression(anchor.SqlExpression, false, false, null, ref addAlias, false);

			_disableAlias = saveDisableAlias;

			ISqlNamedTable? FindTable(ISqlTableSource tableSource)
			{
				if (tableSource is ISqlNamedTable named)
					return named;

				var currentTable = tableSource;
				while (currentTable is SelectQuery { From.Tables.Count: 1 } sc)
				{
					currentTable = sc.From.Tables[0].Source;
					if (currentTable is ISqlNamedTable nested)
					{
						return nested;
					}
				}

				return null;
			}
		}

		protected virtual bool TryConvertParameterToSql(SqlParameterValue paramValue)
		{
			return MappingSchema.TryConvertToSql(StringBuilder, paramValue.DbDataType, DataOptions, paramValue.ProviderValue);
		}

		protected virtual void BuildParameter(SqlParameter parameter)
		{
			var newParm = RenderContext.AddParameter(parameter);
			Convert(StringBuilder, newParm.Name!, ConvertType.NameToQueryParameter);
		}

		void BuildFormatValues(string format, IReadOnlyList<ISqlExpression>? parameters, int precedence)
		{
			if (parameters == null || parameters.Count == 0)
				StringBuilder.Append(format);
			else
			{
				var values    = new object[parameters.Count];
				var positions = GetPlaceholderPositions(format, values.Length);

				for (var i = 0; i < values.Length; i++)
				{
					var value = parameters[i];

					values[i] = positions[i] switch
					{
						PlaceholderPosition.Cast     => WithStringBuilderBuildCastOperand(value),
						PlaceholderPosition.Argument => WithStringBuilderBuildExpression(Precedence.Unknown, value),
						_                            => WithStringBuilderBuildExpression(precedence, value),
					};
				}

				AppendTemplate(StringBuilder, format, values);
			}
		}

		/// <summary>
		/// Expands a template with rendered arguments. An argument that starts with a minus sign is separated from a minus
		/// sign written right before it: <c>a-{0}</c> with <c>-5</c> is <c>a- -5</c>, because <c>--</c> starts a comment.
		/// Quoted text is kept as written.
		/// </summary>
		static void AppendTemplate(StringBuilder sb, string format, object[] values)
		{
			if (Array.Exists(values, static v => StartsWithMinus(v)))
				format = SeparateMinusSigns(format, values);

			sb.AppendFormat(CultureInfo.InvariantCulture, format, values);
		}

		static bool StartsWithMinus(object? value) => value is string { Length: > 0 } text && text[0] == '-';

		static string SeparateMinusSigns(string format, object[] values)
		{
			using var sb = Pools.StringBuilder.Allocate();

			var quote    = '\0';
			var previous = '\0';

			for (var i = 0; i < format.Length; i++)
			{
				var c     = format[i];
				var start = i;

				if (IsEscapedBrace(format, i))
				{
					i++;
				}
				else if (c == '{')
				{
					var value = ReadPlaceholder(format, values.Length, ref i) is >= 0 and var index ? values[index] : null;

					if (quote == '\0' && previous == '-' && StartsWithMinus(value))
						sb.Value.Append(' ');

					// an empty argument leaves the text before it next to what follows
					c = value is string text ? (text.Length > 0 ? text[text.Length - 1] : previous) : '}';
				}
				else
				{
					TrackQuote(c, ref quote);
				}

				sb.Value.Append(format, start, Math.Min(i + 1, format.Length) - start);
				previous = c;
			}

			return sb.Value.ToString();
		}

		/// <summary>
		/// Keeps in <paramref name="quote"/> the character that closes the string literal or quoted identifier the scan is in,
		/// or <c>'\0'</c> outside of one.
		/// </summary>
		static void TrackQuote(char c, ref char quote)
		{
			if (quote == c)
				quote = '\0';
			else if (quote == '\0' && c is '\'' or '"')
				quote = c;
		}

		static bool IsEscapedBrace(string format, int position)
		{
			return format[position] is '{' or '}' && position + 1 < format.Length && format[position + 1] == format[position];
		}

		/// <summary>
		/// Reads the placeholder that starts at <paramref name="position"/> and moves it to the closing brace. Returns the
		/// argument index, or -1 for a malformed placeholder, which is left for <c>AppendFormat</c> to report.
		/// </summary>
		static int ReadPlaceholder(string format, int count, ref int position)
		{
			var index = 0;

			for (position++; position < format.Length && format[position] is >= '0' and <= '9'; position++)
				index = index * 10 + (format[position] - '0');

			while (position < format.Length && format[position] != '}')
				position++;

			return position < format.Length && (uint)index < (uint)count ? index : -1;
		}

		/// <summary>
		/// What the template text around a placeholder requires of its argument. The values are ordered: a placeholder
		/// that occurs more than once renders once, so its strictest occurrence decides.
		/// </summary>
		enum PlaceholderPosition
		{
			None,
			/// <summary>A complete item of a delimited list, <c>f({0}, {1})</c>: any argument renders bare.</summary>
			Argument,
			/// <summary>Anything else: the argument is an operand of the template's declared precedence.</summary>
			Operand,
			/// <summary>Under a postfix <c>::</c> cast.</summary>
			Cast,
		}

		static PlaceholderPosition[] GetPlaceholderPositions(string format, int count)
		{
			var positions = new PlaceholderPosition[count];
			var quote     = '\0';
			var previous  = '\0';

			for (var i = 0; i < format.Length; i++)
			{
				var c = format[i];

				if (IsEscapedBrace(format, i))
				{
					previous = c;
					i++;
					continue;
				}

				if (c == '{')
				{
					if (ReadPlaceholder(format, count, ref i) is >= 0 and var index)
					{
						var position = GetPlaceholderPosition(format, i + 1, quote == '\0' && previous is '(' or '[' or ',');

						if (position > positions[index])
							positions[index] = position;
					}

					previous = '}';
					continue;
				}

				TrackQuote(c, ref quote);

				if (!char.IsWhiteSpace(c))
					previous = c;
			}

			return positions;
		}

		static PlaceholderPosition GetPlaceholderPosition(string format, int next, bool startsItem)
		{
			if (string.CompareOrdinal(format, next, "::", 0, 2) == 0)
				return PlaceholderPosition.Cast;

			while (next < format.Length && char.IsWhiteSpace(format[next]))
				next++;

			return startsItem && next < format.Length && format[next] is ')' or ']' or ','
				? PlaceholderPosition.Argument
				: PlaceholderPosition.Operand;
		}

		/// <summary>
		/// Renders a template argument whose placeholder the template text puts under a postfix <c>::</c> cast, which
		/// binds tighter than any operator: everything but a primary operand is bracketed, a negative literal and a
		/// template included (a template may hide an operator, <c>{0} AT TIME ZONE 'UTC'</c>, declared primary).
		/// </summary>
		string WithStringBuilderBuildCastOperand(ISqlExpression expr)
		{
			using var sb = Pools.StringBuilder.Allocate();

			var current          = StringBuilder;
			var exposedPrefix    = _exposedPrefix;
			var templateArgument = _templateArgument;

			StringBuilder     = sb.Value;
			_templateArgument = false;

			if (UnwrapTransparent(expr) is SqlExpression or SqlFragment)
			{
				StringBuilder.Append('(');
				BuildExpression(expr);
				StringBuilder.Append(')');
			}
			else
				BuildExpression(Precedence.Primary, expr);

			StringBuilder     = current;
			_exposedPrefix    = exposedPrefix;
			_templateArgument = templateArgument;

			return sb.Value.ToString();
		}

		static (string format, ISqlExpression[] values) OrderFormatValues(string format, ISqlExpression[] values)
		{
			if (values.Length == 0)
				return (format, values);

			var ordered    = new List<ISqlExpression>(values.Length);
			var referenced = new bool[values.Length];

			var newFormat = QueryHelper.TransformExpressionIndexes(
				(values, ordered, referenced),
				format,
				static (context, idx) =>
				{
					if (idx < 0 || idx >= context.values.Length)
						return idx;

					context.referenced[idx] = true;
					context.ordered.Add(context.values[idx]);
					return context.ordered.Count - 1;
				});

			// an argument no {n} references can only be bound by a literal '?', which binds in argument order
			if (Array.IndexOf(referenced, false) >= 0)
				return (format, values);

			return (newFormat, ordered.ToArray());
		}

		static string IdentText(string text, int ident)
		{
			if (string.IsNullOrEmpty(text))
				return text;

			text = text.Replace("\r", "", StringComparison.Ordinal);

			var strArray = text.Split('\n');
			using var sb = Pools.StringBuilder.Allocate();

			for (var i = 0; i < strArray.Length; i++)
			{
				var s = strArray[i];
				sb.Value.Append('\t', ident).Append(s);
				if (i < strArray.Length - 1)
					sb.Value.AppendLine();
			}

			return sb.Value.ToString();
		}

		void BuildExpression(int parentPrecedence, ISqlExpression expr, string? alias, ref bool addAlias)
		{
			// a bare int parent is anonymous: no operator identity, so an equal-level operand is parenthesized
			BuildOperand(PrecedenceTable.ForClass(parentPrecedence), null, rightOperand: true, expr, alias, ref addAlias);
		}

		/// <summary>
		/// The lowest-binding prefix operator (unary or negative literal) exposed at the end of the last rendered
		/// operand, or <see langword="null"/>: a left operand that ends in one may need parentheses although its
		/// own level is higher than its parent's.
		/// </summary>
		SqlOperatorPrecedence? _exposedPrefix;

		void BuildOperand(SqlOperatorPrecedence parent, string? parentKey, bool rightOperand, ISqlExpression expr, bool bothSides = false)
		{
			var dummy = false;
			BuildOperand(parent, parentKey, rightOperand, expr, null, ref dummy, bothSides);
		}

		// bothSides: the operand sits between two operators of its parent (a middle item of a chain), so it is checked
		// as a right and as a left operand
		void BuildOperand(SqlOperatorPrecedence parent, string? parentKey, bool rightOperand, ISqlExpression expr, string? alias, ref bool addAlias, bool bothSides = false)
		{
			var (child, childKey) = ResolvePrecedence(expr);

			var len = StringBuilder.Length;

			// only the placeholder argument itself is a template argument, not the operands nested inside it
			var templateArgument = _templateArgument;
			_templateArgument    = false;

			if (SqlPrecedenceTable.NeedsParentheses(child, childKey, parent, parentKey, rightOperand)
				|| bothSides && SqlPrecedenceTable.NeedsParentheses(child, childKey, parent, parentKey, !rightOperand))
			{
				StringBuilder.Append('(');
				BuildExpression(expr, true, true, alias, ref addAlias);
				StringBuilder.Append(')');

				_exposedPrefix    = null;
				_templateArgument = templateArgument;
				return;
			}

			_exposedPrefix = null;

			BuildExpression(expr, true, true, alias, ref addAlias);

			_templateArgument = templateArgument;

			// only an operator chain can end in an exposed prefix; a function call or CASE closes its own arguments, a
			// concatenation rendered as CONCAT(...) included
			if (UnwrapTransparent(expr) is not (SqlBinaryExpression or SqlUnaryExpression or SqlConcatExpression)
				|| UnwrapTransparent(expr) is SqlConcatExpression && ConcatStyle == ConcatBuildStyle.Function)
			{
				_exposedPrefix = null;
			}

			// a literal states its shape only in the text it renders: a leading minus, an operator chain, a :: cast
			if (IsLiteral(expr))
			{
				var (literal, literalKey) = ClassifyLiteral(len, templateArgument);

				if (string.Equals(literalKey, SqlPrecedenceKeys.NegativeLiteral, StringComparison.Ordinal))
					_exposedPrefix = literal;

				if (literalKey != null
					&& (SqlPrecedenceTable.NeedsParentheses(literal, literalKey, parent, parentKey, rightOperand)
						|| bothSides && SqlPrecedenceTable.NeedsParentheses(literal, literalKey, parent, parentKey, !rightOperand)))
				{
					WrapRendered(len);
					return;
				}
			}

			// an anonymous parent (a predicate, a template placeholder) does not say what follows its operand
			if ((!rightOperand || bothSides || parentKey == null) && _exposedPrefix != null && PrecedenceTable.PrefixReaches(_exposedPrefix.Value, parent))
				WrapRendered(len);
		}

		void WrapRendered(int start)
		{
			StringBuilder.Insert(start, '(').Append(')');
			_exposedPrefix = null;
		}

		bool IsLiteral(ISqlExpression expr)
		{
			return UnwrapTransparent(expr) switch
			{
				SqlValue                                   => true,
				SqlParameter { IsQueryParameter: false }   => true,
				_                                          => false,
			};
		}

		/// <summary>
		/// Classifies the literal rendered from <paramref name="start"/> by its own text: a leading minus is a negative
		/// literal, a top-level <c>||</c> or <c>+</c> between two quoted or function segments a concatenation chain,
		/// a top-level <c>::</c> a postfix cast; anything else is primary (<see langword="null"/> key).
		/// </summary>
		(SqlOperatorPrecedence Precedence, string? Key) ClassifyLiteral(int start, bool templateArgument)
		{
			var sb = StringBuilder;

			if (start >= sb.Length)
				return (SqlOperatorPrecedence.Primary, null);

			if (sb[start] == '-')
			{
				return templateArgument
					? (SqlOperatorPrecedence.Primary, null)
					: (PrecedenceTable[SqlPrecedenceKeys.NegativeLiteral], SqlPrecedenceKeys.NegativeLiteral);
			}

			var inQuotes      = false;
			var depth         = 0;
			var prevSegment   = false;
			var hasConcat     = false;
			var hasCast       = false;

			for (var i = start; i < sb.Length; i++)
			{
				var c = sb[i];

				if (inQuotes)
				{
					if (c == '\\' && LiteralBackslashEscapes)
						i++;
					else if (c == '\'')
					{
						if (i + 1 < sb.Length && sb[i + 1] == '\'')
							i++;
						else
						{
							inQuotes    = false;
							prevSegment = true;
						}
					}

					continue;
				}

				switch (c)
				{
					case '\'': inQuotes = true; break;
					case '(' : depth++;         break;
					case ')' :
						depth--;
						if (depth == 0)
							prevSegment = true;
						break;
					case ':' when depth == 0 && i + 1 < sb.Length && sb[i + 1] == ':':
						hasCast = true;
						i++;
						break;
					case '|' when depth == 0 && prevSegment && i + 1 < sb.Length && sb[i + 1] == '|':
					case '+' when depth == 0 && prevSegment:
						hasConcat = true;
						break;
				}
			}

			if (hasConcat)
				return (PrecedenceTable[SqlPrecedenceKeys.Concatenation], SqlPrecedenceKeys.Concatenation);

			if (hasCast)
				return (PrecedenceTable[SqlPrecedenceKeys.Cast], SqlPrecedenceKeys.Cast);

			return (SqlOperatorPrecedence.Primary, null);
		}

		/// <summary>
		/// Whether this dialect's string literals escape a quote with a backslash (<c>'it\'s'</c>), which the literal
		/// classification must skip.
		/// </summary>
		protected virtual bool LiteralBackslashEscapes => false;

		static ISqlExpression UnwrapTransparent(ISqlExpression expr)
		{
			while (true)
			{
				switch (expr)
				{
					case SqlNullabilityExpression nullability:
						expr = nullability.SqlExpression;
						continue;
					case SqlInlinedBase inlined:
						expr = inlined.InlinedValue;
						continue;
					// a cast marker over an inlined value renders the bare literal (BuildSqlParameterCastExpression)
					case SqlParameterCastExpression { Parameter.IsQueryParameter: false } parameterCast:
						expr = parameterCast.Parameter;
						continue;
					case SqlExpression { Parameters.Length: 1 } e when string.Equals(e.Expr, "{0}", StringComparison.Ordinal):
						expr = e.Parameters[0];
						continue;
					case SqlFragment { Parameters.Length: 1 } f when string.Equals(f.Expr, "{0}", StringComparison.Ordinal):
						expr = f.Parameters[0];
						continue;
					default:
						return expr;
				}
			}
		}

		/// <summary>
		/// This dialect's operator precedence. Override to derive a dialect table from <see cref="SqlPrecedenceTable.Default"/>.
		/// </summary>
		protected virtual SqlPrecedenceTable PrecedenceTable => SqlPrecedenceTable.Default;

		/// <summary>
		/// Precedence of <paramref name="expr"/> as an operand, and its operator key (<see langword="null"/> for a node
		/// that is not an operator). Transparent wrappers are looked through; operators resolve through
		/// <see cref="PrecedenceTable"/>, every other node through <see cref="GetPrecedence(ISqlExpression)"/> read as a
		/// <see cref="Precedence"/> class.
		/// </summary>
		protected virtual (SqlOperatorPrecedence Precedence, string? Key) ResolvePrecedence(ISqlExpression expr)
		{
			expr = UnwrapTransparent(expr);

			switch (expr)
			{
				case SqlBinaryExpression binary:
					return (PrecedenceTable[binary.Operation], binary.Operation);

				case SqlUnaryExpression unary:
				{
					var key = UnaryKey(unary.Operation);
					return (PrecedenceTable[key], key);
				}

				case SqlConcatExpression:
					return ConcatStyle == ConcatBuildStyle.Function
						? (SqlOperatorPrecedence.Primary, null)
						: (PrecedenceTable[SqlPrecedenceKeys.Concatenation], SqlPrecedenceKeys.Concatenation);

				case SqlCastExpression:
				case SqlParameterCastExpression:
					return (PrecedenceTable[SqlPrecedenceKeys.Cast], SqlPrecedenceKeys.Cast);

				default:
					return (PrecedenceTable.ForClass(GetPrecedence(expr)), null);
			}
		}

		static string UnaryKey(SqlUnaryOperation operation) => operation switch
		{
			SqlUnaryOperation.Negation        => SqlPrecedenceKeys.Negation,
			SqlUnaryOperation.BitwiseNegation => SqlPrecedenceKeys.BitwiseNegation,
			_                                 => throw new LinqToDBException($"Unsupported unary operation {operation}"),
		};

		protected StringBuilder BuildExpression(ISqlExpression expr)
		{
			var dummy = false;
			return BuildExpression(expr, true, true, null, ref dummy);
		}

		public void BuildExpression(ISqlExpression expr, bool buildTableName, bool checkParentheses, bool throwExceptionIfTableNotFound = true)
		{
			var dummy = false;
			BuildExpression(expr, buildTableName, checkParentheses, null, ref dummy, throwExceptionIfTableNotFound);
		}

		/// <summary>
		/// Builds an operand of an operator of the <see cref="Precedence"/> class <paramref name="precedence"/> (any other
		/// value means the nearest constant) and adds parentheses when this dialect needs them there.
		/// </summary>
		protected void BuildExpression(int precedence, ISqlExpression expr)
		{
			var dummy = false;
			BuildExpression(precedence, expr, null, ref dummy);
		}

		protected virtual void BuildTypedExpression(DbDataType dataType, ISqlExpression value)
		{
			StringBuilder.Append("CAST(");
			// a sub-query needs brackets of its own here
			BuildExpression(value, true, false);
			StringBuilder.Append(" AS ");
			BuildDataType(dataType, false, value.CanBeNullable(NullabilityContext));
			StringBuilder.Append(')');
		}

		protected virtual void BuildSqlRow(SqlRowExpression expr, bool buildTableName, bool checkParentheses, bool throwExceptionIfTableNotFound)
		{
			StringBuilder.Append('(');
			foreach (var value in expr.Values)
			{
				BuildExpression(value, buildTableName, checkParentheses, throwExceptionIfTableNotFound);
				StringBuilder.Append(InlineComma);
			}

			StringBuilder.Length -= InlineComma.Length; // Note that SqlRow are never empty
			StringBuilder.Append(')');
		}

		protected object? BuildExpressionContext;

		void ISqlBuilder.BuildExpression(StringBuilder sb, ISqlExpression expr, bool buildTableName, object? context)
		{
			WithStringBuilder(sb, static ctx => ctx.this_.BuildExpression(ctx.expr, ctx.buildTableName, true), (this_: this, expr, buildTableName));
			BuildExpressionContext = null;
		}

		#endregion

		#region BuildValue

		protected virtual void BuildValue(DbDataType? dataType, object? value)
		{
			if (value is Sql.SqlID id)
				TryBuildSqlID(id);
			else
			{
				if (!MappingSchema.TryConvertToSql(StringBuilder, dataType, DataOptions, value))
				{
					if (dataType == null)
					{
						throw new LinqToDBException($"Cannot convert value of type {value?.GetType()} to SQL");
					}

					BuildParameter(new SqlParameter(dataType.Value, "value", value));
				}
			}
		}

		public virtual void BuildSqlValue(SqlValue value)
		{
			BuildValue(value.ValueType, value.Value);
		}

		#endregion

		#region BuildBinaryExpression

		protected virtual void BuildBinaryExpression(SqlBinaryExpression expr)
		{
			BuildBinaryExpression(expr.Operation, expr);
		}

		void BuildBinaryExpression(string op, SqlBinaryExpression expr)
		{
			if (string.Equals(expr.Operation, "*", StringComparison.Ordinal) && expr.Expr1 is SqlValue value)
			{
				if (value.Value is int i && i == -1)
				{
					// rendered as a prefix minus, so it groups and parenthesizes like one
					BuildPrefixOperand('-', SqlPrecedenceKeys.Negation, expr.Expr2);
					return;
				}
			}

			var (precedence, key) = ResolvePrecedence(expr);

			BuildInfixExpression(expr.Expr1, op, expr.Expr2, precedence, key);
		}

		/// <summary>
		/// Renders <c>left op right</c>, parenthesizing each operand against <paramref name="precedence"/> by its side.
		/// For a provider that renders a non-operator node (a function) as an infix operator.
		/// </summary>
		protected void BuildInfixExpression(ISqlExpression left, string op, ISqlExpression right, SqlOperatorPrecedence precedence, string? key)
		{
			BuildOperand(precedence, key, rightOperand: false, left);
			StringBuilder.Append(' ').Append(op).Append(' ');
			BuildOperand(precedence, key, rightOperand: true, right);
		}

		/// <summary>
		/// Renders <paramref name="opText"/> followed by <paramref name="operand"/>: the operand is parenthesized when it
		/// binds looser than the prefix operator or renders with a leading minus (<c>--</c> would start a comment).
		/// </summary>
		void BuildPrefixOperand(char opText, string key, ISqlExpression operand)
		{
			var precedence = PrecedenceTable[key];

			StringBuilder.Append(opText);

			var len = StringBuilder.Length;

			BuildOperand(precedence, key, rightOperand: true, operand);

			if (StringBuilder.Length > len && StringBuilder[len] == '-')
				WrapRendered(len);

			_exposedPrefix = precedence;
		}

		#endregion

		#region BuildSqlConcatExpression

		/// <summary>
		/// Built-in strategies for emitting a <see cref="SqlConcatExpression"/>. Providers select one
		/// via <see cref="ConcatStyle"/>; <see cref="BuildSqlConcatExpression"/> is overridden only
		/// when none of the three fits.
		/// </summary>
		protected enum ConcatBuildStyle
		{
			/// <summary><c>a + b + c</c> — SQL Server pre-2025, SqlCe, Access.</summary>
			Plus,
			/// <summary><c>a || b || c</c> — ANSI-SQL standard; PostgreSQL, Oracle, SQLite, DB2, Firebird, Informix, SAP HANA, DuckDB, Sybase ASE, SQL Server 2025+.</summary>
			Pipes,
			/// <summary><c>CONCAT(a, b, c)</c> — MySQL, ClickHouse.</summary>
			Function,
		}

		/// <summary>
		/// SQL-emit shape for <see cref="SqlConcatExpression"/>. Defaults to <see cref="ConcatBuildStyle.Plus"/>;
		/// override per provider.
		/// </summary>
		protected virtual ConcatBuildStyle ConcatStyle => ConcatBuildStyle.Plus;

		/// <summary>
		/// Function name used when <see cref="ConcatStyle"/> is <see cref="ConcatBuildStyle.Function"/>.
		/// Defaults to <c>CONCAT</c>; override e.g. for ClickHouse's lowercase <c>concat</c>.
		/// </summary>
		protected virtual string ConcatFunctionName => "CONCAT";

		protected virtual void BuildSqlConcatExpression(SqlConcatExpression element)
		{
			switch (ConcatStyle)
			{
				case ConcatBuildStyle.Plus:
					BuildSqlConcatOperatorChain(element, "+");
					break;
				case ConcatBuildStyle.Pipes:
					BuildSqlConcatOperatorChain(element, "||");
					break;
				case ConcatBuildStyle.Function:
					BuildSqlConcatFunctionCall(element);
					break;
				default:
					throw new InvalidOperationException($"Unknown {nameof(ConcatBuildStyle)}: {ConcatStyle}");
			}
		}

		void BuildSqlConcatOperatorChain(SqlConcatExpression element, string op)
		{
			var (precedence, key) = ResolvePrecedence(element);

			for (var i = 0; i < element.Expressions.Length; i++)
			{
				if (i > 0)
					StringBuilder.Append(' ').Append(op).Append(' ');
				BuildOperand(precedence, key, rightOperand: i > 0, element.Expressions[i], bothSides: i > 0 && i < element.Expressions.Length - 1);
			}
		}

		void BuildSqlConcatFunctionCall(SqlConcatExpression element)
		{
			StringBuilder.Append(ConcatFunctionName).Append('(');
			for (var i = 0; i < element.Expressions.Length; i++)
			{
				if (i > 0)
					StringBuilder.Append(InlineComma);
				BuildExpression(element.Expressions[i], true, i > 0);
			}

			StringBuilder.Append(')');
		}

		#endregion

		#region BuildUnaryExpression

		protected virtual void BuildUnaryExpression(SqlUnaryExpression expr)
		{
			BuildUnaryExpression(expr.Operation, expr);
		}

		void BuildUnaryExpression(SqlUnaryOperation op, SqlUnaryExpression expr)
		{
			var opText = op switch
			{
				SqlUnaryOperation.Negation        => '-',
				SqlUnaryOperation.BitwiseNegation => '~',
				_                                 => throw new LinqToDBException($"Unsupported unary operation {op}"),
			};

			BuildPrefixOperand(opText, UnaryKey(op), expr.Expr);
		}

		#endregion

		#region BuildFunction

		protected virtual void BuildFunction(SqlFunction func)
		{
			BuildFunction(func.Name, func.Parameters);
		}

		void BuildFunction(string name, ISqlExpression[] exprs)
		{
			StringBuilder.Append(name).Append('(');

			var first = true;

			foreach (var parameter in exprs)
			{
				if (!first)
					StringBuilder.Append(InlineComma);

				BuildExpression(parameter, true, !first);

				first = false;
			}

			StringBuilder.Append(')');
		}

		#endregion

		#region BuildDataType

		/// <summary>
		/// Appends an <see cref="SqlDataType"/>'s String to a provided <see cref="StringBuilder"/>
		/// </summary>
		/// <param name="sb"></param>
		/// <param name="dataType"></param>
		/// <returns>The stringbuilder with the type information appended.</returns>
		public StringBuilder BuildDataType(StringBuilder sb, DbDataType dataType)
		{
			WithStringBuilder(sb, static ctx =>
			{
				ctx.this_.BuildDataType(ctx.dataType, forCreateTable: false, canBeNull: false);
			}, (this_: this, dataType));
			return sb;
		}

		/// <param name="canBeNull">Type could store <c>NULL</c> values (could be used for column table type generation or for databases with explicit typee nullability like ClickHouse).</param>
		protected void BuildDataType(DbDataType type, bool forCreateTable, bool canBeNull)
		{
			if (!string.IsNullOrEmpty(type.DbType))
				StringBuilder.Append(type.DbType);
			else
			{
				var systemType = type.SystemType.FullName;
				if (type.DataType == DataType.Undefined)
					type = MappingSchema.GetDbDataType(type.SystemType);

				if (!string.IsNullOrEmpty(type.DbType))
				{
					StringBuilder.Append(type.DbType);
					return;
				}

				if (type.DataType == DataType.Undefined)
					// give some hint to user that it is expected situation and he need to fix something on his side
					throw new LinqToDBException($"Database column type cannot be determined automatically and must be specified explicitly for system type {systemType}");

				BuildDataTypeFromDataType(type, forCreateTable, canBeNull);
			}
		}

		/// <param name="type"></param>
		/// <param name="forCreateTable"></param>
		/// <param name="canBeNull">Type could store <c>NULL</c> values (could be used for column table type generation or for databases with explicit typee nullability like ClickHouse).</param>
		protected virtual void BuildDataTypeFromDataType(DbDataType type, bool forCreateTable, bool canBeNull)
		{
			switch (type.DataType)
			{
				case DataType.Double : StringBuilder.Append("Float");    return;
				case DataType.Single : StringBuilder.Append("Real");     return;
				case DataType.SByte  : StringBuilder.Append("TinyInt");  return;
				case DataType.UInt16 : StringBuilder.Append("Int");      return;
				case DataType.UInt32 : StringBuilder.Append("BigInt");   return;
				case DataType.UInt64 : StringBuilder.Append("Decimal");  return;
				case DataType.Byte   : StringBuilder.Append("TinyInt");  return;
				case DataType.Int16  : StringBuilder.Append("SmallInt"); return;
				case DataType.Int32  : StringBuilder.Append("Int");      return;
				case DataType.Int64  : StringBuilder.Append("BigInt");   return;
				case DataType.Boolean: StringBuilder.Append("Bit");      return;
				case DataType.Date   : StringBuilder.Append("Date");     return;
			}

			StringBuilder.Append(CultureInfo.InvariantCulture, $"{type.DataType}");

			if (type.Length > 0)
				StringBuilder.Append(CultureInfo.InvariantCulture, $"({type.Length})");

			if (type.Precision > 0)
			{
				if (type.Scale != null)
					StringBuilder.Append(CultureInfo.InvariantCulture, $"({type.Precision}{InlineComma}{type.Scale})");
				else
					StringBuilder.Append(CultureInfo.InvariantCulture, $"({type.Precision})");
			}
		}

		protected static DbDataType CorrectDecimalFacets(DbDataType dataType, decimal decValue, bool updateNullsOnly = false)
		{
			if (updateNullsOnly && dataType.Precision != null && dataType.Scale != null)
				return dataType;

			var (precision, scale) = DecimalHelper.GetFacets(decValue);

			return updateNullsOnly
				? dataType.WithPrecision(dataType.Precision ?? precision).WithScale(dataType.Scale ?? scale)
				: dataType.WithPrecision(precision).WithScale(scale);
		}

		#endregion

		#region GetPrecedence

		/// <summary>
		/// Declared precedence of a non-operator node, read as a <see cref="Precedence"/> class by
		/// <see cref="ResolvePrecedence"/>. Operator nodes resolve through <see cref="PrecedenceTable"/> instead.
		/// </summary>
		protected virtual int GetPrecedence(ISqlExpression expr)
		{
			return expr.Precedence;
		}

		/// <summary>
		/// Precedence of a predicate, read as a <see cref="Precedence"/> class.
		/// </summary>
		protected virtual int GetPrecedence(ISqlPredicate predicate)
		{
			return predicate.Precedence;
		}

		#endregion

		#region Comments

		protected virtual void BuildTag(SqlStatement statement)
		{
			if (statement.Tag != null)
				BuildSqlComment(StringBuilder, statement.Tag);
		}

		protected virtual StringBuilder BuildSqlComment(StringBuilder sb, SqlComment comment)
		{
			sb.Append("/* ");

			for (var i = 0; i < comment.Lines.Count; i++)
			{
				sb.Append(comment.Lines[i].Replace("/*", "", StringComparison.Ordinal).Replace("*/", "", StringComparison.Ordinal));
				if (i < comment.Lines.Count - 1)
					sb.AppendLine();
			}

			sb.AppendLine(" */");

			return sb;
		}

		#endregion

		#endregion

		#region Internal Types

		protected enum Step
		{
			WithClause,
			SelectClause,
			DeleteClause,
			AlterDeleteClause,
			UpdateClause,
			MergeUpdateClause,
			InsertClause,
			MergeInsertClause,
			FromClause,
			WhereClause,
			GroupByClause,
			HavingClause,
			OrderByClause,
			OffsetLimit,
			Tag,
			Output,
			QueryExtensions,
		}

		#endregion

		#region Alternative Builders

		protected static bool IsDateDataType(ISqlExpression expr, string dateName)
		{
			return expr.ElementType switch
			{
				QueryElementType.SqlDataType   => ((SqlDataType)expr).Type.DataType == DataType.Date,
				QueryElementType.SqlExpression => string.Equals(((SqlExpression)expr).Expr, dateName, StringComparison.Ordinal),
				_                              => false,
			};
		}

		protected static bool IsTimeDataType(ISqlExpression expr)
		{
			return expr.ElementType switch
			{
				QueryElementType.SqlDataType   => ((SqlDataType)expr).Type.DataType == DataType.Time,
				QueryElementType.SqlExpression => string.Equals(((SqlExpression)expr).Expr, "Time", StringComparison.Ordinal),
				_                              => false,
			};
		}

		#endregion

		#region Helpers

		protected SequenceNameAttribute? GetSequenceNameAttribute(SqlTable table, bool throwException)
		{
			var identityField = table.GetIdentityField();

			if (identityField == null)
				if (throwException)
					throw new LinqToDBException($"Identity field must be defined for '{table.NameForLogging}'.");
				else
					return null;

			if (table.ObjectType == null)
				if (throwException)
					throw new LinqToDBException($"Sequence name can not be retrieved for the '{table.NameForLogging}' table.");
				else
					return null;

			var attrs = table.SequenceAttributes;

			if (attrs.IsNullOrEmpty())
				if (throwException)
					throw new LinqToDBException($"Sequence name can not be retrieved for the '{table.NameForLogging}' table.");
				else
					return null;

			return attrs[0];
		}

		static bool Wrap(int precedence, int parentPrecedence)
		{
			return
				precedence == 0 ||
				/* maybe it will be no harm to put "<=" here? */
				precedence < parentPrecedence ||
				(precedence == parentPrecedence &&
					(parentPrecedence == Precedence.Subtraction ||
					 parentPrecedence == Precedence.Multiplicative ||
					 parentPrecedence == Precedence.LogicalNegation));
		}

		protected string? GetTableAlias(ISqlTableSource table)
		{
			switch (table.ElementType)
			{
				case QueryElementType.TableSource:
				{
					var ts      = (SqlTableSource)table;
					var tsAlias = AliasesContext.GetTableAlias(ts);
					var alias   = string.IsNullOrEmpty(tsAlias) ? GetTableAlias(ts.Source) : tsAlias;
					return alias is not ("$" or "$F") ? alias : null;
				}
				case QueryElementType.SqlTable:
				{
					var alias = ((SqlTable)table).Alias;
					return alias is not ("$" or "$F") ? alias : null;
				}
				case QueryElementType.SqlCteTable:
				{
					var alias = ((SqlCteTable)table).Alias;
					return alias is not ("$" or "$F") ? alias : null;
				}
				case QueryElementType.SqlRawSqlTable:
				{
					var noAlias = false;
					var ts = Statement.SelectQuery?.GetTableSource(table) ?? Statement.GetTableSource(table, out noAlias);

					if (ts != null)
					{
						if (noAlias)
							return null;
						return GetTableAlias(ts);
					}

					var alias = ((SqlTable)table).Alias;
					return alias is not ("$" or "$F") ? alias : null;
				}
				case QueryElementType.SqlTableLikeSource:
					return null;

				case QueryElementType.SqlDataModificationTable:
					throw new LinqToDBException(ErrorHelper.Error_OutputQuery_NotSupported);

				default:
					throw new InvalidOperationException($"Unexpected table type {table.ElementType}");
			}
		}

		protected virtual string GetPhysicalTableName(ISqlTableSource table, string? alias, bool ignoreTableExpression = false, string? defaultDatabaseName = null, bool withoutSuffix = false)
		{
			switch (table.ElementType)
			{
				case QueryElementType.SqlTable:
				{
					var tbl = (SqlTable)table;

					var tableName = tbl.TableName;
					if (tableName.Database == null && defaultDatabaseName != null)
						tableName = tableName with { Database = defaultDatabaseName };

					using var sb = Pools.StringBuilder.Allocate();

					BuildObjectName(sb.Value, tableName, tbl.SqlTableType == SqlTableType.Function ? ConvertType.NameToProcedure : ConvertType.NameToQueryTable, true, tbl.TableOptions, withoutSuffix: withoutSuffix);

					if (!ignoreTableExpression && tbl.SqlTableType == SqlTableType.Expression)
					{
						var values = new object[2 + (tbl.TableArguments?.Length ?? 0)];

						values[0] = sb.Value.ToString();

						if (alias != null)
							values[1] = ConvertInline(alias, ConvertType.NameToQueryTableAlias);
						else
							values[1] = "";

						for (var i = 2; i < values.Length; i++)
						{
							var value = tbl.TableArguments![i - 2];

							values[i] = WithStringBuilderBuildExpression(Precedence.Primary, value);
						}

						sb.Value.Length = 0;
						AppendTemplate(sb.Value, tbl.Expression!, values);
					}
					else if (tbl.SqlTableType == SqlTableType.Function)
					{
						sb.Value.Append('(');

						if (tbl.TableArguments != null && tbl.TableArguments.Length > 0)
						{
							var first = true;

							foreach (var arg in tbl.TableArguments)
							{
								if (!first)
									sb.Value.Append(InlineComma);

								WithStringBuilder(sb.Value, static ctx => ctx.this_.BuildExpression(ctx.arg, true, !ctx.first), (this_: this, arg, first));

								first = false;
							}
						}

						sb.Value.Append(')');
					}

					return sb.Value.ToString();
				}

				case QueryElementType.TableSource:
					return GetPhysicalTableName(((SqlTableSource)table).Source, alias, withoutSuffix: withoutSuffix);

				case QueryElementType.SqlCteTable:
					return BuildObjectName(new(), ((SqlCteTable)table).TableName, ConvertType.NameToCteName, true, TableOptions.NotSet, withoutSuffix: withoutSuffix).ToString();

				case QueryElementType.SqlRawSqlTable:
					return BuildObjectName(new(), ((SqlTable)table).TableName, ConvertType.NameToCteName, true, TableOptions.NotSet, withoutSuffix: withoutSuffix).ToString();

				case QueryElementType.SqlDataModificationTable:
					throw new LinqToDBException(ErrorHelper.Error_OutputQuery_NotSupported);

				case QueryElementType.SqlTableLikeSource:
					return ConvertInline(((SqlTableLikeSource)table).Name, ConvertType.NameToQueryTable);

				default:
					throw new InvalidOperationException($"Unexpected table type {table.ElementType}");
			}
		}

		protected StringBuilder AppendIndent()
		{
			if (Indent > 0)
				StringBuilder.Append('\t', Indent);

			return StringBuilder;
		}

		protected virtual bool IsReserved(string word)
		{
			return ReservedWords.IsReserved(word);
		}

		#endregion

		#region Common Helper methods

		protected ISqlExpression ConvertCaseToConditions(SqlCaseExpression caseExpression, int start)
		{
			if (start >= caseExpression.Cases.Count)
				return caseExpression.ElseExpression ?? new SqlValue(caseExpression.Type, null);

			return new SqlConditionExpression(caseExpression.Cases[start].Condition, caseExpression.Cases[start].ResultExpression, ConvertCaseToConditions(caseExpression, start + 1));
		}

		#endregion Common Helper methods

		#region ISqlProvider Members

		public virtual ISqlExpression? GetIdentityExpression(SqlTable table)
		{
			return null;
		}

		protected virtual void PrintParameterName(StringBuilder sb, DbParameter parameter)
		{
			if (!parameter.ParameterName.StartsWith('@'))
				sb.Append('@');
			sb.Append(parameter.ParameterName);
		}

		protected virtual string? GetTypeName(IDataContext dataContext, DbParameter parameter)
		{
			return null;
		}

		protected virtual string? GetUdtTypeName(IDataContext dataContext, DbParameter parameter)
		{
			return null;
		}

		protected virtual string? GetProviderTypeName(IDataContext dataContext, DbParameter parameter)
		{
			return parameter.DbType switch
			{
				DbType.AnsiString            => "VarChar",
				DbType.AnsiStringFixedLength => "Char",
				DbType.String                => "NVarChar",
				DbType.StringFixedLength     => "NChar",
				DbType.Decimal               => "Decimal",
				DbType.Binary                => "Binary",
				_                            => null,
			};
		}

		protected virtual void PrintParameterType(IDataContext dataContext, StringBuilder sb, DbParameter parameter)
		{
			var typeName = GetTypeName(dataContext, parameter);
			if (!string.IsNullOrEmpty(typeName))
				sb.Append(typeName).Append(" -- ");

			var udtTypeName = GetUdtTypeName(dataContext, parameter);
			if (!string.IsNullOrEmpty(udtTypeName))
				sb.Append(udtTypeName).Append(" -- ");

			var t1 = GetProviderTypeName(dataContext, parameter);
			var t2 = parameter.DbType.ToString();

			sb.Append(t1);

			if (t1 != null)
			{
				if (parameter.Size > 0)
				{
					if (t1.IndexOf('(', StringComparison.Ordinal) < 0)
						sb.Append(CultureInfo.InvariantCulture, $"({parameter.Size})");
				}
				else if (parameter.Precision > 0)
				{
					if (t1.IndexOf('(', StringComparison.Ordinal) < 0)
						sb.Append(CultureInfo.InvariantCulture, $"({parameter.Precision}{InlineComma}{parameter.Scale})");
				}
				else
				{
					switch (parameter.DbType)
					{
						case DbType.AnsiString:
						case DbType.AnsiStringFixedLength:
						case DbType.String:
						case DbType.StringFixedLength:
						{
							var value = parameter.Value as string;

							if (!string.IsNullOrEmpty(value))
								sb.Append(CultureInfo.InvariantCulture, $"({value!.Length})");

							break;
						}
						case DbType.Decimal:
						{
							var value = parameter.Value;

							if (value is decimal dec)
							{
								var d = new SqlDecimal(dec);
								sb.Append(CultureInfo.InvariantCulture, $"({d.Precision}{InlineComma}{d.Scale})");
							}

							break;
						}
						case DbType.Binary:
						{
							if (parameter.Value is byte[] value)
								sb.Append(CultureInfo.InvariantCulture, $"({value.Length})");

							break;
						}
					}
				}
			}

			if (!string.Equals(t1, t2, StringComparison.Ordinal))
				sb.Append(" -- ").Append(t2);
		}

		public virtual StringBuilder PrintParameters(IDataContext dataContext, StringBuilder sb, IEnumerable<DbParameter>? parameters)
		{
			if (parameters != null)
			{
				foreach (var p in parameters)
				{
					sb.Append("DECLARE ");
					PrintParameterName(sb, p);
					sb.Append(' ');
					PrintParameterType(dataContext, sb, p);
					sb.AppendLine();

					sb.Append("SET     ");
					PrintParameterName(sb, p);
					sb.Append(" = ");
					var trimmed = PrintParameterValue(sb, p.Value);
					sb.AppendLine();
					if (trimmed)
						sb.AppendLine("-- value above truncated for logging");
				}

				sb.AppendLine();
			}

			return sb;
		}

		protected virtual bool PrintParameterValue(StringBuilder sb, object? value)
		{
			var maxBinaryLogging = LinqToDB.Common.Configuration.MaxBinaryParameterLengthLogging;
			var maxStringLogging = LinqToDB.Common.Configuration.MaxStringParameterLengthLogging;

			if (value is byte[] bytes &&
				maxBinaryLogging >= 0 &&
				bytes.Length > maxBinaryLogging &&
				MappingSchema.ValueToSqlConverter.CanConvert(typeof(byte[])))
			{
				var trimmed = new byte[maxBinaryLogging];
				Array.Copy(bytes, 0, trimmed, 0, maxBinaryLogging);
				MappingSchema.ValueToSqlConverter.TryConvert(sb, MappingSchema, DataOptions, trimmed);
				return true;
			}
			else if (value is Binary binaryData &&
					 maxBinaryLogging >= 0 &&
					 binaryData.Length > maxBinaryLogging &&
					 MappingSchema.ValueToSqlConverter.CanConvert(typeof(Binary)))
			{
				//We aren't going to create a new Binary here,
				//since ValueToSql always just .ToArray() anyway
				var trimmed = new byte[maxBinaryLogging];
				Array.Copy(binaryData.ToArray(), 0, trimmed, 0, maxBinaryLogging);
				MappingSchema.TryConvertToSql(sb, null, DataOptions, trimmed);
				MappingSchema.ValueToSqlConverter.TryConvert(sb, MappingSchema, DataOptions, trimmed);
				return true;
			}
			else if (value is string s &&
					 maxStringLogging >= 0 &&
					 s.Length > maxStringLogging &&
					 MappingSchema.ValueToSqlConverter.CanConvert(typeof(string)))
			{
				var trimmed = s.Substring(0, maxStringLogging);
				MappingSchema.TryConvertToSql(sb, null, DataOptions, trimmed);
				return true;
			}
			else if (!MappingSchema.TryConvertToSql(sb, null, DataOptions, value))
				return FormatParameterValue(sb, value);

			return false;
		}

		// for values without literal support from provider we should generate debug string using fixed format
		// to avoid deviations on different locales or locale settings
		private bool FormatParameterValue(StringBuilder sb, object? value)
		{
			if (value is DateTime dt)
			{
				// ISO8601 format (with Kind-specific offset part)
				sb
					.Append('\'')
					.Append(dt.ToString("o", DateTimeFormatInfo.InvariantInfo))
					.Append('\'');
			}
			else if (value is DateTimeOffset dto)
			{
				// ISO8601 format with offset
				sb
					.Append('\'')
					.Append(dto.ToString("o", DateTimeFormatInfo.InvariantInfo))
					.Append('\'');
			}
			else if (value is IEnumerable collection)
			{
				var limit   = LinqToDB.Common.Configuration.MaxArrayParameterLengthLogging >= 0 ? LinqToDB.Common.Configuration.MaxArrayParameterLengthLogging : int.MaxValue;
				var trimmed = false;
				var pos     = 0;

				sb.Append('{');
				foreach (var item in collection)
				{
					pos++;
					if (pos > limit)
					{
						trimmed = true;
						break;
					}

					if (pos > 1)
						sb.Append(',');

					trimmed = PrintParameterValue(sb, item) || trimmed;
				}

				sb.Append('}');

				return trimmed;
			}
			else
				sb.Append(CultureInfo.InvariantCulture, $"{value}");

			return false;
		}

		public string ApplyQueryHints(string sqlText, IReadOnlyCollection<string> queryHints)
		{
			using var sb = Pools.StringBuilder.Allocate();

			foreach (var hint in queryHints)
				if (hint.StartsWith("**", StringComparison.Ordinal))
					sb.Value.Append(hint, 2, hint.Length - 2).AppendLine();

			sb.Value.Append(sqlText);

			foreach (var hint in queryHints)
				if (!hint.StartsWith("**", StringComparison.Ordinal))
					sb.Value.AppendLine(hint);

			return sb.Value.ToString();
		}

		public virtual string GetReserveSequenceValuesSql(int count, string sequenceName)
		{
			throw new NotSupportedException();
		}

		public virtual string GetMaxValueSql(EntityDescriptor entity, ColumnDescriptor column)
		{
			using var sb = Pools.StringBuilder.Allocate();
			sb.Value.Append("SELECT Max(");

			Convert(sb.Value, column.ColumnName, ConvertType.NameToQueryField)
				.Append(") FROM ");

			return BuildObjectName(sb.Value, entity.Name, ConvertType.NameToQueryTable, true, entity.TableOptions).ToString();
		}

		public virtual string Name => field ??= GetType().Name.Replace("SqlBuilder", "", StringComparison.Ordinal);

		#endregion

		#region Aliases

		HashSet<string>? _aliases;

		public void RemoveAlias(string alias)
		{
			_aliases?.Remove(alias);
		}

		string GetAlias(string desiredAlias, string defaultAlias)
		{
			_aliases ??= AliasesContext.GetUsedTableAliases();

			var alias = desiredAlias;

			if (string.IsNullOrEmpty(desiredAlias) || desiredAlias.Length > 25)
			{
				desiredAlias = defaultAlias;
				alias        = defaultAlias + "1";
			}

			for (var i = 1; ; i++)
			{
				if (!_aliases.Contains(alias) && !IsReserved(alias))
				{
					_aliases.Add(alias);
					break;
				}

				alias = string.Create(CultureInfo.InvariantCulture, $"{desiredAlias}{i}");
			}

			return alias;
		}

		public string[] GetTempAliases(int n, string defaultAlias)
		{
			var aliases = new string[n];

			for (var i = 0; i < aliases.Length; i++)
				aliases[i] = GetAlias(defaultAlias, defaultAlias);

			foreach (var t in aliases)
				RemoveAlias(t);

			return aliases;
		}

		#endregion

		#region BuildSub/QueryExtensions

		protected virtual void BuildSubQueryExtensions(SqlStatement statement)
		{
		}

		protected virtual void BuildQueryExtensions(SqlStatement statement)
		{
		}

		#endregion

		#region TableID

		public Dictionary<string,TableIDInfo>? TableIDs  { get; set; }
		public string?                         TablePath { get; set; }
		public string?                         QueryName { get; set; }

		public string BuildSqlID(Sql.SqlID id)
		{
			if ((TableIDs?.TryGetValue(id.ID, out var path)) != true)
				throw new InvalidOperationException($"Table ID '{id.ID}' is not defined.");

			return id.Type switch
			{
				Sql.SqlIDType.TableAlias => path!.TableAlias,
				Sql.SqlIDType.TableName => path!.TableName,
				Sql.SqlIDType.TableSpec => path!.TableSpec,
				_ => throw new InvalidOperationException($"Unknown SqlID Type '{id.Type}'."),
			};
		}

		int  _testReplaceNumber;

		void TryBuildSqlID(Sql.SqlID id)
		{
			if (TableIDs?.ContainsKey(id.ID) == true)
			{
				StringBuilder.Append(BuildSqlID(id));
			}
			else
			{
				var testToReplace = string.Create(CultureInfo.InvariantCulture, $"$$${++_testReplaceNumber}$$$");

				StringBuilder.Append(testToReplace);

				(_finalBuilders ??= new(1)).Add(() => StringBuilder.Replace(testToReplace, BuildSqlID(id)));
			}
		}

		#endregion
	}
}
