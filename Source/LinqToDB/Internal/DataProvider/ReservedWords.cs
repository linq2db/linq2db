using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using LinqToDB.Internal.SqlQuery;

namespace LinqToDB.Internal.DataProvider
{
	public static class ReservedWords
	{
		static ReservedWords()
		{
			_reservedWords[string.Empty]               = _reservedWordsAll;
			_reservedWords[ProviderName.PostgreSQL]    = _reservedWordsPostgres;
			_reservedWords[ProviderName.Oracle]        = _reservedWordsOracle;
			_reservedWords[ProviderName.Firebird]      = _reservedWordsFirebird;
			_reservedWords[ProviderName.Informix]      = _reservedWordsInformix;
			_reservedWords[ProviderName.Ydb]           = _reservedWordsYdb;

			_reservedTableAliases[ProviderName.Informix] = _reservedTableAliasesInformix;

			var assembly = typeof(SelectQuery).Assembly;
			var name = assembly.GetManifestResourceNames().Single(_ => _.EndsWith("ReservedWords.txt", StringComparison.Ordinal));

			using (var stream = assembly.GetManifestResourceStream(name)!)
			using (var reader = new StreamReader(stream))
			{
				string? s;
				while ((s = reader.ReadLine()) != null)
				{
					if (!s.StartsWith('#'))
					{
						_reservedWordsAll     .Add(s);
						_reservedWordsInformix.Add(s);
						_reservedWordsYdb     .Add(s);
					}
				}
			}

			name = assembly.GetManifestResourceNames().Single(_ => _.EndsWith("ReservedWordsPostgres.txt", StringComparison.Ordinal));

			using (var stream = assembly.GetManifestResourceStream(name)!)
			using (var reader = new StreamReader(stream))
			{
				string? s;
				while ((s = reader.ReadLine()) != null)
				{
					if (!s.StartsWith('#'))
					{
						_reservedWordsPostgres.Add(s);
						_reservedWordsAll     .Add(s);
					}
				}
			}

			name = assembly.GetManifestResourceNames().Single(_ => _.EndsWith("ReservedWordsOracle.txt", StringComparison.Ordinal));

			using (var stream = assembly.GetManifestResourceStream(name)!)
			using (var reader = new StreamReader(stream))
			{
				string? s;
				while ((s = reader.ReadLine()) != null)
				{
					if(!s.StartsWith('#'))
					{
						_reservedWordsOracle.Add(s);
						_reservedWordsAll   .Add(s);
					}
				}
			}

			name = assembly.GetManifestResourceNames().Single(_ => _.EndsWith("ReservedWordsFirebird.txt", StringComparison.Ordinal));

			using (var stream = assembly.GetManifestResourceStream(name)!)
			using (var reader = new StreamReader(stream))
			{
				string? s;
				while ((s = reader.ReadLine()) != null)
				{
					if (!s.StartsWith('#'))
					{
						_reservedWordsFirebird.Add(s);
						_reservedWordsAll     .Add(s);
					}
				}
			}

			name = assembly.GetManifestResourceNames().Single(_ => _.EndsWith("ReservedWordsInformix.txt", StringComparison.Ordinal));

			using (var stream = assembly.GetManifestResourceStream(name)!)
			using (var reader = new StreamReader(stream))
			{
				string? s;
				while ((s = reader.ReadLine()) != null)
				{
					if (!s.StartsWith('#'))
						_reservedTableAliasesInformix.Add(s);
				}
			}

			_reservedWordsYdb     .Add("enum");

			_reservedWordsInformix.Add("item");
			_reservedWordsAll     .Add("item");
		}

		static readonly HashSet<string> _reservedWordsAll      = new (StringComparer.OrdinalIgnoreCase);
		static readonly HashSet<string> _reservedWordsPostgres = new (StringComparer.OrdinalIgnoreCase);
		static readonly HashSet<string> _reservedWordsOracle   = new (StringComparer.OrdinalIgnoreCase);
		static readonly HashSet<string> _reservedWordsFirebird = new (StringComparer.OrdinalIgnoreCase);
		static readonly HashSet<string> _reservedWordsInformix = new (StringComparer.OrdinalIgnoreCase);
		static readonly HashSet<string> _reservedWordsYdb      = new (StringComparer.OrdinalIgnoreCase);

		static readonly ConcurrentDictionary<string,HashSet<string>> _reservedWords = new (StringComparer.OrdinalIgnoreCase);

		// Words reserved only as a table alias; they are not in the reserved words of the provider, so they are not quoted as
		// column names.
		static readonly HashSet<string> _reservedTableAliasesInformix = new (StringComparer.OrdinalIgnoreCase);

		static readonly ConcurrentDictionary<string,HashSet<string>> _reservedTableAliases = new (StringComparer.OrdinalIgnoreCase);

		public static bool IsReserved(string word, string? providerName = null)
		{
			if (providerName == null)
				return _reservedWordsAll.Contains(word);

			if (!_reservedWords.TryGetValue(providerName, out var words))
				words = _reservedWordsAll;

			return words.Contains(word);
		}

		public static void Add(string word, string? providerName = null)
		{
			lock (_reservedWordsAll)
				_reservedWordsAll.Add(word);

			if (providerName == null)
				return;

			var set = _reservedWords.GetOrAdd(providerName, static _ => new HashSet<string>(StringComparer.OrdinalIgnoreCase));

			lock (set)
				set.Add(word);
		}

		/// <summary>
		/// Returns <see langword="true"/> if <paramref name="word"/> must be quoted when used as a table alias for the given provider.
		/// </summary>
		/// <param name="word">Table alias.</param>
		/// <param name="providerName">Provider name.</param>
		public static bool IsReservedTableAlias(string word, string providerName)
		{
			return _reservedTableAliases.TryGetValue(providerName, out var words) && words.Contains(word);
		}

		/// <summary>
		/// Adds a word that must be quoted when used as a table alias for the given provider.
		/// </summary>
		/// <param name="word">Word to add.</param>
		/// <param name="providerName">Provider name.</param>
		public static void AddTableAlias(string word, string providerName)
		{
			var set = _reservedTableAliases.GetOrAdd(providerName, static _ => new HashSet<string>(StringComparer.OrdinalIgnoreCase));

			lock (set)
				set.Add(word);
		}
	}
}
