using System;

namespace LinqToDB.Linq.Translation
{
	[Flags]
	public enum TranslationFlags
	{
		None       = 0,
		Expression = 1,
		Sql        = 1 << 1,
		Expand     = 1 << 2,
		Traverse   = 1 << 3,

		/// <summary>
		/// Set beside <see cref="Sql"/> while a part of a projection is translated: the client calculates what is not. A translator
		/// that returns the member as it is leaves it to the client.
		/// </summary>
		ClientFallback = 1 << 4,
	}
}

