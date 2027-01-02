# The web and the 3D page, without the game's data: that is mounted at /team/data.
FROM node:24-slim AS client
WORKDIR /src
COPY client/package.json client/package-lock.json client/
RUN cd client && npm ci
COPY client client
COPY src/IdleRpg.Web/wwwroot src/IdleRpg.Web/wwwroot
RUN cd client && npm run build

# The part that lets a teammate's browser help a running search (browser/publish.mjs does the same outside Docker).
# Compiling it ahead of time takes some minutes; Docker keeps the result while the code stays the same.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS browser
RUN apt-get update && apt-get install -y --no-install-recommends python3 && rm -rf /var/lib/apt/lists/* \
    && dotnet workload install wasm-tools
WORKDIR /src
COPY global.json Directory.Build.props GameData.props ./
COPY src src
COPY browser browser
RUN dotnet publish browser -c Release \
    && mkdir -p /helper \
    && cp -r browser/bin/Release/net10.0/publish/wwwroot/_framework browser/wwwroot/helper-worker.js /helper/ \
    && find /helper -name '*.br' -delete -o -name '*.gz' -delete

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS web
WORKDIR /src
COPY global.json Directory.Build.props GameData.props ./
COPY src src
COPY --from=client /src/src/IdleRpg.Web/wwwroot/play src/IdleRpg.Web/wwwroot/play
COPY --from=browser /helper src/IdleRpg.Web/wwwroot/browser-helper
RUN dotnet publish src/IdleRpg.Web -c Release -o /out
# Stamped by the very simulator the web will run, so the web can tell whether the helper fits it.
RUN echo "{\"code\":\"$(dotnet /out/IdleRpg.Sim.dll version)\"}" > /out/wwwroot/browser-helper/version.json

FROM mcr.microsoft.com/dotnet/aspnet:10.0
ARG CODE_VERSION=unknown
ENV CODE_VERSION=$CODE_VERSION
WORKDIR /app
COPY --from=web /out .
COPY --chmod=755 deploy/backup.sh /app/backup.sh
# The image's own unprivileged user.
USER $APP_UID
ENTRYPOINT ["dotnet", "IdleRpg.Web.dll"]
