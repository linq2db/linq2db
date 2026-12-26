namespace DocsSamples.FSharp

open System
open System.Linq
open LinqToDB
open LinqToDB.Data
open LinqToDB.FSharp
open LinqToDB.Mapping

// The tables of DocsSamples.ShopDb (../CSharp/ShopDb.cs) as records. Associations are members, not
// fields: they are only used in queries, and a record is then created from its columns alone.

type OrderStatus =
    | New = 0
    | Shipped = 1
    | Cancelled = 2

[<Table("Categories")>]
type Category =
    { [<PrimaryKey; Identity>] Id: int
      [<Column; NotNull>] Name: string
      [<Column>] ParentId: int option }

    [<Association(ThisKey = "ParentId", OtherKey = "Id")>]
    member _.Parent: Category = Unchecked.defaultof<_>

    [<Association(ThisKey = "Id", OtherKey = "CategoryId")>]
    member _.Products: IQueryable<Product> = Unchecked.defaultof<_>

and [<Table("Products")>] Product =
    { [<PrimaryKey; Identity>] Id: int
      [<Column; NotNull>] Name: string
      [<Column>] Price: decimal
      [<Column>] CategoryId: int }

    [<Association(ThisKey = "CategoryId", OtherKey = "Id", CanBeNull = false)>]
    member _.Category: Category = Unchecked.defaultof<_>

    [<Association(ThisKey = "Id", OtherKey = "ProductId")>]
    member _.OrderItems: IQueryable<OrderItem> = Unchecked.defaultof<_>

and [<Table("Customers")>] Customer =
    { [<PrimaryKey; Identity>] Id: int
      [<Column; NotNull>] Name: string
      [<Column>] City: string option }

    [<Association(ThisKey = "Id", OtherKey = "CustomerId")>]
    member _.Orders: IQueryable<Order> = Unchecked.defaultof<_>

and [<Table("Orders")>] Order =
    { [<PrimaryKey; Identity>] Id: int
      [<Column>] CustomerId: int
      [<Column>] OrderedOn: DateTime
      [<Column>] ShippedOn: DateTime option
      [<Column>] Status: OrderStatus }

    [<Association(ThisKey = "CustomerId", OtherKey = "Id", CanBeNull = false)>]
    member _.Customer: Customer = Unchecked.defaultof<_>

    [<Association(ThisKey = "Id", OtherKey = "OrderId")>]
    member _.Items: IQueryable<OrderItem> = Unchecked.defaultof<_>

and [<Table("OrderItems")>] OrderItem =
    { [<PrimaryKey; Identity>] Id: int
      [<Column>] OrderId: int
      [<Column>] ProductId: int
      [<Column>] Quantity: int
      [<Column>] UnitPrice: decimal }

    [<Association(ThisKey = "OrderId", OtherKey = "Id", CanBeNull = false)>]
    member _.Order: Order = Unchecked.defaultof<_>

    [<Association(ThisKey = "ProductId", OtherKey = "Id", CanBeNull = false)>]
    member _.Product: Product = Unchecked.defaultof<_>

[<Table("Stock")>]
type Stock =
    { [<PrimaryKey>] ProductId: int
      [<Column>] Quantity: int }

type ShopDb(options: DataOptions) =
    inherit DataConnection(options.UseFSharp())

    member this.Categories = this.GetTable<Category>()
    member this.Products = this.GetTable<Product>()
    member this.Customers = this.GetTable<Customer>()
    member this.Orders = this.GetTable<Order>()
    member this.OrderItems = this.GetTable<OrderItem>()
    member this.Stock = this.GetTable<Stock>()
