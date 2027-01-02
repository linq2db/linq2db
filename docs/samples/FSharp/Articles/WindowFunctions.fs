[<DocsSamples.Article("window-functions")>]
module DocsSamples.FSharp.Articles.WindowFunctions

open System
open System.Linq
open LinqToDB
open DocsSamples
open DocsSamples.FSharp

open type LinqToDB.WindowFunctionBuilder

[<FSharpSample("first-example")>]
let firstExample (db: ShopDb) : IQueryable =
    // <sample first-example>
    let query =
        query {
            for p in db.Products do
            select
                {| Name = p.Name
                   Position = Sql.Window.RowNumber(fun w ->
                       w.PartitionBy(p.CategoryId)
                           .OrderBy(p.Price))
                   PreviousPrice = Sql.Window.Lag(p.Price, fun w ->
                       w.PartitionBy(p.CategoryId)
                           .OrderBy(p.Price))
                   RunningTotal = Sql.Window.Sum(p.Price, fun w ->
                       w.PartitionBy(p.CategoryId)
                           .OrderBy(p.Price) :> IDefinedFunction) |}
        }
    // </sample>

    query

[<FSharpSample("call-syntax")>]
let callSyntax (db: ShopDb) : IQueryable =
    // <sample call-syntax>
    let query =
        query {
            for i in db.OrderItems do
            join o in db.Orders on (i.OrderId = o.Id)
            select
                {| Average = Sql.Window.Average(i.Quantity, fun w ->
                       w.PartitionBy(o.CustomerId, i.ProductId)
                           .OrderBy(i.Quantity) :> IDefinedFunction)

                   Count = Sql.Window.Count(i.Id, fun w ->
                       w.PartitionBy(o.CustomerId)
                           .OrderBy(i.Quantity)
                           .RangeBetween.Unbounded.And.CurrentRow :> IDefinedFunction)

                   DenseRank = Sql.Window.DenseRank(fun w ->
                       w.PartitionBy(o.CustomerId, i.ProductId)
                           .OrderBy(i.Quantity))

                   Rank = Sql.Window.Rank(fun w ->
                       w.PartitionBy(o.CustomerId, i.ProductId)
                           .OrderBy(i.Quantity)
                           .ThenBy(i.UnitPrice))

                   RowNumber = Sql.Window.RowNumber(fun w ->
                       w.PartitionBy(o.CustomerId, i.ProductId)
                           .OrderByDesc(i.Quantity)
                           .ThenBy(i.UnitPrice)
                           .ThenByDesc(i.Id))

                   Sum = Sql.Window.Sum(i.Quantity, fun w ->
                       w.PartitionBy(o.CustomerId, i.ProductId)
                           .OrderBy(i.Quantity) :> IDefinedFunction) |}
        }
    // </sample>

    query

[<FSharpSample("nulls-position")>]
let nullsPosition (db: ShopDb) : IQueryable =
    // <sample nulls-position>
    let query =
        query {
            for o in db.Orders do
            select
                {| Id = o.Id
                   Position = Sql.Window.RowNumber(fun w ->
                       w.OrderBy(o.ShippedOn, Sql.NullsPosition.Last)
                           .ThenBy(o.Id)) |}
        }
    // </sample>

    query

[<FSharpSample("frames")>]
let frames (db: ShopDb) : IQueryable =
    // <sample frames>
    let query =
        query {
            for p in db.Products do
            select
                {| // the previous row, the current row and the next row
                   MovingTotal = Sql.Window.Sum(p.Price, fun w ->
                       w.PartitionBy(p.CategoryId)
                           .OrderBy(p.Price)
                           .RowsBetweenValues(1, 1) :> IDefinedFunction)

                   // the whole partition
                   PartitionTotal = Sql.Window.Sum(p.Price, fun w ->
                       w.PartitionBy(p.CategoryId)
                           .OrderBy(p.Price)
                           .RowsBetween.Unbounded.And.Unbounded :> IDefinedFunction)

                   // from the first row of the partition to the current row
                   RunningTotal = Sql.Window.Sum(p.Price, fun w ->
                       w.PartitionBy(p.CategoryId)
                           .OrderBy(p.Price)
                           .RowsBetween.Unbounded.And.CurrentRow :> IDefinedFunction) |}
        }
    // </sample>

    query

[<FSharpSample("range-offset")>]
let rangeOffset (db: ShopDb) : IQueryable =
    // <sample range-offset>
    let query =
        query {
            for i in db.OrderItems do
            select
                {| Id = i.Id
                   // items of the same order and of the one before it
                   Quantity = Sql.Window.Sum(i.Quantity, fun w ->
                       w.OrderBy(i.OrderId)
                           .RangeBetween.ValuePreceding(1).And.CurrentRow :> IDefinedFunction) |}
        }
    // </sample>

    query

