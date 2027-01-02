---
title: "config-init command"
---
<!-- Generated from the options of the command by Tests/LinqToDB.CLI/CliReferenceDocsTests.cs, don't edit. -->

# config-init command

create or update a query/MCP configuration profile; generated profiles intentionally include maxRows, output, and enableExecute for manual editing

<pre class="cli-help">dotnet linq2db config-init &lt;options&gt;</pre>

## Configuration

Configuration options

<a id="option-config"></a>

### \-\-config

path to query configuration file; supports %NAME% and \$\{NAME\} environment variable expansion

- Type: string

<a id="option-profile"></a>

### \-\-profile

configuration profile name

- Type: string

## Profile

Profile settings

<a id="option-description"></a>

### \-\-description

non-secret profile description returned by MCP linq2db\_info

- Type: string

## Connection

Connection options

<a id="option-provider"></a>

### \-\-provider

linq2db provider name

- Type: string

<a id="option-provider-location"></a>

### \-\-provider-location

path to external database provider assembly; dependencies must be available next to it or through normal application probing; supports %NAME% and \$\{NAME\} environment variable expansion

- Short name: <code>\-l</code>
- Type: string

<a id="option-connection-string"></a>

### \-\-connection-string

database connection string; use \{0\} for user and \{1\} for password placeholders; configure provider-specific connection timeout here

- Type: string

<a id="option-connection-string-env"></a>

### \-\-connection-string-env

environment variable with database connection string

- Type: string

<a id="option-credentials"></a>

### \-\-credentials

system or external credential store target containing database user and password; supports %NAME% and \$\{NAME\} environment variable expansion

- Type: string

<a id="option-credentials-cli"></a>

### \-\-credentials-cli

credential store for the targets named by \-\-credentials: \@local (built-in encrypted store), \@credential-manager (Windows), \@keyring, \@gpg or \@vault (generated scripts), or a credentials CLI command line "\<program\> \[arguments\]" (the program is run as you; no shell, no expansion); overrides the profile's credentialsCli

- Type: string

## Output

Output options

<a id="option-output"></a>

### \-\-output

output format to write to the initialized profile

- Type: one of the values below
- Default: <code>json-table</code>

Values:

- <code>json</code>: JSON output
- <code>json-table</code>: JSON table output
- <code>csv</code>: CSV output

Configuration profiles are shared by query and MCP. The query command supports json, json-table, and csv. The MCP linq2db\_query tool supports only json and json-table; when a profile uses csv, MCP calls must override output to json-table or json.

<a id="option-max-rows"></a>

### \-\-max-rows

maximum number of result rows to read, 1000 by default; 0 disables the limit

- Type: string

## Existing profile

Existing profile behavior

<a id="option-if-exists"></a>

### \-\-if-exists

behavior when selected profile already exists

- Type: one of the values below
- Default: <code>error</code>

Values:

- <code>error</code>: fail when selected profile exists
- <code>replace</code>: replace selected profile
- <code>skip</code>: leave selected profile unchanged and succeed

## Examples

creates .agents/linq2db-query.json with the default profile

<pre class="cli-help">dotnet linq2db config-init --provider SQLite --connection-string "Data Source=data.db"</pre>

adds a dev profile that reads its connection string from an environment variable

<pre class="cli-help">dotnet linq2db config-init --config query.json --profile dev --description "Development database" --provider SqlServer --connection-string-env LINQ2DB_DEV_CONNECTION</pre>

replaces an existing dev profile

<pre class="cli-help">dotnet linq2db config-init --config query.json --profile dev --provider PostgreSQL --connection-string-env LINQ2DB_DEV_CONNECTION --if-exists replace</pre>

creates a shared query/MCP profile with CSV as the query command default; MCP calls must override output to json-table or json

<pre class="cli-help">dotnet linq2db config-init --config query.json --profile export --provider SQLite --connection-string "Data Source=data.db" --output csv</pre>
