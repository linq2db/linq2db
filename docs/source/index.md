---
title: Linq To DB
_disableToc: true
_disableAffix: true
_disableBreadcrumb: true
_disableNextArticle: true
_disableContribution: true
---

<section class="landing-hero">
<div class="landing-hero-inner">
<div class="container-xxl">
<div class="row align-items-center g-5">
<div class="col-lg-6">
<h1 class="landing-title">Data access<br/>made <span class="landing-accent">simple</span></h1>
<p class="landing-subtitle">A fast, lightweight LINQ database access library: a type-safe layer between your POCO objects and your database, with full SQL support.</p>
<div class="landing-actions">
<a href="documentation/get-started/overview.md" class="btn btn-primary btn-lg landing-btn-primary">Get Started <i class="bi bi-arrow-right"></i></a>
<a href="https://github.com/linq2db/linq2db" class="btn btn-outline-light btn-lg landing-btn-secondary"><i class="bi bi-github"></i> GitHub</a>
</div>
<div class="landing-whats-new mt-3">
<!-- rn:latest:start -->
<a href="documentation/release-notes/6.6.0.md" class="btn btn-link px-0"><i class="bi bi-megaphone"></i> What's new</a>
<!-- rn:latest:end -->
</div>
<div class="landing-install mt-4">
<code>dotnet add package linq2db</code>
</div>
</div>
<div class="col-lg-6">
<div class="demo-container">
<div class="demo-tabs" role="radiogroup" aria-label="Code examples">
<input type="radio" name="demo-tab" id="demo-tab-1" class="demo-radio" checked /><label for="demo-tab-1" class="demo-tab">Query</label>
<input type="radio" name="demo-tab" id="demo-tab-2" class="demo-radio" /><label for="demo-tab-2" class="demo-tab">Associations</label>
<input type="radio" name="demo-tab" id="demo-tab-3" class="demo-radio" /><label for="demo-tab-3" class="demo-tab">ExpressionMethod</label>
<input type="radio" name="demo-tab" id="demo-tab-4" class="demo-radio" /><label for="demo-tab-4" class="demo-tab">CTE</label>
<input type="radio" name="demo-tab" id="demo-tab-5" class="demo-radio" /><label for="demo-tab-5" class="demo-tab">Window Functions</label>
<input type="radio" name="demo-tab" id="demo-tab-6" class="demo-radio" /><label for="demo-tab-6" class="demo-tab">Merge</label>
<input type="radio" name="demo-tab" id="demo-tab-7" class="demo-radio" /><label for="demo-tab-7" class="demo-tab">Upsert</label>
<input type="radio" name="demo-tab" id="demo-tab-8" class="demo-radio" /><label for="demo-tab-8" class="demo-tab">Temp Table</label>
</div>
<div class="demo-options">
<div class="demo-langs" role="radiogroup" aria-labelledby="demo-langs-label">
<span id="demo-langs-label" class="demo-options-label">Code</span>
<input type="radio" name="demo-lang" id="demo-lang-cs" class="demo-radio" checked /><label for="demo-lang-cs" class="demo-option">C#</label>
<input type="radio" name="demo-lang" id="demo-lang-fsharp" class="demo-radio" /><label for="demo-lang-fsharp" class="demo-option">F#</label>
</div>
<div class="demo-dialects" role="radiogroup" aria-labelledby="demo-dialects-label">
<span id="demo-dialects-label" class="demo-options-label">SQL for</span>
<input type="radio" name="demo-dialect" id="demo-dialect-sqlserver" class="demo-radio" checked /><label for="demo-dialect-sqlserver" class="demo-option">SQL Server</label>
<input type="radio" name="demo-dialect" id="demo-dialect-postgresql" class="demo-radio" /><label for="demo-dialect-postgresql" class="demo-option">PostgreSQL</label>
<input type="radio" name="demo-dialect" id="demo-dialect-mysql" class="demo-radio" /><label for="demo-dialect-mysql" class="demo-option">MySQL</label>
<input type="radio" name="demo-dialect" id="demo-dialect-oracle" class="demo-radio" /><label for="demo-dialect-oracle" class="demo-option">Oracle</label>
<input type="radio" name="demo-dialect" id="demo-dialect-sqlite" class="demo-radio" /><label for="demo-dialect-sqlite" class="demo-option">SQLite</label>
<span class="demo-dialects-note">SQLite only</span>
</div>
</div>
<div class="demo-panels">
<!-- Query -->
<div class="demo-panel demo-panel-1">

