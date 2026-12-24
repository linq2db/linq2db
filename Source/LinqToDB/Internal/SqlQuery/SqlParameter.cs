using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;

using LinqToDB.Internal.SqlQuery.Visitors;

namespace LinqToDB.Internal.SqlQuery
{
	public sealed class SqlParameter : SqlExpressionBase
	{
		public SqlParameter(DbDataType type, string? name, object? value)
		{
			IsQueryParameter = true;
			Name             = name;
			Type             = type;
			Value            = value;

#if DEBUG
			_paramNumber = ++_paramCounter;
#endif
		}

#if DEBUG
		readonly int _paramNumber;
		static   int _paramCounter;
#endif

		// meh, nullable...
		public   string?    Name             { get; set; }
		public   DbDataType Type             { get; set; }
		public   bool       IsQueryParameter { get; set; }
		public   int?       AccessorId       { get; internal set; }

		/// <summary>
		/// The value sent to the database can be <see langword="null"/> although <see cref="Type"/> is not nullable:
		/// an enum member mapped to <see langword="null"/>, a type registered as nullable in the mapping schema,
		/// or a value converter whose provider type is nullable.
		/// </summary>
		internal bool       ValueCanBeNull   { get; init; }

		public object? Value { get; }

		public object? CorrectParameterValue(object? rawValue)
		{
			var value = rawValue;

			var valueConverter = ValueConverter;
			return valueConverter == null ? value : valueConverter(value);
		}

		public SqlParameter WithIsQueryParameter(bool isQueryParameter)
		{
			if (IsQueryParameter == isQueryParameter)
				return this;

			return new SqlParameter(Type, Name, Value)
			{
				IsQueryParameter = isQueryParameter,
				AccessorId       = AccessorId,
				ValueCanBeNull   = ValueCanBeNull,
				_valueConverter  = _valueConverter,
			};
		}

		#region Value Converter

		internal List<int>? TakeValues;

		private Func<object?, object?>? _valueConverter;
		public  Func<object?, object?>?  ValueConverter
		{
			get
			{
				if (_valueConverter == null && TakeValues != null)
					foreach (var take in TakeValues.ToArray())
						SetTakeConverter(take);

				return _valueConverter;
			}

			set => _valueConverter = value;
		}

		internal void SetTakeConverter(int take)
		{
			TakeValues ??= [];

			TakeValues.Add(take);

			SetTakeConverterInternal(take);
		}

		void SetTakeConverterInternal(int take)
		{
			var conv = _valueConverter;

			if (conv == null)
				_valueConverter = v => v == null ? null : ((int) v + take);
			else
				_valueConverter = v => v == null ? null : ((int) conv(v)! + take);
		}

		#endregion

		#region SqlExpressionBase overrides

		public override int  Precedence => LinqToDB.SqlQuery.Precedence.Primary;
		public override Type SystemType => Type.SystemType;

		public override bool CanBeNullable(NullabilityContext nullability)
		{
			return ValueCanBeNull || QueryHelper.TypeCanBeNull(Type.SystemType);
		}

		public override bool Equals(ISqlExpression other, Func<ISqlExpression, ISqlExpression, bool> comparer)
		{
			return ReferenceEquals(this, other) && comparer(this, other);
		}

		#endregion

		#region IQueryElement Members

		public override QueryElementType ElementType => QueryElementType.SqlParameter;

		public override QueryElementTextWriter ToString(QueryElementTextWriter writer)
		{
			writer.DebugAppendUniqueId(this);

			if (Name?.StartsWith('@') == false)
				writer.Append('@');

			writer
				.Append(Name ?? "parameter");

			if (AccessorId != null)
				writer.Append("(A:").Append(AccessorId.Value).Append(')');
#if DEBUG
			writer.Append('(').Append(_paramNumber).Append(')');
#endif
			if (Value != null)
				writer
					.Append('[')
					.Append(Value)
					.Append(']');

			return writer;
		}

		public override int GetElementHashCode()
		{
			var hash = new HashCode();
			hash.Add(ElementType);
			hash.Add(Name);
			hash.Add(Type);
			hash.Add(IsQueryParameter);
			hash.Add(AccessorId);
			if (AccessorId == null)
				hash.Add(Value);
			return hash.ToHashCode();
		}

		[DebuggerStepThrough]
		public override IQueryElement Accept(QueryElementVisitor visitor) => visitor.VisitSqlParameter(this);
		#endregion
	}
}
