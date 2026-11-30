namespace LinqToDB.Internal.DataProvider
{
	/// <summary>
	/// Limit assumed when a provider declares none, and by a remote client that cannot recreate the
	/// server's service: 128 UTF-16 code units.
	/// </summary>
	public sealed class DefaultIdentifierService() : IdentifierServiceSimple(128);
}
