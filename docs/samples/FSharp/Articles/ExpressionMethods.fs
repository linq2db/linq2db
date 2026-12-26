[<DocsSamples.Article("expression-method")>]
module DocsSamples.FSharp.Articles.ExpressionMethods

open System
open System.Linq
open System.Linq.Expressions
open LinqToDB
open DocsSamples
open DocsSamples.FSharp

// <sample method>
type OrderTotal =
    static member private Lambda(e: Expression<Func<Order, decimal>>) = e

    [<ExpressionMethod("OfExpression")>]
    static member Of(order: Order) : decimal =
        raise (InvalidOperationException "Only for queries.")

    static member OfExpression() =
        OrderTotal.Lambda(fun order ->
            order.Items.Sum(fun i -> decimal i.Quantity * i.UnitPrice))
// </sample>

[<FSharpSample("method")>]
let method (db: ShopDb) : IQueryable =
    // <sample method>

    let query =
        query {
            for o in db.Orders do
            where (OrderTotal.Of(o) > 1000m)
            select {| Id = o.Id; OrderedOn = o.OrderedOn |}
        }
    // </sample>

    query

// <sample parameters>
type OrderYear =
    static member private Lambda(e: Expression<Func<Order, int, bool>>) = e

    [<ExpressionMethod("IsExpression")>]
    static member Is(order: Order, year: int) : bool =
        raise (InvalidOperationException "Only for queries.")

    static member IsExpression() =
        OrderYear.Lambda(fun order year ->
            order.OrderedOn >= DateTime(year, 1, 1)
            && order.OrderedOn < DateTime(year + 1, 1, 1))
// </sample>

[<FSharpSample("parameters")>]
let parameters (db: ShopDb) : IQueryable =
    // <sample parameters>

    let query =
        query {
            for o in db.Orders do
            where (OrderYear.Is(o, 2026))
            select {| Id = o.Id; OrderedOn = o.OrderedOn |}
        }
    // </sample>

    query
