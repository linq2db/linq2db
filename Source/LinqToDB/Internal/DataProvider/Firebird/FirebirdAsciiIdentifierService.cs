using LinqToDB.DataProvider.Firebird;

namespace LinqToDB.Internal.DataProvider.Firebird
{
	/// <summary>
	/// Keeps aliases ASCII for <see cref="FirebirdIdentifierQuoteMode.None"/>: Firebird reads other letters only
	/// in a delimited name, which that mode never produces.
	/// </summary>
	sealed class FirebirdAsciiIdentifierService(int maxLength, IdentifierLengthUnit unit) : IdentifierServiceSimple(maxLength, unit)
	{
		protected override bool IsIdentifierChar(char c)
			=> c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_';

		public static IIdentifierService ForOptions(IdentifierServiceSimple service, DataOptions options)
			=> options.FindOrDefault(FirebirdOptions.Default).IdentifierQuoteMode == FirebirdIdentifierQuoteMode.None
				? new FirebirdAsciiIdentifierService(service.MaxLength, service.Unit)
				: service;
	}
}
