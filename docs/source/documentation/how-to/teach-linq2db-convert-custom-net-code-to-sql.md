# Custom SQL Functions

Linq To DB translates the usual methods of .NET, and has many SQL functions in the `Sql` class. This page is about the rest. Choose the first that fits:

| You want to | Use |
|---|---|
| Use some SQL once, in one query | [`Sql.Expr`](#sql-in-one-query) |
| Call a function of the database | [`Sql.Function`](#a-function) |
| Use another form of SQL, such as an operator | [`Sql.Expression`](#an-expression) |
| Reuse a part of a query, written in C# | [`ExpressionMethod`](expression-method.md) |
| Translate a method of .NET or of another library | [`MapMember`](expression-method.md#methods-you-cant-change) |
| Decide in code what SQL to write | [A member translator](#a-member-translator) |

## SQL in one query

[!include[](~/samples/custom-sql/inline.md)]

The values in the text become columns or parameters, so this is safe from SQL injection. Don't build the text by concatenation.

For a whole query in SQL, use `db.FromSql<T>($"SELECT …")`. The result can be used like a table.

## A function

[!include[](~/samples/custom-sql/function.md)]

The first argument is the name of the function. Without it, the name of the method is used.

`GREATEST` needs SQL Server 2022. The second attribute shows how to handle a database that differs. An attribute with a [provider name](../general/databases.md) wins over the one without.

For table-valued functions, use `Sql.TableFunction` on a method that returns `ITable<T>`. The [command-line tool](../cli/index.md) generates methods for the functions and procedures of a database.

## An expression

In `Sql.Expression`, `{0}` is the first parameter, `{1}` the second:

[!include[](~/samples/custom-sql/expression.md)]

There is no attribute without a provider name here, so the method can't be used with other databases.

These properties work for functions too:

| Property | Says |
|---|---|
| `ServerSideOnly` | The method can't run in .NET. A query that would need that fails with an error |
| `PreferServerSide` | Translate the method even where .NET could calculate it |
| `IsPredicate` | The SQL is a condition, so `where` needs no `= 1` after it |
| `Precedence` | The precedence of the operator, which decides about parentheses around it |
| `InlineParameters` | Write the values into the SQL instead of using parameters |
| `IsAggregate` | The function is an aggregate |
| `CanBeNull`, `IsNullable` | Whether the result can be `NULL` |

`Sql.Extension` with a builder class can compose the SQL from the arguments. The `Sql.Ext` functions in the [source code](https://github.com/linq2db/linq2db/tree/master/Source/LinqToDB/Sql) are examples.

## A member translator

A translator gets the call and returns the SQL for it. This one makes `Regex.IsMatch` work with PostgreSQL:

[!code-csharp[](~/../samples/CSharp/Snippets/CustomSql.cs#translator)]

[!code-csharp[](~/../samples/CSharp/Snippets/CustomSql.cs#use-translator)]

Create the translator once and reuse it. With a new one for every context, no query is found in the cache.

`IMemberTranslator` is the public interface. The base class `MemberTranslatorBase`, which finds the method for a call, is in an `Internal` namespace, so it can change in any version.

## How values are written

The values of variables are sent as parameters, or as text where parameters aren't possible, as on ClickHouse. Constants in the query become text in the SQL, and so do the rows of a [`MultipleRows`](../sql/bulk-copy.md) bulk copy, unless `BulkCopyOptions.UseParameters` is set. `MappingSchema.SetValueToSqlConverter` sets the text for a type. To store a type in another form, use a [conversion](mapping.md#convert-values).
