using System;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Analyzers;
using LinqToDB.Analyzers.CodeFixes;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

using NUnit.Framework;

namespace Tests.Analyzers
{
	[TestFixture]
	public sealed class StringHintCodeFixTests
	{
		// An exact rewrite (a provider's own string overload) and a restricting one (a generic overload) have different
		// keys, so Fix-All started from one never applies the other.
		const string SqlServerKey           = StringHintAnalyzer.DiagnosticId + "|SQL Server";
		const string SqlServerRestrictedKey = StringHintAnalyzer.DiagnosticId + "|SQL Server|restricted";
		const string SqlCeRestrictedKey     = StringHintAnalyzer.DiagnosticId + "|SQL Server CE|restricted";

		// The fix is chosen by its equivalence key (one per provider), so a generic receiver's provider choice is explicit.
		static Task VerifyAsync(string source, string fixedSource, string? equivalenceKey, Action<CSharpCodeFixTest<StringHintAnalyzer, StringHintCodeFixProvider, DefaultVerifier>>? configure = null)
		{
			var test = new CSharpCodeFixTest<StringHintAnalyzer, StringHintCodeFixProvider, DefaultVerifier>
			{
				TestCode                  = source,
				FixedCode                 = fixedSource,
				ReferenceAssemblies       = TestReferenceAssemblies.Default,
				CodeActionEquivalenceKey  = equivalenceKey,
			};

			var reference = MetadataReference.CreateFromFile(typeof(Sql).Assembly.Location);
			test.TestState.AdditionalReferences.Add(reference);
			test.FixedState.AdditionalReferences.Add(reference);
			test.BatchFixedState.AdditionalReferences.Add(reference);

			configure?.Invoke(test);

			return test.RunAsync(CancellationToken.None);
		}

