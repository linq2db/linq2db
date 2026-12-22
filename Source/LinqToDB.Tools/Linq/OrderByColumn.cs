using System;

namespace LinqToDB.Tools.Linq
{
	/// <summary>
	/// One item of a sort order applied by
	/// <see cref="ToolsLinqExtensions.OrderByColumns{T, TKey}(System.Linq.IQueryable{T}, System.Collections.Generic.IEnumerable{OrderByColumn}?, System.Linq.Expressions.Expression{Func{T, TKey}})"/>.
	/// A plain settable class, so it binds from JSON or a query string.
	/// </summary>
	public sealed class OrderByColumn
	{
		/// <summary>
		/// Name of a selected member of the projection, or a dot-separated path to a member of a nested projection
		/// (<c>Customer.Name</c>). Matched by the comparer given to <c>OrderByColumns</c>; case-sensitively (ordinal) by default.
		/// </summary>
		public string Name       { get; set; } = null!;

		/// <summary>
		/// When <see langword="true"/>, sorts in descending order.
		/// </summary>
		public bool   Descending { get; set; }
	}
}
