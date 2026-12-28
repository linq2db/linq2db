using System;

namespace LinqToDB.Tools.Linq
{
	/// <summary>
	/// One item of a sort order applied by
	/// <see cref="ToolsLinqExtensions.OrderByColumns{T, TKey}(System.Linq.IQueryable{T}, System.Collections.Generic.IEnumerable{OrderByColumn}?, System.Linq.Expressions.Expression{Func{T, TKey}}, bool)"/>.
	/// A plain settable class, so it binds from JSON or a query string.
	/// </summary>
	public sealed class OrderByColumn
	{
		/// <summary>
		/// Name of a selected member of the projection, or a dotted path that starts at one (<c>Customer.Name</c>)
		/// unless <c>OrderByColumns</c> is called with <c>allowPaths: false</c>. Matched by the comparer given to
		/// <c>OrderByColumns</c>; case-sensitively (ordinal) by default. Names are the member names of the projection
		/// (the properties of its result type), not database column names.
		/// </summary>
		public string Name       { get; set; } = null!;

		/// <summary>
		/// When <see langword="true"/>, sorts in descending order.
		/// </summary>
		public bool   Descending { get; set; }
	}
}
