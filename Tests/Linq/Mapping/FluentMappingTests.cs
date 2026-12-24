using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Mapping;
using LinqToDB.Tools;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Mapping
{
	[TestFixture]
	public class FluentMappingTests : TestBase
	{
		[Table]
		sealed class MyClass
		{
			public int ID;
			public int ID1 { get; set; }

			[NotColumn]
			public MyClass? Parent;
		}

		[Table(IsColumnAttributeRequired = true)]
		sealed class MyClass2
		{
			public int ID { get; set; }

			public MyClass3? Class3 { get; set; }
		}

		[Table]
		sealed class MyClass3
		{
			public int ID { get; set; }
		}

		class MyBaseClass
		{
			public int           Id;
			public MyClass?      Assosiation;
			public List<MyClass> Assosiations = null!;
		}

		/// <summary>
		/// [Table(Name = nameof(IInterfaceBase))]
		/// </summary>
		interface IInterfaceBase
		{
			/// <summary>
			/// [Column(SkipOnUpdate = true)]
			/// </summary>
			int IntValue { get; set; }
		}

		interface IInheritedInterface : IInterfaceBase
		{
			/// <summary>
			/// [Column(SkipOnUpdate = true, SkipOnInsert = true)]
			/// </summary>
			string? StringValue { get; set; }
		}

		interface IInterface2
		{
			/// <summary>
			/// [Column(SkipOnInsert = true]
			/// </summary>
			int MarkedOnType { get; set; }
		}

		class MyInheritedClass : MyBaseClass;

		sealed class MyInheritedClass2 : MyInheritedClass;

		class MyInheritedClass3 : IInheritedInterface
		{
			public string? StringValue { get; set; }
			public int     IntValue    { get; set; }
		}

		sealed class MyInheritedClass4 : MyInheritedClass3, IInterface2
		{
			public int MarkedOnType { get; set; }
		}

		[Test]
		public void LowerCaseMappingTest()
		{
			var ms = new MappingSchema();
			var mb = new FluentMappingBuilder(ms);

			mb.Entity<MyClass>().HasTableName("NewName").Property(x => x.ID1).IsColumn().Build();

			// per-call callback rather than the process-wide MappingSchema.EntityDescriptorCreatedCallback:
			// the global one lowercases every descriptor built while it is set, this schema's or not
			var ed = ms.GetEntityDescriptor(typeof(MyClass), (mappingSchema, entityDescriptor) =>
			{
				entityDescriptor.TableName = entityDescriptor.TableName.ToLowerInvariant();
				foreach (var entityDescriptorColumn in entityDescriptor.Columns)
				{
					entityDescriptorColumn.ColumnName = entityDescriptorColumn.ColumnName.ToLowerInvariant();
				}
			});

			using (Assert.EnterMultipleScope())
			{
				Assert.That(ed.TableName, Is.EqualTo("newname"));
				Assert.That(ed.Columns[0].ColumnName, Is.EqualTo("id1"));
			}
		}

		[Test]
		public void AddAttributeTest1()
		{
			var ms = new MappingSchema();
			var mb = new FluentMappingBuilder(ms);

			mb.HasAttribute<MyClass>(new TableAttribute("NewName"))
				.Build();

			var ed = ms.GetEntityDescriptor(typeof(MyClass));

			Assert.That(ed.TableName, Is.EqualTo("NewName"));

			var ms2 = new MappingSchema();
			var ed2 = ms2.GetEntityDescriptor(typeof(MyClass));

			Assert.That(ed2.TableName, Is.EqualTo("MyClass"));
		}

		[Test]
		public void AddAttributeTest2()
		{
			var ms = new MappingSchema();
			var mb = new FluentMappingBuilder(ms);

			mb.HasAttribute<MyClass>(new TableAttribute("NewName") { Configuration = "Test"}).Build();

			var ed = ms.GetEntityDescriptor(typeof(MyClass));

			Assert.That(ed.TableName, Is.EqualTo("MyClass"));
		}

		[Test]
		public void HasPrimaryKey1()
		{
			var ms = new MappingSchema();
			var mb = new FluentMappingBuilder(ms);

			mb.Entity<MyClass>().HasPrimaryKey(e => e.ID).Build();

			var ed = ms.GetEntityDescriptor(typeof(MyClass));

			Assert.That(ed["ID"]!.IsPrimaryKey);
		}

		[Test]
		public void HasPrimaryKey2()
		{
			var ms = new MappingSchema();
			var mb = new FluentMappingBuilder(ms);

			mb.Entity<MyClass>().HasPrimaryKey(e => e.ID1, 3).Build();

			var ed = ms.GetEntityDescriptor(typeof(MyClass));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(ed["ID1"]!.IsPrimaryKey);
				Assert.That(ed["ID1"]!.PrimaryKeyOrder, Is.EqualTo(3));
			}
		}

		[Test]
		public void HasPrimaryKey3()
		{
			var ms = new MappingSchema();
			var mb = new FluentMappingBuilder(ms);

			mb.Entity<MyClass>().HasPrimaryKey(e => new { e.ID, e.ID1 }, 3).Build();

			var ed = ms.GetEntityDescriptor(typeof(MyClass));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(ed["ID"]!.IsPrimaryKey);
				Assert.That(ed["ID"]!.PrimaryKeyOrder, Is.EqualTo(3));
				Assert.That(ed["ID1"]!.IsPrimaryKey);
				Assert.That(ed["ID1"]!.PrimaryKeyOrder, Is.EqualTo(4));
			}
		}

		[Test]
		public void HasPrimaryKey4()
		{
			var ms = new MappingSchema();
			var mb = new FluentMappingBuilder(ms);

			mb.Entity<MyClass>().Property(e => e.ID).IsPrimaryKey().Build();

			var ed = ms.GetEntityDescriptor(typeof(MyClass));

			Assert.That(ed["ID"]!.IsPrimaryKey);
		}

		[Test]
		public void IsPrimaryKeyIsIdentity()
		{
			var ms = new MappingSchema();
			var mb = new FluentMappingBuilder(ms);

			mb.Entity<MyClass>()
				.Property(e => e.ID)
					.IsPrimaryKey()
					.IsIdentity()
				.Build();

			var ed = ms.GetEntityDescriptor(typeof(MyClass));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(ed["ID"]!.IsPrimaryKey);
				Assert.That(ed["ID"]!.IsIdentity);
			}
		}

		[Test]
		public void TableNameAndSchema()
		{
			var ms = new MappingSchema();
			var mb = new FluentMappingBuilder(ms);

			mb.Entity<MyClass>()
				.HasTableName ("Table")
				.HasSchemaName("Schema")
				.Build();

			var ed = ms.GetEntityDescriptor(typeof(MyClass));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(ed.TableName,  Is.EqualTo("Table"));
				Assert.That(ed.SchemaName, Is.EqualTo("Schema"));
			}
		}

		[Test]
		public void Association()
		{
			var ms = new MappingSchema();
			var mb = new FluentMappingBuilder(ms);

			mb.Entity<MyClass>()
				.Property(e => e.Parent)
					.HasAttribute(new AssociationAttribute { ThisKey = "ID", OtherKey = "ID1" })
				.Build();

			var ed = ms.GetEntityDescriptor(typeof(MyClass));

			Assert.That(ed.Associations, Is.Not.Empty);
		}

		[Test]
		public void PropertyIncluded()
		{
			var ms = new MappingSchema();

			var mb = new FluentMappingBuilder(ms);

			mb.Entity<MyClass2>()
				.Property(e => e.ID).IsPrimaryKey()
				.Property(e => e.Class3)
				.Build();

			var ed = ms.GetEntityDescriptor(typeof(MyClass2));

			Assert.That(ed["Class3"], Is.Not.Null);
		}

		[Test]
		public void FluentAssociation1()
		{
			var ms = new MappingSchema();
			var mb = new FluentMappingBuilder(ms);

			mb.Entity<MyClass>()
				.Association( e => e.Parent, e => e.ID, o => o!.ID1 )
				.Build();

			var ed = ms.GetEntityDescriptor(typeof(MyClass));

			Assert.That(ed.Associations, Is.Not.Empty);
		}

		[Test]
		public void FluentAssociation2()
		{
			var ms = new MappingSchema();
			var mb = new FluentMappingBuilder(ms);

			mb.Entity<MyClass>()
				.Association( e => e.Parent, (e, o) => e.ID == o!.ID1 )
				.Build();

			var ed = ms.GetEntityDescriptor(typeof(MyClass));

			Assert.That(ed.Associations, Is.Not.Empty);
		}

		[Test]
		public void FluentAssociation3()
		{
			var ms = new MappingSchema();
			var mb = new FluentMappingBuilder(ms);

			mb.Entity<MyInheritedClass>()
				.Association( e => e.Assosiations, (e, o) => e.Id == o.ID1 )
				.Build();

			var ed = ms.GetEntityDescriptor(typeof(MyInheritedClass));

			Assert.That(ed.Associations, Is.Not.Empty);
		}

		[Table("Person", IsColumnAttributeRequired = false)]
		public class TestInheritancePerson
		{
			public int    PersonID { get; set; }
			public Gender Gender   { get; set; }
		}

		public class TestInheritanceMale : TestInheritancePerson
		{
			public string FirstName { get; set; } = null!;
		}

		public class TestInheritanceFemale : TestInheritancePerson
		{
			public string FirstName { get; set; } = null!;
			public string LastName  { get; set; } = null!;
		}

		[Test]
		public void FluentInheritance([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var ms = new MappingSchema();
			var mb = new FluentMappingBuilder(ms);

			mb.Entity<TestInheritancePerson>()
				.Inheritance(e => e.Gender, Gender.Male,   typeof(TestInheritanceMale))
				.Inheritance(e => e.Gender, Gender.Female, typeof(TestInheritanceFemale))
				.Build();

			var ed = ms.GetEntityDescriptor(typeof(TestInheritancePerson));

			Assert.That(ed.InheritanceMapping, Is.Not.Empty);

			using var db = GetDataContext(context, ms);
			var john = db.GetTable<TestInheritancePerson>().Where(_ => _.PersonID == 1).First();
			Assert.That(john, Is.TypeOf<TestInheritanceMale>());

			var jane = db.GetTable<TestInheritancePerson>().Where(_ => _.PersonID == 3).First();
			Assert.That(jane, Is.TypeOf<TestInheritanceFemale>());
		}

		[Test]
		public void FluentInheritance2([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var ms = new MappingSchema();
			var mb = new FluentMappingBuilder(ms);

			mb.Entity<TestInheritancePerson>()
				.Inheritance(e => e.Gender, Gender.Male,   typeof(TestInheritanceMale))
				.Inheritance(e => e.Gender, Gender.Female, typeof(TestInheritanceFemale))
				.Build();

			var ed = ms.GetEntityDescriptor(typeof(TestInheritancePerson));

			Assert.That(ed.InheritanceMapping, Is.Not.Empty);

			using var db = GetDataContext(context, ms);
			var john = db.GetTable<TestInheritanceMale>().Where(_ => _.PersonID == 1).FirstOrDefault();
			Assert.That(john, Is.Not.Null);

			var jane = db.GetTable<TestInheritanceFemale>().Where(_ => _.PersonID == 3).FirstOrDefault();
			Assert.That(jane, Is.Not.Null);
		}

		class BaseEntity
		{
			public int Id { get; set; }

			[NotColumn]
			public int Value { get; set; }

			public int ValueMethod()
			{
				throw new NotImplementedException();
			}
		}

		sealed class DescendantEntity : BaseEntity;

		[Test]
		public void FluentInheritanceExpression([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var ms = new MappingSchema();
			var mb = new FluentMappingBuilder(ms);

			mb.Entity<DescendantEntity>()
				.Property(e => e.Value).IsExpression(e => e.Id + 100)
				.Member(e => e.ValueMethod()).IsExpression(e => e.Id + 1000)
				.Build();

			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(
				new[] { new DescendantEntity { Id = 1, Value = 0 }, new DescendantEntity { Id = 2, Value = 0 } });
			var items1 = table.Where(e => e.Value == 101).ToArray();
			var items2 = table.Where(e => e.ValueMethod() == 1001).ToArray();

			Assert.That(items1, Has.Length.EqualTo(1));

			AreEqualWithComparer(items1, items2);
		}

		[Test]
		public void DoubleNameChangeTest()
		{
			var ms = new MappingSchema();
			var b  = new FluentMappingBuilder(ms);

			b.Entity<MyClass>().HasTableName("Name1").Build();

			var od1 = ms.GetEntityDescriptor(typeof(MyClass));

			Assert.That(od1.TableName, Is.EqualTo("Name1"));

			b.Entity<MyClass>().HasTableName("Name2").Build();

			var od2 = ms.GetEntityDescriptor(typeof(MyClass));

			Assert.That(od2.TableName, Is.EqualTo("Name2"));
		}

		[Test]
		public void AssociationInheritance()
		{
			var ms = new MappingSchema();
			var b  = new FluentMappingBuilder(ms);

			b.Entity<MyInheritedClass>()
				.Property(_ => _.Id)          .IsPrimaryKey()
				.Property(_ => _.Assosiation) .HasAttribute(new AssociationAttribute() {ThisKey = "Assosiation.ID", OtherKey = "ID"})
				.Property(_ => _.Assosiations).HasAttribute(new AssociationAttribute() {ThisKey = "Id",             OtherKey = "ID1"})
				.Build();

			var ed = ms.GetEntityDescriptor(typeof(MyInheritedClass));
			Assert.That(ed.Associations, Has.Count.EqualTo(2));
		}

		[Test]
		public void AttributeInheritance()
		{
			var ms = new MappingSchema();
			var b  = new FluentMappingBuilder(ms);

			b.Entity<MyBaseClass>()
				.Property(_ => _.Id)          .IsPrimaryKey()
				.Property(_ => _.Assosiation) .HasAttribute(new AssociationAttribute() {ThisKey = "Assosiation.ID", OtherKey = "ID"})
				.Property(_ => _.Assosiations).HasAttribute(new AssociationAttribute() {ThisKey = "Id",             OtherKey = "ID1"})
				.Build();

			var ed = ms.GetEntityDescriptor(typeof(MyInheritedClass));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(ed.Associations, Has.Count.EqualTo(2));
				Assert.That(ed.Columns.Count(_ => _.IsPrimaryKey), Is.EqualTo(1));
			}

		}

		[Test]
		public void AttributeInheritance2()
		{
			var ms = new MappingSchema();
			var b  = new FluentMappingBuilder(ms);

			b.Entity<MyInheritedClass>()
				.Property(_ => _.Id)          .IsPrimaryKey()
				.Property(_ => _.Assosiation) .HasAttribute(new AssociationAttribute() {ThisKey = "Assosiation.ID", OtherKey = "ID"})
				.Property(_ => _.Assosiations).HasAttribute(new AssociationAttribute() {ThisKey = "Id",             OtherKey = "ID1"})
				.Build();

			var ed = ms.GetEntityDescriptor(typeof(MyInheritedClass2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(ed.Associations, Has.Count.EqualTo(2));
				Assert.That(ed.Columns.Count(_ => _.IsPrimaryKey), Is.EqualTo(1));
			}

			var ed1 = ms.GetEntityDescriptor(typeof(MyBaseClass));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(ed1.Associations, Is.Empty);
				Assert.That(ed1.Columns.Count(_ => _.IsPrimaryKey), Is.Zero);
			}

		}

		[Test]
		public void InterfaceInheritance()
		{
			var ms = new MappingSchema();
			var b  = new FluentMappingBuilder(ms);

			b.Entity<IInterfaceBase>()
				.HasTableName(nameof(IInterfaceBase))
				.Property(x => x.IntValue).HasSkipOnUpdate();

			b.Entity<IInheritedInterface>()
				.Property(x => x.StringValue).HasSkipOnUpdate().HasSkipOnInsert();

			b.Entity<IInterface2>()
				.Property(x => x.MarkedOnType).HasSkipOnInsert();

			b.Build();

			var ed = ms.GetEntityDescriptor(typeof(MyInheritedClass4));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(ed.TableName, Is.EqualTo(nameof(IInterfaceBase)));

				Assert.That(ed[nameof(MyInheritedClass4.IntValue)]!.SkipOnUpdate, Is.True);
				Assert.That(ed[nameof(MyInheritedClass4.StringValue)]!.SkipOnInsert, Is.True);
				Assert.That(ed[nameof(MyInheritedClass4.MarkedOnType)]!.SkipOnInsert, Is.True);
			}
		}

		/// issue 291 Tests
		public enum GenericItemType
		{
			DerivedClass = 0,
			DerivedClass1 = 1,
		}

		public class BaseClass
		{
			public string? MyCol1;
			public string? NotACol;
		}

		public class DerivedClass : BaseClass
		{
			[Column(IsDiscriminator = true)]
			public GenericItemType itemType = GenericItemType.DerivedClass;
			public string? SomeOtherField;

		}

		public class DerivedClass1 : BaseClass
		{
			[Column(IsDiscriminator = true)]
			public GenericItemType itemType = GenericItemType.DerivedClass1;
			public string? SomeOtherField;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/291")]
		public void NotColumnInheritedWithTwoInheritanceMappings([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			new FluentMappingBuilder(db.MappingSchema)

			   .Entity<BaseClass>().HasTableName("my_table")
			   .HasAttribute(new LinqToDB.Mapping.InheritanceMappingAttribute()
			   {
				   IsDefault = true,
				   Type = typeof(DerivedClass),
				   Code = GenericItemType.DerivedClass
			   })
			   .HasAttribute(new LinqToDB.Mapping.InheritanceMappingAttribute()
			   {
				   Type = typeof(DerivedClass1),
				   Code = GenericItemType.DerivedClass1
			   })
			  .Property(t => t.MyCol1).HasColumnName("my_col1")
			  .Property(t => t.NotACol).IsNotColumn()

			  .Entity<DerivedClass>().Property(t => t.SomeOtherField).HasColumnName("my_other_col")
			  .Entity<DerivedClass1>().Property(t => t.SomeOtherField).HasColumnName("my_other_col")
			  .Build();

			using (db.CreateLocalTable<DerivedClass>())
			{
				DerivedClass item = new DerivedClass { NotACol = "test", MyCol1 = "MyCol1" };
				db.Insert(item);
				DerivedClass1 item1 = new DerivedClass1 { NotACol = "test" };
				db.Insert(item1);

				DerivedClass res = db.GetTable<DerivedClass>().First();
				var count = db.GetTable<DerivedClass>().Count();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(res.MyCol1, Is.EqualTo(item.MyCol1));
					Assert.That(res.NotACol, Is.Not.EqualTo(item.NotACol));
					Assert.That(count, Is.EqualTo(1));
				}
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/291")]
		public void NotColumnInheritedWithDefaultInheritanceMapping([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context, new MappingSchema());
			new FluentMappingBuilder(db.MappingSchema)
			   .Entity<BaseClass>().HasTableName("my_table")
			   .HasAttribute(new LinqToDB.Mapping.InheritanceMappingAttribute()
			   {
				   IsDefault = true,
				   Type = typeof(DerivedClass),
				   Code = GenericItemType.DerivedClass
			   })
			  .Property(t => t.MyCol1).HasColumnName("my_col1")
			  .Property(t => t.NotACol).IsNotColumn()
			  .Entity<DerivedClass>().Property(t => t.SomeOtherField).HasColumnName("my_other_col")
			  .Entity<DerivedClass1>().Property(t => t.SomeOtherField).HasColumnName("my_other_col")
			  .Build();

			using (db.CreateLocalTable<DerivedClass>())
			{
				DerivedClass item = new DerivedClass { NotACol = "test", MyCol1 = "MyCol1" };
				db.Insert(item);
				DerivedClass1 item1 = new DerivedClass1 { NotACol = "test", MyCol1 = "MyCol2" };
				db.Insert(item1);

				DerivedClass res = db.GetTable<DerivedClass>().Where(o => o.MyCol1 == "MyCol1").First();
				var count = db.GetTable<DerivedClass>().Count();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(res.MyCol1, Is.EqualTo(item.MyCol1));
					Assert.That(res.NotACol, Is.Not.EqualTo(item.NotACol));
					Assert.That(count, Is.EqualTo(2));
				}
			}
		}

		[Table("PERSON")]
		public class PersonCustom
		{
			[Column("FIRST_NAME")]
			public string Name { get; set; } = null!;

			[ExpressionMethod(nameof(AgeExpr), IsColumn = true, Alias = "AGE")]
			public int Age{ get; set; }

			public static Expression<Func<PersonCustom, int>> AgeExpr()
			{
				return p => Sql.AsSql(5);
			}

			public int Money { get; set; }

		}

		[Test]
		public void ExpressionAlias([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool finalAliases)
		{
			using var db = GetDataContext(context, o => o.UseGenerateFinalAliases(finalAliases).UseDisableQueryCache(true));
			var query = db.GetTable<PersonCustom>().Where(p => p.Name != "");
			var sql1 = query.ToSqlQuery().Sql;
			BaselinesManager.LogQuery(sql1);

			if (finalAliases)
				Assert.That(sql1, Does.Contain("[AGE]"));
			else
				Assert.That(sql1, Does.Not.Contain("[AGE]"));

			var sql2 = query.Select(q => new { q.Name, q.Age }).ToSqlQuery().Sql;
			BaselinesManager.LogQuery(sql2);

			if (finalAliases)
				Assert.That(sql2, Does.Contain("[AGE]"));
			else
				Assert.That(sql2, Does.Not.Contain("[AGE]"));
		}

		[Test]
		public void ExpressionAliasFluent([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool finalAliases)
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<PersonCustom>()
				.Property(p => p.Money).IsExpression(p => Sql.AsSql(p.Age * Sql.AsSql(1000) + p.Name.Length * 10), true, "MONEY")
				.Build();

			using var db = GetDataContext(context, o => o.UseMappingSchema(ms).UseGenerateFinalAliases(finalAliases).UseDisableQueryCache(true));
			var query = db.GetTable<PersonCustom>().Where(p => p.Name != "");
			var sql1 = query.ToSqlQuery().Sql;
			BaselinesManager.LogQuery(sql1);

			if (finalAliases)
				Assert.That(sql1, Does.Contain("[MONEY]"));
			else
				Assert.That(sql1, Does.Not.Contain("[MONEY]"));

			var sql2 = query.Select(q => new { q.Name, q.Money }).ToSqlQuery().Sql;
			BaselinesManager.LogQuery(sql2);

			if (finalAliases)
				Assert.That(sql2, Does.Contain("[MONEY]"));
			else
				Assert.That(sql2, Does.Not.Contain("[MONEY]"));
		}

		public class SequenceTable
		{
			public int Id { get; set; }
		}

		[Test]
		public void TestSequenceHelper([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<SequenceTable>()
				.Property(p => p.Id)
				.UseSequence("sequencetestseq")
				.Build();

			using var db = GetDataContext(context, ms);
			var records = Enumerable.Range(1, 10).Select(x => new SequenceTable()).ToArray();

			records.RetrieveIdentity(db, true);

			for (var i = 0; i < records.Length; i++)
				Assert.That(records[i].Id, Is.EqualTo(records[0].Id + i));
		}

		[Test]
		public void TestSequenceAttribute([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<SequenceTable>()
				.Property(p => p.Id)
				.HasAttribute(new SequenceNameAttribute("sequencetestseq"))
				.Build();

			using var db = GetDataContext(context, ms);
			var records = Enumerable.Range(1, 10).Select(x => new SequenceTable()).ToArray();

			records.RetrieveIdentity(db, true);

			for (var i = 0; i < records.Length; i++)
				Assert.That(records[i].Id, Is.EqualTo(records[0].Id + i));
		}

		[Table("Person")]
		sealed class EnumPerson
		{
			[Column] public int        PersonID;
			[Column] public GenderEnum Gender;
		}

		public enum GenderEnum
		{
			Male,
			Female,
			Unknown,
			Other,
		}

		[Test]
		public void MapValueTest([DataSources] string context)
		{
			var ms = new MappingSchema();
			var mb = new FluentMappingBuilder(ms);

			mb.HasAttribute(typeof(GenderEnum).GetField(nameof(GenderEnum.Male))!,    new MapValueAttribute("M"));
			mb.HasAttribute(typeof(GenderEnum).GetField(nameof(GenderEnum.Female))!,  new MapValueAttribute("F"));
			mb.HasAttribute(typeof(GenderEnum).GetField(nameof(GenderEnum.Unknown))!, new MapValueAttribute("U"));
			mb.HasAttribute(typeof(GenderEnum).GetField(nameof(GenderEnum.Other))!,   new MapValueAttribute("O"));

			mb.Build();

			using var db = GetDataContext(context, ms);

			var records = db.GetTable<EnumPerson>().OrderBy(r => r.PersonID).ToArray();

			Assert.That(records, Has.Length.EqualTo(4));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(records[0].Gender, Is.EqualTo(GenderEnum.Male));
				Assert.That(records[1].Gender, Is.EqualTo(GenderEnum.Male));
				Assert.That(records[2].Gender, Is.EqualTo(GenderEnum.Female));
				Assert.That(records[3].Gender, Is.EqualTo(GenderEnum.Male));
			}
		}

		[ActiveIssue(3119, ErrorMessage = "Assert.That(attrs, Has.Length.EqualTo(1))",
			Details = "Issue number taken from the test's own Description, which the bare attribute did not carry. Two HasAttribute calls on one property are expected to merge into a single ColumnAttribute; three are returned instead.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3119")]
		public void MergeColumnAttributesOnSameProperty()
		{
			var mb = new FluentMappingBuilder();

			mb.Entity<MergedAttrEntity>()
				.Property(u => u.UserId)
				.HasAttribute(new ColumnAttribute() { IsIdentity = true })
				.HasAttribute(new ColumnAttribute() { IsPrimaryKey = true });

			mb.Build();

			var attrs = mb.MappingSchema.GetAttributes<ColumnAttribute>(typeof(MergedAttrEntity), typeof(MergedAttrEntity).GetProperty("UserId")!);

			Assert.That(attrs, Has.Length.EqualTo(1));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(attrs[0].IsIdentity, Is.True);
				Assert.That(attrs[0].IsPrimaryKey, Is.True);
			}
		}

		sealed class MergedAttrEntity
		{
			public int UserId { get; set; }
		}

		[ActiveIssue(3136, ErrorMessage = "Assert.That(attrs, Has.Length.EqualTo(2))",
			Details = "Issue number taken from the test's own Description, which the bare attribute did not carry. The configuration-scoped Entity overload is expected to add a second ColumnAttribute; only one is returned.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3136")]
		public void ConfigurationScopedEntityAddsColumnAttribute()
		{
			const string configuration = "MyConfiguration";
			var mb = new FluentMappingBuilder();

			mb
				.Entity<MergedAttrEntity>()
				.Property(u => u.UserId)
				.Entity<MergedAttrEntity>(configuration)
				.HasAttribute(new ColumnAttribute() { IsIdentity = true });

			mb.Build();

			var attrs = mb.MappingSchema.GetAttributes<ColumnAttribute>(typeof(MergedAttrEntity), typeof(MergedAttrEntity).GetProperty("UserId")!);

			Assert.That(attrs, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(attrs[0].IsIdentity, Is.False);
				Assert.That(attrs[0].Configuration, Is.Null);
				Assert.That(attrs[1].IsIdentity, Is.True);
				Assert.That(attrs[1].Configuration, Is.EqualTo(configuration));
			}
		}

		class FluentTableBase
		{
			public int Id { get; set; }
		}

		sealed class FluentTableDerived : FluentTableBase
		{
			public string? StringValue { get; set; }
		}

		[Table(nameof(AttributeTableBase), IsColumnAttributeRequired = false)]
		class AttributeTableBase
		{
			[Column(IsPrimaryKey = true)]
			public int Id { get; set; }
		}

		sealed class AttributeTableDerived : AttributeTableBase
		{
			public string? StringValue { get; set; }
		}

		MappingSchema CreateBaseTableNameMappingSchema()
		{
			var ms            = new MappingSchema();
			var tableName     = nameof(AttributeTableBase);
			var fluentBuilder = new FluentMappingBuilder(ms);

			fluentBuilder.Entity<FluentTableBase>()
				.HasTableName(tableName)
				.Property(x => x.Id).IsColumn().IsNullable(false).HasColumnName("Id").IsPrimaryKey()
				.Build();

			return ms;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1128")]
		public void TableNameInheritedByDerivedEntity()
		{
			var ms = CreateBaseTableNameMappingSchema();

			var ed1 = ms.GetEntityDescriptor(typeof(FluentTableBase));
			var ed2 = ms.GetEntityDescriptor(typeof(FluentTableDerived));
			var ed3 = ms.GetEntityDescriptor(typeof(AttributeTableBase));
			var ed4 = ms.GetEntityDescriptor(typeof(AttributeTableBase));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(ed2.TableName, Is.EqualTo(ed1.TableName));
				Assert.That(ed4.TableName, Is.EqualTo(ed3.TableName));
			}

			Assert.That(ed4.TableName, Is.EqualTo(ed1.TableName));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1128")]
		public void InsertDerivedThroughFluentBase([DataSources] string context)
		{
			var ms = CreateBaseTableNameMappingSchema();

			using (var db = GetDataContext(context, ms))
			using (db.CreateLocalTable<FluentTableBase>())
			{
				var res = db.Insert<FluentTableBase>(new FluentTableDerived { Id = 1 });
				if (context.SupportsRowcount())
					Assert.That(res, Is.EqualTo(1));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1128")]
		public void InsertDerivedThroughAttributeBase([DataSources] string context)
		{
			var ms = CreateBaseTableNameMappingSchema();

			using (var db = GetDataContext(context, ms))
			using (db.CreateLocalTable<AttributeTableBase>())
			{
				var res = db.Insert<AttributeTableBase>(new AttributeTableDerived { Id = 1 });
				if (context.SupportsRowcount())
					Assert.That(res, Is.EqualTo(1));
			}
		}

		public class FluentIdentityClient
		{
			public int Id { get; set; }

			public bool Has { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1438")]
		public void InsertWithInt32IdentityForFluentMappedIdentity([DataSources(TestProvName.AllClickHouse)] string context)
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<FluentIdentityClient>()
					.HasTableName("FluentIdentityClient")
					.Property(x => x.Id)
						.IsPrimaryKey()
						.IsIdentity()
				.Build();

			using var db = GetDataContext(context, ms);
			using var tbl = db.CreateLocalTable<FluentIdentityClient>();
			var id = db.InsertWithInt32Identity(new FluentIdentityClient()
			{
				Has = true
			});

			var record = tbl.Where(_ => _.Id == id).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.Id, Is.EqualTo(id));
				Assert.That(record.Has, Is.True);
			}
		}

		sealed class DescriptorStabilityRecord
		{
			public int Id { get; set; }
		}

		MappingSchema CreateDescriptorStabilityMapping()
		{
			var ms            = new MappingSchema();
			var tableName     = nameof(DescriptorStabilityRecord);
			var fluentBuilder = new FluentMappingBuilder(ms);

			fluentBuilder.Entity<DescriptorStabilityRecord>()
				.HasTableName(tableName)
				.Property(x => x.Id).IsColumn().IsNullable(false).HasColumnName("Id").IsPrimaryKey()
				.Build();

			return ms;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1585")]
		public void EntityDescriptorEqualAcrossContexts([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var ms = CreateDescriptorStabilityMapping();

			EntityDescriptor ed1;
			EntityDescriptor ed2;

			using (var db = GetDataContext(context, ms))
			{
				try
				{
					db.DropTable<DescriptorStabilityRecord>(tableOptions: TableOptions.DropIfExists);
				}
				catch
				{ }

				db.CreateTable<DescriptorStabilityRecord>();
				var data = db.GetTable<DescriptorStabilityRecord>();
				ed1 = db.MappingSchema.GetEntityDescriptor(typeof(DescriptorStabilityRecord));
			}

			using (var db = GetDataContext(context, ms))
			{
				var data = db.GetTable<DescriptorStabilityRecord>();
				ed2 = db.MappingSchema.GetEntityDescriptor(typeof(DescriptorStabilityRecord));
			}

			Assert.That(ed2, Is.EqualTo(ed1));
		}

		public class ChainedSchemaFirstEntity
		{
			public int Id { get; set; }
		}

		public class ChainedSchemaSecondEntity
		{
			public int Id { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3251")]
		public void ChainedMappingSchemaKeepsFluentTableNames([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			var ms = new MappingSchema();
			var mb = new FluentMappingBuilder(ms);
			mb.Entity<ChainedSchemaFirstEntity>().HasTableName("Class1Table").Build();

			using (var db = new DataConnection(new DataOptions().UseConfiguration(ProviderName.SQLiteMS, ms)))
			{
				using var u = db.CreateLocalTable<ChainedSchemaFirstEntity>();
				var l = db.GetTable<ChainedSchemaFirstEntity>().ToList();
			}

			var newMs = new MappingSchema(ms);
			var mb2 = new FluentMappingBuilder(newMs);
			mb2.Entity<ChainedSchemaSecondEntity>().HasTableName("Class2Table").Build();
			using (var db = new DataConnection(new DataOptions().UseConfiguration(ProviderName.SQLiteMS, newMs)))
			{
				var ed1 = newMs.GetEntityDescriptor(typeof(ChainedSchemaSecondEntity));
				var ed2 = db.MappingSchema.GetEntityDescriptor(typeof(ChainedSchemaSecondEntity));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(ed1.TableName, Is.EqualTo("Class2Table"));
					Assert.That(ed2.TableName, Is.EqualTo("Class2Table"));
				}
			}
		}

		[Table("FluentFlags", IsView = true, HasTriggers = true)]
		sealed class TableFlagsEntity
		{
			[Column] public int Id { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5650")]
		public void FluentTableMappingKeepsAttributeFlags()
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<TableFlagsEntity>()
					.HasSchemaName("dbo")
				.Build();

			var table      = ms.GetAttribute<TableAttribute>(typeof(TableFlagsEntity));
			var descriptor = ms.GetEntityDescriptor(typeof(TableFlagsEntity));

			table.ShouldNotBeNull();
			table.Schema.ShouldBe("dbo");
			table.IsView.ShouldBeTrue();
			table.HasTriggers.ShouldBeTrue();
			descriptor.HasTriggers.ShouldBeTrue();
		}

		[Test]
		public void HasTriggersMakesDistinctDescriptor()
		{
			static EntityDescriptor GetDescriptor(bool hasTriggers)
			{
				var ms = new MappingSchema();

				new FluentMappingBuilder(ms)
					.Entity<TableFlagsEntity>()
						.HasTriggers(hasTriggers)
					.Build();

				return ms.GetEntityDescriptor(typeof(TableFlagsEntity));
			}

			var with    = GetDescriptor(true);
			var without = GetDescriptor(false);

			with.HasTriggers.ShouldBeTrue();
			without.HasTriggers.ShouldBeFalse();
		}
	}
}
