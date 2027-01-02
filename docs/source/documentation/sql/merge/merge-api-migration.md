---
uid: Merge-API-Migration
---
# Migrating from the Old Merge API

This page shows how to replace calls of the old merge methods with the [current API](merge-api.md).

## Breaking changes

For an empty source list, the old API returned 0 without a request to the database. The new one always sends the command, because:

- an error in the command shows up right away;
- the `BySource` operations make sense for an empty source too: they affect every row of the target.

## Code migration

The old API had four `Merge` methods, each for a table and for a `DataConnection`. The new one always starts from a table, so get it from the connection:

```cs
dataConnection.GetTable<TTable>()
```

Replace the parameters `tableName`, `databaseName` and `schemaName` with calls on the table:

```cs
db.GetTable<T>()
    .TableName(tableName)
    .DatabaseName(databaseName)
    .SchemaName(schemaName);
```

### Method 1

Parameters `tableName`, `databaseName` and `schemaName` omitted.

```cs
// Old API
int Merge<T>(this DataConnection dataConnection, IQueryable<T> source, Expression<Func<T,bool>> predicate);
int Merge<T>(this ITable<T> table, IQueryable<T> source, Expression<Func<T,bool>> predicate);

// New API
// You can (and should) remove .AsEnumerable() - it was added to copy old behavior
db.GetTable<T>()
    .Merge()
    .Using(source.Where(predicate).AsEnumerable())
    .OnTargetKey()
    .UpdateWhenMatched()
    .InsertWhenNotMatched()
    .DeleteWhenNotMatchedBySourceAnd(predicate)
    .Merge();
```

### Method 2

Parameters `tableName`, `databaseName` and `schemaName` omitted.

```cs
// Old API
int Merge<T>(this DataConnection dataConnection, Expression<Func<T,bool>> predicate, IEnumerable<T> source)
int Merge<T>(this ITable<T> table, Expression<Func<T,bool>> predicate, IEnumerable<T> source);

// New API
db.GetTable<T>()
    .Merge()
    .Using(source)
    .OnTargetKey()
    .UpdateWhenMatched()
    .InsertWhenNotMatched()
    .DeleteWhenNotMatchedBySourceAnd(predicate)
    .Merge();
```

### Method 3

Parameters `tableName`, `databaseName` and `schemaName` omitted.

```cs
// Old API
int Merge<T>(this DataConnection dataConnection, bool delete, IEnumerable<T> source);
int Merge<T>(this ITable<T> table, bool delete, IEnumerable<T> source);

// New API
// (delete = true)
db.GetTable<T>()
    .Merge()
    .Using(source)
    .OnTargetKey()
    .UpdateWhenMatched()
    .InsertWhenNotMatched()
    .DeleteWhenNotMatchedBySource()
    .Merge();
// (delete = false)
db.GetTable<T>()
    .Merge()
    .Using(source)
    .OnTargetKey()
    .UpdateWhenMatched()
    .InsertWhenNotMatched()
    .Merge();
```

### Method 4

Parameters `tableName`, `databaseName` and `schemaName` omitted.

```cs
// Old API
int Merge<T>(this DataConnection dataConnection, IEnumerable<T> source);
int Merge<T>(this ITable<T> table, IEnumerable<T> source);

// New API
db.GetTable<T>()
    .Merge()
    .Using(source)
    .OnTargetKey()
    .UpdateWhenMatched()
    .InsertWhenNotMatched()
    .Merge();
```
