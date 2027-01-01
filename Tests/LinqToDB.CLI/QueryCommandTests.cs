using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.CommandLine;
using LinqToDB.CommandLine.Commands.QueryExecution;
using LinqToDB.Data;

using NUnit.Framework;

using Shouldly;

using Tests.Scaffold.Harness;

#pragma warning disable JSON002 // Allow JSON in test code for config file content.

namespace Tests.LinqToDB.CLI
{
	[TestFixture]
	public sealed class QueryCommandTests
	{
		[Test]
		public async Task QueryReportsUnrecognizedArgument()
		{
			var result = await RunCli("query", "extra");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Unrecognized argument: extra");
			}
		}

		[Test]
		public async Task QueryRequiresSqlOrSqlFile()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Either '--sql' or '--sql-file' option must be specified.");
			}
		}

		[Test]
		public async Task QueryRejectsSqlAndSqlFileTogether()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--sql", "select 1", "--sql-file", "query.sql");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Option '--sql-file' conflicts with other option(s): --sql");
			}
		}

		[Test]
		public async Task QueryRequiresProvider()
		{
			var result = await RunCli("query", "--connection-string", "Data Source=:memory:", "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Option '--provider' must be specified.");
			}
		}

		[Test]
		public async Task QueryRequiresConnectionString()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Option '--connection-string' must be specified.");
			}
		}

		[Test]
		public async Task QueryImpersonateRequiresUserAndPassword()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--impersonate", "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Option '--impersonate' requires resolved '--user' and '--password' values.");
			}
		}

		[Test]
		public async Task QueryRejectsMissingProviderLocation()
		{
			var result = await RunCli("query", "--provider", "DB2", "--connection-string", "Server=localhost:50000;Database=testdb;UID=db2inst1;PWD=Password12!", "--sql", "select 1 from SYSIBM.SYSDUMMY1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-3);
				result.Error.   ShouldContain("Cannot locate IBM.Data.Db2.dll provider assembly.");
				result.Error.   ShouldContain("Due to huge size of it, we don't include Net.IBM.Data.Db2 provider into installation.");
				result.Error.   ShouldContain("--provider-location <path_to_assembly>");
			}
		}

		[Test]
		public async Task QueryReportsProviderAliasSuggestion()
		{
			var result = await RunCli("query", "--provider", "Oracle.19.Managed", "--connection-string", "Data Source=localhost/XE;User Id=test;Password=test", "--sql", "select 1 from dual");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-3);
				result.Output.  ShouldBeEmpty();
				result.Error.   ShouldContain("Cannot create database provider 'Oracle.19.Managed'.");
				result.Error.   ShouldContain("looks like a test data source alias");
				result.Error.   ShouldContain("Oracle.Managed");
			}
		}

		[Test]
		public async Task QueryRejectsMissingProviderLocationForInformixDB2Provider()
		{
			var result = await RunCli("query", "--provider", "Informix.DB2", "--connection-string", "Server=localhost:9189;Database=testdatadb2;userid=informix;password=in4mix", "--sql", "select 1 as Value from systables where tabid = 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-3);
				result.Error.   ShouldContain("Cannot locate IBM.Data.Db2.dll provider assembly.");
				result.Error.   ShouldContain("--provider-location <path_to_assembly>");
			}
		}

		[Test]
		public async Task QueryRejectsMissingProviderLocationForInformixProvider()
		{
			var result = await RunCli("query", "--provider", "Informix", "--connection-string", "Server=localhost:9189;Database=testdatadb2;userid=informix;password=in4mix", "--sql", "select 1 as Value from systables where tabid = 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-3);
				result.Error.   ShouldContain("Cannot locate IBM.Data.Db2.dll provider assembly.");
				result.Error.   ShouldContain("--provider-location <path_to_assembly>");
			}
		}

		[Test]
		public async Task QueryRejectsMissingExplicitProviderLocationFile()
		{
			var providerLocation = Path.Combine("missing", "provider.dll");
			var result           = await RunCli("query", "--provider", "SQLite", "--provider-location", providerLocation, "--connection-string", "Data Source=:memory:", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-3);
				result.Output.  ShouldBeEmpty();
				result.Error.   ShouldContain($"Provider assembly '{providerLocation}' not found.");
			}
		}

		[TestCase("DB2")]
		[TestCase("Informix")]
		[TestCase("Informix.DB2")]
		public async Task QueryRejectsDB2ProviderLocationWithoutDB2Factory(string provider)
		{
			var providerLocation = typeof(QueryCommandTests).Assembly.Location;
			var result           = await RunCli("query", "--provider", provider, "--provider-location", providerLocation, "--connection-string", "Server=localhost:50000;Database=testdb;UID=db2inst1;PWD=Password12!", "--sql", "select 1 from SYSIBM.SYSDUMMY1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-3);
				result.Output.  ShouldBeEmpty();
				result.Error.   ShouldContain($"Provider assembly '{providerLocation}' doesn't contain DB2Factory type.");
			}
		}

		[Test]
		public async Task QueryAcceptsSql()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryRejectsDml()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--sql", "update Person set Name = 'test'");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-3);
				result.Error.   ShouldContain("Query is not read-only: token 'UPDATE' is not allowed.");
			}
		}

		[Test]
		public async Task QueryRejectsDdl()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--sql", "drop table Person");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-3);
				result.Error.   ShouldContain("Query is not read-only: token 'DROP' is not allowed.");
			}
		}

		[Test]
		public async Task QueryRejectsProcedureCalls()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--sql", "call DoWork()");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-3);
				result.Error.   ShouldContain("Query is not read-only: token 'CALL' is not allowed.");
			}
		}

		[Test]
		public async Task QueryRejectsMultipleStatements()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--sql", "select 1; select 2");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-3);
				result.Error.   ShouldContain("Only single SQL statement is allowed.");
			}
		}

		[Test]
		public async Task QueryRejectsMultipleStatementsEvenWhenExecuteEnabled()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"enableExecute": true
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1; drop table Person");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-3);
				result.Error.   ShouldContain("Only single SQL statement is allowed.");
			}
		}

		[Test]
		public async Task QueryRejectsAllowUnsafeSqlOption()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--allow-unsafe-sql", "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Unrecognized option: --allow-unsafe-sql");
			}
		}

		[Test]
		public async Task ExecuteRequiresProfileEnableExecute()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:"
					}
				}
				""");

			var result = await RunCli(environment, "execute", "--config", config, "--sql", "drop table Person");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Profile 'default' doesn't enable execute mode.");
			}
		}

		[Test]
		public async Task ExecuteRunsWriteSqlWhenProfileEnablesExecute()
		{
			var environment = new TestCliEnvironment();
			var database    = CreateSqliteDatabase();

			try
			{
				var config = AddConfigFile(environment, """
					{
						"default": {
							"provider": "SQLite",
							"connectionString": "Data Source=%DATABASE%;Pooling=False",
							"enableExecute": true
						}
					}
					""".Replace("%DATABASE%", database.Replace("\\", "\\\\", StringComparison.Ordinal), StringComparison.Ordinal));

				var result = await RunCli(environment, "execute", "--config", config, "--output", "json-table", "--sql", "update Person set Name = 'updated' where Id = 1");

				using (Assert.EnterMultipleScope())
				{
					result.ExitCode.ShouldBe(0);
					result.Output.  ShouldContain("\"columns\":[]");
					result.Output.  ShouldContain("\"rows\":[]");
					result.Output.  ShouldContain("\"recordsAffected\":1");
					result.Error.   ShouldContain("Executing write-capable SQL because profile 'default' has enableExecute=true. Provider: SQLite.");
				}
			}
			finally
			{
				File.Delete(database);
			}
		}

		[Test]
		public async Task ExecuteRejectsMultipleStatements()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"enableExecute": true
					}
				}
				""");

			var result = await RunCli(environment, "execute", "--config", config, "--sql", "select 1; drop table Person");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-3);
				result.Error.   ShouldContain("Only single SQL statement is allowed.");
			}
		}

		[Test]
		public async Task ExecuteRejectsDirectConnectionWithoutConfigProfile()
		{
			var result = await RunCli("execute", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--sql", "drop table Person");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Profile 'default' doesn't enable execute mode.");
			}
		}

		[Test]
		public async Task QueryIgnoresForbiddenTokensInStringsAndComments()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--sql", "select 'drop table' as Value -- update table");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"drop table\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryRejectsMySqlExecutableComments()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--sql", "select 1 /*!00000; drop table Person */");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-3);
				result.Error.   ShouldContain("Executable comments are interpreted as SQL by MySQL or MariaDB.");
			}
		}

		[TestCase("SELECT 1--1;DELETE FROM guard_probe WHERE 1=1", 9, "--1")]
		[TestCase("""SELECT '\'';DELETE FROM guard_probe WHERE 1=1;SELECT 'x'""", 9, "\\")]
		[TestCase("""SELECT E'\'';DELETE FROM guard_probe WHERE 1=1;SELECT 'x'""", 10, "\\")]
		[TestCase("SELECT \"\\\"\";DELETE FROM guard_probe WHERE 1=1;SELECT \"x\"", 9, "\\")]
		[TestCase("SELECT 1 /*!00000 + 1 */", 10, "/*!")]
		[TestCase("SELECT 1 /*M! + 1 */", 10, "/*M!")]
		[TestCase("SELECT 1 /*m! + 1 */", 10, "/*m!")]
		[TestCase("SELECT 1 AS $x$; DELETE FROM guard_probe; SELECT 1 AS $x$", 13, "$x$")]
		[TestCase("SELECT $$drop table Person;$$ AS Value", 8, "$$")]
		[TestCase("SELECT ['x]'] ; DELETE FROM guard_probe WHERE 1=1", 9, "'")]
		[TestCase("SELECT ARRAY['x]'] ; DELETE FROM guard_probe WHERE 1=1", 14, "'")]
		[TestCase("SELECT ['x]'] ; DELETE FROM guard_probe WHERE 1=1 -- '", 9, "'")]
		[TestCase("SELECT 1 #'\r\n; DELETE FROM guard_probe WHERE 1=1 -- '", 10, "#")]
		[TestCase("SELECT * FROM guard_probe #'\r\nFOR UPDATE -- '", 27, "#")]
		[TestCase("SELECT * FROM guard_probe #'\r\nINTO OUTFILE '/tmp/x' -- '", 27, "#")]
		public void GenericGuardRejectsAmbiguousSql(string sql, int column, string syntax)
		{
			var provider = DataConnection.GetDataProvider("SQLite", "Data Source=:memory:")!;

			var queryResult   = ReadOnlySqlGuard.Validate               (provider, sql);
			var executeResult = ReadOnlySqlGuard.ValidateSingleStatement(provider, sql);

			using (Assert.EnterMultipleScope())
			{
				queryResult.IsAllowed.  ShouldBe(false);
				queryResult.Error!.     ShouldContain("ambiguous SQL syntax");
				queryResult.Error!.     ShouldContain($"Line 1, column {column}: '{syntax}'");
				queryResult.Error!.     ShouldContain("Rewrite:");
				queryResult.Error!.     ShouldContain("SQL fragment:");
				executeResult.IsAllowed.ShouldBe(false);
				executeResult.Error.    ShouldBe(queryResult.Error);
			}
		}

		[TestCase("SELECT 1 AS x -- \r' \n; DROP TABLE orders; -- '", Description = "https://github.com/linq2db/linq2db/issues/6367")]
		[TestCase("/* /* */ ' */ CREATE TABLE t AS SELECT 42; -- '\nSELECT 1 AS x", Description = "https://github.com/linq2db/linq2db/issues/6367")]
		[ActiveIssue(6367, Details = "read-only guard and provider disagree on comment terminators", ErrorType = typeof(ShouldAssertException), ErrorMessage = "query guard allowed ambiguous SQL")]
		public void GenericGuardRefusesAmbiguousCommentTerminators(string sql)
		{
			var provider = DataConnection.GetDataProvider("SQLite", "Data Source=:memory:")!;

			var queryResult   = ReadOnlySqlGuard.Validate               (provider, sql);
			var executeResult = ReadOnlySqlGuard.ValidateSingleStatement(provider, sql);

			using (Assert.EnterMultipleScope())
			{
				queryResult.IsAllowed.  ShouldBe(false, "query guard allowed ambiguous SQL");
				executeResult.IsAllowed.ShouldBe(false, "execute guard allowed ambiguous SQL");
			}
		}

		[TestCase("SELECT 1 AS x -- comment\n")]
		[TestCase("SELECT 1 AS x -- comment\r\n")]
		[TestCase("SELECT 1 AS x -- comment")]
		[TestCase("SELECT 1 /* plain comment */ AS x")]
		public void GenericGuardAcceptsUnambiguousComments(string sql)
		{
			var provider = DataConnection.GetDataProvider("SQLite", "Data Source=:memory:")!;

			var queryResult   = ReadOnlySqlGuard.Validate               (provider, sql);
			var executeResult = ReadOnlySqlGuard.ValidateSingleStatement(provider, sql);

			using (Assert.EnterMultipleScope())
			{
				queryResult.IsAllowed.  ShouldBe(true);
				executeResult.IsAllowed.ShouldBe(true);
			}
		}

		[TestCase("SELECT ARRAY[ARRAY[1,2]]; DELETE FROM guard_probe WHERE 1=1")]
		[TestCase("SELECT [[1,2]]; DELETE FROM guard_probe WHERE 1=1")]
		public void GenericGuardRejectsStatementsHiddenByBracketSubscript(string sql)
		{
			var provider = DataConnection.GetDataProvider("SQLite", "Data Source=:memory:")!;

			var queryResult   = ReadOnlySqlGuard.Validate               (provider, sql);
			var executeResult = ReadOnlySqlGuard.ValidateSingleStatement(provider, sql);

			using (Assert.EnterMultipleScope())
			{
				queryResult.IsAllowed.  ShouldBe(false);
				queryResult.Error!.     ShouldContain("Only single SQL statement is allowed.");
				executeResult.IsAllowed.ShouldBe(false);
				executeResult.Error.    ShouldBe(queryResult.Error);
			}
		}

		[TestCase("SELECT * FROM `t` INTO OUTFILE '/tmp/x'")]
		[TestCase("SELECT * FROM \"t\" INTO TEMP guard_probe")]
		[TestCase("SELECT * FROM [t] INTO OUTFILE '/tmp/x'")]
		public void GenericGuardRejectsIntoAfterDelimitedIdentifier(string sql)
		{
			var provider = DataConnection.GetDataProvider("SQLite", "Data Source=:memory:")!;

			var queryResult = ReadOnlySqlGuard.Validate(provider, sql);

			using (Assert.EnterMultipleScope())
			{
				queryResult.IsAllowed.ShouldBe(false);
				queryResult.Error!.   ShouldContain("token 'INTO' is not allowed");
			}
		}

		[Test]
		public void GenericGuardReportsMultilineAmbiguityLocation()
		{
			var provider = DataConnection.GetDataProvider("SQLite", "Data Source=:memory:")!;
			var sql      = "select 1\r\nwhere Value = '\\path'";

			var result = ReadOnlySqlGuard.Validate(provider, sql);

			using (Assert.EnterMultipleScope())
			{
				result.IsAllowed.ShouldBe(false);
				result.Error!.   ShouldContain("Line 2, column 16: '\\'");
				result.Error!.   ShouldContain("SQL fragment: where Value = '\\path'");
			}
		}

		[Test]
		public async Task RepeatedMultiValueOptionReportsInvalidSecondValue()
		{
			var result = await RunCli("scaffold", "--objects", "table", "--objects", "unknown");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Cannot parse option value (--objects unknown): unknown value 'unknown'");
				result.Error.   ShouldNotContain("INTERNAL_ERROR");
			}
		}

		[Test]
		public async Task RepeatedNonListMultiValueOptionReportsError()
		{
			var result = await RunCli("scaffold", "--schema-class-names", "schema1=SchemaOne", "--schema-class-names", "schema2=SchemaTwo");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Option '--schema-class-names' does not support merging repeated values");
				result.Error.   ShouldNotContain("INTERNAL_ERROR");
			}
		}

		[Test]
		public void QueryGuardAllowsSqlServerSelect()
		{
			var provider = DataConnection.GetDataProvider("SqlServer", "Server=.;Database=test;Trusted_Connection=True")!;

			var result = ReadOnlySqlGuard.Validate(provider, "select 1 as Value");

			result.IsAllowed.ShouldBe(true);
		}

		[Test]
		public void QueryGuardAllowsSqlServerQuotedIdentifier()
		{
			var provider = DataConnection.GetDataProvider("SqlServer", "Server=.;Database=test;Trusted_Connection=True")!;

			var result = ReadOnlySqlGuard.Validate(provider, "select * from \"My Table\"");

			result.IsAllowed.ShouldBe(true);
		}

		[Test]
		public void QueryGuardRejectsSqlServerDml()
		{
			var provider = DataConnection.GetDataProvider("SqlServer", "Server=.;Database=test;Trusted_Connection=True")!;

			var result = ReadOnlySqlGuard.Validate(provider, "update dbo.Person set Name = 'test'");

			using (Assert.EnterMultipleScope())
			{
				result.IsAllowed.ShouldBe(false);
				result.Error!.   ShouldContain("UpdateStatement");
			}
		}

		[TestCase("with cte as (select 1) update Person set Name = 'x'")]
		[TestCase("with cte as (select 1) delete from Person")]
		[TestCase("with cte as (select 1) insert into Person(Id) select * from cte")]
		[TestCase("with cte as (select 1) upsert into Person(Id) select * from cte")]
		public void QueryGuardRejectsWriteStatementAfterCte(string sql)
		{
			var provider = DataConnection.GetDataProvider("SQLite", "Data Source=:memory:")!;

			var result = ReadOnlySqlGuard.Validate(provider, sql);

			result.IsAllowed.ShouldBe(false);
		}

		[Test]
		public void QueryGuardRejectsSqlServerExecute()
		{
			var provider = DataConnection.GetDataProvider("SqlServer", "Server=.;Database=test;Trusted_Connection=True")!;

			var result = ReadOnlySqlGuard.Validate(provider, "exec dbo.DoWork");

			using (Assert.EnterMultipleScope())
			{
				result.IsAllowed.ShouldBe(false);
				result.Error!.   ShouldContain("EXECUTE is not allowed");
			}
		}

		[Test]
		public void QueryGuardRejectsSqlServerSelectInto()
		{
			var provider = DataConnection.GetDataProvider("SqlServer", "Server=.;Database=test;Trusted_Connection=True")!;

			var result = ReadOnlySqlGuard.Validate(provider, "select * into dbo.NewPerson from dbo.Person");

			using (Assert.EnterMultipleScope())
			{
				result.IsAllowed.ShouldBe(false);
				result.Error!.   ShouldContain("SELECT INTO is not allowed");
			}
		}

		[TestCase("select * from openquery(RemoteServer, 'delete from dbo.Person')")]
		[TestCase("select * from openrowset('SQLNCLI', 'Server=.;Trusted_Connection=yes;', 'delete from dbo.Person')")]
		[TestCase("select * from opendatasource('SQLNCLI', 'Data Source=Server;User ID=user;Password=password').TestData.dbo.Person")]
		public void QueryGuardRejectsSqlServerPassThroughTableReferences(string sql)
		{
			var provider = DataConnection.GetDataProvider("SqlServer", "Server=.;Database=test;Trusted_Connection=True")!;

			var result = ReadOnlySqlGuard.Validate(provider, sql);

			using (Assert.EnterMultipleScope())
			{
				result.IsAllowed.ShouldBe(false);
				result.Error!.   ShouldContain("OPENQUERY, OPENROWSET, and OPENDATASOURCE are not allowed");
			}
		}

		[Test]
		public void QueryGuardAllowsGenericFromTableNamedInto()
		{
			var provider = DataConnection.GetDataProvider("SQLite", "Data Source=:memory:")!;

			using (Assert.EnterMultipleScope())
			{
				ReadOnlySqlGuard.Validate(provider, "select * from into").IsAllowed.                     ShouldBe(true);
				ReadOnlySqlGuard.Validate(provider, "select * from Orders join into on 1 = 1").IsAllowed.ShouldBe(true);
			}
		}

		[Test]
		public void QueryGuardRejectsGenericSelectInto()
		{
			var provider = DataConnection.GetDataProvider("SQLite", "Data Source=:memory:")!;

			var result = ReadOnlySqlGuard.Validate(provider, "select * into NewTable from Orders");

			using (Assert.EnterMultipleScope())
			{
				result.IsAllowed.ShouldBe(false);
				result.Error!.   ShouldContain("token 'INTO' is not allowed");
			}
		}

		[Test]
		public async Task QueryHonorsCancellationToken()
		{
			using var cancellation = new CancellationTokenSource();

			cancellation.Cancel();

			await Should.ThrowAsync<OperationCanceledException>(async () =>
				await new LinqToDBCliController()
					.Execute(
						["query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--sql", "select 1"],
						new TestCliEnvironment(),
						cancellation.Token)
					.AsTask()
					.ConfigureAwait(false));
		}

		[Test]
		public async Task QueryAcceptsSqlFile()
		{
			var environment = new TestCliEnvironment();

			environment.Files.Add("query.sql", "select 'test' as Value");

			var result = await RunCli(environment, "query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--sql-file", "query.sql");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"test\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryResolvesEnvironmentVariablesInSqlFilePath()
		{
			var environment = new TestCliEnvironment();

			environment.EnvironmentVariables.Add("QUERY_DIR", "queries");
			environment.Files.Add(Path.Combine("queries", "query.sql"), "select 'test' as Value");

			var result = await RunCli(environment, "query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--sql-file", $"%QUERY_DIR%{Path.DirectorySeparatorChar}query.sql");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"test\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryRejectsMissingSqlFile()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--sql-file", "query.sql");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-3);
				result.Error.   ShouldContain("SQL file 'query.sql' not found.");
			}
		}

		[Test]
		public async Task QueryRejectsProfileWithoutConfig()
		{
			var result = await RunCli("query", "--profile", "uat", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Option '--profile' requires option '--config'.");
			}
		}

		[Test]
		public async Task QueryAcceptsOutputOptions()
		{
			var environment = new TestCliEnvironment();
			var result      = await RunCli(environment, "query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--output", "csv", "--output-file", "query.csv", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.               ShouldBe(0);
				result.Output.                 ShouldBeEmpty();
				result.Error.                  ShouldBeEmpty();
				environment.Files["query.csv"].ShouldBe($"Value{Environment.NewLine}1{Environment.NewLine}");
			}
		}

		[Test]
		public async Task QueryResolvesEnvironmentVariablesInOutputFilePath()
		{
			var environment = new TestCliEnvironment();

			environment.EnvironmentVariables.Add("OUTPUT_DIR", "output");

			var result = await RunCli(environment, "query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--output", "csv", "--output-file", $"${{OUTPUT_DIR}}{Path.DirectorySeparatorChar}query.csv", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.                                       ShouldBe(0);
				result.Output.                                         ShouldBeEmpty();
				result.Error.                                          ShouldBeEmpty();
				environment.Files[Path.Combine("output", "query.csv")].ShouldBe($"Value{Environment.NewLine}1{Environment.NewLine}");
			}
		}

		[Test]
		public async Task QueryCsvEscapesSpecialCharacters()
		{
			var environment = new TestCliEnvironment();
			var result      = await RunCli(environment, "query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--output", "csv", "--output-file", "query.csv", "--sql", "select 'a,b' as [Comma,Name], 'a\"b' as QuoteValue, 'a' || char(10) || 'b' as MultilineValue, '' as EmptyValue, null as NullValue");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.               ShouldBe(0);
				result.Output.                 ShouldBeEmpty();
				result.Error.                  ShouldBeEmpty();
				environment.Files["query.csv"].ShouldBe($"\"Comma,Name\",QuoteValue,MultilineValue,EmptyValue,NullValue{Environment.NewLine}\"a,b\",\"a\"\"b\",\"a\nb\",\"\",{Environment.NewLine}");
			}
		}

		[Test]
		public async Task QueryRejectsExistingOutputFileWithoutOverwrite()
		{
			var environment = new TestCliEnvironment();

			environment.Files.Add("query.csv", "existing");

			var result = await RunCli(environment, "query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--output", "csv", "--output-file", "query.csv", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.               ShouldBe(-3);
				result.Error.                  ShouldContain("Output file 'query.csv' already exists.");
				result.Error.                  ShouldContain("--overwrite");
				environment.Files["query.csv"].ShouldBe("existing");
			}
		}

		[Test]
		public async Task QueryOverwritesExistingOutputFileWithOverwrite()
		{
			var environment = new TestCliEnvironment();

			environment.Files.Add("query.csv", "existing");

			var result = await RunCli(environment, "query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--output", "csv", "--output-file", "query.csv", "--overwrite", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.               ShouldBe(0);
				result.Output.                 ShouldBeEmpty();
				result.Error.                  ShouldBeEmpty();
				environment.Files["query.csv"].ShouldBe($"Value{Environment.NewLine}1{Environment.NewLine}");
			}
		}

		[Test]
		public async Task QueryPreservesExistingOutputFileWhenExecutionFails()
		{
			var environment = new TestCliEnvironment();

			environment.Files.Add("query.csv", "existing");

			var result = await RunCli(environment, "query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--output", "csv", "--output-file", "query.csv", "--overwrite", "--sql", "select * from MissingTable");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.               ShouldBe(-3);
				environment.Files["query.csv"].ShouldBe("existing");
				environment.Files.Count.       ShouldBe(1);
			}
		}

		[Test]
		public async Task QueryJsonRejectsDuplicateColumnNames()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--sql", "select 1 as Value, 2 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-3);
				result.Error.   ShouldContain("JSON output requires unique column names.");
				result.Error.   ShouldContain("Duplicate column name 'Value' found.");
				result.Error.   ShouldContain("Use explicit SQL aliases");
				result.Error.   ShouldContain("json-table");
			}
		}

		[Test]
		public async Task QueryJsonAcceptsExplicitColumnAliases()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--sql", "select 1 as Value1, 2 as Value2");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value1\":\"1\"");
				result.Output.  ShouldContain("\"Value2\":\"2\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryJsonTableAcceptsDuplicateColumnNames()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--output", "json-table", "--sql", "select 1 as Value, 2 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"rowCount\":1");
				result.Output.  ShouldContain("\"truncated\":false");
				result.Output.  ShouldContain("\"columns\":[");
				result.Output.  ShouldContain("\"ordinal\":0");
				result.Output.  ShouldContain("\"ordinal\":1");
				result.Output.  ShouldContain("\"name\":\"Value\"");
				result.Output.  ShouldContain("\"fieldType\":\"System.Int64\"");
				result.Output.  ShouldContain("\"providerSpecificFieldType\":\"System.Int64\"");
				result.Output.  ShouldContain("\"dataTypeName\":\"INTEGER\"");
				result.Output.  ShouldContain("\"rows\":[");
				result.Output.  ShouldContain("\"1\"");
				result.Output.  ShouldContain("\"2\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryAcceptsJsonTableConfigOutput()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"output": "json-table"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"rowCount\":1");
				result.Output.  ShouldContain("\"columns\":[");
				result.Output.  ShouldContain("\"rows\":[");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryAppliesDefaultMaxRows()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--sql", "with recursive c(Value) as (select 1 union all select Value + 1 from c where Value < 1001) select Value from c");
			var rowCount = result.Output.Split("\"Value\":", StringSplitOptions.None).Length - 1;

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				rowCount.       ShouldBe(1000);
				result.Error.   ShouldContain("Query result truncated to 1000 row(s).");
				result.Error.   ShouldContain("--max-rows");
			}
		}

		[Test]
		public async Task QueryAppliesCliMaxRows()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--max-rows", "1", "--sql", "select 1 as Value union all select 2 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Output.  ShouldNotContain("\"Value\":\"2\"");
				result.Error.   ShouldContain("Query result truncated to 1 row(s).");
			}
		}

		[Test]
		public async Task QueryMaxRowsZeroDisablesCliRowLimit()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--max-rows", "0", "--sql", "select 1 as Value union all select 2 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Output.  ShouldContain("\"Value\":\"2\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryAppliesConfigMaxRows()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"maxRows": 1
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1 as Value union all select 2 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Output.  ShouldNotContain("\"Value\":\"2\"");
				result.Error.   ShouldContain("Query result truncated to 1 row(s).");
			}
		}

		[Test]
		public async Task QueryMaxRowsZeroDisablesConfigRowLimit()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"maxRows": 0
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1 as Value union all select 2 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Output.  ShouldContain("\"Value\":\"2\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryRejectsInvalidMaxRowsOption()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--max-rows", "-1", "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Option '--max-rows' must be a non-negative integer row count.");
			}
		}

		[Test]
		public async Task QueryRejectsInvalidConfigMaxRows()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"maxRows": -1
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain($"Configuration file '{config}' profile 'default' property 'maxRows' must be a non-negative integer row count.");
			}
		}

		[Test]
		public async Task QueryJsonTableReportsTruncationInOutput()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--output", "json-table", "--max-rows", "1", "--sql", "select 1 as Value union all select 2 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"rowCount\":1");
				result.Output.  ShouldContain("\"truncated\":true");
				result.Output.  ShouldContain("\"1\"");
				result.Output.  ShouldNotContain("\"2\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryAcceptsTimeoutOptions()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--command-timeout", "30", "--lock-timeout", "5", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryTimeoutZeroDisablesTimeoutOptions()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--command-timeout", "0", "--lock-timeout", "0", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryReportsUnsupportedLockTimeout()
		{
			var result = await RunCli("query", "--provider", "DuckDB", "--connection-string", "Data Source=:memory:", "--lock-timeout", "5", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldContain("Lock timeout is not supported for provider 'DuckDB' and was not applied.");
			}
		}

		[Test]
		public async Task QueryRejectsInvalidTimeoutOption()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--command-timeout", "slow", "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Option '--command-timeout' must be a non-negative integer number of seconds.");
			}
		}

		[Test]
		public async Task QueryAcceptsDefaultConfigProfile()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"commandTimeout": 30,
						"lockTimeout": "5",
						"maxRows": 1000,
						"output": "csv",
						"outputFile": "query.csv"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.               ShouldBe(0);
				result.Output.                 ShouldBeEmpty();
				result.Error.                  ShouldBeEmpty();
				environment.Files["query.csv"].ShouldBe($"1{Environment.NewLine}1{Environment.NewLine}");
			}
		}

		[Test]
		public async Task QueryResolvesConfigRelativePathsFromConfigDirectory()
		{
			var environment = new TestCliEnvironment();

			environment.Files.Add(Path.Combine("config", "query.json"), """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"output": "csv",
						"outputFile": "query.csv"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", Path.Combine("config", "query.json"), "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.                                       ShouldBe(0);
				result.Output.                                         ShouldBeEmpty();
				result.Error.                                          ShouldBeEmpty();
				environment.Files[Path.Combine("config", "query.csv")].ShouldBe($"1{Environment.NewLine}1{Environment.NewLine}");
				environment.Files.ContainsKey("query.csv").            ShouldBe(false);
			}
		}

		[Test]
		public async Task QueryResolvesCommandLinePathsFromApplicationCurrentDirectory()
		{
			var environment = new TestCliEnvironment();

			environment.Files.Add(Path.Combine("config", "query.json"), """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"output": "csv",
						"outputFile": "config.csv"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", Path.Combine("config", "query.json"), "--output-file", "cli.csv", "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.                                                    ShouldBe(0);
				result.Output.                                                      ShouldBeEmpty();
				result.Error.                                                       ShouldBeEmpty();
				environment.Files["cli.csv"].                                       ShouldBe($"1{Environment.NewLine}1{Environment.NewLine}");
				environment.Files.ContainsKey(Path.Combine("config", "cli.csv")).   ShouldBe(false);
				environment.Files.ContainsKey(Path.Combine("config", "config.csv")).ShouldBe(false);
			}
		}

		[Test]
		public async Task QueryResolvesConfigRelativeProviderLocationFromConfigDirectory()
		{
			var environment = new TestCliEnvironment();

			var providerLocation = Path.Combine("providers", "MySql.Data.dll");

			environment.Files.Add(Path.Combine("config", "query.json"), $$"""
				{
					"default": {
						"provider": "SQLite",
						"providerLocation": "{{providerLocation.Replace("\\", "\\\\", StringComparison.Ordinal)}}",
						"connectionString": "Data Source=:memory:"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", Path.Combine("config", "query.json"), "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-3);
				result.Output.  ShouldBeEmpty();
				result.Error.   ShouldContain($"Provider assembly '{Path.Combine("config", providerLocation)}' not found.");
			}
		}

		[Test]
		public async Task QueryResolvesEnvironmentVariablesInConfigPath()
		{
			var environment = new TestCliEnvironment();

			environment.EnvironmentVariables.Add("CONFIG_DIR", "config");
			environment.Files.Add(Path.Combine("config", "query.json"), """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", $"${{CONFIG_DIR}}{Path.DirectorySeparatorChar}query.json", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryResolvesEnvironmentVariablesInProviderLocationPath()
		{
			var environment      = new TestCliEnvironment();
			var providerLocation = typeof(QueryCommandTests).Assembly.Location;
			var providerDir      = Path.GetDirectoryName(providerLocation)!;

			environment.EnvironmentVariables.Add("PROVIDER_DIR", providerDir);

			var result = await RunCli(environment, "query", "--provider", "SQLite", "--provider-location", $"%PROVIDER_DIR%{Path.DirectorySeparatorChar}" + Path.GetFileName(providerLocation), "--connection-string", "Data Source=:memory:", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public void ExternalProviderAssemblyIsLoadedOncePerPath()
		{
			var providerPath     = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"provider-{Guid.NewGuid():N}.dll");
			var currentDirectory = Environment.CurrentDirectory;

			File.Copy(typeof(QueryCommandTests).Assembly.Location, providerPath);

			AppDomain.CurrentDomain.GetAssemblies().Count(assembly => assembly.Location == providerPath).ShouldBe(0);

			ExternalProviderLoader.LoadExternalProvider("SQLite", providerPath, out var firstError).ShouldBe(true);
			var afterFirstLoad = AppDomain.CurrentDomain.GetAssemblies().Count(assembly => assembly.Location == providerPath);

			ExternalProviderLoader.LoadExternalProvider("SQLite", providerPath, out var secondError).ShouldBe(true);

			using (Assert.EnterMultipleScope())
			{
				firstError.                                                                                  ShouldBeNull();
				secondError.                                                                                 ShouldBeNull();
				Environment.CurrentDirectory.                                                                ShouldBe(currentDirectory);
				afterFirstLoad.                                                                              ShouldBe(1);
				AppDomain.CurrentDomain.GetAssemblies().Count(assembly => assembly.Location == providerPath).ShouldBe(afterFirstLoad);
			}
		}

		[Test]
		public async Task QueryRejectsMissingEnvironmentVariableInProviderLocationPath()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--provider-location", $"%PROVIDER_DIR%{Path.DirectorySeparatorChar}provider.dll", "--connection-string", "Data Source=:memory:", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Output.  ShouldBeEmpty();
				result.Error.   ShouldContain("Environment variable 'PROVIDER_DIR' referenced by option '--provider-location' is not set.");
			}
		}

		[Test]
		public async Task QueryRejectsMissingEnvironmentVariableInConfigProviderLocationPath()
		{
			var environment      = new TestCliEnvironment();
			var providerLocation = $"%PROVIDER_DIR%{Path.DirectorySeparatorChar}provider.dll";

			environment.Files.Add(Path.Combine("config", "query.json"), $$"""
				{
					"default": {
						"provider": "SQLite",
						"providerLocation": "{{providerLocation.Replace("\\", "\\\\", StringComparison.Ordinal)}}",
						"connectionString": "Data Source=:memory:"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", Path.Combine("config", "query.json"), "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Output.  ShouldBeEmpty();
				result.Error.   ShouldContain("Environment variable 'PROVIDER_DIR' referenced by option '--provider-location' is not set.");
			}
		}

		[Test]
		public async Task QueryRejectsMissingEnvironmentVariableInPath()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--sql-file", $"%QUERY_DIR%{Path.DirectorySeparatorChar}query.sql");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Environment variable 'QUERY_DIR' referenced by option '--sql-file' is not set.");
			}
		}

		[Test]
		public async Task QueryRejectsInvalidConfigTimeout()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"commandTimeout": -1
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain($"Configuration file '{config}' profile 'default' property 'commandTimeout' must be a non-negative integer number of seconds.");
			}
		}

		[Test]
		public async Task QueryAcceptsNamedConfigProfile()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:"
					},
					"uat": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:"
					}
				}
				""");

			environment.Files.Add("query.sql", "select 2 as Value");

			var result = await RunCli(environment, "query", "--config", config, "--profile", "uat", "--sql-file", "query.sql");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"2\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryAcceptsNamedConfigProfileWithoutDefaultProfile()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"standalone": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--profile", "standalone", "--sql", "select 2 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"2\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryRequiresDefaultProfileWhenProfileNotSpecified()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"standalone": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain($"Configuration file '{config}' doesn't contain 'default' profile.");
			}
		}

		[Test]
		public async Task QueryUsesDefaultValuesForMissingProfileValues()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"commandTimeout": 30,
						"output": "csv",
						"outputFile": "default.csv"
					},
					"uat": {
						"output": "json"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--profile", "uat", "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.                 ShouldBe(0);
				result.Output.                   ShouldBeEmpty();
				result.Error.                    ShouldBeEmpty();
				environment.Files["default.csv"].ShouldContain("\"1\":\"1\"");
			}
		}

		[Test]
		public async Task QueryCliOptionsOverrideConfigProfile()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=default;",
						"output": "csv",
						"outputFile": "default.csv"
					},
					"uat": {
						"connectionString": "Data Source=uat;"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--profile", "uat", "--connection-string", "Data Source=:memory:", "--output", "json", "--output-file", "cli.json", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.              ShouldBe(0);
				result.Output.                ShouldBeEmpty();
				result.Error.                 ShouldBeEmpty();
				environment.Files["cli.json"].ShouldContain("\"Value\":\"1\"");
			}
		}

		[Test]
		public async Task QueryFormatsConnectionStringWithCliCredentials()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source={0}", "--user", ":memory:", "--password", "ignored", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryReportsInvalidConnectionStringFormat()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source={memory};Mode=Memory;Cache=Shared", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Invalid connection string format:");
				result.Error.   ShouldContain("{0}");
				result.Error.   ShouldContain("{1}");
				result.Error.   ShouldContain("{{");
				result.Error.   ShouldContain("}}");
			}
		}

		[Test]
		public async Task QueryAcceptsEscapedConnectionStringBraces()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source={{memory}};Mode=Memory;Cache=Shared", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryFormatsConnectionStringWithConfigCredentials()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source={0}",
						"user": ":memory:",
						"password": "ignored"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryReadsCredentialsFromCredentialStore()
		{
			var environment = new TestCliEnvironment();

			environment.Credentials.Add("linq2db/test", (":memory:", "ignored"));

			var result = await RunCli(environment, "query", "--provider", "SQLite", "--connection-string", "Data Source={0}", "--credentials", "linq2db/test", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryReadsCredentialsFromConfigCredentialTarget()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source={0}",
						"credentials": "%CREDENTIAL_PREFIX%/test"
					}
				}
				""");

			environment.EnvironmentVariables.Add("CREDENTIAL_PREFIX", "linq2db");
			environment.Credentials.Add("linq2db/test", (":memory:", "ignored"));

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryReportsMissingCredentialTarget()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source={0}", "--credentials", "linq2db/missing", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Credential target 'linq2db/missing' was not found for the current Windows account.");
			}
		}

		[Test]
		public async Task QueryRejectsCredentialStoreWithCommandCredentials()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source={0}", "--credentials", "linq2db/test", "--user", ":memory:", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Option '--credentials' cannot be combined with '--user', '--user-env', '--password', or '--password-env'.");
			}
		}

		[Test]
		public async Task QueryRejectsConfigCredentialStoreWithConfigCredentials()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source={0}",
						"credentials": "linq2db/test",
						"user": ":memory:"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Configuration property 'credentials' cannot be combined with 'user', 'userEnv', 'password', or 'passwordEnv'.");
			}
		}

		[Test]
		public async Task QueryRejectsNonStringCredentialTarget()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"credentials": true
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain($"Configuration file '{config}' profile 'default' property 'credentials' must be string.");
			}
		}

		[Test]
		public async Task QueryCommandCredentialTargetOverridesConfigCredentials()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source={0}",
						"user": "invalid",
						"password": "invalid"
					}
				}
				""");

			environment.Credentials.Add("linq2db/test", (":memory:", "ignored"));

			var result = await RunCli(environment, "query", "--config", config, "--credentials", "linq2db/test", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryReadsConnectionStringFromEnvironmentVariable()
		{
			var environment = new TestCliEnvironment();

			environment.EnvironmentVariables.Add("LINQ2DB_QUERY_CONNECTION", "Data Source=:memory:");

			var result = await RunCli(environment, "query", "--provider", "SQLite", "--connection-string-env", "LINQ2DB_QUERY_CONNECTION", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryReadsUserFromEnvironmentVariable()
		{
			var environment = new TestCliEnvironment();

			environment.EnvironmentVariables.Add("LINQ2DB_QUERY_USER", ":memory:");

			var result = await RunCli(environment, "query", "--provider", "SQLite", "--connection-string", "Data Source={0}", "--user-env", "LINQ2DB_QUERY_USER", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryExpandsEnvironmentVariablesInUser()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source={0}",
						"user": "%LINQ2DB_QUERY_DATABASE%"
					}
				}
				""");

			environment.EnvironmentVariables.Add("LINQ2DB_QUERY_DATABASE", ":memory:");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryExpandsRepeatedEnvironmentVariablesInUser()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source={0}",
						"user": "%LINQ2DB_QUERY_DATABASE_PREFIX%%LINQ2DB_QUERY_DATABASE_SUFFIX%"
					}
				}
				""");

			environment.EnvironmentVariables.Add("LINQ2DB_QUERY_DATABASE_PREFIX", ":mem");
			environment.EnvironmentVariables.Add("LINQ2DB_QUERY_DATABASE_SUFFIX", "ory:");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryReportsMissingEnvironmentVariableReferencedByUser()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source={0}",
						"user": "%LINQ2DB_QUERY_DATABASE%"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Environment variable 'LINQ2DB_QUERY_DATABASE' referenced by option '--user' is not set.");
			}
		}

		[Test]
		public async Task QueryReadsPasswordFromEnvironmentVariable()
		{
			var environment = new TestCliEnvironment();

			environment.EnvironmentVariables.Add("LINQ2DB_QUERY_PASSWORD", ":memory:");

			var result = await RunCli(environment, "query", "--provider", "SQLite", "--connection-string", "Data Source={1}", "--password-env", "LINQ2DB_QUERY_PASSWORD", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryReportsMissingEnvironmentVariable()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source={1}", "--password-env", "LINQ2DB_QUERY_PASSWORD", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Environment variable 'LINQ2DB_QUERY_PASSWORD' specified for option '--password' is not set.");
			}
		}

		[Test]
		public async Task QueryCliLiteralOverridesConfigEnvironmentVariable()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionStringEnv": "LINQ2DB_QUERY_CONNECTION"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--connection-string", "Data Source=:memory:", "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryReadsConnectionStringFromConfigEnvironmentVariable()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionStringEnv": "LINQ2DB_QUERY_CONNECTION"
					}
				}
				""");

			environment.EnvironmentVariables.Add("LINQ2DB_QUERY_CONNECTION", "Data Source=:memory:");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryReadsConnectionSettingsFromConfigEnvironmentVariables()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source={0}",
						"userEnv": "LINQ2DB_QUERY_USER",
						"passwordEnv": "LINQ2DB_QUERY_PASSWORD"
					}
				}
				""");

			environment.EnvironmentVariables.Add("LINQ2DB_QUERY_USER", ":memory:");
			environment.EnvironmentVariables.Add("LINQ2DB_QUERY_PASSWORD", "ignored");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1 as Value");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("\"Value\":\"1\"");
				result.Error.   ShouldBeEmpty();
			}
		}

		[Test]
		public async Task QueryStillRequiresSqlOrSqlFileWithConfig()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config);

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Either '--sql' or '--sql-file' option must be specified.");
			}
		}

		[Test]
		public async Task QueryRejectsUnknownConfigProfile()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--profile", "uat", "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain($"Configuration file '{config}' doesn't contain 'uat' profile.");
			}
		}

		[Test]
		public async Task QueryRejectsSqlInConfigProfile()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"sql": "select 1"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql-file", "query.sql");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain($"Configuration file '{config}' profile 'default' contains unknown property 'sql'.");
			}
		}

		[Test]
		public async Task QueryRejectsUnknownConfigOutput()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"output": "xml"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain($"Configuration file '{config}' profile 'default' property 'output' has unknown value 'xml'.");
			}
		}

		[Test]
		public async Task QueryRejectsLegacyConfigUnsafeSql()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"unsafeSql": "deny"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain($"Configuration file '{config}' profile 'default' contains unknown property 'unsafeSql'.");
			}
		}

		[Test]
		public async Task QueryRejectsKebabCaseConfigProperty()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"max-rows": 10
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain($"Configuration file '{config}' profile 'default' contains unknown property 'max-rows'.");
			}
		}

		[Test]
		public async Task QueryConfigImpersonateRequiresUserAndPassword()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"impersonate": true
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain("Option '--impersonate' requires resolved '--user' and '--password' values.");
			}
		}

		[Test]
		public async Task QueryRejectsInvalidConfigImpersonate()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"impersonate": 1
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain($"Configuration file '{config}' profile 'default' property 'impersonate' must be boolean.");
			}
		}

		[Test]
		public async Task QueryRejectsInvalidConfigImpersonateMode()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"impersonateMode": "bad-mode"
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(-1);
				result.Error.   ShouldContain($"Configuration file '{config}' profile 'default' property 'impersonateMode' has unknown value 'bad-mode'.");
			}
		}

		[Test]
		public async Task QueryAcceptsCommandLineImpersonateModeSystemCode()
		{
			var result = await RunCli("query", "--provider", "SQLite", "--connection-string", "Data Source=:memory:", "--impersonate-mode", "8", "--sql", "select 1 as Id");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldBe("""[{"Id":"1"}]""");
			}
		}

		[Test]
		public async Task QueryAcceptsConfigImpersonateModeSystemCode()
		{
			var environment = new TestCliEnvironment();
			var config      = AddConfigFile(environment, """
				{
					"default": {
						"provider": "SQLite",
						"connectionString": "Data Source=:memory:",
						"impersonateMode": 8
					}
				}
				""");

			var result = await RunCli(environment, "query", "--config", config, "--sql", "select 1 as Id");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldBe("""[{"Id":"1"}]""");
			}
		}

		[Test]
		public async Task ExecuteHelpShowsJsonTableOutputDefault()
		{
			var result = await RunCli("help", "execute");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("--output");
				result.Output.  ShouldContain("default: json-table");
			}
		}

		[Test]
		public async Task QueryHelpShowsSqlInputOptions()
		{
			var result = await RunCli("help", "query");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("dotnet linq2db query <options>");
				result.Output.  ShouldContain("--config");
				result.Output.  ShouldContain("--profile");
				result.Output.  ShouldContain("--provider");
				result.Output.  ShouldContain("--provider-location");
				result.Output.  ShouldContain("dependencies must be available next to it or through normal application probing");
				result.Output.  ShouldContain("--connection-string");
				result.Output.  ShouldContain("--connection-string-env");
				result.Output.  ShouldContain("--user");
				result.Output.  ShouldContain("--user-env");
				result.Output.  ShouldContain("--password");
				result.Output.  ShouldContain("--password-env");
				result.Output.  ShouldContain("--credentials");
				result.Output.  ShouldContain("--impersonate");
				result.Output.  ShouldContain("run database access under resolved user/password credentials");
				result.Output.  ShouldContain("--impersonate-mode");
				result.Output.  ShouldContain("Windows impersonation logon mode");
				result.Output.  ShouldContain("network-cleartext");
				result.Output.  ShouldContain("system code for network cleartext logon");
				result.Output.  ShouldContain("--command-timeout");
				result.Output.  ShouldContain("--lock-timeout");
				result.Output.  ShouldContain("--max-rows");
				result.Output.  ShouldNotContain("--allow-unsafe-sql");
				result.Output.  ShouldContain("agents can analyze code together with live database data");
				result.Output.  ShouldContain("--output");
				result.Output.  ShouldContain("--output-file");
				result.Output.  ShouldContain("--overwrite");
				result.Output.  ShouldContain("json-table");
				result.Output.  ShouldContain("--sql");
				result.Output.  ShouldContain("--sql-file");
				result.Output.  ShouldContain("single user-provided SQL query text");
				result.Output.  ShouldContain("configure provider-specific connection timeout here");
				result.Output.  ShouldContain("SQL command timeout in seconds; 0 disables the option");
				result.Output.  ShouldContain("SQL Server, PostgreSQL, MySQL/MariaDB, and SQLite");
				result.Output.  ShouldContain("unsupported providers report a diagnostic");
				result.Output.  ShouldContain("maximum number of result rows to read; 0 disables the limit");
				result.Output.  ShouldContain("Examples:");
				result.Output.  ShouldContain("dotnet linq2db query --provider SQLite --connection-string \"Data Source=data.db\" --sql \"select * from Person\"");
				result.Output.  ShouldContain("dotnet linq2db query --provider SQLite --connection-string \"Data Source=data.db\" --sql-file query.sql");
				result.Output.  ShouldContain("dotnet linq2db query --config query.json --profile uat --command-timeout 30 --sql-file query.sql");
				result.Output.  ShouldContain("dotnet linq2db query --config query.json --profile uat --user readonly --password secret --sql-file query.sql");
				result.Output.  ShouldContain("dotnet linq2db query --config query.json --profile uat --output json-table --sql \"select p.Id, o.Id from Person p join Orders o on o.PersonId = p.Id\"");
				result.Output.  ShouldContain("dotnet linq2db query --provider DB2 --provider-location \"C:\\path\\to\\IBM.Data.Db2.dll\" --connection-string \"Server=localhost:50000;Database=testdb;UID=db2inst1;PWD=Password12!\" --sql \"select * from SYSIBM.SYSDUMMY1\"");
				result.Output.  ShouldContain("dotnet linq2db query --provider SQLite --connection-string \"Data Source=data.db\" --output csv --output-file result.csv --sql \"select * from Person\"");
			}
		}

		[Test]
		public async Task GeneralHelpShowsShortQueryCommandAndExample()
		{
			var result = await RunCli("help");

			using (Assert.EnterMultipleScope())
			{
				result.ExitCode.ShouldBe(0);
				result.Output.  ShouldContain("dotnet linq2db query <options> : execute read-oriented SQL query so agents can analyze code together with live database data");
				result.Output.  ShouldContain("dotnet linq2db execute <options> : execute write-capable SQL statement using a trusted profile with enableExecute set");
				result.Output.  ShouldContain("dotnet linq2db scaffold <options> : generate database data model classes from database schema");
				result.Output.  ShouldContain("dotnet linq2db query --provider SQLite --connection-string \"Data Source=data.db\" --sql \"select * from Person\"");
				result.Output.  ShouldContain("execute read-oriented SQL query against SQLite database and write JSON result to console");
			}
		}

		private static string CreateSqliteDatabase()
		{
			var fileName     = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"query-{Guid.NewGuid():N}.db");
			var dataProvider = DataConnection.GetDataProvider("SQLite", $"Data Source={fileName};Pooling=False")!;
			using var db     = new DataConnection(new DataOptions().UseConnectionString(dataProvider, $"Data Source={fileName};Pooling=False"));

			db.Execute("""
				create table Person
				(
					Id   integer not null primary key,
					Name text    not null
				)
				""");

			db.Execute("insert into Person (Id, Name) values (1, 'original')");

			return fileName;
		}

		private static string AddConfigFile(TestCliEnvironment environment, string content)
		{
			var fileName = $"query-{environment.Files.Count + 1}.json";

			environment.Files.Add(fileName, content);

			return fileName;
		}

		private static Task<CliResult> RunCli(params string[] arguments)
		{
			return RunCli(new TestCliEnvironment(), arguments);
		}

		private static async Task<CliResult> RunCli(TestCliEnvironment environment, params string[] arguments)
		{
			var exitCode = await new LinqToDBCliController().Execute(arguments, environment).ConfigureAwait(false);

			return new CliResult(exitCode, environment.Output, environment.ErrorOutput);
		}

		private sealed record CliResult(int ExitCode, string Output, string Error);

	}
}
