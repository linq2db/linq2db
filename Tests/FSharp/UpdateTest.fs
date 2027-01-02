module Tests.FSharp.UpdateTest

open System.Linq

open Tests.FSharp.RecordSetterTest

open LinqToDB
open LinqToDB.Data
open LinqToDB.Mapping
open Tests
open NUnit.Framework

// The SET clause is the statement text before WHERE; the no-predicate Update overload emits a WHERE-less
// UPDATE, so fall back to the whole statement instead of throwing on IndexOf returning -1.
let private setClauseOf (updateSql : string) =
    let whereIdx = updateSql.IndexOf "WHERE"
    if whereIdx < 0 then updateSql else updateSql.Substring(0, whereIdx)

// https://github.com/linq2db/linq2db/issues/5598
// An F# record-copy update `{ row with X = v }` must set only the changed column, not every column
// (including the PK). The insert -> update-one-column -> read-back round-trip is asserted on every
// provider; the SQL-shape check (only [Text] in SET, no [Number]) is gated by `assertSql` because it
// relies on SQLite's bracket identifier quoting. This lets the same scenario also run on YDB - the
// provider that originally rejected the all-column UPDATE - as a data-correctness round-trip.
let UpdateSetsOnlyChangedColumn (db : DataConnection) (assertSql : bool) =
    use table = db.CreateLocalTable<RecordSetterTable>()
    table.Insert(fun () -> { Id = 1; Number = 5; Text = "before" }) |> ignore

    table.Update((fun row -> row.Id = 1), (fun row -> { row with Text = "after" })) |> ignore

    if assertSql then
        // assert against the SET clause only: [Id] (PK) and [Number] must not be written, while
        // [Id] legitimately appears in the WHERE clause, so the check is scoped to text before WHERE.
        let updateSql = nonNull db.LastQuery
        let setClause = setClauseOf updateSql
        Assert.That(setClause, Does.Contain "[Text]")
        Assert.That(setClause, Does.Not.Contain "[Number]")
        Assert.That(setClause, Does.Not.Contain "[Id]")

    let row = query { for r in db.GetTable<RecordSetterTable>() do
                      where (r.Id = 1)
                      exactlyOne }
    Assert.That(row.Text,   Is.EqualTo "after")
    Assert.That(row.Number, Is.EqualTo 5)
    Assert.That(row.Id,     Is.EqualTo 1)

// Async counterpart: UpdateAsync builds its expression from the same synchronous UpdatePredicateSetter
// method info as Update (async-ness is handled at execution), so unchanged columns must be left out on
// this path too. Locks in that the async update emits only the changed column (PK was rejected by YDB).
let UpdateSetsOnlyChangedColumnAsync (db : DataConnection) (assertSql : bool) : System.Threading.Tasks.Task =
    task {
        use table = db.CreateLocalTable<RecordSetterTable>()
        table.Insert(fun () -> { Id = 1; Number = 5; Text = "before" }) |> ignore

        let! _ = table.UpdateAsync((fun row -> row.Id = 1), (fun row -> { row with Text = "after" }))

        if assertSql then
            let updateSql = nonNull db.LastQuery
            let setClause = setClauseOf updateSql
            Assert.That(setClause, Does.Contain "[Text]")
            Assert.That(setClause, Does.Not.Contain "[Number]")
            Assert.That(setClause, Does.Not.Contain "[Id]")

        let row = query { for r in db.GetTable<RecordSetterTable>() do
                          where (r.Id = 1)
                          exactlyOne }
        Assert.That(row.Text,   Is.EqualTo "after")
        Assert.That(row.Number, Is.EqualTo 5)
        Assert.That(row.Id,     Is.EqualTo 1)
    } :> System.Threading.Tasks.Task

