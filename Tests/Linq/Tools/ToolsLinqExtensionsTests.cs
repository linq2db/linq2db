using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;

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
			[NotColumn]  public string? Hidden { get; set; }

			public string? Computed => Name + "x";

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

			[Association(ThisKey = nameof(OrderId), OtherKey = nameof(ToolsLinqOrder.Id), CanBeNull = false)]
			public ToolsLinqOrder Order { get; set; } = null!;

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

		public enum OrderKind
		{
			Small,
			Large,
		}

		class BaseOrderDto
		{
			public int     Id   { get; set; }
			public string? Name { get; set; }
		}

		sealed class DerivedOrderDto : BaseOrderDto
		{
			public string? Code { get; set; }
		}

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

			public ITable<ToolsLinqOrder>     Orders => _orders;
			public ITable<ToolsLinqOrderLine> Lines  => _lines;

			public void Dispose()
			{
				_lines.Dispose();
				_orders.Dispose();
				_customers.Dispose();
			}
		}

		static int ExpectedTotal(int orderId)
		{
			return ToolsLinqOrderLine.Data
				.Where(l => l.OrderId == orderId)
				.Sum(l => l.Qty * l.Price);
		}

		static readonly Expression<Func<ToolsLinqOrder,OrderDto>> OrderProjection = o => new OrderDto
		{
			Id       = o.Id,
			Code     = o.Code,
			Customer = o.Customer!.Name,
			Total    = o.Lines.Sum(l => l.Qty * l.Price),
			Info     = new CustomerInfo { Name = o.Customer!.Name, Secret = o.Customer!.Secret },
		};

		static IQueryable<OrderDto> SelectOrders(IQueryable<ToolsLinqOrder> orders, IEnumerable<string>? columns)
		{
			return orders.SelectColumns(OrderProjection, columns);
		}

		static IQueryable<OrderDto> SelectOrders(IQueryable<ToolsLinqOrder> orders, IEnumerable<string>? columns, IEqualityComparer<string> comparer)
		{
			return orders.SelectColumns(OrderProjection, columns, comparer);
		}

		static OrderByColumn[] Order(params (string Name, bool Descending)[] items)
		{
			return items
				.Select(i => new OrderByColumn { Name = i.Name, Descending = i.Descending })
				.ToArray();
		}

		[Test]
		public void WhereIf([DataSources] string context, [Values] bool condition)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var query = tables.Orders.WhereIf(condition, o => o.Id > 7);

			var sql = query
				.ToSqlQuery()
				.Sql;

			if (condition)
				sql.ShouldContain("WHERE", Case.Insensitive);
			else
				sql.ShouldNotContain("WHERE", Case.Insensitive);

			query
				.Select(o => o.Id)
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe(condition ? [8, 9, 10] : Enumerable.Range(1, 10).ToArray());
		}

		[Test]
		public void WhereIfFalseLeavesSourceUnchanged()
		{
			var source = Array
				.Empty<int>()
				.AsQueryable();

			source
				.WhereIf(false, i => i > 0)
				.ShouldBeSameAs(source);
		}

		[Test]
		public void SelectColumnsClass([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var query = SelectOrders(tables.Orders, ["Code", "Id"]);
			var sql   = query.ToSqlQuery().Sql;

			sql.ShouldNotContain(nameof(ToolsLinqCustomer),  Case.Insensitive);
			sql.ShouldNotContain(nameof(ToolsLinqOrderLine), Case.Insensitive);

			var rows = query
				.OrderBy(d => d.Id)
				.ToArray();

			rows.Length.ShouldBe(10);
			rows[2].Id.ShouldBe(3);
			rows[2].Code.ShouldBe("N03");
			rows[2].Customer.ShouldBeNull();
			rows[2].Total.ShouldBe(0);
			rows[2].Info.ShouldBeNull();
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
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
		[ThrowsRequiresCorrelatedSubquery]
		public void SelectColumnsSubqueryMember([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var query = SelectOrders(tables.Orders, ["Id", "Total"]);

			query
				.ToSqlQuery()
				.Sql
				.ShouldNotContain(nameof(ToolsLinqCustomer), Case.Insensitive);

			var row = query.Single(d => d.Id == 5);

			row.Total.ShouldBe(ExpectedTotal(5));
			row.Code.ShouldBeNull();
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
				["Id", "Info"]);

			var sql = query.ToSqlQuery().Sql;

			sql.ShouldNotContain(nameof(ToolsLinqOrderLine), Case.Insensitive);
			sql.ShouldNotContain(nameof(ToolsLinqOrder.Code), Case.Insensitive);

			var row = query.Single(d => d.Id == 2);

			row.Code.ShouldBeNull();
			row.Customer.ShouldBeNull();
			row.Total.ShouldBe(0);
			row.Info.Name.ShouldBe("Gamma");
			row.Info.Secret.ShouldBe("s3");
		}

		[Test]
		public void SelectColumnsAnonymousDefaults([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var query = tables.Orders.SelectColumns(
				o => new
				{
					o.Id,
					NullableId   = (int?)o.CustomerId,
					LongId       = (long)o.Id,
					Kind         = o.Id > 5 ? OrderKind.Large : OrderKind.Small,
					NullableKind = (OrderKind?)OrderKind.Large,
					Entity       = o.Customer,
					Info         = new { o.Customer!.Name, o.Customer!.Secret },
					HasCode      = o.Code != null,
				},
				["Id"]);

			query
				.ToSqlQuery()
				.Sql
				.ShouldNotContain(nameof(ToolsLinqCustomer), Case.Insensitive);

			AssertQuery(query);

			var row = query.Single(d => d.Id == 7);

			row.NullableId.ShouldBeNull();
			row.LongId.ShouldBe(0L);
			row.Kind.ShouldBe(OrderKind.Small);
			row.NullableKind.ShouldBeNull();
			row.Entity.ShouldBeNull();
			row.Info.ShouldBeNull();
			row.HasCode.ShouldBeFalse();
		}

		// SQLite only: the selection of columns does not depend on the provider, and the test reads the SQL of a direct connection.
		[Test]
		public void SelectColumnsCollectionMember([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool selectLines)
		{
			using var db     = GetDataConnection(context);
			using var tables = new Tables(db);

			var query = tables.Orders.SelectColumns(
				o => new
				{
					o.Id,
					Lines = o.Lines
						.Select(l => l.Qty)
						.ToList(),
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

		// SQLite only: query cache behavior does not depend on the provider.
		[Test, QueryCacheTest]
		public void SelectColumnsQueryCache([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var query = SelectOrders(tables.Orders, ["Id", "Code"])
				.Where(d => d.Id == 1);

			query.ToArray();

			var missCount = query.GetCacheMissCount();

			// The same set of names in another order, with a duplicate, has the same query shape.
			SelectOrders(tables.Orders, ["Code", "Id", "Code"])
				.Where(d => d.Id == 1)
				.ToArray();

			query
				.GetCacheMissCount()
				.ShouldBe(missCount);

			SelectOrders(tables.Orders, ["Id", "Total"])
				.Where(d => d.Id == 1)
				.ToArray();

			query
				.GetCacheMissCount()
				.ShouldBe(missCount + 1);
		}

		[Test]
		public void SelectColumnsInvalidColumns()
		{
			var orders = Array
				.Empty<ToolsLinqOrder>()
				.AsQueryable();

			Assert.That(
				() => SelectOrders(orders, ["Id", "Password"]),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("columns")
					.And.Message.Contains("columns[1] is not a member of the projection")
					.And.Message.Not.Contains("Password"));

			// A name with a dot is not a path: it matches no member.
			Assert.That(
				() => SelectOrders(orders, ["Id", "Info.Name"]),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("columns")
					.And.Message.Contains("columns[1] is not a member of the projection"));

			Assert.That(
				() => SelectOrders(orders, ["Customer.Length"]),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("columns")
					.And.Message.Contains("columns[0] is not a member of the projection"));

			Assert.That(
				() => SelectOrders(orders, ["Id", null!]),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("columns")
					.And.Message.Contains("columns[1] is null"));

			Assert.That(
				() => SelectOrders(orders, Enumerable.Repeat("Id", 257)),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("columns")
					.And.Message.Contains("more than 256 names"));

			Assert.That(
				() => SelectOrders(orders, [new string('a', 257)]),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("columns")
					.And.Message.Contains("longer than 256 characters"));

			Assert.That(
				() => SelectOrders(orders, ["Id", ""]),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("columns")
					.And.Message.Contains("columns[1] is not a member of the projection"));

			Assert.That(
				() => SelectOrders(orders, ["Info."]),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("columns")
					.And.Message.Contains("columns[0] is not a member of the projection"));

			// Names are matched case-sensitively.
			Assert.That(
				() => SelectOrders(orders, ["id"]),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("columns")
					.And.Message.Contains("columns[0] is not a member of the projection"));

			// 256 names are within the limit.
			SelectOrders(orders, Enumerable.Repeat("Id", 256));
		}

		[Test]
		public void SelectColumnsLimitWhileReading()
		{
			var orders = Array
				.Empty<ToolsLinqOrder>()
				.AsQueryable();

			// The names are read up to the limit only, so an endless sequence fails instead of being materialised.
			Assert.That(
				() => SelectOrders(orders, Endless()),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("columns")
					.And.Message.Contains("more than 256 names"));

			static IEnumerable<string> Endless()
			{
				while (true)
					yield return "Id";
			}
		}

		[Test]
		public void SelectColumnsInvalidProjection()
		{
			var orders = Array
				.Empty<ToolsLinqOrder>()
				.AsQueryable();

			Assert.That(
				() => orders.SelectColumns(o => o.Id, ["Id"]),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("projection"));

			Assert.That(
				() => orders.SelectColumns(o => new PositionalOrderDto(o.Id, o.Code), ["Id"]),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("projection"));

			Assert.That(
				() => orders.SelectColumns(o => new PositionalOrderDto(o.Id, o.Code) { Code = o.Code }, ["Code"]),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("projection"));
		}

		[Test]
		public void SelectColumnsNoColumnsAnyProjection([Values] bool nullColumns)
		{
			var orders  = ToolsLinqOrder.Data.AsQueryable();
			var columns = nullColumns ? null : Array.Empty<string>();

			// Without columns the projection is used as it is, so its form is not checked.
			orders
				.SelectColumns(o => o.Id, columns)
				.ToArray()
				.ShouldBe(Enumerable.Range(1, 10).ToArray());

			var positional = orders
				.SelectColumns(o => new PositionalOrderDto(o.Id, o.Code), columns)
				.ToArray();

			positional[2]
				.ShouldBe(new PositionalOrderDto(3, "N03"));
		}

		const string AccessTopTotalIssue = "Access (Jet and ACE) returns NULL for a correlated SUM read from a derived table under SELECT TOP; reproduced with plain Select/OrderBy/Take, without these extensions.";

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		[ActiveIssue(Configuration = TestProvName.AllNativeAccess, Details = AccessTopTotalIssue, ErrorType = typeof(ShouldAssertException), ErrorMessage = "[0, 0, 0, 0]{0}should be")]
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

			rows
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe(expected);
			rows
				.Select(r => r.Total)
				.ToArray()
				.ShouldBe(expected.Select(ExpectedTotal).ToArray());
		}

		[Test]
		public void OrderByColumnsSeveralKeys([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var rows = SelectOrders(tables.Orders, ["Id", "Customer"])
				.OrderByColumns(Order(("Customer", true), ("Id", true)), d => d.Id)
				.ToArray();

			var expected = ToolsLinqOrder.Data
				.OrderByDescending(o => ToolsLinqCustomer.Data.Single(c => c.Id == o.CustomerId).Name, StringComparer.Ordinal)
				.ThenByDescending(o => o.Id)
				.Select(o => o.Id)
				.ToArray();

			rows
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe(expected);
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

			rows
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe(Enumerable.Range(1, 10).Reverse().ToArray());
		}

		[Test]
		public void OrderByColumnsAnonymous([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var query = tables.Orders.SelectColumns(o => new { o.Id, o.Code, Customer = o.Customer!.Name }, ["Id", "Code"]);

			var paged = query
				.OrderByColumns(Order(("Code", true)), d => d.Id)
				.Skip(2)
				.Take(4);

			var rows = AssertQuery(paged);

			rows
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([8, 7, 6, 5]);

			// An anonymous member that was not selected is not a selected column.
			Assert.That(
				() => query.OrderByColumns(Order(("Customer", false)), d => d.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] is not a selected column"));
		}

		[Test]
		public void OrderByColumnsInvalidOrder()
		{
			var orders = Array
				.Empty<ToolsLinqOrder>()
				.AsQueryable();
			var query  = SelectOrders(orders, ["Id", "Code", "Info"]);

			Assert.That(
				() => query.OrderByColumns(Order(("Id", false), ("Total", true)), d => d.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[1] is not a selected column")
					.And.Message.Not.Contains("Total"));

			Assert.That(
				() => query.OrderByColumns(Order(("Password", false)), d => d.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] is not a selected column"));

			Assert.That(
				() => query.OrderByColumns(Order(("Info", false)), d => d.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] is not a scalar column"));

			Assert.That(
				() => query.OrderByColumns(Order(("Code.Length", false)), d => d.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] segment 2 follows the scalar column Code"));

			Assert.That(
				() => query.OrderByColumns([null!], d => d.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] is null"));

			Assert.That(
				() => query.OrderByColumns([new OrderByColumn()], d => d.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] is null"));

			Assert.That(
				() => query.OrderByColumns(Enumerable.Repeat(new OrderByColumn { Name = "Id" }, 9), d => d.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("more than 8 items"));

			Assert.That(
				() => query.OrderByColumns(Order(("id", false)), d => d.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] is not a selected column"));

			Assert.That(
				() => query.OrderByColumns(Order(("", false)), d => d.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] is not a selected column"));

			Assert.That(
				() => query.OrderByColumns(Order(("Id.", false)), d => d.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] segment 2 follows the scalar column Id"));

			Assert.That(
				() => query.OrderByColumns(Order((new string('a', 257), false)), d => d.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("longer than 256 characters"));

			// A path into a selected member reaches only what the projection assigns it.
			query.OrderByColumns(Order(("Info.Secret", false)), d => d.Id);

			query.OrderByColumns(Enumerable.Repeat(new OrderByColumn { Name = "Id" }, 8), d => d.Id);
		}

		[Test]
		public void OrderByColumnsBaseTypedProjection([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			// The projection is typed as a base class; Code is a member of the derived class only.
			var rows = tables.Orders
				.SelectColumns<ToolsLinqOrder,BaseOrderDto>(o => new DerivedOrderDto { Id = o.Id, Name = o.Code, Code = o.Code }, ["Id", "Code"])
				.OrderByColumns(Order(("Code", true)), d => d.Id)
				.Skip(2)
				.Take(4)
				.ToArray();

			rows
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([8, 7, 6, 5]);
			rows.ShouldAllBe(r => r.Name == null);
			rows
				.Cast<DerivedOrderDto>()
				.Select(r => r.Code)
				.ToArray()
				.ShouldBe(["N08", "N07", "N06", "N05"]);
		}

		[Test]
		public void OrderByColumnsPagingSql([Values(ProviderName.SqlServer2005, ProviderName.SqlServer2008, ProviderName.Oracle11Managed)] string provider)
		{
			// Dialects that page with ROW_NUMBER or ROWNUM; the SQL is built without a connection.
			using var db = new DataConnection(new DataOptions()
				.UseConnectionString(provider, provider == ProviderName.Oracle11Managed ? "Data Source=none" : "Server=none"));

			var sql = SelectOrders(db.GetTable<ToolsLinqOrder>(), ["Id", "Total"])
				.OrderByColumns(Order(("Total", true)), d => d.Id)
				.Skip(2)
				.Take(4)
				.ToSqlQuery()
				.Sql;

			// The outermost ORDER BY keeps every sort key, so rows inside the page stay in order.
			var outerOrder = sql.Substring(sql.LastIndexOf("ORDER BY", StringComparison.Ordinal));

			outerOrder.ShouldContain("Total", Case.Insensitive);
			outerOrder.ShouldContain("DESC",  Case.Insensitive);
			outerOrder.ShouldContain("Id",    Case.Insensitive);
		}

		// SQLite only: query cache behavior does not depend on the provider.
		[Test, QueryCacheTest]
		public void OrderByColumnsQueryCache([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			IQueryable<OrderDto> Query(string column, bool descending)
			{
				return SelectOrders(tables.Orders, ["Id", "Code", "Total"])
					.OrderByColumns(Order((column, descending)), d => d.Id)
					.Skip(1)
					.Take(3);
			}

			var query = Query("Code", false);

			query.ToArray();

			var missCount = query.GetCacheMissCount();

			Query("Code", false)
				.ToArray();

			query
				.GetCacheMissCount()
				.ShouldBe(missCount);

			// Another column or another direction is another query.
			Query("Total", false)
				.ToArray();

			query
				.GetCacheMissCount()
				.ShouldBe(missCount + 1);

			Query("Code", true)
				.ToArray();

			query
				.GetCacheMissCount()
				.ShouldBe(missCount + 2);

			Query("Total", false)
				.ToArray();
			Query("Code", true)
				.ToArray();

			query
				.GetCacheMissCount()
				.ShouldBe(missCount + 2);
		}

		[Test]
		public void OrderByColumnsNotAfterSelect()
		{
			var orders = Array
				.Empty<ToolsLinqOrder>()
				.AsQueryable();

			Assert.That(
				() => orders.OrderByColumns(Order(("Id", false)), o => o.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("source"));

			Assert.That(
				() => SelectOrders(orders, ["Id"])
					.Where(d => d.Id > 0)
					.OrderByColumns(null, d => d.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("source"));

			Assert.That(
				() => orders
					.Select(o => o.Id)
					.OrderByColumns(null, id => id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("source"));
		}

		/// <summary>
		/// Matches snake_case names with PascalCase member names: ignores case and underscores.
		/// </summary>
		sealed class SnakeCaseComparer : IEqualityComparer<string>
		{
			public bool Equals(string? x, string? y)
			{
				return StringComparer.OrdinalIgnoreCase.Equals(RemoveUnderscores(x), RemoveUnderscores(y));
			}

			public int GetHashCode(string obj)
			{
				return StringComparer.OrdinalIgnoreCase.GetHashCode(RemoveUnderscores(obj)!);
			}

			static string? RemoveUnderscores(string? name)
			{
				return name == null ? null : string.Concat(name.Where(c => c != '_'));
			}
		}

		[Test]
		public void SelectColumnsIgnoreCase([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var query = SelectOrders(tables.Orders, ["code", "ID", "CUSTOMER"], StringComparer.OrdinalIgnoreCase);
			var sql   = query.ToSqlQuery().Sql;

			sql.ShouldNotContain(nameof(ToolsLinqOrderLine), Case.Insensitive);
			sql.ShouldNotContain(nameof(ToolsLinqCustomer.Secret), Case.Insensitive);

			var rows = query
				.OrderBy(d => d.Id)
				.ToArray();

			rows.Length.ShouldBe(10);
			rows[2].Id.ShouldBe(3);
			rows[2].Code.ShouldBe("N03");
			rows[2].Customer.ShouldBe("Alpha");
			rows[2].Total.ShouldBe(0);
			rows[2].Info.ShouldBeNull();
		}

		// SQLite only: name comparison is independent of the provider.
		[Test]
		public void SelectColumnsOrdinalComparerSameAsDefault([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var expected = SelectOrders(tables.Orders, ["Code", "Id"])
				.ToSqlQuery()
				.Sql;

			SelectOrders(tables.Orders, ["Code", "Id"], StringComparer.Ordinal)
				.ToSqlQuery()
				.Sql
				.ShouldBe(expected);

			// Ignore-case names resolve to the same members and give the same SQL.
			SelectOrders(tables.Orders, ["code", "ID"], StringComparer.OrdinalIgnoreCase)
				.ToSqlQuery()
				.Sql
				.ShouldBe(expected);

			// Any equality comparer, not only a StringComparer.
			SelectOrders(tables.Orders, ["co_de", "i_d"], new SnakeCaseComparer())
				.ToSqlQuery()
				.Sql
				.ShouldBe(expected);

			Assert.That(
				() => SelectOrders(tables.Orders, ["code"], StringComparer.Ordinal),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("columns")
					.And.Message.Contains("columns[0] is not a member of the projection"));
		}

		[Test]
		public void SelectColumnsCultureComparer()
		{
			var orders  = ToolsLinqOrder.Data.AsQueryable();
			var turkish = StringComparer.Create(new CultureInfo("tr-TR"), true);

			// In Turkish, the lower case of I is dotless ı, and i is the lower case of İ: "id" does not match "Id".
			Assert.That(
				() => orders.SelectColumns(o => new { o.Id, o.Code }, ["id"], turkish),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("columns")
					.And.Message.Contains("columns[0] is not a member of the projection"));

			var rows = orders
				.SelectColumns(o => new { o.Id, o.Code }, ["ıd"], turkish)
				.ToArray();

			rows[2].Id.ShouldBe(3);
			rows[2].Code.ShouldBeNull();

			// The same name under an invariant comparison does match.
			orders
				.SelectColumns(o => new { o.Id, o.Code }, ["id"], StringComparer.OrdinalIgnoreCase)
				.ToArray()[2]
				.Id
				.ShouldBe(3);
		}

		[Test]
		public void SelectColumnsAmbiguousName()
		{
			var orders = Array
				.Empty<ToolsLinqOrder>()
				.AsQueryable();

			Assert.That(
				() => orders.SelectColumns(o => new { o.Id, Code = o.Code, code = o.Code + "x" }, ["Id", "CODE"], StringComparer.OrdinalIgnoreCase),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("columns")
					.And.Message.Contains("columns[1] matches several members: Code, code"));

			// A name that is exact under the comparer still needs a single match.
			Assert.That(
				() => orders.SelectColumns(o => new { o.Id, Code = o.Code, code = o.Code + "x" }, ["Code"], StringComparer.OrdinalIgnoreCase),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("columns")
					.And.Message.Contains("columns[0] matches several members"));

			// Under the ordinal comparer the names are distinct.
			orders.SelectColumns(o => new { o.Id, Code = o.Code, code = o.Code + "x" }, ["code"], StringComparer.Ordinal);

			// Unknown names keep their own error.
			Assert.That(
				() => SelectOrders(orders, ["Password"], StringComparer.OrdinalIgnoreCase),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("columns")
					.And.Message.Contains("columns[0] is not a member of the projection"));

			Assert.That(
				() => orders.SelectColumns(o => new { o.Id }, ["Id"], null!),
				Throws.ArgumentNullException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("comparer"));
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		[ActiveIssue(Configuration = TestProvName.AllNativeAccess, Details = AccessTopTotalIssue, ErrorType = typeof(ShouldAssertException), ErrorMessage = "[0, 0, 0, 0]{0}should be")]
		public void OrderByColumnsIgnoreCase([DataSources] string context, [Values] bool descending)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var comparer = StringComparer.OrdinalIgnoreCase;

			var rows = SelectOrders(tables.Orders, ["id", "TOTAL", "customer"], comparer)
				.OrderByColumns(Order(("total", descending)), d => d.Id, comparer)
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

			rows
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe(expected);

			var byName = SelectOrders(tables.Orders, ["ID", "Customer"], comparer)
				.OrderByColumns(Order(("CUSTOMER", true), ("iD", true)), d => d.Id, comparer)
				.ToArray();

			var expectedByName = ToolsLinqOrder.Data
				.OrderByDescending(o => ToolsLinqCustomer.Data.Single(c => c.Id == o.CustomerId).Name, StringComparer.Ordinal)
				.ThenByDescending(o => o.Id)
				.Select(o => o.Id)
				.ToArray();

			byName
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe(expectedByName);

			// Last: on Access this is the assertion the active issue expects to fail.
			rows
				.Select(r => r.Total)
				.ToArray()
				.ShouldBe(expected.Select(ExpectedTotal).ToArray());
		}

		[Test]
		public void OrderByColumnsComparerUsesSelectedMembers()
		{
			var orders = Array
				.Empty<ToolsLinqOrder>()
				.AsQueryable();

			// The ordinal overload does not match another case.
			Assert.That(
				() => SelectOrders(orders, ["Id", "Total"])
					.OrderByColumns(Order(("total", false)), d => d.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] is not a selected column"));

			// A column that is not selected stays unsortable under any comparer.
			Assert.That(
				() => SelectOrders(orders, ["Id", "Total"], StringComparer.OrdinalIgnoreCase)
					.OrderByColumns(Order(("code", false)), d => d.Id, StringComparer.OrdinalIgnoreCase),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] is not a selected column"));

			// Both members selected: the name is ambiguous.
			var both = orders.Select(o => new { o.Id, Code = o.Code, code = o.Code + "x" });

			Assert.That(
				() => both.OrderByColumns(Order(("Id", false), ("CODE", false)), d => d.Id, StringComparer.OrdinalIgnoreCase),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[1] matches several members: Code, code"));

			// Only one of them selected: the selected set is what the name is matched against, so it is not ambiguous.
			var one = orders.SelectColumns(o => new { o.Id, Code = o.Code, code = o.Code + "x" }, ["Id", "Code"]);

			one.OrderByColumns(Order(("CODE", false)), d => d.Id, StringComparer.OrdinalIgnoreCase);

			Assert.That(
				() => one.OrderByColumns(Order(("Id", false)), d => d.Id, null!),
				Throws.ArgumentNullException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("comparer"));
		}

		[Test]
		public void OrderByColumnsKeyFromMember()
		{
			var orders   = ToolsLinqOrder.Data.AsQueryable();
			var comparer = new SnakeCaseComparer();

			// "co_de" is no member name in any case, so the key cannot be built from the requested text.
			var query = SelectOrders(orders, ["i_d", "co_de"], comparer)
				.OrderByColumns(Order(("co_de", true)), d => d.Id, comparer);

			var thenBy  = (MethodCallExpression)query.Expression;
			var orderBy = (MethodCallExpression)thenBy.Arguments[0];
			var key     = (LambdaExpression)((UnaryExpression)orderBy.Arguments[1]).Operand;

			orderBy.Method.Name.ShouldBe(nameof(Queryable.OrderByDescending));
			((MemberExpression)key.Body)
				.Member
				.Name
				.ShouldBe(nameof(OrderDto.Code));

			query
				.Select(d => d.Id)
				.ToArray()
				.ShouldBe(Enumerable.Range(1, 10).Reverse().ToArray());
		}

		static string? CustomerName(int orderId)
		{
			var customerId = ToolsLinqOrder.Data
				.Single(o => o.Id == orderId)
				.CustomerId;

			return ToolsLinqCustomer.Data
				.Single(c => c.Id == customerId)
				.Name;
		}

		[Test]
		public void OrderByColumnsPath([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			// Customer is not selected: the sort alone joins it.
			var query = tables.Lines
				.Select(l => new { l.Id, l.Qty, l.Order })
				.OrderByColumns(Order(("Order.Customer.Name", false)), r => r.Id);

			var rows = query.ToArray();

			var expected = ToolsLinqOrderLine.Data
				.OrderBy(l => CustomerName(l.OrderId), StringComparer.Ordinal)
				.ThenBy(l => l.Id)
				.Select(l => l.Id)
				.ToArray();

			rows
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe(expected);

			// Order is a required association, Customer a nullable one.
			var sql = query
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("INNER JOIN");
			sql.ShouldContain("LEFT JOIN");
		}

		[Test]
		public void OrderByColumnsPathDescending([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var rows = tables.Lines
				.Select(l => new { l.Id, l.Qty, l.Order })
				.OrderByColumns(Order(("Order.Code", true), ("Qty", false)), r => r.Id)
				.ToArray();

			var expected = ToolsLinqOrderLine.Data
				.OrderByDescending(l => ToolsLinqOrder.Data.Single(o => o.Id == l.OrderId).Code, StringComparer.Ordinal)
				.ThenBy(l => l.Qty)
				.ThenBy(l => l.Id)
				.Select(l => l.Id)
				.ToArray();

			rows
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe(expected);
		}

		[Test]
		public void OrderByColumnsPathIgnoreCase([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var rows = tables.Lines
				.Select(l => new { l.Id, l.Qty, l.Order })
				.OrderByColumns(Order(("order.CUSTOMER.name", true)), r => r.Id, StringComparer.OrdinalIgnoreCase)
				.ToArray();

			var expected = ToolsLinqOrderLine.Data
				.OrderByDescending(l => CustomerName(l.OrderId), StringComparer.Ordinal)
				.ThenBy(l => l.Id)
				.Select(l => l.Id)
				.ToArray();

			rows
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe(expected);

			// The ordinal overload does not match another case in a later segment.
			var query = Array
				.Empty<ToolsLinqOrderLine>()
				.AsQueryable()
				.Select(l => new { l.Id, l.Order });

			Assert.That(
				() => query.OrderByColumns(Order(("Order.customer.Name", false)), r => r.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] segment 2 is not a column, association or assigned member of Order"));

			// A segment that matches several members under the comparer is an error.
			var twins = Array
				.Empty<ToolsLinqOrder>()
				.AsQueryable()
				.Select(o => new { o.Id, Twins = new { Code = o.Code, code = o.Code } });

			Assert.That(
				() => twins.OrderByColumns(Order(("Twins.CODE", false)), r => r.Id, StringComparer.OrdinalIgnoreCase),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] segment 2 matches several members of Twins: Code, code"));
		}

		[Test]
		public void OrderByColumnsPathThroughCollection()
		{
			var lines = Array
				.Empty<ToolsLinqOrderLine>()
				.AsQueryable()
				.Select(l => new { l.Id, l.Order });

			Assert.That(
				() => lines.OrderByColumns(Order(("Order.Lines.Qty", false)), r => r.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] reaches the collection Order.Lines: cannot order by a collection"));

			Assert.That(
				() => lines.OrderByColumns(Order(("Order.Lines", false)), r => r.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("cannot order by a collection"));

			var orders = Array
				.Empty<ToolsLinqOrder>()
				.AsQueryable()
				.Select(o => new { o.Id, o.Lines });

			Assert.That(
				() => orders.OrderByColumns(Order(("Lines.Count", false)), r => r.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] reaches the collection Lines: cannot order by a collection"));
		}

		[Test]
		public void OrderByColumnsPathUnknownSegment()
		{
			var lines = Array
				.Empty<ToolsLinqOrderLine>()
				.AsQueryable()
				.Select(l => new { l.Id, l.Order });

			Assert.That(
				() => lines.OrderByColumns(Order(("Order.Customer.Password", false)), r => r.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] segment 3 is not a column, association or assigned member of Order.Customer")
					.And.Message.Not.Contains("Password"));

			Assert.That(
				() => lines.OrderByColumns(Order(("Order..Code", false)), r => r.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] segment 2 is not a column, association or assigned member of Order"));

			Assert.That(
				() => lines.OrderByColumns(Order(("Missing.Customer.Name", false)), r => r.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] is not a selected column"));

			Assert.That(
				() => lines.OrderByColumns(Order(("Order.Customer", false)), r => r.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] is not a scalar column: Order.Customer"));

			Assert.That(
				() => lines.OrderByColumns(Order(("Order.Customer.Name.Length.X", false)), r => r.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] has more than 4 path segments"));
		}

		[Test]
		public void OrderByColumnsPathUnmappedMember()
		{
			var lines = Array
				.Empty<ToolsLinqOrderLine>()
				.AsQueryable()
				.Select(l => new { l.Id, l.Order });

			// Members linq2db cannot translate fail validation, not the query.
			Assert.That(
				() => lines.OrderByColumns(Order(("Order.Customer.Hidden", false)), r => r.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] segment 3 is not a column, association or assigned member of Order.Customer"));

			Assert.That(
				() => lines.OrderByColumns(Order(("Order.Customer.Computed", false)), r => r.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] segment 3 is not a column, association or assigned member of Order.Customer"));

			// A nested initializer offers only the members it assigns.
			var orders = Array
				.Empty<ToolsLinqOrder>()
				.AsQueryable()
				.Select(o => new OrderDto { Id = o.Id, Info = new CustomerInfo { Name = o.Customer!.Name } });

			Assert.That(
				() => orders.OrderByColumns(Order(("Info.Secret", false)), r => r.Id),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] segment 2 is not a column, association or assigned member of Info"));

			orders.OrderByColumns(Order(("Info.Name", false)), r => r.Id);
		}

		[Test]
		public void OrderByColumnsPathNullAssociation([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			// An order whose customer does not exist: the LEFT JOIN keeps it, with a NULL sort key.
			tables.Orders.Insert(() => new ToolsLinqOrder { Id = 11, CustomerId = 99, Code = "N11" });

			var rows = tables.Orders
				.Select(o => new { o.Id, Order = o })
				.OrderByColumns(Order(("Order.Customer.Name", false)), r => r.Id)
				.Select(r => r.Id)
				.ToArray();

			// The same order as a hand-written sort by the nullable column: NULL goes where the provider sorts NULLs.
			var expected = tables.Orders
				.OrderBy(o => o.Customer!.Name)
				.ThenBy(o => o.Id)
				.Select(o => o.Id)
				.ToArray();

			rows.ShouldContain(11);
			rows.ShouldBe(expected);

			var nullAt = Array.IndexOf(rows, 11);

			nullAt.ShouldBeOneOf(0, rows.Length - 1);
		}

		[Test]
		public void OrderByColumnsPathsOff()
		{
			var lines = Array
				.Empty<ToolsLinqOrderLine>()
				.AsQueryable()
				.Select(l => new { l.Id, l.Order });

			Assert.That(
				() => lines.OrderByColumns(Order(("Order.Customer.Name", false)), r => r.Id, allowPaths: false),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] is not a selected column"));

			Assert.That(
				() => lines.OrderByColumns(Order(("order.customer.name", false)), r => r.Id, StringComparer.OrdinalIgnoreCase, allowPaths: false),
				Throws.ArgumentException
					.With
					.Property(nameof(ArgumentException.ParamName))
					.EqualTo("order")
					.And.Message.Contains("order[0] is not a selected column"));

			// Plain names still work.
			lines.OrderByColumns(Order(("Id", true)), r => r.Id, allowPaths: false);
		}

		// SQLite only: query cache behavior does not depend on the provider.
		[Test, QueryCacheTest]
		public void ComparerQueryCache([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db     = GetDataContext(context);
			using var tables = new Tables(db);

			var comparer = StringComparer.OrdinalIgnoreCase;

			// A shape no other test uses: the query cache is shared, and the other cache tests count their own misses.
			var query = SelectOrders(tables.Orders, ["Id", "Code", "Customer"])
				.OrderByColumns(Order(("Customer", true)), d => d.Id)
				.Take(3);

			query.ToArray();

			var missCount = query.GetCacheMissCount();

			// Names that differ only in case resolve to the same members, so the query is the same.
			SelectOrders(tables.Orders, ["id", "CODE", "customer"], comparer)
				.OrderByColumns(Order(("CUSTOMER", true)), d => d.Id, comparer)
				.Take(3)
				.ToArray();

			query
				.GetCacheMissCount()
				.ShouldBe(missCount);
		}
	}
}
