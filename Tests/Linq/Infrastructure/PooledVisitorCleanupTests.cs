using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB.Internal.Common;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Internal.SqlQuery.Visitors;
using LinqToDB.SqlQuery;

using NUnit.Framework;

using Shouldly;

namespace Tests.Infrastructure
{
	// A walk that throws (a stack hop limit, a translation error) returns its pooled visitor with the walk's state
	// still set, so the pool's reset must restore every field a walk writes: the next query that rents the instance reads it.
	[TestFixture]
	public class PooledVisitorCleanupTests
	{
		const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
		const BindingFlags StaticFields   = BindingFlags.Static   | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

		// every static pool of a linq2db type (query and expression visitors, builder state), generic holders closed, so a
		// pool added later is covered
		static IEnumerable<FieldInfo> PoolFields()
		{
			foreach (var type in typeof(QueryElementVisitor).Assembly.GetTypes())
			{
				if (Close(type) is not { } closed)
					continue;

				foreach (var field in closed.GetFields(StaticFields))
				{
					if (IsPool(field) && field.FieldType.GetGenericArguments()[0].Assembly == typeof(QueryElementVisitor).Assembly)
						yield return field;
				}
			}
		}

		static bool IsPool(FieldInfo field)
		{
			return field.FieldType.IsGenericType && field.FieldType.GetGenericTypeDefinition() == typeof(ObjectPool<>);
		}

		// a generic holder closed over object, or over its parameters' constraints when it rejects object
		static Type? Close(Type type)
		{
			if (!type.IsGenericTypeDefinition)
				return type;

			var picks = new Func<Type, Type>[] { static _ => typeof(object), ConstraintOf };

			foreach (var pick in picks)
			{
				var arguments = type
					.GetGenericArguments()
					.Select(pick)
					.ToArray();

				try
				{
					return type.MakeGenericType(arguments);
				}
				catch (ArgumentException)
				{
				}
			}

			return null;
		}

		static Type ConstraintOf(Type parameter)
		{
			var constraint = parameter
				.GetGenericParameterConstraints()
				.FirstOrDefault(static c => !c.ContainsGenericParameters);

			if (constraint != null)
				return constraint;

			return parameter.GenericParameterAttributes.HasFlag(GenericParameterAttributes.NotNullableValueTypeConstraint) ? typeof(int) : typeof(object);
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

			// an expression visitor's pool, which the type is internal for
			PoolFields()
				.Select(static f => f.FieldType.GetGenericArguments()[0].Name)
				.ShouldContain("FindVisitor");
		}

		// a pool in a generic holder that cannot be closed would not be checked at all
		[Test]
		public void EveryPoolHolderIsClosed()
		{
			typeof(QueryElementVisitor).Assembly
				.GetTypes()
				.Where(static t => Close(t) == null && t.GetFields(StaticFields).Any(IsPool))
				.Select(static t => t.FullName)
				.ShouldBeEmpty();
		}

		[TestCaseSource(nameof(Pools))]
		public void CleanupRestoresAFreshInstance(FieldInfo poolField)
		{
			var pool    = poolField.GetValue(null)!;
			var factory = PoolDelegate(pool, "_factory");
			var cleanup = PoolDelegate(pool, "_cleanup");

			var fresh  = factory.DynamicInvoke()!;
			var used   = factory.DynamicInvoke()!;
			var checks = new List<(string Name, Func<string?> Stale)>();

			// a reset may start a walk's fields from other values than their defaults: the reference is a reset fresh instance
			cleanup.DynamicInvoke(fresh);

			Mutate(fresh, used, used.GetType().Name, checks, new List<object> { used });

			// a check that finds nothing before the reset could not report a field the reset misses
			checks
				.Where(static c => c.Stale() == null)
				.Select(static c => c.Name)
				.ShouldBeEmpty("the sample does not differ from the fresh value");

			// the pool's own reset, as it runs when the instance is returned
			cleanup.DynamicInvoke(used);

			checks
				.Select(static c => c.Stale())
				.Where(static s => s != null)
				.ShouldBeEmpty();
		}

		static Delegate PoolDelegate(object pool, string name)
		{
			var field = pool
				.GetType()
				.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;

			return (Delegate)field.GetValue(pool)!;
		}

