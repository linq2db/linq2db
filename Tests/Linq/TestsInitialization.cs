using System;
using System.Data.Common;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;

using LinqToDB.Common;
using LinqToDB.DataProvider.ClickHouse;
using LinqToDB.Internal.DataProvider.DB2;
using LinqToDB.Metrics;
using LinqToDB.Tools.Activity;

using NUnit.Framework;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Execution;
using NUnit.ParallelByResource;

using Oracle.ManagedDataAccess.Client;

using Tests;

// Mark every fixture/test parallelizable so NUnit assigns the Parallel execution strategy
// and dispatches each case. The actual concurrency is governed by ResourceLaneDispatcher
// (installed in OneTimeSetUp): cases are routed to per-provider lanes so same-database tests
// never overlap. Tests that mutate global state are excluded via [NonParallelizable].
[assembly: Parallelizable(ParallelScope.All)]

/// <summary>
/// 1. Don't add namespace to this class! It's intentional
/// 2. This class implements test assembly setup/teardown methods.
/// </summary>
[SetUpFixture]
public class TestsInitialization
{
	static bool _doMetrics;

	static ResourceLaneDispatcher? _dispatcher;

	[OneTimeSetUp]
	public void TestAssemblySetup()
	{
#if NET8_0_OR_GREATER
		// this API is not available in NETFX, but for some reason it works if SDS test run first (which is true now)
		IntPtr? handle = null;
		System.Runtime.InteropServices.NativeLibrary.SetDllImportResolver(typeof(System.Data.SQLite.AssemblySourceIdAttribute).Assembly, (module, assembly, searchPath) =>
		{
			if (module == "e_sqlite3")
			{
				if (handle == null)
				{
					// This code targets System.Data.SQLite version 2.0.2
					var type = assembly.GetType("System.Data.SQLite.UnsafeNativeMethods");
					if (type == null)
					{
						throw new InvalidOperationException($"Failed to find type 'System.Data.SQLite.UnsafeNativeMethods' in assembly '{assembly.FullName}'.");
					}

					var field = type.GetField("_SQLiteNativeModuleHandle", BindingFlags.Static | BindingFlags.NonPublic);
					if (field == null)
					{
						throw new InvalidOperationException($"Failed to find field '_SQLiteNativeModuleHandle' in type '{type.FullName}'.");
					}

					handle = field.GetValue(null) as IntPtr?;
					if (handle == null)
					{
						throw new InvalidOperationException("Failed to get value of '_SQLiteNativeModuleHandle'.");
					}
				}

				return handle.Value;
			}

			return IntPtr.Zero;
		});

		// DB2/Informix on Linux load their native client (libdb2.so) from the clidriver that
		// Build/Azure/scripts/db2.provider.sh extracts next to the test binaries. CI exports
		// LD_LIBRARY_PATH=clidriver/lib, but that env var doesn't reliably propagate to the
		// testhost subprocess, so the native load intermittently fails. Resolve libdb2.so
		// explicitly from the known clidriver path. See https://github.com/linq2db/linq2db/issues/5538
		if (OperatingSystem.IsLinux())
		{
			var providerAssembly = LinqToDB.Internal.Common.Tools.TryLoadAssembly(
				DB2ProviderAdapter.AssemblyName, DB2ProviderAdapter.ProviderFactoryName);

			providerAssembly ??= LinqToDB.Internal.Common.Tools.TryLoadAssembly(
				DB2ProviderAdapter.AssemblyNameOld, DB2ProviderAdapter.ProviderFactoryName);

			if (providerAssembly != null)
			{
				IntPtr db2Handle = default;
				System.Runtime.InteropServices.NativeLibrary.SetDllImportResolver(providerAssembly, (module, assembly, searchPath) =>
				{
					if (module == "libdb2.so")
					{
						if (db2Handle == default)
						{
							var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "clidriver", "lib", "libdb2.so");
							if (File.Exists(path))
								db2Handle = System.Runtime.InteropServices.NativeLibrary.Load(path);
						}

						if (db2Handle != default)
							return db2Handle;
					}

					return IntPtr.Zero;
				});
			}
		}
#else
		// force load of SDS runtime first as there is no SetDllImportResolver API
		using (var _ = new System.Data.SQLite.SQLiteConnection("", false))
		{ }
#endif

#if DEBUG
		ActivityService.AddFactory(ActivityHierarchyFactory);

