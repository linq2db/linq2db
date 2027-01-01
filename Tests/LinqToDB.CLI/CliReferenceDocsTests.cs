using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

using LinqToDB.CommandLine;
using LinqToDB.CommandLine.Commands;
using LinqToDB.CommandLine.Options;
using LinqToDB.Naming;

using NUnit.Framework;

using Shouldly;

namespace Tests.LinqToDB.CLI
{
	/// <summary>
	/// The option reference on the documentation site (<c>docs/source/documentation/cli/reference</c>) is generated from
	/// the commands' metadata and committed. These tests fail when a page is out of date; run them with the
	/// <c>LINQ2DB_UPDATE_CLI_DOCS</c> environment variable set to write the pages.
	/// </summary>
	[TestFixture]
	public sealed class CliReferenceDocsTests
	{
		const string UpdateVariable = "LINQ2DB_UPDATE_CLI_DOCS";

		static readonly Lazy<string> _repoRoot = new(FindRepoRoot);

		static string CliDirectory => Path.Combine(_repoRoot.Value, "docs", "source", "documentation", "cli");

		static string ReferenceDirectory => Path.Combine(CliDirectory, "reference");

		static string FindRepoRoot()
		{
			for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
			{
				if (File.Exists(Path.Combine(dir.FullName, "linq2db.slnx")))
					return dir.FullName;
			}

			throw new InvalidOperationException($"linq2db.slnx not found above {AppContext.BaseDirectory}");
		}

		static IReadOnlyList<CliCommand> DocumentedCommands()
		{
			return new LinqToDBCliController().Commands
				.Where(c => !string.Equals(c.Name, "help", StringComparison.Ordinal))
				.ToList();
		}

		static IEnumerable<string> CommandNames
			=> DocumentedCommands()
				.Select(c => c.Name);

