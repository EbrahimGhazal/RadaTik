# =========================================================
# Build ASP.NET Core. The live UI is Razor; React /app is retired.
# =========================================================
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build

WORKDIR /src

COPY RadaTik/RadaTik.csproj RadaTik/

RUN dotnet restore RadaTik/RadaTik.csproj

COPY RadaTik/ RadaTik/

RUN dotnet publish RadaTik/RadaTik.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    -p:RunFrontendBuild=false


# =========================================================
# Production runtime
# =========================================================
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final

WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080
ENV DOTNET_RUNNING_IN_CONTAINER=true
# ساعة العمل في النظام: دمشق — تجعل DateTime.Now ومتغيرات البيئة متوافقة مع Asia/Damascus
ENV TZ=Asia/Damascus

RUN apt-get update \
    && apt-get install -y --no-install-recommends tzdata fonts-dejavu-core \
    && ln -snf /usr/share/zoneinfo/Asia/Damascus /etc/localtime \
    && echo Asia/Damascus > /etc/timezone \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

COPY docker-entrypoint.sh /docker-entrypoint.sh

RUN chmod +x /docker-entrypoint.sh

EXPOSE 8080

ENTRYPOINT ["/docker-entrypoint.sh"]