		static IActivity? ActivityHierarchyFactory(ActivityID activityID)
		{
			var ctx = CustomTestContext.Get();

			if (ctx.Get<bool>(CustomTestContext.TRACE_DISABLED) != true)
				return new ActivityHierarchy(activityID, s => Debug.WriteLine(s));
			return null;
		}

		_doMetrics = true;
#else
		_doMetrics = TestConfiguration.StoreMetrics == true;
#endif

		if (_doMetrics)
		{
			Configuration.TraceMaterializationActivity = true;
			ActivityService.AddFactory(ActivityStatistics.Factory);
		}

		// required for tests expectations
		ClickHouseOptions.Default = ClickHouseOptions.Default with { UseStandardCompatibleAggregates = true };

		// Cap the process-wide query cache to bound test-process memory. The default cap is 10000
		// entries but a full run only produces ~1700 distinct queries, so it never trims and every
		// distinct query is retained.
		{
			// The guard is the process's bitness, not its TFM. What runs out is the 32-bit address
			// space: a full x86 run reaches ~1.8GB of the 2GB limit, and NUnit's end-of-run result
			// serialization then needs one contiguous string it cannot get. The cap is worth ~45MB of
			// that. netfx legs are capped regardless of bitness - the net462 x64 SQL Server EXTRAS leg
			// runs out without it - so this is a union of the two conditions.
			//
			// 64-bit non-netfx legs keep the default: a small cap trims freshly-added, low-hit entries
			// mid-test, which breaks the exact-miss-count cache tests, and there the address space is
			// not the constraint. Overridable per leg via L2DB_TEST_QUERYCACHE.
#if NETFRAMEWORK
			var capByDefault = true;
#else
			var capByDefault = IntPtr.Size == 4;
#endif
			var qcMax = TestEnvironment.QueryCacheMax ?? (capByDefault ? 100 : (int?)null);

			if (qcMax != null)
				LinqToDB.Internal.Linq.QueryCache.Default.MaxEntriesOverride = qcMax;
		}

		// uncomment it to run tests with SeqentialAccess command behavior
		//LinqToDB.Common.Configuration.OptimizeForSequentialAccess = true;
		//DbCommandProcessorExtensions.Instance = new SequentialAccessCommandProcessor();

		// SQL CE comes from the test output (SqlCe.Runtime.props), except on .NET Framework when a GAC copy is installed;
		// on .NET its DbProviderFactories entry is registered here
		RegisterSqlCEFactory();

		// enable ora11 protocol with v23 client
		OracleConfiguration.SqlNetAllowedLogonVersionClient = OracleAllowedLogonVersionClient.Version11;

#if NETFRAMEWORK && !AZURE
		// configure assembly redirect for referenced assemblies to use version from GAC
		// this solves exception from provider-specific tests, when it tries to load version from redist folder
		// but loaded from GAC assembly has other version
		AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
		{
			var requestedAssembly = new AssemblyName(args.Name);

			if (requestedAssembly.Name == "IBM.Data.DB2")
				return DbProviderFactories.GetFactory("IBM.Data.DB2").GetType().Assembly;

			if (requestedAssembly.Name == "IBM.Data.Informix")
			{
				// chose your red or blue pill carefully
				//return DbProviderFactories.GetFactory("IBM.Data.Informix").GetType().Assembly;
#pragma warning disable CS0618 // Type or member is obsolete
				return typeof(IBM.Data.Informix.IfxTimeSpan).Assembly;
#pragma warning restore CS0618 // Type or member is obsolete
			}

			return null;
		};
#endif

