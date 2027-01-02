using System;
using System.Linq;

using LinqToDB;
using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.xUpdate
{
	// Update setters that build the entity through its constructor: every column has to be passed, also the unchanged ones
	[TestFixture]
	public class ConstructorSetterTests : TestBase
	{
		[Table]
		sealed record ConstructorSetterRow(
			[property: PrimaryKey]          int     Id,
			[property: Column(Length = 50)] string? Name,
			[property: Column]              int     Price);

		// the generator name gets a prefix and has at most 30 characters on Oracle 11, 31 on Firebird before 4
		[Table("CtorSetterIdentity")]
		sealed record ConstructorSetterIdentity(
			[property: PrimaryKey, Identity] int     Id,
			[property: Column(Length = 50)]  string? Name,
			[property: Column]               int     Price);

		[Table("ConstructorSetterRow")]
		sealed record ConstructorSetterNotColumn(
			[property: PrimaryKey]          int     Id,
			[property: Column(Length = 50)] string? Name,
			[property: Column]              int     Price,
			[property: NotColumn]           string? Note);

		// no column that is neither a key nor an identity can be assigned freely
		[Table("ConstructorSetterRow")]
		sealed record ConstructorSetterSkipOnUpdate(
			[property: Column, Identity]            int    Id,
			[property: PrimaryKey]                  string Name,
			[property: Column(SkipOnUpdate = true)] int    Price);

		[Table("ConstructorSetterRow")]
		sealed record ConstructorSetterAssociation(
			[property: PrimaryKey]                                   int                   Id,
			[property: Column(Length = 50)]                          string?               Name,
			[property: Column]                                       int                   Price,
			[property: Association(ThisKey = "Id", OtherKey = "Id")] ConstructorSetterRow? Other);

		[Table("ConstructorSetterRow")]
		sealed record ConstructorSetterOnlyKeys(
			[property: Column, Identity] int    Id,
			[property: PrimaryKey]       string Name);

		[Table("ConstructorSetterRow")]
		sealed record ConstructorSetterKeyAndNote(
			[property: PrimaryKey] int     Id,
			[property: NotColumn]  string? Note);

		[Table("ConstructorSetterRow")]
		sealed record ConstructorSetterInitializer(
			[property: PrimaryKey]          int     Id,
			[property: Column(Length = 50)] string? Name)
		{
			[Column] public int Price { get; init; }
		}

		sealed class NestedName
		{
			public string? Value { get; set; }
		}

		[Table("ConstructorSetterRow")]
		[Column("Name", "Name.Value")]
		sealed record ConstructorSetterNested(
			[property: PrimaryKey] int        Id,
			                       NestedName Name,
			[property: Column]     int        Price);

		sealed class BracketsConverter() : ValueConverter<string, string>(v => "<" + v + ">", v => v.Substring(1, v.Length - 2), false);

		[Table("ConstructorSetterRow")]
		sealed record ConstructorSetterConverter(
			[property: PrimaryKey]                                                        int    Id,
			[property: Column, ValueConverter(ConverterType = typeof(BracketsConverter))] string Name,
			[property: Column]                                                            int    Price);

		static readonly ConstructorSetterRow[] _rows = [new (1, "one", 10), new (2, "two", 20)];

		static void RowsShouldBe(ITable<ConstructorSetterRow> table, params ConstructorSetterRow[] expected)
		{
			var rows = table
				.OrderBy(r => r.Id)
				.ToArray();

			rows.ShouldBe(expected);
		}

		static void InsertIdentityRow(ITable<ConstructorSetterIdentity> table)
		{
			table
				.Value(r => r.Name, "one")
				.Value(r => r.Price, 10)
				.Insert();
		}

		// the SET list of the last statement, null for a remote context
		static string? SetList(IDataContext db)
		{
			if (db is not DataConnection { LastQuery: { } sql })
				return null;

			var start = sql.LastIndexOf("SET", StringComparison.Ordinal);
			var end   = sql.IndexOf("WHERE", start, StringComparison.Ordinal);

			return end < 0 ? sql.Substring(start) : sql.Substring(start, end - start);
		}

		static void OnlyPriceIsSet(IDataContext db)
		{
			if (SetList(db) is { } set)
			{
				set.ShouldContain("Price");
				set.ShouldNotContain("Name");
				set.ShouldNotContain("Id");
			}
		}

		[Test]
		public void UpdateSetsOnlyChangedColumn([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			table
				.Where(r => r.Id == 1)
				.Update(r => new ConstructorSetterRow(r.Id, r.Name, 5));

			if (context.IsAnyOf(TestProvName.AllSQLite, TestProvName.AllSqlServer))
				OnlyPriceIsSet(db);

			RowsShouldBe(table, new (1, "one", 5), new (2, "two", 20));
		}

		[Test]
		public void UpdateKeepsInitializedMember([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			db.GetTable<ConstructorSetterInitializer>()
				.Where(r => r.Id == 1)
				.Update(r => new ConstructorSetterInitializer(r.Id, r.Name) { Price = r.Price });

			if (context.IsAnyOf(TestProvName.AllSQLite, TestProvName.AllSqlServer))
				OnlyPriceIsSet(db);

			RowsShouldBe(table, _rows);
		}

		// SQL Server, DB2, Informix, Sybase, SQL CE and Access refuse to assign an identity column even to itself, YDB a key; ClickHouse has no identity
		[Test]
		public void UpdateLeavesIdentityOut([DataSources(TestProvName.AllClickHouse)] string context, [Values] bool changes)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<ConstructorSetterIdentity>();

			InsertIdentityRow(table);

			if (changes)
				table.Update(r => new ConstructorSetterIdentity(r.Id, r.Name, 5));
			else
				table.Update(r => new ConstructorSetterIdentity(r.Id, r.Name, r.Price));

			SetList(db)?.ShouldNotContain("[Id]");

			var row = table.Single();

			row.Name.ShouldBe("one");
			row.Price.ShouldBe(changes ? 5 : 10);
		}

		// YDB, ClickHouse and Sybase cannot update the first rows of an ordered query
		[Test]
		public void UpdateOfFirstRowsLeavesIdentityOut([DataSources(TestProvName.AllYdb, TestProvName.AllClickHouse, TestProvName.AllSybase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<ConstructorSetterIdentity>();

			InsertIdentityRow(table);

			table
				.OrderBy(r => r.Id)
				.Take(1)
				.Update(r => new ConstructorSetterIdentity(r.Id, r.Name, 5));

			SetList(db)?.ShouldNotContain("[Name]");

			var row = table.Single();

			row.Name.ShouldBe("one");
			row.Price.ShouldBe(5);
		}

		// SQL Server is the only database that updates a table through a CTE
		[Test]
		public void UpdateOfCteLeavesIdentityOut([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string context, [Values] bool changes)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<ConstructorSetterIdentity>();

			InsertIdentityRow(table);

			var cte = table
				.Where(r => r.Price == 10)
				.AsCte();

			if (changes)
				cte.Update(r => new ConstructorSetterIdentity(r.Id, r.Name, 5));
			else
				cte.Update(r => new ConstructorSetterIdentity(r.Id, r.Name, r.Price));

			if (changes)
				SetList(db)?.ShouldNotContain("[Name]");

			var row = table.Single();

			row.Name.ShouldBe("one");
			row.Price.ShouldBe(changes ? 5 : 10);
		}

		// SQL Server is the only database that updates a table through a CTE
		[Test]
		public void UpdateOfCteKeepsProjectedValue([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string context, [Values("a", "b")] string name)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			table
				.Where(r => r.Id == 1)
				.AsCte()
				.Select(r => new ConstructorSetterRow(r.Id, name, r.Price))
				.Update(r => new ConstructorSetterRow(r.Id, r.Name, 5));

			RowsShouldBe(table, new (1, name, 5), new (2, "two", 20));
		}

		// the unchanged columns are read through a derived table over the CTE; SQL Server is the only database that updates a table through a CTE
		[Test]
		public void UpdateOfFirstCteRowsLeavesIdentityOut([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string context, [Values] bool joined)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<ConstructorSetterIdentity>();

			InsertIdentityRow(table);

			var cte = table
				.Where(r => r.Price == 10)
				.AsCte();

			if (joined)
				cte
					.InnerJoin(table, (r, other) => r.Id == other.Id, (r, other) => new { r, other })
					.Take(1)
					.Update(x => x.r, x => new ConstructorSetterIdentity(x.r.Id, "projected", 5));
			else
				cte
					.Select(r => new ConstructorSetterIdentity(r.Id, "projected", r.Price))
					.Take(1)
					.Update(r => new ConstructorSetterIdentity(r.Id, r.Name, 5));

			var row = table.Single();

			row.Name.ShouldBe("projected");
			row.Price.ShouldBe(5);
		}

		// SQL Server refuses to assign a column the CTE computes, also to itself; no other database updates a table through a CTE
		[Test]
		public void UpdateOfCteLeavesComputedColumnOut([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string context, [Values] bool changes)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			var cte = table
				.Where(r => r.Id == 1)
				.Select(r => new ConstructorSetterRow(r.Id, r.Name + "!", r.Price))
				.AsCte();

			if (changes)
				cte.Update(r => new ConstructorSetterRow(r.Id, r.Name, 5));
			else
				cte.Update(r => new ConstructorSetterRow(r.Id, r.Name, r.Price));

			RowsShouldBe(table, new (1, "one", changes ? 5 : 10), new (2, "two", 20));
		}

		// SQL Server is the only database that updates a table through a CTE
		[Test]
		public void UpdateOfCteKeepsSwappedColumns([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string context, [Values] bool projected)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			var cte = table
				.Where(r => r.Id == 1)
				.AsCte();

			if (projected)
				cte
					.Select(r => new ConstructorSetterRow(r.Price, r.Name, r.Id))
					.Update(r => new ConstructorSetterRow(r.Id, r.Name, r.Price));
			else
				cte.Update(r => new ConstructorSetterRow(r.Price, r.Name, r.Id));

			RowsShouldBe(table, new (2, "two", 20), new (10, "one", 1));
		}

		// SQL Server is the only database that updates a table through a CTE
		[Test]
		public void UpdateOfCteKeepsValueOfOtherRow([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			var cte = table.AsCte();

			cte
				.InnerJoin(cte, (r, other) => other.Id == r.Id + 1, (r, other) => new { r, other })
				.Update(x => x.r, x => new ConstructorSetterRow(x.r.Id, x.other.Name, x.r.Price));

			RowsShouldBe(table, new (1, "two", 10), new (2, "two", 20));
		}

		// SQL Server is the only database that updates a table through a CTE
		[Test]
		public void UpdateOfNestedCteSetsChangedColumn([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string context, [Values] bool changes)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<ConstructorSetterIdentity>();

			InsertIdentityRow(table);

			var cte = table
				.Where(r => r.Price == 10)
				.AsCte()
				.Where(r => r.Name == "one")
				.AsCte();

			if (changes)
				cte.Update(r => new ConstructorSetterIdentity(r.Id, r.Name, 5));
			else
				cte.Update(r => new ConstructorSetterIdentity(r.Id, r.Name, r.Price));

			var row = table.Single();

			row.Name.ShouldBe("one");
			row.Price.ShouldBe(changes ? 5 : 10);
		}

		// a key column cannot be assigned on YDB
		[Test]
		public void UpdateWithoutChangesLeavesKeyOut([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			table
				.Where(r => r.Id == 1)
				.Update(r => new ConstructorSetterRow(r.Id, r.Name, r.Price));

			if (context.IsAnyOf(TestProvName.AllSQLite, TestProvName.AllSqlServer))
				SetList(db)?.ShouldNotContain("Id");

			RowsShouldBe(table, _rows);
		}

		// only the SET list matters, which YDB, Oracle and the rest get from the same code
		[Test]
		public void UpdateWithoutChangesPrefersColumnThatIsNoKey([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllSqlServer)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			db.GetTable<ConstructorSetterSkipOnUpdate>()
				.Where(r => r.Id == 1)
				.Update(r => new ConstructorSetterSkipOnUpdate(r.Id, r.Name, r.Price));

			OnlyPriceIsSet(db);
			RowsShouldBe(table, _rows);
		}

		// only the SET list matters, which SQL Server, Oracle and the rest get from the same code; YDB cannot assign the column that is left, the key of the real table
		[Test]
		public void UpdateWithoutChangesPrefersIdentityToKey([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			db.GetTable<ConstructorSetterOnlyKeys>()
				.Where(r => r.Id == 1)
				.Update(r => new ConstructorSetterOnlyKeys(r.Id, r.Name));

			SetList(db)?.ShouldNotContain("Name");
			RowsShouldBe(table, _rows);
		}

		// a table with nothing but its key: the SET list needs a column, and Note has none;
		// only the SET list matters, which Oracle, PostgreSQL and the rest get from the same code
		[Test]
		public void UpdateWithoutChangesAssignsKeyOfKeyOnlyTable([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			db.GetTable<ConstructorSetterKeyAndNote>()
				.Where(r => r.Id == 1)
				.Update(r => new ConstructorSetterKeyAndNote(r.Id, r.Note));

			SetList(db)?.ShouldContain("Id");
			RowsShouldBe(table, _rows);
		}

		// UpdateWithOutput has no counterpart on MySQL, Oracle and most other databases
		[Test]
		public void UpdateWithOutputSetsOnlyChangedColumn([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			var output = table
				.Where(r => r.Id == 1)
				.UpdateWithOutput(r => new ConstructorSetterRow(r.Id, r.Name, 5), (_, inserted) => inserted.Price)
				.ToArray();

			output.ShouldBe([5]);

			if (context.IsAnyOf(TestProvName.AllSQLite, TestProvName.AllSqlServer))
				OnlyPriceIsSet(db);

			RowsShouldBe(table, new (1, "one", 5), new (2, "two", 20));
		}

		[Test]
		public void UpdateKeepsProjectedValue([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			table
				.Where(r => r.Id == 1)
				.Select(r => new ConstructorSetterRow(r.Id, "projected", r.Price))
				.Update(r => new ConstructorSetterRow(r.Id, r.Name, 5));

			RowsShouldBe(table, new (1, "projected", 5), new (2, "two", 20));
		}

		[Test]
		public void UpdateKeepsProjectedNestedValue([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			db.GetTable<ConstructorSetterNested>()
				.Where(r => r.Id == 1)
				.Select(r => new ConstructorSetterNested(r.Id, new NestedName { Value = "projected" }, r.Price))
				.Update(r => new ConstructorSetterNested(r.Id, r.Name, 5));

			RowsShouldBe(table, new (1, "projected", 5), new (2, "two", 20));
		}

		// the value is built in a derived table, before it meets its column; YDB, ClickHouse, SQL CE and Access cannot update from one
		[Test]
		public void UpdateConvertsProjectedValue([DataSources(TestProvName.AllYdb, TestProvName.AllClickHouse, TestProvName.AllSqlCe, TestProvName.AllAccess)] string context, [Values("a", "b")] string name)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			db.GetTable<ConstructorSetterConverter>()
				.Where(r => r.Id == 1)
				.Select(r => new ConstructorSetterConverter(r.Id, name, r.Price))
				.AsSubQuery()
				.Update(r => new ConstructorSetterConverter(r.Id, r.Name, 5));

			RowsShouldBe(table, new (1, $"<{name}>", 5), new (2, "two", 20));
		}

		// YDB and ClickHouse have no UPDATE over a join
		[Test]
		public void UpdateKeepsValueProjectedOverJoin([DataSources(TestProvName.AllYdb, TestProvName.AllClickHouse)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			table
				.InnerJoin(table, (r, other) => r.Id == other.Id + 1, (r, other) => new ConstructorSetterRow(r.Id, "projected", r.Price))
				.Update(r => new ConstructorSetterRow(r.Id, r.Name, 5));

			RowsShouldBe(table, new (1, "one", 10), new (2, "projected", 5));
		}

		// YDB and ClickHouse have no UPDATE over a join, SQL CE cannot read the joined table in SET;
		// Sybase gets an UPDATE that leaves its target out of FROM when the other class maps to the same table, with a Set chain too
		[Test]
		public void UpdateKeepsValueOfJoinedTable([DataSources(TestProvName.AllYdb, TestProvName.AllClickHouse, TestProvName.AllSqlCe, TestProvName.AllSybase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			table
				.InnerJoin(db.GetTable<ConstructorSetterNotColumn>(), (r, other) => r.Id == other.Id + 1, (r, other) => new ConstructorSetterRow(r.Id, other.Name, r.Price))
				.Update(r => new ConstructorSetterRow(r.Id, r.Name, 5));

			RowsShouldBe(table, new (1, "one", 10), new (2, "one", 5));
		}

		// both sides are rows of the updated table, so there is no telling which one to update;
		// refused while the query is built, the same way for SQL Server, Oracle and the rest
		[Test]
		public void UpdateRefusesProjectionOfTwoTargets([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			var query = table.InnerJoin(table, (r, other) => r.Id == other.Id + 1, (r, other) => new ConstructorSetterRow(r.Id, other.Name, r.Price));

			Assert.That(
				() => query.Update(r => new ConstructorSetterRow(r.Id, r.Name, 5)),
				Throws.InstanceOf<LinqToDBException>().With.Message.Contains("Cannot find target table"));
		}

		// a row of the CTE and a row of the table it reads: the same two targets;
		// refused while the query is built, the same way for SQL Server, Oracle and the rest
		[Test]
		public void UpdateRefusesProjectionOfJoinedCte([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] bool cteFirst)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			var cte   = table.AsCte();
			var query = cteFirst
				? cte.InnerJoin(table, (r, other) => r.Id == other.Id + 1, (r, other) => new ConstructorSetterRow(r.Id, other.Name, r.Price))
				: table.InnerJoin(cte, (r, other) => r.Id == other.Id + 1, (r, other) => new ConstructorSetterRow(r.Id, other.Name, r.Price));

			Assert.That(
				() => query.Update(r => new ConstructorSetterRow(r.Id, r.Name, 5)),
				Throws.InstanceOf<LinqToDBException>().With.Message.Contains("Cannot find target table"));
		}

		// most databases cannot update a CTE, so it is no target for an update over a join;
		// refused while the query is built, the same way for SQL Server, Oracle and the rest
		[Test]
		public void UpdateRefusesProjectionOfCteJoinedWithOtherClass([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			var query = table
				.AsCte()
				.InnerJoin(db.GetTable<ConstructorSetterNotColumn>(), (r, other) => r.Id == other.Id + 1, (r, other) => new ConstructorSetterRow(r.Id, other.Name, r.Price));

			Assert.That(
				() => query.Update(r => new ConstructorSetterRow(r.Id, r.Name, 5)),
				Throws.InstanceOf<LinqToDBException>().With.Message.Contains("Cannot find target table"));
		}

		// refused while the query is built, the same way for SQL Server, Oracle and the rest
		[Test]
		public void UpdateRefusesGroupedRows([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			var query = table
				.GroupBy(r => r.Name)
				.Select(g => new ConstructorSetterRow(g.Max(r => r.Id), g.Key, 0));

			Assert.That(
				() => query.Update(r => new ConstructorSetterRow(r.Id, r.Name, 5)),
				Throws.InstanceOf<LinqToDBException>().With.Message.Contains("Cannot find target table"));
		}

		// a grouped query on the other side of the join is no obstacle;
		// YDB and ClickHouse have no UPDATE over a join, SQL CE and Access cannot read the joined group in SET
		[Test]
		public void UpdateKeepsValueOfJoinedGroup([DataSources(TestProvName.AllYdb, TestProvName.AllClickHouse, TestProvName.AllSqlCe, TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			var groups = table
				.GroupBy(r => r.Id)
				.Select(g => new { Id = g.Key, Total = g.Sum(r => r.Price) });

			table
				.InnerJoin(groups, (r, g) => r.Id == g.Id + 1, (r, g) => new ConstructorSetterRow(r.Id, r.Name, g.Total))
				.Update(r => new ConstructorSetterRow(r.Id, "joined", r.Price));

			RowsShouldBe(table, new (1, "one", 10), new (2, "joined", 10));
		}

		[Test]
		public void UpdateLeavesOutMemberWithoutColumn([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			db.GetTable<ConstructorSetterNotColumn>()
				.Where(r => r.Id == 1)
				.Update(r => new ConstructorSetterNotColumn(r.Id, r.Name, 5, r.Note));

			RowsShouldBe(table, new (1, "one", 5), new (2, "two", 20));
		}

		// the projected value has no column either, so there is nothing to write
		[Test]
		public void UpdateIgnoresProjectedValueWithoutColumn([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			db.GetTable<ConstructorSetterNotColumn>()
				.Where(r => r.Id == 1)
				.Select(r => new ConstructorSetterNotColumn(r.Id, r.Name, r.Price, "note"))
				.Update(r => new ConstructorSetterNotColumn(r.Id, r.Name, 5, r.Note));

			RowsShouldBe(table, new (1, "one", 5), new (2, "two", 20));
		}

		[Test]
		public void UpdateLeavesOutAssociation([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			db.GetTable<ConstructorSetterAssociation>()
				.Where(r => r.Id == 1)
				.Update(r => new ConstructorSetterAssociation(r.Id, r.Name, 5, r.Other));

			RowsShouldBe(table, new (1, "one", 5), new (2, "two", 20));
		}

		// YDB and ClickHouse have no UPDATE over a join, SQL CE cannot read the joined table in SET;
		// Sybase gets an UPDATE that leaves its target out of FROM when the other class maps to the same table, with a Set chain too
		[Test]
		[Obsolete("Remove byTable after API removed")]
		public void UpdateOfJoinedRowLeavesOutMemberWithoutColumn([DataSources(TestProvName.AllYdb, TestProvName.AllClickHouse, TestProvName.AllSqlCe, TestProvName.AllSybase)] string context, [Values] bool byTable)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			var rows   = db.GetTable<ConstructorSetterNotColumn>();
			var joined = rows.InnerJoin(table, (r, other) => r.Id == other.Id + 1, (r, other) => new { r, other });

			if (byTable)
				joined.Update(rows, x => new ConstructorSetterNotColumn(x.r.Id, x.other.Name, x.r.Price, x.r.Note));
			else
				joined.Update(x => x.r, x => new ConstructorSetterNotColumn(x.r.Id, x.other.Name, x.r.Price, x.r.Note));

			RowsShouldBe(table, new (1, "one", 10), new (2, "one", 20));
		}

		// a value from elsewhere has nowhere to go, so it is refused, not ignored;
		// refused while the query is built, the same way for SQL Server, Oracle and the rest
		[Test]
		public void UpdateRefusesOtherValueWithoutColumn([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			var rows   = db.GetTable<ConstructorSetterNotColumn>();
			var joined = rows.InnerJoin(rows, (r, other) => r.Id == other.Id + 1, (r, other) => new { r, other });

			Assert.That(
				() => rows.Update(r => new ConstructorSetterNotColumn(r.Id, r.Name, 5, r.Name)),
				Throws.InstanceOf<LinqToDBException>().With.Message.Contains("Note"));

			Assert.That(
				() => joined.Update(x => x.r, x => new ConstructorSetterNotColumn(x.r.Id, x.r.Name, 5, x.other.Note)),
				Throws.InstanceOf<LinqToDBException>().With.Message.Contains("Note"));
		}

		// the setter reads the source table, the statement updates another one with the same key;
		// refused while the query is built, the same way for SQL Server, Oracle and the rest
		[Test]
		[Obsolete("Remove test after API removed")]
		public void UpdateOfOtherTableRefusesValueWithoutColumn([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db     = GetDataContext(context);
			using var table  = db.CreateLocalTable(_rows);
			using var source = db.CreateLocalTable("ConstructorSetterSource", new ConstructorSetterNotColumn[] { new (1, "source", 5, null) });

			Assert.That(
				() => source.Update(db.GetTable<ConstructorSetterNotColumn>(), s => new ConstructorSetterNotColumn(s.Id, s.Name, s.Price, s.Note)),
				Throws.InstanceOf<LinqToDBException>().With.Message.Contains("Note"));
		}

		// a value from elsewhere has nowhere to go, so it is refused, not ignored; Oracle, PostgreSQL and the rest build the same setter
		[Test]
		public void MergeRefusesSourceValueWithoutColumn([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			var merge = db.GetTable<ConstructorSetterNotColumn>()
				.Merge()
				.Using(new ConstructorSetterNotColumn[] { new (1, "source", 5, "note") })
				.OnTargetKey()
				.UpdateWhenMatched((t, s) => new ConstructorSetterNotColumn(t.Id, t.Name, s.Price, s.Note));

			Assert.That(() => merge.Merge(), Throws.InstanceOf<LinqToDBException>().With.Message.Contains("Note"));
		}

		// Oracle, PostgreSQL and the rest build the same setter
		[Test]
		public void MergeLeavesOutMemberWithoutColumn([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string context, [Values] bool bySource, [Values] bool association)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			if (association)
			{
				var merge = db.GetTable<ConstructorSetterAssociation>()
					.Merge()
					.Using(new ConstructorSetterRow[] { new (1, "source", 5) })
					.On((t, s) => t.Id == s.Id);

				var update = bySource
					? merge.UpdateWhenNotMatchedBySource(t => new ConstructorSetterAssociation(t.Id, t.Name, 5, t.Other))
					: merge.UpdateWhenMatched((t, s) => new ConstructorSetterAssociation(t.Id, t.Name, s.Price, t.Other));

				update.Merge();
			}
			else
			{
				var merge = db.GetTable<ConstructorSetterNotColumn>()
					.Merge()
					.Using(new ConstructorSetterRow[] { new (1, "source", 5) })
					.On((t, s) => t.Id == s.Id);

				var update = bySource
					? merge.UpdateWhenNotMatchedBySource(t => new ConstructorSetterNotColumn(t.Id, t.Name, 5, t.Note))
					: merge.UpdateWhenMatched((t, s) => new ConstructorSetterNotColumn(t.Id, t.Name, s.Price, t.Note));

				update.Merge();
			}

			OnlyPriceIsSet(db);

			if (bySource)
				RowsShouldBe(table, new (1, "one", 10), new (2, "two", 5));
			else
				RowsShouldBe(table, new (1, "one", 5), new (2, "two", 20));
		}

		// Oracle, PostgreSQL and the rest build the same setter
		[Test]
		public void MergeRefusesSourceAssociation([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			var rows  = db.GetTable<ConstructorSetterAssociation>();
			var merge = rows
				.Merge()
				.Using(rows)
				.OnTargetKey()
				.UpdateWhenMatched((t, s) => new ConstructorSetterAssociation(t.Id, t.Name, s.Price, s.Other));

			Assert.That(() => merge.Merge(), Throws.InstanceOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
		}

		// the projected name is the row's own column, but it is NULL when the correlated subquery finds nothing;
		// YDB, ClickHouse, SQL CE, Access, Sybase, SAP HANA, Informix and Oracle 11 cannot run such a subquery in SET
		[Test]
		public void UpdateKeepsOwnColumnReadThroughSubquery([DataSources(TestProvName.AllYdb, TestProvName.AllClickHouse, TestProvName.AllSqlCe, TestProvName.AllAccess, TestProvName.AllSybase, TestProvName.AllSapHana, TestProvName.AllInformix, TestProvName.AllOracle11)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			var query =
				from r in table
				where r.Id == 1
				select new ConstructorSetterRow(
					r.Id,
					table
						.Where(o => o.Id == r.Id + 100)
						.Select(o => r.Name)
						.FirstOrDefault(),
					r.Price);

			query.Update(r => new ConstructorSetterRow(r.Id, r.Name, 5));

			RowsShouldBe(table, new (1, null, 5), new (2, "two", 20));
		}

		// YDB and ClickHouse have no UPDATE over a join, SQL CE cannot read the joined table in SET
		[Test]
		public void UpdateKeepsValueOfOtherRow([DataSources(TestProvName.AllYdb, TestProvName.AllClickHouse, TestProvName.AllSqlCe)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			table
				.InnerJoin(table, (r, other) => r.Id == other.Id + 1, (r, other) => new { r, other })
				.Update(x => x.r, x => new ConstructorSetterRow(x.r.Id, x.other.Name, x.r.Price));

			RowsShouldBe(table, new (1, "one", 10), new (2, "one", 20));
		}

		// YDB and ClickHouse cannot change a key column
		[Test]
		[ActiveIssue(6972, Configuration = TestProvName.AllMySql, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "Id = 10, Name = one, Price = 10", Details = "MySQL assigns from left to right, both columns get 10; measured on MySQL 8 and MariaDB 11")]
		public void UpdateKeepsSwappedColumns([DataSources(TestProvName.AllYdb, TestProvName.AllClickHouse)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			table
				.Where(r => r.Id == 1)
				.Update(r => new ConstructorSetterRow(r.Price, r.Name, r.Id));

			RowsShouldBe(table, new (2, "two", 20), new (10, "one", 1));
		}

		// Oracle refuses to assign a column of the match condition
		[Test]
		public void InsertOrUpdateSetsOnlyChangedColumn([InsertOrUpdateDataSources] string context, [Values] bool changes)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			if (changes)
				table.InsertOrUpdate(() => new ConstructorSetterRow(1, "new", 1), r => new ConstructorSetterRow(r.Id, r.Name, 5));
			else
				table.InsertOrUpdate(() => new ConstructorSetterRow(1, "new", 1), r => new ConstructorSetterRow(r.Id, r.Name, r.Price));

			if (context.IsAnyOf(TestProvName.AllSQLite))
			{
				if (changes)
					OnlyPriceIsSet(db);
				else
					SetList(db)?.ShouldNotContain("Id");
			}

			RowsShouldBe(table, new (1, "one", changes ? 5 : 10), new (2, "two", 20));
		}

		[Test]
		public void MergeSetsOnlyChangedColumn([MergeDataContextSource] string context, [Values] bool changes)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			var merge = table
				.Merge()
				.Using(new ConstructorSetterRow[] { new (1, "source", 5) })
				.OnTargetKey();

			var update = changes
				? merge.UpdateWhenMatched((t, s) => new ConstructorSetterRow(t.Id, t.Name, s.Price))
				: merge.UpdateWhenMatched((t, s) => new ConstructorSetterRow(t.Id, t.Name, t.Price));

			update.Merge();

			if (changes)
				OnlyPriceIsSet(db);
			else
				SetList(db)?.ShouldNotContain("Id");

			RowsShouldBe(table, new (1, "one", changes ? 5 : 10), new (2, "two", 20));
		}

		[Test]
		public void MergeKeepsSourceValue([MergeDataContextSource] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			table
				.Merge()
				.Using(new ConstructorSetterRow[] { new (1, "source", 5) })
				.OnTargetKey()
				.UpdateWhenMatched((t, s) => new ConstructorSetterRow(t.Id, s.Name, t.Price))
				.Merge();

			RowsShouldBe(table, new (1, "source", 10), new (2, "two", 20));
		}

		[Test]
		public void MergeConvertsProjectedValue([MergeDataContextSource] string context, [Values("a", "b")] string name)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			var rows = db.GetTable<ConstructorSetterConverter>();

			rows
				.Merge()
				.Using(rows
					.Where(r => r.Id == 1)
					.Select(r => new ConstructorSetterConverter(r.Id, name, r.Price)))
				.OnTargetKey()
				.UpdateWhenMatched((t, s) => new ConstructorSetterConverter(t.Id, s.Name, 5))
				.Merge();

			RowsShouldBe(table, new (1, $"<{name}>", 5), new (2, "two", 20));
		}

		// SQL Server, PostgreSQL and the rest have no UPDATE … DELETE in MERGE
		[Test]
		public void MergeThenDeleteSetsOnlyChangedColumn([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			db.GetTable<ConstructorSetterNotColumn>()
				.Merge()
				.Using(new ConstructorSetterRow[] { new (1, "source", 5), new (2, "source", 0) })
				.On((t, s) => t.Id == s.Id)
				.UpdateWhenMatchedThenDelete((t, s) => new ConstructorSetterNotColumn(t.Id, t.Name, s.Price, t.Note), (t, s) => t.Price == 0)
				.Merge();

			OnlyPriceIsSet(db);
			RowsShouldBe(table, new ConstructorSetterRow(1, "one", 5));
		}

		[Test]
		public void MergeBySourceSetsOnlyChangedColumn([MergeNotMatchedBySourceDataContextSource] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(_rows);

			table
				.Merge()
				.Using(new ConstructorSetterRow[] { new (1, "source", 5) })
				.OnTargetKey()
				.UpdateWhenNotMatchedBySource(t => new ConstructorSetterRow(t.Id, t.Name, 7))
				.Merge();

			OnlyPriceIsSet(db);
			RowsShouldBe(table, new (1, "one", 10), new (2, "two", 7));
		}

		// SQL Server, DB2, Informix and Sybase refuse to assign an identity column even to itself
		[Test]
		public void MergeLeavesIdentityOut([MergeDataContextSource] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<ConstructorSetterIdentity>();

			InsertIdentityRow(table);

			var inserted = table.Single();

			table
				.Merge()
				.Using([new ConstructorSetterIdentity(inserted.Id, "source", 5)])
				.OnTargetKey()
				.UpdateWhenMatched((t, s) => new ConstructorSetterIdentity(t.Id, t.Name, s.Price))
				.Merge();

			var updated = table.Single();

			updated.ShouldBe(new ConstructorSetterIdentity(inserted.Id, "one", 5));
		}

		[Test]
		public void MergeBySourceLeavesIdentityOut([MergeNotMatchedBySourceDataContextSource] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<ConstructorSetterIdentity>();

			InsertIdentityRow(table);

			var inserted = table.Single();

			table
				.Merge()
				.Using([new ConstructorSetterIdentity(inserted.Id + 1, "source", 5)])
				.OnTargetKey()
				.UpdateWhenNotMatchedBySource(t => new ConstructorSetterIdentity(t.Id, t.Name, 5))
				.Merge();

			var updated = table.Single();

			updated.ShouldBe(new ConstructorSetterIdentity(inserted.Id, "one", 5));
		}

		// SQL Server is the only database that merges into a CTE
		[Test]
		public void MergeIntoCteLeavesIdentityOut([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string context, [Values] bool changes)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<ConstructorSetterIdentity>();

			InsertIdentityRow(table);

			var inserted = table.Single();
			var merge    = new ConstructorSetterIdentity[] { new (inserted.Id, "source", 5) }
				.AsQueryable(db)
				.MergeInto(table.Where(t => t.Price == 10).AsCte())
				.OnTargetKey();

			var update = changes
				? merge.UpdateWhenMatched((t, s) => new ConstructorSetterIdentity(t.Id, t.Name, s.Price))
				: merge.UpdateWhenMatched((t, s) => new ConstructorSetterIdentity(t.Id, t.Name, t.Price));

			update.Merge();

			var updated = table.Single();

			updated.ShouldBe(new ConstructorSetterIdentity(inserted.Id, "one", changes ? 5 : 10));
		}
	}
}
