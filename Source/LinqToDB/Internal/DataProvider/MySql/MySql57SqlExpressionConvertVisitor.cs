using LinqToDB.Internal.SqlQuery;

namespace LinqToDB.Internal.DataProvider.MySql
{
	public class MySql57SqlExpressionConvertVisitor : MySqlSqlExpressionConvertVisitor
	{
		public MySql57SqlExpressionConvertVisitor(bool allowModify) : base(allowModify)
		{
		}

		public override ISqlExpression ConvertSqlFunction(SqlFunction func)
		{
			return func switch
			{
				// LOCATE answers 0 for a NULL start; renamed so the rewrite does not match its own output
				{
					Name: "Locate",
					Parameters: [var substring, var str, var start],
					Type: var type,
				} when start.CanBeNullable(NullabilityContext)
					=> NullWhenArgumentIsNull(type, new SqlFunction(type, "LOCATE", substring, str, start), start),

				_ => base.ConvertSqlFunction(func),
			};
		}
	}
}
