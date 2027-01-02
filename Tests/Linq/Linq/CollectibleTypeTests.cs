using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Threading;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

// .NET Framework is left out: unloading of collectible assemblies there has not been verified with these scenarios.
#if !NETFRAMEWORK
namespace Tests.Linq
{
	/// <summary>
	/// Types emitted into a collectible assembly must be unloadable once the application drops them and clears the caches.
	/// Each test maps a different shape, because each shape reaches different caches.
	/// The remote contexts are left out: the tests open a plain <see cref="DataConnection"/> in this process, the way an
	/// application connects, and a remote context would create its own on the server side.
	/// </summary>
	[TestFixture]
	// The tests assert that a type is collected, and they clear the process-wide caches.
	[NonParallelizable]
	public class CollectibleTypeTests : TestBase
	{
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6933")]
		public void PlainEntityIsUnloaded([DataSources(false)] string context, [Values] Schema schema)
		{
			AssertUnloaded(RunInCollectibleAssembly(nameof(RunPlainEntity), static module =>
			{
				var entity = DefineEntity(module, "Entity");

				DefineColumn(entity, "Id",   typeof(int),    Column(), PrimaryKey());
				DefineColumn(entity, "Name", typeof(string), Column());

				return [entity.CreateType()];
			}, context, schema));
		}

