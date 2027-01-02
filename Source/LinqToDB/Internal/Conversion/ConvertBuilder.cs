using System;
using System.Collections.Generic;
using System.Data.SqlTypes;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;

using LinqToDB.Common;
using LinqToDB.Expressions;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Reflection;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Conversion
{
	public static class ConvertBuilder
	{
		internal static readonly MethodInfo DefaultConverter = MemberHelper.MethodOf(() => ConvertDefault(null!, typeof(int)));

		static object ConvertDefault(object value, Type conversionType)
		{
			try
			{
				return Convert.ChangeType(value, conversionType, Thread.CurrentThread.CurrentCulture);
			}
			catch (Exception ex)
			{
				throw new LinqToDBConvertException($"Cannot convert value '{value}: {value.GetType().FullName}' to type '{conversionType.FullName}'", ex);
			}
		}

		static Expression? GetCtor(Type from, Type to, Expression p)
		{
			var ctor = to.GetConstructorCoercing(from);

			if (ctor == null)
				return null;

			var ptype = ctor.GetParameters()[0].ParameterType;

			if (ptype != from)
				p = Expression.Convert(p, ptype);

			return Expression.New(ctor, p);
		}

		static Expression? GetValueOrDefault(Type from, Type to, Expression p)
		{
			if (!from.IsNullableType || to != from.UnwrapNullableType())
				return null;

			var mi = from.GetMethodEx("GetValueOrDefault", BindingFlags.Instance | BindingFlags.Public);

			if (mi == null)
				return null;

			return Expression.Call(p, mi);
		}

		static Expression? GetValue(Type from, Type to, Expression p)
		{
			var pi = from.GetProperty("Value");

			if (pi != null)
			{
				return pi.PropertyType == to ? Expression.Property(p, pi) : null;
			}

			var fi = from.GetField("Value");

			if (fi != null && fi.FieldType == to)
				return Expression.Field(p, fi);

			return null;
		}

		static Expression? GetOperator(Type from, Type to, Expression p)
		{
			var op =
				to.GetMethodCoercing("op_Implicit", from) ??
				to.GetMethodCoercing("op_Explicit", from);

			if (op != null)
			{
				Type oppt = op.GetParameters()[0].ParameterType;
				Type pt   = p.Type;

				if (oppt.IsNullableType && !pt.IsNullableType)
					p = GetCtor(pt, oppt, p)!;

				return Expression.Convert(p, to, op);
			}

			op =
				from.GetMethodEx(to, "op_Implicit", from) ??
				from.GetMethodEx(to, "op_Explicit", from);

			if (op != null)
			{
				Type oppt = op.GetParameters()[0].ParameterType;
				Type pt   = p.Type;

				if (oppt.IsNullableType && !pt.IsNullableType)
					p = GetCtor(pt, oppt, p)!;

				return Expression.Convert(p, to, op);
			}

			return null;
		}

		static bool IsConvertible(Type type)
		{
			return !type.IsEnum
				&& type.TypeCode
					is TypeCode.Boolean
					or TypeCode.Byte
					or TypeCode.SByte
					or TypeCode.Int16
					or TypeCode.Int32
					or TypeCode.Int64
					or TypeCode.UInt16
					or TypeCode.UInt32
					or TypeCode.UInt64
					or TypeCode.Single
					or TypeCode.Double
					or TypeCode.Decimal
					or TypeCode.Char;
		}

		static Expression? GetConversion(Type from, Type to, Expression p)
		{
			if (
				(IsConvertible(from) && IsConvertible(to) && to != typeof(bool)) 
				|| (from.IsAssignableFrom(to) && to.IsAssignableFrom(from))
			)
			{
				return Expression.ConvertChecked(p, to);
			}

		 	return null;
		}

		static readonly Type[] ParseParameters = new[] { typeof(string), typeof(IFormatProvider) };

		static Expression? GetParse(Type from, Type to, Expression p)
		{
			if (from != typeof(string))
				return null;

			var mi = to.GetMethodEx("Parse", ParseParameters);

			if (mi != null)
				return Expression.Call(mi, p, Expression.Property(null, typeof(CultureInfo), nameof(CultureInfo.InvariantCulture)));

			mi = to.GetMethodEx("Parse", from);

			if (mi != null)
				return Expression.Convert(p, to, mi);

			mi = to.GetMethodEx("Parse", typeof(SqlString));

			if (mi != null)
			{
				p = GetCtor(from, typeof(SqlString), p)!;
				return Expression.Convert(p, to, mi);
			}

			return null;
		}

		static readonly Type[] ToStringInvariantArgTypes = new[]{ typeof(IFormatProvider) };

		static Expression? GetToStringInvariant(Type from, Type to, Expression p)
		{
			if (to != typeof(string) || from.IsNullableType)
				return null;

			var invariant = Expression.Property(null, typeof(CultureInfo), nameof(CultureInfo.InvariantCulture));

			// object has no ToString(IFormatProvider): format a boxed value with the invariant culture instead of the
			// parameterless ToString(), which uses the current culture ("1,5" under de-DE). Boxed dates do not go through
			// the schema's DateTime/DateOnly converters.
			if (from == typeof(object))
				return Expression.Call(Methods.System.Convert_ObjectToString, p, invariant);

			var mi = from.GetMethodEx("ToString", ToStringInvariantArgTypes);
			return mi != null ? Expression.Call(p, mi, invariant) : null;
		}

		static Expression? GetToString(Type from, Type to, Expression p)
		{
			if (to != typeof(string) || from.IsNullableType)
				return null;

			var mi = from.GetMethodEx("ToString", []);
			return mi != null ? Expression.Call(p, mi) : null;
		}

		static Expression? GetParseEnum(Type from, Type to, Expression p)
		{
			if (from != typeof(string) || !to.IsEnum)
				return null;

			var values = Enum.GetValues(to);
			var names  = Enum.GetNames (to);

			var dic = new Dictionary<string,object>(StringComparer.Ordinal);

			for (var i = 0; i < values.Length; i++)
			{
				var val = values.GetValue(i)!;
				var lv  = (long)Convert.ChangeType(val, typeof(long), Thread.CurrentThread.CurrentCulture)!;
				var lvs = lv.ToString(NumberFormatInfo.InvariantInfo);

				dic[lvs] = val;

				if (lv > 0)
					dic["+" + lvs] = val;
			}

			for (var i = 0; i < values.Length; i++)
				dic[names[i].ToLowerInvariant()] = values.GetValue(i)!;

			for (var i = 0; i < values.Length; i++)
				dic[names[i]] = values.GetValue(i)!;

			var cases = dic
				.GroupBy(v => v.Value, v => v.Key)
				.Select(g => Expression.SwitchCase(Expression.Constant(g.Key), g.Select(Expression.Constant)));

			var expr = Expression.Switch(
				p,
				Expression.Convert(
					Expression.Call(DefaultConverter,
						Expression.Convert(p, typeof(string)),
						Expression.Constant(to)),
					to),
				[.. cases]);

			return expr;
		}

		static object ThrowLinqToDBException(string text)
		{
			throw new LinqToDBConvertException(text);
		}

		static readonly MethodInfo _throwLinqToDBConvertException = MemberHelper.MethodOf(() => ThrowLinqToDBException(null!));

		static Expression? GetToEnum(Type from, Type to, Expression expression, MappingSchema mappingSchema)
		{
			if (!to.IsEnum)
				return null;

			var toFields = mappingSchema.GetMapValues(to)!;

			var fromType = from;

			if (fromType.IsNullableType)
				fromType = fromType.UnwrapNullableType();

			var fromTypeFields = toFields
				.Select(f => new { f.OrigValue, attrs = f.MapValues.Where(a => a.Value == null || a.Value.GetType() == fromType).ToList() })
				.ToList();

			if (fromTypeFields.TrueForAll(f => f.attrs.Count != 0))
			{
				var cases = fromTypeFields
					.Select(f => (
						value: f.OrigValue,
						attrs: f.attrs
							.Where (a => string.Equals(a.Configuration, f.attrs[0].Configuration, StringComparison.Ordinal))
							.Select(a => a.Value ?? mappingSchema.GetDefaultValue(from))
							.ToList()
					))
					.ToList();

				var ambiguityMappings =
					from c in cases
					from a in c.attrs
					group c by a into g
					where g.Skip(1).Any()
					select g;

				var ambiguityMapping = ambiguityMappings.FirstOrDefault();

				if (ambiguityMapping != null)
				{
					var enums = ambiguityMapping.ToList();

					return Expression.Convert(
						Expression.Call(
							_throwLinqToDBConvertException,
							Expression.Constant(
								$"Mapping ambiguity. MapValue({ambiguityMapping.Key}) attribute is defined for both '{to.FullName}.{enums[0].value}' and '{to.FullName}.{enums[1].value}'.")),
							to);
				}

				var expr = Expression.Switch(
					expression,
					Expression.Convert(
						Expression.Call(DefaultConverter,
							Expression.Convert(expression, typeof(object)),
							Expression.Constant(to)),
						to),
					cases
						.Select(f =>
							Expression.SwitchCase(
								Expression.Constant(f.value),
								f.attrs.Select(a => Expression.Constant(a, from)))
						)
						.ToArray()
				);

				return expr;
			}

			if (fromTypeFields.Exists(f => f.attrs.Exists(a => a.Value != null)))
			{
				var field = fromTypeFields.First(f => f.attrs.Count == 0);

				return Expression.Convert(
					Expression.Call(
						_throwLinqToDBConvertException,
						Expression.Constant(
							$"Inconsistent mapping. '{to.FullName}.{field.OrigValue}' does not have MapValue(<{from.FullName}>) attribute.")
					),
					to
				);
			}

			return null;
		}

		static Expression? GetFromEnum(Type from, Type to, Expression expression, MappingSchema mappingSchema)
		{
			if (!from.IsEnum)
				return null;

			var fromFields = mappingSchema.GetMapValues(from)!;

			var valueType = to;
			if (valueType.IsNullableType)
				valueType = valueType.UnwrapNullableType();

			var toTypeFields = fromFields
				.Select(f => ( 
					f.OrigValue,
					Attrs: f.MapValues
						.OrderBy(a =>
						{
							var idx = a.Configuration == null ?
								int.MaxValue :
								Array.IndexOf(mappingSchema.ConfigurationList, a.Configuration);
							return idx < 0 ? int.MaxValue : idx;
						})
						.ThenBy(a => !a.IsDefault)
						.ThenBy(a => a.Value == null)
						.FirstOrDefault(a => a.Value == null || a.Value.GetType() == valueType)
				))
				.ToList();

			if (toTypeFields.TrueForAll(f => f.Attrs != null))
			{
				var cases = toTypeFields
					.Select(f => Expression.SwitchCase(
						Expression.Constant(f.Attrs!.Value ?? mappingSchema.GetDefaultValue(to), to),
						Expression.Constant(f.OrigValue)
					));

				var expr = Expression.Switch(
					expression,
					Expression.Convert(
						Expression.Call(DefaultConverter,
							Expression.Convert(expression, typeof(object)),
							Expression.Constant(to)),
						to),
					[.. cases]
				);

				return expr;
			}

			if (toTypeFields.Exists(f => f.Attrs != null))
			{
				(var origValue, _) = toTypeFields.First(f => f.Attrs == null);

				return Expression.Convert(
					Expression.Call(
						_throwLinqToDBConvertException,
						Expression.Constant(
							$"Inconsistent mapping. '{from.FullName}.{origValue}' does not have MapValue(<{to.FullName}>) attribute."
						)
					),
					to
				);
			}

			if (to.IsEnum)
			{
				var toFields = mappingSchema.GetMapValues(to)!;

				var dic = new Dictionary<MapValue,MapValue>();
				var cl  = mappingSchema.ConfigurationList.Concat(new[] { "", null }).Select((c,i) => (c, i)).ToArray();

				foreach (var toField in toFields)
				{
					if (toField.MapValues.Length == 0)
						return null;

					var toAttr = toField.MapValues[0];

					toAttr = toField.MapValues.FirstOrDefault(a => string.Equals(a.Configuration, toAttr.Configuration, StringComparison.Ordinal) && a.IsDefault) ?? toAttr;

					var fromAttrs = fromFields
						.Where(f => f.MapValues.Any(a =>
							a.Value?.Equals(toAttr.Value) ?? toAttr.Value == null))
						.ToList();

					if (fromAttrs.Count == 0)
						return null;

					if (fromAttrs.Count > 1)
					{
						var fattrs =
							from f in fromAttrs
							let a = f.MapValues.First(a => a.Value?.Equals(toAttr.Value) ?? toAttr.Value == null)
							from c in cl
							where string.Equals(a.Configuration, c.c, StringComparison.Ordinal)
							orderby c.i
							select f;

						fromAttrs = fattrs.Take(1).ToList();
					}

					var prev = dic
						.Where (a => a.Value.OrigValue.Equals(fromAttrs[0].OrigValue))
						.Select(pair => new { To = pair.Key, From = pair.Value })
						.FirstOrDefault();

					if (prev != null)
					{
						return Expression.Convert(
							Expression.Call(
								_throwLinqToDBConvertException,
								Expression.Constant(
									string.Format(
										CultureInfo.InvariantCulture,
										"Mapping ambiguity. '{0}.{1}' can be mapped to either '{2}.{3}' or '{2}.{4}'.",
										from.FullName, fromAttrs[0].OrigValue,
										to.FullName,
										prev.To.OrigValue,
										toField.OrigValue
									)
								)
							),
							to
						);
					}

					dic.Add(toField, fromAttrs[0]);
				}

				if (dic.Count > 0)
				{
					var cases = dic.Select(f => Expression.SwitchCase(
							Expression.Constant(f.Key.  OrigValue),
							Expression.Constant(f.Value.OrigValue)));

					var expr = Expression.Switch(
							expression,
							Expression.Convert(
								Expression.Call(DefaultConverter,
									Expression.Convert(expression, typeof(object)),
									Expression.Constant(to)),
								to),
							cases.ToArray());

					return expr;
				}
			}

			return null;
		}

		record struct Conversion(Expression Expression, bool IsSchemaSpecific);

		static Conversion? GetConverter(MappingSchema mappingSchema, Expression expr, Type from, Type to)
		{
			if (from == to)
				return new(expr, false);

			var le = Converter.GetConverter(from, to);

			if (le != null)
				return new(le.GetBody(expr), false);

			var lex = mappingSchema.TryGetConvertExpression(from, to);

			if (lex != null)
				return new(lex.GetBody(expr), true);

			var cex = mappingSchema.GetConvertExpression(from, to, false, false);

			if (cex != null)
				return new(cex.GetBody(expr), true);

			var ex =
				GetFromEnum  (from, to, expr, mappingSchema) ??
				GetToEnum    (from, to, expr, mappingSchema);

			if (ex != null)
				return new(ex, true);

			ex =
				GetConversion       (from, to, expr) ??
				GetCtor             (from, to, expr) ??
				GetValueOrDefault   (from, to, expr) ??
				GetValue            (from, to, expr) ??
				GetOperator         (from, to, expr) ??
				GetParse            (from, to, expr) ??
				GetToStringInvariant(from, to, expr) ??
				GetToString         (from, to, expr) ??
				GetParseEnum        (from, to, expr);

			return ex != null ? new(ex, false) : null;
		}

		static Conversion? ConvertUnderlying(
			MappingSchema mappingSchema,
			Expression    expr,
			Type from, Type ufrom,
			Type to,   Type uto)
		{
			Conversion? ex = null;

			if (from != ufrom)
			{
				var cp = Expression.Convert(expr, ufrom);

				ex = GetConverter(mappingSchema, cp, ufrom, to);
			}

			if (ex == null && to != uto)
			{
				ex = GetConverter(mappingSchema, expr, from, uto);

				if (ex != null)
					ex = new(Expression.Convert(ex.Value.Expression, to), ex.Value.IsSchemaSpecific);
			}

			if (ex == null && from != ufrom && to != uto)
			{
				var cp = Expression.Convert(expr, ufrom);

				ex = GetConverter(mappingSchema, cp, ufrom, uto);

				if (ex != null)
					ex = new(Expression.Convert(ex.Value.Expression, to), ex.Value.IsSchemaSpecific);
			}

			return ex;
		}

		public static ConverterLambda GetConverter(MappingSchema? mappingSchema, Type from, Type to)
		{
			mappingSchema ??= MappingSchema.Default;

			var p  = Expression.Parameter(from, "p");

			if (from == to)
				return new(Expression.Lambda(p, p), null, false);

			if (to == typeof(object))
				return new(Expression.Lambda(Expression.Convert(p, typeof(object)), p), null, false);

			var ex =
				GetConverter     (mappingSchema, p, from, to) ??
				ConvertUnderlying(mappingSchema, p, from, from.UnwrapNullableType(), to, to.UnwrapNullableType()) ??
				ConvertUnderlying(mappingSchema, p, from, from.ToUnderlying(),       to, to.ToUnderlying());

			LambdaExpression? ne = null;

			if (ex != null)
			{
				ne = Expression.Lambda(ex.Value.Expression, p);

				if (from.IsNullableType)
					ex = new(
						Expression.Condition(ExpressionHelper.Property(p, nameof(Nullable<>.HasValue)), ex.Value.Expression, new DefaultValueExpression(mappingSchema, to)),
						ex.Value.IsSchemaSpecific);
				else if (from.IsClass)
					ex = new(
						Expression.Condition(Expression.NotEqual(p, Expression.Constant(null, from)), ex.Value.Expression, new DefaultValueExpression(mappingSchema, to)),
						ex.Value.IsSchemaSpecific);
			}

			if (ex != null)
				return new(Expression.Lambda(ex.Value.Expression, p), ne, ex.Value.IsSchemaSpecific);

			if (to.IsNullableType)
			{
				var uto = to.UnwrapNullableType();

				var defex = Expression.Call(DefaultConverter,
					Expression.Convert(p, typeof(object)),
					Expression.Constant(uto)) as Expression;

				if (defex.Type != uto)
					defex = Expression.Convert(defex, uto);

				defex = GetCtor(uto, to, defex)!;

				return new(Expression.Lambda(defex, p), ne, false);
			}
			else
			{
				var defex = Expression.Call(DefaultConverter,
					Expression.Convert(p, typeof(object)),
					Expression.Constant(to)) as Expression;

				if (defex.Type != to)
					defex = Expression.Convert(defex, to);

				return new(Expression.Lambda(defex, p), ne, false);
			}
		}

		#region Default Enum Mapping Type

		public static Type? GetDefaultMappingFromEnumType(MappingSchema mappingSchema, Type enumType)
		{
			var type = enumType.UnwrapNullableType();

			if (!type.IsEnum)
				return null;

			var allFieldsMapped      = true;
			Type? valuesType         = null;
			var allValuesHasSameType = true;
			var hasNullValue         = false;

			var enumMappings = mappingSchema.GetMapValues(type)!;

			foreach (var values in enumMappings)
			{
				if (values.MapValues.Length == 0)
					allFieldsMapped = false;
				else
				{
					// we don't just take first attribute to not break previous implementation
					// which prefered IsDefault=true value if many values specified
					var isDefault = false;

					// look for default value
					foreach (var attr in values.MapValues)
					{
						if (attr.IsDefault)
						{
							if (attr.Value != null)
							{
								if (valuesType == null)
									valuesType = attr.Value.GetType();
								else if (valuesType != attr.Value.GetType())
									allValuesHasSameType = false;
							}
							else
								hasNullValue = true;

							isDefault = true;
							break;
						}
					}

					if (!isDefault)
					{
						var attr = values.MapValues[0];
						if (attr.Value != null)
						{
							if (valuesType == null)
								valuesType = attr.Value.GetType();
							else if (valuesType != attr.Value.GetType())
								allValuesHasSameType = false;
						}
						else
							hasNullValue = true;
					}
				}
			}

			Type defaultType;

			if (allFieldsMapped && valuesType != null && allValuesHasSameType)
				defaultType = valuesType;
			else
				defaultType =
					   mappingSchema.GetDefaultFromEnumType(enumType)
					?? mappingSchema.GetDefaultFromEnumType(typeof(Enum))
					?? Enum.GetUnderlyingType(type);

			if ((enumType.IsNullableType || hasNullValue) && !defaultType.IsNullableOrReferenceType)
				defaultType = defaultType.AsNullable();

			return defaultType;
		}

		/// <summary>
		/// Returns the enum that <paramref name="type"/> maps onto, or <see langword="null"/> when it is not an enum, maps
		/// onto a value, or the mappings form a cycle. A nullable enum maps the way the enum does, onto the nullable enum.
		/// </summary>
		public static Type? GetMappedEnum(MappingSchema mappingSchema, Type type)
		{
			var enumType = type.UnwrapNullableType();
			var mapped   = GetNext(mappingSchema, enumType);

			if (mapped == null)
				return null;

			var visited = new HashSet<Type> { enumType };

			for (var next = mapped; next != null; next = GetNext(mappingSchema, next.UnwrapNullableType()))
			{
				if (!visited.Add(next.UnwrapNullableType()))
					return null;
			}

			return type.IsNullableType ? mapped.MakeNullable() : mapped;

			static Type? GetNext(MappingSchema mappingSchema, Type enumType)
			{
				var mapped = GetDefaultMappingFromEnumType(mappingSchema, enumType);

				return mapped?.UnwrapNullableType().IsEnum == true ? mapped : null;
			}
		}

		/// <summary>
		/// Returns the type that a column of <paramref name="enumType"/> is stored as: the default mapping of the last enum
		/// in the chain of enums it maps onto.
		/// </summary>
		internal static Type? GetEnumStorageType(MappingSchema mappingSchema, Type enumType)
		{
			while (GetMappedEnum(mappingSchema, enumType) is { } mapped)
				enumType = mapped;

			return GetDefaultMappingFromEnumType(mappingSchema, enumType);
		}

		/// <summary>
		/// Returns the conversion between an enum and the enum it maps onto, in either direction. A registered converter or
		/// a <see cref="MapValueAttribute"/> that relates the two decides it, otherwise members with the same number
		/// correspond.
		/// </summary>
		public static LambdaExpression GetMappedEnumConverter(MappingSchema mappingSchema, Type from, Type to, ConversionType conversionType)
		{
			if (!CorrespondByNumber(mappingSchema, from, to, conversionType))
				return mappingSchema.GetConvertExpression(from, to, conversionType: conversionType)!;

			var p = Expression.Parameter(from, "p");

			if (!from.IsNullableType || to.IsNullableType)
				return Expression.Lambda(Expression.ConvertChecked(p, to), p);

			return Expression.Lambda(
				Expression.Condition(
					ExpressionHelper.Property(p, nameof(Nullable<>.HasValue)),
					Expression.ConvertChecked(ExpressionHelper.Property(p, nameof(Nullable<>.Value)), to),
					new DefaultValueExpression(mappingSchema, to)),
				p);
		}

		/// <summary>
		/// Converts a value of an enum to the enum it maps onto. A number that the other enum cannot hold is refused.
		/// </summary>
		internal static object? ChangeToMappedEnum(MappingSchema mappingSchema, object? value, Type from, Type to)
		{
			if (value is not Enum || !CorrespondByNumber(mappingSchema, from, to, ConversionType.ToDatabase))
				return Converter.ChangeType(value, to, mappingSchema);

			var toEnum = to.UnwrapNullableType();

			return Enum.ToObject(toEnum, System.Convert.ChangeType(value, Enum.GetUnderlyingType(toEnum), CultureInfo.InvariantCulture));
		}

		/// <summary>
		/// Converts a value of an enum to the last enum in the chain of enums it maps onto.
		/// </summary>
		internal static object? ChangeToLastMappedEnum(MappingSchema mappingSchema, object? value, Type enumType)
		{
			while (GetMappedEnum(mappingSchema, enumType) is { } mapped)
			{
				value    = ChangeToMappedEnum(mappingSchema, value, enumType, mapped);
				enumType = mapped;
			}

			return value;
		}

		/// <summary>
		/// Returns the values that stand for an enum member in the database: its <see cref="MapValueAttribute"/> values, or
		/// those of the member it maps onto. Empty when the member is stored without a mapping of its own.
		/// </summary>
		internal static object?[] GetStoredValues(MappingSchema mappingSchema, Enum value)
		{
			var type = value.GetType();

			if (GetMappedEnum(mappingSchema, type) is not { } mappedType)
			{
				return mappingSchema.GetMapValues(type)!
					.Where(f => f.OrigValue.Equals(value))
					.SelectMany(static f => f.MapValues)
					.Select(static v => v.Value)
					.ToArray();
			}

			if (ChangeToMappedEnum(mappingSchema, value, type, mappedType) is not Enum mapped)
				return [null];

			var stored = GetStoredValues(mappingSchema, mapped);

			return stored.Length > 0 ? stored : [mappingSchema.EnumToValue(mapped)];
		}

		/// <summary>
		/// Whether a member of <paramref name="type"/>, or of an enum it maps onto, is stored as <c>NULL</c>.
		/// </summary>
		internal static bool HasNullMember(MappingSchema mappingSchema, Type type)
		{
			for (var next = type.UnwrapNullableType(); next != null; next = GetMappedEnum(mappingSchema, next)?.UnwrapNullableType())
			{
				if (next.IsEnum && mappingSchema.GetCanBeNull(next))
					return true;
			}

			return false;
		}

		static bool CorrespondByNumber(MappingSchema mappingSchema, Type from, Type to, ConversionType conversionType)
		{
			var fromEnum = from.UnwrapNullableType();
			var toEnum   = to.  UnwrapNullableType();

			if (HasConverter(from, to) || HasConverter(fromEnum, toEnum))
				return false;

			var fromValues = mappingSchema.GetMapValues(fromEnum)!.SelectMany(static f => f.MapValues).ToList();
			var toValues   = mappingSchema.GetMapValues(toEnum)!.  SelectMany(static f => f.MapValues).ToList();

			return (fromValues.Count == 0 || toValues.Count == 0)
				&& !fromValues.Exists(v => v.Value?.GetType() == toEnum)
				&& !toValues.  Exists(v => v.Value?.GetType() == fromEnum);

			bool HasConverter(Type source, Type target)
			{
				return Converter.GetConverter(source, target) != null
					|| mappingSchema.TryGetConvertExpression(source, target) != null
					|| mappingSchema.GetConvertExpression(source, target, false, false, conversionType) != null;
			}
		}

		#endregion
	}
}
