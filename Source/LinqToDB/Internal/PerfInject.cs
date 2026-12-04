using System.Runtime.CompilerServices;
using System.Threading;

namespace LinqToDB.Internal
{
	// Sensitivity experiment: a slowdown or allocation of known size injected at one hot place.
	internal static class PerfInject
	{
		public static object? Sink;

		[MethodImpl(MethodImplOptions.NoInlining)]
		public static void Allocate()
		{
			// 24 bytes of array header + 104 bytes of data = 128 bytes per call on x64
			Sink = new byte[104];
		}
	}
}
