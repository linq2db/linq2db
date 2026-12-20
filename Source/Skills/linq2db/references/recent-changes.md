# Recent changes

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if you use an API added in 6.4 or later: models
do not know them from training data. Each entry names the version that added it.

```csharp
// 6.4 window functions: the window is a lambda
Rank = Sql.Window.RowNumber(w => w.PartitionBy(s.RegionId).OrderByDesc(s.Amount)),
Sum  = Sql.Window.Sum(s.Amount, w => w.PartitionBy(s.RegionId).OrderBy(s.Date).RowsBetween.Unbounded.And.CurrentRow),

// 6.4 keyed query filters (fluent mapping), dropped per query by key
builder.Entity<Order>().HasQueryFilter("SoftDelete", o => !o.IsDeleted);
db.GetTable<Order>().IgnoreFilters(["SoftDelete"]);

// 6.4 insert-or-update, matched on the primary key (Sku) by default; a Match on other columns
// needs MERGE (not on SQLite, MySQL, PostgreSQL before 15, SQL Server 2005, Access, SQL CE, nor on
// SAP HANA); none on ClickHouse, YDB
db.GetTable<Product>().Upsert(product, u => u
    .Update(v => v.Ignore(x => x.CreatedAt)));

// 6.4 NULLS FIRST / LAST
db.GetTable<Ticket>().OrderBy(t => t.DueDate, Sql.NullsPosition.Last);

// 6.7 several reads in one batch: a page and its total
var (total, page) = db.QueryBatch(
    () => db.GetTable<Product>().Count(),
    () => db.GetTable<Product>().OrderBy(p => p.Id).Skip(skip).Take(take).ToList());

// 6.7 pivot of a group: one cell per value of a set known only at run time
var byYear = db.GetTable<Sale>()
    .GroupBy(s => s.Category)
    .Select(g => new
    {
        g.Key,
        Cells = g.Pivot(s => s.Year, years).Cell(rows => rows.Sum(s => s.Amount), y => $"Y{y}").AsDictionary(),
    })
    .ToList();                                         // byYear[0].Cells.Get<decimal>("Y2025")

// 6.7 unpivot: columns to rows (name, value); NULL cells dropped unless UnpivotNulls.IncludeNulls
var quarters = db.GetTable<Plan>()
    .Unpivot((p, name, value) => new { p.Id, Quarter = name, Amount = value },
        p => p.Q1, p => p.Q2, p => p.Q3, p => p.Q4);
```

- 6.4 eager loading per query: `.LoadWith(...).WithKeyedLoadStrategy()` (children by `WHERE key IN`) or
  `.WithUnionLoadStrategy()`; for all queries `UseDefaultEagerLoadingStrategy(...)`.
- 6.4 entity `table.Insert(item, i => i.Set(x => x.Col, () => value))` / `table.Update(item, u => u.Ignore(...))` on
  `ITable<T>` (not on the context); `Sql.NewGuid7()`.
- 6.5 `[Duration(DurationUnit.Second)]` on a `TimeSpan` column stored as a number makes `TimeSpan`
  comparisons and arithmetic translate.
- 6.5 `db.UpdateOptimisticWithRefresh(entity)` (`LinqToDB.Concurrency`) also refreshes the entity's version
  column, so the instance can be updated again.
- 6.6 `UseCombinedCommands(true)` sends an eager load in one round trip on SQL Server, PostgreSQL, MySQL and SQLite;
  keyed loads still run their queries separately; a union load is one command already where the database has CTEs
  and window functions.
- 6.6 a nullable comparison used as a value (`IsOne = p.Value1 == 1`) is `false`, not `NULL`, when an operand is
  `NULL`; an eager load outside a transaction of yours reads all parent rows before returning the first one.
- 6.7 `UseEagerLoadingTransaction(false)` turns off the transaction eager loads open in every 6.x (`RepeatableRead` on
  most providers; SQLite and YDB `Serializable`, Oracle `ReadCommitted`): against deadlocks, reads are then not
  consistent. `UseEagerLoadingIsolationLevel(IsolationLevel.ReadCommitted)` changes its level. Parent rows are still
  read to the end first.
- 6.7 `QueryBatch` sends one command on SQL Server, PostgreSQL, SQLite and MySQL without `UseCombinedCommands`
  (`MySql.Data` needs it); elsewhere and on remote contexts its statements run one after another.
  `db.CreateQueryBatch()` collects reads from several call sites (`AddRequest(() => ...)`, then `Execute()`).
- 6.7 `Sql.AtTimeZone(value, zone)`: server side only; the database reads the zone name: Windows
  (`"Central European Standard Time"`) on SQL Server 2016+, IANA (`"Europe/Berlin"`) on PostgreSQL, Oracle, DuckDB,
  ClickHouse and YDB. Only SQL Server and Oracle return the zone's offset; elsewhere a `DateTime` value comes back at
  `+00:00`, and only components can be read from a converted `DateTimeOffset`.
- 6.7 `table.InsertWithOutputQuery(() => new T { ... })`: the inserted rows as a composable query, in one statement;
  PostgreSQL only.
