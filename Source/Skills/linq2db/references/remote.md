# Remote contexts (gRPC, SignalR, HttpClient, WCF)

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if a client (Blazor WebAssembly, a desktop app)
runs linq2db queries that execute on a server: the client sends the query, the server translates and runs it.

- Server: a `LinqService` over a context factory, exposed by a transport. With DI register the context (a
  `DataConnection`) and the service: `services.AddLinqToDBContext<IAppDb, AppDb>(...)` and
  `services.AddLinqToDBService<IAppDb>(allowUpdates)` (`linq2db.Extensions`). Without DI:
  `new LinqService { AllowUpdates = true }` (contexts from named configurations).
- Updates are refused unless allowed: `allowUpdates: true` / `AllowUpdates = true` (HttpClient:
  `AddLinqToDBController<IAppDb>(allowUpdate: true)` alone; with `AddLinqToDBService` too, the first call's flag wins).
- Client: a context class derived from the transport's data context, implementing the same interface as the server
  context so code can use either. LINQ queries and LINQ writes look the same as with `DataConnection`; SQL text
  (`Query<T>`, `Execute`), `BulkCopy` other than `BulkCopyType.RowByRow`, and `BeginTransaction` are not available
  (group writes with `BeginBatch()` / `CommitBatch()`). Prefer async calls (required in the browser).
- Client and server use the same linq2db version; give both the same custom `MappingSchema` if you have one.

| Transport | Server package, setup | Client package, context |
|---|---|---|
| gRPC | `linq2db.Remote.Grpc`: `AddGrpc(); AddCodeFirstGrpc();` (protobuf-net.Grpc.AspNetCore), a scoped `new GrpcLinqService(linqService, transferInternalExceptionToClient)`, `MapGrpcService<GrpcLinqService>()` | same package: `GrpcDataContext(GrpcChannel)`; share one long-lived `GrpcChannel` |
| SignalR | `linq2db.Remote.SignalR.Server`: `AddLinqToDBService<IAppDb>()`, `AddSignalR()`, `MapHub<LinqToDBHub<IAppDb>>("/hub/linq2db")` | `linq2db.Remote.SignalR.Client`: `AddLinqToDBSignalRDataContext<IAppDb>(hubUri, c => new AppClientDb(c))`, then `await sp.InitSignalRAsync<IAppDb>()` |
| HttpClient | `linq2db.Remote.HttpClient.Server`: `AddControllers().AddLinqToDBController<IAppDb>()`, `MapControllers()` | `linq2db.Remote.HttpClient.Client`: `AddLinqToDBHttpClientDataContext<IAppDb>(baseAddress, c => new AppClientDb(c))`, then `await db.InitHttpClientAsync()` |
| WCF (.NET Framework) | `linq2db.Remote.Wcf`: `ServiceHost` with `new WcfLinqService(linqService, true)` on `IWcfLinqService` | `WcfDataContext(binding, endpointAddress)` |

```csharp
// client, HttpClient transport
public sealed class AppClientDb(HttpClientLinqServiceClient client) : HttpClientDataContext(client), IAppDb
{
    public ITable<Order> Orders => this.GetTable<Order>();
}
```

Wrong: expecting writes to work against a service registered without `allowUpdates`, or running a remote client
on a different linq2db version than the server.