		// register test providers
		TestNoopProvider.Init();
		SQLiteMiniprofilerProvider.Init();

		// uncomment to run FEC for all tests and comment reset line in TestBase.OnAfterTest
		//LinqToDB.Common.Compilation.SetExpressionCompiler(_ => FastExpressionCompiler.ExpressionCompiler.CompileFast(_, true));

		//custom initialization logic
		CustomizationSupport.Init();

		// Parallelize tests across database providers: route each provider's tests to a
		// dedicated lane so the same database is never hit concurrently. Only swap when
		// NUnit is actually running in parallel; a serial run keeps the original dispatcher.
		// The cap bounds per-lane memory, not CPU, so 2xCPU is a proxy rather than a measurement: it happens
		// to hold on the CI agents, but a many-core machine with modest memory gets the loosest cap exactly
		// where it binds hardest. Set MaxParallelLanes explicitly there - see CONTRIBUTING.md.
		var configuredLanes = TestConfiguration.MaxParallelLanes;
		var maxLanes        = configuredLanes ?? (2 * Environment.ProcessorCount);
		if (maxLanes < 1)
			maxLanes = 1;

		// Lane routing is traced only on request. A lane that hangs or misroutes is the one failure here
		// that cannot be diagnosed after the fact, so the sink exists - but it is off by default because
		// it logs per work item.
		IParallelDiagnostics? diagnostics = TestEnvironment.ParallelDiagnostics
			? new DelegateParallelDiagnostics(m => TestContext.Progress.WriteLine(m))
			: null;

		if (ResourceLaneDispatcherInstaller.TryInstall(new DatabaseLaneStrategy(), diagnostics, maxLanes, out var workers, out _dispatcher))
		{
			TestBase.ParallelExecutionEnabled = true;
			// maxLanes is the concurrency ceiling, not nunitWorkers: resource tests run on the dispatcher's
			// own lane threads rather than NUnit's workers, so the effective limit is the smaller of
			// maxLanes and the number of distinct provider contexts in the run.
			TestContext.Progress.WriteLine($"[parallel] installed ResourceLaneDispatcher (maxLanes={maxLanes} [{(configuredLanes.HasValue ? "from config" : "default 2xCPU")}] is the concurrency ceiling, cpus={Environment.ProcessorCount}, nunitWorkers={workers} dispatch only)");
		}
		else
		{
			TestContext.Progress.WriteLine($"[parallel] not installed; dispatcher is {TestExecutionContext.CurrentContext.Dispatcher?.GetType().Name ?? "null"}");
		}

		// A provider only gets a CreateDatabase case when it is in TestConfiguration.Providers, but the
		// IncludeDataSources family selects test arguments from UserProviders alone - so the Northwind
		// contexts and TestNoopProvider reach tests, and become resource-lane keys, with nothing that
		// will ever signal their readiness latch. Left unmarked, each of those lanes blocks its first
		// test for the full latch timeout while holding the dispatcher's read lock.
		var createDatabaseProviders = TestConfiguration.GetCreateDatabaseProviders(Array.Empty<string>());

		foreach (var provider in TestConfiguration.UserProviders.Except(createDatabaseProviders, StringComparer.OrdinalIgnoreCase))
			CustomTestContext.MarkDatabaseReady(provider);

		// Set up in-memory databases (SQLite/DuckDB) for any provider configured with an in-memory
		// connection string (CI), before a_CreateData seeds them. No-op for the normal file-based setup.
		SetupInMemoryDatabases();

