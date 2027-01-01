# Testing and diagnostics

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if you test code that uses linq2db, need to see the
SQL a query produces, or measure where time goes.

- SQL of a query without running it: `query.ToSqlQuery().Sql` (parameters in `.Parameters`;
  `ToSqlQuery(new SqlGenerationOptions { InlineParameters = true })` inlines them). Also on `Set(...)`, `Value(...)`,
  `Merge()` builders. After execution: `db.LastQuery`.
- Every command: `UseTracing(TraceLevel.Info, ti => ...)` on `DataOptions` (`ti.TraceInfoStep`, `ti.SqlText`,
  `ti.ExecutionTime`, `ti.RecordsAffected`), or `UseDefaultLogging` with DI ([dependency-injection.md](dependency-injection.md)).
- SQLite in memory (`Data Source=:memory:`) lives as long as one connection: run the whole test on one
  `DataConnection` (a `DataContext` closes the connection after each command and the database is gone).
- SQLite as a stand-in for another database tests your logic, not that database's SQL: provider-specific features
  (hints, `MERGE`, bulk copy types, functions) need the real database, e.g. in a container.
- `IDataContext` is the interface to depend on; still, a fake that returns lists does not run SQL translation,
  so translation errors (no translation for a method, see trap 3) surface only against a database.
- Profiling hooks: `ActivityService.AddFactory(...)` (`LinqToDB.Metrics`) receives every internal stage (build,
  translate, execute); `linq2db.Tools` has `ActivityStatistics` for a summary report.

```csharp
var q = db.GetTable<Order>().Where(o => o.CustomerId == id);
Console.WriteLine(q.ToSqlQuery().Sql);
```
