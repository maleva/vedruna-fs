using VedrunaFS.Core;
using VedrunaFS.Extractor;

namespace VedrunaFS.Web.Servicios;

/// <summary>
/// Resultado de un intento de actualización, listo para mostrar al usuario.
/// </summary>
/// <param name="Correcto">Si la extracción terminó bien.</param>
/// <param name="Mensaje">Texto en español con el resultado.</param>
/// <param name="NovedadesNuevas">Novedades detectadas en esta actualización.</param>
public sealed record ResultadoActualizacion(bool Correcto, string Mensaje, int NovedadesNuevas);

/// <summary>
/// Coordina el acceso a los datos de la competición y las actualizaciones.
///
/// Mantiene en memoria la última copia conocida de <see cref="DatosCompeticion"/>
/// (cargada de disco la primera vez que se pide) y serializa las extracciones
/// con un semáforo, para que la actualización automática y una manual nunca se
/// pisen. Al actualizar: carga los datos anteriores, extrae los nuevos, detecta
/// novedades con <see cref="DetectorNovedades"/>, conserva las novedades
/// anteriores junto a las nuevas (máximo 100) y guarda el resultado.
///
/// Los errores se registran y se devuelven como resultado, sin tumbar la web:
/// si una extracción falla, se siguen sirviendo los últimos datos buenos.
/// </summary>
public sealed class CoordinadorActualizacion
{
    /// <summary>Número máximo de novedades que se conservan en el histórico.</summary>
    private const int MaximoNovedades = 100;

    private readonly AlmacenDatos _almacen;
    private readonly ServicioExtraccion _servicioExtraccion;
    private readonly OpcionesSoloFutSal _opcionesSoloFutSal;
    private readonly ILogger<CoordinadorActualizacion> _registro;

    /// <summary>Serializa las extracciones (solo una a la vez).</summary>
    private readonly SemaphoreSlim _semaforoActualizacion = new(1, 1);

    /// <summary>Serializa la carga inicial desde disco.</summary>
    private readonly SemaphoreSlim _semaforoCarga = new(1, 1);

    private DatosCompeticion? _datos;
    private bool _cargado;

    public CoordinadorActualizacion(
        AlmacenDatos almacen,
        ServicioExtraccion servicioExtraccion,
        OpcionesSoloFutSal opcionesSoloFutSal,
        ILogger<CoordinadorActualizacion> registro)
    {
        _almacen = almacen;
        _servicioExtraccion = servicioExtraccion;
        _opcionesSoloFutSal = opcionesSoloFutSal;
        _registro = registro;
    }

    /// <summary>
    /// Devuelve los últimos datos conocidos, cargándolos de disco la primera
    /// vez. Devuelve <see langword="null"/> si aún no se ha extraído nunca
    /// (o si la carga falla, en cuyo caso se registra el error).
    /// </summary>
    public async Task<DatosCompeticion?> ObtenerDatosAsync(CancellationToken cancelacion = default)
    {
        if (_cargado)
        {
            return _datos;
        }

        await _semaforoCarga.WaitAsync(cancelacion);
        try
        {
            if (!_cargado)
            {
                try
                {
                    _datos = await _almacen.CargarAsync();
                    if (_datos is not null)
                    {
                        // Copia guardada con jornadas mal etiquetadas o
                        // novedades falsas de una regeneración errónea
                        // («Resultado jornada 8» para todo): sanear al
                        // cargar para no servirlas hasta la próxima
                        // actualización, que guardará ya la copia limpia.
                        ParsersSoloFutSal.CorregirJornadasNoFiables(_datos.Partidos);
                        ParsersSoloFutSal.CorregirJornadasNoFiables(_datos.CalendarioEquipo);
                        _datos.Novedades = DetectorNovedades.SanearHistorico(
                            _datos.Novedades, _datos);
                    }
                }
                catch (Exception ex)
                {
                    // Sin datos en memoria la web muestra el aviso de «sin
                    // extraer»; una actualización manual puede arreglarlo.
                    _registro.LogError(ex, "No se pudieron cargar los datos guardados.");
                    _datos = null;
                }

                _cargado = true;
            }
        }
        finally
        {
            _semaforoCarga.Release();
        }

        return _datos;
    }