		// Hold one Access connection open for the run - see the method for why. No-op where Access isn't tested.
		SetupAccessKeepAlive();
	}

	private void RegisterSqlCEFactory()
	{
		if (!TestConfiguration.UserProviders.Contains(LinqToDB.ProviderName.SqlCe))
			return;

		// SQL CE's natives bind the WinSxS VC90 CRT (no private copy is deployed, see SqlCe.Runtime.props);
		// logged so a native-load failure on CI shows whether the runner has it
		try
		{
			var arch     = Environment.Is64BitProcess ? "amd64" : "x86";
			var winSxS   = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "WinSxS");
			var versions = Directory.Exists(winSxS)
				? Directory
					.GetDirectories(winSxS, $"{arch}_microsoft.vc90.crt_*")
					.Select(d => Path.GetFileName(d).Split('_')[3])
					.ToArray()
				: [];

			TestContext.Progress.WriteLine($"[sqlce] WinSxS vc90.crt {arch}: {(versions.Length == 0 ? "none" : string.Join(", ", versions))}");
		}
		catch (Exception ex)
		{
			TestContext.Progress.WriteLine($"[sqlce] WinSxS listing failed: {ex.Message}");
		}

#if !NETFRAMEWORK
		var assembly = Assembly.LoadFrom(Path.Combine(Path.GetDirectoryName(typeof(TestsInitialization).Assembly.Location)!, "System.Data.SqlServerCe.dll"));
		DbProviderFactories.RegisterFactory("System.Data.SqlServerCe.4.0", assembly.GetType("System.Data.SqlServerCe.SqlCeProviderFactory", true)!);
