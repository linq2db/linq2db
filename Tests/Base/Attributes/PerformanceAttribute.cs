using System;

using NUnit.Framework;

namespace Tests
{
	/// <summary>
	/// Marks a test that bounds wall-clock time (<see cref="TestCategory.Performance"/>). Pair it with <see cref="SkipCIAttribute"/>:
	/// such a bound is unreliable on a shared or parallel runner.
	/// </summary>
	[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
	public sealed class PerformanceAttribute : CategoryAttribute
	{
		public PerformanceAttribute()
			: base(TestCategory.Performance)
		{
		}
	}
}
