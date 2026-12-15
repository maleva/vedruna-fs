using VedrunaFS.Core;
using VedrunaFS.Web.Servicios;

namespace VedrunaFS.Web.Pages;

/// <summary>Tabla de goleadores de la competición, de más a menos goles.</summary>
public sealed class GoleadoresModel : PaginaBase
{
    public GoleadoresModel(CoordinadorActualizacion coordinador) : base(coordinador)
    {
    }

    /// <summary>Goleadores ordenados por goles (y posición si consta).</summary>
    public List<Goleador> Goleadores { get; private set; } = new();

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        await CargarDatosAsync(cancelacion);
        if (Datos is not null)
        {
            Goleadores = Segura(Datos.Goleadores)
                .OrderByDescending(goleador => goleador.Goles)
                .ThenBy(goleador => goleador.Posicion ?? int.MaxValue)
                .ToList();
        }
    }
}
