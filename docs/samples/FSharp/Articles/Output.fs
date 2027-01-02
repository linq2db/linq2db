[<DocsSamples.Article("output")>]
module DocsSamples.FSharp.Articles.Output

open System
open System.Linq
open LinqToDB
open LinqToDB.Data
open DocsSamples
open DocsSamples.FSharp

[<FSharpSample("insert")>]
let insert (db: ShopDb) : System.Collections.IEnumerable =
    // <sample insert>
    let added =
        db.Products
            .Value((fun p -> p.Name), "Desk")
            .Value((fun p -> p.Price), 250m)
            .Value((fun p -> p.CategoryId), 2)
            .InsertWithOutput()
    // </sample>

    [ added ]

[<FSharpSample("insert-query")>]
let insertQuery (db: ShopDb) : System.Collections.IEnumerable =
    // <sample insert-query>
    // start the stock of the products that have none
    let started =
        db.Products
            .Where(fun p -> not (db.Stock.Any(fun s -> s.ProductId = p.Id)))
            .InsertWithOutput(
                db.Stock,
                (fun p -> { ProductId = p.Id; Quantity = 0 }),
                (fun inserted -> inserted.ProductId)
            )
            .ToList()
    // </sample>

    started

[<FSharpSample("update")>]
let update (db: ShopDb) : System.Collections.IEnumerable =
    // <sample update>
    let changes =
        db.Products
            .Where(fun p -> p.CategoryId = 2)
            .Set((fun p -> p.Price), (fun (p: Product) -> p.Price * 0.9m))
            .UpdateWithOutput(fun before after ->
                {| Id = after.Id
                   NewPrice = after.Price
                   OldPrice = before.Price |})
            .ToList()
    // </sample>

    changes

[<FSharpSample("delete")>]
let delete (db: ShopDb) : System.Collections.IEnumerable =
    // <sample delete>
    let deleted =
        db.Orders
            .Where(fun o -> o.Status = OrderStatus.Cancelled)
            .DeleteWithOutput(fun o ->
                {| CustomerId = o.CustomerId
                   Id = o.Id |})
            .ToList()
    // </sample>

    deleted

[<FSharpSample("merge")>]
let merge (db: ShopDb) : System.Collections.IEnumerable =
    // <sample merge>
    let counted =
        [ { ProductId = 1; Quantity = 10 }
          { ProductId = 2; Quantity = 20 } ]

    let changes =
        db.Stock
            .Merge()
            .Using(counted)
            .OnTargetKey()
            .UpdateWhenMatched()
            .InsertWhenNotMatched()
            .MergeWithOutput(fun action before after ->
                {| Action = action
                   NewQuantity = after.Quantity
                   ProductId = after.ProductId |})
            .ToList()
    // </sample>

    changes
