# ---- build ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY src/Helpdesk.Domain/Helpdesk.Domain.csproj src/Helpdesk.Domain/
COPY src/Helpdesk.Infrastructure/Helpdesk.Infrastructure.csproj src/Helpdesk.Infrastructure/
COPY src/Helpdesk.Api/Helpdesk.Api.csproj src/Helpdesk.Api/
RUN dotnet restore src/Helpdesk.Api/Helpdesk.Api.csproj

COPY . .
RUN dotnet publish src/Helpdesk.Api/Helpdesk.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

# ---- runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# libfontconfig1 y libfreetype6 los necesitan SkiaSharp y QuestPDF para componer el PDF
# de las actas y para recortar las firmas manuscritas.
#
# pg_dump viene del repositorio de PostgreSQL y no del de Ubuntu: Ubuntu 24.04 trae la 16 y
# pg_dump se niega a volcar una base más nueva que él, que aquí es la 17.
RUN apt-get update \
    && apt-get install -y --no-install-recommends \
        libfontconfig1 libfreetype6 fonts-liberation curl ca-certificates gnupg \
    && install -d /usr/share/postgresql-common/pgdg \
    && curl -fsSL https://www.postgresql.org/media/keys/ACCC4CF8.asc \
        -o /usr/share/postgresql-common/pgdg/apt.postgresql.org.asc \
    && echo "deb [signed-by=/usr/share/postgresql-common/pgdg/apt.postgresql.org.asc] \
https://apt.postgresql.org/pub/repos/apt noble-pgdg main" > /etc/apt/sources.list.d/pgdg.list \
    && apt-get update \
    && apt-get install -y --no-install-recommends postgresql-client-17 \
    && apt-get purge -y gnupg && apt-get autoremove -y \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

RUN mkdir -p /app/storage && useradd -m -u 1001 helpdesk && chown -R helpdesk:helpdesk /app
USER helpdesk

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=40s --retries=5 \
    CMD curl -fsS http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "Helpdesk.Api.dll"]
