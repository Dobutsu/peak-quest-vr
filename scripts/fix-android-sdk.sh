#!/usr/bin/env bash
# The Android cmdline-tools start scripts (sdkmanager, avdmanager...) break when the SDK path has a space: their
# DEFAULT_JVM_OPTS put $APP_HOME into -D... unquoted, and the eval that builds java's command line splits it
# ("Could not find or load main class Machine.Unity..." with Unity on the "Time Machine" disk). Unity runs
# `sdkmanager --list` while building, so the build fails. This quotes $APP_HOME there, as Gradle's own start scripts
# do; harmless for paths without spaces. Run once after installing the editor's Android module.
#   scripts/fix-android-sdk.sh [<editor dir>]   (default: the 6000.3.15f1 that build-apk.sh uses)
set -euo pipefail
editor="${1:-/Applications/Unity/Hub/Editor/6000.3.15f1}"
for bin in "$editor"/PlaybackEngines/AndroidPlayer/SDK/cmdline-tools/*/bin; do
    for f in "$bin"/*; do
        if grep -q "^DEFAULT_JVM_OPTS='.*=\$APP_HOME'$" "$f"; then
            sed -i '' "s|^DEFAULT_JVM_OPTS='\(.*\)=\$APP_HOME'\$|DEFAULT_JVM_OPTS='\1=\"\$APP_HOME\"'|" "$f"
            echo "quoted \$APP_HOME in $f"
        fi
    done
done
