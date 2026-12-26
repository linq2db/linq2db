using System;
using System.Linq.Expressions;
using System.Text.RegularExpressions;

using LinqToDB;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Linq;
using LinqToDB.Linq.Translation;

namespace DocsSamples.Snippets
{
	// <translator>
	// PostgreSQL: Regex.IsMatch(value, pattern) becomes value ~ pattern
	public class RegexTranslator : MemberTranslatorBase
	{
		public RegexTranslator()
		{
			Registration.RegisterMethod(() => Regex.IsMatch("", ""), TranslateIsMatch);
		}

		static Expression? TranslateIsMatch(
			ITranslationContext context, MethodCallExpression call, TranslationFlags flags)
		{
			// null: not translated here, let the others try
			if (!context.TranslateToSqlExpression(call.Arguments[0], out var value) ||
				!context.TranslateToSqlExpression(call.Arguments[1], out var pattern))
				return null;

			var factory = context.ExpressionFactory;
			var match   = factory.Binary(factory.GetDbDataType(typeof(bool)), value, "~", pattern);

			return context.CreatePlaceholder(
				factory.SearchCondition().Add(factory.ExprPredicate(match)), call);
		}
	}
	// </translator>

	static class CustomSqlSnippets
	{
		static DataOptions Use(DataOptions options)
		{
			// <use-translator>
			options = options.UseMemberTranslator(new RegexTranslator());
			// </use-translator>

			return options;
		}

		static void Map()
		{
			// <map-member>
			// when the application starts
			Expressions.MapMember(
				(decimal value, decimal min, decimal max) => Math.Clamp(value, min, max),
				(value, min, max) => value < min ? min : value > max ? max : value);
			// </map-member>
		}
	}
}
