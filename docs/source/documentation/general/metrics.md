---
uid: Metrics
---

# Metrics

Linq To DB can report how long each of its steps takes: translating a query, creating the SQL, opening the connection, running the command. You can send this to [OpenTelemetry](https://opentelemetry.io/), or print a report.

## OpenTelemetry

Each step is an *activity*. Write a class that passes it on to `System.Diagnostics`:

[!code-csharp[](~/../samples/CSharp/Snippets/Metrics.cs#activity)]

Register it once, when the application starts:

[!code-csharp[](~/../samples/CSharp/Snippets/Metrics.cs#register)]

Then add its source to OpenTelemetry:

```cs
builder.Services.AddOpenTelemetry()
    .WithTracing(tracing => tracing
        .AddSource(LinqToDBActivity.SourceName)
        .AddConsoleExporter());
```

Activities that belong to the database have tags: the configuration, the provider, the server, the database and the text of the command. The text can contain values from your data. If they must not get into the logs, leave out the tag `CommandText`.

The factory is called for every step. To report only some of them, return `null` for the others:

[!code-csharp[](~/../samples/CSharp/Snippets/Metrics.cs#some)]

A complete program is in [Examples/Metrics/OpenTelemetry](https://github.com/linq2db/linq2db/tree/master/Examples/Metrics/OpenTelemetry).

## Reports

The package `linq2db.Tools` has two reports that need no other tool:

- `ActivityStatistics` counts the calls and adds up their time.
- `ActivityHierarchy` prints which step called which. Register it with `ActivityService.AddFactory(id => new ActivityHierarchy(id, Console.WriteLine))`.

[!code-csharp[](~/../samples/CSharp/Snippets/Metrics.cs#report)]

Some rows of the report:

```
+-------------------------------+------------------+-----------+------------------+---------+
| Name                          | Elapsed          | CallCount | TimePerCall      | Percent |
+-------------------------------+------------------+-----------+------------------+---------+
| IQueryProvider.Execute<T>     | 00:00:00.1279609 |         1 | 00:00:00.1279609 |  35.85% |
|   GetQuery                    | 00:00:00.0748878 |         1 | 00:00:00.0748878 |  20.98% |
|     BuildSql                  | 00:00:00.0383149 |         2 | 00:00:00.0191574 |  10.74% |
|       Connection Open         | 00:00:00.0041363 |         1 | 00:00:00.0041363 |   1.16% |
|       Command ExecuteReader   | 00:00:00.0003941 |         1 | 00:00:00.0003941 |   0.11% |
+-------------------------------+------------------+-----------+------------------+---------+
```

The program is in [Examples/Metrics/Tools](https://github.com/linq2db/linq2db/tree/master/Examples/Metrics/Tools).

## Reading rows

The time to turn rows into objects isn't reported, as measuring it for each row slows queries down. To turn it on, set `Configuration.TraceMaterializationActivity` to `true`.
