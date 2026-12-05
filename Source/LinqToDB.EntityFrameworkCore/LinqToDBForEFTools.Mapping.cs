using Microsoft.EntityFrameworkCore;

namespace LinqToDB.EntityFrameworkCore
{
	public partial class LinqToDBForEFTools
	{
		static void InitializeMapping()
		{
			Linq.Expressions.MapMember((DbFunctions f, string m, string p) => f.Like(m, p), (f, m, p) => Sql.Like(m, p));
			// the escape is evaluated on the client, so it must be a constant or a captured value; a column or other
			// server-side expression is not supported and fails with "GetLikeEscape(...) could not be converted to SQL".
			// A null escape stays ESCAPE NULL (no rows), as in EF Core; an empty one means no escape character.
			Linq.Expressions.MapMember(
				(DbFunctions f, string m, string p, string e) => f.Like(m, p, e),
				(f, m, p, e) => e == "" ? Sql.Like(m, p) : Sql.Like(m, p, GetLikeEscape(e)));
		}

		static char? GetLikeEscape(string? escape)
		{
			if (escape == null)
				return null;

			if (escape.Length != 1)
				throw new LinqToDBForEFToolsException($"The escape argument of EF.Functions.Like must be a single character, got '{escape}'.");

			return escape[0];
		}
	}
}
