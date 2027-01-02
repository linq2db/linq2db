using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Reflection;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq.Builder
{
	internal partial class ExpressionBuilder
	{
		#region BuildExpression

		sealed class FinalizeExpressionVisitor : ExpressionVisitorBase
		{
			HashSet<Expression>?                                                           _visited;
			HashSet<Expression>?                                                           _duplicates;
			Dictionary<Expression, Expression>?                                            _constructed;
			Dictionary<Expression, (ParameterExpression variable, Expression assignment)>? _constructedAssignments;

			ExpressionGenerator _generator = default!;
			IBuildContext       _context   = default!;
			bool                _constructRun;

			internal override Expression VisitSqlReaderIsNullExpression(SqlReaderIsNullExpression node)
			{
				return node;
			}

			internal override Expression VisitSqlEagerLoadExpression(SqlEagerLoadExpression node)
			{
				return node;
			}

			public override Expression VisitSqlGenericConstructorExpression(SqlGenericConstructorExpression node)
			{
				if (!_constructRun)
				{
					_visited ??= new(ExpressionEqualityComparer.Instance);
					if (!_visited.Add(node))
					{
						_duplicates ??= new(ExpressionEqualityComparer.Instance);
						_duplicates.Add(node);
					}
					else
					{
						var local = ConstructObject(node);
						local = TranslateExpression(local);

						// collecting recursively
						var collect = Visit(local);
					}

					return node;
				}

				_constructed ??= new(ExpressionEqualityComparer.Instance);
				if (!_constructed.TryGetValue(node, out var constructed))
				{
					constructed = ConstructObject(node);
					constructed = TranslateExpression(constructed);
					constructed = Visit(constructed);

					_constructed.Add(node, constructed);
				}

				if (_duplicates != null && _duplicates.Contains(node))
				{
					_constructedAssignments ??= new(ExpressionEqualityComparer.Instance);
					if (!_constructedAssignments.TryGetValue(node, out var assignmentPair))
					{
						// A non-nullable struct is memoized through Nullable<T>, so the variable can still read as unassigned.
						var variableType = node.Type.MakeNullable();
						var lifted       = variableType != node.Type;
						var variable     = _generator.AssignToVariable(Expression.Default(variableType));
						Expression assign;

						if (SequenceHelper.HasContextRef(constructed))
						{
							// Keep unresolved context references visible to subsequent builder passes.
							assign = Expression.Assign(variable, Expression.Coalesce(variable, Lift(constructed)));
						}
						else
						{
							// Keep a single copy of a potentially large constructor tree while preserving lazy,
							// branch-specific construction at each use site.
							var factory = _generator.AssignToVariable(Expression.Lambda(constructed));
							assign = Expression.Assign(variable, Expression.Coalesce(variable, Lift(Expression.Invoke(factory))));
						}

						if (lifted)
							assign = Expression.Convert(assign, node.Type);

						Expression Lift(Expression value) =>
							lifted ? Expression.Convert(value, variableType) : value;

						assignmentPair = (variable, assign);

						_constructedAssignments.Add(node, assignmentPair);
					}

					return assignmentPair.assignment;
				}

				return constructed;
			}

			protected override Expression VisitMethodCall(MethodCallExpression node)
			{
				var newNode = base.VisitMethodCall(node);
				if (!ReferenceEquals(newNode, node))
					return Visit(newNode);

				if (_constructRun)
				{
					// remove translation helpers
					if (node.IsSameGenericMethod(Methods.LinqToDB.ApplyModifierInternal)
						|| node.IsSameGenericMethod(Methods.LinqToDB.DisableFilterInternal)
						|| node.IsSameGenericMethod(Methods.LinqToDB.LoadWithInternal))
					{
						return node.Arguments[0];
					}
				}

				return node;
			}

			Expression TranslateExpression(Expression local)
			{
				var translated = _context.Builder.BuildSqlExpression(_context, local, buildPurpose : BuildPurpose.Expression, buildFlags : BuildFlags.ForceDefaultIfEmpty | BuildFlags.ValueOfProjection);

				var lambdaResolver = new LambdaResolveVisitor(_context, BuildPurpose.Expression, false);
				translated = lambdaResolver.Visit(translated);

				return translated;
			}

			Expression ConstructObject(SqlGenericConstructorExpression node)
			{
				return _context.Builder.Construct(_context.Builder.MappingSchema, node, ProjectFlags.Expression);
			}

			public Expression Finalize(Expression expression, IBuildContext context, ExpressionGenerator generator)
			{
				_visited                = new HashSet<Expression>(ExpressionEqualityComparer.Instance);
				_duplicates             = default;
				_constructed            = default;
				_constructedAssignments = default;
				_generator              = generator;
				_context                = context;

				var result = expression;
				while (true)
				{
					_visited.Clear();

					_constructRun = false;
					Visit(result);

					_constructRun = true;
					var current = result;
					result = Visit(current);

					result = TranslateExpression(result);

					if (ReferenceEquals(current, result))
						break;
				}

				return result;
			}

			public override void Cleanup()
			{
				_visited   = default!;
				_generator = default!;
				_context   = default!;

				_duplicates             = default;
				_constructed            = default;
				_constructedAssignments = default;
				_constructRun           = false;

				base.Cleanup();
			}
		}

		/// <summary>
		/// Set while eager-load processing recursively builds a harvester sub-query, so the nested
		/// <see cref="FinalizeProjection{T}"/> calls skip the <c>ImplicitCollectionLoading</c> guard —
		/// those loads were already validated on the top-level query.
		/// </summary>
		bool _inEagerLoadProcessing;

		/// <summary>
		/// Finalizes the query projection: resolves constructors, processes eager loads, and applies the
		/// strategy-determined finalizer (e.g. <c>ToColumns</c> for Default/KeyedQuery, identity for CteUnion).
		/// </summary>
		Expression FinalizeProjection<T>(
			IBuildContext        context,
			Expression           expression,
			ParameterExpression  queryParameter,
			ref List<Harvester>? harvesters,
			Expression[]         previousKeys,
			SqlOutputClause?     output = null)
		{
			if (expression.NodeType == ExpressionType.Default)
				return expression;

			var postProcessed  = FinalizeConstructors(context, expression);

			// a collection needs a query of its own, an OUTPUT / RETURNING clause returns columns only
			if (output != null && postProcessed.Find(static e => e is SqlEagerLoadExpression) is SqlEagerLoadExpression collection)
				return SqlErrorExpression.EnsureError(collection.SequenceExpression, expression.Type);

			if (DataContext.Options.LinqOptions.ImplicitCollectionLoading == ImplicitCollectionLoading.Throw && !_inEagerLoadProcessing && context.TranslationModifier.EagerLoadingStrategy == null)
			{
				// Strict mode: reject implicit collection eager loads (those not explicitly marked via LoadWith/ThenLoad).
				// A per-query With*LoadStrategy marker sets a strategy on the context modifier and opts the whole query in.
				// Guarded only for the top-level user query — the recursive harvester sub-query builds that
				// eager-load processing performs (below) re-build already-authorized loads (e.g. a LoadWith
				// load-function's nested collection) and would otherwise re-trip the guard without marker context.
				new ImplicitEagerLoadGuardVisitor().Visit(postProcessed);
			}

			var savedInEagerLoadProcessing = _inEagerLoadProcessing;
			_inEagerLoadProcessing = true;

			try
			{
				var correctedEager = CompleteEagerLoadingExpressions(postProcessed, context, queryParameter, ref harvesters, previousKeys, out var finalizer);

				if (SequenceHelper.HasError(correctedEager))
					return correctedEager;

				if (!ExpressionEqualityComparer.Instance.Equals(correctedEager, postProcessed))
					postProcessed = FinalizeConstructors(context, correctedEager);

				return output != null ? ToOutputColumns(output, postProcessed) : finalizer(postProcessed);
			}
			finally
			{
				_inEagerLoadProcessing = savedInEagerLoadProcessing;
			}
		}

		public sealed class ParentInfo
		{
			Dictionary<SelectQuery, SelectQuery>? _info;

			public bool GetParentQuery(SelectQuery rootQuery, SelectQuery currentQuery, [MaybeNullWhen(false)] out SelectQuery? parentQuery)
			{
				if (_info == null)
				{
					_info = new(Utils.ObjectReferenceEqualityComparer<SelectQuery>.Default);
					BuildParentsInfo(rootQuery, _info);
				}

				return _info.TryGetValue(currentQuery, out parentQuery);
			}

			static void BuildParentsInfo(SelectQuery selectQuery, Dictionary<SelectQuery, SelectQuery> parentInfo)
			{
				foreach (var ts in selectQuery.From.Tables)
				{
					if (ts.Source is SelectQuery sc)
					{
						parentInfo[sc] = selectQuery;
						BuildParentsInfo(sc, parentInfo);
					}

					foreach (var join in ts.Joins)
					{
						if (join.Table.Source is SelectQuery jc)
						{
							parentInfo[jc] = selectQuery;
							BuildParentsInfo(jc, parentInfo);
						}
					}
				}
			}

			public void Cleanup()
			{
				_info = null;
			}
		}

		public TExpression UpdateNesting<TExpression>(IBuildContext upToContext, TExpression expression)
			where TExpression : Expression
		{
			var corrected = UpdateNesting(upToContext.SelectQuery, expression);
			
			return corrected;
		}

		public TExpression UpdateNesting<TExpression>(SelectQuery upToQuery, TExpression expression)
			where TExpression : Expression
		{
			using var parentInfo = ParentInfoPool.Allocate();

			var corrected = UpdateNestingInternal(upToQuery, expression, parentInfo.Value);

			return corrected;
		}

		TExpression UpdateNestingInternal<TExpression>(SelectQuery upToQuery, TExpression expression, ParentInfo parentInfo)
			where TExpression : Expression
		{
			// short path
			if (expression is SqlPlaceholderExpression currentPlaceholder && currentPlaceholder.SelectQuery == upToQuery)
				return expression;

			var withColumns =
				expression.Transform(
					(builder: this, upToQuery, parentInfo),
					static (context, expr) =>
					{
						if (expr is SqlPlaceholderExpression placeholder && !ReferenceEquals(context.upToQuery, placeholder.SelectQuery))
						{
							do
							{
								if (placeholder.SelectQuery == null)
									break;

								if (ReferenceEquals(context.upToQuery, placeholder.SelectQuery))
									break;

								if (!context.parentInfo.GetParentQuery(context.upToQuery, placeholder.SelectQuery, out var parentQuery))
									break;

								placeholder = context.builder.MakeColumn(parentQuery, placeholder);
							} while (true);

							return placeholder;
						}

						return expr;
					});

			return (TExpression)withColumns;
		}

		public Expression ToColumns(IBuildContext rootContext, Expression expression)
		{
			return ToColumns(rootContext.SelectQuery, expression);
		}

		public Expression ToColumns(SelectQuery rootQuery, Expression expression)
		{
			using var parentInfo = ParentInfoPool.Allocate();

			var withColumns =
				expression.Transform(
					(builder: this, parentInfo: parentInfo.Value, rootQuery),
					static (context, expr) =>
					{
						if (expr is SqlPlaceholderExpression { SelectQuery: { } } placeholder)
						{
							do
							{
								if (placeholder.SelectQuery == null)
									break;

								if (placeholder.Sql is SqlRowExpression)
								{
									throw new LinqToDBException("Sql.Row(...) cannot be top level expression.");
								}

								if (ReferenceEquals(placeholder.SelectQuery, context.rootQuery))
								{
									placeholder = context.builder.MakeColumn(null, placeholder);
									break;
								}

								if (!context.parentInfo.GetParentQuery(context.rootQuery, placeholder.SelectQuery, out var parentQuery))
								{
									// Handling OUTPUT cases
									//
									placeholder = context.builder.MakeColumn(null, placeholder);
									break;
								}

								placeholder = context.builder.MakeColumn(parentQuery, placeholder);

							} while (true);

							return placeholder;
						}

						return expr;
					});

			return withColumns;
		}

		/// <summary>
		/// Builds the projection of an OUTPUT / RETURNING clause. <see cref="ToOutputColumns"/> fills the clause once the projection is finalized.
		/// </summary>
		public Expression BuildOutputProjection(IBuildContext selectContext, ContextRefExpression projectionRef, SqlOutputClause output)
		{
			var projection = BuildSqlExpression(selectContext, projectionRef);

			// only columns come back from the statement: a method without a translation can't be returned
			if (SequenceHelper.HasContextRef(projection))
				throw SqlErrorExpression.CreateException(projection, null);

			output.OutputColumns = [];

			return projection;
		}

		/// <summary>
		/// Numbers the columns the finalized projection reads and makes the clause return them in that order.
		/// </summary>
		Expression ToOutputColumns(SqlOutputClause output, Expression projection)
		{
			var outputQuery = new SelectQuery();
			var withColumns = ToColumns(outputQuery, SequenceHelper.CorrectSelectQuery(projection, outputQuery));

			// a projection without columns still needs the rows
			output.OutputColumns = outputQuery.Select.Columns.Count > 0
				? outputQuery.Select.Columns.ConvertAll(static c => c.Expression)
				: [new SqlValue(1)];

			return withColumns;
		}

		public ExpressionBuildVisitor.CacheSnapshot CreateSnapshot()
		{
			return _buildVisitor.CreateSnapshot();
		}

		public static SqlErrorExpression CreateSqlError(Expression expression)
		{
			return new SqlErrorExpression(expression);
		}

		/// <summary>
		/// Returns the elements of an array argument: those of an inline array, or, for an array of lambdas, the lambdas a
		/// captured array, a compiled-query argument or a method call evaluates to. In an inline array of lambdas, an
		/// element read from a variable rather than written in place is evaluated too. Every evaluated selector is
		/// returned exposed, as an inline one is, and registered for comparison on every cache reuse; a null array or a
		/// null selector is declined.
		/// </summary>
		public bool TryGetArrayItems(Expression argument, [NotNullWhen(true)] out IReadOnlyList<Expression>? items)
		{
			// An empty array of lambdas written in place (new Expression<…>[0]) is a NewArrayBounds node, whose Expressions
			// hold its size: it is evaluated below like a captured array.
			if (argument.Unwrap() is NewArrayExpression literal
				&& (literal.NodeType == ExpressionType.NewArrayInit || !typeof(LambdaExpression).IsAssignableFrom(literal.Type.GetElementType())))
			{
				return TryGetLiteralItems(literal, out items);
			}

			if (argument.Type.IsArray
				&& typeof(LambdaExpression).IsAssignableFrom(argument.Type.GetElementType())
				&& CanBeEvaluatedOnClient(argument)
				&& EvaluateExpression(argument) is LambdaExpression[] lambdas
				&& Array.TrueForAll(lambdas, static l => l != null))
			{
				items = RegisterSelectors(Expression.Convert(argument, typeof(LambdaExpression[])), lambdas);
				return true;
			}

			items = null;
			return false;
		}

		bool TryGetLiteralItems(NewArrayExpression literal, [NotNullWhen(true)] out IReadOnlyList<Expression>? items)
		{
			items = literal.Expressions;

			if (!typeof(LambdaExpression).IsAssignableFrom(literal.Type.GetElementType()))
				return true;

			Expression[]? resolved = null;

			for (var i = 0; i < literal.Expressions.Count; i++)
			{
				var element = literal.Expressions[i];

				if (element.Unwrap() is LambdaExpression)
					continue;

				if (!CanBeEvaluatedOnClient(element) || EvaluateExpression(element) is not LambdaExpression lambda)
				{
					items = null;
					return false;
				}

				var exposed = RegisterSelectors(
					Expression.NewArrayInit(typeof(LambdaExpression), Expression.Convert(element, typeof(LambdaExpression))),
					new[] { lambda });

				if (resolved == null)
				{
					resolved = new Expression[literal.Expressions.Count];
					literal.Expressions.CopyTo(resolved, 0);
				}

				resolved[i] = exposed[0];
			}

			if (resolved != null)
				items = resolved;

			return true;
		}

		// The cache key does not hold the selectors, which shape the SQL, so every reuse compares them. The builder gets
		// the lambdas the key compares.
		IReadOnlyList<LambdaExpression> RegisterSelectors(Expression accessor, LambdaExpression[] lambdas)
		{
			var key = new LambdaArrayKey(lambdas, DataContext);

			ParametersContext.MarkAsValue(Expression.Call(_createLambdaArrayKey, accessor, ExpressionConstants.DataContextParam), key);

			return key.Lambdas;
		}

		static readonly MethodInfo _createLambdaArrayKey = MemberHelper.MethodOf(() => LambdaArrayKey.Create(null, null!));

		/// <summary>
		/// A snapshot of selectors compared structurally, as the query cache compares an inline array, instead of by the
		/// reference equality of <see cref="LambdaExpression"/>.
		/// </summary>
		internal sealed class LambdaArrayKey : IEquatable<LambdaArrayKey>
		{
			readonly LambdaExpression[] _lambdas;

			public LambdaArrayKey(LambdaExpression[] lambdas, IDataContext dataContext)
			{
				// Exposed as the query's own tree is, so a [SqlQueryDependent] value a selector reads, such as a
				// Sql.Property name, is compared by value rather than through the closure it is read from.
				var optimizationContext = new ExpressionTreeOptimizationContext(dataContext);

				_lambdas = new LambdaExpression[lambdas.Length];

				for (var i = 0; i < lambdas.Length; i++)
				{
					if (lambdas[i] != null)
						_lambdas[i] = (LambdaExpression)ExposeExpression(lambdas[i], dataContext, optimizationContext, null, optimizeConditions : true, compactBinary : true);
				}
			}

			public IReadOnlyList<LambdaExpression> Lambdas => _lambdas;

			public static LambdaArrayKey? Create(LambdaExpression[]? lambdas, IDataContext dataContext)
			{
				return lambdas == null ? null : new LambdaArrayKey(lambdas, dataContext);
			}

			public bool Equals([NotNullWhen(true)] LambdaArrayKey? other)
			{
				if (other == null || other._lambdas.Length != _lambdas.Length)
					return false;

				for (var i = 0; i < _lambdas.Length; i++)
				{
					if (!ExpressionEqualityComparer.Instance.Equals(_lambdas[i], other._lambdas[i]))
						return false;
				}

				return true;
			}

			public override bool Equals([NotNullWhen(true)] object? obj)
			{
				return Equals(obj as LambdaArrayKey);
			}

			public override int GetHashCode()
			{
				var hashCode = new HashCode();

				foreach (var lambda in _lambdas)
				{
					hashCode.Add(ExpressionEqualityComparer.Instance.GetHashCode(lambda));
				}

				return hashCode.ToHashCode();
			}
		}

		/// <summary>
		/// Registers extension member/arguments, which are not translated into SQL, for by-value comparison during query
		/// cache lookup. Extension builder may read such value to generate SQL, which makes it a part of the query shape.
		/// </summary>
		/// <param name="expression">Extension member or method call expression.</param>
		/// <param name="translatedToSql">Expressions, translated into SQL while extension was built.</param>
		public void RegisterExtensionAccessors(Expression expression, HashSet<Expression> translatedToSql)
		{
			void Register(Expression expr)
			{
				// Translated value is passed to the database as a parameter (or registered as SqlValue by
				// ParametersContext), so it is already compared through its own accessor.
				//
				if (IsTranslatedToSql(expr) || !CanBeEvaluatedOnClient(expr))
					return;

				// A constant the cache key keeps is already compared there, structurally and for free. Registering it
				// would replace it with a placeholder and move that comparison onto a compiled accessor instead.
				//
				if (expr is ConstantExpression constant && !ExpressionCacheHelpers.ShouldRemoveConstantFromCache(constant, MappingSchema))
					return;

				var value = EvaluateExpression(expr);
				ParametersContext.MarkAsValue(expr, value);
			}

			bool IsTranslatedToSql(Expression expr)
			{
				if (translatedToSql.Contains(expr))
					return true;

				// builders may request conversion of unwrapped argument
				var unwrapped = expr.UnwrapConvert();
				if (!ReferenceEquals(unwrapped, expr) && translatedToSql.Contains(unwrapped))
					return true;

				// params/array arguments are translated element-wise
				if (expr is NewArrayExpression { Expressions.Count: > 0 } array)
				{
					foreach (var element in array.Expressions)
					{
						if (!translatedToSql.Contains(element))
							return false;
					}

					return true;
				}

				return false;
			}

			// Extensions may have instance reference. Try to register them as parameterized to disallow caching objects in Expression Tree
			//
			if (expression is MemberExpression { Expression: not null } me)
			{
				Register(me.Expression);
			}
			else if (expression is MethodCallExpression mc)
			{
				if (mc.Object != null)
				{
					Register(mc.Object);
				}

				var dependentParameters = SqlQueryDependentAttributeHelper.GetQueryDependentAttributes(mc.Method);
				for (var index = 0; index < mc.Arguments.Count; index++)
				{
					if (dependentParameters != null && dependentParameters[index] != null)
						continue;

					var arg = mc.Arguments[index];
					Register(arg);
				}
			}
		}

		public Expression FinalizeConstructors(IBuildContext context, Expression inputExpression)
		{
			var optimizerVisitor = new ExpressionTreeOptimizerVisitor();
			var optimized        = optimizerVisitor.Visit(inputExpression);

			using var finalizeVisitor = _finalizeVisitorPool.Allocate();
			var       generator       = new ExpressionGenerator();

			// Runs SqlGenericConstructorExpression deduplication and generating actual initializers
			var expression = finalizeVisitor.Value.Finalize(optimized, context, generator);

			generator.AddExpression(expression);

			var result = generator.Build();
			return result;
		}

		public ContextRefExpression? GetRootContext(Expression? expression, bool isAggregation)
		{
			if (expression == null)
				return null;

			var result = isAggregation
				? _buildVisitor.BuildAggregationRoot(expression)
				: _buildVisitor.BuildAssociationRoot(expression);

			return result as ContextRefExpression;
		}

		public ContextRefExpression? GetRootContext(IBuildContext context, bool isAggregation)
		{
			return GetRootContext(new ContextRefExpression(context.ElementType, context), isAggregation);
		}

		#endregion

		#region PreferServerSide

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		bool PreferServerSide(bool enforceServerSide, Expression expr)
		{
			return expr.Find((builder: this, enforceServerSide), static (ctx, e) => ctx.builder.PreferServerSide(e, ctx.enforceServerSide)) != null;
		}

		internal bool PreferServerSide(Expression expr, bool enforceServerSide)
		{
			if (expr.Type == typeof(Sql.SqlID))
				return true;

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

		#region Build Mapper

		public Expression ToReadExpression(
			ExpressionGenerator expressionGenerator,
			NullabilityContext  nullability,
			Expression          expression)
		{
			Expression? rowCounter = null;

			var simplified = expression.Transform(e =>
			{
				// A widening cast to a nullable type is written by the compiler as a numeric conversion followed by the lift.
				// Read through the numeric conversion first, a NULL column would already be default(T) when it is lifted.
				//
				// The conversion carries no method when the runtime widens the value itself (long, double, float), and the
				// type's own conversion operator when it does not - decimal is the one CLR numeric whose widening is written
				// that way. An operator belonging to some other type is a conversion of its own and is not read through.
				if (e is UnaryExpression
					{
						NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked,
						Method: null,
						Operand: UnaryExpression
						{
							NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked,
							Operand: SqlPlaceholderExpression liftedPlaceholder,
						} numeric,
					} lift
					&& lift.Type.IsNullableType
					&& lift.Type.UnwrapNullableType() == numeric.Type
					&& !liftedPlaceholder.Type.IsNullableOrReferenceType
					&& (numeric.Method == null || numeric.Method.DeclaringType == numeric.Type))
				{
					return liftedPlaceholder.WithType(lift.Type);
				}

				if (e is UnaryExpression
					{
						NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked,
						Method: null,
						Operand: SqlPlaceholderExpression convertPlaceholder,
					} ue
					&& ue.Type != typeof(object) && ue.Type != typeof(Enum))
				{
					return convertPlaceholder.WithType(e.Type);
				}

				return e;
			});

			var toRead = simplified.Transform(e =>
			{
				if (e is SqlPlaceholderExpression placeholder)
				{
					if (placeholder.Sql == null)
						throw new InvalidOperationException();
					if (placeholder.Index == null)
						throw new InvalidOperationException();

					var columnDescriptor = QueryHelper.GetColumnDescriptor(placeholder.Sql);
					var sqlType          = QueryHelper.GetDbDataType(placeholder.Sql, MappingSchema);

					var valueType = sqlType.SystemType;

					var canBeNull = nullability.CanBeNull(placeholder.Sql) || placeholder.Type.IsNullableType;

					if (canBeNull && valueType != placeholder.Type && !valueType.IsNullableOrReferenceType)
					{
						valueType = valueType.AsNullable();
					}

					if (placeholder.Type != valueType && valueType.IsNullableType && placeholder.Type == valueType.UnwrapNullableType())
					{
						// let ConvertFromDataReaderExpression handle default value
						valueType = placeholder.Type;
					}

					var readerExpression = (Expression)new ConvertFromDataReaderExpression(valueType, placeholder.Index.Value,
						columnDescriptor?.ValueConverter, Expression.Property(QueryRunnerParam, QueryRunner.DataContextInfo), DataReaderParam, canBeNull);

					if (placeholder.Type != readerExpression.Type)
					{
						var convertExpression = MappingSchema.GetConvertExpression(readerExpression.Type, placeholder.Type, checkNull: canBeNull, true, ConversionType.FromDatabase);

						if (convertExpression is null)
							throw new InvalidOperationException($"No conversions defined from {readerExpression.Type} to {placeholder.Type}");

						readerExpression = InternalExtensions.ApplyLambdaToExpression(convertExpression, readerExpression);
					}

					if (!canBeNull && readerExpression.Type == typeof(string) && DataContext.SqlProviderFlags.DoesProviderTreatsEmptyStringAsNull)
					{
						readerExpression = Expression.Coalesce(readerExpression, ExpressionInstances.EmptyString);
					}

					return new TransformInfo(readerExpression);
				}

				if (e.NodeType is ExpressionType.Equal or ExpressionType.NotEqual)
				{
					var binary = (BinaryExpression)e;
					if (binary is { Left.IsNullValue: true, Right: SqlPlaceholderExpression placeholderRight })
					{
						return new TransformInfo(new SqlReaderIsNullExpression(placeholderRight, e.NodeType == ExpressionType.NotEqual), false, true);
					}

					if (binary is { Right.IsNullValue: true, Left: SqlPlaceholderExpression placeholderLeft })
					{
						return new TransformInfo(new SqlReaderIsNullExpression(placeholderLeft, e.NodeType == ExpressionType.NotEqual), false, true);
					}
				}

				if (e is SqlReaderIsNullExpression isNullExpression)
				{
					if (isNullExpression.Placeholder.Index == null)
						throw new InvalidOperationException();

					Expression nullCheck = Expression.Call(
						DataReaderParam,
						ReflectionHelper.DataReader.IsDBNull,
						// ReSharper disable once CoVariantArrayConversion
						ExpressionInstances.Int32Array(isNullExpression.Placeholder.Index.Value));

					if (isNullExpression.IsNot)
						nullCheck = Expression.Not(nullCheck);

					return new TransformInfo(nullCheck);
				}

				if (e == RowCounterParam)
				{
					if (rowCounter == null)
					{
						rowCounter = e;
						expressionGenerator.AddVariable(RowCounterParam);
						expressionGenerator.AddExpression(Expression.Assign(RowCounterParam,
							Expression.Property(QueryRunnerParam, QueryRunner.RowsCountInfo)));
					}
				}

				return new TransformInfo(e);
			});

			return toRead;
		}

		public Expression<Func<IQueryRunner,IDataContext,DbDataReader,IQueryExpressions, object?[]?,SqlCommandExecutionContext?,T>> BuildMapper<T>(SelectQuery query, Expression expr)
		{
			var type = typeof(T);

			if (expr.Type != type)
				expr = Expression.Convert(expr, type);

			var expressionGenerator = new ExpressionGenerator();

			// variable accessed dynamically
			_ = expressionGenerator.AssignToVariable(DataReaderParam, "ldr");

			var readExpr = ToReadExpression(expressionGenerator, new NullabilityContext(query), expr);
			expressionGenerator.AddExpression(readExpr);

			var mappingBody = expressionGenerator.Build();

			var mapper = Expression.Lambda<Func<IQueryRunner,IDataContext,DbDataReader,IQueryExpressions,object?[]?,SqlCommandExecutionContext?,T>>(mappingBody,
				QueryRunnerParam,
				ExpressionConstants.DataContextParam,
				DataReaderParam,
				QueryExpressionContainerParam,
				ParametersParam,
				ExecutionContextParam);

			return mapper;
		}

		#endregion
	}
}
