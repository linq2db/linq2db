using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB;
using LinqToDB.Expressions;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq.Builder
{
	[BuildsMethodCall("LoadWith", "ThenLoad", "LoadWithAsTable", "LoadWithInternal", "WithEagerLoadingStrategy")]
	sealed class LoadWithBuilder : MethodCallBuilder
	{
		public static bool CanBuildMethod(MethodCallExpression call)
			=> call.IsQueryable;

		static void CheckFilterFunc(Type expectedType, Type filterType, MappingSchema mappingSchema)
		{
			var propType = expectedType;

			if (mappingSchema.IsCollectionType(expectedType))
				propType = EagerLoading.GetEnumerableElementType(expectedType, mappingSchema);

			var itemType = typeof(Expression<>).IsSameOrParentOf(filterType) ?
				filterType.GetGenericArguments()[0].GetGenericArguments()[0].GetGenericArguments()[0] :
				filterType.GetGenericArguments()[0].GetGenericArguments()[0];

			if (propType != itemType)
				throw new LinqToDBException("Invalid filter function usage.");
		}

		protected override BuildSequenceResult BuildMethodCall(ExpressionBuilder builder, MethodCallExpression methodCall, BuildInfo buildInfo)
		{
			var buildResult = builder.TryBuildSequence(new BuildInfo(buildInfo, methodCall.Arguments[0]));
			if (buildResult.BuildContext == null)
				return buildResult;
			var sequence = buildResult.BuildContext;

			ILoadWithContext? table = null;

			LoadWithEntity lastLoadWith;

			if (string.Equals(methodCall.Method.Name, "LoadWithInternal", StringComparison.Ordinal))
			{
				table = SequenceHelper.GetTableOrCteContext(sequence);

				var loadWith = methodCall.Arguments[1].EvaluateExpression<LoadWithEntity>();

				if (table == null)
				{
					if (loadWith?.MembersToLoad?.Count > 0)
						return BuildSequenceResult.Error(methodCall);

					return buildResult;
				}

				table.LoadWithRoot = loadWith!;
				lastLoadWith       = loadWith!;
			}
			else
			{
				var selector = methodCall.Arguments[1].UnwrapLambda();

				// reset LoadWith sequence
				if (methodCall is { IsQueryable: true, Method.Name: "LoadWith" })
				{
					while (sequence is LoadWithContext lw)
						sequence = lw.Context;
				}
				else
				{
					if (sequence is LoadWithContext lw)
						table = lw.RegisterContext as ILoadWithContext;
				}

				// ThenLoad's parameter is the previously loaded entity, which belongs to no context (#6207).
				var path = string.Equals(methodCall.Method.Name, "ThenLoad", StringComparison.Ordinal)
					? selector.Body
					: SequenceHelper.PrepareBody(selector, sequence);

				var extractResult = ExtractAssociations(builder, table, path, null);

				if (extractResult == null)
					throw new LinqToDBException($"Unable to retrieve properties path for LoadWith/ThenLoad. Path: '{selector}'");

				var associations = extractResult.Value.info.Length <= 1
					? extractResult.Value.info
					: extractResult.Value.info
						.AsEnumerable()
						.Reverse()
						.ToArray();

				if (associations.Length == 0)
					throw new LinqToDBException($"Unable to retrieve properties path for LoadWith/ThenLoad. Path: '{path}'");

				table = extractResult.Value.context ?? throw new LinqToDBException("Unable to find table for LoadWith association.");

				var tableLoadWith = table.LoadWithRoot ??= new();

				if (string.Equals(methodCall.Method.Name, "ThenLoad", StringComparison.Ordinal))
				{
					var prevSequence = (LoadWithContext)sequence;

					lastLoadWith = prevSequence.LastLoadWithInfo ?? throw new InvalidOperationException();

					// append to the last member chain

					lastLoadWith = MergeLoadWith(lastLoadWith, associations);

					if (methodCall.Arguments.Count == 3)
					{
						var lastElement = associations[^1];
						lastElement.FilterFunc = (Expression?)methodCall.Arguments[2];
						if (lastElement.MemberInfo != null)
							CheckFilterFunc(lastElement.MemberInfo.GetMemberType(), lastElement.FilterFunc!.Type, sequence.MappingSchema);
					}
				}
				else if (methodCall.Method.Name is "LoadWith" or "LoadWithAsTable")
				{
					lastLoadWith = tableLoadWith ?? throw new InvalidOperationException();

					if (methodCall.Arguments.Count == 3)
					{
						var lastElement = associations[^1];
						lastElement.FilterFunc = (Expression?)methodCall.Arguments[2];
						if (lastElement.MemberInfo != null)
							CheckFilterFunc(lastElement.MemberInfo.GetMemberType(), lastElement.FilterFunc!.Type, sequence.MappingSchema);
					}

					lastLoadWith = MergeLoadWith(lastLoadWith, associations);
				}
				else
					throw new InvalidOperationException();
			}

			var loadWithSequence = sequence as LoadWithContext ?? new LoadWithContext(sequence, table);
			loadWithSequence.LastLoadWithInfo = lastLoadWith;

			return BuildSequenceResult.FromContext(loadWithSequence);
		}

		static (ILoadWithContext? context, LoadWithMember[] info)? ExtractAssociations(ExpressionBuilder builder, ILoadWithContext? parentContext, Expression expression, Expression? stopExpression)
		{
			var currentExpression = expression;

			while (currentExpression.NodeType == ExpressionType.Call)
			{
				var mc = (MethodCallExpression)currentExpression;
				if (mc.IsQueryable)
					currentExpression = mc.Arguments[0];
				else
					break;
			}

			LambdaExpression? filterExpression = null;
			if (currentExpression != expression)
			{
				var parameter  = Expression.Parameter(currentExpression.Type, "e");

				var body   = expression.Replace(currentExpression, parameter);
				var lambda = Expression.Lambda(body, parameter);

				filterExpression = lambda;
			}

			var (context, members) = GetAssociations(builder, parentContext, currentExpression, stopExpression);
			if (context == null)
				return default;

			var loadWithInfos = members
				.Select((m, i) => new LoadWithMember(m) { FilterExpression = i == 0 ? filterExpression : null })
				.ToArray();

			return (context, loadWithInfos);
		}

		// A DISTINCT stops the traversal at its own row, so a member of that row comes back unchanged. Where the DISTINCT
		// list is still to be built from the projection that reads it (an emulated EXCEPT or INTERSECT), the member is
		// looked up in the row the DISTINCT reads, and the load becomes part of that list. A Distinct() call has built its
		// list when it was called, so a load over a member of its row would have to add to the list afterwards: its
		// context is not stepped through, and the member is refused as not an association. A load over the row itself is
		// the Distinct() context's own, loaded for the distinct rows.
		// The two are told apart by what the traversal reaches: a Distinct() call always sits under its DistinctContext,
		// so a DISTINCT subquery reached directly is one whose list is still to be built.
		static Expression TraverseToRowSource(ExpressionBuilder builder, Expression expression)
		{
			var projected = builder.BuildTraverseExpression(expression);

			while (ExpressionEqualityComparer.Instance.Equals(projected, expression))
			{
				var root = expression;

				while (root is MemberExpression { Expression: { } inner })
				{
					root = inner;
				}

				if (root is not ContextRefExpression { BuildContext: SubQueryContext { IsDistinctBoundary: true } distinct })
				{
					break;
				}

				expression = SequenceHelper.CorrectExpression(expression, distinct, distinct.SubQuery);
				projected  = builder.BuildTraverseExpression(expression);
			}

			return projected;
		}

		static (ILoadWithContext? context, List<MemberInfo> members) GetAssociations(ExpressionBuilder builder, ILoadWithContext? parentContext, Expression expression, Expression? stopExpression)
		{
			ILoadWithContext? context    = parentContext;
			MemberInfo?       lastMember = null;

			var members = new List<MemberInfo>();
			var stop    = false;

			for (;;)
			{
				if (stopExpression == expression || stop)
				{
					break;
				}

				switch (expression.NodeType)
				{
					case ExpressionType.Parameter :
					{
						if (lastMember == null)
							goto default;
						stop = true;
						break;
					}

					case ExpressionType.Call      :
					{
						var cexpr = (MethodCallExpression)expression;

						if (cexpr.Method.IsSqlPropertyMethod)
						{
							var memberInfo   = MemberHelper.GetMemberInfo(cexpr);
							var memberAccess = Expression.MakeMemberAccess(cexpr.Arguments[0], memberInfo);
							expression = memberAccess;

							continue;
						}

						if (lastMember == null)
							goto default;

						var expr  = cexpr.Object;

						if (expr == null)
						{
							if (cexpr.Arguments.Count == 0)
								goto default;

							expr = cexpr.Arguments[0];
						}

						if (expr.NodeType != ExpressionType.MemberAccess)
							goto default;

						var member = ((MemberExpression)expr).Member;
						var mtype  = member.GetMemberType();

						if (lastMember.ReflectedType != mtype.GetItemType())
							goto default;

						expression = expr;

						break;
					}

					case ExpressionType.MemberAccess :
					{
						expression = builder.BuildTraverseExpression(expression).UnwrapConvert();

						if (expression.NodeType != ExpressionType.MemberAccess)
							break;

						var mexpr         = (MemberExpression)expression;
						lastMember        = mexpr.Member;
						var isAssociation = builder.IsAssociation(expression, out var associationMember);

						if (!isAssociation)
						{
							var projected = TraverseToRowSource(builder, expression);
							if (ExpressionEqualityComparer.Instance.Equals(projected, expression))
								throw new LinqToDBException($"Member '{expression}' is not an association.");
							expression = projected;
							break;
						}

						// store the realized member: an interface member doesn't match the mapped association member
						members.Add(associationMember!);

						expression = mexpr.Expression!;

						break;
					}

					case ExpressionType.ArrayIndex   :
					{
						expression = ((BinaryExpression)expression).Left;
						break;
					}

					case ExpressionType.Extension    :
					{
						if (expression is ContextRefExpression contextRef)
						{
							var newExpression = builder.BuildLoadWithExpression(expression);
							if (!ReferenceEquals(newExpression, expression))
							{
								expression = newExpression;
							}
							else
							{
								stop    = true;
								context = contextRef.BuildContext as ILoadWithContext;
							}

							break;
						}

						goto default;
					}

					case ExpressionType.Convert       :
					case ExpressionType.ConvertChecked:
					{
						expression = ((UnaryExpression)expression).Operand;
						break;
					}

					default :
					{
						throw new LinqToDBException($"Expression '{expression}' is not an association.");
					}
				}
			}

			return (context ?? parentContext, members);
		}

		static LoadWithEntity MergeLoadWith(LoadWithEntity loadWith, LoadWithMember[] defined)
		{
			var current = loadWith;

			for (var index = 0; index < defined.Length; index++)
			{
				var member = defined[index];
				current.MembersToLoad ??= new List<LoadWithMember>();

				var found = current.MembersToLoad.Find(m => m.MemberInfo.EqualsTo(member.MemberInfo));
				if (found == null)
				{
					current.MembersToLoad.Add(member);
				}
				else
				{
					// Only first member's filter expression and function are used.
					if (found.FilterExpression == null && found.FilterFunc == null)
					{
						found.FilterExpression = member.FilterExpression;
						found.FilterFunc       = member.FilterFunc;
					}

					member = found;
				}

				member.Entity        ??= new LoadWithEntity();
				member.Entity.Parent =   current;
				member.ShouldLoad    =   true;

				current = member.Entity!;
			}

			return current;
		}

		internal sealed class LoadWithContext : PassThroughContext
		{
			public IBuildContext   RegisterContext  { get; }
			public LoadWithEntity? LastLoadWithInfo { get; set; }

			public LoadWithContext(IBuildContext context, IBuildContext registerContext) : base(context)
			{
				RegisterContext = registerContext;
			}

			public override Expression MakeExpression(Expression path, ProjectFlags flags)
			{
				if (SequenceHelper.IsSameContext(path, this))
				{
					if (flags.IsRoot())
						return path;

					if (flags.IsAssociationRoot())
						return new ContextRefExpression(path.Type, RegisterContext);
				}

				return base.MakeExpression(path, flags);
			}

			public override IBuildContext Clone(CloningContext context)
			{
				return new LoadWithContext(context.CloneContext(Context), context.CloneContext(RegisterContext));
			}

			public override IBuildContext? GetContext(Expression expression, BuildInfo buildInfo)
			{
				return RegisterContext.GetContext(expression, buildInfo);
			}
		}
	}
}
