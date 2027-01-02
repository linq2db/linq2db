using System;

using LinqToDB.Mapping;
using LinqToDB.Metadata;

using NUnit.Framework;

using DataAnnotations = System.ComponentModel.DataAnnotations.Schema;

namespace Tests.Metadata
{
	[TestFixture]
	public class SystemComponentModelDataAnnotationsSchemaAttributeReaderTests : TestBase
	{
		[DataAnnotations.Table("Orders")]
		sealed class NameOnly;

		[DataAnnotations.Table("dbo.Orders")]
		sealed class SchemaInName;

		[DataAnnotations.Table("[dbo].[Orders]")]
		sealed class QuotedSchemaInName;

		[DataAnnotations.Table("Orders", Schema = "sales")]
		sealed class SchemaProperty;

		[DataAnnotations.Table("dbo.Orders", Schema = "sales")]
		sealed class SchemaInNameAndProperty;

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6839")]
		[TestCase(typeof(NameOnly), null)]
		[TestCase(typeof(SchemaInName), "dbo")]
		[TestCase(typeof(QuotedSchemaInName), "dbo")]
		[TestCase(typeof(SchemaProperty), "sales")]
		[TestCase(typeof(SchemaInNameAndProperty), "sales")]
		public void TableNameAndSchema(Type type, string? schema)
		{
			var reader = new SystemComponentModelDataAnnotationsSchemaAttributeReader();
			var attrs  = reader.GetAttributes(type);

			Assert.That(attrs, Has.Length.EqualTo(1));

			var table = (TableAttribute)attrs[0];

			using (Assert.EnterMultipleScope())
			{
				Assert.That(table.Name,   Is.EqualTo("Orders"));
				Assert.That(table.Schema, Is.EqualTo(schema));
			}
		}
	}
}
