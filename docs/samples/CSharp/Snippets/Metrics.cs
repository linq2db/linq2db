using System;
using System.Diagnostics;

using LinqToDB.Metrics;
using LinqToDB.Tools.Activity;

namespace DocsSamples.Snippets.Metrics
{
	// <activity>
	/// <summary>Sends the activities of Linq To DB to OpenTelemetry.</summary>
	public sealed class LinqToDBActivity : ActivityBase
	{
		public const string SourceName = "Shop.LinqToDB";

		static readonly ActivitySource _source = new(SourceName);

		readonly Activity _activity;

		LinqToDBActivity(ActivityID id, Activity activity) : base(id)
		{
			_activity = activity;
		}

		public static IActivity? Create(ActivityID id)
		{
			// null when nobody listens
			var activity = _source.StartActivity(id.ToString());

			return activity == null ? null : new LinqToDBActivity(id, activity);
		}

		public override IActivity AddTag(ActivityTagID key, object? value)
		{
			_activity.SetTag(key.ToString(), value);
			return this;
		}

		public override void Dispose() => _activity.Dispose();
	}
	// </activity>

	static class Use
	{
		static void Register()
		{
			// <register>
			ActivityService.AddFactory(LinqToDBActivity.Create);
			// </register>
		}

		static void Some()
		{
			// <some>
			ActivityService.AddFactory(id =>
				id is ActivityID.CommandExecuteReader or ActivityID.CommandExecuteReaderAsync
					? LinqToDBActivity.Create(id)
					: null);
			// </some>
		}

		static void Report()
		{
			// <report>
			ActivityService.AddFactory(ActivityStatistics.Factory);

			// … run some queries …

			Console.WriteLine(ActivityStatistics.GetReport());
			// </report>
		}
	}
}
