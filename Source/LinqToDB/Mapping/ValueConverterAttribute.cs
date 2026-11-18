using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using System.Threading;

using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Reflection;

namespace LinqToDB.Mapping
{
	[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, Inherited = true, AllowMultiple = true)]
	public class ValueConverterAttribute : MappingAttribute
	{
		/// <summary>
		/// ValueConverter for mapping Database Values to Model values.
		/// </summary>
		public IValueConverter? ValueConverter { get; set; }

		/// <summary>
		/// Returns <see cref="IValueConverter"/> for specific column.
		/// </summary>
		public virtual IValueConverter? GetValueConverter(ColumnDescriptor columnDescriptor)
		{
			if (ValueConverter != null)
				return ValueConverter;

			if (ConverterType == null)
				return null;

			var dynamicConverter = (IValueConverter)TypeAccessor.GetAccessor(ConverterType).CreateInstance();
			return dynamicConverter;
		}

		/// <summary>
		/// Gets or sets converter type. ConverterType should implement <see cref="IValueConverter"/> interface, should have public constructor with no parameters.
		/// </summary>
		public Type? ConverterType { get; set; }

		public override string GetObjectID()
		{
			return string.Create(CultureInfo.InvariantCulture, $".{Configuration}.{IdentifierBuilder.GetObjectID(ConverterType)}.{GetConverterID(ValueConverter)}.");
		}

		// Two schemas that convert one member differently must not share an identity, or whichever reaches the
		// mapping caches first converts for both.
		static string GetConverterID(IValueConverter? converter)
		{
			if (converter == null)
				return string.Empty;

			return string.Create(
				CultureInfo.InvariantCulture,
				$"{IdentifierBuilder.GetObjectID(converter.GetType())}:{(converter.HandlesNulls ? 1 : 0)}:{GetLambdaID(converter.ToProviderExpression)}:{GetLambdaID(converter.FromProviderExpression)}");

			// An expression is identified by its text, which shows a captured variable by name, and a delegate, an array or
			// another object by its type only. Captured values of a simple type are read into the text; a delegate is
			// identified by its method and the instance it closes over, and any other object by its instance, so one helper
			// called with different arguments gives different identities.
			static string GetLambdaID(LambdaExpression lambda)
			{
				var instances = new List<object>();

				var expression = lambda.Transform(instances, static (found, e) =>
				{
					if (e is MemberExpression && e.TryEvaluateCapturedValue(out var value))
					{
						if (value != null && !IsSimpleValue(value))
							found.Add(value);

						return Expression.Constant(value, e.Type);
					}

					if (e is ConstantExpression { Value: { } constant } && !IsSimpleValue(constant))
						found.Add(constant);

					return e;
				});

				var id = IdentifierBuilder.GetObjectID(expression).ToString(CultureInfo.InvariantCulture);

				foreach (var instance in instances)
				{
					id += instance is Delegate d
						? "+" + IdentifierBuilder.GetObjectID(d.Method) + ":" + (d.Target == null ? string.Empty : GetInstanceID(d.Target))
						: "+" + GetInstanceID(instance);
				}

				return id;
			}
		}

		// shown by value in the expression text
		static bool IsSimpleValue(object value)
		{
			return value is string or decimal or DateTime or DateTimeOffset or TimeSpan or Guid or Enum || value.GetType().IsPrimitive;
		}

		// weak, so an identity does not keep a closure or a captured value alive
		static readonly ConditionalWeakTable<object, string> _instanceIDs = new();
		static          int                                  _instanceCounter;

		static string GetInstanceID(object instance)
		{
			return _instanceIDs.GetValue(instance, static _ => Interlocked.Increment(ref _instanceCounter).ToString(CultureInfo.InvariantCulture));
		}
	}
}
