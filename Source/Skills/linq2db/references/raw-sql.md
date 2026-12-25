# Raw SQL

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if you run SQL text: a query LINQ cannot express, a
stored procedure, a statement with no result.

- Composable: `db.FromSql<T>($"SELECT ... WHERE x = {value}")` returns `IQueryable<T>`; LINQ on top of it (`Where`,
  joins, `Count`) wraps it as a subquery. Values in an interpolated string literal written in the call become
  parameters. `db.FromSqlScalar<T>(...)` is for a single-column result.
- A `string` built beforehand (`var sql = $"... {value}"; db.FromSql<T>(sql)`) is not interpolated by linq2db: the value
  is already text in the SQL. Pass values as `{0}` placeholders with arguments (`db.FromSql<T>("... {0}", value)`) or
  write the interpolated literal inside the call.
- Not composable; rows stream, so enumerate once or call `ToList()`. Extension methods of `IDataContext` in
  `LinqToDB.Data` (without that `using` they do not resolve), for a `DataContext` as well as a `DataConnection`:
  `db.Query<T>(sql, new { id })` (an anonymous object or `DataParameter`s; the SQL names the parameter `id` with the
  driver's own marker: `@id` on SQL Server, PostgreSQL,
  MySQL and SQLite, `:id` on Oracle), `db.Execute(sql, ...)` returns the affected count,
  `db.Execute<T>(sql, ...)` a scalar, `db.QueryProc<T>("proc", ...)` / `db.ExecuteProc("proc", ...)` call a stored
  procedure. Async forms: `QueryToListAsync`, `ExecuteAsync`, `QueryProcAsync`.
- Typed parameters: `new DataParameter("id", value, DataType.Int32)`; output parameters with
  `Direction = ParameterDirection.Output`: read `.Value` once all rows are read (`QueryToListAsync` never fills it:
  [linq2db#6762](https://github.com/linq2db/linq2db/issues/6762)).
- Columns map to `T` by name, using its mapping (`[Column("name")]`).
- A SQL fragment inside LINQ: `Sql.Expr<T>($"...")`, or a mapped function: see [sql-extensions.md](sql-extensions.md).

```csharp
var minTotal = 100m;
var big = db.FromSql<Order>($"SELECT * FROM orders WHERE total > {minTotal}")
    .Where(o => o.CustomerId == customerId)
    .ToList();

var updated = db.Execute("UPDATE orders SET archived = 1 WHERE created < @cutoff", new { cutoff });
```

Wrong: `db.FromSql<Order>("SELECT * FROM orders WHERE name = '" + name + "'")`, building the interpolated string into a
`string` variable first, or `db.Query<T>($"... {value}")` / `db.Execute($"... {value}")`: those take a plain
`string`, so the value is pasted into the SQL text (SQL injection). Use `@name` (Oracle `:name`) with `new { name }`
there, or `FromSql($"...")`, which writes the right marker.
