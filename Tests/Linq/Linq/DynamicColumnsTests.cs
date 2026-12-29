using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Common;
using LinqToDB.DataProvider.Firebird;
using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Mapping;
using LinqToDB.Mapping;
using LinqToDB.Metadata;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class DynamicColumnsTests : TestBase
	{
		// Introduced to ensure that we process not only constants in column names
		static string IDColumn        = "ID";
		static string DiagnosisColumn = "Diagnosis";
		static string PatientColumn   = "Patient";

		[Test]
		public void SqlPropertyWithNonDynamicColumn([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var result = db.GetTable<Person>()
					.Where(x => Sql.Property<int>(x, IDColumn) == 1)
					.ToList();

			Assert.That(result, Has.Count.EqualTo(1));
			Assert.That(result.Single().FirstName, Is.EqualTo("John"));
		}

		[Test]
		public void SqlPropertyWithNavigationalNonDynamicColumn([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var result = db.GetTable<Person>()
					.Where(x => Sql.Property<string>(x.Patient, DiagnosisColumn) ==
								"Hallucination with Paranoid Bugs\' Delirium of Persecution")
					.ToList();

			Assert.That(result, Has.Count.EqualTo(1));
			Assert.That(result.Single().FirstName, Is.EqualTo("Tester"));
		}

		[Test]
		public void SqlPropertyWithNonDynamicAssociation([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var result = db.GetTable<Person>()
					.Where(x => Sql.Property<string>(Sql.Property<Patient>(x, PatientColumn), DiagnosisColumn) ==
								"Hallucination with Paranoid Bugs\' Delirium of Persecution")
					.ToList();

			Assert.That(result, Has.Count.EqualTo(1));
			Assert.That(result.Single().FirstName, Is.EqualTo("Tester"));
		}

		[Test]
		public void SqlPropertyWithNonDynamicAssociationViaObject1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var result = db.GetTable<Person>()
					.Where(x => (string)Sql.Property<object>(Sql.Property<object>(x, PatientColumn), DiagnosisColumn) ==
								"Hallucination with Paranoid Bugs\' Delirium of Persecution")
					.ToList();

			Assert.That(result, Has.Count.EqualTo(1));
			Assert.That(result.Single().FirstName, Is.EqualTo("Tester"));
		}

		[Test]
		public void SqlPropertyWithNonDynamicAssociationViaObject2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected = Person.Select(p => p.Patient?.Diagnosis).ToList();
			var result = db.GetTable<Person>()
					.Select(x => Sql.Property<object>(Sql.Property<object>(x, PatientColumn), DiagnosisColumn))
					.ToList();

			Assert.That(result.OrderBy(_ => _ as string).SequenceEqual(expected.OrderBy(_ => _)), Is.True);
		}

		[Test]
		public void SqlPropertyWithDynamicColumn([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicClass());
			var result = db.GetTable<PersonWithDynamicStore>()
					.Where(x => Sql.Property<string>(x, "FirstName") == "John")
					.ToList();

			Assert.That(result, Has.Count.EqualTo(1));
			Assert.That(result.Single().ID, Is.EqualTo(1));
		}

		sealed class QuotedNameRow
		{
			[PrimaryKey] public int     Id     { get; set; }
			             public string? Region { get; set; }
		}

		[ActiveIssue(6022, Configurations = [TestProvName.AllSqlServer, TestProvName.AllSQLite, TestProvName.AllAccess, ProviderName.SqlCe, TestProvName.AllSybase], ErrorMessage = "bracketed.ToList(), Throws.Exception){0}Expected: an exception to be thrown",
			Details = "A [..]-quoted Sql.Property name is passed through unquoted and executes; measured on SqlServer.2022, SQLite, Access.Ace.OleDb, SqlCe, Sybase.Managed")]
		[ActiveIssue(6022, Configurations = [TestProvName.AllDB2, TestProvName.AllSapHana], ErrorMessage = "doubleQuoted.ToList(), Throws.Exception){0}Expected: an exception to be thrown",
			Details = "A \"..\"-quoted Sql.Property name is passed through unquoted and executes; measured on DB2, SAP HANA CI-only")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6022")]
		public void SqlPropertyNameIsAlwaysQuoted([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(
			[
				new QuotedNameRow { Id = 1, Region = "north" },
				new QuotedNameRow { Id = 2, Region = "south" },
			]);

			// a name that looks already quoted must be quoted as a whole, so it is an unknown column and not executable SQL
			var bracketed = tb
				.Select(x => Sql.Property<int>(x, "[Id] + 100"));

			var doubleQuoted = tb
				.Select(x => Sql.Property<int>(x, "\"Id\" + 100"));

			Assert.That(() => bracketed.ToList(), Throws.Exception);
			Assert.That(() => doubleQuoted.ToList(), Throws.Exception);
		}

		[Test]
		public void SqlPropertyWithDynamicAssociation([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicClass());
			var result = db.GetTable<PersonWithDynamicStore>()
					.Where(x => Sql.Property<string>(Sql.Property<Patient>(x, PatientColumn), DiagnosisColumn) ==
								"Hallucination with Paranoid Bugs\' Delirium of Persecution")
					.ToList();

			Assert.That(result, Has.Count.EqualTo(1));
			Assert.That(result.Single().ID, Is.EqualTo(2));
		}

		[Test]
		public void SqlPropertySelectAll([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicClass());
			var expected = Person.Select(p => p.FirstName).ToList();
			var result = db.GetTable<PersonWithDynamicStore>().ToList().Select(p => p.ExtendedProperties["FirstName"]).ToList();

			Assert.That(result.SequenceEqual(expected), Is.True);
		}

		[Test]
		public void SqlPropertySelectOne([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicClass());
			var expected = Person.Select(p => p.FirstName).ToList();
			var result = db.GetTable<PersonWithDynamicStore>()
					.Select(x => Sql.Property<string>(x, "FirstName"))
					.ToList();

			Assert.That(result.SequenceEqual(expected), Is.True);
		}

		[Test]
		public void SqlPropertySelectProject([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicClass());
			var expected = Person.Select(p => new
			{
				PersonId = p.ID,
				Name = p.FirstName
			}).ToList();

			var result = db.GetTable<PersonWithDynamicStore>()
					.Select(x => new
					{
						PersonId = x.ID,
						Name = Sql.Property<string>(x, "FirstName")
					})
					.ToList();

			Assert.That(result.SequenceEqual(expected), Is.True);
		}

		[Test]
		public void SqlPropertySelectAssociated([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicClass());
			var expected = Person.Select(p => p.Patient?.Diagnosis).ToList();

			var result = db.GetTable<PersonWithDynamicStore>()
					.Select(x => Sql.Property<string>(Sql.Property<Patient>(x, PatientColumn), DiagnosisColumn))
					.ToList();

			Assert.That(result.OrderBy(_ => _).SequenceEqual(expected.OrderBy(_ => _)), Is.True);
		}

		[Test]
		public void SqlPropertyWhere([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicClass());
			var expected = Person.Where(p => p.FirstName == "John").Select(p => p.ID).ToList();
			var result = db.GetTable<PersonWithDynamicStore>()
					.Where(x => Sql.Property<string>(x, "FirstName") == "John")
					.Select(x => x.ID)
					.ToList();

			Assert.That(result.SequenceEqual(expected), Is.True);
		}

		[Test]
		public void SqlPropertyWhereAssociated([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicClass());
			var expected = Person.Where(p => p.Patient?.Diagnosis != null).Select(p => p.ID).ToList();
			var result = db.GetTable<PersonWithDynamicStore>()
					.Where(x => Sql.Property<string>(Sql.Property<Patient>(x, PatientColumn), DiagnosisColumn) != null)
					.Select(x => x.ID)
					.ToList();

			Assert.That(result.SequenceEqual(expected), Is.True);
		}

		[Test]
		public void SqlPropertyOrderBy([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicClass());
			var expected = Person.OrderByDescending(p => p.FirstName).Select(p => p.ID).ToList();
			var result = db.GetTable<PersonWithDynamicStore>()
					.OrderByDescending(x => Sql.Property<string>(x, "FirstName"))
					.Select(x => x.ID)
					.ToList();

			Assert.That(result.SequenceEqual(expected), Is.True);
		}

		[Test]
		public void SqlPropertyOrderByAssociated([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicClass());
			var expected = Person.OrderBy(p => p.Patient?.Diagnosis).Select(p => p.ID).ToList();
			var result = db.GetTable<PersonWithDynamicStore>()
					.OrderBy(x => Sql.Property<string>(Sql.Property<Patient>(x, PatientColumn), DiagnosisColumn))
					.Select(x => x.ID)
					.ToList();

			Assert.That(result.OrderBy(_ => _).SequenceEqual(expected.OrderBy(_ => _)), Is.True);
		}

		[Test]
		public void SqlPropertyGroupBy([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicClass());
			var expected = Person.GroupBy(p => p.FirstName).Select(p => new {p.Key, Count = p.Count()}).ToList();
			var result = db.GetTable<PersonWithDynamicStore>()
					.GroupBy(x => Sql.Property<string>(x, "FirstName"))
					.Select(p => new {p.Key, Count = p.Count()})
					.ToList();

			Assert.That(result.OrderBy(_ => _.Key).SequenceEqual(expected.OrderBy(_ => _.Key)), Is.True);
		}

		[Test]
		public void SqlPropertyGroupByAssociated([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicClass());
			var expected = Person.GroupBy(p => p.Patient?.Diagnosis).Select(p => new {p.Key, Count = p.Count()}).ToList();
			var result   = db.GetTable<PersonWithDynamicStore>()
					.GroupBy(x => Sql.Property<string?>(Sql.Property<Patient>(x, PatientColumn), DiagnosisColumn))
					.Select(p => new { p.Key, Count = p.Count() })
					.ToList();

			Assert.That(result.OrderBy(_ => _.Key).SequenceEqual(expected.OrderBy(_ => _.Key)), Is.True);
		}

		[Test]
		public void SqlPropertyJoin([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicClass());
			var expected =
					from p in Person
					join pa in Patient on p.FirstName equals pa.Diagnosis
					select p;

			var result =
					from p in db.Person
					join pa in db.Patient on Sql.Property<string>(p, "FirstName") equals Sql.Property<string>(pa, DiagnosisColumn)
					select p;

			Assert.That(result.ToList().SequenceEqual(expected.ToList()), Is.True);
		}

		[Test]
		public void SqlPropertyLoadWith([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicClass());
			var expected = Person.Select(p => p.Patient?.Diagnosis).ToList();
			var result = db.GetTable<PersonWithDynamicStore>()
					.LoadWith(x => Sql.Property<Patient>(x, "Patient"))
					.ToList()
					.Select(p => ((Patient)p.ExtendedProperties[PatientColumn])?.Diagnosis)
					.ToList();

			Assert.That(result.OrderBy(_ => _).SequenceEqual(expected.OrderBy(_ => _)), Is.True);
		}

		[Test]
		public void SqlPropertyNoStoreGrouping1([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureDynamicClass());
			var expected =
					from p in Person
					group p by p.FirstName into g
					select new
					{
						FirstName = g.Key,
						Count = g.Count()
					};

			var result =
					from p in db.GetTable<PersonWithDynamicStore>()
					group p by Sql.Property<string>(p, "FirstName") into g
					select new
					{
						FirstName = g.Key,
						Count = g.Count()
					};

			AreEqual(result.OrderBy(_ => _.FirstName), expected.OrderBy(_ => _.FirstName));
		}

		[Test]
		public void SqlPropertyNoStoreGrouping2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected =
					from p in Person
					group p by new { p.FirstName, p.LastName } into g
					select new
					{
						g.Key.FirstName,
						g.Key.LastName,
						Count = g.Count()
					};

			var result =
					from p in db.GetTable<PersonWithoutDynamicStore>()
					group p by new { FirstName = Sql.Property<string>(p, "FirstName"), LastName = Sql.Property<string>(p, "LastName")} into g
					select new
					{
						g.Key.FirstName,
						g.Key.LastName,
						Count = g.Count()
					};

			AreEqual(result.OrderBy(_ => _.FirstName), expected.OrderBy(_ => _.FirstName));
		}

		[Test]
		public void SqlPropertyNoStoreNonIdentifier([IncludeDataSources(TestProvName.AllFirebird)] string context)
		{
			using (var db = GetDataContext(context, o => o.UseFirebird(o => o with { IdentifierQuoteMode = FirebirdIdentifierQuoteMode.Auto })))
			using (db.CreateLocalTable(new []
			{
				new DynamicTablePrototype { NotIdentifier = 77 }
			}))
			{
				var query =
					from d in db.GetTable<DynamicTable>()
					select new
					{
						NI = Sql.Property<int>(d, "Not Identifier")
					};

				var result = query.ToArray();

				Assert.That(result[0].NI, Is.EqualTo(77));
			}
		}

		[Test]
		public void SqlPropertyNoStoreNonIdentifierGrouping([IncludeDataSources(TestProvName.AllFirebird)] string context)
		{
			using (var db = GetDataContext(context, o => o.UseFirebird(o => o with { IdentifierQuoteMode = FirebirdIdentifierQuoteMode.Auto })))
			using (db.CreateLocalTable(new []
			{
				new DynamicTablePrototype { NotIdentifier = 77, Value = 5 },
				new DynamicTablePrototype { NotIdentifier = 77, Value = 5 }
			}))
			{
				var query =
					from d in db.GetTable<DynamicTable>()
					group d by new { NI = Sql.Property<int>(d, "Not Identifier") }
					into g
					select new
					{
						g.Key.NI,
						Count = g.Count(),
						Sum = g.Sum(i => Sql.Property<int>(i, "Some Value"))
					};

				var result = query.ToArray();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(result[0].NI, Is.EqualTo(77));
					Assert.That(result[0].Count, Is.EqualTo(2));
				}

				Assert.That(result[0].Sum, Is.EqualTo(10));
			}
		}

		static Expression<Func<IGrouping<string, Person>, TResult>> GroupProjection<TResult>(Func<ParameterExpression, Expression> body)
		{
			var g = Expression.Parameter(typeof(IGrouping<string, Person>), "g");

			return Expression.Lambda<Func<IGrouping<string, Person>, TResult>>(body(g), g);
		}

		// new TStore { [Name] = g.Key, [Count] = g.Count() }, each binding a dynamic column
		static MemberInitExpression StoreInit<TStore>(ParameterExpression g, bool withCells = true)
		{
			Expression<Func<IGrouping<string, Person>, string>> name  = x => x.Key;
			Expression<Func<IGrouping<string, Person>, int>>    count = x => x.Count();

			return Expression.MemberInit(
				Expression.New(typeof(TStore)),
				withCells
					? new MemberBinding[]
					{
						Expression.Bind(new DynamicColumnInfo(typeof(TStore), typeof(string), "Name"),  name.GetBody(g)),
						Expression.Bind(new DynamicColumnInfo(typeof(TStore), typeof(int),    "Count"), count.GetBody(g)),
					}
					: Array.Empty<MemberBinding>());
		}

		static (string Name, int Count) ReadStore(PersonWithDynamicStore store)
			=> ((string)store.ExtendedProperties["Name"], (int)store.ExtendedProperties["Count"]);

		List<(string Name, int Count)> ExpectedNameCounts()
			=> Person
				.GroupBy(p => p.FirstName)
				.Select(g => (g.Key, g.Count()))
				.OrderBy(r => r.Key, StringComparer.Ordinal)
				.ToList();

		[Test]
		public void ProjectionBindingDynamicColumnsMaterializesIntoTheStore([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var result = db.Person
				.GroupBy(p => p.FirstName)
				.Select(GroupProjection<PersonWithDynamicStore>(g => StoreInit<PersonWithDynamicStore>(g)))
				.ToList()
				.Select(ReadStore)
				.OrderBy(r => r.Name, StringComparer.Ordinal)
				.ToList();

			result.ShouldBe(ExpectedNameCounts());
		}

		[Test]
		public void ProjectionBindingDynamicColumnsAsAConstructorArgument([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var constructor = typeof(KeyValuePair<string, PersonWithDynamicStore>).GetConstructor([typeof(string), typeof(PersonWithDynamicStore)])!;

			var result = db.Person
				.GroupBy(p => p.FirstName)
				.Select(GroupProjection<KeyValuePair<string, PersonWithDynamicStore>>(g => Expression.New(constructor, Expression.Property(g, nameof(IGrouping<,>.Key)), StoreInit<PersonWithDynamicStore>(g))))
				.ToList();

			result.ShouldAllBe(r => r.Key == (string)r.Value.ExtendedProperties["Name"]);
			result
				.Select(r => ReadStore(r.Value))
				.OrderBy(r => r.Name, StringComparer.Ordinal)
				.ToList()
				.ShouldBe(ExpectedNameCounts());
		}

		[Test]
		public void ProjectionBindingDynamicColumnsWithoutAStoreThrows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Person
				.GroupBy(p => p.FirstName)
				.Select(GroupProjection<PersonWithoutDynamicStore>(g => StoreInit<PersonWithoutDynamicStore>(g)));

			Action act = () => query.ToList();

			Assert.That(() => act(), Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(string.Format(CultureInfo.InvariantCulture, ErrorHelper.DynamicColumns.Error_NoDynamicColumnsStore, nameof(PersonWithoutDynamicStore))));
		}

		[Test]
		public void ProjectionBindingDynamicColumnsWithoutAStoreNamesAGenericTypeAsWritten([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Person
				.GroupBy(p => p.FirstName)
				.Select(GroupProjection<GenericPersonWithoutDynamicStore<int>>(g => StoreInit<GenericPersonWithoutDynamicStore<int>>(g)));

			Action act = () => query.ToList();

			Assert.That(() => act(), Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(string.Format(CultureInfo.InvariantCulture, ErrorHelper.DynamicColumns.Error_NoDynamicColumnsStore, "GenericPersonWithoutDynamicStore<int>")));
		}

		[Test]
		public void ProjectionWithoutDynamicBindingsCreatesAStorePerRow([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var result = db.Person
				.GroupBy(p => p.FirstName)
				.Select(GroupProjection<PersonWithDynamicStore>(g => StoreInit<PersonWithDynamicStore>(g, withCells: false)))
				.ToList();

			result.Count.ShouldBe(ExpectedNameCounts().Count);
			new HashSet<PersonWithDynamicStore>(result)
				.Count
				.ShouldBe(result.Count);
		}

		[Test]
		public void ProjectionBindingDynamicColumnsUnderConcat([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var projection = GroupProjection<PersonWithDynamicStore>(g => StoreInit<PersonWithDynamicStore>(g));

			var second = db.Person
				.GroupBy(p => p.FirstName)
				.Select(projection);

			var result = db.Person
				.GroupBy(p => p.FirstName)
				.Select(projection)
				.Concat(second)
				.ToList()
				.Select(ReadStore)
				.OrderBy(r => r.Name, StringComparer.Ordinal)
				.ToList();

			var expected = ExpectedNameCounts()
				.SelectMany(r => new[] { r, r });

			result.ShouldBe(expected);
		}

		[Test]
		public void ProjectionBindingDynamicColumnsComposes([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var result = db.Person
				.GroupBy(p => p.FirstName)
				.Select(GroupProjection<PersonWithDynamicStore>(g => StoreInit<PersonWithDynamicStore>(g)))
				.Where(r => Sql.Property<string>(r, "Name") == "John")
				.ToList()
				.Select(ReadStore)
				.ToList();

			var expected = ExpectedNameCounts()
				.Where(r => r.Name == "John");

			result.ShouldBe(expected);
		}

		private MappingSchema ConfigureDynamicClass()
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<PersonWithDynamicStore>().HasTableName("Person")
				.HasPrimaryKey(x => Sql.Property<int>(x, "ID"))
				.Property(x => Sql.Property<string>(x, "FirstName")).IsNullable(false)
				.Property(x => Sql.Property<string>(x, "LastName")).IsNullable(false)
				.Property(x => Sql.Property<string>(x, "MiddleName"))
				.Association(x => Sql.Property<Patient>(x, "Patient"), x => Sql.Property<int>(x, "ID"), x => x.PersonID)
				.Build();

			return ms;
		}

		public class PersonWithDynamicStore
		{
			[Column("PersonID"), Identity]
			public int ID { get; set; }

			[DynamicColumnsStore]
			public IDictionary<string, object> ExtendedProperties { get; set; } = null!;
		}

		[Table("Person")]
		public class PersonWithoutDynamicStore
		{
			[Column("PersonID"), Identity, PrimaryKey]
			public int ID { get; set; }
		}

		[Table("Person")]
		public class GenericPersonWithoutDynamicStore<T>
		{
			[Column("PersonID"), Identity, PrimaryKey]
			public T ID { get; set; } = default!;
		}

		[Table("DynamicTable")]
		public class DynamicTablePrototype
		{
			[Column, Identity, PrimaryKey]
			public int ID { get; set; }

			[Column("Not Identifier")]
			public int NotIdentifier { get; set; }

			[Column("Some Value")]
			public int Value { get; set; }
		}

		[Table("DynamicTable")]
		public class DynamicTable
		{
			[Column, Identity, PrimaryKey]
			public int ID { get; set; }
		}

		public class SomeClassWithDynamic
		{
			public string? Description { get; set; }

			private sealed class SomeClassEqualityComparer : IEqualityComparer<SomeClassWithDynamic>
			{
				public bool Equals(SomeClassWithDynamic? x, SomeClassWithDynamic? y)
				{
					if (ReferenceEquals(x, y))      return true;
					if (ReferenceEquals(x, null))   return false;
					if (ReferenceEquals(y, null))   return false;
					if (x.GetType() != y.GetType()) return false;
					if (!string.Equals(x.Description, y.Description))
						return false;

					if (x.ExtendedProperties == null && y.ExtendedProperties == null)
						return true;

					if (x.ExtendedProperties == null || y.ExtendedProperties == null)
						return false;

					bool CompareValues(IDictionary<string, object> values1, IDictionary<string, object> values2)
					{
						foreach (var property in values1)
						{
							var value1 = property.Value as string ?? string.Empty;
							values2.TryGetValue(property.Key, out var value);
							var value2 = value as string ?? string.Empty;
							if (!string.Equals(value1, value2))
								return false;
						}

						return true;
					}

					return CompareValues(x.ExtendedProperties, y.ExtendedProperties) &&
						   CompareValues(y.ExtendedProperties, x.ExtendedProperties);
				}

				public int GetHashCode(SomeClassWithDynamic obj)
				{
					return (obj.Description != null ? obj.Description.GetHashCode() : 0);
				}
			}

			public static IEqualityComparer<SomeClassWithDynamic> SomeClassComparer { get; } = new SomeClassEqualityComparer();

			[DynamicColumnsStore]
			public IDictionary<string, object> ExtendedProperties { get; set; } = null!;
		}

		[Test]
		public void TestConcatWithDynamic([IncludeDataSources(true, TestProvName.AllSQLiteClassic, TestProvName.AllClickHouse)] string context)
		{
			var mappingSchema = new MappingSchema();
			var builder = new FluentMappingBuilder(mappingSchema)
				.Entity<SomeClassWithDynamic>();

			builder.Property(x => x.Description).HasColumnName("F066_04");
			builder.Property(x => Sql.Property<string>(x, "F066_05"));
			builder.Property(x => Sql.Property<string>(x, "F066_00"));

			builder.Build();

			var testData1 = new[]
			{
				new SomeClassWithDynamic{Description = "Desc1", ExtendedProperties = new Dictionary<string, object>{{"F066_05", "v1"}}},
				new SomeClassWithDynamic{Description = "Desc2", ExtendedProperties = new Dictionary<string, object>{{"F066_05", "v2"}}},
			};

			var testData2 = new[]
			{
				new SomeClassWithDynamic{Description = "Desc3", ExtendedProperties = new Dictionary<string, object>{{"F066_00", "v3"}}},
				new SomeClassWithDynamic{Description = "Desc4", ExtendedProperties = new Dictionary<string, object>{{"F066_00", "v4"}}},
			};

			using var dataContext = GetDataContext(context, mappingSchema);
			using (dataContext.CreateLocalTable("M998_T066", testData1))
			using (dataContext.CreateLocalTable("M998_T000", testData2))
			{
				var expected = testData1.Concat(testData2);
				var result =
						dataContext.GetTable<SomeClassWithDynamic>().TableName("M998_T066")
							.Concat(dataContext.GetTable<SomeClassWithDynamic>().TableName("M998_T000"))
							.ToList();

				AreEqual(expected, result, SomeClassWithDynamic.SomeClassComparer);
			}
		}

		sealed class BananaTable
		{
			public int Id { get; set; }
			public string? Property { get; set; }
		}

		[Test(Description = "https://stackoverflow.com/questions/61081571: Expression 't.Id' is not a Field.")]
		public void DynamicGoesBanana1([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<BananaTable>())
			{
				db.GetTable<BananaTable>().Insert(() => new BananaTable() { Id = 1, Property = "test1" });

				var res = db.GetTable<BananaTable>().ToList();
				Assert.That(res, Has.Count.EqualTo(1));
				Assert.That(res[0].Property, Is.EqualTo("test1"));

				Test(nameof(BananaTable), nameof(BananaTable.Id), nameof(BananaTable.Property), 1, "banana");

				res = db.GetTable<BananaTable>().ToList();
				Assert.That(res, Has.Count.EqualTo(1));
				Assert.That(res[0].Property, Is.EqualTo("banana"));

				void Test(string entity, string filterProperty, string changedProperty, object filter, object value)
				{
					db.GetTable<object>()
						.TableName(entity)
						.Where(t => Sql.Property<object>(t, filterProperty).Equals(filter))
						.Set(t => Sql.Property<object>(t, changedProperty), value)
						.Update();
				}
			}
		}

		[Test]
		public void DynamicGoesBanana2([IncludeDataSources(true, TestProvName.AllSQLiteClassic, TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<BananaTable>())
			{
				db.GetTable<BananaTable>().Insert(() => new BananaTable() { Id = 1, Property = "test1" });

				var res = db.GetTable<BananaTable>().ToList();
				Assert.That(res, Has.Count.EqualTo(1));
				Assert.That(res[0].Property, Is.EqualTo("test1"));

				Test<BananaTable>(nameof(BananaTable), nameof(BananaTable.Id), nameof(BananaTable.Property), 1, "banana");

				res = db.GetTable<BananaTable>().ToList();
				Assert.That(res, Has.Count.EqualTo(1));
				Assert.That(res[0].Property, Is.EqualTo("banana"));

				void Test<TEntity>(string entity, string filterProperty, string changedProperty, object filter, object value)
					where TEntity : class
				{
					db.GetTable<TEntity>()
						.TableName(entity)
						.Where(t => Sql.Property<TEntity>(t, filterProperty)!.Equals(filter))
						.Set(t => Sql.Property<TEntity>(t, changedProperty)!, value)
						.Update();
				}
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3158")]
		public void SqlPropertyInLeftJoinPredicate([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context));
			(from p in db.GetTable<PersonWithoutDynamicStore>()
			 join d in db.Doctor on p.ID equals d.PersonID
			 from pa in db.Patient.LeftJoin(pa => pa.Diagnosis == Sql.Property<string>(p, "FirstName"))
			 select new { p.ID, pa.Diagnosis })
			.ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4483")]
		public void JsonValueDynamicColumnsReadAsFloat([IncludeDataSources(TestProvName.AllSqlServer2016Plus)] string context)
		{
			var ms = new MappingSchema();
			var fm = new FluentMappingBuilder(ms);

			const int readColCount = 5;
			foreach (var col in Enumerable.Range(0, readColCount))
			{
				var colExpr = $"JSON_VALUE({nameof(TestJsonWrite.JsonData)}, '$.\"{col}\"') AS '{col}'";
				fm.Entity<TestJsonRead>()
					.Property(x => Sql.Property<float?>(x, col.ToString()))
					.IsExpression(row => Sql.Expr<float?>(colExpr), isColumn: true)
					;
			}

			fm.Build();

			var id = 0;

			var testData = Enumerable.Range(0, 100)
					.Select
					(
						f =>
						{
							var map = Enumerable.Range(0, 1000)
								.Select(p => new KeyValuePair<string, int>(p.ToString(), p))
								.ToDictionary(f => f.Key, f => f.Value);
							return new TestJsonWrite
							{
								Id = id++,
								JsonData = JsonSerializer.Serialize(map)
							};
						}
					)
					.ToDictionary(f => f.Id);

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(testData.Values);

			var testRows = db.GetTable<TestJsonRead>().ToArray();
			foreach (var testRow in testRows)
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(testData, Does.ContainKey(testRow.Id));
					Assert.That(testRow.Values, Has.Count.EqualTo(readColCount));
				}
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4483")]
		public void JsonValueDynamicColumnsReadAsString([IncludeDataSources(TestProvName.AllSqlServer2016Plus)] string context)
		{
			var ms = new MappingSchema();
			var fm = new FluentMappingBuilder(ms);

			const int readColCount = 5;
			foreach (var col in Enumerable.Range(0, readColCount))
			{
				var colExpr = $"JSON_VALUE({nameof(TestJsonWrite.JsonData)}, '$.\"{col}\"') AS '{col}'";
				fm.Entity<TestJsonRead>()
					.Property(x => Sql.Property<string?>(x, col.ToString()))
					.IsExpression(row => Sql.Expr<string?>(colExpr), isColumn: true)
					;
			}

			fm.Build();

			var id = 0;

			var testData = Enumerable.Range(0, 100)
					.Select
					(
						f =>
						{
							var map = Enumerable.Range(0, 1000)
								.Select(p => new KeyValuePair<string, int>(p.ToString(), p))
								.ToDictionary(f => f.Key, f => f.Value);
							return new TestJsonWrite
							{
								Id = id++,
								JsonData = JsonSerializer.Serialize(map)
							};
						}
					)
					.ToDictionary(f => f.Id);

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(testData.Values);

			var testRows = db.GetTable<TestJsonRead>().ToArray();
			foreach (var testRow in testRows)
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(testData, Does.ContainKey(testRow.Id));
					Assert.That(testRow.Values, Has.Count.EqualTo(readColCount));
				}
			}
		}

		[Table]
		class TestJsonWrite
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DbType = "NVARCHAR(MAX)")]
			public string? JsonData { get; set; }
		}

		[Table(Name = nameof(TestJsonWrite))]
		class TestJsonRead
		{
			[PrimaryKey]
			public int Id { get; set; }

			[DynamicColumnsStore]
			public Dictionary<string, object?> Values { get; set; } = new();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2817")]
		public void SqlPropertyOnGenericQuery([DataSources] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<Person> query = from p in db.Person
				   orderby p.LastName
				   select p;

			query = ApplyFilterToGeneric(query);

			query.ToList();

			static IQueryable<T> ApplyFilterToGeneric<T>(IQueryable<T> query) => query.Where(p => Sql.Property<string>(p, "LastName") == "ministra");
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4602")]
		public async Task AssociationFromCustomMetadataReader([DataSources] string context)
		{
			var ms = new MappingSchema();
			ms.AddMetadataReader(new CustomMetadataReader());

			using (var db = GetDataContext(context, ms))
			using (db.CreateLocalTable<DynamicParent>())
			using (db.CreateLocalTable<DynamicChild>())
			{
				await db.GetTable<DynamicParent>()
					.Where(it => it.Child!.ID == 123)
					.ToArrayAsync();
			}
		}

		public class DynamicParent
		{
			[Column, PrimaryKey, Identity]
			public int ID { get; set; }

			[Association(ThisKey = "ID", OtherKey = "ParentID")]
			public DynamicChild? Child { get; set; }

			[DynamicColumnsStore]
			public IDictionary<string, object> ExtendedProperties { get; set; } = null!;
		}

		public class DynamicChild
		{
			[Column, PrimaryKey, Identity]
			public int ID { get; set; }

			[Association(ThisKey = "ParentID", OtherKey = "ID")]
			public DynamicParent Parent { get; set; } = null!;

			[DynamicColumnsStore]
			public IDictionary<string, object> ExtendedProperties { get; set; } = null!;
		}
		
		class CustomMetadataReader: IMetadataReader
		{
			public MappingAttribute[] GetAttributes(Type type)
			{
				return Array.Empty<MappingAttribute>();
			}

			public MappingAttribute[] GetAttributes(Type type, MemberInfo memberInfo)
			{
				if (type != typeof(DynamicChild) || memberInfo.Name != "ParentID")
					return Array.Empty<MappingAttribute>();

				return new[]
				{
					new ColumnAttribute("ParentID")
				};
			}

			public MemberInfo[] GetDynamicColumns(Type type)
			{
				if (type != typeof(DynamicChild))
					return Array.Empty<MemberInfo>();

				return new[]
				{
					new DynamicColumnInfo(typeof(DynamicChild), typeof(int), "ParentID"),
				};
			}

			public string GetObjectID()
			{
				return $".{nameof(CustomMetadataReader)}";
			}
		}

		sealed class ConvertTable
		{
			[PrimaryKey] public int Id { get; set; }
			public string? Name { get; set; }

			public static readonly ConvertTable[] Data =
			[
				new() { Id = 1, Name = "test" }
			];
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5298")]
		public void TestConvert1([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(ConvertTable.Data);

			object id = 1;

			var res = tb.Where(r => Sql.Property<int>(r, "Id") == Convert.ToInt32(id)).ToList();

			Assert.That(res, Has.Count.EqualTo(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5298")]
		public void TestConvert2([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(ConvertTable.Data);

			object id = 1;

			var res = tb.Where(r => Sql.Property<int>(r, "Id") == (int)id).ToList();

			Assert.That(res, Has.Count.EqualTo(1));
		}

		[Table]
		sealed class ExchangeRate
		{
			[PrimaryKey] public int     Id   { get; set; }
			[Column]     public decimal Usd  { get; set; }
			[Column]     public int?    Rank { get; set; }

			public static readonly ExchangeRate[] Data =
			[
				new() { Id = 1, Usd = 10m },
				new() { Id = 2, Usd = 30m, Rank = 5 },
			];
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfOtherTypeInAnonymousType([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(ExchangeRate.Data);

			var result = tb
				.OrderBy(x => x.Id)
				.Select(x => new
				{
					Nullable = Sql.Property<decimal?>(x, "Usd"),
					Boxed    = Sql.Property<object>(x, "Usd"),
					Widened  = Sql.Property<long>(x, "Id"),
				})
				.ToArray();

			result
				.Select(x => x.Nullable)
				.ShouldBe([10m, 30m]);

			result
				.Select(x => x.Boxed)
				.ShouldBe([10m, 30m]);

			result
				.Select(x => x.Widened)
				.ShouldBe([1L, 2L]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfOtherTypeAsScalar([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(ExchangeRate.Data);

			var nullable = tb
				.Where(x => x.Id == 2)
				.Select(x => Sql.Property<decimal?>(x, "Usd"))
				.Single();

			nullable.ShouldBe(30m);

			var boxed = tb
				.Where(x => x.Id == 2)
				.Select(x => Sql.Property<object>(x, "Id"))
				.Single();

			boxed.ShouldBe(2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfOtherTypeInPredicate([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(ExchangeRate.Data);

			var nullable = tb
				.Where(x => Sql.Property<decimal?>(x, "Usd") > 20)
				.Select(x => x.Id)
				.ToArray();

			nullable.ShouldBe([2]);

			object id = 2;

			var boxed = tb
				.Where(x => Sql.Property<object>(x, "Id") == id)
				.Select(x => x.Id)
				.ToArray();

			boxed.ShouldBe([2]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfOtherTypeUnderCast([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(ExchangeRate.Data);

			var result = tb
				.OrderBy(x => x.Id)
				.Select(x => new
				{
					Usd  = (int)Sql.Property<object>(x, "Usd"),
					Rank = (int?)Sql.Property<int>(x, "Rank"),
				})
				.ToArray();

			result
				.Select(x => x.Usd)
				.ShouldBe([10, 30]);

			result
				.Select(x => x.Rank)
				.ShouldBe([null, 5]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfOtherTypeUnderWideningCast([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(ExchangeRate.Data);

			var result = tb
				.OrderBy(x => x.Id)
				.Select(x => new
				{
					Long    = (long?)Sql.Property<int>(x, "Rank"),
					Decimal = (decimal?)Sql.Property<int>(x, "Rank"),
				})
				.ToArray();

			result
				.Select(x => x.Long)
				.ShouldBe([null, 5L]);

			result
				.Select(x => x.Decimal)
				.ShouldBe([null, 5m]);
		}

		[Table]
		sealed class FractionalRate
		{
			[PrimaryKey]                        public int      Id  { get; set; }
			[Column(Precision = 10, Scale = 2)] public decimal  Usd { get; set; }
			[Column(Precision = 10, Scale = 2)] public decimal? Eur { get; set; }

			// A fraction below one half: a provider that rounds and one that truncates convert it to the same int.
			public static readonly FractionalRate[] Data =
			[
				new() { Id = 1, Usd = 10.4m },
				new() { Id = 2, Usd = 30.4m, Eur = 20.4m },
			];
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfValueTypeUnderCast([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(FractionalRate.Data);

			var result = tb
				.OrderBy(x => x.Id)
				.Select(x => new
				{
					BoxedId  = (object)Sql.Property<long>(x, "Id"),
					BoxedUsd = (object)Sql.Property<int>(x, "Usd"),
					BoxedEur = (object?)Sql.Property<int>(x, "Eur"),
					Double   = (double)Sql.Property<int>(x, "Usd"),
					Nullable = (double?)Sql.Property<int>(x, "Eur"),
				})
				.ToArray();

			result
				.Select(x => x.BoxedId)
				.ShouldAllBe(id => id is long);

			result
				.Select(x => x.BoxedUsd)
				.ShouldBe([10, 30]);

			result
				.Select(x => x.BoxedEur)
				.ShouldBe([null, 20]);

			result
				.Select(x => x.Double)
				.ShouldBe([10d, 30d]);

			result
				.Select(x => x.Nullable)
				.ShouldBe([null, 20d]);
		}

		[ActiveIssue(6502, Configuration = TestProvName.AllAccess, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[2]{1}but was",
			Details = "Access emits no SQL for a numeric cast, so the predicate compares 10.4. The quotient after it is computed in SQL too and would be 2.6.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfValueTypeUnderImplicitCast([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(FractionalRate.Data);

			var ids = tb
				.Where(x => Sql.Property<int>(x, "Usd") > 10.2)
				.Select(x => x.Id)
				.ToArray();

			ids.ShouldBe([2]);

			var quotient = tb
				.Where(x => x.Id == 1)
				.Select(x => Sql.Property<int>(x, "Usd") / 4.0)
				.Single();

			quotient.ShouldBe(2.5, 0.001);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfValueTypeInStringFormat([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(FractionalRate.Data);

			var result = tb
				.Where(x => x.Id == 1)
				.Select(x => new
				{
					Text         = string.Format("{0}", Sql.Property<int>(x, "Usd")),
					ExplicitText = string.Format("{0}", (int)x.Usd),
				})
				.Single();

			result.Text.ShouldBe(result.ExplicitText);
		}

		[ExpressionMethod(nameof(RateColumnImpl))]
		static T RateColumn<T>(ExchangeRate rate, string name) => throw new InvalidOperationException();

		static Expression<Func<ExchangeRate, string, T>> RateColumnImpl<T>() => (rate, name) => Sql.Property<T>(rate, name);

		[ExpressionMethod(nameof(NestedRateColumnImpl))]
		static T NestedRateColumn<T>(ExchangeRate rate, string name) => throw new InvalidOperationException();

		static Expression<Func<ExchangeRate, string, T>> NestedRateColumnImpl<T>() => (rate, name) => RateColumn<T>(rate, name);

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfOtherTypeInExpressionMethodUnderCast([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(ExchangeRate.Data);

			var result = tb
				.OrderBy(x => x.Id)
				.Select(x => new
				{
					Usd        = (int)RateColumn<object>(x, "Usd"),
					Rank       = (int?)RateColumn<int>(x, "Rank"),
					NestedUsd  = (int)NestedRateColumn<object>(x, "Usd"),
					NestedRank = (int?)NestedRateColumn<int>(x, "Rank"),
				})
				.ToArray();

			result
				.Select(x => x.Usd)
				.ShouldBe([10, 30]);

			result
				.Select(x => x.Rank)
				.ShouldBe([null, 5]);

			result
				.Select(x => x.NestedUsd)
				.ShouldBe([10, 30]);

			result
				.Select(x => x.NestedRank)
				.ShouldBe([null, 5]);
		}

		enum RateGrade
		{
			Low  = 1,
			High = 2,
		}

		[Table]
		sealed class GradedRate
		{
			[PrimaryKey] public int        Id    { get; set; }
			[Column]     public RateGrade? Grade { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfNullableEnumUnderWideningCast([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(
			[
				new GradedRate { Id = 1 },
				new GradedRate { Id = 2, Grade = RateGrade.High },
			]);

			var result = tb
				.OrderBy(x => x.Id)
				.Select(x => (decimal?)Sql.Property<int>(x, "Grade"))
				.ToArray();

			result.ShouldBe([null, 2m]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfObjectAsCallInstance([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(ExchangeRate.Data);

			var result = tb
				.OrderBy(x => x.Id)
				.Select(x => new
				{
					Text = Sql.Property<object>(x, "Rank")
						.ToString(),
					Wrapped = RateColumn<object>(x, "Rank")
						.ToString(),
					Nested = NestedRateColumn<object>(x, "Rank")
						.ToString(),
				})
				.ToArray();

			result
				.Select(x => x.Text)
				.ShouldBe(["", "5"]);

			result
				.Select(x => x.Wrapped)
				.ShouldBe(["", "5"]);

			result
				.Select(x => x.Nested)
				.ShouldBe(["", "5"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfOtherTypeInUpdateSetter([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(ExchangeRate.Data);

			tb
				.Where(x => x.Id == 1)
				.Set(x => Sql.Property<decimal?>(x, "Usd"), (decimal?)5m)
				.Update();

			object usd = 7m;

			tb
				.Where(x => x.Id == 2)
				.Set(x => Sql.Property<object>(x, "Usd"), usd)
				.Update();

			var result = tb
				.OrderBy(x => x.Id)
				.Select(x => x.Usd)
				.ToArray();

			result.ShouldBe([5m, 7m]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfOtherTypeInInsertValue([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<ExchangeRate>();

			tb
				.Value(x => x.Id, 1)
				.Value(x => Sql.Property<decimal?>(x, "Usd"), (decimal?)5m)
				.Insert();

			tb
				.Single()
				.Usd
				.ShouldBe(5m);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfOtherTypeInExpressionMethodUpdateSetter([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(ExchangeRate.Data);

			tb
				.Where(x => x.Id == 1)
				.Set(x => RateColumn<int>(x, "Usd"), 5)
				.Update();

			tb
				.Where(x => x.Id == 2)
				.Set(x => NestedRateColumn<int>(x, "Usd"), x => x.Id + 5)
				.Update();

			var result = tb
				.OrderBy(x => x.Id)
				.Select(x => x.Usd)
				.ToArray();

			result.ShouldBe([5m, 7m]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfOtherTypeInExpressionMethodInsertValue([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<ExchangeRate>();

			tb
				.Value(x => x.Id, 1)
				.Value(x => RateColumn<int>(x, "Usd"), 5)
				.Insert();

			tb
				.Single()
				.Usd
				.ShouldBe(5m);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfNarrowerTypeInUpdateSetter([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(FractionalRate.Data);

			tb
				.Where(x => x.Id == 1)
				.Set(x => Sql.Property<int>(x, "Usd"), 1.5)
				.Update();

			object usd = 7.5m;

			tb
				.Where(x => x.Id == 2)
				.Set(x => Sql.Property<int>(x, "Usd"), usd)
				.Update();

			var result = tb
				.OrderBy(x => x.Id)
				.Select(x => x.Usd)
				.ToArray();

			// rounded: AseClient on .NET 11 reads 1.5 as 1.5000000000000000832667268465 (#6593)
			result
				.Select(x => Math.Round(x, 10))
				.ShouldBe([1.5m, 7.5m]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void BoxedValueOfSelectorTypeInUpdateSetter([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(ExchangeRate.Data);

			object rank = 6L;

			tb
				.Where(x => x.Id == 1)
				.Set(x => (object)(long)x.Rank!, rank)
				.Update();

			var result = tb
				.OrderBy(x => x.Id)
				.Select(x => x.Rank)
				.ToArray();

			result.ShouldBe([6, 5]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfNarrowerTypeInUpdateSetterOfColumnType([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(
			[
				new FractionalRate { Id = 1, Usd = 10.4m },
				new FractionalRate { Id = 2, Usd = 10.4m },
				new FractionalRate { Id = 3, Usd = 10.4m },
				new FractionalRate { Id = 4, Usd = 10.4m },
			]);

			// a decimal value makes the selector (decimal)Sql.Property<int>(x, "Usd"), which has the column's type again
			tb
				.Where(x => x.Id == 1)
				.Set(x => Sql.Property<int>(x, "Usd"), () => 1.5m)
				.Update();

			tb
				.Where(x => x.Id == 2)
				.Set(x => Sql.Property<int>(x, "Usd"), x => x.Usd + 1m)
				.Update();

			tb
				.Where(x => x.Id == 3)
				.Set(x => Sql.Property<int>(x, "Usd"), x => x.Usd / 2)
				.Update();

			tb
				.Where(x => x.Id == 4)
				.Set(x => (int)x.Usd, () => 1.5m)
				.Update();

			var result = tb
				.OrderBy(x => x.Id)
				.Select(x => x.Usd)
				.ToArray();

			// rounded: AseClient on .NET 11 reads 1.5 as 1.5000000000000000832667268465 (#6593)
			result
				.Select(x => Math.Round(x, 10))
				.ShouldBe([1.5m, 11.4m, 5.2m, 1.5m]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfEnumInUpdateSetter([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable([new GradedRate { Id = 1, Grade = RateGrade.Low }]);

			tb
				.Where(x => x.Id == 1)
				.Set(x => Sql.Property<int>(x, "Grade"), 2m)
				.Update();

			tb
				.Single()
				.Grade
				.ShouldBe(RateGrade.High);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfBoxedValueInUpdateSetter([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(ExchangeRate.Data);

			// one query for all values, so the conversion has to follow the type of each of them
			foreach (var value in new object[] { 5, 6L, 7d, "8", 9m })
			{
				tb
					.Where(x => x.Id == 1)
					.Set(x => Sql.Property<object>(x, "Usd"), value)
					.Update();

				tb
					.Where(x => x.Id == 1)
					.Select(x => x.Usd)
					.Single()
					.ShouldBe(Convert.ToDecimal(value, CultureInfo.InvariantCulture));
			}

			object rank = 6L;

			tb
				.Where(x => x.Id == 1)
				.Set(x => Sql.Property<object>(x, "Rank"), rank)
				.Set(x => Sql.Property<int>(x, "Usd"), (object)11)
				.Update();

			tb
				.Where(x => x.Id == 1)
				.Set(x => (object)(long)x.Rank!, rank)
				.Update();

			tb
				.Where(x => x.Id == 2)
				.Set(x => Sql.Property<object?>(x, "Rank"), (object?)null)
				.Set(x => Sql.Property<object>(x, "Usd"), x => (object)x.Id)
				.Update();

			var result = tb
				.OrderBy(x => x.Id)
				.ToArray();

			result
				.Select(x => x.Usd)
				.ShouldBe([11m, 2m]);

			result
				.Select(x => x.Rank)
				.ShouldBe([6, null]);
		}

		[Table]
		sealed class StampedRate
		{
			[PrimaryKey] public int       Id      { get; set; }
			[Column]     public DateTime? Created { get; set; }
			[Column]     public decimal?  Seconds { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void BoxedCurrentTimeInUpdateSetterIsReadOnEachRun([DataSources] string context)
		{
			using var _  = new DisableBaseline("The SQL contains the current time");
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(
			[
				new StampedRate { Id = 1 },
				new StampedRate { Id = 2 },
				new StampedRate { Id = 3 },
			]);

			var first = Update();

			// longer than the one-second resolution of some databases
			Thread.Sleep(1100);

			var second = Update();

			for (var i = 0; i < first.Length; i++)
			{
				second[i].Created.ShouldNotBe(first[i].Created);
				second[i].Seconds.ShouldNotBe(first[i].Seconds);
			}

			StampedRate[] Update()
			{
				tb
					.Where(x => x.Id == 1)
					.Set(x => (object?)x.Created, () => (object)DateTime.Now)
					.Update();

				tb
					.Where(x => x.Id == 2)
					.Set(x => Sql.Property<object?>(x, "Created"), () => (object)DateTime.Now)
					.Update();

				tb.Update(new StampedRate { Id = 3 }, b => b.Set(x => Sql.Property<object?>(x, "Created"), () => (object)DateTime.Now));

				// not the column's type, so the value is converted in .NET
				tb
					.Set(x => Sql.Property<object?>(x, "Seconds"), () => (object)DateTime.Now.Second)
					.Update();

				return tb
					.OrderBy(x => x.Id)
					.ToArray();
			}
		}

		// SQLite computes DateTime.Now in SQL, so a value read in .NET instead changes the command.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void BoxedCurrentTimeInUpdateSetterIsBuiltLikeUnboxed([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);
			using var tb = db.CreateLocalTable([new StampedRate { Id = 1 }]);

			tb
				.Set(x => x.Created, () => DateTime.Now)
				.Update();

			var unboxed = db.LastQuery;

			tb
				.Set(x => (object?)x.Created, () => (object)DateTime.Now)
				.Update();

			db.LastQuery.ShouldBe(unboxed);
		}

		// Query-cache test: provider-independent.
		[QueryCacheTest]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfBoxedValueInUpdateSetterReusesQuery([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(ExchangeRate.Data);

			void Update(object value)
			{
				tb
					.Where(x => x.Id == 1)
					.Set(x => Sql.Property<object>(x, "Usd"), value)
					.Update();
			}

			Update(5);

			var cacheMiss = tb.GetCacheMissCount();

			Update(6L);
			Update("8");

			tb
				.GetCacheMissCount()
				.ShouldBe(cacheMiss);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfUnconvertibleBoxedValueInUpdateSetter([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(ExchangeRate.Data);

			object? missing = null;

			Assert.That(
				() => tb
					.Set(x => Sql.Property<object?>(x, "Usd"), missing)
					.Update(),
				Throws.TypeOf<LinqToDBConvertException>());

			decimal? missingRate = null;

			Assert.That(
				() => tb
					.Set(x => Sql.Property<object?>(x, "Usd"), () => (object?)missingRate)
					.Update(),
				Throws.TypeOf<LinqToDBConvertException>());

			foreach (var (column, value) in new (string, object)[] { ("Rank", 1.5), ("Usd", "1,5") })
			{
				Assert.That(
					() => tb
						.Set(x => Sql.Property<object>(x, column), value)
						.Update(),
					Throws.TypeOf<LinqToDBConvertException>());
			}

			// an object that reads one column is not that column
			foreach (var column in new[] { "Usd", "Rank" })
			{
				Assert.That(
					() => tb
						.Set(x => Sql.Property<object>(x, column), x => (object)new { x.Id })
						.Update(),
					Throws.Exception);
			}

			var result = tb
				.OrderBy(x => x.Id)
				.ToArray();

			result
				.Select(x => x.Usd)
				.ShouldBe([10m, 30m]);

			result
				.Select(x => x.Rank)
				.ShouldBe([null, 5]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void ConvertedEnumSelectorInEntityBuilders([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable([new GradedRate { Id = 1, Grade = RateGrade.Low }]);

			tb.Update(new GradedRate { Id = 1 }, b => b.Set(x => (decimal?)x.Grade, () => (decimal?)2m));
			tb.Insert(new GradedRate { Id = 2 }, b => b.Set(x => (decimal?)x.Grade, () => (decimal?)2m));

			var grades = tb
				.OrderBy(x => x.Id)
				.Select(x => x.Grade)
				.ToArray();

			grades.ShouldBe([RateGrade.High, RateGrade.High]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfBoxedValueInInsertValue([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<ExchangeRate>();

			object usd = 5;

			tb
				.Value(x => x.Id, 1)
				.Value(x => Sql.Property<object>(x, "Usd"), usd)
				.Value(x => Sql.Property<object>(x, "Rank"), () => (object)6L)
				.Insert();

			var result = tb.Single();

			result.Usd.ShouldBe(5m);
			result.Rank.ShouldBe(6);
		}

		enum MappedGrade
		{
			[MapValue(2)] Low  = 1,
			[MapValue(1)] High = 2,
		}

		[Table]
		sealed class MappedRate
		{
			[PrimaryKey] public int         Id     { get; set; }
			[Column]     public MappedGrade Grade  { get; set; }
			[Column]     public int         Number { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfBoxedEnumInUpdateSetter([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable([new MappedRate { Id = 1, Grade = MappedGrade.Low }]);

			// a number names the member, as (MappedGrade)2 does, not its mapped value
			foreach (var value in new object[] { 2, 2L, MappedGrade.High, RateGrade.High })
			{
				tb
					.Where(x => x.Id == 1)
					.Set(x => x.Grade, MappedGrade.Low)
					.Update();

				tb
					.Where(x => x.Id == 1)
					.Set(x => Sql.Property<object>(x, "Grade"), value)
					.Update();

				tb
					.Single()
					.Grade
					.ShouldBe(MappedGrade.High);
			}

			// literals are written as constants, not as parameters
			tb
				.Where(x => x.Id == 1)
				.Set(x => Sql.Property<object>(x, "Grade"), x => (object)1L)
				.Update();

			tb
				.Single()
				.Grade
				.ShouldBe(MappedGrade.Low);

			tb
				.Where(x => x.Id == 1)
				.Set(x => Sql.Property<object>(x, "Grade"), x => (object)2L)
				.Update();

			tb
				.Single()
				.Grade
				.ShouldBe(MappedGrade.High);

			tb
				.Where(x => x.Id == 1)
				.Set(x => Sql.Property<object>(x, "Grade"), () => (object)"1".Length)
				.Update();

			tb
				.Single()
				.Grade
				.ShouldBe(MappedGrade.Low);

			object grade = MappedGrade.High;

			tb
				.Where(x => x.Id == 1)
				.Set(x => Sql.Property<object>(x, "Number"), grade)
				.Update();

			tb
				.Single()
				.Number
				.ShouldBe(2);
		}

		enum LetterGrade
		{
			[MapValue("AA")] Low  = 1,
			[MapValue("BB")] High = 2,
		}

		[Table]
		sealed class LetterRate
		{
			[PrimaryKey]         public int          Id    { get; set; }
			[Column(Length = 2)] public LetterGrade? Grade { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfEnumOverNullableMemberInComparison([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(
			[
				new LetterRate { Id = 1, Grade = LetterGrade.Low },
				new LetterRate { Id = 2, Grade = LetterGrade.High },
			]);

			var equal = tb
				.Where(x => Sql.Property<LetterGrade>(x, "Grade") == LetterGrade.High)
				.Select(x => x.Id)
				.ToArray();

			equal.ShouldBe([2]);

			var notEqual = tb
				.Where(x => Sql.Property<LetterGrade>(x, "Grade") != LetterGrade.High)
				.Select(x => x.Id)
				.ToArray();

			notEqual.ShouldBe([1]);
		}

		struct RateValue
		{
			public decimal Usd { get; set; }
		}

		[Table]
		[Column("ValueUsd", "Value.Usd", Precision = 10, Scale = 2)]
		sealed class NestedExchangeRate
		{
			[PrimaryKey] public int       Id    { get; set; }
			[Column]     public decimal   Usd   { get; set; }
			             public RateValue Value { get; set; }

			public static readonly NestedExchangeRate[] Data =
			[
				new() { Id = 1, Usd = 30m, Value = new RateValue { Usd = 10.4m } },
				new() { Id = 2, Usd = 10m, Value = new RateValue { Usd = 30m } },
			];
		}

		[ExpressionMethod(nameof(RateValueOfImpl))]
		static T RateValueOf<T>(NestedExchangeRate rate) => throw new InvalidOperationException();

		static Expression<Func<NestedExchangeRate, T>> RateValueOfImpl<T>() => rate => Sql.Property<T>(rate, "Value");

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyThroughBoxedStructMember([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NestedExchangeRate.Data);

			var boxed = tb
				.Where(x => Sql.Property<decimal>(Sql.Property<object>(x, "Value"), "Usd") > 20)
				.Select(x => x.Id)
				.ToArray();

			boxed.ShouldBe([2]);

			var nullable = tb
				.Where(x => Sql.Property<decimal>(Sql.Property<RateValue?>(x, "Value"), "Usd") > 20)
				.Select(x => x.Id)
				.ToArray();

			nullable.ShouldBe([2]);

			var wrapped = tb
				.Where(x => Sql.Property<decimal>(RateValueOf<object>(x), "Usd") > 20)
				.Select(x => x.Id)
				.ToArray();

			wrapped.ShouldBe([2]);
		}

		[ActiveIssue(6502, Configuration = TestProvName.AllAccess, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1]{1}but was",
			Details = "Access emits no SQL for a numeric cast, so each of the three predicates compares 10.4 = 10.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6213")]
		public void SqlPropertyOfOtherTypeThroughBoxedStructMember([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NestedExchangeRate.Data);

			var boxed = tb
				.Where(x => Sql.Property<int>(Sql.Property<object>(x, "Value"), "Usd") == 10)
				.Select(x => x.Id)
				.ToArray();

			boxed.ShouldBe([1]);

			var nullable = tb
				.Where(x => Sql.Property<int>(Sql.Property<RateValue?>(x, "Value"), "Usd") == 10)
				.Select(x => x.Id)
				.ToArray();

			nullable.ShouldBe([1]);

			var wrapped = tb
				.Where(x => Sql.Property<int>(RateValueOf<object>(x), "Usd") == 10)
				.Select(x => x.Id)
				.ToArray();

			wrapped.ShouldBe([1]);
		}
	}
}
