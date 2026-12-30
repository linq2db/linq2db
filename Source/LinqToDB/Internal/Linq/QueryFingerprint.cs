using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

using LinqToDB.Internal.Expressions;

namespace LinqToDB.Internal.Linq
{
	/// <summary>
	/// A hash of what the cache comparison of a query checks: the shape of its tree, the constants the cached tree keeps
	/// and the captured values inlined into its SQL. Queries that differ only below the source chain, or only in such
	/// values, share a <see cref="QueryCache"/> bucket; the fingerprint lets a lookup pass over the queries built for
	/// other trees without comparing them.
	/// </summary>
	/// <remarks>
	/// The fingerprint is computed by a walk that descends the same way into any two trees the cache comparison finds
	/// equal and hashes only what the comparison requires to be equal, so such trees have the same hashes: a query whose
	/// hashes differ from those of the tree being looked up cannot match it. There are two hashes: the
	/// <see cref="ShapeHash"/> of the tree, the same for the queries of one shape, and the <see cref="ValueHash"/> of the
	/// values at its <see cref="Positions"/>, a value found by the number of its node in that walk. A lookup compares the
	/// shape first, so a tree is walked once for all the shapes of a bucket.
	/// <para>
	/// The values are hashed by <see cref="object.GetHashCode"/>, where the comparison uses <see cref="object.Equals(object)"/>:
	/// a value whose type overrides one but not the other can give a query that never matches its own lookups again.
	/// </para>
	/// </remarks>
	sealed class QueryFingerprint
	{
		QueryFingerprint(ValuePositions positions, int shapeHash, int valueHash)
		{
			Positions = positions;
			ShapeHash = shapeHash;
			ValueHash = valueHash;
		}

		/// <summary>Where the values are, shared by the fingerprints of the queries of one shape.</summary>
		public readonly ValuePositions Positions;

		/// <summary>The hash of the shape of the tree the query was built for.</summary>
		public readonly int            ShapeHash;

		/// <summary>The hash of the values the query was built for.</summary>
		public readonly int            ValueHash;

		/// <summary>The same fingerprint with <paramref name="positions"/>, equal to its own, in place of its own positions.</summary>
		public QueryFingerprint WithPositions(ValuePositions positions)
		{
			return new QueryFingerprint(positions, ShapeHash, ValueHash);
		}

		/// <summary>Whether <paramref name="expression"/> has this fingerprint.</summary>
		public bool IsOf(Expression expression)
		{
			var valueHash = Positions.ComputeHashes(expression, null, out var shapeHash);

			return shapeHash == ShapeHash && valueHash == ValueHash;
		}

		/// <summary>Whether no lookup can tell two queries apart by their fingerprints.</summary>
		public static bool AreIndistinguishable(QueryFingerprint? fingerprint1, QueryFingerprint? fingerprint2)
		{
			if (fingerprint1 == null || fingerprint2 == null)
				return fingerprint1 == fingerprint2;

			return fingerprint1.ShapeHash == fingerprint2.ShapeHash
				&& fingerprint1.ValueHash == fingerprint2.ValueHash
				&& fingerprint1.Positions.SameAs(fingerprint2.Positions);
		}

		/// <summary>Builds the fingerprint of a query.</summary>
		/// <param name="cachedExpression">The tree the cache compares, with the parameterized constants replaced by placeholders.</param>
		/// <param name="sourceExpression">The tree the query was built from.</param>
		/// <param name="capturedValues">Nodes of <paramref name="sourceExpression"/> whose values were inlined into the query, each with the value it was built for.</param>
		public static QueryFingerprint Create(Expression cachedExpression, Expression sourceExpression, List<(object? value, Expression expression)>? capturedValues)
		{
			var collector = new CollectingVisitor(capturedValues);
			var ordinal   = 0;

			// the walks number the nodes for the positions; the shape is hashed below, with the values
			var shape     = new HashCode();

			Walk(cachedExpression, ref ordinal, ref shape, ref collector);

			if (capturedValues != null)
			{
				collector.FindCaptured = true;

				ordinal = 0;
				Walk(sourceExpression, ref ordinal, ref shape, ref collector);
			}

			var found = collector.Found;

			ValuePositions positions;
			object?[]?     values = null;

			if (found == null)
			{
				positions = ValuePositions.None;
			}
			else
			{
				found.Sort(static (x, y) => x.ordinal.CompareTo(y.ordinal));

				// a node is read once
				for (var i = found.Count - 1; i > 0; i--)
				{
					if (found[i].ordinal == found[i - 1].ordinal)
						found.RemoveAt(i);
				}

				var ordinals = new int [found.Count];
				var captured = new bool[found.Count];

				values = new object?[found.Count];

				for (var i = 0; i < found.Count; i++)
				{
					ordinals[i] = found[i].ordinal;
					captured[i] = found[i].captured;
					values  [i] = found[i].value;
				}

				positions = new ValuePositions(ordinals, captured);
			}

			// The cached tree holds placeholders where the source tree holds closures: the captured values are taken as
			// built, the constants from the cached tree, which keeps them as built.
			var valueHash = positions.ComputeHashes(cachedExpression, values, out var shapeHash);

			return new QueryFingerprint(positions, shapeHash, valueHash);
		}

