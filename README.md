# VedrunaFS

Web en C# / .NET 10 (Razor Pages) para seguir la **Preferente
Autonómica de fútbol sala** de Murcia, centrada en el
**C.D. Vedruna F.S.**: resultados por jornada, clasificación, goleadores,
sanciones, plantilla y calendario del equipo, actas de partido y novedades
desde la última extracción.

La fuente es **mixta**:

- **SoloFutSal** (salacanario.es): resultados, calendario completo,
  clasificación y calendario del club, citando la fuente en la web.
- **FFRM** (ffrm.es): goleadores, sanciones, ficha/plantilla del equipo y
  actas oficiales, que SoloFutSal no publica.

> **Uso privado de momento.** Este proyecto es para uso personal de
> Manuel en su propio equipo. La parte de SoloFutSal puede usarla el club
> en su web citando la fuente, según sus condiciones; la parte de la FFRM
> sigue siendo de uso privado hasta pedir autorización a la federación
> (ver «Fuentes y aviso legal» y el borrador de correo al final).

Datos de partida de la temporada **2026-27**: en la FFRM,
`CodTemporada=22`, `CodCompeticion=24032662`, `CodGrupo=24032663` y
`CodigoEquipo=24091938` (C.D. Vedruna F.S.); en SoloFutSal, la competición
<https://salacanario.es/murcia-primera-preferente-autonomica> y el club
`4673-cd-vedruna-fs`. A 15-12-2026 el Vedruna iba 1.º tras la jornada 13
con 34 puntos en ambas fuentes; es solo el contexto con el que se
construyó el proyecto, no un dato en vivo.

## Fuentes y aviso legal

### SoloFutSal (resultados, calendario y clasificación)

- SoloFutSal (salacanario.es) dice en sus condiciones que **los clubes y
  jugadores podrán usar su contenido en sus redes sociales y página web
  citando siempre la fuente**. Por eso la web cita «Datos de SoloFutSal
  (salacanario.es)» en resultados, calendario, clasificación y en el pie.
- Su `robots.txt` permite el rastreo general con **`Crawl-delay: 5`**,
  aunque bloquea por nombre a varios rastreadores de IA. El extractor se
  identifica con su propio User-Agent de uso privado (nunca como uno de
  los agentes bloqueados), respeta como mínimo cinco segundos entre
  peticiones reales aunque se configure menos, cachea el HTML en
  `datos-cache/html-solofutsal/` y solo pide tres páginas por extracción
  (calendario, clasificación y ficha del club).
- Si SoloFutSal no responde, se usa la copia en caché aunque esté
  caducada y la web muestra un aviso de que puede no recoger la última
  novedad. Si ni siquiera hay copia, esas secciones quedan vacías y el
  resto de la extracción sigue.
- SoloFutSal no es la fuente oficial y no declara de dónde saca los
  datos; para goleadores, sanciones, plantilla y actas se sigue con la
  FFRM.

### FFRM (goleadores, sanciones, plantilla y actas)

- La web de la FFRM (ffrm.es) publica un `robots.txt` y un aviso legal que
  **prohíbe reproducir sus contenidos sin autorización expresa**. Que el
  uso sea privado y sin ánimo de lucro no equivale a tener permiso.
- Por ese motivo, **al construir este proyecto no se consultó ni
  ffrm.es ni salacanario.es**: el código y las pruebas se escribieron sin
  hacer ninguna petición real a ninguna de las dos fuentes, y las
  pruebas usan fixtures HTML propios e inventados.
- La extracción la ejecuta **Manuel en su equipo**, bajo su
  responsabilidad, y está diseñada para ser educada con ambos
  servidores: actualización automática como máximo cada 6 horas
  (configurable), caché local en `datos-cache/` para no repetir
  peticiones, pausas entre peticiones y botón de actualización manual
  protegido con clave. De la FFRM ya no se piden las 30 páginas de
  jornada: goleadores, ficha del equipo, su calendario (como puente
  hacia las actas oficiales), las actas del Vedruna y, si se configura,
  las sanciones.
- No se deben eludir bloqueos, límites ni medidas técnicas de ninguna
  fuente. Si alguna pide que se deje de acceder así, se para y punto.
- **Antes de publicar** la parte de la FFRM, compartir esos datos o darle
  cualquier uso público o comercial, hay que pedir permiso por escrito a
  la FFRM. Al final de este README hay un borrador formal de correo para
  eso.

## Cómo arrancar

Requisito: SDK de .NET 10.

```powershell
dotnet run --project src/VedrunaFS.Web
```

Y abrir <http://localhost:5100>.

La primera vez no habrá caché, así que la primera extracción puede tardar
un poco (peticiones espaciadas a propósito). Después, la web sirve los
datos de la caché local y se actualiza sola según el intervalo
configurado; también se puede forzar con el botón de actualización
manual, que pide la clave configurada.

