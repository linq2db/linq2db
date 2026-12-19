---
uid: contributing
---

# Contributing guide

## Cloning: the `.claude/` agent-instruction submodule

AI coding-agent instructions (shared by Claude Code, GitHub Copilot and OpenAI Codex) live in their own repository, [linq2db/agents](https://github.com/linq2db/agents), mounted here as a git submodule at **`.claude/`**. Keeping them out of this repo keeps instruction churn out of linq2db's history. The root `AGENTS.md` and `CLAUDE.md` are one-screen pointers into it.

Nothing about building or testing linq2db depends on the submodule — clone it only if you use an AI agent on this codebase:

```
git clone --recurse-submodules https://github.com/linq2db/linq2db.git
git config core.hooksPath .githooks
```

Already cloned? `git submodule update --init`, then `git -C .claude switch master` (init checks out a detached HEAD, and a corpus commit made there would go nowhere useful), then the same `core.hooksPath` line. Note that a plain `git clone` leaves `.claude/` as an **empty directory** and `git status` still reads clean — an unpopulated submodule is not a deletion — so the only symptom is that your agent loads no instructions.

**Restart your agent after populating the submodule.** Claude Code resolves the `CLAUDE.md` import set — the always-loaded project instructions — **once, at session start**, and does not re-read it when `.claude/` appears. A session that was already open while the submodule was empty keeps running with no project instructions however many files land on disk afterwards. Skill discovery *may* refresh mid-session, but it isn't guaranteed to, so don't rely on either: restart is the only way to be sure the session matches what's on disk.

`core.hooksPath .githooks` is what keeps the corpus current and safe: `post-checkout` / `post-merge` / `post-rewrite` **populate** `.claude/` when it has no working copy — so a new `git worktree add` comes up with the corpus already in place — and otherwise fast-forward it to the agents repo's tip (skipping any checkout with uncommitted corpus edits), and `pre-commit` refuses two things that would otherwise slip in unnoticed — a `.claude` submodule-pointer bump, and edits to the root `AGENTS.md` / `CLAUDE.md` pointers. Both are overridable with `git commit --no-verify` when deliberate.

**Editing the instructions:** commit inside `.claude/` and push to the agents repo (`git -C .claude commit`, `git -C .claude push`). Corpus changes never land on a linq2db branch.

## Project structure

### Solution and folder structure

|Folder|Description|
|-|-|
|.\Build|Build and CI files, check readme.md in that folder|
|.\Data|Databases and database creation scripts for tests|
|.\NuGet|LINQ to DB NuGet packages build files|
|.\Redist| Binaries, unavailable officially at NuGet, used by tests and nugets|
|.\Source\CodeGenerators| LINQ to DB internal source generators source code|
|.\Source\LinqToDB| LINQ to DB source code|
|.\Source\LinqToDB.CLI| LINQ to DB CLI scaffold tool source code|
|.\Source\LinqToDB.Compat| LINQ to DB Compat library source code|
|.\Source\LinqToDB.EntityFrameworkCore| LINQ to DB integration with Entity Framework Core source code|
|.\Source\LinqToDB.Extensions| LINQ to DB Dependency Injection and Logging extensions library source code|
|.\Source\LinqToDB.FSharp | F# support extension for Linq To DB|
|.\Source\LinqToDB.LINQPad | LINQPad driver for Linq To DB|
|.\Source\LinqToDB.Remote.Grpc| LINQ to DB Remote Context GRPC client/server source code|
|.\Source\LinqToDB.Remote.HttpClient.Client| LINQ to DB Remote Context HttpClient client source code|
|.\Source\LinqToDB.Remote.HttpClient.Server| LINQ to DB Remote Context HttpClient server source code|
|.\Source\LinqToDB.Remote.SignalR.Client| LINQ to DB Remote Context Signal/R client source code|
|.\Source\LinqToDB.Remote.SignalR.Server| LINQ to DB Remote Context Signal/R server source code|
|.\Source\LinqToDB.Remote.Wcf| LINQ to DB Remote Context WCF client/server source code|
|.\Source\LinqToDB.Scaffold| LINQ to DB scaffold framework for cli and T4|
|.\Source\LinqToDB.Templates| LINQ to DB t4models source code|
|.\Source\LinqToDB.Tools| LINQ to DB Tools source code|
|.\Tests| Unit test projects folder|
|.\Tests\Base|LINQ to DB testing framework|
|.\Tests\EntityFrameworkCore|LINQ to DB EF.Core integration tests|
|.\Tests\EntityFrameworkCore.FSharp|LINQ to DB EF.Core F# integration tests|
|.\Tests\FSharp|F# models and tests|
|.\Tests\Linq|Main project for LINQ to DB unit tests|
|.\Tests\Model|Model classes for tests|
|.\Tests\Tests.Benchmarks| Benchmarks|
|.\Tests\Tests.PLayground| Test project for use with linq2db.playground.slnf lite test solution. Used for work on specific test without full solution load|
|.\Tests\Tests.T4|T4 templates test project|
|.\Tests\Tests.T4.Nugets|T4 nugets test project|
|.\Tests\VisualBasic|Visual Basic models and tests support|

#### Solutions

* `.\linq2db.slnx` - full linq2db solution
* `.\linq2db.playground.slnf` - lightweight linq2db test solution. Used to work on specific test without loading of all payload of full solution
* `.\linq2db.Benchmarks.slnf` - lightweight linq2db benchmarks solution. Used to work on benchmarks without loading of all payload of full solution
* `.\Tests\Tests.T4.Nugets\Tests.T4.Nugets.slnx` - separate solution for T4 nugets testing

#### Source projects

Custom feature symbols:

* `SUPPORTS_COMPOSITE_FORMAT`: for code that use `System.Text.CompositeFormat` class

Custom debugging symbols:

* `BUGCHECK` - enables extra bugchecks in debug and ci test builds

#### Test projects

Tests targets: `net462`, `net10.0`, `net11.0`. In general we test 3 configurations: lowest supported .NET Framework, lowest supported .NET version, highest supported .NET version.

The target-framework lists live in `Build/TargetFrameworks.props` - `ModernTargetFrameworks` and `LatestTargetFramework` there, plus one band row in `Directory.Packages.props`, are the only lines a new .NET release has to touch; every project's `TargetFrameworks` derives from them.

Custom symbols:

* `AZURE` - for Azure Pipelines CI builds

## Build

You can use solution to build and run tests. Also you can build whole solution or library using the following batch files:

* `.\Build.cmd` - builds all the projects in the solution for Debug, Release and Azure configurations
* `.\Compile.cmd` - builds LinqToDB project for Debug and Release configurations
* `.\Clean.cmd` - cleanups solution projects for Debug, Release and Azure configurations
* `.\Test.cmd` - builds and runs tests with `Debug` configuration for all supported TFMs and produces a `trx` report. Parameters are `<configuration> <net462> <net10.0> <net11.0> <extra args>`, where each TFM flag is `1` (run) or `0` (skip) and the extra arguments are forwarded to the test runner

Example of running `Release` build tests for `net11.0` only:

```cmd
test.cmd Release 0 0 1
```

### Different platforms support

Because we target different TFMs, we use:

* Conditional compilation. See supported defines above
* Implementation of missing runtime functionality (usually copied from `dotnet/runtime` repository). Should be placed to `Source\Shared` folder with proper TFM `#ifdef`s (it will be picked by all projects automatically) and made explicitly internal to avoid conflicts.

## Branches

* `master` - main development branch, contains code for next release
* `release` - branch with the latest released version

## Run tests

NUnit3 is used as the unit-testing framework, running on [Microsoft.Testing.Platform](https://learn.microsoft.com/dotnet/core/testing/microsoft-testing-platform-intro) (MTP) rather than VSTest. The test projects build as executables, so you run them directly (e.g. `linq2db.Tests.exe --filter ...`); `dotnet test` also works. Most of tests are run for all supported databases and written in same pattern:

```cs
// TestBase - base class for all our tests
// provides required testing infrastructure
[TestFixture]
public class Test: TestBase
{
    // DataSourcesAttribute - custom attribute to feed test with enabled database configurations
    [Test]
    public void Test([DataSources] string context)
    {
        // TestBase.GetDataContext - creates new IDataContext
        // also supports creation of remote client and server
        // for remote contexts
        using var db = GetDataContext(context);

        // AssertQuery method will execute query against both DB and memory-based collections
        // and check that both return same results
        AssertQuery(db.Person.Where(_ => _.Name == "John"));
    }

}
```

### Test-run environment variables

Optional switches, read once when the test assembly starts. All are unset by default.

| Variable | Effect |
|---|---|
| `L2DB_TEST_QUERYCACHE` | Maximum number of entries kept in the query cache. Defaults to `100` on x86 and .NET Framework legs, where the 32-bit address space is the binding constraint, and to the library default (10000) everywhere else. Raise it if a test asserting exact cache miss counts sees its entries trimmed. |
| `L2DB_ASSERT_STATE` | Set to `1` to compare the shared test tables (`Person`, `Patient`, `Doctor`, `Parent`, `Child`, `GrandChild`, `Inheritance*`, `Types2`) with their expected contents after every test, so a test that leaves data behind fails in its own teardown with `SMOrc` instead of breaking whatever runs next. Off by default because the comparison is slow. |
| `L2DB_PARALLEL_DIAG` | Set to `1` to trace how the parallel dispatcher routes each test - which lane it goes to, when the globally-exclusive lane takes and releases the write lock and for how long, and any test whose lane failed to run it. Off by default because it logs per work item. Use it when a run hangs or a test appears to have run on the wrong lane, which is not diagnosable after the fact. See `MaxParallelLanes` below to cap or disable lane concurrency. |

### Configure data providers for tests

`DataSourcesAttribute` generates tests for each enabled data provider. Configuration is taken
from `.\DataProviders.json` and `.\UserDataProviders.json` (used first, if exists).

Repository already contains pre-configured `UserDataProviders.json.template` configuration with basic setup for SQLite-based testing and all you need is to rename it to `UserDataProviders.json`, add connection string for other databases you want to test.
`UserDataProviders.json` will be ignored by git, so you can edit it freely.

Configuration file is used to specify user-specific settings such as connection strings to test databases and
list of providers to test.

The `[User]DataProviders.json` is a regular JSON file:

#### UserDataProviders.json example (with description)

```js
{
    // .net framework 4.6.2 test configuration
    "NETFX" :
    {
        // base configuration to inherit settings from
        // Inheritance rules:
        // - DefaultConfiguration, TraceLevel, Providers, MaxParallelLanes - use value from base configuration only if it is not defined in current configuration
        // - Connections - merge current and base connection strings
        "BasedOn"              : "LocalConnectionStrings",

        // default provider, used as a source of reference data
        // LINQ to DB uses SQLite for it and you hardly need to change it
        "DefaultConfiguration" : "SQLite.MS",

        // (optional) contains full or relative (from test assembly location) path to test baselines directory.
        // When path is set and specified directory exists - enables baselines generation for tests.
        "BaselinesPath": "c:\\github\\linq2db.baselines",

        // logging level
        // Supported values: Off, Error, Warning, Info, Verbose
        // Default level: Info
        "TraceLevel"           : "Error",

        // (optional) how many provider lanes the parallel test dispatcher runs at once. Tests are
        // parallelized across databases and serialized within one, so this caps how many databases are
        // exercised concurrently. Left unset it is 2 x processor count. Set it to 1 to run the lanes one
        // at a time, which is how to tell a real failure from one caused by parallel execution.
        // "MaxParallelLanes"  : 1,
                                
        // list of database providers, enabled for current test configuration
        "Providers"            :
        [
            "Access.Ace.OleDb",
            "SqlCe",
            "SQLite.Classic",
            "SQLite.MS",
            "Northwind.SQLite",
            "Northwind.SQLite.MS",
            "SqlServer.2014",
            "SqlServer.2012",
            "SqlServer.2008",
            "SqlServer.2005",
            "SqlServer.Azure",
            "DB2",
            "Firebird.5",
            "Informix",
            "MySql.8.0",
            "MariaDB.11",
            "Oracle.Native",
            "Oracle.Managed",
            "PostgreSQL",
            "Sybase.Managed",
            "SqlServer.Northwind",
            "TestNoopProvider"
        ],

        // list of test skip categories, disabled for current test configuration
    // to set test skip category, use SkipCategoryAttribute on test method, class or whole assembly
        "Skip"                 :
    [
        "Access.12"
    ]

    },

    // .net 10.0 test configuration
    "NET100" :
    {
        "BasedOn"              : "LocalConnectionStrings",
        "Providers"            :
        [
            "SQLite.MS",
            "Northwind.SQLite.MS",
            "SqlServer.2014",
            "SqlServer.2012",
            "SqlServer.2008",
            "SqlServer.2005",
            "SqlServer.Azure",
            "Firebird.5",
            "MySql.8.0",
            "MariaDB.11",
            "PostgreSQL",
            "SqlServer.Northwind",
            "TestNoopProvider"
        ]
    },

    // .net 11.0 test configuration
    "NET110" :
    {
        "BasedOn"              : "LocalConnectionStrings",
        "Providers"            :
        [
            "SQLite.MS",
            "Northwind.SQLite.MS",
            "SqlServer.2014",
            "SqlServer.2012",
            "SqlServer.2008",
            "SqlServer.2005",
            "SqlServer.Azure",
            "Firebird.5",
            "MySql.8.0",
            "MariaDB.11",
            "PostgreSQL",
            "SqlServer.Northwind",
            "TestNoopProvider"
        ]
    },

    // list of connection strings for all providers
    "LocalConnectionStrings":
    {
        "BasedOn"           : "CommonConnectionStrings",
        "Connections"       :
        {
            // override connection string for SqlAzure provider
            // all other providers will use default inherited connection strings from CommonConnectionStrings configuration
            "SqlServer.Azure" :
            {
                 "Provider"         : "System.Data.SqlClient",
                 "ConnectionString" : "Server=tcp:xxxxxxxxx.database.windows.net,1433;Database=TestData;User ID=TestUser@zzzzzzzzz;Password=TestPassword;Trusted_Connection=False;Encrypt=True;"
            }
        }
    }
}
```

To define your own configurations **DO NOT EDIT** `DataProviders.json` - create `.\UserDataProviders.json` and define needed configurations.

Tests execution depends on `_CreateData.*` tests executed first. Those tests recreate test databases and populate them with test data, so if you are going to run one test be sure to run `_CreateData` before it manually.

Also - if your test changes database data, be sure to revert those changes (!) to avoid side effects for other tests.

## Continuous Integration

We do run builds and tests with:

* [Azure Pipelines](https://dev.azure.com/linq2db/linq2db/_build?definitionId=3) [pipelines/default.yml](https://github.com/linq2db/linq2db/blob/master/Build/Azure/pipelines/default.yml).
It builds solution, generate and publish nugets and runs tests for:
  * .NET Framework 4.6.2
  * .NET 10 (Windows, Linux and MacOS)
  * .NET 11 (Windows, Linux and MacOS)
For more details check [readme](https://github.com/linq2db/linq2db/blob/master/Build/Azure/README.md)

CI builds are done for all branches and PRs.

* Tests run for all branches and PRs except `release` branch
* Nugets publishing to [Azure feeds](https://dev.azure.com/linq2db/linq2db/_packaging?_a=feed&feed=linq2db) enabled only for `branch`
* Nugets publishing to [Nuget.org](https://www.nuget.org/profiles/LinqToDB) enabled only for `release` branch

### Publishing packages

* **"Nightly" builds** packages are published to [Azure feeds](https://dev.azure.com/linq2db/linq2db/_packaging?_a=feed&feed=linq2db) for each successful build of **master** branch.
* **Release** packages are published to [Nuget.org](https://www.nuget.org/profiles/LinqToDB) for each successful build of **release** branch.

## How you can help

Certainly the best help will be pull requests with fixes (please read the sections above before creating a PR).

If you are not ready to start as developer you can:

1. Write XML documentation. Yes, this thing we do really need - XML documentation with samples. You can take any undocumented public class or method and document it and make pull requests.
1. Stories - you can tell your friends about Linq To DB, also you can post some samples and guides, it would be really great.
1. Testing! It is really great if you can spend some of your time to run your projects tests with new RC version. See [Testing a release candidate](#testing-a-release-candidate).
1. Proof-reading. If you are native English speaker, it would be nice if you can spend some time proof-reading documentation.

### Testing a release candidate

1. Update your project to the latest prerelease packages from the [Azure Artifacts feed](https://dev.azure.com/linq2db/linq2db/_artifacts/feed/linq2db) and run your tests.
1. If something is wrong, please [open an issue](https://github.com/linq2db/linq2db/issues/new/choose).

## Building releases

1. Add the release's [release notes](https://linq2db.github.io/documentation/release-notes/index.html) page (`docs/source/documentation/release-notes/<version>.md`) to the release preparation PR
1. Create PR from `master` to `release` branch
1. Wait few days for feedback and approval from contributors
1. Merge PR
1. [Tag release](https://github.com/linq2db/linq2db/releases) on `master` branch
1. Update versions in `master` branch (this will lead to publish all next `master` builds as new version RC):
   * in [\Directory.Build.props](https://github.com/linq2db/linq2db/blob/master/Directory.Build.props) set `Version` and `EFxVersion` properties to next version. Always use next minor version and change it to major only before release, if it should be new major version release

## Process

In general you should follow simple rules:

* Code style should match existing code
* There should be no compilation warnings (will fail CI builds)
* Do not add new features without tests
* Put a regression test in the fixture that owns the behaviour, or in a new fixture named for it (`Tests/Linq/<Area>/<Behaviour>Tests.cs`), with the issue in `[Test(Description = "<url>")]`. Do not add new `Issue<N>Tests.cs` fixtures or extend existing ones
* In new test code, put one call per line in a method chain, for both LINQ queries and assertions
* Avoid direct pushes to `master` and `release` branches
* To fix some issue or implement new feature create new branch and make pull request after you are ready to merge or create pull request as `work-in-progress` pull request. Merge your PR only after contributors' review.
* bugfix branches must use `issue/<issue_id>` naming format
* feature branches must use `feature/<issue_id_or_feature_name>` naming format
* If you do have repository write access, it is recommended to use central repository instead of fork
* Do not add new public classes, properties, methods without XML documentation on them
* Read issues and help users
* Do not EF :)

### Pull requests from outside contributors

These rules apply to every author without write access to the repository, whether it is their first pull request or not. Maintainers and contributors with write access are not bound by them.

**The contributor demonstrates understanding and verification; the maintainer then decides whether to review.** The description has to justify the change and demonstrate a deep understanding of the problem, and show that you have checked the change yourself. A change that only looks plausible is not enough, and a maintainer does not owe a review to a description that does not show this.

A contribution has to give the project more than it costs to review, integrate and maintain. Showing that is the contributor's job, not the maintainers'. This holds whether a change was written by hand or with AI tools: using AI is not the problem, unverified and disproportionate contributions are.

* **Issue first.** A pull request is accepted for an issue a maintainer has confirmed (labelled, commented on or opened). An issue and a fix opened on the same day by the same author are reviewed as the issue only.
* **The description must include:**
  * **Reproduction**: the smallest query or test that fails on `master`.
  * **Root cause**: the mechanism, in terms of this codebase: which code path produces the wrong result and why. Restating the symptom or the change is not a root cause, and a plausible change that does not remove the cause is not a fix.
  * **Why here**: why the change belongs at this layer, and which other paths or query shapes share the cause and how you checked them. Fix the class of the defect, not only the reported query: a fix that makes the reproduction pass and leaves the same defect next to it is incomplete.
  * **Tests**: a regression test that fails on `master` and passes with the change.
  * **Provider impact**: which providers the change can affect, and which of them you ran.
  * **Verification**: what you ran and what it showed: test names, providers, results before and after the change.
  * **AI assistance**: `none`, `assisted` (AI helped, you wrote and checked the result) or `generated` (most of the code, tests or description came from an AI tool), with the tools named. A fully AI-generated pull request must say so.
* **Only the change the issue needs.** No unrelated refactoring, renaming or reformatting.
* **You own the change.** Answer review questions and fix findings yourself, and help fix a regression it causes after the merge.
* **At most two open pull requests in this repository** per outside contributor at a time. Don't open new ones while earlier ones wait for your response.
* **Maintainers may close a pull request without a detailed review** when a required section is missing, when the description does not show understanding of the problem, when the author cannot explain the change, when AI use is evident but not disclosed, when the change costs more to review and maintain than it gives, or after 14 days without a response to review. Pull requests sent in bulk across many projects for the sake of activity are closed.

## Other Topics

### LINQPad Testing

To test LINQPad nuget you need to build it and add test nuget source to LINQPad, but because LINQPad expects driver to have tags, it cannot be file-based source.

1. Install local nuget server using [this guide](https://learn.microsoft.com/en-us/nuget/hosting-packages/nuget-server)
2. Build nugets using command `dotnet pack /p:Version=<version>`
3. Push built nugets to your custom nuget server using this command `dotnet nuget push .build/nugets/*.nupkg -s https://<your local nuget server addres>/nuget --skip-duplicate`. If will produce 406 error for some unsupported nugets - you need to remove them and rerun command
4. add your feed (`https://<your local nuget server addres>/nuget`) to LINQPad
