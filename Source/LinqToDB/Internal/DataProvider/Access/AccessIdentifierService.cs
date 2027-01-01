using System;

using LinqToDB.Internal.DataProvider.SqlServer;

namespace LinqToDB.Internal.DataProvider.Access
{
	/// <summary>
	/// Jet and ACE both cap a table or field name at 64 characters and compare names the way SQL Server does.
	/// </summary>
	public sealed class AccessIdentifierService() : IdentifierServiceSimple(64)
	{
		public override StringComparer AliasComparer => SqlServerAliasComparer.Instance;
	}
}
