[<DocsSamples.Article("bulk-copy")>]
module DocsSamples.FSharp.Articles.BulkCopy

open LinqToDB
open LinqToDB.Data
open DocsSamples
open DocsSamples.FSharp

[<FSharpSample("multiple-rows")>]
let multipleRows (db: ShopDb) : unit =
    // <sample multiple-rows>
    let products: Product list =
        [ { Id = 0; Name = "Desk"; Price = 250m; CategoryId = 2 }
          { Id = 0; Name = "Chair"; Price = 120m; CategoryId = 2 } ]

    db.BulkCopy(BulkCopyOptions(BulkCopyType = BulkCopyType.MultipleRows), products)
    |> ignore
    // </sample>

[<FSharpSample("conflict")>]
let conflict (db: ShopDb) : unit =
    // <sample conflict>
    let stock: Stock list =
        [ { ProductId = 1; Quantity = 10 }
          { ProductId = 2; Quantity = 20 } ]

    // keep the rows that are in the table already
    db.BulkCopy(
        BulkCopyOptions(
            BulkCopyType = BulkCopyType.MultipleRows,
            ConflictAction = ConflictAction.Ignore
        ),
        stock
    )
    |> ignore
    // </sample>
