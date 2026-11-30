using LinqToDB.Internal.DataProvider;

namespace LinqToDB.Internal.Linq
{
	// Immutable: one rendered copy per charset set the query met (two databases behind one options ID), at most Capacity.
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

		// A copy holding value under key (replacing an entry with that key); null when full.
		public CharsetKeyedCache<T>? With(IdentifierCharsets? key, T value)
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

			if (_keys.Length >= Capacity)
				return null;

			var newKeys   = new IdentifierCharsets?[_keys.Length + 1];
			var newValues = new T[_values.Length + 1];

			_keys.CopyTo(newKeys, 0);
			_values.CopyTo(newValues, 0);

			newKeys[_keys.Length]     = key;
			newValues[_values.Length] = value;

			return new(newKeys, newValues);
		}
	}
}
