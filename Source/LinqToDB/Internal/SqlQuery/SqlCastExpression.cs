using System;
using System.Diagnostics;

using LinqToDB.Internal.SqlQuery.Visitors;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.SqlQuery
{
	public sealed class SqlCastExpression : SqlExpressionBase
	{
		public SqlCastExpression(ISqlExpression expression, DbDataType toType, SqlDataType? fromType, bool isMandatory = false)
		{
			Expression  = expression;
			ToType      = toType;
			FromType    = fromType;
			IsMandatory = isMandatory;
		}

		public DbDataType     ToType    { get; private set; }
		public DbDataType     Type        => ToType;
		public ISqlExpression Expression  { get; private set; }
		public SqlDataType?   FromType    { get; private set; }
		public bool           IsMandatory { get; }

		/// <summary>
		/// Whether the SQL builder widens <see cref="ToType"/>, a decimal type, to hold the value bound to the parameter this cast is
		/// over. A set operation adds such a cast to give a parameter the type of its other side; the result of the set operation then
		/// keeps that type unless the value does not fit it.
		/// </summary>
		internal bool WidensToValue { get; init; }

		public override int              Precedence  => LinqToDB.SqlQuery.Precedence.Primary;
		public override Type             SystemType  => ToType.SystemType;
		public override QueryElementType ElementType => QueryElementType.SqlCast;

		public override QueryElementTextWriter ToString(QueryElementTextWriter writer)
		{
			writer
				.DebugAppendUniqueId(this)
				.Append("CAST(")
				.AppendElement(Expression)
				.Append(" AS ")
				.Append(ToType)
				.Append(")");

			return writer;
		}

		public override int GetElementHashCode()
		{
			var hash = new HashCode();
			hash.Add(ToType);
			hash.Add(Expression.GetElementHashCode());
			if (FromType != null)
				hash.Add(FromType.GetElementHashCode());
			hash.Add(IsMandatory);
			hash.Add(WidensToValue);
			return hash.ToHashCode();
		}

		public override bool Equals(ISqlExpression other, Func<ISqlExpression, ISqlExpression, bool> comparer)
		{
			if (ReferenceEquals(other, this))
				return true;

			if (other is not SqlCastExpression otherCast)
				return false;

			// Every component GetElementHashCode() hashes has to be compared here too, or two casts differing
			// only in FromType or IsMandatory are Equals-equal with different hash codes and any hash-keyed
			// dedup treats them as distinct. EnsureParameterCast promotes casts via MakeMandatory, so
			// mandatory/non-mandatory pairs over the same operand are routine on the providers that wrap
			// parameter usages.
			return ToType.Equals(otherCast.ToType)
				&& IsMandatory == otherCast.IsMandatory
				&& WidensToValue == otherCast.WidensToValue
				&& (FromType == null ? otherCast.FromType == null : otherCast.FromType != null && FromType.Equals(otherCast.FromType, comparer))
				&& Expression.Equals(otherCast.Expression, comparer);
		}

		[DebuggerStepThrough]
		public override IQueryElement Accept(QueryElementVisitor visitor) => visitor.VisitSqlCastExpression(this);

		public override bool CanBeNullable(NullabilityContext nullability)
		{
			return Expression.CanBeNullable(nullability);
		}

		public SqlCastExpression MakeMandatory()
		{
			if (IsMandatory)
				return this;
			return new SqlCastExpression(Expression, ToType, FromType, true) { WidensToValue = WidensToValue };
		}

		public SqlCastExpression WithExpression(ISqlExpression expression)
		{
			if (ReferenceEquals(expression, Expression))
				return this;
			return new SqlCastExpression(expression, ToType, FromType, IsMandatory) { WidensToValue = WidensToValue };
		}

		public SqlCastExpression WithToType(DbDataType toType)
		{
			if (toType == ToType)
				return this;
			return new SqlCastExpression(Expression, toType, FromType, IsMandatory) { WidensToValue = WidensToValue };
		}

		public void Modify(DbDataType toType, ISqlExpression expression, SqlDataType? fromType)
		{
			ToType     = toType;
			Expression = expression;
			FromType   = fromType;
		}
	}

}
