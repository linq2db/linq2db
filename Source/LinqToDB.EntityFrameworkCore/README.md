# linq2db.EntityFrameworkCore<!-- omit in toc -->

`linq2db.EntityFrameworkCore` is an integration of `LINQ To DB` with existing EntityFrameworkCore projects. It was
inspired by [this issue](https://github.com/aspnet/EntityFrameworkCore/issues/11657) in EF.Core repository.

* [Unique features](#unique-features)
* [How to use](#how-to-use)
* [Why should I want to use it?](#why-should-i-want-to-use-it)
* [Current status](#current-status)
* [Known limitations](#known-limitations)
* [Help! It doesn't work](#help-it-doesnt-work)

## Unique features

* Fast eager loading (incomparable faster on massive `Include` query)
* Global query filters optimization
* Better SQL optimization
* [CTE support](https://linq2db.github.io/documentation/sql/cte.html)
* [MERGE support](https://linq2db.github.io/documentation/sql/merge/merge-api-description.html)
* Table hints
* [Analytic/Window functions support](https://linq2db.github.io/documentation/sql/window-functions-(analytic-functions).html)
* Fast [BulkCopy](https://linq2db.github.io/documentation/sql/bulk-copy.html) of millions records
* Native SQL operations for updating, deleting, inserting records via LINQ query
* Temporary tables support
* Cross database/linked server queries.
* Full-Text search extensions
* A lot of extensions to cover ANSI SQL

## How to use

In your code you need to initialize integration using following call:

```cs
LinqToDBForEFTools.Initialize();
```

After that you can just call DbContext and IQueryable extension methods, provided by `LINQ To DB`.

You can also register additional options like interceptors for LinqToDB during EF context registration, here is an
example:

```cs
var optionsBuilder = new DbContextOptionsBuilder<MyDbContext>();
optionsBuilder.UseOracle(connectionString);
optionsBuilder.UseLinqToDB(builder =>
{
    // add custom command interceptor
    builder.AddInterceptor(new MyCommandInterceptor());
    // add additional mappings
    builder.AddMappingSchema(myCustomMappings);
    // configure provider-specific options
    builder.AddCustomOptions(o => o.WithOptions<OracleOptions>(oo => oo with
    {
        AlternativeBulkCopy = AlternativeBulkCopy.InsertInto
    }));
});
```

### Configuring provider-specific options

`AddCustomOptions` receives an **empty** `DataOptions` instance. Connection string, connection and data provider are
not part of it: they are taken from the EF Core context later, when a `LINQ To DB` context is created for it. This
matters when you pick the method to configure a provider with:

* use `WithOptions<TOptions>` to change provider behavior (bulk copy mode, identifier quoting, and so on). It updates
  only the corresponding option record and leaves connection and provider detection to the EF Core integration - this
  is what you want in almost all cases:

  ```cs
  builder.AddCustomOptions(o => o.WithOptions<OracleOptions>(oo => oo with
  {
      AlternativeBulkCopy = AlternativeBulkCopy.InsertInto
  }));
  ```

* `UseSqlServer`, `UseOracle`, `UseMySql` and other `UseXxx` methods do more than that: they resolve a concrete
  `IDataProvider` instance and pin it on the options. A pinned provider takes precedence over the provider detected
  from the EF Core context, so use these methods only when you deliberately want to override that detection, e.g. to
  force a dialect:

  ```cs
  // force SQL Server 2022 dialect instead of detecting it from the server
  builder.AddCustomOptions(o => o.UseSqlServer(SqlServerVersion.v2022));
  ```

* `UseXxx` overloads that leave the dialect at `AutoDetect` - including short ones such as `UseOracle(optionSetter)` -
  need to connect to the server to read its version. There is no connection string on the options at this point, so
  such a call fails with `Connection string is not provided.`. Pass an explicit dialect version, or configure the
  options with `WithOptions<TOptions>` instead.

There are many extensions for CRUD Operations missing in vanilla EF ([watch our
video](https://www.youtube.com/watch?v=m--oX73EGeQ)):

```cs
// fast insert of big recordsets
ctx.BulkCopy(new BulkCopyOptions {...}, items);

// query for retrieving products that do not have duplicates by Name
var query =
    from p in ctx.Products
    from op in ctx.Products.LeftJoin(op => op.ProductID != p.ProductID && op.Name == p.Name)
    where Sql.ToNullable(op.ProductID) == null
    select p;

// insert these records into the same or another table
query.Insert(ctx.Products.ToLinqToDBTable(), s => new Product { Name = s.Name ... });

// update these records by changing name based on previous value
query.Update(prev => new Product { Name = "U_" + prev.Name ... });

// delete records that matched by query
query.Delete();
```

Some extensions require LINQ To DB `ITable<T>` interface, which could be acquired from  `DbSet<T>` using
`ToLinqToDBTable()` extension method.

For `ITable<T>` interface LINQ To DB provides several extensions that may be useful for complex databases and custom
queries:

```cs
table = table.TableName("NewTableName");     // change table name in query
table = table.DatabaseName("OtherDatabase"); // change database name, useful for cross database queries.
table = table.OwnerName("OtherOwner");       // change owner.

// inserting into other existing table Products2
query.Insert(ctx.Products.ToLinqToDBTable().TableName("Products2"), s => new Product { Name = s.Name ... });
```

It is not required to work directly with `LINQ To DB`'s `DataConnection` class but there are several ways to do that.
`LINQ To DB` will try to reuse your configuration and select appropriate data provider:

```cs
// using DbContext
using (var dc = ctx.CreateLinqToDBConnection())
{
   // linq queries using linq2db extensions
}

// using DbContextOptions
using (var dc = options.CreateLinqToDBConnection())
{
   // linq queries using linq2db extensions
}
```

You can use all `LINQ To DB` extension functions in your EF linq queries. Just ensure you have called `ToLinqToDB()`
function before materializing objects for synchronous methods.

Since EF Core have defined it's own asynchronous methods, we have to duplicate them to resolve naming collisions. Async
methods have the same name but with `LinqToDB` suffix. E.g. `ToListAsyncLinqToDB()`, `SumAsyncLinqToDB()`, etc. The same
methods are added when you need `EF Core` query processing but there is collision with `LINQ To DB` and they have
extensions with `EF` suffix - `ToListAsyncEF()`, `SumAsyncEF()`, etc.

```cs
using (var ctx = CreateAdventureWorksContext())
{
    var productsWithModelCount =
        from p in ctx.Products
        select new
        {
            // Window Function
            Count = Sql.Ext.Count().Over().PartitionBy(p.ProductModelID).ToValue(),
            Product = p
        };

    var neededRecords =
        from p in productsWithModelCount
        where p.Count.Between(2, 4) // LINQ To DB extension
        select new
        {
            p.Product.Name,
            p.Product.Color,
            p.Product.Size,
            // retrieving value from column dynamically
            PhotoFileName = Sql.Property<string>(p.Product, "ThumbnailPhotoFileName")
        };

    // ensure we have replaced EF context
    var items1 = neededRecords.ToLinqToDB().ToArray();       
    
    // async version
    var items2 = await neededRecords.ToLinqToDB().ToArrayAsync(); 
    
    // and simple bonus - how to generate SQL
    var command = neededRecords.ToLinqToDB().ToSqlQuery();
}
```

Also check [existing tests](https://github.com/linq2db/linq2db/blob/master/Tests/EntityFrameworkCore/Tests/ToolsTests.cs) in test project for some examples.

## Why should I want to use it?

There are many reasons. Some of them:

* You want to use advanced SQL functionality, not supported or poorly supported by EntityFrameworkCore like BulkCopy
  support, SQL MERGE operations, convenient DML (Insert/Delete/Update) operations and many-many-many other features LINQ
  To DB provides, but you need change tracking functionality that EntityFramework provides.
* You want to migrate to LINQ To DB, but need to do it step-by-step.
* Just because LINQ To DB is cool.

## Current status

Below is a list of providers, that should work right now:

* SQL Server
* MySQL (including Devart, Pomelo and Microting providers)
* PostgreSQL (Both npgsql and Devart providers)
* SQLite (including Devart provider)
* Firebird
* DB2 LUW
* Oracle
* SQL Server CE

## Known limitations

* No Lazy loading
* No way to work with in-memory database
* No TPT (table per type) support
* Multiple implicit many-to-many relationships between the same pair of entities are not supported (use an explicit join entity for at least one of them)

## Help! It doesn't work!

If you encounter any issue with this library, first check issues to see if it was already reported and if not, feel free to report new issue.
