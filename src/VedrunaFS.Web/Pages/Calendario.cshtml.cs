using VedrunaFS.Core;
using VedrunaFS.Web.Servicios;
using VedrunaFS.Web.Utilidades;

namespace VedrunaFS.Web.Pages;

/// <summary>
/// Calendario completo del Vedruna: todos sus partidos por jornada, con
/// resultado si ya se jugaron.
/// </summary>
public sealed class CalendarioModel : PaginaBase
{
    public CalendarioModel(CoordinadorActualizacion coordinador) : base(coordinador)
    {
    }

    /// <summary>Partidos del equipo objetivo ordenados por jornada.</summary>
    public List<Partido> PartidosEquipo { get; private set; } = new();

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        await CargarDatosAsync(cancelacion);
        if (Datos is null)
        {
            return;
        }

        // Se prefiere el calendario específico del equipo; si la extracción
        // no lo trajo, se filtra de la lista general de partidos.
        var calendario = Segura(Datos.CalendarioEquipo);
        PartidosEquipo = (calendario.Count > 0
                ? calendario
                : Segura(Datos.Partidos).Where(UtilidadesEquipo.JuegaElObjetivo).ToList())
            .OrderBy(partido => partido.Jornada)
            .ThenBy(partido => partido.FechaHora ?? DateTime.MaxValue)
            .ToList();
    }
}
