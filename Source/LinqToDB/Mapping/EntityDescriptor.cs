using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;

using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Reflection;
using LinqToDB.SqlQuery;

namespace LinqToDB.Mapping
{
	/// <summary>
	/// Stores mapping entity descriptor.
	/// </summary>
	[DebuggerDisplay("{TypeAccessor.Type.Name} (\"{Name}\")")]
	public class EntityDescriptor : IEntityChangeDescriptor
	{
		/// <summary>
		/// Creates descriptor instance.
		/// </summary>
		/// <param name="mappingSchema">Mapping schema, associated with descriptor.</param>
		/// <param name="type">Mapping class type.</param>
		public EntityDescriptor(MappingSchema mappingSchema, Type type, Action<MappingSchema, IEntityChangeDescriptor>? onEntityDescriptorCreated)
			: this(mappingSchema, type, onEntityDescriptorCreated, inheritanceRoot: null)
		{
		}

		/// <summary>
		/// Creates the descriptor of a type mapped by <paramref name="inheritanceRoot"/>, as a part of the root's
		/// descriptor graph (see <see cref="InitInheritanceMapping"/>).
		/// </summary>
		EntityDescriptor(MappingSchema mappingSchema, Type type, Action<MappingSchema, IEntityChangeDescriptor>? onEntityDescriptorCreated, EntityDescriptor? inheritanceRoot)
		{
			MappingSchema   = mappingSchema;
			TypeAccessor    = TypeAccessor.GetAccessor(type);
			InheritanceRoot = inheritanceRoot;

			Init(onEntityDescriptorCreated);
		}

		internal MappingSchema MappingSchema { get; }

		/// <summary>
		/// Gets mapping type accessor.
		/// </summary>
		public TypeAccessor TypeAccessor { get; }

		/// <summary>
		/// Gets name of table or view in database.
		/// </summary>
		public SqlObjectName Name { get; private set; }

		public string TableName
		{
			get => Name.Name;
			set => Name = Name with { Name = value };
		}

		public string? SchemaName
		{
			get => Name.Schema;
			set => Name = Name with { Schema = value };
		}

		public string? DatabaseName
		{
			get => Name.Database;
			set => Name = Name with { Database = value };
		}

		public string? ServerName
		{
			get => Name.Server;
			set => Name = Name with { Server = value };
		}

		/// <summary>
		/// Gets or sets table options. See <see cref="TableOptions"/> enum for support information per provider.
		/// </summary>
		public TableOptions TableOptions { get; private set; }

		TableOptions IEntityChangeDescriptor.TableOptions
		{
			get => TableOptions;
			set => TableOptions = value;
		}

		/// <summary>
		/// Gets or sets column mapping rules for current mapping class or interface.
		/// If <see langword="true"/>, properties and fields should be marked with one of those attributes to be used for mapping:
		/// - <see cref="ColumnAttribute"/>;
		/// - <see cref="PrimaryKeyAttribute"/>;
		/// - <see cref="IdentityAttribute"/>;
		/// - <see cref="NullableAttribute"/> or <see cref="NotNullAttribute"/>;
		/// - <see cref="ColumnAliasAttribute"/>.
		/// Otherwise, all supported members of scalar type will be used:
		/// - public instance fields and properties;
		/// - explicit interface implementation properties.
		/// Also see <seealso cref="Common.Configuration.IsStructIsScalarType"/> and <seealso cref="ScalarTypeAttribute"/>.
		/// </summary>
		public bool IsColumnAttributeRequired { get; private set; }

		/// <summary>
		/// Gets flag, indicating that the table has triggers for the <c>UPDATE</c> operation.
		/// See <see cref="TableAttribute.HasTriggers"/>.
		/// </summary>
		public bool HasTriggers { get; private set; }

		/// <summary>
		/// Gets flags for which operation values are skipped.
		/// </summary>
		public SkipModification SkipModificationFlags { get; private set; }

		readonly List<ColumnDescriptor> _columns = new ();
		/// <summary>
		/// Gets list of column descriptors for current entity.
		/// </summary>
		public IReadOnlyList<ColumnDescriptor> Columns => _columns;

		IEnumerable<IColumnChangeDescriptor> IEntityChangeDescriptor.Columns => _columns;

		readonly List<AssociationDescriptor> _associations = new ();
		/// <summary>
		/// Gets list of association descriptors for current entity.
		/// </summary>
		public IReadOnlyList<AssociationDescriptor> Associations => _associations;

		Dictionary<string, string>? _aliases;
		/// <summary>
		/// Gets mapping dictionary to map column aliases to target columns or aliases.
		/// </summary>
		public IReadOnlyDictionary<string, string>? Aliases => _aliases;

