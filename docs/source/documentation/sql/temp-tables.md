---
uid: Temp-Tables
---
# Temporary Tables

A temporary table keeps rows for a while, visible only to your connection. Use one

- to join a long list from your program to a table, instead of a `Contains` with thousands of values,
- to compute expensive rows once and read them in several statements.

`CreateTempTable` creates the table, fills it, and drops it when you dispose it. The result is an `ITable<T>`, so it works in queries like any other table.

[!include[](~/samples/temp-tables/rows.md)]

The rows are sent with [bulk copy](bulk-copy.md), so its options apply.

## From a query

`IntoTempTable` fills the table from a query, with `INSERT ... SELECT` in the database:

[!include[](~/samples/temp-tables/query.md)]

`CreateTempTable` takes a list, a query, or nothing for an empty table; `IntoTempTable` takes a list or a query. Each has an `Async` version. `Insert` and `Copy` add rows later.

## Columns

The columns come from the mapping of `T`. An anonymous type has none, so a string column gets the largest type of the database, which it may not be able to index. Describe the columns that matter in the call:

[!code-csharp[](~/../samples/CSharp/Snippets/TempTables.cs#mapping)]

## Kinds of tables

`TableOptions.IsTemporary`, the default, creates the usual kind of the database. The other options ask for a specific one, or allow for a table that exists already:

[!code-csharp[](~/../samples/CSharp/Snippets/TempTables.cs#options)]

| Database | Default |
|---|---|
| ClickHouse, DuckDB, Informix, MySQL, MariaDB, PostgreSQL, SQLite | A temporary table of the session |
| SQL Server, SAP ASE | `#Name` |
| SAP HANA | A local temporary table, `#Name` |
| DB2 | A declared temporary table in the schema `SESSION` |
| Firebird, Oracle | A global temporary table: the rows are yours, but the table is visible to everyone |
| YDB | A temporary table of the session |
| Access, SQL Server Compact | None. An ordinary table is created and dropped |

Where the table is visible to others, two sessions that use the same name at the same time get in each other's way. Without a name, Linq To DB uses the one from the mapping of `T`, so choose a unique one there.

## Pitfalls

- **Keep one connection.** The table belongs to it. `DataConnection` keeps its connection until you dispose it. `DataContext` closes it after every query, so call `SetKeepConnectionAlive(true)` or start a transaction first.
- **Dispose the table**, with `using` as in the samples. Connection pools keep connections open, so a table that isn't dropped can turn up again later.
- **Statistics.** Databases know little about a new table. If the plan of a join is bad, add an index with `db.Execute(...)` after you fill it.
