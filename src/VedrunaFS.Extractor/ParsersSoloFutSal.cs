using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using VedrunaFS.Core;

namespace VedrunaFS.Extractor;

/// <summary>
/// Datos de la ficha de un club en SoloFutSal: identidad, situación en la
/// tabla si la página la resume y su calendario de partidos. La plantilla
/// no viene de aquí (SoloFutSal no la publica útil): sigue viniendo de la
/// FFRM en el reparto mixto de fuentes.
/// </summary>
public class DatosClubSoloFutSal
{
    /// <summary>Nombre del club tal como aparece en su ficha.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Localidad del club, si la ficha la indica.</summary>
    public string? Localidad { get; set; }

    /// <summary>Posición en la clasificación según el resumen de la ficha, si consta.</summary>
    public int? Posicion { get; set; }

    /// <summary>Puntos según el resumen de la ficha, si constan.</summary>
    public int? Puntos { get; set; }

    /// <summary>Partidos del club en su calendario (jugados y por jugar).</summary>
    public List<Partido> Calendario { get; set; } = new();

    /// <summary>URL de la ficha de la que se extrajeron los datos.</summary>
    public string? UrlFuente { get; set; }
}

/// <summary>
/// Parsers del HTML de SoloFutSal (salacanario.es): clasificación,
/// calendario/resultados y ficha del club. Son funciones puras (HTML
/// entra, modelos de <see cref="VedrunaFS.Core"/> salen, sin red) y
/// localizan las tablas por sus cabeceras, aceptando las abreviaturas
/// habituales de SoloFutSal (PJ, Pts, G/E/P, GF/GC…).
/// </summary>
/// <remarks>
/// En el reparto mixto, SoloFutSal aporta resultados, calendario y
/// clasificación citando la fuente; goleadores, sanciones, plantilla y
/// actas siguen viniendo de ffrm.es. Por eso estos parsers no rellenan
/// <see cref="Partido.CodActa"/> ni <see cref="Partido.UrlActa"/> con los
/// enlaces de acta de SoloFutSal (solo traen el marcador): el acta oficial
/// la enlaza después la extracción de la FFRM.
/// </remarks>
public static partial class ParsersSoloFutSal
{
    // ------------------------------------------------------------------
    // API pública
    // ------------------------------------------------------------------

    /// <summary>Parsea la tabla de clasificación de SoloFutSal.</summary>
    /// <param name="html">HTML de la página de clasificación.</param>
    public static List<ClasificacionEquipo> ParsearClasificacion(string html)
    {
        var doc = Cargar(html);
        var resultado = new List<ClasificacionEquipo>();

        var tabla = BuscarTablaClasificacion(doc);
        if (tabla is null)
        {
            return resultado;
        }

        var (columnas, filas) = LeerTabla(tabla);
        foreach (var fila in filas)
        {
            var equipo = NombreEquipoEnCelda(fila, columnas, "equipo");
            if (string.IsNullOrWhiteSpace(equipo) || EsCabeceraRepetida(equipo))
            {
                continue;
            }

            resultado.Add(new ClasificacionEquipo
            {
                Posicion = EnteroCelda(fila, columnas, "posicion") ?? resultado.Count + 1,
                Equipo = equipo,
                Puntos = EnteroCelda(fila, columnas, "puntos") ?? 0,
                Jugados = EnteroCelda(fila, columnas, "jugados") ?? 0,
                Ganados = EnteroCelda(fila, columnas, "ganados") ?? 0,
                Empatados = EnteroCelda(fila, columnas, "empatados") ?? 0,
                Perdidos = EnteroCelda(fila, columnas, "perdidos") ?? 0,
                GolesFavor = EnteroCelda(fila, columnas, "golesFavor"),
                GolesContra = EnteroCelda(fila, columnas, "golesContra"),
                // SoloFutSal no publica puntos de sanción: quedan a 0 y la
                // sanción propiamente dicha viene de la FFRM.
                PuntosSancion = EnteroCelda(fila, columnas, "puntosSancion") ?? 0,
                Racha = RachaCelda(fila, columnas),
            });
        }

        return resultado;
    }

    /// <summary>
    /// Parsea el calendario completo de la competición: las 30 jornadas en
    /// una página, con resultados de los partidos jugados y fecha, hora y
    /// pabellón de los próximos cuando constan.
    /// </summary>
    /// <param name="html">HTML de la página de calendario.</param>
    /// <param name="urlFuente">URL de la página, para citar la fuente en cada partido.</param>
    public static List<Partido> ParsearCalendario(string html, string? urlFuente = null) =>
        ParsearPartidos(html, urlFuente);

