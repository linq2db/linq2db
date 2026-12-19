# Configuration

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if you set up `DataOptions`: provider, timeouts,
tracing, retries, per-context overrides.

- `DataOptions` is immutable: every `UseXxx(...)` returns a new instance. Keep the result; a call whose result
  is dropped changes nothing. Build it once at startup and pass it to every context.
- A context takes the options in its constructor: `new DataConnection(options)`, `new DataContext(options)`, or a
  subclass `class AppDb(DataOptions o) : DataConnection(o)`.
- Timeout: `UseCommandTimeout(seconds)` for every command; `db.CommandTimeout` for one context.
- Logging: `UseTracing(TraceLevel.Info, ti => log(ti.TraceInfoStep, ti.SqlText))`; read `ti.SqlText`, not
  `ti.CommandText` (`null` for ordinary queries); with Microsoft.Extensions.Logging
  use `UseLoggerFactory(factory)` or `UseDefaultLogging(serviceProvider)` from `linq2db.Extensions`.
- Retries: `UseMaxRetryCount`, `UseMaxDelay` and the rest tune only the policy `UseDefaultRetryPolicyFactory()` makes;
  alone they retry nothing, and a policy from `UseFactory` ignores them (pass the values to its constructor:
  `new SqlServerRetryPolicy(10)`). A policy object keeps per-execution state, so give each context its own:
  `UseFactory(dc => new SqlServerRetryPolicy())`
  (`LinqToDB.DataProvider.SqlServer`), `UseFactory(dc => new TransientRetryPolicy())` (`LinqToDB.Data.RetryPolicy`,
  .NET 10 and later, any provider whose exceptions set `DbException.IsTransient`) or `UseDefaultRetryPolicyFactory()`
  (SQL Server, ClickHouse Octonica and YDB; no policy for other providers). `UseRetryPolicy(instance)` shares one
  instance between all contexts built from the options: only for options used by one context at a time.
- Linq behaviour (`UseCompareNulls`, `UseDefaultEagerLoadingStrategy`, `UseGuardGrouping`, ...) and
  `UseBulkCopyType` are options too, with the same defaults for all contexts built from them.
- Temporary override on a live context: `using (db.UseLinqOptions(o => o with { ... })) { ... }`; also
  `UseBulkCopyOptions`, `UseDataContextOptions` and friends.

```csharp
public static readonly DataOptions Options = new DataOptions()
    .UseSqlServer(connectionString, SqlServerVersion.v2022, SqlServerProvider.MicrosoftDataSqlClient)
    .UseCommandTimeout(60)
    .UseFactory(dc => new SqlServerRetryPolicy())
    .UseTracing(TraceLevel.Info, ti => Console.WriteLine(ti.SqlText));

using var db = new DataConnection(Options);
```

Wrong: `options.UseCommandTimeout(60);` with the result discarded, or `new DataOptions().UseMaxRetryCount(3)` expecting
retries, or `UseRetryPolicy(new SqlServerRetryPolicy())` on static options (one policy instance shared by
concurrent contexts miscounts retries).
