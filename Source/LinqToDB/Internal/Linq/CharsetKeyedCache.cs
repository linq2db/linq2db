using System;

using LinqToDB.Internal.DataProvider;

namespace LinqToDB.Internal.Linq
{
	// Immutable: one rendered copy per charset set the query met (two databases behind one options ID), at most Capacity;
	// past it the oldest-inserted copy makes room.
	sealed class CharsetKeyedCache<T>
		where T : class
	{
		const int Capacity = 4;

		readonly IdentifierCharsets?[] _keys;
		readonly T[]                   _values;

		CharsetKeyedCache(IdentifierCharsets?[] keys, T[] values)
		{
			_keys   = keys;
			_values = values;
		}

		public static CharsetKeyedCache<T> Of(IdentifierCharsets? key, T value) => new([key], [value]);

		public T? Find(IdentifierCharsets? key)
		{
			for (var i = 0; i < _keys.Length; i++)
				if (Equals(_keys[i], key))
					return _values[i];

			return null;
		}

		// A copy holding value under key (replacing an entry with that key).
		public CharsetKeyedCache<T> With(IdentifierCharsets? key, T value)
		{
			for (var i = 0; i < _keys.Length; i++)
			{
				if (Equals(_keys[i], key))
				{
					var values = (T[])_values.Clone();
					values[i] = value;
					return new(_keys, values);
				}
			}

			var skip      = _keys.Length >= Capacity ? 1 : 0;
			var count     = _keys.Length - skip;
			var newKeys   = new IdentifierCharsets?[count + 1];
			var newValues = new T[count + 1];

			Array.Copy(_keys,   skip, newKeys,   0, count);
			Array.Copy(_values, skip, newValues, 0, count);

			newKeys[count]   = key;
			newValues[count] = value;

			return new(newKeys, newValues);
		}
	}
}
