using System;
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
	}
}
