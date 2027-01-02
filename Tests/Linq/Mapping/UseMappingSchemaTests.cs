using System.Linq;

using JetBrains.Annotations;

using LinqToDB;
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

		public sealed class Token
		{
			public string Text { get; set; } = null!;
		}

		[Table("SourceSchemaTokenRow")]
		sealed class TokenRow
		{
			[PrimaryKey] public int    Id    { get; set; }
			[Column]     public Token? Value { get; set; }
		}

		[Table("SourceSchemaTokenRow")]
		sealed class TokenSourceRow
		{
			[PrimaryKey]          public int     Id    { get; set; }
			[Column(Length = 50)] public string? Value { get; set; }
		}

		static MappingSchema CreateTokenSchema()
		{
			var schema = new MappingSchema();

			schema.SetConvertExpression<string, Token>(s => new Token { Text = "R" + s });
			schema.AddScalarType(typeof(Token));

			return schema;
		}

		[ActiveIssue(6153, SkipForNonLinqService = true, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}\"Rx\"{1}but was", Details = "The projected column holds \"R\" and the type name instead of the stored text. Measured on SQLite.Classic and SQLite.MS remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6153")]
		// SQLite only: the report measured SQLite.MS; the direct context is the control
		public void RemoteCustomScalarWithStringConverterRoundTrips([IncludeDataSources(true, TestProvName.AllSQLiteBase)] string context)
		{
			var schema = CreateTokenSchema();

			using var db    = GetDataContext(context, o => o.UseMappingSchema(schema));
			using var table = db.CreateLocalTable(new[] { new TokenSourceRow { Id = 1, Value = "x" } });

			var values = db
				.GetTable<TokenRow>()
				.Select(r => r.Value)
				.ToList();

			var value = values.ShouldHaveSingleItem();

			value!
				.Text
				.ShouldBe("Rx");
		}

		[ActiveIssue(6153, SkipForNonLinqService = true, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}\"Rx\"{1}but was", Details = "The entity's column holds \"R\" and the type name instead of the stored text. Measured on SQLite.Classic and SQLite.MS remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6153")]
		// SQLite only: the report measured SQLite.MS; the direct context is the control
		public void RemoteEntityWithCustomScalarRoundTrips([IncludeDataSources(true, TestProvName.AllSQLiteBase)] string context)
		{
			var schema = CreateTokenSchema();

			using var db    = GetDataContext(context, o => o.UseMappingSchema(schema));
			using var table = db.CreateLocalTable(new[] { new TokenSourceRow { Id = 1, Value = "x" } });

			var rows = db
				.GetTable<TokenRow>()
				.ToList();

			var row = rows.ShouldHaveSingleItem();

			row
				.Value!
				.Text
				.ShouldBe("Rx");
		}

		[ActiveIssue(6153, SkipForNonLinqService = true, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}\"Rx\"{1}but was", Details = "The value read with FromSql holds \"R\" and the type name instead of the stored text. Measured on SQLite.Classic and SQLite.MS remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6153")]
		// SQLite only: the report measured SQLite.MS; the direct context is the control
		public void RemoteFromSqlCustomScalarRoundTrips([IncludeDataSources(true, TestProvName.AllSQLiteBase)] string context)
		{
			var schema = CreateTokenSchema();

			using var db    = GetDataContext(context, o => o.UseMappingSchema(schema));
			using var table = db.CreateLocalTable(new[] { new TokenSourceRow { Id = 1, Value = "x" } });

			var values = db
				.FromSql<Token>("SELECT Value FROM SourceSchemaTokenRow")
				.ToList();

			var value = values.ShouldHaveSingleItem();

			value
				.Text
				.ShouldBe("Rx");
		}
	}
}
