using System;
using System.Collections.Generic;
using System.Linq;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Mapping;
using LinqToDB.Tools.Linq;

using NUnit.Framework;

using Shouldly;

namespace Tests.Tools
{
	[TestFixture]
	public class ToolsLinqExtensionsTests : TestBase
	{
		[Table]
		sealed class ToolsLinqCustomer
		{
			[PrimaryKey] public int     Id     { get; set; }
			[Column]     public string? Name   { get; set; }
			[Column]     public string? Secret { get; set; }

			public static readonly ToolsLinqCustomer[] Data =
			[
				new() { Id = 1, Name = "Alpha", Secret = "s1" },
				new() { Id = 2, Name = "Beta",  Secret = "s2" },
				new() { Id = 3, Name = "Gamma", Secret = "s3" },
			];
		}

		[Table]
		sealed class ToolsLinqOrder
		{
			[PrimaryKey] public int     Id         { get; set; }
			[Column]     public int     CustomerId { get; set; }
			[Column]     public string? Code       { get; set; }

			[Association(ThisKey = nameof(CustomerId), OtherKey = nameof(ToolsLinqCustomer.Id), CanBeNull = true)]
			public ToolsLinqCustomer? Customer { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(ToolsLinqOrderLine.OrderId))]
			public List<ToolsLinqOrderLine> Lines { get; set; } = null!;

			public static readonly ToolsLinqOrder[] Data = Enumerable.Range(1, 10)
				.Select(i => new ToolsLinqOrder { Id = i, CustomerId = i % 3 + 1, Code = FormattableString.Invariant($"N{i:00}") })
				.ToArray();
		}

		[Table]
		sealed class ToolsLinqOrderLine
		{
			[PrimaryKey] public int Id      { get; set; }
			[Column]     public int OrderId { get; set; }
			[Column]     public int Qty     { get; set; }
			[Column]     public int Price   { get; set; }

			// Two lines per order; totals are distinct and not in Id order: 7 * Id % 10 + 1 for the first line.
			public static readonly ToolsLinqOrderLine[] Data = ToolsLinqOrder.Data
				.SelectMany(o => new[]
				{
					new ToolsLinqOrderLine { Id = o.Id * 10,     OrderId = o.Id, Qty = 7 * o.Id % 10 + 1, Price = 10 },
					new ToolsLinqOrderLine { Id = o.Id * 10 + 1, OrderId = o.Id, Qty = 1,                 Price = o.Id },
				})
				.ToArray();
		}

		sealed class CustomerInfo
		{
			public string? Name   { get; set; }
			public string? Secret { get; set; }
		}

		sealed class OrderDto
		{
			public int           Id       { get; set; }
			public string?       Code     { get; set; }
			public string?       Customer { get; set; }
			public int           Total    { get; set; }
			public CustomerInfo? Info     { get; set; }
		}

		sealed record PositionalOrderDto(int Id, string? Code);

		sealed class Tables : IDisposable
		{
			readonly LinqToDB.TempTable<ToolsLinqCustomer>  _customers;
			readonly LinqToDB.TempTable<ToolsLinqOrder>     _orders;
			readonly LinqToDB.TempTable<ToolsLinqOrderLine> _lines;

			public Tables(IDataContext db)
			{
				_customers = db.CreateLocalTable(ToolsLinqCustomer.Data);
				_orders    = db.CreateLocalTable(ToolsLinqOrder.Data);
				_lines     = db.CreateLocalTable(ToolsLinqOrderLine.Data);
			}

			public ITable<ToolsLinqOrder> Orders => _orders;

			public void Dispose()
			{
				_lines.Dispose();
				_orders.Dispose();
				_customers.Dispose();
			}
		}

		static int ExpectedTotal(int orderId)
		{
			return ToolsLinqOrderLine.Data.Where(l => l.OrderId == orderId).Sum(l => l.Qty * l.Price);
		}

		static IQueryable<OrderDto> SelectOrders(IQueryable<ToolsLinqOrder> orders, IEnumerable<string>? columns)
		{
			return orders.SelectColumns(
				o => new OrderDto
				{
					Id       = o.Id,
					Code     = o.Code,
					Customer = o.Customer!.Name,
					Total    = o.Lines.Sum(l => l.Qty * l.Price),
					Info     = new CustomerInfo { Name = o.Customer!.Name, Secret = o.Customer!.Secret },
				},
				columns);
		}

		static OrderByColumn[] Order(params (string Name, bool Descending)[] items)
		{
			return items.Select(i => new OrderByColumn { Name = i.Name, Descending = i.Descending }).ToArray();
		}

		#region WhereIf

		[Test]
		public void WhereIf([DataSources] string context, [Values] bool condition)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var query = tables.Orders.WhereIf(condition, o => o.Id > 7);

