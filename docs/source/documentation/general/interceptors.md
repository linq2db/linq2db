---
uid: Interceptors
---

# Interceptors

An interceptor is called while Linq To DB works: before a command runs, after a connection opens, and so on. It can watch or change what happens.

| Interface | Base class | Called when |
|---|---|---|
| [`ICommandInterceptor`](#commands) | `CommandInterceptor` | A command is created, runs, and its reader is closed |
| [`IConnectionInterceptor`](#connections) | `ConnectionInterceptor` | A connection opens |
| [`IExceptionInterceptor`](#exceptions) | `ExceptionInterceptor` | A command fails |
| [`IEntityServiceInterceptor`](#objects) | `EntityServiceInterceptor` | A query creates an object |
| [`IDataContextInterceptor`](#contexts) | `DataContextInterceptor` | A context is closed |
| [`IQueryExpressionInterceptor`](#query-expressions) | | A query is translated |
| [`IUnwrapDataObjectInterceptor`](#wrapped-connections) | `UnwrapDataObjectInterceptor` | Linq To DB needs the object of the ADO.NET provider behind a wrapper |

Derive from the base class and override the methods that you need.

## Register an interceptor

For every context that uses the options:

[!code-csharp[](~/../samples/CSharp/Snippets/Interceptors.cs#options)]

One instance serves all these contexts, from several threads. Its fields have to allow that.

For one context:

[!code-csharp[](~/../samples/CSharp/Snippets/Interceptors.cs#context)]

For the next command only:

[!code-csharp[](~/../samples/CSharp/Snippets/Interceptors.cs#next)]

A [remote](https://github.com/linq2db/linq2db/tree/master/Examples/Remote) context has no command and no connection, so `ICommandInterceptor`, `IConnectionInterceptor` and `IExceptionInterceptor` don't work there. Register them on the server.

## Commands

[!code-csharp[](~/../samples/CSharp/Snippets/Interceptors.cs#command)]

| Method | Called |
|---|---|
| `CommandInitialized` | When the text and the parameters are ready. Returns the command to run |
| `ExecuteReader`, `ExecuteNonQuery`, `ExecuteScalar`, and the same with `Async` | Before the command runs. Return a result to use it instead of running the command, or the `result` argument to run it |
| `AfterExecuteReader` | Before the first row is read |
| `BeforeReaderDispose`, `BeforeReaderDisposeAsync` | Before the reader is closed |

## Connections

[!code-csharp[](~/../samples/CSharp/Snippets/Interceptors.cs#connection)]

`ConnectionOpening` and `ConnectionOpeningAsync` are called before the connection opens. Implement both the synchronous and the asynchronous method, as each kind of code calls its own.

For a simple case, [an option](managing-data-connection.md#prepare-the-connection) is enough.

> [!IMPORTANT]
> The first connection, which [finds out the version](databases.md#version-and-provider) of the server, doesn't call the interceptor. If it needs an access token, use the option, or pass the version to `Use…`.

## Exceptions

[!code-csharp[](~/../samples/CSharp/Snippets/Interceptors.cs#exception)]

If the method returns, the original exception goes on.

## Objects

[!code-csharp[](~/../samples/CSharp/Snippets/Interceptors.cs#entity)]

It is called for objects that Linq To DB creates itself, as in `db.Products.ToList()`. A query that creates the object, as in `select new Product { … }`, doesn't call it. `EntityCreatedEventData` has the names of the table, schema, database and server.

## Contexts

`OnClosing` and `OnClosed`, and the same with `Async`, are called before and after a context is closed.

## Query expressions

`ProcessExpression` gets the expression tree of a query and returns the one to translate. It is called each time a query runs, not only for the first time, so it has to be fast and to return the same tree for the same query. A compiled query doesn't call it. For a condition on every query of a table, use a [query filter](../how-to/mapping.md#query-filters) instead.

## Wrapped connections

Tools such as [MiniProfiler](https://miniprofiler.com/dotnet/) wrap the objects of the ADO.NET provider. Bulk copy and some types need the original ones:

```cs
public class MiniProfilerInterceptor : UnwrapDataObjectInterceptor
{
    public override DbConnection UnwrapConnection(IDataContext dataContext, DbConnection connection)
        => connection is ProfiledDbConnection c ? c.WrappedConnection : connection;

    public override DbTransaction UnwrapTransaction(IDataContext dataContext, DbTransaction transaction)
        => transaction is ProfiledDbTransaction t ? t.WrappedTransaction : transaction;

    public override DbCommand UnwrapCommand(IDataContext dataContext, DbCommand command)
        => command is ProfiledDbCommand c ? c.WrappedCommand : command;

    public override DbDataReader UnwrapDataReader(IDataContext dataContext, DbDataReader dataReader)
        => dataReader is ProfiledDbDataReader r ? r.WrappedReader : dataReader;
}
```

## Migration

Interceptors replaced the events and virtual methods of the versions before 4.0. See [the release notes](../release-notes/4.0.0.md#migration-to-interceptors).