// No-predicate overload `table.Update(fun row -> {...})` (UpdateSetter) - a full-table single-column
// update with no Where, which the predicate tests don't reach.
// The emitted UPDATE has no WHERE, so the SET-clause check relies on setClauseOf tolerating its absence.
let UpdateSetsOnlyChangedColumnNoPredicate (db : DataConnection) (assertSql : bool) =
    use table = db.CreateLocalTable<RecordSetterTable>()
    table.Insert(fun () -> { Id = 1; Number = 5; Text = "before" }) |> ignore

    table.Update(fun row -> { row with Text = "after" }) |> ignore

    if assertSql then
        let updateSql = nonNull db.LastQuery
        let setClause = setClauseOf updateSql
        Assert.That(setClause, Does.Contain "[Text]")
        Assert.That(setClause, Does.Not.Contain "[Number]")
        Assert.That(setClause, Does.Not.Contain "[Id]")

    let row = query { for r in db.GetTable<RecordSetterTable>() do
                      where (r.Id = 1)
                      exactlyOne }
    Assert.That(row.Text,   Is.EqualTo "after")
    Assert.That(row.Number, Is.EqualTo 5)
    Assert.That(row.Id,     Is.EqualTo 1)

// No-op record copy `{ r with Id = r.Id }` (every ctor argument a self-copy, empty change set): the PK
// must still be kept out of SET (YDB rejects assigning a PK column) by assigning only the non-PK columns
// to their own values, rather than re-emitting the full all-column UPDATE.
let UpdateNoOpExcludesPrimaryKey (db : DataConnection) (assertSql : bool) =
    use table = db.CreateLocalTable<RecordSetterTable>()
    table.Insert(fun () -> { Id = 1; Number = 5; Text = "before" }) |> ignore

    table.Update((fun row -> row.Id = 1), (fun row -> { row with Id = row.Id })) |> ignore

    if assertSql then
        let updateSql = nonNull db.LastQuery
        let setClause = setClauseOf updateSql
        Assert.That(setClause, Does.Not.Contain "[Id]")
        Assert.That(setClause, Does.Contain "[Number]")
        Assert.That(setClause, Does.Contain "[Text]")

    let row = query { for r in db.GetTable<RecordSetterTable>() do
                      where (r.Id = 1)
                      exactlyOne }
    Assert.That(row.Text,   Is.EqualTo "before")
    Assert.That(row.Number, Is.EqualTo 5)
    Assert.That(row.Id,     Is.EqualTo 1)

// static let bindings take CompilationMapping sequence numbers ahead of the record fields
[<Table>]
type StaticLetTable =
    { [<PrimaryKey>]
      Id: int
      [<Column>]
      Number: int
      [<Column>]
      Text: string
      [<Column>]
      Note: string }

    static let defaultNote = "note"
    static member DefaultNote = defaultNote

let UpdateWithStaticLet (db : DataConnection) (assertSql : bool) =
    use table = db.CreateLocalTable<StaticLetTable>()
    table.Insert(fun () -> { Id = 1; Number = 5; Text = "before"; Note = StaticLetTable.DefaultNote }) |> ignore

    table.Update((fun row -> row.Id = 1), (fun row -> { row with StaticLetTable.Text = "after" })) |> ignore

    if assertSql then
        let updateSql = nonNull db.LastQuery
        let setClause = setClauseOf updateSql
        Assert.That(setClause, Does.Contain "[Text]")
        Assert.That(setClause, Does.Not.Contain "[Number]")
        Assert.That(setClause, Does.Not.Contain "[Note]")
        Assert.That(setClause, Does.Not.Contain "[Id]")

    let row = query { for r in db.GetTable<StaticLetTable>() do
                      where (r.Id = 1)
                      exactlyOne }
    Assert.That(row.Text,   Is.EqualTo "after")
    Assert.That(row.Note,   Is.EqualTo "note")
    Assert.That(row.Number, Is.EqualTo 5)
    Assert.That(row.Id,     Is.EqualTo 1)

