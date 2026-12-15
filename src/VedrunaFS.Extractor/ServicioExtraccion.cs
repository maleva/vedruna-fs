using System.Globalization;
using System.Text;
using VedrunaFS.Core;

namespace VedrunaFS.Extractor;

/// <summary>
/// Orquesta la extracción completa desde la única fuente de la web:
/// <b>SoloFutSal</b> (salacanario.es), que aporta resultados, calendario
/// completo, clasificación y calendario del club. Sus condiciones permiten
/// a clubes y jugadores usar su contenido en su web citando la fuente, y su
/// <c>robots.txt</c> permite rastrear con pausa de cinco segundos, que el
/// cliente respeta junto con la caché local.
///
/// No se extrae nada de la federación (ffrm.es): goleadores, sanciones,
/// plantilla y actas no están en esta fuente y quedan fuera a propósito,
/// para poder publicar la web sin problemas. La página «Sobre esta web»
/// lo explica y enlaza a la web oficial de la federación solo a título
/// informativo.
///
/// Si SoloFutSal falla, su cliente devuelve la copia en caché aunque esté
/// caducada y aquí se anota un aviso; si ni siquiera hay copia, esa sección
/// queda vacía y el resto de la extracción sigue. Los demás fallos
/// parciales también se anotan en
/// <see cref="DatosCompeticion.AvisosExtraccion"/> sin tirar el conjunto.
/// </summary>
public class ServicioExtraccion
{
    /// <summary>
    /// Tiempo máximo de la extracción completa (las 3 páginas, con sus
    /// reintentos y pausas). Pasado ese tiempo se devuelve lo que haya,
    /// con aviso, en vez de seguir esperando.
    /// </summary>
    private static readonly TimeSpan TiempoMaximoExtraccion = TimeSpan.FromMinutes(3);

    private readonly ClienteSoloFutSal _clienteSoloFutSal;
    private readonly OpcionesSoloFutSal _opcionesSoloFutSal;

    /// <summary>Crea el servicio con el cliente y las opciones de SoloFutSal.</summary>
    /// <param name="clienteSoloFutSal">Cliente de SoloFutSal (pausa de 5 s, caché, reintentos).</param>
    /// <param name="opcionesSoloFutSal">Configuración de SoloFutSal y del equipo objetivo.</param>
    public ServicioExtraccion(
        ClienteSoloFutSal clienteSoloFutSal,
        OpcionesSoloFutSal opcionesSoloFutSal)
    {
        _clienteSoloFutSal = clienteSoloFutSal
            ?? throw new ArgumentNullException(nameof(clienteSoloFutSal));
        _opcionesSoloFutSal = opcionesSoloFutSal
            ?? throw new ArgumentNullException(nameof(opcionesSoloFutSal));
    }

    /// <summary>
    /// Registro diagnóstico opcional: recibe el resultado de cada sección
    /// (página pedida, filas que reconoció el parser y avisos). El
    /// generador de GitHub Pages lo conecta a la consola; sin él, una
    /// extracción vacía no dejaba rastro de si falló la red, el código
    /// HTTP o el parser.
    /// </summary>
    public Action<string>? Registro { get; set; }

    /// <summary>Escribe una línea en el registro diagnóstico, si hay uno.</summary>
    private void Registrar(string mensaje) => Registro?.Invoke(mensaje);

