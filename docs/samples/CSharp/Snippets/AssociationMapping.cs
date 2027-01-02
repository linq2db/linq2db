using System.Collections.Generic;

using LinqToDB;
using LinqToDB.Mapping;

namespace DocsSamples.Snippets.AssociationMapping
{
	// <attributes>
	[Table("Customers")]
	public class Customer
	{
		[PrimaryKey, Identity] public int    Id   { get; set; }
		[Column, NotNull]      public string Name { get; set; } = null!;

		[Association(ThisKey = nameof(Id), OtherKey = nameof(Order.CustomerId))]
		public List<Order> Orders { get; set; } = null!;
	}

	[Table("Orders")]
	public class Order
	{
		[PrimaryKey, Identity] public int Id         { get; set; }
		[Column]               public int CustomerId { get; set; }

		[Association(ThisKey = nameof(CustomerId), OtherKey = nameof(Customer.Id), CanBeNull = false)]
		public Customer Customer { get; set; } = null!;
	}
	// </attributes>

	static class Fluent
	{
		static DataOptions Map(DataOptions options)
		{
			// <fluent>
			var schema  = new MappingSchema();
			var builder = new FluentMappingBuilder(schema);

			builder.Entity<Customer>()
				.Association(c => c.Orders, c => c.Id, o => o.CustomerId);

			builder.Entity<Order>()
				.Association(o => o.Customer, o => o.CustomerId, c => c.Id, canBeNull: false);

			builder.Build();

			options = options.UseMappingSchema(schema);
			// </fluent>

			return options;
		}
	}
}
