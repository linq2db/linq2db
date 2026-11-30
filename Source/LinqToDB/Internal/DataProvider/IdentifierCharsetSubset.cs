namespace LinqToDB.Internal.DataProvider
{
	/// <summary>
	/// The standard character set a database charset is restricted to when the matching .NET code page also encodes vendor
	/// extensions the database rejects. Each member is a rule on the encoded bytes of one encoding form.
	/// </summary>
	public enum IdentifierCharsetSubset
	{
		/// <summary>
		/// No restriction: every character the code page encodes.
		/// </summary>
		None,

		/// <summary>
		/// GB2312 in EUC form (PostgreSQL <c>EUC_CN</c>), applied to code page 936 output: bytes below <c>0x80</c>, and
		/// two-byte cells of GB2312 rows 1-9 and 16-87.
		/// </summary>
		Gb2312,

		/// <summary>
		/// JIS X 0208 in EUC-JP form, applied to code page 51932 output: bytes below <c>0x80</c>, half-width katakana as
		/// <c>0x8E</c> + <c>0xA1</c>-<c>0xDF</c>, and two-byte cells of rows 1-8 and 16-84.
		/// </summary>
		JisX0208Euc,

		/// <summary>
		/// JIS X 0208 in Shift-JIS form, applied to code page 932 output: bytes below <c>0x80</c>, half-width katakana
		/// <c>0xA1</c>-<c>0xDF</c>, and two-byte cells of rows 1-8 and 16-84 (no NEC or IBM extensions).
		/// </summary>
		JisX0208ShiftJis,

		/// <summary>
		/// Big5 without the code page 950 additions: bytes below <c>0x80</c>, and two-byte cells in <c>A140</c>-<c>A3BF</c>,
		/// <c>A440</c>-<c>C67E</c> and <c>C940</c>-<c>F9D5</c>.
		/// </summary>
		Big5,
	}
}
