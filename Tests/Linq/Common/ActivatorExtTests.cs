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

			// control: a matching T constructs
			ActivatorExt.CreateInstance<object>(typeof(CountingType))
				.ShouldBeOfType<CountingType>();
			counter.Value.ShouldBe(1);

			Assert.That(() => ActivatorExt.CreateInstance<IDisposable>(typeof(CountingType)),                                 Throws.TypeOf<LinqToDBException>());
			Assert.That(() => ActivatorExt.CreateInstance<IDisposable>(typeof(CountingType), true),                           Throws.TypeOf<LinqToDBException>());
			Assert.That(() => ActivatorExt.CreateInstance<IDisposable>(typeof(CountingType), new object?[] { 1 }),            Throws.TypeOf<LinqToDBException>());
			Assert.That(() => typeof(CountingType).GetConstructor(Type.EmptyTypes)!.InvokeExt<IDisposable>(null),             Throws.TypeOf<LinqToDBException>());

			counter.Value.ShouldBe(1);
		}
	}
}
