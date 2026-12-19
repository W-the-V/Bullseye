# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
WORKDIR /source

# Restore in its own layer, so code changes do not download every package again.
COPY Directory.Build.props ./
COPY src/Bullseye.Web/Bullseye.Web.csproj src/Bullseye.Web/
RUN dotnet restore src/Bullseye.Web

COPY src/ src/
RUN dotnet publish src/Bullseye.Web -c Release --no-restore -o /app -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine
# Apply Alpine security fixes that the base image has not picked up yet, so the image scan stays clean.
# Currency and date formats need ICU, which the Alpine image leaves out.
RUN apk upgrade --no-cache && apk add --no-cache icu-libs
ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false \
    ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_EnableDiagnostics=0
WORKDIR /app
COPY --from=build /app ./
USER $APP_UID
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=3s --start-period=30s --retries=3 \
    CMD wget -q --spider http://localhost:8080/health/ready || exit 1
ENTRYPOINT ["dotnet", "Bullseye.Web.dll"]
