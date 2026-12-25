using System;
using System.Collections.Generic;
using System.Linq;

using LinqToDB;
using LinqToDB.DataProvider.ClickHouse;
using LinqToDB.DataProvider.Firebird;
using LinqToDB.DataProvider.MySql;
using LinqToDB.DataProvider.Oracle;
using LinqToDB.DataProvider.PostgreSQL;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.DataProvider.SqlServer;

namespace DocsSamples.Generator
{
	/// <summary>
	/// A database the samples can name. The dialect version is fixed, never detected, so the SQL generated without
	/// a server is the SQL a server gets.
	/// </summary>
	/// <param name="Offline">Connection string for generation, which never opens a connection.</param>
	/// <param name="InProcess">The live run needs no server: it creates a database file.</param>
	sealed record Database(string Id, string Name, string Offline, bool InProcess, Func<DataOptions, string, DataOptions> Use)
	{
		public static readonly IReadOnlyList<Database> All =
		[
			new(Db.SqlServer,  "SQL Server", "Server=offline",       false, (o, cs) => o.UseSqlServer (cs, SqlServerVersion.v2022, SqlServerProvider.MicrosoftDataSqlClient)),
			new(Db.PostgreSQL, "PostgreSQL", "Host=offline",         false, (o, cs) => o.UsePostgreSQL(cs, PostgreSQLVersion.v15)),
			new(Db.MySql,      "MySQL",      "Server=offline",       false, (o, cs) => o.UseMySql     (cs, MySqlVersion.MySql80, MySqlProvider.MySqlConnector)),
			new(Db.Oracle,     "Oracle",     "Data Source=offline",  false, (o, cs) => o.UseOracle    (cs, OracleVersion.v12, OracleProvider.Managed)),
			new(Db.SQLite,     "SQLite",     "Data Source=:memory:", true,  (o, cs) => o.UseSQLite    (cs, SQLiteProvider.Microsoft)),
			new(Db.ClickHouse, "ClickHouse", "Host=offline",         false, (o, cs) => o.UseClickHouse(cs, ClickHouseProvider.ClickHouseDriver)),
			new(Db.DuckDB,     "DuckDB",     "Data Source=:memory:", true,  (o, cs) => o.UseDuckDB    (cs)),
			new(Db.Firebird,   "Firebird",   "Database=offline",     false, (o, cs) => o.UseFirebird  (cs, FirebirdVersion.v5)),
		];

		public static Database? Find(string id) => All.FirstOrDefault(d => d.Id == id);
	}
}
