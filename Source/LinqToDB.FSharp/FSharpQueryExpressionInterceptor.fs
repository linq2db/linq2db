namespace LinqToDB.FSharp

open System
open System.Linq.Expressions

open Microsoft.FSharp.Quotations

open LinqToDB.Common
open LinqToDB.Expressions
open LinqToDB.Interceptors
open LinqToDB.Mapping
open LinqToDB.Reflection
open LinqToDB.Internal.Common
open LinqToDB.Internal.Interceptors
open LinqToDB.Internal.Reflection

/// Stands in for a captured free variable while the quotation is converted back to an expression tree: the
/// call survives the conversion as an ordinary MethodCallExpression carrying the variable's index, which the
/// reduction then replaces with the captured outer value-expression. A marker *call* rather than a placeholder
/// *instance* because no instance can be built for a string / interface / abstract free-variable type.
type private FreeVarMarker =
    static member Get<'T> (index: int) : 'T =
        raise (NotSupportedException(sprintf "F# free variable marker %d was not substituted" index))

/// Signals that the chained-group-join flatten produced a tree still referencing the outer element, i.e. the
/// rewrite is wrong rather than the input unsupported. Excluded from the decline handler on purpose: a decline
/// leaves the un-flattened shape in place, which renders as INNER JOIN LATERAL and drops rows silently.
type private FlattenInvariantException(message: string) =
    inherit InvalidOperationException(message)

