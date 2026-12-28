#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop pgsql95 2>/dev/null
docker rm -f pgsql95 2>/dev/null

# use pull to get latest layers (run will use cached layers)
docker pull postgres:9.5
# no -v /var/run/postgresql:/var/run/postgresql as in pgsql95.cmd: on a Linux host that is the host's
# own socket directory, and every pgsql container would share it
docker run -d --name pgsql95 -e 'POSTGRES_PASSWORD=Password12!' -p 5495:5432 postgres:9.5

./wait.sh pgsql95 "PostgreSQL init process complete" || exit 1

./pgsql-createdb.sh pgsql95
