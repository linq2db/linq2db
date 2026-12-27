using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

using LinqToDB.Expressions;
using LinqToDB.Extensions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Linq.Builder.Visitors;
using LinqToDB.Internal.Reflection;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq.Builder
{
	public sealed class ExpressionTreeOptimizationContext
	{
		public IDataContext  DataContext   { get; }
		public MappingSchema MappingSchema { get; }

		public ExpressionTreeOptimizationContext(IDataContext dataContext)
		{
			DataContext = dataContext;
			MappingSchema = dataContext.MappingSchema;
		}

		#region IsServerSideOnly

		sealed class IsServerSideOnlyCheckVisitor : ExpressionVisitorBase
		{
			bool          _isServerSideOnly;
			MappingSchema _mappingSchema  = default!;

			public bool IsServerSideOnly(Expression expression, MappingSchema mappingSchema)
			{
				Cleanup();

				_mappingSchema = mappingSchema;

				_ = Visit(expression);

				return _isServerSideOnly;
			}

			public override void Cleanup()
			{
				_isServerSideOnly = false;
				_mappingSchema    = default!;

				base.Cleanup();
			}

			public override Expression? Visit(Expression? node)
			{
				var current = _isServerSideOnly;

				var newNode = base.Visit(node);

				return newNode;
			}

			protected override Expression VisitMember(MemberExpression node)
			{
				if (node.Member.IsServerSideOnly(_mappingSchema))
				{
					_isServerSideOnly = true;
					return node;
				}

				return base.VisitMember(node);
			}

			protected override Expression VisitMethodCall(MethodCallExpression node)
			{
				if (node.Method.IsServerSideOnly(_mappingSchema))
				{
					_isServerSideOnly = true;
					return node;
				}

				var tableFunction = node.Method.GetTableFunctionAttribute(_mappingSchema);
				if (tableFunction != null)
				{
					_isServerSideOnly = true;
					return node;
				}

				if (node.Method.IsGenericMethod && node.IsSameGenericMethod(Methods.LinqToDB.AggregateExecute))
				{
					_isServerSideOnly = true;
					return node;
				}

				return base.VisitMethodCall(node);
			}
		}

		static readonly ObjectPool<IsServerSideOnlyCheckVisitor> _serverSideOnlyVisitorPool  = new(() => new IsServerSideOnlyCheckVisitor(), v => v.Cleanup(), 100);
		static readonly ObjectPool<CanBeEvaluatedOnClientCheckVisitor> _canBeEvaluatedOnClientCheckVisitorPool = new(() => new CanBeEvaluatedOnClientCheckVisitor(), v => v.Cleanup(), 100);

		Dictionary<Expression, bool>? _isServerSideOnlyCache;

		public bool IsServerSideOnly(Expression expr)
		{
			if (_isServerSideOnlyCache != null && _isServerSideOnlyCache.TryGetValue(expr, out var result))
				return result;

			if (expr.Type == typeof(Sql.SqlID))
			{
				result = true;
			}
			else
			{
				using var visitor = _serverSideOnlyVisitorPool.Allocate();
				result = visitor.Value.IsServerSideOnly(expr, MappingSchema);
			}

			(_isServerSideOnlyCache ??= new()).Add(expr, result);

			return result;
		}

		#endregion

		#region CanBeEvaluatedOnClient

		sealed class CanBeEvaluatedOnClientCheckVisitor : CanBeEvaluatedOnClientCheckVisitorBase
		{
			MappingSchema _mappingSchema = default!;

			/// <summary>
			/// Check if <paramref name="expression"/> could be evaluated on client side.
			/// </summary>
			public bool CanBeEvaluatedOnClient(Expression expression, MappingSchema mappingSchema, ExpressionTreeOptimizationContext optimizationContext)
			{
				Cleanup();

				OptimizationContext = optimizationContext;
				_mappingSchema       = mappingSchema;

				_ = Visit(expression);

				return CanBeEvaluated;
			}

			public override void Cleanup()
			{
				_mappingSchema = default!;

				base.Cleanup();
			}

			protected override Expression VisitParameter(ParameterExpression node)
			{
				if (node == ExpressionBuilder.ParametersParam || node == ExpressionBuilder.QueryExpressionContainerParam || node == ExpressionBuilder.ExecutionContextParam)
					return node;

				if (node == ExpressionConstants.DataContextParam)
				{
					if (InMethod)
						CanBeEvaluated = false;

					return node;
				}

				return base.VisitParameter(node);
			}

			protected override Expression VisitMember(MemberExpression node)
			{
				var save = InMethod;
				InMethod = true;

				_ = base.VisitMember(node);

				InMethod = save;

				if (!CanBeEvaluated)
					return node;

				if (OptimizationContext.IsServerSideOnly(node))
					CanBeEvaluated = false;

				return node;
			}

			protected override Expression VisitMethodCall(MethodCallExpression node)
			{
				if (!CanBeEvaluated)
					return node;

				if (node.IsSameGenericMethod(Methods.LinqToDB.Select) || ScalarSelectBuilder.IsQueryBatch(node))
				{
					CanBeEvaluated = false;
					return node;
				}

				if (typeof(IQueryable<>).IsSameOrParentOf(node.Type))
				{
					if (node.Arguments.Any(static a => typeof(IDataContext).IsSameOrParentOf(a.Type)) ||
						(node.Object != null && typeof(IDataContext).IsSameOrParentOf(node.Object.Type)))
					{
						CanBeEvaluated = false;
						return node;
					}
				}

				if (node.Method.DeclaringType == typeof(DataExtensions))
				{
					CanBeEvaluated = false;
					return node;
				}

				if (node.Method.IsGenericMethod && node.IsSameGenericMethod(Methods.LinqToDB.AggregateExecute))
				{
					CanBeEvaluated = false;
					return node;
				}

				return base.VisitMethodCall(node);
			}

			public override Expression VisitSqlQueryRootExpression(SqlQueryRootExpression node)
			{
				if (InMethod
					&& ((IConfigurationID)node.MappingSchema).ConfigurationID == ((IConfigurationID)_mappingSchema).ConfigurationID)
				{
					return node;
				}

				CanBeEvaluated = false;
				return node;
			}

			internal override Expression VisitSqlPathExpression(SqlPathExpression node)
			{
				CanBeEvaluated = false;
				return node;
			}
		}

		/// <summary>
		/// Check if <paramref name="expr"/> could be evaluated on client side.
		/// </summary>
		public bool CanBeEvaluatedOnClient(Expression expr)
		{
			using var visitor = _canBeEvaluatedOnClientCheckVisitorPool.Allocate();

			var result = visitor.Value.CanBeEvaluatedOnClient(expr, MappingSchema, this);

			return result;
		}

		#endregion

		#region CanBeConstant

		Expression?                               _lastExpr1;
		(bool isImmutable, bool readsStaticValue) _lastResult1;

		static readonly ObjectPool<IsImmutableVisitor> _isImmutableVisitorPool = new(() => new IsImmutableVisitor(), v => v.Cleanup(), 100);

		sealed class IsImmutableVisitor : ExpressionVisitorBase
		{
			MappingSchema _mappingSchema = default!;

			bool          IsImmutable      { get; set; }
			bool          ReadsStaticValue { get; set; }

			public (bool isImmutable, bool readsStaticValue) CanBeImmutable(Expression expression, MappingSchema mappingSchema)
			{
				_mappingSchema   = mappingSchema;
				IsImmutable      = true;
				ReadsStaticValue = false;
				Visit(expression);
				return (IsImmutable, ReadsStaticValue);
			}

			public override void Cleanup()
			{
				_mappingSchema   = default!;
				IsImmutable      = true;
				ReadsStaticValue = false;

				base.Cleanup();
			}

			[return : NotNullIfNotNull(nameof(node))]
			public override Expression? Visit(Expression? node)
			{
				if (!IsImmutable)
					return node;

				return base.Visit(node);
			}

			private static readonly HashSet<Type> _wholeImmutableTypes = new()
			{
				typeof(string),
				typeof(bool),
				typeof(sbyte),
				typeof(byte),
				typeof(short),
				typeof(ushort),
				typeof(int),
				typeof(uint),
				typeof(long),
				typeof(ulong),
				typeof(char),
			};

			static readonly HashSet<Type> _immutableInstanceMembers = new()
			{
				typeof(DateTime),
				typeof(DateTimeOffset),
				typeof(TimeSpan),
				typeof(Guid),
				typeof(Decimal),
				typeof(Uri),
				typeof(Version),
				typeof(System.Numerics.BigInteger),
#if NET5_0_OR_GREATER
					typeof(nint),
					typeof(nuint),
#endif
#if SUPPORTS_DATEONLY
					typeof(DateOnly),
					typeof(TimeOnly),
#endif
			};

			// Index, Range, IsExternalInit and IsReadOnlyAttribute are matched by name: an assembly whose target lacks them
			// compiles its own copy (a polyfill, or the compiler's embedded attribute).
			static bool IsImmutableInstanceType(Type type)
			{
				return _immutableInstanceMembers.Contains(type) || type.FullName is "System.Index" or "System.Range";
			}

			static readonly ConcurrentDictionary<MemberInfo, bool> _readOnlyMarked = new();

			static bool IsMarkedReadOnly(MemberInfo member)
			{
				return _readOnlyMarked.GetOrAdd(member, static m => m.CustomAttributes.Any(static a => string.Equals(a.AttributeType.FullName, "System.Runtime.CompilerServices.IsReadOnlyAttribute", StringComparison.Ordinal)));
			}

			static bool IsInitOnly(MethodInfo setter)
			{
				return setter.ReturnParameter.GetRequiredCustomModifiers().Any(static m => string.Equals(m.FullName, "System.Runtime.CompilerServices.IsExternalInit", StringComparison.Ordinal));
			}

			bool IsReadOnlyProperty(PropertyInfo property)
			{
				if (property.DeclaringType != null)
				{
					if (_wholeImmutableTypes.Contains(property.DeclaringType))
					{
						return true;
					}

					if (IsImmutableInstanceType(property.DeclaringType) && property.GetMethod != null && !property.GetMethod.IsStatic)
					{
						return true;
					}
				}

				// readonly fixes the struct's instance fields only, so a static property is not covered.
				if (property.DeclaringType?.IsValueType == true && property.GetMethod is { IsStatic: false } && IsMarkedReadOnly(property.DeclaringType))
				{
					return true;
				}

				if (property.SetMethod != null)
				{
					return IsReadOnlyAutoProperty(property);
				}

				return false;
			}

			// { get; } or { get; init; } with no accessor body: only the constructor or an initializer sets it. An override could
			// return anything else.
			static bool IsReadOnlyAutoProperty(PropertyInfo property)
			{
				return (property.SetMethod == null || IsInitOnly(property.SetMethod))
					&& property.GetMethod is { IsStatic: false } getter
					&& (!getter.IsVirtual || getter.IsFinal || property.DeclaringType!.IsSealed)
					&& getter.IsDefined(typeof(CompilerGeneratedAttribute), false)
					&& property.DeclaringType!.GetField($"<{property.Name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic) is { IsInitOnly: true };
			}

			bool IsReadOnlyMethod(MethodInfo method)
			{
				// Check if the method is marked with [IsReadOnly]
				if (IsMarkedReadOnly(method))
				{
					return true;
				}

				// Check if the method belongs to a readonly struct and is not modifying state
				if (method.DeclaringType?.IsValueType == true && IsMarkedReadOnly(method.DeclaringType))
				{
					// Instance methods in readonly structs are implicitly read-only
					if (!method.IsStatic && !string.Equals(method.Name, ".ctor", StringComparison.Ordinal))
					{
						return true;
					}
				}

				if (method.DeclaringType != null)
				{
					if (_wholeImmutableTypes.Contains(method.DeclaringType))
					{
						return true;
					}

					if (method.IsStatic)
					{
						if (method.DeclaringType == typeof(Math))
						{
							return true;
						}

						if (method.DeclaringType != null)
						{
							if (method.GetExpressionAttribute(_mappingSchema) is { PreferServerSide: false, IsPure: true }
								&& !method.IsServerSideOnly(_mappingSchema))
							{
								return true;
							}
						}
					}
					else
					{
						if (method.DeclaringType != null && IsImmutableInstanceType(method.DeclaringType))
						{
							return true;
						}

						if (method.DeclaringType == typeof(object) && string.Equals(method.Name, nameof(ToString), StringComparison.Ordinal))
						{
							return true;
						}
					}
				}

				return false;
			}

			protected override Expression VisitMethodCall(MethodCallExpression node)
			{
				if (IsReadOnlyMethod(node.Method))
					return base.VisitMethodCall(node);

				// we cannot predict the result of method call
				IsImmutable = false;
				return node;
			}

			protected override Expression VisitMember(MemberExpression node)
			{
				return VisitMember(node, asHolder: false);
			}

			static readonly ConcurrentDictionary<Type, bool> _deepImmutableStructs = new();

			// A value read whole must be of a type whose value cannot change; a holder of a further read only needs a fixed reference.
			// A struct qualifies when every instance field does, so it cannot reach mutable state (an array, a mutable object).
			static bool IsValueImmutableType(Type type)
			{
				type = type.UnwrapNullableType();

				if (type.IsPrimitive || type.IsEnum || _wholeImmutableTypes.Contains(type) || IsImmutableInstanceType(type))
					return true;

				if (!type.IsValueType)
					return false;

				return _deepImmutableStructs.GetOrAdd(type, static t =>
				{
					foreach (var field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
					{
						if (field.FieldType == t || !IsValueImmutableType(field.FieldType))
							return false;
					}

					return true;
				});
			}

			static bool IsNullConstant(Expression expression)
			{
				return expression.UnwrapConvert() is ConstantExpression { Value: null };
			}

			// An override could return anything else, so a virtual property has to be declared by the created type itself.
			static bool IsAutoProperty(PropertyInfo property, Type createdType)
			{
				return property is { GetMethod: { IsStatic: false } getter, SetMethod: { } setter }
					&& (!getter.IsVirtual || getter.IsFinal || property.DeclaringType == createdType)
					&& getter.IsDefined(typeof(CompilerGeneratedAttribute), false)
					&& setter.IsDefined(typeof(CompilerGeneratedAttribute), false);
			}

			// An accessor with a body, a sibling's included, can give the member any other value, and so can a sibling field that
			// shares its bytes.
			static Expression? GetInitializedValue(MemberInitExpression init, MemberInfo member)
			{
				Expression? value = null;

				foreach (var binding in init.Bindings)
				{
					if (binding is not MemberAssignment assignment
						|| binding.Member.DeclaringType is { IsExplicitLayout: true }
						|| (binding.Member is PropertyInfo property && !IsAutoProperty(property, init.Type)))
					{
						return null;
					}

					if (binding.Member == member)
						value = assignment.Expression;
				}

				return value;
			}

			// The constructor parameters of Tuple and ValueTuple are named after the items.
			static Expression? GetTupleItem(NewExpression created, MemberInfo member)
			{
				if (created.Constructor == null
					|| created.Type.FullName is not { } name
					|| !(name.StartsWith("System.ValueTuple`", StringComparison.Ordinal) || name.StartsWith("System.Tuple`", StringComparison.Ordinal)))
				{
					return null;
				}

				var index = Array.FindIndex(created.Constructor.GetParameters(), p => string.Equals(p.Name, member.Name, StringComparison.OrdinalIgnoreCase));

				return index >= 0 ? created.Arguments[index] : null;
			}

			// new { A = new { B = x } }.A.B is x, and so is a member set by an initializer or an item of a tuple.
			static Expression? GetCreatedValue(MemberExpression node)
			{
				var holder = node.Expression?.UnwrapConvert();

				if (holder is MemberExpression member)
					holder = GetCreatedValue(member)?.UnwrapConvert();

				return holder switch
				{
					NewExpression { Members: { } members } created => members.IndexOf(node.Member) is >= 0 and var index ? created.Arguments[index] : null,
					NewExpression created                          => GetTupleItem(created, node.Member),
					MemberInitExpression init                      => GetInitializedValue(init, node.Member),
					_                                              => null,
				};
			}

			// A member of a struct read from a holder is as fixed as the struct itself, which the visit of the holder decides.
			// Not so for a struct created in place, whose constructor can set the member to any other value, or for a boxed one,
			// which can be changed through an interface.
			static bool IsStructOfHolder(Expression holder)
			{
				if (!holder.Type.IsValueType)
					return false;

				while (holder.UnwrapConvert() is MemberExpression member)
				{
					if (GetCreatedValue(member) is not { } created)
						return member.Type.IsValueType;

					holder = created;
				}

				return false;
			}

			void VisitHolder(Expression holder)
			{
				if (holder.UnwrapConvert() is MemberExpression member)
					VisitMember(member, asHolder: true);
				else
					Visit(holder);
			}

			Expression VisitMember(MemberExpression node, bool asHolder)
			{
				if (!IsImmutable)
					return node;

				if (!asHolder && !IsValueImmutableType(node.Type))
				{
					IsImmutable = false;
					return node;
				}

				if (node.Expression is null)
				{
					if (node.Member is FieldInfo { IsStatic: true, IsInitOnly: true })
					{
						return node;
					}

					if (node.Member is PropertyInfo property && IsReadOnlyProperty(property))
					{
						return node;
					}

					if (node.Member is PropertyInfo { SetMethod: null, DeclaringType: { } declaringType } && IsImmutableInstanceType(declaringType))
					{
						// The clocks change between executions; the rest (Index.End, BigInteger.One) are fixed.
						if (node.Member.Name is nameof(DateTime.Now) or nameof(DateTime.UtcNow) or nameof(DateTime.Today))
							ReadsStaticValue = true;

						return node;
					}

					IsImmutable = false;
				}
				else
				{
					if (node.Expression.UnwrapConvert() is not ConstantExpression)
					{
						// A member of an object created in place is the argument it was created with.
						if (GetCreatedValue(node) is { } created)
						{
							if (asHolder)
								VisitHolder(created);
							else
								Visit(created);

							return node;
						}

						// A member read through a static holder must itself be read-only; the key holds only the member chain.
						if (node.Member is FieldInfo { IsInitOnly: false } || (node.Member is PropertyInfo p && !IsReadOnlyProperty(p) && !IsReadOnlyAutoProperty(p)))
						{
							if (!IsStructOfHolder(node.Expression))
							{
								IsImmutable = false;
								return node;
							}
						}

						// A struct's property can read any state the struct references. Those of Nullable<T> read only its own fields.
						if (node.Member is PropertyInfo
							&& node.Expression.Type.IsValueType
							&& Nullable.GetUnderlyingType(node.Expression.Type) == null
							&& !IsValueImmutableType(node.Expression.Type))
						{
							IsImmutable = false;
							return node;
						}

						VisitHolder(node.Expression);
						return node;
					}

					if (node.Member is PropertyInfo property && IsReadOnlyProperty(property))
					{
						Visit(node.Expression);
						return node;
					}

					IsImmutable = false;
				}

				return node;
			}

			protected override Expression VisitUnary(UnaryExpression node)
			{
				// The length of an array cannot change, unlike its elements.
				if (node.NodeType == ExpressionType.ArrayLength)
				{
					VisitHolder(node.Operand);
					return node;
				}

				return base.VisitUnary(node);
			}

			protected override Expression VisitBinary(BinaryExpression node)
			{
				// A null test reads only the reference, which a static or init-only holder fixes.
				if (node.NodeType is ExpressionType.Equal or ExpressionType.NotEqual && node.Method == null)
				{
					if (IsNullConstant(node.Right))
					{
						VisitHolder(node.Left);
						return node;
					}

					if (IsNullConstant(node.Left))
					{
						VisitHolder(node.Right);
						return node;
					}
				}

				return base.VisitBinary(node);
			}

			protected override Expression VisitConstant(ConstantExpression node)
			{
				// The key compares a scalar by value; a collection by reference (its elements may change), a removed constant
				// by type only.
				if (!ExpressionCacheHelpers.IsComparedByValueInKey(node, _mappingSchema))
				{
					IsImmutable = false;
					return node;
				}

				return base.VisitConstant(node);
			}

			public override Expression VisitSqlQueryRootExpression(SqlQueryRootExpression node)
			{
				IsImmutable = false;
				return node;
			}

			public override Expression VisitSqlPlaceholderExpression(SqlPlaceholderExpression node)
			{
				IsImmutable = false;
				return node;
			}

			protected override Expression VisitParameter(ParameterExpression node)
			{
				if (node == ExpressionBuilder.ParametersParam || node == ExpressionBuilder.QueryExpressionContainerParam || node == ExpressionBuilder.ExecutionContextParam)
				{
					IsImmutable = false;
					return node;
				}

				return node;
			}

		}

		public bool IsImmutable(Expression expr)
		{
			var (isImmutable, readsStaticValue) = GetImmutability(expr);

			return isImmutable && !readsStaticValue;
		}

		/// <summary>
		/// Whether only a clock (<see cref="DateTime.Now"/>, <see cref="DateTimeOffset.UtcNow"/>) keeps
		/// <paramref name="expr"/> from being immutable.
		/// </summary>
		internal bool IsImmutableButStaticValue(Expression expr)
		{
			var (isImmutable, readsStaticValue) = GetImmutability(expr);

			return isImmutable && readsStaticValue;
		}

		(bool isImmutable, bool readsStaticValue) GetImmutability(Expression expr)
		{
			if (_lastExpr1 == expr)
				return _lastResult1;

			using var visitor = _isImmutableVisitorPool.Allocate();

			var result = visitor.Value.CanBeImmutable(expr, MappingSchema);

			_lastExpr1 = expr;
			return _lastResult1 = result;
		}

		#endregion

		#region PreferServerSide

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private bool PreferServerSide(bool enforceServerSide, Expression expr)
		{
			return expr.Find((context: this, enforceServerSide), static (ctx, e) => ctx.context.PreferServerSide(e, ctx.enforceServerSide)) != null;
		}

		public bool PreferServerSide(Expression expr, bool enforceServerSide)
		{
			switch (expr.NodeType)
			{
				case ExpressionType.MemberAccess:
				{
					var pi = (MemberExpression)expr;
					var l  = LinqToDB.Linq.Expressions.ConvertMember(MappingSchema, pi.Expression?.Type, pi.Member);

					if (l != null)
					{
						var info = l.Body.Unwrap();

						if (l.Parameters.Count == 1 && pi.Expression != null)
							info = info.Replace(l.Parameters[0], pi.Expression);

						return PreferServerSide(enforceServerSide, info);
					}

					var attr = pi.Member.GetExpressionAttribute(MappingSchema);
					return attr != null && (attr.PreferServerSide || enforceServerSide) && !CanBeEvaluatedOnClient(expr);
				}

				case ExpressionType.Call:
				{
					var pi = (MethodCallExpression)expr;
					var l  = LinqToDB.Linq.Expressions.ConvertMember(MappingSchema, pi.Object?.Type, pi.Method);

					if (l != null)
						return PreferServerSide(enforceServerSide, l.Body.Unwrap());

					var attr = pi.Method.GetExpressionAttribute(MappingSchema);
					return attr != null && (attr.PreferServerSide || enforceServerSide) && !CanBeEvaluatedOnClient(expr);
				}

				default:
				{
					if (expr is BinaryExpression binary)
					{
						var l = LinqToDB.Linq.Expressions.ConvertBinary(MappingSchema, binary);
						if (l != null)
						{
							var body = l.Body.Unwrap();
							var newExpr = body.Transform((l, binary), static (context, wpi) =>
							{
								if (wpi.NodeType == ExpressionType.Parameter)
								{
									if (context.l.Parameters[0] == wpi)
										return context.binary.Left;
									if (context.l.Parameters[1] == wpi)
										return context.binary.Right;
								}

								return wpi;
							});

							return PreferServerSide(newExpr, enforceServerSide);
						}
					}

					break;
				}
			}

			return false;
		}

		#endregion
	}
}