Para compilar todo y ejecutar las pruebas (sin red, con fixtures
locales):

```powershell
dotnet test VedrunaFS.slnx
```

## Configuración

La configuración vive en `src/VedrunaFS.Web/appsettings.json`, en tres
secciones: `SoloFutSal` (competición, club y ritmo), `Ffrm` (códigos y
ritmo de extracción) y `Actualizacion` (intervalo y clave manual). Los
valores que importan son:

| Qué | Clave | Valor de partida | Notas |
| --- | --- | --- | --- |
| Competición SoloFutSal | `SoloFutSal:UrlBaseCompeticion` | `https://salacanario.es/murcia-primera-preferente-autonomica` | De ella cuelgan `/clasificacion`, `/calendario` y `/clubs/…`. |
| Club en SoloFutSal | `SoloFutSal:IdClub` / `SoloFutSal:SlugClub` | `4673` / `cd-vedruna-fs` | Ficha del C.D. Vedruna F.S. en SoloFutSal. |
| Ritmo SoloFutSal | `SoloFutSal:SegundosEntrePeticiones`, `SoloFutSal:HorasCacheHtml`, `SoloFutSal:DirectorioCache` | `5`, `6`, `datos-cache` | La pausa nunca baja de 5 s (su Crawl-delay). Caché en `datos-cache/html-solofutsal/`. |
| Temporada | `Ffrm:CodTemporada` | `22` | Temporada 2026-27. |
| Competición | `Ffrm:CodCompeticion` | `24032662` | Preferente Autonómica F.S. |
| Grupo | `Ffrm:CodGrupo` | `24032663` | Grupo del Vedruna en esa competición. |
| Equipo objetivo | `Ffrm:CodigoEquipo` | `24091938` | C.D. Vedruna F.S.; `Ffrm:NombreEquipoObjetivo` debe coincidir con el nombre tal como aparece en las páginas, porque es el equipo que centran las novedades. |
| Jornada de partida | `Ffrm:JornadaInicial` / `Ffrm:TotalJornadas` | `13` / `30` | Desde dónde se busca la jornada actual y cuántas jornadas tiene la liga. Conviene adelantar `JornadaInicial` de vez en cuando. |
| Intervalo de actualización automática | `Actualizacion:IntervaloHoras` | `6` | Horas entre extracciones automáticas (`Actualizacion:ExtraccionAutomatica` en `true`). No bajarlo sin necesidad: cada extracción son varias peticiones a ambas fuentes. |
| Clave de actualización manual | `Actualizacion:ClaveActualizacionManual` | vacía | La que pide el botón de actualizar. Si está vacía, la actualización manual queda desactivada. Poner una propia, no compartirla y no subirla a ningún repositorio público; mejor por variable de entorno (`Actualizacion__ClaveActualizacionManual`) o configuración local que en el `appsettings.json` versionado. |
| Ritmo y caché | `Ffrm:SegundosEntrePeticiones`, `Ffrm:HorasCacheHtml`, `Ffrm:DirectorioCache` | `3`, `6`, `datos-cache` | Pausa mínima entre peticiones, frescura de la caché HTML y carpeta de la caché local. `datos-cache/` está en `.gitignore`: no se versiona. |
| Actas del equipo objetivo | `Ffrm:ExtraerActasEquipoObjetivo` | `true` | Si se descargan y parsean las actas de los partidos jugados del Vedruna. |

Ejemplo orientativo:

```jsonc
{
  "SoloFutSal": {
    "UrlBaseCompeticion": "https://salacanario.es/murcia-primera-preferente-autonomica",
    "IdClub": 4673,
    "SlugClub": "cd-vedruna-fs",
    "SegundosEntrePeticiones": 5,
    "HorasCacheHtml": 6,
    "DirectorioCache": "datos-cache"
  },
  "Ffrm": {
    "CodTemporada": 22,
    "CodCompeticion": 24032662,
    "CodGrupo": 24032663,
    "CodigoEquipo": 24091938,
    "NombreEquipoObjetivo": "C.D. Vedruna F.S.",
    "JornadaInicial": 13,
    "TotalJornadas": 30,
    "SegundosEntrePeticiones": 3,
    "HorasCacheHtml": 6,
    "DirectorioCache": "datos-cache",
    "ExtraerActasEquipoObjetivo": true
  },
  "Actualizacion": {
    "IntervaloHoras": 6,
    "ExtraccionAutomatica": true,
    "ClaveActualizacionManual": "[COMPLETAR: clave local]"
  }
}
```

### Sanciones: pendiente de confirmar el formulario

