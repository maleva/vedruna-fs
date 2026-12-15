using System.Globalization;
using System.Text;
using VedrunaFS.Core;

namespace VedrunaFS.Extractor;

/// <summary>
/// Orquesta la extracción completa: todas las jornadas, clasificación y
/// goleadores de la jornada actual, ficha y calendario del equipo
/// objetivo, actas de sus partidos jugados y sanciones (solo si el
/// formulario está configurado). Los fallos parciales se anotan en
/// <see cref="DatosCompeticion.AvisosExtraccion"/> y no tiran el resto
/// de la extracción.
/// </summary>
public class ServicioExtraccion
{
    private readonly ClienteFfrm _cliente;
    private readonly OpcionesFfrm _opciones;

    /// <summary>Crea el servicio con el cliente HTTP educado y las opciones.</summary>
    /// <param name="cliente">Cliente de la federación (caché, espaciado, reintentos).</param>
    /// <param name="opciones">Configuración del extractor.</param>
    public ServicioExtraccion(ClienteFfrm cliente, OpcionesFfrm opciones)
    {
        _cliente = cliente ?? throw new ArgumentNullException(nameof(cliente));
        _opciones = opciones ?? throw new ArgumentNullException(nameof(opciones));
    }

    /// <summary>
    /// Realiza la extracción completa y devuelve los datos. No guarda en
    /// disco ni calcula novedades: de eso se encargan
    /// <see cref="AlmacenDatos"/> y <see cref="DetectorNovedades"/> en la
    /// capa que llama.
    /// </summary>
    /// <param name="forzar">Si es <c>true</c>, se salta la caché HTML (manteniendo el espaciado entre peticiones).</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    public async Task<DatosCompeticion> ExtraerAsync(
        bool forzar = false,
        CancellationToken cancellationToken = default)
    {
        var datos = new DatosCompeticion();
        var avisos = datos.AvisosExtraccion;
        var totalJornadas = Math.Max(1, _opciones.TotalJornadas);

        // 1) Todas las jornadas. Se piden en orden y cada fallo se anota
        //    sin detener el resto.
        var partidosPorJornada = new Dictionary<int, List<Partido>>();
        for (var jornada = 1; jornada <= totalJornadas; jornada++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var url = _opciones.UrlJornada(jornada);
                var html = await _cliente.ObtenerHtmlAsync(url, forzar, cancellationToken: cancellationToken);
                partidosPorJornada[jornada] = ParsersFfrm.ParsearJornada(html, jornada, url);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                avisos.Add($"No se pudo extraer la jornada {jornada}: {ex.Message}");
                partidosPorJornada[jornada] = new List<Partido>();
            }
        }

        datos.Partidos = partidosPorJornada
            .OrderBy(par => par.Key)
            .SelectMany(par => par.Value)
            .ToList();

        // 2) Jornada actual: desde la inicial, avanzar mientras la
        //    siguiente tenga resultados y retroceder si esta no tiene
        //    ninguno.
        datos.JornadaActual = DeterminarJornadaActual(partidosPorJornada, totalJornadas);

        // 3) Clasificación y goleadores de la jornada actual.
        try
        {
            var url = _opciones.UrlClasificacion(datos.JornadaActual);
            var html = await _cliente.ObtenerHtmlAsync(url, forzar, cancellationToken: cancellationToken);
            datos.Clasificacion = ParsersFfrm.ParsearClasificacion(html);
            if (datos.Clasificacion.Count == 0)
            {
                avisos.Add("La clasificación se descargó pero no se reconoció ninguna fila.");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            avisos.Add($"No se pudo extraer la clasificación: {ex.Message}");
        }

        try
        {
            var url = _opciones.UrlGoleadores(datos.JornadaActual);
            var html = await _cliente.ObtenerHtmlAsync(url, forzar, cancellationToken: cancellationToken);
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

        // GF/GC reconstruidos desde los resultados si la tabla no los trae.
        CalculadoraClasificacion.CompletarGoles(datos.Clasificacion, datos.Partidos);

        // 4) Ficha y calendario del equipo objetivo.
        try
        {
            var url = _opciones.UrlEquipo();
            var html = await _cliente.ObtenerHtmlAsync(url, forzar, cancellationToken: cancellationToken);
            datos.Equipo = ParsersFfrm.ParsearEquipo(html, url);
            if (string.IsNullOrWhiteSpace(datos.Equipo.Nombre))
            {
                datos.Equipo.Nombre = _opciones.NombreEquipoObjetivo;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            avisos.Add($"No se pudo extraer la ficha del equipo: {ex.Message}");
        }

        try
        {
            var url = _opciones.UrlCalendarioEquipo();
            var html = await _cliente.ObtenerHtmlAsync(url, forzar, cancellationToken: cancellationToken);
            datos.CalendarioEquipo = ParsersFfrm.ParsearCalendarioEquipo(html, url);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            avisos.Add($"No se pudo extraer el calendario del equipo: {ex.Message}");
        }

        // 5) Actas de los partidos jugados del equipo objetivo. Las actas
        //    ya no cambian, así que el cliente las cachea mucho tiempo.
        if (_opciones.ExtraerActasEquipoObjetivo)
        {
            var partidosEquipo = datos.Partidos
                .Where(p => p.Jugado && p.CodActa.HasValue && EsEquipoObjetivo(p))
                .OrderBy(p => p.Jornada)
                .ToList();
            foreach (var partido in partidosEquipo)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var url = _opciones.UrlActa(partido.CodActa!.Value);
                    var html = await _cliente.ObtenerHtmlAsync(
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

        // 6) Sanciones: solo si el formulario está configurado. Sin campos
        //    conocidos no se inventa la petición; se deja un aviso claro.
        if (_opciones.CamposFormularioSanciones.Count == 0)
        {
            avisos.Add(
                "Sanciones no extraídas: el formulario de sanciones no está configurado " +
                "(CamposFormularioSanciones está vacío).");
        }
        else
        {
            try
            {
                var html = await _cliente.EnviarFormularioSancionesAsync(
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
    /// Determina la jornada actual partiendo de
    /// <see cref="OpcionesFfrm.JornadaInicial"/>: avanza mientras la
    /// jornada siguiente tenga algún resultado y retrocede mientras la
    /// actual no tenga ninguno.
    /// </summary>
    private int DeterminarJornadaActual(
        IReadOnlyDictionary<int, List<Partido>> partidosPorJornada, int totalJornadas)
    {
        bool TieneResultados(int jornada) =>
            partidosPorJornada.TryGetValue(jornada, out var partidos)
            && partidos.Any(p => p.Jugado);

        var actual = Math.Clamp(_opciones.JornadaInicial, 1, totalJornadas);
        while (actual < totalJornadas && TieneResultados(actual + 1))
        {
            actual++;
        }

        while (actual > 1 && !TieneResultados(actual))
        {
            actual--;
        }

        return actual;
    }

    /// <summary>Indica si el equipo objetivo juega en el partido (nombre normalizado).</summary>
    private bool EsEquipoObjetivo(Partido partido) =>
        CoincidenNombres(partido.Local, _opciones.NombreEquipoObjetivo)
        || CoincidenNombres(partido.Visitante, _opciones.NombreEquipoObjetivo);

    /// <summary>
    /// Comparación de nombres sin acentos ni mayúsculas y tolerante a
    /// siglas («C.D. Vedruna F.S.» frente a «CD VEDRUNA FS» o «Vedruna»).
    /// Duplica la normalización del Core porque aquella es interna.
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
