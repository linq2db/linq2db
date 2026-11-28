using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

using LinqToDB.Analyzers;
using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.DataProvider;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.Remote;

namespace LinqToDB.Internal.Remote
{
	/// <summary>
	/// Rules applied to one request from an untrusted client.
	/// </summary>
	public sealed class RemoteQueryPolicy
	{
		const int MaxRejections = 100;

		static readonly HashSet<string> _coreLibraryNames = new(StringComparer.OrdinalIgnoreCase)
		{
			"mscorlib", "netstandard", "System.Private.CoreLib", "System.Runtime",
		};

		internal static bool IsCoreLibraryName(string name) => _coreLibraryNames.Contains(name);

		// LinqToDB.FSharp maps F# options as nullable columns. Only these generic definitions of FSharp.Core are accepted; their
		// type argument resolves through the same rules, as an array element does.
		const string FSharpCoreName = "FSharp.Core";

		static readonly HashSet<string> _optionTypeNames = new(StringComparer.Ordinal)
		{
			"Microsoft.FSharp.Core.FSharpOption`1", "Microsoft.FSharp.Core.FSharpValueOption`1",
		};

		sealed class UnresolvedType(string name)
		{
			public string Name { get; } = name;
		}

		/// <summary>
		/// A closed generic or array type named by a request, split into its parts and not yet built: building it would add a
		/// type to the process for good, so it is built only once a use admits it.
		/// </summary>
		sealed class ConstructedTypeEntry
		{
			ConstructedTypeEntry(string name, Type? definition, object?[] arguments, object? element, int rank)
			{
				Name       = name;
				Definition = definition;
				Arguments  = arguments;
				Element    = element;
				Rank       = rank;
			}

			public static ConstructedTypeEntry Generic(string name, Type definition, object?[] arguments) => new(name, definition, arguments, null, 0);
			public static ConstructedTypeEntry Array  (string name, object element, int rank)              => new(name, null, [], element, rank);

			public string    Name       { get; }
			public Type?     Definition { get; }
			public object?[] Arguments  { get; }
			public object?   Element    { get; }
			public int       Rank       { get; }
			public bool      IsArray    => Definition == null;

			/// <summary>The type, once a use admitted it.</summary>
			public Type?     Type       { get; set; }
		}

		/// <summary>
		/// The part of a policy that depends only on the provider, the mapping schema and the service's assemblies, not on the
		/// request. Built once and shared by every request with the same inputs.
		/// </summary>
		internal sealed record Shared(
			MappingSchema                                                   Schema,
			Dictionary<string,Assembly>                                     NameAssemblies,
			HashSet<Assembly>                                               EntityAssemblies,
			HashSet<Assembly>                                               BuilderAssemblies,
			HashSet<Type>                                                   DefinedTypes,
			string?                                                         Provider,
			SqlTextSources                                                  Sources,
			Assembly                                                        DriverAssembly,
			SqlTextQuoting.Dialect                                          Dialect,
			Type                                                            ProviderType,
			Dictionary<Type, (string Key, SqlExtensionArgumentRole Role)[]> BuilderRoles,
			Assembly?                                                       OptionAssembly,
			bool                                                            NormalizesParameterNames,
			// generic and array types the schema registers as scalars: a request naming one gets the existing type
			HashSet<Type>                                                   ConstructedScalars,
			// member types of the mapped entities: the types a column may have
			Lazy<HashSet<Type>>                                             ConstructedMemberTypes);

		readonly MappingSchema              _schema;
		readonly Dictionary<string,Assembly> _nameAssemblies;
		readonly HashSet<Assembly>          _entityAssemblies;
		readonly HashSet<Assembly>          _builderAssemblies;
		readonly HashSet<Type>              _definedTypes;
		readonly string?                    _provider;
		readonly string?                    _configuration;
		readonly List<RemoteRejection>      _rejections = new();

		bool _isTruncated;

		readonly SqlTextCatalog                                                        _catalog;
		readonly SqlTextSources                                                        _sources;
		readonly Assembly                                                              _driverAssembly;
		readonly SqlTextQuoting.Dialect                                                _dialect;
		readonly Type                                                                  _providerType;

		readonly Dictionary<Type, (string Key, SqlExtensionArgumentRole Role)[]>       _builderRoles;
		readonly Assembly?                                                             _optionAssembly;
		readonly bool                                                                  _normalizesParameterNames;
		readonly IDataProvider                                                         _dataProvider;
		readonly DataOptions                                                           _options;
		readonly HashSet<Type>                                                         _constructedScalars;
		readonly Lazy<HashSet<Type>>                                                   _constructedMemberTypes;

		RemoteQueryPolicy(DataConnection connection, Shared shared, string? configuration, SqlTextCatalog catalog)
		{
			_constructedScalars     = shared.ConstructedScalars;
			_constructedMemberTypes = shared.ConstructedMemberTypes;
			_dataProvider = connection.DataProvider;
			_options      = connection.Options;
			_normalizesParameterNames = shared.NormalizesParameterNames;
			_optionAssembly    = shared.OptionAssembly;
			_builderRoles      = shared.BuilderRoles;
			_providerType      = shared.ProviderType;
			_dialect           = shared.Dialect;
			_driverAssembly    = shared.DriverAssembly;
			_sources           = shared.Sources;
			_schema            = shared.Schema;
			_entityAssemblies  = shared.EntityAssemblies;
			_builderAssemblies = shared.BuilderAssemblies;
			_definedTypes      = shared.DefinedTypes;
			_provider          = shared.Provider;
			_nameAssemblies    = shared.NameAssemblies;
			_catalog           = catalog;
			_configuration     = configuration;
		}

