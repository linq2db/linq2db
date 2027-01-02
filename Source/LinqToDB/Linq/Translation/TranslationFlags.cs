using System;

namespace LinqToDB.Linq.Translation
{
	/// <summary>
	/// What an expression is translated to: asked of <see cref="ITranslationContext.Translate"/> by a member translator, and of a
	/// member translator by the query it is called for.
	/// </summary>
	[Flags]
	public enum TranslationFlags
	{
		/// <summary>
		/// Nothing in particular.
		/// </summary>
		None       = 0,

		/// <summary>
		/// A value for the reader of the query, which can calculate on the client what is not SQL.
		/// </summary>
		Expression = 1,

		/// <summary>
		/// SQL.
		/// </summary>
		Sql        = 1 << 1,

		/// <summary>
		/// What the expression is defined as, not translated: references in it are followed to the definitions behind them.
		/// A grouping is its own definition, and a lambda is returned as it is written, for the translator to translate its body
		/// with <see cref="Sql"/>.
		/// </summary>
		Expand     = 1 << 2,

		/// <summary>
		/// The source or member a reference leads to, without what that is defined as.
		/// </summary>
		Traverse   = 1 << 3,
	}
}

