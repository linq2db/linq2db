using System;
using System.Collections.Concurrent;

using LinqToDB.Internal.Linq;

namespace LinqToDB.Internal.Common
{
	/// <summary>
	/// A process-wide cache of values that linq2db computes from reflection objects: types, members, generic instantiations.
	/// <see cref="Query.ClearCaches"/> empties every instance, so that a type from a collectible assembly can be unloaded once
	/// the application drops it.
	/// </summary>
	/// <remarks>
	/// Only for computed values: clearing must never lose anything the user configured.
	/// The instance registers itself weakly and keeps its own cleaner alive, so a cache that is a static member of a generic type
	/// closed over a collectible type dies with that type.
	/// </remarks>
	sealed class ReflectionCache<TKey,TValue> : ConcurrentDictionary<TKey,TValue>
		where TKey : notnull
	{
		readonly Action _clear;

		public ReflectionCache()
		{
			_clear = Clear;

			Query.AddWeakCacheCleaner(_clear);
		}
	}
}
