[<DocsSamples.Article("eager-loading")>]
module DocsSamples.FSharp.Articles.EagerLoading

open System
open System.Linq
open LinqToDB
open DocsSamples
open DocsSamples.FSharp

[<FSharpSample("projection")>]
let projection (db: ShopDb) : IQueryable =
    // <sample projection>
    let query =
        query {
            for c in db.Customers do
            select {| Customer = c.Name
                      Orders =
                          c.Orders
                              .Where(fun o -> o.Status = OrderStatus.Shipped)
                              .OrderBy(fun o -> o.OrderedOn)
                              .Select(fun o -> {| Id = o.Id
                                                  OrderedOn = o.OrderedOn |})
                              .ToList() |}
        }
    // </sample>

    query

[<FSharpSample("union")>]
let union (db: ShopDb) : IQueryable =
    // <sample union>
    let query =
        (query {
            for p in db.Products do
            select {| Name = p.Name
                      OrderIds =
                          p.OrderItems
                              .Select(fun i -> i.OrderId)
                              .ToList()
                      Similar =
                          db.Products
                              .Where(fun s -> s.CategoryId = p.CategoryId)
                              .Select(fun s -> s.Name)
                              .ToList() |}
        })
            .WithUnionLoadStrategy()
    // </sample>

    query
