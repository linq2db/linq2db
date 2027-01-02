using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB;
using LinqToDB.Expressions;
using LinqToDB.Extensions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Infrastructure;
using LinqToDB.Internal.Reflection;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq.Builder.Visitors
{
	sealed class ExposeExpressionVisitor : ExpressionVisitorBase, IExpressionEvaluator
	{
		static ObjectPool<IsCompilableVisitor> _isCompilableVisitorPool = new(() => new IsCompilableVisitor(), v => v.Cleanup(), 100);

		IDataContext                      _dataContext         = default!;
		IMemberConverter                  _memberConverter     = default!;
		IConvertContext                   _convertContext      = default!;
		ExpressionTreeOptimizationContext _optimizationContext = default!;
		object?[]?                        _parameterValues;
		bool                              _optimizeConditions;
		bool                              _compactBinary;
		bool                              _isSingleConvert;
		List<int>?                        _materializedArgumentSlots;

		// Where a pivot terminal may stand: its cells need an object to land in, so it must be a member value, a
		// constructor argument or a lambda body, possibly through a conversion.
		Expression?                       _terminalSlot;
		ReadOnlyCollection<Expression>?   _terminalSlots;

		// Conversions to T made for Sql.Property<T>, and user casts over them mapped to the value they convert. Kept by
		// reference: a call behind an expression method or an invoked lambda is only seen as such while it is expanded.
		HashSet<Expression>?               _propertyConversions;
		Dictionary<Expression,Expression>? _propertyCasts;

		public IDataContext  DataContext   => _dataContext;
		public MappingSchema MappingSchema => _dataContext.MappingSchema;

		/// <summary>
		/// Argument-array slots whose values this pass baked into the tree. Expansion can create a
		/// <see cref="SqlQueryDependentAttribute"/> position that did not exist before it ran, so a caller
		/// caching the result cannot know these up front - it has to be told which ones were used.
		/// </summary>
		public int[] MaterializedArgumentSlots => _materializedArgumentSlots is null ? [] : _materializedArgumentSlots.ToArray();

		Stack<ReadOnlyCollection<ParameterExpression>>? _allowedParameters;

		public Expression ExposeExpression(IDataContext dataContext,
			ExpressionTreeOptimizationContext           optimizationContext,
			object?[]?                                  parameterValues,
			Expression                                  expression,
			bool                                        optimizeConditions,
			bool                                        compactBinary,
			bool                                        isSingleConvert)
		{
			_dataContext         = dataContext;
			_optimizationContext = optimizationContext;
			_parameterValues     = parameterValues;
			_optimizeConditions  = optimizeConditions;
			_compactBinary       = compactBinary;
			_isSingleConvert     = isSingleConvert;
			_memberConverter     = ((IInfrastructure<IServiceProvider>)dataContext).Instance.GetRequiredService<IMemberConverter>();
			_convertContext      = new ConvertContext(dataContext.Options);

			return Visit(expression);
		}

		public override void Cleanup()
		{
			_dataContext         = default!;
			_memberConverter     = default!;
			_convertContext      = default!;
			_optimizationContext = default!;
			_optimizeConditions  = default;
			_compactBinary       = false;
			_isSingleConvert     = false;

			_materializedArgumentSlots = null;
			_parameterValues           = null;
			_terminalSlot              = null;
			_terminalSlots             = null;

			_propertyConversions?.Clear();
			_propertyCasts?.Clear();
			_allowedParameters?.Clear();

			base.Cleanup();
		}

#if DEBUG
		[return: NotNullIfNotNull(nameof(node))]
		public override Expression? Visit(Expression? node)
		{
			if (node == null)
				return null;

			return base.Visit(node);
		}
#endif

		protected override Expression VisitMethodCall(MethodCallExpression node)
		{
			var convertedMember = _memberConverter.Convert(node, _convertContext, out var handled);
			if (handled && !ReferenceEquals(node, convertedMember))
			{
				return Visit(convertedMember);
			}

			var l = ConvertExpressionMethodAttribute(node.Object?.Type ?? node.Method.ReflectedType!, node.Method, out var alias);

			if (l != null)
			{
				var converted = ConvertMethod(node, l);
				converted = Visit(converted);
				return AliasCall(converted, alias);
			}

			if (node.Method.IsSqlPropertyMethod)
			{
				return HandleSqlProperty(node);
			}

			// The terminal is reached first, top-down, and consumes its chain; any other pivot call reached here has none.
			if (PivotExpander.IsPivotCall(node))
			{
				if (!PivotExpander.IsTerminal(node))
					throw new LinqToDBException(ErrorHelper.Pivot.Error_PivotNoTerminal);

				if (!_isSingleConvert && !IsTerminalSlot(node))
					throw new LinqToDBException(string.Format(CultureInfo.InvariantCulture, ErrorHelper.Pivot.Error_PivotTerminalNotAMember, node.Method.Name));

				return Visit(PivotExpander.Expand(node, this));
			}

			if (string.Equals(node.Method.Name, "Compile", StringComparison.Ordinal) &&
				typeof(LambdaExpression).IsSameOrParentOf(node.Method.DeclaringType!))
			{
				if (node.Object.EvaluateExpression() is LambdaExpression lambda)
				{
					return Visit(lambda);
				}
			}

			if (string.Equals(node.Method.Name, "Invoke", StringComparison.Ordinal) && node.Object is LambdaExpression invokeLambda)
			{
				return HandleInvoke(node, invokeLambda);
			}

			if (string.Equals(node.Method.Name, nameof(DataExtensions.QueryFromExpression), StringComparison.Ordinal) &&
				node.Method.DeclaringType == typeof(DataExtensions))
			{
				if (node.Arguments[1].EvaluateExpression() is LambdaExpression lambda)
				{
					return Visit(lambda.Body);
				}
			}

			// Each InsertWithOutputQuery call gets its identity here, before the query is built: a call that is not
			// evaluated (a compiled query, a non-evaluable source) would otherwise reach the builder without one.
			if (node.Method.DeclaringType == typeof(LinqExtensions)
				&& string.Equals(node.Method.Name, nameof(LinqExtensions.InsertWithOutputQuery), StringComparison.Ordinal)
				&& LinqExtensions.GetDataModificationIdentity(node) == null)
			{
				return Visit(LinqExtensions.IdentifyDataModificationCall(node, new DataModificationIdentity()));
			}

			if (TryConvertIQueryable(node, out var convertedQuery))
			{
				var save = _compactBinary;
				_compactBinary = true;
				convertedQuery = Visit(convertedQuery);
				_compactBinary = save;

				return convertedQuery;
			}

			var newNode = ConvertMethod(node);
			if (newNode != null)
			{
				return Visit(newNode);
			}

			if (ConvertRawSqlString(node) is { } formattableCall)
			{
				return Visit(formattableCall);
			}

			var dependentParameters = SqlQueryDependentAttributeHelper.GetQueryDependentAttributes(node.Method);

			if (dependentParameters != null)
			{
				node = HandleSqlDependentParameters(node, dependentParameters);
			}

			if (_isSingleConvert)
				return node;

			var newEvaluatedArguments = TryEvaluateArguments(node);

			if (newEvaluatedArguments != null)
			{
				return Visit(node.Update(node.Object, newEvaluatedArguments));
			}

			var result = base.VisitMethodCall(node);

			// The boxed member is a null reference for a NULL: Sql.Property<object>(x, "Rank").ToString() would throw.
			if (result is MethodCallExpression { Object: { Type.IsValueType: false } instance } call
				&& TryGetPropertyMember(instance, out var member, out _))
			{
				return call.Update(member, call.Arguments);
			}

			return result;

			MethodCallExpression HandleSqlDependentParameters(MethodCallExpression node, IList<SqlQueryDependentAttribute?> dependentParameters)
			{
				var           arguments    = node.Arguments;
				Expression[]? newArguments = null;

				for (var i = 0; i < arguments.Count; i++)
				{
					var attr = dependentParameters[i];
					if (attr != null)
					{
						var argument = arguments[i];
						if (argument.NodeType != ExpressionType.Constant)
						{
							var newArgument = attr is SqlQueryDependentFormatAttribute
								? PrepareFormattableString(argument)
								: attr.PrepareForCache(argument, this);

							// A dependent argument taken from a compiled query's own arguments cannot be
							// evaluated while ps is a free parameter, so it would reach the SQL as a parameter
							// and never take part in the query's identity. Its value is that identity, so
							// materialise it here; CompiledTable carries the same values in its cache key.
							// Resolved against newArgument rather than argument: PrepareForCache rebuilds a
							// params array when any element folds, and leaves the ps-reading elements in place.
							if (_parameterValues != null && attr is not SqlQueryDependentFormatAttribute)
							{
								var resolved = ResolveCompiledQueryArguments(newArgument);

								if (!ReferenceEquals(resolved, newArgument) && IsCompilable(resolved))
								{
									RecordMaterializedArgumentSlots(newArgument);

									newArgument = Expression.Constant(EvaluateExpression(resolved), argument.Type);
								}
							}

							if (newArgument.Type != argument.Type)
								newArgument = Expression.Convert(newArgument, argument.Type);

							if (!ReferenceEquals(newArgument, argument))
							{
								newArguments ??= arguments.ToArray();
								newArguments[i] = newArgument;
							}
						}
					}
				}

				if (newArguments != null)
				{
					node = node.Update(node.Object, newArguments);
				}

				return node;
			}

			// FromSql(sql, parameters) and Sql.Expr(sql, parameters) are their FormattableString overloads over
			// FormattableStringFactory.Create(sql.Format, parameters), so both overloads reach the cache in one shape.
			MethodCallExpression? ConvertRawSqlString(MethodCallExpression node)
			{
				if (!node.Method.IsGenericMethod)
					return null;

				var definition = node.Method.GetGenericMethodDefinition();

				MethodInfo formattableMethod;

				if (definition == Methods.LinqToDB.FromSqlRaw)
					formattableMethod = Methods.LinqToDB.FromSqlFormattable;
				else if (definition == Methods.LinqToDB.SqlExt.ExprRaw)
					formattableMethod = Methods.LinqToDB.SqlExt.ExprFormattable;
				else
					return null;

				// sql and parameters are the last two arguments of both methods
				var sql       = node.Arguments[^2];
				var arguments = node.Arguments.Take(node.Arguments.Count - 2).ToList();

				// a format read from a compiled query's arguments is resolved later, with the FormattableString's format
				arguments.Add(IsCompilable(sql)
					? FormattableStringHelper.CreateExpression(((RawSqlString)EvaluateExpression(sql)!).Format, node.Arguments[^1])
					: FormattableStringHelper.CreateExpression(Expression.Property(sql, nameof(RawSqlString.Format)), node.Arguments[^1]));

				return Expression.Call(formattableMethod.MakeGenericMethod(node.Method.GetGenericArguments()), arguments);
			}

			// Only the format shapes the SQL, so only the format is evaluated; the arguments stay
			// expressions and become parameters as they would in the outer query.
			Expression PrepareFormattableString(Expression argument)
			{
				if (FormattableStringHelper.TrySplit(argument, out var format, out var arguments))
				{
					if (format.NodeType == ExpressionType.Constant)
						return argument;

					var resolvedFormat = ResolveCompiledQueryArguments(format);

					if (!IsCompilable(resolvedFormat))
						return argument;

					if (!ReferenceEquals(resolvedFormat, format))
						RecordMaterializedArgumentSlots(format);

					return FormattableStringHelper.CreateExpression((string)EvaluateExpression(resolvedFormat)!, arguments);
				}

				var resolvedArgument = ResolveCompiledQueryArguments(argument);

				if (IsCompilable(resolvedArgument) && EvaluateExpression(resolvedArgument) is FormattableString formattable)
				{
					// Outside a compiled query expose runs per execution, so the values can be baked.
					if (_parameterValues == null)
						return FormattableStringHelper.CreateExpression(formattable);

					if (!ReferenceEquals(resolvedArgument, argument))
						RecordMaterializedArgumentSlots(argument);

					// A compiled query reuses this build for any Equals-equal argument values (1.0m and 1.00m, one
					// instant at two offsets) and for every value of a captured array it does not key on, so the
					// values are read from the argument expression rather than baked.
					var source = FormattableStringHelper.GetArgumentsExpression(argument, out var fromArray);

					// A null argument has no type to read it as. It is read, and fails to translate as on master, only from
					// a closure-captured array, which master read per call. A keyed source bakes it, and so does a captured
					// FormattableString, which master baked whole. A source that also reads a captured value (args ?? captured)
					// is not keyed on that value.
					var keyed = !ReferenceEquals(ResolveCompiledQueryArguments(source), source)
						&& source.Find(static e => e is MemberExpression { Expression: null or ConstantExpression }) == null;

					return FormattableStringHelper.CreateExpression(formattable, source, readNulls: fromArray && !keyed);
				}

				return argument;
			}

			Expression HandleSqlProperty(MethodCallExpression node)
			{
				// transform Sql.Property into member access
				if (node.Arguments[1].Type != typeof(string))
					throw new ArgumentException("Only strings are allowed for member name in Sql.Property expressions.");

				var entity               = Visit(node.Arguments[0].UnwrapConvertToObject());

				// The entity can be another Sql.Property<T>: its columns are looked up on the member's type, not on T.
				if (TryGetPropertyMember(entity, out var entityMember, out _))
					entity = entityMember;

				var memberNameExpression = Visit(node.Arguments[1]);
				var memberName           = memberNameExpression.EvaluateExpression<string>();
				if (memberName == null)
					throw new InvalidOperationException(
						$"Could not retrieve member name from expression '{memberNameExpression}'");

				var entityDescriptor = MappingSchema.GetEntityDescriptor(entity.Type, DataContext.Options.ConnectionOptions.OnEntityDescriptorCreated);

				var memberInfo = entityDescriptor[memberName]?.MemberInfo;
				if (memberInfo == null)
				{
					foreach (var a in entityDescriptor.Associations)
					{
						if (string.Equals(a.MemberInfo.Name, memberName, StringComparison.Ordinal))
						{
							if (memberInfo != null)
								throw new InvalidOperationException("Sequence contains more than one element");
							memberInfo = a.MemberInfo;
						}
					}
				}

				if (memberInfo == null)
					memberInfo = MemberHelper.GetMemberInfo(node);

				var memberAccess = Expression.MakeMemberAccess(entity, memberInfo);

				// T may differ from the member's type: decimal? or object over a decimal member. A reference T the member
				// can't be boxed to keeps the plain access: Sql.Property<TEntity>(x, "Id").Equals(id) over an int member.
				if (memberAccess.Type != node.Type
					&& (node.Type.IsValueType || (memberAccess.Type.IsValueType && node.Type.IsAssignableFrom(memberAccess.Type))))
				{
					var conversion = Expression.Convert(memberAccess, node.Type);

					(_propertyConversions ??= []).Add(conversion);

					return conversion;
				}

				return memberAccess;
			}

			Expression HandleInvoke(MethodCallExpression node, LambdaExpression invokeLambda)
			{
				var body = invokeLambda.Body;

				if (node.Arguments.Count == 1)
					body = body.Replace(invokeLambda.Parameters[0], node.Arguments[0]);
				else if (node.Arguments.Count > 1)
				{
					var dict = invokeLambda.Parameters.Select((p, i) => (p, i)).ToDictionary(p => (Expression)p.p, p => node.Arguments[p.i]);
					body = body.Replace(dict);
				}

				return Visit(body);
			}

			Expression[]? TryEvaluateArguments(MethodCallExpression node)
			{
				Expression[]? evaluatedArgs = null;

				for (var i = 0; i < node.Arguments.Count; i++)
				{
					var argument = node.Arguments[i];

					if (argument.NodeType != ExpressionType.Quote && typeof(Expression<>).IsSameOrParentOf(argument.Type))
					{
						if (IsCompilable(argument))
						{
							var evaluated = EvaluateExpression(argument);
							if (evaluated is Expression evaluatedExpr)
							{
								evaluatedArgs ??= node.Arguments.ToArray();
								evaluatedArgs[i] = evaluatedExpr;
							}
						}
					}
				}

				return evaluatedArgs;
			}
		}

		Expression? ConvertMethod(MethodCallExpression pi)
		{
			LambdaExpression? lambda = null;

			if (!pi.Method.IsStatic && pi.Object != null && pi.Object.Type != pi.Method.DeclaringType)
			{
				var concreteTypeMemberInfo = pi.Object.Type.GetMemberEx(pi.Method);
				if (concreteTypeMemberInfo != null)
					lambda = LinqToDB.Linq.Expressions.ConvertMember(MappingSchema, pi.Object.Type, concreteTypeMemberInfo);
			}

			lambda ??= LinqToDB.Linq.Expressions.ConvertMember(MappingSchema, pi.Object?.Type, pi.Method);

			Expression? result = null;

			if (lambda != null)
				result = ConvertMethod(pi, lambda);

			return result;
		}

		Expression? ConvertBinary(BinaryExpression node)
		{
			var l = LinqToDB.Linq.Expressions.ConvertBinary(MappingSchema, node);
			if (l != null)
			{
				var body = l.Body.Unwrap();
				var expr = body.Transform((l, node), static (context, wpi) =>
				{
					if (wpi.NodeType == ExpressionType.Parameter)
					{
						if (context.l.Parameters[0] == wpi)
							return context.node.Left;
						if (context.l.Parameters[1] == wpi)
							return context.node.Right;
					}

					return wpi;
				});

				if (expr.Type != node.Type)
					expr = new ChangeTypeExpression(expr, node.Type);

				return expr;
			}

			return null;
		}

		internal void RecordMaterializedArgumentSlots(Expression materialized)
		{
			materialized.Visit(this, static (visitor, e) =>
			{
				if (e is BinaryExpression { NodeType: ExpressionType.ArrayIndex } arrayIndex
					&& arrayIndex.Left == ExpressionBuilder.ParametersParam
					&& arrayIndex.Right is ConstantExpression { Value: int idx })
				{
					visitor._materializedArgumentSlots ??= new List<int>();

					if (!visitor._materializedArgumentSlots.Contains(idx))
						visitor._materializedArgumentSlots.Add(idx);
				}
			});
		}

		// Substitutes the compiled query's argument array with its values, so an expression reading them can be
		// evaluated. Returns the expression unchanged when it reads nothing from the array.
		internal Expression ResolveCompiledQueryArguments(Expression expression)
		{
			if (_parameterValues == null)
				return expression;

			return expression.Transform(_parameterValues, static (values, e) =>
				e == ExpressionBuilder.ParametersParam ? Expression.Constant(values, e.Type) : e)!;
		}

		// Recognises the shape CompileQuery leaves for a compiled query's own parameters - Convert(ps[i], T) -
		// and resolves it only when that slot actually holds the data context.
		IDataContext? GetCompiledQueryRootContext(Expression expression)
		{
			if (_parameterValues == null)
				return null;

			var expr = expression;

			if (expr is UnaryExpression { NodeType: ExpressionType.Convert } convert)
				expr = convert.Operand;

			if (expr is BinaryExpression { NodeType: ExpressionType.ArrayIndex } arrayIndex
				&& arrayIndex.Left == ExpressionBuilder.ParametersParam
				&& arrayIndex.Right is ConstantExpression { Value: int idx }
				&& idx >= 0 && idx < _parameterValues.Length)
			{
				return _parameterValues[idx] as IDataContext;
			}

			return null;
		}

		internal object? EvaluateExpression(Expression? expression)
		{
			if (expression == null)
				return null;

			// Shortcut for constants
			if (expression.NodeType == ExpressionType.Constant)
				return ((ConstantExpression)expression).Value;

			var expr = expression.Transform(e =>
			{
				if (e is SqlQueryRootExpression root)
				{
					if (((IConfigurationID)root.MappingSchema).ConfigurationID ==
					    ((IConfigurationID)DataContext.MappingSchema).ConfigurationID)
					{
						return Expression.Constant(DataContext, e.Type);
					}
				}
				else if (e.NodeType == ExpressionType.Parameter)
				{
					if (e == ExpressionConstants.DataContextParam)
					{
						return Expression.Constant(DataContext, e.Type);
					}

					if (e == ExpressionBuilder.ParametersParam && _parameterValues != null)
					{
						return Expression.Constant(_parameterValues, e.Type);
					}
				}

				return e;
			});

			return expr.EvaluateExpression();
		}

		bool TryConvertIQueryable(Expression node, out Expression converted)
		{
			if (typeof(IQueryable).IsSameOrParentOf(node.Type) && !typeof(Sql.IQueryableContainer).IsSameOrParentOf(node.Type))
			{
				if (node is MethodCallExpression mc)
				{
					var attr = mc.Method.GetTableFunctionAttribute(MappingSchema);
					if (attr != null)
					{
						converted = mc;
						return false;
					}

					// Methods marked [EagerEvaluation] (client-side sugar overloads) are always
					// evaluated during expose, regardless of argument shape — this desugars
					// call patterns like AsCte(Action<ICteBuilder>) even when wrapped inside
					// a SelectMany lambda. A non-compilable call would silently fall through
					// to the [IsQueryableAttribute]-driven path below (or get dropped entirely),
					// losing the configuration the user passed in the builder lambda — fail fast
					// instead so the caller knows their captures are not client-evaluable.
					if (mc.Method.HasAttribute<EagerEvaluationAttribute>(inherit: false))
					{
						if (!IsCompilable(mc))
							throw new LinqToDBException(
								$"Method '{mc.Method.DeclaringType?.Name}.{mc.Method.Name}' requires client-side evaluation "
								+ "but its arguments are not compilable. Ensure the arguments (including any captured variables) "
								+ "can be evaluated on the client.");

						converted = ConvertIQueryable(node);
						return !ExpressionEqualityComparer.Instance.Equals(converted, node);
					}

					if (mc.IsQueryable)
					{
						// Only the root argument is resolved out of the argument array; the remaining ones keep
						// their ps[i] parameters, so no call's parameter values are baked into the cached tree.
						if (GetCompiledQueryRootContext(mc.Arguments[0]) is { } rootContext)
						{
							var rootArgs = mc.Arguments.ToArray();

							rootArgs[0] = SqlQueryRootExpression.Create(rootContext, mc.Arguments[0].Type);
							converted   = mc.Update(mc.Object, rootArgs);

							return true;
						}

						if (mc.Arguments[0] is MemberExpression or ConstantExpression)
						{
							if (IsCompilable(mc))
							{
								var evaluated = EvaluateExpression(mc.Arguments[0]);
								if (evaluated != null)
								{
									var evaluatedType = evaluated.GetType();
									if (!typeof(CteTable<>).IsSameOrParentOf(evaluatedType))
									{
										if (evaluated is IDataContext dc)
										{
											var args = mc.Arguments.ToArray();
											args[0]   = SqlQueryRootExpression.Create(dc, evaluatedType);
											mc        = mc.Update(mc.Object, args);
											converted = mc;
											return true;
										}

										converted = ConvertIQueryable(node);
										return !ExpressionEqualityComparer.Instance.Equals(converted, node);
									}
								}
							}
						}

						// A user method carrying the IsQueryable marker reaches here: the branches above did not
						// apply, and the builder has no builder for it either, so on the compiled path it still
						// needs the expansion below. Everything else exits as before.
						if (mc.IsBuiltInQueryable || _parameterValues == null)
						{
							converted = mc;
							return false;
						}
					}
				}

				if (IsCompilable(node))
				{
					converted = ConvertIQueryable(node);

					return !ExpressionEqualityComparer.Instance.Equals(converted, node);
				}

				// A method the builder does not know, held non-evaluable by the compiled query's argument array.
				// Expanding it over that source leaves those reads in the tree. Confined to the compiled path:
				// an ordinary query reaches the same shapes through association and ExpressionMethod expansion,
				// where the call is left in the tree for the builder to report as it is on master.
				// A method whose body reconstructs its own call - every As<Provider>() entry point does - expands
				// to a node equal to this one, and accepting it would re-enter Visit on the same shape forever.
				if (_parameterValues != null && node is MethodCallExpression call && !call.IsBuiltInQueryable
					&& ExpandOverSource(call) is { } expanded
					&& !ExpressionEqualityComparer.Instance.Equals(expanded, node))
				{
					converted = expanded;

					return true;
				}
			}

			converted = node;
			return false;
		}

		// Expands a call by invoking it over a query built on its own source expression as-is. The source is never
		// evaluated, so whatever it references - a compiled query's argument array, for one - survives into the
		// returned tree. Same shape AssociationHelper and TableBuilder use to apply user filter functions.
		Expression? ExpandOverSource(MethodCallExpression call)
		{
			if (!call.Method.IsStatic || call.Arguments.Count == 0)
				return null;

			var source      = call.Arguments[0];
			var elementType = typeof(IQueryable<>).GetGenericType(source.Type)?.GetGenericArguments()[0];

			if (elementType == null)
				return null;

			var args = call.Arguments.ToArray();

			for (var i = 1; i < args.Length; i++)
			{
				// A quote is left as it is: it evaluates to its own operand, so whatever the lambda closes over -
				// the argument array included - stays inside it instead of being folded to a value.
				if (args[i] is UnaryExpression { NodeType: ExpressionType.Quote })
					continue;

				// Anything else is folded to a value by the invocation below and baked into the cached tree,
				// where nothing reads it again - so only an already-literal argument can take part.
				if (args[i] is not ConstantExpression)
					return null;
			}

			var expandedSource = ExpressionQueryImpl.CreateQuery(elementType, DataContext, source);

			// ExpressionQueryImpl<T> is only an IQueryable<T>, so a source declared narrower cannot hold one.
			// ITable<T> is the common case and Table<T> satisfies it; anything narrower still declines, which
			// leaves the call in the tree for the builder to report instead of letting Expression.Constant throw.
			if (!source.Type.IsInstanceOfType(expandedSource))
			{
				var tableType = typeof(Table<>).MakeGenericType(elementType);

				if (!source.Type.IsAssignableFrom(tableType))
					return null;

				expandedSource = ActivatorExt.CreateInstance<IQueryable>(tableType, DataContext, source);
			}

			args[0] = Expression.Constant(expandedSource, source.Type);

			// Evaluated without the visitor's ps substitution: that one rewrites the array parameter inside the
			// quote too, which would bind the expansion to the invocation that first built the cached query.
			return call.Update(call.Object, args).EvaluateExpression() is IQueryable expanded ? expanded.Expression : null;
		}

		Expression ConvertIQueryable(Expression expression)
		{
			if (expression.NodeType is ExpressionType.Call)
			{
				var mc = (MethodCallExpression)expression;
				if (mc.Method.DeclaringType != null && MappingSchema.HasAttribute<Sql.QueryExtensionAttribute>(mc.Method.DeclaringType, mc.Method))
					return mc;
			}

			if (expression.NodeType is ExpressionType.MemberAccess or ExpressionType.Call)
			{
				return EvaluateExpression(expression) switch
				{
					IQueryable newQuery => newQuery.Expression,
					_ => expression,
				};
			}

			throw new InvalidOperationException();
		}

		protected override Expression VisitConditional(ConditionalExpression node)
		{
			if (_optimizeConditions)
			{
				// Evaluate Test first and short-circuit to the chosen branch when it resolves
				// to a literal bool. This preserves C# ?: short-circuit semantics through expose:
				// the un-taken branch never gets visited, so closure-only subexpressions like
				// `null!.Length > 50` (which would NRE under eager evaluation) are skipped.
				var test = Visit(node.Test);

				if (IsCompilable(test))
				{
					if (EvaluateExpression(test) is bool testValue)
					{
						var branch = testValue ? node.IfTrue : node.IfFalse;

						if (!IsTerminalSlot(node))
							return Visit(branch);

						// The chosen branch stands where the conditional stood.
						var saveSlot  = _terminalSlot;
						_terminalSlot = branch;

						var newNode = Visit(branch);

						_terminalSlot = saveSlot;

						return newNode;
					}
				}

				if (IsCompilable(node))
				{
					return node.Update(test, node.IfTrue, node.IfFalse);
				}

				var ifTrue  = Visit(node.IfTrue);
				var ifFalse = Visit(node.IfFalse);

				return node.Update(test, ifTrue, ifFalse);
			}

			return base.VisitConditional(node);
		}

		protected override Expression VisitMember(MemberExpression node)
		{
			var convertedMember = _memberConverter.Convert(node, _convertContext, out var handled);
			if (handled && !ReferenceEquals(node, convertedMember))
			{
				return Visit(convertedMember);
			}

			if (!IsCompilable(node))
			{
				var l = ConvertExpressionMethodAttribute(node.Expression?.Type ?? node.Member.ReflectedType!,
					node.Member, out var alias);

				if (l != null)
				{
					var converted = ConvertMemberExpression(node, MappingSchema, node.Expression!, l);
					converted = Visit(converted);
					return AliasCall(converted, alias);
				}
			}

			if (node.Expression != null)
			{
				if (typeof(IQueryable).IsSameOrParentOf(node.Type) && typeof(IDataContext).IsSameOrParentOf(node.Expression.Type))
				{
					// Handling case when CompiledQuery replaced DataContext with ParameterValues access.

					var unwrapped = node.Expression.UnwrapConvert();
					if (unwrapped.NodeType == ExpressionType.ArrayIndex)
					{
						var arrayIndex = (BinaryExpression)unwrapped;
						if (arrayIndex.Left == ExpressionBuilder.ParametersParam && _parameterValues != null)
						{
							var evaluated = EvaluateExpression(node);
							if (evaluated is IQueryable query)
								return Visit(query.Expression);
						}
					}
					else
					{
						if (node.Expression.UnwrapConvert() is SqlQueryRootExpression)
						{
							var evaluated = EvaluateExpression(node);
							if (evaluated is IQueryable query)
								return Visit(query.Expression);
						}
					}
				}
			}

			// Replace Count with Count()
			//
			if (string.Equals(node.Member.Name, "Count", StringComparison.Ordinal))
			{
				var isList = typeof(System.Collections.ICollection).IsAssignableFrom(node.Member.DeclaringType);

				if (!isList)
				{
					isList =
						node.Member.DeclaringType!.IsGenericType &&
						node.Member.DeclaringType.GetGenericTypeDefinition() == typeof(ICollection<>);
				}

				if (!isList)
				{
					isList = node.Member.DeclaringType!.GetInterfaces()
						.Any(static t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(ICollection<>));
				}

				if (isList)
				{
					var mi = ExpressionBuilder.EnumerableMethods["Count"]
						.First(static m => m.GetParameters().Length == 1)
						.MakeGenericMethod(node.Expression!.Type.GetItemType()!);

					return Visit(Expression.Call(null, mi, node.Expression));
				}
			}

			if (TryConvertIQueryable(node, out var convertedQuery))
			{
				var save = _compactBinary;
				_compactBinary = true;
				convertedQuery = Visit(convertedQuery);
				_compactBinary = save;

				return convertedQuery;
			}

			var memberMapping = ConvertMemberAccess(node);
			if (memberMapping != null)
				return Visit(memberMapping);

			if (typeof(IDataContext).IsSameOrParentOf(node.Type))
			{
				if (_dataContext.GetType().IsSameOrParentOf(node.Type) || node.Type.IsSameOrParentOf(_dataContext.GetType()))
				{
					var dc = EvaluateExpression(node) as IDataContext;
					if ((dc?.MappingSchema as IConfigurationID)?.ConfigurationID ==
					    ((IConfigurationID)_dataContext.MappingSchema).ConfigurationID)
					{
						return new SqlQueryRootExpression(MappingSchema, node.Type);
					}
				}
			}

			return base.VisitMember(node);
		}

		bool IsCompilable(Expression expression)
		{
			using var visitor = _isCompilableVisitorPool.Allocate();
			return visitor.Value.CanBeEvaluatedOnClient(expression, _optimizationContext);
		}

		interface IConvertHelper
		{
			Expression ConvertNull(MemberExpression expression);
		}

		sealed class ConvertHelper<T> : IConvertHelper
			where T : struct
		{
			public Expression ConvertNull(MemberExpression expression)
			{
				return Expression.Call(
					null,
					MemberHelper.MethodOf<T?>(p => Sql.ToNotNull(p)),
					expression.Expression!);
			}
		}

		Expression? ConvertMemberAccess(MemberExpression node)
		{
			var l = LinqToDB.Linq.Expressions.ConvertMember(MappingSchema, node.Expression?.Type, node.Member);

			if (l != null)
			{
				var body = l.Body.Unwrap();
				var expr = body.Transform(node, static (ma, wpi) => wpi.NodeType == ExpressionType.Parameter ? ma.Expression! : wpi);

				if (expr.Type != node.Type)
				{
					//expr = new ChangeTypeExpression(expr, e.Type);
					expr = Expression.Convert(expr, node.Type);
				}

				return expr;
			}

			return null;
		}

		protected override Expression VisitInvocation(InvocationExpression node)
		{
			if (node.Expression.NodeType == ExpressionType.Call)
			{
				var mc = (MethodCallExpression)node.Expression;
				if (string.Equals(mc.Method.Name, "Compile", StringComparison.Ordinal) &&
				    typeof(LambdaExpression).IsSameOrParentOf(mc.Method.DeclaringType!))
				{
					if (mc.Object.EvaluateExpression() is LambdaExpression lambda)
					{
						var newBody = lambda.GetBody(node.Arguments);
						return Visit(newBody);
					}
				}
			}
			else if (node.Expression.NodeType == ExpressionType.Lambda)
			{
				var newBody = ((LambdaExpression)node.Expression).GetBody(node.Arguments);
				return Visit(newBody);
			}

			return base.VisitInvocation(node);
		}

		protected override Expression VisitLambda<T>(Expression<T> node)
		{
			_allowedParameters ??= new();

			_allowedParameters.Push(node.Parameters);

			var saveSlot  = _terminalSlot;
			_terminalSlot = node.Body;

			var newNode = base.VisitLambda(node);

			_terminalSlot = saveSlot;

			_allowedParameters.Pop();

			return newNode;
		}

		protected override MemberAssignment VisitMemberAssignment(MemberAssignment node)
		{
			var saveSlot  = _terminalSlot;
			_terminalSlot = node.Expression;

			var newNode = base.VisitMemberAssignment(node);

			_terminalSlot = saveSlot;

			return newNode;
		}

		bool IsTerminalSlot(Expression node)
			=> ReferenceEquals(node, _terminalSlot) || _terminalSlots?.Contains(node) == true;

		protected override Expression VisitConstant(ConstantExpression node)
		{
			return node.Value switch
			{
				IQueryable queryable when !ExpressionEqualityComparer.Instance.Equals(queryable.Expression, node) =>
					Visit(queryable.Expression),

				Sql.IQueryableContainer queryableContainer =>
					Visit(queryableContainer.Query.Expression),

				//Sql.ISqlExtension =>
				//	Expression.Constant(null, node.Type),

				_ => base.VisitConstant(node),
			};
		}

		/// <summary>
		/// Rebuilds a visited cast over <c>Sql.Property&lt;T&gt;</c>. Over a reference <c>T</c> it applies to the member:
		/// <c>(int)Sql.Property&lt;object&gt;(x, "Usd")</c> would otherwise unbox a decimal as an int. A value <c>T</c> is a
		/// conversion the query asked for and stays, nullable over a nullable member:
		/// <c>(int?)Sql.Property&lt;int&gt;(x, "Rank")</c> would otherwise read a NULL as 0.
		/// </summary>
		Expression CastPropertyMember(Expression visited)
		{
			if (visited is not UnaryExpression
				{
					NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked or ExpressionType.TypeAs,
				} cast)
			{
				return visited;
			}

			if (TryGetPropertyMember(cast.Operand, out var member, out var propertyType))
			{
				var value = member;

				if (propertyType.IsValueType)
				{
					var valueType = Nullable.GetUnderlyingType(member.Type) != null && Nullable.GetUnderlyingType(propertyType) == null
						? typeof(Nullable<>).MakeGenericType(propertyType)
						: propertyType;

					if (valueType != member.Type)
						value = Expression.Convert(member, valueType);
				}

				// (int)Sql.Property<TEnum>(x, "Kind") == 2 is how the compiler compares enums. Over a nullable value the cast is
				// no longer recognized as that, and the constant loses its [MapValue].
				var acceptsNull = !cast.Type.IsValueType || Nullable.GetUnderlyingType(cast.Type) != null;
				var result      = cast.Method == null && (acceptsNull || !propertyType.IsValueType) ? cast.Update(value) : cast;

				(_propertyCasts ??= new())[result] = value;

				return result;
			}

			// The compiler splits a widening cast to a nullable type in two: (long?)(long)Sql.Property<int>(x, "Rank"). The pair
			// is applied to the nullable value at once, so a NULL stays NULL.
			if (_propertyCasts?.TryGetValue(cast.Operand, out var source) == true
				&& Nullable.GetUnderlyingType(cast.Type) == cast.Operand.Type
				&& Nullable.GetUnderlyingType(source.Type) != null)
			{
				return Expression.Convert(source, cast.Type);
			}

			return visited;
		}

		/// <summary>
		/// Returns the member read by a conversion <c>HandleSqlProperty</c> made, with the <c>Sql.Alias</c> an expression
		/// method wraps its expansion in kept around the member.
		/// </summary>
		bool TryGetPropertyMember(Expression expression, [NotNullWhen(true)] out Expression? member, [NotNullWhen(true)] out Type? propertyType)
		{
			if (expression is UnaryExpression conversion && _propertyConversions?.Contains(conversion) == true)
			{
				member       = conversion.Operand;
				propertyType = conversion.Type;
				return true;
			}

			// One Sql.Alias per expression method the call was expanded through.
			if (expression is MethodCallExpression { Arguments: [var aliased, var alias] } call
				&& call.IsSameGenericMethod(Methods.LinqToDB.SqlExt.Alias)
				&& TryGetPropertyMember(aliased, out var inner, out propertyType))
			{
				member = Expression.Call(Methods.LinqToDB.SqlExt.Alias.MakeGenericMethod(inner.Type), inner, alias);
				return true;
			}

			member       = null;
			propertyType = null;
			return false;
		}

		protected override Expression VisitUnary(UnaryExpression node)
		{
			if (node.Method != null)
			{
				var convertedMember = _memberConverter.Convert(node, _convertContext, out var handled);
				if (handled && !ReferenceEquals(node, convertedMember))
				{
					return Visit(convertedMember);
				}

				var l = ConvertExpressionMethodAttribute(node.Method.ReflectedType!, node.Method, out var alias);

				if (l != null)
				{
					var converted = ConvertUnary(node, l);
					converted = Visit(converted);
					return AliasCall(converted, alias);
				}
			}

			if (node.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked or ExpressionType.TypeAs && IsTerminalSlot(node))
			{
				var saveSlot  = _terminalSlot;
				_terminalSlot = node.Operand;

				var newNode = base.VisitUnary(node);

				_terminalSlot = saveSlot;

				return CastPropertyMember(newNode);
			}

			switch (node.NodeType)
			{
				case ExpressionType.ArrayLength:
				{
					var ll = LinqToDB.Linq.Expressions.ConvertMember(MappingSchema, node.Operand?.Type, node.Operand!.Type.GetProperty(nameof(Array.Length))!);
					if (ll != null)
					{
						var exposed = ConvertMemberExpression(node, MappingSchema, node.Operand!, ll);
				
						return Visit(exposed);
					}
				
					break;
				}
			}

			return CastPropertyMember(base.VisitUnary(node));
		}

		protected override Expression VisitBinary(BinaryExpression node)
		{
			// An assignment target must stay writeable, so VisitIndex's getter rewrite cannot apply to it
			// (the dynamic-column setter built in EntityDescriptor assigns through the storage indexer).
			if (node.NodeType == ExpressionType.Assign && node.Left is IndexExpression index)
				return node.Update(base.VisitIndex(index), node.Conversion, Visit(node.Right));

			if (node.Method != null)
			{
				var convertedMember = _memberConverter.Convert(node, _convertContext, out var handled);
				if (handled && !ReferenceEquals(node, convertedMember))
				{
					return Visit(convertedMember);
				}

				var l = ConvertExpressionMethodAttribute(node.Method.ReflectedType!, node.Method, out var alias);

				if (l != null)
				{
					var converted = ConvertBinary(node, l);
					converted = Visit(converted);
					return AliasCall(converted, alias);
				}
			}

			switch (node.NodeType)
			{
				//This is to handle VB's weird expression generation when dealing with nullable properties.
				case ExpressionType.Coalesce:
				{
					if (node.Left is BinaryExpression equalityLeft && node.Right is ConstantExpression constantRight)
						if (equalityLeft.Type.IsNullableType)
							if (equalityLeft.NodeType == ExpressionType.Equal && equalityLeft.Left.Type == equalityLeft.Right.Type)
								if (constantRight.Value is false)
								{
									var result = Visit(equalityLeft);
									if (result.Type != node.Type)
										result = Expression.Convert(result, node.Type);
									return result;
								}

					break;
				}
			}

			var convertedBinary = ConvertBinary(node);
			if (convertedBinary != null)
			{
				return Visit(convertedBinary);
			}

			if (_compactBinary)
			{
				var compacted = BinaryExpressionAggregatorVisitor.Instance.Visit(node);
				if (!ReferenceEquals(compacted, node))
				{
					node = (BinaryExpression)compacted;
				}
			}

			var save = _compactBinary;
			_compactBinary = false;

			var newNode = base.VisitBinary(node);

			_compactBinary = save;

			return newNode;
		}

		// The compiler never emits IndexExpression, so it is rewritten into the compiler's shape for the same source
		// (ArrayIndex, Array.Get or the indexer getter call). It survives only as an Assign target (VisitBinary) and in
		// branches expose leaves unvisited (#6138), which is what PathVisitor's and EqualsToVisitor's Index arms are for.
		protected override Expression VisitIndex(IndexExpression node)
		{
			if (node.Indexer == null)
			{
				if (node.Arguments.Count == 1)
					return Visit(Expression.ArrayIndex(node.Object!, node.Arguments[0]));

				return Visit(Expression.ArrayIndex(node.Object!, node.Arguments));
			}

			var getter = node.Indexer.GetGetMethod(true);
			if (getter != null)
				return Visit(Expression.Call(node.Object, getter, node.Arguments));

			return base.VisitIndex(node);
		}

		protected override Expression VisitNew(NewExpression node)
		{
			var newNode = ConvertNew(node);
			if (newNode != null)
				return Visit(newNode);

			var saveSlots  = _terminalSlots;
			_terminalSlots = node.Arguments;

			var result = base.VisitNew(node);

			_terminalSlots = saveSlots;

			return result;
		}

		Expression? ConvertNew(NewExpression pi)
		{
			if (pi.Constructor == null)
				return null;

			var lambda = LinqToDB.Linq.Expressions.ConvertMember(MappingSchema, pi.Type, pi.Constructor);

			if (lambda != null)
			{
				var ef    = lambda.Body.Unwrap();
				var parms = new Dictionary<string,int>(lambda.Parameters.Count, StringComparer.Ordinal);
				var pn    = 0;

				foreach (var p in lambda.Parameters)
					parms.Add(p.Name!, pn++);

				return ef.Transform((pi, parms), static (context, wpi) =>
				{
					if (wpi.NodeType == ExpressionType.Parameter)
					{
						var pe = (ParameterExpression)wpi;
						var n  = context.parms[pe.Name!];
						return context.pi.Arguments[n];
					}

					return wpi;
				});
			}

			return null;
		}

		#region Helper methods

		sealed class IsCompilableVisitor : CanBeEvaluatedOnClientCheckVisitorBase
		{
			public bool CanBeEvaluatedOnClient(Expression expression, ExpressionTreeOptimizationContext optimizationContext)
			{
				Cleanup();

				OptimizationContext = optimizationContext;

				_ = Visit(expression);

				return CanBeEvaluated;
			}

			protected override Expression VisitParameter(ParameterExpression node)
			{
				if (node == ExpressionBuilder.ParametersParam)
				{
					CanBeEvaluated = false;
					return node;
				}

				return base.VisitParameter(node);
			}
		}

		static Expression AliasCall(Expression expression, string? alias)
		{
			if (string.IsNullOrEmpty(alias))
				return expression;

			return Expression.Call(Methods.LinqToDB.SqlExt.Alias.MakeGenericMethod(expression.Type), expression,
				Expression.Constant(alias));
		}

		public Expression ConvertMethod(MethodCallExpression node, LambdaExpression replacementLambda)
		{
			var replacementBody = replacementLambda.Body.Unwrap();
			var parms           = new Dictionary<ParameterExpression,int>(replacementLambda.Parameters.Count);
			var pn              = node.Method.IsStatic ? 0 : -1;

			foreach (var p in replacementLambda.Parameters)
				parms.Add(p, pn++);

			var newNode = replacementBody.Transform((node, parms, MappingSchema), static (context, wpi) =>
			{
				if (wpi.NodeType == ExpressionType.Parameter)
				{
					if (context.parms.TryGetValue((ParameterExpression)wpi, out var n))
					{
						if (n >= context.node.Arguments.Count)
						{
							if (typeof(IDataContext).IsSameOrParentOf(wpi.Type))
							{
								return SqlQueryRootExpression.Create(context.MappingSchema, wpi.Type);
							}

							throw new LinqToDBException($"Can't convert {wpi} to expression.");
						}

						var result = n < 0 ? context.node.Object! : context.node.Arguments[n];

						if (result.Type != wpi.Type)
						{
							var noConvert = result.UnwrapConvert();
							if (noConvert.Type == wpi.Type)
							{
								result = noConvert;
							}
							else
							{
								if (noConvert.Type.IsValueType)
									result = Expression.Convert(noConvert, wpi.Type);
							}
						}

						return result;
					}
				}

				return wpi;
			});

			if (node.Method.ReturnType != newNode.Type)
			{
				newNode = newNode.UnwrapConvert();
				if (node.Method.ReturnType != newNode.Type)
				{
					newNode = Expression.Convert(newNode, node.Method.ReturnType);
				}
			}

			return newNode;
		}

		public Expression ConvertUnary(UnaryExpression node, LambdaExpression replacementLambda)
		{
			var replacementBody = replacementLambda.Body.Unwrap();
			var parms           = new Dictionary<ParameterExpression,int>(replacementLambda.Parameters.Count);
			var pn              = node.Method!.IsStatic ? 0 : -1;

			foreach (var p in replacementLambda.Parameters)
				parms.Add(p, pn++);

			var newNode = replacementBody.Transform((node, parms, MappingSchema), static (context, wpi) =>
			{
				if (wpi.NodeType == ExpressionType.Parameter)
				{
					if (context.parms.TryGetValue((ParameterExpression)wpi, out var n))
					{
						var result = context.node.Operand;

						if (result.Type != wpi.Type)
						{
							var noConvert = result.UnwrapConvert();
							if (noConvert.Type == wpi.Type)
							{
								result = noConvert;
							}
							else
							{
								if (noConvert.Type.IsValueType)
									result = Expression.Convert(noConvert, wpi.Type);
							}
						}

						return result;
					}
				}

				return wpi;
			});

			if (node.Method.ReturnType != newNode.Type)
			{
				newNode = newNode.UnwrapConvert();
				if (node.Method.ReturnType != newNode.Type)
				{
					newNode = Expression.Convert(newNode, node.Method.ReturnType);
				}
			}

			return newNode;
		}

		public Expression ConvertBinary(BinaryExpression node, LambdaExpression replacementLambda)
		{
			var replacementBody = replacementLambda.Body.Unwrap();
			var parms           = new Dictionary<ParameterExpression,int>(replacementLambda.Parameters.Count);
			var pn              = node.Method!.IsStatic ? 0 : -1;

			foreach (var p in replacementLambda.Parameters)
				parms.Add(p, pn++);

			var newNode = replacementBody.Transform((node, parms, MappingSchema), static (context, wpi) =>
			{
				if (wpi.NodeType == ExpressionType.Parameter)
				{
					if (context.parms.TryGetValue((ParameterExpression)wpi, out var n))
					{
						var result = n == 0 ? context.node.Left : context.node.Right;

						if (result.Type != wpi.Type)
						{
							var noConvert = result.UnwrapConvert();
							if (noConvert.Type == wpi.Type)
							{
								result = noConvert;
							}
							else
							{
								if (noConvert.Type.IsValueType)
									result = Expression.Convert(noConvert, wpi.Type);
							}
						}

						return result;
					}
				}

				return wpi;
			});

			if (node.Method.ReturnType != newNode.Type)
			{
				newNode = newNode.UnwrapConvert();
				if (node.Method.ReturnType != newNode.Type)
				{
					newNode = Expression.Convert(newNode, node.Method.ReturnType);
				}
			}

			return newNode;
		}

		static Expression ConvertMemberExpression(Expression expr, MappingSchema mappingSchema, Expression root, LambdaExpression l)
		{
			var body  = l.Body;
			var parms = l.Parameters.ToDictionary(p => p);
			var ex = body.Transform(
				(parms, root, mappingSchema),
				static (context, wpi) =>
				{
					if (wpi.NodeType == ExpressionType.Parameter && context.parms.ContainsKey((ParameterExpression)wpi))
					{
						if (wpi.Type.IsSameOrParentOf(context.root.Type))
						{
							return context.root;
						}

						if (typeof(IDataContext).IsSameOrParentOf(wpi.Type))
						{
							return SqlQueryRootExpression.Create(context.mappingSchema, wpi.Type);
						}

						throw new LinqToDBException($"Can't convert {wpi} to expression.");
					}

					return wpi;
				});

			if (ex.Type != expr.Type)
			{
				ex = Expression.Convert(ex, expr.Type);
			}

			return ex;
		}

		public LambdaExpression? ConvertExpressionMethodAttribute(Type type, MemberInfo mi, out string? alias)
		{
			mi = type.GetMemberOverride(mi);

			var attr = MappingSchema.GetAttribute<ExpressionMethodAttribute>(type, mi);

			if (attr == null && type != mi.ReflectedType && mi.DeclaringType?.IsInterface == true && type.IsClass)
			{
				var newInfo = type.GetImplementation(mi);
				if (newInfo != null)
				{
					attr = MappingSchema.GetAttribute<ExpressionMethodAttribute>(type, newInfo);
					mi   = newInfo;
				}
			}

			if (attr != null)
			{
				alias = attr.Alias ?? mi.Name;
				if (attr.Expression != null)
					return attr.Expression;

				if (!string.IsNullOrEmpty(attr.MethodName))
				{
					Expression expr;

					if (mi is MethodInfo method && method.IsGenericMethod)
					{
						var args  = method.GetGenericArguments();
						var names = args.Select(t => (object)t.Name).ToArray();
						var name  = string.Format(CultureInfo.InvariantCulture, attr.MethodName!, names);

						expr = Expression.Call(
							mi.DeclaringType!,
							name,
							!string.Equals(name, attr.MethodName, StringComparison.Ordinal) ? [] : args
						);
					}
					else
					{
						expr = Expression.Call(mi.DeclaringType!, attr.MethodName!, []);
					}

					var evaluated = (LambdaExpression?)expr.EvaluateExpression();
					return evaluated;
				}
			}

			alias = null;
			return null;
		}

		#endregion

		#region IExpressionEvaluator

		bool IExpressionEvaluator.CanBeEvaluated(Expression expression)
		{
			return IsCompilable(expression);
		}

		object? IExpressionEvaluator.Evaluate(Expression expression)
		{
			return EvaluateExpression(expression);
		}

		#endregion
	}
}
