[<DocsSamples.Article("merge")>]
module DocsSamples.FSharp.Articles.Merge

open System
open System.Linq
open LinqToDB
open LinqToDB.Data
open DocsSamples
open DocsSamples.FSharp

[<FSharpSample("first")>]
let first (db: ShopDb) : unit =
    // <sample first>
    let counted =
        [ { ProductId = 1; Quantity = 10 }
          { ProductId = 2; Quantity = 20 } ]

    db.Stock
        .Merge()
        .Using(counted)
        .OnTargetKey()
        .UpdateWhenMatched()
        .InsertWhenNotMatched()
        .Merge()
    |> ignore
    // </sample>

[<FSharpSample("conditions")>]
let conditions (db: ShopDb) : unit =
    // <sample conditions>
    let counted =
        [ { ProductId = 1; Quantity = 0 }
          { ProductId = 2; Quantity = 20 } ]

    db.Stock
        .Merge()
        .Using(counted)
        .OnTargetKey()
        .DeleteWhenMatchedAnd(fun stock count -> count.Quantity = 0)
        .UpdateWhenMatched()
        .InsertWhenNotMatchedAnd(fun count -> count.Quantity > 0)
        .Merge()
    |> ignore
    // </sample>

[<FSharpSample("by-source")>]
let bySource (db: ShopDb) : unit =
    // <sample by-source>
    let counted =
        [ { ProductId = 1; Quantity = 10 }
          { ProductId = 2; Quantity = 20 } ]

    db.Stock
        .Merge()
        .Using(counted)
        .OnTargetKey()
        .UpdateWhenMatched()
        .InsertWhenNotMatched()
        .DeleteWhenNotMatchedBySource()
        .Merge()
    |> ignore
    // </sample>

[<FSharpSample("then-delete")>]
let thenDelete (db: ShopDb) : unit =
    // <sample then-delete>
    let counted =
        [ { ProductId = 1; Quantity = 0 }
          { ProductId = 2; Quantity = 20 } ]

    db.Stock
        .Merge()
        .Using(counted)
        .OnTargetKey()
        .UpdateWhenMatchedThenDelete(fun stock count -> stock.Quantity = 0)
        .Merge()
    |> ignore
    // </sample>
