using System.Globalization;
using System.Text;
using VedrunaFS.Core;

namespace VedrunaFS.Extractor;

/// <summary>
/// Orquesta la extracción completa con reparto mixto de fuentes:
///
/// <list type="bullet">
/// <item>
/// <b>SoloFutSal</b> (salacanario.es): resultados, calendario completo,
/// clasificación y calendario del club. Sus condiciones permiten a clubes
/// y jugadores usar su contenido en su web citando la fuente, y su
/// <c>robots.txt</c> permite rastrear con pausa de cinco segundos, que el
/// cliente respeta junto con la caché local.
/// </item>
/// <item>
/// <b>FFRM</b> (ffrm.es): goleadores, sanciones, ficha/plantilla del equipo
/// y actas oficiales, que SoloFutSal no publica. Es la parte de uso
/// privado pendiente de permiso de la federación.
/// </item>
/// </list>
///
/// Si SoloFutSal falla, su cliente devuelve la copia en caché aunque esté
/// caducada y aquí se anota un aviso; si ni siquiera hay copia, esa sección
/// queda vacía y el resto de la extracción sigue. Los demás fallos
/// parciales también se anotan en
/// <see cref="DatosCompeticion.AvisosExtraccion"/> sin tirar el conjunto.
/// </summary>
public class ServicioExtraccion
{
    private readonly ClienteFfrm _clienteFfrm;
    private readonly OpcionesFfrm _opcionesFfrm;
    private readonly ClienteSoloFutSal _clienteSoloFutSal;
    private readonly OpcionesSoloFutSal _opcionesSoloFutSal;

    /// <summary>Crea el servicio con los clientes y opciones de ambas fuentes.</summary>
    /// <param name="clienteFfrm">Cliente de la federación (caché, espaciado, reintentos).</param>
    /// <param name="opcionesFfrm">Configuración de la parte FFRM.</param>
    /// <param name="clienteSoloFutSal">Cliente de SoloFutSal (pausa de 5 s, caché, reintentos).</param>
    /// <param name="opcionesSoloFutSal">Configuración de la parte SoloFutSal.</param>
    public ServicioExtraccion(
        ClienteFfrm clienteFfrm,
        OpcionesFfrm opcionesFfrm,
        ClienteSoloFutSal clienteSoloFutSal,
        OpcionesSoloFutSal opcionesSoloFutSal)
    {
        _clienteFfrm = clienteFfrm ?? throw new ArgumentNullException(nameof(clienteFfrm));
        _opcionesFfrm = opcionesFfrm ?? throw new ArgumentNullException(nameof(opcionesFfrm));
        _clienteSoloFutSal = clienteSoloFutSal
            ?? throw new ArgumentNullException(nameof(clienteSoloFutSal));
        _opcionesSoloFutSal = opcionesSoloFutSal
            ?? throw new ArgumentNullException(nameof(opcionesSoloFutSal));
    }

