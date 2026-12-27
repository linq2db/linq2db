#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop oracle11 2>/dev/null
docker rm -f oracle11 2>/dev/null

# use pull to get latest layers (run will use cached layers)
docker pull datagrip/oracle:11.2
docker run -d --name oracle11 -p 1521:1521 datagrip/oracle:11.2

./wait.sh oracle11 "Database ready to use" || exit 1

# create test database
docker cp oracle-setup.sql oracle11:/setup.sql
docker exec oracle11 sqlplus sys/oracle@localhost as sysdba @/setup.sql

# create test file
docker exec oracle11 mkdir /home/oracle
docker cp ../Oracle/bfile.txt oracle11:/home/oracle/bfile.txt
