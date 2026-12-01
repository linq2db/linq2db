# Queries: joins, grouping, CTEs

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if you write joins, `GroupBy`, common table
expressions (recursive ones too) or set operations. Window functions are in
[recent-changes.md](recent-changes.md), null semantics in [null-comparison.md](null-comparison.md).

- Joins: LINQ `join` and `from ... from ...` work; so do `query.InnerJoin(...)`, `LeftJoin`, `RightJoin`, `FullJoin`
  and `Join(SqlJoinType, ...)`. `from c in db.Child.LeftJoin(c => c.ParentId == p.Id)` inside a query reads like SQL;
  `DefaultIfEmpty()` gives a left join too. A correlated subquery in `from` becomes `CROSS APPLY` / `OUTER APPLY`
  or `LATERAL` where the database has it.
- `GroupBy` must end in aggregates (`g.Count()`, `g.Sum(...)`, `g.Key`). Enumerating the rows of a group throws
  (guard on by default): select aggregates, or call `.AsEnumerable()` before `GroupBy` to group on the client.
- `Concat` is `UNION ALL`, `Union` is `UNION`.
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

Wrong: an anonymous type as the CTE's `T`, or `GroupBy(...).ToList()` to get the grouped rows.
