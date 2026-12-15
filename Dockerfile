# VedrunaFS en contenedor: compilación con el SDK de .NET 10 y ejecución
# con la imagen ligera de ASP.NET Core. La web escucha en el puerto 8080
# (HTTP; el HTTPS lo termina el proxy inverso que la publique) y guarda la
# caché de SoloFutSal y los datos en /datos-cache, pensado para montarse
# como volumen persistente.
#
#   docker build -t vedrunafs .
#   docker run -d --name vedrunafs -p 8080:8080 \
#     -v vedrunafs-datos:/datos-cache \
#     -e Actualizacion__ClaveActualizacionManual='[clave propia]' \
#     vedrunafs

# --- Compilación -------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Primero solo los proyectos, para aprovechar la caché de capas al restaurar.
COPY src/VedrunaFS.Core/VedrunaFS.Core.csproj src/VedrunaFS.Core/
COPY src/VedrunaFS.Extractor/VedrunaFS.Extractor.csproj src/VedrunaFS.Extractor/
COPY src/VedrunaFS.Web/VedrunaFS.Web.csproj src/VedrunaFS.Web/
RUN dotnet restore src/VedrunaFS.Web/VedrunaFS.Web.csproj

COPY src/ src/
RUN dotnet publish src/VedrunaFS.Web/VedrunaFS.Web.csproj \
    -c Release --no-restore -o /app

# --- Ejecución ---------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# Puerto HTTP interno y caché en directorio persistente (volumen).
ENV ASPNETCORE_URLS=http://+:8080 \
    SoloFutSal__DirectorioCache=/datos-cache
EXPOSE 8080

COPY --from=build /app ./

# Directorio de caché escribible por el usuario sin privilegios de la
# imagen; si se monta un volumen con nombre, hereda estos permisos.
RUN mkdir -p /datos-cache && chown -R app:app /datos-cache /app
VOLUME ["/datos-cache"]
USER app

ENTRYPOINT ["dotnet", "VedrunaFS.Web.dll"]
