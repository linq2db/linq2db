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
		// set while the context that keeps the LoadWith of a path is looked for; see ProjectFlags.ForLoadWith for why
		// this is a flag and not a BuildPurpose
		ForLoadWith         = 1 << 12,
		// set while the columns of a row are built for a row that is read later, by another build
		RowReadLater        = 1 << 13,
		// set while the projection of a joined collection is extracted: the join condition filters its rows, so a window
		// function or an aggregate must reach the caller as a column of the query that computes it
		ForJoinedProjection = 1 << 14,
		// set while a value of a row is built, for the values it is made from too: the client can calculate one that is not
		// translated, so a calculation the server does another way is left to it. Cleared where a value has to be in SQL
		ClientCanCalculate  = 1 << 15,
	}
}
