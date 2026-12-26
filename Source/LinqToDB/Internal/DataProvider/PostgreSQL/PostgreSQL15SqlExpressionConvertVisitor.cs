namespace LinqToDB.Internal.DataProvider.PostgreSQL
{
	public class PostgreSQL15SqlExpressionConvertVisitor : PostgreSQLSqlExpressionConvertVisitor
	{
		public PostgreSQL15SqlExpressionConvertVisitor(bool allowModify) : base(allowModify)
		{
		}

		protected override bool IsLeadLagSameTypeRequired => false;
	}
}
