using System;
using System.Collections.Generic;
using System.Threading;

namespace LinqToDB.Internal.DataProvider
{
	/// <summary>
	/// Maintenance shared by every provider detector's database-facts cache.
	/// </summary>
	public static class DatabaseInfoCache
	{
		static readonly Lock         _sync     = new();
		static readonly List<Action> _clearers = new();

		internal static void Register(Action clear)
		{
			lock (_sync)
				_clearers.Add(clear);
		}

		/// <summary>
		/// Clears the cached database facts of every provider detector.
		/// </summary>
		public static void ClearAll()
		{
			Action[] clearers;

			lock (_sync)
				clearers = _clearers.ToArray();

			foreach (var clear in clearers)
				clear();
		}
	}
}
