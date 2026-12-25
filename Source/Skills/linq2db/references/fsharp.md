# F# (linq2db.FSharp)

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if the code is F#.

- Add `linq2db.FSharp` and call `.UseFSharp()` (namespace `LinqToDB.FSharp`) on `DataOptions`, after `UseMappingSchema`
  if you set one: it combines its own mapping schema with the current one.
- Then F# records map and project, `'T option` / `'T voption` columns store `None` as `NULL`, `.IsSome` / `.IsNone` /
  `.Value` translate to `IS NOT NULL` / `IS NULL` / the column, and single-case scalar unions
  (`type UserId = UserId of int`) map to the wrapped value.
- `query { ... }` expressions and `IQueryable` methods (`.Where(fun x -> ...)`) translate like C# LINQ. `Seq.filter` /
  `Seq.map` on a table take compiled closures: they read every row and filter on the client. Use `Seq` only to
  materialize (`|> Seq.toList`).
- `dotnet linq2db scaffold --target-language f#` generates an F# data model.

```fsharp
open LinqToDB
open LinqToDB.Data
open LinqToDB.FSharp
open LinqToDB.Mapping

[<Table("Person")>]
type Person = { [<PrimaryKey>] Id: int; [<Column>] Name: string; [<Column>] Nick: string option }

use db = new DataConnection(DataOptions().UsePostgreSQL(cs).UseFSharp())
let named = query { for p in db.GetTable<Person>() do where p.Nick.IsSome; select p } |> Seq.toList
```
