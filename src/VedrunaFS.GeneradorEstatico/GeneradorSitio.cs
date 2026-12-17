using System.Globalization;
using System.Text;
using VedrunaFS.Core;

namespace VedrunaFS.GeneradorEstatico;

/// <summary>
/// Opciones de presentación del sitio estático: equipo que se sigue, URL
/// de la fuente que se cita e instante de generación (inyectable para que
/// las pruebas sean deterministas).
/// </summary>
/// <param name="NombreEquipoObjetivo">Equipo centrado en la portada, p. ej. «C.D. Vedruna F.S.».</param>
/// <param name="UrlFuente">
/// URL de la competición en SoloFutSal que se enlaza al citar la fuente.
/// </param>
/// <param name="GeneradoEl">Instante en que se genera el sitio (se muestra en hora de Madrid).</param>
public sealed record OpcionesSitio(
    string NombreEquipoObjetivo,
    string UrlFuente,
    DateTimeOffset GeneradoEl);

/// <summary>
/// Convierte los datos de la competición en el sitio HTML estático que se
/// publica en GitHub Pages: portada del Vedruna, clasificación, resultados
/// por jornada, calendario del equipo, novedades y una página «Sobre esta
/// web». Es lógica pura (sin red ni disco) para poder probarla con datos
/// de ejemplo.
///
/// Decisiones de diseño para Pages:
/// <list type="bullet">
/// <item>Todos los enlaces internos y el CSS son relativos y las páginas
/// viven en la raíz del sitio, así funciona igual bajo la subruta de un
/// proyecto de Pages (<c>/vedruna-fs/</c>) que en un dominio propio.</item>
/// <item>Cada página cita «Datos de SoloFutSal (salacanario.es)» con
/// enlace, como piden sus condiciones para que los clubes usen su
/// contenido, y muestra la fecha y hora de actualización.</item>
/// <item>No hay goleadores, sanciones ni plantilla: no están en
/// SoloFutSal y no se extrae nada de la federación. La página «Sobre esta
/// web» lo explica y enlaza a ffrm.es solo a título informativo.</item>
/// <item>Todo texto procedente de la fuente se escapa como HTML antes de
/// insertarlo.</item>
/// </list>
/// </summary>
public static class GeneradorSitio
{
    /// <summary>Cultura de presentación: fechas y números en español.</summary>
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>Zona horaria de presentación (la del equipo y su afición).</summary>
    private static readonly TimeZoneInfo ZonaMadrid =
        TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");

    /// <summary>
    /// Avisos manuales de un solo día: fecha/hora de un partido concreto
    /// que SoloFutSal no publica y que Manuel confirma a mano. Cada aviso
    /// lleva su fecha de caducidad incorporada —solo se pinta si el sitio
    /// se genera ese día en hora de Madrid y el próximo partido sigue
    /// siendo ese, sin jugar—, así la regeneración automática cada hora
    /// lo conserva durante el día y al día siguiente desaparece solo,
    /// sin quedar como dato falso ni tocar la fuente.
    /// </summary>
    private static readonly (DateOnly Fecha, int Jornada, string Rival, string Texto)[]
        AvisosManuales =
        {
            // Jueves 17-12-2026, jornada 14 en casa contra el Roldán,
            // confirmado por Manuel; SoloFutSal no da la hora.
            (new DateOnly(2026, 12, 17), 14, "Roldan", "Hoy 21:20"),
        };

    /// <summary>Páginas del menú principal: archivo generado y texto visible.</summary>
    private static readonly (string Archivo, string Texto)[] Menu =
    {
        ("index.html", "Inicio"),
        ("clasificacion.html", "Clasificación"),
        ("resultados.html", "Resultados"),
        ("calendario.html", "Calendario"),
        ("novedades.html", "Novedades"),
        ("sobre.html", "Sobre esta web"),
    };

    /// <summary>
    /// Genera el sitio completo como mapa de ruta relativa → contenido.
    /// Quien llama escribe los archivos donde quiera (en Pages, la carpeta
    /// que sube el workflow).
    /// </summary>
    /// <param name="datos">Datos extraídos de SoloFutSal (con novedades ya calculadas).</param>
    /// <param name="opciones">Equipo objetivo, URL de la fuente e instante de generación.</param>
    /// <returns>Archivos del sitio: páginas HTML, <c>site.css</c> y <c>.nojekyll</c>.</returns>
    public static IReadOnlyDictionary<string, string> Generar(
        DatosCompeticion datos, OpcionesSitio opciones)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(opciones);

