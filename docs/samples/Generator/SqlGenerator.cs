using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Internal.Linq;

namespace DocsSamples.Generator
{
	/// <summary>A database's SQL, for one language or for both.</summary>
	/// <param name="Language"><c>cs</c> or <c>fsharp</c> when the two differ, otherwise null.</param>
	/// <param name="Commands">Null: the note is shown instead.</param>
	sealed record SampleSql(Database Database, string? Language, IReadOnlyList<string>? Commands);

	/// <summary>Generates the SQL of a sample without a server.</summary>
	static class SqlGenerator
	{
		static readonly SqlGenerationOptions _options = new() { InlineParameters = true };

		/// <summary>The commands a sample sends to the database.</summary>
		public static IReadOnlyList<string> Generate(SampleCode code, Database database)
		{
			var capture = new CaptureConnection();
			var options = database.Use(new DataOptions(), database.Offline).UseConnectionFactory(_ => capture);

			using var db = CreateShop(code, options);

			var result = Run(code, db);

			// a query sample returns its query and sends nothing, the others send their commands
			var commands = result is IExpressionQuery query
				? query.GetSqlQueries(_options).Select(q => q.Sql).ToList()
				: capture.Commands;

			if (commands.Count == 0 || capture.Commands.Count > 0 && result is IQueryable or not (null or IEnumerable))
				throw new InvalidOperationException("A sample either returns a query, or runs its commands and returns the rows it read or nothing.");

			return commands;
		}

		public static DataConnection CreateShop(SampleCode code, DataOptions options)
		{
			var db = (DataConnection)Activator.CreateInstance(code.Method.GetParameters()[0].ParameterType, options)!;
			db.InlineParameters = true;
			return db;
		}

		public static object? Run(SampleCode code, DataConnection db)
			=> code.Method.Invoke(null, BindingFlags.DoNotWrapExceptions, null, [db], null);

		/// <summary>The SQL panes of a sample. Problems go to <paramref name="errors"/>.</summary>
		public static IReadOnlyList<SampleSql> Generate(Sample sample, List<string> errors)
		{
			var result  = new List<SampleSql>();
			var differs = false;

			foreach (var database in sample.Databases)
			{
				if (sample.IsUnsupported(database))
				{
					CheckRefusal(sample, sample.CSharp, "C#", database, errors);
					if (sample.FSharp != null)
						CheckRefusal(sample, sample.FSharp, "F#", database, errors);

					result.Add(new(database, null, null));
					continue;
				}

				var csharp = TryGenerate(sample, sample.CSharp, "C#", database, errors);
				var fsharp = sample.FSharp == null ? csharp : TryGenerate(sample, sample.FSharp, "F#", database, errors);

				if (csharp == null || fsharp == null)
					continue;

				var equal = AreEqual(csharp, fsharp);

				if (sample.KnownIssue(database) != null)
					result.Add(new(database, null, null));
				else if (equal)
					result.Add(new(database, null, csharp));
				else
				{
					result.Add(new(database, "cs",     csharp));
					result.Add(new(database, "fsharp", fsharp));
				}

				if (equal)
					continue;

				differs = true;

				if (sample.SqlDiffers == null)
					errors.Add($"{sample.Id}: C# and F# generate different SQL for {database.Name}\n--- C#\n{string.Join("\n", csharp)}\n--- F#\n{string.Join("\n", fsharp)}");
			}

			if (sample.SqlDiffers != null && !differs)
				errors.Add($"{sample.Id}: C# and F# now generate the same SQL: remove SqlDiffers");

			var layout = new SqlLayout(sample.SqlWidth);

			foreach (var (database, _, commands) in result)
				foreach (var command in commands ?? [])
					if (layout.FindProblem(command) is { } problem)
						errors.Add($"{sample.Id}: the page cannot show the SQL for {database.Name}: {problem}\n{command}");

			return result;
		}

		static bool AreEqual(IReadOnlyList<string> left, IReadOnlyList<string> right)
			=> left.Select(SqlNormalizer.Normalize).SequenceEqual(right.Select(SqlNormalizer.Normalize));

		static IReadOnlyList<string>? TryGenerate(Sample sample, SampleCode code, string language, Database database, List<string> errors)
		{
			try
			{
				return Generate(code, database);
			}
			catch (Exception ex)
			{
				errors.Add($"{sample.Id}: {language} fails for {database.Name}: {Describe(ex)}");
				return null;
			}
		}

		// a database marked unsupported has to refuse the sample, or the page would be wrong
		static void CheckRefusal(Sample sample, SampleCode code, string language, Database database, List<string> errors)
		{
			try
			{
				Generate(code, database);
				errors.Add($"{sample.Id}: {database.Name} supports the {language} sample: remove it from Unsupported");
			}
			catch (LinqToDBException ex) when (sample.Settings.Refusal is { } refusal && ex.Message.Contains(refusal, StringComparison.Ordinal))
			{
			}
			catch (Exception ex)
			{
				errors.Add($"{sample.Id}: {language} fails for {database.Name}, but not with the text of Refusal: {Describe(ex)}");
			}
		}

		static string Describe(Exception ex) => $"{ex.GetType().Name}: {ex.Message}";
	}
}
