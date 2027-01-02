[<DocsSamples.Article("temp-tables")>]
module DocsSamples.FSharp.Articles.TempTables

open System
open System.Linq
open LinqToDB
open LinqToDB.Data
open DocsSamples
open DocsSamples.FSharp

[<FSharpSample("rows")>]
let rows (db: ShopDb) : System.Collections.IEnumerable =
    // <sample rows>
    let prices =
        [ {| Id = 1; Price = 949.00m |}
          {| Id = 2; Price = 479.00m |} ]

    use newPrices =
        db.CreateTempTable(
            "NewPrices",
            prices,
            BulkCopyOptions(BulkCopyType = BulkCopyType.MultipleRows)
        )

    // what would become cheaper?
    let cheaper =
        (query {
            for p in db.Products do
            join n in newPrices on (p.Id = n.Id)
            where (n.Price < p.Price)
            select p.Name
        })
            .ToList()
    // </sample>

    cheaper

[<FSharpSample("query")>]
let fromQuery (db: ShopDb) : System.Collections.IEnumerable =
    // <sample query>
    let totals =
        query {
            for i in db.OrderItems do
            groupBy i.ProductId into g
            select {| ProductId = g.Key
                      Sold = g.Sum(fun i -> i.Quantity) |}
        }

    use sold = totals.IntoTempTable("Sold")

    // both queries read the rows that are in the table now
    let count = sold.Count()
    let top = sold.OrderByDescending(fun s -> s.Sold).ThenBy(fun s -> s.ProductId).Take(3).ToList()
    // </sample>

    Seq.append [ box count ] (Seq.cast<obj> top)
