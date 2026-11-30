using System;
using System.Linq;

using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.DataProvider.DB2;
using LinqToDB.Internal.DataProvider.Firebird;
using LinqToDB.Internal.DataProvider.Informix;
using LinqToDB.Internal.DataProvider.Oracle;
using LinqToDB.Internal.DataProvider.PostgreSQL;
using LinqToDB.Internal.DataProvider.Sybase;

using NUnit.Framework;

using Shouldly;

namespace Tests.Infrastructure
{
	// Pins each detector's charset-name table. The expected charset of a code page is computed the way the product
	// computes it (a strict GetEncoding that may be unavailable in this process), so the cases pin the table, not the
	// process' encoding state.
	[TestFixture]
	public class IdentifierCharsetMappingTests : TestBase
	{
		const int Unicode = -1;
		const int Cesu8   = -2;
		const int Unknown = 0;

		static IdentifierCharset Expected(int codePage, IdentifierCharsetSubset subset = IdentifierCharsetSubset.None) => codePage switch
		{
			Unicode => IdentifierCharset.Unicode,
			Cesu8   => IdentifierCharset.Cesu8,
			Unknown => IdentifierCharset.Unknown,
			_       => IdentifierCharset.FromCodePage(codePage, subset),
		};

		[TestCase("UTF8",       Unicode)]
		[TestCase("SQL_ASCII",  Unicode)]
		[TestCase("LATIN1",     28591)]
		[TestCase("LATIN2",     28592)]
		[TestCase("LATIN3",     28593)]
		[TestCase("LATIN4",     28594)]
		[TestCase("LATIN5",     28599)]
		[TestCase("LATIN7",     28603)]
		[TestCase("LATIN9",     28605)]
		[TestCase("ISO_8859_5", 28595)]
		[TestCase("ISO_8859_6", 28596)]
		[TestCase("ISO_8859_7", 28597)]
		[TestCase("ISO_8859_8", 28598)]
		[TestCase("WIN866",     866)]
		[TestCase("WIN874",     874)]
		[TestCase("WIN1250",    1250)]
		[TestCase("WIN1251",    1251)]
		[TestCase("WIN1252",    1252)]
		[TestCase("WIN1253",    1253)]
		[TestCase("WIN1254",    1254)]
		[TestCase("WIN1255",    1255)]
		[TestCase("WIN1256",    1256)]
		[TestCase("WIN1257",    1257)]
		[TestCase("WIN1258",    1258)]
		[TestCase("KOI8R",      20866)]
		[TestCase("KOI8U",      21866)]
		[TestCase("EUC_JP",     51932, IdentifierCharsetSubset.JisX0208Euc)]
		[TestCase("EUC_KR",     51949)]
		[TestCase("EUC_CN",     936,   IdentifierCharsetSubset.Gb2312)]
		[TestCase("LATIN6",     Unknown)]
		[TestCase(null,         Unknown)]
		public void PostgreSQL(string? name, int codePage, IdentifierCharsetSubset subset = IdentifierCharsetSubset.None)
		{
			PostgreSQLProviderDetector
				.MapIdentifierCharset(name)
				.ShouldBe(Expected(codePage, subset));
		}

		[TestCase("AL32UTF8",      Unicode)]
		[TestCase("UTF8",          Cesu8)]
		[TestCase("US7ASCII",      20127)]
		[TestCase("WE8ISO8859P1",  28591)]
		[TestCase("WE8ISO8859P15", 28605)]
		[TestCase("WE8MSWIN1252",  1252)]
		[TestCase("EE8MSWIN1250",  1250)]
		[TestCase("CL8MSWIN1251",  1251)]
		[TestCase("AR8MSWIN1256",  1256)]
		[TestCase("JA16SJIS",      932,   IdentifierCharsetSubset.JisX0208ShiftJis)]
		[TestCase("ZHS16GBK",      936)]
		[TestCase("KO16MSWIN949",  949)]
		[TestCase("ZHT16MSWIN950", 950)]
		[TestCase("ZHS32GB18030",  54936)]
		[TestCase("WE8DEC",        Unknown)]
		public void Oracle(string? name, int codePage, IdentifierCharsetSubset subset = IdentifierCharsetSubset.None)
		{
			OracleProviderDetector
				.MapIdentifierCharset(name)
				.ShouldBe(Expected(codePage, subset));
		}

