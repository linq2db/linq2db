# Recent changes

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if you use an API added in 6.4 or later. Each is
described in the file of its area; this is the map.

- 6.4 window functions, `NULLS LAST`; 6.7 pivot, unpivot: [queries.md](queries.md).
- 6.4 keyed query filters, 6.5 `[Duration]`: [mapping.md](mapping.md).
- 6.4 `Upsert`: [merge.md](merge.md).
- 6.4 `Insert(item, ...)` / `Update(item, ...)` on `ITable<T>`, `Sql.NewGuid7()`, 6.5 `UpdateOptimisticWithRefresh`,
  6.7 `InsertWithOutputQuery`: [writes.md](writes.md).
- 6.4 eager-load strategies, 6.6 `UseCombinedCommands`, 6.7 eager-load transaction and isolation level:
  [eager-loading.md](eager-loading.md).
- 6.6 a nullable comparison used as a value is `false`, not `NULL`: [null-comparison.md](null-comparison.md).
- 6.7 `QueryBatch`: [performance.md](performance.md); `AtTimeZone`: [sql-extensions.md](sql-extensions.md).
- 6.7 Oracle row locks: [hints.md](hints.md).