#endif

		var location = LinqToDB.Internal.DataProvider.SqlCe.SqlCeProviderAdapter.GetInstance().ConnectionType.Assembly.Location;
		TestContext.Progress.WriteLine($"[sqlce] System.Data.SqlServerCe: {location} {FileVersionInfo.GetVersionInfo(location).FileVersion}");
	}

	// Route SQLite/DuckDB CI runs to in-memory databases (connection strings in Build/Azure/*/sqlite.json
	// and duckdb.json) to avoid the per-commit filesystem sync that dominates their on-disk runs. Both use
	// a shared-cache in-memory connection string (SQLite ...cache=shared, DuckDB :memory:?cache=shared)
	// that is shared across all connections, so each only needs one keep-alive connection held open for
	// the run (the DB is destroyed once its last connection closes) — registered in TestInMemoryDatabases.
	// Auto-activates per config only when its connection string is in-memory; a complete no-op for the
	// normal file-based (dev) setup.
	// Access over ODBC pays for every connection twice over, and both charges fall on opening the first one.
	// The ACE driver has no pooling - it is the one driver with no CPTimeout under its ODBCINST.INI key, so
	// the driver manager closes each connection for real - and ACEODBC.DLL leaks three OS handles per connect
	// that it never releases: the Office 16.0 "common" registry key, the same key again through the
	// Click-to-Run virtualization layer, and an ETW registration. Neither is ours to fix; both were measured
	// against a raw OdbcConnection with no linq2db on the path, and against the same driver with no database
	// at all, while a different ODBC driver over the identical stack showed neither.
	//
	// What that costs is the 0->1 transition. While any connection to the file is open the driver keeps its
	// state, and every further connect is cheap and leaks nothing - so one connection held for the run pays
	// the price once instead of once per test. Measured over the full Access suite: it did not finish at all
	// before (a run stopped at 36 minutes had reached 2096 of 7861 tests, holding 13891 handles and slowing
	// from 112 to 2-6 tests a minute), and completes in 13 minutes with this, handle count flat.
	//
	// Access over OLE DB pays that same 0->1 transition, and one held connection pays it once the same way.
	// Measured over the full Access suite against the ACE build CI installs (2010 redistributable, x86): the
	// OLE-DB-only leg takes 332s with a connection held open against 1866s without one. It shows nothing in a
	// leg that runs both transports, because they drive one shared ACE engine core - the ODBC anchor above
	// already keeps it warm for both - so this anchor only earns its place once the leg is split per provider,
	// which it now is (see the Access_ACE_* entries in Build/Azure/pipelines/templates/test-matrix.yml).
	//
	// It is not a crash guard, despite what the leg's history suggests. That leg also takes a hard 0xC0000005
	// inside ACE from time to time; that is dotnet/runtime#46187, it long pre-dates either keep-alive, it still
	// happens with both anchors held, and the pipeline absorbs it with retry: true. Ruled out as causes while
	// chasing it, so they are not re-attempted: connection churn (the anchored build crashed just the same),
	// the query shape (SELECT TOP 1 CVar(?) over a DBTYPE_GUID parameter - what BuildSqlParameterCastExpression
	// emits, since Access has no CAST - survives isolated hammering, as do a bare parameter and a literal), and
	// pooling (ACE registers OLEDB_SERVICES = 0xFFFFFFFE, every service except resource pooling, so there is
	// nothing for OleDbConnection.ReleaseObjectPool to release).
	//
	// Registered with the same keep-alive list the in-memory databases use: not an in-memory database, but the
	// same lifetime - opened before the first test, disposed at assembly teardown.
	static void SetupAccessKeepAlive()
	{
		// One anchor per transport, not per config. Within a transport both configs point at the same file
		// through different engines - for ODBC {Microsoft Access Driver (*.mdb, *.accdb)} is ACE and the
		// {...(*.mdb)} one is Jet, for OLE DB Microsoft.ACE.OLEDB.12.0 and Microsoft.Jet.OLEDB.4.0 likewise -
		// and a connection string exists for both no matter which are enabled. Pinning that single file open
		// through two Access engines for the whole run is not a supported combination, so the first config that
		// opens wins and the rest of its group is left alone. Each transport still gets an anchor of its own:
		// they share an engine core, so either one would warm both, but a split leg enables only one of them.
		// LibRed gets no anchor: the 0->1 charge above is a property of the Microsoft drivers, and a managed
		// in-process engine has neither the driver-manager close nor the handle leak.
		KeepOneAccessConnectionAlive("ODBC",   new[] { "Access.Ace.Odbc",  "Access.Jet.Odbc"  }, static cs => new System.Data.Odbc.OdbcConnection(cs));
		KeepOneAccessConnectionAlive("OLE DB", new[] { "Access.Ace.OleDb", "Access.Jet.OleDb" }, static cs => new System.Data.OleDb.OleDbConnection(cs));
	}

	static void KeepOneAccessConnectionAlive(string transport, string[] names, Func<string, DbConnection> create)
	{
		foreach (var name in names)
		{
			// Only what this run actually tests.
			if (!TestConfiguration.UserProviders.Contains(name))
				continue;

			string cs;
			try { cs = LinqToDB.Data.DataConnection.GetConnectionString(name); }
			catch { continue; }

			// Whitespace, not just null: a provider can be enabled with an empty connection string, and
			// handing that to Open() only to land in the catch below is noise for a known non-starter.
			if (string.IsNullOrWhiteSpace(cs))
				continue;

			var keep = create(cs);

			try
			{
				keep.Open();
			}
			catch (Exception ex)
			{
				// No ACE driver on this leg, or no database file: Access simply is not tested here, and a
				// keep-alive that cannot open must not take down the whole assembly's setup. The catch is
				// deliberately broad - see SetupDuckDBInMemory below, where catching only the expected
				// exception type missed a TypeInitializationException wrapping it and failed every test in
				// the assembly. Log the whole exception, not just Message, so that if something other than
				// "not installed here" ever lands in this path it is still diagnosable from the log.
				TestContext.Progress.WriteLine($"[access-keepalive] skipped {name}: {ex}");
				keep.Dispose();
				continue;
			}

			TestInMemoryDatabases.AddKeepAlive(keep);
			TestContext.Progress.WriteLine($"[access-keepalive] holding an open {transport} connection for {name}");

			return;
		}
	}

	static void SetupInMemoryDatabases()
	{
		SetupSqliteInMemory();
#if !NETFRAMEWORK
		SetupDuckDBInMemory();
#endif
	}

	static void SetupSqliteInMemory()
	{
		// The SQLite configs the CI job enables, each with its committed on-disk source file. `classic`
		// picks the ADO provider (System.Data.SQLite vs Microsoft.Data.Sqlite).
		var configs = new (string name, bool classic, string sourceFile)[]
		{
			("SQLite.Classic",      true,  "TestData.sqlite"),
			("SQLite.Classic.MPU",  true,  "TestData.MiniProfiler.Unmapped.sqlite"),
			("SQLite.Classic.MPM",  true,  "TestData.MiniProfiler.Mapped.sqlite"),
			("SQLite.MS",           false, "TestData.MS.sqlite"),
			("Northwind.SQLite",    true,  "Northwind.sqlite"),
			("Northwind.SQLite.MS", false, "Northwind.MS.sqlite"),
		};

		foreach (var (name, classic, sourceFile) in configs)
		{
			string cs;
			try { cs = LinqToDB.Data.DataConnection.GetConnectionString(name); }
			catch { continue; }

			if (cs == null || cs.IndexOf("mode=memory", StringComparison.OrdinalIgnoreCase) < 0)
				continue; // file-based -> nothing to keep alive

			DbConnection keep = classic
				? new System.Data.SQLite.SQLiteConnection(cs)
				: new Microsoft.Data.Sqlite.SqliteConnection(cs);
			keep.Open();
			TestInMemoryDatabases.AddKeepAlive(keep);

			// Preload the in-memory DB from its committed on-disk file via the SQLite online-backup API,
			// so a filtered run (which skips the a_CreateData seeding) still has tables and data. Full
			// runs re-seed TestData on top; Northwind (no SQL seed script) is only ever loaded this way.
			var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Database", sourceFile);
			if (File.Exists(path))
			{
				if (classic)
				{
					using var src = new System.Data.SQLite.SQLiteConnection($"Data Source={path};Read Only=True");
					src.Open();
					src.BackupDatabase((System.Data.SQLite.SQLiteConnection)keep, "main", "main", -1, null, 0);
				}
				else
				{
					using var src = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Mode=ReadOnly");
					src.Open();
					src.BackupDatabase((Microsoft.Data.Sqlite.SqliteConnection)keep);
				}
			}

			TestContext.Progress.WriteLine($"[sqlite-inmemory] keep-alive open for {name} ({cs})");
		}
	}

