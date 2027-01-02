[<DocsSamples.Article("quick-start")>]
module DocsSamples.FSharp.Articles.QuickStart

open System.Linq
open LinqToDB
open DocsSamples
open DocsSamples.FSharp

[<FSharpSample("query")>]
let query' (db: ShopDb) : IQueryable =
    // <sample query>
    let query =
        query {
            for p in db.Products do
            where (p.Price < 100m)
            sortBy p.Name
            select {| Category = p.Category.Name
                      Name = p.Name
                      Price = p.Price |}
        }
    // </sample>

    query

[<FSharpSample("group")>]
let group (db: ShopDb) : IQueryable =
    // <sample group>
    let query =
        query {
            for i in db.OrderItems do
            groupBy i.ProductId into g
            select {| Income = g.Sum(fun i -> decimal i.Quantity * i.UnitPrice)
                      ProductId = g.Key |}
        }
    // </sample>

    query

[<FSharpSample("compose")>]
let compose (db: ShopDb) : IQueryable =
    // <sample compose>
    let search (name: string option) (maxPrice: decimal option) page =
        let mutable query : IQueryable<Product> = db.Products

        match name with
        | Some name -> query <- query.Where(fun p -> p.Name.Contains name)
        | None -> ()

        match maxPrice with
        | Some price -> query <- query.Where(fun p -> p.Price <= price)
        | None -> ()

        query
            .OrderBy(fun p -> p.Id)
            .Skip((page - 1) * 20)
            .Take(20)

    let found = search (Some "board") None 1
    // </sample>

    found
