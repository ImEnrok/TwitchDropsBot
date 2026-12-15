# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

COPY ["TwitchDropsBot.Console/TwitchDropsBot.Console.csproj", "TwitchDropsBot.Console/"]
COPY ["TwitchDropsBot.Core/TwitchDropsBot.Core.csproj", "TwitchDropsBot.Core/"]
RUN dotnet restore "TwitchDropsBot.Console/TwitchDropsBot.Console.csproj"

COPY . .
WORKDIR "/src/TwitchDropsBot.Console"
RUN dotnet build "TwitchDropsBot.Console.csproj" -c "$BUILD_CONFIGURATION" -o /app/build --no-restore

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "TwitchDropsBot.Console.csproj" -c "$BUILD_CONFIGURATION" -o /app/publish /p:UseAppHost=false --no-restore

FROM mcr.microsoft.com/dotnet/runtime:8.0 AS final

# libmsquic (HTTP/3 for Kick) from the Microsoft Debian 12 repository.
RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates curl gnupg \
    && curl -fsSL https://packages.microsoft.com/config/debian/12/packages-microsoft-prod.deb -o /tmp/packages-microsoft-prod.deb \
    && dpkg -i /tmp/packages-microsoft-prod.deb \
    && rm -f /tmp/packages-microsoft-prod.deb \
    && apt-get update \
    && apt-get install -y --no-install-recommends \
        chromium \
        findutils \
        fonts-liberation \
        libmsquic \
        tini \
        util-linux \
    && rm -rf /var/lib/apt/lists/*

ARG APP_UID=1654
ARG APP_GID=1654
ENV APP_UID=$APP_UID \
    APP_GID=$APP_GID \
    INSIDE_DOCKER=true \
    PUPPETEER_EXECUTABLE_PATH=/usr/bin/chromium \
    HOME=/app \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1

WORKDIR /app
COPY --from=publish /app/publish .
COPY docker-entrypoint.sh /app/docker-entrypoint.sh
RUN chmod +x /app/docker-entrypoint.sh \
    && mkdir -p /app/Configuration /app/logs \
    && chown -R "$APP_UID:$APP_GID" /app

VOLUME ["/app/Configuration", "/app/logs"]

HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --retries=3 \
    CMD test -s /app/logs/status.json && [ $(( $(date +%s) - $(stat -c %Y /app/logs/status.json) )) -lt 300 ] || exit 1

ENTRYPOINT ["/usr/bin/tini", "--", "/app/docker-entrypoint.sh"]
CMD ["dotnet", "TwitchDropsBot.Console.dll", "--status-json", "/app/logs/status.json"]
