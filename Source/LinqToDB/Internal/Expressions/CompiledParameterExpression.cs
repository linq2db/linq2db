using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

using LinqToDB.Internal.Linq.Builder;

namespace LinqToDB.Internal.Expressions
{
	/// <summary>
	/// A parameter of a compiled query. Its value is an element of the array the query is called with; <see cref="Type"/> is the type
	/// the parameter is declared by.
	/// </summary>
	/// <remarks>
	/// Written as a conversion over a read of the array, the parameter would lose its type wherever conversions are looked through.
	/// </remarks>
	sealed class CompiledParameterExpression : Expression, IEquatable<CompiledParameterExpression>
	{
		public CompiledParameterExpression(int index, Type type)
		{
			Index = index;
			Type  = type;
		}

		public int Index { get; }

		public override Type           Type      { get; }
		public override ExpressionType NodeType  => ExpressionType.Extension;
		public override bool           CanReduce => true;

		public override Expression Reduce() => ReadFrom(ExpressionBuilder.ParametersParam);

		/// <summary>
		/// Reads the parameter from <paramref name="values"/>, an array of objects.
		/// </summary>
		public Expression ReadFrom(Expression values)
		{
			return Convert(ArrayIndex(values, ExpressionInstances.Int32(Index)), Type);
		}

		public override string ToString() => $"({Type.Name})ps[{Index}]";

		public bool Equals([NotNullWhen(true)] CompiledParameterExpression? other)
		{
			return other != null && Index == other.Index && Type == other.Type;
		}

		public override bool Equals([NotNullWhen(true)] object? obj) => Equals(obj as CompiledParameterExpression);

		public override int GetHashCode() => HashCode.Combine(Index, Type);

		// A visitor that does not know the node leaves it as it is.
		protected override Expression VisitChildren(ExpressionVisitor visitor) => this;

		protected override Expression Accept(ExpressionVisitor visitor)
		{
			if (visitor is ExpressionVisitorBase baseVisitor)
				return baseVisitor.VisitCompiledParameterExpression(this);

			return base.Accept(visitor);
		}
	}
}