		/// <summary>Creates the policy for a request served by <paramref name="connection"/>.</summary>
		/// <param name="connection">Server connection handling the request.</param>
		/// <param name="mappingAssemblies">Assemblies registered by the host for entity, enum and builder types.</param>
		/// <param name="configuration">Connection configuration requested by the client.</param>
		/// <param name="catalog">Host-maintained SQL text. When <see langword="null"/>, no host text is accepted.</param>
		/// <param name="sqlTextAssemblies">Assemblies whose SQL text catalogs are read; none of their types are accepted.</param>
		/// <returns>Policy instance. An instance collects the violations of a single request.</returns>
		public static RemoteQueryPolicy Create(DataConnection connection, IEnumerable<Assembly> mappingAssemblies, string? configuration, SqlTextCatalog? catalog = null, IEnumerable<Assembly>? sqlTextAssemblies = null)
		{
			return new RemoteQueryPolicy(connection, CreateShared(connection, mappingAssemblies, sqlTextAssemblies), configuration, catalog ?? new SqlTextCatalog());
		}

		/// <summary>Creates the policy for one request from a <see cref="Shared"/> part built for the same provider, schema and assemblies.</summary>
		internal static RemoteQueryPolicy Create(DataConnection connection, Shared shared, string? configuration, SqlTextCatalog catalog)
		{
			return new RemoteQueryPolicy(connection, shared, configuration, catalog);
		}

		/// <summary>
		/// Gets the text of the identity expression the server's SQL builder writes for <paramref name="table"/>, with the
		/// sequence the server mapping gives its identity column: a client builds it the same way before sending an insert.
		/// </summary>
		internal string? GetIdentityExpressionText(SqlTable table, EntityDescriptor descriptor)
		{
			var sequence = descriptor.Columns.FirstOrDefault(static c => c.IsIdentity)?.SequenceName;

			if (sequence == null)
				return null;

			// the request's sequence names are dropped on deserialization; the copy carries the server's
			var serverTable = new SqlTable(table) { SequenceAttributes = [sequence] };

			return _dataProvider.CreateSqlBuilder(_schema, _options).GetIdentityExpression(serverTable) switch
			{
				SqlFragment   { Parameters.Length: 0 } fragment   => fragment.Expr,
				SqlExpression { Parameters.Length: 0 } expression => expression.Expr,
				_                                                 => null,
			};
		}

		internal static Shared CreateShared(DataConnection connection, IEnumerable<Assembly> mappingAssemblies, IEnumerable<Assembly>? sqlTextAssemblies)
		{
			var mapping          = mappingAssemblies.ToList();
			var providerAssembly = connection.DataProvider.GetType().Assembly;

			var nameAssemblies = new Dictionary<string,Assembly>(StringComparer.OrdinalIgnoreCase);

			foreach (var assembly in new[] { typeof(object).Assembly, typeof(DataConnection).Assembly, providerAssembly, connection.DataProvider.DataReaderType.Assembly }
				.Concat(mapping)
				.Concat(connection.MappingSchema.GetRegisteredScalarTypes().Select(static t => t.Assembly)))
			{
				if (assembly.GetName().Name is { } name)
					nameAssemblies.TryAdd(name, assembly);
			}

			// a catalog-only assembly supplies text, never builder roles
			var builderRoles = new Dictionary<Type, (string Key, SqlExtensionArgumentRole Role)[]>();

			foreach (var assembly in new[] { providerAssembly }.Concat(mapping))
				foreach (var pair in SqlTextCatalog.GetBuilderRoles(assembly))
					builderRoles.TryAdd(pair.Key, pair.Value);

			return new Shared(
				Schema            : connection.MappingSchema,
				NameAssemblies    : nameAssemblies,
				EntityAssemblies  : [.. mapping],
				BuilderAssemblies : [.. mapping, typeof(DataConnection).Assembly, providerAssembly],
				DefinedTypes      : [.. connection.MappingSchema.GetDefinedTypes()],
				Provider          : connection.DataProvider.Name,
				Sources           : GetTextSources(connection, mapping, sqlTextAssemblies),
				DriverAssembly    : connection.DataProvider.DataReaderType.Assembly,
				Dialect           : GetDialect(connection),
				ProviderType      : connection.DataProvider.GetType(),
				BuilderRoles      : builderRoles,
				// only an already loaded FSharp.Core: a server that maps F# options has loaded it, and nothing is loaded here
				OptionAssembly    : AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(static a => string.Equals(a.GetName().Name, FSharpCoreName, StringComparison.Ordinal)),
				NormalizesParameterNames : HasLibraryParameterNormalizer(connection.DataProvider),
				ConstructedScalars       : [.. connection.MappingSchema.GetRegisteredScalarTypes().Where(static t => t.IsGenericType || t.IsArray)],
				ConstructedMemberTypes   : new(() => GetConstructedMemberTypes(mapping, connection.MappingSchema.GetDefinedTypes()), System.Threading.LazyThreadSafetyMode.ExecutionAndPublication));
		}

		// the types the entities' public fields and properties already have
		static HashSet<Type> GetConstructedMemberTypes(IEnumerable<Assembly> assemblies, IEnumerable<Type> definedTypes)
		{
			var result = new HashSet<Type>();

			foreach (var type in assemblies.SelectMany(GetLoadableTypes).Concat(definedTypes))
			{
				if (type.ContainsGenericParameters)
					continue;

				MemberInfo[] members;

				try
				{
					members = type.GetMembers(BindingFlags.Public | BindingFlags.Instance);
				}
				catch (Exception ex) when (ex is TypeLoadException or FileNotFoundException or FileLoadException or BadImageFormatException)
				{
					continue;
				}

				foreach (var member in members)
				{
					Type? memberType;

					// a member typed in an assembly this process cannot load (a driver for another platform, as x64-only
					// Oracle.DataAccess in an x86 process) fails when its type is read: no request can construct that type
					try
					{
						memberType = member switch
						{
							PropertyInfo property => property.PropertyType,
							FieldInfo    field    => field.FieldType,
							_                     => null,
						};
					}
					catch (Exception ex) when (ex is TypeLoadException or FileNotFoundException or FileLoadException or BadImageFormatException)
					{
						continue;
					}

					if (memberType is { ContainsGenericParameters: false })
						result.Add(memberType);
				}
			}

			return result;

			static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
			{
				try
				{
					return assembly.GetTypes();
				}
				catch (ReflectionTypeLoadException ex)
				{
					return ex.Types.Where(static t => t != null)!;
				}
			}
		}

