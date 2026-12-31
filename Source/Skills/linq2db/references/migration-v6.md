# Code written for linq2db 5 or earlier

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if you upgrade code from linq2db 3-5, or code (or
an example you remember) does not compile or warns about obsolete APIs against 6.x.

| Old | 6.x |
|---|---|
| `new DataConnection(providerName, connectionString)`, `new DataConnection(dataProvider, cs, mappingSchema)` | `new DataConnection(new DataOptions().UseConnectionString(providerName, cs).UseMappingSchema(ms))` (old constructors obsolete) |
| `LinqToDbConnectionOptions`, `LinqToDbConnectionOptionsBuilder` | `DataOptions` and its `UseXxx` methods |
| `linq2db.AspNet`: `services.AddLinqToDBContext<T>((sp, builder) => ...)` | package `linq2db.Extensions`, namespace `LinqToDB.Extensions.DependencyInjection`; the lambda gets and returns `DataOptions`; the context constructor takes `DataOptions<T>` |
| `ToListAsync()` and other async extensions in `LinqToDB` | namespace `LinqToDB.Async` |
| `Configuration.Linq.CompareNullsAsValues`, `UseCompareNullsAsValues(bool)` | `true` → `UseCompareNulls(CompareNulls.LikeClr)`, `false` → `CompareNulls.LikeSqlExceptParameters` (not `LikeSql`) ([null-comparison.md](null-comparison.md)) |
| `DataConnection.TurnTraceSwitchOn()`, `DataConnection.WriteTraceLine = ...` (still compile, but one process-wide sink for all contexts) | `UseTracing(...)`, `UseTraceLevel(...)`, `UseTraceWith(...)` on `DataOptions` built once |
| `db.RetryPolicy = ...` | `UseFactory(dc => new SqlServerRetryPolicy())` ([configuration.md](configuration.md)) |
| `OracleTools.DefaultBulkCopyType = ...` and other static `XxxTools` settings | `OracleOptions.Default = new OracleOptions { ... }`, or per options `UseOracle(cs, o => o with { ... })` |
| `SQLiteTools.GetDataProvider(ProviderName.SQLiteClassic)` | `SQLiteTools.GetDataProvider(SQLiteProvider.System)` |
| app.config `<connectionStrings>`, when moving from .NET Framework to .NET (Core), or on .NET Framework 4.6.2 since 6.7 | `linq2db.Compat` ([compat.md](compat.md)) |
| `Sql.Ext.Rank().Over()...` window functions | `Sql.Window.*` (6.4; analyzer L2DB1001 rewrites them) |
| `db.Merge(source)` / `LegacyMergeExtensions` | the `Merge()` builder ([merge.md](merge.md)) |
| `query.ToString()` to get the SQL | `query.ToSqlQuery().Sql` |

- Many implementation types (SQL AST, provider classes, query builders) moved to `LinqToDB.Internal.*` in 6.0. Code
  that needs one is usually better written with a public API; do not reference `LinqToDB.Internal` in applications.
- Changed defaults to check after an upgrade: a struct of your own mapped as a column now needs `[ScalarType]`, and
  on 6.6 a nullable comparison used as a value ([null-comparison.md](null-comparison.md)).
