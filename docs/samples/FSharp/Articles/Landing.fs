[<DocsSamples.Article("landing")>]
module DocsSamples.FSharp.Articles.Landing

open System
open System.Linq
open System.Linq.Expressions
open LinqToDB
open LinqToDB.Data
open DocsSamples
open DocsSamples.FSharp

[<FSharpSample("query")>]
let orderedQuery (db: ShopDb) : IQueryable =
    // <sample query>
    let query =
        query {
            for p in db.GetTable<Product>() do
            where (p.Price > 100m
                && p.CategoryId = 1)
            sortBy p.Name
            select {| Name = p.Name
                      Price = p.Price |}
            take 10
        }
    // </sample>

    query

[<FSharpSample("associations")>]
let associations (db: ShopDb) : IQueryable =
    // <sample associations>
    let query =
        query {
            for p in db.GetTable<Product>() do
            select (
                p.Name,
                p.Category.Name,
                p.OrderItems.Count()
            )
        }
    // </sample>

    query

// <sample expression-method>
// Reusable SQL expression
type Revenue =
    static member private Expr
        (e: Expression<Func<Product, decimal>>) = e

    [<ExpressionMethod("Impl")>]
    static member Total(p: Product) : decimal =
        raise (InvalidOperationException())

    static member Impl() =
        Revenue.Expr(fun p ->
            p.OrderItems.Sum(fun oi ->
                decimal oi.Quantity * oi.UnitPrice))
// </sample>

[<FSharpSample("expression-method")>]
let expressionMethod (db: ShopDb) : IQueryable =
    // <sample expression-method>
    // let avoids duplicate subqueries
    let query =
        query {
            for p in db.GetTable<Product>() do
            let total = Revenue.Total(p)
            where (total > 1000m)
            select {| Name = p.Name
                      Revenue = total |}
        }
    // </sample>

    query

[<FSharpSample("cte")>]
let cte (db: ShopDb) : IQueryable =
    // <sample cte>
    let topProducts =
        (query {
            for p in db.GetTable<Product>() do
            where (p.Price > 50m)
            select {| CategoryId = p.CategoryId
                      Id = p.Id
                      Name = p.Name
                      Price = p.Price |}
        })
            .AsCte("TopProducts")

    // CTE reused in join + subquery
    let query =
        query {
            for tp in topProducts do
            join c in db.GetTable<Category>()
                on (tp.CategoryId = c.Id)
            select (
                tp.Name,
                tp.Price,
                c.Name,
                topProducts.Count(fun x ->
                    x.CategoryId = tp.CategoryId)
            )
        }
    // </sample>

    query

[<FSharpSample("window-functions")>]
let windowFunctions (db: ShopDb) : IQueryable =
    // <sample window-functions>
    let query =
        query {
            for p in db.GetTable<Product>() do
            select (
                p.Name,
                p.Price,
                p.Category.Name,
                Sql.Window.RowNumber(fun w ->
                    w.PartitionBy(p.CategoryId)
                        .OrderByDesc(p.Price)),
                Sql.Window.Sum(p.Price, fun w ->
                    w.PartitionBy(p.CategoryId)
                    :> WindowFunctionBuilder.IDefinedFunction)
            )
        }
    // </sample>

    query

[<FSharpSample("upsert")>]
let upsert (db: ShopDb) : unit =
    // <sample upsert>
    // add to the stock, or start it
    let item =
        { ProductId = 1
          Quantity = 5 }

    db.GetTable<Stock>()
        .Upsert(item, fun u ->
            u.Update(fun v ->
                v.Set((fun x -> x.Quantity),
                      (fun t s -> t.Quantity + s.Quantity))))
    |> ignore
    // </sample>

[<FSharpSample("temp-table")>]
let tempTable (db: ShopDb) : System.Collections.IEnumerable =
    // <sample temp-table>
    // Populate temp table from data
    let ids = [ for i in 1..500 -> {| Id = i |} ]

    use tmp =
        db.CreateTempTable("FilterIds", ids)

    // Join temp table in LINQ query
    let query =
        query {
            for p in db.GetTable<Product>() do
            join t in tmp on (p.Id = t.Id)
            sortBy p.Name
            select {| Name = p.Name
                      Price = p.Price |}
        }

    let products = query.ToList()
    // </sample>

    products
