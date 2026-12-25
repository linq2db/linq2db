#!/bin/bash
# Starts the databases the documentation samples run on, all at once, and writes their connection strings
# to the file named by the argument, as docs/samples/Generator expects them after --live. SQLite and
# DuckDB run in the generator's process and need nothing here.
#
#   Build/CI/docs-sample-databases.sh databases.json

config=${1:?name the file for the connection strings}
ci=$(dirname "$0")

. "$ci/docker-liveness.sh"
. "$ci/docker-pull.sh"
. "$ci/../Azure/scripts/mssql-wait.sh"

# wait_for <container> <attempts, 3 seconds apart> <command>
wait_for() {
	local container=$1 attempts=$2
	shift 2
	until "$@" > /dev/null 2>&1; do
		require_running "$container"
		attempts=$((attempts - 1))
		if [ $attempts -le 0 ]; then
			echo ">>> $container takes too long to start"
			docker logs "$container" 2>&1 | tail -50
			exit 1
		fi
		sleep 3
	done
	echo ">>> $container is ready"
}

start_sqlserver() {
	local image=linq2db/linq2db:mssql-2025
	pull_image $image
	docker run -d --name sqlserver -h sqlserver -e ACCEPT_EULA=Y -e 'SA_PASSWORD=Password12!' -p 1433:1433 $image
	wait_or_recreate sqlserver 1433 $image || exit 1
	docker exec sqlserver /opt/mssql-tools18/bin/sqlcmd -b -No -S localhost -U sa -P 'Password12!' -Q 'CREATE DATABASE samples' || exit 1
}

start_postgresql() {
	pull_image postgres:19
	docker run -d --name postgresql -e 'POSTGRES_PASSWORD=Password12!' -e POSTGRES_DB=samples -p 5432:5432 postgres:19
	# over TCP: the server of the image's setup phase listens on a socket only
	wait_for postgresql 60 docker exec -e 'PGPASSWORD=Password12!' postgresql psql -h 127.0.0.1 -U postgres -d samples -c 'select 1'
}

start_mysql() {
	pull_image mysql:latest
	docker run -d --name mysql -e MYSQL_ROOT_PASSWORD=root -e MYSQL_DATABASE=samples -p 3306:3306 mysql:latest
	wait_for mysql 90 docker exec mysql mysql --protocol TCP -uroot -proot -e 'select 1' samples
}

start_oracle() {
	local image=container-registry.oracle.com/database/free:23.2.0.0
	pull_image $image
	docker run -d --name oracle -e ORACLE_PWD=oracle -p 1521:1521 $image
	wait_for oracle 600 bash -c "docker logs oracle 2>&1 | grep -q 'DATABASE IS READY TO USE!'"
}

start_firebird() {
	pull_image firebirdsql/firebird:5
	docker run -d --name firebird -e FIREBIRD_ROOT_PASSWORD=masterkey -e FIREBIRD_DATABASE=samples.fdb -e FIREBIRD_USE_LEGACY_AUTH=true -e FIREBIRD_DATABASE_DEFAULT_CHARSET=UTF8 -p 3050:3050 firebirdsql/firebird:5
	wait_for firebird 60 docker exec firebird /opt/firebird/bin/isql -u SYSDBA -p masterkey /var/lib/firebird/data/samples.fdb -q -i /dev/null
}

start_clickhouse() {
	pull_image clickhouse/clickhouse-server:latest
	docker create --name clickhouse --ulimit nofile=262144:262144 -e CLICKHOUSE_USER=samples -e CLICKHOUSE_PASSWORD=samples -e CLICKHOUSE_DB=samples -p 8123:8123 clickhouse/clickhouse-server:latest

	# standard NULLs in outer joins, and a DELETE or UPDATE that has finished when the call returns
	local settings
	settings=$(mktemp)
	cat > "$settings" <<'XML'
<clickhouse>
    <profiles>
        <default>
            <join_use_nulls>1</join_use_nulls>
            <mutations_sync>1</mutations_sync>
        </default>
    </profiles>
</clickhouse>
XML
	chmod 644 "$settings"
	docker cp "$settings" clickhouse:/etc/clickhouse-server/users.d/samples.xml
	rm "$settings"

	docker start clickhouse
	wait_for clickhouse 60 docker exec clickhouse clickhouse-client --host 127.0.0.1 -u samples --password samples -d samples -q 'SELECT 1'
}

# the hosted image can have its own server on the port
sudo systemctl stop mysql 2> /dev/null

declare -A jobs
for database in sqlserver postgresql mysql oracle firebird clickhouse; do
	"start_$database" &
	jobs[$database]=$!
done

failed=0
for database in "${!jobs[@]}"; do
	if ! wait "${jobs[$database]}"; then
		echo ">>> $database failed to start"
		failed=1
	fi
done

docker ps -a
free -m
[ $failed = 0 ] || exit 1

# one can have died while the others were starting
for database in "${!jobs[@]}"; do
	require_running "$database"
done

cat > "$config" <<'JSON'
{
  "sqlserver": "Server=localhost,1433;Database=samples;User Id=sa;Password=Password12!;Encrypt=true;TrustServerCertificate=true",
  "postgresql": "Host=localhost;Port=5432;Database=samples;Username=postgres;Password=Password12!",
  "mysql": "Server=localhost;Port=3306;Database=samples;Uid=root;Pwd=root;AllowPublicKeyRetrieval=true",
  "oracle": "Data Source=localhost:1521/FREEPDB1;User Id=system;Password=oracle",
  "firebird": "DataSource=localhost;Port=3050;Database=/var/lib/firebird/data/samples.fdb;User Id=SYSDBA;Password=masterkey;Charset=UTF8",
  "clickhouse": "Host=localhost;Port=8123;Database=samples;Username=samples;Password=samples"
}
JSON
