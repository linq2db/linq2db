using System;
using System.Threading;

using LinqToDB;
using LinqToDB.Internal.Common;

using NUnit.Framework;

using Shouldly;

namespace Tests.Common
{
	[TestFixture]
	public class ActivatorExtTests
	{
		sealed class CountingType
		{
			// per test: tests run in parallel
			static readonly AsyncLocal<StrongBox?> _counter = new();

			public sealed class StrongBox
			{
				public int Value;
			}

			public static StrongBox StartCounting() => _counter.Value = new StrongBox();

			public CountingType()
			{
				if (_counter.Value is { } counter)
					Interlocked.Increment(ref counter.Value);
			}

			public CountingType(int value) : this()
			{
			}
		}

		// the type often comes from outside (a remote client's builder, a server's translator type), so a type that is not a T
		// must fail before its constructor runs
		[Test]
		public void TypeIsCheckedBeforeConstruction()
		{
			var counter = CountingType.StartCounting();

			// a type known only at run time, as the callers have it
			var type = typeof(CountingType);

			// control: a matching T constructs
			ActivatorExt.CreateInstance<object>(type)
				.ShouldBeOfType<CountingType>();
			counter.Value.ShouldBe(1);

			Assert.That(() => ActivatorExt.CreateInstance<IDisposable>(type),                                 Throws.TypeOf<LinqToDBException>());
			Assert.That(() => ActivatorExt.CreateInstance<IDisposable>(type, true),                           Throws.TypeOf<LinqToDBException>());
			Assert.That(() => ActivatorExt.CreateInstance<IDisposable>(type, new object?[] { 1 }),            Throws.TypeOf<LinqToDBException>());
			Assert.That(() => type.GetConstructor(Type.EmptyTypes)!.InvokeExt<IDisposable>(null),             Throws.TypeOf<LinqToDBException>());

			counter.Value.ShouldBe(1);
		}
	}
}
