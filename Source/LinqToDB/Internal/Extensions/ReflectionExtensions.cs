using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

using JetBrains.Annotations;

using LinqToDB.Extensions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Reflection;

namespace LinqToDB.Internal.Extensions
{
	public static class ReflectionExtensions
	{
		#region Type extensions
		public static MemberInfo[] GetPublicInstanceValueMembers(this Type type)
		{
			if (type.IsInterface)
				return GetInterfacePublicInstanceValueMembers(type);

			var members = type.GetMembers(BindingFlags.Instance | BindingFlags.Public)
				.Where(m => m.IsField || (m.IsProperty && ((PropertyInfo)m).GetIndexParameters().Length == 0))
				.ToArray();

			var baseType = type.BaseType;
			if (baseType == null || baseType == typeof(object) || baseType == typeof(ValueType))
				return members;

			// in the case of inheritance, we want to:
			//  - list base class members first
			//  - remove shadowed members (new modifier)
			//	- preserve the order of GetMembers() inside the same type declared type

			var results = new List<MemberInfo>(members.Length);
			var seen    = new HashSet<string>(StringComparer.Ordinal);
			for (var t = type; t != typeof(object) && t != typeof(ValueType); t = t.BaseType!)
			{
				// iterating in reverse order because we will reverse it
				// again in the end to list base class members first
				for (var j = members.Length - 1; j >= 0; j--)
				{
					var m = members[j];
					if (m.DeclaringType == t && seen.Add(m.Name))
					{
						results.Add(m);
					}
				}
			}

			results.Reverse();

			return results.ToArray();
		}

		private static MemberInfo[] GetInterfacePublicInstanceValueMembers(Type type)
		{
			var members = type
				.GetMembers(BindingFlags.Instance | BindingFlags.Public)
				.Where(m => m.IsField || (m.IsProperty && ((PropertyInfo)m).GetIndexParameters().Length == 0));

			var interfaces = type.GetInterfaces();
			if (interfaces.Length == 0)
				return members.ToArray();

			var results = members.ToList();
			var seen    = new HashSet<string>(results.Select(m => m.Name), StringComparer.Ordinal);

			foreach (var iface in interfaces)
			{
				foreach (var member in iface
					.GetMembers(BindingFlags.Instance | BindingFlags.Public)
					.Where(m => m.MemberType == MemberTypes.Field || (m.MemberType == MemberTypes.Property && ((PropertyInfo)m).GetIndexParameters().Length == 0)))
				{
					if (seen.Add(member.Name))
						results.Add(member);
				}
			}

			return results.ToArray();
		}

