using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

// ReSharper disable UnusedMember.Local

namespace Tests.Linq
{
	[TestFixture]
	public class FunctionTests : TestBase
	{
		[Test]
		public void Contains1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent where new[] { 1, 2 }.Contains(p.ParentID) select p,
				from p in db.Parent where new[] { 1, 2 }.Contains(p.ParentID) select p);
		}

		[Test]
		public void Contains2([DataSources] string context)
		{
			var arr = new[] { 1, 2 };

			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent where arr.Contains(p.ParentID) select p,
				from p in db.Parent where arr.Contains(p.ParentID) select p);
		}

		[Test]
		public void Contains3([DataSources] string context)
		{
			var n = 2;

			using var data = GetDataContext(context);
			AreEqual(
				from p in Parent
				where new[] { 1, n }.Contains(p.ParentID)
				select p,
				CompiledQuery.Compile<ITestDataContext, IQueryable<Parent>>(db =>
					from p in db.Parent
					where new[] { 1, n }.Contains(p.ParentID)
					select p)(data));
		}

		[Test]
		public void Contains4([DataSources] string context)
		{
			var arr = new[] { 1, 2 };

			using var data = GetDataContext(context);
			AreEqual(
				from p in Parent
				where arr.Contains(p.ParentID)
				select p,
				CompiledQuery.Compile<ITestDataContext, IQueryable<Parent>>(db =>
					from p in db.Parent
					where arr.Contains(p.ParentID)
					select p)(data));
		}

		[Test]
		public void Contains5([DataSources] string context)
		{
			var arr1 = new[] { 1, 2 };
			var arr2 = new[] { 1, 2, 4 };

			var expected1 = from p in Parent where arr1.Contains(p.ParentID) select p;
			var expected2 = from p in Parent where arr2.Contains(p.ParentID) select p;

			using var data = GetDataContext(context);
			var cq = CompiledQuery.Compile<ITestDataContext,int[],IQueryable<Parent>>((db,a) =>
					from p in db.Parent
					where a.Contains(p.ParentID)
					select p);

			AreEqual(expected1, cq(data, arr1));
			AreEqual(expected2, cq(data, arr2));
		}

		[Test]
		public void Contains6([DataSources] string context)
		{
			var arr = new List<int> { 1, 2 };

			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent where arr.Contains(p.ParentID) select p,
				from p in db.Parent where arr.Contains(p.ParentID) select p);
		}

		[Test]
		public void Contains7([DataSources] string context)
		{
			IEnumerable<int> arr = new[] { 1, 2 };

			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent where arr.Contains(p.ParentID) select p,
				from p in db.Parent where arr.Contains(p.ParentID) select p);
		}

		[Test]
		public void ContainsKey1([DataSources] string context)
		{
			var arr = new Dictionary<int,int>
			{
				{ 1, 1 },
				{ 2, 2 },
			};

			using var db = GetDataContext(context);
			AreEqual(
#pragma warning disable CA1841 // Prefer Dictionary.Contains methods : suppressed as we test this method
				from p in Parent where arr.Keys.Contains(p.ParentID) select p,
				from p in db.Parent where arr.Keys.Contains(p.ParentID) select p);
#pragma warning restore CA1841 // Prefer Dictionary.Contains methods
		}

		[Test]
		public void ContainsKey2([DataSources] string context)
		{
			var arr = new Dictionary<int,int>
			{
				{ 1, 1 },
				{ 2, 2 },
			};

			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent where arr.ContainsKey(p.ParentID) select p,
				from p in db.Parent where arr.ContainsKey(p.ParentID) select p);
		}

		[Test]
		public void ContainsValue1([DataSources] string context)
		{
			var arr = new Dictionary<int,int>
			{
				{ 1, 1 },
				{ 2, 2 },
			};

			using var db = GetDataContext(context);
			AreEqual(
#pragma warning disable CA1841 // Prefer Dictionary.Contains methods : suppressed as we test this method
				from p in Parent where arr.Values.Contains(p.ParentID) select p,
				from p in db.Parent where arr.Values.Contains(p.ParentID) select p);
#pragma warning restore CA1841 // Prefer Dictionary.Contains methods
		}

		[Test]
		public void ContainsValue2([DataSources] string context)
		{
			var arr = new Dictionary<int,int>
			{
				{ 1, 1 },
				{ 2, 2 },
			};

			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent where arr.ContainsValue(p.ParentID) select p,
				from p in db.Parent where arr.ContainsValue(p.ParentID) select p);
		}

		[Test]
		public void ContainsKey21([DataSources] string context)
		{
			IDictionary<int,int> arr = new Dictionary<int,int>
			{
				{ 1, 1 },
				{ 2, 2 },
			};

			using var db = GetDataContext(context);
			AreEqual(
#pragma warning disable CA1841 // Prefer Dictionary.Contains methods : suppressed as we test this method
				from p in Parent where arr.Keys.Contains(p.ParentID) select p,
				from p in db.Parent where arr.Keys.Contains(p.ParentID) select p);
#pragma warning restore CA1841 // Prefer Dictionary.Contains methods
		}

		[Test]
		public void ContainsKey22([DataSources] string context)
		{
			IDictionary<int,int> arr = new Dictionary<int,int>
			{
				{ 1, 1 },
				{ 2, 2 },
			};

			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent where arr.ContainsKey(p.ParentID) select p,
				from p in db.Parent where arr.ContainsKey(p.ParentID) select p);
		}

		[Test]
		public void ContainsValue21([DataSources] string context)
		{
			IDictionary<int,int> arr = new Dictionary<int,int>
			{
				{ 1, 1 },
				{ 2, 2 },
			};

			using var db = GetDataContext(context);
			AreEqual(
#pragma warning disable CA1841 // Prefer Dictionary.Contains methods : suppressed as we test this method
				from p in Parent where arr.Values.Contains(p.ParentID) select p,
				from p in db.Parent where arr.Values.Contains(p.ParentID) select p);
#pragma warning restore CA1841 // Prefer Dictionary.Contains methods
		}

		[Test]
		public void ContainsKey31([DataSources] string context)
		{
			IReadOnlyDictionary<int,int> arr = new Dictionary<int,int>
			{
				{ 1, 1 },
				{ 2, 2 },
			};

			using var db = GetDataContext(context);
			AreEqual(
#pragma warning disable CA1841 // Prefer Dictionary.Contains methods : suppressed as we test this method
				from p in Parent where arr.Keys.Contains(p.ParentID) select p,
				from p in db.Parent where arr.Keys.Contains(p.ParentID) select p);
#pragma warning restore CA1841 // Prefer Dictionary.Contains methods
		}

		[Test]
		public void ContainsKey32([DataSources] string context)
		{
			IReadOnlyDictionary<int,int> arr = new Dictionary<int,int>
			{
				{ 1, 1 },
				{ 2, 2 },
			};

			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent where arr.ContainsKey(p.ParentID) select p,
				from p in db.Parent where arr.ContainsKey(p.ParentID) select p);
		}

		[Test]
		public void ContainsValue31([DataSources] string context)
		{
			IReadOnlyDictionary<int,int> arr = new Dictionary<int,int>
			{
				{ 1, 1 },
				{ 2, 2 },
			};

			using var db = GetDataContext(context);
			AreEqual(
#pragma warning disable CA1841 // Prefer Dictionary.Contains methods : suppressed as we test this method
				from p in Parent where arr.Values.Contains(p.ParentID) select p,
				from p in db.Parent where arr.Values.Contains(p.ParentID) select p);
#pragma warning restore CA1841 // Prefer Dictionary.Contains methods
		}

		[Test]
		public void ContainsHashSet1([DataSources] string context)
		{
			var arr = new HashSet<int> { 1, 2 };

			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent where arr.Contains(p.ParentID) select p,
				from p in db.Parent where arr.Contains(p.ParentID) select p);
		}

