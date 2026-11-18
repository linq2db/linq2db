using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Xml;

using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Linq.Builder;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

namespace LinqToDB.DataProvider.Oracle
{
	public static partial class OracleTools
	{
		sealed class OracleXmlTableAttribute : Sql.TableExpressionAttribute
		{
			public OracleXmlTableAttribute()
				: base("")
			{
			}

			static string GetDataTypeText(SqlDataType type)
			{
				switch (type.Type.DataType)
				{
					case DataType.DateTime   : return "timestamp";
					case DataType.DateTime2  : return "timestamp";
					case DataType.UInt32     :
					case DataType.Int64      : return "Number(19)";
					case DataType.SByte      :
					case DataType.Byte       : return "Number(3)";
					case DataType.Money      : return "Number(19,4)";
					case DataType.SmallMoney : return "Number(10,4)";
					case DataType.NVarChar   : return string.Create(CultureInfo.InvariantCulture, $"VarChar2(${type.Type.Length ?? 100})");
					case DataType.NChar      : return string.Create(CultureInfo.InvariantCulture, $"Char2({type.Type.Length ?? 100})");
					case DataType.Double     : return "Float";
					case DataType.Single     : return "Real";
					case DataType.UInt16     : return "Int";
					case DataType.UInt64     : return "Decimal";
					case DataType.Int16      : return "SmallInt";
					case DataType.Int32      : return "Int";
					case DataType.Boolean    : return "Bit";
				}

				var text = !string.IsNullOrEmpty(type.Type.DbType) ? type.Type.DbType! : type.Type.DataType.ToString();

				if (type.Type.Length > 0)
					text += string.Create(CultureInfo.InvariantCulture, $"({type.Type.Length})");
				else if (type.Type.Precision > 0)
					text += string.Create(CultureInfo.InvariantCulture, $"({type.Type.Precision},{type.Type.Scale})");

				return text;
			}

			static string ValueConverter(IReadOnlyList<Action<StringBuilder,object>> converters, object obj)
			{
				using var sb = Pools.StringBuilder.Allocate();
				sb.Value.Append("<t>").AppendLine();

				foreach (var item in (IEnumerable)obj)
				{
					sb.Value.Append("<r>");

					for (var i = 0; i < converters.Count; i++)
					{
						sb.Value.Append(CultureInfo.InvariantCulture, $"<c{i}>");
						converters[i](sb.Value, item!);
						sb.Value.Append(CultureInfo.InvariantCulture, $"</c{i}>");
					}

					sb.Value.AppendLine("</r>");
				}

				return sb.Value.AppendLine("</t>").ToString();
			}

			internal static Func<object,string> GetXmlConverter(DataOptions options, MappingSchema mappingSchema, SqlTable sqlTable)
			{
				var ed  = mappingSchema.GetEntityDescriptor(sqlTable.ObjectType, options.ConnectionOptions.OnEntityDescriptorCreated);

				var converters = new Action<StringBuilder,object>[ed.Columns.Count];
				for (var i = 0; i < ed.Columns.Count; i++)
				{
					var c = ed.Columns[i];
					var conv = mappingSchema.ValueToSqlConverter;

					// the document is element content: a string or char is its own text, not a trimmed SQL literal, and every
					// value is escaped, or markup in it would close its element and add rows
					converters[i] = (sb, obj) =>
					{
						var value = c.GetProviderValue(obj);

						if (value is string text)
						{
							AppendXmlText(sb, text);
						}
						else if (value is char ch)
						{
							AppendXmlText(sb, new string(ch, 1));
						}
						else
						{
							using var sbv = Pools.StringBuilder.Allocate();
							AppendXmlText(sb, conv.Convert(sbv.Value, mappingSchema, null!, value).ToString());
						}
					};
				}

				return o => ValueConverter(converters, o);
			}

