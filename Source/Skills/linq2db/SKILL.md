---
name: linq2db
license: MIT
description: Guidance for LINQ to DB (linq2db), the .NET LINQ-to-SQL library, matching the package version it ships in. Use when writing, reviewing or debugging C# or F# code that uses linq2db or the LinqToDB namespaces (DataConnection, DataContext, DataOptions, mapping, ITable<T> queries, inserts, updates, bulk copy, merge, hints) or its companion packages (EF Core integration, remote contexts, DI), or when moving code from Entity Framework to linq2db.
---

# linq2db

## What linq2db is

- A translator from LINQ to SQL over ADO.NET. It is not a change-tracking ORM: no `SaveChanges`, identity map,
  lazy loading or migrations. A query runs when enumerated; every write is a statement you call:
  `db.Insert(item)`, `db.Update(item)`, `table.Where(...).Set(x => x.Col, v).Update()`, `query.Delete()`,
  `Merge`, `BulkCopy`. Related rows load with `LoadWith(x => x.Children)`, never on access.
- The SQL follows the shape of the query. See it with `query.ToSqlQuery().Sql`.

## Architecture

- `DataOptions` (provider, connection string, `MappingSchema`, options) is immutable; one per application.
- `DataConnection` holds one ADO.NET connection from first use to `Dispose`; `DataContext` opens one per
  command. Both are `IDataContext`; create one per operation (request, job) and dispose it.
- A provider is `UseSqlServer(...)`, `UsePostgreSQL(...)`, ... plus the database's ADO.NET package
  (`Microsoft.Data.SqlClient`, `Npgsql`, ...), which linq2db does not bring.
- A query is an expression tree, translated to a SQL AST, optimized, rendered by the provider, and cached by
  expression shape.

## Namespaces

- `LinqToDB`: `DataOptions` (`UseXxx`), `Sql`, `ITable<T>`, LINQ extensions (`Set`, `Merge`, `LoadWith`).
- `LinqToDB.Async`: `ToListAsync`, `CountAsync`, `AsAsyncEnumerable`; without it .NET 10 binds them to
  `System.Linq.AsyncEnumerable` and the call does not compile.
- `LinqToDB.Data`: `DataConnection`, `DataParameter`, `BulkCopyOptions`, `Query` / `Execute` with SQL text.
- `LinqToDB.Mapping`: attributes, `MappingSchema`, `FluentMappingBuilder`, `ValueConverter<,>`.
- `LinqToDB.Interceptors`: `CommandInterceptor` ...; `LinqToDB.Common`: `Option<T>`.
- `LinqToDB.DataProvider.<Db>`: `SQLiteProvider`, `SqlServerVersion`, `OracleVersion`, hint markers.
- `LinqToDB.Concurrency`: `UpdateOptimistic`. `TraceLevel`: `System.Diagnostics`.

## Traps

1. **`[Table]` maps only attributed members.** With `[Table]`, a property without `[Column]`,
   `[PrimaryKey]` or `[Identity]` is silently not mapped (`IsColumnAttributeRequired` defaults to true).
   Without `[Table]`, every public property or field of a scalar type (not an entity or a collection) maps by
   name.
2. **Lifetime.** Build `DataOptions` once. Equal options rebuilt per call share cached queries (interceptors
   count by type, delegates by method), but `UseBeforeConnectionOpened` / `UseAfterConnectionOpened` called per
   call make every query a cache miss and are never released; for per-call connection setup add a
   `ConnectionInterceptor` with `db.AddInterceptor(...)`. Temp tables and session state need one open
   connection: use `DataConnection` (a `DataContext` only with `SetKeepConnectionAlive(true)`). A
   `TransactionScope` must exist before the connection opens; otherwise use `db.BeginTransaction()`.
3. **No silent client evaluation.** A call with no SQL translation in `Where`, `OrderBy`, `GroupBy` or a join
   throws. Only the final `Select` computes untranslatable parts on the client. Map a .NET method to SQL with
   `[ExpressionMethod]` or `[Sql.Expression]`.
4. **Parameters and literals.** Captured variables become SQL parameters; constants written in the
   expression become literals and part of the cache key. Do not build queries from varying constants;
   `Sql.Parameter(x)` forces a parameter; `Sql.Constant(x)` a literal only where the provider can write the type as
   one (a `TimeSpan` on SQLite stays a parameter).
5. **Writes are explicit.** Loading entities, changing them and expecting them saved does nothing. Update in
   place with `table.Where(...).Set(...).Update()`; `InsertOrReplace` needs a caller-supplied key, not an
   identity.