#if NET8_0_OR_GREATER
		[Test]
		public void ContainsReadOnlySet([DataSources] string context)
		{
			IReadOnlySet<int> arr = new HashSet<int> { 1, 2 };

			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent where arr.Contains(p.ParentID) select p,
				from p in db.Parent where arr.Contains(p.ParentID) select p);
		}
#endif

		[Test]
		public void EmptyContains1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				where Array.Empty<int>().Contains(p.ParentID) || p.ParentID == 2
				select p,
				from p in db.Parent
				where Array.Empty<int>().Contains(p.ParentID) || p.ParentID == 2
				select p);
		}

		[Test]
		public void ContainsString11([DataSources] string context)
		{
			var arr = new List<string> { "John" };

			using var db = GetDataContext(context);
			AreEqual(
				from p in Person where arr.Contains(p.FirstName) select p,
				from p in db.Person where arr.Contains(p.FirstName) select p);
		}

		[Test]
		public void ContainsString12([DataSources] string context)
		{
			var nm = "John";

			using var db = GetDataContext(context);
			AreEqual(
				from p in Person where new List<string> { nm }.Contains(p.FirstName) select p,
				from p in db.Person where new List<string> { nm }.Contains(p.FirstName) select p);
		}

		[Test]
		public void ContainsString13([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Person where new List<string> { "John" }.Contains(p.FirstName) select p,
				from p in db.Person where new List<string> { "John" }.Contains(p.FirstName) select p);
		}

		[Test]
		public void ContainsString21([DataSources] string context)
		{
			var arr = new[] { "John" };

			using var db = GetDataContext(context);
			AreEqual(
				from p in Person where arr.Contains(p.FirstName) select p,
				from p in db.Person where arr.Contains(p.FirstName) select p);
		}

		[Test]
		public void ContainsString22([DataSources] string context)
		{
			var nm = "John";

			using var db = GetDataContext(context);
			AreEqual(
				from p in Person where new[] { nm }.Contains(p.FirstName) select p,
				from p in db.Person where new[] { nm }.Contains(p.FirstName) select p);
		}

		[Test]
		public void ContainsString23([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Person where new[] { "John" }.Contains(p.FirstName) select p,
				from p in db.Person where new[] { "John" }.Contains(p.FirstName) select p);
		}

		[Test]
		public void Equals1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent where p.ParentID.Equals(2) select p,
				from p in db.Parent where p.ParentID.Equals(2) select p);
		}

		[Test]
		public void Equals2([DataSources] string context)
		{
			var child = (from ch in Child where ch.ParentID == 2 select ch).First();

			using var db = GetDataContext(context);
			AreEqual(
				from ch in Child where !ch.Equals(child) select ch,
				from ch in db.Child where !ch.Equals(child) select ch);
		}

		[Test]
		public void Equals3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent where p.Value1.Equals(null) select p,
				from p in db.Parent where p.Value1.Equals(null) select p);
		}

		[Test]
		public void Equals4([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);
			var dd = GetNorthwindAsList(context);
			AreEqual(
				dd.Customer.Where(c => !c.Address!.Equals(null)),
				db.Customer.Where(c => !c.Address!.Equals(null)));
		}

		[Test]
		[NoBaselines("Client-side Guid generation", Configurations = [TestProvName.AllAccessLibRed])]
		public void NewGuid1(
			[DataSources(
				ProviderName.DB2,
				TestProvName.AllYdb,
				TestProvName.AllInformix,
				TestProvName.AllPostgreSQL12Minus,
				TestProvName.AllSQLite,
				TestProvName.AllSapHana,
				TestProvName.AllNativeAccess)]
			string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Types where p.GuidValue != Sql.NewGuid() select p.GuidValue,
				from p in db.Types where p.GuidValue != Sql.NewGuid() select p.GuidValue);
		}

		[Test]
		public void NewGuid2(
			[DataSources(
				ProviderName.DB2,
				TestProvName.AllInformix,
				TestProvName.AllSQLite,
				TestProvName.AllNativeAccess)]
			string context)
		{
			using var db = GetDataContext(context);
			Assert.That((from p in db.Types select Sql.NewGuid()).First(), Is.Not.EqualTo(Guid.Empty));
		}

		[Test]
		public void NewGuidOrder(
			[DataSources(false,
				ProviderName.DB2,
				TestProvName.AllYdb,
				TestProvName.AllInformix,
				TestProvName.AllPostgreSQL,
				TestProvName.AllSQLite,
				TestProvName.AllSapHana,
				TestProvName.AllAccess)]
			string context)
		{
			using var db = (TestDataConnection)GetDataContext(context);
			var query =
				from p in db.Types
				orderby Sql.NewGuid()
				select p.GuidValue;

			_ = query.ToArray();

			Assert.That(db.LastQuery, Does.Contain("ORDER"));
		}

		// Version nibble of a GUID is the first hex digit of its third group (canonical layout),
		// i.e. index 12 of the dash-less "N" form. Works on every TFM (Guid.Version is net9+ only).
		static int GuidVersion(Guid guid) => Convert.ToInt32(guid.ToString("N").Substring(12, 1), 16);

		// Providers with a native server-side UUIDv7 generator. Sql.AsSql forces the value into SQL,
		// so the emitted function call is deterministic and the baseline captures it — that baseline
		// is the SQL-generation assertion that the right server function is used. The returned value
		// itself is non-deterministic, so only its version is asserted.
		[Test]
		public void NewGuid7_Native([IncludeDataSources(true, TestProvName.AllClickHouse, TestProvName.AllDuckDB, TestProvName.AllMariaDB, TestProvName.AllPostgreSQL18Plus)] string context)
		{
			using var db = GetDataContext(context);

			var guid = (from p in db.Types select Sql.AsSql(Sql.NewGuid7())).First();

			Assert.That(guid, Is.Not.EqualTo(Guid.Empty));
			Assert.That(GuidVersion(guid), Is.EqualTo(7));
		}

		// Providers without a native generator fall back to client-side generation, embedding a
		// random literal in the SQL — non-deterministic, so the baseline is disabled.
		[Test]
		[NoBaselines("Non-deterministic UUIDv7 value")]
		public void NewGuid7_Emulated([DataSources(TestProvName.AllClickHouse, TestProvName.AllDuckDB, TestProvName.AllMariaDB, TestProvName.AllPostgreSQL18Plus)] string context)
		{
			using var db = GetDataContext(context);
			var guid = (from p in db.Types select Sql.AsSql(Sql.NewGuid7())).First();

			Assert.That(guid, Is.Not.EqualTo(Guid.Empty));
			Assert.That(GuidVersion(guid), Is.EqualTo(7));
		}