		List<MemberAccessor>? _calculatedMembers;
		/// <summary>
		/// Gets list of calculated column members (properties with <see cref="ExpressionMethodAttribute.IsColumn"/> set to <see langword="true"/>).
		/// </summary>
		public IReadOnlyList<MemberAccessor>? CalculatedMembers => _calculatedMembers;

		/// <summary>
		/// Returns <see langword="true"/>, if entity has calculated columns.
		/// Also see <seealso cref="CalculatedMembers"/>.
		/// </summary>
		public bool HasCalculatedMembers => CalculatedMembers != null && CalculatedMembers.Count > 0;

		private InheritanceMapping[] _inheritanceMappings = [];
		/// <summary>
		/// Gets list of inheritance mapping descriptors for current entity.
		/// </summary>
		/// <remarks>
		/// If multiple types mapped in inheritance hierarchy, most specific type descriptor goes before more generic type descriptor in this list.
		/// </remarks>
		public IReadOnlyList<InheritanceMapping> InheritanceMapping => _inheritanceMappings;

		private ColumnDescriptor[] _inheritanceSiblingColumns = [];
		/// <summary>
		/// Distinct members from sibling TPH types that share a C# member name with an already-merged column.
		/// They may map to a different physical column or to the same physical column as another sibling (collapsed
		/// to one field in SqlTable). Kept separate to avoid MemberName collision in the merged descriptor and to
		/// let per-type entity init reference each subtype's own column.
		/// </summary>
		internal IReadOnlyList<ColumnDescriptor> InheritanceSiblingColumns => _inheritanceSiblingColumns;

		/// <summary>
		/// For entity descriptor with inheritance mapping gets descriptor of root (base) entity.
		/// </summary>
		public EntityDescriptor? InheritanceRoot { get; private set; }

		/// <summary>
		/// Gets mapping class type.
		/// </summary>
		public Type ObjectType => TypeAccessor.Type;

		/// <summary>
		/// Returns <see langword="true"/>, if entity has complex columns (with <see cref="MemberAccessor.IsComplex"/> flag set).
		/// </summary>
		internal bool HasComplexColumns { get; private set; }

		/// <summary>
		/// Predicate-style filter (legacy single-slot accessor). Equivalent to looking up the entry under the
		/// default (anonymous, empty-string) key in <see cref="QueryFilters"/>.
		/// </summary>
		public LambdaExpression? QueryFilterLambda { get; private set; }

		/// <summary>
		/// Function-style filter (legacy single-slot accessor). Equivalent to looking up the entry under the
		/// default (anonymous, empty-string) key in <see cref="QueryFilters"/>.
		/// </summary>
		public Delegate? QueryFilterFunc { get; private set; }

		/// <summary>
		/// Ordered set of named query filters declared on this entity. The default (anonymous) filter is exposed
		/// under the empty-string key; additional entries come from the keyed
		/// <see cref="EntityMappingBuilder{T}.HasQueryFilter(string, Expression{Func{T, IDataContext, bool}}?)"/>
		/// overloads. Multiple entries are AND-combined when the entity is queried.
		/// </summary>
		public IReadOnlyList<EntityQueryFilter> QueryFilters { get; private set; } = Array.Empty<EntityQueryFilter>();

		bool HasInheritanceMapping()
		{
			return TypeAccessor.Type.BaseType != null && MappingSchema.HasAttribute<InheritanceMappingAttribute>(TypeAccessor.Type.BaseType);
		}

		/// <summary>
		/// Returns the root type of the inheritance hierarchy <paramref name="type"/> derives from - the topmost base
		/// type of the unbroken chain of bases carrying <see cref="InheritanceMappingAttribute"/> - or <see langword="null"/>
		/// when the direct base of <paramref name="type"/> carries none (the same test as <see cref="HasInheritanceMapping"/>).
		/// </summary>
		internal static Type? FindInheritanceRootType(MappingSchema mappingSchema, Type type)
		{
			Type? root = null;

			for (var baseType = type.BaseType; baseType != null && mappingSchema.HasAttribute<InheritanceMappingAttribute>(baseType); baseType = baseType.BaseType)
			{
				root = baseType;
			}

			return root;
		}

		Dictionary<Type, EntityDescriptor>? _inheritanceMembers;

		/// <summary>
		/// Returns the descriptor this inheritance root built for <paramref name="type"/>, one of the types it maps.
		/// </summary>
		internal bool TryGetInheritanceMember(Type type, [NotNullWhen(true)] out EntityDescriptor? descriptor)
		{
			if (_inheritanceMembers != null && _inheritanceMembers.TryGetValue(type, out var found))
			{
				descriptor = found;
				return true;
			}

			descriptor = null;
			return false;
		}

