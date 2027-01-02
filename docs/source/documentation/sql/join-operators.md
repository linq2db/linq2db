# Joins

LINQ has its own `join`, and an [association](../how-to/associations.md) often makes a join unnecessary. For the rest Linq To DB adds `InnerJoin`, `LeftJoin`, `RightJoin` and `FullJoin`, which take the join condition as a lambda.

| SQL | Write |
|---|---|
| [`INNER JOIN`](#inner-join) | `join ... on ... equals ...`, or `InnerJoin(condition)` |
| [`LEFT JOIN`](#left-join) | `LeftJoin(condition)` |
| [`RIGHT JOIN`](#right-and-full-join) | `RightJoin(condition)` |
| [`FULL JOIN`](#right-and-full-join) | `FullJoin(condition)` |
| [`CROSS JOIN`](#cross-join) | a second `from` |
| [`CROSS APPLY`, `OUTER APPLY`, `LATERAL`](#apply-and-lateral) | a second `from` over a query that uses the first one |

The samples query a [small shop](../get-started/sample-model.md): products and their categories, customers and their orders.

## Inner join

[!include[](~/samples/joins/inner.md)]

To join on several columns, compare two objects. In C# their members need the same names and types.

[!include[](~/samples/joins/composite-key.md)]

`join` can only compare for equality. `InnerJoin` takes any condition:

[!include[](~/samples/joins/inner-method.md)]

`from p in db.Products.Where(p => ...)` is the same join.

## Left join

[!include[](~/samples/joins/left.md)]

Columns of the joined table are `NULL` where nothing matched. A column that isn't nullable then reads as the default value of its type, so cast it, as `OrderId` above, to tell "no order" from "order 0".

The LINQ spelling with `DefaultIfEmpty` gives the same SQL:

[!include[](~/samples/joins/left-linq.md)]

So does the `LeftJoin` operator that .NET 10 added to LINQ. It takes the two keys instead of a condition:

[!include[](~/samples/joins/left-operator.md)]

### Conditions on the joined table

A condition on the joined table belongs into the join, not into `where`:

[!include[](~/samples/joins/left-filter.md)]

With `where o.Status == OrderStatus.Shipped` the customers without orders disappear: their status is `NULL`, which is not equal to anything. The query is then an inner join.

To find the rows without a match, ask for them with `Any`:

[!include[](~/samples/joins/not-matched.md)]

## Right and full join

`RightJoin` keeps every row of the table it is called on, `FullJoin` those of both. The columns that can be missing are now also those of the first table.

[!include[](~/samples/joins/right.md)]

[!include[](~/samples/joins/full.md)]

MySQL, MariaDB, Access (except with `LibRed.Ado`), SQL Server Compact and SAP ASE have no `FULL JOIN`, and SQLite has `RIGHT JOIN` and `FULL JOIN` since 3.39. Linq To DB doesn't check that: the database reports the error.

## Cross join

[!include[](~/samples/joins/cross.md)]

## APPLY and LATERAL

When the second `from` needs the first one for more than a condition, such as a `Take` per row, SQL calls it `CROSS APPLY` or `LATERAL`:

[!include[](~/samples/joins/lateral.md)]

Add `DefaultIfEmpty()` after `Take` to keep the customers without orders (`OUTER APPLY`, `LEFT JOIN LATERAL`).

| Database | `APPLY` / `LATERAL` |
|---|---|
| SQL Server, SAP HANA, DuckDB, SQL Server Compact | yes |
| PostgreSQL | since 9.3 |
| MySQL | since 8.0; not MariaDB |
| Oracle | since 12c |
| Firebird | since 4.0 |
| Access | with the LibRed engine only |
| ClickHouse, DB2, Informix, SAP ASE, SQLite, YDB | no |

On a database without it, Linq To DB rewrites the query, for example with `ROW_NUMBER`, if it can, and otherwise throws `Provider does not support CROSS/OUTER/LATERAL joins.`