		static string NormalizeLineEndings(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

		[TestCaseSource(nameof(CommandNames))]
		public void ReferencePageIsUpToDate(string commandName)
		{
			var command = DocumentedCommands()
				.Single(c => string.Equals(c.Name, commandName, StringComparison.Ordinal));

			var expected = CliReferencePage.Render(command);
			var path     = Path.Combine(ReferenceDirectory, commandName + ".md");

			if (Environment.GetEnvironmentVariable(UpdateVariable) != null)
			{
				Directory.CreateDirectory(ReferenceDirectory);
				File.WriteAllText(path, expected);
			}

			var actual = File.Exists(path) ? NormalizeLineEndings(File.ReadAllText(path)) : null;

			actual.ShouldBe(
				expected,
				$"docs/source/documentation/cli/reference/{commandName}.md doesn't match the options of the '{commandName}' command. "
				+ $"Set the {UpdateVariable} environment variable to 1, run the {nameof(CliReferenceDocsTests)} tests, and commit the changed pages.");
		}

		[Test]
		public void EveryPageHasACommandAndEveryCommandIsInTheTableOfContents()
		{
			if (Environment.GetEnvironmentVariable(UpdateVariable) != null)
			{
				Directory.CreateDirectory(ReferenceDirectory);

				foreach (var file in Directory.GetFiles(ReferenceDirectory, "*.md"))
				{
					if (!CommandNames.Contains(Path.GetFileNameWithoutExtension(file), StringComparer.Ordinal))
						File.Delete(file);
				}

				// this test can run before ReferencePageIsUpToDate writes the page of a new command
				foreach (var command in DocumentedCommands())
					File.WriteAllText(Path.Combine(ReferenceDirectory, command.Name + ".md"), CliReferencePage.Render(command));
			}

			var commands = CommandNames
				.OrderBy(n => n, StringComparer.Ordinal)
				.ToArray();

			var pages = Directory
				.EnumerateFiles(ReferenceDirectory, "*.md")
				.Select(f => Path.GetFileNameWithoutExtension(f)!)
				.OrderBy(n => n, StringComparer.Ordinal)
				.ToArray();

			pages.ShouldBe(
				commands,
				"docs/source/documentation/cli/reference doesn't have exactly one page for every command. "
				+ $"Set the {UpdateVariable} environment variable to 1, run the {nameof(CliReferenceDocsTests)} tests, and commit the changed pages.");

			var toc = File.ReadAllText(Path.Combine(CliDirectory, "toc.yml"));

			foreach (var name in commands)
				toc.ShouldContain($"href: reference/{name}.md", customMessage: $"Add the '{name}' command to docs/source/documentation/cli/toc.yml, which is edited by hand.");
		}

		[Test]
		public void EveryOptionHasAHeadingAndAType()
		{
			foreach (var command in DocumentedCommands())
			{
				var lines = CliReferencePage
					.Render(command)
					.Split('\n');

				foreach (var option in command.AllOptions)
				{
					var heading = Array.IndexOf(lines, CliReferencePage.OptionHeading(option));

					heading.ShouldBeGreaterThan(-1, $"{command.Name}: {option.Name}");

					var type = lines
						.Skip(heading + 1)
						.TakeWhile(l => !l.StartsWith("##", StringComparison.Ordinal))
						.SingleOrDefault(l => l.StartsWith(CliReferencePage.TypePrefix, StringComparison.Ordinal));

					type
						.ShouldNotBeNull($"{command.Name}: {option.Name}")
						.Length
						.ShouldBeGreaterThan(CliReferencePage.TypePrefix.Length);
				}
			}
		}

		[TestCase("a|b",             @"a\|b")]
		[TestCase("<name>",          @"\<name\>")]
		[TestCase("@local",          @"\@local")]
		[TestCase("*x* and _y_",     @"\*x\* and \_y\_")]
		[TestCase("`code`",          @"\`code\`")]
		[TestCase("[x](y)",          @"\[x\](y)")]
		[TestCase(@"C:\temp",        @"C\:\\temp")]
		[TestCase("&amp;",           @"\&amp;")]
		[TestCase("http://x.y/z",    @"http\://x.y/z")]
		[TestCase("1. x, 2) y",      @"1\. x, 2) y")]
		[TestCase("- a-b --c",       @"\- a-b \-\-c")]
		[TestCase("don't (6.7): 1%", "don't (6.7): 1%")]
		public void SingleLineTextIsEscapedForMarkdown(string text, string expected)
		{
			CliReferencePage
				.Inline(text)
				.ShouldBe(expected);
		}

		[Test]
		public void TextWithLineBreaksIsKeptVerbatim()
		{
			CliReferencePage
				.Block("List<T> & `code`\r\n\r\n\t- @local\\*x*\r\n")
				.ShouldBe("<pre class=\"cli-help\">List&lt;T&gt; &amp; `code`\n\n\t- @local\\*x*</pre>");
		}

		[Test]
		public void InlineRejectsLineBreaks()
		{
			Assert.That(() => CliReferencePage.Inline("a\nb"), Throws.TypeOf<ArgumentException>());
		}
	}

	/// <summary>
	/// Renders the reference page of a CLI command. Metadata strings are never interpreted: a string without line breaks
	/// is escaped for markdown (<see cref="Inline"/>), a string with line breaks is shown as it is (<see cref="Block"/>).
	/// </summary>
	static class CliReferencePage
	{
		public const string TypePrefix = "- Type: ";

		// the id that docfx gives to the "Naming options" heading
		const string NamingSection = "naming-options";

