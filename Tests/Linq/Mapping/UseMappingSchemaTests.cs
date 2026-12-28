using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Linq.Expressions;

using JetBrains.Annotations;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Interceptors;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.xUpdate;

namespace Tests.Mapping
{
	public class UseMappingSchemaTests : TestBase
	{
		[UsedImplicitly]
		class UseMappingSchemaTestTable
		{
			[PrimaryKey]
			public int Field1 { get; set; }
			public int Field2 { get; set; }
			[Column(Name = "Column3")]
			public int Field3 { get; set; }
		}

		[Test]
		public void Test1([DataSources] string context)
		{
			using var db  = GetDataContext(context);

			using (var tmp = db.CreateLocalTable<UseMappingSchemaTestTable>())
			{
				_ = tmp.ToList();

				Assert.That(LastQuery, Does.Contain("Field1"));
			}

			using (db.UseMappingSchema(new FluentMappingBuilder(new())
				.Entity<UseMappingSchemaTestTable>()
					.Property(e => e.Field1)
						.HasColumnName("Column1")
				.Build()
				.MappingSchema))
			using (var tmp = db.CreateLocalTable<UseMappingSchemaTestTable>())
			{
				_ = tmp.ToList();

				Assert.That(LastQuery, Does.Contain("Column1"));
			}

			using (var tmp = db.CreateLocalTable<UseMappingSchemaTestTable>())
			{
				_ = tmp.ToList();

				Assert.That(LastQuery, Does.Contain("Field1"));
			}
		}

		[Test]
		public void Test2([DataSources] string context)
		{
			using var db  = GetDataContext(context);

			using var tmp = db.CreateLocalTable<UseMappingSchemaTestTable>();

			_ = tmp.ToList();

			Assert.That(LastQuery, Does.Contain("Field1"));

			using (db.UseMappingSchema(new FluentMappingBuilder(new())
				.Entity<UseMappingSchemaTestTable>()
					.HasTableName("UseMappingSchemaTestTable2")
					.Property(e => e.Field1)
						.HasColumnName("Column1")
				.Build()
				.MappingSchema))
			{
				using var tmp2 = db.CreateLocalTable<UseMappingSchemaTestTable>();

				_ = tmp.ToList();

				Assert.That(LastQuery, Does.Contain("Field1"));

				_ = tmp2.ToList();

				Assert.That(LastQuery, Does.Contain("Column1"));

				_ = tmp.ToList();

				Assert.That(LastQuery, Does.Contain("Field1"));
			}

			using var tmp3 = db.CreateLocalTable<UseMappingSchemaTestTable>("UseMappingSchemaTestTable3");

			_ = tmp.ToList();

			Assert.That(LastQuery, Does.Contain("Field1"));

			_ = tmp3.ToList();

			Assert.That(LastQuery, Does.Contain("Field1"));
		}

		[Table("SourceSchemaRow")]
		sealed class SourceSchemaRow
		{
			[PrimaryKey] public int     Id    { get; set; }
			[Column]     public int     Value { get; set; }
			[Column]     public string? Name  { get; set; }
		}

		static MappingSchema Scope(Action<EntityMappingBuilder<SourceSchemaRow>> configure)
		{
			var builder = new FluentMappingBuilder(new());

			configure(builder.Entity<SourceSchemaRow>());

			return builder.Build().MappingSchema;
		}

		// A handle created before the scope keeps its snapshot: the scope's SkipOnInsert must not drop the column.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void EntityInsertFollowsHandleSchema([DataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable<SourceSchemaRow>();

			using (db.UseMappingSchema(Scope(e => e
				.Property(p => p.Value)
				.HasSkipOnInsert())))
			{
				tmp.Insert(new SourceSchemaRow { Id = 1, Value = 5, Name = "a" }, b => b);
			}

			tmp
				.Single()
				.Value
				.ShouldBe(5);
		}

		// The scope's extra primary key must not reach the WHERE of an update through a pre-scope handle.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void EntityUpdateFollowsHandleSchema([DataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(new[] { new SourceSchemaRow { Id = 1, Value = 5, Name = "a" } });

			using (db.UseMappingSchema(Scope(e => e
				.Property(p => p.Value)
				.IsPrimaryKey())))
			{
				tmp.Update(new SourceSchemaRow { Id = 1, Value = 6, Name = "b" }, b => b);
			}

