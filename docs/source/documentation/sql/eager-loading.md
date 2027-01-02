# Loading Related Rows

A query returns what it selects. The orders of a customer are loaded only if the query asks for them, and there is no lazy loading: an [association](../how-to/associations.md) that wasn't loaded is `null` or empty.

There are two ways to ask:

- select a collection, when you need some columns or a type of your own;
- `LoadWith`, when you want the entities themselves.

## Select a collection

[!include[](~/samples/eager-loading/projection.md)]

The collection can be any query that uses the outer row, with or without an association. End it with `ToList`, `ToArray` or another method that makes a collection.

The orders come from a query of their own, which runs first. The customers are not repeated for each order. The number of queries depends on the query, never on the number of rows.

## LoadWith and ThenLoad

`LoadWith` fills an association of the entity, `ThenLoad` continues from the one before it:

[!include[](~/samples/eager-loading/load-with.md)]

A single row, like the customer here, is joined to the main query. A collection gets its own.

The second parameter changes what is loaded. It can filter, sort, and call `LoadWith` in turn:

[!include[](~/samples/eager-loading/load-with-filter.md)]

This filter limits the orders only. Customers without a shipped order are returned with an empty list; add a `Where` to leave them out.

## Strategies

The queries for the collections can be written in three ways. The rows are the same.

| Strategy | For one query | How the collections are loaded | Good for |
|---|---|---|---|
| `Default` | `WithSeparateLoadStrategy()` | One query per collection, which repeats the main query as a sub-query | Most queries |
| `KeyedQuery` | `WithKeyedLoadStrategy()` | The main query runs first, then one query per collection with the keys it found | An expensive main query, or wide rows |
| `CteUnion` | `WithUnionLoadStrategy()` | All of them in one statement, as a `UNION ALL` over a common table expression | Several collections and a slow network |

Set the strategy for all queries with `UseDefaultEagerLoadingStrategy`:

[!code-csharp[](~/../samples/CSharp/Snippets/EagerLoadingOptions.cs#strategy)]

A strategy that can't express a query falls back to the next simpler one: `CteUnion` to `KeyedQuery`, and that to `Default`. `CteUnion` does so, for example, when one collection is matched by one column and another by two.

[!include[](~/samples/eager-loading/union.md)]

`UseCombinedCommands(true)` is another way to save round trips on SQL Server, PostgreSQL, MySQL, MariaDB and SQLite: the queries of the `Default` strategy are sent together. Those of `KeyedQuery` still run one by one.

## Transactions

A query that loads collections consists of several statements, so another connection could change the data between them. Linq To DB therefore opens a transaction around them, unless there is one already. `UseEagerLoadingTransaction(false)` turns that off, and `UseEagerLoadingIsolationLevel` sets its isolation level.

## Pitfalls

- **Usually, all main rows are read before you get the first one.** Page a large result with `Skip` and `Take`.
- **A collection in a `select` is easy to add by accident.** With `UseImplicitCollectionLoading(ImplicitCollectionLoading.Throw)` such a query fails, unless it uses `LoadWith` or names a strategy.
- **`GroupBy` without an aggregate would load every group.** Linq To DB refuses such a query. If it is what you want, call `DisableGuard()` on it.