[!include[](~/samples/landing/query.md)]

<div class="demo-more"><a href="documentation/get-started/overview.md#queries">Queries in the docs <i class="bi bi-arrow-right"></i></a></div>
</div>
<!-- Associations -->
<div class="demo-panel demo-panel-2">

[!include[](~/samples/landing/associations.md)]

<div class="demo-more"><a href="documentation/get-started/overview.md#configuration-using-mapping-attributes">Mapping and associations in the docs <i class="bi bi-arrow-right"></i></a></div>
</div>
<!-- ExpressionMethod -->
<div class="demo-panel demo-panel-3">

[!include[](~/samples/landing/expression-method.md)]

<div class="demo-more"><a href="documentation/how-to/teach-linq2db-convert-custom-net-code-to-sql.md#expressionmethod">ExpressionMethod in the docs <i class="bi bi-arrow-right"></i></a></div>
</div>
<!-- CTE -->
<div class="demo-panel demo-panel-4">

[!include[](~/samples/landing/cte.md)]

<div class="demo-more"><a href="documentation/sql/cte.md">Common table expressions in the docs <i class="bi bi-arrow-right"></i></a></div>
</div>
<!-- Window Functions -->
<div class="demo-panel demo-panel-5">

[!include[](~/samples/landing/window-functions.md)]

<div class="demo-more"><a href="documentation/sql/window-functions-(analytic-functions).md">Window functions in the docs <i class="bi bi-arrow-right"></i></a></div>
</div>
<!-- Merge -->
<div class="demo-panel demo-panel-6">

[!include[](~/samples/landing/merge.md)]

<div class="demo-more"><a href="documentation/sql/merge/merge-api.md">Merge API in the docs <i class="bi bi-arrow-right"></i></a></div>
</div>
<!-- Upsert -->
<div class="demo-panel demo-panel-7">

[!include[](~/samples/landing/upsert.md)]

<div class="demo-more"><a href="xref:linq2db::LinqToDB.LinqExtensions.Upsert*">Upsert in the API reference <i class="bi bi-arrow-right"></i></a></div>
</div>
<!-- Temp Table -->
<div class="demo-panel demo-panel-8">

[!include[](~/samples/landing/temp-table.md)]

<div class="demo-more"><a href="documentation/sql/bulk-copy.md">Bulk copy in the docs <i class="bi bi-arrow-right"></i></a></div>
</div>
</div>
</div>
</div>
</div>
</div>
</div>
</section>

<section class="landing-dbs" aria-labelledby="landing-dbs-title">
<h2 id="landing-dbs-title" class="landing-dbs-title no-anchor">One API, 16 databases</h2>
<ul class="landing-dbs-list">
<li><a href="documentation/general/databases.md">SQL Server</a></li>
<li><a href="documentation/general/databases.md">PostgreSQL</a></li>
<li><a href="documentation/general/databases.md">MySQL</a></li>
<li><a href="documentation/general/databases.md">MariaDB</a></li>
<li><a href="documentation/general/databases.md">SQLite</a></li>
<li><a href="documentation/general/databases.md">Oracle</a></li>
<li><a href="documentation/general/databases.md">DB2</a></li>
<li><a href="documentation/general/databases.md">Informix</a></li>
<li><a href="documentation/general/databases.md">Firebird</a></li>
<li><a href="documentation/general/databases.md">SAP HANA</a></li>
<li><a href="documentation/general/databases.md">SAP ASE</a></li>
<li><a href="documentation/general/databases.md">ClickHouse</a></li>
<li><a href="documentation/general/databases.md">DuckDB</a></li>
<li><a href="documentation/general/databases.md">YDB</a></li>
<li><a href="documentation/general/databases.md">Access</a></li>
<li><a href="documentation/general/databases.md">SQL CE</a></li>
</ul>
</section>

