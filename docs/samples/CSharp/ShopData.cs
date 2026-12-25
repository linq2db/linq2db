using System;

namespace DocsSamples
{
	/// <summary>Rows the live run fills the shop with. Ids are the 1-based positions: the database assigns them.</summary>
	public static class ShopData
	{
		public static readonly Category[] Categories =
		[
			new() { Id = 1, Name = "Computers"                },
			new() { Id = 2, Name = "Accessories"              },
			new() { Id = 3, Name = "Keyboards", ParentId = 2  },
		];

		public static readonly Product[] Products =
		[
			new() { Id = 1, Name = "Laptop",              Price = 1200m, CategoryId = 1 },
			new() { Id = 2, Name = "Tablet",              Price = 480m,  CategoryId = 1 },
			new() { Id = 3, Name = "Workstation",         Price = 2500m, CategoryId = 1 },
			new() { Id = 4, Name = "Mouse",               Price = 25m,   CategoryId = 2 },
			new() { Id = 5, Name = "Monitor",             Price = 320m,  CategoryId = 2 },
			new() { Id = 6, Name = "Mechanical keyboard", Price = 110m,  CategoryId = 3 },
			new() { Id = 7, Name = "Office keyboard",     Price = 35m,   CategoryId = 3 },
		];

		public static readonly Customer[] Customers =
		[
			new() { Id = 1, Name = "Anna",  City = "Kyiv"   },
			new() { Id = 2, Name = "Bohdan"                 },
			new() { Id = 3, Name = "Clara", City = "Lisbon" },
		];

		public static readonly Order[] Orders =
		[
			new() { Id = 1, CustomerId = 1, OrderedOn = new DateTime(2026, 1, 10), ShippedOn = new DateTime(2026, 1, 12), Status = OrderStatus.Shipped   },
			new() { Id = 2, CustomerId = 1, OrderedOn = new DateTime(2026, 2, 5),                                         Status = OrderStatus.New       },
			new() { Id = 3, CustomerId = 1, OrderedOn = new DateTime(2026, 2, 20), ShippedOn = new DateTime(2026, 2, 21), Status = OrderStatus.Shipped   },
			new() { Id = 4, CustomerId = 2, OrderedOn = new DateTime(2026, 3, 1),                                         Status = OrderStatus.Cancelled },
			new() { Id = 5, CustomerId = 2, OrderedOn = new DateTime(2026, 3, 15), ShippedOn = new DateTime(2026, 3, 18), Status = OrderStatus.Shipped   },
		];

		public static readonly OrderItem[] OrderItems =
		[
			new() { Id = 1, OrderId = 1, ProductId = 1, Quantity = 1, UnitPrice = 1200m },
			new() { Id = 2, OrderId = 1, ProductId = 4, Quantity = 2, UnitPrice = 25m   },
			new() { Id = 3, OrderId = 2, ProductId = 5, Quantity = 1, UnitPrice = 300m  },
			new() { Id = 4, OrderId = 3, ProductId = 4, Quantity = 5, UnitPrice = 20m   },
			new() { Id = 5, OrderId = 3, ProductId = 6, Quantity = 1, UnitPrice = 110m  },
			new() { Id = 6, OrderId = 4, ProductId = 3, Quantity = 1, UnitPrice = 2500m },
			new() { Id = 7, OrderId = 5, ProductId = 2, Quantity = 2, UnitPrice = 450m  },
			new() { Id = 8, OrderId = 5, ProductId = 4, Quantity = 3, UnitPrice = 25m   },
		];

		public static readonly Stock[] Stock =
		[
			new() { ProductId = 1, Quantity = 3  },
			new() { ProductId = 4, Quantity = 40 },
		];
	}
}
