using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;

using LinqToDB.Common;
using LinqToDB.DataProvider;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Internal.SqlQuery.Visitors;
using LinqToDB.Mapping;
using LinqToDB.Remote;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.Remote
{
	static class LinqServiceSerializer
	{
		#region Public Members

		public static string Serialize(
			MappingSchema                serializationSchema,
			SqlStatement                 statement,
			IReadOnlyParameterValues?    parameterValues,
			IReadOnlyCollection<string>? queryHints,
			DataOptions                  dataOptions)
		{
			return new QuerySerializer(serializationSchema).Serialize(statement, parameterValues, queryHints, dataOptions);
		}

		/// <summary>Serializes a request, returning the types it names: the result types the client admits besides its schema's (<see cref="DeserializeResult(MappingSchema, MappingSchema, DataOptions, string, IReadOnlyCollection{Type})"/>).</summary>
		internal static string Serialize(
			MappingSchema                serializationSchema,
			SqlStatement                 statement,
			IReadOnlyParameterValues?    parameterValues,
			IReadOnlyCollection<string>? queryHints,
			DataOptions                  dataOptions,
			out IReadOnlyCollection<Type> requestTypes)
		{
			var serializer = new QuerySerializer(serializationSchema);
			var data       = serializer.Serialize(statement, parameterValues, queryHints, dataOptions);

			requestTypes = serializer.WrittenTypes();

			return data;
		}

		public static LinqServiceQuery Deserialize(MappingSchema serializationSchema, MappingSchema contextSchema, DataOptions options, string str)
		{
			return new QueryDeserializer(serializationSchema, contextSchema, options, null).Deserialize(str);
		}

		public static LinqServiceQuery Deserialize(MappingSchema serializationSchema, MappingSchema contextSchema, DataOptions options, string str, RemoteQueryPolicy? policy)
		{
			return Deserialize(serializationSchema, contextSchema, options, str, policy, null);
		}

		/// <summary>Deserializes a request for <paramref name="provider"/>, the provider of the connection that runs it.</summary>
		public static LinqServiceQuery Deserialize(MappingSchema serializationSchema, MappingSchema contextSchema, DataOptions options, string str, RemoteQueryPolicy? policy, IDataProvider? provider)
		{
			return Deserialize(serializationSchema, contextSchema, options, str, policy, provider, 0, null);
		}

		/// <summary>Deserializes a request, rejecting it when deeper than <paramref name="maxQueryDepth"/> or larger than <paramref name="budget"/> allows.</summary>
		internal static LinqServiceQuery Deserialize(MappingSchema serializationSchema, MappingSchema contextSchema, DataOptions options, string str, RemoteQueryPolicy? policy, IDataProvider? provider, int maxQueryDepth, RemoteRequestBudget? budget)
		{
			using var _ = RemoteRequestBudget.Enter(budget);

			return new QueryDeserializer(serializationSchema, contextSchema, options, policy)
			{
				MaxQueryDepth = maxQueryDepth,
				Budget        = budget,
				// DuckDB reads every branch of a recursive body but the last as an anchor
				CteSelfReferenceInLastBranchOnly = provider is DataProvider.DuckDB.DuckDBDataProvider,
			}
			.Deserialize(str);
		}

		public static string Serialize(MappingSchema serializationSchema, LinqServiceResult result)
		{
			return new ResultSerializer(serializationSchema).Serialize(result);
		}

		public static LinqServiceResult DeserializeResult(MappingSchema serializationSchema, MappingSchema contextSchema, DataOptions options, string str)
		{
			return DeserializeResult(serializationSchema, contextSchema, options, str, null);
		}

		/// <summary>
		/// Deserializes a server's response on the client. A result type is admitted when <paramref name="serializationSchema"/>
		/// maps it as a scalar or converts text to it without building a conversion, when the request named it
		/// (<paramref name="requestTypes"/>), or when <see cref="LinqService.TypeResolver"/> returns it; the response cannot make
		/// the client load an assembly.
		/// </summary>
		internal static LinqServiceResult DeserializeResult(MappingSchema serializationSchema, MappingSchema contextSchema, DataOptions options, string str, IReadOnlyCollection<Type>? requestTypes)
		{
			return new ResultDeserializer(serializationSchema, contextSchema, options) { RequestTypes = requestTypes }.DeserializeResult(str);
		}

		public static string Serialize(MappingSchema serializationSchema, string[] data)
		{
			return new StringArraySerializer(serializationSchema).Serialize(data);
		}

		public static string[] DeserializeStringArray(MappingSchema serializationSchema, MappingSchema contextSchema, DataOptions options, string str)
		{
			return new StringArrayDeserializer(serializationSchema, contextSchema, options).Deserialize(str);
		}

		#endregion

		#region SerializerBase

		const int TypeIndex      = -2;
		const int TypeArrayIndex = -3;

		class SerializerBase
		{
			readonly MappingSchema _mappingSchema;

			protected readonly StringBuilder             Builder        = new ();
			protected readonly Dictionary<object,int>    ObjectIndices  = new (Utils.ObjectReferenceEqualityComparer<object>.Default);
			protected readonly Dictionary<object,string> DelayedObjects = new (Utils.ObjectReferenceEqualityComparer<object>.Default);
			protected int                                Index;

			protected readonly Dictionary<SqlValuesTable, IReadOnlyList<List<ISqlExpression>>> EnumerableData = new ();

			protected SerializerBase(MappingSchema serializationMappingSchema)
			{
				_mappingSchema = serializationMappingSchema;
			}

			protected void Append(Type type, object? value, bool withType = true)
			{
				if (withType)
					Append(type);

				if (value.IsNullValue)
					Append((string?)null);
				else if (!type.IsArray)
				{
					Append(SerializationConverter.Serialize(_mappingSchema, value));
				}
				else
				{
					var elementType = type.GetElementType()!;

					Builder.Append(' ');

					var len = Builder.Length;
					var cnt = 0;

					if (elementType.IsArray)
						foreach (var val in (IEnumerable)value)
						{
							Append(elementType, val);
							cnt++;
						}
					else
						foreach (object? val in (IEnumerable)value)
						{
							if (val == null)
								Append(elementType, null);
							else
								Append(val.GetType(), val);
							cnt++;
						}

					Builder.Insert(len, cnt.ToString(CultureInfo.InvariantCulture));
				}
			}

			protected void Append(int value)
			{
				Builder.Append(CultureInfo.InvariantCulture, $" {value}");
			}

			protected void AppendStringList(ICollection<string> strings)
			{
				Append(strings.Count);

				foreach (var str in strings)
					Append(str);
			}

			protected void Append(int? value)
			{
				Builder.Append(' ').Append(value.HasValue ? '1' : '0');

				if (value.HasValue)
					Builder.Append(value.Value);
			}

			protected void Append(Type? value)
			{
				// don't move space to format, as GetType is not get-only method...
				Builder.Append(' ');
				Builder.Append(CultureInfo.InvariantCulture, $"{GetType(value)}");
			}

			protected void Append(bool value)
			{
				Builder.Append(' ').Append(value ? '1' : '0');
			}

			protected void Append(bool? value)
			{
				Builder.Append(' ').Append(value.HasValue ? '1' : '0');

				if (value.HasValue)
					Builder.Append(value.Value ? '1' : '0');
			}

			protected void Append(DbDataType type)
			{
				Append(type.SystemType);
				Append((int)type.DataType);
				Append(type.DbType);
				Append(type.Length);
				Append(type.Precision);
				Append(type.Scale);
			}

			protected void Append(SqlObjectName name)
			{
				Append(name.Name);
				Append(name.Server);
				Append(name.Database);
				Append(name.Schema);
				Append(name.Package);
			}

			protected void Append(IQueryElement? element)
			{
				Builder.Append(CultureInfo.InvariantCulture, $" {(element == null ? 0 : ObjectIndices[element])}");
			}

			protected void AppendDelayed(IQueryElement? element)
			{
				Builder.Append(' ');

				if (element == null)
					Builder.Append('0');
				else
				{
					if (ObjectIndices.TryGetValue(element, out var idx))
						Builder.Append(idx.ToString(NumberFormatInfo.InvariantInfo));
					else
					{
						if (!DelayedObjects.TryGetValue(element, out var id))
							DelayedObjects.Add(element, id = Guid.NewGuid().ToString("B"));

						Builder.Append(id);
					}
				}
			}

			protected void Append(string? str)
			{
				Builder.Append(' ');

				if (str == null)
				{
					Builder.Append('-');
				}
				else if (str.Length == 0)
				{
					Builder.Append('0');
				}
				else
				{
					Builder.Append(CultureInfo.InvariantCulture, $"{str.Length}:{str}");
				}
			}

			protected int GetType(Type? type)
			{
				if (type == null)
					return 0;

				if (!ObjectIndices.TryGetValue(type, out var idx))
				{
					if (type.IsArray)
					{
						var elementType = GetType(type.GetElementType());

						ObjectIndices.Add(type, idx = ++Index);

						Builder.Append(CultureInfo.InvariantCulture, $"{idx} {TypeArrayIndex} {elementType}");
					}
					else
					{
						ObjectIndices.Add(type, idx = ++Index);

						Builder.Append(CultureInfo.InvariantCulture, $"{idx} {TypeIndex}");

						Append(LinqToDB.Common.Configuration.LinqService.SerializeAssemblyQualifiedName ? type.AssemblyQualifiedName : type.FullName);
					}

					Builder.AppendLine();
				}

				return idx;
			}
		}

		#endregion

		#region DeserializerBase

		public class DeserializerBase
		{
			protected readonly DataOptions   _options;
			protected readonly MappingSchema _contextSchema;
			protected readonly MappingSchema _serializationSchema;
			protected readonly Dictionary<int,object>         ObjectIndices  = new ();
			protected readonly Dictionary<int,List<Action<object>>> DelayedObjects = new ();

			// array values and array type entries are read by recursion, and the request alone decides the depth
			const int MaxArrayValueNesting = 64;
			const int MaxArrayTypeNesting  = 32;

			int _arrayValueNesting;
			int _arrayTypeNesting;

			protected string Str = null!;
			protected int    Pos;

			public DataOptions Options => _options;

			protected readonly RemoteQueryPolicy? Policy;

			protected DeserializerBase(MappingSchema serializationMappingSchema, MappingSchema contextMappingSchema, DataOptions options, RemoteQueryPolicy? policy = null)
			{
				_serializationSchema = serializationMappingSchema;
				_contextSchema       = contextMappingSchema;
				_options             = options;
				Policy               = policy;
			}

			protected char Peek()
			{
				return Str[Pos];
			}

			char Next()
			{
				return Str[++Pos];
			}

			protected bool Get(char c)
			{
				if (Peek() == c)
				{
					Pos++;
					return true;
				}

				return false;
			}

			protected DbDataType ReadDbDataType()
			{
				var systemType = ReadType(RemoteTypeRole.DataType)!;
				var dataType   = ReadEnum<DataType>();
				var dbType     = ReadString();
				var length     = ReadNullableInt();
				var precision  = ReadNullableInt();
				var scale      = ReadNullableInt();

				// checked in Validate, against the mapping of the request's own tables
				if (Policy != null && dbType != null)
					Policy.DeferDbType(dbType);

				return new DbDataType(systemType, dataType, dbType, length, precision, scale);
			}

			protected SqlObjectName ReadObjectName()
			{
				return new (ReadString()!, ReadString(), ReadString(), ReadString(), ReadString());
			}

			protected DbDataType? ReadDbDataTypeNullable()
			{
				if (ReadBool())
					return ReadDbDataType();
				return null;
			}

			protected int ReadInt()
			{
				Get(' ');

				var minus = Get('-');
				var value = 0;

				for (var c = Peek(); c is >= '0' and <= '9'; c = Next())
					value = value * 10 + (c - '0');

				return minus ? -value : value;
			}

			/// <summary>Reads an enum value; under a policy, a value the enum does not define is rejected.</summary>
			protected T ReadEnum<T>()
				where T : struct, Enum
			{
				var value = ReadInt();

				if (Policy != null && !EnumValues<T>.IsDefined(value))
					Policy.RejectEnum(typeof(T), value);

				return EnumValues<T>.FromInt(value);
			}

			/// <summary>Reads a nullable enum value; under a policy, a value the enum does not define is rejected.</summary>
			protected T? ReadNullableEnum<T>()
				where T : struct, Enum
			{
				var value = ReadNullableInt();

				if (value == null)
					return null;

				if (Policy != null && !EnumValues<T>.IsDefined(value.Value))
					Policy.RejectEnum(typeof(T), value.Value);

				return EnumValues<T>.FromInt(value.Value);
			}

			protected static class EnumValues<T>
				where T : struct, Enum
			{
				static readonly bool          _isFlags = typeof(T).IsDefined(typeof(FlagsAttribute), false);
				static readonly HashSet<long> _values  = [.. Enum.GetValues<T>().Select(static v => Convert.ToInt64(v, CultureInfo.InvariantCulture))];
				static readonly long          _mask    = _values.Aggregate(0L, static (m, v) => m | v);

				// a flags value is defined when it sets no bit outside the declared members
				public static bool IsDefined(int value) => _isFlags ? (value & ~_mask) == 0 : _values.Contains(value);

				// a plain cast, without the boxing of Enum.ToObject on every read
				public static readonly Func<int, T> FromInt = CreateFromInt();

				static Func<int, T> CreateFromInt()
				{
					var value = Expression.Parameter(typeof(int), "value");

					return Expression.Lambda<Func<int, T>>(Expression.Convert(value, typeof(T)), value).CompileExpression();
				}
			}

			/// <summary>Reads a count of the elements that follow, bounded by the rest of the request like <see cref="ReadCount"/>.</summary>
			protected int ReadElementCount()
			{
				return ReadCount() ?? throw new LinqToDBException("Malformed remote request: element count is missing.");
			}

			protected int? ReadNullableInt()
			{
				Get(' ');

				if (Get('0'))
					return null;

				Get('1');

				var minus = Get('-');
				var value = 0;

				for (var c = Peek(); c is >= '0' and <= '9'; c = Next())
					value = value * 10 + (c - '0');

				return minus ? -value : value;
			}

			protected int? ReadCount()
			{
				Get(' ');

				if (Get('-'))
					return null;

				var value = 0;

				for (var c = Peek(); c is >= '0' and <= '9'; c = Next())
				{
					value = value * 10 + (c - '0');

					// every element takes at least one character, so a larger count is malformed; the arrays are
					// allocated from this count before any validation runs
					if (value > Str.Length - Pos)
						throw new LinqToDBException("Malformed remote request: element count exceeds the request length.");
				}

				// each element owns at least one character no other element owns (a nested array its own count), so the
				// counts of one request together fit its length; each count alone would let nested arrays allocate the
				// request length once per level
				_elementTotal += value;

				if (_elementTotal > Str.Length)
					throw new LinqToDBException("Malformed remote request: element counts exceed the request length.");

				return value;
			}

			long _elementTotal;

			protected string? ReadString()
			{
				Get(' ');

				var c = Peek();

				if (c == '-')
				{
					Pos++;
					return null;
				}

				if (c == '0')
				{
					Pos++;
					return string.Empty;
				}

				var len   = ReadInt();
				var value = Str.Substring(++Pos, len);

				Pos += len;

				return value;
			}

			protected List<string> ReadStringList()
			{
				var size = ReadElementCount();
				var list = new List<string>(size);

				for (var i = 0; i < size; i++)
					list.Add(ReadString()!);

				return list;
			}

			protected bool ReadBool()
			{
				Get(' ');

				var value = Peek() == '1';

				Pos++;

				return value;
			}

			protected bool? ReadNullableBool()
			{
				Get(' ');

				if (Get('0'))
					return null;

				Get('1');

				var value = Peek() == '1';

				Pos++;

				return value;
			}

			/// <summary>When set, receives the index of every object a <see cref="Read{T}"/> resolves (the request shape check's edges).</summary>
			protected List<int>? ReadTargets;

			/// <summary>Characters of value text read by <see cref="ReadValue"/> since last reset (the request shape check's value weights).</summary>
			protected long ValueTextLength;

			protected T? Read<T>()
				where T : class
			{
				var idx = ReadInt();

				if (idx == 0)
					return null;

				ReadTargets?.Add(idx);

				return (T)ObjectIndices[idx];
			}

			protected void ReadDelayedObject(Action<object?> action)
			{
				var idx = ReadInt();

				if (idx == 0)
					action(null);
				else
				{
					if (ObjectIndices.TryGetValue(idx, out var obj))
						action(obj);
					else
					{
						// a list, not a delegate wrapped around the previous one: that recursed once per reference
						if (!DelayedObjects.TryGetValue(idx, out var actions))
							DelayedObjects[idx] = actions = new();

						actions.Add(action);
					}
				}
			}

			protected Type? ReadType(RemoteTypeRole role)
			{
				var entry = ReadTypeEntry();

				return Policy == null ? (Type?)entry : Policy.CheckUse(entry, role);
			}

			object? ResolveTypeEntry(string? name)
			{
				return Policy == null ? ResolveType(name) : Policy.ResolveEntry(name);
			}

			object? GetArrayTypeEntry(object? element)
			{
				if (Policy != null)
					return Policy.ArrayEntry(element);

				// a standalone array type record adds one rank to a type an earlier record defined, so records chain without bound
				if (RemoteQueryPolicy.GetArrayDepth((Type)element!) >= MaxArrayTypeNesting)
					throw new SerializationException(string.Create(CultureInfo.InvariantCulture, $"Array type nesting is too deep (more than {MaxArrayTypeNesting} levels)."));

				return GetArrayType((Type)element!);
			}

			protected object? ResolveStandaloneType(string? name) => ResolveTypeEntry(name);

			protected object? ReadStandaloneArrayType() => GetArrayTypeEntry(ReadTypeEntry());

			object? ReadTypeEntry()
			{
				var idx = ReadInt();

				if (idx == 0)
					return null;

				if (!ObjectIndices.TryGetValue(idx, out var type))
				{
					Pos++;
					var typecode = ReadInt();
					Pos++;

					type = typecode switch
					{
						TypeIndex      => ResolveTypeEntry(ReadString())!,
						TypeArrayIndex => ReadArrayTypeEntry(),
						_              => throw new SerializationException(
string.Create(CultureInfo.InvariantCulture, $"TypeIndex or TypeArrayIndex ({TypeIndex} or {TypeArrayIndex}) expected, but was {typecode}")),
					};
					ObjectIndices.Add(idx, type);

					NextLine();

					var idx2 = ReadInt();
					if (idx2 != idx)
						throw new SerializationException(string.Create(CultureInfo.InvariantCulture, $"Wrong type reading, expected index is {idx} but was {idx2}"));
				}

				return type;
			}

			object ReadArrayTypeEntry()
			{
				if (++_arrayTypeNesting > MaxArrayTypeNesting)
					throw new SerializationException(string.Create(CultureInfo.InvariantCulture, $"Array type nesting is too deep (more than {MaxArrayTypeNesting} levels)."));

				try
				{
					return GetArrayTypeEntry(ReadTypeEntry())!;
				}
				finally
				{
					_arrayTypeNesting--;
				}
			}

			protected T[]? ReadArray<T>()
				where T : class
			{
				var count = ReadCount();

				if (count == null)
					return null;

				var items = new T[count.Value];

				for (var i = 0; i < count; i++)
					items[i] = Read<T>()!;

				return items;
			}

			protected bool[]? ReadBoolArray()
			{
				var count = ReadCount();

				if (count == null)
					return null;

				var items = new bool[count.Value];

				for (var i = 0; i < count; i++)
					items[i] = ReadBool();

				return items;
			}

			protected List<T>? ReadList<T>()
				where T : class
			{
				var count = ReadCount();

				if (count == null)
					return null;

				var items = new List<T>(count.Value);

				for (var i = 0; i < count; i++)
					items.Add(Read<T>()!);

				return items;
			}

			protected void NextLine()
			{
				while (Pos < Str.Length && (Peek() == '\n' || Peek() == '\r'))
					Pos++;
			}

			// built without a helper type per element type: a closed generic helper is never unloaded
			object? ReadArray(Type elementType)
			{
				var count = ReadCount();

				if (count == null)
					return null;

				var array = Array.CreateInstance(elementType, count.Value);

				for (var i = 0; i < count.Value; i++)
					array.SetValue(CheckArrayElement(elementType, ReadValue(ReadType(RemoteTypeRole.Value))), i);

				return array;
			}

			/// <summary>
			/// What a <c>(T)</c> unboxing of the element admits, and only that, since <see cref="Array.SetValue(object, int)"/>
			/// would also widen: the element type itself, an enum into its underlying type and the reverse, the underlying type
			/// into a <see cref="Nullable{T}"/>, and <see langword="null"/> into a reference or nullable element. A
			/// <see langword="null"/> into a non-nullable value type is a malformed request, as the stock client never sends one.
			/// </summary>
			static object? CheckArrayElement(Type elementType, object? value)
			{
				if (value == null)
				{
					if (elementType.IsValueType && Nullable.GetUnderlyingType(elementType) == null)
						throw new SerializationException(string.Create(CultureInfo.InvariantCulture, $"A null element cannot be stored in an array of {elementType.Name}."));

					return null;
				}

				var valueType = value.GetType();

				if (valueType == elementType)
					return value;

				if (!elementType.IsValueType)
					return elementType.IsInstanceOfType(value) ? value : throw new InvalidCastException();

				if (Nullable.GetUnderlyingType(elementType) is { } underlying)
					return valueType == underlying ? value : throw new InvalidCastException();

				if (valueType.IsEnum && Enum.GetUnderlyingType(valueType) == elementType)
					return value;

				if (elementType.IsEnum && Enum.GetUnderlyingType(elementType) == valueType)
					return Enum.ToObject(elementType, value);

				throw new InvalidCastException();
			}

			protected object? ReadValue(Type? type)
			{
				if (type == null)
				{
					var raw = ReadString();
					ValueTextLength += raw?.Length ?? 0;
					return raw;
				}

				if (type.IsArray)
				{
					if (++_arrayValueNesting > MaxArrayValueNesting)
						throw new SerializationException(string.Create(CultureInfo.InvariantCulture, $"Array value nesting is too deep (more than {MaxArrayValueNesting} levels)."));

					try
					{
						return ReadArray(type.GetElementType()!);
					}
					finally
					{
						_arrayValueNesting--;
					}
				}

				var text = ReadString();

				ValueTextLength += text?.Length ?? 0;

				// the one text-to-value conversion: array elements reach it one by one, with their own types
				if (Policy != null && !Policy.CheckValueText(type, text))
					return null;

				return SerializationConverter.Deserialize(_serializationSchema, type, text);

			}

			protected readonly List<string> UnresolvedTypes = new ();

			protected Type? ResolveType(string? str)
			{
				if (str == null)
					return null;

				// Type.GetType recurses per nesting level and builds every array rank, also for a trusted client; the limits are
				// looser than an untrusted client's (RemoteQueryPolicy.ResolveEntry)
				if (RemoteQueryPolicy.IsTypeNameTooComplex(str, maxLength: 8192, maxNesting: 32, maxBrackets: 64))
					throw new LinqToDBException("Malformed remote request: type name is too complex.");

				Type? type = Type.GetType(str, false);

				if (type == null)
				{
					if (string.Equals(str, "System.Data.Linq.Binary", StringComparison.Ordinal))
						return typeof(System.Data.Linq.Binary);

					try
					{
						foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
						{
							type = assembly.GetType(str);
							if (type != null)
								break;
						}
					}
					catch
					{
						// ignore errors
					}

					if (type == null)
					{
						type = LinqService.TypeResolver(str);
						if (type == null)
						{
							if (LinqToDB.Common.Configuration.LinqService.ThrowUnresolvedTypeException)
								throw new LinqToDBException(
									$"Type '{str}' cannot be resolved. Use LinqService.TypeResolver to resolve unknown types.");

							UnresolvedTypes.Add(str);

							Debug.WriteLine(
								$"Type '{str}' cannot be resolved. Use LinqService.TypeResolver to resolve unknown types.",
								"LinqServiceSerializer");
						}
					}
				}

				return type;
			}
		}

		#endregion

		#region QuerySerializer

		sealed class QuerySerializer : SerializerBase
		{
			public QuerySerializer(MappingSchema serializationMappingSchema)
				: base(serializationMappingSchema)
			{
			}

			sealed class QuerySerializationVisitor : QueryElementVisitor
			{
				readonly QuerySerializer   _serializer;
				readonly EvaluationContext _evaluationContext;

				public QuerySerializationVisitor(QuerySerializer serializer, EvaluationContext evaluationContext) : base(VisitMode.ReadOnly)
				{
					_serializer        = serializer;
					_evaluationContext = evaluationContext;
				}

				// every registration is idempotent, so a walked element needs no second walk: a subtree shared by many parents
				// is otherwise walked once per path
				readonly HashSet<IQueryElement> _walked = new(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default);

				[return: NotNullIfNotNull(nameof(element))]
				public override IQueryElement? Visit(IQueryElement? element)
				{
					if (element == null)
						return null;

					if (_walked.Contains(element))
						return element;

					base.Visit(element);

					RegisterInSerializer(element);

					_walked.Add(element);

					return element;
				}

				protected override ISqlExpression VisitSqlColumnExpression(SqlColumn column, ISqlExpression expression)
				{
					base.VisitSqlColumnExpression(column, expression);

					RegisterInSerializer(column);

					return expression;
				}

				protected internal override IQueryElement VisitSqlTable(SqlTable element)
				{
					RegisterInSerializer(element.All);
					VisitElements(element.Fields, VisitMode.ReadOnly);
					return base.VisitSqlTable(element);
				}

				protected internal override IQueryElement VisitSqlCteTableField(SqlCteTableField element)
				{
					if (element.CteField != null)
						RegisterInSerializer(element.CteField);
					return element;
				}

				protected internal override IQueryElement VisitSqlCteTable(SqlCteTable element)
				{
					RegisterInSerializer(element.All);

					// Register CteField references before visiting fields,
					// since SqlCteTableField references may be visited before CteClause.Fields
					foreach (var field in element.Fields)
					{
						if (field.CteField != null)
							RegisterInSerializer(field.CteField);
					}

					VisitElements(element.Fields, VisitMode.ReadOnly);
					return base.VisitSqlCteTable(element);
				}

				protected internal override IQueryElement VisitSqlRawSqlTable(SqlRawSqlTable element)
				{
					RegisterInSerializer(element.All);
					VisitElements(element.Fields, VisitMode.ReadOnly);
					return base.VisitSqlRawSqlTable(element);
				}

				protected internal override IQueryElement VisitSqlTableLikeSource(SqlTableLikeSource element)
				{
					VisitElements(element.SourceFields, VisitMode.ReadOnly);
					return base.VisitSqlTableLikeSource(element);
				}

				protected internal override IQueryElement VisitSqlValuesTable(SqlValuesTable element)
				{
					VisitElements(element.Fields, VisitMode.ReadOnly);
					VisitListOfLists(element.Rows, VisitMode.ReadOnly);
					return element;
				}

				void RegisterInSerializer(IQueryElement element)
				{
					if (!_serializer.ObjectIndices.ContainsKey(element))
						_serializer.Visit(element, _evaluationContext);
				}
			}

			void SerializeOptions(DataOptions options)
			{
				// Integer values must not be the last token: the statement is serialized immediately after the
				// options with no separator, and the greedy ReadInt would otherwise consume the statement's
				// leading digit. Keep a single-char (bool) token last.
				Append((int)options.SqlOptions.DefaultNullsPosition);
				// the server reduces comparisons again when it renders the command
				Append((int)options.LinqOptions.CompareNulls);
				Append(options.LinqOptions.PreferExistsForScalar);
				Append(options.SqlOptions.EnableConstantExpressionInOrderBy);
				Append(options.SqlOptions.GenerateFinalAliases);
				Append(options.LinqOptions.UseCombinedCommands);
				Append(options.LinqOptions.UseDbBatch);
			}

			/// <summary>The types the serialized request names.</summary>
			public HashSet<Type> WrittenTypes()
			{
				var types = new HashSet<Type>();

				foreach (var key in ObjectIndices.Keys)
					if (key is Type type)
						types.Add(type);

				return types;
			}

			public string Serialize(
				SqlStatement                 statement,
				IReadOnlyParameterValues?    parameterValues,
				IReadOnlyCollection<string>? queryHints,
				DataOptions                  options)
			{
				// Add QueryHints.
				//
				var queryHintCount = queryHints?.Count ?? 0;

				Builder.AppendLine(queryHintCount.ToString(NumberFormatInfo.InvariantInfo));

				if (queryHintCount > 0)
					foreach (var hint in queryHints!)
						Builder.AppendLine(hint);

				// Serialize options.
				//
				SerializeOptions(options);

				// Serialize statement.
				//
				var visitor = new QuerySerializationVisitor(this, new EvaluationContext(parameterValues));

				visitor.Visit(statement);

				if (DelayedObjects.Count > 0)
				{
					var    first = DelayedObjects.First();
					string displayName;
					if (first.Key is IQueryElement element)
						displayName = element.ToDebugString();
					else
						displayName = first.Key.GetType().Name;

					throw new LinqToDBException($"QuerySerializer error. Unknown object '{displayName}'.");
				}

				Builder.AppendLine();

				var str = Builder.ToString();

#if DEBUG
				Debug.WriteLine(str);
#endif

				return str;
			}

			void Visit(IQueryElement e, EvaluationContext evaluationContext)
			{
				switch (e.ElementType)
				{
					case QueryElementType.SqlValuesTable :
						{
							var table = (SqlValuesTable)e;

							var rows  = table.BuildRows(evaluationContext);
							EnumerableData.Add(table, rows);

							foreach (var row in rows)
							foreach (var item in row)
							{
								if (!ObjectIndices.ContainsKey(item))
									Visit(item, evaluationContext);
							}

							break;
						}

					case QueryElementType.SqlField :
						{
							var fld = (SqlField)e;

							if (fld.Type.SystemType != null)
								GetType(fld.Type.SystemType);

							break;
						}

					case QueryElementType.SqlCteTableField :
						{
							// Type comes from CteField, which is registered separately
							break;
						}

					case QueryElementType.SqlCteField :
						{
							var fld = (SqlCteField)e;

							if (fld.Type.SystemType != null)
								GetType(fld.Type.SystemType);

							break;
						}

					case QueryElementType.SqlParameter :
						{
							var p = (SqlParameter)e;

							var pValue = p.GetParameterValue(evaluationContext.ParameterValues);
							var v      = pValue.ProviderValue;
							var t      = v == null ? pValue.DbDataType.SystemType : v.GetType();

							if (v == null || t.IsArray || t == typeof(string) || v is not IEnumerable)
							{
								GetType(t);
							}
							else
							{
								var elemType = t.GetItemType()!;
								GetType(GetArrayType(elemType));
							}

							break;
						}

					case QueryElementType.SqlDefaultValueExpression :
						{
							var defaultValue = (SqlDefaultValueExpression)e;

							GetType(defaultValue.Type.SystemType);
							GetType(defaultValue.Value?.GetType());

							break;
						}

					case QueryElementType.SqlFunction              : GetType(((SqlFunction)             e).SystemType)          ; break;
					case QueryElementType.SqlExpression            : GetType(((SqlExpression)           e).SystemType)          ; break;
					case QueryElementType.SqlNullabilityExpression : GetType(((SqlNullabilityExpression)e).SystemType)          ; break;
					case QueryElementType.SqlAnchor                : GetType(((SqlAnchor)e).SystemType)                         ; break;
					case QueryElementType.SqlBinaryExpression      : GetType(((SqlBinaryExpression)     e).SystemType)          ; break;
					case QueryElementType.SqlUnaryExpression       : GetType(((SqlUnaryExpression)      e).SystemType)          ; break;
					case QueryElementType.SqlDataType              : GetType(((SqlDataType)             e).Type.SystemType)     ; break;
					case QueryElementType.SqlValue                 : GetType(((SqlValue)                e).ValueType.SystemType); break;
					case QueryElementType.SqlTable                 : GetType(((SqlTable)                e).ObjectType)          ; break;
					case QueryElementType.SqlCteTable              : GetType(((SqlCteTable)             e).ObjectType)          ; break;
					case QueryElementType.CteClause                : GetType(((CteClause)               e).ObjectType)          ; break;
					case QueryElementType.SqlRawSqlTable           : GetType(((SqlRawSqlTable)          e).ObjectType)          ; break;
				}

				ObjectIndices.Add(e, ++Index);

				Builder.Append(CultureInfo.InvariantCulture, $"{Index} {(int)e.ElementType}");

				if (DelayedObjects.Count > 0)
				{
					if (DelayedObjects.TryGetValue(e, out var id))
					{
						Builder.Replace(id, Index.ToString(NumberFormatInfo.InvariantInfo));
						DelayedObjects.Remove(e);
					}
				}

				switch (e.ElementType)
				{
					case QueryElementType.SqlField :
						{
							var elem = (SqlField)e;

							Append(elem.Type);
							Append(elem.Name);
							Append(elem.PhysicalName);
							Append(elem.CanBeNull);
							Append(elem.IsPrimaryKey);
							Append(elem.PrimaryKeyOrder);
							Append(elem.IsIdentity);
							Append(elem.IsUpdatable);
							Append(elem.IsInsertable);
							Append(elem.IsDynamic);
							Append(elem.CreateFormat);
							Append(elem.CreateOrder);

							AppendDelayed(elem.Table);

							break;
						}

					case QueryElementType.SqlCteField :
						{
							var elem = (SqlCteField)e;

							Append(elem.Type);
							Append(elem.Name);

							// Column may reference a body column that was removed by optimizer.
							// Only serialize if registered, otherwise write null (0).
							if (elem.Column != null && ObjectIndices.ContainsKey(elem.Column))
								AppendDelayed(elem.Column);
							else
								Append(0);

							break;
						}

					case QueryElementType.SqlCteTableField :
						{
							var elem = (SqlCteTableField)e;

							AppendDelayed(elem.Table);
							AppendDelayed(elem.CteField);

							break;
						}

					case QueryElementType.SqlFunction :
						{
							var elem = (SqlFunction)e;

							Append(elem.Type);
							Append(elem.Name);
							Append((int)elem.Flags);
							Append((int)elem.NullabilityType);
							Append(elem.CanBeNullNullable);
							Append(elem.Parameters);
							Append(elem.DoNotOptimize);

							break;
						}

					case QueryElementType.SqlParameter :
						{
							var elem = (SqlParameter)e;
							var paramValue = elem.GetParameterValue(evaluationContext.ParameterValues);

							Append(elem.Name);
							Append(elem.IsQueryParameter);
							Append(paramValue.DbDataType);

							var value = paramValue.ProviderValue;
							var type  = value == null ? paramValue.DbDataType.SystemType : value.GetType();

							if (value == null || type.IsEnum || type.IsArray || type == typeof(string) || value is not IEnumerable)
							{
								Append(type, value);
							}
							else
							{
								var elemType = type.GetItemType()!;

								value = ConvertIEnumerableToArray(value, elemType);

								Append(GetArrayType(elemType), value);
							}

							break;
						}

					case QueryElementType.SqlExpression :
						{
							var elem = (SqlExpression)e;

							Append(elem.Type);
							Append(elem.Expr);
							Append(elem.Precedence);
							Append((int)elem.Flags);
							Append((int)elem.NullabilityType);
							Append(elem.CanBeNullNullable);
							Append(elem.Parameters);

							break;
						}

					case QueryElementType.SqlNullabilityExpression :
					{
						var elem = (SqlNullabilityExpression)e;
						Append(elem.SqlExpression);
						Append(elem.CanBeNull);

						break;
					}

					case QueryElementType.SqlAnchor :
					{
						var elem = (SqlAnchor)e;
						Append(elem.SqlExpression);
						Append((int)elem.AnchorKind);

						break;
					}

					case QueryElementType.SqlBinaryExpression :
						{
							var elem = (SqlBinaryExpression)e;

							Append(elem.SystemType);
							Append(elem.Expr1);
							Append(elem.Operation);
							Append(elem.Expr2);
							Append(elem.Precedence);

							break;
						}

					case QueryElementType.SqlUnaryExpression :
						{
							var elem = (SqlUnaryExpression)e;

							Append(elem.SystemType);
							Append(elem.Expr);
							Append((int)elem.Operation);
							Append(elem.Precedence);

							break;
						}

					case QueryElementType.SqlValue :
						{
							var elem = (SqlValue)e;

							Append(elem.ValueType);
							var type  = elem.Value?.GetType() ?? elem.ValueType.SystemType;
							Append(type, elem.Value);

							break;
						}

					case QueryElementType.SqlDefaultValueExpression :
						{
							var elem = (SqlDefaultValueExpression)e;

							Append(elem.Type);
							var type  = elem.Value?.GetType() ?? elem.Type.SystemType;
							Append(type, elem.Value);

							break;
						}

					case QueryElementType.SqlDataType :
						{
							var elem = (SqlDataType)e;

							Append(elem.Type);

							break;
						}

					case QueryElementType.SqlTable :
						{
							var elem = (SqlTable)e;

							Append(elem.SourceID);
							Append(elem.Expression);
							Append(elem.Alias);
							Append(elem.TableName);
							Append(elem.ObjectType);
							Append(elem.ID);

							if (elem.SequenceAttributes.IsNullOrEmpty())
								Builder.Append(" -");
							else
							{
								Append(elem.SequenceAttributes.Length);

								foreach (var a in elem.SequenceAttributes)
								{
									Append(a.Configuration);
									Append(a.SequenceName);
								}
							}

							Append(ObjectIndices[elem.All]);
							Append(elem.Fields.Count);

							foreach (var field in elem.Fields)
								Append(ObjectIndices[field]);

							Append((int)elem.SqlTableType);

							if (elem.SqlTableType != SqlTableType.Table)
							{
								if (elem.TableArguments == null)
									Append(0);
								else
								{
									Append(elem.TableArguments.Length);

									foreach (var expr in elem.TableArguments)
										Append(ObjectIndices[expr]);
								}
							}

							Append((int)elem.TableOptions);

							Append(elem.SqlQueryExtensions);

							break;
						}

					case QueryElementType.SqlCteTable :
						{
							var elem = (SqlCteTable)e;

							Append(elem.SourceID);
							Append(elem.Alias);

							AppendDelayed(elem.Cte);

							Append(ObjectIndices[elem.All]);
							Append(elem.Fields.Count);

							foreach (var field in elem.Fields)
								Append(ObjectIndices[field]);

							Append(elem.SqlQueryExtensions);
							Append(elem.CanBeNull);

							break;
						}

					case QueryElementType.SqlRawSqlTable :
						{
							var elem = (SqlRawSqlTable)e;

							Append(elem.SourceID);
							Append(elem.Alias);
							Append(elem.ObjectType);
							Append(elem.IsScalar);

							Append(ObjectIndices[elem.All]);
							Append(elem.Fields.Count);

							foreach (var field in elem.Fields)
								Append(ObjectIndices[field]);

							Append(elem.SQL);

							if (elem.Parameters == null)
								Append(0);
							else
							{
								Append(elem.Parameters.Length);

								foreach (var expr in elem.Parameters)
									Append(ObjectIndices[expr]);
							}

							Append(elem.SqlQueryExtensions);

							break;
						}

					case QueryElementType.ExprPredicate :
						{
							var elem = (SqlPredicate.Expr)e;

							Append(elem.Expr1);

							break;
						}

					case QueryElementType.NotPredicate :
						{
							var elem = (SqlPredicate.Not)e;

							Append(elem.Predicate);

							break;
						}

					case QueryElementType.TruePredicate :
						{
							break;
						}

					case QueryElementType.FalsePredicate :
						{
							break;
						}

					case QueryElementType.ExprExprPredicate :
						{
							var elem = (SqlPredicate.ExprExpr)e;

							Append(elem.Expr1);
							Append((int)elem.Operator);
							Append(elem.Expr2);
							Append(elem.UnknownAsValue);
							Append(elem.NotNullableExpr1);
							Append(elem.NotNullableExpr2);

							break;
						}

					case QueryElementType.LikePredicate :
						{
							var elem = (SqlPredicate.Like)e;

							Append(elem.Expr1);
							Append(elem.IsNot);
							Append(elem.Expr2);
							Append(elem.Escape);
							Append(elem.FunctionName);
							break;
						}

					case QueryElementType.SearchStringPredicate:
					{
						var elem = (SqlPredicate.SearchString)e;

						Append(elem.Expr1);
						Append(elem.IsNot);
						Append(elem.Expr2);
						Append((int)elem.Kind);
						Append(elem.CaseSensitive);
						break;
					}

					case QueryElementType.BetweenPredicate :
						{
							var elem = (SqlPredicate.Between)e;

							Append(elem.Expr1);
							Append(elem.IsNot);
							Append(elem.Expr2);
							Append(elem.Expr3);

							break;
						}

					case QueryElementType.IsTruePredicate :
						{
							var elem = (SqlPredicate.IsTrue)e;

							Append(elem.Expr1);
							Append(elem.IsNot);
							Append(elem.TrueValue);
							Append(elem.FalseValue);
							Append(elem.WithNull);

							break;
						}

					case QueryElementType.IsNullPredicate :
						{
							var elem = (SqlPredicate.IsNull)e;

							Append(elem.Expr1);
							Append(elem.IsNot);

							break;
						}

					case QueryElementType.IsDistinctPredicate :
						{
							var elem = (SqlPredicate.IsDistinct)e;

							Append(elem.Expr1);
							Append(elem.IsNot);
							Append(elem.Expr2);

							break;
						}

					case QueryElementType.InSubQueryPredicate :
						{
							var elem = (SqlPredicate.InSubQuery)e;

							Append(elem.Expr1);
							Append(elem.IsNot);
							Append(elem.SubQuery);
							Append(elem.DoNotConvert);

							break;
						}

					case QueryElementType.InListPredicate :
						{
							var elem = (SqlPredicate.InList)e;

							Append(elem.Expr1);
							Append(elem.IsNot);
							Append(elem.Values);
							Append(elem.WithNull);

							break;
						}

					case QueryElementType.ExistsPredicate:
					{
						var elem = (SqlPredicate.Exists)e;

						Append(elem.IsNot);
						Append(elem.SubQuery);

						break;
					}

					case QueryElementType.SqlQuery :
						{
							var elem = (SelectQuery)e;

							Append(elem.SourceID);
							Append(elem.From);

							Append(elem.Select);

							Append(elem.Where);
							Append(elem.GroupBy);
							Append(elem.Having);
							Append(elem.OrderBy);
							Append(elem.IsParameterDependent);
							Append(elem.QueryName);
							Append(elem.DoNotSetAliases);

							if (!elem.HasSetOperators)
								Builder.Append(" -");
							else
								Append(elem.SetOperators);

							if (ObjectIndices.TryGetValue(elem.All, out var index))
								Append(index);
							else
								Builder.Append(" -");

							Append(elem.SqlQueryExtensions);

							break;
						}

					case QueryElementType.Column :
						{
							var elem = (SqlColumn) e;

							Append(elem.Parent!.SourceID);
							Append(elem.Expression);
							Append(elem.RawAlias);

							break;
						}

					case QueryElementType.SearchCondition :
						{
							Append(((SqlSearchCondition)e).IsOr);
							Append(((SqlSearchCondition)e).CanReturnUnknown);
							Append(((SqlSearchCondition)e).Predicates);
							break;
						}

					case QueryElementType.TableSource :
						{
							var elem = (SqlTableSource)e;

							Append(elem.Source);
							Append(elem.RawAlias);
							Append(elem.Joins);

							break;
						}

					case QueryElementType.JoinedTable :
						{
							var elem = (SqlJoinedTable)e;

							Append((int)elem.JoinType);
							Append(elem.Table);
							Append(elem.IsWeak);
							Append(elem.Condition);
							Append(elem.SqlQueryExtensions);

							break;
						}

					case QueryElementType.SelectClause :
						{
							var elem = (SqlSelectClause)e;

							Append(elem.IsDistinct);
							Append(elem.SkipValue);
							Append(elem.TakeValue);
							Append((int?)elem.TakeHints);
							Append(elem.OptimizeDistinct);
							Append(elem.DistinctOn);

							Append(elem.Columns);

							break;
						}

					case QueryElementType.InsertClause :
						{
							var elem = (SqlInsertClause)e;

							Append(elem.Items);
							Append(elem.Into);
							Append(elem.WithIdentity);

							break;
						}

					case QueryElementType.UpdateClause :
						{
							var elem = (SqlUpdateClause)e;

							Append(elem.Items);
							Append(elem.Keys);
							Append(elem.Table);
							Append(elem.TableSource);
							Append(elem.HasComparison);

							break;
						}

					case QueryElementType.WithClause :
						{
							var elem = (SqlWithClause)e;

							Append(elem.Clauses);

							break;
						}

					case QueryElementType.CteClause:
						{
							var elem = (CteClause)e;

							Append(elem.Name);
							Append(elem.Body);
							Append(elem.ObjectType);
							Append(elem.Fields);
							Append(elem.IsRecursive);

							// Annotations bag: count, then (name, type?, value) triples.
							// Type is null when value is null. Values are serialized via
							// SerializationConverter — primitives and simple types survive.
							var annotations = elem.Annotations.GetAnnotations().ToArray();
							Append(annotations.Length);
							foreach (var annotation in annotations)
							{
								Append(annotation.Name);
								var value = annotation.Value;
								if (value is null)
								{
									Append((Type?)null);
								}
								else
								{
									var valueType = value.GetType();
									Append(valueType, value);
								}
							}

							break;
						}

					case QueryElementType.SelectStatement :
						{
							var elem = (SqlSelectStatement)e;
							Append(elem.Tag);
							Append(elem.With);
							Append(elem.SelectQuery);
							Append(elem.SqlQueryExtensions);

							break;
						}

					case QueryElementType.InsertStatement :
						{
							var elem = (SqlInsertStatement)e;
							Append(elem.Tag);
							Append(elem.With);
							Append(elem.Insert);
							Append(elem.SelectQuery);
							Append(elem.Output);
							Append(elem.SqlQueryExtensions);

							break;
						}

					case QueryElementType.InsertOrUpdateStatement :
						{
							var elem = (SqlInsertOrUpdateStatement)e;
							Append(elem.Tag);
							Append(elem.With);
							Append(elem.Insert);
							Append(elem.Update);
							Append(elem.UpdateWhere);
							Append(elem.SelectQuery);
							Append(elem.SqlQueryExtensions);

							break;
						}

					case QueryElementType.UpdateStatement :
						{
							var elem = (SqlUpdateStatement)e;
							Append(elem.Tag);
							Append(elem.With);
							Append(elem.SelectQuery);
							Append(elem.Update);
							Append(elem.Output);
							Append(elem.SqlQueryExtensions);

							break;
						}

					case QueryElementType.DeleteStatement :
						{
							var elem = (SqlDeleteStatement)e;

							Append(elem.Tag);
							Append(elem.With);
							Append(elem.Table);
							Append(elem.Output);
							Append(elem.Top);
							Append(elem.SelectQuery);
							Append(elem.SqlQueryExtensions);

							break;
						}

					case QueryElementType.SetExpression :
						{
							var elem = (SqlSetExpression)e;
							Append(elem.Column);
							Append(elem.Expression);

							break;
						}

					case QueryElementType.CreateTableStatement :
						{
							var elem = (SqlCreateTableStatement)e;

							Append(elem.Tag);
							Append(elem.Table);
							Append(elem.StatementHeader);
							Append(elem.StatementFooter);
							Append((int)elem.DefaultNullable);
							Append(elem.SqlQueryExtensions);

							break;
						}

					case QueryElementType.DropTableStatement :
					{
						var elem = (SqlDropTableStatement)e;

						Append(elem.Tag);
						Append(elem.Table);
						Append(elem.SqlQueryExtensions);

						break;
					}

					case QueryElementType.TruncateTableStatement :
					{
						var elem = (SqlTruncateTableStatement)e;

						Append(elem.Tag);
						Append(elem.Table);
						Append(elem.ResetIdentity);
						Append(elem.SqlQueryExtensions);

						break;
					}

					case QueryElementType.FromClause    : Append(((SqlFromClause)   e).Tables);          break;
					case QueryElementType.WhereClause   : Append(((SqlWhereClause)  e).SearchCondition); break;
					case QueryElementType.HavingClause  : Append(((SqlHavingClause) e).SearchCondition); break;
					case QueryElementType.GroupByClause :
						{
							Append((int)((SqlGroupByClause)e).GroupingType);
							Append(((SqlGroupByClause)e).Items);
							break;
						}

					case QueryElementType.GroupingSet   : Append(((SqlGroupingSet)e).Items);             break;
					case QueryElementType.OrderByClause : Append(((SqlOrderByClause)e).Items);           break;

					case QueryElementType.SqlFragment:
					{
						var elem = (SqlFragment)e;

						Append(elem.Expr);
						Append(elem.Precedence);
						Append(elem.Parameters);

						break;
					}

					case QueryElementType.OrderByItem :
						{
							var elem = (SqlOrderByItem)e;

							Append(elem.Expression);
							Append(elem.IsDescending);
							Append(elem.IsPositioned);
							Append((int)elem.NullsPosition);

							break;
						}

					case QueryElementType.SetOperator :
						{
							var elem = (SqlSetOperator)e;

							Append(elem.SelectQuery);
							Append((int)elem.Operation);

							break;
						}

					case QueryElementType.SqlTableLikeSource:
						{
							var elem = (SqlTableLikeSource)e;

							Append(elem.SourceID);
							Append(elem.SourceEnumerable);
							Append(elem.SourceQuery);
							Append(elem.SourceFields);

							break;
						}

					case QueryElementType.MergeOperationClause:
						{
							var elem = (SqlMergeOperationClause)e;

							Append((int)elem.OperationType);
							Append(elem.Where);
							Append(elem.WhereDelete);
							Append(elem.Items);

							break;
						}

					case QueryElementType.MergeStatement:
						{
							var elem = (SqlMergeStatement)e;

							Append(elem.Tag);
							Append(elem.With);
							Append(elem.Hint);
							Append(elem.Target);
							Append(elem.Source);
							Append(elem.On);
							Append(elem.Operations);
							Append(elem.Output);
							Append(elem.SqlQueryExtensions);

						break;
						}

					case QueryElementType.MultiInsertStatement:
						{
							var elem = (SqlMultiInsertStatement)e;

							Append((int)elem.InsertType);
							Append(elem.Source);
							Append(elem.Inserts);
							Append(elem.SqlQueryExtensions);

							break;
						}

					case QueryElementType.ConditionalInsertClause:
						{
							var elem = (SqlConditionalInsertClause)e;

							Append(elem.When);
							Append(elem.Insert);

							break;
						}

					case QueryElementType.SqlValuesTable:
						{
							var elem = (SqlValuesTable)e;
							var rows = EnumerableData[elem];

							Append(elem.Fields);
							Append(rows.Count);
							foreach (var row in rows)
								Append(row);

							break;
						}

					case QueryElementType.SqlAliasPlaceholder:
						{
							break;
						}

					case QueryElementType.SqlRow:
						{
							var elem = (SqlRowExpression)e;

							Append(elem.Values);

							break;
						}

					case QueryElementType.OutputClause:
						{
							var elem = (SqlOutputClause)e;

							Append(elem.OutputTable);

							if (elem.HasOutputItems)
								Append(elem.OutputItems);
							else
								Builder.Append(" -");

							Append(elem.OutputColumns);

							break;
						}

					case QueryElementType.Comment:
					{
						var elem = (SqlComment)e;
						AppendStringList(elem.Lines);
						break;
					}

					case QueryElementType.SqlQueryExtension:
					{
						var ext = (SqlQueryExtension)e;
						Append(ext.Configuration);
						Append((int)ext.Scope);
						Append(ext.BuilderType);
						Append(ext.Arguments.Count);

						foreach (var argument in ext.Arguments)
						{
							Append(argument.Key);
							Append(argument.Value);
						}

						break;
					}

					case QueryElementType.SqlCast:
					{
						var elem = (SqlCastExpression)e;
						Append(elem.ToType);
						Append(elem.Expression);
						Append(elem.FromType);
						Append(elem.IsMandatory);
						break;
					}

					case QueryElementType.SqlParameterCast:
					{
						var elem = (SqlParameterCastExpression)e;
						Append(elem.Parameter);
						break;
					}

					case QueryElementType.SqlInterval:
					{
						var elem = (SqlIntervalExpression)e;
						Append(elem.Type);
						Append(elem.Value);
						Append((int)elem.IntervalType.Domain);
						Append((int)elem.IntervalType.Resolution);
						Append(elem.IntervalType.IsSigned);
						break;
					}

					case QueryElementType.SqlIntervalDifference:
					{
						var elem = (SqlIntervalDifferenceExpression)e;
						Append(elem.Type);
						Append(elem.Start);
						Append(elem.End);
						Append((int)elem.IntervalType.Domain);
						Append((int)elem.IntervalType.Resolution);
						Append(elem.IntervalType.IsSigned);
						break;
					}

					case QueryElementType.SqlIntervalPart:
					{
						var elem = (SqlIntervalPartExpression)e;
						Append(elem.Type);
						Append(elem.Interval);
						Append((int)elem.Unit);
						Append((int)elem.Kind);
						// -1 stands for "nothing encloses it" - Days does not wrap.
						Append(elem.Within is { } within ? (int)within : -1);
						break;
					}

					case QueryElementType.SqlTemporalArithmetic:
					{
						var elem = (SqlTemporalArithmeticExpression)e;
						Append(elem.Type);
						Append(elem.Temporal);
						Append(elem.Interval);
						Append(elem.IsSubtract);
						break;
					}

					case QueryElementType.SqlCondition:
					{
						var elem = (SqlConditionExpression)e;
						Append(elem.Condition);
						Append(elem.TrueValue);
						Append(elem.FalseValue);
						break;
					}

					case QueryElementType.SqlCase:
					{
						var elem = (SqlCaseExpression)e;

						Append(elem.Type);
						Append(elem.Cases.Count);

						foreach (var caseItem in elem.Cases)
						{
							Append(caseItem.Condition);
							Append(caseItem.ResultExpression);
						}

						Append(elem.ElseExpression);

						break;
					}

					case QueryElementType.CompareTo:
					{
						var elem = (SqlCompareToExpression)e;

						Append(elem.Expression1);
						Append(elem.Expression2);

						break;
					}

					case QueryElementType.SqlCoalesce:
					{
						var elem = (SqlCoalesceExpression)e;

						Append(elem.Expressions);
						break;
					}

					case QueryElementType.SqlConcat:
					{
						var elem = (SqlConcatExpression)e;

						Append(elem.PreserveNull);
						Append(elem.Expressions);
						break;
					}

					case QueryElementType.SqlExtendedFunction:
					{
						var elem = (SqlExtendedFunction)e;
						Append(elem.Type);
						Append(elem.FunctionName);
						Append(elem.Arguments);
						Append(elem.ArgumentsNullability);
						Append(elem.IsAggregate);
						Append(elem.CanBeAffectedByOrderBy);
						Append(elem.CanBeNull);
						Append(elem.CanBeNullInAggregationQuery);
						Append(elem.WithinGroup);
						Append(elem.Filter);
						Append(elem.OrderBy);
						Append(elem.PartitionBy);
						Append(elem.FrameClause);
						Append(elem.KeepClause);
						Append((int)elem.NullTreatment);
						Append((int)elem.FromPosition);
						Append(elem.IsWindowFunction);
						Append((int)elem.ArgumentDomain);
						break;
					}

					case QueryElementType.SqlFunctionArgument:
					{
						var elem = (SqlFunctionArgument)e;
						Append(elem.Expression);
						Append(elem.Suffix);
						Append((int)elem.Modifier);
						break;
					}

					case QueryElementType.SqlWindowOrderItem:
					{
						var elem = (SqlWindowOrderItem)e;
						Append(elem.Expression);
						Append(elem.IsDescending);
						Append((int)elem.NullsPosition);
						break;
					}

					case QueryElementType.SqlFrameClause:
					{
						var elem = (SqlFrameClause)e;
						Append(elem.Start);
						Append((int)elem.FrameType);
						Append(elem.End);
						Append((int)elem.Exclusion);
						break;
					}

					case QueryElementType.SqlFrameBoundary:
					{
						var elem = (SqlFrameBoundary)e;
						Append(elem.IsPreceding);
						Append((int)elem.BoundaryType);
						Append(elem.Offset);
						break;
					}

					case QueryElementType.SqlKeepClause:
					{
						var elem = (SqlKeepClause)e;
						Append((int)elem.Type);
						Append(elem.OrderBy);
						break;
					}

					case QueryElementType.SqlObjectNameExpression:
					case QueryElementType.SqlRawStatement:
						// Produced server-side during scenario render; never present in a client-serialized statement.
						// Make that explicit instead of falling through to the generic "not implemented" message.
						throw new InvalidOperationException($"{e.ElementType} is produced during server-side render and is not remote-serializable.");

					default:
						throw new InvalidOperationException($"Serialize not implemented for element {e.ElementType}");
				}

				Builder.AppendLine();
			}

			void Append<T>(ICollection<T>? exprs)
				where T : IQueryElement
			{
				if (exprs == null)
					Builder.Append(" -");
				else
				{
					Append(exprs.Count);

					foreach (var e in exprs)
						Append(ObjectIndices[e]);
				}
			}

			void Append(bool[]? exprs)
			{
				if (exprs == null)
					Builder.Append(" -");
				else
				{
					Append(exprs.Length);

					foreach (var e in exprs)
						Append(e);
				}
			}
		}

		#endregion

		#region QueryDeserializer

		public sealed class QueryDeserializer : DeserializerBase
		{
			SqlStatement   _statement  = null!;

			readonly Dictionary<int,SelectQuery> _queries = new ();
			readonly List<Action>                _actions = new ();

			public QueryDeserializer(MappingSchema serializationMappingSchema, MappingSchema contextSchema, DataOptions options, RemoteQueryPolicy? policy)
				: base(serializationMappingSchema, contextSchema, options, policy)
			{
			}

			internal bool CteSelfReferenceInLastBranchOnly { get; init; }

			/// <summary><see cref="LinqToDB.Remote.LinqService.MaxQueryDepth"/>; <c>0</c> skips the depth check.</summary>
			internal int MaxQueryDepth { get; init; }

			/// <summary>The request's work budget; <see langword="null"/> when <see cref="LinqToDB.Remote.LinqService.MaxRequestWork"/> is <c>0</c>.</summary>
			internal RemoteRequestBudget? Budget { get; init; }

			readonly List<RequestShapeCheck.ParsedObject> _parsedObjects = new();
			readonly List<int>                            _readTargets   = new();

			DataOptions DeserializeOptions(DataOptions options)
			{
				// Must match SerializeOptions order. The integer token is read first so the greedy ReadInt is not
				// adjacent to the statement that follows the options with no separator.
				var defaultNullsPosition          = ReadEnum<Sql.NullsPosition>();
				var compareNulls                  = ReadEnum<CompareNulls>();
				var preferExistsForScalar         = ReadBool();
				var enableConstantExprInOrderBy   = ReadBool();
				var generateFinalAliases          = ReadBool();
				var useCombinedCommands           = ReadBool();
				var useDbBatch                    = ReadBool();

				options = options
					.WithOptions<LinqOptions>(lo => lo
						.WithCompareNulls(compareNulls)
						.WithPreferExistsForScalar(preferExistsForScalar)
						.WithCombinedCommands(useCombinedCommands)
						.WithDbBatch(useDbBatch))
					.WithOptions<SqlOptions>(so =>
						so.WithEnableConstantExpressionInOrderBy(enableConstantExprInOrderBy)
							.WithGenerateFinalAliases(generateFinalAliases)
							.WithDefaultNullsPosition(defaultNullsPosition));

				return options;
			}

			public LinqServiceQuery Deserialize(string str)
			{
				Str = str;

				// Deserialize QueryHints.
				//
				List<string>? queryHints = null;

				var queryHintCount = ReadElementCount();

				NextLine();

				if (queryHintCount > 0)
				{
					queryHints = new List<string>();

					for (var i = 0; i < queryHintCount; i++)
					{
						var pos = Pos;

						while (Pos < Str.Length && Peek() != '\n' && Peek() != '\r')
							Pos++;

						queryHints.Add(Str.Substring(pos, Pos - pos));

						NextLine();
					}
				}

				// Deserialize options.
				//
				var options = DeserializeOptions(Options);

				NextLine();

				// Deserialize statement.
				//
				var checkShape = MaxQueryDepth > 0 || Budget != null;

				if (checkShape)
					ReadTargets = _readTargets;

				try
				{
					while (Parse()) {}

					foreach (var action in _actions)
						action();

					// before any walk of the graph: CteReferenceCheck and the validator below recurse over it
					if (checkShape)
					{
						if (Budget != null)
							Budget.Policy = Policy;

						RequestShapeCheck.Run(_parsedObjects, _readTargets, _statement, MaxQueryDepth, Budget, Policy);
					}

					// any client: a CTE reference outside its WITH clause would read the table of that name
					if (CteReferenceCheck.FindInvalidReference(_statement, CteSelfReferenceInLastBranchOnly) is { } reference)
					{
						if (Policy == null)
							throw new LinqToDBException($"Malformed remote request: CTE '{reference.Cte?.Name}' is referenced outside the scope of its WITH clause.");

						Policy.RejectNode("SqlCteTable.Cte");
					}

					if (Policy != null)
						RemoteQueryValidator.Validate(Policy, ObjectIndices.Values, _statement, queryHints);
				}
				catch (Exception ex) when (Policy is { HasRejections: true })
				{
					Policy.ThrowIfRejected(ex);
					throw;
				}

				Policy?.ThrowIfRejected();

				return new LinqServiceQuery { Statement = _statement, QueryHints = queryHints, DataOptions = options };
			}

			bool Parse()
			{
				NextLine();

				if (Pos >= Str.Length)
					return false;

				var obj  = null as object;
				var idx  = ReadInt(); Pos++;
				var type = ReadInt(); Pos++;

				var targetStart = _readTargets.Count;

				ValueTextLength = 0;

				switch ((QueryElementType)type)
				{
					case (QueryElementType)TypeIndex      : obj = ResolveStandaloneType(ReadString());      break;
					case (QueryElementType)TypeArrayIndex : obj = ReadStandaloneArrayType();                break;

					case QueryElementType.SqlField :
						{
							var dbDataType       = ReadDbDataType();
							var name             = ReadString()!;
							var physicalName     = ReadString()!;
							var nullable         = ReadBool();
							var isPrimaryKey     = ReadBool();
							var primaryKeyOrder  = ReadInt();
							var isIdentity       = ReadBool();
							var isUpdatable      = ReadBool();
							var isInsertable     = ReadBool();
							var isDynamic        = ReadBool();
							var createFormat     = ReadString();
							var createOrder      = ReadNullableInt();

							SqlField field;
							obj = field = new SqlField(name, physicalName)
							{
								Type            = dbDataType,
								CanBeNull       = nullable,
								IsPrimaryKey    = isPrimaryKey,
								PrimaryKeyOrder = primaryKeyOrder,
								IsIdentity      = isIdentity,
								IsUpdatable     = isUpdatable,
								IsInsertable    = isInsertable,
								IsDynamic       = isDynamic,
								CreateFormat    = createFormat,
								CreateOrder     = createOrder,
							};

							ReadDelayedObject(table =>
							{
								field.Table = table as ISqlTableSource;
								if (table is SqlTable sqlTable && sqlTable.ObjectType != null)
								{
									var ed = _contextSchema.GetEntityDescriptor(sqlTable.ObjectType, _options.ConnectionOptions.OnEntityDescriptorCreated);
									field.ColumnDescriptor = ed[field.Name]!;
								}
							});

							break;
						}

					case QueryElementType.SqlCteField :
						{
							var dbDataType = ReadDbDataType();
							var name      = ReadString()!;

							SqlCteField cteField;
							obj = cteField = new SqlCteField(dbDataType, name);

							ReadDelayedObject(column =>
							{
								cteField.Column = column as SqlColumn;
							});

							break;
						}

					case QueryElementType.SqlCteTableField :
						{
							SqlCteTableField cteTableField;
							obj = cteTableField = new SqlCteTableField((SqlCteField?)null);

							ReadDelayedObject(table =>
							{
								cteTableField.Table = table as ISqlTableSource;
							});

							ReadDelayedObject(cf =>
							{
								cteTableField.CteField = cf as SqlCteField;
							});

							break;
						}

					case QueryElementType.SqlFunction :
						{
							var dbDataType    = ReadDbDataType();
							var name          = ReadString()!;
							var flags         = ReadEnum<SqlFlags>();
							var nullability   = ReadEnum<ParametersNullabilityType>();
							var canBeNull     = ReadNullableBool();
							var parameters    = ReadArray<ISqlExpression>()!;
							var doNotOptimize = ReadBool();

						#pragma warning disable LINQ2DB0007 // wire text, checked by RemoteQueryValidator after deserialization
						obj = new SqlFunction(dbDataType, name, flags, nullability, canBeNull, parameters)
						#pragma warning restore LINQ2DB0007
							{
								DoNotOptimize = doNotOptimize,
							};

							break;
						}

					case QueryElementType.SqlParameter :
						{
							var name             = ReadString();
							var isQueryParameter = ReadBool();
							var dbDataType       = ReadDbDataType();

							var value            = ReadValue(ReadType(RemoteTypeRole.Value)!);

							obj = new SqlParameter(dbDataType, name, value)
							{
								IsQueryParameter = isQueryParameter,
							};

							break;
						}

					case QueryElementType.SqlExpression :
						{
							var dbDataType  = ReadDbDataType();
							var expr        = ReadString()!;
							var precedence  = ReadInt();
							var flags       = ReadEnum<SqlFlags>();
							var nullability = ReadEnum<ParametersNullabilityType>();
							var canBeNull   = ReadNullableBool();
							var parameters  = ReadArray<ISqlExpression>()!;

							#pragma warning disable LINQ2DB0007 // wire text, checked by RemoteQueryValidator after deserialization
							obj = new SqlExpression(dbDataType, expr, precedence, flags, nullability, canBeNull, parameters);
							#pragma warning restore LINQ2DB0007

							break;
						}

					case QueryElementType.SqlNullabilityExpression :
					{
						var sqlExpression = Read<ISqlExpression>()!;
						var isNullable = ReadBool();

						obj = new SqlNullabilityExpression(sqlExpression, isNullable);

						break;
					}

					case QueryElementType.SqlAnchor :
					{
						var sqlExpression = Read<ISqlExpression>()!;
						var kind          = ReadEnum<SqlAnchor.AnchorKindEnum>();

						obj = new SqlAnchor(sqlExpression, kind);

						break;
					}

					case QueryElementType.SqlBinaryExpression :
						{
							var systemType = ReadType(RemoteTypeRole.DataType)!;
							var expr1      = Read<ISqlExpression>()!;
							var operation  = ReadString()!;
							var expr2      = Read<ISqlExpression>()!;
							var precedence = ReadInt();

							#pragma warning disable LINQ2DB0007 // wire text, checked by RemoteQueryValidator after deserialization
							obj = new SqlBinaryExpression(systemType, expr1, operation, expr2, precedence);
							#pragma warning restore LINQ2DB0007

							break;
						}

					case QueryElementType.SqlUnaryExpression:
					{
						var systemType = ReadType(RemoteTypeRole.DataType)!;
						var expr       = Read<ISqlExpression>()!;
						var operation  = ReadEnum<SqlUnaryOperation>();
						var precedence = ReadInt();

						obj = new SqlUnaryExpression(systemType, expr, operation, precedence);

						break;
					}

					case QueryElementType.SqlValue :
						{
							var dbDataType    = ReadDbDataType();
							var value         = ReadValue(ReadType(RemoteTypeRole.Value)!);

							obj = new SqlValue(dbDataType, value);

							break;
						}

					case QueryElementType.SqlDefaultValueExpression :
						{
							var dbDataType    = ReadDbDataType();
							var value         = ReadValue(ReadType(RemoteTypeRole.Value)!);

							obj = new SqlDefaultValueExpression(dbDataType, value);

							break;
						}

					case QueryElementType.SqlDataType :
						{
							var dbDataType = ReadDbDataType();

							obj = new SqlDataType(dbDataType);

							break;
						}

					case QueryElementType.SqlTable :
						{
							var sourceID           = ReadInt();
							var expression         = ReadString();
							var alias              = ReadString()!;
							var tableName          = ReadObjectName();
							var objectType         = ReadType(RemoteTypeRole.Object)!;
							var tableID            = ReadString();
							var sequenceAttributes = null as SequenceNameAttribute[];

							var count = ReadCount();

							if (count != null)
							{
								sequenceAttributes = new SequenceNameAttribute[count.Value];

								for (var i = 0; i < count.Value; i++)
									sequenceAttributes[i] = new SequenceNameAttribute(ReadString()!, ReadString()!);

								// sequence names are not validated, so an untrusted client's are not kept
								if (Policy != null)
									sequenceAttributes = null;
							}

							var all        = Read<SqlField>()!;
							var fields     = ReadArray<SqlField>()!;
							var flds       = new SqlField[fields.Length + 1];

							flds[0] = all;
							Array.Copy(fields, 0, flds, 1, fields.Length);

							var sqlTableType = ReadEnum<SqlTableType>();
							var tableArgs    = sqlTableType == SqlTableType.Table ? null : ReadArray<ISqlExpression>();
							var tableOptions = ReadEnum<TableOptions>();

							var extensions = ReadList<SqlQueryExtension>();

							obj = new SqlTable(
								#pragma warning disable LINQ2DB0007 // wire text, checked by RemoteQueryValidator after deserialization
								sourceID, expression, alias, tableName, objectType, sequenceAttributes, flds,
								#pragma warning restore LINQ2DB0007
								sqlTableType, tableArgs, tableOptions, tableID)
							{
								SqlQueryExtensions = extensions,
							};

							break;
						}

					case QueryElementType.SqlCteTable :
						{
							var sourceID  = ReadInt();
							var alias     = ReadString()!;

							//CteClause cte       = Read<CteClause>();
							SqlCteTable? cteTable = null;
							CteClause?   cte      = null;
							var isDelayed = true;

							ReadDelayedObject(o =>
							{
								cte = (CteClause)o!;

								if (cteTable == null)
									isDelayed = false;
								else
									cteTable.SetDelayedCteObject(cte);
							});

							var all        = Read<SqlField>()!;
							var fields     = ReadArray<SqlCteTableField>()!;
							var extensions = ReadList<SqlQueryExtension>();
							var canBeNull  = ReadNullableBool();

							cteTable = isDelayed ?
								new SqlCteTable(sourceID, alias, all, fields, null) :
								new SqlCteTable(sourceID, alias, all, fields, cte!);

							cteTable.SqlQueryExtensions = extensions;
							cteTable.CanBeNull          = canBeNull;

							obj = cteTable;

							break;
						}

					case QueryElementType.SqlRawSqlTable :
						{
							var sourceID   = ReadInt();
							var alias      = ReadString()!;
							var objectType = ReadType(RemoteTypeRole.Object)!;
							var isScalar   = ReadBool();

							var all    = Read<SqlField>()!;
							var fields = ReadArray<SqlField>()!;
							var flds   = new SqlField[fields.Length + 1];

							flds[0] = all;
							Array.Copy(fields, 0, flds, 1, fields.Length);

							var sql        = ReadString()!;
							var parameters = ReadArray<ISqlExpression>()!;
							var extensions = ReadList<SqlQueryExtension>();

							obj = new SqlRawSqlTable(sourceID, alias, objectType, flds, sql, isScalar, parameters)
							{
								SqlQueryExtensions = extensions,
							};

							break;
						}

					case QueryElementType.ExprPredicate :
						{
							var expr1      = Read<ISqlExpression>()!;

							obj = new SqlPredicate.Expr(expr1);

							break;
						}

					case QueryElementType.NotPredicate :
						{
							var predicate = Read<ISqlPredicate>()!;

							obj = new SqlPredicate.Not(predicate);

							break;
						}

					case QueryElementType.TruePredicate :
						{
							obj = SqlPredicate.True;

							break;
						}

					case QueryElementType.FalsePredicate :
						{
							obj = SqlPredicate.False;

							break;
						}

					case QueryElementType.ExprExprPredicate :
						{
							var expr1        = Read<ISqlExpression>()!;
							var @operator    = ReadEnum<SqlPredicate.Operator>();
							var expr2        = Read<ISqlExpression>()!;
							var unknownValue = ReadNullableBool();
							var notNullableExpr1 = ReadBool();
							var notNullableExpr2 = ReadBool();

							obj = new SqlPredicate.ExprExpr(expr1, @operator, expr2, unknownValue, notNullableExpr1, notNullableExpr2);

							break;
						}

					case QueryElementType.LikePredicate :
						{
							var expr1  = Read<ISqlExpression>()!;
							var isNot  = ReadBool();
							var expr2  = Read<ISqlExpression>()!;
							var escape = Read<ISqlExpression>();
							var fun    = ReadString();
#pragma warning disable LINQ2DB0007 // wire text, checked by RemoteQueryValidator after deserialization
							obj = new SqlPredicate.Like(expr1, isNot, expr2, escape, fun);
#pragma warning restore LINQ2DB0007

							break;
						}

					case QueryElementType.SearchStringPredicate:
					{
						var expr1         = Read<ISqlExpression>()!;
						var isNot         = ReadBool();
						var expr2         = Read<ISqlExpression>()!;
						var kind          = ReadEnum<SqlPredicate.SearchString.SearchKind>();
						var caseSensitive = Read<ISqlExpression>()!;
						obj = new SqlPredicate.SearchString(expr1, isNot, expr2, kind, caseSensitive);

						break;
					}

					case QueryElementType.BetweenPredicate :
						{
							var expr1 = Read<ISqlExpression>()!;
							var isNot = ReadBool();
							var expr2 = Read<ISqlExpression>()!;
							var expr3 = Read<ISqlExpression>()!;

							obj = new SqlPredicate.Between(expr1, isNot, expr2, expr3);

							break;
						}

					case QueryElementType.IsTruePredicate :
						{
							var expr1 = Read<ISqlExpression>()!;
							var isNot = ReadBool();
							var trueValue  = Read<ISqlExpression>()!;
							var falseValue = Read<ISqlExpression>()!;
							var withNull   = ReadNullableBool();

							obj = new SqlPredicate.IsTrue(expr1, trueValue, falseValue, withNull, isNot);

							break;
						}

					case QueryElementType.IsNullPredicate :
						{
							var expr1 = Read<ISqlExpression>()!;
							var isNot = ReadBool();

							obj = new SqlPredicate.IsNull(expr1, isNot);

							break;
						}

					case QueryElementType.IsDistinctPredicate :
						{
							var expr1 = Read<ISqlExpression>()!;
							var isNot = ReadBool();
							var expr2 = Read<ISqlExpression>()!;

							obj = new SqlPredicate.IsDistinct(expr1, isNot, expr2);

							break;
						}

					case QueryElementType.InSubQueryPredicate :
						{
							var expr1        = Read<ISqlExpression>()!;
							var isNot        = ReadBool();
							var subQuery     = Read<SelectQuery>()!;
							var doNotConvert = ReadBool();

							obj = new SqlPredicate.InSubQuery(expr1, isNot, subQuery, doNotConvert);

							break;
						}

					case QueryElementType.InListPredicate :
						{
							var expr1  = Read<ISqlExpression>()!;
							var isNot  = ReadBool();
							var values = ReadList<ISqlExpression>()!;
							var withNull = ReadNullableBool();

							obj = new SqlPredicate.InList(expr1, withNull, isNot, values);

							break;
						}

					case QueryElementType.ExistsPredicate:
					{
						var isNot    = ReadBool();
						var subQuery = Read<SelectQuery>()!;

						obj = new SqlPredicate.Exists(isNot, subQuery);

						break;
					}

					case QueryElementType.SqlQuery :
						{
							var sid                = ReadInt();
							var from               = Read<SqlFromClause>()!;
							var select             = Read<SqlSelectClause>()!;
							var where              = Read<SqlWhereClause>()!;
							var groupBy            = Read<SqlGroupByClause>()!;
							var having             = Read<SqlHavingClause>()!;
							var orderBy            = Read<SqlOrderByClause>()!;
							var parameterDependent = ReadBool();
							var queryName          = ReadString();
							var doNotSetAliases    = ReadBool();
							var unions             = ReadArray<SqlSetOperator>();

							var query = new SelectQuery(sid);

							query.Init(
								select,
								from,
								where,
								groupBy,
								having,
								orderBy,
								unions?.ToList(),
								null,
								parameterDependent,
								queryName,
								doNotSetAliases);

							_queries.Add(sid, query);

							query.All = Read<SqlField>()!;

							query.SqlQueryExtensions = ReadList<SqlQueryExtension>();

							obj = query;

							break;
						}

					case QueryElementType.Column :
						{
							var sid        = ReadInt();
							var expression = Read<ISqlExpression>()!;
							var alias      = ReadString();

							var col = new SqlColumn(null, expression, alias);

							_actions.Add(() => { col.Parent = _queries[sid]; });

							obj = col;

							break;
						}

					case QueryElementType.SearchCondition :
						obj = new SqlSearchCondition(ReadBool(), ReadNullableBool(), ReadArray<ISqlPredicate>()!);
						break;

					case QueryElementType.TableSource :
						{
							var source = Read<ISqlTableSource>()!;
							var alias  = ReadString();
							var joins  = ReadArray<SqlJoinedTable>();

							obj = new SqlTableSource(source, alias, joins);

							break;
						}

					case QueryElementType.JoinedTable :
						{
							var joinType   = ReadEnum<JoinType>();
							var table      = Read<SqlTableSource>()!;
							var isWeak     = ReadBool();
							var condition  = Read<SqlSearchCondition>()!;
							var extensions = ReadList<SqlQueryExtension>();

							obj = new SqlJoinedTable(joinType, table, isWeak, condition)
							{
								SqlQueryExtensions = extensions,
							};

							break;
						}

					case QueryElementType.SelectClause :
						{
							var isDistinct       = ReadBool();
							var skipValue        = Read<ISqlExpression>()!;
							var takeValue        = Read<ISqlExpression>()!;
							var takeHints        = ReadNullableEnum<TakeHints>();
							var optimizeDistinct = ReadBool();
							var distinctOn       = ReadArray<ISqlExpression>();
							var columns          = ReadArray<SqlColumn>()!;

							obj = new SqlSelectClause(isDistinct, takeValue, takeHints, skipValue, columns)
							{
								OptimizeDistinct = optimizeDistinct,
								DistinctOn       = distinctOn == null ? null : [..distinctOn],
							};

							break;
						}

					case QueryElementType.InsertClause :
						{
							var items = ReadArray<SqlSetExpression>();
							var into  = Read<SqlTable>();
							var wid   = ReadBool();

							var c = new SqlInsertClause { Into = into, WithIdentity = wid };

							if(items != null)
								c.Items.AddRange(items);
							obj = c;

							break;
						}

					case QueryElementType.UpdateClause :
						{
							var items         = ReadArray<SqlSetExpression>();
							var keys          = ReadArray<SqlSetExpression>();
							var table         = Read<ISqlNamedTable>();
							var tableSource   = Read<SqlTableSource>();
							var hasComparison = ReadBool();

							var c = new SqlUpdateClause { Table = table, TableSource = tableSource, HasComparison = hasComparison };

							if (items != null)
								c.Items.AddRange(items);
							if (keys != null)
								c.Keys.AddRange(keys);
							obj = c;

							break;
						}

					case QueryElementType.WithClause :
						{
							var items = ReadArray<CteClause>();

							var c = new SqlWithClause();
							if (items != null)
								c.Clauses.AddRange(items);

							obj = c;

							break;
						}

					case QueryElementType.CteClause:
						{
							var name        = ReadString()!;
							var body        = Read<SelectQuery>();
							var objectType  = ReadType(RemoteTypeRole.Object)!;
							var fields      = ReadArray<SqlCteField>()!;
							var isRecursive = ReadBool();

							var c = new CteClause(body, fields, objectType, isRecursive, name);

							var annotationCount = ReadElementCount();
							for (var i = 0; i < annotationCount; i++)
							{
								var annName  = ReadString()!;
								var rejected = Policy?.Rejections.Count ?? 0;
								var annType  = ReadType(RemoteTypeRole.Value);

								// a null type on the wire means no value follows; a rejected type still has its value to skip
								var annValue = annType != null || (Policy?.Rejections.Count ?? 0) > rejected ? ReadValue(annType) : null;
								c.Annotations.SetAnnotation(annName, annValue);
							}

							obj = c;

							break;
						}

					case QueryElementType.SelectStatement :
						{
							var tag         = Read<SqlComment>();
							var with        = Read<SqlWithClause>();
							var selectQuery = Read<SelectQuery>()!;
							var extensions  = ReadList<SqlQueryExtension>();

							obj = _statement = new SqlSelectStatement(selectQuery)
							{
								With = with,
								Tag  = tag,
								SqlQueryExtensions = extensions,
							};

							break;
						}

					case QueryElementType.InsertStatement :
						{
							var tag         = Read<SqlComment>();
							var with        = Read<SqlWithClause>();
							var insert      = Read<SqlInsertClause>()!;
							var selectQuery = Read<SelectQuery>()!;
							var output      = Read<SqlOutputClause>();
							var extensions  = ReadList<SqlQueryExtension>();

							obj = _statement = new SqlInsertStatement(selectQuery)
							{
								Insert             = insert,
								Output             = output,
								With               = with,
								Tag                = tag,
								SqlQueryExtensions = extensions,
							};

							break;
						}

					case QueryElementType.UpdateStatement :
						{
							var tag         = Read<SqlComment>();
							var with        = Read<SqlWithClause>();
							var selectQuery = Read<SelectQuery>()!;
							var update      = Read<SqlUpdateClause>()!;
							var output      = Read<SqlOutputClause>()!;
							var extensions  = ReadList<SqlQueryExtension>();

							obj = _statement = new SqlUpdateStatement(selectQuery)
							{
								Update             = update,
								Output             = output,
								With               = with,
								Tag                = tag,
								SqlQueryExtensions = extensions,
							};

							break;
						}

					case QueryElementType.InsertOrUpdateStatement :
						{
							var tag         = Read<SqlComment>();
							var with        = Read<SqlWithClause>();
							var insert      = Read<SqlInsertClause>()!;
							var update      = Read<SqlUpdateClause>()!;
							var updateWhere = Read<SqlSearchCondition>();
							var selectQuery = Read<SelectQuery>();
							var extensions  = ReadList<SqlQueryExtension>();

							obj = _statement = new SqlInsertOrUpdateStatement(selectQuery)
							{
								Insert             = insert,
								Update             = update,
								UpdateWhere        = updateWhere,
								With               = with,
								Tag                = tag,
								SqlQueryExtensions = extensions,
							};

							break;
						}

					case QueryElementType.DeleteStatement :
						{
							var tag         = Read<SqlComment>();
							var with        = Read<SqlWithClause>();
							var table       = Read<ISqlNamedTable>();
							var output      = Read<SqlOutputClause>();
							var top         = Read<ISqlExpression>()!;
							var selectQuery = Read<SelectQuery>();
							var extensions  = ReadList<SqlQueryExtension>();

							obj = _statement = new SqlDeleteStatement
							{
								Table       = table,
								Output      = output,
								Top         = top,
								SelectQuery = selectQuery,
								With        = with,
								Tag         = tag,
								SqlQueryExtensions = extensions,
							};

							break;
						}

					case QueryElementType.CreateTableStatement :
						{
							var tag             = Read<SqlComment>();
							var table           = Read<SqlTable>()!;
							var statementHeader = ReadString();
							var statementFooter = ReadString();
							var defaultNullable = ReadEnum<DefaultNullable>();
							var extensions      = ReadList<SqlQueryExtension>();

							obj = _statement = new SqlCreateTableStatement(table)
							{
								#pragma warning disable LINQ2DB0007 // wire text, checked by RemoteQueryValidator after deserialization
								StatementHeader    = statementHeader,
								StatementFooter    = statementFooter,
								#pragma warning restore LINQ2DB0007
								DefaultNullable    = defaultNullable,
								Tag                = tag,
								SqlQueryExtensions = extensions,
							};

							break;
						}

					case QueryElementType.DropTableStatement :
					{
						var tag        = Read<SqlComment>();
						var table      = Read<SqlTable>()!;
						var extensions = ReadList<SqlQueryExtension>();

						obj = _statement = new SqlDropTableStatement(table)
						{
							Tag                = tag,
							SqlQueryExtensions = extensions,
						};

						break;
					}

					case QueryElementType.TruncateTableStatement :
					{
						var tag        = Read<SqlComment>();
						var table      = Read<SqlTable>();
						var reset      = ReadBool();
						var extensions = ReadList<SqlQueryExtension>();

						obj = _statement = new SqlTruncateTableStatement
						{
							Table              = table,
							ResetIdentity      = reset,
							Tag                = tag,
							SqlQueryExtensions = extensions,
						};

						break;
					}

					case QueryElementType.SetExpression :
					{
						var column     = Read<ISqlExpression>();
						var expression = Read<ISqlExpression>();

						obj = new SqlSetExpression(column!, expression);

						break;
					}
					case QueryElementType.FromClause    : obj = new SqlFromClause   (ReadArray<SqlTableSource>()!);                break;
					case QueryElementType.WhereClause   : obj = new SqlWhereClause  (Read     <SqlSearchCondition>()!);            break;
					case QueryElementType.HavingClause  : obj = new SqlHavingClause (Read     <SqlSearchCondition>()!);            break;
					case QueryElementType.GroupByClause : obj = new SqlGroupByClause(ReadEnum<GroupingType>(), ReadArray<ISqlExpression>()!); break;
					case QueryElementType.GroupingSet   : obj = new SqlGroupingSet  (ReadArray<ISqlExpression>()!);                          break;
					case QueryElementType.OrderByClause : obj = new SqlOrderByClause(ReadArray<SqlOrderByItem>()!);                break;

					case QueryElementType.SqlFragment:
					{
						var expr       = ReadString()!;
						var precedence = ReadInt();
						var parameters = ReadArray<ISqlExpression>()!;

						#pragma warning disable LINQ2DB0007 // wire text, checked by RemoteQueryValidator after deserialization
						obj = new SqlFragment(expr, precedence, parameters);
						#pragma warning restore LINQ2DB0007

						break;
					}

					case QueryElementType.OrderByItem :
						{
							var expression    = Read<ISqlExpression>()!;
							var isDescending  = ReadBool();
							var isPositioned  = ReadBool();
							var nullsPosition = ReadEnum<Sql.NullsPosition>();

							obj = new SqlOrderByItem(expression, isDescending, isPositioned, nullsPosition);

							break;
						}

					case QueryElementType.SetOperator :
						{
							var sqlQuery     = Read<SelectQuery>()!;
							var setOperation = ReadEnum<SetOperation>();

							obj = new SqlSetOperator(sqlQuery, setOperation);

							break;
						}

					case QueryElementType.SqlTableLikeSource:
						{
							var sourceID         = ReadInt();
							var enumerableSource = Read<SqlValuesTable>()!;
							var querySource      = Read<SelectQuery>()!;
							var fields           = ReadArray<SqlField>()!;

							obj = new SqlTableLikeSource(sourceID, enumerableSource, querySource, fields);

							break;
						}

					case QueryElementType.MergeOperationClause:
						{
							var operationType = ReadEnum<MergeOperationType>();
							var where         = Read<SqlSearchCondition>()!;
							var whereDelete   = Read<SqlSearchCondition>()!;
							var items         = ReadArray<SqlSetExpression>()!;

							obj = new SqlMergeOperationClause(operationType, where, whereDelete, items);

							break;
						}

					case QueryElementType.MergeStatement:
						{
							var tag        = Read<SqlComment>();
							var with       = Read<SqlWithClause>();
							var hint       = ReadString();
							var target     = Read<SqlTableSource>()!;
							var source     = Read<SqlTableLikeSource>()!;
							var on         = Read<SqlSearchCondition>()!;
							var operations = ReadArray<SqlMergeOperationClause>()!;
							var output     = Read<SqlOutputClause>();
							var extensions = ReadList<SqlQueryExtension>();

							obj = _statement = new SqlMergeStatement(with, hint, target, source, on, operations)
							{
								Tag    = tag,
								Output = output,
								SqlQueryExtensions = extensions,
							};

							break;
						}

					case QueryElementType.MultiInsertStatement :
						{
							var insertType   = ReadEnum<MultiInsertType>();
							var source       = Read<SqlTableLikeSource>()!;
							var inserts      = ReadList<SqlConditionalInsertClause>()!;
							var extensions   = ReadList<SqlQueryExtension>();

							obj = _statement =
								new SqlMultiInsertStatement(insertType, source, inserts)
								{
									SqlQueryExtensions = extensions,
								};

							break;
						}

						case QueryElementType.ConditionalInsertClause:
						{
							var where  = Read<SqlSearchCondition>();
							var insert = Read<SqlInsertClause>()!;

							obj = new SqlConditionalInsertClause(insert, where);

							break;
						}

					case QueryElementType.SqlValuesTable:
						{
							var fields    = ReadArray<SqlField>()!;

							var rowsCount = ReadElementCount();
							var rows      = new List<List<ISqlExpression>>(rowsCount);

							for (var i = 0; i < rowsCount; i++)
								rows.Add(ReadList<ISqlExpression>()!);

							obj = new SqlValuesTable(fields, rows);

							break;
						}

					case QueryElementType.SqlAliasPlaceholder :
						{
							obj = SqlAliasPlaceholder.Instance;
							break;
						}

					case QueryElementType.SqlRow:
						{
							var values = ReadArray<ISqlExpression>()!;
							obj        = new SqlRowExpression(values);
							break;
						}

					case QueryElementType.OutputClause:
						{
							var output   = Read<ISqlNamedTable>();
							var items    = ReadArray<SqlSetExpression>()!;
							var columns  = ReadList<ISqlExpression>();

							var c = new SqlOutputClause()
							{
								OutputTable   = output,
								OutputColumns = columns,
							};

							if (items is { Length : > 0 })
								c.OutputItems.AddRange(items);

							obj = c;

							break;
						}

					case QueryElementType.Comment:
						{
							obj = new SqlComment(ReadStringList());
							break;
						}

					case QueryElementType.SqlQueryExtension:
						{
							var configuration = ReadString();
							var scope         = ReadEnum<Sql.QueryExtensionScope>();
							var builderType   = ReadType(RemoteTypeRole.Builder);
							var arguments     = new Dictionary<string,ISqlExpression>(StringComparer.Ordinal);

							var cnt = ReadElementCount();

							for (var j = 0; j < cnt; j++)
							{
								var key   = ReadString();
								var value = Read<ISqlExpression>();

								arguments.Add(key!, value!);
							}

							obj = new SqlQueryExtension()
							{
								Configuration = configuration,
								Scope         = scope,
								BuilderType   = builderType,
								Arguments     = arguments,
							};
							break;
						}

					case QueryElementType.SqlCast:
					{
						var dataType   = ReadDbDataType();
						var expression = Read<ISqlExpression>();
						var fromType   = Read<SqlDataType>();
						var mandatory  = ReadBool();

						obj = new SqlCastExpression(expression!, dataType!, fromType, mandatory);

						break;
					}

					case QueryElementType.SqlParameterCast:
					{
						obj = new SqlParameterCastExpression(Read<SqlParameter>()!);

						break;
					}

					// Field order here must mirror the writer's exactly - the stream carries no field names.
					case QueryElementType.SqlInterval:
					{
						var dataType   = ReadDbDataType();
						var value      = Read<ISqlExpression>();
						var domain     = ReadEnum<SqlIntervalDomain>();
						var resolution = ReadEnum<SqlIntervalUnit>();
						var isSigned   = ReadBool();

						obj = new SqlIntervalExpression(value!, dataType, new SqlIntervalType(domain, resolution, isSigned));

						break;
					}

					case QueryElementType.SqlIntervalDifference:
					{
						var dataType   = ReadDbDataType();
						var start      = Read<ISqlExpression>();
						var end        = Read<ISqlExpression>();
						var domain     = ReadEnum<SqlIntervalDomain>();
						var resolution = ReadEnum<SqlIntervalUnit>();
						var isSigned   = ReadBool();

						obj = new SqlIntervalDifferenceExpression(start!, end!, dataType, new SqlIntervalType(domain, resolution, isSigned));

						break;
					}

					case QueryElementType.SqlIntervalPart:
					{
						var dataType = ReadDbDataType();
						var interval = Read<ISqlExpression>();
						var unit     = ReadEnum<SqlIntervalUnit>();
						var kind     = ReadEnum<SqlIntervalPartKind>();
						var within   = ReadInt();

						if (within >= 0 && Policy != null && !EnumValues<SqlIntervalUnit>.IsDefined(within))
							Policy.RejectEnum(typeof(SqlIntervalUnit), within);

						obj = new SqlIntervalPartExpression(interval!, unit, kind, dataType, within < 0 ? null : (SqlIntervalUnit)within);

						break;
					}

					case QueryElementType.SqlTemporalArithmetic:
					{
						var dataType = ReadDbDataType();
						var temporal = Read<ISqlExpression>();
						var interval = Read<ISqlExpression>();
						var subtract = ReadBool();

						obj = new SqlTemporalArithmeticExpression(temporal!, interval!, subtract, dataType);

						break;
					}

					case QueryElementType.SqlCondition:
					{
						var condition = Read<ISqlPredicate>();
						var trueValue = Read<ISqlExpression>();
						var falseValue = Read<ISqlExpression>();

						obj = new SqlConditionExpression(condition!, trueValue!, falseValue!);

						break;
					}

					case QueryElementType.SqlCase:
					{
						var dbDataType = ReadDbDataType();
						var casesCount = ReadElementCount();

						var cases = new List<SqlCaseExpression.CaseItem>(casesCount);

						for (int i = 0; i < casesCount; i++)
						{
							var condition = Read<ISqlPredicate>();
							var resultExpression = Read<ISqlExpression>();

							cases.Add(new SqlCaseExpression.CaseItem(condition!, resultExpression!));
						}

						var elseExpression = Read<ISqlExpression>();

						obj = new SqlCaseExpression(dbDataType, cases, elseExpression);

						break;
					}

					case QueryElementType.CompareTo:
					{
						var expr1 = Read<ISqlExpression>();
						var expr2 = Read<ISqlExpression>();

						obj = new SqlCompareToExpression(expr1!, expr2!);

						break;
					}

					case QueryElementType.SqlCoalesce:
					{
						var expressions = ReadArray<ISqlExpression>()!;

						obj = new SqlCoalesceExpression(expressions);

						break;
					}

					case QueryElementType.SqlConcat:
					{
						var preserveNull = ReadBool();
						var expressions  = ReadArray<ISqlExpression>()!;

						obj = new SqlConcatExpression(preserveNull, expressions);

						break;
					}

					case QueryElementType.SqlExtendedFunction:
					{
						var functionType                = ReadDbDataType();
						var name                        = ReadString()!;
						var arguments                   = ReadArray<SqlFunctionArgument>()!;
						var argumentsNullability        = ReadBoolArray()!;
						var isAggregate                 = ReadBool();
						var canBeAffectedByOrderBy      = ReadBool();
						var canBeNull                   = ReadNullableBool();
						var canBeNullInAggregationQuery = ReadBool();
						var withinGroup                 = ReadArray<SqlWindowOrderItem>()!;
						var filter                      = Read<SqlSearchCondition>();
						var orderBy                     = ReadArray<SqlWindowOrderItem>()!;
						var partitionBy                 = ReadArray<ISqlExpression>()!;
						var frame                       = Read<SqlFrameClause>();
						var keepClause                  = Read<SqlKeepClause>();
						var nullTreatment               = ReadEnum<Sql.Nulls>();
						var fromPosition                = ReadEnum<Sql.From>();
						var isWindowFunction            = ReadBool();
						var argumentDomain              = ReadEnum<SqlArgumentDomain>();

						#pragma warning disable LINQ2DB0007 // wire text, checked by RemoteQueryValidator after deserialization
						obj = new SqlExtendedFunction(functionType, name, arguments, argumentsNullability, withinGroup : withinGroup, partitionBy : partitionBy, orderBy : orderBy,
						#pragma warning restore LINQ2DB0007
							frameClause : frame, filter: filter, isAggregate : isAggregate, canBeNull: canBeNull, canBeNullInAggregationQuery: canBeNullInAggregationQuery, canBeAffectedByOrderBy: canBeAffectedByOrderBy,
							keepClause: keepClause, nullTreatment: nullTreatment, fromPosition: fromPosition, isWindowFunction: isWindowFunction,
							argumentDomain: argumentDomain);

						break;
					}

					case QueryElementType.SqlFunctionArgument:
					{
						var expression = Read<ISqlExpression>()!;
						var suffix     = Read<ISqlExpression>();
						var modifier   = ReadEnum<Sql.AggregateModifier>();

						obj = new SqlFunctionArgument(expression, modifier, suffix);

						break;
					}

					case QueryElementType.SqlWindowOrderItem:
					{
						var expression    = Read<ISqlExpression>()!;
						var isDescending  = ReadBool();
						var nullsPosition = ReadEnum<Sql.NullsPosition>();

						obj = new SqlWindowOrderItem(expression, isDescending, nullsPosition);

						break;
					}

					case QueryElementType.SqlFrameClause:
					{
						var start     = Read<SqlFrameBoundary>()!;
						var frameType = ReadEnum<SqlFrameClause.FrameTypeKind>();
						var end       = Read<SqlFrameBoundary>()!;
						var exclusion = ReadEnum<SqlFrameClause.FrameExclusionKind>();

						obj = new SqlFrameClause(frameType, start, end, exclusion);

						break;
					}

					case QueryElementType.SqlFrameBoundary:
					{
						var isPreceding  = ReadBool();
						var boundaryType = ReadEnum<SqlFrameBoundary.FrameBoundaryType>();
						var offset       = Read<ISqlExpression>();

						obj = new SqlFrameBoundary(isPreceding, boundaryType, offset);

						break;
					}

					case QueryElementType.SqlKeepClause:
					{
						var keepType = ReadEnum<SqlKeepClause.KeepType>();
						var orderBy  = ReadArray<SqlWindowOrderItem>()!;

						obj = new SqlKeepClause(keepType, orderBy.ToList());

						break;
					}

					case QueryElementType.SqlObjectNameExpression:
					case QueryElementType.SqlRawStatement:
						throw new InvalidOperationException($"{(QueryElementType)type} is produced during server-side render and is not remote-serializable.");

					default:
						throw new InvalidOperationException($"Parse not implemented for element {(QueryElementType)type}");
				}

				ObjectIndices.Add(idx, obj!);

				if (ReadTargets != null)
					_parsedObjects.Add(new(idx, obj!, targetStart, _readTargets.Count - targetStart, ValueTextLength));

				if (DelayedObjects.Count > 0 && DelayedObjects.TryGetValue(idx, out var actions))
				{
					foreach (var action in actions)
						action(obj!);

					DelayedObjects.Remove(idx);
				}

				return true;
			}
		}

		#endregion

		#region ResultSerializer

		sealed class ResultSerializer : SerializerBase
		{
			public ResultSerializer(MappingSchema serializationMappingSchema)
				: base(serializationMappingSchema)
			{
			}

			public string Serialize(LinqServiceResult result)
			{
				Append(result.FieldCount);
				Append(result.RowCount);
				Append(result.QueryID.ToString());

				Builder.AppendLine();

				foreach (var name in result.FieldNames)
				{
					Append(name);
					Builder.AppendLine();
				}

				foreach (var type in result.FieldTypes)
				{
					Append(LinqToDB.Common.Configuration.LinqService.SerializeAssemblyQualifiedName ? type.AssemblyQualifiedName : type.FullName);
					Builder.AppendLine();
				}

				foreach (var data in result.Data)
				{
					foreach (var str in data)
						Append(str);

					Builder.AppendLine();
				}

				return Builder.ToString();
			}
		}

		#endregion

		#region ResultDeserializer

		sealed class ResultDeserializer : DeserializerBase
		{
			public ResultDeserializer(MappingSchema serializationMappingSchema, MappingSchema contextSchema, DataOptions options)
				: base(serializationMappingSchema, contextSchema, options)
			{
			}

			/// <summary>The types the client's request named; a result type among them is admitted.</summary>
			public IReadOnlyCollection<Type>? RequestTypes { get; init; }

			// the client converts each value of the column to this type, through any public ctor(string) or Parse method when
			// its schema has no conversion: a type the server names is resolved among the loaded assemblies only, and admitted
			// only as a type the client itself maps, named, or opted in to
			Type ResolveResultType(string? name)
			{
				if (name == null || RemoteQueryPolicy.IsTypeNameTooComplex(name, maxLength: 8192, maxNesting: 32, maxBrackets: 64))
					throw Malformed();

				var type = ResolveLoaded(name);

				if (type == null)
				{
					// the host's resolver is the client's own code: what it returns is admitted
					return LinqService.TypeResolver(name)
						?? throw new LinqToDBException($"Remote response names type '{name}', which is not in an assembly the client has loaded. Use LinqService.TypeResolver to resolve it.");
				}

				if (!IsAdmitted(type))
					throw new LinqToDBException($"Remote response names result type '{type}', which the client's mapping schema does not map and its query did not name. Use LinqService.TypeResolver to admit it.");

				return type;
			}

			bool IsAdmitted(Type type)
			{
				if (type == typeof(object) || RequestTypes?.Contains(type) == true)
					return true;

				if (type.IsArray)
					return IsAdmitted(type.GetElementType()!);

				if (Nullable.GetUnderlyingType(type) is { } underlying)
					return IsAdmitted(underlying);

				if (_serializationSchema.IsScalarType(type))
					return true;

				try
				{
					// a conversion from text the schema or the converter table holds, not one built from the type's members
					return _serializationSchema.GetConverter(new DbDataType(typeof(string)), new DbDataType(type), false, ConversionType.Common) != null
						|| LinqToDB.Common.Converter.GetConverter(typeof(string), type) != null;
				}
				catch (ArgumentException)
				{
					// a generic convert provider closed over arguments its constraints refuse
					return false;
				}
			}

			static Type? ResolveLoaded(string name)
			{
				try
				{
					return Type.GetType(name, ResolveLoadedAssembly, ResolveLoadedType, false);
				}
				catch (Exception ex) when (ex is ArgumentException or TypeLoadException or FileLoadException or BadImageFormatException)
				{
					return null;
				}
			}

			static Assembly? ResolveLoadedAssembly(AssemblyName name)
			{
				if (name.Name == null)
					return null;

				// a server on another runtime names its core library
				if (RemoteQueryPolicy.IsCoreLibraryName(name.Name))
					return typeof(object).Assembly;

				foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
					if (string.Equals(assembly.GetName().Name, name.Name, StringComparison.OrdinalIgnoreCase))
						return assembly;

				return null;
			}

			static Type? ResolveLoadedType(Assembly? assembly, string name, bool ignoreCase)
			{
				if (assembly != null)
					return assembly.GetType(name, false, ignoreCase);

				foreach (var candidate in AppDomain.CurrentDomain.GetAssemblies())
				{
					try
					{
						if (candidate.GetType(name, false, ignoreCase) is { } type)
							return type;
					}
					catch (Exception ex) when (ex is FileNotFoundException or FileLoadException or BadImageFormatException)
					{
						// a type of the assembly needs a dependency the client does not have
					}
				}

				return null;
			}

			public LinqServiceResult DeserializeResult(string str)
			{
				Str = str;

				var fieldCount = ReadResponseCount();
				var rowCount   = ReadResponseCount();

				// the server writes every name, type and cell with at least one character: a count the rest of the text
				// cannot hold is refused before anything is allocated by it
				var remaining = Str.Length - Pos;

				if (fieldCount > remaining || rowCount > remaining || (long)fieldCount * rowCount > remaining)
					throw Malformed();

				var result = new LinqServiceResult
				{
					FieldCount   = fieldCount,
					RowCount     = rowCount,
					QueryID      = new Guid(ReadString()!),
					FieldNames   = new string[fieldCount],
					FieldTypes   = new Type  [fieldCount],
					Data         = new List<string?[]>(),
				};

				NextLine();

				for (var i = 0; i < fieldCount;  i++) { result.FieldNames  [i] = ReadString()!;              NextLine(); }

				for (var i = 0; i < fieldCount;  i++) { result.FieldTypes  [i] = ResolveResultType(ReadString()); NextLine(); }

				for (var n = 0; n < result.RowCount; n++)
				{
					var data = new string[fieldCount];

					for (var i = 0; i < fieldCount; i++)
								data[i] = ReadString()!;

					result.Data.Add(data);

					NextLine();
				}

				return result;
			}

			// a non-negative int, without the wrap-around of ReadInt
			int ReadResponseCount()
			{
				Get(' ');

				var value  = 0L;
				var digits = 0;

				for (; Pos < Str.Length && Peek() is >= '0' and <= '9'; Pos++, digits++)
				{
					value = value * 10 + (Peek() - '0');

					if (value > int.MaxValue)
						throw Malformed();
				}

				if (digits == 0)
					throw Malformed();

				return (int)value;
			}

			static LinqToDBException Malformed() => new("Malformed remote response.");
		}

		#endregion

		#region StringArraySerializer

		sealed class StringArraySerializer : SerializerBase
		{
			public StringArraySerializer(MappingSchema serializationMappingSchema)
				: base(serializationMappingSchema)
			{
			}

			public string Serialize(string[] data)
			{
				Append(data.Length);

				foreach (var str in data)
					Append(str);

				Builder.AppendLine();

				return Builder.ToString();
			}
		}

		#endregion

		#region StringArrayDeserializer

		sealed class StringArrayDeserializer : DeserializerBase
		{
			public StringArrayDeserializer(MappingSchema serializationMappingSchema, MappingSchema contextSchema, DataOptions options)
				: base(serializationMappingSchema, contextSchema, options)
			{
			}

			public string[] Deserialize(string str)
			{
				Str = str;

				var data = new string[ReadElementCount()];

				for (var i = 0; i < data.Length; i++)
					data[i] = ReadString()!;

				return data;
			}
		}

		#endregion

		#region Helpers

		interface IArrayHelper
		{
			object ConvertToArray(object list);
		}

		sealed class ArrayHelper<T> : IArrayHelper
		{
			public object ConvertToArray(object list)
			{
				return ((IEnumerable<T>)list).ToArray();
			}
		}

		// client side only: the element types of the client's own collection parameters
		static readonly Dictionary<Type,Func<object,object>> _arrayConverters = new ();

		// the runtime keeps one array type per element type; no helper type or cache of ours is added
		static Type GetArrayType(Type elementType) => elementType.MakeArrayType();

		static object ConvertIEnumerableToArray(object list, Type elementType)
		{
			Func<object,object>? converter;

			lock (_arrayConverters)
			{
				if (!_arrayConverters.TryGetValue(elementType, out converter))
				{
					var helper = ActivatorExt.CreateInstance<IArrayHelper>(typeof(ArrayHelper<>).MakeGenericType(elementType));
					_arrayConverters.Add(elementType, converter = helper.ConvertToArray);
				}
			}

			return converter(list);
		}

		#endregion
	}
}
