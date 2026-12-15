using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using VedrunaFS.Core;

namespace VedrunaFS.Extractor;

/// <summary>
/// Datos de la ficha de un club en SoloFutSal: identidad, situación en la
/// tabla si la página la resume y su calendario de partidos. SoloFutSal no
/// publica plantilla, goleadores ni sanciones útiles, y la web no los
/// muestra: su única fuente es SoloFutSal.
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
/// SoloFutSal es la única fuente de la web y se cita como tal en cada
/// sección. Sus enlaces de acta/previa solo se usan como pista para
/// localizar partidos en el respaldo sin tablas; no se extrae ningún
/// dato de actas, goleadores, sanciones ni plantilla, que esta fuente
/// no publica.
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

        // Ya filtrado al club, cada partido es una jornada distinta: si
        // las etiquetas se repiten (p. ej. un «jornada-8» espurio de un
        // ancestro común etiquetó todo igual), se reasignan por el orden
        // publicado. Sin esto la portada enseñaba el primer partido de
        // la temporada como último resultado, etiquetado «Jornada 8».
        CorregirJornadasNoFiables(club.Calendario);
        club.Calendario = club.Calendario
            .OrderBy(partido => partido.Jornada)
            .ThenBy(partido => partido.FechaHora ?? DateTime.MaxValue)
            .ToList();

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
                    // Fila de sección dentro de una tabla única («Jornada
                    // 13» a todo ancho) o fila que anuncia su jornada en
                    // una celda/atributo: manda para esta fila y las
                    // siguientes de la tabla. Sin esto, si el encabezado
                    // no es un h1-h6, todos los partidos salían con
                    // jornada 0 (así se publicó la primera vez).
                    var jornadaFila = JornadaEnFila(fila);
                    if (jornadaFila > 0)
                    {
                        jornadaContexto = jornadaFila;
                    }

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

        // Antes de ordenar: la asignación por posición necesita el
        // orden tal como lo publica SoloFutSal.
        CorregirJornadasNoFiables(resultado);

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

        var hora = HoraEnFila(fila, columnas);
        var fecha = FechaEnAtributos(fila)
            ?? ParsearFecha(TextoCelda(fila, columnas, "fecha"), hora);
        if (fecha is null)
        {
            foreach (var celda in fila)
            {
                fecha = ParsearFecha(celda.Texto, hora);
                if (fecha is not null)
                {
                    break;
                }
            }
        }

        return new Partido
        {
            // Precedencia columna > contexto (que ya incorpora la fila
            // de sección o el atributo de la fila). Antes se usaba
            // Math.Max, así que un valor espurio alto se quedaba pegado
            // a todos los partidos siguientes. Una «jornada» de más de
            // dos cifras es el id interno de SoloFutSal, no la jornada.
            Jornada = EnteroCelda(fila, columnas, "jornada") is { } jornadaColumna
                && jornadaColumna is >= 1 and <= 99
                    ? jornadaColumna
                    : jornadaContexto,
            Local = local,
            Visitante = visitante,
            GolesLocal = golesLocal,
            GolesVisitante = golesVisitante,
            FechaHora = fecha,
            // Sin columna de pabellón, un elemento marcado como tal
            // (class/id «pabellon», «campo», «sede»…) en la fila. No se
            // adivina desde una celda cualquiera: en la web publicada
            // salía «—» y es preferible eso a un pabellón inventado.
            Pabellon = TextoCelda(fila, columnas, "pabellon") ?? PabellonEnFila(fila),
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
            // Primero el texto de la propia tarjeta («Jornada 13» sin
            // encabezado ni atributo); el contexto solo si no lo
            // anuncia, para que la tarjeta anterior no la etiquete.
            var jornada = MencionaVariasJornadas(texto) ? 0 : JornadaEnTexto(texto);
            if (jornada == 0)
            {
                jornada = JornadaDeContexto(contenedor);
            }

            yield return new Partido
            {
                Jornada = jornada,
                Local = local,
                Visitante = visitante,
                GolesLocal = golesLocal,
                GolesVisitante = golesVisitante,
                // <time datetime> o data-fecha de la tarjeta, y si no,
                // la fecha/hora escritas en su texto.
                FechaHora = FechaEnContenedor(contenedor)
                    ?? ParsearFecha(texto, HoraEnNodo(contenedor)),
                Pabellon = PabellonEnNodo(contenedor),
                UrlFuente = urlFuente,
            };
        }
    }

    /// <summary>
    /// Jornada que anuncia el contexto de un nodo: atributos suyos o de
    /// un ancestro (<c>data-jornada</c>, id/clase «jornada-13»…), el
    /// <c>caption</c> de la tabla o un encabezado hermano anterior —sea
    /// h1-h6 o un <c>div</c>/<c>span</c> de tarjeta, que es como lo
    /// publica SoloFutSal—. <c>0</c> si no consta en su sección.
    /// </summary>
    /// <remarks>
    /// La primera publicación salió con todos los partidos en jornada 0
    /// porque solo se miraban encabezados h1-h6 y el id/clase de los
    /// ancestros con el formato «jornada 13»/«jornada_13»: ni el
    /// encabezado de tarjeta ni un id con guión («jornada-13») se
    /// reconocían, y la jornada actual caía al valor por defecto 1.
    /// </remarks>
    private static int JornadaDeContexto(HtmlNode nodo)
    {
        for (var actual = nodo; actual is not null; actual = actual.ParentNode)
        {
            // Un ancestro que contiene varias secciones (todas las
            // tablas de la página, todas las tarjetas) no etiqueta esta
            // tabla: su id/clase es de la página entera. Así se coló un
            // «jornada-8» común que etiquetó los 240 partidos igual y
            // la web salió con una única «Jornada 8».
            if (actual != nodo && ContieneVariasSecciones(actual))
            {
                break;
            }

            var jornada = JornadaEnAtributos(actual);
            if (jornada > 0)
            {
                return jornada;
            }
        }

        // <caption>Jornada 13</caption> dentro de la propia tabla.
        var caption = nodo.SelectSingleNode("./caption");
        var desdeCaption = JornadaEnTexto(caption?.InnerText);
        if (desdeCaption > 0)
        {
            return desdeCaption;
        }

        // Encabezado hermano anterior, subiendo unos niveles: la
        // estructura típica es «tarjeta > cabecera + tabla» o
        // «sección > cabecera + div > tabla». Si lo primero que hay
        // antes es otra sección (con su tabla o sus partidos) o el
        // selector de jornadas, se para: cualquier encabezado anterior
        // a eso pertenece a otra jornada o a la página, y recogerlo
        // etiquetaría todas las tablas con el mismo número. Sin
        // encabezado propio, la jornada se deduce por posición en
        // CorregirJornadasNoFiables. Por lo mismo ya no se recurre al
        // h1-h6 ni al ancla precedentes en el documento: eran una
        // fuente global que contaminaba todas las tablas por igual.
        var nivel = nodo;
        for (var profundidad = 0; profundidad < 5 && nivel is not null; profundidad++)
        {
            for (var hermano = nivel.PreviousSibling;
                 hermano is not null;
                 hermano = hermano.PreviousSibling)
            {
                if (hermano.NodeType != HtmlNodeType.Element)
                {
                    continue;
                }

                if (EsBarreraDeSeccion(hermano))
                {
                    return 0;
                }

                var jornada = JornadaEnEncabezado(hermano);
                if (jornada > 0)
                {
                    return jornada;
                }
            }

            nivel = nivel.ParentNode;
        }

        return 0;
    }

    /// <summary>
    /// Indica si un ancestro abarca varias secciones de partidos: más
    /// de una tabla, una tabla con muchas más filas que una jornada
    /// (el calendario entero en una sola tabla) o muchas más tarjetas
    /// de partido que las de una jornada. Su jornada, si la anuncia,
    /// no es la de una tabla concreta. Una sección de una jornada
    /// (una tabla de 8 partidos con sus 8 actas) no es barrera: su
    /// atributo sí puede etiquetarla.
    /// </summary>
    private static bool ContieneVariasSecciones(HtmlNode nodo) =>
        (nodo.SelectNodes(".//table")?.Count ?? 0) > 1
        || (nodo.SelectNodes(".//tr")?.Count ?? 0) > 20
        || (nodo.SelectNodes(
                ".//a[contains(@href,'/actas/') or contains(@href,'/previa/')]")
            ?.Count ?? 0) > 12;

    /// <summary>
    /// Indica si un hermano anterior es una barrera: otra sección de
    /// partidos (tabla o tarjetas con acta/previa) o un selector que
    /// menciona varias jornadas. El encabezado de esta tabla no puede
    /// estar antes de una barrera.
    /// </summary>
    private static bool EsBarreraDeSeccion(HtmlNode nodo) =>
        nodo.Name.Equals("table", StringComparison.OrdinalIgnoreCase)
        || nodo.SelectSingleNode(".//table") is not null
        // Una tarjeta de partido anterior (con su acta/previa) también
        // es barrera: su «Jornada N» es suya, no de la siguiente.
        || nodo.SelectSingleNode(
            ".//a[contains(@href,'/actas/') or contains(@href,'/previa/')]") is not null
        || MencionaVariasJornadas(nodo.InnerText);

    /// <summary>
    /// Jornada en los atributos de un nodo: <c>data-jornada</c> y
    /// variantes numéricas, o id/clase/aria-label/title con el texto
    /// «jornada N» en cualquiera de sus formatos.
    /// </summary>
    private static int JornadaEnAtributos(HtmlNode nodo)
    {
        foreach (var atributo in new[]
                 { "data-jornada", "data-jor", "data-round", "data-numero-jornada" })
        {
            var valor = nodo.GetAttributeValue(atributo, string.Empty);
            if (int.TryParse(valor, out var jornada) && jornada is >= 1 and <= 99)
            {
                return jornada;
            }

            var enTexto = JornadaEnTexto(valor);
            if (enTexto > 0)
            {
                return enTexto;
            }
        }

        var combinado =
            $"{nodo.GetAttributeValue("id", string.Empty)} " +
            $"{nodo.GetAttributeValue("class", string.Empty)} " +
            $"{nodo.GetAttributeValue("aria-label", string.Empty)} " +
            $"{nodo.GetAttributeValue("title", string.Empty)}";
        // id y aria-label en desacuerdo («jornada-8» frente a «Jornada
        // 13») no etiquetan nada: manda la deducción por posición.
        return MencionaVariasJornadas(combinado) ? 0 : JornadaEnTexto(combinado);
    }

    /// <summary>
    /// Jornada anunciada por un nodo hermano que hace de encabezado: sus
    /// atributos, su texto si es corto («Jornada 13», «14ª Jornada»…) o
    /// un descendiente encabezado con texto corto. Un contenedor con
    /// tabla dentro es la sección anterior, no un encabezado: se ignora
    /// para no heredar su jornada.
    /// </summary>
    private static int JornadaEnEncabezado(HtmlNode nodo)
    {
        // Un contenedor con tabla dentro es la sección anterior, no un
        // encabezado, y un selector menciona todas las jornadas: en
        // ambos casos no se leen ni sus atributos, que antes se
        // heredaban como jornada de la tabla siguiente.
        if (EsBarreraDeSeccion(nodo))
        {
            return 0;
        }

        var enAtributos = JornadaEnAtributos(nodo);
        if (enAtributos > 0)
        {
            return enAtributos;
        }

        var texto = Limpiar(nodo.InnerText);
        if (texto is { Length: <= 120 })
        {
            var jornada = JornadaEnTexto(texto);
            if (jornada > 0)
            {
                return jornada;
            }
        }

        var descendientes = nodo.SelectNodes(
            ".//*[self::h1 or self::h2 or self::h3 or self::h4 or self::h5 or self::h6" +
            " or self::div or self::span or self::p or self::strong or self::button" +
            " or self::summary or self::legend or self::caption]");
        if (descendientes is null)
        {
            return 0;
        }

        // El último encabezado corto antes de la tabla es el suyo.
        for (var i = descendientes.Count - 1; i >= 0; i--)
        {
            var textoDescendiente = Limpiar(descendientes[i].InnerText);
            if (textoDescendiente is { Length: <= 120 })
            {
                var jornada = JornadaEnTexto(textoDescendiente);
                if (jornada > 0)
                {
                    return jornada;
                }
            }
        }

        return 0;
    }

    /// <summary>
    /// Jornada anunciada en la propia fila: atributos del <c>tr</c> o una
    /// celda corta con «Jornada N» (fila de sección o celda de jornada
    /// sin cabecera reconocida).
    /// </summary>
    private static int JornadaEnFila(List<Celda> fila)
    {
        if (fila.Count == 0)
        {
            return 0;
        }

        var tr = fila[0].Nodo.ParentNode;
        if (tr is not null)
        {
            var enAtributos = JornadaEnAtributos(tr);
            if (enAtributos > 0)
            {
                return enAtributos;
            }
        }

        foreach (var celda in fila)
        {
            // Solo una celda que es la etiqueta tal cual («Jornada 13»,
            // fila de sección o celda de jornada sin cabecera): un
            // texto que menciona una jornada de pasada no debe fijar
            // el contexto de esta fila y las siguientes.
            if (celda.Texto is { Length: <= 60 } && EsEtiquetaJornada(celda.Texto))
            {
                var jornada = JornadaEnTexto(celda.Texto);
                if (jornada > 0)
                {
                    return jornada;
                }
            }
        }

        return 0;
    }

    /// <summary>
    /// Número de jornada en un texto o ancla: «Jornada 13», «jornada-13»,
    /// «jornada_13», «Jornada nº 13» o «13ª Jornada». El id interno de
    /// SoloFutSal («jornada-23713») no vale: una jornada de liga tiene
    /// 1-2 cifras y el número no puede seguir con más dígitos.
    /// </summary>
    private static int JornadaEnTexto(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return 0;
        }

        var m = Regex.Match(
            texto,
            @"jornada[\s_\-:.#]*(?:n[.º°ª]*\s*)?(\d{1,2})(?!\d)",
            RegexOptions.IgnoreCase);
        if (m.Success && int.TryParse(m.Groups[1].Value, out var jornada))
        {
            return jornada;
        }

        m = Regex.Match(
            texto, @"(?<!\d)(\d{1,2})\s*[.º°ª]?\s*jornada\b", RegexOptions.IgnoreCase);
        return m.Success && int.TryParse(m.Groups[1].Value, out jornada) ? jornada : 0;
    }

    /// <summary>
    /// Indica si un texto menciona dos o más jornadas distintas (un
    /// selector «Jornada 1 … Jornada 30», o atributos en desacuerdo):
    /// no puede etiquetar una sección concreta.
    /// </summary>
    private static bool MencionaVariasJornadas(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return false;
        }

        var numeros = new HashSet<int>();
        foreach (Match m in Regex.Matches(
                     texto,
                     @"jornada[\s_\-:.#]*(?:n[.º°ª]*\s*)?(\d{1,2})(?!\d)",
                     RegexOptions.IgnoreCase))
        {
            numeros.Add(int.Parse(m.Groups[1].Value));
        }

        foreach (Match m in Regex.Matches(
                     texto,
                     @"(?<!\d)(\d{1,2})\s*[.º°ª]?\s*jornada\b",
                     RegexOptions.IgnoreCase))
        {
            numeros.Add(int.Parse(m.Groups[1].Value));
        }

        return numeros.Count > 1;
    }

    /// <summary>
    /// Indica si un texto es exactamente una etiqueta de jornada
    /// («Jornada 13», «jornada-13», «13ª Jornada»), sin nada más.
    /// </summary>
    private static bool EsEtiquetaJornada(string texto) =>
        Regex.IsMatch(
            texto,
            @"^\s*(?:jornada[\s_\-:.#]*(?:n[.º°ª]*\s*)?\d{1,2}" +
            @"|\d{1,2}\s*[.º°ª]?\s*jornada)\s*[:.\-]?\s*$",
            RegexOptions.IgnoreCase);

    /// <summary>
    /// Valida las jornadas de una lista de partidos en el orden
    /// publicado y corrige las que no sean fiables, reasignándolas por
    /// posición. Devuelve <c>true</c> si ha cambiado alguna.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Una etiqueta es fiable si las jornadas forman bloques plausibles
    /// en el orden publicado: monótonas (ascendentes o descendentes),
    /// sin más partidos por jornada de los que caben (equipos/2; uno en
    /// el calendario de un club) y sin que un equipo juegue dos veces
    /// en la misma jornada. Si solo faltan algunas, se rellenan por
    /// bloques desde la etiqueta fiable más cercana (ancla), para no
    /// reiniciar la cuenta en 1 a mitad de temporada.
    /// </para>
    /// <para>
    /// Si no son fiables —el caso publicado: un «jornada-8» espurio de
    /// un ancestro o selector común etiquetó los 240 partidos del
    /// calendario y los 30 del club como «Jornada 8», y la red de
    /// seguridad anterior solo actuaba si faltaban <i>todas</i>— se
    /// descarta la etiqueta y se asigna por posición en el orden
    /// publicado: en el calendario general, bloques de equipos/2
    /// partidos por jornada; en el del club, un partido por jornada.
    /// El tamaño de bloque (8 con 16 equipos) nunca es la jornada.
    /// El sentido se deduce de las fechas y, si no constan, de dónde
    /// caen los partidos jugados.
    /// </para>
    /// <para>
    /// Es pública para que el generador de Pages pueda sanear también
    /// una copia anterior guardada en <c>datos.json</c> con las
    /// jornadas mal etiquetadas, sin esperar a una extracción buena.
    /// La lista debe venir en el orden publicado (o cronológico).
    /// </para>
    /// </remarks>
    /// <param name="partidos">Partidos en el orden publicado; se corrigen en el sitio.</param>
    public static bool CorregirJornadasNoFiables(List<Partido> partidos)
    {
        if (partidos is null || partidos.Count == 0)
        {
            return false;
        }

        var porJornada = PartidosPorJornada(partidos);
        var etiquetados = partidos.Count(partido => partido.Jornada >= 1);

        if (etiquetados > 0 && EtiquetasPlausibles(partidos, porJornada))
        {
            if (etiquetados == partidos.Count)
            {
                return false;
            }

            // Faltan algunas: rellenar desde el ancla fiable. Si el
            // ancla no encaja con los bloques, se cae a la asignación
            // posicional completa de abajo.
            if (porJornada > 0 && RellenarDesdeAncla(partidos, porJornada))
            {
                return true;
            }

            if (porJornada <= 0)
            {
                return RellenarPorVecinos(partidos);
            }
        }

        if (porJornada <= 0 || partidos.Count <= porJornada)
        {
            // Sin tamaño de bloque deducible, o una sola jornada: no se
            // inventa un número (una página de una jornada sin
            // etiquetar se queda en 0 antes que fingir la 1).
            return false;
        }

        var descendente = EsOrdenDescendente(partidos);
        var bloques = (partidos.Count + porJornada - 1) / porJornada;
        var cambiado = false;
        for (var i = 0; i < partidos.Count; i++)
        {
            var bloque = i / porJornada;
            var jornada = descendente ? bloques - bloque : bloque + 1;
            if (partidos[i].Jornada != jornada)
            {
                partidos[i].Jornada = jornada;
                cambiado = true;
            }
        }

        return cambiado;
    }

    /// <summary>
    /// Partidos por jornada deducidos de la propia lista: 1 si un
    /// equipo juega en todos (calendario de un club); si no, el total
    /// entre las apariciones del equipo que más juega cuando encaja
    /// (240 partidos y 30 apariciones = 8 por jornada con 16 equipos),
    /// o equipos/2. <c>0</c> si no se puede deducir.
    /// </summary>
    private static int PartidosPorJornada(List<Partido> partidos)
    {
        var apariciones = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var partido in partidos)
        {
            foreach (var equipo in new[] { partido.Local, partido.Visitante })
            {
                var clave = Normalizar(equipo);
                if (clave.Length > 0)
                {
                    apariciones[clave] = apariciones.GetValueOrDefault(clave) + 1;
                }
            }
        }

        if (apariciones.Count == 0)
        {
            return 0;
        }

        if (apariciones.Values.Any(n => n == partidos.Count))
        {
            return 1;
        }

        var maximo = apariciones.Values.Max();
        if (maximo > 1 && partidos.Count % maximo == 0)
        {
            var candidato = partidos.Count / maximo;
            if (candidato >= 1 && candidato * 2 <= apariciones.Count + 1)
            {
                return candidato;
            }
        }

        return apariciones.Count >= 4 && apariciones.Count % 2 == 0
            ? apariciones.Count / 2
            : 0;
    }

    /// <summary>
    /// Indica si las etiquetas de jornada presentes pueden ser las
    /// reales: valores de 1-2 cifras, secuencia monótona en el orden
    /// publicado, ningún bloque con más partidos de los que caben en
    /// una jornada y ningún equipo repetido dentro de una jornada.
    /// Una única etiqueta constante para más partidos de los que caben
    /// (el «Jornada 8» publicado) no es plausible.
    /// </summary>
    private static bool EtiquetasPlausibles(List<Partido> partidos, int porJornada)
    {
        var etiquetas = partidos
            .Where(partido => partido.Jornada >= 1)
            .Select(partido => partido.Jornada)
            .ToList();
        if (etiquetas.Count == 0 || etiquetas.Any(jornada => jornada > 99))
        {
            return false;
        }

        var ascendente = etiquetas.Zip(etiquetas.Skip(1), (a, b) => b >= a).All(x => x);
        var descendente = etiquetas.Zip(etiquetas.Skip(1), (a, b) => b <= a).All(x => x);
        if (!ascendente && !descendente)
        {
            return false;
        }

        foreach (var grupo in partidos
                     .Where(partido => partido.Jornada >= 1)
                     .GroupBy(partido => partido.Jornada))
        {
            if (porJornada > 0 && grupo.Count() > porJornada)
            {
                return false;
            }

            var equipos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var partido in grupo)
            {
                if (!equipos.Add(Normalizar(partido.Local))
                    || !equipos.Add(Normalizar(partido.Visitante)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Rellena las jornadas que faltan por bloques desde la primera
    /// etiqueta fiable (ancla), comprobando que las demás etiquetas
    /// encajan con esa cuenta. <c>false</c> si no encajan.
    /// </summary>
    private static bool RellenarDesdeAncla(List<Partido> partidos, int porJornada)
    {
        var indiceAncla = partidos.FindIndex(partido => partido.Jornada >= 1);
        if (indiceAncla < 0)
        {
            return false;
        }

        var bloqueAncla = indiceAncla / porJornada;
        var jornadaAncla = partidos[indiceAncla].Jornada;
        var descendente = EsOrdenDescendente(partidos);

        int JornadaEsperada(int indice)
        {
            var bloque = indice / porJornada;
            return descendente
                ? jornadaAncla - (bloque - bloqueAncla)
                : jornadaAncla + (bloque - bloqueAncla);
        }

        for (var i = 0; i < partidos.Count; i++)
        {
            var esperada = JornadaEsperada(i);
            if (esperada < 1
                || (partidos[i].Jornada >= 1 && partidos[i].Jornada != esperada))
            {
                return false;
            }
        }

        for (var i = 0; i < partidos.Count; i++)
        {
            partidos[i].Jornada = JornadaEsperada(i);
        }

        return true;
    }

    /// <summary>
    /// Rellena las jornadas que faltan copiando la del vecino anterior
    /// (y la primera conocida para los del principio), cuando no se
    /// conoce el tamaño de bloque.
    /// </summary>
    private static bool RellenarPorVecinos(List<Partido> partidos)
    {
        var primera = partidos.FirstOrDefault(partido => partido.Jornada >= 1)?.Jornada ?? 0;
        if (primera == 0)
        {
            return false;
        }

        var actual = primera;
        var cambiado = false;
        foreach (var partido in partidos)
        {
            if (partido.Jornada >= 1)
            {
                actual = partido.Jornada;
            }
            else
            {
                partido.Jornada = actual;
                cambiado = true;
            }
        }

        return cambiado;
    }

    /// <summary>
    /// Indica si la lista viene publicada de la última jornada a la
    /// primera: por las fechas si constan y, si no, porque los
    /// partidos jugados caen al final y los pendientes al principio.
    /// </summary>
    private static bool EsOrdenDescendente(List<Partido> partidos)
    {
        var conFecha = partidos
            .Where(partido => partido.FechaHora.HasValue)
            .Select(partido => partido.FechaHora!.Value)
            .ToList();
        if (conFecha.Count >= 2)
        {
            var tramo = Math.Max(1, conFecha.Count / 4);
            var principio = conFecha.Take(tramo).Average(fecha => fecha.Ticks);
            var final = conFecha.TakeLast(tramo).Average(fecha => fecha.Ticks);
            if (principio > final + TimeSpan.FromDays(1).Ticks)
            {
                return true;
            }

            if (final > principio + TimeSpan.FromDays(1).Ticks)
            {
                return false;
            }
        }

        var indicesJugados = partidos
            .Select((partido, indice) => (partido, indice))
            .Where(x => x.partido.Jugado)
            .Select(x => x.indice)
            .ToList();
        var indicesPendientes = partidos
            .Select((partido, indice) => (partido, indice))
            .Where(x => !x.partido.Jugado)
            .Select(x => x.indice)
            .ToList();
        return indicesJugados.Count > 0
            && indicesPendientes.Count > 0
            && !partidos[0].Jugado
            && partidos[^1].Jugado
            && indicesJugados.Average() > indicesPendientes.Average();
    }

    /// <summary>
    /// Fecha en atributos de la fila: <c>&lt;time datetime="…"&gt;</c> o
    /// <c>data-fecha</c>/<c>data-date</c> en la fila o sus celdas, en
    /// formato ISO. <c>null</c> si no consta.
    /// </summary>
    private static DateTime? FechaEnAtributos(List<Celda> fila)
    {
        var nodos = new List<HtmlNode>();
        if (fila.Count > 0 && fila[0].Nodo.ParentNode is { } tr)
        {
            nodos.Add(tr);
        }

        foreach (var celda in fila)
        {
            nodos.Add(celda.Nodo);
            var tiempos = celda.Nodo.SelectNodes(".//time[@datetime]");
            if (tiempos is not null)
            {
                nodos.AddRange(tiempos);
            }
        }

        foreach (var nodo in nodos)
        {
            foreach (var atributo in new[] { "datetime", "data-fecha", "data-date" })
            {
                var valor = nodo.GetAttributeValue(atributo, string.Empty);
                if (DateTime.TryParse(
                        valor, CultureInfo.InvariantCulture,
                        DateTimeStyles.AllowWhiteSpaces, out var fecha))
                {
                    return fecha;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Fecha en atributos de un contenedor de partido sin tabla:
    /// <c>&lt;time datetime="…"&gt;</c> o <c>data-fecha</c>/<c>data-date</c>
    /// en el contenedor o un descendiente. <c>null</c> si no consta.
    /// </summary>
    private static DateTime? FechaEnContenedor(HtmlNode contenedor)
    {
        var nodos = new List<HtmlNode> { contenedor };
        var descendientes = contenedor.SelectNodes(
            ".//time[@datetime]|.//*[@data-fecha]|.//*[@data-date]");
        if (descendientes is not null)
        {
            nodos.AddRange(descendientes);
        }

        foreach (var nodo in nodos)
        {
            foreach (var atributo in new[] { "datetime", "data-fecha", "data-date" })
            {
                var valor = nodo.GetAttributeValue(atributo, string.Empty);
                if (DateTime.TryParse(
                        valor, CultureInfo.InvariantCulture,
                        DateTimeStyles.AllowWhiteSpaces, out var fecha))
                {
                    return fecha;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Hora de la fila: su columna si la hay, o un elemento marcado
    /// como hora (class/id con «hora») cuyo texto sea una hora. Solo
    /// marcado explícito; una hora suelta en otra celda ya la recoge
    /// el escaneo de fechas de la fila.
    /// </summary>
    private static string? HoraEnFila(List<Celda> fila, Dictionary<string, int> columnas)
    {
        var deColumna = TextoCelda(fila, columnas, "hora");
        if (deColumna is not null)
        {
            return deColumna;
        }

        foreach (var celda in fila)
        {
            var hora = HoraEnNodo(celda.Nodo);
            if (hora is not null)
            {
                return hora;
            }
        }

        return null;
    }

    /// <summary>Hora en un elemento marcado como tal dentro de un nodo, o <c>null</c>.</summary>
    private static string? HoraEnNodo(HtmlNode nodo) =>
        TextoEnElementoMarcado(nodo, new[] { "hora" },
            texto => Regex.IsMatch(texto, @"^\d{1,2}:\d{2}\s*h?$"));

    /// <summary>Pabellón marcado en alguna celda de la fila, o <c>null</c>.</summary>
    private static string? PabellonEnFila(List<Celda> fila)
    {
        foreach (var celda in fila)
        {
            var pabellon = PabellonEnNodo(celda.Nodo);
            if (pabellon is not null)
            {
                return pabellon;
            }
        }

        return null;
    }

    /// <summary>
    /// Pabellón en un elemento marcado como tal (class/id con
    /// «pabellon», «campo», «instalacion», «polideportivo», «sede»,
    /// «lugar», «pista» o «venue») dentro de un nodo. Sin marcado
    /// explícito no se adivina: el formato real de SoloFutSal no consta
    /// y un pabellón equivocado es peor que «—».
    /// </summary>
    private static string? PabellonEnNodo(HtmlNode nodo) =>
        TextoEnElementoMarcado(
            nodo,
            new[]
            {
                "pabellon", "campo", "instalacion", "polideportivo",
                "sede", "lugar", "pista", "venue",
            },
            texto => texto.Length is >= 2 and <= 120
                     && !Regex.IsMatch(texto, @"\d{1,2}\s*[-–—]\s*\d{1,2}"));

    /// <summary>
    /// Texto del primer elemento (el propio nodo o un descendiente)
    /// cuyo id o clase contenga alguna de las marcas dadas, ya
    /// normalizadas, y cuyo texto cumpla el filtro.
    /// </summary>
    private static string? TextoEnElementoMarcado(
        HtmlNode nodo, string[] marcas, Func<string, bool> filtro)
    {
        var candidatos = new List<HtmlNode> { nodo };
        var descendientes = nodo.SelectNodes(".//*");
        if (descendientes is not null)
        {
            candidatos.AddRange(descendientes);
        }

        foreach (var candidato in candidatos)
        {
            // Marcas como token completo de id/clase («pabellon»,
            // «nombre-pabellon», «hora-partido»): un «campo-local» de
            // la celda del equipo no debe colarse como pabellón.
            var tokens = Regex.Split(
                    $"{candidato.GetAttributeValue("id", string.Empty)} " +
                    $"{candidato.GetAttributeValue("class", string.Empty)}",
                    @"[^A-Za-zÀ-ÿ0-9]+")
                .Select(Normalizar)
                .Where(token => token.Length > 0)
                .ToHashSet();
            if (!marcas.Any(tokens.Contains))
            {
                continue;
            }

            var texto = Limpiar(candidato.InnerText);
            if (texto is not null && filtro(texto))
            {
                return texto;
            }
        }

        return null;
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

    /// <summary>
    /// Indica si un texto es en realidad una cabecera repetida dentro
    /// de los datos: un sinónimo de cabecera exacto («Local», «Equipo
    /// local»…) o una frase hecha solo de palabras de cabecera
    /// («Equipo local casa»). No basta con que contenga una palabra de
    /// cabecera: «Equipo 01 F.S.» y «Equipo Juvenil F.S.» son equipos,
    /// y descartarlos dejó el calendario de 16 equipos sin partidos
    /// en las pruebas.
    /// </summary>
    private static bool EsCabeceraRepetida(string texto)
    {
        var normalizado = Normalizar(texto);
        if (normalizado.Length == 0 || normalizado.Any(char.IsDigit))
        {
            return false;
        }

        if (SinonimosCabecera.Any(campo => campo.Sinonimos.Contains(normalizado)))
        {
            return true;
        }

        var vocabulario = SinonimosCabecera
            .SelectMany(campo => campo.Sinonimos)
            .SelectMany(sinonimo => sinonimo.Split(' '))
            .ToHashSet();
        var palabras = normalizado.Split(' ');
        return palabras.Length <= 4
               && palabras.All(vocabulario.Contains)
               && ClasificarCabecera(texto) is not null;
    }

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
    /// «11-12-2026», «11/12/26», «2026-12-11» o «11 dic 2026», con hora «21:30» o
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
        // ISO primero y con límites de dígito en ambas: sin ellos,
        // «2026-12-20» se leía como fecha numérica «26-12-20»
        // (26/12/2020) y ese partido se ordenaba años antes que el
        // resto de su jornada.
        var iso = Regex.Match(
            textoFecha, @"(?<!\d)(?<ano>\d{4})-(?<mes>\d{1,2})-(?<dia>\d{1,2})(?!\d)");
        var numerica = Regex.Match(
            textoFecha,
            @"(?<!\d)(?<dia>\d{1,2})[/\-.](?<mes>\d{1,2})[/\-.](?<ano>\d{4}|\d{2})(?!\d)");
        var escrita = Regex.Match(
            Normalizar(textoFecha),
            @"(?<dia>\d{1,2})\s+(?:de\s+)?(?<mes>[a-z]+)\s+(?:de\s+)?(?<ano>\d{4})");

        if (iso.Success)
        {
            dia = int.Parse(iso.Groups["dia"].Value);
            mes = int.Parse(iso.Groups["mes"].Value);
            ano = int.Parse(iso.Groups["ano"].Value);
        }
        else if (numerica.Success)
        {
            dia = int.Parse(numerica.Groups["dia"].Value);
            mes = int.Parse(numerica.Groups["mes"].Value);
            ano = int.Parse(numerica.Groups["ano"].Value);
            if (ano < 100)
            {
                // «11/12/26» es 2026, no el año 26.
                ano += 2000;
            }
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