// `{ row with X = v }` passes every other column to the constructor; assigning those is refused by databases when
// the column is an identity (SQL Server) or belongs to the match condition (Oracle)
let private withTwoRows (db : IDataContext) (action : ITable<RecordSetterTable> -> unit) (expected : RecordSetterTable list) =
    use table = db.CreateLocalTable<RecordSetterTable>(
        [ ({ Id = 1; Number = 5; Text = "one" }: RecordSetterTable); { Id = 2; Number = 6; Text = "two" } ])
    action table
    let rows = query { for r in db.GetTable<RecordSetterTable>() do
                       sortBy r.Id }
    Assert.That(rows.ToArray(), Is.EqualTo(box (Array.ofList expected)))

// the last SET of the statement: an upsert or a merge has more text before it
let private onlyNumberIsSet (db : IDataContext) =
    match db with
    | :? DataConnection as connection ->
        let sql = nonNull connection.LastQuery
        let setClause = sql.Substring(sql.LastIndexOf("SET", System.StringComparison.Ordinal))
        Assert.That(setClause, Does.Contain "Number")
        Assert.That(setClause, Does.Not.Contain "Text")
        Assert.That(setClause, Does.Not.Contain "Id")
    | _ -> ()

let MergeRecordCopy (db : IDataContext) =
    withTwoRows db
        (fun table ->
            table
                .Merge()
                .Using([ ({ Id = 1; Number = 7; Text = "source" }: RecordSetterTable) ])
                .OnTargetKey()
                .UpdateWhenMatched(fun (target: RecordSetterTable) source -> { target with Number = source.Number })
                .Merge() |> ignore
            onlyNumberIsSet db)
        [ { Id = 1; Number = 7; Text = "one" }; { Id = 2; Number = 6; Text = "two" } ]

let MergeBySourceRecordCopy (db : IDataContext) =
    withTwoRows db
        (fun table ->
            table
                .Merge()
                .Using([ ({ Id = 1; Number = 7; Text = "source" }: RecordSetterTable) ])
                .OnTargetKey()
                .UpdateWhenNotMatchedBySource(fun (target: RecordSetterTable) -> { target with Number = 8 })
                .Merge() |> ignore
            onlyNumberIsSet db)
        [ { Id = 1; Number = 5; Text = "one" }; { Id = 2; Number = 8; Text = "two" } ]

let InsertOrUpdateRecordCopy (db : IDataContext) (assertSql : bool) =
    withTwoRows db
        (fun table ->
            table.InsertOrUpdate((fun () -> ({ Id = 1; Number = 0; Text = "new" }: RecordSetterTable)), (fun (row: RecordSetterTable) -> { row with Number = 7 })) |> ignore
            if assertSql then onlyNumberIsSet db)
        [ { Id = 1; Number = 7; Text = "one" }; { Id = 2; Number = 6; Text = "two" } ]

let UpdateRecordCopyOverProjection (db : IDataContext) =
    withTwoRows db
        (fun table ->
            table
                .Where(fun row -> row.Id = 1)
                .Select(fun (row: RecordSetterTable) -> { row with Text = "projected" })
                .Update(fun (row: RecordSetterTable) -> { row with Number = 7 }) |> ignore)
        [ { Id = 1; Number = 7; Text = "projected" }; { Id = 2; Number = 6; Text = "two" } ]

let UpdateRecordCopyOverJoin (db : IDataContext) =
    withTwoRows db
        (fun table ->
            table
                .Join(table, (fun row -> row.Id), (fun other -> other.Id + 1),
                    (fun (row: RecordSetterTable) _ -> ({ Id = row.Id; Number = row.Number; Text = "joined" }: RecordSetterTable)))
                .Update(fun (row: RecordSetterTable) -> { row with Number = 7 }) |> ignore)
        [ { Id = 1; Number = 5; Text = "one" }; { Id = 2; Number = 7; Text = "joined" } ]

// at most 20 characters: the generator name gets a prefix, and Oracle 11 allows 30
[<CLIMutable; Table("MutableIdentity")>]
type MutableIdentityRecord =
    { [<PrimaryKey; Identity>]
      Id: int
      [<Column>]
      Number: int
      [<Column(Length = 50)>]
      Text: string }

