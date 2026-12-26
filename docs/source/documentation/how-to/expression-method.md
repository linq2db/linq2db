---
uid: Expression-Method
---
# Reusing Expressions with ExpressionMethod

A query can call your own method if Linq To DB knows an expression for it. `ExpressionMethod` names the method that returns this expression. The call is replaced by the expression, and the result is translated as if you had written it in the query.

Use it for a rule that several queries share, such as what counts as an open order. For a function of the database, see [Custom SQL functions](teach-linq2db-convert-custom-net-code-to-sql.md).

## A method

[!include[](~/samples/expression-method/method.md)]

The expression has the parameters and the result of the method. The body of the method itself runs only outside a query. If that makes no sense, throw an exception there.

## Parameters

[!include[](~/samples/expression-method/parameters.md)]

The method and its expression may differ, as they do here: a range of dates can use an index on the column, `Year` can't.

An extra last parameter of type `IDataContext` gives the expression access to other tables. You don't pass it in the call.

## A property that is loaded

With `IsColumn = true`, a property is calculated by the database and filled whenever the entity is read:

[!include[](~/samples/expression-method/column.md)]

Without `IsColumn`, a property can be used in queries, but is not loaded with the entity. In a [fluent mapping](mapping.md#fluent-mapping), `IsExpression` does the same.

## Methods you can't change

`Expressions.MapMember` gives an expression to a method or property of .NET or another library:

[!code-csharp[](~/../samples/CSharp/Snippets/CustomSql.cs#map-member)]

The mapping is for the whole application. Pass a [provider name](../general/databases.md) as the first argument to limit it to one database.

## Pitfalls

- **The expression method takes no parameters.** Pass what changes as a parameter of the method itself.
- **The expression is repeated for every call.** Where the same call is used in `where` and in `select`, `let total = o.Total()` avoids the second copy on databases that support it.
- **It must be translatable.** A method inside the expression that Linq To DB doesn't know fails as it would in the query.
