using System;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq.Translation;

namespace LinqToDB.Internal.DataProvider.SqlServer.Translation
{
	public class SqlServer2008MemberTranslator : SqlServer2005MemberTranslator
	{
		protected override IMemberTranslator CreateDateMemberTranslator()
		{
			return new SqlServer2008DateFunctionsTranslator();
		}

		protected override IMemberTranslator CreateSqlTypesTranslator()
		{
			return new SqlTypes2008Translation();
		}

		protected class SqlTypes2008Translation : SqlTypes2005Translation
		{
			protected override Expression? ConvertDate(ITranslationContext translationContext, MemberExpression memberExpression, TranslationFlags translationFlags)
				=> MakeSqlTypeExpression(translationContext, memberExpression, t => t.WithDataType(DataType.Date));
		}

		protected class SqlServer2008DateFunctionsTranslator : SqlServer2005DateFunctionsTranslator
		{
			/// <summary>
			/// <c>tz</c> is a date part like any other here, and answers the offset in minutes directly. It arrived
			/// with <c>datetimeoffset</c> itself in 2008, which is why it sits here rather than on the version-less
			/// translator: 2005 stores the value as a plain <c>datetime</c> and has no offset to read.
			/// </summary>
			protected override ISqlExpression? TranslateDateTimeOffsetOffsetMinutes(ITranslationContext translationContext, ISqlExpression value)
			{
				var factory   = translationContext.ExpressionFactory;
				var intDbType = factory.GetDbDataType(typeof(int));

				return factory.Function(intDbType, "DatePart", ParametersNullabilityType.SameAsSecondParameter, factory.NotNullExpression(intDbType, "tz"), value);
			}

			/// <summary>
			/// The server turns a value without an offset into a <c>datetimeoffset</c> at <c>+00:00</c> and keeps its
			/// wall clock, so a component is right, while the result of a shift would denote another instant.
			/// </summary>
			protected override bool CanReadMixedStorage(bool forShift, bool outsideValue) => !forShift;

			protected override ISqlExpression? TranslateDateTimeTruncationToDate(ITranslationContext translationContext, ISqlExpression dateExpression, TranslationFlags translationFlags)
			{
				var factory    = translationContext.ExpressionFactory;
				var sourceType = factory.GetDbDataType(dateExpression);
				var cast       = factory.Cast(dateExpression, new DbDataType(sourceType.SystemType, DataType.Date), true);

				return cast;
			}

			// The base cast to TIME, which the 2005 translator this one derives from declines.
			protected override ISqlExpression? TranslateDateTimeTruncationToTime(ITranslationContext translationContext, ISqlExpression dateExpression, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;
				var cast    = factory.Cast(dateExpression, factory.GetDbDataType(typeof(TimeSpan)).WithDataType(DataType.Time), true);

				return cast;
			}

			protected override ISqlExpression TranslateUtcNow(ITranslationContext translationContext, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;
				var dbDataType = factory.GetDbDataType(typeof(DateTime));
				return factory.Function(dbDataType, "SYSUTCDATETIME");
			}

			protected override ISqlExpression? TranslateZonedUtcNow(ITranslationContext translationContext, DbDataType dbDataType, TranslationFlags translationFlags)
			{
				var factory = translationContext.ExpressionFactory;
				// Cast to datetimeoffset uses 00:00 timezone by default
				// Better syntax AT TIME ZONE 'UTC' only available in 2016+
				return factory.Cast(TranslateUtcNow(translationContext, translationFlags), dbDataType);
			}
		}
	}
}
