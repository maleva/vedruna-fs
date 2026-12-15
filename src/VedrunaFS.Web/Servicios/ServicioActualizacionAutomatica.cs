namespace VedrunaFS.Web.Servicios;

/// <summary>
/// Servicio en segundo plano que mantiene los datos al día:
/// al arrancar extrae si no hay datos o están caducados (más antiguos que el
/// intervalo configurado) y después repite la extracción cada intervalo.
///
/// Si <see cref="OpcionesActualizacion.ExtraccionAutomatica"/> está desactivada,
/// solo carga los datos guardados en memoria y termina. Los fallos de
/// extracción los absorbe <see cref="CoordinadorActualizacion"/>, así que este
/// servicio nunca tumba la web.
/// </summary>
public sealed class ServicioActualizacionAutomatica : BackgroundService
{
    private readonly CoordinadorActualizacion _coordinador;
    private readonly OpcionesActualizacion _opciones;
    private readonly ILogger<ServicioActualizacionAutomatica> _registro;

    public ServicioActualizacionAutomatica(
        CoordinadorActualizacion coordinador,
        OpcionesActualizacion opciones,
        ILogger<ServicioActualizacionAutomatica> registro)
    {
        _coordinador = coordinador;
        _opciones = opciones;
        _registro = registro;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_opciones.ExtraccionAutomatica)
        {
            _registro.LogInformation(
                "Extracción automática desactivada; solo se cargan los datos guardados.");
            await _coordinador.ObtenerDatosAsync(stoppingToken);
            return;
        }

        var intervalo = Intervalo();
        try
        {
            // Primera pasada: extraer solo si no hay datos o están caducados.
            var datos = await _coordinador.ObtenerDatosAsync(stoppingToken);
            if (NecesitaActualizacion(datos?.ActualizadoEl, intervalo))
            {
                _registro.LogInformation(
                    "Sin datos o datos caducados al arrancar: extrayendo de SoloFutSal y ffrm.es.");
                await _coordinador.ActualizarAsync(forzar: false, stoppingToken);
            }
            else
            {
                _registro.LogInformation(
                    "Datos vigentes al arrancar (actualizados el {ActualizadoEl}).",
                    datos!.ActualizadoEl);
            }

            // Pasadas siguientes: una extracción por intervalo.
            using var temporizador = new PeriodicTimer(intervalo);
            while (await temporizador.WaitForNextTickAsync(stoppingToken))
            {
                await _coordinador.ActualizarAsync(forzar: false, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Apagado normal de la aplicación.
        }
    }

    /// <summary>
    /// Intervalo entre extracciones; si la configuración trae un valor no
    /// válido (cero o negativo) se usan 6 horas.
    /// </summary>
    private TimeSpan Intervalo() =>
        _opciones.IntervaloHoras > 0
            ? TimeSpan.FromHours(_opciones.IntervaloHoras)
            : TimeSpan.FromHours(6);

    /// <summary>
    /// Hay que extraer si nunca se ha extraído o si los datos superan la
    /// antigüedad del intervalo.
    /// </summary>
    private static bool NecesitaActualizacion(DateTimeOffset? actualizadoEl, TimeSpan intervalo) =>
        actualizadoEl is null || DateTimeOffset.Now - actualizadoEl.Value >= intervalo;
}
