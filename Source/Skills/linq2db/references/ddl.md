# Tables from the mapping: CreateTable, temp tables, schema

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if you create or drop tables from mapped classes
(tests, staging, temp tables) or read the database schema.

- `db.CreateTable<T>()` emits `CREATE TABLE` from the mapping: names, `[PrimaryKey]`, `[Identity]`, nullability,
  `Length` / `Precision` / `Scale` / `DataType` / `DbType`. It does not create foreign keys or indexes and does not
  alter existing tables. `tableOptions: TableOptions.CreateIfNotExists` skips an existing table (not on Access, SQL CE,
  SAP HANA and YDB, which ignore it; YDB: [linq2db#6763](https://github.com/linq2db/linq2db/issues/6763)).
- Column nullability comes from the mapping, not from C# nullable reference annotations: a `string` property is
  `NULL`-able unless marked `[NotNull]` / `CanBeNull = false`, a `[PrimaryKey]` string too (SQL Server then refuses
  the key: mark it `[NotNull]`). Give strings a `Length`, or they get the provider's default text type.
- `db.DropTable<T>(throwExceptionIfNotExists: false)`; `tableName:` overrides the mapped name for both.
- Temp tables: `using var tmp = db.CreateTempTable("tmp_ids", ids.Select(id => new IdRow { Id = id }));` creates a
  temporary table (session-scoped, `#` on SQL Server; an ordinary table on Access and SQL CE, which have none; throws
  on YDB), fills it with BulkCopy and drops it on dispose; join `tmp` like
  any table. `query.IntoTempTable()` fills one from a query on the server. Needs one open connection: a
  `DataConnection`, or `DataContext` with `SetKeepConnectionAlive(true)`.
- Schema reading: `db.DataProvider.GetSchemaProvider().GetSchema(db)` returns tables, columns, keys and procedures
  (`GetSchemaOptions` to filter); scaffolding uses it ([scaffolding.md](scaffolding.md)).

```csharp
sealed class IdRow { [PrimaryKey] public int Id { get; set; } }

using var ids = db.CreateTempTable("selected_ids", selected.Select(id => new IdRow { Id = id }));
var orders = db.GetTable<Order>().Where(o => ids.Any(i => i.Id == o.Id)).ToList();
```

Wrong: `CreateTable` as a migration tool for production schemas, or a temp table on a `DataContext` without
keep-alive (it disappears with the connection that created it).
