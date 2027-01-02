using LinqToDB.Internal.SqlQuery;

namespace LinqToDB.Internal.Linq.Builder
{
	/// <summary>
	/// Tells whether an aggregate's operand can be NULL in C#, which its SQL alone does not say.
	/// </summary>
	interface IAggregationOperandNullability
	{
		/// <summary>
		/// Whether the C# expression that <paramref name="sql"/> was translated from has a nullable type.
		/// </summary>
		/// <param name="sql">SQL returned by this context's translation.</param>
		/// <returns><see langword="null"/> when <paramref name="sql"/> was not translated here.</returns>
		bool? IsNullableInCSharp(ISqlExpression sql);
	}
}
