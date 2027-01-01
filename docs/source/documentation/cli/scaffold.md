---
title: Generate a data model
---

# Generate a data model from a database

`dotnet linq2db scaffold` connects to a database, reads its schema and writes the code of a data model: a data context class and a class for every table and view. This page covers the common cases. For every option, see the [`scaffold` reference](reference/scaffold.md).

The examples use a small shop database with the tables `Categories`, `Products`, `Customers`, `Orders`, `OrderItems` and `Stock`.

## First run

Only the database and a connection string are required:

```sh
dotnet linq2db scaffold -p SQLite -c "Data Source=shop.db" -o Data -n Shop.Data --context-name ShopDb
```

| Option | Meaning |
| --- | --- |
| [`-p`, `--provider`](reference/scaffold.md#option-provider) | Database |
| [`-c`, `--connection`](reference/scaffold.md#option-connection) | Connection string |
| [`-o`, `--output`](reference/scaffold.md#option-output) | Folder for the files; the current folder by default |
| [`-n`, `--namespace`](reference/scaffold.md#option-namespace) | Namespace of the generated code; `DataModel` by default |
| [`--context-name`](reference/scaffold.md#option-context-name) | Name of the data context class; made from the database name by default |

> [!TIP]
> Always set `--context-name` for SQLite. The database name is the path of the file there, and it makes a long class name.

The command writes one file per class. This is the class for the `Products` table, without the file header:

```cs
[Table("Products")]
public class Product
{
    [Column("Id"        , IsPrimaryKey = true , IsIdentity = true, SkipOnInsert = true, SkipOnUpdate = true)] public long?   Id         { get; set; } // INTEGER
    [Column("Name"      , CanBeNull    = false                                                             )] public string  Name       { get; set; } = null!; // NVARCHAR(100)
    [Column("Price"                                                                                        )] public decimal Price      { get; set; } // DECIMAL(10, 2)
    [Column("CategoryId"                                                                                   )] public long    CategoryId { get; set; } // INTEGER

    #region Associations
    /// <summary>
    /// FK_OrderItems_0 backreference
    /// </summary>
    [Association(ThisKey = nameof(Id), OtherKey = nameof(OrderItem.ProductId))]
    public IEnumerable<OrderItem> OrderItems { get; set; } = null!;

    /// <summary>
    /// FK_Products_0
    /// </summary>
    [Association(CanBeNull = false, ThisKey = nameof(CategoryId), OtherKey = nameof(Data.Category.Id))]
    public Category Category { get; set; } = null!;
    #endregion
}
```

The data context has a property for every table. `Find` / `FindAsync` extension methods on the table load a row by its primary key:

```cs
using var db = new ShopDb(new DataOptions<ShopDb>(new DataOptions().UseSQLite("Data Source=shop.db")));

var product = await db.Products.FindAsync(1);

var games = await db.Products
    .Where(p => p.Category.Name == "Games")
    .ToListAsync();
```

## Keep the options in a file

A file with the options can be kept in source control, so everyone generates the same model. Some options, such as names and regular expressions, are possible only there.

```json
{
  "general": {
    "provider": "SQLite",
    "output": "Data",
    "overwrite": true
  },
  "schema": {
    // leave out backup copies of tables
    "exclude-tables": [ { "regex": "_backup$" } ]
  },
  "dataModel": {
    "context-name": "ShopDb"
  },
  "code": {
    "namespace": "Shop.Data"
  }
}
```

```sh
dotnet linq2db scaffold -i scaffold.json -c "Data Source=shop.db"
```

- The reference shows the JSON property of every option. The file can contain comments and trailing commas.
- An option on the command line replaces the value from the file. Leave the connection string out of the file if it contains a password.
- In JSON a backslash is written twice: `"c:\\projects\\shop"`.

## Generate the model again

After a change of the database, run the same command again with [`--overwrite true`](reference/scaffold.md#option-overwrite). Without it, the command stops with an error at the first file that exists. It never deletes a file: remove the file of a dropped table yourself, or generate into an empty folder.

Don't edit the generated files, because your changes are lost with the next run. Put your code next to them:

- The data context is a `partial` class. It calls the `InitDataContext` partial method from every constructor.
- Entity classes are `partial` with [`--partial-entities true`](reference/scaffold.md#option-partial-entities).
- For changes to the generated code itself, write [interceptors](customization.md).

## Choose what is generated

| To | Use |
| --- | --- |
| Add stored procedures and functions, or skip views or foreign keys | [`--objects`](reference/scaffold.md#option-objects), for example `--objects table,view,foreign-key,stored-procedure` |
| Take only some tables or views, or leave some out | [`--include-tables`](reference/scaffold.md#option-include-tables), [`--exclude-tables`](reference/scaffold.md#option-exclude-tables), [`--include-views`](reference/scaffold.md#option-include-views), [`--exclude-views`](reference/scaffold.md#option-exclude-views) |
| Take only some schemas | [`--include-schemas`](reference/scaffold.md#option-include-schemas), [`--exclude-schemas`](reference/scaffold.md#option-exclude-schemas) |
| Use fluent mapping instead of attributes | [`--metadata`](reference/scaffold.md#option-metadata) |
| Write everything to one file | [`--single-file true`](reference/scaffold.md#option-single-file) |
| Turn off nullable reference types | [`--nrt false`](reference/scaffold.md#option-nrt) |
| Change a base class | [`--base-context`](reference/scaffold.md#option-base-context), [`--base-entity`](reference/scaffold.md#option-base-entity) |

> [!WARNING]
> The result columns of stored procedures are loaded only with [`--load-sproc-schema true`](reference/scaffold.md#option-load-sproc-schema). [`--template t4`](#move-from-t4-templates) turns it on, and adds procedures and functions to the objects. The tool then asks the database to describe the result of every procedure. Some databases run code of the procedure for that, so use a development copy of the database.

### Names

By default the tool turns names into Pascal case, makes class names singular and makes the names of table properties plural. Every kind of name has its own [naming option](reference/scaffold.md#naming-options) in the file. This one adds a suffix to the names of entity classes and keeps the other defaults:

```json
{
  "dataModel": {
    "entity-class-name": { "suffix": "Row" }
  }
}
```

## F\#

```sh
dotnet linq2db scaffold -p SQLite -c "Data Source=shop.db" -n Shop.Data --context-name ShopDb --target-language f#
```

The result is one `.fs` file with records:

```fsharp
[<Table("Products")>]
[<ReferenceEquality>]
type Product =
    {
        [<Column("Id", IsPrimaryKey = true, IsIdentity = true, SkipOnInsert = true, SkipOnUpdate = true)>] Id : int64 option // INTEGER
        [<Column("Name", CanBeNull = false)>] Name : string // NVARCHAR(100)
        [<Column("Price")>] Price : decimal // DECIMAL(10, 2)
        [<Column("CategoryId")>] CategoryId : int64 // INTEGER
        // associations follow
    }
```

- Reference the [`linq2db.FSharp`](https://www.nuget.org/packages/linq2db.FSharp) package and call `UseFSharp()` on the `DataOptions`. Records and `option` columns need it.
- A nullable column is an `option`. Pass one to a generated function wrapper as `row.Column.Value`; it translates to the column itself, `NULL` included.
- A record expression has to set every field, associations included. Start from the generated `Empty` value: `{ Product.Empty with Name = "Chess"; Price = 40m; CategoryId = 2L }`.
- With nullable reference types, which are on by default, the file needs F# 9 or later. Use `--nrt false` for an older compiler.
- The file is a `namespace rec`, so the order of types doesn't matter. An entity that is named like a framework type, for example `Task`, hides that type in code that opens the namespace.
- Options that make no sense in F#, such as partial classes, are marked "C# only" in the reference and are refused.

## Database notes

| Database | Note |
| --- | --- |
| Access | The OLE DB and ODBC drivers each return only a part of the schema. Pass a connection string for one with `--connection` and for the other with [`--additional-connection`](reference/scaffold.md#option-additional-connection). The `AccessLibRed` provider needs no driver and accepts only one connection. |
| DB2, Informix, SAP HANA, SQL Server Compact | The tool needs a client from you, see [Database clients](index.md#database-clients). |
| SQL Server | A procedure that ends with `RETURN` gets a parameter for that value with [`--mssql-enable-return-value-parameter true`](reference/scaffold.md#option-mssql-enable-return-value-parameter). |

## Move from T4 templates

[`--template t4`](reference/scaffold.md#option-template) changes the defaults of the tool to those of the [T4 templates](xref:scaffold-t4), so most of the generated names stay the same. Other options still apply on top. It generates C# only.

```sh
dotnet linq2db scaffold -p SQLServer -c "Server=.;Database=Shop;Integrated Security=true;TrustServerCertificate=true" -o Data --context-name ShopDB --template t4
```

Code from your template moves to an [interceptor class](customization.md). Compare the generated files with the old ones before you delete the template.
