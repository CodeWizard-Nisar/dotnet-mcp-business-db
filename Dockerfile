# Build and publish, then ship only the output on the runtime image.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, against the manifests alone, so a change to a .cs file does not invalidate the
# restore layer. Central package management means Directory.Packages.props is part of that input.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY ErpMcp.slnx ./
COPY src/ErpMcp.Domain/ErpMcp.Domain.csproj                     src/ErpMcp.Domain/
COPY src/ErpMcp.Data/ErpMcp.Data.csproj                         src/ErpMcp.Data/
COPY src/ErpMcp.Security/ErpMcp.Security.csproj                 src/ErpMcp.Security/
COPY src/ErpMcp.Migrations.Sqlite/ErpMcp.Migrations.Sqlite.csproj       src/ErpMcp.Migrations.Sqlite/
COPY src/ErpMcp.Migrations.SqlServer/ErpMcp.Migrations.SqlServer.csproj src/ErpMcp.Migrations.SqlServer/
COPY src/ErpMcp.Server/ErpMcp.Server.csproj                     src/ErpMcp.Server/
RUN dotnet restore src/ErpMcp.Server/ErpMcp.Server.csproj

COPY src/ src/
RUN dotnet publish src/ErpMcp.Server/ErpMcp.Server.csproj \
    --no-restore \
    --configuration Release \
    --output /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# The SQLite file lives here rather than in /app, so the database survives a new image and the
# application directory itself stays read-only to the server.
RUN mkdir -p /data && chown app:app /data
VOLUME /data

COPY --from=build /app .

# The aspnet image ships a non-root "app" user; nothing here needs more than that.
USER app

ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    Erp__Database__ConnectionString="Data Source=/data/erp.db"

EXPOSE 8080

HEALTHCHECK --interval=15s --timeout=3s --start-period=20s --retries=5 \
    CMD ["dotnet", "ErpMcp.Server.dll", "--health-check"]

ENTRYPOINT ["dotnet", "ErpMcp.Server.dll"]