		// the normalizer decides the rendered names, not the provider type: a provider derived outside the library keeps the
		// library's normalizer unless it overrides it, and renaming here would then make its SQL differ from a direct query's
		static bool HasLibraryParameterNormalizer(IDataProvider provider)
		{
			if (provider.GetType().Assembly == typeof(DataConnection).Assembly)
				return true;

			try
			{
				return provider.GetQueryParameterNormalizer().GetType().Assembly == typeof(DataConnection).Assembly;
			}
			// a provider without parameters (ClickHouse) renders no names
			catch (NotSupportedException)
			{
				return true;
			}
		}

		/// <summary>
		/// Whether the provider's own parameter normalizer gives every parameter a name of ASCII letters, digits and underscores:
		/// a library UniqueParametersNormalizer does, and a NoopQueryParametersNormalizer provider renders no names.
		/// </summary>
		internal bool NormalizesParameterNames => _normalizesParameterNames;

		/// <summary>Gets the argument roles the provider or a mapping assembly declares for one of its own extension builders.</summary>
		internal bool TryGetBuilderRoles(Type builderType, out (string Key, SqlExtensionArgumentRole Role)[] roles)
		{
			return _builderRoles.TryGetValue(builderType, out roles!);
		}

		/// <summary>
		/// Whether the SQL builder of this provider may render a join hint itself, whatever the hint's builder: one of
		/// <paramref name="families"/>, or any provider type the library does not declare, whose builder may override that.
		/// </summary>
		internal bool MayRenderJoinHint(HashSet<string> families)
		{
			return _providerType.Assembly != typeof(DataConnection).Assembly
				|| GetProviderFamily(_providerType) is { } family && families.Contains(family);
		}

		/// <summary>Gets the quoting contexts of the provider serving <paramref name="connection"/>; all of them for a provider outside the library.</summary>
		internal static SqlTextQuoting.Dialect GetDialect(DataConnection connection)
		{
			return SqlTextQuoting.GetDialect(GetProviderFamily(connection.DataProvider.GetType()));
		}

		/// <summary>Gets the quoting contexts this policy refuses format items in.</summary>
		internal SqlTextQuoting.Dialect Dialect => _dialect;

		/// <summary>
		/// Gets the library, provider, mapping assembly and catalog assembly entries for requests served by <paramref name="connection"/>.
		/// The first source to contribute a text is recorded as its origin. A removal declared by any of them applies to all.
		/// </summary>
		internal static SqlTextSources GetTextSources(DataConnection connection, IEnumerable<Assembly> mappingAssemblies, IEnumerable<Assembly>? sqlTextAssemblies = null)
		{
			var providerAssembly = connection.DataProvider.GetType().Assembly;
			var allowed          = new Dictionary<(SqlTextKind Kind, string Text), SqlTextOrigin>();
			var removed          = new Dictionary<(SqlTextKind Kind, string Text), SqlTextOrigin>();
			var dialect          = GetDialect(connection);
			var merged           = new HashSet<Assembly>();

			Merge(typeof(DataConnection).Assembly, GetProviderFamily(connection.DataProvider.GetType()));
			Merge(providerAssembly, null);

			foreach (var assembly in mappingAssemblies)
				Merge(assembly, null);

			foreach (var assembly in sqlTextAssemblies ?? [])
				Merge(assembly, null);

			var unmatched = new List<(SqlTextKind Kind, string Text)>();

			foreach (var key in removed.Keys)
				if (!allowed.Remove(key))
					unmatched.Add(key);

			return new SqlTextSources(allowed, removed, unmatched);

			void Merge(Assembly assembly, string? family)
			{
				if (!merged.Add(assembly))
					return;

				var source  = assembly.GetName().Name ?? assembly.FullName ?? "";
				var entries = SqlTextCatalog.GetAssemblySources(assembly, family);

				// a text with a format item in a quoted context of this provider is not accepted, whichever assembly declares it
				foreach (var pair in entries.Allowed)
					if (!allowed.ContainsKey(pair.Key) && !SqlTextCatalog.IsRefused(pair.Key.Kind, pair.Key.Text, dialect))
						allowed.Add(pair.Key, new SqlTextOrigin(source, pair.Value));

				foreach (var pair in entries.Removed)
					removed.TryAdd(pair.Key, new SqlTextOrigin(source, pair.Value));
			}
		}

		/// <summary>Gets the library, provider and assembly entries this policy accepts, and the assemblies' removals.</summary>
		internal SqlTextSources TextSources => _sources;

		const string ProviderNamespacePrefix = "LinqToDB.Internal.DataProvider.";

		static string? GetProviderFamily(Type providerType)
		{
			for (var type = providerType; type != null; type = type.BaseType)
			{
				if (type.Namespace?.StartsWith(ProviderNamespacePrefix, StringComparison.Ordinal) == true)
				{
					var rest = type.Namespace.Substring(ProviderNamespacePrefix.Length);
					var dot  = rest.IndexOf('.', StringComparison.Ordinal);

					return dot < 0 ? rest : rest.Substring(0, dot);
				}
			}

			return null;
		}

		/// <summary>Gets the violations collected so far.</summary>
		public IReadOnlyList<RemoteRejection> Rejections => _rejections;

