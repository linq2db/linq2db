using System;
using System.Linq;
using System.Reflection;

using LinqToDB.Extensions;
using LinqToDB.Internal.Linq;
using LinqToDB.Internal.Mapping;
using LinqToDB.Mapping;

namespace LinqToDB.Metadata
{
	public class AttributeReader : IMetadataReader
	{
		static readonly MappingAttributesCache _cache = new (
			static (_, source) =>
			{
				var res = source.GetAttributes<MappingAttribute>(inherit: false);
				// API returns object[] for old frameworks and typed array for new
				return res.Length == 0 ? [] : res is MappingAttribute[] attrRes ? attrRes : res.Cast<MappingAttribute>().ToArray();
			});

		static AttributeReader()
		{
			Query.CacheCleaners.Enqueue(_cache.Clear);
		}

		public MappingAttribute[] GetAttributes(Type type)
			=> _cache.GetMappingAttributes<MappingAttribute>(type);

		public MappingAttribute[] GetAttributes(Type type, MemberInfo memberInfo)
			=> _cache.GetMappingAttributes<MappingAttribute>(type, memberInfo);

		/// <inheritdoc cref="IMetadataReader.GetDynamicColumns"/>
		public MemberInfo[] GetDynamicColumns(Type type) => [];

		public string GetObjectID() => $".{nameof(AttributeReader)}.";
	}
}
