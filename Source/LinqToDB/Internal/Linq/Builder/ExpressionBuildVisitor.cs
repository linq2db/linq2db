using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

using LinqToDB;
using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Conversion;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Mapping;
using LinqToDB.Internal.Reflection;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Internal.SqlQuery.Visitors;
using LinqToDB.Linq.Translation;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

using static LinqToDB.Linq.Translation.ITranslationContext;

namespace LinqToDB.Internal.Linq.Builder
{
	sealed class ExpressionBuildVisitor : ExpressionVisitorBase
	{
		public ExpressionBuilder Builder { get; }

		BuildPurpose               _buildPurpose;
		BuildFlags                 _buildFlags;
		readonly Stack<Expression> _disableSubqueries = new();
		NewExpression?             _disableNew;
		bool                       _preferClientSide;
		NullabilityContext?        _nullabilityContext;
		bool                       _madeDefault;
		bool                       _comparesEnumsAsNumbers;
		HashSet<SqlColumn>?        _decidedColumns;
		ReadAsDefaultVisitor?      _readAsDefaultVisitor;

		public string?           Alias             { get; private set; }
		public ColumnDescriptor? CurrentDescriptor { get; private set; }

		SuggestedDescriptor _suggestedDescriptor;

		ColumnDescriptor? ConstantDescriptor =>
			ReferenceEquals(CurrentDescriptor, _suggestedDescriptor.Descriptor) ? _suggestedDescriptor.ForConstants : CurrentDescriptor;

		public IBuildContext? BuildContext
		{
			get;
			private set
			{
				if (ReferenceEquals(field, value))
					return;

				field = value;
				_nullabilityContext = null;
			}
		}

		// Caches
		SnapshotDictionary<ExprCacheKey, Expression>?                _associations;
		SnapshotDictionary<ExprCacheKey, Expression>                 _translationCache             = new(ExprCacheKey.SqlCacheKeyComparer);
		SnapshotDictionary<ColumnCacheKey, SqlPlaceholderExpression> _columnCache                  = new(ColumnCacheKey.ColumnCacheKeyComparer);

		public ExpressionBuildVisitor(ExpressionBuilder builder)
		{
			Builder = builder;
			_buildPurpose = BuildPurpose.Expression;
		}

		public MappingSchema MappingSchema => BuildContext?.MappingSchema ?? Builder.MappingSchema;
		public DataOptions DataOptions => Builder.DataOptions;
		public TranslationProviderFlags ProviderFlags => Builder.TranslationProviderFlags;

		ContextRefExpression? FoundRoot { get; set; }

		static bool HasClonedContext(Expression? expression, CloningContext cloningContext)
		{
			return expression != null &&
				   null != expression.Find(cloningContext, static (cc, e) => e is ContextRefExpression contextRef && cc.IsCloned(contextRef.BuildContext));
		}

		public ExpressionBuildVisitor Clone(CloningContext cloningContext)
		{
			var translationCache = _translationCache
				.Where(p => HasClonedContext(p.Key.Expression, cloningContext))
				.ToDictionary(
					p =>
						new ExprCacheKey(
							cloningContext.CorrectExpression(p.Key.Expression),
							cloningContext.CorrectContext(p.Key.Context), p.Key.ColumnDescriptor,
							cloningContext.CorrectElement(p.Key.SelectQuery), p.Key.Flags, p.Key.ReadsAsTheReader),
					p => cloningContext.CorrectExpression(p.Value),
					ExprCacheKey.SqlCacheKeyComparer
				);

			var columnCache = _columnCache
				.Where(p => cloningContext.IsCloned(p.Key.SelectQuery) || HasClonedContext(p.Key.Expression, cloningContext))
				.ToDictionary(
					p =>
						new ColumnCacheKey(
							cloningContext.CorrectExpression(p.Key.Expression),
							p.Key.ResultType,
							cloningContext.CorrectElement(p.Key.SelectQuery),
							cloningContext.CorrectElement(p.Key.ParentQuery),
							p.Key.CarriesDefault),
					p => cloningContext.CorrectExpression(p.Value),
					ColumnCacheKey.ColumnCacheKeyComparer
				);

			var associations = _associations?
				.Where(p => HasClonedContext(p.Key.Expression, cloningContext))
				.ToDictionary(
					p =>
						new ExprCacheKey(
							cloningContext.CorrectExpression(p.Key.Expression),
							cloningContext.CorrectContext(p.Key.Context), p.Key.ColumnDescriptor,
							cloningContext.CorrectElement(p.Key.SelectQuery), p.Key.Flags, p.Key.ReadsAsTheReader),

					p => cloningContext.CorrectExpression(p.Value),
					ExprCacheKey.SqlCacheKeyComparer
				);

			var cteContexts = _cteContexts?
				.ToDictionary(
					p => cloningContext.CorrectExpression(p.Key),
					p => cloningContext.CloneContext(p.Value),
					ExpressionEqualityComparer.Instance
				);

			var newVisitor = new ExpressionBuildVisitor(Builder);
			newVisitor._associations     = associations == null ? null : new SnapshotDictionary<ExprCacheKey, Expression>(associations);
			newVisitor._translationCache = new(translationCache);
			newVisitor._columnCache      = new(columnCache);
			newVisitor._cteContexts      = cteContexts;
			newVisitor._madeDefault      = _madeDefault;
			newVisitor._decidedColumns   = _decidedColumns == null ? null : new(_decidedColumns.Select(c => cloningContext.CorrectElement(c)!));

			return newVisitor;
		}

		public sealed class CacheSnapshot : IDisposable
		{
			readonly ExpressionBuildVisitor _visitor;

			readonly SnapshotDictionary<ExprCacheKey, Expression>?                _savedAssociations;
			readonly SnapshotDictionary<ExprCacheKey, Expression>                 _savedTranslationCache;
			readonly SnapshotDictionary<ColumnCacheKey, SqlPlaceholderExpression> _savedColumnCache;
			bool                                                                  _isAccepted;

			public CacheSnapshot(ExpressionBuildVisitor visitor)
			{
				_visitor = visitor;

				_savedAssociations = visitor._associations;
				_savedTranslationCache = visitor._translationCache;
				_savedColumnCache = visitor._columnCache;

				_savedAssociations?.TakeSnapshot();
				_savedTranslationCache.TakeSnapshot();
				_savedColumnCache.TakeSnapshot();
			}

			public void Accept()
			{
				_isAccepted = true;
			}

			public void Dispose()
			{
				if (_isAccepted)
				{
					_savedAssociations?.Commit();
					_savedTranslationCache.Commit();
					_savedColumnCache.Commit();
				}
				else
				{
					_savedAssociations?.Rollback();
					if (_savedAssociations == null)
					{
						_visitor._associations = null;
					}

					_savedTranslationCache.Rollback();
					_savedColumnCache.Rollback();
				}
			}
		}

		[DebuggerDisplay("Saved: {_savedState}")]
		public readonly struct StateHolder<TState> : IDisposable
		{
			readonly ExpressionBuildVisitor                 _visitor;
			readonly Action<ExpressionBuildVisitor, TState> _stateSetter;
			readonly TState                                 _savedState;

			[DebuggerStepThrough]
			public StateHolder(ExpressionBuildVisitor visitor, TState state, Func<ExpressionBuildVisitor, TState> stateAccessor, Action<ExpressionBuildVisitor, TState> stateSetter)
			{
				_visitor = visitor;
				_stateSetter = stateSetter;
				_savedState = stateAccessor(visitor);
				_stateSetter(visitor, state);
			}

			[DebuggerStepThrough]
			public void Dispose()
			{
				_stateSetter(_visitor, _savedState);
			}
		}

		public StateHolder<BuildPurpose> UsingBuildPurpose(BuildPurpose buildPurpose)
		{
			return new StateHolder<BuildPurpose>(this, buildPurpose, static v => v._buildPurpose, static (v, f) => v._buildPurpose = f);
		}

		public StateHolder<BuildFlags> UsingBuildFlags(BuildFlags buildFlags)
		{
			return new StateHolder<BuildFlags>(this, buildFlags, static v => v._buildFlags, static (v, f) => v._buildFlags = f);
		}

		public StateHolder<BuildFlags> CombineBuildFlags(BuildFlags buildFlags)
		{
			return new StateHolder<BuildFlags>(this, CombineFlags(_buildFlags, buildFlags), static v => v._buildFlags, static (v, f) => v._buildFlags = f);
		}

		public StateHolder<string?> UsingAlias(string? alias)
		{
			return new StateHolder<string?>(this, alias, static v => v.Alias, static (v, f) => v.Alias = f);
		}

		public StateHolder<IBuildContext?> UsingBuildContext(IBuildContext? buildContext)
		{
			return new StateHolder<IBuildContext?>(this, buildContext, static v => v.BuildContext, static (v, f) => v.BuildContext = f);
		}

		public StateHolder<ColumnDescriptor?> UsingColumnDescriptor(ColumnDescriptor? columnDescriptor)
		{
			return new StateHolder<ColumnDescriptor?>(this, columnDescriptor, static v => v.CurrentDescriptor, static (v, f) => v.CurrentDescriptor = f);
		}

		/// <summary>
		/// Lends <paramref name="descriptor"/> to what is built next beside <paramref name="expr"/>, keeping constants on
		/// their own terms when <paramref name="expr"/> is a value computed from a coarse date/time column.
		/// </summary>
		internal IDisposable UsingColumnDescriptorBeside(ColumnDescriptor? descriptor, ISqlExpression expr)
		{
			return UsingSuggestedDescriptor(SuggestColumnDescriptor(descriptor, expr));
		}

		/// <summary>
		/// Types what is built within as a comparison between <paramref name="left"/> and <paramref name="right"/> types its
		/// operands.
		/// </summary>
		internal IDisposable UsingComparisonDescriptor(IBuildContext? buildContext, Expression left, Expression right)
		{
			SuggestedDescriptor suggested;

			// A comparison looks its operands up while it builds SQL.
			using (UsingBuildContext(buildContext))
			using (UsingBuildPurpose(BuildPurpose.Sql))
			{
				suggested = SuggestColumnDescriptor(left, right);
			}

			return UsingSuggestedDescriptor(suggested);
		}

		StateHolder<(ColumnDescriptor? Current, SuggestedDescriptor Suggested)> UsingSuggestedDescriptor(SuggestedDescriptor suggested)
		{
			return new StateHolder<(ColumnDescriptor? Current, SuggestedDescriptor Suggested)>(this, (suggested.Descriptor, suggested),
				static v => (v.CurrentDescriptor, v._suggestedDescriptor),
				static (v, f) => (v.CurrentDescriptor, v._suggestedDescriptor) = f);
		}

		public StateHolder<NewExpression?> UsingDisableNew(NewExpression? disableNew)
		{
			return new StateHolder<NewExpression?>(this, disableNew, static v => v._disableNew, static (v, f) => v._disableNew = f);
		}

		public StateHolder<bool> UsingPreferClientSide(bool preferClientSide)
		{
			return new StateHolder<bool>(this, preferClientSide, static v => v._preferClientSide, static (v, f) => v._preferClientSide = f);
		}

		/// <summary>
		/// What is built within is query structure rather than a value of the projection (<see cref="BuildFlags.ValueOfProjection"/>).
		/// </summary>
		public StateHolder<BuildFlags> UsingOutsideProjectionValue()
		{
			return UsingBuildFlags(_buildFlags & ~(BuildFlags.ValueOfProjection | BuildFlags.FunctionArgument));
		}

		internal bool IsBuildingForKeys => _buildFlags.HasFlag(BuildFlags.ForKeys);

		// The operand of a comparison, also of one within a function's argument.
		StateHolder<BuildFlags> UsingComparedOperand()
		{
			return UsingBuildFlags((_buildFlags | BuildFlags.ForKeys) & ~BuildFlags.FunctionArgument);
		}

		// Beside another value, NULLIF((E)x, E.A), nothing writes that value in x's terms, and an E calculated from (E)x shows no
		// column. Two kinds of call read the column itself: one that takes the cast alone and returns another type, ToString, and a
		// function of a set that returns a number, ROW_NUMBER, to which the cast is a key.
		BuildFlags WithFunctionArgument(Expression member, bool isSetFunction, BuildFlags flags)
		{
			if (member is not MethodCallExpression call)
				return flags;

			var takesColumn = isSetFunction
				? IsNumber(call.Type)
				: call.Arguments.Count + (call.Object == null ? 0 : 1) == 1 && !IsRegisteredEnum(call.Type.UnwrapNullableType());

			return takesColumn
				? flags & ~BuildFlags.FunctionArgument
				: flags |  BuildFlags.FunctionArgument;

			static bool IsNumber(Type type) => type is { IsNumberType: true } && !type.UnwrapNullableType().IsEnum;
		}

		// A function's argument whose cast was read as the column below: a group's key, a member behind DISTINCT.
		internal bool IsStoredEnumArgument(Expression argument, SqlPlaceholderExpression placeholder)
		{
			return _buildFlags.HasFlag(BuildFlags.FunctionArgument)
				&& IsRegisteredEnumColumn(placeholder, out _, out var descriptor, out var sourceEnum, argument.UnwrapConvertToObject().Type)
				&& !StoresOrdinals(descriptor, sourceEnum);
		}

		// The build reads a value of the projection as the reader reads it: the scope holds, and neither a conversion to a
		// nullable type nor a set operation asks for the NULL. The translation caches key by the same state.
		bool BuildReadsAsTheReader =>
			_buildFlags.HasFlag(BuildFlags.ValueOfProjection)
			&& !_buildFlags.HasFlag(BuildFlags.InsideNullableCast)
			&& !_buildFlags.HasFlag(BuildFlags.ForSetProjection)
			&& _buildPurpose is BuildPurpose.Sql or BuildPurpose.Expression;

		static BuildFlags CombineFlags(BuildFlags currentFlags, BuildFlags additional)
		{
			if (additional.HasFlag(BuildFlags.ResetPrevious))
				return additional & ~BuildFlags.ResetPrevious;
			return currentFlags | additional;
		}

#pragma warning disable RS0059 // Do not add multiple public overloads with optional parameters
		public Expression BuildExpression(IBuildContext? buildContext, Expression expression, BuildPurpose buildPurpose, BuildFlags buildFlags = BuildFlags.None, string? alias = null)
#pragma warning restore RS0059 // Do not add multiple public overloads with optional parameters
		{
			using (UsingBuildPurpose(buildPurpose))
			using (UsingBuildContext(buildContext))
			using (UsingAlias(alias ?? Alias))
			using (CombineBuildFlags(buildFlags))
			{
				var result = Visit(expression);

				return result;
			}
		}

#pragma warning disable RS0059 // Do not add multiple public overloads with optional parameters
		public Expression BuildExpression(IBuildContext? buildContext, Expression expression, BuildFlags buildFlags = BuildFlags.None, string? alias = null)
#pragma warning restore RS0059 // Do not add multiple public overloads with optional parameters
		{
			using (UsingBuildContext(buildContext))
			using (UsingAlias(alias ?? Alias))
			using (CombineBuildFlags(buildFlags))
			{
				var result = Visit(expression);

				return result;
			}
		}

#pragma warning disable RS0059 // Do not add multiple public overloads with optional parameters
		public Expression BuildExpression(Expression expression, BuildPurpose buildPurpose, BuildFlags? buildFlags = null)
#pragma warning restore RS0059 // Do not add multiple public overloads with optional parameters
		{
			using (UsingBuildPurpose(buildPurpose))
			using (CombineBuildFlags(buildFlags ?? _buildFlags))
			{
				var result = Visit(expression);

				return result;
			}
		}

		public Expression BuildExpression(Expression expression, BuildPurpose buildPurpose)
		{
			using (UsingBuildPurpose(buildPurpose))
			{
				var result = Visit(expression);

				return result;
			}
		}

		public Expression BuildSqlExpression(Expression expression)
		{
			var result = BuildExpression(expression, BuildPurpose.Sql);
			if (BuildContext != null)
				result = Builder.UpdateNesting(BuildContext, result);
			return result;
		}

		public Expression BuildSqlExpression(IBuildContext context, Expression expression)
		{
			var result = BuildExpression(context, expression, BuildPurpose.Sql);
			result = Builder.UpdateNesting(context, result);
			return result;
		}

		public Expression BuildExpression(IBuildContext? context, Expression expression)
		{
			using (UsingBuildContext(context))
			{
				var result = Visit(expression);

				return result;
			}
		}

		public Expression BuildExpression(IBuildContext? context, Expression expression, BuildPurpose buildPurpose)
		{
			using (UsingBuildPurpose(buildPurpose))
			using (UsingBuildContext(context))
			{
				var result = Visit(expression);

				return result;
			}
		}

		public Expression BuildRoot(Expression expression)
		{
			FoundRoot = null;
			return BuildExpression(expression, BuildPurpose.Root);
		}

		public Expression BuildAssociationRoot(Expression expression)
		{
			FoundRoot = null;
			return BuildExpression(expression, BuildPurpose.AssociationRoot);
		}

		public Expression BuildAggregationRoot(Expression expression)
		{
			FoundRoot = null;
			return BuildExpression(expression, BuildPurpose.AggregationRoot);
		}

		static bool IsSame(Expression expr1, Expression expr2)
		{
			return ExpressionEqualityComparer.Instance.Equals(expr1, expr2);
		}

		bool HandleSqlRelated(Expression node, [NotNullWhen(true)] out Expression? translated)
		{
			translated = null;
			if (BuildContext == null || _buildPurpose is not (BuildPurpose.Sql or BuildPurpose.Expression))
			{
				return false;
			}

			ISqlExpression? sql = null;

			if (typeof(ISqlExpression).IsSameOrParentOf(node.Type))
			{
				var valid = true;
				if (node is MethodCallExpression mc)
				{
					var type = mc.Object?.Type ?? mc.Method.DeclaringType;
					if (type != null && MappingSchema.HasAttribute<Sql.ExpressionAttribute>(type, mc.Method))
						valid = false;
				}
				else if (node is MemberExpression me)
				{
					var type = me.Expression?.Type ?? me.Member.DeclaringType;
					if (type != null && MappingSchema.HasAttribute<Sql.ExpressionAttribute>(type, me.Member))
						valid = false;
				}

				if (valid)
					sql = ConvertToInlinedSqlExpression(BuildContext, node);
			}
			else if (typeof(IToSqlConverter).IsSameOrParentOf(node.Type))
			{
				sql = ConvertToSqlConvertible(BuildContext, node);
			}

			if (sql != null)
			{
				translated = ExpressionBuilder.CreatePlaceholder(BuildContext, sql, node, alias: Alias);
				return true;
			}

			return false;
		}

		ISqlExpression? ConvertToInlinedSqlExpression(IBuildContext? context, Expression newExpr)
		{
			var innerSql = Builder.EvaluateExpression<ISqlExpression>(newExpr);
			if (innerSql == null)
				return null;

			if (Builder.ParametersContext.BuildParameter(context, newExpr, null, doNotCheckCompatibility: true) is not { } param)
				return null;

			return new SqlInlinedSqlExpression(param, innerSql);
		}

		ISqlExpression? ConvertToSqlConvertible(IBuildContext? context, Expression expression)
		{
			if (Builder.EvaluateExpression(Expression.Convert(expression, typeof(IToSqlConverter))) is not IToSqlConverter converter)
				throw new LinqToDBException($"Expression '{expression}' cannot be converted to `IToSqlConverter`");

			var innerExpr = converter.ToSql(converter);

			if (Builder.ParametersContext.BuildParameter(context, expression, null, doNotCheckCompatibility: true) is not { } param)
				return null;

			return new SqlInlinedToSqlExpression(param, innerExpr);
		}

		#region CTE

		Dictionary<Expression, CteContext>? _cteContexts;

		public void RegisterCteContext(CteContext cteContext, Expression cteExpression)
		{
			_cteContexts ??= new(ExpressionEqualityComparer.Instance);

			_cteContexts.Add(cteExpression, cteContext);
		}

		public CteContext? FindRegisteredCteContext(Expression cteExpression)
		{
			if (_cteContexts == null)
				return null;

			_cteContexts.TryGetValue(cteExpression, out var cteContext);

			return cteContext;
		}

		#endregion

		Expression MakeWithCache(IBuildContext context, Expression expression)
		{
			var flags = GetProjectFlags();

			// A value of the projection is built apart from the same path read by a predicate or a key: a context may hand it
			// through from its inner projection, where it is read as the reader reads it.
			var cacheKey = new ExprCacheKey(expression, context, null, null, flags, BuildReadsAsTheReader);

			if (GetAlreadyTranslated(cacheKey, out var translated))
			{
				return translated;
			}

			var saveRoot = FoundRoot;

			Builder.PushTranslationModifier(context.TranslationModifier, true);

			translated = context.MakeExpression(expression, flags);

			Builder.PopTranslationModifier();

			FoundRoot = saveRoot;

#if DEBUG
			if (!IsSame(translated, expression))
			{
				Debug.WriteLine($"--> Translated: {expression} => {translated}");
			}
#endif

			if (!Builder.IsUnderRecursiveBuild(expression))
			{
				if (!_translationCache.ContainsKey(cacheKey))
					_translationCache.Add(cacheKey, translated);
			}

			return translated;
		}

		ProjectFlags GetProjectFlags()
		{
			var flags = ProjectFlags.None;

			switch (_buildPurpose)
			{
				case BuildPurpose.Sql:
					flags |= ProjectFlags.SQL;
					if (_buildFlags.HasFlag(BuildFlags.ForKeys))
						flags |= ProjectFlags.Keys;
					break;
				case BuildPurpose.Expression:
					flags |= ProjectFlags.Expression;
					if (_buildFlags.HasFlag(BuildFlags.ForKeys))
						flags |= ProjectFlags.Keys;
					break;
				case BuildPurpose.Root:
					flags |= ProjectFlags.Root;
					break;
				case BuildPurpose.AssociationRoot:
					flags |= ProjectFlags.AssociationRoot;
					break;
				case BuildPurpose.AggregationRoot:
					flags |= ProjectFlags.AggregationRoot;
					break;
				case BuildPurpose.SubQuery:
					flags |= ProjectFlags.Subquery;
					break;
				case BuildPurpose.Extract:
					flags |= ProjectFlags.ExtractProjection;
					if (_buildFlags.HasFlag(BuildFlags.ForKeys))
						flags |= ProjectFlags.Keys;
					if (_buildFlags.HasFlag(BuildFlags.ForJoinedProjection))
						flags |= ProjectFlags.ForJoinedProjection;
					break;
				case BuildPurpose.Traverse:
					flags |= ProjectFlags.Traverse;
					break;
				case BuildPurpose.Table:
					flags |= ProjectFlags.Table;
					break;
				case BuildPurpose.Expand:
					flags |= ProjectFlags.Expand;
					break;
				default:
					throw new ArgumentOutOfRangeException();
			}

			if (_buildFlags.HasFlag(BuildFlags.ForMemberRoot))
				flags |= ProjectFlags.MemberRoot;

			if (_buildFlags.HasFlag(BuildFlags.ForSetProjection))
				flags |= ProjectFlags.ForSetProjection;

			return flags;
		}

		public ContextRefExpression? GetCacheRootContext(Expression expression)
		{
			return expression switch
			{
				MemberExpression { Expression: { } expr } =>
					GetCacheRootContext(expr),

				MethodCallExpression { IsQueryable: true } methodCallExpression =>
					GetCacheRootContext(methodCallExpression.Arguments[0]),

                ContextRefExpression { BuildContext: DefaultIfEmptyBuilder.DefaultIfEmptyContext } => null,
                _ => expression as ContextRefExpression,
			};
		}

		public ContextRefExpression? GetAggregationRootContext(Expression expression)
		{
			return expression switch
			{
				MemberExpression { Expression: { } expr } =>
					GetCacheRootContext(expr),

				MethodCallExpression { IsQueryable: true } methodCallExpression =>
					GetCacheRootContext(methodCallExpression.Arguments[0]),

				_ => expression as ContextRefExpression,
			};
		}

		[Conditional("DEBUG")]
		void DebugCacheHit(ExprCacheKey cacheKey, Expression translated)
		{
			//Debug.WriteLine($"Cache hit: {cacheKey.Expression} ({cacheKey.Flags}) => {translated}");
		}

		ExprCacheKey GetSqlCacheKey(Expression path)
		{
			if (FoundRoot == null)
				throw new InvalidOperationException("Called when root is not initialized.");

			return GetSqlCacheKey(path, FoundRoot.BuildContext.SelectQuery);
		}

		ExprCacheKey GetSqlCacheKey(Expression path, SelectQuery selectQuery)
		{
			return new ExprCacheKey(path, null, CurrentDescriptor, selectQuery, ProjectFlags.SQL, BuildReadsAsTheReader);
		}

		Expression RegisterTranslatedSql(Expression translated, Expression path)
		{
			if (FoundRoot is null)
				return translated;

			return RegisterTranslatedSql(FoundRoot.BuildContext.SelectQuery, translated, path);
		}

		static bool HasConstant(Expression expression)
		{
			return expression.Find(static e => e.NodeType == ExpressionType.Constant) != null;
		}

		Expression RegisterTranslatedSql(SelectQuery selectQuery, Expression translated, Expression path)
		{
			if (translated is not SqlPlaceholderExpression placeholder)
				return translated;

			if (Alias != null)
			{
				placeholder = placeholder.WithAlias(Alias);
			}

			translated = placeholder.WithTrackingPath(path);

			var cacheKey = GetSqlCacheKey(path, selectQuery);

			if (!(placeholder.Sql.HasParameter() && HasConstant(placeholder.Path)))
			{
				if (!_translationCache.ContainsKey(cacheKey))
					_translationCache.Add(cacheKey, translated);
			}

			return translated;
		}

		bool GetAlreadyTranslated(SelectQuery selectQuery, Expression path, [NotNullWhen(true)] out Expression? translated)
		{
			var cacheKey = GetSqlCacheKey(path, selectQuery);

			return GetAlreadyTranslated(cacheKey, out translated);
		}

		bool GetAlreadyTranslated(ExprCacheKey cacheKey, [NotNullWhen(true)] out Expression? translated)
		{
			if (!_translationCache.TryGetValue(cacheKey, out translated) && !TryGetBuiltAcrossTheReader(cacheKey, out translated))
				return false;

			if (cacheKey.Flags == ProjectFlags.SQL && _buildPurpose is BuildPurpose.Expression && SequenceHelper.HasError(translated))
			{
				// If we have error in translated expression, we should not use it.
				translated = null;
				return false;
			}

			DebugCacheHit(cacheKey, translated);
			return true;
		}

		[Conditional("DEBUG")]
		public void LogVisit(Expression node, [CallerMemberName] string callerName = "")
		{
			//Debug.WriteLine($"{callerName}: {_buildPurpose}, {_buildFlags}, {node}");
		}

		protected override Expression VisitLambda<T>(Expression<T> node)
		{
			var shouldProcess = _buildPurpose is BuildPurpose.Extract or BuildPurpose.Expand;

			if (!shouldProcess)
				return node;

			using (UsingColumnDescriptor(null))
			{
				var newNode = base.VisitLambda(node);

				FoundRoot = null;

				return newNode;
			}
		}

		protected override MemberAssignment VisitMemberAssignment(MemberAssignment node)
		{
			if (IsRootExpression())
				return node;

			var columnDescriptor = node.Member.DeclaringType != null
				? MappingSchema.GetEntityDescriptor(node.Member.DeclaringType).FindColumnDescriptor(node.Member)
				: CurrentDescriptor;

			using (UsingAlias(node.Member.Name))
			using (UsingColumnDescriptor(columnDescriptor))
			{
				var newNode = base.VisitMemberAssignment(node);

				if (newNode.Expression is SqlPlaceholderExpression { Alias: null } placeholder)
				{
					newNode = newNode.Update(placeholder.WithAlias(Alias));
				}

				return newNode;
			}
		}

		internal override SqlGenericConstructorExpression.Assignment VisitSqlGenericAssignment(SqlGenericConstructorExpression.Assignment assignment)
		{
			if (IsRootExpression())
				return assignment;

			var columnDescriptor = assignment.MemberInfo.DeclaringType != null
				? MappingSchema.GetEntityDescriptor(assignment.MemberInfo.DeclaringType).FindColumnDescriptor(assignment.MemberInfo)
				: CurrentDescriptor;

			using (UsingAlias(assignment.MemberInfo.Name))
			using (UsingColumnDescriptor(columnDescriptor))
			{
				if (BuildContext != null && IsSqlOrExpression())
				{
					if (TryConvertToSql(assignment.Expression, out var translated))
					{
						return assignment.WithExpression(Visit(translated));
					}
				}

				return base.VisitSqlGenericAssignment(assignment);
			}
		}

		protected override Expression VisitListInit(ListInitExpression node)
		{
			using (UsingDisableNew(node.NewExpression))
			{
				var newExpression = base.VisitListInit(node);
				FoundRoot = null;

				return newExpression;
			}
		}

		public override Expression VisitSqlGenericConstructorExpression(SqlGenericConstructorExpression node)
		{
			var newNode = base.VisitSqlGenericConstructorExpression(node);
			FoundRoot = null;

			if (!IsSame(newNode, node))
				return Visit(newNode);

			return node;
		}

		internal override SqlGenericConstructorExpression.Parameter VisitSqlGenericParameter(SqlGenericConstructorExpression.Parameter parameter)
		{
			var columnDescriptor = parameter.MemberInfo?.DeclaringType != null
				? MappingSchema.GetEntityDescriptor(parameter.MemberInfo.DeclaringType).FindColumnDescriptor(parameter.MemberInfo)
				: CurrentDescriptor;

			using (UsingAlias(parameter.MemberInfo?.Name ?? parameter.ParameterInfo.Name))
			using (UsingColumnDescriptor(columnDescriptor))
			{
				var newNode = base.VisitSqlGenericParameter(parameter);

				return newNode;
			}
		}

		protected override Expression VisitMethodCall(MethodCallExpression node)
		{
			// The argument of Sql.ToNullable / Sql.AsNullable asks for the NULL (BuildFlags.InsideNullableCast).
			if (IsSqlNullabilityMarker(node.Method) && !_buildFlags.HasFlag(BuildFlags.InsideNullableCast))
			{
				using (CombineBuildFlags(BuildFlags.InsideNullableCast))
				{
					return VisitMethodCall(node);
				}
			}

			LogVisit(node);

			if (_buildPurpose is BuildPurpose.Traverse)
			{
				var newNode = base.VisitMethodCall(node);
				FoundRoot = null;
				return newNode;
			}

			// A stream part of an explicit query batch is loaded as a streamed eager load; one that the client could evaluate
			// is left to the marker's body, which refuses it.
			if (_buildPurpose is BuildPurpose.Expression && QueryBatchStreamMarker.IsMarker(node) && !Builder.CanBeEvaluatedOnClient(node))
			{
				// The batch writes both as constants (QueryBatchStreamMarker.MakePart).
				var stream = new QueryBatchStreamInfo(
					(int)((ConstantExpression)node.Arguments[1]).Value!,
					(bool)((ConstantExpression)node.Arguments[2]).Value!);

				return new SqlEagerLoadExpression(node.Arguments[0], null, stream, node.Type);
			}

			// A bare indexer arrives where a key is unwrapped of its conversion (OrderBy), and as an uncast projected read.
			if ((PivotExpander.IsCellGet(node) || PivotExpander.IsCellIndexer(node))
				&& TryGetPivotCellRead(node, node.Type, out var cellRead))
			{
				return cellRead;
			}

			if (node.Method.DeclaringType == typeof(Sql))
			{
				switch (node.Method.Name)
				{
					case nameof(Sql.Alias):
					{
						using (UsingAlias(Builder.EvaluateExpression<string>(node.Arguments[1])))
						{
							var translated = Visit(node.Arguments[0]);
							return RegisterTranslatedSql(translated, node);
						}
					}

					case nameof(Sql.Parameter) when IsSqlOrExpression():
					{
						using (CombineBuildFlags(BuildFlags.ForceParameter))
						{
							var translated = Visit(node.Arguments[0]);
							return RegisterTranslatedSql(translated, node);
						}
					}

					case nameof(Sql.Constant) when IsSqlOrExpression():
					{
						using (CombineBuildFlags(BuildFlags.ForceParameter))
						{
							if (!HandleValue(node.Arguments[0], out var translated))
								return node;

							if (translated is SqlPlaceholderExpression { Sql: SqlParameter sqlParameter })
								sqlParameter.IsQueryParameter = false;

							translated = RegisterTranslatedSql(translated, node);
							return translated;
						}
					}
				}
			}

			if (Builder.IsAssociation(node, out _))
			{
				Expression? root;

				if (node.Object != null)
				{
					root = BuildAssociationRoot(node.Object);
					if (!IsSame(root, node.Object))
					{
						return Visit(node.Update(root, node.Arguments));
					}
				}
				else
				{
					root = BuildAssociationRoot(node.Arguments[0]);
					if (!IsSame(root, node.Arguments[0]))
					{
						var newArguments = node.Arguments.ToArray();
						newArguments[0] = root;
						return Visit(node.Update(node.Object, newArguments));
					}
				}

				if (FoundRoot != null && FoundRoot.BuildContext.AutomaticAssociations)
				{
					var association = TryCreateAssociation(node, FoundRoot, BuildContext);
					if (!IsSame(association, node))
						return Visit(association);
				}
			}
			else
			{
				if (_buildPurpose is BuildPurpose.AggregationRoot or BuildPurpose.AssociationRoot)
					return node;

				// Predicate translation for boolean method calls. TryConvertPredicate gives a
				// user-registered MemberTranslator (issue #5347) the first shot — so a custom
				// Contains/Equals/etc. wins over the built-in predicate path — then falls back to
				// the built-in translation. Runs before HandleSubquery, so a predicate over a query
				// (`list.Contains(x)`) is translated as a predicate rather than as a subquery.
				// Only when SQL or an expression is asked for, or in Expand, which collects the keys of an
				// eager load: the key must be the predicate, not the columns it reads, which can be a
				// large-text column that SELECT DISTINCT refuses. Extract or SubQuery translating it would
				// decide, ahead of the context that owns the value, which query computes it (#6326).
				// Gated on `node.Type == typeof(bool)` so it doesn't pre-empt the
				// ConvertSingleExpression wrapper-unwrap (e.g. `Sql.ConvertTo<string>.From(...)`) in
				// the IsSqlOrExpression block below.
				if (node.Type == typeof(bool) && (IsSqlOrExpression() || _buildPurpose is BuildPurpose.Expand) && TryConvertPredicate(node, out var translatedPredicate))
					return Visit(translatedPredicate);

				if (HandleSubquery(node, out var translated))
					return Visit(translated);
			}

			if (IsSqlOrExpression() && BuildContext != null)
			{
				var exposed = Builder.ConvertSingleExpression(node);

				if (!IsSame(exposed, node))
				{
					var translatedExposed = Visit(exposed);
					if (SequenceHelper.HasError(translatedExposed))
						return node;
					return translatedExposed;
				}

				// Honor PreferClientCalculation only for a mapped function that carries an [Expression] attribute
				// (MappedFunctionAllowsClientCalculation). Functions like Sql.ToNullable deliberately carry no attribute and
				// are translated server-side by SqlFunctionsMemberTranslatorBase, so they fail the check and keep translating;
				// structural LINQ methods (aggregates) likewise have no attribute and translate as usual.
				if (!PreferClientCalculation(node) || !MappedFunctionAllowsClientCalculation(node.Method))
				{
					if (TranslateMember(BuildContext, node, out var translatedMember) && !DeclinedForSetProjection(node, translatedMember))
					{
						return Visit(translatedMember);
					}

					if (HandleExtension(BuildContext, node, out translatedMember))
					{
						return Visit(translatedMember);
					}
				}

				if (HandleValue(node, out var translated))
				{
					translated = RegisterTranslatedSql(translated, node);
					return Visit(translated);
				}

				// An interpolated string reaches here as string.Format, which is translated inline rather than by a member
				// translator, so the option is applied at the call site.
				if (!PreferClientCalculation(node) && HandleStringFormat(node, out var translatedFormat))
					return Visit(translatedFormat);

				if (node.Type == typeof(bool) && TryConvertPredicate(node, out var translatedPredicate))
					return Visit(translatedPredicate);
			}

			if (HandleSqlRelated(node, out var translatedSqlRelated))
				return translatedSqlRelated;

			if (_buildPurpose is BuildPurpose.Sql || _buildFlags.HasFlag(BuildFlags.ForSetProjection))
			{
				var generic = Builder.ParseGenericConstructor(node, ProjectFlags.SQL, CurrentDescriptor);
				if (!IsSame(generic, node))
					return Visit(generic);
			}

			if (_buildPurpose is BuildPurpose.Expression or BuildPurpose.Traverse or BuildPurpose.Expand or BuildPurpose.Extract or BuildPurpose.SubQuery)
			{
				var newNode = base.VisitMethodCall(node);
				FoundRoot = null;
				return newNode;
			}

			FoundRoot = null;
			return node;
		}

