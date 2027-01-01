using System;

using LinqToDB.Internal.DataProvider.SqlServer;

namespace LinqToDB.Internal.DataProvider.SqlCe
{
	/// <summary>
	/// SQL CE caps a name at 128 UTF-16 code units and compares names the way SQL Server does.
	/// </summary>
	public sealed class SqlCeIdentifierService() : IdentifierServiceSimple(128)
	{
		public override StringComparer AliasComparer => SqlServerAliasComparer.Instance;
	}
}
