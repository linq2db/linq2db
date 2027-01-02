using LinqToDB.Internal.Common;

using NUnit.Framework;

using Shouldly;

namespace Tests.Common
{
	[TestFixture]
	public class ValueComparerTests
	{
		sealed class TestObject
		{
			public int Id { get; set; }
		}

		interface ITestObject
		{
			public int Id { get; set; }
		}

		[Test]
		public void TestStringNullComparison()
		{
			var comparer = ValueComparer.GetDefaultValueComparer<string>(true);

			string? str1 = null;
			string? str2 = null;

			comparer.GetHashCode(str1).ShouldBe(0);
			comparer.Equals(str1, str2).ShouldBeTrue();
		}

		[Test]
		public void TestObjectNullComparison()
		{
			var comparer = ValueComparer.GetDefaultValueComparer<TestObject>(true);

			TestObject? obj1 = null;
			TestObject? obj2 = null;

			comparer.GetHashCode(obj1).ShouldBe(0);
			comparer.Equals(obj1, obj2).ShouldBeTrue();
		}

		[Test]
		public void TestInterfaceNullComparison()
		{
			var comparer = ValueComparer.GetDefaultValueComparer<TestObject>(true);

			ITestObject? obj1 = null;
			ITestObject? obj2 = null;

			comparer.GetHashCode(obj1).ShouldBe(0);
			comparer.Equals(obj1, obj2).ShouldBeTrue();
		}

		[Test]
		public void TestNullableNullComparison()
		{
			var comparer = ValueComparer.GetDefaultValueComparer<int?>(true);

			int? obj1 = null;
			int? obj2 = null;

			comparer.GetHashCode(obj1).ShouldBe(0);
			comparer.Equals(obj1, obj2).ShouldBeTrue();
		}

		[Test]
		public void TestNullableDoubleComparison()
		{
			var comparer = ValueComparer.GetDefaultValueComparer<double?>(true);

			comparer
				.Equals(null, null)
				.ShouldBeTrue();

			comparer
				.Equals(1.5, null)
				.ShouldBeFalse();

			comparer
				.Equals(1.5, 1.5)
				.ShouldBeTrue();

			comparer
				.Equals(1.5, 2.5)
				.ShouldBeFalse();

			comparer
				.Equals(double.NaN, double.NaN)
				.ShouldBeTrue();

			comparer
				.GetHashCode((double?)null)
				.ShouldBe(0);

			comparer
				.GetHashCode(double.NaN)
				.ShouldBe(comparer.GetHashCode(double.NaN));
		}

		[Test]
		public void TestNullableFloatComparison()
		{
			var comparer = ValueComparer.GetDefaultValueComparer<float?>(true);

			comparer
				.Equals(null, null)
				.ShouldBeTrue();

			comparer
				.Equals(1.5f, null)
				.ShouldBeFalse();

			comparer
				.Equals(1.5f, 1.5f)
				.ShouldBeTrue();

			comparer
				.Equals(1.5f, 2.5f)
				.ShouldBeFalse();

			comparer
				.Equals(float.NaN, float.NaN)
				.ShouldBeTrue();

			comparer
				.GetHashCode((float?)null)
				.ShouldBe(0);

			comparer
				.GetHashCode(float.NaN)
				.ShouldBe(comparer.GetHashCode(float.NaN));
		}
	}
}