<section class="landing-steps" aria-labelledby="landing-steps-title">
<div class="container-xxl">
<h2 id="landing-steps-title" class="landing-steps-title no-anchor">Get started in three steps</h2>
<ol class="row g-4 landing-steps-list">

<li class="col-lg-4">
<div class="landing-step">
<div class="landing-step-number" aria-hidden="true">1</div>
<h3 class="no-anchor">Install</h3>
<p>Add linq2db and the ADO.NET provider of your database.</p>
<pre class="landing-step-code">dotnet add package linq2db
dotnet add package Microsoft.Data.SqlClient</pre>
<a class="landing-step-link" href="documentation/get-started/install/index.md">Installing <i class="bi bi-arrow-right"></i></a>
</div>
</li>

<li class="col-lg-4">
<div class="landing-step">
<div class="landing-step-number" aria-hidden="true">2</div>
<h3 class="no-anchor">Connect</h3>
<p>Point a connection at your database; it opens on demand.</p>
<pre class="landing-step-code"><span class="code-keyword">using var</span> db = <span class="code-keyword">new</span> <span class="code-type">DataConnection</span>(
    <span class="code-keyword">new</span> <span class="code-type">DataOptions</span>()
        .UseSqlServer(connectionString));</pre>
<a class="landing-step-link" href="documentation/general/managing-data-connection.md">Managing connections <i class="bi bi-arrow-right"></i></a>
</div>
</li>

<li class="col-lg-4">
<div class="landing-step">
<div class="landing-step-number" aria-hidden="true">3</div>
<h3 class="no-anchor">Query</h3>
<p>Write LINQ against your classes and get SQL you can read.</p>
<pre class="landing-step-code"><span class="code-keyword">var</span> products = <span class="code-keyword">await</span> db
    .GetTable&lt;<span class="code-type">Product</span>&gt;()
    .Where(p =&gt; p.Price &gt; <span class="code-number">100</span>)
    .OrderBy(p =&gt; p.Name)
    .ToListAsync();</pre>
<a class="landing-step-link" href="documentation/get-started/overview.md#queries">Queries <i class="bi bi-arrow-right"></i></a>
</div>
</li>

</ol>
</div>
</section>

<section class="landing-features">
<div class="container-xxl">
<h2 class="visually-hidden no-anchor">Features</h2>
<div class="row g-4 g-lg-5">

<div class="col-md-6 col-lg-3">
<div class="landing-feature">
<div class="landing-feature-icon"><i class="bi bi-lightning-charge-fill"></i></div>
<h3 class="no-anchor">High Performance</h3>
<p>Generates optimized SQL with minimal overhead. Materializes results with compiled expressions and does no change tracking.</p>
</div>
</div>

<div class="col-md-6 col-lg-3">
<div class="landing-feature">
<div class="landing-feature-icon"><i class="bi bi-database-fill"></i></div>
<h3 class="no-anchor"><a href="documentation/general/databases.md">Multi-Database</a></h3>
<p>SQL Server, PostgreSQL, MySQL, SQLite, Oracle, Firebird, ClickHouse, and many more.</p>
</div>
</div>

<div class="col-md-6 col-lg-3">
<div class="landing-feature">
<div class="landing-feature-icon"><i class="bi bi-braces"></i></div>
<h3 class="no-anchor"><a href="documentation/sql/join-operators.md">Full LINQ</a></h3>
<p>Type-safe queries with advanced SQL: CTEs, Window Functions, MERGE, Bulk Copy, and more.</p>
</div>
</div>

<div class="col-md-6 col-lg-3">
<div class="landing-feature">
<div class="landing-feature-icon"><i class="bi bi-puzzle-fill"></i></div>
<h3 class="no-anchor"><a href="https://github.com/linq2db/linq2db/blob/master/Source/LinqToDB.EntityFrameworkCore/README.md">Extensible</a></h3>
<p>EF Core integration, ASP.NET Identity, gRPC, SignalR, and HTTP remoting out of the box.</p>
</div>
</div>

</div>
</div>
</section>
