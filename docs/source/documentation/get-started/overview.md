---
uid: overview
---

# Quick Start

Linq To DB turns LINQ queries into SQL. You write queries in C# or F#, the compiler checks them, and the database runs them. There is no change tracking: nothing is written to the database unless you say so.

## Install

Add `linq2db` and the ADO.NET provider of your database, here SQLite:

```sh
dotnet add package linq2db
dotnet add package Microsoft.Data.Sqlite
```

For the other databases, see [Databases and providers](../general/databases.md). `linq2db` supports .NET Framework 4.6.2 and later, and every version of .NET that supports .NET Standard 2.0.

## Describe the tables

A class for each table, and a context with a property for each of them:

[!code-csharp[](~/../samples/CSharp/Snippets/QuickStartProject.cs#model)]

You already have a database? [Generate these classes from it](full-dotnet/existing-db.md). For the other ways to describe tables, see [Mapping configuration](../how-to/mapping.md).

## Connect

[!code-csharp[](~/../samples/CSharp/Snippets/QuickStartProject.cs#connect)]

Always dispose the context. [Connections and options](../general/managing-data-connection.md) says why, and shows how to log the SQL.

## Queries

[!include[](~/samples/quick-start/query.md)]

The query runs when you read it:

[!code-csharp[](~/../samples/CSharp/Snippets/QuickStartProject.cs#read)]

The association `p.Category` became a join, and only the selected columns are read. Switch the example between code and SQL, and choose your database.

### Group

[!include[](~/samples/quick-start/group.md)]

### Build a query in parts

A query is an object. Add conditions to it before it runs:

[!include[](~/samples/quick-start/compose.md)]

The database gets one command with the conditions that you added.

## Changes

[!code-csharp[](~/../samples/CSharp/Snippets/QuickStartProject.cs#change)]

An update or a delete is one command, whatever the number of rows. It doesn't load them first.

## Next

| To | Read |
|---|---|
| Use it in a web application | [ASP.NET Core](asp-dotnet-core/index.md) |
| Use it with F# | [F#](fsharp.md) |
| Load related rows | [Associations](../how-to/associations.md), [Eager loading](../sql/eager-loading.md) |
| Write more kinds of queries | [Joins](../sql/join-operators.md), [Common table expressions](../sql/cte.md), [Window functions](../sql/window-functions-(analytic-functions).md) |
| Change data | [Insert, update, delete, upsert](../sql/changing-data.md), [Bulk copy](../sql/bulk-copy.md), [Merge](../sql/merge/merge-api.md) |
| Use it with Entity Framework Core | [linq2db.EntityFrameworkCore](https://github.com/linq2db/linq2db/blob/master/Source/LinqToDB.EntityFrameworkCore/README.md) |
