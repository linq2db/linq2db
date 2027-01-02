using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.RegularExpressions;

using LinqToDB;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	/// <summary>
	/// Generated operator-precedence matrix: every cell is an expression whose correct SQL grouping gives a
	/// different result from the grouping a dialect would apply if the brackets were missing, evaluated on the
	/// server (<see cref="Sql.AsSql{T}(T)"/>) and compared with the .NET result.
	/// </summary>
	[TestFixture]
	public class OperatorPrecedenceTests : TestBase
	{
		// true: every cell logs a message-free verdict line into the baseline and the test passes, so two baseline
		// revisions can be compared cell by cell (master vs branch); false: every red cell fails the test.
		static bool RecordVerdicts => false;

		[Table]
		sealed class PrecedenceRow
		{
			[PrimaryKey]          public int    Id { get; set; }
			[Column]              public int    A  { get; set; }
			[Column]              public int    B  { get; set; }
			[Column]              public int    C  { get; set; }
			[Column]              public int?   N  { get; set; }
			[Column(Length = 10)] public string S  { get; set; } = null!;
		}

		static readonly PrecedenceRow[] Rows =
		[
			new() { Id = 1, A = 48, B = 4, C = 2, N = 3,    S = "x" },
			new() { Id = 2, A = 90, B = 6, C = 3, N = null, S = "y" },
			new() { Id = 3, A = 72, B = 6, C = 2, N = 1,    S = "z" },
		];

		// a cell runs on the first set that can tell its groupings apart; the next three serve the remainder cells (every
		// remainder of the first set is 0), the rest a few cells each, mostly a prefix or a bitwise operator beside a division
		static readonly PrecedenceRow[][] RowSets =
		[
			Rows,
			[new() { Id = 1, A = 46, B = 10, C = 4, N = 3, S = "x" }],
			[new() { Id = 1, A = 48, B = 10, C = 2, N = 3, S = "x" }],
			[new() { Id = 1, A = 46, B = 10, C = 3, N = 3, S = "x" }],
			[new() { Id = 1, A = 60, B = 5,  C = 2, N = 3, S = "x" }],
			[new() { Id = 1, A = 60, B = 4,  C = 1, N = 3, S = "x" }],
			[new() { Id = 1, A = 4,  B = 6,  C = 2, N = 3, S = "x" }],
			[new() { Id = 1, A = 5,  B = 3,  C = 1, N = 3, S = "x" }],
			[new() { Id = 1, A = 60, B = 1,  C = 2, N = 3, S = "x" }],
			[new() { Id = 1, A = 60, B = 5,  C = -1, N = 3, S = "x" }],
		];

		// integer division semantics differ by provider (Access divides as floating point); a cell whose correct
		// grouping divides inexactly is skipped, so a red cell means grouping and nothing else
		sealed class ExactDivisionVisitor : ExpressionVisitor
		{
			public static readonly ExactDivisionVisitor Instance = new();

			static readonly MethodInfo _exactDivide = typeof(ExactDivisionVisitor).GetMethod(nameof(ExactDivide), BindingFlags.NonPublic | BindingFlags.Static)!;

			static int ExactDivide(int x, int y)
			{
				if (y == 0 || x % y != 0)
					throw new ArithmeticException("inexact division");

				return x / y;
			}

			protected override Expression VisitBinary(BinaryExpression node)
			{
				if (node.NodeType == ExpressionType.Divide && node.Type == typeof(int))
					return Expression.Call(_exactDivide, Visit(node.Left), Visit(node.Right));

				return base.VisitBinary(node);
			}
		}

		sealed class Holder
		{
			public int Value = -5;
		}

		static readonly Holder _negativeHolder = new();

		static readonly ParameterExpression R = Expression.Parameter(typeof(PrecedenceRow), "r");

		static readonly Expression A = Expression.Property(R, nameof(PrecedenceRow.A));
		static readonly Expression B = Expression.Property(R, nameof(PrecedenceRow.B));
		static readonly Expression C = Expression.Property(R, nameof(PrecedenceRow.C));
		static readonly Expression N = Expression.Property(R, nameof(PrecedenceRow.N));
		static readonly Expression S = Expression.Property(R, nameof(PrecedenceRow.S));

		static readonly MethodInfo AsSqlMethod     = typeof(Sql).GetMethod(nameof(Sql.AsSql))!;
		static readonly MethodInfo AsNotNullMethod = typeof(Sql).GetMethod(nameof(Sql.AsNotNull))!;
		static readonly MethodInfo ConcatMethod    = typeof(string).GetMethod(nameof(string.Concat), [typeof(object), typeof(object)])!;
		static readonly MethodInfo JoinMethod      = typeof(string).GetMethod(nameof(string.Join), [typeof(string), typeof(object[])])!;
		static readonly MethodInfo StartsWithMethod = typeof(string).GetMethod(nameof(string.StartsWith), [typeof(string)])!;
		static readonly MethodInfo PowMethod       = typeof(Math).GetMethod(nameof(Math.Pow))!;
		static readonly MethodInfo IntToStringMethod = typeof(int).GetMethod(nameof(int.ToString), Type.EmptyTypes)!;
		static readonly MethodInfo BetweenMethod   = typeof(Sql)
			.GetMethods()
			.Single(m => m.Name == nameof(Sql.Between) && !m.GetParameters()[0].ParameterType.IsGenericType)
			.MakeGenericMethod(typeof(int));
		static readonly MethodInfo ContainsMethod  = typeof(Enumerable)
			.GetMethods()
			.Single(m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2)
			.MakeGenericMethod(typeof(int));
		static readonly MethodInfo DistinctMethod  = typeof(Sql)
			.GetMethods()
			.Single(m => m.Name == nameof(Sql.IsDistinctFrom) && m.GetParameters()[1].ParameterType == m.GetGenericArguments()[0])
			.MakeGenericMethod(typeof(int?));
		static readonly MethodInfo RunCellMethod   = typeof(OperatorPrecedenceTests).GetMethod(nameof(RunCell), BindingFlags.NonPublic | BindingFlags.Static)!;

		static readonly (string Name, ExpressionType Type)[] IntOps =
		[
			("Add", ExpressionType.Add),
			("Sub", ExpressionType.Subtract),
			("Mul", ExpressionType.Multiply),
			("Div", ExpressionType.Divide),
			("Mod", ExpressionType.Modulo),
			("And", ExpressionType.And),
			("Or",  ExpressionType.Or),
			("Xor", ExpressionType.ExclusiveOr),
		];

		static readonly (string Name, ExpressionType Type)[] ArithmeticOps =
		[
			("Add", ExpressionType.Add),
			("Sub", ExpressionType.Subtract),
			("Mul", ExpressionType.Multiply),
			("Div", ExpressionType.Divide),
		];

		// prefix kinds: unary minus, bitwise not, negative literal, inlined negative parameter
		static readonly (string Name, Func<Expression, Expression> Apply, bool Inline)[] Prefixes =
		[
			("Neg",      Expression.Negate,                                                                false),
			("Not",      Expression.Not,                                                                   false),
			("NegLit",   _ => Expression.Constant(-5),                                                     false),
			("NegParam", _ => Expression.Field(Expression.Constant(_negativeHolder), nameof(Holder.Value)), true),
		];

		[Sql.Expression("{0} + {1}", Precedence = Precedence.Additive,       ServerSideOnly = true)]
		static int TemplateAdd(int x, int y) => x + y;

		[Sql.Expression("{0} - {1}", Precedence = Precedence.Subtraction,    ServerSideOnly = true)]
		static int TemplateSub(int x, int y) => x - y;

		[Sql.Expression("{0} * {1}", Precedence = Precedence.Multiplicative, ServerSideOnly = true)]
		static int TemplateMul(int x, int y) => x * y;

		[Sql.Expression("{0} / {1}", Precedence = Precedence.Multiplicative, ServerSideOnly = true)]
		static int TemplateDiv(int x, int y) => x / y;

		// a precedence between two constants maps to the nearest one (Additive)
		[Sql.Expression("{0} + {1}", Precedence = Precedence.Additive + 1,   ServerSideOnly = true)]
		static int TemplateAddOffset(int x, int y) => x + y;

		// default (Primary) class: every operator argument is bracketed for it, as before the precedence table
		[Sql.Expression(ProviderName.PostgreSQL, "{0}::text", ServerSideOnly = true)]
		static string TemplateAsText(int x) => x.ToString(CultureInfo.InvariantCulture);

		// a non-Primary template: an argument above its class is not bracketed for the class, only for the ::
		[Sql.Expression(ProviderName.PostgreSQL, "{0} || {1}::text", Precedence = Precedence.Concatenate, ServerSideOnly = true)]
		static string TemplateConcatText(string s, int x) => s + x.ToString(CultureInfo.InvariantCulture);

		// an operator template declared Primary, as a user would write it
		[Sql.Expression(ProviderName.PostgreSQL, "{0} AT TIME ZONE 'UTC'", ServerSideOnly = true)]
		static DateTime TemplateAtUtc(DateTime x) => x;

		[Sql.Expression("{0} = {1}", Precedence = Precedence.Comparison, IsPredicate = true, ServerSideOnly = true)]
		static bool TemplateEquals(int x, int y) => x == y;

		sealed class UnknownOperatorBuilder : Sql.IExtensionCallBuilder
		{
			public void Build(Sql.ISqlExtensionBuilder builder)
			{
				builder.ResultExpression = new SqlBinaryExpression(typeof(int), builder.GetExpression("x")!, "@@", builder.GetExpression("y")!);
			}
		}

		[Sql.Extension("", ServerSideOnly = true, BuilderType = typeof(UnknownOperatorBuilder))]
		static int UnknownOperator([ExprParameter] int x, [ExprParameter] int y) => throw new ServerSideOnlyException(nameof(UnknownOperator));

		[Sql.Expression("{0}-{1}", Precedence = Precedence.Subtraction, ServerSideOnly = true)]
		static int TemplateTightSub(int x, int y) => x - y;

		[Sql.TableExpression("(SELECT * FROM PrecedenceRow r WHERE r.A-{3} > 60 AND r.Id > {4}\n) {1}")]
		static IQueryable<PrecedenceRow> TightSubRows(IDataContext db, int value, int id) =>
			db.GetTable<PrecedenceRow>(null, (MethodInfo)MethodBase.GetCurrentMethod()!, db, value, id);

		// declared as a comparison, as users write it, but PostgreSQL and DuckDB rank ~ with ||
		[Sql.Expression("{0} ~ {1}", Precedence = Precedence.Comparison, IsPredicate = true, ServerSideOnly = true)]
		static bool TemplateMatches(string x, string y) => Regex.IsMatch(x, y);

		[Sql.Expression("Abs({0})", ServerSideOnly = true)]
		static int TemplateCall(int x) => Math.Abs(x);

		[Sql.Expression("Coalesce( {0} , {1}, ',')", ServerSideOnly = true)]
		static string TemplateCallOfTwo(string x, string y) => x ?? y;

		[Sql.Expression("Abs({0} * 2)", ServerSideOnly = true)]
		static int TemplateCallOverOperator(int x) => Math.Abs(x * 2);

		[Sql.Expression("Abs(2 - {0})", ServerSideOnly = true)]
		static int TemplateCallAfterOperator(int x) => Math.Abs(2 - x);

		[Sql.Expression("~{0}", Precedence = Precedence.Unary, ServerSideOnly = true)]
		static int TemplateNot(int x) => ~x;

		[Sql.Expression("-{0}", Precedence = Precedence.Unary, ServerSideOnly = true)]
		static int TemplateNegate(int x) => -x;

		// the same argument once as a whole function argument and once as an operand
		[Sql.Expression("Abs({0}) * {0}", Precedence = Precedence.Multiplicative, ServerSideOnly = true)]
		static int TemplateCallAndOperand(int x) => Math.Abs(x) * x;

		static readonly (string Name, MethodInfo Method)[] Templates =
		[
			("TAdd",       typeof(OperatorPrecedenceTests).GetMethod(nameof(TemplateAdd),       BindingFlags.NonPublic | BindingFlags.Static)!),
			("TSub",       typeof(OperatorPrecedenceTests).GetMethod(nameof(TemplateSub),       BindingFlags.NonPublic | BindingFlags.Static)!),
			("TMul",       typeof(OperatorPrecedenceTests).GetMethod(nameof(TemplateMul),       BindingFlags.NonPublic | BindingFlags.Static)!),
			("TDiv",       typeof(OperatorPrecedenceTests).GetMethod(nameof(TemplateDiv),       BindingFlags.NonPublic | BindingFlags.Static)!),
			("TAddOffset", typeof(OperatorPrecedenceTests).GetMethod(nameof(TemplateAddOffset), BindingFlags.NonPublic | BindingFlags.Static)!),
		];

		public static readonly string[] Parents =
		[
			"Add", "Sub", "Mul", "Div", "Mod", "And", "Or", "Xor",
			"Neg", "Not", "Concat", "ToString", "Pow", "Predicate",
		];

		sealed record Cell(string Id, Expression Body, Expression? Misparse, bool InlineParameters = false);

		static Expression Op(ExpressionType type, Expression left, Expression right) => Expression.MakeBinary(type, left, right);

		static Expression Pre((string Name, Func<Expression, Expression> Apply, bool Inline) prefix, Expression operand) => prefix.Apply(operand);

		static Expression ToDouble(Expression e) => Expression.Convert(e, typeof(double));

		static Expression Box(Expression e) => Expression.Convert(e, typeof(object));

		static Expression Concat(Expression left, Expression right) => Expression.Call(ConcatMethod, Box(left), Box(right));

		static Expression Flag(Expression condition) => Expression.Condition(condition, Expression.Constant(1), Expression.Constant(0));

		static IEnumerable<Cell> CellsFor(string parent)
		{
			var binary = IntOps.FirstOrDefault(o => o.Name == parent);

			if (binary.Name != null)
			{
				var p = binary.Type;

				foreach (var (q, qt) in IntOps)
				{
					// left child: a Q b P c; a missing bracket reads as a Q (b P c)
					yield return new Cell($"{parent}({q}(a,b),c)", Op(p, Op(qt, A, B), C), Op(qt, A, Op(p, B, C)));
					// right child: a P b Q c; a missing bracket reads as (a P b) Q c
					yield return new Cell($"{parent}(a,{q}(b,c))", Op(p, A, Op(qt, B, C)), Op(qt, Op(p, A, B), C));
					// transparent wrapper around the child
					yield return new Cell($"{parent}(AsNotNull({q}(a,b)),c)", Op(p, Expression.Call(AsNotNullMethod.MakeGenericMethod(typeof(int)), Op(qt, A, B)), C), Op(qt, A, Op(p, B, C)));
					yield return new Cell($"{parent}(a,AsNotNull({q}(b,c)))", Op(p, A, Expression.Call(AsNotNullMethod.MakeGenericMethod(typeof(int)), Op(qt, B, C))), Op(qt, Op(p, A, B), C));
				}

				// a raw "/" template divides as floating point on some dialects (DuckDB), so it is no bitwise operand
				foreach (var (t, method) in Templates.Where(x => x.Name != "TDiv" || p is not (ExpressionType.And or ExpressionType.Or or ExpressionType.ExclusiveOr)))
				{
					// a template is opaque: its declared class decides how it groups as an operand
					yield return new Cell($"{parent}({t}(a,b),c)", Op(p, Expression.Call(method, A, B), C), null);
					yield return new Cell($"{parent}(a,{t}(b,c))", Op(p, A, Expression.Call(method, B, C)), null);
					// a template ending in a negative literal: the minus must not reach over the parent
					// (-6 divides every A exactly)
					yield return new Cell($"{parent}({t}(a,NegLit),c)", Op(p, Expression.Call(method, A, Expression.Constant(-6)), C), null);
				}

				foreach (var pre in Prefixes)
				{
					// prefix operand: P(a, -b) and P(-b, c); a prefix that reaches too far reads -(b P c)
					yield return new Cell($"{parent}(a,{pre.Name}(b))", Op(p, A, Pre(pre, B)), null, pre.Inline);
					yield return new Cell($"{parent}({pre.Name}(b),c)", Op(p, Pre(pre, B), C), pre.Name is "Neg" or "Not" ? Pre(pre, Op(p, B, C)) : null, pre.Inline);

					// a P pre(b Q c): only a prefix that binds looser than Q takes b Q c without brackets, else (a P pre(b)) Q c
					if (pre.Name is "Neg" or "Not")
					{
						foreach (var (q, qt) in IntOps)
							yield return new Cell($"{parent}(a,{pre.Name}({q}(b,c)))", Op(p, A, Pre(pre, Op(qt, B, C))), Op(qt, Op(p, A, Pre(pre, B)), C));
					}

					// triples: (a Q pre(b)) P c; a prefix that reaches over P reads a Q pre(b P c)
					foreach (var (q, qt) in IntOps)
					{
						var misparse = pre.Name is "Neg" or "Not" ? Op(qt, A, Pre(pre, Op(p, B, C))) : null;
						yield return new Cell($"{parent}({q}(a,{pre.Name}(b)),c)", Op(p, Op(qt, A, Pre(pre, B)), C), misparse, pre.Inline);
					}
				}

				yield break;
			}

			switch (parent)
			{
				case "Neg":
				case "Not":
				{
					var pre = Prefixes.Single(x => x.Name == parent);

					foreach (var (q, qt) in IntOps)
					{
						// pre(a Q b); a missing bracket reads pre(a) Q b
						yield return new Cell($"{parent}({q}(a,b))", Pre(pre, Op(qt, A, B)), Op(qt, Pre(pre, A), B));
						yield return new Cell($"{parent}(AsNotNull({q}(a,b)))", Pre(pre, Expression.Call(AsNotNullMethod.MakeGenericMethod(typeof(int)), Op(qt, A, B))), Op(qt, Pre(pre, A), B));
					}

					// prefix over a prefix: must never render as a "--" comment
					foreach (var inner in Prefixes)
						yield return new Cell($"{parent}({inner.Name}(b))", Pre(pre, Pre(inner, B)), null, inner.Inline);

					// prefix over a product with a negative literal on its left
					yield return new Cell($"{parent}(Mul(NegLit,b))", Pre(pre, Op(ExpressionType.Multiply, Expression.Constant(-5), B)), null);
					break;
				}

				case "Concat":
				{
					foreach (var (q, qt) in IntOps)
					{
						yield return new Cell($"Concat(s,{q}(a,b))",      Concat(S, Op(qt, A, B)), null);
						yield return new Cell($"Concat({q}(a,b),s)",      Concat(Op(qt, A, B), S), null);
						// the string column goes first: a non-string first item is a separate defect (#6200)
						yield return new Cell($"Join(s,{q}(b,c),c)",      Expression.Call(JoinMethod, Expression.Constant(","), Expression.NewArrayInit(typeof(object), Box(S), Box(Op(qt, B, C)), Box(C))), null);
						yield return new Cell($"Concat(s,Concat(s,{q}(a,b)))", Concat(S, Concat(S, Op(qt, A, B))), null);

						// a middle item is followed by the concatenation operator: one that is a prefix, and one that ends in one
						foreach (var pre in Prefixes.Where(x => x.Name is "Neg" or "Not"))
							yield return new Cell($"Join(s,{pre.Name}({q}(b,c)),c)", Expression.Call(JoinMethod, Expression.Constant(","), Expression.NewArrayInit(typeof(object), Box(S), Box(Pre(pre, Op(qt, B, C))), Box(C))), null);

						foreach (var pre in Prefixes)
							yield return new Cell($"Join(s,{q}(a,{pre.Name}(b)),c)", Expression.Call(JoinMethod, Expression.Constant(","), Expression.NewArrayInit(typeof(object), Box(S), Box(Op(qt, A, Pre(pre, B))), Box(C))), null, pre.Inline);
					}

					foreach (var pre in Prefixes)
					{
						yield return new Cell($"Concat(s,{pre.Name}(a))", Concat(S, Pre(pre, A)), null, pre.Inline);
						yield return new Cell($"Concat({pre.Name}(a),s)", Concat(Pre(pre, A), S), null, pre.Inline);
					}

					break;
				}

				case "ToString":
				{
					foreach (var (q, qt) in IntOps)
						yield return new Cell($"ToString({q}(a,b))", Expression.Call(Op(qt, A, B), IntToStringMethod), null);

					foreach (var pre in Prefixes.Where(x => x.Name is "Neg" or "Not"))
						yield return new Cell($"ToString({pre.Name}(a))", Expression.Call(Pre(pre, A), IntToStringMethod), null);

					break;
				}

				case "Pow":
				{
					foreach (var (q, qt) in ArithmeticOps)
					{
						// base: (a Q b) ^ 2; a missing bracket reads a Q b ^ 2
						yield return new Cell($"Pow({q}(b,c),2)", Expression.Call(PowMethod, ToDouble(Op(qt, B, C)), Expression.Constant(2.0)), Op(qt, ToDouble(B), Expression.Call(PowMethod, ToDouble(C), Expression.Constant(2.0))));
						// exponent: c ^ (b Q c); a missing bracket reads c ^ b Q c
						yield return new Cell($"Pow(c,{q}(b,c))", Expression.Call(PowMethod, ToDouble(C), ToDouble(Op(qt, B, C))), Op(qt, Expression.Call(PowMethod, ToDouble(C), ToDouble(B)), ToDouble(C)));
						// power as a child of an arithmetic operator
						yield return new Cell($"{q}(Pow(b,2),c)", Op(qt, Expression.Call(PowMethod, ToDouble(B), Expression.Constant(2.0)), ToDouble(C)), null);
					}

					yield return new Cell("Pow(Neg(b),2)",         Expression.Call(PowMethod, ToDouble(Expression.Negate(B)), Expression.Constant(2.0)), Expression.Negate(Expression.Call(PowMethod, ToDouble(B), Expression.Constant(2.0))));
					yield return new Cell("Neg(Pow(b,2))",         Expression.Negate(Expression.Call(PowMethod, ToDouble(B), Expression.Constant(2.0))), null);
					yield return new Cell("Pow(c,Pow(c,c))",       Expression.Call(PowMethod, ToDouble(C), Expression.Call(PowMethod, ToDouble(C), ToDouble(C))), Expression.Call(PowMethod, Expression.Call(PowMethod, ToDouble(C), ToDouble(C)), ToDouble(C)));
					// a power left operand ending in a prefix minus
					yield return new Cell("Pow(Pow(c,Neg(b)),c)",  Expression.Call(PowMethod, Expression.Call(PowMethod, ToDouble(C), ToDouble(Expression.Negate(B))), ToDouble(C)), Expression.Call(PowMethod, ToDouble(C), Expression.Negate(Expression.Call(PowMethod, ToDouble(B), ToDouble(C)))));
					yield return new Cell("Pow(AsNotNull(Add(b,c)),2)", Expression.Call(PowMethod, ToDouble(Expression.Call(AsNotNullMethod.MakeGenericMethod(typeof(int)), Op(ExpressionType.Add, B, C))), Expression.Constant(2.0)), null);
					break;
				}

				case "Predicate":
				{
					foreach (var (q, qt) in IntOps)
					{
						yield return new Cell($"Eq({q}(a,b),c)",          Flag(Expression.Equal(Op(qt, A, B), C)), null);
						yield return new Cell($"Lt(c,{q}(a,b))",          Flag(Expression.LessThan(C, Op(qt, A, B))), null);
						yield return new Cell($"Between({q}(a,b),c,a)",   Flag(Expression.Call(BetweenMethod, Op(qt, A, B), C, A)), null);
						yield return new Cell($"Between(a,{q}(b,c),a)",  Flag(Expression.Call(BetweenMethod, A, Op(qt, B, C), A)), null);
						yield return new Cell($"In({q}(a,b))",            Flag(Expression.Call(ContainsMethod, Expression.Constant(new[] { 52, 96, 2, 192, 15, 12, 0, 4, 1 }), Op(qt, A, B))), null);
						yield return new Cell($"IsNull({q}(a,n))",        Flag(Expression.Equal(Expression.MakeBinary(qt, Expression.Convert(A, typeof(int?)), N), Expression.Constant(null, typeof(int?)))), null);
						// the pattern matches the first row, so a dropped bracket cannot give the same answer everywhere
						yield return new Cell($"Like(Concat(s,{q}(a,b)))", Flag(Expression.Call(Concat(S, Op(qt, A, B)), StartsWithMethod, Expression.Constant(string.Concat("x", Evaluate(Op(qt, A, B), Rows[0]))))), null);
						yield return new Cell($"NotAnd({q}(a,b))",        Flag(Expression.AndAlso(Expression.Not(Expression.GreaterThan(Op(qt, A, B), C)), Expression.LessThan(B, A))), null);
						// a nullable operand keeps IS DISTINCT FROM from simplifying to <> (DECODE on Oracle)
						yield return new Cell($"Distinct({q}(a,b),n)",    Flag(Expression.Call(DistinctMethod, Expression.Convert(Op(qt, A, B), typeof(int?)), N)), null);
						yield return new Cell($"Distinct(n,{q}(a,b))",    Flag(Expression.Call(DistinctMethod, N, Expression.Convert(Op(qt, A, B), typeof(int?)))), null);

						// an operand ending in a prefix operator: what follows it is the predicate's operator text
						foreach (var pre in Prefixes.Where(x => x.Name is "Neg" or "Not"))
						{
							yield return new Cell($"IsNull({q}(a,{pre.Name}(n)))",     Flag(Expression.Equal(Expression.MakeBinary(qt, Expression.Convert(A, typeof(int?)), Pre(pre, N)), Expression.Constant(null, typeof(int?)))), null);
							yield return new Cell($"Between({q}(a,{pre.Name}(b)),c,a)", Flag(Expression.Call(BetweenMethod, Op(qt, A, Pre(pre, B)), C, A)), null);
							yield return new Cell($"Between(c,{q}(a,{pre.Name}(b)),a)", Flag(Expression.Call(BetweenMethod, C, Op(qt, A, Pre(pre, B)), A)), null);
						}
					}

					// a template placeholder followed by operator text in the template, fed an operand ending in a prefix
					foreach (var (t, method) in Templates.Where(x => x.Name != "TDiv"))
						foreach (var pre in Prefixes.Where(x => x.Name is "Neg" or "Not"))
							yield return new Cell($"{t}(Mul(a,{pre.Name}(b)),c)", Expression.Call(method, Op(ExpressionType.Multiply, A, Pre(pre, B)), C), null);

					foreach (var pre in Prefixes)
					{
						yield return new Cell($"Eq({pre.Name}(a),c)", Flag(Expression.Equal(Pre(pre, A), C)), null, pre.Inline);
						yield return new Cell($"Eq(c,{pre.Name}(a))", Flag(Expression.Equal(C, Pre(pre, A))), null, pre.Inline);
					}

					break;
				}

				default:
					throw new InvalidOperationException($"Unknown parent family {parent}");
			}
		}

		enum Verdict { Green, Red, Error, Skipped }

		static object? Evaluate(Expression body, PrecedenceRow row)
		{
			var compiled = Expression
				.Lambda(body, R)
				.Compile();

			return compiled.DynamicInvoke(row);
		}

		// null when the cell cannot be evaluated in .NET (division by zero, overflow) or both groupings agree on every row
		static object?[]? ExpectedFor(Cell cell, PrecedenceRow[] rows)
		{
			var expected = new object?[rows.Length];
			var differs  = cell.Misparse == null;

			for (var i = 0; i < rows.Length; i++)
			{
				try
				{
					expected[i] = Evaluate(ExactDivisionVisitor.Instance.Visit(cell.Body), rows[i]);
				}
				catch (TargetInvocationException ex) when (ex.InnerException is ArithmeticException)
				{
					return null;
				}

				if (cell.Misparse != null && !differs)
				{
					try
					{
						differs = !Same(expected[i], Evaluate(cell.Misparse, rows[i]));
					}
					catch (TargetInvocationException ex) when (ex.InnerException is ArithmeticException)
					{
						differs = true;
					}
				}
			}

			return differs ? expected : null;
		}

		static bool Same(object? x, object? y)
		{
			if (x is double dx && y is double dy)
				return Math.Abs(dx - dy) <= 1e-9 * Math.Max(1, Math.Max(Math.Abs(dx), Math.Abs(dy)));

			if (x is double || y is double)
				return Same(Convert.ToDouble(x, CultureInfo.InvariantCulture), Convert.ToDouble(y, CultureInfo.InvariantCulture));

			return Equals(x, y);
		}

		static object?[] RunCell<T>(ITable<PrecedenceRow> table, Expression body)
		{
			var selector = Expression.Lambda<Func<PrecedenceRow, T>>(Expression.Call(AsSqlMethod.MakeGenericMethod(typeof(T)), body), R);

			return table
				.OrderBy(r => r.Id)
				.Select(selector)
				.AsEnumerable()
				.Select(v => (object?)v)
				.ToArray();
		}

		// all cells of one batch in a single query, one column per cell; per row, the cell values in cell order
		static object?[][] RunBatch(ITable<PrecedenceRow> table, IReadOnlyList<Cell> cells)
		{
			var columns  = cells.Select(c => Box(Expression.Call(AsSqlMethod.MakeGenericMethod(c.Body.Type), c.Body)));
			var selector = Expression.Lambda<Func<PrecedenceRow, object?[]>>(Expression.NewArrayInit(typeof(object), columns), R);

			return table
				.OrderBy(r => r.Id)
				.Select(selector)
				.ToArray();
		}

		static Verdict Judge(object?[] actual, object?[] expected)
		{
			if (actual.Length != expected.Length)
				return Verdict.Red;

			var same = actual
				.Zip(expected, Same)
				.All(x => x);

			return same ? Verdict.Green : Verdict.Red;
		}

		[Test]
		public void Matrix([DataSources] string context, [ValueSource(nameof(Parents))] string parent)
		{
			using var db = GetDataContext(context);

			var failures = new List<string>();
			var verdicts = new Dictionary<Cell, Verdict>();

			var pending = CellsFor(parent)
				.ToList();

			foreach (var rowSet in RowSets)
			{
				var runnable = new List<(Cell Cell, object?[] Expected)>();

				foreach (var cell in pending)
				{
					if (ExpectedFor(cell, rowSet) is { } expected)
						runnable.Add((cell, expected));
				}

				if (runnable.Count == 0)
					continue;

				pending.RemoveAll(cell => runnable.Exists(x => ReferenceEquals(x.Cell, cell)));

				RunCells(db, rowSet, runnable, verdicts, failures);
			}

			foreach (var cell in pending)
				verdicts[cell] = Verdict.Skipped;

			if (RecordVerdicts)
			{
				var verdictById = verdicts.ToDictionary(v => v.Key.Id, v => v.Value);

				foreach (var cell in CellsFor(parent))
				{
					var verdict = verdictById[cell.Id]
						.ToString()
						.ToLowerInvariant();

					BaselinesManager.LogQuery($"-- cell {parent}/{cell.Id}: {verdict}");
				}
			}

			if (!RecordVerdicts && failures.Count > 0)
				Assert.Fail(string.Join(Environment.NewLine, failures));

			if (RecordVerdicts && failures.Count > 0)
				TestContext.Out.WriteLine(string.Join(Environment.NewLine, failures));
		}

		static void RunCells(ITestDataContext db, PrecedenceRow[] rowSet, List<(Cell Cell, object?[] Expected)> runnable, Dictionary<Cell, Verdict> verdicts, List<string> failures)
		{
			using var table = db.CreateLocalTable(rowSet);

			var inline = db.InlineParameters;

			try
			{
				// one query per inline-parameters setting; when the combined query throws, every cell runs on its own
				foreach (var batch in runnable.GroupBy(x => x.Cell.InlineParameters))
				{
					db.InlineParameters = batch.Key;

					var cells = batch.ToList();

					var batchCells = cells
						.Select(x => x.Cell)
						.ToList();

					object?[][]? rows = null;

					try
					{
						rows = RunBatch(table, batchCells);
					}
					catch (Exception ex) when (ex is not AssertionException)
					{
						rows = null;
					}

					for (var i = 0; i < cells.Count; i++)
					{
						var (cell, expected) = cells[i];

						object?[] actual;

						if (rows != null)
						{
							actual = rows
								.Select(row => row[i])
								.ToArray();
						}
						else
						{
							try
							{
								actual = (object?[])RunCellMethod
									.MakeGenericMethod(cell.Body.Type)
									.Invoke(null, [table, cell.Body])!;
							}
							catch (TargetInvocationException ex)
							{
								verdicts[cell] = Verdict.Error;
								failures.Add($"{cell.Id}: {ex.InnerException?.GetType().Name}: {ex.InnerException?.Message}");
								continue;
							}
						}

						var verdict = Judge(actual, expected);
						verdicts[cell] = verdict;

						if (verdict == Verdict.Red)
							failures.Add($"{cell.Id}: expected [{string.Join(", ", expected)}], got [{string.Join(", ", actual)}]");
					}
				}
			}
			finally
			{
				db.InlineParameters = inline;
			}
		}

		// a cell no row set can separate checks nothing: a new one has to be added here on purpose
		[Test]
		public void MatrixSkipsOnlyKnownCells([ValueSource(nameof(Parents))] string parent)
		{
			var skipped = CellsFor(parent)
				.Where(cell => RowSets.All(rows => ExpectedFor(cell, rows) == null))
				.Select(cell => cell.Id)
				.ToArray();

			var known = SkippedCells.TryGetValue(parent, out var cells) ? cells : [];

			skipped.ShouldBe(known, string.Join(Environment.NewLine, skipped));
		}

		// both groupings give the same value for any operands, or for every row where the cell divides exactly
		static readonly Dictionary<string, string[]> SkippedCells = new(StringComparer.Ordinal)
		{
			["Add"] =
			[
				"Add(Add(a,b),c)", "Add(a,Add(b,c))", "Add(AsNotNull(Add(a,b)),c)", "Add(a,AsNotNull(Add(b,c)))",
				"Add(a,Sub(b,c))", "Add(a,AsNotNull(Sub(b,c)))",
				"Add(Sub(a,Neg(b)),c)", "Add(Sub(a,Not(b)),c)",
			],
			["Sub"] =
			[
				"Sub(Add(a,b),c)", "Sub(AsNotNull(Add(a,b)),c)",
				"Sub(a,Neg(Add(b,c)))", "Sub(a,Neg(Sub(b,c)))", "Sub(Sub(a,Neg(b)),c)",
				"Sub(a,Not(Add(b,c)))", "Sub(a,Not(Sub(b,c)))", "Sub(Sub(a,Not(b)),c)",
			],
			["Mul"] =
			[
				"Mul(Mul(a,b),c)", "Mul(a,Mul(b,c))", "Mul(AsNotNull(Mul(a,b)),c)", "Mul(a,AsNotNull(Mul(b,c)))",
				"Mul(a,Div(b,c))", "Mul(a,AsNotNull(Div(b,c)))",
				"Mul(Neg(b),c)", "Mul(a,Neg(Mul(b,c)))", "Mul(a,Neg(Div(b,c)))", "Mul(Mul(a,Neg(b)),c)",
			],
			["Div"] = ["Div(Neg(b),c)"],
			["Mod"] = ["Mod(Neg(b),c)"],
			["And"] = ["And(And(a,b),c)", "And(a,And(b,c))", "And(AsNotNull(And(a,b)),c)", "And(a,AsNotNull(And(b,c)))"],
			["Or"]  = ["Or(Or(a,b),c)", "Or(a,Or(b,c))", "Or(AsNotNull(Or(a,b)),c)", "Or(a,AsNotNull(Or(b,c)))"],
			["Xor"] =
			[
				"Xor(Xor(a,b),c)", "Xor(a,Xor(b,c))", "Xor(AsNotNull(Xor(a,b)),c)", "Xor(a,AsNotNull(Xor(b,c)))",
				"Xor(Not(b),c)", "Xor(a,Not(Xor(b,c)))", "Xor(Xor(a,Not(b)),c)",
			],
			["Neg"] =
			[
				"Neg(Mul(a,b))", "Neg(AsNotNull(Mul(a,b)))", "Neg(Div(a,b))", "Neg(AsNotNull(Div(a,b)))",
				"Neg(Mod(a,b))", "Neg(AsNotNull(Mod(a,b)))",
			],
			["Not"] = ["Not(Xor(a,b))", "Not(AsNotNull(Xor(a,b)))"],
		};

		// Access binds parameters by position and names every occurrence apart, so an operand rendered twice (once to
		// classify it, once for real) would add a parameter the SQL does not reference in that order
		[Test]
		public void PositionalParametersRenderOnce([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Rows);

			var p1 = 7;
			var p2 = 3;
			var p3 = -5;

			var query = table
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Neg  = Sql.AsSql(-(r.A + p1)),
					Cast = Sql.AsSql((long)(r.A * p2)),
					Diff = Sql.AsSql(-(r.A - Sql.ToSql(p3))),
				});

			AssertQuery(query);

			var sql = query.ToSqlQuery();

			// OleDb names its placeholders, ODBC writes ?: both bind by position
			var placeholders = Regex
				.Matches(sql.Sql, @"@\w+|\?")
				.Cast<Match>()
				.Select(m => m.Value.TrimStart('@'))
				.ToList();

			var names = sql.Parameters
				.Select(p => p.Name!.TrimStart('@'))
				.ToList();

			names
				.Count
				.ShouldBe(2);

			placeholders
				.Count
				.ShouldBe(names.Count, sql.Sql);

			if (!placeholders.Contains("?"))
				placeholders.ShouldBe(names);
		}

		// the subquery brings its own parentheses; the prefix operator must not add a second pair
		[Test]
		public void PrefixOverScalarSubqueryHasOneParenthesisPair([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Rows);

			var query = table
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Neg = Sql.AsSql(-table
						.Where(x => x.Id <= r.Id)
						.Max(x => x.A)),
					Not = Sql.AsSql(~table
						.Where(x => x.Id <= r.Id)
						.Max(x => x.B)),
				});

			AssertQuery(query);

			var sql = query
				.ToSqlQuery()
				.Sql;

			Regex
				.IsMatch(sql, @"-\(\s*SELECT")
				.ShouldBeTrue(sql);

			Regex
				.IsMatch(sql, @"~\(\s*SELECT")
				.ShouldBeTrue(sql);

			Regex
				.IsMatch(sql, @"[-~]\(\s*\(\s*SELECT")
				.ShouldBeFalse(sql);
		}

		// two minus signs side by side start a comment: a prefix minus over a negative literal, an inlined negative
		// parameter or an operator chain that starts with one must keep them apart
		[Test]
		public void NegationNeverRendersAComment([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Rows);

			db.InlineParameters = true;

			var p = -5;

			var query = table
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					NegatedProductOfNegative = Sql.AsSql(-(p * r.A)),
					NegatedProductByNegative = Sql.AsSql(-(r.A * p)),
					NegatedDifference        = Sql.AsSql(-(r.A - p)),
					NegatedLiteralPlus       = Sql.AsSql(-Sql.ToSql(p) + r.A),
					NegatedNegation          = Sql.AsSql(-(-r.A + r.B)),
				});

			AssertQuery(query);

			var sql = query
				.ToSqlQuery()
				.Sql;

			sql.ShouldNotContain("--", Case.Sensitive, sql);
		}

		// a minus written by the template and the minus of an inlined negative value are two tokens, never a comment
		[Test]
		public void TemplateMinusBeforeNegativeValue([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Rows);

			var value = -5;

			db.InlineParameters = true;

			var query = table
				.Where(r => TemplateTightSub(r.A, value) > 60 && r.Id > 2)
				.Select(r => new { r.Id, Difference = Sql.AsSql(TemplateTightSub(r.A, value)) });

			query
				.ToList()
				.ShouldBe([new { Id = 3, Difference = 77 }]);

			var sql = query
				.ToSqlQuery()
				.Sql;

			sql.ShouldNotContain("--", Case.Sensitive, sql);
		}

		// the same minus in raw SQL: as a comment it would drop the condition on Id
		[Test]
		public void RawSqlMinusBeforeNegativeValue([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB, TestProvName.AllClickHouse)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Rows);

			var value = -5;
			var id    = 2;

			db.InlineParameters = true;

			db
				.FromSql<PrecedenceRow>($"SELECT * FROM PrecedenceRow r WHERE r.A-{value} > 60 AND r.Id > {id}")
				.Select(r => r.Id)
				.ToList()
				.ShouldBe([3]);

			TightSubRows(db, value, id)
				.Select(r => r.Id)
				.ToList()
				.ShouldBe([3]);

			// inside a string literal the same two characters are text
			db
				.FromSql<PrecedenceRow>($"SELECT * FROM PrecedenceRow r WHERE 'A-{value}' = 'A--5' AND r.Id > {id}")
				.Select(r => r.Id)
				.ToList()
				.ShouldBe([3]);
		}

		// an inlined negative literal keeps its value inside a product and under a prefix minus; the minus of an exponent
		// does not make a literal negative
		[Test]
		public void NegativeLiteralOperands([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Rows);

			var negativeDecimal = -5.5m;
			var negativeDouble  = -5.5d;
			var small           = 1e-7d;

			var productOfNegativeDecimal = table
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(r.A * Sql.ToSql(negativeDecimal)));

			AssertQueryWithinDelta(productOfNegativeDecimal);

			var negatedNegativeDecimal = table
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(-Sql.ToSql(negativeDecimal) * r.B));

			AssertQueryWithinDelta(negatedNegativeDecimal);

			var productOfNegativeDouble = table
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(r.A * Sql.ToSql(negativeDouble)));

			AssertQueryWithinDelta(productOfNegativeDouble);

			var productOfExponent = table
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(r.A * Sql.ToSql(small)));

			AssertQueryWithinDelta(productOfExponent);

			var sql = productOfExponent
				.ToSqlQuery()
				.Sql;

			sql.ShouldNotContain("* (1", Case.Sensitive, sql);
		}

		// :: binds tighter than any operator: a Primary template keeps bracketing an operator argument, and the
		// DateDiff templates bracket a placeholder under :: whatever level its argument has
		[Test]
		public void PostfixCastKeepsTemplateArgumentsGrouped([IncludeDataSources(true, TestProvName.AllPostgreSQL)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Rows);

			var start = new DateTime(2020, 6, 15, 12, 0, 0);
			var end   = new DateTime(2023, 6, 15, 12, 0, 0);

			var query = table
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Text       = TemplateAsText(r.A + r.B),
					Joined     = TemplateConcatText(r.S, r.A * r.B),
					Padded     = Sql.ZeroPad(r.A + r.B, 5),
					YearsToUtc = Sql.DateDiff(Sql.DateParts.Year, start, TemplateAtUtc(end.AddDays(r.C))),
					YearsOfUtc = Sql.DateDiff(Sql.DateParts.Year, TemplateAtUtc(start.AddDays(r.C)), end),
				});

			var expected = Rows
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Text       = (r.A + r.B)
						.ToString(CultureInfo.InvariantCulture),
					Joined     = r.S + (r.A * r.B)
						.ToString(CultureInfo.InvariantCulture),
					Padded     = (string?)(r.A + r.B)
						.ToString("d5", CultureInfo.InvariantCulture),
					YearsToUtc = (int?)3,
					YearsOfUtc = (int?)3,
				})
				.ToList();

			query
				.ToList()
				.ShouldBe(expected);

			// a column under :: needs no brackets
			var sql = table
				.Select(r => Sql.ZeroPad(r.A, 5))
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("Lpad(r.\"A\"::text", Case.Sensitive, sql);

			// an inlined negative argument under :: is bracketed, although a template argument is not bracketed for it
			// elsewhere (INTERVAL {0} DAY)
			db.InlineParameters = true;

			var negative = -5;

			table
				.Select(r => TemplateAsText(Sql.ToSql(negative)))
				.First()
				.ShouldBe("-5");
		}

		// a placeholder that is a whole function argument is delimited by the call itself, so its argument needs no
		// brackets; one that the template puts next to an operator keeps them
		[Test]
		public void WholeFunctionArgumentRendersBare([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllPostgreSQL, TestProvName.AllSqlServer)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Rows);

			var query = table
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Call           = TemplateCall(r.B - r.A),
					CallOfTwo      = TemplateCallOfTwo(r.S + "1", r.S + "2"),
					CallOverOp     = TemplateCallOverOperator(r.A + r.B),
					CallAfterOp    = TemplateCallAfterOperator(r.A + r.B),
					CallAndOperand = TemplateCallAndOperand(r.B + r.C),
				});

			var expected = Rows
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Call           = Math.Abs(r.B - r.A),
					CallOfTwo      = r.S + "1",
					CallOverOp     = (r.A + r.B) * 2,
					CallAfterOp    = r.A + r.B - 2,
					CallAndOperand = (r.B + r.C) * (r.B + r.C),
				})
				.ToList();

			query
				.ToList()
				.ShouldBe(expected);

			var sql = query
				.ToSqlQuery()
				.Sql;

			Regex
				.IsMatch(sql, @"Abs\([^()]+ - [^()]+\)")
				.ShouldBeTrue(sql);

			Regex
				.IsMatch(sql, @"Coalesce\( (?!\()[^\n]+ , (?!\()[^\n]+, ','\)")
				.ShouldBeTrue(sql);

			Regex
				.IsMatch(sql, @"Abs\(\([^()]+ \+ [^()]+\) \* 2\)")
				.ShouldBeTrue(sql);

			Regex
				.IsMatch(sql, @"Abs\(\([^()]+ \+ [^()]+\)\) \* \([^()]+ \+ [^()]+\)")
				.ShouldBeTrue(sql);
		}

		// a negative literal or an operator under a postfix :: cast keeps its brackets: -5.5::text reads -(5.5::text)
		[Test]
		public void PostfixCastKeepsNegativeOperandGrouped([IncludeDataSources(true, TestProvName.AllPostgreSQL, TestProvName.AllInformix)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Rows);

			db.InlineParameters = true;

			var negativeDecimal = -5.5m;
			var negativeInt     = -5;

			var query = table
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					DecimalText = Sql.AsSql(Sql.ConvertTo<string>.From(Sql.ToSql(negativeDecimal))),
					IntText     = Sql.AsSql(Sql.ConvertTo<string>.From(Sql.ToSql(negativeInt))),
					NegatedText = Sql.AsSql(Sql.ConvertTo<string>.From(-r.C)),
					SumText     = Sql.AsSql(Sql.ConvertTo<string>.From(r.A + r.B)),
					ProductText = Sql.AsSql(Sql.ConvertTo<string>.From(r.A * r.B)),
				});

			var expected = Rows
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					DecimalText = "-5.5",
					IntText     = "-5",
					NegatedText = (-r.C)
						.ToString(CultureInfo.InvariantCulture),
					SumText     = (r.A + r.B)
						.ToString(CultureInfo.InvariantCulture),
					ProductText = (r.A * r.B)
						.ToString(CultureInfo.InvariantCulture),
				})
				.ToList();

			query
				.ToList()
				.ShouldBe(expected);
		}

		// a concatenation binds tighter than a comparison, so where the table orders the two it renders bare as an operand
		[Test]
		public void ConcatOperandOfComparisonFollowsTheTable([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSQLite, TestProvName.AllOracle, TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);

			var value = "x";

			var query = db.Person
				.Where(p => p.MiddleName + "x" == value)
				.Select(p => p.ID);

			AssertQuery(query);

			var sql = query
				.ToSqlQuery()
				.Sql;

			// the precedence of SQL Server 2025's || is undocumented, and before 9.5 PostgreSQL sorts every other operator
			// below IS, which shares the comparison level: both keep the concatenation bracketed
			var bracketed = context.IsAnyOf(TestProvName.AllSqlServer2025Plus, TestProvName.AllPostgreSQL93Minus);

			// the concatenation ends in its 'x' literal, so a closing bracket before = is one around it
			Regex
				.IsMatch(sql, @"\)\s*=")
				.ShouldBe(bracketed, sql);
		}

		// T-SQL ranks a prefix minus below * and ~ above it, and both are unary templates: ~a * b reads (~a) * b
		[Test]
		public void UnaryTemplateKeepsItsArgumentGrouped([IncludeDataSources(true, TestProvName.AllSqlServer, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllSQLite, TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Rows);

			var query = table
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					NotOfProduct     = TemplateNot(r.A * r.B),
					NotOfSum         = TemplateNot(r.A + r.B),
					NegatedProduct   = TemplateNegate(r.A * r.B),
					NegatedSum       = TemplateNegate(r.A + r.B),
					ProductOfNegated = TemplateNegate(r.A) * r.B,
				});

			var expected = Rows
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					NotOfProduct     = ~(r.A * r.B),
					NotOfSum         = ~(r.A + r.B),
					NegatedProduct   = -(r.A * r.B),
					NegatedSum       = -(r.A + r.B),
					ProductOfNegated = -r.A * r.B,
				})
				.ToList();

			query
				.ToList()
				.ShouldBe(expected);
		}

		// x ~ '^' || s reads (x ~ '^') || s, no condition at all
		[Test]
		public void OperatorTemplateDeclaredComparisonKeepsItsArgumentsGrouped([IncludeDataSources(true, TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Rows);

			var query = table
				.Where(r => TemplateMatches(r.S, "^" + r.S))
				.OrderBy(r => r.Id)
				.Select(r => r.Id);

			query
				.ToList()
				.ShouldBe(Rows.Select(r => r.Id));
		}

		// a provider rewrites a non-integer remainder to cast its dividend; the rebuilt % keeps its right operand grouped
		[Test]
		public void NonIntegerRemainderKeepsItsGrouping([IncludeDataSources(true, TestProvName.AllSqlServer, ProviderName.SqlCe, TestProvName.AllPostgreSQL, TestProvName.AllClickHouse)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Rows);

			var query = table
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql((double)r.A % (r.B + r.C)));

			AssertQuery(query);
		}

		// PostgreSQL has no operator adding one timestamp to another: base + (end - start) keeps its brackets
		[Test]
		public void IntervalDifferenceKeepsItsGrouping([IncludeDataSources(true, TestProvName.AllPostgreSQL)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Rows);

			var start = new DateTime(2020, 1, 1);
			var end   = new DateTime(2020, 1, 11);

			var plain = table
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(start.AddDays(r.A) + (end.AddDays(r.B) - start)));

			AssertQuery(plain);

			// a shifted start is itself a sum: under the - it keeps its own brackets
			var shifted = table
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(start.AddDays(r.A) + (end.AddDays(r.B) - start.AddDays(r.C))));

			AssertQuery(shifted);
		}

		// clauses of the grouping rule that a value comparison cannot see: a right operand of the same operator keeps
		// its brackets unless the operator is associative, and a left-associative chain renders bare
		[Test]
		public void ShapesTheMatrixCannotReachRenderAsSpecified([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Rows);

			string SqlOf(Expression<Func<PrecedenceRow, int>> selector)
			{
				return table
					.Select(selector)
					.ToSqlQuery()
					.Sql;
			}

			SqlOf(r => Sql.AsSql(r.A + (r.B + r.C)))
				.ShouldContain("[r].[A] + ([r].[B] + [r].[C])");

			SqlOf(r => Sql.AsSql(r.A * (r.B * r.C)))
				.ShouldContain("[r].[A] * ([r].[B] * [r].[C])");

			SqlOf(r => Sql.AsSql(r.A & (r.B & r.C)))
				.ShouldContain("[r].[A] & [r].[B] & [r].[C]");

			SqlOf(r => Sql.AsSql(r.A + r.B - r.C))
				.ShouldContain("[r].[A] + [r].[B] - [r].[C]");

			SqlOf(r => Sql.AsSql(r.A - r.B - r.C))
				.ShouldContain("[r].[A] - [r].[B] - [r].[C]");

			SqlOf(r => Sql.AsSql(r.A * r.B * r.C))
				.ShouldContain("[r].[A] * [r].[B] * [r].[C]");

			SqlOf(r => Sql.AsSql(r.A / r.B * r.C))
				.ShouldContain("[r].[A] / [r].[B] * [r].[C]");

			// an operator without an entry in the table is unordered with every other one
			SqlOf(r => Sql.AsSql(UnknownOperator(r.A + r.B, r.C) * r.A))
				.ShouldContain("(([r].[A] + [r].[B]) @@ [r].[C]) * [r].[A]");

			// an expression predicate takes its expression's level: it is no parent that brackets it
			var predicate = table
				.Where(r => TemplateEquals(r.A, r.B) || r.C > 1)
				.ToSqlQuery()
				.Sql;

			predicate.ShouldContain("[r].[A] = [r].[B] OR", Case.Sensitive, predicate);
			predicate.ShouldNotContain("([r].[A] = [r].[B])", Case.Sensitive, predicate);
		}

		// a prefix operator after an infix one renders bare; one that ends a left operand still keeps the operator
		// after it from reaching into it
		[Test]
		public void PrefixRightOperandRendersBare([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllPostgreSQL)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(Rows);

			var query = table
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Product = Sql.AsSql(r.A * -r.B),
					Chain   = Sql.AsSql(r.A / -r.B * r.C),
					Masked  = Sql.AsSql(r.A & ~r.B),
				});

			AssertQuery(query);

			var sql = query
				.ToSqlQuery()
				.Sql;

			Regex
				.IsMatch(sql, @"\* \(-")
				.ShouldBeFalse(sql);

			Regex
				.IsMatch(sql, @"& \(~")
				.ShouldBeFalse(sql);
		}
	}
}
