# ==========================================================
# SHOP FLOOR TELEMETRY HUB: container image
# build stage compiles, runtime stage only carries the published app
# ==========================================================

# -------- build stage --------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ShopFloorTelemetry.sln ./
COPY src/ShopFloorTelemetry.Api/ShopFloorTelemetry.Api.csproj src/ShopFloorTelemetry.Api/
RUN dotnet restore src/ShopFloorTelemetry.Api/ShopFloorTelemetry.Api.csproj
COPY src/ src/
RUN dotnet publish src/ShopFloorTelemetry.Api/ShopFloorTelemetry.Api.csproj -c Release -o /app/publish --no-restore

# -------- runtime stage --------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .

# Container Apps sends traffic to 8080, and the aspnet image runs as a non-root user on that port
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID

ENTRYPOINT ["dotnet", "ShopFloorTelemetry.Api.dll"]
