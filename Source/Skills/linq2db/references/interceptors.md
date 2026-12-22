# Interceptors

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if you need a hook around commands, connections,
context lifetime, entity creation or query expressions (session settings, auditing, rewriting SQL text, multi-tenancy).

- Base classes with no-op virtual methods, in `LinqToDB.Interceptors`: `CommandInterceptor` (`CommandInitialized` to
  change the `DbCommand`, `ExecuteReader`, `ExecuteNonQuery`, ...), `ConnectionInterceptor` (`ConnectionOpening`,
  `ConnectionOpened`), `DataContextInterceptor` (`OnClosing`, `OnClosed`), `EntityServiceInterceptor`
  (`EntityCreated`), `ExceptionInterceptor`. `IQueryExpressionInterceptor` rewrites a query's expression tree before
  translation.
- Register for every context with `options.UseInterceptor(x)` (one instance shared by all contexts: keep it
  stateless and thread-safe), or for one context with `db.AddInterceptor(x)`; `RemoveInterceptor` removes it. For a
  single command: `db.OnNextCommandInitialized((args, cmd) => cmd)`.
- Interceptor instances do not split the query cache; only their types count. Per-context state (a tenant id) in an
  interceptor added with `db.AddInterceptor(new X(tenantId))` is fine.
- An `IQueryExpressionInterceptor` whose rewrite depends on per-instance state inserts that state as a parameter (a
  member of the interceptor or a captured variable), not as a constant: a constant compiles a new query per value.
- `UseBeforeConnectionOpened` / `UseAfterConnectionOpened` are shortcuts for a connection interceptor; call them once
  when building shared options, never per context.

`CommandInterceptor` (`ExecuteReaderAsync`, `ExecuteNonQueryAsync`, `ExecuteScalarAsync`, `BeforeReaderDisposeAsync`),
`ConnectionInterceptor` and `DataContextInterceptor` have separate `...Async` methods, and async calls (`ToListAsync`,
...) run only those; their base versions do nothing. Override both, as below, or the hook is skipped in async code.
`CommandInitialized` runs for sync and async calls alike.

Signatures of `CommandInterceptor` (usings: `System.Data`, `System.Data.Common`, `LinqToDB.Common` for `Option<T>`,
`LinqToDB.Interceptors`). Return `result` to let the command run, or `Option<T>.Some(x)` to answer in its place.
The `...Async` form of a method has the
same parameters plus a trailing `CancellationToken` and returns `Task<...>`, except `BeforeReaderDisposeAsync`, which
has no token. `ExecuteNonQuery` and `ExecuteScalar` take `Option<int>` / `Option<object?>` in the `result` position.

```csharp
public override DbCommand CommandInitialized(CommandEventData eventData, DbCommand command)
public override Option<DbDataReader> ExecuteReader(
    CommandEventData eventData, DbCommand command, CommandBehavior commandBehavior, Option<DbDataReader> result)
public override Task<Option<DbDataReader>> ExecuteReaderAsync(
    CommandEventData eventData, DbCommand command, CommandBehavior commandBehavior, Option<DbDataReader> result,
    CancellationToken cancellationToken)
public override void AfterExecuteReader(
    CommandEventData eventData, DbCommand command, CommandBehavior commandBehavior, DbDataReader dataReader)
public override void BeforeReaderDispose(CommandEventData eventData, DbCommand? command, DbDataReader dataReader)
public override Task BeforeReaderDisposeAsync(CommandEventData eventData, DbCommand? command, DbDataReader dataReader)
```

Connection and context hooks: `ConnectionOpening` / `ConnectionOpened(ConnectionEventData, DbConnection)` and
`OnClosing` / `OnClosed(DataContextEventData)`.

```csharp
sealed class SessionContextInterceptor(string tenant) : ConnectionInterceptor
{
    public override void ConnectionOpened(ConnectionEventData eventData, DbConnection connection)
    {
        using var cmd = CreateCommand(connection);
        cmd.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(ConnectionEventData eventData, DbConnection connection, CancellationToken cancellationToken)
    {
        await using var cmd = CreateCommand(connection);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    DbCommand CreateCommand(DbConnection connection)
    {
        var cmd = connection.CreateCommand();
        cmd.CommandText = "EXEC sp_set_session_context N'tenant', @t";
        var p = cmd.CreateParameter(); p.ParameterName = "@t"; p.Value = tenant; cmd.Parameters.Add(p);
        return cmd;
    }
}

using var db = new DataConnection(options);
db.AddInterceptor(new SessionContextInterceptor(tenantId));
```