		protected override Expression VisitNewArray(NewArrayExpression node)
		{
			if (IsSqlOrExpression())
			{
				if (HandleValue(node, out var translated))
					return Visit(translated);
			}

			var newNode = base.VisitNewArray(node);
			FoundRoot = null;
			return newNode;
		}

		protected override Expression VisitNew(NewExpression node)
		{
			LogVisit(node);

			if (IsSqlOrExpression())
			{
				if (TranslateMember(BuildContext, node, out var translatedMember))
					return Visit(translatedMember);

				if (!ReferenceEquals(_disableNew, node))
				{
					if (HandleValue(node, out var translated))
						return Visit(translated);

					if (HandleSqlRelated(node, out translated))
						return Visit(translated);

					if (_buildPurpose is BuildPurpose.Sql || _buildFlags.HasFlag(BuildFlags.ForSetProjection))
					{
						var generic = Builder.ParseGenericConstructor(node, ProjectFlags.SQL, CurrentDescriptor);
						if (!IsSame(generic, node))
							return Visit(generic);
					}

					if (HandleAsParameter(node, out translated))
						return Visit(translated);
				}
			}

			if (IsRootExpression())
				return node;

			using var saveDescriptor = UsingColumnDescriptor(null);

			FoundRoot = null;

			if (node.Members?.Count > 0)
			{
				Expression[]? newArguments = null;
				for (int i = 0, n = node.Members.Count; i < n; i++)
				{
					var memberInfo   = node.Members[i];

					using var saveAlias = UsingAlias(memberInfo.Name);

					var nodeArgument = node.Arguments[i];
					var newArgument  = Visit(nodeArgument);

					if (newArguments != null)
					{
						newArguments[i] = newArgument;
					}
					else if (!ReferenceEquals(newArgument, nodeArgument))
					{
						newArguments = new Expression[n];
						for (int j = 0; j < i; j++)
						{
							newArguments[j] = node.Arguments[j];
						}

						newArguments[i] = newArgument;
					}
				}

				if (newArguments != null)
				{
					var newNode = node.Update(newArguments);
					return newNode;
				}

				return node;
			}

			return base.VisitNew(node);
		}

		protected override Expression VisitMemberInit(MemberInitExpression node)
		{
			if (HasDynamicColumnBinding(node))
			{
				// Construction would otherwise drop the dynamic assignments silently.
				if (MappingSchema.GetEntityDescriptor(node.Type).DynamicColumnSetter == null)
					throw new LinqToDBException(string.Format(CultureInfo.InvariantCulture, ErrorHelper.DynamicColumns.Error_NoDynamicColumnsStore, node.Type.DisplayName(fullName: false)));

				// A dynamic column has no real setter, so the raw MemberInit compiles to invalid IL; the generic
				// constructor writes it through the type's dynamic-columns store.
				if (_buildPurpose is BuildPurpose.Expression)
					return Visit(new SqlGenericConstructorExpression(node).WithMappingSchema(MappingSchema));
			}

			if (_buildPurpose is BuildPurpose.Sql)
			{
				if (HandleValue(node, out var translated))
					return Visit(translated);

				if (HandleSqlRelated(node, out translated))
					return Visit(translated);

				using (UsingColumnDescriptor(null))
				{
					var generic = Builder.ParseGenericConstructor(node, ProjectFlags.SQL, CurrentDescriptor);
					if (!IsSame(generic, node))
						return Visit(generic);
				}
			}

			using var saveDescriptor = UsingColumnDescriptor(null);

			Expression newExpression;
			using (UsingDisableNew(node.NewExpression))
			using (UsingAlias(null))
			{
				newExpression = base.VisitMemberInit(node);
			}

			if (!IsSame(newExpression, node))
				return Visit(newExpression);

			return newExpression;
		}

		static bool HasDynamicColumnBinding(MemberInitExpression node)
		{
			foreach (var binding in node.Bindings)
			{
				if (binding.Member.IsDynamicColumnProperty)
					return true;
			}

			return false;
		}

		protected override Expression VisitSwitch(SwitchExpression node)
		{
			if (_buildPurpose is not BuildPurpose.Sql)
				return base.VisitSwitch(node);

			var hasDefaultPart =
				node.DefaultBody == null
				|| node.DefaultBody is not UnaryExpression
				{
					NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked,
					Operand : MethodCallExpression { Method: var m },
				}
				|| m != ConvertBuilder.DefaultConverter;

			var ps     = new ISqlExpression[node.Cases.Count * 2 + (hasDefaultPart? 1 : 0)];
			var svExpr = Visit(node.SwitchValue);

			if (svExpr is not SqlPlaceholderExpression svPlaceholder)
				return base.VisitSwitch(node);

			var sv = svPlaceholder.Sql;

			for (var i = 0; i < node.Cases.Count; i++)
			{
				var sc = new SqlSearchCondition(true);
				foreach (var testValue in node.Cases[i].TestValues)
				{
					var testValueExpr = Visit(testValue);
					if (testValueExpr is not SqlPlaceholderExpression { Sql: var sql })
						return base.VisitSwitch(node);

					sc.Add(new SqlPredicate.ExprExpr(sv, SqlPredicate.Operator.Equal, sql, DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeClr ? true : null));
				}

				ps[i * 2] = sc;

				var caseExpr = Visit(node.Cases[i].Body);
				if (caseExpr is not SqlPlaceholderExpression casePlaceholder)
					return base.VisitSwitch(node);

				ps[i * 2 + 1] = casePlaceholder.Sql;
			}

			if (hasDefaultPart)
			{
				var defaultExpr = Visit(node.DefaultBody!);
				if (defaultExpr is not SqlPlaceholderExpression defaultPlaceholder)
					return base.VisitSwitch(node);

				ps[^1] = defaultPlaceholder.Sql;
			}

			//TODO: Convert everything to SqlSimpleCaseExpression
			var cases = new List<SqlCaseExpression.CaseItem>(ps.Length);

			for (var i = 0; i < ps.Length; i += 2)
			{
				var caseExpr = ps[i];
				var value    = ps[i + 1];

				if (caseExpr is not SqlSearchCondition sc)
					return base.VisitSwitch(node);

				cases.Add(new SqlCaseExpression.CaseItem(sc, value));
			}

			ISqlExpression? defaultExpression = null;

			if (hasDefaultPart)
				defaultExpression = ps[^1];

			var caseExpression = new SqlCaseExpression(MappingSchema.GetDataType(node.Type).Type, cases, defaultExpression);

			return CreatePlaceholder(caseExpression, node);
		}

		public override Expression VisitChangeTypeExpression(ChangeTypeExpression node)
		{
			if (_buildPurpose is not BuildPurpose.Sql)
				return base.VisitChangeTypeExpression(node);

			var translated = Visit(node.Expression);

			if (IsSame(translated, node.Expression))
				return base.VisitChangeTypeExpression(node);

			if (translated is not SqlPlaceholderExpression sqlPlaceholder)
				return node.Update(translated);

			var dbDataType = CurrentDescriptor?.MemberType == translated.Type
				? CurrentDescriptor.GetDbDataType(true)
				: MappingSchema.GetDbDataType(node.Type);

			var sql = new SqlCastExpression(sqlPlaceholder.Sql, dbDataType, null);

			return Visit(CreatePlaceholder(sql, node));
		}

		protected override Expression VisitInvocation(InvocationExpression node)
		{
			if (IsSqlOrExpression() && HandleValue(node, out var translated))
				return Visit(translated);

			return base.VisitInvocation(node);
		}

		public bool HandleExtension(IBuildContext context, Expression expr, [NotNullWhen(true)] out Expression? translated)
		{
			// Handling ExpressionAttribute
			//
			if (expr
			    is MethodCallExpression
			    or MemberExpression
			    or UnaryExpression
			    or BinaryExpression)
			{
				var memberInfo = expr switch
				{
					MethodCallExpression { Method: { } method } => method,
					MemberExpression     { Member: { } member } => member,
					UnaryExpression      { Method: { } method } => method,
					BinaryExpression     { Method: { } method } => method,
					_                                           => throw new InvalidOperationException("Should be impossible"),
				};

				var isServerSideOnly = memberInfo.IsServerSideOnly(MappingSchema);
				var attribute        = memberInfo.GetExpressionAttribute(MappingSchema);

				if (attribute != null)
				{
					// prevent to handling it here
					var converted = Builder.ConvertSingleExpression(expr);
					if (!IsSame(converted, expr))
					{
						translated = null;
						return false;
					}

					if (!isServerSideOnly && !attribute.PreferServerSide && Builder.CanBeEvaluatedOnClient(expr))
					{
						attribute  = null;
						translated = null;
						return false;
					}

					translated = ConvertExtension(attribute, context, expr, isServerSideOnly);

					if (translated is not SqlPlaceholderExpression placeholder)
					{
						if (isServerSideOnly)
						{
							translated = SqlErrorExpression.EnsureError(translated);
							return true;
						}

						translated = null;
						return false;
					}

					return !IsSame(translated, expr);
				}
			}

			translated = null;
			return false;
		}

		public Expression ConvertExtension(Sql.ExpressionAttribute attr, IBuildContext context, Expression expr, bool isServerSideOnly)
		{
			// An extension chain learns whether it is an aggregate or a window function only once its arguments are
			// converted, so every chain is taken for a function of a set.
			var isSetFunction = attr is Sql.ExtensionAttribute || attr.IsAggregate || attr.IsWindowFunction;

			// A server-side-only call stays in SQL whatever the option, so its arguments keep SQL's NULL for its own NULL
			// handling. A pass-through has none: its argument is the projection's own value.
			var isPassThrough = IsIdentityTemplate(attr) || IsPassThroughCall(attr, expr);
			var keepsSqlNull  = (isSetFunction || isServerSideOnly) && !isPassThrough;

			var argumentFlags = keepsSqlNull ? _buildFlags & ~BuildFlags.ValueOfProjection : _buildFlags;

			using var saveFlags = UsingBuildFlags(isPassThrough ? argumentFlags : WithFunctionArgument(expr, IsSetFunctionCall(expr), argumentFlags));

			var argumentsAreOperands = !keepsSqlNull && !isPassThrough;

			var rootContext     = context;
			var rootSelectQuery = context.SelectQuery;

			// Over a grouping, a function of its rows is an aggregate, while a function of the values it reads - a key, an
			// aggregate's result - is calculated where those values are read. Not marked as one, a call is taken for a function of
			// the rows when it is a function of a set (above), takes the rows (a sequence or a per-row lambda) or takes nothing at
			// all: a raw SQL aggregate such as COUNT(*).
			var readsGroupRows = isSetFunction || IsSetFunctionCall(expr) || !HasArguments(expr);

			var root = GetAggregationRootContext(expr);
			if (root != null)
			{
				rootContext = root.BuildContext;
			}
			else
			{
				var findAggregationRoot = attr.IsAggregate || attr.IsWindowFunction;

				if (!findAggregationRoot)
				{
					// handling old stuff of backward compatibility
					var current = context;
					while (true)
					{
						if (current is SelectContext { InnerContext: SubQueryContext { IsSelectWrapper: true } } selectContext)
						{
							current = selectContext.InnerContext;
						}
						else if (current is SubQueryContext { IsSelectWrapper: true } subQuery)
						{
							current = subQuery.SubQuery;
						}
						else if (current is GroupByBuilder.GroupByContext)
						{
							findAggregationRoot = readsGroupRows;
							break;
						}
						else
							break;
					}
				}

				if (findAggregationRoot)
				{
					if (expr is MethodCallExpression { Method.IsStatic: true, Arguments: [ContextRefExpression contextRef, ..] })
					{
						rootContext = contextRef.BuildContext;
					}

					_ = BuildAggregationRoot(new ContextRefExpression(rootContext.ElementType, rootContext));
					if (FoundRoot != null)
					{
						rootContext = FoundRoot.BuildContext;
					}
				}
			}

			// A function of the grouping's rows is calculated by the GROUP BY query, and its arguments are nested up to that query:
			// nested up to the grouping's own query, which reads the GROUP BY query as a subquery, an argument would be a column of
			// the GROUP BY query read from inside it. A per-row lambda reads a row of the grouping, not the grouping, so its
			// parameter is the grouping's element, while its body is built in the GROUP BY query: built in the element's query, a
			// key it reads would be a column of the GROUP BY query read from inside the element's subquery. An argument reads the
			// grouping itself, not a context above it: read through one, a key is a column of the GROUP BY query.
			SelectQuery?                   argumentsQuery = null;
			GroupByBuilder.GroupByContext? grouping       = null;

			if (readsGroupRows && rootContext is GroupByBuilder.GroupByContext groupBy)
			{
				rootSelectQuery = groupBy.SubQuery.SelectQuery;
				argumentsQuery  = rootSelectQuery;
				grouping        = groupBy;
			}

			Expression           transformed;
			HashSet<Expression>? translatedToSql = null;

			if (GetAlreadyTranslated(rootSelectQuery, expr, out var translated))
			{
				// Equal expression was already translated for this query, so its values are registered by that translation.
				transformed = translated;
			}
			else
			{
				translatedToSql = new HashSet<Expression>(Utils.ObjectReferenceEqualityComparer<Expression>.Default);

				transformed = attr.GetExpression((buildVisitor: this, context: rootContext, argumentsQuery, grouping, translatedToSql, argumentsAreOperands),
					Builder.DataContext,
					Builder,
					rootSelectQuery,
					expr,
					static (context, e, descriptor, inline) =>
					{
						var argumentContext = context.context;
						var argument        = e;

						if (context.grouping != null)
						{
							argument = context.buildVisitor.ReadGroupingDirectly(argument, context.grouping);

							if (argument.UnwrapConvertToObject().Unwrap() is LambdaExpression lambda)
							{
								argument        = lambda.GetBody(new ContextRefExpression(lambda.Parameters[0].Type, context.grouping.Element));
								argumentContext = context.grouping.SubQuery;
							}
						}

						var result = context.buildVisitor.ConvertToExtensionSql(argumentContext, argument, descriptor, inline, context.argumentsQuery);

						if (result is SqlPlaceholderExpression placeholder)
						{
							if (context.buildVisitor.IsStoredEnumArgument(e, placeholder))
								return SqlErrorExpression.EnsureError(e);

							context.translatedToSql.Add(e);

							if (context.argumentsAreOperands)
								result = context.buildVisitor.ReadAsTheReaderReads(e, placeholder);
						}

						return result;
					});
			}

			if (transformed is SqlPlaceholderExpression placeholder)
			{
				if (translatedToSql != null)
					Builder.RegisterExtensionAccessors(expr, translatedToSql);

				placeholder = placeholder.WithSql(Builder.PosProcessCustomExpression(placeholder.Sql, NullabilityContext.GetContext(placeholder.SelectQuery)));
				placeholder = placeholder.WithPath(expr);

				if (placeholder.Type == typeof(bool) && attr.IsPredicate)
				{
					if (placeholder.Sql is not ISqlPredicate)
					{
						var predicate       = ConvertExpressionToPredicate(placeholder.Sql);
						var searchCondition = new SqlSearchCondition().Add(predicate);
						placeholder = placeholder.WithSql(searchCondition);
					}
				}

				placeholder = (SqlPlaceholderExpression)RegisterTranslatedSql(rootSelectQuery, placeholder, expr);

				return placeholder;
			}

			if (isServerSideOnly)
			{
				return transformed switch
				{
					SqlErrorExpression errorExpr => SqlErrorExpression.EnsureError(errorExpr, expr.Type),
					_                            => SqlErrorExpression.EnsureError(expr,      expr.Type),
				};
			}

			return expr;
		}

		/// <summary>
		/// Replaces a reference to <paramref name="grouping"/> through the contexts above it with a reference to the grouping.
		/// A member of a projection that holds the grouping (<c>let</c>) is such a reference too. Not resolved as the aggregation
		/// root is: that ignores what a projection returns, so a projection over the grouping would be taken for the grouping.
		/// </summary>
		Expression ReadGroupingDirectly(Expression expression, GroupByBuilder.GroupByContext grouping)
		{
			var saveRoot = FoundRoot;

			var result = expression.Transform((buildVisitor: this, grouping), static (context, e) =>
			{
				if (e is ContextRefExpression or MemberExpression
					&& typeof(IGrouping<,>).IsSameOrParentOf(e.Type)
					&& context.buildVisitor.IsReferenceTo(e, context.grouping))
				{
					return new ContextRefExpression(e.Type, context.grouping);
				}

				return e;
			});

			FoundRoot = saveRoot;

			return result;
		}

		bool IsReferenceTo(Expression expression, IBuildContext target)
		{
			var resolved = BuildExpression(expression, BuildPurpose.Traverse);

			// Distinct stops the traversal, but its row is still the row it reads
			while (resolved is ContextRefExpression { BuildContext: PassThroughContext passThrough } reference)
				resolved = BuildExpression(reference.WithContext(passThrough.Context), BuildPurpose.Traverse);

			return resolved is ContextRefExpression { BuildContext: var context } && context == target;
		}

		/// <param name="nestUpTo">The query the converted argument is nested up to; <paramref name="context"/>'s query when <see langword="null"/>.</param>
		public Expression ConvertToExtensionSql(IBuildContext context, Expression expression, ColumnDescriptor? columnDescriptor, bool? inlineParameters, SelectQuery? nestUpTo = null)
		{
			var nestingQuery        = nestUpTo ?? context.SelectQuery;
			var translationModifier = context.TranslationModifier;
			if (inlineParameters == true)
				translationModifier = translationModifier.WithInlineParameters(true);

			Builder.PushTranslationModifier(translationModifier, true);

			using var saveFlags      = UsingBuildFlags(_buildFlags | BuildFlags.ForExtension);
			using var saveDescriptor = UsingColumnDescriptor(columnDescriptor);
			try
			{
				expression = expression.UnwrapConvertToObject();
				var unwrapped = expression.Unwrap();

				if (unwrapped is LambdaExpression lambda)
				{
					var contextRefExpression = new ContextRefExpression(lambda.Parameters[0].Type, context);

					var body = lambda.GetBody(contextRefExpression);

					return Builder.UpdateNesting(nestingQuery, BuildExpression(context, body, BuildPurpose.Sql));
				}

				if (unwrapped is ContextRefExpression contextRef)
				{
					contextRef = contextRef.WithType(contextRef.BuildContext.ElementType);

					var result = BuildSqlExpression(contextRef.BuildContext, contextRef);

					if (result is SqlPlaceholderExpression placeholder)
					{
						if (result.Type != expression.Type)
						{
							result = placeholder.WithType(expression.Type);
						}

						result = Builder.UpdateNesting(nestingQuery, result);

						return result;
					}

					if (HandleTableContextForExtension(expression, out var translated))
						return translated;
				}
				else
				{
					var converted = Builder.UpdateNesting(nestingQuery, BuildExpression(context, expression, BuildPurpose.Sql));

					if (converted is SqlPlaceholderExpression or SqlErrorExpression)
					{
						return converted;
					}

					if (HandleTableContextForExtension(expression, out var translated))
						return translated;

					// Weird case, see Stuff2 test
					if (!Builder.CanBeEvaluatedOnClient(expression))
					{
						var buildResult = Builder.TryBuildSequence(new BuildInfo(context, expression, new SelectQuery()));
						if (buildResult.BuildContext != null)
						{
							unwrapped = new ContextRefExpression(buildResult.BuildContext.ElementType, buildResult.BuildContext);
							var result = BuildSqlExpression(buildResult.BuildContext, unwrapped);

							if (result is SqlPlaceholderExpression { SelectQuery: not null } placeholder)
							{
								_ = Builder.ToColumns(placeholder.SelectQuery, placeholder);

								return ExpressionBuilder.CreatePlaceholder(context, placeholder.SelectQuery, unwrapped);
							}
						}
					}
				}

				return expression;
			}
			finally
			{
				Builder.PopTranslationModifier();
			}
		}

		bool HandleTableContextForExtension(Expression expr, [NotNullWhen(true)] out Expression? translated)
		{
			var table = SequenceHelper.GetTableOrCteContext(Builder, expr);
			if (table != null)
			{
				var allPlaceholder = CreatePlaceholder(table.NamedTable.All, expr);
				translated = allPlaceholder;
				return true;
			}

			translated = null;
			return false;
		}

		protected override Expression VisitMember(MemberExpression node)
		{
			Expression? result;
			LogVisit(node);

			if (_buildPurpose is BuildPurpose.Expand)
			{
				if (!HasContextReferenceOrSql(node))
					return node;
			}

			FoundRoot = null;
			if (node.Expression != null)
			{
				result = HandleRoot(node);
				if (result != null)
					return result;
			}
			else
			{
				FoundRoot = null;
			}

			using var saveAlias = UsingAlias(node.Member.Name);

			var context = FoundRoot;

			if (node.Expression != null)
			{
				result = HandleNullableT(node);
				if (result != null)
					return result;
			}

			if (context != null)
			{
				if (_buildPurpose is BuildPurpose.Expression or BuildPurpose.Sql)
				{
					var exprCacheKey = GetSqlCacheKey(node);
					if (GetAlreadyTranslated(exprCacheKey, out var alreadyTranslated))
					{
						return Visit(alreadyTranslated);
					}
				}

				// Should be called before any other checks. SetOperationContext, TableLikeQueryContext, CteContext may intercept this call
				//
				var translated = MakeWithCache(context.BuildContext, node);
				if (!IsSame(translated, node) && translated is not SqlErrorExpression)
				{
					if (translated is DefaultValueExpression defaultValue
						&& (_buildPurpose is BuildPurpose.Expression || defaultValue.MappingSchema == null))
					{
						// skip DefaultValueExpression when:
						// - in expression mode (projection is wrong, will retry via HandleMember)
						// - MappingSchema is null (unresolved member on terminal expression, e.g., .Length on UnionAll column)
					}
					else
					{
						translated = RegisterTranslatedSql(translated, node);

						translated = Visit(translated);
						return translated;
					}
				}

				if (_buildPurpose is BuildPurpose.Traverse)
					return node;

				if (Builder.IsAssociation(node, out _))
				{
					result = HandleAssociation(node, context);
					if (result != null)
						return result;
				}

				if (_buildPurpose is BuildPurpose.Sql or BuildPurpose.Root && translated is SqlErrorExpression error)
					return error.WithType(node.Type);
			}

			if (BuildContext != null && _buildPurpose is BuildPurpose.Sql or BuildPurpose.Expression)
			{
				result = HandleMember(node, context);
				if (result != null)
					return result;
			}

			if (_buildPurpose is BuildPurpose.Expression && node.Expression != null)
			{
				return base.VisitMember(node);
			}

			return node;

			Expression? HandleNullableT(MemberExpression node)
			{
				if (node.Member.IsNullableValueMember())
				{
					var translatedExpr = Visit(node.Expression);

					return translatedExpr switch
					{
						SqlPlaceholderExpression placeholder => Visit(placeholder.WithType(node.Type)),
						_                                    => node.Update(translatedExpr),
					};
				}

				if (node.Member.IsNullableHasValueMember())
				{
					var saveRoot       = FoundRoot;
					var translatedExpr = Visit(node.Expression);

					if (translatedExpr is SqlPlaceholderExpression)
					{
						var hasValue = SequenceHelper.MakeNotNullCondition(translatedExpr);
						return Visit(hasValue);
					}

					// The inner expression didn't resolve to SQL (e.g. an unbound projected member that folds
					// to null). The Visit above cleared FoundRoot; restore it — as MakeWithCache does around its
					// sub-translation — so the caller stays consistent with the root it captured. Without this,
					// GetSqlCacheKey reads a null FoundRoot and throws "Called when root is not initialized.";
					// with it, HasValue resolves to "false" downstream as for a null member. (#5575)
					FoundRoot = saveRoot;
				}

				return null;
			}

			Expression? HandleAssociation(MemberExpression node, ContextRefExpression context)
			{
				Expression associationRoot;
				using (UsingBuildPurpose(BuildPurpose.AssociationRoot))
				{
					associationRoot = MakeWithCache(context.BuildContext, node);
				}

				if (!IsSame(associationRoot, node) && associationRoot is not SqlErrorExpression)
				{
					return Visit(associationRoot);
				}

				if (node.Expression != null)
				{
					var testExpression = UnwrapExpressionForAssociation(node.Expression);

					if (testExpression is ContextRefExpression { BuildContext.AutomaticAssociations: true })
					{
						var association = TryCreateAssociation(node, context, BuildContext);
						if (!IsSame(association, node))
							return Visit(association);
					}
				}

				return null;
			}

			Expression? HandleRoot(MemberExpression node)
			{
				Expression root;
				using (CombineBuildFlags(BuildFlags.ForMemberRoot))
				{
					root = _buildPurpose is BuildPurpose.Expression or BuildPurpose.Sql or BuildPurpose.SubQuery or BuildPurpose.Extract or BuildPurpose.Table
						? BuildRoot(node.Expression!)
						: Visit(node.Expression!);

					if (root is ParameterExpression)
						return node;
				}

				if (!IsSame(root, node.Expression!))
				{
					if (root is not (SqlErrorExpression or MethodCallExpression or SqlGenericConstructorExpression or SqlPlaceholderExpression))
					{
						// Dropping the member and continuing with the root alone is only valid while the member
						// cannot survive the type change. When the resolved root is a subtype of the member's
						// declaring type the member is still reachable, and it is the member path that carries
						// the answer: TableContext maps a member access onto the table that owns the column.
						// Dropping it there asks the whole-entity question instead, which a projection over
						// several sources cannot answer.
						//
						// Scoped to Table on purpose: AggregationRoot keeps the unconditional drop. It resolves
						// its root through Visit rather than BuildRoot (above), so it stays in its own purpose,
						// and no test exercises a type change there - note that VisitContextRefExpression bails
						// out on a root type change for BuildPurpose.Root only, so it is not ruled out by
						// construction.
						if (root.Type != node.Expression!.Type
							&& (_buildPurpose is BuildPurpose.AggregationRoot
								|| (_buildPurpose is BuildPurpose.Table && node.Member.DeclaringType?.IsSameOrParentOf(root.Type) != true)))
						{
							return Visit(root);
						}

						var updated = node.Update(root);
						var visited = Visit(updated);
						if (visited is SqlPlaceholderExpression placeholder)
						{
							visited = placeholder.WithTrackingPath(updated);
						}

						return visited;
					}

					if (root is SqlErrorExpression error)
					{
						FoundRoot = null;
						return error.WithType(node.Type);
					}
				}

				return null;
			}

			Expression? HandleMember(MemberExpression node, ContextRefExpression? context)
			{
				var rootContext = context?.BuildContext ?? BuildContext!;
				var cacheKey    = new ExprCacheKey(node, null, CurrentDescriptor, rootContext.SelectQuery, ProjectFlags.SQL, BuildReadsAsTheReader);

				if (GetAlreadyTranslated(cacheKey, out var translatedLocal))
					return translatedLocal;

				if (TranslateMember(BuildContext, memberExpression: node, translated: out translatedLocal)
					&& !DeclinedForSetProjection(node, translatedLocal))
				{
					translatedLocal = RegisterTranslatedSql(translatedLocal, node);

					if (!_translationCache.ContainsKey(cacheKey))
						_translationCache[cacheKey] = translatedLocal;

					return Visit(translatedLocal);
				}

				if (HandleValue(node, out var translated))
					return Visit(translated);

				if (HandleExtension(BuildContext, node, out translated))
					return Visit(translated);

				var exposed = Builder.ConvertSingleExpression(node);

				if (!IsSame(exposed, node))
				{
					var translatedExposed = Visit(exposed);
					if (SequenceHelper.HasError(translatedExposed))
						return node;
					return translatedExposed;
				}

				if (HandleSubquery(node, out translated))
					return Visit(translated);

				if (node.Expression is ContextRefExpression contextRef)
				{
					// Handling case when implementation of interface refers to ExpressionMethod
					if (contextRef is { ElementType.IsInterface: true, BuildContext: ITableContext tableContext } && tableContext.ObjectType != contextRef.ElementType)
					{
						var newMember = tableContext.ObjectType.GetImplementation(node.Member);
						if (newMember != null)
						{
							var newMemberAccess = Expression.MakeMemberAccess(contextRef.WithType(tableContext.ObjectType), newMember);
							return Visit(newMemberAccess);
						}
					}
				}

				return null;
			}
		}

		protected override Expression VisitParameter(ParameterExpression node)
		{
			FoundRoot = null;
			return base.VisitParameter(node);
		}

		static Expression UnwrapExpressionForAssociation(Expression expression)
		{
			var testExpression = expression.UnwrapConvert();
			if (testExpression.NodeType is ExpressionType.TypeAs or ExpressionType.Convert or ExpressionType.ConvertChecked)
			{
				var operand = ((UnaryExpression)testExpression).Operand;
				testExpression = UnwrapExpressionForAssociation(operand);
			}
			else if (testExpression is SqlDefaultIfEmptyExpression defaultIfEmpty)
			{
				testExpression = UnwrapExpressionForAssociation(defaultIfEmpty.InnerExpression);
			}

			return testExpression;
		}

		public CacheSnapshot CreateSnapshot()
		{
			return new CacheSnapshot(this);
		}

		public Expression TryCreateAssociation(Expression expression, ContextRefExpression rootContext, IBuildContext? forContext)
		{
			var associationDescriptor = Builder.GetAssociationDescriptor(expression, out var memberInfo);

			if (associationDescriptor == null || memberInfo == null)
				return expression;

			var associationRoot = rootContext;

			_associations ??= new(ExprCacheKey.SqlCacheKeyComparer);

			var cacheFlags = ProjectFlags.Root;

			var key = new ExprCacheKey(
				Builder.AssociationToRealization(expression),
				associationRoot.BuildContext,
				columnDescriptor: null,
				selectQuery: null,
				cacheFlags
			);

			if (_associations.TryGetValue(key, out var associationExpression))
			{
				return associationExpression;
			}

			LoadWithEntity? loadWith     = null;

			var   prevIsOuter = _buildFlags.HasFlag(BuildFlags.ForceOuter);
			bool? isOptional  = prevIsOuter ? true : null;

			if (rootContext.BuildContext.IsOptional)
				isOptional = true;

			var table = SequenceHelper.GetTableOrCteContext(rootContext.BuildContext);

			if (table != null)
			{
				table.LoadWithRoot ??= new();
				loadWith           =   table.LoadWithRoot;
				if (table.IsOptional)
					isOptional = true;
			}

			if (forContext?.IsOptional == true)
				isOptional = true;

			if (!associationDescriptor.IsList)
			{
				isOptional = isOptional == true || associationDescriptor.CanBeNull;
			}

			Expression? notNullCheck = null;
			if (isOptional == true && (associationDescriptor.IsList || associationDescriptor.CanBeNull))
			{
				var keys = BuildExpression(forContext, rootContext, BuildPurpose.Sql, BuildFlags.ForKeys);
				if (forContext != null)
				{
					notNullCheck = ExtractNotNullCheck(forContext, keys);
				}
			}

			var modifier = associationRoot.BuildContext.TranslationModifier;

			// If the parent rows are already narrowed to the association's declaring (derived) type via
			// OfType, the discriminator predicate is already applied — tell the association builder
			// to skip adding a redundant one.
			var parentExactType       = associationDescriptor.GetParentElementType();
			var parentAlreadyFiltered = (table as TableBuilder.TableContext)?.FilteredByOfType?.Exists(t => parentExactType.IsAssignableFrom(t)) == true;

			var association = AssociationHelper.BuildAssociationQuery(Builder, rootContext, memberInfo,
				associationDescriptor, notNullCheck, !associationDescriptor.IsList, modifier, loadWith, parentAlreadyFiltered, ref isOptional);

			associationExpression = association;

			var doNotBuild =
				associationDescriptor.IsList
				|| _buildPurpose is BuildPurpose.SubQuery or BuildPurpose.Extract or BuildPurpose.Expand or BuildPurpose.AggregationRoot;

			if (!doNotBuild)
			{
				// IsAssociation will force to create OuterApply instead of subquery. Handled in FirstSingleContext
				//
				var buildInfo = new BuildInfo(rootContext.BuildContext, association, new SelectQuery())
				{
					SourceCardinality = isOptional == true ? SourceCardinality.ZeroOrOne : SourceCardinality.One,
					IsAssociation     = true,
				};

				using var snapshot = CreateSnapshot();
				var       sequence = Builder.BuildSequence(buildInfo);

				if (!Builder.IsSupportedSubquery(rootContext.BuildContext, sequence, loadedSeparately: false, out var errorMessage))
				{
					sequence.Detach();
					return new SqlErrorExpression(expression, errorMessage, expression.Type, true);
				}

				snapshot.Accept();
				sequence.SetAlias(associationDescriptor.GenerateAlias());

				/*
				if (forContext != null)
					sequence = new ScopeContext(sequence, forContext);
					*/

				associationExpression = new ContextRefExpression(association.Type, sequence);
			}
			else
			{
				associationExpression = SqlAdjustTypeExpression.AdjustType(associationExpression, expression.Type, MappingSchema);
			}

			if (!doNotBuild)
				_associations.Add(key, associationExpression);

			return associationExpression;
		}

		Expression? ExtractNotNullCheck(IBuildContext context, Expression expr)
		{
			Expression? notNullPath = null;

			if (expr is SqlPlaceholderExpression placeholder)
			{
				notNullPath = placeholder.Path is not SqlPathExpression ? placeholder.Path : placeholder;
			}

			if (notNullPath == null)
			{
				List<Expression> expressions = new();
				if (!Builder.CollectNullCompareExpressions(context, expr, expressions) || expressions.Count == 0)
					return null;

				List<SqlPlaceholderExpression> placeholders = new(expressions.Count);

				foreach (var expression in expressions)
				{
					var predicateExpr = BuildExpression(context, expression, BuildPurpose.Sql);
					if (predicateExpr is SqlPlaceholderExpression current)
					{
						placeholders.Add(current);
					}
				}

				SqlPlaceholderExpression? anyPlaceholder = null;
				foreach (var p in placeholders)
				{
					if (p.Sql.CanBeNullable(NullabilityContext.NonQuery))
					{
						continue;
					}

					if (p.Path is not SqlPathExpression)
					{
						notNullPath = p.Path;
						break;
					}

					anyPlaceholder ??= p;
				}

				notNullPath ??= anyPlaceholder;
			}

			if (notNullPath == null)
			{
				return null;
			}

			if (!notNullPath.Type.IsNullableOrReferenceType)
			{
				notNullPath = Expression.Convert(notNullPath, typeof(Nullable<>).MakeGenericType(notNullPath.Type));
			}

			var notNullExpression = Expression.NotEqual(notNullPath, Expression.Constant(null, notNullPath.Type));

			return notNullExpression;
		}

