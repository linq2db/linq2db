using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.SqlQuery;

namespace LinqToDB.Internal.Linq.Builder
{
	[BuildsMethodCall("SelectMany")]
	sealed class SelectManyBuilder : MethodCallBuilder
	{
		public static bool CanBuildMethod(MethodCallExpression call)
			=> call.IsQueryable;

		protected override BuildSequenceResult BuildMethodCall(ExpressionBuilder builder, MethodCallExpression methodCall, BuildInfo buildInfo)
		{
			var genericArguments = methodCall.Method.GetGenericArguments();

			var buildResult = builder.TryBuildSequence(new BuildInfo(buildInfo, methodCall.Arguments[0]));
			if (buildResult.BuildContext == null)
				return buildResult;

			var sequence = buildResult.BuildContext;

			var collectionSelector = SequenceHelper.GetArgumentLambda(methodCall, "collectionSelector") ??
			                         SequenceHelper.GetArgumentLambda(methodCall, "selector");

			var selector       = SequenceHelper.GetArgumentLambda(methodCall, "selector");
			var resultSelector = SequenceHelper.GetArgumentLambda(methodCall, "resultSelector");

			var outerJoin = collectionSelector == null
				? null
				: OuterJoinCollection.Find(builder, sequence, collectionSelector);

			if (outerJoin != null)
			{
				var source = new ContextRefExpression(typeof(IQueryable<>).MakeGenericType(genericArguments[0]), new SourceAnchorContext(sequence));
				var lifted = outerJoin.Lift(sequence.MappingSchema, source, resultSelector, genericArguments[^1]);

				if (lifted != null)
					return builder.TryBuildSequence(new BuildInfo(buildInfo, lifted));
			}

			if (collectionSelector == null)
			{
				var param            = Expression.Parameter(genericArguments[0], "source");
				collectionSelector   = Expression.Lambda(Expression.Convert(param, typeof(IEnumerable<>).MakeGenericType(genericArguments[1])), param);
			}

			sequence = new SubQueryContext(sequence);

			var expr = SequenceHelper.PrepareBody(collectionSelector, sequence).Unwrap();

			Expression     resultExpression;

			// GroupJoin handling
			expr = builder.UpdateNesting(sequence, expr);

			var collectionSelectQuery = new SelectQuery();
			var collectionInfo = new BuildInfo(sequence, expr, collectionSelectQuery)
			{
				CreateSubQuery    = true,
				SourceCardinality = SourceCardinality.Many,
			};

			using var snapshot = builder.CreateSnapshot();

			var collectionResult = builder.TryBuildJoinedSequence(collectionInfo, out var collectionOrderBy);

			if (collectionResult.BuildContext == null)
				return collectionResult;

			var keepsDefaultRow = false;

			// an operator hides the outer join, so the collection has to return the default row itself, unless it drops that row
			if (outerJoin != null
				&& collectionInfo is { IsOuterJoinRequested: true, JoinType: not (JoinType.Left or JoinType.Right or JoinType.Full) }
				&& SequenceHelper.GetDefaultIfEmptyContext(collectionResult.BuildContext) == null)
			{
				if (outerJoin.IsRightOrFull)
					return BuildSequenceResult.Error(methodCall, outerJoin.HiddenJoinError);

				var defaultRowInfo = new BuildInfo(sequence, expr, new SelectQuery())
				{
					CreateSubQuery    = true,
					SourceCardinality = SourceCardinality.Many,
					KeepsDefaultRow   = true,
				};

				var tagLines   = builder.Tag?.Lines.Count          ?? 0;
				var extensions = builder.SqlQueryExtensions?.Count ?? 0;

				var defaultRowResult = builder.TryBuildJoinedSequence(defaultRowInfo, out var defaultRowOrderBy);

				if (defaultRowResult.BuildContext == null)
					return defaultRowResult;

				// the first build has recorded the query tags and hints of the collection already
				builder.Tag?.Lines.RemoveRange(tagLines, builder.Tag.Lines.Count - tagLines);
				builder.SqlQueryExtensions?.RemoveRange(extensions, builder.SqlQueryExtensions.Count - extensions);

				keepsDefaultRow = defaultRowInfo.DefaultRowJoin is not { } defaultRowJoin
					|| !OuterJoinDefaultRow.IsDropped(builder, sequence.SelectQuery, defaultRowResult.BuildContext.SelectQuery, defaultRowJoin);

				if (keepsDefaultRow)
				{
					collectionInfo    = defaultRowInfo;
					collectionResult  = defaultRowResult;
					collectionOrderBy = defaultRowOrderBy;
				}
			}

			builder.AppendJoinedOrderBy(collectionOrderBy, joinedFirst: collectionInfo.JoinType is JoinType.Right);

			var originalCollection = collectionResult.BuildContext;

			var collection = originalCollection;

			// DefaultIfEmptyContext wil handle correctly projecting NULL objects
			//
			if (collectionInfo.JoinType is JoinType.Full or JoinType.Right)
			{
				sequence = new DefaultIfEmptyBuilder.DefaultIfEmptyContext(
					buildInfo.Parent,
					sequence,
					collection,
					defaultValue: null,
					isNullValidationDisabled: false);
			}

			var collectionDefaultIfEmptyContext = SequenceHelper.GetDefaultIfEmptyContext(collection);
			if (collectionDefaultIfEmptyContext != null)
			{
				collectionDefaultIfEmptyContext.IsNullValidationDisabled = true;
			}

			var isLeftJoin =
				collectionDefaultIfEmptyContext != null ||
				collectionInfo.JoinType         == JoinType.Left;

			var joinType = collectionInfo.JoinType;
			joinType = joinType switch
			{
				JoinType.Inner => isLeftJoin ? JoinType.OuterApply : JoinType.CrossApply,
				JoinType.Auto => isLeftJoin ? JoinType.OuterApply : JoinType.CrossApply,
				JoinType.Left => JoinType.OuterApply,
				JoinType.Full => JoinType.FullApply,
				JoinType.Right => JoinType.RightApply,
				_ => joinType,
			};

			var expanded = builder.BuildExtractExpression(collection, new ContextRefExpression(collection.ElementType, collection), BuildFlags.ForJoinedProjection);

			collection = new SubQueryContext(collection);

			if (collectionDefaultIfEmptyContext != null)
			{
				var collectionSelectContext = new SelectContext(sequence.TranslationModifier, buildInfo.Parent, builder, null, expanded, collection.SelectQuery, buildInfo.IsSubQuery);

				collection = new DefaultIfEmptyBuilder.DefaultIfEmptyContext(
					sequence,
					collectionSelectContext,
					collection,
					defaultValue: collectionDefaultIfEmptyContext.DefaultValue,
					isNullValidationDisabled: false);
			}

			if (resultSelector == null)
			{
				// a null check of the default row is right only inside the collection
				resultExpression = keepsDefaultRow ? new ContextRefExpression(collection.ElementType, collection) : expanded;
			}
			else
			{
				resultExpression = SequenceHelper.ReplaceBody(resultSelector.Body, resultSelector.Parameters[0], sequence);
				if (resultSelector.Parameters.Count > 1)
				{
					resultExpression = SequenceHelper.ReplaceBody(resultExpression, resultSelector.Parameters[1], collection);
				}
			}

			var context = new SelectContext(sequence.TranslationModifier, buildInfo.Parent, builder, resultSelector == null && !keepsDefaultRow ? collection : null, resultExpression, sequence.SelectQuery, buildInfo.IsSubQuery);
			context.SetAlias(collectionSelector.Parameters[0].Name);

			string? collectionAlias = null;

			if (resultSelector?.Parameters.Count > 1)
			{
				collectionAlias = resultSelector.Parameters[1].Name;
				collection.SetAlias(collectionAlias);
			}

			var join = new SqlFromClause.Join(joinType, collection.SelectQuery, collectionAlias, false, null);
			sequence.SelectQuery.From.Tables[0].Joins.Add(join.JoinedTable);

			var jhc = SequenceHelper.GetJoinHintContext(originalCollection);
			if (jhc != null)
			{
				join.JoinedTable.SqlQueryExtensions = jhc.Extensions;
			}

			if (buildInfo.Parent == null && !builder.IsSupportedSubquery(sequence, collection, loadedSeparately: false, out var errorMessage))
			{
				collection.Detach();
				return BuildSequenceResult.Error(methodCall, keepsDefaultRow ? outerJoin!.HiddenJoinError + " " + errorMessage : errorMessage);
			}

			snapshot.Accept();

			return BuildSequenceResult.FromContext(context);
		}
	}
}