		public static MemberInfo[] GetStaticMembersEx(this Type type, string name)
		{
			return type.GetMember(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
		}

		private static readonly ConcurrentDictionary<(Type, MemberInfo), MemberInfo?> _getMemberExCache = new();
		/// <summary>
		/// Returns <see cref="MemberInfo"/> of <paramref name="type"/> described by <paramref name="memberInfo"/>
		/// It us useful when member's declared and reflected types are not the same.
		/// </summary>
		/// <remarks>
		/// This method searches only properties, fields and methods.
		/// A method is matched like <see cref="GetMethodCoercing"/>: a base or interface overload whose parameters the arguments convert to
		/// (<c>Derived.M(int)</c> → <c>Base.M(long)</c>) is found, so its mapping attributes and <see cref="LinqToDB.Linq.Expressions"/> registrations apply.
		/// </remarks>
		/// <param name="type"><see cref="Type"/> to find member info</param>
		/// <param name="memberInfo"><see cref="MemberInfo"/> </param>
		/// <returns><see cref="MemberInfo"/> or null</returns>
		public static MemberInfo? GetMemberEx(this Type type, MemberInfo memberInfo)
		{
			return _getMemberExCache.GetOrAdd((type, memberInfo), static key =>
			{
				var (type, memberInfo) = key;
				if (memberInfo.ReflectedType == type)
					return memberInfo;

				if (memberInfo.IsProperty)
				{
					var props = type.GetProperties();

					PropertyInfo? foundByName = null;
					foreach (var prop in props)
					{
						if (string.Equals(prop.Name, memberInfo.Name, StringComparison.Ordinal))
						{
							foundByName ??= prop;
							if (prop.GetMemberType() == memberInfo.GetMemberType())
							{
								return prop;
							}
						}
					}

					return foundByName;
				}

				return memberInfo.MemberType switch
				{
					MemberTypes.Field =>
						type.GetField(memberInfo.Name),

					MemberTypes.Method =>
						type.GetMethodCoercing(memberInfo.Name, ((MethodInfo)memberInfo).GetParameters().Select(_ => _.ParameterType).ToArray()),

					_ => null,
				};
			});
		}

		public static MethodInfo? GetMethodEx(this Type type, string name)
		{
			return type.GetMethod(name);
		}

		/// <summary>
		/// Gets method by name, input parameters and return type.
		/// Usefull for method overloads by return type, like op_Explicit/op_Implicit conversions.
		/// </summary>
		public static MethodInfo? GetMethodEx(this Type type, Type returnType, string name, params Type[] types)
		{
			foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
			{
				if (string.Equals(method.Name, name, StringComparison.Ordinal) && method.ReturnType == returnType)
				{
					var parameters = method.GetParameters();
					if (parameters.Length != types.Length)
						continue;

					var found = true;
					for (var i = 0; i < types.Length; i++)
					{
						if (types[i] != parameters[i].ParameterType)
						{
							found = false;
							break;
						}
					}

					if (found)
						return method;
				}
			}

			return null;
		}

		/// <summary>
		/// Gets generic method.
		/// </summary>
		public static MethodInfo? GetMethodEx(this Type type, string name, int genericParametersCount, params Type[] types)
		{
			foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
			{
				if (method.IsGenericMethod
					&& string.Equals(method.Name, name, StringComparison.Ordinal) && method.GetGenericMethodDefinition().GetGenericArguments().Length == genericParametersCount)
				{
					var parameters = method.GetParameters();
					if (parameters.Length == types.Length)
					{
						var found = true;
						for (var i = 0; i < types.Length; i++)
						{
							if (!parameters[i].ParameterType.IsGenericParameter && parameters[i].ParameterType != types[i])
							{
								found = false;
								break;
							}
						}

						if (found)
							return method;
					}
				}
			}

			return null;
		}

		/// <summary>
		/// Gets public or non-public, instance or static method by name and parameter types.
		/// Only matches a method that <see cref="System.Linq.Expressions.Expression"/> can call with arguments of <paramref name="types"/>
		/// without conversion: each parameter type is identical to the requested type, or both are reference types and the parameter type is assignable from it
		/// (boxing, numeric widening and <see cref="Nullable{T}"/> wrapping are rejected).
		/// </summary>
		public static MethodInfo? GetMethodEx(this Type type, string name, params Type[] types)
		{
			return type.GetMethodEx(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, types);
		}

		/// <summary>
		/// Gets method by name, binding flags and parameter types.
		/// Only matches a method that <see cref="System.Linq.Expressions.Expression"/> can call with arguments of <paramref name="types"/>
		/// without conversion: each parameter type is identical to the requested type, or both are reference types and the parameter type is assignable from it
		/// (boxing, numeric widening and <see cref="Nullable{T}"/> wrapping are rejected).
		/// </summary>
		public static MethodInfo? GetMethodEx(this Type type, string name, BindingFlags bindingFlags, params Type[] types)
		{
#pragma warning disable RS0030 // Do not used banned APIs
			var method = type.GetMethod(name, bindingFlags, null, types, null);
#pragma warning restore RS0030 // Do not used banned APIs

			return method != null && IsExpressionCompatible(method.GetParameters(), types) ? method : null;
		}

		/// <summary>
		/// Gets method by name, generic parameters count, binding flags and parameter types.
		/// <paramref name="genericParametersCount"/> = 0 matches only non-generic methods.
		/// Parameter types follow the rules of <see cref="GetMethodEx(Type, string, BindingFlags, Type[])"/>; a parameter whose type contains generic parameters
		/// (<c>T</c>, <c>T[]</c>, <c>IEnumerable&lt;T&gt;</c>) matches any requested type and counts as identical.
		/// Unlike <see cref="GetMethodEx(Type, string, int, Type[])"/>, which returns the first exact match of a generic method,
		/// an identical match wins over a reference-assignable one, and a candidate is skipped when another one declared on the same or a more derived type
		/// is more specific (each parameter type is the same as or assignable to its own) or hides it with the same parameter types.
		/// Remaining ties throw <see cref="AmbiguousMatchException"/>.
		/// </summary>
		public static MethodInfo? GetMethodEx(this Type type, string name, int genericParametersCount, BindingFlags bindingFlags, params Type[] types)
		{
			List<MethodInfo>? identical  = null;
			List<MethodInfo>? compatible = null;

			foreach (var method in type.GetMethods(bindingFlags))
			{
				if (!string.Equals(method.Name, name, StringComparison.Ordinal))
					continue;

				if (genericParametersCount == 0
					? method.IsGenericMethodDefinition
					: !method.IsGenericMethodDefinition || method.GetGenericArguments().Length != genericParametersCount)
					continue;

				var parameters = method.GetParameters();

				if (!IsExpressionCompatible(parameters, types))
					continue;

				if (IsIdentical(parameters, types))
					(identical ??= new()).Add(method);
				else
					(compatible ??= new()).Add(method);
			}

			var candidates = identical ?? compatible;

			if (candidates == null)
				return null;

			MethodInfo? result = null;

			foreach (var candidate in candidates)
			{
				if (IsDominated(candidate, candidates))
					continue;

				if (result != null)
					throw new AmbiguousMatchException($"Ambiguous match found for {type.FullName}.{name}.");

				result = candidate;
			}

			return result;

			static bool IsDominated(MethodInfo method, List<MethodInfo> candidates)
			{
				foreach (var other in candidates)
					if (other != method && Dominates(other, method))
						return true;

				return false;
			}

			// a more specific candidate on a less derived type stays a tie: C# binds the derived method, the binder the more specific one
			static bool Dominates(MethodInfo x, MethodInfo y)
			{
				var derived = x.DeclaringType!.IsSubclassOf(y.DeclaringType!);

				if (!derived && x.DeclaringType != y.DeclaringType)
					return false;

				var px           = x.GetParameters();
				var py           = y.GetParameters();
				var moreSpecific = false;

				for (var i = 0; i < px.Length; i++)
				{
					var tx = px[i].ParameterType;
					var ty = py[i].ParameterType;

					if (IsSameType(tx, ty))
						continue;

					if (tx.ContainsGenericParameters || ty.ContainsGenericParameters || !ty.IsAssignableFrom(tx))
						return false;

					moreSpecific = true;
				}

				return moreSpecific || derived;
			}

			// every generic method definition declares its own type parameters, so they are compared by position
			static bool IsSameType(Type x, Type y)
			{
				if (x == y)
					return true;

				if (x.IsGenericParameter || y.IsGenericParameter)
					return x.IsGenericParameter && y.IsGenericParameter
						&& x.DeclaringMethod != null && y.DeclaringMethod != null
						&& x.GenericParameterPosition == y.GenericParameterPosition;

				if (x.HasElementType || y.HasElementType)
					return x.HasElementType && y.HasElementType
						&& x.IsArray   == y.IsArray
						&& x.IsByRef   == y.IsByRef
						&& x.IsPointer == y.IsPointer
						&& (!x.IsArray || x.GetArrayRank() == y.GetArrayRank())
						&& IsSameType(x.GetElementType()!, y.GetElementType()!);

				if (!x.IsGenericType || !y.IsGenericType || x.GetGenericTypeDefinition() != y.GetGenericTypeDefinition())
					return false;

				var ax = x.GetGenericArguments();
				var ay = y.GetGenericArguments();

				for (var i = 0; i < ax.Length; i++)
					if (!IsSameType(ax[i], ay[i]))
						return false;

				return true;
			}
		}

		/// <summary>
		/// Gets public instance method by name and parameter types.
		/// Parameter types follow the rules of <see cref="GetMethodEx(Type, string, BindingFlags, Type[])"/>.
		/// </summary>
		public static MethodInfo? GetPublicInstanceMethodEx(this Type type, string name, params Type[] types)
		{
			return type.GetMethodEx(name, BindingFlags.Instance | BindingFlags.Public, types);
		}

		/// <summary>
		/// Gets method by name and parameter types using <see cref="Type.DefaultBinder"/> rules, which also match parameters
		/// that need a value conversion (e.g. <see cref="byte"/> to <see cref="int"/>, <c>T</c> to <see cref="Nullable{T}"/>).
		/// The caller must convert arguments to the returned method's parameter types before building an expression.
		/// </summary>
		public static MethodInfo? GetMethodCoercing(this Type type, string name, params Type[] types)
		{
#pragma warning disable RS0030 // Do not used banned APIs
			return type.GetMethod(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, types, null);
#pragma warning restore RS0030 // Do not used banned APIs
		}

		/// <summary>
		/// Gets public instance constructor by parameter types.
		/// Parameter types follow the rules of <see cref="GetMethodEx(Type, string, BindingFlags, Type[])"/>.
		/// </summary>
		public static ConstructorInfo? GetConstructorEx(this Type type, params Type[] types)
		{
			return type.GetConstructorEx(BindingFlags.Instance | BindingFlags.Public, types);
		}

		/// <summary>
		/// Gets constructor by binding flags and parameter types.
		/// Parameter types follow the rules of <see cref="GetMethodEx(Type, string, BindingFlags, Type[])"/>.
		/// </summary>
		public static ConstructorInfo? GetConstructorEx(this Type type, BindingFlags bindingFlags, params Type[] types)
		{
#pragma warning disable RS0030 // Do not used banned APIs
			var ctor = type.GetConstructor(bindingFlags, null, types, null);
#pragma warning restore RS0030 // Do not used banned APIs

			return ctor != null && IsExpressionCompatible(ctor.GetParameters(), types) ? ctor : null;
		}

		/// <summary>
		/// Gets public instance constructor by parameter types using <see cref="Type.DefaultBinder"/> rules, which also match parameters
		/// that need a value conversion (e.g. <see cref="byte"/> to <see cref="int"/>, <c>T</c> to <see cref="Nullable{T}"/>).
		/// The caller must convert arguments to the returned constructor's parameter types before building an expression.
		/// </summary>
		public static ConstructorInfo? GetConstructorCoercing(this Type type, params Type[] types)
		{
#pragma warning disable RS0030 // Do not used banned APIs
			return type.GetConstructor(BindingFlags.Instance | BindingFlags.Public, null, types, null);
#pragma warning restore RS0030 // Do not used banned APIs
		}

		// matches what Expression.New/Call accept without an explicit Convert
		static bool IsExpressionCompatible(ParameterInfo[] parameters, Type[] types)
		{
			if (parameters.Length != types.Length)
				return false;

			for (var i = 0; i < types.Length; i++)
			{
				var parameterType = parameters[i].ParameterType;

				if (parameterType == types[i] || parameterType.ContainsGenericParameters)
					continue;

				if (parameterType.IsValueType || types[i].IsValueType || !parameterType.IsAssignableFrom(types[i]))
					return false;
			}

			return true;
		}

		static bool IsIdentical(ParameterInfo[] parameters, Type[] types)
		{
			for (var i = 0; i < types.Length; i++)
				if (parameters[i].ParameterType != types[i] && !parameters[i].ParameterType.ContainsGenericParameters)
					return false;

			return true;
		}

		public static ConstructorInfo? GetDefaultConstructorEx(this Type type)
		{
			return type.GetConstructorEx(
				BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
				Type.EmptyTypes);
		}

		/// <param name="memberInfo">The member information.</param>
		extension(MemberInfo memberInfo)
		{
			public bool IsProperty => memberInfo.MemberType == MemberTypes.Property;

			public bool IsField => memberInfo.MemberType == MemberTypes.Field;

			public bool IsMethod => memberInfo.MemberType == MemberTypes.Method;

			/// <summary>
			///		Determines whether member info represent a <see cref="Sql.Property{T}(object?, string)"/> method.
			/// </summary>
			/// <returns>
			///   <see langword="true"/> if member info is <see cref="Sql.Property{T}(object?, string)"/> method; otherwise, <see langword="false"/>.
			/// </returns>
			public bool IsSqlPropertyMethod =>
				memberInfo is MethodInfo { IsGenericMethod: true } methodCall
				&& methodCall.GetGenericMethodDefinition() == Methods.LinqToDB.SqlExt.Property;

			/// <summary>
			///		Determines whether member info is dynamic column property.
			/// </summary>
			/// <returns>
			///   <see langword="true"/> if member info is dynamic column property; otherwise, <see langword="false"/>.
			/// </returns>
			public bool IsDynamicColumnProperty =>
				memberInfo is Mapping.DynamicColumnInfo { MemberType: MemberTypes.Property };
		}

		public static PropertyInfo[] GetPropertiesEx(this Type type)
		{
			return type.GetProperties(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance);
		}

		internal static IEnumerable<PropertyInfo> GetDeclaredPropertiesEx(this Type type)
		{
			foreach (var pi in type.GetProperties(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance))
				if (pi.DeclaringType == type && pi.GetIndexParameters().Length == 0)
					yield return pi;
		}

		public static PropertyInfo[] GetNonPublicPropertiesEx(this Type type)
		{
			return type.GetProperties(BindingFlags.NonPublic | BindingFlags.Instance);
		}

		public static MemberInfo[] GetInstanceMemberEx(this Type type, string name)
		{
			return type.GetMember(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
		}

		public static MemberInfo[] GetPublicMemberEx(this Type type, string name)
		{
			return type.GetMember(name);
		}

		// GetInterfaceMap could fail in AOT builds
		// - CoreRT runtime could miss this method implementation
		// - NativeAOT builds at least up to .NET 8 doesn't support interfaces with statics or/and default implementations
		// for such cases we return empty stub
		public static InterfaceMapping GetInterfaceMapEx(this Type type, Type interfaceType)
		{
			try
			{
#pragma warning disable RS0030 // Do not use banned APIs
				return type.GetInterfaceMap(interfaceType);
#pragma warning restore RS0030 // Do not use banned APIs
			}
			// PNSE: corert
			// NSE: NativeAOT
			catch (Exception ex) when (ex is NotSupportedException or PlatformNotSupportedException)
			{
				return new InterfaceMapping()
				{
					TargetType = type,
					InterfaceType = interfaceType,
					TargetMethods = [],
					InterfaceMethods = [],
				};
			}
		}

		readonly record struct InterfaceMappingsRecord(MethodInfo[] TargetMethods, MethodInfo[] InterfaceMethods);

		public static MemberInfo? GetImplementation(this Type concreteType, MemberInfo interfaceMember)
		{
			if (interfaceMember.DeclaringType is null or { IsInterface: false })
				throw new ArgumentException("Member must be declared on an interface", nameof(interfaceMember));

			var interfaceType = interfaceMember.DeclaringType!;
			var map           = concreteType.GetInterfaceMapEx(interfaceType);
			var readonlyMap   = new InterfaceMappingsRecord(map.TargetMethods, map.InterfaceMethods);

			return interfaceMember switch
			{
				MethodInfo method => FindMethod(in readonlyMap, method),
				PropertyInfo property => FindPropertyMethod(in readonlyMap, concreteType, property),
				_ => null,
			};

			static MethodInfo? FindMethod(in InterfaceMappingsRecord map, MethodInfo? target)
			{
				if (target is not null)
				{
					for (int i = 0; i < map.InterfaceMethods.Length; i++)
					{
						if (map.InterfaceMethods[i] == target)
							return map.TargetMethods[i];
					}
				}

				return null;
			}

			static MemberInfo? FindPropertyMethod(in InterfaceMappingsRecord map, Type concreteType, PropertyInfo property)
			{
				// Check both get and set methods
				var targetGet = FindMethod(in map, property.GetMethod);
				var targetSet = FindMethod(in map, property.SetMethod);

				// Find matching property in concrete type by methods
				foreach (var prop in concreteType.GetProperties(
							 BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
				{
					if ((prop.GetMethod == targetGet && targetGet != null) || (prop.SetMethod == targetSet && targetSet != null))
						return prop;
				}

				return null;
			}
		}

		/// <summary>
		/// Returns the underlying type argument of the specified type.
		/// </summary>
		/// <param name="type">A <see cref="Type"/> instance. </param>
		/// <returns><list>
		/// <item>The type argument of the type parameter,
		/// if the type parameter is a closed generic nullable type.</item>
		/// <item>The underlying Type if the type parameter is an enum type.</item>
		/// <item>Otherwise, the type itself.</item>
		/// </list>
		/// </returns>
		public static Type ToUnderlying(this Type type)
		{
			ArgumentNullException.ThrowIfNull(type);

			type = type.UnwrapNullableType();

			if (type.IsEnum)
				type = Enum.GetUnderlyingType(type);

			return type;
		}

		public static IEnumerable<Type> GetDefiningTypes(this Type child, MemberInfo member)
		{
			if (member.IsProperty)
			{
				var prop = (PropertyInfo)member;
				member = prop.GetGetMethod()!;
			}

			foreach (var inf in child.GetInterfaces())
			{
				var pm = child.GetInterfaceMapEx(inf);

				for (var i = 0; i < pm.TargetMethods.Length; i++)
				{
					var method = pm.TargetMethods[i];

					if (!method.IsStatic && (method == member || (method.DeclaringType == member.DeclaringType && string.Equals(method.Name, member.Name, StringComparison.Ordinal))))
						yield return inf;
				}
			}

			yield return member.DeclaringType!;
		}

		static readonly ConcurrentDictionary<(Type parent, Type child), bool> _isSameOrParentOf = new ();

		/// <summary>
		/// Determines whether the specified types are considered equal.
		/// </summary>
		/// <param name="parent">A <see cref="Type"/> instance. </param>
		/// <param name="child">A type possible derived from the <c>parent</c> type</param>
		/// <returns>True, when an object instance of the type <c>child</c>
		/// can be used as an object of the type <c>parent</c>; otherwise, false.</returns>
		/// <remarks>Note that nullable types does not have a parent-child relation to it's underlying type.
		/// For example, the 'int?' type (nullable int) and the 'int' type
		/// aren't a parent and it's child.</remarks>
		public static bool IsSameOrParentOf(this Type parent, Type child)
		{
			ArgumentNullException.ThrowIfNull(parent);
			ArgumentNullException.ThrowIfNull(child);

			if (parent == child)
				return true;

			return _isSameOrParentOf.GetOrAdd((parent, child), static key =>
			{
				var (parent, child) = key;

				if ((child.IsEnum && Enum.GetUnderlyingType(child) == parent) ||
					child.IsSubclassOf(parent))
					return true;

				if (parent.IsGenericTypeDefinition)
					for (var t = child; t != typeof(object) && t != null; t = t.BaseType)
						if (t.IsGenericType && t.GetGenericTypeDefinition() == parent)
							return true;

				if (parent.IsInterface)
				{
					var interfaces = child.GetInterfaces();

					foreach (var t in interfaces)
					{
						if (parent.IsGenericTypeDefinition)
						{
							if (t.IsGenericType && t.GetGenericTypeDefinition() == parent)
								return true;
						}
						else if (t == parent)
							return true;
					}
				}

				return false;
			});
		}

		/// <summary>
		/// Determines whether the <paramref name="type"/> derives from the specified <paramref name="check"/>.
		/// </summary>
		/// <remarks>
		/// This method also returns false if <paramref name="type"/> and the <paramref name="check"/> are equal.
		/// </remarks>
		/// <param name="type">The type to test.</param>
		/// <param name="check">The type to compare with. </param>
		/// <returns>
		/// true if the <paramref name="type"/> derives from <paramref name="check"/>; otherwise, false.
		/// </returns>
		[Pure]
		public static bool IsSubClassOf(this Type type, Type check)
		{
			ArgumentNullException.ThrowIfNull(type);
			ArgumentNullException.ThrowIfNull(check);

			if (type == check)
				return false;

			while (true)
			{
				if (check.IsInterface)
					// ReSharper disable once LoopCanBeConvertedToQuery
					foreach (var interfaceType in type.GetInterfaces())
						if (interfaceType == check || interfaceType.IsSubClassOf(check))
							return true;

				if (type.IsGenericType && !type.IsGenericTypeDefinition)
				{
					var definition = type.GetGenericTypeDefinition();
					if (definition == check || definition.IsSubClassOf(check))
						return true;
				}

				if (type.BaseType == null)
					return false;

				type = type.BaseType;

				if (type == check)
					return true;
			}
		}

		public static Type? GetGenericType(this Type genericType, Type type)
		{
			ArgumentNullException.ThrowIfNull(genericType);

			while (type != typeof(object))
			{
				if (type.IsGenericType && type.GetGenericTypeDefinition() == genericType)
					return type;

				if (genericType.IsInterface)
				{
					foreach (var interfaceType in type.GetInterfaces())
					{
						var gType = GetGenericType(genericType, interfaceType);

						if (gType != null)
							return gType;
					}
				}

				if (type.BaseType == null)
					break;

				type = type.BaseType;
			}

			return null;
		}

		public static IEnumerable<Type> GetGenericTypes(this Type genericType, Type type)
		{
			ArgumentNullException.ThrowIfNull(genericType);

			return Core(genericType, type);

			static IEnumerable<Type> Core(Type genericType, Type type)
			{
				while (type != typeof(object))
				{
					if (type.IsGenericType && type.GetGenericTypeDefinition() == genericType)
						yield return type;

					if (genericType.IsInterface)
					{
						foreach (var interfaceType in type.GetInterfaces())
						{
							foreach (var gType in GetGenericTypes(genericType, interfaceType))
								yield return gType;
						}
					}

					if (type.BaseType == null)
						break;

					type = type.BaseType;
				}
			}
		}

		///<summary>
		/// Gets the Type of list item.
		///</summary>
		/// <param name="listType">A <see cref="Type"/> instance. </param>
		///<returns>The Type instance that represents the exact runtime type of list item.</returns>
		public static Type GetListItemType(this Type listType)
		{
			if (listType.IsGenericType)
			{
				var elementTypes = listType.GetGenericArguments(typeof(IList<>));

				if (elementTypes != null)
					return elementTypes[0];
			}

			if (typeof(IList).IsSameOrParentOf(listType) ||
				typeof(ITypedList).IsSameOrParentOf(listType) ||
				typeof(IListSource).IsSameOrParentOf(listType))
			{
				var elementType = listType.GetElementType();

				if (elementType != null)
					return elementType;

				PropertyInfo? last = null;

				foreach (var pi in listType.GetPropertiesEx())
				{
					if (pi.GetIndexParameters().Length > 0 && pi.PropertyType != typeof(object))
					{
						if (string.Equals(pi.Name, "Item", StringComparison.Ordinal))
							return pi.PropertyType;

						last = pi;
					}
				}

				if (last != null)
					return last.PropertyType;
			}

			return typeof(object);
		}

		public static bool IsEnumerableType(this Type type, Type elementType)
		{
			return typeof(IEnumerable<>).GetGenericTypes(type)
				.Any(t => t.GetGenericArguments()[0].IsSameOrParentOf(elementType));
		}

		public static bool IsGenericEnumerableType(this Type type)
		{
			if (type.IsGenericType)
				if (typeof(IEnumerable<>).IsSameOrParentOf(type))
					return true;
			return false;
		}

		static readonly ConcurrentDictionary<Type,Type?> _getItemTypeCache = new ();

		public static Type? GetItemType(this Type? type)
		{
			if (type == null)
				return null;

			return _getItemTypeCache.GetOrAdd(type, static t =>
			{
				if (t == typeof(object))
					return null;

				if (t.IsArray)
					return t.GetElementType();

				if (t.IsGenericType)
					foreach (var aType in t.GetGenericArguments())
						if (typeof(IEnumerable<>).MakeGenericType(new[] { aType })
							.IsAssignableFrom(t))
							return aType;

				var interfaces = t.GetInterfaces();

				if (interfaces != null && interfaces.Length > 0)
				{
					foreach (var iType in interfaces)
					{
						var eType = iType.GetItemType();

						if (eType != null)
							return eType;
					}
				}

				return t.BaseType.GetItemType();
			});
		}

		///<summary>
		/// Returns an array of Type objects that represent the type arguments
		/// of a generic type or the type parameters of a generic type definition.
		///</summary>
		/// <param name="type">A <see cref="Type"/> instance.</param>
		///<param name="baseType">Non generic base type.</param>
		///<returns>An array of Type objects that represent the type arguments
		/// of a generic type. Returns an empty array if the current type is not a generic type.</returns>
		public static Type[]? GetGenericArguments(this Type type, Type baseType)
		{
			var baseTypeName = baseType.Name;

			for (var t = type; t != typeof(object) && t != null; t = t.BaseType)
			{
				if (t.IsGenericType)
				{
					if (baseType.IsGenericTypeDefinition)
					{
						if (t.GetGenericTypeDefinition() == baseType)
							return t.GetGenericArguments();
					}
					else if (baseTypeName == null || string.Equals(t.Name.Split('`')[0], baseTypeName, StringComparison.Ordinal))
					{
						return t.GetGenericArguments();
					}
				}
			}

			foreach (var t in type.GetInterfaces())
			{
				if (t.IsGenericType)
				{
					if (baseType.IsGenericTypeDefinition)
					{
						if (t.GetGenericTypeDefinition() == baseType)
							return t.GetGenericArguments();
					}
					else if (baseTypeName == null || string.Equals(t.Name.Split('`')[0], baseTypeName, StringComparison.Ordinal))
					{
						return t.GetGenericArguments();
					}
				}
			}

			return null;
		}

#if NET8_0_OR_GREATER
		public static object? GetDefaultValue(this Type type)
		{
			if (type.IsNullableOrReferenceType)
				return null;

			return RuntimeHelpers.GetUninitializedObject(type);
		}
#else
		interface IGetDefaultValueHelper
		{
			object? GetDefaultValue();
		}

		sealed class GetDefaultValueHelper<T> : IGetDefaultValueHelper
		{
			public object? GetDefaultValue()
			{
				return default(T)!;
			}
		}

		public static object? GetDefaultValue(this Type type)
		{
			if (type.IsNullableOrReferenceType)
				return null;

			var dtype  = typeof(GetDefaultValueHelper<>).MakeGenericType(type);
			var helper = ActivatorExt.CreateInstance<IGetDefaultValueHelper>(dtype);

			return helper.GetDefaultValue();
		}
#endif

		public static EventInfo? GetEventEx(this Type type, string eventName)
		{
			return type.GetEvent(eventName);
		}

		#endregion

		#region MethodInfo extensions

		[return: NotNullIfNotNull(nameof(method))]
		public static PropertyInfo? GetPropertyInfo(this MethodInfo? method)
		{
			if (method != null)
			{
				var type = method.DeclaringType!;

				foreach (var info in type.GetPropertiesEx())
				{
					if (info.CanRead && method == info.GetGetMethod(true))
						return info;

					if (info.CanWrite && method == info.GetSetMethod(true))
						return info;
				}
			}

			return null;
		}

		#endregion

		#region MemberInfo extensions

		public static Type GetMemberType(this MemberInfo memberInfo)
		{
			return memberInfo.MemberType switch
			{
				MemberTypes.Property => ((PropertyInfo)memberInfo).PropertyType,
				MemberTypes.Field => ((FieldInfo)memberInfo).FieldType,
				MemberTypes.Method => ((MethodInfo)memberInfo).ReturnType,
				MemberTypes.Constructor => memberInfo.DeclaringType!,
				_ => throw new InvalidOperationException(),
			};
		}

		public static bool IsNullableValueMember(this MemberInfo member)
		{
			return string.Equals(member.Name, "Value", StringComparison.Ordinal) &&
				member.DeclaringType!.IsNullableType;
		}

		public static bool IsNullableHasValueMember(this MemberInfo member)
		{
			return string.Equals(member.Name, "HasValue", StringComparison.Ordinal) &&
				member.DeclaringType!.IsNullableType;
		}

		public static bool IsNullableGetValueOrDefault(this MemberInfo member)
		{
			return string.Equals(member.Name, "GetValueOrDefault", StringComparison.Ordinal) &&
				member.DeclaringType!.IsNullableType;
		}

		static readonly Dictionary<Type,HashSet<Type>> _castDic = new ()
		{
			{ typeof(decimal), new HashSet<Type> { typeof(sbyte), typeof(byte),   typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong), typeof(char)                } },
			{ typeof(double),  new HashSet<Type> { typeof(sbyte), typeof(byte),   typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong), typeof(char), typeof(float) } },
			{ typeof(float),   new HashSet<Type> { typeof(sbyte), typeof(byte),   typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong), typeof(char), typeof(float) } },
			{ typeof(ulong),   new HashSet<Type> { typeof(byte),  typeof(ushort), typeof(uint),  typeof(char)                                                                                        } },
			{ typeof(long),    new HashSet<Type> { typeof(sbyte), typeof(byte),   typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(char)                                             } },
			{ typeof(uint),    new HashSet<Type> { typeof(byte),  typeof(ushort), typeof(char)                                                                                                       } },
			{ typeof(int),     new HashSet<Type> { typeof(sbyte), typeof(byte),   typeof(short), typeof(ushort), typeof(char)                                                                        } },
			{ typeof(ushort),  new HashSet<Type> { typeof(byte),  typeof(char)                                                                                                                       } },
		{ typeof(short),   new HashSet<Type> { typeof(byte)                                                                                                                                      } },
		};

		// The implicit numeric conversions of C# without char, which is text in a database, and without float for a
		// 32 or 64 bit integer, which loses digits.
		internal static bool IsWidenedTo(this Type fromType, Type toType)
		{
			if (fromType == typeof(char))
				return false;

			if (toType == typeof(float) && (fromType == typeof(int) || fromType == typeof(uint) || fromType == typeof(long) || fromType == typeof(ulong)))
				return false;

			return _castDic.TryGetValue(toType, out var types) && types.Contains(fromType);
		}

		public static bool CanConvertTo(this Type fromType, Type toType)
		{
			if (fromType == toType)
				return true;

			if (toType.IsAssignableFrom(fromType))
				return true;

			if (_castDic.TryGetValue(toType, out var types) && types.Contains(fromType))
				return true;

			foreach (var m in fromType.GetMethods())
			{
				if (m.IsStatic && m.IsPublic && m.ReturnType == toType && (string.Equals(m.Name, "op_Implicit", StringComparison.Ordinal) || string.Equals(m.Name, "op_Explicit", StringComparison.Ordinal)))
					return true;
			}

			return false;
		}

		public static bool EqualsTo(this MemberInfo? member1, MemberInfo? member2, Type? declaringType = null)
		{
			if (ReferenceEquals(member1, member2))
				return true;

			if (member1 == null || member2 == null)
				return false;

			if (string.Equals(member1.Name, member2.Name, StringComparison.Ordinal) && member1.DeclaringType == member2.DeclaringType)
				return true;

			if (member1 is not PropertyInfo || member2 is not PropertyInfo)
				return false;

			if (!member1.DeclaringType!.IsInterface && !member2.DeclaringType!.IsInterface)
			{
				if (!string.Equals(member1.Name, member2.Name, StringComparison.Ordinal))
					return false;

				// Looks like it will not handle "new" properties case properly
				var isSubclass = member1.DeclaringType!.IsSameOrParentOf(member2.DeclaringType!) ||
								 member2.DeclaringType!.IsSameOrParentOf(member1.DeclaringType!);

				return isSubclass;
			}

			if (member1.DeclaringType!.IsInterface && member2.DeclaringType!.IsInterface)
				return false;

			// interface vs class property comparison inhuman logic
			// we probably will be able to implement it in more clear way after
			// https://github.com/dotnet/runtime/issues/81299
			// implemented, but for now we need to use partial name match for implicit implementations
			if (declaringType == null || declaringType.IsInterface)
				declaringType = member2.DeclaringType!.IsInterface ? member1.DeclaringType! : member2.DeclaringType!;

			// member1 should reference class property
			// member2 should reference interface property
			if (member1.DeclaringType!.IsInterface)
				(member1, member2) = (member2, member1);

			if (!member2.DeclaringType!.IsSameOrParentOf(declaringType))
				return false;

			// we use ".<PROPERTY_NAME>" suffix to match implicit implementations by name
			// it potentially could lead to name conflicts but it's best we can do as full name generation logic is not easy
			if (string.Equals(member1.Name, member2.Name, StringComparison.Ordinal) || member1.Name.EndsWith($".{member2.Name}", StringComparison.Ordinal))
			{
				var getter1 = ((PropertyInfo)member1).GetMethod!;
				var getter2 = ((PropertyInfo)member2).GetMethod!;

				var map = declaringType.GetInterfaceMapEx(member2.DeclaringType!);

				for (var i = 0; i < map.InterfaceMethods.Length; i++)
					if (!map.InterfaceMethods[i].IsStatic &&
						map.InterfaceMethods[i] == getter2 &&
						(map.TargetMethods[i] == getter1 ||
						(string.Equals(map.TargetMethods[i].Name, getter1.Name, StringComparison.Ordinal) && map.TargetMethods[i].DeclaringType == getter1.DeclaringType)))
						return true;

				// (see ColumnMapping_ExternalBaseWithInterface test)
				// This code tries to handle very special case when class implements interface
				// using members of base class, declared in another assembly
				// in such cases compiler generates proxy property accessors without property on target class
				//
				// In that case targetMethod reference proxy method, but member1 property references real getter
				// from base type, which results in failed comparison above
				var accessorNameEnd = $".{getter1.Name}";
				for (var i = 0; i < map.InterfaceMethods.Length; i++)
				{
					if (declaringType == map.TargetMethods[i].DeclaringType && map.TargetMethods[i].Name.EndsWith(accessorNameEnd, StringComparison.Ordinal))
					{
						// now we need to check that target method has no property to avoid false matches
						var targetMethod = map.TargetMethods[i];
						var isProxy      = true;

						foreach (var pi in targetMethod.DeclaringType!.GetDeclaredPropertiesEx())
						{
							if (pi.GetMethod == targetMethod)
							{
								isProxy = false;
								break;
							}
						}

						if (isProxy)
							return true;
					}
				}
			}

			return false;
		}

		#endregion

		public static bool IsAnonymous(this Type type)
		{
			ArgumentNullException.ThrowIfNull(type);

			return
				!type.IsPublic &&
				 type.IsGenericType &&
				// C# anonymous type name prefix
				(type.Name.StartsWith("<>f__AnonymousType", StringComparison.Ordinal) ||
				 // VB.NET anonymous type name prefix
				 type.Name.StartsWith("VB$AnonymousType", StringComparison.Ordinal)) &&
				type.HasAttribute<CompilerGeneratedAttribute>(false);
		}

		internal static MemberInfo GetMemberOverride(this Type type, MemberInfo mi)
		{
			if (mi.DeclaringType == type)
				return mi;

			if (mi is MethodInfo method)
			{
				var baseDefinition = method.GetBaseDefinition();

				foreach (var m in type.GetMethods())
					if (m.GetBaseDefinition() == baseDefinition)
						return m;
			}
			else if (mi is PropertyInfo property)
			{
				if (property.GetMethod != null)
				{
					var baseDefinition = property.GetMethod.GetBaseDefinition();

					foreach (var p in type.GetProperties())
						if (p.GetMethod?.GetBaseDefinition() == baseDefinition)
							return p;
				}

				if (property.SetMethod != null)
				{
					var baseDefinition = property.SetMethod.GetBaseDefinition();

					foreach (var p in type.GetProperties())
						if (p.SetMethod?.GetBaseDefinition() == baseDefinition)
							return p;
				}
			}

			return mi;
		}

		static readonly ConcurrentDictionary<MethodInfo, MethodInfo> _methodDefinitionCache = new ();

		internal static MethodInfo GetGenericMethodDefinitionCached(this MethodInfo method)
		{
			if (!method.IsGenericMethod || method.IsGenericMethodDefinition)
				return method;

			return _methodDefinitionCache.GetOrAdd(method, static mi => mi.GetGenericMethodDefinition());
		}

		/// <summary>
		/// Checks that source type <paramref name="targetType"/> has setter for <paramref name="property"/>.
		/// Supports non-public setters and read-only interface property implementations with setter.
		/// In other words, checks that property on <paramref name="targetType"/> is writeable.
		/// </summary>
		/// <param name="property">Replaces with implementation property if original property is readonly interface property.</param>
		internal static bool HasSetter(this Type targetType, ref PropertyInfo property)
		{
			if (property.SetMethod != null)
				return true;

			if (property.GetMethod == null)
				return false;

			// search for interface property implementation
			if (targetType == property.DeclaringType || !targetType.IsClass || !property.DeclaringType!.IsInterface)
				return false;

			var map = targetType.GetInterfaceMapEx(property.DeclaringType!);
			for (var i = 0; i < map.InterfaceMethods.Length; i++)
			{
				if (!map.InterfaceMethods[i].IsStatic && map.InterfaceMethods[i] == property.GetMethod)
				{
					// find implementation property and check if it has setter
					foreach (var prop in map.TargetType.GetProperties())
						if (prop.GetMethod == map.TargetMethods[i])
						{
							property = prop;
							return true;
						}
				}
			}

			return false;
		}
	}
}
