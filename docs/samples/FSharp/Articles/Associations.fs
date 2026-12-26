[<DocsSamples.Article("associations")>]
module DocsSamples.FSharp.Articles.Associations

open System
open System.Linq
open System.Linq.Expressions
open LinqToDB
open LinqToDB.Mapping
open DocsSamples
open DocsSamples.FSharp

[<FSharpSample("to-one")>]
let toOne (db: ShopDb) : IQueryable =
    // <sample to-one>
    let query =
        query {
            for o in db.Orders do
            where (o.Customer.City = Some "Kyiv")
            select {| Customer = o.Customer.Name
                      OrderId = o.Id |}
        }
    // </sample>

    query

[<FSharpSample("nullable")>]
let nullable (db: ShopDb) : IQueryable =
    // <sample nullable>
    let query =
        query {
            for c in db.Categories do
            select {| Category = c.Name
                      Parent = c.Parent.Name |}
        }
    // </sample>

    query

[<FSharpSample("to-many")>]
let toMany (db: ShopDb) : IQueryable =
    // <sample to-many>
    let query =
        query {
            for c in db.Customers do
            where (c.Orders.Any(fun o -> o.Status = OrderStatus.New))
            select {| Customer = c.Name
                      Orders = c.Orders.Count() |}
        }
    // </sample>

    query

[<FSharpSample("flatten")>]
let flatten (db: ShopDb) : IQueryable =
    // <sample flatten>
    let query =
        query {
            for c in db.Customers do
            for o in c.Orders do
            for i in o.Items do
            select {| Customer = c.Name
                      Product = i.Product.Name |}
        }
    // </sample>

    query

// <sample predicate>
type CustomerOrders =
    static member private Lambda(e: Expression<Func<Customer, Order, bool>>) = e

    [<Association(ThisKey = "Id", OtherKey = "CustomerId", ExpressionPredicate = "IsShipped")>]
    static member Shipped(customer: Customer) : IQueryable<Order> =
        raise (InvalidOperationException "Only for queries.")

    static member IsShipped() =
        CustomerOrders.Lambda(fun customer order -> order.Status = OrderStatus.Shipped)
// </sample>

[<FSharpSample("predicate")>]
let predicate (db: ShopDb) : IQueryable =
    // <sample predicate>

    let query =
        query {
            for c in db.Customers do
            for o in CustomerOrders.Shipped(c) do
            select {| Customer = c.Name
                      OrderId = o.Id |}
        }
    // </sample>

    query
