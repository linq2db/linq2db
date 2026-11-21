using System;
using System.Collections.Generic;
using System.Globalization;

using LinqToDB.Internal.Common;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Remote;

namespace LinqToDB.Internal.Remote
{
	/// <summary>
	/// Bounds a deserialized remote request before the server walks it: its depth, so that no recursion over it can exhaust
	/// the stack, and its expanded size (a child shared by many parents counts once per parent), charged to the request's
	/// <see cref="RemoteRequestBudget"/>. Linear in the objects and references the request sends.
	/// </summary>
	internal static class RequestShapeCheck
	{
		/// <summary>One object of the request, in parse order, with the range of object references it read.</summary>
		internal readonly record struct ParsedObject(int WireIndex, object Element, int TargetStart, int TargetCount, long ValueTextLength);

		/// <summary>Characters of value text that cost one unit, each time the server copies or renders a value.</summary>
		internal const int CharactersPerUnit = 64;

		public static void Run(
			List<ParsedObject>   objects,
			List<int>            targets,
			object               root,
			int                  maxDepth,
			RemoteRequestBudget? budget,
			RemoteQueryPolicy?   policy)
		{
			if (maxDepth <= 0 && budget == null)
				return;

			var count      = objects.Count;
			var nodeOfWire = new Dictionary<int, int>(count);
			var nodeOf     = new Dictionary<object, int>(count, Utils.ObjectReferenceEqualityComparer<object>.Default);

			for (var i = 0; i < count; i++)
			{
				nodeOfWire[objects[i].WireIndex] = i;
				nodeOf.TryAdd(objects[i].Element, i);
			}

			// every referenced object was parsed before the object that references it, so these edges point backward
			var readEdges = new int[targets.Count];

			for (var i = 0; i < readEdges.Length; i++)
				readEdges[i] = nodeOfWire[targets[i]];

			if (budget != null)
				ChargeExpandedSize(objects, readEdges, nodeOf, root, budget);

			if (maxDepth > 0)
				CheckDepth(objects, readEdges, nodeOf, maxDepth, budget, policy);
		}

		static long Weight(in ParsedObject parsed)
		{
			// a bound parameter is converted once and copied by the driver; a value the server renders or copies pays its length
			if (parsed.ValueTextLength == 0 || parsed.Element is SqlParameter { IsQueryParameter: true })
				return 1;

			return 1 + (parsed.ValueTextLength + CharactersPerUnit - 1) / CharactersPerUnit;
		}

		static void ChargeExpandedSize(List<ParsedObject> objects, int[] readEdges, Dictionary<object, int> nodeOf, object root, RemoteRequestBudget budget)
		{
			var cap   = budget.Limit + 1;
			var sizes = new long[objects.Count];

			// parse order is a topological order of the read edges, so one pass needs no memo
			for (var i = 0; i < objects.Count; i++)
			{
				var parsed = objects[i];
				var size   = Weight(parsed);

				for (var e = parsed.TargetStart; e < parsed.TargetStart + parsed.TargetCount && size < cap; e++)
					size = Math.Min(cap, size + sizes[readEdges[e]]);

				sizes[i] = size;
			}

			var expandedSizes = new Dictionary<object, long>(objects.Count, Utils.ObjectReferenceEqualityComparer<object>.Default);

			for (var i = 0; i < objects.Count; i++)
				expandedSizes.TryAdd(objects[i].Element, sizes[i]);

			budget.ExpandedSizes = expandedSizes;

			if (nodeOf.TryGetValue(root, out var rootNode))
				budget.Charge(RemoteChargeSite.ExpandedSize, sizes[rootNode]);
		}

