---
uid: CTE
---
# Common Table Expressions (CTE)

A common table expression is a named sub-query in front of a statement. Use one

- to read the same sub-query more than once without repeating its SQL,
- to split a long query into named steps,
- to walk a hierarchy: a recursive CTE reads its own rows.

Any query becomes a CTE with `AsCte`. It returns an `IQueryable`, so it is used like a table.

[!include[](~/samples/cte/simple.md)]

`Totals` is read twice, in the `FROM` clause and for the average, and written once. The name is optional: without one Linq To DB makes it up.

The samples query a [small shop](../get-started/sample-model.md): products and their categories, customers and their orders.

## CTEs that read each other

A CTE can read another one. Linq To DB puts them in the order the database needs; they must not refer to each other in a circle.

[!include[](~/samples/cte/chained.md)]

## Recursive CTEs

A recursive CTE is a `Concat` of two queries: one that finds the first rows, and one that joins the rows found so far. `GetCte` passes those rows to a lambda. Its type parameter is the type of a row, so it needs a type with a name.

[!include[](~/samples/cte/recursive.md)]

Write both parts with the same members. The recursion ends when the second query finds no more rows, so data that contains a circle never ends, unless the database stops it: SQL Server does after 100 levels. Databases also restrict what the second query may contain, such as grouping or outer joins, and report it when the query runs.

## Materialization

PostgreSQL, SQLite and DuckDB decide on their own whether a CTE is computed once or merged into the statement. ClickHouse merges it. `IsMaterialized()` asks for the first, `IsMaterialized(false)` for the second.

[!include[](~/samples/cte/materialized.md)]

It takes effect on PostgreSQL 12, SQLite 3.35, ClickHouse 26.3 and DuckDB. ClickHouse also needs the setting `enable_materialized_cte`, and ignores the keyword without it. The SQL for SQLite and ClickHouse is the same for older versions, which refuse it. `IsMaterialized(false)` does nothing on ClickHouse, and other databases ignore both.

## CTE, sub-query or temporary table

- A CTE that is read once is no faster than a sub-query. It is only easier to read.
- Some databases, such as SQL Server and ClickHouse, compute a CTE again each time the statement reads it. Rows that are expensive to compute and used several times, or by several statements, belong into a temporary table.

## Supported databases

| Database | From version |
|---|---|
| ClickHouse | |
| DB2 | |
| DuckDB | |
| Firebird | |
| Informix | 14.10 |
| MySQL, MariaDB | 8.0, 10.2 |
| Oracle | 11g Release 2 for recursive ones |
| PostgreSQL | |
| SAP HANA | not recursive ones |
| SQLite | 3.8.3 |
| SQL Server | |
| YDB | not recursive ones |

Access, SQL Server Compact, SAP/Sybase ASE and MySQL 5.7 have none; a query that uses one is refused.

The table is about queries. An `Insert`, `Update` or `Delete` that reads a CTE fails on Informix and SAP HANA ([#3015](https://github.com/linq2db/linq2db/issues/3015)). These aren't tested: an `Update` on ClickHouse, DB2, Firebird, MariaDB and Oracle, and a `Delete` on the same databases except Oracle. Use a sub-query or a [temporary table](temp-tables.md) there.
