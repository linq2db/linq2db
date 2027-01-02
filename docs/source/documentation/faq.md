# FAQ

## Which `ConfigureAwait` does Linq To DB use?

All its own tasks are awaited with `ConfigureAwait(false)`. The setting `Configuration.ContinueOnCapturedContext` has no effect any more.

## How do I set an access token or an encryption key?

Use the option that is called before or after a connection opens. It is also used for the connection that finds out the version of the server.

A token for SQL Server:

```cs
var options = new DataOptions()
    .UseSqlServer(connectionString)
    .UseBeforeConnectionOpened(connection =>
        ((SqlConnection)connection).AccessToken = token);
```

For SQLite with an encrypted file, set `Password` in the connection string of `Microsoft.Data.Sqlite`. This needs a build of SQLite with encryption. `UseAfterConnectionOpened` can run other commands, such as `PRAGMA`: see [Prepare the connection](general/managing-data-connection.md#prepare-the-connection).

## Why do I get "IDataContext is disposed"?

The query ran after its context was disposed. Usually `ToList` or `await` is missing. See [Dispose the context](general/managing-data-connection.md#dispose-the-context).

## How do I see the SQL?

See [See the SQL](general/managing-data-connection.md#see-the-sql).

## Do I need mapping attributes?

No. Without them:

- The names of the tables and columns are those of the class and its properties. `db.GetTable<Product>().TableName("Products")` sets the table in a query.
- There is no primary key, so `Update(product)` and `InsertOrReplace(product)` fail, and `Delete(product)` compares every column to find the row.
- Columns of reference types, such as `string`, can be `NULL`. To read the annotations of nullable reference types instead, set `Configuration.UseNullableTypesMetadata` to `true` when the application starts.
- There are no associations.

[Mapping configuration](how-to/mapping.md) shows attributes and mapping in code.

## How do I map a column that the database calculates?

Leave it out of inserts and updates:

[!code-csharp[](~/../samples/CSharp/Snippets/Mapping.cs#calculated)]

For a value that a query calculates, use [`ExpressionMethod`](how-to/expression-method.md).

## Why does my left join return no rows without a match?

A condition on the joined table in `where` removes them, as in SQL. Put it into the condition of the join, see [Joins](sql/join-operators.md).

## How can I use SQL Server spatial types

The types come from one of these packages:

- [`Microsoft.SqlServer.Types`](https://www.nuget.org/packages/Microsoft.SqlServer.Types) from Microsoft, for .NET Framework, and in current versions also for .NET. Its native library for `geometry` and `geography` exists for Windows only
- [`dotMorten.Microsoft.SqlServer.Types`](https://www.nuget.org/packages/dotMorten.Microsoft.SqlServer.Types) from [Morten Nielsen](https://github.com/dotMorten), for .NET on every system. Versions 1.x work with `System.Data.SqlClient`, versions 2.x with `Microsoft.Data.SqlClient`

Linq To DB finds the types itself. If it doesn't, register their assembly:

```cs
SqlServerTools.ResolveSqlTypes(typeof(SqlGeography).Assembly);
```

The usual problem is this error in a query: `Can't create '<DB_NAME>.sys.<SPATIAL_TYPE_NAME>' type or '' specific type for <COLUMN_NAME>.`

It means that SqlClient asks for another version of the assembly `Microsoft.SqlServer.Types` than the one in your project.

### How to fix it

In .NET Framework, add a binding redirect to the configuration file. `newVersion` is the version you have:

```xml
<runtime>
    <assemblyBinding xmlns="urn:schemas-microsoft-com:asm.v1">
    <dependentAssembly>
        <assemblyIdentity name="Microsoft.SqlServer.Types" publicKeyToken="89845dcd8080cc91" culture="neutral"/>
        <bindingRedirect oldVersion="0.0.0.0-14.0.0.0" newVersion="14.0.0.0" />
    </dependentAssembly>
    </assemblyBinding>
</runtime>
```

.NET has no binding redirects. Resolve the assembly in code instead:

```cs
// subscribe to assembly load request event somewhere in your init code
AssemblyLoadContext.Default.Resolving += OnAssemblyResolve;

Assembly OnAssemblyResolve(AssemblyLoadContext assemblyLoadContext, AssemblyName assemblyName)
{
    try
    {
        // you need to unsubscribe here to avoid StackOverflowException,
        // as LoadFromAssemblyName will go in recursion here otherwise
        AssemblyLoadContext.Default.Resolving -= OnAssemblyResolve;
        // return resolved assembly for cases when it can be resolved
        return assemblyLoadContext.LoadFromAssemblyName(assemblyName);
    }
    catch
    {
        // on failure - check if it failed to load our types assembly
        // and explicitly return it
        if (assemblyName.Name == "Microsoft.SqlServer.Types")
          return typeof(SqlGeography).Assembly;
        // if it failed to load some other assembly - just pass exception as-is
        throw;
    }
    finally
    {
        // don't forget to restore our load handler
        AssemblyLoadContext.Default.Resolving += OnAssemblyResolve;
    }
}
```
