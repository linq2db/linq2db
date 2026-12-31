#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1

# try to remove existing container
docker stop clickhouse 2>/dev/null
docker rm -f clickhouse 2>/dev/null

# use pull to get latest layers (create will use cached layers)
docker pull clickhouse/clickhouse-server:latest

# the image has no shell or sed, so the settings go in as a users.d file before the first start
docker create --name clickhouse --ulimit nofile=262144:262144 -p 8123:8123 -p 9000:9000 -p 9004:9004 -p 9005:9005 -e CLICKHOUSE_USER=testuser -e CLICKHOUSE_PASSWORD=testuser clickhouse/clickhouse-server:latest || exit 1
docker cp clickhouse-settings.xml clickhouse:/etc/clickhouse-server/users.d/linq2db.xml || exit 1
docker start clickhouse || exit 1

echo pause to wait for ClickHouse startup completion
until docker exec clickhouse clickhouse-client --host 127.0.0.1 -u testuser --password testuser -q "SELECT 1" >/dev/null 2>&1; do
    if [ "$(docker inspect -f '{{.State.Running}}' clickhouse 2>/dev/null)" != true ]; then
        echo "clickhouse is not running" >&2
        exit 1
    fi
    sleep 1
done

# create test databases for all providers
docker exec clickhouse clickhouse-client --multiquery --host 127.0.0.1 -u testuser --password testuser -q "CREATE DATABASE testdb1"
docker exec clickhouse clickhouse-client --multiquery --host 127.0.0.1 -u testuser --password testuser -q "CREATE DATABASE testdb2"
docker exec clickhouse clickhouse-client --multiquery --host 127.0.0.1 -u testuser --password testuser -q "CREATE DATABASE testdb3"
