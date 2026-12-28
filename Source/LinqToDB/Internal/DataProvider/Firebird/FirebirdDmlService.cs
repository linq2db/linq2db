using System;

using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq.Translation;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.Firebird
{
	/// <summary>
	/// Firebird DML mechanics. A truncate-with-identity-reset is the truncate plus a <see cref="SqlRawStatement"/>
	/// (<c>SET GENERATOR GIDENTITY_&lt;table&gt; TO 0</c>). Everything else uses the base scenario, also an identity insert:
	/// its trailing <c>RETURNING &lt;id&gt;</c> is read as a scalar. An OUT parameter stays empty for
	/// <c>INSERT … SELECT … RETURNING</c> since Firebird 5, which returns rows for it.
	/// </summary>
	public sealed class FirebirdDmlService : DmlServiceBase
	{
		protected override bool IsTableNotFoundExceptionCore(Exception exception) => false;

		public override SqlCommandScenario? BuildCommandScenario(SqlStatement statement, SqlProviderFlags flags, ISqlExpressionFactory factory)
		{
			if (statement is SqlTruncateTableStatement { ResetIdentity: true } truncate && truncate.Table!.IdentityFields.Count > 0)
			{
				return new SqlCommandScenario
				{
					Steps =
					[
						new SqlCommandStep { Statement = statement, Kind = SqlStepKind.NonQuery },
						new SqlCommandStep { Statement = new SqlRawStatement(factory.Fragment("SET GENERATOR {0} TO 0", new SqlObjectNameExpression(new SqlObjectName("GIDENTITY_" + truncate.Table.TableName.Name), ConvertType.NameToQueryTable))), Kind = SqlStepKind.NonQuery },
					],
					OutcomeSteps = [0],
				};
			}

			return base.BuildCommandScenario(statement, flags, factory);
		}
	}
}
