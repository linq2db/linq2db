#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop mariadb 2>/dev/null
docker rm -f mariadb 2>/dev/null

# use pull to get latest layers (run will use cached layers)
docker pull mariadb:12
docker run -d --name mariadb -e MARIADB_ROOT_PASSWORD=root -e MARIADB_DATABASE=testdata -p 3316:3306 mariadb:12

./wait-err.sh mariadb "3306  mariadb.org" || exit 1
