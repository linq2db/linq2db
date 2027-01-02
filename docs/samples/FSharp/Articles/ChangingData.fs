[<DocsSamples.Article("changing-data")>]
module DocsSamples.FSharp.Articles.ChangingData

open System
open System.Linq
open LinqToDB
open LinqToDB.Data
open DocsSamples
open DocsSamples.FSharp

[<FSharpSample("insert")>]
let insert (db: ShopDb) : unit =
    // <sample insert>
    let desk: Product =
        { Id = 0
          Name = "Desk"
          Price = 250m
          CategoryId = 2 }

    let id = db.InsertWithInt32Identity(desk)
    // </sample>
    ignore id

[<FSharpSample("insert-values")>]
let insertValues (db: ShopDb) : unit =
    // <sample insert-values>
    db.Orders
        .Value((fun o -> o.CustomerId), 1)
        .Value((fun o -> o.OrderedOn), (fun () -> Sql.CurrentTimestamp))
        .Value((fun o -> o.Status), OrderStatus.New)
        .Insert()
    |> ignore
    // </sample>

[<FSharpSample("insert-query")>]
let insertQuery (db: ShopDb) : unit =
    // <sample insert-query>
    // start the stock of the products that have none
    db.Products
        .Where(fun p -> not (db.Stock.Any(fun s -> s.ProductId = p.Id)))
        .Into(db.Stock)
        .Value((fun s -> s.ProductId), (fun (p: Product) -> p.Id))
        .Value((fun s -> s.Quantity), 0)
        .Insert()
    |> ignore
    // </sample>

[<FSharpSample("update")>]
let update (db: ShopDb) : unit =
    // <sample update>
    let product: Product =
        { Id = 1
          Name = "Laptop"
          Price = 999m
          CategoryId = 1 }

    db.Update(product) |> ignore
    // </sample>

[<FSharpSample("update-set")>]
let updateSet (db: ShopDb) : unit =
    // <sample update-set>
    db.Products
        .Where(fun p -> p.Category.Name = "Accessories")
        .Set((fun p -> p.Price), (fun (p: Product) -> p.Price * 0.9m))
        .Update()
    |> ignore
    // </sample>

[<FSharpSample("delete")>]
let delete (db: ShopDb) : unit =
    // <sample delete>
    db.OrderItems
        .Where(fun i -> i.Order.Status = OrderStatus.Cancelled)
        .Delete()
    |> ignore

    db.Orders
        .Where(fun o -> o.Status = OrderStatus.Cancelled)
        .Delete()
    |> ignore
    // </sample>

[<FSharpSample("upsert")>]
let upsert (db: ShopDb) : unit =
    // <sample upsert>
    let delivered = { ProductId = 1; Quantity = 5 }

    // a new product gets the quantity, a known one gets it added
    db.Stock.Upsert(delivered, fun u ->
        u.Update(fun v ->
            v.Set((fun s -> s.Quantity), (fun target source -> target.Quantity + source.Quantity))))
    |> ignore
    // </sample>