    /// <summary>
    /// Ejecuta una extracción completa y deja los datos nuevos en memoria y
    /// en disco. Nunca lanza por errores de extracción: los registra y los
    /// devuelve en el <see cref="ResultadoActualizacion"/>.
    /// </summary>
    /// <param name="forzar">
    /// <see langword="true"/> para ignorar la caché y extraer de SoloFutSal sí o sí
    /// (actualización manual); <see langword="false"/> en la automática.
    /// </param>
    public async Task<ResultadoActualizacion> ActualizarAsync(
        bool forzar, CancellationToken cancelacion = default)
    {
        await _semaforoActualizacion.WaitAsync(cancelacion);
        try
        {
            var anteriores = await ObtenerDatosAsync(cancelacion);
            var nuevos = await _servicioExtraccion.ExtraerAsync(forzar, cancelacion);

            // Si el extractor devuelve la misma instancia (datos de caché),
            // no hay nada que comparar ni novedades que fusionar.
            var detectadas = new List<Novedad>();
            if (!ReferenceEquals(anteriores, nuevos))
            {
                // Sanear la copia anterior antes de comparar: con las
                // jornadas mal etiquetadas, todo resultado conocido
                // saldría como novedad al corregirse la etiqueta, y el
                // histórico guardado puede traer novedades falsas de
                // la regeneración errónea («Resultado jornada 8»).
                if (anteriores is not null)
                {
                    ParsersSoloFutSal.CorregirJornadasNoFiables(anteriores.Partidos);
                    ParsersSoloFutSal.CorregirJornadasNoFiables(anteriores.CalendarioEquipo);
                    anteriores.Novedades = DetectorNovedades.SanearHistorico(
                        anteriores.Novedades,
                        nuevos.Partidos.Count > 0 ? nuevos : anteriores);
                }

                detectadas = DetectorNovedades.Comparar(
                    anteriores, nuevos, NombreEquipoObjetivo(), DateTimeOffset.Now);

                // Histórico: novedades nuevas delante, conservando las
                // anteriores hasta un máximo de 100.
                var historico = anteriores?.Novedades ?? new List<Novedad>();
                nuevos.Novedades = detectadas
                    .Concat(historico)
                    .OrderByDescending(novedad => novedad.DetectadaEl)
                    .Take(MaximoNovedades)
                    .ToList();
            }

            await _almacen.GuardarAsync(nuevos);
            _datos = nuevos;
            _cargado = true;

            _registro.LogInformation(
                "Datos actualizados (forzar={Forzar}). Novedades nuevas: {Novedades}.",
                forzar, detectadas.Count);

            return new ResultadoActualizacion(
                Correcto: true,
                Mensaje: detectadas.Count == 0
                    ? "Datos actualizados. No hay novedades nuevas."
                    : $"Datos actualizados. Se han detectado {detectadas.Count} novedades nuevas.",
                NovedadesNuevas: detectadas.Count);
        }
        catch (OperationCanceledException) when (cancelacion.IsCancellationRequested)
        {
            // Cancelación al apagar la aplicación: no es un error.
            throw;
        }
        catch (Exception ex)
        {
            _registro.LogError(ex, "Falló la actualización de datos (forzar={Forzar}).", forzar);
            return new ResultadoActualizacion(
                Correcto: false,
                Mensaje: $"No se pudieron actualizar los datos: {ex.Message} " +
                         "Se siguen mostrando los últimos datos conocidos.",
                NovedadesNuevas: 0);
        }
        finally
        {
            _semaforoActualizacion.Release();
        }
    }

    /// <summary>
    /// Nombre del equipo objetivo para el detector de novedades; si no está
    /// configurado se usa «Vedruna».
    /// </summary>
    private string NombreEquipoObjetivo() =>
        string.IsNullOrWhiteSpace(_opcionesSoloFutSal.NombreEquipoObjetivo)
            ? "Vedruna"
            : _opcionesSoloFutSal.NombreEquipoObjetivo.Trim();
}