		/// <summary>Resolves a type name without loading any assembly.</summary>
		/// <param name="name">Type name as sent by the client.</param>
		/// <param name="type">Resolved type.</param>
		/// <returns><see langword="true"/> when the name resolves within the allowed assemblies.</returns>
		public bool TryResolveName(string name, out Type? type)
		{
			// the host asks: no role applies, so a generic or array name is built
			type = ResolveEntry(name) switch
			{
				Type t                 => t,
				ConstructedTypeEntry c => Build(c),
				_                      => null,
			};

			return type != null;
		}

		internal object? ResolveEntry(string? name)
		{
			if (name == null)
				return null;

			// checked before any resolver runs: generic and array types nest without bound otherwise. The role still decides
			// what an unresolved name means, so an Object-role name is nulled, not rejected.
			if (IsTypeNameTooComplex(name, MaxTypeNameLength, MaxTypeNesting, MaxTypeBrackets))
				return new UnresolvedType(name);

			// a generic, array, pointer or by-ref name is split, not handed to Type.GetType, which builds the type before any
			// role is known; the parser refuses pointers and by-refs
			if (name.IndexOfAny(_constructedNameMarks) >= 0)
			{
				var pos = 0;

				var resolved = TypeNameParser.Parse(name, ref pos, qualified: true) is { } parsed && pos == name.Length
					? ResolveParsed(parsed)
					: new UnresolvedType(name);

				// the host's resolver is host code: what it returns is not built by the policy
				return resolved is UnresolvedType ? (object?)LinqService.TypeResolver(name) ?? resolved : resolved;
			}

			return ResolveSimpleName(name) ?? (object?)LinqService.TypeResolver(name) ?? new UnresolvedType(name);
		}

		static readonly char[] _constructedNameMarks = ['[', '*', '&'];

		Type? ResolveSimpleName(string name)
		{
			try
			{
				return Type.GetType(name, ResolveAssembly, ResolveTypeInAssembly, false);
			}
			catch (Exception ex) when (ex is ArgumentException or TypeLoadException or FileLoadException or BadImageFormatException)
			{
				return null;
			}
		}

		object ResolveParsed(TypeNameParser.Parsed parsed)
		{
			var fullName = parsed.Text;

			object entry;

			if (parsed.Arguments == null)
			{
				entry = ResolveSimpleName(parsed.QualifiedName) is { } type ? type : new UnresolvedType(fullName);
			}
			else
			{
				if (ResolveSimpleName(parsed.QualifiedName) is not { IsGenericTypeDefinition: true } definition
					|| definition.GetGenericArguments().Length != parsed.Arguments.Count)
					return new UnresolvedType(fullName);

				var arguments = new object?[parsed.Arguments.Count];

				for (var i = 0; i < arguments.Length; i++)
				{
					arguments[i] = ResolveParsed(parsed.Arguments[i]);

					if (arguments[i] is UnresolvedType)
						return new UnresolvedType(fullName);
				}

				entry = ConstructedTypeEntry.Generic(fullName, definition, arguments);
			}

			foreach (var rank in parsed.Ranks)
			{
				if (entry is UnresolvedType)
					break;

				entry = ConstructedTypeEntry.Array(fullName, entry, rank);
			}

			return entry;
		}

		internal object? ArrayEntry(object? element)
		{
			return element switch
			{
				null                                                       => null,
				_ when GetEntryArrayDepth(element) >= MaxTypeNesting       => new UnresolvedType(GetEntryName(element) + "[]"),
				Type or ConstructedTypeEntry                               => ConstructedTypeEntry.Array(GetEntryName(element) + "[]", element, 1),
				UnresolvedType unk                                         => new UnresolvedType(unk.Name + "[]"),
				_                                                          => throw new InvalidOperationException(),
			};
		}

		static string GetEntryName(object entry) => entry switch
		{
			Type t                 => t.FullName ?? t.Name,
			ConstructedTypeEntry c => c.Name,
			UnresolvedType u       => u.Name,
			_                      => throw new InvalidOperationException(),
		};

		static int GetEntryArrayDepth(object? entry) => entry switch
		{
			Type t                                 => GetArrayDepth(t),
			ConstructedTypeEntry { IsArray: true } c => 1 + GetEntryArrayDepth(c.Element),
			_                                      => 0,
		};

		const int MaxTypeNameLength = 1024;
		const int MaxTypeNesting    = 8;
		// every array rank and generic argument list opens a bracket; Int32[][]... nests one level only
		const int MaxTypeBrackets   = 32;

		/// <summary>
		/// Whether a type name exceeds a length, a bracket nesting depth (generic argument lists and array ranks both open one)
		/// or a bracket count (array ranks follow each other, so they count as brackets, not as depth).
		/// </summary>
		internal static bool IsTypeNameTooComplex(string name, int maxLength, int maxNesting, int maxBrackets)
		{
			if (name.Length > maxLength)
				return true;

			int depth = 0, max = 0, brackets = 0;

			foreach (var c in name)
			{
				if (c == '[')
				{
					brackets++;
					max = Math.Max(max, ++depth);
				}
				else if (c == ']')
					depth--;
			}

			return max > maxNesting || brackets > maxBrackets;
		}

		internal static int GetArrayDepth(Type type)
		{
			var depth = 0;

			for (var t = type; t.IsArray; t = t.GetElementType()!)
				depth++;

			return depth;
		}

		Assembly? ResolveAssembly(AssemblyName name)
		{
			if (name.Name == null)
				return null;

			if (_coreLibraryNames.Contains(name.Name))
				return typeof(object).Assembly;

			if (_nameAssemblies.TryGetValue(name.Name, out var assembly))
				return assembly;

			return _optionAssembly != null && string.Equals(name.Name, FSharpCoreName, StringComparison.Ordinal) ? _optionAssembly : null;
		}

