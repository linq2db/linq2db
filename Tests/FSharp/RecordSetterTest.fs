module Tests.FSharp.RecordSetterTest

open Tests.FSharp.Models

open LinqToDB
open LinqToDB.Mapping
open Tests
open Tests.Tools
open NUnit.Framework

[<RequireQualifiedAccess; Table>]
type SetterOrder =
    { [<PrimaryKey>]
      Id: int
      [<Column>]
      CustomerId: int
      [<Column>]
      Note: string }

[<RequireQualifiedAccess; Table>]
type SetterCustomer =
    { [<PrimaryKey>]
      Id: int
      [<Column>]
      Name: string }

[<RequireQualifiedAccess; Table("N")>]
type CaseOnlyRow =
    { [<PrimaryKey>]
      ID: int
      [<Column("A", CanBeNull = true)>]
      id: string
      [<Column("B", CanBeNull = true)>]
      Id: string
      [<Column("C", CanBeNull = true)>]
      iD: string }

// reads the same table back through names that don't depend on case
[<RequireQualifiedAccess; Table("N")>]
type CaseOnlyRowColumns =
    { [<PrimaryKey>]
      ID: int
      [<Column(CanBeNull = true)>]
      A: string
      [<Column(CanBeNull = true)>]
      B: string
      [<Column(CanBeNull = true)>]
      C: string }

[<Table>]
type RecordSetterTable =
    { [<PrimaryKey>]
      Id: int
      [<Column>]
      Number: int
      [<Column>]
      Text: string }

let InsertRecordFromSetterLambda(db : IDataContext) =
    use table = db.CreateLocalTable<RecordSetterTable>()
    table.Insert(fun() ->{RecordSetterTable.Id = 0; Number = 1; Text = "freshly inserted"}) |> ignore

let UpdateRecordCopyWithPredicate(db : IDataContext) =
    use table = db.CreateLocalTable<RecordSetterTable>()
    table.Insert(fun () -> {RecordSetterTable.Id = 1; Number = 1; Text = "before"}) |> ignore

    table.Update((fun row -> row.Number = 1), (fun row -> {row with Text = "updated recently"})) |> ignore

    let row = query { for r in db.GetTable<RecordSetterTable>() do
                      where (r.Id = 1)
                      exactlyOne }
    Assert.That(row.Text,   Is.EqualTo "updated recently")
    Assert.That(row.Number, Is.EqualTo 1)
    Assert.That(row.Id,     Is.EqualTo 1)

let UpdateCopiesRecordHeldInMember(db : IDataContext) =
    use orders    = db.CreateLocalTable<SetterOrder>()
    use customers = db.CreateLocalTable<SetterCustomer>()

    db.Insert({ SetterOrder.Id = 1; SetterOrder.CustomerId = 10; SetterOrder.Note = "first" })  |> ignore
    db.Insert({ SetterOrder.Id = 2; SetterOrder.CustomerId = 20; SetterOrder.Note = "second" }) |> ignore
    db.Insert({ SetterOrder.Id = 3; SetterOrder.CustomerId = 99; SetterOrder.Note = "third" })  |> ignore
    db.Insert({ SetterCustomer.Id = 10; SetterCustomer.Name = "ten" })                 |> ignore
    db.Insert({ SetterCustomer.Id = 20; SetterCustomer.Name = "twenty" })              |> ignore

    let source = query {
        for o in db.GetTable<SetterOrder>() do
        join c in db.GetTable<SetterCustomer>() on (o.CustomerId = c.Id)
        select {| row = o; name = c.Name |}
    }

    source.Update((fun x -> x.row), (fun x -> { x.row with SetterOrder.Note = x.name })) |> ignore

    db.GetTable<SetterOrder>()
    |> Seq.map (fun r -> sprintf "%d:%d:%s" r.Id r.CustomerId r.Note)
    |> Seq.sort
    |> Seq.toArray

let InsertSetterWithFieldsDifferingOnlyInCase(db : IDataContext) =
    use table = db.CreateLocalTable<CaseOnlyRow>()

    db.GetTable<CaseOnlyRow>().Insert(fun () -> { CaseOnlyRow.ID = 2; CaseOnlyRow.id = "i1"; CaseOnlyRow.Id = "i2"; CaseOnlyRow.iD = "i3" }) |> ignore

    let row = query { for r in db.GetTable<CaseOnlyRowColumns>() do
                      select r
                      exactlyOne }
    Assert.That(row.ID, Is.EqualTo 2)
    Assert.That(row.A,  Is.EqualTo "i1")
    Assert.That(row.B,  Is.EqualTo "i2")
    Assert.That(row.C,  Is.EqualTo "i3")
