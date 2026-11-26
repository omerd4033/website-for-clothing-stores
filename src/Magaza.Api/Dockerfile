# Bağlam: depo kökü  →  docker build -f src/Magaza.Api/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
# Önce yalnızca proje dosyaları: paket geri yükleme katmanı kod değişikliklerinde önbellekten gelir.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Magaza.Domain/Magaza.Domain.csproj src/Magaza.Domain/
COPY src/Magaza.Application/Magaza.Application.csproj src/Magaza.Application/
COPY src/Magaza.Infrastructure/Magaza.Infrastructure.csproj src/Magaza.Infrastructure/
COPY src/Magaza.Api/Magaza.Api.csproj src/Magaza.Api/
RUN dotnet restore src/Magaza.Api/Magaza.Api.csproj
COPY src/ src/
RUN dotnet publish src/Magaza.Api/Magaza.Api.csproj -c Release -o /app --no-restore -p:OpenApiGenerateDocuments=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
# Türkçe kültür (tr-TR) ve Europe/Istanbul saat dilimi için ICU + tzdata
RUN apt-get update && apt-get install -y --no-install-recommends libicu-dev tzdata curl \
    && rm -rf /var/lib/apt/lists/*
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false \
    TZ=Europe/Istanbul \
    Storage__Root=/data/media \
    DataProtection__KeysPath=/data/keys
WORKDIR /app
COPY --from=build /app .
RUN mkdir -p /data/media /data/keys && chown -R app:app /data
USER app
EXPOSE 8080
HEALTHCHECK --interval=15s --timeout=3s --retries=5 CMD curl -fs http://localhost:8080/health || exit 1
ENTRYPOINT ["dotnet", "Magaza.Api.dll"]
