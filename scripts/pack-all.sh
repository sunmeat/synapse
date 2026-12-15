#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
python "$root/scripts/pack-all.py" "${1:-$root/artifacts}"
