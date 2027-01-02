using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Configuration;
using LinqToDB.Data;
using LinqToDB.DataProvider;
using LinqToDB.DataProvider.DB2;
using LinqToDB.DataProvider.PostgreSQL;
using LinqToDB.DataProvider.SqlServer;
using LinqToDB.Extensions.DependencyInjection;
using LinqToDB.Interceptors;
using LinqToDB.Internal.DataProvider.DB2;
using LinqToDB.Internal.DataProvider.SqlServer;
using LinqToDB.Mapping;
using LinqToDB.Remote;

using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Data
{
	[TestFixture]
	public class DataConnectionTests : TestBase
	{
		[Test]
		public void UsingDataProvider([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var connectionString = DataConnection.GetConnectionString(context);
			var dataProvider     = DataConnection.GetDataProvider(context);

			using var conn = new DataConnection(new DataOptions().UseConnectionString(dataProvider, connectionString));
			var connection = conn.OpenDbConnection();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(connection.State, Is.EqualTo(ConnectionState.Open));
				Assert.That(conn.ConfigurationString, Is.EqualTo(dataProvider.Name));
			}
		}

		[Test]
		public void UsingDefaultConfiguration()
		{
			using var conn = new DataConnection();
			var connection = conn.OpenDbConnection();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(connection.State, Is.EqualTo(ConnectionState.Open));
				Assert.That(conn.ConfigurationString, Is.EqualTo(DataConnection.DefaultConfiguration));
			}
		}

#if !NETFRAMEWORK
		sealed class CodeSettings : ILinqToDBSettings
		{
			public IEnumerable<IDataProviderSettings>     DataProviders        => [];
			public string?                                DefaultConfiguration => "Second";
			public string?                                DefaultDataProvider  => null;
			public IEnumerable<IConnectionStringSettings> ConnectionStrings    =>
			[
				new CodeConnectionString("First",  "Data Source=first.db"),
				new CodeConnectionString("Second", "Data Source=second.db"),
			];
		}

		sealed class CodeConnectionString(string name, string connectionString) : IConnectionStringSettings
		{
			public string  ConnectionString => connectionString;
			public string  Name             => name;
			public string? ProviderName     => LinqToDB.ProviderName.SQLiteMS;
			public bool    IsGlobal         => false;
		}

		// NonParallelizable: replaces the process-global DataConnection.DefaultSettings / DefaultConfiguration (restored in finally).
		// Not built for .NET Framework: there DefaultSettings reset would drop the connection strings the test configuration registers one by one.
		[ActiveIssue(6570, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}\"Second\"{1}but was",
			Details = "DefaultSettings assigned in code does not apply its DefaultConfiguration; the first connection string wins. Provider-independent.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6570"), NonParallelizable]
		public void DefaultSettingsDefaultConfigurationIsApplied()
		{
			var oldSettings      = DataConnection.DefaultSettings;
			var oldConfiguration = DataConnection.DefaultConfiguration;
			var oldProvider      = DataConnection.DefaultDataProvider;

			try
			{
				// as in a fresh process: no default configuration yet
				DataConnection.DefaultConfiguration = null;
				DataConnection.DefaultSettings      = new CodeSettings();

				DataConnection.DefaultConfiguration.ShouldBe("Second");

				using var db = new DataConnection();

				db.ConfigurationString.ShouldBe("Second");
			}
			finally
			{
				DataConnection.DefaultSettings      = oldSettings;
				DataConnection.DefaultConfiguration = oldConfiguration;
				DataConnection.DefaultDataProvider  = oldProvider;
			}
		}
