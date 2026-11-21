namespace LinqToDB.Internal.Remote
{
	/// <summary>Where a <see cref="RemoteRequestBudget"/> unit was charged.</summary>
	internal enum RemoteChargeSite
	{
		ExpandedSize,
		SetOperatorEdges,
		Visit,
		BuildExpression,
		BuildPredicate,
		Evaluate,
		NullabilityColumn,
		CutEdgeArrival,
		BufferDelta,
		BufferSwap,
		InPlaceBuffer,
		EvaluatorResult,
		ConcatFold,
		LikeCopy,
		CollectionIteration,
		Count,
	}
}
