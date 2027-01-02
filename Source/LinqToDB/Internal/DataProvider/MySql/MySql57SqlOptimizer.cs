using LinqToDB.Internal.SqlProvider;

namespace LinqToDB.Internal.DataProvider.MySql
{
	/// <summary>
	/// MySQL 5.7 needs its own convert visitor.
	/// </summary>
	/// <remarks>
	/// A subclass rather than a version parameter, for the reason given on <see cref="MariaDBSqlOptimizer"/>.
	/// </remarks>
	public class MySql57SqlOptimizer : MySqlSqlOptimizer
	{
		public MySql57SqlOptimizer(SqlProviderFlags sqlProviderFlags) : base(sqlProviderFlags)
		{
		}

		public override SqlExpressionConvertVisitor CreateConvertVisitor(bool allowModify)
		{
			return new MySql57SqlExpressionConvertVisitor(allowModify);
		}
	}
}
