#!/usr/bin/env bash
# usage: wait-exit.sh <container>
# Waits until the container is no longer running.

tries=0
while [ "$(docker inspect -f '{{.State.Running}}' "$1" 2>/dev/null)" = true ]; do
    tries=$((tries + 1))
    if [ "$tries" -eq 100 ]; then
        tries=0
        echo "check failed 100 times"
    fi
    sleep 1
done
