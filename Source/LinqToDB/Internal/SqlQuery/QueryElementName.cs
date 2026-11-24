using System.Globalization;

namespace LinqToDB.Internal.SqlQuery
{
	/// <summary>
	/// Names a query element in an exception message without rendering it. A rendered element is another walk of the same
	/// graph, as large as its expansion (a shared subexpression is written once per parent), and on the server the element
	/// comes from a remote request: a message names the element's kind, and a table's or column's name and source id.
	/// </summary>
	static class QueryElementName
	{
		public static string Of(IQueryElement? element) => element switch
		{
			null                   => "null",
			SqlTable       table   => string.Create(CultureInfo.InvariantCulture, $"table '{table.NameForLogging}' (#{table.SourceID})"),
			ISqlTableSource source => string.Create(CultureInfo.InvariantCulture, $"{source.ElementType} #{source.SourceID}"),
			SqlColumn      column  => string.Create(CultureInfo.InvariantCulture, $"column '{column.RawAlias}' of query #{column.Parent?.SourceID}"),
			SqlField       field   => string.Create(CultureInfo.InvariantCulture, $"field '{field.Name}' of {Of(field.Table)}"),
			SqlCteField    field   => string.Create(CultureInfo.InvariantCulture, $"CTE field '{field.Name}'"),
			_                      => element.ElementType.ToString(),
		};
	}
}