		[TestCase("UTF8",        Unicode)]
		[TestCase("UNICODE_FSS", Unicode)]
		[TestCase("NONE",        Unknown)]
		[TestCase("ASCII",       20127)]
		[TestCase("ISO8859_1",   28591)]
		[TestCase("ISO8859_2",   28592)]
		[TestCase("ISO8859_3",   28593)]
		[TestCase("ISO8859_4",   28594)]
		[TestCase("ISO8859_5",   28595)]
		[TestCase("ISO8859_6",   28596)]
		[TestCase("ISO8859_7",   28597)]
		[TestCase("ISO8859_8",   28598)]
		[TestCase("ISO8859_9",   28599)]
		[TestCase("WIN1250",     1250)]
		[TestCase("WIN1251",     1251)]
		[TestCase("WIN1252",     1252)]
		[TestCase("WIN1253",     1253)]
		[TestCase("WIN1254",     1254)]
		[TestCase("WIN1255",     1255)]
		[TestCase("WIN1256",     1256)]
		[TestCase("WIN1257",     1257)]
		[TestCase("WIN1258",     1258)]
		[TestCase("SJIS_0208",   932, IdentifierCharsetSubset.JisX0208ShiftJis)]
		[TestCase("KOI8R",       20866)]
		[TestCase("KOI8U",       21866)]
		[TestCase("OCTETS",      Unknown)]
		public void Firebird(string? name, int codePage, IdentifierCharsetSubset subset = IdentifierCharsetSubset.None)
		{
			FirebirdProviderDetector
				.MapIdentifierCharset(name)
				.ShouldBe(Expected(codePage, subset));
		}

		[TestCase("1208", Unicode)]
		[TestCase("1200", Unicode)]
		[TestCase("819",  28591)]
		[TestCase("912",  28592)]
		[TestCase("915",  28595)]
		[TestCase("813",  28597)]
		[TestCase("916",  28598)]
		[TestCase("920",  28599)]
		[TestCase("923",  28605)]
		[TestCase("943",  932,   IdentifierCharsetSubset.JisX0208ShiftJis)]
		[TestCase("954",  51932, IdentifierCharsetSubset.JisX0208Euc)]
		[TestCase("970",  51949)]
		[TestCase("1363", 949)]
		[TestCase("1386", 936)]
		[TestCase("1252", 1252)]
		[TestCase("932",  932,   IdentifierCharsetSubset.JisX0208ShiftJis)]
		[TestCase("950",  950,   IdentifierCharsetSubset.Big5)]
		[TestCase("0",    Unknown)]
		[TestCase("x",    Unknown)]
		public void DB2(string? codePage, int expected, IdentifierCharsetSubset subset = IdentifierCharsetSubset.None)
		{
			DB2ProviderDetector
				.MapIdentifierCharset(codePage)
				.ShouldBe(Expected(expected, subset));
		}

		[TestCase("utf8",    Unicode)]
		[TestCase("iso_1",   28591)]
		[TestCase("iso15",   28605)]
		[TestCase("cp1250",  1250)]
		[TestCase("cp1251",  1251)]
		[TestCase("cp1252",  1252)]
		[TestCase("cp437",   437)]
		[TestCase("cp850",   850)]
		[TestCase("cp866",   866)]
		[TestCase("sjis",    932,   IdentifierCharsetSubset.JisX0208ShiftJis)]
		[TestCase("gb18030", 54936)]
		[TestCase("big5",    950,   IdentifierCharsetSubset.Big5)]
		[TestCase("koi8",    20866)]
		[TestCase("ascii_8", 20127)]
		[TestCase("ascii",   20127)]
		[TestCase("roman8",  Unknown)]
		public void Sybase(string? name, int codePage, IdentifierCharsetSubset subset = IdentifierCharsetSubset.None)
		{
			SybaseProviderDetector
				.MapIdentifierCharset(name)
				.ShouldBe(Expected(codePage, subset));
		}

		[TestCase("en_US.819",   28591)]
		[TestCase("en_US.utf8",  Unicode)]
		[TestCase("en_US.57372", Unicode)]
		[TestCase("de_DE.1252",  1252)]
		[TestCase("cs_CZ.1250",  1250)]
		[TestCase("ru_RU.1251",  1251)]
		[TestCase("ja_JP.932",   932, IdentifierCharsetSubset.JisX0208ShiftJis)]
		[TestCase("zh_CN.936",   936)]
		[TestCase("zh_TW.950",   950, IdentifierCharsetSubset.Big5)]
		[TestCase("en_US",       Unknown)]
		public void Informix(string? locale, int codePage, IdentifierCharsetSubset subset = IdentifierCharsetSubset.None)
		{
			InformixProviderDetector
				.MapIdentifierCharset(locale)
				.ShouldBe(Expected(codePage, subset));
		}

		static byte[] Bytes(string hex)
		{
			var bytes = new byte[hex.Length / 2];

			for (var i = 0; i < bytes.Length; i++)
				bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);

			return bytes;
		}

