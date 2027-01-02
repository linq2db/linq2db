using System;
using System.Collections;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Interceptors;
using LinqToDB.Internal.Linq;
using LinqToDB.Mapping;

namespace DocsSamples.Generator
{
	/// <summary>
	/// Runs every sample on the databases it is shown for: the commands sent have to be the ones shown, and the C#
	/// and F# versions have to return the same rows.
	/// </summary>
	static class LiveRun
	{
		public static async Task<IReadOnlyList<string>> Run(IReadOnlyList<Sample> samples, string configFile, string[]? only, string folder)
		{
			var connections = JsonSerializer.Deserialize<Dictionary<string, string>>(await File.ReadAllTextAsync(configFile))!;
			var databases   = samples.SelectMany(s => s.Databases).Distinct().Where(d => only == null || only.Contains(d.Id)).ToList();

			var missing = databases.Where(d => !d.InProcess && !connections.ContainsKey(d.Id)).Select(d => $"{configFile} has no connection string for '{d.Id}'")
				.Concat((only ?? []).Except(databases.Select(d => d.Id)).Select(d => $"no sample uses the database '{d}'"))
				.ToList();

			if (missing.Count > 0)
				return missing;

			if (Directory.Exists(folder))
				Directory.Delete(folder, true);

			Directory.CreateDirectory(folder);

			var results = await Task.WhenAll(databases.Select(d => Task.Run(() =>
			{
				var connection = connections.GetValueOrDefault(d.Id) ?? InProcessConnection(d, folder);
				return new DatabaseRun(d, connection).Run(samples);
			})));

			return results.SelectMany(r => r).ToList();
		}

		static string InProcessConnection(Database database, string folder)
		{
			var file = Path.Combine(folder, database.Id + ".db");

			// without pooling the file can be deleted by the next run
			return database.Id == Db.SQLite ? $"Data Source={file};Pooling=False" : $"Data Source={file}";
		}
	}

	sealed class DatabaseRun(Database database, string connectionString)
	{
		readonly List<string> _errors = [];

		public IReadOnlyList<string> Run(IReadOnlyList<Sample> samples)
		{
			var selected = samples.Where(s => s.Databases.Contains(database) && !s.IsUnsupported(database)).ToList();

			try
			{
				ResetShop();

				foreach (var sample in selected)
				{
					try
					{
						Run(sample);
					}
					catch (Exception ex)
					{
						_errors.Add($"{sample.Id}: cannot be checked on {database.Name}: {ex.GetType().Name}: {ex.Message}");
					}
				}
			}
			catch (Exception ex)
			{
				// not a sample's failure: the shop could not be created or filled
				_errors.Add($"{database.Name}: {ex.GetType().Name}: {ex.Message}");
			}

			Console.WriteLine($"{database.Name}: {selected.Count} samples, {_errors.Count} errors");

			return _errors;
		}

		void Run(Sample sample)
		{
			var csharp = Run(sample, sample.CSharp, "C#");
			var fsharp = sample.FSharp == null ? null : Run(sample, sample.FSharp, "F#");

			if (csharp == null || fsharp == null)
				return;

			if (RowComparer.Difference(csharp.Rows, fsharp.Rows) is { } difference)
				_errors.Add($"{sample.Id}: C# and F# return different rows on {database.Name}: {difference}");

			if (RowComparer.Difference(csharp.Shop, fsharp.Shop) is { } change)
				_errors.Add($"{sample.Id}: C# and F# leave different tables on {database.Name}: {change}");
		}

		/// <param name="Rows">What the sample returned.</param>
		/// <param name="Shop">The shop's tables after a sample that runs commands, which can return rows and change data.</param>
		sealed record Result(IReadOnlyList<object> Rows, IReadOnlyList<object> Shop);

		// null: the sample failed, or was expected to
		Result? Run(Sample sample, SampleCode code, string language)
		{
			var issue    = sample.KnownIssue(database);
			var expected = SqlGenerator.Generate(code, database, sample.Settings.NoRows);
			var recorder = new Recorder();

			IReadOnlyList<object> rows;

			// a sample that runs its commands itself can change data, so each of its runs starts from the same shop
			var runsCommands = !typeof(IQueryable).IsAssignableFrom(code.Method.ReturnType);

			if (runsCommands)
				ResetShop();

			var before = code.Method.ReturnType == typeof(void) ? ReadShop() : null;

			try
			{
				using var db = SqlGenerator.CreateShop(code, database.Use(new DataOptions(), connectionString).UseInterceptor(recorder));

				rows = SqlGenerator.Run(code, db) is IEnumerable result ? result.Cast<object>().ToList() : [];
			}
			catch (DbException ex) when (issue != null && ex.Message.Contains(issue.Error, StringComparison.Ordinal))
			{
				if (runsCommands)
					ResetShop();

				return null;
			}
			catch (Exception ex)
			{
				_errors.Add($"{sample.Id}: {language} fails on {database.Name}: {ex.GetType().Name}: {ex.Message}\n{string.Join("\n", expected)}");

				if (runsCommands)
					ResetShop();

				return null;
			}

			if (issue != null)
				_errors.Add($"{sample.Id}: {database.Name} runs the {language} sample: remove the known issue {issue.Issue}");

			if (!expected.SequenceEqual(recorder.Commands))
				_errors.Add($"{sample.Id}: {language} sends other SQL to {database.Name} than the page shows\n--- shown\n{string.Join("\n", expected)}\n--- sent\n{string.Join("\n", recorder.Commands)}");

			if (rows.Count == 0 && code.Method.ReturnType != typeof(void))
				_errors.Add($"{sample.Id}: {language} returns no rows on {database.Name}, so nothing can be compared: change the sample or ShopData");

			if (!runsCommands)
				return new(rows, []);

			var shop = ReadShop();
			ResetShop();

			if (before != null && RowComparer.Difference(before, shop) == null)
				_errors.Add($"{sample.Id}: {language} changes nothing on {database.Name}, so nothing can be compared: change the sample or ShopData");

			return new(rows, shop);
		}

