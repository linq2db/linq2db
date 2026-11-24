using System;
using System.Collections.Generic;

using LinqToDB.Internal.Common;
using LinqToDB.Internal.Remote;

namespace LinqToDB.Internal.SqlQuery
{
	/// <summary>
	/// One call of a type walk over the query graph (the column descriptor, the suggested type, the database type).
	/// <para>
	/// The walk cuts a cycle at an element already on its path, as it always did. An element that walked more than one
	/// child keeps its answer, so a subexpression shared by several parents is walked once instead of once per path;
	/// an answer whose walk met a cut depended on the path that reached it and is not kept, so it is computed again as
	/// before. Crossing a link that can close a cycle charges the target's expanded size to the remote request's budget,
	/// which bounds the paths a cycle can still multiply.
	/// </para>
	/// </summary>
	sealed class TypeWalk<TResult>
	{
		readonly RemoteRequestBudget? _budget = RemoteRequestBudget.Current;

		HashSet<IQueryElement>?              _onPath;
		Dictionary<IQueryElement, TResult>?  _finished;
		bool                                 _metCut;
		int                                  _calls;

		/// <summary>Walks with every answer computed afresh, for a check that the kept answers change nothing.</summary>
		public bool KeepsNoAnswers { get; init; }

		/// <summary>Whether the walk has started tracking its path; some walks only do from their first column on.</summary>
		public bool TracksPath => _onPath != null;

		/// <summary>The elements on the current path.</summary>
		public HashSet<IQueryElement> OnPath => _onPath ??= new(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default);

		/// <summary>Starts tracking the path, for a walk that only does from its first column on.</summary>
		public void TrackPath() => _onPath ??= new(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default);

		/// <summary>Counts a call into the current element's walk, and answers it if the element was walked before.</summary>
		public bool TryGetFinished(IQueryElement element, out TResult result)
		{
			_calls++;

			if (_finished != null && _finished.TryGetValue(element, out result!))
				return true;

			result = default!;
			return false;
		}

		/// <summary>Records that the current element's answer met an element on the path.</summary>
		public void Cut() => _metCut = true;

		public Frame Begin()
		{
			var frame = new Frame(_metCut, _calls);

			_metCut = false;
			_calls  = 0;

			return frame;
		}

		/// <summary>Keeps the element's answer when it walked more than one child and met no cut.</summary>
		public void End(IQueryElement element, in Frame frame, TResult result)
		{
			if (!_metCut && _calls > 1 && !KeepsNoAnswers)
				(_finished ??= new(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default))[element] = result;

			// an answer that met a cut makes every answer that used it path-dependent too
			_metCut |= frame.MetCut;
			_calls   = frame.Calls;
		}

		/// <summary>Charges a crossing of a link that can close a cycle: a CTE field to its column, a CTE to its body, a column to its set-operator branch.</summary>
		public void Arrive(object? target)
		{
			if (_budget == null)
				return;

			var size = target != null && _budget.ExpandedSizes?.TryGetValue(target, out var expanded) == true ? Math.Max(expanded, 1) : 1;

			_budget.Charge(RemoteChargeSite.CutEdgeArrival, size);
		}

		public readonly record struct Frame(bool MetCut, int Calls);
	}
}
