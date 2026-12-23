ECHO OFF

REM try to remove existing container
docker stop clickhouse
docker rm -f clickhouse

REM use pull to get latest layers (run will use cached layers)
docker pull clickhouse/clickhouse-server:latest
docker run -d --name clickhouse --ulimit nofile=262144:262144 -p 8123:8123 -p 9000:9000 -p 9004:9004 -p 9005:9005 -e CLICKHOUSE_USER=testuser -e CLICKHOUSE_PASSWORD=testuser clickhouse/clickhouse-server:latest

REM the image has no shell or sed, so the settings go in as a users.d file
docker cp clickhouse-settings.xml clickhouse:/etc/clickhouse-server/users.d/linq2db.xml
docker restart clickhouse

ECHO pause to wait for ClickHouse startup completion
call wait-err clickhouse "create new user"
timeout 10

REM create test databases for all providers
docker exec clickhouse clickhouse-client --multiquery --host 127.0.0.1 -u testuser --password testuser -q "CREATE DATABASE testdb1"
docker exec clickhouse clickhouse-client --multiquery --host 127.0.0.1 -u testuser --password testuser -q "CREATE DATABASE testdb2"
docker exec clickhouse clickhouse-client --multiquery --host 127.0.0.1 -u testuser --password testuser -q "CREATE DATABASE testdb3"