		Type? ResolveTypeInAssembly(Assembly? assembly, string name, bool ignoreCase)
		{
			if (assembly != null && assembly == _optionAssembly && !_nameAssemblies.ContainsValue(assembly))
				return _optionTypeNames.Contains(name) ? assembly.GetType(name, false, false) : null;

			if (assembly != null)
				return assembly.GetType(name, false, ignoreCase);

			foreach (var candidate in _nameAssemblies.Values)
			{
				var type = candidate.GetType(name, false, ignoreCase);
				if (type != null)
					return type;
			}

			// the wire names a generic type by its full name, without its assembly
			return _optionAssembly != null && _optionTypeNames.Contains(name) ? _optionAssembly.GetType(name, false, false) : null;
		}

		/// <summary>
		/// Splits a type name as <see cref="Type.AssemblyQualifiedName"/> and <see cref="Type.FullName"/> spell it — a name,
		/// generic arguments in brackets (each assembly-qualified in its own brackets, or not), array ranks, an assembly — so that
		/// its parts resolve without building the type. Any other spelling fails.
		/// </summary>
		internal static class TypeNameParser
		{
			internal sealed record Parsed(string Text, string QualifiedName, List<Parsed>? Arguments, List<int> Ranks);

			internal static Parsed? Parse(string s, ref int pos, bool qualified)
			{
				var start = pos;

				while (pos < s.Length && s[pos] is not ('[' or ']' or ','))
				{
					if (s[pos] is '\\' or '*' or '&')
						return null;

					pos++;
				}

				var name = s.Substring(start, pos - start).Trim();

				if (name.Length == 0)
					return null;

				List<Parsed>? arguments = null;

				// a bracket opening an argument, not an array rank
				if (pos + 1 < s.Length && s[pos] == '[' && s[pos + 1] is not (']' or ',') && name.Contains('`', StringComparison.Ordinal))
				{
					pos++;
					arguments = new();

					while (true)
					{
						Parsed? argument;

						if (pos < s.Length && s[pos] == '[')
						{
							pos++;
							argument = Parse(s, ref pos, qualified: true);

							if (argument == null || pos >= s.Length || s[pos] != ']')
								return null;

							pos++;
						}
						else
						{
							argument = Parse(s, ref pos, qualified: false);

							if (argument == null)
								return null;
						}

						arguments.Add(argument);

						if (pos >= s.Length)
							return null;

						if (s[pos] == ',')
						{
							pos++;
							continue;
						}

						if (s[pos] != ']')
							return null;

						pos++;
						break;
					}
				}

				var ranks = new List<int>();

				while (pos < s.Length && s[pos] == '[')
				{
					pos++;

					var rank = 1;

					while (pos < s.Length && s[pos] == ',')
					{
						rank++;
						pos++;
					}

					if (pos >= s.Length || s[pos] != ']')
						return null;

					pos++;
					ranks.Add(rank);
				}

				var qualifiedName = name;

				if (qualified && pos < s.Length && s[pos] == ',')
				{
					var assemblyStart = ++pos;

					while (pos < s.Length && s[pos] != ']')
					{
						if (s[pos] == '[')
							return null;

						pos++;
					}

					var assembly = s.Substring(assemblyStart, pos - assemblyStart).Trim();

					if (assembly.Length == 0)
						return null;

					qualifiedName = name + ", " + assembly;
				}

				return new Parsed(s.Substring(start, pos - start).Trim(), qualifiedName, arguments, ranks);
			}
		}

		// a constructed name is built only when the use admits it; a type already built is checked as any type is
		Type? Admit(ConstructedTypeEntry entry, RemoteTypeRole role)
		{
			var admitted = role switch
			{
				RemoteTypeRole.Value                           => IsAdmittedValue(entry),
				RemoteTypeRole.DataType or RemoteTypeRole.Object => IsAdmittedDataType(entry),
				_                                              => false,
			};

			return admitted ? Build(entry) : null;
		}

		// the Value rule without building: a registered generic scalar, Nullable<>, an F# option, a SqlRow or a generic driver
		// struct, each of admitted values; an array of an admitted value
		bool IsAdmittedValue(object? entry) => entry switch
		{
			Type type                                 => IsValueType(type),
			ConstructedTypeEntry { Type: { } built }  => IsValueType(built),
			ConstructedTypeEntry { IsArray: true } c  => IsAdmittedValue(c.Element),
			ConstructedTypeEntry c                    => IsAdmittedValueGeneric(c),
			_                                         => false,
		};

		bool IsAdmittedValueGeneric(ConstructedTypeEntry entry)
		{
			var definition = entry.Definition!;

			if (FindExisting(entry, _constructedScalars) != null)
				return true;

			if (definition == typeof(Nullable<>) || definition.Assembly == _optionAssembly && _optionTypeNames.Contains(definition.FullName!))
				return IsAdmittedValue(entry.Arguments[0]);

			if (IsSqlRowDefinition(definition) || definition.IsValueType && definition.Assembly == _driverAssembly)
				return entry.Arguments.All(IsAdmittedValue) && (!IsCapped(entry) || AdmitCapped(entry));

			return false;
		}

		/// <summary><see cref="LinqService.MaxUntrustedConstructedTypes"/>; <c>0</c> removes the cap.</summary>
		internal int MaxConstructedTypes { get; set; } = LinqService.DefaultMaxUntrustedConstructedTypes;

		// built for untrusted clients, process-wide: the shapes whose combinations of admitted values have no bound
		static readonly HashSet<Type> _cappedTypes = new();

		// a SqlRow, a driver struct of more than one argument, or a generic of a mapping assembly; Nullable<>, options, arrays
		// and single-argument structs are bounded by the admitted values themselves
		bool IsCapped(ConstructedTypeEntry entry)
		{
			var definition = entry.Definition;

			return definition != null && (IsSqlRowDefinition(definition) || definition.IsValueType && definition.Assembly == _driverAssembly && entry.Arguments.Length > 1
				|| _entityAssemblies.Contains(definition.Assembly));
		}

