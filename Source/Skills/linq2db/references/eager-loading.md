# Associations and eager loading

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if entities have navigation properties, related rows
must load with the parent, or an eager load is slow, deadlocks or reads too much.

- A navigation property needs `[Association(ThisKey = nameof(Id), OtherKey = nameof(OrderItem.OrderId))]` (or fluent
  `.Association(...)`). It is never loaded on access: an unloaded collection stays `null`.
- In a query an association is a join: `o.Customer.Name` in `Where` or `Select` needs no load.
- Load it with the result: `db.Orders.LoadWith(o => o.Items).ThenLoad(i => i.Product)`; filter or order the loaded
  rows with `LoadWith(o => o.Items, q => q.Where(i => !i.Deleted))`. A collection projected in `Select`
  (`Items = o.Items.ToList()`) loads the same way.
- One query per loaded collection, not one per parent. Strategies (6.4): default (children joined to the
  `DISTINCT` parent query), `.WithKeyedLoadStrategy()` (parents buffered, children by `WHERE key IN`; for wide or
  costly parent queries), `.WithUnionLoadStrategy()` (parents and all child collections in one `UNION ALL` query
  where the database has CTEs and window functions, else keyed). For every query: `UseDefaultEagerLoadingStrategy(...)`.
  `UseCombinedCommands(true)` (6.6) sends the default strategy's queries in one round trip on SQL Server, PostgreSQL,
  MySQL and SQLite; keyed loads still run theirs separately; a union load is one command already where the database has
  CTEs and window functions.
- Parent rows are read to the end before the first one is returned, and the queries run in a transaction linq2db
  opens unless one is active (`RepeatableRead` on most providers; SQLite and YDB
  `Serializable`, Oracle `ReadCommitted`). Against deadlocks or long
  locks (6.7): `UseEagerLoadingIsolationLevel(IsolationLevel.ReadCommitted)` or `UseEagerLoadingTransaction(false)`.

```csharp
[Table] public class Order
{
    [PrimaryKey, Identity] public int Id { get; set; }
    [Column] public DateTime Created { get; set; }
    [Association(ThisKey = nameof(Id), OtherKey = nameof(OrderItem.OrderId))]
    public List<OrderItem> Items { get; set; } = null!;
}

var orders = db.GetTable<Order>()
    .Where(o => o.Created >= since)
    .LoadWith(o => o.Items, q => q.OrderBy(i => i.Line))
    .WithKeyedLoadStrategy()
    .ToList();

// once, on the shared options: eager loads read at READ COMMITTED instead of the provider default
var options = baseOptions.UseEagerLoadingIsolationLevel(IsolationLevel.ReadCommitted);
```

Wrong: reading `order.Items` without `LoadWith` and expecting a lazy load, or querying children in a loop per parent.
