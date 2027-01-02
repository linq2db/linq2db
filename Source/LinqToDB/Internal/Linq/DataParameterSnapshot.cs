using System;
using System.Data;

using LinqToDB.Data;

namespace LinqToDB.Internal.Linq
{
	/// <summary>
	/// What a <see cref="DataParameter"/> held when a query was built from it. The caller can change the parameter later, and a
	/// conversion to <see cref="DataParameter"/> creates a new one on every evaluation. A parameter whose value
	/// <see cref="CanCopy"/> refuses is recorded itself and compared by reference.
	/// </summary>
	sealed class DataParameterSnapshot
	{
		readonly string?             _name;
		readonly ParameterDirection? _direction;
		readonly bool                _isArray;
		readonly DbDataType          _dbDataType;
		readonly object?             _value;

		public DataParameterSnapshot(DataParameter parameter)
		{
			_name       = parameter.Name;
			_direction  = parameter.Direction;
			_isArray    = parameter.IsArray;
			_dbDataType = parameter.GetDbDataType();
			_value      = parameter.Value is Array array ? array.Clone() : parameter.Value;
		}

		public static bool CanCopy(DataParameter parameter)
		{
			return parameter.GetType() == typeof(DataParameter) && ExpressionCacheHelpers.IsCopiedWhole(parameter.Value);
		}

		public bool Matches(DataParameter parameter)
		{
			return parameter.GetType() == typeof(DataParameter)
				&& string.Equals(_name, parameter.Name, StringComparison.Ordinal)
				&& _direction  == parameter.Direction
				&& _isArray    == parameter.IsArray
				&& _dbDataType == parameter.GetDbDataType()
				&& ExpressionCacheHelpers.EqualByContent(_value, parameter.Value);
		}
	}
}