		public static string Render(CliCommand command)
		{
			var page   = new StringBuilder();
			var naming = new List<(string JsonPath, NamingCliOption Option)>();

			Line(page, "---");
			Line(page, $"title: \"{command.Name} command\"");
			Line(page, "---");
			Line(page, "<!-- Generated from the options of the command by Tests/LinqToDB.CLI/CliReferenceDocsTests.cs, don't edit. -->");
			Line(page);
			Line(page, $"# {Inline(command.Name)} command");
			Line(page);
			Text(page, command.Help);
			Line(page, Block(("dotnet linq2db " + command.Name + " " + command.Template).TrimEnd()));
			Line(page);

			if (command.HasOptions && command.AllOptions.Any())
			{
				foreach (var option in command.GetOptionsWithoutCategory())
					Option(page, command, null, option, naming);

				foreach (var category in command.Categories)
				{
					Line(page, $"## {Inline(category.Name)}");
					Line(page);
					Text(page, category.Description);

					foreach (var option in command.GetCategoryOptions(category))
						Option(page, command, category, option, naming);
				}
			}
			else
			{
				Line(page, "This command has no options.");
				Line(page);
			}

			if (naming.Count > 0)
				NamingOptions(page, naming);

			if (command.Examples.Count > 0)
			{
				Line(page, "## Examples");
				Line(page);

				foreach (var example in command.Examples)
				{
					Text(page, example.Help);
					Line(page, Block(example.Command));
					Line(page);
				}
			}

			var text = page
				.ToString()
				.TrimEnd('\n');

			return text + "\n";
		}

		public static string OptionHeading(CliOption option) => "### " + Inline(OptionName(option));

		static string OptionName(CliOption option) => option.AllowInCli ? "--" + option.Name : option.Name;

		static string OptionLink(CliOption option) => $"[{Inline(OptionName(option))}](#{Anchor(option)})";

		static string Anchor(CliOption option) => "option-" + option.Name;

		static void Option(StringBuilder page, CliCommand command, OptionCategory? category, CliOption option, List<(string, NamingCliOption)> naming)
		{
			var jsonPath = category != null ? category.JsonProperty + "." + option.Name : option.Name;

			Line(page, $"<a id=\"{Anchor(option)}\"></a>");
			Line(page);
			Line(page, OptionHeading(option));
			Line(page);
			Text(page, option.Help);

			if (option.ShortName != null)
				Line(page, $"- Short name: {Code("-" + option.ShortName)}");

			Line(page, TypePrefix + TypeName(command, option) + (option.Required ? ", required" : string.Empty));

			if (command.SupportsJSON)
			{
				Line(page, option.AllowInJson ? $"- JSON property: {Code(jsonPath)}" : "- Not allowed in JSON");

				if (!option.AllowInCli)
					Line(page, "- Not allowed on the command line");
			}

			if (command.GetIncompatibleOptions(option) is { } incompatible)
				Line(page, $"- Cannot be used with {string.Join(", ", incompatible.Select(OptionLink))}");

			if (option.Languages != TargetLanguages.All)
				Line(page, $"- {Languages(option)}");

			if (option is NamingCliOption namingOption)
			{
				naming.Add((jsonPath, namingOption));
				Line(page, $"- Properties and defaults: [Naming options](#{NamingSection})");
				Line(page);
				return;
			}

			if (!option.Required)
				Defaults(page, option);

			Line(page);

			if (option is StringEnumCliOption enumOption)
			{
				Line(page, "Values:");
				Line(page);

				foreach (var value in enumOption.Values)
					Line(page, $"- {Code(value.Value)}: {Inline(value.Help)}");

				Line(page);
			}

			if (option.DetailedHelp != null)
				Text(page, option.DetailedHelp);

			Examples(page, "Command line examples:", option.Examples);
			Examples(page, "JSON examples:",         option.JsonExamples);
		}

		static void Examples(StringBuilder page, string title, string[]? examples)
		{
			if (examples == null)
				return;

			Line(page, title);
			Line(page);

			foreach (var example in examples)
			{
				Line(page, Block(example));
				Line(page);
			}
		}

		static void Defaults(StringBuilder page, CliOption option)
		{
			var (values, t4Values) = option switch
			{
				BooleanCliOption o          => ([o.Default ? "true" : "false"], [o.T4Default ? "true" : "false"]),
				StringCliOption o           => (o.Default ?? [], o.T4Default ?? []),
				StringEnumCliOption o       => (ValuesWhere(o, v => v.Default), ValuesWhere(o, v => v.T4Default)),
				ImportCliOption             or
				ObjectNameFilterCliOption   or
				StringDictionaryCliOption   => ([], Array.Empty<string>()),
				_                           => throw new InvalidOperationException($"Unknown option class {option.GetType()}"),
			};

			if (values.Length > 0)
				Line(page, $"- Default: {string.Join(", ", values.Select(Code))}");

			// the T4 mode is an option of the scaffold command, elsewhere both defaults are always the same
			if (!values.SequenceEqual(t4Values, StringComparer.Ordinal))
				Line(page, $"- Default in T4 mode: {(t4Values.Length > 0 ? string.Join(", ", t4Values.Select(Code)) : "none")}");

			static string[] ValuesWhere(StringEnumCliOption option, Func<StringEnumOption, bool> isDefault)
				=> option.Values
					.Where(isDefault)
					.Select(v => v.Value)
					.ToArray();
		}

