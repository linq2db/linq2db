# Scaffolding a data model (linq2db.cli, T4)

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if you generate entity classes and a context from
an existing database, or need to inspect or query a database from an agent.

- Tool `linq2db.cli` (.NET 10 SDK or later): `dotnet tool install -g linq2db.cli`, then
  `dotnet linq2db scaffold -p <provider> -c "<connection string>" -o <folder>`. Useful options: `-n` namespace,
  `--nrt` nullable reference types, `--single-file`, `--include-tables`, `--target-language f#`, `-i options.json`
  to keep the options in a file, `--customize` with a template from `dotnet linq2db template` to change the output.
- The generated context is a partial class derived from `DataConnection` (`--base-context` to change it) with an
  `ITable<T>` property per table; entities are mapped with attributes (`--metadata fluent` for fluent mapping).
  Regenerate with `-f` (overwrite) after schema changes rather than editing the generated files; put additions in
  partial classes (entities are partial only with `--partial-entities true`).
- The same tool reads a live database for agents: `dotnet linq2db schema`, `dotnet linq2db query`, and
  `dotnet linq2db mcp` (an MCP server). `dotnet linq2db skill` prints the tool's own agent instructions: read them
  before using these commands.
- T4 templates (`linq2db.SqlServer`, `linq2db.PostgreSQL`, ... packages) are supported too, for Visual Studio on
  Windows, but not for DuckDB and YDB. Prefer the CLI for a new project: it runs on any system, supports these
  databases too, generates C# and F#, and gets the new features.
- There are no migrations: create and change the schema with SQL scripts or a migration tool, or `CreateTable`
  ([ddl.md](ddl.md)) for simple cases and tests.
