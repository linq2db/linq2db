using System.Linq.Expressions;

using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;

using static LinqToDB.Internal.Reflection.Methods.LinqToDB.Merge;

namespace LinqToDB.Internal.Linq.Builder
{
	internal partial class MergeBuilder
	{
		[BuildsMethodCall(nameof(LinqExtensions.KeepIdentity))]
		internal sealed class KeepIdentity : MethodCallBuilder
		{
			public static bool CanBuildMethod(MethodCallExpression call)
				=> call.IsSameGenericMethod(KeepIdentityMethodInfo);

			protected override BuildSequenceResult BuildMethodCall(ExpressionBuilder builder, MethodCallExpression methodCall, BuildInfo buildInfo)
			{
				var mergeContext = (MergeContext)builder.BuildSequence(new BuildInfo(buildInfo, methodCall.Arguments[0]));

				// insert operations without a setter pick their columns when they are built,
				// so the flag must be known before the first operation
				if (mergeContext.Merge.Operations.Count > 0)
					throw new LinqToDBException(ErrorHelper.Error_Merge_KeepIdentity_AfterOperations);

				mergeContext.Merge.KeepIdentity = true;

				return BuildSequenceResult.FromContext(mergeContext);
			}
		}
	}
}
