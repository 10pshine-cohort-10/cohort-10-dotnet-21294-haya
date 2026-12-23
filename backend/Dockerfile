# syntax=docker/dockerfile:1

# ---- Build: restore with the committed lock files, publish a Release build ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Project files first, so the restore layer is cached until a dependency changes.
COPY Directory.Build.props Directory.Packages.props ./
COPY src/TaskManagement.Domain/*.csproj src/TaskManagement.Domain/packages.lock.json* src/TaskManagement.Domain/
COPY src/TaskManagement.Application/*.csproj src/TaskManagement.Application/packages.lock.json* src/TaskManagement.Application/
COPY src/TaskManagement.Infrastructure/*.csproj src/TaskManagement.Infrastructure/packages.lock.json* src/TaskManagement.Infrastructure/
COPY src/TaskManagement.Api/*.csproj src/TaskManagement.Api/packages.lock.json* src/TaskManagement.Api/
RUN dotnet restore src/TaskManagement.Api/TaskManagement.Api.csproj --locked-mode

COPY src/ src/
# Code style and warnings are enforced by the CI build; the image build only compiles
# (the repository's .editorconfig is outside this build context).
RUN dotnet publish src/TaskManagement.Api/TaskManagement.Api.csproj \
      --configuration Release --no-restore --output /app/publish /p:UseAppHost=false \
      /p:TreatWarningsAsErrors=false /p:EnforceCodeStyleInBuild=false \
 && mkdir -p /app/publish/logs

# ---- Runtime: chiseled image (no shell, no package manager), runs as the non-root "app" user ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra AS runtime
WORKDIR /app
COPY --from=build --chown=$APP_UID:$APP_UID /app/publish ./
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_EnableDiagnostics=0
EXPOSE 8080
ENTRYPOINT ["dotnet", "TaskManagement.Api.dll"]