		static void RunPlainEntity<T>(string context, Schema schema)
			where T : class, new()
		{
			using var db    = Connect(context, GetMappingSchema(schema));
			using var table = db.CreateLocalTable<T>();

			for (var i = 1; i <= 3; i++)
				db.Insert(Create<T>(("Id", i), ("Name", "n" + i)));

			var first = Create<T>(("Id", 1), ("Name", "m1"));

			db.Update(first);
			db.Delete(first);

			var list = table
				.Where(x => Sql.Property<int>(x, "Id") > 1)
				.OrderBy(x => Sql.Property<string>(x, "Name"))
				.ToList();

			list.Count.ShouldBe(2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6933")]
		public void EnumColumnIsUnloaded([DataSources(false)] string context, [Values] Schema schema)
		{
			AssertUnloaded(RunInCollectibleAssembly(nameof(RunEnumColumn), static module =>
			{
				var kind = module.DefineEnum("Kind", TypeAttributes.Public, typeof(int));

				kind.DefineLiteral("A", 1);
				kind.DefineLiteral("B", 2);

				var kindType = kind.CreateType();
				var entity   = DefineEntity(module, "Entity");

				DefineColumn(entity, "Id",   typeof(int), Column(), PrimaryKey());
				DefineColumn(entity, "Kind", kindType,    Column());

				return [entity.CreateType(), kindType];
			}, context, schema));
		}

		static void RunEnumColumn<T,TKind>(string context, Schema schema)
			where T     : class, new()
			where TKind : struct, Enum
		{
			using var db    = Connect(context, GetMappingSchema(schema));
			using var table = db.CreateLocalTable<T>();

			for (var i = 1; i <= 3; i++)
				db.Insert(Create<T>(("Id", i), ("Kind", Enum.ToObject(typeof(TKind), i == 1 ? 1 : 2))));

			// x => x.Kind == TKind.B, as the compiler writes it: both sides converted to the underlying type.
			var x    = Expression.Parameter(typeof(T), "x");
			var isB  = Expression.Lambda<Func<T,bool>>(Expression.Equal(Expression.Convert(Expression.Property(x, "Kind"), typeof(int)), Expression.Constant(2)), x);
			var list = table
				.Where(isB)
				.ToList();

			list.Count.ShouldBe(2);

			var kind = typeof(T).GetProperty("Kind")!.GetValue(list[0]);

			kind.ShouldBe(Enum.ToObject(typeof(TKind), 2));
		}

		// The Any() over the association is a correlated subquery, which YDB refuses.
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6933")]
		public void AssociationWithLoadWithIsUnloaded([DataSources(false)] string context, [Values] Schema schema)
		{
			AssertUnloaded(RunInCollectibleAssembly(nameof(RunAssociation), static module =>
			{
				var parent = DefineEntity(module, "Parent");
				var child  = DefineEntity(module, "Child");

				DefineColumn(child, "Id",       typeof(int), Column(), PrimaryKey());
				DefineColumn(child, "ParentId", typeof(int), Column());

				DefineColumn(parent, "Id", typeof(int), Column(), PrimaryKey());
				DefineColumn(parent, "Children", typeof(List<>).MakeGenericType(child), Attribute<AssociationAttribute>(("ThisKey", "Id"), ("OtherKey", "ParentId")));

				var childType = child.CreateType();

				return [parent.CreateType(), childType];
			}, context, schema));
		}

		static void RunAssociation<TParent,TChild>(string context, Schema schema)
			where TParent : class, new()
			where TChild  : class, new()
		{
			using var db       = Connect(context, GetMappingSchema(schema));
			using var parents  = db.CreateLocalTable<TParent>();
			using var children = db.CreateLocalTable<TChild>();

			db.Insert(Create<TParent>(("Id", 1)));
			db.Insert(Create<TParent>(("Id", 2)));
			db.Insert(Create<TChild>(("Id", 1), ("ParentId", 1)));
			db.Insert(Create<TChild>(("Id", 2), ("ParentId", 1)));

			var p           = Expression.Parameter(typeof(TParent), "p");
			var navigation  = Expression.Property(p, "Children");
			var loadWith    = Expression.Lambda<Func<TParent,IEnumerable<TChild>?>>(navigation, p);
			var anyMethod   = typeof(Enumerable)
				.GetMethods()
				.Single(m => m.Name == nameof(Enumerable.Any) && m.GetParameters().Length == 1)
				.MakeGenericMethod(typeof(TChild));
			var hasChildren = Expression.Lambda<Func<TParent,bool>>(Expression.Call(anyMethod, navigation), p);

			var loaded = parents
				.LoadWith(loadWith)
				.Where(hasChildren)
				.ToList();

			loaded.Count.ShouldBe(1);

			var loadedChildren = (List<TChild>)typeof(TParent).GetProperty("Children")!.GetValue(loaded[0])!;

			loadedChildren.Count.ShouldBe(2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6933")]
		public void InheritanceMappingIsUnloaded([DataSources(false)] string context)
		{
			// A fresh schema only: the inheritance mapping is configuration, and configuring the default schema would keep the types.
			AssertUnloaded(RunInCollectibleAssembly(nameof(RunInheritance), static module =>
			{
				var root    = DefineEntity(module, "Root");
				var derived = module.DefineType("Derived", TypeAttributes.Public | TypeAttributes.Class, root);

				DefineColumn(root, "Id",   typeof(int), Column(), PrimaryKey());
				DefineColumn(root, "Code", typeof(int), Attribute<ColumnAttribute>(("IsDiscriminator", true)));

				var rootType = root.CreateType();

				// The default constructor calls the base one, which exists only once the base type is created.
				derived.DefineDefaultConstructor(MethodAttributes.Public);

				return [rootType, derived.CreateType()];
			}, context));
		}

		static void RunInheritance<TRoot,TDerived>(string context)
			where TRoot    : class, new()
			where TDerived : class, TRoot, new()
		{
			// Fluent mapping: an emitted [InheritanceMapping] stores its type by name, which cannot be resolved for a dynamic assembly.
			var schema = new MappingSchema();
			var x      = Expression.Parameter(typeof(TRoot), "x");
			var code   = Expression.Lambda<Func<TRoot,int>>(Expression.Property(x, "Code"), x);

			new FluentMappingBuilder(schema)
				.Entity<TRoot>()
					.Inheritance(code, 1, typeof(TRoot), isDefault: true)
					.Inheritance(code, 2, typeof(TDerived))
				.Build();

			using var db    = Connect(context, schema);
			using var table = db.CreateLocalTable<TRoot>();

			db.Insert(Create<TRoot>   (("Id", 1), ("Code", 1)));
			db.Insert(Create<TDerived>(("Id", 2), ("Code", 2)));
			db.Insert(Create<TDerived>(("Id", 3), ("Code", 2)));

			var derivedOnClient = table
				.ToList()
				.OfType<TDerived>()
				.Count();

			var derivedOnServer = table
				.OfType<TDerived>()
				.Count();

			derivedOnClient.ShouldBe(2);
			derivedOnServer.ShouldBe(2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6933")]
		public void ValueConverterAndExpressionMethodAreUnloaded([DataSources(false)] string context, [Values] Schema schema)
		{
			AssertUnloaded(RunInCollectibleAssembly(nameof(RunValueConverterAndExpressionMethod), static module =>
			{
				var entity = DefineEntity(module, "Entity");

				DefineColumn(entity, "Id",   typeof(int),    Column(), PrimaryKey());
				DefineColumn(entity, "Name", typeof(string), Column(), Attribute<ValueConverterAttribute>(("ConverterType", typeof(UpperCaseConverter))));

				return [entity.CreateType()];
			}, context, schema));
		}

		static void RunValueConverterAndExpressionMethod<T>(string context, Schema schema)
			where T : class, new()
		{
			using var db    = Connect(context, GetMappingSchema(schema));
			using var table = db.CreateLocalTable<T>();

			for (var i = 1; i <= 3; i++)
				db.Insert(Create<T>(("Id", i), ("Name", "n" + i)));

			var list = table
				.Where(x => IdPlusOne(x) > 2)
				.OrderBy(x => Sql.Property<int>(x, "Id"))
				.ToList();

			list.Count.ShouldBe(2);

			var name = typeof(T).GetProperty("Name")!.GetValue(list[0]);

			name.ShouldBe("N2");
		}

		[ExpressionMethod(nameof(IdPlusOneImpl))]
		static int IdPlusOne<T>(T entity)
		{
			throw new InvalidOperationException();
		}

		static Expression<Func<T,int>> IdPlusOneImpl<T>()
		{
			return entity => Sql.Property<int>(entity, "Id") + 1;
		}

		sealed class UpperCaseConverter : ValueConverter<string,string>
		{
			public UpperCaseConverter() : base(static v => v.ToUpperInvariant(), static v => v, handlesNulls: false)
			{
			}
		}

		static void AssertUnloaded(WeakReference type)
		{
			LinqToDB.Linq.Tools.ClearAllCaches();

			// Unloading a collectible assembly takes several collections, and a thread pool work item that was queued while
			// the queries ran may still hold a cache for a moment, so poll instead of collecting a fixed number of times.
			for (var i = 0; i < 50 && type.IsAlive; i++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();

				if (type.IsAlive)
					Thread.Sleep(10);
			}

			type.IsAlive.ShouldBeFalse();
		}

		public enum Schema
		{
			// A new MappingSchema for the connection.
			Fresh,
			// No schema: the provider's own one.
			Provider,
			// MappingSchema.Default, which the connection combines with the provider's one.
			Default,
		}

		static MappingSchema? GetMappingSchema(Schema schema)
		{
			return schema switch
			{
				Schema.Fresh    => new MappingSchema(),
				Schema.Provider => null,
				_               => MappingSchema.Default,
			};
		}

		// A plain DataConnection: the test base adds options of its own, and they would make the connection build its own
		// combined schema instead of the cached one an application gets.
		static DataConnection Connect(string context, MappingSchema? schema)
		{
			var options = new DataOptions()
				.UseConfiguration(context);

			if (schema != null)
				options = options.UseMappingSchema(schema);

			return new DataConnection(options);
		}

		// Emits the types, runs the generic method over them, and returns a weak reference to the first type: a type dies only
		// when its collectible assembly is unloaded, so the reference tells whether anything still holds the assembly.
		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference RunInCollectibleAssembly(string methodName, Func<ModuleBuilder,Type[]> emit, params object[] arguments)
		{
			var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("CollectibleEntities"), AssemblyBuilderAccess.RunAndCollect);
			var types    = emit(assembly.DefineDynamicModule("CollectibleEntities"));

			typeof(CollectibleTypeTests)
				.GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Static)!
				.MakeGenericMethod(types)
				// Unwrapped, so that a provider's refusal reaches the test as the exception the provider throws.
				.Invoke(null, BindingFlags.DoNotWrapExceptions, null, arguments, null);

			return new WeakReference(types[0]);
		}

		static T Create<T>(params (string Name, object Value)[] values)
			where T : new()
		{
			var item = new T();

			foreach (var (name, value) in values)
				typeof(T).GetProperty(name)!.SetValue(item, value);

			return item;
		}

		static TypeBuilder DefineEntity(ModuleBuilder module, string name)
		{
			var builder = module.DefineType(name, TypeAttributes.Public | TypeAttributes.Class);

			// The prefix keeps the local tables away from the shared test tables (Parent, Child); the name is explicit so that a
			// derived entity, which inherits the attribute, maps to the same table.
			builder.SetCustomAttribute(Attribute<TableAttribute>(("Name", "Collectible" + name)));
			builder.DefineDefaultConstructor(MethodAttributes.Public);

			return builder;
		}

		static void DefineColumn(TypeBuilder builder, string name, Type type, params CustomAttributeBuilder[] attributes)
		{
			const MethodAttributes accessorAttributes = MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig;

			var field    = builder.DefineField("_" + name, type, FieldAttributes.Private);
			var property = builder.DefineProperty(name, PropertyAttributes.None, type, null);
			var getter   = builder.DefineMethod("get_" + name, accessorAttributes, type, Type.EmptyTypes);
			var il       = getter.GetILGenerator();

			il.Emit(OpCodes.Ldarg_0);
			il.Emit(OpCodes.Ldfld, field);
			il.Emit(OpCodes.Ret);

			var setter = builder.DefineMethod("set_" + name, accessorAttributes, null, [type]);

			il = setter.GetILGenerator();

			il.Emit(OpCodes.Ldarg_0);
			il.Emit(OpCodes.Ldarg_1);
			il.Emit(OpCodes.Stfld, field);
			il.Emit(OpCodes.Ret);

			property.SetGetMethod(getter);
			property.SetSetMethod(setter);

			foreach (var attribute in attributes)
				property.SetCustomAttribute(attribute);
		}

		static CustomAttributeBuilder Column()
		{
			return Attribute<ColumnAttribute>();
		}

		static CustomAttributeBuilder PrimaryKey()
		{
			return Attribute<PrimaryKeyAttribute>();
		}

		static CustomAttributeBuilder Attribute<TAttribute>(params (string Name, object Value)[] properties)
			where TAttribute : Attribute
		{
			var propertyInfos = properties
				.Select(static p => typeof(TAttribute).GetProperty(p.Name)!)
				.ToArray();

			var values = properties
				.Select(static p => p.Value)
				.ToArray();

			return new CustomAttributeBuilder(
				typeof(TAttribute).GetConstructor(Type.EmptyTypes)!,
				[],
				propertyInfos,
				values);
		}
	}
}
#endif
