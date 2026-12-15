using VedrunaFS.Core;
using VedrunaFS.Web.Servicios;
using VedrunaFS.Web.Utilidades;

namespace VedrunaFS.Web.Pages;

/// <summary>
/// Portada del Vedruna: posición, puntos y racha en la clasificación,
/// último resultado, próximo partido y novedades recientes. Todo con
/// datos de SoloFutSal, la única fuente de la web.
/// </summary>
public sealed class IndexModel : PaginaBase
{
    public IndexModel(CoordinadorActualizacion coordinador) : base(coordinador)
    {
    }

    /// <summary>Fila del Vedruna en la clasificación, si consta.</summary>
    public ClasificacionEquipo? FilaVedruna { get; private set; }

    /// <summary>Último partido jugado por el Vedruna.</summary>
    public Partido? UltimoPartido { get; private set; }

    /// <summary>Próximo partido del Vedruna aún sin jugar.</summary>
    public Partido? ProximoPartido { get; private set; }

    /// <summary>Novedades más recientes (máximo 5) para la portada.</summary>
    public List<Novedad> NovedadesRecientes { get; private set; } = new();

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        await CargarDatosAsync(cancelacion);
        if (Datos is null)
        {
            return;
        }

        FilaVedruna = Segura(Datos.Clasificacion)
            .FirstOrDefault(fila => UtilidadesEquipo.EsEquipoObjetivo(fila.Equipo));

        var partidosEquipo = Segura(Datos.Partidos)
            .Where(UtilidadesEquipo.JuegaElObjetivo)
            .ToList();

        // Último jugado y próximo por jornada asignada y, a igualdad,
        // por fecha (mismo criterio que el generador estático): si las
        // fechas no constan, manda la jornada, no el orden de la lista.
        UltimoPartido = partidosEquipo
            .Where(partido => partido.Jugado)
            .OrderByDescending(partido => partido.Jornada)
            .ThenByDescending(partido => partido.FechaHora ?? DateTime.MinValue)
            .FirstOrDefault();

        ProximoPartido = partidosEquipo
            .Where(partido => !partido.Jugado)
            .OrderBy(partido => partido.Jornada)
            .ThenBy(partido => partido.FechaHora ?? DateTime.MaxValue)
            .FirstOrDefault();

        NovedadesRecientes = Segura(Datos.Novedades)
            .OrderByDescending(novedad => novedad.DetectadaEl)
            .Take(5)
            .ToList();
    }
}