/// Rewrites F#-specific expression-tree shapes the core translator does not understand:
///   * reduces the F# quotation machinery a captured-variable lambda compiles to -
///       LeafExpressionConverter.QuotationToLambdaExpression(SubstHelper(quotation, freeVars, capturedValues))
///     (emitted for e.g. `.LeftJoin(fun y -> ... outerVar ...)` / `.Where(fun a -> ... outerVar ...)`) - into
///     the plain `Quote(lambda)` a C# `y => ...` would emit, with the free vars replaced by the captured outer
///     value-expressions. Without this the translator's UnwrapLambda casts the raw MethodCallExpression to
///     LambdaExpression and throws (issue #1813).
///   * flattens the nested bind F# emits for chained `groupJoin ... into g; for x in g.DefaultIfEmpty()` -
///       X.SelectMany(a => a.grp.DefaultIfEmpty().GroupJoin(...).tail, (a, r) => r)
///     into the flat C#-equivalent chain X.SelectMany(a => a.grp.DefaultIfEmpty(), (a, x) => new(a, x)).GroupJoin(...).tail
///     so the leading DefaultIfEmpty becomes a LEFT JOIN instead of being buried in a correlated subquery
///     (rendered as INNER JOIN LATERAL, dropping rows, or untranslatable without LATERAL) - issue #1813.
///   * inlines the unnecessary block F# emits for record construction
///       { var x = expr1; new type(x, expr2) }  ->  new type(expr1, expr2)
///   * turns an F# record-copy update (`q.Update(p, fun r -> { r with Field = v })`) into the explicit
///     partial-update form `q.Where(p).Set(x => x.Field, x => v).Update()`, so only the changed columns
///     are written. A ctor argument that is a self-copy `r.SameField` is dropped; when *every* argument
///     is a self-copy (a literal no-op such as `{ r with Field = r.Field }`), the change set is empty, so
///     every non-PK column is assigned to its own value instead - this keeps the PK out of SET (which YDB
///     rejects) rather than re-emitting the full all-column UPDATE.
/// (Kept out of core so F# quirks live in the F# library.)
type private FSharpRewriteVisitor(mappingSchema: MappingSchema) =
    inherit ExpressionVisitor()

    // FreeVarMarker is private, so its member compiles as assembly-visible - NonPublic is required here.
    static let markerMethod =
        typeof<FreeVarMarker>.GetMethod(
            "Get",
            System.Reflection.BindingFlags.Static ||| System.Reflection.BindingFlags.Public ||| System.Reflection.BindingFlags.NonPublic)
        |> nonNull
    static let exprCast = typeof<Expr>.GetMethod "Cast" |> nonNull

    // Rewrites an F# Update(... , setter) call into a Where(...)?.Set(...).Update() chain that assigns
    // only the members whose ctor argument is not a self-copy `row.SameMember`.
    member private _.RewriteUpdate(mc: MethodCallExpression, hasPredicate: bool) : Expression =
        let entityType = mc.Method.GetGenericArguments().[0]
        let source     = mc.Arguments.[0]
        let setterArg  = mc.Arguments.[mc.Arguments.Count - 1]
        match setterArg with
        | :? UnaryExpression as q when q.NodeType = ExpressionType.Quote ->
            match q.Operand with
            | :? LambdaExpression as setter when
                    setter.Parameters.Count = 1
                    && (setter.Body :? NewExpression)
                    && FSharpEntityBindingInterceptor.isRecord setter.Body.Type ->
                let ne = setter.Body :?> NewExpression
                match FSharpEntityBindingInterceptor.TryMapMembersToConstructor(TypeAccessor.GetAccessor ne.Type) with
                | Some map ->
                    let rowParam = setter.Parameters.[0]
                    let changed  = ResizeArray<MemberAccessor * Expression>()
                    for i in 0 .. ne.Arguments.Count - 1 do
                        match map.TryGetValue i with
                        | true, ma ->
                            let arg = ne.Arguments.[i]
                            let isSelfCopy =
                                match arg with
                                | :? MemberExpression as me -> me.Member = ma.MemberInfo && obj.ReferenceEquals(me.Expression, rowParam)
                                | _ -> false
                            if not isSelfCopy then changed.Add((ma, arg))
                        | _ -> ()

                    // when at least one column actually changes, assign just those; for a literal no-op
                    // `{ r with Field = r.Field }` (empty change set) assign every non-PK column to its own
                    // value, so the PK is kept out of SET (YDB rejects it) instead of re-emitting the full
                    // all-column UPDATE.
                    let assignments =
                        if changed.Count > 0 then
                            changed
                        else
                            let entityDescriptor = mappingSchema.GetEntityDescriptor entityType
                            let isPrimaryKey (ma: MemberAccessor) =
                                entityDescriptor.Columns |> Seq.exists (fun c -> c.IsPrimaryKey && c.MemberInfo = ma.MemberInfo)
                            let nonPk = ResizeArray<MemberAccessor * Expression>()
                            for i in 0 .. ne.Arguments.Count - 1 do
                                match map.TryGetValue i with
                                | true, ma when not (isPrimaryKey ma) -> nonPk.Add((ma, ne.Arguments.[i]))
                                | _ -> ()
                            nonPk

                    if assignments.Count = 0 then
                        mc :> Expression
                    else
                        let mutable chain : Expression = source
                        if hasPredicate then
                            chain <- Expression.Call(Methods.Queryable.Where.MakeGenericMethod(entityType), source, mc.Arguments.[1])

                        let mutable first = true
                        for (ma, valueExpr) in assignments do
                            let x       = Expression.Parameter(entityType, "x")
                            let extract = Expression.Lambda(Expression.MakeMemberAccess(x, ma.MemberInfo), [| x |])
                            let update  = Expression.Lambda(valueExpr.Replace(rowParam, x), [| x |])
                            let setM    = if first then Methods.LinqToDB.Update.SetQueryablePrev else Methods.LinqToDB.Update.SetUpdatablePrev
                            chain <- Expression.Call(setM.MakeGenericMethod(entityType, ma.Type), chain, Expression.Quote extract, Expression.Quote update)
                            first <- false

                        Expression.Call(Methods.LinqToDB.Update.UpdateUpdatable.MakeGenericMethod(entityType), chain) :> Expression
                | None -> mc :> Expression
            | _ -> mc :> Expression
        | _ -> mc :> Expression

    // Do not descend into non-reducible linq2db custom nodes: the BCL ExpressionVisitor would call
    // VisitChildren on them and throw "must be reducible node". F# constructs we rewrite live in the raw
    // standard-node tree, so leaving extension nodes untouched is safe.
    override _.VisitExtension(node: Expression) : Expression = node

    // `row.Name.Last`: members read from a parameter
    member private this.IsMemberPath (e: Expression) : bool =
        match e with
        | :? MemberExpression as me ->
            match me.Expression with
            | null  -> false
            | owner -> (owner :? ParameterExpression) || this.IsMemberPath owner
        | _ -> false

    override this.VisitBlock(node: BlockExpression) =
        // block items must be: N assignments to block variables + a result expression
        if node.Variables.Count > 0
           && node.Variables.Count + 1 = node.Expressions.Count
           && obj.ReferenceEquals(node.Result, node.Expressions.[node.Expressions.Count - 1]) then

            let mutable result : Expression = node.Result
            let mutable simplified = true
            let mutable i = node.Expressions.Count - 2

            while simplified && i >= 0 do
                match node.Expressions.[i] with
                | :? BinaryExpression as assign when
                        assign.NodeType = ExpressionType.Assign
                        && isNull assign.Method
                        && (assign.Left :? ParameterExpression) ->
                    let variable = assign.Left :?> ParameterExpression
                    let value    = assign.Right
                    // embed only one of the block's own variables, whose value does not reference itself,
                    // used at most once in the result (count = 0 accepted: F# can emit unused variables).
                    // A member path can be repeated: F# reads the nested record of a copy through one variable.
                    if not (node.Variables.Contains variable)
                       || value.GetCount(variable, (fun v n -> obj.ReferenceEquals(n, v))) <> 0
                       || (result.GetCount(variable, (fun v n -> obj.ReferenceEquals(n, v))) > 1 && not (this.IsMemberPath value)) then
                        simplified <- false
                    else
                        result <- result.Replace(variable, value)
                | _ -> simplified <- false
                i <- i - 1

            if simplified then this.Visit result
            else base.VisitBlock node
        else
            base.VisitBlock node

    // A call on Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter, matched by name + declaring-type
    // full name (never a cached MethodInfo) so it tolerates the FSharp.Core version difference between the
    // net11.0 (11.0.x) and other (10.0.x) builds.
    member private _.IsLeafCall (m: System.Reflection.MethodInfo) (name: string) =
        match m.DeclaringType with
        | null -> false
        | dt   -> m.Name = name
                  && String.Equals(dt.FullName, "Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter", StringComparison.Ordinal)

    // Evaluate a self-contained builder sub-expression (the quotation / the Var[]) to its runtime value.
    // Never used on the captured-values array - those reference outer query parameters with no value here.
    member private _.Eval (e: Expression) : obj =
        Expression.Lambda(e).CompileExpression().DynamicInvokeExt() |> nonNull

    // Strip the Convert(_, obj) box F# wraps captured values in, then re-Convert to the reduced parameter's
    // type when they differ, so the substituted value-expression is assignment-compatible with the parameter.
    member private _.StripBox (e: Expression) (targetType: Type) : Expression =
        let operand =
            match e with
            | :? UnaryExpression as u when
                    (u.NodeType = ExpressionType.Convert || u.NodeType = ExpressionType.ConvertChecked)
                    && u.Type = typeof<obj> -> u.Operand
            | _ -> e
        if operand.Type = targetType then operand
        else Expression.Convert(operand, targetType) :> Expression

    // Reduce QuotationToLambdaExpression(SubstHelper(q, freeVars, capturedValues)) - or a bare
    // QuotationToLambdaExpression(q) with no captures - to Quote(lambda). We substitute each free var in the
    // quotation with a FreeVarMarker.Get<'T>(i) call and re-run F#'s own QuotationToLambdaExpression (the exact
    // MethodInfo from the tree, already closed over the predicate delegate type); that yields a real
    // Expression<Func<..>> whose free-var sites are marker calls, which we then replace with the captured outer
    // value-expressions - reproducing the correlated predicate a C# lambda would have emitted. The marker call
    // keeps the substitution independent of the free var's type: a string / interface / abstract / Nullable<'T>
    // range variable has no constructible placeholder instance.
    member private this.TryReduceFSharpQuotation (node: MethodCallExpression) : Expression option =
        if not (this.IsLeafCall node.Method "QuotationToLambdaExpression") || node.Arguments.Count <> 1 then
            None
        else
            try
                match node.Arguments.[0] with
                | :? MethodCallExpression as sh when this.IsLeafCall sh.Method "SubstHelper" && sh.Arguments.Count = 3 ->
                    let valueExprs =
                        match sh.Arguments.[2] with
                        | :? NewArrayExpression as na -> Array.ofSeq na.Expressions
                        | _                           -> [||]
                    // Evaluate the quotation and the Var[] in a single execution so a shared free-var node keeps
                    // its identity (free vars are matched by reference).
                    let boxed =
                        Expression.NewArrayInit(
                            typeof<obj>,
                            [| Expression.Convert(sh.Arguments.[0], typeof<obj>) :> Expression
                               Expression.Convert(sh.Arguments.[1], typeof<obj>) :> Expression |])
                    let arr  = this.Eval boxed :?> obj[]
                    let vars = arr.[1] :?> Var[]
                    if vars.Length = 0 || vars.Length <> valueExprs.Length then None
                    else
                        let index = System.Collections.Generic.Dictionary<Var, int>(HashIdentity.Reference)
                        vars |> Array.iteri (fun i v -> index.[v] <- i)
                        let marked =
                            (arr.[0] :?> Expr).Substitute(fun v ->
                                match index.TryGetValue v with
                                | true, i -> Some (Expr.Call(markerMethod.MakeGenericMethod v.Type, [ Expr.Value i ]))
                                | _       -> None)
                        let typed  = exprCast.MakeGenericMethod(node.Method.GetGenericArguments()).InvokeExt(null, [| box marked |])
                        let lam    = (node.Method.InvokeExt(null, [| typed |]) |> nonNull) :?> LambdaExpression
                        let replaced =
                            lam.Transform(fun e ->
                                match e with
                                | :? MethodCallExpression as mc when
                                        mc.Method.IsGenericMethod
                                        && mc.Method.GetGenericMethodDefinition() = markerMethod
                                        && (mc.Arguments.[0] :? ConstantExpression) ->
                                    let i = (mc.Arguments.[0] :?> ConstantExpression).Value :?> int
                                    this.StripBox valueExprs.[i] vars.[i].Type
                                | _ -> e)
                            |> nonNull
                        // Re-normalize any residual F# shapes, then wrap the way the translator's UnwrapLambda
                        // expects (it peels Quote/Convert, then casts to LambdaExpression).
                        Some (Expression.Quote(this.Visit (replaced :?> LambdaExpression)))
                | bare ->
                    // No captured variables: convert the quotation directly with F#'s own method.
                    let q   = this.Eval bare
                    let lam = (node.Method.InvokeExt(null, [| q |]) |> nonNull) :?> LambdaExpression
                    Some (Expression.Quote(this.Visit lam))
            // Fail safe: any unexpected shape/evaluation surprise leaves the node untouched (no worse than
            // before this rewrite existed), so only genuinely-matching F# quotation predicates are transformed.
            // A flatten-invariant violation raised by the nested Visit is not such a surprise - it must stay
            // loud, exactly as it does when the flatten runs outside a quotation reduction.
            with
            | :? FlattenInvariantException -> reraise()
            | _                            -> None

    // Unwrap a Quote'd lambda argument (Queryable methods) or return a bare lambda (Enumerable methods).
    member private _.AsLambda (e: Expression) : LambdaExpression =
        match e with
        | :? UnaryExpression as u when u.NodeType = ExpressionType.Quote -> u.Operand :?> LambdaExpression
        | :? LambdaExpression as l                                       -> l
        | other                                                          -> other :?> LambdaExpression

    // Flatten the nested bind F# emits for chained `groupJoin ... into g; for x in g.DefaultIfEmpty()`:
    //   X.SelectMany(a => a.<grp>.DefaultIfEmpty().GroupJoin(...).<tail>, (a, r) => r)
    // becomes the flat, C#-equivalent chain
    //   X.SelectMany(a => a.<grp>.DefaultIfEmpty(), (a, x) => AnonObj(a, x)).GroupJoin(...).<tail>
    // so the leading DefaultIfEmpty translates to a LEFT JOIN instead of being buried in a correlated
    // enumerable subquery (which linq2db renders as INNER JOIN LATERAL - dropping unmatched rows - or cannot
    // translate at all on providers without LATERAL). The hoisted tail operators, which F# emits as
    // Enumerable.* over the group, are re-expressed as Queryable.* so they translate at the top level. One
    // level per call; the visitor re-processes the result, so N chained joins normalize recursively (#1813).
    member private this.TryFlattenNestedGroupJoin (node: MethodCallExpression) : Expression option =
        if node.Method.Name <> "SelectMany" || node.Arguments.Count <> 3 then None
        else
        try
            let res = this.AsLambda node.Arguments.[2]
            // result selector must be the identity `(a, r) => r` (F#'s `for x in g.DefaultIfEmpty()` bind)
            if res.Parameters.Count <> 2 || not (obj.ReferenceEquals(res.Body, res.Parameters.[1])) then None
            else
                let source = node.Arguments.[0]
                let coll   = this.AsLambda node.Arguments.[1]
                let a      = coll.Parameters.[0]

                let rec findGj (e: Expression) : MethodCallExpression option =
                    match e with
                    | :? MethodCallExpression as mc when mc.Arguments.Count >= 1 ->
                        let sourcedFromA =
                            match mc.Arguments.[0] with
                            | :? MethodCallExpression as dfe when dfe.Method.Name = "DefaultIfEmpty" && dfe.Arguments.Count >= 1 ->
                                match dfe.Arguments.[0] with
                                | :? MemberExpression as me -> obj.ReferenceEquals(me.Expression, a)
                                | _                         -> false
                            | _ -> false
                        if mc.Method.Name = "GroupJoin" && mc.Arguments.Count = 5 && sourcedFromA then Some mc
                        else findGj mc.Arguments.[0]
                    | _ -> None

                match findGj coll.Body with
                | None -> None
                | Some g ->
                    let leftJoinSeq = g.Arguments.[0]                          // a.<member>.DefaultIfEmpty()
                    let xType       = g.Method.GetGenericArguments().[0]       // element of leftJoinSeq
                    let x           = Expression.Parameter(xType, "x")
                    // The pair always carries exactly two fields, but a.Type's own arity grows with the number of
                    // range variables in scope (F# widens AnonymousObject`2 to `4, `6, ... from the third chained
                    // join onwards), so re-close the two-argument definition from the same assembly rather than
                    // a.Type's. Closing a.Type's own definition over two arguments throws for any wider arity,
                    // which the handler below swallows - leaving the un-flattened shape that #1813 is about.
                    let pairDef     =
                        let d = a.Type.GetGenericTypeDefinition()
                        if d.GetGenericArguments().Length = 2 then d
                        else d.Assembly.GetType((nonNull d.FullName).Substring(0, (nonNull d.FullName).LastIndexOf '`') + "`2") |> nonNull
                    let pairType    = pairDef.MakeGenericType([| a.Type; xType |])
                    let pairCtor    = pairType.GetConstructors() |> Array.find (fun c -> c.GetParameters().Length = 2)

                    let flatMethod  = Methods.Queryable.SelectManyProjection.MakeGenericMethod(a.Type, xType, pairType)
                    let collLambda  = Expression.Lambda(leftJoinSeq, [| a |])
                    let resLambda   = Expression.Lambda(Expression.New(pairCtor, [| (a :> Expression); (x :> Expression) |]), [| a; x |])
                    let flatSM      = Expression.Call(flatMethod, source, Expression.Quote collLambda, Expression.Quote resLambda) :> Expression

                    // rebuild the GroupJoin over the pair sequence as Queryable, remapping a -> p.Item1, x -> p.Item2
                    let p           = Expression.Parameter(pairType, "p")
                    let pItem1      = Expression.Property(p, "Item1") :> Expression
                    let pItem2      = Expression.Property(p, "Item2") :> Expression
                    let ko          = this.AsLambda g.Arguments.[2]
                    let ki          = this.AsLambda g.Arguments.[3]
                    let kr          = this.AsLambda g.Arguments.[4]
                    let ko'         = Expression.Lambda(ko.Body.Replace(a, pItem1).Replace(ko.Parameters.[0], pItem2), [| p |])
                    let kr'         = Expression.Lambda(kr.Body.Replace(a, pItem1).Replace(kr.Parameters.[0], pItem2), [| p; kr.Parameters.[1] |])
                    let gjArgs      = g.Method.GetGenericArguments()
                    let gjMethod    = Methods.Queryable.GroupJoin.MakeGenericMethod(pairType, gjArgs.[1], gjArgs.[2], gjArgs.[3])
                    let gPrime      = Expression.Call(gjMethod, flatSM, g.Arguments.[1], Expression.Quote ko', Expression.Quote ki, Expression.Quote kr') :> Expression

                    // An unsupported operator or tail shape is an ordinary decline, so it returns None rather
                    // than routing through the handler below.
                    let toQueryable (mc: MethodCallExpression) (newSource: Expression) : Expression option =
                        let def  = mc.Method.GetGenericMethodDefinition()
                        let qDef =
                            if   def = Methods.Enumerable.SelectManyProjection then Some Methods.Queryable.SelectManyProjection
                            elif def = Methods.Enumerable.SelectManySimple     then Some Methods.Queryable.SelectManySimple
                            elif def = Methods.Enumerable.GroupJoin            then Some Methods.Queryable.GroupJoin
                            elif def = Methods.Enumerable.Select               then Some Methods.Queryable.Select
                            elif def = Methods.Enumerable.Where                then Some Methods.Queryable.Where
                            else None
                        qDef |> Option.map (fun qDef ->
                            let qMethod = qDef.MakeGenericMethod(mc.Method.GetGenericArguments())
                            let args    =
                                [| for i in 0 .. mc.Arguments.Count - 1 ->
                                     if i = 0 then newSource
                                     else match mc.Arguments.[i] with
                                          | :? LambdaExpression as l -> Expression.Quote l :> Expression
                                          | other                    -> other |]
                            Expression.Call(qMethod, args) :> Expression)

                    let rec requery (e: Expression) : Expression option =
                        if obj.ReferenceEquals(e, g) then Some gPrime
                        else
                            match e with
                            | :? MethodCallExpression as mc when mc.Arguments.Count >= 1 ->
                                requery mc.Arguments.[0] |> Option.bind (toQueryable mc)
                            | _ -> None

                    // Only ko/kr are remapped off a; the inner sequence and any hoisted tail lambda are re-quoted
                    // verbatim, so a correlated one carries a above the lambda that bound it (#5790), reaching
                    // the translator as "'_arg1.Item1.Id' could not be converted to SQL". flatSM's own lambdas
                    // still bind a, hence the comparison against its count rather than zero.
                    match requery coll.Body with
                    | None           -> None
                    | Some flattened ->
                        let countA (e: Expression) = e.GetCount(a, (fun v n -> obj.ReferenceEquals(n, v)))
                        if countA flattened <> countA flatSM then
                            raise (FlattenInvariantException
                                       "F# chained group join could not be flattened: the group join's inner sequence or a hoisted tail operator is correlated to the outer element. See https://github.com/linq2db/linq2db/issues/5790")

                        Some (this.Visit flattened)
        // Stays broad: AsLambda's cast and the pair-type construction still signal an unsupported shape by
        // throwing (a non-lambda argument, a non-generic outer element). It therefore also swallows a genuine
        // rewrite bug, whose fallback here is the un-flattened INNER JOIN LATERAL shape - silent row loss.
        with
        | :? FlattenInvariantException -> reraise()
        | _                            -> None

    override this.VisitMethodCall(node: MethodCallExpression) =
        match this.TryReduceFSharpQuotation node with
        | Some reduced -> reduced
        | None ->
        match this.TryFlattenNestedGroupJoin node with
        | Some flattened -> flattened
        | None ->
            let visited = base.VisitMethodCall node
            match visited with
            | :? MethodCallExpression as mc when mc.Method.IsGenericMethod ->
                let def = mc.Method.GetGenericMethodDefinition()
                if   def = Methods.LinqToDB.Update.UpdateSetter          then this.RewriteUpdate(mc, false)
                elif def = Methods.LinqToDB.Update.UpdatePredicateSetter then this.RewriteUpdate(mc, true)
                else visited
            | _ -> visited

/// Handles F#-specific expression-tree shapes that the core translator does not understand.
type FSharpQueryExpressionInterceptor private () =

    static let _instance = FSharpQueryExpressionInterceptor() :> IQueryExpressionInterceptor

    /// Interceptor instance.
    static member Instance = _instance

    interface IQueryExpressionInterceptor with
        member _.ProcessExpression(expression: Expression, args: QueryExpressionArgs) : Expression =
            // Only the raw, pre-expose query tree (standard nodes) - the post-expose tree carries
            // linq2db custom nodes the F# constructs we handle never appear in.
            if args.Kind = QueryExpressionArgs.ExpressionKind.Query then
                FSharpRewriteVisitor(args.DataContext.MappingSchema).Visit expression
            else
                expression

    // A single stateless instance: its rewrites depend on the query and the mapping schema alone.
    interface IInterceptorCacheKey with
        member _.CacheKey = null
