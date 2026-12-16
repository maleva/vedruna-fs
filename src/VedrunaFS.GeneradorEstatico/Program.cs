using System.Text;
using System.Text.Json;
using VedrunaFS.Core;
using VedrunaFS.Extractor;
using VedrunaFS.GeneradorEstatico;

// Generador del sitio estático de VedrunaFS para GitHub Pages.
//
// Uso normal (lo ejecuta el workflow publicar-pages.yml cada hora,
// y cada media hora los fines de semana):
//   dotnet run --project src/VedrunaFS.GeneradorEstatico -- \
//       --salida sitio --cache datos-cache
// Extrae de SoloFutSal con el cliente educado de siempre (pausa de 5 s,
// User-Agent propio y caché HTML en disco), calcula las novedades frente
// a la extracción anterior guardada en la caché y escribe el HTML.
//
// Modos sin red, para probar en local:
//   --fixtures <carpeta>  genera desde los HTML de ejemplo de las pruebas
//                         (solofutsal-calendario.html, etc.), sin pedir nada.
//   --datos <datos.json>  regenera el sitio desde un datos.json ya guardado.
//
// Opciones:
//   --salida <carpeta>    dónde escribir el sitio (por defecto «sitio»).
//   --cache <carpeta>     caché HTML y datos.json (por defecto «datos-cache»).
//   --forzar              ignora la caché HTML y pide las páginas de nuevo
//                         (la pausa de 5 s se respeta igualmente).
//
// Códigos de salida: 0 si el sitio quedó generado; 1 si no hay datos con
// los que generar (el workflow falla y Pages sigue sirviendo la versión
// anterior, que es mejor que publicar un sitio vacío); 2 si los
// argumentos no se entienden.

var argumentos = AnalizarArgumentos(args);
if (argumentos is null)
{
    // null con --ayuda ya imprimió el uso y no es un error.
    return args.Any(a => a is "--ayuda" or "-h" or "--help") ? 0 : 2;
}

var opcionesSoloFutSal = new OpcionesSoloFutSal
{
    DirectorioCache = argumentos.Cache,
    // Sin vigencia de caché HTML: el workflow regenera cada hora (cada
    // media hora el fin de semana) y cada ejecución debe pedir las
    // páginas de nuevo para recoger el último resultado; con la vigencia
    // por defecto de 6 horas, la web parecería actualizada sin estarlo.
    // La copia en disco se conserva igualmente y sirve de respaldo si
    // SoloFutSal no responde. Son 3 peticiones por ejecución, con la
    // pausa de 5 s entre ellas que pide su robots.txt.
    HorasCacheHtml = 0,
};
var almacen = new AlmacenDatos(opcionesSoloFutSal);

DatosCompeticion datos;
if (argumentos.Fixtures is not null)
{
    datos = await DesdeFixturesAsync(argumentos.Fixtures, opcionesSoloFutSal);
}
else if (argumentos.DatosJson is not null)
{
    datos = await DesdeJsonAsync(argumentos.DatosJson)
        ?? throw new InvalidOperationException(
            $"No se pudo leer un datos.json válido en «{argumentos.DatosJson}».");
}
else
{
    datos = await ExtraerYDetectarNovedadesAsync(
        opcionesSoloFutSal, almacen, argumentos.Forzar);
}

// Red de seguridad: nunca publicar un sitio vacío. Si la extracción no
// trajo ni partidos ni clasificación pero hay una copia anterior buena,
// se regenera desde ella (con aviso); si no hay copia, se falla para que
// Pages conserve la última versión publicada.
if (datos.Partidos.Count == 0 && datos.Clasificacion.Count == 0)
{
    var anteriores = await almacen.CargarAsync();
    if (anteriores is null ||
        (anteriores.Partidos.Count == 0 && anteriores.Clasificacion.Count == 0))
    {
        // Los avisos llevan el motivo exacto de cada fallo (código HTTP,
        // timeout, parser sin filas…): hay que imprimirlos también al
        // abortar, que antes el log solo decía «sin datos» y no se sabía
        // si SoloFutSal bloqueaba las IP de GitHub o había cambiado el HTML.
        foreach (var aviso in datos.AvisosExtraccion)
        {
            Console.Error.WriteLine($"Aviso: {aviso}");
        }

        Console.Error.WriteLine(
            "Sin datos de SoloFutSal y sin copia anterior: no se genera el sitio.");
        return 1;
    }

    Console.Error.WriteLine(
        "La extracción vino vacía; se regenera el sitio desde la copia anterior.");
    anteriores.AvisosExtraccion = datos.AvisosExtraccion
        .Concat(anteriores.AvisosExtraccion)
        .Distinct()
        .ToList();
    datos = anteriores;
}

