using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	// The value of a dynamic column is read from the item before a provider sees it: SQLite is enough.
	public partial class EnumerableSourceTests
	{
		class DynamicSource
		{
			[Column]              public int                         Id     { get; set; }
			[DynamicColumnsStore] public Dictionary<string, object?> Values { get; set; } = new();
		}

		sealed class DynamicSourceHolder
		{
			public int            Id   { get; set; }
			public DynamicSource? Item { get; set; }
		}

		[DynamicColumnAccessor(GetterMethod = nameof(GetValue), SetterMethod = nameof(SetValue))]
		sealed class DynamicSourceWithAccessor
		{
			readonly Dictionary<string, object?> _values = new();

			[Column] public int Id { get; set; }

			public object? GetValue(string name, object? defaultValue) => _values.TryGetValue(name, out var value) ? value : defaultValue;

			public void SetValue(string name, object? value) => _values[name] = value;
		}

		sealed class DynamicSourceWithoutStore
		{
			[Column] public int Id { get; set; }
		}

		[InheritanceMapping(Code = 1, Type = typeof(DynamicSourceFirst))]
		[InheritanceMapping(Code = 2, Type = typeof(DynamicSourceSecond))]
		class DynamicSourceBase : DynamicSource
		{
			[Column(IsDiscriminator = true)] public int Kind { get; set; }
		}

		sealed class DynamicSourceFirst : DynamicSourceBase;

		sealed class DynamicSourceSecond : DynamicSourceBase;

		static MappingSchema ConfigureDynamicSourceSchema()
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<DynamicSource>()
					.Property(x => Sql.Property<int>(x, "Number"))
					.Property(x => Sql.Property<int?>(x, "Optional"))
				.Entity<DynamicSourceWithAccessor>()
					.Property(x => Sql.Property<string?>(x, "Name"))
				.Entity<DynamicSourceWithoutStore>()
					.Property(x => Sql.Property<int>(x, "Number"))
				.Entity<DynamicSourceBase>()
					.Property(x => Sql.Property<int?>(x, "Common"))
				.Entity<DynamicSourceFirst>()
					.Property(x => Sql.Property<int?>(x, "First"))
				.Entity<DynamicSourceSecond>()
					.Property(x => Sql.Property<int?>(x, "Second"))
				.Build();

			return ms;
		}

		static DynamicSource[] BuildDynamicSources(int seed = 0)
		{
			return
			[
				new DynamicSource { Id = 1, Values = { ["Number"] = seed + 10, ["Optional"] = seed + 100 } },
				new DynamicSource { Id = 2, Values = { ["Number"] = seed + 20, ["Optional"] = null } },
				new DynamicSource { Id = 3 },
			];
		}

		[Test]
		public void DynamicColumn_Projection([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicSourceSchema());

			(int, int, int?)[] Read(DynamicSource[] items)
			{
				return items
					.AsQueryable(db)
					.OrderBy(x => x.Id)
					.Select(x => new
					{
						x.Id,
						Number   = Sql.Property<int>(x, "Number"),
						Optional = Sql.Property<int?>(x, "Optional"),
					})
					.AsEnumerable()
					.Select(x => (x.Id, x.Number, x.Optional))
					.ToArray();
			}

			Read(BuildDynamicSources())
				.ShouldBe([(1, 10, 100), (2, 20, null), (3, 0, null)]);

			// the same query over other items
			Read(BuildDynamicSources(5))
				.ShouldBe([(1, 15, 105), (2, 25, null), (3, 0, null)]);
		}

		[Test]
		public void DynamicColumn_Filter([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicSourceSchema());

			var items = BuildDynamicSources();

			items
				.AsQueryable(db)
				.Where(x => Sql.Property<int>(x, "Number") == 20)
				.Select(x => x.Id)
				.ToArray()
				.ShouldBe([2]);

			items
				.AsQueryable(db)
				.Where(x => Sql.Property<int?>(x, "Optional") == null)
				.OrderBy(x => x.Id)
				.Select(x => x.Id)
				.ToArray()
				.ShouldBe([2, 3]);
		}

		[Test]
		public void DynamicColumn_WholeEntity([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicSourceSchema());

			var result = BuildDynamicSources()
				.AsQueryable(db)
				.OrderBy(x => x.Id)
				.ToArray();

			result
				.Select(x => (x.Id, x.Values["Number"], x.Values["Optional"]))
				.ShouldBe([(1, 10, 100), (2, 20, null), (3, 0, null)]);
		}

		[Test]
		public void DynamicColumn_NestedMember([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicSourceSchema());

			var items = BuildDynamicSources();

			var holders = new[]
			{
				new DynamicSourceHolder { Id = 1, Item = items[0] },
				new DynamicSourceHolder { Id = 2, Item = items[2] },
				new DynamicSourceHolder { Id = 3 },
			};

			holders
				.AsQueryable(db)
				.Where(x => Sql.Property<int>(x.Item, "Number") == 0)
				.Select(x => x.Id)
				.ToArray()
				.ShouldBe([2]);

			holders
				.AsQueryable(db)
				.OrderBy(x => x.Id)
				.Select(x => Sql.Property<int?>(x.Item, "Optional"))
				.ToArray()
				.ShouldBe([100, null, null]);
		}

		// A table reads a column that the mapping does not declare, too.
		[Test]
		public void DynamicColumn_NotDeclared([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicSourceSchema());

			var items = BuildDynamicSources();

			items[0].Values["Other"] = 1;
			items[1].Values["Other"] = 2;

			items
				.AsQueryable(db)
				.OrderBy(x => x.Id)
				.Select(x => Sql.Property<int>(x, "Other"))
				.ToArray()
				.ShouldBe([1, 2, 0]);
		}

		[Test]
		public void DynamicColumn_StoreAccessor([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicSourceSchema());

			var items = new[]
			{
				new DynamicSourceWithAccessor { Id = 1 },
				new DynamicSourceWithAccessor { Id = 2 },
			};

			items[0].SetValue("Name", "one");

			items
				.AsQueryable(db)
				.OrderBy(x => x.Id)
				.Select(x => Sql.Property<string?>(x, "Name"))
				.ToArray()
				.ShouldBe(["one", null]);
		}

		[Test]
		public void DynamicColumn_Parameterize([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicSourceSchema());

			var query = BuildDynamicSources(7000)
				.AsQueryable(db, b => b.Parameterize())
				.OrderBy(x => x.Id)
				.Select(x => Sql.Property<int>(x, "Number"));

			query
				.ToSqlQuery()
				.Sql
				.ShouldNotContain("7010");

			query
				.ToArray()
				.ShouldBe([7010, 7020, 0]);
		}

		[Test]
		public void DynamicColumn_ParameterizeOneColumn([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicSourceSchema());

			var sql = BuildDynamicSources(7000)
				.AsQueryable(db, b => b.Inline().Except(x => Sql.Property<int>(x, "Number")))
				.Select(x => new
				{
					Number   = Sql.Property<int>(x, "Number"),
					Optional = Sql.Property<int?>(x, "Optional"),
				})
				.ToSqlQuery()
				.Sql;

			sql.ShouldNotContain("7010");
			sql.ShouldContain("7100");
		}

		[Test]
		public void DynamicColumn_DerivedType([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicSourceSchema());

			var items = new DynamicSourceBase[]
			{
				new DynamicSourceFirst  { Id = 1, Kind = 1, Values = { ["First"] = 11, ["Second"] = 12 } },
				new DynamicSourceSecond { Id = 2, Kind = 2, Values = { ["First"] = 21, ["Second"] = 22 } },
			};

			items
				.AsQueryable(db)
				.OrderBy(x => x.Id)
				.Select(x => new
				{
					First  = Sql.Property<int?>((DynamicSourceFirst)x, "First"),
					Second = Sql.Property<int?>((DynamicSourceSecond)x, "Second"),
				})
				.AsEnumerable()
				.Select(x => (x.First, x.Second))
				.ShouldBe([(11, null), (null, 22)]);
		}

		[Test]
		public void DynamicColumn_BaseTypeThroughDerived([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicSourceSchema());

			var items = new[] { new DynamicSourceFirst { Id = 1, Kind = 1, Values = { ["Common"] = 10 } } };

			items
				.AsQueryable(db)
				.Select(x => Sql.Property<int?>(x, "Common"))
				.ToArray()
				.ShouldBe([10]);
		}

		// Not implemented. A table gives NULL for a row of another type, the store of the item can have a value of this name.
		[Test]
		public void DynamicColumn_ColumnOfAnotherType([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicSourceSchema());

			var first = new DynamicSourceFirst  { Id = 1, Kind = 1, Values = { ["First"] = 11, ["Second"] = 12 } };
			var other = new DynamicSourceSecond { Id = 2, Kind = 2, Values = { ["First"] = 21, ["Second"] = 22 } };

			AssertRefused<DynamicSourceBase>([first, other], x => Sql.Property<int?>(x, "First") == 21);
			AssertRefused<DynamicSourceBase>([first, other], x => Sql.Property<int?>(x, "First").HasValue);
			AssertRefused<DynamicSourceBase>([first, other], x => Sql.Property<int?>((DynamicSourceFirst)x, "Second") == 12);
			AssertRefused([first], x => Sql.Property<int?>(x, "Second") == 12);

			void AssertRefused<T>(T[] items, Expression<Func<T, bool>> predicate)
				where T : DynamicSourceBase
			{
				var query = items
					.AsQueryable(db)
					.Where(predicate)
					.Select(x => x.Id);

				Assert.That(
					() => query.ToArray(),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"),
					predicate.ToString());
			}
		}

		[Test]
		public void DynamicColumn_WithoutStore([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicSourceSchema());

			var items = new[] { new DynamicSourceWithoutStore { Id = 1 } };

			var query = items
				.AsQueryable(db)
				.Select(x => Sql.Property<int>(x, "Number"));

			const string message = "Tried getting dynamic column value, without setting dynamic column store on type.";

			Assert.That(() => query.ToArray(), Throws.TypeOf<ArgumentException>().With.Message.EqualTo(message));

			// the same error as Insert gives
			Assert.That(() => db.Insert(items[0]), Throws.TypeOf<ArgumentException>().With.Message.EqualTo(message));
		}

		[Test]
		public void DynamicColumn_InvalidValue([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicSourceSchema());

			var items = new (DynamicSource item, Type error)[]
			{
				(new DynamicSource { Id = 1, Values = null! },                 typeof(NullReferenceException)),
				(new DynamicSource { Id = 2, Values = { ["Number"] = null } }, typeof(NullReferenceException)),
				(new DynamicSource { Id = 3, Values = { ["Number"] = 1L } },   typeof(InvalidCastException)),
			};

			foreach (var (item, error) in items)
			{
				var query = new[] { item }
					.AsQueryable(db)
					.Select(x => Sql.Property<int>(x, "Number"));

				Assert.That(() => query.ToArray(), Throws.TypeOf(error), $"query, {item.Id}");

				// the same error as Insert gives
				Assert.That(() => db.Insert(item), Throws.TypeOf(error), $"Insert, {item.Id}");
			}
		}
	}
}
