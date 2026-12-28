# Build from the repository root: docker build -f src/Api/Dockerfile .
FROM node:24-alpine@sha256:deb5d6677935319519001805859a80efb24b45a7e9e291f574809f3b938eba6f AS web
WORKDIR /web
COPY src/Web/package.json src/Web/package-lock.json ./
# Packages may not run their own scripts during the install.
RUN npm ci --ignore-scripts --no-audit --no-fund
COPY src/Web ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60 AS build
WORKDIR /repo
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Api/Api.csproj src/Api/packages.lock.json src/Api/
RUN dotnet restore src/Api --locked-mode
COPY .editorconfig ./
COPY src/Api src/Api
RUN dotnet publish src/Api --no-restore -c Release -o /out

# Chiseled: no shell and no package manager.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled@sha256:b0d2fb5222beaf8dd6501192a8cafbef42a04fcfcc72602ecd4c4e756aacc2fb
WORKDIR /app
COPY --from=build /out .
COPY --from=web /web/dist wwwroot
ENV ASPNETCORE_HTTP_PORTS=8080 DOTNET_EnableDiagnostics=0
EXPOSE 8080
# The non-root "app" user that comes with this image.
USER 1654
ENTRYPOINT ["dotnet", "Api.dll"]