    /// <summary>
    /// Parsear los resultados es parsear el calendario: SoloFutSal publica
    /// en la misma página los partidos jugados con su marcador y los
    /// pendientes con su cita.
    /// </summary>
    /// <param name="html">HTML de la página de calendario o de la jornada.</param>
    /// <param name="urlFuente">URL de la página, para citar la fuente en cada partido.</param>
    public static List<Partido> ParsearResultados(string html, string? urlFuente = null) =>
        ParsearPartidos(html, urlFuente);

    /// <summary>
    /// Parsear la ficha del club: nombre, localidad, resumen de posición y
    /// puntos si la página lo trae, y su calendario de partidos.
    /// </summary>
    /// <param name="html">HTML de la ficha del club.</param>
    /// <param name="urlFuente">URL de la ficha.</param>
    public static DatosClubSoloFutSal ParsearClub(string html, string? urlFuente = null)
    {
        var doc = Cargar(html);
        var club = new DatosClubSoloFutSal { UrlFuente = urlFuente };

        club.Nombre =
            doc.DocumentNode.SelectNodes("//h1|//h2")
                ?.Select(n => Limpiar(n.InnerText))
                .FirstOrDefault(t => !string.IsNullOrWhiteSpace(t))
            ?? Limpiar(doc.DocumentNode.SelectSingleNode("//title")?.InnerText)
            ?? string.Empty;

        var textoPagina = Limpiar(doc.DocumentNode.InnerText) ?? string.Empty;
        club.Localidad = BuscarLocalidad(doc, textoPagina);
        (club.Posicion, club.Puntos) = BuscarResumenClasificacion(textoPagina);

        var partidos = ParsearPartidos(html, urlFuente);
        if (!string.IsNullOrWhiteSpace(club.Nombre))
        {
            var delClub = partidos
                .Where(p => CoincidenNombres(p.Local, club.Nombre)
                            || CoincidenNombres(p.Visitante, club.Nombre))
                .ToList();
            // Si el filtro deja la lista vacía (nombre de ficha distinto
            // del usado en el calendario), se conservan todos: la ficha de
            // un club solo debería listar sus partidos.
            club.Calendario = delClub.Count > 0 ? delClub : partidos;
        }
        else
        {
            club.Calendario = partidos;
        }

        return club;
    }

    // ------------------------------------------------------------------
    // Partidos (calendario y resultados)
    // ------------------------------------------------------------------

    /// <summary>
    /// Lee los partidos de todas las tablas de la página, tomando la
    /// jornada del encabezado o ancla que precede a cada tabla (o de su
    /// columna de jornada). Si no hay tablas de partidos, recurre a los
    /// enlaces de acta/previa de SoloFutSal y a su contenedor.
    /// </summary>
    private static List<Partido> ParsearPartidos(string html, string? urlFuente)
    {
        var doc = Cargar(html);
        var resultado = new List<Partido>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var tablas = doc.DocumentNode.SelectNodes("//table");
        if (tablas is not null)
        {
            foreach (var tabla in tablas)
            {
                var jornadaContexto = JornadaDeContexto(tabla);
                var (columnas, filas) = LeerTabla(tabla);
                foreach (var fila in filas)
                {
                    var partido = PartidoDesdeFila(fila, columnas, jornadaContexto, urlFuente);
                    if (partido is not null && vistos.Add(ClavePartido(partido)))
                    {
                        resultado.Add(partido);
                    }
                }
            }
        }

        if (resultado.Count == 0)
        {
            foreach (var partido in PartidosDesdeEnlaces(doc, urlFuente))
            {
                if (vistos.Add(ClavePartido(partido)))
                {
                    resultado.Add(partido);
                }
            }
        }

        return resultado
            .OrderBy(p => p.Jornada)
            .ThenBy(p => p.FechaHora ?? DateTime.MaxValue)
            .ToList();
    }

    /// <summary>Clave para no duplicar un partido si aparece en varias tablas o pestañas.</summary>
    private static string ClavePartido(Partido partido) =>
        $"{partido.Jornada}|{Normalizar(partido.Local)}|{Normalizar(partido.Visitante)}";

