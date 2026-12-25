using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Mapping;
using LinqToDB.Internal.Reflection;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq.Builder
{
	[BuildsMethodCall(nameof(LinqExtensions.Unpivot), nameof(LinqExtensions.UnpivotMulti))]
	sealed class UnpivotBuilder : MethodCallBuilder
	{
		public static bool CanBuildMethod(MethodCallExpression call)
			=> call.IsQueryable
				&& call.Method.DeclaringType == typeof(LinqExtensions)
				&& call.Arguments.Count == 5;

		protected override BuildSequenceResult BuildMethodCall(ExpressionBuilder builder, MethodCallExpression methodCall, BuildInfo buildInfo)
		{
			if (string.Equals(methodCall.Method.Name, nameof(LinqExtensions.UnpivotMulti), StringComparison.Ordinal))
				return BuildMultiValue(builder, methodCall, buildInfo);

			var info = UnpivotInfo.Parse(builder, methodCall);

			BuildSequenceResult sourceResult;

			// Resolve the name column through the source's own mapping schema: build the source ahead of the lowering, and
			// at the root reuse that build as the first branch so builder-wide state (query tags, hints) is not repeated.
			// A sub-query re-resolves a context reference through GetContext, which a projected source cannot answer.
			// The reuse goes through EagerContext, which stops the reference expanding to the source's root table and
			// so dropping its Where / OrderBy / Take.
			//
			// UNION ALL branches do not carry the source's ordering; a single branch is the source itself and does.
			using (info.Columns.Count > 1 ? builder.IsolateOrderBy() : null)
				sourceResult = builder.TryBuildSequence(new BuildInfo(buildInfo, info.Source, new SelectQuery()));

			if (sourceResult.BuildContext == null)
				return sourceResult;

			// After a join the source carries the outer handle's schema; the table the rows come from has its own.
			var mappingSchema = SequenceHelper.GetTableOrCteContext(sourceResult.BuildContext)?.MappingSchema ?? sourceResult.BuildContext.MappingSchema;

			var lowered = BuildLoweredExpression(info, mappingSchema, buildInfo.CreateSubQuery ? null : new EagerContext(sourceResult.BuildContext, info.SourceType));

			return BuildSequenceResult.FromContext(builder.BuildSequence(new BuildInfo(buildInfo, lowered)));
		}

		#region Multi-value

		static BuildSequenceResult BuildMultiValue(ExpressionBuilder builder, MethodCallExpression methodCall, BuildInfo buildInfo)
		{
			var genericArgs    = methodCall.Method.GetGenericArguments();
			var sourceType     = genericArgs[0];
			var valueType      = genericArgs[1];
			var resultType     = genericArgs[2];
			var sourceExpr     = methodCall.Arguments[0];
			var includeNulls   = (UnpivotNulls)methodCall.Arguments[1].EvaluateExpression()! == UnpivotNulls.IncludeNulls;
			var resultSelector = methodCall.Arguments[2].UnwrapLambda();
			// Columns arrive flattened group-major alongside the group names - see BuildMultiValueUnpivot.
			var names       = methodCall.Arguments[3].EvaluateExpression<string[]>()!;
			var columnExprs = ((NewArrayExpression)methodCall.Arguments[4]).Expressions;
			var groupSize   = resultSelector.Parameters.Count - 2;

			var groups = new (string name, LambdaExpression[] columns)[names.Length];

			for (var i = 0; i < names.Length; i++)
			{
				var columns = new LambdaExpression[groupSize];

				for (var j = 0; j < groupSize; j++)
					columns[j] = columnExprs[(i * groupSize) + j].UnwrapLambda();

				groups[i] = (names[i], columns);
			}

			// UNION ALL: one projected SELECT per group.
			var selectMethod = Methods.Queryable.Select.MakeGenericMethod(sourceType, resultType);
			var whereMethod  = Methods.Queryable.Where .MakeGenericMethod(sourceType);
			var concatMethod = Methods.Queryable.Concat.MakeGenericMethod(resultType);

			var nullableValueType = GetNullableValueType(valueType);

			Expression? accumulated = null;

			foreach (var (name, columns) in groups)
			{
				var rowParam = Expression.Parameter(sourceType, "row");
				var args     = new Expression[columns.Length + 2];
				args[0] = rowParam;
				args[1] = Expression.Constant(name);
				for (var i = 0; i < columns.Length; i++)
					args[i + 2] = columns[i].GetBody(rowParam);

				var branchSource = sourceExpr;

				// A group is excluded only when every one of its values is NULL.
				if (!includeNulls)
				{
					var whereParam = Expression.Parameter(sourceType, "row");
					var anyValue   = columns
						.Select(c => (Expression)IsNotNull(c.GetBody(whereParam), nullableValueType))
						.Aggregate(Expression.OrElse);

					branchSource = Expression.Call(whereMethod, branchSource, Expression.Quote(Expression.Lambda(anyValue, whereParam)));
				}

				var branch = Expression.Call(selectMethod, branchSource, Expression.Quote(Expression.Lambda(resultSelector.GetBody(args), rowParam)));
				accumulated = accumulated == null ? branch : Expression.Call(concatMethod, accumulated, branch);
			}

			return BuildSequenceResult.FromContext(builder.BuildSequence(new BuildInfo(buildInfo, accumulated!)));
		}

		#endregion

		#region Portable lowering

		static Expression BuildLoweredExpression(UnpivotInfo info, MappingSchema mappingSchema, IBuildContext? builtSourceContext)
		{
			var builtSource = builtSourceContext == null
				? info.Source
				: new ContextRefExpression(typeof(IQueryable<>).MakeGenericType(info.SourceType), builtSourceContext);

			var selectMethod = Methods.Queryable.Select.MakeGenericMethod(info.SourceType, info.ResultType);
			var whereMethod  = Methods.Queryable.Where .MakeGenericMethod(info.SourceType);
			var concatMethod = Methods.Queryable.Concat.MakeGenericMethod(info.ResultType);

			var nullableValueType = GetNullableValueType(info.ValueType);

			Expression? accumulated = null;

			var columns = info.Columns.Select(ReadCellAsColumn).ToList();
			var names   = GetPhysicalColumnNames(columns, info.SourceType, mappingSchema);

			for (var i = 0; i < columns.Count; i++)
			{
				var column   = columns[i];
				var name     = names[i];
				var rowParam = Expression.Parameter(info.SourceType, "row");

				var projectionBody   = info.ResultSelector.GetBody(rowParam, Expression.Constant(name), column.GetBody(rowParam));
				var projectionLambda = Expression.Lambda(projectionBody, rowParam);

				var branchSource = accumulated == null ? builtSource : info.Source;

				if (!info.IncludeNulls)
				{
					var whereParam  = Expression.Parameter(info.SourceType, "row");
					var whereLambda = Expression.Lambda(IsNotNull(column.GetBody(whereParam), nullableValueType), whereParam);

					branchSource = Expression.Call(whereMethod, branchSource, Expression.Quote(whereLambda));
				}

				var branch = Expression.Call(selectMethod, branchSource, Expression.Quote(projectionLambda));

				accumulated = accumulated == null ? branch : Expression.Call(concatMethod, accumulated, branch);
			}

			return accumulated!;
		}

		// A non-nullable member still reads NULL from the outer side of a join, so the test is lifted rather
		// than skipped.
		static Type GetNullableValueType(Type valueType)
			=> valueType.IsValueType && Nullable.GetUnderlyingType(valueType) == null
				? typeof(Nullable<>).MakeGenericType(valueType)
				: valueType;

		static BinaryExpression IsNotNull(Expression value, Type nullableValueType)
			=> Expression.NotEqual(
				value.Type == nullableValueType ? value : Expression.Convert(value, nullableValueType),
				Expression.Constant(null, nullableValueType));

		#endregion

		// A pivot cell read through PivotCells' own members becomes the dynamic-column access Sql.Property builds. Only the
		// node that reads the cell is replaced, so every conversion the selector writes over it is kept.
		static LambdaExpression ReadCellAsColumn(LambdaExpression column)
		{
			var body        = column.Body;
			var isConverted = false;

			while (body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unary)
			{
				isConverted = true;
				body        = unary.Operand;
			}

			if (body is not MethodCallExpression { Object: { } cells } call
				|| call.Arguments[0].Find(column.Parameters[0]) != null)
				return column;

			var isGet = PivotExpander.IsCellGet(call);

			// The indexer is typed object, so only a conversion over it gives the column a type.
			if (!isGet && !(PivotExpander.IsCellIndexer(call) && isConverted))
				return column;

			var name = call.Arguments[0].EvaluateExpression<string>();
			if (name == null)
				return column;

			// The cell is read as the pivot bound it and converted to the type the read names, as in a filter.
			Expression access = Expression.MakeMemberAccess(cells, new DynamicColumnInfo(typeof(PivotCells), typeof(object), name));

			if (isGet)
				access = Expression.Convert(access, call.Type);

			return Expression.Lambda(column.Body.Replace(call, access), column.Parameters);
		}

		// The name column reports the physical column name, so a query reads the same names whether or not the
		// member was renamed by the mapping.
		static string[] GetPhysicalColumnNames(IReadOnlyList<LambdaExpression> columns, Type sourceType, MappingSchema mappingSchema)
		{
			var descriptor = mappingSchema.GetEntityDescriptor(sourceType);
			var read       = columns.Select(GetColumnName).ToArray();
			var mapped     = read.Select(r => descriptor[r.path]?.ColumnName).ToArray();

			// A path the mapping does not carry - a member of a projected object, a pivot cell - is named by its own member,
			// unless another column would read the same name: then the path tells them apart.
			var named = read.Select((r, i) => mapped[i] ?? r.memberName).ToArray();

			return named
				.Select((n, i) => mapped[i] == null && named.Where((other, j) => j != i && string.Equals(other, n, StringComparison.Ordinal)).Any() ? read[i].path : n)
				.ToArray();
		}

		static (string path, string memberName) GetColumnName(LambdaExpression column)
		{
			var body = column.Body;

			while (body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unary)
				body = unary.Operand;

			if (body is not MemberExpression member)
				throw new LinqToDBException(ErrorHelper.Pivot.Error_UnpivotColumnSelector);

			// A complex column is keyed by its full member path, as the entity descriptor keys it.
			var memberName = member.Member.Name;
			var path       = memberName;
			var receiver   = member.Expression;

			// A cast receiver - ((PivotCells)x.Cells).Get<T>(name) over an interface-typed member - keeps its path.
			while (true)
			{
				while (receiver is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } cast)
					receiver = cast.Operand;

				if (receiver is not MemberExpression parent)
					break;

				path     = parent.Member.Name + "." + path;
				receiver = parent.Expression;
			}

			return (path, memberName);
		}

		sealed class UnpivotInfo
		{
			public required Expression                      Source         { get; init; }
			public required LambdaExpression                ResultSelector { get; init; }
			public required IReadOnlyList<LambdaExpression> Columns        { get; init; }
			public required bool                            IncludeNulls   { get; init; }
			public required Type                            SourceType     { get; init; }
			public required Type                            ValueType      { get; init; }
			public required Type                            ResultType     { get; init; }

			// Written inline in a sub-query, the marker arrives as written rather than as the public method builds it:
			// a selector or the params array can be a captured value.
			public static UnpivotInfo Parse(ExpressionBuilder builder, MethodCallExpression methodCall)
			{
				var genericArgs = methodCall.Method.GetGenericArguments();

				var columns = new List<LambdaExpression> { (LambdaExpression)BuildTimeArgumentReader.ReadArgument(builder, methodCall.Arguments[3])! };
				columns.AddRange((IEnumerable<LambdaExpression>)BuildTimeArgumentReader.ReadArgument(builder, methodCall.Arguments[4])!);

				return new UnpivotInfo
				{
					Source         = methodCall.Arguments[0],
					IncludeNulls   = (UnpivotNulls)BuildTimeArgumentReader.ReadArgument(builder, methodCall.Arguments[1])! == UnpivotNulls.IncludeNulls,
					ResultSelector = (LambdaExpression)BuildTimeArgumentReader.ReadArgument(builder, methodCall.Arguments[2])!,
					Columns        = columns,
					SourceType     = genericArgs[0],
					ValueType      = genericArgs[1],
					ResultType     = genericArgs[2],
				};
			}
		}
	}
}
