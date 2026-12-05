#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop sybase 2>/dev/null
docker rm -f sybase 2>/dev/null

# use pull to get latest layers (run will use cached layers)
docker pull linq2db/linq2db:ase-16.1
docker run -d --name sybase -p 5000:5000 linq2db/linq2db:ase-16.1

./wait.sh sybase "SYBASE CONFIGURED" || exit 1
./wait-exit.sh sybase

docker start sybase
./wait-exit.sh sybase

docker start sybase
./wait.sh sybase "SYBASE STARTED" || exit 1
sleep 5
docker cp ase.sql sybase:/opt/sap/ase.sql
docker exec -e SYBASE=/opt/sap sybase bash -c ". /opt/sap/SYBASE.sh && /opt/sap/OCS-16_1/bin/isql -Usa -PmyPassword -SMYSYBASE -i/opt/sap/ase.sql"
