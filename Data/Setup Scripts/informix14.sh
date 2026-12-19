#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop informix14 2>/dev/null
docker rm -f informix14 2>/dev/null

# Port 9089 conflicts with VMware Converter Service. Use 9189.

docker pull icr.io/informix/informix-developer-database:latest
docker run -d --name informix14 -e INIT_FILE=linq2db.sql -e LICENSE=ACCEPT -p 9189:9089 -p 9088:9088 icr.io/informix/informix-developer-database:latest

docker cp informix_init.sql informix14:/opt/ibm/config/linq2db.sql

./wait.sh informix14 "Informix container login information" || exit 1
