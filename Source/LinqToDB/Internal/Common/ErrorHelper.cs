namespace LinqToDB.Internal.Common
{
	/// <summary>
	/// This is internal API and is not intended for use by Linq To DB applications.
	/// It may change or be removed without further notice.
	/// </summary>
	public static class ErrorHelper
	{
		public const string Error_Correlated_Subqueries            = "Provider does not support correlated subqueries.";
		public const string Error_Correlated_Subqueries_Level      = "Provider does not support correlated subqueries in more than {0} level.";
		public const string Error_OUTER_Joins                      = "Provider does not support CROSS/OUTER/LATERAL joins.";
		public const string Error_Subquery_in_Column               = "Provider does not support columns with subqueries.";
		public const string Error_Subquery_in_Fromless_Select      = "Provider does not support subqueries in a SELECT without a FROM clause.";
		public const string Error_Take_in_Subquery                 = "Provider does not support Take value in subquery.";
		public const string Error_Take_in_Correlated_Subquery      = "Provider does not support Take value in correlated subquery.";
		public const string Error_Join_Without_Condition           = "Provider does not support JOIN without condition.";
		public const string Error_JoinOnOuterReferenceNotSupported = "Provider does not support JOIN conditions that reference outer queries.";
		public const string Error_Join_ParentReference_Condition   = "Provider does not support subqueries with JOIN which has reference to parent table in condition.";
		public const string Error_Skip_in_Subquery                 = "Provider does not support Skip value in subquery.";
		public const string Error_OrderBy_in_Subquery              = "Provider does not support ORDER BY in subquery.";
		public const string Error_Take_in_Derived                  = "Provider does not support Take value in derived table.";
		public const string Error_OrderBy_in_Derived               = "Provider does not support ORDER BY in derived table.";
		public const string Error_MutiTable_Insert                 = "Provider does not support multi-table insert.";
		public const string Error_SqlRow_in_Update                 = "Provider does not support SqlRow on the left-hand side of an UPDATE SET.";
		public const string Error_SqlRow_in_Update_Value           = "Provider does not support SqlRow literal on the right-hand side of an UPDATE SET.";
		public const string Error_RowNumber                        = "Provider does not support ROW_NUMBER function.";
		public const string Error_OrderByRequiredForIndexing       = "For retrieving index of row, specify OrderBy part.";
		public const string Error_DistinctByRequiresOrderBy        = "DistinctBy requires at least one ordering key.";
		public const string Error_DistinctByOrderingInCte          = "DistinctBy cannot use an ordering inside a CTE body; order after AsCte() instead.";
		public const string Error_LinqToDBQueryExpected            = "Linq To DB query expected";
		public const string Error_EnumerationNotStarted            = "Enumeration not started.";
		public const string Error_EnumerableSource_NullRecord      = "An enumerable source cannot hold null records.";
		public const string Error_OutputQuery_EagerLoad           = "The output of InsertWithOutputQuery cannot be read by a query that runs as a separate statement, such as an eager-loaded child query or a collection inside a batch, and eager-loaded children must be matched to it by simple key comparisons. Execute the output query on its own, then load the children or run the batch from the returned records.";
		public const string Error_OutputQuery_NotSupported         = "Provider does not support using the output of a data-modifying statement (INSERT ... RETURNING/OUTPUT) as a query source. Execute the statement with InsertWithOutput and compose the returned records on the client instead.";
		public const string Error_OutputQuery_Projection           = "The output of InsertWithOutputQuery was shaped beyond a plain projection inside the data-modifying statement (a join, filter, grouping or ordering), which the database cannot express. This is an internal error, please report it.";
		public const string Error_OutputQuery_Correlated           = "InsertWithOutputQuery cannot depend on the rows of the enclosing query: the insert runs once per statement, not once per row. Build its source and values without referencing the enclosing query, and join the output back to that query instead.";
		public const string Error_OutputQuery_Duplicated           = "InsertWithOutputQuery produced more than one data-modifying statement for one call, which would run the insert more than once. This is an internal error, please report it.";
		public const string Error_OutputQuery_NotTranslated        = "InsertWithOutputQuery produced no data-modifying statement for one call, so the insert would not run. This is an internal error, please report it.";
		public const string Error_QueryHints_In_QueryBatch         = "QueryBatch cannot run while the context has pending QueryHints or NextQueryHints.";
		public const string Error_QueryBatch_TaskPart              = "A query batch part cannot hold an expression that may create a task: it could run a separate query outside the batch.";
		public const string Error_QueryMarkerInvoked               = "{0} is a query marker and must not be invoked directly.";
		public const string Error_QueryBatch_NotExecuted           = "The query batch has not been executed.";
		public const string Error_QueryBatch_AlreadyExecuted       = "The query batch has already been executed.";
		public const string Error_QueryBatch_Running               = "The query batch is being executed.";
		public const string Error_QueryBatch_StreamsOpen           = "The query batch has streams that are not read yet.";
		public const string Error_QueryBatch_StreamNotReady        = "The query batch stream cannot be read: its batch has not been executed.";
		public const string Error_QueryBatch_StreamClosed          = "The query batch stream is closed: its batch failed or was disposed before the stream was read to its end.";
		public const string Error_QueryBatch_StreamWrongMode       = "The query batch stream is read the way its batch ran: with foreach after Execute, with await foreach after ExecuteAsync.";
		public const string Error_QueryBatch_StreamAlreadyRead     = "The query batch stream has already been read, or was skipped by reading a later stream.";
		public const string Error_QueryBatch_StreamCollectionPart  = "A query batch stream part cannot load a collection.";
		public const string Error_QueryBatch_StreamClientPart      = "A query batch stream part must query the database, not a client-side sequence.";
		public const string Error_QueryBatch_StreamWithOutputQuery = "A query batch with a stream part cannot contain InsertWithOutputQuery: an error in the stream would undo an insert whose result the batch has already returned.";

		internal const string Error_CombinedCommand_FewerResultSets = "Combined command returned fewer result sets than the scenario planned.";
		internal const string Error_QueryBatch_NotAStreamStep       = "The step is not a stream of this batch.";
		internal const string Error_QueryBatch_StreamStepHarvested  = "A query batch stream step is read by the batch, not harvested.";

		public const string Error_WindowFunctionsInSearchCondition                = "Window functions cannot be used in search condition.";
		public const string Error_WindowFunction_PercentRank                      = "PERCENT_RANK is not supported by current provider.";
		public const string Error_WindowFunction_CumeDist                         = "CUME_DIST is not supported by current provider.";
		public const string Error_WindowFunction_NTile                            = "NTILE is not supported by current provider.";
		public const string Error_WindowFunction_NthValue                         = "NTH_VALUE is not supported by current provider.";
		public const string Error_WindowFunction_LeadLag                          = "LEAD/LAG is not supported by current provider.";
		public const string Error_WindowFunction_FirstLastValue                   = "FIRST_VALUE/LAST_VALUE is not supported by current provider.";
		public const string Error_WindowFunction_FirstLastValueBoolean            = "FIRST_VALUE/LAST_VALUE over a boolean value is not supported by current provider.";
		public const string Error_WindowFunction_PercentileCont                   = "PERCENTILE_CONT is not supported by current provider.";
		public const string Error_WindowFunction_PercentileContBooleanOrderBy     = "PERCENTILE_CONT over a boolean sort key is not supported.";
		public const string Error_WindowFunction_PercentileDisc                   = "PERCENTILE_DISC is not supported by current provider.";
		public const string Error_WindowFunction_PercentileDiscBooleanOrderBy     = "PERCENTILE_DISC over a boolean sort key is not supported by current provider.";
		public const string Error_WindowFunction_Variance                         = "STDDEV/VARIANCE is not supported by current provider.";
		public const string Error_WindowFunction_Correlation                      = "COVAR/CORR is not supported by current provider.";
		public const string Error_WindowFunction_LinearRegression                 = "REGR_* is not supported by current provider.";
		public const string Error_WindowFunction_Median                           = "MEDIAN is not supported by current provider.";
		public const string Error_WindowFunction_HypotheticalSet                  = "Hypothetical-set RANK/DENSE_RANK/PERCENT_RANK/CUME_DIST is not supported by current provider.";
		public const string Error_WindowFunction_FrameRows                        = "ROWS frame is not supported by current provider.";
		public const string Error_WindowFunction_FrameRange                       = "RANGE frame is not supported by current provider.";
		public const string Error_WindowFunction_FrameGroups                      = "GROUPS frame is not supported by current provider.";
		public const string Error_WindowFunction_FrameExclude                     = "Frame EXCLUDE clause is not supported by current provider.";
		public const string Error_WindowFunction_FrameRangeGroupsOrderBy          = "A RANGE frame with a value offset requires exactly one ORDER BY expression, and a GROUPS frame with a value offset at least one.";
		public const string Error_WindowFunction_FrameRangeGroupsNullsEmulation   = "A RANGE frame with a value offset requires a single ORDER BY key, but the requested NULLS ordering is emulated with an extra sort key on this provider. Use a non-nullable ORDER BY key, drop the explicit NULLS position, or use a ROWS frame.";
		public const string Error_WindowFunction_OrderedSetFilter                 = "FILTER (WHERE ...) on ordered-set aggregates (PERCENTILE_CONT/PERCENTILE_DISC) is not supported by current provider.";
		public const string Error_WindowFunction_Keep                             = "KEEP clause is not supported by current provider.";
		public const string Error_WindowFunction_KeepOrderBy                      = "KEEP (DENSE_RANK FIRST/LAST) requires an ORDER BY.";
		public const string Error_WindowFunction_NullTreatment                    = "IGNORE NULLS is not supported by current provider.";
		public const string Error_WindowFunction_NthValueFrom                     = "NTH_VALUE FROM LAST is not supported by current provider.";
		public const string Error_WindowFunction_LeadLagDefault                   = "Default value argument for LEAD/LAG is not supported by current provider.";
		public const string Error_WindowFunction_AggregateWindowFunctions         = "Aggregate window functions are not supported by current provider.";
		public const string Error_WindowFunction_AggregateDistinct                = "DISTINCT is not supported in window aggregate functions by current provider.";
		public const string Error_WindowFunction_NotSupported                     = "Window functions are not supported by current provider.";

		public const string Error_Interval_Operation                              = "This TimeSpan operation is not supported by current provider.";
		/// <summary>
		/// Spelled out rather than terse, unlike its neighbours, because this one describes a capability that was
		/// taken away rather than one that never existed: before 6.5 the same expression was rewritten into
		/// <c>Sql.DateDiff</c>, which counts crossed boundaries instead of measuring elapsed time. Provider-neutral
		/// wording because more than one provider reaches it.
		/// </summary>
		public const string Error_Interval_Difference                             = "Subtracting one date/time value from another is not supported by current provider. Compute the difference in .NET, or use Sql.DateDiff where a count of crossed unit boundaries answers the question.";
		public const string Error_Interval_Member                                 = "This TimeSpan member is not supported by current provider.";
		/// <summary>
		/// Names the declaration rather than the provider, because no provider can answer this one: the two stored
		/// numbers are counted in different units and only one of them says so.
		/// </summary>
		public const string Error_Interval_UndeclaredOperand                      = "Cannot combine a duration whose unit is declared with one stored through a value converter, which does not say what its number counts. Declare that column with DurationAttribute, or combine the two in .NET.";
		public const string Error_Interval_Shift                                  = "Adding a TimeSpan to a date/time value is not supported by current provider.";
		/// <summary><c>{0}</c> - the requested component unit, <c>{1}</c> - the finest unit the provider resolves.</summary>
		public const string Error_Interval_ComponentBelowResolution               = "Current provider measures elapsed time to the {1}, so the {0} component of an interval is always zero and is not translated.";

		public const string Error_TimeZone_Conversion                             = "Time zone conversion is not supported by current provider.";
		/// <summary>
		/// Separate from <see cref="Error_TimeZone_Conversion"/> because the gap is the result type rather than the
		/// conversion: a provider with no column type that carries an offset can still answer a component or the
		/// wall-clock reading in a named zone, so the message points at that instead of refusing the whole idea.
		/// </summary>
		public const string Error_TimeZone_ZonedResult                            = "Producing an offset-carrying value from a time zone conversion is not supported by current provider. Read a component or .DateTime from it instead.";
		/// <summary>
		/// Separate again because the operand is what cannot be spelled, not the conversion or the result: a fixed
		/// offset has to go where a zone name goes, and no dialect accepts one there for the wall-clock direction.
		/// </summary>
		public const string Error_TimeZone_OffsetFrame                            = "Reading a value through a fixed time zone offset is not supported by current provider. Use a named time zone instead.";
		/// <summary>
		/// A <see cref="System.DateTimeOffset"/> mapped onto a column without an offset holds a wall clock in SQL, not an
		/// instant, so there is nothing to convert.
		/// </summary>
		public const string Error_TimeZone_OffsetlessValue                        = "Time zone conversion of a DateTimeOffset stored without an offset is not supported: its column holds a wall clock, not an instant. Map it to a type that carries an offset.";
		/// <summary><c>{0}</c> - the offset asked for.</summary>
		public const string Error_TimeZone_InvalidOffset                          = "Offset {0} cannot be carried by a DateTimeOffset: it must be whole minutes, at most 14 hours from UTC.";

		/// <summary>
		/// <c>{0}</c> and <c>{1}</c> - the two columns. Named rather than described, because two conversions are
		/// indistinguishable in the query text and the mistake is in the model rather than in what was written.
		/// </summary>
		public const string Error_ValueConverter_DivergentOperands                = "Cannot combine '{0}' and '{1}' in the database: their value converters do not agree on what a stored value counts, so the two stored values are not commensurable and the result would be read through one of the conversions only. Combine them in .NET, or give both columns the same conversion.";

		/// <summary><c>{0}</c> - the entity type name, <c>{1}</c> - the dynamic column names.</summary>
		public const string Error_DynamicColumns_NoSetter                         = "Type '{0}' is materialized with dynamic column(s) {1}, but has no dynamic column setter. Add a member marked with DynamicColumnsStoreAttribute, or configure a setter through DynamicColumnAccessorAttribute or DynamicPropertyAccessors.";

		public const string Error_Upsert_MergeLowering_NotSupported =
			"Upsert configuration requires MERGE lowering (bulk source, non-PK match, conditional Insert, or SkipInsert), "
			+ "but the current provider does not support the two-branch MERGE shape. "
			+ "Reshape the Upsert call to a single-entity PK match without SkipInsert / Insert.When, "
			+ "or target a MERGE-capable provider.";

		public const string Error_Upsert_MergeWithPredicate_NotSupported =
			"Upsert configuration attaches a predicate to an Insert.When / Update.When branch routed through MERGE lowering, "
			+ "but the current provider's MERGE dialect has no WHEN [NOT] MATCHED AND <cond> or UPDATE … WHERE <cond> form. "
			+ "Remove the .When predicate, or target a provider that supports conditional MERGE branches.";

		public const string Error_Internal_UpdateInsertEmitter_CannotEmitUpdatePredicate =
			"Internal error: BuildInsertOrUpdateQueryAsUpdateInsert cannot emit an UPDATE predicate. "
			+ "Providers with IsInsertOrUpdateWithPredicateSupported=false must route Upsert.Update.When "
			+ "through SetIfExistsUpdateElseInsert (3-query orchestration).";

		public const string Error_Upsert_SkipInsert_With_Insert =
			"Upsert configuration is contradictory: SkipInsert() cannot be combined with Insert(...).";

		public const string Error_Upsert_SkipUpdate_With_Update =
			"Upsert configuration is contradictory: SkipUpdate() cannot be combined with Update(...).";

		public const string Error_Upsert_InsertBranch_DoNothing_With_Ops =
			"Insert branch configuration is contradictory: DoNothing() cannot be combined with Set/Ignore/When.";

		public const string Error_Upsert_UpdateBranch_DoNothing_With_Ops =
			"Update branch configuration is contradictory: DoNothing() cannot be combined with Set/Ignore/When.";

		public const string Error_Upsert_EmulationDisallowed =
			"Upsert cannot be expressed natively for this provider / configuration and would fall back to an emulated UPDATE+INSERT sequence. "
			+ "LinqOptions.UpsertEmulationPolicy is set to Throw — change the provider, adjust the Upsert configuration, or set it to Allow to permit emulation.";

		public const string Error_Concurrency_UpdateWithRefresh_NotSupported =
			"UpdateOptimisticWithRefresh requires the provider to either return updated rows from the UPDATE statement (OUTPUT / RETURNING) "
			+ "or report the number of affected rows. The current provider supports neither, so the optimistic-concurrency result cannot be guaranteed.";

		public const string Error_Concurrency_UpdateWithRefresh_ReadOnlyLockMember =
			"UpdateOptimisticWithRefresh cannot refresh '{0}.{1}': the optimistic-lock member has no setter, "
			+ "so the regenerated value cannot be written back onto the entity.";

		public const string Error_Concurrency_UpdateWithRefresh_UnsupportedSource =
			"UpdateOptimisticWithRefresh cannot refresh through '{0}': the query operator does not expose the updated table as its source, "
			+ "so the regenerated value cannot be read back reliably.";

		public const string Error_GroupGuard =
							"""
							You should explicitly specify selected fields for server-side GroupBy() call or add AsEnumerable() call before GroupBy() to perform client-side grouping.
							Set Configuration.Linq.GuardGrouping = false to disable this check.
							Additionally this guard exception can be disabled by extension GroupBy(...).DisableGuard().
							NOTE! By disabling this guard you accept Eager Loading for grouping query.
							""";

		public const string Error_ImplicitEagerLoadingNotAllowed =
			"Implicit eager loading is not allowed (LinqOptions.ImplicitCollectionLoading = Throw): a collection was projected without an explicit eager-load request. "
			+ "To allow it, request the load explicitly with LoadWith()/ThenLoad(), or opt the whole query in with WithUnionLoadStrategy()/WithKeyedLoadStrategy()/WithSeparateLoadStrategy() — or set ImplicitCollectionLoading = Allow to turn the guard off.";

		public const string Error_Cte_OuterReference =
			"A common table expression cannot reference the query it is used in. "
			+ "Call AsCte() before any operator that refers to the outer query, or remove it.";

		public static class Oracle
		{
			/// <summary>Oracle row-locking validation error.</summary>
			public const string Error_ForUpdateNestedQuery     = "Oracle FOR UPDATE is only supported on the outermost SELECT, not in nested queries, CTE bodies or set operations.";
			/// <summary>Oracle row-locking validation error.</summary>
			public const string Error_ForUpdateUnsupportedHint = "Oracle only supports FOR UPDATE subquery hints.";
			/// <summary>Oracle row-locking validation error.</summary>
			public const string Error_ForUpdateHintParameters  = "Oracle subquery hints cannot take hint parameters: pass the FOR UPDATE clause to SubQueryHint(string) or use an OracleHints.ForUpdate*Hint method.";
			/// <summary>Oracle row-locking validation error.</summary>
			public const string Error_ForUpdateMultipleClauses = "Oracle SELECT supports only one FOR UPDATE clause.";
			/// <summary>Oracle row-locking validation error.</summary>
			public const string Error_ForUpdateAggregation     = "Oracle FOR UPDATE cannot be used with DISTINCT, grouping or aggregate queries.";
			/// <summary>Oracle row-locking validation error.</summary>
			public const string Error_ForUpdateSkipLockedLimit = "Oracle FOR UPDATE SKIP LOCKED cannot be combined with row limiting (Take, First or Single): Oracle limits candidates before skipping locked rows.";
			/// <summary>Oracle row-locking validation error.</summary>
			public const string Error_ForUpdateLimit           = "Oracle FOR UPDATE cannot be combined with Skip or ordered row limiting.";
			/// <summary>Oracle row-locking validation error.</summary>
			public const string Error_ForUpdateWindowLimit     = "Oracle FOR UPDATE cannot be combined with row limiting in a query with window functions: ROWNUM limits the rows before they are computed.";
			/// <summary>Oracle row-locking validation error.</summary>
			public const string Error_ForUpdateColumns         = "Oracle FOR UPDATE OF requires mapped column selectors.";
			/// <summary>Oracle row-locking validation error.</summary>
			public const string Error_ForUpdateDml             = "Oracle UPDATE and DELETE support only a plain FOR UPDATE that locks the target table alone: either the query joins no other table, or OF names only target columns. For other locks or INSERT, lock the rows with a separate SELECT in the same transaction.";

			public const string Error_ColumnSubqueryShouldNotContainParentIsNotNull = "Column expression should not contain parent's IS NOT NULL condition.";
		}

		public static class Sybase
		{
			public const string Error_JoinToDerivedTableWithTakeInvalid = "Feature not supported by database: database has issue with JOIN to limited recordset.";
			public const string Error_UpdateWithTopOrderBy              = "Feature not supported by database: UPDATE statement with the TOP + ORDER BY clause.";
			public const string Error_DeleteWithTopOrderBy              = "Feature not supported by database: DELETE statement with the TOP + ORDER BY clause.";
			public const string Error_UpdateWithSkip                    = "Feature not supported by database: UPDATE statement with the Skip.";
			public const string Error_DeleteWithSkip                    = "Feature not supported by database: DELETE statement with the Skip.";
		}

		public static class ClickHouse
		{
			public const string Error_CorrelatedDelete = "Feature not supported by database: Correlated DELETE";
			public const string Error_CorrelatedUpdate = "Feature not supported by database: Correlated UPDATE";
		}

		public static class MySql
		{
			public const string Error_SkipInUpdate = "Feature not supported by database: Skip in UPDATE.";
		}

		public static class SelectDynamic
		{
			public const string Error_DynamicColumnEmptyName      = "Key at index {0} produced an empty dynamic column name.";
			public const string Error_DynamicColumnDuplicateName  = "Duplicate dynamic column name '{0}'.";
			public const string Error_NoDynamicColumnSetter       = "Type '{0}' has no dynamic column setter, so the generated columns would have nowhere to go. Add a member marked with DynamicColumnsStoreAttribute, or configure a setter through DynamicColumnAccessorAttribute or DynamicPropertyAccessors.";
			public const string Error_StaticProjectionNotAnObject = "The static projection must construct an object (new T { ... }).";
			public const string Error_ArgumentDependsOnQuery      = "The '{0}' argument of SelectDynamic must not depend on the query's range variables: the column set is decided when the query is built, not per row.";
			public const string Error_ArgumentIsAQuery            = "The '{0}' argument of SelectDynamic is a query or a deferred sequence, which a sub-query or a compiled query would enumerate on every execution. Materialize it (ToArray, ToList) and pass the collection.";
			public const string Error_ArgumentIsCaptured          = "The '{0}' argument of SelectDynamic reads a captured value that can change after the compiled query is built. Pass it as a parameter of the compiled query.";
			public const string Error_LambdaIsAParameter          = "The '{0}' argument of SelectDynamic cannot be a parameter of a compiled query, which would reuse the first call's lambda. Write the lambda in the query.";
		}

		public static class DynamicColumns
		{
			public const string Error_DynamicColumnShadowsMember = "Dynamic column name '{0}' collides with a member of '{1}', which would be resolved instead of the generated column.";
			public const string Error_NoDynamicColumnsStore      = "Type '{0}' has no member marked with DynamicColumnsStoreAttribute, so its initializer cannot set a dynamic column.";
		}

		public static class Pivot
		{
			public const string Error_UnpivotNeedsColumn            = "An unpivot needs at least one column.";
			public const string Error_UnpivotEmptyColumnName        = "Column name at index {0} is empty.";
			public const string Error_UnpivotColumnSelector         = "Unpivot column selector must be a member access (e.g. x => x.Jan) or a pivot cell read with a name that does not depend on the row, typed by Get<T> or a cast (e.g. x => (decimal?)x.Cells[name]).";
			public const string Error_UnpivotNeedsColumnGroup       = "An unpivot needs at least one column group.";
			public const string Error_UnpivotEmptyGroupName         = "Column group name at index {0} is empty.";
			public const string Error_UnpivotNullGroupColumn        = "Column group '{0}' has a null column selector.";
			public const string Error_UnpivotReadsCompiledArgument  = "An unpivot's column selectors and column groups are read when the query is built, so a compiled query cannot pass them as an argument; its column names and NULL handling can be.";
			public const string Error_PivotTerminalNotAMember       = "'{0}' must be the value of a member or a constructor argument in the projection.";
			public const string Error_PivotChainNotFromGroup        = "'{0}' must be called on a chain started by Pivot on a group.";
			public const string Error_PivotNoTerminal               = "A pivot of a group must end in AsDictionary, AsDynamic or Select.";
			public const string Error_PivotSelectAfterCells         = "Select projects each pivoted value itself, so it cannot follow Cell or Cells.";
			public const string Error_PivotReadsQueryParameter      = "The pivot's {0} is read when the query is built, so it may not read the group or another query parameter.";
			public const string Error_PivotLambdaNotInline          = "The pivot's {0} must be written as an inline lambda.";
			public const string Error_PivotAggregateNotInline       = "A pivot cell's aggregate must be written as an inline lambda; pass one built elsewhere through Cells and PivotCell.Create.";
			public const string Error_PivotArgumentNull             = "The pivot's {0} is null.";
			public const string Error_PivotNeedsCellTemplate        = "A pivot needs at least one cell template.";
			public const string Error_PivotNameFactoryRequired      = "A pivot with more than one cell template needs a name factory on each, so the generated columns can be told apart.";
			public const string Error_PivotValueEmptyName           = "Pivot value '{0}' produced an empty column name.";
			public const string Error_PivotDuplicateName            = "Duplicate pivot column name '{0}'.";
			public const string Error_PivotCellNotFound             = "No pivot cell is named '{0}'.";
			public const string Error_PivotCellType                 = "Pivot cell '{0}' cannot be read as '{1}' in a query.";
			public const string Error_PivotCellNotAColumn           = "Pivot cell '{0}' is not a single column, so it cannot be read where SQL is required.";
			public const string Error_PivotValueNoEquality          = "The pivoted column's type '{0}' has no equality operator, so its rows cannot be matched to the pivot values.";
		}
	}
}
