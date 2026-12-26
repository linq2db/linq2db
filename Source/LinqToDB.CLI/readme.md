<!-- omit in toc -->
# Linq To DB CLI tools

<!-- mcp-name: io.github.linq2db/linq2db.cli -->

***
> **NOTE**: This is not a library you could reference from your project, but command line utility, installed using `dotnet tool` command (see [installation notes](#installation)).
***

> See the [documentation](https://linq2db.github.io/documentation/cli/index.html) for guides and the full option reference.

- [Installation](#installation)
  - [Choosing 32-bit vs 64-bit (Windows)](#choosing-32-bit-vs-64-bit-windows)
  - [DB2 and Informix on Windows with UTF-8 codepage](#db2-and-informix-on-windows-with-utf-8-codepage)
- [Use](#use)
  - [Usage Examples](#usage-examples)
    - [Generate SQLite database model in current folder](#generate-sqlite-database-model-in-current-folder)
    - [Generate SQLite database model using response file](#generate-sqlite-database-model-using-response-file)
- [Licensing](#licensing)

## Installation

> **Install requires .NET 10 SDK or higher** — `linq2db.cli` ships as per-RID tool packages (a .NET 10 SDK feature; older `dotnet tool install` clients don't understand the pointer-package selection and would install an empty shell).
>
> **Runtime: .NET 10 or higher** — once installed, the tool runs on .NET 10 / 11.

Install as global tool:

`dotnet tool install -g linq2db.cli`

Update:

`dotnet tool update -g linq2db.cli`

See also [general information on .NET tools](https://learn.microsoft.com/en-us/dotnet/core/tools/global-tools).

### Choosing 32-bit vs 64-bit (Windows)

The tool ships as per-RID packages (`win-x64`, `win-x86`, `win-arm64`, plus Linux + macOS variants). A bare `dotnet tool install -g linq2db.cli` picks one based on your SDK architecture (usually **x64**).

The default x64 install works for most providers; you need a specific variant only when a database driver constrains the bitness:

**Always 32-bit** (must install `win-x86`):

- `Microsoft.Jet.OLEDB` (legacy Access `.mdb` databases — Jet has no 64-bit build)

**Bitness must match the installed driver** (install the matching variant of `linq2db.cli`):

- `Microsoft.ACE.OLEDB.12.0` / `.16.0` — must match the installed Office bitness
- SQL Server Compact Edition — must match the installed SQL CE runtime bitness
- SAP HANA — must match the installed HANA driver bitness; the HANA ODBC driver ships under different names for x86 vs x64, and the native dotnet client is also bitness-specific

Install the x86 variant explicitly:

```
dotnet tool install -g linq2db.cli --arch x86
```

A single tool ID can only have one architecture installed under `-g`. To switch architectures, either use `dotnet tool update -g linq2db.cli --arch <x86|x64>`, or uninstall first:

```
dotnet tool uninstall -g linq2db.cli
dotnet tool install -g linq2db.cli --arch x86
```

To keep both x86 and x64 available, install each to a separate path and manage `PATH` order yourself:

```
dotnet tool install linq2db.cli --tool-path C:\tools\linq2db-x64 --arch x64
dotnet tool install linq2db.cli --tool-path C:\tools\linq2db-x86 --arch x86
```

Use any paths you like; if the path contains spaces, quote it (PowerShell: `"C:\My Tools\linq2db-x86"`; cmd: `"%USERPROFILE%\tools\x86"`).

### DB2 and Informix on Windows with UTF-8 codepage

If DB2 or Informix connections fail with `ERROR - no error information available` — no `SQLSTATE`, no inner exception, and nothing written to `db2diag.log` on either the client or the server — set the environment variable:

```
DB2CODEPAGE=1208
```

**Why:** when Windows is configured with *Use Unicode UTF-8 for worldwide language support*, the system ANSI and OEM codepages are both `65001`. IBM's native client cannot derive its codepage from `65001`, so it fails to allocate a CLI environment handle before any connection is attempted — which is why the error carries no detail. `1208` is DB2's codepage number for UTF-8.

This affects **both DB2 and Informix**, because both go through `IBM.Data.Db2`. Set it machine- or user-wide rather than per-shell, and restart any already-running host (Visual Studio, LINQPad, an IDE terminal) — a process started before the change keeps the old environment.

To confirm the diagnosis independently of linq2db, run IBM's own tool from the driver's `clidriver\bin`:

```
db2cli.exe validate -connect -connstring "DATABASE=mydb;HOSTNAME=localhost;PORT=50000;UID=user;PWD=password;"
```

`Failed to alloc env handle` is this problem; with `DB2CODEPAGE=1208` set, the same command reports `[SUCCESS]`.

## Use

To invoke the tool, use the `dotnet-linq2db <PARAMETERS>` or `dotnet linq2db <PARAMETERS>` command.

Available commands:

- `dotnet linq2db help`: prints general help
- `dotnet linq2db help <command>`: prints help for a specific command
- `dotnet linq2db scaffold <options>`: performs database model scaffolding
- `dotnet linq2db template [-o template_path]`: creates base T4 template file for scaffolding customization code
- `dotnet linq2db query <options>`: executes a single read-only SQL query and writes JSON, JSON table, or CSV output
- `dotnet linq2db execute <options>`: executes a single write-capable SQL statement when the selected trusted profile has `enableExecute` set to `true`
- `dotnet linq2db schema <options>`: reads provider-aware database object metadata and writes JSON output
- `dotnet linq2db config-init <options>`: creates or updates a query/MCP JSON configuration profile
- `dotnet linq2db credentials <set|list|remove|clear|cli init> <options>`: manages credential records for connection configuration in the built-in local store, Windows Credential Manager, or a credentials CLI
- `dotnet linq2db mcp <options>`: runs a STDIO Model Context Protocol server exposing `linq2db_info`, `linq2db_schema`, `linq2db_query`, `linq2db_execute`, and `linq2db_skill`
- `dotnet linq2db skill`: prints agent-oriented CLI usage instructions

For MCP-capable agent hosts, `mcp` is the intended integration mode. Use `query` for lighter direct invocation when MCP is unavailable, not allowed by policy, or not needed for a specific environment.

The MCP server exposes `linq2db_info` for non-secret runtime discovery of available profiles, providers, SQL dialects, defaults, safety rules, and the effective response-size limit. Use `linq2db_schema` to inspect tables, views, columns, keys, relationships, schemas, and catalogs before generating SQL. Use `linq2db_query` to execute one concrete read-only SQL statement. Use `linq2db_execute` only after explicit approval for write-capable SQL; it is disabled by default and requires MCP startup with `--enable-execute-tool` plus profile `enableExecute: true`. Use `linq2db_skill` when detailed CLI/MCP guidance, supported provider notes, or safety rules are needed.

`schema` returns database object metadata through linq2db schema providers. It does not accept SQL text, does not read table data, does not modify the database, and does not return procedures or functions. Use `--detail-level names` or MCP `detailLevel: "names"` for compact object discovery, then request the default `full` detail level with table filters for the relevant objects. Use `--filter-schema`, `--filter-catalog`, and `--filter-table` to narrow large schema output. Filter options accept comma-separated values or repeated CLI options; MCP uses `filterSchemas`, `filterCatalogs`, and `filterTables` arrays. Table filters are exact by default and support `regex:`/`rx:` prefixes for regular expressions; regex matches use a bounded timeout and report an expected error on timeout.

`config-init` writes common editable settings (`maxRows`, `output`, and `enableExecute`) into every created profile intentionally. This makes generated profiles self-explanatory and easier to edit manually. Named profiles still inherit missing values from `default` when those values are removed manually.

When `config-init` writes an existing configuration file, it rewrites it as normalized JSON and does not preserve comments or custom formatting.

Prefer `--connection-string-env` when the connection string contains credentials. A literal `--connection-string` is stored in the generated JSON and produces a warning on `stderr`; ensure that configuration files containing credentials, including the default `.agents/linq2db-query.json`, are excluded from version control. Generated files use owner-only permissions on Linux and macOS. On Windows, prefer environment variables, Windows Credential Manager, or a credential store because Unix file permissions do not provide Windows ACL protection. On Linux and macOS, prefer environment variables or a credential store.

Configuration profiles are shared by `query`, `schema`, and `mcp`. The `query` command supports `json`, `json-table`, and `csv`. The `schema` command outputs JSON only. The MCP `linq2db_query` tool supports only `json` and `json-table`; if a selected profile has `output: "csv"`, MCP calls must pass `output: "json-table"` or `output: "json"` explicitly, or the profile should be adjusted for MCP usage.

`dotnet linq2db credentials` manages credential records under the `linq2db/` target namespace, and `--credentials <target>` / `"credentials": "<target>"` read a user and password from a target. The store is `--credentials-cli`, else `credentialsCli` of the configuration profile (inherited from `default`), else the default for the operating system:

| Operating system | Nothing names a store | Named with `--credentials-cli` / `credentialsCli` |
| --- | --- | --- |
| Windows | Windows Credential Manager | `@local`, `@credential-manager`, or a credentials CLI |
| Linux, macOS | the built-in local store | `@local`, `@keyring`, `@gpg`, `@vault`, or a credentials CLI |

- `@local`: linq2db's own built-in store: an encrypted file in `$XDG_CONFIG_HOME/linq2db`, else `~/.config/linq2db` (`%LOCALAPPDATA%\linq2db` on Windows), readable only by your user account, with its key in a separate file next to it (on Windows protected with DPAPI). Like Windows Credential Manager it keeps passwords from other users and from anyone opening the file; any program running as you can read them. A copy of both files opens it (use disk encryption); keep them together and do not commit them. `LINQ2DB_CREDENTIALS_DIR` overrides the directory (for tests and containers).
- `@credential-manager`: Windows Credential Manager.
- `@keyring`, `@gpg`, `@vault`: scripts that `credentials cli init --store keyring|gpg|vault` generates over `secret-tool` (your Linux desktop keyring: GNOME Keyring or KWallet; macOS has no `secret-tool` unless libsecret and a Secret Service are installed), `pass` (one GPG-encrypted file per password) or the HashiCorp Vault CLI (one KV secret per record at `linq2db/<name>` in the mount `$LINQ2DB_VAULT_MOUNT`, default `secret`); they are used only when named. [CREDENTIALS-CLI.md](https://github.com/linq2db/linq2db/blob/master/Source/LinqToDB.CLI/CREDENTIALS-CLI.md#17-connecting-popular-stores) also has short read-only programs for Azure Key Vault, 1Password, AWS Secrets Manager, Bitwarden and KeePassXC (not tested against the real services).
- Anything else is a credentials CLI command line, `"<program> [arguments]"`: any program that implements the [linq2db credentials CLI protocol](https://github.com/linq2db/linq2db/blob/master/Source/LinqToDB.CLI/CREDENTIALS-CLI.md), such as a wrapper around Vault, the 1Password CLI or a corporate tool. No shell is involved and nothing is expanded; quote a program path with spaces. The configured credentials CLI is a trusted executable: a configuration that sets credentialsCli runs that program as you.

```json
{
  "default": { "credentialsCli": "/opt/vault-cli/vault-cli --mount db" },
  "production": {
    "provider": "PostgreSQL",
    "connectionString": "Host=db;Database=app;Username={0};Password={1}",
    "credentials": "linq2db/project-a/production"
  }
}
```

```sh
dotnet linq2db credentials set --credentials linq2db/project-a/production --user app_reader
dotnet linq2db credentials set --config .agents/linq2db-query.json --profile production --user app_reader
dotnet linq2db credentials cli init --store gpg --config .agents/linq2db-query.json
dotnet linq2db query --credentials-cli @gpg --credentials linq2db/project-a/production ...
```

`credentials set` prompts for the password. The prompt echoes `*` for each typed or pasted character so that a paste is visible; `Backspace` removes one character and `Esc` or `Ctrl+U` clears the entry. With `--config`, `--profile` selects the configuration profile (as for `query`): its store, and its `credentials` as the record to set or remove; `--credentials linq2db/<name>` names the record directly. `credentials list` returns record names and users but never passwords. `credentials remove` removes one record, and `credentials clear` removes all `linq2db/` records of the store after confirmation; use `--force` only for intentional non-interactive cleanup. The commands print the store they use on `stderr`.

Records are never moved between stores. When a profile switches to another store (`credentials cli init --config`, which then names the previous store in a note, or an edited `credentialsCli`), enter its records again with `credentials set`; the old ones stay in the previous store until you remove them there with `credentials remove --credentials-cli <old> --credentials linq2db/<name>`. To return a profile to the default store for the operating system, remove its `credentialsCli`.

Breaking changes in 6.7: `credentials --profile <name>` used to name the record `linq2db/<name>`; it now selects a configuration profile. Use `--credentials linq2db/<name>` for the old meaning. `credentials list` now prints the full record name (`linq2db/<name>`) in a `RECORD` column; it used to print the name without the prefix in a `PROFILE` column. The `credentials` commands now print the store they use on `stderr`, also when they succeed; a script that treats any `stderr` output as a failure (for example a pipeline step with `failOnStderr`) has to stop doing so for them.

On Windows, Windows Credential Manager stores the real user/password payload behind a version marker with additional current-user DPAPI protection:

```powershell
dotnet linq2db credentials set --credentials linq2db/project-a/production --user "DOMAIN\ServiceAccount"
dotnet linq2db credentials list
dotnet linq2db credentials remove --credentials linq2db/project-a/production
```

Reference the record using `"credentials": "linq2db/project-a/production"` or `--credentials linq2db/project-a/production`. Windows Credential Manager entries and the local store are scoped to the account that created them, so an MCP process running under another account cannot read them. An MCP host may start the server with a reduced environment: if you set `XDG_CONFIG_HOME` or `LINQ2DB_CREDENTIALS_DIR`, pass it in the server's `env` as well, or the server looks for the local store in another directory.

Ordinary generic Credential Manager entries remain supported. Create one without placing the password in command-line arguments:

```powershell
cmdkey /generic:"linq2db/project-a/production" `
       /user:"DOMAIN\ServiceAccount" `
       /pass
```

With `/pass` and no value, `cmdkey` prompts for the password interactively. `--credentials` accepts the exact target name and detects both linq2db-managed and ordinary username/password entries. Do not combine `credentials` with `user`, `userEnv`, `password`, or `passwordEnv` in the same effective profile.

CSV output preserves database values without spreadsheet-specific escaping and is intended for machine processing. Do not open CSV containing untrusted values directly in spreadsheet applications, which can interpret values beginning with characters such as `=`, `+`, `-`, or `@` as formulas. Use `json` or `json-table` instead when the data is untrusted or intended for interactive inspection.

An optional top-level `mcp` section can set instance-specific `title`, `description`, and `instructions` returned during MCP initialization. It can also set `maxResponseBytes`, the server-wide UTF-8 size limit for primary buffered schema, query, and execute output content; protocol framing and the short truncation warning are not counted. For schema inspection, this limits the serialized MCP response, not the provider's in-memory `DatabaseSchema` acquisition. Use schema filters and `detailLevel: "names"` to reduce response construction for large databases. Use the `mcp` section to distinguish servers registered for different application or database domains. The `mcp` section is not a connection profile; `config-init` preserves it but does not create or modify it.

MCP query and execute responses are limited to `8388608` bytes (8 MiB) by default. Configure any positive 32-bit integer through top-level `mcp.maxResponseBytes`, or override it for a specific server registration with `--max-response-bytes`. This setting is intentionally unavailable to MCP tool calls. When the limit is reached, the server stops before a row that would overflow the response, returns valid JSON for the rows that fit, marks `json-table` output as truncated, and adds a content warning recommending pagination. Direct `query` and `execute` CLI output remains streaming and is not subject to this MCP limit.

MCP schema output uses the same response limit. If the serialized schema exceeds it, the tool returns an error and recommends narrowing the request with schema, catalog, or table filters instead of returning partial JSON. Direct `schema` CLI output is not subject to this MCP limit.

When the section is omitted, the server uses a default title and description for linq2db database tools. It also supplies built-in instructions for the `linq2db_info` → `linq2db_schema` → `linq2db_query` workflow, points agents to `linq2db_skill` for the full guide, and limits `linq2db_execute` guidance to explicitly approved operations. Configured `instructions` are appended to those built-in instructions; configured `title` and `description` replace their defaults.

The MCP host configuration and linq2db configuration have different roles. The host registration defines the visible registration name, executable, arguments, and environment variables. The file passed using `--config` defines the server identity returned during initialization and the database profiles available through that server.

```json
{
  "mcp": {
    "title": "Audiobooks Database",
    "description": "Application database containing audiobooks, authors, narrators, users, and listening history.",
    "instructions": "Use this server for Audiobooks application data analysis. Inspect the schema before writing queries.",
    "maxResponseBytes": 8388608
  },
  "default": {
    "provider": "PostgreSQL",
    "connectionStringEnv": "AUDIOBOOKS_CONNECTION_STRING"
  }
}
```

For multiple projects or database groups, register the same CLI executable more than once and pass a different config file to each process. For example, an enterprise environment could register `ERP Databases` with `--config C:\mcp\erp.json` and `Analytics Databases` with `--config C:\mcp\analytics.json`. Each file should have its own top-level `mcp` metadata and only the profiles relevant to that project. This gives agents a clear project boundary while reusing the same linq2db CLI installation.

For the list of available options, use the `dotnet linq2db help <command>` command, or see the [option reference](https://linq2db.github.io/documentation/cli/index.html).

### Usage Examples

#### Generate SQLite database model in current folder

This command uses the minimal set of options required for scaffolding (database provider and connection string) and generates database model classes in the current folder.

`dotnet linq2db scaffold -p SQLite -c "Data Source=c:\Databases\MyDatabase.sqlite"`

#### Generate SQLite database model using response file

This command combines a configuration file with scaffold options and command line options.

`dotnet linq2db scaffold -i database.json -c "Data Source=c:\Databases\MyDatabase.sqlite"`

database.json file:

```json
{
    "general": {
        "provider": "SQLite",
        "connection": "Data Source=c:\\Databases\\TestDatabase.sqlite",
        "output": "c:\\MyProject\\DbModel",
        "overwrite": true
    }
}
```

Here the connection string is passed both on the command line and in the `json` config file. In such cases the option from the command line takes precedence.

Scaffold configs (response files) are convenient in many ways:

- you can store scaffolding options for your project in source control and share with other developers
- with many options it is hard to work with command line
- some options are not available from the CLI or are hard to use there (e.g. because of parameter escaping)

### Target language (C# / F#)

Use the `--target-language` option to select the language of the generated data model (`c#` is the default):

`dotnet linq2db scaffold -p SQLite -c "Data Source=c:\Databases\MyDatabase.sqlite" --target-language f#`

F# generation emits idiomatic code:

- entities as records with mapping attributes on fields;
- nullable scalar columns as `'T option`;
- nullable scalar parameters of scalar and table function wrappers, and results of scalar and aggregate function
  wrappers, as `Nullable<T>` / nullable strings, because their values reach the database without a column mapping
  ([#6443](https://github.com/linq2db/linq2db/issues/6443)); aggregate value selectors and stored procedure
  wrappers keep `'T option`. Pass an option column to such a parameter as `row.Column.Value`: it translates to the
  column itself, NULL included (`Option.toNullable` / `Option.toObj` are not translated yet,
  [#6452](https://github.com/linq2db/linq2db/issues/6452));
- a single generated `.fs` file per run (F# has no partial types and uses order-sensitive compilation);
- with `--nrt true` (the default), nullable reference members carry an F# 9 `| null` annotation, so the output
  needs F# 9 (.NET 9 SDK or later); `<Nullable>enable</Nullable>` turns the nullness checks on but is not required to
  compile it. With `--nrt false` they are plain, unannotated references and the output uses no F# 9 nullness syntax.

Generated F# records rely on the `linq2db.FSharp` package: the consuming application must call
`DataOptions.UseFSharp()` so that records and `option`-typed columns materialize correctly.

F# record expressions must assign every field, including association fields, so each generated record has a
`static member Empty` template with all fields defaulted. Create new records from it with copy-and-update:
`{ Person.Empty with FirstName = "John"; LastName = "Doe" }`. `Empty` itself is only a template: its fields hold
default values, i.e. `null` for non-nullable reference fields such as strings and associations.

The generated file is a single `namespace rec`, so all generated types are mutually visible regardless of order; the
generator qualifies its own references where an entity name shadows a framework type. Code that opens the generated
namespace sees the same shadowing (e.g. an entity named `Task` hides `System.Threading.Tasks.Task`) and should
qualify such types itself.

Some options apply to C# only (partial classes / methods, entity base class, association extension methods,
data context constructor selection, multi-file output, xml-doc warning suppression, procedure schema error
directives); the `help scaffold` output shows a `Supported in:` line for such options, and specifying one together
with `--target-language f#` is rejected, unless the value is the one F# generation always uses (e.g.
`--single-file true`, `--partial-entities false`), which the `Supported in:` line names. F# generation is not
available in T4 template mode (`-t t4`).

## Licensing

The MIT license this package declares covers LINQ to DB's own code.

Unlike a library package, a .NET tool does not resolve its dependencies at install time — it carries
them. `linq2db.cli` therefore ships the database clients for every provider it supports, plus the
runtime libraries they need, as files inside the package. Those components are third-party software
under their own licenses, not under the MIT license above.

Every one of them is listed, with its license reproduced in full, in `THIRD-PARTY-NOTICES.txt`. It is
included at the root of the package and installed alongside the tool, so after
`dotnet tool install -g linq2db.cli` you will find it next to `dotnet-linq2db` in the tool's store
directory (`~/.dotnet/tools/.store/linq2db.cli.<rid>/<version>/linq2db.cli.<rid>/<version>/tools/<tfm>/<rid>/`
on a default install).
