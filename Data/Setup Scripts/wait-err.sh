#!/usr/bin/env bash
# usage: wait-err.sh <container> <text>
# Waits until the container's log, stdout and stderr, contains <text>.
# Fails when the container stops without logging it: the text will not come.

tries=0
while :; do
    running="$(docker inspect -f '{{.State.Running}}' "$1" 2>/dev/null)"
    if docker logs "$1" 2>&1 | grep -qF -- "$2"; then
        exit 0
    fi
    if [ "$running" != true ]; then
        echo "$1 is not running and its log does not contain: $2" >&2
        exit 1
    fi
    tries=$((tries + 1))
    if [ "$tries" -eq 100 ]; then
        tries=0
        echo "check failed 100 times"
    fi
    sleep 1
done
