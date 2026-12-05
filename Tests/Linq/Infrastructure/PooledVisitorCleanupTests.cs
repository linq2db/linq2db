using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Internal.SqlQuery.Visitors;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

using NUnit.Framework;

using Shouldly;

namespace Tests.Infrastructure
{
	// A walk that throws (a remote request's work budget, a stack hop limit) returns its pooled visitor with the walk's state
	// still set, so the pool's reset must restore every field a walk writes: the next query that rents the instance reads it.
	[TestFixture]
	public class PooledVisitorCleanupTests
	{
		const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
		const BindingFlags StaticFields   = BindingFlags.Static   | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

		// every static pool of a query visitor, generic holders closed over object, so a pool added later is covered
		static IEnumerable<FieldInfo> PoolFields()
		{
			foreach (var type in typeof(QueryElementVisitor).Assembly.GetTypes())
			{
				var closed = type;

				if (type.IsGenericTypeDefinition)
				{
					var arguments = type
						.GetGenericArguments()
						.Select(static _ => typeof(object))
						.ToArray();

					try
					{
						closed = type.MakeGenericType(arguments);
					}
					catch (ArgumentException)
					{
						continue;
					}
				}

				foreach (var field in closed.GetFields(StaticFields))
				{
					if (field.FieldType.IsGenericType
						&& field.FieldType.GetGenericTypeDefinition() == typeof(ObjectPool<>)
						&& typeof(QueryElementVisitor).IsAssignableFrom(field.FieldType.GetGenericArguments()[0]))
						yield return field;
				}
			}
		}

		static IEnumerable<TestCaseData> Pools()
			=> PoolFields()
				.Select(static f => new TestCaseData(f)
					.SetArgDisplayNames($"{f.DeclaringType!.Name}.{f.Name}"));

		[Test]
		public void PoolsAreFound()
		{
			PoolFields()
				.Select(static f => f.FieldType.GetGenericArguments()[0])
				.ShouldContain(typeof(SelectQueryOptimizerVisitor));
		}

		[TestCaseSource(nameof(Pools))]
		public void CleanupRestoresAFreshInstance(FieldInfo poolField)
		{
			var pool    = poolField.GetValue(null)!;
			var factory = PoolDelegate(pool, "_factory");
			var cleanup = PoolDelegate(pool, "_cleanup");

			var fresh  = factory.DynamicInvoke()!;
			var used   = factory.DynamicInvoke()!;
			var checks = new List<Action<List<string>>>();

			// a reset may start a walk's fields from other values than their defaults: the reference is a reset fresh instance
			cleanup.DynamicInvoke(fresh);

			Mutate(fresh, used, used.GetType().Name, checks, new List<object>());

			// the pool's own reset, as it runs when the instance is returned
			cleanup.DynamicInvoke(used);

			var stale = new List<string>();

			foreach (var check in checks)
				check(stale);

			stale.ShouldBeEmpty();
		}

		static Delegate PoolDelegate(object pool, string name)
		{
			var field = pool
				.GetType()
				.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;

			return (Delegate)field.GetValue(pool)!;
		}

		sealed class SetRow
		{
			[Column] public int Id    { get; set; }
			[Column] public int Value { get; set; }
		}

		static string LocalUnion()
		{
			// the query cache must not answer: the optimizer runs on every render
			using var db = new DataConnection(new DataOptions()
				.UseSQLite("Data Source=:memory:", SQLiteProvider.Microsoft)
				.UseDisableQueryCache(true));

			var table = db.GetTable<SetRow>();

			return table.Select(r => r.Id)
				.Union(table.Where(r => r.Value > 1).Select(r => r.Value))
				.ToSqlQuery().Sql;
		}

		// the work budget is the one way to throw at a chosen point of a walk: entered here, it charges every visit
		static Exception? RenderUnderBudget(long limit)
		{
			var budgetType = typeof(QueryElementVisitor).Assembly.GetType("LinqToDB.Internal.Remote.RemoteRequestBudget", true)!;
			var budget     = Activator.CreateInstance(budgetType, limit)!;
			var scope      = (IDisposable)budgetType.GetMethod("Enter", BindingFlags.Static | BindingFlags.Public)!.Invoke(null, [budget])!;

			try
			{
				LocalUnion();
				return null;
			}
			catch (LinqToDBException ex)
			{
				return ex;
			}
			finally
			{
				scope.Dispose();
			}
		}

		// The pooled optimizer, thrown out of a set-operator visit, goes back to the pool; the next query that rents it must
		// render as before. Measured without the reset of _correcting: the union's branches stay nested subqueries
		// (SELECT [t3].[Id] FROM (SELECT [t1].[Id] FROM (SELECT [r_1].[Id] FROM (SELECT [r].[Id] FROM [SetRow] [r]) ...).
		// A stale _currentSetOperator alone renders this query unchanged; the cleanup guard above carries its red.
		[Test, NonParallelizable]
		public void ThrowInsideASetOperatorLeavesTheOptimizerClean()
		{
			var expected = LocalUnion();
			var landed   = false;

			for (var limit = 1; !landed; limit++)
			{
				var failure = RenderUnderBudget(limit);

				failure.ShouldNotBeNull("the scan passed the query's whole work without a throw in the set-operator visit");

				landed = failure.StackTrace?.IndexOf("SelectQueryOptimizerVisitor.VisitSqlSetOperator", StringComparison.Ordinal) >= 0;
			}

			LocalUnion().ShouldBe(expected);
		}

