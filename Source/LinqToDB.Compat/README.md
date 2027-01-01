# LINQ to DB Compat

**linq2db.Compat** is an additional package that ensures compatibility of **linq2db** with applications using configuration via `System.Configuration.ConfigurationManager` (classic `app.config`/`web.config`).

## 📦 Installation

You can install the package via NuGet:

### Using NuGet Package Manager Console:
```sh
Install-Package linq2db.Compat
```

### Using .NET CLI:
```sh
dotnet add package linq2db.Compat
```

### Using PackageReference in `csproj`:
Add the following line inside the `<ItemGroup>` section of your `.csproj` file:
```xml
<PackageReference Include="linq2db.Compat" Version="*" />
```

## 🚀 Usage

This package allows using connection settings from `System.Configuration.ConfigurationManager`. It is needed on .NET and, since linq2db 6.7, by applications that target .NET Framework 4.6.2. On .NET Framework 4.7 or later linq2db reads the configuration file itself.

To initialize linq2db with settings from `app.config` or `web.config`, add the following code at application startup:

```csharp
using LinqToDB.Configuration;
using LinqToDB.Data;

var settings = LinqToDBSection.Instance;

// DefaultSettings doesn't apply these two (https://github.com/linq2db/linq2db/issues/6570), so set them first
DataConnection.DefaultConfiguration = settings?.DefaultConfiguration;
DataConnection.DefaultDataProvider  = settings?.DefaultDataProvider;

DataConnection.DefaultSettings      = settings;
```

Providers listed in the `dataProviders` element are not registered this way; register them with `DataConnection.AddDataProvider`.

If the configuration file has a `linq2db` section, its type must name `linq2db.Compat`, as in the example below. Only applications that target .NET Framework 4.7 or later can name `linq2db` instead.

### 📌 Example `app.config`:

```xml
<configuration>
  <configSections>
    <section name="linq2db" type="LinqToDB.Configuration.LinqToDBSection, linq2db.Compat" />
  </configSections>
  
  <linq2db defaultConfiguration="DefaultConnection" />
  
  <connectionStrings>
    <add name="DefaultConnection" connectionString="Data Source=.;Initial Catalog=MyDatabase;Integrated Security=True" providerName="System.Data.SqlClient" />
    <add name="SecondaryConnection" connectionString="Data Source=remote_server;Initial Catalog=OtherDatabase;User Id=user;Password=pass;" providerName="System.Data.SqlClient" />
  </connectionStrings>
</configuration>
```

## 🎯 Compatibility

This package is designed to support applications using `System.Configuration.ConfigurationManager` for linq2db configuration (classic `app.config`/`web.config`).

## 📜 License

This project is distributed under the [MIT](https://github.com/linq2db/linq2db/blob/master/MIT-LICENSE.txt) license.
