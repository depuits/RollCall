# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, so this layer is cached until the csproj changes
COPY RollCall.csproj ./
RUN dotnet restore

COPY . .
RUN dotnet publish RollCall.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# Writable folder for the SQLite database and the data protection keys
RUN mkdir /data && chown $APP_UID:$APP_UID /data
VOLUME /data

COPY --from=build /app/publish .

ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_FORWARDEDHEADERS_ENABLED=true \
    ConnectionStrings__Default="Data Source=/data/rollcall.db" \
    DataProtection__KeysPath=/data/keys

EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "RollCall.dll"]