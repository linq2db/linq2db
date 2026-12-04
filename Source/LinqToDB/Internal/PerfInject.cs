using System.Runtime.CompilerServices;
using System.Threading;

namespace LinqToDB.Internal
{
	// Sensitivity experiment: a slowdown or allocation of known size injected at one hot place.
	internal static class PerfInject
	{
		const int Iterations = 1600;

		[MethodImpl(MethodImplOptions.NoInlining)]
		public static void Burn()
		{
			Thread.SpinWait(Iterations);
		}
	}
}
