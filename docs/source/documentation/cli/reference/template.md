---
title: "template command"
---
<!-- Generated from the options of the command by Tests/LinqToDB.CLI/CliReferenceDocsTests.cs, don't edit. -->

# template command

creates empty T4 template for scaffolding customization

<pre class="cli-help">dotnet linq2db template [-o output_template_file_path]</pre>

<a id="option-output"></a>

### \-\-output

relative or full path to generated sample template file (with file name)

- Short name: <code>\-o</code>
- Type: string

If target folder doesn't exists, it will be created.

## Examples

puts basic template file to current folder as file with name scaffold.tt

<pre class="cli-help">dotnet linq2db template</pre>

puts basic template file to c\:\\my\_project\\ folder as file with name context\_customization.tt

<pre class="cli-help">dotnet linq2db template -o c:\my_project\context_customization.tt</pre>
