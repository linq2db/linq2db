using System;
using System.Linq;
using System.Reflection;

using LinqToDB;
using LinqToDB.Extensions;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Common
{
	[TestFixture]
	public class ServerSideOnlyMarkTests : TestBase
	{
		// The client can calculate a function of the library that is not marked as server-side only, so a function without a body
		// of its own needs the mark.
		[Test]
		public void FunctionWithoutBodyIsMarked()
		{
			const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly;

			var functions = typeof(Sql).Assembly
				.GetExportedTypes()
				.SelectMany(t => t.GetMethods(PublicStatic)
					.Where(m => !m.IsSpecialName && OnlyThrows(m))
					.Concat<MemberInfo>(t.GetProperties(PublicStatic)
						.Where(p => p.GetMethod != null && OnlyThrows(p.GetMethod))))
				.ToList();

			functions.ShouldContain(typeof(Sql).GetProperty(nameof(Sql.CurrentTimestamp))!);

			functions
				.Where(f => !IsMarked(f))
				.Select(f => $"{f.DeclaringType!.Name}.{f}")
				.ShouldBeEmpty();
		}

		// The body ends with `throw new ServerSideOnlyException(...)`: newobj, the token of the constructor, throw.
		static bool OnlyThrows(MethodInfo method)
		{
			var il = method.GetMethodBody()?.GetILAsByteArray();

			return il is { Length: > 5 }
				&& il[il.Length - 1] == 0x7A
				&& il[il.Length - 6] == 0x73
				&& method.Module.ResolveMethod(BitConverter.ToInt32(il, il.Length - 5))!.DeclaringType == typeof(ServerSideOnlyException);
		}

		static bool IsMarked(MemberInfo function)
		{
			// The query has another expression or a table in place of the call.
			if (function.HasAttribute<ServerSideOnlyAttribute>()
				|| function.HasAttribute<ExpressionMethodAttribute>()
				|| function.HasAttribute<Sql.TableFunctionAttribute>())
			{
				return true;
			}

			// Each database can have an attribute of its own.
			var attributes = function.GetAttributes<Sql.ExpressionAttribute>();

			return attributes.Length > 0 && attributes.All(a => a.ServerSideOnly);
		}
	}
}