			tmp
				.Single()
				.Value
				.ShouldBe(6);
		}

		// Upsert matches on the handle's key and inserts the handle's columns.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void UpsertFollowsHandleSchema([InsertOrUpdateDataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(new[] { new SourceSchemaRow { Id = 1, Value = 5, Name = "a" } });

			using (db.UseMappingSchema(Scope(e => e
				.Property(p => p.Value)
				.IsPrimaryKey())))
			{
				tmp.Upsert(new SourceSchemaRow { Id = 1, Value = 6, Name = "b" });
			}

			var rows = tmp
				.OrderBy(r => r.Id)
				.ToList();

			rows.Count.ShouldBe(1);
			rows[0].Value.ShouldBe(6);
		}

		// Merge's default insert setter is built from the target's columns, so the scope's SkipOnInsert must not apply.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void MergeDefaultInsertFollowsHandleSchema([MergeDataContextSource] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable<SourceSchemaRow>();

			using (db.UseMappingSchema(Scope(e => e
				.Property(p => p.Value)
				.HasSkipOnInsert())))
			{
				tmp
					.Merge()
					.Using(new[] { new SourceSchemaRow { Id = 1, Value = 5, Name = "a" } })
					.OnTargetKey()
					.InsertWhenNotMatched()
					.Merge();
			}

			tmp
				.Single()
				.Value
				.ShouldBe(5);
		}

		[Table("Child")]
		sealed class ChildWithoutAssociation
		{
			[Column]    public int           ParentID { get; set; }
			[Column]    public int           ChildID  { get; set; }
			[NotColumn] public Model.Parent? Parent   { get; set; }
		}

		[Table("Child")]
		sealed class ChildHop
		{
			[Column]    public int        ParentID { get; set; }
			[Column]    public int        ChildID  { get; set; }
			[NotColumn] public ParentHop? Parent   { get; set; }
		}

		[Table("Parent")]
		sealed class ParentHop
		{
			[Column]    public int             ParentID { get; set; }
			[NotColumn] public List<ChildHop>? Children { get; set; }
		}

		static MappingSchema HopAssociations() => new FluentMappingBuilder(new())
			.Entity<ChildHop>()
				.Association(c => c.Parent, c => c.ParentID, p => p!.ParentID)
			.Entity<ParentHop>()
				.Association<ChildHop, int, int>(p => p.Children!, p => p.ParentID, c => c.ParentID)
			.Build()
			.MappingSchema;

		[Table("Child")]
		sealed class ChildWithAlias
		{
			[Column]    public int ParentID { get; set; }
			[Column]    public int ChildID  { get; set; }
			[NotColumn] public int Code     { get; set; }
		}

		// Unless a cell says otherwise, the handles below are created inside the scope and queried after it: the snapshot
		// then carries a facet the data context's schema no longer has, so a step that reads the live schema loses it.

		// An association declared only in the handle's schema is detected and resolved through it.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void AssociationFollowsHandleSchema([DataSources] string context)
		{
			using var db = GetDataContext(context);

			ITable<ChildWithoutAssociation> children;

			using (db.UseMappingSchema(new FluentMappingBuilder(new())
				.Entity<ChildWithoutAssociation>()
					.Association(c => c.Parent, c => c.ParentID, p => p!.ParentID)
				.Build()
				.MappingSchema))
			{
				children = db.GetTable<ChildWithoutAssociation>();
			}

			// Not AssertQuery: its in-memory side would read c.Parent, which only the handle's schema maps.
			var expected = Child
				.Select(c => new { c.ChildID, Parent.Single(p => p.ParentID == c.ParentID).Value1 })
				.OrderBy(r => r.ChildID)
				.ToList();

			var actual = children
				.Select(c => new { c.ChildID, c.Parent!.Value1 })
				.OrderBy(r => r.ChildID)
				.ToList();

			actual.ShouldBe(expected);
		}

		// In a join the association belongs to the second handle, whose schema differs from the join's own.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void AssociationOnSecondHandleFollowsItsSchema([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var parents = db.Parent;

			ITable<ChildWithoutAssociation> children;

			using (db.UseMappingSchema(new FluentMappingBuilder(new())
				.Entity<ChildWithoutAssociation>()
					.Association(c => c.Parent, c => c.ParentID, p => p!.ParentID)
				.Build()
				.MappingSchema))
			{
				children = db.GetTable<ChildWithoutAssociation>();
			}

			// Not AssertQuery: its in-memory side would read c.Parent, which only the handle's schema maps.
			var expected =
				from p in Parent
				join c in Child on p.ParentID equals c.ParentID
				orderby c.ChildID
				select new { c.ChildID, p.Value1 };

			var query =
				from p in parents
				join c in children on p.ParentID equals c.ParentID
				orderby c.ChildID
				select new
				{
					c.ChildID,
					c.Parent!.Value1,
				};

			query
				.ToList()
				.ShouldBe(expected.ToList());
		}

		// A member alias declared only in the handle's schema resolves to its column.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void AliasFollowsHandleSchema([DataSources] string context)
		{
			using var db = GetDataContext(context);

			ITable<ChildWithAlias> children;

			using (db.UseMappingSchema(new FluentMappingBuilder(new())
				.Entity<ChildWithAlias>()
					.Property(c => c.Code)
						.IsAlias(c => c.ChildID)
				.Build()
				.MappingSchema))
			{
				children = db.GetTable<ChildWithAlias>();
			}

			children
				.Where(c => c.Code == 11)
				.Select(c => c.ChildID)
				.ToList()
				.ShouldBe([11]);
		}

		[Table("SourceSchemaShape")]
		sealed class ShapeRow
		{
			[PrimaryKey] public int    Id   { get; set; }
			[Column]     public string Kind { get; set; } = null!;
		}

		// Integer codes on a string column: turning a code into the column's value is a schema conversion.
		[Table("SourceSchemaShape")]
		[InheritanceMapping(Code = 1, Type = typeof(ShapeCircle))]
		[InheritanceMapping(Code = 2, Type = typeof(ShapeSquare))]
		abstract class Shape
		{
			[PrimaryKey]                     public int    Id   { get; set; }
			[Column(IsDiscriminator = true)] public string Kind { get; set; } = null!;
		}

		sealed class ShapeCircle : Shape
		{
			[Association(ThisKey = nameof(Id), OtherKey = nameof(Model.Parent.ParentID))]
			public Model.Parent? Parent { get; set; }
		}

		sealed class ShapeSquare : Shape;

		static ShapeRow[] ShapeRows => [new() { Id = 1, Kind = "C1" }, new() { Id = 2, Kind = "S2" }];

		static MappingSchema ShapeCodes()
		{
			var schema = new MappingSchema();
			schema.SetConvertExpression<int, string>(code => code == 1 ? "C1" : "S2");
			return schema;
		}

		public enum ShapeKind
		{
			Circle,
			Square,
		}

		[Table("SourceSchemaShape")]
		sealed class ShapeCodeRow
		{
			[PrimaryKey] public int Id   { get; set; }
			[Column]     public int Kind { get; set; }
		}

		[Table("SourceSchemaShape")]
		sealed class ShapeKindRow
		{
			[PrimaryKey] public int       Id   { get; set; }
			[Column]     public ShapeKind Kind { get; set; }
		}

		// Enum codes on an int column without MapValue: the code's value comes from the schema's enum conversion.
		[Table("SourceSchemaShape")]
		[InheritanceMapping(Code = ShapeKind.Circle, Type = typeof(EnumCircle))]
		[InheritanceMapping(Code = ShapeKind.Square, Type = typeof(EnumSquare))]
		abstract class EnumShape
		{
			[PrimaryKey]                     public int       Id   { get; set; }
			[Column(IsDiscriminator = true)] public ShapeKind Kind { get; set; }
		}

		sealed class EnumCircle : EnumShape;

		sealed class EnumSquare : EnumShape;

		// OfType filters on the discriminator value the handle's schema converts the code to.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void OfTypeFollowsHandleSchema([DataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(new[] { new ShapeCodeRow { Id = 1, Kind = 101 }, new ShapeCodeRow { Id = 2, Kind = 102 } });

			var schema = new MappingSchema();
			schema.SetConvertExpression<ShapeKind, int>(kind => (int)kind + 101);

			ITable<EnumShape> shapes;

			using (db.UseMappingSchema(schema))
			{
				shapes = db.GetTable<EnumShape>();
			}

			shapes
				.OfType<EnumCircle>()
				.Select(s => s.Id)
				.ToList()
				.ShouldBe([1]);
		}

		// In a join the type test belongs to the second handle, whose schema differs from the join's own.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void TypeTestOnSecondHandleFollowsItsSchema([DataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(ShapeRows);

			var parents = db.Parent;

			ITable<Shape> shapes;

			using (db.UseMappingSchema(ShapeCodes()))
			{
				shapes = db.GetTable<Shape>();
			}

			var query =
				from p in parents
				join s in shapes on p.ParentID equals s.Id
				where s is ShapeCircle
				select s.Id;

			query
				.ToList()
				.ShouldBe([1]);
		}

		[Table("SourceSchemaShape")]
		abstract class PlainShape
		{
			[PrimaryKey] public int    Id   { get; set; }
			[Column]     public string Kind { get; set; } = null!;
		}

		sealed class PlainCircle : PlainShape
		{
			[Association(ThisKey = nameof(Id), OtherKey = nameof(Model.Parent.ParentID))]
			public Model.Parent? Parent { get; set; }
		}

		sealed class PlainSquare : PlainShape;

		// An association declared on a derived type joins on that type's discriminator, which only the handle's
		// schema knows here.
		[ActiveIssue(6215, Configuration = TestProvName.AllNativeAccess, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1, null]{1}but was")]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = "each equality predicate argument must depend on exactly one JOIN input")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void DerivedAssociationFollowsHandleSchema([DataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(ShapeRows);

			ITable<PlainShape> shapes;

			using (db.UseMappingSchema(new FluentMappingBuilder(new())
				.Entity<PlainShape>()
					.Inheritance(s => s.Kind, "C1", typeof(PlainCircle))
					.Inheritance(s => s.Kind, "S2", typeof(PlainSquare))
				.Build()
				.MappingSchema))
			{
				shapes = db.GetTable<PlainShape>();
			}

			shapes
				.Select(s => new { s.Id, ParentID = (int?)((PlainCircle)s).Parent!.ParentID })
				.OrderBy(x => x.Id)
				.Select(x => x.ParentID)
				.ToList()
				.ShouldBe([1, null]);
		}

		// A parameter compared with an enum column is converted to the enum by the handle's schema.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void ParameterConversionFollowsHandleSchema([DataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(new[] { new ShapeCodeRow { Id = 1, Kind = 1 }, new ShapeCodeRow { Id = 2, Kind = 2 } });

			var schema = new MappingSchema();
			schema.SetConvertExpression<int, ShapeKind>(value => (ShapeKind)(value + 1));

			ITable<ShapeKindRow> rows;

			using (db.UseMappingSchema(schema))
			{
				rows = db.GetTable<ShapeKindRow>();
			}

			var kind = 1;

			rows
				.Where(r => (int)r.Kind == kind)
				.Select(r => r.Id)
				.ToList()
				.ShouldBe([2]);
		}

		public sealed class Token
		{
			public string Text { get; set; } = null!;
		}

		// A value with no column to take its conversion from is bound by the handle's schema. The base schema reads it
		// back on both arms; only the binding conversion differs between the base and the scope.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void UnboundParameterFollowsHandleSchema([DataSources] string context)
		{
			var baseSchema = new MappingSchema();
			baseSchema.SetConvertExpression<Token, DataParameter>(t => new DataParameter { Value = "A" + t.Text, DataType = DataType.NVarChar });
			baseSchema.SetConvertExpression<string, Token>(s => new Token { Text = s });

			var scopeSchema = new MappingSchema();
			scopeSchema.SetConvertExpression<Token, DataParameter>(t => new DataParameter { Value = "B" + t.Text, DataType = DataType.NVarChar });

			using var db = GetDataContext(context, o => o.UseMappingSchema(baseSchema));

			ITable<Model.Parent> parents;

			using (db.UseMappingSchema(scopeSchema))
			{
				parents = db.GetTable<Model.Parent>();
			}

			var token = new Token { Text = "x" };

			parents
				.Where(p => p.ParentID == 1)
				.Select(p => Sql.AsSql(token))
				.ToList()
				.Select(t => t.Text)
				.ShouldBe(["Bx"]);
		}

		// Composed before the scope and run inside it. FromSql text is provider SQL: the set is a sample of providers whose
		// unquoted identifiers resolve to the names CreateLocalTable created.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void FromSqlFollowsHandleSchema([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllSqlServer, ProviderName.DuckDB)] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(new[] { new SourceSchemaRow { Id = 1, Value = 5, Name = "a" } });

			var query = db.FromSql<SourceSchemaRow>("SELECT Id, Value, Name FROM SourceSchemaRow");

			using (db.UseMappingSchema(Scope(e => e
				.Property(p => p.Value)
				.HasColumnName("Value2"))))
			{
				query
					.Single()
					.Value
					.ShouldBe(5);
			}
		}

		// FromSql text is provider SQL (see above). Its arguments convert under the same schema as its columns.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void FromSqlArgumentFollowsHandleSchema([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllSqlServer, ProviderName.DuckDB)] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(new[] { new ShapeCodeRow { Id = 1, Kind = 101 }, new ShapeCodeRow { Id = 2, Kind = 102 } });

			var schema = new MappingSchema();
			schema.SetConvertExpression<ShapeKind, int>(kind => (int)kind + 101);

			var kind = ShapeKind.Circle;

			IQueryable<ShapeCodeRow> query;

			using (db.UseMappingSchema(schema))
			{
				query = db.FromSql<ShapeCodeRow>($"SELECT Id, Kind FROM SourceSchemaShape WHERE Kind = {kind}");
			}

			query
				.Select(r => r.Id)
				.ToList()
				.ShouldBe([1]);
		}

		// CreateTempTable with setTable swaps the data context's schema while the temp table lives, so a handle
		// created before it keeps its own key. Direct contexts only: the temp table is filled through a DataConnection's bulk copy.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void EntityUpdateFollowsHandleSchemaUnderTempTable([DataSources(false)] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(new[] { new SourceSchemaRow { Id = 1, Value = 5, Name = "a" } });

			using (db.CreateTempTable(
				Array.Empty<SourceSchemaRow>(),
				e => e
					.Property(p => p.Value)
					.IsPrimaryKey(),
				tableName: "SourceSchemaRowTemp",
				tableOptions: TableOptions.NotSet))
			{
				tmp.Update(new SourceSchemaRow { Id = 1, Value = 6, Name = "b" }, b => b);
			}

			tmp
				.Single()
				.Value
				.ShouldBe(6);
		}

		// A reference member projected through an as-cast tests the type through the discriminator conversion.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void TypeAsFollowsHandleSchema([DataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(ShapeRows);

			ITable<Shape> shapes;

			using (db.UseMappingSchema(ShapeCodes()))
			{
				shapes = db.GetTable<Shape>();
			}

			shapes
				.OrderBy(s => s.Id)
				.Select(s => s as ShapeCircle)
				.Select(c => (string?)c!.Kind)
				.ToList()
				.ShouldBe(["C1", null]);
		}

		[Table("Child")]
		sealed class ChildWithAssociationMethod
		{
			[Column] public int ParentID { get; set; }
			[Column] public int ChildID  { get; set; }

			public Model.Parent? GetParent() => throw new NotSupportedException();
		}

		// The method form of an association on the second handle, declared only in its schema.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void AssociationMethodOnSecondHandleFollowsItsSchema([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var parents = db.Parent;

			var builder = new FluentMappingBuilder(new());
			builder.HasAttribute(
				typeof(ChildWithAssociationMethod).GetMethod(nameof(ChildWithAssociationMethod.GetParent))!,
				new AssociationAttribute { ThisKey = nameof(ChildWithAssociationMethod.ParentID), OtherKey = nameof(Model.Parent.ParentID) });

			ITable<ChildWithAssociationMethod> children;

			using (db.UseMappingSchema(builder.Build().MappingSchema))
			{
				children = db.GetTable<ChildWithAssociationMethod>();
			}

			// Not AssertQuery: its in-memory side would call GetParent, which only the handle's schema maps.
			var expected =
				from p in Parent
				join c in Child on p.ParentID equals c.ParentID
				orderby c.ChildID
				select new { c.ChildID, p.Value1 };

			var query =
				from p in parents
				join c in children on p.ParentID equals c.ParentID
				orderby c.ChildID
				select new
				{
					c.ChildID,
					c.GetParent()!.Value1,
				};

			query
				.ToList()
				.ShouldBe(expected.ToList());
		}

		// A CTE over the handle keeps the handle's association.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void CteAssociationFollowsHandleSchema([CteContextSource] string context)
		{
			using var db = GetDataContext(context);

			ITable<ChildWithoutAssociation> children;

			using (db.UseMappingSchema(new FluentMappingBuilder(new())
				.Entity<ChildWithoutAssociation>()
					.Association(c => c.Parent, c => c.ParentID, p => p!.ParentID)
				.Build()
				.MappingSchema))
			{
				children = db.GetTable<ChildWithoutAssociation>();
			}

			// Not AssertQuery: its in-memory side would read c.Parent, which only the handle's schema maps.
			var expected = Child
				.Select(c => new { c.ChildID, Parent.Single(p => p.ParentID == c.ParentID).Value1 })
				.OrderBy(r => r.ChildID)
				.ToList();

			var actual = children
				.AsCte()
				.Select(c => new { c.ChildID, c.Parent!.Value1 })
				.OrderBy(r => r.ChildID)
				.ToList();

			actual.ShouldBe(expected);
		}

		// FromSql text is provider SQL: one column without FROM, so the set is a sample of providers that accept that and
		// SQL Server's column list on a scalar source fits it. Whether the element is scalar follows the handle's schema.
		// Direct contexts only: a remote context returns a custom scalar through its ToString() (#6153).
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void FromSqlScalarFollowsHandleSchema([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlServer, ProviderName.DuckDB)] string context)
		{
			var baseSchema = new MappingSchema();
			baseSchema.SetConvertExpression<string, Token>(s => new Token { Text = "R" + s });

			using var db = GetDataContext(context, o => o.UseMappingSchema(baseSchema));

			var scopeSchema = new MappingSchema();
			scopeSchema.AddScalarType(typeof(Token));

			IQueryable<Token> query;

			using (db.UseMappingSchema(scopeSchema))
			{
				query = db.FromSql<Token>("SELECT 'x' AS value");
			}

			query
				.ToList()
				.Select(t => t.Text)
				.ShouldBe(["Rx"]);
		}

		// FromSql text is provider SQL (see above). A FromSql handle used inside another query converts its arguments
		// under the handle's schema; today they convert in the outer query's context (#6154).
		[ActiveIssue(6154, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1]{1}but was")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void NestedFromSqlArgumentFollowsHandleSchema([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllSqlServer, ProviderName.DuckDB)] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(new[] { new ShapeCodeRow { Id = 1, Kind = 101 }, new ShapeCodeRow { Id = 2, Kind = 102 } });

			var parents = db.Parent;

			var schema = new MappingSchema();
			schema.SetConvertExpression<ShapeKind, int>(kind => (int)kind + 101);

			var kind = ShapeKind.Circle;

			IQueryable<ShapeCodeRow> rows;

			using (db.UseMappingSchema(schema))
			{
				rows = db.FromSql<ShapeCodeRow>($"SELECT Id, Kind FROM SourceSchemaShape WHERE Kind = {kind}");
			}

			parents
				.Where(p => p.ParentID == 1)
				.Select(p => rows.Count())
				.ToList()
				.ShouldBe([1]);
		}

		// A recursive CTE's self-reference keeps the handle's association while the CTE body is still being built.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void RecursiveCteAssociationFollowsHandleSchema([RecursiveCteContextSource] string context)
		{
			using var db = GetDataContext(context);

			ITable<ChildWithoutAssociation> children;

			using (db.UseMappingSchema(new FluentMappingBuilder(new())
				.Entity<ChildWithoutAssociation>()
					.Association(c => c.Parent, c => c.ParentID, p => p!.ParentID)
				.Build()
				.MappingSchema))
			{
				children = db.GetTable<ChildWithoutAssociation>();
			}

			var ids      = new HashSet<int>(Child.Select(c => c.ChildID));
			var expected = Enumerable
				.Range(1, 9)
				.Select(n => n * 10 + 1)
				.TakeWhile(ids.Contains)
				.ToList();

			var cte = db.GetCte<ChildWithoutAssociation>(prev =>
				children
					.Where(c => c.ChildID == 11)
					.Concat(
						from p in prev
						join c in children on p.ChildID + 10 equals c.ChildID
						where p.Parent!.ParentID > 0
						select c));

			cte
				.Select(c => c.ChildID)
				.OrderBy(id => id)
				.ToList()
				.ShouldBe(expected);
		}

		// A table from another data context keeps that context's association.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void SecondContextAssociationFollowsHandleSchema([DataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var db2 = GetDataContext(context, o => o.UseMappingSchema(new FluentMappingBuilder(new())
				.Entity<ChildWithoutAssociation>()
					.Association(c => c.Parent, c => c.ParentID, p => p!.ParentID)
				.Build()
				.MappingSchema));

			var children = db2.GetTable<ChildWithoutAssociation>();

			var expected = Child
				.Where(c => c.ParentID == 1)
				.Select(c => Parent.Single(p => p.ParentID == c.ParentID).Value1)
				.ToList();

			var actual =
				from p in db.Parent
				where p.ParentID == 1
				from c in children.Where(c => c.ParentID == p.ParentID)
				select c.Parent!.Value1;

			actual
				.ToList()
				.ShouldBe(expected);
		}

		// The operand of 'as' is the second handle's table: its discriminator codes come from that handle's schema.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void TypeAsOnSecondHandleFollowsItsSchema([DataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(ShapeRows);

			var parents = db.Parent;

			ITable<Shape> shapes;

			using (db.UseMappingSchema(ShapeCodes()))
			{
				shapes = db.GetTable<Shape>();
			}

			var query =
				from p in parents
				join s in shapes on p.ParentID equals s.Id
				select new { s.Id, Circle = s as ShapeCircle };

			query
				.Select(x => new { x.Id, Kind = (string?)x.Circle!.Kind })
				.ToList()
				.OrderBy(x => x.Id)
				.Select(x => x.Kind)
				.ToList()
				.ShouldBe(["C1", null]);
		}

		// The operand reached through a projected member still resolves to the second handle's table.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void TypeAsOnProjectedSecondHandleFollowsItsSchema([DataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(ShapeRows);

			var parents = db.Parent;

			ITable<Shape> shapes;

			using (db.UseMappingSchema(ShapeCodes()))
			{
				shapes = db.GetTable<Shape>();
			}

			var query =
				from p in parents
				join s in shapes on p.ParentID equals s.Id
				select new { p, s };

			query
				.Select(x => new { x.s.Id, Circle = x.s as ShapeCircle })
				.OrderBy(x => x.Id)
				.Select(x => (string?)x.Circle!.Kind)
				.ToList()
				.ShouldBe(["C1", null]);
		}

		// A clause between the join and the select makes the operand a member of the transparent identifier.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void TypeAsAfterWhereOnSecondHandleFollowsItsSchema([DataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(ShapeRows);

			var parents = db.Parent;

			ITable<Shape> shapes;

			using (db.UseMappingSchema(ShapeCodes()))
			{
				shapes = db.GetTable<Shape>();
			}

			var query =
				from p in parents
				join s in shapes on p.ParentID equals s.Id
				where s.Id > 0
				select new { s.Id, Circle = s as ShapeCircle };

			query
				.Select(x => new { x.Id, Kind = (string?)x.Circle!.Kind })
				.ToList()
				.OrderBy(x => x.Id)
				.Select(x => x.Kind)
				.ToList()
				.ShouldBe(["C1", null]);
		}

		// `as Derived` over a CTE built on the second handle takes the discriminator codes from that handle's schema.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void TypeAsOnCteSecondHandleFollowsItsSchema([CteContextSource] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(ShapeRows);

			ITable<Shape> shapes;

			using (db.UseMappingSchema(ShapeCodes()))
			{
				shapes = db.GetTable<Shape>();
			}

			var query =
				from p in db.Parent
				join s in shapes.AsCte() on p.ParentID equals s.Id
				select new { s.Id, Circle = s as ShapeCircle };

			query
				.OrderBy(x => x.Id)
				.Select(x => (string?)x.Circle!.Kind)
				.ToList()
				.ShouldBe(["C1", null]);
		}

		// A conversion added to the context after the handle was taken does not apply to the handle's columns.
		// Direct contexts only: AddMappingSchema is a DataConnection member.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void ReadConversionAddedAfterHandleDoesNotApply([DataSources(false)] string context)
		{
			using var db  = GetDataConnection(context);
			using var tmp = db.CreateLocalTable(new[] { new ShapeCodeRow { Id = 1, Kind = 101 }, new ShapeCodeRow { Id = 2, Kind = 102 } });

			var rows = db.GetTable<ShapeKindRow>();

			var schema = new MappingSchema();
			schema.SetConvertExpression<ShapeKind, int>(kind => (int)kind + 101);
			schema.SetConvertExpression<int, ShapeKind>(value => (ShapeKind)(value - 101));

			db.AddMappingSchema(schema);

			rows
				.OrderBy(r => r.Id)
				.ToList()
				.Select(r => r.Kind)
				.ShouldBe([(ShapeKind)101, (ShapeKind)102]);
		}

		// A column is read with the conversions of the handle's schema, not the executing context's.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void ReadConversionFollowsHandleSchema([DataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(new[] { new ShapeCodeRow { Id = 1, Kind = 101 }, new ShapeCodeRow { Id = 2, Kind = 102 } });

			var schema = new MappingSchema();
			schema.SetConvertExpression<ShapeKind, int>(kind => (int)kind + 101);
			schema.SetConvertExpression<int, ShapeKind>(value => (ShapeKind)(value - 101));

			ITable<ShapeKindRow> rows;

			using (db.UseMappingSchema(schema))
			{
				rows = db.GetTable<ShapeKindRow>();
			}

			rows
				.OrderBy(r => r.Id)
				.ToList()
				.Select(r => r.Kind)
				.ShouldBe([ShapeKind.Circle, ShapeKind.Square]);
		}

		// LoadWith through a projected second handle finds the association in that handle's schema.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void LoadWithOnSecondHandleFollowsItsSchema([DataSources] string context)
		{
			using var db = GetDataContext(context);

			ITable<ChildWithoutAssociation> children;

			using (db.UseMappingSchema(new FluentMappingBuilder(new())
				.Entity<ChildWithoutAssociation>()
					.Association(c => c.Parent, c => c.ParentID, p => p!.ParentID)
				.Build()
				.MappingSchema))
			{
				children = db.GetTable<ChildWithoutAssociation>();
			}

			var query =
				from p in db.Parent
				join c in children on p.ParentID equals c.ParentID
				select new { p, c };

			var rows = query
				.LoadWith(x => x.c.Parent)
				.ToList();

			rows.Count.ShouldBeGreaterThan(0);
			rows.ShouldAllBe(r => r.c.Parent != null);
		}

		// Past a collection hop the path still belongs to the handle it started from.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void LoadWithThroughIndexerFollowsHandleSchema([DataSources] string context)
		{
			using var db = GetDataContext(context);

			ITable<ChildHop> children;

			using (db.UseMappingSchema(HopAssociations()))
			{
				children = db.GetTable<ChildHop>();
			}

			var query =
				from p in db.Parent
				join c in children on p.ParentID equals c.ParentID
				select new { p, c };

			var rows = query
				.LoadWith(x => x.c.Parent!.Children![0].Parent)
				.ToList();

			rows.Count.ShouldBeGreaterThan(0);

			foreach (var row in rows)
				row.c.Parent!.Children!.ShouldAllBe(c => c.Parent != null);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void LoadWithThroughFirstFollowsHandleSchema([DataSources] string context)
		{
			using var db = GetDataContext(context);

			ITable<ChildHop> children;

			using (db.UseMappingSchema(HopAssociations()))
			{
				children = db.GetTable<ChildHop>();
			}

			var query =
				from p in db.Parent
				join c in children on p.ParentID equals c.ParentID
				select new { p, c };

			var rows = query
				.LoadWith(x => x.c.Parent!.Children!.First().Parent)
				.ToList();

			rows.Count.ShouldBeGreaterThan(0);

			foreach (var row in rows)
				row.c.Parent!.Children!.ShouldAllBe(c => c.Parent != null);
		}

		// ThenLoad's parameter belongs to no context: the handle LoadWith registered on decides.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void ThenLoadOnSecondHandleFollowsItsSchema([DataSources] string context)
		{
			using var db = GetDataContext(context);

			ITable<ChildHop> children;

			using (db.UseMappingSchema(HopAssociations()))
			{
				children = db.GetTable<ChildHop>();
			}

			var query =
				from p in db.Parent
				join c in children on p.ParentID equals c.ParentID
				select new { p, c };

			var rows = query
				.LoadWith(x => x.c.Parent)
				.ThenLoad(p => p!.Children)
				.ToList();

			rows.Count.ShouldBeGreaterThan(0);
			rows.ShouldAllBe(r => r.c.Parent!.Children!.Count > 0);
		}

		// A handle inside a nested projection is still that handle.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void LoadWithThroughNestedProjectionFollowsHandleSchema([DataSources] string context)
		{
			using var db = GetDataContext(context);

			ITable<ChildHop> children;

			using (db.UseMappingSchema(HopAssociations()))
			{
				children = db.GetTable<ChildHop>();
			}

			var query =
				from p in db.Parent
				join c in children on p.ParentID equals c.ParentID
				select new { p, c };

			var rows = query
				.Select(r => new { One = new { r.p, r.c } })
				.LoadWith(a => a.One.c.Parent)
				.ToList();

			rows.Count.ShouldBeGreaterThan(0);
			rows.ShouldAllBe(r => r.One.c.Parent != null);
		}

		// LoadWith finds an association declared only in the handle's schema.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void LoadWithFollowsHandleSchema([DataSources] string context)
		{
			using var db = GetDataContext(context);

			ITable<ChildWithoutAssociation> children;

			using (db.UseMappingSchema(new FluentMappingBuilder(new())
				.Entity<ChildWithoutAssociation>()
					.Association(c => c.Parent, c => c.ParentID, p => p!.ParentID)
				.Build()
				.MappingSchema))
			{
				children = db.GetTable<ChildWithoutAssociation>();
			}

			var expected = Child
				.OrderBy(c => c.ChildID)
				.Select(c => (int?)c.ParentID)
				.ToList();

			children
				.LoadWith(c => c.Parent)
				.OrderBy(c => c.ChildID)
				.ToList()
				.Select(c => c.Parent?.ParentID)
				.ShouldBe(expected);
		}

		static MappingSchema ShiftedShapeKinds()
		{
			var schema = new MappingSchema();
			schema.SetConvertExpression<ShapeKind, int>(kind => (int)kind + 101);
			schema.SetConvertExpression<int, ShapeKind>(value => (ShapeKind)(value - 101));
			return schema;
		}

		static ITable<T> GetShiftedTable<T>(IDataContext db)
			where T : class
		{
			using (db.UseMappingSchema(ShiftedShapeKinds()))
			{
				return db.GetTable<T>();
			}
		}

		static IQueryable<T> WithStrategy<T>(IQueryable<T> query, EagerLoadingStrategy strategy)
		{
			return strategy switch
			{
				EagerLoadingStrategy.CteUnion   => query.WithUnionLoadStrategy(),
				EagerLoadingStrategy.KeyedQuery => query.WithKeyedLoadStrategy(),
				_                               => query.WithSeparateLoadStrategy(),
			};
		}

		// Two handles of one table joined by its key stay two tables: each column is read with its own handle's conversions.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void SelfJoinOfTwoHandlesReadsEachWithItsSchema([DataSources] string context, [Values] bool shiftedFirst)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(new[] { new ShapeCodeRow { Id = 1, Kind = 101 }, new ShapeCodeRow { Id = 2, Kind = 102 } });

			var plain   = db.GetTable<ShapeKindRow>();
			var shifted = GetShiftedTable<ShapeKindRow>(db);

			var query =
				from l in shiftedFirst ? shifted : plain
				join r in shiftedFirst ? plain : shifted on l.Id equals r.Id
				select new { l.Id, Left = l.Kind, Right = r.Kind };

			string[] expected = shiftedFirst ? ["0:101", "1:102"] : ["101:0", "102:1"];

			query
				.ToArray()
				.OrderBy(r => r.Id)
				.Select(r => $"{(int)r.Left}:{(int)r.Right}")
				.ToArray()
				.ShouldBe(expected);
		}

		static MappingSchema UnrelatedMapping()
		{
			return new FluentMappingBuilder(new("Unrelated"))
				.Entity<TargetRow>()
					.Property(t => t.Value)
						.HasColumnName("Value")
				.Build()
				.MappingSchema;
		}

		// A mapping of another entity, which a temporary table with its own mapping adds too, changes nothing for the two
		// handles, so they are still one table.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void SelfJoinIsMergedAcrossUnrelatedMapping([DataSources(false)] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(new[] { new ShapeCodeRow { Id = 1, Kind = 0 }, new ShapeCodeRow { Id = 2, Kind = 1 } });

			var before = db.GetTable<ShapeKindRow>();

			using (db.UseMappingSchema(UnrelatedMapping()))
			{
				var query =
					from l in before
					join r in db.GetTable<ShapeKindRow>() on l.Id equals r.Id
					select new { l.Id, Left = l.Kind, Right = r.Kind };

				query
					.ToArray()
					.OrderBy(r => r.Id)
					.Select(r => $"{(int)r.Left}:{(int)r.Right}")
					.ToArray()
					.ShouldBe(["0:0", "1:1"]);

				var select = query.GetSelectQuery();

				select.From.Tables[0].Joins.ShouldBeEmpty();
			}
		}

		static ITable<T> GetShiftedByConverterTable<T>(IDataContext db)
			where T : class
		{
			var schema = new FluentMappingBuilder(new("ShiftedByConverter"))
				.Entity<ShapeKindRow>()
					.Property(r => r.Kind)
						.HasConversion(kind => (int)kind + 101, value => (ShapeKind)(value - 101))
				.Entity<KindChild>()
					.Property(c => c.Kind)
						.HasConversion(kind => (int)kind + 101, value => (ShapeKind)(value - 101))
				.Build()
				.MappingSchema;

			using (db.UseMappingSchema(schema))
				return db.GetTable<T>();
		}

		// Two schemas can read a column differently through the metadata alone.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void SelfJoinOfHandlesWithOtherConverterReadsEachWithItsSchema([DataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(new[] { new ShapeCodeRow { Id = 1, Kind = 101 }, new ShapeCodeRow { Id = 2, Kind = 102 } });

			var query =
				from l in db.GetTable<ShapeKindRow>()
				join r in GetShiftedByConverterTable<ShapeKindRow>(db) on l.Id equals r.Id
				select new { l.Id, Left = l.Kind, Right = r.Kind };

			query
				.ToArray()
				.OrderBy(r => r.Id)
				.Select(r => $"{(int)r.Left}:{(int)r.Right}")
				.ToArray()
				.ShouldBe(["101:0", "102:1"]);
		}

		[Table("SourceSchemaShape")]
		sealed class ShapeNullableCodeRow
		{
			[PrimaryKey] public int  Id   { get; set; }
			[Column]     public int? Kind { get; set; }
		}

		[Table("SourceSchemaShape")]
		sealed class ShapeDefaultCodeRow
		{
			[PrimaryKey]               public int Id   { get; set; }
			[Column(CanBeNull = true)] public int Kind { get; set; }
		}

		// A NULL is read as the default value each handle's schema has for the type.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void SelfJoinOfHandlesWithOtherDefaultValueReadsEachWithItsSchema([DataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(new[] { new ShapeNullableCodeRow { Id = 1 }, new ShapeNullableCodeRow { Id = 2, Kind = 102 } });

			var schema = new MappingSchema("OtherDefaultValue");

			schema.SetDefaultValue(typeof(int), -1);

			var left  = db.GetTable<ShapeDefaultCodeRow>();
			var right = GetTableWithSchema<ShapeDefaultCodeRow>(db, schema);

			var query =
				from l in left
				join r in right on l.Id equals r.Id
				select new { l.Id, Left = l.Kind, Right = r.Kind };

			query
				.ToArray()
				.OrderBy(r => r.Id)
				.Select(r => $"{r.Left}:{r.Right}")
				.ToArray()
				.ShouldBe(["0:-1", "102:102"]);
		}

		static ITable<T> GetTableWithSchema<T>(IDataContext db, MappingSchema schema)
			where T : class
		{
			using (db.UseMappingSchema(schema))
				return db.GetTable<T>();
		}

		public enum TypeSetting
		{
			DefaultValue,
			CanBeNull,
			ConvertExpression,
			ScalarType,
			DataType,
			DefaultFromEnumType,
			GenericConvertProvider,
		}

		sealed class NoConversions<T> : IGenericInfoProvider
		{
			public void SetInfo(MappingSchema mappingSchema)
			{
			}
		}

		static MappingSchema SchemaWithTypeSetting(TypeSetting setting)
		{
			var schema = new MappingSchema("OtherTypeSetting");

			switch (setting)
			{
				case TypeSetting.DefaultValue          : schema.SetDefaultValue(typeof(Guid), TestData.Guid1);              break;
				case TypeSetting.CanBeNull             : schema.SetCanBeNull(typeof(Guid), true);                           break;
				case TypeSetting.ConvertExpression     : schema.SetConvertExpression<string, Guid>(v => Guid.Parse(v));     break;
				case TypeSetting.ScalarType            : schema.SetScalarType(typeof(Guid), true);                          break;
				case TypeSetting.DataType              : schema.SetDataType(typeof(Guid), DataType.VarChar);                break;
				case TypeSetting.DefaultFromEnumType   : schema.SetDefaultFromEnumType(typeof(DayOfWeek), typeof(string));  break;
				case TypeSetting.GenericConvertProvider: schema.SetGenericConvertProvider(typeof(NoConversions<>));         break;
				default                                : throw new ArgumentOutOfRangeException(nameof(setting), setting, null);
			}

			return schema;
		}

		// Every kind of type setting keeps the two handles apart. The settings are of types the table does not use, so nothing
		// else about the columns differs. The schemas are compared before any SQL is written: SQLite runs it without a server.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void SelfJoinIsKeptAcrossTypeSetting([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] TypeSetting setting)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(new[] { new ShapeCodeRow { Id = 1, Kind = 101 } });

			var left  = db.GetTable<ShapeCodeRow>();
			var right = GetTableWithSchema<ShapeCodeRow>(db, SchemaWithTypeSetting(setting));

			var query =
				from l in left
				join r in right on l.Id equals r.Id
				select new { Left = l.Kind, Right = r.Kind };

			query
				.ToArray()
				.Select(r => $"{r.Left}:{r.Right}")
				.ToArray()
				.ShouldBe(["101:101"]);

			var select = query.GetSelectQuery();

			select.From.Tables[0].Joins.Count.ShouldBe(1);
		}

		const string SwappedLabels = nameof(SwappedLabels);

		public enum RowLabel
		{
			[MapValue("A"), MapValue(SwappedLabels, "B")] First,
			[MapValue("B"), MapValue(SwappedLabels, "A")] Second,
		}

		[Table("SourceSchemaLabel")]
		sealed class LabelCodeRow
		{
			[PrimaryKey]                             public int    Id    { get; set; }
			[Column(Length = 10, CanBeNull = false)] public string Label { get; set; } = null!;
		}

		[Table("SourceSchemaLabel")]
		sealed class LabelRow
		{
			[PrimaryKey] public int      Id    { get; set; }
			[Column]     public RowLabel Label { get; set; }
		}

		static LabelCodeRow[] LabelRows => [new() { Id = 1, Label = "A" }, new() { Id = 2, Label = "B" }];

		static ITable<LabelRow> GetSwappedLabelTable(IDataContext db)
		{
			using (db.UseMappingSchema(new MappingSchema(SwappedLabels)))
				return db.GetTable<LabelRow>();
		}

		// So can they through the values of an enum.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void SelfJoinOfHandlesWithOtherEnumValuesReadsEachWithItsSchema([DataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(LabelRows);

			var query =
				from l in db.GetTable<LabelRow>()
				join r in GetSwappedLabelTable(db) on l.Id equals r.Id
				select new { l.Id, Left = l.Label, Right = r.Label };

			query
				.ToArray()
				.OrderBy(r => r.Id)
				.Select(r => $"{r.Left}:{r.Right}")
				.ToArray()
				.ShouldBe(["First:Second", "Second:First"]);
		}

		public enum CodeLabel
		{
			[MapValue(0)] Zero,
			[MapValue(1)] One,
		}

		static ITable<ShapeCodeRow> GetSwappedCodeLabelTable(IDataContext db)
		{
			const string configuration = "SwappedCodeLabels";

			var schema = new FluentMappingBuilder(new(configuration))
				.HasAttribute(typeof(CodeLabel).GetField(nameof(CodeLabel.Zero))!, new MapValueAttribute(configuration, 1))
				.HasAttribute(typeof(CodeLabel).GetField(nameof(CodeLabel.One))!,  new MapValueAttribute(configuration, 0))
				.Build()
				.MappingSchema;

			using (db.UseMappingSchema(schema))
				return db.GetTable<ShapeCodeRow>();
		}

		// No column is an enum here, the values of one still decide how the cast reads them.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void SelfJoinOfHandlesWithOtherEnumValuesCastsEachWithItsSchema([DataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(new[] { new ShapeCodeRow { Id = 1, Kind = 0 }, new ShapeCodeRow { Id = 2, Kind = 1 } });

			var query =
				from l in db.GetTable<ShapeCodeRow>()
				join r in GetSwappedCodeLabelTable(db) on l.Id equals r.Id
				select new { l.Id, Left = (CodeLabel)l.Kind, Right = (CodeLabel)r.Kind };

			query
				.ToArray()
				.OrderBy(r => r.Id)
				.Select(r => $"{r.Left}:{r.Right}")
				.ToArray()
				.ShouldBe(["Zero:One", "One:Zero"]);
		}

		[Table("SourceSchemaKindChild")]
		sealed class ChildKindRow
		{
			[PrimaryKey] public int ChildId { get; set; }
			[Column]     public int Kind    { get; set; }
		}

		// One member, two columns of the table.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void SelfJoinOfHandlesWithOtherColumnNameReadsEachColumn([DataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(KindChildRows);

			var schema = new FluentMappingBuilder(new("OtherColumnName"))
				.Entity<ChildKindRow>()
					.Property(c => c.Kind)
						.HasColumnName(nameof(KindChildCode.ShapeId))
				.Build()
				.MappingSchema;

			ITable<ChildKindRow> renamed;

			using (db.UseMappingSchema(schema))
				renamed = db.GetTable<ChildKindRow>();

			var query =
				from l in db.GetTable<ChildKindRow>()
				join r in renamed on l.ChildId equals r.ChildId
				select new { l.ChildId, Left = l.Kind, Right = r.Kind };

			query
				.ToArray()
				.OrderBy(r => r.ChildId)
				.Select(r => $"{r.Left}:{r.Right}")
				.ToArray()
				.ShouldBe(["101:1", "102:2"]);
		}

		// The enum is read with the schema's values and only then cast, so two children share no column.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void EagerLoadCastsEnumOfEachHandleWithItsSchema([DataSources] string context, [Values] EagerLoadingStrategy strategy)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(LabelRows);

			var plain   = db.GetTable<LabelRow>();
			var swapped = GetSwappedLabelTable(db);

			var query = plain
				.Select(p => new
				{
					p.Id,
					Plain   = plain
						.Where(c => c.Id == p.Id)
						.Select(c => (int)c.Label)
						.ToList(),
					Swapped = swapped
						.Where(c => c.Id == p.Id)
						.Select(c => (int)c.Label)
						.ToList(),
				});

			WithStrategy(query, strategy)
				.ToArray()
				.OrderBy(r => r.Id)
				.Select(r => $"{string.Join(",", r.Plain)}:{string.Join(",", r.Swapped)}")
				.ToArray()
				.ShouldBe(["0:1", "1:0"]);
		}

		// Parent and child columns that differ only in their handles' conversions are read apart, whatever the strategy.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void EagerLoadReadsEachSideWithItsSchema([DataSources] string context, [Values] EagerLoadingStrategy strategy, [Values] bool shiftedParent)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(new[] { new ShapeCodeRow { Id = 1, Kind = 101 }, new ShapeCodeRow { Id = 2, Kind = 102 } });

			var plain    = db.GetTable<ShapeKindRow>();
			var shifted  = GetShiftedTable<ShapeKindRow>(db);
			var parents  = shiftedParent ? shifted : plain;
			var children = shiftedParent ? plain : shifted;

			var query = parents
				.Select(p => new
				{
					p.Id,
					p.Kind,
					Kinds = children
						.Where(c => c.Id == p.Id)
						.Select(c => c.Kind)
						.ToList(),
				});

			string[] expected = shiftedParent ? ["0:101", "1:102"] : ["101:0", "102:1"];

			WithStrategy(query, strategy)
				.ToArray()
				.OrderBy(r => r.Id)
				.Select(r => $"{(int)r.Kind}:{string.Join(",", r.Kinds.Select(k => (int)k))}")
				.ToArray()
				.ShouldBe(expected);
		}

		[Table("SourceSchemaKindChild")]
		sealed class KindChildCode
		{
			[PrimaryKey] public int ChildId { get; set; }
			[Column]     public int ShapeId { get; set; }
			[Column]     public int Kind    { get; set; }
		}

		[Table("SourceSchemaKindChild")]
		sealed class KindChild
		{
			[PrimaryKey] public int       ChildId { get; set; }
			[Column]     public int       ShapeId { get; set; }
			[Column]     public ShapeKind Kind    { get; set; }
		}

		[Table("SourceSchemaShape")]
		sealed class KindParent
		{
			[PrimaryKey] public int       Id   { get; set; }
			[Column]     public ShapeKind Kind { get; set; }

			[Association(ThisKey = nameof(Id) + "," + nameof(Kind), OtherKey = nameof(KindChild.ShapeId) + "," + nameof(KindChild.Kind))]
			public List<KindChild> Children { get; set; } = null!;
		}

		static ShapeCodeRow[]  KindParentRows => [new() { Id = 1, Kind = 101 }, new() { Id = 2, Kind = 102 }];
		static KindChildCode[] KindChildRows  => [new() { ChildId = 11, ShapeId = 1, Kind = 101 }, new() { ChildId = 12, ShapeId = 2, Kind = 102 }];

		// A composite key read with the handle's conversions finds its children inside a scope that converts it differently.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void EagerLoadKeyFollowsHandleSchema([DataSources] string context, [Values] EagerLoadingStrategy strategy)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(KindParentRows);
			using var children = db.CreateLocalTable(KindChildRows);

			var handle = db.GetTable<KindParent>();

			using (db.UseMappingSchema(ShiftedShapeKinds()))
			{
				string[] expected = ["1:11", "2:12"];

				WithStrategy(handle.LoadWith(p => p.Children), strategy)
					.ToArray()
					.OrderBy(p => p.Id)
					.Select(p => $"{p.Id}:{string.Join(",", p.Children.Select(c => c.ChildId))}")
					.ToArray()
					.ShouldBe(expected);
			}
		}

		// Grandchildren are looked up by their parent row's key, read as the children's handle reads it.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void EagerLoadNestedKeyFollowsItsSchema([DataSources] string context, [Values] EagerLoadingStrategy strategy, [Values] bool shiftedParent)
		{
			using var db     = GetDataContext(context);
			using var shapes = db.CreateLocalTable(KindParentRows);
			using var kinds  = db.CreateLocalTable(KindChildRows);

			var parents       = shiftedParent ? GetShiftedTable<ShapeKindRow>(db) : db.GetTable<ShapeKindRow>();
			var children      = shiftedParent ? db.GetTable<KindChild>()          : GetShiftedTable<KindChild>(db);
			var grandchildren = shiftedParent ? db.GetTable<ShapeKindRow>()       : GetShiftedTable<ShapeKindRow>(db);

			var query = parents
				.Select(p => new
				{
					p.Id,
					Children = children
						.Where(c => c.Kind == p.Kind)
						.Select(c => new
						{
							c.ChildId,
							Ids = grandchildren
								.Where(g => g.Kind == c.Kind)
								.Select(g => g.Id)
								.ToList(),
						})
						.ToList(),
				});

			string[] expected = ["1:11(1)", "2:12(2)"];

			WithStrategy(query, strategy)
				.ToArray()
				.OrderBy(r => r.Id)
				.Select(r => $"{r.Id}:{string.Join(";", r.Children.Select(c => $"{c.ChildId}({string.Join(",", c.Ids)})"))}")
				.ToArray()
				.ShouldBe(expected);
		}

		// Compares the enums themselves. C# writes the comparison over integers, which the keyed strategy does not take as a key.
		[ExpressionMethod(nameof(SameKindExpression))]
		static bool SameKind(ShapeKindRow shape, KindChild child) => shape.Kind == child.Kind;

		static Expression<Func<ShapeKindRow, KindChild, bool>> SameKindExpression()
		{
			var shape = Expression.Parameter(typeof(ShapeKindRow), "shape");
			var child = Expression.Parameter(typeof(KindChild), "child");

			return Expression.Lambda<Func<ShapeKindRow, KindChild, bool>>(
				Expression.Equal(
					Expression.Property(shape, nameof(ShapeKindRow.Kind)),
					Expression.Property(child, nameof(KindChild.Kind))),
				shape,
				child);
		}

		// The key columns are equal in the database, so they match whichever of the two handles converts them. The keyed
		// strategy can't send such a key and falls back to the Default one, for a projected child and for a whole one.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void EagerLoadKeyMatchesAcrossHandles([DataSources] string context, [Values] EagerLoadingStrategy strategy, [Values] bool shiftedParent, [Values] bool projected)
		{
			using var db     = GetDataContext(context);
			using var shapes = db.CreateLocalTable(KindParentRows);
			using var kinds  = db.CreateLocalTable(KindChildRows);

			var parents  = shiftedParent ? GetShiftedTable<ShapeKindRow>(db) : db.GetTable<ShapeKindRow>();
			var children = shiftedParent ? db.GetTable<KindChild>()          : GetShiftedTable<KindChild>(db);

			var ids = parents
				.Select(p => new
				{
					p.Id,
					Children = children
						.Where(c => SameKind(p, c))
						.Select(c => c.ChildId)
						.ToList(),
				});

			var rows = parents
				.Select(p => new
				{
					p.Id,
					Children = children
						.Where(c => SameKind(p, c))
						.ToList(),
				});

			var actual = projected
				? WithStrategy(ids, strategy)
					.ToArray()
					.Select(r => $"{r.Id}:{string.Join(",", r.Children)}")
				: WithStrategy(rows, strategy)
					.ToArray()
					.Select(r => $"{r.Id}:{string.Join(",", r.Children.Select(c => c.ChildId))}");

			string[] expected = ["1:11", "2:12"];

			actual
				.OrderBy(r => r, StringComparer.Ordinal)
				.ToArray()
				.ShouldBe(expected);
		}

		sealed class SqlCollector : CommandInterceptor
		{
			public List<string> Commands { get; } = new();

			public override DbCommand CommandInitialized(CommandEventData eventData, DbCommand command)
			{
				Commands.Add(command.CommandText);

				return command;
			}
		}

		// The key's converter is known to the handles only, not to the schema the query runs with. The keyed strategy can't
		// send such a key and falls back to the Default one, for a projected child and for a whole one.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void EagerLoadKeyFollowsHandleConverter([DataSources] string context, [Values] EagerLoadingStrategy strategy, [Values] bool projected)
		{
			using var db     = GetDataContext(context);
			using var shapes = db.CreateLocalTable(KindParentRows);
			using var kinds  = db.CreateLocalTable(KindChildRows);

			var parents  = GetShiftedByConverterTable<ShapeKindRow>(db);
			var children = GetShiftedByConverterTable<KindChild>(db);

			var ids = parents
				.Select(p => new
				{
					p.Id,
					Children = children
						.Where(c => SameKind(p, c))
						.Select(c => c.ChildId)
						.ToList(),
				});

			var rows = parents
				.Select(p => new
				{
					p.Id,
					Children = children
						.Where(c => SameKind(p, c))
						.ToList(),
				});

			var actual = projected
				? WithStrategy(ids, strategy)
					.ToArray()
					.Select(r => $"{r.Id}:{string.Join(",", r.Children)}")
				: WithStrategy(rows, strategy)
					.ToArray()
					.Select(r => $"{r.Id}:{string.Join(",", r.Children.Select(c => c.ChildId))}");

			string[] expected = ["1:11", "2:12"];

			actual
				.OrderBy(r => r, StringComparer.Ordinal)
				.ToArray()
				.ShouldBe(expected);
		}

		// The top-level key is read as is, the nested one of the same type through the converter of its handle.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void EagerLoadNestedKeyFollowsHandleConverter([DataSources] string context, [Values] EagerLoadingStrategy strategy)
		{
			using var db     = GetDataContext(context);
			using var shapes = db.CreateLocalTable(KindParentRows);
			using var kinds  = db.CreateLocalTable(KindChildRows);

			var schema = new FluentMappingBuilder(new("ShiftedChildId"))
				.Entity<KindChild>()
					.Property(c => c.ChildId)
						.HasConversion(id => id - 100, value => value + 100)
				.Entity<KindChildCode>()
					.Property(c => c.ChildId)
						.HasConversion(id => id - 100, value => value + 100)
				.Build()
				.MappingSchema;

			ITable<KindChild>     children;
			ITable<KindChildCode> grandchildren;

			using (db.UseMappingSchema(schema))
			{
				children      = db.GetTable<KindChild>();
				grandchildren = db.GetTable<KindChildCode>();
			}

			var query = db.GetTable<ShapeKindRow>()
				.Select(p => new
				{
					p.Id,
					Children = children
						.Where(c => c.ShapeId == p.Id)
						.Select(c => new
						{
							c.ChildId,
							ShapeIds = grandchildren
								.Where(g => g.ChildId == c.ChildId)
								.Select(g => g.ShapeId)
								.ToList(),
						})
						.ToList(),
				});

			WithStrategy(query, strategy)
				.ToArray()
				.OrderBy(r => r.Id)
				.Select(r => $"{r.Id}:{string.Join(";", r.Children.Select(c => $"{c.ChildId}({string.Join(",", c.ShapeIds)})"))}")
				.ToArray()
				.ShouldBe(["1:111(1)", "2:112(2)"]);
		}

		[ExpressionMethod(nameof(SameLabelExpression))]
		static bool SameLabel(LabelRow row1, LabelRow row2) => row1.Label == row2.Label;

		static Expression<Func<LabelRow, LabelRow, bool>> SameLabelExpression()
		{
			var row1 = Expression.Parameter(typeof(LabelRow), "row1");
			var row2 = Expression.Parameter(typeof(LabelRow), "row2");

			return Expression.Lambda<Func<LabelRow, LabelRow, bool>>(
				Expression.Equal(
					Expression.Property(row1, nameof(LabelRow.Label)),
					Expression.Property(row2, nameof(LabelRow.Label))),
				row1,
				row2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void EagerLoadKeyMatchesHandleWithOtherEnumValues([DataSources] string context, [Values] EagerLoadingStrategy strategy, [Values] bool swappedParent)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(LabelRows);

			var parents  = swappedParent ? GetSwappedLabelTable(db) : db.GetTable<LabelRow>();
			var children = swappedParent ? db.GetTable<LabelRow>()  : GetSwappedLabelTable(db);

			var query = parents
				.Select(p => new
				{
					p.Id,
					Children = children
						.Where(c => SameLabel(p, c))
						.Select(c => c.Id)
						.ToList(),
				});

			WithStrategy(query, strategy)
				.ToArray()
				.OrderBy(r => r.Id)
				.Select(r => $"{r.Id}:{string.Join(",", r.Children)}")
				.ToArray()
				.ShouldBe(["1:1", "2:2"]);
		}

		// The union strategy runs the same commands when a mapping of another entity was added between its two handles.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void UnionLoadIsTheSameAcrossUnrelatedMapping([DataSources(false)] string context)
		{
			using var db     = GetDataContext(context);
			using var shapes = db.CreateLocalTable(KindParentRows);
			using var kinds  = db.CreateLocalTable(KindChildRows);

			var collector = new SqlCollector();

			db.AddInterceptor(collector);

			var parents = db.GetTable<ShapeKindRow>();

			var expected = Load(db.GetTable<KindChild>());

			using (db.UseMappingSchema(UnrelatedMapping()))
			{
				var actual = Load(db.GetTable<KindChild>());

				actual.ShouldBe(expected);
			}

			string[] Load(IQueryable<KindChild> children)
			{
				collector.Commands.Clear();

				parents
					.Select(p => new
					{
						p.Id,
						p.Kind,
						Children = children
							.Where(c => c.Kind == p.Kind)
							.Select(c => new
							{
								c.ChildId,
								c.Kind,
								Ids = parents
									.Where(g => g.Kind == c.Kind)
									.Select(g => g.Id)
									.ToList(),
							})
							.ToList(),
					})
					.WithUnionLoadStrategy()
					.ToArray()
					.OrderBy(r => r.Id)
					.Select(r => $"{r.Id}:{string.Join(";", r.Children.Select(c => $"{c.ChildId}({string.Join(",", c.Ids)})"))}")
					.ToArray()
					.ShouldBe(["1:11(1)", "2:12(2)"]);

				return collector.Commands.ToArray();
			}
		}

		// With one schema throughout, the keyed strategy stays keyed: its child query does not read the parent table again.
		// So it does when a mapping of another entity was added after the parent's handle was created.
		// Native Access and Sybase have no VALUES source to join the keys with; a remote context runs its commands elsewhere.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void KeyedLoadStaysKeyedUnderOneSchema([DataSources(false, TestProvName.AllNativeAccess, TestProvName.AllSybase)] string context, [Values] bool unrelatedMapping)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(KindParentRows);
			using var children = db.CreateLocalTable(KindChildRows);

			var collector = new SqlCollector();

			db.AddInterceptor(collector);

			string[] expected = ["1:11", "2:12"];

			var handle = db.GetTable<KindParent>();

			using var scope = unrelatedMapping ? db.UseMappingSchema(UnrelatedMapping()) : null;

			handle
				.LoadWith(p => p.Children)
				.WithKeyedLoadStrategy()
				.ToArray()
				.OrderBy(p => p.Id)
				.Select(p => $"{p.Id}:{string.Join(",", p.Children.Select(c => c.ChildId))}")
				.ToArray()
				.ShouldBe(expected);

			var childQueries = collector.Commands
				.Where(sql => sql.Contains("SourceSchemaKindChild", StringComparison.Ordinal))
				.ToArray();

			childQueries.Length.ShouldBe(1);
			childQueries[0].ShouldNotContain("SourceSchemaShape");
		}

		// Kind is no column of either type, so a query reads it with Sql.Property.
		[Table("SourceSchemaShape", IsColumnAttributeRequired = true)]
		sealed class KindlessParent
		{
			[PrimaryKey] public int Id { get; set; }
		}

		[Table("SourceSchemaKindChild", IsColumnAttributeRequired = true)]
		sealed class KindlessChild
		{
			[PrimaryKey] public int ChildId { get; set; }
		}

		// A key column that no mapping declares is read the same way whatever else is mapped, so the load stays keyed.
		// Native Access and Sybase have no VALUES source to join the keys with; a remote context runs its commands elsewhere.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void KeyedLoadStaysKeyedOnUndeclaredColumn([DataSources(false, TestProvName.AllNativeAccess, TestProvName.AllSybase)] string context, [Values] bool unrelatedMapping)
		{
			using var db     = GetDataContext(context);
			using var shapes = db.CreateLocalTable(KindParentRows);
			using var kinds  = db.CreateLocalTable(KindChildRows);

			var collector = new SqlCollector();

			db.AddInterceptor(collector);

			var parents  = db.GetTable<KindlessParent>();
			var children = db.GetTable<KindChildCode>();

			using var scope = unrelatedMapping ? db.UseMappingSchema(UnrelatedMapping()) : null;

			var query = parents
				.Select(p => new
				{
					p.Id,
					Children = children
						.Where(c => c.Kind == Sql.Property<int>(p, "Kind"))
						.ToList(),
				});

			query
				.WithKeyedLoadStrategy()
				.ToArray()
				.OrderBy(r => r.Id)
				.Select(r => $"{r.Id}:{string.Join(",", r.Children.Select(c => c.ChildId))}")
				.ToArray()
				.ShouldBe(["1:11", "2:12"]);

			collector.Commands
				.Count(sql => sql.Contains("SourceSchemaShape", StringComparison.Ordinal))
				.ShouldBe(1);
		}

		// An undeclared column can still have a converter, and here only the handles know it.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void EagerLoadUndeclaredKeyFollowsHandleConverter([DataSources] string context, [Values] EagerLoadingStrategy strategy, [Values] bool projected)
		{
			using var db     = GetDataContext(context);
			using var shapes = db.CreateLocalTable(KindParentRows);
			using var kinds  = db.CreateLocalTable(KindChildRows);

			var converter = new ValueConverterAttribute { ValueConverter = new ValueConverter<int, int>(kind => kind + 101, value => value - 101, false) };

			var schema = new FluentMappingBuilder(new("UndeclaredConverter"))
				.Entity<KindlessParent>()
					.HasAttribute(p => Sql.Property<int>(p, "Kind"), converter)
				.Entity<KindlessChild>()
					.HasAttribute(c => Sql.Property<int>(c, "Kind"), converter)
				.Build()
				.MappingSchema;

			var parents  = GetTableWithSchema<KindlessParent>(db, schema);
			var children = GetTableWithSchema<KindlessChild>(db, schema);

			var ids = parents
				.Select(p => new
				{
					p.Id,
					Children = children
						.Where(c => Sql.Property<int>(c, "Kind") == Sql.Property<int>(p, "Kind"))
						.Select(c => c.ChildId)
						.ToList(),
				});

			var rows = parents
				.Select(p => new
				{
					p.Id,
					Children = children
						.Where(c => Sql.Property<int>(c, "Kind") == Sql.Property<int>(p, "Kind"))
						.ToList(),
				});

			var actual = projected
				? WithStrategy(ids, strategy)
					.ToArray()
					.Select(r => $"{r.Id}:{string.Join(",", r.Children)}")
				: WithStrategy(rows, strategy)
					.ToArray()
					.Select(r => $"{r.Id}:{string.Join(",", r.Children.Select(c => c.ChildId))}");

			actual
				.OrderBy(r => r, StringComparer.Ordinal)
				.ToArray()
				.ShouldBe(["1:11", "2:12"]);
		}

		[Table("SourceSchemaTarget")]
		sealed class TargetCode
		{
			[PrimaryKey] public int Id    { get; set; }
			[Column]     public int Value { get; set; }
		}

		// Value is a column only for a schema that maps it.
		[Table("SourceSchemaTarget", IsColumnAttributeRequired = true)]
		sealed class TargetRow
		{
			[PrimaryKey] public int Id    { get; set; }
			             public int Value { get; set; }
		}

		static ITable<TargetRow> GetMappedTarget(IDataContext db)
		{
			using (db.UseMappingSchema(new FluentMappingBuilder(new())
				.Entity<TargetRow>()
					.Property(t => t.Value)
						.HasColumnName("Value")
				.Build()
				.MappingSchema))
			{
				return db.GetTable<TargetRow>();
			}
		}

		// The output row of an insert is the target's, so it has the columns of the target's schema, not of the source's.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void InsertOutputFollowsTargetSchema([IncludeDataSources(true, InsertWithOutputTests.FeatureInsertOutputMultiple)] string context, [Values] bool joinSource)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<TargetCode>();

			var target = GetMappedTarget(db);
			var source = db.Parent.Where(p => p.ParentID == 1);

			if (joinSource)
			{
				source =
					from p in source
					join c in db.Child on p.ParentID equals c.ParentID
					select p;
			}

			source
				.InsertWithOutput(target, p => new TargetRow { Id = p.ParentID, Value = p.ParentID + 100 })
				.Select(t => t.Value)
				.ToArray()
				.ShouldBe(new[] { 101 });
		}

		// The output row of a delete over a join is the deleted table's, so it has the columns of that table's schema.
		// SQL Server only: the other providers rewrite such a delete and do not support its output.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void DeleteOutputFollowsTargetSchema([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new TargetCode { Id = 1, Value = 101 } });

			var target = GetMappedTarget(db);

			var query =
				from p in db.Parent
				join t in target on p.ParentID equals t.Id
				select t;

			query
				.DeleteWithOutput()
				.Select(t => t.Value)
				.ToArray()
				.ShouldBe(new[] { 101 });
		}

		// The same row read through a composable output query, which only PostgreSQL supports.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void InsertOutputQueryFollowsTargetSchema([IncludeDataSources(true, TestProvName.AllPostgreSQL)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<TargetCode>();

			db.Parent
				.Where(p => p.ParentID == 1)
				.InsertWithOutputQuery(GetMappedTarget(db), p => new TargetRow { Id = p.ParentID, Value = p.ParentID + 100 })
				.ToArray()
				.Select(t => t.Value)
				.ToArray()
				.ShouldBe(new[] { 101 });
		}

		// The name column of an unpivot after a join comes from the table the rows are read from.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5951")]
		public void UnpivotOnSecondHandleFollowsItsSchema([DataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var tmp = db.CreateLocalTable(new[] { new SourceSchemaRow { Id = 1, Value = 10 } });

			ITable<RenamedRow> renamed;

			using (db.UseMappingSchema(new FluentMappingBuilder(new())
				.Entity<RenamedRow>()
					.Property(r => r.Amount)
						.HasColumnName("Value")
				.Build()
				.MappingSchema))
			{
				renamed = db.GetTable<RenamedRow>();
			}

			var query =
				from p in db.Parent
				join r in renamed on p.ParentID equals r.Id
				select r;

			string[] expected = ["Value:10"];

			query
				.Unpivot((row, name, value) => new { Name = name, Value = value }, r => r.Amount)
				.ToArray()
				.Select(r => $"{r.Name}:{r.Value}")
				.ToArray()
				.ShouldBe(expected);
		}

		[Table("SourceSchemaRow")]
		sealed class RenamedRow
		{
			[PrimaryKey] public int Id     { get; set; }
			[Column]     public int Amount { get; set; }
		}

		// the direct contexts of the matrix are the control: they restore the very same schema and id
		[ActiveIssue(6270, SkipForNonLinqService = true, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be same as{0}LinqToDB.Mapping.MappingSchema{1}but was", Details = "A remote context does not restore its MappingSchema after a UseMappingSchema scope; measured on SQLite.Classic and SQLite.MS remote")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6270")]
		public void UseMappingSchemaScopeRestoresSchemaAndConfigurationId([IncludeDataSources(true, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);

			var schemaBefore = db.MappingSchema;
			var idBefore     = ((IConfigurationID)db).ConfigurationID;

			using (db.UseMappingSchema(new MappingSchema()))
			{
			}

			db
				.MappingSchema
				.ShouldBeSameAs(schemaBefore);

			((IConfigurationID)db)
				.ConfigurationID
				.ShouldBe(idBefore);
		}
	}
}
