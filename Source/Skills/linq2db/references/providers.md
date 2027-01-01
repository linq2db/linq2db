# Providers and connection strings

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if you choose a database provider, its ADO.NET
package, a SQL dialect version, or set up the connection string.

- `linq2db` contains every provider but no ADO.NET driver. Add the driver yourself: `Microsoft.Data.SqlClient`
  (or `System.Data.SqlClient`), `Npgsql`, `MySqlConnector` (or `MySql.Data`), `Oracle.ManagedDataAccess.Core`,
  `Microsoft.Data.Sqlite` (or `System.Data.SQLite`), `FirebirdSql.Data.FirebirdClient`, `ClickHouse.Driver` /
  `Octonica.ClickHouseClient`, `DuckDB.NET.Data.Full`, `Ydb.Sdk`, ... The `linq2db.<Database>` packages
  (`linq2db.SqlServer`, ...) are T4 scaffolding templates, not providers.
- `UseSqlServer(cs)`, `UsePostgreSQL(cs)`, `UseMySql(cs)`, `UseOracle(cs)`, `UseSQLite(cs)`, `UseFirebird(cs)`,
  `UseClickHouse(cs)`, `UseDB2(cs)`, `UseInformix(cs)`, `UseSapHana(cs)`, `UseAse(cs)` (Sybase), `UseAccess(cs)`,
  `UseSqlCe(cs)`, `UseDuckDB(cs)`, `UseYdb(cs)`; or `UseConnectionString(ProviderName.X, cs)`.
- Their optional arguments pick the dialect (`SqlServerVersion`, `PostgreSQLVersion`, `MySqlVersion`,
  `OracleVersion`, ...) and the driver (`SqlServerProvider`, `SQLiteProvider`, `MySqlProvider`, ...). With the
  default `AutoDetect` version, linq2db opens a connection to read the server version the first time; pass the
  version to skip that and to get the right SQL when the server is not reachable at startup.
- Per-provider options: `UseSqlServer(cs, o => o with { ... })` takes `SqlServerOptions` (bulk copy type and
  more), and so on for each provider.
- MySQL and MariaDB share `UseMySql`; `MySqlVersion.MariaDB10` selects the MariaDB dialect.
- Named configurations (`new DataConnection("Name")`, `UseConfiguration("Name")`) need registered connection
  strings: `DataConnection.AddOrSetConfiguration("Name", cs, ProviderName.SqlServer)`, or on .NET Framework 4.7+ `<connectionStrings>` in
  app.config with `providerName`. On .NET (Core) and .NET Framework 4.6.2 app.config is read only through
  `linq2db.Compat` ([compat.md](compat.md)).

```csharp
var options = new DataOptions().UsePostgreSQL(
    builder.Configuration.GetConnectionString("Main")!,
    PostgreSQLVersion.v15);
```

Wrong: referencing only `linq2db` and expecting it to connect, or adding `linq2db.PostgreSQL` as the provider package.
