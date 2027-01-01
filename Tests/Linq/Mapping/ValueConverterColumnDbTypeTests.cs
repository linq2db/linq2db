using System.Linq;

using LinqToDB;
using LinqToDB.Common;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

using NUnit.Framework;

using Shouldly;

namespace Tests.Mapping
{
	[TestFixture]
	public class ValueConverterColumnDbTypeTests : TestBase
	{
		sealed class Money
		{
			public decimal Amount { get; set; }
		}

		sealed class MoneyToDecimalConverter() : ValueConverter<Money, decimal>(
			m => m.Amount, d => new Money { Amount = d }, false);

		sealed class PriceEntity
		{
			[Column]
			public int Id { get; set; }

			// No explicit DataType: the column's DB type must be resolved from the value converter's
			// provider type (decimal) against the active mapping schema, not from the member type (Money,
			// which has no DB type of its own).
			[Column, ValueConverter(ConverterType = typeof(MoneyToDecimalConverter))]
			public Money Price { get; set; } = null!;
		}

		[Test]
		public void ConverterColumn_ResolvesDbTypeFromProviderType()
		{
			var ms  = new MappingSchema();
			var ed  = ms.GetEntityDescriptor(typeof(PriceEntity));
			var col = ed.Columns.Single(c => c.MemberName == nameof(PriceEntity.Price));

			var dbType = col.GetDbDataType(true);

			// Without the fix this is DataType.Undefined: the type is resolved from Money (the member
			// type), which has no registered DB type, instead of from the converter's provider type.
			Assert.That(dbType.DataType, Is.EqualTo(DataType.Decimal));
		}

		[Test]
		public void ConverterColumn_PropagatesProviderPrecisionAndScale()
		{
			var ms = new MappingSchema();
			// Provider-faithful decimal facets registered on the active schema for the element type.
			ms.SetDataType(typeof(decimal), new SqlDataType(DataType.Decimal, typeof(decimal), 18, 10));

			var ed  = ms.GetEntityDescriptor(typeof(PriceEntity));
			var col = ed.Columns.Single(c => c.MemberName == nameof(PriceEntity.Price));

			var dbType = col.GetDbDataType(true);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(dbType.DataType,  Is.EqualTo(DataType.Decimal));
				Assert.That(dbType.Precision, Is.EqualTo(18));
				Assert.That(dbType.Scale,     Is.EqualTo(10));
			}
		}

		sealed class TimesTenConverter() : ValueConverterFunc<short, short>(
			m => (short)(m * 10), p => (short)(p / 10), false);

		[Table]
		sealed class ShortConvertedRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column, ValueConverter(ConverterType = typeof(TimesTenConverter))]
			public short S { get; set; }
		}

		[ActiveIssue(6545, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}1{1}but was{2}value widened past short",
			Details = "a value compared with the converted short column through int/long is not run through the converter, so Count is 0; measured on all local providers")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6545")]
		public void ValueConvertedShortColumnComparedWithWiderValue([DataSources(true)] string context)
		{
			var data = new[]
			{
				new ShortConvertedRow { Id = 1, S = 3 },
				new ShortConvertedRow { Id = 2, S = 5 },
			};

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(data);

			var asInt   = 3;
			var asLong  = 3L;
			var asShort = (short)3;
			var offset  = 2;

			// control: the value has the column's own type
			tb
				.Count(x => x.S == asShort)
				.ShouldBe(1);

			tb
				.Count(x => x.S == asInt)
				.ShouldBe(1, "value widened past short");

			tb
				.Count(x => x.S == asLong)
				.ShouldBe(1, "value widened past short");

			tb
				.Count(x => x.S < offset + 2)
				.ShouldBe(1, "value widened past short");
		}
	}
}
