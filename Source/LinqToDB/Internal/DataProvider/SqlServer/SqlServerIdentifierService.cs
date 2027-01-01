using System;

namespace LinqToDB.Internal.DataProvider.SqlServer
{
	/// <summary>
	/// SQL Server caps a name at 128 UTF-16 code units and compares names by the database collation.
	/// </summary>
	public sealed class SqlServerIdentifierService() : IdentifierServiceSimple(128)
	{
		public override StringComparer AliasComparer => SqlServerAliasComparer.Instance;
	}
}
