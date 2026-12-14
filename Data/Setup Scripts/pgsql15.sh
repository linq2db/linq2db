#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop pgsql15 2>/dev/null
docker rm -f pgsql15 2>/dev/null

# use pull to get latest layers (run will use cached layers)
docker pull postgres:15
# no -v /var/run/postgresql:/var/run/postgresql as in pgsql15.cmd: on a Linux host that is the host's
# own socket directory, and every pgsql container would share it
docker run -d --name pgsql15 -e 'POSTGRES_PASSWORD=Password12!' -p 5415:5432 postgres:15

./wait.sh pgsql15 "server started" || exit 1

./pgsql-createdb.sh pgsql15
