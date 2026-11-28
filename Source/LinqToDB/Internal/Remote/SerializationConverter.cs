using System;
using System.Globalization;
using System.Linq.Expressions;
using System.Numerics;
using System.Xml;
using System.Xml.Linq;

using LinqToDB.Common;
using LinqToDB.Expressions;
using LinqToDB.Internal.Cache;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Extensions;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Remote
{
	/// <summary>
	/// Implements conversions support between raw values and string to support de-/serialization of remote data context
	/// query AST and result values.
	/// </summary>
	sealed class SerializationConverter
	{
		static readonly Type                                                       _stringType            = typeof(string);
		static readonly MemoryCache<(Type from, int schemaId),Func<object,string>> _serializeConverters   = new (new ());
		static readonly MemoryCache<(Type to  , int schemaId),Func<string,object>> _deserializeConverters = new (new ());

		public static void ClearCaches()
		{
			_serializeConverters  .Clear();
			_deserializeConverters.Clear();
		}

		public static string Serialize(MappingSchema ms, object value)
		{
			if (value is string stringValue)
				return stringValue;

			// the markup as it parses: a schema's XElement -> string conversion is the element's text content
			if (LinqToDB.Common.Converter.TryWriteXml(value, out var xml))
				return xml;

			var from = value.GetType();

			var converter = _serializeConverters.GetOrCreate(
				(from, ((IConfigurationID)ms).ConfigurationID),
				ms,
				static (o, ms) =>
				{
					var from            = o.Key.from;
					o.SlidingExpiration = LinqToDB.Common.Configuration.Linq.CacheSlidingExpiration;

					Type? enumType = null;

					var li = ms.GetConverter(new(from), new(_stringType), false, ConversionType.Common);

					if (li == null && from.IsEnum)
					{
						enumType = from;
						from     = Enum.GetUnderlyingType(from);
					}

					li ??= ms.GetConverter(new(from), new(_stringType), true, ConversionType.Common)!;

					var b  = li.CheckNullLambda.Body;
					var ps = li.CheckNullLambda.Parameters;

					var p = Expression.Parameter(typeof(object), "p");
					var ex = Expression.Lambda<Func<object, string>>(
						b.Transform(
							(ps, enumType, p),
							static (context, e) =>
								e == context.ps[0]
									? Expression.Convert(
										context.enumType != null ? Expression.Convert(context.p, context.enumType) : context.p,
										e.Type)
									: e),
						p);

					return ex.CompileExpression();
				});

			return converter(value);
		}

		static void CheckBigIntegerDigits(string value)
		{
			var limit = LinqToDB.Common.Configuration.LinqService.MaxBigIntegerDigits;

			// the sign is not a digit; any other character counts, so the count is never below the parsed digits
			var digits = value.Length > 0 && value[0] is '-' or '+' ? value.Length - 1 : value.Length;

			if (limit > 0 && digits > limit)
				throw new LinqToDBException(string.Create(CultureInfo.InvariantCulture, $"Remote BigInteger value of {digits} digits exceeds Configuration.LinqService.{nameof(LinqToDB.Common.Configuration.LinqService.MaxBigIntegerDigits)} ({limit})."));
		}

		/// <summary>
		/// Occurrences of <c>xmlns</c> in the text: never fewer than its namespace declarations, whose nested scopes make XML
		/// parsing grow faster than the text. Counting stops past <paramref name="limit"/>.
		/// </summary>
		internal static int CountXmlNamespaceDeclarations(string text, int limit)
		{
			var count = 0;

			for (var i = text.IndexOf("xmlns", StringComparison.Ordinal); i >= 0 && count <= limit; i = text.IndexOf("xmlns", i + 5, StringComparison.Ordinal))
				count++;

			return count;
		}

		static void CheckXmlNamespaceDeclarations(string value)
		{
			var limit = LinqToDB.Common.Configuration.LinqService.MaxXmlNamespaceDeclarations;

			if (limit > 0 && CountXmlNamespaceDeclarations(value, limit) > limit)
				throw new LinqToDBException(string.Create(CultureInfo.InvariantCulture, $"Remote XML value declares more than {limit} namespaces, the limit of Configuration.LinqService.{nameof(LinqToDB.Common.Configuration.LinqService.MaxXmlNamespaceDeclarations)}."));
		}

		public static object? Deserialize(MappingSchema ms, Type to, string? value)
		{
			if (value == null)
				return null;

			if (to == _stringType)
				return value;

			to = to.UnwrapNullableType();

			// every caller reads text another process wrote: a trusted client's request, or a server's response
			if (to == typeof(BigInteger))
				CheckBigIntegerDigits(value);
			else if (to == typeof(XDocument) || to == typeof(XElement) || to == typeof(XmlDocument))
				CheckXmlNamespaceDeclarations(value);

			var converter = _deserializeConverters.GetOrCreate(
				(to, ((IConfigurationID)ms).ConfigurationID),
				ms,
				static (o, ms) =>
				{
					var to = o.Key.to;
					o.SlidingExpiration = LinqToDB.Common.Configuration.Linq.CacheSlidingExpiration;

					Type? enumType = null;

					var li = ms.GetConverter(new DbDataType(_stringType), new DbDataType(to), false, ConversionType.Common);

					if (li == null && to.IsEnum)
					{
						enumType = to;
						to = Enum.GetUnderlyingType(to);
					}

					li ??= ms.GetConverter(new DbDataType(_stringType), new DbDataType(to), true, ConversionType.Common)!;

					var b  = li.CheckNullLambda.Body;
					var ps = li.CheckNullLambda.Parameters;

					if (enumType != null)
						b = Expression.Convert(b, enumType);

					var p  = Expression.Parameter(_stringType, "p");
					var ex = Expression.Lambda<Func<string, object>>(
						Expression.Convert(b, typeof(object)).Replace(ps[0], p),
						p);

					return ex.CompileExpression();
				});

			return converter(value);
		}
	}
}
