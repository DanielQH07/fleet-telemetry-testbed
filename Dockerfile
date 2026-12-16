FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY src/FleetApi/FleetApi.csproj src/FleetApi/
RUN dotnet restore src/FleetApi/FleetApi.csproj
COPY src/FleetApi/ src/FleetApi/
COPY data/ data/
RUN dotnet publish src/FleetApi/FleetApi.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
RUN mkdir /data && chown $APP_UID /data
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ConnectionStrings__Fleet="Data Source=/data/fleet.db"
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "FleetApi.dll"]