		public override Expression VisitSqlDefaultIfEmptyExpression(SqlDefaultIfEmptyExpression node)
		{
			var innerExpression = Visit(node.InnerExpression);

			using var saveAlias = UsingAlias(null);

			if (_buildPurpose is BuildPurpose.Sql)
			{
				if (innerExpression is SqlPlaceholderExpression)
					return innerExpression;
			}

			if (innerExpression is SqlDefaultIfEmptyExpression defaultIfEmptyExpression)
			{
				var newNode = node.Update(defaultIfEmptyExpression.InnerExpression, defaultIfEmptyExpression.NotNullExpressions);
				return Visit(newNode);
			}

			if (_buildPurpose is BuildPurpose.Expression && _buildFlags.HasFlag(BuildFlags.ForceDefaultIfEmpty))
			{
				var notNull = node.NotNullExpressions.Select(n => Visit(n)).ToList();

				Expression testCondition;

				testCondition = notNull.Select(SequenceHelper.MakeNotNullCondition).Aggregate(Expression.AndAlso);
				testCondition = MarkerExpression.PreferClientSide(testCondition);

				var defaultValue  = new DefaultValueExpression(MappingSchema, innerExpression.Type, true);

				var condition = Expression.Condition(testCondition, innerExpression, defaultValue);

				return Visit(condition);
			}

			if ((_buildFlags.HasFlag(BuildFlags.ForMemberRoot) && _buildPurpose is BuildPurpose.Expand))
			{
				if (innerExpression is ContextRefExpression contextRef)
				{
					return Visit(contextRef);
				}
			}

			return node.Update(innerExpression, node.NotNullExpressions);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		bool IsSqlOrExpression()
		{
			return _buildPurpose is BuildPurpose.Sql or BuildPurpose.Expression;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		bool IsRootExpression()
		{
			return _buildPurpose is BuildPurpose.Root or BuildPurpose.Table or BuildPurpose.AggregationRoot or BuildPurpose.AssociationRoot;
		}

		protected override Expression VisitConditional(ConditionalExpression node)
		{
#if DEBUG
			Debug.WriteLine($"VisitConditional {_buildPurpose}, {_buildFlags}, {node}");
#endif

			if (_buildPurpose is BuildPurpose.Root or BuildPurpose.AssociationRoot or BuildPurpose.AggregationRoot)
				return node;

			if (!IsSqlOrExpression() || BuildContext == null)
			{
				var newNode = base.VisitConditional(node);
				FoundRoot = null;
				return newNode;
			}

			var optimized = OptimizeExpression(node);
			if (!IsSame(optimized, node))
				return Visit(optimized);

			{
				Expression test;

				// is scope correct here?
				using var saveFlags = CombineBuildFlags(BuildFlags.ForceOuter);

				using (UsingColumnDescriptor(null))
				using (UsingAlias(null))
				{
					test = Visit(node.Test);

					// The rewritten test has to be visited in the same scope as the original one: the descriptor/alias
					// suppression is what keeps a conditional from picking up the enclosing column's type (#5216).
					if (test.NodeType is ExpressionType.Equal or ExpressionType.NotEqual)
					{
						var binary = (BinaryExpression)test;
						if (HandleDefaultIfEmptyInBinary(binary.Left,  binary.Right, out var newTest) ||
						    HandleDefaultIfEmptyInBinary(binary.Right, binary.Left,  out newTest))
						{
							if (binary.NodeType == ExpressionType.Equal)
							{
								newTest = Expression.Not(newTest);
							}

							test = Visit(newTest);
						}
					}
				}

				var ifTrue  = Visit(node.IfTrue);
				var ifFalse = Visit(node.IfFalse);

				if (test is ConstantExpression { Value: bool boolValue })
				{
					return boolValue ? ifTrue : ifFalse;
				}

				if (test is SqlPlaceholderExpression registeredTest
					&& TryBuildRegisteredEnumConditional(node, registeredTest, ifTrue, ifFalse) is { } registeredConditional)
				{
					return registeredConditional;
				}

				// Deliberately not gated on BuildPurpose.Sql: under BuildPurpose.Expression such conditionals used to
				// be collapsed by the whole-expression conversion that ran before the children were visited, and
				// that call now runs after this fast path — on the original node, where it may no longer convert.
				if (test    is SqlPlaceholderExpression testPlaceholder  &&
				    ifTrue  is SqlPlaceholderExpression truePlaceholder  &&
				    ifFalse is SqlPlaceholderExpression falsePlaceholder &&
				    CanShareOneReading(truePlaceholder, falsePlaceholder))
				{
					testPlaceholder  = UpdateNesting(testPlaceholder);
					truePlaceholder  = UpdateNesting(truePlaceholder);
					falsePlaceholder = UpdateNesting(falsePlaceholder);

					return CreatePlaceholder(new SqlConditionExpression(ConvertExpressionToPredicate(testPlaceholder.Sql), truePlaceholder.Sql, falsePlaceholder.Sql), node);
				}

				var newNode = node.Update(test, ifTrue, ifFalse);

				// Whole-expression conversion is attempted only after the fast path above failed, so a conditional that
				// is already made of placeholders never pays for it. It must run on the original node: the visited
				// children may have been materialized client-side, and such a tree no longer converts to SQL.
				if (TryConvertToSql(node, out var sqlResult) && sqlResult is SqlPlaceholderExpression)
				{
					return sqlResult;
				}

				// Only the test needs a second pass. Visiting the arms can resolve an operand the test still holds
				// unfolded — a set-operation branch selector compares a column against a per-branch constant, and
				// leaving that comparison unresolved projects it as a column every branch of the set operation then
				// has to carry (IntervalTranslationTests.ConcatSurroundsADifferenceWithColumns).
				//
				// The arms must NOT be re-visited: they were just built, re-walking them is what compounds at every
				// nesting level, and it bought nothing — on the #5719 TPH repro re-visiting the whole conditional
				// cost 2.2x across 1960 re-visits that all returned an unchanged tree.
				if (!IsSame(newNode, node))
				{
					Expression revisitedTest;

					using (UsingColumnDescriptor(null))
					using (UsingAlias(null))
					{
						revisitedTest = Visit(newNode.Test);
					}

					if (!IsSame(revisitedTest, newNode.Test))
						newNode = newNode.Update(revisitedTest, newNode.IfTrue, newNode.IfFalse);
				}

				return newNode;
			}
		}

		// An arm reading a registered enum from its source enum's column stores the source's values, not the ordinals a value of the
		// registered enum is written as. One CASE holds one form: the other arms are written in the column's terms, or the
		// conditional is not built as one value. Read back, the CASE is read as the source enum and cast, as the column is.
		Expression? TryBuildRegisteredEnumConditional(ConditionalExpression node, SqlPlaceholderExpression test, Expression ifTrue, Expression ifFalse)
		{
			var rebuilt = false;

			if (!IsRegisteredEnumColumn(ifTrue, out var column, out var descriptor, out var sourceEnum)
				&& !IsRegisteredEnumColumn(ifFalse, out column, out descriptor, out sourceEnum))
			{
				// Read back, a registered cast arm is built as the client cast over its column, and the other arm as a value of its
				// own: a projection that has to be SQL (a Distinct derived table) then holds the client arm as a parameter column
				// typed by the registered enum's mapping alone. Built in the column's terms instead, the conditional is one CASE.
				// Only such SQL builds: a terminal projection keeps its client conditional, and a value the column's enum cannot
				// name (a wide or an unmapped literal) keeps the build it had.
				if ((_buildPurpose is not BuildPurpose.Sql && !_buildFlags.HasFlag(BuildFlags.ForSetProjection))
					|| (_buildPurpose is BuildPurpose.Sql && _buildFlags.HasFlag(BuildFlags.ForKeys)))
				{
					return null;
				}

				// Visiting the arms again compounds at every nesting level, so only a conditional that can hold a registered enum pays for it.
				if (!IsRegisteredEnum(node.Type.UnwrapNullableType()))
					return null;

				Expression keyTrue, keyFalse;

				using (UsingBuildPurpose(BuildPurpose.Sql))
				using (UsingComparedOperand())
				{
					keyTrue  = Builder.CanBeEvaluatedOnClient(node.IfTrue)  ? ifTrue  : Visit(node.IfTrue);
					keyFalse = Builder.CanBeEvaluatedOnClient(node.IfFalse) ? ifFalse : Visit(node.IfFalse);
				}

				if (!IsRegisteredEnumColumn(keyTrue, out column, out descriptor, out sourceEnum)
					&& !IsRegisteredEnumColumn(keyFalse, out column, out descriptor, out sourceEnum))
				{
					return null;
				}

				ifTrue  = keyTrue;
				ifFalse = keyFalse;
				rebuilt = true;
			}

			var nullable   = node.Type.IsNullableType;
			var sourceType = nullable ? sourceEnum.MakeNullable() : sourceEnum;

			// Rebuilt for reading, a literal the column's enum has no member for keeps the build it had too; compared, it is the source
			// enum's value of that number.
			if (CannotHoldValueBeside(descriptor, sourceEnum, nullable)
				|| (rebuilt && !(CanBeNamedBySource(node.IfTrue, sourceEnum) && CanBeNamedBySource(node.IfFalse, sourceEnum))))
			{
				return rebuilt ? null : node.Update(test, ifTrue, ifFalse);
			}

			if (RegisteredEnumArmInSourceTerms(node.IfTrue, ifTrue, column, descriptor, sourceEnum, nullable) is not { } trueArm
				|| RegisteredEnumArmInSourceTerms(node.IfFalse, ifFalse, column, descriptor, sourceEnum, nullable) is not { } falseArm
				|| !CanShareOneReading(trueArm, falseArm))
			{
				// Rebuilt for reading, the arms are the column's own terms: the conditional is left to the caller as it was built.
				return rebuilt ? null : node.Update(test, ifTrue, ifFalse);
			}

			test     = UpdateNesting(test);
			trueArm  = UpdateNesting(trueArm);
			falseArm = UpdateNesting(falseArm);

			var sql = new SqlConditionExpression(ConvertExpressionToPredicate(test.Sql), trueArm.Sql, falseArm.Sql);

			if (_buildPurpose is BuildPurpose.Sql && _buildFlags.HasFlag(BuildFlags.ForKeys))
				return CreatePlaceholder(sql, node);

			return Expression.Convert(CreatePlaceholder(sql, Expression.Convert(node, sourceType)), node.Type);
		}

		// A literal arm the column's enum has a member for, nested arms each: the CASE can hold it in the column's terms. A [Flags]
		// combination is no member of its own, so it keeps the build it had too.
		static bool CanBeNamedBySource(Expression arm, Type sourceEnum)
		{
			if (arm.UnwrapConvert() is ConditionalExpression conditional)
				return CanBeNamedBySource(conditional.IfTrue, sourceEnum) && CanBeNamedBySource(conditional.IfFalse, sourceEnum);

			if (arm.UnwrapConvert() is not ConstantExpression || arm.EvaluateExpression() is not { } value || !value.GetType().IsEnum)
				return true;

			return Enum.IsDefined(sourceEnum, Enum.ToObject(sourceEnum, value));
		}

		SqlPlaceholderExpression? RegisteredEnumArmInSourceTerms(Expression arm, Expression built, SqlPlaceholderExpression column, ColumnDescriptor descriptor, Type sourceEnum, bool nullable)
		{
			var sourceType = nullable ? sourceEnum.MakeNullable() : sourceEnum;

			if (IsRegisteredEnumColumn(built, out var armColumn, out var armDescriptor, out var armSource))
				return armSource == sourceEnum && !AreStoredDifferently(descriptor, armDescriptor, sourceEnum) ? armColumn.WithType(sourceType) : null;

			if (InSourceTerms(arm) is not { } sourceArm)
				return null;

			using (UsingBuildPurpose(BuildPurpose.Sql))
			using (UsingColumnDescriptorBeside(descriptor, column.Sql))
			{
				return Visit(sourceArm) as SqlPlaceholderExpression;
			}

			// A client value cast as C# casts it; a nested conditional arm by arm; the registered cast as its operand.
			Expression? InSourceTerms(Expression expression)
			{
				if (Builder.CanBeEvaluatedOnClient(expression))
					return CastRegisteredEnum(expression, sourceEnum, nullable);

				if (expression is ConditionalExpression conditional)
				{
					return InSourceTerms(conditional.IfTrue) is { } ifTrue && InSourceTerms(conditional.IfFalse) is { } ifFalse
						? Expression.Condition(conditional.Test, ifTrue, ifFalse, sourceType)
						: null;
				}

				if (TryGetRegisteredEnumCast(UnwrapLiftedEnumCast(expression), expression.Type, out var cast)
					&& cast.Operand.Type.UnwrapNullableType() == sourceEnum
					&& !AreStoredDifferently(descriptor, DescriptorOfColumn(cast.Operand), sourceEnum))
				{
					return cast.Operand.Type == sourceType ? cast.Operand : Expression.Convert(cast.Operand, sourceType);
				}

				return null;
			}
		}

		// (E)x read in x's terms: VisitUnary's pass-through under BuildFlags.ForKeys, or a projection of it. The placeholder is typed E,
		// E is registered onto x's enum by SetDefaultFromEnumType, and the column holds x's stored values.
		// The placeholder of a projected cast may carry the column's type; asType is then the type the expression was written as.
		bool IsRegisteredEnumColumn(
			Expression                                        expression,
			[NotNullWhen(true)] out SqlPlaceholderExpression? placeholder,
			[NotNullWhen(true)] out ColumnDescriptor?         descriptor,
			[NotNullWhen(true)] out Type?                     sourceEnum,
			Type?                                             asType = null)
		{
			placeholder = expression as SqlPlaceholderExpression;
			descriptor  = null;
			sourceEnum  = null;

			if (placeholder == null
				|| (asType ?? placeholder.Type).UnwrapNullableType() is not { IsEnum: true } targetEnum
				|| QueryHelper.GetColumnDescriptorForComparedValue(placeholder.Sql) is not { } columnDescriptor
				|| columnDescriptor.MemberType.UnwrapNullableType() is not { IsEnum: true } columnEnum
				|| columnEnum == targetEnum
				|| Converter.GetDefaultMappingFromEnumType(MappingSchema, targetEnum)?.UnwrapNullableType() != columnEnum
				|| QueryHelper.HasDataParameterConverter(MappingSchema, targetEnum))
			{
				placeholder = null;
				return false;
			}

			descriptor = columnDescriptor;
			sourceEnum = columnEnum;
			return true;
		}

		// Both sides are one enum converted to its number, or one is and the other is the literal C# writes an enum literal as.
		static bool IsEnumComparedAsNumber(Expression left, Expression right)
		{
			return IsEnumAsNumber(left, out var enumType)
				&& (IsEnumAsNumber(right, out var otherEnum) ? otherEnum == enumType : IsNumberOf(enumType, right))
				|| IsEnumAsNumber(right, out enumType) && IsNumberOf(enumType, left);

			static bool IsEnumAsNumber(Expression expression, [NotNullWhen(true)] out Type? enumType)
			{
				enumType = expression is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } number
					&& number.Operand.Type.UnwrapNullableType() is { IsEnum: true } operandEnum
						? operandEnum
						: null;

				return enumType != null;
			}

			// 1.4 is no member's number, and neither is a number the enum cannot hold.
			static bool IsNumberOf(Type enumType, Expression expression)
			{
				if (expression is not ConstantExpression constant)
					return false;

				if (constant.Value is not IConvertible value || value is Enum)
					return true;

				try
				{
					var number = Convert.ChangeType(value, Enum.GetUnderlyingType(enumType), CultureInfo.InvariantCulture);

					return Convert.ChangeType(number, value.GetType(), CultureInfo.InvariantCulture).Equals(value);
				}
				catch (Exception ex) when (ex is OverflowException or FormatException or InvalidCastException)
				{
					return false;
				}
			}
		}

		bool StoresOrdinals(ColumnDescriptor descriptor, Type sourceEnum)
		{
			return QueryHelper.StoresEnumNumbers(descriptor, sourceEnum);
		}

		// A registered enum's column compared with an SQL operand that holds E's ordinal and is converted by nothing: a number
		// retyped as E, (E)r.Id; a value of E projected by a derived table, built with no column beside it; or rows of E beside
		// a converted column.
		internal bool ComparesRegisteredEnumWithOrdinal(SqlPlaceholderExpression column, SqlPlaceholderExpression other, Type columnType, Type otherType)
		{
			if (!IsRegisteredEnumColumn(column, out _, out var descriptor, out var sourceEnum, columnType))
				return false;

			// Two registered columns, one holding the numbers and the other not (an S? column whose S? misses S's name default).
			if (IsRegisteredEnumColumn(other, out _, out var otherRegistered, out var otherSource, otherType))
				return StoresOrdinals(descriptor, sourceEnum) != StoresOrdinals(otherRegistered, otherSource);

			if (StoresOrdinals(descriptor, sourceEnum)
				|| QueryHelper.UnwrapNullablity(other.Sql) is SqlParameter or SqlValue)
			{
				return false;
			}

			if (QueryHelper.GetDbDataType(other.Sql, MappingSchema).SystemType.UnwrapNullableType() is { IsEnum: false } otherSqlType && otherSqlType.IsNumberType)
				return true;

			var projected = other.Sql;
			while (projected is SqlColumn { Expression: var columnExpression })
				projected = columnExpression;

			if (!ReferenceEquals(projected, other.Sql) && QueryHelper.UnwrapNullablity(projected) is SqlParameter)
				return true;

			return descriptor.ValueConverter != null
				&& QueryHelper.IsStoredValue(other.Sql)
				&& (QueryHelper.GetColumnDescriptor(other.Sql) is not { } otherDescriptor
					|| (otherDescriptor.ValueConverter == null && otherDescriptor.MemberType.UnwrapNullableType() != sourceEnum));
		}

		// x.G == (E)n, x.G a registered enum's column read through a projection: the client value is cast as == casts it and
		// written in the column's terms. Without this the parameter is built from n, the number. The written value is replaced
		// too: ConvertEnumConversion reads the written operands, and would compare the column with n again.
		bool TryCastBesideRegisteredEnumColumn(ref Expression columnExpr, ref Expression valueExpr, Expression writtenColumn, ref Expression written)
		{
			if (written is not UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } cast
				|| cast.Operand.Type.UnwrapNullableType() == cast.Type.UnwrapNullableType()
				|| written.Type.UnwrapNullableType() != writtenColumn.Type.UnwrapNullableType()
				|| !IsRegisteredEnumColumn(columnExpr, out var placeholder, out var descriptor, out var sourceEnum, writtenColumn.Type)
				|| !Builder.CanBeEvaluatedOnClient(written))
			{
				return false;
			}

			var nullable = written.Type.IsNullableType || writtenColumn.Type.IsNullableType;

			var castValue = CastRegisteredEnum(written, sourceEnum, nullable);

			Expression value;

			using (UsingColumnDescriptorBeside(descriptor, placeholder.Sql))
			{
				value = Visit(castValue);
			}

			if (value is not SqlPlaceholderExpression)
				return false;

			columnExpr = placeholder.WithType(nullable ? sourceEnum.MakeNullable() : sourceEnum);
			valueExpr  = value;
			written    = castValue;

			return true;
		}

		/// <summary>
		/// Refuses to bring the two answers of a conditional into a single SQL value when they are not read the
		/// same way.
		/// </summary>
		/// <remarks>
		/// A <c>CASE</c> hands the reader one value with one conversion, which is right for both answers only while
		/// they are stored on the same terms. Two columns holding a duration in different units, or carrying
		/// different value converters, are not - collapsing them would read one through the other's conversion,
		/// which is exactly the difference the conditional was built to keep. Asking for the choice in SQL leaves
		/// nobody to make it per row, so it is refused by name instead of answered wrongly.
		/// <para>
		/// A literal or a parameter never stands in the way: it is written through the descriptor of whatever it is
		/// being chosen against, so it arrives on those terms by construction. A <em>computed</em> value does not -
		/// an elapsed difference lowers to a bare tick count that carries no unit and is converted by nothing - so
		/// it stands in terms of its own and cannot share a reading with a column that carries one. Collapsing those
		/// two reads the tick count through the column's unit, which is the silent factor-of-10000000 error the
		/// declaration exists to prevent.
		/// </para>
		/// </remarks>
		static bool CanShareOneReading(SqlPlaceholderExpression placeholder1, SqlPlaceholderExpression placeholder2)
		{
			var descriptor1 = QueryHelper.GetColumnDescriptor(placeholder1.Sql);
			var descriptor2 = QueryHelper.GetColumnDescriptor(placeholder2.Sql);

			if (descriptor1 != null && descriptor2 != null)
				return SequenceHelper.ReadTheSameWay(descriptor1, descriptor2);

			var declared = descriptor1 ?? descriptor2;

			// Neither side says how it is stored, so there is no conversion for the other to be read through.
			if (declared == null || (declared.DurationUnit == null && SequenceHelper.StoredConversion(declared.ValueConverter) == null))
				return true;

			// One side is stored on terms of its own. A literal or a parameter is written through the other's
			// descriptor, so it arrives on those terms; a computed value - an elapsed difference is a bare tick
			// count converted by nothing - stands in its own and cannot share a reading with a column that
			// carries one.
			var computed = descriptor1 == null ? placeholder1.Sql : placeholder2.Sql;

			return QueryHelper.UnwrapNullablity(computed) is SqlValue or SqlParameter;
		}

		/// <summary>
		/// Whether an operator was asked to combine two stored values that do not count the same thing, and the
		/// message naming them if so.
		/// </summary>
		/// <remarks>
		/// A conversion is not arithmetic on the SQL side, so an operator between two columns runs on the numbers
		/// they happen to be stored as. Where the two converters disagree about what those numbers mean the answer
		/// is neither operand's - ninety minutes held as 54000000000 ticks and as 5400 seconds add to a sum that is
		/// no duration at all - and it is then read back through whichever descriptor the walk reaches first, which
		/// is silent and wrong by whatever the two conversions differ by.
		/// <para>
		/// Only two stored values can disagree, so an operand without a descriptor is waved through: a literal or a
		/// parameter is written through the descriptor in scope and therefore arrives on the other column's terms,
		/// which is what makes <c>column + TimeSpan.FromMinutes(5)</c> right today. That is narrower than
		/// <see cref="CanShareOneReading"/>, which also keeps a computed value apart from a converted column - there
		/// the two are brought into one SQL value and only one conversion can read it, while here the operator
		/// itself is what has to make sense.
		/// </para>
		/// </remarks>
		static bool CombinesDivergentStorage(ISqlExpression expr1, ISqlExpression expr2, [NotNullWhen(true)] out string? message)
		{
			message = null;

			var descriptor1 = QueryHelper.GetColumnDescriptor(expr1);

			if (descriptor1 == null)
				return false;

			var descriptor2 = QueryHelper.GetColumnDescriptor(expr2);

			if (descriptor2 == null || SequenceHelper.ReadTheSameWay(descriptor1, descriptor2))
				return false;

			message = string.Format(
				CultureInfo.InvariantCulture,
				ErrorHelper.Error_ValueConverter_DivergentOperands,
				descriptor1.MemberName,
				descriptor2.MemberName);

			return true;
		}

		bool HandleDefaultIfEmptyInBinary(Expression left, Expression right, [NotNullWhen(true)] out Expression? newCondition)
		{
			if (left is SqlDefaultIfEmptyExpression { InnerExpression: SqlGenericConstructorExpression } defaultIfEmpty && right.IsNullValue)
			{
				var notNullExpressions = defaultIfEmpty.NotNullExpressions;

				newCondition = notNullExpressions.Select(SequenceHelper.MakeNotNullCondition).Aggregate(Expression.AndAlso);

				return true;
			}

			newCondition = null;
			return false;
		}

		public Expression RemoveNullPropagation(Expression expr, bool toSql)
		{
			static bool? IsNull(Expression sqlExpr)
			{
				return sqlExpr switch
				{
					{ IsNullValue: true }                => true,
					SqlPlaceholderExpression placeholder => placeholder.Sql.IsNullValue,
					_                                    => null,
				};
			}

			if (expr.NodeType is ExpressionType.Equal or ExpressionType.NotEqual)
			{
				var binary = (BinaryExpression)expr;

				var left  = RemoveNullPropagation(binary.Left,  toSql: true);
				var right = RemoveNullPropagation(binary.Right, toSql: true);

				if (toSql)
				{
					binary = binary.Update(
						left,
						binary.Conversion,
						right);
				}

				return binary;
			}

			if (expr.NodeType == ExpressionType.Conditional)
			{
				var cond = (ConditionalExpression)expr;

				var test    = RemoveNullPropagation(cond.Test,    toSql: true);
				var ifTrue  = RemoveNullPropagation(cond.IfTrue,  toSql: true);
				var ifFalse = RemoveNullPropagation(cond.IfFalse, toSql: true);

				if (test.NodeType is ExpressionType.Equal or ExpressionType.NotEqual)
				{
					var testLeft  = ((BinaryExpression)test).Left;
					var testRight = ((BinaryExpression)test).Right;

					var nullLeft  = IsNull(testLeft);
					var nullRight = IsNull(testRight);

					if (nullRight == true && nullLeft == true)
					{
						return test.NodeType == ExpressionType.Equal ? cond.IfTrue : cond.IfFalse;
					}

					if (test.NodeType == ExpressionType.Equal)
					{
						if (IsNull(ifTrue) == true && (nullLeft == true || nullRight == true))
						{
							return toSql ? ifFalse : cond.IfFalse;
						}
					}
					else
					{
						if (IsNull(ifFalse) == true && (nullLeft == true || nullRight == true))
						{
							return toSql ? ifTrue : cond.IfTrue;
						}
					}
				}

				if (toSql)
				{
					cond = cond.Update(test, ifTrue, ifFalse);
				}

				return cond;
			}

			var doNotConvert =
				expr.NodeType is ExpressionType.Equal
					or ExpressionType.NotEqual
					or ExpressionType.GreaterThan
					or ExpressionType.GreaterThanOrEqual
					or ExpressionType.LessThan
					or ExpressionType.LessThanOrEqual
					or ExpressionType.Convert;

			if (!doNotConvert && toSql)
			{
				var sql = BuildExpression(expr, BuildPurpose.Sql);
				if (sql is SqlPlaceholderExpression or SqlGenericConstructorExpression)
					return sql;
			}

			return expr;
		}

		Expression OptimizeExpression(Expression expression)
		{
			var visitor = new ExpressionTreeOptimizerVisitor();
			var result  = visitor.Visit(expression);
			return result;
		}

		/// <summary>
		/// When <see cref="LinqOptions.PreferClientCalculation"/> is enabled, computed expressions in the final
		/// projection are left client-side instead of being forced into SQL columns. Anything that prefers or
		/// requires server-side evaluation (per <c>Builder.PreferServerSide</c>), set projections
		/// (<see cref="BuildFlags.ForSetProjection"/>), the arguments a member translator translates for itself
		/// (<see cref="BuildFlags.InsideTranslation"/>) and the operand of a conversion to a nullable type
		/// (<see cref="BuildFlags.InsideNullableCast"/>) still go to SQL.
		/// </summary>
		/// <remarks>
		/// A running translator has already claimed its node. Were one of its arguments left client-side, the translator
		/// would receive a non-SQL argument and decline, and the whole call would be calculated on the client.
		/// A conversion to a nullable type asks for the NULL, which a calculation left client-side reads as default(T).
		/// </remarks>
		bool PreferClientCalculation(Expression node)
		{
			return _buildPurpose is BuildPurpose.Expression
				&& !_buildFlags.HasFlag(BuildFlags.ForSetProjection)
				&& !_buildFlags.HasFlag(BuildFlags.InsideTranslation)
				&& !_buildFlags.HasFlag(BuildFlags.InsideNullableCast)
				&& BuildContext != null
				&& DataOptions.LinqOptions.PreferClientCalculation
				&& !Builder.PreferServerSide(node, false)
				&& !Builder.IsServerSideOnly(node);
		}

		/// <summary>
		/// A method may be pulled client-side (under <see cref="LinqOptions.PreferClientCalculation"/>) only when it is a
		/// mapped function — i.e. it carries an <see cref="Sql.ExpressionAttribute"/>. Structural LINQ methods (e.g.
		/// aggregates) have no attribute and must keep translating to SQL.
		/// </summary>
		bool MappedFunctionAllowsClientCalculation(MethodInfo method)
		{
			return method.GetExpressionAttribute(MappingSchema) != null;
		}

		bool TryConvertToSql(Expression node, out Expression translated)
		{
			if ((_preferClientSide && !_buildFlags.HasFlag(BuildFlags.ForSetProjection))
				|| PreferClientCalculation(node))
			{
				translated = node;
				return false;
			}

			if (node is SqlPlaceholderExpression)
			{
				translated = node;
				return true;
			}

			// Trying to convert whole expression
			if (_buildPurpose is not BuildPurpose.Sql && node is BinaryExpression or UnaryExpression or ConditionalExpression)
			{
				translated = BuildSqlExpression(node);
				//if (!SequenceHelper.HasError(translated))
				if (translated is SqlPlaceholderExpression)
				{
					return true;
				}
			}

			translated = node;
			return false;
		}

		internal override Expression VisitSqlEagerLoadExpression(SqlEagerLoadExpression node)
		{
			if (_buildPurpose is BuildPurpose.Extract)
			{
				return base.VisitSqlEagerLoadExpression(node);
			}

			return node;
		}

		/// <summary>
		/// Reads an operand of a calculation of the projection the way the reader reads a value into .NET: a non-nullable
		/// column that is NULL only because the query can leave its row unmatched is read as its default.
		/// </summary>
		public SqlPlaceholderExpression ReadAsTheReaderReads(Expression written, SqlPlaceholderExpression operand)
		{
			return ReadsAsTheReaderReads(written) ? ReadAsTheReaderReads(operand) : operand;
		}

		/// <summary>
		/// <see cref="ReadAsTheReaderReads(Expression, SqlPlaceholderExpression)"/> for a consumer that builds from an operand
		/// it has not brought to its own query: the operand is read in the query the consumer builds in.
		/// </summary>
		SqlPlaceholderExpression ReadAsTheReaderReadsNested(Expression written, SqlPlaceholderExpression operand)
		{
			if (!ReadsAsTheReaderReads(written))
				return operand;

			var nested  = UpdateNesting(operand);
			var decided = ReadAsTheReaderReads(nested);

			return ReferenceEquals(decided, nested) ? operand : decided;
		}

		bool ReadsAsTheReaderReads(Expression written)
		{
			if (!BuildReadsAsTheReader)
				return false;

			// The type as written: an operand written as a nullable type asks for the NULL.
			var type = written.UnwrapConvertToObject().Type;

			return type.IsValueType && !type.IsNullableType && !type.IsEnum && MappingSchema.IsScalarType(type);
		}

		SqlPlaceholderExpression ReadAsTheReaderReads(SqlPlaceholderExpression operand)
		{
			var sql = ReadAsTheReaderReads(operand.Sql, GetNullabilityContext(operand.SelectQuery), NullabilityContext.NonQuery);

			return ReferenceEquals(sql, operand.Sql) ? operand : operand.WithSql(sql);
		}

		// Walks the positions whose value is the operand's value, rebuilding what it changes: the SQL is shared with the
		// translation cache.
		ISqlExpression ReadAsTheReaderReads(ISqlExpression sql, NullabilityContext nullability, NullabilityContext declared)
		{
			switch (sql)
			{
				case SqlFieldBase or SqlColumn:
					return ReadAsDefault(sql, nullability, declared);

				case SqlCastExpression cast when !cast.ToType.SystemType.IsNullableType:
				{
					var expression = ReadAsTheReaderReads(cast.Expression, nullability, declared);

					return ReferenceEquals(expression, cast.Expression)
						? cast
						: new SqlCastExpression(expression, cast.ToType, cast.FromType, cast.IsMandatory);
				}

				case SqlConditionExpression condition:
				{
					var trueValue  = ReadAsTheReaderReads(condition.TrueValue,  nullability, declared);
					var falseValue = ReadAsTheReaderReads(condition.FalseValue, nullability, declared);

					return ReferenceEquals(trueValue, condition.TrueValue) && ReferenceEquals(falseValue, condition.FalseValue)
						? condition
						: new SqlConditionExpression(condition.Condition, trueValue, falseValue);
				}

				case SqlCaseExpression caseExpression:
				{
					var changed = false;
					var cases   = new List<SqlCaseExpression.CaseItem>(caseExpression.Cases.Count);

					foreach (var item in caseExpression.Cases)
					{
						var result = ReadAsTheReaderReads(item.ResultExpression, nullability, declared);

						changed |= !ReferenceEquals(result, item.ResultExpression);
						cases.Add(item.Update(item.Condition, result));
					}

					var elseExpression = caseExpression.ElseExpression == null
						? null
						: ReadAsTheReaderReads(caseExpression.ElseExpression, nullability, declared);

					changed |= !ReferenceEquals(elseExpression, caseExpression.ElseExpression);

					return changed ? new SqlCaseExpression(caseExpression.Type, cases, elseExpression) : caseExpression;
				}
			}

			return sql;
		}

		ISqlExpression ReadAsDefault(ISqlExpression column, NullabilityContext nullability, NullabilityContext declared)
		{
			if (!IsReadAsDefault(column, nullability, declared, out var dbDataType, out var defaultValue))
				return column;

			_madeDefault = true;

			return new SqlCoalesceExpression(column, new SqlDefaultValueExpression(dbDataType, defaultValue));
		}

		bool IsReadAsDefault(ISqlExpression column, NullabilityContext nullability, NullabilityContext declared, out DbDataType dbDataType, out object? defaultValue)
		{
			dbDataType   = default;
			defaultValue = null;

			if (!column.CanBeNullable(nullability) || CanBeNullAsDeclared(column, declared, null))
				return false;

			dbDataType = QueryHelper.GetDbDataType(column, MappingSchema);

			var type = dbDataType.SystemType;

			// A converted or duration-typed column has no default the database holds on its own terms, and a char's is a NUL no
			// PostgreSQL string holds.
			if (!type.IsValueType || type.IsNullableType || type.IsEnum || type == typeof(char) || !MappingSchema.IsScalarType(type)
				|| QueryHelper.GetColumnDescriptor(column) is { ValueConverter: not null } or { DurationUnit: not null })
			{
				return false;
			}

			defaultValue = MappingSchema.GetDefaultValue(type);

			return !defaultValue.IsNullValue;
		}

		// The nullability a column has as declared, through set-operation branches: the NULL of a join inside a branch is not a
		// declared one.
		static bool CanBeNullAsDeclared(ISqlExpression expression, NullabilityContext declared, HashSet<ISqlExpression>? visited)
		{
			switch (expression)
			{
				case SqlColumn when !(visited ??= new(Utils.ObjectReferenceEqualityComparer<ISqlExpression>.Default)).Add(expression):
					return expression.SystemType?.IsNullableOrReferenceType != false;

				case SqlColumn { Parent.HasSetOperators: true } column:
				{
					var index = column.Parent.Select.Columns.IndexOf(column);

					if (index < 0 || CanBeNullAsDeclared(column.Expression, declared, visited))
						return true;

					foreach (var set in column.Parent.SetOperators)
					{
						if (set.Operation is not (SetOperation.Union or SetOperation.UnionAll))
							continue;

						if (index >= set.SelectQuery.Select.Columns.Count || CanBeNullAsDeclared(set.SelectQuery.Select.Columns[index], declared, visited))
							return true;
					}

					return false;
				}

				case SqlColumn column:
					return CanBeNullAsDeclared(column.Expression, declared, visited);

				default:
				{
					// NullabilityContext would answer the columns under a calculation with each branch's joins registered.
					var columns = new List<SqlColumn>();

					expression.VisitParentFirst(columns, static (list, e) =>
					{
						if (e is SqlColumn column)
						{
							list.Add(column);
							return false;
						}

						return e is not SelectQuery;
					});

					if (columns.Count == 0)
						return expression.CanBeNullable(declared);

					var asDeclared = new Dictionary<ISqlExpression, bool>(Utils.ObjectReferenceEqualityComparer<ISqlExpression>.Default);

					// Each column from a copy of the walk's visited set: a sibling's visits are not its ancestors.
					foreach (var column in columns)
						asDeclared[column] = CanBeNullAsDeclared(column, declared, visited == null ? null : new(visited, Utils.ObjectReferenceEqualityComparer<ISqlExpression>.Default));

					return expression.CanBeNullable(new NullabilityContext(declared, asDeclared));
				}
			}
		}

		static bool IsIdentityTemplate(Sql.ExpressionAttribute attribute)
		{
			return attribute is not (Sql.FunctionAttribute or Sql.PropertyAttribute or Sql.ExtensionAttribute)
				&& string.Equals(attribute.Expression, "{0}", StringComparison.Ordinal);
		}

		static bool IsPassThroughCall(Sql.ExpressionAttribute attribute, Expression expression)
		{
			return attribute is Sql.FunctionAttribute { Name: PseudoFunctions.REMOVE_CONVERT }
				|| expression is MethodCallExpression { Method: { Name: nameof(Sql.NoConvert) } method } && method.DeclaringType == typeof(Sql);
		}

		// The operand positions where a missed row's default lies outside the operator's domain: the divisor of a division or
		// a modulo (0), the date a shift moves (the type's least value), and the year, month and day of a date built from parts.
		static bool IsOperandOutsideDefaultDomain(Expression member, Expression operand)
		{
			if (member is BinaryExpression { NodeType: ExpressionType.Divide or ExpressionType.Modulo } division)
				return division.Right.Find(operand) != null;

			var dateType = member.Type.UnwrapNullableType();
			if (dateType != typeof(DateTime) && dateType != typeof(DateTimeOffset)
#if SUPPORTS_DATEONLY
				&& dateType != typeof(DateOnly)
#endif
				)
				return false;

			IReadOnlyList<Expression> operands = member switch
			{
				MethodCallExpression call => call.Object == null ? call.Arguments : [call.Object, .. call.Arguments],
				NewExpression        ctor => ctor.Arguments,
				BinaryExpression     bin  => [bin.Left, bin.Right],
				_                         => [],
			};

			var target = operand.UnwrapConvert();

			if (operands.Any(o => o.UnwrapConvert().Type.UnwrapNullableType() == dateType))
			{
				// A shift: besides the date, an increment (a number or a TimeSpan), not only a date part.
				var isShift = operands.Any(o => o.UnwrapConvert().Type.UnwrapNullableType() is var t && t != dateType && !t.IsEnum);
				return isShift && target.Type.UnwrapNullableType() == dateType;
			}

			for (var i = 0; i < operands.Count && i < 3; i++)
				if (operands[i].UnwrapConvert() == target)
					return true;

			return false;
		}

		static bool IsSqlNullabilityMarker(MethodInfo method)
		{
			return method.DeclaringType == typeof(Sql) && method.Name is nameof(Sql.ToNullable) or nameof(Sql.AsNullable);
		}

		static bool IsConversionToNullable(UnaryExpression node)
		{
			return node.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
				&& node.Type.IsNullableType
				&& !node.Operand.Type.IsNullableOrReferenceType;
		}