		bool AdmitCapped(ConstructedTypeEntry entry)
		{
			if (MaxConstructedTypes <= 0)
				return true;

			lock (_cappedTypes)
			{
				if (FindExisting(entry, _cappedTypes) != null || _cappedTypes.Count < MaxConstructedTypes)
					return true;
			}

			Add(new RemoteRejection(RemoteRejectionReason.TypeNotAllowed, null, entry.Name, nameof(LinqService.MaxUntrustedConstructedTypes),
				"Untrusted clients have built as many generic types as LinqService.MaxUntrustedConstructedTypes allows. Raise it, or restart the server."));

			return false;
		}

		void RecordCapped(ConstructedTypeEntry entry, Type type)
		{
			if (IsCapped(entry))
				lock (_cappedTypes)
					_cappedTypes.Add(type);
		}

		// the DataType rule: every admitted value, a generic or array type an entity member already has, and Nullable<> or an
		// array of either; a type that is not constructed stays admitted, as it adds nothing to the process
		bool IsAdmittedDataType(object? entry) => entry switch
		{
			Type type                                 => IsAdmittedPlainDataType(type),
			ConstructedTypeEntry { Type: { } built }  => IsAdmittedPlainDataType(built),
			ConstructedTypeEntry { IsArray: true } c  => IsAdmittedValue(c) || FindExisting(c, _constructedMemberTypes.Value) != null || IsAdmittedDataType(c.Element),
			ConstructedTypeEntry c                    => IsAdmittedValue(c) || FindExisting(c, _constructedMemberTypes.Value) != null
				|| c.Definition == typeof(Nullable<>) && IsAdmittedDataType(c.Arguments[0])
				|| IsAdmittedEntityGeneric(c),
			_                                         => false,
		};

		// a generic entity: a closed type the server schema defines, or a definition in a mapping assembly over admitted
		// arguments - capped, as the arguments nest without bound
		bool IsAdmittedEntityGeneric(ConstructedTypeEntry entry)
		{
			if (FindExisting(entry, _definedTypes) != null)
				return true;

			return _entityAssemblies.Contains(entry.Definition!.Assembly)
				&& entry.Arguments.All(IsAdmittedDataType)
				&& AdmitCapped(entry);
		}

		// a built type in the DataType role: a value, a mapped entity, a member type of one, object, or Nullable<> or an array
		// of any of them
		bool IsAdmittedPlainDataType(Type type)
		{
			if (type == typeof(object) || IsValueType(type) || _entityAssemblies.Contains(type.Assembly) || _definedTypes.Contains(type) || _constructedMemberTypes.Value.Contains(type))
				return true;

			if (type.IsArray)
				return IsAdmittedPlainDataType(type.GetElementType()!);

			return Nullable.GetUnderlyingType(type) is { } underlying && IsAdmittedPlainDataType(underlying);
		}

		static bool IsSqlRowDefinition(Type definition)
		{
			return definition.DeclaringType == typeof(Sql) && definition.Name.StartsWith("SqlRow`", StringComparison.Ordinal);
		}

		static Type? FindExisting(ConstructedTypeEntry entry, HashSet<Type> types)
		{
			foreach (var type in types)
				if (Matches(entry, type))
					return type;

			return null;
		}

		static bool Matches(object? entry, Type type)
		{
			switch (entry)
			{
				case Type t:
					return t == type;

				case ConstructedTypeEntry { Type: { } built }:
					return built == type;

				case ConstructedTypeEntry { IsArray: true } c:
					return type.IsArray && type.GetArrayRank() == c.Rank && Matches(c.Element, type.GetElementType()!);

				case ConstructedTypeEntry c:
				{
					if (!type.IsGenericType || type.IsGenericTypeDefinition || type.GetGenericTypeDefinition() != c.Definition)
						return false;

					var arguments = type.GetGenericArguments();

					for (var i = 0; i < arguments.Length; i++)
						if (!Matches(c.Arguments[i], arguments[i]))
							return false;

					return true;
				}

				default:
					return false;
			}
		}

		// an existing type when one matches; otherwise built from its parts
		Type? Build(ConstructedTypeEntry entry)
		{
			if (entry.Type != null)
				return entry.Type;

			try
			{
				if (entry.IsArray)
				{
					if (BuildEntry(entry.Element) is not { } element)
						return null;

					entry.Type = entry.Rank == 1 ? element.MakeArrayType() : element.MakeArrayType(entry.Rank);
				}
				else if ((FindExisting(entry, _constructedScalars) ?? FindExisting(entry, _constructedMemberTypes.Value) ?? FindExisting(entry, _definedTypes)) is { } existing)
				{
					entry.Type = existing;
				}
				else
				{
					var arguments = new Type[entry.Arguments.Length];

					for (var i = 0; i < arguments.Length; i++)
					{
						if (BuildEntry(entry.Arguments[i]) is not { } argument)
							return null;

						arguments[i] = argument;
					}

					entry.Type = entry.Definition!.MakeGenericType(arguments);

					RecordCapped(entry, entry.Type);
				}
			}
			// a constraint the arguments do not meet (Nullable<> of a class)
			catch (ArgumentException)
			{
				return null;
			}

			return entry.Type;
		}

		Type? BuildEntry(object? entry) => entry switch
		{
			Type type              => type,
			ConstructedTypeEntry c => Build(c),
			_                      => null,
		};

