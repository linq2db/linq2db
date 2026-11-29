namespace LinqToDB
{
	/// <summary>
	/// NULL handling for the <see cref="LinqExtensions"/> <c>Unpivot</c> overloads that take it. For a multi-value
	/// unpivot a row's value cell is its group of values, and the cell is NULL when every value in the group is NULL.
	/// </summary>
	public enum UnpivotNulls
	{
		/// <summary>Rows whose value cell is NULL are excluded (the SQL <c>UNPIVOT</c> default).</summary>
		ExcludeNulls = 0,

		/// <summary>Rows whose value cell is NULL are kept (the SQL <c>INCLUDE NULLS</c> semantics).</summary>
		IncludeNulls = 1,
	}
}
