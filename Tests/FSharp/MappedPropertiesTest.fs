module Tests.FSharp.MappedPropertiesTest

open System
open System.Linq
open System.Linq.Expressions
open LinqToDB
open LinqToDB.Mapping
open NUnit.Framework
open Tests
open Tests.Tools

[<Table("R")>]
[<Sealed>]
type RowClass() =
    [<PrimaryKey>]
    member val MetadataVersion = 0 with get, set
    [<Column>]
    member val DictionaryKey = 0 with get, set

[<Table("R")>]
[<CLIMutable>]
[<NoComparison; NoEquality>]
type RowRecord =
    { [<PrimaryKey>]
      MetadataVersion: int
      [<Column>]
      DictionaryKey: int }

let InsertAndSelectObject(db : IDataContext) =
    use table = db.CreateLocalTable<RowClass>()
    let row = RowClass(MetadataVersion = 2, DictionaryKey = 5)
    db.Insert row |> ignore
    let selectedRow = query {
        for row in table do
        select row
        exactlyOne
    }
    Assert.That(selectedRow.MetadataVersion, Is.EqualTo row.MetadataVersion)
    Assert.That(selectedRow.DictionaryKey, Is.EqualTo row.DictionaryKey)

let InsertAndSelectRecord(db : IDataContext) =
    use table = db.CreateLocalTable<RowRecord>()
    let row = { MetadataVersion = 2; DictionaryKey = 5 }
    db.Insert row |> ignore
    let selectedRow = query {
        for row in table do
        select row
        exactlyOne
    }
    Assert.That(selectedRow.MetadataVersion, Is.EqualTo row.MetadataVersion)
    Assert.That(selectedRow.DictionaryKey, Is.EqualTo row.DictionaryKey)