		// Inheritance roots being built on this thread: constructing the descriptors of the types they map, or running their
		// own descriptor-created callback. A root is cached only once MappingSchema.GetEntityDescriptor's factory returns,
		// so a callback that reads a type of the root's hierarchy is served from here instead of building the root again.
#pragma warning disable RS0030 // re-entrancy guard for synchronous descriptor-created callbacks
		[ThreadStatic]
		static RootBuild? _rootBuilds;
#pragma warning restore RS0030

		internal sealed class RootBuild(EntityDescriptor root, int schemaId, RootBuild? outer)
		{
			public EntityDescriptor Root     { get; } = root;
			public int              SchemaId { get; } = schemaId;
			public RootBuild?       Outer    { get; } = outer;
		}

		internal static RootBuild EnterRootBuild(EntityDescriptor root, int schemaId)
		{
			var build = new RootBuild(root, schemaId, _rootBuilds);

			_rootBuilds = build;

			return build;
		}

		internal static void ExitRootBuild(RootBuild build)
		{
			_rootBuilds = build.Outer;
		}

		internal static EntityDescriptor? FindRootBuild(Type rootType, int schemaId)
		{
			for (var build = _rootBuilds; build != null; build = build.Outer)
				if (build.Root.ObjectType == rootType && build.SchemaId == schemaId)
					return build.Root;

			return null;
		}

		/// <summary>
		/// Returns the descriptor of <paramref name="type"/> when it is a root being built on this thread, or a type that such
		/// a root maps - that is, a descriptor-created callback the root invokes reads it. The root is not cached yet, and
		/// while it constructs the descriptors of the types it maps its graph is not complete either, so the descriptor must
		/// not be cached.
		/// </summary>
		internal static bool TryGetFromRootBeingBuilt(MappingSchema mappingSchema, Type type, int schemaId, [NotNullWhen(true)] out EntityDescriptor? descriptor)
		{
			if (_rootBuilds == null)
			{
				descriptor = null;
				return false;
			}

			if (FindRootBuild(type, schemaId) is { } self)
			{
				descriptor = self;
				return true;
			}

			if (FindInheritanceRootType(mappingSchema, type) is { } rootType
				&& FindRootBuild(rootType, schemaId) is { } root)
			{
				if (root._memberBuild is { } build)
				{
					if (root._inheritanceMappings.Any(m => m.Type == type))
					{
						descriptor = root.BuildMember(build, type);
						return true;
					}
				}
				else if (root.TryGetInheritanceMember(type, out descriptor))
				{
					return true;
				}
			}

			descriptor = null;
			return false;
		}

		// The state of InitInheritanceMapping while this root constructs the descriptors of the types it maps.
		sealed class MemberBuild(Action<MappingSchema, IEntityChangeDescriptor>? onEntityDescriptorCreated)
		{
			public Action<MappingSchema, IEntityChangeDescriptor>? OnEntityDescriptorCreated { get; } = onEntityDescriptorCreated;
			public Dictionary<Type, EntityDescriptor>              Members                   { get; } = new();
		}

		MemberBuild? _memberBuild;

		// Ends the root's member construction, when InitInheritanceMapping returns or throws.
		readonly struct RootBuildScope(EntityDescriptor root, RootBuild build) : IDisposable
		{
			public void Dispose()
			{
				root._memberBuild = null;
				ExitRootBuild(build);
			}
		}

		EntityDescriptor BuildMember(MemberBuild build, Type type)
		{
			if (!build.Members.TryGetValue(type, out var ed))
			{
				ed = new EntityDescriptor(MappingSchema, type, build.OnEntityDescriptorCreated, inheritanceRoot: this);
				build.Members.Add(type, ed);

				(build.OnEntityDescriptorCreated ?? MappingSchema.EntityDescriptorCreatedCallback)?.Invoke(MappingSchema, ed);
			}

			return ed;
		}

