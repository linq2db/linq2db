# Performance

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if a query is slow to run or slow to start, or a
service spends CPU or memory in linq2db rather than in the database.

- Translation is cached by query shape. The first run of each shape translates it; later runs with other parameter
  values reuse it. Keep shapes stable: captured variables, not varying constants (trap 4 in SKILL.md), and options
  built once (trap 2).
- Hot paths: `CompiledQuery.Compile((AppDb db, int id) => db.Orders.Where(o => o.Id == id).ToList())` skips the cache
  lookup; store the delegate in a static field and call it with the context and arguments.
- Look at the SQL first ([testing.md](testing.md)): an unexpected `IS NULL` / `OR` ([null-comparison.md](null-comparison.md)),
  a subquery per row, or client-side work in the final `Select`.
- Several statements per operation: `UseCombinedCommands(true)` (6.6) sends an eager load of the default strategy or a
  multi-step DML in one round trip on SQL Server, PostgreSQL, MySQL and SQLite.
- Several reads in one round trip (6.7):
  `var (total, page) = db.QueryBatch(() => table.Count(), () => table.OrderBy(p => p.Id).Take(n).ToList());`.
  One command on SQL Server, PostgreSQL, SQLite and MySQL without `UseCombinedCommands` (`MySql.Data` needs it);
  elsewhere and on remote contexts the statements run one after another. `db.CreateQueryBatch()` collects reads
  from several call sites (`AddRequest(() => ...)`, then `Execute()`).
- Many rows: `BulkCopy` with `ProviderSpecific` ([bulk-copy.md](bulk-copy.md)); set-based `Update` / `Delete`
  instead of loading entities ([writes.md](writes.md)).
- Wide parent rows in eager loads: `WithKeyedLoadStrategy()` ([eager-loading.md](eager-loading.md)).
- `list.Contains(x.Id)` becomes `IN (1, 2, 3)` with the values written into the SQL text; for thousands of values
  join a temp table instead ([ddl.md](ddl.md)).