		static void CheckDepth(List<ParsedObject> objects, int[] readEdges, Dictionary<object, int> nodeOf, int maxDepth, RemoteRequestBudget? budget, RemoteQueryPolicy? policy)
		{
			var count = objects.Count;
			var cap   = (long)maxDepth + 1;

			// adjacency: the read edges, then the four links that can close a cycle
			var extra = new List<(int From, int To)>();

			Dictionary<SelectQuery, Dictionary<SqlColumn, int>>? columnIndexes = null;

			for (var i = 0; i < count; i++)
			{
				switch (objects[i].Element)
				{
					case SqlCteField { Column: { } column } when nodeOf.TryGetValue(column, out var to):
						extra.Add((i, to));
						break;
					case SqlCteTableField { CteField: { } cteField } when nodeOf.TryGetValue(cteField, out var to):
						extra.Add((i, to));
						break;
					case SqlCteTable { Cte: { } cte } when nodeOf.TryGetValue(cte, out var to):
						extra.Add((i, to));
						break;
					case SqlColumn { Parent: { HasSetOperators: true } parent } column:
					{
						columnIndexes ??= new(Utils.ObjectReferenceEqualityComparer<SelectQuery>.Default);

						if (!columnIndexes.TryGetValue(parent, out var indexes))
						{
							indexes = new Dictionary<SqlColumn, int>(Utils.ObjectReferenceEqualityComparer<SqlColumn>.Default);

							var columns = parent.Select.Columns;

							budget?.Charge(RemoteChargeSite.SetOperatorEdges, columns.Count);

							// the first index of a column listed twice, as the walks' IndexOf finds it
							for (var c = 0; c < columns.Count; c++)
								indexes.TryAdd(columns[c], c);

							columnIndexes.Add(parent, indexes);
						}

						if (!indexes.TryGetValue(column, out var index))
							break;

						foreach (var setOperator in parent.SetOperators)
						{
							// one unit per pair examined, edge or not: a query the statement never reads can parent many columns
							budget?.Charge(RemoteChargeSite.SetOperatorEdges, 1);

							var branchColumns = setOperator.SelectQuery.Select.Columns;

							if (index < branchColumns.Count && nodeOf.TryGetValue(branchColumns[index], out var to))
								extra.Add((i, to));
						}

						break;
					}
				}
			}

			// compressed adjacency
			var extraCounts = new int[count];

			foreach (var (from, _) in extra)
				extraCounts[from]++;

			var offsets = new int[count + 1];

			for (var i = 0; i < count; i++)
				offsets[i + 1] = offsets[i] + objects[i].TargetCount + extraCounts[i];

			var edges = new int[offsets[count]];
			var fill  = new int[count];

			for (var i = 0; i < count; i++)
			{
				var parsed = objects[i];

				for (var e = 0; e < parsed.TargetCount; e++)
					edges[offsets[i] + fill[i]++] = readEdges[parsed.TargetStart + e];
			}

			foreach (var (from, to) in extra)
				edges[offsets[from] + fill[from]++] = to;

			var weights = FoldedWeights(objects, nodeOf, cap);

			var depth = LongestWeightedPath(count, offsets, edges, weights, cap);

			if (depth > maxDepth)
				Reject(maxDepth, policy);
		}

		// a COALESCE (with directly nested coalesces flattened), CASE or ORDER BY counts its items as depth: providers render
		// some of them nested, as deep as the list is long
		static long[] FoldedWeights(List<ParsedObject> objects, Dictionary<object, int> nodeOf, long cap)
		{
			var weights   = new long[objects.Count];
			var coalesces = new Dictionary<SqlCoalesceExpression, long>(Utils.ObjectReferenceEqualityComparer<SqlCoalesceExpression>.Default);

			for (var i = 0; i < objects.Count; i++)
			{
				weights[i] = objects[i].Element switch
				{
					SqlCoalesceExpression coalesce => FlattenedCount(coalesce, coalesces, cap),
					SqlCaseExpression     caseExpr => Math.Max(1, Math.Min(cap, caseExpr.Cases.Count)),
					SqlOrderByClause      orderBy  => Math.Max(1, Math.Min(cap, orderBy.Items.Count)),
					_                              => 1,
				};
			}

			return weights;
		}