		// A cell read in a query is the dynamic column the pivot generated, as Sql.Property reads it - in a projection too,
		// so a row and a later filter on the same member read one value, and cells an outer join left out read NULL rather
		// than calling the getter on a null. A receiver the client holds stays a value.
		bool TryGetPivotCellRead(MethodCallExpression call, Type cellType, [NotNullWhen(true)] out Expression? cellRead)
		{
			cellRead = null;

			if (_buildPurpose is not (BuildPurpose.Sql or BuildPurpose.Expression)
				|| call.Object is not { } cells
				|| Builder.CanBeEvaluatedOnClient(cells)
				|| !Builder.CanBeEvaluatedOnClient(call.Arguments[0]))
				return false;

			var name = Builder.EvaluateExpression<string>(call.Arguments[0]);
			if (name == null)
				return false;

			var access = Expression.MakeMemberAccess(cells, new DynamicColumnInfo(typeof(PivotCells), typeof(object), name));

			cellRead = ReadPivotCellAs(access, ExpressionType.Convert, cellType, call);
			return true;
		}

		// A pivot cell read as a type is the cell's column cast in SQL, as the provider casts. The cell is resolved first, so a
		// name no cell carries - or cells that are not the pivot's own - and a type the cell has no conversion to are named
		// errors rather than failures inside the conversion. Critical, so a grouping key reports them as they are.
		Expression ReadPivotCellAs(MemberExpression access, ExpressionType conversion, Type type, Expression read)
		{
			var name = access.Member.Name;

			Expression cell;
			using (UsingBuildPurpose(BuildPurpose.Sql))
				cell = Visit(access);

			// A cell that builds an object resolves to its construction. A projection materializes it; SQL has no single
			// column to read.
			if (cell is SqlGenericConstructorExpression)
			{
				if (_buildPurpose is BuildPurpose.Expression && type.IsAssignableFrom(cell.Type))
					return cell.Type == type ? cell : Expression.Convert(cell, type);

				return new SqlErrorExpression(read, string.Format(CultureInfo.InvariantCulture, ErrorHelper.Pivot.Error_PivotCellNotAColumn, name), type, true);
			}

			if (cell is not SqlPlaceholderExpression)
				return new SqlErrorExpression(read, string.Format(CultureInfo.InvariantCulture, ErrorHelper.Pivot.Error_PivotCellNotFound, name), type, true);

			// A key unwrapped of its conversion keeps the column; a projected object member boxes it.
			if (type == typeof(object))
				return _buildPurpose is BuildPurpose.Expression && cell.Type != typeof(object) ? Expression.Convert(cell, typeof(object)) : cell;

			if (!HasConversion(cell.Type, type))
				return new SqlErrorExpression(read, string.Format(CultureInfo.InvariantCulture, ErrorHelper.Pivot.Error_PivotCellType, name, type.DisplayName(fullName: false)), type, true);

			using (UsingBuildPurpose(BuildPurpose.Sql))
				return Visit(Expression.MakeUnary(conversion, cell, type));
		}

		static bool HasConversion(Type from, Type to)
		{
			try
			{
				_ = Expression.Convert(Expression.Default(from), to);
				return true;
			}
			catch (InvalidOperationException)
			{
				return false;
			}
		}

