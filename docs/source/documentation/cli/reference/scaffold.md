---
title: "scaffold command"
---
<!-- Generated from the options of the command by Tests/LinqToDB.CLI/CliReferenceDocsTests.cs, don't edit. -->

# scaffold command

generate database data model classes from database schema

<pre class="cli-help">dotnet linq2db scaffold &lt;options&gt;</pre>

## General

basic options

<a id="option-import"></a>

### \-\-import

path to JSON file with scaffold options

- Short name: <code>\-i</code>
- Type: path to a file
- Not allowed in JSON

<pre class="cli-help">When both command line and JSON file contain the same option, value from command line replaces value from file.
JSON property type depends on option type: bool for boolean properties, integer number for numeric properties and string for other properties.
If property could have multiple values, it should use array as property type.
JSON file example:
	{
	  "general": {
	    "output": "c:\\my\\project\\datamodel",
	    "overwrite": true,
	    "provider": "SQLServer",
	  },
	  "code": {
	    "nrt": false
	  }
	}</pre>

<a id="option-target-language"></a>

### \-\-target-language

target language for generated code

- Type: one of the values below
- JSON property: <code>general.target-language</code>
- Default: <code>c\#</code>

Values:

- <code>c\#</code>: C\# (default)
- <code>f\#</code>: F\# (records)

Selects the language of generated data model code. F\# generation emits idiomatic records with option-typed nullable columns and requires the consuming project to call DataOptions.UseFSharp() (from the linq2db.FSharp package).

<a id="option-output"></a>

### \-\-output

relative or full path to folder to put generated files

- Short name: <code>\-o</code>
- Type: string
- JSON property: <code>general.output</code>

If folder doesn't exist, it will be created. When not specified, current folder is used.

<a id="option-overwrite"></a>

### \-\-overwrite

overwrite existing files

- Short name: <code>\-f</code>
- Type: true or false
- JSON property: <code>general.overwrite</code>
- Default: <code>false</code>

<a id="option-provider"></a>

### \-\-provider

database provider (database)

- Short name: <code>\-p</code>
- Type: one of the values below, required
- JSON property: <code>general.provider</code>

Values:

- <code>Access</code>: MS Access (requires OLE DB or/and ODBC provider installed)
- <code>AccessLibRed</code>: MS Access using the managed LibRed engine (no driver install)
- <code>DB2</code>: IBM DB2 LUW or z/OS
- <code>Firebird</code>: Firebird
- <code>Informix</code>: IBM Informix
- <code>SQLServer</code>: MS SQL Server (including Azure SQL Server)
- <code>MySQL</code>: MySQL/MariaDB
- <code>Oracle</code>: Oracle Database
- <code>PostgreSQL</code>: PostgreSQL
- <code>SqlCe</code>: MS SQL Server Compact
- <code>SQLite</code>: SQLite
- <code>Sybase</code>: SAP/Sybase ASE
- <code>SapHana</code>: SAP HANA
- <code>ClickHouseMySql</code>: ClickHouse (MySql interface)
- <code>ClickHouseHttp</code>: ClickHouse (HTTP(S) interface)
- <code>ClickHouseTcp</code>: ClickHouse (TCP/binary interface)
- <code>DuckDB</code>: DuckDB
- <code>Ydb</code>: YDB

<a id="option-provider-location"></a>

### \-\-provider-location

database provider location

- Short name: <code>\-l</code>
- Type: string
- JSON property: <code>general.provider-location</code>

<pre class="cli-help">Allows user to specify path to database provider for some databases.
Supported databases:
- SQL Server Compact Edition : value is a full path to System.Data.SqlServerCe.dll assembly from Private folder of SQL CE installation
- SAP HANA                   : value is a full path to Sap.Data.Hana.Core.v2.1.dll, Sap.Data.Hana.Net.v6.0.dll, Sap.Data.Hana.Net.v8.0.dll or (.NET 10+) Sap.Data.Hana.Net.v10.0.dll assembly from HDB client installation folder
- IBM DB2 and Informix       : value is a full path to IBM.Data.Db2.dll assembly in DB2 provider folder</pre>

<a id="option-connection"></a>

### \-\-connection

database connection string

- Short name: <code>\-c</code>
- Type: string, required
- JSON property: <code>general.connection</code>

<a id="option-additional-connection"></a>

### \-\-additional-connection

secondary database connection string

- Type: string
- JSON property: <code>general.additional-connection</code>

<pre class="cli-help">Allows user to specify additional database connection using different provider. This option supported only for Access and require that main and additional connection strings use OLE DB and ODBC (in any order).
This is caused by fact that both OLE DB and ODBC Access providers return incomplete or invalid information in different places. Using database schema data from both providers allows us to build complete and proper database schema.
List of known issues, solved this way:
- OLE DB doesn't provide information about autoincrement (counter) columns
- OLE DB returns nullable type for procedure column returned for table counter column
- ODBC doesn't provide information about primary keys and foreign keys
- ODBC marks all columns in tables and procedure results as nullable except counter and bit
- ODBC doesn't provide length information for text-based procedure parameter type
- ODBC doesn't show some procedures in schema (no logic traced)</pre>

<a id="option-template"></a>

### \-\-template

select base set of default options

- Short name: <code>\-t</code>
- Type: one of the values below
- JSON property: <code>general.template</code>
- Default: <code>default</code>

Values:

- <code>default</code>: set of parameters, used by default (as specified in option help)
- <code>t4</code>: set of parameters, similar to T4 defaults (compat. option)

Specify this option only if you want to use the options that T4 templates use by default

<a id="option-customize"></a>

### \-\-customize

specify path to T4 template or assembly with scaffolding customization logic

- Type: string
- JSON property: <code>general.customize</code>

<pre class="cli-help">Option accepts path to file with customization logic which could be:
- assembly (recognized by .dll extension);
- T4 template.

If you choose T4, you can create initial empty template using 'dotnet linq2db template' command. It will generate initial template file with pre-generated extension points which you can modify to implement required customizations.
Customization using compiled assembly has several requirements:
- it should be compatible with current runtime, used by 'dotnet linq2db' tool;
- assembly should contain exactly one interceptor class with customization logic. It should be inherited from ScaffoldInterceptors and have a public constructor without parameters or with one ScaffoldOptions parameter;
- linq2db.Scaffold version should match tool's version to avoid possible compatibility issues/errors.</pre>

## Database Schema

database schema load

<a id="option-objects"></a>

### \-\-objects

schema objects to load

- Type: comma-separated list (an array in JSON) of the values below
- JSON property: <code>schema.objects</code>
- Default: <code>table</code>, <code>view</code>, <code>foreign-key</code>
- Default in T4 mode: <code>table</code>, <code>view</code>, <code>foreign-key</code>, <code>stored-procedure</code>, <code>scalar-function</code>, <code>table-function</code>, <code>aggregate-function</code>

Values:

- <code>table</code>: load tables
- <code>view</code>: load views
- <code>foreign-key</code>: load foreign key constraints
- <code>stored-procedure</code>: load stored procedures
- <code>scalar-function</code>: load scalar functions
- <code>table-function</code>: load table functions
- <code>aggregate-function</code>: load aggregate/window functions

Command line examples:

<pre class="cli-help">--objects table,stored-procedure,table-function</pre>

JSON examples:

<pre class="cli-help">{ "schema": { "objects": ["table", "view", "table-function"] } }</pre>

<a id="option-prefer-provider-types"></a>

### \-\-prefer-provider-types

prefer provider-specific data types to regular .net types for columns and parameters

- Type: true or false
- JSON property: <code>schema.prefer-provider-types</code>
- Default: <code>false</code>

Database provider could have db-specific .net types to better mapping handling to database types. E.g. MySqlGeometry, NpgsqlInet or OracleTimeStampLTZ types, provided by corresponding providers.

<a id="option-ignore-duplicate-fk"></a>

### \-\-ignore-duplicate-fk

load only first (in order, returned by database) foreign key with same columns

- Type: true or false
- JSON property: <code>schema.ignore-duplicate-fk</code>
- Default: <code>true</code>
- Default in T4 mode: <code>false</code>

<a id="option-safe-schema-only"></a>

### \-\-safe-schema-only

load stored procedure/table function schema using only safe methods

- Type: true or false
- JSON property: <code>schema.safe-schema-only</code>
- Default: <code>true</code>
- Default in T4 mode: <code>false</code>

