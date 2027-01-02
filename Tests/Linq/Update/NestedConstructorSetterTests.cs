using System.Linq;

using LinqToDB;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.xUpdate
{
	// Setters that build a nested object through its constructor: the arguments are column values as well
	[TestFixture]
	public class NestedConstructorSetterTests : TestBase
	{
		[Table("NestedCtorSetter")]
		sealed record NameRow
		{
			[PrimaryKey]          public int     Id    { get; init; }
			[Column(Length = 50)] public string? First { get; init; }
			[Column(Length = 50)] public string? Last  { get; init; }
			[Column(Length = 50)] public string? Title { get; init; }
		}

		const string FeatureUpdateOutput = $"{TestProvName.AllSqlServer},{TestProvName.AllPostgreSQL},{TestProvName.AllSQLite},{TestProvName.AllYdb},{TestProvName.AllDuckDB},{TestProvName.AllFirebird}";

		// C# initializers refer to an inherited member through the class that declares it
		class FirstName
		{
			public string? First { get; set; }
		}

		sealed class FullName : FirstName
		{
			public FullName()
			{
			}

			public FullName(string? first, string? last)
			{
				First = first;
				Last  = last;
			}

			// the second argument has no member of the same name
			public FullName(string? first, int number)
			{
				First = first;
				Last  = $"{number}";
			}

			// the argument and the member of the same name have different types
			public FullName(int last)
			{
				Last = $"{last}";
			}

			// the first argument has a member, but that member has no column
			public FullName(char initial, string? last)
			{
				Initial = initial;
				First   = $"{initial}.";
				Last    = last;
			}

			[NotColumn] public char    Initial { get; }
			            public string? Last    { get; set; }

			public static FullName Parse(string? first, string? last) => new(first?.Trim(), last?.Trim());
		}

		class TitledRow
		{
			[Column] public string? Title { get; set; }
		}

		[Table("NestedCtorSetter")]
		[Column("First", "Name.First")]
		[Column("Last",  "Name.Last")]
		sealed class NestedNameRow : TitledRow
		{
			public NestedNameRow()
			{
			}

			public NestedNameRow(string? title)
			{
				Title = title;
			}

			[PrimaryKey] public int      Id   { get; set; }
			             public FullName Name { get; set; } = null!;
		}

		static readonly NameRow _seed = new() { Id = 1, First = "first", Last = "last", Title = "title" };

		static void AssertRows(ITable<NameRow> table, params NameRow[] expected)
		{
			table
				.OrderBy(r => r.Id)
				.ToArray()
				.ShouldBe(expected);
		}

		[Test]
		public void Update([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([_seed]);

			db.GetTable<NestedNameRow>()
				.Where(r => r.Id == 1)
				.Update(r => new NestedNameRow { Name = new FullName(r.Name.Last, "x"), Title = "z" });

			AssertRows(table, new NameRow { Id = 1, First = "last", Last = "x", Title = "z" });
		}

		[Test]
		public void Set([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([_seed]);

			db.GetTable<NestedNameRow>()
				.Where(r => r.Id == 1)
				.Set(r => r.Name, r => new FullName("x", r.Title))
				.Update();

			AssertRows(table, new NameRow { Id = 1, First = "x", Last = "title", Title = "title" });
		}

		[Test]
		public void Insert([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([_seed]);
			var       first = "x";

			db.GetTable<NestedNameRow>()
				.Insert(() => new NestedNameRow { Id = 2, Name = new FullName(first, "y"), Title = "z" });

			AssertRows(table, _seed, new NameRow { Id = 2, First = "x", Last = "y", Title = "z" });
		}

		[Test]
		public void InsertByValue([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([_seed]);

			db.GetTable<NestedNameRow>()
				.Value(r => r.Id, 2)
				.Value(r => r.Name, () => new FullName("x", "y"))
				.Insert();

			AssertRows(table, _seed, new NameRow { Id = 2, First = "x", Last = "y" });
		}

		[Test]
		public void InsertFromQuery([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([_seed]);

			table
				.Where(r => r.Id == 1)
				.Insert(
					db.GetTable<NestedNameRow>(),
					r => new NestedNameRow { Id = r.Id + 1, Name = new FullName(r.Last, r.First), Title = r.Title });

			AssertRows(table, _seed, new NameRow { Id = 2, First = "last", Last = "first", Title = "title" });
		}

		[Test]
		public void InsertOrUpdate([InsertOrUpdateDataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([_seed]);

			// updates the first row and inserts the second
			foreach (var id in new[] { 1, 2 })
			{
				db.GetTable<NestedNameRow>()
					.InsertOrUpdate(
						() => new NestedNameRow { Id = id, Name = new FullName("i", "j"), Title = "z" },
						r => new NestedNameRow { Name = new FullName("u", "v") });
			}

			AssertRows(
				table,
				new NameRow { Id = 1, First = "u", Last = "v", Title = "title" },
				new NameRow { Id = 2, First = "i", Last = "j", Title = "z" });
		}

		[Test]
		public void Merge([MergeDataContextSource] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([_seed]);

			var source = new[]
			{
				new NameRow { Id = 1, First = "a", Last = "b", Title = "c" },
				new NameRow { Id = 2, First = "d", Last = "e", Title = "f" },
			};

			db.GetTable<NestedNameRow>()
				.Merge()
				.Using(source)
				.On((t, s) => t.Id == s.Id)
				.UpdateWhenMatched((t, s) => new NestedNameRow { Name = new FullName(s.Last, s.First) })
				.InsertWhenNotMatched(s => new NestedNameRow { Id = s.Id, Name = new FullName(s.Title, s.Last), Title = s.First })
				.Merge();

			AssertRows(
				table,
				new NameRow { Id = 1, First = "b", Last = "a", Title = "title" },
				new NameRow { Id = 2, First = "f", Last = "e", Title = "d" });
		}

		[Test]
		public void InitializerWinsOverArgument([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([_seed]);

			db.GetTable<NestedNameRow>()
				.Where(r => r.Id == 1)
				.Update(r => new NestedNameRow("z") { Title = "t", Name = new FullName("x", "y") { First = "i" } });

			AssertRows(table, new NameRow { Id = 1, First = "i", Last = "y", Title = "t" });
		}

		[Test]
		public void ArgumentWithoutMember([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([_seed]);

			var rows = db.GetTable<NestedNameRow>()
				.Where(r => r.Id == 1);

			// nothing says which column 5 belongs to
			Assert.That(
				() => rows.Update(r => new NestedNameRow { Name = new FullName("x", 5), Title = "z" }),
				Throws
					.TypeOf<LinqToDBException>()
					.With.Message.Contains("Argument 'number' of 'FullName'"));

			Assert.That(
				() => rows.Update(r => new NestedNameRow { Name = new FullName(5), Title = "z" }),
				Throws
					.TypeOf<LinqToDBException>()
					.With.Message.Contains("Argument 'last' of 'FullName' matches none of its mapped members by name and type"));

			Assert.That(
				() => rows.Update(r => new NestedNameRow { Name = new FullName('x', "y"), Title = "z" }),
				Throws
					.TypeOf<LinqToDBException>()
					.With.Message.Contains("Argument 'initial' of 'FullName'"));

			AssertRows(table, _seed);

			// every column has a value here, so the argument doesn't matter
			rows.Update(r => new NestedNameRow { Name = new FullName("x", 5) { First = "i", Last = "j" } });

			AssertRows(table, new NameRow { Id = 1, First = "i", Last = "j", Title = "title" });
		}

		[Test]
		public void ValueFromMethod([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([_seed]);

			// the method may change its arguments, so they are no column values
			Assert.That(
				() => db.GetTable<NestedNameRow>()
					.Update(r => new NestedNameRow { Name = FullName.Parse(r.Name.First, r.Name.Last), Title = "z" }),
				Throws
					.TypeOf<LinqToDBException>()
					.With.Message.Contains("A method cannot create the value of several columns"));

			AssertRows(table, _seed);
		}

		// only SQL Server stores the returned rows of an update in a table
		[Test]
		public void OutputInto([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			using var db     = GetDataContext(context);
			using var table  = db.CreateLocalTable([_seed]);
			using var output = db.CreateLocalTable<NameRow>("NestedCtorOutput");

			var target = db
				.GetTable<NestedNameRow>()
				.TableName("NestedCtorOutput");

			db.GetTable<NestedNameRow>()
				.Where(r => r.Id == 1)
				.UpdateWithOutputInto(
					r => new NestedNameRow { Title = "z" },
					target,
					(deleted, inserted) => new NestedNameRow
					{
						Id    = inserted.Id,
						Name  = new FullName(inserted.Name.Last, inserted.Name.First),
						Title = inserted.Title,
					});

			AssertRows(output, new NameRow { Id = 1, First = "last", Last = "first", Title = "z" });
		}

		[Test]
		public void CopyOfWholeValue([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([_seed]);

			var rows = db.GetTable<NestedNameRow>();

			rows
				.Where(r => r.Id == 1)
				.Insert(
					rows,
					r => new NestedNameRow { Id = r.Id + 1, Name = r.Name, Title = "copy" });

			AssertRows(table, _seed, _seed with { Id = 2, Title = "copy" });
		}

		[Test]
		public void Output([IncludeDataSources(true, FeatureUpdateOutput)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([_seed]);

			var rows = db.GetTable<NestedNameRow>()
				.Where(r => r.Id == 1);

			var name = rows
				.UpdateWithOutput(
					r => new NestedNameRow { Name = new FullName("x", "y") },
					(deleted, inserted) => new { Name = new FullName(inserted.Name.Last, inserted.Name.First) })
				.AsEnumerable()
				.Single()
				.Name;

			name.First.ShouldBe("y");
			name.Last .ShouldBe("x");

			// one argument has no member, and one column is selected several times
			var row = rows
				.UpdateWithOutput(
					r => new NestedNameRow { Title = "z" },
					(deleted, inserted) => new
					{
						Name  = new FullName(inserted.Name.First, inserted.Id),
						Copy  = new FullName(inserted.Title, inserted.Title),
						inserted.Title,
						inserted.Name.Last,
					})
				.AsEnumerable()
				.Single();

			row.Name.First.ShouldBe("x");
			row.Name.Last .ShouldBe("1");
			row.Copy.First.ShouldBe("z");
			row.Copy.Last .ShouldBe("z");
			row.Title     .ShouldBe("z");
			row.Last      .ShouldBe("y");

			AssertRows(table, new NameRow { Id = 1, First = "x", Last = "y", Title = "z" });
		}
	}
}