// F# converts a lambda to an expression tree only when it is a method argument.
type private Lambda =
    static member Of (e: Expression<Func<'a, 'b, 'c>>) = e

[<Table("FSCountedProduct")>]
type CountedProduct() =
    [<PrimaryKey>]
    member val Id = 0 with get, set
    [<Column>]
    member val CategoryId = 0 with get, set

[<Table("FSCountedCategory")>]
type CountedCategory() =
    [<PrimaryKey>]
    member val Id = 0 with get, set

    [<ExpressionMethod("ProductCountImpl", IsColumn = true)>]
    member val ProductCount = 0 with get, set

    static member ProductCountImpl() : Expression<Func<CountedCategory, IDataContext, int>> =
        Lambda.Of(fun (c: CountedCategory) (db: IDataContext) -> db.GetTable<CountedProduct>().Count(fun p -> p.CategoryId = c.Id))

let CalculatedColumnWithNestedLambda (db: IDataContext) =
    use _categories = db.CreateLocalTable<CountedCategory>()
    use _products   = db.CreateLocalTable<CountedProduct>()

    db.Insert(CountedCategory(Id = 1))                  |> ignore
    db.Insert(CountedCategory(Id = 2))                  |> ignore
    db.Insert(CountedProduct(Id = 1, CategoryId = 1))   |> ignore
    db.Insert(CountedProduct(Id = 2, CategoryId = 1))   |> ignore

    db.GetTable<CountedCategory>().ToArray()
    |> Array.map (fun c -> sprintf "%d:%d" c.Id c.ProductCount)
    |> Array.sort

type ParentChildMethods =
    [<ExpressionMethod("ChildrenOfImpl")>]
    static member ChildrenOf (_parentId: int, _db: IDataContext) : IQueryable<Tests.Model.Child> =
        raise (InvalidOperationException())

    static member ChildrenOfImpl () : Expression<Func<int, IDataContext, IQueryable<Tests.Model.Child>>> =
        Lambda.Of(fun (parentId: int) (db: IDataContext) -> db.GetTable<Tests.Model.Child>().Where(fun c -> c.ParentID = parentId))

    [<ExpressionMethod("HasChildImpl")>]
    static member HasChild (_parentId: int, _children: IQueryable<Tests.Model.Child>) : bool =
        raise (InvalidOperationException())

    static member HasChildImpl () : Expression<Func<int, IQueryable<Tests.Model.Child>, bool>> =
        Lambda.Of(fun (parentId: int) (children: IQueryable<Tests.Model.Child>) -> children.Any(fun c -> c.ParentID = parentId))

[<NoComparison; Table("Parent")>]
type ParentWithMethodAssociation =
    { [<PrimaryKey>] ParentID : int
      [<Association(QueryExpressionMethod = "ChildrenImpl")>] Children : IQueryable<Tests.Model.Child> }

    static member ChildrenImpl () : Expression<Func<ParentWithMethodAssociation, IDataContext, IQueryable<Tests.Model.Child>>> =
        Lambda.Of(fun (parent: ParentWithMethodAssociation) (db: IDataContext) -> ParentChildMethods.ChildrenOf(parent.ParentID, db))

let AssociationQueryUsingExpressionMethod (db: IDataContext) =
    (query {
        for p in db.GetTable<ParentWithMethodAssociation>() do
        select (p.ParentID, p.Children.Count())
    }).ToArray()

// Holds a query that the caller assigns once it has a context.
type CapturedChildren() =
    member val Query : IQueryable<Tests.Model.Child> = Enumerable.Empty<Tests.Model.Child>().AsQueryable() with get, set

    member this.Capture (db: IDataContext) =
        this.Query <- query {
            for c in db.GetTable<Tests.Model.Child>() do
            where (db.GetTable<Tests.Model.Child>().Any(fun x -> x.ParentID = c.ParentID && x.ChildID > 20))
            select c
        }

[<NoComparison; NoEquality; Table("Parent")>]
type ParentWithCapturedAssociation =
    { [<PrimaryKey>] ParentID : int
      Children : seq<Tests.Model.Child> }

let CapturedQueryAssociationSchema (captured: CapturedChildren) =
    let schema  = MappingSchema()
    let builder = FluentMappingBuilder(schema)
    builder
        .Entity<ParentWithCapturedAssociation>()
        .Association<Tests.Model.Child>(
            (fun (p: ParentWithCapturedAssociation) -> p.Children),
            (fun (p: ParentWithCapturedAssociation) (db: IDataContext) -> captured.Query.Where(fun c -> c.ParentID = p.ParentID)))
    |> ignore
    builder.Build() |> ignore
    schema

let AssociationQueryUsingCapturedQuery (db: IDataContext) =
    (query {
        for p in db.GetTable<ParentWithCapturedAssociation>() do
        select (p.ParentID, p.Children.Count())
    }).ToArray()

let ExpressionMethodQueryFilterSchema () =
    let schema  = MappingSchema()
    let builder = FluentMappingBuilder(schema)
    builder
        .Entity<Tests.Model.Parent>()
        .HasQueryFilter(fun (p: Tests.Model.Parent) (db: IDataContext) -> ParentChildMethods.HasChild(p.ParentID, db.GetTable<Tests.Model.Child>()))
    |> ignore
    builder.Build() |> ignore
    schema

let CapturedQueryFilterSchema (captured: CapturedChildren) =
    let schema  = MappingSchema()
    let builder = FluentMappingBuilder(schema)
    // schemas that differ only in the captured instance share cached queries (#6235), so each gets its own key
    builder
        .Entity<Tests.Model.Parent>()
        .HasQueryFilter(
            string (Guid.NewGuid()),
            fun (p: Tests.Model.Parent) (db: IDataContext) -> captured.Query.Select(fun c -> c.ParentID).Contains(p.ParentID))
    |> ignore
    builder.Build() |> ignore
    schema

let LoadFilteredParentIds (db: IDataContext) =
    (query {
        for p in db.GetTable<Tests.Model.Parent>() do
        select p.ParentID
    }).ToArray()