#if !NETFRAMEWORK
	static void SetupDuckDBInMemory()
	{
		string cs;
		try { cs = LinqToDB.Data.DataConnection.GetConnectionString("DuckDB"); }
		catch { return; }

		if (cs == null || cs.IndexOf(":memory:", StringComparison.OrdinalIgnoreCase) < 0)
			return; // file-based -> nothing to do

		// A DuckDB shared-cache in-memory database (Data Source=:memory:?cache=shared) is shared by every
		// connection using the same string — exactly like SQLite — so we only need to hold one master
		// connection open; the database is destroyed once its last connection closes.
		var master = new DuckDB.NET.Data.DuckDBConnection(cs);
		try
		{
			master.Open();
		}
		catch (Exception ex) when (ex is DllNotFoundException || ex.InnerException is DllNotFoundException)
		{
			// no native duckdb on this leg (e.g. the x86 Access runs, where DuckDB isn't a tested
			// provider) — skip the in-memory keep-alive rather than failing global OneTimeSetUp.
			// The native load happens in DuckDBConnectionStringBuilder's static ctor, so the CLR hands
			// us TypeInitializationException wrapping the DllNotFoundException; catching only the latter
			// missed it and took down TestAssemblySetup, failing every test in the assembly.
			master.Dispose();
			return;
		}

		TestInMemoryDatabases.AddKeepAlive(master);

		// Preload from the committed on-disk file so a filtered run (which skips a_CreateData) still has
		// tables and data. DuckDB can't COPY FROM DATABASE (it inserts child rows before parents, hitting
		// an FK violation), so round-trip via EXPORT/IMPORT DATABASE, which loads schema -> data ->
		// constraints in phases and preserves sequence values. Full runs re-seed on top (create drops first).
		var srcFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Database", "TestData.duckdb");
		if (File.Exists(srcFile))
		{
			var work = Path.Combine(Path.GetTempPath(), $"l2db-duckdb-{Guid.NewGuid():N}.duckdb");
			var dump = Path.Combine(Path.GetTempPath(), $"l2db-duckdb-{Guid.NewGuid():N}");
			try
			{
				// export off a copy so the committed file is never opened writable
				File.Copy(srcFile, work, true);
				using (var fileDb = new DuckDB.NET.Data.DuckDBConnection($"Data Source={work.Replace('\\', '/')}"))
				{
					fileDb.Open();
					using var ec = fileDb.CreateCommand();
					ec.CommandText = $"EXPORT DATABASE '{dump.Replace('\\', '/')}' (FORMAT PARQUET)";
					ec.ExecuteNonQuery();
				}

				using var ic = master.CreateCommand();
				ic.CommandText = $"IMPORT DATABASE '{dump.Replace('\\', '/')}'";
				ic.ExecuteNonQuery();
				TestContext.Progress.WriteLine($"[duckdb-inmemory] preloaded from {srcFile}");
			}
			finally
			{
				try { File.Delete(work); } catch { /* best effort */ }

				try { if (Directory.Exists(dump)) Directory.Delete(dump, true); } catch { /* best effort */ }
			}
		}

		TestContext.Progress.WriteLine($"[duckdb-inmemory] keep-alive open ({cs})");
	}
