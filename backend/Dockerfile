FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore src/FacilityInspection.Api/FacilityInspection.Api.csproj \
 && dotnet publish src/FacilityInspection.Api/FacilityInspection.Api.csproj -c Release --no-restore -o /out /p:UseAppHost=false

FROM build AS migrator
RUN dotnet tool restore \
 && dotnet build src/FacilityInspection.Api/FacilityInspection.Api.csproj -c Release --no-restore
ENTRYPOINT ["dotnet", "ef", "database", "update", "--project", "src/FacilityInspection.Infrastructure", "--startup-project", "src/FacilityInspection.Api", "--configuration", "Release", "--no-build"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /out/ ./
RUN mkdir -p /app/keys /srv/facility-inspection/photos /srv/facility-inspection/backups \
 && chown -R 1654:1654 /app/keys /srv/facility-inspection
USER 1654:1654
EXPOSE 8080
ENTRYPOINT ["dotnet", "FacilityInspection.Api.dll"]
