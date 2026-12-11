using System;
using System.Collections.Generic;

using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.DataProvider.Oracle
{
	// Extensions methods/helpers specific to Oracle DataProvider
	internal static class OracleExtensions
	{
		// Check if all expressions have a consistent charset (CHAR vs NCHAR, or VARCHAR vs NVARCHAR).
		public static bool HasInconsistentCharset(this MappingSchema mappingSchema, IEnumerable<ISqlExpression> expressions)
		{
			var hasChar = false;
			var hasNChar = false;

			foreach (var expr in expressions)
			{
				var type = GetCharsetType(mappingSchema, expr);

				hasChar  |= type.DataType is DataType.Char or DataType.VarChar;
				hasNChar |= type.DataType is DataType.NChar or DataType.NVarChar;

				if (hasChar & hasNChar)
					return true;
			}

			return false;
		}

		// If expr is of type CHAR (resp. VARCHAR), cast it to NCHAR (resp. NVARCHAR).
		// This is used in conjunction with `HasInconsistentCharset` to unify charset of incompatible expressions.
		public static ISqlExpression FixCharset(this MappingSchema mappingSchema, ISqlExpression expr)
		{
			var type = GetCharsetType(mappingSchema, expr);
			return type.DataType switch
			{
				// Note that TO_NCHAR(x) works on CHAR type too, but it always returns NVARCHAR2, not NCHAR.
				DataType.VarChar => new SqlFunction(type.WithDataType(DataType.NVarChar), "To_NChar", expr),
				DataType.Char when IsCharsetPreservingFunction(expr) => new SqlFunction(type.WithDataType(DataType.NVarChar), "To_NChar", expr),
				DataType.Char => new SqlCastExpression(expr, type.WithDataType(DataType.NChar), null, isMandatory: true),
				_ => expr,
			};
		}

		// TRIM, LTRIM, RTRIM, UPPER and LOWER return the charset of their argument, while the function node carries the
		// method's return type (VARCHAR2 for string), so the charset is read through them (#6322). An argument that is
		// not CHAR, VARCHAR2, NCHAR or NVARCHAR2 (a LOB, a number) keeps the function's own type, as before.
		static readonly HashSet<string> _charsetPreservingFunctions = new(StringComparer.OrdinalIgnoreCase)
		{
			"Trim", "LTrim", "RTrim", "Upper", "Lower", PseudoFunctions.TO_UPPER, PseudoFunctions.TO_LOWER,
		};

		static bool IsCharsetPreservingFunction(ISqlExpression expr) =>
			expr is SqlFunction { Parameters: [_, ..] } function && _charsetPreservingFunctions.Contains(function.Name);

		static DbDataType GetCharsetType(MappingSchema mappingSchema, ISqlExpression expr)
		{
			var argument = expr;

			while (argument is SqlFunction { Parameters: [var first, ..] } function && _charsetPreservingFunctions.Contains(function.Name))
				argument = first;

			if (!ReferenceEquals(argument, expr))
			{
				var type = QueryHelper.GetDbDataType(argument, mappingSchema);

				if (type.DataType is DataType.Char or DataType.VarChar or DataType.NChar or DataType.NVarChar)
					return type;
			}

			return QueryHelper.GetDbDataType(expr, mappingSchema);
		}

	}
}
