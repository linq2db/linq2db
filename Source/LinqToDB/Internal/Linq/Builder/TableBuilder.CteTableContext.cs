using System.Linq;
using System.Linq.Expressions;

using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.SqlQuery;

namespace LinqToDB.Internal.Linq.Builder
{
	partial class TableBuilder
	{
		static BuildSequenceResult BuildCteContext(ExpressionBuilder builder, BuildInfo buildInfo)
		{
			var methodCall = (MethodCallExpression)buildInfo.Expression;

			var cteContext  = builder.FindRegisteredCteContext(methodCall);
			var elementType = methodCall.Method.GetGenericArguments()[0];

			if (cteContext == null)
			{
				string?                  tableName = null;
				CteAnnotationsContainer? config    = null;

				var cteBody = methodCall.Arguments[0].Unwrap();

				// A context reference that is not a source of the body reads the query the CTE is used in.
				var outerReference = cteBody.Find(static e =>
					e is ContextRefExpression { BuildContext: not CteTableContext } contextRef
					&& !typeof(IQueryable).IsAssignableFrom(contextRef.Type));

				if (outerReference != null)
					throw new LinqToDBException(ErrorHelper.Error_Cte_OuterReference);

				// Two shapes reach the expression tree:
				//   AsCte(source)                           — 1 arg
				//   AsCte(source, string? name)             — 2 args, arg1 string
				//   AsCteInternal(source, CteAnnotations…)  — 2 args, arg1 container (emitted by the
				//                                             Action<ICteBuilder> overload; the container
				//                                             carries name + annotations with value-based
				//                                             equality so the query cache differentiates
				//                                             distinct configurations).
				if (methodCall.Arguments.Count > 1)
				{
					var arg1 = methodCall.Arguments[1];

					if (arg1.Type == typeof(string))
					{
						tableName = arg1.EvaluateExpression<string>();
					}
					else if (arg1.Type == typeof(CteAnnotationsContainer))
					{
						config    = arg1.EvaluateExpression<CteAnnotationsContainer>();
						tableName = config?.Name;
					}
				}

				var cteClause = new CteClause(null, elementType, true, tableName);

				if (config != null)
				{
					foreach (var ann in config.Annotations.GetAnnotations())
					{
						cteClause.Annotations.SetAnnotation(ann.Name, ann.Value);
					}
				}

				cteContext               = new CteContext(builder.GetTranslationModifier(), builder, null, cteClause, null!);
				cteContext.CteExpression = cteBody;

				builder.RegisterCteContext(cteContext, methodCall);
			}

			var cteTableContext = new CteTableContext(cteContext.TranslationModifier, builder, buildInfo.Parent, elementType, buildInfo.SelectQuery, cteContext);

			return BuildSequenceResult.FromContext(cteTableContext);
		}

		static BuildSequenceResult BuildRecursiveCteContextTable(ExpressionBuilder builder, BuildInfo buildInfo)
		{
			// Note: this path does not propagate CteClause.Annotations. MATERIALIZED / NOT MATERIALIZED
			// hints are meaningless on recursive CTEs (recursive CTEs are always materialized by the
			// engine; NOT MATERIALIZED is ignored by PostgreSQL/SQLite). The public AsCte(Action<ICteBuilder>)
			// overload only routes through BuildCteContext, so user-facing hints cannot reach this method
			// today. If a future refactor unifies the two paths, copy annotations from the builder here.

			var methodCall = ((MethodCallExpression)buildInfo.Expression);

			var cteContext  = builder.FindRegisteredCteContext(methodCall);
			var elementType = methodCall.Method.GetGenericArguments()[0];

			if (cteContext == null)
			{
				var parameters      = methodCall.Method.GetParameters();
				var isSecondVariant = parameters[1].ParameterType == typeof(string);

				var lambda    = methodCall.Arguments[isSecondVariant ? 2 : 1].UnwrapLambda();
				var tableName = builder.EvaluateExpression<string>(methodCall.Arguments[isSecondVariant ? 1 : 2]);

				var cteClause  = new CteClause(null, elementType, true, tableName);
				cteContext = new CteContext(builder.GetTranslationModifier(), builder, null, cteClause, null!);

				var cteBody = lambda.Body.Transform(e =>
				{
					if (e == lambda.Parameters[0])
					{
						var cteTableContext    = new CteTableContext(cteContext.TranslationModifier, builder, null, elementType, new SelectQuery(), cteContext);
						var cteTableContextRef = new ContextRefExpression(e.Type, cteTableContext);
						return cteTableContextRef;
					}

					return e;
				});

				cteContext.CteExpression = cteBody;
				builder.RegisterCteContext(cteContext, methodCall);
			}

			var cteTableContext = new CteTableContext(cteContext.TranslationModifier, builder, buildInfo.Parent, elementType, buildInfo.SelectQuery, cteContext);

			return BuildSequenceResult.FromContext(cteTableContext);
		}
	}
}
