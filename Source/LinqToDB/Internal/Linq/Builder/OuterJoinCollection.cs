using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Reflection;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq.Builder
{
	/// <summary>
	/// The operators of a <c>SelectMany</c> collection that starts at an outer join source: <c>DefaultIfEmpty</c>,
	/// <c>LeftJoin</c>, <c>RightJoin</c> or <c>FullJoin</c>.
	/// </summary>
	/// <remarks>
	/// The source does not join anything itself, <see cref="SelectManyBuilder"/> makes the join outer when it finds the source at
	/// the top of the collection. An operator that projects hides the source, so such operators are moved out of the collection:
	/// <code>
	/// s.SelectMany(a => root(a).Op(..), (a, r) => g(a, r))
	/// s.SelectMany(a => root(a), (a, x) => (a, x)).Op(..).Select(p => g(p.Item1, p.Item2))
	/// </code>
	/// </remarks>
	sealed class OuterJoinCollection
	{
		readonly LambdaExpression           _collectionSelector;
		readonly MethodCallExpression       _root;
		readonly List<MethodCallExpression> _operators; // the one next to the root is first
		readonly bool                       _isRightOrFull;

		MethodCallExpression? _unsupported;

		OuterJoinCollection(LambdaExpression collectionSelector, MethodCallExpression root, List<MethodCallExpression> operators, bool isRightOrFull)
		{
			_collectionSelector = collectionSelector;
			_root               = root;
			_operators          = operators;
			_isRightOrFull      = isRightOrFull;
		}

		public bool IsRightOrFull => _isRightOrFull;

		/// <summary>Names the operator that hides the outer join.</summary>
		public string HiddenJoinError => string.Format(CultureInfo.InvariantCulture, ErrorHelper.Error_OuterJoin_HiddenByOperator, _root.Method.Name, HidingOperatorName);

		string HidingOperatorName => (_unsupported ?? _operators.Find(static o => !KeepsRootVisible(o) && !IsLiftableWhere(o)) ?? _operators.LastOrDefault() ?? _root).Method.Name;

		public static OuterJoinCollection? Find(ExpressionBuilder builder, IBuildContext sequence, LambdaExpression collectionSelector)
		{
			// the indexed overload
			if (collectionSelector.Parameters.Count != 1)
				return null;

			var parameter  = collectionSelector.Parameters[0];
			var operators  = new List<MethodCallExpression>();
			var current    = collectionSelector.Body.Unwrap();
			var isExpanded = false;

			while (true)
			{
				if (current is MethodCallExpression { IsBuiltInQueryable: true, Arguments.Count: > 0 } call)
				{
					if (GetRootJoinType(builder, call) is { } joinType)
					{
						if (joinType == JoinType.Inner)
							return null;

						operators.Reverse();

						return new OuterJoinCollection(collectionSelector, call, operators, joinType is JoinType.Right or JoinType.Full);
					}

					operators.Add(call);
					current = call.Arguments[0].Unwrap();
				}
				else if (!isExpanded && current is MemberExpression && current.Find(parameter) != null)
				{
					// a group or a sequence projected by the source
					isExpanded = true;

					var body = SequenceHelper.ReplaceBody(current, parameter, sequence);
					if (builder.IsAssociation(body, out _))
						return null;

					var expanded = builder.ExpandToRoot(body, new BuildInfo(sequence, body, new SelectQuery()));

					current = expanded.Transform(
						(sequence, parameter),
						static (ctx, e) => e is ContextRefExpression contextRef && contextRef.BuildContext == ctx.sequence && e.Type == ctx.parameter.Type
							? ctx.parameter
							: e);
				}
				else
				{
					return null;
				}
			}
		}

		static JoinType? GetRootJoinType(ExpressionBuilder builder, MethodCallExpression call)
		{
			if (call.Method.Name is nameof(Queryable.DefaultIfEmpty))
				return JoinType.Left;

			if (call.Method.DeclaringType != typeof(LinqExtensions))
				return null;

			return (call.Method.Name, call.Arguments.Count) switch
			{
				(nameof(LinqExtensions.InnerJoin), 2) => JoinType.Inner,
				(nameof(LinqExtensions.LeftJoin),  2) => JoinType.Left,
				(nameof(LinqExtensions.RightJoin), 2) => JoinType.Right,
				(nameof(LinqExtensions.FullJoin),  2) => JoinType.Full,
				(nameof(LinqExtensions.Join),      3) => builder.EvaluateExpression(call.Arguments[1]) switch
				{
					SqlJoinType.Left  => JoinType.Left,
					SqlJoinType.Right => JoinType.Right,
					SqlJoinType.Full  => JoinType.Full,
					_                 => JoinType.Inner,
				},
				_                                     => null,
			};
		}

		/// <summary>
		/// Rebuilds the <c>SelectMany</c> over <paramref name="source"/> with the operators moved out of the collection.
		/// Returns <see langword="null"/> when no operator hides the root, or one of them cannot be moved.
		/// </summary>
		public Expression? Lift(MappingSchema mappingSchema, Expression source, LambdaExpression? resultSelector, Type resultType)
		{
			if (_isRightOrFull)
				return null;

			var first = _operators.FindIndex(HidesRoot);
			if (first < 0)
				return null;

			// below a moved operator a filter has to see the default row too
			while (first > 0 && IsLiftableWhere(_operators[first - 1]))
				first--;

			for (var i = 0; i < _operators.Count; i++)
			{
				if (i < first ? !KeepsRootVisible(_operators[i]) : !IsLiftable(_operators[i]))
				{
					// a filter can be moved, unless the operator above it stays
					while (i < first && IsLiftableWhere(_operators[i]))
						i++;

					_unsupported = _operators[i];
					return null;
				}
			}

			var parameter   = _collectionSelector.Parameters[0];
			var elementType = _operators[first].Method.GetGenericArguments()[0];
			var item        = Expression.Parameter(elementType, GetElementName(_operators[first]));

			// an inner join is enough for a default row that the next join drops, and Access rejects LEFT JOIN followed by such INNER JOIN
			var collection  = first == 0 && IsDefaultRowDroppedByJoin(mappingSchema) ? _root.Arguments[0] : _operators[first].Arguments[0];

			var result = (Expression)Expression.Call(
				Methods.Queryable.SelectManyProjection.MakeGenericMethod(parameter.Type, elementType, GetPairType(parameter.Type, elementType)),
				source,
				Expression.Quote(Expression.Lambda(
					typeof(Func<,>).MakeGenericType(parameter.Type, typeof(IEnumerable<>).MakeGenericType(elementType)),
					collection,
					parameter)),
				Expression.Quote(Expression.Lambda(MakePair(parameter, item), parameter, item)));

			for (var i = first; i < _operators.Count; i++)
				result = LiftOperator(mappingSchema, result, _operators[i]);

			var pair = MakePairParameter(result, parameter.Name);
			var body = resultSelector == null
				? Item2(pair)
				: resultSelector.Body
					.Replace(resultSelector.Parameters[0], Item1(pair))
					.Replace(resultSelector.Parameters[1], Item2(pair));

			return MakeSelect(result, pair, body, resultType);
		}

		/// <summary>The next join compares a column of the default row, which is null, with a column of a table.</summary>
		bool IsDefaultRowDroppedByJoin(MappingSchema mappingSchema)
		{
			return _root is { Method.Name: nameof(Queryable.DefaultIfEmpty), Arguments.Count: 1 }
				&& _root.Method.GetGenericArguments()[0].IsNullableOrReferenceType
				&& _operators[0] is { Method.Name: nameof(Queryable.Join) } join
				&& IsColumn(join.Arguments[2].UnwrapLambda())
				&& IsColumn(join.Arguments[3].UnwrapLambda())
				&& IsTable(join.Arguments[1].Unwrap());

			// null members of a composite key match, and a computed member can have a value for a null column
			bool IsColumn(LambdaExpression key)
			{
				var current = key.Body.UnwrapConvert();

				if (!mappingSchema.IsScalarType(current.Type))
					return false;

				while (current is MemberExpression { Expression: { } instance } member)
				{
					if (!member.Member.IsNullableValueMember()
						&& (mappingSchema.IsScalarType(instance.Type) || mappingSchema.HasAttribute<ExpressionMethodAttribute>(instance.Type, member.Member)))
					{
						return false;
					}

					current = instance.UnwrapConvert();
				}

				return current == key.Parameters[0];
			}

			static bool IsTable(Expression source)
			{
				while (source is MethodCallExpression { IsBuiltInQueryable: true, Method.Name: nameof(Queryable.Where) } where)
					source = where.Arguments[0].Unwrap();

				return typeof(ITable<>).IsSameOrParentOf(source.Type);
			}
		}

		Expression LiftOperator(MappingSchema mappingSchema, Expression source, MethodCallExpression call)
		{
			var outer = _collectionSelector.Parameters[0];
			var pair  = MakePairParameter(source, outer.Name);

			switch (call.Method.Name)
			{
				case nameof(Queryable.AsQueryable):
				case nameof(Enumerable.AsEnumerable):
					return source;

				case nameof(Queryable.Where):
					return Expression.Call(
						Methods.Queryable.Where.MakeGenericMethod(pair.Type),
						source,
						Expression.Quote(Expression.Lambda(Bind(call.Arguments[1]), pair)));

				case nameof(Queryable.Select):
				{
					var projected = MakePair(Item1(pair), Bind(call.Arguments[1]), call.Method.GetGenericArguments()[1]);

					return MakeSelect(source, pair, projected, projected.Type);
				}

				case nameof(Queryable.SelectMany):
				{
					var types    = call.Method.GetGenericArguments();
					var selector = call.Arguments.Count == 3 ? call.Arguments[2].UnwrapLambda() : null;
					var item     = selector == null ? Expression.Parameter(types[1], "x") : selector.Parameters[1];
					var value    = selector == null ? item : BindFirst(selector);

					return MakeSelectMany(source, pair, item, Bind(call.Arguments[1]), value, types[types.Length - 1]);
				}

				case nameof(Queryable.Join):
				{
					var types     = call.Method.GetGenericArguments();
					var innerKey  = call.Arguments[3].UnwrapLambda();
					var selector  = call.Arguments[4].UnwrapLambda();
					var inner     = selector.Parameters[1];

					if (!IsCorrelated(call.Arguments[1]) && !IsCorrelated(innerKey))
					{
						return Expression.Call(
							Methods.Queryable.Join.MakeGenericMethod(pair.Type, types[1], types[2], GetPairType(outer.Type, types[3])),
							source,
							call.Arguments[1],
							Expression.Quote(Expression.Lambda(Bind(call.Arguments[2]), pair)),
							Expression.Quote(innerKey),
							Expression.Quote(Expression.Lambda(MakePair(Item1(pair), BindFirst(selector), types[3]), pair, inner)));
					}

					var matched = FilterByKey(call, types[1]);

					return MakeSelectMany(source, pair, inner, matched, BindFirst(selector), types[3]);
				}

				case nameof(Queryable.GroupJoin):
				{
					var types    = call.Method.GetGenericArguments();
					var innerKey = call.Arguments[3].UnwrapLambda();
					var selector = call.Arguments[4].UnwrapLambda();
					var group    = selector.Parameters[1];

					if (!IsCorrelated(call.Arguments[1]) && !IsCorrelated(innerKey))
					{
						return Expression.Call(
							Methods.Queryable.GroupJoin.MakeGenericMethod(pair.Type, types[1], types[2], GetPairType(outer.Type, types[3])),
							source,
							call.Arguments[1],
							Expression.Quote(Expression.Lambda(Bind(call.Arguments[2]), pair)),
							Expression.Quote(innerKey),
							Expression.Quote(Expression.Lambda(MakePair(Item1(pair), BindFirst(selector), types[3]), pair, group)));
					}

					var matched = FilterByKey(call, types[1]);

					var grouped = MakePair(Item1(pair), BindFirst(selector).Replace(group, matched), types[3]);

					return MakeSelect(source, pair, grouped, grouped.Type);
				}

				default:
					throw new InvalidOperationException($"Operator '{call.Method.Name}' cannot be moved out of a collection.");
			}

			Expression BindOuter(Expression expression) => expression.Replace(outer, Item1(pair));

			Expression BindFirst(LambdaExpression lambda) => BindOuter(lambda.Body.Replace(lambda.Parameters[0], Item2(pair)));

			Expression Bind(Expression lambda) => BindFirst(lambda.UnwrapLambda());

			bool IsCorrelated(Expression expression) => expression.Find(outer) != null;

			Expression FilterByKey(MethodCallExpression join, Type innerType)
			{
				var innerKey = join.Arguments[3].UnwrapLambda();
				var left     = Bind(join.Arguments[2]);
				var right    = BindOuter(innerKey.Body);
				var filter   = (Expression)ExpressionBuilder.Equal(mappingSchema, left, right);

				// a join never matches a null key, but does match null members of a composite one; the default row has a null for a not nullable key too
				if (mappingSchema.IsScalarType(left.Type))
				{
					var keyType = left.Type.MakeNullable();
					var key     = left.Type == keyType ? left : Expression.Convert(left, keyType);

					filter = Expression.AndAlso(Expression.NotEqual(key, Expression.Constant(null, keyType)), filter);
				}

				var innerSource = BindOuter(join.Arguments[1]);
				var lambda      = Expression.Lambda(filter, innerKey.Parameters[0]);

				return typeof(IQueryable<>).MakeGenericType(innerType).IsAssignableFrom(innerSource.Type)
					? Expression.Call(Methods.Queryable.Where.MakeGenericMethod(innerType), innerSource, Expression.Quote(lambda))
					: Expression.Call(Methods.Enumerable.Where.MakeGenericMethod(innerType), innerSource, lambda);
			}
		}

		static Expression MakeSelect(Expression source, ParameterExpression pair, Expression body, Type resultType)
		{
			return Expression.Call(
				Methods.Queryable.Select.MakeGenericMethod(pair.Type, resultType),
				source,
				Expression.Quote(Expression.Lambda(typeof(Func<,>).MakeGenericType(pair.Type, resultType), body, pair)));
		}

		static Expression MakeSelectMany(Expression source, ParameterExpression pair, ParameterExpression item, Expression collection, Expression value, Type valueType)
		{
			var resultPair = MakePair(Item1(pair), value, valueType);

			return Expression.Call(
				Methods.Queryable.SelectManyProjection.MakeGenericMethod(pair.Type, item.Type, resultPair.Type),
				source,
				Expression.Quote(Expression.Lambda(
					typeof(Func<,>).MakeGenericType(pair.Type, typeof(IEnumerable<>).MakeGenericType(item.Type)),
					collection,
					pair)),
				Expression.Quote(Expression.Lambda(resultPair, pair, item)));
		}

		static bool HidesRoot(MethodCallExpression call)
			=> call.Method.Name is nameof(Queryable.Select) or nameof(Queryable.SelectMany) or nameof(Queryable.Join) or nameof(Queryable.GroupJoin);

		static bool KeepsRootVisible(MethodCallExpression call)
			=> call.Method.Name is nameof(Queryable.AsQueryable) or nameof(Enumerable.AsEnumerable)
				or nameof(Queryable.OrderBy) or nameof(Queryable.OrderByDescending) or nameof(Queryable.ThenBy) or nameof(Queryable.ThenByDescending)
				or nameof(Queryable.Take) or nameof(Queryable.Distinct);

		static bool IsLiftableWhere(MethodCallExpression call)
			=> call.Method.Name is nameof(Queryable.Where) && HasLambda(call, 1, 1);

		static bool IsLiftable(MethodCallExpression call)
		{
			if (call.Method.DeclaringType != typeof(Queryable) && call.Method.DeclaringType != typeof(Enumerable))
				return false;

			// the indexed overloads of Where, Select and SelectMany number the rows of the collection
			return call.Method.Name switch
			{
				nameof(Queryable.AsQueryable) or nameof(Enumerable.AsEnumerable) => true,
				nameof(Queryable.Where)      => IsLiftableWhere(call),
				nameof(Queryable.Select)     => HasLambda(call, 1, 1),
				nameof(Queryable.SelectMany) => HasLambda(call, 1, 1) && (call.Arguments.Count == 2 || HasLambda(call, 2, 2)),
				nameof(Queryable.Join) or nameof(Queryable.GroupJoin) =>
					(call.Arguments.Count == 5 || call.Arguments is { Count: 6 } arguments && arguments[5] is ConstantExpression { Value: null })
					&& HasLambda(call, 2, 1) && HasLambda(call, 3, 1) && HasLambda(call, 4, 2),
				_                            => false,
			};
		}

		static bool HasLambda(MethodCallExpression call, int index, int parameterCount)
			=> call.Arguments[index].Unwrap() is LambdaExpression lambda && lambda.Parameters.Count == parameterCount;

		static string? GetElementName(MethodCallExpression call)
			=> call.Arguments.Skip(1).Select(a => a.Unwrap()).OfType<LambdaExpression>().FirstOrDefault()?.Parameters[0].Name;

		static ParameterExpression MakePairParameter(Expression source, string? name)
			=> Expression.Parameter(TypeHelper.GetEnumerableElementType(source.Type), name);

		static Type GetPairType(Type type1, Type type2) => typeof(ValueTuple<,>).MakeGenericType(type1, type2);

		static NewExpression MakePair(Expression item1, Expression item2, Type? type2 = null)
		{
			type2 ??= item2.Type;

			var pairType = GetPairType(item1.Type, type2);

			return Expression.New(
				pairType.GetConstructorEx(item1.Type, type2)!,
				[item1, item2],
				pairType.GetField(nameof(ValueTuple<,>.Item1))!,
				pairType.GetField(nameof(ValueTuple<,>.Item2))!);
		}

		static MemberExpression Item1(Expression pair) => Expression.Field(pair, nameof(ValueTuple<,>.Item1));

		static MemberExpression Item2(Expression pair) => Expression.Field(pair, nameof(ValueTuple<,>.Item2));
	}
}