		static string TypeName(CliCommand command, CliOption option)
		{
			var type = option.Type switch
			{
				OptionType.Boolean              => "true or false",
				OptionType.String               => "string",
				OptionType.StringEnum           => "one of the values below",
				OptionType.JSONImport           => "path to a file",
				OptionType.DatabaseObjectFilter => "name, or an object with a name or a regular expression in JSON",
				OptionType.Naming               => "object",
				OptionType.StringDictionary     => "comma-separated list of name=value pairs (an object in JSON)",

				_ => throw new InvalidOperationException($"Unknown option type {option.Type}"),
			};

			if (!option.AllowMultiple || option.Type == OptionType.StringDictionary)
				return type;

			var list = command.SupportsJSON && option.AllowInJson ? "comma-separated list (an array in JSON)" : "comma-separated list";

			return option.Type == OptionType.StringEnum ? list + " of the values below" : list + "; each item is a " + type;
		}

		static string Languages(CliOption option)
		{
			return option.Languages switch
			{
				TargetLanguages.CSharp when option.FSharpValueText != null => $"C\\# only; F\\# accepts only {Code(option.FSharpValueText)}",
				TargetLanguages.CSharp                                     => "C\\# only",
				TargetLanguages.FSharp                                     => "F\\# only",
				_                                                          => throw new InvalidOperationException($"Unknown languages {option.Languages}"),
			};
		}

		// All naming options have the same properties, so their help is shown once and the defaults go to one table
		static void NamingOptions(StringBuilder page, List<(string JsonPath, NamingCliOption Option)> options)
		{
			var first = options[0].Option;

			foreach (var (_, option) in options)
			{
				if (!string.Equals(option.DetailedHelp, first.DetailedHelp, StringComparison.Ordinal))
					throw new InvalidOperationException($"Help of naming option '{option.Name}' is not the common one: the reference shows only one text for all naming options");

				if (!GenericExamples(option).SequenceEqual(GenericExamples(first), StringComparer.Ordinal))
					throw new InvalidOperationException($"Examples of naming option '{option.Name}' are not the common ones: the reference shows only one set of examples for all naming options");
			}

			Line(page, "## Naming options");
			Line(page);

			if (first.DetailedHelp != null)
				Text(page, first.DetailedHelp);

			Examples(page, "JSON examples:", first.JsonExamples);

			Line(page, "Defaults of every naming option. A property that is not listed is off: `none`, `false` or not set.");
			Line(page);
			Line(page, "| Option | Default | Default in T4 mode |");
			Line(page, "| --- | --- | --- |");

			foreach (var (_, option) in options)
				Line(page, $"| {OptionLink(option)} | {NamingDefaults(option.Default)} | {NamingDefaults(option.T4Default)} |");

			Line(page);

			static IEnumerable<string> GenericExamples(NamingCliOption option)
				=> (option.JsonExamples ?? [])
					.Select(e => e.Replace($"\"{option.Name}\"", "\"\"", StringComparison.Ordinal));
		}

