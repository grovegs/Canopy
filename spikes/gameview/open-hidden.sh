#!/bin/sh
# Starts the sample project in Play mode with no visible window. Usage: open-hidden.sh [LOG]
cd "$(dirname "$0")"
# Left behind when an Editor is killed in Play mode; Unity would stop at a "Recovering Scene Backups" dialog.
rm -rf Unity/Temp/__Backupscenes
osascript -l JavaScript hide-launch.js >/dev/null 2>&1 &
sleep 0.4
open -g -j -n -a "${UNITY_APP:-/Applications/Unity/Hub/Editor/6000.3.26f1/Unity.app}" --args \
  -projectPath "$PWD/Unity" -executeMethod SampleSetup.Play -canopyHidden -logFile "${1:-/tmp/canopy-unity.log}"
