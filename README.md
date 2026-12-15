# VedrunaFS

Web en C# / .NET 10 (Razor Pages) para seguir la **Preferente
Autonómica de fútbol sala** de Murcia, centrada en el
**C.D. Vedruna F.S.**: clasificación, resultados por jornada, calendario
del equipo y novedades desde la última actualización.

La **única fuente es SoloFutSal** (salacanario.es): resultados,
calendario completo, clasificación y calendario del club, citando la
fuente en cada sección y en el pie de página, como piden sus
condiciones para clubes. Está preparada para publicarse así, sin
problemas.

**No se extrae nada de la federación (ffrm.es).** Goleadores,
sanciones, plantilla y actas no están en SoloFutSal y la web no los
muestra; la página «Sobre esta web» lo explica y enlaza a ffrm.es solo
a título informativo.

Datos de partida de la temporada **2026-27**: en SoloFutSal, la
competición
<https://salacanario.es/murcia-primera-preferente-autonomica> y el club
`4673-cd-vedruna-fs`. A 15-12-2026 el Vedruna iba 1.º tras la jornada 13
con 34 puntos; es solo el contexto con el que se construyó el proyecto,
no un dato en vivo.

## Fuente y aviso legal

- SoloFutSal (salacanario.es) dice en sus condiciones que **los clubes
  y jugadores podrán usar su contenido en sus redes sociales y página
  web citando siempre la fuente**. Por eso la web cita «Datos de
  SoloFutSal (salacanario.es)», con enlace, en la portada, la
  clasificación, los resultados, el calendario y el pie de página.
- Su `robots.txt` permite el rastreo general con **`Crawl-delay: 5`**,
  aunque bloquea por nombre a varios rastreadores de IA. El extractor
  se identifica con su propio User-Agent (nunca como uno de los agentes
  bloqueados), respeta como mínimo cinco segundos entre peticiones
  reales aunque se configure menos, cachea el HTML en
  `datos-cache/html-solofutsal/` y solo pide tres páginas por
  extracción (calendario, clasificación y ficha del club), como máximo
  cada 6 horas (configurable).
- Si SoloFutSal no responde, se usa la copia en caché aunque esté
  caducada y la web muestra un aviso de que puede no recoger la última
  novedad. Si ni siquiera hay copia, esas secciones quedan vacías y el
  resto de la extracción sigue.
- SoloFutSal no es la fuente oficial y no declara de dónde saca los
  datos; un dato puede tardar en reflejarse o diferir del oficial. La
  página «Sobre esta web» lo dice y enlaza a la web oficial de la
  federación para goleadores, sanciones, plantilla y actas.
- No se deben eludir bloqueos, límites ni medidas técnicas de la
  fuente. Si SoloFutSal pide que se deje de acceder así, se para y
  punto.
- Al construir este proyecto **no se consultó salacanario.es**: el
  código y las pruebas se escribieron sin hacer ninguna petición real,
  y las pruebas usan fixtures HTML propios e inventados. La extracción
  la ejecuta la web donde se publique, bajo la responsabilidad de quien
  la publica.

### Si algún día quieres goleadores y sanciones

Esos datos solo los publica la federación, y su aviso legal prohíbe
reproducir los contenidos de ffrm.es sin autorización expresa. Antes
de extraerlos o publicarlos habría que **pedir permiso por escrito a
la FFRM** (federación, finalidad, frecuencia de acceso con caché y
pausas, cita de la fuente y compromiso de cesar si lo requieren) y
esperar su respuesta. Mientras tanto, la web se queda solo con
SoloFutSal.

## Cómo arrancar en local

Requisito: SDK de .NET 10.

```powershell
dotnet run --project src/VedrunaFS.Web
```

Y abrir <http://localhost:5100>.

La primera vez no habrá caché, así que la primera extracción puede
tardar un poco (peticiones espaciadas a propósito). Después, la web
sirve los datos de la caché local y se actualiza sola según el
intervalo configurado; también se puede forzar con el botón de
actualización manual, que pide la clave configurada.

Para compilar todo y ejecutar las pruebas (sin red, con fixtures
locales):

```powershell
dotnet test VedrunaFS.slnx
```

## Publicar la web

