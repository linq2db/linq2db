#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop sql2025 2>/dev/null
docker rm -f sql2025 2>/dev/null

# use pull to get latest layers (run will use cached layers)
docker pull linq2db/linq2db:mssql-2025
docker run -e ACCEPT_EULA=Y -e 'SA_PASSWORD=Password12!' -p 1425:1433 --name sql2025 -d linq2db/linq2db:mssql-2025

./wait.sh sql2025 "Recovery is complete" || exit 1

# create test databases
docker exec sql2025 /opt/mssql-tools18/bin/sqlcmd -No -S localhost -U sa -P 'Password12!' -Q "CREATE DATABASE TestData;"
docker exec sql2025 /opt/mssql-tools18/bin/sqlcmd -No -S localhost -U sa -P 'Password12!' -Q "CREATE DATABASE TestDataMS;"

# SqlServer.CS: case-sensitive data and catalog
docker exec sql2025 /opt/mssql-tools18/bin/sqlcmd -No -S localhost -U sa -P 'Password12!' -Q "CREATE DATABASE TestDataCS COLLATE Latin1_General_CS_AS;"
docker exec sql2025 /opt/mssql-tools18/bin/sqlcmd -No -S localhost -U sa -P 'Password12!' -Q "CREATE DATABASE TestDataMSCS COLLATE Latin1_General_CS_AS;"

# SqlServer.Contained: case-sensitive data, case-insensitive catalog
docker exec sql2025 /opt/mssql-tools18/bin/sqlcmd -No -S localhost -U sa -P 'Password12!' -Q "sp_configure 'contained database authentication', 1;"
docker exec sql2025 /opt/mssql-tools18/bin/sqlcmd -No -S localhost -U sa -P 'Password12!' -Q "RECONFIGURE;"
docker exec sql2025 /opt/mssql-tools18/bin/sqlcmd -No -S localhost -U sa -P 'Password12!' -Q "CREATE DATABASE TestDataContained CONTAINMENT = PARTIAL COLLATE Latin1_General_CS_AS;"
docker exec sql2025 /opt/mssql-tools18/bin/sqlcmd -No -S localhost -U sa -P 'Password12!' -Q "CREATE DATABASE TestDataMSContained CONTAINMENT = PARTIAL COLLATE Latin1_General_CS_AS;"
