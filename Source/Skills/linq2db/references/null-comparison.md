# Null comparison (CompareNulls)

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if a query compares nullable values, the SQL has
unexpected `IS NULL` / `OR` terms, or rows with `NULL` appear or vanish.

- Default `CompareNulls.LikeClr`: comparisons keep C# semantics. `x.Value != 10` becomes
  `Value <> 10 OR Value IS NULL`, `x.Value == y.Value` (also in `InnerJoin(predicate)`) matches two
  `NULL`s (a LINQ `join ... equals` on a single key stays a plain `=`; on a composite key, `new { ... } equals
  new { ... }`, the `NULL` terms stay), and `x.Name == name` with a
  `null` variable becomes `IS NULL`. The extra terms can stop an index from being used.
- `UseCompareNulls(CompareNulls.LikeSql)`: plain SQL three-valued logic. `!= 10` drops `NULL` rows, and a comparison with
  a `null` parameter matches nothing (`= NULL`).
- `CompareNulls.LikeSqlExceptParameters`: SQL semantics, but a `null` parameter still becomes `IS NULL`: the choice
  for index-friendly SQL where `Where(x => x.City == city)` must still find `NULL` rows when `city` is `null`. It is what the
  obsolete `UseCompareNullsAsValues(false)` maps to, not `LikeSql`.
- Set it in `DataOptions` for all queries, or for a block with `using (db.UseLinqOptions(o => o with { CompareNulls = ... }))`.
- 6.6 a nullable comparison used as a value (`IsOne = p.Value1 == 1`) is `false`, not `NULL`, when an operand is
  `NULL`.
- Where only the SQL form matters, write it: `x.Value != 10 && x.Value != null`.

```csharp
var options = baseOptions.UseCompareNulls(CompareNulls.LikeSql);   // index-friendly SQL, SQL null semantics
```

Wrong: switching to `LikeSql` for speed and keeping `Where(x => x.Name == name)` where `name` can be `null`.
