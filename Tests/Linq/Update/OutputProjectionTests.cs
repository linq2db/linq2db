using System.Linq;

using LinqToDB;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.xUpdate
{
	/// <summary>
	/// The values returned by an OUTPUT / RETURNING clause reach the members they were selected for.
	/// </summary>
	[TestFixture]
	public class OutputProjectionTests : TestBase
	{
		const string InsertOutput = $"{TestProvName.AllSqlServer},{TestProvName.AllFirebird},{TestProvName.AllMariaDB},{TestProvName.AllPostgreSQL},{TestProvName.AllSQLite},{TestProvName.AllYdb},{TestProvName.AllDuckDB}";
		const string UpdateOutput = $"{TestProvName.AllSqlServer},{TestProvName.AllFirebird},{TestProvName.AllPostgreSQL},{TestProvName.AllSQLite},{TestProvName.AllYdb},{TestProvName.AllDuckDB}";
		const string DeleteOutput = InsertOutput;

		// YDB returns columns only, no expressions
		const string DeleteOutputWithExpressions = $"{TestProvName.AllSqlServer},{TestProvName.AllFirebird},{TestProvName.AllMariaDB},{TestProvName.AllPostgreSQL},{TestProvName.AllSQLite},{TestProvName.AllDuckDB}";

		[Table("OutputProjection")]
		sealed class Row
		{
			[PrimaryKey]          public int     Id    { get; set; }
			[Column(Length = 50)] public string? First { get; set; }
			[Column(Length = 50)] public string? Last  { get; set; }
			[Column(Length = 50)] public string? Note  { get; set; }

			public static readonly Row[] Data = [new () { Id = 1, First = "first", Last = "last", Note = "note" }];
		}

		// the constructor takes the columns in another order than they are mapped
		[Table("OutputProjection")]
		sealed class ImmutableRow(string? note, string? last, string? first, int id)
		{
			[PrimaryKey]          public int     Id    { get; } = id;
			[Column(Length = 50)] public string? First { get; } = first;
			[Column(Length = 50)] public string? Last  { get; } = last;
			[Column(Length = 50)] public string? Note  { get; } = note;

			public override string ToString() => $"{Id} {First} {Last} {Note}";
		}

		sealed class FullName
		{
			public string? First { get; set; }
			public string? Last  { get; set; }
		}

		// the columns of the nested object are mapped after the others and read before them
		[Table("OutputProjection")]
		[Column("First", "Name.First")]
		[Column("Last",  "Name.Last")]
		sealed class NestedRow(int id, FullName name, string? note)
		{
			[PrimaryKey]          public int      Id   { get; } = id;
			                      public FullName Name { get; } = name;
			[Column(Length = 50)] public string?  Note { get; } = note;

			public override string ToString() => $"{Id} {Name.First} {Name.Last} {Note}";
		}

		[Test]
		public void DeleteRepeatedColumn([IncludeDataSources(true, DeleteOutput)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Row.Data);

			var row = table
				.Where(r => r.Id == 1)
				.DeleteWithOutput(d => new { Key = d.Id, SameKey = d.Id, d.First, d.Last })
				.AsEnumerable()
				.Single();

			row.ShouldBe(new { Key = 1, SameKey = 1, First = (string?)"first", Last = (string?)"last" });
		}

		[Test]
		public void InsertRepeatedColumn([IncludeDataSources(true, InsertOutput)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<Row>();

			var row = table.InsertWithOutput(
				() => new Row { Id = 2, First = "f", Last = "l" },
				i => new { Key = i.Id, SameKey = i.Id, i.First, i.Last });

			row.ShouldBe(new { Key = 2, SameKey = 2, First = (string?)"f", Last = (string?)"l" });
		}

		[Test]
		public void UpdateRepeatedColumn([IncludeDataSources(true, UpdateOutput)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Row.Data);

			var row = table
				.Where(r => r.Id == 1)
				.Set(r => r.Last, "l")
				.UpdateWithOutput((d, i) => new { Key = i.Id, SameKey = i.Id, i.First, i.Last })
				.AsEnumerable()
				.Single();

			row.ShouldBe(new { Key = 1, SameKey = 1, First = (string?)"first", Last = (string?)"l" });
		}

		[Test]
		public void DeleteRepeatedExpression([IncludeDataSources(true, DeleteOutputWithExpressions)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Row.Data);

			var row = table
				.Where(r => r.Id == 1)
				.DeleteWithOutput(d => new { Next = d.Id + 1, SameNext = d.Id + 1, d.First, d.Last })
				.AsEnumerable()
				.Single();

			row.ShouldBe(new { Next = 2, SameNext = 2, First = (string?)"first", Last = (string?)"last" });
		}

		[Test]
		public void DeleteEntityBesideMember([IncludeDataSources(true, DeleteOutput)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Row.Data);

			var row = table
				.Where(r => r.Id == 1)
				.DeleteWithOutput(d => new { d.Last, Row = d, d.First })
				.AsEnumerable()
				.Single();

			row.Last.ShouldBe("last");
			row.First.ShouldBe("first");
			row.Row.Id.ShouldBe(1);
			row.Row.First.ShouldBe("first");
			row.Row.Last.ShouldBe("last");
			row.Row.Note.ShouldBe("note");
		}

		[Test]
		public void DeleteNullableObject([IncludeDataSources(true, DeleteOutputWithExpressions)] string context, [Values] bool isNull)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Row.Data);

			var id  = isNull ? 1 : 2;
			var row = table
				.Where(r => r.Id == 1)
				.DeleteWithOutput(d => new { Name = d.Id == id ? null : new { d.First }, d.Last })
				.AsEnumerable()
				.Single();

			row.Last.ShouldBe("last");

			if (isNull)
				row.Name.ShouldBeNull();
			else
				row.Name!.First.ShouldBe("first");
		}

		[Test]
		public void ConstructorOrder([IncludeDataSources(true, UpdateOutput)] string context)
		{
			using var db    = GetDataContext(context);
			using var local = db.CreateLocalTable(Row.Data);

			var table = db.GetTable<ImmutableRow>();

			table
				.InsertWithOutput(new ImmutableRow("n", "l", "f", 2))
				.ToString()
				.ShouldBe("2 f l n");

			table
				.Where(r => r.Id == 1)
				.Set(r => r.Note, "new")
				.UpdateWithOutput((d, i) => i)
				.AsEnumerable()
				.Single()
				.ToString()
				.ShouldBe("1 first last new");

			table
				.Where(r => r.Id == 2)
				.DeleteWithOutput()
				.AsEnumerable()
				.Single()
				.ToString()
				.ShouldBe("2 f l n");
		}

		[Test]
		public void ConstructorOrderNested([IncludeDataSources(true, UpdateOutput)] string context)
		{
			using var db    = GetDataContext(context);
			using var local = db.CreateLocalTable(Row.Data);

			var table = db.GetTable<NestedRow>();

			table
				.InsertWithOutput(new NestedRow(2, new FullName { First = "f", Last = "l" }, "n"))
				.ToString()
				.ShouldBe("2 f l n");

			table
				.Where(r => r.Id == 1)
				.Set(r => r.Note, "new")
				.UpdateWithOutput((d, i) => i)
				.AsEnumerable()
				.Single()
				.ToString()
				.ShouldBe("1 first last new");

			table
				.Where(r => r.Id == 2)
				.DeleteWithOutput()
				.AsEnumerable()
				.Single()
				.ToString()
				.ShouldBe("2 f l n");
		}

		[Test]
		public void NoColumns([IncludeDataSources(true, DeleteOutputWithExpressions)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Row.Data);

			// nothing to read, but a row comes back for each deleted one
			table
				.Where(r => r.Id == 1)
				.DeleteWithOutput(d => new { })
				.AsEnumerable()
				.Count()
				.ShouldBe(1);
		}

		static string ClientOnly(string? value) => $"<{value}>";

		[Test]
		public void ClientMethod([IncludeDataSources(true, UpdateOutput)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Row.Data);

			Assert.That(
				() => table.InsertWithOutput(() => new Row { Id = 2 }, i => new { Text = ClientOnly(i.First), i.Last }),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));

			Assert.That(
				() => table
					.Set(r => r.Last, "l")
					.UpdateWithOutput((d, i) => new { Text = ClientOnly(i.First), i.Last })
					.ToArray(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));

			Assert.That(
				() => table
					.DeleteWithOutput(d => new { Text = ClientOnly(d.First), d.Last })
					.ToArray(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));

			// refused before anything was sent
			var row = table.Single();

			row.Id.ShouldBe(1);
			row.Last.ShouldBe("last");
		}

		[Test]
		public void Collection([IncludeDataSources(true, DeleteOutput)] string context, [Values] bool ofTheRow)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Row.Data);

			var rows = ofTheRow
				? table.DeleteWithOutput(d => new
				{
					d.Id,
					Notes = table
						.Where(r => r.Id >= d.Id)
						.Select(r => r.Note)
						.ToList(),
				})
				: table.DeleteWithOutput(d => new
				{
					d.Id,
					Notes = table
						.Select(r => r.Note)
						.ToList(),
				});

			Assert.That(
				() => rows.ToArray(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));

			table
				.Count()
				.ShouldBe(1);
		}
	}
}
