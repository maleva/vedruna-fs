using VedrunaFS.Core;
using VedrunaFS.Web.Servicios;

namespace VedrunaFS.Web.Pages;

/// <summary>
/// Histórico de novedades detectadas entre extracciones de SoloFutSal
/// (resultados nuevos o corregidos y cambios de posición), de la más
/// reciente a la más antigua.
/// </summary>
public sealed class NovedadesModel : PaginaBase
{
    public NovedadesModel(CoordinadorActualizacion coordinador) : base(coordinador)
    {
    }

    /// <summary>Novedades ordenadas por fecha de detección descendente.</summary>
    public List<Novedad> Novedades { get; private set; } = new();

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        await CargarDatosAsync(cancelacion);
        if (Datos is not null)
        {
            Novedades = Segura(Datos.Novedades)
                .OrderByDescending(novedad => novedad.DetectadaEl)
                .ToList();
        }
    }
}
