# Merge and upsert

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if you synchronize a table with a source (insert new,
update existing, maybe delete missing) or insert-or-update one row.

- One row or a few, by key: `table.Upsert(item, u => ...)` (6.4) or the older
  `table.InsertOrUpdate(() => new T { ... }, old => new T { ... })` / `db.InsertOrReplace(item)`. Without `MERGE`
  (SQLite, MySQL, PostgreSQL before 15, SQL Server 2005, Access, SQL CE) and on SAP HANA `Upsert` works only for one
  item matched on the primary key (the default `Match`); a `Match` on other columns, a set source, `SkipInsert` or a
  conditional insert throw there (the last also on Informix and Firebird 2.5). The key must be one you supply:
  `Upsert` matched on an identity primary key does not translate, and `InsertOrReplace` throws on an identity column.
  ClickHouse and YDB have none of `Upsert`, `InsertOrUpdate` and `InsertOrReplace`.
- `table.Upsert(product, u => u.Update(v => v.Ignore(x => x.CreatedAt)))` inserts or updates one entity, matched on
  the primary key by default, and leaves `CreatedAt` out of the update.
- Upsert by a unique non-key column (a `Sku` with a unique index; not ClickHouse or YDB): `InsertOrUpdate` with a key
  selector, `table.InsertOrUpdate(() => new T { Sku = sku, ... }, old => new T { ... }, () => new T { Sku = sku })`;
  SQLite and PostgreSQL render `INSERT ... ON CONFLICT (Sku) DO UPDATE`. No update-then-insert loop needed.
- A set: the fluent `MERGE` builder, ended with `.Merge()` (returns the affected count) or `MergeAsync()`:
  `table.Merge().Using(source).On(...)` or `.OnTargetKey()`, then any of `InsertWhenNotMatched`,
  `UpdateWhenMatched`, `DeleteWhenMatched` (not on Oracle, SAP HANA, Firebird 2.5), `UpdateWhenNotMatchedBySource`,
  `DeleteWhenNotMatchedBySource` (each also with `...And(condition)`, not on SAP HANA, Informix, Firebird 2.5). Also
  `source.MergeInto(table)`.
- `Using` takes a query (server side) or an `IEnumerable<T>` of objects (sent as a `VALUES` list or `SELECT`s:
  keep it to thousands of rows; for more, `BulkCopy` into a temp table and merge from it).
- `MERGE` exists on SQL Server 2008+, Oracle, DB2, Firebird, Informix, SAP HANA, Sybase ASE, DuckDB and PostgreSQL 15+.
  `...NotMatchedBySource` only on SQL Server, Firebird 5+ and PostgreSQL 17+.
- `MergeWithOutput(...)` returns the changed rows where the database supports it.
- The `DataConnection.Merge(...)` extension methods of `LegacyMergeExtensions` are obsolete; use the builder.

```csharp
var affected = db.GetTable<Product>()
    .Merge()
    .Using(incoming)                                   // IEnumerable<Product> or IQueryable<Product>
    .On((t, s) => t.Sku == s.Sku)
    .UpdateWhenMatched((t, s) => new Product { Price = s.Price, Name = s.Name })
    .InsertWhenNotMatched()
    .Merge();
```

Wrong: a `foreach` of `Insert` / `Update` with a `SELECT` per row, or the obsolete `db.Merge(items)`.