		ShopDb OpenShop() => new(database.Use(new DataOptions(), connectionString));

		void ResetShop()
		{
			using var db = OpenShop();

			Reset(db, ShopData.Categories, c => c.Id);
			Reset(db, ShopData.Products,   p => p.Id);
			Reset(db, ShopData.Customers,  c => c.Id);
			Reset(db, ShopData.Orders,     o => o.Id);
			Reset(db, ShopData.OrderItems, i => i.Id);
			Reset(db, ShopData.Stock,      s => s.ProductId);
		}

		void Reset<T>(ShopDb db, T[] rows, Func<T, int> getId)
			where T : class
		{
			db.DropTable<T>(throwExceptionIfNotExists: false);
			db.CreateTable<T>();

			// ClickHouse has no identity; of its copy modes only this one writes such a column
			if (database.Id == Db.ClickHouse)
				db.BulkCopy(new BulkCopyOptions { KeepIdentity = true, BulkCopyType = BulkCopyType.MultipleRows }, rows);
			else
				foreach (var row in rows)
					db.Insert(row);

			// the database assigns the ids, and the samples count on them
			var ids = db.GetTable<T>().ToList().Select(getId).Order().ToList();

			if (!ids.SequenceEqual(rows.Select(getId).Order()))
				throw new InvalidOperationException($"{typeof(T).Name} has other ids than ShopData: {string.Join(", ", ids)}");
		}

		IReadOnlyList<object> ReadShop()
		{
			using var db = OpenShop();

			return
			[
				.. db.Categories.ToList(),
				.. db.Products.ToList(),
				.. db.Customers.ToList(),
				.. db.Orders.ToList(),
				.. db.OrderItems.ToList(),
				.. db.Stock.ToList(),
			];
		}

		sealed class Recorder : CommandInterceptor
		{
			public List<string> Commands { get; } = [];

			public override DbCommand CommandInitialized(CommandEventData eventData, DbCommand command)
			{
				Commands.Add(command.CommandText);
				return command;
			}
		}
	}

	/// <summary>
	/// Compares the rows of the two versions in any order. Values are matched by name; by position when F# returns
	/// tuples, which have none.
	/// </summary>
	static class RowComparer
	{
		public static string? Difference(IReadOnlyList<object> csharp, IReadOnlyList<object> fsharp)
		{
			var byPosition = fsharp.Any(r => r is ITuple);
			var left       = Describe(csharp, byPosition);
			var right      = Describe(fsharp, byPosition);

			for (var i = 0; i < Math.Max(left.Count, right.Count); i++)
			{
				var l = i < left.Count  ? left[i]  : "(no row)";
				var r = i < right.Count ? right[i] : "(no row)";

				if (l != r)
					return $"{left.Count} and {right.Count} rows, the first difference is\n--- C#\n{l}\n--- F#\n{r}";
			}

			return null;
		}

		static List<string> Describe(IReadOnlyList<object> rows, bool byPosition)
			=> rows.Select(r => Describe(r, byPosition)).Order(StringComparer.Ordinal).ToList();

		static string Describe(object? row, bool byPosition)
		{
			if (row is ITuple tuple)
				return string.Join(" | ", Enumerable.Range(0, tuple.Length).Select(i => Format(tuple[i], byPosition)));

			if (row is null || IsValue(row.GetType()) || IsOption(row.GetType()))
				return Format(row, byPosition);

			var values = row
				.GetType()
				.GetProperties(BindingFlags.Instance | BindingFlags.Public)
				.Where(p => p.GetCustomAttribute<AssociationAttribute>() == null)
				.Select(p => (p.Name, Value: Format(p.GetValue(row), byPosition)));

			return byPosition
				? string.Join(" | ", values.Select(v => v.Value))
				: string.Join(" | ", values.OrderBy(v => v.Name, StringComparer.Ordinal).Select(v => $"{v.Name} = {v.Value}"));
		}

		static bool IsValue(Type type) => type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal) || type == typeof(DateTime);

		static bool IsOption(Type type) => type.IsGenericType && type.GetGenericTypeDefinition().FullName == "Microsoft.FSharp.Core.FSharpOption`1";

		static string Format(object? value, bool byPosition)
			=> value switch
			{
				null                                 => "NULL",
				string text                          => $"'{text}'",
				// 1.0 and 1.00 are one value
				decimal number                       => number.ToString("G29", CultureInfo.InvariantCulture),
				// the current time of the server, in any time zone: the two versions run one after the other
				DateTime date when date > DateTime.UtcNow.AddDays(-1) => "now",
				DateTime date                        => date.ToString("O", CultureInfo.InvariantCulture),
				Enum                                 => Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
				_ when IsOption(value.GetType())     => Format(value.GetType().GetProperty("Value")!.GetValue(value), byPosition),
				IFormattable formattable             => formattable.ToString(null, CultureInfo.InvariantCulture),
				bool                                 => value.ToString()!,
				IEnumerable rows                     => $"[{string.Join("; ", Describe(rows.Cast<object>().ToList(), byPosition))}]",
				_                                    => $"{{ {Describe(value, byPosition)} }}",
			};
	}
}
