# Dependency injection and logging (linq2db.Extensions)

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if you register a linq2db context in
`IServiceCollection` (ASP.NET Core, a worker service) or route its logs to `ILogger`.

- Package `linq2db.Extensions`; namespaces `LinqToDB.Extensions.DependencyInjection` and `LinqToDB.Extensions.Logging`.
- `services.AddLinqToDBContext<TContext>((sp, options) => options.UseXxx(...))` registers the context (scoped by
  default; the container disposes it) and `IDataContextFactory<TContext>` (`LinqToDB.Remote`) with the context's
  lifetime: `CreateDataContext()` returns the container's context, with the default lifetime the scope's own instance on
  every call (do not dispose it). A singleton or hosted service creates a scope with `IServiceScopeFactory` and
  resolves the context there. `AddLinqToDBContext<TService, TImplementation>` registers an interface or base type.
- The context needs a public constructor that takes `DataOptions<TContext>` and passes `.Options` to the base. A
  constructor that takes plain `DataOptions` works for one context only: a second context registered that way gets
  the first one's options.
- The configure callback runs again for every scope (every request). Keep it cheap and free of per-call state; do not
  call `UseBeforeConnectionOpened` / `UseAfterConnectionOpened` there (each call misses the query cache): use a
  connection interceptor.
- `UseDefaultLogging(sp)` sends linq2db traces to the registered `ILoggerFactory`.
- `AddLinqToDB(...)` registers a plain `DataConnection` as `IDataContext`.

```csharp
public sealed class AppDb(DataOptions<AppDb> options) : DataConnection(options.Options)
{
    public ITable<Order> Orders => this.GetTable<Order>();
}

builder.Services.AddLinqToDBContext<AppDb>((sp, options) => options
    .UsePostgreSQL(builder.Configuration.GetConnectionString("Main")!)
    .UseDefaultLogging(sp));
```

Wrong: `AddSingleton<AppDb>()` (one connection shared by all requests; `DataConnection` is not thread-safe), or two
contexts whose constructors take plain `DataOptions`.
