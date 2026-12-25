# Insert, update, delete

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if you write rows: one entity, a set by condition,
generated keys, `OUTPUT` / `RETURNING`, optimistic concurrency. Bulk loads are in [bulk-copy.md](bulk-copy.md),
upserts and `MERGE` in [merge.md](merge.md).

- One entity: `db.Insert(item)`, `db.Update(item)` (by primary key; all non-key columns), `db.Delete(item)`; each
  returns the affected count. `db.InsertWithInt32Identity(item)` / `InsertWithInt64Identity` return the generated key;
  the object is not updated.
- A set, without loading it: `table.Where(...).Set(x => x.Col, value).Set(x => x.N, x => x.N + 1).Update()`,
  `table.Where(...).Update(x => new T { Col = ... })`, `table.Where(...).Delete()`.
- Insert from values or a query: `table.Value(x => x.Name, name).Value(x => x.Qty, 1).Insert()`;
  `source.Into(target).Value(t => t.Id, s => s.Id).Insert()`; `source.Insert(target, s => new T { ... })`.
- Rows back from the statement: `InsertWithOutput` and `DeleteWithOutput` on SQL Server, PostgreSQL, SQLite,
  Firebird, MariaDB, DuckDB and YDB (`OUTPUT` / `RETURNING`); `UpdateWithOutput` on the same but MariaDB;
  `...WithOutputInto(table)` on SQL Server only. Old values of an update (`deleted`, also in `UpdateWithOutput()`
  without an output expression) only on SQL Server, Firebird and PostgreSQL 18+: elsewhere they silently hold the new
  values, so read only `inserted` there.
- Optimistic concurrency: mark a version column `[OptimisticLockProperty(VersionBehavior.AutoIncrement)]` (or
  `Guid`, or `Auto` for database-generated `rowversion`), then `db.UpdateOptimistic(item)` / `DeleteOptimistic(item)`
  from `LinqToDB.Concurrency`. They return 0 on a conflict rather than throwing. ClickHouse and YDB report no affected
  rows, so the count checks nothing there (always 0 on ClickHouse); on YDB `UpdateOptimisticWithRefresh` reads it
  through `RETURNING` and is reliable. Plain `db.Update(item)` does not check the version.
- An `[Identity]` column is never written by `Insert` and `Update`; `[Column(SkipOnInsert = true)]` / `SkipOnUpdate` skip
  other columns. `db.GetTable<T>().Update(item, u => u.Ignore(...))` and
  `Insert(item, i => i.Set(x => x.Col, () => value))` (6.4, on `ITable<T>`, not on the context) change columns in
  one call. `Sql.NewGuid7()` (6.4) is a time-ordered `Guid`.
- 6.5 `db.UpdateOptimisticWithRefresh(entity)` also refreshes the entity's version column for the next update; run it in
  a transaction where `UPDATE` returns no rows (MySQL, Oracle, ...).
- 6.7 `table.InsertWithOutputQuery(() => new T { ... })`: the inserted rows as a composable query, in one statement;
  PostgreSQL only.

```csharp
var n = db.GetTable<Order>()
    .Where(o => o.Status == Status.Pending && o.Created < cutoff)
    .Set(o => o.Status, Status.Expired)
    .Update();

var id = db.InsertWithInt32Identity(new Order { CustomerId = 7 });
```

Wrong: `var o = db.GetTable<Order>().First(...); o.Status = ...;` and nothing else, or a delete loop that loads each row.
