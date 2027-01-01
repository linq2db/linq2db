#!/bin/bash

. "$(dirname "$0")/docker-pull.sh"

pull_image clickhouse/clickhouse-server:latest

# The image has no shell or sed, so the settings go in as a users.d file before the first start.
docker create --name clickhouse --ulimit nofile=262144:262144 -p 8123:8123 -p 9000:9000 -p 9004:9004 -p 9005:9005 -e CLICKHOUSE_USER=testuser -e CLICKHOUSE_PASSWORD=testuser clickhouse/clickhouse-server:latest

# network_compression_method - 26.9 defaults it to ZSTD(3), which Octonica.ClickHouseClient cannot
# read (LZ4 only). Drop once Octonica/ClickHouseClient#114 ships.
settings=$(mktemp)
cat > "$settings" <<'XML'
<clickhouse>
    <profiles>
        <default>
            <join_use_nulls>1</join_use_nulls>
            <mutations_sync>1</mutations_sync>
            <allow_experimental_object_type>1</allow_experimental_object_type>
            <allow_experimental_geo_types>1</allow_experimental_geo_types>
            <allow_experimental_json_type>1</allow_experimental_json_type>
            <allow_experimental_correlated_subqueries>1</allow_experimental_correlated_subqueries>
            <enable_analyzer>1</enable_analyzer>
            <enable_materialized_cte>1</enable_materialized_cte>
            <network_compression_method>LZ4</network_compression_method>
        </default>
    </profiles>
</clickhouse>
XML
chmod 644 "$settings"
docker cp "$settings" clickhouse:/etc/clickhouse-server/users.d/linq2db.xml
rm "$settings"

docker start clickhouse

docker ps -a

retries=0
until docker exec clickhouse clickhouse-client --host 127.0.0.1 -u testuser --password testuser -q "SELECT 1" > /dev/null 2>&1; do
    sleep 5
    retries=`expr $retries + 1`
    echo waiting for ClickHouse to start
    if [ $retries -gt 50 ]; then
        echo ClickHouse not started or takes too long to start
        docker logs clickhouse
        exit 1
    fi;
done

docker exec clickhouse clickhouse-client --multiquery --host 127.0.0.1 -u testuser --password testuser -q "CREATE DATABASE testdb1"
docker exec clickhouse clickhouse-client --multiquery --host 127.0.0.1 -u testuser --password testuser -q "CREATE DATABASE testdb2"
docker exec clickhouse clickhouse-client --multiquery --host 127.0.0.1 -u testuser --password testuser -q "CREATE DATABASE testdb3"
# pgsql interface unusable currently https://github.com/ClickHouse/ClickHouse/issues/18611
#docker exec clickhouse clickhouse-client --multiquery --host 127.0.0.1 -u testuser --password testuser -q "CREATE DATABASE testdb4"

docker logs clickhouse
