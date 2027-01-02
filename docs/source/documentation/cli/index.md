---
uid: cli
title: Command-line tool
---

# Linq To DB command-line tool

`linq2db.cli` is a [.NET tool](https://learn.microsoft.com/dotnet/core/tools/global-tools) for work with databases from the command line. It has two parts:

- **Generate a data model.** [`scaffold`](scaffold.md) reads the schema of an existing database and writes a data context and mapped classes in C# or F#. [Your own code](customization.md) can change what it generates.
- **Query a database.** [`query`, `execute` and `schema`](query.md) run SQL and return JSON or CSV. The [MCP server](mcp.md) offers the same to AI agents. Passwords stay in a [credential store](credentials.md).

| Command | What it does |
| --- | --- |
| [`scaffold`](reference/scaffold.md) | Generates a data model from a database |
| [`template`](reference/template.md) | Creates a T4 template for customization of the generated model |
| [`query`](reference/query.md) | Runs one read-only SQL statement |
| [`execute`](reference/execute.md) | Runs one SQL statement that can change data, when the configuration allows it |
| [`schema`](reference/schema.md) | Returns tables, views, columns and keys as JSON |
| [`config-init`](reference/config-init.md) | Creates or updates a configuration file with connection profiles |
| [`credentials`](reference/credentials.md) | Manages user names and passwords in a credential store |
| [`mcp`](reference/mcp.md) | Runs an MCP server for AI agents |
| [`skill`](reference/skill.md) | Prints usage instructions for AI agents |

`dotnet linq2db help` lists the commands, and `dotnet linq2db help <command>` prints the options of one command. The same options are on the reference pages of this site.

## Install

The tool needs the .NET 10 SDK or later to install and .NET 10 or later to run. This is a requirement of the tool only: the generated code works with every framework that Linq To DB supports.

```sh
dotnet tool install -g linq2db.cli
```

Update an installed tool:

```sh
dotnet tool update -g linq2db.cli
```

To give everyone who works on a repository the same version, install it as a [local tool](https://learn.microsoft.com/dotnet/core/tools/local-tools-how-to-use) instead:

```sh
dotnet new tool-manifest
dotnet tool install linq2db.cli
```

## 32-bit and 64-bit on Windows

`dotnet tool install` picks the variant that matches your SDK, usually x64. You need another one only when a database driver requires it:

| Driver | Variant of the tool |
| --- | --- |
| Access through `Microsoft.Jet.OLEDB` | Always x86 |
| Access through `Microsoft.ACE.OLEDB` | Same as the installed Office or Access engine |
| SQL Server Compact | Same as the installed runtime |
| SAP HANA | Same as the installed client |

```sh
dotnet tool install -g linq2db.cli --arch x86
```

Only one variant can be installed globally. To switch, run `dotnet tool update -g linq2db.cli --arch x64`. To keep both, install each one into its own folder:

```sh
dotnet tool install linq2db.cli --tool-path C:\tools\linq2db-x64 --arch x64
dotnet tool install linq2db.cli --tool-path C:\tools\linq2db-x86 --arch x86
```

## Database clients

The tool contains the clients of most databases. These need something from you:

| Database | What to do |
| --- | --- |
| DB2, Informix | Download the IBM client package for your system: [`Net.IBM.Data.Db2`](https://www.nuget.org/packages/Net.IBM.Data.Db2) on Windows, [`Net.IBM.Data.Db2-lnx`](https://www.nuget.org/packages/Net.IBM.Data.Db2-lnx) on Linux, [`Net.IBM.Data.Db2-osx`](https://www.nuget.org/packages/Net.IBM.Data.Db2-osx) on macOS. Pass the path to `IBM.Data.Db2.dll` with `--provider-location`. For Informix in `query`, `execute`, `schema` and `mcp`, use the provider name `Informix.DB2`. The name `Informix` doesn't work with this package. |
| SAP HANA | Install the SAP HANA client. The tool uses its .NET client on Windows only. On Linux and macOS, use an ODBC connection string with the driver name `HDBODBC`. Its provider name in `query`, `execute`, `schema` and `mcp` is `SapHana.Odbc`. `scaffold` finds the .NET client in its default folder; otherwise pass the path to the `Sap.Data.Hana` assembly with `--provider-location`. |
| SQL Server Compact | Windows only. Install the runtime. `scaffold` finds it in its default folder; otherwise pass the path to `System.Data.SqlServerCe.dll` with `--provider-location`. |
| Access | Install the OLE DB or ODBC driver (Windows only), or use the LibRed provider, which needs no driver: `AccessLibRed` in `scaffold`, `Access.LibRed` in the other commands. |

### DB2 and Informix: "no error information available"

On Windows, connections to DB2 and Informix can fail with `ERROR - no error information available` and no other detail. This happens when the *Use Unicode UTF-8 for worldwide language support* setting is on: IBM's client can't map the UTF-8 code page of Windows to one of its own. Set this environment variable for your user or for the machine, and restart the programs that need it:

```sh
DB2CODEPAGE=1208
```

IBM's own test tool, in the `clidriver\bin` folder of the client, confirms the cause. It reports `Failed to alloc env handle` without the variable and `[SUCCESS]` with it:

```sh
db2cli.exe validate -connect -connstring "DATABASE=shop;HOSTNAME=localhost;PORT=50000;UID=user;PWD=password;"
```

## CLI or T4 templates

Both generate a data model from a database, and both are supported.

| | CLI tool | [T4 templates](xref:scaffold-t4) |
| --- | --- | --- |
| Runs on | Windows, Linux, macOS | Visual Studio on Windows |
| Databases | All with a built-in provider | The same except DuckDB and YDB; Access without the LibRed provider |
| Output | C# or F#, several files or one | C#, one file; several with the [`MultipleFiles.ttinclude`](xref:scaffold-t4) template |
| Runs when | You or your build script start it | You save the template in Visual Studio |
| Customization | A .NET assembly or a T4 template with interceptors | Code in the template itself |
| Mapping | Attributes, fluent mapping or none | Attributes |

For a new project we recommend the CLI tool: it doesn't depend on an IDE, and new features are added there. To move from T4 templates with few changes in the generated code, start with [`--template t4`](scaffold.md#move-from-t4-templates).