// Saneamiento de jornadas: si una copia anterior (datos.json de la
// caché) trae todas las jornadas mal etiquetadas —la web salió con una
// única «Jornada 8» para los 240 partidos y los 30 del club—, se
// reasignan por el orden publicado antes de generar, en vez de
// republicar el error hasta la próxima extracción buena.
if (ParsersSoloFutSal.CorregirJornadasNoFiables(datos.Partidos)
    | ParsersSoloFutSal.CorregirJornadasNoFiables(datos.CalendarioEquipo))
{
    datos.JornadaActual = Math.Max(
        ServicioExtraccion.DeterminarJornadaActual(
            datos.Partidos.Concat(datos.CalendarioEquipo)),
        datos.Clasificacion.Select(fila => fila.Jugados).DefaultIfEmpty(0).Max());
    Console.WriteLine(
        $"Aviso: jornadas no fiables reasignadas por orden publicado; " +
        $"jornada actual {datos.JornadaActual}.");
}

// Y el histórico guardado: las novedades escritas por la regeneración
// errónea («Resultado jornada 8» para partidos de cualquier jornada)
// contradicen los datos ya saneados y se descartan, para que la
// portada no las siga enseñando. Las legítimas se conservan.
var novedadesAntes = datos.Novedades.Count;
datos.Novedades = DetectorNovedades.SanearHistorico(datos.Novedades, datos);
if (datos.Novedades.Count < novedadesAntes)
{
    Console.WriteLine(
        $"Aviso: {novedadesAntes - datos.Novedades.Count} novedades del histórico " +
        "descartadas por contradecir las jornadas corregidas.");
}

var opcionesSitio = new OpcionesSitio(
    NombreEquipoObjetivo: opcionesSoloFutSal.NombreEquipoObjetivo,
    UrlFuente: opcionesSoloFutSal.UrlCompeticion(),
    GeneradoEl: DateTimeOffset.UtcNow);

var archivos = GeneradorSitio.Generar(datos, opcionesSitio);
Directory.CreateDirectory(argumentos.Salida);
foreach (var (ruta, contenido) in archivos)
{
    var destino = Path.Combine(argumentos.Salida, ruta);
    Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
    await File.WriteAllTextAsync(destino, contenido, new UTF8Encoding(false));
}

Console.WriteLine(
    $"Sitio generado en «{argumentos.Salida}»: {archivos.Count} archivos, " +
    $"jornada {datos.JornadaActual}, {datos.Partidos.Count} partidos, " +
    $"{datos.Clasificacion.Count} equipos en la clasificación, " +
    $"{datos.Novedades.Count} novedades en el histórico.");
foreach (var aviso in datos.AvisosExtraccion)
{
    Console.WriteLine($"Aviso: {aviso}");
}

return 0;

// ---------------------------------------------------------------------
// Extracción en vivo (único modo que toca la red)
// ---------------------------------------------------------------------

// Extrae de SoloFutSal reutilizando el extractor existente, detecta las
// novedades frente a la copia anterior de la caché, conserva el
// histórico (máximo 100, como la web Razor) y guarda el resultado para
// la próxima regeneración. En GitHub Actions la carpeta de caché se
// conserva entre ejecuciones con actions/cache.
static async Task<DatosCompeticion> ExtraerYDetectarNovedadesAsync(
    OpcionesSoloFutSal opciones, AlmacenDatos almacen, bool forzar)
{
    var anteriores = await almacen.CargarAsync();

    using var http = new HttpClient
    {
        // Red de seguridad; el límite que manda es el timeout por intento
        // del cliente (30 s), que además se registra en el log.
        Timeout = TimeSpan.FromSeconds(45),
    };
    var cliente = new ClienteSoloFutSal(http, opciones)
    {
        // Cada petición (URL, intento, código HTTP, bytes, error) al log
        // de Actions: si SoloFutSal bloquea las IP de GitHub, se verá el
        // 403/429 exacto en vez de una extracción vacía sin motivo.
        Registro = mensaje => Console.WriteLine(mensaje),
    };
    var servicio = new ServicioExtraccion(cliente, opciones)
    {
        Registro = mensaje => Console.WriteLine(mensaje),
    };
    var datos = await servicio.ExtraerAsync(forzar);

    // La copia anterior puede traer las jornadas mal etiquetadas (el
    // «Jornada 8» para todo): sanearla antes de comparar evita que
    // todos los resultados ya conocidos salgan como novedad al
    // corregirse la etiqueta, porque la clave del detector la incluye.
    if (anteriores is not null)
    {
        ParsersSoloFutSal.CorregirJornadasNoFiables(anteriores.Partidos);
        ParsersSoloFutSal.CorregirJornadasNoFiables(anteriores.CalendarioEquipo);

        // El histórico guardado puede traer las novedades falsas de la
        // regeneración errónea («Resultado jornada 8» de golpe): se
        // contrastan con la extracción nueva —o con la copia saneada
        // si la extracción vino vacía— y se descartan las que
        // contradigan las jornadas corregidas, antes de fusionarlas.
        var referencia = datos.Partidos.Count > 0 ? datos : anteriores;
        var historicoAntes = anteriores.Novedades.Count;
        anteriores.Novedades =
            DetectorNovedades.SanearHistorico(anteriores.Novedades, referencia);
        if (anteriores.Novedades.Count < historicoAntes)
        {
            Console.WriteLine(
                $"Aviso: {historicoAntes - anteriores.Novedades.Count} novedades del " +
                "histórico descartadas por contradecir las jornadas corregidas.");
        }
    }

    var detectadas = DetectorNovedades.Comparar(
        anteriores, datos, opciones.NombreEquipoObjetivo, DateTimeOffset.UtcNow);
    datos.Novedades = detectadas
        .Concat(anteriores?.Novedades ?? new List<Novedad>())
        .OrderByDescending(n => n.DetectadaEl)
        .Take(100)
        .ToList();

    // Solo se guarda si la extracción trajo algo: guardar un vacío
    // pisaría la copia buena que sirve de red de seguridad.
    if (datos.Partidos.Count > 0 || datos.Clasificacion.Count > 0)
    {
        await almacen.GuardarAsync(datos);
    }

    return datos;
}

