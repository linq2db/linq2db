using System.Globalization;
using System.Text;

using LinqToDB.DataProvider;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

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

		protected override bool BuildJoinType(SqlJoinedTable join, SqlSearchCondition condition)
		{
			switch (join.JoinType)
			{
				case JoinType.CrossApply: StringBuilder.Append("CROSS JOIN LATERAL "); return false;
				case JoinType.OuterApply: StringBuilder.Append("LEFT JOIN LATERAL " ); return true;
			}

			return base.BuildJoinType(join, condition);
		}

		protected override void BuildSqlExtendedFunction(SqlExtendedFunction extendedFunction)
		{
			// The grammar takes only an unsigned literal or a parameter as the argument of NTILE, not even a CAST around the parameter.
			if (extendedFunction is { FunctionName: "NTILE", Arguments: [var argument] })
			{
				var buckets = QueryHelper.UnwrapNullablity(argument.Expression);

				if (buckets is SqlParameterCastExpression parameterCast)
					buckets = parameterCast.Parameter;

				// Raw SQL may be a literal, the server decides.
				if (buckets is not (SqlValue or SqlParameter or SqlExpression or SqlFragment))
					throw new LinqToDBException(ErrorHelper.Error_WindowFunction_NTileArgument);

				if (!ReferenceEquals(buckets, argument.Expression))
				{
					extendedFunction = extendedFunction.WithArguments(
						[new SqlFunctionArgument(buckets, argument.Modifier, argument.Suffix)],
						extendedFunction.ArgumentsNullability);
				}
			}

			base.BuildSqlExtendedFunction(extendedFunction);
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
