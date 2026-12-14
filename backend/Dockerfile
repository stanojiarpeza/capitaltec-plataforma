# API .NET 10 de la plataforma CapitalTec · imagen en dos etapas (compilación y ejecución)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS compilar
WORKDIR /src
COPY src/CapitalTec.Api/CapitalTec.Api.csproj src/CapitalTec.Api/
RUN dotnet restore src/CapitalTec.Api/CapitalTec.Api.csproj
COPY src/ src/
RUN dotnet publish src/CapitalTec.Api/CapitalTec.Api.csproj -c Release -o /publicar --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# Zona horaria de Lima para los cálculos y los cortes (la API también tiene un respaldo fijo UTC-5)
RUN apt-get update && apt-get install -y --no-install-recommends tzdata libgssapi-krb5-2 && rm -rf /var/lib/apt/lists/*
ENV TZ=America/Lima \
    ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DataProtection__Ruta=/app/llaves \
    Proxy__ConfiarEnRedInterna=true
WORKDIR /app
COPY --from=compilar /publicar .
RUN mkdir -p /app/llaves && chown -R app:app /app/llaves
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "CapitalTec.Api.dll"]
