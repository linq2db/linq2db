using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB.Expressions;
using LinqToDB.Extensions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Linq.Builder;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

namespace LinqToDB
{
	public partial class Sql
	{
		public interface ISqlExtension;
		public interface IWindowFunction;

		sealed class SqlExtensionImpl : ISqlExtension;
		sealed class WindowFunctionImpl : IWindowFunction;

		public static readonly ISqlExtension?  Ext    = new SqlExtensionImpl();
		public static readonly IWindowFunction Window = new WindowFunctionImpl();

		public interface IExtensionCallBuilder
		{
			void Build(ISqlExtensionBuilder builder);
		}

		public interface IQueryableContainer
		{
			[EditorBrowsable(EditorBrowsableState.Never)]
			IQueryable Query { get; }
		}

		public interface ISqlExtensionBuilder
		{
			string?         Configuration    { get; }
			object?         BuilderValue     { get; }
			IDataContext    DataContext      { get; }
			MappingSchema   Mapping          { get; }
			SelectQuery     Query            { get; }
			MemberInfo      Member           { get; }
			SqlExtension    Extension        { get; }
			ISqlExpression? ResultExpression { get; set; }
			bool            IsConvertible    { get; set; }
			string          Expression       { get; set; }
			Expression[]    Arguments        { get; }

			IsNullableType  IsNullable       { get; }
			bool?           CanBeNull        { get; }

			/// <remarks>
			/// Read value is baked into generated SQL by the builder, so it becomes a part of the query cache key.
			/// See <see cref="GetExpression(int, bool, bool?)"/> for the translated-argument counterpart.
			/// Only the outermost call of a chained extension has its arguments registered, so a builder reading an
			/// argument of an inner element must mark it with <see cref="SqlQueryDependentAttribute"/> to keep the
			/// value in the key.
			/// </remarks>
			T      GetValue<T>   (int    index);

			/// <remarks>
			/// Read value is baked into generated SQL by the builder, so it becomes a part of the query cache key.
			/// See <see cref="GetExpression(string, bool, bool?)"/> for the translated-argument counterpart.
			/// Only the outermost call of a chained extension has its arguments registered, so a builder reading an
			/// argument of an inner element must mark it with <see cref="SqlQueryDependentAttribute"/> to keep the
			/// value in the key.
			/// </remarks>
			T      GetValue<T>   (string argName);

			object GetObjectValue(int    index);
			object GetObjectValue(string argName);

			/// <summary>
			/// Translates extension method argument to SQL.
			/// </summary>
			/// <param name="index">Argument position in the extension method call.</param>
			/// <param name="unwrap">When <see langword="true"/>, conversion operators are removed from the argument expression before translation.</param>
			/// <param name="inlineParameters">When <see langword="true"/>, argument value is rendered as a literal instead of a parameter. <see langword="null"/> keeps current query setting.</param>
			/// <returns>Argument SQL or <see langword="null"/> when argument cannot be translated.</returns>
			/// <remarks>
			/// Translated argument travels to the database as a parameter, whose value is re-read from the query
			/// expression on every execution, or as a literal when <paramref name="inlineParameters"/> is
			/// <see langword="true"/>, in which case the parameters context registers the value for comparison. Either
			/// way the builder does not have to make it a part of the query cache key itself. Argument, read with
			/// <see cref="GetValue{T}(int)"/> or taken from <see cref="Arguments"/> instead, is baked into generated
			/// SQL by the builder, so it becomes a part of the query cache key.
			/// </remarks>
			ISqlExpression? GetExpression(int    index,   bool unwrap = false, bool? inlineParameters = null);

			/// <summary>
			/// Translates extension method argument to SQL.
			/// </summary>
			/// <param name="argName">Name of the extension method parameter.</param>
			/// <param name="unwrap">When <see langword="true"/>, conversion operators are removed from the argument expression before translation.</param>
			/// <param name="inlineParameters">When <see langword="true"/>, argument value is rendered as a literal instead of a parameter. <see langword="null"/> keeps current query setting.</param>
			/// <returns>Argument SQL or <see langword="null"/> when argument cannot be translated.</returns>
			/// <remarks>
			/// Translated argument travels to the database as a parameter, whose value is re-read from the query
			/// expression on every execution, or as a literal when <paramref name="inlineParameters"/> is
			/// <see langword="true"/>, in which case the parameters context registers the value for comparison. Either
			/// way the builder does not have to make it a part of the query cache key itself. Argument, read with
			/// <see cref="GetValue{T}(string)"/> or taken from <see cref="Arguments"/> instead, is baked into generated
			/// SQL by the builder, so it becomes a part of the query cache key.
			/// </remarks>
			ISqlExpression? GetExpression(string argName, bool unwrap = false, bool? inlineParameters = null);
			ISqlExpression? ConvertToSqlExpression();
			ISqlExpression? ConvertToSqlExpression(int        precedence);
			ISqlExpression? ConvertExpressionToSql(Expression expression, bool unwrap = false, bool? inlineParameters = null);

