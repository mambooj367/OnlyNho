#!/usr/bin/env bash
# Build the 64-bit NSIS plug-in and package a self-contained Windows app.
set -eu
cd "$(dirname "$0")"
mkdir -p ../artifacts/installer
"${CXX:-x86_64-w64-mingw32-g++}" -std=c++17 -O3 -Wall -Wextra -Werror -static -shared -s \
  -fno-exceptions -fno-rtti -DUNICODE -D_UNICODE -D_WIN32_WINNT=0x0A00 \
  OnlyNhoUI.cpp -o ../artifacts/installer/OnlyNhoUI.dll -lgdiplus -lgdi32 -lcomctl32 -lmsimg32 -lole32 -luuid -lshlwapi
makensis -V3 -INPUTCHARSET UTF8 "$@" OnlyNho.nsi
