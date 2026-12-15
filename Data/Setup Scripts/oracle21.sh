#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop oracle21 2>/dev/null
docker rm -f oracle21 2>/dev/null

# use pull to get latest layers (run will use cached layers)
docker pull container-registry.oracle.com/database/express:21.3.0-xe
docker run -d --name oracle21 -e ORACLE_PWD=password -p 1529:1521 container-registry.oracle.com/database/express:21.3.0-xe

./wait.sh oracle21 "DATABASE IS READY TO USE!" || exit 1

# create test database
docker cp oracle-setup.sql oracle21:/setup.sql
docker exec oracle21 sqlplus sys/password@XEPDB1 as sysdba @/setup.sql

# create test file
docker cp ../Oracle/bfile.txt oracle21:/home/oracle/bfile.txt
