using LinqToDB;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

using NUnit.Framework;

using Shouldly;

namespace Tests.Infrastructure
{
	[TestFixture]
	public class SelectClauseTests : TestBase
	{
		sealed class Row
		{
			[Column] public int Id { get; set; }
		}

		static SqlTable CreateTable()
		{
			var schema = new MappingSchema();

			return new SqlTable(schema.GetEntityDescriptor(typeof(Row)));
		}

		static SqlField IdOf(SqlTable table) => table.FindFieldByMemberName(nameof(Row.Id))!;

		static SqlFunction Sum(ISqlExpression argument)
			=> new(new DbDataType(typeof(int)), "SUM", isAggregate: true, canBeNull: false, argument);

		static SqlFunction SumOfOne() => Sum(new SqlValue(1));

		static SelectQuery From(params ISqlTableSource[] sources)
		{
			var query = new SelectQuery();

			foreach (var source in sources)
				query.From.Tables.Add(new SqlTableSource(source, null));

			return query;
		}

		static void AddColumns(SelectQuery query, bool reversed, ISqlExpression first, ISqlExpression second)
		{
			query.Select.AddColumn(reversed ? second : first);
			query.Select.AddColumn(reversed ? first : second);
		}

		[Test]
		public void EqualSumsOfTwoSourcesAreTwoColumns([Values] bool reversed)
		{
			var left     = From(CreateTable());
			var right    = From(CreateTable());
			var leftSum  = left.Select.AddColumn(SumOfOne());
			var rightSum = right.Select.AddColumn(SumOfOne());
			var query    = From(left, right);

			AddColumns(query, reversed, leftSum, rightSum);

			query.Select.Columns.Count.ShouldBe(2);
		}

		[Test]
		public void OwnSumAndEqualSumOfSourceAreTwoColumns([Values] bool reversed)
		{
			var source    = From(CreateTable());
			var sourceSum = source.Select.AddColumn(SumOfOne());
			var query     = From(source);

			AddColumns(query, reversed, SumOfOne(), sourceSum);

			query.Select.Columns.Count.ShouldBe(2);
		}

		[Test]
		public void EqualSumsOfOuterFieldAreTwoColumns([Values] bool reversed)
		{
			// The field belongs to neither source: each one sums it over its own rows.
			var outer    = CreateTable();
			var left     = From(CreateTable());
			var right    = From(CreateTable());
			var leftSum  = left.Select.AddColumn(Sum(IdOf(outer)));
			var rightSum = right.Select.AddColumn(Sum(IdOf(outer)));
			var query    = From(left, right);

			AddColumns(query, reversed, leftSum, rightSum);

			query.Select.Columns.Count.ShouldBe(2);
		}

		[Test]
		public void EqualSumsOfFieldInQueryAndInAppliedQueryAreTwoColumns([Values] bool reversed)
		{
			// APPLY: the applied query sums a field of the enclosing query over its own rows.
			var table      = CreateTable();
			var applied    = From(CreateTable());
			var appliedSum = applied.Select.AddColumn(Sum(IdOf(table)));
			var query      = From(table, applied);

			AddColumns(query, reversed, Sum(IdOf(table)), appliedSum);

			query.Select.Columns.Count.ShouldBe(2);
		}

		[Test]
		public void OwnConstantAndEqualConstantOfSourceAreTwoColumns([Values] bool reversed)
		{
			// An outer join makes the source's constant NULL, but not the query's own one.
			var source         = From(CreateTable());
			var sourceConstant = source.Select.AddColumn(new SqlValue(1));
			var query          = From(source);

			AddColumns(query, reversed, new SqlValue(1), sourceConstant);

			query.Select.Columns.Count.ShouldBe(2);
		}

		[Test]
		public void EqualConstantsOfOneSourceAreTwoColumns([Values] bool reversed)
		{
			var source = From(CreateTable());
			var first  = source.Select.AddNewColumn(new SqlValue(1));
			var second = source.Select.AddNewColumn(new SqlValue(1));
			var query  = From(source);

			AddColumns(query, reversed, first, second);

			query.Select.Columns.Count.ShouldBe(2);
		}

		[Test]
		public void EqualSumsOfOneSourceAreOneColumn([Values] bool reversed)
		{
			var source = From(CreateTable());
			var first  = source.Select.AddNewColumn(SumOfOne());
			var second = source.Select.AddNewColumn(SumOfOne());
			var query  = From(source);

			AddColumns(query, reversed, first, second);

			query.Select.Columns.Count.ShouldBe(1);
		}

		[Test]
		public void SumReadAtTwoDepthsIsOneColumn([Values] bool reversed)
		{
			// One reference goes through the wrapper's column, the other one past it.
			var source     = From(CreateTable());
			var sum        = source.Select.AddColumn(SumOfOne());
			var wrapper    = From(source);
			var wrapperSum = wrapper.Select.AddColumn(sum);
			var query      = From(wrapper);

			AddColumns(query, reversed, sum, wrapperSum);

			query.Select.Columns.Count.ShouldBe(1);
		}

		[Test]
		public void SameColumnTwiceIsOneColumn()
		{
			var source = From(CreateTable());
			var sum    = source.Select.AddColumn(SumOfOne());
			var query  = From(source);

			AddColumns(query, false, sum, sum);

			query.Select.Columns.Count.ShouldBe(1);
		}
	}
}
