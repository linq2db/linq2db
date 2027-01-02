[<DocsSamples.Article("enum-values")>]
module DocsSamples.FSharp.Articles.EnumValues

open System.Linq
open LinqToDB
open LinqToDB.Mapping
open DocsSamples
open DocsSamples.FSharp

[<FSharpSample("number")>]
let number (db: ShopDb) : IQueryable =
    // <sample number>
    let query =
        query {
            for o in db.Orders do
            where (o.Status = OrderStatus.Shipped)
            select {| Id = o.Id; Status = o.Status |}
        }
    // </sample>

    query

// <sample map-value>
type City =
    | [<MapValue("Kyiv")>] Kyiv = 0
    | [<MapValue("Lisbon")>] Lisbon = 1
    | [<MapValue("New York")>] NewYork = 2

[<Table("Customers")>]
type CityCustomer =
    { [<PrimaryKey; Identity>] Id: int
      [<Column; NotNull>] Name: string
      [<Column>] City: City option }
// </sample>

[<FSharpSample("map-value")>]
let mapValue (db: ShopDb) : IQueryable =
    // <sample map-value>

    let query =
        query {
            for c in db.GetTable<CityCustomer>() do
            where (c.City = Some City.Kyiv)
            select {| City = c.City; Name = c.Name |}
        }
    // </sample>

    query