// ---------------------------------------------------------------------
// Modos sin red
// ---------------------------------------------------------------------

// Construye los datos desde los HTML de ejemplo de las pruebas, usando
// los mismos parsers que la extracción en vivo. Sirve para ver el sitio
// en local sin pedir nada a SoloFutSal.
static async Task<DatosCompeticion> DesdeFixturesAsync(
    string carpeta, OpcionesSoloFutSal opciones)
{
    async Task<string> LeerAsync(string nombre)
    {
        var ruta = Path.Combine(carpeta, nombre);
        if (!File.Exists(ruta))
        {
            throw new FileNotFoundException(
                $"Falta el fixture «{nombre}» en «{carpeta}».", ruta);
        }

        return await File.ReadAllTextAsync(ruta, Encoding.UTF8);
    }

    var datos = new DatosCompeticion
    {
        Partidos = ParsersSoloFutSal.ParsearCalendario(
            await LeerAsync("solofutsal-calendario.html"), opciones.UrlCalendario()),
        Clasificacion = ParsersSoloFutSal.ParsearClasificacion(
            await LeerAsync("solofutsal-clasificacion.html")),
        ActualizadoEl = DateTimeOffset.UtcNow,
    };

    var club = ParsersSoloFutSal.ParsearClub(
        await LeerAsync("solofutsal-club.html"), opciones.UrlClub());
    datos.CalendarioEquipo = club.Calendario.Count > 0
        ? club.Calendario
        : datos.Partidos
            .Where(p => p.Local.Contains("Vedruna", StringComparison.OrdinalIgnoreCase) ||
                        p.Visitante.Contains("Vedruna", StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p.Jornada)
            .ToList();

    datos.JornadaActual = ServicioExtraccion.DeterminarJornadaActual(
        datos.Partidos.Concat(datos.CalendarioEquipo));
    datos.Novedades = DetectorNovedades.Comparar(
        null, datos, opciones.NombreEquipoObjetivo, DateTimeOffset.UtcNow);
    datos.AvisosExtraccion.Add(
        "Sitio de ejemplo generado desde fixtures locales, sin datos reales.");
    return datos;
}

// Lee un datos.json guardado por una extracción anterior.
static async Task<DatosCompeticion?> DesdeJsonAsync(string ruta)
{
    await using var flujo = File.OpenRead(ruta);
    return await JsonSerializer.DeserializeAsync<DatosCompeticion>(
        flujo, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
}

// ---------------------------------------------------------------------
// Argumentos
// ---------------------------------------------------------------------

// Interpreta los argumentos; ante uno desconocido o incompleto explica el
// uso por la salida de error y devuelve «null» (salida 2).
static Argumentos? AnalizarArgumentos(string[] args)
{
    var salida = "sitio";
    var cache = "datos-cache";
    var forzar = false;
    string? fixtures = null;
    string? datosJson = null;

    for (var i = 0; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "--salida" when i + 1 < args.Length:
                salida = args[++i];
                break;
            case "--cache" when i + 1 < args.Length:
                cache = args[++i];
                break;
            case "--fixtures" when i + 1 < args.Length:
                fixtures = args[++i];
                break;
            case "--datos" when i + 1 < args.Length:
                datosJson = args[++i];
                break;
            case "--forzar":
                forzar = true;
                break;
            case "--ayuda" or "-h" or "--help":
                Console.WriteLine(
                    "Uso: VedrunaFS.GeneradorEstatico [--salida sitio] [--cache datos-cache] " +
                    "[--forzar] [--fixtures carpeta | --datos datos.json]");
                return null;
            default:
                Console.Error.WriteLine($"Argumento no reconocido o incompleto: {args[i]}");
                Console.Error.WriteLine(
                    "Uso: VedrunaFS.GeneradorEstatico [--salida sitio] [--cache datos-cache] " +
                    "[--forzar] [--fixtures carpeta | --datos datos.json]");
                return null;
        }
    }

    if (fixtures is not null && datosJson is not null)
    {
        Console.Error.WriteLine("Elige un solo modo sin red: --fixtures o --datos.");
        return null;
    }

    return new Argumentos(salida, cache, forzar, fixtures, datosJson);
}
