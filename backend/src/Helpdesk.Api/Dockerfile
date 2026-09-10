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
RUN apt-get update \
    && apt-get install -y --no-install-recommends libfontconfig1 libfreetype6 fonts-liberation curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

RUN mkdir -p /app/storage && useradd -m -u 1001 helpdesk && chown -R helpdesk:helpdesk /app
USER helpdesk

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=40s --retries=5 \
    CMD curl -fsS http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "Helpdesk.Api.dll"]
