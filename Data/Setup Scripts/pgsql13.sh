#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop pgsql13 2>/dev/null
docker rm -f pgsql13 2>/dev/null

# use pull to get latest layers (run will use cached layers)
docker pull postgres:13
# no -v /var/run/postgresql:/var/run/postgresql as in pgsql13.cmd: on a Linux host that is the host's
# own socket directory, and every pgsql container would share it
docker run -d --name pgsql13 -e 'POSTGRES_PASSWORD=Password12!' -p 5413:5432 postgres:13

./wait.sh pgsql13 "server started" || exit 1

./pgsql-createdb.sh pgsql13
