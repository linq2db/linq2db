using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB.Expressions;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Mapping;
using LinqToDB.Linq;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq.Builder
{
	/// <summary>
	/// Walks an entity-builder configure-lambda body and populates an
	/// <see cref="EntityBuilderConfig"/>. Dispatch is by method-name string so the parser handles
	/// every variant of <c>I*Builder&lt;T&gt;</c> uniformly.
	/// </summary>
	static class EntityBuilderParser
	{
		/// <summary>
		/// Parse the body of a configure-lambda. Recognises
		/// <c>Set</c> / <c>Ignore</c> / <c>When</c> / <c>DoNothing</c>; throws on any other method
		/// name. Standalone callers ignore the <c>When</c> / <c>DoNothing</c> fields on the result
		/// since the standalone interfaces don't expose those at compile time.
		/// </summary>
		public static EntityBuilderConfig Parse(LambdaExpression configureLambda, ParameterExpression entityParameter)
		{
			var cfg  = new EntityBuilderConfig(entityParameter);
			var expr = configureLambda.Body;

			// Collect calls outermost-first, then process in fluent order (deepest = first call,
			// outermost = last call). This way duplicate Set/Ignore on the same column end up in
			// chain order in the cfg lists, and EntitySetterBuilder.FindOverride's last-match-wins
			// behavior matches user expectation (later .Set call overrides earlier one).
			var chain = new List<MethodCallExpression>();
			while (expr is MethodCallExpression mc)
			{
				chain.Add(mc);
				expr = mc.Object!;
			}

			if (expr is not ParameterExpression)
				throw new LinqToDBException(
					"Entity-builder configure expression chain must start with the builder parameter; got " + expr.GetType().Name);

			for (var i = chain.Count - 1; i >= 0; i--)
			{
				var mc = chain[i];
				switch (mc.Method.Name)
				{
					case nameof(IEntityInsertSpec<,>.Set):
						cfg.Set.Add((Canonicalise(mc.Arguments[0].UnwrapLambda(), entityParameter), mc.Arguments[1].UnwrapLambda()));
						break;
					case nameof(IEntityInsertSpec<,>.Ignore):
						cfg.Ignore.Add(Canonicalise(mc.Arguments[0].UnwrapLambda(), entityParameter));
						break;
					case nameof(IUpsertInsertSpec<>.When):
						cfg.When = mc.Arguments[0].UnwrapLambda();
						break;
					case nameof(IUpsertInsertSpec<>.DoNothing):
						cfg.DoNothing = true;
						break;
					// Standalone-Update-only, declared on the leaf IEntityUpdateSpec<T>. Dispatch here is by name,
					// so adding either name to an Upsert spec later would silently route into these cases.
					case nameof(IEntityUpdateSpec<>.UseConcurrencyField):
						cfg.Concurrency.Add(Canonicalise(mc.Arguments[0].UnwrapLambda(), entityParameter));
						break;
					case nameof(IEntityUpdateSpec<>.Fetch):
						cfg.Fetch.Add(Canonicalise(mc.Arguments[0].UnwrapLambda(), entityParameter));
						break;
					default:
						throw new LinqToDBException(
							$"Unexpected method '{mc.Method.Name}' inside entity-builder configure expression.");
				}
			}

			// Other chains keep matching Set and Ignore selectors as written: Insert and Upsert share that behavior.
			if (cfg.Concurrency.Count > 0 || cfg.Fetch.Count > 0)
				UseEntityMembers(cfg);

			return cfg;
		}

		/// <summary>
		/// Rewrite a field-selector lambda <c>x =&gt; x.Col</c> so its body references the shared
		/// <paramref name="entityParameter"/>. Two field selectors that referred to different source
		/// parameters now produce structurally-equal expressions, so
		/// <see cref="ExpressionEqualityComparer"/> can match them.
		/// </summary>
		public static Expression Canonicalise(LambdaExpression fieldLambda, ParameterExpression entityParameter)
			=> fieldLambda.GetBody(entityParameter);

		static void UseEntityMembers(EntityBuilderConfig cfg)
		{
			for (var i = 0; i < cfg.Set.Count; i++)
			{
				cfg.Set[i] = (ToEntityMember(cfg.Set[i].Field, cfg.EntityParameter), cfg.Set[i].Value);
			}

			foreach (var selectors in new[] { cfg.Ignore, cfg.Concurrency, cfg.Fetch })
			{
				for (var i = 0; i < selectors.Count; i++)
				{
					selectors[i] = ToEntityMember(selectors[i], cfg.EntityParameter);
				}
			}
		}

		// The compiler names an overridden property by its base declaration, and by the interface when the lambda is
		// written in a generic method constrained to that interface.
		static Expression ToEntityMember(Expression selector, ParameterExpression entityParameter)
		{
			if (selector is not MemberExpression { Expression: { } owner, Member: { DeclaringType: { } declaringType } member } || owner.UnwrapConvert() != entityParameter)
				return selector;

			var entityType = entityParameter.Type;

			// A selector may cast to a type the entity is not. Left as written, it matches no column.
			if (declaringType.IsInterface && !entityType.IsInterface)
			{
				return entityType.GetInterfaces().Contains(declaringType) && entityType.GetImplementation(member) is { } implementation
					? Expression.MakeMemberAccess(entityParameter, implementation)
					: selector;
			}

			return declaringType.IsAssignableFrom(entityType)
				? Expression.MakeMemberAccess(entityParameter, entityType.GetMemberOverride(member))
				: selector;
		}

		/// <summary>
		/// Resolve canonicalised field selectors (see <see cref="Canonicalise"/>) to their columns, matching on
		/// <see cref="ColumnDescriptorExtensions.GetMemberAccessExpression"/> — the same structural rule
		/// <see cref="EntitySetterBuilder.IsIgnored"/> / <see cref="EntitySetterBuilder.FindOverride"/> use, so a
		/// selector that matches an <c>Ignore</c> here matches it there too. Repeated selectors collapse to a single
		/// column. Returns <see langword="null"/>, reporting the offending selector through
		/// <paramref name="unresolved"/>, when a selector doesn't name a mapped column.
		/// </summary>
		public static List<ColumnDescriptor>? ResolveColumns(
			EntityDescriptor          entityDescriptor,
			ParameterExpression       entityParameter,
			IReadOnlyList<Expression> canonicalSelectors,
			out Expression?           unresolved)
		{
			unresolved = null;

			var result = new List<ColumnDescriptor>(canonicalSelectors.Count);

			foreach (var selector in canonicalSelectors)
			{
				ColumnDescriptor? found = null;

				var propertyPath = GetSqlPropertyPath(selector, entityParameter);

				foreach (var cd in entityDescriptor.Columns)
				{
					var matches = propertyPath != null
						? string.Equals(cd.MemberName, propertyPath, StringComparison.Ordinal)
						: ExpressionEqualityComparer.Instance.Equals(cd.GetMemberAccessExpression(entityParameter), selector);

					if (matches)
					{
						found = cd;
						break;
					}
				}

				if (found == null)
				{
					unresolved = selector;
					return null;
				}

				if (!result.Contains(found))
					result.Add(found);
			}

			return result;
		}

		// Sql.Property(x.Address, "Code") names the nested column Address.Code, not a column Code of the entity.
		static string? GetSqlPropertyPath(Expression selector, ParameterExpression entityParameter)
		{
			if (selector is not MethodCallExpression { Method.IsSqlPropertyMethod: true } property)
				return null;

			var path  = property.Arguments[1].EvaluateExpression() as string;
			var owner = property.Arguments[0].UnwrapConvert();

			while (owner is MemberExpression { Expression: { } parent } member)
			{
				path  = member.Member.Name + "." + path;
				owner = parent.UnwrapConvert();
			}

			return owner == entityParameter ? path : null;
		}

		/// <summary>
		/// True when <paramref name="call"/> is the entity-builder 3-arg shape
		/// <c>(ITable&lt;T&gt;, T, Expression&lt;Func&lt;TBuilder, TBuilder&gt;&gt;)</c> where
		/// <c>TBuilder</c>'s open generic is <paramref name="expectedReceiverDef"/>.
		/// </summary>
		public static bool IsEntityBuilderShape(MethodCallExpression call, Type expectedReceiverDef)
		{
			if (call.Arguments.Count != 3)
				return false;

			var configureArg = call.Arguments[2];
			if (!configureArg.Type.IsGenericType || configureArg.Type.GetGenericTypeDefinition() != typeof(Expression<>))
				return false;

			var funcType = configureArg.Type.GetGenericArguments()[0];
			if (!funcType.IsGenericType || funcType.GetGenericTypeDefinition() != typeof(Func<,>))
				return false;

			var receiverType = funcType.GetGenericArguments()[0];
			return receiverType.IsGenericType && receiverType.GetGenericTypeDefinition() == expectedReceiverDef;
		}
	}
}
