using System.Threading;
using System.Threading.Tasks;

using LinqToDB;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;

namespace Tests.Analyzers
{
	// Wrapper over the Roslyn code-fix testing SDK. The fixed source is also compiled + re-analyzed, so it must
	// build (guards expression-tree validity) and produce no diagnostic (proves the fix removes the legacy usage).
	internal static class CodeFixVerifier<TAnalyzer, TCodeFix>
		where TAnalyzer : DiagnosticAnalyzer, new()
		where TCodeFix  : CodeFixProvider, new()
	{
		// `behaviors` exists for one case: a diagnostic an operation-block action reports at a location outside
		// the analyzed block's own declaration - a property, whose block is the getter but whose reported
		// location is the property name. The SDK calls that non-local and refuses to fix it, while the real
		// pipeline (dotnet format, VS) fixes it fine, so CodeFixTestBehaviors.SkipLocalDiagnosticCheck is what
		// lets such a fix be covered here rather than only by an out-of-band probe.
		public static Task VerifyAsync(string source, string fixedSource, string? editorConfig = null, CodeFixTestBehaviors behaviors = CodeFixTestBehaviors.None)
			=> VerifyAgainstAsync(typeof(Sql).Assembly.Location, source, fixedSource, editorConfig, behaviors);

		// Against another linq2db build, such as an older release. One reference object goes to both states: two
		// objects made from the same file make the SDK treat the states as different and expect a fix.
		public static Task VerifyAgainstAsync(string linqToDBPath, string source, string fixedSource, string? editorConfig = null, CodeFixTestBehaviors behaviors = CodeFixTestBehaviors.None)
		{
			var test = new CSharpCodeFixTest<TAnalyzer, TCodeFix, DefaultVerifier>
			{
				TestCode             = source,
				FixedCode            = fixedSource,
				ReferenceAssemblies  = TestReferenceAssemblies.Default,
				CodeFixTestBehaviors = behaviors,
			};

			var reference = MetadataReference.CreateFromFile(linqToDBPath);
			test.TestState.AdditionalReferences.Add(reference);
			test.FixedState.AdditionalReferences.Add(reference);

			// Inject an .editorconfig to exercise a code-fix option (default-off behaviors, etc.).
			if (editorConfig is not null)
			{
				test.TestState.AnalyzerConfigFiles.Add(("/.editorconfig", editorConfig));
				test.FixedState.AnalyzerConfigFiles.Add(("/.editorconfig", editorConfig));
			}

			return test.RunAsync(CancellationToken.None);
		}

		// Multi-document form. A fix whose target is in a different file from the diagnostic - a marker-capable
		// attribute or an interface member declared elsewhere - can only be exercised with more than one source,
		// and it is the arm where the single-document Fix-All provider and the lightbulb can silently disagree.
		public static Task VerifyAsync(
			(string name, string content)[] sources,
			(string name, string content)[] fixedSources,
			string?                         editorConfig = null,
			CodeFixTestBehaviors            behaviors    = CodeFixTestBehaviors.None)
		{
			var test = new CSharpCodeFixTest<TAnalyzer, TCodeFix, DefaultVerifier>
			{
				ReferenceAssemblies  = TestReferenceAssemblies.Default,
				CodeFixTestBehaviors = behaviors,
			};

			foreach (var (name, content) in sources)
				test.TestState.Sources.Add((name, content));

			foreach (var (name, content) in fixedSources)
				test.FixedState.Sources.Add((name, content));

			var reference = MetadataReference.CreateFromFile(typeof(Sql).Assembly.Location);
			test.TestState.AdditionalReferences.Add(reference);
			test.FixedState.AdditionalReferences.Add(reference);

			if (editorConfig is not null)
			{
				test.TestState.AnalyzerConfigFiles.Add(("/.editorconfig", editorConfig));
				test.FixedState.AnalyzerConfigFiles.Add(("/.editorconfig", editorConfig));
			}

			return test.RunAsync(CancellationToken.None);
		}
	}
}
