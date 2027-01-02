using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.Serialization;

using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.SqlProvider
{
	// why we need data contract attributes on each property with explicit order:
	// https://github.com/protobuf-net/protobuf-net.Grpc/issues/176
	// TLDR: we cannot rely on field ordering being the same on both sides of the channel
	// as reflection API doesn't provide such promises
	[DataContract]
	public sealed class SqlProviderFlags
	{
		/// <summary>
		/// Flags for use by external providers.
		/// </summary>
		[DataMember(Order = 1)]
		public HashSet<string> CustomFlags { get; set; } = new HashSet<string>(StringComparer.Ordinal);

		/// <summary>
		/// Indicates that provider (not database!) uses positional parameters instead of named parameters (parameter values assigned in order they appear in query, not by parameter name).
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="false"/>.
		/// </summary>
		[DataMember(Order =  2)]
		public bool        IsParameterOrderDependent      { get; set; }

		/// <summary>
		/// Indicates that TAKE/TOP/LIMIT could accept parameter.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order =  3)]
		public bool        AcceptsTakeAsParameter         { get; set; }
		/// <summary>
		/// Indicates that TAKE/LIMIT could accept parameter only if also SKIP/OFFSET specified.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="false"/>.
		/// </summary>
		[DataMember(Order =  4)]
		public bool        AcceptsTakeAsParameterIfSkip   { get; set; }
		/// <summary>
		/// Indicates support for SKIP/OFFSET paging clause (parameter) without TAKE clause.
		/// Provider could set this flag even if database not support it if emulates missing functionality.
		/// E.g. : <c>TAKE [MAX_ALLOWED_VALUE] SKIP skip_value </c>
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order =  5)]
		public bool        IsSkipSupported                { get; set; }
		/// <summary>
		/// Indicates support for SKIP/OFFSET paging clause (parameter) only if also TAKE/LIMIT specified.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="false"/>.
		/// </summary>
		[DataMember(Order =  6)]
		public bool        IsSkipSupportedIfTake          { get; set; }
		/// <summary>
		/// Indicates supported TAKE/LIMIT hints.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="null"/> (none).
		/// </summary>
		[DataMember(Order =  7)]
		public TakeHints?  TakeHintsSupported              { get; set; }
		/// <summary>
		/// Indicates support for paging clause in subquery.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order =  8)]
		public bool        IsSubQueryTakeSupported        { get; set; }

		/// <summary>
		/// Indicates support for paging clause in derived table.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order =  9)]
		public bool IsDerivedTableTakeSupported { get; set; }

		/// <summary>
		/// Indicates that provider has issue with any JOIN to subquery which has TOP statement.
		/// Default <see langword="false"/>.
		/// </summary>
		/// <remarks>Currently use as workaround over Sybase bug.</remarks>
		[DataMember(Order = 10)]
		public bool IsJoinDerivedTableWithTakeInvalid { get; set; }

		/// <summary>
		/// Indicates support for paging clause in correlated subquery.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 11)]
		public bool IsCorrelatedSubQueryTakeSupported { get; set; }

		/// <summary>
		/// Indicates that provider supports JOIN without condition ON 1=1.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 12)]
		public bool IsSupportsJoinWithoutCondition { get; set; }

		/// <summary>
		/// Indicates support for skip clause in column expression subquery.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 13)]
		public bool        IsSubQuerySkipSupported        { get; set; }

		/// <summary>
		/// Indicates support for scalar subquery in select list.
		/// E.g. <c>SELECT (SELECT TOP 1 value FROM some_table) AS MyColumn, ...</c>
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 14)]
		public bool        IsSubQueryColumnSupported      { get; set; }
		/// <summary>
		/// Indicates support of <c>ORDER BY</c> clause in sub-queries.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 15)]
		public bool        IsSubQueryOrderBySupported     { get; set; }

		/// <summary>
		/// Indicates support of <c>ORDER BY</c> clause in UNION ALL.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 16)]
		public bool IsUnionAllOrderBySupported { get; set; }

		/// <summary>
		/// Indicates that database supports count subquery as scalar in column.
		/// <code>SELECT (SELECT COUNT(*) FROM some_table) FROM ...</code>
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 17)]
		public bool        IsCountSubQuerySupported       { get; set; }

		/// <summary>
		/// Indicates support for OUTER/CROSS APPLY.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 19)]
		public bool        IsApplyJoinSupported           { get; set; }
		/// <summary>
		/// Indicates support for CROSS APPLY supports condition LATERAL JOIN for example.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 20)]
		public bool IsCrossApplyJoinSupportsCondition { get; set; }
		/// <summary>
		/// Indicates support for OUTER APPLY supports condition LATERAL JOIN for example.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 21)]
		public bool IsOuterApplyJoinSupportsCondition { get; set; }
		/// <summary>
		/// Indicates support for single-query insert-or-update operation support.
		/// Otherwise two separate queries used to emulate operation (update, then insert if nothing found to update).
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 22)]
		public bool        IsInsertOrUpdateSupported      { get; set; }
		/// <summary>
		/// Indicates that provider could share parameter between statements in multi-statement batch.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 23)]
		public bool        CanCombineParameters           { get; set; }
		/// <summary>
		/// Specifies limit of number of values in single <c>IN</c> predicate without splitting it into several IN's.
		/// Default (set by <see cref="DataProviderBase"/>): <c>int.MaxValue</c> (basically means there is no limit).
		/// </summary>
		[DataMember(Order = 24)]
		public int         MaxInListValuesCount           { get; set; }

		/// <summary>
		/// If <see langword="true"/>, removed record fields in OUTPUT clause of DELETE statement should be referenced using
		/// table with special name (e.g. DELETED or OLD). Otherwise fields should be referenced using target table.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 25)]
		public bool        OutputDeleteUseSpecialTable    { get; set; }
		/// <summary>
		/// If <see langword="true"/>, added record fields in OUTPUT clause of INSERT statement should be referenced using
		/// table with special name (e.g. INSERTED or NEW). Otherwise fields should be referenced using target table.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 26)]
		public bool        OutputInsertUseSpecialTable    { get; set; }
		/// <summary>
		/// If <see langword="true"/>, OUTPUT clause supports both OLD and NEW data in UPDATE statement using tables with special names.
		/// Otherwise only current record fields (after update) available using target table.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 27)]
		public bool        OutputUpdateUseSpecialTables   { get; set; }
		/// <summary>
		/// If <see langword="true"/>, OUTPUT clause supports both OLD and NEW data in MERGE statement using tables with special names.
		/// Otherwise only current record fields (after all changes) available using target table.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 28)]
		public bool        OutputMergeUseSpecialTables    { get; set; }

		/// <summary>
		/// Indicates support for CROSS JOIN.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 29)]
		public bool        IsCrossJoinSupported              { get; set; }

		/// <summary>
		/// Indicates support of CTE expressions.
		/// If provider does not support CTE, unsuported exception will be thrown when using CTE.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 30)]
		public bool IsCommonTableExpressionsSupported     { get; set; }

		/// <summary>
		/// Provider treats empty string as <see langword="null"/> in queries.
		/// It is specific behaviour only for Oracle.
		/// Default <see langword="false"/>
		/// </summary>
		[DataMember(Order = 31)]
		public bool DoesProviderTreatsEmptyStringAsNull { get; set; }

		/// <summary>
		/// Provider supports EXCEPT ALL, INTERSECT ALL set operators. Otherwise they will be emulated.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 32)]
		public bool IsAllSetOperationsSupported           { get; set; }

		/// <summary>
		/// Provider supports EXCEPT, INTERSECT set operators. Otherwise it will be emulated.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 33)]
		public bool IsDistinctSetOperationsSupported      { get; set; }

		/// <summary>
		/// Provider supports aggregated expression with Outer reference
		/// <code>
		/// SELECT
		/// (
		///		SELECT SUM(inner.FieldX + outer.FieldOuter)
		///		FROM table2 inner
		/// ) AS Sum_Column
		/// FROM table1 outer
		///</code>
		/// Otherwise aggeragated expression will be wrapped in subquery and aggregate function will be applied to subquery column.
		/// <code>
		/// SELECT
		/// (
		///		SELECT
		///			SUM(sub.Column)
		///		FROM
		///			(
		///				SELECT inner.FieldX + outer.FieldOuter AS Column
		///				FROM table2 inner
		///			) sub
		/// ) AS Sum_Column
		/// FROM table1 outer
		///</code>
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 34)]
		public bool AcceptsOuterExpressionInAggregate { get; set; }

		/// <summary>
		/// Indicates support for following UPDATE syntax:
		/// <code>
		/// UPDATE A
		/// SET ...
		/// FROM B
		/// </code>
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 35)]
		public bool IsUpdateFromSupported             { get; set; }

		/// <summary>
		/// Provider supports Naming Query Blocks
		/// <code>
		/// QB_NAME(qb)
		/// </code>
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 36)]
		public bool IsNamingQueryBlockSupported       { get; set; }

		/// <summary>
		/// Indicates that provider supports window functions.
		/// Default value: <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 37)]
		public bool IsWindowFunctionsSupported { get; set; }

		/// <summary>
		/// Used when there is query which needs several additional database requests for completing query (e.g. eager load or client-side GroupBy).
		/// Default (set by <see cref="DataProviderBase"/>): <see cref="IsolationLevel.RepeatableRead"/>.
		/// </summary>
		[DataMember(Order = 38)]
		public IsolationLevel DefaultMultiQueryIsolationLevel { get; set; }

		/// <summary>
		/// Provider support Row Constructor `(1, 2, 3)` in various positions (flags)
		/// Default (set by <see cref="DataProviderBase"/>): <see cref="RowFeature.None"/>.
		/// </summary>
		[DataMember(Order = 39), DefaultValue(RowFeature.None)]
		public RowFeature RowConstructorSupport { get; set; }

		/// <summary>
		/// Default value: <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 40)]
		public bool IsExistsPreferableForContains   { get; set; }

		/// <summary>
		/// Provider supports ROW_NUMBER OVER () without ORDER BY
		/// Default value: <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 41), DefaultValue(true)]
		public bool IsRowNumberWithoutOrderBySupported { get; set; } = true;

		/// <summary>
		/// Provider supports condition in subquery which references parent table
		/// Default value: <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 42), DefaultValue(true)]
		public bool IsSubqueryWithParentReferenceInJoinConditionSupported { get; set; } = true;

		/// <summary>
		/// Provider supports column subqueries which references outer scope when nesting is more than 1
		/// </summary>
		/// <remarks>
		/// Used only for Oracle 11. linq2db emulates Take(n) via 'ROWNUM' and it causes additional nesting.
		/// Default value: <see langword="true"/>.
		/// </remarks>
		[DataMember(Order = 43), DefaultValue(true)]
		public bool IsColumnSubqueryWithParentReferenceAndTakeSupported { get; set; } = true;

		/// <summary>
		/// Workaround for an Oracle 11 bug: when set to <see langword="true"/>, the validator rejects
		/// column-position scalar subqueries whose body contains an <c>IS NOT NULL</c> predicate
		/// resolving against a parent (outer) source, forcing the optimizer to pick a different shape
		/// (or fail upstream with a clearer error) instead of emitting SQL the server mishandles.
		/// The check is gated on being inside a SELECT-projection column expression — IS NOT NULL in
		/// WHERE / ON / HAVING positions is unaffected.
		/// Default value: <see langword="false"/>.
		/// </summary>
		/// <remarks>
		/// Set to <see langword="true"/> only for Oracle 11, where deep correlation through column-position
		/// scalar subqueries (UNION ALL, derived tables, IS NOT NULL projections) leaks alias scope and the
		/// server raises ORA-00904 at runtime. Oracle 12+ resolves these references correctly. The flag's
		/// "should not contain" naming reflects its role as a provider-bug constraint, not a feature toggle.
		/// See AssociationTests.NestedAssociationFirstOrDefaultWithNullCheck test.
		/// </remarks>
		[DataMember(Order = 44), DefaultValue(false)]
		public bool IsColumnSubqueryShouldNotContainParentIsNotNull { get; set; }

		/// <summary>
		/// Provider supports INNER JOIN with condition inside Recursive CTE, currently not supported only by DB2
		/// Default value: <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 45), DefaultValue(true)]
		public bool IsRecursiveCTEJoinWithConditionSupported { get; set; } = true;

		/// <summary>
		/// Provider supports INNER JOIN inside OUTER JOIN. For example:
		/// <code>
		/// LEFT JOIN table1 ON ...
		///	   INNER JOIN query ON ...
		/// </code>
		///
		/// Otherwise the following query will be left:
		/// <code>
		/// LEFT JOIN (
		///	   SELECT ...
		///	   FROM table1
		///	   INNER JOIN query ON ...
		/// )
		/// </code>
		/// Default: <see langword="true"/>.
		/// <remarks>
		/// Currently not supported only by Access.
		/// </remarks>
		/// </summary>
		[DataMember(Order = 46), DefaultValue(true)]
		public bool IsOuterJoinSupportsInnerJoin { get; set; } = true;

		/// <summary>
		/// Indicates that provider supports JOINS in FROM clause which have several tables
		/// <code>
		/// SELECT ...
		/// FROM table1
		///	   INNER JOIN query ON ...
		///    , table2
		/// </code>
		/// Otherwise the following query will be generated:
		/// <code>
		/// SELECT ...
		/// FROM (
		///		SELECT ...
		///		FROM table1, table2
		/// ) S
		///	   INNER JOIN query ON ... ,
		/// FROM table2
		/// </code>
		/// Default: <see langword="true"/>.
		/// <remarks>
		/// Currently not supported only by Access.
		/// </remarks>
		/// </summary>
		[DataMember(Order = 47), DefaultValue(true)]
		public bool IsMultiTablesSupportsJoins { get; set; } = true;

		/// <summary>
		/// Indicates that top level CTE query supports ORDER BY.
		/// Default value: <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 48), DefaultValue(true)]
		public bool IsCTESupportsOrdering { get; set; } = true;

		/// <summary>
		/// Indicates that provider has bug in LEFT join translator.
		/// In the following example <b>can_be_null</b> is always not null, which is wrong.
		/// <code>
		/// SELECT
		///		can_be_null
		/// FROM Some
		/// LEFT JOIN 1 as can_be_null, * FROM Other
		///		ON ...
		/// </code>
		/// As workaround translator is trying to check for nullability all projected fields.
		/// Default value: <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 49)]
		public bool IsAccessBuggyLeftJoinConstantNullability { get; set; }

		/// <summary>
		/// Indicates that provider supports direct comparison of predicates.
		/// Default value: <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 50)]
		public bool SupportsPredicatesComparison { get; set; }

		/// <summary>
		/// Indicates that boolean type could be used as predicate without additional conversions.
		/// Default value: <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 51), DefaultValue(true)]
		public bool SupportsBooleanType { get; set; } = true;

		/// <summary>
		/// Indicates that provider accepts a predicate directly as a value operand of an aggregate or window
		/// function — as a function argument (<c>COUNT(x = 1)</c>) or as an <c>OVER (PARTITION BY ...)</c> key.
		/// This is narrower than <see cref="SupportsBooleanType"/>: a provider may have a usable boolean type,
		/// and accept a predicate as a value in the select list, <c>GROUP BY</c> and <c>ORDER BY</c>, yet still
		/// reject it in these positions (Informix). When <see langword="false"/>, such a predicate is folded into
		/// a <c>CASE</c> expression. It does not affect window <c>ORDER BY</c> / <c>WITHIN GROUP</c> / <c>KEEP</c>
		/// keys, which follow <see cref="SupportsBooleanType"/> only.
		/// Default value: <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 79), DefaultValue(true)]
		public bool SupportsPredicateInFunctionValuePosition { get; set; } = true;

		/// <summary>
		/// Provider supports nested joins
		/// <code>
		/// A JOIN (B JOIN C ON ?) ON ?
		/// </code>
		/// otherwise nested join replaced with sub-query
		/// <code>
		/// A JOIN (SELECT ? FROM B JOIN C ON ?) ON ?
		/// </code>.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 52), DefaultValue(true)]
		public bool IsNestedJoinsSupported { get; set; } = true;

		/// <summary>
		/// Provider supports SUM/AVG/MIN/MAX(DISTINCT column) function. Otherwise, it will be emulated.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 53)]
		public bool IsDerivedTableOrderBySupported { get; set; }

		/// <summary>
		/// Provider supports TAKE limit for UPDATE query.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 54)]
		public bool IsUpdateTakeSupported { get; set; }

		/// <summary>
		/// Provider supports SKIP+TAKE limit for UPDATE query.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 55)]
		public bool IsUpdateSkipTakeSupported { get; set; }

		/// <summary>
		/// Provider supports correlated subqueris, which can be easily converted to JOIN.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="false"/>.
		/// </summary>
		/// <remarks>
		/// Applied only to ClickHouse provider.
		/// </remarks>
		[DataMember(Order = 56)]
		public bool IsSupportedSimpleCorrelatedSubqueries { get; set; }

		/// <summary>
		/// Provider supports correlated subqueris, but limited how deep in subquery outer reference
		/// Default <see langword="null"/>. If this value is <c>0</c>c>, provider do not support correlated subqueries
		/// </summary>
		[DataMember(Order = 57)]
		public int? SupportedCorrelatedSubqueriesLevel { get; set; }

		/// <summary>
		/// Gets or sets a value indicating whether the calculation of deep level includes aggregation queries.
		/// Works in conjunction with <see cref="SupportedCorrelatedSubqueriesLevel"/>.
		/// </summary>
		[DataMember(Order = 58)]
		public bool CalculateSupportedCorrelatedLevelWithAggregateQueries { get; set; }

		/// <summary>
		/// Provider supports correlated DISTINCT FROM directly or through db-specific operator/method (e.g. DECODE, IS, &lt;=&gt;).
		/// This doesn't include emulation using INTERSECT.
		/// Default <see langword="false"/>
		/// </summary>
		[DataMember(Order = 59)]
		public bool IsDistinctFromSupported { get; set; }

		/// <summary>
		/// Provider supports Aggregate function in ORDER BY.
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		/// <remarks>
		/// Applied only to SqlCe provider.
		/// </remarks>
		[DataMember(Order = 60)]
		public bool IsOrderByAggregateFunctionSupported { get; set; }

		/// <summary>
		/// Provider supports aggregation subquery in ORDER BY Clause.
		/// Default: <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 61), DefaultValue(true)]
		public bool IsOrderByAggregateSubquerySupported { get; set; } = true;

		/// <summary>
		/// Provider supports subquery in ORDER BY Clause.
		/// 
		/// </summary>
		[DataMember(Order = 62), DefaultValue(true)]
		public bool IsOrderBySubQuerySupported { get; set; } = true;

		/// <summary>
		/// When disabled, an AND-joined ON clause has each predicate that is not a plain equality of two non-literal
		/// expressions moved out of ON: for an INNER JOIN it goes to WHERE; for a LEFT JOIN one that does not depend on
		/// the outer side is pushed into a derived table wrapping the joined source, unless the joined side has a nested
		/// RIGHT/FULL join or the predicate reads a nested join's table. Any other LEFT JOIN predicate stays in ON, where
		/// the provider may reject it. An ON clause that is itself a disjunction is left untouched.
		/// <code>
		/// FROM T1 INNER JOIN T2 ON t1.field1 == t2.field1 AND t1.field2 == t2.field2 AND t1.field3 > 10
		/// -- with flag:
		/// FROM T1 INNER JOIN T2 ON t1.field1 == t2.field1 AND t1.field2 == t2.field2
		/// WHERE t1.field3 > 10
		/// </code>
		/// Default: <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 63), DefaultValue(true)]
		public bool IsComplexJoinConditionSupported { get; set; } = true;

		/// <summary>
		/// When enabled, always prefer "FROM T1 CROSS JOIN T2" over "FROM T1, T2" join syntax.
		/// Default: <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 64), DefaultValue(false)]
		public bool IsCrossJoinSyntaxRequired { get; set; }

		/// <summary>
		/// When disabled, SQL dialect doesn't support Take/LIMIT &amp; IN/ALL/ANY/SOME subquery.
		/// </summary>
		[DataMember(Order = 65), DefaultValue(true)]
		public bool IsTakeWithInAllAnySomeSubquerySupported { get; set; } = true;

		/// <summary>
		/// Indicates that provider supports simple COALESCE translation without complex translation.
		/// </summary>
		[DataMember(Order = 66), DefaultValue(true)]
		public bool IsSimpleCoalesceSupported { get; set; } = true;

		/// <summary>
		/// Indicates that provider supports subquery in predicate, like (SELECT column FROM ...) IS NULL, COALESCE((SELECT column FROM ...), 0).
		/// </summary>
		[DataMember(Order = 67), DefaultValue(true)]
		public bool IsSubqueryExpressionInsidePredicateSupported { get; set; } = true;

		/// <summary>
		/// Provider supports JOIN to subquery which contains reference to parent table in join condition.
		/// </summary>
		[DataMember(Order = 68), DefaultValue(true)]
		public bool IsSubqueryJoinOnOuterReferenceSupported { get; set; } = true;

		/// <summary>
		/// Indicates that the provider's native <c>InsertOrUpdate</c> emission can honor an additional
		/// predicate applied to the UPDATE branch (used by <c>Upsert(...).Update(v =&gt; v.When(...))</c>).
		/// When <see langword="false"/>, Upsert with a <c>.When</c> predicate is routed through the
		/// alternative 3-query <c>SELECT → UPDATE → INSERT</c> orchestration instead of the native path.
		/// <para>
		/// Set to <see langword="false"/> for engines whose single-statement insert-or-update shape
		/// cannot carry an UPDATE-branch predicate:
		/// <list type="bullet">
		///   <item>MySQL / MariaDB — <c>INSERT ... ON DUPLICATE KEY UPDATE</c> has no WHERE clause.</item>
		///   <item>SAP Sybase ASE — emulated via <c>IF @@ROWCOUNT = 0 INSERT</c>, no UPDATE-branch predicate.</item>
		///   <item>SQL Server 2005 — pre-MERGE; emulated via <c>IF @@ROWCOUNT = 0 INSERT</c>.</item>
		/// </list>
		/// </para>
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 71), DefaultValue(true)]
		public bool IsInsertOrUpdateWithPredicateSupported { get; set; } = true;

		/// <summary>
		/// Indicates that the provider supports the synthesized two-branch <c>MERGE</c> shape linq2db
		/// emits when <c>Upsert(...)</c> cannot be lowered to the native InsertOrUpdate path — i.e. for
		/// bulk sources, non-PK match, conditional <c>Insert(i =&gt; i.When(...))</c>, or
		/// <c>SkipInsert()</c> / <c>SkipUpdate()</c>. When <see langword="false"/> and the Upsert
		/// configuration requires MERGE lowering, <see cref="LinqToDBException"/> is thrown with a
		/// descriptive message.
		/// <para>
		/// Set to <see langword="false"/> for SAP HANA — its <c>MERGE</c> dialect lacks the
		/// <c>WHEN NOT MATCHED THEN INSERT</c> branch that the ANSI shape requires.
		/// </para>
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 72), DefaultValue(true)]
		public bool IsUpsertWithMergeLoweringSupported { get; set; } = true;

		/// <summary>
		/// Indicates that the provider's MERGE dialect supports predicates on the <c>WHEN MATCHED</c>
		/// and <c>WHEN NOT MATCHED</c> clauses (either as <c>WHEN MATCHED AND &lt;cond&gt;</c> or
		/// <c>WHEN MATCHED THEN UPDATE SET … WHERE &lt;cond&gt;</c>). When <see langword="false"/> and
		/// an Upsert configuration with <c>Insert(i =&gt; i.When(...))</c> or
		/// <c>Update(v =&gt; v.When(...))</c> is routed through MERGE lowering,
		/// <see cref="LinqToDBException"/> is thrown with a descriptive message.
		/// <para>
		/// Set to <see langword="false"/> for Firebird 2.5 — its MERGE predates Firebird 3 which added
		/// <c>WHEN [NOT] MATCHED [AND &lt;cond&gt;]</c> syntax, and it has no <c>UPDATE … WHERE</c>
		/// form inside MERGE either.
		/// </para>
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 73), DefaultValue(true)]
		public bool IsUpsertMergeWithPredicateSupported { get; set; } = true;

		/// <summary>
		/// Indicates that the provider's native single-statement <c>InsertOrUpdate</c> shape applies one
		/// value-list to both the INSERT and UPDATE branches and cannot honor per-branch <c>SET</c>
		/// divergence. When <see langword="true"/> and the Upsert configuration produces different
		/// expressions for the same column on the INSERT vs UPDATE branch (typically via
		/// <c>Insert(i =&gt; …)</c> / <c>Update(v =&gt; …)</c> per-branch overrides, or per-branch
		/// <c>Ignore</c>), the runtime transparently falls back to the alternative
		/// <c>UPDATE → INSERT</c> emulation so the per-branch divergence is preserved.
		/// <para>
		/// Set to <see langword="true"/> for SAP HANA — its <c>UPSERT … WITH PRIMARY KEY</c> statement
		/// uses one VALUES list for both branches.
		/// </para>
		/// Default (set by <see cref="DataProviderBase"/>): <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 74), DefaultValue(false)]
		public bool IsInsertOrUpdateRequiresAlignedBranches { get; set; }

		/// <summary>
		/// Maximum number of columns in a single SELECT list enforced by linq2db when building CteUnion
		/// eager-loading queries. When the estimated column count of the combined UNION ALL projection
		/// exceeds this limit the strategy falls back to individual preamble queries.
		/// <c>0</c> means no limit is enforced.
		/// Default: <c>0</c>.
		/// </summary>
		[DataMember(Order = 76), DefaultValue(0)]
		public int MaxColumnCount { get; set; }

		/// <summary>
		/// Provider renders <c>NULLS FIRST</c> / <c>NULLS LAST</c> natively in <c>ORDER BY</c> (and window
		/// <c>OVER (ORDER BY …)</c>). When <see langword="false"/> (the default), <see cref="Sql.NullsPosition"/>
		/// is emulated via a <c>CASE WHEN &lt;expr&gt; IS NULL THEN …</c> sort key.
		/// </summary>
		[DataMember(Order = 69), DefaultValue(false)]
		public bool IsNullsOrderingSupported { get; set; }

		/// <summary>
		/// The provider's natural placement of <c>NULL</c> values in an <c>ORDER BY</c> (the placement used when no
		/// <c>NULLS FIRST</c>/<c>NULLS LAST</c> is specified). <see cref="NullsDefaultOrdering.Unknown"/> (the default)
		/// means it is unknown, so a requested <see cref="Sql.NullsPosition"/> is always honored (emulated or rendered)
		/// and never elided. When set, a requested position that already equals the natural placement for the item's
		/// direction is dropped, avoiding a redundant emulation sort key or <c>NULLS</c> token.
		/// </summary>
		[DataMember(Order = 70), DefaultValue(NullsDefaultOrdering.Unknown)]
		public NullsDefaultOrdering DefaultNullsOrdering { get; set; }

		/// <summary>
		/// Provider supports the <c>SELECT DISTINCT ON (expr, ...)</c> syntax (PostgreSQL, DuckDB): one row per
		/// distinct ON-expression tuple, choosing the row that sorts first under the query <c>ORDER BY</c> (which
		/// must begin with the ON expressions). When <see langword="false"/> (the default), <c>DistinctBy</c> falls
		/// back to <c>ROW_NUMBER()</c> / <c>OUTER APPLY</c> emulation.
		/// </summary>
		[DataMember(Order = 75)]
		public bool IsDistinctOnSupported { get; set; }

		/// <summary>
		/// Provider's <c>UPDATE … OUTPUT</c> / <c>RETURNING</c> returns the new (post-update) values as a result set of
		/// the rows the statement actually updated — so an <c>UPDATE</c> matching no row returns no rows.
		/// <para>
		/// This is narrower than "the provider has some form of UPDATE output". A provider whose <c>RETURNING</c> is a
		/// singleton, yielding one record whatever the statement matched, does <b>not</b> qualify: a zero-row update is
		/// then indistinguishable from a one-row update. Firebird before v5 behaves that way and is therefore
		/// <see langword="false"/> here even though it can return new values for a matched row.
		/// </para>
		/// <para>
		/// Used by <see cref="LinqToDB.Concurrency.ConcurrencyExtensions"/>'s <c>UpdateOptimisticWithRefresh</c>
		/// overloads to read the regenerated optimistic-lock value back in the same statement, and to take the number
		/// of returned rows as the affected-row count. When <see langword="false"/> the value is read with a follow-up
		/// <c>SELECT</c> instead, gated on <see cref="IsAffectedRowsCountSupported"/>.
		/// </para>
		/// Default: <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 77), DefaultValue(false)]
		public bool IsUpdateOutputRowsSupported { get; set; }

		/// <summary>
		/// Provider reports the number of affected rows from <c>INSERT</c> / <c>UPDATE</c> / <c>DELETE</c> / <c>MERGE</c> execution.
		/// Used by <see cref="LinqToDB.Concurrency.ConcurrencyExtensions"/>'s <c>UpdateOptimisticWithRefresh</c>
		/// overloads: when <see langword="false"/> the affected-row count is unreliable, so — unless the provider
		/// also supports UPDATE <c>OUTPUT</c> / <c>RETURNING</c> — the optimistic-concurrency result cannot be
		/// reported and the operation throws.
		/// Default: <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 78), DefaultValue(true)]
		public bool IsAffectedRowsCountSupported { get; set; } = true;

		/// <summary>
		/// Indicates that the provider accepts several statements in one command — a <c>DbBatch</c>, or one command text
		/// with the statements separated by <c>;</c> — and executes them in order, so contiguous scenario steps can share one
		/// round-trip. On its own it allows at most one result-producing statement per combined command (e.g. an identity
		/// INSERT followed by its identity SELECT); reading several result sets from one command additionally requires
		/// <see cref="IsMultipleResultSetsSupported"/>. Enabled conservatively per provider. Default: <see langword="false"/>.
		/// </summary>
		// Out of sequence on purpose: 79 went to master's SupportsPredicateInFunctionValuePosition while this branch was
		// open, and both sides picked "the next free number" from the same base. Order must be unique across the contract
		// - a duplicate makes protobuf-net throw while building it, which surfaces as every LinqService call failing on
		// the first GetConfigurationInfo. Master's number stays put because it ships first; this one moved.
		[DataMember(Order = 83)]
		public bool IsMultiStatementBatchSupported { get; set; }

		/// <summary>
		/// Indicates that a combined command returns one result set per result-producing statement, in statement order
		/// (walked via <c>NextResult</c>), so several result-producing scenario steps can be harvested from one command —
		/// e.g. eager loading's main query and its child collections in one round-trip. Has no effect unless
		/// <see cref="IsMultiStatementBatchSupported"/> is also set. Enabled conservatively per provider.
		/// Default: <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 80)]
		public bool IsMultipleResultSetsSupported { get; set; }

		/// <summary>
		/// Maximum length, in characters, of one combined multi-statement command's SQL text, applied when the combined
		/// eager-loading render (<see cref="IsMultiStatementBatchSupported"/>) merges child statements into a single
		/// command: once the rendered SQL reaches this length, the next statement starts a new command. It is a soft cap —
		/// the statement that crosses it stays in its command, and a single statement is never split — and it counts
		/// characters, not bytes, so set it well under the provider's command / batch / packet size limit, with room for
		/// multi-byte SQL. <c>0</c> makes every statement its own command on that path. It does <b>not</b> apply to the DML
		/// scenario render, whose groups are bounded by <see cref="MaxStatementsPerCombinedGroup"/> alone — a merged DML
		/// group never exceeds a couple of steps. Default (set by <see cref="DataProviderBase"/>): 60000 — under the
		/// common 64&#160;KB floor, safe for any provider until tuned.
		/// </summary>
		// Researched provider ceilings (pick a value below these when enabling IsMultiStatementBatchSupported for one):
		//   SQL Server 65536 x packet (256 MB @ 4 KB, 32 MB @ min) · MySQL/MariaDB max_allowed_packet (16-64 MB, min 4) ·
		//   SQLite 1 GB · PostgreSQL ~1 GB · SAP HANA ~2 GB · DB2 LUW ~2 MB · ClickHouse max_query_size (~1 MB) ·
		//   Oracle ~64 KB · Firebird 64 KB (<3.0) / 10 MB (3.0+) · Informix 64 KB (SQLi) / 2 MB (DRDA) · Sybase ASE ~64 KB.
		[DataMember(Order = 81)]
		public int MaxCombinedCommandLength { get; set; }

		/// <summary>
		/// Maximum number of scenario steps merged into one combined multi-statement command. When the combined engine
		/// (<see cref="IsMultiStatementBatchSupported"/> + <see cref="IsMultipleResultSetsSupported"/>) groups steps, a run
		/// longer than this splits across several commands (round-trips), so a wide eager-load fan-out never produces one
		/// oversized command. Complements <see cref="MaxCombinedCommandLength"/> (which caps by SQL length). Must be at
		/// least 1. Default (set by <see cref="DataProviderBase"/>): 32 — a few KB of SQL, well under provider batch /
		/// parameter limits, while still collapsing the common N+1 case to a single round-trip.
		/// </summary>
		[DataMember(Order = 82)]
		public int MaxStatementsPerCombinedGroup { get; set; }

		/// <summary>
		/// Maximum number of parameters one semicolon-concatenated combined command may carry. The combined eager-loading
		/// render starts a new command before a statement whose parameters would take the command past this; a single
		/// statement is never split. A <c>DbBatch</c> command gives each statement its own parameters and is not bounded
		/// by it. Default (set by <see cref="DataProviderBase"/>): <see cref="int.MaxValue"/>.
		/// </summary>
		[DataMember(Order = 84)]
		public int MaxCombinedCommandParameters { get; set; }

		/// <summary>
		/// Indicates that <see cref="IsMultiStatementBatchSupported"/> holds only for some connection strings (MySql.Data with
		/// <c>AllowBatch=false</c> rejects several statements in one command), so statements are combined only where
		/// <see cref="LinqOptions.UseCombinedCommands"/> asks for it and never because a <c>QueryBatch</c> requests it.
		/// Default: <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 85)]
		public bool IsMultiStatementBatchConnectionDependent { get; set; }

		/// <summary>
		/// Indicates that a subquery in a column needs its enclosing <c>SELECT</c> to have a <c>FROM</c> clause: the provider
		/// rejects <c>SELECT (SELECT ...)</c> on its own. Default: <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 86)]
		public bool IsFromRequiredForSubQueryColumn { get; set; }

		/// <summary>
		/// Provider can use the rows returned by an <c>INSERT</c> statement (<c>INSERT ... RETURNING</c> / <c>OUTPUT</c>)
		/// as a query source inside the same SQL statement, e.g. PostgreSQL data-modifying CTE
		/// (<c>WITH t AS (INSERT ... RETURNING ...) SELECT ... FROM t</c>).
		/// <para>
		/// Used by <see cref="LinqExtensions.InsertWithOutputQuery{TTarget}(ITable{TTarget}, System.Linq.Expressions.Expression{System.Func{TTarget}})"/>
		/// and its overloads. When <see langword="false"/>, such queries fail at build time.
		/// Covers <c>INSERT</c> only: other data-modifying statements need their own flags, as engines differ in which ones they accept.
		/// Not implied by <see cref="IsCommonTableExpressionsSupported"/>: many providers accept only <c>SELECT</c> in a CTE.
		/// </para>
		/// Default: <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 87), DefaultValue(false)]
		public bool IsInsertOutputQuerySupported { get; set; }

		/// <summary>
		/// Indicates that the projection of an <c>APPLY</c> / <c>LATERAL</c> subquery can reference the outer sources:
		/// <code>OUTER APPLY (SELECT t.Field1 + 1 as c1)</code>
		/// Has no effect unless <see cref="IsApplyJoinSupported"/> is also set.
		/// Default: <see langword="true"/>.
		/// </summary>
		[DataMember(Order = 88), DefaultValue(true)]
		public bool IsCorrelatedProjectionInApplySupported { get; set; } = true;

		/// <summary>
		/// Provider computes an aggregate in the subquery that contains it, also when it reads only columns of an outer query:
		/// <code>
		/// SELECT (SELECT MAX(outer.Field) FROM table2 inner WHERE inner.Id = outer.Id)
		/// FROM table1 outer
		/// </code>
		/// Otherwise the outer query computes it, as the SQL standard requires, so the aggregate reads such columns through a
		/// derived table of its subquery.
		/// Default: <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 89), DefaultValue(false)]
		public bool IsOuterColumnAggregateSupported { get; set; }

		/// <summary>
		/// Same as <see cref="IsOuterColumnAggregateSupported"/>, but only for a subquery in <c>WHERE</c>, in <c>ON</c> or in a
		/// setter of an <c>UPDATE</c>, where the outer query cannot compute an aggregate.
		/// Default: <see langword="false"/>.
		/// </summary>
		[DataMember(Order = 90), DefaultValue(false)]
		public bool IsOuterColumnAggregateInFilterSupported { get; set; }

		public bool GetAcceptsTakeAsParameterFlag(SelectQuery selectQuery)
		{
			return AcceptsTakeAsParameter || (AcceptsTakeAsParameterIfSkip && selectQuery.Select.SkipValue != null);
		}

		public bool GetIsSkipSupportedFlag(ISqlExpression? takeExpression)
		{
			return IsSkipSupported || (IsSkipSupportedIfTake && takeExpression != null);
		}

		public bool GetIsTakeHintsSupported(TakeHints hints)
		{
			if (TakeHintsSupported == null)
				return false;

			return TakeHintsSupported.Value.HasFlag(hints);
		}

		#region Equality
		// equality support currently needed for remote context to avoid incorrect use of cached dependent types
		// with different flags
		// https://github.com/linq2db/linq2db/issues/1445
		public override int GetHashCode()
		{
			return IsParameterOrderDependent                           .GetHashCode()
				^ AcceptsTakeAsParameter                               .GetHashCode()
				^ AcceptsTakeAsParameterIfSkip                         .GetHashCode()
				^ IsSkipSupported                                      .GetHashCode()
				^ IsSkipSupportedIfTake                                .GetHashCode()
				^ IsSubQueryTakeSupported                              .GetHashCode()
				^ IsDerivedTableTakeSupported                          .GetHashCode()
				^ IsJoinDerivedTableWithTakeInvalid                    .GetHashCode()
				^ IsCorrelatedSubQueryTakeSupported                    .GetHashCode()
				^ IsSupportsJoinWithoutCondition                       .GetHashCode()
				^ IsSubQuerySkipSupported                              .GetHashCode()
				^ IsSubQueryColumnSupported                            .GetHashCode()
				^ IsSubQueryOrderBySupported                           .GetHashCode()
				^ IsUnionAllOrderBySupported                           .GetHashCode()
				^ IsCountSubQuerySupported                             .GetHashCode()
				^ IsApplyJoinSupported                                 .GetHashCode()
				^ IsCrossApplyJoinSupportsCondition                    .GetHashCode()
				^ IsOuterApplyJoinSupportsCondition                    .GetHashCode()
				^ IsInsertOrUpdateSupported                            .GetHashCode()
				^ CanCombineParameters                                 .GetHashCode()
				^ MaxInListValuesCount                                 .GetHashCode()
				^ (TakeHintsSupported?                                 .GetHashCode() ?? 0)
				^ IsCrossJoinSupported                                 .GetHashCode()
				^ IsCommonTableExpressionsSupported                    .GetHashCode()
				^ IsAllSetOperationsSupported                          .GetHashCode()
				^ IsDistinctSetOperationsSupported                     .GetHashCode()
				^ IsNestedJoinsSupported                               .GetHashCode()
				^ IsUpdateFromSupported                                .GetHashCode()
				^ DefaultMultiQueryIsolationLevel                      .GetHashCode()
				^ AcceptsOuterExpressionInAggregate                    .GetHashCode()
				^ IsNamingQueryBlockSupported                          .GetHashCode()
				^ IsWindowFunctionsSupported                           .GetHashCode()
				^ RowConstructorSupport                                .GetHashCode()
				^ OutputDeleteUseSpecialTable                          .GetHashCode()
				^ OutputInsertUseSpecialTable                          .GetHashCode()
				^ OutputUpdateUseSpecialTables                         .GetHashCode()
				^ OutputMergeUseSpecialTables                          .GetHashCode()
				^ IsExistsPreferableForContains                        .GetHashCode()
				^ IsRowNumberWithoutOrderBySupported                   .GetHashCode()
				^ IsSubqueryWithParentReferenceInJoinConditionSupported.GetHashCode()
				^ IsColumnSubqueryWithParentReferenceAndTakeSupported  .GetHashCode()
				^ IsColumnSubqueryShouldNotContainParentIsNotNull      .GetHashCode()
				^ IsRecursiveCTEJoinWithConditionSupported             .GetHashCode()
				^ IsOuterJoinSupportsInnerJoin                         .GetHashCode()
				^ IsMultiTablesSupportsJoins                           .GetHashCode()
				^ IsCTESupportsOrdering                                .GetHashCode()
				^ IsAccessBuggyLeftJoinConstantNullability             .GetHashCode()
				^ SupportsPredicatesComparison                         .GetHashCode()
				^ SupportsBooleanType                                  .GetHashCode()
				^ SupportsPredicateInFunctionValuePosition             .GetHashCode()
				^ IsDerivedTableOrderBySupported                       .GetHashCode()
				^ IsUpdateTakeSupported                                .GetHashCode()
				^ IsUpdateSkipTakeSupported                            .GetHashCode()
				^ IsSupportedSimpleCorrelatedSubqueries                .GetHashCode()
				^ SupportedCorrelatedSubqueriesLevel                   .GetHashCode()
				^ CalculateSupportedCorrelatedLevelWithAggregateQueries.GetHashCode()
				^ IsDistinctFromSupported                              .GetHashCode()
				^ DoesProviderTreatsEmptyStringAsNull                  .GetHashCode()
				^ IsOrderByAggregateFunctionSupported                  .GetHashCode()
				^ IsOrderByAggregateSubquerySupported                  .GetHashCode()
				^ IsOrderBySubQuerySupported                           .GetHashCode()
				^ IsComplexJoinConditionSupported                      .GetHashCode()
				^ IsCrossJoinSyntaxRequired                            .GetHashCode()
				^ IsTakeWithInAllAnySomeSubquerySupported              .GetHashCode()
				^ IsSimpleCoalesceSupported                            .GetHashCode()
				^ IsSubqueryExpressionInsidePredicateSupported         .GetHashCode()
				^ IsSubqueryJoinOnOuterReferenceSupported              .GetHashCode()
				^ IsInsertOrUpdateWithPredicateSupported               .GetHashCode()
				^ IsUpsertWithMergeLoweringSupported                   .GetHashCode()
				^ IsUpsertMergeWithPredicateSupported                  .GetHashCode()
				^ IsInsertOrUpdateRequiresAlignedBranches              .GetHashCode()
				^ MaxColumnCount                                       .GetHashCode()
				^ IsNullsOrderingSupported                             .GetHashCode()
				^ DefaultNullsOrdering                                 .GetHashCode()
				^ IsDistinctOnSupported                                .GetHashCode()
				^ IsUpdateOutputRowsSupported                          .GetHashCode()
				^ IsAffectedRowsCountSupported                         .GetHashCode()
				^ IsMultiStatementBatchSupported                       .GetHashCode()
				^ IsMultipleResultSetsSupported                        .GetHashCode()
				^ MaxCombinedCommandLength                             .GetHashCode()
				^ MaxStatementsPerCombinedGroup                        .GetHashCode()
				^ MaxCombinedCommandParameters                         .GetHashCode()
				^ IsMultiStatementBatchConnectionDependent             .GetHashCode()
				^ IsFromRequiredForSubQueryColumn                      .GetHashCode()
				^ IsInsertOutputQuerySupported                         .GetHashCode()
				^ IsCorrelatedProjectionInApplySupported               .GetHashCode()
				^ IsOuterColumnAggregateSupported                      .GetHashCode()
				^ IsOuterColumnAggregateInFilterSupported              .GetHashCode()
				^ CustomFlags.Aggregate(0, (hash, flag) => StringComparer.Ordinal.GetHashCode(flag) ^ hash);
	}

		public override bool Equals([NotNullWhen(true)] object? obj)
		{
			return obj is SqlProviderFlags other
				&& IsParameterOrderDependent                             == other.IsParameterOrderDependent
				&& AcceptsTakeAsParameter                                == other.AcceptsTakeAsParameter
				&& AcceptsTakeAsParameterIfSkip                          == other.AcceptsTakeAsParameterIfSkip
				&& IsSkipSupported                                       == other.IsSkipSupported
				&& IsSkipSupportedIfTake                                 == other.IsSkipSupportedIfTake
				&& IsSubQueryTakeSupported                               == other.IsSubQueryTakeSupported
				&& IsDerivedTableTakeSupported                           == other.IsDerivedTableTakeSupported
				&& IsJoinDerivedTableWithTakeInvalid                     == other.IsJoinDerivedTableWithTakeInvalid
				&& IsCorrelatedSubQueryTakeSupported                     == other.IsCorrelatedSubQueryTakeSupported
				&& IsSupportsJoinWithoutCondition                        == other.IsSupportsJoinWithoutCondition
				&& IsSubQuerySkipSupported                               == other.IsSubQuerySkipSupported
				&& IsSubQueryColumnSupported                             == other.IsSubQueryColumnSupported
				&& IsSubQueryOrderBySupported                            == other.IsSubQueryOrderBySupported
				&& IsUnionAllOrderBySupported                            == other.IsUnionAllOrderBySupported
				&& IsCountSubQuerySupported                              == other.IsCountSubQuerySupported
				&& IsApplyJoinSupported                                  == other.IsApplyJoinSupported
				&& IsCrossApplyJoinSupportsCondition                     == other.IsCrossApplyJoinSupportsCondition
				&& IsOuterApplyJoinSupportsCondition                     == other.IsOuterApplyJoinSupportsCondition
				&& IsInsertOrUpdateSupported                             == other.IsInsertOrUpdateSupported
				&& CanCombineParameters                                  == other.CanCombineParameters
				&& MaxInListValuesCount                                  == other.MaxInListValuesCount
				&& TakeHintsSupported                                    == other.TakeHintsSupported
				&& IsCrossJoinSupported                                  == other.IsCrossJoinSupported
				&& IsCommonTableExpressionsSupported                     == other.IsCommonTableExpressionsSupported
				&& IsAllSetOperationsSupported                           == other.IsAllSetOperationsSupported
				&& IsDistinctSetOperationsSupported                      == other.IsDistinctSetOperationsSupported
				&& IsNestedJoinsSupported                                == other.IsNestedJoinsSupported
				&& IsUpdateFromSupported                                 == other.IsUpdateFromSupported
				&& DefaultMultiQueryIsolationLevel                       == other.DefaultMultiQueryIsolationLevel
				&& AcceptsOuterExpressionInAggregate                     == other.AcceptsOuterExpressionInAggregate
				&& IsNamingQueryBlockSupported                           == other.IsNamingQueryBlockSupported
				&& IsWindowFunctionsSupported                            == other.IsWindowFunctionsSupported
				&& RowConstructorSupport                                 == other.RowConstructorSupport
				&& OutputDeleteUseSpecialTable                           == other.OutputDeleteUseSpecialTable
				&& OutputInsertUseSpecialTable                           == other.OutputInsertUseSpecialTable
				&& OutputUpdateUseSpecialTables                          == other.OutputUpdateUseSpecialTables
				&& OutputMergeUseSpecialTables                           == other.OutputMergeUseSpecialTables
				&& IsExistsPreferableForContains                         == other.IsExistsPreferableForContains
				&& IsRowNumberWithoutOrderBySupported                    == other.IsRowNumberWithoutOrderBySupported
				&& IsSubqueryWithParentReferenceInJoinConditionSupported == other.IsSubqueryWithParentReferenceInJoinConditionSupported
				&& IsColumnSubqueryWithParentReferenceAndTakeSupported   == other.IsColumnSubqueryWithParentReferenceAndTakeSupported
				&& IsColumnSubqueryShouldNotContainParentIsNotNull       == other.IsColumnSubqueryShouldNotContainParentIsNotNull
				&& IsRecursiveCTEJoinWithConditionSupported              == other.IsRecursiveCTEJoinWithConditionSupported
				&& IsOuterJoinSupportsInnerJoin                          == other.IsOuterJoinSupportsInnerJoin
				&& IsMultiTablesSupportsJoins                            == other.IsMultiTablesSupportsJoins
				&& IsCTESupportsOrdering                                 == other.IsCTESupportsOrdering
				&& IsAccessBuggyLeftJoinConstantNullability              == other.IsAccessBuggyLeftJoinConstantNullability
				&& SupportsPredicatesComparison                          == other.SupportsPredicatesComparison
				&& SupportsBooleanType                                   == other.SupportsBooleanType
				&& SupportsPredicateInFunctionValuePosition              == other.SupportsPredicateInFunctionValuePosition
				&& IsDerivedTableOrderBySupported                        == other.IsDerivedTableOrderBySupported
				&& IsUpdateTakeSupported                                 == other.IsUpdateTakeSupported
				&& IsUpdateSkipTakeSupported                             == other.IsUpdateSkipTakeSupported
				&& IsSupportedSimpleCorrelatedSubqueries                 == other.IsSupportedSimpleCorrelatedSubqueries
				&& SupportedCorrelatedSubqueriesLevel                    == other.SupportedCorrelatedSubqueriesLevel
				&& CalculateSupportedCorrelatedLevelWithAggregateQueries == other.CalculateSupportedCorrelatedLevelWithAggregateQueries
				&& IsDistinctFromSupported                               == other.IsDistinctFromSupported
				&& DoesProviderTreatsEmptyStringAsNull                   == other.DoesProviderTreatsEmptyStringAsNull
				&& IsOrderByAggregateFunctionSupported                   == other.IsOrderByAggregateFunctionSupported
				&& IsOrderByAggregateSubquerySupported                   == other.IsOrderByAggregateSubquerySupported
				&& IsOrderBySubQuerySupported                            == other.IsOrderBySubQuerySupported
				&& IsComplexJoinConditionSupported                       == other.IsComplexJoinConditionSupported
				&& IsCrossJoinSyntaxRequired                             == other.IsCrossJoinSyntaxRequired
				&& IsSimpleCoalesceSupported                             == other.IsSimpleCoalesceSupported
				&& IsSubqueryExpressionInsidePredicateSupported          == other.IsSubqueryExpressionInsidePredicateSupported
				&& IsSubqueryJoinOnOuterReferenceSupported               == other.IsSubqueryJoinOnOuterReferenceSupported
				&& IsTakeWithInAllAnySomeSubquerySupported               == other.IsTakeWithInAllAnySomeSubquerySupported
				&& IsInsertOrUpdateWithPredicateSupported                == other.IsInsertOrUpdateWithPredicateSupported
				&& IsUpsertWithMergeLoweringSupported                    == other.IsUpsertWithMergeLoweringSupported
				&& IsUpsertMergeWithPredicateSupported                   == other.IsUpsertMergeWithPredicateSupported
				&& IsInsertOrUpdateRequiresAlignedBranches               == other.IsInsertOrUpdateRequiresAlignedBranches
				&& MaxColumnCount                                        == other.MaxColumnCount
				&& IsNullsOrderingSupported                              == other.IsNullsOrderingSupported
				&& DefaultNullsOrdering                                  == other.DefaultNullsOrdering
				&& IsDistinctOnSupported                                 == other.IsDistinctOnSupported
				&& IsUpdateOutputRowsSupported                           == other.IsUpdateOutputRowsSupported
				&& IsAffectedRowsCountSupported                          == other.IsAffectedRowsCountSupported
				&& IsMultiStatementBatchSupported                        == other.IsMultiStatementBatchSupported
				&& IsMultipleResultSetsSupported                         == other.IsMultipleResultSetsSupported
				&& MaxCombinedCommandLength                              == other.MaxCombinedCommandLength
				&& MaxStatementsPerCombinedGroup                         == other.MaxStatementsPerCombinedGroup
				&& MaxCombinedCommandParameters                          == other.MaxCombinedCommandParameters
				&& IsMultiStatementBatchConnectionDependent              == other.IsMultiStatementBatchConnectionDependent
				&& IsFromRequiredForSubQueryColumn                       == other.IsFromRequiredForSubQueryColumn
				&& IsInsertOutputQuerySupported                          == other.IsInsertOutputQuerySupported
				&& IsCorrelatedProjectionInApplySupported                == other.IsCorrelatedProjectionInApplySupported
				&& IsOuterColumnAggregateSupported                       == other.IsOuterColumnAggregateSupported
				&& IsOuterColumnAggregateInFilterSupported               == other.IsOuterColumnAggregateInFilterSupported
				&& CustomFlags.SetEquals(other.CustomFlags);
		}
		#endregion
	}

}
