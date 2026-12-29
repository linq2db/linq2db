using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq.Builder
{
	[BuildsMethodCall("Contains")]
	[BuildsMethodCall("ContainsAsync", CanBuildName = nameof(CanBuildAsyncMethod))]
	sealed class ContainsBuilder : MethodCallBuilder
	{
		public static bool CanBuildMethod(MethodCallExpression call, ExpressionBuilder builder)
		{
			return call is { IsQueryable: true, Arguments: [var a0, _] }
				// Contains over constant works through ConvertPredicate
				&& !builder.CanBeEvaluatedOnClient(a0)
				// An inline array, bare or wrapped, is an IN list or a client calculation, as the span overload C# 14 binds on .NET 8+ is:
				// as a VALUES table its items would escape the missed-row default and Access could not select them.
				&& ExpressionBuildVisitor.UnwrapInlineArray(a0)?.NodeType != ExpressionType.NewArrayInit;
		}

		public static bool CanBuildAsyncMethod(MethodCallExpression call, ExpressionBuilder builder)
		{
			return call is { IsAsyncExtension: true, Arguments: [var a0, _, _] }
				// Contains over constant works through ConvertPredicate
				&& !builder.CanBeEvaluatedOnClient(a0);
		}

		protected override BuildSequenceResult BuildMethodCall(ExpressionBuilder builder, MethodCallExpression methodCall, BuildInfo buildInfo)
		{
			var innerQuery = new SelectQuery();

			var buildResult = builder.TryBuildSequence(new BuildInfo(buildInfo, methodCall.Arguments[0], innerQuery)  { IgnoreOrderBy = true } );
			if (buildResult.BuildContext == null)
				return buildResult;

			var sequence = new SubQueryContext(buildResult.BuildContext);

			var containsContext = new ContainsContext(builder.GetTranslationModifier(), buildInfo.Parent, methodCall, buildInfo.SelectQuery, sequence);
			var placeholder     = containsContext.TryCreatePlaceholder();
			if (placeholder == null)
				return BuildSequenceResult.Error(methodCall, ErrorHelper.Error_Correlated_Subqueries);

			return BuildSequenceResult.FromContext(containsContext);
		}

		sealed class ContainsContext : BuildContextBase
		{
			public override Expression    Expression    { get; }
			public override MappingSchema MappingSchema => InnerSequence.MappingSchema;

			SelectQuery   OuterQuery    { get; }
			IBuildContext InnerSequence { get; }

			readonly MethodCallExpression _methodCall;

			public ContainsContext(TranslationModifier translationModifier, IBuildContext? parent, MethodCallExpression methodCall, SelectQuery outerQuery, IBuildContext innerSequence)
				: base(translationModifier, innerSequence.Builder, typeof(bool), outerQuery)
			{
				Parent            = parent;
				OuterQuery        = outerQuery;
				Expression        = methodCall;
				_methodCall       = methodCall;
				InnerSequence     = innerSequence;
			}

			public override IBuildContext? GetContext(Expression expression, BuildInfo buildInfo)
			{
				return this;
			}

			public override SqlStatement GetResultStatement()
			{
				return new SqlSelectStatement(OuterQuery);
			}

			static IEnumerable<Expression> EnumerateAssignments(Expression currentPath, Expression expr)
			{
				if (expr is SqlGenericConstructorExpression generic)
				{
					foreach (var assignment in generic.Assignments)
					{
						var memberInfo = currentPath.Type.GetMemberEx(assignment.MemberInfo);
						if (memberInfo == null)
							continue;

						var newPath = Expression.MakeMemberAccess(currentPath, memberInfo);

						if (assignment.Expression is SqlPlaceholderExpression)
						{
							yield return newPath;
						}

						if (assignment.Expression is SqlGenericConstructorExpression subGeneric)
						{
							foreach (var sub in EnumerateAssignments(newPath, subGeneric))
								yield return sub;
						}
					}
				}
			}

			SqlPlaceholderExpression? _cachedPlaceholder;
			Expression?               _testExpression;
			SqlPlaceholderExpression? _testPlaceholder;

			public override Expression MakeExpression(Expression path, ProjectFlags flags)
			{
				var placeholder = TryCreatePlaceholder();
				if (placeholder == null)
					return path;

				// The membership is built with the sequence; a projection that calculates with it reads the tested value as the
				// reader reads it.
				if (_testExpression != null && _testPlaceholder != null)
				{
					var tested = Builder.ReadAsTheReaderReads(_testExpression, _testPlaceholder);

					if (!ReferenceEquals(tested, _testPlaceholder))
					{
						var predicate = new SqlPredicate.InSubQuery(tested.Sql, false, InnerSequence.SelectQuery, false);

						return ExpressionBuilder.CreatePlaceholder(placeholder.SelectQuery, new SqlSearchCondition(false, canBeUnknown: null, predicate), _methodCall, convertType: typeof(bool));
					}
				}

				return placeholder;
			}

			public override IBuildContext Clone(CloningContext context)
			{
				var result = new ContainsContext(TranslationModifier, null, _methodCall, context.CloneElement(OuterQuery), context.CloneContext(InnerSequence));
				if (_cachedPlaceholder != null)
					result._cachedPlaceholder = context.CloneExpression(_cachedPlaceholder);
				if (_testPlaceholder != null)
				{
					result._testExpression  = _testExpression;
					result._testPlaceholder = context.CloneExpression(_testPlaceholder);
				}

				return result;
			}

			public SqlPlaceholderExpression? TryCreatePlaceholder()
			{
				if (_cachedPlaceholder != null)
					return _cachedPlaceholder;

				_cachedPlaceholder = CreatePlaceholder();

				return _cachedPlaceholder;
			}

			public SqlPlaceholderExpression? CreatePlaceholder()
			{
				var args     = _methodCall.Method.GetGenericArguments();
				var param    = Expression.Parameter(args[0], "param");
				var expr     = _methodCall.Arguments[1];

				var placeholderContext = Parent ?? InnerSequence;

				var contextRef   = new ContextRefExpression(args[0], InnerSequence);
				var sequenceExpr = Builder.BuildSqlExpression(InnerSequence, contextRef, BuildPurpose.Sql, BuildFlags.ForKeys);

				var sequencePlaceholders = ExpressionBuilder.CollectPlaceholders(sequenceExpr, false);
				if (sequencePlaceholders.Count == 0)
				{
					//TODO: better error handling
					return null;
				}

				// The value is going to be compared against what the sequence projects, so it has to arrive on that
				// column's terms: a duration held in seconds is a different number from the same duration held in
				// ticks, and a converted column is a different number again. Built without the descriptor, the value
				// keeps its own type all the way to the provider - a TimeSpan handed to a driver that expects the
				// stored form.
				//
				// Only a sequence that projects one value can say what those terms are, and the shape says that, not
				// the count: an object with a single column also yields one placeholder, but the value searched for
				// is then the object rather than the column, and the column's terms are not its to take. Those are
				// taken apart member by member further down.
				Expression testExpr;

				using (sequenceExpr is SqlPlaceholderExpression scalarProjection
					? Builder.UsingColumnDescriptorBeside(QueryHelper.GetColumnDescriptorForComparedValue(scalarProjection.Sql), scalarProjection.Sql)
					: Builder.UsingColumnDescriptor(null))
					testExpr = Builder.BuildSqlExpression(placeholderContext, expr, BuildPurpose.Sql, BuildFlags.ForKeys);

				var testPlaceholders = ExpressionBuilder.CollectPlaceholders(testExpr, false);

				var placeholderQuery = OuterQuery;

				if (Parent != null)
					placeholderQuery = Parent.SelectQuery;

				var useExists = testPlaceholders.Count != 1;

				if (useExists && testPlaceholders.Count == 0)
				{
					var availableComparisons = EnumerateAssignments(expr, sequenceExpr).Take(2).ToList();
					if (availableComparisons is [var newPath])
					{
						testExpr  = Builder.BuildSqlExpression(placeholderContext, newPath, BuildPurpose.Sql, BuildFlags.ForKeys);
						if (testExpr is SqlPlaceholderExpression placeholder)
						{
							testPlaceholders.Add(placeholder);
							useExists = false;
						}
					}
				}

				ISqlPredicate predicate;

				if (useExists)
				{
					if (Builder.DataContext.SqlProviderFlags.SupportedCorrelatedSubqueriesLevel == 0)
					{
						return null;
					}

					var condition = Expression.Lambda(ExpressionBuilder.Equal(MappingSchema, param, expr), param);
					var sequence = Builder.BuildWhere(InnerSequence, condition: condition, enforceHaving: false, out var error);

					if (sequence == null)
						return null;

					predicate = new SqlPredicate.Exists(false, sequence.SelectQuery);
				}
				else
				{
					var columns = Builder.ToColumns(InnerSequence, sequenceExpr);

					var testPlaceholder = testPlaceholders[0];

					// A registered enum's column searched among E's ordinals, s.Select(r => (E)r.Id).Contains((E)p.G), or the reverse.
					if (sequenceExpr is SqlPlaceholderExpression searched
						&& (Builder.ComparesRegisteredEnumWithOrdinal(testPlaceholder, searched, expr.Type, args[0])
							|| Builder.ComparesRegisteredEnumWithOrdinal(searched, testPlaceholder, args[0], expr.Type)))
					{
						return null;
					}

					testPlaceholder = Builder.UpdateNesting(placeholderContext, testPlaceholder);

					_testExpression  = expr;
					_testPlaceholder = testPlaceholder;

					var inExpr = testPlaceholder.Sql;

					predicate = new SqlPredicate.InSubQuery(inExpr, false, InnerSequence.SelectQuery, false);
				}

				var subQuerySql = new SqlSearchCondition(false, canBeUnknown: null, predicate);

				return ExpressionBuilder.CreatePlaceholder(placeholderQuery, subQuerySql, _methodCall, convertType: typeof(bool));
			}

			public override void SetRunQuery<T>(Query<T> query, Expression expr)
			{
				var mapper = Builder.BuildMapper<object>(SelectQuery, expr);
				QueryRunner.SetRunQuery(query, mapper);
			}

			public override bool IsSingleElement => true;
		}
	}
}
