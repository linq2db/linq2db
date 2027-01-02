---
uid: databases
---

# Databases and Providers

To connect to a database, install the package of its ADO.NET provider beside `linq2db`, and call the `Use…` method of the database:

[!code-csharp[](~/../samples/CSharp/Snippets/Connections.cs#options)]

| Database | Method | Package | Notes |
|---|---|---|---|
| ClickHouse | `UseClickHouse` | `ClickHouse.Driver`, `Octonica.ClickHouseClient` or `MySqlConnector` | |
| DB2 | `UseDB2` | `Net.IBM.Data.Db2`, `Net.IBM.Data.Db2-lnx` or `Net.IBM.Data.Db2-osx` | LUW and z/OS. For .NET Framework, `IBM.Data.DB.Provider` |
| DuckDB | `UseDuckDB` | `DuckDB.NET.Data.Full` | |
| Firebird | `UseFirebird` | `FirebirdSql.Data.FirebirdClient` | 2.5 and later |
| Informix | `UseInformix` | The packages of DB2, or `IBM.Data.Informix` from the client SDK | |
| Microsoft Access | `UseAccess` | `System.Data.OleDb`, `System.Data.Odbc` or `LibRed.Ado` | `LibRed.Ado` needs no driver and no Windows, but .NET 10 or later. Choose it with `AccessProvider.LibRed` |
| MySQL, MariaDB | `UseMySql` | `MySqlConnector` or `MySql.Data` | MySQL 5.7, MariaDB 10 and later |
| Oracle | `UseOracle` | `Oracle.ManagedDataAccess.Core` or `Devart.Data.Oracle`; for .NET Framework also `Oracle.ManagedDataAccess` | 11g and later |
| PostgreSQL | `UsePostgreSQL` | `Npgsql` | 9.2 and later |
| SAP HANA | `UseSapHana` | The client of SAP for your framework, such as `Sap.Data.Hana.Net.v10.0`, or `System.Data.Odbc` | |
| SQL Server, Azure SQL | `UseSqlServer` | `Microsoft.Data.SqlClient` or `System.Data.SqlClient` | 2005 and later |
| SQL Server Compact | `UseSqlCe` | `Microsoft.SqlServer.Compact` for .NET Framework, or `System.Data.SqlServerCe` from the product | Windows |
| SQLite | `UseSQLite` | `Microsoft.Data.Sqlite` or `System.Data.SQLite` | |
| Sybase (SAP) ASE | `UseAse` | `AdoNetCore.AseClient`, or the provider of SAP | |
| YDB | `UseYdb` | `Ydb.Sdk` | |

[DB2 for i](https://github.com/LinqToDB4iSeries/Linq2DB4iSeries) (iSeries, AS/400) has a provider of its own in another repository. If your database isn't here, see [this issue](https://github.com/linq2db/linq2db/issues/1014).

## Version and provider

The SQL depends on the version of the database. By default, Linq To DB asks the server: it opens a connection the first time a connection string is used. It also finds out which of the ADO.NET providers your application has, except for `LibRed.Ado`.

You can set both. This saves the first connection, and is needed when no server is available, for example to [generate SQL](managing-data-connection.md#see-the-sql) in a test:

[!code-csharp[](~/../samples/CSharp/Snippets/Connections.cs#version)]

Choose the newest version that isn't newer than your server. For SQL Server, the compatibility level of the database counts: with level 130 it is `v2016`, whatever the version of the server. The same call takes the options of the database, such as its default type of [bulk copy](../sql/bulk-copy.md).

## Provider names

Each combination has a name. [Mapping attributes](../how-to/mapping.md) take it as `Configuration`, and so do [custom functions](../how-to/teach-linq2db-convert-custom-net-code-to-sql.md). A name also covers the names under it: a mapping for `SqlServer` is used for `SqlServer.2022` too, and one for `MySql` also for MariaDB. `Oracle.Managed` doesn't cover `Oracle.11.Managed`. The constants are in [`ProviderName`](xref:linq2db::LinqToDB.ProviderName).

| Database | Names |
|---|---|
| ClickHouse | `ClickHouse`, `ClickHouse.Driver`, `ClickHouse.Octonica`, `ClickHouse.MySql` |
| DB2 | `DB2`, `DB2.LUW`, `DB2.z/OS` |
| DuckDB | `DuckDB` |
| Firebird | `Firebird`, `Firebird.2.5`, `Firebird.3`, `Firebird.4`, `Firebird.5` |
| Informix | `Informix`, `Informix.DB2` |
| Microsoft Access | `Access`, `Access.Jet.OleDb`, `Access.Jet.Odbc`, `Access.Ace.OleDb`, `Access.Ace.Odbc`, `Access.LibRed` |
| MySQL | `MySql`, `MySql.5.7`, `MySql.8.0`; with `.MySql.Data` or `.MySqlConnector` after the version, for one provider |
| MariaDB | `MariaDB.10`, `MariaDB.10.MySql.Data`, `MariaDB.10.MySqlConnector` |
| Oracle | `Oracle`, `Oracle.Managed`, `Oracle.Native`, `Oracle.Devart`, `Oracle.11.Managed`, `Oracle.11.Native`, `Oracle.11.Devart` |
| PostgreSQL | `PostgreSQL`, `PostgreSQL.9.2`, `PostgreSQL.9.3`, `PostgreSQL.9.5`, `PostgreSQL.11`, `PostgreSQL.12`, `PostgreSQL.13`, `PostgreSQL.15`, `PostgreSQL.18`, `PostgreSQL.19` |
| SAP HANA | `SapHana`, `SapHana.Native`, `SapHana.Odbc` |
| SQL Server | `SqlServer`, `SqlServer.2005`, `SqlServer.2008`, `SqlServer.2012`, `SqlServer.2014`, `SqlServer.2016`, `SqlServer.2017`, `SqlServer.2019`, `SqlServer.2022`, `SqlServer.2025` |
| SQL Server Compact | `SqlCe` |
| SQLite | `SQLite`, `SQLite.Classic` (`System.Data.SQLite`), `SQLite.MS` (`Microsoft.Data.Sqlite`) |
| Sybase ASE | `Sybase`, `Sybase.Managed` (`AdoNetCore.AseClient`) |
| YDB | `YDB` |