#endif

	// Pooled IBM connections left until process exit race the driver's exit handler against its pool timer (SIGSEGV, exit 139).
	// InternalOperation1 is the driver's pool purge; reflection keeps legs without the driver from loading it.
	static void PurgeDB2ConnectionPool()
	{
		var clientNamespace = DB2ProviderAdapter.ClientNamespace;
		var driver          = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(static a => a.GetName().Name == DB2ProviderAdapter.AssemblyName);

#if !NETFRAMEWORK
		// IBM.Data.DB2.Core: the legacy .NET client DB2ProviderAdapter still falls back to.
		if (driver == null)
		{
			clientNamespace = DB2ProviderAdapter.ClientNamespaceOld;
			driver          = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(static a => a.GetName().Name == DB2ProviderAdapter.AssemblyNameOld);
		}
#endif

		var purge  = driver?.GetType($"{clientNamespace}.DB2ConnPool")?.GetMethod("InternalOperation1", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes);

		if (purge == null)
			return;

		try
		{
			purge.Invoke(null, null);
			TestContext.Progress.WriteLine("[db2] connection pool purged");
		}
		catch (Exception ex)
		{
			// Best effort: a purge failure must not fail a run whose tests have all completed.
			TestContext.Progress.WriteLine($"[db2] connection pool purge failed: {ex.InnerException?.Message ?? ex.Message}");
		}
	}

	[OneTimeTearDown]
	public void TestAssemblyTeardown()
	{
		// End the lanes and name any that is still running. Nothing else does: a lane stuck on an item
		// would otherwise leave the run hanging with no indication of which one.
		_dispatcher?.Shutdown(m => TestContext.Progress.WriteLine(m), TimeSpan.FromSeconds(10));

		TestInMemoryDatabases.DisposeAll();

		PurgeDB2ConnectionPool();

		if (_doMetrics)
		{
			var str = ActivityStatistics.GetReport();

			Debug.WriteLine(str);
			TestContext.Progress.WriteLine(str);

			if (TestConfiguration.StoreMetrics == true)
				BaselinesWriter.WriteMetrics(TestConfiguration.BaselinesPath!, str);
		}
	}
}
