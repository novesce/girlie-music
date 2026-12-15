#!/usr/bin/env bash
# Run the Apple page adapters against simulated responses, without an account.
set -euo pipefail
cd "$(dirname -- "$0")"
exec node --test *.test.mjs
