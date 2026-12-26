using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB.Analyzers;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace LinqToDB.Analyzers.CodeFixes
{
	/// <summary>
	/// Code fix for <see cref="StringHintAnalyzer"/> (<c>L2DB1005</c>): replaces a string hint call with the typed
	/// helper the diagnostic names, inserting the provider's <c>As*()</c> call where the receiver is not already of
	/// the provider's type, and importing the provider namespace.
	/// </summary>
	/// <remarks>
	/// On a generic receiver every provider that has the hint gets its own action, titled with the provider it
	/// restricts the hint to: the string overload emitted the hint for every provider that writes such hints, the typed
	/// one emits it for one. That rewrite also gives the call the provider's type, so text hints chained after it bind
	/// the provider's own overloads and are restricted too; the title says so. Where the new type could break the code
	/// around the call (see <see cref="PlanRestricting"/>), the <c>var</c> local the call initializes keeps the original
	/// type, or the rewrite is not offered. No rewrite is offered where the typed helper could throw at run time: a
	/// table that may be renamed after it (<see cref="ReachesTableMutation"/>), or a helper expanded for its own provider
	/// only inside an expression tree (<see cref="ExpandsOnItsProviderOnly"/>). The rewrite targets are read from
	/// <see cref="Diagnostic.Properties"/>, as in the other code fixes here.
	/// </remarks>
	[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(StringHintCodeFixProvider))]
	[Shared]
	public sealed class StringHintCodeFixProvider : CodeFixProvider
	{
		const string SystemLinqNamespace = "System.Linq";
		const string AsQueryableName     = "AsQueryable";

		/// <inheritdoc/>
		public override ImmutableArray<string> FixableDiagnosticIds
		{
			get { return [StringHintAnalyzer.DiagnosticId]; }
		}

		/// <inheritdoc/>
		public override FixAllProvider GetFixAllProvider()
		{
			// Fix-All applies the action the user picked (one provider, via its equivalence key) to every occurrence of the
			// same kind: an exact rewrite never pulls in a restricting one, nor the other way round (GetEquivalenceKey).
			// All rewrites of a document are made in one pass, so a chain of hints gets one As*() call and one using.
			return FixAllProvider.Create(FixAllInDocumentAsync);
		}

		/// <inheritdoc/>
		public override async Task RegisterCodeFixesAsync(CodeFixContext context)
		{
			var document = context.Document;
			var root     = await document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);

			if (root is null)
				return;

			var model = await document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);

			if (model is null)
				return;

			var diagnostic = context.Diagnostics[0];

			if (FindInvocation(root, diagnostic, model, context.CancellationToken) is not { } invocation)
				return;

			var fixes = ReadFixes(diagnostic);
			var plan  = Plan.Keep;

			// The restricting rewrites of one call differ in the provider only; they share the plan.
			if (fixes.Count > 0 && fixes[0].GenericOverload)
			{
				if (PlanRestricting(invocation, model, context.CancellationToken) is not { } restricting)
					return;

				plan = restricting;
			}

			var inExpressionTree = IsInExpressionTree(invocation, model, context.CancellationToken);

			foreach (var fix in fixes)
			{
				if (inExpressionTree && ExpandsOnItsProviderOnly(fix, model.Compilation))
					continue;

				var title = fix.GenericOverload
					? string.Format(CultureInfo.InvariantCulture, "Use {0} typed hint {1}() (applies to {0} only, as do text hints chained after it)", fix.Provider, fix.Helper)
					: string.Format(CultureInfo.InvariantCulture, "Use typed hint {0}()", fix.Helper);

				var item = new Item(invocation, fix, plan);

				context.RegisterCodeFix(
					CodeAction.Create(
						title,
						ct => RewriteAsync(document, [item], ct),
						equivalenceKey: GetEquivalenceKey(fix)),
					diagnostic);
			}
		}

		static async Task<Document?> FixAllInDocumentAsync(FixAllContext context, Document document, ImmutableArray<Diagnostic> diagnostics)
		{
			var cancellationToken = context.CancellationToken;
			var root              = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
			var model             = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);

			if (root is null || model is null)
				return document;

			var items = new List<Item>();
			var seen  = new HashSet<InvocationExpressionSyntax>();

			foreach (var diagnostic in diagnostics.OrderBy(d => d.Location.SourceSpan.Start))
			{
				if (FindInvocation(root, diagnostic, model, cancellationToken) is not { } invocation || !seen.Add(invocation))
					continue;

				var fix = ReadFixes(diagnostic).Find(f => string.Equals(GetEquivalenceKey(f), context.CodeActionEquivalenceKey, StringComparison.Ordinal));

				if (fix is null
					|| (ExpandsOnItsProviderOnly(fix, model.Compilation) && IsInExpressionTree(invocation, model, cancellationToken)))
					continue;

				var plan = fix.GenericOverload ? PlanRestricting(invocation, model, cancellationToken) : Plan.Keep;

				if (plan is not null)
					items.Add(new Item(invocation, fix, plan));
			}

			return items.Count == 0 ? document : await RewriteAsync(document, items, cancellationToken).ConfigureAwait(false);
		}

		// An exact rewrite (a provider's own string overload) and a restricting one (a generic overload, whose rewrite stops
		// the hint on every other provider) get different keys, so Fix-All started from an exact rewrite, whose title names
		// no restriction, never restricts a generic call, and a restricting Fix-All stays among generic calls.
		static string GetEquivalenceKey(Fix fix)
		{
			var key = StringHintAnalyzer.DiagnosticId + "|" + fix.Provider;

			return fix.GenericOverload ? key + "|restricted" : key;
		}

		sealed class Fix
		{
			public Fix(string provider, string ns, string asMethod, bool asQueryable, string helper, bool genericOverload)
			{
				Provider        = provider;
				Namespace       = ns;
				AsMethod        = asMethod;
				AsQueryable     = asQueryable;
				Helper          = helper;
				GenericOverload = genericOverload;
			}

			public string Provider        { get; }
			public string Namespace       { get; }
			public string AsMethod        { get; }
			public bool   AsQueryable     { get; }
			public string Helper          { get; }
			public bool   GenericOverload { get; }
		}

		// What a restricting rewrite changes besides the call: the `var` local whose type is written out, if any.
		sealed class Plan
		{
			public static readonly Plan Keep = new(null, null);

			public Plan(TypeSyntax? varType, TypeSyntax? explicitType)
			{
				VarType      = varType;
				ExplicitType = explicitType;
			}

			public TypeSyntax? VarType      { get; }
			public TypeSyntax? ExplicitType { get; }
		}

		sealed class Item
		{
			public Item(InvocationExpressionSyntax invocation, Fix fix, Plan plan)
			{
				Invocation = invocation;
				Fix        = fix;
				Plan       = plan;
			}

			public InvocationExpressionSyntax Invocation { get; }
			public Fix                        Fix        { get; }
			public Plan                       Plan       { get; }
		}

		static List<Fix> ReadFixes(Diagnostic diagnostic)
		{
			var fixes      = new List<Fix>();
			var properties = diagnostic.Properties;

			if (!properties.TryGetValue(StringHintAnalyzer.FixCountKey, out var countText)
				|| !int.TryParse(countText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count))
				return fixes;

			properties.TryGetValue(StringHintAnalyzer.GenericOverloadKey, out var genericText);

			var generic = string.Equals(genericText, "true", StringComparison.Ordinal);

			for (var i = 0; i < count; i++)
			{
				var prefix = "Fix" + i.ToString(CultureInfo.InvariantCulture);

				if (!properties.TryGetValue(prefix + StringHintAnalyzer.FixProviderKey,    out var provider)    || provider    is null
					|| !properties.TryGetValue(prefix + StringHintAnalyzer.FixNamespaceKey,   out var ns)          || ns          is null
					|| !properties.TryGetValue(prefix + StringHintAnalyzer.FixAsMethodKey,    out var asMethod)    || asMethod    is null
					|| !properties.TryGetValue(prefix + StringHintAnalyzer.FixAsQueryableKey, out var asQueryable) || asQueryable is null
					|| !properties.TryGetValue(prefix + StringHintAnalyzer.FixHelperKey,      out var helper)      || helper      is null)
					continue;

				fixes.Add(new Fix(provider, ns, asMethod, string.Equals(asQueryable, "true", StringComparison.Ordinal), helper, generic));
			}

			return fixes;
		}

		// The diagnostic spans the hint call's name and argument list; the invocation ends where the diagnostic does. None
		// when a preprocessor directive is in the code the rewrite drops, as that drops the code of the configurations not
		// compiled now too (#if A "NOLOCK" #else "READPAST" #endif): the argument list, and in the static form also the
		// qualifier in front of the name (LinqExtensions.#if A TableHint(…) #else …), but not the trivia in front of it.
		static InvocationExpressionSyntax? FindInvocation(SyntaxNode root, Diagnostic diagnostic, SemanticModel model, CancellationToken cancellationToken)
		{
			var span = diagnostic.Location.SourceSpan;
			var node = root.FindNode(span, getInnermostNodeForTie: true);

			foreach (var invocation in node.AncestorsAndSelf().OfType<InvocationExpressionSyntax>())
			{
				if (invocation.Span.End != span.End)
					continue;

				if (invocation.ArgumentList.ContainsDirectives)
					return null;

				// Extension form (receiver.TableHint("…"), receiver?.TableHint("…")) or static form
				// (LinqExtensions.TableHint(receiver, "…")).
				if (invocation.Expression is not (MemberAccessExpressionSyntax or MemberBindingExpressionSyntax or IdentifierNameSyntax or GenericNameSyntax))
					continue;

				var expression = invocation.Expression;

				if (expression.ContainsDirectives
					&& model.GetSymbolInfo(invocation, cancellationToken).Symbol is IMethodSymbol { ReducedFrom: null }
					&& expression.DescendantTrivia().Any(t => t.IsDirective && t.SpanStart >= expression.SpanStart))
					return null;

				return invocation;
			}

			return null;
		}

		// Rewrites every item of one document in one pass. A restricting rewrite whose receiver is another item's call for
		// the same provider leaves out the As*() call: that receiver has the provider's type once rewritten.
		static async Task<Document> RewriteAsync(Document document, IReadOnlyList<Item> items, CancellationToken cancellationToken)
		{
			var root  = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
			var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);

			if (root is null || model is null)
				return document;

			var byInvocation = new Dictionary<SyntaxNode, Item>();

			foreach (var item in items)
				byInvocation[item.Invocation] = item;

			var retypes = new Dictionary<SyntaxNode, TypeSyntax>();

			foreach (var item in items)
				if (item.Plan.VarType is { } varType && item.Plan.ExplicitType is { } explicitType)
					retypes[varType] = explicitType;

			// The usings to add, each with the namespace declaration whose usings it joins (null: the compilation unit's),
			// decided on the original tree. Where the file keeps its ordinary usings inside namespaces (at the top at most
			// global ones), a new one joins those of the nearest namespace around the call that has some, as StyleCop
			// (SA1200) and csharp_using_directive_placement = inside_namespace (IDE0065) want them. Not where the name's
			// first segment means something else there (a namespace or type App.LinqToDB hides the global LinqToDB inside
			// namespace App): then it goes to the top of the file, where it means the global one.
			var hasOrdinaryUsings = root is CompilationUnitSyntax { Usings: var unitUsings } && unitUsings.Any(u => u.GlobalKeyword == default);
			var planned           = new List<(string Namespace, BaseNamespaceDeclarationSyntax? Declaration)>();

			foreach (var item in items)
			{
				var position = item.Invocation.SpanStart;

				foreach (var ns in item.Fix.AsQueryable ? new[] { item.Fix.Namespace, SystemLinqNamespace } : new[] { item.Fix.Namespace })
				{
					if (IsImported(model, position, ns))
						continue;

					BaseNamespaceDeclarationSyntax? declaration = null;
					var firstSegment = model.LookupNamespacesAndTypes(position, name: GetGroup(ns));

					if (!hasOrdinaryUsings && firstSegment.Length == 1 && firstSegment[0] is INamespaceSymbol { ContainingNamespace.IsGlobalNamespace: true })
						declaration = item.Invocation.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().FirstOrDefault(n => n.Usings.Count > 0);

					planned.Add((ns, declaration));
				}
			}

			// Outer scopes first: a using added there (one Fix-All adds several) covers the namespaces inside it, which then
			// get none.
			var usings = new List<(string Namespace, BaseNamespaceDeclarationSyntax? Declaration)>();

			foreach (var candidate in planned.OrderBy(p => p.Declaration?.Ancestors().Count() ?? -1))
			{
				if (usings.Exists(u => string.Equals(u.Namespace, candidate.Namespace, StringComparison.Ordinal)
					&& (u.Declaration is null || candidate.Declaration?.AncestorsAndSelf().Contains(u.Declaration) == true)))
					continue;

				usings.Add(candidate);
			}

			// The declarations are found again in the rewritten tree by their annotations.
			var namespaces = new Dictionary<SyntaxNode, SyntaxAnnotation>();

			foreach (var (_, declaration) in usings)
				if (declaration is not null && !namespaces.ContainsKey(declaration))
					namespaces.Add(declaration, new SyntaxAnnotation());

			var newRoot = root.ReplaceNodes(
				byInvocation.Keys.Concat(retypes.Keys).Concat(namespaces.Keys),
				(original, rewritten) =>
				{
					if (namespaces.TryGetValue(original, out var annotation))
						return rewritten.WithAdditionalAnnotations(annotation);

					if (retypes.TryGetValue(original, out var explicitType))
						return explicitType.WithTriviaFrom(original);

					var item        = byInvocation[original];
					var omitAs      = OmitsAsCall(item, byInvocation);
					var replacement = BuildReplacement(item.Invocation, (InvocationExpressionSyntax)rewritten, model, item.Fix, omitAs, cancellationToken);

					return replacement is null ? rewritten : replacement.WithTriviaFrom(rewritten);
				});

			if (newRoot is CompilationUnitSyntax unit)
			{
				foreach (var (ns, declaration) in usings)
				{
					if (declaration is null)
					{
						unit = (CompilationUnitSyntax)AddUsing(unit, ns);
						continue;
					}

					var annotated = unit.GetAnnotatedNodes(namespaces[declaration]).First();

					unit = unit.ReplaceNode(annotated, AddUsing(annotated, ns));
				}

				newRoot = unit;
			}

			return document.WithSyntaxRoot(newRoot);
		}

		// t.TableHint("NOLOCK").TableHint("READPAST") fixed together: the outer call's receiver is the inner call, which
		// becomes t.AsSqlServer().WithNoLock(), so the outer one needs no second AsSqlServer(). Not when the outer call
		// needs AsQueryable() first: the inner rewrite then yields the provider's table type, not its query type.
		static bool OmitsAsCall(Item item, Dictionary<SyntaxNode, Item> byInvocation)
		{
			if (!item.Fix.GenericOverload || item.Fix.AsQueryable || item.Fix.AsMethod.Length == 0
				|| item.Invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
				return false;

			var receiver = memberAccess.Expression;

			while (receiver is ParenthesizedExpressionSyntax parenthesized)
				receiver = parenthesized.Expression;

			return receiver is InvocationExpressionSyntax inner
				&& byInvocation.TryGetValue(inner, out var innerItem)
				&& string.Equals(innerItem.Fix.Provider, item.Fix.Provider, StringComparison.Ordinal);
		}

		// A generic overload returns ITable<T> / IQueryable<T>, the typed helper the provider's own type, and so does every
		// hint chained after it. The new type converts to the old one, so for the compiler it only matters where the
		// expression's own type is captured (CapturesType). If the chain initializes a `var` local whose later use needs
		// the original type, the local keeps it, written out (null when it cannot be written: an anonymous element type).
		// If the chain itself sits in such a position, the rewrite is not offered (null). At run time the new object also
		// lacks what the table helpers that rename the table need (ReachesTableMutation): there the rewrite is not offered
		// either. The check reads the code and the symbols it binds to; it does not compile the rewritten code.
		static Plan? PlanRestricting(InvocationExpressionSyntax invocation, SemanticModel model, CancellationToken cancellationToken)
		{
			var top = GetChainTop(invocation, model, cancellationToken);

			if (IsTable(model.GetTypeInfo(invocation, cancellationToken).Type) && ReachesTableMutation(invocation, model, cancellationToken))
				return null;

			if (GetVarDeclaration(top) is not { } declaration)
				return CapturesType(top, model, cancellationToken) ? null : Plan.Keep;

			var (declarator, type) = declaration;

			if (model.GetDeclaredSymbol(declarator, cancellationToken) is not ILocalSymbol local)
				return null;

			if (!UseNeedsOriginalType(local, declarator, model, cancellationToken))
				return Plan.Keep;

			// The local's own type, not the initializer's. Where annotations are on, a `var` local of a reference type is
			// nullable (also with warnings off, where the symbol does not say so), and a later null assignment needs the `?`.
			// Where they are off, a `?` is a warning (CS8632), so none is written, also not in type arguments
			// (`IQueryable<string?>` read from code with annotations on).
			var original = local.Type;

			if (original.TypeKind == TypeKind.Error || ContainsAnonymousType(original))
				return null;

			var format = SymbolDisplayFormat.MinimallyQualifiedFormat;

			if (model.GetNullableContext(type.SpanStart).AnnotationsEnabled())
			{
				if (original.IsReferenceType)
					original = original.WithNullableAnnotation(NullableAnnotation.Annotated);
			}
			else
			{
				format = format.RemoveMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
			}

			return new Plan(type, SyntaxFactory.ParseTypeName(original.ToMinimalDisplayString(model, type.SpanStart, format)));
		}

		static bool IsTable(ITypeSymbol? type)
		{
			return type is INamedTypeSymbol { OriginalDefinition: { MetadataName: "ITable`1", ContainingNamespace: { Name: "LinqToDB", ContainingNamespace.IsGlobalNamespace: true } } };
		}

		// These table helpers cast the table to ITableMutable<T>, which Table<T> implements and the provider's table type
		// (AsSqlServer() and the like) does not, so after a restricting rewrite of a table hint in front of them they throw
		// InvalidCastException at run time (linq2db#5815). The package also works with linq2db versions that have the gap.
		static readonly string[] TableMutators = ["TableID", "TableName", "SchemaName", "DatabaseName", "ServerName", "TableOptions", "IsTemporary"];

		// Whether the hinted table can reach code that renames it. The rewrite is offered only when every use of the value
		// is one this check knows to be safe: any other use counts as a rename, so a shape it does not know holds the
		// rewrite back rather than break the program. The value is followed on the operation tree, where parentheses, `!`,
		// the static call form and query clauses are already calls and conversions. Each use, in this order:
		// - an implicit conversion, `?.` and a query expression around its last call pass the value on; an explicit
		//   conversion that is not an implicit one written out (a cast to ITableMutable<T>, a cast back from IQueryable<T>)
		//   and a pattern count as a rename;
		// - a local or a by-value parameter it is stored in is followed to each of its reads (FollowVariable);
		// - an argument of linq2db or of a System.Linq query operator goes on as the call's result wherever that can be the
		//   same object (another hint, AsSqlServer(), Enumerable's Where(), Concat() with an empty side), and ends where it
		//   cannot (ToList(), Count(), First(), a Queryable operator but AsQueryable() on it); see HandsBack;
		// - a method of an interface, of object or of linq2db called on it goes on as the call's result where that can be
		//   the same object, and ends where it cannot (ToString()); a linq2db property of a value type or string read on it
		//   ends;
		// - it ends where it is discarded (a call that is a statement of its own, `_ = ...`) or enumerated.
		// Every other use counts as a rename, under any type: an object or IQueryable<T> can be cast back to a table, so
		// a value that goes on into an array, a tuple, `?:`, a return, a lambda or code outside linq2db holds the rewrite
		// back. linq2db itself never casts a query it is given back to a table.
		static bool ReachesTableMutation(InvocationExpressionSyntax hint, SemanticModel model, CancellationToken cancellationToken)
		{
			if (model.GetOperation(hint, cancellationToken) is not { } start)
				return true;

			var linqToDB  = model.Compilation.GetTypeByMetadataName("LinqToDB.ITable`1")?.ContainingAssembly;
			var operators = new[] { model.Compilation.GetTypeByMetadataName("System.Linq.Enumerable"), model.Compilation.GetTypeByMetadataName("System.Linq.Queryable") };
			var pending   = new Stack<IOperation>();
			var seen      = new HashSet<IOperation>();
			var variables = new HashSet<ISymbol>(SymbolEqualityComparer.Default);

			pending.Push(start);

			while (pending.Count > 0)
			{
				var value = pending.Pop();

				if (!seen.Add(value))
					continue;

				switch (value.Parent)
				{
					case IConversionOperation conversion:
						if (!conversion.Conversion.IsImplicit)
							return true;

						pending.Push(conversion);
						continue;
					case IConditionalAccessOperation access when access.Operation == value:
						// The part after `?.` reads the value through a placeholder that belongs to this access.
						foreach (var instance in access.WhenNotNull.DescendantsAndSelf().OfType<IConditionalAccessInstanceOperation>())
						{
							if (GetConditionalAccess(instance) == access)
								pending.Push(instance);
						}

						continue;
					case IConditionalAccessOperation access:
						pending.Push(access);
						continue;
					case ITranslatedQueryOperation query:
						// A query expression's value is its last clause's call, which this is.
						pending.Push(query);
						continue;
					case IIsPatternOperation or ISwitchExpressionOperation or ISwitchOperation:
						return true;
					case IVariableInitializerOperation { Parent: IVariableDeclaratorOperation declarator }:
						if (!FollowVariable(declarator.Symbol))
							return true;

						continue;
					case ISimpleAssignmentOperation { IsRef: false, Target: IDiscardOperation } discard when discard.Value == value:
						// `_ = ...` stores nothing; the assignment's own value goes on.
						pending.Push(discard);
						continue;
					case ISimpleAssignmentOperation { IsRef: false } assignment when assignment.Value == value:
						if (!FollowVariable(GetVariable(assignment.Target)))
							return true;

						pending.Push(assignment);
						continue;
				}

				switch (value.Parent)
				{
					case IArgumentOperation { Parameter: { RefKind: RefKind.None } parameter, Parent: IInvocationOperation call }:
						switch (HandsBack(call.TargetMethod, parameter, linqToDB, operators))
						{
							case null:
								return true;
							case true:
								pending.Push(call);
								break;
						}

						break;
					case IInvocationOperation call when call.Instance == value:
						// Only a method of an interface, of object or of linq2db is known. A member of an extension block also
						// gets its receiver as the instance, but it is other code.
						if (call.TargetMethod.ContainingType is { IsExtension: true }
							|| !(call.TargetMethod.ContainingType is { TypeKind: TypeKind.Interface } or { SpecialType: SpecialType.System_Object }
								|| SymbolEqualityComparer.Default.Equals(call.TargetMethod.ContainingAssembly, linqToDB)))
							return true;

						if (MayBeSameObject(call.TargetMethod.ReturnType, linqToDB))
							pending.Push(call);

						break;
					// A linq2db property of a value type or string (ITable<T>.TableName, QuerySql.Sql) is not the table.
					case IPropertyReferenceOperation property when property.Instance == value
						&& property.Property.ContainingType is not { IsExtension: true }
						&& SymbolEqualityComparer.Default.Equals(property.Property.ContainingAssembly, linqToDB)
						&& property.Type is { IsValueType: true } or { SpecialType: SpecialType.System_String }:
						break;
					case IExpressionStatementOperation:
					case IForEachLoopOperation:
						break;
					default:
						return true;
				}
			}

			return false;

			// Queues the reads of a local or a by-value parameter the value is stored in, from the whole member that
			// declares it, in any order, except those that run before the hint (RunsBefore). It cannot be followed (false)
			// when a reference can outlive the store or alias it: a `ref` local, a `ref`, `out` or `in` parameter or
			// argument, a reference taken to it (TakesReference), a primary constructor's parameter (it lives as long as the
			// object, also in other files), or a member declared outside the file being fixed.
			bool FollowVariable(ISymbol? variable)
			{
				if (variable is not (ILocalSymbol { IsRef: false } or IParameterSymbol { RefKind: RefKind.None }))
					return false;

				if (!variables.Add(variable))
					return true;

				var declarations = variable.ContainingSymbol.DeclaringSyntaxReferences;

				if (declarations.IsEmpty)
					return false;

				foreach (var declaration in declarations)
				{
					if (declaration.SyntaxTree != hint.SyntaxTree)
						return false;

					var scope = declaration.GetSyntax(cancellationToken);

					if (scope is TypeDeclarationSyntax)
						return false;

					foreach (var identifier in scope.DescendantNodes().OfType<IdentifierNameSyntax>())
					{
						if (!string.Equals(identifier.Identifier.ValueText, variable.Name, StringComparison.Ordinal)
							|| model.GetOperation(identifier, cancellationToken) is not { } read
							|| !SymbolEqualityComparer.Default.Equals(GetVariable(read), variable))
							continue;

						if (TakesReference(identifier) || read.Parent is IArgumentOperation { Parameter.RefKind: not RefKind.None })
							return false;

						// A write stores another value; a read that runs before the hint cannot see this one.
						if ((read.Parent is ISimpleAssignmentOperation { IsRef: false } assignment && assignment.Target == read) || RunsBefore(identifier, hint))
							continue;

						pending.Push(read);
					}
				}

				return true;
			}
		}

		static ISymbol? GetVariable(IOperation operation)
		{
			return operation switch
			{
				ILocalReferenceOperation local         => local.Local,
				IParameterReferenceOperation parameter => parameter.Parameter,
				_                                      => null,
			};
		}

		// The `?.` access a placeholder belongs to: the nearest one whose part after `?.` holds it.
		static IConditionalAccessOperation? GetConditionalAccess(IConditionalAccessInstanceOperation instance)
		{
			IOperation child = instance;

			for (var parent = instance.Parent; parent is not null; child = parent, parent = parent.Parent)
			{
				if (parent is IConditionalAccessOperation access && access.WhenNotNull == child)
					return access;
			}

			return null;
		}

		// Whether a call's result can be the object passed to it, or the one it is called on: any type but a value type, an
		// array or a class from outside linq2db other than object (string, List<T>).
		static bool MayBeSameObject(ITypeSymbol type, IAssemblySymbol? linqToDB)
		{
			if (type.IsValueType || type.TypeKind == TypeKind.Array)
				return false;

			return type.TypeKind != TypeKind.Class || type.SpecialType == SpecialType.System_Object || SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, linqToDB);
		}

		// What a call does with a value passed to it (null: it may keep it or rename it; true: it may return it; false: it
		// only reads it). A method of linq2db, or a System.Linq query operator that gets the value as a sequence, may
		// return the object it gets wherever its result type allows that (MayBeSameObject): AsQueryable(), Sql.AsNotNull()
		// and Enumerable.Concat() with an empty side do, and which operators take such a shortcut is up to the runtime.
		// An operator that takes an element (Append(), Contains()) may keep it, and so may any other code. The operators
		// are recognized as the compilation's own System.Linq.Enumerable and Queryable, not by name.
		static bool? HandsBack(IMethodSymbol method, IParameterSymbol parameter, IAssemblySymbol? linqToDB, INamedTypeSymbol?[] operators)
		{
			var definition = method.ReducedFrom ?? method;

			if (linqToDB is not null && SymbolEqualityComparer.Default.Equals(definition.ContainingAssembly, linqToDB))
			{
				if (RenamesTable(definition))
					return null;

				return MayBeSameObject(method.ReturnType, linqToDB);
			}

			if (operators.Contains(definition.ContainingType.OriginalDefinition, SymbolEqualityComparer.Default)
				&& parameter.OriginalDefinition.Type is not (ITypeParameterSymbol or { SpecialType: SpecialType.System_Object }))
			{
				// A Queryable operator builds its result through the provider of its first sequence: CreateQuery() makes a new
				// query and Execute() runs it. For a value made from a linq2db table that provider is linq2db's (or the
				// runtime's EnumerableQuery), and neither returns a table. A later sequence (Concat()'s second, Join()'s
				// inner) reaches that provider only as its Expression: for a value made from a linq2db table that is a call
				// tree over the receiver's expression, which never holds the value itself. Only AsQueryable() returns the
				// sequence.
				if (SymbolEqualityComparer.Default.Equals(definition.ContainingType.OriginalDefinition, operators[1])
					&& !string.Equals(definition.Name, AsQueryableName, StringComparison.Ordinal))
					return false;

				// An operator that returns an element (First(), also in a generic method) returns no sequence it gets.
				if (definition.OriginalDefinition.ReturnType is ITypeParameterSymbol)
					return false;

				return MayBeSameObject(method.ReturnType, linqToDB);
			}

			return null;
		}

		// The rename helpers, and the obsolete Merge overloads that apply a table name, schema and the like they are given.
		// No other public method of linq2db casts a table to ITableMutable<T>.
		static bool RenamesTable(IMethodSymbol method)
		{
			var definition = method.ReducedFrom ?? method;

			return definition.ContainingType.Name switch
			{
				"LinqExtensions" or "TableExtensions" => TableMutators.Contains(definition.Name, StringComparer.Ordinal),
				"LegacyMergeExtensions"               => true,
				_                                     => false,
			};
		}

		// Whether a read ends before the hint call returns, in the one run of the member that holds both, so that it cannot
		// see the hinted value nor anything made from it: neither is in a lambda, a local function or a query (code that runs
		// at other times), no loop holds both, the hint is in no `when` clause or exception filter, and the member has no
		// `goto`. Elsewhere C# runs a member's code in source order: operands, arguments (also named ones) and initializers
		// left to right.
		// `if (name != null) t = t.TableName(name); t = t.TableHint("NOLOCK");` and `t = t.TableName(name).TableHint("NOLOCK");`
		// rename the table before the hint.
		static bool RunsBefore(SyntaxNode read, SyntaxNode hint)
		{
			if (read.Span.End > hint.Span.End || IsDeferred(read) || IsDeferred(hint))
				return false;

			// A `when` clause runs before a `default:` section above it, an exception filter before an inner `finally`
			// above it.
			if (hint.Ancestors().Any(ancestor => ancestor is WhenClauseSyntax or CatchFilterClauseSyntax))
				return false;

			if (hint.Ancestors().Any(ancestor => ancestor is ForStatementSyntax or CommonForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax && ancestor.Span.Contains(read.Span)))
				return false;

			var member = hint.Ancestors().FirstOrDefault(ancestor => ancestor is MemberDeclarationSyntax and not BaseTypeDeclarationSyntax and not BaseNamespaceDeclarationSyntax and not GlobalStatementSyntax)
				?? hint.SyntaxTree.GetRoot();

			return !member.DescendantNodes().OfType<GotoStatementSyntax>().Any();

			static bool IsDeferred(SyntaxNode node)
			{
				return node.Ancestors().Any(ancestor => ancestor is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or QueryExpressionSyntax);
			}
		}

		// The table and tables-in-scope helpers of most providers are expanded through an [ExpressionMethod] registered for
		// their own provider only (linq2db#6761). Called in an expression tree (a compiled query, a subquery), nothing runs
		// the helper on the client, and on another provider the query throws "could not be converted to SQL", where the
		// text overload is translated (and emits its text, or nothing). Rewrites to such a helper, exact or restricting,
		// are not offered there. The referenced linq2db decides, so a version without the gap gets them.
		static bool ExpandsOnItsProviderOnly(Fix fix, Compilation compilation)
		{
			INamespaceSymbol? ns = compilation.GlobalNamespace;

			foreach (var part in fix.Namespace.Split('.'))
				ns = ns?.GetNamespaceMembers().FirstOrDefault(n => string.Equals(n.Name, part, StringComparison.Ordinal));

			if (ns is null)
				return false;

			foreach (var type in ns.GetTypeMembers())
			{
				foreach (var helper in type.GetMembers(fix.Helper).OfType<IMethodSymbol>())
				{
					if (!helper.IsExtensionMethod || helper.Parameters.Length != 1)
						continue;

					foreach (var attribute in helper.GetAttributes())
					{
						if (attribute.AttributeClass is { Name: "ExpressionMethodAttribute", ContainingNamespace: { Name: "LinqToDB", ContainingNamespace.IsGlobalNamespace: true } }
							&& attribute.ConstructorArguments.Length == 2
							&& attribute.ConstructorArguments[0].Value is string { Length: > 0 })
							return true;
					}
				}
			}

			return false;
		}

		// Inside a lambda converted to an expression tree, also one a query expression's clause becomes.
		static bool IsInExpressionTree(SyntaxNode node, SemanticModel model, CancellationToken cancellationToken)
		{
			for (var operation = model.GetOperation(node, cancellationToken); operation is not null; operation = operation.Parent)
			{
				// The lambda's conversion to Expression<TDelegate> is a conversion operation, not a delegate creation.
				if (operation is IAnonymousFunctionOperation { Parent: IConversionOperation { Type: INamedTypeSymbol { Name: "Expression", TypeArguments.Length: 1 } type } }
					&& string.Equals(type.ContainingNamespace?.ToDisplayString(), "System.Linq.Expressions", StringComparison.Ordinal))
					return true;
			}

			return false;
		}

		// The outermost expression whose type follows the call's: through parentheses and the null-forgiving `!`, calls
		// chained on it that return their receiver's type (another hint, `Where` on a query) but not past one that returns
		// another type (`ToList()`), out of `?.` when the chain is the part after it, and through a discard `_ = ...`.
		static ExpressionSyntax GetChainTop(ExpressionSyntax expression, SemanticModel model, CancellationToken cancellationToken)
		{
			var node = expression;

			while (true)
			{
				switch (node.Parent)
				{
					case ParenthesizedExpressionSyntax parenthesized:
						node = parenthesized;
						break;
					case PostfixUnaryExpressionSyntax suppression when suppression.IsKind(SyntaxKind.SuppressNullableWarningExpression):
						node = suppression;
						break;
					case MemberAccessExpressionSyntax memberAccess when memberAccess.Expression == node && memberAccess.Parent is InvocationExpressionSyntax chained && chained.Expression == memberAccess:
						if (!HasSameType(chained, node, model, cancellationToken))
							return node;

						node = chained;
						break;
					case ConditionalAccessExpressionSyntax conditionalAccess when conditionalAccess.WhenNotNull == node || HasSameType(conditionalAccess, node, model, cancellationToken):
						node = conditionalAccess;
						break;
					// `_ = value` has the value's own type.
					case AssignmentExpressionSyntax assignment when assignment.Right == node && model.GetOperation(assignment.Left, cancellationToken) is IDiscardOperation:
						node = assignment;
						break;
					default:
						return node;
				}
			}
		}

		static bool HasSameType(ExpressionSyntax a, ExpressionSyntax b, SemanticModel model, CancellationToken cancellationToken)
		{
			return SymbolEqualityComparer.Default.Equals(model.GetTypeInfo(a, cancellationToken).Type, model.GetTypeInfo(b, cancellationToken).Type);
		}

		static (VariableDeclaratorSyntax declarator, TypeSyntax type)? GetVarDeclaration(ExpressionSyntax expression)
		{
			if (expression.Parent is EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Type.IsVar: true } declaration } declarator })
				return (declarator, declaration.Type);

			return null;
		}

		// Whether the expression's own type is captured where it stands, so the provider's type would end up in another
		// type or variable instead of converting to the one expected there: a branch of `?:` or `??`, a switch expression
		// arm, an element of `new[]`, a tuple or an anonymous object, a value matched by `is var x` / `is { } x`, a query's
		// `select` or `let`, the result of a lambda whose return type is inferred (also through an async lambda's Task<T>),
		// an argument or `?.` / extension receiver bound to a parameter typed as a bare type parameter of a generic method
		// (`Wrap<T>(this T value)`) or of an extension block (`extension<T>(T value)`). A parameter of a type built on the
		// type parameter (`IEnumerable<TInner>` of `Join`) infers the element type, which the provider's type keeps.
		static bool CapturesType(ExpressionSyntax expression, SemanticModel model, CancellationToken cancellationToken)
		{
			return expression.Parent switch
			{
				ConditionalExpressionSyntax conditional => conditional.Condition != expression,
				BinaryExpressionSyntax binary           => binary.IsKind(SyntaxKind.CoalesceExpression),
				SwitchExpressionArmSyntax arm           => arm.Expression == expression,

				InitializerExpressionSyntax { Parent: ImplicitArrayCreationExpressionSyntax } => true,
				AnonymousObjectMemberDeclaratorSyntax                                         => true,
				ArgumentSyntax { Parent: TupleExpressionSyntax }                              => true,

				IsPatternExpressionSyntax isPattern     => isPattern.Expression == expression && DesignatesValue(isPattern.Pattern),

				// Query syntax: `select` and `let` are the result of Select's lambda, whose TResult is inferred.
				SelectClauseSyntax or LetClauseSyntax => true,
				SwitchStatementSyntax switchStatement   => switchStatement.Sections.SelectMany(s => s.Labels).OfType<CasePatternSwitchLabelSyntax>().Any(l => DesignatesValue(l.Pattern)),
				SwitchExpressionSyntax switchExpression => switchExpression.GoverningExpression == expression && switchExpression.Arms.Any(a => DesignatesValue(a.Pattern)),

				AnonymousFunctionExpressionSyntax function => function.ExpressionBody == expression && InfersResultType(function, model, cancellationToken),
				ReturnStatementSyntax or YieldStatementSyntax =>
					expression.Parent.FirstAncestorOrSelf<SyntaxNode>(n => n is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or BaseMethodDeclarationSyntax or AccessorDeclarationSyntax) is AnonymousFunctionExpressionSyntax lambda
					&& InfersResultType(lambda, model, cancellationToken),

				ArgumentSyntax argument => BindsToBareTypeParameter(argument, model, cancellationToken),

				// A member read on it whose type is another one (GetChainTop stopped here): an extension method, or a method
				// or property of an extension block, whose receiver is a bare type parameter infers it from the provider's type.
				MemberAccessExpressionSyntax memberAccess when memberAccess.Expression == expression =>
					model.GetSymbolInfo(memberAccess, cancellationToken).Symbol switch
					{
						IMethodSymbol { ReducedFrom: { } definition }                          => IsMethodTypeParameter(definition.Parameters[0].Type),
						{ ContainingType.OriginalDefinition: { IsExtension: true } extension } => extension.ExtensionParameter?.Type is ITypeParameterSymbol,
						_                                                                      => false,
					},

				// t.TableHint("…")?.Call() returning another type: the call is not looked into, so it counts.
				ConditionalAccessExpressionSyntax conditionalAccess => conditionalAccess.Expression == expression,

				_ => false,
			};
		}

		// `var x` or `{ } x` (a designation of the whole value with its own type), also inside `and` / `or` / `not` / parentheses.
		static bool DesignatesValue(PatternSyntax pattern)
		{
			return pattern switch
			{
				VarPatternSyntax                         => true,
				DeclarationPatternSyntax declaration     => declaration.Type.IsVar,
				ParenthesizedPatternSyntax parenthesized => DesignatesValue(parenthesized.Pattern),
				BinaryPatternSyntax binary               => DesignatesValue(binary.Left) || DesignatesValue(binary.Right),
				UnaryPatternSyntax unary                 => DesignatesValue(unary.Pattern),
				RecursivePatternSyntax recursive         => recursive.Type is null && recursive.Designation is SingleVariableDesignationSyntax,
				_                                        => false,
			};
		}

		// The lambda's return type is inferred: in a `var` local (natural type), or passed to a generic method whose
		// delegate parameter returns a bare type parameter (`Select`'s `TResult`, not `SelectMany`'s `IEnumerable<TCollection>`).
		static bool InfersResultType(AnonymousFunctionExpressionSyntax function, SemanticModel model, CancellationToken cancellationToken)
		{
			SyntaxNode node = function;

			while (node.Parent is ParenthesizedExpressionSyntax)
				node = node.Parent;

			switch (node.Parent)
			{
				case EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax declaration } }:
					return declaration.Type.IsVar;
				case ArgumentSyntax argument:
					if (GetParameter(argument, model, cancellationToken) is not { } parameter)
						return true;

					var type = parameter.OriginalDefinition.Type;

					// Expression<TDelegate>
					if (type is INamedTypeSymbol { Name: "Expression", TypeArguments.Length: 1 } expressionType
						&& string.Equals(expressionType.ContainingNamespace?.ToDisplayString(), "System.Linq.Expressions", StringComparison.Ordinal))
						type = expressionType.TypeArguments[0];

					if (type is not INamedTypeSymbol { DelegateInvokeMethod: { } invoke })
						return false;

					// An async lambda's result is the argument of the delegate's Task<T> / ValueTask<T>.
					var result = invoke.ReturnType;

					if (function.AsyncKeyword != default && result is INamedTypeSymbol { Name: "Task" or "ValueTask", TypeArguments.Length: 1 } task)
						result = task.TypeArguments[0];

					return IsMethodTypeParameter(result);
				default:
					return false;
			}
		}

		// An argument bound to a parameter typed as a bare type parameter of the method (or `params T[]`); also when the
		// call does not bind, since nothing better is known.
		static bool BindsToBareTypeParameter(ArgumentSyntax argument, SemanticModel model, CancellationToken cancellationToken)
		{
			if (argument.Parent is not ArgumentListSyntax { Parent: InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax })
				return false;

			if (GetParameter(argument, model, cancellationToken) is not { } parameter)
				return true;

			var type = parameter.OriginalDefinition.Type;

			if (parameter.IsParams && type is IArrayTypeSymbol array)
				type = array.ElementType;

			return IsMethodTypeParameter(type);
		}

		// An argument in parentheses (Wrap((t.TableHint("NOLOCK")))) binds to no operation of its own: the argument
		// operation's syntax is the value inside them, so the operation is found from there, climbing through its implicit
		// conversion.
		static IParameterSymbol? GetParameter(ArgumentSyntax argument, SemanticModel model, CancellationToken cancellationToken)
		{
			var value = argument.Expression;

			while (value is ParenthesizedExpressionSyntax parenthesized)
				value = parenthesized.Expression;

			var operation = model.GetOperation(argument, cancellationToken) ?? model.GetOperation(value, cancellationToken);

			while (operation is not null and not IArgumentOperation && operation.Parent?.Syntax is { } parent && argument.Span.Contains(parent.Span))
				operation = operation.Parent;

			return operation is IArgumentOperation { Parameter: { } parameter } ? parameter : null;
		}

		static bool IsMethodTypeParameter(ITypeSymbol type)
		{
			return type is ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Method };
		}

		// Whether a use of the local needs its original type: a write to it, a use in a type-inferring position, or one
		// that initializes another `var` local, directly or through a chain on it.
		static bool UseNeedsOriginalType(ILocalSymbol local, VariableDeclaratorSyntax declarator, SemanticModel model, CancellationToken cancellationToken)
		{
			var scope = declarator.FirstAncestorOrSelf<BlockSyntax>() ?? (SyntaxNode)declarator.SyntaxTree.GetRoot(cancellationToken);

			foreach (var identifier in scope.DescendantNodes().OfType<IdentifierNameSyntax>())
			{
				if (!string.Equals(identifier.Identifier.ValueText, local.Name, StringComparison.Ordinal)
					|| !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(identifier, cancellationToken).Symbol, local))
					continue;

				if (IsWriteTarget(identifier))
					return true;

				var top = GetChainTop(identifier, model, cancellationToken);

				if (GetVarDeclaration(top) is not null || CapturesType(top, model, cancellationToken))
					return true;
			}

			return false;
		}

		// An assignment target (simple, compound, `??=`, or an element of a deconstruction), a ref / out / in argument (an
		// `in` argument needs the parameter's own type too), a reference taken to it (typed by the variable's type), or an
		// increment.
		static bool IsWriteTarget(ExpressionSyntax identifier)
		{
			if (TakesReference(identifier))
				return true;

			var node = GetVariableUse(identifier);

			switch (node.Parent)
			{
				case AssignmentExpressionSyntax assignment when assignment.Left == node:
				case PrefixUnaryExpressionSyntax  { RawKind: (int)SyntaxKind.PreIncrementExpression or (int)SyntaxKind.PreDecrementExpression }:
				case PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PostIncrementExpression or (int)SyntaxKind.PostDecrementExpression }:
					return true;
				case ArgumentSyntax argument when !argument.RefKindKeyword.IsKind(SyntaxKind.None):
					return true;
				case ArgumentSyntax { Parent: TupleExpressionSyntax tuple }:
					// (q, x) = ...: climb the nested tuples to the assignment.
					SyntaxNode outer = tuple;

					while (outer.Parent is ArgumentSyntax { Parent: TupleExpressionSyntax parentTuple })
						outer = parentTuple;

					return outer.Parent is AssignmentExpressionSyntax deconstruction && deconstruction.Left == outer;
				default:
					return false;
			}
		}

		// Whether a reference to the variable is taken here, through which another name reads or writes it: `ref t`,
		// `__makeref(t)` or `&t`, also of the variable in parentheses or after `!` (`ref (t)`, `ref t!`).
		static bool TakesReference(ExpressionSyntax identifier)
		{
			var node = GetVariableUse(identifier);

			return node.Parent is RefExpressionSyntax or MakeRefExpressionSyntax or PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.AddressOfExpression };
		}

		// The variable with the parentheses and null-forgiving `!` around it, which leave it the same variable.
		static SyntaxNode GetVariableUse(ExpressionSyntax identifier)
		{
			SyntaxNode node = identifier;

			while (node.Parent is ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression })
				node = node.Parent;

			return node;
		}

		static bool ContainsAnonymousType(ITypeSymbol type)
		{
			if (type.IsAnonymousType)
				return true;

			switch (type)
			{
				case INamedTypeSymbol named:
					foreach (var argument in named.TypeArguments)
						if (ContainsAnonymousType(argument))
							return true;

					return false;
				case IArrayTypeSymbol array:
					return ContainsAnonymousType(array.ElementType);
				default:
					return false;
			}
		}

		// `original` is the call in the document the model belongs to (for binding); `current` is the same call with any
		// rewrites inside it already made (for the syntax the replacement is built from).
		static ExpressionSyntax? BuildReplacement(InvocationExpressionSyntax original, InvocationExpressionSyntax current, SemanticModel model, Fix fix, bool omitAs, CancellationToken cancellationToken)
		{
			var names = new List<string>();

			if (!omitAs)
			{
				if (fix.AsQueryable)
					names.Add(AsQueryableName);

				if (fix.AsMethod.Length > 0)
					names.Add(fix.AsMethod);
			}

			names.Add(fix.Helper);

			var isReducedCall = model.GetSymbolInfo(original, cancellationToken).Symbol is IMethodSymbol { ReducedFrom: not null };

			// receiver<trivia>.TableHint("…") -> receiver<trivia>.AsSqlServer().WithNoLock(), receiver?.TableHint("…") ->
			// receiver?.AsSqlServer().WithNoLock(): the first call reuses the original dot and its trivia, so a chain broken
			// over lines keeps its layout.
			ExpressionSyntax? first = current.Expression switch
			{
				MemberAccessExpressionSyntax  memberAccess  => memberAccess .WithName(Name(names[0]).WithTriviaFrom(memberAccess.Name)),
				MemberBindingExpressionSyntax memberBinding => memberBinding.WithName(Name(names[0]).WithTriviaFrom(memberBinding.Name)),
				_                                           => null,
			};

			if (isReducedCall && first is not null)
			{
				var result = SyntaxFactory.InvocationExpression(first, EmptyArguments());

				for (var i = 1; i < names.Count; i++)
					result = Call(result, names[i]);

				return KeepComments(result, current.ArgumentList, original.ArgumentList, null);
			}

			// The argument operation's syntax is the value inside the parentheses for a receiver in parentheses
			// (TableHint((t), "NOLOCK")), which binds to no node of its own: its argument is the nearest one around it.
			if (!isReducedCall
				&& model.GetOperation(original, cancellationToken) is IInvocationOperation operation
				&& operation.Arguments.FirstOrDefault(a => a.Parameter?.Ordinal == 0)?.Syntax.FirstAncestorOrSelf<ArgumentSyntax>() is { } receiverArgument)
			{
				// Static form: the receiver is the argument bound to the first parameter, which a named argument can
				// put anywhere in the list (TableHint(hint: "NOLOCK", table: t)).
				var index = original.ArgumentList.Arguments.IndexOf(receiverArgument);

				if (index < 0 || index >= current.ArgumentList.Arguments.Count)
					return null;

				var receiver = current.ArgumentList.Arguments[index].Expression;
				var result   = receiver.WithoutTrivia();

				// `t!` needs none either, but `h?.T!` does: `!` does not end a `?.` chain, which would take in the new calls.
				var operand = result is PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } suppression
					? suppression.Operand
					: result;

				if (operand is not (IdentifierNameSyntax or MemberAccessExpressionSyntax or InvocationExpressionSyntax or ElementAccessExpressionSyntax or ThisExpressionSyntax or ParenthesizedExpressionSyntax))
					result = SyntaxFactory.ParenthesizedExpression(result);

				foreach (var name in names)
					result = Call(result, name);

				// The whole call is dropped but for the receiver and the trivia around the call: the comments in the
				// qualifier (LinqExtensions // why .TableHint) move too.
				return KeepComments((InvocationExpressionSyntax)result, current, original.ArgumentList, receiver);
			}

			return null;
		}

		// The hint's argument list is dropped, in the static form also the qualifier in front of the name: their comments
		// move into the new last call's argument list (WithNoLock(/* why */)). The receiver argument of the static form
		// stays in the code, so only the comments around it move; those inside it stay where they are. `dropped` is the
		// dropped code with any rewrites inside it made (for the comments); `original` is the argument list in the document
		// (for the indentation of its lines).
		static InvocationExpressionSyntax KeepComments(InvocationExpressionSyntax result, SyntaxNode dropped, ArgumentListSyntax original, ExpressionSyntax? receiver)
		{
			var trivia      = new List<SyntaxTrivia>();
			var indentation = GetCloseParenIndentation(original);

			foreach (var item in dropped.DescendantTrivia())
			{
				if (!(item.IsKind(SyntaxKind.SingleLineCommentTrivia) || item.IsKind(SyntaxKind.MultiLineCommentTrivia))
					|| !dropped.Span.Contains(item.Span)
					|| (receiver is not null && receiver.Span.Contains(item.Span)))
					continue;

				AddIndentation(trivia, indentation);

				if (trivia.Count > 0 && !trivia[trivia.Count - 1].IsKind(SyntaxKind.EndOfLineTrivia) && !trivia[trivia.Count - 1].IsKind(SyntaxKind.WhitespaceTrivia))
					trivia.Add(SyntaxFactory.Space);

				trivia.Add(item);

				// A single-line comment ends its line: what follows it (another comment, `)`) goes on the next one, indented
				// as GetCloseParenIndentation says.
				if (item.IsKind(SyntaxKind.SingleLineCommentTrivia))
				{
					var endOfLine = dropped.DescendantTrivia().FirstOrDefault(t => t.IsKind(SyntaxKind.EndOfLineTrivia));

					trivia.Add(endOfLine == default ? SyntaxFactory.CarriageReturnLineFeed : endOfLine);
				}
			}

			if (trivia.Count == 0)
				return result;

			AddIndentation(trivia, indentation);

			var closeParen = result.ArgumentList.CloseParenToken;

			return result.ReplaceToken(closeParen, closeParen.WithLeadingTrivia(trivia));
		}

		// Indents the line a moved single-line comment's line break starts.
		static void AddIndentation(List<SyntaxTrivia> trivia, string indentation)
		{
			if (trivia.Count > 0 && trivia[trivia.Count - 1].IsKind(SyntaxKind.EndOfLineTrivia) && indentation.Length > 0)
				trivia.Add(SyntaxFactory.Whitespace(indentation));
		}

		// The indentation of a line that a moved single-line comment starts: that of the line `)` is on when it starts that
		// line, else that of the line the last argument starts on (`"NOLOCK")` below a comment line, or the call's own line
		// for `TableHint("NO" + // why`), else that of the line of `(`.
		static string GetCloseParenIndentation(ArgumentListSyntax arguments)
		{
			var text       = arguments.SyntaxTree.GetText();
			var closeParen = arguments.CloseParenToken;
			var line       = text.Lines.GetLineFromPosition(closeParen.SpanStart);
			var before     = text.ToString(TextSpan.FromBounds(line.Start, closeParen.SpanStart));

			if (before.Trim().Length == 0)
				return before;

			var position = arguments.Arguments.Count > 0 ? arguments.Arguments[arguments.Arguments.Count - 1].SpanStart : arguments.OpenParenToken.SpanStart;
			var start    = text.Lines.GetLineFromPosition(position).Start;
			var length   = 0;

			while (start + length < position && text[start + length] is ' ' or '\t')
				length++;

			return text.ToString(new TextSpan(start, length));
		}

		// The new tokens carry plain (not elastic) empty trivia: elastic trivia would let the formatter that runs after
		// a code action re-indent the user's chain around the rewritten call.
		static InvocationExpressionSyntax Call(ExpressionSyntax receiver, string name)
		{
			return SyntaxFactory.InvocationExpression(
				SyntaxFactory.MemberAccessExpression(
					SyntaxKind.SimpleMemberAccessExpression,
					receiver,
					SyntaxFactory.Token(SyntaxTriviaList.Empty, SyntaxKind.DotToken, SyntaxTriviaList.Empty),
					Name(name)),
				EmptyArguments());
		}

		static IdentifierNameSyntax Name(string name)
		{
			return SyntaxFactory.IdentifierName(SyntaxFactory.Identifier(SyntaxTriviaList.Empty, name, SyntaxTriviaList.Empty));
		}

		static ArgumentListSyntax EmptyArguments()
		{
			return SyntaxFactory.ArgumentList(
				SyntaxFactory.Token(SyntaxTriviaList.Empty, SyntaxKind.OpenParenToken, SyntaxTriviaList.Empty),
				default,
				SyntaxFactory.Token(SyntaxTriviaList.Empty, SyntaxKind.CloseParenToken, SyntaxTriviaList.Empty));
		}

		// Adds the using to the usings of `container`, a compilation unit or a namespace declaration that has some.
		static SyntaxNode AddUsing(SyntaxNode container, string ns)
		{
			// Leaves the original file's line ending on the new directive.
			var endOfLine = container.DescendantTrivia().FirstOrDefault(t => t.IsKind(SyntaxKind.EndOfLineTrivia));

			if (endOfLine == default)
				endOfLine = SyntaxFactory.CarriageReturnLineFeed;

			// Plain (not elastic) trivia, as in Call: the formatter would re-indent the code around an elastic one.
			var directive = SyntaxFactory.UsingDirective(SyntaxFactory.ParseName(ns))
				.WithUsingKeyword(SyntaxFactory.Token(SyntaxTriviaList.Empty, SyntaxKind.UsingKeyword, SyntaxFactory.TriviaList(SyntaxFactory.Space)))
				.WithSemicolonToken(SyntaxFactory.Token(SyntaxTriviaList.Empty, SyntaxKind.SemicolonToken, SyntaxFactory.TriviaList(endOfLine)));

			var usings = GetUsings(container);

			if (usings.Count == 0 && container is CompilationUnitSyntax { Externs.Count: 0 } unit)
			{
				// The first using of the file goes below the file header (comments, #nullable, #define), with a blank line
				// before the code that follows; trivia that belongs to the first declaration (a doc comment) stays on it.
				var firstToken = unit.GetFirstToken(includeZeroWidth: true);
				var trivia     = firstToken.LeadingTrivia;
				var headerEnd  = GetHeaderEnd(trivia);

				directive = directive.WithLeadingTrivia(trivia.Take(headerEnd));
				unit      = unit.ReplaceToken(firstToken, firstToken.WithLeadingTrivia(new[] { endOfLine }.Concat(trivia.Skip(headerEnd))));

				return unit.WithUsings(usings.Add(directive));
			}

			var index = usings.Count;

			// Global usings must precede every other using (CS8915), so the new directive never goes in front of one.
			var firstLocal = 0;

			while (firstLocal < usings.Count && usings[firstLocal].GlobalKeyword != default)
				firstLocal++;

			// Sorted position among the plain usings, when they are sorted; otherwise after the last one.
			if (IsSorted(usings))
			{
				for (var i = firstLocal; i < usings.Count; i++)
				{
					if (usings[i].Alias is null && usings[i].StaticKeyword == default && usings[i].Name is { } name
						&& string.CompareOrdinal(Normalize(GetNamespaceText(name)), Normalize(ns)) > 0)
					{
						index = i;
						break;
					}
				}
			}

			// The neighbour of the new directive: the one in front of it, or the first one when it goes first.
			var indentation  = SyntaxTriviaList.Empty;
			var lastEndsLine = true;

			if (usings.Count > 0)
			{
				var neighbour = usings[index > 0 ? index - 1 : 0];

				// Inside a block namespace the usings are indented: the whitespace that ends the neighbour's leading trivia.
				// In a compilation unit that whitespace is not an indentation level, so the directive gets none.
				if (container is BaseNamespaceDeclarationSyntax)
				{
					var leading = neighbour.GetLeadingTrivia();
					var start   = leading.Count;

					while (start > 0 && leading[start - 1].IsKind(SyntaxKind.WhitespaceTrivia))
						start--;

					indentation = SyntaxFactory.TriviaList(leading.Skip(start));
				}

				// The neighbour on one line with the code (namespace App { using LinqToDB; class C … }): a space, not a line
				// break, after the new directive, which would move the code after it to the start of the next line; and no
				// indentation in front of it when it goes after the neighbour, on its line.
				lastEndsLine = neighbour.GetTrailingTrivia().Any(t => t.IsKind(SyntaxKind.EndOfLineTrivia));

				if (!lastEndsLine)
					directive = directive.WithSemicolonToken(directive.SemicolonToken.WithTrailingTrivia(SyntaxFactory.Space));
			}

			directive = directive.WithLeadingTrivia(index > 0 && !lastEndsLine ? SyntaxTriviaList.Empty : indentation);

			// Take over the leading trivia (blank-line grouping, file header) of the directive it goes in front of, unless it
			// sorts last in the previous group of usings grouped by blank lines (by first namespace segment, or System and
			// the rest): then it stays there, and the next group keeps its leading blank line.
			var group    = GetGroup(ns);
			var takeOver = index < usings.Count
				&& (index == firstLocal
					|| !string.Equals(group, GetGroup(usings[index - 1]), StringComparison.Ordinal)
					|| string.Equals(group, GetGroup(usings[index]), StringComparison.Ordinal));

			// The depth of conditional blocks (#if) before each directive's leading trivia; depth[Count] after the last one.
			var depth = new int[usings.Count + 1];

			for (var i = 0; i < usings.Count; i++)
				depth[i + 1] = depth[i] + GetConditionalDepthChange(usings[i].GetLeadingTrivia());

			// A using inside a conditional block exists in one configuration only. Where the sorted place is inside one, the
			// directive goes after the block's #endif (in front of the next directive, or of the code after the usings),
			// else in front of the block, else below the file header.
			if (depth[takeOver ? index + 1 : index] == 0)
				return InsertUsing(container, index, directive, takeOver, indentation);

			// Not in front of the first directive: its leading trivia holds the file header, which the code below keeps above
			// the new directive.
			if (index > 0 && index < usings.Count && depth[takeOver ? index : index + 1] == 0)
				return InsertUsing(container, index, directive, !takeOver, indentation);

			if (index == usings.Count)
			{
				var next    = usings[usings.Count - 1].GetLastToken().GetNextToken(includeZeroWidth: true);
				var closeAt = GetBlockCloseEnd(next.LeadingTrivia, depth[usings.Count]);

				if (closeAt > 0)
				{
					container = container.ReplaceToken(next, next.WithLeadingTrivia(next.LeadingTrivia.Skip(closeAt)));

					return WithUsings(container, GetUsings(container).Add(directive.WithLeadingTrivia(next.LeadingTrivia.Take(closeAt).Concat(indentation))));
				}
			}

			// Both places below are in front of a conditional block's #if line, so the directive starts and ends its own
			// line, whatever its neighbour on the sorted place does (using LinqToDB; using LinqToDB.Mapping; inside #if).
			var ownLine = directive
				.WithLeadingTrivia(indentation)
				.WithSemicolonToken(directive.SemicolonToken.WithTrailingTrivia(endOfLine));

			for (var i = Math.Min(index, usings.Count) - 1; i >= Math.Max(firstLocal, 1); i--)
				if (depth[i] == 0)
					return InsertUsing(container, i, ownLine, takeOver: false, indentation);

			if (firstLocal == 0)
			{
				var trivia    = usings[0].GetLeadingTrivia();
				var headerEnd = GetHeaderEnd(trivia);

				if (GetConditionalDepthChange(trivia.Take(headerEnd)) == 0)
				{
					usings = usings.Replace(usings[0], usings[0].WithLeadingTrivia(trivia.Skip(headerEnd)));

					return WithUsings(container, usings.Insert(0, ownLine.WithLeadingTrivia(trivia.Take(headerEnd).Concat(indentation))));
				}
			}

			return InsertUsing(container, index, directive, takeOver, indentation);
		}

		static SyntaxNode InsertUsing(SyntaxNode container, int index, UsingDirectiveSyntax directive, bool takeOver, SyntaxTriviaList indentation)
		{
			var usings = GetUsings(container);

			if (takeOver)
			{
				var next = usings[index];

				// The next directive starts a line, indented, only where the new one ends its line; else it stays on that line.
				var endsLine = directive.GetTrailingTrivia().Any(t => t.IsKind(SyntaxKind.EndOfLineTrivia));

				directive = directive.WithLeadingTrivia(next.GetLeadingTrivia());
				usings    = usings.Replace(next, next.WithLeadingTrivia(endsLine ? indentation : SyntaxTriviaList.Empty));
			}

			return WithUsings(container, usings.Insert(index, directive));
		}

		static SyntaxList<UsingDirectiveSyntax> GetUsings(SyntaxNode container)
		{
			return container switch
			{
				CompilationUnitSyntax unit                 => unit.Usings,
				BaseNamespaceDeclarationSyntax declaration => declaration.Usings,
				_                                          => default,
			};
		}

		static SyntaxNode WithUsings(SyntaxNode container, SyntaxList<UsingDirectiveSyntax> usings)
		{
			return container switch
			{
				CompilationUnitSyntax unit                 => unit.WithUsings(usings),
				BaseNamespaceDeclarationSyntax declaration => declaration.WithUsings(usings),
				_                                          => container,
			};
		}

		static int GetConditionalDepthChange(IEnumerable<SyntaxTrivia> trivia)
		{
			var change = 0;

			foreach (var item in trivia)
			{
				if (item.IsKind(SyntaxKind.IfDirectiveTrivia))
					change++;
				else if (item.IsKind(SyntaxKind.EndIfDirectiveTrivia))
					change--;
			}

			return change;
		}

		// The length of the trivia up to the #endif that closes the conditional blocks open at its start (`depth` of
		// them); 0 when they stay open.
		static int GetBlockCloseEnd(SyntaxTriviaList trivia, int depth)
		{
			for (var i = 0; i < trivia.Count; i++)
			{
				if (trivia[i].IsKind(SyntaxKind.IfDirectiveTrivia))
					depth++;
				else if (trivia[i].IsKind(SyntaxKind.EndIfDirectiveTrivia) && --depth == 0)
					return i + 1;
			}

			return 0;
		}

		// The file header is the leading trivia up to its last blank line or preprocessor directive. A conditional block
		// still open at the end of the trivia encloses what follows, so the header ends at the line of its #if: a using
		// inside the block would exist in one configuration only. A block closed within the header stays part of it. A
		// #define or #undef inside the open block must precede every using (CS1032), so then the header ends after it.
		static int GetHeaderEnd(SyntaxTriviaList trivia)
		{
			var end        = 0;
			var lineEmpty  = true;
			var depth      = 0;
			var openAt     = -1;
			var lastDefine = -1;

			for (var i = 0; i < trivia.Count; i++)
			{
				var item = trivia[i];

				if (item.IsKind(SyntaxKind.IfDirectiveTrivia))
				{
					if (depth++ == 0)
					{
						// The #if line starts after the indentation in front of it.
						openAt = i;

						while (openAt > 0 && trivia[openAt - 1].IsKind(SyntaxKind.WhitespaceTrivia))
							openAt--;
					}
				}
				else if (item.IsKind(SyntaxKind.EndIfDirectiveTrivia) && depth > 0)
				{
					depth--;
				}
				else if (item.IsKind(SyntaxKind.DefineDirectiveTrivia) || item.IsKind(SyntaxKind.UndefDirectiveTrivia))
				{
					lastDefine = i;
				}

				if (item.IsDirective)
				{
					// A directive's trivia includes its end of line.
					end       = i + 1;
					lineEmpty = true;
				}
				else if (item.IsKind(SyntaxKind.EndOfLineTrivia))
				{
					if (lineEmpty)
						end = i + 1;

					lineEmpty = true;
				}
				else if (!item.IsKind(SyntaxKind.WhitespaceTrivia))
				{
					lineEmpty = false;
				}
			}

			return depth > 0 && lastDefine < openAt ? openAt : end;
		}

		// The first segment of the namespace a directive names: usings grouped by it, or by System and the rest, have
		// their group boundaries between different first segments.
		static string? GetGroup(UsingDirectiveSyntax directive)
		{
			return directive.Name is { } name ? GetGroup(GetNamespaceText(name)) : null;
		}

		static string GetGroup(string ns)
		{
			var dot = ns.IndexOf('.');

			return dot < 0 ? ns : ns.Substring(0, dot);
		}

		static bool IsSystemNamespace(string name)
		{
			return string.Equals(name, "System", StringComparison.Ordinal) || name.StartsWith("System.", StringComparison.Ordinal);
		}

		// System first, then ordinal: the order the repository and `dotnet format` keep.
		static string Normalize(string name)
		{
			return IsSystemNamespace(name) ? "0" + name : "1" + name;
		}

		static bool IsSorted(SyntaxList<UsingDirectiveSyntax> usings)
		{
			string? previous = null;

			foreach (var directive in usings)
			{
				if (directive.GlobalKeyword != default || directive.Alias is not null || directive.StaticKeyword != default || directive.Name is null)
					continue;

				var current = Normalize(GetNamespaceText(directive.Name));

				if (previous is not null && string.CompareOrdinal(previous, current) > 0)
					return false;

				previous = current;
			}

			return true;
		}

		// Imported if a using directive in scope at the position - in this file, an enclosing namespace, or a global
		// using anywhere in the compilation - names the namespace, with or without a leading `global::`.
		static bool IsImported(SemanticModel model, int position, string ns)
		{
			var token = model.SyntaxTree.GetRoot().FindToken(position);

			foreach (var node in token.Parent?.AncestorsAndSelf() ?? Enumerable.Empty<SyntaxNode>())
			{
				foreach (var directive in GetUsings(node))
					if (directive.Alias is null && directive.StaticKeyword == default && NamesNamespace(directive, ns))
						return true;
			}

			foreach (var tree in model.Compilation.SyntaxTrees)
			{
				if (tree.GetRoot() is not CompilationUnitSyntax unit)
					continue;

				foreach (var directive in unit.Usings)
					if (directive.GlobalKeyword != default && directive.Alias is null && directive.StaticKeyword == default
						&& NamesNamespace(directive, ns))
						return true;
			}

			return false;
		}

		static bool NamesNamespace(UsingDirectiveSyntax directive, string ns)
		{
			return directive.Name is { } name && string.Equals(GetNamespaceText(name), ns, StringComparison.Ordinal);
		}

		// The namespace a using directive names, without the `global::` alias qualifier the SDK writes in front of
		// implicit and <Using> imports (GlobalUsings.g.cs: `global using global::System.Linq;`).
		static string GetNamespaceText(NameSyntax name)
		{
			const string GlobalPrefix = "global::";

			var text = name.ToString();

			return text.StartsWith(GlobalPrefix, StringComparison.Ordinal) ? text.Substring(GlobalPrefix.Length) : text;
		}
	}
}
