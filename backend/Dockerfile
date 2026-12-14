# Etapa 1: Compilación con SDK .NET 10
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["TecNM.Api.csproj", "./"]
RUN dotnet restore "TecNM.Api.csproj"

COPY . .
RUN dotnet publish "TecNM.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false

# Etapa 2: Runtime optimizado .NET 10
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends \
        ca-certificates \
        curl \
        gnupg \
        libreoffice-writer \
        libreoffice-calc \
        fonts-liberation \
    && install -d /usr/share/postgresql-common/pgdg \
    && curl -fsSL https://www.postgresql.org/media/keys/ACCC4CF8.asc -o /usr/share/postgresql-common/pgdg/apt.postgresql.org.asc \
    && . /etc/os-release \
    && echo "deb [signed-by=/usr/share/postgresql-common/pgdg/apt.postgresql.org.asc] https://apt.postgresql.org/pub/repos/apt ${VERSION_CODENAME}-pgdg main" > /etc/apt/sources.list.d/pgdg.list \
    && apt-get update \
    && (apt-get install -y --no-install-recommends postgresql-client-19 || apt-get install -y --no-install-recommends postgresql-client) \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /app/uploads/documents /app/uploads/templates /app/backups
COPY --from=build /app/publish .

EXPOSE 6090
ENTRYPOINT ["dotnet", "TecNM.Api.dll"]