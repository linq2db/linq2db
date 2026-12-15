#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop sql2022 2>/dev/null
docker rm -f sql2022 2>/dev/null

# use pull to get latest layers (run will use cached layers)
docker pull linq2db/linq2db:mssql-2022
docker run -e ACCEPT_EULA=Y -e 'SA_PASSWORD=Password12!' -p 1422:1433 --name sql2022 -d linq2db/linq2db:mssql-2022

./wait.sh sql2022 "Recovery is complete" || exit 1

# create test databases
docker exec sql2022 /opt/mssql-tools18/bin/sqlcmd -No -S localhost -U sa -P 'Password12!' -Q "CREATE DATABASE TestData;"
docker exec sql2022 /opt/mssql-tools18/bin/sqlcmd -No -S localhost -U sa -P 'Password12!' -Q "CREATE DATABASE TestDataMS;"
