namespace LinqToDB.DataProvider.DB2
{
	/// <summary>
	/// Identifier quotation logic for SQL generation.
	/// </summary>
	public enum DB2IdentifierQuoteMode
	{
		/// <summary>
		/// Never quote identifiers.
		/// </summary>
		None,
		/// <summary>
		/// Allways quote identifiers.
		/// </summary>
		Quote,
		/// <summary>
		/// Quote identifiers only when it is required according to DB2 identifier quotation rules:
		/// <list type="bullet">
		/// <item>identifier starts with underscore: <c>'_'</c></item>
		/// <item>identifier starts with a digit</item>
		/// <item>identifier contains a character other than <c>A-Z</c>, <c>0-9</c>, <c>_</c>, <c>@</c>, <c>#</c>, <c>$</c></item>
		/// <item>for a name with a dot, other than a column name or alias, this replaces the item above: identifier contains lowercase letter(s) or whitespace character(s), so <c>SCHEMA.TABLE</c> stays two parts</item>
		/// </list>
		/// </summary>
		Auto,
	}
}
