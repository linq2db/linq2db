using System;
using System.Collections.Generic;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Mapping;

namespace DocsSamples
{
	/// <summary>The model of every sample in the documentation: a small shop.</summary>
	public class ShopDb(DataOptions options) : DataConnection(options)
	{
		public ITable<Category>  Categories => this.GetTable<Category>();
		public ITable<Product>   Products   => this.GetTable<Product>();
		public ITable<Customer>  Customers  => this.GetTable<Customer>();
		public ITable<Order>     Orders     => this.GetTable<Order>();
		public ITable<OrderItem> OrderItems => this.GetTable<OrderItem>();
		public ITable<Stock>     Stock      => this.GetTable<Stock>();
	}

	[Table("Categories")]
	public class Category
	{
		[PrimaryKey, Identity] public int    Id       { get; set; }
		[Column, NotNull]      public string Name     { get; set; } = null!;
		[Column]               public int?   ParentId { get; set; }

		[Association(ThisKey = nameof(ParentId), OtherKey = nameof(Id))]
		public Category? Parent { get; set; }

		[Association(ThisKey = nameof(Id), OtherKey = nameof(Product.CategoryId))]
		public List<Product> Products { get; set; } = null!;
	}

	[Table("Products")]
	public class Product
	{
		[PrimaryKey, Identity] public int     Id         { get; set; }
		[Column, NotNull]      public string  Name       { get; set; } = null!;
		[Column]               public decimal Price      { get; set; }
		[Column]               public int     CategoryId { get; set; }

		[Association(ThisKey = nameof(CategoryId), OtherKey = nameof(Category.Id), CanBeNull = false)]
		public Category Category { get; set; } = null!;

		[Association(ThisKey = nameof(Id), OtherKey = nameof(OrderItem.ProductId))]
		public List<OrderItem> OrderItems { get; set; } = null!;
	}

	[Table("Customers")]
	public class Customer
	{
		[PrimaryKey, Identity] public int     Id   { get; set; }
		[Column, NotNull]      public string  Name { get; set; } = null!;
		[Column]               public string? City { get; set; }

		[Association(ThisKey = nameof(Id), OtherKey = nameof(Order.CustomerId))]
		public List<Order> Orders { get; set; } = null!;
	}

	public enum OrderStatus
	{
		New       = 0,
		Shipped   = 1,
		Cancelled = 2,
	}

	[Table("Orders")]
	public class Order
	{
		[PrimaryKey, Identity] public int         Id         { get; set; }
		[Column]               public int         CustomerId { get; set; }
		[Column]               public DateTime    OrderedOn  { get; set; }
		[Column]               public DateTime?   ShippedOn  { get; set; }
		[Column]               public OrderStatus Status     { get; set; }

		[Association(ThisKey = nameof(CustomerId), OtherKey = nameof(Customer.Id), CanBeNull = false)]
		public Customer Customer { get; set; } = null!;

		[Association(ThisKey = nameof(Id), OtherKey = nameof(OrderItem.OrderId))]
		public List<OrderItem> Items { get; set; } = null!;
	}

	[Table("OrderItems")]
	public class OrderItem
	{
		[PrimaryKey, Identity] public int     Id        { get; set; }
		[Column]               public int     OrderId   { get; set; }
		[Column]               public int     ProductId { get; set; }
		[Column]               public int     Quantity  { get; set; }
		[Column]               public decimal UnitPrice { get; set; }

		[Association(ThisKey = nameof(OrderId), OtherKey = nameof(Order.Id), CanBeNull = false)]
		public Order Order { get; set; } = null!;

		[Association(ThisKey = nameof(ProductId), OtherKey = nameof(Product.Id), CanBeNull = false)]
		public Product Product { get; set; } = null!;
	}

	/// <summary>Quantity in the warehouse. The key is the product, not an identity column.</summary>
	[Table("Stock")]
	public class Stock
	{
		[PrimaryKey] public int ProductId { get; set; }
		[Column]     public int Quantity  { get; set; }
	}
}