		void InitQueryFilters()
		{
			if (MappingSchema.GetAttributes<QueryFilterAttribute>(TypeAccessor.Type).Length == 0)
				return;

			// MappingAttributesCache returns a flat list `[own(t), ...interfaces, ...base]`. Walk the hierarchy
			// base→derived ourselves and apply each class's own attributes in declaration order. This gives
			// derived-class entries the final say (they overwrite inherited entries with the same key, and a
			// derived tombstone suppresses an inherited filter) while still honouring last-write-wins for
			// sequential calls on the same class (e.g. `HasQueryFilter("k", filter)` then `HasQueryFilter("k", null)`).
			var ordered = new List<string>();
			var entries = new Dictionary<string, EntityQueryFilter>(StringComparer.Ordinal);
			var visited = new HashSet<Type>();

			ApplyHierarchy(TypeAccessor.Type);

			if (entries.Count == 0)
				return;

			var list = new EntityQueryFilter[entries.Count];
			for (var i = 0; i < ordered.Count; i++)
				list[i] = entries[ordered[i]];

			QueryFilters = list;

			if (entries.TryGetValue(string.Empty, out var defaultEntry))
			{
				QueryFilterLambda = defaultEntry.FilterLambda;
				QueryFilterFunc   = defaultEntry.FilterFunc;
			}

			void ApplyHierarchy(Type t)
			{
				if (!visited.Add(t))
					return;

				if (t.BaseType != null && t.BaseType != typeof(object))
					ApplyHierarchy(t.BaseType);

				foreach (var intf in t.GetInterfaces())
					ApplyHierarchy(intf);

				var allAttrs = MappingSchema.GetAttributes<QueryFilterAttribute>(t);
				if (allAttrs.Length == 0)
					return;

				// Subtract attributes inherited from base/interfaces (reference identity via cache reuse) so we
				// only apply what's attached directly to `t`. Avoids double-application as we walk back up.
				HashSet<QueryFilterAttribute>? inherited = null;

				void CollectInherited(Type source)
				{
					var attrs = MappingSchema.GetAttributes<QueryFilterAttribute>(source);
					if (attrs.Length == 0)
						return;
					inherited ??= new HashSet<QueryFilterAttribute>();
					foreach (var a in attrs)
						inherited.Add(a);
				}

				if (t.BaseType != null && t.BaseType != typeof(object))
					CollectInherited(t.BaseType);

				foreach (var intf in t.GetInterfaces())
					CollectInherited(intf);

				foreach (var qf in allAttrs)
				{
					if (inherited != null && inherited.Contains(qf))
						continue;

					var key = qf.FilterKey ?? string.Empty;

					if (qf.FilterLambda == null && qf.FilterFunc == null)
					{
						if (entries.Remove(key))
							ordered.Remove(key);
						continue;
					}

					if (!entries.ContainsKey(key))
						ordered.Add(key);

					entries[key] = new EntityQueryFilter(key, qf.FilterLambda, qf.FilterFunc);
				}
			}
		}

		void Init(Action<MappingSchema, IEntityChangeDescriptor>? onEntityDescriptorCreated)
		{
			var hasInheritanceMapping = HasInheritanceMapping();
			var ta = MappingSchema.GetAttribute<TableAttribute>(TypeAccessor.Type);

			string? tableName = null;
			string? schema    = null;
			string? database  = null;
			string? server    = null;

			if (ta != null)
			{
				tableName                 = ta.Name;
				schema                    = ta.Schema;
				database                  = ta.Database;
				server                    = ta.Server;
				TableOptions              = ta.TableOptions;
				IsColumnAttributeRequired = ta.IsColumnAttributeRequired;
				HasTriggers               = ta.HasTriggers;
			}

			if (tableName == null)
			{
				tableName = TypeAccessor.Type.Name;

				if (TypeAccessor.Type.IsInterface && tableName.Length > 1 && tableName[0] == 'I')
					tableName = tableName.Substring(1);
			}

			Name = new SqlObjectName(tableName, Server: server, Database: database, Schema: schema);

			InitQueryFilters();

			InitializeDynamicColumnsAccessors(hasInheritanceMapping);

			List<ColumnAttribute>? attrs = null;
			var members = TypeAccessor.Members.Concat(
				MappingSchema.GetDynamicColumns(ObjectType).Select(dc => new MemberAccessor(TypeAccessor, dc, this)));

			foreach (var member in members)
			{
				var aa = MappingSchema.GetAttribute<AssociationAttribute>(TypeAccessor.Type, member.MemberInfo);

				if (aa != null)
				{
					_associations.Add(new AssociationDescriptor(
						MappingSchema,
						TypeAccessor.Type,
						member.MemberInfo,
						aa.GetThisKeys(),
						aa.GetOtherKeys(),
						aa.ExpressionPredicate,
						aa.Predicate,
						aa.QueryExpressionMethod,
						aa.QueryExpression,
						aa.Storage,
						aa.AssociationSetterExpressionMethod,
						aa.AssociationSetterExpression,
						aa.ConfiguredCanBeNull,
						aa.AliasName));
					continue;
				}

				var columnAttributes = MappingSchema.GetAttributes<ColumnAttribute>(TypeAccessor.Type, member.MemberInfo);

				if (columnAttributes.Length > 0)
				{
					var mappedMembers = new HashSet<string>(StringComparer.Ordinal);
					foreach (var ca in columnAttributes)
					{
						if (mappedMembers.Add(ca.MemberName ?? string.Empty) && ca.IsColumn)
						{
							if (ca.MemberName != null)
							{
								(attrs ??= new()).Add(new ColumnAttribute(member.Name, ca));
							}
							else
							{
								var cd = new ColumnDescriptor(MappingSchema, this, ca, member, hasInheritanceMapping);
								AddColumn(cd);
								_columnNames.Add(member.Name, cd);
							}
						}
					}
				}
				else if (
					(!IsColumnAttributeRequired && MappingSchema.IsScalarType(member.Type)) ||
					MappingSchema.HasAttribute<IdentityAttribute  >(TypeAccessor.Type, member.MemberInfo) ||
					MappingSchema.HasAttribute<PrimaryKeyAttribute>(TypeAccessor.Type, member.MemberInfo) ||
					MappingSchema.HasAttribute<NullableAttribute  >(TypeAccessor.Type, member.MemberInfo))
				{
					// Skip explicit interface implementations (e.g., ITuple.Length on ValueTuple) —
					// these are infrastructure members, not data columns.
					if (member.Name.Contains('.', StringComparison.Ordinal))
						continue;

					var cd = new ColumnDescriptor(MappingSchema, this, null, member, hasInheritanceMapping);
					AddColumn(cd);
					_columnNames.Add(member.Name, cd);
				}

				var caa = MappingSchema.GetAttribute<ColumnAliasAttribute>(TypeAccessor.Type, member.MemberInfo);

				if (caa != null)
				{
					_aliases ??= new Dictionary<string, string>(StringComparer.Ordinal);

					_aliases.Add(
						member.Name,
						caa.MemberName ?? throw new LinqToDBException($"The {nameof(ColumnAliasAttribute)} attribute of the '{TypeAccessor.Type}.{member.MemberInfo.Name}' must have MemberName."));
				}

				var ma = MappingSchema.GetAttribute<ExpressionMethodAttribute>(TypeAccessor.Type, member.MemberInfo);
				if (ma != null && ma.IsColumn)
				{
					_calculatedMembers ??= new List<MemberAccessor>();
					_calculatedMembers.Add(member);
				}
			}

			var typeColumnAttrs = MappingSchema.GetAttributes<ColumnAttribute>(TypeAccessor.Type);

			foreach (var attr in typeColumnAttrs)
				if (attr.IsColumn)
					SetColumn(attr, hasInheritanceMapping);
			if (attrs != null)
				foreach (var attr in attrs)
					if (attr.IsColumn)
						SetColumn(attr, hasInheritanceMapping);

			SkipModificationFlags = Columns.Aggregate(SkipModification.None, (s, c) => s | c.SkipModificationFlags);

			if (!hasInheritanceMapping)
				InitInheritanceMapping(onEntityDescriptorCreated);
		}