		// a visitor, the stack guard and any other object with a Cleanup method are walk state owned by the instance
		static bool IsOwnedState(object value)
		{
			if (value is QueryElementVisitor or StackGuard)
				return true;

			var type    = value.GetType();
			var cleanup = type.GetMethod("Cleanup", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);

			return type.Assembly == typeof(QueryElementVisitor).Assembly && cleanup != null;
		}

		static void Mutate(object fresh, object used, string path, List<Action<List<string>>> checks, List<object> visited)
		{
			for (var type = used.GetType(); type != null && type != typeof(object); type = type.BaseType)
			{
				foreach (var field in type.GetFields(InstanceFields))
				{
					var name       = $"{path}.{field.Name}";
					var freshValue = field.GetValue(fresh);
					var usedValue  = field.GetValue(used);

					if (freshValue != null && usedValue != null && !ReferenceEquals(freshValue, usedValue) && IsOwnedState(usedValue))
					{
						if (!visited.Any(v => ReferenceEquals(v, usedValue)))
						{
							visited.Add(usedValue);
							Mutate(freshValue, usedValue, name, checks, visited);
						}

						continue;
					}

					if (field.IsInitOnly)
					{
						// a walk collection the instance owns: filled, then expected back at its fresh count
						if (usedValue != null && Count(usedValue) is { } before && TryAddItem(usedValue) && Count(usedValue) > before)
						{
							var expected = Count(freshValue!);

							checks.Add(stale =>
							{
								var after = Count(field.GetValue(used)!);

								if (after != expected)
									stale.Add($"{name}: {after} items, fresh {expected}");
							});
						}

						continue;
					}

					if (!TryChange(field.FieldType, freshValue, out var changed))
						continue;

					field.SetValue(used, changed);

					checks.Add(stale =>
					{
						var after = field.GetValue(used);

						if (!SameAsFresh(freshValue, after))
							stale.Add($"{name}: {after ?? "null"}, fresh {freshValue ?? "null"}");
					});
				}
			}
		}

		static bool SameAsFresh(object? fresh, object? after)
		{
			if (fresh == null)
				return after == null || Count(after) == 0;

			return fresh.GetType().IsValueType ? fresh.Equals(after) : ReferenceEquals(fresh, after);
		}

		static int? Count(object value)
		{
			var property = value
				.GetType()
				.GetProperty("Count", BindingFlags.Instance | BindingFlags.Public);

			return property != null && property.PropertyType == typeof(int) ? (int)property.GetValue(value)! : null;
		}

		static bool TryAddItem(object collection)
		{
			var methods = collection
				.GetType()
				.GetMethods(BindingFlags.Instance | BindingFlags.Public);

			foreach (var method in methods)
			{
				if (method.Name is not ("Add" or "Push" or "Enqueue"))
					continue;

				var parameters = method.GetParameters();
				var args       = parameters
					.Select(p => Sample(p.ParameterType))
					.ToArray();

				if (args.Any(static a => a == null))
					continue;

				try
				{
					method.Invoke(collection, args);
					return true;
				}
				catch (TargetInvocationException)
				{
				}
			}

			return false;
		}

		// a value of the field's type that differs from the fresh one; reference fields a fresh instance already holds are
		// constructed with it (an owned object, or the visitor's configuration), not walk state
		static bool TryChange(Type type, object? fresh, out object? changed)
		{
			changed = null;

			var underlying = Nullable.GetUnderlyingType(type);

			if (type == typeof(bool))
				changed = !(bool)fresh!;
			else if (type.IsEnum)
				changed = Enum
					.GetValues(type)
					.Cast<object>()
					.FirstOrDefault(v => !v.Equals(fresh));
			else if (type.IsPrimitive && type != typeof(IntPtr) && type != typeof(UIntPtr))
				changed = Convert.ChangeType(Convert.ToInt64(fresh!, System.Globalization.CultureInfo.InvariantCulture) + 1, type, System.Globalization.CultureInfo.InvariantCulture);
			else if (underlying != null)
				changed = fresh == null && underlying.IsPrimitive && underlying != typeof(bool) ? Convert.ChangeType(7, underlying, System.Globalization.CultureInfo.InvariantCulture) : null;
			else if (!type.IsValueType && fresh == null)
				// an empty collection is filled, so that a reset that clears it can be told from one that does not
				changed = Sample(type) is { } sample && (Count(sample) is not 0 || TryAddItem(sample)) ? sample : null;

			return changed != null;
		}

		static object? Sample(Type type)
		{
			if (type == typeof(string))
				return "x";

			if (type.IsValueType)
				return Activator.CreateInstance(type);

			if (type.IsArray)
				return Array.CreateInstance(type.GetElementType()!, 1);

			if (type.IsAssignableFrom(typeof(SqlValue)))
				return new SqlValue(1);

			if (type.IsAssignableFrom(typeof(SelectQuery)))
				return new SelectQuery();

			if (typeof(Delegate).IsAssignableFrom(type) && !type.IsAbstract)
			{
				var invoke     = type.GetMethod("Invoke")!;
				var parameters = invoke
					.GetParameters()
					.Select(static p => Expression.Parameter(p.ParameterType));

				return Expression
					.Lambda(type, Expression.Default(invoke.ReturnType), parameters)
					.Compile();
			}

			if (type.IsAbstract || type.IsInterface)
				return null;

			if (type.GetConstructor(Type.EmptyTypes) != null)
			{
				try
				{
					return Activator.CreateInstance(type);
				}
				catch (TargetInvocationException)
				{
					return null;
				}
			}

#if NET
			return System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
#else
			return System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
#endif
		}
	}
}