    /// <summary>
    /// Construye un partido desde una fila de tabla, usando las columnas
    /// reconocidas y, si faltan local/visitante, infiriéndolos de la celda
    /// del marcador. Devuelve <c>null</c> si la fila no es un partido.
    /// </summary>
    private static Partido? PartidoDesdeFila(
        List<Celda> fila,
        Dictionary<string, int> columnas,
        int jornadaContexto,
        string? urlFuente)
    {
        var local = NombreEquipoEnCelda(fila, columnas, "local");
        var visitante = NombreEquipoEnCelda(fila, columnas, "visitante");
        var (golesLocal, golesVisitante) = ParsearMarcador(TextoCelda(fila, columnas, "resultado"));

        if (string.IsNullOrWhiteSpace(local) || string.IsNullOrWhiteSpace(visitante))
        {
            // Fila sin cabeceras claras: se busca la celda del marcador (o
            // un «vs») y los equipos son las celdas con texto a sus lados.
            var indiceMarcador = fila.FindIndex(c =>
                c.Texto is not null
                && (Regex.IsMatch(c.Texto, @"^\d{1,2}\s*[-–—]\s*\d{1,2}$")
                    || Normalizar(c.Texto) is "vs" or "v"));
            if (indiceMarcador < 0)
            {
                return null;
            }

            (golesLocal, golesVisitante) = ParsearMarcador(fila[indiceMarcador].Texto);
            local ??= fila.Take(indiceMarcador)
                .Select(c => NombreEquipoEnNodo(c.Nodo, c.Texto))
                .LastOrDefault(t => !string.IsNullOrWhiteSpace(t) && ParsearFecha(t, null) is null);
            visitante ??= fila.Skip(indiceMarcador + 1)
                .Select(c => NombreEquipoEnNodo(c.Nodo, c.Texto))
                .FirstOrDefault(t => !string.IsNullOrWhiteSpace(t) && ParsearFecha(t, null) is null);
        }

        if (string.IsNullOrWhiteSpace(local) || string.IsNullOrWhiteSpace(visitante)
            || EsCabeceraRepetida(local) || EsCabeceraRepetida(visitante))
        {
            return null;
        }

        // Goles en columnas separadas, si la tabla los reparte así.
        golesLocal ??= EnteroCelda(fila, columnas, "golesLocal");
        golesVisitante ??= EnteroCelda(fila, columnas, "golesVisitante");

        var fecha = ParsearFecha(
            TextoCelda(fila, columnas, "fecha"),
            TextoCelda(fila, columnas, "hora"));
        if (fecha is null)
        {
            foreach (var celda in fila)
            {
                fecha = ParsearFecha(celda.Texto, TextoCelda(fila, columnas, "hora"));
                if (fecha is not null)
                {
                    break;
                }
            }
        }

        return new Partido
        {
            Jornada = EnteroCelda(fila, columnas, "jornada") ?? jornadaContexto,
            // Sin CodActa ni UrlActa de SoloFutSal: el acta oficial es de
            // la FFRM y se enlaza en la extracción mixta.
            Local = local,
            Visitante = visitante,
            GolesLocal = golesLocal,
            GolesVisitante = golesVisitante,
            FechaHora = fecha,
            Pabellon = TextoCelda(fila, columnas, "pabellon"),
            UrlFuente = urlFuente,
        };
    }

    /// <summary>
    /// Respaldo sin tablas: cada enlace a <c>/actas/…</c> o
    /// <c>/previa/…</c> cuelga de un contenedor con los dos equipos
    /// enlazados a su ficha de club, el marcador y la cita.
    /// </summary>
    private static IEnumerable<Partido> PartidosDesdeEnlaces(HtmlDocument doc, string? urlFuente)
    {
        var enlaces = doc.DocumentNode.SelectNodes(
            "//a[contains(@href,'/actas/') or contains(@href,'/previa/')]");
        if (enlaces is null)
        {
            yield break;
        }

        foreach (var enlace in enlaces)
        {
            // Subir hasta un contenedor con al menos dos enlaces de club.
            var contenedor = enlace.ParentNode;
            List<HtmlNode>? clubes = null;
            for (var nivel = 0; nivel < 6 && contenedor is not null; nivel++)
            {
                clubes = contenedor.SelectNodes(".//a[contains(@href,'/clubs/')]")?.ToList();
                if (clubes is { Count: >= 2 })
                {
                    break;
                }

                contenedor = contenedor.ParentNode;
            }

            if (contenedor is null || clubes is not { Count: >= 2 })
            {
                continue;
            }

            var local = Limpiar(clubes[0].InnerText);
            var visitante = Limpiar(clubes[1].InnerText);
            if (string.IsNullOrWhiteSpace(local) || string.IsNullOrWhiteSpace(visitante))
            {
                continue;
            }

            var texto = Limpiar(contenedor.InnerText) ?? string.Empty;
            var (golesLocal, golesVisitante) = ParsearMarcadorEnTexto(texto);
            yield return new Partido
            {
                Jornada = JornadaDeContexto(contenedor),
                Local = local,
                Visitante = visitante,
                GolesLocal = golesLocal,
                GolesVisitante = golesVisitante,
                FechaHora = ParsearFecha(texto, null),
                UrlFuente = urlFuente,
            };
        }
    }