		void SetColumn(ColumnAttribute attr, bool hasInheritanceMapping)
		{
			if (attr.MemberName == null)
				throw new LinqToDBException($"The Column attribute of the '{TypeAccessor.Type}' type must have MemberName.");

			if (attr.MemberName.IndexOf('.', StringComparison.Ordinal) < 0)
			{
				var ex = TypeAccessor.GetOrCreateMemberAccessor(attr.MemberName);
				var cd = new ColumnDescriptor(MappingSchema, this, attr, ex, hasInheritanceMapping);

				if (_columnNames.Remove(attr.MemberName))
					_columns.RemoveAll(c => string.Equals(c.MemberName, attr.MemberName, StringComparison.Ordinal));

				AddColumn(cd);
				_columnNames.Add(attr.MemberName, cd);
			}
			else
			{
				var cd = new ColumnDescriptor(MappingSchema, this, attr, new MemberAccessor(TypeAccessor, attr.MemberName, this), hasInheritanceMapping);

				if (!string.IsNullOrWhiteSpace(attr.MemberName))
				{
					if (_columnNames.Remove(attr.MemberName))
						_columns.RemoveAll(c => string.Equals(c.MemberName, attr.MemberName, StringComparison.Ordinal));

					AddColumn(cd);
					_columnNames.Add(attr.MemberName, cd);
				}
			}
		}

		readonly Dictionary<string, ColumnDescriptor> _columnNames = new (StringComparer.Ordinal);

		/// <summary>
		/// Gets column descriptor by member name.
		/// </summary>
		/// <param name="memberName">Member name.</param>
		/// <returns>Returns column descriptor or <see langword="null"/>, if descriptor not found.</returns>
		public ColumnDescriptor? this[string memberName]
		{
			get
			{
				if (!_columnNames.TryGetValue(memberName, out var cd))
					if (Aliases != null && Aliases.TryGetValue(memberName, out var alias) && !string.Equals(memberName, alias, StringComparison.Ordinal))
						return this[alias];

				return cd;
			}
		}

