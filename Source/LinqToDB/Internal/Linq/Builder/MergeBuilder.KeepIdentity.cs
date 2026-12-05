using System.Linq.Expressions;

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

				// called before On, so the flag is set before insert operations without a setter pick their columns
				mergeContext.Merge.KeepIdentity = true;

				return BuildSequenceResult.FromContext(mergeContext);
			}
		}
	}
}
