using VedrunaFS.Core;
using VedrunaFS.Web.Servicios;

namespace VedrunaFS.Web.Pages;

/// <summary>Clasificación completa de la competición, por posición.</summary>
public sealed class ClasificacionModel : PaginaBase
{
    public ClasificacionModel(CoordinadorActualizacion coordinador) : base(coordinador)
    {
    }

    /// <summary>Filas de la clasificación ordenadas por posición.</summary>
    public List<ClasificacionEquipo> Filas { get; private set; } = new();

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        await CargarDatosAsync(cancelacion);
        if (Datos is not null)
        {
            Filas = Segura(Datos.Clasificacion)
                .OrderBy(fila => fila.Posicion)
                .ToList();
        }
    }
}