		static long FlattenedCount(SqlCoalesceExpression coalesce, Dictionary<SqlCoalesceExpression, long> memo, long cap)
		{
			if (memo.TryGetValue(coalesce, out var known))
				return known;

			long total = 0;

			foreach (var operand in coalesce.Expressions)
			{
				// operands are read before the coalesce that holds them, so their counts are already memoized
				total += QueryHelper.UnwrapNullablity(operand) is SqlCoalesceExpression nested
					? (memo.TryGetValue(nested, out var nestedCount) ? nestedCount : 1)
					: 1;

				if (total >= cap)
				{
					total = cap;
					break;
				}
			}

			memo[coalesce] = total;

			return total;
		}

		// Tarjan's strongly connected components, iterative; a component weighs the sum of its members, an upper bound on any
		// simple path inside it, and the depth is the longest weighted path over the condensation, which is acyclic
		static long LongestWeightedPath(int count, int[] offsets, int[] edges, long[] weights, long cap)
		{
			var index     = new int[count];
			var lowLink   = new int[count];
			var onStack   = new bool[count];
			var component = new int[count];

			for (var i = 0; i < count; i++)
				index[i] = -1;

			var stack     = new Stack<int>();
			var callStack = new Stack<(int Node, int NextEdge)>();
			var next      = 0;

			var componentDepths = new List<long>();

			for (var start = 0; start < count; start++)
			{
				if (index[start] != -1)
					continue;

				callStack.Push((start, offsets[start]));
				index[start] = lowLink[start] = next++;
				stack.Push(start);
				onStack[start] = true;

				while (callStack.Count > 0)
				{
					var (node, edge) = callStack.Pop();

					if (edge < offsets[node + 1])
					{
						callStack.Push((node, edge + 1));

						var target = edges[edge];

						if (index[target] == -1)
						{
							index[target] = lowLink[target] = next++;
							stack.Push(target);
							onStack[target] = true;
							callStack.Push((target, offsets[target]));
						}
						else if (onStack[target])
						{
							lowLink[node] = Math.Min(lowLink[node], index[target]);
						}

						continue;
					}

					if (callStack.Count > 0)
					{
						var parent = callStack.Peek().Node;
						lowLink[parent] = Math.Min(lowLink[parent], lowLink[node]);
					}

					if (lowLink[node] != index[node])
						continue;

					// a component is complete after every component it reaches, so their depths are known
					var componentId = componentDepths.Count;
					var weight      = 0L;
					var below       = 0L;
					var members     = new List<int>();

					int member;

					do
					{
						member            = stack.Pop();
						onStack[member]   = false;
						component[member] = componentId;
						members.Add(member);
						weight = Math.Min(cap, weight + weights[member]);
					}
					while (member != node);

					foreach (var m in members)
					{
						for (var e = offsets[m]; e < offsets[m + 1]; e++)
						{
							var target = edges[e];

							// every component this one reaches is complete, so its depth is known
							if (component[target] != componentId)
								below = Math.Max(below, componentDepths[component[target]]);
						}
					}

					var depth = Math.Min(cap, weight + below);

					componentDepths.Add(depth);

					// the first excess is enough to reject
					if (depth >= cap)
						return depth;
				}
			}

			var max = 0L;

			foreach (var depth in componentDepths)
				max = Math.Max(max, depth);

			return max;
		}

		static void Reject(int maxDepth, RemoteQueryPolicy? policy)
		{
			var what = string.Create(CultureInfo.InvariantCulture, $"deeper than {maxDepth} levels");

			if (policy == null)
				throw new LinqToDBException(string.Create(CultureInfo.InvariantCulture, $"Remote request rejected: it is nested {what}. Raise LinqService.MaxQueryDepth if such requests are legitimate."));

			policy.RejectTooComplex(what, nameof(LinqService.MaxQueryDepth), "The request is nested too deeply. Simplify the query, or raise LinqService.MaxQueryDepth on the server.");
			policy.ThrowIfRejected();
		}
	}
}
