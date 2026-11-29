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

		static IdentifierCharset Expected(int codePage) => codePage switch
		{
			Unicode => IdentifierCharset.Unicode,
			Cesu8   => IdentifierCharset.Cesu8,
			Unknown => IdentifierCharset.Unknown,
			_       => IdentifierCharset.FromCodePage(codePage),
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
		[TestCase("EUC_JP",     51932)]
		[TestCase("EUC_KR",     51949)]
		[TestCase("EUC_CN",     51936)]
		[TestCase("LATIN6",     Unknown)]
		[TestCase(null,         Unknown)]
		public void PostgreSQL(string? name, int codePage)
		{
			PostgreSQLProviderDetector
				.MapIdentifierCharset(name)
				.ShouldBe(Expected(codePage));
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
		[TestCase("JA16SJIS",      932)]
		[TestCase("ZHS16GBK",      936)]
		[TestCase("KO16MSWIN949",  949)]
		[TestCase("ZHT16MSWIN950", 950)]
		[TestCase("ZHS32GB18030",  54936)]
		[TestCase("WE8DEC",        Unknown)]
		public void Oracle(string? name, int codePage)
		{
			OracleProviderDetector
				.MapIdentifierCharset(name)
				.ShouldBe(Expected(codePage));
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
		[TestCase("SJIS_0208",   932)]
		[TestCase("KOI8R",       20866)]
		[TestCase("KOI8U",       21866)]
		[TestCase("OCTETS",      Unknown)]
		public void Firebird(string? name, int codePage)
		{
			FirebirdProviderDetector
				.MapIdentifierCharset(name)
				.ShouldBe(Expected(codePage));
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
		[TestCase("943",  932)]
		[TestCase("954",  51932)]
		[TestCase("970",  51949)]
		[TestCase("1363", 949)]
		[TestCase("1386", 936)]
		[TestCase("1252", 1252)]
		[TestCase("0",    Unknown)]
		[TestCase("x",    Unknown)]
		public void DB2(string? codePage, int expected)
		{
			DB2ProviderDetector
				.MapIdentifierCharset(codePage)
				.ShouldBe(Expected(expected));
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
		[TestCase("sjis",    932)]
		[TestCase("gb18030", 54936)]
		[TestCase("big5",    950)]
		[TestCase("koi8",    20866)]
		[TestCase("ascii_8", 20127)]
		[TestCase("ascii",   20127)]
		[TestCase("roman8",  Unknown)]
		public void Sybase(string? name, int codePage)
		{
			SybaseProviderDetector
				.MapIdentifierCharset(name)
				.ShouldBe(Expected(codePage));
		}

		[TestCase("en_US.819",   28591)]
		[TestCase("en_US.utf8",  Unicode)]
		[TestCase("en_US.57372", Unicode)]
		[TestCase("de_DE.1252",  1252)]
		[TestCase("cs_CZ.1250",  1250)]
		[TestCase("ru_RU.1251",  1251)]
		[TestCase("ja_JP.932",   932)]
		[TestCase("zh_CN.936",   936)]
		[TestCase("zh_TW.950",   950)]
		[TestCase("en_US",       Unknown)]
		public void Informix(string? locale, int codePage)
		{
			InformixProviderDetector
				.MapIdentifierCharset(locale)
				.ShouldBe(Expected(codePage));
		}
	}
}
