#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop mysql 2>/dev/null
docker rm -f mysql 2>/dev/null

# use pull to get latest layers (run will use cached layers)
docker pull mysql:latest
docker run -d --name mysql -e MYSQL_ROOT_PASSWORD=root -p 3306:3306 mysql:latest

./wait-err.sh mysql "3306  MySQL" || exit 1

# create test database
docker exec mysql mysql -e "CREATE DATABASE testdata DEFAULT CHARACTER SET utf8 COLLATE utf8_general_ci;" -uroot -proot
docker exec mysql mysql -e "CREATE DATABASE testdataconnector DEFAULT CHARACTER SET utf8 COLLATE utf8_general_ci;" -uroot -proot

# Suppress ERROR 3948 (42000)
docker exec mysql mysql -e "SET GLOBAL local_infile=1;" -uroot -proot
