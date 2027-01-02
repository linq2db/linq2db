---
uid: Mapping
---
# Mapping Configuration

A mapping tells Linq To DB which table a class stands for, and which column a property. It can come from attributes, from code, or from a source of your own. The [command-line tool](../cli/index.md) and the [T4 templates](../t4.md) write the classes with their attributes from an existing database.

## Without configuration

A class without any mapping works too:

- the table has the name of the class; an interface loses its leading `I`;
- every public property and field of a simple type is a column of the same name.

There is no primary key, no identity column and no association then. `Update(entity)` fails, and `Delete(entity)` compares every column to find the row. That is enough for a quick query or a temporary table, but map the classes you keep.

## Attributes

[!code-csharp[](~/../samples/CSharp/Snippets/Mapping.cs#attributes)]

> [!IMPORTANT]
> In a class with `[Table]`, only the members with `Column`, `PrimaryKey`, `Identity`, `NotNull` or `Nullable` are columns. Set `IsColumnAttributeRequired = false` to map the others by their name.

| Attribute | Says |
|---|---|
| `Table` | Name, schema, database and server of the table |
| `Column` | Name, type, length, precision and scale; whether inserts and updates skip it |
| `PrimaryKey` | The column is in the primary key; pass the order if there are several |
| `Identity` | The database assigns the value, so inserts skip the column |
| `NotNull`, `Nullable` | Whether the column can be `NULL`, if the type of the property doesn't tell |
| `NotColumn` | Not a column |
| `Association` | [Related rows](associations.md) |
| `MapValue` | The database value of an [enum member](using-mapvalue-attribute-to-control-mapping.md) |
| `ValueConverter` | How to convert the value of a `Column` |
| `SequenceName` | The sequence that makes the value of a `Column` |
| `InheritanceMapping` | Which class to create for which value of the discriminator column |

Nullable annotations of C# are not used by default. `Configuration.UseNullableTypesMetadata = true`, set when the application starts, makes them say which strings and [associations](associations.md) can be `NULL`.

## Fluent mapping

The same in code, for classes that shouldn't know about the database:

[!code-csharp[](~/../samples/CSharp/Snippets/Mapping.cs#fluent)]

Here, properties you don't mention are mapped by their name. If the class has attributes, the fluent mapping is applied on top of them.

`Build()` is easy to forget, and nothing works without it.

[!code-csharp[](~/../samples/CSharp/Snippets/Mapping.cs#use)]

> [!IMPORTANT]
> Create a `MappingSchema` once and reuse it. Mappings and translated queries are cached for each schema, so a new one for every context makes every query slow and fills the cache.

`UseMappingSchema` replaces the schema that was set before, `UseAdditionalMappingSchema` adds one.

## A mapping for one database

Each attribute has a `Configuration`, which is a [provider name](../general/databases.md). It is used for that database only, and wins there over the one without:

[!code-csharp[](~/../samples/CSharp/Snippets/Mapping.cs#configuration)]

In code, pass the name to `builder.Entity<Product>(ProviderName.SqlServer)`.

## Convert values

For one column:

[!code-csharp[](~/../samples/CSharp/Snippets/Mapping.cs#convert-column)]

For every column of a type, set the converters on the schema: one for reading, one that makes the parameter:

[!code-csharp[](~/../samples/CSharp/Snippets/Mapping.cs#convert-type)]

The conversion happens in .NET. In SQL there is only the stored value, so a query can compare the column with a value, but can't look inside it.

## Query filters

A filter is added to every query of the table, for example to hide deleted rows:

[!code-csharp[](~/../samples/CSharp/Snippets/Mapping.cs#filter)]

Give filters a name with `HasQueryFilter("name", …)` to have several and to turn off only one.

## Change all mappings at once

A naming rule needs no attribute on every class. `UseOnEntityDescriptorCreated` is called when the mapping of a class has been read:

[!code-csharp[](~/../samples/CSharp/Snippets/Mapping.cs#naming)]

The result is cached for the mapping schema in the whole application. Contexts with different rules need different mapping schemas.

## Use the mappings of another library

Linq To DB gets its attributes from a *metadata reader*, and you can add more readers to a schema. These exist already:

| Reader | Reads |
|---|---|
| `SystemComponentModelDataAnnotationsSchemaAttributeReader` | `Table`, only its name, and `Column` of `System.ComponentModel.DataAnnotations.Schema`. Members without `Column` aren't mapped |
| `SystemDataLinqAttributeReader` | The attributes of LINQ to SQL (.NET Framework) |
| `XmlAttributeReader` | An XML file or stream |

With Entity Framework Core, use the [linq2db.EntityFrameworkCore](https://github.com/linq2db/linq2db/tree/master/Source/LinqToDB.EntityFrameworkCore) package. It reads the mappings from the EF Core model.

For anything else, write a reader. It returns the Linq To DB attributes for a class and for each of its members. This one understands more of the standard .NET attributes than the reader above:

[!code-csharp[](~/../samples/CSharp/Snippets/Mapping.cs#reader)]

[!code-csharp[](~/../samples/CSharp/Snippets/Mapping.cs#use-reader)]

The text that `GetObjectID` returns identifies the mapping in the caches. If two instances of your reader can return different mappings, the text has to differ too.
