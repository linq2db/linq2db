namespace LinqToDB.Internal.SqlQuery
{
	/// <summary>
	/// SQL AST node types.
	/// </summary>
	public enum QueryElementType
	{
		SqlField,
		SqlFunction,
		SqlParameter,
		SqlExpression,
		SqlNullabilityExpression,
		SqlAnchor,
		SqlObjectExpression,
		SqlBinaryExpression,
		SqlUnaryExpression,
		SqlValue,
		SqlDataType,
		SqlTable,
		SqlAliasPlaceholder,
		SqlRow,

		NotPredicate,
		TruePredicate,
		FalsePredicate,
		ExprPredicate,
		ExprExprPredicate,
		LikePredicate,
		SearchStringPredicate,
		BetweenPredicate,
		IsNullPredicate,
		IsDistinctPredicate,
		IsTruePredicate,
		InSubQueryPredicate,
		InListPredicate,
		ExistsPredicate,

		SqlQuery,
			Column,
			SearchCondition,
			TableSource,
				JoinedTable,

			SelectClause,
			InsertClause,
			UpdateClause,
				SetExpression,
			FromClause,
			WhereClause,
			HavingClause,
			GroupByClause,
			OrderByClause,
				OrderByItem,
			SetOperator,

		WithClause,
		CteClause,
		SqlCteTable,
		SqlRawSqlTable,
		SqlValuesTable,

		OutputClause,

		SelectStatement,
		InsertStatement,
		InsertOrUpdateStatement,
		UpdateStatement,
		DeleteStatement,
		MergeStatement,
		MultiInsertStatement,
			ConditionalInsertClause,

		CreateTableStatement,
		DropTableStatement,
		TruncateTableStatement,

		SqlTableLikeSource,
		MergeOperationClause,

		GroupingSet,

		Comment,

		SqlExtension,

		/// <summary>
		/// ISqlExpression used in LINQ query directly
		/// </summary>
		SqlInlinedExpression,

		/// <summary>
		/// IToSqlConverter used in LINQ query directly
		/// </summary>
		SqlInlinedToSqlExpression,

		/// <summary>
		/// Custom query extensions, e.g. hints, applied to specific query fragment.
		/// Implemented by <see cref="SqlQuery.SqlQueryExtension"/>.
		/// </summary>
		SqlQueryExtension,

		SqlCast,
		SqlCoalesce,
		SqlCondition,
		SqlCase,
		CompareTo,

		SqlFragment,

		SqlFunctionArgument,
		SqlExtendedFunction,
		SqlWindowOrderItem,
		SqlFrameClause,
		SqlFrameBoundary,

		// TODO: appended here because QueryElementType is public API - inserting mid-enum renumbers every
		// later member and trips ApiCompat CP0011. In v7 move next to SqlCast / SqlCoalesce where it belongs logically.
		SqlConcat,

		// TODO: appended here because QueryElementType is public API - inserting mid-enum renumbers every
		// later member and trips ApiCompat CP0011. In v7 move next to SqlCteTable where they belong logically.
		SqlCteField,
		SqlCteTableField,

		// TODO: appended here because QueryElementType is public API - inserting mid-enum renumbers every
		// later member and trips ApiCompat CP0011. In v7 move next to SqlCast / SqlCoalesce where it belongs logically.
		SqlKeepClause,

		// TODO: appended here because QueryElementType is public API - inserting mid-enum renumbers every
		// later member and trips ApiCompat CP0011. In v7 move next to SqlCast where it belongs logically.
		SqlParameterCast,

		// TODO: appended here because QueryElementType is public API - inserting mid-enum renumbers every
		// later member and trips ApiCompat CP0011. In v7 group these together next to SqlCast.
		SqlInterval,
		SqlIntervalDifference,
		SqlIntervalPart,
		SqlTemporalArithmetic,

		// TODO: appended here because QueryElementType is public API - inserting mid-enum renumbers every
		// later member and trips ApiCompat CP0011. In v7 move next to SqlValue where it belongs logically.
		SqlDefaultValueExpression,

		// Appended for the SqlCommandScenario refactor — enum ordinals are wire-serialized, so new members must stay
		// at the end. Ordered AFTER master's additions so master's already-published ordinals do not shift.
		SqlObjectNameExpression,
		SqlRawStatement,

		// TODO: appended here because QueryElementType is public API - inserting mid-enum renumbers every
		// later member and trips ApiCompat CP0011. In v7 move next to SqlRawSqlTable where it belongs logically.
		SqlDataModificationTable,

		// In v7 group this with the temporal members above.
		SqlTimeZoneConversion,
	}
}
