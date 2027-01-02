using LinqToDB.Internal.SqlProvider;

namespace LinqToDB.Internal.DataProvider.Firebird
{
	public class Firebird4SqlOptimizer : Firebird3SqlOptimizer
	{
		public Firebird4SqlOptimizer(SqlProviderFlags sqlProviderFlags) : base(sqlProviderFlags)
		{
		}

		public override SqlExpressionConvertVisitor CreateConvertVisitor(bool allowModify)
		{
			return new Firebird4SqlExpressionConvertVisitor(allowModify);
		}
	}
}
