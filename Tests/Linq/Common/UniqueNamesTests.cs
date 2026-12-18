using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

using LinqToDB.Internal.Common;

using NUnit.Framework;

using Shouldly;

namespace Tests.Common
{
	[TestFixture]
	public class UniqueNamesTests : TestBase
	{
		sealed class NamedItem
		{
			public string? Name;
			public string? Default;
		}

		// Utils.MakeUniqueNames before the digit-less counter, kept as the oracle
		static void ProbingFromZero(
			IEnumerable<NamedItem>                  items,
			Func<string, bool>                      validatorFunc,
			StringComparer?                         comparer)
		{
			HashSet<string>?         currentNames    = null;
			Dictionary<string, int>? currentCounters = null;

			foreach (var item in items)
			{
				var name = item.Name;
				if (!string.IsNullOrEmpty(name) && currentNames?.Contains(name!) != true && validatorFunc(name!))
				{
					currentNames ??= new HashSet<string>(comparer);
					currentNames.Add(name!);
					item.Name = name;
					continue;
				}

				currentNames    ??= new HashSet<string>(comparer);
				currentCounters ??= new Dictionary<string, int>(comparer);

				name = item.Default;

				if (string.IsNullOrEmpty(name)) name = item.Name;
				if (string.IsNullOrEmpty(name)) name = "t";

				var digitCount = 0;

				while (char.IsDigit(name![name.Length - 1 - digitCount]))
				{
					++digitCount;
				}

				var startDigit = 0;
				if (digitCount > 0)
				{
					digitCount = Math.Min(6, digitCount);

					var prevName = name;

					name = name.Remove(name.Length - digitCount);

					if (!currentCounters.TryGetValue(name, out startDigit))
					{
#if NET
						startDigit = int.Parse(prevName.AsSpan(prevName.Length - digitCount, digitCount), NumberStyles.Integer, NumberFormatInfo.InvariantInfo);
#else
						startDigit = int.Parse(prevName.Substring(prevName.Length - digitCount, digitCount), NumberStyles.Integer, NumberFormatInfo.InvariantInfo);
#endif
					}
				}

				string newName;

				do
				{
					newName = name + startDigit.ToString(CultureInfo.InvariantCulture);
					++startDigit;
				} while (currentNames.Contains(newName) || !validatorFunc(newName));

				item.Name = newName;
				currentNames.Add(newName);

				currentCounters.Remove(name);
				currentCounters.Add(name, startDigit);
			}
		}

		static readonly string?[] _names    = [null, "", "t", "T", "t0", "t1", "t2", "t10", "cte", "CTE", "cte0", "CTE_1", "x", "x0"];
		static readonly string?[] _defaults = [null, "t", "T", "t1", "t2", "t10", "cte", "CTE_1", "x", "x5"];

		static List<NamedItem> RandomItems(Random random, int count)
		{
			var items = new List<NamedItem>(count);

			for (var i = 0; i < count; i++)
				items.Add(new NamedItem { Name = _names[random.Next(_names.Length)], Default = _defaults[random.Next(_defaults.Length)] });

			return items;
		}

		[Test]
		public void DigitLessCounterGivesTheNamesOfProbingFromZero([Values] bool ignoreCase, [Values] bool refuseSome)
		{
			var comparer = ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
			var refused  = new HashSet<string>(comparer) { "t3", "x0", "cte2" };
			var random   = new Random(20261119);

			bool Validator(string name) => !refuseSome || !refused.Contains(name);

			for (var run = 0; run < 200; run++)
			{
				var items    = RandomItems(random, 60);
				var expected = items
					.Select(i => new NamedItem { Name = i.Name, Default = i.Default })
					.ToList();

				ProbingFromZero(expected, Validator, comparer);

				Utils.MakeUniqueNames(items, null, (n, _) => Validator(n), i => i.Name, (i, n, _) => i.Name = n, i => i.Default, comparer);

				items.Select(i => i.Name)
					.ShouldBe(expected.Select(i => i.Name), $"run {run}");
			}
		}

		[Test]
		public void DigitLessAndDigitDefaultsOverOneBaseKeepTheirNames()
		{
			var items    = new[] { "t5", "t", "t1", "t", "t2", "t", "t1" }
				.Select(d => new NamedItem { Default = d })
				.ToList();
			var expected = items
				.Select(i => new NamedItem { Name = i.Name, Default = i.Default })
				.ToList();

			ProbingFromZero(expected, _ => true, StringComparer.Ordinal);

			Utils.MakeUniqueNames(items, null, (_, _) => true, i => i.Name, (i, n, _) => i.Name = n, i => i.Default, StringComparer.Ordinal);

			items.Select(i => i.Name)
				.ShouldBe(expected.Select(i => i.Name));
		}

		[Test, SkipCI, Performance]
		public void SameDigitLessDefaultIsMadeUniqueInLinearTime()
		{
			var items = Enumerable.Range(0, 100_000)
				.Select(_ => new NamedItem { Default = "cte" })
				.ToList();

			var stopwatch = Stopwatch.StartNew();

			Utils.MakeUniqueNames(items, null, (_, _) => true, i => i.Name, (i, n, _) => i.Name = n, i => i.Default, StringComparer.OrdinalIgnoreCase);

			stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(1));
		}
	}
}
