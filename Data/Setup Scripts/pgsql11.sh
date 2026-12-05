#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop pgsql11 2>/dev/null
docker rm -f pgsql11 2>/dev/null

# use pull to get latest layers (run will use cached layers)
docker pull postgres:11
# no -v /var/run/postgresql:/var/run/postgresql as in pgsql11.cmd: on a Linux host that is the host's
# own socket directory, and every pgsql container would share it
docker run -d --name pgsql11 -e 'POSTGRES_PASSWORD=Password12!' -p 5411:5432 postgres:11

./wait.sh pgsql11 "server started" || exit 1

./pgsql-createdb.sh pgsql11
