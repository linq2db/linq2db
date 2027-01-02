---
title: "query command"
---
<!-- Generated from the options of the command by Tests/LinqToDB.CLI/CliReferenceDocsTests.cs, don't edit. -->

# query command

execute read-oriented SQL query so agents can analyze code together with live database data

<pre class="cli-help">dotnet linq2db query &lt;options&gt;</pre>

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

<a id="option-lock-timeout"></a>

### \-\-lock-timeout

lock wait timeout in seconds for SQL Server, PostgreSQL, MySQL/MariaDB, and SQLite; unsupported providers report a diagnostic; 0 disables the option

- Type: string

## Output

Output options

<a id="option-output"></a>

### \-\-output

output format

- Type: one of the values below
- Default: <code>json</code>

Values:

- <code>json</code>: JSON output
- <code>json-table</code>: JSON table output
- <code>csv</code>: CSV output

<a id="option-output-file"></a>

### \-\-output-file

path to file for command output; supports %NAME% and \$\{NAME\} environment variable expansion

- Type: string

<a id="option-overwrite"></a>

### \-\-overwrite

replace existing output file

- Type: true or false
- Default: <code>false</code>

<a id="option-max-rows"></a>

### \-\-max-rows

maximum number of result rows to read, 1000 by default; 0 disables the limit

- Type: string

## Input

SQL input options

<a id="option-sql"></a>

### \-\-sql

single user-provided SQL query text to execute

- Type: string
- Cannot be used with [\-\-sql-file](#option-sql-file)

<a id="option-sql-file"></a>

### \-\-sql-file

path to file with single user-provided SQL query text to execute; supports %NAME% and \$\{NAME\} environment variable expansion

- Type: string
- Cannot be used with [\-\-sql](#option-sql)

## Examples

executes specified read-oriented SQL query and writes JSON result to console

<pre class="cli-help">dotnet linq2db query --provider SQLite --connection-string "Data Source=data.db" --sql "select * from Person"</pre>

executes read-oriented SQL query from file and writes JSON result to console

<pre class="cli-help">dotnet linq2db query --provider SQLite --connection-string "Data Source=data.db" --sql-file query.sql</pre>

executes read-oriented SQL query with a command timeout override

<pre class="cli-help">dotnet linq2db query --config query.json --profile uat --command-timeout 30 --sql-file query.sql</pre>

executes read-oriented SQL query using connection settings from specified configuration profile

<pre class="cli-help">dotnet linq2db query --config query.json --profile uat --user readonly --password secret --sql-file query.sql</pre>

executes query and writes duplicate-safe JSON table output with column metadata

<pre class="cli-help">dotnet linq2db query --config query.json --profile uat --output json-table --sql "select p.Id, o.Id from Person p join Orders o on o.PersonId = p.Id"</pre>

executes query using an external DB2 provider assembly

<pre class="cli-help">dotnet linq2db query --provider DB2 --provider-location "C:\path\to\IBM.Data.Db2.dll" --connection-string "Server=localhost:50000;Database=testdb;UID=db2inst1;PWD=Password12!" --sql "select * from SYSIBM.SYSDUMMY1"</pre>

executes specified read-oriented SQL query and writes CSV result to file

<pre class="cli-help">dotnet linq2db query --provider SQLite --connection-string "Data Source=data.db" --output csv --output-file result.csv --sql "select * from Person"</pre>
