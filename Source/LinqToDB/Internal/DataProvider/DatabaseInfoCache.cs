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

		static long _failedDetectionTicks = TimeSpan.FromMinutes(1).Ticks;

		/// <summary>
		/// How long a failed charset read stays the answer for its connection before the next context reads again, and how
		/// long a remote client keeps a server's failed answer before asking again. While it lasts, generated aliases on that
		/// connection keep to ASCII. Default: one minute.
		/// </summary>
		public static TimeSpan FailedDetectionExpiration
		{
			get => TimeSpan.FromTicks(Interlocked.Read(ref _failedDetectionTicks));
			set => Interlocked.Exchange(ref _failedDetectionTicks, value.Ticks);
		}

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
