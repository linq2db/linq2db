#!/bin/bash
# Copied into the ydb container's /preinit.d by ydb.cmd / ydb.sh; local-ydb runs it before every start.
# With YDB_USE_IN_MEMORY_PDISKS the deploy config survives a container restart but the RAM disks it names
# don't, so a restarted container has no storage pools and fails every CREATE TABLE
# (https://github.com/ydb-platform/ydb/issues/17760). Emptying the working directory makes each start a
# fresh deploy with an empty database.
find "${YDB_WORKING_DIR:-/ydb_data}" -mindepth 1 -delete