		/// <summary>The positions of the values a query's comparison checks one by one.</summary>
		public sealed class ValuePositions
		{
			public static readonly ValuePositions None = new([], []);

			public ValuePositions(int[] ordinals, bool[] captured)
			{
				_ordinals = ordinals;
				_captured = captured;
			}

			// ascending
			readonly int[]  _ordinals;

			// false: a constant the cached tree keeps, compared by object.Equals;
			// true:  a captured value, compared by content
			readonly bool[] _captured;

			public bool SameAs(ValuePositions other)
			{
				if (ReferenceEquals(this, other))
					return true;

				if (_ordinals.Length != other._ordinals.Length)
					return false;

				for (var i = 0; i < _ordinals.Length; i++)
				{
					if (_ordinals[i] != other._ordinals[i] || _captured[i] != other._captured[i])
						return false;
				}

				return true;
			}

			/// <summary>The hash of the values <paramref name="expression"/> holds at these positions, and of its shape.</summary>
			/// <param name="values">The values to take in place of those <paramref name="expression"/> holds.</param>
			public int ComputeHashes(Expression expression, object?[]? values, out int shapeHash)
			{
				var visitor = new HashingVisitor(_ordinals, _captured, values);
				var shape   = new HashCode();
				var ordinal = 0;

				Walk(expression, ref ordinal, ref shape, ref visitor);

				// A tree too small to reach every position cannot be equal to the query.
				if (visitor.Next < _ordinals.Length)
					visitor.Values.Add(NotReadable);

				shapeHash = shape.ToHashCode();

				return visitor.Values.ToHashCode();
			}
		}

		/// <summary>
		/// The hashes a cache lookup computes for the tree it looks up: its shape once, its values once per
		/// <see cref="ValuePositions"/> of the queries of that shape, which share their positions.
		/// </summary>
		public struct LookupHashes(Expression expression)
		{
			readonly Expression _expression = expression;

			bool                                          _walked;
			int                                           _shapeHash;
			ValuePositions?                               _firstPositions;
			int                                           _firstValueHash;
			List<(ValuePositions positions, int hash)>?   _more;

			/// <summary>Whether the tree can match the query of <paramref name="fingerprint"/>.</summary>
			public bool MayMatch(QueryFingerprint fingerprint)
			{
				// the first walk takes the shape with the values at the positions of the first query asked about
				if (!_walked)
				{
					_walked         = true;
					_firstPositions = fingerprint.Positions;
					_firstValueHash = fingerprint.Positions.ComputeHashes(_expression, null, out _shapeHash);
				}

				if (fingerprint.ShapeHash != _shapeHash)
					return false;

				return GetValueHash(fingerprint.Positions) == fingerprint.ValueHash;
			}

			int GetValueHash(ValuePositions positions)
			{
				if (_firstPositions!.SameAs(positions))
					return _firstValueHash;

				if (_more != null)
				{
					foreach (var (known, hash) in _more)
					{
						if (known.SameAs(positions))
							return hash;
					}
				}

				var current = positions.ComputeHashes(_expression, null, out _);

				(_more ??= new()).Add((positions, current));

				return current;
			}
		}

		interface INodeVisitor
		{
			void Visit(Expression node, int ordinal);
		}

