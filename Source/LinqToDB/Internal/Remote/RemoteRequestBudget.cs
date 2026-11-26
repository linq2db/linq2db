using System;
using System.Globalization;
using System.Threading;

using LinqToDB.Remote;

namespace LinqToDB.Internal.Remote
{
	/// <summary>
	/// The work one remote request may make the server do, counted in units as the server walks it, so that a small request
	/// cannot make the server work for an unbounded time. Made ambient for the library-owned steps of a request only.
	/// </summary>
	internal sealed class RemoteRequestBudget
	{
		static readonly AsyncLocal<RemoteRequestBudget?> _current = new();

		readonly long[] _units = new long[(int)RemoteChargeSite.Count];

		public RemoteRequestBudget(long limit)
		{
			Limit = limit;
		}

		/// <summary>The policy of the query being processed, which reports a rejection for an untrusted client; <see langword="null"/> for a trusted one.</summary>
		public RemoteQueryPolicy? Policy { get; set; }

		public long              Limit        { get; }
		public long              Used         { get; private set; }
		public bool              Exceeded     { get; private set; }
		public RemoteChargeSite? CrossingSite { get; private set; }

		/// <summary>
		/// The expanded size of every object of the request, computed at deserialization; a walk that follows a link able to
		/// close a cycle charges its target's size on arrival.
		/// </summary>
		public System.Collections.Generic.Dictionary<object, long>? ExpandedSizes { get; set; }

		/// <summary>Units charged at <paramref name="site"/> so far. For tests and measurement.</summary>
		public long UnitsAt(RemoteChargeSite site) => _units[(int)site];

		/// <summary>The budget of the request being processed on this flow, or <see langword="null"/> outside one.</summary>
		public static RemoteRequestBudget? Current => _current.Value;

		/// <summary>Makes <paramref name="budget"/> ambient until the returned scope is disposed; the previous one is restored.</summary>
		public static Scope Enter(RemoteRequestBudget? budget)
		{
			var previous = _current.Value;
			_current.Value = budget;
			return new Scope(previous);
		}

		public readonly struct Scope : IDisposable
		{
			readonly RemoteRequestBudget? _previous;

			internal Scope(RemoteRequestBudget? previous)
			{
				_previous = previous;
			}

			public void Dispose()
			{
				_current.Value = _previous;
			}
		}

		public void Charge(RemoteChargeSite site, long units)
		{
			// sticky: a caller that swallowed the first throw cannot resume the walk
			if (Exceeded)
				Throw();

			_units[(int)site] += units;
			Used              += units;

			if (Used > Limit)
			{
				Exceeded     = true;
				CrossingSite = site;
				Throw();
			}
		}

		/// <summary>
		/// Charges a value of <paramref name="length"/> characters, bytes or digits that a server step built from an evaluated
		/// value: one unit per <see cref="RequestShapeCheck.CharactersPerUnit"/> started.
		/// </summary>
		public void ChargeLength(RemoteChargeSite site, long length)
		{
			if (length > 0)
				Charge(site, (length + RequestShapeCheck.CharactersPerUnit - 1) / RequestShapeCheck.CharactersPerUnit);
		}

		/// <summary>Charges a crossing of a link the expanded size does not follow (one that can close a cycle): the target's expanded size.</summary>
		public void ChargeArrival(object? target)
		{
			var size = target != null && ExpandedSizes?.TryGetValue(target, out var expanded) == true ? Math.Max(expanded, 1) : 1;

			Charge(RemoteChargeSite.CutEdgeArrival, size);
		}

		void Throw()
		{
			var what = string.Create(CultureInfo.InvariantCulture, $"more than {Limit} work units ({CrossingSite})");

			var policy = Policy;

			if (policy == null)
				throw new LinqToDBException(string.Create(CultureInfo.InvariantCulture, $"Remote request rejected: it needs {what}. Raise LinqService.MaxRequestWork if such requests are legitimate."));

			policy.RejectTooComplex(what, nameof(LinqService.MaxRequestWork), "The request makes the server do too much work. Simplify the query, or raise LinqService.MaxRequestWork on the server.");
			policy.ThrowIfRejected();

			// ThrowIfRejected always throws once a rejection is recorded
			throw new InvalidOperationException("unreachable");
		}
	}
}