			static void AppendXmlText(StringBuilder sb, string text)
			{
				for (var i = 0; i < text.Length; i++)
				{
					var ch = text[i];

					switch (ch)
					{
						case '&': sb.Append("&amp;"); break;
						case '<': sb.Append("&lt;");  break;
						case '>': sb.Append("&gt;");  break;
						default:
							if (char.IsHighSurrogate(ch) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
							{
								sb.Append(ch).Append(text[++i]);
							}
							else if (!XmlConvert.IsXmlChar(ch))
							{
								throw new LinqToDBException(string.Create(CultureInfo.InvariantCulture, $"Character U+{(int)ch:X4} cannot be passed in an XML document."));
							}
							else
							{
								sb.Append(ch);
							}

							break;
					}
				}
			}

			public override void SetTable<TContext>(DataOptions options, TContext context, ISqlBuilder sqlBuilder, MappingSchema mappingSchema, SqlTable table, MethodCallExpression methodCall, Sql.ExpressionAttribute.ConvertFunc<TContext> converter)
			{
				var exp = methodCall.Arguments[1];

				if (exp is LambdaExpression { Parameters: [] } lambda)
					exp = lambda.Body;

				var converted = converter(context, exp, null, null);

				if (converted is not SqlPlaceholderExpression placeholder)
					throw SqlErrorExpression.EnsureError(converted).CreateException();

				var arg = placeholder.Sql;

				var ed  = mappingSchema.GetEntityDescriptor(table.ObjectType, options.ConnectionOptions.OnEntityDescriptorCreated);

				if (arg is SqlParameter p)
				{
					exp = SequenceHelper.UnwrapConstantAndParameter(exp.Unwrap()).Unwrap();

					// TODO: ValueConverter contract nullability violations
					if (exp is ConstantExpression constExpr)
					{
						if (constExpr.Value is not string)
						{
							if (constExpr.Value is Func<string>)
								p.ValueConverter = static l => ((Func<string>)l!)();
							else
								p.ValueConverter = GetXmlConverter(options, mappingSchema, table)!;
						}
					}
					else if (exp is LambdaExpression)
					{
						p.ValueConverter = static l => ((Func<string>)l!)();
					}
				}

				using var columns = Pools.StringBuilder.Allocate();
				for (var i = 0; i < ed.Columns.Count; i++)
				{
					if (i > 0)
						columns.Value.Append(", ");

					var c = ed.Columns[i];

					columns.Value.AppendFormat(
						CultureInfo.InvariantCulture,
						"{0} {1} path 'c{2}'",
						sqlBuilder.ConvertInline(c.ColumnName, ConvertType.NameToQueryField),
						string.IsNullOrEmpty(c.DbType)
							? GetDataTypeText(
								new SqlDataType(
									c.DataType == DataType.Undefined ? mappingSchema.GetDataType(c.MemberType).Type.DataType : c.DataType,
									c.MemberType,
									c.Length,
									c.Precision,
									c.Scale,
									c.DbType))
							: c.DbType,
						i);
				}

				table.SqlTableType   = SqlTableType.Expression;
				#pragma warning disable LINQ2DB0007 // user-supplied text: rejected for untrusted clients unless the host adds it
				table.Expression     = $"XmlTable(\'/t/r\' PASSING XmlType({{2}}) COLUMNS {columns.Value}) {{1}}";
				#pragma warning restore LINQ2DB0007
				table.TableArguments = new[] { arg };
			}
		}

		public static string GetXmlData<T>(DataOptions options, MappingSchema mappingSchema, IEnumerable<T> data)
		{
			var sqlTable = new SqlTable(mappingSchema.GetEntityDescriptor(typeof(T), options.ConnectionOptions.OnEntityDescriptorCreated));
			return GetXmlData(options, mappingSchema, sqlTable, data);
		}

		static string GetXmlData<T>(DataOptions options, MappingSchema mappingSchema, SqlTable sqlTable, IEnumerable<T> data)
		{
			var converter  = OracleXmlTableAttribute.GetXmlConverter(options, mappingSchema, sqlTable);
			return converter(data);
		}

		private static MethodInfo OracleXmlTableIEnumerableT => field ??= MemberHelper.MethodOf(() => OracleXmlTable        (null!, (IEnumerable<object>)null!)).GetGenericMethodDefinition();
		private static MethodInfo OracleXmlTableString       => field ??= MemberHelper.MethodOf(() => OracleXmlTable<object>(null!, (string)null!))             .GetGenericMethodDefinition();
		private static MethodInfo OracleXmlTableFuncString   => field ??= MemberHelper.MethodOf(() => OracleXmlTable<object>(null!, (Func<string>)null!))       .GetGenericMethodDefinition();

		[OracleXmlTable]
		public static ITable<T> OracleXmlTable<T>(this IDataContext dataContext, IEnumerable<T> data)
			where T : class
		{
			return dataContext.GetTable<T>(
				null,
				OracleXmlTableIEnumerableT.MakeGenericMethod(typeof(T)),
				dataContext,
				data);
		}

		[OracleXmlTable]
		public static ITable<T> OracleXmlTable<T>(this IDataContext dataContext, string xmlData)
			where T : class
		{
			return dataContext.GetTable<T>(
				null,
				OracleXmlTableString.MakeGenericMethod(typeof(T)),
				dataContext,
				xmlData);
		}

		[OracleXmlTable]
		public static ITable<T> OracleXmlTable<T>(this IDataContext dataContext, Func<string> xmlData)
			where T : class
		{
			return dataContext.GetTable<T>(
				null,
				OracleXmlTableFuncString.MakeGenericMethod(typeof(T)),
				dataContext,
				xmlData);
		}
	}
}