    /// <summary>
    /// Jornada que anuncia el contexto de un nodo: su propio id/clase, el
    /// de un ancestro o el encabezado/ancla «Jornada N» más cercano por
    /// encima. <c>0</c> si no consta.
    /// </summary>
    private static int JornadaDeContexto(HtmlNode nodo)
    {
        for (var actual = nodo; actual is not null; actual = actual.ParentNode)
        {
            var jornada = JornadaEnTexto(
                $"{actual.GetAttributeValue("id", string.Empty)} " +
                $"{actual.GetAttributeValue("class", string.Empty)}");
            if (jornada > 0)
            {
                return jornada;
            }
        }

        var encabezado = nodo.SelectSingleNode(
            "preceding::*[self::h1 or self::h2 or self::h3 or self::h4 or self::h5 or self::h6][1]");
        var desdeEncabezado = JornadaEnTexto(
            $"{encabezado?.GetAttributeValue("id", string.Empty)} {encabezado?.InnerText}");
        if (desdeEncabezado > 0)
        {
            return desdeEncabezado;
        }

        var ancla = nodo.SelectSingleNode("preceding::a[@id][1]");
        return JornadaEnTexto(ancla?.GetAttributeValue("id", string.Empty));
    }

    /// <summary>Número tras «jornada» en un texto o ancla («jornada-23713» no vale: es un id).</summary>
    private static int JornadaEnTexto(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return 0;
        }

