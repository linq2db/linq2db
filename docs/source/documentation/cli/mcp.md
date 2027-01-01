---
title: MCP server
---

# MCP server for AI agents

`dotnet linq2db mcp` runs a server for the [Model Context Protocol](https://modelcontextprotocol.io/). It lets an AI agent look at your database while it works on your code: check the schema before it writes a query, or look at real data to explain a bug.

The agent sends only SQL and the name of a profile. Connection strings and passwords stay in your configuration, and the agent can't read or change them through the server.

## Set it up

1. Save the name and password of a database user that can only read in the [credential store](credentials.md). The command asks for the password:

   ```sh
   dotnet linq2db credentials set --credentials linq2db/shop/reader --user reader
   ```

2. Create a configuration file with a connection, as described in [Set up a connection](query.md#set-up-a-connection):

   ```sh
   dotnet linq2db config-init --config C:\mcp\shop.json --provider PostgreSQL --connection-string-env SHOP_CONNECTION --credentials linq2db/shop/reader
   ```

3. Register the server in your agent. The name of the file and of the top-level key depend on the agent; many use `mcpServers`. `dotnet-linq2db` is the program of a global installation. For a [local tool](index.md#install), use `"command": "dotnet"`, put `"linq2db"` before `"mcp"` in `args`, and let the agent start the server in a folder of the repository:

   ```json
   {
     "mcpServers": {
       "shop-database": {
         "command": "dotnet-linq2db",
         "args": [ "mcp", "--config", "C:\\mcp\\shop.json" ],
         "env": { "SHOP_CONNECTION": "Host=localhost;Database=shop;Username={0};Password={1}" }
       }
     }
   }
   ```

   The server puts the saved user and password in the places of `{0}` and `{1}`.

4. Ask the agent which databases it can see. It should call `linq2db_info` and answer with your profile.

> [!NOTE]
> An agent can start the server with only a few environment variables. Pass the ones that your configuration needs in `env`. If you moved the [local credential store](credentials.md#where-passwords-are-stored) with `XDG_CONFIG_HOME` or `LINQ2DB_CREDENTIALS_DIR`, pass that variable too.

> [!IMPORTANT]
> An agent can usually read the file with its own settings, so don't put a password in `env`.

## Tools

| Tool | What it does |
| --- | --- |
| `linq2db_info` | Lists the profiles, databases, SQL dialects and limits. Never returns connection strings or passwords. |
| `linq2db_schema` | Returns tables, views, columns and keys. |
| `linq2db_query` | Runs one read-only statement, with the same [check](query.md#what-counts-as-read-only) as `query`. |
| `linq2db_execute` | Runs one statement that can change data. Not available by default. |
| `linq2db_skill` | Returns the full usage guide for agents. |

## Keep it safe

- **Use a database account that can only read.** The read-only check prevents mistakes, but it isn't a security boundary.
- **Think twice about `linq2db_execute`.** It needs both the `--enable-execute-tool` option when the server starts and `"enableExecute": true` in the profile. Turn it on for a development database only, and let your agent ask before each call.
- **Protect the configuration file.** The server reads the profiles in it again for every call; only a change of the `mcp` section needs a restart. Whoever can write to the file decides which databases the agent reaches.

## Describe your database

The optional `mcp` section tells the agent what the server is for. A `description` of a profile is a good place for hints:

```json
{
  "mcp": {
    "title": "Shop database",
    "description": "Products, customers and orders of the web shop.",
    "instructions": "Use this server for questions about shop data. Read the schema before you write a query."
  },
  "default": {
    "description": "Production copy, refreshed every night. Orders.Status: 0 new, 1 shipped, 2 cancelled.",
    "provider": "PostgreSQL",
    "connectionStringEnv": "SHOP_CONNECTION",
    "credentials": "linq2db/shop/reader"
  }
}
```

`title` and `description` replace the built-in ones. `instructions` are added to them. `config-init` keeps this section, but doesn't create it.

For unrelated projects, register the server several times, each with its own file. The agent then sees clearly which database belongs to which project.

## Size of the answers

- An answer is limited to 8 MiB. Change it with `--max-response-bytes` or with `maxResponseBytes` in the `mcp` section.
- A result of a query that is too large is cut after a complete row, and the agent is told so. A schema that is too large is an error; the agent has to filter it.
- The number of rows is limited by `maxRows` of the profile, 1,000 by default. The agent can ask for another limit in a call, and `0` removes it, so this setting doesn't keep data from the agent.
- Results are `json-table` or `json`. If your profile has `"output": "csv"`, change it, or the agent has to ask for another format in every call.

## Agents without MCP

An agent that can run commands can use [`query` and `schema`](query.md) directly. `dotnet linq2db skill` prints instructions for it in Markdown. Save them where your agent looks for skills, for example:

```sh
dotnet linq2db skill > .agents/skills/linq2db-cli/SKILL.md
```

The folder has to exist. In Windows PowerShell 5.1, `>` writes UTF-16; use `dotnet linq2db skill | Out-File -Encoding utf8 <file>` there. Run the command again after an update of the tool.