		/// <summary>
		/// Walks <paramref name="node"/> in pre-order, numbers the nodes it visits and hashes their shape into
		/// <paramref name="shape"/>. It reads and descends by what the cache comparison requires to be equal (node types,
		/// methods, members, the types of leaves), so two trees the comparison finds equal are walked alike. A placeholder
		/// and the constant it stands for are the same leaf. Arguments of
		/// <see cref="LinqToDB.Mapping.SqlQueryDependentAttribute"/> parameters are skipped: the attribute decides how they
		/// compare.
		/// </summary>
		static void Walk<TVisitor>(Expression? node, ref int ordinal, ref HashCode shape, ref TVisitor visitor)
			where TVisitor : struct, INodeVisitor
		{
			if (node == null)
			{
				shape.Add(0);
				return;
			}

			visitor.Visit(node, ordinal++);

			var nodeType = node.NodeType;

			if (nodeType == ExpressionType.Extension && node is ConstantPlaceholderExpression)
				nodeType = ExpressionType.Constant;

			shape.Add(nodeType);

			switch (nodeType)
			{
				case ExpressionType.Constant:
				case ExpressionType.Parameter:
				case ExpressionType.Default:
				case ExpressionType.Extension:
					shape.Add(node.Type);
					break;

				case ExpressionType.Call:
				{
					var call = (MethodCallExpression)node;

					shape.Add(call.Method);

					Walk(call.Object, ref ordinal, ref shape, ref visitor);

					var arguments = call.Arguments;
					var count     = arguments.Count;

					if (count == 0)
						break;

					var dependent = SqlQueryDependentAttributeHelper.GetQueryDependentAttributes(call.Method);

					for (var i = 0; i < count; i++)
					{
						if (dependent?[i] == null)
							Walk(arguments[i], ref ordinal, ref shape, ref visitor);
					}

					break;
				}

				case ExpressionType.Lambda:
				{
					var lambda = (LambdaExpression)node;

					shape.Add(lambda.Parameters.Count);

					Walk(lambda.Body, ref ordinal, ref shape, ref visitor);
					break;
				}

				case ExpressionType.MemberAccess:
				{
					var member = (MemberExpression)node;

					shape.Add(member.Member);

					Walk(member.Expression, ref ordinal, ref shape, ref visitor);
					break;
				}

				case ExpressionType.Conditional:
				{
					var conditional = (ConditionalExpression)node;

					Walk(conditional.Test,    ref ordinal, ref shape, ref visitor);
					Walk(conditional.IfTrue,  ref ordinal, ref shape, ref visitor);
					Walk(conditional.IfFalse, ref ordinal, ref shape, ref visitor);
					break;
				}

				case ExpressionType.Invoke:
				{
					var invocation = (InvocationExpression)node;

					var arguments  = invocation.Arguments;

					Walk(invocation.Expression, ref ordinal, ref shape, ref visitor);

					shape.Add(arguments.Count);

					for (var i = 0; i < arguments.Count; i++)
						Walk(arguments[i], ref ordinal, ref shape, ref visitor);

					break;
				}

				case ExpressionType.New:
				{
					var newExpression = (NewExpression)node;

					var arguments     = newExpression.Arguments;

					shape.Add(newExpression.Constructor);
					shape.Add(arguments.Count);

					for (var i = 0; i < arguments.Count; i++)
						Walk(arguments[i], ref ordinal, ref shape, ref visitor);

					break;
				}

				case ExpressionType.NewArrayInit:
				case ExpressionType.NewArrayBounds:
				{
					var expressions = ((NewArrayExpression)node).Expressions;

					shape.Add(expressions.Count);

					for (var i = 0; i < expressions.Count; i++)
						Walk(expressions[i], ref ordinal, ref shape, ref visitor);

					break;
				}

				case ExpressionType.MemberInit:
				{
					var memberInit = (MemberInitExpression)node;

					Walk(memberInit.NewExpression, ref ordinal, ref shape, ref visitor);

					var bindings = memberInit.Bindings;

					shape.Add(bindings.Count);

					for (var i = 0; i < bindings.Count; i++)
					{
						var binding = bindings[i];

						shape.Add(binding.BindingType);
						shape.Add(binding.Member);

						if (binding is MemberAssignment assignment)
							Walk(assignment.Expression, ref ordinal, ref shape, ref visitor);
					}

					break;
				}

				case ExpressionType.TypeIs:
				{
					var typeBinary = (TypeBinaryExpression)node;

					shape.Add(typeBinary.TypeOperand);

					Walk(typeBinary.Expression, ref ordinal, ref shape, ref visitor);
					break;
				}

				default:
				{
					if (node is BinaryExpression binary)
					{
						shape.Add(binary.Method);

						Walk(binary.Left,  ref ordinal, ref shape, ref visitor);
						Walk(binary.Right, ref ordinal, ref shape, ref visitor);
					}
					else if (node is UnaryExpression unary)
					{
						shape.Add(unary.Method);

						Walk(unary.Operand, ref ordinal, ref shape, ref visitor);
					}

					break;
				}
			}
		}

