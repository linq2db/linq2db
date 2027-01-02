namespace LinqToDB.SqlQuery
{
	/// <summary>
	/// Precedence classes of SQL templates and expressions; a higher value binds tighter. A class names a kind of
	/// operator, not a place in one fixed order: each provider maps it to its own operator order. A value between two
	/// constants means the nearest one, and the higher one when both are equally near.
	/// </summary>
	public sealed class Precedence
	{
		public const int Primary            = 100; // (x) x.y f(x) a[x] x++ x-- new typeof sizeof checked unchecked
		public const int Unary              =  90; // + - ! ++x --x (T)x
		public const int Multiplicative     =  80; // * / %
		public const int Subtraction        =  70; // -
		public const int Additive           =  60; // +
		public const int Comparison         =  50; // ANY ALL SOME EXISTS, IS [NOT], IN, BETWEEN, LIKE, < > <= >=, == !=
		public const int Bitwise            =  40; // ^
		public const int LogicalNegation    =  30; // NOT
		public const int LogicalConjunction =  20; // AND
		public const int LogicalDisjunction =  10; // OR
		/// <summary>
		/// SQL string concatenation (<c>||</c>). Its place among the operators varies by provider (SQLite puts it above
		/// multiplication, Oracle at the additive level). Where a provider's order is not known, a concatenation is
		/// parenthesized inside any other operator.
		/// </summary>
		public const int Concatenate        =   5; // ||  / CONCAT(...)
		public const int Unknown            =   0;
	}
}
