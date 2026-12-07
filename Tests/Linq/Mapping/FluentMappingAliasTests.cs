using System.Linq;

using LinqToDB;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Mapping
{
	[TestFixture]
	public class FluentMappingAliasTests : TestBase
	{
		sealed class InstanceClass : IProjected
		{
			[PrimaryKey]
			public int     Id       { get; set; }
			public int     Value    { get; set; }
			public string? ValueStr { get; set; }

			public int     EntityValue       { get => Value;    set => Value    = value; }
			public string? EntityValueStr    { get => ValueStr; set => ValueStr = value; }

			[ColumnAlias("Id")]
			public int    EntityId          { get => Id;       set => Id       = value; }
		}

		interface IProjected
		{
			int     EntityId       { get; set; }
			int     EntityValue    { get; set; }
			string? EntityValueStr { get; set; }
		}

		MappingSchema CreateMappingSchemaWithAlias()
		{
			var schema = new MappingSchema();
			var fluent = new FluentMappingBuilder(schema);

			fluent.Entity<InstanceClass>().IsColumnRequired()
				.IsColumnRequired()
				.Property(e => e.Id)
				.Property(e => e.Value)
				.Property(e => e.ValueStr).HasLength(10)
				.Member(e => e.EntityValue).IsAlias(e => e.Value)
				.Member(e => e.EntityValueStr).IsAlias("ValueStr")
				.Build();

			return fluent.MappingSchema;
		}

		InstanceClass[] GenerateData()
		{
			return Enumerable.Range(1, 20)
				.Select(i => new InstanceClass { Id = i, Value = 100 + i, ValueStr = "Str_" + i }).ToArray();
		}

		[Test]
		public void AliasingTest([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateMappingSchemaWithAlias());
			var testData = GenerateData();
			using var table = db.CreateLocalTable(testData);
			IQueryable<IProjected> queryable = table;

			var items = queryable.Where(t => t.EntityId > 1 & t.EntityValue >= 104 && t.EntityValue <= 115 && t.EntityValueStr!.StartsWith("S")).ToArray();
			var expected = table .Where(t => t.EntityId > 1 & t.EntityValue >= 104 && t.EntityValue <= 115 && t.EntityValueStr!.StartsWith("S")).OfType<IProjected>().ToArray();

			AreEqualWithComparer(expected, items);
		}

		sealed class ChildWithAlias
		{
			public int ParentID { get; set; }
			public int ChildID  { get; set; }

			public int Code { get => ChildID; set => ChildID = value; }
		}

		[ActiveIssue(6271, ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "The LINQ expression 'c.Code' could not be converted to SQL",
			Details = "The IsAlias member is not resolved after re-projecting into the entity type; measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6271")]
		public void AliasResolvesAfterEntityReProjection([DataSources] string context)
		{
			var schema = new MappingSchema();
			var fluent = new FluentMappingBuilder(schema);

			fluent
				.Entity<ChildWithAlias>()
				.HasTableName("Child")
				.Property(c => c.ParentID)
				.Property(c => c.ChildID)
				.Member(c => c.Code).IsAlias(c => c.ChildID)
				.Build();

			using var db = GetDataContext(context, fluent.MappingSchema);

			var query =
				from c in db.GetTable<ChildWithAlias>()
				select new ChildWithAlias
				{
					ParentID = c.ParentID,
					ChildID  = c.ChildID,
				}
				into c
				where c.Code == 11
				select c.ChildID;

			var result = query.ToArray();

			var expected = Child
				.Where(c => c.ChildID == 11)
				.Select(c => c.ChildID)
				.ToArray();

			result.ShouldBe(expected);
		}
	}
}
