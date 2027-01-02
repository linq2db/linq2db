using LinqToDB.Internal.SqlProvider;

namespace LinqToDB.Internal.DataProvider.PostgreSQL
{
	public class PostgreSQL15SqlOptimizer : PostgreSQLSqlOptimizer
	{
		public PostgreSQL15SqlOptimizer(SqlProviderFlags sqlProviderFlags) : base(sqlProviderFlags)
		{
		}

		public override SqlExpressionConvertVisitor CreateConvertVisitor(bool allowModify)
		{
			return new PostgreSQL15SqlExpressionConvertVisitor(allowModify);
		}
	}
}