#endif

		[Test]
		public void Test3([IncludeDataSources(
			ProviderName.SqlServer2008,
			ProviderName.SqlServer2005,
			TestProvName.AllAccess,
			TestProvName.AllClickHouse)]
			string context)
		{
			using var conn = GetDataConnection(context);
			var connection = conn.OpenDbConnection();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(connection.State, Is.EqualTo(ConnectionState.Open));
				Assert.That(conn.ConfigurationString, Is.EqualTo(context));
			}

			if (context.EndsWith(".2005"))
			{
				var sdp = conn.DataProvider;
				Assert.That(sdp.Name, Is.EqualTo("SqlServer.2005"));
			}

			if (context.EndsWith(".2008"))
			{
				var sdp = conn.DataProvider;
				Assert.That(sdp.Name, Is.EqualTo("SqlServer.2008"));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5296")]
		public void ProviderDetectionDoesNotLeakConnection([IncludeDataSources(false, TestProvName.AllSqlServer, TestProvName.AllPostgreSQL)] string context)
		{
			var provider         = DataConnection.GetDataProvider(context);
			var connectionString = DataConnection.GetConnectionString(context);

			using var connection = provider.CreateConnection(connectionString);
			Assert.That(connection.State, Is.EqualTo(ConnectionState.Closed));

			// AutoDetect version detection on a caller-owned connection must leave it in the state it found it -
			// opening and not closing it leaks an open connection back to the caller (issue #5296).
			_ = context.IsAnyOf(TestProvName.AllSqlServer)
				? SqlServerTools .GetDataProvider(SqlServerVersion .AutoDetect, connection: connection)
				: PostgreSQLTools.GetDataProvider(PostgreSQLVersion.AutoDetect, connection: connection);

			Assert.That(connection.State, Is.EqualTo(ConnectionState.Closed));
		}

		[Test]
		public void EnumExecuteScalarTest()
		{
			using var dbm = new DataConnection();
			var gender = dbm.Execute<Gender>("select 'M'");

			Assert.That(gender, Is.EqualTo(Gender.Male));
		}

		[Test]
		public void GetDataProviderTest([IncludeDataSources(ProviderName.DB2, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			var connectionString = DataConnection.GetConnectionString(context);

			IDataProvider dataProvider;

			switch (context)
			{
				case ProviderName.DB2:
				{
					dataProvider = DataConnection.GetDataProvider("DB2", connectionString)!;

					Assert.That(dataProvider, Is.InstanceOf<DB2DataProvider>());

					var sqlServerDataProvider = (DB2DataProvider)dataProvider;

					Assert.That(sqlServerDataProvider.Version, Is.EqualTo(DB2Version.LUW));

					break;
				}

				case ProviderName.SqlServer2005:
				{
					dataProvider = DataConnection.GetDataProvider("System.Data.SqlClient", "MyConfig.2005", connectionString)!;

					Assert.That(dataProvider, Is.InstanceOf<SqlServerDataProvider>());

					var sqlServerDataProvider = (SqlServerDataProvider)dataProvider;

					Assert.That(sqlServerDataProvider.Version, Is.EqualTo(SqlServerVersion.v2005));

					dataProvider = DataConnection.GetDataProvider("System.Data.SqlClient", connectionString)!;
					sqlServerDataProvider = (SqlServerDataProvider)dataProvider;

					Assert.That(sqlServerDataProvider.Version, Is.EqualTo(SqlServerVersion.v2005));

					break;
				}

				case ProviderName.SqlServer2008:
				{
					dataProvider = DataConnection.GetDataProvider("SqlServer", connectionString)!;

					Assert.That(dataProvider, Is.InstanceOf<SqlServerDataProvider>());

					var sqlServerDataProvider = (SqlServerDataProvider)dataProvider;

					Assert.That(sqlServerDataProvider.Version, Is.EqualTo(SqlServerVersion.v2008));

					dataProvider = DataConnection.GetDataProvider("System.Data.SqlClient", connectionString)!;
					sqlServerDataProvider = (SqlServerDataProvider)dataProvider;

					Assert.That(sqlServerDataProvider.Version, Is.EqualTo(SqlServerVersion.v2008));

					break;
				}

				case ProviderName.SqlServer2012:
				{
					dataProvider = DataConnection.GetDataProvider("SqlServer.2012", connectionString)!;

					Assert.That(dataProvider, Is.InstanceOf<SqlServerDataProvider>());

					var sqlServerDataProvider = (SqlServerDataProvider)dataProvider;

					Assert.That(sqlServerDataProvider.Version, Is.EqualTo(SqlServerVersion.v2012));

					dataProvider = DataConnection.GetDataProvider("System.Data.SqlClient", connectionString)!;
					sqlServerDataProvider = (SqlServerDataProvider)dataProvider;

					Assert.That(sqlServerDataProvider.Version, Is.EqualTo(SqlServerVersion.v2012));

					break;
				}

				case ProviderName.SqlServer2014:
				{
					dataProvider = DataConnection.GetDataProvider("SqlServer", "SqlServer.2014", connectionString)!;

					Assert.That(dataProvider, Is.InstanceOf<SqlServerDataProvider>());

					var sqlServerDataProvider = (SqlServerDataProvider)dataProvider;

					Assert.That(sqlServerDataProvider.Version, Is.EqualTo(SqlServerVersion.v2014));

					dataProvider = DataConnection.GetDataProvider("System.Data.SqlClient", connectionString)!;
					sqlServerDataProvider = (SqlServerDataProvider)dataProvider;

					Assert.That(sqlServerDataProvider.Version, Is.EqualTo(SqlServerVersion.v2014));

					break;
				}

				case ProviderName.SqlServer2017:
					{
						dataProvider = DataConnection.GetDataProvider("SqlServer", "SqlServer.2017", connectionString)!;

						Assert.That(dataProvider, Is.InstanceOf<SqlServerDataProvider>());

						var sqlServerDataProvider = (SqlServerDataProvider)dataProvider;

						Assert.That(sqlServerDataProvider.Version, Is.EqualTo(SqlServerVersion.v2017));

						dataProvider = DataConnection.GetDataProvider("System.Data.SqlClient", connectionString)!;
						sqlServerDataProvider = (SqlServerDataProvider)dataProvider;

						Assert.That(sqlServerDataProvider.Version, Is.EqualTo(SqlServerVersion.v2017));

						break;
					}
			}
		}

		private sealed class TestConnectionInterceptor : ConnectionInterceptor
		{
			private readonly Action<ConnectionEventData, DbConnection>? _onConnectionOpening;
			private readonly Action<ConnectionEventData, DbConnection>? _onConnectionOpened;

			private readonly Func<ConnectionEventData, DbConnection, CancellationToken, Task>? _onConnectionOpeningAsync;
			private readonly Func<ConnectionEventData, DbConnection, CancellationToken, Task>?  _onConnectionOpenedAsync;

			public TestConnectionInterceptor(
				Action<ConnectionEventData, DbConnection>? onConnectionOpening,
				Action<ConnectionEventData, DbConnection>? onConnectionOpened,
				Func<ConnectionEventData, DbConnection, CancellationToken, Task>? onConnectionOpeningAsync,
				Func<ConnectionEventData, DbConnection, CancellationToken, Task>? onConnectionOpenedAsync)
			{
				_onConnectionOpening = onConnectionOpening;
				_onConnectionOpened  = onConnectionOpened;
				_onConnectionOpeningAsync = onConnectionOpeningAsync;
				_onConnectionOpenedAsync = onConnectionOpenedAsync;
			}

			public override void ConnectionOpened(ConnectionEventData eventData, DbConnection connection)
			{
				_onConnectionOpened?.Invoke(eventData, connection);
				base.ConnectionOpened(eventData, connection);
			}

			public override async Task ConnectionOpenedAsync(ConnectionEventData eventData, DbConnection connection, CancellationToken cancellationToken)
			{
				if (_onConnectionOpenedAsync != null)
					await _onConnectionOpenedAsync(eventData, connection, cancellationToken);

				await base.ConnectionOpenedAsync(eventData, connection, cancellationToken);
			}

			public override void ConnectionOpening(ConnectionEventData eventData, DbConnection connection)
			{
				_onConnectionOpening?.Invoke(eventData, connection);
				base.ConnectionOpening(eventData, connection);
			}

			public override async Task ConnectionOpeningAsync(ConnectionEventData eventData, DbConnection connection, CancellationToken cancellationToken)
			{
				if (_onConnectionOpeningAsync != null)
					await _onConnectionOpeningAsync(eventData, connection, cancellationToken);

				await base.ConnectionOpeningAsync(eventData, connection, cancellationToken);
			}
		}

		[Test]
		public void TestOpenEvent()
		{
			var opened = false;
			var openedAsync = false;
			using var conn = new DataConnection();
			conn.AddInterceptor(new TestConnectionInterceptor(
				null,
				(args, cn) => opened = true,
				null,
				async (args, cn, се) => await Task.Run(() => openedAsync = true)));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(opened, Is.False);
				Assert.That(openedAsync, Is.False);

				var connection = conn.OpenDbConnection();
				Assert.That(connection!.State, Is.EqualTo(ConnectionState.Open));
				Assert.That(opened, Is.True);
				Assert.That(openedAsync, Is.False);
			}
		}

		[Test]
		public async Task TestAsyncOpenEvent()
		{
			var opened = false;
			var openedAsync = false;
			using var conn = new DataConnection();
			conn.AddInterceptor(new TestConnectionInterceptor(
				null,
				(args, cn) => opened = true,
				null,
				async (args, cn, ct) => await Task.Run(() => openedAsync = true, ct)));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(opened, Is.False);
				Assert.That(openedAsync, Is.False);
			}

			await conn.SelectAsync(() => 1);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(opened, Is.False);
				Assert.That(openedAsync, Is.True);
			}
		}

		[Test]
		public void TestOpenEventWithoutHandlers()
		{
			using var conn = new DataConnection();
			var connection = conn.OpenDbConnection();
			Assert.That(connection.State, Is.EqualTo(ConnectionState.Open));
		}

		[Test]
		public async Task TestAsyncOpenEventWithoutHandlers()
		{
			using var conn = new DataConnection();
			await conn.SelectAsync(() => 1);
		}

		[Test]
		public void TestServiceCollection1([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var collection = new ServiceCollection();
			collection.AddLinqToDB((serviceProvider, options) => options.UseConfiguration(context));
			var provider = collection.BuildServiceProvider();
			var con = provider.GetRequiredService<IDataContext>();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(con, Is.InstanceOf<DataConnection>());
				Assert.That(((DataConnection)con).ConfigurationString, Is.EqualTo(context));
			}
		}

		[Test]
		public void TestServiceCollection2([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var collection = new ServiceCollection();
			collection.AddLinqToDBContext<DataConnection>((serviceProvider, options) => options.UseConfiguration(context));
			var provider = collection.BuildServiceProvider();
			var con = provider.GetRequiredService<DataConnection>();
			Assert.That(con.ConfigurationString, Is.EqualTo(context));
		}

		[Test]
		public void TestServiceCollection3([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var collection = new ServiceCollection();
			collection.AddTransient<DummyService>();
			collection.AddLinqToDBContext<DbConnection3>((serviceProvider, options) => options.UseConfiguration(context));
			var provider = collection.BuildServiceProvider();
			var con = provider.GetRequiredService<DbConnection3>();
			Assert.That(con.ConfigurationString, Is.EqualTo(context));
		}

		[Test]
		public void TestServiceCollection4([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var collection = new ServiceCollection();

			collection
				.AddTransient<DummyService>()
				.AddLinqToDBContext<DbConnection4>(serviceProvider => new DbConnection4(new DataOptions<IDataContext>(new DataOptions().UseConfiguration(context))));

			var provider = collection.BuildServiceProvider();
			var con      = provider.GetRequiredService<DbConnection4>();
			_            = provider.GetRequiredService<IDataContextFactory<DbConnection4>>();

			Assert.That(con.ConfigurationString, Is.EqualTo(context));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4326")]
		public void TestServiceCollection_ServiceTypeWithImplementationOptions([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var collection = new ServiceCollection();
			collection.AddLinqToDBContext<IDataContext, DbConnection1>((serviceProvider, options) => options.UseConfiguration(context));
			var provider = collection.BuildServiceProvider();
			var con = provider.GetRequiredService<IDataContext>();
			Assert.That(con, Is.TypeOf<DbConnection1>());
			Assert.That(con.ConfigurationString, Is.EqualTo(context));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4326")]
		public void TestServiceCollection_ServiceTypeWithServiceTypeOptions([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var collection = new ServiceCollection();
			collection.AddLinqToDBContext<IDataContext, DbConnection4>((serviceProvider, options) => options.UseConfiguration(context));
			var provider = collection.BuildServiceProvider();
			var con = provider.GetRequiredService<IDataContext>();
			Assert.That(con, Is.TypeOf<DbConnection4>());
			Assert.That(con.ConfigurationString, Is.EqualTo(context));
		}

		public class DbConnection1 : DataConnection
		{
			public DbConnection1(DataOptions<DbConnection1> options) : base(options.Options)
			{
			}
		}

		public class DbConnection2 : DataConnection
		{
			public DbConnection2(DataOptions<DbConnection2> options) : base(options.Options)
			{
			}
		}

		public class DummyService;

		public class DbConnection3 : DataConnection
		{
			public DbConnection3(DummyService service, DataOptions options) : base(options)
			{
			}
		}

		public class DbConnection4 : DataConnection
		{
			public DbConnection4(DataOptions<IDataContext> options) : base(options.Options)
			{
			}
		}

		public class DbConnection5 : DataConnection
		{
			public DbConnection5(DataOptions options) : base(options)
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(options.DataContextOptions.CommandTimeout, Is.EqualTo(91));
					Assert.That(CommandTimeout,                            Is.EqualTo(91));
				}
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4476")]
		public void TestServiceCollection_CommandTimeoutPreserved([DataSources(false)] string context)
		{
			var collection = new ServiceCollection();

			collection.AddLinqToDBContext<DbConnection5>((_, options) => options.UseConfiguration(context).UseCommandTimeout(91));

			var provider = collection.BuildServiceProvider();
			var con      = provider.GetRequiredService<DbConnection5>();

			Assert.That(con.ConfigurationString, Is.EqualTo(context));
		}

		[Test]
		public void TestSettingsPerDb([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var collection = new ServiceCollection();
			collection.AddLinqToDBContext<DbConnection1>((provider, options) => options.UseConfiguration(context));
			collection.AddLinqToDBContext<DbConnection2>((provider, options) => options);

			var serviceProvider = collection.BuildServiceProvider();
			var c1 = serviceProvider.GetRequiredService<DbConnection1>();
			var c2 = serviceProvider.GetRequiredService<DbConnection2>();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(c1.ConfigurationString, Is.EqualTo(context));
				Assert.That(c2.ConfigurationString, Is.EqualTo(DataConnection.DefaultConfiguration));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4811")]
		public void TestServiceCollection_DistinctConnectionStringPerContextType()
		{
			var collection = new ServiceCollection();
			var cs1 = "cs1";
			var cs2 = "cs2";

			collection.AddLinqToDBContext<DbConnection1>((provider, options) => options.UseConnectionString(ProviderName.SqlServer2022, cs1));
			collection.AddLinqToDBContext<DbConnection2>((provider, options) => options.UseConnectionString(ProviderName.SqlServer2022, cs2));

			var serviceProvider = collection.BuildServiceProvider();
			var c1 = serviceProvider.GetRequiredService<DbConnection1>();
			var c2 = serviceProvider.GetRequiredService<DbConnection2>();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(c1.ConnectionString, Is.EqualTo(cs1));
				Assert.That(c2.ConnectionString, Is.EqualTo(cs2));
			}
		}

		public class DbConnection11 : DataConnection
		{
			public DbConnection11(DataOptions options) : base(options)
			{
			}
		}

		public class DbConnection12 : DataConnection
		{
			public DbConnection12(DataOptions options) : base(options)
			{
			}
		}

		[ActiveIssue(4811, ErrorMessage = "Assert.That(c2.ConnectionString, Is.EqualTo(cs2))",
			Details = "the second registration comes back with the first one's connection string - #4811's subject.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4811")]
		public void TestServiceCollection_DistinctConnectionStringPerContextTypeWithPlainOptions()
		{
			var collection = new ServiceCollection();
			var cs1 = "cs1";
			var cs2 = "cs2";

			collection.AddLinqToDBContext<DbConnection11>((provider, options) => options.UseConnectionString(ProviderName.SqlServer2022, cs1));
			collection.AddLinqToDBContext<DbConnection12>((provider, options) => options.UseConnectionString(ProviderName.SqlServer2022, cs2));

			var serviceProvider = collection.BuildServiceProvider();
			var c1 = serviceProvider.GetRequiredService<DbConnection11>();
			var c2 = serviceProvider.GetRequiredService<DbConnection12>();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(c1.ConnectionString, Is.EqualTo(cs1));
				Assert.That(c2.ConnectionString, Is.EqualTo(cs2));
			}
		}

		// informix connection limits interfere with test
		[Test]
		[NoBaselines("Multi-threading")]
		public void MultipleConnectionsTest([DataSources(TestProvName.AllInformix)] string context)
		{
			using var psr = new Tests.Remote.ServerContainer.PortStatusRestorer(GetServerContainer(), false);

			var exceptions = new ConcurrentStack<Exception>();

			var threads = Enumerable
				.Range(1, 10)
				.Select(n => new Thread(() =>
				{
					try
					{
						using var db = GetDataContext(context);
						db.Parent.ToList();
					}
					catch (Exception e)
					{
						exceptions.Push(e);
					}
				}))
				.ToArray();

			foreach (var thread in threads) thread.Start();
			foreach (var thread in threads) thread.Join();

			if (!exceptions.IsEmpty)
				throw new AggregateException(exceptions);
		}

		// one provider: how options are resolved doesn't depend on the database
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6328, https://github.com/linq2db/linq2db/issues/6819")]
		public void SharedOptionsFirstUsedConcurrently([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			var connectionString = DataConnection.GetConnectionString(context);
			var dataProvider     = DataConnection.GetDataProvider(context);

			DataOptions? released = null;
			var          ready    = 0;
			var          finished = false;
			var          failures = new ConcurrentStack<string>();

			var secondUser = new Thread(() =>
			{
				DataOptions? options = null;

				while (true)
				{
					Interlocked.Increment(ref ready);

					// spins because the collision window is shorter than a thread switch
					for (var spin = 1; ReferenceEquals(Volatile.Read(ref released), options); spin++)
					{
						if (Volatile.Read(ref finished))
							return;

						if (spin % 1000 == 0)
							Thread.Yield();
					}

					options = Volatile.Read(ref released);
					OpenConnection(options!);
				}
			})
			{
				IsBackground = true,
			};

			secondUser.Start();

			var stopwatch = Stopwatch.StartNew();

			// only the first connections created from an options instance can collide, so each round needs a new instance
			for (var round = 1; round <= 50_000 && failures.IsEmpty && stopwatch.Elapsed < TimeSpan.FromSeconds(5); round++)
			{
				DataOptions options = null!;

				// the second thread needs some time to react, how much depends on the machine
				var delay = round % 2 == 0 ? 0 : round % 64;

				// the factory is the last user code that runs before the resolved settings are saved
				options = new DataOptions(new ConnectionOptions(
					ConnectionString    : connectionString,
					DataProviderFactory : _ =>
					{
						Volatile.Write(ref released, options);
						Thread.SpinWait(delay);
						return dataProvider;
					}));

				while (Volatile.Read(ref ready) < round && failures.IsEmpty)
				{
					if (stopwatch.Elapsed > TimeSpan.FromMinutes(1))
						failures.Push("The second thread doesn't respond");

					Thread.Yield();
				}

				OpenConnection(options);
			}

			Volatile.Write(ref finished, true);

			if (!secondUser.Join(TimeSpan.FromMinutes(1)))
				failures.Push("The second thread doesn't stop");

			TestContext.Out.WriteLine($"Rounds: {ready}, time: {stopwatch.Elapsed}");

			failures.ShouldBeEmpty();

			void OpenConnection(DataOptions options)
			{
				try
				{
					using var db = new DataConnection(options);

					if (db.MappingSchema       == null) failures.Push(nameof(db.MappingSchema));
					if (db.ConnectionString    == null) failures.Push(nameof(db.ConnectionString));
					if (db.ConfigurationString == null) failures.Push(nameof(db.ConfigurationString));
				}
				catch (Exception e)
				{
					// an exception must not stop a thread: the other one would wait for it forever
					failures.Push(e.ToString());
				}
			}
		}

		// one provider: how options are resolved doesn't depend on the database
		[Test]
		public void EnableContextSchemaEditWithSharedOptions([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			var connectionString = DataConnection.GetConnectionString(context);
			var dataProvider     = DataConnection.GetDataProvider(context);

			var options = new DataOptions()
				.UseConnectionString(dataProvider, connectionString)
				.UseEnableContextSchemaEdit(true);

			// the first connection resolves the settings, the second one reuses them
			using var db1 = new DataConnection(options);
			using var db2 = new DataConnection(options);

			db1.MappingSchema.ShouldNotBeSameAs(dataProvider.MappingSchema);
			db2.MappingSchema.ShouldNotBeSameAs(dataProvider.MappingSchema);
			db2.MappingSchema.ShouldNotBeSameAs(db1.MappingSchema);

			db1.MappingSchema.AddScalarType(typeof(Parent));

			db1.MappingSchema
				.IsScalarType(typeof(Parent))
				.ShouldBeTrue();

			db2.MappingSchema
				.IsScalarType(typeof(Parent))
				.ShouldBeFalse();
		}

		// one provider: how options are resolved doesn't depend on the database
		[Test]
		public void EnableContextSchemaEditDiffersInSharedOptions([IncludeDataSources(ProviderName.SQLiteMS)] string context, [Values] bool editableFirst)
		{
			var connectionString = DataConnection.GetConnectionString(context);
			var dataProvider     = DataConnection.GetDataProvider(context);

			var first = new DataOptions()
				.UseConnectionString(dataProvider, connectionString)
				.UseEnableContextSchemaEdit(editableFirst);

			// has the same ConnectionOptions instance
			var second = first.UseEnableContextSchemaEdit(!editableFirst);

			// the first connection resolves the settings, the second one reuses them
			using var db1 = new DataConnection(first);
			using var db2 = new DataConnection(second);

			var editable = editableFirst ? db1 : db2;
			var readOnly = editableFirst ? db2 : db1;

			editable.MappingSchema.ShouldNotBeSameAs(dataProvider.MappingSchema);
			readOnly.MappingSchema.ShouldBeSameAs(dataProvider.MappingSchema);
		}

		// one provider: how options are resolved doesn't depend on the database
		[Test]
		public void EnableContextSchemaEditWithExistingConnection([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			var dataProvider = DataConnection.GetDataProvider(context);

			using var connection = dataProvider.CreateConnection(DataConnection.GetConnectionString(context));

			var editable = new DataOptions()
				.UseConnection(dataProvider, connection)
				.UseEnableContextSchemaEdit(true);

			// has the same ConnectionOptions instance
			var readOnly = editable.UseEnableContextSchemaEdit(false);

			using var db1 = new DataConnection(editable);
			using var db2 = new DataConnection(readOnly);

			db1.MappingSchema.ShouldNotBeSameAs(dataProvider.MappingSchema);
			db2.MappingSchema.ShouldBeSameAs(dataProvider.MappingSchema);
		}

		// one provider: how options are resolved doesn't depend on the database
		[Test]
		public void EnableContextSchemaEditIgnoredWithMappingSchema([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			var connectionString = DataConnection.GetConnectionString(context);
			var dataProvider     = DataConnection.GetDataProvider(context);

			var options = new DataOptions()
				.UseConnectionString(dataProvider, connectionString)
				.UseMappingSchema(new MappingSchema())
				.UseEnableContextSchemaEdit(true);

			// the first connection resolves the settings, the second one reuses them
			using var db1 = new DataConnection(options);
			using var db2 = new DataConnection(options);

			db2.MappingSchema.ShouldBeSameAs(db1.MappingSchema);
		}

		[Test]
		public async Task DataConnectionCloseAsync([DataSources(false)] string context)
		{
			var db = GetDataContext(context);

			try
			{
				await db.GetTable<Parent>().ToListAsync();
			}
			finally
			{
				var tid = Environment.CurrentManagedThreadId;

				await db.CloseAsync();

				db.Dispose();

				if (tid == Environment.CurrentManagedThreadId)
					Assert.Inconclusive("Executed synchronously due to lack of async support or there were no underlying async operations");
			}
		}

		[Test]
		public async Task DataConnectionDisposeAsync([DataSources(false)] string context)
		{
			var db = GetDataContext(context);

			try
			{
				await db.GetTable<Parent>().ToListAsync();
			}
			finally
			{
				var tid = Environment.CurrentManagedThreadId;

				await db.DisposeAsync();

				if (tid == Environment.CurrentManagedThreadId)
					Assert.Inconclusive("Executed synchronously due to lack of async support or there were no underlying async operations");
			}
		}

		[Test]
		public void TestOnBeforeConnectionOpenEvent()
		{
			var open = false;
			var openAsync = false;
			using var conn = new DataConnection();
			conn.AddInterceptor(new TestConnectionInterceptor(
				(args, cn) =>
				{
					if (cn.State == ConnectionState.Closed)
						open = true;
				},
				null,
				async (args, cn, ct) => await Task.Run(() =>
				{
					if (cn.State == ConnectionState.Closed)
						openAsync = true;
				}, ct),
				null)
			);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(open, Is.False);
				Assert.That(openAsync, Is.False);
				var connection = conn.OpenDbConnection();
				Assert.That(connection!.State, Is.EqualTo(ConnectionState.Open));
				Assert.That(open, Is.True);
				Assert.That(openAsync, Is.False);
			}
		}

		[Test]
		public async Task TestAsyncOnBeforeConnectionOpenEvent()
		{
			var open = false;
			var openAsync = false;
			using var conn = new DataConnection();
			conn.AddInterceptor(new TestConnectionInterceptor(
				(args, cn) =>
				{
					if (cn.State == ConnectionState.Closed)
						open = true;
				},
				null,
				async (args, cn, ct) => await Task.Run(() =>
				{
					if (cn.State == ConnectionState.Closed)
						openAsync = true;
				}, ct),
				null)
			);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(open, Is.False);
				Assert.That(openAsync, Is.False);
			}

			await conn.SelectAsync(() => 1);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(open, Is.False);
				Assert.That(openAsync, Is.True);
			}
		}

		[Test]
		[Explicit]
		public void CommandTimeoutTest([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataConnection(context);
			var forUpdate = db.Person.First();
			db.QueryHints.Add("WAITFOR DELAY '00:01';");
			var start = DateTimeOffset.Now;
			try
			{
				db.Update(forUpdate);
			}
			catch { }
			finally
			{
				var time = DateTimeOffset.Now - start;
				Assert.That(time, Is.GreaterThanOrEqualTo(TimeSpan.FromSeconds(29)));
				Assert.That(time, Is.LessThan(TimeSpan.FromSeconds(32)));
			}

			start = DateTimeOffset.Now;
			try
			{
				db.CommandTimeout = 10;
				db.Update(forUpdate);
			}
			catch { }
			finally
			{
				var time = DateTimeOffset.Now - start;
				Assert.That(time, Is.GreaterThanOrEqualTo(TimeSpan.FromSeconds(9)));
				Assert.That(time, Is.LessThan(TimeSpan.FromSeconds(12)));
			}

			start = DateTimeOffset.Now;
			db.CommandTimeout = 0;
			db.Update(forUpdate);
			var time2 = DateTimeOffset.Now - start;
			Assert.That(time2, Is.GreaterThanOrEqualTo(TimeSpan.FromSeconds(59)));
			Assert.That(time2, Is.LessThan(TimeSpan.FromSeconds(62)));
		}

		[Table("Categories")]
		public class Category
		{
			[PrimaryKey, Identity] public int     CategoryID;
			[Column, NotNull] public string  CategoryName = null!;
			[Column]          public string? Description;

			[Association(ThisKey = "CategoryID", OtherKey = "CategoryID")]
			public List<Product> Products = null!;

			public static readonly Category[] Data = new[]
			{
				new Category() { CategoryID = 1, CategoryName = "Name 1", Description = "Desc 1" },
				new Category() { CategoryID = 2, CategoryName = "Name 2", Description = "Desc 2" },
			};
		}

		[Table(Name = "Products")]
		public class Product
		{
			[PrimaryKey, Identity]                                         public int       ProductID;
			[Column, NotNull]                                              public string    ProductName = null!;
			[Column]                                                       public int?      CategoryID;
			[Column]                                                       public string?   QuantityPerUnit;
			[Association(ThisKey = "CategoryID", OtherKey = "CategoryID")] public Category? Category;

			public static readonly Product[] Data = new[]
			{
				new Product() { ProductID = 1, ProductName = "Prod 1", CategoryID = 1, QuantityPerUnit = "q 1" },
				new Product() { ProductID = 2, ProductName = "Prod 2", CategoryID = 1, QuantityPerUnit = "q 2" },
				new Product() { ProductID = 3, ProductName = "Prod 3", CategoryID = 3, QuantityPerUnit = "q 3" },
				new Product() { ProductID = 4, ProductName = "Prod 4", CategoryID = 3, QuantityPerUnit = "q 4" },
				new Product() { ProductID = 5, ProductName = "Prod 5", CategoryID = 1, QuantityPerUnit = "q 5" },
				new Product() { ProductID = 6, ProductName = "Prod 6", CategoryID = 1, QuantityPerUnit = "q 6" },
			};
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/962")]
		public void DisposeFlagIsKeptOnConnectionCloning([DataSources(false)] string context, [Values] bool withScope)
		{
			if (withScope && (
				context == ProviderName.DB2                     ||
				context == ProviderName.InformixDB2             ||
				context == ProviderName.SapHanaNative           ||
				context == ProviderName.SqlCe                   ||
				context == ProviderName.Sybase                  ||
				context.IsAnyOf(TestProvName.AllMySqlConnector) ||
				context.IsAnyOf(TestProvName.AllClickHouse)     ||
				context.IsAnyOf(TestProvName.AllFirebird)       ||
				context.IsAnyOf(TestProvName.AllOracle)         ||
				context.IsAnyOf(TestProvName.AllPostgreSQL)     ||
				context.IsAnyOf(TestProvName.AllSqlServer)      ||
				context.IsAnyOf(TestProvName.AllSQLiteClassic)))
			{
				// DB2: ERROR [58005] [IBM][DB2.NET] SQL0902 An unexpected exception has occurred in  Process: 22188 Thread 16 AppDomain: Name:domain-1b9769ae-linq2db.Tests.dll
				// Firebird: SQL error code = -204 Table unknown CATEGORIES
				// Informix DB2: ERROR [2E000] [IBM] SQL1001N  "<DBNAME>" is not a valid database name.  SQLSTATE=2E000
				// MySqlConnector: XAER_RMFAIL: The command cannot be executed when global transaction is in the  ACTIVE state
				// Oracle: Connection is already part of a local or a distributed transaction
				// PostgreSQL: Nested/Concurrent transactions aren't supported.
				// SQLite.Classic: No transaction is active on this connection
				// SAP HANA native: The rollback was caused by an unspecified reason: XA Transaction is rolled back.
				// SQL Server: Cannot drop the table 'Categories', because it does not exist or you do not have permission.
				// SQLCE: SqlCeConnection does not support nested transactions.
				// Sybase native: just crashes without details (as usual for this "provider")
				// ClickHouse doesn't support transactions
				Assert.Inconclusive("Provider not configured or has issues with TransactionScope or doesn't support DDL in distributed transactions");
			}

			using var scope  = withScope ? new TransactionScope() : null;
			using var db     = GetDataContext(context);
			using var tc     = db.CreateLocalTable(Category.Data);
			using var tp     = db.CreateLocalTable(Product.Data);
			var categoryDtos = db.GetTable<Category>().LoadWith(c => c.Products).ToList();
		}

		[Table]
		sealed class TransactionScopeTable
		{
			[Column] public int Id { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2676")]
		public void TransactionScopeIgnoredForAlreadyOpenedConnection([IncludeDataSources(false, TestProvName.AllSqlServer)] string context)
		{
			using (var db = GetDataContext(context))
			{
				db.DropTable<TransactionScopeTable>(throwExceptionIfNotExists: false);
				db.CreateTable<TransactionScopeTable>();
			}

			try
			{
				using var db = GetDataContext(context);
				db.GetTable<TransactionScopeTable>().Insert(() => new TransactionScopeTable() { Id = 1 });
				using (var transaction = new TransactionScope(TransactionScopeOption.Required, TransactionScopeAsyncFlowOption.Enabled))
				{
					// this query will be executed outside of TransactionScope transaction as it wasn't enlisted into connection
					// will change when https://github.com/linq2db/linq2db/issues/2676 implemented
					db.GetTable<TransactionScopeTable>().Insert(() => new TransactionScopeTable() { Id = 2 });

					Transaction.Current!.Rollback();
				}

				db.GetTable<TransactionScopeTable>().Insert(() => new TransactionScopeTable() { Id = 3 });

				var ids = db.GetTable<TransactionScopeTable>().Select(_ => _.Id).OrderBy(_ => _).ToArray();

				Assert.That(ids, Has.Length.EqualTo(3));
			}
			finally
			{
				using var db = GetDataContext(context);
				db.DropTable<TransactionScopeTable>(throwExceptionIfNotExists: false);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2676")]
		public void TransactionScopeEnlistsConnectionOpenedInsideScope([IncludeDataSources(false, TestProvName.AllSqlServer)] string context)
		{
			using (var db = GetDataContext(context))
			{
				db.DropTable<TransactionScopeTable>(throwExceptionIfNotExists: false);
				db.CreateTable<TransactionScopeTable>();
			}

			try
			{
				using var db = GetDataContext(context);
				using (var transaction = new TransactionScope(TransactionScopeOption.Required, TransactionScopeAsyncFlowOption.Enabled))
				{
					db.GetTable<TransactionScopeTable>().Insert(() => new TransactionScopeTable() { Id = 2 });

					Transaction.Current!.Rollback();
				}

				db.GetTable<TransactionScopeTable>().Insert(() => new TransactionScopeTable() { Id = 3 });

				var ids = db.GetTable<TransactionScopeTable>().Select(_ => _.Id).OrderBy(_ => _).ToArray();

				Assert.That(ids, Has.Length.EqualTo(1));
				Assert.That(ids[0], Is.EqualTo(3));
			}
			finally
			{
				using var db = GetDataContext(context);
				db.DropTable<TransactionScopeTable>(throwExceptionIfNotExists: false);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2676")]
		public void TransactionScopeEnlistsExplicitlyForOpenedConnection([IncludeDataSources(false, TestProvName.AllSqlServer)] string context)
		{
			using (var db = GetDataContext(context))
			{
				db.DropTable<TransactionScopeTable>(throwExceptionIfNotExists: false);
				db.CreateTable<TransactionScopeTable>();
			}

			try
			{
				using var db = GetDataConnection(context);
				db.GetTable<TransactionScopeTable>().Insert(() => new TransactionScopeTable() { Id = 1 });
				using (var transaction = new TransactionScope(TransactionScopeOption.Required, TransactionScopeAsyncFlowOption.Enabled))
				{
					db.OpenDbConnection().EnlistTransaction(Transaction.Current);
					db.GetTable<TransactionScopeTable>().Insert(() => new TransactionScopeTable() { Id = 2 });

					Transaction.Current!.Rollback();
				}

				db.GetTable<TransactionScopeTable>().Insert(() => new TransactionScopeTable() { Id = 3 });

				var ids = db.GetTable<TransactionScopeTable>().Select(_ => _.Id).OrderBy(_ => _).ToArray();

				Assert.That(ids, Has.Length.EqualTo(2));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(ids[0], Is.EqualTo(1));
					Assert.That(ids[1], Is.EqualTo(3));
				}
			}
			finally
			{
				using var db = GetDataContext(context);
				db.DropTable<TransactionScopeTable>(throwExceptionIfNotExists: false);
			}
		}

		#region MARS Support Tests (https://github.com/linq2db/linq2db/issues/2643)

		// Following providers allow multiple active data readers on same command:
		// ORACLE: Oracle.DataAccess
		// ORACLE: Oracle.ManagedDataAccess(.Core)
		// SQLCE : System.Data.SqlServerCe
		// SQLITE: Microsoft.Data.Sqlite (prior to v2.1.0)
		// SYBASE: AdoNetCore.AseClient
		// ACCESS: LibRed.Ado
		[Test]
		public void MARS_MultipleDataReadersOnSameCommand_Supported(
			[IncludeDataSources(false,
				TestProvName.AllOracle,
				ProviderName.SqlCe,
				// depends on connection pool size
				//ProviderName.ClickHouseDriver,
				ProviderName.SybaseManaged,
				TestProvName.AllAccessLibRed)] string context)
		{
			using var db = GetDataConnection(context);
			if (db.DataProvider is SqlServerDataProvider && !IsSqlServerMarsEnabled(db))
				Assert.Ignore("MARS not enabled");

			var cnt1 = db.Person.Count();
			var cnt2 = 0;
			db.Person.ToList();
			var sql = db.LastQuery!;

			// we need to use raw ADO.NET for this test, as we ADO.NET test provider behavior without linq2db
			using (var cmd = db.OpenDbConnection().CreateCommand())
			{
				cmd.CommandText = sql;
				using var reader1 = cmd.ExecuteReader();
				while (reader1.Read())
				{
					cnt2++;

					// open another reader on same command
					var cnt3 = 0;
					using (var reader2 = cmd.ExecuteReader())
					{
						while (reader2.Read())
						{
							cnt3++;
						}
					}

					Assert.That(cnt3, Is.GreaterThan(0));
				}
			}

			using (Assert.EnterMultipleScope())
			{
				Assert.That(cnt1, Is.GreaterThan(0));
				Assert.That(cnt2, Is.EqualTo(cnt1));
			}
		}

		[Test]
		public void MARS_MultipleDataReadersOnSameCommand_NotSupported(
			[DataSources(false,
				ProviderName.ClickHouseDriver,
				TestProvName.AllOracle,
				ProviderName.SqlCe,
				ProviderName.SQLiteMS,
				ProviderName.SybaseManaged,
				TestProvName.AllDuckDB,
				TestProvName.AllAccessLibRed)] string context)
		{
			using (var db = GetDataConnection(context))
			{
				if (db.DataProvider is SqlServerDataProvider && !IsSqlServerMarsEnabled(db))
					Assert.Ignore("MARS not enabled");

				db.Person.ToList();
				var sql = db.LastQuery!;

				// we need to use raw ADO.NET for this test, as we ADO.NET test provider behavior without linq2db
				using var cmd = db.OpenDbConnection().CreateCommand();
				cmd.CommandText = sql;
				try
				{
					using var reader1 = cmd.ExecuteReader();
					while (reader1.Read())
					{
						// open another reader on same command
						using var reader2 = cmd.ExecuteReader();
						while (reader2.Read())
						{
						}
					}
				}
				catch
				{
					Assert.Pass();
				}
			}

			Assert.Fail("Failure expected");
		}

		// Following providers allow multiple active data readers with own command:
		// ACCESS   : System.Data.OleDb
		// ACCESS   : System.Data.Odbc
		// DB2      : IBM.Data.DB2(.Core)
		// Firebird : FirebirdSql.Data.FirebirdClient
		// Informix : IBM.Data.DB2(.Core)
		// Informix : IBM.Data.Informix
		// ORACLE   : Oracle.DataAccess
		// ORACLE   : Oracle.ManagedDataAccess(.Core)
		// SAP HANA : Sap.Data.Hana.*
		// SAP HANA : System.Data.Odbc
		// SQLCE    : System.Data.SqlServerCe
		// SQLITE   : System.Data.Sqlite
		// SQLITE   : Microsoft.Data.Sqlite (prior to v2.1.0)
		// SQLServer: System.Data.SqlClient (with MARS enabled)
		// SQLServer: Microsoft.Data.SqlClient (with MARS enabled)
		// SYBASE   : Sybase.AdoNet45.AseClient
		// SYBASE   : AdoNetCore.AseClient
		[Test]
		public void MARS_ProviderSupportsMultipleDataReadersOnNewCommand_NoDispose_Supported(
			[IncludeDataSources(false,
				TestProvName.AllAccess,
				ProviderName.DB2,
				TestProvName.AllFirebird,
				TestProvName.AllInformix,
				TestProvName.AllOracle,
				TestProvName.AllSapHana,
				ProviderName.SqlCe,
				// disabled - depends on connection pool size
				// which is one for session-aware connection
				//ProviderName.ClickHouseDriver,
				TestProvName.AllSQLite,
				TestProvName.AllSqlServer,
				TestProvName.AllSybase)] string context)
		{
			using var db = GetDataConnection(context);
			if (db.DataProvider is SqlServerDataProvider && !IsSqlServerMarsEnabled(db))
				Assert.Ignore("MARS not enabled");

			var cnt1 = db.Person.Count();
			var cnt2 = 0;
			db.Person.ToList();
			var sql = db.LastQuery!;

			// we need to use raw ADO.NET for this test, as we ADO.NET test provider behavior without linq2db
			using (var cmd = db.OpenDbConnection().CreateCommand())
			{
				cmd.CommandText = sql;
				using var reader1 = cmd.ExecuteReader();
				while (reader1.Read())
				{
					cnt2++;

					// open another reader on new command
					using var cmd2 = db.OpenDbConnection().CreateCommand();
					var cnt3 = 0;
					cmd2.CommandText = sql;

					using (var reader2 = cmd2.ExecuteReader())
					{
						while (reader2.Read())
						{
							cnt3++;
						}
					}

					Assert.That(cnt3, Is.GreaterThan(0));
				}
			}

			using (Assert.EnterMultipleScope())
			{
				Assert.That(cnt1, Is.GreaterThan(0));
				Assert.That(cnt2, Is.EqualTo(cnt1));
			}
		}

		[Test]
		public void MARS_ProviderSupportsMultipleDataReadersOnNewCommand_NoDispose_NotSupported(
			[DataSources(false,
				TestProvName.AllAccess,
			ProviderName.ClickHouseDriver,
				ProviderName.DB2,
				TestProvName.AllFirebird,
				TestProvName.AllInformix,
				TestProvName.AllOracle,
				TestProvName.AllSapHana,
				ProviderName.SqlCe,
				TestProvName.AllSQLite,
				TestProvName.AllSqlServer,
				TestProvName.AllSybase,
				TestProvName.AllDuckDB)] string context)
		{
			using (var db = GetDataConnection(context))
			{
				if (db.DataProvider is SqlServerDataProvider && !IsSqlServerMarsEnabled(db))
					Assert.Ignore("MARS not enabled");

				db.Person.ToList();
				var sql = db.LastQuery!;

				// we need to use raw ADO.NET for this test, as we ADO.NET test provider behavior without linq2db
				using var cmd = db.OpenDbConnection().CreateCommand();
				cmd.CommandText = sql;
				try
				{
					using var reader1 = cmd.ExecuteReader();
					while (reader1.Read())
					{
						// open another reader on new command
						using var cmd2 = db.OpenDbConnection().CreateCommand();
						cmd2.CommandText = sql;

						using var reader2 = cmd2.ExecuteReader();
						while (reader2.Read())
						{
						}
					}
				}
				catch
				{
					Assert.Pass();
				}
			}

			Assert.Fail("Failure expected");
		}

		// Following providers allow multiple active data readers with own command (disposed):
		// ACCESS   : System.Data.OleDb
		// ACCESS   : System.Data.Odbc
		// DB2      : IBM.Data.DB2(.Core)
		// Informix : IBM.Data.DB2(.Core)
		// Informix : IBM.Data.Informix
		// ORACLE   : Oracle.DataAccess
		// ORACLE   : Oracle.ManagedDataAccess(.Core)
		// SAP HANA : Sap.Data.Hana.*
		// SAP HANA : System.Data.Odbc
		// SQLCE    : System.Data.SqlServerCe
		// SQLITE   : System.Data.Sqlite
		// SQLITE   : Microsoft.Data.Sqlite (prior to v2.1.0)
		// SQLServer: System.Data.SqlClient (with MARS enabled)
		// SQLServer: Microsoft.Data.SqlClient (with MARS enabled)
		// SYBASE   : Sybase.AdoNet45.AseClient
		// SYBASE   : AdoNetCore.AseClient
		[Test]
		public void MARS_ProviderSupportsMultipleDataReadersOnNewCommand_Dispose_Supported(
			[IncludeDataSources(false,
				TestProvName.AllAccess,
				ProviderName.DB2,
				TestProvName.AllInformix,
				TestProvName.AllOracle,
				TestProvName.AllSapHana,
				ProviderName.SqlCe,
				TestProvName.AllSQLiteClassic,
				TestProvName.AllSqlServer,
				// depends on connection pool size
				//ProviderName.ClickHouseDriver,
				TestProvName.AllSybase)] string context)
		{
			using var db = GetDataConnection(context);
			if (db.DataProvider is SqlServerDataProvider && !IsSqlServerMarsEnabled(db))
				Assert.Ignore("MARS not enabled");

			var cnt1 = db.Person.Count();
			var cnt2 = 0;
			db.Person.ToList();
			var sql = db.LastQuery!;

			// we need to use raw ADO.NET for this test, as we ADO.NET test provider behavior without linq2db
			var cmd = db.OpenDbConnection().CreateCommand();
			cmd.CommandText = sql;
			using (var reader1 = cmd.ExecuteReader())
			{
				cmd.Dispose();
				while (reader1.Read())
				{
					cnt2++;

					// open another reader on new command
					using var cmd2 = db.OpenDbConnection().CreateCommand();
					var cnt3 = 0;
					cmd2.CommandText = sql;

					using (var reader2 = cmd2.ExecuteReader())
					{
						while (reader2.Read())
						{
							cnt3++;
						}
					}

					Assert.That(cnt3, Is.GreaterThan(0));
				}
			}

			using (Assert.EnterMultipleScope())
			{
				Assert.That(cnt1, Is.GreaterThan(0));
				Assert.That(cnt2, Is.EqualTo(cnt1));
			}
		}

		[Test]
		public void MARS_ProviderSupportsMultipleDataReadersOnNewCommand_Dispose_NotSupported(
			[DataSources(false,
				TestProvName.AllAccess,
				ProviderName.ClickHouseDriver,
				ProviderName.DB2,
				TestProvName.AllInformix,
				TestProvName.AllOracle,
				TestProvName.AllSapHana,
				ProviderName.SqlCe,
				TestProvName.AllSQLite,
				TestProvName.AllSqlServer,
				TestProvName.AllSybase,
				TestProvName.AllDuckDB)] string context)
		{
			using (var db = GetDataConnection(context))
			{
				if (db.DataProvider is SqlServerDataProvider && !IsSqlServerMarsEnabled(db))
					Assert.Ignore("MARS not enabled");

				db.Person.ToList();
				var sql = db.LastQuery!;

				// we need to use raw ADO.NET for this test, as we ADO.NET test provider behavior without linq2db
				var cmd = db.OpenDbConnection().CreateCommand();
				cmd.CommandText = sql;
				using var reader1 = cmd.ExecuteReader();
				cmd.Dispose();
				try
				{
					while (reader1.Read())
					{
						// open another reader on new command
						using var cmd2 = db.OpenDbConnection().CreateCommand();
						cmd2.CommandText = sql;

						using var reader2 = cmd2.ExecuteReader();
						while (reader2.Read())
						{
						}
					}
				}
				catch
				{
					Assert.Pass();
				}
			}

			Assert.Fail("Failure expected");
		}

		[Test]
		public void MARS_Supported(
			[DataSources(false,
				TestProvName.AllMySql,
				TestProvName.AllYdb,
				ProviderName.ClickHouseMySql,
				// depends on connection pool size
				ProviderName.ClickHouseDriver,
				ProviderName.ClickHouseOctonica,
				TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataConnection(context);
			if (db.DataProvider is SqlServerDataProvider && !IsSqlServerMarsEnabled(db))
				Assert.Ignore("MARS not enabled");

			var cnt1 = db.Person.Count();
			var cnt2 = 0;
			foreach (var p in db.Person)
			{
				db.Doctor.Where(_ => _.PersonID == p.ID).ToList();
				cnt2++;
			}

			using (Assert.EnterMultipleScope())
			{
				Assert.That(cnt1, Is.GreaterThan(0));
				Assert.That(cnt2, Is.EqualTo(cnt1));
			}
		}

		[Test]
		public void MARS_Unsupported(
			[IncludeDataSources(false,
				TestProvName.AllMySql,
				TestProvName.AllYdb,
				ProviderName.ClickHouseMySql,
				ProviderName.ClickHouseOctonica,
				TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataConnection(context);
			if (db.DataProvider is SqlServerDataProvider && IsSqlServerMarsEnabled(db))
				Assert.Ignore("MARS enabled");

			var failed = false;
			try
			{
				foreach (var p in db.Person)
					db.Doctor.Where(_ => _.PersonID == p.ID).ToList();
			}
			catch { failed = true; }

			if (!failed)
				Assert.Fail("Failure expected");
		}

		[Test]
		public void MARS_ParametersPreservedAfterDispose([DataSources(false, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var commandInterceptor = new SaveCommandInterceptor();
			db.AddInterceptor(commandInterceptor);

			var param = "test";

			db.Person.Where(_ => _.LastName == param).ToList();

			Assert.That(commandInterceptor.Parameters, Has.Length.EqualTo(1));
		}

		[Test]
		public async Task MARS_ParametersPreservedAfterDisposeAsync([DataSources(false, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var commandInterceptor = new SaveCommandInterceptor();
			db.AddInterceptor(commandInterceptor);

			var param = "test";

			await db.Person.Where(_ => _.LastName == param).ToListAsync();

			Assert.That(commandInterceptor.Parameters, Has.Length.EqualTo(1));
		}

#if !NETFRAMEWORK
		[Test]
		public async Task MARS_SupportedAsync(
			[DataSources(false,
				TestProvName.AllMySql,
				TestProvName.AllYdb,
				ProviderName.ClickHouseMySql,
				// depends on connection pool size
				ProviderName.ClickHouseDriver,
				ProviderName.ClickHouseOctonica,
				TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataConnection(context);
			if (db.DataProvider is SqlServerDataProvider && !IsSqlServerMarsEnabled(db))
				Assert.Ignore("MARS not enabled");

			var cnt1 = await db.Person.CountAsync();
			var cnt2 = 0;
			await foreach (var p in db.Person.AsAsyncEnumerable())
			{
				await db.Doctor.Where(_ => _.PersonID == p.ID).ToListAsync();
				cnt2++;
			}

			using (Assert.EnterMultipleScope())
			{
				Assert.That(cnt1, Is.GreaterThan(0));
				Assert.That(cnt2, Is.EqualTo(cnt1));
			}
		}

		[Test]
		public async Task MARS_UnsupportedAsync(
			[IncludeDataSources(false,
				TestProvName.AllMySql,
				TestProvName.AllYdb,
				TestProvName.AllPostgreSQL,
				ProviderName.ClickHouseOctonica,
				ProviderName.ClickHouseMySql)] string context)
		{
			using var db = GetDataConnection(context);
			if (db.DataProvider is SqlServerDataProvider && IsSqlServerMarsEnabled(db))
				Assert.Ignore("MARS enabled");

			var failed = false;
			try
			{
				await foreach (var p in db.Person.AsAsyncEnumerable())
					await db.Doctor.Where(_ => _.PersonID == p.ID).ToListAsync();
			}
			catch { failed = true; }

			if (!failed)
				Assert.Fail("Failure expected");
		}
#endif
		#endregion

		// NonParallelizable: asserts the process-global mapping-schema cache returns the same instance for equal inputs; concurrent cache pressure can evict between the two contexts.
		[Test, NonParallelizable]
		public void MappingSchemaReuse([DataSources] string context)
		{
			using var cn1 = GetDataContext(context);
			using var cn2 = GetDataContext(context);

			Assert.That(cn2.MappingSchema, Is.EqualTo(cn1.MappingSchema));
		}

		// NonParallelizable: asserts the process-global mapping-schema cache returns the same instance for equal inputs; concurrent cache pressure can evict between the two contexts.
		[Test, NonParallelizable]
		public void CustomMappingSchemaCaching([DataSources] string context)
		{
			var ms = new MappingSchema();
			ms.SetConverter<string, int>(int.Parse);

			using var cn1 = GetDataContext(context, ms);
			using var cn2 = GetDataContext(context, ms);

			Assert.That(cn2.MappingSchema, Is.EqualTo(cn1.MappingSchema));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1486")]
		public void LoadWithOnConnectionFactoryDataConnection([DataSources(false)] string context)
		{
			using var db = new ConnectionFactoryDataConnection(context);
			db.GetTable<Child>().LoadWith(p => p.Parent!.Children).First();
		}

		public class ConnectionFactoryDataConnection : DataConnection
		{
			public ConnectionFactoryDataConnection(string configuration)
				: base(new DataOptions().UseConnectionFactory(GetDataProvider(configuration), _ => GetConnection(configuration)))
			{
				// to avoid mapper conflict with SequentialAccess test provider
				AddMappingSchema(new MappingSchema());
			}

			private static new IDataProvider GetDataProvider(string configuration)
			{
				return DataConnection.GetDataProvider(configuration);
			}

			private static DbConnection GetConnection(string configuration)
			{
				string connStr = GetConnectionString(configuration);

				return DataConnection.GetDataProvider(configuration).CreateConnection(connStr);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/445")]
		public void ContextDisposeReleasesPooledConnection([ConnectionLifetimeContextSource] string context)
		{
			for (var i = 0; i < 1000; i++)
				using (var db = GetDataContext(context))
				{
					AreEqual(Person.Where(_ => _.ID == 1), db.Person.Where(_ => _.ID == 1));
				}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/445")]
		public void DataConnectionDisposeReleasesPooledConnection([ConnectionLifetimeContextSource(false)] string context)
		{
			for (var i = 0; i < 1000; i++)
				using (var db = (DataConnection)GetDataContext(context))
				{
					AreEqual(Person.Where(_ => _.ID == 1), db.GetTable<Person>().Where(_ => _.ID == 1));
				}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/445")]
		public void DataContextClosesConnectionAfterQuery([ConnectionLifetimeContextSource(false)] string context)
		{
			for (var i = 0; i < 1000; i++)
			{
#pragma warning disable CA2000 // Dispose objects before losing scope
				var dc = new DataContext(context);
#pragma warning restore CA2000 // Dispose objects before losing scope
				AreEqual(Person.Where(_ => _.ID == 1), dc.GetTable<Person>().Where(_ => _.ID == 1));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/445")]
		public void DataConnectionDisposeReleasesPooledConnectionAsync([ConnectionLifetimeContextSource(false)] string context)
		{
			for (var i = 0; i < 1000; i++)
				using (var db = (DataConnection)GetDataContext(context))
				{
					AreEqual(Person.Where(_ => _.ID == 1), db.GetTable<Person>().Where(_ => _.ID == 1).ToArrayAsync().Result);
				}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/445")]
		public void DataContextClosesConnectionAfterQueryAsync([ConnectionLifetimeContextSource(false)] string context)
		{
			for (var i = 0; i < 1000; i++)
			{
#pragma warning disable CA2000 // Dispose objects before losing scope
				var dc = new DataContext(context);
#pragma warning restore CA2000 // Dispose objects before losing scope
				AreEqual(Person.Where(_ => _.ID == 1), dc.GetTable<Person>().Where(_ => _.ID == 1).ToArrayAsync().Result);
			}
		}

		IEnumerable<Person> GetPersonsQueryFromDisposedContext(string context)
		{
			using var db = GetDataContext(context);
			return db.GetTable<Person>().Where(_ => _.ID == 1);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/445")]
		public void DeferredQueryOnDisposedContextThrows([ConnectionLifetimeContextSource] string context)
		{
			Assert.That(() =>
			{
				AreEqual(Person.Where(_ => _.ID == 1), GetPersonsQueryFromDisposedContext(context));
			}, Throws.TypeOf<ObjectDisposedException>());
		}

		IEnumerable<Person> GetPersonsEnumerableFromDisposedContext(string context)
		{
			using var db = GetDataContext(context);
			return db.GetTable<Person>().Where(_ => _.ID == 1).AsEnumerable();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/445")]
		public void EnumerableQueryOnDisposedContextThrows([ConnectionLifetimeContextSource] string context)
		{
			Assert.That(() =>
			{
				AreEqual(Person.Where(_ => _.ID == 1), GetPersonsEnumerableFromDisposedContext(context));
			}, Throws.TypeOf<ObjectDisposedException>());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/445")]
		[Explicit("Too slow")]
		[NoBaselines("Output depends on pool size")]
		public void UndisposedContextsExhaustConnectionPool([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			Assert.That(() =>
			{
				for (var i = 0; i < 1000; i++)
				{
					var db = GetDataContext(context);
					AreEqual(Person.Where(_ => _.ID == 1), db.GetTable<Person>().Where(_ => _.ID == 1));
				}
			}, Throws.TypeOf<InvalidOperationException>());
		}

		[AttributeUsage(AttributeTargets.Parameter)]
		sealed class ConnectionLifetimeContextSourceAttribute : IncludeDataSourcesAttribute
		{
			public ConnectionLifetimeContextSourceAttribute(bool includeLinqService = true)
				: base(includeLinqService, TestProvName.AllSQLite, TestProvName.AllSqlServer2008Plus, TestProvName.AllClickHouse, TestProvName.AllDuckDB)
			{ }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4883")]
		public async Task AsyncQueryOpensConnectionAsyncInDataConnection()
		{
			using var dbConn = new AsyncOpenTrackingConnection();
			using var db     = new DataConnection(new DataOptions().UseConnection(new TestNoopProvider(), dbConn));

			_ = await db.GetTable<AsyncOpenEntity>().SingleOrDefaultAsync();
		
			Assert.That(dbConn.OpenedAsync, Is.True);
		}
	
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4883")]
		public async Task AsyncQueryOpensConnectionAsyncInDataContext()
		{
			using var dbConn = new AsyncOpenTrackingConnection();
			using var db     = new DataContext(new DataOptions().UseConnection(new TestNoopProvider(), dbConn));

			_ = await db.GetTable<AsyncOpenEntity>().SingleOrDefaultAsync();
		
			Assert.That(dbConn.OpenedAsync, Is.True);
		}

		class AsyncOpenEntity;

		class AsyncOpenTrackingConnection() : TestNoopConnection(string.Empty)
		{
			public bool OpenedAsync { get; private set; }

			public override void Open()
			{
				OpenedAsync = false;
				base.Open();
			}

			public override Task OpenAsync(CancellationToken cancellationToken)
			{
				OpenedAsync = true;
				base.Open();
				return Task.CompletedTask;
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/927")]
		public void ExternalConnectionDisposing([Values] bool dispose)
		{
#pragma warning disable CA2000 // Dispose objects before losing scope
			var connection = new TestNoopConnection("");
#pragma warning restore CA2000 // Dispose objects before losing scope
			Assert.That(connection.State, Is.EqualTo(ConnectionState.Closed));

			using (var db = new DataConnection(new DataOptions().UseConnection(new TestNoopProvider(), connection, dispose)))
			{
				var c = db.OpenDbConnection();
				Assert.That(c.State, Is.EqualTo(ConnectionState.Open));
			}

			using (Assert.EnterMultipleScope())
			{
				Assert.That(connection.State, Is.EqualTo(ConnectionState.Closed));
				Assert.That(connection.IsDisposed, Is.EqualTo(dispose));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/927")]
		public void InternalConnectionDisposed()
		{
			TestNoopConnection? connection;

			using (var db = new DataConnection(new DataOptions().UseConnectionString(new TestNoopProvider(), "")))
			{
				connection = db.OpenDbConnection() as TestNoopConnection;
				Assert.That(connection!.State, Is.EqualTo(ConnectionState.Open));
			}

			using (Assert.EnterMultipleScope())
			{
				Assert.That(connection.State, Is.EqualTo(ConnectionState.Closed));
				Assert.That(connection.IsDisposed, Is.True);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/927")]
		public void ExternalConnectionNotClosed()
		{
#pragma warning disable CA2000 // Dispose objects before losing scope
			var connection = new TestNoopConnection("");
#pragma warning restore CA2000 // Dispose objects before losing scope
			connection.Open();

			Assert.That(connection.State, Is.EqualTo(ConnectionState.Open));

			using (var db = new DataConnection(new DataOptions().UseConnection(new TestNoopProvider(), connection, false)))
			{
				var c = db.TryGetDbConnection();
				Assert.That(c, Is.Not.Null);
				Assert.That(c.State, Is.EqualTo(ConnectionState.Open));
			}

			using (Assert.EnterMultipleScope())
			{
				Assert.That(connection.State, Is.EqualTo(ConnectionState.Open));
				Assert.That(connection.IsDisposed, Is.False);
			}
		}
	}
}
