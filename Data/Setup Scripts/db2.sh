#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop db2 2>/dev/null
docker rm -f db2 2>/dev/null

# use pull to get latest layers (run will use cached layers)
docker pull icr.io/db2_community/db2:latest
docker run -d --name db2 --privileged -e LICENSE=accept -e 'DB2INST1_PASSWORD=Password12!' -e DBNAME=testdb -p 50000:50000 icr.io/db2_community/db2:latest

./wait.sh db2 "Setup has completed" || exit 1

# Patch the container's restart script to fix the docker-stop/start failure.
# See db2.cmd for the error chain and the IBM thread (DBI20187E).
docker exec db2 sed -i '/^if ! create_instance; then$/i [ -f /database/config/db2inst1/sqllib/adm/fencedid ] && chown root:db2iadm1 /database/config/db2inst1/sqllib/adm/fencedid' /var/db2_setup/lib/setup_db2_instance.sh

# AUTO_STMT_STATS (real-time statistics) makes the optimizer synchronously profile a table's stats
# during query compilation whenever they're missing/stale - our tests constantly create/drop small
# tables and immediately query them, so this fires on nearly every fresh table. Measured 3.7x slower
# with it on (confirmed via a controlled run: identical test counts, only this setting differed).
docker exec -u db2inst1 db2 bash -lc "db2 connect to testdb && db2 UPDATE DB CFG FOR testdb USING AUTO_STMT_STATS OFF"
