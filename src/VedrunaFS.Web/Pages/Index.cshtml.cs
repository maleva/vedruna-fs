using VedrunaFS.Core;
using VedrunaFS.Web.Servicios;
using VedrunaFS.Web.Utilidades;

namespace VedrunaFS.Web.Pages;

/// <summary>
/// Portada del Vedruna: posición, puntos y racha en la clasificación, último
/// resultado, próximo partido, goleadores y sanciones del equipo.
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

    /// <summary>Goleadores del Vedruna, de más a menos goles.</summary>
    public List<Goleador> GoleadoresEquipo { get; private set; } = new();

    /// <summary>Sanciones de jugadores del Vedruna.</summary>
    public List<Sancion> SancionesEquipo { get; private set; } = new();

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

        // Último jugado: el de fecha más reciente (sin fecha, por jornada).
        UltimoPartido = partidosEquipo
            .Where(partido => partido.Jugado)
            .OrderByDescending(partido => partido.FechaHora ?? DateTime.MinValue)
            .ThenByDescending(partido => partido.Jornada)
            .FirstOrDefault();

        // Próximo: el no jugado con fecha más cercana (sin fecha, al final).
        ProximoPartido = partidosEquipo
            .Where(partido => !partido.Jugado)
            .OrderBy(partido => partido.FechaHora ?? DateTime.MaxValue)
            .ThenBy(partido => partido.Jornada)
            .FirstOrDefault();

        GoleadoresEquipo = Segura(Datos.Goleadores)
            .Where(goleador => UtilidadesEquipo.EsEquipoObjetivo(goleador.Equipo))
            .OrderByDescending(goleador => goleador.Goles)
            .ToList();

        SancionesEquipo = Segura(Datos.Sanciones)
            .Where(sancion => UtilidadesEquipo.EsEquipoObjetivo(sancion.Equipo))
            .ToList();

        NovedadesRecientes = Segura(Datos.Novedades)
            .OrderByDescending(novedad => novedad.DetectadaEl)
            .Take(5)
            .ToList();
    }
}