		internal Type? CheckUse(object? entry, RemoteTypeRole role)
		{
			if (entry == null)
				return null;

			if (entry is ConstructedTypeEntry constructed && Admit(constructed, role) is { } admitted)
				entry = admitted;

			var type = entry as Type;

			switch (role)
			{
				case RemoteTypeRole.Value:
					if (type != null && IsValueType(type))
						return type;

					Reject(RemoteRejectionReason.TypeNotAllowed, entry, role, "Register the type with MappingSchema.AddScalarType on the server schema if it is your own value type.");
					return null;

				case RemoteTypeRole.DataType:
					if (type != null && IsAdmittedPlainDataType(type))
						return type;

					Reject(RemoteRejectionReason.TypeNotAllowed, entry, role, "Add the assembly declaring the type to LinqService.MappingAssemblies if it is your own type.");
					return typeof(object);

				// a scalar raw table (FromSqlScalar<T>) is typed by the scalar itself, which is never constructed as an entity
				case RemoteTypeRole.Object:
					return type != null && (_entityAssemblies.Contains(type.Assembly) || _definedTypes.Contains(type) || IsValueType(type)) ? type : null;

				case RemoteTypeRole.Builder:
					if (type != null && _builderAssemblies.Contains(type.Assembly) && typeof(ISqlExtensionBuilder).IsAssignableFrom(type))
						return type;

					Reject(RemoteRejectionReason.BuilderNotAllowed, entry, role, "If it is your own builder, add its assembly to LinqService.MappingAssemblies and declare its argument roles with ISqlExtensionBuilderRoles.");
					return null;

				default:
					throw new InvalidOperationException();
			}
		}

		/// <summary>Characters of the longest <see cref="BigInteger"/> value an untrusted client may send: wider than every provider's widest integer.</summary>
		internal const int MaxBigIntegerTextLength = 4096;

		/// <summary>Namespace declarations in the largest XML value an untrusted client may send.</summary>
		internal const int MaxXmlNamespaceDeclarations = 1024;

		/// <summary>Element nesting levels of the deepest XML value an untrusted client may send.</summary>
		internal const int MaxXmlDepth = 128;

		/// <summary>
		/// Whether a value may be converted from its text: an <see cref="XmlDocument"/> parses in time quadratic in its size, and
		/// a <see cref="BigInteger"/> in time quadratic in its digits on .NET Framework, so neither is converted for an untrusted
		/// client beyond what a query needs.
		/// </summary>
		internal bool CheckValueText(Type type, string? text)
		{
			var unwrapped = Nullable.GetUnderlyingType(type) ?? type;

			if (unwrapped == typeof(XmlDocument))
			{
				Reject(RemoteRejectionReason.TypeNotAllowed, type, RemoteTypeRole.Value, "XmlDocument values are not accepted from untrusted clients. Send an XDocument.");
				return false;
			}

			// nested namespace scopes make XDocument parsing grow faster than the text too (U-29: about 50 s at 1.3 MB)
			if ((unwrapped == typeof(XDocument) || unwrapped == typeof(XElement))
				&& text != null
				&& SerializationConverter.CountXmlNamespaceDeclarations(text, MaxXmlNamespaceDeclarations) > MaxXmlNamespaceDeclarations)
			{
				RejectTooComplex(
					string.Create(CultureInfo.InvariantCulture, $"an XML value with more than {MaxXmlNamespaceDeclarations} namespace declarations"),
					nameof(RemoteTypeRole.Value),
					string.Create(CultureInfo.InvariantCulture, $"XML values with more than {MaxXmlNamespaceDeclarations} namespace declarations are not accepted from untrusted clients."));
				return false;
			}

			// after the namespace count, so this reading pass never meets the namespace cost itself
			if ((unwrapped == typeof(XDocument) || unwrapped == typeof(XElement))
				&& text != null
				&& LinqToDB.Common.Converter.IsXmlDeeperThan(text, MaxXmlDepth))
			{
				RejectTooComplex(
					string.Create(CultureInfo.InvariantCulture, $"an XML value nested more than {MaxXmlDepth} levels deep"),
					nameof(RemoteTypeRole.Value),
					string.Create(CultureInfo.InvariantCulture, $"XML values nested more than {MaxXmlDepth} levels deep are not accepted from untrusted clients."));
				return false;
			}

			if (unwrapped == typeof(BigInteger) && text?.Length > MaxBigIntegerTextLength)
			{
				RejectTooComplex(
					string.Create(CultureInfo.InvariantCulture, $"a BigInteger of {text.Length} characters"),
					nameof(RemoteTypeRole.Value),
					string.Create(CultureInfo.InvariantCulture, $"BigInteger values longer than {MaxBigIntegerTextLength} characters are not accepted from untrusted clients."));
				return false;
			}

			return true;
		}

		static bool IsSqlRow(Type type)
		{
			return type.IsGenericType
				&& type.Assembly == typeof(Sql).Assembly
				&& type.DeclaringType == typeof(Sql)
				&& type.Name.StartsWith("SqlRow`", StringComparison.Ordinal);
		}

		bool IsValueType(Type type)
		{
			if (type.IsArray)
				return IsValueType(type.GetElementType()!);

			if (type == typeof(Sql.SqlID) || _schema.IsScalarType(type))
				return true;

			// a row value (Sql.Row(...) in a list, sent as an array of rows) holds only its own values
			if (IsSqlRow(type))
				return type.GetGenericArguments().All(IsValueType);

			var unwrapped = Nullable.GetUnderlyingType(type) ?? type;

			// a generic driver struct (NpgsqlRange<T>) converts its type arguments too
			return unwrapped.IsValueType && unwrapped.Assembly == _driverAssembly && unwrapped.GetGenericArguments().All(IsValueType);
		}

		void Reject(RemoteRejectionReason reason, object entry, RemoteTypeRole role, string remedy)
		{
			var text = GetEntryName(entry);

			Add(new RemoteRejection(reason, null, text, role.ToString(), remedy));
		}

		void Add(RemoteRejection rejection)
		{
			if (_rejections.Count < MaxRejections)
				_rejections.Add(rejection);
			else
				_isTruncated = true;
		}

		internal EntityDescriptor? GetEntityDescriptor(Type? type)
		{
			return type != null && (_entityAssemblies.Contains(type.Assembly) || _definedTypes.Contains(type))
				? _schema.GetEntityDescriptor(type)
				: null;
		}

