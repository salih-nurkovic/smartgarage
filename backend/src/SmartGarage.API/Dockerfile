# Built from the repository root:  docker build -f backend/src/SmartGarage.API/Dockerfile .
# Every image is pinned to an exact version; :latest is never used.

# ---- build -----------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:9.0.100 AS build
WORKDIR /src

# Solution-wide build rules: the same analyzers, banned APIs and warnings-as-errors as on a
# developer machine.
COPY global.json Directory.Build.props BannedSymbols.txt .editorconfig ./

# Project files first, so the package restore is cached until a dependency changes.
COPY backend/src/SmartGarage.Domain/SmartGarage.Domain.csproj backend/src/SmartGarage.Domain/
COPY backend/src/SmartGarage.Contracts/SmartGarage.Contracts.csproj backend/src/SmartGarage.Contracts/
COPY backend/src/SmartGarage.Application/SmartGarage.Application.csproj backend/src/SmartGarage.Application/
COPY backend/src/SmartGarage.Infrastructure/SmartGarage.Infrastructure.csproj backend/src/SmartGarage.Infrastructure/
COPY backend/src/SmartGarage.API/SmartGarage.API.csproj backend/src/SmartGarage.API/
RUN dotnet restore backend/src/SmartGarage.API/SmartGarage.API.csproj

COPY backend/src/ backend/src/
RUN dotnet publish backend/src/SmartGarage.API/SmartGarage.API.csproj \
    --configuration Release --no-restore --output /app/publish -p:UseAppHost=false

# ---- runtime ---------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:9.0.0 AS runtime

# curl for the health check, and a font for the PDF reports that covers č, ć, š, đ and ž.
# QuestPDF asks for Lato, which is deliberately not installed: it joins "ti" into one glyph
# that drops out of the PDF's text layer, so a copied "završenosti" would read "završenos".
# The missing Lato falls back to whatever font is installed, so DejaVu Sans is left as the
# only one; with its serif and monospace siblings present, either of those could be picked.
RUN apt-get update \
    && apt-get install --yes --no-install-recommends curl fontconfig fonts-dejavu-core \
    && rm -rf /var/lib/apt/lists/* \
    && rm -f /usr/share/fonts/truetype/dejavu/DejaVuSerif* /usr/share/fonts/truetype/dejavu/DejaVuSansMono* \
    && fc-cache -f

# The base image listens on 8080; the port comes from API_HTTP_PORT in .env instead.
ENV ASPNETCORE_HTTP_PORTS=""

WORKDIR /app
COPY --from=build --chown=app:app /app/publish .

# Logs and uploaded images are the only things the API writes; both belong to the
# unprivileged user the process runs as.
RUN mkdir -p /app/logs /app/wwwroot/uploads && chown -R app:app /app/logs /app/wwwroot
USER app

ENTRYPOINT ["dotnet", "SmartGarage.API.dll"]