		void InitInheritanceMapping(Action<MappingSchema, IEntityChangeDescriptor>? onEntityDescriptorCreated)
		{
			var mappingAttrs = MappingSchema.GetAttributes<InheritanceMappingAttribute>(ObjectType);

			if (mappingAttrs.Length == 0)
				return;

			_inheritanceMappings = new InheritanceMapping[mappingAttrs.Length];
			InheritanceRoot      = this;

			for (var i = 0; i < mappingAttrs.Length; i++)
			{
				var m = mappingAttrs[i];

				var mapping = new InheritanceMapping()
				{
					Code      = m.Code,
					IsDefault = m.IsDefault,
					Type      = m.Type,
				};

				_inheritanceMappings[i] = mapping;
			}

			var seenMemberNames = new HashSet<string>(StringComparer.Ordinal);

			foreach (var cd in Columns)
				seenMemberNames.Add(cd.MemberName);

			List<ColumnDescriptor>? siblingColumns = null;

			// A column from a sibling type is already represented when its C# member is the same
			// member we have merged (e.g. inherited from a shared base) — compared by member identity,
			// not by name, so two sibling types declaring distinct same-named members are kept apart.
			bool AlreadyMapped(ColumnDescriptor candidate)
			{
				foreach (var existing in Columns)
					if (existing.MemberInfo.EqualsTo(candidate.MemberInfo))
						return true;

				if (siblingColumns != null)
					foreach (var existing in siblingColumns)
						if (existing.MemberInfo.EqualsTo(candidate.MemberInfo))
							return true;

				return false;
			}

			// The root builds the descriptors of the types it maps itself rather than taking them from the descriptor
			// cache: it completes them with hierarchy-level state (InheritanceRoot, value siblings of the merged columns),
			// and a cached descriptor is already reachable by other threads, which may have built lambdas from its state
			// and may be building them right now. Graphs built here are private until this constructor returns; the cache
			// hands out the mapped types' descriptors from the root's graph (see MappingSchema.GetEntityDescriptor).
			var build  = _memberBuild = new MemberBuild(onEntityDescriptorCreated);
			var merged = new HashSet<Type>();

			using var scope = new RootBuildScope(this, EnterRootBuild(this, ((IConfigurationID)MappingSchema).ConfigurationID));

			Dictionary<ColumnDescriptor, List<ColumnDescriptor>>? valueSiblings = null;

			foreach (var m in _inheritanceMappings)
			{
				// a type mapped under several discriminator codes is merged once
				if (m.Type == ObjectType || !merged.Add(m.Type))
					continue;

				// already built when a descriptor-created callback read it - see TryGetFromRootBeingBuilt
				var ed = BuildMember(build, m.Type);

				foreach (var cd in ed.Columns)
				{
					if (AlreadyMapped(cd))
						continue;

					if (seenMemberNames.Add(cd.MemberName))
						AddColumn(cd);
					else
					{
						// A sibling type maps a distinct member that shares its C# name with one already
						// merged. It may target a different physical column (created/selected as its own)
						// or the same physical column as another sibling (collapsed to one field in
						// SqlTable). Either way it must be kept here so the per-type entity constructor
						// can assign this member — see EntityConstructorBase.BuildFullEntityExpressionInternal.
						(siblingColumns ??= []).Add(cd);

						// When it shares its physical column with an already-merged column, register it on
						// that column so inserts of a base-typed (mixed) source write the value from the
						// member matching each row's runtime type — see ColumnDescriptor.GetProviderValue.
						foreach (var existing in Columns)
						{
							if (string.Equals(existing.ColumnName, cd.ColumnName, StringComparison.Ordinal))
							{
								valueSiblings ??= new();

								if (!valueSiblings.TryGetValue(existing, out var list))
									valueSiblings.Add(existing, list = new());

								list.Add(cd);
								break;
							}
						}
					}
				}
			}

			if (valueSiblings != null)
			{
				foreach (var pair in valueSiblings)
				{
					pair.Key.SetValueSiblings([.. pair.Value]);
				}
			}

			_inheritanceMembers        = build.Members;
			_inheritanceSiblingColumns = siblingColumns == null ? [] : [.. siblingColumns];

			var discriminator = Columns.FirstOrDefault(x => x.IsDiscriminator)
				?? throw new LinqToDBException($"Inheritance Discriminator is not defined for the '{ObjectType}' hierarchy.");

			foreach (var m in _inheritanceMappings)
				m.Discriminator = discriminator;

			// order from most specific to least specific type to simplify work with hierarchies
			// where we need to handle more specific types first

			var rootTypes = _inheritanceMappings
				.Where(m => !_inheritanceMappings.Any(other =>
					m.Type != other.Type && m.Type.IsSubclassOf(other.Type)))
				.Select(m => m.Type)
				.ToList();

			Array.Sort(_inheritanceMappings, (x, y) =>
			{
				if (x == y)
					return 0;

				if (x.Type == y.Type)
					return 0;

				if (x.Type.IsAssignableFrom(y.Type))
					return 1;

				var xIsRoot = rootTypes.IndexOf(x.Type) >= 0;
				var yIsRoot = rootTypes.IndexOf(y.Type) >= 0;

				if (yIsRoot && !xIsRoot)
					return -1;

				if (xIsRoot && !yIsRoot)
					return 1;

				return -string.Compare(x.Type.FullName, y.Type.FullName, StringComparison.Ordinal);
			});
		}

