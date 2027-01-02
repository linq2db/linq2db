using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

using LinqToDB.CommandLine;
using LinqToDB.CommandLine.Commands.Scaffold;
using LinqToDB.CommandLine.Options;

using NUnit.Framework;

using Shouldly;

namespace Tests.LinqToDB.CLI
{
	[TestFixture]
	public sealed class ScaffoldOptionsTests
	{
		[Test]
		public async Task IgnoreTemporalHistoryTablesIsAccepted([Values("true", "false")] string value)
		{
			var output = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"scaffold-{Guid.NewGuid():N}");

			try
			{
				var environment = new TestCliEnvironment();
				var exitCode    = await new LinqToDBCliController()
					.Execute(["scaffold", "-p", "SQLite", "-c", "Data Source=:memory:", "-o", output, "--mssql-ignore-temporal-history-tables", value], environment);

				exitCode.ShouldBe(0, environment.ErrorOutput);
			}
			finally
			{
				if (Directory.Exists(output))
					Directory.Delete(output, true);
			}
		}

		// an option that is declared but not added in the command's constructor is unknown to the command line
		[Test]
		public void EveryDeclaredOptionIsRegistered()
		{
			var registered = ScaffoldCommand.Instance.AllOptions.ToHashSet();

			var missing = typeof(ScaffoldCommand)
				.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic)
				.SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Static))
				.Where(f => typeof(CliOption).IsAssignableFrom(f.FieldType))
				.Select(f => (CliOption)f.GetValue(null)!)
				.Where(o => !registered.Contains(o))
				.Select(o => o.Name)
				.ToArray();

			missing.ShouldBeEmpty();
		}

		[TestCase("default", "sync"      , true , false)]
		[TestCase("default", "async"     , false, true )]
		[TestCase("default", "sync,async", true , true )]
		[TestCase("default", null        , true , true )]
		[TestCase("t4"     , "sync"      , true , false)]
		[TestCase("t4"     , "async"     , false, true )]
		[TestCase("t4"     , "sync,async", true , true )]
		[TestCase("t4"     , null        , true , false)]
		public void ProcedureTypesReplaceDefaults(string template, string? types, bool sync, bool async)
		{
			var options = new Dictionary<CliOption, object?> { [ScaffoldCommand.General.OptionsTemplate] = template };

			if (types != null)
				options.Add(ScaffoldCommand.DataModel.StoredProcedureTypes, types.Split(','));

			var settings = ScaffoldCommand.ProcessScaffoldOptions(options).DataModel;

			settings.GenerateProcedureSync .ShouldBe(sync);
			settings.GenerateProcedureAsync.ShouldBe(async);
		}
	}
}
