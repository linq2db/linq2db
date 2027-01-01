# app.config connection strings (linq2db.Compat)

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if an application keeps its connection strings in
`app.config` / `web.config` (`<connectionStrings>`, a `<linq2db>` section) and creates contexts by name.

- .NET Framework 4.7 or later: core `linq2db` reads `<connectionStrings>` and the `<linq2db>` section itself; nothing to add.
- .NET (Core, 5+), and since 6.7 also apps that target .NET Framework 4.6.2 (they get the `netstandard2.0` build):
  core `linq2db` reads no configuration file. Add `linq2db.Compat` (it brings
  `System.Configuration.ConfigurationManager`) and once at startup run the code below.
- Each `<add name=... connectionString=... providerName=...>` becomes a configuration: `new DataConnection("Name")`
  or `new DataOptions().UseConfiguration("Name")`. `providerName` is a linq2db provider name (`SqlServer`,
  `PostgreSQL`, ...) or an ADO.NET invariant name (`System.Data.SqlClient`, `Npgsql`, ...).
  `<linq2db defaultConfiguration="Name"/>` sets the one used by `new DataConnection()` when core `linq2db` reads the
  file itself. `DefaultSettings` set in code ignores it and `defaultDataProvider`
  ([linq2db#6570](https://github.com/linq2db/linq2db/issues/6570)), so set both first. It also ignores
  `<dataProviders>`: use `DataConnection.AddDataProvider`.
- Without a configuration file, register names in code: `DataConnection.AddOrSetConfiguration("Name", cs,
  ProviderName.SqlServer)`, or set `DataConnection.DefaultSettings` to your own `ILinqToDBSettings`.
- New code: prefer `DataOptions` built from your configuration source ([configuration.md](configuration.md)).

```xml
<configSections>
  <section name="linq2db" type="LinqToDB.Configuration.LinqToDBSection, linq2db.Compat" /> <!-- .NET Framework 4.7+: ", linq2db" -->
</configSections>
<linq2db defaultConfiguration="Main" />
<connectionStrings>
  <add name="Main" providerName="SqlServer" connectionString="Server=.;Database=Shop;Integrated Security=true" />
</connectionStrings>
```

```csharp
// not needed on .NET Framework 4.7+; namespaces LinqToDB.Data, LinqToDB.Configuration
var settings = LinqToDBSection.Instance;
DataConnection.DefaultConfiguration = settings?.DefaultConfiguration;
DataConnection.DefaultDataProvider  = settings?.DefaultDataProvider;
DataConnection.DefaultSettings      = settings;

using var db = new DataConnection("Main");
```
