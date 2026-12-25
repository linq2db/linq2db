#pragma warning disable CS0661 // Type defines operator == or operator != but does not override Object.GetHashCode()
#pragma warning disable CS0660 // Type defines operator == or operator != but does not override Object.Equals(object o)
#pragma warning disable CA1046 // Do not overload equality operator on reference types
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Linq.Translation;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class OperatorsTests : TestBase
	{
		// 1. remote disabled as we don't have serialization configured for custom types
		// 2. tests don't put operator mappings on custom types directly to ensure we can map 3rd-party code
		// 3. test different mapping approaches except Expressions.Map* APIs as they are obsoleted
		const bool WITH_REMOTE = false;

		struct CustomInt
		{
			public int Value;

			public static implicit operator CustomInt(int value) => new CustomInt() { Value = value };
			// long conversion needed for sqlite, decimal - for oracle
			public static implicit operator CustomInt(long value) => new CustomInt() { Value = (int)value };
			public static implicit operator CustomInt(decimal value) => new CustomInt() { Value = (int)value };

			public static bool operator ==(CustomInt left, int right) => left.Value == right;
			public static bool operator !=(CustomInt left, int right) => left.Value != right;

			public static bool operator ==(CustomInt? left, int right) => left?.Value == right;
			public static bool operator !=(CustomInt? left, int right) => left?.Value != right;

			public static CustomInt operator +(CustomInt left, int right) => new CustomInt() { Value = left.Value + right };
			public static CustomInt operator *(CustomInt left, int right) => new CustomInt() { Value = left.Value * right };

			public static CustomInt operator -(CustomInt value) => new CustomInt() { Value = -value.Value };
			public static CustomInt? operator -(CustomInt? value) => value == null ? null : -value.Value;
		}

		sealed class CustomIntClass
		{
			public int Value;

			public static implicit operator CustomIntClass(int value) => new CustomIntClass() { Value = value };
			// long conversion needed for sqlite, decimal - for oracle
			public static implicit operator CustomIntClass(long value) => new CustomIntClass() { Value = (int)value };
			public static implicit operator CustomIntClass(decimal value) => new CustomIntClass() { Value = (int)value };

			public static bool operator ==(CustomIntClass? left, int right) => left?.Value == right;
			public static bool operator !=(CustomIntClass? left, int right) => left?.Value != right;

			public static CustomIntClass operator +(CustomIntClass left, int right) => new CustomIntClass() { Value = left.Value + right };
			public static CustomIntClass operator *(CustomIntClass left, int right) => new CustomIntClass() { Value = left.Value * right };

			public static CustomIntClass? operator -(CustomIntClass? value) => value == null ? null : new CustomIntClass() { Value = -value.Value };
		}

		sealed class OperatorTable
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.Int32)] public CustomInt       Field      { get; set; }
			[Column(DataType = DataType.Int32)] public CustomInt?      FieldN     { get; set; }
			[Column(DataType = DataType.Int32)] public CustomIntClass? FieldClass { get; set; }

			public static readonly OperatorTable[] Data =
			[
				new() { Id = 1 },
				new() { Id = 2, Field = 2, FieldN = 2, FieldClass = 2 },
			];
		}

		static MappingSchema SetupMapping(Action<FluentMappingBuilder>? additionalMappings = null)
		{
			var fb = new FluentMappingBuilder();

			fb.MappingSchema.SetScalarType(typeof(CustomIntClass));
			fb.MappingSchema.SetConvertExpression<CustomInt, DataParameter>(v => new DataParameter(null, v.Value, DataType.Int32, null));
			fb.MappingSchema.SetConvertExpression<CustomIntClass?, DataParameter>(v => new DataParameter(null, v == null ? null : v.Value, DataType.Int32, null));

			additionalMappings?.Invoke(fb);

			return fb.Build().MappingSchema;
		}

		[Test]
		public void BinaryOperator_Unmapped([DataSources(WITH_REMOTE)] string context)
		{
			using var db = GetDataContext(context, SetupMapping());
			using var tb = db.CreateLocalTable(OperatorTable.Data);

			var value = 2;
			var res = tb.Where(r => r.Field == value && r.FieldN == value && r.FieldClass == value).ToList();

			Assert.That(res, Has.Count.EqualTo(1));
			Assert.That(res[0].Id, Is.EqualTo(2));
		}

		[Test]
		public void UnaryOperator_Unmapped([DataSources(WITH_REMOTE)] string context)
		{
			using var db = GetDataContext(context, SetupMapping());
			using var tb = db.CreateLocalTable(OperatorTable.Data);

			var value = -2;
			var res = tb.Where(r => -r.Field == value && -r.FieldN == value && -r.FieldClass == value).ToList();

			Assert.That(res, Has.Count.EqualTo(1));
			Assert.That(res[0].Id, Is.EqualTo(2));
		}

		[Test]
		public void BinaryOperator_Mapped_SqlExpression([DataSources(WITH_REMOTE)] string context)
		{
			using var db = GetDataContext(context, SetupMapping(fb =>
			{
				// operator== : (L + 3) == R
				fb.Entity<CustomInt>().Member(v => v == 3).HasAttribute(new Sql.ExpressionAttribute("({0} + 3) = {1}") { IsPredicate = true });
				fb.Entity<CustomInt?>().Member(v => v == 3).HasAttribute(new Sql.ExpressionAttribute("({0} + 3) = {1}") { IsPredicate = true });
				fb.Entity<CustomIntClass>().Member(v => v == 3).HasAttribute(new Sql.ExpressionAttribute("({0} + 3) = {1}") { IsPredicate = true });
			}));
			using var tb = db.CreateLocalTable(OperatorTable.Data);

			var value = 5;
			var res = tb.Where(r => r.Field == value && r.FieldN == value && r.FieldClass == value).ToList();

			Assert.That(res, Has.Count.EqualTo(1));
			Assert.That(res[0].Id, Is.EqualTo(2));
		}

		[Test]
		public void UnaryOperator_Mapped_SqlExpression([DataSources(WITH_REMOTE)] string context)
		{
			using var db = GetDataContext(context, SetupMapping(fb =>
			{
				// operator- : v*3
				fb.Entity<CustomInt>().Member(v => -v).HasAttribute(new Sql.ExpressionAttribute("3 * {0}") { Precedence = Precedence.Multiplicative });
				fb.Entity<CustomInt?>().Member(v => -v).HasAttribute(new Sql.ExpressionAttribute("3 * {0}") { Precedence = Precedence.Multiplicative });
				fb.Entity<CustomIntClass>().Member(v => -v).HasAttribute(new Sql.ExpressionAttribute("3 * {0}") { Precedence = Precedence.Multiplicative });
			}));
			using var tb = db.CreateLocalTable(OperatorTable.Data);

			var value = 6;
			var res = tb.Where(r => -r.Field == value && -r.FieldN == value && -r.FieldClass == value).ToList();

			Assert.That(res, Has.Count.EqualTo(1));
			Assert.That(res[0].Id, Is.EqualTo(2));
		}

		[Test]
		public void BinaryOperator_Mapped_MemberExpression([DataSources(WITH_REMOTE)] string context)
		{
			using var db = GetDataContext(context, SetupMapping(fb =>
			{
				// operator== : (L + 3) == R
				// Equals used instead of == to avoid infinite recursion
#pragma warning disable MA0065 // Default ValueType.Equals or HashCode is used for struct equality
				fb.Entity<CustomInt>().Member(v => v == 3).HasAttribute(new ExpressionMethodAttribute((Expression<Func<CustomInt, int, bool>>)((l, r) => (l + 3).Equals(r))));
				fb.Entity<CustomInt?>().Member(v => v == 3).HasAttribute(new ExpressionMethodAttribute((Expression<Func<CustomInt?, int, bool>>)((l, r) => l != null && (l + 3).Equals(r))));
				fb.Entity<CustomIntClass>().Member(v => v == 3).HasAttribute(new ExpressionMethodAttribute((Expression<Func<CustomIntClass, int, bool>>)((l, r) => (l + 3).Equals(r))));
#pragma warning restore MA0065 // Default ValueType.Equals or HashCode is used for struct equality
			}));
			using var tb = db.CreateLocalTable(OperatorTable.Data);

			var value = 5;
			var res = tb.Where(r => r.Field == value && r.FieldN == value && r.FieldClass == value).ToList();

			Assert.That(res, Has.Count.EqualTo(1));
			Assert.That(res[0].Id, Is.EqualTo(2));
		}

		[Test]
		public void UnaryOperator_Mapped_MemberExpression([DataSources(WITH_REMOTE)] string context)
		{
			using var db = GetDataContext(context, SetupMapping(fb =>
			{
				// operator- : v*3
				fb.Entity<CustomInt>().Member(v => -v).HasAttribute(new ExpressionMethodAttribute((Expression<Func<CustomInt, CustomInt>>)(v => v * 3)));
				fb.Entity<CustomInt?>().Member(v => -v).HasAttribute(new ExpressionMethodAttribute((Expression<Func<CustomInt?, CustomInt?>>)(v => v * 3)));
				fb.Entity<CustomIntClass>().Member(v => -v).HasAttribute(new ExpressionMethodAttribute((Expression<Func<CustomIntClass, CustomIntClass>>)(v => v * 3)));
			}));
			using var tb = db.CreateLocalTable(OperatorTable.Data);

			var value = 6;
			var res = tb.Where(r => -r.Field == value && -r.FieldN == value && -r.FieldClass == value).ToList();

			Assert.That(res, Has.Count.EqualTo(1));
			Assert.That(res[0].Id, Is.EqualTo(2));
		}

		sealed class BinaryOperatorsTranslator : MemberTranslatorBase
		{
			public static readonly IMemberTranslator Instance = new BinaryOperatorsTranslator();

			public BinaryOperatorsTranslator()
			{
				Registration.RegisterBinary<CustomInt,      int, bool>((left, right) => left == right, TranslateEquals);
				Registration.RegisterBinary<CustomInt?,     int, bool>((left, right) => left == right, TranslateEquals);
				Registration.RegisterBinary<CustomIntClass, int, bool>((left, right) => left == right, TranslateEquals);
			}

			private Expression? TranslateEquals(ITranslationContext translationContext, BinaryExpression binaryExpression, TranslationFlags translationFlags)
			{
				if (translationContext.CanBeEvaluatedOnClient(binaryExpression.Left) && translationContext.CanBeEvaluatedOnClient(binaryExpression.Right))
					return null;

				if (!translationContext.TranslateToSqlExpression(binaryExpression.Left, out var leftExpr))
					return translationContext.CreateErrorExpression(binaryExpression.Left, type: binaryExpression.Method!.DeclaringType);
				if (!translationContext.TranslateToSqlExpression(binaryExpression.Right, out var rightExpr))
					return translationContext.CreateErrorExpression(binaryExpression.Right, type: binaryExpression.Method!.DeclaringType);

				var factory = translationContext.ExpressionFactory;

				return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, factory.SearchCondition().Add(factory.Equal(factory.Add(factory.GetDbDataType(leftExpr), leftExpr, factory.Value(3)), rightExpr)), binaryExpression);
			}
		}

		sealed class UnaryOperatorsTranslator : MemberTranslatorBase
		{
			public static readonly IMemberTranslator Instance = new UnaryOperatorsTranslator();

			public UnaryOperatorsTranslator()
			{
				Registration.RegisterUnary<CustomInt,      CustomInt>      (value => -value, TranslateNegate);
				Registration.RegisterUnary<CustomInt?,     CustomInt?>     (value => -value, TranslateNegate);
				Registration.RegisterUnary<CustomIntClass, CustomIntClass?>(value => -value, TranslateNegate);
			}

			private Expression? TranslateNegate(ITranslationContext translationContext, UnaryExpression unaryExpression, TranslationFlags translationFlags)
			{
				if (translationContext.CanBeEvaluatedOnClient(unaryExpression.Operand))
					return null;

				if (!translationContext.TranslateToSqlExpression(unaryExpression.Operand, out var operandExpr))
					return translationContext.CreateErrorExpression(unaryExpression.Operand, type: unaryExpression.Method!.DeclaringType);

				var factory = translationContext.ExpressionFactory;
				var dbType  = factory.GetDbDataType(operandExpr);

				return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, factory.Multiply(dbType, operandExpr, factory.Value(3)), unaryExpression);
			}
		}

		[Test]
		public void BinaryOperator_Mapped_MemberTranslator([DataSources(WITH_REMOTE)] string context)
		{
			using var db = GetDataContext(context, o => o.UseMappingSchema(SetupMapping()).UseMemberTranslator(BinaryOperatorsTranslator.Instance));
			using var tb = db.CreateLocalTable(OperatorTable.Data);

			var value = 5;
			var res = tb.Where(r => r.Field == value && r.FieldN == value && r.FieldClass == value).ToList();

			Assert.That(res, Has.Count.EqualTo(1));
			Assert.That(res[0].Id, Is.EqualTo(2));
		}

		[Test]
		public void UnaryOperator_Mapped_MemberTranslator([DataSources(WITH_REMOTE)] string context)
		{
			using var db = GetDataContext(context, o => o.UseMappingSchema(SetupMapping()).UseMemberTranslator(UnaryOperatorsTranslator.Instance));
			using var tb = db.CreateLocalTable(OperatorTable.Data);

			var value = 6;
			var res = tb.Where(r => -r.Field == value && -r.FieldN == value && -r.FieldClass == value).ToList();

			Assert.That(res, Has.Count.EqualTo(1));
			Assert.That(res[0].Id, Is.EqualTo(2));
		}

		#region Generic operator registration — open-definition fallback

		// RegisterBinaryInternal(..., isGenericTypeMatch: true) stores extra open-generic-definition
		// keys, but GetBinaryTranslation() / GetUnaryTranslation() only probe the exact concrete
		// (NodeType, …Type) key. RegisterGenericBinary / RegisterGenericUnary therefore silently
		// no-op'd for any closed generic that differed from the pattern. Fix mirrors the existing
		// method-translation fallback to GetGenericTypeDefinition().

		struct Holder<T>
		{
			public T Value;
			public static bool      operator ==(Holder<T> left, int right) => false;
			public static bool      operator !=(Holder<T> left, int right) => true;
			public static Holder<T> operator -(Holder<T> value)             => value;
		}

		[Test]
		public void GenericBinaryRegistration_OpenDefinitionFallback_Unit()
		{
			var registration = new TranslationRegistration();

			static Expression? Stub(ITranslationContext c, BinaryExpression e, TranslationFlags f) => null;

			registration.RegisterGenericBinary<Holder<int>, int, bool>((left, right) => left == right, Stub);

			registration.GetBinaryTranslation(ExpressionType.Equal, typeof(Holder<int>),  typeof(int)).ShouldNotBeNull("concrete generic should hit");
			registration.GetBinaryTranslation(ExpressionType.Equal, typeof(Holder<long>), typeof(int)).ShouldNotBeNull("different closed generic should fall back to open-definition key");
		}

		[Test]
		public void GenericUnaryRegistration_OpenDefinitionFallback_Unit()
		{
			var registration = new TranslationRegistration();

			static Expression? Stub(ITranslationContext c, UnaryExpression e, TranslationFlags f) => null;

			registration.RegisterGenericUnary<Holder<int>, Holder<int>>(value => -value, Stub);

			registration.GetUnaryTranslation(ExpressionType.Negate, typeof(Holder<int>)) .ShouldNotBeNull("concrete generic should hit");
			registration.GetUnaryTranslation(ExpressionType.Negate, typeof(Holder<long>)).ShouldNotBeNull("different closed generic should fall back to open-definition key");
		}

		// Pipeline form — translator registered for Holder<int> == int with isGenericTypeMatch:true;
		// the query references both Holder<int> and Holder<long> columns. When the open-generic key
		// is never probed (the bug), the Holder<long> arm hits default lowering. The translator
		// emits (col + 3) == right so a missed dispatch is detectable in the row count.

		sealed class HolderTable
		{
			[PrimaryKey]                        public int          Id         { get; set; }
			[Column(DataType = DataType.Int32)] public Holder<int>  IntHolder  { get; set; }
			[Column(DataType = DataType.Int32)] public Holder<long> LongHolder { get; set; }
		}

		sealed class GenericBinaryOperatorsTranslator : MemberTranslatorBase
		{
			public static readonly IMemberTranslator Instance = new GenericBinaryOperatorsTranslator();

			public GenericBinaryOperatorsTranslator()
			{
				Registration.RegisterGenericBinary<Holder<int>, int, bool>((left, right) => left == right, TranslateEquals);
			}

			static Expression? TranslateEquals(ITranslationContext ctx, BinaryExpression bin, TranslationFlags flags)
			{
				if (!ctx.TranslateToSqlExpression(bin.Left,  out var l)) return ctx.CreateErrorExpression(bin.Left,  type: typeof(bool));
				if (!ctx.TranslateToSqlExpression(bin.Right, out var r)) return ctx.CreateErrorExpression(bin.Right, type: typeof(bool));

				var factory = ctx.ExpressionFactory;
				var dbType  = factory.GetDbDataType(l);
				return ctx.CreatePlaceholder(
					ctx.CurrentSelectQuery,
					factory.SearchCondition().Add(factory.Equal(factory.Add(dbType, l, factory.Value(3)), r)),
					bin);
			}
		}

		static MappingSchema HolderMappingSchema()
		{
			var fb = new FluentMappingBuilder();

			fb.MappingSchema.SetConvertExpression<Holder<int>,  DataParameter>(v => new DataParameter(null,      v.Value, DataType.Int32, null));
			fb.MappingSchema.SetConvertExpression<Holder<long>, DataParameter>(v => new DataParameter(null, (int)v.Value, DataType.Int32, null));

			// SQLite returns INTEGER as long; some providers return int; Oracle returns NUMBER as decimal.
			// Register all three directions.
			fb.MappingSchema.SetConvertExpression<int,     Holder<int>> (v => new Holder<int>  { Value =      v });
			fb.MappingSchema.SetConvertExpression<long,    Holder<int>> (v => new Holder<int>  { Value = (int)v });
			fb.MappingSchema.SetConvertExpression<decimal, Holder<int>> (v => new Holder<int>  { Value = (int)v });
			fb.MappingSchema.SetConvertExpression<int,     Holder<long>>(v => new Holder<long> { Value =      v });
			fb.MappingSchema.SetConvertExpression<long,    Holder<long>>(v => new Holder<long> { Value =      v });
			fb.MappingSchema.SetConvertExpression<decimal, Holder<long>>(v => new Holder<long> { Value = (long)v });

			return fb.Build().MappingSchema;
		}

		[Test]
		public void GenericBinaryOperator_OpenGenericMatch_MemberTranslator([DataSources(WITH_REMOTE)] string context)
		{
			using var db = GetDataContext(context, o => o
				.UseMappingSchema(HolderMappingSchema())
				.UseMemberTranslator(GenericBinaryOperatorsTranslator.Instance));

			// Translator emits (col + 3) == 5; only Value=2 matches.
			var rows = new[]
			{
				new HolderTable { Id = 1, IntHolder = new Holder<int> { Value = 2 }, LongHolder = new Holder<long> { Value = 2 } },
				new HolderTable { Id = 2, IntHolder = new Holder<int> { Value = 7 }, LongHolder = new Holder<long> { Value = 7 } },
			};
			using var tb = db.CreateLocalTable(rows);

			var res = tb.Where(r => r.IntHolder == 5 && r.LongHolder == 5).ToList();

			Assert.That(res, Has.Count.EqualTo(1));
			Assert.That(res[0].Id, Is.EqualTo(1));
		}

		#endregion

		static class ClientConversionUnmappedTypes
		{
			public sealed class Output
			{
				public ShortId Id { get; set; }
			}

			public readonly struct ShortId : IEquatable<ShortId>
			{
				private ShortId(Guid value)
				{
					ShortValue = Encode(value);
					GuidValue = value;
				}
				private ShortId(string value)
				{
					ShortValue = value;
					GuidValue = Decode(value);
				}

				public string ShortValue { get; }
				public Guid GuidValue { get; }

				public static implicit operator string(ShortId shortId) => shortId.ShortValue;
				public static implicit operator Guid(ShortId shortId) => shortId.GuidValue;
				public static implicit operator ShortId(Guid guid) => new(guid);
				public static implicit operator ShortId(string shortGuid) => new(shortGuid);

				private static Guid Decode(string encoded)
				{
					var work = encoded.Replace("_", "/");
					work = work.Replace("-", "+");
					try
					{
						byte[] buffer = Convert.FromBase64String(work + "==");
						return new Guid(buffer);
					}
					catch (Exception e) when (e is ArgumentException or ArgumentNullException or FormatException)
					{
						throw new ArgumentException($"The Id supplied ('{encoded}') is not valid", e);
					}
				}

				private static string Encode(Guid guid)
				{
					string enc = Convert.ToBase64String(guid.ToByteArray());
					enc = enc.Replace("/", "_");
					enc = enc.Replace("+", "-");
					return enc[..22];
				}

				public static bool TryParse(string? input, out ShortId output)
				{
					if (string.IsNullOrEmpty(input))
					{
						output = default;
						return input is null;
					}

					try
					{
						output = new ShortId(input!);
						return true;
					}
					catch (ArgumentException)
					{
						output = default;
						return false;
					}
				}

				public override string ToString() => ShortValue;

				public bool Equals(ShortId other)
				{
					return ShortValue == other.ShortValue && GuidValue.Equals(other.GuidValue);
				}

				public override bool Equals(object? obj)
				{
					return obj is ShortId other && Equals(other);
				}

				public override int GetHashCode()
				{
					return HashCode.Combine(GuidValue);
				}

				public static bool operator ==(ShortId left, ShortId right)
				{
					return left.Equals(right);
				}

				public static bool operator !=(ShortId left, ShortId right)
				{
					return !(left == right);
				}

				public static bool operator ==(ShortId? left, ShortId? right)
				{
					return left?.Equals(right) ?? right is null;
				}

				public static bool operator !=(ShortId? left, ShortId? right)
				{
					return !(left == right);
				}
			}

			public sealed class Tender
			{
				[PrimaryKey]
				public TenderId Id { get; set; }

				[Column]
				public required string Name { get; set; }

				public static Tender[] Data =
				[
					new() { Id = TenderId.From(TestData.Guid1), Name = "TestName" }
				];
			}

			public struct TenderId : IEquatable<TenderId>
			{
				public Guid Value { get; set; }
				public static TenderId From(Guid value) => new TenderId { Value = value };
				public static TenderId? From(Guid? value) => value.HasValue ? new TenderId { Value = value.Value } : null;

				public static bool operator ==(TenderId a, TenderId b) => a.Value == b.Value;
				public static bool operator !=(TenderId a, TenderId b) => !(a == b);
				public static bool operator ==(TenderId a, Guid b) => a.Value == b;
				public static bool operator !=(TenderId a, Guid b) => !(a == b);
				public static bool operator ==(Guid a, TenderId b) => a == b.Value;
				public static bool operator !=(Guid a, TenderId b) => !(a == b);

				public static explicit operator TenderId(Guid value) => new TenderId { Value = value };
				public static explicit operator Guid(TenderId value) => value.Value;

				public readonly bool Equals(TenderId other) => Value.Equals(other.Value);
				public override readonly bool Equals(object? obj) => obj is TenderId other && Equals(other);
				public override readonly int GetHashCode() => Value.GetHashCode();

				internal static void LinqToDbMapping(LinqToDB.Mapping.MappingSchema ms)
				{
					ms.SetConverter<TenderId, Guid>(id => (Guid)id);
					ms.SetConverter<TenderId, Guid?>(id => (Guid?)id);
					ms.SetConverter<TenderId?, Guid>(id => (Guid?)id ?? default);
					ms.SetConverter<TenderId?, Guid?>(id => (Guid?)id);
					ms.SetConverter<Guid, TenderId>(From);
					ms.SetConverter<Guid, TenderId?>(g => From(g));
					ms.SetConverter<Guid?, TenderId>(g => g == null ? default : From((Guid)g));
					ms.SetConverter<Guid?, TenderId?>(From);

					ms.SetConverter<TenderId, LinqToDB.Data.DataParameter>(id => new LinqToDB.Data.DataParameter { DataType = DataType.Guid, Value = (Guid)id });
					ms.SetConverter<TenderId?, LinqToDB.Data.DataParameter>(id => new LinqToDB.Data.DataParameter { DataType = DataType.Guid, Value = (Guid?)id });

					ms.AddScalarType(typeof(TenderId), DataType.Guid);

					// db-specific mappings
					ms.SetConverter<byte[], TenderId>(From);
					ms.SetConverter<string, TenderId>(From);
				}

				// to map values from sqlite.ms and some other databases without native guid
				public static TenderId From(byte[] value) => new TenderId { Value = new Guid(value) };
				public static TenderId From(string value) => new TenderId { Value = Guid.Parse(value) };
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5254")]
		public void ClientConversion_UnmappedOperators([DataSources(false)] string context)
		{
			var ms = new MappingSchema();
			ClientConversionUnmappedTypes.TenderId.LinqToDbMapping(ms);

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(ClientConversionUnmappedTypes.Tender.Data);

			// pass
			AssertQuery(tb.Select(i => new ClientConversionUnmappedTypes.Output { Id = (Guid)i.Id }));

			var res = tb.Where(r => r.Id == Guid.Empty).Select(i => new ClientConversionUnmappedTypes.Output { Id = (Guid)i.Id }).FirstOrDefault();
			Assert.That(res, Is.Null);

			res = tb.Select(i => new ClientConversionUnmappedTypes.Output { Id = (Guid)i.Id }).FirstOrDefault();
			Assert.That(res, Is.Not.Null);
			Assert.That(res.Id, Is.EqualTo((ClientConversionUnmappedTypes.ShortId)(Guid)ClientConversionUnmappedTypes.Tender.Data[0].Id));
		}

		static class ClientConversionMappedTypes
		{
			public sealed class Output
			{
				public ShortId Id { get; set; }
			}

			public readonly struct ShortId : IEquatable<ShortId>
			{
				private ShortId(Guid value)
				{
					ShortValue = Encode(value);
					GuidValue = value;
				}

				public string ShortValue { get; }
				public Guid GuidValue { get; }

				//[ExpressionMethod(nameof(GuidToId))]
				public static implicit operator ShortId(Guid guid) => new(guid);
				public static Expression<Func<Guid, ShortId>> GuidToId() => guid => new(guid);

				private static string Encode(Guid guid)
				{
					string enc = Convert.ToBase64String(guid.ToByteArray());
					enc = enc.Replace("/", "_");
					enc = enc.Replace("+", "-");
					return enc[..22];
				}

				public override string ToString() => ShortValue;

				public bool Equals(ShortId other)
				{
					return ShortValue == other.ShortValue && GuidValue.Equals(other.GuidValue);
				}

				public override bool Equals(object? obj)
				{
					return obj is ShortId other && Equals(other);
				}

				public override int GetHashCode()
				{
					return HashCode.Combine(GuidValue);
				}
			}

			public sealed class Tender
			{
				[PrimaryKey]
				public TenderId Id { get; set; }

				[Column]
				public required string Name { get; set; }

				public static Tender[] Data =
				[
					new() { Id = TenderId.From(TestData.Guid1), Name = "TestName" }
				];
			}

			public struct TenderId : IEquatable<TenderId>
			{
				public Guid Value { get; set; }
				public static TenderId From(Guid value) => new TenderId { Value = value };

				[ExpressionMethod(nameof(GuidToId))]
				public static explicit operator TenderId(Guid value) => new TenderId { Value = value };
				[ExpressionMethod(nameof(IdToGuid))]
				public static explicit operator Guid(TenderId value) => value.Value;

				public static Expression<Func<Guid, TenderId>> GuidToId() => value => new TenderId { Value = value };
				public static Expression<Func<TenderId, Guid>> IdToGuid() => value => value.Value;

				public readonly bool Equals(TenderId other) => Value.Equals(other.Value);
				public override readonly bool Equals(object? obj) => obj is TenderId other && Equals(other);
				public override readonly int GetHashCode() => Value.GetHashCode();

				internal static void LinqToDbMapping(LinqToDB.Mapping.MappingSchema ms)
				{
					ms.SetConverter<TenderId, LinqToDB.Data.DataParameter>(id => new LinqToDB.Data.DataParameter { DataType = DataType.Guid, Value = (Guid)id });
					ms.SetConverter<TenderId?, LinqToDB.Data.DataParameter>(id => new LinqToDB.Data.DataParameter { DataType = DataType.Guid, Value = (Guid?)id });

					ms.AddScalarType(typeof(TenderId), DataType.Guid);
				}

				// to map values from sqlite.ms and some other databases without native guid
				[ExpressionMethod(nameof(BinaryToId))]
				public static explicit operator TenderId(byte[] value) => new TenderId { Value = new Guid(value) };
				[ExpressionMethod(nameof(StringToId))]
				public static explicit operator TenderId(string value) => new TenderId { Value = Guid.Parse(value) };

				static Expression<Func<byte[], TenderId>> BinaryToId() => value => new TenderId { Value = new Guid(value) };
				static Expression<Func<string, TenderId>> StringToId() => value => new TenderId { Value = Guid.Parse(value) };
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5254")]
		public void ClientConversion_MappedOperators([DataSources(false)] string context)
		{
			var ms = new MappingSchema();
			ClientConversionMappedTypes.TenderId.LinqToDbMapping(ms);

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(ClientConversionMappedTypes.Tender.Data);

			// pass
			AssertQuery(tb.Select(i => new ClientConversionMappedTypes.Output { Id = (Guid)i.Id }));

			// bad mapping
			_ = tb.Select(i => new ClientConversionMappedTypes.Output { Id = (Guid)i.Id }).FirstOrDefault();
		}

		#region Prefer client-side
		class ImplicitValue<TData> : IEquatable<ImplicitValue<TData>>
		{
			public TData? Value { get; init; }

			public static implicit operator TData?(ImplicitValue<TData>? value)
			{
				return value != null ? value.Value : default;
			}

			public static implicit operator ImplicitValue<TData>(TData? value)
			{
				return new ImplicitValue<TData> { Value = value };
			}

			public bool Equals(ImplicitValue<TData>? other)
			{
				if (other is null) return false;
				if (ReferenceEquals(this, other)) return true;

				return EqualityComparer<TData?>.Default.Equals(Value, other.Value);
			}

			public override bool Equals(object? obj)
			{
				if (obj is null) return false;
				if (ReferenceEquals(this, obj)) return true;
				if (obj.GetType() != GetType()) return false;

				return Equals((ImplicitValue<TData>)obj);
			}

			public override int GetHashCode()
			{
				return Value != null ? Value.GetHashCode() : 0;
			}

			public override string ToString()
			{
				return Value == null ? "Value=null" : $"Value={Value}";
			}

			public static bool operator ==(ImplicitValue<TData>? left, ImplicitValue<TData>? right)
			{
				return Equals(left, right);
			}

			public static bool operator !=(ImplicitValue<TData>? left, ImplicitValue<TData>? right)
			{
				return !Equals(left, right);
			}
		}

		class ImplicitData
		{
			public required ImplicitValue<string?> StringData1 { get; init; }
			public required ImplicitValue<string?> StringData2 { get; init; }
			public required ImplicitValue<int?> IntData1 { get; init; }
			public required ImplicitValue<int?> IntData2 { get; init; }
		}

		sealed class ImplicitTestTable
		{
			[NotNull]
			public string  StringData1 { get; set; } = default!;
			public string? StringData2 { get; set; }
			public int     IntData1    { get; set; }
			public int?    IntData2    { get; set; }
		}

		[Test]
		public void ImplicitTest([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			using var t = db.CreateLocalTable(tableName: "ImplicitData",
			[
				new ImplicitTestTable
				{
					StringData1 = "Test1",
					StringData2 = (string?)null,
					IntData1    = 123,
					IntData2    = (int?)null,
				}
			]);

			var result1 = t
				.Select(r => new ImplicitData
				{
					StringData1 = r.StringData1,
					StringData2 = r.StringData2,
					IntData1    = r.IntData1,
					IntData2    = r.IntData2,
				})
				.Single();

			var result = t.Single();

			var result2 = new ImplicitData
			{
				StringData1 = result.StringData1,
				StringData2 = result.StringData2,
				IntData1    = result.IntData1,
				IntData2    = result.IntData2,
			};

			using (Assert.EnterMultipleScope())
			{
				Assert.That(result1.StringData1, Is.EqualTo(result2.StringData1));
				Assert.That(result1.StringData2, Is.EqualTo(result2.StringData2));
				Assert.That(result1.IntData1, Is.EqualTo(result2.IntData1));
				Assert.That(result1.IntData2, Is.EqualTo(result2.IntData2));
			}
		}

		[Test]
		public void ImplicitTest_WithMapping([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var fb = new FluentMappingBuilder();

			fb.Entity<string?>().Member(v => (ImplicitValue<string?>)v).HasAttribute(new ExpressionMethodAttribute((Expression<Func<string?, ImplicitValue<string?>>>)(v => new ImplicitValue<string?>() { Value = v })));
			fb.Entity<int?>().Member(v => (ImplicitValue<int?>)v).HasAttribute(new ExpressionMethodAttribute((Expression<Func<int?, ImplicitValue<int?>>>)(v => new ImplicitValue<int?>() { Value = v })));

			using var db = GetDataContext(context, fb.Build().MappingSchema);

			using var t = db.CreateLocalTable(tableName: "ImplicitData",
			[
				new ImplicitTestTable
				{
					StringData1 = "Test1",
					StringData2 = (string?)null,
					IntData1    = 123,
					IntData2    = (int?)null,
				}
			]);

			var result1 = t
				.Select(r => new ImplicitData
				{
					StringData1 = r.StringData1,
					StringData2 = r.StringData2,
					IntData1    = r.IntData1,
					IntData2    = r.IntData2,
				})
				.Single();

			var result = t.Single();

			var result2 = new ImplicitData
			{
				StringData1 = result.StringData1,
				StringData2 = result.StringData2,
				IntData1    = result.IntData1,
				IntData2    = result.IntData2,
			};

			using (Assert.EnterMultipleScope())
			{
				Assert.That(result1.StringData1, Is.EqualTo(result2.StringData1));
				Assert.That(result1.StringData2, Is.EqualTo(result2.StringData2));
				Assert.That(result1.IntData1, Is.EqualTo(result2.IntData1));
				Assert.That(result1.IntData2, Is.EqualTo(result2.IntData2));
			}
		}
		#endregion

		public enum ChainShape
		{
			Add,
			Multiply,
			MethodLeaf,
		}

		public enum NestedComparisonShape
		{
			Conditional,
			SeveralArms,
			NullableArms,
			Ordering,
			PredicateChain,
		}

		sealed class NullableValue
		{
			public int? Value;
		}

		// the tree the compiler builds for a written-out chain: each operator's left operand is the chain before it
		static Expression<Func<Model.Person, int>> LeftDeepChain(ChainShape shape, int depth)
		{
			var p = Expression.Parameter(typeof(Model.Person), "p");

			Expression body = Expression.Field(p, nameof(Model.Person.ID));

			if (shape == ChainShape.MethodLeaf)
				body = Expression.Call(typeof(Math).GetMethod(nameof(Math.Abs), [typeof(int)])!, body);

			for (var i = 0; i < depth; i++)
			{
				body = shape == ChainShape.Multiply
					? Expression.Multiply(body, Expression.Constant(1))
					: Expression.Add(body, Expression.Constant(1));
			}

			return Expression.Lambda<Func<Model.Person, int>>(body, p);
		}

		static Expression<Func<Model.Person, bool>> ComparisonWithLeftDeepSum(int depth)
		{
			var p = Expression.Parameter(typeof(Model.Person), "p");

			Expression sum = Expression.Field(p, nameof(Model.Person.ID));

			for (var i = 0; i < depth; i++)
				sum = Expression.Add(sum, Expression.Field(p, nameof(Model.Person.ID)));

			return Expression.Lambda<Func<Model.Person, bool>>(Expression.Equal(Expression.Field(p, nameof(Model.Person.ID)), sum), p);
		}

		// (p.ID > i ? 1 : <the level before> ? 2 : 0) == 0: each comparison has the one before it inside its operand
		static Expression<Func<Model.Person, bool>> NestedComparison(NestedComparisonShape shape, int depth)
		{
			var p    = Expression.Parameter(typeof(Model.Person), "p");
			var id   = Expression.Field(p, nameof(Model.Person.ID));
			var type = shape == NestedComparisonShape.NullableArms ? typeof(int?) : typeof(int);

			Expression body = Expression.GreaterThan(id, Expression.Constant(100));

			for (var i = 0; i < depth; i++)
			{
				var test = Expression.GreaterThan(id, Expression.Constant(i));

				if (shape == NestedComparisonShape.PredicateChain)
				{
					body = Expression.Equal(body, test);
					continue;
				}

				Expression value = Expression.Condition(body, Expression.Constant(2, type), Expression.Constant(0, type));

				if (shape == NestedComparisonShape.SeveralArms)
					value = Expression.Condition(Expression.LessThan(id, Expression.Constant(-i)), Expression.Constant(3, type), value);

				value = Expression.Condition(test, Expression.Constant(1, type), value);
				body  = shape == NestedComparisonShape.Ordering
					? Expression.GreaterThan(value, Expression.Constant(0, type))
					: Expression.Equal(value, Expression.Constant(0, type));
			}

			return Expression.Lambda<Func<Model.Person, bool>>(body, p);
		}

		// (double)p.ID + 1.0 + …: the widened leaf lends no column descriptor, so no level of the chain has one
		static Expression<Func<Model.Person, double>> LeftDeepChainOverWidenedColumn(int depth)
		{
			var p = Expression.Parameter(typeof(Model.Person), "p");

			Expression body = Expression.Convert(Expression.Field(p, nameof(Model.Person.ID)), typeof(double));

			for (var i = 0; i < depth; i++)
				body = Expression.Add(body, Expression.Constant(1.0));

			return Expression.Lambda<Func<Model.Person, double>>(body, p);
		}

		// c => new Person { ID = c.ID + 1 + … }: the recursive member reads its own field, which gets its column after the body
		static Expression<Func<Model.Person, Model.Person>> RecursiveStepWithLeftDeepChain(int depth)
		{
			var c = Expression.Parameter(typeof(Model.Person), "c");

			Expression body = Expression.Field(c, nameof(Model.Person.ID));

			for (var i = 0; i < depth; i++)
				body = Expression.Add(body, Expression.Constant(1));

			return Expression.Lambda<Func<Model.Person, Model.Person>>(
				Expression.MemberInit(
					Expression.New(typeof(Model.Person)),
					Expression.Bind(typeof(Model.Person).GetField(nameof(Model.Person.ID))!, body)),
				c);
		}

		// v ?? (v ?? (… ?? p.ID)) over captured values: in a projection a client-side coalesce, in a predicate SQL
		static Expression CoalesceChainOfValuesBody(ParameterExpression p, int depth)
		{
			Expression body = Expression.Convert(Expression.Field(p, nameof(Model.Person.ID)), typeof(int?));

			for (var i = 0; i < depth; i++)
				body = Expression.Coalesce(Expression.Field(Expression.Constant(new NullableValue()), nameof(NullableValue.Value)), body);

			return body;
		}

		static Expression<Func<Model.Person, bool>> CoalesceChainOfValuesComparedWithOne(int depth)
		{
			var p = Expression.Parameter(typeof(Model.Person), "p");

			return Expression.Lambda<Func<Model.Person, bool>>(Expression.Equal(CoalesceChainOfValuesBody(p, depth), Expression.Constant(1, typeof(int?))), p);
		}

		static Expression<Func<Model.Person, int?>> CoalesceChainOfValues(int depth)
		{
			var p = Expression.Parameter(typeof(Model.Person), "p");

			return Expression.Lambda<Func<Model.Person, int?>>(CoalesceChainOfValuesBody(p, depth), p);
		}

		// Translation work measured as allocations on this thread, after a depth-1 warm-up. Depth 16 runs first: where an
		// operand is translated twice per level, it fails within seconds instead of running depth 40 for hours.
		static void AssertTranslatesInBoundedWork(Func<int, string> translate)
		{
			AssertTranslatesInBoundedWork(translate, 32, 16, 40);
		}

		static void AssertTranslatesInBoundedWork(Func<int, string> translate, int megabytes, params int[] depths)
		{
			translate(1);

#if NET
			foreach (var depth in depths)
			{
				var before = GC.GetAllocatedBytesForCurrentThread();
				var sql    = translate(depth);

				(GC.GetAllocatedBytesForCurrentThread() - before)
					.ShouldBeLessThan(megabytes * 1024L * 1024, $"depth {depth}");

				sql.ShouldContain("PersonID", Case.Insensitive);
			}
#else
			// no per-thread allocation counter: the translation and its SQL only
			translate(depths[0])
				.ShouldContain("PersonID", Case.Insensitive);
#endif
		}

		[Test]
		public void LeftDeepChainTranslatesInBoundedWork([DataSources] string context, [Values] ChainShape shape)
		{
			using var db = GetDataContext(context);

			AssertTranslatesInBoundedWork(depth => db.Person
				.Select(LeftDeepChain(shape, depth))
				.ToSqlQuery()
				.Sql);
		}

		[Test]
		public void ComparisonWithLeftDeepSumTranslatesInBoundedWork([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertTranslatesInBoundedWork(depth => db.Person
				.Where(ComparisonWithLeftDeepSum(depth))
				.ToSqlQuery()
				.Sql);
		}

		[Test]
		public void ComparisonWithLeftDeepSumInCteBodyTranslatesInBoundedWork([CteContextSource] string context)
		{
			using var db = GetDataContext(context);

			AssertTranslatesInBoundedWork(depth => db.Person
				.Where(ComparisonWithLeftDeepSum(depth))
				.AsCte()
				.ToSqlQuery()
				.Sql);
		}

		[Test]
		public void LeftDeepChainOverWidenedColumnTranslatesInBoundedWork([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertTranslatesInBoundedWork(depth => db.Person
				.Select(LeftDeepChainOverWidenedColumn(depth))
				.ToSqlQuery()
				.Sql);
		}

		[Test]
		public void LeftDeepChainInRecursiveCteTranslatesInBoundedWork([RecursiveCteContextSource] string context)
		{
			using var db = GetDataContext(context);

			AssertTranslatesInBoundedWork(depth => db
				.GetCte<Model.Person>(cte => db.Person
					.Select(p => new Model.Person { ID = p.ID })
					.Concat(cte
						.Where(c => c.ID < 3)
						.Select(RecursiveStepWithLeftDeepChain(depth))))
				.ToSqlQuery()
				.Sql);
		}

		[Test]
		public void CoalesceChainOfValuesTranslatesInBoundedWork([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertTranslatesInBoundedWork(depth => db.Person
				.Select(CoalesceChainOfValues(depth))
				.ToSqlQuery()
				.Sql);
		}

		[Test]
		public void CoalesceChainInPredicateTranslatesInBoundedWork([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertTranslatesInBoundedWork(depth => db.Person
				.Where(CoalesceChainOfValuesComparedWithOne(depth))
				.ToSqlQuery()
				.Sql);
		}

		[Test]
		public void NestedComparisonTranslatesInBoundedWork([DataSources] string context, [Values] NestedComparisonShape shape)
		{
			using var db = GetDataContext(context);

			// the work grows with the cube of the depth: measured at most 35 MB here, and over 250 MB where a level doubles it
			var depth = shape == NestedComparisonShape.PredicateChain ? 16 : 12;

			AssertTranslatesInBoundedWork(d => db.Person
				.Where(NestedComparison(shape, d))
				.ToSqlQuery()
				.Sql, 96, depth);

			AssertTranslatesInBoundedWork(d => db.Person
				.Select(NestedComparison(shape, d))
				.ToSqlQuery()
				.Sql, 96, depth);
		}
	}
}
