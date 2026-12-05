#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop hana2 2>/dev/null
docker rm -f hana2 2>/dev/null

# use pull to get latest layers (run will use cached layers)
docker pull saplabs/hanaexpress:latest
docker run -h hxehost -d --name hana2 -p 39017:39017 saplabs/hanaexpress:latest --agree-to-sap-license --passwords-url file:///hana/password.json

docker cp hana-password.json hana2:/hana/password.json
docker exec hana2 sudo chmod 600 /hana/password.json
docker exec hana2 sudo chown 12000:79 /hana/password.json

./wait.sh hana2 "Startup finished" || exit 1

# the hdbsql shipped in the container, instead of hdbsql.exe from Redist/SapHana;
# a login shell, so hxeadm's profile sets up the HANA environment hdbsql needs
hdbsql() {
    docker exec -u hxeadm hana2 bash -lc '/usr/sap/HXE/HDB90/exe/hdbsql -n localhost:39017 -u SYSTEM -p Passw0rd "$@"' hdbsql "$@"
}

# create test schema
hdbsql "CREATE SCHEMA TESTDB" || exit 1
# clear memory limits
hdbsql "ALTER USER SYSTEM CLEAR PARAMETER STATEMENT MEMORY LIMIT"
# create linked server for FQN names testing
hdbsql "CREATE REMOTE SOURCE \"LINKED_DB\" ADAPTER \"hanaodbc\" CONFIGURATION 'DRIVER=libodbcHDB.so;ServerNode=127.0.0.1:39017;'"
hdbsql "CREATE CREDENTIAL FOR USER SYSTEM COMPONENT 'SAPHANAFEDERATION' PURPOSE 'LINKED_DB' TYPE 'PASSWORD' USING 'user=SYSTEM;password=Passw0rd'"

# free some memory (diserver ~300mb, webdispatcher ~500m), so we can run tests
hdbsql "ALTER SYSTEM ALTER CONFIGURATION ('daemon.ini','host','hxehost') UNSET ('diserver','instances') WITH RECONFIGURE"
hdbsql "ALTER SYSTEM ALTER CONFIGURATION ('daemon.ini','host','hxehost') SET ('webdispatcher','instances') = '0' WITH RECONFIGURE"
hdbsql "ALTER SYSTEM ALTER CONFIGURATION ('daemon.ini','host','hxehost') SET ('preprocessor','instances') = '0' WITH RECONFIGURE"
