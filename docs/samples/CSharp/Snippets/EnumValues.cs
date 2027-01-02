using System;

using LinqToDB;
using LinqToDB.Mapping;

namespace DocsSamples.Snippets
{
	// <several>
	public enum Size
	{
		[MapValue("S", IsDefault = true)]
		[MapValue("Small")]
		Small,

		[MapValue("L", IsDefault = true)]
		[MapValue("Large")]
		Large,
	}
	// </several>

	// <configuration>
	public enum Answer
	{
		[MapValue(false)]
		[MapValue(ProviderName.Oracle, "N")]
		No,

		[MapValue(true)]
		[MapValue(ProviderName.Oracle, "Y")]
		Yes,
	}
	// </configuration>

	static class EnumValuesSnippets
	{
		static object? Convert(IDataContext db)
		{
			// <convert>
			var value = db.MappingSchema.EnumToValue(Size.Large); // "L"
			// </convert>

			return value;
		}

		static void Names(MappingSchema schema)
		{
			// <names>
			schema.SetDefaultFromEnumType(typeof(Enum), typeof(string));
			// </names>
		}
	}
}
