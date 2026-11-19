using System.Linq;

using LinqToDB;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	/// <summary>
	/// A value written as a string literal must reach the database unchanged. T-SQL documents a backslash directly before a
	/// line break inside a string constant as a line continuation, which drops both characters.
	/// </summary>
	[TestFixture]
	public class InlinedStringLiteralTests : TestBase
	{
		[Test]
		public void BackslashBeforeLineBreakRoundTrips(
			[DataSources] string context,
			[Values("fin\\\r\nance", "fin\\\nance", "fin\\\rance", "bob\\\n", "a\\\\\r\nb")] string value)
		{
			using var db = GetDataContext(context);

			db
				.Select(() => Sql.ToSql(value))
				.ShouldBe(value);
		}

		// a split literal is a concatenation, which SQL Server truncates at 4000 characters unless an operand is max-typed
		// Access ODBC: System.Data.Odbc's OdbcDataReader.internalGetString spins at full CPU reading the 5000-character value;
		// Access Jet OleDb returns the value cut short; Oracle 11 refuses a 5000-character literal (ORA-01460)
		[Test]
		public void LongValueWithBackslashBeforeLineBreakRoundTrips([DataSources(TestProvName.AllAccessOdbc, ProviderName.AccessJetOleDb, TestProvName.AllOracle11)] string context)
		{
			using var db = GetDataContext(context);

			var value = new string('x', 5000) + "\\\r\n" + new string('y', 10);

			db
				.Select(() => Sql.ToSql(value))
				.ShouldBe(value);
		}

		[Test]
		public void BackslashBeforeLineBreakInListMatchesOnlyItself([DataSources] string context)
		{
			using var db = GetDataContext(context);

			// FirstName "John" exists in the shared Person data; the altered literal must not match it
			string[] names = ["Jo\\\r\nhn"];

			db.Person
				.Count(p => names.Contains(p.FirstName))
				.ShouldBe(0);
		}

		[Test]
		public void QuoteAndBackslashCharRoundTrip([DataSources] string context, [Values('\\', '\'')] char value)
		{
			using var db = GetDataContext(context);

			db
				.Select(() => Sql.ToSql(value))
				.ShouldBe(value);
		}

		// SQLite joined with + (numeric addition); both nested one char()/chr() per NUL past their expression depth limit
		[Test]
		public void NulRoundTrips([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context, [Values(1, 2000)] int count)
		{
			using var db = GetDataContext(context);

			var value = "a" + new string('\0', count) + "b";

			db
				.Select(() => Sql.ToSql(value))
				.ShouldBe(value);
		}
	}
}