			object? EvaluateExpression(Expression expression);

			SqlExtensionParam AddParameter(string name, ISqlExpression expr);
		}

		public class SqlExtension
		{
			public Dictionary<string, List<SqlExtensionParam>> NamedParameters { get; }

			public int ChainPrecedence { get; set; }

			public SqlExtension(Type? systemType, string expr, int precedence, int chainPrecedence,
				bool isAggregate,
				bool isWindowFunction,
				bool isPure,
				bool isPredicate,
				IsNullableType isNullable,
				bool? canBeNull,
				params SqlExtensionParam[] parameters)
			{
				ArgumentNullException.ThrowIfNull(parameters);

				foreach (var value in parameters)
					if (value == null) throw new ArgumentNullException(nameof(parameters));

				SystemType       = systemType;
				Expr             = expr;
				Precedence       = precedence;
				ChainPrecedence  = chainPrecedence;
				IsNullable       = isNullable;
				CanBeNull        = canBeNull;
				NamedParameters  = parameters.ToLookup(static p => p.Name ?? string.Empty, StringComparer.Ordinal).ToDictionary(static p => p.Key, static p => p.ToList(), StringComparer.Ordinal);

				if (isAggregate)      Flags |= SqlFlags.IsAggregate;
				if (isWindowFunction) Flags |= SqlFlags.IsWindowFunction;
				if (isPure)           Flags |= SqlFlags.IsPure;
				if (isPredicate)      Flags |= SqlFlags.IsPredicate;
			}

			public Type?          SystemType       { get; set; }
			public string         Expr             { get; set; }
			public int            Precedence       { get; set; }
			public IsNullableType IsNullable       { get; set; }
			public bool?          CanBeNull        { get; set; }

			public SqlFlags Flags            { get; set; }

			public bool IsAggregate      => Flags.HasFlag(SqlFlags.IsAggregate);
			public bool IsWindowFunction => Flags.HasFlag(SqlFlags.IsWindowFunction);
			public bool IsPure           => Flags.HasFlag(SqlFlags.IsPure);
			public bool IsPredicate      => Flags.HasFlag(SqlFlags.IsPredicate);

			public SqlExtensionParam AddParameter(string name, ISqlExpression sqlExpression)
			{
				return AddParameter(new SqlExtensionParam(name ?? string.Empty, sqlExpression));
			}

			public SqlExtensionParam AddParameter(SqlExtensionParam param)
			{
				var key = param.Name ?? string.Empty;

				if (!NamedParameters.TryGetValue(key, out var list))
				{
					list = new List<SqlExtensionParam>();
					NamedParameters.Add(key, list);
				}

				list.Add(param);
				return param;
			}

			public IEnumerable<SqlExtensionParam> GetParametersByName(string name)
			{
				if (NamedParameters.TryGetValue(name, out var list))
					return list;
				return Enumerable.Empty<SqlExtensionParam>();
			}

			public SqlExtensionParam[] GetParameters()
			{
				return NamedParameters.Values.SelectMany(static _ => _).ToArray();
			}
		}

		[DebuggerDisplay("{ToDebugString()}")]
		public class SqlExtensionParam
		{
#if DEBUG
			private static int _paramCounter;
			private readonly int _paramNumber;
			public int ParamNumber => _paramNumber;
#endif

			public SqlExtensionParam(string? name, ISqlExpression expression)
			{
				Name       = name;
				Expression = expression;
#if DEBUG
				_paramNumber = System.Threading.Interlocked.Add(ref _paramCounter, 1);
#endif
			}

			public SqlExtensionParam(string? name, SqlExtension extension)
			{
				Name      = name;
				Extension = extension;
#if DEBUG
				_paramNumber = System.Threading.Interlocked.Add(ref _paramCounter, 1);
#endif
			}

