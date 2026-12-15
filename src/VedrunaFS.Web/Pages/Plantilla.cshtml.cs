using VedrunaFS.Core;
using VedrunaFS.Web.Servicios;

namespace VedrunaFS.Web.Pages;

/// <summary>
/// Ficha del Vedruna: pabellón, equipación, técnico, delegados y plantilla.
/// </summary>
public sealed class PlantillaModel : PaginaBase
{
    public PlantillaModel(CoordinadorActualizacion coordinador) : base(coordinador)
    {
    }

    /// <summary>Detalle del equipo objetivo, si la extracción lo trajo.</summary>
    public EquipoDetalle? Equipo => Datos?.Equipo;

    /// <summary>Plantilla ordenada por dorsal (sin dorsal, al final).</summary>
    public List<Jugador> Jugadores { get; private set; } = new();

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        await CargarDatosAsync(cancelacion);
        if (Equipo is not null)
        {
            Jugadores = Segura(Equipo.Plantilla)
                .OrderBy(jugador => jugador.Dorsal ?? int.MaxValue)
                .ThenBy(jugador => jugador.Nombre)
                .ToList();
        }
    }
}