Don't use CommandBehavior.SchemaOnly execution mode to load stored procedure or table function schema as it is not safe if they contain non-transactional code.

<a id="option-database-in-name"></a>

### \-\-database-in-name

include database name in name of db object in database schema

- Type: true or false
- JSON property: <code>schema.database-in-name</code>
- Default: <code>false</code>

<a id="option-load-sproc-schema"></a>

### \-\-load-sproc-schema

enable loading stored procedure schema

- Type: true or false
- JSON property: <code>schema.load-sproc-schema</code>
- Default: <code>false</code>
- Default in T4 mode: <code>true</code>

When not set, procedures and their parameters will be loaded, but not result-set schema.

<a id="option-mssql-enable-return-value-parameter"></a>

### \-\-mssql-enable-return-value-parameter

(only for SQL Server) enable generation of RETURN\_VALUE parameter for stored procedures

- Type: true or false
- JSON property: <code>schema.mssql-enable-return-value-parameter</code>
- Default: <code>false</code>

<a id="option-include-schemas"></a>

### \-\-include-schemas

load only specified database schemas

- Type: comma-separated list (an array in JSON); each item is a string
- JSON property: <code>schema.include-schemas</code>
- Cannot be used with [\-\-exclude-schemas](#option-exclude-schemas)

<a id="option-exclude-schemas"></a>

### \-\-exclude-schemas

do not load specified database schemas

- Type: comma-separated list (an array in JSON); each item is a string
- JSON property: <code>schema.exclude-schemas</code>
- Cannot be used with [\-\-include-schemas](#option-include-schemas)

<a id="option-include-catalogs"></a>

### \-\-include-catalogs

load only specified databases (catalogs)

- Type: comma-separated list (an array in JSON); each item is a string
- JSON property: <code>schema.include-catalogs</code>
- Cannot be used with [\-\-exclude-catalogs](#option-exclude-catalogs)

<a id="option-exclude-catalogs"></a>

### \-\-exclude-catalogs

do not load specified databases (catalogs)

- Type: comma-separated list (an array in JSON); each item is a string
- JSON property: <code>schema.exclude-catalogs</code>
- Cannot be used with [\-\-include-catalogs](#option-include-catalogs)

<a id="option-default-schemas"></a>

### \-\-default-schemas

specify which schemas should be recognized as default schemas

- Type: comma-separated list (an array in JSON); each item is a string
- JSON property: <code>schema.default-schemas</code>

<pre class="cli-help">Objects from schemas, marked as default, will be:
  - put to main data context instead of separate schema-specific class (see also schema-as-type option)
  - will skip generation of schema name in metadata (see also include-default-schema-name option)

When this option is not set, CLI tool use database-specific logic to detect default schema. Usually it is current user/schema name associated with connection string, used for database scaffolding and supports only one schema. Using this option you can specify multiple schemas.</pre>

<a id="option-include-tables"></a>

### \-\-include-tables

only load tables with specified name(s)

- Type: comma-separated list (an array in JSON); each item is a name, or an object with a name or a regular expression in JSON
- JSON property: <code>schema.include-tables</code>
- Cannot be used with [\-\-exclude-tables](#option-exclude-tables)

<pre class="cli-help">Provided table names should have same casing as actual table name in database. Specifying this option in command line has several limitations and it is recommended to use JSON for it instead:
  - there is no way to specify schema name for table;
  - table name cannot have comma (,) as it is used as list separator;
  - only exact match possible;
JSON allows you to specify more options:
  - table schema (schema property);
  - regular expression (regex property) instead of exact table name (name property).
JSON list element schema:
{
    "name"  : string  // table name
    "schema": string? // table schema (optional)
}
|
{
    "regex" : string  // table name matching regular expression
    "schema": string? // table schema (optional)
}
|
string // also you can put table name as string directly to list</pre>

Command line examples:

<pre class="cli-help">--include-tables Users,Roles,Permissions</pre>

JSON examples:

<pre class="cli-help">{ "schema": { "include-tables": [ "Users", { "name": "Roles", "schema": "dbo" } ] } } // Users and dbo.Roles tables</pre>

<pre class="cli-help">{ "schema": { "include-tables": [ { "regex": "^audit_.+$", "schema": "dbo" } ] } } // all tables starting from audit_ prefix</pre>

<a id="option-exclude-tables"></a>

### \-\-exclude-tables

skip load of tables with specified name(s)

- Type: comma-separated list (an array in JSON); each item is a name, or an object with a name or a regular expression in JSON
- JSON property: <code>schema.exclude-tables</code>
- Cannot be used with [\-\-include-tables](#option-include-tables)

<pre class="cli-help">Provided table names should have same casing as actual table name in database. Specifying this option in command line has several limitations and it is recommended to use JSON for it instead:
  - there is no way to specify schema name for table;
  - table name cannot have comma (,) as it is used as list separator;
  - only exact match possible;
JSON allows you to specify more options:
  - table schema (schema property);
  - regular expression (regex property) instead of exact table name (name property).
JSON list element schema:
{
    "name"  : string  // table name
    "schema": string? // table schema (optional)
}
|
{
    "regex" : string  // table  name matching regular expression
    "schema": string? // table schema (optional)
}
|
string // also you can put table name as string directly to list</pre>

Command line examples:

<pre class="cli-help">--exclude-tables Users,Roles,Permissions</pre>

JSON examples:

<pre class="cli-help">{ "schema": { "exclude-tables": [ "Users", { "name": "Roles", "schema": "dbo" } ] } } // Users and dbo.Roles tables ignored</pre>

<pre class="cli-help">{ "schema": { "exclude-tables": [ { "regex": "^audit_.+$", "schema": "dbo" } ] } } // all tables starting from audit_ prefix ignored</pre>

<a id="option-include-views"></a>

### \-\-include-views

only load views with specified name(s)

- Type: comma-separated list (an array in JSON); each item is a name, or an object with a name or a regular expression in JSON
- JSON property: <code>schema.include-views</code>
- Cannot be used with [\-\-exclude-views](#option-exclude-views)

<pre class="cli-help">Provided view names should have same casing as actual view name in database. Specifying this option in command line has several limitations and it is recommended to use JSON for it instead:
  - there is no way to specify schema name for view;
  - view name cannot have comma (,) as it is used as list separator;
  - only exact match possible;
JSON allows you to specify more options:
  - view schema (schema property);
  - regular expression (regex property) instead of exact view name (name property).
JSON list element schema:
{
    "name"  : string  // view name
    "schema": string? // view schema (optional)
}
|
{
    "regex" : string  // view name matching regular expression
    "schema": string? // view schema (optional)
}
|
string // also you can put view name as string directly to list</pre>

Command line examples:

<pre class="cli-help">--include-views Users,Roles,Permissions</pre>

JSON examples:

<pre class="cli-help">{ "schema": { "include-views": [ "Users", { "name": "Roles", "schema": "dbo" } ] } } // Users and dbo.Roles views</pre>

<pre class="cli-help">{ "schema": { "include-views": [ { "regex": "^audit_.+$", "schema": "dbo" } ] } } // all views starting from audit_ prefix</pre>

<a id="option-exclude-views"></a>

### \-\-exclude-views

skip load of views with specified name(s)

- Type: comma-separated list (an array in JSON); each item is a name, or an object with a name or a regular expression in JSON
- JSON property: <code>schema.exclude-views</code>
- Cannot be used with [\-\-include-views](#option-include-views)

<pre class="cli-help">Provided view names should have same casing as actual view name in database. Specifying this option in command line has several limitations and it is recommended to use JSON for it instead:
  - there is no way to specify schema name for view;
  - view name cannot have comma (,) as it is used as list separator;
  - only exact match possible;
JSON allows you to specify more options:
  - view schema (schema property);
  - regular expression (regex property) instead of exact view name (name property).
JSON list element schema:
{
    "name"  : string  // view name
    "schema": string? // view schema (optional)
}
|
{
    "regex" : string  // view name matching regular expression
    "schema": string? // view schema (optional)
}
|
string // also you can put view name as string directly to list</pre>

Command line examples:

<pre class="cli-help">--exclude-views Users,Roles,Permissions</pre>

JSON examples:

<pre class="cli-help">{ "schema": { "exclude-views": [ "Users", { "name": "Roles", "schema": "dbo" } ] } } // Users and dbo.Roles views ignored</pre>

<pre class="cli-help">{ "schema": { "exclude-views": [ { "regex": "^audit_.+$", "schema": "dbo" } ] } } // all views starting from audit_ prefix ignored</pre>

<a id="option-procedures-with-schema"></a>

### \-\-procedures-with-schema

only load schema for stored procedures with specified name(s)

- Type: comma-separated list (an array in JSON); each item is a name, or an object with a name or a regular expression in JSON
- JSON property: <code>schema.procedures-with-schema</code>
- Cannot be used with [\-\-procedures-without-schema](#option-procedures-without-schema)

<pre class="cli-help">Provided stored procedure names should have same casing as actual procedure name in database. Specifying this option in command line has several limitations and it is recommended to use JSON for it instead:
  - there is no way to specify schema name for procedure;
  - procedure name cannot have comma (,) as it is used as list separator;
  - only exact match possible;
JSON allows you to specify more options:
  - procedure schema (schema property);
  - regular expression (regex property) instead of exact procedure name (name property).
JSON list element schema:
{
    "name"  : string  // stored procedure name
    "schema": string? // stored procedure schema (optional)
}
|
{
    "regex" : string  // stored procedure name matching regular expression
    "schema": string? // stored procedure schema (optional)
}
|
string // also you can put procedure name as string directly to list</pre>

Command line examples:

<pre class="cli-help">--procedures-with-schema GetUsers,GetRoles,LoadPermissions</pre>

JSON examples:

<pre class="cli-help">{ "schema": { "procedures-with-schema": [ "GetUsers", { "name": "LoadPermissions", "schema": "dbo" } ] } } // GetUsers and dbo.LoadPermissions procedures</pre>

<pre class="cli-help">{ "schema": { "procedures-with-schema": [ { "regex": "^Load.+$", "schema": "dbo" } ] } } // all procedures starting from Load prefix</pre>

<a id="option-procedures-without-schema"></a>

### \-\-procedures-without-schema

skip load of schema for stored procedures with specified name(s)

- Type: comma-separated list (an array in JSON); each item is a name, or an object with a name or a regular expression in JSON
- JSON property: <code>schema.procedures-without-schema</code>
- Cannot be used with [\-\-procedures-with-schema](#option-procedures-with-schema)

<pre class="cli-help">Provided stored procedure names should have same casing as actual procedure name in database. Specifying this option in command line has several limitations and it is recommended to use JSON for it instead:
  - there is no way to specify schema name for procedure;
  - procedure name cannot have comma (,) as it is used as list separator;
  - only exact match possible;
JSON allows you to specify more options:
  - procedure schema (schema property);
  - regular expression (regex property) instead of exact procedure name (name property).
JSON list element schema:
{
    "name"  : string  // stored procedure name
    "schema": string? // stored procedure schema (optional)
}
|
{
    "regex" : string  // stored procedure name matching regular expression
    "schema": string? // stored procedure schema  (optional)
}
|
string // also you can put procedure name as string directly to list</pre>

Command line examples:

<pre class="cli-help">--procedures-without-schema FormatAllDrives,DropAllTables</pre>

JSON examples:

<pre class="cli-help">{ "schema": { "procedures-without-schema": [ "DropAllTables", { "name": "FormatAllDrives", "schema": "dbo" } ] } } // DropAllTables and dbo.FormatAllDrives procedures schema not loaded</pre>

<pre class="cli-help">{ "schema": { "procedures-without-schema": [ { "regex": "^Delete.+$", "schema": "dbo" } ] } } // all procedures starting from Delete prefix</pre>

<a id="option-include-stored-procedures"></a>

### \-\-include-stored-procedures

only load stored procedures with specified name(s)

- Type: comma-separated list (an array in JSON); each item is a name, or an object with a name or a regular expression in JSON
- JSON property: <code>schema.include-stored-procedures</code>
- Cannot be used with [\-\-exclude-stored-procedures](#option-exclude-stored-procedures)

<pre class="cli-help">Provided stored procedures names should have same casing as actual procedure name in database. Specifying this option in command line has several limitations and it is recommended to use JSON for it instead:
  - there is no way to specify schema name for stored procedure;
  - stored procedure name cannot have comma (,) as it is used as list separator;
  - only exact match possible;
JSON allows you to specify more options:
  - stored procedure schema (schema property);
  - regular expression (regex property) instead of exact stored procedure name (name property).
JSON list element schema:
{
    "name"  : string  // stored procedure name
    "schema": string? // stored procedure schema (optional)
}
|
{
    "regex" : string  // stored procedure name matching regular expression
    "schema": string? // stored procedure schema (optional)
}
|
string // also you can put stored procedure name as string directly to list</pre>

Command line examples:

<pre class="cli-help">--include-stored-procedures GetUsers,GetRoles,LoadPermissions</pre>

JSON examples:

<pre class="cli-help">{ "schema": { "include-stored-procedures": [ "ActiveUsers", { "name": "InactiveUsers", "schema": "dbo" } ] } } // ActiveUsers and dbo.InactiveUsers procedures</pre>

<pre class="cli-help">{ "schema": { "include-stored-procedures": [ { "regex": "^Query.+$", "schema": "dbo" } ] } } // all stored procedures starting from Query prefix</pre>

<a id="option-exclude-stored-procedures"></a>

### \-\-exclude-stored-procedures

skip load of stored procedures with specified name(s)

- Type: comma-separated list (an array in JSON); each item is a name, or an object with a name or a regular expression in JSON
- JSON property: <code>schema.exclude-stored-procedures</code>
- Cannot be used with [\-\-include-stored-procedures](#option-include-stored-procedures)

<pre class="cli-help">Provided stored procedures names should have same casing as actual procedure name in database. Specifying this option in command line has several limitations and it is recommended to use JSON for it instead:
  - there is no way to specify schema name for stored procedure;
  - stored procedure name cannot have comma (,) as it is used as list separator;
  - only exact match possible;
JSON allows you to specify more options:
  - stored procedure schema (schema property);
  - regular expression (regex property) instead of exact stored procedure name (name property).
JSON list element schema:
{
    "name"  : string  // stored procedure name
    "schema": string? // stored procedure schema (optional)
}
|
{
    "regex" : string  // stored procedure name matching regular expression
    "schema": string? // stored procedure schema  (optional)
}
|
string // also you can put stored procedure name as string directly to list</pre>

Command line examples:

<pre class="cli-help">--exclude-stored-procedures GetUsers,GetRoles,LoadPermissions</pre>

JSON examples:

<pre class="cli-help">{ "schema": { "exclude-stored-procedures": [ "TestProcedure", { "name": "CheckDb", "schema": "dbo" } ] } } // TestProcedure and dbo.CheckDb procedures ignored</pre>

<pre class="cli-help">{ "schema": { "exclude-stored-procedures": [ { "regex": "^Audit.+$", "schema": "dbo" } ] } } // all stored procedures starting from Audit prefix ignored</pre>

<a id="option-include-table-functions"></a>

### \-\-include-table-functions

only load table functions with specified name(s)

- Type: comma-separated list (an array in JSON); each item is a name, or an object with a name or a regular expression in JSON
- JSON property: <code>schema.include-table-functions</code>
- Cannot be used with [\-\-exclude-table-functions](#option-exclude-table-functions)

<pre class="cli-help">Provided table functions names should have same casing as actual function name in database. Specifying this option in command line has several limitations and it is recommended to use JSON for it instead:
  - there is no way to specify schema name for table function;
  - table function name cannot have comma (,) as it is used as list separator;
  - only exact match possible;
JSON allows you to specify more options:
  - table function schema (schema property);
  - regular expression (regex property) instead of exact table function name (name property).
JSON list element schema:
{
    "name"  : string  // table function name
    "schema": string? // table function schema (optional)
}
|
{
    "regex" : string  // table function name matching regular expression
    "schema": string? // table function schema (optional)
}
|
string // also you can put table function name as string directly to list</pre>

Command line examples:

<pre class="cli-help">--include-table-functions GetUsers,GetRoles,LoadPermissions</pre>

JSON examples:

<pre class="cli-help">{ "schema": { "include-table-functions": [ "ActiveUsers", { "name": "InactiveUsers", "schema": "dbo" } ] } } // ActiveUsers and dbo.InactiveUsers functions</pre>

<pre class="cli-help">{ "schema": { "include-table-functions": [ { "regex": "^Query.+$", "schema": "dbo" } ] } } // all table functions starting from Query prefix</pre>

<a id="option-exclude-table-functions"></a>

### \-\-exclude-table-functions

skip load of table functions with specified name(s)

- Type: comma-separated list (an array in JSON); each item is a name, or an object with a name or a regular expression in JSON
- JSON property: <code>schema.exclude-table-functions</code>
- Cannot be used with [\-\-include-table-functions](#option-include-table-functions)

<pre class="cli-help">Provided table functions names should have same casing as actual function name in database. Specifying this option in command line has several limitations and it is recommended to use JSON for it instead:
  - there is no way to specify schema name for table function;
  - table function name cannot have comma (,) as it is used as list separator;
  - only exact match possible;
JSON allows you to specify more options:
  - table function schema (schema property);
  - regular expression (regex property) instead of exact table function name (name property).
JSON list element schema:
{
    "name"  : string  // table function name
    "schema": string? // table function schema (optional)
}
|
{
    "regex" : string  // table function name matching regular expression
    "schema": string? // table function schema  (optional)
}
|
string // also you can put table function name as string directly to list</pre>

Command line examples:

<pre class="cli-help">--exclude-table-functions GetUsers,GetRoles,LoadPermissions</pre>

JSON examples:

<pre class="cli-help">{ "schema": { "exclude-table-functions": [ "TestFunction", { "name": "CheckDb", "schema": "dbo" } ] } } // TestFunction and dbo.CheckDb functions ignored</pre>

<pre class="cli-help">{ "schema": { "exclude-table-functions": [ { "regex": "^Audit.+$", "schema": "dbo" } ] } } // all table functions starting from Audit prefix ignored</pre>

<a id="option-include-scalar-functions"></a>

### \-\-include-scalar-functions

only load scalar functions with specified name(s)

- Type: comma-separated list (an array in JSON); each item is a name, or an object with a name or a regular expression in JSON
- JSON property: <code>schema.include-scalar-functions</code>
- Cannot be used with [\-\-exclude-scalar-functions](#option-exclude-scalar-functions)

<pre class="cli-help">Provided scalar functions names should have same casing as actual function name in database. Specifying this option in command line has several limitations and it is recommended to use JSON for it instead:
  - there is no way to specify schema name for scalar function;
  - scalar function name cannot have comma (,) as it is used as list separator;
  - only exact match possible;
JSON allows you to specify more options:
  - scalar function schema (schema property);
  - regular expression (regex property) instead of exact scalar function name (name property).
JSON list element schema:
{
    "name"  : string  // scalar function name
    "schema": string? // scalar function schema (optional)
}
|
{
    "regex" : string  // scalar function name matching regular expression
    "schema": string? // scalar function schema (optional)
}
|
string // also you can put scalar function name as string directly to list</pre>

Command line examples:

<pre class="cli-help">--include-scalar-functions GetUsers,GetRoles,LoadPermissions</pre>

JSON examples:

<pre class="cli-help">{ "schema": { "include-scalar-functions": [ "ActiveUsers", { "name": "InactiveUsers", "schema": "dbo" } ] } } // ActiveUsers and dbo.InactiveUsers functions</pre>

<pre class="cli-help">{ "schema": { "include-scalar-functions": [ { "regex": "^Query.+$", "schema": "dbo" } ] } } // all scalar functions starting from Query prefix</pre>

<a id="option-exclude-scalar-functions"></a>

### \-\-exclude-scalar-functions

skip load of scalar functions with specified name(s)

- Type: comma-separated list (an array in JSON); each item is a name, or an object with a name or a regular expression in JSON
- JSON property: <code>schema.exclude-scalar-functions</code>
- Cannot be used with [\-\-include-scalar-functions](#option-include-scalar-functions)

<pre class="cli-help">Provided scalar functions names should have same casing as actual function name in database. Specifying this option in command line has several limitations and it is recommended to use JSON for it instead:
  - there is no way to specify schema name for scalar function;
  - scalar function name cannot have comma (,) as it is used as list separator;
  - only exact match possible;
JSON allows you to specify more options:
  - scalar function schema (schema property);
  - regular expression (regex property) instead of exact scalar function name (name property).
JSON list element schema:
{
    "name"  : string  // scalar function name
    "schema": string? // scalar function schema (optional)
}
|
{
    "regex" : string  // scalar function name matching regular expression
    "schema": string? // scalar function schema  (optional)
}
|
string // also you can put scalar function name as string directly to list</pre>

Command line examples:

<pre class="cli-help">--exclude-scalar-functions GetUsers,GetRoles,LoadPermissions</pre>

JSON examples:

<pre class="cli-help">{ "schema": { "exclude-scalar-functions": [ "TestFunction", { "name": "CheckDb", "schema": "dbo" } ] } } // TestFunction and dbo.CheckDb functions ignored</pre>

<pre class="cli-help">{ "schema": { "exclude-scalar-functions": [ { "regex": "^Audit.+$", "schema": "dbo" } ] } } // all scalar functions starting from Audit prefix ignored</pre>

<a id="option-include-aggregate-functions"></a>

### \-\-include-aggregate-functions

only load aggregate functions with specified name(s)

- Type: comma-separated list (an array in JSON); each item is a name, or an object with a name or a regular expression in JSON
- JSON property: <code>schema.include-aggregate-functions</code>
- Cannot be used with [\-\-exclude-aggregate-functions](#option-exclude-aggregate-functions)

<pre class="cli-help">Provided aggregate functions names should have same casing as actual function name in database. Specifying this option in command line has several limitations and it is recommended to use JSON for it instead:
  - there is no way to specify schema name for aggregate function;
  - aggregate function name cannot have comma (,) as it is used as list separator;
  - only exact match possible;
JSON allows you to specify more options:
  - aggregate function schema (schema property);
  - regular expression (regex property) instead of exact aggregate function name (name property).
JSON list element schema:
{
    "name"  : string  // aggregate function name
    "schema": string? // aggregate function schema (optional)
}
|
{
    "regex" : string  // aggregate function name matching regular expression
    "schema": string? // aggregate function schema (optional)
}
|
string // also you can put aggregate function name as string directly to list</pre>

Command line examples:

<pre class="cli-help">--include-aggregate-functions GetUsers,GetRoles,LoadPermissions</pre>

JSON examples:

<pre class="cli-help">{ "schema": { "include-aggregate-functions": [ "ActiveUsers", { "name": "InactiveUsers", "schema": "dbo" } ] } } // ActiveUsers and dbo.InactiveUsers functions</pre>

<pre class="cli-help">{ "schema": { "include-aggregate-functions": [ { "regex": "^Query.+$", "schema": "dbo" } ] } } // all aggregate functions starting from Query prefix</pre>

<a id="option-exclude-aggregate-functions"></a>

### \-\-exclude-aggregate-functions

skip load of aggregate functions with specified name(s)

- Type: comma-separated list (an array in JSON); each item is a name, or an object with a name or a regular expression in JSON
- JSON property: <code>schema.exclude-aggregate-functions</code>
- Cannot be used with [\-\-include-aggregate-functions](#option-include-aggregate-functions)

<pre class="cli-help">Provided aggregate functions names should have same casing as actual function name in database. Specifying this option in command line has several limitations and it is recommended to use JSON for it instead:
  - there is no way to specify schema name for aggregate function;
  - aggregate function name cannot have comma (,) as it is used as list separator;
  - only exact match possible;
JSON allows you to specify more options:
  - aggregate function schema (schema property);
  - regular expression (regex property) instead of exact aggregate function name (name property).
JSON list element schema:
{
    "name"  : string  // aggregate function name
    "schema": string? // aggregate function schema (optional)
}
|
{
    "regex" : string  // aggregate function name matching regular expression
    "schema": string? // aggregate function schema  (optional)
}
|
string // also you can put aggregate function name as string directly to list</pre>

Command line examples:

<pre class="cli-help">--exclude-aggregate-functions GetUsers,GetRoles,LoadPermissions</pre>

JSON examples:

<pre class="cli-help">{ "schema": { "exclude-aggregate-functions": [ "TestFunction", { "name": "CheckDb", "schema": "dbo" } ] } } // TestFunction and dbo.CheckDb functions ignored</pre>

<pre class="cli-help">{ "schema": { "exclude-aggregate-functions": [ { "regex": "^Audit.+$", "schema": "dbo" } ] } } // all aggregate functions starting from Audit prefix ignored</pre>

## Data Model

data model configuration

<a id="option-include-db-name"></a>

### \-\-include-db-name

include database name into generated mappings

- Type: true or false
- JSON property: <code>dataModel.include-db-name</code>
- Default: <code>false</code>

<a id="option-include-default-schema-name"></a>

### \-\-include-default-schema-name

include default schema(s) name into generated mappings

- Type: true or false
- JSON property: <code>dataModel.include-default-schema-name</code>
- Default: <code>false</code>
- Default in T4 mode: <code>true</code>

<a id="option-metadata"></a>

### \-\-metadata

specify type of generated metadata

- Type: one of the values below
- JSON property: <code>dataModel.metadata</code>
- Default: <code>attributes</code>

Values:

- <code>none</code>: don't emit metadata for model
- <code>attributes</code>: annotate model with mapping attributes
- <code>fluent</code>: annotate model using fluent mapping

<a id="option-base-entity"></a>

### \-\-base-entity

base class for generated entities

- Type: string
- JSON property: <code>dataModel.base-entity</code>
- C\# only

Command line examples:

<pre class="cli-help">--base-entity My.Namespace.MyBaseEntity</pre>

<pre class="cli-help">--base-entity My.Namespace.ParentClass+MyBaseNestedEntity</pre>

JSON examples:

<pre class="cli-help">{ "dataModel": { "base-entity": "My.Namespace.MyBaseEntity" } }</pre>

<pre class="cli-help">{ "dataModel": { "base-entity": "My.Namespace.ParentClass+MyBaseNestedEntity" } }</pre>

<a id="option-include-datatype"></a>

### \-\-include-datatype

include DataType enum value to column mappings

- Type: true or false
- JSON property: <code>dataModel.include-datatype</code>
- Default: <code>false</code>

<a id="option-include-db-type"></a>

### \-\-include-db-type

include database type to column mappings

- Type: true or false
- JSON property: <code>dataModel.include-db-type</code>
- Default: <code>false</code>

<a id="option-include-length"></a>

### \-\-include-length

include database type length/size to column mappings

- Type: true or false
- JSON property: <code>dataModel.include-length</code>
- Default: <code>false</code>

<a id="option-include-precision"></a>

### \-\-include-precision

include database type precision to column mappings

- Type: true or false
- JSON property: <code>dataModel.include-precision</code>
- Default: <code>false</code>

<a id="option-include-scale"></a>

### \-\-include-scale

include database type scale to column mappings

- Type: true or false
- JSON property: <code>dataModel.include-scale</code>
- Default: <code>false</code>

<a id="option-sqlserver-decimal-overflow-protection"></a>

### \-\-sqlserver-decimal-overflow-protection

include GetSqlDecimal attribute for SQL Server decimal columns with precision or scale outside CLR decimal limits

- Type: true or false
- JSON property: <code>dataModel.sqlserver-decimal-overflow-protection</code>
- Default: <code>false</code>

<a id="option-include-db-info"></a>

### \-\-include-db-info

generate comment on data context with database information

- Type: true or false
- JSON property: <code>dataModel.include-db-info</code>
- Default: <code>false</code>

Information includes database name, data source and server version (when database provider expose this information).

<a id="option-add-default-ctor"></a>

### \-\-add-default-ctor

generate default constructor on data context

- Type: true or false
- JSON property: <code>dataModel.add-default-ctor</code>
- C\# only; F\# accepts only <code>false</code>
- Default: <code>true</code>

<a id="option-add-configuration-ctor"></a>

### \-\-add-configuration-ctor

generate data context constructor with configuration name parameter

- Type: true or false
- JSON property: <code>dataModel.add-configuration-ctor</code>
- C\# only; F\# accepts only <code>false</code>
- Default: <code>true</code>

Constructor example: public MyDataContext(string context) \{ ... \}

<a id="option-add-options-ctor"></a>

### \-\-add-options-ctor

generate data context constructor with options parameter

- Type: true or false
- JSON property: <code>dataModel.add-options-ctor</code>
- C\# only; F\# accepts only <code>false</code>
- Default: <code>false</code>
- Default in T4 mode: <code>true</code>

Constructor example: public MyDataContext(DataOptions options) \{ ... \}

<a id="option-add-typed-options-ctor"></a>

### \-\-add-typed-options-ctor

generate data context constructor with generic options parameter

- Type: true or false
- JSON property: <code>dataModel.add-typed-options-ctor</code>
- C\# only; F\# accepts only <code>true</code>
- Default: <code>true</code>

Constructor example: public MyDataContext(DataOptions\<MyDataContext\> options) \{ ... \}

<a id="option-context-name"></a>

### \-\-context-name

class name for generated data context

- Type: string
- JSON property: <code>dataModel.context-name</code>

When not specified, the database name with the "DB" suffix is used. When the database name is not available, "MyDataContext" is used

<a id="option-base-context"></a>

### \-\-base-context

base class for generated data context

- Type: string
- JSON property: <code>dataModel.base-context</code>
- Default: <code>LinqToDB.Data.DataConnection</code>

Command line examples:

<pre class="cli-help">--base-context LinqToDB.DataContext</pre>

JSON examples:

<pre class="cli-help">{ "dataModel": { "base-context": "LinqToDB.DataContext" } }</pre>

<a id="option-context-modifier"></a>

### \-\-context-modifier

access modifier for generated data context

- Type: one of the values below
- JSON property: <code>dataModel.context-modifier</code>
- Default: <code>public</code>

Values:

- <code>private</code>: applies 'private' to data context class
- <code>internal</code>: applies 'internal' to data context class
- <code>public</code>: applies 'public' to data context class

Command line examples:

<pre class="cli-help">--context-modifier internal</pre>

JSON examples:

<pre class="cli-help">{ "dataModel": { "context-modifier": "internal" } }</pre>

<a id="option-add-init-context"></a>

### \-\-add-init-context

generate InitDataContext partial method on data context for custom context setup

- Type: true or false
- JSON property: <code>dataModel.add-init-context</code>
- C\# only; F\# accepts only <code>false</code>
- Default: <code>true</code>

<a id="option-add-static-init-context"></a>

### \-\-add-static-init-context

generate StaticInitDataContext partial method on data context for custom context setup

- Type: true or false
- JSON property: <code>dataModel.add-static-init-context</code>
- C\# only; F\# accepts only <code>false</code>
- Default: <code>false</code>

Method will be called from generated context's static constructor after all other code. Enabling this option will force static constructor generation.

<a id="option-add-associations"></a>

### \-\-add-associations

generate association properties on entities

- Type: true or false
- JSON property: <code>dataModel.add-associations</code>
- Default: <code>true</code>

<a id="option-add-association-extensions"></a>

### \-\-add-association-extensions

generate association extension methods for entities

- Type: true or false
- JSON property: <code>dataModel.add-association-extensions</code>
- C\# only; F\# accepts only <code>false</code>
- Default: <code>false</code>

<a id="option-association-collection"></a>

### \-\-association-collection

collection type to use for many-sided associations

- Type: string
- JSON property: <code>dataModel.association-collection</code>
- Default: <code>System.Collections.Generic.IEnumerable\<\></code>

Should be open-generic type with one parameter or \[\] for array

Command line examples:

<pre class="cli-help">--association-collection []</pre>

<pre class="cli-help">--association-collection System.Collections.Generic.List&lt;&gt;</pre>

JSON examples:

<pre class="cli-help">{ "dataModel": { "association-collection": "[]" } }</pre>

<pre class="cli-help">{ "dataModel": { "association-collection": "System.Collections.Generic.List&lt;&gt;" } }</pre>

<a id="option-reuse-entities-in-procedures"></a>

### \-\-reuse-entities-in-procedures

allows use of entity mapping for return type of stored procedure/table function

- Type: true or false
- JSON property: <code>dataModel.reuse-entities-in-procedures</code>
- Default: <code>true</code>

When procedure/function schema has same columns (by name, type and nullability) as known table/view entity, this option allows to use entity mapping for procedure/function return type. Otherwise separate mapping class will be generated for specific procedure/function.

<a id="option-table-function-returns-table"></a>

### \-\-table-function-returns-table

table functions use ITable\<T\> as return type, otherwise IQueryable\<T\> type used

- Type: true or false
- JSON property: <code>dataModel.table-function-returns-table</code>
- Default: <code>false</code>
- Default in T4 mode: <code>true</code>

<a id="option-emit-schema-errors"></a>

### \-\-emit-schema-errors

generate \#error pragma for stored procedures and table functions with schema load errors

- Type: true or false
- JSON property: <code>dataModel.emit-schema-errors</code>
- C\# only; F\# accepts only <code>false</code>
- Default: <code>false</code>

<a id="option-procedure-types"></a>

### \-\-procedure-types

enables generation of sync and async versions of stored procedure mapping

- Type: comma-separated list (an array in JSON) of the values below
- JSON property: <code>dataModel.procedure-types</code>
- Default: <code>sync</code>, <code>async</code>
- Default in T4 mode: <code>sync</code>

Values:

- <code>sync</code>: generate sync stored procedure call mappings
- <code>async</code>: generate async stored procedure call mappings

<a id="option-skip-procedures-with-schema-errors"></a>

### \-\-skip-procedures-with-schema-errors

skips mapping generation for stored procedure with schema load errors, otherwise generate mapping without result table

- Type: true or false
- JSON property: <code>dataModel.skip-procedures-with-schema-errors</code>
- Default: <code>false</code>
- Default in T4 mode: <code>true</code>

<a id="option-procedure-returns-list"></a>

### \-\-procedure-returns-list

use List\<T\> for stored procedure return dataset, otherwise IEnumerable\<T\> used

- Type: true or false
- JSON property: <code>dataModel.procedure-returns-list</code>
- Default: <code>false</code>

<a id="option-add-db-type-to-procedures"></a>

### \-\-add-db-type-to-procedures

include database type to stored procedure parameters

- Type: true or false
- JSON property: <code>dataModel.add-db-type-to-procedures</code>
- Default: <code>false</code>

<a id="option-schema-as-type"></a>

### \-\-schema-as-type

generate non-default schemas' code nested into separate class

- Type: true or false
- JSON property: <code>dataModel.schema-as-type</code>
- Default: <code>true</code>
- Default in T4 mode: <code>false</code>

<a id="option-equatable-entities"></a>

### \-\-equatable-entities

entity classes will implement IEquatable\<T\> interface using primary key column(s) for identity calculation. Requires reference to linq2db.Tools nuget from generated code.

- Type: true or false
- JSON property: <code>dataModel.equatable-entities</code>
- Default: <code>false</code>

<a id="option-find-methods"></a>

### \-\-find-methods

enable generation of extension methods to access entity by primary key

- Type: comma-separated list (an array in JSON) of the values below
- JSON property: <code>dataModel.find-methods</code>
- Default: <code>sync-pk-table</code>, <code>async-pk-table</code>
- Default in T4 mode: <code>sync-pk-table</code>

Values:

- <code>none</code>: disable generation of Find extensions. Cannot be used with other values
- <code>sync-pk-table</code>: generate sync entity load extension  on table object      with primary key parameters: Entity?            Find     (this ITable\<Entity\> table, pk\_fields)
- <code>async-pk-table</code>: generate async entity load extension on table object      with primary key parameters: Task\<Entity?\>      FindAsync(this ITable\<Entity\> table, pk\_fields, CancellationToken)
- <code>query-pk-table</code>: generate entity query extension      on table object      with primary key parameters: IQueryable\<Entity\> FindQuery(this ITable\<Entity\> table, pk\_fields)
- <code>sync-pk-context</code>: generate sync entity load extension  on generated context with primary key parameters: Entity?            Find     (this DataContext    db   , pk\_fields)
- <code>async-pk-context</code>: generate async entity load extension on generated context with primary key parameters: Task\<Entity?\>      FindAsync(this DataContext    db   , pk\_fields, CancellationToken)
- <code>query-pk-context</code>: generate entity query extension      on generated context with primary key parameters: IQueryable\<Entity\> FindQuery(this DataContext    db   , pk\_fields)
- <code>sync-entity-table</code>: generate sync entity load extension  on table object      with entity parameter      : Entity?            Find     (this ITable\<Entity\> table, Entity row)
- <code>async-entity-table</code>: generate async entity load extension on table object      with entity parameter      : Task\<Entity?\>      FindAsync(this ITable\<Entity\> table, Entity row, CancellationToken)
- <code>query-entity-table</code>: generate entity query extension      on table object      with entity parameter      : IQueryable\<Entity\> FindQuery(this ITable\<Entity\> table, Entity row)
- <code>sync-entity-context</code>: generate sync entity load extension  on generated context with entity parameter      : Entity?            Find     (this DataContext    db   , Entity row)
- <code>async-entity-context</code>: generate async entity load extension on generated context with entity parameter      : Task\<Entity?\>      FindAsync(this DataContext    db   , Entity row, CancellationToken)
- <code>query-entity-context</code>: generate entity query extension      on generated context with entity parameter      : IQueryable\<Entity\> FindQuery(this DataContext    db   , Entity row)

<a id="option-order-find-parameters-by-ordinal"></a>

### \-\-order-find-parameters-by-ordinal

use primary key column ordinal to order Find() extension method parameters (composite primary key only)

- Type: true or false
- JSON property: <code>dataModel.order-find-parameters-by-ordinal</code>
- Default: <code>true</code>
- Default in T4 mode: <code>false</code>

<a id="option-partial-entities"></a>

### \-\-partial-entities

when set to true, generates partial class modifier on entity mapping classes

- Type: true or false
- JSON property: <code>dataModel.partial-entities</code>
- C\# only; F\# accepts only <code>false</code>
- Default: <code>false</code>
- Default in T4 mode: <code>true</code>

<a id="option-schema-class-names"></a>

### \-\-schema-class-names

provides schema context class/property names for non-default schemas (used only when schema-as-type option is enabled)

- Type: comma-separated list of name=value pairs (an object in JSON)
- JSON property: <code>dataModel.schema-class-names</code>

Without this option schema name will be used as base name to generate schema context/property names. Specifying this option in command line has limitations and it is recommended to use JSON for it instead because names in CLI cannot contain comma (,) or equality (\=) characters, as they used as separators.

Command line examples:

<pre class="cli-help">--schema-class-names schema1=SchemaOne,schema2=SpecialSchema</pre>

JSON examples:

<pre class="cli-help">{ "dataModel": { "schema-class-names": { "schema1": "SchemaOne", "schema2": "SpecialSchema" } } }</pre>

<a id="option-fluent-entity-type-helpers"></a>

### \-\-fluent-entity-type-helpers

Enables generation of entity builder extension method calls for each fluent entity builder.

- Type: comma-separated list (an array in JSON); each item is a string
- JSON property: <code>dataModel.fluent-entity-type-helpers</code>

<pre class="cli-help">Enabling this requires one or more extension methods, with same name, taking "this EntityMappingBuilder&lt;T&gt; builder" as first parameter and nullable entity value (passed as null) as second parameter. Entity parameter type could be specific or generic type.
E.g. following example defines two fluent mapping helpers:
 - ConfigureEntity is a set of methods, with entity parameter constrained to specific type or interface and optional fallback method to handle other types.
 - ConfigureAllEntities is a single method that accept any entity

static class CustomFluentExtensions
{
    // called for builder of specific entity type or its children only
	internal static EntityMappingBuilder&lt;T&gt; ConfigureEntity&lt;T&gt;(this EntityMappingBuilder&lt;T&gt; builder, Person? _) where T : Person =&gt; ...;
    // called for builder of entities with specific interface
	internal static EntityMappingBuilder&lt;T&gt; ConfigureEntity&lt;T&gt;(this EntityMappingBuilder&lt;T&gt; builder, Child? _) where T : IEntities =&gt; ...;
	// called for all other entities. As example it annotated with Obsolete attribute to catch new entities not covered by methods above in build-time
	[Obsolete("Define ConfigureEntity method for this entity type")]
	internal static EntityMappingBuilder&lt;T&gt; ConfigureEntity&lt;T&gt;(this EntityMappingBuilder&lt;T&gt; builder, T? _) where T : class =&gt; ...;

	// single method to call for all entity builder to perform generic configuration or dispatch entity configuration by type dynamically by method itself
	internal static EntityMappingBuilder&lt;T&gt; ConfigureAllEntities&lt;T&gt;(this EntityMappingBuilder&lt;T&gt; builder, T? _) where T : class =&gt; ...;
	}</pre>

<a id="option-data-context-class-name"></a>

### data-context-class-name

data context class naming options (for auto-generated names only)

- Type: object
- JSON property: <code>dataModel.data-context-class-name</code>
- Not allowed on the command line
- Properties and defaults: [Naming options](#naming-options)

<a id="option-entity-class-name"></a>

### entity-class-name

entity class naming options

- Type: object
- JSON property: <code>dataModel.entity-class-name</code>
- Not allowed on the command line
- Properties and defaults: [Naming options](#naming-options)

<a id="option-entity-column-property-name"></a>

### entity-column-property-name

entity column properties naming options

- Type: object
- JSON property: <code>dataModel.entity-column-property-name</code>
- Not allowed on the command line
- Properties and defaults: [Naming options](#naming-options)

<a id="option-entity-context-property-name"></a>

### entity-context-property-name

entity table access data context property naming options

- Type: object
- JSON property: <code>dataModel.entity-context-property-name</code>
- Not allowed on the command line
- Properties and defaults: [Naming options](#naming-options)

<a id="option-association-name"></a>

### association-name

association property or extension method naming options

- Type: object
- JSON property: <code>dataModel.association-name</code>
- Not allowed on the command line
- Properties and defaults: [Naming options](#naming-options)

<a id="option-association-single-backreference-name"></a>

### association-single-backreference-name

association backreference property or extension method naming options for single-record cardinality

- Type: object
- JSON property: <code>dataModel.association-single-backreference-name</code>
- Not allowed on the command line
- Properties and defaults: [Naming options](#naming-options)

<a id="option-association-multi-backreference-name"></a>

### association-multi-backreference-name

association backreference property or extension method naming options for multi-record cardinality

- Type: object
- JSON property: <code>dataModel.association-multi-backreference-name</code>
- Not allowed on the command line
- Properties and defaults: [Naming options](#naming-options)

<a id="option-proc-or-func-method-name"></a>

### proc-or-func-method-name

procedure or function method naming options

- Type: object
- JSON property: <code>dataModel.proc-or-func-method-name</code>
- Not allowed on the command line
- Properties and defaults: [Naming options](#naming-options)

<a id="option-proc-or-func-param-name"></a>

### proc-or-func-param-name

procedure or function method parameters naming options

- Type: object
- JSON property: <code>dataModel.proc-or-func-param-name</code>
- Not allowed on the command line
- Properties and defaults: [Naming options](#naming-options)

<a id="option-proc-or-func-result-class-name"></a>

### proc-or-func-result-class-name

procedure or table function custom result record mapping class naming options

- Type: object
- JSON property: <code>dataModel.proc-or-func-result-class-name</code>
- Not allowed on the command line
- Properties and defaults: [Naming options](#naming-options)

<a id="option-async-proc-multi-result-class-name"></a>

### async-proc-multi-result-class-name

<pre class="cli-help">results wrapper/holder class naming options for async signature of stored procedure with multiple results. E.g.
- procedure with one or more return, out or in-out parameters and rowcount value;
- procedure with one or more return, out or in-out parameters and result table.</pre>

- Type: object
- JSON property: <code>dataModel.async-proc-multi-result-class-name</code>
- Not allowed on the command line
- Properties and defaults: [Naming options](#naming-options)

<a id="option-async-proc-multi-result-property-name"></a>

### async-proc-multi-result-property-name

<pre class="cli-help">results wrapper/holder class properties naming options for async signature of stored procedure with multiple results. E.g.
- procedure with one or more return, out or in-out parameters and rowcount value;
- procedure with one or more return, out or in-out parameters and result table.</pre>

- Type: object
- JSON property: <code>dataModel.async-proc-multi-result-property-name</code>
- Not allowed on the command line
- Properties and defaults: [Naming options](#naming-options)

<a id="option-proc-or-func-result-property-name"></a>

### proc-or-func-result-property-name

procedure or table function custom result record column property naming options. You probably don't want to specify this option, as it used for field with private visibility.

- Type: object
- JSON property: <code>dataModel.proc-or-func-result-property-name</code>
- Not allowed on the command line
- Properties and defaults: [Naming options](#naming-options)

<a id="option-function-tuple-class-name"></a>

### function-tuple-class-name

tuple class naming options for scalar function with tuple return type

- Type: object
- JSON property: <code>dataModel.function-tuple-class-name</code>
- Not allowed on the command line
- Properties and defaults: [Naming options](#naming-options)

<a id="option-function-tuple-class-field-name"></a>

### function-tuple-class-field-name

tuple class field naming options for scalar function with tuple return type

- Type: object
- JSON property: <code>dataModel.function-tuple-class-field-name</code>
- Not allowed on the command line
- Properties and defaults: [Naming options](#naming-options)

<a id="option-schema-class-name"></a>

### schema-class-name

non-default schema wrapper class naming options

- Type: object
- JSON property: <code>dataModel.schema-class-name</code>
- Not allowed on the command line
- Properties and defaults: [Naming options](#naming-options)

<a id="option-schema-context-property-name"></a>

### schema-context-property-name

non-default schema context property in main context naming options

- Type: object
- JSON property: <code>dataModel.schema-context-property-name</code>
- Not allowed on the command line
- Properties and defaults: [Naming options](#naming-options)

<a id="option-find-parameter-name"></a>

### find-parameter-name

Find extension method parameters naming options

- Type: object
- JSON property: <code>dataModel.find-parameter-name</code>
- Not allowed on the command line
- Properties and defaults: [Naming options](#naming-options)

## Code Generation

code-generation options

<a id="option-nrt"></a>

### \-\-nrt

enable generation of nullable reference type annotations (C\# \`?\` / F\# \`\| null\`)

- Type: true or false
- JSON property: <code>code.nrt</code>
- Default: <code>true</code>

<a id="option-indent"></a>

### \-\-indent

code indent string

- Type: string
- JSON property: <code>code.indent</code>
- Default: <code>\\t</code>

<a id="option-new-line"></a>

### \-\-new-line

new line sequence, used by generated code

- Type: string
- JSON property: <code>code.new-line</code>
- Default: <code>value of Environment.NewLine</code>
- Default in T4 mode: <code>\\r\\n</code>

it is recommended to use json for this option, as passing new line characters in command line could be tricky

Command line examples:

<pre class="cli-help">--new-line "/*I'm newline*/"</pre>

JSON examples:

<pre class="cli-help">{ "code": { "new-line": "\r\n" } }</pre>

<a id="option-no-xmldoc-warn"></a>

### \-\-no-xmldoc-warn

suppress missing xml-doc warnings in generated code

- Type: true or false
- JSON property: <code>code.no-xmldoc-warn</code>
- C\# only
- Default: <code>true</code>

<a id="option-autogenerated"></a>

### \-\-autogenerated

marks code with \<auto-generated /\> comment

- Type: true or false
- JSON property: <code>code.autogenerated</code>
- Default: <code>true</code>

<a id="option-single-file"></a>

### \-\-single-file

generates all code in single file

- Type: true or false
- JSON property: <code>code.single-file</code>
- C\# only; F\# accepts only <code>true</code>
- Default: <code>false</code>
- Default in T4 mode: <code>true</code>

<a id="option-generated-suffix"></a>

### \-\-generated-suffix

adds ".generated.\<extension\>" suffix to generated files

- Type: true or false
- JSON property: <code>code.generated-suffix</code>
- Default: <code>false</code>

<a id="option-conflicts"></a>

### \-\-conflicts

specify namespaces and/or types that conflict with generated code

- Type: comma-separated list (an array in JSON); each item is a string
- JSON property: <code>code.conflicts</code>

If generated code has name conflict with other namespaces or types you define or reference in your code, you can pass those names to this method. Code generator will use this information to generate non-conflicting names.

Command line examples:

<pre class="cli-help">--conflicts My.Namespace.SomeType+ConflictingNestedType,Some.ConflictingNamespace.Or.Type</pre>

JSON examples:

<pre class="cli-help">{ "code": { "conflicts": ["My.Namespace.SomeType+ConflictingNestedType", "Some.ConflictingNamespace.Or.Type"] } }</pre>

<a id="option-header"></a>

### \-\-header

specify custom text for \<auto-generated /\> file header comment (when enabled)

- Type: string
- JSON property: <code>code.header</code>

When not specified, uses default linq2db header text.

<a id="option-namespace"></a>

### \-\-namespace

namespace name for generated code

- Short name: <code>\-n</code>
- Type: string
- JSON property: <code>code.namespace</code>
- Default: <code>DataModel</code>

## Naming options

<pre class="cli-help">Naming options could be specified only in JSON file and defined as object with following properties:
- case                             : string  : specify name casing (see values below)
    + "none"          : no casing applied to identifier
    + "pascal_case"   : identifier cased using PascalCase
    + "camel_case"    : identifier cased using camelCase
    + "snake_case"    : identifier cased using snake_case
    + "lower_case"    : identifier cased using lowercase
    + "upper_case"    : identifier cased using UPPERCASE
    + "t4_pluralized" : emulation of casing logic for pluralized names used by T4 templates (compat. option)
    + "t4"            : emulation of casing logic for non-pluralized names used by T4 templates (compat. option)
- pluralization                    : string  : specify name pluralization (see values below)
    + "none"                       : don't pluralize identifier
    + "singular"                   : singularize identifier
    + "plural"                     : pluralize identifier
    + "plural_multiple_characters" : pluralize identifier only when last word is longer than one character
- prefix                           : string? : optional name prefix
- suffix                           : string? : optional name suffix
- transformation                   : string  : base name transformation logic (see values below)
    + "none"                : no transformations applied, treat whole identifier as one word
    + "split_by_underscore" : split base name, got from database object name, into separate words by underscore (_)
    + "association"         : emulation of identifier generation logic for association name used by T4 templates (compat. option)
- pluralize_if_ends_with_word_only : bool    : when set, pluralization not applied if name ends with non-word (e.g. with digit)
- ignore_all_caps                  : bool    : when set, casing not applied to names that contain only uppercase letters
- max_uppercase_word_length        : integer : words in uppercase, not longer than this length (2 or more), keep their casing, e.g. ID
If you don't specify some property, CLI will use default value for current option. This allows you to override only some properties without need to specify all properties.</pre>

JSON examples:

<pre class="cli-help">{
  "dataModel":
  {
    "data-context-class-name":
    {
      "case"         : "pascal_case",
      "pluralization": "singular",
      "suffix"       : "Record"
    }
  }
}</pre>

Defaults of every naming option. A property that is not listed is off: `none`, `false` or not set.

| Option | Default | Default in T4 mode |
| --- | --- | --- |
| [data-context-class-name](#option-data-context-class-name) | case: <code>pascal\_case</code><br>transformation: <code>split\_by\_underscore</code> | case: <code>pascal\_case</code><br>transformation: <code>split\_by\_underscore</code> |
| [entity-class-name](#option-entity-class-name) | case: <code>pascal\_case</code><br>pluralization: <code>singular</code><br>transformation: <code>split\_by\_underscore</code><br>pluralize\_if\_ends\_with\_word\_only: <code>true</code> | case: <code>t4</code><br>pluralization: <code>singular</code><br>transformation: <code>split\_by\_underscore</code><br>pluralize\_if\_ends\_with\_word\_only: <code>true</code> |
| [entity-column-property-name](#option-entity-column-property-name) | case: <code>pascal\_case</code><br>transformation: <code>split\_by\_underscore</code> | case: <code>t4</code><br>transformation: <code>split\_by\_underscore</code><br>max\_uppercase\_word\_length: <code>2</code> |
| [entity-context-property-name](#option-entity-context-property-name) | case: <code>pascal\_case</code><br>pluralization: <code>plural\_multiple\_characters</code><br>transformation: <code>split\_by\_underscore</code><br>pluralize\_if\_ends\_with\_word\_only: <code>true</code> | case: <code>t4\_pluralized</code><br>pluralization: <code>plural\_multiple\_characters</code><br>transformation: <code>split\_by\_underscore</code><br>pluralize\_if\_ends\_with\_word\_only: <code>true</code> |
| [association-name](#option-association-name) | case: <code>pascal\_case</code><br>transformation: <code>association</code> | case: <code>pascal\_case</code><br>transformation: <code>association</code> |
| [association-single-backreference-name](#option-association-single-backreference-name) | case: <code>pascal\_case</code><br>transformation: <code>association</code> | case: <code>pascal\_case</code><br>transformation: <code>association</code> |
| [association-multi-backreference-name](#option-association-multi-backreference-name) | case: <code>pascal\_case</code><br>pluralization: <code>plural\_multiple\_characters</code><br>transformation: <code>association</code> | case: <code>pascal\_case</code><br>pluralization: <code>plural\_multiple\_characters</code><br>transformation: <code>association</code> |
| [proc-or-func-method-name](#option-proc-or-func-method-name) | case: <code>pascal\_case</code><br>transformation: <code>split\_by\_underscore</code> | case: <code>pascal\_case</code><br>transformation: <code>split\_by\_underscore</code> |
| [proc-or-func-param-name](#option-proc-or-func-param-name) | case: <code>camel\_case</code><br>transformation: <code>split\_by\_underscore</code> | case: <code>camel\_case</code><br>transformation: <code>split\_by\_underscore</code> |
| [proc-or-func-result-class-name](#option-proc-or-func-result-class-name) | case: <code>pascal\_case</code><br>suffix: <code>Result</code><br>transformation: <code>split\_by\_underscore</code> | case: <code>pascal\_case</code><br>suffix: <code>Result</code><br>transformation: <code>split\_by\_underscore</code> |
| [async-proc-multi-result-class-name](#option-async-proc-multi-result-class-name) | case: <code>pascal\_case</code><br>suffix: <code>Results</code><br>transformation: <code>split\_by\_underscore</code> | case: <code>pascal\_case</code><br>suffix: <code>Results</code><br>transformation: <code>split\_by\_underscore</code> |
| [async-proc-multi-result-property-name](#option-async-proc-multi-result-property-name) | case: <code>pascal\_case</code><br>transformation: <code>split\_by\_underscore</code> | case: <code>pascal\_case</code><br>transformation: <code>split\_by\_underscore</code> |
| [proc-or-func-result-property-name](#option-proc-or-func-result-property-name) | case: <code>pascal\_case</code><br>transformation: <code>split\_by\_underscore</code> | transformation: <code>split\_by\_underscore</code><br>max\_uppercase\_word\_length: <code>2</code> |
| [function-tuple-class-name](#option-function-tuple-class-name) | case: <code>pascal\_case</code><br>suffix: <code>Result</code><br>transformation: <code>split\_by\_underscore</code> | case: <code>pascal\_case</code><br>suffix: <code>Result</code><br>transformation: <code>split\_by\_underscore</code> |
| [function-tuple-class-field-name](#option-function-tuple-class-field-name) | case: <code>pascal\_case</code><br>transformation: <code>split\_by\_underscore</code> | case: <code>pascal\_case</code><br>transformation: <code>split\_by\_underscore</code> |
| [schema-class-name](#option-schema-class-name) | case: <code>pascal\_case</code><br>suffix: <code>Schema</code><br>transformation: <code>split\_by\_underscore</code> | case: <code>pascal\_case</code><br>suffix: <code>Schema</code><br>transformation: <code>split\_by\_underscore</code> |
| [schema-context-property-name](#option-schema-context-property-name) | case: <code>pascal\_case</code><br>transformation: <code>split\_by\_underscore</code> | case: <code>pascal\_case</code><br>transformation: <code>split\_by\_underscore</code> |
| [find-parameter-name](#option-find-parameter-name) | case: <code>camel\_case</code><br>transformation: <code>split\_by\_underscore</code> | case: <code>camel\_case</code><br>transformation: <code>split\_by\_underscore</code> |

## Examples

generates database model classes in specified folder for SQL Server database, pointed by specified connection string

<pre class="cli-help">dotnet linq2db scaffold -o c:\my_project\model -p SqlServer -c "Server=MySqlServer;Database=MyDatabase;User Id=scaffold_user;Password=secret;"</pre>

generates database model classes using options, specified in json file, except database connection string, passed explicitly

<pre class="cli-help">dotnet linq2db scaffold -i path\to\my_scaffold_options.json -c "Server=MySqlServer;Database=MyDatabase;User Id=scaffold_user;Password=secret;"</pre>