		// a visitor, the stack guard and any other object with a Cleanup method are walk state owned by the instance; so is a
		// linq2db object without one in a settable field, which the owner's reset has to restore
		static bool IsOwnedState(object value, bool settable)
		{
			if (value is QueryElementVisitor or StackGuard)
				return true;

			var type    = value.GetType();
			var cleanup = type.GetMethod("Cleanup", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);

			return type.Assembly == typeof(QueryElementVisitor).Assembly
				&& (cleanup != null || (settable && !type.IsValueType && value is not Delegate && Count(value) == null));
		}

		// fields no walk can leave stale, as DeclaringType.Field; any other field the guard adds no check for fails the test
		static readonly HashSet<string> _exemptFields =
		[
			// a cached delegate to the instance's own base.Visit: every walk would set the same value
			"ExpressionVisitorBase._baseVisit",
			// get-only, set by the constructor
			"TranslationContext.<ExpressionFactory>k__BackingField",
			// a clause's reference back to the query that owns it
			"ClauseBase.<SelectQuery>k__BackingField",
			"ClauseBase`1.<SelectQuery>k__BackingField",
		];

		// a readonly number, flag or enum: only the constructor sets it
		static bool IsConstant(FieldInfo field)
		{
			var type = Nullable.GetUnderlyingType(field.FieldType) ?? field.FieldType;

			return field.IsInitOnly && (type.IsPrimitive || type.IsEnum);
		}

		static void Mutate(object fresh, object used, string path, List<(string Name, Func<string?> Stale)> checks, List<object> visited)
		{
			for (var type = used.GetType(); type != null && type != typeof(object); type = type.BaseType)
			{
				foreach (var field in type.GetFields(InstanceFields))
				{
					if (IsConstant(field) || _exemptFields.Contains($"{type.Name}.{field.Name}"))
						continue;

					var name   = $"{path}.{field.Name}";
					var before = checks.Count;

					MutateField(field, fresh, used, name, checks, visited);

					if (checks.Count == before)
						checks.Add((name, () => $"{name}: not checked"));
				}
			}
		}

		static void MutateField(FieldInfo field, object fresh, object used, string name, List<(string Name, Func<string?> Stale)> checks, List<object> visited)
		{
			var freshValue = field.GetValue(fresh);
			var usedValue  = field.GetValue(used);
			var isOwn      = freshValue != null && usedValue != null && !ReferenceEquals(freshValue, usedValue);

			// only the object's state is checked: a walk that replaces the object itself is not noticed
			if (isOwn && IsOwnedState(usedValue!, !field.IsInitOnly))
			{
				if (!visited.Any(v => ReferenceEquals(v, usedValue)))
				{
					visited.Add(usedValue!);
					Mutate(freshValue!, usedValue!, name, checks, visited);
				}

				return;
			}

			// a walk collection the instance owns: filled, then expected back at its fresh count
			if (isOwn && !field.FieldType.IsValueType && Count(usedValue!) != null)
			{
				if (TryAddItem(usedValue!))
				{
					var expected = Count(freshValue!);

					checks.Add((name, () =>
					{
						var after = field.GetValue(used) is { } value ? Count(value) : null;

						return after == expected ? null : $"{name}: {Describe(after)} items, fresh {expected}";
					}));
				}
				else
				{
					checks.Add((name, () => $"{name}: cannot fill {field.FieldType}"));
				}

				return;
			}

			if (field.IsInitOnly)
				return;

			if (!TryChange(field.FieldType, freshValue, out var changed))
			{
				checks.Add((name, () => $"{name}: cannot sample {field.FieldType}"));
				return;
			}

			field.SetValue(used, changed);

			checks.Add((name, () =>
			{
				var after = field.GetValue(used);

				return SameAsFresh(freshValue, after) ? null : $"{name}: {Describe(after)}, fresh {Describe(freshValue)}";
			}));
		}

		// a sample can be created without a constructor, so its own ToString may throw
		static string? Describe(object? value)
		{
			return value switch
			{
				null        => "null",
				string text => text,
				ValueType   => value.ToString(),
				_           => value.GetType().Name,
			};
		}

