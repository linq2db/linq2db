using System;

using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq.Translation;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.Firebird.Translation
{
	public class Firebird4MemberTranslator : FirebirdMemberTranslator
	{
		protected override IMemberTranslator CreateDateMemberTranslator()
		{
			return new Firebird4DateFunctionsTranslator();
		}

		protected override IMemberTranslator? CreateWindowFunctionsMemberTranslator()
		{
			return new Firebird4WindowFunctionsMemberTranslator();
		}

		protected class Firebird4DateFunctionsTranslator : FirebirdDateFunctionsTranslator
		{
			protected override ISqlExpression? TranslateServerNow(ITranslationContext translationContext, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;
				var dbDataType = factory.GetDbDataType(typeof(DateTime));
				return factory.NotNullExpression(dbDataType, "CURRENT_TIMESTAMP");
			}

			protected override ISqlExpression? TranslateUtcNow(ITranslationContext translationContext, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;
				var dbDataType = factory.GetDbDataType(typeof(DateTime));
				return factory.NotNullExpression(dbDataType, "CURRENT_TIMESTAMP AT TIME ZONE 'UTC'");
			}

			protected override ISqlExpression? TranslateZonedUtcNow(ITranslationContext translationContext, DbDataType dbDataType, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;
				return factory.NotNullExpression(dbDataType, "CURRENT_TIMESTAMP AT TIME ZONE 'UTC'");
			}

			/// <summary>
			/// A stored value keeps its zone, but the reader hands every one back at <c>+00:00</c>.
			/// </summary>
			protected override bool RoundTripsInUtc => true;

			/// <summary>
			/// Reads a value in UTC, the zone the reader hands it back in. It stays a <c>TIMESTAMP WITH TIME ZONE</c>,
			/// which <c>EXTRACT</c> and <c>DATEADD</c> read and shift in UTC whatever the session's zone.
			/// </summary>
			protected override ISqlExpression? ToDateTimeOffsetFrame(ITranslationContext translationContext, ISqlExpression value)
			{
				var factory = translationContext.ExpressionFactory;

				return factory.Expression(factory.GetDbDataType(value), Precedence.Primary, "({0} AT TIME ZONE 'UTC')", value);
			}

			/// <summary>
			/// The date of a value read in UTC, taken from its text: a cast of a zoned value to <c>DATE</c> converts it
			/// to the session's zone first.
			/// </summary>
			protected override ISqlExpression? TranslateDateTimeOffsetTruncationToDate(ITranslationContext translationContext, ISqlExpression dateExpression, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;

				return factory.Expression(
					factory.GetDbDataType(typeof(DateTime)).WithDataType(DataType.Date),
					Precedence.Primary,
					"CAST(SUBSTRING(CAST({0} AS VARCHAR(60)) FROM 1 FOR 10) AS DATE)",
					dateExpression);
			}

			/// <summary>
			/// The time of day of a value read in UTC, taken from its text for the reason the date is.
			/// </summary>
			protected override ISqlExpression? TranslateDateTimeOffsetTruncationToTime(ITranslationContext translationContext, ISqlExpression dateExpression, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;

				return factory.Expression(
					factory.GetDbDataType(typeof(TimeSpan)).WithDataType(DataType.Time),
					Precedence.Primary,
					"CAST(SUBSTRING(CAST({0} AS VARCHAR(60)) FROM 12 FOR 13) AS TIME)",
					dateExpression);
			}
		}

		protected class Firebird4WindowFunctionsMemberTranslator : FirebirdWindowFunctionsMemberTranslator
		{
			protected override bool IsFrameRowsSupported  => true;
			protected override bool IsFrameRangeSupported => true;
			// PERCENT_RANK, CUME_DIST and NTILE are supported from Firebird 4.
			protected override bool IsPercentRankSupported => true;
			protected override bool IsCumeDistSupported    => true;
			protected override bool IsNTileSupported       => true;
		}
	}
}