        return new Dictionary<string, string>
        {
            ["index.html"] = Pagina(datos, opciones, "index.html",
                "Inicio", Portada(datos, opciones)),
            ["clasificacion.html"] = Pagina(datos, opciones, "clasificacion.html",
                "Clasificación", Clasificacion(datos, opciones)),
            ["resultados.html"] = Pagina(datos, opciones, "resultados.html",
                "Resultados", Resultados(datos, opciones)),
            ["calendario.html"] = Pagina(datos, opciones, "calendario.html",
                "Calendario del Vedruna", Calendario(datos, opciones)),
            ["novedades.html"] = Pagina(datos, opciones, "novedades.html",
                "Novedades", Novedades(datos, opciones)),
            ["sobre.html"] = Pagina(datos, opciones, "sobre.html",
                "Sobre esta web", Sobre(datos, opciones)),
            ["404.html"] = Pagina(datos, opciones, "404.html",
                "Página no encontrada",
                "<h1>Página no encontrada</h1>\n" +
                "<p>Esta dirección no existe en la web del Vedruna. " +
                "<a href=\"index.html\">Volver al inicio</a>.</p>"),
            ["site.css"] = Estilos.Css,
            // Sin esto, GitHub Pages procesa el sitio con Jekyll y puede
            // descartar archivos; el sitio ya viene generado tal cual.
            [".nojekyll"] = string.Empty,
        };
    }

    // ------------------------------------------------------------------
    // Plantilla común
    // ------------------------------------------------------------------

    /// <summary>
    /// Envuelve el contenido de una página con cabecera, menú y pie. El
    /// pie cita la fuente y la fecha de actualización en todas las
    /// páginas, sin excepción.
    /// </summary>
    private static string Pagina(
        DatosCompeticion datos, OpcionesSitio opciones,
        string archivoActual, string titulo, string contenido)
    {
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html>\n<html lang=\"es\">\n<head>\n");
        sb.Append("<meta charset=\"utf-8\" />\n");
        sb.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />\n");
        sb.Append($"<title>{Escapar(titulo)} · Vedruna FS</title>\n");
        sb.Append("<meta name=\"description\" content=\"Resultados, clasificación y calendario " +
                  "del C.D. Vedruna F.S. en la Preferente Autonómica de fútbol sala de Murcia.\" />\n");
        sb.Append("<link rel=\"stylesheet\" href=\"site.css\" />\n");
        sb.Append("</head>\n<body>\n");

        sb.Append("<header class=\"cabecera\">\n<div class=\"contenedor\">\n");
        sb.Append("<a class=\"marca\" href=\"index.html\">" +
                  "<span class=\"marca-escudo\" aria-hidden=\"true\">V</span>" +
                  "<span class=\"marca-texto\">Vedruna <strong>FS</strong></span></a>\n");
        sb.Append("<nav class=\"navegacion\" aria-label=\"Navegación principal\">\n");
        foreach (var (archivo, texto) in Menu)
        {
            var activo = archivo == archivoActual;
            sb.Append($"<a href=\"{archivo}\"{(activo ? " class=\"activo\" aria-current=\"page\"" : string.Empty)}>" +
                      $"{Escapar(texto)}</a>\n");
        }

        sb.Append("</nav>\n</div>\n</header>\n");

        sb.Append("<main class=\"contenedor contenido\">\n");
        sb.Append(contenido);
        if (!contenido.EndsWith('\n'))
        {
            sb.Append('\n');
        }

        sb.Append("</main>\n");

        sb.Append("<footer class=\"pie\">\n<div class=\"contenedor\">\n<p>");
        sb.Append(CitaFuente(opciones));
        sb.Append($" Actualizado el {FechaHora(datos.ActualizadoEl ?? opciones.GeneradoEl)} " +
                  "(hora de Madrid). Sitio estático regenerado automáticamente.");
        sb.Append("</p>\n</div>\n</footer>\n</body>\n</html>\n");
        return sb.ToString();
    }

    /// <summary>
    /// Cita de la fuente tal como piden las condiciones de SoloFutSal para
    /// los clubes: «Datos de SoloFutSal (salacanario.es)» con enlace.
    /// </summary>
    private static string CitaFuente(OpcionesSitio opciones) =>
        "Datos de <a href=\"" + Escapar(opciones.UrlFuente) +
        "\" target=\"_blank\" rel=\"noopener\">SoloFutSal (salacanario.es)</a>.";

    /// <summary>Cita de fuente como párrafo de detalle, para el cuerpo de cada página.</summary>
    private static string ParrafoFuente(OpcionesSitio opciones) =>
        $"<p class=\"detalle\">{CitaFuente(opciones)}</p>\n";

    // ------------------------------------------------------------------
    // Páginas
    // ------------------------------------------------------------------

    /// <summary>
    /// Portada: resumen del Vedruna (posición, puntos, balance, racha),
    /// último resultado, próximo partido, mini clasificación y últimas
    /// novedades.
    /// </summary>
    private static string Portada(DatosCompeticion datos, OpcionesSitio opciones)
    {
        var sb = new StringBuilder();
        var fila = datos.Clasificacion.FirstOrDefault(
            f => EsObjetivo(f.Equipo, opciones));
        // Último jugado y próximo por jornada asignada (la del
        // calendario del club, ya validada/reasignada por posición en
        // el parser) y solo a igualdad por fecha: si las fechas no se
        // parsean, manda la jornada, no el orden de la lista. Con
        // todas las jornadas iguales («Jornada 8») y sin fechas, este
        // orden dejaba el primer partido de la temporada como último
        // resultado.
        var ultimo = datos.CalendarioEquipo
            .Where(p => p.Jugado)
            .OrderByDescending(p => p.Jornada)
            .ThenByDescending(p => p.FechaHora ?? DateTime.MinValue)
            .FirstOrDefault();
        var proximo = datos.CalendarioEquipo
            .Where(p => !p.Jugado)
            .OrderBy(p => p.Jornada)
            .ThenBy(p => p.FechaHora ?? DateTime.MaxValue)
            .FirstOrDefault();

        sb.Append("<section class=\"portada\">\n");
        sb.Append($"<h1>{Escapar(opciones.NombreEquipoObjetivo)}</h1>\n");
        sb.Append("<p class=\"portada-subtitulo\">Resultados, clasificación y calendario " +
                  "en la Preferente Autonómica de fútbol sala de Murcia, jornada " +
                  $"{datos.JornadaActual}.</p>\n</section>\n");

        if (fila is not null)
        {
            sb.Append("<section class=\"resumen\" aria-label=\"Resumen del equipo\">\n");
            sb.Append(Dato($"{fila.Posicion}.º", "Posición"));
            sb.Append(Dato(fila.Puntos.ToString(Cultura), "Puntos"));
            sb.Append(Dato($"{fila.Ganados}G · {fila.Empatados}E · {fila.Perdidos}P", "Balance"));
            if (fila.GolesFavor is { } gf && fila.GolesContra is { } gc)
            {
                sb.Append(Dato($"{gf} - {gc}", "Goles"));
            }

            if (!string.IsNullOrWhiteSpace(fila.Racha))
            {
                sb.Append(Dato(fila.Racha, "Racha"));
            }

            sb.Append("</section>\n");
        }

        sb.Append("<div class=\"columnas\">\n");
        sb.Append("<section class=\"tarjeta\">\n<h2>Último resultado</h2>\n");
        sb.Append(ultimo is null
            ? "<p class=\"detalle\">Todavía no hay resultados del equipo.</p>\n"
            : PartidoDestacado(ultimo, opciones));
        sb.Append("</section>\n");

        sb.Append("<section class=\"tarjeta\">\n<h2>Próximo partido</h2>\n");
        sb.Append(proximo is null
            ? "<p class=\"detalle\">No quedan partidos por jugar en el calendario.</p>\n"
            : PartidoDestacado(proximo, opciones));
        sb.Append("</section>\n</div>\n");

        if (datos.Clasificacion.Count > 0)
        {
            sb.Append("<section class=\"tarjeta\">\n<h2>Clasificación</h2>\n");
            sb.Append(TablaClasificacion(datos.Clasificacion.Take(6).ToList(), opciones));
            sb.Append("<p><a href=\"clasificacion.html\">Ver la clasificación completa</a></p>\n");
            sb.Append("</section>\n");
        }

        if (datos.Novedades.Count > 0)
        {
            sb.Append("<section class=\"tarjeta\">\n<h2>Últimas novedades</h2>\n");
            sb.Append(ListaNovedades(datos.Novedades.Take(5).ToList()));
            sb.Append("<p><a href=\"novedades.html\">Ver todas las novedades</a></p>\n");
            sb.Append("</section>\n");
        }

        sb.Append(ParrafoFuente(opciones));
        return sb.ToString();
    }

    /// <summary>Clasificación completa, con la fila del Vedruna resaltada.</summary>
    private static string Clasificacion(DatosCompeticion datos, OpcionesSitio opciones)
    {
        var sb = new StringBuilder();
        sb.Append($"<h1>Clasificación · Jornada {datos.JornadaActual}</h1>\n");
        sb.Append(datos.Clasificacion.Count == 0
            ? SinDatos("la clasificación")
            : TablaClasificacion(datos.Clasificacion, opciones));
        sb.Append(ParrafoFuente(opciones));
        return sb.ToString();
    }

    /// <summary>
    /// Resultados de todas las jornadas en una página, con índice de
    /// enlaces a cada jornada (anclas) y la jornada actual primero en el
    /// índice para llegar de un toque.
    /// </summary>
    private static string Resultados(DatosCompeticion datos, OpcionesSitio opciones)
    {
        var sb = new StringBuilder();
        sb.Append("<h1>Resultados por jornada</h1>\n");
        if (datos.Partidos.Count == 0)
        {
            sb.Append(SinDatos("los resultados"));
            sb.Append(ParrafoFuente(opciones));
            return sb.ToString();
        }

        var jornadas = datos.Partidos
            .GroupBy(p => p.Jornada)
            .OrderBy(g => g.Key)
            .ToList();

        // Columnas según la vista completa (no por jornada): si la
        // fuente no trae ninguna fecha o ningún pabellón, la columna
        // entera de «Por confirmar»/«—» queda fea y se omite; si solo
        // faltan algunos, la columna se mantiene con «—» discreto.
        var mostrarFecha = datos.Partidos.Any(p => p.FechaHora.HasValue);
        var mostrarPabellon = datos.Partidos.Any(
            p => !string.IsNullOrWhiteSpace(p.Pabellon));

        sb.Append("<nav class=\"selector-jornada\" aria-label=\"Ir a una jornada\">\n");
        foreach (var grupo in jornadas)
        {
            var actual = grupo.Key == datos.JornadaActual ? " class=\"activo\"" : string.Empty;
            var etiqueta = grupo.Key >= 1 ? $"J{grupo.Key}" : "J—";
            sb.Append($"<a{actual} href=\"#jornada-{grupo.Key}\">{etiqueta}</a>\n");
        }

        sb.Append("</nav>\n");

        foreach (var grupo in jornadas)
        {
            sb.Append($"<section class=\"tarjeta\" id=\"jornada-{grupo.Key}\">\n");
            sb.Append(grupo.Key >= 1
                ? $"<h2>Jornada {grupo.Key}</h2>\n"
                : "<h2>Jornada por confirmar</h2>\n");
            sb.Append(TablaPartidos(grupo.ToList(), opciones, mostrarJornada: false,
                mostrarFecha, mostrarPabellon));
            sb.Append("</section>\n");
        }

        sb.Append(ParrafoFuente(opciones));
        return sb.ToString();
    }

    /// <summary>Calendario completo del Vedruna: jugados y por jugar.</summary>
    private static string Calendario(DatosCompeticion datos, OpcionesSitio opciones)
    {
        var sb = new StringBuilder();
        sb.Append($"<h1>Calendario de {Escapar(opciones.NombreEquipoObjetivo)}</h1>\n");
        sb.Append(datos.CalendarioEquipo.Count == 0
            ? SinDatos("el calendario del equipo")
            : TablaPartidos(
                datos.CalendarioEquipo.OrderBy(p => p.Jornada).ToList(),
                opciones, mostrarJornada: true));
        sb.Append(ParrafoFuente(opciones));
        return sb.ToString();
    }

    /// <summary>
    /// Novedades detectadas entre regeneraciones (resultados nuevos o
    /// corregidos y cambios de posición), con los avisos de la última
    /// extracción si los hubo.
    /// </summary>
    private static string Novedades(DatosCompeticion datos, OpcionesSitio opciones)
    {
        var sb = new StringBuilder();
        sb.Append("<h1>Novedades</h1>\n");
        sb.Append("<p class=\"detalle\">Cambios detectados al regenerar esta web: " +
                  "resultados nuevos o corregidos y movimientos en la clasificación.</p>\n");

        if (datos.AvisosExtraccion.Count > 0)
        {
            sb.Append("<section class=\"tarjeta aviso\">\n<h2>Avisos de la última actualización</h2>\n");
            sb.Append("<ul class=\"lista-simple\">\n");
            foreach (var aviso in datos.AvisosExtraccion)
            {
                sb.Append($"<li>{Escapar(aviso)}</li>\n");
            }

            sb.Append("</ul>\n</section>\n");
        }

        sb.Append("<section class=\"tarjeta\">\n");
        sb.Append(datos.Novedades.Count == 0
            ? "<p class=\"detalle\">Todavía no se han detectado novedades.</p>\n"
            : ListaNovedades(datos.Novedades));
        sb.Append("</section>\n");
        sb.Append(ParrafoFuente(opciones));
        return sb.ToString();
    }

    /// <summary>
    /// Página honesta sobre la fuente: qué se publica, de dónde sale, qué
    /// no hay (goleadores, sanciones, plantilla) y enlace informativo a
    /// la federación, sin extraer datos de ella.
    /// </summary>
    private static string Sobre(DatosCompeticion datos, OpcionesSitio opciones)
    {
        var sb = new StringBuilder();
        sb.Append("<h1>Sobre esta web</h1>\n");
        sb.Append("<section class=\"tarjeta\">\n");
        sb.Append("<p>Web de seguimiento del <strong>" +
                  Escapar(opciones.NombreEquipoObjetivo) +
                  "</strong> en la Preferente Autonómica de fútbol sala de Murcia: " +
                  "resultados, clasificación, calendario y novedades.</p>\n");
        sb.Append("<p>" + CitaFuente(opciones) +
                  " SoloFutSal permite a clubes y jugadores usar su contenido en su " +
                  "página web citando la fuente, y eso es lo que hace esta web. " +
                  "Se regenera automáticamente cada pocas horas, pidiendo las páginas " +
                  "con pausa y caché, sin cargar su servidor.</p>\n");
        sb.Append("<p>Los goleadores, las sanciones y la plantilla no están en " +
                  "SoloFutSal, así que no aparecen aquí. Para esa información oficial " +
                  "puedes consultar la web de la federación: " +
                  "<a href=\"https://www.ffrm.es\" target=\"_blank\" rel=\"noopener\">ffrm.es</a> " +
                  "(enlace informativo; esta web no extrae datos de la federación).</p>\n");
        sb.Append($"<p class=\"detalle\">Última actualización: {FechaHora(datos.ActualizadoEl ?? opciones.GeneradoEl)} " +
                  "(hora de Madrid), jornada " + datos.JornadaActual + ".</p>\n");
        sb.Append("</section>\n");
        return sb.ToString();
    }

    // ------------------------------------------------------------------
    // Bloques reutilizables
    // ------------------------------------------------------------------

    /// <summary>Tarjeta de dato del resumen de portada (valor grande y etiqueta).</summary>
    private static string Dato(string valor, string etiqueta) =>
        "<div class=\"tarjeta dato\">" +
        $"<span class=\"dato-valor\">{Escapar(valor)}</span>" +
        $"<span class=\"dato-etiqueta\">{Escapar(etiqueta)}</span></div>\n";

    /// <summary>Partido destacado de portada: jornada, equipos, marcador y detalle.</summary>
    private static string PartidoDestacado(Partido partido, OpcionesSitio opciones)
    {
        var sb = new StringBuilder();
        sb.Append(partido.Jornada >= 1
            ? $"<p class=\"detalle\">Jornada {partido.Jornada}</p>\n"
            : "<p class=\"detalle\">Jornada por confirmar</p>\n");
        sb.Append("<p class=\"partido\">");
        sb.Append(NombreEquipo(partido.Local, opciones));
        sb.Append($" <span class=\"marcador\">{Marcador(partido)}</span> ");
        sb.Append(NombreEquipo(partido.Visitante, opciones));
        sb.Append("</p>\n");
        // Detalle solo con lo que consta: sin fecha no se pinta un
        // «Por confirmar» suelto; si tampoco hay pabellón, no hay
        // línea de detalle.
        var detalle = new List<string>();
        if (AvisoManual(partido, opciones) is { } aviso)
        {
            detalle.Add(Escapar(aviso));
        }
        else if (partido.FechaHora.HasValue)
        {
            detalle.Add(FechaHoraPartido(partido.FechaHora));
        }

        if (!string.IsNullOrWhiteSpace(partido.Pabellon))
        {
            detalle.Add(Escapar(partido.Pabellon));
        }

        if (detalle.Count > 0)
        {
            sb.Append($"<p class=\"detalle\">{string.Join(" · ", detalle)}</p>\n");
        }

        return sb.ToString();
    }

    /// <summary>
    /// Texto del aviso manual vigente para este partido, o <c>null</c> si
    /// no hay ninguno: el aviso solo vale el día indicado en hora de
    /// Madrid, para esa jornada y ese rival, y mientras el partido siga
    /// sin jugar. En cuanto el resultado entra en SoloFutSal, el aviso
    /// deja de pintarse aunque aún sea el mismo día.
    /// </summary>
    private static string? AvisoManual(Partido partido, OpcionesSitio opciones)
    {
        if (partido.Jugado)
        {
            return null;
        }

        var hoyMadrid = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(opciones.GeneradoEl, ZonaMadrid).DateTime);
        foreach (var aviso in AvisosManuales)
        {
            var esEsePartido = aviso.Jornada == partido.Jornada &&
                (SinAcentos(partido.Local).Contains(aviso.Rival, StringComparison.OrdinalIgnoreCase) ||
                 SinAcentos(partido.Visitante).Contains(aviso.Rival, StringComparison.OrdinalIgnoreCase));
            if (aviso.Fecha == hoyMadrid && esEsePartido)
            {
                return aviso.Texto;
            }
        }

        return null;
    }

    /// <summary>
    /// Tabla de clasificación con la fila del equipo objetivo resaltada.
    /// </summary>
    private static string TablaClasificacion(
        IReadOnlyList<ClasificacionEquipo> filas, OpcionesSitio opciones)
    {
        var sb = new StringBuilder();
        sb.Append("<div class=\"tabla-envoltura\">\n<table>\n<thead><tr>");
        sb.Append("<th class=\"numero\">#</th><th>Equipo</th>" +
                  "<th class=\"numero\">Pts</th><th class=\"numero\">PJ</th>" +
                  "<th class=\"numero\">G</th><th class=\"numero\">E</th>" +
                  "<th class=\"numero\">P</th><th class=\"numero\">GF</th>" +
                  "<th class=\"numero\">GC</th><th class=\"numero\">Dif</th>" +
                  "<th>Racha</th>");
        sb.Append("</tr></thead>\n<tbody>\n");
        foreach (var fila in filas)
        {
            var clase = EsObjetivo(fila.Equipo, opciones) ? " class=\"fila-objetivo\"" : string.Empty;
            var diferencia = fila.GolesFavor is { } gf && fila.GolesContra is { } gc
                ? (gf - gc).ToString("+0;-0;0", Cultura)
                : "—";
            sb.Append($"<tr{clase}>");
            sb.Append($"<td class=\"numero\">{fila.Posicion}</td>");
            sb.Append($"<td>{NombreEquipo(fila.Equipo, opciones)}</td>");
            sb.Append($"<td class=\"numero\"><strong>{fila.Puntos}</strong></td>");
            sb.Append($"<td class=\"numero\">{fila.Jugados}</td>");
            sb.Append($"<td class=\"numero\">{fila.Ganados}</td>");
            sb.Append($"<td class=\"numero\">{fila.Empatados}</td>");
            sb.Append($"<td class=\"numero\">{fila.Perdidos}</td>");
            sb.Append($"<td class=\"numero\">{NumeroOGuion(fila.GolesFavor)}</td>");
            sb.Append($"<td class=\"numero\">{NumeroOGuion(fila.GolesContra)}</td>");
            sb.Append($"<td class=\"numero\">{diferencia}</td>");
            sb.Append($"<td>{Escapar(string.IsNullOrWhiteSpace(fila.Racha) ? "—" : fila.Racha)}</td>");
            sb.Append("</tr>\n");
        }

        sb.Append("</tbody>\n</table>\n</div>\n");
        return sb.ToString();
    }

    /// <summary>
    /// Tabla de partidos; los del equipo objetivo van resaltados y los
    /// pendientes atenuados. Las columnas Fecha y Pabellón solo se
    /// muestran si algún partido de la vista trae ese dato (quien llama
    /// puede fijarlo para toda la vista; si no, se deduce de esta
    /// tabla): una columna entera de «Por confirmar» queda fea.
    /// </summary>
    private static string TablaPartidos(
        IReadOnlyList<Partido> partidos, OpcionesSitio opciones, bool mostrarJornada,
        bool? mostrarFecha = null, bool? mostrarPabellon = null)
    {
        var conFecha = mostrarFecha ?? partidos.Any(p => p.FechaHora.HasValue);
        var conPabellon = mostrarPabellon ??
            partidos.Any(p => !string.IsNullOrWhiteSpace(p.Pabellon));

        var sb = new StringBuilder();
        sb.Append("<div class=\"tabla-envoltura\">\n<table>\n<thead><tr>");
        if (mostrarJornada)
        {
            sb.Append("<th class=\"numero\">Jor.</th>");
        }

        if (conFecha)
        {
            sb.Append("<th>Fecha</th>");
        }

        sb.Append("<th>Local</th><th class=\"numero\">Resultado</th><th>Visitante</th>");
        if (conPabellon)
        {
            sb.Append("<th>Pabellón</th>");
        }
        sb.Append("</tr></thead>\n<tbody>\n");
        foreach (var partido in partidos)
        {
            var clases = new List<string>();
            if (EsObjetivo(partido.Local, opciones) || EsObjetivo(partido.Visitante, opciones))
            {
                clases.Add("fila-objetivo");
            }

            if (!partido.Jugado)
            {
                clases.Add("fila-pendiente");
            }

            var clase = clases.Count == 0
                ? string.Empty
                : $" class=\"{string.Join(' ', clases)}\"";
            sb.Append($"<tr{clase}>");
            if (mostrarJornada)
            {
                sb.Append(partido.Jornada >= 1
                    ? $"<td class=\"numero\">{partido.Jornada}</td>"
                    : "<td class=\"numero\">—</td>");
            }

            if (conFecha)
            {
                sb.Append($"<td>{FechaHoraPartido(partido.FechaHora)}</td>");
            }

            sb.Append($"<td>{NombreEquipo(partido.Local, opciones)}</td>");
            sb.Append($"<td class=\"numero\"><strong>{Marcador(partido)}</strong></td>");
            sb.Append($"<td>{NombreEquipo(partido.Visitante, opciones)}</td>");
            if (conPabellon)
            {
                sb.Append($"<td>{Escapar(string.IsNullOrWhiteSpace(partido.Pabellon) ? "—" : partido.Pabellon)}</td>");
            }
            sb.Append("</tr>\n");
        }

        sb.Append("</tbody>\n</table>\n</div>\n");
        return sb.ToString();
    }

    /// <summary>Lista de novedades con fecha de detección en hora de Madrid.</summary>
    private static string ListaNovedades(IReadOnlyList<Novedad> novedades)
    {
        var sb = new StringBuilder();
        sb.Append("<ul class=\"lista-novedades\">\n");
        foreach (var novedad in novedades)
        {
            sb.Append("<li>\n<div class=\"novedad-cabecera\">");
            sb.Append($"<span class=\"etiqueta\">{Escapar(EtiquetaNovedad(novedad.Tipo))}</span>");
            sb.Append($"<strong>{Escapar(novedad.Titulo)}</strong>");
            sb.Append($"<span class=\"detalle\">{FechaHora(novedad.DetectadaEl)}</span>");
            sb.Append("</div>\n");
            sb.Append($"<p>{Escapar(novedad.Detalle)}</p>\n</li>\n");
        }

        sb.Append("</ul>\n");
        return sb.ToString();
    }

    /// <summary>Etiqueta legible del tipo de novedad que produce el detector.</summary>
    private static string EtiquetaNovedad(string tipo) => tipo switch
    {
        "PrimeraExtraccion" => "Inicio",
        "ResultadoNuevo" => "Resultado",
        "ResultadoModificado" => "Corrección",
        "CambioPosicion" => "Clasificación",
        _ => "Novedad",
    };

    /// <summary>Aviso de sección sin datos (extracción vacía o aún sin partidos).</summary>
    private static string SinDatos(string seccion) =>
        $"<section class=\"tarjeta aviso\"><p>Todavía no hay datos de {Escapar(seccion)}. " +
        "La web se regenera automáticamente; vuelve en unas horas.</p></section>\n";

    // ------------------------------------------------------------------
    // Formato y utilidades
    // ------------------------------------------------------------------

    /// <summary>
    /// Nombre de equipo escapado, en negrita azul si es el equipo objetivo.
    /// </summary>
    private static string NombreEquipo(string nombre, OpcionesSitio opciones) =>
        EsObjetivo(nombre, opciones)
            ? $"<span class=\"equipo-objetivo\">{Escapar(nombre)}</span>"
            : Escapar(nombre);

    /// <summary>
    /// Indica si un nombre corresponde al equipo objetivo. Basta con que
    /// contenga la palabra distintiva («Vedruna») sin acentos ni
    /// mayúsculas, porque la fuente varía prefijos y siglas; misma idea
    /// que <c>UtilidadesEquipo</c> de la web Razor.
    /// </summary>
    private static bool EsObjetivo(string? nombre, OpcionesSitio opciones)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return false;
        }

        var distintiva = PalabraDistintiva(opciones.NombreEquipoObjetivo);
        return distintiva.Length >= 4 &&
               SinAcentos(nombre).Contains(distintiva, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Palabra más larga del nombre del equipo objetivo («Vedruna» en
    /// «C.D. Vedruna F.S.»), que es la que lo distingue de los demás.
    /// </summary>
    private static string PalabraDistintiva(string nombreEquipo) =>
        SinAcentos(nombreEquipo)
            .Split(new[] { ' ', '.', '-' }, StringSplitOptions.RemoveEmptyEntries)
            .OrderByDescending(p => p.Length)
            .FirstOrDefault() ?? string.Empty;

    /// <summary>Quita acentos descomponiendo el texto (forma D) y descartando marcas.</summary>
    private static string SinAcentos(string texto)
    {
        var descompuesto = texto.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(descompuesto.Length);
        foreach (var caracter in descompuesto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(caracter) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(caracter);
            }
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Marcador «3 - 2», o «vs» si el partido aún no se ha jugado.</summary>
    private static string Marcador(Partido partido) =>
        partido.GolesLocal is { } local && partido.GolesVisitante is { } visitante
            ? $"{local} - {visitante}"
            : "vs";

    /// <summary>Número o guión si es nulo, para celdas de tabla.</summary>
    private static string NumeroOGuion(int? numero) =>
        numero?.ToString(Cultura) ?? "—";

    /// <summary>
    /// Fecha y hora de un partido en español, o «—» discreto si no
    /// consta (la columna entera se omite cuando ningún partido de la
    /// vista trae fecha). Las horas 00:00 de SoloFutSal son partidos
    /// lejanos sin hora confirmada: se muestra solo la fecha.
    /// </summary>
    private static string FechaHoraPartido(DateTime? fechaHora)
    {
        if (fechaHora is not { } fecha)
        {
            return "—";
        }

        return fecha.TimeOfDay == TimeSpan.Zero
            ? fecha.ToString("ddd dd/MM/yyyy", Cultura)
            : fecha.ToString("ddd dd/MM/yyyy HH:mm", Cultura);
    }

    /// <summary>Instante en hora de Madrid, formato español corto.</summary>
    private static string FechaHora(DateTimeOffset instante) =>
        TimeZoneInfo.ConvertTime(instante, ZonaMadrid)
            .ToString("dd/MM/yyyy HH:mm", Cultura);

    /// <summary>
    /// Escapa texto procedente de la fuente antes de insertarlo en el
    /// HTML. Solo se sustituyen los caracteres con significado en HTML
    /// (<c>&amp;</c>, <c>&lt;</c>, <c>&gt;</c> y las comillas, porque el
    /// texto también va dentro de atributos); el resto se conserva tal
    /// cual, en UTF-8, como declara la cabecera de cada página. No se usa
    /// <c>WebUtility.HtmlEncode</c> porque convierte las vocales
    /// acentuadas, la «ñ», el «º» de «1.º» o el «·» en entidades
    /// numéricas (<c>&amp;#186;</c>), que el navegador pinta igual pero
    /// dejan el HTML ilegible y rompen cualquier búsqueda de texto.
    /// </summary>
    private static string Escapar(string? texto) =>
        (texto ?? string.Empty)
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&#39;");
}