			public string ToDebugString()
			{
				string str;

#if DEBUG
				var paramPrefix = $"Param[{ParamNumber.ToString(CultureInfo.InvariantCulture)}]";
#else
				var paramPrefix = "Param";
#endif

				if (Extension != null)
				{
					str = string.Create(CultureInfo.InvariantCulture, $"{paramPrefix}('{Name ?? ""}', {Extension.ChainPrecedence}): {Extension.Expr}");
				}
				else if (Expression != null)
				{
					var sb = new QueryElementTextWriter();
					Expression.ToString(sb);
					str = $"{paramPrefix}('{Name ?? ""}'): {sb}";
				}
				else
					str = $"{paramPrefix}('{Name ?? ""}')";

				return str;
			}

			public string?         Name       { get; set; }
			public SqlExtension?   Extension  { get; set; }
			public ISqlExpression? Expression { get; set; }
		}

		[AttributeUsage(AttributeTargets.Method | AttributeTargets.Property, AllowMultiple = true)]
		public class ExtensionAttribute : ExpressionAttribute
		{
			private static readonly ConcurrentDictionary<Type, IExtensionCallBuilder> _builders = new ();

			public string? TokenName { get; set; }

			protected class ExtensionBuilder<TContext>: ISqlExtensionBuilder
			{
				readonly TContext              _context;
				readonly ConvertFunc<TContext> _convert;

				public ExtensionBuilder(
					TContext              context,
					IExpressionEvaluator  evaluator,
					string?               configuration,
					object?               builderValue,
					IDataContext          dataContext,
					SelectQuery           query,
					SqlExtension          extension,
					ConvertFunc<TContext> converter,
					MemberInfo            member,
					Expression[]          arguments,
					IsNullableType        isNullable,
					bool?                 canBeNull)
				{
					_context      = context;
					Evaluator     = evaluator;
					Configuration = configuration;
					BuilderValue  = builderValue;
					DataContext   = dataContext ?? throw new ArgumentNullException(nameof(dataContext));
					Query         = query       ?? throw new ArgumentNullException(nameof(query));
					Extension     = extension   ?? throw new ArgumentNullException(nameof(extension));
					_convert      = converter   ?? throw new ArgumentNullException(nameof(converter));
					Member        = member;
					Method        = member as MethodInfo;
					Arguments     = arguments ?? throw new ArgumentNullException(nameof(arguments));
					IsNullable    = isNullable;
					CanBeNull     = canBeNull;
				}

				public MethodInfo?  Method { get; }

				public ISqlExpression? ConvertExpression(Expression expr, bool unwrap, ColumnDescriptor? columnDescriptor, bool? inlineParameters)
				{
					if (unwrap)
						expr = expr.UnwrapConvert();

					var converted = _convert(_context, expr, columnDescriptor, inlineParameters);
					if (converted is SqlPlaceholderExpression placeholder)
						return placeholder.Sql;

					return null;
				}

				#region ISqExtensionBuilder Members

				public IExpressionEvaluator Evaluator        { get; }
				public string?              Configuration    { get; }
				public object?              BuilderValue     { get; }
				public IDataContext         DataContext      { get; }
				public MappingSchema        Mapping          => DataContext.MappingSchema;
				public SelectQuery          Query            { get; }
				public MemberInfo           Member           { get; }
				public SqlExtension         Extension        { get; }
				public ISqlExpression?      ResultExpression { get; set; }
				public bool                 IsConvertible    { get; set; } = true;
				public Expression[]         Arguments        { get; }
				public IsNullableType       IsNullable       { get; }
				public bool?                CanBeNull        { get; }

				public string Expression
				{
					get => Extension.Expr;
					set => Extension.Expr = value;
				}

				public T GetValue<T>(int index)
				{
					var value = (T)Evaluator.Evaluate(Arguments[index])!;
					return value;
				}

				public T GetValue<T>(string argName)
				{
					if (Method != null)
					{
						var parameters = Method.GetParameters();

						for (var i = 0; i < parameters.Length; i++)
							if (string.Equals(parameters[i].Name, argName, StringComparison.Ordinal))
								return GetValue<T>(i);
					}

					throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture, "Argument '{0}' not found", argName));
				}

				public object GetObjectValue(int index)
				{
					var value = Evaluator.Evaluate(Arguments[index])!;
					return value;
				}

