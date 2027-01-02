using System.Linq;

using LinqToDB;

namespace DocsSamples.Snippets
{
	static class TempTablesSnippets
	{
		static void Mapping(ShopDb db)
		{
			// <mapping>
			var names = new[] { "Desk", "Chair" }.Select(n => new { Name = n });

			using var wanted = db.CreateTempTable(
				names,
				table => table
					.Property(n => n.Name)
						.HasLength(100)
						.IsNotNull(),
				tableName: "Wanted");
			// </mapping>
		}

		static void Options(ShopDb db)
		{
			// <options>
			// ##Numbers: every session of SQL Server can read it
			using var numbers = db.CreateTempTable<Stock>(
				"Numbers",
				tableOptions: TableOptions.IsGlobalTemporaryStructure | TableOptions.CheckExistence);
			// </options>
		}
	}
}
