extern alias MySqlData;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Configuration;
using LinqToDB.Data;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.Mapping;

using MySqlData::MySql.Data.MySqlClient;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class DataContextTests : TestBase
	{
		sealed class EmptyDefaultSetingsScope : IDisposable
		{
			private readonly string? _oldValue;
#if !NETFRAMEWORK
			private readonly ILinqToDBSettings? _oldSettings;
#endif

			public EmptyDefaultSetingsScope()
			{
				_oldValue                           = DataConnection.DefaultConfiguration;
				DataConnection.DefaultConfiguration = null;

#if !NETFRAMEWORK
				// see TestConfiguration.cctor implementation:
				// netfx adds connections to DataConnection one-by-one
				// .net sets DefaultSettings instance
				// if we reset DefaultSettings, netfx will loose connection strings
				// We shouldn't reset it for netfx or change init implementation in TestConfiguration
				_oldSettings                   = DataConnection.DefaultSettings;
				DataConnection.DefaultSettings = null;
#endif
			}

			void IDisposable.Dispose()
			{
#if !NETFRAMEWORK
				// first: the setter applies DefaultConfiguration of assigned settings
				DataConnection.DefaultSettings      = _oldSettings;
#endif
				DataConnection.DefaultConfiguration = _oldValue;
			}
		}

		// NonParallelizable: cleanDefault=true nulls the process-global DataConnection.DefaultConfiguration /
		// DefaultSettings (via EmptyDefaultSetingsScope); a concurrent context-less test reading the global
		// would throw "Invalid configuration. Configuration string is not provided.".
		[Test, NonParallelizable]
		public void TestNullConfiguration_Unset([IncludeDataSources(ProviderName.SQLiteClassic)] string context, [Values] bool cleanDefault)
		{
			var connectionString = GetConnectionString(context);

			using var scope = cleanDefault ? new EmptyDefaultSetingsScope() : null;

			using var db = new DataConnection(new DataOptions().UseSQLite(connectionString, SQLiteProvider.System));

			_ = db.GetTable<Person>().ToArray();
		}

		// NonParallelizable: nulls the process-global DataConnection.DefaultConfiguration (EmptyDefaultSetingsScope) - see TestNullConfiguration_Unset.
		[Test, NonParallelizable]
		public void TestNullConfiguration_UnsetRemote([IncludeDataSources(ProviderName.SQLiteClassic)] string context, [Values] bool cleanDefault)
		{
			if (TestConfiguration.DisableRemoteContext) Assert.Ignore("Remote context disabled");

			var connectionString = GetConnectionString(context);

			using var scope = cleanDefault ? new EmptyDefaultSetingsScope() : null;

			using var db = GetServerContainer(DefaultTransport).CreateContext(
				(s, o) => o,
				(conf, ms) => new DataConnection(new DataOptions().UseSQLite(connectionString, SQLiteProvider.System)));

			_ = db.GetTable<Person>().ToArray();
		}

		// NonParallelizable: nulls the process-global DataConnection.DefaultConfiguration (EmptyDefaultSetingsScope) - see TestNullConfiguration_Unset.
		[Test, NonParallelizable]
		public void TestNullConfiguration_SetNull([IncludeDataSources(ProviderName.SQLiteClassic)] string context, [Values] bool cleanDefault)
		{
			var connectionString = GetConnectionString(context);

			using var scope = cleanDefault ? new EmptyDefaultSetingsScope() : null;

			using var db = new DataConnection(new DataOptions().UseConfiguration(null).UseSQLite(connectionString, SQLiteProvider.System));

			_ = db.GetTable<Person>().ToArray();
		}

		// NonParallelizable: nulls the process-global DataConnection.DefaultConfiguration (EmptyDefaultSetingsScope) - see TestNullConfiguration_Unset.
		[Test, NonParallelizable]
		public void TestNullConfiguration_SetNullRemote([IncludeDataSources(ProviderName.SQLiteClassic)] string context, [Values] bool cleanDefault)
		{
			if (TestConfiguration.DisableRemoteContext) Assert.Ignore("Remote context disabled");

			var connectionString = GetConnectionString(context);

			using var scope = cleanDefault ? new EmptyDefaultSetingsScope() : null;

			using var db = GetServerContainer(DefaultTransport).CreateContext(
				(s, o) => o,
				(conf, ms) => new DataConnection(new DataOptions().UseConfiguration(null).UseSQLite(connectionString, SQLiteProvider.System)));

			_ = db.GetTable<Person>().ToArray();
		}

#if !NETFRAMEWORK
		// not for netfx: replacing DefaultSettings drops connection strings TestConfiguration adds one-by-one there (see EmptyDefaultSetingsScope).
		// NonParallelizable: replaces the process-global DataConnection.DefaultSettings / DefaultConfiguration / DefaultDataProvider.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6570"), NonParallelizable]
		public void DefaultSettingsAssignedInCodeAppliesDefaultConfiguration()
		{
			var oldSettings      = DataConnection.DefaultSettings;
			var oldConfiguration = DataConnection.DefaultConfiguration;
			var oldDataProvider  = DataConnection.DefaultDataProvider;

			try
			{
				DataConnection.DefaultConfiguration = null;
				DataConnection.DefaultSettings      = new Issue6570Settings(oldSettings);

				DataConnection.DefaultConfiguration.ShouldBe("Issue6570Second");
				DataConnection.DefaultDataProvider .ShouldBe(ProviderName.SQLiteMS);

				using var db = new DataConnection();

				db.ConfigurationString.ShouldBe("Issue6570Second");
			}
			finally
			{
				DataConnection.DefaultSettings      = oldSettings;
				DataConnection.DefaultConfiguration = oldConfiguration;
				DataConnection.DefaultDataProvider  = oldDataProvider;
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6570"), NonParallelizable]
		public void DefaultSettingsWithoutDefaultsKeepValuesSetInCode()
		{
			var oldSettings      = DataConnection.DefaultSettings;
			var oldConfiguration = DataConnection.DefaultConfiguration;
			var oldDataProvider  = DataConnection.DefaultDataProvider;

			try
			{
				DataConnection.AddDataProvider("Issue6570Provider", SQLiteTools.GetDataProvider(SQLiteProvider.Microsoft));

				DataConnection.DefaultConfiguration = "Issue6570Second";
				DataConnection.DefaultDataProvider  = "Issue6570Provider";
				DataConnection.DefaultSettings      = new Issue6570NoDefaultsSettings(oldSettings);

				DataConnection.DefaultConfiguration.ShouldBe("Issue6570Second");
				DataConnection.DefaultDataProvider .ShouldBe("Issue6570Provider");

				using var db = new DataConnection();

				db.ConfigurationString.ShouldBe("Issue6570Second");
				db.DataProvider.Name.ShouldStartWith("SQLite");
			}
			finally
			{
				DataConnection.DefaultSettings      = oldSettings;
				DataConnection.DefaultConfiguration = oldConfiguration;
				DataConnection.DefaultDataProvider  = oldDataProvider;
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6570"), NonParallelizable]
		public void DefaultSettingsWithoutDefaultsReplaceConfigurationTheyDoNotDefine()
		{
			var oldSettings      = DataConnection.DefaultSettings;
			var oldConfiguration = DataConnection.DefaultConfiguration;
			var oldDataProvider  = DataConnection.DefaultDataProvider;

			try
			{
				DataConnection.DefaultSettings = new Issue6570Settings(oldSettings);
				DataConnection.DefaultConfiguration.ShouldBe("Issue6570Second");

				// the second settings don't define "Issue6570Second": their first connection string becomes the default
				DataConnection.DefaultSettings = new Issue6570OtherSettings(oldSettings);

				DataConnection.DefaultConfiguration.ShouldBe("Issue6570Other");

				using var db = new DataConnection();

				db.ConfigurationString.ShouldBe("Issue6570Other");
			}
			finally
			{
				DataConnection.DefaultSettings      = oldSettings;
				DataConnection.DefaultConfiguration = oldConfiguration;
				DataConnection.DefaultDataProvider  = oldDataProvider;
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6570"), NonParallelizable]
		public void DefaultSettingsWithoutDefaultsKeepConfigurationSetInCodeAndAddedLater()
		{
			var oldSettings      = DataConnection.DefaultSettings;
			var oldConfiguration = DataConnection.DefaultConfiguration;
			var oldDataProvider  = DataConnection.DefaultDataProvider;

			try
			{
				DataConnection.DefaultConfiguration = "Issue6570InCode";

				// the settings have no default and don't define "Issue6570InCode": the value set in code stays
				DataConnection.DefaultSettings = new Issue6570OtherSettings(oldSettings);

				DataConnection.DefaultConfiguration.ShouldBe("Issue6570InCode");

				DataConnection.AddConfiguration("Issue6570InCode", "Data Source=:memory:", SQLiteTools.GetDataProvider(SQLiteProvider.Microsoft));

				using var db = new DataConnection();

				db.ConfigurationString.ShouldBe("Issue6570InCode");
			}
			finally
			{
				DataConnection.DefaultSettings      = oldSettings;
				DataConnection.DefaultConfiguration = oldConfiguration;
				DataConnection.DefaultDataProvider  = oldDataProvider;
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6570"), NonParallelizable]
		public void DefaultSettingsWithoutDefaultsKeepConfigurationSetInCodeEvenIfSettingsChoseIt()
		{
			var oldSettings      = DataConnection.DefaultSettings;
			var oldConfiguration = DataConnection.DefaultConfiguration;
			var oldDataProvider  = DataConnection.DefaultDataProvider;

			try
			{
				DataConnection.DefaultSettings = new Issue6570Settings(oldSettings);

				// the application names the same configuration in code: from now on it is the application's value
				DataConnection.DefaultConfiguration = "Issue6570Second";

				DataConnection.DefaultSettings = new Issue6570OtherSettings(oldSettings);

				DataConnection.DefaultConfiguration.ShouldBe("Issue6570Second");

				DataConnection.AddConfiguration("Issue6570Second", "Data Source=:memory:", SQLiteTools.GetDataProvider(SQLiteProvider.Microsoft));

				using var db = new DataConnection();

				db.ConfigurationString.ShouldBe("Issue6570Second");
			}
			finally
			{
				DataConnection.DefaultSettings      = oldSettings;
				DataConnection.DefaultConfiguration = oldConfiguration;
				DataConnection.DefaultDataProvider  = oldDataProvider;
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6570"), NonParallelizable]
		public void DefaultSettingsWithBadProviderLeaveStateUnchanged()
		{
			var oldSettings      = DataConnection.DefaultSettings;
			var oldConfiguration = DataConnection.DefaultConfiguration;
			var oldDataProvider  = DataConnection.DefaultDataProvider;

			try
			{
				DataConnection.DefaultSettings = new Issue6570Settings(oldSettings);

				Assert.That(() => DataConnection.DefaultSettings = new Issue6570BadProviderSettings(oldSettings), Throws.Exception);

				DataConnection.DefaultSettings.ShouldBeOfType<Issue6570Settings>();
				DataConnection.DefaultConfiguration.ShouldBe("Issue6570Second");
				var kept     = DataConnection.TryGetConnectionString("Issue6570Second");
				var notAdded = DataConnection.TryGetConnectionString("Issue6570Bad");

				kept    .ShouldNotBeNull();
				notAdded.ShouldBeNull();
			}
			finally
			{
				DataConnection.DefaultSettings      = oldSettings;
				DataConnection.DefaultConfiguration = oldConfiguration;
				DataConnection.DefaultDataProvider  = oldDataProvider;
			}
		}

		sealed class Issue6570NoDefaultsSettings(ILinqToDBSettings? harness) : ILinqToDBSettings
		{
			public IEnumerable<IDataProviderSettings>     DataProviders        => [];
			public string?                                DefaultConfiguration => null;
			public string?                                DefaultDataProvider  => null;

			public IEnumerable<IConnectionStringSettings> ConnectionStrings    =>
			[
				new Issue6570NoProviderConnectionString("Issue6570First"),
				new Issue6570NoProviderConnectionString("Issue6570Second"),
				// keep the test harness configurations registered: CreateDatabase runs outside the exclusive lock
				.. harness?.ConnectionStrings ?? [],
			];
		}

		sealed class Issue6570NoProviderConnectionString(string name) : IConnectionStringSettings
		{
			public string  ConnectionString => "Data Source=:memory:";
			public string  Name             { get; } = name;
			public string? ProviderName     => null;
			public bool    IsGlobal         => false;
		}

		sealed class Issue6570OtherSettings(ILinqToDBSettings? harness) : ILinqToDBSettings
		{
			public IEnumerable<IDataProviderSettings>     DataProviders        => [];
			public string?                                DefaultConfiguration => null;
			public string?                                DefaultDataProvider  => null;

			public IEnumerable<IConnectionStringSettings> ConnectionStrings    =>
			[
				new Issue6570ConnectionString("Issue6570Other", "Data Source=:memory:"),
				// keep the test harness configurations registered: CreateDatabase runs outside the exclusive lock
				.. harness?.ConnectionStrings ?? [],
			];
		}

		sealed class Issue6570BadProviderSettings(ILinqToDBSettings? harness) : ILinqToDBSettings
		{
			public IEnumerable<IDataProviderSettings>     DataProviders        => [new Issue6570BadProvider()];
			public string?                                DefaultConfiguration => "Issue6570Bad";
			public string?                                DefaultDataProvider  => null;

			public IEnumerable<IConnectionStringSettings> ConnectionStrings    =>
			[
				new Issue6570ConnectionString("Issue6570Bad", "Data Source=:memory:"),
				// keep the test harness configurations registered: CreateDatabase runs outside the exclusive lock
				.. harness?.ConnectionStrings ?? [],
			];
		}

		sealed class Issue6570BadProvider : IDataProviderSettings
		{
			public string                  TypeName   => "No.Such.ProviderFactory, No.Such.Assembly";
			public string?                 Name       => "Issue6570BadProvider";
			public bool                    Default    => false;
			public IEnumerable<NamedValue> Attributes => [];
		}

		sealed class Issue6570Settings(ILinqToDBSettings? harness) : ILinqToDBSettings
		{
			public IEnumerable<IDataProviderSettings>     DataProviders        => [];
			public string?                                DefaultConfiguration => "Issue6570Second";
			public string?                                DefaultDataProvider  => ProviderName.SQLiteMS;

			public IEnumerable<IConnectionStringSettings> ConnectionStrings    =>
			[
				new Issue6570ConnectionString("Issue6570First",  "Data Source=:memory:"),
				new Issue6570ConnectionString("Issue6570Second", "Data Source=:memory:"),
				// keep the test harness configurations registered: CreateDatabase runs outside the exclusive lock
				.. harness?.ConnectionStrings ?? [],
			];
		}

		sealed class Issue6570ConnectionString(string name, string connectionString) : IConnectionStringSettings
		{
			public string  ConnectionString { get; } = connectionString;
			public string  Name             { get; } = name;
			public string? ProviderName     => LinqToDB.ProviderName.SQLiteMS;
			public bool    IsGlobal         => false;
		}
#endif

		[Test]
		public void TestContext([IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllSapHana, TestProvName.AllClickHouse)] string context)
		{
			using var ctx = new DataContext(context);
			ctx.GetTable<Person>().ToList();

			using (var _ = new KeepConnectionAliveScope(ctx))
			{
				ctx.GetTable<Person>().ToList();
				ctx.GetTable<Person>().ToList();
			}

			using var tran = new DataContextTransaction(ctx);
			ctx.GetTable<Person>().ToList();

			tran.BeginTransaction();

			ctx.GetTable<Person>().ToList();
			ctx.GetTable<Person>().ToList();

			tran.CommitTransaction();
		}

		[Test]
		public void TestContextToString([IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllSapHana, TestProvName.AllClickHouse)] string context)
		{
			using var ctx = new DataContext(context);
			ctx.GetTable<Person>().ToArray();

			var q =
					from s in ctx.GetTable<Person>()
					select s.FirstName;

			q.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/210")]
		public void KeepConnectionAliveToggledOffAfterOn([IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllClickHouse)] string context)
		{
			using var ctx = new DataContext(context);
			ctx.SetKeepConnectionAlive(true);
			ctx.SetKeepConnectionAlive(false);
		}

		// Access and SAP HANA ODBC provider detectors use connection string sniffing
		[Test]
		public void ProviderConnectionStringConstructorTest1([DataSources(false, TestProvName.AllNativeAccess, ProviderName.SapHanaOdbc)] string context)
		{
			using var db = (TestDataConnection)GetDataContext(context);
			Assert.That(() => new DataContext(new DataOptions().UseConnectionString("BAD", db.ConnectionString!)), Throws.TypeOf<LinqToDBException>());

		}
		[Test]
		public void ProviderConnectionStringConstructorTest2([DataSources(false)] string context)
		{
			using var db = (TestDataConnection)GetDataContext(context);
			using var db1 = new DataContext(new DataOptions().UseConnectionString(db.DataProvider.Name, "BAD"));
			Assert.That(
				() => db1.GetTable<Child>().ToList(),
				Throws.TypeOf<ArgumentException>()
					.Or.TypeOf<InvalidOperationException>()
					.Or.TypeOf<MySqlException>()
					.Or.TypeOf<FileNotFoundException>());
		}

		[Test]
		[ActiveIssue(Configuration = ProviderName.Sybase, ErrorMessage = "db1.DataProvider.Name",
			Details = "no-issue: unvalidated: the provider detector picks the managed provider because there is no separate provider name for the native Sybase one. ProviderName.Sybase is netfx-only, so this case does not exist on net10.0 and the declared failure is read off the assertion rather than harvested.")]
		public void ProviderConnectionStringConstructorTest3([DataSources(false)] string context)
		{
			using var db = (TestDataConnection)GetDataContext(context);
			using var db1 = new DataContext(new DataOptions().UseConnectionString(db.DataProvider.Name, db.ConnectionString!));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(db1.DataProvider.Name, Is.EqualTo(db.DataProvider.Name));
				Assert.That(db1.ConnectionString, Is.EqualTo(db.ConnectionString));
			}

			AreEqual(
				db.GetTable<Child>().OrderBy(_ => _.ChildID).ToList(),
				db1.GetTable<Child>().OrderBy(_ => _.ChildID).ToList());
		}

		// sdanyliv: Disabled other providers for performance purposes
		[Test]
		public void LoopTest([IncludeDataSources(false, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			using var db = new DataContext(context);
			for (int i = 0; i < 1000; i++)
			{
				var items1 = db.GetTable<Child>().ToArray();
			}
		}

		// sdanyliv: Disabled other providers for performance purposes
		[Test]
		public async Task LoopTestAsync([IncludeDataSources(false, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			using var db = new DataContext(context);
			for (int i = 0; i < 1000; i++)
			{
				var items1 = await db.GetTable<Child>().ToArrayAsync();
			}
		}

		// sdanyliv: Disabled other providers for performance purposes
		[Test]
		public void LoopTestMultipleContexts([IncludeDataSources(false, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			for (int i = 0; i < 1000; i++)
			{
				using var db = new DataContext(context);
				var items1 = db.GetTable<Child>().ToArray();
			}
		}

		// sdanyliv: Disabled other providers for performance purposes
		[Test]
		public async Task LoopTestMultipleContextsAsync([IncludeDataSources(false, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			for (int i = 0; i < 1000; i++)
			{
				using var db = new DataContext(context);
				var items1 = await db.GetTable<Child>().ToArrayAsync();
			}
		}

		sealed class TestDataContext : DataContext
		{
			public TestDataContext(string context)
				: base(context)
			{
			}

			public DataConnection? DataConnection { get; private set; }

			protected override DataConnection CreateDataConnection(DataOptions options)
			{
				return DataConnection = base.CreateDataConnection(options);
			}
		}

		[Test]
		public void CommandTimeoutTests([IncludeDataSources(false, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			using var db = new TestDataContext(context);
			using var _ = new KeepConnectionAliveScope(db);

			db.CommandTimeout = 10;
			Assert.That(db.DataConnection, Is.Null);
			db.GetTable<Person>().ToList();
			Assert.That(db.DataConnection, Is.Not.Null);
			Assert.That(db.DataConnection!.CommandTimeout, Is.EqualTo(10));

			Assert.That(() => db.CommandTimeout = -10, Throws.InstanceOf<ArgumentOutOfRangeException>());

			db.ResetCommandTimeout();
			Assert.That(db.DataConnection.CommandTimeout, Is.EqualTo(-1));

			db.CommandTimeout = 11;
			var record = db.GetTable<Child>().First();

			Assert.That(db.DataConnection!.CommandTimeout, Is.EqualTo(11));
		}

		[Test]
		public void TestCreateConnection([DataSources(false)] string context)
		{
			using var db = new NewDataContext(context);
			Assert.That(db.CreateCalled, Is.Zero);

			using (var _ = new KeepConnectionAliveScope(db))
			{
				db.GetTable<Person>().ToList();
				Assert.That(db.CreateCalled, Is.EqualTo(1));
				db.GetTable<Person>().ToList();
				Assert.That(db.CreateCalled, Is.EqualTo(1));
			}

			db.GetTable<Person>().ToList();
			Assert.That(db.CreateCalled, Is.EqualTo(2));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/971")]
		public void CloseAfterUse_DataContext([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			// test we don't leak connections here

			// save connection to list to prevent it from being collected
			var dbs = new List<IDataContext>();

			for (var i = 0; i < 101; i++)
			{
				IDataContext db = GetDataContext(context);
				db.CloseAfterUse = true;
				dbs.Add(db);

				foreach (var x in db.GetTable<Person>()) { }
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/971")]
		public void CloseAfterUse_DataConnection([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			// test we don't leak connections here

			// save connection to list to prevent it from being collected
			var dbs = new List<IDataContext>();

			// default pool size for SqlClient is 100
			for (var i = 0; i < 101; i++)
			{
				IDataContext db = GetDataContext(context);
				db.CloseAfterUse = true;
				dbs.Add(db);

				foreach (var x in db.GetTable<Person>()) { }
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/971")]
		public void DontCloseAfterUse_DataContext([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			// test we don't leak connections here

			// save connection to list to prevent it from being collected
			var dbs = new List<IDataContext>();

			Assert.That(() =>
			{
				for (var i = 0; i < 101; i++)
				{
					IDataContext db = GetDataContext(context);
					db.CloseAfterUse = false;
					dbs.Add(db);

					foreach (var x in db.GetTable<Person>()) { }
				}
			}, Throws.Exception);

			foreach (var db in dbs)
			{
				db.Dispose();
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/971")]
		public void DontCloseAfterUse_DataConnection([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			// test we don't leak connections here

			// save connection to list to prevent it from being collected
			var dbs = new List<IDataContext>();

			Assert.That(() =>
			{
				for (var i = 0; i < 101; i++)
				{
					IDataContext db = GetDataContext(context);
					db.CloseAfterUse = false;
					dbs.Add(db);

					foreach (var x in db.GetTable<Person>()) { }
				}
			}, Throws.Exception);

			foreach (var db in dbs)
			{
				db.Dispose();
			}
		}

		sealed class NewDataContext : DataContext
		{
			public NewDataContext(string context)
				: base(context)
			{
			}

			public int CreateCalled;

			protected override DataConnection CreateDataConnection(DataOptions options)
			{
				CreateCalled++;
				return base.CreateDataConnection(options);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4729")]
		public void CloseAfterUseControlsOnClosedInterceptorCalls([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool closeAfterUse)
		{
			var interceptor = new CountingContextInterceptor();
			using var db = GetDataContext(context, o => o.UseInterceptor(interceptor));
			((IDataContext)db).CloseAfterUse = closeAfterUse;

			db.Query<int>("SELECT 1").SingleOrDefault();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(interceptor.OnClosedCount, Is.EqualTo(closeAfterUse ? 1 : 0));
				Assert.That(interceptor.OnClosedAsyncCount, Is.Zero);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3049")]
		public void DataContextPropertyAccessInPredicate([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context, [Values("key1", "key2")] string currentKey)
		{
			using var db = new DictionaryPropertyContext(context);
			using var table = db.CreateLocalTable(new ContextPropertyRow[]
			{
				new (){Value = "key1"},
				new (){Value = "key2"},
			});
			db.Nesto.Add(currentKey, "fake");

			AssertQuery(table.Where(t => db.Nesto.ContainsKey(t.Value!)).Select(t => t.Value));
		}

		sealed class DictionaryPropertyContext : DataContext
		{
			public DictionaryPropertyContext(string configuration) : base(configuration)
			{

			}

			public  Dictionary<string, object> Nesto { get; } = new();
		}

		[Table]
		sealed class ContextPropertyRow
		{
			[Column]              public int     Id    { get; set; }
			[Column(Length = 50)] public string? Value { get; set; }
		}
	}
}
