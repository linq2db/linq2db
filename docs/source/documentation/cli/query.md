---
title: Query a database
---

# Query a database from the command line

These commands run SQL or read the schema of a database and print the result as JSON or CSV. They work the same way for every database that Linq To DB supports, so scripts and AI agents don't need a separate client for each one.

| Command | Use it to |
| --- | --- |
| [`query`](reference/query.md) | Read data. Statements that change something are refused. |
| [`execute`](reference/execute.md) | Change data or the schema, when the configuration allows it. |
| [`schema`](reference/schema.md) | Get tables, views, columns, keys and relations. |

For AI agents that support MCP, use the [MCP server](mcp.md) instead. It has the same functions and the same configuration.

## Set up a connection

The connection can be given with every command. `--provider` takes a provider name of Linq To DB, such as `SqlServer`, `MySql`, `Oracle.Managed`, `ClickHouse.Driver` or `Access.LibRed`. Some of these names differ from the ones in `scaffold`:

```sh
dotnet linq2db query --provider SQLite --connection-string "Data Source=shop.db" --sql "SELECT Name, Price FROM Products"
```

It is easier to keep it in a file. [`config-init`](reference/config-init.md) creates one:

```sh
dotnet linq2db config-init --config db.json --provider PostgreSQL --connection-string-env SHOP_CONNECTION
```

```json
{
  "default": {
    "provider": "PostgreSQL",
    "connectionStringEnv": "SHOP_CONNECTION",
    "maxRows": 1000,
    "output": "json-table",
    "enableExecute": false
  }
}
```

After that, name only the file:

```sh
dotnet linq2db query --config db.json --sql "SELECT Name, Price FROM Products"
```

Without `--config`, `config-init` writes to `.agents/linq2db-query.json`. The other commands don't look for this file: pass it with `--config`.

> [!IMPORTANT]
> Don't write passwords into the file. Take the connection string from an environment variable, as above, or the user and password from a [credential store](credentials.md). If a password has to be in the file, exclude the file from source control.

In a connection string for these commands, write every brace twice, for example `Driver={{Microsoft Access Driver (*.mdb, *.accdb)}};Dbq=shop.accdb`. Single braces are for the user and password: `{0}` and `{1}`.

### Profiles

A file can hold several connections. Select one with `--profile`:

```sh
dotnet linq2db config-init --config db.json --profile test --provider PostgreSQL --connection-string-env SHOP_TEST_CONNECTION
dotnet linq2db query --config db.json --profile test --sql "SELECT COUNT(*) AS total FROM Orders"
```

- `default` is used when `--profile` isn't given.
- A named profile takes the values that it doesn't have from `default`.
- An option on the command line replaces the value of the profile.
- `config-init` stops when the profile exists. `--if-exists replace` replaces it. The file is written again as plain JSON, without your comments and formatting.

## Read data

`query` takes one statement, from `--sql` or from a file with `--sql-file`:

```sh
dotnet linq2db query --config db.json --output json --sql "SELECT Name, Price FROM Products ORDER BY Price"
```

```json
[{"Name":"SQL basics","Price":"25"},{"Name":"Go","Price":"35"},{"Name":"Chess","Price":"40"}]
```

| `--output` | Result |
| --- | --- |
| `json` | An array of objects. Column names have to be unique, so give duplicates an alias. The default when the profile sets nothing. |
| `json-table` | An object with column names and types, and rows as arrays. Allows duplicate names and says whether rows were cut off. |
| `csv` | Text for other programs. |

- All values are strings, formatted the same way on every computer. `NULL` is `null`.
- At most 1,000 rows are read. Change the limit with `--max-rows`; `0` removes it.
- `--output-file` writes the result to a file, and `--overwrite` allows it to replace one.
- `--command-timeout` limits the time of the statement. The time to connect is set in the connection string.

> [!WARNING]
> Don't open a CSV file with data from an unknown source in a spreadsheet program. Values that start with `=`, `+`, `-` or `@` can run as formulas there.

### What counts as read-only

Only a single `SELECT` or `WITH` statement is accepted. Everything else is refused before it reaches the database, `EXPLAIN` and `SHOW` included:

```console
> dotnet linq2db query --config db.json --sql "UPDATE Products SET Price = 1"
Query is not read-only: token 'UPDATE' is not allowed.
```

This check prevents mistakes, but it isn't a security boundary. For example, it can't see that a function in a `SELECT` changes data. Use a database account that can only read.

## Change data

`execute` runs one statement of any kind. It works only with a profile that has `enableExecute` set to `true`, and no command line option replaces that. Edit the file to turn it on for one profile:

```json
{
  "test": {
    "provider": "PostgreSQL",
    "connectionStringEnv": "SHOP_TEST_CONNECTION",
    "enableExecute": true
  }
}
```

```sh
dotnet linq2db execute --config db.json --profile test --output json-table --sql "UPDATE Products SET Price = Price * 1.1 WHERE CategoryId = 2"
```

With `json-table`, the result has the number of changed rows in `recordsAffected`, if the database returns it.

## Read the schema

`schema` prints JSON with tables, views, columns, primary keys and foreign keys. It doesn't read data and doesn't return procedures or functions.

For a large database, get the names first and then the details of the tables you need:

```sh
dotnet linq2db schema --config db.json --detail-level names
dotnet linq2db schema --config db.json --filter-table Orders,OrderItems
```

`--filter-schema`, `--filter-catalog` and `--filter-table` take several values, separated by commas or as repeated options. A table filter that starts with `regex:` is a regular expression, for example `--filter-table "regex:^Order"`.

## Databases with an external client

DB2, Informix, SQL Server Compact and the .NET client of SAP HANA need the path to the client in `--provider-location`, or in `providerLocation` of the profile. SAP HANA through ODBC needs only the installed driver. See [Database clients](index.md#database-clients).

## Run as another Windows user

`--impersonate` connects to the database as the Windows user whose name and password are configured for the profile. Use it for a server that accepts only Windows accounts. It works on Windows only. The folders of the tool and of the database client have to be readable by that user.
