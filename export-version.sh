#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
if [[ "${1:-}" == --help ]]; then
  echo "用法：./export-version.sh [版本名或版本目录] [新的输出目录]"
  echo "无参数时选择 data/versions 下的版本；导出清档模板，ZIP 每卷 1GiB，不修改源版本。"
  exit 0
fi
for tool in dotnet rsync zip unzip; do
  command -v "$tool" >/dev/null || { echo "缺少命令：$tool" >&2; exit 1; }
done
STAGE="$(mktemp -d "${TMPDIR:-/tmp}/mir2-export-build.XXXXXX")"
trap 'rm -rf -- "$STAGE"' EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
# 开发实例可能正从源码输出运行，导出工具也必须隔离构建。
mkdir -p "$STAGE/src" "$STAGE/scripts" "$STAGE/src/Server"
cp "$ROOT/VERSION" "$ROOT/Directory.Build.props" "$STAGE/"
for project in Game Shared; do
  rsync -a --exclude=bin/ --exclude=obj/ "$ROOT/src/$project/" "$STAGE/src/$project/"
done
cp "$ROOT/src/Server/SqliteDatabaseStorage.cs" "$STAGE/src/Server/"
rsync -a --exclude=bin/ --exclude=obj/ "$ROOT/scripts/VersionExport/" "$STAGE/scripts/VersionExport/"
(cd "$STAGE" && dotnet build scripts/VersionExport/VersionExport.csproj -c Release --nologo -v quiet --disable-build-servers)
MIR2_PROJECT_ROOT="$ROOT" dotnet "$STAGE/scripts/VersionExport/bin/Release/net8.0/VersionExport.dll" "$@"
