module Tests.FSharp.NestedRecordTest

open System.Linq

open LinqToDB
open LinqToDB.Mapping
open NUnit.Framework
open Tests

[<Table("NestedRecordSetter")>]
type NameParts =
    { [<PrimaryKey>]
      ID: int
      [<Column(Length = 50)>]
      First: string
      [<Column(Length = 50)>]
      Middle: string
      [<Column(Length = 50)>]
      Last: string }

type LastName = { Value: string }
type FullName = { First: string; Middle: string; Last: LastName }

[<Table("NestedRecordSetter")>]
[<Column("First",  "Name.First")>]
[<Column("Middle", "Name.Middle")>]
[<Column("Last",   "Name.Last.Value")>]
type RecordInRecord =
    { [<PrimaryKey>]
      ID: int
      Name: FullName }

// a constructor parameter finds its field by position: these names differ in case only
type NamesThatDifferInCase = { iD: string; id: string; Id: string }

[<Table("NestedRecordSetter")>]
[<Column("First",  "Name.id")>]
[<Column("Middle", "Name.Id")>]
[<Column("Last",   "Name.iD")>]
type RecordWithNamesThatDifferInCase =
    { [<PrimaryKey>]
      ID: int
      Name: NamesThatDifferInCase }

let private seed : NameParts = { ID = 1; First = "first"; Middle = "middle"; Last = "last" }

let private withRow (db : IDataContext) (action : unit -> unit) (expected : NameParts list) =
    use _table = db.CreateLocalTable<NameParts>([ seed ])
    action ()
    let rows = query { for r in db.GetTable<NameParts>() do
                       sortBy r.ID }
    Assert.That(rows.ToArray(), Is.EqualTo(box (Array.ofList expected)))

let UpdateNestedRecord (db : IDataContext) =
    let last = "x"
    withRow db
        (fun () ->
            db.GetTable<RecordInRecord>()
                .Where(fun row -> row.ID = 1)
                .Update(fun (row: RecordInRecord) -> { row with Name = { First = row.Name.Last.Value; Middle = "y"; Last = { Value = last } } }) |> ignore)
        [ { ID = 1; First = "last"; Middle = "y"; Last = "x" } ]

let UpdateFieldOfNestedRecord (db : IDataContext) =
    withRow db
        (fun () ->
            db.GetTable<RecordInRecord>()
                .Where(fun row -> row.ID = 1)
                .Update(fun (row: RecordInRecord) -> { row with Name = { row.Name with Middle = "y" } }) |> ignore)
        [ { ID = 1; First = "first"; Middle = "y"; Last = "last" } ]

let SetNestedRecord (db : IDataContext) =
    withRow db
        (fun () ->
            db.GetTable<RecordInRecord>()
                .Where(fun row -> row.ID = 1)
                .Set((fun (row: RecordInRecord) -> row.Name), (fun (row: RecordInRecord) -> { First = "x"; Middle = row.Name.Last.Value; Last = { Value = "z" } }))
                .Update() |> ignore)
        [ { ID = 1; First = "x"; Middle = "last"; Last = "z" } ]

let InsertNestedRecord (db : IDataContext) =
    withRow db
        (fun () ->
            db.GetTable<RecordInRecord>()
                .Insert(fun () -> ({ ID = 2; Name = { First = "x"; Middle = "y"; Last = { Value = "z" } } }: RecordInRecord)) |> ignore)
        [ seed; { ID = 2; First = "x"; Middle = "y"; Last = "z" } ]

// a call without arguments has no value to lose
let InsertDefaultNestedRecord (db : IDataContext) =
    let empty = Unchecked.defaultof<string>
    withRow db
        (fun () ->
            db.GetTable<RecordInRecord>()
                .Insert(fun () -> { ID = 2; Name = Unchecked.defaultof<FullName> }) |> ignore)
        [ seed; { ID = 2; First = empty; Middle = empty; Last = empty } ]

let CopyNestedRecord (db : IDataContext) =
    withRow db
        (fun () ->
            let table = db.GetTable<RecordInRecord>()
            table.Where(fun row -> row.ID = 1).Insert(table, (fun (row: RecordInRecord) -> { row with ID = 2 })) |> ignore)
        [ seed; { seed with ID = 2 } ]

let CopyNamesThatDifferInCase (db : IDataContext) =
    withRow db
        (fun () ->
            let table = db.GetTable<RecordWithNamesThatDifferInCase>()
            table.Where(fun row -> row.ID = 1).Insert(table, (fun (row: RecordWithNamesThatDifferInCase) -> { row with ID = 2 })) |> ignore)
        [ seed; { seed with ID = 2 } ]

let NamesThatDifferInCase (db : IDataContext) =
    withRow db
        (fun () ->
            let table = db.GetTable<RecordWithNamesThatDifferInCase>()
            table
                .Where(fun row -> row.ID = 1)
                .Update(fun (row: RecordWithNamesThatDifferInCase) -> { row with Name = { iD = "l"; id = "f"; Id = "m" } }) |> ignore
            table.Insert(fun () -> ({ ID = 2; Name = { iD = "z"; id = "x"; Id = "y" } }: RecordWithNamesThatDifferInCase)) |> ignore)
        [ { ID = 1; First = "f"; Middle = "m"; Last = "l" }; { ID = 2; First = "x"; Middle = "y"; Last = "z" } ]
