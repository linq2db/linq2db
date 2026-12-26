# Associations

An association is a property that stands for the related rows of another table. Queries use it like any other property, and Linq To DB writes the join.

An association is only a mapping. It creates no foreign key and needs none.

## Define an association

`ThisKey` names the key on this side, `OtherKey` the one on the other. Several members are separated by a comma.

[!code-csharp[](~/../samples/CSharp/Snippets/AssociationMapping.cs#attributes)]

The type of the property tells whether it is one row or many. The same with the fluent mapping:

[!code-csharp[](~/../samples/CSharp/Snippets/AssociationMapping.cs#fluent)]

The [command-line tool](../cli/index.md) and the [T4 templates](../t4.md) create associations from the foreign keys of a database.

## Use it in a query

The samples use the associations of a [small shop](../get-started/sample-model.md).

### To one row

An order always has a customer, so the association says `CanBeNull = false` and becomes an `INNER JOIN`:

[!include[](~/samples/associations/to-one.md)]

### To a row that may be missing

A top category has no parent. An association is optional unless you say otherwise, which makes it a `LEFT JOIN`:

[!include[](~/samples/associations/nullable.md)]

To take this from the nullable annotations of C# instead, set `Configuration.UseNullableTypesMetadata = true` when the application starts. It applies to all contexts, and to columns too. `CanBeNull` still wins where it is set.

> [!WARNING]
> An `INNER JOIN` drops the rows that have no match. With `CanBeNull = false` on an association whose row can be missing, the query silently returns fewer rows.

### To many rows

[!include[](~/samples/associations/to-many.md)]

A second `from` makes one row of each pair:

[!include[](~/samples/associations/flatten.md)]

## Associations with a condition

`ExpressionPredicate` names a method that returns an additional condition. As this sample shows, an association can also be a method outside the class, which helps when the class is generated.

[!include[](~/samples/associations/predicate.md)]

`QueryExpressionMethod` replaces the keys with a query of your own. This one finds the latest order of a customer:

[!include[](~/samples/associations/query.md)]

## Load the related rows

Using an association in a query doesn't fill the property. See [Loading related rows](../sql/eager-loading.md).

## Other attribute properties

| Property | For |
|---|---|
| `Storage` | The field or property that `LoadWith` writes to, if it is not the association itself |
| `AssociationSetterExpressionMethod` | How `LoadWith` writes the value, for a type that needs more than an assignment |
| `AliasName` | The table alias in the SQL |
| `Configuration` | The database this association is for |