		[Test]
		public async Task GenericTableGetsAsSqlServerAndUsing()
		{
			await VerifyAsync(
				"""
				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TableHint("NOLOCK")|];
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock();
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		[Test]
		public async Task GenericTableSqlCeChoice()
		{
			await VerifyAsync(
				"""
				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|With("NOLOCK")|];
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlCe;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlCe().WithNoLock();
					}
				}
				""",
				SqlCeRestrictedKey);
		}

		[Test]
		public async Task ProviderReceiverKeepsChainLayout()
		{
			await VerifyAsync(
				"""
				using System.Linq;

				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { public int Id { get; set; } }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t
							.AsSqlServer()
							.[|TableHint("UpdLock")|]
							.Where(x => x.Id > 0);
					}
				}
				""",
				"""
				using System.Linq;

				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { public int Id { get; set; } }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t
							.AsSqlServer()
							.WithUpdLock()
							.Where(x => x.Id > 0);
					}
				}
				""",
				SqlServerKey);
		}

		[Test]
		public async Task QueryHintOnGenericQuery()
		{
			await VerifyAsync(
				"""
				using System.Linq;

				using LinqToDB;

				class Row { }

				class C
				{
					void M(IQueryable<Row> q)
					{
						var r = q.[|QueryHint("RECOMPILE")|].ToList();
					}
				}
				""",
				"""
				using System.Linq;

				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(IQueryable<Row> q)
					{
						var r = q.AsSqlServer().OptionRecompile().ToList();
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		[Test]
		public async Task TablesInScopeHintOnTableAddsAsQueryableAndSystemLinq()
		{
			await VerifyAsync(
				"""
				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TablesInScopeHint("NOLOCK")|];
					}
				}
				""",
				"""
				using System.Linq;
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsQueryable().AsSqlServer().WithNoLockInScope();
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		[Test]
		public async Task StaticCallForm()
		{
			await VerifyAsync(
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = LinqExtensions.[|TableHint(t, "NOLOCK")|];
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock();
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		[Test]
		public async Task NamespaceImportedInsideNamespaceIsNotAddedAgain()
		{
			await VerifyAsync(
				"""
				using LinqToDB;

				namespace App
				{
					using LinqToDB.DataProvider.SqlServer;

					class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.[|TableHint("NOLOCK")|];
						}
					}
				}
				""",
				"""
				using LinqToDB;

				namespace App
				{
					using LinqToDB.DataProvider.SqlServer;

					class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.AsSqlServer().WithNoLock();
						}
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		[Test]
		public async Task NamedReorderedArgumentsUseTheBoundReceiver()
		{
			await VerifyAsync(
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = LinqExtensions.[|TableHint(hint: "NOLOCK", table: t)|];
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock();
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		[Test]
		public async Task GenericWithOnSqlServerReceiverOffersSqlCeToo()
		{
			await VerifyAsync(
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().[|With("NOLOCK")|];
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlCe;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().AsSqlCe().WithNoLock();
					}
				}
				""",
				SqlCeRestrictedKey);
		}

		[Test]
		public async Task GenericWithOnSqlServerReceiverSqlServerChoice()
		{
			await VerifyAsync(
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().[|With("NOLOCK")|];
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock();
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		[Test]
		public async Task NewUsingGoesAfterGlobalUsings()
		{
			await VerifyAsync(
				"""
				global using System.Collections.Generic;
				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TablesInScopeHint("NOLOCK")|];
					}
				}
				""",
				"""
				global using System.Collections.Generic;
				using System.Linq;
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsQueryable().AsSqlServer().WithNoLockInScope();
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		[Test]
		public async Task FixAllFromAnExactRewriteLeavesGenericCallsAlone()
		{
			await VerifyAsync(
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var a = t.AsSqlServer().[|TableHint("NOLOCK")|];
						var b = t.[|With("NOLOCK")|];
						var c = t.AsSqlServer().[|TableHint("NOLOCK")|];
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var a = t.AsSqlServer().WithNoLock();
						var b = t.[|With("NOLOCK")|];
						var c = t.AsSqlServer().WithNoLock();
					}
				}
				""",
				SqlServerKey,
				static test =>
				{
					test.NumberOfIncrementalIterations = 2;
					test.NumberOfFixAllIterations      = 1;

					// The call the Fix-All leaves alone is still reported.
					test.FixedState.MarkupHandling = MarkupMode.Allow;
				});
		}

		[Test]
		public async Task FixAllFromARestrictingRewriteLeavesExactCallsAlone()
		{
			await VerifyAsync(
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var a = t.[|TableHint("NOLOCK")|];
						var b = t.AsSqlServer().[|TableHint("NOLOCK")|];
						var c = t.[|With("NOLOCK")|];
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var a = t.AsSqlServer().WithNoLock();
						var b = t.AsSqlServer().[|TableHint("NOLOCK")|];
						var c = t.AsSqlServer().WithNoLock();
					}
				}
				""",
				SqlServerRestrictedKey,
				static test =>
				{
					test.NumberOfIncrementalIterations = 2;
					test.NumberOfFixAllIterations      = 1;

					// The call the Fix-All leaves alone is still reported.
					test.FixedState.MarkupHandling = MarkupMode.Allow;
				});
		}

		// A generic overload returns ITable<T> / IQueryable<T>, the typed helper the provider's type. A var local written
		// again after its declaration keeps the original type, or the later assignment would no longer compile.
		[Test]
		public async Task ReassignedVarLocalKeepsTheQueryType()
		{
			await VerifyAsync(
				"""
				using System.Linq;

				using LinqToDB;

				class Row { public int Id { get; set; } }

				class C
				{
					void M(IQueryable<Row> source, bool f)
					{
						var q = source.[|QueryHint("RECOMPILE")|];

						if (f)
							q = q.Where(x => x.Id > 0);
					}
				}
				""",
				"""
				using System.Linq;

				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { public int Id { get; set; } }

				class C
				{
					void M(IQueryable<Row> source, bool f)
					{
						IQueryable<Row> q = source.AsSqlServer().OptionRecompile();

						if (f)
							q = q.Where(x => x.Id > 0);
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		[Test]
		public async Task ReassignedVarLocalKeepsTheTableType()
		{
			await VerifyAsync(
				"""
				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t, ITable<Row> other)
					{
						var r = (t.[|TableHint("NOLOCK")|]);
						r = other;
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t, ITable<Row> other)
					{
						ITable<Row> r = (t.AsSqlServer().WithNoLock());
						r = other;
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// The exact rewrite keeps the provider's type, so nothing changes around it.
		[Test]
		public async Task ReassignedVarLocalOfAnExactRewriteStaysVar()
		{
			await VerifyAsync(
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().[|TableHint("NOLOCK")|];
						r = t.AsSqlServer();
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock();
						r = t.AsSqlServer();
					}
				}
				""",
				SqlServerKey);
		}

		// An anonymous element type cannot be written out, so no restricting rewrite is offered for a reassigned local.
		[Test]
		public async Task ReassignedVarLocalOfAnAnonymousTypeGetsNoRestrictingRewrite()
		{
			const string source = """
				using System.Linq;

				using LinqToDB;

				class Row { public int Id { get; set; } }

				class C
				{
					void M(IQueryable<Row> source)
					{
						var q = source.Select(x => new { x.Id }).[|QueryHint("RECOMPILE")|];
						q = q.Where(x => x.Id > 0);
					}
				}
				""";

			await VerifyAsync(source, source, SqlServerRestrictedKey);
		}

		// The SDK writes implicit and <Using> imports to GlobalUsings.g.cs as `global using global::X;`.
		[Test]
		public async Task SdkGlobalUsingsWithTheGlobalAliasAreNotAddedAgain()
		{
			const string globalUsings = """
				global using global::System.Linq;
				global using global::LinqToDB.DataProvider.SqlServer;
				""";

			await VerifyAsync(
				"""
				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TablesInScopeHint("NOLOCK")|];
					}
				}
				""",
				"""
				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsQueryable().AsSqlServer().WithNoLockInScope();
					}
				}
				""",
				SqlServerRestrictedKey,
				test =>
				{
					test.TestState.Sources.Add(("/0/GlobalUsings.g.cs", globalUsings));
					test.FixedState.Sources.Add(("/0/GlobalUsings.g.cs", globalUsings));
				});
		}

		[Test]
		public async Task LocalUsingWithTheGlobalAliasIsNotAddedAgain()
		{
			await VerifyAsync(
				"""
				using global::System.Linq;

				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TablesInScopeHint("NOLOCK")|];
					}
				}
				""",
				"""
				using global::System.Linq;

				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsQueryable().AsSqlServer().WithNoLockInScope();
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// With no using in the file, the new directive goes below the file header: a #define after it would not compile.
		[Test]
		public async Task FirstUsingGoesBelowTheFileHeader()
		{
			await VerifyAsync(
				"""
				// File header.
				#define LOCAL_SYMBOL

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TableHint("NOLOCK")|];
					}
				}
				""",
				"""
				// File header.
				#define LOCAL_SYMBOL

				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock();
					}
				}
				""",
				SqlServerRestrictedKey,
				static test =>
				{
					test.TestState.Sources.Add(("/0/GlobalUsings.cs", "global using LinqToDB;"));
					test.FixedState.Sources.Add(("/0/GlobalUsings.cs", "global using LinqToDB;"));
				});
		}

		// Usings grouped by blank lines: a System namespace joins the System group, not the group after it.
		[Test]
		public async Task NewUsingJoinsItsOwnGroup()
		{
			await VerifyAsync(
				"""
				using System;

				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TablesInScopeHint("NOLOCK")|];
					}
				}
				""",
				"""
				using System;
				using System.Linq;

				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsQueryable().AsSqlServer().WithNoLockInScope();
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// A doc comment on the first declaration stays on it.
		[Test]
		public async Task FirstUsingGoesAboveTheFirstDeclarationsDocComment()
		{
			await VerifyAsync(
				"""
				/// <summary>A row.</summary>
				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TableHint("NOLOCK")|];
					}
				}
				""",
				"""
				using LinqToDB.DataProvider.SqlServer;

				/// <summary>A row.</summary>
				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock();
					}
				}
				""",
				SqlServerRestrictedKey,
				static test =>
				{
					test.TestState.Sources.Add(("/0/GlobalUsings.cs", "global using LinqToDB;"));
					test.FixedState.Sources.Add(("/0/GlobalUsings.cs", "global using LinqToDB;"));
				});
		}

		// Fixed one after the other, the second hint already sits on the provider's receiver after the first rewrite, so
		// it binds the provider's own overload and the exact rewrite adds no second AsSqlServer().
		[Test]
		public async Task ChainedHintsFixedOneAfterAnotherShareOneAsCall()
		{
			await VerifyAsync(
				"""
				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TableHint("NOLOCK")|].[|TableHint("READPAST")|];
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock().WithReadPast();
					}
				}
				""",
				null,
				static test =>
				{
					// The first action of each step: SQL Server's restricting rewrite, then the exact one.
					test.CodeActionIndex               = 0;
					test.NumberOfIncrementalIterations = 2;
					test.CodeFixTestBehaviors         |= CodeFixTestBehaviors.SkipFixAllCheck;
				});
		}

		// Each occurrence adds the same using; Fix-All merges them into one.
		[Test]
		public async Task FixAllAddsTheUsingOnce()
		{
			await VerifyAsync(
				"""
				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var a = t.[|TableHint("NOLOCK")|];
						var b = t.[|With("READPAST")|];
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var a = t.AsSqlServer().WithNoLock();
						var b = t.AsSqlServer().WithReadPast();
					}
				}
				""",
				SqlServerRestrictedKey,
				static test =>
				{
					test.NumberOfIncrementalIterations = 2;
					test.NumberOfFixAllIterations      = 1;
				});
		}

		// A conditional block around the declarations is not part of the file header: a using inside it would exist in
		// one configuration only.
		[Test]
		public async Task FirstUsingGoesAboveAConditionalBlock()
		{
			await VerifyAsync(
				"""
				#if DEBUG
				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TableHint("NOLOCK")|];
					}
				}
				#endif
				""",
				"""
				using LinqToDB.DataProvider.SqlServer;

				#if DEBUG
				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock();
					}
				}
				#endif
				""",
				SqlServerRestrictedKey,
				static test =>
				{
					test.TestState.Sources.Add(("/0/GlobalUsings.cs", "global using LinqToDB;"));
					test.FixedState.Sources.Add(("/0/GlobalUsings.cs", "global using LinqToDB;"));
					test.SolutionTransforms.Add(static (solution, projectId) =>
					{
						var options = (CSharpParseOptions)solution.GetProject(projectId)!.ParseOptions!;

						return solution.WithProjectParseOptions(projectId, options.WithPreprocessorSymbols("DEBUG"));
					});
				});
		}

		// A conditional block closed before the first declaration is part of the header; the one still open after it is not.
		[Test]
		public async Task ConditionalBlockClosedInTheHeaderStaysInIt()
		{
			await VerifyAsync(
				"""
				#if NET
				#define MODERN
				#endif

				#if DEBUG
				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TableHint("NOLOCK")|];
					}
				}
				#endif
				""",
				"""
				#if NET
				#define MODERN
				#endif

				using LinqToDB.DataProvider.SqlServer;

				#if DEBUG
				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock();
					}
				}
				#endif
				""",
				SqlServerRestrictedKey,
				static test =>
				{
					test.TestState.Sources.Add(("/0/GlobalUsings.cs", "global using LinqToDB;"));
					test.FixedState.Sources.Add(("/0/GlobalUsings.cs", "global using LinqToDB;"));
					test.SolutionTransforms.Add(static (solution, projectId) =>
					{
						var options = (CSharpParseOptions)solution.GetProject(projectId)!.ParseOptions!;

						return solution.WithProjectParseOptions(projectId, options.WithPreprocessorSymbols("DEBUG"));
					});
				});
		}

		// Usings grouped by their first namespace segment: the new directive joins the LinqToDB group, and the group
		// after it keeps its blank line.
		[Test]
		public async Task NewUsingJoinsItsOwnFirstSegmentGroup()
		{
			await VerifyAsync(
				"""
				using LinqToDB;
				using LinqToDB.Data;

				using Microsoft.Extensions.Logging;

				class Row { }

				class C
				{
					void M(ITable<Row> t, DataConnection db, Logger logger)
					{
						var r = t.[|TableHint("NOLOCK")|];
					}
				}

				namespace Microsoft.Extensions.Logging
				{
					class Logger { }
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.Data;
				using LinqToDB.DataProvider.SqlServer;

				using Microsoft.Extensions.Logging;

				class Row { }

				class C
				{
					void M(ITable<Row> t, DataConnection db, Logger logger)
					{
						var r = t.AsSqlServer().WithNoLock();
					}
				}

				namespace Microsoft.Extensions.Logging
				{
					class Logger { }
				}
				""",
				SqlServerRestrictedKey);
		}

		// The rewrite gives the chain the provider's type, so a later text hint binds the provider's own overload and is
		// emitted on that provider only; the title says so.
		[Test]
		public async Task RestrictingRewriteRestrictsTheTextHintsChainedAfterIt()
		{
			await VerifyAsync(
				"""
				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TableHint("NOLOCK")|].TableHint("INDEX(IX_PROBE)");
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock().TableHint("INDEX(IX_PROBE)");
					}
				}
				""",
				SqlServerRestrictedKey,
				static test =>
				{
					test.CodeActionVerifier = static (action, verifier) =>
						verifier.Equal("Use SQL Server typed hint WithNoLock() (applies to SQL Server only, as do text hints chained after it)", action.Title);
				});
		}

		// A conditional with no target type takes the common type of its branches; the provider's type has none with a
		// table, so the var local the conditional reads keeps the original type.
		[Test]
		public async Task VarLocalReadByAConditionalKeepsTheQueryType()
		{
			await VerifyAsync(
				"""
				using System.Linq;

				using LinqToDB;

				class Row { }

				class C
				{
					void M(IQueryable<Row> source, ITable<Row> t, bool f)
					{
						var q = source.[|QueryHint("RECOMPILE")|];
						var r = f ? q : t;
					}
				}
				""",
				"""
				using System.Linq;

				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(IQueryable<Row> source, ITable<Row> t, bool f)
					{
						IQueryable<Row> q = source.AsSqlServer().OptionRecompile();
						var r = f ? q : t;
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// The call is a branch itself: no local can keep the type, so no restricting rewrite is offered.
		[Test]
		public async Task ConditionalBranchWithNoTargetTypeGetsNoRestrictingRewrite()
		{
			const string source = """
				using System.Linq;

				using LinqToDB;

				class Row { }

				class C
				{
					void M(IQueryable<Row> source, ITable<Row> t, bool f)
					{
						var r = f ? source.[|QueryHint("RECOMPILE")|] : t;
					}
				}
				""";

			await VerifyAsync(source, source, SqlServerRestrictedKey);
		}

		// Positions that take the type of the value in them (the other side of `??` and the other switch arm give it no
		// target type, so they are a throw and null here), with a query hint, which nothing else holds back. The value is
		// then written again with the original type: after a rewrite that would not compile.
		[TestCase("var r = src.[|QueryHint(\"RECOMPILE\")|] ?? throw new System.InvalidOperationException(); r = src;")]
		[TestCase("var r = k switch { 0 => src.[|QueryHint(\"RECOMPILE\")|], _ => null }; r = src;")]
		[TestCase("var a = new[] { src.[|QueryHint(\"RECOMPILE\")|] }; a[0] = src;")]
		[TestCase("var o = new { Q = src.[|QueryHint(\"RECOMPILE\")|] }; o = new { Q = src };")]
		[TestCase("var p = (src.[|QueryHint(\"RECOMPILE\")|], 1); p.Item1 = src;")]
		[TestCase("var q = from a in src let h = src.[|QueryHint(\"RECOMPILE\")|] select h; q = src.Select(a => src);")]
		[TestCase("switch (src.[|QueryHint(\"RECOMPILE\")|]) { case var x: x = src; break; }")]
		[TestCase("var r = src.[|QueryHint(\"RECOMPILE\")|] switch { { } x => x }; r = src;")]
		[TestCase("var r = Run(() => { return src.[|QueryHint(\"RECOMPILE\")|]; }); r = src;")]
		[TestCase("var a = new[] { _ = src.[|QueryHint(\"RECOMPILE\")|] }; a[0] = src;")]
		public async Task QueryHintInATypeCapturingPositionGetsNoRestrictingRewrite(string statements)
		{
			var source = $$"""
				using System.Linq;

				using LinqToDB;

				class Row { }

				class C
				{
					void M(IQueryable<Row> src, int k)
					{
						{{statements}}
					}

					static T Run<T>(System.Func<T> f)
					{
						return f();
					}
				}
				""";

			await VerifyAsync(source, source, SqlServerRestrictedKey);
		}

		// A var local that is assigned again in a deconstruction, or that initializes another var local written later,
		// keeps the original query type.
		[TestCase("(q, var n) = (src, 1);")]
		[TestCase("var p = q; p = src;")]
		[TestCase("var p = q!; p = src;")]
		public async Task VarLocalWrittenInADeconstructionOrCopiedKeepsTheQueryType(string statements)
		{
			static string Source(string declaration, string statements)
			{
				return $$"""
					using System.Linq;

					using LinqToDB;{{(declaration.Contains("AsSqlServer") ? "\r\nusing LinqToDB.DataProvider.SqlServer;" : "")}}

					class Row { }

					class C
					{
						void M(IQueryable<Row> src)
						{
							{{declaration}}
							{{statements}}
						}
					}
					""";
			}

			await VerifyAsync(
				Source("var q = src.[|QueryHint(\"RECOMPILE\")|];", statements),
				Source("IQueryable<Row> q = src.AsSqlServer().OptionRecompile();", statements),
				SqlServerRestrictedKey);
		}

		// Fix-All rewrites a document's hints in one pass: the outer hint's receiver is the inner rewrite, which already has
		// the provider's type, so the chain gets one AsSqlServer(). Fixed one at a time, the second hint becomes an exact
		// rewrite (ChainedHintsFixedOneAfterAnotherShareOneAsCall).
		[TestCase("t.[|TableHint(\"NOLOCK\")|].[|TableHint(\"READPAST\")|]", "t.AsSqlServer().WithNoLock().[|TableHint(\"READPAST\")|]", "t.AsSqlServer().WithNoLock().WithReadPast()")]
		[TestCase("t\n\t\t\t.[|TableHint(\"NOLOCK\")|]\n\t\t\t.[|TableHint(\"READPAST\")|]", "t\n\t\t\t.AsSqlServer().WithNoLock()\n\t\t\t.[|TableHint(\"READPAST\")|]", "t\n\t\t\t.AsSqlServer().WithNoLock()\n\t\t\t.WithReadPast()")]
		public async Task FixAllOnChainedHintsSharesOneAsCall(string chain, string fixedOnce, string fixedAll)
		{
			static string Source(string expression, bool withUsing)
			{
				return (withUsing ? "using LinqToDB;\nusing LinqToDB.DataProvider.SqlServer;\n" : "using LinqToDB;\n")
					+ "\nclass Row { }\n\nclass C\n{\n\tvoid M(ITable<Row> t)\n\t{\n\t\tvar r = " + expression + ";\n\t}\n}\n";
			}

			await VerifyAsync(
				Source(chain, withUsing: false),
				Source(fixedOnce, withUsing: true),
				SqlServerRestrictedKey,
				test =>
				{
					// One restricting fix; the second hint then binds the provider's own overload (an exact rewrite).
					test.NumberOfIncrementalIterations = 1;
					test.FixedState.MarkupHandling     = MarkupMode.Allow;
					test.BatchFixedCode                = Source(fixedAll, withUsing: true);
					test.NumberOfFixAllIterations      = 1;
				});
		}

		// The chain initializes a var local that is written later: the local keeps the chain's original type.
		[Test]
		public async Task ChainedInitializerWrittenLaterKeepsTheTableType()
		{
			await VerifyAsync(
				"""
				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var q = t.[|TableHint("NOLOCK")|].TableHint("INDEX(IX_1)");
						q = t;
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						ITable<Row> q = t.AsSqlServer().WithNoLock().TableHint("INDEX(IX_1)");
						q = t;
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// A generic method infers its type argument from the call: no restricting rewrite. A chain that ends in another
		// type (ToList()) passes the same type either way, so the rewrite is offered there.
		[Test]
		public async Task GenericArgumentGetsNoRestrictingRewriteUnlessTheChainChangesType()
		{
			await VerifyAsync(
				"""
				using System.Collections.Generic;
				using System.Linq;

				using LinqToDB;

				class Row { }

				class C
				{
					void M(IQueryable<Row> src)
					{
						var a = Pick(src.[|QueryHint("RECOMPILE")|]);
						a = src;

						var b = Pick(src.[|QueryHint("RECOMPILE")|].ToList());
					}

					static T Pick<T>(T value)
					{
						return value;
					}
				}
				""",
				"""
				using System.Collections.Generic;
				using System.Linq;

				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(IQueryable<Row> src)
					{
						var a = Pick(src.[|QueryHint("RECOMPILE")|]);
						a = src;

						var b = Pick(src.AsSqlServer().OptionRecompile().ToList());
					}

					static T Pick<T>(T value)
					{
						return value;
					}
				}
				""",
				SqlServerRestrictedKey,
				static test =>
				{
					test.FixedState.MarkupHandling = MarkupMode.Allow;
				});
		}

		// A #define inside the conditional block that encloses the declarations must precede every using (CS1032), so the
		// using goes after it, inside the block.
		[Test]
		public async Task DefineInsideAnOpenConditionalBlockStaysAboveTheUsing()
		{
			await VerifyAsync(
				"""
				#if DEBUG
				#define MODERN
				class Row { }

				class C
				{
					void M(LinqToDB.ITable<Row> t)
					{
						var r = t.[|TableHint("NOLOCK")|];
					}
				}
				#endif
				""",
				"""
				#if DEBUG
				#define MODERN
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(LinqToDB.ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock();
					}
				}
				#endif
				""",
				SqlServerRestrictedKey,
				static test =>
				{
					DefineDebug(test);
					AddGlobalLinqToDBUsing(test);
				});
		}

		// Existing usings inside a conditional block: the new one goes after the block's #endif.
		[Test]
		public async Task NewUsingGoesAfterAConditionalBlockOfUsings()
		{
			await VerifyAsync(
				"""
				using System;
				#if DEBUG
				using LinqToDB;
				#endif

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TableHint("NOLOCK")|];
					}
				}
				""",
				"""
				using System;
				#if DEBUG
				using LinqToDB;
				#endif
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock();
					}
				}
				""",
				SqlServerRestrictedKey,
				DefineDebug);
		}

		// The sorted place is inside a conditional block in the middle of the usings: the new using goes in front of it.
		[Test]
		public async Task NewUsingStaysOutOfAConditionalBlockInTheMiddle()
		{
			await VerifyAsync(
				"""
				using System;
				#if DEBUG
				using LinqToDB;
				using LinqToDB.Linq;
				#endif
				using LinqToDB.Mapping;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TableHint("NOLOCK")|];
					}
				}
				""",
				"""
				using System;
				using LinqToDB.DataProvider.SqlServer;
				#if DEBUG
				using LinqToDB;
				using LinqToDB.Linq;
				#endif
				using LinqToDB.Mapping;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock();
					}
				}
				""",
				SqlServerRestrictedKey,
				DefineDebug);
		}

		// A comment right above the #if that encloses the declarations stays with the header, above the new using.
		[Test]
		public async Task CommentAboveAnOpenConditionalBlockStaysInTheHeader()
		{
			await VerifyAsync(
				"""
				// header
				#if NOPE
				class Other { }
				#else
				class Row { }

				class C
				{
					void M(LinqToDB.ITable<Row> t)
					{
						var r = t.[|TableHint("NOLOCK")|];
					}
				}
				#endif
				""",
				"""
				// header
				using LinqToDB.DataProvider.SqlServer;

				#if NOPE
				class Other { }
				#else
				class Row { }

				class C
				{
					void M(LinqToDB.ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock();
					}
				}
				#endif
				""",
				SqlServerRestrictedKey,
				AddGlobalLinqToDBUsing);
		}

		// The chain after `?.` initializes a var local written later: the local keeps the original type.
		[Test]
		public async Task ConditionalAccessVarLocalWrittenLaterKeepsTheQueryType()
		{
			await VerifyAsync(
				"""
				using System.Linq;

				using LinqToDB;

				class Row { public int Id; }

				class C
				{
					void M(IQueryable<Row> src)
					{
						var q = src?.Where(r => r.Id > 0).[|QueryHint("RECOMPILE")|];
						q = src;
					}
				}
				""",
				"""
				using System.Linq;

				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { public int Id; }

				class C
				{
					void M(IQueryable<Row> src)
					{
						IQueryable<Row> q = src?.Where(r => r.Id > 0).AsSqlServer().OptionRecompile();
						q = src;
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// The receiver of an extension method typed as a bare type parameter, and a value matched by `is var x`, take
		// the provider's type: no restricting rewrite.
		[Test]
		public async Task GenericReceiverAndVarPatternGetNoRestrictingRewrite()
		{
			const string source = """
				using System.Collections.Generic;
				using System.Linq;

				using LinqToDB;

				class Row { }

				static class Ext
				{
					public static List<T> Wrap<T>(this T value)
					{
						return new List<T> { value };
					}
				}

				class C
				{
					void M(IQueryable<Row> src)
					{
						var l = src.[|QueryHint("RECOMPILE")|].Wrap();
						l.Add(src);

						if (src.[|QueryHint("RECOMPILE")|] is var x)
							x = src;
					}
				}
				""";

			await VerifyAsync(source, source, SqlServerRestrictedKey);
		}

		// The receiver of a C# 14 extension block typed as a bare type parameter of the block takes the provider's type as
		// a classic extension method's does: no restricting rewrite for a method or a property, after `?.` or in the static
		// form. A block on IEnumerable<T> infers the element type, which the provider's type keeps: the rewrite is offered.
		[Test]
		public async Task GenericExtensionBlockReceiverGetsNoRestrictingRewrite()
		{
			await VerifyAsync(
				"""
				using System.Collections.Generic;
				using System.Linq;

				using LinqToDB;

				class Row { }

				static class Ext
				{
					extension<T>(T value)
					{
						public List<T> Box()
						{
							return new List<T> { value };
						}

						public List<T> Boxed => [value];
					}

					extension<T>(IEnumerable<T> value)
					{
						public List<T> Items()
						{
							return value.ToList();
						}
					}
				}

				class C
				{
					void M(IQueryable<Row> src)
					{
						var a = src.[|QueryHint("RECOMPILE")|].Box();
						a.Add(src);

						var b = src.[|QueryHint("RECOMPILE")|]?.Box();
						b?.Add(src);

						var d = src.[|QueryHint("RECOMPILE")|].Boxed;
						d.Add(src);

						var e = Ext.Box(src.[|QueryHint("RECOMPILE")|]);
						e.Add(src);

						var c = src.[|QueryHint("RECOMPILE")|].Items();
					}
				}
				""",
				"""
				using System.Collections.Generic;
				using System.Linq;

				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				static class Ext
				{
					extension<T>(T value)
					{
						public List<T> Box()
						{
							return new List<T> { value };
						}

						public List<T> Boxed => [value];
					}

					extension<T>(IEnumerable<T> value)
					{
						public List<T> Items()
						{
							return value.ToList();
						}
					}
				}

				class C
				{
					void M(IQueryable<Row> src)
					{
						var a = src.[|QueryHint("RECOMPILE")|].Box();
						a.Add(src);

						var b = src.[|QueryHint("RECOMPILE")|]?.Box();
						b?.Add(src);

						var d = src.[|QueryHint("RECOMPILE")|].Boxed;
						d.Add(src);

						var e = Ext.Box(src.[|QueryHint("RECOMPILE")|]);
						e.Add(src);

						var c = src.AsSqlServer().OptionRecompile().Items();
					}
				}
				""",
				SqlServerRestrictedKey,
				static test =>
				{
					test.FixedState.MarkupHandling = MarkupMode.Allow;
				});
		}

		// Join's inner sequence infers the element type from IEnumerable<T>, which the provider's type keeps: the rewrite is
		// offered. A table returned from SelectMany's collection selector goes on as a lambda's result, which the check does
		// not follow, so it gets no restricting rewrite.
		[Test]
		public async Task LinqOperatorArgumentsAreRewritten()
		{
			await VerifyAsync(
				"""
				using System.Collections.Generic;
				using System.Linq;

				using LinqToDB;

				class Row { public int Id; }

				class C
				{
					void M(IQueryable<Row> src, IEnumerable<Row> list, ITable<Row> t)
					{
						var j = src.Join(t.[|TableHint("NOLOCK")|], a => a.Id, b => b.Id, (a, b) => a);
						var s = list.SelectMany(a => t.[|TableHint("READPAST")|], (a, b) => b);
					}
				}
				""",
				"""
				using System.Collections.Generic;
				using System.Linq;

				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { public int Id; }

				class C
				{
					void M(IQueryable<Row> src, IEnumerable<Row> list, ITable<Row> t)
					{
						var j = src.Join(t.AsSqlServer().WithNoLock(), a => a.Id, b => b.Id, (a, b) => a);
						var s = list.SelectMany(a => t.[|TableHint("READPAST")|], (a, b) => b);
					}
				}
				""",
				SqlServerRestrictedKey,
				static test =>
				{
					test.NumberOfIncrementalIterations = 1;
					test.FixedState.MarkupHandling     = MarkupMode.Allow;
					test.NumberOfFixAllIterations      = 1;
				});
		}

		// A property pattern with a designation, a query's select clause and an async lambda's result capture the
		// value's own type like `var`: no restricting rewrite.
		[Test]
		public async Task PatternDesignationSelectClauseAndAsyncLambdaGetNoRestrictingRewrite()
		{
			const string source = """
				using System;
				using System.Linq;
				using System.Threading.Tasks;

				using LinqToDB;

				class Row { }

				class C
				{
					async Task M(IQueryable<Row> src)
					{
						if (src.[|QueryHint("RECOMPILE")|] is { } x)
							x = src;

						var q = from a in src select src.[|QueryHint("RECOMPILE")|];
						q = src.Select(a => src);

						var r = await RunAsync(async () => src.[|QueryHint("RECOMPILE")|]);
						r = src;
					}

					static async Task<T> RunAsync<T>(Func<Task<T>> f)
					{
						return await f();
					}
				}
				""";

			await VerifyAsync(source, source, SqlServerRestrictedKey);
		}

		// The file's first using is inside a conditional block and the new one sorts in front of it: the new using goes
		// below the #define that heads the file (CS1032 otherwise) and above the block.
		[Test]
		public async Task NewFirstUsingInFrontOfAConditionalBlockStaysBelowTheDefine()
		{
			await VerifyAsync(
				"""
				#define LOCAL
				#if LOCAL
				using System.Text;
				#endif
				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TablesInScopeHint("NOLOCK")|];
					}
				}
				""",
				"""
				#define LOCAL
				using System.Linq;
				#if LOCAL
				using System.Text;
				#endif
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsQueryable().AsSqlServer().WithNoLockInScope();
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// An `in` argument needs the parameter's exact type: the var local passed with `in` keeps the query type. (A table
		// passed so gets no restricting rewrite at all: the method it goes to may rename it.)
		[Test]
		public async Task VarLocalPassedWithInKeepsTheQueryType()
		{
			await VerifyAsync(
				"""
				using System.Linq;

				using LinqToDB;

				class Row { }

				class C
				{
					void M(IQueryable<Row> source)
					{
						var q = source.[|QueryHint("RECOMPILE")|];
						Use(in q);
					}

					static void Use(in IQueryable<Row> x)
					{
					}
				}
				""",
				"""
				using System.Linq;

				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(IQueryable<Row> source)
					{
						IQueryable<Row> q = source.AsSqlServer().OptionRecompile();
						Use(in q);
					}

					static void Use(in IQueryable<Row> x)
					{
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// A reference to the var local (`ref`, `__makeref`, a pointer, also of the local in parentheses or after `!`) is
		// typed by the local's type: the local keeps the query type. (A table so aliased gets no restricting rewrite at all.)
		[TestCase("ref var y = ref (q); y = source;")]
		[TestCase("var tr = __makeref(q); var r = __refvalue(tr, IQueryable<Row>);")]
		[TestCase("var tr = __makeref((q)); var r = __refvalue(tr, IQueryable<Row>);")]
		[TestCase("IQueryable<Row>* p = &q;")]
		[TestCase("IQueryable<Row>* p = &(q);")]
		[TestCase("ref var y = ref q!; y = source;")]
		[TestCase("var tr = __makeref(q!); var r = __refvalue(tr, IQueryable<Row>);")]
		[TestCase("F(ref q!); static void F(ref IQueryable<Row> x) { }")]
		[TestCase("G(out q!); static void G(out IQueryable<Row> x) { x = null!; }")]
		[TestCase("(q!, var n) = (source, 1);")]
		public async Task VarLocalWhoseReferenceIsTakenKeepsTheQueryType(string statements)
		{
			static string Source(string declaration, string statements)
			{
				return $$"""
					using System.Linq;

					using LinqToDB;{{(declaration.Contains("AsSqlServer") ? "\r\nusing LinqToDB.DataProvider.SqlServer;" : "")}}

					class Row { }

					class C
					{
						unsafe void M(IQueryable<Row> source)
						{
							{{declaration}}
							{{statements}}
						}
					}
					""";
			}

			await VerifyAsync(
				Source("var q = source.[|QueryHint(\"RECOMPILE\")|];", statements),
				Source("IQueryable<Row> q = source.AsSqlServer().OptionRecompile();", statements),
				SqlServerRestrictedKey,
				AllowUnsafe);
		}

		// The null-forgiving operator keeps the chain's type: the var local it initializes, written later, keeps the
		// table type (nullable, as a `var` local is in nullable code).
		[Test]
		public async Task NullForgivingChainVarLocalWrittenLaterKeepsTheTableType()
		{
			await VerifyAsync(
				"""
				#nullable enable

				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TableHint("NOLOCK")|]!;
						r = t;
					}
				}
				""",
				"""
				#nullable enable

				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						ITable<Row>? r = t.AsSqlServer().WithNoLock()!;
						r = t;
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// A hint called right after `?.` is rewritten in place.
		[Test]
		public async Task HintAfterConditionalAccessIsRewritten()
		{
			await VerifyAsync(
				"""
				using System.Linq;

				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t, IQueryable<Row> q)
					{
						var r = t?.[|TableHint("NOLOCK")|];
						var s = q?.[|QueryHint("RECOMPILE")|];
						var u = t?.[|TablesInScopeHint("NOLOCK")|];
					}
				}
				""",
				"""
				using System.Linq;

				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t, IQueryable<Row> q)
					{
						var r = t?.AsSqlServer().WithNoLock();
						var s = q?.AsSqlServer().OptionRecompile();
						var u = t?.AsQueryable().AsSqlServer().WithNoLockInScope();
					}
				}
				""",
				SqlServerRestrictedKey,
				static test =>
				{
					test.NumberOfIncrementalIterations = 3;
				});
		}

		// A comment inside the hint's argument list moves into the new call's argument list.
		[Test]
		public async Task CommentInTheArgumentListIsKept()
		{
			await VerifyAsync(
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().[|TableHint("NOLOCK" /* dirty reads are fine */)|];
						var s = t.AsSqlServer().[|TableHint("NOLOCK" // dirty reads are fine
							)|];
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock(/* dirty reads are fine */);
						var s = t.AsSqlServer().WithNoLock(// dirty reads are fine
							);
					}
				}
				""",
				SqlServerKey,
				static test =>
				{
					test.NumberOfIncrementalIterations = 2;
				});
		}

		// The static form: comments around the receiver argument and the hint move into the new call's argument list.
		[Test]
		public async Task CommentInTheStaticFormsArgumentListIsKept()
		{
			await VerifyAsync(
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = LinqExtensions.[|TableHint(t /* source */, "NOLOCK" /* dirty reads are fine */)|];
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock(/* source */ /* dirty reads are fine */);
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// In nullable code a `var` local is nullable: the written-out type keeps the `?`, so a later null assignment still
		// compiles.
		[Test]
		public async Task VarLocalWrittenOutInNullableCodeStaysNullable()
		{
			await VerifyAsync(
				"""
				#nullable enable

				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t, ITable<Row>? u)
					{
						var r = t.[|TableHint("NOLOCK")|];
						r = u;
					}
				}
				""",
				"""
				#nullable enable

				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t, ITable<Row>? u)
					{
						ITable<Row>? r = t.AsSqlServer().WithNoLock();
						r = u;
					}
				}
				""",
				SqlServerRestrictedKey,
				static test =>
				{
					test.CompilerDiagnostics = CompilerDiagnostics.Warnings;
				});
		}

		// The `?` is written only where annotations are on; elsewhere it would be CS8632, an error under
		// warnings-as-errors.
		[TestCase("enable",             "ITable<Row>?")]
		[TestCase("enable annotations", "ITable<Row>?")]
		[TestCase("enable warnings",    "ITable<Row>")]
		[TestCase("disable",            "ITable<Row>")]
		public async Task VarLocalWrittenOutFollowsTheNullableAnnotationContext(string context, string writtenType)
		{
			await VerifyAsync(
				$$"""
				#nullable disable

				using LinqToDB;

				class Row { }

				class C
				{
				#nullable {{context}}
					void M(ITable<Row> t)
					{
						var r = t.[|TableHint("NOLOCK")|];
						r = t;
					}
				}
				""",
				$$"""
				#nullable disable

				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
				#nullable {{context}}
					void M(ITable<Row> t)
					{
						{{writtenType}} r = t.AsSqlServer().WithNoLock();
						r = t;
					}
				}
				""",
				SqlServerRestrictedKey,
				static test =>
				{
					test.CompilerDiagnostics = CompilerDiagnostics.Warnings;
				});
		}

		// Where annotations are off (a `#nullable disable` region in a nullable file), no `?` is written, also not in type
		// arguments of a type read from code with annotations on.
		[Test]
		public async Task VarLocalWrittenOutWhereAnnotationsAreOffDropsTheTypeArgumentsQuestionMarks()
		{
			await VerifyAsync(
				"""
				#nullable enable

				using System.Linq;

				using LinqToDB;

				class Row { }

				class C
				{
					void M(IQueryable<string?>? q, ITable<Row> t, ITable<Row>? u)
					{
				#nullable disable
						var r = q.[|QueryHint("RECOMPILE")|];
						r = q;
						var s = t.[|TableHint("NOLOCK")|];
						s = u;
				#nullable restore
					}
				}
				""",
				"""
				#nullable enable

				using System.Linq;

				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(IQueryable<string?>? q, ITable<Row> t, ITable<Row>? u)
					{
				#nullable disable
						IQueryable<string> r = q.AsSqlServer().OptionRecompile();
						r = q;
						ITable<Row> s = t.AsSqlServer().WithNoLock();
						s = u;
				#nullable restore
					}
				}
				""",
				SqlServerRestrictedKey,
				static test =>
				{
					test.CompilerDiagnostics = CompilerDiagnostics.Warnings;
				});
		}

		// A conditional block inside the argument list holds code of another configuration, which a rewrite would drop:
		// no fix is offered.
		[Test]
		public async Task ConditionalBlockInTheArgumentListGetsNoFix()
		{
			const string source = """
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().[|TableHint(
				#if DEBUG
							"NOLOCK"
				#else
							"READPAST"
				#endif
							)|];
					}
				}
				""";

			await VerifyAsync(source, source, SqlServerKey, DefineDebug);
		}

		// A single-line comment above the hint, with `)` right after the hint: `)` goes on the next line, indented as the
		// hint's line, not to column 0. A `)` on its own line below comment lines keeps its own indentation only.
		[Test]
		public async Task CommentLineAboveTheHintKeepsTheCloseParenIndented()
		{
			await VerifyAsync(
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().[|TableHint(
							// dirty reads are fine
							"NOLOCK")|];
						var s = t.AsSqlServer().[|TableHint("NOLOCK"
							// dirty reads are fine
							)|];
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock(// dirty reads are fine
							);
						var s = t.AsSqlServer().WithNoLock(// dirty reads are fine
							);
					}
				}
				""",
				SqlServerKey,
				static test =>
				{
					test.NumberOfIncrementalIterations = 2;
				});
		}

		// The last argument starts on the call's own line: `)` below a single-line comment inside it is indented as that
		// line.
		[Test]
		public async Task CommentInsideAnArgumentOnTheCallsLineKeepsTheCloseParenIndented()
		{
			await VerifyAsync(
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				static class H
				{
					public const string NoLock = "NOLOCK";
				}

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().[|TableHint("NO" + // why
							"LOCK")|];
						var s = t.AsSqlServer().[|TableHint(H // why
							.NoLock)|];
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				static class H
				{
					public const string NoLock = "NOLOCK";
				}

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock(// why
						);
						var s = t.AsSqlServer().WithNoLock(// why
						);
					}
				}
				""",
				SqlServerKey,
				static test =>
				{
					test.NumberOfIncrementalIterations = 2;
				});
		}

		// A comment that follows a moved single-line comment starts the next line, indented like `)`.
		[Test]
		public async Task CommentAfterAMovedSingleLineCommentIsIndented()
		{
			await VerifyAsync(
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().[|TableHint(
							// a
							// b
							"NOLOCK")|];
						var s = t.AsSqlServer().[|TableHint("NOLOCK" // a
							/* b */)|];
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock(// a
							// b
							);
						var s = t.AsSqlServer().WithNoLock(// a
						/* b */);
					}
				}
				""",
				SqlServerKey,
				static test =>
				{
					test.NumberOfIncrementalIterations = 2;
				});
		}

		// The static form drops its qualifier (`LinqExtensions .`) along with the argument list: a comment inside it moves
		// into the new last call's argument list too.
		[Test]
		public async Task CommentInTheStaticFormsQualifierIsKept()
		{
			await VerifyAsync(
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = LinqExtensions
							// why
							.[|TableHint(t, "NOLOCK")|];
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock(// why
							);
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// A conditional block inside the static form's qualifier would be dropped with it, leaving its #else / #endif
		// orphaned: no fix.
		[Test]
		public async Task ConditionalBlockInTheStaticFormsQualifierGetsNoFix()
		{
			const string source = """
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = LinqExtensions.
				#if DEBUG
							[|TableHint(t, "NOLOCK")|]
				#else
							TableHint(t, "READPAST")
				#endif
							;
					}
				}
				""";

			await VerifyAsync(source, source, SqlServerRestrictedKey, DefineDebug);
		}

		// The static form's receiver argument in parentheses stays as written, as the extension form's does.
		[Test]
		public async Task StaticFormWithAParenthesizedReceiver()
		{
			await VerifyAsync(
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = LinqExtensions.[|TableHint((t), "NOLOCK")|];
						var s = LinqExtensions.[|TableHint((t /* inner */), "NOLOCK")|];
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = (t).AsSqlServer().WithNoLock();
						var s = (t /* inner */).AsSqlServer().WithNoLock();
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// Usings inside a namespace (and none at the top of the file): the new one joins them, sorted and indented.
		[Test]
		public async Task NewUsingJoinsTheUsingsInsideABlockNamespace()
		{
			await VerifyAsync(
				"""
				namespace App
				{
					using LinqToDB;
					using LinqToDB.Mapping;

					[Table]
					class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.[|TableHint("NOLOCK")|];
						}
					}
				}
				""",
				"""
				namespace App
				{
					using LinqToDB;
					using LinqToDB.DataProvider.SqlServer;
					using LinqToDB.Mapping;

					[Table]
					class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.AsSqlServer().WithNoLock();
						}
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		[Test]
		public async Task NewUsingJoinsTheUsingsInsideAFileScopedNamespace()
		{
			await VerifyAsync(
				"""
				namespace App;

				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TableHint("NOLOCK")|];
					}
				}
				""",
				"""
				namespace App;

				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock();
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// The new using goes after the last one inside the namespace, indented like the others.
		[Test]
		public async Task NewUsingAfterTheLastUsingInsideABlockNamespaceIsIndented()
		{
			await VerifyAsync(
				"""
				namespace App
				{
					using LinqToDB;

					class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.[|TablesInScopeHint("NOLOCK")|];
						}
					}
				}
				""",
				"""
				namespace App
				{
					using System.Linq;
					using LinqToDB;
					using LinqToDB.DataProvider.SqlServer;

					class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.AsQueryable().AsSqlServer().WithNoLockInScope();
						}
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// Fix-All over calls in two namespaces with their own usings: each namespace gets the using once.
		[Test]
		public async Task FixAllAddsTheUsingToEachNamespace()
		{
			await VerifyAsync(
				"""
				namespace A
				{
					using LinqToDB;

					class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.[|TableHint("NOLOCK")|];
							var s = t.[|TableHint("NOLOCK")|];
						}
					}
				}

				namespace B
				{
					using LinqToDB;

					class D
					{
						void M(ITable<A.Row> t)
						{
							var r = t.[|TableHint("NOLOCK")|];
						}
					}
				}
				""",
				"""
				namespace A
				{
					using LinqToDB;
					using LinqToDB.DataProvider.SqlServer;

					class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.AsSqlServer().WithNoLock();
							var s = t.AsSqlServer().WithNoLock();
						}
					}
				}

				namespace B
				{
					using LinqToDB;
					using LinqToDB.DataProvider.SqlServer;

					class D
					{
						void M(ITable<A.Row> t)
						{
							var r = t.AsSqlServer().WithNoLock();
						}
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// Inside namespace App a namespace or type App.LinqToDB hides the global LinqToDB, so a using placed there would
		// name App.LinqToDB.DataProvider…: the new using goes to the top of the file instead.
		[TestCase("namespace App.LinqToDB { class Marker { } }")]
		[TestCase("namespace App { class LinqToDB { } }")]
		public async Task NewUsingWhoseNameIsHiddenInsideTheNamespaceGoesToTheTop(string hiding)
		{
			await VerifyAsync(
				$$"""
				namespace App
				{
					using global::LinqToDB;

					class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.[|TableHint("NOLOCK")|];
						}
					}
				}

				{{hiding}}
				""",
				$$"""
				using LinqToDB.DataProvider.SqlServer;

				namespace App
				{
					using global::LinqToDB;

					class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.AsSqlServer().WithNoLock();
						}
					}
				}

				{{hiding}}
				""",
				SqlServerRestrictedKey);
		}

		// Fix-All over calls in a namespace and in one nested in it, both with usings: the outer namespace's using covers
		// the inner one, which gets none.
		[Test]
		public async Task FixAllAddsNoUsingToANamespaceInsideOneThatGetsIt()
		{
			// One fix at a time cannot know about the next one: fixing the inner call first gives the inner namespace its
			// own using.
			const string batchFixed = """
				namespace Outer
				{
					using LinqToDB;
					using LinqToDB.DataProvider.SqlServer;

					public class Row { }

					namespace Inner
					{
						using System;

						class C
						{
							void M(ITable<Row> t)
							{
								var r = t.AsSqlServer().WithNoLock();
							}
						}
					}

					class D
					{
						void M(ITable<Row> t)
						{
							var r = t.AsSqlServer().WithNoLock();
						}
					}
				}
				""";

			await VerifyAsync(
				"""
				namespace Outer
				{
					using LinqToDB;

					public class Row { }

					namespace Inner
					{
						using System;

						class C
						{
							void M(ITable<Row> t)
							{
								var r = t.[|TableHint("NOLOCK")|];
							}
						}
					}

					class D
					{
						void M(ITable<Row> t)
						{
							var r = t.[|TableHint("NOLOCK")|];
						}
					}
				}
				""",
				"""
				namespace Outer
				{
					using LinqToDB;
					using LinqToDB.DataProvider.SqlServer;

					public class Row { }

					namespace Inner
					{
						using System;
						using LinqToDB.DataProvider.SqlServer;

						class C
						{
							void M(ITable<Row> t)
							{
								var r = t.AsSqlServer().WithNoLock();
							}
						}
					}

					class D
					{
						void M(ITable<Row> t)
						{
							var r = t.AsSqlServer().WithNoLock();
						}
					}
				}
				""",
				SqlServerRestrictedKey,
				static test =>
				{
					test.BatchFixedCode = batchFixed;
				});
		}

		// Fix-All over a call in a namespace with usings and one in a namespace without: the using at the top of the file,
		// which the second call needs, covers the first namespace too.
		[Test]
		public async Task FixAllAddsNoUsingToANamespaceWhenTheTopOfTheFileGetsIt()
		{
			// One fix at a time cannot know about the next one: fixing the call in A first gives A its own using.
			const string batchFixed = """
				using LinqToDB.DataProvider.SqlServer;

				namespace A
				{
					using LinqToDB;

					public class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.AsSqlServer().WithNoLock();
						}
					}
				}

				namespace B
				{
					class D
					{
						void M(LinqToDB.ITable<A.Row> t)
						{
							var r = t.AsSqlServer().WithNoLock();
						}
					}
				}
				""";

			await VerifyAsync(
				"""
				namespace A
				{
					using LinqToDB;

					public class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.[|TableHint("NOLOCK")|];
						}
					}
				}

				namespace B
				{
					class D
					{
						void M(LinqToDB.ITable<A.Row> t)
						{
							var r = LinqToDB.LinqExtensions.[|TableHint(t, "NOLOCK")|];
						}
					}
				}
				""",
				"""
				using LinqToDB.DataProvider.SqlServer;

				namespace A
				{
					using LinqToDB;
					using LinqToDB.DataProvider.SqlServer;

					public class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.AsSqlServer().WithNoLock();
						}
					}
				}

				namespace B
				{
					class D
					{
						void M(LinqToDB.ITable<A.Row> t)
						{
							var r = t.AsSqlServer().WithNoLock();
						}
					}
				}
				""",
				SqlServerRestrictedKey,
				static test =>
				{
					test.BatchFixedCode = batchFixed;
				});
		}

		// Global usings at the top of the file do not count: the ordinary ones are inside the namespace, so the new one
		// goes there.
		[Test]
		public async Task NewUsingJoinsTheNamespacesUsingsBelowGlobalUsings()
		{
			await VerifyAsync(
				"""
				global using System.Collections.Generic;

				namespace App
				{
					using LinqToDB;

					class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.[|TableHint("NOLOCK")|];
						}
					}
				}
				""",
				"""
				global using System.Collections.Generic;

				namespace App
				{
					using LinqToDB;
					using LinqToDB.DataProvider.SqlServer;

					class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.AsSqlServer().WithNoLock();
						}
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// Usings on one line with the code: the new one joins them on that line.
		[Test]
		public async Task NewUsingJoinsUsingsOnOneLineWithTheCode()
		{
			await VerifyAsync(
				"""
				namespace App { using LinqToDB; class Row { } class C { void M(ITable<Row> t) { var r = t.[|TableHint("NOLOCK")|]; } } }
				""",
				"""
				namespace App { using LinqToDB; using LinqToDB.DataProvider.SqlServer; class Row { } class C { void M(ITable<Row> t) { var r = t.AsSqlServer().WithNoLock(); } } }
				""",
				SqlServerRestrictedKey);
		}

		// A hint call in parentheses as the static form's receiver: both calls are fixed.
		[Test]
		public async Task HintCallInParenthesesAsTheStaticFormsReceiverIsFixed()
		{
			await VerifyAsync(
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = LinqExtensions.[|TableHint((t.[|TableHint("NOLOCK")|]), "READPAST")|];
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = (t.AsSqlServer().WithNoLock()).AsSqlServer().WithReadPast();
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// A null-forgiving receiver needs no parentheses in front of the new call.
		[Test]
		public async Task StaticFormWithANullForgivingReceiver()
		{
			await VerifyAsync(
				"""
				#nullable enable
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row>? t)
					{
						var r = LinqExtensions.[|TableHint(t!, "NOLOCK")|];
					}
				}
				""",
				"""
				#nullable enable
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row>? t)
					{
						var r = t!.AsSqlServer().WithNoLock();
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// `!` does not end a `?.` chain: without the parentheses the new calls would run only when `h` is not null.
		[Test]
		public async Task StaticFormWithANullForgivingConditionalAccessReceiverKeepsTheParentheses()
		{
			await VerifyAsync(
				"""
				#nullable enable
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class H
				{
					public ITable<Row>? T;
				}

				class C
				{
					void M(H? h)
					{
						var r = LinqExtensions.[|TableHint(h?.T!, "NOLOCK")|];
					}
				}
				""",
				"""
				#nullable enable
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class H
				{
					public ITable<Row>? T;
				}

				class C
				{
					void M(H? h)
					{
						var r = (h?.T!).AsSqlServer().WithNoLock();
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// The last using has code after it on its line: the new one goes between them, with single spaces.
		[Test]
		public async Task NewUsingAfterAUsingWithCodeOnItsLine()
		{
			await VerifyAsync(
				"""
				namespace App
				{
					using LinqToDB; class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.[|TableHint("NOLOCK")|];
						}
					}
				}
				""",
				"""
				namespace App
				{
					using LinqToDB; using LinqToDB.DataProvider.SqlServer; class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.AsSqlServer().WithNoLock();
						}
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// The new using goes between two usings on one line: the one after it stays on that line, with no indentation.
		[Test]
		public async Task NewUsingBetweenUsingsOnOneLineInANamespace()
		{
			await VerifyAsync(
				"""
				namespace App
				{
					using LinqToDB; using LinqToDB.Mapping;

					class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.[|TableHint("NOLOCK")|];
						}
					}
				}
				""",
				"""
				namespace App
				{
					using LinqToDB; using LinqToDB.DataProvider.SqlServer; using LinqToDB.Mapping;

					class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.AsSqlServer().WithNoLock();
						}
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// The sorted place is between two usings on one line inside a conditional block: the new using goes on its own line
		// in front of the block, not onto the #if line.
		[Test]
		public async Task NewUsingInFrontOfAConditionalBlockOfUsingsOnOneLine()
		{
			await VerifyAsync(
				"""
				#if DEBUG
				using LinqToDB; using LinqToDB.Mapping;
				#endif

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TableHint("NOLOCK")|];
					}
				}
				""",
				"""
				using LinqToDB.DataProvider.SqlServer;
				#if DEBUG
				using LinqToDB; using LinqToDB.Mapping;
				#endif

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock();
					}
				}
				""",
				SqlServerRestrictedKey,
				DefineDebug);
		}

		[Test]
		public async Task NewUsingAfterAUsingInFrontOfAConditionalBlockOfUsingsOnOneLine()
		{
			await VerifyAsync(
				"""
				using LinqToDB;
				#if DEBUG
				using LinqToDB.Async; using LinqToDB.Mapping;
				#endif

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TableHint("NOLOCK")|];
					}
				}
				""",
				"""
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;
				#if DEBUG
				using LinqToDB.Async; using LinqToDB.Mapping;
				#endif

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock();
					}
				}
				""",
				SqlServerRestrictedKey,
				DefineDebug);
		}

		// A comment before the first using of the file is not an indentation: the new using starts at the line start.
		[Test]
		public async Task NewUsingInTheCompilationUnitGetsNoIndentationFromAHeaderComment()
		{
			await VerifyAsync(
				"""
				/* header */ using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TableHint("NOLOCK")|];
					}
				}
				""",
				"""
				/* header */ using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock();
					}
				}
				""",
				SqlServerRestrictedKey);
		}

		// An indented using inside a conditional block of the file does not indent the new using.
		[Test]
		public async Task NewUsingInTheCompilationUnitGetsNoIndentationFromAConditionalUsing()
		{
			await VerifyAsync(
				"""
				#if DEBUG
					using System.Text;
				#endif
				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TableHint("NOLOCK")|];
					}
				}
				""",
				"""
				#if DEBUG
					using System.Text;
				#endif
				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock();
					}
				}
				""",
				SqlServerRestrictedKey,
				DefineDebug);
		}

		// The first using of a namespace sits in an indented conditional block: the new one is indented like its neighbour.
		[Test]
		public async Task NewUsingInANamespaceTakesTheIndentationOfItsNeighbourInAConditionalBlock()
		{
			await VerifyAsync(
				"""
				namespace App
				{
				#if DEBUG
					using System.Text;
				#endif
					using LinqToDB;

					class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.[|TableHint("NOLOCK")|];
						}
					}
				}
				""",
				"""
				namespace App
				{
				#if DEBUG
					using System.Text;
				#endif
					using LinqToDB;
					using LinqToDB.DataProvider.SqlServer;

					class Row { }

					class C
					{
						void M(ITable<Row> t)
						{
							var r = t.AsSqlServer().WithNoLock();
						}
					}
				}
				""",
				SqlServerRestrictedKey,
				DefineDebug);
		}

		// Only the last using has code after it on its line: a new using in front of it still ends with a line break.
		[Test]
		public async Task NewUsingBeforeAUsingWithCodeOnItsLineEndsTheLine()
		{
			await VerifyAsync(
				"""
				namespace App
				{
					using LinqToDB;
					using LinqToDB.Mapping; class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.[|TableHint("NOLOCK")|];
					}
				}
				}
				""",
				"""
				namespace App
				{
					using LinqToDB;
					using LinqToDB.DataProvider.SqlServer;
					using LinqToDB.Mapping; class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						var r = t.AsSqlServer().WithNoLock();
					}
				}
				}
				""",
				SqlServerRestrictedKey);
		}

		// TableID, TableName and the like cast the table to ITableMutable<T>, which the provider's table type does not
		// implement: t.AsSqlServer().WithNoLock().TableName("Pa2") throws InvalidCastException at run time.
		// The rewrite is offered only where every use of the hinted table is one the fix knows cannot rename it, so a use it
		// cannot classify (an array element, a tuple, a ref, a pattern, code outside linq2db that gets a table) holds it back.
		[TestCase("var r = t.[|TableHint(\"NOLOCK\")|].TableID(\"Pr\");")]
		[TestCase("var r = t.[|TableHint(\"NOLOCK\")|].TableName(\"Pa2\");")]
		[TestCase("var r = t.[|TableHint(\"NOLOCK\")|].SchemaName(\"dbo\");")]
		[TestCase("var r = t.[|TableHint(\"NOLOCK\")|].DatabaseName(\"Db\");")]
		[TestCase("var r = t.[|TableHint(\"NOLOCK\")|].ServerName(\"Srv\");")]
		[TestCase("var r = t.[|TableHint(\"NOLOCK\")|].TableOptions(TableOptions.None);")]
		[TestCase("var r = t.[|TableHint(\"NOLOCK\")|].IsTemporary();")]
		[TestCase("var r = t.[|With(\"NOLOCK\")|].TableName(\"Pa2\").Where(x => x != null);")]
		[TestCase("var r = t.[|TableHint(\"NOLOCK\")|]?.TableName(\"Pa2\");")]
		[TestCase("var r = (t.[|TableHint(\"NOLOCK\")|]).TableName(\"Pa2\");")]
		[TestCase("var r = LinqExtensions.TableName(t.[|TableHint(\"NOLOCK\")|], \"Pa2\");")]
		[TestCase("var q = t.[|TableHint(\"NOLOCK\")|]; var r = q.TableName(\"Pa2\");")]
		[TestCase("ITable<Row> q = t.[|TableHint(\"NOLOCK\")|]; var r = q.TableName(\"Pa2\");")]
		[TestCase("ITable<Row> q = t; q = t.[|TableHint(\"NOLOCK\")|]; var r = q.TableName(\"Pa2\");")]
		[TestCase("var q = t.[|TableHint(\"NOLOCK\")|]; var p = q; var r = p.TableName(\"Pa2\");")]
		[TestCase("var q = (ITable<Row>)t.[|TableHint(\"NOLOCK\")|]; var r = q.TableName(\"Pa2\");")]
		[TestCase("var r = ((ITable<Row>)t.[|TableHint(\"NOLOCK\")|]).TableName(\"Pa2\");")]
		[TestCase("var q = t.[|TableHint(\"NOLOCK\")|] as ITable<Row>; var r = q!.TableName(\"Pa2\");")]
		[TestCase("ITable<Row> q = null!; q ??= t.[|TableHint(\"NOLOCK\")|]; var r = q.TableName(\"Pa2\");")]
		[TestCase("if (t.[|TableHint(\"NOLOCK\")|] is ITable<Row> q) { var r = q.TableName(\"Pa2\"); }")]
		[TestCase("if (t.[|TableHint(\"NOLOCK\")|] is ITable<Row> q and not null) { var r = q.TableName(\"Pa2\"); }")]
		[TestCase("switch (t.[|TableHint(\"NOLOCK\")|]) { case ITable<Row> q: var r = q.TableName(\"Pa2\"); break; }")]
		[TestCase("var r = t.[|TableHint(\"NOLOCK\")|] switch { ITable<Row> q => q.TableName(\"Pa2\"), _ => t };")]
		[TestCase("ITable<Row>[] a = { t.[|TableHint(\"NOLOCK\")|] }; var r = a[0].TableName(\"Pa2\");")]
		[TestCase("ITable<Row>[] a = [t.[|TableHint(\"NOLOCK\")|]]; var r = a[0].TableName(\"Pa2\");")]
		[TestCase("var a = new ITable<Row>[] { t, t.[|TableHint(\"NOLOCK\")|] }; var r = a[1].TableName(\"Pa2\");")]
		[TestCase("var a = new System.Collections.Generic.List<ITable<Row>> { t.[|TableHint(\"NOLOCK\")|] }; var r = a[0].TableName(\"Pa2\");")]
		[TestCase("t = t.[|TableHint(\"NOLOCK\")|]; var r = t.TableName(\"Pa2\");")]
		[TestCase("if (t != null) t = t.[|TableHint(\"NOLOCK\")|]; var r = t.TableName(\"Pa2\");")]
		[TestCase("t ??= t.[|TableHint(\"NOLOCK\")|]; var r = t.TableName(\"Pa2\");")]
		[TestCase("System.Func<ITable<Row>, ITable<Row>> f = p => { p = p.[|TableHint(\"NOLOCK\")|]; return p.TableName(\"Pa2\"); };")]
		[TestCase("var f = t != null; var q = t.[|TableHint(\"NOLOCK\")|]; var r = (f ? q : t).TableName(\"Pa2\");")]
		[TestCase("var f = t != null; var q = t.[|TableHint(\"NOLOCK\")|]; var r = (f ? t : q).TableName(\"Pa2\");")]
		[TestCase("var q = t.[|TableHint(\"NOLOCK\")|]; var r = (q ?? t).TableName(\"Pa2\");")]
		[TestCase("ITable<Row>? n = null; var q = t.[|TableHint(\"NOLOCK\")|]; var r = (n ?? q).TableName(\"Pa2\");")]
		[TestCase("var k = 0; var q = t.[|TableHint(\"NOLOCK\")|]; var r = (k switch { 0 => q, _ => t }).TableName(\"Pa2\");")]
		[TestCase("if (t.[|TableHint(\"NOLOCK\")|] is not ITable<Row> q) return; var r = q.TableName(\"Pa2\");")]
		[TestCase("var a = new ITable<Row>[1]; a[0] = t.[|TableHint(\"NOLOCK\")|]; var r = a[0].TableName(\"Pa2\");")]
		[TestCase("foreach (var q in new ITable<Row>[] { t.[|TableHint(\"NOLOCK\")|] }) { var r = q.TableName(\"Pa2\"); }")]
		[TestCase("ITable<Row>[] a = { t.[|TableHint(\"NOLOCK\")|] }; foreach (var q in a) { var r = q.TableName(\"Pa2\"); }")]
		[TestCase("ITable<Row>? q = t.[|TableHint(\"NOLOCK\")|]; var r = q?.TableName(\"Pa2\").ToList();")]
		[TestCase("var q = t.[|TableHint(\"NOLOCK\")|]; var r = q?.TableName(\"Pa2\").Where(x => x != null);")]
		[TestCase("var r = t.[|TableHint(\"NOLOCK\")|]?.[|TableHint(\"READPAST\")|].TableName(\"Pa2\");")]
		[TestCase("var q = t.[|TableHint(\"NOLOCK\")|]; var r = q?.[|TableHint(\"READPAST\")|].TableName(\"Pa2\");")]
		[TestCase("ITable<Row>[] a = { t.[|TableHint(\"NOLOCK\")|] }; var r = a?[0].TableName(\"Pa2\");")]
		[TestCase("for (var i = 0; i < 2; i++) { t = t.TableName(\"Pa2\"); t = t.[|TableHint(\"NOLOCK\")|]; }")]
		[TestCase("var q = t; while (q != null) { q = q.TableName(\"Pa2\"); q = q.[|TableHint(\"NOLOCK\")|]; }")]
		[TestCase("System.Func<ITable<Row>> f = () => t.TableName(\"Pa2\"); t = t.[|TableHint(\"NOLOCK\")|]; f();")]
		[TestCase("t = t.TableName(\"Pa2\"); F(); return; void F() { t = t.[|TableHint(\"NOLOCK\")|]; }")]
		[TestCase("var i = 0; again: t = t.TableName(\"Pa2\"); t = t.[|TableHint(\"NOLOCK\")|]; if (i++ < 1) goto again;")]
		[TestCase("ITable<Row>? q = t.[|TableHint(\"NOLOCK\")|]; var r = q?.LoadWithAsTable(x => x)?.TableName(\"Pa2\").ToList();")]
		[TestCase("var r = t.[|TableHint(\"NOLOCK\")|].LoadWithAsTable(x => x).TableName(\"Pa2\");")]
		[TestCase("foreach (var n in new[] { \"A\", \"B\" }) { t = t.TableName(n); t = t.[|TableHint(\"NOLOCK\")|]; }")]
		[TestCase("foreach (var (n, f) in new[] { (\"A\", true) }) { t = t.TableName(n); if (f) t = t.[|TableHint(\"NOLOCK\")|]; }")]
		[TestCase("var i = 0; do { t = t.TableName(\"Pa2\"); t = t.[|TableHint(\"NOLOCK\")|]; } while (i++ < 1);")]
		[TestCase("var r = from x in t from y in t.TableName(\"Pa2\") select x; t = t.[|TableHint(\"NOLOCK\")|];")]
		[TestCase("var q = t.[|TableHint(\"NOLOCK\")|]; ITable<Row> x = q; var r = x.TableName(\"Pa2\"); x = q;")]
		[TestCase("var q = t.[|TableHint(\"NOLOCK\")|]; var p = q; ITable<Row> x = t; F(); x = x.TableName(\"Pa2\"); x = q; void F() { x = p; }")]
		[TestCase("var a = new ITable<Row>[1]; var b = a; a[0] = t.[|TableHint(\"NOLOCK\")|]; var r = b[0].TableName(\"Pa2\");")]
		[TestCase("ITable<Row>[] a = { t.[|TableHint(\"NOLOCK\")|] }; var q = a?[0]; var r = q!.TableName(\"Pa2\");")]
		[TestCase("var a = new ITable<Row>[1][]; a[0] = new ITable<Row>[1]; a[0][0] = t.[|TableHint(\"NOLOCK\")|]; var r = a[0][0].TableName(\"Pa2\");")]
		[TestCase("ITable<Row>[] a = { t.[|TableHint(\"NOLOCK\")|] }; if (a is [var q]) { var r = q.TableName(\"Pa2\"); }")]
		[TestCase("ITable<Row> q; var r = (q = t.[|TableHint(\"NOLOCK\")|]).TableName(\"Pa2\");")]
		[TestCase("var r = (_ = t.[|TableHint(\"NOLOCK\")|]).TableName(\"Pa2\");")]
		[TestCase("ref var y = ref t; t = t.[|TableHint(\"NOLOCK\")|]; var r = y.TableName(\"Pa2\");")]
		[TestCase("ref var y = ref (t); t = t.[|TableHint(\"NOLOCK\")|]; var r = y.TableName(\"Pa2\");")]
		[TestCase("var f = t != null; ref var y = ref f ? ref ((t)) : ref (t); t = t.[|TableHint(\"NOLOCK\")|]; var r = y.TableName(\"Pa2\");")]
		[TestCase("ref var y = ref t!; t = t.[|TableHint(\"NOLOCK\")|]; var r = y.TableName(\"Pa2\");")]
		[TestCase("ref var y = ref (t!); t = t.[|TableHint(\"NOLOCK\")|]; var r = y.TableName(\"Pa2\");")]
		[TestCase("F(in t, (t = t.[|TableHint(\"NOLOCK\")|]).Count()); static void F(in ITable<Row> q, int n) { var r = q.TableName(\"Pa2\"); }")]
		// A `when` clause runs before a `default:` section above it, an exception filter before an inner `finally` above it.
		[TestCase("switch (1) { default: t = t.TableName(\"Pa2\"); break; case 1 when (t = t.[|TableHint(\"NOLOCK\")|]).ToString() == \"\": break; }")]
		[TestCase("try { try { throw new System.Exception(); } finally { t = t.TableName(\"Pa2\"); } } catch when ((t = t.[|TableHint(\"NOLOCK\")|]).ToString() != \"\") { }")]
		[TestCase("System.Func<ITable<Row>, int> f = x => 0; var n = f(t.[|TableHint(\"NOLOCK\")|]);")]
		[TestCase("System.Func<ITable<Row>> f = () => t.[|TableHint(\"NOLOCK\")|];")]
		[TestCase("var n = LinqToDB.Data.LegacyMergeExtensions.Merge(t.[|TableHint(\"NOLOCK\")|], t, x => true, \"Pa2\");")]
		[TestCase("object o = t.[|TableHint(\"NOLOCK\")|]; var r = ((ITable<Row>)o).TableName(\"Pa2\");")]
		[TestCase("object o = t.[|TableHint(\"NOLOCK\")|]; if (o is ITable<Row> q) { var r = q.TableName(\"Pa2\"); }")]
		[TestCase("var m = (LinqToDB.Internal.Linq.ITableMutable<Row>)(object)t.[|TableHint(\"NOLOCK\")|];")]
		[TestCase("ITable<Row>? q = t?.[|TableHint(\"NOLOCK\")|]; var r = q!.TableName(\"Pa2\");")]
		[TestCase("var q = LinqToDB.DataProvider.SqlServer.SqlServerSpecificExtensions.AsSqlServer(t.[|TableHint(\"NOLOCK\")|]); var r = q.TableName(\"Pa2\");")]
		[TestCase("ref var y = ref t; y = t.[|TableHint(\"NOLOCK\")|]; var r = t.TableName(\"Pa2\");")]
		[TestCase("dynamic d = t.[|TableHint(\"NOLOCK\")|]; var r = LinqExtensions.TableName(d, \"Pa2\");")]
		// Under a type without the rename helpers the value still counts wherever it goes on: an element, a tuple, `?:`,
		// `??`, a lambda or local function, `yield`, a call that may return it (AsQueryable(), Sql.AsNotNull()), `__makeref`.
		[TestCase("IQueryable<Row>[] a = { t.[|TableHint(\"NOLOCK\")|] }; var r = ((ITable<Row>)a[0]).TableName(\"Pa2\");")]
		[TestCase("IQueryable<Row>[] a = { t.[|TableHint(\"NOLOCK\")|] }; if (a[0] is ITable<Row> x) { var r = x.TableName(\"Pa2\"); }")]
		[TestCase("object[] a = [t.[|TableHint(\"NOLOCK\")|]]; var r = ((ITable<Row>)a[0]).TableName(\"Pa2\");")]
		[TestCase("var l = new System.Collections.Generic.List<object>(); l.Add(t.[|TableHint(\"NOLOCK\")|]); var r = ((ITable<Row>)l[0]).TableName(\"Pa2\");")]
		[TestCase("var d = new System.Collections.Generic.Dictionary<int, object> { { 1, t.[|TableHint(\"NOLOCK\")|] } }; var r = ((ITable<Row>)d[1]).TableName(\"Pa2\");")]
		[TestCase("System.Func<object> f = () => t.[|TableHint(\"NOLOCK\")|]; var r = ((ITable<Row>)f()).TableName(\"Pa2\");")]
		[TestCase("var r = F(t.[|TableHint(\"NOLOCK\")|]); ITable<Row> F(IQueryable<Row> q) { return ((ITable<Row>)q).TableName(\"Pa2\"); }")]
		[TestCase("System.Func<IQueryable<Row>, ITable<Row>> f = q => ((ITable<Row>)q).TableName(\"Pa2\"); var r = f(t.[|TableHint(\"NOLOCK\")|]);")]
		[TestCase("var r = ((ITable<Row>)G().First()).TableName(\"Pa2\"); System.Collections.Generic.IEnumerable<object> G() { yield return t.[|TableHint(\"NOLOCK\")|]; }")]
		[TestCase("IQueryable<Row> q = t.[|TableHint(\"NOLOCK\")|]; var b = new[] { q }; var r = ((ITable<Row>)b[0]).TableName(\"Pa2\");")]
		[TestCase("IQueryable<Row> q = t.[|TableHint(\"NOLOCK\")|]; var b = (q, 1); var r = ((ITable<Row>)b.q).TableName(\"Pa2\");")]
		[TestCase("IQueryable<Row> q = t.[|TableHint(\"NOLOCK\")|]; System.Collections.Generic.List<IQueryable<Row>> l = [q]; var r = ((ITable<Row>)l[0]).TableName(\"Pa2\");")]
		[TestCase("IQueryable<Row> q = t.[|TableHint(\"NOLOCK\")|]; var f = q != null; var r = ((ITable<Row>)(f ? q : t)).TableName(\"Pa2\");")]
		[TestCase("IQueryable<Row> q = t.[|TableHint(\"NOLOCK\")|]; var r = ((ITable<Row>)(q ?? t)).TableName(\"Pa2\");")]
		[TestCase("IQueryable<Row> q = t.[|TableHint(\"NOLOCK\")|]; var r = ((ITable<Row>)q.AsQueryable()).TableName(\"Pa2\");")]
		[TestCase("System.Collections.Generic.IEnumerable<Row> q = t.[|TableHint(\"NOLOCK\")|]; var r = ((ITable<Row>)q.AsEnumerable()).TableName(\"Pa2\");")]
		[TestCase("IQueryable<Row> q = t.[|TableHint(\"NOLOCK\")|]; var r = ((ITable<Row>)Sql.AsNotNull(q)).TableName(\"Pa2\");")]
		[TestCase("object o = t.[|TableHint(\"NOLOCK\")|]; var r = ((ITable<Row>)new object[0].Append(o).First()).TableName(\"Pa2\");")]
		[TestCase("object o = t.[|TableHint(\"NOLOCK\")|]; var r = ((ITable<Row>)Enumerable.Repeat(o, 1).ToList()[0]).TableName(\"Pa2\");")]
		[TestCase("ITable<Row> q = t; var tr = __makeref(q); q = t.[|TableHint(\"NOLOCK\")|]; var r = __refvalue(tr, ITable<Row>).TableName(\"Pa2\");")]
		[TestCase("ITable<Row> q = t; var tr = __makeref((q)); q = t.[|TableHint(\"NOLOCK\")|]; var r = __refvalue(tr, ITable<Row>).TableName(\"Pa2\");")]
		[TestCase("ITable<Row> q = t; var tr = __makeref(q!); q = t.[|TableHint(\"NOLOCK\")|]; var r = __refvalue(tr, ITable<Row>).TableName(\"Pa2\");")]
		// A linq2db class that is no sequence can still hand the table back: MergeDefinition keeps the source it is given.
		[TestCase("var d = new MergeDefinition<Row, Row>(t).AddSource(t.[|TableHint(\"NOLOCK\")|]); var r = ((ITable<Row>)d.QueryableSource!).TableName(\"Pa2\");")]
		// Enumerable.Concat returns the other sequence itself when one side is an empty array (.NET 10): a cast back
		// to a table then sees the hinted table.
		[TestCase("IEnumerable<Row> q = t.[|TableHint(\"NOLOCK\")|]; var r = ((ITable<Row>)q.Concat(Enumerable.Empty<Row>())).TableName(\"Pa2\");")]
		[TestCase("var r = ((ITable<Row>)System.Array.Empty<Row>().Concat(t.[|TableHint(\"NOLOCK\")|])).TableName(\"Pa2\");")]
		[TestCase("ITable<Row> q = t.[|TableHint(\"NOLOCK\")|]; var r = ((ITable<Row>)q.AsEnumerable().Concat([])).TableName(\"Pa2\");")]
		// A linq2db method called on the value is followed to its result: AddOnPredicate returns the definition that keeps
		// the source.
		[TestCase("var d = new MergeDefinition<Row, Row>(t).AddSource(t.[|TableHint(\"NOLOCK\")|]).AddOnPredicate((a, b) => true); var r = ((ITable<Row>)d.QueryableSource!).TableName(\"Pa2\");")]
		public async Task TableHintFollowedByATableRenameGetsNoRestrictingRewrite(string statements)
		{
			var source = $$"""
				using System.Collections.Generic;
				using System.Linq;

				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						{{statements}}
					}
				}
				""";

			await VerifyAsync(source, source, SqlServerRestrictedKey);
		}

		// A pointer to the variable aliases it as `ref` does, also taken of the variable in parentheses.
		[TestCase("ITable<Row>* p = &t; t = t.[|TableHint(\"NOLOCK\")|]; var r = (*p).TableName(\"Pa2\");")]
		[TestCase("ITable<Row>* p = &(t); t = t.[|TableHint(\"NOLOCK\")|]; var r = p->TableName(\"Pa2\");")]
		public async Task TableHintStoredInAVariableAPointerAliases(string statements)
		{
			var source = $$"""
				using LinqToDB;

				class Row { }

				class C
				{
					unsafe void M(ITable<Row> t)
					{
						{{statements}}
					}
				}
				""";

			await VerifyAsync(source, source, SqlServerRestrictedKey, AllowUnsafe);
		}

		// The same helpers on another table, a table helper that builds a new table (WithTableExpression), a helper that runs
		// before the hint, and the uses that cannot rename the table (a query on it, foreach, a discarded value) do not stop it.
		[TestCase("var q = t.[|TableHint(\"NOLOCK\")|]; var r = u.TableName(\"Pa2\");", "var q = t.AsSqlServer().WithNoLock(); var r = u.TableName(\"Pa2\");")]
		[TestCase("var r = t.[|TableHint(\"NOLOCK\")|].WithTableExpression(\"{0} {1}\");", "var r = t.AsSqlServer().WithNoLock().WithTableExpression(\"{0} {1}\");")]
		[TestCase("var r = t.TableName(\"Pa2\").[|TableHint(\"NOLOCK\")|];", "var r = t.TableName(\"Pa2\").AsSqlServer().WithNoLock();")]
		[TestCase("var q = (ITable<Row>)t.[|TableHint(\"NOLOCK\")|]; var r = u.TableName(\"Pa2\");", "var q = (ITable<Row>)t.AsSqlServer().WithNoLock(); var r = u.TableName(\"Pa2\");")]
		[TestCase("var f = t != null; var q = t.[|TableHint(\"NOLOCK\")|]; var r = (f ? u : t).TableName(\"Pa2\");", "var f = t != null; var q = t.AsSqlServer().WithNoLock(); var r = (f ? u : t).TableName(\"Pa2\");")]
		[TestCase("u = t; var q = t.[|TableHint(\"NOLOCK\")|]; var r = u.TableName(\"Pa2\");", "u = t; var q = t.AsSqlServer().WithNoLock(); var r = u.TableName(\"Pa2\");")]
		[TestCase("if (u != null) t = t.TableName(\"Pa2\"); if (u != null) t = t.[|TableHint(\"NOLOCK\")|]; var r = t.ToString();", "if (u != null) t = t.TableName(\"Pa2\"); if (u != null) t = t.AsSqlServer().WithNoLock(); var r = t.ToString();")]
		[TestCase("var q = u; q = q.TableName(\"Pa2\"); q = q.[|TableHint(\"NOLOCK\")|]; var r = q.ToString();", "var q = u; q = q.TableName(\"Pa2\"); q = q.AsSqlServer().WithNoLock(); var r = q.ToString();")]
		[TestCase("for (var i = 0; i < 2; i++) t = t.TableName(\"Pa2\"); t = t.[|TableHint(\"NOLOCK\")|];", "for (var i = 0; i < 2; i++) t = t.TableName(\"Pa2\"); t = t.AsSqlServer().WithNoLock();")]
		[TestCase("t = t.TableName(\"Pa2\").[|TableHint(\"NOLOCK\")|];", "t = t.TableName(\"Pa2\").AsSqlServer().WithNoLock();")]
		[TestCase("t = t.[|TableHint(\"NOLOCK\")|]; System.Func<ITable<Row>, ITable<Row>> g = static t => t.TableName(\"Pa2\");", "t = t.AsSqlServer().WithNoLock(); System.Func<ITable<Row>, ITable<Row>> g = static t => t.TableName(\"Pa2\");")]
		[TestCase("var r = t.[|TableHint(\"NOLOCK\")|].Where(x => x != null).ToList();", "var r = t.AsSqlServer().WithNoLock().Where(x => x != null).ToList();")]
		[TestCase("System.Linq.IQueryable<Row> q = t.[|TableHint(\"NOLOCK\")|]; var n = q.Count();", "System.Linq.IQueryable<Row> q = t.AsSqlServer().WithNoLock(); var n = q.Count();")]
		[TestCase("var r = (from x in t.[|TableHint(\"NOLOCK\")|] select x).ToList();", "var r = (from x in t.AsSqlServer().WithNoLock() select x).ToList();")]
		[TestCase("foreach (var x in t.[|TableHint(\"NOLOCK\")|]) { }", "foreach (var x in t.AsSqlServer().WithNoLock()) { }")]
		[TestCase("t.[|TableHint(\"NOLOCK\")|];", "t.AsSqlServer().WithNoLock();")]
		[TestCase("_ = t.[|TableHint(\"NOLOCK\")|];", "_ = t.AsSqlServer().WithNoLock();")]
		[TestCase("_ = _ = t.[|TableHint(\"NOLOCK\")|];", "_ = _ = t.AsSqlServer().WithNoLock();")]
		[TestCase("ITable<Row>? q = t.[|TableHint(\"NOLOCK\")|]; var r = q?.LoadWithAsTable(x => x)?.Where(x => x != null).ToList();", "ITable<Row>? q = t.AsSqlServer().WithNoLock(); var r = q?.LoadWithAsTable(x => x)?.Where(x => x != null).ToList();")]
		[TestCase("System.Console.WriteLine(t.[|TableHint(\"NOLOCK\")|].ToString());", "System.Console.WriteLine(t.AsSqlServer().WithNoLock().ToString());")]
		[TestCase("System.Console.WriteLine(t.[|TableHint(\"NOLOCK\")|].ToArray());", "System.Console.WriteLine(t.AsSqlServer().WithNoLock().ToArray());")]
		[TestCase("System.Console.WriteLine(t.[|TableHint(\"NOLOCK\")|].GetHashCode());", "System.Console.WriteLine(t.AsSqlServer().WithNoLock().GetHashCode());")]
		[TestCase("System.Console.WriteLine(t.[|TableHint(\"NOLOCK\")|].GetType());", "System.Console.WriteLine(t.AsSqlServer().WithNoLock().GetType());")]
		// A Queryable operator other than AsQueryable() makes a new query, which is not a table, from the table it gets first.
		[TestCase("var l = new System.Collections.Generic.List<object> { t.[|TableHint(\"NOLOCK\")|].Where(x => x != null) };", "var l = new System.Collections.Generic.List<object> { t.AsSqlServer().WithNoLock().Where(x => x != null) };")]
		[TestCase("object o = from x in t.[|TableHint(\"NOLOCK\")|] select x; System.Console.WriteLine(o);", "object o = from x in t.AsSqlServer().WithNoLock() select x; System.Console.WriteLine(o);")]
		[TestCase("var q = t.[|TableHint(\"NOLOCK\")|]; System.Console.WriteLine(q.OrderBy(x => x.GetHashCode()));", "var q = t.AsSqlServer().WithNoLock(); System.Console.WriteLine(q.OrderBy(x => x.GetHashCode()));")]
		[TestCase("var a = new[] { t.[|TableHint(\"NOLOCK\")|].Take(1) };", "var a = new[] { t.AsSqlServer().WithNoLock().Take(1) };")]
		[TestCase("var a = new[] { t.[|TableHint(\"NOLOCK\")|].Where(x => x != null) };", "var a = new[] { t.AsSqlServer().WithNoLock().Where(x => x != null) };")]
		[TestCase("System.Func<IQueryable<Row>> f = () => t.[|TableHint(\"NOLOCK\")|].Where(x => x != null);", "System.Func<IQueryable<Row>> f = () => t.AsSqlServer().WithNoLock().Where(x => x != null);")]
		[TestCase("var q = from x in t.[|TableHint(\"NOLOCK\")|] where x != null select x; F(q); static void F(IQueryable<Row> q) { }", "var q = from x in t.AsSqlServer().WithNoLock() where x != null select x; F(q); static void F(IQueryable<Row> q) { }")]
		// As a later sequence the table reaches the first one's provider only as its Expression, which never holds it.
		[TestCase("F(u.Concat(t.[|TableHint(\"NOLOCK\")|])); static void F(IQueryable<Row> q) { }", "F(u.Concat(t.AsSqlServer().WithNoLock())); static void F(IQueryable<Row> q) { }")]
		[TestCase("var r = from a in u join b in t.[|TableHint(\"NOLOCK\")|] on a equals b select a; F(r); static void F(IQueryable<Row> q) { }", "var r = from a in u join b in t.AsSqlServer().WithNoLock() on a equals b select a; F(r); static void F(IQueryable<Row> q) { }")]
		// An operator that returns an element does not return its sequence, and a linq2db property of a value type or
		// string read on a result is not the table.
		[TestCase("F(t); static T F<T>(ITable<T> t) where T : class { return t.[|TableHint(\"NOLOCK\")|].First(); }", "F(t); static T F<T>(ITable<T> t) where T : class { return t.AsSqlServer().WithNoLock().First(); }")]
		[TestCase("F(t); static T F<T>(ITable<T> t) where T : class { return t.[|TableHint(\"NOLOCK\")|].AsEnumerable().First(); }", "F(t); static T F<T>(ITable<T> t) where T : class { return t.AsSqlServer().WithNoLock().AsEnumerable().First(); }")]
		[TestCase("var s = t.[|TableHint(\"NOLOCK\")|].ToSqlQuery().Sql;", "var s = t.AsSqlServer().WithNoLock().ToSqlQuery().Sql;")]
		[TestCase("System.Console.WriteLine(t.[|TableHint(\"NOLOCK\")|].TableName);", "System.Console.WriteLine(t.AsSqlServer().WithNoLock().TableName);")]
		// A discard has the type of the value, so a local declared with `var` on it keeps the original type.
		[TestCase("var r = _ = t.[|TableHint(\"NOLOCK\")|]; r = t;", "ITable<Row> r = _ = t.AsSqlServer().WithNoLock(); r = t;")]
		// A method of an interface or of a linq2db class called on the value, and a linq2db property of a value type read on it.
		[TestCase("using var e = t.[|TableHint(\"NOLOCK\")|].GetEnumerator(); while (e.MoveNext()) { }", "using var e = t.AsSqlServer().WithNoLock().GetEnumerator(); while (e.MoveNext()) { }")]
		[TestCase("var d = new MergeDefinition<Row, Row>(u).AddSource(t.[|TableHint(\"NOLOCK\")|]).AddOnPredicate((a, b) => true);", "var d = new MergeDefinition<Row, Row>(u).AddSource(t.AsSqlServer().WithNoLock()).AddOnPredicate((a, b) => true);")]
		[TestCase("System.Console.WriteLine(t.[|TableHint(\"NOLOCK\")|].TableOptions);", "System.Console.WriteLine(t.AsSqlServer().WithNoLock().TableOptions);")]
		public async Task TableHelpersThatDoNotGetTheHintedTableKeepTheRewrite(string statements, string fixedStatements)
		{
			static string Source(string body)
			{
				return $$"""
					using System.Linq;

					using LinqToDB;
					using LinqToDB.DataProvider.SqlServer;

					class Row { }

					class C
					{
						void M(ITable<Row> t, ITable<Row> u)
						{
							{{body}}
						}
					}
					""";
			}

			await VerifyAsync(Source(statements), Source(fixedStatements), SqlServerRestrictedKey);
		}

		// A query built on the hinted table by a Queryable operator is a new query, not a table, so it may be returned, also
		// from an expression-bodied member, or passed on to any code. That holds in a query expression's subquery too.
		[Test]
		public async Task QueryBuiltOnTheHintedTableMayGoAnywhere()
		{
			static string Source(string hint)
			{
				return $$"""
					using System.Linq;

					using LinqToDB;{{(hint.Contains("AsSqlServer") ? "\r\nusing LinqToDB.DataProvider.SqlServer;" : "")}}

					class Row { public int Id { get; set; } }

					class C(ITable<Row> t)
					{
						IQueryable<Row> Active()
						{
							return t.{{hint}}.Where(x => x.Id > 0);
						}

						IQueryable<Row> Recent => t.{{hint}}.OrderBy(x => x.Id);

						void M(ITable<Row> u)
						{
							Process(t.{{hint}}.Where(x => x.Id > 0));

							var q = u.{{hint}};
							var r = from a in t from b in q.Where(x => x.Id == a.Id).DefaultIfEmpty() select a.Id;
						}

						static void Process(IQueryable<Row> q)
						{
						}
					}
					""";
			}

			await VerifyAsync(Source("[|TableHint(\"NOLOCK\")|]"), Source("AsSqlServer().WithNoLock()"), SqlServerRestrictedKey);
		}

		// A type of the user's named Enumerable or Queryable in a System.Linq namespace is not a query operator: what it does
		// with the table is not known.
		[TestCase("var r = ((ITable<Row>)System.Linq.Holder.Enumerable.Same(t.[|TableHint(\"NOLOCK\")|])).TableName(\"Pa2\");")]
		[TestCase("IQueryable<Row> q = t.[|TableHint(\"NOLOCK\")|]; var r = ((ITable<Row>)System.Linq.Holder.Queryable.Where(q, 0)).TableName(\"Pa2\");")]
		[TestCase("var n = System.Linq.Holder.Enumerable.Count(t.[|TableHint(\"NOLOCK\")|]);")]
		public async Task TableHintPassedToAUserTypeNamedLikeAQueryOperator(string statements)
		{
			var source = $$"""
				using System.Collections.Generic;
				using System.Linq;

				using LinqToDB;

				class Row { }

				class C
				{
					void M(ITable<Row> t)
					{
						{{statements}}
					}
				}

				namespace System.Linq
				{
					static class Holder
					{
						public static class Enumerable
						{
							public static object Kept;

							public static int Count<T>(IEnumerable<T> s)
							{
								Kept = s;
								return 0;
							}

							public static IEnumerable<T> Same<T>(IEnumerable<T> s)
							{
								return s;
							}
						}

						public static class Queryable
						{
							public static IQueryable<T> Where<T>(IQueryable<T> s, int n)
							{
								return s;
							}
						}
					}
				}
				""";

			await VerifyAsync(source, source, SqlServerRestrictedKey);
		}

		// A member of a C# 14 extension block is the user's code, as a classic extension method is, although its receiver is
		// the call's instance: what it does with the table is not known, called on the hint, on a local or in the static form.
		[TestCase("var r = t.[|TableHint(\"NOLOCK\")|].Renamed();")]
		[TestCase("var q = t.[|TableHint(\"NOLOCK\")|]; var r = q.Renamed();")]
		[TestCase("var r = t.[|TableHint(\"NOLOCK\")|]?.Renamed();")]
		[TestCase("var r = E.Renamed(t.[|TableHint(\"NOLOCK\")|]);")]
		[TestCase("var n = t.[|TableHint(\"NOLOCK\")|].RenamedCount;")]
		[TestCase("var r = t.[|TableHint(\"NOLOCK\")|].InArchive().ToList();")]
		[TestCase("var n = t.[|TableHint(\"NOLOCK\")|].ArchiveName();")]
		public async Task TableHintPassedToAnExtensionBlockMember(string statements)
		{
			var source = $$"""
				using System.Collections.Generic;
				using System.Linq;

				using LinqToDB;

				class Row { }

				static class E
				{
					extension(ITable<Row> x)
					{
						public List<Row> Renamed()
						{
							return x.TableName("Pa2").ToList();
						}

						public int RenamedCount => x.TableName("Pa2").Count();
					}

					extension<T>(ITable<T> table) where T : notnull
					{
						public ITable<T> InArchive()
						{
							return table.TableName("Pa2");
						}

						public string ArchiveName()
						{
							return table.TableName("Pa2").TableName;
						}
					}
				}

				class C
				{
					void M(ITable<Row> t)
					{
						{{statements}}
					}
				}
				""";

			await VerifyAsync(source, source, SqlServerRestrictedKey);
		}

		// A parameter is followed through the code of the member that declares it, also a setter's `value` and an indexer's
		// parameter. A primary constructor's parameter lives as long as the object and is read by every member, so a hint
		// stored in it gets no restricting rewrite.
		[TestCase("public object B() => q.TableName(\"Pa2\"); public void A() { q = q.[|TableHint(\"NOLOCK\")|]; }", null)]
		[TestCase("public void A() { q = q.[|TableHint(\"NOLOCK\")|]; }", null)]
		[TestCase("public static void A(ref ITable<Row> t) { t = t.TableName(\"Pa2\"); t = t.[|TableHint(\"NOLOCK\")|]; }", null)]
		[TestCase("ITable<Row>? S { get; set; } public ITable<Row> P { set { value = value.[|TableHint(\"NOLOCK\")|]; S = value.TableName(\"Pa2\"); } }", null)]
		[TestCase("public ITable<Row> this[ITable<Row> i] { get { i = i.[|TableHint(\"NOLOCK\")|]; return i.TableName(\"Pa2\"); } }", null)]
		[TestCase(
			"public ITable<Row> P { set { value = value.[|TableHint(\"NOLOCK\")|]; var n = value.Count(); } }",
			"public ITable<Row> P { set { value = value.AsSqlServer().WithNoLock(); var n = value.Count(); } }")]
		[TestCase(
			"public int this[ITable<Row> i] { get { i = i.[|TableHint(\"NOLOCK\")|]; return i.Count(); } }",
			"public int this[ITable<Row> i] { get { i = i.AsSqlServer().WithNoLock(); return i.Count(); } }")]
		public async Task TableHintStoredInAParameterOfAnotherKindOfMember(string members, string? fixedMembers)
		{
			static string Source(string body)
			{
				return $$"""
					using System.Linq;

					using LinqToDB;
					using LinqToDB.DataProvider.SqlServer;

					class Row { }

					partial class H(ITable<Row> q)
					{
						{{body}}
					}
					""";
			}

			await VerifyAsync(Source(members), Source(fixedMembers ?? members), SqlServerRestrictedKey);
		}

		// The primary constructor is declared in another file: its parameter is read there too.
		[Test]
		public async Task TableHintStoredInAPrimaryConstructorParameterOfAnotherFile()
		{
			var source = """
				using LinqToDB;

				partial class H
				{
					public object B()
					{
						q = q.[|TableHint("NOLOCK")|];
						return q;
					}
				}
				""";

			const string other = """
				using System.Linq;

				using LinqToDB;

				class Row { }

				partial class H(ITable<Row> q)
				{
					public object A() => q.Where(x => x != null);
				}
				""";

			await VerifyAsync(source, source, SqlServerRestrictedKey, test =>
			{
				test.TestState.Sources.Add(("/0/Other.cs", other));
				test.FixedState.Sources.Add(("/0/Other.cs", other));
			});
		}

		// A table or tables-in-scope helper is expanded for its own provider only, so in an expression tree (a compiled
		// query, a correlated subquery) it throws "could not be converted to SQL" on another provider, where the text is
		// translated. That holds for an exact rewrite too: the provider's own text overload is translated on every provider.
		// The rewrite is not offered in any expression tree, also where it would run (a non-correlated subquery).
		[TestCase("CompiledQuery.Compile((IDataContext db) => db.GetTable<Row>().[|TableHint(\"NOLOCK\")|].ToList());")]
		[TestCase("CompiledQuery.Compile((IDataContext db) => db.GetTable<Row>().AsSqlServer().[|TableHint(\"NOLOCK\")|].ToList());")]
		[TestCase("CompiledQuery.Compile((IDataContext db) => db.GetTable<Row>().Where(r => r.Id > 0).[|TablesInScopeHint(\"NOLOCK\")|].ToList());")]
		[TestCase("t.Where(p => u.Where(c => c.Id == p.Id).[|TablesInScopeHint(\"NOLOCK\")|].Any()).ToList();")]
		[TestCase("t.Where(p => u.[|TableHint(\"NOLOCK\")|].Any(c => c.Id == p.Id)).ToList();")]
		[TestCase("(from p in t where u.Where(c => c.Id == p.Id).[|TablesInScopeHint(\"NOLOCK\")|].Any() select p).ToList();")]
		[TestCase("(from p in t from c in u.[|TableHint(\"NOLOCK\")|] select c).ToList();")]
		public async Task ProviderBoundHelperInAnExpressionTreeIsNotOffered(string statement)
		{
			var source = $$"""
				using System.Linq;

				using LinqToDB;
				using LinqToDB.DataProvider.SqlServer;

				class Row { public int Id { get; set; } }

				class C
				{
					void M(ITable<Row> t, ITable<Row> u)
					{
						{{statement}}
					}
				}
				""";

			await VerifyAsync(source, source, SqlServerRestrictedKey);
			await VerifyAsync(source, source, SqlServerKey);
		}

		// A query helper is expanded on every provider (OptionRecompile), and a delegate lambda is not an expression tree.
		[TestCase(
			"CompiledQuery.Compile((IDataContext db) => db.GetTable<Row>().Where(r => r.Id > 0).[|QueryHint(\"RECOMPILE\")|].ToList());",
			"CompiledQuery.Compile((IDataContext db) => db.GetTable<Row>().Where(r => r.Id > 0).AsSqlServer().OptionRecompile().ToList());")]
		[TestCase(
			"new[] { 1 }.Select(i => t.[|TableHint(\"NOLOCK\")|].ToList()).ToList();",
			"new[] { 1 }.Select(i => t.AsSqlServer().WithNoLock().ToList()).ToList();")]
		public async Task HelperThatRunsOnEveryProviderIsOfferedInALambda(string statement, string fixedStatement)
		{
			static string Source(string body)
			{
				return $$"""
					using System.Linq;

					using LinqToDB;
					using LinqToDB.DataProvider.SqlServer;

					class Row { public int Id { get; set; } }

					class C
					{
						void M(ITable<Row> t)
						{
							{{body}}
						}
					}
					""";
			}

			await VerifyAsync(Source(statement), Source(fixedStatement), SqlServerRestrictedKey);
		}

		static void AddGlobalLinqToDBUsing(CSharpCodeFixTest<StringHintAnalyzer, StringHintCodeFixProvider, DefaultVerifier> test)
		{
			test.TestState.Sources.Add(("/0/GlobalUsings.cs", "global using LinqToDB;"));
			test.FixedState.Sources.Add(("/0/GlobalUsings.cs", "global using LinqToDB;"));
		}

		static void AllowUnsafe(CSharpCodeFixTest<StringHintAnalyzer, StringHintCodeFixProvider, DefaultVerifier> test)
		{
			test.SolutionTransforms.Add(static (solution, projectId) =>
			{
				var options = (CSharpCompilationOptions)solution.GetProject(projectId)!.CompilationOptions!;

				return solution.WithProjectCompilationOptions(projectId, options.WithAllowUnsafe(true));
			});
		}

		static void DefineDebug(CSharpCodeFixTest<StringHintAnalyzer, StringHintCodeFixProvider, DefaultVerifier> test)
		{
			test.SolutionTransforms.Add(static (solution, projectId) =>
			{
				var options = (CSharpParseOptions)solution.GetProject(projectId)!.ParseOptions!;

				return solution.WithProjectParseOptions(projectId, options.WithPreprocessorSymbols("DEBUG"));
			});
		}
	}
}