		protected override Expression VisitUnary(UnaryExpression node)
		{
			// A conversion to a nullable type asks for the NULL: its operand is neither calculated on the client under the
			// option nor read as default(T) (BuildFlags.InsideNullableCast).
			if (IsConversionToNullable(node) && !_buildFlags.HasFlag(BuildFlags.InsideNullableCast))
			{
				using (CombineBuildFlags(BuildFlags.InsideNullableCast))
				{
					return VisitUnary(node);
				}
			}

			// Only the compared conversion is C#'s own: a number read deeper in its operand, (long)((E)x & e), is read off the column.
			var comparesEnumsAsNumbers = _comparesEnumsAsNumbers;

			using var saveEnumsAsNumbers = new StateHolder<bool>(this, false, static v => v._comparesEnumsAsNumbers, static (v, f) => v._comparesEnumsAsNumbers = f);

			// An Unpivot column reads a pivot cell as object converted to its type; it is read as a filter reads it, where the BCL's
			// rewrite of the conversion would reject the operand changing from object to the cell's own type.
			if (node is { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null, Operand: MemberExpression { Member: DynamicColumnInfo { DeclaringType: { } declaringType } } cellAccess }
				&& (declaringType == typeof(PivotCells) || declaringType.IsInterface && declaringType.IsAssignableFrom(typeof(PivotCells)))
				&& cellAccess.Type == typeof(object)
				&& cellAccess.Expression != null
				&& !Builder.CanBeEvaluatedOnClient(cellAccess.Expression))
			{
				if (_buildPurpose is BuildPurpose.Sql or BuildPurpose.Expression)
					return ReadPivotCellAs(cellAccess, node.NodeType, node.Type, node);

				// Other passes (Extract) leave the read as written; the pass that builds the query reads it above.
				return node;
			}

			if (PreferClientCalculation(node))
				return base.VisitUnary(node);

			// The indexer is typed object; the conversion over it names the cell's type.
			if (node.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
				&& node.Operand is MethodCallExpression indexer
				&& PivotExpander.IsCellIndexer(indexer)
				&& TryGetPivotCellRead(indexer, node.Type, out var cellRead))
			{
				return cellRead;
			}

			if (node.Method != null && IsSqlOrExpression() && BuildContext != null)
			{
				if (TranslateMember(BuildContext, node, out var translatedMember))
					return Visit(translatedMember);

				if (HandleExtension(BuildContext, node, out translatedMember))
					return Visit(translatedMember);
			}

			if (_buildPurpose is BuildPurpose.Table)
			{
				if (node.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
				{
					var converted = Visit(node.Operand);
					return converted;
				}
			}

			if (_buildPurpose is not (BuildPurpose.Traverse or BuildPurpose.Sql or BuildPurpose.Expression))
			{
				return base.VisitUnary(node);
			}

			if (node.Method != null && _buildPurpose is BuildPurpose.Sql or BuildPurpose.Expression && BuildContext != null)
			{
				if (TranslateMember(BuildContext, node, out var translatedUnary))
					return Visit(translatedUnary);
			}

			switch (node.NodeType)
			{
				case ExpressionType.Not:
				{
					if (node.Type.UnwrapNullableType() == typeof(bool))
					{
						if (_buildPurpose is BuildPurpose.Sql)
						{
							var predicateExpr = Visit(node.Operand);

							if (predicateExpr is SqlPlaceholderExpression placeholder)
							{
								placeholder = ReadAsTheReaderReadsNested(node.Operand, placeholder);

								if (placeholder.Sql is not ISqlPredicate predicate)
								{
									var withNull = !node.Operand.Type.IsNullableType;

									predicate = ConvertExpressionToPredicate(
										placeholder.Sql,
										withNull: withNull,
										forceEquality: withNull && placeholder.Sql.CanBeNullableOrUnknown(GetNullabilityContext(), false));
								}

								var condition = new SqlSearchCondition();
								condition.Add(predicate.MakeNot());
								return CreatePlaceholder(condition, node);
							}
						}
					}
					else
						goto case ExpressionType.UnaryPlus;

					break;
				}

				case ExpressionType.UnaryPlus:
				case ExpressionType.Negate:
				case ExpressionType.NegateChecked:
				{
					var translated = Visit(node.Operand);

					if (translated is SqlPlaceholderExpression placeholder)
					{
						placeholder = UpdateNesting(placeholder);

						if (node.NodeType is not ExpressionType.UnaryPlus)
							placeholder = ReadAsTheReaderReads(node.Operand, placeholder);

						var t = node.Type;

						switch (node.NodeType)
						{
							case ExpressionType.UnaryPlus:
								return CreatePlaceholder(placeholder.Sql, node);

							case ExpressionType.Not:
								return CreatePlaceholder(new SqlUnaryExpression(MappingSchema.GetDbDataType(t), placeholder.Sql, SqlUnaryOperation.BitwiseNegation, Precedence.Bitwise), node);

							case ExpressionType.Negate:
							case ExpressionType.NegateChecked:
								return CreatePlaceholder(new SqlUnaryExpression(MappingSchema.GetDbDataType(t), placeholder.Sql, SqlUnaryOperation.Negation, Precedence.Unary), node);
						}
					}

					break;
				}

				case ExpressionType.Convert:
				case ExpressionType.ConvertChecked:
				{
					if (_buildFlags.HasFlag(BuildFlags.ForMemberRoot) && node.Operand is ContextRefExpression contextRef)
					{
						return Visit(contextRef.WithType(node.Type));
					}

					if (_buildPurpose is BuildPurpose.Expression && !_buildFlags.HasFlag(BuildFlags.ForSetProjection))
					{
						return base.VisitUnary(node);
					}

					var operandExpr = Visit(node.Operand);

					if (SequenceHelper.IsSqlReady(operandExpr))
					{
						if (node.Type != typeof(object)
						    && operandExpr is SqlPlaceholderExpression { Sql: SqlParameter or SqlValue }
						    && HandleValue(node, out var nodeExpr))
						{
							return Visit(nodeExpr);
						}

						operandExpr = UpdateNesting(operandExpr);

						var placeholders = CollectPlaceholdersStraight(operandExpr);

						if (placeholders.Count == 1)
						{
							var placeholder = placeholders[0];

							// The column has to be the operand itself. A constructed object that happens to hold one
							// column is not interchangeable with it: reading it as the column drops every other member,
							// and every column a member evaluated client-side reads contributes no placeholder here.
							if (node.Method == null && operandExpr is not SqlPlaceholderExpression)
							{
								return base.VisitUnary(node);
							}

							// A number read off a registered enum's column, (int)(E)x, would be x's stored value rather than E's ordinal.
							if (node.Method == null
							    && !comparesEnumsAsNumbers
							    && node.Type != typeof(object)
							    && !node.Type.UnwrapNullableType().IsEnum
							    && IsRegisteredEnumColumn(operandExpr, out _, out var numberDescriptor, out var numberSource, node.Operand.Type)
							    && !StoresOrdinals(numberDescriptor, numberSource))
							{
								return base.VisitUnary(node);
							}

							if (node.Type                         == typeof(object)
							    || node.Type.UnwrapNullableType() == node.Operand.Type.UnwrapNullableType()
							    || node.Type.UnwrapNullableType() == placeholder.Sql.SystemType?.UnwrapNullableType()
							    || (node.Operand.Type.IsEnum && Enum.GetUnderlyingType(node.Operand.Type) == node.Type)
							    || (node.Type.IsEnum         && Enum.GetUnderlyingType(node.Type)         == node.Operand.Type))
							{
								if (node.Method == null)
								{
									return Visit(placeholder.WithType(node.Type));
								}

								return Visit(CreatePlaceholder(placeholder.Sql, node));
							}

							if (TryCastTo(placeholder, node.Type, node.Type, out var casted))
							{
								// Lifted to a nullable number beside a nullable value, a non-nullable S column stored by name through a schema
								// default alone is read through S?, which misses that default: the CAST would read the name as a number.
								// Refused, as master does. A value or DataParameter converter still writes S? in the column's terms.
								if (node.Method == null
								    && node.Type.IsNullableType
								    && !node.Type.UnwrapNullableType().IsEnum
								    && IsRegisteredEnumColumn(operandExpr, out _, out var castDescriptor, out var castSource, node.Operand.Type)
								    && !castDescriptor.MemberType.IsNullableType
								    && castDescriptor.ValueConverter == null
								    && !QueryHelper.HasDataParameterConverter(MappingSchema, castSource)
								    && Converter.GetDefaultMappingFromEnumType(MappingSchema, castSource)?.UnwrapNullableType() != Converter.GetDefaultMappingFromEnumType(MappingSchema, castSource.MakeNullable())?.UnwrapNullableType()
								    && !StoresOrdinals(castDescriptor, castSource))
								{
									return base.VisitUnary(node);
								}

								return Visit(casted);
							}

							var unwrapped = node.Type.UnwrappedNullableType;
							if (unwrapped.IsEnum)
							{
								var enumMappingType = Converter.GetDefaultMappingFromEnumType(MappingSchema, unwrapped);

								if (enumMappingType != null)
								{
									if (_buildPurpose is BuildPurpose.Sql
									    && _buildFlags.HasFlag(BuildFlags.ForKeys)
									    && (!_buildFlags.HasFlag(BuildFlags.FunctionArgument)
									        || (IsRegisteredEnumColumn(placeholder, out _, out var argumentDescriptor, out var argumentSource, node.Type)
									            && StoresOrdinals(argumentDescriptor, argumentSource)))
									    && enumMappingType.UnwrapNullableType() == node.Operand.Type.UnwrapNullableType()
									    // With no column to type the other side, the source's stored value would meet the target enum's ordinal.
									    && (QueryHelper.GetColumnDescriptorForComparedValue(placeholder.Sql) != null
									        || QueryHelper.HasDataParameterConverter(MappingSchema, unwrapped))
									    && !(node.Operand.Type.UnwrapNullableType() is { IsEnum: true } storedEnum
									        && (ReadsThroughOtherDefault(node, storedEnum) || MixesStoredForms(placeholder.Sql, storedEnum))))
									{
										return Visit(placeholder.WithType(node.Type));
									}

									if (TryCastTo(placeholder, enumMappingType, node.Type, out casted))
									{
										return Visit(casted);
									}
								}
							}
						}
					}

					if (HandleSqlRelated(node, out var translatedValue))
					{
						return Visit(translatedValue);
					}

					if (node.Type != typeof(object) && HandleValue(node, out translatedValue))
					{
						return Visit(translatedValue);
					}
				}

					break;

				case ExpressionType.ArrayLength:
				{
					if (HandleValue(node, out var translatedValue))
					{
						return Visit(translatedValue);
					}

					break;
				}
			}

			return base.VisitUnary(node);

			// Local functions

			bool TryCastTo(SqlPlaceholderExpression placeholder, Type toType, Type resultType, [NotNullWhen(true)] out Expression? casted)
			{
				var castTo = MappingSchema.GetDbDataType(toType);
				if (!castTo.EqualsDbOnly(SqlDataType.MakeUndefined(toType).Type))
				{
					var sql = PseudoFunctions.MakeCast(placeholder.Sql, castTo);
					casted = CreatePlaceholder(sql, node).WithType(resultType);
					return true;
				}

				casted = null;
				return false;
			}
		}

		protected override Expression VisitDefault(DefaultExpression node)
		{
			if (_buildPurpose is BuildPurpose.Sql)
			{
				if (HandleValue(node, out var translated))
					return Visit(translated);
			}

			return base.VisitDefault(node);
		}

		public override Expression VisitDefaultValueExpression(DefaultValueExpression node)
		{
			if (_buildPurpose is BuildPurpose.Sql && BuildContext is not null)
			{
				if (node.IsNull)
				{
					var mappingSchema = node.MappingSchema ?? MappingSchema;
					if (mappingSchema.IsScalarType(node.Type))
					{
						var dataType = mappingSchema.GetDbDataType(node.Type);
						var value    = new SqlValue(dataType, null);
						return CreatePlaceholder(value, node);
					}
				}

				if (HandleValue(node, out var translated))
					return Visit(translated);
			}

			return base.VisitDefaultValueExpression(node);
		}

		protected override Expression VisitConstant(ConstantExpression node)
		{
			if (node.Type == typeof(MemberInfo[]) || node.Type == typeof(LoadWithEntity))
				return node;

			if (IsSqlOrExpression())
			{
				if (HandleSqlRelated(node, out var translated))
					return Visit(translated);

				if (_buildPurpose is BuildPurpose.Expression && !_buildFlags.HasFlag(BuildFlags.ForSetProjection))
					return node;

				if (HandleValue(node, out translated))
					return Visit(translated);
			}

			return base.VisitConstant(node);
		}

		public override Expression VisitMarkerExpression(MarkerExpression node)
		{
			if (node.MarkerType == MarkerType.PreferClientSide)
			{
				Expression inner;
				using (UsingPreferClientSide(true))
				{
					inner = Visit(node.InnerExpression);
				}

				return inner switch
				{
					SqlPlaceholderExpression or SqlErrorExpression => inner,
					_                                              => node.Update(inner),
				};
			}

			if (node.MarkerType == MarkerType.ExplicitEagerLoad)
			{
				// Preserve the marker around the built eager-load (and visit the inner so the collection
				// reaches HandleSubquery) — ImplicitEagerLoadGuardVisitor reads it during eager-load processing.
				return node.Update(Visit(node.InnerExpression));
			}

			// MarkerType.AggregationFallback or MarkerType.None
			return node;
		}

		public bool HandleAsParameter(Expression node, [NotNullWhen(true)] out Expression? translated)
		{
			if (_buildPurpose is BuildPurpose.Sql && Builder.CanBeEvaluatedOnClient(node))
			{
				var sqlParam = Builder.ParametersContext.BuildParameter(BuildContext, node, CurrentDescriptor, alias: Alias);

				if (sqlParam != null)
				{
					translated = CreatePlaceholder(sqlParam, node);
					return true;
				}
			}

			translated = null;
			return false;
		}

		public bool HandleStringFormat(MethodCallExpression node, [NotNullWhen(true)] out Expression? translated)
		{
			translated = null;

			if (node.Method.DeclaringType == typeof(string))
			{
				if (string.Equals(node.Method.Name, "Format", StringComparison.Ordinal))
				{
					var format = node.Arguments[0].EvaluateExpression<string>();
					if (format == null || FormattableStringHelper.ParseFormatItems(format) is not { } items)
						return false;

					var formatAsExpression = _buildFlags.HasFlag(BuildFlags.FormatAsExpression);

					// AppendFormat renders alignment of a SQL expression format, concatenation would drop it
					if (!formatAsExpression && items.Any(static i => i.HasAlignment))
						return false;

					var (inputArguments, startIndex) = node.Arguments switch
					{
						[_, NewArrayExpression arrayExpr] => (arrayExpr.Expressions, 0),
						_                                 => (node.Arguments, 1),
					};

					var arguments = new ISqlExpression[inputArguments.Count - startIndex];

					DbDataType stringType;

					if (CurrentDescriptor?.MemberType == typeof(string))
						stringType = CurrentDescriptor.GetDbDataType(true);
					else
						stringType = MappingSchema.GetDbDataType(typeof(string));

					for (var i = startIndex; i < inputArguments.Count; i++)
					{
						// The stored value would be formatted in place of E's.
						using var saveFlags = UsingBuildFlags(_buildFlags | BuildFlags.FunctionArgument);

						var expr = BuildSqlExpression(inputArguments[i]);
						if (expr is not SqlPlaceholderExpression sqlPlaceholder || IsStoredEnumArgument(inputArguments[i], sqlPlaceholder))
							return false;

						var sql = ReadAsTheReaderReads(inputArguments[i], sqlPlaceholder).Sql;

						if (!formatAsExpression)
						{
							sql = new SqlCastExpression(sql, stringType, null);
							sql = new SqlCoalesceExpression(sql, new SqlValue(stringType, ""));
						}

						arguments[i - startIndex] = sql;
					}

					var result = formatAsExpression
						? new SqlExpression(MappingSchema.GetDbDataType(node.Type), format, Precedence.Primary, arguments)
						: QueryHelper.ConvertFormatToConcatenation(format, arguments);

					translated = CreatePlaceholder(result, node);
					return true;
				}
			}

			return false;
		}

		[MemberNotNullWhen(true, nameof(BuildContext))]
		private bool CanTryHandleValue(Expression node)
		{
			if (_buildPurpose is not (BuildPurpose.Sql or BuildPurpose.Expression))
				return false;

			if (BuildContext == null || !Builder.CanBeEvaluatedOnClient(node))
				return false;

			if (Builder.PreferServerSide(node, false))
				return false;

			return _buildPurpose is BuildPurpose.Sql || (_buildPurpose is BuildPurpose.Expression && _buildFlags.HasFlag(BuildFlags.ForSetProjection));
		}

		public bool HandleValue(Expression node, [NotNullWhen(true)] out Expression? translated)
		{
			if (CanTryHandleValue(node))
			{
				ISqlExpression? sql = null;

				if (CurrentDescriptor?.ValueConverter == null && Builder.CanBeConstant(node) && Builder.CanBeEvaluatedOnClient(node) && !_buildFlags.HasFlag(BuildFlags.ForceParameter))
				{
					sql = Builder.BuildConstant(MappingSchema, node, ConstantDescriptor);
				}

				var needParameter = sql == null;
				if (!needParameter)
				{
					if (null != node.Find(x => ReferenceEquals(x, ExpressionBuilder.ParametersParam)))
						needParameter = true;
				}

				if (needParameter)
				{
					var toTranslate = node;
					if (_buildFlags.HasFlag(BuildFlags.ForKeys))
						toTranslate = Builder.ParseGenericConstructor(node, ProjectFlags.SQL | ProjectFlags.Expression, CurrentDescriptor);

					if (toTranslate is not SqlGenericConstructorExpression)
					{
						sql = Builder.ParametersContext.BuildParameter(BuildContext, toTranslate, CurrentDescriptor, alias: Alias);
					}
				}

				if (sql != null)
				{
					var path = new SqlPathExpression([SequenceHelper.CreateRef(BuildContext), node], node.Type);
					translated = CreatePlaceholder(sql, path).WithAlias(Alias);
					return true;
				}
			}

			translated = null;
			return false;
		}

		public bool HandleSubquery(Expression node, [NotNullWhen(true)] out Expression? subqueryExpression)
		{
			subqueryExpression = null;

			if (BuildContext == null || _buildPurpose is BuildPurpose.SubQuery or BuildPurpose.Traverse or BuildPurpose.Expand)
				return false;

			if (null != subqueryExpression.Find(e => e is SqlEagerLoadExpression or SqlErrorExpression))
				return false;

			if (_disableSubqueries.Contains(node, ExpressionEqualityComparer.Instance))
				return false;

			if (Builder.CanBeEvaluatedOnClient(node))
				return false;

			// A wrapped inline array of row values is a client value, as the bare one is, not a collection to eager load.
			if (_buildPurpose is BuildPurpose.Expression && UnwrapInlineArray(node) is { NodeType: ExpressionType.NewArrayInit })
				return false;

			LogVisit(node);

			var calculatedContext = BuildContext;
			if (node is ContextRefExpression contextRef)
				calculatedContext = contextRef.BuildContext;

			var onContext = calculatedContext;

			var traversed = BuildExpression(node, BuildPurpose.Traverse);

			if (_disableSubqueries.Contains(traversed, ExpressionEqualityComparer.Instance))
				return false;

			var cacheRoot = GetCacheRootContext(traversed);

			if (cacheRoot != null)
			{
				calculatedContext = cacheRoot.BuildContext;
				onContext         = calculatedContext;
			}
			else
			{
				var root = BuildAggregationRoot(new ContextRefExpression(calculatedContext.ElementType, calculatedContext)) as ContextRefExpression;
				if (root != null)
				{
					calculatedContext = root.BuildContext;
					if (calculatedContext is GroupByBuilder.GroupByContext)
					{
						onContext = calculatedContext;
					}
				}
			}

			var cacheKey = new ExprCacheKey(traversed, null, null, calculatedContext.SelectQuery, ProjectFlags.SQL | ProjectFlags.Subquery);

			if (GetAlreadyTranslated(cacheKey, out var alreadyTranslated))
			{
				subqueryExpression = alreadyTranslated;
				return !IsSame(node, alreadyTranslated);
			}

			_disableSubqueries.Push(traversed);
			_disableSubqueries.Push(node);
			IBuildContext? ctx;
			bool           isSequence;
			string?        errorMessage;
			Expression?    errorExpression;
			using (Builder.IsolateOrderBy())
			{
				ctx = GetSubQuery(node, onContext, out isSequence, out errorMessage, out errorExpression);
			}

			_disableSubqueries.Pop();
			_disableSubqueries.Pop();

			if (ctx is null || errorMessage is not null)
			{
				if (isSequence)
				{
					ctx?.Detach();

					if (_buildPurpose is BuildPurpose.Expression)
					{
						// Trying to relax eager for First[OrDefault](predicate)
						var prepared = PrepareSubqueryExpression(node);
						if (!IsSame(prepared, node))
						{
							subqueryExpression = prepared;
							return true;
						}

						if (ctx?.IsSingleElement == true)
						{
							subqueryExpression = new SqlErrorExpression(node, errorMessage, node.Type);
							return true;
						}

						if (IsUnbuildableAggregateExecute(node, errorExpression, errorMessage, out subqueryExpression))
							return true;

						return false;
					}

					if (_buildPurpose is BuildPurpose.Sql or BuildPurpose.Root)
					{
						if (ctx?.IsSingleElement == true)
						{
							subqueryExpression = new SqlErrorExpression(node, errorMessage, node.Type);
							return true;
						}

						if (IsUnbuildableAggregateExecute(node, errorExpression, errorMessage, out subqueryExpression))
							return true;
					}
				}

				return false;
			}

			var isCollection = !ctx.IsSingleElement;
			if (isCollection && _buildPurpose is BuildPurpose.Expression)
			{
				var eager = new SqlEagerLoadExpression(node);
				subqueryExpression = SqlAdjustTypeExpression.AdjustType(eager, node.Type, MappingSchema);
				ctx.Detach();
			}
			else if (isCollection)
			{
				return false;
			}
			else
			{
				if (calculatedContext.SelectQuery != ctx.SelectQuery)
				{
					ctx = new ScopeContext(ctx, calculatedContext);
				}

				subqueryExpression = new ContextRefExpression(node.Type, ctx, alias: Alias);
			}

			if (!isCollection)
				_translationCache[cacheKey] = subqueryExpression;

			return true;
		}

		/// <summary>
		/// <see cref="LinqExtensions.AggregateExecute{TSource,TResult}"/> re-dispatches to
		/// <see cref="IQueryProvider.Execute{TResult}"/>, so the client-evaluation fallback cannot run it — leaving it
		/// in the materialization lambda ends in <c>There is no method 'AggregateExecute'</c> from
		/// <c>EnumerableRewriter</c> instead of the translation error. Surface that error here.
		/// </summary>
		static bool IsUnbuildableAggregateExecute(Expression node, Expression? errorExpression, string? errorMessage, [NotNullWhen(true)] out Expression? subqueryExpression)
		{
			if (node is MethodCallExpression mc && mc.IsSameGenericMethod(Methods.LinqToDB.AggregateExecute))
			{
				// Same shape as ExpressionBuilder.BuildSequence, so the message matches the one the aggregate
				// produces outside a projection.
				subqueryExpression = errorExpression is SqlErrorExpression error
					? error.WithType(node.Type)
					: new SqlErrorExpression(errorExpression ?? node, errorMessage, node.Type);

				return true;
			}

			subqueryExpression = null;
			return false;
		}

		public override Expression VisitSqlPlaceholderExpression(SqlPlaceholderExpression node)
		{
			if (BuildContext != null && node.SelectQuery != BuildContext?.SelectQuery)
			{
				if (Alias != null)
					node = node.WithAlias(Alias);

				//return Builder.UpdateNesting(BuildContext!, node);
				return node;
			}

			return base.VisitSqlPlaceholderExpression(node);
		}

		internal override Expression VisitContextRefExpression(ContextRefExpression node)
		{
			LogVisit(node);

			var newNode = MakeWithCache(node.BuildContext, node);

			if (!IsSame(newNode, node))
			{
				if (_buildPurpose is BuildPurpose.Root or BuildPurpose.AssociationRoot or BuildPurpose.AggregationRoot)
				{
					FoundRoot = node;

					if (newNode is ContextRefExpression newRef)
						FoundRoot = newRef;
					else
						return node;

					if (_buildPurpose is BuildPurpose.Root)
					{
						if (newNode.Type != node.Type && !(node.Type.IsSameOrParentOf(newNode.Type) || newNode.Type.IsSameOrParentOf(node.Type)))
						{
							FoundRoot = node;
							return node;
						}
					}
				}

				return newNode switch
				{
					ContextRefExpression when _buildPurpose is BuildPurpose.SubQuery => newNode,
					_                                                                => Visit(newNode),
				};
			}
			else
			{
				var check = _buildPurpose is BuildPurpose.Expression or BuildPurpose.Sql;

				if (check)
				{
					if (HandleSubquery(node, out var transformed))
					{
						if (!IsSame(transformed, node))
							transformed = Visit(transformed);
						return transformed;
					}
				}
			}

			FoundRoot = node;

			return base.VisitContextRefExpression(node);
		}

		readonly record struct SuggestedDescriptor(ColumnDescriptor? Descriptor, ColumnDescriptor? ForConstants);

		SuggestedDescriptor SuggestColumnDescriptor(Expression expr)
		{
			var unwrapped = expr.Unwrap();

			// A conversion to another number type makes a value of that type: (double)x.Int is not stored in x.Int, so
			// a value written beside it is not given the integer column's type - 0.5 would be written as 0.
			if (ChangesNumberType(unwrapped.Type, expr.Type))
				return default;

			expr = unwrapped;

			Expression converted;

			using (UsingColumnDescriptor(null))
			{
				converted = Visit(expr);
			}

			if (converted is not SqlPlaceholderExpression placeholderTest)
				return default;

			// Asked for typing: whatever is written down on the other side of this expression takes its terms from
			// here, so a column that cannot lend its declared width - one reached through a SUM - is not offered,
			// unless it carries a converter or unit the value must go through to be comparable.
			return SuggestColumnDescriptor(QueryHelper.GetColumnDescriptorForComparedValue(placeholderTest.Sql), placeholderTest.Sql);
		}

		/// <summary>
		/// A conversion from <paramref name="from"/> to <paramref name="to"/> changes the number type: an enum counts as
		/// its underlying type, and a nullable as the type it wraps.
		/// </summary>
		static bool ChangesNumberType(Type from, Type to)
		{
			return from.IsNumberType && to.IsNumberType && from.UnwrappedNullableType.TypeCode != to.UnwrappedNullableType.TypeCode;
		}

		SuggestedDescriptor SuggestColumnDescriptor(ColumnDescriptor? descriptor, ISqlExpression expr)
		{
			// A value computed from a coarse date/time column is not stored in it, so a constant written beside it keeps
			// its sub-second or time part. A parameter still takes the column's type: it may carry a value read back from it.
			if (descriptor is { ValueConverter: null } && !QueryHelper.IsStoredValue(expr))
			{
				var columnType = descriptor.GetDbDataType(true);

				if (QueryHelper.IsCoarserDateTime(columnType, MappingSchema.GetDbDataType(columnType.SystemType)))
					return new(descriptor, null);
			}

			return new(descriptor, descriptor);
		}

		SuggestedDescriptor SuggestColumnDescriptor(Expression expr1, Expression expr2)
		{
			var suggested = SuggestColumnDescriptor(expr1);

			if (suggested.ForConstants != null)
				return suggested;

			var other = SuggestColumnDescriptor(expr2);

			return new(suggested.Descriptor ?? other.Descriptor, other.ForConstants);
		}

		public SqlPlaceholderExpression CreatePlaceholder(ISqlExpression sqlExpression, Expression path)
		{
			if (BuildContext == null)
				throw new InvalidOperationException("BuildContext is not initialized");

			var placeholder = ExpressionBuilder.CreatePlaceholder(BuildContext, sqlExpression, path, alias: Alias);
			return placeholder;
		}

		static bool HasContextReferenceOrSql(Expression expression)
		{
			return expression.Find(n => n is ContextRefExpression or SqlPlaceholderExpression) != null;
		}

		static bool IsPrimitiveConstant(Expression expression)
		{
			return expression.NodeType == ExpressionType.Constant && (expression.Type == typeof(int) || expression.Type == typeof(bool));
		}

		/// <summary>
		/// A projection built with <see cref="BuildFlags.ForSetProjection"/> — a set-operation operand, a row of an
		/// in-memory sequence, or one of the CTE-union branches an eager load builds — makes
		/// <see cref="GetTranslationFlags"/> ask translators for strict SQL, so a member they cannot translate
		/// (e.g. <c>Guid.ToString("N")</c>) comes back as an error instead of being declined. Such a member is
		/// still projectable: each operand selects the columns it reads and the materializer computes the value,
		/// exactly as for a terminal <c>Select</c>. Treat the error as "not translated" so the caller falls
		/// through to the client-side path.
		/// </summary>
		/// <remarks>
		/// Only where the translator would have declined had SQL not been demanded, which is what asking it a
		/// second time decides - the error alone does not say which kind of refusal it is. A refusal raised
		/// whatever the flags say is about the construct rather than about a missing SQL form, so there is no
		/// half of it left for the client side to read the operands through: swallowing one leaves the generic
		/// handling to answer with a value instead, which is what the refusal exists to stop. The second ask
		/// happens only on a path that has already failed, so the successful one is unchanged.
		/// </remarks>
		bool DeclinedForSetProjection(Expression node, Expression translated)
		{
			if (!_buildFlags.HasFlag(BuildFlags.ForSetProjection) || translated is not SqlErrorExpression { IsCritical: false })
				return false;

			using var translationContext = _translationContexts.Allocate();

			translationContext.Value.Init(this, BuildContext, Alias, node);

			return Builder._memberTranslator.Translate(translationContext.Value, node, TranslationFlags.Expression) == null;
		}

		protected override Expression VisitBinary(BinaryExpression node)
		{
			if (IsSqlOrExpression() && BuildContext != null && !PreferClientCalculation(node))
			{
				// Offered to the translators whether or not the operator is a method: a comparison between numbers
				// carries none, and a translator can still have something to say about it - a duration's total
				// compared against a bound is a comparison of doubles, and the scaling it puts on the column can
				// move to the other side only where the comparison is in view.
				if (TranslateMember(BuildContext, node, out var translatedMember) && !DeclinedForSetProjection(node, translatedMember))
					return Visit(translatedMember);

				// The attribute machinery reads its instructions off a member, so it is asked only where there is
				// one to read them off.
				if (node.Method != null && HandleExtension(BuildContext, node, out translatedMember))
					return Visit(translatedMember);
			}

			if (_buildPurpose is BuildPurpose.Table)
				return node;

			if (BuildContext == null || _buildPurpose is not (BuildPurpose.Sql or BuildPurpose.Expression))
				return base.VisitBinary(node);

			var shouldSkipSqlConversion = false;

			if (_buildPurpose is BuildPurpose.Expression)
			{
				if (node.NodeType is ExpressionType.Equal or ExpressionType.NotEqual)
				{
					// Small tuning of final Expression generation
					//
					if (node.Left.IsNullValue || node.Right.IsNullValue)
						shouldSkipSqlConversion = true;
					else if (SequenceHelper.IsSpecialProperty(node.Left, out _, out _) || SequenceHelper.IsSpecialProperty(node.Right, out _, out _))
						shouldSkipSqlConversion = true;
					else if (IsPrimitiveConstant(node.Left) || IsPrimitiveConstant(node.Right))
						shouldSkipSqlConversion = GetEnumReadAsMappedNumber(node.Left) == null && GetEnumReadAsMappedNumber(node.Right) == null;
				}
			}

			if (node.NodeType == ExpressionType.ArrayIndex && node.Left == ExpressionBuilder.ParametersParam)
			{
				return node;
			}

			// x ?? e, x a registered enum's column (cast or projected) and e a client value, built for SQL outside a comparison (a Distinct
			// derived table): the conditional it is, so that e is written in x's terms beside the column rather than as a parameter of
			// E's mapping alone. Only over a plain column, which the conditional reads twice; a client x stays one parameter.
			if (((_buildPurpose is BuildPurpose.Sql && !_buildFlags.HasFlag(BuildFlags.ForKeys)) || _buildFlags.HasFlag(BuildFlags.ForSetProjection))
				&& node.NodeType == ExpressionType.Coalesce
				&& node.Left.Type.IsNullableType
				&& node.Left.Type.UnwrapNullableType().IsEnum
				&& Builder.CanBeEvaluatedOnClient(node.Right)
				&& !Builder.CanBeEvaluatedOnClient(node.Left)
				&& (node.Left.UnwrapConvert() is MemberExpression)
				&& ReadsRegisteredEnumColumn(node.Left))
			{
				return Visit(Expression.Condition(
					Expression.NotEqual(node.Left, Expression.Constant(null, node.Left.Type)),
					Expression.Convert(node.Left, node.Type),
					node.Right.Type == node.Type ? node.Right : Expression.Convert(node.Right, node.Type)));
			}

			// Handle client-side coalesce
			if (_buildPurpose is BuildPurpose.Expression && node.NodeType == ExpressionType.Coalesce && !_buildFlags.HasFlag(BuildFlags.ForSetProjection))
			{
				var right = Visit(node.Right);
				if (right is not SqlPlaceholderExpression)
				{
					return base.VisitBinary(node);
				}
			}

			if (!shouldSkipSqlConversion && TryConvertToSql(node, out var sqlResult))
			{
				return sqlResult;
			}

			if (HandleValue(node, out var sqlValue))
				return Visit(sqlValue);

			if (_buildPurpose is BuildPurpose.Expression)
			{
				if (IsOrderedByMappedNumber(node))
					return SqlErrorExpression.EnsureError(node, node.Type);

				return base.VisitBinary(node);
			}

			if (HandleBinary(node, out var translated))
				return translated; // Do not Visit again

			var exposed = Builder.ConvertSingleExpression(node);

			if (!IsSame(exposed, node))
				return Visit(exposed);

			return base.VisitBinary(node);
		}

		bool HandleBinary(BinaryExpression node, out Expression translated)
		{
			switch (node.NodeType)
			{
				case ExpressionType.Equal:
				case ExpressionType.NotEqual:
				case ExpressionType.GreaterThan:
				case ExpressionType.GreaterThanOrEqual:
				case ExpressionType.LessThan:
				case ExpressionType.LessThanOrEqual:
				{
					return HandleBinaryComparison(node, out translated);
				}

				case ExpressionType.AndAlso:
				case ExpressionType.OrElse:
				{
					return HandleBinaryLogical(node, out translated);
				}

				case ExpressionType.ArrayIndex:
				{
					if (HandleSqlRelated(node, out translated!))
					{
						translated = Visit(translated);
						return true;
					}

					if (HandleValue(node, out translated!))
					{
						translated = Visit(translated);
						return true;
					}

					break;
				}

				case ExpressionType.And:
				case ExpressionType.Or:
				{
					if (node.Type == typeof(bool))
						goto case ExpressionType.AndAlso;
					goto case ExpressionType.Add;
				}

				case ExpressionType.Add:
				case ExpressionType.AddChecked:
				case ExpressionType.Divide:
				case ExpressionType.ExclusiveOr:
				case ExpressionType.Modulo:
				case ExpressionType.Multiply:
				case ExpressionType.MultiplyChecked:
				case ExpressionType.Power:
				case ExpressionType.Subtract:
				case ExpressionType.SubtractChecked:
				case ExpressionType.Coalesce:
				{
					return HandleBinaryMath(node, out translated);
				}
			}

			translated = node;
			return false;
		}

		bool HandleBinaryComparison(BinaryExpression node, out Expression translated)
		{
			translated = node;

			Expression left;
			Expression right;
			using (UsingAlias(null))
			using (UsingComparedOperand())
			using (UsingColumnDescriptor(null))
			{
				left  = Visit(node.Left);
				right = Visit(node.Right);
			}

			if (node.NodeType is ExpressionType.Equal or ExpressionType.NotEqual)
			{
				if (HandleEquality(node.NodeType is ExpressionType.NotEqual,    left,  right, out var optimized)
				    || HandleEquality(node.NodeType is ExpressionType.NotEqual, right, left,  out optimized))

				{
					optimized = Visit(optimized);
					if (_buildPurpose is BuildPurpose.Sql && optimized is not SqlPlaceholderExpression)
						return true;

					translated = optimized;
					return true;
				}
			}

			Expression compareExpr;
			using (UsingAlias(null))
			using (UsingColumnDescriptor(null))
			{
				compareExpr = ConvertCompareExpression(node.NodeType, node.Left, node.Right, node);
			}

			if (IsSame(compareExpr, node))
				return false;

			if (compareExpr is SqlErrorExpression error)
			{
				if (_buildPurpose is BuildPurpose.Expand)
				{
					translated = base.VisitBinary(node);
					return true;
				}

				if (_buildPurpose is BuildPurpose.Sql && error.Message is null)
				{
					return true;
				}
			}

			translated = Visit(compareExpr);
			return true;
		}

		bool HandleBinaryLogical(BinaryExpression node, out Expression translated)
		{
			translated = node;

			var stack = new Stack<Expression>();

			List<Expression>? clientItems = null;
			List<Expression>? allItems    = null;

			var items  = new List<Expression>();
			var binary = node;

			stack.Push(binary.Right);
			stack.Push(binary.Left);
			while (stack.Count > 0)
			{
				var item = stack.Pop();
				if (item.NodeType == node.NodeType)
				{
					binary = (BinaryExpression)item;
					stack.Push(binary.Right);
					stack.Push(binary.Left);
				}
				else
				{
					if (!CanTryHandleValue(item))
					{
						items.Add(item);
					}
					else
					{
						(clientItems ??= []).Add(item);
						allItems ??= [.. items];
					}

					allItems?.Add(item);
				}
			}

			var predicates = new List<ISqlPredicate?>(items.Count + clientItems?.Count > 0 ? 1 : 0);
			var hasError   = false;

			using var saveAlias            = UsingAlias(null);
			using var saveColumnDescriptor = UsingColumnDescriptor(null);

			var errorOffset = 0;

			if (clientItems?.Count > 1)
			{
				var clientCondition = clientItems.Aggregate(node.NodeType == ExpressionType.AndAlso ? Expression.AndAlso : Expression.OrElse);

				if (HandleValue(clientCondition, out var translatedValue))
				{
					translatedValue = Visit(translatedValue);

					if (translatedValue is SqlPlaceholderExpression valuePlaceholder)
					{
						var valuePredicateSql = ConvertExpressionToPredicate(valuePlaceholder.Sql);
						if (valuePredicateSql != null)
						{
							predicates.Add(valuePredicateSql);
							errorOffset = 1;
						}
					}
				}
			}

			if (predicates.Count == 0 && clientItems != null)
			{
				items = allItems!;
			}

			foreach (var predicateExpr in items)
			{
				var            translatedPredicate = Visit(predicateExpr);
				ISqlPredicate? predicateSql        = null;

				if (translatedPredicate is SqlPlaceholderExpression placeholder)
				{
					predicateSql = ConvertExpressionToPredicate(ReadAsTheReaderReadsNested(predicateExpr, placeholder).Sql);
				}

				if (predicateSql is null)
				{
					if (_buildPurpose is BuildPurpose.Sql)
					{
						if (translatedPredicate is SqlErrorExpression)
							translated = SqlErrorExpression.EnsureError(translatedPredicate, typeof(bool));
						else
							translated = SqlErrorExpression.EnsureError(predicateExpr, typeof(bool));
						return true;
					}

					hasError = true;
				}

				predicates.Add(predicateSql);
			}

			translated = node;

			if (hasError)
			{
				// replace translated nodes
				for (var index = errorOffset; index < predicates.Count; index++)
				{
					var predicateSql = predicates[index];
					var itemNode     = items[index - errorOffset];
					if (predicateSql is not null)
					{
						if (predicateSql is not ISqlExpression sqlExpr)
						{
							sqlExpr = new SqlSearchCondition(false, canBeUnknown: null, predicateSql);
						}

						var placeholder = itemNode as SqlPlaceholderExpression ?? CreatePlaceholder(sqlExpr, itemNode);
						translated = translated.Replace(itemNode, placeholder);
					}
					else
					{
						var translatedNode = Visit(itemNode);
						if (!ReferenceEquals(itemNode, translatedNode))
						{
							translated = translated.Replace(itemNode, translatedNode);
						}
					}
				}

				return true;
			}

			var condition = new SqlSearchCondition(node.NodeType is ExpressionType.OrElse or ExpressionType.Or, canBeUnknown: null, predicates!);
			translated = CreatePlaceholder(condition, node);

			return true;
		}

		bool HandleBinaryMath(BinaryExpression node, out Expression translated)
		{
			translated = node;

			var left  = node.Left;
			var right = node.Right;

			// DateTime/DateTimeOffset subtraction yields a TimeSpan duration with no portable SQL
			// representation, so evaluate it client-side (preserves full .NET tick precision). The
			// (a - b).TotalDays/TotalHours/... forms are rewritten to Sql.DateDiff earlier, in
			// ExposeExpressionVisitor.ConvertMemberAccess, so only the bare-duration projection reaches here.
			if (node.NodeType is ExpressionType.Subtract or ExpressionType.SubtractChecked)
			{
				var leftType  = node.Left.Type.UnwrapNullableType();
				var rightType = node.Right.Type.UnwrapNullableType();
				if ((leftType  == typeof(DateTime) || leftType  == typeof(DateTimeOffset))
					&& (rightType == typeof(DateTime) || rightType == typeof(DateTimeOffset)))
				{
					translated = base.VisitBinary(node);
					return true;
				}
			}

			var shouldCheckColumn = node.Left.Type.UnwrapNullableType() == node.Right.Type.UnwrapNullableType();

			if (shouldCheckColumn)
			{
				right = right.Unwrap();
			}
			else
			{
				left  = left.Unwrap();
				right = right.Unwrap();
			}

			SuggestedDescriptor columnDescriptor = default;
			switch (node.NodeType)
			{
				case ExpressionType.Divide:
				case ExpressionType.Multiply:
				case ExpressionType.MultiplyChecked:
				case ExpressionType.Power:
				{
					columnDescriptor = SuggestColumnDescriptor(left, right);

					// A factor is not a stored value: the converter or unit of the column beside it does not apply.
					if (columnDescriptor.Descriptor is { ValueConverter: not null } or { DurationUnit: not null }
						|| columnDescriptor.ForConstants is { ValueConverter: not null } or { DurationUnit: not null })
						columnDescriptor = default;

					break;
				}

				case ExpressionType.Add:
				case ExpressionType.AddChecked:
				case ExpressionType.And:
				case ExpressionType.ExclusiveOr:
				case ExpressionType.Modulo:
				case ExpressionType.Or:
				case ExpressionType.Subtract:
				case ExpressionType.SubtractChecked:
				case ExpressionType.Coalesce:

				case ExpressionType.Equal:
				case ExpressionType.NotEqual:
				case ExpressionType.GreaterThan:
				case ExpressionType.GreaterThanOrEqual:
				case ExpressionType.LessThan:
				case ExpressionType.LessThanOrEqual:
				{
					columnDescriptor = SuggestColumnDescriptor(left, right);
					break;
				}
			}

			if (left.Type != right.Type)
			{
				if (!left.Type.IsEnum && right.Type.IsEnum)
				{
					// do nothing
				}
				else if (left.Type.UnwrapNullableType() != right.Type.UnwrapNullableType())
					columnDescriptor = default;
			}

			Expression leftExpr;
			Expression rightExpr;

			var leftKeepsNull  = IsOperandOutsideDefaultDomain(node, node.Left);
			var rightKeepsNull = IsOperandOutsideDefaultDomain(node, node.Right);

			using (UsingSuggestedDescriptor(columnDescriptor))
			{
				using (UsingBuildFlags(leftKeepsNull ? _buildFlags & ~BuildFlags.ValueOfProjection : _buildFlags))
					leftExpr = UpdateNesting(Visit(left));

				using (UsingBuildFlags(rightKeepsNull ? _buildFlags & ~BuildFlags.ValueOfProjection : _buildFlags))
					rightExpr = UpdateNesting(Visit(right));
			}

			if (leftExpr is not SqlPlaceholderExpression leftPlaceholder || rightExpr is not SqlPlaceholderExpression rightPlaceholder)
			{
				if (leftExpr is SqlErrorExpression leftError)
					translated = leftError.WithType(node.Type);
				else if (rightExpr is SqlErrorExpression rightError)
					translated = rightError.WithType(node.Type);
				else
					translated = base.VisitBinary(node);

				return true;
			}

			var l = leftPlaceholder.Sql;
			var r = rightPlaceholder.Sql;
			var t = node.Type;

			if (CombinesDivergentStorage(l, r, out var divergent))
			{
				translated = new SqlErrorExpression(node, divergent, node.Type);
				return true;
			}

			// A registered column beside another one stored differently, or beside a value that is not written as the column is: one
			// COALESCE cannot hold both in the terms of either.
			if (node.NodeType == ExpressionType.Coalesce
				&& IsRegisteredEnumColumn(leftExpr, out _, out var leftDescriptor, out var leftSource, node.Left.Type)
				&& (IsRegisteredEnumColumn(rightExpr, out _, out var rightDescriptor, out _, node.Right.Type)
					? AreStoredDifferently(leftDescriptor, rightDescriptor, leftSource)
					: CannotHoldValueBeside(leftDescriptor, leftSource, node.Right.Type.IsNullableType)))
			{
				translated = base.VisitBinary(node);
				return true;
			}

			if (!leftKeepsNull)
				l = ReadAsTheReaderReads(node.Left,  leftPlaceholder).Sql;

			if (!rightKeepsNull)
				r = ReadAsTheReaderReads(node.Right, rightPlaceholder).Sql;

			switch (node.NodeType)
			{
				case ExpressionType.Add            :
				case ExpressionType.AddChecked     : translated = CreatePlaceholder(new SqlBinaryExpression(t, l, "+", r, Precedence.Additive), node); break;
				case ExpressionType.And            : translated = CreatePlaceholder(new SqlBinaryExpression(t, l, "&", r, Precedence.Bitwise),        node); break;
				case ExpressionType.Divide         : translated = CreatePlaceholder(new SqlBinaryExpression(t, l, "/", r, Precedence.Multiplicative), node); break;
				case ExpressionType.ExclusiveOr    : translated = CreatePlaceholder(new SqlBinaryExpression(t, l, "^", r, Precedence.Bitwise),        node); break;
				case ExpressionType.Modulo         : translated = CreatePlaceholder(new SqlBinaryExpression(t, l, "%", r, Precedence.Multiplicative), node); break;
				case ExpressionType.Multiply       :
				case ExpressionType.MultiplyChecked: translated = CreatePlaceholder(new SqlBinaryExpression(t, l, "*", r, Precedence.Multiplicative), node); break;
				case ExpressionType.Or             : translated = CreatePlaceholder(new SqlBinaryExpression(t, l, "|", r, Precedence.Bitwise),      node); break;
				case ExpressionType.Power          : translated = CreatePlaceholder(new SqlFunction(MappingSchema.GetDbDataType(t), "Power", l, r), node); break;
				case ExpressionType.Subtract       :
				case ExpressionType.SubtractChecked: translated = CreatePlaceholder(new SqlBinaryExpression(t, l, "-", r, Precedence.Subtraction), node); break;
				case ExpressionType.Coalesce       : translated = CreatePlaceholder(new SqlCoalesceExpression(l, r), node); break;
				default                            :
					return false;
			}

			return true;
		}

		public override Expression VisitSqlAggregateLifterExpression(SqlAggregateLifterExpression node)
		{
			if (_buildPurpose == BuildPurpose.Sql && _buildFlags.HasFlag(BuildFlags.ForKeys))
			{
				if (node.InnerExpression is SqlPlaceholderExpression)
					return node.InnerExpression;
			}

			return base.VisitSqlAggregateLifterExpression(node);
		}

		static Expression SimplifyConvert(Expression expression)
		{
			expression = expression.UnwrapConvert();
			if (expression.NodeType == ExpressionType.TypeAs)
			{
				var unary = (UnaryExpression)expression;
				if (unary.Operand.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
					return SimplifyConvert(unary.Operand);
			}

			return expression;
		}

		bool HandleEquality(bool isNot, Expression expr1, Expression expr2, [NotNullWhen(true)] out Expression? result)
		{
			if (IsNull(expr1) == true)
			{
				if (expr2 is SqlAdjustTypeExpression)
				{
					// Usually SqlAdjustTypeExpression is created during collection navigation property translation or EagerLoading, so we can transform null equality to Any
					var elementType = expr2.Type.TryGetElementType(typeof(IEnumerable<>));
					if (elementType != null)
					{
						result = Expression.Call(typeof(Enumerable), nameof(Enumerable.Any), [elementType], expr2);
						if (!isNot)
							result = Expression.Not(result);

						return true;
					}
				}
				else
				{
					var unwrapped2 = SimplifyConvert(expr2);
					if (unwrapped2 is SqlGenericConstructorExpression)
					{
						result = ExpressionInstances.Boolean(isNot);
						return true;
					}

					if (unwrapped2 is SqlDefaultIfEmptyExpression defaultIfEmpty)
					{
						var testCondition = defaultIfEmpty.NotNullExpressions.Select(SequenceHelper.MakeNotNullCondition).Aggregate(Expression.AndAlso);
						if (!isNot)
							testCondition = Expression.Not(testCondition);
						result = testCondition;
						return true;
					}

					if (unwrapped2 is ConditionalExpression conditional)
					{
						if (IsNull(conditional.IfTrue) == true)
						{
							if (!isNot)
							{
								result = conditional.Test;
							}
							else
							{
								result = Expression.Not(conditional.Test);
							}

							return true;
						}
					}
				}
			}

			result = null;
			return false;
		}

		protected override Expression VisitTypeBinary(TypeBinaryExpression node)
		{
			if (IsSqlOrExpression())
			{
				var tableContext = SequenceHelper.GetTableContext(Builder, node.Expression);

				if (tableContext != null)
				{
					return Visit(MakeIsPredicateExpression(tableContext, node));
				}
			}

			return base.VisitTypeBinary(node);
		}

		static bool? IsNull(Expression sqlExpr)
		{
			return sqlExpr switch
			{
				{ IsNullValue: true }                                                    => true,
				SqlGenericConstructorExpression or MemberInitExpression or NewExpression => false,
				SqlPlaceholderExpression placeholder                                     => placeholder.Sql.IsNullValue,
				_                                                                        => null,
			};
		}

		#region SearchCondition

		public void BuildSearchCondition(IBuildContext? context, Expression expression, SqlSearchCondition searchCondition)
		{
			if (!BuildSearchCondition(context, expression, searchCondition, out var error))
			{
				throw error.CreateException();
			}
		}

		static Expression? GetSearchConditionError(Expression expression)
		{
			var found = SequenceHelper.FindError(expression);

			if (found != null)
				return found;

			return FindErrorExpression(expression);

			static Expression? FindErrorExpression(Expression expression)
			{
				return expression switch
				{
					BinaryExpression { Left: not SqlPlaceholderExpression, Right: not SqlPlaceholderExpression } =>
						expression,

					BinaryExpression { Left: var left, Right: var right } =>
						FindErrorExpression(left) ?? FindErrorExpression(right),

					SqlPlaceholderExpression => null,

					_ => expression,
				};
			}
		}

		public bool BuildSearchCondition(IBuildContext? context, Expression expression, SqlSearchCondition searchCondition, [NotNullWhen(false)] out SqlErrorExpression? error)
		{
			using (UsingBuildContext(context ?? BuildContext))
			using (UsingBuildPurpose(BuildPurpose.Sql))
			using (UsingOutsideProjectionValue())
			{
				var result = Visit(expression);

				if (result is SqlPlaceholderExpression placeholder)
				{
					searchCondition.Add(ConvertExpressionToPredicate(placeholder.Sql));
					error = null;
					return true;
				}

				var errorExpr = GetSearchConditionError(result);
				if (errorExpr != null)
					error = SqlErrorExpression.EnsureError(errorExpr, expression.Type);
				else
					error = SqlErrorExpression.EnsureError(result, expression.Type);
				return false;
			}
		}

		#endregion

		bool TryConvertPredicate(MethodCallExpression node, out Expression result)
		{
			// Give a user-registered MemberTranslator the first shot (issue #5347) so a custom
			// translation (e.g. Contains on a string <-> jsonb column) wins over the built-in
			// predicate translation below.
			if (BuildContext != null && TranslateMember(BuildContext, node, out var translatedMember))
			{
				// In Expand a refusal is not the last word: the operands can still be parameters of a lambda that only a
				// later pass binds to a sequence (an association filter in an eager load, #6643). The call is kept for that
				// pass, which translates it or reports the error itself.
				if (IsSqlOrExpression() || !SequenceHelper.HasError(translatedMember))
				{
					result = translatedMember;
					return true;
				}
			}

			ISqlExpression? IsCaseSensitive(MethodCallExpression mc)
			{
				if (mc.Arguments.Count <= 1)
					return new SqlValue(typeof(bool?), null);

				if (!typeof(StringComparison).IsSameOrParentOf(mc.Arguments[1].Type))
					return new SqlValue(typeof(bool?), null);

				var arg = mc.Arguments[1];

				if (arg.NodeType is ExpressionType.Constant or ExpressionType.Default)
				{
					var comparison = (StringComparison)(Builder.EvaluateExpression(arg) ?? throw new InvalidOperationException());
					return new SqlValue(comparison is StringComparison.CurrentCulture
						or StringComparison.InvariantCulture
						or StringComparison.Ordinal);
				}

				var variable   = Expression.Variable(typeof(StringComparison), "c");
				var assignment = Expression.Assign(variable, arg);
				var expr       = (Expression)Expression.Equal(variable,   Expression.Constant(StringComparison.CurrentCulture));
				expr = Expression.OrElse(expr, Expression.Equal(variable, Expression.Constant(StringComparison.InvariantCulture)));
				expr = Expression.OrElse(expr, Expression.Equal(variable, Expression.Constant(StringComparison.Ordinal)));
				expr = Expression.Block(new[] { variable }, assignment, expr);

				var parameter = Builder.ParametersContext.BuildParameter(BuildContext, expr, columnDescriptor : null);
				if (parameter != null)
				{
					parameter.IsQueryParameter = false;
				}

				return parameter;
			}

			ISqlPredicate? predicate = null;

			if (node is { Method.Name: "Equals", Object: { }, Arguments.Count: 1 })
			{
				var receiver = node.Object;
				var argument = node.Arguments[0];

				// The parameter converter sees only the column's enum, which also accepts an enum mapped onto it: the other side's type decides.
				// Two client values never meet the column's converter.
				var guarded      = !(Builder.CanBeEvaluatedOnClient(receiver) && Builder.CanBeEvaluatedOnClient(argument));
				var receiverEnum = guarded && receiver.Type.UnwrapNullableType() is { IsEnum: true } re ? re : null;
				var argumentEnum = guarded && argument is UnaryExpression { NodeType: ExpressionType.Convert, Type.IsValueType: false } convert && convert.Operand.Type.UnwrapNullableType() is { IsEnum: true } ae ? ae : null;

				// A registered cast is its column only in SQL, so outside it the call is built whole in SQL, or left as written: in a
				// projection as == is, and in an eager load because its key is the predicate, not the columns it reads.
				if (_buildPurpose is not BuildPurpose.Sql && (IsRegisteredEnum(receiverEnum) || IsRegisteredEnum(argumentEnum)))
				{
					var clientSide = (_preferClientSide && !_buildFlags.HasFlag(BuildFlags.ForSetProjection)) || PreferClientCalculation(node);

					if (!clientSide && BuildSqlExpression(node) is SqlPlaceholderExpression sql)
					{
						result = sql;
						return true;
					}

					result = node;
					return false;
				}

				if (receiverEnum != null)
					argument = AsRegisteredEnumValue(argument, receiverEnum) ?? GuardEnumEqualsValue(argument, receiverEnum);

				if (argumentEnum != null)
				{
					if (AsRegisteredEnumValue(receiver, argumentEnum) is { } typedReceiver)
					{
						receiver = typedReceiver;
						argument = ((UnaryExpression)argument).Operand;
					}
					else
						receiver = GuardEnumEqualsValue(receiver, argumentEnum);
				}

				result = ConvertCompareExpression(ExpressionType.Equal, receiver, argument);
				return !IsSame(result, node);
			}

			using (UsingBuildFlags((_buildFlags | BuildFlags.ForKeys) & ~(BuildFlags.ForMemberRoot | BuildFlags.FunctionArgument)))
			{
				switch (node)
				{
					case { Method: { DeclaringType.IsStringType: true, Name: nameof(string.Contains) } }:
						predicate = CreateStringPredicate(node, SqlPredicate.SearchString.SearchKind.Contains, IsCaseSensitive(node));
						break;

					case { Method: { DeclaringType.IsStringType: true, Name: nameof(string.StartsWith) } }:
						predicate = CreateStringPredicate(node, SqlPredicate.SearchString.SearchKind.StartsWith, IsCaseSensitive(node));
						break;

					case { Method: { DeclaringType.IsStringType: true, Name: nameof(string.EndsWith) } }:
						predicate = CreateStringPredicate(node, SqlPredicate.SearchString.SearchKind.EndsWith, IsCaseSensitive(node));
						break;

					// static Contains(this src, item) extension methods
					case { Method: { DeclaringType: { } type, Name: nameof(Enumerable.Contains) } } when (
						type == typeof(Enumerable) ||
						(type == typeof(Queryable) && node.Arguments.Count == 2
							&& (Builder.CanBeEvaluatedOnClient(node.Arguments[0]) || UnwrapInlineArray(node.Arguments[0]) is { NodeType: ExpressionType.NewArrayInit }))
					):
						predicate = ConvertInPredicate(node.Arguments[1], node.Arguments[0]);
						break;

					// src.Contains(item) instance methods
					case { Method: { DeclaringType: { } type, Name: nameof(IList.Contains) } } when (
						typeof(IList).IsSameOrParentOf(type)         ||
						typeof(ICollection<>).IsSameOrParentOf(type) ||
						// IReadOnlyCollection<> doesn't declare Contains(), but derived (readonly) collection classes could.
						typeof(IReadOnlyCollection<>).IsSameOrParentOf(type)
					):
						predicate = ConvertInPredicate(node.Arguments[0], node.Object!);
						break;

					case
					{
						Method: { DeclaringType.IsMemoryExtensionsType: true, Name: "Contains" },
						Arguments:
						[
							MethodCallExpression
							{
								Method.Name: "op_Implicit",
								Type.Name  : "ReadOnlySpan`1" or "Span`1",
								Arguments  : [var spanSource],
							},
							var value,
							..
						],
					}:
						predicate = ConvertInPredicate(value, spanSource!.UnwrapConvertToSelf());
						break;

					case { Method: { DeclaringType: { } type, Name: nameof(Dictionary<,>.ContainsValue) } } when (
						typeof(Dictionary<,>).IsSameOrParentOf(type)
					):
						predicate = ConvertInPredicate(node.Arguments[0], ExpressionHelper.PropertyOrField(node.Object!, "Values"));
						break;

					case { Method: { DeclaringType: { } type, Name: nameof(IDictionary<,>.ContainsKey) } } when (
						typeof(IDictionary<,>).IsSameOrParentOf(type) ||
						typeof(IReadOnlyDictionary<,>).IsSameOrParentOf(type)
					):
						predicate = ConvertInPredicate(node.Arguments[0], ExpressionHelper.PropertyOrField(node.Object!, "Keys"));
						break;
				}
			}

			if (predicate != null)
			{
				var condition = new SqlSearchCondition(false).Add(predicate);
				result = CreatePlaceholder(condition, node);
				return true;
			}

			result = node;
			return false;
		}

		public TExpression UpdateNesting<TExpression>(TExpression expression)
			where TExpression : Expression
		{
			if (BuildContext == null)
				return expression;

			var corrected = Builder.UpdateNesting(BuildContext.SelectQuery, expression);

			return corrected;
		}

		internal static readonly MethodInfo CheckEnumEqualsArgumentMethod = MemberHelper.MethodOfGeneric(() => CheckEnumEqualsArgument<DataType>(null));

		// A client value that is or can hold an enum of another type (a typed enum, object, Enum, ValueType, an interface enums
		// implement) is checked per execution, so a null passes and any other enum fails as an unconvertible value does; a literal
		// is checked once, here, and stays a literal. Any other immutable value (one read off a constant instance) is not in the
		// cache key, so it is checked per execution too. The receiver's own enum and anything else are built as before.
		Expression GuardEnumEqualsValue(Expression value, Type enumType)
		{
			if (!Builder.CanBeEvaluatedOnClient(value))
				return value;

			var operand    = value.UnwrapConvertToObject();
			var underlying = operand.Type.UnwrapNullableType();

			if (underlying == enumType || !(underlying.IsEnum || !operand.Type.IsValueType && operand.Type.IsAssignableFrom(enumType)))
				return value;

			if (value.UnwrapConvert() is ConstantExpression { Value: var literal })
			{
				ThrowIfOtherEnum(literal, enumType);
				return value;
			}

			// A typed enum keeps its own type, so a null is built as master builds it.
			if (underlying.IsEnum)
			{
				var checkedOperand = BuildUnderValueMarker(operand, v => Expression.Call(CheckTypedEnumEqualsArgumentMethod.MakeGenericMethod(v.Type, enumType), v));
				return ReferenceEquals(operand, value) ? checkedOperand : Expression.Convert(checkedOperand, value.Type);
			}

			return BuildUnderValueMarker(value, v => Expression.Call(CheckEnumEqualsArgumentMethod.MakeGenericMethod(enumType), v));
		}

		bool IsRegisteredEnum(Type? enumType)
		{
			return enumType is { IsEnum: true }
				&& Converter.GetDefaultMappingFromEnumType(MappingSchema, enumType)?.UnwrapNullableType() is { IsEnum: true } mapped
				&& mapped != enumType;
		}

		internal static readonly MethodInfo ToRegisteredEnumMethod = MemberHelper.MethodOfGeneric(() => ToRegisteredEnum<DataType>(null));

		// E registered onto another enum by SetDefaultFromEnumType: E.Equals(object) matches only a boxed E, so the value is
		// compared as an E?, written as == writes it (through the registration, or E's own parameter converter).
		Expression? AsRegisteredEnumValue(Expression value, Type enumType)
		{
			if (Converter.GetDefaultMappingFromEnumType(MappingSchema, enumType)?.UnwrapNullableType() is not { IsEnum: true } mapped
				|| mapped == enumType
				|| !Builder.CanBeEvaluatedOnClient(value))
			{
				return null;
			}

			var operand = value.UnwrapConvertToObject();

			// Boxed by the compiler: an E is compared as == writes it, and GuardEnumEqualsValue refuses any other enum.
			if (operand.Type.UnwrapNullableType() is { IsEnum: true } operandEnum)
				return operandEnum == enumType ? operand : null;

			if (value.UnwrapConvert() is ConstantExpression)
				return Expression.Constant(ToRegisteredEnum(enumType, value.EvaluateExpression()), enumType.MakeNullable());

			return BuildUnderValueMarker(operand, v => Expression.Call(ToRegisteredEnumMethod.MakeGenericMethod(enumType), ExpressionHelpers.EnsureObject(v)));
		}

		// A Sql.Constant / Sql.Parameter request stays outermost, where it is read. The casts written over it, (E)(byte)Sql.Constant(n),
		// are applied to its argument.
		static Expression BuildUnderValueMarker(Expression value, Func<Expression, Expression> build)
		{
			return ExpressionHelpers.MoveValueMarkerOutside(value, unmarked => build(ReferenceEquals(unmarked, value) ? value : ConvertAs(value, unmarked)));

			static Expression ConvertAs(Expression converted, Expression operand)
			{
				return converted is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } convert
					? convert.Update(ConvertAs(convert.Operand, operand))
					: operand;
			}
		}

		internal static readonly MethodInfo ToRegisteredEnumItemsMethod = MemberHelper.MethodOfGeneric(() => ToRegisteredEnumItems<DataType>(null));

		static IEnumerable<TEnum?>? ToRegisteredEnumItems<TEnum>(IEnumerable? items)
			where TEnum : struct, Enum
		{
			return items?.Cast<object?>().Select(ToRegisteredEnum<TEnum>);
		}

		// (object)e searched in an object list, E registered onto another enum: each item compares as e.Equals(item) does, as an E?.
		void SearchAsRegisteredEnum(ref Expression value, ref Expression arr, NewArrayExpression? inline)
		{
			if (value is not UnaryExpression { NodeType: ExpressionType.Convert, Method: null, Type.IsValueType: false } boxing
				|| boxing.Operand.Type.UnwrapNullableType() is not { IsEnum: true } enumType
				|| Converter.GetDefaultMappingFromEnumType(MappingSchema, enumType)?.UnwrapNullableType() is not { IsEnum: true } mapped
				|| mapped == enumType
				|| Builder.CanBeEvaluatedOnClient(value))
			{
				return;
			}

			var itemType = enumType.MakeNullable();

			if (inline is { NodeType: ExpressionType.NewArrayInit })
			{
				var items = new List<Expression>(inline.Expressions.Count);

				foreach (var element in inline.Expressions)
				{
					var item = AsRegisteredEnumValue(element, enumType) ?? GuardEnumEqualsValue(element, enumType).UnwrapConvertToObject();

					if (item.Type.UnwrapNullableType() != enumType)
						return;

					items.Add(item.Type == itemType ? item : Expression.Convert(item, itemType));
				}

				arr = Expression.NewArrayInit(itemType, items);
			}
			else if (Builder.CanBeEvaluatedOnClient(arr))
				arr = Expression.Call(ToRegisteredEnumItemsMethod.MakeGenericMethod(enumType), Expression.Convert(arr, typeof(IEnumerable)));
			else
				return;

			value = boxing.Operand.Type == itemType ? boxing.Operand : Expression.Convert(boxing.Operand, itemType);
		}

		// A client (object)e searched among objects that are all boxed from e's enum (an E? boxes as its E or null) compares as e
		// does among the unboxed items, so the list is searched as one of that enum.
		bool TryUnboxRegisteredEnumItems(
			UnaryExpression                             value,
			NewArrayExpression?                         inline,
			[NotNullWhen(true)] out Expression?         unboxedValue,
			[NotNullWhen(true)] out NewArrayExpression? unboxedItems)
		{
			unboxedValue = null;
			unboxedItems = null;

			if (value is not { NodeType: ExpressionType.Convert, Method: null, Type.IsValueType: false }
				|| value.Operand.Type.UnwrapNullableType() is not { IsEnum: true } enumType
				|| Converter.GetDefaultMappingFromEnumType(MappingSchema, enumType)?.UnwrapNullableType() is not { IsEnum: true } mapped
				|| mapped == enumType
				|| inline is not { NodeType: ExpressionType.NewArrayInit }
				|| !Builder.CanBeEvaluatedOnClient(value))
			{
				return false;
			}

			var nullable = value.Operand.Type.IsNullableType;
			var operands = new List<Expression>(inline.Expressions.Count);

			foreach (var element in inline.Expressions)
			{
				if (element is not UnaryExpression { NodeType: ExpressionType.Convert, Method: null, Type.IsValueType: false } boxing
					|| boxing.Operand.Type.UnwrapNullableType() != enumType)
				{
					return false;
				}

				nullable |= boxing.Operand.Type.IsNullableType;
				operands.Add(boxing.Operand);
			}

			var itemType = nullable ? enumType.MakeNullable() : enumType;

			unboxedValue = value.Operand.Type == itemType ? value.Operand : Expression.Convert(value.Operand, itemType);
			unboxedItems = Expression.NewArrayInit(itemType, operands.Select(o => o.Type == itemType ? o : Expression.Convert(o, itemType)));

			return true;
		}

		static TEnum? ToRegisteredEnum<TEnum>(object? value)
			where TEnum : struct, Enum
		{
			return (TEnum?)ToRegisteredEnum(typeof(TEnum), value);
		}

		static object? ToRegisteredEnum(Type enumType, object? value)
		{
			if (value != null && value.GetType() != enumType)
				throw new LinqToDBConvertException(string.Format(CultureInfo.InvariantCulture, ErrorHelper.Error_CannotConvertValue, value, value.GetType().FullName, enumType.FullName));

			return value;
		}

		internal static readonly MethodInfo CheckTypedEnumEqualsArgumentMethod = MemberHelper.MethodOfGeneric(() => CheckTypedEnumEqualsArgument<DataType, DataType>(default));

		static TValue CheckTypedEnumEqualsArgument<TValue, TEnum>(TValue value)
			where TEnum : struct, Enum
		{
			ThrowIfOtherEnum(value, typeof(TEnum));
			return value;
		}

		static object? CheckEnumEqualsArgument<TEnum>(object? value)
			where TEnum : struct, Enum
		{
			ThrowIfOtherEnum(value, typeof(TEnum));
			return value;
		}

		// TEnum.Equals(object) is false for a boxed enum of another type: fail as an unconvertible value does, instead of matching through the column's enum.
		static void ThrowIfOtherEnum(object? value, Type enumType)
		{
			if (value is Enum && value.GetType() != enumType)
				throw new LinqToDBConvertException(string.Format(CultureInfo.InvariantCulture, ErrorHelper.Error_CannotConvertValue, value, value.GetType().FullName, enumType.FullName));
		}

		ISqlPredicate ConvertExpressionToPredicate(ISqlExpression sqlExpression, bool withNull = false, bool forceEquality = false)
		{
			if (sqlExpression is ISqlPredicate predicate)
				return predicate;

			if (sqlExpression is SqlParameterizedExpressionBase { IsPredicate: true })
				return new SqlPredicate.Expr(sqlExpression);

			var columnDescriptor = QueryHelper.GetColumnDescriptor(sqlExpression);
			var valueConverter   = columnDescriptor?.ValueConverter;

			if (!Builder.DataContext.SqlProviderFlags.SupportsBooleanType
			    || forceEquality
			    || valueConverter != null
			    || (columnDescriptor != null && columnDescriptor.GetDbDataType(true).DataType is not DataType.Boolean))
			{
				using (UsingColumnDescriptor(columnDescriptor))
				{
					SqlPlaceholderExpression? trueValue;
					SqlPlaceholderExpression? falseValue;

					using (UsingAlias("true_value"))
					{
						trueValue = Visit(ExpressionInstances.True) as SqlPlaceholderExpression;
					}

					using (UsingAlias("false_value"))
					{
						falseValue = Visit(ExpressionInstances.False) as SqlPlaceholderExpression;
					}

					if (trueValue != null && falseValue != null)
					{
						predicate = new SqlPredicate.IsTrue(sqlExpression, trueValue.Sql, falseValue.Sql, withNull && DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeClr ? false : null, false);
						return predicate;
					}
				}
			}

			predicate = new SqlPredicate.Expr(sqlExpression);

			return predicate;
		}

		ISqlPredicate? MakeIsTrueCheck(ISqlExpression sqlExpression)
		{
			var descriptor = QueryHelper.GetColumnDescriptor(sqlExpression);

			using (UsingColumnDescriptor(descriptor))
			{
				var trueValue  = UpdateNesting(Visit(ExpressionInstances.True));
				var falseValue = UpdateNesting(Visit(ExpressionInstances.False));

				if (trueValue is not SqlPlaceholderExpression trueSql || falseValue is not SqlPlaceholderExpression falseSql)
					return null;

				return new SqlPredicate.IsTrue(sqlExpression, trueSql.Sql, falseSql.Sql, DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeClr ? false : null, false);
			}
		}

		static bool IsNullExpression(Expression expression)
		{
			return expression switch
			{
				{ IsNullValue: true }                => true,
				SqlPlaceholderExpression placeholder => placeholder.Sql.IsNullValue,
				_                                    => false,
			};
		}

		#region ConvertCompare

		public bool TryGenerateComparison(
			IBuildContext?                               context,
			Expression                                   left,
			Expression                                   right,
			[NotNullWhen(true)] out  SqlSearchCondition? searchCondition,
			[NotNullWhen(false)] out SqlErrorExpression? error,
			BuildPurpose?                                buildPurpose = default)
		{
			using (UsingBuildContext(context))
			using (UsingBuildPurpose(buildPurpose ?? _buildPurpose))
			{
				var expr = ConvertCompareExpression(ExpressionType.Equal, left, right);

				if (expr is SqlPlaceholderExpression { Sql: SqlSearchCondition sc })
				{
					searchCondition = sc;
					error           = null;
					return true;
				}

				searchCondition = null;
				error           = SqlErrorExpression.EnsureError(expr, typeof(bool));

				return false;
			}
		}

		public SqlSearchCondition GenerateComparison(
			IBuildContext? context,
			Expression     left,
			Expression     right,
			BuildPurpose?  buildPurpose = default)
		{
			using (UsingBuildContext(context))
			using (UsingBuildPurpose(buildPurpose ?? _buildPurpose))
			{
				var expr = ConvertCompareExpression(ExpressionType.Equal, left, right);

				return expr switch
				{
					SqlPlaceholderExpression { Sql: SqlSearchCondition sc } => sc,
					SqlErrorExpression error => throw error.CreateException(),
					_ => throw new SqlErrorExpression($"Could not compare '{SqlErrorExpression.PrepareExpressionString(left)}' with {SqlErrorExpression.PrepareExpressionString(right)}", typeof(bool)).CreateException(),
				};
			}
		}

		Expression ConvertCompareExpression(ExpressionType nodeType, Expression left, Expression right, Expression? originalExpression = null)
		{
			Expression GetOriginalExpression()
			{
				if (originalExpression != null)
					return originalExpression;

				var origRight = right;
				var origLeft  = left;
				if (origRight.Type != origLeft.Type)
				{
					if (origRight.Type.CanConvertTo(origLeft.Type))
						origRight = Expression.Convert(origRight, origLeft.Type);
					else if (left.Type.CanConvertTo(origLeft.Type))
						origLeft = Expression.Convert(origLeft, right.Type);
				}
				else
				{
					if (nodeType is ExpressionType.Equal or ExpressionType.NotEqual)
					{
						// Fore generating Path for SqlPlaceholderExpression
						if (!origRight.Type.IsPrimitive)
						{
							return new SqlPathExpression(
								new[] { origLeft, Expression.Constant(nodeType), origRight },
								typeof(bool));
						}
					}
				}

				return Expression.MakeBinary(nodeType, origLeft, origRight);
			}

			Expression GenerateNullComparison(Expression placeholdersExpression, bool isNot)
			{
				// Object comparisons compare identities, not values of the projection.
				using var outside = UsingOutsideProjectionValue();

				var condition = CollectNullCompareExpressionExpression(placeholdersExpression);

				if (condition == null)
					return GetOriginalExpression();

				if (isNot)
					condition = Expression.Not(condition);

				condition = OptimizeExpression(condition);

				if (Visit(condition) is SqlPlaceholderExpression converted)
					return converted;

				return GetOriginalExpression();
			}

			Expression? CollectNullCompareExpressionExpression(Expression current)
			{
				if (IsNullExpression(current))
					return ExpressionInstances.True;

				return current switch
				{
					{ NodeType: ExpressionType.Constant or ExpressionType.Default } or SqlPlaceholderExpression =>
						current.Type.IsValueType ? null : Expression.Equal(current, Expression.Constant(null, current.Type)),

					SqlGenericConstructorExpression => ExpressionInstances.False,

					SqlDefaultIfEmptyExpression defaultIfEmptyExpression =>
						Expression.Not(defaultIfEmptyExpression.NotNullExpressions.Select(SequenceHelper.MakeNotNullCondition).Aggregate(Expression.OrElse)),

					ConditionalExpression conditionalExpression when (
						CollectNullCompareExpressionExpression(conditionalExpression.IfTrue) is { } trueCondition
						&& CollectNullCompareExpressionExpression(conditionalExpression.IfFalse) is { } falseCondition
					) => Expression.OrElse(
						Expression.AndAlso(conditionalExpression.Test,                 trueCondition),
						Expression.AndAlso(Expression.Not(conditionalExpression.Test), falseCondition)
					),

					ContextRefExpression { BuildContext: IBuildProxy proxy } => CollectNullCompareExpressionExpression(proxy.InnerExpression),

					_ => null,
				};
			}

			Expression GeneratePathComparison(Expression leftOriginal, Expression leftParsed, Expression rightOriginal, Expression rightParsed)
			{
				using var outside = UsingOutsideProjectionValue();

				var predicateExpr = GeneratePredicate(leftOriginal, leftParsed, rightOriginal, rightParsed);
				if (predicateExpr == null)
					return GetOriginalExpression();

				if (Visit(predicateExpr) is SqlPlaceholderExpression converted)
					return converted;

				return GetOriginalExpression();
			}

			Expression? GeneratePredicate(Expression leftOriginal, Expression leftParsed, Expression rightOriginal, Expression rightParsed)
			{
				Expression? predicateExpr = null;

				if (leftParsed is SqlGenericConstructorExpression genericLeft)
				{
					predicateExpr = BuildPredicateExpression(genericLeft, null, rightOriginal);
				}

				if (predicateExpr != null)
					return predicateExpr;

				if (rightParsed is SqlGenericConstructorExpression genericRight)
				{
					predicateExpr = BuildPredicateExpression(genericRight, null, leftOriginal);
				}

				if (predicateExpr != null)
					return predicateExpr;

				if (leftParsed is ConditionalExpression condLeft)
				{
					if (condLeft.IfTrue is SqlGenericConstructorExpression genericTrue)
					{
						predicateExpr = BuildPredicateExpression(genericTrue, leftOriginal, rightOriginal);
					}
					else if (condLeft.IfFalse is SqlGenericConstructorExpression genericFalse)
					{
						predicateExpr = BuildPredicateExpression(genericFalse, leftOriginal, rightOriginal);
					}

					/*if (predicateExpr == null)
						predicateExpr = GeneratePredicate(leftOriginal, condLeft.IfTrue, rightOriginal, rightParsed);
					if (predicateExpr == null)
						predicateExpr = GeneratePredicate(leftOriginal, condLeft.IfFalse, rightOriginal, rightParsed);*/
				}

				if (predicateExpr != null)
					return predicateExpr;

				if (rightParsed is ConditionalExpression condRight)
				{
					if (condRight.IfTrue is SqlGenericConstructorExpression genericTrue)
					{
						predicateExpr = BuildPredicateExpression(genericTrue, leftOriginal, rightOriginal);
					}
					else if (condRight.IfFalse is SqlGenericConstructorExpression genericFalse)
					{
						predicateExpr = BuildPredicateExpression(genericFalse, leftOriginal, rightOriginal);
					}

					/*if (predicateExpr == null)
						predicateExpr = GeneratePredicate(leftOriginal, leftParsed, condRight.IfTrue, rightParsed);
					if (predicateExpr == null)
						predicateExpr = GeneratePredicate(leftOriginal, leftParsed, condRight.IfFalse, rightParsed);*/
				}

				return predicateExpr;
			}

			Expression? BuildPredicateExpression(SqlGenericConstructorExpression genericConstructor, Expression? rootLeft, Expression rootRight)
			{
				if (genericConstructor.Assignments.Count == 0)
					return null;

				var operations = genericConstructor.Assignments
					.Select(a => Expression.Equal(
						rootLeft == null ? a.Expression : Expression.MakeMemberAccess(rootLeft, a.MemberInfo),
						Expression.MakeMemberAccess(rootRight, a.MemberInfo))
					);

				var result = (Expression)operations.Aggregate(Expression.AndAlso);
				if (nodeType == ExpressionType.NotEqual)
					result = Expression.Not(result);

				return result;
			}

			Expression GenerateConstructorComparison(SqlGenericConstructorExpression leftConstructor, SqlGenericConstructorExpression rightConstructor)
			{
				using var outside = UsingOutsideProjectionValue();

				var strict = (leftConstructor.ConstructType, rightConstructor.ConstructType) is
					(SqlGenericConstructorExpression.CreateType.Full, SqlGenericConstructorExpression.CreateType.Full)
					or (SqlGenericConstructorExpression.CreateType.New, SqlGenericConstructorExpression.CreateType.New)
					or (SqlGenericConstructorExpression.CreateType.MemberInit, SqlGenericConstructorExpression.CreateType.MemberInit);

				var isNot           = nodeType == ExpressionType.NotEqual;
				var searchCondition = new SqlSearchCondition(isNot);
				var usedMembers     = new HashSet<MemberInfo>(MemberInfoEqualityComparer.Default);

				// The members as written, parsed only for a pair of nested objects or one holding a registered enum's column: a client
				// value beside it was built on its own, without the column it is compared with.
				SqlGenericConstructorExpression? writtenLeft  = null;
				SqlGenericConstructorExpression? writtenRight = null;
				var                              written      = false;

				foreach (var leftAssignment in leftConstructor.Assignments)
				{
					var found = rightConstructor.Assignments.FirstOrDefault(a =>
						MemberInfoEqualityComparer.Default.Equals(a.MemberInfo, leftAssignment.MemberInfo));

					if (found == null && strict)
					{
						// fail fast and prepare correct error expression
						return new SqlErrorExpression(Expression.MakeMemberAccess(right, leftAssignment.MemberInfo));
					}

					var rightExpression = found?.Expression;
					if (rightExpression == null)
					{
						rightExpression = Expression.Default(leftAssignment.Expression.Type);
					}
					else
					{
						usedMembers.Add(found!.MemberInfo);
					}

					var leftMember  = leftAssignment.Expression;
					var rightMember = rightExpression;

					if (found != null)
						InWrittenTerms(ref leftMember, ref rightMember, w => FindWrittenMember(w, leftAssignment.MemberInfo));

					var predicateExpr = ConvertCompareExpression(nodeType, leftMember, rightMember);
					if (predicateExpr is not SqlPlaceholderExpression { Sql: SqlSearchCondition sc })
					{
						if (strict)
						{
							return (leftAssignment.Expression, rightExpression) switch
							{
								(SqlPlaceholderExpression, not SqlPlaceholderExpression) => SqlErrorExpression.EnsureError(rightExpression,           typeof(bool)),
								(not SqlPlaceholderExpression, SqlPlaceholderExpression) => SqlErrorExpression.EnsureError(leftAssignment.Expression, typeof(bool)),
								_                                                        => GetOriginalExpression(),
							};
						}

						continue;
					}

					searchCondition.Predicates.Add(sc.MakeNot(isNot));
				}

				foreach (var rightAssignment in rightConstructor.Assignments)
				{
					if (usedMembers.Contains(rightAssignment.MemberInfo))
						continue;

					if (strict)
					{
						// fail fast and prepare correct error expression
						return new SqlErrorExpression(Expression.MakeMemberAccess(left, rightAssignment.MemberInfo));
					}

					var leftExpression = Expression.Default(rightAssignment.Expression.Type);

					var predicateExpr = ConvertCompareExpression(nodeType, leftExpression, rightAssignment.Expression);
					if (predicateExpr is not SqlPlaceholderExpression { Sql: SqlSearchCondition sc })
					{
						if (strict)
							return predicateExpr;
						continue;
					}

					searchCondition.Predicates.Add(sc.MakeNot(isNot));
				}

				if (usedMembers.Count == 0)
				{
					if (leftConstructor.Parameters.Count > 0 && leftConstructor.Parameters.Count == rightConstructor.Parameters.Count)
					{
						for (var index = 0; index < leftConstructor.Parameters.Count; index++)
						{
							var leftParam  = leftConstructor.Parameters[index];
							var rightParam = rightConstructor.Parameters[index];

							var leftValue  = leftParam.Expression;
							var rightValue = rightParam.Expression;
							var position   = index;

							InWrittenTerms(ref leftValue, ref rightValue, w => w != null && position < w.Parameters.Count ? w.Parameters[position].Expression : null);

							var predicateExpr = ConvertCompareExpression(nodeType, leftValue, rightValue);
							if (predicateExpr is not SqlPlaceholderExpression { Sql: SqlSearchCondition sc })
							{
								if (strict)
									return GetOriginalExpression();
								continue;
							}

							searchCondition.Predicates.Add(sc.MakeNot(isNot));
						}

					}
					else
						return GetOriginalExpression();
				}

				return CreatePlaceholder(searchCondition, GetOriginalExpression());

				// A pair holding a registered enum's column: the client value beside it was built on its own and is rebuilt in the
				// column's terms. A pair of nested objects holding a registered enum is compared from what was written, so the
				// nested comparison can do the same.
				void InWrittenTerms(ref Expression leftValue, ref Expression rightValue, Func<SqlGenericConstructorExpression?, Expression?> writtenOf)
				{
					var nested = leftValue is SqlGenericConstructorExpression && rightValue is SqlGenericConstructorExpression;

					if (!nested && !IsRegisteredEnumColumn(leftValue, out _, out _, out _) && !IsRegisteredEnumColumn(rightValue, out _, out _, out _))
						return;

					if (!written)
					{
						writtenLeft  = Builder.ParseGenericConstructor(left.UnwrapConvertToObject(),  ProjectFlags.SQL | ProjectFlags.Keys, null) as SqlGenericConstructorExpression;
						writtenRight = Builder.ParseGenericConstructor(right.UnwrapConvertToObject(), ProjectFlags.SQL | ProjectFlags.Keys, null) as SqlGenericConstructorExpression;
						written      = true;
					}

					if (nested)
					{
						if (writtenOf(writtenLeft) is { } nestedLeft && writtenOf(writtenRight) is { } nestedRight
							&& (HoldsRegisteredEnum(nestedLeft) || HoldsRegisteredEnum(nestedRight)))
						{
							leftValue  = nestedLeft;
							rightValue = nestedRight;
						}

						return;
					}

					if (!TryCompareWithRegisteredEnumColumn(ref leftValue, ref rightValue, writtenOf(writtenRight)))
						TryCompareWithRegisteredEnumColumn(ref rightValue, ref leftValue, writtenOf(writtenLeft));
				}

				bool HoldsRegisteredEnum(Expression writtenObject)
				{
					return Builder.ParseGenericConstructor(writtenObject.UnwrapConvertToObject(), ProjectFlags.SQL | ProjectFlags.Keys, null) is SqlGenericConstructorExpression nestedObject
						&& nestedObject.Assignments.Select(static a => a.Expression).Concat(nestedObject.Parameters.Select(static p => p.Expression))
							.Any(e => e.Type.UnwrapNullableType() is { IsEnum: true } enumType
								&& Converter.GetDefaultMappingFromEnumType(MappingSchema, enumType)?.UnwrapNullableType() is { IsEnum: true } mapped
								&& mapped != enumType);
				}
			}

			// The operands as written: once restored and collapsed, (T?)x reads as x.
			var leftWritten  = left;
			var rightWritten = right;

			if (!RestoreCompare(ref left, ref right))
				RestoreCompare(ref right, ref left);

			// After RestoreCompare, never before: it pattern-matches on the nested shape itself (the
			// lifted char cases, and its own double-conversion branch), so collapsing first hides the
			// operands it is looking for.
			left  = CollapseNullableConvert(left);
			right = CollapseNullableConvert(right);

			if (BuildContext == null)
				throw new InvalidOperationException();

			// SQL orders a registered cast by the stored values, C# by E's numbers: refused, as a number read off the cast is.
			// Before TryCompareInRegisteredEnum, which takes the cast off.
			if (nodeType is ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual or ExpressionType.LessThan or ExpressionType.LessThanOrEqual
				&& (OrdersRegisteredEnum(left) || OrdersRegisteredEnum(right)))
			{
				return SqlErrorExpression.EnsureError(GetOriginalExpression(), typeof(bool));
			}

			if (!TryCompareInRegisteredEnum(ref left, ref right))
				TryCompareInRegisteredEnum(ref right, ref left);

			var nullability = NullabilityContext.GetContext(BuildContext.SelectQuery);

			// C# compares two values of one enum as numbers, (int?)x == (int?)e: that number is not a number read off the column.
			using var saveEnumsAsNumbers = new StateHolder<bool>(this, IsEnumComparedAsNumber(left, right), static v => v._comparesEnumsAsNumbers, static (v, f) => v._comparesEnumsAsNumbers = f);

			using var saveFlags      = UsingBuildFlags((_buildFlags | BuildFlags.ForKeys) & ~(BuildFlags.ForMemberRoot | BuildFlags.FunctionArgument));
			using var saveDescriptor = UsingSuggestedDescriptor(SuggestColumnDescriptor(left, right));

			var leftExpr = Visit(left);
			if (leftExpr is SqlErrorExpression errorLeft)
				return errorLeft.WithType(typeof(bool));

			var rightExpr = Visit(right);
			if (rightExpr is SqlErrorExpression errorRight)
				return errorRight.WithType(typeof(bool));

			if (!TryCastBesideRegisteredEnumColumn(ref leftExpr, ref rightExpr, left, ref right))
				TryCastBesideRegisteredEnumColumn(ref rightExpr, ref leftExpr, right, ref left);

			leftExpr  = Builder.UpdateNesting(BuildContext, leftExpr);
			rightExpr = Builder.UpdateNesting(BuildContext, rightExpr);

			var compareNullsAsValues = Builder.CompareNulls is CompareNulls.LikeClr;

			//SQLRow case when needs to add Single
			//
			if (leftExpr is SqlPlaceholderExpression { Sql: SqlRowExpression } && rightExpr is not SqlPlaceholderExpression)
			{
				var elementType = TypeHelper.GetEnumerableElementType(rightExpr.Type);
				var singleCall  = Expression.Call(Methods.Enumerable.Single.MakeGenericMethod(elementType), right);
				rightExpr = Visit(singleCall);
			}
			else if (rightExpr is SqlPlaceholderExpression { Sql: SqlRowExpression } &&
			         leftExpr is not SqlPlaceholderExpression)
			{
				var elementType = TypeHelper.GetEnumerableElementType(leftExpr.Type);
				var singleCall  = Expression.Call(Methods.Enumerable.Single.MakeGenericMethod(elementType), left);
				leftExpr = Visit(singleCall);
			}

			leftExpr  = RemoveNullPropagation(leftExpr,  toSql: true);
			rightExpr = RemoveNullPropagation(rightExpr, toSql: true);

			if (leftExpr is SqlErrorExpression leftError)
				return leftError.WithType(typeof(bool));

			if (rightExpr is SqlErrorExpression rightError)
				return rightError.WithType(typeof(bool));

			var leftPlaceholder  = leftExpr as SqlPlaceholderExpression;
			var rightPlaceholder = rightExpr as SqlPlaceholderExpression;

			if (leftPlaceholder != null && rightPlaceholder != null
				&& (ComparesRegisteredEnumWithOrdinal(leftPlaceholder, rightPlaceholder, left.Type, right.Type)
					|| ComparesRegisteredEnumWithOrdinal(rightPlaceholder, leftPlaceholder, right.Type, left.Type)))
			{
				return SqlErrorExpression.EnsureError(GetOriginalExpression(), typeof(bool));
			}

			// Asked before the switch below, so that it also covers the enum shape ConvertEnumConversion answers
			// and the equality shape that leaves the switch immediately when both sides are placeholders.
			if (leftPlaceholder != null && rightPlaceholder != null
				&& CombinesDivergentStorage(leftPlaceholder.Sql, rightPlaceholder.Sql, out var divergent))
			{
				return new SqlErrorExpression(GetOriginalExpression(), divergent, typeof(bool));
			}

			if (leftPlaceholder != null && rightPlaceholder != null && !IsNullExpression(left) && !IsNullExpression(right))
			{
				leftPlaceholder  = ReadAsTheReaderReads(leftWritten,  leftPlaceholder);
				rightPlaceholder = ReadAsTheReaderReads(rightWritten, rightPlaceholder);
			}

			switch (nodeType)
			{
				case ExpressionType.Equal:
				case ExpressionType.NotEqual:

					var isNot = nodeType == ExpressionType.NotEqual;

					if (leftPlaceholder != null && rightPlaceholder != null)
						break;

					leftExpr  = Builder.ParseGenericConstructor(leftExpr.UnwrapAdjustType(),  ProjectFlags.SQL | ProjectFlags.Keys, CurrentDescriptor);
					rightExpr = Builder.ParseGenericConstructor(rightExpr.UnwrapAdjustType(), ProjectFlags.SQL | ProjectFlags.Keys, CurrentDescriptor);

					if (SequenceHelper.UnwrapDefaultIfEmpty(leftExpr) is SqlGenericConstructorExpression leftGenericConstructor &&
					    SequenceHelper.UnwrapDefaultIfEmpty(rightExpr) is SqlGenericConstructorExpression rightGenericConstructor)
					{
						return GenerateConstructorComparison(leftGenericConstructor, rightGenericConstructor);
					}

					if (IsNullExpression(left))
					{
						rightExpr = Visit(rightExpr);

						if (rightExpr is ConditionalExpression { Test: SqlPlaceholderExpression { Sql: SqlSearchCondition rightSearchCond } } && rightSearchCond.Predicates.Count == 1)
						{
							var rightPredicate = rightSearchCond.Predicates[0];
							var localIsNot     = isNot;

							if (rightPredicate is SqlPredicate.IsNull isnull)
							{
								if (isnull.IsNot == localIsNot)
									return CreatePlaceholder(new SqlSearchCondition(false, canBeUnknown: null, isnull), GetOriginalExpression());

								return CreatePlaceholder(new SqlSearchCondition(false, canBeUnknown: null, new SqlPredicate.IsNull(isnull.Expr1, !isnull.IsNot)), GetOriginalExpression());
							}
						}

						return GenerateNullComparison(rightExpr, isNot);
					}

					if (IsNullExpression(right))
					{
						leftExpr = Visit(leftExpr);

						if (leftExpr is ConditionalExpression { Test: SqlPlaceholderExpression { Sql: SqlSearchCondition leftSearchCond } } && leftSearchCond.Predicates.Count == 1)
						{
							var leftPredicate = leftSearchCond.Predicates[0];
							var localIsNot    = isNot;

							if (leftPredicate is SqlPredicate.IsNull isnull)
							{
								if (isnull.IsNot == localIsNot)
									return CreatePlaceholder(new SqlSearchCondition(false, canBeUnknown: null, isnull), GetOriginalExpression());

								return CreatePlaceholder(new SqlSearchCondition(false, canBeUnknown: null, new SqlPredicate.IsNull(isnull.Expr1, !isnull.IsNot)), GetOriginalExpression());
							}
						}

						return GenerateNullComparison(leftExpr, isNot);
					}

					if (leftPlaceholder == null || rightPlaceholder == null)
					{
						var pathComparison = GeneratePathComparison(left, SequenceHelper.UnwrapDefaultIfEmpty(leftExpr), right, SequenceHelper.UnwrapDefaultIfEmpty(rightExpr));

						return pathComparison;
					}

					break;
			}

			var op = nodeType switch
			{
				ExpressionType.Equal              => SqlPredicate.Operator.Equal,
				ExpressionType.NotEqual           => SqlPredicate.Operator.NotEqual,
				ExpressionType.GreaterThan        => SqlPredicate.Operator.Greater,
				ExpressionType.GreaterThanOrEqual => SqlPredicate.Operator.GreaterOrEqual,
				ExpressionType.LessThan           => SqlPredicate.Operator.Less,
				ExpressionType.LessThanOrEqual    => SqlPredicate.Operator.LessOrEqual,
				_                                 => throw new InvalidOperationException(),
			};

			if ((left.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked || right.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked) && (op == SqlPredicate.Operator.Equal || op == SqlPredicate.Operator.NotEqual))
			{
				var p = ConvertEnumConversion(left, op, right);
				if (p != null)
					return CreatePlaceholder(new SqlSearchCondition(false, canBeUnknown: null, p), GetOriginalExpression());
			}

			if (leftPlaceholder is null)
			{
				leftPlaceholder = Visit(left) as SqlPlaceholderExpression;
				if (leftPlaceholder is null)
					return GetOriginalExpression();
			}

			if (rightPlaceholder is null)
			{
				rightPlaceholder = Visit(right) as SqlPlaceholderExpression;
				if (rightPlaceholder is null)
					return GetOriginalExpression();
			}

			var l = leftPlaceholder.Sql;
			var r = rightPlaceholder.Sql;

			var lOriginal = l;
			var rOriginal = r;

			l = QueryHelper.UnwrapExpression(l, checkNullability: true);
			r = QueryHelper.UnwrapExpression(r, checkNullability: true);

			if (l is SqlValue lValue)
				lValue.ValueType = GetDataType(r, lValue, MappingSchema);

			if (r is SqlValue rValue)
				rValue.ValueType = GetDataType(l, rValue, MappingSchema);

			/*switch (nodeType)
			{
				case ExpressionType.Equal:
				case ExpressionType.NotEqual:

					if (!BuildContext!.SelectQuery.IsParameterDependent &&
						(l is SqlParameter && lOriginal.CanBeNullable(nullability) || r is SqlParameter && r.CanBeNullable(nullability)))
					{
						BuildContext.SelectQuery.IsParameterDependent = true;
					}

					break;
			}*/

			ISqlPredicate? predicate = null;

			var isEquality = op is SqlPredicate.Operator.Equal or SqlPredicate.Operator.NotEqual
				? op == SqlPredicate.Operator.Equal
				: (bool?)null;

			// TODO: maybe remove
			if (l is SqlSearchCondition lsc)
			{
				if (isEquality != null & IsBooleanConstant(rightExpr, out var boolRight) && boolRight != null)
				{
					predicate = lsc.MakeNot(boolRight != isEquality);
				}
			}

			// TODO: maybe remove
			if (r is SqlSearchCondition rsc)
			{
				if (isEquality != null & IsBooleanConstant(rightExpr, out var boolLeft) && boolLeft != null)
				{
					predicate = rsc.MakeNot(boolLeft != isEquality);
				}
			}

			if (predicate == null)
			{
				if (isEquality != null)
				{
					bool?           value;
					ISqlExpression? expression  = null;

					if (IsBooleanConstant(left, out value))
					{
						if (l.ElementType != QueryElementType.SqlParameter)
						{
							expression = rOriginal;
						}
					}
					else if (IsBooleanConstant(right, out value))
					{
						if (r.ElementType != QueryElementType.SqlParameter)
						{
							expression = lOriginal;
						}
					}

					if (value         != null
					    && expression != null
					    && !(expression.ElementType == QueryElementType.SqlValue && ((SqlValue)expression).Value == null))
					{
						var isNot    = !value.Value;
						var withNull = false;
						if (op == SqlPredicate.Operator.NotEqual)
						{
							isNot    = !isNot;
							withNull = true;
						}

						using (UsingColumnDescriptor(QueryHelper.GetColumnDescriptor(expression)))
						{
							var trueValue  = ((SqlPlaceholderExpression)Visit(ExpressionInstances.True)).Sql;
							var falseValue = ((SqlPlaceholderExpression)Visit(ExpressionInstances.False)).Sql;

							if (trueValue.ElementType  == QueryElementType.SqlValue &&
							    falseValue.ElementType == QueryElementType.SqlValue)
							{
								if (expression is SqlParameterizedExpressionBase { IsPredicate: true } predicateExpr)
								{
									predicate = new SqlPredicate.Expr(predicateExpr);
									if (isNot)
										predicate = new SqlPredicate.Not(predicate);
								}
								else
								{
									var withNullValue = compareNullsAsValues
										? withNull
										: (bool?)null;
									predicate = new SqlPredicate.IsTrue(expression, trueValue, falseValue, withNullValue, isNot);
								}
							}
						}
					}
				}

				predicate ??= new SqlPredicate.ExprExpr(
					lOriginal,
					op,
					rOriginal,
					compareNullsAsValues && (lOriginal.CanBeNullable(nullability) || rOriginal.CanBeNullable(nullability))
						? op == SqlPredicate.Operator.Equal
						: null
				);
			}

			return CreatePlaceholder(new SqlSearchCondition(false, canBeUnknown: null, predicate), GetOriginalExpression());
		}

		public static List<SqlPlaceholderExpression> CollectPlaceholders(Expression expression)
		{
			var result = new List<SqlPlaceholderExpression>();

			expression.Visit(result, static (list, e) =>
			{
				if (e is SqlPlaceholderExpression placeholder)
				{
					list.Add(placeholder);
				}
			});

			return result;
		}

		public static List<SqlPlaceholderExpression> CollectPlaceholdersStraight(Expression expression)
		{
			var result = new List<SqlPlaceholderExpression>();

			Collect(expression);

			return result;

			void Collect(Expression expr)
			{
				if (expr is SqlPlaceholderExpression placeholder)
				{
					result.Add(placeholder);
				}
				else if (expr is SqlGenericConstructorExpression generic)
				{
					foreach (var assignment in generic.Assignments)
					{
						Collect(assignment.Expression);
					}

					foreach (var parameter in generic.Parameters)
					{
						Collect(parameter.Expression);
					}
				}
				else if (expr is MemberInitExpression memberInit)
				{
					foreach (var binding in memberInit.Bindings)
					{
						if (binding is MemberAssignment assignment)
						{
							Collect(assignment.Expression);
						}
					}
				}
				else if (expr is NewExpression newExpr)
				{
					foreach (var argument in newExpr.Arguments)
					{
						Collect(argument);
					}
				}
			}
		}

		public bool CollectNullCompareExpressions(Expression expression, List<Expression> result, ref List<Expression>? testExpressions)
		{
			switch (expression.NodeType)
			{
				case ExpressionType.Constant:
				case ExpressionType.Default:
				{
					result.Add(expression);
					return true;
				}
			}

			if (expression is SqlPlaceholderExpression or DefaultValueExpression)
			{
				result.Add(expression);
				return true;
			}

			if (expression is SqlGenericConstructorExpression generic)
			{
				testExpressions ??= [];
				testExpressions.Add(Expression.Constant(false));

				return true;
			}

			if (expression is SqlDefaultIfEmptyExpression defaultIfEmptyExpression)
			{
				result.AddRange(defaultIfEmptyExpression.NotNullExpressions);
				return true;
			}

			if (expression is ConditionalExpression conditionalExpression)
			{
				var trueResult = new List<Expression>();

				if (conditionalExpression.IfTrue is SqlGenericConstructorExpression)
				{
					testExpressions ??= [];

					if (conditionalExpression.IfFalse is SqlGenericConstructorExpression)
					{
						testExpressions.Add(ExpressionInstances.False);
						return true;
					}

					testExpressions.Add(Expression.Not(conditionalExpression.Test));

					if (IsNullExpression(conditionalExpression.IfFalse))
					{
						return true;
					}
				}

				if (conditionalExpression.IfFalse is SqlGenericConstructorExpression)
				{
					testExpressions ??= [];

					testExpressions.Add(conditionalExpression.Test);

					if (IsNullExpression(conditionalExpression.IfTrue))
					{
						return true;
					}
				}

				List<Expression>? ifTrueTestExpression = null;

				if (conditionalExpression.IfTrue is not SqlGenericConstructorExpression)
				{
					if (!CollectNullCompareExpressions(conditionalExpression.IfTrue, trueResult, ref ifTrueTestExpression))
						return false;
				}

				List<Expression>? ifFalseTestExpression = null;

				var falseResult = new List<Expression>();

				if (conditionalExpression.IfFalse is not SqlGenericConstructorExpression)
				{
					if (!CollectNullCompareExpressions(conditionalExpression.IfFalse, falseResult, ref ifFalseTestExpression))
						return false;
				}

				foreach (var expr in trueResult)
				{
					result.Add(Expression.Condition(conditionalExpression.Test, expr, new DefaultValueExpression(MappingSchema, expr.Type)));
				}

				foreach (var expr in falseResult)
				{
					result.Add(Expression.Condition(Expression.Not(conditionalExpression.Test), expr, new DefaultValueExpression(MappingSchema, expr.Type)));
				}

				if (ifTrueTestExpression != null)
				{
					foreach (var te in ifTrueTestExpression)
					{
						testExpressions ??= [];
						testExpressions.Add(Expression.AndAlso(conditionalExpression.Test, te));
					}
				}

				if (ifFalseTestExpression != null)
				{
					foreach (var te in ifFalseTestExpression)
					{
						testExpressions ??= [];
						testExpressions.Add(Expression.AndAlso(Expression.Not(conditionalExpression.Test), te));
					}
				}

				return true;
			}

			if (expression is SqlEagerLoadExpression)
				return true;

			return false;
		}

		private static bool IsBooleanConstant(Expression expr, out bool? value)
		{
			value = null;
			if (expr.Type == typeof(bool) || expr.Type == typeof(bool?))
			{
				expr = expr.Unwrap();
				if (expr is ConstantExpression c)
				{
					value = c.Value as bool?;
					return true;
				}
				else if (expr is DefaultExpression)
				{
					value = expr.Type == typeof(bool) ? false : null;
					return true;
				}
				else if (expr is SqlPlaceholderExpression palacehoder)
				{
					if (palacehoder.Sql is SqlValue sqlValue)
					{
						value = sqlValue.Value as bool?;
						return true;
					}

					return false;
				}
			}

			return false;
		}

		// Convert(Convert(x, T), T?) states nothing the inner conversion has not already stated - the outer
		// one only adds the nullable wrapper. Comparison operands arrive in this shape from two directions:
		// the C# compiler emits it for a lifted implicit conversion, and ExpressionBuilder.Equal builds it
		// when it reconciles the unwrapped types and the nullable wrapper in two independent steps.
		//
		// Left alone: a chain through a different intermediate type, where the direct conversion may not
		// exist at all (a wrapper struct reached via object), and a user-defined conversion operator.
		static Expression CollapseNullableConvert(Expression expr)
		{
			return expr is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } outer
				&& outer.Operand is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } inner
				&& outer.Type.UnwrapNullableType() == inner.Type.UnwrapNullableType()
					? Expression.Convert(inner.Operand, outer.Type)
					: expr;
		}

