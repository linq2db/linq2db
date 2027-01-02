---
uid: Output
---
# OUTPUT and RETURNING

Many databases can return the rows that a statement changed: SQL Server with `OUTPUT`, others with `RETURNING`. It saves a second query, and nobody else can change the rows in between. In Linq To DB these are the methods with `WithOutput` in their name.

## Insert

`InsertWithOutput` returns the inserted row with everything the database filled in, such as identity values, defaults and computed columns.

[!include[](~/samples/output/insert.md)]

It also takes an object, `db.Products.InsertWithOutput(product)`, and a query as the source. The last argument chooses what to return:

[!include[](~/samples/output/insert-query.md)]

## Update

`UpdateWithOutput` gives you the row before and after the change:

[!include[](~/samples/output/update.md)]

## Delete

[!include[](~/samples/output/delete.md)]

## Merge

`MergeWithOutput` ends a [merge](xref:Merge) and returns the action (`INSERT`, `UPDATE` or `DELETE`) with the row before and after it. Firebird doesn't return the action, and DuckDB and PostgreSQL 17 don't return the row before it.

[!include[](~/samples/output/merge.md)]

## Into a table

`InsertWithOutputInto`, `UpdateWithOutputInto`, `DeleteWithOutputInto` and `MergeWithOutputInto` write the rows to a table instead of returning them, for example to a history table or a [temporary table](temp-tables.md). Only SQL Server has this.

## In a query

On PostgreSQL, `InsertWithOutputQuery` makes the inserted rows the source of a query. You can join them to other tables and read them in the same statement (`WITH ... AS (INSERT ... RETURNING ...) SELECT ...`).

## Supported databases

| Database | Insert | Update | Old values of an update | Delete | Merge |
|---|---|---|---|---|---|
| DuckDB | yes | yes | no | yes | yes |
| Firebird 5 | yes | yes | yes | yes | yes |
| Firebird 2.5 to 4 | one row | one row | yes | one row | one row, from version 3 |
| MariaDB | yes | no | no | yes | no |
| PostgreSQL | yes | yes | from version 18 | yes | from version 17 |
| SQL Server | yes | yes | yes | yes | yes |
| SQLite | yes, from 3.35 | yes, from 3.35 | no | yes, from 3.35 | no |
| YDB | yes, columns only | yes, columns only | no | yes, columns only | no |

"Columns only": the output can't contain expressions. Other databases have none of these methods. Use `InsertWithInt32Identity` there for a generated key.

## Pitfalls

- **Nothing happens until you read the result.** The methods that can change many rows return a query. Without `ToList()`, `foreach` or `ToArrayAsync()` the statement is never sent, and reading the result twice sends it twice.
- **SQL Server refuses `OUTPUT` on a table with enabled triggers.** Use the `Into` methods there.
- **Triggers may still change the row.** SQL Server returns the values the statement wrote, not those a trigger changes afterwards.