		// TO-44(a), A-7: the subset byte rules at every range edge, as adjacent pairs, and the lead / trail / length rules.
		// Written from the plan's ranges, not from the implementation's table; no code page is needed.
		[TestCase(IdentifierCharsetSubset.Gb2312, "A1A1", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A1FE", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A1A0", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A1FF", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A2B0", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A2B1", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A2E2", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A2E3", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A2E4", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A2E5", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A2EE", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A2EF", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A2F0", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A2F1", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A2FC", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A2FD", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A3A1", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A3FE", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A4A1", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A4F3", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A4F4", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A5A1", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A5F6", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A5F7", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A6A1", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A6B8", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A6B9", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A6C0", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A6C1", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A6D8", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A6D9", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A7A1", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A7C1", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A7C2", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A7D0", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A7D1", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A7F1", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A7F2", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A8A1", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A8BA", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A8BB", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A8C4", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A8C5", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A8E9", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A8EA", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A9A3", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A9A4", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A9EF", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "A9F0", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "AAA1", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "AFFE", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "B0A1", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "B0A0", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "F7FE", true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "F7FF", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "F8A1", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "8283", false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "41",   true)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "80",   false)]
		[TestCase(IdentifierCharsetSubset.Gb2312, "B0A1A1", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "8EA1", true)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "8EDF", true)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "8EA0", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "8EE0", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "A1A1", true)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "A8FE", true)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "A9A1", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "ADA1", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "AFFE", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "B0A1", true)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "F4FE", true)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "F5A1", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "FCF1", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "A4A0", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "A4FF", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "A448", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "41",   true)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "B1",   false)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "80",   false)]
		[TestCase(IdentifierCharsetSubset.JisX0208Euc, "8FA1A1", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "8140", true)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "849F", true)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "8540", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "8740", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "8840", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "889F", true)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "9065", true)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "EA9F", true)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "EB40", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "ED40", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "FA40", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "BFC6", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "903F", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "907F", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "90FD", false)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "41",   true)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "A1",   true)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "B1",   true)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "DF",   true)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "A0",   false)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "E0",   false)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "80",   false)]
		[TestCase(IdentifierCharsetSubset.JisX0208ShiftJis, "889F9F", false)]
		[TestCase(IdentifierCharsetSubset.Big5, "A140", true)]
		[TestCase(IdentifierCharsetSubset.Big5, "A13F", false)]
		[TestCase(IdentifierCharsetSubset.Big5, "A17F", false)]
		[TestCase(IdentifierCharsetSubset.Big5, "A3BF", true)]
		[TestCase(IdentifierCharsetSubset.Big5, "A3C0", false)]
		[TestCase(IdentifierCharsetSubset.Big5, "A3E1", false)]
		[TestCase(IdentifierCharsetSubset.Big5, "A3FE", false)]
		[TestCase(IdentifierCharsetSubset.Big5, "A440", true)]
		[TestCase(IdentifierCharsetSubset.Big5, "A448", true)]
		[TestCase(IdentifierCharsetSubset.Big5, "C67E", true)]
		[TestCase(IdentifierCharsetSubset.Big5, "C6A1", false)]
		[TestCase(IdentifierCharsetSubset.Big5, "C8FE", false)]
		[TestCase(IdentifierCharsetSubset.Big5, "C940", true)]
		[TestCase(IdentifierCharsetSubset.Big5, "F9D5", true)]
		[TestCase(IdentifierCharsetSubset.Big5, "F9D6", false)]
		[TestCase(IdentifierCharsetSubset.Big5, "41",   true)]
		[TestCase(IdentifierCharsetSubset.Big5, "A4",   false)]
		[TestCase(IdentifierCharsetSubset.Big5, "A44041", false)]
		[TestCase(IdentifierCharsetSubset.None, "FFFF", true)]
		[TestCase(IdentifierCharsetSubset.None, "80",   true)]
		public void IsInSubset_Bytes(IdentifierCharsetSubset subset, string hex, bool expected)
		{
			var bytes = Bytes(hex);

			IdentifierCharset
				.IsInSubset(subset, bytes, bytes.Length)
				.ShouldBe(expected);
		}

		// TO-44(c), A-7: the public members' degenerate inputs.
		[Test]
		public void IsInSubset_Arguments()
		{
			IdentifierCharset
				.IsInSubset(IdentifierCharsetSubset.Gb2312, Bytes("8283"), 0)
				.ShouldBeTrue();

			IdentifierCharset
				.IsInSubset(IdentifierCharsetSubset.None, Bytes("8283"), 2)
				.ShouldBeTrue();

			Assert.That(() => IdentifierCharset.IsInSubset(IdentifierCharsetSubset.Gb2312, null!, 0), Throws.ArgumentNullException);
			Assert.That(() => IdentifierCharset.IsInSubset(IdentifierCharsetSubset.Gb2312, Bytes("A1A1"), -1), Throws.TypeOf<ArgumentOutOfRangeException>());
			Assert.That(() => IdentifierCharset.IsInSubset(IdentifierCharsetSubset.Gb2312, Bytes("A1A1"), 3), Throws.TypeOf<ArgumentOutOfRangeException>());
			Assert.That(() => IdentifierCharset.IsInSubset((IdentifierCharsetSubset)99, Bytes("A1A1"), 2), Throws.TypeOf<ArgumentOutOfRangeException>());
		}

		[Test]
		public void FromCodePageSubset_Arguments()
		{
			IdentifierCharset
				.FromCodePage(936, IdentifierCharsetSubset.None)
				.ShouldBe(IdentifierCharset.FromCodePage(936));

			IdentifierCharset
				.FromCodePage(65001, IdentifierCharsetSubset.Gb2312)
				.ShouldBe(IdentifierCharset.Unicode);

			IdentifierCharset
				.FromCodePage(0, IdentifierCharsetSubset.Gb2312)
				.ShouldBe(IdentifierCharset.Unknown);

			// the subset is validated before the code page is resolved: same throw for a loading and an unloadable page
			Assert.That(() => IdentifierCharset.FromCodePage(28591, (IdentifierCharsetSubset)99), Throws.TypeOf<ArgumentOutOfRangeException>());
			Assert.That(() => IdentifierCharset.FromCodePage(99999, (IdentifierCharsetSubset)99), Throws.TypeOf<ArgumentOutOfRangeException>());
		}

		// TO-44(b), A-7: characters through the public routes. Where the base code page cannot load (net8+ without a
		// registered code-pages provider) the subset charset is Unknown and every non-ASCII character is dropped.
		[TestCase(936,   IdentifierCharsetSubset.Gb2312,           "人", "們")]
		[TestCase(936,   IdentifierCharsetSubset.Gb2312,           "人", "ɑ")]
		[TestCase(51932, IdentifierCharsetSubset.JisX0208Euc,      "親", "髙")]
		[TestCase(51932, IdentifierCharsetSubset.JisX0208Euc,      "ｱ",  "髙")]
		[TestCase(932,   IdentifierCharsetSubset.JisX0208ShiftJis, "親", "髙")]
		[TestCase(932,   IdentifierCharsetSubset.JisX0208ShiftJis, "ｱ",  "髙")]
		[TestCase(950,   IdentifierCharsetSubset.Big5,             "人", "碁")]
		public void Subset_Characters(int codePage, IdentifierCharsetSubset subset, string kept, string dropped)
		{
			var charset = IdentifierCharset.FromCodePage(codePage, subset);
			var plain   = IdentifierCharset.FromCodePage(codePage);
			var service = new PostgreSQLIdentifierService()
				.ForCharsets(IdentifierCharsets.Of(charset));

			if (plain == IdentifierCharset.Unknown)
			{
				charset.ShouldBe(IdentifierCharset.Unknown);

				service
					.CorrectAlias(kept + dropped + "x")
					.ShouldBe("x");

				return;
			}

			charset.ShouldNotBe(plain);

			service
				.CorrectAlias(kept + dropped + "x")
				.ShouldBe(kept + "x");

			new PostgreSQLIdentifierService()
				.ForCharsets(IdentifierCharsets.Of(plain))
				.CorrectAlias(kept + dropped + "x")
				.ShouldBe(kept + dropped + "x");
		}

		// TO-44(b), A-7: a character outside the subset counts 4 bytes - 16 of them overflow a 63-byte name that the plain
		// code page (2 bytes each) fits.
		[TestCase(932,   IdentifierCharsetSubset.JisX0208ShiftJis, "①")]
		[TestCase(51932, IdentifierCharsetSubset.JisX0208Euc,      "①")]
		[TestCase(936,   IdentifierCharsetSubset.Gb2312,           "ⅰ")]
		[TestCase(950,   IdentifierCharsetSubset.Big5,             "碁")]
		public void Subset_RejectedCharacterCountsFourBytes(int codePage, IdentifierCharsetSubset subset, string rejected)
		{
			var plain = IdentifierCharset.FromCodePage(codePage);

			if (plain == IdentifierCharset.Unknown)
				return;

			var name = "PK_" + string.Concat(Enumerable.Repeat(rejected, 16));

			new PostgreSQLIdentifierService()
				.ForCharsets(IdentifierCharsets.Of(plain))
				.IsFit(IdentifierKind.PrimaryKey, name, out _)
				.ShouldBeTrue();

			new PostgreSQLIdentifierService()
				.ForCharsets(IdentifierCharsets.Of(IdentifierCharset.FromCodePage(codePage, subset)))
				.IsFit(IdentifierKind.PrimaryKey, name, out _)
				.ShouldBeFalse();
		}
	}
}
