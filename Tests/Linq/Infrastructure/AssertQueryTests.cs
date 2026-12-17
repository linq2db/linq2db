using System;
using System.Collections.Generic;
using System.Linq;

using LinqToDB;

using NUnit.Framework;

using Tests.Model;

namespace Tests.Infrastructure
{
	/// <summary>
	/// The default comparer <c>AssertQuery</c> and <c>AreEqualWithComparer</c> fall back to when no comparer is passed.
	/// A failed comparison is observed through NUnit's <c>Throws</c> constraint: it runs the delegate in an isolated
	/// context, so the recorded assertion failure does not fail the enclosing test. Shouldly's <c>Should.Throw</c> does not.
	/// </summary>
	[TestFixture]
	public class AssertQueryTests : TestBase
	{
		[Sql.Expression("{0} + 1", ServerSideOnly = true)]
		static int Shifted(int value) => value;

		[Test]
		public void ScalarQuery_WrongValues_Fails([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Person
				.Select(p => Shifted(p.ID));

			Assert.That(() => AssertQuery(query), Throws.TypeOf<AssertionException>());
		}

		[Test]
		public void ScalarUnion_KeepsDistinctRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Person
				.Select(p => p.ID)
				.Union(db.Person.Select(p => p.ID + 100));

			AssertQuery(query);
		}

		[Test]
		public void Scalars_DifferentValues_Fail()
		{
			Assert.That(() => AreEqualWithComparer(new[] { 1 }, new[] { 2 }), Throws.TypeOf<AssertionException>());
			Assert.That(() => AreEqualWithComparer(new[] { Guid.NewGuid() }, new[] { Guid.NewGuid() }), Throws.TypeOf<AssertionException>());
			Assert.That(() => AreEqualWithComparer(new[] { true }, new[] { false }), Throws.TypeOf<AssertionException>());
			Assert.That(() => AreEqualWithComparer(new[] { Gender.Male }, new[] { Gender.Female }), Throws.TypeOf<AssertionException>());
		}

		[Test]
		public void String_SameLengthDifferentValue_Fails()
		{
			Assert.That(() => AreEqualWithComparer(new[] { "ab" }, new[] { "cd" }), Throws.TypeOf<AssertionException>());
		}

		[Test]
		public void NullableScalar_ComparesByValue()
		{
			Assert.That(() => AreEqualWithComparer(new int?[] { 1, null }, new int?[] { 2, null }), Throws.TypeOf<AssertionException>());

			AreEqualWithComparer(new int?[] { 1, null }, new int?[] { null, 1 });
		}

		[Test]
		public void Scalars_EqualValues_Pass()
		{
			AreEqualWithComparer(new[] { 1, 2 }, new[] { 2, 1 });
			AreEqualWithComparer(new[] { "a" }, new[] { "a" });
		}

		[Test]
		public void Decimal_ComparesByValue()
		{
			AreEqualWithComparer(new[] { 2.5m }, new[] { 2.50m });
			AreEqualWithComparer(new decimal?[] { 2.5m, null }, new decimal?[] { 2.50m, null });

			Assert.That(() => AreEqualWithComparer(new[] { 2.5m }, new[] { 2.6m }), Throws.TypeOf<AssertionException>());
		}

		[Test]
		public void Collections_CompareElementWise()
		{
			AreEqualWithComparer(new[] { new List<int> { 1, 2 } }, new[] { new List<int> { 1, 2 } });
			AreEqualWithComparer(new[] { new byte[] { 1, 2 } }, new[] { new byte[] { 1, 2 } });

			Assert.That(() => AreEqualWithComparer(new[] { new byte[] { 1, 2 } }, new[] { new byte[] { 1, 3 } }), Throws.TypeOf<AssertionException>());
			Assert.That(() => AreEqualWithComparer(new[] { new[] { 1, 2 } }, new[] { new[] { 2, 1 } }), Throws.TypeOf<AssertionException>());
		}

		[Test]
		public void SequenceInterface_ComparesElementWise()
		{
			AreEqualWithComparer(new IEnumerable<int>[] { new[] { 1, 2 } }, new IEnumerable<int>[] { new List<int> { 1, 2 } });

			Assert.That(() => AreEqualWithComparer(new IEnumerable<int>[] { new[] { 1, 2 } }, new IEnumerable<int>[] { new[] { 1, 3 } }), Throws.TypeOf<AssertionException>());
		}

		sealed class Node(params Node[] children) : IEnumerable<Node>
		{
			public int Size => children.Length;

			public IEnumerator<Node> GetEnumerator() => ((IEnumerable<Node>)children).GetEnumerator();

			System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
		}

		[Test]
		public void SelfReferentialSequence_ComparesElementWise()
		{
			AreEqualWithComparer(new[] { new Node(new Node()) }, new[] { new Node(new Node()) });

			Assert.That(() => AreEqualWithComparer(new[] { new Node(new Node()) }, new[] { new Node(new Node(), new Node()) }), Throws.TypeOf<AssertionException>());
		}

		[Test]
		public void Entity_ComparesMembers()
		{
			Assert.That(() => AreEqualWithComparer(new[] { new Person(1, "John") }, new[] { new Person(1, "Jane") }), Throws.TypeOf<AssertionException>());

			AreEqualWithComparer(new[] { new Person(1, "John") }, new[] { new Person(1, "John") });
		}

		[ActiveIssue(6179, ErrorMessage = "But was:{0}no exception thrown",
			Details = "The default comparer ignores IGrouping.Key, so groupings with different keys compare equal.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6179")]
		public void GroupingWithDifferentKeysAreNotEqual()
		{
			var expected = new[] { 1, 2 }
				.GroupBy(x => 0)
				.ToArray();

			var actual = new[] { 1, 2 }
				.GroupBy(x => 1)
				.ToArray();

			Assert.That(() => AreEqualWithComparer(expected, actual), Throws.TypeOf<AssertionException>());
		}

		[Test]
		public void DateTime_KeepsMemberComparison()
		{
			var utc   = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
			var local = DateTime.SpecifyKind(utc, DateTimeKind.Local);

			Assert.That(() => AreEqualWithComparer(new[] { utc }, new[] { local }), Throws.TypeOf<AssertionException>());

			AreEqualWithComparer(new DateTime?[] { utc }, new DateTime?[] { local });
		}
	}
}
