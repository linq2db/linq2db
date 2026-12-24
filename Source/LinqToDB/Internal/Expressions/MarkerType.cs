namespace LinqToDB.Internal.Expressions
{
	public enum MarkerType
	{
		None = 0,
		PreferClientSide,
		AggregationFallback,
		ExplicitEagerLoad,
		/// <summary>
		/// The marked expression returns the value of the column it reads, or throws.
		/// </summary>
		CheckedRead,
	}
}
