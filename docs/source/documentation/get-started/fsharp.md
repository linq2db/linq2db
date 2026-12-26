# F\#

Linq To DB works with F# query expressions and with the LINQ methods. Most examples in this documentation have an F# version: choose *F#* above the code.

## Set up

Add the package `linq2db.FSharp` beside `linq2db` and the ADO.NET provider, and call `UseFSharp()`:

[!code-fsharp[](~/../samples/FSharp/Snippets/FSharpPage.fs#setup)]

Without `UseFSharp()`, records work only partly, and `option` columns don't work. If you also set a mapping schema, call `UseMappingSchema` before `UseFSharp()`, as it replaces what was set earlier.

## Records

[!code-fsharp[](~/../samples/FSharp/Snippets/FSharpPage.fs#record)]

An association is a member, not a field. It exists for queries only, so it has no value to return. Records of related tables are declared together with `and`.

As the record has no field for the associated rows, `LoadWith` can't fill it. Select what you need instead, see [Eager loading](../sql/eager-loading.md).

## Options

A field of type `option` or `voption` is a column that can be `NULL`:

[!code-fsharp[](~/../samples/FSharp/Snippets/FSharpPage.fs#options)]

`IsSome`, `IsNone` and `Value`, and the functions `Option.isSome`, `Option.isNone` and `Option.get`, become SQL. In SQL, `Value` is the column itself. For a row with `NULL`, it therefore returns the default of the type, such as `0`, and doesn't fail.

## Unions with one case

A union with one case is stored as the value in it:

[!code-fsharp[](~/../samples/FSharp/Snippets/FSharpPage.fs#union)]

If the column can be `NULL`, use an `option` of the union, here `Email option`.

## Asynchronous code

[!code-fsharp[](~/../samples/FSharp/Snippets/FSharpPage.fs#async)]

## Changing data

`Insert`, `Update` and `Delete` take a record. To change some columns, use `Set`: it also works for many rows. See [Insert, update, delete, upsert](../sql/changing-data.md).

## Good to know

- Use `leftOuterJoin` for a left join, see [Joins](../sql/join-operators.md).
- The fields of an anonymous record are sorted by name, and so are the columns in the SQL.
- In a query, convert numbers yourself, as everywhere in F#: `decimal i.Quantity * i.UnitPrice`.
- `Sql.Expr` can't read an interpolated string inside a query. Use a [format string](../how-to/teach-linq2db-convert-custom-net-code-to-sql.md#sql-in-one-query).

The [command-line tool](../cli/scaffold.md#f) can generate the records from a database.
