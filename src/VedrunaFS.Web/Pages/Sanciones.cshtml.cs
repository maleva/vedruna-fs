using VedrunaFS.Core;
using VedrunaFS.Web.Servicios;

namespace VedrunaFS.Web.Pages;

/// <summary>Sanciones publicadas por el comité de competición.</summary>
public sealed class SancionesModel : PaginaBase
{
    public SancionesModel(CoordinadorActualizacion coordinador) : base(coordinador)
    {
    }

    /// <summary>Sanciones tal como vinieron en la extracción.</summary>
    public List<Sancion> Sanciones { get; private set; } = new();

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        await CargarDatosAsync(cancelacion);
        if (Datos is not null)
        {
            Sanciones = Segura(Datos.Sanciones);
        }
    }
}
