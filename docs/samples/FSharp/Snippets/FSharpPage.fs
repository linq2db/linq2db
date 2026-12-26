module DocsSamples.FSharp.Snippets.FSharpPage

open System.Linq
open System.Threading.Tasks
open LinqToDB
open LinqToDB.Async
open LinqToDB.Data
open LinqToDB.FSharp
open LinqToDB.Mapping

let setup () =
    // <setup>
    let options =
        DataOptions()
            .UseSQLite("Data Source=shop.db")
            .UseFSharp()

    use db = new DataConnection(options)
    // </setup>
    ignore db

// <record>
[<Table("Customers")>]
type Customer =
    { [<PrimaryKey; Identity>] Id: int
      [<Column; NotNull>] Name: string
      [<Column>] City: string option }

    [<Association(ThisKey = "Id", OtherKey = "CustomerId")>]
    member _.Orders: IQueryable<Order> = Unchecked.defaultof<_>

and [<Table("Orders")>] Order =
    { [<PrimaryKey; Identity>] Id: int
      [<Column>] CustomerId: int }
// </record>

let options (db: DataConnection) =
    // <options>
    let customers = db.GetTable<Customer>()

    let withCity =
        query {
            for c in customers do
            where c.City.IsSome
            select c.City.Value
        }

    let inKyiv =
        query {
            for c in customers do
            where (c.City = Some "Kyiv")
            select c
        }
    // </options>
    withCity, inKyiv

// <union>
type Email = Email of string

[<Table("Contacts")>]
type Contact =
    { [<PrimaryKey>] CustomerId: int
      [<Column>] Email: Email }

let find (db: DataConnection) (email: string) =
    let wanted = Email email

    query {
        for c in db.GetTable<Contact>() do
        where (c.Email = wanted)
        select c.CustomerId
    }
// </union>

// <async>
let customersOf (db: DataConnection) (city: string) : Task<Customer list> =
    task {
        let! rows =
            db.GetTable<Customer>()
                .Where(fun c -> c.City = Some city)
                .ToArrayAsync()

        return List.ofArray rows
    }
// </async>
