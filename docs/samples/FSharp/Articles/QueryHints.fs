[<DocsSamples.Article("query-hints")>]
module DocsSamples.FSharp.Articles.QueryHints

open System
open System.Linq
open LinqToDB
open LinqToDB.DataProvider.ClickHouse
open LinqToDB.DataProvider.MySql
open LinqToDB.DataProvider.Oracle
open LinqToDB.DataProvider.PostgreSQL
open LinqToDB.DataProvider.SQLite
open LinqToDB.DataProvider.SqlServer
open DocsSamples
open DocsSamples.FSharp

[<FSharpSample("table")>]
let table (db: ShopDb) : IQueryable =
    // <sample table>
    let orders =
        db.Orders
            .AsSqlServer()
            .WithReadPast()
            .AsMySql()
            .UseIndexHint("PRIMARY")
            .AsOracle()
            .FullHint()
            .AsSQLite()
            .NotIndexedHint()

    let query =
        query {
            for o in orders do
            where (o.Status = OrderStatus.New)
            select o.Id
        }
    // </sample>

    query

[<FSharpSample("statement")>]
let statement (db: ShopDb) : IQueryable =
    // <sample statement>
    let query =
        (query {
            for o in db.Orders do
            groupBy o.CustomerId into g
            select {| CustomerId = g.Key
                      Orders = g.Count() |}
        })
            .AsSqlServer()
            .OptionRecompile()
            .OptionMaxDop(2)
            .AsMySql()
            .MaxExecutionTimeHint(1000)
            .AsOracle()
            .ParallelHint(2)
            .AsClickHouse()
            .SettingsHint("max_threads={0}", 2)
    // </sample>

    query

[<FSharpSample("lock")>]
let lockRows (db: ShopDb) : IQueryable =
    // <sample lock>
    // take ten new orders that nobody else is working on
    let query =
        db.Orders
            .AsSqlServer()
            .WithUpdLock()
            .WithReadPast()
            .Where(fun o -> o.Status = OrderStatus.New)
            .Take(10)
            .AsPostgreSQL()
            .ForUpdateSkipLockedHint()
            .AsMySql()
            .ForUpdateSkipLockedHint()
    // </sample>

    query

[<FSharpSample("lock-oracle")>]
let lockOracle (db: ShopDb) : IQueryable =
    // <sample lock-oracle>
    let query =
        db.Orders
            .Where(fun o -> o.Status = OrderStatus.New)
            .AsOracle()
            .ForUpdateSkipLockedHint()
    // </sample>

    query

[<FSharpSample("join", SqlDiffers = "The hint names the table, and F# gives tables other aliases.")>]
let join (db: ShopDb) : IQueryable =
    // <sample join>
    let products = db.Products.AsSqlServer().JoinHashHint()

    let query =
        (query {
            for i in db.OrderItems.TableID("items") do
            join p in products on (i.ProductId = p.Id)
            select {| Name = p.Name
                      Quantity = i.Quantity |}
        })
            .AsOracle()
            .UseHashHint(Sql.TableSpec("items"))
    // </sample>

    query

[<FSharpSample("scope")>]
let scope (db: ShopDb) : IQueryable =
    // <sample scope>
    let query =
        (query {
            for o in db.Orders do
            join c in db.Customers on (o.CustomerId = c.Id)
            select {| Id = o.Id
                      Name = c.Name |}
        })
            .AsSqlServer()
            .WithNoLockInScope()
    // </sample>

    query

[<FSharpSample("generic")>]
let generic (db: ShopDb) : IQueryable =
    // <sample generic>
    let query =
        db.Orders
            .TableHint("NOLOCK")
            .Where(fun o -> o.Status = OrderStatus.New)
            .QueryHint("FAST 10")
    // </sample>

    query