        // «Jornada 13» o «jornada_13», pero no el id interno de SoloFutSal
        // («jornada-23713»): un número de jornada de liga tiene 1-2 cifras.
        var m = Regex.Match(texto, @"jornada[\s_]*(\d{1,2})(?!\d)", RegexOptions.IgnoreCase);
        return m.Success && int.TryParse(m.Groups[1].Value, out var jornada) ? jornada : 0;
    }

    // ------------------------------------------------------------------
    // Ficha del club
    // ------------------------------------------------------------------

    /// <summary>Localidad del club: etiqueta «Localidad: …» o texto junto al nombre.</summary>
    private static string? BuscarLocalidad(HtmlDocument doc, string textoPagina)
    {
        var m = Regex.Match(textoPagina, @"Localidad\s*:\s*(?<valor>[^·|]{2,60})", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            return Limpiar(m.Groups["valor"].Value);
        }

        var nodo = doc.DocumentNode.SelectSingleNode(
            "//*[contains(translate(@class,'LOCALIDAD','localidad'),'localidad')]");
        return Limpiar(nodo?.InnerText);
    }

    /// <summary>
    /// Posición y puntos del resumen de la ficha («1.º clasificado con 34
    /// puntos», «Posición: 1 · Puntos: 34»…), si la página los resume.
    /// </summary>
    private static (int? Posicion, int? Puntos) BuscarResumenClasificacion(string textoPagina)
    {
        int? posicion = null;
        int? puntos = null;

        var m = Regex.Match(
            textoPagina,
            // El ordinal puede venir compuesto («1.º»), con un solo signo
            // («1º»/«1.») o sin signo («1 clasificado»): se admiten hasta
            // dos signos ordinales entre el número y la palabra.
            @"(?<pos>\d{1,2})\s*(?:[.º°]\s*){0,2}(?:clasificado|posición|puesto)[^0-9]{0,40}(?<pts>\d{1,3})\s*puntos",
            RegexOptions.IgnoreCase);
        if (m.Success)
        {
            posicion = int.Parse(m.Groups["pos"].Value);
            puntos = int.Parse(m.Groups["pts"].Value);
            return (posicion, puntos);
        }

        var mPosicion = Regex.Match(
            textoPagina, @"(?:Posición|Puesto)\s*:\s*(?<pos>\d{1,2})", RegexOptions.IgnoreCase);
        if (mPosicion.Success)
        {
            posicion = int.Parse(mPosicion.Groups["pos"].Value);
        }

        var mPuntos = Regex.Match(
            textoPagina, @"Puntos\s*:\s*(?<pts>\d{1,3})", RegexOptions.IgnoreCase);
        if (mPuntos.Success)
        {
            puntos = int.Parse(mPuntos.Groups["pts"].Value);
        }

        return (posicion, puntos);
    }

    // ------------------------------------------------------------------
    // Infraestructura de tablas por cabeceras
    // ------------------------------------------------------------------

    /// <summary>Una celda leída: su texto limpio y el nodo original (enlaces, iconos…).</summary>
    private sealed record Celda(string? Texto, HtmlNode Nodo);

    /// <summary>
    /// Sinónimos de cabecera por campo lógico, ya normalizados (minúsculas,
    /// sin acentos ni puntuación). Ojo a las abreviaturas de SoloFutSal:
    /// «Pts» son los puntos y «G/E/P» ganados/empatados/perdidos.
    /// </summary>
    private static readonly (string Campo, string[] Sinonimos)[] SinonimosCabecera =
    {
        ("golesLocal", new[] { "goles local", "gl" }),
        ("golesVisitante", new[] { "goles visitante", "gv" }),
        ("golesFavor", new[] { "goles favor", "goles a favor", "gf", "favor" }),
        ("golesContra", new[] { "goles contra", "goles en contra", "gc", "contra" }),
        ("puntosSancion", new[] { "puntos sancion", "ptos sancion", "pts sancion", "sancion puntos" }),
        ("posicion", new[] { "posicion", "pos", "puesto", "#" }),
        ("local", new[] { "local", "equipo local", "casa" }),
        ("visitante", new[] { "visitante", "equipo visitante", "fuera" }),
        ("resultado", new[] { "resultado", "marcador", "res", "tanteo" }),
        ("fecha", new[] { "fecha", "fecha hora", "dia", "fecha y hora" }),
        ("hora", new[] { "hora" }),
        ("jornada", new[] { "jornada", "jor", "j" }),
        ("pabellon", new[] { "pabellon", "campo", "instalacion", "polideportivo", "terreno", "sede", "lugar" }),
        ("equipo", new[] { "equipo", "club", "nombre equipo" }),
        ("puntos", new[] { "puntos", "pts", "ptos", "pt" }),
        ("jugados", new[] { "jugados", "pj", "partidos jugados", "jug" }),
        ("ganados", new[] { "ganados", "pg", "partidos ganados", "gan", "g" }),
        ("empatados", new[] { "empatados", "pe", "partidos empatados", "emp", "e" }),
        ("perdidos", new[] { "perdidos", "pp", "partidos perdidos", "per", "p" }),
        ("racha", new[] { "racha", "ultimos", "ultimos partidos", "forma" }),
    };

    /// <summary>Clasifica un texto de cabecera en un campo lógico, o <c>null</c> si no se reconoce.</summary>
    private static string? ClasificarCabecera(string? texto)
    {
        var cabecera = Normalizar(texto);
        if (cabecera.Length == 0)
        {
            return null;
        }

        foreach (var (campo, sinonimos) in SinonimosCabecera)
        {
            if (sinonimos.Contains(cabecera))
            {
                return campo;
            }
        }

        // Cabecera compuesta («Equipo local (casa)»): contiene un sinónimo
        // largo como palabra completa; las siglas no valen aquí.
        foreach (var (campo, sinonimos) in SinonimosCabecera)
        {
            foreach (var sinonimo in sinonimos)
            {
                if (sinonimo.Length >= 4
                    && Regex.IsMatch(cabecera, $@"(^|\s){Regex.Escape(sinonimo)}(\s|$)"))
                {
                    return campo;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Tabla de clasificación: la que tenga equipo y puntos y más campos
    /// deseables (posición, jugados, GF/GC, racha…) y filas.
    /// </summary>
    private static HtmlNode? BuscarTablaClasificacion(HtmlDocument doc)
    {
        var tablas = doc.DocumentNode.SelectNodes("//table");
        if (tablas is null)
        {
            return null;
        }

        string[] deseables =
            { "posicion", "jugados", "ganados", "empatados", "perdidos", "golesFavor", "golesContra", "racha" };
        HtmlNode? mejor = null;
        var mejorPuntuacion = -1;
        foreach (var tabla in tablas)
        {
            var columnas = MapaColumnas(tabla);
            if (!columnas.ContainsKey("equipo") || !columnas.ContainsKey("puntos"))
            {
                continue;
            }

            var filas = tabla.SelectNodes(".//tr")?.Count ?? 0;
            var puntuacion = deseables.Count(columnas.ContainsKey) * 1000 + filas;
            if (puntuacion > mejorPuntuacion)
            {
                mejorPuntuacion = puntuacion;
                mejor = tabla;
            }
        }

        return mejor;
    }

    /// <summary>Mapa campo lógico → índice de columna según la fila de cabecera.</summary>
    private static Dictionary<string, int> MapaColumnas(HtmlNode tabla)
    {
        var mapa = new Dictionary<string, int>();
        var cabecera = FilaCabecera(tabla);
        if (cabecera is null)
        {
            return mapa;
        }

        var celdas = CeldasDe(cabecera);
        for (var i = 0; i < celdas.Count; i++)
        {
            var campo = ClasificarCabecera(celdas[i].Texto);
            if (campo is not null)
            {
                mapa.TryAdd(campo, i);
            }
        }

        return mapa;
    }

    /// <summary>Primera fila con al menos dos cabeceras reconocibles, o la primera con alguna.</summary>
    private static HtmlNode? FilaCabecera(HtmlNode tabla)
    {
        var filas = tabla.SelectNodes(".//tr");
        if (filas is null)
        {
            return null;
        }

        HtmlNode? primeraConAlguna = null;
        foreach (var fila in filas)
        {
            var reconocidas = CeldasDe(fila).Count(c => ClasificarCabecera(c.Texto) is not null);
            if (reconocidas >= 2)
            {
                return fila;
            }

            if (reconocidas == 1)
            {
                primeraConAlguna ??= fila;
            }
        }

        return primeraConAlguna;
    }

    /// <summary>Lee una tabla: mapa de columnas y filas de datos (sin la cabecera).</summary>
    private static (Dictionary<string, int> Columnas, List<List<Celda>> Filas) LeerTabla(HtmlNode tabla)
    {
        var columnas = MapaColumnas(tabla);
        var cabecera = FilaCabecera(tabla);
        var filas = new List<List<Celda>>();

        var nodosFila = tabla.SelectNodes(".//tr");
        if (nodosFila is null)
        {
            return (columnas, filas);
        }

        var pasadaCabecera = cabecera is null;
        foreach (var nodoFila in nodosFila)
        {
            if (!pasadaCabecera)
            {
                if (nodoFila == cabecera)
                {
                    pasadaCabecera = true;
                }

                continue;
            }

            // Filas de tablas anidadas: solo las directas de esta tabla.
            if (nodoFila.Ancestors("table").FirstOrDefault() != tabla)
            {
                continue;
            }

            var celdas = CeldasDe(nodoFila);
            if (celdas.Count > 0 && celdas.Any(c => !string.IsNullOrWhiteSpace(c.Texto)))
            {
                filas.Add(celdas);
            }
        }

        return (columnas, filas);
    }

    /// <summary>Celdas (th/td) directas de una fila, con el texto limpio.</summary>
    private static List<Celda> CeldasDe(HtmlNode fila)
    {
        var celdas = fila.SelectNodes("./th|./td");
        if (celdas is null)
        {
            return new List<Celda>();
        }

        return celdas.Select(c => new Celda(Limpiar(c.InnerText), c)).ToList();
    }

    /// <summary>Texto de la celda de un campo en una fila, o <c>null</c> si no hay columna o está vacía.</summary>
    private static string? TextoCelda(List<Celda> fila, Dictionary<string, int> columnas, string campo)
    {
        if (!columnas.TryGetValue(campo, out var indice) || indice >= fila.Count)
        {
            return null;
        }

        var texto = fila[indice].Texto;
        return string.IsNullOrWhiteSpace(texto) ? null : texto;
    }

    /// <summary>
    /// Texto de una celda incluyendo <c>title</c>/<c>alt</c>/<c>class</c> de
    /// sus descendientes: la racha puede venir como iconos V/E/D sin texto.
    /// </summary>
    private static string? TextoCeldaConAtributos(
        List<Celda> fila, Dictionary<string, int> columnas, string campo)
    {
        if (!columnas.TryGetValue(campo, out var indice) || indice >= fila.Count)
        {
            return null;
        }

        var nodo = fila[indice].Nodo;
        var partes = new List<string>();
        if (!string.IsNullOrWhiteSpace(fila[indice].Texto))
        {
            partes.Add(fila[indice].Texto!);
        }

        var descendientes = nodo.SelectNodes(".//*");
        if (descendientes is not null)
        {
            foreach (var descendiente in descendientes)
            {
                // Un solo atributo por icono (title, si no alt, si no
                // class): si se sumaran todos, una racha de iconos con
                // título y clase se contaría dos veces.
                foreach (var atributo in new[] { "title", "alt", "class" })
                {
                    var valor = Limpiar(descendiente.GetAttributeValue(atributo, string.Empty));
                    if (!string.IsNullOrWhiteSpace(valor))
                    {
                        partes.Add(valor);
                        break;
                    }
                }
            }
        }

        return partes.Count == 0 ? null : string.Join(' ', partes);
    }

    /// <summary>Entero de la celda de un campo (primer número que aparezca), o <c>null</c>.</summary>
    private static int? EnteroCelda(List<Celda> fila, Dictionary<string, int> columnas, string campo) =>
        ParsearEntero(TextoCelda(fila, columnas, campo));

    /// <summary>
    /// Nombre de equipo de una celda: el texto de su enlace a la ficha del
    /// club si lo hay (sin escudo ni localidad pegada); si no, el texto de
    /// la celda sin un posible número de posición inicial.
    /// </summary>
    private static string? NombreEquipoEnCelda(
        List<Celda> fila, Dictionary<string, int> columnas, string campo)
    {
        if (!columnas.TryGetValue(campo, out var indice) || indice >= fila.Count)
        {
            return null;
        }

        return NombreEquipoEnNodo(fila[indice].Nodo, fila[indice].Texto);
    }

    /// <summary>Nombre de equipo dentro de un nodo, prefiriendo el enlace a <c>/clubs/…</c>.</summary>
    private static string? NombreEquipoEnNodo(HtmlNode nodo, string? textoCelda)
    {
        var enlaceClub = nodo.SelectSingleNode(".//a[contains(@href,'/clubs/')]");
        var nombre = Limpiar(enlaceClub?.InnerText) ?? textoCelda;
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return null;
        }

        // «1 C.D. Vedruna F.S.» con la posición pegada al nombre.
        nombre = Regex.Replace(nombre, @"^\d{1,2}\s*[.º°]?\s+", string.Empty);
        return nombre.Length == 0 ? null : nombre;
    }

    /// <summary>Indica si un texto es en realidad una cabecera repetida dentro de los datos.</summary>
    private static bool EsCabeceraRepetida(string texto) =>
        ClasificarCabecera(texto) is not null && texto.Length <= 20;

    /// <summary>
    /// Racha de una celda sin duplicarla: si el texto ya trae las letras
    /// V/E/D se usan esas; solo si viene como iconos sin texto se miran
    /// los atributos <c>title</c>/<c>alt</c>/<c>class</c>.
    /// </summary>
    private static string? RachaCelda(List<Celda> fila, Dictionary<string, int> columnas)
    {
        var texto = TextoCelda(fila, columnas, "racha");
        var desdeTexto = NormalizarRacha(texto);
        if (desdeTexto is not null && desdeTexto.All(c => c is 'G' or 'E' or 'P'))
        {
            return desdeTexto;
        }

        return NormalizarRacha(TextoCeldaConAtributos(fila, columnas, "racha"));
    }

    /// <summary>
    /// Racha en el formato del resto de la web (G/E/P): SoloFutSal la
    /// publica como V/E/D (victoria/empate/derrota), a veces con iconos.
    /// </summary>
    private static string? NormalizarRacha(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var normalizado = Normalizar(texto);
        var letras = new StringBuilder();
        foreach (var palabra in normalizado.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            switch (palabra)
            {
                case "v" or "g" or "victoria" or "ganado":
                    letras.Append('G');
                    break;
                case "e" or "empate" or "empatado":
                    letras.Append('E');
                    break;
                case "d" or "p" or "derrota" or "perdido":
                    letras.Append('P');
                    break;
                default:
                    // Cadena pegada tipo «vvved» o «ggepg».
                    if (palabra.Length is >= 2 and <= 10
                        && palabra.All(c => c is 'v' or 'g' or 'e' or 'd' or 'p'))
                    {
                        foreach (var c in palabra)
                        {
                            letras.Append(c switch
                            {
                                'v' or 'g' => 'G',
                                'e' => 'E',
                                _ => 'P',
                            });
                        }
                    }

                    break;
            }
        }

        return letras.Length == 0 ? Limpiar(texto) : letras.ToString();
    }

    // ------------------------------------------------------------------
    // Utilidades de texto y valores
    // ------------------------------------------------------------------

    /// <summary>Carga el HTML en un documento de HtmlAgilityPack.</summary>
    private static HtmlDocument Cargar(string html)
    {
        var doc = new HtmlDocument();
        doc.LoadHtml(html ?? string.Empty);
        return doc;
    }

    /// <summary>
    /// Limpia un texto HTML: decodifica entidades, convierte los espacios
    /// duros en normales y colapsa el blanco. <c>null</c> si queda vacío.
    /// </summary>
    private static string? Limpiar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var limpio = HtmlEntity.DeEntitize(texto)
            .Replace('\u00A0', ' ')
            .Replace('\u200B', ' ');
        limpio = Regex.Replace(limpio, @"\s+", " ").Trim();
        return limpio.Length == 0 ? null : limpio;
    }

    /// <summary>
    /// Normaliza para comparar: minúsculas, sin acentos, sin puntuación y
    /// con espacios colapsados («C.D. Vedruna F.S.» → «cd vedruna fs»).
    /// </summary>
    private static string Normalizar(string? texto)
    {
        var limpio = Limpiar(texto);
        if (limpio is null)
        {
            return string.Empty;
        }

        var descompuesto = limpio.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(descompuesto.Length);
        foreach (var c in descompuesto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(c))
            {
                sb.Append(char.ToLowerInvariant(c));
            }
            else if (char.IsWhiteSpace(c))
            {
                sb.Append(' ');
            }
        }

        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Comparación tolerante de nombres de equipo (siglas, acentos y
    /// contención), como la del resto del proyecto.
    /// </summary>
    private static bool CoincidenNombres(string? a, string? b)
    {
        var na = Normalizar(a).Replace(" ", string.Empty);
        var nb = Normalizar(b).Replace(" ", string.Empty);
        if (na.Length == 0 || nb.Length == 0)
        {
            return false;
        }

        if (na == nb)
        {
            return true;
        }

        var (corto, largo) = na.Length <= nb.Length ? (na, nb) : (nb, na);
        return corto.Length >= 4 && largo.Contains(corto);
    }

    /// <summary>Primer entero (con signo opcional) que aparezca en el texto, o <c>null</c>.</summary>
    private static int? ParsearEntero(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var m = Regex.Match(texto, @"-?\d+");
        return m.Success && int.TryParse(m.Value, out var valor) ? valor : null;
    }

    /// <summary>
    /// Marcador «n-n» de una celda de resultado. Devuelve (null, null) si
    /// no hay marcador («-», «vs», «aplazado»…). Las fechas y horas se
    /// retiran antes para no leer un 12:00 como un 12-0.
    /// </summary>
    private static (int? Local, int? Visitante) ParsearMarcador(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return (null, null);
        }

        var m = Regex.Match(
            SinFechaNiHora(texto), @"(?<!\d)(\d{1,2})\s*[-–—]\s*(\d{1,2})(?!\d)");
        return m.Success
            ? (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value))
            : (null, null);
    }

    /// <summary>Marcador dentro de un texto largo (contenedor de partido sin tabla).</summary>
    private static (int? Local, int? Visitante) ParsearMarcadorEnTexto(string texto) =>
        ParsearMarcador(texto);

    /// <summary>Retira fechas y horas de un texto para que no parezcan marcadores.</summary>
    private static string SinFechaNiHora(string texto)
    {
        var sinFecha = Regex.Replace(texto, @"(?<!\d)\d{1,2}[/-]\d{1,2}[/-]\d{2,4}(?!\d)", " ");
        sinFecha = Regex.Replace(sinFecha, @"(?<!\d)\d{4}-\d{1,2}-\d{1,2}(?!\d)", " ");
        return Regex.Replace(sinFecha, @"(?<!\d)\d{1,2}:\d{2}(?::\d{2})?(?!\d)", " ");
    }

    /// <summary>Meses en español, abreviados y completos, para fechas escritas.</summary>
    private static readonly Dictionary<string, int> Meses = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ene"] = 1, ["enero"] = 1,
        ["feb"] = 2, ["febrero"] = 2,
        ["mar"] = 3, ["marzo"] = 3,
        ["abr"] = 4, ["abril"] = 4,
        ["may"] = 5, ["mayo"] = 5,
        ["jun"] = 6, ["junio"] = 6,
        ["jul"] = 7, ["julio"] = 7,
        ["ago"] = 8, ["agosto"] = 8,
        ["sep"] = 9, ["sept"] = 9, ["septiembre"] = 9, ["setiembre"] = 9,
        ["oct"] = 10, ["octubre"] = 10,
        ["nov"] = 11, ["noviembre"] = 11,
        ["dic"] = 12, ["diciembre"] = 12,
    };

    /// <summary>
    /// Fecha de partido en los formatos de SoloFutSal: «11/12/2026»,
    /// «11-12-2026», «2026-12-11» o «11 dic 2026», con hora «21:30» o
    /// «21:30h» en la misma celda o en una de hora aparte. Los partidos
    /// lejanos pueden venir a las 00:00 sin hora confirmada: se conserva
    /// la fecha a medianoche, como hacía la extracción anterior.
    /// </summary>
    private static DateTime? ParsearFecha(string? textoFecha, string? textoHora)
    {
        if (string.IsNullOrWhiteSpace(textoFecha))
        {
            return null;
        }

        int dia, mes, ano;
        var numerica = Regex.Match(
            textoFecha, @"(?<dia>\d{1,2})[/-](?<mes>\d{1,2})[/-](?<ano>\d{4})");
        var iso = Regex.Match(
            textoFecha, @"(?<ano>\d{4})-(?<mes>\d{1,2})-(?<dia>\d{1,2})");
        var escrita = Regex.Match(
            Normalizar(textoFecha),
            @"(?<dia>\d{1,2})\s+(?:de\s+)?(?<mes>[a-z]+)\s+(?:de\s+)?(?<ano>\d{4})");

        if (numerica.Success)
        {
            dia = int.Parse(numerica.Groups["dia"].Value);
            mes = int.Parse(numerica.Groups["mes"].Value);
            ano = int.Parse(numerica.Groups["ano"].Value);
        }
        else if (iso.Success)
        {
            dia = int.Parse(iso.Groups["dia"].Value);
            mes = int.Parse(iso.Groups["mes"].Value);
            ano = int.Parse(iso.Groups["ano"].Value);
        }
        else if (escrita.Success && Meses.TryGetValue(escrita.Groups["mes"].Value, out mes))
        {
            dia = int.Parse(escrita.Groups["dia"].Value);
            ano = int.Parse(escrita.Groups["ano"].Value);
        }
        else
        {
            return null;
        }

        var hora = 0;
        var minuto = 0;
        var textoConHora = string.IsNullOrWhiteSpace(textoHora)
            ? textoFecha
            : $"{textoFecha} {textoHora}";
        var mHora = Regex.Match(textoConHora, @"(?<hora>\d{1,2}):(?<min>\d{2})\s*h?\b");
        if (mHora.Success)
        {
            hora = int.Parse(mHora.Groups["hora"].Value);
            minuto = int.Parse(mHora.Groups["min"].Value);
        }

        try
        {
            return new DateTime(ano, mes, dia, hora, minuto, 0);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
