#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop oracle19 2>/dev/null
docker rm -f oracle19 2>/dev/null

# use pull to get latest layers (run will use cached layers)
docker pull oracledb19c/oracle.19.3.0-ee:oracle19.3.0-ee
docker run -d --name oracle19 -e ORACLE_PWD=password -e ORACLE_SID=XE -p 1531:1521 oracledb19c/oracle.19.3.0-ee:oracle19.3.0-ee

./wait.sh oracle19 "DATABASE IS READY TO USE!" || exit 1

# create test database
docker cp oracle-setup.sql oracle19:/setup.sql
docker exec oracle19 sqlplus sys/password@ORCLPDB1 as sysdba @/setup.sql

# create test file
docker cp ../Oracle/bfile.txt oracle19:/home/oracle/bfile.txt
