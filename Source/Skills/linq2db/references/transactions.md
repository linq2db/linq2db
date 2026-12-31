# Connections and transactions

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if several statements must commit together, a
connection must stay open (temp tables, session settings), or you mix linq2db with ADO.NET code.

- `DataConnection` opens its connection on first use and keeps it until `Dispose`. `DataContext` opens one per
  command and closes it after; it keeps it open while a transaction is active or after `SetKeepConnectionAlive(true)`.
- Explicit transaction: `using var tr = db.BeginTransaction(IsolationLevel.ReadCommitted);` ... `tr.Commit();`.
  Disposing it without `Commit` rolls back. `BeginTransactionAsync` / `CommitAsync` for async code. On a
  `DataContext` it returns a `DataContextTransaction`: `CommitTransaction()` / `CommitTransactionAsync()`.
- `TransactionScope`: create it before the connection opens (before the first query of a new `DataConnection`), with
  `TransactionScopeAsyncFlowOption.Enabled` around `await`; then `scope.Complete()`.
- Existing ADO.NET objects: `new DataOptions().UseConnection(provider, dbConnection)` or
  `UseTransaction(provider, dbTransaction)`; linq2db then does not dispose them.
- Eager loads open their own short transaction when none is active ([eager-loading.md](eager-loading.md)).
- Not thread-safe: one context per thread or request; no parallel queries on one context.

```csharp
using var db = new DataConnection(options);
using var tr = await db.BeginTransactionAsync();

await db.GetTable<Account>().Where(a => a.Id == from).Set(a => a.Balance, a => a.Balance - amount).UpdateAsync();
await db.GetTable<Account>().Where(a => a.Id == to).Set(a => a.Balance, a => a.Balance + amount).UpdateAsync();

await tr.CommitAsync();
```

Wrong: `BeginTransaction()` on one context and the statements on another, or a `TransactionScope` created after
the connection has opened.
