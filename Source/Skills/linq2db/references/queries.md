# Queries: joins, grouping, CTEs

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if you write joins, `GroupBy`, common table
expressions (recursive ones too) or set operations. Null semantics are in
[null-comparison.md](null-comparison.md).

- Joins: LINQ `join` and `from ... from ...` work; so do `query.InnerJoin(...)`, `LeftJoin`, `RightJoin`, `FullJoin`
  and `Join(SqlJoinType, ...)`. `from c in db.Child.LeftJoin(c => c.ParentId == p.Id)` inside a query reads like SQL;
  `DefaultIfEmpty()` gives a left join too.
- `GroupBy` must end in aggregates (`g.Count()`, `g.Sum(...)`, `g.Key`). Enumerating the rows of a group throws
  (guard on by default): select aggregates, or call `.AsEnumerable()` before `GroupBy` to group on the client.
- Tuples do not compile inside an `IQueryable` lambda (CS8143: an expression tree has no tuple literal): select an
  anonymous type or a class, and build tuples after `ToList()` / `AsEnumerable()`.
- Async (`using LinqToDB.Async;`): `await query.ToListAsync(ct)`, `CountAsync(ct)`. To stream rows,
  `AsAsyncEnumerable()` takes no token: `await foreach (var o in query.AsAsyncEnumerable().WithCancellation(ct))`.
- `Concat` is `UNION ALL`, `Union` is `UNION`.
- Window functions (6.4), in a `Select`; the window is a lambda. Filter on the result in an outer `Where`.
- `OrderBy(x => x.Col, Sql.NullsPosition.Last)` (6.4) writes `NULLS FIRST` / `NULLS LAST` where the database has them.
- Pivot (6.7): one cell per value of a set known at run time. Unpivot (6.7): columns to (name, value) rows; `NULL`
  cells are dropped unless `UnpivotNulls.IncludeNulls`.
- CTE: `query.AsCte("name")` turns a query into a `WITH` clause; use the result like a table.
- Recursive CTE: `db.GetCte<T>(cte => anchor.Concat(recursivePart), "name")`, where `T` is a class (not an anonymous
  type), both parts `select new T { ... }` setting the same members, and the recursive part joins `cte`.
- `query.TagQuery("text")` adds a comment to the SQL; `query.AsSubQuery()` forces a subquery boundary.

```csharp
sealed class CategoryNode { public int Id; public int? ParentId; public int Level; }

var tree = db.GetCte<CategoryNode>(cte =>
        db.GetTable<Category>().Where(c => c.ParentId == null)
            .Select(c => new CategoryNode { Id = c.Id, ParentId = c.ParentId, Level = 0 })
        .Concat(
            from c in db.GetTable<Category>()
            from p in cte.InnerJoin(p => p.Id == c.ParentId)
            select new CategoryNode { Id = c.Id, ParentId = c.ParentId, Level = p.Level + 1 }),
    "CategoryTree");

var rows = tree.OrderBy(n => n.Level).ToList();
```

```csharp
var orders = db.GetTable<Order>();

var top = orders
    .Select(o => new
    {
        o.Id,
        Rank    = Sql.Window.RowNumber(w => w.PartitionBy(o.Region).OrderByDesc(o.Total)),
        Running = Sql.Window.Sum(o.Total,
            w => w.PartitionBy(o.Region).OrderBy(o.Id).RowsBetween.Unbounded.And.CurrentRow),
    })
    .Where(r => r.Rank <= 3)
    .ToList();

int[] years = [2024, 2025];
var byYear = orders
    .GroupBy(o => o.Region)
    .Select(g => new
    {
        g.Key,
        Cells = g.Pivot(o => o.Year, years).Cell(rows => rows.Sum(o => o.Total), y => $"Y{y}").AsDictionary(),
    })
    .ToList();                                  // byYear[0].Cells.Get<decimal>("Y2025")

var quarters = orders.Unpivot((o, name, value) => new { o.Id, Quarter = name, Amount = value }, o => o.Q1, o => o.Q2);
```

Wrong: an anonymous type as the CTE's `T`, or `GroupBy(...).ToList()` to get the grouped rows.
