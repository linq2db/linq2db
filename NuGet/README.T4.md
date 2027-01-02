# LINQ to DB

[![License](https://img.shields.io/github/license/linq2db/linq2db)](MIT-LICENSE.txt)

> **Licensing.** The MIT license this package declares covers LINQ to DB's own code. To run the T4
> templates the package also carries database client assemblies in its `tools` folder; those are
> third-party software and remain under their own terms, reproduced in the package's
> `THIRD-PARTY-NOTICES.txt`.

> Not using Visual Studio on Windows? The command-line tool [linq2db.cli](https://www.nuget.org/packages/linq2db.cli) generates a data model on any system.

This nuget package contains database scaffolding T4 templates to generate POCO classes from your database.

You can read about T4 templates options [here](https://linq2db.github.io/documentation/t4.html). Demonstration video could be found [here](https://linq2db.github.io/documentation/general/video.html).

## Important

This package includes only scaffolding functionality. Additionally you will need to reference:

1. main [linq2db](https://www.nuget.org/packages/linq2db) package
2. database provider nuget (see list of supported providers below) or assembly

### Supported database providers

There are no T4 templates for DuckDB and YDB. Visual Studio runs templates with .NET Framework, and the clients of these databases don't support it. Use the [command-line tool](https://linq2db.github.io/documentation/cli/index.html) for them.

- MS Access (.NET Core-only)
  - [System.Data.Odbc](https://www.nuget.org/packages/System.Data.Odbc) for ODBC Access provider
  - [System.Data.OleDb](https://www.nuget.org/packages/System.Data.OleDb) for OLE DB Access provider
- ClickHouse
  - [ClickHouse.Driver](https://www.nuget.org/packages/ClickHouse.Driver) for use with HTTP protocol (recommended provider)
  - [MySqlConnector](https://www.nuget.org/packages/MySqlConnector) for use with MySql protocol
  - [Octonica.ClickHouseClient](https://www.nuget.org/packages/Octonica.ClickHouseClient) for use with binary protocol (we wouldn't recommend it as it displays several times worse performance in our tests)
- DB2 LUW and Informix
  - [IBM.Data.DB.Provider](https://www.nuget.org/packages/IBM.Data.DB.Provider): .NET Framework provider
  - [IBM.Data.DB2.Core](https://www.nuget.org/packages/IBM.Data.DB2.Core): .NET Core Windows provider
  - [IBM.Data.DB2.Core-lnx](https://www.nuget.org/packages/IBM.Data.DB2.Core-lnx): .NET Core Linux provider
  - [IBM.Data.DB2.Core-osx](https://www.nuget.org/packages/IBM.Data.DB2.Core-osx): .NET Core MacOS provider
  - [Net5.IBM.Data.Db2](https://www.nuget.org/packages/Net5.IBM.Data.Db2): .NET 5+ Windows provider
  - [Net5.IBM.Data.Db2-lnx](https://www.nuget.org/packages/Net5.IBM.Data.Db2-lnx): .NET 5+ Linux provider
  - [Net5.IBM.Data.Db2-osx](https://www.nuget.org/packages/Net5.IBM.Data.Db2-osx): .NET 5+ MacOS provider
  - [Net.IBM.Data.Db2](https://www.nuget.org/packages/Net.IBM.Data.Db2): .NET 6+ Windows provider
  - [Net.IBM.Data.Db2-lnx](https://www.nuget.org/packages/Net.IBM.Data.Db2-lnx): .NET 6+ Linux provider
  - [Net.IBM.Data.Db2-osx](https://www.nuget.org/packages/Net.IBM.Data.Db2-osx): .NET 6+ MacOS provider
  - for `Informix` you can also use legacy ODS or SQLi `IBM.Data.Informix` providers, but we don't recommend it
- DB2 iSeries
  - [linq2db4iSeries](https://www.nuget.org/packages/linq2db4iSeries): Don't reference linq2db package explicitly. This package already references supported linq2db version
- Firebird
  - [FirebirdSql.Data.FirebirdClient](https://www.nuget.org/packages/FirebirdSql.Data.FirebirdClient)
- MySQL
  - [MySqlConnector](https://www.nuget.org/packages/MySqlConnector) (recommended)
  - [MySql.Data](https://www.nuget.org/packages/MySql.Data) (highly discouraged, low quality provider)
- MariaDB
  - [MySqlConnector](https://www.nuget.org/packages/MySqlConnector) (recommended)
- Oracle
  - [Oracle.ManagedDataAccess](https://www.nuget.org/packages/Oracle.ManagedDataAccess) (.NET Framework)
  - [Oracle.ManagedDataAccess.Core](https://www.nuget.org/packages/Oracle.ManagedDataAccess.Core) (.NET Core)
  - also native legacy ODP.NET provider supported, but not recommended
- PostgreSQL
  - [Npgsql](https://www.nuget.org/packages/Npgsql)
- SAP HANA 2
  - [System.Data.Odbc](https://www.nuget.org/packages/System.Data.Odbc) for ODBC provider
  - also native ADO.NET provider could be used (Windows-only)
- SQL Server Compact Edition
  - `System.Data.SqlServerCe` provider
- SQLite
  - [System.Data.SQLite.Core](https://www.nuget.org/packages/System.Data.SQLite.Core) (recommended as it use most recent SQLite engine and provides access to SQLite functions)
  - [Microsoft.Data.Sqlite](https://www.nuget.org/packages/Microsoft.Data.Sqlite)
- SQL Server
  - [Microsoft.Data.SqlClient](https://www.nuget.org/packages/Microsoft.Data.SqlClient) (recommended)
  - [System.Data.SqlClient](https://www.nuget.org/packages/System.Data.SqlClient) (legacy)
- SAP/Sybase ASE
  - [AdoNetCore.AseClient](https://www.nuget.org/packages/AdoNetCore.AseClient) (recommended)
  - `Sybase.AdoNet45.AseClient` native provider (not recommended, low quality provider)

## T4 templates or the command-line tool

Both generate a data model from a database, and both are supported.

- T4 templates suit you if you work in Visual Studio on Windows and want to regenerate the model by saving a file.
- The [command-line tool](https://linq2db.github.io/documentation/cli/index.html) runs on Windows, Linux and macOS without an IDE, supports DuckDB and YDB too, generates C# and F#, and gets the new features.

Visual Studio runs T4 templates with .NET Framework, as a 32-bit process up to Visual Studio 2019 and as a 64-bit process since Visual Studio 2022. Native clients (ODBC, OLE DB and some ADO.NET providers) must match it.
