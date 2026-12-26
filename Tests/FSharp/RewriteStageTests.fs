module Tests.FSharp.RewriteStageTests

open System
open System.Linq
open System.Linq.Expressions

open LinqToDB
open LinqToDB.Mapping

open Tests.FSharp.Models

type ChildRow =
    { ParentID : int
      ChildID : int
      Total : int }

// F# converts a lambda to an expression tree only when it is a method argument.
type private Lambda =
    static member Of (e: Expression<Func<'a, 'b, 'c>>) = e

type ChildExtensions =
    [<ExpressionMethod("SiblingCountImpl")>]
    static member SiblingCount (_child: Child, _children: IQueryable<Child>) : int =
        raise (InvalidOperationException())

    static member SiblingCountImpl () : Expression<Func<Child, IQueryable<Child>, int>> =
        Lambda.Of(fun (child: Child) (children: IQueryable<Child>) -> children.Count(fun c -> c.ParentID = child.ParentID))

[<NoComparison; Table("Parent")>]
type ParentWithChildren =
    { [<PrimaryKey>] ParentID : int
      [<Association(QueryExpressionMethod = "ChildrenImpl")>] Children : IQueryable<Child> }

    static member ChildrenImpl () : Expression<Func<ParentWithChildren, IDataContext, IQueryable<Child>>> =
        Lambda.Of(fun (parent: ParentWithChildren) (db: IDataContext) -> db.GetTable<Child>().Where(fun c -> c.ParentID = parent.ParentID))

// The record's fields are written out of declaration order, which F# compiles to a block, and the query is held
// in a variable, so it joins the tree only when the outer query is exposed.
let CapturedQueryWithReorderedRecord (db: IDataContext) =
    let rows = query {
        for c in db.GetTable<Child>() do
        select { Total = c.ParentID + c.ChildID; ChildID = c.ChildID; ParentID = c.ParentID }
    }

    (query {
        for r in rows do
        select (r.ChildID, r.Total, rows.Count(fun x -> x.ParentID = r.ParentID))
    }).ToArray()

// `min` is captured by the inner query and `p` by the lambda nested in it.
let CapturedQueryWithCorrelatedLambda (db: IDataContext, min: int) =
    let parents = query {
        for p in db.GetTable<Parent>() do
        where (db.GetTable<Child>().Any(fun c -> c.ParentID = p.ParentID && c.ChildID > min))
        select { Total = 0; ChildID = 0; ParentID = p.ParentID }
    }

    (query {
        for p in db.GetTable<Parent>() do
        where (parents.Any(fun x -> x.ParentID = p.ParentID))
        select p.ParentID
    }).ToArray()

let ExpressionMethodWithCorrelatedLambda (db: IDataContext) =
    (query {
        for c in db.GetTable<Child>() do
        select (c.ChildID, ChildExtensions.SiblingCount(c, db.GetTable<Child>()))
    }).ToArray()

let AssociationQueryWithCorrelatedLambda (db: IDataContext) =
    (query {
        for p in db.GetTable<ParentWithChildren>() do
        select (p.ParentID, p.Children.Count())
    }).ToArray()

type ChildLimit () =
    member val Min = 0 with get, set

// Keeps the parents with a child above the limit, which the filter reads again on every execution.
let ParentFilterSchema (limit: ChildLimit, asFunction: bool) =
    let schema  = MappingSchema()
    let builder = FluentMappingBuilder(schema)
    let entity  = builder.Entity<Parent>()
    // schemas that differ only in the captured limit share cached queries (#6235), so each gets its own key
    let key     = System.Guid.NewGuid().ToString()

    if asFunction then
        entity.HasQueryFilter(key, fun (q: IQueryable<Parent>) (db: IDataContext) ->
            let min = limit.Min
            q.Where(fun p -> db.GetTable<Child>().Any(fun c -> c.ParentID = p.ParentID && c.ChildID > min)))
        |> ignore
    else
        entity.HasQueryFilter(key, fun (p: Parent) (db: IDataContext) ->
            db.GetTable<Child>().Any(fun c -> c.ParentID = p.ParentID && c.ChildID > limit.Min))
        |> ignore

    builder.Build() |> ignore
    schema

let LoadParents (db: IDataContext) =
    (query {
        for p in db.GetTable<Parent>() do
        select p.ParentID
    }).ToArray()
