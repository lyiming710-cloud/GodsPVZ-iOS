#!/usr/bin/env bash
set -euo pipefail

archive="$1"
expected="$2"
source_root="https://download.unitychina.cn/download_unity/c3ae09b9f03c/LinuxEditorInstaller"

# A resumed transfer must still produce the exact editor used by R28.
for file in Unity-2022.3.44f1.tar.xz Unity.tar.xz Unity-2022.3.44f1.tar.xz Unity.tar.xz; do
    if curl --fail --location --continue-at - --connect-timeout 20 --max-time 900 \
        --speed-limit 524288 --speed-time 60 --output "$archive" "$source_root/$file"; then
        break
    fi
done

[[ "$(stat -c %s "$archive")" = 3906640940 ]]
printf '%s  %s\n' "$expected" "$archive" | sha256sum --check