				public object GetObjectValue(string argName)
				{
					if (Method != null)
					{
						var parameters = Method.GetParameters();

						for (var i = 0; i < parameters.Length; i++)
							if (string.Equals(parameters[i].Name, argName, StringComparison.Ordinal))
								return GetObjectValue(i);
					}

					throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture, "Argument '{0}' not found", argName));
				}

				public ISqlExpression? GetExpression(int index, bool unwrap = false, bool? inlineParameters = null)
				{
					return ConvertExpression(Arguments[index], unwrap, null, inlineParameters);
				}

				public ISqlExpression? GetExpression(string argName, bool unwrap = false, bool? inlineParameters = null)
				{
					if (Method != null)
					{
						var parameters = Method.GetParameters();
						for (int i = 0; i < parameters.Length; i++)
						{
							if (string.Equals(parameters[i].Name, argName, StringComparison.Ordinal))
							{
								return GetExpression(i, unwrap, inlineParameters);
							}
						}
					}

					throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture, "Argument '{0}' not found", argName));
				}

				public ISqlExpression? ConvertToSqlExpression()
				{
					return ConvertToSqlExpression(Extension.Precedence);
				}

				public ISqlExpression? ConvertToSqlExpression(int precedence)
				{
					var converted = BuildSqlExpression(Mapping, Query, Extension, Extension.SystemType!, precedence,
						(Extension.IsAggregate      ? SqlFlags.IsAggregate      : SqlFlags.None) |
						(Extension.IsPure           ? SqlFlags.IsPure           : SqlFlags.None) |
						(Extension.IsPredicate      ? SqlFlags.IsPredicate      : SqlFlags.None) |
						(Extension.IsWindowFunction ? SqlFlags.IsWindowFunction : SqlFlags.None),
						Extension.CanBeNull, IsNullableType.Undefined);

					if (converted is SqlPlaceholderExpression placeholder)
						return placeholder.Sql;

					return null;
				}

				public ISqlExpression? ConvertExpressionToSql(Expression expression, bool unwrap = false, bool? inlineParameters = null)
				{
					return ConvertExpression(expression, unwrap, null, inlineParameters);
				}

				public object? EvaluateExpression(Expression expression)
				{
					if (expression == null)
						return null;

					return Evaluator.Evaluate(expression);
				}

				public SqlExtensionParam AddParameter(string name, ISqlExpression expr)
				{
					return Extension.AddParameter(name, expr);
				}

				#endregion

			}

			public Type?     BuilderType     { get; set; }
			public object?   BuilderValue    { get; set; }

			/// <summary>
			/// Defines in which order process extensions. Items will be ordered Descending.
			/// </summary>
			public int       ChainPrecedence { get; set; }

			public ExtensionAttribute(string expression): this(string.Empty, expression)
			{
			}

			public ExtensionAttribute(string configuration, string expression) : base(configuration, expression)
			{
				ExpectExpression = true;
				ServerSideOnly   = true;
				PreferServerSide = true;
				ChainPrecedence  = -1;
			}

			public ExtensionAttribute(Type builderType): this(string.Empty, builderType)
			{
			}

			public ExtensionAttribute(string configuration, Type builderType) : this(configuration, string.Empty)
			{
				BuilderType = builderType;
			}

			public static ExtensionAttribute[] GetExtensionAttributes(Expression expression, MappingSchema mapping, bool forFirstConfiguration = true)
			{
				MemberInfo memberInfo;

				switch (expression.NodeType)
				{
					case ExpressionType.MemberAccess:
						memberInfo = ((MemberExpression) expression).Member;
						break;
					case ExpressionType.Call:
						memberInfo = ((MethodCallExpression) expression).Method;
						break;
					default:
						return [];
				}

				var attributes = mapping.GetAttributes<ExtensionAttribute>(memberInfo.ReflectedType!, memberInfo, forFirstConfiguration: forFirstConfiguration);

				return attributes;
			}

			public static Expression ExcludeExtensionChain(MappingSchema mapping, Expression expr, out bool isQueryable)
			{
				var current = expr;
				isQueryable = false;

				while (true)
				{
					var attributes = GetExtensionAttributes(current, mapping);

					if (attributes.Length == 0)
						break;

					switch (current.NodeType)
					{
						case ExpressionType.MemberAccess :
							{
								var memberExpr = (MemberExpression)current;
								current        = memberExpr.Expression!;

								break;
							}

						case ExpressionType.Call :
							{
								var call = (MethodCallExpression) current;

								if (call.Method.IsStatic && call.Method.DeclaringType != null)
								{
									isQueryable = false;
									var firstArgType = call.Arguments[0].Type;
									if ((call.Arguments.Count > 0 && typeof(IQueryableContainer).IsSameOrParentOf(firstArgType)) || typeof(IEnumerable<>).IsSameOrParentOf(firstArgType))
									{
										var paramAttribute = call.Method.GetParameters()[0].GetAttribute<ExprParameterAttribute>();
										if (paramAttribute == null ||
										    paramAttribute.ParameterKind == ExprParameterKind.Default ||
										    paramAttribute.ParameterKind == ExprParameterKind.Sequence)
										{
											current     = call.Arguments[0];
											isQueryable = typeof(IQueryableContainer).IsSameOrParentOf(current.Type);
										}
										else
											return current;
									}
									else
										return current;
								}
								else
									current = call.Object!;

								break;
							}
						default:
							{
								return current;
							}
					}
				}

				return current;
			}

			protected List<SqlExtensionParam>? BuildFunctionsChain<TContext>(TContext context, IDataContext dataContext, IExpressionEvaluator evaluator, SelectQuery query, Expression expr, ConvertFunc<TContext> converter, out Expression? error)
			{
				error = null;
				var chains           = new List<SqlExtensionParam>();
				Expression? current  = expr;

				while (current != null)
				{
					MemberInfo?   memberInfo = null;
					Expression[]? arguments  = null;
					Expression?   next       = null;

					switch (current.NodeType)
					{
						case ExpressionType.MemberAccess :
							{
								var memberExpr = (MemberExpression)current;

								memberInfo = memberExpr.Member;
								arguments  = [];
								next       = memberExpr.Expression;

								break;
							}

						case ExpressionType.Call :
							{
								var call = (MethodCallExpression) current;

								memberInfo = call.Method;
								arguments  = call.Arguments.ToArray();

								if (call.Method.IsStatic)
									next = call.Arguments.FirstOrDefault();
								else
									next = call.Object;

								break;
							}

						case ExpressionType.Constant:
							{
								if (typeof(IQueryableContainer).IsSameOrParentOf(current.Type))
								{
									next = current.EvaluateExpression<IQueryableContainer>()!.Query.Expression;
								}

								break;
							}
					}

					if (memberInfo != null)
					{
						var attributes = GetExtensionAttributes(current, dataContext.MappingSchema);
						var tokenNames = attributes.Where(a => !string.IsNullOrEmpty(a.TokenName))
							.Select(a => a.TokenName!).ToList();
						var namedAttributes = GetExtensionAttributes(current, dataContext.MappingSchema, false)
							.Where(e => !string.IsNullOrEmpty(e.TokenName) && !tokenNames.Contains(e.TokenName!, StringComparer.Ordinal));

						var continueChain   = false;

						foreach (var attr in attributes.Concat(namedAttributes))
						{
							var param = attr.BuildExtensionParam(context, expr, dataContext, evaluator, query, memberInfo, arguments!, converter, out error);

							if (param == null)
							{
								return null;
							}

							continueChain = continueChain || !string.IsNullOrEmpty(param.Name) ||
							                (param.Extension != null && param.Extension.ChainPrecedence != -1);
							chains.Add(param);
						}

						if (!continueChain)
							break;
					}

					current = next;
				}

				return chains;
			}

			SqlExtensionParam? BuildExtensionParam<TContext>(TContext context, Expression extensionExpression, IDataContext dataContext, IExpressionEvaluator evaluator, SelectQuery query, MemberInfo member, Expression[] arguments, ConvertFunc<TContext> converter, out Expression? error)
			{
				var type   = member.GetMemberType();
				var method = member as MethodInfo;
				if (method != null)
					type = method.ReturnType ?? type;
				else if (member is PropertyInfo propertyInfo)
					type = propertyInfo.PropertyType;

				var extension = new SqlExtension(type, Expression!, Precedence, ChainPrecedence, IsAggregate, IsWindowFunction, IsPure, IsPredicate, IsNullable, СonfiguredCanBeNull);

				if (method != null)
				{
					var parameters = method.GetParameters();

					var genericDefinition        = method.IsGenericMethod ? method.GetGenericMethodDefinition() : method;
					var templateParameters       = genericDefinition.GetParameters();
					var templateGenericArguments = genericDefinition.GetGenericArguments();
					var descriptorMapping        = new Dictionary<Type, ColumnDescriptor?>();

					for (var i = 0; i < parameters.Length; i++)
					{
						var arg   = arguments[i];
						var param = parameters[i];

						var inlineParameters = InlineParameters;

						var names = new HashSet<string>(StringComparer.Ordinal);
						var paramAttr = param.GetAttribute<ExprParameterAttribute>();
						if (paramAttr != null)
						{
							if (paramAttr.DoNotParameterize)
								inlineParameters = true;

							names.Add(paramAttr.Name ?? param.Name!);
						}

						if (names.Count > 0)
						{
							if (method.IsGenericMethod)
							{
								var templateParam  = templateParameters[i];
								var elementType    = templateParam.ParameterType!;
								var argElementType = param.ParameterType;
								descriptorMapping.TryGetValue(elementType, out var descriptor);

								Expression[] sqlExpressions;
								if (arg is NewArrayExpression arrayInit)
								{
									sqlExpressions = new Expression[arrayInit.Expressions.Count];
									for (var j = 0; j < sqlExpressions.Length; j++)
									{
										var element           = arrayInit.Expressions[j];
										var elementDescriptor = descriptor;

										// the same type check as for a single argument: the descriptor found for T[] (an array column)
										// must not convert and type each element of an inline array like the whole column
										if (elementDescriptor != null && elementDescriptor.MemberType != element.Type && !(elementDescriptor.MemberType.IsAssignableFrom(element.Type) || element.Type.IsAssignableFrom(elementDescriptor.MemberType)))
										{
											elementDescriptor = null;
										}

										sqlExpressions[j] = converter(context, element, elementDescriptor, inlineParameters);
									}
								}
								else
								{
									var callDescriptor = descriptor;

									if (callDescriptor != null && callDescriptor.MemberType != arg.Type && !(callDescriptor.MemberType.IsAssignableFrom(arg.Type) || arg.Type.IsAssignableFrom(callDescriptor.MemberType)))
									{
										callDescriptor = null;
									}

									var sqlExpression = converter(context, arg, callDescriptor, inlineParameters);
									sqlExpressions = new[] { sqlExpression };
								}

								if (descriptor == null)
								{
									descriptor = sqlExpressions.OfType<SqlPlaceholderExpression>().Select(p => QueryHelper.GetColumnDescriptor(p.Sql)).FirstOrDefault(static d => d != null);
									if (descriptor != null)
									{
										if (elementType.ContainsGenericParameters)
											descriptorMapping.TryAdd(elementType, descriptor);

										foreach (var (template, _) in TypeHelper.EnumTypeRemapping(elementType, argElementType, templateGenericArguments))
										{
											descriptorMapping.TryAdd(template, descriptor);
										}
									}
								}

								foreach (var name in names)
								foreach (var expr in sqlExpressions)
								{
									if (expr is not SqlPlaceholderExpression placeholder)
									{
										error = expr;
										return null;
									}

									extension.AddParameter(name!, placeholder.Sql);
								}
							}
							else
							{
								Expression?   sqlExpression  = null;
								Expression[]? sqlExpressions = null;
								if (arg is NewArrayExpression arrayInit)
								{
									sqlExpressions = new Expression[arrayInit.Expressions.Count];
									for (var j = 0; j < sqlExpressions.Length; j++)
										sqlExpressions[j] = converter(context, arrayInit.Expressions[j], null, inlineParameters);
								}
								else
									sqlExpression = converter(context, arg, null, inlineParameters);

								foreach (var name in names)
								{
									if (sqlExpressions != null)
									{
										foreach (var sqlExpr in sqlExpressions)
										{
											if (sqlExpr is not SqlPlaceholderExpression placeholder)
											{
												error = sqlExpr;
												return null;
											}

											extension.AddParameter(name!, placeholder.Sql);
										}
									}
									else
									{
										if (sqlExpression is not SqlPlaceholderExpression placeholder)
										{
											error = sqlExpression;
											return null;
										}

										extension.AddParameter(name!, placeholder.Sql);
									}
								}
							}
						}
					}
				}

				SqlExtensionParam? result = null;

				if (BuilderType != null)
				{
					var callBuilder = _builders.GetOrAdd(BuilderType, ActivatorExt.CreateInstance<IExtensionCallBuilder>);

					var builder = new ExtensionBuilder<TContext>(context, evaluator, Configuration, BuilderValue, dataContext,
						query, extension, converter, member, arguments, IsNullable, СonfiguredCanBeNull);

					callBuilder.Build(builder);

					if (!builder.IsConvertible)
					{
						error = extensionExpression;
						return null;
					}

					result = builder.ResultExpression != null ?
						new SqlExtensionParam(TokenName, builder.ResultExpression) :
						new SqlExtensionParam(TokenName, builder.Extension);
				}

				error  =   null;
				result ??= new SqlExtensionParam(TokenName, extension);

				return result;
			}

			public static Expression BuildSqlExpression(
				MappingSchema mappingSchema,
				SelectQuery query, SqlExtension root, Type systemType, int precedence,
				SqlFlags flags, bool? canBeNull, IsNullableType isNullable)
			{
				var resolvedParams = new Dictionary<SqlExtensionParam, string?>();
				var resolving      = new HashSet<SqlExtensionParam>();
				var newParams      = new List<ISqlExpression>();

				Expression? valueProviderError = null;

				Func<object?, string, string?, string?>? valueProvider = null;
				Stack<SqlExtension>                      current       = new Stack<SqlExtension>();

				// TODO: implement context
				valueProvider = (_, name, delimiter) =>
				{
					var found = root.GetParametersByName(name);
					if (current.Count != 0)
						found = current.Peek().GetParametersByName(name).Concat(found);
					string? result = null;
					foreach (var p in found)
					{
						if (resolvedParams.TryGetValue(p, out var paramValue))
						{
							result = paramValue;
						}
						else
						{
							if (resolving.Contains(p))
								throw new InvalidOperationException("Circular reference");

							resolving.Add(p);
							var ext = p.Extension;
							if (ext != null)
							{
								current.Push(ext);
								paramValue = ResolveExpressionValues(_, ext.Expr, valueProvider!, out var error);
								valueProviderError ??= error;
								current.Pop();
							}
							else
							{
								if (p.Expression != null)
								{
									paramValue = string.Format(CultureInfo.InvariantCulture, "{{{0}}}", newParams.Count);
									newParams.Add(p.Expression);
								}
							}

							resolvedParams.Add(p, paramValue);

							if (string.IsNullOrEmpty(paramValue))
								continue;

							if (!string.IsNullOrEmpty(result))
								result += delimiter;
							result += paramValue;
						}

						if (delimiter == null && !string.IsNullOrEmpty(result))
							break;
					}

					return result;
				};

				var expr = ResolveExpressionValues(null, root.Expr, valueProvider, out var error);

				if (valueProviderError != null)
					return valueProviderError;

				if (error != null)
					return error;

				var sqlExpression = new SqlExpression(mappingSchema.GetDbDataType(systemType), expr, precedence, flags,
					ToParametersNullabilityType(isNullable), canBeNull, newParams.ToArray());

				// Placeholder path will be set later
				return ExpressionBuilder.CreatePlaceholder(query, sqlExpression, System.Linq.Expressions.Expression.Default(systemType));
			}

			/// <inheritdoc/>
			public override Expression GetExpression<TContext>(TContext context, IDataContext dataContext, IExpressionEvaluator evaluator, SelectQuery query, Expression expression, ConvertFunc<TContext> converter)
			{
				// chain starts from the tail
				var chain  = BuildFunctionsChain(context, dataContext, evaluator, query, expression, converter, out var error);

				if (chain == null)
					return expression;

				if (chain.Count == 0)
					throw new InvalidOperationException($"No sequence found for expression '{expression}'");

				var ordered = chain
					.Select(static (c, i) => (Parameter: c, Index: i))
					.OrderByDescending(static t => t.Parameter.Extension?.ChainPrecedence ?? int.MinValue)
					.ThenByDescending(static t => t.Index)
					.Select(static t => t.Parameter)
					.ToArray();

				var main    = ordered.FirstOrDefault(static c => c.Extension != null);

				if (main == null)
				{
					var replaced = chain.Where(static c => c.Expression != null).ToArray();
					if (replaced.Length == 0)
						throw new InvalidOperationException($"Cannot find root sequence for expression '{expression}'");
					else if (replaced.Length > 1)
						throw new InvalidOperationException($"Multiple root sequences found for expression '{expression}'");

					return ExpressionBuilder.CreatePlaceholder(query, replaced[0].Expression!, expression);
				}

				var mainExtension = main.Extension!;

				// suggesting type
				mainExtension.SystemType = expression.Type;

				// calculating that extension is aggregate
				var isAggregate  = ordered.Any(static c => c.Extension?.IsAggregate == true);
				var isPure       = ordered.All(static c => c.Extension?.IsPure != false);
				var isWindowFunc = ordered.Any(static c => c.Extension?.IsWindowFunction == true);
				var isPredicate  = mainExtension.IsPredicate;

				// calculating replacements
				var replacementMap = ordered
					.Where(c => c.Extension != mainExtension)
					.Select(static (c, i) => (Parameter: c, Index: i))
					.GroupBy(static e => e.Parameter.Name ?? "", StringComparer.Ordinal)
					.Select(static g => new
					{
						Name = g.Key,
						UnderName = g
							.OrderByDescending(static e => e.Parameter.Extension?.ChainPrecedence ?? int.MinValue)
							.ThenBy(static e => e.Index)
							.Select(static e => e.Parameter)
							.ToArray(),
					})
					.ToArray();

				foreach (var c in replacementMap)
				{
					var first = c.UnderName[0];
					if (c.Name.Length == 0 || first.Extension == null)
					{
						for (var i = 0; i < c.UnderName.Length; i++)
						{
							var e = c.UnderName[i];
							mainExtension.AddParameter(e);
						}
					}
					else
					{
						var firstPrecedence = first.Extension.ChainPrecedence;
						mainExtension.AddParameter(first);
						// append all replaced under superior
						for (int i = 1; i < c.UnderName.Length; i++)
						{
							var item = c.UnderName[i];
							if (firstPrecedence > (item.Extension?.ChainPrecedence ?? int.MinValue))
								first.Extension.AddParameter(item);
							else
								mainExtension.AddParameter(item);
						}
					}
				}

				// TODO: Really not precise nullability calculation. In the future move to window functions to MemberTranslator
				var canBeNull = mainExtension.CanBeNull;
				foreach (var c in ordered)
				{
					if (c.Extension != null)
					{
						bool?[] toTest = [c.Extension.CanBeNull, ..c.Extension.NamedParameters.Values.SelectMany(p => p).Select(x => x.Extension?.CanBeNull)];

						foreach (var n in toTest)
						{
							canBeNull = (n, canBeNull) switch
							{
								(true, _) => true,
								(_, null) => n,
								_         => canBeNull,
							};
						}

						break;
					}
				}

				var isNullable = mainExtension.IsNullable;
				foreach (var c in ordered)
				{
					if (c.Extension != null)
					{
						IsNullableType[] toTest = [c.Extension.IsNullable, ..c.Extension.NamedParameters.Values.SelectMany(p => p.Where(x => x.Extension != null)).Select(x => x.Extension!.IsNullable)];

						foreach (var n in toTest)
						{
							//TODO: not precise calculation, in chain we have mess with nullability
							isNullable = (n, isNullable) switch
							{
								(IsNullableType.Nullable, _)                          => IsNullableType.Nullable,
								(IsNullableType.NotNullable, IsNullableType.Nullable) => IsNullableType.Nullable,
								(IsNullableType.Undefined, _)                         => isNullable,
								_                                                     => IsNullableType.IfAnyParameterNullable,
							};
						}

						break;
					}
				}

				//TODO: Precedence calculation
				var res = BuildSqlExpression(dataContext.MappingSchema, query, mainExtension, mainExtension.SystemType,
					mainExtension.Precedence,
					(isAggregate  ? SqlFlags.IsAggregate      : SqlFlags.None) |
					(isPure       ? SqlFlags.IsPure           : SqlFlags.None) |
					(isPredicate  ? SqlFlags.IsPredicate      : SqlFlags.None) |
					(isWindowFunc ? SqlFlags.IsWindowFunction : SqlFlags.None),
					canBeNull, isNullable);

				return res;
			}

			public override string GetObjectID()
			{
				return string.Create(CultureInfo.InvariantCulture, $"{base.GetObjectID()}.{TokenName}.{IdentifierBuilder.GetObjectID(BuilderType)}.{BuilderValue}.{ChainPrecedence}.");
			}
		}
	}
}
