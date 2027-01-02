---
uid: mapvalue
---
# Mapping Enums and Values

## Numbers

An enum is stored as its number, and needs no mapping:

[!include[](~/samples/enum-values/number.md)]

Give the members explicit numbers, as `OrderStatus` in the [sample model](../get-started/sample-model.md) does. Without them, a member inserted in the middle changes the meaning of the rows you already have.

## Other values

`MapValue` says which value of the column a member stands for. The column can be text, a character or a number:

[!include[](~/samples/enum-values/map-value.md)]

The values are used in both directions, in queries, inserts and updates. Give every member a value: if one has none, the numbers are stored for all of them.

## Several values for one member

A member can have more than one `MapValue`. All of them are read, and the one with `IsDefault` is written. A filter also uses only that one, so it doesn't find rows that hold another value:

[!code-csharp[](~/../samples/CSharp/Snippets/EnumValues.cs#several)]

## A value for one database

`Configuration` limits a value to one database:

[!code-csharp[](~/../samples/CSharp/Snippets/EnumValues.cs#configuration)]

## Get the value in code

[!code-csharp[](~/../samples/CSharp/Snippets/EnumValues.cs#convert)]

## Store all enums by name

To store the names of the members without a `MapValue` on each, change the default type of enums in a [mapping schema](mapping.md#fluent-mapping):

[!code-csharp[](~/../samples/CSharp/Snippets/EnumValues.cs#names)]

## Pitfalls

- **A value that no member has.** Reading it fails if the enum uses `MapValue`. A `CHECK` constraint on the column or a foreign key to a table of the values keeps such rows out.
- **Generated classes.** The scaffolding tools make a `char` or `string` property of such a column. Change its type in the [interceptors](../cli/customization.md) of the command-line tool, or in the [T4 template](../t4.md).
