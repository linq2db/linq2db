# BulkCopy

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if you insert many rows at once (imports, ETL, test
data) or a bulk insert is slow.

- `db.BulkCopy(rows)` / `table.BulkCopy(rows)` / `BulkCopyAsync` (also from `IAsyncEnumerable<T>`), in
  `LinqToDB.Data`. Options: `db.BulkCopy(new BulkCopyOptions { ... }, rows)`, or `UseBulkCopyType(...)` and friends
  on `DataOptions`.
- `BulkCopyType`: `ProviderSpecific` (the driver's bulk API: `SqlBulkCopy`, PostgreSQL binary `COPY`, ...),
  `MultipleRows` (multi-row `INSERT` batches), `RowByRow`. `Default` takes the provider's default, which is
  `ProviderSpecific` only for SQL Server, ClickHouse, DuckDB, Informix and YDB. PostgreSQL, MySQL, Oracle, DB2, SAP
  HANA and Sybase ASE default to `MultipleRows`: ask for `ProviderSpecific` explicitly for large loads there. SQLite,
  Firebird, Access, SQL CE, `MySql.Data` and `AdoNetCore.AseClient` have no native API: `ProviderSpecific` falls back
  to `MultipleRows`. `MySqlConnector` needs `AllowLoadLocalInfile=true`.
- Identity columns are skipped and the database generates them; `KeepIdentity = true` writes the values you supply.
  It throws with `RowByRow`, on Firebird and Access in every mode, on SAP HANA with `MultipleRows` (its default) or
  over ODBC, and on Informix with `MultipleRows`, inside a transaction or over the SQLI client (no bulk API).
  The objects are not updated with generated keys: read them back or use `InsertWithOutput` for small sets.
- Leave `MaxBatchSize` unset unless you measured a reason: `0` does not mean one batch (PostgreSQL `COPY` then
  restarts every 10 rows). `BulkCopyTimeout`, `NotifyAfter` + `RowsCopiedCallback` for progress; `TableName` /
  `SchemaName` to target another table. The result's `RowsCopied` is the count.
- `ConflictAction.Ignore` skips duplicate keys where the database can (`INSERT IGNORE` / `ON CONFLICT DO NOTHING`,
  `MultipleRows` only).
- No change tracking and no per-row callbacks: for upserts use [merge.md](merge.md).

```csharp
using LinqToDB.Data;

var copied = await db.BulkCopyAsync(
    new BulkCopyOptions { BulkCopyType = BulkCopyType.ProviderSpecific },
    products);
```

Wrong: `foreach (var p in products) db.Insert(p);` for thousands of rows, or a plain `db.BulkCopy(rows)` on
PostgreSQL expecting `COPY`.