[<FSharpSample("neighbours")>]
let neighbours (db: ShopDb) : IQueryable =
    // <sample neighbours>
    let query =
        query {
            for p in db.Products do
            select
                {| Cheapest = Sql.Window.FirstValue(p.Price, fun w ->
                       w.PartitionBy(p.CategoryId)
                           .OrderBy(p.Price))

                   Dearest = Sql.Window.LastValue(p.Price, fun w ->
                       w.PartitionBy(p.CategoryId)
                           .OrderBy(p.Price)
                           .RowsBetween.Unbounded.And.Unbounded)

                   NextButOne = Sql.Window.Lead(p.Price, 2, fun w ->
                       w.PartitionBy(p.CategoryId)
                           .OrderBy(p.Price))

                   Previous = Sql.Window.Lag(p.Price, fun w ->
                       w.PartitionBy(p.CategoryId)
                           .OrderBy(p.Price))

                   PreviousOrOwn = Sql.Window.Lag(p.Price, 1, p.Price, fun w ->
                       w.PartitionBy(p.CategoryId)
                           .OrderBy(p.Price)) |}
        }
    // </sample>

    query

[<FSharpSample("filter")>]
let filter (db: ShopDb) : IQueryable =
    // <sample filter>
    let query =
        query {
            for p in db.Products do
            select
                {| Expensive = Sql.Window.Count(fun w ->
                       w.Filter(p.Price > 100m)
                           .PartitionBy(p.CategoryId) :> IDefinedFunction)
                   Name = p.Name |}
        }
    // </sample>

    query

[<FSharpSample("define-window")>]
let defineWindow (db: ShopDb) : IQueryable =
    // <sample define-window>
    let query =
        query {
            for p in db.Products do
            let wnd =
                Sql.Window.DefineWindow(fun w ->
                    w.PartitionBy(p.CategoryId)
                        .OrderBy(p.Price))
            select
                {| Name = p.Name
                   Position = Sql.Window.RowNumber(fun w -> w.UseWindow(wnd))
                   PreviousPrice = Sql.Window.Lag(p.Price, fun w -> w.UseWindow(wnd))
                   RunningTotal = Sql.Window.Sum(p.Price, fun w -> w.UseWindow(wnd)) |}
        }
    // </sample>

    query

[<FSharpSample("ignore-nulls")>]
let ignoreNulls (db: ShopDb) : IQueryable =
    // <sample ignore-nulls>
    let query =
        query {
            for o in db.Orders do
            let wnd =
                Sql.Window.DefineWindow(fun w ->
                    w.PartitionBy(o.CustomerId)
                        .OrderBy(o.Id))
            select
                {| Id = o.Id
                   LastShipping = Sql.Window.Lag(o.ShippedOn, fun w ->
                       w.IgnoreNulls()
                           .UseWindow(wnd)) |}
        }
    // </sample>

    query

[<FSharpSample("filter-by-window")>]
let filterByWindow (db: ShopDb) : IQueryable =
    // <sample filter-by-window>
    let ranked =
        query {
            for p in db.Products do
            select
                {| Position = Sql.Window.RowNumber(fun w ->
                       w.PartitionBy(p.CategoryId)
                           .OrderBy(p.Price))
                   Product = p |}
        }

    let cheapest =
        query {
            for r in ranked do
            where (r.Position = 1L)
            select r.Product
        }
    // </sample>

    cheapest

[<FSharpSample("keep")>]
let keep (db: ShopDb) : IQueryable =
    // <sample keep>
    let query =
        query {
            for i in db.OrderItems do
            select
                {| LastPrice = Sql.Window.Max(i.UnitPrice, fun w ->
                       w.KeepLast()
                           .OrderBy(i.OrderId) :> IDefinedFunction)

                   LowestInFirstOrder = Sql.Window.Min(i.UnitPrice, fun w ->
                       w.KeepFirst()
                           .OrderBy(i.OrderId)
                           .PartitionBy(i.ProductId))

                   Median = Sql.Window.PercentileCont(0.5, fun w ->
                       w.OrderBy(i.UnitPrice)
                           .PartitionBy(i.ProductId)) |}
        }
    // </sample>

    query

[<FSharpSample("group-aggregates")>]
let groupAggregates (db: ShopDb) : IQueryable =
    // <sample group-aggregates>
    let query =
        query {
            for p in db.Products do
            groupBy p.CategoryId into g
            select
                {| CategoryId = g.Key
                   Median = g.PercentileCont(0.5, fun p w -> w.OrderBy(p.Price))
                   RankOf300 = g.Rank(300m, fun p w -> w.OrderBy(p.Price)) |}
        }
    // </sample>

    query

[<FSharpSample("string-join")>]
let stringJoin (db: ShopDb) : IQueryable =
    // <sample string-join>
    let query =
        query {
            for p in db.Products do
            groupBy p.CategoryId into g
            select
                {| CategoryId = g.Key
                   Products =
                    String.Join(
                        ", ",
                        g.OrderBy(fun p -> p.Name)
                            .Select(fun p -> p.Name)) |}
        }
    // </sample>

    query