La web es una aplicación ASP.NET Core normal: necesita un servidor que
la mantenga en marcha, un directorio persistente y escribible para la
caché (`datos-cache/` por defecto) y HTTPS de cara al público. La
actualización automática corre dentro de la propia aplicación (al
arrancar si no hay datos o están caducados, y después cada
`Actualizacion:IntervaloHoras`), así que no hace falta ninguna tarea
programada externa. La sonda `GET /salud` responde `ok` para
comprobaciones del servidor o del contenedor.

### Opción A: contenedor Docker

El repositorio trae `Dockerfile` (compila con el SDK de .NET 10 y
ejecuta con la imagen de ASP.NET Core, usuario sin privilegios):

```bash
docker build -t vedrunafs .
docker run -d --name vedrunafs -p 8080:8080 \
  -v vedrunafs-datos:/datos-cache \
  -e Actualizacion__ClaveActualizacionManual='[clave propia]' \
  vedrunafs
```

- Escucha en HTTP en el puerto 8080 del contenedor; el HTTPS lo pone
  delante el proxy inverso o la plataforma que lo publique.
- El volumen `vedrunafs-datos` guarda la caché HTML y `datos.json`
  entre reinicios: sin volumen persistente, cada arranque volvería a
  extraer de SoloFutSal.
- La clave de actualización manual va por variable de entorno, nunca
  en la imagen ni en el repositorio.

### Opción B: servidor ASP.NET Core

```bash
dotnet publish src/VedrunaFS.Web -c Release -o /var/www/vedrunafs
```

Y ejecutar `dotnet VedrunaFS.Web.dll` como servicio (systemd, IIS con
el módulo de ASP.NET Core, etc.), con variables de entorno:

| Variable | Para qué |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT=Production` | Activa HSTS, redirección a HTTPS y la página de error. |
| `ASPNETCORE_URLS=http://127.0.0.1:5100` | Dirección interna si hay un proxy inverso delante (nginx, Caddy, IIS…) que termina el HTTPS. La app respeta `X-Forwarded-For/Proto` de proxies locales. |
| `Actualizacion__ClaveActualizacionManual` | Clave del botón «Actualizar». Sin ella, la actualización manual queda desactivada. |
| `SoloFutSal__DirectorioCache` | Directorio persistente y escribible para la caché y `datos.json` (p. ej. `/var/lib/vedrunafs/datos-cache`). |

Notas de publicación:

