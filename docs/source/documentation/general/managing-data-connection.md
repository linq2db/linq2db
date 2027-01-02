# Connections and Options

`DataOptions` says how to connect, and a context uses it to run queries:

[!code-csharp[](~/../samples/CSharp/Snippets/Connections.cs#options)]

`DataOptions` never changes: each `Use…` method returns a new object. Create it once and share it. A context is cheap: create one for each unit of work, and don't use it from several threads at the same time.

In ASP.NET Core, [register the context as a service](../get-started/asp-dotnet-core/index.md) instead.

## Dispose the context

`DataConnection`, the base class of `ShopDb`, opens a connection for its first query and keeps it until it is disposed. A context that isn't disposed keeps its connection out of the pool, until the pool has none left.

A query runs when its results are read, not where it is written. So read them before the context is disposed:

[!code-csharp[](~/../samples/CSharp/Snippets/Connections.cs#right)]

These two mistakes usually end in `ObjectDisposedException` with the message *IDataContext is disposed*:

```cs
// wrong: the query runs later, when the caller reads it
static IEnumerable<Product> GetProducts(DataOptions options)
{
    using var db = new ShopDb(options);

    return db.Products;
}

// wrong: without await, the context is disposed while the query runs
static Task<List<Product>> GetProductsAsync(DataOptions options)
{
    using var db = new ShopDb(options);

    return db.Products.ToListAsync();
}
```

## DataConnection or DataContext

| | `DataConnection` | `DataContext` |
|---|---|---|
| Connection | One, from the first query until `Dispose` | Opened and closed for each query |
| Choose it for | Most applications: a web request, a job, a transaction | A context that lives long and is mostly idle, as in a desktop application |

`DataContext` can also keep its connection open for a while:

[!code-csharp[](~/../samples/CSharp/Snippets/Connections.cs#data-context)]

A transaction does this too, for as long as it lasts.

## Transactions

[!code-csharp[](~/../samples/CSharp/Snippets/Connections.cs#transaction)]

`TransactionScope` works as well, if the ADO.NET provider supports it. For asynchronous code, create it with `TransactionScopeAsyncFlowOption.Enabled`. `DataConnection` joins the scope when it opens its connection, so create the scope before the first query of the context.

To take part in a transaction that other code has started, pass it to the options:

[!code-csharp[](~/../samples/CSharp/Snippets/Connections.cs#existing)]

`UseConnection` does the same for an open connection.

## Prepare the connection

[!code-csharp[](~/../samples/CSharp/Snippets/Connections.cs#session)]

The second parameter of `UseAfterConnectionOpened` is for asynchronous code. Without it, asynchronous code calls the first. `UseBeforeConnectionOpened` runs earlier, for example to set an access token. For more control, use an [interceptor](interceptors.md).

## See the SQL

[!code-csharp[](~/../samples/CSharp/Snippets/Connections.cs#tracing)]

Pass the level: without it, `UseTracing` reports nothing, as tracing is off by default. In ASP.NET Core, `UseDefaultLogging` sends the same information to the application's log.

`query.ToSqlQuery().Sql` returns the SQL of a query without running it. `DataConnection.LastQuery` has the SQL of the last command.

## Retry

A retry policy repeats a command that failed because of the network or a busy server:

[!code-csharp[](~/../samples/CSharp/Snippets/Connections.cs#retry)]

There are policies for SQL Server, YDB, and ClickHouse with `Octonica.ClickHouseClient`. For ClickHouse, `UseMaxRetryCount` has no effect. For other databases on .NET, use `UseFactory(_ => new TransientRetryPolicy())`, which repeats what the ADO.NET provider calls transient, or a policy of your own. The policy repeats one command, not a transaction: a transaction that failed has to be repeated by your code.

## Other options

| Method | Sets |
|---|---|
| `UseMappingSchema`, `UseAdditionalMappingSchema` | The [mapping](../how-to/mapping.md). The first replaces the one set before, the second adds to it |
| `UseCompareNulls` | Whether `!=` and `Contains` treat `null` as C# does (the default) or as SQL does |
| `UseImplicitCollectionLoading`, `UseDefaultEagerLoadingStrategy` | How [collections are loaded](../sql/eager-loading.md) |
| `UseBulkCopyType` and other `UseBulkCopy…` methods | Defaults of [bulk copy](../sql/bulk-copy.md) |
| `UseConnectionFactory` | Your own code that creates the ADO.NET connection. Pass the version to `Use…` too |
| `UseInterceptor`, `UseInterceptors` | [Interceptors](interceptors.md) |

## Named connections

An application with several databases can give them names:

[!code-csharp[](~/../samples/CSharp/Snippets/Connections.cs#named)]

`new DataConnection()` uses the default one. In .NET Framework 4.7 and later, the names come from `connectionStrings` in `app.config` or `web.config`. On older versions and on .NET, add the package [`linq2db.Compat`](https://www.nuget.org/packages/linq2db.Compat) and its lines of startup code. In new code, prefer `DataOptions`: it needs no global state.