    /// <summary>
    /// Realiza la extracción completa de SoloFutSal y devuelve los datos.
    /// No guarda en disco ni calcula novedades: de eso se encargan
    /// <see cref="AlmacenDatos"/> y <see cref="DetectorNovedades"/> en la
    /// capa que llama.
    /// </summary>
    /// <param name="forzar">Si es <c>true</c>, se salta la caché HTML (manteniendo la pausa entre peticiones).</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    public async Task<DatosCompeticion> ExtraerAsync(
        bool forzar = false,
        CancellationToken cancellationToken = default)
    {
        var datos = new DatosCompeticion();
        var avisos = datos.AvisosExtraccion;

        // Límite duro de la extracción completa, enlazado con la
        // cancelación de quien llama.
        using var limiteTotal = CancellationTokenSource
            .CreateLinkedTokenSource(cancellationToken);
        limiteTotal.CancelAfter(TiempoMaximoExtraccion);
        var token = limiteTotal.Token;
        Registrar(
            $"[Extracción] Empezando extracción de SoloFutSal " +
            $"(límite total {TiempoMaximoExtraccion.TotalMinutes:0} min, forzar: {forzar}).");

        // 1) Calendario completo: de él salen los resultados de todas las
        //    jornadas y la jornada actual.
        try
        {
            var url = _opcionesSoloFutSal.UrlCalendario();
            var descarga = await ObtenerSoloFutSalAsync(
                url, "el calendario", forzar, avisos, token);
            datos.Partidos = ParsersSoloFutSal.ParsearCalendario(descarga.Html, url);
            Registrar(
                $"[Extracción] Calendario: {datos.Partidos.Count} partidos reconocidos " +
                $"en {descarga.Html.Length} caracteres de HTML.");
            if (datos.Partidos.Count == 0)
            {
                Registrar(
                    $"[Extracción] El HTML del calendario no parece el esperado; empieza así: " +
                    Resumen(descarga.Html));
            }
            if (datos.Partidos.Count == 0)
            {
                avisos.Add("El calendario de SoloFutSal se descargó pero no se reconoció ningún partido.");
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            avisos.Add(
                $"Se agotó el tiempo máximo de extracción ({TiempoMaximoExtraccion.TotalMinutes:0} min) " +
                "pidiendo el calendario de SoloFutSal.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            avisos.Add(
                $"No se pudo extraer el calendario de SoloFutSal y no había copia en caché: {ex.Message}");
        }

        // 2) Clasificación.
        try
        {
            var url = _opcionesSoloFutSal.UrlClasificacion();
            var descarga = await ObtenerSoloFutSalAsync(
                url, "la clasificación", forzar, avisos, token);
            datos.Clasificacion = ParsersSoloFutSal.ParsearClasificacion(descarga.Html);
            Registrar(
                $"[Extracción] Clasificación: {datos.Clasificacion.Count} filas reconocidas " +
                $"en {descarga.Html.Length} caracteres de HTML.");
            if (datos.Clasificacion.Count == 0)
            {
                Registrar(
                    $"[Extracción] El HTML de la clasificación no parece el esperado; empieza así: " +
                    Resumen(descarga.Html));
            }
            if (datos.Clasificacion.Count == 0)
            {
                avisos.Add("La clasificación de SoloFutSal se descargó pero no se reconoció ninguna fila.");
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            avisos.Add(
                $"Se agotó el tiempo máximo de extracción ({TiempoMaximoExtraccion.TotalMinutes:0} min) " +
                "pidiendo la clasificación de SoloFutSal.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            avisos.Add(
                $"No se pudo extraer la clasificación de SoloFutSal y no había copia en caché: {ex.Message}");
        }

        // GF/GC reconstruidos desde los resultados si la tabla no los trae.
        CalculadoraClasificacion.CompletarGoles(datos.Clasificacion, datos.Partidos);

        // 3) Ficha del club en SoloFutSal: su calendario es el calendario
        //    del equipo que muestra la web. Si falla o viene vacío, se
        //    filtra el calendario general por el equipo objetivo.
        try
        {
            var url = _opcionesSoloFutSal.UrlClub();
            var descarga = await ObtenerSoloFutSalAsync(
                url, "la ficha del club", forzar, avisos, token);
            var club = ParsersSoloFutSal.ParsearClub(descarga.Html, url);
            datos.CalendarioEquipo = club.Calendario;
            Registrar(
                $"[Extracción] Ficha del club: {datos.CalendarioEquipo.Count} partidos del equipo " +
                $"en {descarga.Html.Length} caracteres de HTML.");
            if (datos.CalendarioEquipo.Count == 0)
            {
                avisos.Add(
                    "La ficha del club de SoloFutSal no trajo su calendario; " +
                    "se usa el calendario general filtrado por el equipo.");
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            avisos.Add(
                $"Se agotó el tiempo máximo de extracción ({TiempoMaximoExtraccion.TotalMinutes:0} min) " +
                "pidiendo la ficha del club de SoloFutSal.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            avisos.Add(
                $"No se pudo extraer la ficha del club de SoloFutSal y no había copia en caché: {ex.Message}");
        }

        if (datos.CalendarioEquipo.Count == 0)
        {
            datos.CalendarioEquipo = datos.Partidos
                .Where(EsEquipoObjetivo)
                .OrderBy(p => p.Jornada)
                .ToList();
        }

        // La jornada actual se determina al final, con el calendario
        // general y el del equipo: si uno de los dos perdió los números
        // de jornada al parsear, el otro aún puede dar la buena. Antes
        // se calculaba solo desde el general y, con todos los partidos
        // en jornada 0, caía al 1 por defecto aunque la competición
        // fuera por la 13.
        datos.JornadaActual = DeterminarJornadaActual(
            datos.Partidos.Concat(datos.CalendarioEquipo));

        // Contraste con la clasificación: ningún equipo puede llevar
        // más partidos jugados que la última jornada con resultados.
        // Si los PJ superan la jornada deducida, las etiquetas de
        // jornada se perdieron o se contaminaron al parsear (la web
        // salió con «jornada 8» y 13 PJ); la cabecera, al menos, dice
        // la jornada que marca la tabla. La corrección de fondo está
        // en ParsersSoloFutSal.CorregirJornadasNoFiables.
        var partidosJugadosMaximo = datos.Clasificacion
            .Select(fila => fila.Jugados)
            .DefaultIfEmpty(0)
            .Max();
        if (partidosJugadosMaximo > datos.JornadaActual)
        {
            Registrar(
                $"[Extracción] La clasificación marca {partidosJugadosMaximo} partidos " +
                $"jugados y el calendario deducía la jornada {datos.JornadaActual}: " +
                "se usa la de la clasificación.");
            datos.JornadaActual = partidosJugadosMaximo;
        }

        datos.ActualizadoEl = DateTimeOffset.UtcNow;
        Registrar(
            $"[Extracción] Terminada: {datos.Partidos.Count} partidos, " +
            $"{datos.Clasificacion.Count} filas de clasificación, " +
            $"{datos.CalendarioEquipo.Count} partidos del equipo, " +
            $"jornada actual {datos.JornadaActual}, {avisos.Count} aviso(s).");
        foreach (var aviso in avisos)
        {
            Registrar($"[Extracción] Aviso: {aviso}");
        }

        return datos;
    }

    /// <summary>
    /// Descarga una página de SoloFutSal y anota un aviso si ha habido que
    /// usar la copia caducada de la caché porque SoloFutSal no respondió.
    /// </summary>
    private async Task<HtmlSoloFutSal> ObtenerSoloFutSalAsync(
        string url,
        string seccion,
        bool forzar,
        List<string> avisos,
        CancellationToken cancellationToken)
    {
        var descarga = await _clienteSoloFutSal.ObtenerHtmlAsync(
            url, forzar, cancellationToken);
        if (descarga.EsCopiaCaducada)
        {
            avisos.Add(
                $"SoloFutSal no respondió al pedir {seccion}: se usa la copia en caché, " +
                "que puede no recoger la última novedad.");
        }

        return descarga;
    }

    /// <summary>
    /// Jornada actual según el calendario de SoloFutSal: la última con
    /// algún resultado. Si aún no se ha jugado nada (principio de
    /// temporada), la primera jornada con partidos pendientes; sin
    /// calendario o sin números de jornada, la 1.
    /// </summary>
    /// <param name="partidos">Partidos a considerar (calendario general y/o del equipo).</param>
    public static int DeterminarJornadaActual(IEnumerable<Partido> partidos)
    {
        var ultimaJugada = partidos
            .Where(p => p.Jugado && p.Jornada >= 1)
            .Select(p => p.Jornada)
            .DefaultIfEmpty(0)
            .Max();
        if (ultimaJugada > 0)
        {
            return ultimaJugada;
        }

        var primeraPendiente = partidos
            .Where(p => p.Jornada >= 1)
            .Select(p => p.Jornada)
            .DefaultIfEmpty(1)
            .Min();
        return Math.Max(1, primeraPendiente);
    }

    /// <summary>Indica si el equipo objetivo juega en el partido (nombre normalizado).</summary>
    private bool EsEquipoObjetivo(Partido partido) =>
        CoincidenNombres(partido.Local, _opcionesSoloFutSal.NombreEquipoObjetivo)
        || CoincidenNombres(partido.Visitante, _opcionesSoloFutSal.NombreEquipoObjetivo);

    /// <summary>
    /// Comparación de nombres sin acentos ni mayúsculas y tolerante a
    /// siglas («C.D. Vedruna F.S.» frente a «CD VEDRUNA FS» o «Vedruna»),
    /// porque la fuente no siempre escribe los equipos igual.
    /// </summary>
    private static bool CoincidenNombres(string? a, string? b)
    {
        var na = Normalizar(a);
        var nb = Normalizar(b);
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

    /// <summary>
    /// Primeros caracteres de un HTML en una sola línea, para registrar
    /// qué llegó cuando el parser no reconoce nada (página de bloqueo,
    /// consentimiento o cambio de maquetación).
    /// </summary>
    private static string Resumen(string html)
    {
        var unaLinea = string.Join(
            " ", html.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return unaLinea.Length <= 200 ? unaLinea : unaLinea[..200] + "…";
    }

    /// <summary>Nombre en minúsculas, sin acentos, puntuación ni espacios.</summary>
    private static string Normalizar(string? nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return string.Empty;
        }

        var descompuesto = nombre.Normalize(NormalizationForm.FormD);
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
        }

        return sb.ToString();
    }
}