- **HTTPS**: imprescindible de cara al público. Lo habitual es un
  proxy inverso con certificado (Let's Encrypt) delante de la app en
  HTTP local; la app ya fuerza HSTS y redirección a HTTPS en
  producción.
- **Caché persistente**: el directorio de caché debe sobrevivir a
  reinicios y redespliegues y ser escribible por el usuario del
  servicio. Ahí viven el HTML cacheado de SoloFutSal y `datos.json`
  con los últimos datos y el histórico de novedades (máximo 100).
- **Una sola instancia**: la extracción automática y el histórico se
  coordinan en memoria y en disco local; no escales a varias réplicas
  sin replantear eso (se duplicarían peticiones a SoloFutSal).
- **`AllowedHosts`**: en `appsettings.json` va a `*`; al publicar con
  dominio propio conviene restringirlo a ese dominio.
- **Primera extracción**: al primer arranque sin caché, la web pide
  las tres páginas de SoloFutSal con sus pausas de 5 s; hasta que
  termina, muestra el aviso de «todavía no hay datos».

## Configuración

La configuración vive en `src/VedrunaFS.Web/appsettings.json`, en dos
secciones: `SoloFutSal` (competición, club, equipo objetivo y ritmo) y
`Actualizacion` (intervalo y clave manual). Todo puede sobrescribirse
con variables de entorno usando `__` como separador (p. ej.
`SoloFutSal__IdClub`). Los valores que importan son:

| Qué | Clave | Valor de partida | Notas |
| --- | --- | --- | --- |
| Competición SoloFutSal | `SoloFutSal:UrlBaseCompeticion` | `https://salacanario.es/murcia-primera-preferente-autonomica` | De ella cuelgan `/clasificacion`, `/calendario` y `/clubs/…`. |
| Club en SoloFutSal | `SoloFutSal:IdClub` / `SoloFutSal:SlugClub` | `4673` / `cd-vedruna-fs` | Ficha del C.D. Vedruna F.S. en SoloFutSal. |
| Equipo objetivo | `SoloFutSal:NombreEquipoObjetivo` | `C.D. Vedruna F.S.` | Nombre tal como aparece en SoloFutSal; es el equipo que centran la portada, el calendario y las novedades. |
| Ritmo SoloFutSal | `SoloFutSal:SegundosEntrePeticiones`, `SoloFutSal:HorasCacheHtml`, `SoloFutSal:DirectorioCache` | `5`, `6`, `datos-cache` | La pausa nunca baja de 5 s (su Crawl-delay). Caché en `datos-cache/html-solofutsal/`; al publicar, directorio persistente y escribible. |
| Intervalo de actualización automática | `Actualizacion:IntervaloHoras` | `6` | Horas entre extracciones automáticas (`Actualizacion:ExtraccionAutomatica` en `true`). No bajarlo sin necesidad: cada extracción son tres peticiones a SoloFutSal. |
| Clave de actualización manual | `Actualizacion:ClaveActualizacionManual` | vacía | La que pide el botón de actualizar. Si está vacía, la actualización manual queda desactivada. Poner una propia, no compartirla y no subirla a ningún repositorio; mejor por variable de entorno (`Actualizacion__ClaveActualizacionManual`) que en el `appsettings.json` versionado. |

Ejemplo orientativo:

```jsonc
{
  "SoloFutSal": {
    "UrlBaseCompeticion": "https://salacanario.es/murcia-primera-preferente-autonomica",
    "IdClub": 4673,
    "SlugClub": "cd-vedruna-fs",
    "NombreEquipoObjetivo": "C.D. Vedruna F.S.",
    "SegundosEntrePeticiones": 5,
    "HorasCacheHtml": 6,
    "DirectorioCache": "datos-cache"
  },
  "Actualizacion": {
    "IntervaloHoras": 6,
    "ExtraccionAutomatica": true,
    "ClaveActualizacionManual": "[COMPLETAR: clave propia, mejor por variable de entorno]"
  }
}
```

## Cómo cambiar de temporada

Las rutas e identificadores de SoloFutSal pueden cambiar cada
temporada; los de 2026-27 no sirven necesariamente para la siguiente.
Para redescubrirlos:

1. En SoloFutSal, localizar la competición de la nueva temporada y la
   ficha del C.D. Vedruna F.S.; copiar la URL de la competición y el
   identificador y slug del club (`/clubs/<id>-<slug>`) a la sección
   `SoloFutSal` de `src/VedrunaFS.Web/appsettings.json` (o a las
   variables de entorno equivalentes).
2. Comprobar que `SoloFutSal:NombreEquipoObjetivo` sigue coincidiendo
   con el nombre del equipo tal como aparece en la nueva temporada.
3. Con la web parada, borrar el contenido del directorio de caché
   (`datos-cache/` o el volumen) para no mezclar datos de la temporada
   anterior.
4. Arrancar de nuevo y comprobar que la jornada, la clasificación y el
   calendario corresponden a la nueva temporada antes de fiarse de las
   novedades (la primera extracción genera solo una novedad resumen).

## Estructura

```text
VedrunaFS.slnx
Dockerfile               Contenedor para publicar (SDK .NET 10 + ASP.NET Core).
src/
  VedrunaFS.Core/        Modelos y lógica pura: DatosCompeticion, Partido,
                         ClasificacionEquipo, Novedad, DetectorNovedades y
                         CalculadoraClasificacion.
  VedrunaFS.Extractor/   Cliente HTTP educado con caché y parsers del
                         HTML de SoloFutSal (clasificación, calendario y
                         club), almacenamiento JSON y servicio de
                         extracción.
  VedrunaFS.Web/         Razor Pages (puerto 5100 en local), actualización
                         automática cada 6 h (configurable), botón
                         manual con clave y sonda /salud.
tests/
  VedrunaFS.Tests/       Pruebas xUnit de los parsers de SoloFutSal, del
                         detector de novedades y de CompletarGoles, con
                         fixtures HTML propios en Fixtures/. Sin red.
.github/workflows/       CI: compila y prueba en windows-latest con
                         .NET 10. Sin extracción en vivo.
datos-cache/             Caché local de datos extraídos (no versionada;
                         al publicar, volumen o directorio persistente).
```
