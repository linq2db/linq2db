# Query Hints

A hint tells the database how to run a query: which index to use, how to lock rows, how to join. Linq To DB has methods for the hints of each database, and generic ones that take any text.

Use a hint when you have measured that you need it. The optimizer usually knows better, and a hint stays when the data has changed.

## Hints of one database

`AsSqlServer()`, `AsMySql()`, `AsOracle()` and so on give access to the hints of that database. On the other databases they do nothing, so one query can carry hints for several.

[!include[](~/samples/query-hints/table.md)]

Hints for the whole statement come after the query:

[!include[](~/samples/query-hints/statement.md)]

## Lock rows

A typical use is a queue in a table, where several workers take rows at the same time. The rows stay locked until the end of the transaction, so run the query in one.

[!include[](~/samples/query-hints/lock.md)]

SQL Server has the lock on the table, the others at the end of the query.

### Oracle

Oracle applies a row limit before it skips locked rows, so `ForUpdateSkipLockedHint` with `Take` or `First` throws an exception. Use it without a limit:

[!include[](~/samples/query-hints/lock-oracle.md)]

`ForUpdateHint`, `ForUpdateNoWaitHint` and `ForUpdateWaitHint` can be used with `Take`, but not with `Skip`, and not with `Take` after `OrderBy`. For all four:

- Call them on the outermost query. A lock in a sub-query or a CTE, or on a query with `Distinct`, a grouping or a set operation, throws an exception.
- Without arguments they lock the rows of every table in the `SELECT`. To choose the tables, name a column of each: `ForUpdateHint(o => o.Id)`. Linq To DB removes a left join that the query doesn't read, so name a column of the joined table to lock its rows too.
- `Update` and `Delete` lock the rows they change anyway, so a `ForUpdateHint` that locks only their target is left out. Any other lock on them, and any lock on a query that is inserted into a table, throws an exception. Select and lock the rows first, and change them by key in the same transaction.
- Rows that `LoadWith` loads with a command of its own are not locked. Neither are, in an `Update` or `Delete`, the rows of an association that only a setter reads.

## Join hints and table names

A hint sometimes has to name a table, but Linq To DB makes up the aliases. Give the table an id with `TableID` and refer to it:

[!include[](~/samples/query-hints/join.md)]

| Method | Writes |
|---|---|
| `Sql.TableAlias("id")` | The alias of the table |
| `Sql.TableName("id")` | Its name |
| `Sql.TableSpec("id")` | What Oracle and MySQL expect: the alias, with the name of its query block if there is one |

`QueryName("name")` and `AsSubQuery("name")` name a query block, for the hints of Oracle and MySQL that take one.

## All tables of a query

The methods that end with `InScope` apply a table hint to every table of the query they are called on, sub-queries included.

[!include[](~/samples/query-hints/scope.md)]

A CTE is not part of that scope: put the hint inside it. Several such hints add up, also when an outer query has one and an inner query another.

## Generic hints

These methods write the text you pass, whatever the database is. Don't build that text from user input. On Oracle and MySQL, the hint of a table gets its alias added: pass `FULL`, not `FULL(p)`.

[!include[](~/samples/query-hints/generic.md)]

| Method | Adds the hint to |
|---|---|
| `TableHint`, `With` | one table |
| `TablesInScopeHint` | every table of the query |
| `IndexHint` | one table, in the position of an index hint. MySQL needs it for `USE INDEX` and the like, because `TableHint` writes an optimizer hint (`/*+ … */`) there |
| `JoinHint` | the join with this table or sub-query |
| `SubQueryHint` | the sub-query |
| `QueryHint` | the statement |

A database that has no place for a kind of hint ignores it, except that Oracle takes only `FOR UPDATE` texts in `SubQueryHint` and throws an exception for others. The texts are also constants, such as `SqlServerHints.Table.NoLock`.

## Supported databases

| Database | Class with the hints | Hints for |
|---|---|---|
| Access | `AccessHints` | statement (`WITH OWNERACCESS OPTION`) |
| ClickHouse | `ClickHouseHints` | table (`FINAL`), join, statement (`SETTINGS`) |
| MySQL, MariaDB | `MySqlHints` | table, index, sub-query (locks), statement |
| Oracle | `OracleHints` | table, index, outermost query (locks), statement |
| PostgreSQL | `PostgreSQLHints` | sub-query (locks) |
| SQL Server | `SqlServerHints` | table, index, join, statement |
| SQL Server Compact | `SqlCeHints` | table |
| SQLite | `SQLiteHints` | table (`INDEXED BY`, `NOT INDEXED`) |
| YDB | `YdbHints` | one `SELECT` (`unique`, `distinct`) |
