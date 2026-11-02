# Built from the repository root:  docker build -f backend/src/SmartGarage.Worker/Dockerfile .
# A separate image and a separate container from the API (instructions, 3.2).

# ---- build -----------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:9.0.100 AS build
WORKDIR /src

COPY global.json Directory.Build.props BannedSymbols.txt .editorconfig ./

COPY backend/src/SmartGarage.Domain/SmartGarage.Domain.csproj backend/src/SmartGarage.Domain/
COPY backend/src/SmartGarage.Contracts/SmartGarage.Contracts.csproj backend/src/SmartGarage.Contracts/
COPY backend/src/SmartGarage.Application/SmartGarage.Application.csproj backend/src/SmartGarage.Application/
COPY backend/src/SmartGarage.Infrastructure/SmartGarage.Infrastructure.csproj backend/src/SmartGarage.Infrastructure/
COPY backend/src/SmartGarage.Worker/SmartGarage.Worker.csproj backend/src/SmartGarage.Worker/
RUN dotnet restore backend/src/SmartGarage.Worker/SmartGarage.Worker.csproj

COPY backend/src/ backend/src/
RUN dotnet publish backend/src/SmartGarage.Worker/SmartGarage.Worker.csproj \
    --configuration Release --no-restore --output /app/publish -p:UseAppHost=false

# ---- runtime ---------------------------------------------------------------
# The ASP.NET Core runtime, not the plain one: the shared service layer uses Identity.
FROM mcr.microsoft.com/dotnet/aspnet:9.0.0 AS runtime

WORKDIR /app
COPY --from=build --chown=app:app /app/publish .

RUN mkdir -p /app/logs && chown app:app /app/logs
USER app

ENTRYPOINT ["dotnet", "SmartGarage.Worker.dll"]