		static bool SameAsFresh(object? fresh, object? after)
		{
			if (fresh == null)
				return after == null || Count(after) == 0;

			if (fresh.GetType().IsValueType)
				return fresh.Equals(after);

			// a collection the reset itself creates is another instance with the same content
			return ReferenceEquals(fresh, after) || (after != null && Count(fresh) is { } count && Count(after) == count);
		}

		static int? Count(object value)
		{
			var property = value
				.GetType()
				.GetProperty("Count", BindingFlags.Instance | BindingFlags.Public);

			if (property == null || property.PropertyType != typeof(int))
				return null;

			try
			{
				return (int)property.GetValue(value)!;
			}
			catch (TargetInvocationException)
			{
				// a sample created without a constructor
				return null;
			}
		}

		// false unless the collection grew: an overload can accept the samples and add nothing
		static bool TryAddItem(object collection)
		{
			var before = Count(collection);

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

					if (Count(collection) > before)
						return true;
				}
				catch (TargetInvocationException)
				{
				}
			}

			return false;
		}

		// a value of the field's type that differs from the fresh one
		static bool TryChange(Type type, object? fresh, out object? changed)
		{
			changed = null;

			if (Nullable.GetUnderlyingType(type) is { } underlying)
			{
				// null and a value differ whatever the value is
				if (fresh == null)
					changed = Activator.CreateInstance(underlying);

				return true;
			}

			if (type == typeof(bool))
				changed = !(bool)fresh!;
			else if (type.IsEnum)
				// any value of the underlying type is a valid enum value, also for an enum with a single member
				changed = Enum.ToObject(type, Convert.ToInt64(fresh!, System.Globalization.CultureInfo.InvariantCulture) + 1);
			else if (type.IsPrimitive && type != typeof(IntPtr) && type != typeof(UIntPtr))
				changed = Convert.ChangeType(Convert.ToInt64(fresh!, System.Globalization.CultureInfo.InvariantCulture) + 1, type, System.Globalization.CultureInfo.InvariantCulture);
			else if (type.IsValueType)
				changed = ChangeStruct(fresh!);
			else
				// an empty collection is filled, so that a reset that clears it can be told from one that does not
				changed = Sample(type) is { } sample && !ReferenceEquals(sample, fresh) && (Count(sample) is not 0 || TryAddItem(sample)) ? sample : null;

			return changed != null;
		}

		// a copy of the struct with the first field that can be changed changed
		static object? ChangeStruct(object fresh)
		{
			// GetObjectValue boxes a copy, so the fresh value is not changed with it
			var copy = System.Runtime.CompilerServices.RuntimeHelpers.GetObjectValue(fresh);

			var fields = copy
				.GetType()
				.GetFields(InstanceFields);

			foreach (var field in fields)
			{
				if (TryChange(field.FieldType, field.GetValue(copy), out var changed))
				{
					field.SetValue(copy, changed);

					if (!copy.Equals(fresh))
						return copy;
				}
			}

			return null;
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

			if (type.IsAssignableFrom(typeof(Expression<Func<int>>)))
				return Expression.Lambda<Func<int>>(Expression.Constant(1));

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
				return SampleImplementation(type);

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

			return Uninitialized(type);
		}

		// a collection interface gets a list or a dictionary, any other interface or abstract type its first implementation
		static object? SampleImplementation(Type type)
		{
			if (type.IsGenericType)
			{
				var arguments = type.GetGenericArguments();
				var candidate = arguments.Length switch
				{
					1 => typeof(List<>).MakeGenericType(arguments),
					2 => typeof(Dictionary<,>).MakeGenericType(arguments),
					_ => null,
				};

				if (candidate != null && type.IsAssignableFrom(candidate))
					return Activator.CreateInstance(candidate);
			}

			var implementation = type.Assembly
				.GetTypes()
				.Concat(typeof(QueryElementVisitor).Assembly.GetTypes())
				.FirstOrDefault(t => t is { IsAbstract: false, IsInterface: false, ContainsGenericParameters: false } && type.IsAssignableFrom(t));

			return implementation == null ? null : Uninitialized(implementation);
		}

		static object Uninitialized(Type type)
		{
#if NET
			return System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
#else
			return System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
#endif
		}
	}
}