		static string NamingDefaults(NormalizationOptions? options)
		{
			if (options == null)
				return "none";

			var properties = new List<string>();

			var casing = options.Casing switch
			{
				NameCasing.None                  => null,
				NameCasing.Pascal                => "pascal_case",
				NameCasing.CamelCase             => "camel_case",
				NameCasing.SnakeCase             => "snake_case",
				NameCasing.LowerCase             => "lower_case",
				NameCasing.UpperCase             => "upper_case",
				NameCasing.T4CompatPluralized    => "t4_pluralized",
				NameCasing.T4CompatNonPluralized => "t4",
				_                                => throw new InvalidOperationException($"Unknown casing {options.Casing}"),
			};

			var pluralization = options.Pluralization switch
			{
				Pluralization.None                  => null,
				Pluralization.Singular              => "singular",
				Pluralization.Plural                => "plural",
				Pluralization.PluralIfLongerThanOne => "plural_multiple_characters",
				_                                   => throw new InvalidOperationException($"Unknown pluralization {options.Pluralization}"),
			};

			var transformation = options.Transformation switch
			{
				NameTransformation.None              => null,
				NameTransformation.Association       => "association",
				NameTransformation.SplitByUnderscore => "split_by_underscore",
				_                                    => throw new InvalidOperationException($"Unknown transformation {options.Transformation}"),
			};

			Add("case",                             casing);
			Add("pluralization",                    pluralization);
			Add("prefix",                           options.Prefix);
			Add("suffix",                           options.Suffix);
			Add("transformation",                   transformation);
			Add("pluralize_if_ends_with_word_only", options.PluralizeOnlyIfLastWordIsText ? "true" : null);
			Add("ignore_all_caps",                  options.DontCaseAllCaps ? "true" : null);
			Add("max_uppercase_word_length",        options.MaxUpperCaseWordLength > 1 ? options.MaxUpperCaseWordLength.ToString(CultureInfo.InvariantCulture) : null);

			return properties.Count > 0 ? string.Join("<br>", properties) : "all off";

			void Add(string name, string? value)
			{
				if (value != null)
					properties.Add($"{Inline(name)}: {Code(value)}");
			}
		}

		static void Text(StringBuilder page, string text)
		{
			Line(page, text.Contains('\n', StringComparison.Ordinal) ? Block(text) : Inline(text));
			Line(page);
		}

		static string Code(string text) => $"<code>{Inline(text)}</code>";

		/// <summary>
		/// Escapes punctuation that markdown can interpret, so that it shows a single line of text as it is written.
		/// </summary>
		public static string Inline(string text)
		{
			if (text.Contains('\n', StringComparison.Ordinal))
				throw new ArgumentException($"Text with line breaks: {text}", nameof(text));

			var result = new StringBuilder(text.Length);

			for (var i = 0; i < text.Length; i++)
			{
				if (NeedsEscape(text, i))
					result.Append('\\');

				result.Append(text[i]);
			}

			return result.ToString();
		}

		// Names the characters that are harmless in their place; any other punctuation is escaped
		static bool NeedsEscape(string text, int index)
		{
			var ch = text[index];

			if (!char.IsAscii(ch) || !(char.IsPunctuation(ch) || char.IsSymbol(ch)))
				return false;

			var before = text
				.AsSpan(0, index)
				.TrimStart();

			var next = index + 1 < text.Length ? text[index + 1] : ' ';

			return ch switch
			{
				',' or ';' or '\'' or '"' or '%' or '?' or '/' or '(' => false,
				// "1. text" and "1) text" start a list
				'.' or ')'                                            => before.Length > 0 && before.TrimStart("0123456789").Length == 0,
				// "- text" starts a list, "--" can become a dash
				'-'                                                   => before.Length == 0 || before[^1] == '-' || next == '-',
				// links and emoji
				':'                                                   => next != ' ',
				_                                                     => true,
			};
		}

		/// <summary>
		/// Shows text as it is written, with its line breaks and indentation.
		/// </summary>
		public static string Block(string text)
		{
			var lines = text
				.Replace("\r\n", "\n", StringComparison.Ordinal)
				.Trim('\n')
				.Replace("&", "&amp;", StringComparison.Ordinal)
				.Replace("<", "&lt;",  StringComparison.Ordinal)
				.Replace(">", "&gt;",  StringComparison.Ordinal);

			return $"<pre class=\"cli-help\">{lines}</pre>";
		}

		static void Line(StringBuilder page, string text = "")
			=> page
				.Append(text)
				.Append('\n');
	}
}