		struct CollectingVisitor(List<(object? value, Expression expression)>? capturedValues) : INodeVisitor
		{
			readonly List<(object? value, Expression expression)>? _capturedValues = capturedValues;

			public bool                                                    FindCaptured;
			public List<(int ordinal, bool captured, object? value)>?      Found;

			public void Visit(Expression node, int ordinal)
			{
				if (!FindCaptured)
				{
					// a ConstantPlaceholderExpression is not a ConstantExpression: what it stands for is compared elsewhere
					if (node is ConstantExpression constant)
						(Found ??= new()).Add((ordinal, false, constant.Value));

					return;
				}

				foreach (var (value, expression) in _capturedValues!)
				{
					if (ReferenceEquals(node, expression))
					{
						if (TryReadCaptured(node, out _))
							(Found ??= new()).Add((ordinal, true, value));

						break;
					}
				}
			}
		}

		struct HashingVisitor(int[] ordinals, bool[] captured, object?[]? values) : INodeVisitor
		{
			readonly int[]      _ordinals = ordinals;
			readonly bool[]     _captured = captured;
			readonly object?[]? _values   = values;

			public int      Next;
			public HashCode Values;

			public void Visit(Expression node, int ordinal)
			{
				if (Next >= _ordinals.Length || ordinal != _ordinals[Next])
					return;

				int hash;

				if (_captured[Next])
				{
					if (_values != null)
						hash = HashCaptured(_values[Next]);
					else
						hash = TryReadCaptured(node, out var value) ? HashCaptured(value) : NotReadable;
				}
				else
				{
					if (_values != null)
						hash = HashConstant(_values[Next]);
					else
						hash = node is ConstantExpression constant ? HashConstant(constant.Value) : NotReadable;
				}

				Values.Add(hash);

				Next++;
			}
		}

		// Stands for a value a tree of another shape holds where the query has a readable one.
		const int NotReadable = 0x5bd1e995;

		// Agrees with the comparison of a constant the cached tree keeps: object.Equals.
		static int HashConstant(object? value)
		{
			return value?.GetHashCode() ?? 0;
		}

		// Agrees with ExpressionEqualityComparer.CompareValues, which compares captured values: sequences by content,
		// queryables by reference, anything else by object.Equals.
		static int HashCaptured(object? value)
		{
			switch (value)
			{
				case null:
					return 0;

				case IQueryable:
					return RuntimeHelpers.GetHashCode(value);

				case string:
					return value.GetHashCode();

				case IEnumerable sequence:
				{
					var hash = new HashCode();

					foreach (var item in sequence)
						hash.Add(item?.GetHashCode() ?? 0);

					return hash.ToHashCode();
				}

				default:
					return value.GetHashCode();
			}
		}

		/// <summary>
		/// Reads a captured value: a constant, or a chain of fields over a constant or a static field, which is how a
		/// closure holds a local. Anything else is not read, and its position is not part of a fingerprint.
		/// </summary>
		static bool TryReadCaptured(Expression node, out object? value)
		{
			switch (node)
			{
				case ConstantExpression constant:
					value = constant.Value;
					return true;

				case MemberExpression { Member: FieldInfo field } member:
				{
					object? instance = null;

					if (member.Expression != null && (!TryReadCaptured(member.Expression, out instance) || instance == null))
						break;

					value = field.GetValue(instance);
					return true;
				}
			}

			value = null;
			return false;
		}
	}
}
