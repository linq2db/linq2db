using System;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text;

using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.DataProvider.Informix;
using LinqToDB.Internal.DataProvider.MySql;
using LinqToDB.Internal.DataProvider.Oracle;
using LinqToDB.Internal.DataProvider.PostgreSQL;

using NUnit.Framework;

using Shouldly;

namespace Tests.Infrastructure
{
	[TestFixture]
	public class IdentifierServiceTests : TestBase
	{
		// 40 Japanese characters: 40 chars fits a 63 *character* limit, 120 bytes busts a 63 *byte* one
		const string Japanese40 = "あいうえおかきくけこさしすせそたちつてとなにぬねのはひふへほまみむめもやゆよらり";

		[Test]
		public void CharacterLimit_CountsCharacters()
		{
			var service = new IdentifierServiceSimple(63);

			service
				.IsFit(IdentifierKind.Alias, Japanese40, out var sizeDecrement)
				.ShouldBeTrue();

			sizeDecrement.ShouldBeNull();
		}

		[Test]
		public void ByteLimit_CountsUtf8Bytes()
		{
			var service = new IdentifierServiceSimple(63, IdentifierLengthUnit.Utf8Bytes);

			// 40 characters is under the limit, 120 bytes is not
			service
				.IsFit(IdentifierKind.Alias, Japanese40, out var sizeDecrement)
				.ShouldBeFalse();

			sizeDecrement.ShouldNotBeNull();

			// sizeDecrement is a count of characters to drop, and what is left has to fit
			var kept = Japanese40.Length - sizeDecrement!.Value;

			Encoding.UTF8
				.GetByteCount(Japanese40.ToCharArray(), 0, kept)
				.ShouldBeLessThanOrEqualTo(63);
		}

		[Test]
		public void ByteLimit_TwoBytesPerCharacter()
		{
			// Japanese is three bytes per character; accented Latin is two, which is a separate
			// boundary for the byte arithmetic - 40 characters is 80 bytes, so more characters
			// survive a 63-byte limit than they would in a three-byte script.
			var twoByte = new string('é', 40);
			var service = new IdentifierServiceSimple(63, IdentifierLengthUnit.Utf8Bytes);

			service
				.IsFit(IdentifierKind.Alias, twoByte, out var sizeDecrement)
				.ShouldBeFalse();

			var kept = twoByte.Length - sizeDecrement!.Value;

			kept.ShouldBe(31);

			Encoding.UTF8
				.GetByteCount(twoByte.ToCharArray(), 0, kept)
				.ShouldBeLessThanOrEqualTo(63);
		}

		[Test]
		public void ByteLimit_AsciiBehavesLikeCharacterLimit()
		{
			var ascii   = new string('a', 40);
			var service = new IdentifierServiceSimple(63, IdentifierLengthUnit.Utf8Bytes);

			service
				.IsFit(IdentifierKind.Alias, ascii, out _)
				.ShouldBeTrue();
		}

		[Test]
		public void TruncateIdentifier_ByteLimit_ResultFitsWithHeadroom()
		{
			var service    = new IdentifierServiceSimple(63, IdentifierLengthUnit.Utf8Bytes);
			var truncated  = IdentifiersHelper.TruncateIdentifier(service, IdentifierKind.Alias, Japanese40);

			truncated.Length.ShouldBeLessThan(Japanese40.Length);

			// four units of headroom are reserved for the uniquifying suffix
			Encoding.UTF8
				.GetByteCount(truncated)
				.ShouldBeLessThanOrEqualTo(63 - 4);

			Japanese40.ShouldStartWith(truncated);
		}

		[Test]
		public void TruncateIdentifier_CharacterLimit_TruncatesToLimitLessHeadroom()
		{
			var service    = new IdentifierServiceSimple(63);
			var identifier = new string('a', 100);

			IdentifiersHelper
				.TruncateIdentifier(service, IdentifierKind.Alias, identifier)
				.Length
				.ShouldBe(59);
		}

		[Test]
		public void TruncateIdentifier_NeverSplitsASurrogatePair()
		{
			// 40 astral characters, 4 UTF-8 bytes and 2 UTF-16 chars each
			var identifier = string.Concat(System.Linq.Enumerable.Repeat("\U0001F600", 40));

			foreach (var unit in new[] { IdentifierLengthUnit.Utf16CodeUnits, IdentifierLengthUnit.Utf8Bytes })
			{
				var service   = new IdentifierServiceSimple(63, unit);
				var truncated = IdentifiersHelper.TruncateIdentifier(service, IdentifierKind.Alias, identifier);

				truncated.Length.ShouldBeGreaterThan(0);

				char
					.IsHighSurrogate(truncated[truncated.Length - 1])
					.ShouldBeFalse();
			}
		}

		[Test]
		public void CorrectAlias_KeepsUnicodeLetters()
		{
			new DefaultIdentifierService()
				.CorrectAlias("顧客")
				.ShouldBe("顧客");
		}

		[Test]
		public void CorrectAlias_InformixKeepsAsciiOnly()
		{
			new InformixIdentifierService()
				.CorrectAlias("顧客")
				.ShouldBeEmpty();
		}

		[Test]
		public void UnknownCharset_AliasKeepsAsciiOnly()
		{
			var service = new PostgreSQLIdentifierService()
				.ForCharsets(IdentifierCharsets.Unknown);

			service
				.CorrectAlias("親é")
				.ShouldBeEmpty();

			service
				.CorrectAlias("abc")
				.ShouldBe("abc");
		}

		sealed class CodePageZeroEncoding : UTF8Encoding
		{
			public override int CodePage => 0;
		}

