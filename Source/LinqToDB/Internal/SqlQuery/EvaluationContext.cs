using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using LinqToDB.Internal.Common;
using LinqToDB.Internal.Remote;

namespace LinqToDB.Internal.SqlQuery
{
	public sealed class EvaluationContext
	{
		private Dictionary<IQueryElement, (object? value, bool success)>? _clientEvaluationCache;
		private Dictionary<IQueryElement, (object? value, bool success)>? _serverEvaluationCache;

		public EvaluationContext(IReadOnlyParameterValues? parameterValues = null)
		{
			ParameterValues = parameterValues;
			Budget          = RemoteRequestBudget.Current;
		}

		public IReadOnlyParameterValues? ParameterValues { get; }

		/// <summary>The budget of the remote request the context was created for; charged per evaluated element.</summary>
		internal RemoteRequestBudget? Budget { get; }

		StackGuard? _guard;

		/// <summary>Bounds the evaluator's recursion: one guard per context, created on the first evaluation.</summary>
		internal StackGuard Guard => _guard ??= new();

		public bool IsParametersInitialized => ParameterValues != null;

		internal bool TryGetValue(IQueryElement expr, bool forServer, [NotNullWhen(true)] out (object? value, bool success)? info)
		{
			var chache = forServer ? _serverEvaluationCache : _clientEvaluationCache;
			if (chache == null)
			{
				info = null;
				return false;
			}

			if (chache.TryGetValue(expr, out var infoValue))
			{
				info = infoValue;
				return true;
			}

			info = null;
			return false;
		}

		public void Register(IQueryElement expr, bool forServer, object? value)
		{
			if (forServer)
			{
				_serverEvaluationCache ??= new(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default);
				_serverEvaluationCache.Add(expr, (value, true));
			}
			else
			{
				_clientEvaluationCache ??= new(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default);
				_clientEvaluationCache.Add(expr, (value, true));
			}
		}

		/// <summary>Drops the cached answers for an element a visitor may have edited in place.</summary>
		internal void Forget(IQueryElement expr)
		{
			_serverEvaluationCache?.Remove(expr);
			_clientEvaluationCache?.Remove(expr);
		}

		public void RegisterError(IQueryElement expr, bool forServer)
		{
			if (forServer)
			{
				_serverEvaluationCache ??= new(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default);
				_serverEvaluationCache.Add(expr, (null, false));
			}
			else
			{
				_clientEvaluationCache ??= new(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default);
				_clientEvaluationCache.Add(expr, (null, false));
			}
		}
	}
}
