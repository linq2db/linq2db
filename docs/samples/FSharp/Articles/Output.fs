[<DocsSamples.Article("output")>]
module DocsSamples.FSharp.Articles.Output

open System
open System.Linq
open LinqToDB
open LinqToDB.Data
open DocsSamples
open DocsSamples.FSharp

[<FSharpSample("insert")>]
let insert (db: ShopDb) : unit =
    // <sample insert>
    let added =
        db.Products
            .Value((fun p -> p.Name), "Desk")
            .Value((fun p -> p.Price), 250m)
            .Value((fun p -> p.CategoryId), 2)
            .InsertWithOutput()
    // </sample>
    ignore added

[<FSharpSample("insert-query")>]
let insertQuery (db: ShopDb) : unit =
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
    ignore started

[<FSharpSample("update")>]
let update (db: ShopDb) : unit =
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
    ignore changes

[<FSharpSample("delete")>]
let delete (db: ShopDb) : unit =
    // <sample delete>
    let deleted =
        db.Orders
            .Where(fun o -> o.Status = OrderStatus.Cancelled)
            .DeleteWithOutput(fun o ->
                {| CustomerId = o.CustomerId
                   Id = o.Id |})
            .ToList()
    // </sample>
    ignore deleted

[<FSharpSample("merge")>]
let merge (db: ShopDb) : unit =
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
    ignore changes
