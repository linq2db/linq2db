using System;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;

using LinqToDB;
using LinqToDB.Mapping;
using LinqToDB.Remote;

using NUnit.Framework;

using Shouldly;

namespace Tests.AST
{
	// what a remote client does with the server's response: the response is written by a server the client may not
	// control, so nothing in it may make the client allocate, load or construct more than the response itself carries
	[TestFixture]
	public class RemoteResponseTests : TestBase
	{
		static readonly Type _serializer = typeof(DataOptions).Assembly.GetType("LinqToDB.Internal.Remote.LinqServiceSerializer", throwOnError: true)!;

		static MappingSchema SerializationSchema =>
			(MappingSchema)typeof(DataOptions).Assembly.GetType("LinqToDB.Internal.Remote.SerializationMappingSchema", throwOnError: true)!
				.GetField("Instance")!.GetValue(null)!;

		static string SerializeResult(LinqServiceResult result)
			=> (string)_serializer.GetMethod("Serialize", [typeof(MappingSchema), typeof(LinqServiceResult)])!.Invoke(null, [SerializationSchema, result])!;

		static LinqServiceResult DeserializeResult(string text, MappingSchema? contextSchema = null)
		{
			try
			{
				return (LinqServiceResult)_serializer.GetMethod("DeserializeResult")!.Invoke(null, [SerializationSchema, contextSchema ?? MappingSchema.Default, new DataOptions(), text])!;
			}
			catch (TargetInvocationException ex)
			{
				ExceptionDispatchInfo.Capture(ex.InnerException!).Throw();
				throw;
			}
		}

		static LinqServiceResult SmallResult(string fieldName = "Id") => new()
		{
			FieldCount = 2,
			RowCount   = 2,
			QueryID    = new Guid("8d5b7c1e-0d6a-4c4e-9a43-3f0e2b1d5a77"),
			FieldNames = [fieldName, "Name"],
			FieldTypes = [typeof(int), typeof(string)],
			Data       = [["1", "one"], ["2", null]],
		};

		// the header's first two numbers are the field and row counts
		static string WithCounts(string text, string fieldCount, string rowCount)
		{
			var newline = text.IndexOf('\n', StringComparison.Ordinal);
			var tokens  = text.Substring(0, newline).TrimStart(' ').Split(' ');

			tokens.Length.ShouldBe(3);

			return new StringBuilder()
				.Append(' ').Append(string.Join(" ", fieldCount, rowCount, tokens[2]))
				.Append(text, newline, text.Length - newline)
				.ToString();
		}

		[Test]
		public void WellFormedResponseIsReadAsWritten()
		{
			var expected = SmallResult();
			var result   = DeserializeResult(SerializeResult(expected));

			result.FieldCount.ShouldBe(expected.FieldCount);
			result.RowCount  .ShouldBe(expected.RowCount);
			result.QueryID   .ShouldBe(expected.QueryID);
			result.FieldNames.ShouldBe(expected.FieldNames);
			result.FieldTypes.ShouldBe(expected.FieldTypes);
			result.Data.Count.ShouldBe(2);
			result.Data[0]   .ShouldBe(expected.Data[0]);
			result.Data[1]   .ShouldBe(expected.Data[1]);
		}

		static readonly (string FieldCount, string RowCount)[] _malformedCounts =
		[
			("2000000000", "2"),
			("2", "2000000000"),
			("-1", "2"),
			("2", "-1"),
			// wraps to a small positive int when read without an overflow check
			("4294967298", "2"),
			("2", "4294967298"),
		];

		// a count the response text cannot hold is refused before anything is allocated by it
		[Test]
		public void ResponseCountsBeyondItsTextAreRefused([ValueSource(nameof(_malformedCounts))] (string FieldCount, string RowCount) counts)
		{
			var text = WithCounts(SerializeResult(SmallResult()), counts.FieldCount, counts.RowCount);

#if NET
			var allocated = GC.GetAllocatedBytesForCurrentThread();
#endif

			Shouldly.Should.Throw<LinqToDBException>(() => DeserializeResult(text))
				.Message.ShouldContain("Malformed remote response");

#if NET
			(GC.GetAllocatedBytesForCurrentThread() - allocated).ShouldBeLessThan(1024L * 1024);
#endif
		}

		// each count fits the text, their product does not: every cell takes at least one character
		[Test]
		public void ResponseCellCountBeyondItsTextIsRefused()
		{
			var text = WithCounts(SerializeResult(SmallResult(new string('x', 10_000))), "1000", "1000");

			Shouldly.Should.Throw<LinqToDBException>(() => DeserializeResult(text))
				.Message.ShouldContain("Malformed remote response");
		}
	}
}
