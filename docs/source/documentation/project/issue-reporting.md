---
uid: newissue
---

# Report an Issue

Open an [issue on GitHub](https://github.com/linq2db/linq2db/issues/new/choose), and tell us:

- the versions of Linq To DB, the database and its ADO.NET provider;
- what you expected, and what happened instead: the error with its stack trace, or the wrong result;
- the code of the query and of its classes, as small as possible;
- the generated SQL, if there is any. [See the SQL](../general/managing-data-connection.md#see-the-sql) shows how to get it.

For a question, use the [discussions](https://github.com/linq2db/linq2db/discussions). Report a security problem [privately](https://github.com/linq2db/linq2db/security).

The best report is a pull request with a test that fails. Use the classes of the project [Tests/Model](https://github.com/linq2db/linq2db/tree/master/Tests/Model) in it, and read [how to contribute](xref:contrib).

## Generate a test from a query

For a query that Linq To DB can't translate, it can write the small example itself:

[!code-csharp[](~/../samples/CSharp/Snippets/Connections.cs#generate-test)]

Before the exception is thrown, the query and its classes are written to the file `ExpressionTest.0.cs`. It is in the folder `linq2db` of the folder for temporary files, on Windows `%TEMP%\linq2db`. Attach it to the issue. A query that runs, but returns wrong rows, writes no file. Check first that it contains nothing secret, as it has the values that the query uses.
