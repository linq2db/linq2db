# LINQ to DB Tools

[![License](https://img.shields.io/github/license/linq2db/linq2db)](MIT-LICENSE.txt)

This package contains additional `Linq To DB` entity services:

- generators of `IEqualityComparer<T>` for entities
- generators of entity mappers from one type to another
- entity map classes
- SQL Server system schema mappings
- LINQ extensions for request-shaped queries (`LinqToDB.Tools.Linq`): `WhereIf`, `SelectColumns`, `OrderByColumns`

## Sorting by association paths

`OrderByColumns` accepts a dotted path as a column name. The path starts at a selected member of the projection and goes on through members and to-one associations; linq2db adds the joins (`LEFT JOIN` for a nullable association, `INNER JOIN` otherwise):

```csharp
var page = db.OrderLines
    .Select(l => new { l.Id, l.Qty, l.Order })
    .OrderByColumns([new OrderByColumn { Name = "Order.Customer.Name", Descending = true }], r => r.Id)
    .Take(20);
```

- Paths are on by default. Pass `allowPaths: false` to match each name as a whole member name only.
- Only to-one associations are allowed: a collection anywhere in the path throws `ArgumentException`.
- A path can reach columns that the projection does not return. When the names come from a client, that lets the client order by columns of associated tables (which leaks their values through the row order) and add joins to the query. Pass `allowPaths: false`, or select only flat values into a DTO first, so that no path can leave the projection.
