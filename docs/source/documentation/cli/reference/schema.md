---
title: "schema command"
---
<!-- Generated from the options of the command by Tests/LinqToDB.CLI/CliReferenceDocsTests.cs, don't edit. -->

# schema command

inspect database object metadata using linq2db schema providers

<pre class="cli-help">dotnet linq2db schema &lt;options&gt;</pre>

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

<a id="option-user"></a>

### \-\-user

database user name for connection string formatting; supports %NAME% and \$\{NAME\} environment variable expansion

- Type: string

<a id="option-user-env"></a>

### \-\-user-env

environment variable with database user name

- Type: string

<a id="option-password"></a>

### \-\-password

database password for connection string formatting

- Type: string

<a id="option-password-env"></a>

### \-\-password-env

environment variable with database password

- Type: string

<a id="option-credentials"></a>

### \-\-credentials

system or external credential store target containing database user and password; supports %NAME% and \$\{NAME\} environment variable expansion

- Type: string

<a id="option-credentials-cli"></a>

### \-\-credentials-cli

credential store for the targets named by \-\-credentials: \@local (built-in encrypted store), \@credential-manager (Windows), \@keyring, \@gpg or \@vault (generated scripts), or a credentials CLI command line "\<program\> \[arguments\]" (the program is run as you; no shell, no expansion); overrides the profile's credentialsCli

- Type: string

<a id="option-impersonate"></a>

### \-\-impersonate

on Windows, run database access under resolved user/password credentials (provider version detection, connection, execution and result reading); configuration, credentials, SQL validation and output files use the original process account, while code the database client loads on first use is loaded as that user, so the tool's, the .NET and the provider's folders must be readable by it

- Type: true or false
- Default: <code>false</code>

<a id="option-impersonate-mode"></a>

### \-\-impersonate-mode

Windows impersonation logon mode

- Type: one of the values below
- Default: <code>network-cleartext</code>

Values:

- <code>network-cleartext</code>: network cleartext logon; default
- <code>interactive</code>: interactive logon
- <code>network</code>: network logon
- <code>new-credentials</code>: new credentials logon
- <code>2</code>: system code for interactive logon
- <code>3</code>: system code for network logon
- <code>8</code>: system code for network cleartext logon
- <code>9</code>: system code for new credentials logon

<a id="option-command-timeout"></a>

### \-\-command-timeout

SQL command timeout in seconds; 0 disables the option

- Type: string

## Schema

Schema metadata options

<a id="option-detail-level"></a>

### \-\-detail-level

schema detail level

- Type: one of the values below
- Default: <code>full</code>

Values:

- <code>full</code>: return tables and views with columns, keys, and relationships
- <code>names</code>: return only catalog, schema, name, and object kind

<a id="option-prefer-provider-specific-types"></a>

### \-\-prefer-provider-specific-types

prefer provider-specific .NET types in schema metadata

- Type: true or false
- Default: <code>false</code>

<a id="option-get-tables"></a>

### \-\-get-tables

read table and view metadata

- Type: true or false
- Default: <code>true</code>

<a id="option-get-foreign-keys"></a>

### \-\-get-foreign-keys

read foreign key metadata

- Type: true or false
- Default: <code>true</code>

<a id="option-generate-char1-as-string"></a>

### \-\-generate-char1-as-string

map char(1) metadata to string instead of char

- Type: true or false
- Default: <code>false</code>

<a id="option-ignore-system-history-tables"></a>

### \-\-ignore-system-history-tables

ignore SQL Server temporal history tables when provider supports it

- Type: true or false
- Default: <code>false</code>

<a id="option-default-schema"></a>

### \-\-default-schema

default schema name

- Type: string

<a id="option-filter-schema"></a>

### \-\-filter-schema

schema name filter; can be repeated or comma-separated

- Type: comma-separated list; each item is a string

<a id="option-filter-catalog"></a>

### \-\-filter-catalog

catalog name filter; can be repeated or comma-separated

- Type: comma-separated list; each item is a string

<a id="option-filter-table"></a>

### \-\-filter-table

table or view name filter; can be repeated or comma-separated; matches name, schema.name, or catalog.schema.name; use regex: or rx: prefix for regular expressions

- Type: comma-separated list; each item is a string

## Output

Output options

<a id="option-output"></a>

### \-\-output

output format; schema supports only JSON

- Type: one of the values below
- Default: <code>json</code>

Values:

- <code>json</code>: JSON output

<a id="option-output-file"></a>

### \-\-output-file

path to file for schema JSON output; supports %NAME% and \$\{NAME\} environment variable expansion

- Type: string

<a id="option-overwrite"></a>

### \-\-overwrite

replace existing output file

- Type: true or false
- Default: <code>false</code>

## Examples

writes database schema metadata as JSON

<pre class="cli-help">dotnet linq2db schema --provider SQLite --connection-string "Data Source=data.db"</pre>

writes schema metadata for a configured profile and selected schema

<pre class="cli-help">dotnet linq2db schema --config query.json --profile dev --filter-schema dbo</pre>

writes schema metadata without foreign keys to a JSON file

<pre class="cli-help">dotnet linq2db schema --config query.json --profile dev --get-foreign-keys false --output-file schema.json</pre>
