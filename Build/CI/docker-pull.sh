# Image pull with a bounded retry.
#
# Sourced, not executed:  . "$(dirname "$0")/docker-pull.sh"
#
# `docker run` pulls on demand without a retry and the setup scripts don't check its exit code, so
# after a registry timeout they waited minutes for a container that was never created.
pull_image() {
	local image=$1
	local attempt
	for attempt in 1 2 3 4 5; do
		if [ $attempt -gt 1 ]; then
			sleep $(((attempt - 1) * 15))
		fi
		docker pull "$image" && return 0
		echo ">>> failed to pull $image (attempt $attempt/5)"
	done
	exit 1
}
