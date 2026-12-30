#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"

unity=$1
project=$2
output=$3
port=47123
mkdir -p "$output"
export UNITY_DONOTSTARTBUGREPORTER=1 CANOPY_TRY_PORT=$port CANOPY_TRY_TICK=signal CANOPY_TRY_SECONDS="${CANOPY_TRY_SECONDS:-6}" CANOPY_TRY_RESULT="$output/result.txt"

for size in 1600x1200 1178x2556; do
  for mode in off shared; do
    python3 receive.py "$port" "$output/$size.nv12" &
    receiver=$!
    CANOPY_TRY_SIZE=$size CANOPY_TRY_MODE=$mode "$unity" -projectPath "$project" -canopyHidden -executeMethod SharedPicturesTry.Run -logFile "$output/$size-$mode.log" </dev/null || true
    kill "$receiver" 2>/dev/null || true
    wait "$receiver" 2>/dev/null || true
  done
done

cat "$output/result.txt"
