using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Threading;

using LinqToDB;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

// .NET Framework is left out: unloading of collectible assemblies there has not been verified with this scenario.
#if !NETFRAMEWORK
namespace Tests.Linq
{
	/// <summary>
	/// An entity type emitted into a collectible assembly must be unloadable once the application drops it and clears the caches.
	/// </summary>
	[TestFixture]
	// The test asserts that a type is collected, and it clears the process-wide caches.
	[NonParallelizable]
	public class CollectibleTypeTests : TestBase
	{
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6933")]
		public void EntityFromCollectibleAssemblyIsUnloaded([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var entityType = RunQueriesOnEmittedEntity(this, context);

			LinqToDB.Linq.Tools.ClearAllCaches();

			// Unloading a collectible assembly takes several collections, and a thread pool work item that was queued while
			// the queries ran may still hold a cache for a moment, so poll instead of collecting a fixed number of times.
			for (var i = 0; i < 50 && entityType.IsAlive; i++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();

				if (entityType.IsAlive)
					Thread.Sleep(10);
			}

			entityType.IsAlive.ShouldBeFalse();
		}

		// The emitted type dies only when its collectible assembly is unloaded, so a weak reference to it tells whether anything still holds the assembly.
		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference RunQueriesOnEmittedEntity(CollectibleTypeTests test, string context)
		{
			var type = EmitEntity();

			typeof(CollectibleTypeTests)
				.GetMethod(nameof(RunQueries), BindingFlags.NonPublic | BindingFlags.Static)!
				.MakeGenericMethod(type)
				.Invoke(null, [test, context]);

			return new WeakReference(type);
		}

		static void RunQueries<T>(CollectibleTypeTests test, string context)
			where T : class, new()
		{
			using var db    = test.GetDataConnection(context, new MappingSchema());
			using var table = db.CreateLocalTable<T>();

			var id   = typeof(T).GetProperty("Id")!;
			var name = typeof(T).GetProperty("Name")!;

			for (var i = 1; i <= 3; i++)
			{
				var item = new T();

				id.  SetValue(item, i);
				name.SetValue(item, "n" + i);

				db.Insert(item);
			}

			var first = new T();

			id.  SetValue(first, 1);
			name.SetValue(first, "m1");

			db.Update(first);
			db.Delete(first);

			var list = table
				.Where(x => Sql.Property<int>(x, "Id") > 1)
				.OrderBy(x => Sql.Property<string>(x, "Name"))
				.ToList();

			list.Count.ShouldBe(2);
		}

		static Type EmitEntity()
		{
			var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("CollectibleEntities"), AssemblyBuilderAccess.RunAndCollect);
			var module   = assembly.DefineDynamicModule("CollectibleEntities");
			var builder  = module.DefineType("CollectibleEntity", TypeAttributes.Public | TypeAttributes.Class);

			builder.SetCustomAttribute(new CustomAttributeBuilder(typeof(TableAttribute).GetConstructor(Type.EmptyTypes)!, []));

			DefineColumn(builder, "Id",   typeof(int),    isPrimaryKey: true);
			DefineColumn(builder, "Name", typeof(string), isPrimaryKey: false);

			builder.DefineDefaultConstructor(MethodAttributes.Public);

			return builder.CreateType();
		}

		static void DefineColumn(TypeBuilder builder, string name, Type type, bool isPrimaryKey)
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

			property.SetCustomAttribute(new CustomAttributeBuilder(typeof(ColumnAttribute).GetConstructor(Type.EmptyTypes)!, []));

			if (isPrimaryKey)
				property.SetCustomAttribute(new CustomAttributeBuilder(typeof(PrimaryKeyAttribute).GetConstructor(Type.EmptyTypes)!, []));
		}
	}
}
#endif
