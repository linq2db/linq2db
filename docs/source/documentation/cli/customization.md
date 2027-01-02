---
title: Customize generated code
---

# Customize generated code

Options cover the common choices. For anything else, write a class with your own code, an *interceptor*, and `scaffold` calls it while it works. With an interceptor you can, for example:

- add an association that has no foreign key in the database;
- choose the .NET type of a database type or of one column;
- rename a class or a property, or add an attribute to it;
- mark a column as read-only.

## Two ways to supply the code

| | Assembly | T4 template |
| --- | --- | --- |
| Language | Any .NET language | C# |
| Editor | A normal project with full IDE support | A text file with limited IDE support |
| Build | You build it before you run the tool | The tool compiles it |
| Good for | Larger customizations, tests, several projects | A few lines |

Both contain one class that inherits from [`ScaffoldInterceptors`](xref:linq2db.Scaffold::LinqToDB.Scaffold.ScaffoldInterceptors), and both are passed with the same option:

```sh
dotnet linq2db scaffold -i scaffold.json --customize ShopScaffold.dll
dotnet linq2db scaffold -i scaffold.json --customize shop.tt
```

A file with the `.dll` extension is loaded as an assembly. Any other file is treated as a T4 template.

### Assembly

1. Create a class library for .NET 10, the framework that the tool runs on.
2. Reference the [`linq2db.Scaffold`](https://www.nuget.org/packages/linq2db.Scaffold) package of the same version as the tool.
3. Add one class that inherits from `ScaffoldInterceptors`. Its public constructor has no parameters or one [`ScaffoldOptions`](xref:linq2db.Scaffold::LinqToDB.Scaffold.ScaffoldOptions) parameter.
4. Build the project and pass the assembly with `--customize`.

If the tool can't find an assembly that yours references, let the build copy it to the output folder:

```xml
<PropertyGroup>
  <CopyLocalLockFileAssemblies>true</CopyLocalLockFileAssemblies>
</PropertyGroup>
```

### T4 template

1. Create the template: `dotnet linq2db template -o shop.tt`.
2. Edit the methods of the `Interceptors` class in it. It has every method you can override.
3. Pass the file with `--customize`.

The text of this template is the C# code of your interceptors: the tool runs the template and compiles the result. The template doesn't generate the model itself, and it isn't related to the [T4 templates](xref:scaffold-t4) that generate a model in Visual Studio.

## How the tool works

`scaffold` works in steps, and an interceptor can change the result of each one:

| Step | Methods | What you can change |
| --- | --- | --- |
| Read the schema | `GetTables`, `GetViews`, `GetForeignKeys`, `GetProcedures`, `GetTableFunctions`, `GetScalarFunctions`, `GetAggregateFunctions` | Remove, change or add objects, as if the database had them |
| Map types | `GetTypeMapping` | The .NET type and `DataType` of a database type |
| Build the model | `PreprocessEntity`, `PreprocessAssociation`, `PreprocessStoredProcedure`, `PreprocessTableFunction`, `PreprocessScalarFunction`, `PreprocessAggregateFunction` | Names, types, attributes, comments and mapping of the generated code |
| Write the code | `AfterSourceCodeGenerated` | Nothing; it receives the final names of everything |

A method for a kind of object is called only if [`--objects`](reference/scaffold.md#option-objects) includes that kind.

## Example

This class customizes the model of the shop database:

```cs
using System;
using System.Collections.Generic;
using System.Linq;

using LinqToDB.CodeModel;
using LinqToDB.DataModel;
using LinqToDB.Scaffold;
using LinqToDB.Schema;
using LinqToDB.SqlQuery;

namespace ShopScaffold
{
    public class ShopInterceptors : ScaffoldInterceptors
    {
        public ShopInterceptors(ScaffoldOptions options)
        {
            options.DataModel.ContextClassName = "ShopDb";
        }

        public override IEnumerable<Table> GetTables(IEnumerable<Table> tables)
        {
            // don't generate classes for backup copies of tables
            return tables.Where(t => !t.Name.Name.EndsWith("_backup", StringComparison.Ordinal));
        }

        public override IEnumerable<ForeignKey> GetForeignKeys(IEnumerable<ForeignKey> keys)
        {
            foreach (var key in keys)
                yield return key;

            // the database has no foreign key between Stock and Products, but the model should have the association
            yield return new ForeignKey(
                "FK_Stock_Products",
                Source  : new SqlObjectName("Stock",    Schema: "main"),
                Target  : new SqlObjectName("Products", Schema: "main"),
                Relation: [new ForeignKeyColumnMapping("ProductId", "Id")]);
        }

        public override TypeMapping? GetTypeMapping(DatabaseType databaseType, ITypeParser typeParser, TypeMapping? defaultMapping)
        {
            // use DateOnly for columns of the "date" database type
            if (string.Equals(databaseType.Name, "date", StringComparison.OrdinalIgnoreCase))
                return new TypeMapping(typeParser.Parse<DateOnly>(), LinqToDB.DataType.Date);

            return defaultMapping;
        }

        public override void PreprocessEntity(ITypeParser typeParser, EntityModel entityModel)
        {
            switch (entityModel.Metadata.Name?.Name)
            {
                case "Orders":
                {
                    // use an enum of the application for the Status column
                    var status = entityModel.Columns.Single(c => c.Metadata.Name == "Status");

                    status.Property.Type = typeParser.Parse("Shop.OrderStatus", valueType: true);

                    // the database sets the column, so exclude it from inserts and updates
                    var orderedOn = entityModel.Columns.Single(c => c.Metadata.Name == "OrderedOn");

                    orderedOn.Metadata.SkipOnInsert = true;
                    orderedOn.Metadata.SkipOnUpdate = true;
                    break;
                }

                case "Stock":
                    // change the name of the class; the table name in the mapping stays
                    entityModel.Class.Name = "StockLevel";

                    // don't generate the table property of the data context
                    entityModel.ContextProperty = null;
                    break;
            }
        }
    }
}
```

The changed columns of the generated `Order` class:

```cs
[Column("OrderedOn" , SkipOnInsert = true, SkipOnUpdate = true)] public DateTime    OrderedOn  { get; set; } // DATETIME
[Column("ShippedOn"                                            )] public DateOnly?   ShippedOn  { get; set; } // DATE
[Column("Status"                                               )] public OrderStatus Status     { get; set; } // INTEGER
```

### Change or add a table

The schema objects are records: copy one with `with` to change it, or create a new one. This `GetTables` leaves a column out of every table, and adds a table that the database doesn't have yet:

```cs
public override IEnumerable<Table> GetTables(IEnumerable<Table> tables)
{
    foreach (var table in tables)
        yield return table with { Columns = table.Columns.Where(c => c.Name != "InternalNote").ToList() };

    yield return new Table(
        Name       : new SqlObjectName("AuditLog", Schema: "main"),
        Description: null,
        Columns    :
        [
            new Column("Id"     , null, new DatabaseType("INTEGER", null, null, null), Nullable: false, Insertable: false, Updatable: false, Ordinal: 1),
            new Column("Message", null, new DatabaseType("TEXT"   , null, null, null), Nullable: true , Insertable: true , Updatable: true , Ordinal: 2),
        ],
        Identity   : new Identity("Id", null),
        PrimaryKey : new PrimaryKey("PK_AuditLog", ["Id"]));
}
```

The tool knows the .NET type of a database type only if something that it loads from the database has exactly the same type, with the same length, precision and scale. For any other type, return the mapping from `GetTypeMapping`. Otherwise the property gets the type `object`.

## Things to know

- **Rename in the model, not in the schema.** A table renamed in `GetTables` also gets the new name in its mapping, and queries then look for a table that doesn't exist. Change `Class.Name` or `Property.Name` in a `Preprocess…` method instead.
- **Write names the way the database reports them.** A foreign key whose table name doesn't match a loaded table is ignored without a message. The schema is a part of the name: SQLite reports `main`, SQL Server `dbo`.
- **Leave nullability to the tool.** Return the type without `?` from `GetTypeMapping`. The tool adds it for nullable columns. The method is called once for each database type.
- **Types can be named by a string.** `Parse("Shop.OrderStatus", valueType: true)` works for a type that your interceptor project doesn't reference. `Parse<T>()` is for types it does.
- **`defaultMapping` can be `null`.** The tool doesn't know the database type then, and uses `object` unless you return a mapping.

## API reference

- [`LinqToDB.Scaffold`](xref:linq2db.Scaffold::LinqToDB.Scaffold): interceptors and options
- [`LinqToDB.Schema`](xref:linq2db.Scaffold::LinqToDB.Schema): database objects for the `Get…` methods
- [`LinqToDB.DataModel`](xref:linq2db.Scaffold::LinqToDB.DataModel): models for the `Preprocess…` methods, such as [`EntityModel`](xref:linq2db.Scaffold::LinqToDB.DataModel.EntityModel) and [`AssociationModel`](xref:linq2db.Scaffold::LinqToDB.DataModel.AssociationModel)
- [`ITypeParser`](xref:linq2db.Scaffold::LinqToDB.CodeModel.ITypeParser): creates types for the generated code
