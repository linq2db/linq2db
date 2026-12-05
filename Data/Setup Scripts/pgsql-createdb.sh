#!/usr/bin/env bash
# usage: pgsql-createdb.sh <container>
# Creates the testdata database, retrying until the server accepts it.

tries=0
while :; do
    # try to create test database
    docker exec "$1" psql -U postgres -c "create database testdata" >/dev/null 2>&1
    if docker exec "$1" psql -U postgres -c '\l' 2>/dev/null | grep -qF testdata; then
        exit 0
    fi
    if [ "$(docker inspect -f '{{.State.Running}}' "$1" 2>/dev/null)" != true ]; then
        echo "$1 is not running, testdata not created" >&2
        exit 1
    fi
    tries=$((tries + 1))
    if [ "$tries" -eq 100 ]; then
        tries=0
        echo "check failed 100 times"
    fi
    sleep 1
done