let UpdateMutableRecordCopy (db : IDataContext) =
    use table = db.CreateLocalTable<MutableIdentityRecord>()
    table.Value((fun r -> r.Number), 5).Value((fun r -> r.Text), "one").Insert() |> ignore

    table.Update(fun (row: MutableIdentityRecord) -> { row with Number = 7 }) |> ignore

    match db with
    | :? DataConnection as connection -> Assert.That(setClauseOf (nonNull connection.LastQuery), Does.Not.Contain "[Id]")
    | _ -> ()

    let row = table.Single()
    Assert.That(row.Number, Is.EqualTo 7)
    Assert.That(row.Text,   Is.EqualTo "one")

// fields without a column cannot be assigned either
[<Table("RecordSetterTable")>]
type RecordWithOtherFields =
    { [<PrimaryKey>]
      Id: int
      [<Column>]
      Number: int
      [<NotColumn>]
      Note: string
      [<Association(ThisKey = "Id", OtherKey = "Id")>]
      Same: RecordSetterTable }

let UpdateRecordCopyWithOtherFields (db : IDataContext) =
    withTwoRows db
        (fun _ ->
            db.GetTable<RecordWithOtherFields>().Update((fun row -> row.Id = 1), (fun (row: RecordWithOtherFields) -> { row with Number = 7 })) |> ignore)
        [ { Id = 1; Number = 7; Text = "one" }; { Id = 2; Number = 6; Text = "two" } ]

[<Table>]
type NameParts =
    { [<PrimaryKey>]
      ID: int
      [<Column(Length = 50)>]
      FirstName: string
      [<Column(Length = 50)>]
      LastName: string
      [<Column(Length = 50)>]
      Title: string }

// a constructor parameter finds its field by position: these names differ in case only
[<Table("NameParts")>]
type FieldsThatDifferInCase =
    { [<PrimaryKey>]
      ID: int
      [<Column("FirstName")>]
      name: string
      [<Column("LastName")>]
      Name: string
      [<Column("Title")>]
      nAME: string }

type InnerName = { First: string; Last: string }

[<Table("NameParts")>]
[<Column("FirstName", "Name.First")>]
[<Column("LastName",  "Name.Last")>]
type RecordInRecord =
    { [<PrimaryKey>]
      ID: int
      Name: InnerName
      [<Column>]
      Title: string }

let private withNamePartsRows (db : IDataContext) (initial : NameParts list) (action : unit -> unit) (expected : NameParts list) =
    use _table = db.CreateLocalTable<NameParts>(initial)
    action ()
    let rows = query { for r in db.GetTable<NameParts>() do
                       sortBy r.ID }
    Assert.That(rows.ToArray(), Is.EqualTo(box (Array.ofList expected)))

let private withNameParts (db : IDataContext) =
    withNamePartsRows db [ { ID = 1; FirstName = "first"; LastName = "last"; Title = "title" } ]

let UpdateFieldsThatDifferInCase (db : IDataContext) =
    let table = db.GetTable<FieldsThatDifferInCase>()
    withNameParts db
        (fun () -> table.Update((fun row -> row.ID = 1), (fun (row: FieldsThatDifferInCase) -> { row with name = "x" })) |> ignore)
        [ { ID = 1; FirstName = "x"; LastName = "last"; Title = "title" } ]
    withNameParts db
        (fun () -> table.Update((fun row -> row.ID = 1), (fun (row: FieldsThatDifferInCase) -> { row with Name = "x" })) |> ignore)
        [ { ID = 1; FirstName = "first"; LastName = "x"; Title = "title" } ]
    withNameParts db
        (fun () -> table.Update((fun row -> row.ID = 1), (fun (row: FieldsThatDifferInCase) -> { row with nAME = "x" })) |> ignore)
        [ { ID = 1; FirstName = "first"; LastName = "last"; Title = "x" } ]

