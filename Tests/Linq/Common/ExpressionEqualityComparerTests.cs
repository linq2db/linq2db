using System;
using System.Collections.Generic;
using System.Linq.Expressions;

using LinqToDB.Internal.Expressions;

using NUnit.Framework;

using Shouldly;

namespace Tests.Common
{
	[TestFixture]
	public class ExpressionEqualityComparerTests
	{
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6458")]
		public void BlockLambdaComparesParametersByPosition([Values(1, 2)] int depth, [Values] bool swapParameters)
		{
			var x     = Expression.Parameter(typeof(int), "x");
			var y     = Expression.Parameter(typeof(int), "y");
			var left  = Expression.Parameter(typeof(int), "left");
			var right = Expression.Parameter(typeof(int), "right");

			Expression firstBody  = Expression.Subtract(x, y);
			Expression secondBody = swapParameters ? Expression.Subtract(right, left) : Expression.Subtract(left, right);

			for (var i = 0; i < depth; i++)
			{
				firstBody  = Expression.Block(firstBody);
				secondBody = Expression.Block(secondBody);
			}

			var first  = Expression.Lambda<Func<int, int, int>>(firstBody, x, y);
			var second = Expression.Lambda<Func<int, int, int>>(secondBody, left, right);

			ExpressionEqualityComparer.Instance.Equals(first, second)
				.ShouldBe(!swapParameters);
			ExpressionEqualityComparer.Instance.Equals(second, first)
				.ShouldBe(!swapParameters);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6458")]
		public void BlockLambdaWithSameNamesComparesParametersByPosition([Values(1, 2)] int depth, [Values] bool swapParameters)
		{
			var x1 = Expression.Parameter(typeof(int), "x");
			var y1 = Expression.Parameter(typeof(int), "y");
			var x2 = Expression.Parameter(typeof(int), "x");
			var y2 = Expression.Parameter(typeof(int), "y");

			Expression firstBody  = Expression.Subtract(x1, y1);
			Expression secondBody = Expression.Subtract(x2, y2);

			for (var i = 0; i < depth; i++)
			{
				firstBody  = Expression.Block(firstBody);
				secondBody = Expression.Block(secondBody);
			}

			// Same names on both sides: only the positional mapping tells (x, y) from (y, x).
			var first  = Expression.Lambda<Func<int, int, int>>(firstBody, x1, y1);
			var second = swapParameters
				? Expression.Lambda<Func<int, int, int>>(secondBody, y2, x2)
				: Expression.Lambda<Func<int, int, int>>(secondBody, x2, y2);

			ExpressionEqualityComparer.Instance
				.Equals(first, second)
				.ShouldBe(!swapParameters);
			ExpressionEqualityComparer.Instance
				.Equals(second, first)
				.ShouldBe(!swapParameters);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6575")]
		public void BlockDistinguishesLocalsFromLambdaParameters([Values] bool renameLocal, [Values] bool returnLocal)
		{
			static Expression<Func<int, int>> Make(string localName, bool readLocal)
			{
				var parameter = Expression.Parameter(typeof(int), "x");
				var local     = Expression.Variable(typeof(int), localName);
				var body      = Expression.Block([local], Expression.Assign(local, Expression.Constant(1)), readLocal ? local : parameter);
				return Expression.Lambda<Func<int, int>>(body, parameter);
			}

			var first    = Make("x", true);
			var second   = Make(renameLocal ? "y" : "x", returnLocal);
			var comparer = ExpressionEqualityComparer.Instance;

			first.Compile()(7)
				.ShouldBe(1);
			second.Compile()(7)
				.ShouldBe(returnLocal ? 1 : 7);
			comparer.Equals(first, second)
				.ShouldBe(returnLocal);
			comparer.Equals(second, first)
				.ShouldBe(returnLocal);
			if (returnLocal)
			{
				comparer.GetHashCode(first)
					.ShouldBe(comparer.GetHashCode(second));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6575")]
		public void SharedBlockBodyUsesTheInnermostBinding(
			[Values(ExpressionType.Add, ExpressionType.MemberInit, ExpressionType.ListInit)] ExpressionType shape,
			[Values] bool shadowParameter)
		{
			var parameter = Expression.Parameter(typeof(int), "x");
			var other     = Expression.Variable(typeof(int), "x");
			var value     = Expression.Add(parameter, Expression.Constant(1));
			var list      = Expression.New(typeof(List<int>));
			var capacity  = typeof(List<int>).GetProperty(nameof(List<>.Capacity))!;

			Expression shared = shape switch
			{
				ExpressionType.MemberInit => Expression.Property(Expression.MemberInit(list, Expression.Bind(capacity, value)), capacity),
				ExpressionType.ListInit   => Expression.Property(Expression.ListInit(list, value), "Item", Expression.Constant(0)),
				_                         => Expression.Block(value),
			};

			var first  = Expression.Lambda<Func<int, int>>(Expression.Block([parameter], shared), parameter);
			var second = Expression.Lambda<Func<int, int>>(Expression.Block([shadowParameter ? parameter : other], shared), parameter);

			first.Compile()(7)
				.ShouldBe(1);
			second.Compile()(7)
				.ShouldBe(shadowParameter ? 1 : 8);
			ExpressionEqualityComparer.Instance.Equals(first, second)
				.ShouldBe(shadowParameter);
			ExpressionEqualityComparer.Instance.Equals(second, first)
				.ShouldBe(shadowParameter);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6575")]
		public void BlockLocalsMatchByPositionAndLeaveOuterBindingsIntact([Values] bool swapLocals)
		{
			static Expression<Func<int, int>> Make(string name, bool swap)
			{
				var outer = Expression.Parameter(typeof(int), name);
				var local = Expression.Variable(typeof(int), name);
				ParameterExpression[] locals = swap ? [local, outer] : [outer, local];
				var inner = Expression.Block(locals, Expression.Subtract(outer, local));
				return Expression.Lambda<Func<int, int>>(Expression.Add(inner, outer), outer);
			}

			var first  = Make("x", false);
			var second = Make("y", swapLocals);

			ExpressionEqualityComparer.Instance.Equals(first, second)
				.ShouldBe(!swapLocals);
			ExpressionEqualityComparer.Instance.Equals(second, first)
				.ShouldBe(!swapLocals);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6575")]
		public void NestedDeclarationsDoNotOutliveTheirScope([Values] bool declareInLambda)
		{
			var x = Expression.Parameter(typeof(int), "x");
			var y = Expression.Parameter(typeof(int), "y");
			var z = Expression.Parameter(typeof(int), "z");

			// The first tree redeclares its outer parameter in the nested scope, the second one declares another variable.
			var first  = Expression.Lambda<Func<int, int>>(Expression.Add(Nested(x), x), x);
			var second = Expression.Lambda<Func<int, int>>(Expression.Add(Nested(z), y), y);

			ExpressionEqualityComparer.Instance.Equals(first, second)
				.ShouldBeTrue();
			ExpressionEqualityComparer.Instance.Equals(second, first)
				.ShouldBeTrue();

			Expression Nested(ParameterExpression variable) => declareInLambda
				? Expression.Invoke(Expression.Lambda<Func<int, int>>(variable, variable), Expression.Constant(0))
				: Expression.Block([variable], variable);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6575")]
		public void BlockDistinguishesFreeAndBoundParameters([Values] bool readFree)
		{
			var local      = Expression.Variable(typeof(int), "x");
			var otherLocal = Expression.Variable(typeof(int), "x");
			var free       = Expression.Parameter(typeof(int), "x");
			var first      = Expression.Block([local], free);
			var second     = Expression.Block([otherLocal], readFree ? Expression.Parameter(typeof(int), "x") : otherLocal);

			ExpressionEqualityComparer.Instance.Equals(first, second)
				.ShouldBe(readFree);
			ExpressionEqualityComparer.Instance.Equals(second, first)
				.ShouldBe(readFree);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6575")]
		public void SharedLoopUsesTheInnermostBinding([Values] bool shadowOnRight, [Values] bool declareInsideLoop)
		{
			var parameter = Expression.Parameter(typeof(int), "x");
			var other     = Expression.Variable(typeof(int), "x");
			var exit      = Expression.Label(typeof(int));
			var jump      = Expression.Break(exit, parameter);
			var loop      = Expression.Loop(declareInsideLoop ? Expression.Block([parameter], jump) : jump, exit);

			var first  = Expression.Lambda<Func<int, int>>(Expression.Block([parameter], loop), parameter);
			var second = Expression.Lambda<Func<int, int>>(Expression.Block([shadowOnRight ? parameter : other], loop), parameter);

			var sameBinding = shadowOnRight || declareInsideLoop;
			first.Compile()(7)
				.ShouldBe(0);
			second.Compile()(7)
				.ShouldBe(sameBinding ? 0 : 7);

			var comparer = ExpressionEqualityComparer.Instance;
			(comparer.Equals(first, second), comparer.Equals(second, first))
				.ShouldBe((sameBinding, sameBinding));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6575")]
		public void UnsupportedComparisonRestoresBindings()
		{
			var left     = Expression.Parameter(typeof(int), "left");
			var right    = Expression.Parameter(typeof(int), "right");
			var first    = Expression.Lambda(Expression.Loop(Expression.Empty()), left);
			var second   = Expression.Lambda(Expression.Loop(Expression.Empty()), right);
			var comparer = ExpressionEqualityComparer.Instance;

			Assert.That(() => comparer.Equals(first, second), Throws.TypeOf<InvalidOperationException>());
			comparer.Equals(left, right)
				.ShouldBeFalse();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6575")]
		public void IdenticalOpaqueExpressionWithinABlockComparesEqual()
		{
			var loop   = Expression.Loop(Expression.Empty());
			var first  = Expression.Block([Expression.Variable(typeof(int), "x")], loop);
			var second = Expression.Block([Expression.Variable(typeof(int), "x")], loop);

			ExpressionEqualityComparer.Instance.Equals(first, second)
				.ShouldBeTrue();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6575")]
		public void ChangeTypeOverASharedOperandUsesTheInnermostBinding([Values] bool sameLocal, [Values] bool sameNode)
		{
			var local  = Expression.Variable(typeof(int), "x");
			var other  = Expression.Variable(typeof(int), "y");
			var shared = new ChangeTypeExpression(local, typeof(long));
			var first  = Expression.Block([local], shared);
			var second = Expression.Block(
				[sameLocal ? local : other],
				sameNode ? shared : new ChangeTypeExpression(local, typeof(long)));

			ExpressionEqualityComparer.Instance.Equals(first, second)
				.ShouldBe(sameLocal);
			ExpressionEqualityComparer.Instance.Equals(second, first)
				.ShouldBe(sameLocal);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6575")]
		public void ChangeTypeOverSeparateOperandsAgreesWithItsHashCode()
		{
			var x        = Expression.Variable(typeof(int), "x");
			var y        = Expression.Variable(typeof(int), "y");
			var first    = Expression.Block([x], new ChangeTypeExpression(x, typeof(long)));
			var second   = Expression.Block([y], new ChangeTypeExpression(y, typeof(long)));
			var comparer = ExpressionEqualityComparer.Instance;

			comparer.Equals(first, second)
				.ShouldBe(comparer.GetHashCode(first) == comparer.GetHashCode(second));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6575")]
		public void SharedNodeUnderTheSameDeclarationsIsNotCompared()
		{
			var parameter = Expression.Parameter(typeof(int), "x");
			var shared    = new CountingExpression();
			var first     = Expression.Lambda<Func<int, int>>(Expression.Add(parameter, shared), parameter);
			var second    = Expression.Lambda<Func<int, int>>(Expression.Add(parameter, shared), parameter);

			ExpressionEqualityComparer.Instance.Equals(first, second)
				.ShouldBeTrue();
			shared.Comparisons
				.ShouldBe(0);
		}

		sealed class CountingExpression : Expression
		{
			public int Comparisons { get; private set; }

			public override ExpressionType NodeType => ExpressionType.Extension;
			public override Type           Type     => typeof(int);

			public override bool Equals(object? obj)
			{
				Comparisons++;
				return ReferenceEquals(this, obj);
			}

			public override int GetHashCode() => 0;
		}
	}
}