## Areas

- Configuration: keep what `UseXxx` returns; `UseMaxRetryCount` alone retries nothing.
  [configuration.md](references/configuration.md)
- DI, ASP.NET Core, logging (`linq2db.Extensions`): `AddLinqToDBContext<T>`, constructor takes `DataOptions<T>`.
  [dependency-injection.md](references/dependency-injection.md)
- Providers: `linq2db` has no ADO.NET driver; pass the dialect version to skip detection.
  [providers.md](references/providers.md)
- Connections, transactions. [transactions.md](references/transactions.md)
- Mapping (attributes, fluent, conversions, enums, inheritance, query filters): fluent needs `.Build()`.
  [mapping.md](references/mapping.md)
- Null comparison: the default adds `IS NULL` terms; `CompareNulls.LikeSql` changes results.
  [null-comparison.md](references/null-comparison.md)
- Joins, `GroupBy`, CTEs (recursive too), set operations, window functions, pivot, `NULLS LAST`: `GroupBy` must end in
  aggregates.
  [queries.md](references/queries.md)
- Associations, eager loading: never lazy; `LoadWith`, strategies, transaction.
  [eager-loading.md](references/eager-loading.md)
- Insert, update, delete, identity, `OUTPUT`, optimistic concurrency.
  [writes.md](references/writes.md)
- Merge, upsert: no `MERGE` on SQLite, MySQL, PostgreSQL before 15, SQL Server 2005, Access, SQL CE; there and on SAP
  HANA `Upsert` works only matched on the primary key, `InsertOrUpdate` with a key selector on any unique column;
  neither on ClickHouse or YDB.
  [merge.md](references/merge.md)
- Bulk copy: only SQL Server, ClickHouse, DuckDB, Informix, YDB default to the native API.
  [bulk-copy.md](references/bulk-copy.md)
- Raw SQL: `FromSql($"...{v}")` parameterizes; `Query<T>` / `Execute` take a plain string: `@name` (Oracle `:name`) +
  `new { name }`; both work on a `DataContext`.
  [raw-sql.md](references/raw-sql.md)
- .NET methods as SQL: `[ExpressionMethod]`, `[Sql.Expression]`. [sql-extensions.md](references/sql-extensions.md)
- Interceptors: on async calls `CommandInterceptor` and `ConnectionInterceptor` run their `...Async` overrides, not the
  sync ones (`CommandInitialized` runs for both).
  [interceptors.md](references/interceptors.md)
- Query and table hints, typed and text; row locks (`NOLOCK`, `UPDLOCK`, `FOR UPDATE SKIP LOCKED`).
  [hints.md](references/hints.md)
- APIs added in 6.4 and later: where each one lives. [recent-changes.md](references/recent-changes.md)
- `CreateTable`, temp tables, schema reading: no foreign keys, indexes or migrations. [ddl.md](references/ddl.md)
- Performance: [performance.md](references/performance.md). Tests, tracing: [testing.md](references/testing.md)
- Analyzers L2DB1001-1005 (Info by default). [analyzers.md](references/analyzers.md)
- Code from linq2db 5 or older. [migration-v6.md](references/migration-v6.md)
- `linq2db.Compat`: app.config connection strings on .NET (Core) and .NET Framework 4.6.2. [compat.md](references/compat.md)
- `linq2db.EntityFrameworkCore`: `ToLinqToDB()` on EF queries, `...AsyncLinqToDB` materializers.
  [efcore.md](references/efcore.md)
- `linq2db.Remote.*` (gRPC, SignalR, HttpClient, WCF): writes need `allowUpdates` on the server.
  [remote.md](references/remote.md)
- `linq2db.FSharp`: `UseFSharp()` for records, options and single-case unions. [fsharp.md](references/fsharp.md)
- `linq2db.cli` (scaffold, schema, query, MCP), T4. [scaffolding.md](references/scaffolding.md)
- `linq2db.Identity`: Identity stores via `AddLinqToDBStores<TContext>()`; its tables get no foreign keys or indexes.
- `linq2db.Tools`: `ComparerBuilder`, `Map.GetMapper<TFrom, TTo>()`, `ActivityStatistics`.

## Checking an API

`linq2db.xml` in the restored package (`<global-packages>/linq2db/<version>/lib/<tfm>/linq2db.xml`; from a
skill read inside the package, `../../lib/<tfm>/linq2db.xml`) has the signatures and remarks for this
version. Search it by member name. Most provider hint helpers and `AsXxx()` markers are not in it. Do not use
`LinqToDB.Internal.*` types in application code.
