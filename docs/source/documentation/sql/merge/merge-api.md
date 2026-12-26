---
uid: Merge
---
# Merge

A merge makes the rows of one table match another source in a single statement: it inserts what is missing, updates what differs, and can delete what is gone. For a plain "insert or update by key", [`Upsert`](xref:Changing-Data#upsert) is shorter and works on more databases.

The samples keep the stock of a [small shop](../../get-started/sample-model.md), one row per product.

## A first merge

[!include[](~/samples/merge/first.md)]

Every merge has these parts, in this order:

1. **Target**: `Merge()` on the table to change.
2. **Source**: `Using(...)` with a list, a table or a query. `UsingTarget()` merges a table with itself.
3. **Match**: `OnTargetKey()` compares the primary keys. `On(...)` takes other columns or a condition.
4. **Operations**: at least one, such as `UpdateWhenMatched()`.
5. **`Merge()`** or `MergeAsync()`, which runs it.

Each call returns a new object and changes nothing before the last one. If you build a merge in steps, keep every result.

## Choose what to write

Without arguments, the operations copy the columns of the source row, except identity columns. With a lambda they write only what it names. The source can then have any type:

[!include[](~/samples/merge/setter.md)]

## Conditions

The operations whose name ends in `And` take a condition. Several operations can apply to the same row. The database runs the first one whose condition holds, so the order matters, and only the last one of a kind can go without a condition:

[!include[](~/samples/merge/conditions.md)]

## Rows that the source doesn't have

`DeleteWhenNotMatchedBySource` and `UpdateWhenNotMatchedBySource` work on the rows of the target without a match. They make the target an exact copy of the source:

[!include[](~/samples/merge/by-source.md)]

> [!WARNING]
> "Not in the source" means every other row of the table. If the source covers only a part, for example one warehouse, use the variant with `And` and repeat that condition, or the merge deletes the rest.

## Delete on Oracle

Oracle can't delete on its own. It can delete rows it has just updated. The condition sees the new values:

[!include[](~/samples/merge/then-delete.md)]

## Pitfalls

- **One source row per target row.** When two source rows match the same target row, most databases report an error. Group the source first.
- **Filter the source, not the match.** A condition such as `source.IsActive` inside `On` doesn't skip the inactive rows. It makes them "not matched", and they are inserted. Put it into `Using(query.Where(...))`.
- **An empty list still runs.** With `DeleteWhenNotMatchedBySource` it deletes everything. On Oracle, an insert from an empty list can fail with *cannot insert NULL*, so don't start the merge then.
- **A merge can still fail on a duplicate key** when two sessions run it at the same time. On SQL Server, add `HOLDLOCK` with `Merge("HOLDLOCK")`.

[Merge reference](merge-api-description.md) lists all methods and what each database supports. [OUTPUT and RETURNING](../output.md#merge) shows how to get the changed rows back.
