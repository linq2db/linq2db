# Entity Framework Core integration (linq2db.EntityFrameworkCore)

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if a project uses EF Core and wants linq2db for
some queries or writes (bulk copy, set-based update/delete, merge, CTEs, window functions) on the same `DbContext`.

- Package `linq2db.EntityFrameworkCore`; its major version follows EF Core (10.x for EF Core 10, 11.x for EF Core 11,
  3.x for EF Core 3.1). It reads the EF model: tables, columns, keys and associations need no linq2db attributes.
- Enable it on the options builder: `optionsBuilder.UseSqlServer(cs).UseLinqToDB()`, or call
  `LinqToDBForEFTools.Initialize()` once at startup.
- An EF query to linq2db: `dbContext.Orders.Where(...).ToLinqToDB()`; then linq2db operators (`Set(...).Update()`,
  `Delete()`, `InsertWithOutput`, `AsCte()`, `Sql.Window`, ...). A table: `dbContext.Orders.ToLinqToDBTable()` or
  `dbContext.GetTable<Order>()`.
- Async materializers of linq2db for these queries are suffixed to avoid clashing with EF's:
  `ToListAsyncLinqToDB()`, `FirstOrDefaultAsyncLinqToDB()`, ...
- Bulk copy straight from the context: `dbContext.BulkCopy(rows)` / `BulkCopyAsync`.
- A linq2db context on EF's connection and current transaction: `using var db = dbContext.CreateLinqToDBConnection();`
  (`CreateLinqToDBContext()` for an `IDataContext`; `CreateLinqToDBConnectionDetached()` for a new connection).
- linq2db writes bypass EF's change tracker; entities EF already tracks keep their old values. Entities read
  through `ToLinqToDB()` are attached to the tracker unless the query has `AsNoTracking()` or the context's
  `QueryTrackingBehavior` is `NoTracking` (`LinqToDBForEFTools.EnableChangeTracker`); entities read from
  `ToLinqToDBTable()` / `GetTable<T>()` are not, on a new connection
  ([linq2db#6765](https://github.com/linq2db/linq2db/issues/6765)).
- Extra linq2db options: `UseLinqToDB(b => b.AddInterceptor(...).AddCustomOptions(o => o.UseCompareNulls(...)))`.

```csharp
await dbContext.Orders
    .Where(o => o.Status == Status.Pending && o.Created < cutoff)
    .ToLinqToDB()
    .Set(o => o.Status, Status.Expired)
    .UpdateAsync();
```

Wrong: `ToListAsync()` on a query after `ToLinqToDB()` when both EF's and linq2db's `using`s are in scope (use the
`...LinqToDB` suffix), or expecting `SaveChanges` to see rows changed by linq2db.
