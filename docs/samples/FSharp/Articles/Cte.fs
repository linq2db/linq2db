[<DocsSamples.Article("cte")>]
module DocsSamples.FSharp.Articles.Cte

open System
open System.Linq
open LinqToDB
open DocsSamples
open DocsSamples.FSharp

[<FSharpSample("simple")>]
let simple (db: ShopDb) : IQueryable =
    // <sample simple>
    let totals =
        (query {
            for i in db.OrderItems do
            groupBy i.ProductId into g
            select {| ProductId = g.Key
                      Sold = g.Sum(fun i -> i.Quantity) |}
        })
            .AsCte("Totals")

    // products sold more often than the average one
    let query =
        query {
            for t in totals do
            join p in db.Products on (t.ProductId = p.Id)
            where (float t.Sold > totals.Average(fun x -> x.Sold))
            select {| Product = p.Name
                      Sold = t.Sold |}
        }
    // </sample>

    query

[<FSharpSample("chained")>]
let chained (db: ShopDb) : IQueryable =
    // <sample chained>
    let shipped =
        (query {
            for o in db.Orders do
            where (o.Status = OrderStatus.Shipped)
            select {| CustomerId = o.CustomerId
                      Id = o.Id |}
        })
            .AsCte("Shipped")

    let perCustomer =
        (query {
            for o in shipped do
            groupBy o.CustomerId into g
            select {| CustomerId = g.Key
                      Orders = g.Count() |}
        })
            .AsCte("PerCustomer")

    let query =
        query {
            for c in db.Customers do
            join s in perCustomer on (c.Id = s.CustomerId)
            select {| Customer = c.Name
                      Orders = s.Orders |}
        }
    // </sample>

    query

// <sample recursive>
type CategoryLevel =
    { Id: int
      Name: string
      Level: int }
// </sample>

[<FSharpSample("recursive")>]
let recursive (db: ShopDb) : IQueryable =
    // <sample recursive>
    let tree =
        db.GetCte<CategoryLevel>("Tree", fun tree ->
            // the top categories
            (query {
                for c in db.Categories do
                where c.ParentId.IsNone
                select { Id = c.Id; Name = c.Name; Level = 1 }
            })
                .Concat(
                    // and the ones below those found so far
                    query {
                        for c in db.Categories do
                        join t in tree on (c.ParentId.Value = t.Id)
                        select { Id = c.Id; Name = c.Name; Level = t.Level + 1 }
                    }))

    let query =
        query {
            for t in tree do
            sortBy t.Level
            thenBy t.Name
            select t
        }
    // </sample>

    query

[<FSharpSample("materialized")>]
let materialized (db: ShopDb) : IQueryable =
    // <sample materialized>
    let expensive =
        db.Products
            .Where(fun p -> p.Price > 100m)
            .AsCte(fun cte -> cte.HasName("Expensive").IsMaterialized() |> ignore)

    let query =
        query {
            for p in expensive do
            where (p.CategoryId = 1)
            select p.Name
        }
    // </sample>

    query
