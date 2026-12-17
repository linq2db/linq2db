#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop sql2019 2>/dev/null
docker rm -f sql2019 2>/dev/null

# use pull to get latest layers (run will use cached layers)
# docker pull linq2db/linq2db:mssql-2019-fts
docker run -e ACCEPT_EULA=Y -e 'SA_PASSWORD=Password12!' -p 1419:1433 --name sql2019 -d linq2db/linq2db:mssql-2019-fts

./wait.sh sql2019 "Recovery is complete" || exit 1

# create test databases
docker exec sql2019 /opt/mssql-tools18/bin/sqlcmd -No -S localhost -U sa -P 'Password12!' -Q "CREATE DATABASE TestData;"
docker exec sql2019 /opt/mssql-tools18/bin/sqlcmd -No -S localhost -U sa -P 'Password12!' -Q "CREATE DATABASE TestDataMS;"

docker exec sql2019 /opt/mssql-tools18/bin/sqlcmd -No -S localhost -U sa -P 'Password12!' -Q "CREATE DATABASE Northwind;"
docker exec sql2019 /opt/mssql-tools18/bin/sqlcmd -No -S localhost -U sa -P 'Password12!' -Q "CREATE DATABASE NorthwindMS;"

docker cp "../Create Scripts/Northwind.sql" sql2019:/northwind.sql

docker exec sql2019 /opt/mssql-tools18/bin/sqlcmd -No -S localhost -U sa -P 'Password12!' -d Northwind -i /northwind.sql
docker exec sql2019 /opt/mssql-tools18/bin/sqlcmd -No -S localhost -U sa -P 'Password12!' -d NorthwindMS -i /northwind.sql
