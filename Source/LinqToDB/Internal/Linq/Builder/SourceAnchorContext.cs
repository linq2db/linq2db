using System;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB.Internal.Expressions;

namespace LinqToDB.Internal.Linq.Builder
{
	/// <summary>
	/// Anchors an already-built sequence that a rewrite passes back to <c>TryBuildSequence</c>. Re-entering
	/// <c>TryBuildSequence</c> with a bare <see cref="ContextRefExpression"/> resolves it through
	/// <see cref="ProjectFlags.Subquery"/> first (<see cref="ProjectFlags.AggregationRoot"/> below an aggregate), and
	/// <see cref="SubQueryContext.MakeExpression"/> answers that with a reference to its own inner context — repeatedly, until
	/// the reference names the innermost table context. Everything the peeled wrappers carried is then lost (a preceding
	/// <c>Where</c> above all), and the placeholders captured against them are left dangling, which surfaces as
	/// "Table not found for '...'" at SQL-build time.
	/// <para>
	/// The descend must not be suppressed in <see cref="SubQueryContext"/> itself: it is what decides which
	/// query an aggregate is attached to, and short-circuiting it moves a grouping aggregate into a
	/// correlated subquery while its arguments stay bound to the outer grouped query — invalid SQL for
	/// ordered-set aggregates (<c>PERCENTILE_DISC ... WITHIN GROUP (ORDER BY &lt;non-grouped column&gt;)</c>).
	/// Hence the anchor is applied only where a reference to an already-built sequence is handed back, rather than globally,
	/// and stops only that reference. A reference to the element has to reach the inner context: for a grouping it is what
	/// attaches an aggregate to the grouped query and reads the rows of the group.
	/// </para>
	/// </summary>
	sealed class SourceAnchorContext : PassThroughContext
	{
		public SourceAnchorContext(IBuildContext context) : base(context)
		{
		}

		public override Expression MakeExpression(Expression path, ProjectFlags flags)
		{
			if ((flags.IsSubquery() || flags.IsAggregationRoot()) && SequenceHelper.IsSameContext(path, this) && IsSequence(path.Type))
				return path;

			return base.MakeExpression(path, flags);
		}

		bool IsSequence(Type type)
			=> type.IsGenericType
				&& type.GetGenericTypeDefinition() == typeof(IQueryable<>)
				&& type.GetGenericArguments()[0].IsAssignableFrom(ElementType);

		public override IBuildContext Clone(CloningContext context)
		{
			return new SourceAnchorContext(context.CloneContext(Context));
		}
	}
}