		void AddColumn(ColumnDescriptor columnDescriptor)
		{
			_columns.Add(columnDescriptor);

			if (columnDescriptor.MemberAccessor.IsComplex)
				HasComplexColumns = true;
		}

		Dictionary<MemberInfo, ColumnDescriptor>? _columnsByMember;

		/// <summary>
		/// Returns column descriptor based on its MemberInfo
		/// </summary>
		/// <param name="memberInfo"></param>
		/// <returns></returns>
		public ColumnDescriptor? FindColumnDescriptor(MemberInfo memberInfo)
		{
			// Built lazily and kept: the query builder asks for a column descriptor once per generic assignment, so
			// a linear scan here is walked once per column per constructor — millions of comparisons on a wide
			// entity (#5719). First-wins mirrors the FirstOrDefault this replaces.
			// Read the field once: the null check must not be able to disagree with the lookup below. The factory
			// is behind that check so the delegate is only allocated while the cache is still cold.
			// (the older reference assemblies do not annotate EnsureInitialized as returning non-null)
			var byMember = _columnsByMember ?? LazyInitializer.EnsureInitialized(ref _columnsByMember, BuildColumnsByMember)!;

			return byMember.TryGetValue(memberInfo, out var found) ? found : null;
		}

		Dictionary<MemberInfo, ColumnDescriptor> BuildColumnsByMember()
		{
			var byMember = new Dictionary<MemberInfo, ColumnDescriptor>(Columns.Count);

			foreach (var c in Columns)
				byMember.TryAdd(c.MemberInfo, c);

			return byMember;
		}

		/// <summary>
		/// Returns association descriptor based on its MemberInfo
		/// </summary>
		/// <param name="memberInfo"></param>
		/// <returns></returns>
		public AssociationDescriptor? FindAssociationDescriptor(MemberInfo memberInfo)
		{
			return Associations.FirstOrDefault(a => a.MemberInfo.EqualsTo(memberInfo, ObjectType));
		}

		#region Dynamic Columns
		/// <summary>
		/// Gets the dynamic columns store descriptor.
		/// </summary>
		public ColumnDescriptor?   DynamicColumnsStore { get; private set; }

		/// <summary>
		/// Gets or sets optional dynamic column value getter expression with following signature:
		/// <code>
		/// object Getter(TEntity entity, string propertyName, object defaultValue);
		/// </code>
		/// </summary>
		internal LambdaExpression? DynamicColumnGetter { get; private set; }

		/// <summary>
		/// Gets or sets optional dynamic column storage initialization setter expression with following signature:
		/// <code>
		/// void Setter(TEntity entity);
		/// </code>
		/// </summary>
		internal LambdaExpression? DynamicColumnStorageInitializer { get; private set; }

		/// <summary>
		/// Gets or sets optional dynamic column value setter expression with following signature:
		/// <code>
		/// void Setter(TEntity entity, string propertyName, object value);
		/// </code>
		/// </summary>
		internal LambdaExpression? DynamicColumnSetter { get; private set; }

