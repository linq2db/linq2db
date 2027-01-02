# An Existing Database

Linq To DB can write the classes for the tables of a database that you already have. There are two tools:

| | [Command-line tool](../../cli/index.md) | [T4 templates](../../t4.md) |
|---|---|---|
| Runs | Everywhere, also in a build | In Visual Studio on Windows, when you save the template |
| Languages | C#, F# | C# |
| Databases | All with a built-in provider | The same except DuckDB and YDB; Access without the LibRed provider |
| Changes to the result | Options, or a class with interceptors | Code in the template |

Use the command-line tool, unless you work in Visual Studio and want to change the result with code in a template. [CLI or T4 templates](../../cli/index.md#cli-or-t4-templates) has the details.

## With the command-line tool

The tool needs the .NET 10 SDK or later; your project can use any framework. Install it in your project's folder:

```sh
dotnet new tool-manifest
dotnet tool install linq2db.cli
```

Generate the model:

```sh
dotnet linq2db scaffold -p SQLServer -c "Server=.;Database=Shop;Integrated Security=true;TrustServerCertificate=true" -o Data -n Shop.Data --context-name ShopDb
```

`Data` now has a class for each table and view, and the context `ShopDb`. Add the packages, and use it:

```sh
dotnet add package linq2db
dotnet add package Microsoft.Data.SqlClient
```

```cs
using LinqToDB;
using LinqToDB.Async;

using Shop.Data;

var options = new DataOptions<ShopDb>(new DataOptions().UseSqlServer(connectionString));

await using var db = new ShopDb(options);

var products = await db.Products
    .Where(p => p.Category.Name == "Games")
    .ToListAsync();
```

The foreign keys became [associations](../../how-to/associations.md) such as `p.Category`.

After a change of the database, run the same command again with `--overwrite true`. Don't edit the generated files. [Generate a data model](../../cli/scaffold.md) shows how to choose tables, change names and keep the options in a file.

## With a T4 template

1. Install `linq2db`, the ADO.NET provider, and the package with the templates for your database, such as `linq2db.SqlServer`.
2. Create a `.tt` file with the content of `LinqToDB.Templates\CopyMe.SqlServer.tt.txt`.
3. Set the server and the database in it, and save it.

[T4 templates](../../t4.md) describes the options.