    /// <summary>
    /// Realiza la extracción completa mixta y devuelve los datos. No guarda
    /// en disco ni calcula novedades: de eso se encargan
    /// <see cref="AlmacenDatos"/> y <see cref="DetectorNovedades"/> en la
    /// capa que llama.
    /// </summary>
    /// <param name="forzar">Si es <c>true</c>, se salta la caché HTML de ambas fuentes (manteniendo las pausas entre peticiones).</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    public async Task<DatosCompeticion> ExtraerAsync(
        bool forzar = false,
        CancellationToken cancellationToken = default)
    {
        var datos = new DatosCompeticion();
        var avisos = datos.AvisosExtraccion;
        var totalJornadas = Math.Max(1, _opcionesFfrm.TotalJornadas);

        // --------------------------------------------------------------
        // SoloFutSal: calendario/resultados, clasificación y club.
        // --------------------------------------------------------------

        // 1) Calendario completo: de él salen los resultados de todas las
        //    jornadas y la jornada actual.
        try
        {
            var url = _opcionesSoloFutSal.UrlCalendario();
            var descarga = await ObtenerSoloFutSalAsync(
                url, "el calendario", forzar, avisos, cancellationToken);
            datos.Partidos = ParsersSoloFutSal.ParsearCalendario(descarga.Html, url);
            if (datos.Partidos.Count == 0)
            {
                avisos.Add("El calendario de SoloFutSal se descargó pero no se reconoció ningún partido.");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            avisos.Add(
                $"No se pudo extraer el calendario de SoloFutSal y no había copia en caché: {ex.Message}");
        }

        datos.JornadaActual = DeterminarJornadaActual(datos.Partidos, totalJornadas);

        // 2) Clasificación.
        try
        {
            var url = _opcionesSoloFutSal.UrlClasificacion();
            var descarga = await ObtenerSoloFutSalAsync(
                url, "la clasificación", forzar, avisos, cancellationToken);
            datos.Clasificacion = ParsersSoloFutSal.ParsearClasificacion(descarga.Html);
            if (datos.Clasificacion.Count == 0)
            {
                avisos.Add("La clasificación de SoloFutSal se descargó pero no se reconoció ninguna fila.");
            }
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
                url, "la ficha del club", forzar, avisos, cancellationToken);
            var club = ParsersSoloFutSal.ParsearClub(descarga.Html, url);
            datos.CalendarioEquipo = club.Calendario;
            if (datos.CalendarioEquipo.Count == 0)
            {
                avisos.Add(
                    "La ficha del club de SoloFutSal no trajo su calendario; " +
                    "se usa el calendario general filtrado por el equipo.");
            }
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

        // --------------------------------------------------------------
        // FFRM (uso privado): goleadores, plantilla, actas y sanciones.
        // --------------------------------------------------------------

        // 4) Goleadores de la jornada actual.
        try
        {
            var url = _opcionesFfrm.UrlGoleadores(datos.JornadaActual);
            var html = await _clienteFfrm.ObtenerHtmlAsync(
                url, forzar, cancellationToken: cancellationToken);
            datos.Goleadores = ParsersFfrm.ParsearGoleadores(html);
            if (datos.Goleadores.Count == 0)
            {
                avisos.Add("Los goleadores se descargaron pero no se reconoció ninguna fila.");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            avisos.Add($"No se pudieron extraer los goleadores: {ex.Message}");
        }

        // 5) Ficha del equipo objetivo: pabellón, técnico y plantilla.
        try
        {
            var url = _opcionesFfrm.UrlEquipo();
            var html = await _clienteFfrm.ObtenerHtmlAsync(
                url, forzar, cancellationToken: cancellationToken);
            datos.Equipo = ParsersFfrm.ParsearEquipo(html, url);
            if (string.IsNullOrWhiteSpace(datos.Equipo.Nombre))
            {
                datos.Equipo.Nombre = _opcionesFfrm.NombreEquipoObjetivo;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            avisos.Add($"No se pudo extraer la ficha del equipo: {ex.Message}");
        }

        // 6) Calendario del equipo en la FFRM, solo como puente hacia las
        //    actas oficiales: los partidos que muestra la web son los de
        //    SoloFutSal, pero se les enlaza el acta de la federación
        //    emparejando jornada y equipos. Así no hacen falta las 30
        //    páginas de jornada de la FFRM para localizar las actas.
        var calendarioFfrm = new List<Partido>();
        try
        {
            var url = _opcionesFfrm.UrlCalendarioEquipo();
            var html = await _clienteFfrm.ObtenerHtmlAsync(
                url, forzar, cancellationToken: cancellationToken);
            calendarioFfrm = ParsersFfrm.ParsearCalendarioEquipo(html, url);
            EnlazarActasOficiales(datos.Partidos, calendarioFfrm);
            EnlazarActasOficiales(datos.CalendarioEquipo, calendarioFfrm);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            avisos.Add(
                $"No se pudo extraer el calendario del equipo en la FFRM para enlazar las actas: {ex.Message}");
        }

        // 7) Actas oficiales de los partidos jugados del equipo objetivo.
        //    Las actas ya no cambian, así que el cliente las cachea mucho
        //    tiempo.
        if (_opcionesFfrm.ExtraerActasEquipoObjetivo)
        {
            var partidosEquipo = calendarioFfrm
                .Where(p => p.Jugado && p.CodActa.HasValue && EsEquipoObjetivo(p))
                .OrderBy(p => p.Jornada)
                .ToList();
            foreach (var partido in partidosEquipo)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var url = _opcionesFfrm.UrlActa(partido.CodActa!.Value);
                    var html = await _clienteFfrm.ObtenerHtmlAsync(
                        url, forzar, cancellationToken: cancellationToken);
                    var acta = ParsersFfrm.ParsearActa(html, partido.CodActa, url);
                    // Completar la cabecera con lo ya sabido del partido.
                    acta.Local ??= partido.Local;
                    acta.Visitante ??= partido.Visitante;
                    acta.GolesLocal ??= partido.GolesLocal;
                    acta.GolesVisitante ??= partido.GolesVisitante;
                    datos.ActasVedruna.Add(acta);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    avisos.Add(
                        $"No se pudo extraer el acta del partido de la jornada {partido.Jornada} " +
                        $"({partido.Local} - {partido.Visitante}): {ex.Message}");
                }
            }
        }

        // 8) Sanciones: solo si el formulario está configurado. Sin campos
        //    conocidos no se inventa la petición; se deja un aviso claro.
        if (_opcionesFfrm.CamposFormularioSanciones.Count == 0)
        {
            avisos.Add(
                "Sanciones no extraídas: el formulario de sanciones no está configurado " +
                "(CamposFormularioSanciones está vacío).");
        }
        else
        {
            try
            {
                var html = await _clienteFfrm.EnviarFormularioSancionesAsync(
                    datos.JornadaActual, forzar, cancellationToken);
                if (html is not null)
                {
                    datos.Sanciones = ParsersFfrm.ParsearSanciones(html);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                avisos.Add($"No se pudieron extraer las sanciones: {ex.Message}");
            }
        }

        datos.ActualizadoEl = DateTimeOffset.UtcNow;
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
    /// algún resultado. Sin resultados (o sin calendario) se parte de
    /// <see cref="OpcionesFfrm.JornadaInicial"/>, que es la referencia que
    /// ya se mantenía a mano para la parte de la FFRM.
    /// </summary>
    private int DeterminarJornadaActual(List<Partido> partidos, int totalJornadas)
    {
        var ultimaJugada = partidos
            .Where(p => p.Jugado && p.Jornada >= 1)
            .Select(p => p.Jornada)
            .DefaultIfEmpty(0)
            .Max();
        if (ultimaJugada > 0)
        {
            return Math.Clamp(ultimaJugada, 1, totalJornadas);
        }

        return Math.Clamp(_opcionesFfrm.JornadaInicial, 1, totalJornadas);
    }

    /// <summary>
    /// Copia código y URL del acta oficial de la FFRM sobre los partidos
    /// equivalentes de SoloFutSal (misma jornada y equipos, con nombres
    /// normalizados), para que la web enlace el acta oficial aunque el
    /// resultado venga de SoloFutSal.
    /// </summary>
    private static void EnlazarActasOficiales(List<Partido> partidos, List<Partido> calendarioFfrm)
    {
        foreach (var partido in partidos)
        {
            if (partido.CodActa.HasValue)
            {
                continue;
            }

            var oficial = calendarioFfrm.FirstOrDefault(p =>
                p.CodActa.HasValue
                && p.Jornada == partido.Jornada
                && CoincidenNombres(p.Local, partido.Local)
                && CoincidenNombres(p.Visitante, partido.Visitante));
            if (oficial is not null)
            {
                partido.CodActa = oficial.CodActa;
                partido.UrlActa = oficial.UrlActa;
                partido.Arbitro ??= oficial.Arbitro;
            }
        }
    }

    /// <summary>Indica si el equipo objetivo juega en el partido (nombre normalizado).</summary>
    private bool EsEquipoObjetivo(Partido partido) =>
        CoincidenNombres(partido.Local, _opcionesFfrm.NombreEquipoObjetivo)
        || CoincidenNombres(partido.Visitante, _opcionesFfrm.NombreEquipoObjetivo);

    /// <summary>
    /// Comparación de nombres sin acentos ni mayúsculas y tolerante a
    /// siglas («C.D. Vedruna F.S.» frente a «CD VEDRUNA FS» o «Vedruna»),
    /// necesaria porque cada fuente escribe los equipos a su manera.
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
