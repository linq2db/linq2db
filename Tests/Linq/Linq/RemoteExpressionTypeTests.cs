using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

using LinqToDB;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.Remote;
using LinqToDB.SqlQuery;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	/// <summary>
	/// A typed <see cref="SqlBinaryExpression"/> must keep its <see cref="DbDataType"/> on the remote path and when a visitor
	/// rebuilds it, so the same non-mandatory casts are folded whichever path renders the query.
	/// </summary>
	[TestFixture]
	public class RemoteExpressionTypeTests : TestBase
	{
		[Table]
		sealed class DecimalTable
		{
			[Column, PrimaryKey               ] public int     Id { get; set; }
			[Column(Precision = 10, Scale = 2)] public decimal A  { get; set; }
			[Column(Precision = 10, Scale = 2)] public decimal B  { get; set; }
		}

		[Table]
		sealed class NullableDecimalTable
		{
			[Column, PrimaryKey               ] public int      Id { get; set; }
			[Column(Precision = 10, Scale = 2)] public decimal  A  { get; set; }
			[Column(Precision = 10, Scale = 2)] public decimal? C  { get; set; }
		}

		[Table]
		sealed class IntTable
		{
			[Column, PrimaryKey] public int Id { get; set; }
			[Column            ] public int A  { get; set; }
		}

		// derived from the provider's decimal mapping: ClickHouse has no generic DataType.Decimal type name
		static DbDataType Decimal10_2(MappingSchema mappingSchema) => mappingSchema
			.GetDbDataType(typeof(decimal))
			.WithPrecisionScale(10, 2);

		// typed sum cast to its own type: the cast is redundant and must be folded
		sealed class SameTypeCastBuilder : Sql.IExtensionCallBuilder
		{
			public void Build(Sql.ISqlExtensionBuilder builder)
			{
				var type = Decimal10_2(builder.Mapping);
				var sum  = new SqlBinaryExpression(type, builder.GetExpression(0)!, "+", builder.GetExpression(1)!, Precedence.Additive);

				builder.ResultExpression = new SqlCastExpression(sum, type, null);
			}
		}

		// typed sum cast to the mapping-schema default decimal: the cast changes the type and must be kept
		sealed class DefaultTypeCastBuilder : Sql.IExtensionCallBuilder
		{
			public void Build(Sql.ISqlExtensionBuilder builder)
			{
				var sum = new SqlBinaryExpression(Decimal10_2(builder.Mapping), builder.GetExpression(0)!, "+", builder.GetExpression(1)!, Precedence.Additive);

				builder.ResultExpression = new SqlCastExpression(sum, builder.Mapping.GetDbDataType(typeof(decimal)), null);
			}
		}

		// (a + 1) + 2 typed SmallInt over an int, cast to the default int type: the optimizer folds the literals into a + 3
		sealed class FoldedSumCastBuilder : Sql.IExtensionCallBuilder
		{
			public void Build(Sql.ISqlExtensionBuilder builder)
			{
				var small = new DbDataType(typeof(int), DataType.Int16);
				var inner = new SqlBinaryExpression(small, builder.GetExpression(0)!, "+", new SqlValue(small, 1), Precedence.Additive);
				var outer = new SqlBinaryExpression(small, inner, "+", new SqlValue(small, 2), Precedence.Additive);

				builder.ResultExpression = new SqlCastExpression(outer, builder.Mapping.GetDbDataType(typeof(int)), null);
			}
		}

		// the same without a fold: a + b typed SmallInt, cast to the default int type
		sealed class PlainSumCastBuilder : Sql.IExtensionCallBuilder
		{
			public void Build(Sql.ISqlExtensionBuilder builder)
			{
				var small = new DbDataType(typeof(int), DataType.Int16);
				var sum   = new SqlBinaryExpression(small, builder.GetExpression(0)!, "+", builder.GetExpression(1)!, Precedence.Additive);

				builder.ResultExpression = new SqlCastExpression(sum, builder.Mapping.GetDbDataType(typeof(int)), null);
			}
		}

		// a ^ b typed SmallInt, cast to the default int type: providers that rewrite `^` build a new node
		sealed class XorCastBuilder : Sql.IExtensionCallBuilder
		{
			public void Build(Sql.ISqlExtensionBuilder builder)
			{
				var small = new DbDataType(typeof(int), DataType.Int16);
				var xor   = new SqlBinaryExpression(small, builder.GetExpression(0)!, "^", builder.GetExpression(1)!, Precedence.Bitwise);

				builder.ResultExpression = new SqlCastExpression(xor, builder.Mapping.GetDbDataType(typeof(int)), null);
			}
		}

		// a / b typed SmallInt, cast to the default int type: DuckDB writes an integer `/` as `//`
		sealed class DivideCastBuilder : Sql.IExtensionCallBuilder
		{
			public void Build(Sql.ISqlExtensionBuilder builder)
			{
				var small    = new DbDataType(typeof(int), DataType.Int16);
				var quotient = new SqlBinaryExpression(small, builder.GetExpression(0)!, "/", builder.GetExpression(1)!, Precedence.Multiplicative);

				builder.ResultExpression = new SqlCastExpression(quotient, builder.Mapping.GetDbDataType(typeof(int)), null);
			}
		}

		[Sql.Extension("", BuilderType = typeof(XorCastBuilder), ServerSideOnly = true)]
		static int XorCast(int a, int b) => a ^ b;

		[Sql.Extension("", BuilderType = typeof(DivideCastBuilder), ServerSideOnly = true)]
		static int DivideCast(int a, int b) => a / b;

		[Sql.Extension("", BuilderType = typeof(FoldedSumCastBuilder), ServerSideOnly = true)]
		static int FoldedSumCast(int a) => a + 3;

		[Sql.Extension("", BuilderType = typeof(PlainSumCastBuilder), ServerSideOnly = true)]
		static int PlainSumCast(int a, int b) => a + b;

		[Sql.Extension("", BuilderType = typeof(SameTypeCastBuilder), ServerSideOnly = true)]
		static decimal SameTypeCast(decimal a, decimal b) => a + b;

		[Sql.Extension("", BuilderType = typeof(DefaultTypeCastBuilder), ServerSideOnly = true)]
		static decimal DefaultTypeCast(decimal a, decimal b) => a + b;

		static readonly DecimalTable[] Data = [new DecimalTable { Id = 1, A = 1.25m, B = 2.5m }];

		// CAST(...), PostgreSQL `::`, DB2 DECIMAL(x, p, s), ClickHouse toDecimalNN(x, s)
		const string CastPattern = @"(?i)\bCAST\b|::|\bDecimal\(|\btoDecimal\d+\(";

		// CAST(...), PostgreSQL `::`, ClickHouse toInt32(x); ClickHouse types the literal 3 as toInt16(3), so the width is named
		const string IntCastPattern = @"(?i)\bCAST\b|::|\btoInt32\(";

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6055")]
		public void RedundantCastIsFolded([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Data);

			// rounded: AseClient on .NET 11 reads 3.75 as 3.7500000000000000780625564125 (AseClient#240)
			Math.Round(table.Select(r => SameTypeCast(r.A, r.B)).Single(), 10)
				.ShouldBe(3.75m);

			var sql = GetCurrentBaselines();

			sql.ShouldContain("+");
			sql.ShouldNotMatch(CastPattern);
		}

		// Access drops a cast to a decimal type on both paths (AccessSqlExpressionConvertVisitor.ConvertConversion),
		// so there is no cast to lose
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6055")]
		public void NarrowingCastIsKept([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Data);

			// rounded: AseClient#240, as above
			Math.Round(table.Select(r => DefaultTypeCast(r.A, r.B)).Single(), 10)
				.ShouldBe(3.75m);

			GetCurrentBaselines()
				.ShouldMatch(CastPattern);
		}

		// The convert visitor lowers the COALESCE operand, so the sum is rebuilt around it: the rebuilt sum must keep the
		// Decimal(10,2) it was built with, or the cast to the default decimal type looks redundant and is folded.
		// Access drops a cast to a decimal type on both paths, as in NarrowingCastIsKept, so there is no cast to lose.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6056")]
		public void NarrowingCastOverRebuiltExpressionIsKept([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([new NullableDecimalTable { Id = 1, A = 1.25m, C = 2.5m }]);

			var sum = table
				.Select(r => DefaultTypeCast(r.A, r.C ?? 0))
				.Single();

			// rounded: AseClient#240, as above
			Math.Round(sum, 10)
				.ShouldBe(3.75m);

			GetCurrentBaselines()
				.ShouldMatch(CastPattern);
		}

		// The folded sum must keep the SmallInt it was built with, as the sum without a fold does: a provider that writes
		// the cast for the sum without a fold writes it for the folded one too.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6056")]
		public void NarrowingCastOverFoldedExpressionIsKept([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([new IntTable { Id = 1, A = 5 }]);

			table
				.Select(r => PlainSumCast(r.A, r.Id))
				.Single()
				.ShouldBe(6);

			var plain = GetCurrentBaselines();

			table
				.Select(r => FoldedSumCast(r.A))
				.Single()
				.ShouldBe(8);

			var folded = GetCurrentBaselines()[plain.Length..];

			if (Regex.IsMatch(plain, IntCastPattern))
				folded.ShouldMatch(IntCastPattern);
		}

		// A provider that writes `^` or an integer `/` as another operator or as an expression builds a new node: it must keep
		// the SmallInt the operator was built with, as the sum does, or the cast to the default int type looks redundant.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6056")]
		public void NarrowingCastOverRewrittenOperatorIsKept([DataSources] string context, [Values] bool xor)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable([new IntTable { Id = 1, A = 5 }]);

			table
				.Select(r => PlainSumCast(r.A, r.Id))
				.Single()
				.ShouldBe(6);

			var plain = GetCurrentBaselines();

			if (xor)
			{
				table
					.Select(r => XorCast(r.A, r.Id))
					.Single()
					.ShouldBe(4);
			}
			else
			{
				table
					.Select(r => DivideCast(r.A, r.Id))
					.Single()
					.ShouldBe(5);
			}

			var rewritten = GetCurrentBaselines()[plain.Length..];

			if (Regex.IsMatch(plain, IntCastPattern))
				rewritten.ShouldMatch(IntCastPattern);
		}

		// a clone rebuilds every node the way a Transform visit rebuilds a changed one
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6056")]
		public void BinaryAndUnaryKeepDbDataTypeWhenRebuilt()
		{
			DbDataType[] types =
			[
				new(typeof(decimal), DataType.Decimal,  null,             null, 10,   2),
				new(typeof(decimal), DataType.Decimal,  "numeric(38, 6)", null, 38,   6),
				new(typeof(string),  DataType.NVarChar, "nvarchar(50)",   50,   null, null),
				new(typeof(long),    DataType.Int64),
			];

			foreach (var type in types)
			{
				var binary = new SqlBinaryExpression(type, new SqlValue(type, null), "+", new SqlValue(type, null), Precedence.Additive);
				var unary  = new SqlUnaryExpression(type, new SqlValue(type, null), SqlUnaryOperation.Negation, Precedence.Unary);

				var clonedBinary = binary.Clone(static _ => true);
				var clonedUnary  = unary.Clone(static _ => true);

				clonedBinary.ShouldNotBeSameAs(binary);
				clonedBinary.Type.ShouldBe(type);
				clonedUnary.ShouldNotBeSameAs(unary);
				clonedUnary.Type.ShouldBe(type);
			}
		}

		// type inference does not read a unary node's own type, so only a serializer round trip guards that half
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6055")]
		public void BinaryAndUnaryKeepDbDataTypeOverTheWire()
		{
			// The serializer is internal and the test assembly sees no internals, so it is reached by reflection.
			var assembly            = typeof(DataOptions).Assembly;
			var serializer          = assembly.GetType("LinqToDB.Internal.Remote.LinqServiceSerializer", throwOnError: true)!;
			var serializationSchema = (MappingSchema)assembly.GetType("LinqToDB.Internal.Remote.SerializationMappingSchema", throwOnError: true)!.GetField("Instance")!.GetValue(null)!;
			var serialize           = serializer.GetMethod("Serialize",   [typeof(MappingSchema), typeof(SqlStatement), typeof(IReadOnlyParameterValues), typeof(IReadOnlyCollection<string>), typeof(DataOptions)])!;
			var deserialize         = serializer.GetMethod("Deserialize", [typeof(MappingSchema), typeof(MappingSchema), typeof(DataOptions), typeof(string)])!;

			DbDataType[] types =
			[
				new(typeof(decimal), DataType.Decimal,  null,             null, 10,   2),
				new(typeof(decimal), DataType.Decimal,  "numeric(38, 6)", null, 38,   6),
				new(typeof(string),  DataType.NVarChar, "nvarchar(50)",   50,   null, null),
				new(typeof(long),    DataType.Int64),
			];

			var query    = new SelectQuery();
			var expected = new List<ISqlExpression>();

			foreach (var type in types)
			{
				foreach (var operation in new[] { "+", "-", "*", "/", "%", "&", "|", "^", "||" })
					expected.Add(new SqlBinaryExpression(type, new SqlValue(type, null), operation, new SqlValue(type, null), Precedence.Additive));

				foreach (var operation in Enum.GetValues<SqlUnaryOperation>())
					expected.Add(new SqlUnaryExpression(type, new SqlValue(type, null), operation, Precedence.Unary));
			}

			foreach (var e in expected)
				query.Select.AddNew(e);

			var dataOptions = new DataOptions();
			var text        = (string)serialize.Invoke(null, [serializationSchema, new SqlSelectStatement(query), null, null, dataOptions])!;
			var columns     = ((LinqServiceQuery)deserialize.Invoke(null, [serializationSchema, MappingSchema.Default, dataOptions, text])!).Statement.SelectQuery!.Select.Columns;

			columns.Count.ShouldBe(expected.Count);

			for (var i = 0; i < expected.Count; i++)
			{
				var actual = columns[i].Expression;

				switch (expected[i])
				{
					case SqlBinaryExpression b: actual.ShouldBeOfType<SqlBinaryExpression>().Type.ShouldBe(b.Type); break;
					case SqlUnaryExpression  u: actual.ShouldBeOfType<SqlUnaryExpression >().Type.ShouldBe(u.Type); break;
				}
			}
		}
	}
}