		// A custom encoding without a code page yields one charset per instance, so its service copy is reused.
		[Test]
		public void CodePageZeroEncoding_ReusesServiceCopy()
		{
			var encoding = new CodePageZeroEncoding();
			var service  = new PostgreSQLIdentifierService();

			var first  = service.ForCharsets(IdentifierCharsets.Of(IdentifierCharset.FromEncoding(encoding)));
			var second = service.ForCharsets(IdentifierCharsets.Of(IdentifierCharset.FromEncoding(encoding)));

			second.ShouldBeSameAs(first);
		}

		// TO-35, A-5: an unencodable character is measured once per charset, not by an exception on every alias.
		[Test, NonParallelizable]
		public void CanEncode_ThrowsOncePerCharacter()
		{
			var service = new PostgreSQLIdentifierService()
				.ForCharsets(IdentifierCharsets.Of(IdentifierCharset.FromCodePage(28591)));

			var thread = Environment.CurrentManagedThreadId;
			var thrown = 0;

			void Count(object? sender, FirstChanceExceptionEventArgs e)
			{
				if (e.Exception is EncoderFallbackException && Environment.CurrentManagedThreadId == thread)
					thrown++;
			}

			AppDomain.CurrentDomain.FirstChanceException += Count;

			try
			{
				for (var i = 0; i < 10; i++)
					service
						.CorrectAlias("親x")
						.ShouldBe("x");
			}
			finally
			{
				AppDomain.CurrentDomain.FirstChanceException -= Count;
			}

			thrown.ShouldBeLessThanOrEqualTo(1);
		}

		// TO-36, A-5: a copy made for a code-page-0 encoding does not outlive it.
		[Test, NonParallelizable]
		public void CodePageZeroEncoding_CopyIsCollectable()
		{
			var service = new PostgreSQLIdentifierService();
			var charset = MakeCodePageZeroCopy(service);

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			charset.IsAlive.ShouldBeFalse();
			GC.KeepAlive(service);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference MakeCodePageZeroCopy(IdentifierServiceSimple service)
		{
			var charset = IdentifierCharset.FromEncoding(new CodePageZeroEncoding());

			service.ForCharsets(IdentifierCharsets.Of(charset));

			return new WeakReference(charset);
		}

		// Unknown charset: every non-ASCII character counts four bytes against PostgreSQL's 63.
		[Test]
		public void UnknownCharset_CountsFourBytesPerNonAsciiCharacter()
		{
			var service = new PostgreSQLIdentifierService()
				.ForCharsets(IdentifierCharsets.Unknown);

			service
				.IsFit(IdentifierKind.PrimaryKey, "PK_" + new string('é', 15), out _)
				.ShouldBeTrue();

			service
				.IsFit(IdentifierKind.PrimaryKey, "PK_" + new string('é', 16), out var sizeDecrement)
				.ShouldBeFalse();

			sizeDecrement.ShouldBe(1);
		}

		// Latin-1 is applied strictly: Ā is not representable, so an alias drops it instead of
		// best-fitting it to A, and a name counts it as four bytes.
		[Test]
		public void Latin1Charset_IsStrict()
		{
			var service = new PostgreSQLIdentifierService()
				.ForCharsets(IdentifierCharsets.Of(IdentifierCharset.FromCodePage(28591)));

			service
				.CorrectAlias("Āb")
				.ShouldBe("b");

			service
				.IsFit(IdentifierKind.PrimaryKey, "PK_" + new string('Ā', 15), out _)
				.ShouldBeTrue();

			service
				.IsFit(IdentifierKind.PrimaryKey, "PK_" + new string('Ā', 16), out var unencodableDecrement)
				.ShouldBeFalse();

			unencodableDecrement.ShouldBe(1);

			service
				.IsFit(IdentifierKind.PrimaryKey, "PK_" + new string('é', 70), out var latinDecrement)
				.ShouldBeFalse();

			latinDecrement.ShouldBe(10);
		}

		// Oracle's UTF8 character set is CESU-8: a character outside the BMP takes six bytes.
		[Test]
		public void Cesu8Charset_CountsSixBytesPerSupplementaryCharacter()
		{
			const string Emoji = "\U0001F600";

			var cesu8    = IdentifierCharsets.Of(IdentifierCharset.Cesu8);
			var oracle   = new OracleIdentifierService()
				.ForCharsets(cesu8);
			var oracle11 = new Oracle11IdentifierService()
				.ForCharsets(cesu8);

			oracle
				.IsFit(IdentifierKind.Alias, string.Concat(System.Linq.Enumerable.Repeat(Emoji, 10)), out _)
				.ShouldBeTrue();

			oracle11
				.IsFit(IdentifierKind.Alias, string.Concat(System.Linq.Enumerable.Repeat(Emoji, 5)), out _)
				.ShouldBeTrue();

			oracle11
				.IsFit(IdentifierKind.Alias, string.Concat(System.Linq.Enumerable.Repeat(Emoji, 6)), out var sizeDecrement)
				.ShouldBeFalse();

			sizeDecrement.ShouldBe(2);
		}

		// MySQL caps an object name at 64 characters but an alias at 255.
		[Test]
		public void MySql_AliasLimitIsWiderThanObjectLimit()
		{
			var service = new MySqlIdentifierService();
			var name    = new string('a', 200);

			service
				.IsFit(IdentifierKind.Alias, name, out _)
				.ShouldBeTrue();

			service
				.IsFit(IdentifierKind.Table, name, out _)
				.ShouldBeFalse();
		}
	}
}
