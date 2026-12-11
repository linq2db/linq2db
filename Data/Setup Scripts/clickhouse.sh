#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop clickhouse 2>/dev/null
docker rm -f clickhouse 2>/dev/null

# use pull to get latest layers (run will use cached layers)
docker pull clickhouse/clickhouse-server:latest
docker run -d --name clickhouse --ulimit nofile=262144:262144 -p 8123:8123 -p 9000:9000 -p 9004:9004 -p 9005:9005 -e CLICKHOUSE_USER=testuser -e CLICKHOUSE_PASSWORD=testuser clickhouse/clickhouse-server:latest

# update settings and restart server
docker exec clickhouse sed -i '0,/<\/default>/{s/<\/default>/<join_use_nulls>1<\/join_use_nulls><mutations_sync>1<\/mutations_sync><allow_experimental_object_type>1<\/allow_experimental_object_type><allow_experimental_geo_types>1<\/allow_experimental_geo_types><allow_experimental_json_type>1<\/allow_experimental_json_type><allow_experimental_correlated_subqueries>1<\/allow_experimental_correlated_subqueries><enable_analyzer>1<\/enable_analyzer><enable_materialized_cte>1<\/enable_materialized_cte><network_compression_method>LZ4<\/network_compression_method><\/default>/}' /etc/clickhouse-server/users.xml
docker restart clickhouse

echo pause to wait for ClickHouse startup completion
./wait.sh clickhouse "create new user" || exit 1
sleep 10

# create test databases for all providers
docker exec clickhouse clickhouse-client --multiquery --host 127.0.0.1 -u testuser --password testuser -q "CREATE DATABASE testdb1"
docker exec clickhouse clickhouse-client --multiquery --host 127.0.0.1 -u testuser --password testuser -q "CREATE DATABASE testdb2"
docker exec clickhouse clickhouse-client --multiquery --host 127.0.0.1 -u testuser --password testuser -q "CREATE DATABASE testdb3"
