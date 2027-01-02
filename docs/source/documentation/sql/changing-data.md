---
uid: Changing-Data
---
# Insert, Update, Delete and Upsert

Linq To DB doesn't track changes. A method here sends its SQL when you call it, usually one statement, and most return the number of rows the database reports. All of them have an `Async` version.

The samples change a [small shop](../get-started/sample-model.md): products and their stock, customers and their orders.

| To change | Use |
|---|---|
| One object | `db.Insert(obj)`, `db.Update(obj)`, `db.Delete(obj)` |
| Rows chosen by a query, in the database | [`Set(...).Update()`](#update), [`Delete()`](#delete), [`Into(...).Insert()`](#insert) |
| One row that may exist already | [`Upsert`](#upsert) |
| Many new rows | [Bulk copy](bulk-copy.md) |
| Rows of one table to match another source, deletes included | [Merge](xref:Merge) |

To get the changed rows back, see [OUTPUT and RETURNING](output.md).

## Insert

`Insert` writes all columns of an object, except identity columns and those marked with `SkipOnInsert`. `InsertWithInt32Identity`, `InsertWithInt64Identity` and `InsertWithIdentity` also return the generated key. They don't put it into the object.

[!include[](~/samples/changing-data/insert.md)]

Name the columns with `Value` to leave some to the database's defaults, or to compute them there:

[!include[](~/samples/changing-data/insert-values.md)]

`Value` returns a new object. Chain the calls, or keep the result: a call whose result is ignored has no effect.

A query can be the source. No row leaves the database:

[!include[](~/samples/changing-data/insert-query.md)]

## Update

`Update` with an object finds the row by its primary key and writes all other columns, whether they changed or not.

[!include[](~/samples/changing-data/update.md)]

`Update` of the table takes a lambda that leaves columns out (`Ignore`) or computes them (`Set`):

[!include[](~/samples/changing-data/update-ignore.md)]

To change rows without reading them first, filter them and name the columns. The filter can use associations:

[!include[](~/samples/changing-data/update-set.md)]

Decide on columns at run time by keeping the result of `Set`:

[!code-csharp[](~/../samples/CSharp/Snippets/ChangingData.cs#set)]

## Delete

`Delete` with an object deletes by primary key, or compares every column if there is none, and `Delete` on a query deletes the rows the query returns:

[!include[](~/samples/changing-data/delete.md)]

`Truncate` empties a table with `TRUNCATE TABLE`, or with `DELETE` on Access, Firebird, SAP HANA, SQL Server Compact, SQLite and YDB. It also restarts the identity column, except on Informix, SAP HANA and YDB. With `resetIdentity: false` the column goes on counting; SQL Server and MySQL need a `DELETE` for that, which is slow for a big table.

## Upsert

`Upsert` inserts a row, or updates it when the key exists already. Without a lambda it writes all columns in both cases. The lambda changes that:

[!include[](~/samples/changing-data/upsert.md)]

> [!IMPORTANT]
> `Upsert` of one object fails if the primary key is an identity column, because the insert can't write the key. Name other columns with `Match`, where the database has `MERGE` (see below), or use `Insert` and `Update`.

| In the lambda | |
|---|---|
| `Match((target, source) => ...)` | The columns that identify a row, instead of the primary key |
| `Insert(i => ...)`, `Update(u => ...)` | `Set`, `Ignore` and `When` for one of the two cases |
| `Set`, `Ignore` | For both |
| `SkipInsert()`, `SkipUpdate()` | Only update, or only insert |

It also takes a list or a query. `Match` or an empty lambda (`u => u`) is required then:

[!include[](~/samples/changing-data/upsert-many.md)]

How it runs depends on the database:

| Database | One object, by primary key | List, query, other `Match`, `SkipInsert`, `Insert(i => i.When(...))` |
|---|---|---|
| DB2, Oracle, Firebird | `MERGE` | `MERGE` |
| SQL Server 2008 and later | `MERGE` | `MERGE` |
| DuckDB | `ON CONFLICT` | `MERGE` |
| PostgreSQL | `ON CONFLICT` from 9.5, several commands before | `MERGE`, from 15 |
| SAP ASE | `UPDATE` and `INSERT` in one command | `MERGE` |
| Informix | several commands | `MERGE` |
| MySQL, MariaDB | `ON DUPLICATE KEY UPDATE` | no |
| SQLite | `ON CONFLICT` | no |
| SAP HANA | `UPSERT` when both cases write the same, otherwise several commands | no |
| Access, SQL Server Compact | several commands | no |
| ClickHouse, YDB | no | no |

"Several commands" means an `UPDATE`, then an `INSERT` when it found no row. Another session can get in between, so run it in a transaction, or forbid it with the option `LinqOptions.UpsertEmulationPolicy`.

`When` changes some of this:

- With `Update(u => u.When(...))`, MySQL, MariaDB, SAP ASE and SAP HANA need several commands too: a `SELECT`, then the `UPDATE` or the `INSERT`.
- A `MERGE` with `When` doesn't work on Informix and Firebird 2.5.

`InsertOrReplace` and `InsertOrUpdate` do the same for a single row, with the same limit for identity columns. They are older and stay supported. New code should use `Upsert`.

## Pitfalls

- **An update or delete without a filter changes the whole table.** `db.Orders.Delete()` is valid.
- **`db.Update(obj)` writes what the object holds.** An object with only some members filled overwrites the other columns with defaults. Use `Set` instead.
- **Two users who update the same row.** The last one wins, unless you check a version column: see `UpdateOptimistic` and `DeleteOptimistic` in `LinqToDB.Concurrency`.
- **Several statements are not one transaction.** Call `db.BeginTransaction()` around those that belong together.
