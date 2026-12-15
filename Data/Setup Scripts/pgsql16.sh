#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop pgsql16 2>/dev/null
docker rm -f pgsql16 2>/dev/null

# use pull to get latest layers (run will use cached layers)
docker pull postgres:16
# no -v /var/run/postgresql:/var/run/postgresql as in pgsql16.cmd: on a Linux host that is the host's
# own socket directory, and every pgsql container would share it
docker run -d --name pgsql16 -e 'POSTGRES_PASSWORD=Password12!' -p 5416:5432 postgres:16

./wait.sh pgsql16 "server started" || exit 1

./pgsql-createdb.sh pgsql16
