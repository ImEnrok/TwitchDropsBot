#!/bin/sh
set -eu

APP_UID="${APP_UID:-1654}"
APP_GID="${APP_GID:-$APP_UID}"

if [ "$(id -u)" = "0" ]; then
    mkdir -p /app/Configuration /app/logs
    chown -R "$APP_UID:$APP_GID" /app/Configuration /app/logs 2>/dev/null || true

    if command -v setpriv >/dev/null 2>&1; then
        exec setpriv --reuid="$APP_UID" --regid="$APP_GID" --clear-groups -- "$0" "$@"
    fi

    echo "docker-entrypoint: setpriv not found, running as root" >&2
fi

if [ "$#" -eq 0 ] || [ "${1#-}" != "$1" ]; then
    set -- dotnet TwitchDropsBot.Console.dll "$@"
fi

exec "$@"
