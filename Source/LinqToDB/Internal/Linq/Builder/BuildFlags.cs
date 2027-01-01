using System;

namespace LinqToDB.Internal.Linq.Builder
{
	[Flags]
	enum BuildFlags
	{
		None                = 0,
		ForceParameter      = 1 << 0,
		ForceDefaultIfEmpty = 1 << 1,
		ForSetProjection    = 1 << 2,
		ForKeys             = 1 << 3,
		ForceOuter          = 1 << 4,
		ForExtension        = 1 << 5,
		ForMemberRoot       = 1 << 6,
		FormatAsExpression  = 1 << 7,
		// forces clearing flags
		ResetPrevious       = 1 << 8,
		// set while a member translator translates its own arguments: the translator has already claimed the node,
		// so PreferClientCalculation must not leave an argument client-side
		InsideTranslation   = 1 << 9,
		// set while the operand of a conversion to a nullable type is built: the conversion asks for the NULL, so
		// PreferClientCalculation must not leave the operand client-side
		InsideNullableCast  = 1 << 10,
		// set while a value of the query's projection is built, cleared where the build turns to query structure: a
		// calculation there reads a non-nullable member of an unmatched row as default(T), as the reader does
		ValueOfProjection   = 1 << 11,
		// set while the projection of a joined collection is extracted: the join condition filters its rows, so a window
		// function or an aggregate must reach the caller as a column of the query that computes it
		ForJoinedProjection = 1 << 12,
		// set while the sequence of an eager-loaded collection is expanded: the detail query repeats the outer join, so a
		// value that the join makes NULL on a missing row must stay a reference to the joined side
		ForEagerLoad        = 1 << 13,
	}
}