			if (condition)
				query.ToSqlQuery().Sql.ShouldContain("WHERE", Case.Insensitive);
			else
				query.ToSqlQuery().Sql.ShouldNotContain("WHERE", Case.Insensitive);

			query.Select(o => o.Id).OrderBy(id => id).ToArray().ShouldBe(condition ? [8, 9, 10] : Enumerable.Range(1, 10).ToArray());
		}

		[Test]
		public void WhereIfFalseLeavesSourceUnchanged()
		{
			var source = Array.Empty<int>().AsQueryable();

			source.WhereIf(false, i => i > 0).ShouldBeSameAs(source);
		}

		#endregion

		#region SelectColumns

		[Test]
		public void SelectColumnsClass([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var query = SelectOrders(tables.Orders, ["Code", "Id"]);
			var sql   = query.ToSqlQuery().Sql;

			sql.ShouldNotContain(nameof(ToolsLinqCustomer),  Case.Insensitive);
			sql.ShouldNotContain(nameof(ToolsLinqOrderLine), Case.Insensitive);

			var rows = query.OrderBy(d => d.Id).ToArray();

			rows.Length.ShouldBe(10);
			rows[2].Id.ShouldBe(3);
			rows[2].Code.ShouldBe("N03");
			rows[2].Customer.ShouldBeNull();
			rows[2].Total.ShouldBe(0);
			rows[2].Info.ShouldBeNull();
		}

		[Test]
		public void SelectColumnsAll([DataSources] string context, [Values] bool nullColumns)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var query = SelectOrders(tables.Orders, nullColumns ? null : []);
			var sql   = query.ToSqlQuery().Sql;

			sql.ShouldContain(nameof(ToolsLinqCustomer),  Case.Insensitive);
			sql.ShouldContain(nameof(ToolsLinqOrderLine), Case.Insensitive);

			var row = query.Single(d => d.Id == 4);

			row.Code.ShouldBe("N04");
			row.Customer.ShouldBe("Beta");
			row.Total.ShouldBe(ExpectedTotal(4));
			row.Info!.Secret.ShouldBe("s2");
		}

		[Test]
		public void SelectColumnsSubqueryMember([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var query = SelectOrders(tables.Orders, ["Id", "Total"]);

			query.ToSqlQuery().Sql.ShouldNotContain(nameof(ToolsLinqCustomer), Case.Insensitive);

			var row = query.Single(d => d.Id == 5);

			row.Total.ShouldBe(ExpectedTotal(5));
			row.Code.ShouldBeNull();
		}

		[Test]
		public void SelectColumnsNestedPath([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var query = SelectOrders(tables.Orders, ["Id", "Info.Name"]);
			var sql   = query.ToSqlQuery().Sql;

			sql.ShouldNotContain(nameof(ToolsLinqCustomer.Secret), Case.Insensitive);
			sql.ShouldNotContain(nameof(ToolsLinqOrderLine),       Case.Insensitive);

			var row = query.Single(d => d.Id == 3);

			row.Info.ShouldNotBeNull();
			row.Info.Name.ShouldBe("Alpha");
			row.Info.Secret.ShouldBeNull();
			row.Customer.ShouldBeNull();
		}

		[Test]
		public void SelectColumnsNestedWhole([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			// The whole member wins over a path into it, in either order.
			var row = SelectOrders(tables.Orders, ["Info.Name", "Id", "Info"]).Single(d => d.Id == 3);

			row.Info!.Name.ShouldBe("Alpha");
			row.Info.Secret.ShouldBe("s1");
		}

		[Test]
		public void SelectColumnsAnonymous([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var query = tables.Orders.SelectColumns(
				o => new
				{
					o.Id,
					o.Code,
					Customer = o.Customer!.Name,
					Total    = o.Lines.Sum(l => l.Qty * l.Price),
					Info     = new { o.Customer!.Name, o.Customer!.Secret },
				},
				["Id", "Info.Secret"]);

			var sql = query.ToSqlQuery().Sql;

			sql.ShouldNotContain(nameof(ToolsLinqOrderLine), Case.Insensitive);
			sql.ShouldNotContain(nameof(ToolsLinqOrder.Code), Case.Insensitive);

			var row = query.Single(d => d.Id == 2);

			row.Code.ShouldBeNull();
			row.Customer.ShouldBeNull();
			row.Total.ShouldBe(0);
			row.Info.Name.ShouldBeNull();
			row.Info.Secret.ShouldBe("s3");
		}

		[Test]
		public void SelectColumnsCollectionMember([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool selectLines)
		{
			using var db     = GetDataConnection(context);
			using var tables = new Tables(db);

			var query = tables.Orders.SelectColumns(
				o => new
				{
					o.Id,
					Lines = o.Lines.Select(l => l.Qty).ToList(),
				},
				selectLines ? ["Id", "Lines"] : ["Id"]);

			var row = query.Single(d => d.Id == 2);

			if (selectLines)
			{
				row.Lines.Count.ShouldBe(2);
			}
			else
			{
				row.Lines.ShouldBeNull();
				db.LastQuery!.ShouldNotContain(nameof(ToolsLinqOrderLine), Case.Insensitive);
			}
		}

		[Test, QueryCacheTest]
		public void SelectColumnsQueryCache([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var query = SelectOrders(tables.Orders, ["Id", "Code"]).Where(d => d.Id == 1);

			query.ToArray();

			var missCount = query.GetCacheMissCount();

			// The same set of names in another order, with a duplicate, has the same query shape.
			SelectOrders(tables.Orders, ["Code", "Id", "Code"]).Where(d => d.Id == 1).ToArray();

			query.GetCacheMissCount().ShouldBe(missCount);

			SelectOrders(tables.Orders, ["Id", "Total"]).Where(d => d.Id == 1).ToArray();

			query.GetCacheMissCount().ShouldBe(missCount + 1);
		}

		[Test]
		public void SelectColumnsInvalidColumns()
		{
			var orders = Array.Empty<ToolsLinqOrder>().AsQueryable();

			Assert.That(
				() => SelectOrders(orders, ["Id", "Password"]),
				Throws.ArgumentException
					.With.Property(nameof(ArgumentException.ParamName)).EqualTo("columns")
					.And.Message.Contains("columns[1] is not a member of the projection")
					.And.Message.Not.Contains("Password"));

			// A member whose value is not a nested projection cannot be entered.
			Assert.That(
				() => SelectOrders(orders, ["Customer.Length"]),
				Throws.ArgumentException
					.With.Property(nameof(ArgumentException.ParamName)).EqualTo("columns")
					.And.Message.Contains("columns[0] is not a member of the projection"));

			Assert.That(
				() => SelectOrders(orders, ["Info.Password"]),
				Throws.ArgumentException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("columns"));

			Assert.That(
				() => SelectOrders(orders, ["Id", null!]),
				Throws.ArgumentException
					.With.Property(nameof(ArgumentException.ParamName)).EqualTo("columns")
					.And.Message.Contains("columns[1] is null"));

			Assert.That(
				() => SelectOrders(orders, Enumerable.Repeat("Id", 257)),
				Throws.ArgumentException
					.With.Property(nameof(ArgumentException.ParamName)).EqualTo("columns")
					.And.Message.Contains("more than 256 names"));

			Assert.That(
				() => SelectOrders(orders, [new string('a', 257)]),
				Throws.ArgumentException
					.With.Property(nameof(ArgumentException.ParamName)).EqualTo("columns")
					.And.Message.Contains("longer than 256 characters"));

			Assert.That(
				() => SelectOrders(orders, ["Info.a.b.c.d.e"]),
				Throws.ArgumentException
					.With.Property(nameof(ArgumentException.ParamName)).EqualTo("columns")
					.And.Message.Contains("more than 5 path segments"));

			// 256 names are within the limit.
			SelectOrders(orders, Enumerable.Repeat("Id", 256));
		}

		[Test]
		public void SelectColumnsInvalidProjection()
		{
			var orders = Array.Empty<ToolsLinqOrder>().AsQueryable();

			Assert.That(
				() => orders.SelectColumns(o => o.Id, ["Id"]),
				Throws.ArgumentException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("projection"));

			Assert.That(
				() => orders.SelectColumns(o => new PositionalOrderDto(o.Id, o.Code), null),
				Throws.ArgumentException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("projection"));

			Assert.That(
				() => orders.SelectColumns(o => new PositionalOrderDto(o.Id, o.Code) { Code = o.Code }, ["Code"]),
				Throws.ArgumentException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("projection"));
		}

		#endregion

		#region OrderByColumns

		[Test]
		public void OrderByColumnsPaging([DataSources] string context, [Values] bool descending)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var rows = SelectOrders(tables.Orders, ["Id", "Total"])
				.OrderByColumns(Order(("Total", descending)), d => d.Id)
				.Skip(2)
				.Take(4)
				.ToArray();

			var expected = ToolsLinqOrder.Data
				.Select(o => new { o.Id, Total = ExpectedTotal(o.Id) })
				.OrderBy(o => descending ? -o.Total : o.Total)
				.ThenBy(o => o.Id)
				.Skip(2)
				.Take(4)
				.Select(o => o.Id)
				.ToArray();

			rows.Select(r => r.Id).ToArray().ShouldBe(expected);
			rows.Select(r => r.Total).ToArray().ShouldBe(expected.Select(ExpectedTotal).ToArray());
		}

		[Test]
		public void OrderByColumnsSeveralKeys([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var rows = SelectOrders(tables.Orders, ["Id", "Info.Name"])
				.OrderByColumns(Order(("Info.Name", true), ("Id", true)), d => d.Id)
				.ToArray();

			var expected = ToolsLinqOrder.Data
				.OrderByDescending(o => ToolsLinqCustomer.Data.Single(c => c.Id == o.CustomerId).Name, StringComparer.Ordinal)
				.ThenByDescending(o => o.Id)
				.Select(o => o.Id)
				.ToArray();

			rows.Select(r => r.Id).ToArray().ShouldBe(expected);
		}

		[Test]
		public void OrderByColumnsEmptyOrder([DataSources] string context, [Values] bool nullOrder)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var rows = tables.Orders
				.Select(o => new { o.Id, o.Code })
				.OrderByColumns(nullOrder ? null : [], d => -d.Id)
				.ToArray();

			rows.Select(r => r.Id).ToArray().ShouldBe(Enumerable.Range(1, 10).Reverse().ToArray());
		}

		[Test]
		public void OrderByColumnsAnonymous([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var query = tables.Orders.SelectColumns(o => new { o.Id, o.Code, Customer = o.Customer!.Name }, ["Id", "Code"]);

			var rows = query.OrderByColumns(Order(("Code", true)), d => d.Id).ToArray();

			rows.Select(r => r.Id).ToArray().ShouldBe(Enumerable.Range(1, 10).Reverse().ToArray());

			// An anonymous member that was not selected is not a selected column.
			Assert.That(
				() => query.OrderByColumns(Order(("Customer", false)), d => d.Id),
				Throws.ArgumentException
					.With.Property(nameof(ArgumentException.ParamName)).EqualTo("order")
					.And.Message.Contains("order[0] is not a selected column"));
		}

		[Test]
		public void OrderByColumnsInvalidOrder()
		{
			var orders = Array.Empty<ToolsLinqOrder>().AsQueryable();
			var query  = SelectOrders(orders, ["Id", "Code", "Info"]);

			Assert.That(
				() => query.OrderByColumns(Order(("Id", false), ("Total", true)), d => d.Id),
				Throws.ArgumentException
					.With.Property(nameof(ArgumentException.ParamName)).EqualTo("order")
					.And.Message.Contains("order[1] is not a selected column")
					.And.Message.Not.Contains("Total"));

			Assert.That(
				() => query.OrderByColumns(Order(("Password", false)), d => d.Id),
				Throws.ArgumentException
					.With.Property(nameof(ArgumentException.ParamName)).EqualTo("order")
					.And.Message.Contains("order[0] is not a selected column"));

			Assert.That(
				() => query.OrderByColumns(Order(("Info", false)), d => d.Id),
				Throws.ArgumentException
					.With.Property(nameof(ArgumentException.ParamName)).EqualTo("order")
					.And.Message.Contains("order[0] is not a scalar column"));

			Assert.That(
				() => query.OrderByColumns(Order(("Code.Length", false)), d => d.Id),
				Throws.ArgumentException
					.With.Property(nameof(ArgumentException.ParamName)).EqualTo("order")
					.And.Message.Contains("order[0] is not a selected column"));

			Assert.That(
				() => query.OrderByColumns([null!], d => d.Id),
				Throws.ArgumentException
					.With.Property(nameof(ArgumentException.ParamName)).EqualTo("order")
					.And.Message.Contains("order[0] is null"));

			Assert.That(
				() => query.OrderByColumns([new OrderByColumn()], d => d.Id),
				Throws.ArgumentException
					.With.Property(nameof(ArgumentException.ParamName)).EqualTo("order")
					.And.Message.Contains("order[0] is null"));

			Assert.That(
				() => query.OrderByColumns(Enumerable.Repeat(new OrderByColumn { Name = "Id" }, 9), d => d.Id),
				Throws.ArgumentException
					.With.Property(nameof(ArgumentException.ParamName)).EqualTo("order")
					.And.Message.Contains("more than 8 items"));

			// The nested projection was selected whole, so its members are selected columns.
			query.OrderByColumns(Order(("Info.Secret", false)), d => d.Id);
			query.OrderByColumns(Enumerable.Repeat(new OrderByColumn { Name = "Id" }, 8), d => d.Id);
		}

		[Test]
		public void OrderByColumnsNotAfterSelect()
		{
			var orders = Array.Empty<ToolsLinqOrder>().AsQueryable();

			Assert.That(
				() => orders.OrderByColumns(Order(("Id", false)), o => o.Id),
				Throws.ArgumentException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("source"));

			Assert.That(
				() => SelectOrders(orders, ["Id"]).Where(d => d.Id > 0).OrderByColumns(null, d => d.Id),
				Throws.ArgumentException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("source"));

			Assert.That(
				() => orders.Select(o => o.Id).OrderByColumns(null, id => id),
				Throws.ArgumentException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("source"));
		}

		#endregion
	}
}
