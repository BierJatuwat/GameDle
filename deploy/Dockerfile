# The web and the 3D page, without the game's data: that is mounted at /team/data.
FROM node:24-slim AS client
WORKDIR /src
COPY client/package.json client/package-lock.json client/
RUN cd client && npm ci
COPY client client
COPY src/IdleRpg.Web/wwwroot src/IdleRpg.Web/wwwroot
RUN cd client && npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS web
WORKDIR /src
COPY global.json Directory.Build.props GameData.props ./
COPY src src
COPY --from=client /src/src/IdleRpg.Web/wwwroot/play src/IdleRpg.Web/wwwroot/play
RUN dotnet publish src/IdleRpg.Web -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
ARG CODE_VERSION=unknown
ENV CODE_VERSION=$CODE_VERSION
WORKDIR /app
COPY --from=web /out .
COPY --chmod=755 deploy/backup.sh /app/backup.sh
# The image's own unprivileged user.
USER $APP_UID
ENTRYPOINT ["dotnet", "IdleRpg.Web.dll"]