#if NET9_0_OR_GREATER
		[Test]
		public void CreateVersion7_Native([IncludeDataSources(true, TestProvName.AllClickHouse, TestProvName.AllDuckDB, TestProvName.AllMariaDB, TestProvName.AllPostgreSQL18Plus)] string context)
		{
			using var db = GetDataContext(context);

			var guid = (from p in db.Types select Sql.AsSql(Guid.CreateVersion7())).First();

			Assert.That(guid, Is.Not.EqualTo(Guid.Empty));
			Assert.That(guid.Version, Is.EqualTo(7));
		}

		[Test]
		[NoBaselines("Non-deterministic UUIDv7 value")]
		public void CreateVersion7_Emulated([DataSources(TestProvName.AllClickHouse, TestProvName.AllDuckDB, TestProvName.AllMariaDB, TestProvName.AllPostgreSQL18Plus)] string context)
		{
			using var db = GetDataContext(context);
			var guid = (from p in db.Types select Sql.AsSql(Guid.CreateVersion7())).First();

			Assert.That(guid, Is.Not.EqualTo(Guid.Empty));
			Assert.That(guid.Version, Is.EqualTo(7));
		}
#endif

		[Test]
		public void CustomFunc([DataSources] string context)
		{
			Expressions.MapMember<Person>(nameof(CustomFunc), p => p.FullName(), (Expression<Func<Person,string>>)(p => p.LastName + ", " + p.FirstName));

			using var db = GetDataContext(context, new MappingSchema(nameof(CustomFunc)));
			AreEqual(
				from p in Person where p.FullName() == "Pupkin, John" select p.FullName(),
				from p in db.Person where p.FullName() == "Pupkin, John" select p.FullName());
		}

		[Test]
		public void Count1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(
				db.Child.Count(c => c.ParentID == 1), Is.EqualTo(Child.Count(c => c.ParentID == 1)));
		}

		[Test]
		public void Sum1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(
				db.Child.Sum(c => c.ParentID), Is.EqualTo(Child.Sum(c => c.ParentID)));
		}

		[ExpressionMethod("ChildCountExpression")]
		private static int ChildCount(Parent parent)
		{
			throw new ServerSideOnlyException(nameof(ChildCount));
		}

		static Expression ChildCountExpression()
		{
			return
				(Expression<Func<Parent, int>>)
				(p => p.Children.Where(c => c.ParentID > 2).Sum(c => c.ParentID * c.ChildID));
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void Sum2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Parent.Select(p => p.Children.Where(c => c.ParentID > 2).Sum(c => c.ParentID * c.ChildID)),
				db.Parent.Select(p => ChildCount(p)));
		}

		[Test]
		public void CustomAggregate([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				group p by p.ParentID into g
				select new
				{
					sum1 = g.Sum(i => i.Value1) ?? 0,
					sum2 = g.Sum(i => i.Value1) ?? 0,
				},
				from p in db.Parent
				group p by p.ParentID into g
				select new
				{
					sum1 = g.Sum(i => i.Value1) ?? 0,
					sum2 = g.MySum(i => i.Value1) ?? 0,
				});
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6325")]
		public void CustomAggregateWithGroupFilter([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Person
				group p by p.FirstName into g
				where Sql.NotBetween(g.Sum(i => i.ID), 2, 3)
				select new
				{
					g.Key,
					Sum       = g.Sum(i => i.ID),
					Length    = (int?)g.Sum(i => i.LastName.Length),
					KeyLength = (int?)g.Sum(i => i.ID + g.Key.Length),
				},
				from p in db.Person
				group p by p.FirstName into g
				where Sql.NotBetween(g.Sum(i => i.ID), 2, 3)
				select new
				{
					g.Key,
					Sum       = g.MySum(i => i.ID),
					Length    = g.MySum(i => Sql.Length(i.LastName)),
					KeyLength = g.MySum(i => i.ID + Sql.Length(g.Key)),
				});
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6325")]
		public void CustomAggregateWithGroupFilterAfterTake([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				Person
					.GroupBy(p => p.FirstName)
					.Where(g => Sql.NotBetween(g.Sum(i => i.ID), 2, 3))
					.Select(g => new { g.Key, KeyLength = (int?)g.Sum(i => i.ID + g.Key.Length) }),
				db.Person
					.GroupBy(p => p.FirstName)
					.Take(100)
					.Where(g => Sql.NotBetween(g.Sum(i => i.ID), 2, 3))
					.Select(g => new { g.Key, KeyLength = g.MySum(i => i.ID + Sql.Length(g.Key)) }));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6325")]
		public void CustomAggregateWithGroupFilterAfterDistinctProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				Person
					.GroupBy(p => p.FirstName)
					.Where(g => g.Key != "John")
					.Select(g => new { g.Key, KeyLength = (int?)g.Sum(i => i.ID + g.Key.Length) }),
				db.Person
					.GroupBy(p => p.FirstName)
					.Select(g => g)
					.Distinct()
					.Where(g => g.Key != "John")
					.Select(g => new { g.Key, KeyLength = g.MySum(i => i.ID + Sql.Length(g.Key)) }));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6325")]
		public void CustomAggregateOfRowAndComputedKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AreEqual(
				from c in Child
				group c by c.ChildID % 3 into g
				select new
				{
					g.Key,
					Sum         = g.Sum(x => x.ChildID + g.Key),
					SumOfMapped = g.Sum(x => x.ChildID + Math.Abs(g.Key)),
				},
				from c in db.Child
				group c by c.ChildID % 3 into g
				select new
				{
					g.Key,
					Sum         = g.MySum(x => x.ChildID + g.Key),
					SumOfMapped = g.MySum(x => x.ChildID + Abs(g.Key)),
				});

			AreEqual(
				from c in Child
				group c by new { c.ParentID, Odd = c.ChildID % 2 } into g
				select new { g.Key.ParentID, g.Key.Odd, Sum = g.Sum(x => x.ChildID + g.Key.ParentID) },
				from c in db.Child
				group c by new { c.ParentID, Odd = c.ChildID % 2 } into g
				select new { g.Key.ParentID, g.Key.Odd, Sum = g.MySum(x => x.ChildID + g.Key.ParentID) });
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6325")]
		public void CustomAggregateOfRowAndComputedKeyWithGroupFilter([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AreEqual(
				from c in Child
				group c by new { c.ParentID, Odd = c.ChildID % 2 } into g
				where g.Count() != 2
				select new { g.Key.ParentID, g.Key.Odd, Sum = g.Sum(x => x.ChildID + g.Key.ParentID) },
				from c in db.Child
				group c by new { c.ParentID, Odd = c.ChildID % 2 } into g
				where Sql.NotBetween(g.Count(), 2, 2)
				select new { g.Key.ParentID, g.Key.Odd, Sum = g.MySum(x => x.ChildID + g.Key.ParentID) });
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6325")]
		public void GroupExtensionAfterLetReadsKey([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Person
				group p by p.FirstName into g
				select new { Count = g.Count(), Value = g.Key },
				from p in db.Person
				group p by p.FirstName into g
				let count = g.Count()
				select new { Count = count, Value = Sql.Expr<string>($"{g.Key}") });
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6325")]
		public void CustomAggregateAfterLetReadsKey([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from c in Child
				group c by c.ParentID into g
				select new { Count = g.Count(), Sum = g.Sum(x => x.ChildID + g.Key) },
				from c in db.Child
				group c by c.ParentID into g
				let count = g.Count()
				select new { Count = count, Sum = g.MySum(x => x.ChildID + g.Key) });
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6325")]
		public void GroupExtensionReadsProjectedKeyMember([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				Child
					.GroupBy(c => c.ParentID)
					.Select(g => g.Key * 2),
				db.Child
					.GroupBy(c => c.ParentID)
					.Select(g => new { Key = g.Key * 2 })
					.Select(r => Sql.Expr<int>($"{r.Key}")));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6325")]
		public void GroupExtensionReadsProjectedAggregateMember([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				Child
					.GroupBy(c => c.ParentID)
					.Select(g => g.Sum(x => x.ChildID)),
				db.Child
					.GroupBy(c => c.ParentID)
					.Select(g => new { g.Key, ChildID = g.Sum(x => x.ChildID) })
					.Select(r => Sql.Expr<int>($"{r.ChildID}")));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6325")]
		public void CustomAggregateReadsResultSelectorMember([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected = Child
				.GroupBy(c => c.ParentID)
				.Select(g => g.Sum(x => x.ChildID + g.Key * 2))
				.ToList();

			// a member named as the key, as a column of the row, and as neither
			AreEqual(
				expected,
				db.Child
					.GroupBy(c => c.ParentID, (key, g) => new { Key = key * 2, g })
					.Select(r => r.g.MySum(x => x.ChildID + r.Key)));

			AreEqual(
				expected,
				db.Child
					.GroupBy(c => c.ParentID, (key, g) => new { ParentID = key * 2, g })
					.Select(r => r.g.MySum(x => x.ChildID + r.ParentID)));

			AreEqual(
				expected,
				db.Child
					.GroupBy(c => c.ParentID, c => c.ChildID, (key, g) => new { Doubled = key * 2, g })
					.Select(r => r.g.MySum(x => x + r.Doubled)));
		}

		// The resolution is engine behaviour, the same on every provider; a correlated subquery over a grouping is not portable.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6325")]
		public void GroupExtensionReadsKeyOfAnotherGrouping([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				Child
					.GroupBy(c => c.ParentID)
					.Select(g => Child.Where(c => c.ParentID == g.Key + 1).Select(c => (int?)c.ParentID).FirstOrDefault()),
				db.Child
					.GroupBy(c => c.ParentID)
					.Select(g => db.Child.GroupBy(c => c.ParentID).Where(h => h.Key == g.Key + 1).FirstOrDefault()!)
					.Select(h => Sql.Expr<int?>($"{h.Key}")));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6325")]
		public void GroupFilterBeforeLetReadsKey([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from c in Child
				group c by c.ParentID into g
				where g.Count() != 2
				select new { Count = g.Count(), Value = g.Key, Sum = g.Sum(x => x.ChildID + g.Key) },
				from c in db.Child
				group c by c.ParentID into g
				where Sql.NotBetween(g.Count(), 2, 2)
				let count = g.Count()
				select new { Count = count, Value = Sql.Expr<int>($"{g.Key}"), Sum = g.MySum(x => x.ChildID + g.Key) });
		}

		[Test]
		public void GetValueOrDefault([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent where p.Value1.GetValueOrDefault() > 0 select new { Value = p.Value1.GetValueOrDefault() },
				from p in db.Parent where p.Value1.GetValueOrDefault() > 0 select new { Value = p.Value1.GetValueOrDefault() });
		}

		[Test]
		public void AsNullTest([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p1 in Parent
				from p2 in Parent
				where p1.Value1 == p2.Value1
				select p1,
				from p1 in db.Parent
				from p2 in db.Parent
				where p1.Value1 == p2.Value1
				select p1);
		}

		[Test]
		public void AsNotNullTest([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p1 in Parent
				from p2 in Parent
				where p1.Value1 != null && p1.Value1 == p2.Value1
				select p1,
				from p1 in db.Parent
				from p2 in db.Parent
				where Sql.AsNotNull(p1.Value1) == Sql.AsNotNull(p2.Value1)
				select p1);
		}

		[Test]
		public void Between1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				where p.Value1.Between(1, 10)
				select p,
				from p in db.Parent
				where p.Value1.Between(1, 10)
				select p);
		}

		[Test]
		public void Between2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				where p.ParentID.Between(1, 10)
				select p,
				from p in db.Parent
				where p.ParentID.Between(1, 10)
				select p);
		}

		[Test]
		public void BetweenOfNullableValueProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					InRange    = Sql.Between(p.Value1, 1, 3),
					OutOfRange = Sql.NotBetween(p.Value1, 1, 3),
				};

			AssertQuery(query);

			var selectQuery = query.GetSelectQuery();

			selectQuery
				.Find(e => e is SqlPredicate.Between { IsNot: false })
				.ShouldNotBeNull();
			selectQuery
				.Find(e => e is SqlPredicate.Between { IsNot: true })
				.ShouldNotBeNull();
		}

		[Test]
		public void BetweenOfOptionalRowValue([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				join c in db.Child on p.ParentID equals c.ParentID into cs
				from c in cs.DefaultIfEmpty()
				where p.ParentID == 5
				select new
				{
					c.ChildID,
					InRange         = Sql.Between(c.ChildID, 0, 100),
					OutOfRange      = Sql.NotBetween(c.ChildID, 0, 100),
					NullableInRange = Sql.Between((int?)c.ChildID, 0, 100),
					BoundsInRange   = Sql.Between(0, c.ChildID, c.ChildID),
					NullableBounds  = Sql.Between(0, (int?)c.ChildID, (int?)c.ChildID),
				};

			// Parent 5 has no children. A non-nullable operand, the value or a bound, is read as the projection reads ChildID,
			// as 0, the same as `c.ChildID >= 0 && c.ChildID <= 100`; a nullable one keeps the NULL. AssertQuery reads both as
			// 0, so the values are asserted directly.
			var row = query.Single();

			row
				.ChildID
				.ShouldBe(0);
			row
				.InRange
				.ShouldBeTrue();
			row
				.OutOfRange
				.ShouldBeFalse();
			row
				.NullableInRange
				.ShouldBeFalse();
			row
				.BoundsInRange
				.ShouldBeTrue();
			row
				.NullableBounds
				.ShouldBeFalse();
		}

		// Where the call is built is engine behaviour, the same on every provider.
		[Test]
		public void BetweenOfClientValues([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			int  value   = 2;
			int? noValue = null;

			var query =
				from p in db.Parent
				where p.ParentID == 1
				select new
				{
					p.ParentID,
					InRange = Sql.Between(value, 1, 3),
					Negated = !Sql.Between(noValue, 1, 3) ? "a" : "b",
				};

			// Between is server-side only: over client values it is still SQL BETWEEN, where a NULL operand is unknown, so
			// the negation is unknown too and the conditional takes its else branch.
			var row = query.Single();

			row
				.InRange
				.ShouldBeTrue();
			row
				.Negated
				.ShouldBe("b");

			query
				.GetSelectQuery()
				.Find(e => e is SqlPredicate.Between)
				.ShouldNotBeNull();
		}

		[Table]
		sealed class BetweenTargetRow
		{
			[PrimaryKey] public int  Id    { get; set; }
			[Column]     public int  Value { get; set; }
			[Column]     public bool Flag  { get; set; }

			[Column(Length = 1), ValueConverter(ConverterType = typeof(YesNoConverter))]
			public bool YesNo { get; set; }

			[Column(Length = 1), ValueConverter(ConverterType = typeof(YesNoConverter))]
			public bool Marked { get; set; }

			public static readonly BetweenTargetRow[] Data =
			[
				new() { Id = 1, Value = 2 },
				new() { Id = 2, Value = 5 },
			];
		}

		sealed class YesNoConverter() : ValueConverter<bool, string>(b => b ? "Y" : "N", s => s == "Y", false);

		// Which descriptor types the bounds is engine behaviour, and the AST check decides it on any provider.
		[Test]
		public void BetweenProjectedIntoConvertedColumn([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(BetweenTargetRow.Data);

			var low  = 1;
			var high = 3;

			var query =
				from r in table
				orderby r.Id
				select new BetweenTargetRow
				{
					Id     = r.Id,
					Value  = r.Value,
					Flag   = Sql.Between(r.Value, low, high),
					YesNo  = Sql.Between(r.Value, low, high),
					Marked = Sql.NotBetween(r.Value, 1, 3),
				};

			query
				.ToArray()
				.Select(r => new { r.Id, r.Flag, r.YesNo, r.Marked })
				.ShouldBe(new[]
				{
					new { Id = 1, Flag = true,  YesNo = true,  Marked = false },
					new { Id = 2, Flag = false, YesNo = false, Marked = true  },
				});

			// The column the result is assigned to types that result, not the bounds: a constant bound stays a literal rather
			// than becoming a value of the converted column.
			query
				.GetSelectQuery()
				.Find(e => e is SqlPredicate.Between { IsNot: true, Expr2: SqlValue, Expr3: SqlValue })
				.ShouldNotBeNull();
		}

		// Which descriptor types the bounds is engine behaviour, and the SQL check decides it on any provider.
		[Test]
		public void BetweenSetIntoConvertedColumn([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(BetweenTargetRow.Data);

			table
				.Set(r => r.Marked, r => Sql.Between(r.Value, 4, 6))
				.Update();

			// A constant bound stays a literal rather than becoming a value of the column the result is set to.
			GetCurrentBaselines()
				.ShouldContain("BETWEEN 4 AND 6");

			table
				.OrderBy(r => r.Id)
				.Select(r => new { r.Id, r.Marked })
				.ToArray()
				.ShouldBe(new[]
				{
					new { Id = 1, Marked = false },
					new { Id = 2, Marked = true  },
				});
		}

		static int ClientOnlyDouble(int value) => value * 2;

		// No SQL is built for a call with an operand that has no SQL form, so the provider does not matter.
		[Test]
		public void BetweenOfClientOnlyValue([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					InRange = Sql.Between(ClientOnlyDouble(p.ParentID), 3, 8),
				};

			AssertQuery(query);

			var filtered =
				from p in db.Parent
				where Sql.Between(ClientOnlyDouble(p.ParentID), 3, 8)
				select p.ParentID;

			Assert.That(
				() => filtered.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
		}

		[Test]
		public void MatchFtsTest([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			var q = from c in db.Types
					where SqlLite.MatchFts(c, "some*")
					select c;

			// FTS5 required
			//q.ToArray();

			var str = q.ToSqlQuery().Sql;
			Assert.That(str, Does.Contain(" MATCH "));
		}

		[Table]
		sealed class TagsTable
		{
			[Column] public string? Name { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3543")]
		public void SubstringWithNestedIndexOfPositions([IncludeDataSources(true, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var tags = db.CreateLocalTable<TagsTable>();

			(from tag in tags
			 select new
			 {
				 Name = tag.Name!.Substring(tag.Name.IndexOf(".") + 1, tag.Name.IndexOf(".", 5) - tag.Name.IndexOf(".") - 1)
			 }).ToList();
		}

		sealed class DefaultFunctionNullabiityTable
		{
			public int Id     { get; set; }
			public int? Value { get; set; }

			public static readonly DefaultFunctionNullabiityTable[] Data =
			[
				new DefaultFunctionNullabiityTable() { Id = 1, Value = null },
				new DefaultFunctionNullabiityTable() { Id = 2, Value = 0 },
				new DefaultFunctionNullabiityTable() { Id = 3, Value = 1 },
			];
		}

		[Test]
		public void TestDefaultFunctionNullability([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(DefaultFunctionNullabiityTable.Data);

			var ids1 = tb.Where(r => Coalesce(r.Value, 0) != 0).Select(r => r.Id).ToArray();
			var ids2 = tb.Where(r => Coalesce(r.Value, 0) != 1).Select(r => r.Id).ToArray();
			var ids3 = tb.Where(r => Coalesce(r.Value, 0) == 0).Select(r => r.Id).ToArray();
			var ids4 = tb.Where(r => Coalesce(r.Value, 0) == 1).Select(r => r.Id).ToArray();

			using (Assert.EnterMultipleScope())
			{
				Assert.That(ids1, Has.Length.EqualTo(1));
				Assert.That(ids1, Does.Contain(3));

				Assert.That(ids2, Has.Length.EqualTo(2));
				Assert.That(ids2, Does.Contain(1));
				Assert.That(ids2, Does.Contain(2));

				Assert.That(ids3, Has.Length.EqualTo(2));
				Assert.That(ids3, Does.Contain(1));
				Assert.That(ids3, Does.Contain(2));

				Assert.That(ids4, Has.Length.EqualTo(1));
				Assert.That(ids4, Does.Contain(3));
			}
		}

		[Sql.Function("COALESCE", ServerSideOnly = true)]
		static int Coalesce(int? value, int defaultValue) => throw new ServerSideOnlyException(nameof(Coalesce));

		[Sql.Function("Abs", ServerSideOnly = true)]
		static int Abs(int value) => throw new ServerSideOnlyException(nameof(Abs));
	}

	public static class SqlLite
	{
		sealed class MatchBuilder : Sql.IExtensionCallBuilder
		{
			public void Build(Sql.ISqlExtensionBuilder builder)
			{
				var srcExpr = builder.GetExpression("src");
				if (srcExpr == null)
				{
					builder.IsConvertible = false;
					return;
				}

				var newField = new SqlAnchor(srcExpr, SqlAnchor.AnchorKindEnum.TableName);

				builder.AddParameter("table_field", newField);
			}
		}

		[Sql.Extension("{table_field} MATCH {match}", BuilderType = typeof(MatchBuilder), IsPredicate = true)]
		public static bool MatchFts<TEntity>(TEntity src, [ExprParameter]string match)
		{
			throw new ServerSideOnlyException(nameof(MatchFts));
		}
	}

	public static class FunctionExtension
	{
		public static string FullName(this Person person)
		{
			return person.LastName + ", " + person.FirstName;
		}

		[Sql.Function("SUM", ServerSideOnly = true, IsAggregate = true, ArgIndices = new[]{1})]
		public static TItem MySum<TSource,TItem>(this IEnumerable<TSource> src, Expression<Func<TSource,TItem>> value)
		{
			throw new ServerSideOnlyException(nameof(MySum));
		}

	}

}
