# The Sample Data Model

Most examples in this documentation use the database of a small shop. Its products belong to categories, and categories can have a parent. Customers have orders, and orders have items. `Stock` is the number of pieces in the warehouse.

```mermaid
erDiagram
    Categories ||--o{ Categories : "parent of"
    Categories ||--o{ Products   : "contains"
    Products   ||--o| Stock      : "has"
    Products   ||--o{ OrderItems : "sold as"
    Customers  ||--o{ Orders     : "places"
    Orders     ||--|{ OrderItems : "consists of"
```

`db` in the examples is an instance of `ShopDb`:

# [C#](#tab/csharp)

[!code-csharp[](~/../samples/CSharp/ShopDb.cs)]

# [F#](#tab/fsharp)

[!code-fsharp[](~/../samples/FSharp/ShopDb.fs)]

---

In F#, `ShopDb` calls `UseFSharp()` from the package `linq2db.FSharp`: records need it. See [F#](fsharp.md).

The SQL next to each example is generated from its code when this site is built, and tests run it on the databases shown. It contains all values, so that you can read it; by default, Linq To DB sends the values of variables as parameters. The examples and the model are [in the repository](https://github.com/linq2db/linq2db/tree/master/docs/samples).