		// restores original types, lost due to C# compiler optimizations
		// e.g. see https://github.com/linq2db/linq2db/issues/2041
		private static bool RestoreCompare(ref Expression op1, ref Expression op2)
		{
			if (op1.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
			{
				var op1conv = (UnaryExpression)op1;

				// handle char replaced with int
				// (int)chr op CONST
				if (op1.Type == typeof(int) && op1conv.Operand.Type == typeof(char)
				                            && (op2.NodeType is ExpressionType.Constant or ExpressionType.Convert or ExpressionType.ConvertChecked))
				{
					op1 = op1conv.Operand;
					op2 = op2.NodeType == ExpressionType.Constant
						? Expression.Constant(ConvertTo<char>.From(((ConstantExpression)op2).Value))
						: ((UnaryExpression)op2).Operand;
					return true;
				}
				// (int?)chr? op CONST
				else if (op1.Type == typeof(int?) && op1conv.Operand.Type == typeof(char?)
				                                  && (op2.NodeType == ExpressionType.Constant
				                                      || (op2.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked && ((UnaryExpression)op2).Operand.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)))
				{
					op1 = op1conv.Operand;
					op2 = op2.NodeType == ExpressionType.Constant
						? Expression.Constant(ConvertTo<char>.From(((ConstantExpression)op2).Value))
						: ((UnaryExpression)((UnaryExpression)op2).Operand).Operand;
					return true;
				}
				// handle enum replaced with integer
				// here byte/short values replaced with int, int+ values replaced with actual underlying type
				// (int)enum op const
				else if (op1conv.Operand.Type.IsEnum
				         && op2.NodeType == ExpressionType.Constant
				         && (op2.Type == Enum.GetUnderlyingType(op1conv.Operand.Type) || op2.Type == typeof(int)))
				{
					op1 = op1conv.Operand;
					op2 = Expression.Constant(Enum.ToObject(op1conv.Operand.Type, ((ConstantExpression)op2).Value!), op1conv.Operand.Type);
					return true;
				}
				// here underlying type used
				// (int?)enum? op (int?)enum
				else if (op1conv.Operand.Type.IsNullableType && Nullable.GetUnderlyingType(op1conv.Operand.Type)!.IsEnum
				                                             && op2.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
				                                             && op2 is UnaryExpression op2conv2
				                                             && op2conv2.Operand.NodeType == ExpressionType.Constant
				                                             && op2conv2.Operand.Type     == Nullable.GetUnderlyingType(op1conv.Operand.Type))
				{
					op1 = op1conv.Operand;
					op2 = Expression.Convert(op2conv2.Operand, op1conv.Operand.Type);
					return true;
				}
				// https://github.com/linq2db/linq2db/issues/2039
				// byte, sbyte and ushort comparison operands upcasted to int
				else if (op2.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked
				         && op2 is UnaryExpression op2conv1)
				{
					if (op1conv.Operand.Type == op2conv1.Operand.Type && op1conv.Operand.Type != typeof(object))
					{
						op1 = op1conv.Operand;
						op2 = op2conv1.Operand;
						return true;
					}
					else if (op1conv.Operand.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
					{
						// double conversion (:> int :> int?)
						var op1convNested = (UnaryExpression)op1conv.Operand;
						if (op1convNested.Operand.Type == op2conv1.Operand.Type && op1convNested.Operand.Type != typeof(object))
						{
							op1 = op1convNested.Operand;
							op2 = op2conv1.Operand;
							return true;
						}
						else if (op1convNested.Operand.Type == op2conv1.Operand.Type.UnwrapNullableType() && op1convNested.Operand.Type != typeof(object))
						{
							op1 = Expression.Convert(op1convNested.Operand, op2conv1.Operand.Type);
							op2 = op2conv1.Operand;
							return true;
						}
					}
				}

				// https://github.com/linq2db/linq2db/issues/2166
				// generates expression:
				// Convert(member, int) == const(value, int)
				// we must replace it with:
				// member == const(value, member_type)
				if (op2 is ConstantExpression const2
				    && const2.Type == typeof(int)
				    && ConvertUtils.TryConvert(const2.Value, op1conv.Operand.Type, out var convertedValue))
				{
					op1 = op1conv.Operand;
					op2 = Expression.Constant(convertedValue, op1conv.Operand.Type);
					return true;
				}
			}

			return false;
		}

		#endregion

		#region ConvertEnumConversion

		// (E)x with E registered onto x's enum by SetDefaultFromEnumType, and with no parameter converter of its own: a value of E
		// compared with it is written in x's terms, as C#'s numeric cast reads it.
		bool TryGetRegisteredEnumCast(Expression cast, Type? valueType, [NotNullWhen(true)] out UnaryExpression? convert)
		{
			convert = cast as UnaryExpression;

			if (convert is not { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null }
				|| convert.Operand.Type.UnwrapNullableType() is not { IsEnum: true } sourceEnum
				|| convert.Type.UnwrapNullableType() is not { IsEnum: true } targetEnum
				|| sourceEnum == targetEnum
				|| valueType?.UnwrapNullableType() != targetEnum
				|| Converter.GetDefaultMappingFromEnumType(MappingSchema, targetEnum)?.UnwrapNullableType() != sourceEnum
				|| QueryHelper.HasDataParameterConverter(MappingSchema, targetEnum)
				|| ReadsThroughOtherDefault(convert, sourceEnum)
				|| ReadsMixedStoredForms(convert.Operand, sourceEnum))
			{
				convert = null;
				return false;
			}

			return true;
		}

		// A nullable list lifts each cast once more: (E?)(E)x.
		static Expression UnwrapLiftedEnumCast(Expression expression)
		{
			return expression is UnaryExpression { NodeType: ExpressionType.Convert, Method: null, Operand: UnaryExpression { Type.IsEnum: true } inner } lifted
				&& lifted.Type == inner.Type.MakeNullable()
					? inner
					: expression;
		}

		// An item cast the same way is read as its operand, a client item through the cast; anything else keeps the list as written.
		NewArrayExpression? MapRegisteredEnumItems(NewArrayExpression inline, Type itemType, Type sourceEnum, bool nullable)
		{
			var sourceType = nullable ? sourceEnum.MakeNullable() : sourceEnum;
			var elements   = new List<Expression>(inline.Expressions.Count);

			foreach (var element in inline.Expressions)
			{
				if (TryGetRegisteredEnumCast(UnwrapLiftedEnumCast(element), itemType, out var elementCast))
					elements.Add(elementCast.Operand.Type == sourceType ? elementCast.Operand : Expression.Convert(elementCast.Operand, sourceType));
				else if (Builder.CanBeEvaluatedOnClient(element))
					elements.Add(CastRegisteredEnum(element, sourceEnum, nullable));
				else
					return null;
			}

			return Expression.NewArrayInit(sourceType, elements);
		}

		UnaryExpression? FindRegisteredEnumCastItem(NewArrayExpression inline, Type itemType, out bool nullableOperand)
		{
			UnaryExpression? found = null;

			nullableOperand = false;

			foreach (var element in inline.Expressions)
			{
				if (TryGetRegisteredEnumCast(UnwrapLiftedEnumCast(element), itemType, out var cast))
				{
					found           ??= cast;
					nullableOperand  |= cast.Operand.Type.IsNullableType;
				}
			}

			return found;
		}

		bool TryCompareInRegisteredEnum(ref Expression cast, ref Expression value)
		{
			if (!TryGetRegisteredEnumCast(cast, value.Type, out var convert) || !Builder.CanBeEvaluatedOnClient(value))
				return false;

			var sourceEnum = convert.Operand.Type.UnwrapNullableType();
			var nullable   = value.Type.IsNullableType || convert.Operand.Type.IsNullableType;

			cast  = !nullable || convert.Operand.Type.IsNullableType ? convert.Operand : Expression.Convert(convert.Operand, sourceEnum.MakeNullable());
			value = CastRegisteredEnum(value, sourceEnum, nullable);

			return true;
		}

		// The members of two compared objects are built apart from each other: a client value of the registered enum is written
		// as its ordinal unless it is rebuilt beside the column, in the column's terms, as == writes it.
		bool TryCompareWithRegisteredEnumColumn(ref Expression column, ref Expression value, Expression? writtenValue)
		{
			if (writtenValue == null
				|| !IsRegisteredEnumColumn(column, out var placeholder, out var descriptor, out var sourceEnum)
				|| writtenValue.Type.UnwrapNullableType() != placeholder.Type.UnwrapNullableType()
				|| !Builder.CanBeEvaluatedOnClient(writtenValue))
			{
				return false;
			}

			var nullable = writtenValue.Type.IsNullableType || placeholder.Type.IsNullableType;

			column = placeholder.WithType(nullable ? sourceEnum.MakeNullable() : sourceEnum);
			value  = CastRegisteredEnum(writtenValue, sourceEnum, nullable);

			return true;
		}

		static Expression? FindWrittenMember(SqlGenericConstructorExpression? written, MemberInfo member)
		{
			return written?.Assignments.FirstOrDefault(a => MemberInfoEqualityComparer.Default.Equals(a.MemberInfo, member))?.Expression;
		}

		// One client call, so the value is a single parameter of the target enum rather than a cast over the source's. Only a
		// literal folds: any other immutable value is not in the cache key, and a detached constant would be served to the next one.
		// A Sql.Constant / Sql.Parameter request is moved onto the cast value, which is what reaches the statement.
		static Expression CastRegisteredEnum(Expression value, Type toEnum, bool nullable)
		{
			return BuildUnderValueMarker(value, unmarked =>
			{
				var fromEnum = unmarked.Type.UnwrapNullableType();

				if (unmarked.UnwrapConvert() is ConstantExpression)
				{
					var constant  = unmarked.EvaluateExpression();
					var converted = constant == null ? null : ToEnumExactly(toEnum, constant);
					return Expression.Constant(converted, nullable ? toEnum.MakeNullable() : toEnum);
				}

				return nullable
					? Expression.Call(CastNullableEnumMethod.MakeGenericMethod(fromEnum, toEnum), unmarked.Type.IsNullableType ? unmarked : Expression.Convert(unmarked, fromEnum.MakeNullable()))
					: Expression.Call(CastEnumMethod.MakeGenericMethod(fromEnum, toEnum), unmarked);
			});
		}

		internal static readonly MethodInfo CastEnumItemsMethod = MemberHelper.MethodOfGeneric(() => CastEnumItems<DataType, DataType>(null, null!));

		// A null list stays null and matches nothing, as it does beside a plain column.
		static IEnumerable<TTo>? CastEnumItems<TFrom, TTo>(IEnumerable<TFrom>? items, Func<TFrom, TTo> cast)
		{
			return items?.Select(cast);
		}

		internal static readonly MethodInfo CastEnumMethod         = MemberHelper.MethodOfGeneric(() => CastEnum<DataType, DataType>(default));
		internal static readonly MethodInfo CastNullableEnumMethod = MemberHelper.MethodOfGeneric(() => CastNullableEnum<DataType, DataType>(default));

		static TTo CastEnum<TFrom, TTo>(TFrom value)
			where TFrom : struct, Enum
			where TTo   : struct, Enum
		{
			return (TTo)ToEnumExactly(typeof(TTo), value);
		}

		// A value the column's enum cannot hold, (WideG)0x1_0000_0001L beside an int enum, would be truncated into one it can:
		// it is refused as an unconvertible value instead of matching that one.
		static object ToEnumExactly(Type toEnum, object value)
		{
			var converted = Enum.ToObject(toEnum, value);

			if (!Equals(Enum.ToObject(value.GetType(), converted), value))
				throw new LinqToDBConvertException(string.Format(CultureInfo.InvariantCulture, ErrorHelper.Error_CannotConvertValue, value, value.GetType().FullName, toEnum.FullName));

			return converted;
		}

		static TTo? CastNullableEnum<TFrom, TTo>(TFrom? value)
			where TFrom : struct, Enum
			where TTo   : struct, Enum
		{
			return value == null ? null : CastEnum<TFrom, TTo>(value.Value);
		}

		ISqlPredicate? ConvertEnumConversion(Expression left, SqlPredicate.Operator op, Expression right)
		{
			Expression value;
			Expression operand;

			if (left is MemberExpression)
			{
				operand = left;
				value   = right;
			}
			else if (left.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked && ((UnaryExpression)left).Operand is MemberExpression)
			{
				operand = ((UnaryExpression)left).Operand;
				value   = right;
			}
			else if (right is MemberExpression)
			{
				operand = right;
				value   = left;
			}
			else if (right.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked && ((UnaryExpression)right).Operand is MemberExpression)
			{
				operand = ((UnaryExpression)right).Operand;
				value   = left;
			}
			else if (left.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
			{
				operand = ((UnaryExpression)left).Operand;
				value   = right;
			}
			else
			{
				operand = ((UnaryExpression)right).Operand;
				value   = left;
			}

			var type = operand.Type;

			if (!type.UnwrapNullableType().IsEnum)
				return null;

			bool? unknownAsValue = Builder.CompareNulls is CompareNulls.LikeClr ? true : null;

			switch (value.NodeType)
			{
				case ExpressionType.Constant:
				{
					var origValue = ((ConstantExpression)value).Value;

					// Comparing an enum to null is a null check, not a value comparison. Mapping null to the
					// enum's underlying default (e.g. 0) would pollute the SQL and turn the check into a value
					// filter that drops rows whose enum equals that default — see issue #5666. Emit IS [NOT] NULL.
					if (origValue == null)
					{
						var operandSql = (Visit(operand) as SqlPlaceholderExpression)?.Sql;
						if (operandSql == null)
							return null;

						return new SqlPredicate.IsNull(operandSql, op == SqlPredicate.Operator.NotEqual);
					}

					// A constant of an enum mapped onto the operand's enum has no map value of its own: the regular compare converts it through the column.
					if (origValue is Enum && Converter.GetDefaultMappingFromEnumType(MappingSchema, origValue.GetType())?.UnwrapNullableType() == type.UnwrapNullableType())
						return null;

					var mapValue  = origValue;

					foreach (var enumVal in MappingSchema.GetMapValues(type.UnwrapNullableType())!)
					{
						if (origValue.Equals(enumVal.OrigValue) && enumVal.MapValues.Length > 0)
							mapValue = enumVal.MapValues[0].Value;
					}

					SqlValue sqlvalue;
					var      ce = MappingSchema.GetConverter(new DbDataType(type), new DbDataType(typeof(DataParameter)), false, ConversionType.Common);

					if (ce != null)
					{
						var parameter = ce.ConvertValueToParameter(origValue);
						sqlvalue      = new SqlValue(parameter.DbDataType, parameter.Value);
					}
					else
					{
						// TODO: pass column type to type mapValue=null cases?
						sqlvalue = MappingSchema.GetSqlValue(type, mapValue, null);
					}

					ISqlExpression? l, r;

					if (left.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
					{
						l = (Visit(operand) as SqlPlaceholderExpression)?.Sql;
						r = sqlvalue;
					}
					else
					{
						r = (Visit(operand) as SqlPlaceholderExpression)?.Sql;
						l = sqlvalue;
					}

					if (r == null || l == null)
						return null;

					return new SqlPredicate.ExprExpr(l, op, r, unknownAsValue);
				}

				case ExpressionType.Convert:
				case ExpressionType.ConvertChecked:
				{
					value = ((UnaryExpression)value).Operand;

					SqlPlaceholderExpression? leftPlaceholder;
					SqlPlaceholderExpression? rightPlaceholder;

					using (UsingSuggestedDescriptor(SuggestColumnDescriptor(operand, value)))
					{
						leftPlaceholder  = Visit(operand) as SqlPlaceholderExpression;
						rightPlaceholder = Visit(value) as SqlPlaceholderExpression;
					}

					if (leftPlaceholder == null || rightPlaceholder == null)
						return null;

					return new SqlPredicate.ExprExpr(leftPlaceholder.Sql, op, rightPlaceholder.Sql, unknownAsValue);
				}
			}

			return null;
		}

		#endregion

		#region Parameters

		private sealed class GetDataTypeContext
		{
			public GetDataTypeContext(DbDataType baseType, MappingSchema mappingSchema)
			{
				DataType  = baseType.DataType;
				DbType    = baseType.DbType;
				Length    = baseType.Length;
				Precision = baseType.Precision;
				Scale     = baseType.Scale;

				MappingSchema = mappingSchema;
			}

			public DataType DataType;
			public string?  DbType;
			public int?     Length;
			public int?     Precision;
			public int?     Scale;
			public bool     ComputedDecimal;

			public MappingSchema MappingSchema { get; }
		}

		static DbDataType GetDataType(ISqlExpression expr, SqlValue literal, MappingSchema mappingSchema)
		{
			var type = GetDataType(expr, literal.ValueType, mappingSchema, out var computedDecimal);

			return computedDecimal && literal.Value is decimal value
				? QueryHelper.GetDecimalTypeForValue(type, value)
				: type;
		}

		static DbDataType GetDataType(ISqlExpression expr, DbDataType baseType, MappingSchema mappingSchema, out bool computedDecimal)
		{
			var ctx = new GetDataTypeContext(baseType, mappingSchema);

			expr.Find(ctx, static (context, e) =>
			{
				switch (e.ElementType)
				{
					case QueryElementType.SqlField:
					{
						var fld = (SqlField)e;
						context.DataType  = fld.Type.DataType;
						context.DbType    = fld.Type.DbType;
						context.Length    = fld.Type.Length;
						context.Precision = fld.Type.Precision;
						context.Scale     = fld.Type.Scale;
						return true;
					}
					case QueryElementType.SqlCteTableField:
					{
						var fld = (SqlCteTableField)e;
						context.DataType  = fld.Type.DataType;
						context.DbType    = fld.Type.DbType;
						context.Length    = fld.Type.Length;
						context.Precision = fld.Type.Precision;
						context.Scale     = fld.Type.Scale;
						return true;
					}
					case QueryElementType.SqlParameter:
					{
						var type             = ((SqlParameter)e).Type;
						context.DataType  = type.DataType;
						context.DbType    = type.DbType;
						context.Length    = type.Length;
						context.Precision = type.Precision;
						context.Scale     = type.Scale;
						return true;
					}
					case QueryElementType.SqlDataType:
					{
						var type             = ((SqlDataType)e).Type;
						context.DataType  = type.DataType;
						context.DbType    = type.DbType;
						context.Length    = type.Length;
						context.Precision = type.Precision;
						context.Scale     = type.Scale;
						return true;
					}
					case QueryElementType.SqlValue:
					{
						var valueType        = ((SqlValue)e).ValueType;
						context.DataType  = valueType.DataType;
						context.DbType    = valueType.DbType;
						context.Length    = valueType.Length;
						context.Precision = valueType.Precision;
						context.Scale     = valueType.Scale;
						return true;
					}
					default:
					{
						if (e is ISqlExpression expr)
						{
							var type = QueryHelper.GetDbDataType(expr, context.MappingSchema);

							// A computed value has no stored precision to match, so narrowing the literal to it would only
							// drop the literal's sub-second or time part. A stored column still lends its type.
							if (QueryHelper.IsCoarserDateTime(type, new DbDataType(type.SystemType, context.DataType, context.DbType, context.Length, context.Precision, context.Scale)) && !QueryHelper.IsStoredColumn(expr))
								return true;

							// Nor a stored scale: a decimal literal beside a computed decimal is widened from its value by the
							// caller. A converted column's constant is a parameter and keeps the column's terms.
							context.ComputedDecimal = QueryHelper.IsDecimal(type.DataType) && QueryHelper.IsDecimal(context.DataType) && !QueryHelper.IsStoredColumn(expr);

							context.DataType  = type.DataType;
							context.DbType    = type.DbType;
							context.Length    = type.Length;
							context.Precision = type.Precision;
							context.Scale     = type.Scale;
							return true;
						}

						return false;
					}
				}
			});

			computedDecimal = ctx.ComputedDecimal;

			return new DbDataType(
				baseType.SystemType,
				ctx.DataType == DataType.Undefined ? baseType.DataType : ctx.DataType,
				string.IsNullOrEmpty(ctx.DbType) ? baseType.DbType : ctx.DbType,
				ctx.Length    ?? baseType.Length,
				ctx.Precision ?? baseType.Precision,
				ctx.Scale     ?? baseType.Scale
			);
		}

		#endregion

		#region ConvertInPredicate

		void BuildObjectGetters(SqlGenericConstructorExpression generic, ParameterExpression rootParam, Expression root, List<SqlGetValue> getters)
		{
			for (int i = 0; i < generic.Assignments.Count; i++)
			{
				var assignment = generic.Assignments[i];

				if (assignment.Expression is SqlGenericConstructorExpression subGeneric)
				{
					BuildObjectGetters(subGeneric, rootParam, Expression.MakeMemberAccess(root, assignment.MemberInfo), getters);
				}
				else if (assignment.Expression is SqlPlaceholderExpression placeholder)
				{
					var access = Expression.MakeMemberAccess(root, assignment.MemberInfo);
					var body   = Expression.Convert(access, typeof(object));

					var lambda = Expression.Lambda<Func<object, object>>(body, rootParam);

					getters.Add(new SqlGetValue(placeholder.Sql, placeholder.Type, null, lambda.CompileExpression()));
				}
			}
		}

		bool LosesNameThroughNullable(ColumnDescriptor? descriptor, Type sourceEnum)
		{
			return descriptor != null && QueryHelper.WritesNullableEnumDifferently(MappingSchema, descriptor, sourceEnum);
		}

		bool NullableMissesDefault(Type sourceEnum)
		{
			return Converter.GetDefaultMappingFromEnumType(MappingSchema, sourceEnum)?.UnwrapNullableType()
				!= Converter.GetDefaultMappingFromEnumType(MappingSchema, sourceEnum.MakeNullable())?.UnwrapNullableType();
		}

		bool HoldsNumberAsText(ColumnDescriptor? descriptor, Type sourceEnum)
		{
			return descriptor?.GetDbDataType(true).IsTextType() == true && QueryHelper.StoresEnumNumbers(descriptor, sourceEnum);
		}

		// A value of S or S? that one CASE or COALESCE cannot hold in the column's terms: S and S? have different schema defaults, or the
		// column holds the number as text.
		bool CannotHoldValueBeside(ColumnDescriptor descriptor, Type sourceEnum, bool nullable)
		{
			return (nullable ? LosesNameThroughNullable(descriptor, sourceEnum) : WritesValueDifferently(descriptor, sourceEnum))
				|| HoldsNumberAsText(descriptor, sourceEnum);
		}

		// S and S? have different schema defaults, and a value compared with the cast is written through the other one than x is: (E)x or
		// (E)x.Value over an S? column, (E?)x where x is an S? read from an S column, or an x with no column to tell. Not even
		// x.Value == S.A is answered right, so the cast is not read in x's terms.
		bool ReadsThroughOtherDefault(UnaryExpression cast, Type sourceEnum)
		{
			if (!NullableMissesDefault(sourceEnum))
				return false;

			var descriptor = DescriptorOfColumn(cast.Operand);

			if (descriptor == null)
				return !QueryHelper.HasDataParameterConverter(MappingSchema, sourceEnum);

			return cast.Type.IsNullableType && cast.Operand.Type.IsNullableType
				? !descriptor.MemberType.IsNullableType && LosesNameThroughNullable(descriptor, sourceEnum)
				: WritesValueDifferently(descriptor, sourceEnum);
		}

		// An S? column, where a value of S is written through a schema default that S? misses. The mirror of LosesNameThroughNullable.
		bool WritesValueDifferently(ColumnDescriptor? descriptor, Type sourceEnum)
		{
			return descriptor is { ValueConverter: null, MemberType.IsNullableType: true }
				&& NullableMissesDefault(sourceEnum)
				&& !QueryHelper.HasDataParameterConverter(MappingSchema, sourceEnum)
				&& !(Converter.GetDefaultMappingFromEnumType(MappingSchema, sourceEnum)?.UnwrapNullableType() is { IsNumberType: true } && StoresOrdinals(descriptor, sourceEnum));
		}

		// Two columns of one enum, the first holding its numbers and the second its names, or its numbers as text, or converted
		// differently: one CASE or one list cannot hold both in the terms of either.
		bool AreStoredDifferently(ColumnDescriptor? descriptor, ColumnDescriptor? other, Type sourceEnum)
		{
			return descriptor != null
				&& other != null
				&& descriptor != other
				&& (StoresOrdinals(descriptor, sourceEnum) != StoresOrdinals(other, sourceEnum)
					|| HoldsNumberAsText(descriptor, sourceEnum) != HoldsNumberAsText(other, sourceEnum)
					|| !SequenceHelper.ReadTheSameWay(descriptor, other));
		}

		// One SQL value read from several places (the branches of a set operation, the results of a CASE, the operands of a COALESCE)
		// that are not all known to be written as its first column is: a value compared with it is written in the terms of that one
		// only. A number held as text is compared as a number only straight from its column.
		bool MixesStoredForms(ISqlExpression expression, Type sourceEnum)
		{
			if (QueryHelper.GetColumnDescriptorForComparedValue(expression) is not { } descriptor)
				return false;

			if (HoldsNumberAsText(descriptor, sourceEnum) && !QueryHelper.IsStoredValue(expression))
				return true;

			var visited = new HashSet<IQueryElement>(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default);

			return !IsAlike(expression);

			bool IsAlike(ISqlExpression? value)
			{
				if (value == null || !visited.Add(value))
					return true;

				return value switch
				{
					SqlField { ColumnDescriptor: { } other }                             => !AreStoredDifferently(descriptor, other, sourceEnum),
					SqlValue { Value: null }                                             => true,
					SqlValue constant                                                    => !CannotHoldValueBeside(descriptor, sourceEnum, constant.ValueType.SystemType.IsNullableType),
					SqlParameter parameter                                               => !CannotHoldValueBeside(descriptor, sourceEnum, parameter.Type.SystemType.IsNullableType),
					SqlColumn column                                                     => IsAlike(column.Expression) && AreBranchesAlike(column),
					SqlCteTableField { CteField: var cteField }                          => IsAlike(cteField?.Column),
					SqlNullabilityExpression nullability                                 => IsAlike(nullability.SqlExpression),
					SqlAnchor anchor                                                     => IsAlike(anchor.SqlExpression),
					SqlCastExpression cast                                               => QueryHelper.GetColumnDescriptor(cast) != null && IsAlike(cast.Expression),
					SqlConditionExpression condition                                     => IsAlike(condition.TrueValue) && IsAlike(condition.FalseValue),
					SqlCaseExpression caseExpression                                     => caseExpression.Cases.All(c => IsAlike(c.ResultExpression)) && IsAlike(caseExpression.ElseExpression),
					SqlCoalesceExpression coalesce                                       => coalesce.Expressions.All(IsAlike),
					SqlExpression { Expr: "{0}", Parameters: [var argument] }            => IsAlike(argument),
					SqlFunction { Parameters: [var argument] }                           => IsAlike(argument),
					SqlFunction { Parameters: [var argument, SqlValue { Value: null }] } => IsAlike(argument),
					SqlExtendedFunction { Arguments: [var argument, ..] }                => IsAlike(argument.Expression),
					SelectQuery { Select.Columns: [var singleColumn] }                   => IsAlike(singleColumn),
					_                                                                    => false,
				};
			}

			bool AreBranchesAlike(SqlColumn column)
			{
				if (column.Parent is not { HasSetOperators: true } parent || parent.Select.Columns.IndexOf(column) is not (>= 0 and var index))
					return true;

				return parent.SetOperators.TrueForAll(o => IsAlike(o.SelectQuery.Select.Columns[index].Expression));
			}
		}

		bool ReadsMixedStoredForms(Expression operand, Type sourceEnum)
		{
			using (UsingBuildPurpose(BuildPurpose.Sql))
			using (UsingComparedOperand())
			{
				return Visit(operand) is SqlPlaceholderExpression placeholder && MixesStoredForms(placeholder.Sql, sourceEnum);
			}
		}

		// The searched value and the items of an inline list that read columns of one registered enum, cast or projected.
		bool HoldsColumnsStoredDifferently(Expression value, NewArrayExpression? inline)
		{
			if (inline is not { NodeType: ExpressionType.NewArrayInit }
				|| Converter.GetDefaultMappingFromEnumType(MappingSchema, value.Type.UnwrapNullableType())?.UnwrapNullableType() is not { IsEnum: true })
			{
				return false;
			}

			ColumnDescriptor? first = null;

			using (UsingBuildPurpose(BuildPurpose.Sql))
			using (UsingComparedOperand())
			{
				foreach (var expression in (Expression[])[value, .. inline.Expressions])
				{
					if (Builder.CanBeEvaluatedOnClient(expression)
						|| !IsRegisteredEnumColumn(Visit(expression), out _, out var descriptor, out var sourceEnum, expression.Type))
					{
						continue;
					}

					first ??= descriptor;

					if (AreStoredDifferently(first, descriptor, sourceEnum))
						return true;
				}
			}

			return false;
		}

		// The descriptor of the column an enum operand reads, as a compared value takes it.
		ColumnDescriptor? DescriptorOfColumn(Expression column)
		{
			using (UsingBuildPurpose(BuildPurpose.Sql))
			using (UsingComparedOperand())
			{
				return Visit(column) is SqlPlaceholderExpression placeholder ? QueryHelper.GetColumnDescriptorForComparedValue(placeholder.Sql) : null;
			}
		}

		// x reads a registered enum's column (a cast or a projected member), as a comparison builds it. An enum with no registration
		// is not visited for it.
		bool ReadsRegisteredEnumColumn(Expression expression)
		{
			if (Converter.GetDefaultMappingFromEnumType(MappingSchema, expression.Type.UnwrapNullableType())?.UnwrapNullableType() is not { IsEnum: true })
				return false;

			using (UsingBuildPurpose(BuildPurpose.Sql))
			using (UsingComparedOperand())
			{
				return IsRegisteredEnumColumn(Visit(expression), out _, out _, out _, expression.Type);
			}
		}

		// The operand of an ordering, with the number C# compares it as, reads a registered enum's column that holds no ordinals.
		bool OrdersRegisteredEnum(Expression operand)
		{
			while (operand is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } convert && !operand.Type.UnwrapNullableType().IsEnum)
				operand = convert.Operand;

			if (!IsRegisteredEnum(operand.Type.UnwrapNullableType()))
				return false;

			if (Builder.CanBeEvaluatedOnClient(operand))
				return false;

			using (UsingBuildPurpose(BuildPurpose.Sql))
			using (UsingComparedOperand())
			{
				return IsRegisteredEnumColumn(Visit(operand), out _, out var descriptor, out var sourceEnum, operand.Type)
					&& !StoresOrdinals(descriptor, sourceEnum);
			}
		}

		// An ordering left to the client, where a registered cast reads as the number its column's enum is mapped to, 20 for
		// [MapValue(20)], and the other side as E's own. Two casts of such columns are read alike.
		bool IsOrderedByMappedNumber(BinaryExpression node)
		{
			return node.NodeType is ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual or ExpressionType.LessThan or ExpressionType.LessThanOrEqual
				&& GetEnumReadAsMappedNumber(node.Left) != GetEnumReadAsMappedNumber(node.Right);
		}

		Type? GetEnumReadAsMappedNumber(Expression operand)
		{
			while (operand is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } convert && !operand.Type.UnwrapNullableType().IsEnum)
				operand = convert.Operand;

			if (!IsRegisteredEnum(operand.Type.UnwrapNullableType()) || Builder.CanBeEvaluatedOnClient(operand))
				return null;

			using (UsingBuildPurpose(BuildPurpose.Sql))
			using (UsingComparedOperand())
			{
				return IsRegisteredEnumColumn(Visit(operand), out var placeholder, out _, out var sourceEnum, operand.Type)
					&& !ReadsOrdinals(placeholder.Sql, sourceEnum, operand.Type)
						? sourceEnum
						: null;
			}
		}

		// Each member of the column's enum is read as the same number of the enum it is cast to, by the conversion ToReadExpression uses.
		bool ReadsOrdinals(ISqlExpression column, Type sourceEnum, Type type)
		{
			var canBeNull = type.IsNullableType || NullabilityContext.GetContext(BuildContext!.SelectQuery).CanBeNull(column);
			var valueType = Builder.GetReadValueType(column, type, canBeNull);

			if (valueType.UnwrapNullableType() != sourceEnum
				|| MappingSchema.GetConvertExpression(valueType, type, canBeNull, true, ConversionType.FromDatabase) is not { } conversion)
			{
				return true;
			}

			var value = Expression.Parameter(typeof(object), "value");
			var read  = Expression.Lambda<Func<object, object?>>(
				Expression.Convert(conversion.GetBody(Expression.Convert(value, valueType)), typeof(object)),
				value).CompileExpression();

			foreach (var member in Enum.GetValues(sourceEnum))
			{
				try
				{
					if (Convert.ToDecimal(read(member!), CultureInfo.InvariantCulture) != Convert.ToDecimal(member, CultureInfo.InvariantCulture))
						return false;
				}
				catch (Exception)
				{
					// The reader fails on this member with the same error.
				}
			}

			return true;
		}

		private ISqlPredicate? ConvertInPredicate(Expression value, Expression arr)
		{
			var mirroredCast = false;

			// As below: a wrapped inline array is the same list unless it is a client value, which stays a parameter.
			var mappableInline = arr as NewArrayExpression ?? (Builder.CanBeEvaluatedOnClient(arr) ? null : UnwrapInlineArray(arr));

			SearchAsRegisteredEnum(ref value, ref arr, mappableInline);

			mappableInline = arr as NewArrayExpression ?? mappableInline;

			if (value is UnaryExpression boxedValue && TryUnboxRegisteredEnumItems(boxedValue, mappableInline, out var unboxedValue, out var unboxedItems))
			{
				value          = unboxedValue;
				arr            = unboxedItems;
				mappableInline = unboxedItems;
			}

			if (HoldsColumnsStoredDifferently(value, mappableInline))
				return null;

			if (arr.Type.GetItemType() is { } itemType && TryGetRegisteredEnumCast(UnwrapLiftedEnumCast(value), itemType, out var enumCast))
			{
				var sourceEnum = enumCast.Operand.Type.UnwrapNullableType();

				// Literal items, none null, keep the column's own type: lifted to S?, they are written through S?, which misses a
				// schema default of S (to its name), and would be the number.
				var nullable   = enumCast.Operand.Type.IsNullableType
					|| (itemType.IsNullableType && !(mappableInline is { NodeType: ExpressionType.NewArrayInit } literals
						&& literals.Expressions.All(static e => e.UnwrapConvert() is ConstantExpression { Value: not null })));
				var sourceType = nullable ? sourceEnum.MakeNullable() : sourceEnum;

				// Any other S? items beside a non-nullable S column are written through S?, which misses S's schema default to its name.
				if (nullable && !enumCast.Operand.Type.IsNullableType && LosesNameThroughNullable(DescriptorOfColumn(enumCast.Operand), sourceEnum))
					return null;

				Expression? mapped = null;

				if (mappableInline is { NodeType: ExpressionType.NewArrayInit })
				{
					mapped = MapRegisteredEnumItems(mappableInline, itemType, sourceEnum, nullable);
				}
				else if (Builder.CanBeEvaluatedOnClient(arr))
				{
					var item = Expression.Parameter(itemType, "item");

					mapped = Expression.Call(
						CastEnumItemsMethod.MakeGenericMethod(itemType, sourceType),
						Expression.Convert(arr, typeof(IEnumerable<>).MakeGenericType(itemType)),
						Expression.Lambda(CastRegisteredEnum(item, sourceEnum, nullable), item));
				}

				if (mapped != null)
				{
					arr   = mapped;
					value = enumCast.Operand.Type == sourceType ? enumCast.Operand : Expression.Convert(enumCast.Operand, sourceType);
				}
			}
			// The mirrored list, a client value searched among items that hold the cast: the value takes the items' terms.
			else if (mappableInline is { NodeType: ExpressionType.NewArrayInit }
				&& Builder.CanBeEvaluatedOnClient(value)
				&& FindRegisteredEnumCastItem(mappableInline, value.Type, out var nullableOperand) is { } itemCast)
			{
				var sourceEnum = itemCast.Operand.Type.UnwrapNullableType();
				var nullable   = value.Type.IsNullableType || nullableOperand;
				var descriptor = DescriptorOfColumn(itemCast.Operand);

				// A number searched among columns that hold it as text: no column on the left to read it as text.
				if ((nullable && !nullableOperand && LosesNameThroughNullable(descriptor, sourceEnum)) || HoldsNumberAsText(descriptor, sourceEnum))
					return null;

				if (MapRegisteredEnumItems(mappableInline, value.Type, sourceEnum, nullable) is { } mapped)
				{
					arr          = mapped;
					value        = CastRegisteredEnum(value, sourceEnum, nullable);
					mirroredCast = true;
				}
			}

			// A client enum searched among column items of another enum (a registered cast, mapped above or read through a projection) takes the
			// column's terms, as a compared value does. Every other list keeps building the value on its own.
			ColumnDescriptor? besideDescriptor = null;
			ISqlExpression?   besideSql        = null;

			if (value.Type.UnwrapNullableType() is { IsEnum: true } valueEnum
				&& mappableInline is { NodeType: ExpressionType.NewArrayInit }
				&& Builder.CanBeEvaluatedOnClient(value)
				&& mappableInline.Expressions.FirstOrDefault(e => !Builder.CanBeEvaluatedOnClient(e)) is { } columnItem)
			{
				using (UsingComparedOperand())
				{
					if (Visit(columnItem) is SqlPlaceholderExpression itemPlaceholder
						&& QueryHelper.GetColumnDescriptorForComparedValue(itemPlaceholder.Sql) is { MemberType: var memberType } itemDescriptor
						&& memberType.UnwrapNullableType() is { IsEnum: true } columnEnum
						&& (mirroredCast || columnEnum != valueEnum))
					{
						besideDescriptor = itemDescriptor;
						besideSql        = itemPlaceholder.Sql;
					}
				}
			}

			ISqlExpression? expr = null;

			Expression builtExpr;

			using (UsingComparedOperand())
			using (besideDescriptor != null ? UsingColumnDescriptorBeside(besideDescriptor, besideSql!) : null)
			{
				builtExpr = Visit(value);
			}

			if (builtExpr is SqlPlaceholderExpression placeholder)
			{
				expr = ReadAsTheReaderReadsNested(value, placeholder).Sql;
			}
			else if (SequenceHelper.UnwrapDefaultIfEmpty(builtExpr) is SqlGenericConstructorExpression constructor)
			{
				var objParam = Expression.Parameter(typeof(object));

				var getters = new List<SqlGetValue>();
				BuildObjectGetters(constructor, objParam, Expression.Convert(objParam, constructor.ObjectType),
					getters);

				expr = new SqlObjectExpression(MappingSchema, getters.ToArray());
			}

			if (expr == null)
				return null;

			// A wrapped inline array that holds row values is the same IN list as the bare one; a wrapped constant one stays a parameter.
			if (UnwrapInlineArray(arr) is { NodeType: ExpressionType.NewArrayInit } inlineArray && !Builder.CanBeEvaluatedOnClient(arr))
				arr = inlineArray;

			// The client items of a list taken in a column item's terms take them too.
			using (besideDescriptor != null
				? UsingColumnDescriptorBeside(besideDescriptor, besideSql!)
				: UsingColumnDescriptorBeside(QueryHelper.GetColumnDescriptorForComparedValue(expr), expr))
			{
				switch (arr.NodeType)
				{
					case ExpressionType.NewArrayInit:
					{
						var newArr = (NewArrayExpression)arr;

						if (newArr.Expressions.Count == 0)
							return SqlPredicate.False;

						var exprs  = new ISqlExpression[newArr.Expressions.Count];

						var exprType        = QueryHelper.GetDbDataType(expr, MappingSchema);
						var computedDecimal = QueryHelper.IsDecimal(exprType.DataType) && !QueryHelper.IsStoredColumn(expr);

						// (object)e searched in an object list compares as e.Equals(item): an item of another enum is refused as Equals refuses it.
						var searchedEnum = value is UnaryExpression { NodeType: ExpressionType.Convert, Method: null, Type.IsValueType: false } boxing
							&& boxing.Operand.Type.UnwrapNullableType() is { IsEnum: true } boxedEnum
							&& !Builder.CanBeEvaluatedOnClient(value)
								? boxedEnum
								: null;

						for (var i = 0; i < newArr.Expressions.Count; i++)
						{
							var element = searchedEnum != null && !newArr.Expressions[i].Type.IsValueType
								? GuardEnumEqualsValue(newArr.Expressions[i], searchedEnum)
								: newArr.Expressions[i];

							if (Visit(element) is not SqlPlaceholderExpression exprPlaceholder)
								return null;

							exprs[i] = ReadAsTheReaderReadsNested(newArr.Expressions[i], exprPlaceholder).Sql;

							// As a literal beside it in a comparison: a computed decimal has no stored scale to narrow to.
							if (computedDecimal
								&& QueryHelper.UnwrapExpression(exprs[i], checkNullability: true) is SqlValue { Value: decimal itemValue } item
								&& QueryHelper.IsDecimal(item.ValueType.DataType))
								item.ValueType = QueryHelper.GetDecimalTypeForValue(exprType, itemValue);
						}

						return new SqlPredicate.InList(expr, DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeClr ? false : null, false, exprs);
					}

					default:

						if (Builder.CanBeEvaluatedOnClient(arr))
						{
							// The collection is written into the SQL as values, so it takes the terms a constant would.
							var parameter = Builder.ParametersContext.BuildParameter(BuildContext, arr, ConstantDescriptor, buildParameterType : ParametersContext.BuildParameterType.InPredicate);

							if (parameter != null)
							{
								parameter.IsQueryParameter = false;
								return new SqlPredicate.InList(expr, DataOptions.LinqOptions.CompareNulls == CompareNulls.LikeClr ? false : null, false, parameter);
							}
						}

						break;
				}
			}

			return null;
		}

		#endregion

		#region LIKE predicate

		ISqlPredicate? CreateStringPredicate(MethodCallExpression expression, SqlPredicate.SearchString.SearchKind kind, ISqlExpression? caseSensitive)
		{
			var e = expression;

			if (e.Object == null || caseSensitive == null)
				return null;

			var descriptor = SuggestColumnDescriptor(e.Object, e.Arguments[0]);

			SqlPlaceholderExpression? objExpr;
			SqlPlaceholderExpression? argExpr;

			using (UsingSuggestedDescriptor(descriptor))
			{
				objExpr = Visit(e.Object) as SqlPlaceholderExpression;
				argExpr = Visit(e.Arguments[0]) as SqlPlaceholderExpression;
			}

			if (objExpr == null || argExpr == null)
				return null;

			return new SqlPredicate.SearchString(objExpr.Sql, false, argExpr.Sql, kind, caseSensitive);
		}

		#endregion

		#region MakeIsPredicate

		Expression MakeIsPredicateExpression(TableBuilder.TableContext tableContext, TypeBinaryExpression expression)
		{
			var typeOperand = expression.TypeOperand;

			if (typeOperand == tableContext.ObjectType)
			{
				var all = true;
				foreach (var m in tableContext.InheritanceMapping)
				{
					if (m.Type == typeOperand)
					{
						all = false;
						break;
					}
				}

				if (all)
					return Expression.Constant(true);
			}

			var mapping = new List<(InheritanceMapping m, int i)>(tableContext.InheritanceMapping.Count);

			for (var i = 0; i < tableContext.InheritanceMapping.Count; i++)
			{
				var m = tableContext.InheritanceMapping[i];
				if (typeOperand.IsAssignableFrom(m.Type) && !m.IsDefault)
					mapping.Add((m, i));
			}

			var isEqual = true;

			if (mapping.Count == 0)
			{
				for (var i = 0; i < tableContext.InheritanceMapping.Count; i++)
				{
					var m = tableContext.InheritanceMapping[i];
					if (!m.IsDefault)
						mapping.Add((m, i));
				}

				isEqual = false;
			}

			Expression? expr = null;

			foreach (var m in mapping)
			{
				var field = tableContext.SqlTable.FindFieldByMemberName(tableContext.InheritanceMapping[m.i].DiscriminatorName) ?? throw new LinqToDBException($"Field {tableContext.InheritanceMapping[m.i].DiscriminatorName} not found in table {tableContext.NamedTable}");
				var ttype = field.ColumnDescriptor.MemberAccessor.TypeAccessor.Type;
				var obj   = expression.Expression;

				if (obj.Type != ttype)
					obj = Expression.Convert(expression.Expression, ttype);

				var left = field.ColumnDescriptor.GetMemberAccessExpression(obj);
				var code = m.m.Code;

				if (code == null)
					code = left.Type.GetDefaultValue();
				else if (left.Type != code.GetType())
					code = Converter.ChangeType(code, left.Type, MappingSchema);

				Expression right = Expression.Constant(code, left.Type);

				var e = isEqual ? Expression.Equal(left, right) : Expression.NotEqual(left, right);

				expr = expr == null ? e :
					isEqual
						? Expression.OrElse(expr, e)
						: Expression.AndAlso(expr, e);
			}

			return expr!;
		}

		#endregion

		#region BuildExpression

		public Expression CorrectRoot(Expression expr)
		{
			if (expr is MethodCallExpression{ IsQueryable: true, Arguments: [var a0, ..] } mc)
			{
				var firstArg = CorrectRoot(a0);
				if (!ReferenceEquals(firstArg, a0))
				{
					var args = mc.Arguments.ToArray();
					args[0] = firstArg;
					return mc.Update(null, args);
				}
			}
			else if (expr is ContextRefExpression { BuildContext: DefaultIfEmptyBuilder.DefaultIfEmptyContext di })
			{
				return CorrectRoot(new ContextRefExpression(expr.Type, di.Sequence));
			}

			var newExpr = BuildExpression(expr, BuildPurpose.Traverse);
			if (!ExpressionEqualityComparer.Instance.Equals(newExpr, expr))
			{
				newExpr = CorrectRoot(newExpr);
			}

			return newExpr;
		}

		int _gettingSubquery;

		public IBuildContext? GetSubQuery(Expression expr, IBuildContext onContext, out bool isSequence, out string? errorMessage, out Expression? errorExpression)
		{
			errorExpression = null;

			var info = new BuildInfo(onContext, expr, new SelectQuery())
			{
				CreateSubQuery       = true,
				IsSubqueryExpression = true,
			};

			if (_buildFlags.HasFlag(BuildFlags.ForceOuter))
			{
				info.SourceCardinality = SourceCardinality.ZeroOrMany;
			}

			using var snapshot = _gettingSubquery == 0 && Builder.ValidateSubqueries ? CreateSnapshot() : null;

			++_gettingSubquery;
			// reset flags + ambient column descriptor: both are current-level state (the descriptor is e.g. a
			// projection member being built) and must not leak into subquery building (issue #5576)
			using var saveFlags      = UsingBuildFlags(BuildFlags.None);
			using var saveDescriptor = UsingColumnDescriptor(null);

			var       buildResult    = Builder.TryBuildSequence(info);
			--_gettingSubquery;

			if (expr is ContextRefExpression contextRef && ReferenceEquals(contextRef.BuildContext, buildResult.BuildContext))
			{
				errorMessage = null;
				isSequence   = false;
				return null;
			}

			isSequence = buildResult.IsSequence;

			if (buildResult.BuildContext != null)
			{
				if (_gettingSubquery == 0)
				{
					++_gettingSubquery;
					var isSupported = Builder.IsSupportedSubquery(onContext, buildResult.BuildContext, loadedSeparately: _buildPurpose is BuildPurpose.Expression, out errorMessage);
					--_gettingSubquery;
					if (!isSupported)
					{
						buildResult.BuildContext.Detach();
						return buildResult.BuildContext;
					}
				}
			}

			snapshot?.Accept();

			errorMessage    = buildResult.AdditionalDetails;
			errorExpression = buildResult.ErrorExpression;

			return buildResult.BuildContext;
		}

		public Expression PrepareSubqueryExpression(Expression expr)
		{
			var newExpr = expr;

			if (expr.NodeType == ExpressionType.Call)
			{
				var mc = (MethodCallExpression)expr;
				if (mc is
				    {
					    IsQueryable: true,
					    Method.Name:
					    nameof(Enumerable.FirstOrDefault)
					    or nameof(Enumerable.First)
					    or nameof(Enumerable.Single)
					    or nameof(Enumerable.SingleOrDefault),
					    Arguments: [var a0, var a1],
				    })
				{
					Expression whereMethod;

					var typeArguments = mc.Method.GetGenericArguments();
					if (mc.Method.DeclaringType == typeof(Queryable))
					{
						var methodInfo = Methods.Queryable.Where.MakeGenericMethod(typeArguments);
						whereMethod = Expression.Call(methodInfo, a0, a1);
						var limitCall = Expression.Call(typeof(Queryable), mc.Method.Name, typeArguments, whereMethod);

						newExpr = limitCall;
					}
					else
					{
						var methodInfo = Methods.Enumerable.Where.MakeGenericMethod(typeArguments);
						whereMethod = Expression.Call(methodInfo, a0, a1);
						var limitCall = Expression.Call(typeof(Enumerable), mc.Method.Name, typeArguments, whereMethod);

						newExpr = limitCall;
					}
				}
			}

			return newExpr;
		}

		#endregion

		sealed class TranslationContext : ITranslationContext
		{
			sealed class SqlExpressionFactory : ISqlExpressionFactory
			{
				readonly ITranslationContext _translationContext;

				public SqlExpressionFactory(ITranslationContext translationContext)
				{
					_translationContext = translationContext;
				}

				public DataOptions DataOptions                              => _translationContext.DataOptions;
				public DbDataType  GetDbDataType(ISqlExpression expression) => _translationContext.GetDbDataType(expression);
				public DbDataType  GetDbDataType(Type           type)       => _translationContext.MappingSchema.GetDbDataType(type);
			}

			public void Init(ExpressionBuildVisitor visitor, IBuildContext? currentContext, string? currentAlias, Expression member)
			{
				Visitor        = visitor;
				CurrentContext = currentContext;
				CurrentAlias   = currentAlias;
				Member         = member;
			}

			public void Cleanup()
			{
				Visitor        = default!;
				CurrentContext = default!;
				CurrentAlias   = default!;
				Member         = default!;
			}

			// The member being translated, whose operands Translate is asked for.
			Expression Member { get; set; } = default!;

			public TranslationContext()
			{
				ExpressionFactory = new SqlExpressionFactory(this);
			}

			public ISqlExpressionFactory ExpressionFactory { get; }

			public ExpressionBuildVisitor Visitor                 { get; private set; } = default!;
			public ExpressionBuilder      Builder                 => Visitor.Builder;
			public IBuildContext?         CurrentContext          { get; private set; }
			public ColumnDescriptor?      CurrentColumnDescriptor => Visitor.CurrentDescriptor;
			public string?                CurrentAlias            { get; private set; }

			static BuildPurpose GetBuildPurpose(TranslationFlags translationFlags)
			{
				var result = BuildPurpose.None;

				if (translationFlags.HasFlag(TranslationFlags.Expression))
				{
					result = BuildPurpose.Expression;
				}

				if (translationFlags.HasFlag(TranslationFlags.Sql))
				{
					result = BuildPurpose.Sql;
				}

				if (translationFlags.HasFlag(TranslationFlags.Expand))
				{
					result = BuildPurpose.Expand;
				}

				if (translationFlags.HasFlag(TranslationFlags.Traverse))
				{
					result = BuildPurpose.Traverse;
				}

				return result;
			}

			public Expression Translate(Expression expression, TranslationFlags translationFlags = TranslationFlags.Sql)
			{
				var buildPurpose = GetBuildPurpose(translationFlags);
				if (CurrentContext == null)
					throw new InvalidOperationException("CurrentContext not initialized");

				using var saveFlags = Visitor.UsingBuildFlags(IsOperandOutsideDefaultDomain(Member, expression)
					? Visitor._buildFlags & ~BuildFlags.ValueOfProjection
					: Visitor._buildFlags);

				// A translator translating its own arguments: PreferClientCalculation must not leave them client-side.
				var translated = Builder.BuildSqlExpression(CurrentContext, expression, buildPurpose, BuildFlags.InsideTranslation, alias: CurrentAlias);

				if (translated is not SqlPlaceholderExpression placeholder)
					return translated;

				if (Visitor.IsStoredEnumArgument(expression, placeholder))
					return CreateErrorExpression(expression);

				return Visitor.ReadAsTheReaderReads(expression, placeholder);
			}

			public bool TranslateExpression(Expression expression, [NotNullWhen(true)] out ISqlExpression? sql, [NotNullWhen(false)] out SqlErrorExpression? error)
			{
				var translated = Translate(expression, TranslationFlags.Sql);
				if (translated is SqlPlaceholderExpression placeholder)
				{
					sql   = placeholder.Sql;
					error = null;
					return true;
				}

				if (translated is SqlErrorExpression sqlError)
				{
					sql   = null;
					error = sqlError;
					return false;
				}

				sql   = null;
				error = CreateErrorExpression(expression);
				return false;
			}

			public MappingSchema MappingSchema => CurrentContext?.MappingSchema ?? throw new InvalidOperationException();
			public DataOptions   DataOptions   => Builder.DataOptions;

			public TranslationProviderFlags ProviderFlags => Builder.TranslationProviderFlags;

			public SelectQuery CurrentSelectQuery => CurrentContext?.SelectQuery ?? throw new InvalidOperationException();

			public SqlPlaceholderExpression CreatePlaceholder(SelectQuery selectQuery, ISqlExpression sqlExpression, Expression basedOn)
			{
				return new SqlPlaceholderExpression(selectQuery, sqlExpression, basedOn);
			}

			public SqlErrorExpression CreateErrorExpression(Expression basedOn, string? message = null, Type? type = null)
			{
				return new SqlErrorExpression(basedOn, message, type ?? basedOn.Type);
			}

			public Expression? GetAggregationContext(Expression expression)
			{
				var result = Builder.BuildTraverseExpression(expression);
				if (result is ContextRefExpression contextRef)
				{
					if (contextRef.BuildContext is AggregateExecuteBuilder.AggregateRootContext)
						return result;
					if (contextRef.BuildContext is GroupByBuilder.GroupByContext groupByContext)
						return SequenceHelper.CreateRef(groupByContext.SubQuery);
				}

				var elementType = TypeHelper.GetEnumerableElementType(expression.Type);
				var param       = Expression.Parameter(typeof(IEnumerable<>).MakeGenericType(elementType), "source");
				var emptyLambda = Expression.Lambda(Expression.Constant(1, typeof(int)), param);
				var queryable   = expression;

				if (!typeof(IQueryable<>).IsSameOrParentOf(queryable.Type))
				{
					queryable = Expression.Call(typeof(Queryable), nameof(Queryable.AsQueryable), [elementType], queryable);
				}

				var executorCall = Expression.Call(typeof(LinqExtensions), nameof(LinqExtensions.AggregateExecute), [elementType, typeof(int)], queryable, emptyLambda);

				return Builder.TryBuildSequence(new BuildInfo(CurrentContext, executorCall, CurrentSelectQuery) { CreateSubQuery = true, IsAggregation = true }) switch
				{
					{ BuildContext: { } bc } => SequenceHelper.CreateRef(bc).WithType(expression.Type),

					_ => null,
				};
			}

			public SelectQuery GetAggregationSelectQuery(Expression enumerableContext)
			{
				return enumerableContext switch
				{
					ContextRefExpression { BuildContext: GroupByBuilder.GroupByContext groupByContext } =>
						groupByContext.SubQuery.SelectQuery,

					ContextRefExpression { BuildContext: { } bc } =>
						bc.SelectQuery,

					_ => throw new InvalidOperationException("Invalid enumerable context"),
				};
			}

			public Expression? BuildArrayAggregationFunction(
				int                                                       sequenceExpressionIndex,
				Expression                                                functionExpression,
				AllowedAggregationOperators                               allowedOperations,
				Func<IAggregationContext, BuildAggregationFunctionResult> functionFactory
			)
			{
				return Builder.BuildArrayAggregationFunction(sequenceExpressionIndex, functionExpression, allowedOperations, functionFactory);
			}

			public Expression? BuildAggregationFunction(
				int                                                       sequenceExpressionIndex,
				Expression                                                functionExpression,
				AllowedAggregationOperators                               allowedOperations,
				Func<IAggregationContext, BuildAggregationFunctionResult> functionFactory
			)
			{
				return Builder.BuildAggregationFunction(sequenceExpressionIndex, functionExpression, allowedOperations, functionFactory);
			}

			public bool CanBeEvaluatedOnClient(Expression expression)
			{
				return Builder.CanBeEvaluatedOnClient(expression);
			}

			public bool CanBeEvaluated(Expression expression)
			{
				return Builder.CanBeEvaluated(expression);
			}

			public object? Evaluate(Expression expression)
			{
				return Builder.Evaluate(expression);
			}

			public bool TryEvaluate(ISqlExpression expression, out object? result)
			{
				var context = new EvaluationContext();
				return expression.TryEvaluateExpression(context, out result);
			}

			public void MarkAsNonParameter(Expression expression, object? currentValue)
			{
				Builder.ParametersContext.MarkAsValue(expression, currentValue);
			}

			public IDisposable UsingColumnDescriptor(ColumnDescriptor? columnDescriptor)
			{
				return Visitor.UsingColumnDescriptor(columnDescriptor);
			}

			public IDisposable UsingComparisonDescriptor(Expression left, Expression right)
			{
				return Visitor.UsingComparisonDescriptor(CurrentContext, left, right);
			}

			public IDisposable UsingCurrentAggregationContext(Expression basedOn)
			{
				return basedOn switch
				{
					ContextRefExpression contextRef => new CurrentContextScope(this, contextRef.BuildContext),
					_                               => throw new InvalidOperationException("Invalid context reference"),
				};
			}

			sealed class CurrentContextScope : IDisposable
			{
				readonly IBuildContext?     _oldContext;
				readonly IDisposable        _disposable;
				readonly TranslationContext _translationContext;

				public CurrentContextScope(TranslationContext translationContext, IBuildContext newContext)
				{
					_translationContext               = translationContext;
					_oldContext                       = translationContext.CurrentContext;
					_disposable                       = translationContext.Visitor.UsingBuildContext(newContext);
					translationContext.CurrentContext = newContext;
				}

				public void Dispose()
				{
					_translationContext.CurrentContext = _oldContext;
					_disposable.Dispose();
				}
			}
		}

		static ObjectPool<TranslationContext> _translationContexts = new(() => new TranslationContext(), c => c.Cleanup(), 100);

		TranslationFlags GetTranslationFlags()
		{
			var result = TranslationFlags.None;

			if (_buildPurpose is BuildPurpose.Sql)
				result |= TranslationFlags.Sql;

			if (_buildPurpose is BuildPurpose.Expression)
			{
				if (_buildFlags.HasFlag(BuildFlags.ForSetProjection))
					result |= TranslationFlags.Sql;
				else
					result |= TranslationFlags.Expression;
			}

			if (result == TranslationFlags.None)
				result = TranslationFlags.Sql;

			return result;
		}

		public bool TranslateMember(IBuildContext? context, Expression memberExpression, [NotNullWhen(true)] out Expression? translated)
		{
			translated = null;

			if (memberExpression
			    is MethodCallExpression
			    or MemberExpression
			    or NewExpression
			    or UnaryExpression
			    or BinaryExpression)
			{
				// A function of a set is given its values as the rows have them: NULL is how it learns that a row has none.
				var isSetFunction = IsSetFunctionCall(memberExpression);

				using var saveFlags = UsingBuildFlags(WithFunctionArgument(memberExpression, isSetFunction, isSetFunction
					? _buildFlags & ~BuildFlags.ValueOfProjection
					: _buildFlags));

				if (context?.SelectQuery != null)
				{
					if (GetAlreadyTranslated(context.SelectQuery, memberExpression, out translated))
						return true;
				}

				using var translationContext = _translationContexts.Allocate();

				translationContext.Value.Init(this, context, Alias, memberExpression);

				translated = Builder._memberTranslator.Translate(translationContext.Value, memberExpression, GetTranslationFlags());

				if (translated == null)
					return false;

				if (!IsSame(translated, memberExpression))
				{
					if (context?.SelectQuery != null)
						RegisterTranslatedSql(context.SelectQuery, translated, memberExpression);
					return true;
				}
			}

			return false;
		}

		/// <summary>
		/// A call that takes a sequence or a per-element lambda is a function of a set (an aggregate, a window function).
		/// A <see cref="string"/> or a <see langword="byte"/> array is one value, not a sequence. An inline array passed to a
		/// <see langword="params"/> parameter, or to a <see cref="string"/> method, is a list of values, not a set.
		/// </summary>
		static bool IsSetFunctionCall(Expression expression)
		{
			if (expression is not MethodCallExpression call)
				return false;

			if (call.Object != null && IsSetOrLambda(call.Object))
				return true;

			ParameterInfo[]? parameters = null;

			for (var i = 0; i < call.Arguments.Count; i++)
			{
				var argument = call.Arguments[i];

				if (!IsSetOrLambda(argument))
					continue;

				if (UnwrapInlineArray(argument) != null
					&& (call.Method.DeclaringType == typeof(string) || (parameters ??= call.Method.GetParameters())[i].IsDefined(typeof(ParamArrayAttribute), false)))
					continue;

				return true;
			}

			return false;

			static bool IsSetOrLambda(Expression expression)
			{
				var type = expression.Type;

				return typeof(Delegate).IsAssignableFrom(type)
					|| typeof(LambdaExpression).IsAssignableFrom(type)
					|| type != typeof(string) && type != typeof(byte[]) && typeof(IEnumerable).IsAssignableFrom(type);
			}
		}

		/// <summary>
		/// Whether a call reads any value: an argument, or the instance it is called on.
		/// </summary>
		static bool HasArguments(Expression expression)
		{
			return expression switch
			{
				MethodCallExpression call   => call.Object != null || call.Arguments.Count > 0,
				MemberExpression     member => member.Expression != null,
				_                           => true,
			};
		}

		// BuildArrayAggregationFunction reads an inline array through these wrappers as the same list of values. Its chain
		// methods (Where, Select, OrderBy, Distinct) are not followed: their lambdas would be decided too. Only the BCL wrappers
		// are the array itself: LinqExtensions.AsQueryable(IDataContext) is a query of the data context, so it keeps its own path.
		internal static NewArrayExpression? UnwrapInlineArray(Expression expression)
		{
			expression = expression.UnwrapConvert();

			while (expression is MethodCallExpression wrapper && wrapper.IsSameGenericMethod(Methods.Queryable.AsQueryable, Methods.Enumerable.AsEnumerable))
				expression = wrapper.Arguments[0];

			return expression as NewArrayExpression;
		}

		public SqlPlaceholderExpression MakeColumn(SelectQuery? parentQuery, SqlPlaceholderExpression sqlPlaceholder, bool asNew = false)
		{
			if (parentQuery == sqlPlaceholder.SelectQuery)
				throw new InvalidOperationException();

			var placeholderType = sqlPlaceholder.Type;
			if (placeholderType.IsNullableType)
				placeholderType = placeholderType.UnwrapNullableType();

			if (sqlPlaceholder.SelectQuery == null)
				throw new InvalidOperationException($"Placeholder with path '{sqlPlaceholder.Path}' and SQL '{sqlPlaceholder.Sql}' has no SelectQuery defined.");

			// A select list that defines the query's structure holds its columns already, and a column added to it would change
			// what it defines: the value is read from the column there, as the option reads it.
			var carriesDefault = CarriesDefault(sqlPlaceholder.Sql) && !DefinesStructure(sqlPlaceholder.SelectQuery);
			var key            = new ColumnCacheKey(sqlPlaceholder.Path, placeholderType, sqlPlaceholder.SelectQuery, parentQuery, carriesDefault);

			if (!asNew && _columnCache.TryGetValue(key, out var placeholder))
			{
				return placeholder.WithType(sqlPlaceholder.Type);
			}

			var alias = sqlPlaceholder.Alias;

			if (string.IsNullOrEmpty(alias))
			{
				if (sqlPlaceholder.TrackingPath is MemberExpression tme)
					alias = tme.Member.Name;
				else if (sqlPlaceholder.Path is MemberExpression me)
					alias = me.Member.Name;
			}

			/*

			// Left here for simplifying debugging

			var findStr = "Ref(TableContext[ID:1](13)(T: 14)::ElementTest).Id";
			if (sqlPlaceholder.Path.ToString().Contains(findStr))
			{
				var found = _columnCache.Keys.FirstOrDefault(c => c.Expression?.ToString().Contains(findStr) == true);
				if (found.Expression != null)
				{
					if (_columnCache.TryGetValue(found, out var current))
					{
						var fh = ExpressionEqualityComparer.Instance.GetHashCode(found.Expression);
						var kh = ExpressionEqualityComparer.Instance.GetHashCode(key.Expression);

						var foundHash = ColumnCacheKey.ColumnCacheKeyComparer.GetHashCode(found);
						var KeyHash   = ColumnCacheKey.ColumnCacheKeyComparer.GetHashCode(key);
					}
				}
			}

			*/

			var sql    = sqlPlaceholder.Sql;
			var idx    = sqlPlaceholder.SelectQuery.Select.AddNew(sql);
			var column = sqlPlaceholder.SelectQuery.Select.Columns[idx];

			if (!string.IsNullOrEmpty(alias))
			{
				column.RawAlias = alias;
			}

			if (carriesDefault)
				(_decidedColumns ??= new()).Add(column);

			placeholder = ExpressionBuilder.CreatePlaceholder(parentQuery, column, sqlPlaceholder.Path, sqlPlaceholder.ConvertType, alias, idx, trackingPath: sqlPlaceholder.TrackingPath);

#if DEBUG
			placeholder.AppendHistory(sqlPlaceholder);
#endif

			if (!asNew)
				_columnCache.Add(key, placeholder);

			return placeholder;
		}

		// A value of the projection read as the reader reads it and the same path read by a predicate or a key are different
		// columns; only a query that has made a default is searched for one.
		bool CarriesDefault(ISqlExpression sql)
		{
			return _madeDefault && (_readAsDefaultVisitor ??= new(this)).CarriesDefault(sql);
		}

		// An entry built on the other side of the reader's rule serves this side too wherever the rule cannot change it: the side
		// that reads as the reader takes an entry reaching no leaf the rule defaults, the other side an entry it changed nowhere.
		bool TryGetBuiltAcrossTheReader(ExprCacheKey cacheKey, [NotNullWhen(true)] out Expression? translated)
		{
			if (!_translationCache.TryGetValue(cacheKey.WithReadsAsTheReader(!cacheKey.ReadsAsTheReader), out translated))
				return false;

			if (cacheKey.ReadsAsTheReader ? ReachesReadAsDefault(translated) : CarriesDefault(translated))
			{
				translated = null;
				return false;
			}

			return true;
		}

		bool CarriesDefault(Expression expression)
		{
			if (!_madeDefault)
				return false;

			foreach (var placeholder in ExpressionBuilder.CollectPlaceholders(expression, true))
			{
				if (CarriesDefault(placeholder.Sql))
					return true;
			}

			return false;
		}

		bool ReachesReadAsDefault(Expression expression)
		{
			return (_readAsDefaultVisitor ??= new(this)).ReachesReadAsDefault(ExpressionBuilder.CollectPlaceholders(expression, true));
		}

		static bool DefinesStructure(SelectQuery selectQuery)
		{
			return selectQuery.Select.IsDistinct || selectQuery.Select.IsDistinctOn || !selectQuery.GroupBy.IsEmpty || selectQuery.HasSetOperators;
		}

		NullabilityContext GetNullabilityContext()
		{
			_nullabilityContext ??= NullabilityContext.GetContext(BuildContext?.SelectQuery);
			return _nullabilityContext;
		}

		NullabilityContext GetNullabilityContext(SelectQuery? selectQuery)
		{
			return selectQuery == null || ReferenceEquals(selectQuery, BuildContext?.SelectQuery)
				? GetNullabilityContext()
				: NullabilityContext.GetContext(selectQuery);
		}

		// Searches cached SQL in the positions the reader's rule reads: a nested query through its projection alone, its structure
		// being built outside the projection's scope, and a column read from a wrapper in the query that calculated it. A column
		// made of a default is known by identity (_decidedColumns).
		sealed class ReadAsDefaultVisitor : QueryElementVisitor
		{
			readonly ExpressionBuildVisitor _visitor;
			readonly HashSet<IQueryElement> _visited = new(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default);

			bool               _decisions;
			NullabilityContext _nullability = null!;
			bool               _found;

			public ReadAsDefaultVisitor(ExpressionBuildVisitor visitor) : base(VisitMode.ReadOnly)
			{
				_visitor = visitor;
			}

			public bool CarriesDefault(ISqlExpression sql)
			{
				_decisions = true;

				try
				{
					Visit(sql);

					return _found;
				}
				finally
				{
					Cleanup();
				}
			}

			public bool ReachesReadAsDefault(List<SqlPlaceholderExpression> placeholders)
			{
				_decisions = false;

				try
				{
					foreach (var placeholder in placeholders)
					{
						_nullability = _visitor.GetNullabilityContext(placeholder.SelectQuery);

						Visit(placeholder.Sql);

						if (_found)
							return true;
					}

					return false;
				}
				finally
				{
					Cleanup();
				}
			}

			public override void Cleanup()
			{
				_visited.Clear();

				_nullability = null!;
				_found       = false;

				base.Cleanup();
			}

			[return: NotNullIfNotNull(nameof(element))]
			public override IQueryElement? Visit(IQueryElement? element)
			{
				return _found ? element : base.Visit(element);
			}

			protected internal override IQueryElement VisitSqlDefaultValueExpression(SqlDefaultValueExpression element)
			{
				_found = _decisions;
				return element;
			}

			protected internal override IQueryElement VisitSqlFieldReference(SqlField element)
			{
				_found = !_decisions && IsReadAsDefault(element);
				return element;
			}

			protected internal override IQueryElement VisitSqlCteTableField(SqlCteTableField element)
			{
				_found = !_decisions && IsReadAsDefault(element);
				return element;
			}

			protected internal override IQueryElement VisitSqlColumnReference(SqlColumn element)
			{
				if (_decisions)
				{
					_found = _visitor._decidedColumns?.Contains(element) == true;
				}
				else if (IsReadAsDefault(element))
				{
					_found = true;
				}
				else if (_visited.Add(element))
				{
					var nullability = Enter(element.Parent);

					Visit(element.Expression);

					_nullability = nullability;
				}

				return element;
			}

			protected internal override IQueryElement VisitSqlQuery(SelectQuery selectQuery)
			{
				if (_visited.Add(selectQuery))
				{
					var nullability = Enter(selectQuery);

					foreach (var column in selectQuery.Select.Columns)
					{
						Visit(column.Expression);

						if (_found)
							break;
					}

					_nullability = nullability;
				}

				return selectQuery;
			}

			// Moves the search into the query a value belongs to; returns the context to restore.
			NullabilityContext Enter(SelectQuery? frame)
			{
				var nullability = _nullability;

				if (!_decisions)
					_nullability = _visitor.GetNullabilityContext(frame);

				return nullability;
			}

			bool IsReadAsDefault(ISqlExpression leaf)
			{
				return _visitor.IsReadAsDefault(leaf, _nullability, NullabilityContext.NonQuery, out _, out _);
			}
		}

		[DebuggerDisplay("S: {SelectQuery?.SourceID}, E: {Expression}, D: {CarriesDefault}")]
		readonly struct ColumnCacheKey
		{
			public ColumnCacheKey(Expression? expression, Type resultType, SelectQuery selectQuery, SelectQuery? parentQuery, bool carriesDefault)
			{
				Expression     = expression;
				ResultType     = resultType;
				SelectQuery    = selectQuery;
				ParentQuery    = parentQuery;
				CarriesDefault = carriesDefault;
			}

			public Expression?  Expression     { get; }
			public Type         ResultType     { get; }
			public SelectQuery  SelectQuery    { get; }
			public SelectQuery? ParentQuery    { get; }
			public bool         CarriesDefault { get; }

			private sealed class ColumnCacheKeyEqualityComparer : IEqualityComparer<ColumnCacheKey>
			{
				public bool Equals(ColumnCacheKey x, ColumnCacheKey y)
				{
					return x.ResultType == y.ResultType                                           &&
					       ExpressionEqualityComparer.Instance.Equals(x.Expression, y.Expression) &&
					       ReferenceEquals(x.SelectQuery, y.SelectQuery)                          &&
					       ReferenceEquals(x.ParentQuery, y.ParentQuery)                          &&
					       x.CarriesDefault == y.CarriesDefault;
				}

				public int GetHashCode(ColumnCacheKey obj)
				{
					return HashCode.Combine(
						obj.ResultType,
						ExpressionEqualityComparer.Instance.GetHashCode(obj.Expression),
						obj.SelectQuery,
						obj.ParentQuery,
						obj.CarriesDefault
					);
				}
			}

			public static IEqualityComparer<ColumnCacheKey> ColumnCacheKeyComparer { get; } = new ColumnCacheKeyEqualityComparer();
		}

		[DebuggerDisplay("S: {SelectQuery?.SourceID} F: {Flags}, E: {Expression}, C: {Context}, CD: {ColumnDescriptor}, R: {ReadsAsTheReader}")]
		readonly struct ExprCacheKey
		{
			public ExprCacheKey(Expression expression, IBuildContext? context, ColumnDescriptor? columnDescriptor, SelectQuery? selectQuery, ProjectFlags flags, bool readsAsTheReader = false)
			{
				Expression       = expression;
				Context          = context;
				ColumnDescriptor = columnDescriptor;
				SelectQuery      = selectQuery;
				Flags            = flags;
				ReadsAsTheReader = readsAsTheReader;
			}

			public Expression        Expression       { get; }
			public IBuildContext?    Context          { get; }
			public ColumnDescriptor? ColumnDescriptor { get; }
			public SelectQuery?      SelectQuery      { get; }
			public ProjectFlags      Flags            { get; }
			public bool              ReadsAsTheReader { get; }

			public ExprCacheKey WithReadsAsTheReader(bool readsAsTheReader)
			{
				return new ExprCacheKey(Expression, Context, ColumnDescriptor, SelectQuery, Flags, readsAsTheReader);
			}

			sealed class ExprCacheKeyEqualityComparer : IEqualityComparer<ExprCacheKey>
			{
				public bool Equals(ExprCacheKey x, ExprCacheKey y)
				{
					return ExpressionEqualityComparer.Instance.Equals(x.Expression, y.Expression) &&
					       Equals(x.Context,          y.Context)                                  &&
					       Equals(x.SelectQuery,      y.SelectQuery)                              &&
					       Equals(x.ColumnDescriptor, y.ColumnDescriptor)                         &&
					       x.Flags            == y.Flags                                          &&
					       x.ReadsAsTheReader == y.ReadsAsTheReader;
				}

				public int GetHashCode(ExprCacheKey obj)
				{
					return HashCode.Combine(
						ExpressionEqualityComparer.Instance.GetHashCode(obj.Expression),
						obj.Context,
						obj.SelectQuery,
						obj.ColumnDescriptor,
						obj.Flags,
						obj.ReadsAsTheReader
					);
				}
			}

			public static IEqualityComparer<ExprCacheKey> SqlCacheKeyComparer { get; } = new ExprCacheKeyEqualityComparer();
		}
	}
}
