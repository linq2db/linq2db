using System;

namespace LinqToDB.Internal.DataProvider.Firebird
{
	public class Firebird4SqlExpressionConvertVisitor : Firebird3SqlExpressionConvertVisitor
	{
		public Firebird4SqlExpressionConvertVisitor(bool allowModify) : base(allowModify)
		{
		}

		// INT128 holds 2^64 - 1
		protected override bool IsNativeUnsigned(Type unsignedType) => false;
		protected override bool HasDecimalBitwiseOperators          => true;
	}
}
