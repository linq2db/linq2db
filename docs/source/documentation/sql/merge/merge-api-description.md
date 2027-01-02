---
uid: Merge-API-Description
---
# Merge Reference

All methods of the merge API and what each database supports. [Merge](xref:Merge) explains how to use them.

## Target and source

| Method | |
|---|---|
| `target.Merge()` | Starts a merge into a table. On SQL Server `target` can also be a CTE, such as `table.Where(...).AsCte()` |
| `target.Merge(hint)` | The same, with a hint for the target, such as `HOLDLOCK` on SQL Server |
| `.Using(source)` | The rows to merge: a list, a table or a query, of any type |
| `.UsingTarget()` | The target itself, to change or delete rows in one statement |
| `source.MergeInto(target)` | `target.Merge().Using(source)` in one call |

## Match

| Method | |
|---|---|
| `.OnTargetKey()` | Equal primary keys. Target and source must have the same type |
| `.On(t => key, s => key)` | Equal keys. Several columns: `t => new { t.A, t.B }` |
| `.On((t, s) => condition)` | Any condition |

Null keys match each other or not according to the [`CompareNulls`](xref:linq2db::LinqToDB.CompareNulls) option.

## Operations

| Method | Runs for | Arguments |
|---|---|---|
| `InsertWhenNotMatched` | Rows only in the source | `s => new T { ... }` |
| `UpdateWhenMatched` | Rows in both | `(t, s) => new T { ... }` |
| `DeleteWhenMatched` | Rows in both | |
| `UpdateWhenMatchedThenDelete` | Rows in both, Oracle only | The setter of the update, then `(t, s) => condition` for the delete |
| `UpdateWhenNotMatchedBySource` | Rows only in the target | `t => new T { ... }` |
| `DeleteWhenNotMatchedBySource` | Rows only in the target | |

- Every operation has a variant that takes a condition first: `InsertWhenNotMatchedAnd`, `UpdateWhenMatchedAnd`, `DeleteWhenMatchedAnd`, `UpdateWhenMatchedAndThenDelete`, `UpdateWhenNotMatchedBySourceAnd` and `DeleteWhenNotMatchedBySourceAnd`.
- When target and source have the same type, the insert and the two updates of matched rows need no setter. They copy all columns, except identity columns, those with `SkipOnInsert` or `SkipOnUpdate`, and the key in an update. To insert your own identity values, name the column in a setter, where the database [takes them](#supported-databases).
- The operations are written to the SQL in the order of the calls.

## Run it

| Method | Returns |
|---|---|
| `Merge()`, `MergeAsync()` | The number of rows the database reports. On SAP ASE that is often more than were changed |
| `MergeWithOutput(...)`, `MergeWithOutputAsync(...)` | [The changed rows](../output.md#merge) |
| `MergeWithOutputInto(...)`, `MergeWithOutputIntoAsync(...)` | The number of rows. The changed rows go to a table. SQL Server only |

## Supported databases

| Database | From version | `And` conditions | Delete | By source | Identity values in an insert |
|---|---|---|---|---|---|
| DB2 | | yes | yes | no | no |
| DuckDB | 1.4 | yes | yes | no | yes |
| Firebird | 2.5 | from 3 | from 3 | from 5 | no |
| Informix | | no | yes | no | no |
| Oracle | | yes | only after an update | no | no |
| PostgreSQL | 15 | yes | yes | from 17 | yes |
| SAP HANA | 2 | no | no | no | no |
| SAP ASE | 15.7 | yes | yes | no | yes |
| SQL Server | 2008 | yes | yes | yes | yes |

Access, ClickHouse, MySQL, MariaDB, SQL Server Compact, SQLite and YDB have no `MERGE`. Linq To DB throws a `LinqToDBException` there. Most other limits are reported by the database.

### Limits to know

| Database | |
|---|---|
| Firebird | 2.5 may give wrong results when an update changes a column of the match |
| Oracle | One insert and one update at most. An update can't change a column of the match |
| SAP HANA | One insert and one update at most, the update first |
| SAP ASE | Some combinations of operations fail with "MERGE is not allowed because different MERGE actions are referenced in the same WHEN [NOT] MATCHED clause". A merge with deletes only doesn't work |
| SQL Server | At most one update and one delete for matched rows, and the same for rows by source. The first of the two needs a condition |

Associations in the match condition don't work on DB2, DuckDB, Informix and SAP ASE, and associations in an insert don't work on Informix, Oracle and SAP HANA. Join the tables in the source query instead.

With a list as the source, binary columns can fail on Firebird, Informix and Oracle, above all when some of the rows have `NULL` there. Copy the list to a [temporary table](../temp-tables.md) and merge from that.
