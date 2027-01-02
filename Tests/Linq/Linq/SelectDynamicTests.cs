using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;

using LinqToDB;
using LinqToDB.Expressions;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class SelectDynamicTests : TestBase
	{
		sealed class Amounts
		{
			// YDB requires every table to have a primary key
			[PrimaryKey(Configuration = ProviderName.Ydb)]
			public int     Id  { get; set; }
			public decimal Usd { get; set; }
			public decimal Eur { get; set; }
		}

		sealed class AmountsDto
		{
			public int Id { get; set; }

			[DynamicColumnsStore]
			public IDictionary<string, object>? Values { get; set; }
		}

		sealed class NoStoreDto
		{
			public int Id { get; set; }
		}

		sealed class GenericNoStoreDto<T>
		{
			public T Id { get; set; } = default!;
		}

		static readonly Amounts[] _data =
		[
			new Amounts { Id = 1, Usd = 10.5m, Eur = 20.25m },
			new Amounts { Id = 2, Usd = 30m,   Eur = 40m    },
		];

		// Rounded, because Sybase.Managed reads a fraction inexactly on .NET 11 (#6593).
		static decimal Fraction(object? cell) => Math.Round(cell.ShouldBeOfType<decimal>(), 10);

		[Test]
		public void ProjectsRuntimeColumnSetIntoStore([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var names = new[] { "Usd", "Eur" };

			var result = t
				.SelectDynamic(
					x => new AmountsDto { Id = x.Id },
					names,
					(x, n) => Sql.Property<decimal>(x, n))
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			result.Count.ShouldBe(2);

			result[0].Id.ShouldBe(1);
			result[0].Values.ShouldNotBeNull();
			Fraction(result[0].Values!["Usd"])
				.ShouldBe(10.5m);
			Fraction(result[0].Values!["Eur"])
				.ShouldBe(20.25m);

			result[1].Id.ShouldBe(2);
			result[1].Values!["Usd"].ShouldBe(30m);
			result[1].Values!["Eur"].ShouldBe(40m);
		}

		/// <summary>A dynamic projection written inline in a sub-query, over a source that is itself a query.</summary>
		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void SelectDynamicInlineInASubQuery([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var names = new[] { "Usd", "Eur" };

			var ids =
				from a in t
				where t.Where(x => x.Id > 0)
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, names, (x, n) => Sql.Property<decimal>(x, n))
					.Any(r => r.Id == a.Id && Sql.Property<decimal>(r, "Eur") > 30)
				select a.Id;

			ids
				.ToArray()
				.ShouldBe(new[] { 2 });
		}

		static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> _currentKeys = new();

		static int CurrentKey(string context) => _currentKeys[context];

		/// <summary>
		/// Written inline in a sub-query, the name selector runs on every execution, so a changed name is another query.
		/// </summary>
		// SQLite only: this pins what the query cache compares, which no provider affects.
		[Test]
		public void InlineSelectDynamicRereadsWhatTheNameSelectorReads([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var factors = new[] { 1, 2 };

			_currentKeys[context] = 2;

			int[] Ids()
			{
				var query =
					from a in t
					where t.Where(x => x.Id > 0)
						.SelectDynamic(x => new AmountsDto { Id = x.Id }, factors, (x, k) => x.Usd * k, k => k == CurrentKey(context) ? "V" : "W" + k)
						.Any(r => r.Id == a.Id && Sql.Property<decimal>(r, "V") > 50)
					select a.Id;

				return query.ToArray();
			}

			Ids()
				.ShouldBe(new[] { 2 });

			_currentKeys[context] = 1;

			Ids()
				.ShouldBeEmpty();
		}

		/// <summary>Written inline in a sub-query, the same key set reuses the query and a set mutated in place does not.</summary>
		// SQLite only: a query-cache test.
		[Test, QueryCacheTest]
		public void InlineSelectDynamicCachesByKeySet([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var factors = new[] { 1, 2 };

			IQueryable<int> Build() =>
				from a in t
				where t.Where(x => x.Id > 0)
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, factors, (x, k) => x.Usd * k, k => "W" + k)
					.Any(r => r.Id == a.Id && Sql.Property<decimal>(r, "W2") > 50)
				select a.Id;

			var probe = Build();
			probe.ClearCache();
			var start = probe.GetCacheMissCount();

			for (var i = 0; i < 4; i++)
			{
				Build()
					.ToArray()
					.ShouldBe(new[] { 2 });
			}

			var misses = probe.GetCacheMissCount() - start;
			misses.ShouldBe(1, "the same key set must reuse the query");

			factors[0] = 2;
			factors[1] = 1;

			Build()
				.ToArray()
				.ShouldBe(new[] { 2 });

			misses = probe.GetCacheMissCount() - start;
			misses.ShouldBe(2, "a set mutated in place must not reuse it");
		}

		/// <summary>
		/// Branches of a set operation with different key sets: each row carries the union of the sets, and a cell its
		/// branch did not select reads as <c>default(TCell)</c>.
		/// </summary>
		[Test]
		public void ConcatOfDifferentColumnSetsMaterializesTheUnion([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var rows = t
				.Where(x => x.Id == 1)
				.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { "Usd" }, (x, n) => Sql.Property<decimal>(x, n))
				.Concat(t
					.Where(x => x.Id == 2)
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { "Eur" }, (x, n) => Sql.Property<decimal>(x, n)))
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			Fraction(rows[0].Values!["Usd"])
				.ShouldBe(10.5m);
			rows[0].Values!["Eur"].ShouldBe(0m);
			rows[1].Values!["Usd"].ShouldBe(0m);
			rows[1].Values!["Eur"].ShouldBe(40m);
		}

		[Test]
		public void ConcatOfDifferentColumnSetsWithNullableCells([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var rows = t
				.Where(x => x.Id == 1)
				.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { 1 }, (x, k) => (decimal?)(x.Usd * k))
				.Concat(t
					.Where(x => x.Id == 2)
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { 2 }, (x, k) => (decimal?)(x.Usd * k)))
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			Fraction(rows[0].Values!["1"])
				.ShouldBe(10.5m);
			rows[0].Values!["2"].ShouldBeNull();
			rows[1].Values!["1"].ShouldBeNull();
			rows[1].Values!["2"].ShouldBe(60m);
		}

		/// <summary>
		/// Branches of <c>Concat</c> putting values of different types under one name: each row reads its own branch's
		/// value, rather than both reading one shared column as either type.
		/// </summary>
		[Test]
		public void ConcatOfOneNameWithDifferentCellTypes([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var rows = t
				.Where(x => x.Id == 1)
				.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { "A" }, (x, n) => x.Usd)
				.Concat(t
					.Where(x => x.Id == 2)
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { "A" }, (x, n) => x.Id))
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			Fraction(rows[0].Values!["A"])
				.ShouldBe(10.5m);
			rows[1].Values!["A"].ShouldBe(2);
		}

		[Test]
		public void ConcatOfOneNameWithNullableAndNonNullableCells([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var rows = t
				.Where(x => x.Id == 1)
				.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { "A" }, (x, n) => x.Usd)
				.Concat(t
					.Where(x => x.Id == 2)
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { "A" }, (x, n) => x.Id == 2 ? (decimal?)null : x.Usd))
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			Fraction(rows[0].Values!["A"])
				.ShouldBe(10.5m);
			rows[1].Values!["A"].ShouldBeNull();
		}

		[Test]
		public void UnionOfOneNameWithNullableAndNonNullableCells([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var rows = t
				.Where(x => x.Id == 1)
				.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { "A" }, (x, n) => x.Usd)
				.Union(t
					.Where(x => x.Id == 2)
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { "A" }, (x, n) => x.Id == 2 ? (decimal?)null : x.Usd))
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			rows.Count.ShouldBe(2);
			Fraction(rows[0].Values!["A"])
				.ShouldBe(10.5m);
			rows[1].Values!["A"].ShouldBeNull();
		}

		/// <summary>Keys passed as a compiled query's parameter: each call gets its own column set.</summary>
		// SQLite only: the SQL is the plain projection ProjectsRuntimeColumnSetIntoStore runs everywhere; this pins how
		// CompiledTable keys the column set.
		[Test]
		public void SelectDynamicInCompiledQuery([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var query = CompiledQuery.Compile((IDataContext dc, int[] factors) => dc
				.GetTable<Amounts>()
				.SelectDynamic(x => new AmountsDto { Id = x.Id }, factors, (x, k) => x.Usd * k));

			var first = query(db, new[] { 1 })
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			first[0].Values!.Keys.ShouldBe(new[] { "1" });

			var second = query(db, new[] { 2, 3 })
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			second[0].Values!.Keys
				.OrderBy(k => k)
				.ShouldBe(new[] { "2", "3" });

			second[0].Values!["3"].ShouldBe(31.5m);

			var third = query(db, new[] { 1 })
				.ToList()
				.OrderBy(r => r.Id)
				.First();

			third.Values!.Keys.ShouldBe(new[] { "1" });
		}

		/// <summary>A value template may pass the key to <c>Sql.Property</c> in a compiled query too.</summary>
		// SQLite only: the SQL is the plain projection ProjectsRuntimeColumnSetIntoStore runs everywhere; this pins how
		// a compiled query builds the template.
		[Test]
		public void SelectDynamicInCompiledQueryWithPropertyTemplate([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var query = CompiledQuery.Compile((IDataContext dc, string[] names) => dc
				.GetTable<Amounts>()
				.SelectDynamic(x => new AmountsDto { Id = x.Id }, names, (x, n) => Sql.Property<decimal>(x, n)));

			var rows = query(db, new[] { "Usd" })
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			rows[0].Values!["Usd"].ShouldBe(10.5m);
		}

		/// <summary>Keys passed to a compiled query as a query are refused as a query, not as a read of the range variables.</summary>
		// SQLite only: the builder throws before the compiled query's SQL is built.
		[Test]
		public void SelectDynamicInCompiledQueryWithQueryKeysThrows([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var query = CompiledQuery.Compile((IDataContext dc, IEnumerable<string> keys) => dc
				.GetTable<Amounts>()
				.SelectDynamic(x => new AmountsDto { Id = x.Id }, keys, (x, n) => n == "Usd" ? x.Usd : x.Eur));

			var keys = t
				.Where(x => x.Id == 1)
				.Select(x => "Usd");

			Assert.That(
				() => query(db, keys)
					.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("is a query"));
		}

		/// <summary>
		/// Keys passed to a compiled query as a deferred sequence over a query are refused too: the compiled query's cache
		/// would keep the sequence, and with it the query and its data context, and run it on every call.
		/// </summary>
		// SQLite only: the builder throws before the compiled query's SQL is built.
		[Test]
		public void SelectDynamicInCompiledQueryWithLazyKeysThrows([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var query = CompiledQuery.Compile((IDataContext dc, IEnumerable<string> keys) => dc
				.GetTable<Amounts>()
				.SelectDynamic(x => new AmountsDto { Id = x.Id }, keys, (x, n) => n == "Usd" ? x.Usd : x.Eur));

			var keys = t
				.Where(x => x.Id == 1)
				.AsEnumerable()
				.Select(x => "Usd");

			Assert.That(
				() => query(db, keys)
					.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("is a query"));
		}

		// SQLite only: the SQL is the plain projection ProjectsRuntimeColumnSetIntoStore runs everywhere; this pins how
		// CompiledTable keys the column set.
		[Test]
		public void SelectDynamicInCompiledQueryWithListKeys([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var query = CompiledQuery.Compile((IDataContext dc, List<string> names) => dc
				.GetTable<Amounts>()
				.SelectDynamic(x => new AmountsDto { Id = x.Id }, names, (x, n) => n == "Usd" ? x.Usd : x.Eur));

			var usd = query(db, new List<string> { "Usd" })
				.ToList()
				.OrderBy(r => r.Id)
				.First();

			usd.Values!["Usd"].ShouldBe(10.5m);

			var both = query(db, new List<string> { "Usd", "Eur" })
				.ToList()
				.OrderBy(r => r.Id)
				.First();

			both.Values!.Keys
				.OrderBy(k => k)
				.ShouldBe(new[] { "Eur", "Usd" });

			both.Values!["Eur"].ShouldBe(20.25m);
		}

		/// <summary>A name selector reading a compiled query's parameter: each value gets its own names.</summary>
		// SQLite only: the SQL is the plain projection ProjectsRuntimeColumnSetIntoStore runs everywhere; this pins how
		// CompiledTable keys the names.
		[Test]
		public void SelectDynamicInCompiledQueryWithNameSelectorParameter([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var factors = new[] { 1, 2 };

			var query = CompiledQuery.Compile((IDataContext dc, int[] keys, string prefix) => dc
				.GetTable<Amounts>()
				.SelectDynamic(x => new AmountsDto { Id = x.Id }, keys, (x, k) => x.Usd * k, k => prefix + k));

			var a = query(db, factors, "a_")
				.ToList()
				.OrderBy(r => r.Id)
				.First();

			a.Values!.Keys
				.OrderBy(k => k)
				.ShouldBe(new[] { "a_1", "a_2" });

			var b = query(db, factors, "b_")
				.ToList()
				.OrderBy(r => r.Id)
				.First();

			b.Values!.Keys
				.OrderBy(k => k)
				.ShouldBe(new[] { "b_1", "b_2" });

			b.Values!["b_2"].ShouldBe(21m);
		}

		/// <summary>
		/// The names are computed when the compiled query is built: the cached query keeps neither the selector nor the
		/// first call's data context alive.
		/// </summary>
		// SQLite only: this pins what the compiled query's cache holds on to, which no provider affects.
		[Test]
		public void CompiledQueryNameSelectorDoesNotRetainTheContext([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var factors = new[] { 1, 2 };

			var query = CompiledQuery.Compile((IDataContext dc, int[] keys, string prefix) => dc
				.GetTable<Amounts>()
				.SelectDynamic(x => new AmountsDto { Id = x.Id }, keys, (x, k) => x.Usd * k, k => prefix + k));

			[MethodImpl(MethodImplOptions.NoInlining)]
			WeakReference RunOnce(string ctx)
			{
				var db = GetDataContext(ctx);

				using (db.CreateLocalTable(_data))
				{
					query(db, factors, "a_")
						.ToList();
				}

				db.Dispose();

				return new WeakReference(db);
			}

			var reference = RunOnce(context);

			for (var i = 0; i < 3; i++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
			}

			reference
				.IsAlive
				.ShouldBeFalse();

			GC.KeepAlive(query);
		}

		/// <summary>
		/// Keys passed to a compiled query as a deferred sequence over a query are refused before the compiled query caches
		/// anything, so it does not keep that query's data context alive.
		/// </summary>
		// SQLite only: this pins what the compiled query's cache holds on to, which no provider affects.
		[Test]
		public void CompiledQueryLazyKeysDoNotRetainTheContext([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var query = CompiledQuery.Compile((IDataContext dc, IEnumerable<string> keys) => dc
				.GetTable<Amounts>()
				.SelectDynamic(x => new AmountsDto { Id = x.Id }, keys, (x, n) => n == "Usd" ? x.Usd : x.Eur));

			[MethodImpl(MethodImplOptions.NoInlining)]
			WeakReference RunOnce(string ctx)
			{
				var db = GetDataContext(ctx);

				using (var t = db.CreateLocalTable(_data))
				{
					var keys = t
						.Where(x => x.Id == 1)
						.AsEnumerable()
						.Select(x => "Usd");

					Assert.That(
						() => query(db, keys)
							.ToList(),
						Throws.TypeOf<LinqToDBException>());
				}

				db.Dispose();

				return new WeakReference(db);
			}

			var reference = RunOnce(context);

			for (var i = 0; i < 3; i++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
			}

			reference
				.IsAlive
				.ShouldBeFalse();

			GC.KeepAlive(query);
		}

		/// <summary>A name selector passed as a compiled query's parameter: each delegate gets its own names.</summary>
		// SQLite only: the SQL is the plain projection ProjectsRuntimeColumnSetIntoStore runs everywhere; this pins how
		// CompiledTable keys the names.
		[Test]
		public void SelectDynamicInCompiledQueryWithNameSelectorDelegate([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var factors = new[] { 1, 2 };

			var query = CompiledQuery.Compile((IDataContext dc, int[] keys, Func<int, string> nameSelector) => dc
				.GetTable<Amounts>()
				.SelectDynamic(x => new AmountsDto { Id = x.Id }, keys, (x, k) => x.Usd * k, nameSelector));

			var first = query(db, factors, k => "x" + k)
				.ToList()
				.OrderBy(r => r.Id)
				.First();

			first.Values!.Keys
				.OrderBy(k => k)
				.ShouldBe(new[] { "x1", "x2" });

			var second = query(db, factors, k => "y" + k)
				.ToList()
				.OrderBy(r => r.Id)
				.First();

			second.Values!.Keys
				.OrderBy(k => k)
				.ShouldBe(new[] { "y1", "y2" });
		}

		/// <summary>
		/// The name selector only runs on the keys, so a read it never reaches does not run either.
		/// </summary>
		// SQLite only: this pins how the selector is evaluated, which no provider affects.
		[Test]
		public void InlineNameSelectorDoesNotRunAReadItNeverReaches([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var factors = new[] { 1, 2 };
			var src     = new List<int> { 1, 2 };
			var lazy    = src.Where(x => 10 / x > 1);

			int[] Ids()
			{
				var query =
					from a in t
					where t.Where(x => x.Id > 0)
						.SelectDynamic(x => new AmountsDto { Id = x.Id }, factors, (x, k) => x.Usd * k, k => k < 0 && lazy.Contains(k) ? "X" : "W" + k)
						.Any(r => r.Id == a.Id && Sql.Property<decimal>(r, "W2") > 50)
					select a.Id;

				return query.ToArray();
			}

			Ids()
				.ShouldBe(new[] { 2 });

			// The selector never reaches the lazy read (every key is >= 0), so making that read throw must not matter.
			src.Add(0);

			Ids()
				.ShouldBe(new[] { 2 });
		}

		/// <summary>The column set is decided once per query, so keys read from an outer row are rejected with a diagnostic.</summary>
		// SQLite only: the builder throws before any SQL is built.
		[Test]
		public void InlineKeysFromOuterRangeVariableThrow([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var query =
				from a in t
				from r in t.Where(x => x.Id == a.Id)
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { a.Id }, (x, k) => x.Usd * k)
				select r.Id;

			Assert.That(
				() => query.ToArray(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("'keys' argument of SelectDynamic must not depend on the query's range variables"));
		}

		// SQLite only: the builder throws before any SQL is built.
		[Test]
		public void InlineNameSelectorFromOuterRangeVariableThrows([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var factors = new[] { 1, 2 };

			var query =
				from a in t
				from r in t.Where(x => x.Id == a.Id)
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, factors, (x, k) => x.Usd * k, k => a.Id + "_" + k)
				select r.Id;

			Assert.That(
				() => query.ToArray(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("'nameSelector' argument of SelectDynamic must not depend on the query's range variables"));
		}

		/// <summary>
		/// Keys that are a query declared as a plain sequence are rejected inline too: they would run on each execution.
		/// </summary>
		// SQLite only: the builder throws before any SQL is built.
		[Test]
		public void InlineKeysHoldingAQueryThrow([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			IEnumerable<int> keys = t.Select(x => x.Id);

			var query =
				from a in t
				where t.Where(x => x.Id > 0)
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, keys, (x, k) => x.Usd * k, k => "W" + k)
					.Any(r => r.Id == a.Id && Sql.Property<decimal>(r, "W2") > 50)
				select a.Id;

			Assert.That(
				() => query.ToArray(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("'keys' argument of SelectDynamic is a query"));
		}

		/// <summary>
		/// Keys that are a deferred sequence over a query are rejected inline: they would run that query on each execution.
		/// </summary>
		// SQLite only: the builder throws before any SQL is built.
		[Test]
		public void InlineKeysLazyOverAQueryThrow([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			IEnumerable<int> keys = t
				.Select(x => x.Id)
				.AsEnumerable()
				.Select(k => k);

			var query =
				from a in t
				where t.Where(x => x.Id > 0)
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, keys, (x, k) => x.Usd * k, k => "W" + k)
					.Any(r => r.Id == a.Id && Sql.Property<decimal>(r, "W2") > 50)
				select a.Id;

			Assert.That(
				() => query.ToArray(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("'keys' argument of SelectDynamic is a query"));
		}

		static IEnumerable<int> Counted(int[] keys, Action onStart)
		{
			onStart();

			foreach (var key in keys)
				yield return key;
		}

		/// <summary>
		/// Deferred keys in a sub-query are refused before they are enumerated, also when the same query is cached for a
		/// collection with the same items.
		/// </summary>
		// SQLite only: the query throws before any SQL is built.
		[Test]
		public void DeferredKeysInASubQueryAreNotEnumerated([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			int[] Run(IEnumerable<int> keys)
			{
				var query =
					from a in t
					where t.Where(x => x.Id > 0)
						.SelectDynamic(x => new AmountsDto { Id = x.Id }, keys, (x, k) => x.Eur * k, k => "Deferred" + k)
						.Any(r => r.Id == a.Id && Sql.Property<decimal>(r, "Deferred2") > 50)
					select a.Id;

				return query.ToArray();
			}

			void AssertRefused()
			{
				var reads = 0;
				var keys  = Counted([1, 2], () => reads++);

				Assert.That(
					() => Run(keys),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains("'keys' argument of SelectDynamic is a query"));

				reads.ShouldBe(0);
			}

			AssertRefused();

			Run([1, 2])
				.ShouldBe(new[] { 2 });

			AssertRefused();
		}

		/// <summary>
		/// Deferred keys passed to a compiled query are refused. The first call does not enumerate them; once the query keys
		/// its cache on the parameter, hashing the key enumerates them once.
		/// </summary>
		// SQLite only: the query throws before any SQL is built.
		[Test]
		public void DeferredKeysInACompiledQueryThrow([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var query = CompiledQuery.Compile((IDataContext dc, IEnumerable<int> keys) => dc
				.GetTable<Amounts>()
				.SelectDynamic(x => new AmountsDto { Id = x.Id }, keys, (x, k) => x.Usd * k));

			void AssertRefused(int expectedReads)
			{
				var reads = 0;
				var keys  = Counted([1, 2], () => reads++);

				Assert.That(
					() => query(db, keys)
						.ToList(),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains("'keys' argument of SelectDynamic is a query"));

				reads.ShouldBe(expectedReads);
			}

			AssertRefused(0);

			query(db, new[] { 1, 2 })
				.ToList()
				.Count
				.ShouldBe(2);

			AssertRefused(1);
		}

		/// <summary>Keys changed in place between two calls of a compiled query; both sets have one hash code.</summary>
		// SQLite only: this pins how CompiledTable keys the column set, which no provider affects.
		[Test]
		public void CompiledQueryFollowsKeysChangedInPlace([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var query = CompiledQuery.Compile((IDataContext dc, int[] keys) => dc
				.GetTable<Amounts>()
				.SelectDynamic(x => new AmountsDto { Id = x.Id }, keys, (x, k) => x.Usd * k));

			var keys = new[] { 1, 398 };

			ColumnNames(query(db, keys))
				.ShouldBe("1,398");

			keys[0] = 2;
			keys[1] = 1;

			ColumnNames(query(db, keys))
				.ShouldBe("1,2");
		}

		static string ColumnNames(IQueryable<AmountsDto> query)
		{
			var row = query
				.ToList()
				.First();

			return string.Join(",", row.Values!.Keys.OrderBy(k => k, StringComparer.Ordinal));
		}

		/// <summary>A key may itself be a collection.</summary>
		// SQLite only: the SQL is the sub-query InlineSelectDynamicCachesByKeySet runs; this pins how inline keys are read.
		[Test]
		public void InlineKeysThatAreLists([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var list = new List<int> { 1, 2 };

			var query =
				from a in t
				where t.Where(x => x.Id > 0)
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { list }, (x, k) => x.Usd * 2, k => "W" + k.Count)
					.Any(r => r.Id == a.Id && Sql.Property<decimal>(r, "W2") > 50)
				select a.Id;

			query
				.ToArray()
				.ShouldBe(new[] { 2 });
		}

		sealed class KeySettings
		{
			public static readonly KeySettings Instance = new();
			public static readonly int[]       Fixed    = [1, 2];

			public static int[] SharedField = [1, 2];

			public static int[] Shared { get; set; } = [1, 2];

			public int[] Keys { get; set; } = [1, 2];

			public int[] GetKeys() => Keys;

			public string Name(int key) => "N" + key + Keys.Length;

			public static int[] GetFixed() => Fixed;

			public static string FixedName(int key) => "N" + key;
		}

		public enum CapturedValue
		{
			Variable,
			VariableInAnArray,
			InstanceMember,
			InstanceMethod,
			StaticField,
			StaticProperty,
			BareConstant,
			VariableInANameSelector,
			InstanceMethodGroup,
		}

		// The tree F# builds for a captured array: the array itself as a constant, without a closure around it.
		static Expression<Func<IDataContext, IQueryable<AmountsDto>>> WithConstantKeys(
			Expression<Func<IDataContext, int[], IQueryable<AmountsDto>>> query,
			int[]                                                         keys)
			=> Expression.Lambda<Func<IDataContext, IQueryable<AmountsDto>>>(
				query.GetBody(query.Parameters[0], Expression.Constant(keys)),
				query.Parameters[0]);

		/// <summary>
		/// A compiled query reads its keys and names when it is built, so a captured value that may change afterwards is
		/// refused rather than left to return an old column set.
		/// </summary>
		// SQLite only: the query throws before any SQL is built.
		[Test]
		public void CompiledQueryRefusesACapturedValue([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] CapturedValue captured)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var keys     = new[] { 1, 2 };
			var key      = 1;
			var prefix   = "W";
			var settings = new KeySettings();

			Func<IDataContext, IQueryable<AmountsDto>> query = captured switch
			{
				CapturedValue.Variable => CompiledQuery.Compile((IDataContext dc) => dc
					.GetTable<Amounts>()
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, keys, (x, k) => x.Usd * k)),
				CapturedValue.VariableInAnArray => CompiledQuery.Compile((IDataContext dc) => dc
					.GetTable<Amounts>()
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { key, 2 }, (x, k) => x.Usd * k)),
				CapturedValue.InstanceMember => CompiledQuery.Compile((IDataContext dc) => dc
					.GetTable<Amounts>()
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, settings.Keys, (x, k) => x.Usd * k)),
				CapturedValue.InstanceMethod => CompiledQuery.Compile((IDataContext dc) => dc
					.GetTable<Amounts>()
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, settings.GetKeys(), (x, k) => x.Usd * k)),
				CapturedValue.StaticField => CompiledQuery.Compile((IDataContext dc) => dc
					.GetTable<Amounts>()
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, KeySettings.SharedField, (x, k) => x.Usd * k)),
				CapturedValue.StaticProperty => CompiledQuery.Compile((IDataContext dc) => dc
					.GetTable<Amounts>()
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, KeySettings.Shared, (x, k) => x.Usd * k)),
				CapturedValue.BareConstant => CompiledQuery.Compile(WithConstantKeys(
					(dc, constant) => dc
						.GetTable<Amounts>()
						.SelectDynamic(x => new AmountsDto { Id = x.Id }, constant, (x, k) => x.Usd * k),
					keys)),
				CapturedValue.VariableInANameSelector => CompiledQuery.Compile((IDataContext dc) => dc
					.GetTable<Amounts>()
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { 1, 2 }, (x, k) => x.Usd * k, k => prefix + k)),
				CapturedValue.InstanceMethodGroup => CompiledQuery.Compile((IDataContext dc) => dc
					.GetTable<Amounts>()
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { 1, 2 }, (x, k) => x.Usd * k, settings.Name)),
				_ => throw new ArgumentOutOfRangeException(nameof(captured)),
			};

			var argument = captured is CapturedValue.VariableInANameSelector or CapturedValue.InstanceMethodGroup ? "nameSelector" : "keys";

			Assert.That(
				() => query(db)
					.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains($"'{argument}' argument of SelectDynamic reads a captured value"));
		}

		public enum FixedValue
		{
			Literals,
			ReadOnlyField,
			MemberOfAReadOnlyField,
			StaticMethod,
			StaticMethodGroup,
			InvariantCulture,
			NestedLambda,
			MethodOfAParameter,
			MemberOfAParameter,
		}

		/// <summary>What a compiled query accepts as keys and names: the counterpart of the refusals above.</summary>
		// SQLite only: the SQL is the plain projection ProjectsRuntimeColumnSetIntoStore runs everywhere; this pins which
		// values the expansion accepts.
		[Test]
		public void CompiledQueryAcceptsAFixedValue([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] FixedValue value)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			Func<IDataContext, KeySettings, IQueryable<AmountsDto>> query = value switch
			{
				FixedValue.Literals => CompiledQuery.Compile((IDataContext dc, KeySettings s) => dc
					.GetTable<Amounts>()
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { 1, 2 }, (x, k) => x.Usd * k, k => "N" + k)),
				FixedValue.ReadOnlyField => CompiledQuery.Compile((IDataContext dc, KeySettings s) => dc
					.GetTable<Amounts>()
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, KeySettings.Fixed, (x, k) => x.Usd * k, k => "N" + k)),
				FixedValue.MemberOfAReadOnlyField => CompiledQuery.Compile((IDataContext dc, KeySettings s) => dc
					.GetTable<Amounts>()
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, KeySettings.Instance.Keys, (x, k) => x.Usd * k, k => "N" + k)),
				FixedValue.StaticMethod => CompiledQuery.Compile((IDataContext dc, KeySettings s) => dc
					.GetTable<Amounts>()
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, KeySettings.GetFixed(), (x, k) => x.Usd * k, k => "N" + k)),
				FixedValue.StaticMethodGroup => CompiledQuery.Compile((IDataContext dc, KeySettings s) => dc
					.GetTable<Amounts>()
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { 1, 2 }, (x, k) => x.Usd * k, KeySettings.FixedName)),
				FixedValue.InvariantCulture => CompiledQuery.Compile((IDataContext dc, KeySettings s) => dc
					.GetTable<Amounts>()
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { 1, 2 }, (x, k) => x.Usd * k, k => "N" + k.ToString(CultureInfo.InvariantCulture.NumberFormat))),
				FixedValue.NestedLambda => CompiledQuery.Compile((IDataContext dc, KeySettings s) => dc
					.GetTable<Amounts>()
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, KeySettings.Fixed.Where(f => f > 0).ToArray(), (x, k) => x.Usd * k, k => "N" + k)),
				FixedValue.MethodOfAParameter => CompiledQuery.Compile((IDataContext dc, KeySettings s) => dc
					.GetTable<Amounts>()
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, s.GetKeys(), (x, k) => x.Usd * k, k => "N" + k)),
				FixedValue.MemberOfAParameter => CompiledQuery.Compile((IDataContext dc, KeySettings s) => dc
					.GetTable<Amounts>()
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, s.Keys, (x, k) => x.Usd * k, k => "N" + k)),
				_ => throw new ArgumentOutOfRangeException(nameof(value)),
			};

			ColumnNames(query(db, new KeySettings()))
				.ShouldBe("N1,N2");
		}

		/// <summary>
		/// A lambda passed as a compiled query's parameter is refused: the query would be built from the first call's lambda
		/// and reuse it for every other one.
		/// </summary>
		// SQLite only: the query throws before any SQL is built.
		[Test]
		public void CompiledQueryRefusesALambdaParameter([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values("staticSelector", "valueTemplate")] string argument)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var withSelector = CompiledQuery.Compile((IDataContext dc, Expression<Func<Amounts, AmountsDto>> selector) => dc
				.GetTable<Amounts>()
				.SelectDynamic(selector, new[] { 1 }, (x, k) => x.Usd * k));

			var withTemplate = CompiledQuery.Compile((IDataContext dc, Expression<Func<Amounts, int, decimal>> template) => dc
				.GetTable<Amounts>()
				.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { 1 }, template));

			IQueryable<AmountsDto> Run()
				=> argument == "staticSelector"
					? withSelector(db, x => new AmountsDto { Id = x.Id })
					: withTemplate(db, (x, k) => x.Usd * k);

			Assert.That(
				() => Run()
					.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains($"'{argument}' argument of SelectDynamic cannot be a parameter of a compiled query"));
		}

		static readonly Amounts[] _equalCells =
		[
			new Amounts { Id = 1, Usd = 10.5m },
			new Amounts { Id = 2, Usd = 2m    },
		];

		/// <summary>The first branch's cell is an <see cref="int"/>, the second's a <see cref="decimal"/>; the cells of row 2 are equal.</summary>
		static (IQueryable<AmountsDto> first, IQueryable<AmountsDto> second) CellsOfDifferentTypes(IQueryable<Amounts> source)
			=> (
				source.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { "A" }, (x, n) => x.Id),
				source.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { "A" }, (x, n) => x.Usd));

		/// <summary>A row of these set operations belongs to both branches, so its cell has no one type to be read as.</summary>
		// SQLite only: the builder throws before any SQL is built.
		[Test]
		public void SetOperationsOfBothBranchesRefuseDifferentCellTypes([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values("Union", "Intersect", "IntersectAll")] string operation)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_equalCells);

			var (first, second) = CellsOfDifferentTypes(t);

			var query = operation switch
			{
				"Union"     => first.Union(second),
				"Intersect" => first.Intersect(second),
				_           => first.IntersectAll(second),
			};

			Assert.That(
				() => query.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("store 'A' in different terms"));
		}

		/// <summary><c>Except</c> returns rows of its first branch only, so they are read with that branch's cell type.</summary>
		// SQLite has a native EXCEPT, SqlCe an emulated one.
		[Test]
		public void ExceptReadsItsFirstBranchCells([IncludeDataSources(true, TestProvName.AllSQLite, ProviderName.SqlCe)] string context, [Values] bool all)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_equalCells);

			var (first, second) = CellsOfDifferentTypes(t);

			var query = all
				? first.ExceptAll(second)
				: first.Except(second);

			var row = query
				.ToList()
				.ShouldHaveSingleItem();

			row.Id.ShouldBe(1);
			row.Values!["A"].ShouldBe(1);
		}

		[Test]
		public void InMemorySourceThrows()
		{
			Assert.That(
				() => _data
					.AsQueryable()
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { "Usd" }, (x, n) => x.Usd),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("'SelectDynamic' called on non-LinqToDB IQueryable"));
		}

		sealed class GenericDto<T>
		{
			public T Id { get; set; } = default!;

			[DynamicColumnsStore]
			public IDictionary<string, object>? Values { get; set; }
		}

		// SQLite only: the call throws before any SQL is built.
		[Test]
		public void NameCollidingWithAMemberOfAGenericResultThrows([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			Assert.That(
				() => t
					.SelectDynamic(x => new GenericDto<int> { Id = x.Id }, new[] { "Id" }, (x, n) => x.Usd),
				Throws.TypeOf<ArgumentException>().With.Message.Contains("collides with a member of 'GenericDto<int>'"));
		}

		/// <summary>A table held in a variable is a source inside a query too, and its keys follow the same rules.</summary>
		// SQLite only: the SQL is the sub-query InlineSelectDynamicCachesByKeySet runs; this pins that the call is not run on
		// its own, which no provider affects.
		[Test]
		public void InlineCallOverATable([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			int[] Run(IEnumerable<int> keys)
			{
				var query =
					from a in t
					where t
						.SelectDynamic(x => new AmountsDto { Id = x.Id }, keys, (x, k) => x.Usd * k, k => "Table" + k)
						.Any(r => r.Id == a.Id && Sql.Property<decimal>(r, "Table2") > 50)
					select a.Id;

				return query.ToArray();
			}

			Run([1, 2])
				.ShouldBe(new[] { 2 });

			var reads = 0;
			var lazy  = Counted([1, 2], () => reads++);

			Assert.That(
				() => Run(lazy),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("'keys' argument of SelectDynamic is a query"));

			reads.ShouldBe(0);
		}

		sealed record ColumnKey(string Column, int Factor);

		/// <summary>
		/// Two key sets that give the same names are still two queries: the key is in the column's value, whatever its type.
		/// </summary>
		// SQLite only: this pins what the query cache compares, which no provider affects.
		[Test]
		public void SameNamesWithOtherKeysAreAnotherQuery([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] bool inline)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			decimal Read<TKey>(TKey key, Expression<Func<Amounts, TKey, decimal>> template)
			{
				var keys = new[] { key };

				if (!inline)
				{
					var row = t
						.SelectDynamic(x => new AmountsDto { Id = x.Id }, keys, template, _ => "Same")
						.ToList()
						.Single(r => r.Id == 2);

					return (decimal)row.Values!["Same"];
				}

				var query =
					from a in t
					from r in t
						.SelectDynamic(x => new AmountsDto { Id = x.Id }, keys, template, _ => "Same")
						.Where(r => r.Id == a.Id)
					where a.Id == 2
					select Sql.Property<decimal>(r, "Same");

				return query.Single();
			}

			Read("Usd", (x, k) => k == "Usd" ? x.Usd : x.Eur)
				.ShouldBe(30m);
			Read("Eur", (x, k) => k == "Usd" ? x.Usd : x.Eur)
				.ShouldBe(40m);

			Read(new ColumnKey("Usd", 2), (x, k) => Sql.Property<decimal>(x, k.Column) * k.Factor)
				.ShouldBe(60m);
			Read(new ColumnKey("Eur", 2), (x, k) => Sql.Property<decimal>(x, k.Column) * k.Factor)
				.ShouldBe(80m);
			Read(new ColumnKey("Eur", 3), (x, k) => Sql.Property<decimal>(x, k.Column) * k.Factor)
				.ShouldBe(120m);
		}

		/// <summary>A collection inside a query is a source like any other.</summary>
		// SQLite only: the SQL is a VALUES source, which EnumerableSourceTests run everywhere.
		[Test]
		public void InMemorySourceInsideAQuery([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var local = _data.ToArray();

			var query =
				from a in t
				where local
					.AsQueryable()
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, new[] { 2 }, (x, k) => x.Usd * k, k => "W" + k)
					.Any(r => r.Id == a.Id && Sql.Property<decimal>(r, "W2") > 50)
				select a.Id;

			query
				.ToArray()
				.ShouldBe(new[] { 2 });
		}

		/// <summary>A materialized collection that is not a list or an array is accepted inline.</summary>
		// SQLite only: the SQL is the sub-query InlineSelectDynamicCachesByKeySet runs; this pins which key collections
		// the builder accepts.
		[Test]
		public void InlineKeysInAHashSet([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var factors = new HashSet<int> { 1, 2 };

			var query =
				from a in t
				where t.Where(x => x.Id > 0)
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, factors, (x, k) => x.Usd * k, k => "W" + k)
					.Any(r => r.Id == a.Id && Sql.Property<decimal>(r, "W2") > 50)
				select a.Id;

			query
				.ToArray()
				.ShouldBe(new[] { 2 });
		}

		[Test]
		public void SelectDynamicOverACorrelatedSource([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var names = new[] { "Usd", "Eur" };

			var correlated =
				from a in t
				from r in t.Where(x => x.Id == a.Id)
					.SelectDynamic(x => new AmountsDto { Id = x.Id }, names, (x, n) => Sql.Property<decimal>(x, n))
				select new { a.Id, Eur = Sql.Property<decimal>(r, "Eur") };

			correlated
				.ToArray()
				.OrderBy(r => r.Id)
				.Select(r => (r.Id, Fraction(r.Eur)))
				.ShouldBe(new (int, decimal)[] { (1, 20.25m), (2, 40m) });
		}

		/// <summary>
		/// A generated name is a store key, not SQL text: quote characters and spaces survive the round trip, and two
		/// names that differ only in such characters stay distinct.
		/// </summary>
		[Test]
		public void NamesNeedNoIdentifierSyntax([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var result = t
				.SelectDynamic(
					x => new AmountsDto { Id = x.Id },
					new[] { "Usd", "Eur" },
					(x, n) => Sql.Property<decimal>(x, n),
					n => n == "Usd" ? "U's \"[D]\"" : "Us D")
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			Fraction(result[0].Values!["U's \"[D]\""])
				.ShouldBe(10.5m);
			Fraction(result[0].Values!["Us D"])
				.ShouldBe(20.25m);
			result[1].Values!["U's \"[D]\""].ShouldBe(30m);
			result[1].Values!["Us D"].ShouldBe(40m);
		}

		// SQLite only: the call throws before any SQL is built.
		[Test]
		public void ResultWithoutStoreThrows([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			// Fails at the call, before the query is enumerated.
			Assert.That(
				() => t
					.SelectDynamic(
						x => new NoStoreDto { Id = x.Id },
						new[] { "Usd" },
						(x, n) => Sql.Property<decimal>(x, n)),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("has no dynamic column setter"));
		}

		const string GenericNoStoreDtoMessage = "Type 'GenericNoStoreDto<int>' has no dynamic column setter, so the generated columns would have nowhere to go. Add a member marked with DynamicColumnsStoreAttribute, or configure a setter through DynamicColumnAccessorAttribute or DynamicPropertyAccessors.";

		// SQLite only: the call throws before any SQL is built.
		[Test]
		public void GenericResultWithoutStoreThrows([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			Assert.That(
				() => t.SelectDynamic(x => new GenericNoStoreDto<int> { Id = x.Id }, new[] { "Usd" }, (x, n) => Sql.Property<decimal>(x, n)),
				Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(GenericNoStoreDtoMessage));
		}

		// SQLite only: the query throws while it is built, before any SQL.
		[Test]
		public void GenericResultWithoutStoreThrowsInASubQuery([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var names = new[] { "Usd" };

			var ids =
				from a in t
				where t
					.Where(x => x.Id == a.Id)
					.SelectDynamic(x => new GenericNoStoreDto<int> { Id = x.Id }, names, (x, n) => n == "Usd" ? x.Usd : x.Eur)
					.Any()
				select a.Id;

			Assert.That(
				() => ids.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(GenericNoStoreDtoMessage));
		}

		/// <summary>
		/// The runtime key set decides the output column set, so two different sets must never share a compiled
		/// query. The <see cref="List{T}"/> legs cover keys that are not an array.
		/// </summary>
		// SQLite only: a query-cache test.
		[Test, QueryCacheTest]
		public void RuntimeColumnSetDiscriminatesQueryCache([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			IQueryable<AmountsDto> Build(IEnumerable<string> names) => t.SelectDynamic(
				x => new AmountsDto { Id = x.Id },
				names,
				(x, n) => Sql.Property<decimal>(x, n));

			var probe = Build(new[] { "Usd" });
			probe.ClearCache();
			var start = probe.GetCacheMissCount();

			_ = Build(new[] { "Usd" })
				.ToSqlQuery();
			_ = Build(new[] { "Usd" })
				.ToSqlQuery();

			var misses = probe.GetCacheMissCount() - start;
			misses.ShouldBe(1, "the same column set must reuse the compiled query");

			_ = Build(new[] { "Usd", "Eur" })
				.ToSqlQuery();

			misses = probe.GetCacheMissCount() - start;
			misses.ShouldBe(2, "a different column set must not reuse it");

			_ = Build(new List<string> { "Usd" })
				.ToSqlQuery();

			misses = probe.GetCacheMissCount() - start;
			misses.ShouldBe(2, "a List with the same content must still hit");

			_ = Build(new List<string> { "Eur" })
				.ToSqlQuery();

			misses = probe.GetCacheMissCount() - start;
			misses.ShouldBe(3, "a List with different content must not collide");
		}

		/// <summary>
		/// Column names are computed when the query is built, and they only affect materialization - the SQL can
		/// be identical. They must still take part in the cache key, or a second query materializes into the
		/// first one's store keys.
		/// </summary>
		// SQLite only: a query-cache test.
		[Test, QueryCacheTest]
		public void ColumnNamesDiscriminateQueryCache([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			IQueryable<AmountsDto> Build(Func<string, string> nameSelector) => t.SelectDynamic(
				x => new AmountsDto { Id = x.Id },
				new[] { "Usd" },
				(x, n) => Sql.Property<decimal>(x, n),
				nameSelector);

			var probe = Build(n => n);
			probe.ClearCache();
			var start = probe.GetCacheMissCount();

			var plain = Build(n => n)
				.ToList();
			var prefixed = Build(n => "c_" + n)
				.ToList();

			var misses = probe.GetCacheMissCount() - start;
			misses.ShouldBe(2);

			plain[0].Values!.ShouldContainKey("Usd");
			prefixed[0].Values!.ShouldContainKey("c_Usd");
			prefixed[0].Values!.ShouldNotContainKey("Usd");
		}

		/// <summary>Same keys, different per-column expression - the template must take part in the cache key.</summary>
		// SQLite only: a query-cache test.
		[Test, QueryCacheTest]
		public void ValueTemplateDiscriminatesQueryCache([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			var probe = t.SelectDynamic(
				x => new AmountsDto { Id = x.Id },
				new[] { "Usd" },
				(x, n) => Sql.Property<decimal>(x, n));

			probe.ClearCache();
			var start = probe.GetCacheMissCount();

			_ = t
				.SelectDynamic(
					x => new AmountsDto { Id = x.Id },
					new[] { "Usd" },
					(x, n) => Sql.Property<decimal>(x, n))
				.ToSqlQuery();

			_ = t
				.SelectDynamic(
					x => new AmountsDto { Id = x.Id },
					new[] { "Usd" },
					(x, n) => Sql.Property<decimal>(x, n) * 2)
				.ToSqlQuery();

			var misses = probe.GetCacheMissCount() - start;
			misses.ShouldBe(2);
		}

		// SQLite only: the call throws before any SQL is built.
		[Test]
		public void DuplicateNameThrows([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			Assert.That(
				() => t
					.SelectDynamic(
						x => new AmountsDto { Id = x.Id },
						new[] { "Usd", "Usd" },
						(x, n) => Sql.Property<decimal>(x, n))
					.ToList(),
				Throws.TypeOf<ArgumentException>().With.Message.Contains("Duplicate dynamic column name"));
		}

		// SQLite only: the call throws before any SQL is built.
		[Test]
		public void EmptyNameThrows([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			Assert.That(
				() => t
					.SelectDynamic(
						x => new AmountsDto { Id = x.Id },
						new[] { "Usd" },
						(x, n) => Sql.Property<decimal>(x, n),
						_ => "")
					.ToList(),
				Throws.TypeOf<ArgumentException>().With.Message.Contains("empty dynamic column name"));
		}

		/// <summary>A generated column named after a real member would be shadowed by it, silently.</summary>
		// SQLite only: the call throws before any SQL is built.
		[Test]
		public void NameCollidingWithAMemberThrows([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_data);

			Assert.That(
				() => t
					.SelectDynamic(
						x => new AmountsDto { Id = x.Id },
						new[] { "Usd" },
						(x, n) => Sql.Property<decimal>(x, n),
						_ => nameof(AmountsDto.Id))
					.ToList(),
				Throws.TypeOf<ArgumentException>().With.Message.Contains("collides with a member"));
		}

		[Table]
		sealed class Balance
		{
			[PrimaryKey(Configuration = ProviderName.Ydb)]
			[Column] public int      Id              { get; set; }
			[Column] public decimal? Currency1Amount { get; set; }
			[Column] public decimal? Currency2Amount { get; set; }
			[Column] public decimal? Currency3Amount { get; set; }

			public static readonly Balance[] Data =
			{
				new() { Id = 1, Currency1Amount = 10.5m },
				new() { Id = 2, Currency2Amount = 20m   },
				new() { Id = 3                          },
				new() { Id = 4, Currency3Amount = 40m   },
			};
		}

		sealed class BalanceDto
		{
			public int Id { get; set; }

			[DynamicColumnsStore]
			public IDictionary<string, object>? Amounts { get; set; }
		}

		static string CurrencyColumn(int currencyId) => "Currency" + currencyId.ToString(CultureInfo.InvariantCulture) + "Amount";

		// The column name has to be a captured local rather than a lambda parameter: ExposeExpressionVisitor
		// evaluates Sql.Property's name argument before any enclosing lambda is substituted, so a name computed
		// from a lambda parameter throws before any builder runs.
		static Expression<Func<BalanceDto, bool>> AmountSet(int currencyId)
		{
			var name = CurrencyColumn(currencyId);

			return r => Sql.Property<decimal?>(r, name) != null;
		}

		// Currency1Amount != null || Currency2Amount != null || ... over whatever the runtime set holds.
		static Expression<Func<BalanceDto, bool>> AnyAmountSet(IEnumerable<int> currencyIds)
			=> currencyIds
				.Select(AmountSet)
				.Aggregate(Or);

		static Expression<Func<T, bool>> Or<T>(Expression<Func<T, bool>> left, Expression<Func<T, bool>> right)
			=> Expression.Lambda<Func<T, bool>>(
				Expression.OrElse(left.Body, right.Body.Replace(right.Parameters[0], left.Parameters[0])),
				left.Parameters[0]);

		/// <summary>
		/// <a href="https://github.com/linq2db/linq2db/discussions/4992">Discussion #4992</a>: one column per
		/// currency, named by a pattern, with the set of currencies known only at runtime - selected into a
		/// single collection property, then filtered by the same test repeated across that runtime set.
		/// </summary>
		[Test]
		public void SelectsRuntimeCurrencyColumns([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(Balance.Data);

			var currencyIds = new[] { 1, 2 };

			var rows = t
				.SelectDynamic(
					x => new BalanceDto { Id = x.Id },
					currencyIds,
					(x, currencyId) => Sql.Property<decimal?>(x, CurrencyColumn(currencyId)),
					CurrencyColumn)
				.Where(AnyAmountSet(currencyIds))
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			// Id 3 has nothing set, and id 4 only has a currency outside the runtime set.
			rows
				.Select(r => r.Id)
				.ShouldBe(new[] { 1, 2 });

			rows[0].Amounts!.Keys
				.OrderBy(k => k, StringComparer.Ordinal)
				.ShouldBe(new[] { "Currency1Amount", "Currency2Amount" });

			Fraction(rows[0].Amounts!["Currency1Amount"])
				.ShouldBe(10.5m);
			rows[0].Amounts!["Currency2Amount"].ShouldBeNull();
			rows[1].Amounts!["Currency2Amount"].ShouldBe(20m);
		}

		/// <summary>
		/// The shape above composes a predicate over the same runtime set that decides the column set, so both
		/// halves have to take part in the query cache key. The predicate must be a hand-built tree: an
		/// <c>Any</c> over the set throws, because <c>Sql.Property</c> is rewritten while the name is still a
		/// bound lambda parameter.
		/// </summary>
		// SQLite only: a query-cache test.
		[Test, QueryCacheTest]
		public void RuntimeCurrencySetDiscriminatesQueryCache([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(Balance.Data);

			IQueryable<BalanceDto> Build(int[] currencyIds) => t
				.SelectDynamic(
					x => new BalanceDto { Id = x.Id },
					currencyIds,
					(x, id) => Sql.Property<decimal?>(x, CurrencyColumn(id)),
					CurrencyColumn)
				.Where(AnyAmountSet(currencyIds));

			var probe = Build(new[] { 1, 2 });
			probe.ClearCache();
			var start = probe.GetCacheMissCount();

			_ = Build(new[] { 1, 2 })
				.ToSqlQuery();
			_ = Build(new[] { 1, 2 })
				.ToSqlQuery();

			var misses = probe.GetCacheMissCount() - start;
			misses.ShouldBe(1, "the same currency set must reuse the compiled query");

			_ = Build(new[] { 1, 3 })
				.ToSqlQuery();

			misses = probe.GetCacheMissCount() - start;
			misses.ShouldBe(2, "a different currency set must not reuse it");

			_ = Build(new[] { 1, 2, 3 })
				.ToSqlQuery();

			misses = probe.GetCacheMissCount() - start;
			misses.ShouldBe(3, "a wider currency set must not reuse it either");

			_ = Build(new[] { 1, 2 })
				.ToSqlQuery();

			misses = probe.GetCacheMissCount() - start;
			misses.ShouldBe(3, "the first set's entry must survive the other two");

			// Both halves track the set - the projected columns and the predicate.
			var sql = Build(new[] { 1, 3 })
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("Currency3Amount");
			sql.ShouldNotContain("Currency2Amount");
		}

		[Table("CustomerCustomValues")]
		sealed class CustomValuesPrototype
		{
			[PrimaryKey(Configuration = ProviderName.Ydb)]
			[Column] public int     Id            { get; set; }
			[Column] public int     CustomerId    { get; set; }
			[Column] public string? WorkLocation  { get; set; }
			[Column] public string? LastContacted { get; set; }

			public static readonly CustomValuesPrototype[] Data =
			{
				new() { Id = 1, CustomerId = 10, WorkLocation = "HQ",     LastContacted = "2024-01-01" },
				new() { Id = 2, CustomerId = 20, WorkLocation = "Remote", LastContacted = "2024-02-02" },
			};
		}

		// The shared model, which knows nothing about the per-customer columns.
		[Table("CustomerCustomValues")]
		sealed class CustomValues
		{
			[Column] public int Id         { get; set; }
			[Column] public int CustomerId { get; set; }
		}

		sealed class CustomValuesDto
		{
			public int CustomerId { get; set; }

			[DynamicColumnsStore]
			public IDictionary<string, object>? Custom { get; set; }
		}

		/// <summary>
		/// <a href="https://github.com/linq2db/linq2db/discussions/4248">Discussion #4248</a>: a table deployed
		/// per customer carries extra columns that are absent from the mapping, and are referred to by name
		/// because they are not known upfront.
		/// </summary>
		[Test]
		public void SelectsColumnsMissingFromTheMapping([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(CustomValuesPrototype.Data);

			var columns = new[] { "WorkLocation", "LastContacted" };

			var rows = db.GetTable<CustomValues>()
				.SelectDynamic(
					x => new CustomValuesDto { CustomerId = x.CustomerId },
					columns,
					(x, name) => Sql.Property<string>(x, name))
				.ToList()
				.OrderBy(r => r.CustomerId)
				.ToList();

			rows.Count.ShouldBe(2);

			rows[0].Custom!["WorkLocation"] .ShouldBe("HQ");
			rows[0].Custom!["LastContacted"].ShouldBe("2024-01-01");
			rows[1].Custom!["WorkLocation"] .ShouldBe("Remote");
			rows[1].Custom!["LastContacted"].ShouldBe("2024-02-02");
		}

		[Table("RawRows")]
		sealed class RawRowPrototype
		{
			[PrimaryKey(Configuration = ProviderName.Ydb)]
			[Column] public int     Id   { get; set; }
			[Column] public string? Name { get; set; }

			public static readonly RawRowPrototype[] Data = { new() { Id = 1, Name = "first" } };
		}

		[Table("RawRows")]
		sealed class RawRow
		{
			[Column] public int Id { get; set; }

			[DynamicColumnsStore]
			public IDictionary<string, object>? Props { get; set; }
		}

		/// <summary>
		/// <a href="https://github.com/linq2db/linq2db/issues/2953">Issue #2953</a>: the wrapper a
		/// <c>FromSql</c> query is built into selects only the mapped columns, so the store stays
		/// <see langword="null"/>. Naming the wanted columns fills it.
		/// </summary>
		// SQLite only: the test embeds literal FromSql text.
		[Test]
		public void SelectsDynamicColumnsOverFromSql([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(RawRowPrototype.Data);

			var rows = db.FromSql<RawRow>("select * from RawRows")
				.SelectDynamic(
					x => new RawRow { Id = x.Id },
					new[] { "Name" },
					(x, name) => Sql.Property<string>(x, name))
				.ToList();

			rows.Count.ShouldBe(1);

			rows[0].Id.ShouldBe(1);
			rows[0].Props!["Name"].ShouldBe("first");
		}
	}
}