		private void InitializeDynamicColumnsAccessors(bool hasInheritanceMapping)
		{
			// initialize dynamic columns store accessors
			List<MappingAttribute>?                                   dynamicStoreAttributes = null;
			Dictionary<DynamicColumnsStoreAttribute, MemberAccessor>? storeMembers           = null;

			var accessors = MappingSchema.GetAttribute<DynamicColumnAccessorAttribute>(TypeAccessor.Type);
			if (accessors != null)
			{
#pragma warning disable CA1508 // Avoid dead conditional code : analyzer bug
				(dynamicStoreAttributes ??= new()).Add(accessors);
#pragma warning restore CA1508 // Avoid dead conditional code
			}

			foreach (var member in TypeAccessor.Members)
			{
				// dynamic columns store property
				var dcsProp = MappingSchema.GetAttribute<DynamicColumnsStoreAttribute>(TypeAccessor.Type, member.MemberInfo);

				if (dcsProp != null)
				{
					(dynamicStoreAttributes ??= new()).Add(dcsProp);
					(storeMembers ??= new()).Add(dcsProp, member);
				}
			}

			if (dynamicStoreAttributes != null)
			{
				MappingAttribute dynamicStoreAttribute;
				if (dynamicStoreAttributes.Count > 1)
				{
					var orderedAttributes = MappingSchema.SortByConfiguration(dynamicStoreAttributes).Take(2).ToArray();

					if (string.Equals(orderedAttributes[1].Configuration, orderedAttributes[0].Configuration, StringComparison.Ordinal))
						throw new LinqToDBException($"Multiple dynamic store configuration attributes with same configuration found for {TypeAccessor.Type}");

					dynamicStoreAttribute = orderedAttributes[0];
				}
				else
					dynamicStoreAttribute = dynamicStoreAttributes[0];

				var objParam          = Expression.Parameter(TypeAccessor.Type, "obj");
				var propNameParam     = Expression.Parameter(typeof(string), "propertyName");
				var defaultValueParam = Expression.Parameter(typeof(object), "defaultValue");
				var valueParam        = Expression.Parameter(typeof(object), "value");

				if (dynamicStoreAttribute is DynamicColumnsStoreAttribute storeAttribute)
				{
					var member          = storeMembers![storeAttribute];
					DynamicColumnsStore = new ColumnDescriptor(MappingSchema, this, new ColumnAttribute(member.Name), member, hasInheritanceMapping);

					// getter expression
					var storageType = member.MemberInfo.GetMemberType();
					var storedType  = storageType.GetGenericArguments()[1];
					var outVar      = Expression.Variable(storedType);

					var tryGetValueMethodInfo = storageType.GetMethod("TryGetValue");

					if (tryGetValueMethodInfo == null)
						throw new LinqToDBException("Storage property do not have method 'TryGetValue'");

					// get value via "Item" accessor; we're not null-checking
					DynamicColumnGetter =
						Expression.Lambda(
							Expression.Block(
								new[] { outVar },
								Expression.IfThen(
									Expression.Not(
										Expression.Call(
											Expression.MakeMemberAccess(
												objParam,
												member.MemberInfo),
											tryGetValueMethodInfo,
											propNameParam,
											outVar)),
									Expression.Assign(outVar, defaultValueParam)),
								outVar),
							objParam,
							propNameParam,
							defaultValueParam);

					// if null, create new dictionary; then assign value
					DynamicColumnStorageInitializer = Expression.Lambda(
						Expression.IfThen(
							Expression.ReferenceEqual(
								Expression.MakeMemberAccess(objParam, member.MemberInfo),
								ExpressionInstances.UntypedNull),
							Expression.Assign(
								Expression.MakeMemberAccess(objParam, member.MemberInfo),
								Expression.New(typeof(Dictionary<string, object>)))),
						objParam);
					DynamicColumnSetter =
						Expression.Lambda(
							Expression.Assign(
								Expression.Property(
									Expression.MakeMemberAccess(objParam, member.MemberInfo),
									"Item",
									propNameParam),
								Expression.Convert(valueParam, typeof(object))),
							objParam,
							propNameParam,
							valueParam);
				}
				else
				{
					var accessorsAttribute = (DynamicColumnAccessorAttribute)dynamicStoreAttribute;

					if (accessorsAttribute.GetterMethod != null)
					{
						var mi = TypeAccessor.Type.GetMethod(accessorsAttribute.GetterMethod, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;

						if (mi.IsStatic)
							DynamicColumnGetter =
								Expression.Lambda(
									Expression.Call(
										mi,
										objParam,
										propNameParam,
										defaultValueParam),
									objParam,
									propNameParam,
									defaultValueParam);
						else
							DynamicColumnGetter =
								Expression.Lambda(
									Expression.Call(
										objParam,
										mi,
										propNameParam,
										defaultValueParam),
									objParam,
									propNameParam,
									defaultValueParam);
					}
					else if (accessorsAttribute.GetterExpressionMethod != null)
						DynamicColumnGetter = TypeAccessor.Type.GetExpressionFromExpressionMember<LambdaExpression>(accessorsAttribute.GetterExpressionMethod);
					else
						DynamicColumnGetter = accessorsAttribute.GetterExpression;

					if (accessorsAttribute.SetterMethod != null)
					{
						var mi = TypeAccessor.Type.GetMethod(accessorsAttribute.SetterMethod, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;

						if (mi.IsStatic)
							DynamicColumnSetter =
								Expression.Lambda(
									Expression.Call(
										mi,
										objParam,
										propNameParam,
										valueParam),
									objParam,
									propNameParam,
									valueParam);
						else
							DynamicColumnSetter =
								Expression.Lambda(
									Expression.Call(
										objParam,
										mi,
										propNameParam,
										valueParam),
									objParam,
									propNameParam,
									valueParam);
					}
					else if (accessorsAttribute.SetterExpressionMethod != null)
						DynamicColumnSetter = TypeAccessor.Type.GetExpressionFromExpressionMember<LambdaExpression>(accessorsAttribute.SetterExpressionMethod);
					else
						DynamicColumnSetter = accessorsAttribute.SetterExpression;

					if (accessorsAttribute.StorageInitializerExpressionMethod != null)
						DynamicColumnStorageInitializer = TypeAccessor.Type.GetExpressionFromExpressionMember<LambdaExpression>(accessorsAttribute.StorageInitializerExpressionMethod);
				}
			}

			TypeAccessor.SetSettersInitExpression(this);
		}
		#endregion
	}
}