let MergeFieldsThatDifferInCase (db : IDataContext) =
    let source : FieldsThatDifferInCase list = [ { ID = 1; name = "a"; Name = "b"; nAME = "c" }; { ID = 2; name = "a"; Name = "b"; nAME = "c" } ]
    withNameParts db
        (fun () ->
            db.GetTable<FieldsThatDifferInCase>()
                .Merge()
                .Using(source)
                .OnTargetKey()
                .UpdateWhenMatched(fun (target: FieldsThatDifferInCase) source -> { target with Name = source.nAME })
                .InsertWhenNotMatched(fun (source: FieldsThatDifferInCase) -> { source with nAME = "new" })
                .Merge() |> ignore)
        [ { ID = 1; FirstName = "first"; LastName = "c"; Title = "title" }; { ID = 2; FirstName = "a"; LastName = "b"; Title = "new" } ]

let InsertOrUpdateFieldsThatDifferInCase (db : IDataContext) (exists : bool) =
    let id = if exists then 1 else 2
    let first : NameParts = { ID = 1; FirstName = "first"; LastName = "last"; Title = "title" }
    withNamePartsRows db [ first ]
        (fun () ->
            db.GetTable<FieldsThatDifferInCase>()
                .InsertOrUpdate(
                    (fun () -> ({ ID = id; name = "a"; Name = "b"; nAME = "c" }: FieldsThatDifferInCase)),
                    (fun (row: FieldsThatDifferInCase) -> { row with Name = "x" })) |> ignore)
        (if exists then [ { first with LastName = "x" } ] else [ first; { ID = 2; FirstName = "a"; LastName = "b"; Title = "c" } ])

let InsertFromQueryFieldsThatDifferInCase (db : IDataContext) =
    let first : NameParts = { ID = 1; FirstName = "first"; LastName = "last"; Title = "title" }
    withNamePartsRows db [ first ]
        (fun () ->
            let table = db.GetTable<FieldsThatDifferInCase>()
            // without the filter Firebird 2.5 also reads the rows that it inserts, and never ends
            table.Where(fun row -> row.ID = 1).Insert(table, (fun (row: FieldsThatDifferInCase) -> { row with ID = row.ID + 1 })) |> ignore)
        [ first; { first with ID = 2 } ]

let private updateRecordInRecord (db : IDataContext) (assertSql : bool) (update : IQueryable<RecordInRecord> -> int) (title : string) =
    withNameParts db
        (fun () ->
            db.GetTable<RecordInRecord>().Where(fun row -> row.ID = 1) |> update |> ignore

            match db with
            | :? DataConnection as connection when assertSql ->
                let setClause = setClauseOf (nonNull connection.LastQuery)
                Assert.That(setClause, Does.Contain "[Title]")
                Assert.That(setClause, Does.Not.Contain "[ID]")
                Assert.That(setClause.Contains "[LastName]", Is.EqualTo((title = "title")))
            | _ -> ())
        [ { ID = 1; FirstName = "first"; LastName = "last"; Title = title } ]

// the inner record is one constructor argument for two columns; without a change all three columns stay in SET
let UpdateRecordInRecord (db : IDataContext) (assertSql : bool) =
    updateRecordInRecord db assertSql (fun rows -> rows.Update(fun (row: RecordInRecord) -> { row with Title = "x" })) "x"
    updateRecordInRecord db assertSql (fun rows -> rows.Update(fun (row: RecordInRecord) -> { row with Title = row.Title })) "title"

let MergeRecordInRecordOfOtherRow (db : IDataContext) =
    let first : NameParts = { ID = 1; FirstName = "first"; LastName = "last"; Title = "title" }
    let second : NameParts = { ID = 2; FirstName = "second"; LastName = "end"; Title = "other" }
    withNamePartsRows db [ first; second ]
        (fun () ->
            let rows = db.GetTable<RecordInRecord>()
            rows
                .Merge()
                .Using(rows)
                .On(fun (target: RecordInRecord) (source: RecordInRecord) -> target.ID = source.ID + 1)
                .UpdateWhenMatched(fun (target: RecordInRecord) source -> { target with Name = source.Name })
                .Merge() |> ignore)
        [ first; { second with FirstName = "first"; LastName = "last" } ]
