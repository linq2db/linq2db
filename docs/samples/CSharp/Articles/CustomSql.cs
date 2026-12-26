using System;
using System.Linq;

using LinqToDB;
using LinqToDB.SqlQuery;

namespace DocsSamples.Articles
{
	[Article("custom-sql")]
	public static class CustomSql
	{
		[Sample("inline", Databases = [Db.SqlServer, Db.MySql, Db.Oracle])]
		public static IQueryable Inline(ShopDb db)
		{
			// <sample inline>
			var query =
				from c in db.Customers
				select new
				{
					c.Name,
					Sound = Sql.Expr<string>($"SOUNDEX({c.Name})")
				};
			// </sample>

			return query;
		}

		// <sample function>
		[Sql.Function("GREATEST", ServerSideOnly = true)]
		[Sql.Function(ProviderName.SQLite, "MAX", ServerSideOnly = true)]
		public static decimal Greatest(decimal first, decimal second)
			=> throw new InvalidOperationException("Only for queries.");
		// </sample>

		[Sample("function")]
		public static IQueryable Function(ShopDb db)
		{
			// <sample function>

			var query =
				from p in db.Products
				select new
				{
					p.Name,
					Price = Greatest(p.Price, 50)
				};
			// </sample>

			return query;
		}

		// <sample expression>
		[Sql.Expression(ProviderName.PostgreSQL, "{0} ~ {1}",
			ServerSideOnly = true, IsPredicate = true, Precedence = Precedence.Comparison)]
		[Sql.Expression(ProviderName.MySql, "{0} REGEXP {1}",
			ServerSideOnly = true, IsPredicate = true, Precedence = Precedence.Comparison)]
		[Sql.Expression(ProviderName.Oracle, "REGEXP_LIKE({0}, {1})",
			ServerSideOnly = true, IsPredicate = true)]
		public static bool Matches(string value, string pattern)
			=> throw new InvalidOperationException("Only for queries.");
		// </sample>

		[Sample("expression", Databases = [Db.PostgreSQL, Db.MySql, Db.Oracle])]
		public static IQueryable Expression(ShopDb db)
		{
			// <sample expression>

			var query =
				from p in db.Products
				where Matches(p.Name, "^M.*r$")
				select new { p.Id, p.Name };
			// </sample>

			return query;
		}
	}
}
