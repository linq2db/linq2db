---
title: Credentials
---

# Store database credentials

[`query`, `execute`, `schema`](query.md) and the [MCP server](mcp.md) can take the user name and password from a credential store, so they are neither in the configuration file nor in the command history. (`scaffold` takes a complete connection string and doesn't use the store.)

## Quick start

1. Save the user and password. The command asks for the password:

   ```sh
   dotnet linq2db credentials set --credentials linq2db/shop/production --user app_reader
   ```

2. Name the record in the profile, and mark the places of the user and password in the connection string with `{0}` and `{1}`:

   ```json
   {
     "default": {
       "provider": "PostgreSQL",
       "connectionString": "Host=db;Database=shop;Username={0};Password={1}",
       "credentials": "linq2db/shop/production"
     }
   }
   ```

3. Use the profile as usual:

   ```sh
   dotnet linq2db query --config db.json --sql "SELECT COUNT(*) AS total FROM Orders"
   ```

The name of a record starts with `linq2db/`; the rest is up to you. A profile with `credentials` can't also have `user`, `userEnv`, `password` or `passwordEnv`.

The values are put into the connection string as they are. If a password can contain `;` or `=`, quote the placeholder in the way the database client supports, for example `Password='{1}'`. The password then can't contain that quote character.

## Where passwords are stored

| System | Default store |
| --- | --- |
| Windows | Windows Credential Manager |
| Linux, macOS | An encrypted file of the tool, the *local store* |

Both belong to your user account. A server that runs under another account can't read your records. Neither one protects a password from programs that run as you.

The local store is in `~/.config/linq2db`, or in `$XDG_CONFIG_HOME/linq2db` if that variable is set. On Windows it is in `%LOCALAPPDATA%\linq2db`. `LINQ2DB_CREDENTIALS_DIR` moves it elsewhere: set it to an absolute path, on Windows to one inside your user profile.

The key is in a separate file in the same folder, and the store needs both files. On Linux and macOS, anyone with a copy of both can read the passwords, so don't commit or share them, and keep them out of shared backups and container images.

To use another store, set `credentialsCli` in the profile, or `--credentials-cli` on the command line:

| Value | Store |
| --- | --- |
| `@local` | The local store, also available on Windows |
| `@credential-manager` | Windows Credential Manager |
| `@keyring` | The keyring of a Linux desktop (GNOME Keyring, KWallet) |
| `@gpg` | [`pass`](https://www.passwordstore.org/), one GPG-encrypted file per password; also works on servers and over SSH |
| `@vault` | HashiCorp Vault, through its command-line client |
| `"program arguments"` | [Any other store](#other-stores), through a program of yours |

`@keyring` (Linux only), `@gpg` and `@vault` are shell scripts for Linux and macOS. They don't work on Windows, and have to be created once. This command creates the script and saves the choice in the `default` profile:

```sh
dotnet linq2db credentials cli init --store gpg --config db.json
```

## Manage records

```sh
dotnet linq2db credentials list
dotnet linq2db credentials remove --credentials linq2db/shop/production
dotnet linq2db credentials clear
```

- `list` shows names and users, never passwords.
- `set` replaces a record that exists.
- `clear` removes all `linq2db/` records after a confirmation.
- With `--config db.json --profile test`, the commands use the store of that profile, and `set` and `remove` use its record.
- Every command prints the store it uses to the error output, also when it succeeds. Check the exit code to detect an error.

When you change the store, the records don't move. Save them again with `credentials set`, and remove the old ones with `credentials remove --credentials-cli <old store> --credentials <record>`.

> [!NOTE]
> Before 6.7, `--profile <name>` was the name of the record. Use `--credentials linq2db/<name>` instead.

## Windows Credential Manager

`--credentials` also reads ordinary generic credentials, for example ones you created with `cmdkey`. It asks for the password when `/pass` has no value:

```sh
cmdkey /generic:"linq2db/shop/production" /user:"DOMAIN\ServiceAccount" /pass
```

## Other stores

The tool can start a program of yours to read and write records, which connects any other store: 1Password, Azure Key Vault, AWS Secrets Manager, Bitwarden or an internal service.

```json
{
  "default": { "credentialsCli": "/opt/tools/credentials-helper --vault shop" }
}
```

The [credentials CLI specification](https://github.com/linq2db/linq2db/blob/master/Source/LinqToDB.CLI/CREDENTIALS-CLI.md) describes the protocol and has short examples for popular stores.

> [!WARNING]
> The program in `credentialsCli` runs as you. Treat a configuration file from someone else like a script: read it before you use it.
