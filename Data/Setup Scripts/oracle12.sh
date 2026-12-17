#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop oracle12 2>/dev/null
docker rm -f oracle12 2>/dev/null

# use pull to get latest layers (run will use cached layers)
docker pull datagrip/oracle:12.2.0.1-se2-directio
docker run -d --name oracle12 -e ORACLE_PWD=oracle -e ORACLE_SID=ORC12 -p 1522:1521 datagrip/oracle:12.2.0.1-se2-directio

./wait.sh oracle12 "DATABASE IS READY TO USE!" || exit 1

# create test file
docker cp ../Oracle/bfile.txt oracle12:/home/oracle/bfile.txt
