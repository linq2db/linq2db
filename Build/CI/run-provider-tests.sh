#!/bin/bash
# Run one TFM's test suites for one provider leg, then free the binaries:
#   config -> local setup -> main suite (optional) -> EF.Core suite -> NHibernate suite (optional)
#   -> remove binaries
#
# Usage:
#   run-provider-tests.sh --tfm net11.0 --config sqlite.core \
#                         --setup mysql.local.sh --main true --retry false [--nhibernate false]
#
# The body of test-workflow-linux.yml's per-TFM loop, which GitHub cannot express: a matrix leg's
# steps are fixed at parse time and artifact downloads must be actions, so the workflow downloads
# per TFM and calls this per downloaded TFM. Exiting non-zero reproduces Azure's succeeded() guards,
# skipping the EF.Core suite and later TFMs while leaving the .trx already written.
#
# Every switch takes a value, --setup accepting an empty one, so matrix fields forward straight
# through: `shell: bash` runs under set -e, where a `[ -n "$x" ] && args+=(…)` guard aborts the step.
# Run from the leg root - the directory holding scripts/, configs/ and the downloaded <tfm>/.

set -u

tfm=
config=
setup=
run_main=false
run_nhibernate=false
retry=false

while [ $# -gt 0 ]; do
	case "$1" in
		--tfm)        tfm=$2;            shift 2 ;;
		--config)     config=$2;         shift 2 ;;
		--setup)      setup=$2;          shift 2 ;;
		--main)       run_main=$2;       shift 2 ;;
		--nhibernate) run_nhibernate=$2; shift 2 ;;
		--retry)      retry=$2;          shift 2 ;;
		*) echo "::error::run-provider-tests: unknown argument '$1'"; exit 2 ;;
	esac
done

for required in tfm config; do
	if [ -z "${!required}" ]; then
		echo "::error::run-provider-tests: --$required is required"
		exit 2
	fi
done

# A typo in a boolean would otherwise read as false and silently skip the main suite - the same
# class of quiet no-op an empty test matrix produces.
for boolean in run_main run_nhibernate retry; do
	case "${!boolean}" in
		true|false) ;;
		*) echo "::error::run-provider-tests: --${boolean/run_/} must be true or false, got '${!boolean}'"; exit 2 ;;
	esac
done

if [ ! -d "$tfm" ]; then
	echo "::error::run-provider-tests: '$tfm' does not exist - the binaries artifact was not downloaded"
	exit 2
fi

root=$(pwd)
results="$root/TestResults"
mkdir -p "$results"

# The config lands in the TFM root rather than beside the test app: TestConfiguration walks up from
# the assembly location to find UserDataProviders.json.
#
# Checked, because this script runs without set -e: an unnoticed failure here leaves the suite to
# fall back to DataProviders.json defaults and run a different provider set to a green finish.
if ! cp "configs/$config.json" "$tfm/UserDataProviders.json"; then
	echo "::error::run-provider-tests: could not stage configs/$config.json - the leg would test the wrong providers"
	exit 2
fi
echo ">>> config: configs/$config.json -> $tfm/UserDataProviders.json"

# Azure removes the TFM directory whether or not the suites passed, so the next TFM's download has
# the disk. Re-raise $? as captured at trap entry, not a variable: an `exit N` anywhere below would
# otherwise be reset to whatever that variable last held.
status=0
cleanup() {
	rc=$?
	rm -rf "$root/$tfm"
	exit $rc
}
trap cleanup EXIT

if [ -n "$setup" ]; then
	echo "::group::Setup $tfm ($setup)"
	# Checked separately from the run below so an absent script reads as a staging bug rather than a
	# provider one - the two get debugged in different places.
	if [ ! -f "scripts/$setup" ]; then
		echo "::error::run-provider-tests: scripts/$setup is not in the test-scripts artifact"
		exit 2
	fi
	chmod +x "scripts/$setup"

	# db2.provider.sh publishes the clidriver's PATH/LD_LIBRARY_PATH, which its native library needs.
	# Azure applies those to the *following* steps; here setup and suites share one step, so point
	# ci-setvar.sh at a private file and load it back.
	env_file="$root/.ci-env.$tfm"
	: > "$env_file"

	# Run from the main test app's directory: db2.provider.sh derives the TFM from $PWD and drops
	# the swapped-in native library beside the assembly.
	( cd "$tfm/main/x64" && GITHUB_ENV="$env_file" "$root/scripts/$setup" )
	status=$?
	echo "::endgroup::"
	if [ $status -ne 0 ]; then
		echo "::error::run-provider-tests: local setup script '$setup' failed for $tfm"
		exit $status
	fi

	while IFS= read -r line; do
		[ -z "$line" ] && continue
		export "${line%%=*}=${line#*=}"
		echo ">>> setup exported ${line%%=*}"
	done < "$env_file"
	rm -f "$env_file"
fi

# MTP's own failed-test retry, applied to the flaky legs (Access, Oracle) only.
retry_args=()
if [ "$retry" = true ]; then
	retry_args=(--retry-failed-tests 2 --retry-failed-tests-max-tests 5)
fi

run_suite() {
	local kind=$1 dll=$2
	local args=(
		"./$tfm/$kind/x64/$dll"
		--filter "TestCategory != SkipCI"
		--settings "./$tfm/$kind/x64/.runsettings"
		--report-trx --report-trx-filename "$tfm-$kind-x64.trx"
		--results-directory "$results"
		--hangdump --hangdump-timeout 5m
	)
	# Only the main suite retries as a whole, matching retryCountOnTaskFailure: 2 on the Azure
	# step - GitHub Actions has no step-level retry, so the loop lives here. It covers the crash
	# case that MTP's in-process retry cannot: a host that dies takes its results with it.
	local attempts=1
	if [ "$retry" = true ] && [ "$kind" = main ]; then attempts=3; fi

	local i=1
	while : ; do
		echo "::group::$kind suite, $tfm (attempt $i/$attempts)"
		dotnet "${args[@]}" "${retry_args[@]}"
		local rc=$?
		echo "::endgroup::"
		if [ $rc -eq 0 ] || [ $i -ge $attempts ]; then return $rc; fi
		echo "::warning::$kind suite failed for $tfm (attempt $i/$attempts), retrying"
		i=$(( i + 1 ))
	done
}

# The main suite is skipped on non-release runs for every TFM but the newest - see the pr_main flag
# in test-workflow-linux.yml. The EF.Core suite always runs, on every enabled TFM.
if [ "$run_main" = true ]; then
	run_suite main linq2db.Tests.dll
	status=$?
	if [ $status -ne 0 ]; then exit $status; fi
fi

run_suite efcore linq2db.EntityFrameworkCore.Tests.dll
status=$?
if [ $status -ne 0 ]; then exit $status; fi

# The NHibernate suite is built for net10.0 and .NET Framework only, so the caller enables it per TFM.
# Like Azure's succeeded() guard on its step, it runs only after the EF.Core suite passed.
if [ "$run_nhibernate" = true ]; then
	run_suite nhibernate linq2db.NHibernate.Tests.dll
	status=$?
fi

exit $status
