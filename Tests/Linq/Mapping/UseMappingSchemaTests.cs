using System.Linq;

using JetBrains.Annotations;

using LinqToDB.Internal.Common;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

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
