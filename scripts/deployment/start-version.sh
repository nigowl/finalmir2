#!/usr/bin/env bash
set -euo pipefail
HERE="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
if [ -f "$HERE/Mir2.Server" ]; then APP="$HERE/Mir2.Server"
elif [ -f "$HERE/Mir2.Admin" ]; then APP="$HERE/Mir2.Admin"
else echo "未找到同目录的 Mir2.Server 或 Mir2.Admin。" >&2; exit 1
fi
VERSION="${MIR2_VERSION:-default}"
SELECTED=false
CHECK_DATA=false
APP_ARGS=()
while [ "$#" -gt 0 ]; do
  case "$1" in
    --data-version)
      [ "$#" -ge 2 ] || { echo "--data-version 缺少版本目录名。" >&2; exit 2; }
      VERSION="$2"; SELECTED=true; shift 2 ;;
    --data-version=*) VERSION="${1#*=}"; SELECTED=true; shift ;;
    --check-data) CHECK_DATA=true; shift ;;
    --) APP_ARGS+=(-- "$@"); break ;;
    *) APP_ARGS+=("$1"); shift ;;
  esac
done
# Bash 3.2的nounset会把空数组视为未定义；先安全还原为可为空的位置参数。
set -- ${APP_ARGS[@]+"${APP_ARGS[@]}"}
[[ "$VERSION" != . && "$VERSION" != .. && "$VERSION" != */* && "$VERSION" != *\\* ]] || {
  echo "玩法版本必须是单层目录名。" >&2; exit 2;
}
if [ "$SELECTED" = true ] || [ -n "${MIR2_VERSION:-}" ]; then
  DATA=""
  for candidate in "$HERE/../data/versions/$VERSION" "$HERE/../../data/versions/$VERSION"; do
    if [ -d "$candidate" ]; then DATA="$candidate"; break; fi
  done
  [ -n "$DATA" ] || { echo "玩法版本目录不存在：$VERSION" >&2; exit 1; }
  export MIR2_VERSION="$VERSION" MIR2_DATA_ROOT="$(cd -- "$DATA" && pwd -P)"
elif [ -z "${MIR2_DATA_ROOT:-}" ]; then
  DATA=""
  for candidate in "$HERE/../data/versions/$VERSION" "$HERE/../../data/versions/$VERSION"; do
    if [ -d "$candidate" ]; then DATA="$candidate"; break; fi
  done
  [ -n "$DATA" ] || { echo "玩法版本目录不存在，请用 --data-version 指定。" >&2; exit 1; }
  export MIR2_VERSION="$VERSION" MIR2_DATA_ROOT="$(cd -- "$DATA" && pwd -P)"
fi
if [ "$CHECK_DATA" = true ]; then
  [ -d "$MIR2_DATA_ROOT/world/Configs" ] && [ -f "$MIR2_DATA_ROOT/runtime/mir2.sqlite3" ] &&
    [ -f "$MIR2_DATA_ROOT/assets/import-report.json" ] || { echo "所选玩法版本不完整。" >&2; exit 1; }
  exit 0
fi
exec "$APP" "$@"