		/// <summary>
		/// Gets the root of the inheritance hierarchy <paramref name="descriptor"/> belongs to, or <see langword="null"/>. A derived type's
		/// descriptor learns its root only once the root's descriptor is built, so an unset root is looked up through the base types.
		/// </summary>
		internal EntityDescriptor? GetInheritanceRoot(EntityDescriptor? descriptor)
		{
			if (descriptor == null)
				return null;

			if (descriptor.InheritanceRoot != null)
				return descriptor.InheritanceRoot;

			for (var type = descriptor.ObjectType.BaseType; type != null; type = type.BaseType)
				if (GetEntityDescriptor(type)?.InheritanceRoot is { } root)
					return root;

			return null;
		}

		internal void CheckText(SqlTextKind kind, string text, int argumentCount, string node)
		{
			var reason = _catalog.Check(kind, text, _sources, _dialect);

			if (reason != null)
			{
				var remedy = reason == RemoteRejectionReason.TextRemovedFromCatalog
					? "The text was removed from the catalog by the host."
					: string.Create(CultureInfo.InvariantCulture, $"Add it with LinqService.SqlText.Add(SqlTextKind.{kind}, ...) only if this text comes from your own code.");

				Add(new RemoteRejection(reason.Value, kind, text, node, remedy));
				return;
			}

			if (SqlTextCatalog.GetPlaceholderCount(text) > argumentCount)
				Add(new RemoteRejection(RemoteRejectionReason.PlaceholderOutOfRange, kind, text, node, "The text refers to more arguments than the request supplies."));
		}

		internal void RejectIdentifier(string name, string position)
		{
			Add(new RemoteRejection(RemoteRejectionReason.IdentifierNotMapped, null, name, position, "Use a mapped name, or a name of ASCII letters, digits and underscores."));
		}

		internal void RejectEnum(Type enumType, int value)
		{
			Add(new RemoteRejection(RemoteRejectionReason.InvalidEnumValue, null, value.ToString(CultureInfo.InvariantCulture), enumType.Name, "The value is not defined by the enum."));
		}

		internal void RejectNode(string node)
		{
			Add(new RemoteRejection(RemoteRejectionReason.NodeNotAllowed, null, node, node, "This query element is not accepted from untrusted clients."));
		}

		internal void RejectTooComplex(string what, string position, string hint)
		{
			Add(new RemoteRejection(RemoteRejectionReason.RequestTooComplex, null, what, position, hint));
		}

		internal void RejectBuilder(string name)
		{
			Add(new RemoteRejection(RemoteRejectionReason.BuilderNotAllowed, null, name, nameof(RemoteTypeRole.Builder), "The builder has no declared argument roles. If it is your own builder, declare them with ISqlExtensionBuilderRoles in a catalog of its assembly."));
		}

		/// <summary>Rejects a result column type the server would build a reader for, unless it is a value type of the server schema.</summary>
		/// <param name="type">Type from <see cref="GetResultFieldType(MappingSchema, ISqlExpression)"/>.</param>
		internal void CheckResultType(Type? type)
		{
			// read as the raw provider value, with no conversion
			if (type == null || type == typeof(object))
				return;

			if (!IsValueType(type))
				Add(new RemoteRejection(RemoteRejectionReason.TypeNotAllowed, null, type.FullName ?? type.Name, "ResultColumn", "Register the type with MappingSchema.AddScalarType on the server schema if it is your own value type."));
		}

		/// <summary>
		/// Gets the type the service reads a result column as: the expression's type, or the provider type its value converter
		/// expects, without <see cref="Task{TResult}"/>, and an enum's string or default mapping type.
		/// </summary>
		internal Type? GetResultFieldType(ISqlExpression expression) => GetResultFieldType(_schema, expression);

		internal static Type? GetResultFieldType(MappingSchema schema, ISqlExpression expression)
		{
			var fieldType = expression.SystemType;

			// value converter applied on client side for both directions
			// here on read we need to prepare expected by converter type; it also supplies a type the expression lacks
			if (QueryHelper.GetValueConverter(expression) is { } valueConverter)
				fieldType = valueConverter.FromProviderExpression.Parameters[0].Type;

			if (fieldType == null)
				return null;

			// async compiled query support
			if (fieldType.IsGenericType && fieldType.GetGenericTypeDefinition() == typeof(Task<>))
				fieldType = fieldType.GetGenericArguments()[0];

			if (fieldType.IsEnum || (fieldType.IsNullableType && fieldType.UnwrapNullableType().IsEnum))
			{
				var stringConverter = schema.GetConverter(new DbDataType(typeof(string)), new DbDataType(fieldType), false, ConversionType.Common);

				if (stringConverter != null)
					fieldType = typeof(string);
				else if (Converter.GetDefaultMappingFromEnumType(schema, fieldType) is { } type)
					fieldType = type;
			}

			return fieldType;
		}

		readonly HashSet<string> _dbTypes = new(StringComparer.Ordinal);

		/// <summary>Records a DbType read from the request; checked once the request's tables are known.</summary>
		internal void DeferDbType(string dbType) => _dbTypes.Add(dbType);

		internal IEnumerable<string> DeferredDbTypes => _dbTypes;

		/// <summary>Gets the DbTypes the server schema defines for its registered scalar types.</summary>
		internal IEnumerable<string> GetScalarDbTypes()
		{
			foreach (var type in _schema.GetRegisteredScalarTypes())
				if (_schema.GetDbDataType(type).DbType is { } dbType)
					yield return dbType;
		}

		internal bool HasRejections => _rejections.Count > 0;

		internal void ThrowIfRejected(Exception? innerException = null)
		{
			if (HasRejections)
				throw new RemoteRequestRejectedException(_rejections, _isTruncated, _provider, _configuration, innerException);
		}
	}
}
