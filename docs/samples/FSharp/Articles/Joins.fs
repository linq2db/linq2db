[<DocsSamples.Article("joins")>]
module DocsSamples.FSharp.Articles.Joins

open System
open System.Linq
open LinqToDB
open DocsSamples
open DocsSamples.FSharp

[<FSharpSample("inner")>]
let inner (db: ShopDb) : IQueryable =
    // <sample inner>
    let query =
        query {
            for p in db.Products do
            join c in db.Categories on (p.CategoryId = c.Id)
            select {| Category = c.Name
                      Product = p.Name |}
        }
    // </sample>

    query

[<FSharpSample("inner-method")>]
let innerMethod (db: ShopDb) : IQueryable =
    // <sample inner-method>
    let query =
        query {
            for i in db.OrderItems do
            for p in db.Products.InnerJoin(fun p -> p.Id = i.ProductId && p.Price > i.UnitPrice) do
            select {| OrderId = i.OrderId
                      Product = p.Name |}
        }
    // </sample>

    query

[<FSharpSample("composite-key")>]
let compositeKey (db: ShopDb) : IQueryable =
    // <sample composite-key>
    // order lines sold at the current price
    let query =
        query {
            for i in db.OrderItems do
            join p in db.Products on ((i.ProductId, i.UnitPrice) = (p.Id, p.Price))
            select {| OrderId = i.OrderId
                      Product = p.Name |}
        }
    // </sample>

    query

[<FSharpSample("left")>]
let left (db: ShopDb) : IQueryable =
    // <sample left>
    // every customer, with their orders if they have any
    let query =
        query {
            for c in db.Customers do
            for o in db.Orders.LeftJoin(fun o -> o.CustomerId = c.Id) do
            select {| Customer = c.Name
                      OrderId = Sql.ToNullable(o.Id) |}
        }
    // </sample>

    query

[<FSharpSample("left-linq")>]
let leftLinq (db: ShopDb) : IQueryable =
    // <sample left-linq>
    let query =
        query {
            for c in db.Customers do
            leftOuterJoin o in db.Orders on (c.Id = o.CustomerId) into orders
            for o in orders do
            select {| Customer = c.Name
                      OrderId = Sql.ToNullable(o.Id) |}
        }
    // </sample>

    query

[<FSharpSample("left-filter")>]
let leftFilter (db: ShopDb) : IQueryable =
    // <sample left-filter>
    // every customer, with their shipped orders if they have any
    let query =
        query {
            for c in db.Customers do
            for o in db.Orders.LeftJoin(fun o -> o.CustomerId = c.Id && o.Status = OrderStatus.Shipped) do
            select {| Customer = c.Name
                      OrderId = Sql.ToNullable(o.Id) |}
        }
    // </sample>

    query

[<FSharpSample("not-matched")>]
let notMatched (db: ShopDb) : IQueryable =
    // <sample not-matched>
    // customers without orders
    let query =
        query {
            for c in db.Customers do
            where (not (db.Orders.Any(fun o -> o.CustomerId = c.Id)))
            select c.Name
        }
    // </sample>

    query

[<FSharpSample("right")>]
let right (db: ShopDb) : IQueryable =
    // <sample right>
    // every product, with its stock if there is any
    let query =
        query {
            for s in db.Stock do
            for p in db.Products.RightJoin(fun p -> p.Id = s.ProductId) do
            select {| Product = p.Name
                      Quantity = Sql.ToNullable(s.Quantity) |}
        }
    // </sample>

    query

[<FSharpSample("full")>]
let full (db: ShopDb) : IQueryable =
    // <sample full>
    let query =
        query {
            for s in db.Stock do
            for i in db.OrderItems.FullJoin(fun i -> i.ProductId = s.ProductId) do
            select {| OrderItemId = Sql.ToNullable(i.Id)
                      StockOf = Sql.ToNullable(s.ProductId) |}
        }
    // </sample>

    query

[<FSharpSample("cross")>]
let cross (db: ShopDb) : IQueryable =
    // <sample cross>
    let query =
        query {
            for c in db.Customers do
            for p in db.Products do
            select {| Customer = c.Name
                      Product = p.Name |}
        }
    // </sample>

    query

[<FSharpSample("lateral")>]
let lateral (db: ShopDb) : IQueryable =
    // <sample lateral>
    // the two latest orders of every customer
    let query =
        query {
            for c in db.Customers do
            for o in db.Orders
                         .Where(fun o -> o.CustomerId = c.Id)
                         .OrderByDescending(fun o -> o.OrderedOn)
                         .Take(2) do
            select {| Customer = c.Name
                      Id = o.Id |}
        }
    // </sample>

    query