La consulta de sanciones de la FFRM funciona con un formulario POST y
**aún están pendientes de confirmar los nombres exactos de sus campos**
(no se consultó ffrm.es al construir el proyecto). Mientras
`Ffrm:CamposFormularioSanciones` esté vacío, las sanciones **no se
consultan** —no se inventan campos— y la extracción deja un aviso
explicándolo; el resto de secciones funciona igual. Cuando Manuel
confirme los campos desde su navegador, se rellenan en esa clave (en los
valores se pueden usar los marcadores `{temporada}`, `{competicion}`,
`{grupo}`, `{jornada}` y `{equipo}`) y se añade un fixture con la
estructura real de la tabla de sanciones.

## Cómo cambiar de temporada

Los códigos y rutas pueden cambiar cada temporada; los de 2026-27 no
sirven necesariamente para la siguiente. Para redescubrirlos:

1. En SoloFutSal, localizar la competición de la nueva temporada y la
   ficha del C.D. Vedruna F.S.; copiar la URL de la competición y el
   identificador y slug del club (`/clubs/<id>-<slug>`) a la sección
   `SoloFutSal`.
2. Entrar manualmente en la web de la FFRM y navegar hasta la Preferente
   Autonómica de fútbol sala de la nueva temporada, su grupo y la ficha
   del C.D. Vedruna F.S.
3. Copiar de las URL (o de los formularios) los nuevos valores de
   temporada, competición, grupo y equipo: son los parámetros tipo
   `CodTemporada`, `CodCompeticion`, `CodGrupo` y `CodigoEquipo`.
4. Actualizar esos cuatro códigos en la sección `Ffrm` de
   `src/VedrunaFS.Web/appsettings.json`, y poner `Ffrm:JornadaInicial`
   a `1` (o a la jornada en curso) y `Ffrm:TotalJornadas` al total de
   la nueva liga.
5. Con la web parada, borrar el contenido de `datos-cache/` para no
   mezclar datos de la temporada anterior.
6. Arrancar de nuevo y comprobar que la jornada, la clasificación y el
   calendario corresponden a la nueva temporada antes de fiarse de las
   novedades (la primera extracción genera solo una novedad resumen).

## Estructura

```text
VedrunaFS.slnx
src/
  VedrunaFS.Core/        Modelos y lógica pura: DatosCompeticion, Partido,
                         ClasificacionEquipo, Goleador, Sancion, Jugador,
                         EquipoDetalle, ActaPartido (GolActa, TarjetaActa),
                         Novedad, DetectorNovedades y
                         CalculadoraClasificacion.
  VedrunaFS.Extractor/   Clientes HTTP educados con caché y parsers del
                         HTML de SoloFutSal (clasificación, calendario y
                         club) y de la FFRM (goleadores, sanciones,
                         plantilla y actas), almacenamiento JSON y
                         servicio de extracción mixta.
  VedrunaFS.Web/         Razor Pages en el puerto 5100, actualización
                         automática cada 6 h (configurable) y botón
                         manual con clave.
tests/
  VedrunaFS.Tests/       Pruebas xUnit de cada parser, del detector de
                         novedades y de CompletarGoles, con fixtures
                         HTML propios en Fixtures/. Sin red.
.github/workflows/       CI: compila y prueba en windows-latest con
                         .NET 10. Sin extracción en vivo.
datos-cache/             Caché local de datos extraídos (no versionada).
```

## Borrador de correo a la FFRM pidiendo permiso

Borrador formal breve, para enviar solo si se quiere publicar la web o
darle un uso más allá del privado. Completar los huecos `[COMPLETAR]`
antes de enviarlo.

> **Asunto:** Solicitud de autorización para el uso de datos de
> competición de fútbol sala
>
> Estimados señores de la Federación de Fútbol de la Región de Murcia:
>
> Me dirijo a ustedes para solicitar autorización expresa para utilizar
> datos públicos de competición de su página web (resultados,
> clasificación, goleadores, sanciones, calendarios y actas de la
> Preferente Autonómica de fútbol sala), con el fin de
> [COMPLETAR: finalidad exacta, p. ej. «publicar una página web de
> seguimiento del C.D. Vedruna F.S.»].
>
> El acceso sería automatizado pero muy limitado: [COMPLETAR: frecuencia
> prevista, p. ej. «una actualización cada seis horas, con caché local y
> pausas entre peticiones»], sin eludir ninguna medida técnica y
> citando en todo momento a la FFRM como fuente de los datos. Me
> comprometo a cesar el uso de inmediato si así lo requieren y a
> ajustarme a las condiciones que establezcan.
>
> Quedo a su disposición para ampliar la información que necesiten.
>
> Atentamente,
>
> [COMPLETAR: nombre y apellidos]
> [COMPLETAR: localidad]
> [COMPLETAR: teléfono]
> [COMPLETAR: correo electrónico]
