using System.Globalization;
using System.Text;

using LinqToDB.DataProvider;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.DataProvider.Firebird
{
	public class Firebird4SqlBuilder : Firebird3SqlBuilder
	{
		public Firebird4SqlBuilder(IDataProvider provider, MappingSchema mappingSchema, DataOptions dataOptions, ISqlOptimizer sqlOptimizer, SqlProviderFlags sqlProviderFlags)
			: base(provider, mappingSchema, dataOptions, sqlOptimizer, sqlProviderFlags)
		{
		}

		Firebird4SqlBuilder(BasicSqlBuilder parentBuilder) : base(parentBuilder)
		{
		}

		protected override ISqlBuilder CreateSqlBuilder()
		{
			return new Firebird4SqlBuilder(this);
		}

		// Firebird 4 has 38 digits (INT128), so the cast a set operation widens to its value holds the values of the other side and
		// the places of a value such as 10m / 3. The client reads a result of more than 28 digits into a decimal only while its
		// digits fit one, and fails in the middle of the fetch otherwise, so the cast keeps within 28 digits
		private protected override int MaxWidenedDecimalPrecision => 28;

		// BuildDataTypeFromDataType writes a precision above 18 as 10, as Firebird 3 needs; the widened cast keeps its precision
		private protected override void BuildWidenedTypedExpression(DbDataType dataType, ISqlExpression value)
		{
			if (dataType.Precision is int precision and > 18)
			{
				StringBuilder.Append("CAST(");
				BuildExpression(value);
				StringBuilder.Append(CultureInfo.InvariantCulture, $" AS Decimal({precision}{InlineComma}{dataType.Scale ?? 0}))");
			}
			else
			{
				base.BuildWidenedTypedExpression(dataType, value);
			}
		}

		protected override bool BuildJoinType(SqlJoinedTable join, SqlSearchCondition condition)
		{
			switch (join.JoinType)
			{
				case JoinType.CrossApply: StringBuilder.Append("CROSS JOIN LATERAL "); return false;
				case JoinType.OuterApply: StringBuilder.Append("LEFT JOIN LATERAL " ); return true;
			}

			return base.BuildJoinType(join, condition);
		}

		protected override void BuildDataTypeFromDataType(DbDataType type, bool forCreateTable, bool canBeNull)
		{
			switch (type.DataType)
			{
				case DataType.Guid  : StringBuilder.Append("BINARY(16)"); break;
				case DataType.Binary when type.Length is null or < 1:
					StringBuilder.Append("BINARY");
					break;
					
				case DataType.Binary:
					StringBuilder.Append(CultureInfo.InvariantCulture, $"BINARY({type.Length})");
					break;
					
				case DataType.VarBinary when type.Length is null or > 32_765:
					StringBuilder.Append("BLOB");
					break;
					
				case DataType.VarBinary:
					StringBuilder.Append(CultureInfo.InvariantCulture, $"VARBINARY({type.Length})");
					break;
				default:
					base.BuildDataTypeFromDataType(type, forCreateTable, canBeNull);
					break;
			}
			
		}
	}
}
