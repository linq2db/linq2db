using System;
using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

using LinqToDB.Internal.Common;

namespace LinqToDB.Internal.Linq
{
	/// <summary>
	/// Values a compiled table's query was built from, for the arguments its expression materialises.
	/// The cache key is compared through the tuple's per-field default comparer, which would compare an
	/// array by reference - hence a holder rather than the array itself. Values compare element-wise and
	/// recursively; SqlQueryDependentAttribute.ObjectsEqual compares a sequence's elements with the
	/// non-recursive object.Equals, so it is the looser of the two - the difference can only cost an extra
	/// miss here, never a false match.
	/// </summary>
	sealed class DependentArgumentValues : IEquatable<DependentArgumentValues>
	{
		public static readonly DependentArgumentValues None = new([]);

		public DependentArgumentValues(object?[] values)
		{
			_values = values;
		}

		readonly object?[] _values;

		/// <summary>
		/// A copy for the key a query is published under. The caller may change a collection argument in place later, and a
		/// key that held the collection itself would then stand for other values than its queries were built for.
		/// </summary>
		public DependentArgumentValues Snapshot()
		{
			object?[]? copy = null;

			for (var i = 0; i < _values.Length; i++)
			{
				if (_values[i] is not string and not IQueryable and IEnumerable list)
				{
					copy    ??= (object?[])_values.Clone();
					copy[i]   = list is Array array ? array.Clone() : new SnapshotCollection(list);
				}
			}

			return copy == null ? this : new DependentArgumentValues(copy);
		}

		// A collection other than an array, copied with its runtime type, which ValuesEqual compares.
		sealed class SnapshotCollection(IEnumerable collection) : IEnumerable
		{
			public readonly Type Type = collection.GetType();

			readonly object?[] _items = collection.Cast<object?>().ToArray();

			public IEnumerator GetEnumerator() => _items.GetEnumerator();
		}

		public bool Equals([NotNullWhen(true)] DependentArgumentValues? other)
		{
			if (other == null || other._values.Length != _values.Length)
				return false;

			for (var i = 0; i < _values.Length; i++)
				if (!ValuesEqual(_values[i], other._values[i]))
					return false;

			return true;
		}

		public override bool Equals([NotNullWhen(true)] object? obj) => Equals(obj as DependentArgumentValues);

		// SqlQueryDependentCollection_ChangedInPlace_CompiledQuery passes {0, 397} and {1, 0}, which this formula hashes alike:
		// a change to it needs another colliding pair there.
		public override int GetHashCode()
		{
			var hash = _values.Length;

			foreach (var value in _values)
				hash = hash * 397 + ValueHashCode(value);

			return hash;
		}

		static bool ValuesEqual(object? value1, object? value2)
		{
			if (ReferenceEquals(value1, value2))
				return true;

			if (value1 == null || value2 == null)
				return false;

			// a raw SQL argument is read back from the argument array as its build-time type, a collection included
			if (RuntimeType(value1) != RuntimeType(value2))
				return false;

			if (value1 is FormattableString fs1 && value2 is FormattableString fs2)
				return FormattableStringHelper.AreEqual(fs1, fs2, ValuesEqual);

			if (value1 is not string and IEnumerable list1 && value2 is not string and IEnumerable list2)
			{
				var enum1 = list1.GetEnumerator();
				var enum2 = list2.GetEnumerator();

				using (enum1 as IDisposable)
				using (enum2 as IDisposable)
				{
					while (enum1.MoveNext())
						if (!enum2.MoveNext() || !ValuesEqual(enum1.Current, enum2.Current))
							return false;

					return !enum2.MoveNext();
				}
			}

			return value1.Equals(value2);
		}

		static Type RuntimeType(object value)
		{
			return value is SnapshotCollection snapshot ? snapshot.Type : value.GetType();
		}

		static int ValueHashCode(object? value)
		{
			if (value is FormattableString fs)
				return FormattableStringHelper.ComputeHashCode(fs, ValueHashCode);

			if (value is not string and IEnumerable list)
			{
				var hash = 17;

				foreach (var item in list)
					hash = hash * 397 + ValueHashCode(item);

				return hash;
			}

			return value?.GetHashCode() ?? 0;
		}
	}
}
