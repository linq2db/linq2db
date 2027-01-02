# ASP.NET Core

This page adds Linq To DB to an ASP.NET Core application: the context comes from dependency injection, and the SQL goes to the application's log.

## Install

`linq2db.Extensions` adds the registration and the logging. The example uses SQLite:

```sh
dotnet new web -o Shop
cd Shop
dotnet add package linq2db.Extensions
dotnet add package Microsoft.Data.Sqlite
```

Add the connection string to `appsettings.json`:

```json
{
  "ConnectionStrings": {
    "Shop": "Data Source=shop.db"
  }
}
```

## Register the context

`ShopDb` is the context of the [sample model](../sample-model.md). Its constructor takes `DataOptions`. `Program.cs` needs the namespaces `LinqToDB`, `LinqToDB.Async`, `LinqToDB.Data`, `LinqToDB.Extensions.DependencyInjection` and `LinqToDB.Extensions.Logging`:

[!code-csharp[](~/../samples/CSharp/Snippets/AspNetCore.cs#program)]

Each request gets its own `ShopDb`, which is disposed when the request ends. For another lifetime, pass a `ServiceLifetime` to `AddLinqToDBContext`; the default is `Scoped`. `UseDefaultLogging` writes the SQL to the log with the level *Information*, under the category `LinqToDB.Data.DataConnection`.

For the example only, create a table:

[!code-csharp[](~/../samples/CSharp/Snippets/AspNetCore.cs#create)]

## Use it

[!code-csharp[](~/../samples/CSharp/Snippets/AspNetCore.cs#endpoints)]

In a controller, add `ShopDb` to the parameters of the constructor.

`PUT` changes one column with one command: it doesn't load the customer first.

## Several databases

Each context needs options of its own, so its constructor takes `DataOptions<T>`:

[!code-csharp[](~/../samples/CSharp/Snippets/AspNetCore.cs#context)]

Register each with `AddLinqToDBContext`. To inject an interface instead of the class, use `AddLinqToDBContext<IShopDb, ShopDb>`. The interface has to inherit `IDataContext`.

## Outside of a request

A hosted service has no request, so create a scope for each piece of work:

[!code-csharp[](~/../samples/CSharp/Snippets/AspNetCore.cs#service)]
