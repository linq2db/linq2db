Contains database setup scripts for local testing

- `wait.cmd` : helper script to pause caller till specific string not found in docker logs. Accepts docker image name and string to look for
- `wait-err.cmd` : helper script to pause caller till specific string not found in docker error logs. Accepts docker container name and string to look for
- `wait-exit.cmd` : helper script to pause caller till specific docker container not stopped. Accepts docker container name and string to look for
- `clickhouse-settings.xml` : not a setup script - `clickhouse.cmd` / `clickhouse.sh` copy it into the ClickHouse container as its default-profile settings. Keep it in sync with `Build/Azure/scripts/clickhouse.sh`
- `ydb-preinit.sh` : not a setup script - `ydb.cmd` / `ydb.sh` copy it into the YDB container, where it empties the data directory before every start, so a restarted container comes up as a fresh, empty database instead of losing its in-memory storage. A container created by an older `ydb.cmd` / `ydb.sh` lacks it: run the script once more to recreate it

### Linux hosts

Every `.cmd` script below that runs a Linux image, except `all.cmd`, has a `.sh` counterpart next to it (`clickhouse.sh`, `pgsql17.sh`, ...) doing the same steps with plain `docker`, and so do the helpers (`wait.sh`, `wait-err.sh`, `wait-exit.sh`, `pgsql-createdb.sh`). They can be run from any directory. Differences from the `.cmd` versions:

- `wait.sh`, `wait-err.sh` and `pgsql-createdb.sh` fail instead of waiting forever when the container stops, and the calling script stops too;
- PostgreSQL containers don't mount `/var/run/postgresql` (on Linux it is the host's own socket directory, which every container would share);
- `saphana2.sh` runs the `hdbsql` shipped in the HANA container instead of `Redist/SapHana/hdbsql.exe`.

### Linux (WSL2) images

- `all.cmd` : Windows script to create or update docker containers with all the instances below
- `clickhouse.cmd` : Windows script to create or update docker container with ClickHouse instance
- `db2.cmd` : Windows script to create or update docker container with DB2 instance
- `firebird25.cmd` : Windows script to create or update docker container with FFirebird 2.5 instance
- `firebird30.cmd` : Windows script to create or update docker container with FFirebird 3.0 instance
- `firebird40.cmd` : Windows script to create or update docker container with FFirebird 4.0 instance
- `firebird50.cmd` : Windows script to create or update docker container with FFirebird 5.0 instance
- `informix14.cmd` : Windows script to create or update docker container with Informix instance
- `mariadb.cmd` : Windows script to create or update docker container with MariaDB instance
- `mysql.cmd` : Windows script to create or update docker container with latest MySQL 9.x instance
- `mysql57.cmd` : Windows script to create or update docker container with MySQL 5.7 instance
- `oracle11.cmd` : Windows script to create or update docker container with Oracle 11 instance
- `oracle12.cmd` : Windows script to create or update docker container with Oracle 12 instance
- `oracle18.cmd` : Windows script to create or update docker container with Oracle 18 instance
- `oracle19.cmd` : Windows script to create or update docker container with Oracle 19 instance
- `oracle21.cmd` : Windows script to create or update docker container with Oracle 21 instance
- `oracle23.cmd` : Windows script to create or update docker container with Oracle 23 instance
- `pgsql92.cmd` : Windows script to create or update docker container with PostgreSQL 9.2 instance
- `pgsql93.cmd` : Windows script to create or update docker container with PostgreSQL 9.3 instance
- `pgsql95.cmd` : Windows script to create or update docker container with PostgreSQL 9.5 instance
- `pgsql10.cmd` : Windows script to create or update docker container with PostgreSQL 10 instance
- `pgsql11.cmd` : Windows script to create or update docker container with PostgreSQL 11 instance
- `pgsql12.cmd` : Windows script to create or update docker container with PostgreSQL 12 instance
- `pgsql13.cmd` : Windows script to create or update docker container with PostgreSQL 13 instance
- `pgsql14.cmd` : Windows script to create or update docker container with PostgreSQL 14 instance
- `pgsql15.cmd` : Windows script to create or update docker container with PostgreSQL 15 instance
- `pgsql16.cmd` : Windows script to create or update docker container with PostgreSQL 16 instance
- `pgsql17.cmd` : Windows script to create or update docker container with PostgreSQL 17 instance
- `pgsql18.cmd` : Windows script to create or update docker container with PostgreSQL 18 instance
- `pgsql19.cmd` : Windows script to create or update docker container with PostgreSQL 19 instance
- `saphana2.cmd` : Windows script to create or update docker container with SAP HANA 2 instance
- `sqlserver2017.cmd` : Windows script to create or update docker container with SQL Server 2017 (Linux-based) instance
- `sqlserver2019.cmd` : Windows script to create or update docker container with SQL Server 2019 (Linux-based) instance (also creates databases for FTS test providers)
- `sqlserver2022.cmd` : Windows script to create or update docker container with SQL Server 2022 (Linux-based) instance
- `sqlserver2025.cmd` : Windows script to create or update docker container with SQL Server 2025 (Linux-based) instance (also creates databases for case-sensitive (`SqlServer.CS`, also used for SequentialAccess testing) and Contained test providers)
- `sybase-ase.cmd` : Windows script to create or update docker container with SAP ASE 16 instance
- `ydb.cmd` : Windows script to create or update docker container with YDB instance

### Windows images

Use of Windows-based images is not recommended as they probably will not work due to base image mismatch.

- `sqlserver2005-win.cmd` : Windows script to create or update docker container with SQL Server 2005 instance
- `sqlserver2016-win.cmd` : Windows script to create or update docker container with SQL Server 2016 instance
- `sqlserver2022-win.cmd` : Windows script to create or update docker container with SQL Server 2022 (Windows-based) instance
- `sqlserver2025-win.cmd` : Windows script to create or update docker container with SQL Server 2025 with FTS (Windows-based) instance (also creates databases for case-sensitive (`SqlServer.CS`, also used for SequentialAccess testing) and Contained test providers)
