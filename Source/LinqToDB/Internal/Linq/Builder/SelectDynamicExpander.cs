using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Linq.Builder.Visitors;
using LinqToDB.Internal.Mapping;
using LinqToDB.Internal.Reflection;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq.Builder
{
	// Rewrites source.SelectDynamic(...) written inside a lambda into the Select it stands for. It runs in expose, as
	// PivotExpander does: the keys and the names decide the shape of the query, so they have to be in the tree the query
	// cache compares.
	static class SelectDynamicExpander
	{
		static readonly MethodInfo _expandMethod = typeof(SelectDynamicExpander).GetMethod(nameof(ExpandCall), BindingFlags.Static | BindingFlags.NonPublic)!;

		public static bool IsSelectDynamic(MethodCallExpression call)
			=> call.Method.DeclaringType == typeof(LinqExtensions)
				&& call.Method.IsGenericMethod
				&& call.Method.GetGenericMethodDefinition() is var definition
				&& (definition == Methods.LinqToDB.SelectDynamic || definition == Methods.LinqToDB.SelectDynamicNamed);

		public static Expression Expand(MethodCallExpression call, ExposeExpressionVisitor visitor)
			=> _expandMethod.MakeGenericMethod(call.Method.GetGenericArguments()).InvokeExt<Expression>(null, [call, visitor]);

		static Expression ExpandCall<TSource, TKey, TCell, TResult>(MethodCallExpression call, ExposeExpressionVisitor visitor)
		{
			EnsureDynamicColumnSetter(visitor.MappingSchema, typeof(TResult));

			var staticSelector = (Expression<Func<TSource, TResult>>)ReadLambda(call.Arguments[1], "staticSelector", visitor);
			var keys           = ReadKeys<TKey>(call.Arguments[2], "keys", visitor);
			var valueTemplate  = (Expression<Func<TSource, TKey, TCell>>)ReadLambda(call.Arguments[3], "valueTemplate", visitor);
			var nameSelector   = call.Arguments.Count > 4
				? (Func<TKey, string>?)ReadValue(call.Arguments[4], "nameSelector", visitor)
				: null;

			return Expression.Call(
				null,
				Methods.Queryable.Select.MakeGenericMethod(typeof(TSource), typeof(TResult)),
				call.Arguments[0],
				Expression.Quote(BuildSelector(staticSelector, keys, valueTemplate, nameSelector)));
		}

		public static void EnsureDynamicColumnSetter(MappingSchema mappingSchema, Type resultType)
		{
			if (mappingSchema.GetEntityDescriptor(resultType).DynamicColumnSetter == null)
				throw new LinqToDBException(string.Format(CultureInfo.InvariantCulture, ErrorHelper.SelectDynamic.Error_NoDynamicColumnSetter, resultType.DisplayName(fullName: false)));
		}

		// x => new TResult { <static members>, [name(key)] = valueTemplate(x, key), ... }
		public static Expression<Func<TSource, TResult>> BuildSelector<TSource, TKey, TCell, TResult>(
			Expression<Func<TSource, TResult>>     staticSelector,
			TKey[]                                 keys,
			Expression<Func<TSource, TKey, TCell>> valueTemplate,
			Func<TKey, string>?                    nameSelector)
		{
			var (creation, staticBindings) = staticSelector.Body switch
			{
				MemberInitExpression memberInit => (memberInit.NewExpression, memberInit.Bindings),
				NewExpression newExpression     => (newExpression, (IReadOnlyCollection<MemberBinding>)[]),
				_                               => throw new LinqToDBException(ErrorHelper.SelectDynamic.Error_StaticProjectionNotAnObject),
			};

			var row      = staticSelector.Parameters[0];
			var bindings = new List<MemberBinding>(staticBindings.Count + keys.Length);
			var seen     = new HashSet<string>(StringComparer.Ordinal);
			var namedBy  = nameSelector != null ? nameof(nameSelector) : nameof(keys);

			bindings.AddRange(staticBindings);

			for (var i = 0; i < keys.Length; i++)
			{
				var name = nameSelector != null
					? nameSelector(keys[i])
					: Convert.ToString(keys[i], CultureInfo.InvariantCulture);

				if (string.IsNullOrEmpty(name))
					throw new ArgumentException(string.Format(CultureInfo.InvariantCulture, ErrorHelper.SelectDynamic.Error_DynamicColumnEmptyName, i), namedBy);

				if (!seen.Add(name!))
					throw new ArgumentException(string.Format(CultureInfo.InvariantCulture, ErrorHelper.SelectDynamic.Error_DynamicColumnDuplicateName, name), namedBy);

				if (IsMember(typeof(TResult), name!))
					throw new ArgumentException(string.Format(CultureInfo.InvariantCulture, ErrorHelper.DynamicColumns.Error_DynamicColumnShadowsMember, name, typeof(TResult).DisplayName(fullName: false)));

				var cell = valueTemplate.GetBody(row, Expression.Constant(keys[i], typeof(TKey)));

				bindings.Add(Expression.Bind(new DynamicColumnInfo(typeof(TResult), cell.Type, name!), cell));
			}

			return Expression.Lambda<Func<TSource, TResult>>(Expression.MemberInit(creation, bindings), row);
		}

		// A real member wins the lookup, so a column named after one would be shadowed rather than reachable. Methods and
		// indexers do not take part in that lookup.
		static bool IsMember(Type type, string name)
			=> type.GetField(name, BindingFlags.Public | BindingFlags.Instance) != null
				|| type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Any(p => string.Equals(p.Name, name, StringComparison.Ordinal) && p.GetIndexParameters().Length == 0);

		static TKey[] ReadKeys<TKey>(Expression argument, string name, ExposeExpressionVisitor visitor)
		{
			var keys = NotNull(ReadValue(argument, name, visitor), name);

			// Refused before it is enumerated: this runs on every execution of the query, and the sequence may be a query.
			if (keys is IQueryable || !IsCollection((IEnumerable)keys))
				throw new LinqToDBException(string.Format(CultureInfo.InvariantCulture, ErrorHelper.SelectDynamic.Error_ArgumentIsAQuery, name));

			return ((IEnumerable<TKey>)keys).ToArray();
		}

		static bool IsCollection(IEnumerable sequence)
			=> sequence is string or ICollection
				|| sequence.GetType().GetInterfaces().Any(static t => t.IsGenericType
					&& (t.GetGenericTypeDefinition() == typeof(ICollection<>) || t.GetGenericTypeDefinition() == typeof(IReadOnlyCollection<>)));

		// A lambda written in place is taken as it is, so it may read the query; one held in a variable is evaluated.
		static LambdaExpression ReadLambda(Expression argument, string name, ExposeExpressionVisitor visitor)
			=> argument switch
			{
				UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression quoted } => quoted,
				LambdaExpression lambda                                                             => lambda,
				// The compiled query would be built from the first call's lambda and reuse it for every other one.
				_ when argument.Find(ExpressionBuilder.ParametersParam) != null
					=> throw new LinqToDBException(string.Format(CultureInfo.InvariantCulture, ErrorHelper.SelectDynamic.Error_LambdaIsAParameter, name)),
				_ => (LambdaExpression)NotNull(visitor.EvaluateExpression(EnsureQueryIndependent(argument, name)), name),
			};

		static object? ReadValue(Expression argument, string name, ExposeExpressionVisitor visitor)
		{
			EnsureQueryIndependent(argument, name);

			if (visitor.IsCompiledQuery && argument.Find(static e => IsCapturedVariable(e)) != null)
				throw new LinqToDBException(string.Format(CultureInfo.InvariantCulture, ErrorHelper.SelectDynamic.Error_ArgumentIsCaptured, name));

			// Recorded, so the compiled query keys its builds on the value.
			visitor.RecordMaterializedArgumentSlots(argument);

			return visitor.EvaluateExpression(argument);
		}

		static Expression EnsureQueryIndependent(Expression argument, string name)
		{
			if (PivotExpander.ReadsQueryParameter(argument))
			{
				throw new LinqToDBException(string.Format(
					CultureInfo.InvariantCulture,
					typeof(IQueryable).IsAssignableFrom(argument.Type)
						? ErrorHelper.SelectDynamic.Error_ArgumentIsAQuery
						: ErrorHelper.SelectDynamic.Error_ArgumentDependsOnQuery,
					name));
			}

			return argument;
		}

		// A compiled query reads a captured value when it is built, not on every call, so one that can be assigned in
		// between would keep an old column set. Only where a value comes from is judged: what a readonly field, a property
		// without a setter or a static method returns is taken as fixed.
		static bool IsCapturedVariable(Expression expression)
			=> expression switch
			{
				// A closure, an object a method is called on, a collection. A value type is a copy, and reflection data stands
				// for a static method used as a delegate.
				ConstantExpression constant                                          => constant.Value is not (null or ValueType or string or MemberInfo),
				MemberExpression { Expression: null, Member: FieldInfo field }       => !field.IsInitOnly && !field.IsLiteral,
				MemberExpression { Expression: null, Member: PropertyInfo property } => property.CanWrite,
				_                                                                    => false,
			};

		static object NotNull(object? value, string name)
			=> value ?? throw new ArgumentNullException(name);
	}
}
