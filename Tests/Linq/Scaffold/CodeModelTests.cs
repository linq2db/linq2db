using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

using LinqToDB.CodeModel;

using NUnit.Framework;

using Shouldly;

namespace Tests.Scaffold
{
	[TestFixture]
	public class CodeModelTests : TestBase
	{
		private static readonly Dictionary<string, Func<ICodeElement>> _nodes = new()
		{
			["ParameterType"]    = static () => new CodeParameter(WellKnownTypes.System.Int32, Name("parameter"), CodeParameterDirection.In, null),
			["ParameterName"]    = static () => new CodeParameter(GeneratedType(), WellKnownTypes.System.Object_Equals_Parameter, CodeParameterDirection.In, null),
			["PropertyType"]     = static () => new CodeProperty(Name("Property"), WellKnownTypes.System.Int32),
			["MethodReturnType"] = static () => new CodeMethod(null, default, null, null, null, Name("Method"), new CodeTypeToken(WellKnownTypes.System.Int32), null),
			["MethodName"]       = static () => new CodeMethod(WellKnownTypes.System.Object_GetHashCode),
		};

		private static IEnumerable<string> Nodes => _nodes.Keys;

		private static CodeIdentifier Name(string name) => LanguageProviders.CSharp.ASTBuilder.Name(name);

		private static IType GeneratedType() => new CodeClass((IReadOnlyList<CodeIdentifier>?)null, Name("Entity")).Type;

		// CLR types and names of well-known members are shared by all models and live as long as the process
		[Test]
		public void SharedIdentifierDoesNotKeepNodeAlive([ValueSource(nameof(Nodes))] string node)
		{
			var reference = CreateNode(_nodes[node]);

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			reference.IsAlive.ShouldBeFalse();
		}

		// separate frame: debug build keeps locals alive till the end of method
		[MethodImpl(MethodImplOptions.NoInlining)]
		private static WeakReference CreateNode(Func<ICodeElement> create) => new(create());
	}
}
