[<DocsSamples.Article("custom-sql")>]
module DocsSamples.FSharp.Articles.CustomSql

open System
open System.Linq
open LinqToDB
open LinqToDB.SqlQuery
open DocsSamples
open DocsSamples.FSharp

[<FSharpSample("inline")>]
let inlineSql (db: ShopDb) : IQueryable =
    // <sample inline>
    let query =
        query {
            for c in db.Customers do
            select {| Name = c.Name
                      Sound = Sql.Expr<string>(RawSqlString "SOUNDEX({0})", c.Name) |}
        }
    // </sample>

    query

// <sample function>
type Functions =
    [<Sql.Function("GREATEST", ServerSideOnly = true)>]
    [<Sql.Function(ProviderName.SQLite, "MAX", ServerSideOnly = true)>]
    static member Greatest(first: decimal, second: decimal) : decimal =
        raise (InvalidOperationException "Only for queries.")
// </sample>

[<FSharpSample("function")>]
let func (db: ShopDb) : IQueryable =
    // <sample function>

    let query =
        query {
            for p in db.Products do
            select {| Name = p.Name
                      Price = Functions.Greatest(p.Price, 50m) |}
        }
    // </sample>

    query

// <sample expression>
type Patterns =
    [<Sql.Expression(ProviderName.PostgreSQL, "{0} ~ {1}",
        ServerSideOnly = true, IsPredicate = true, Precedence = Precedence.Comparison)>]
    [<Sql.Expression(ProviderName.MySql, "{0} REGEXP {1}",
        ServerSideOnly = true, IsPredicate = true, Precedence = Precedence.Comparison)>]
    [<Sql.Expression(ProviderName.Oracle, "REGEXP_LIKE({0}, {1})",
        ServerSideOnly = true, IsPredicate = true)>]
    static member Matches(value: string, pattern: string) : bool =
        raise (InvalidOperationException "Only for queries.")
// </sample>

[<FSharpSample("expression")>]
let expression (db: ShopDb) : IQueryable =
    // <sample expression>

    let query =
        query {
            for p in db.Products do
            where (Patterns.Matches(p.Name, "^M.*r$"))
            select {| Id = p.Id; Name = p.Name |}
        }
    // </sample>

    query
