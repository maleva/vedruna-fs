using Microsoft.AspNetCore.Mvc;
using VedrunaFS.Core;
using VedrunaFS.Extractor;
using VedrunaFS.Web.Servicios;

namespace VedrunaFS.Web.Pages;

/// <summary>
/// Resultados y partidos de una jornada, elegida con el parámetro
/// «jornada» de la URL (por defecto, la jornada actual).
/// </summary>
public sealed class ResultadosModel : PaginaBase
{
    private readonly OpcionesFfrm _opcionesFfrm;

    public ResultadosModel(CoordinadorActualizacion coordinador, OpcionesFfrm opcionesFfrm)
        : base(coordinador)
    {
        _opcionesFfrm = opcionesFfrm;
    }

    /// <summary>Jornada pedida en la URL (?jornada=N).</summary>
    [BindProperty(SupportsGet = true)]
    public int? Jornada { get; set; }

    /// <summary>Jornada que se está mostrando (ya validada).</summary>
    public int JornadaSeleccionada { get; private set; } = 1;

    /// <summary>Total de jornadas de la competición (para el selector).</summary>
    public int TotalJornadas { get; private set; } = 30;

    /// <summary>Partidos de la jornada seleccionada, por fecha.</summary>
    public List<Partido> PartidosJornada { get; private set; } = new();

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        await CargarDatosAsync(cancelacion);

        TotalJornadas = _opcionesFfrm.TotalJornadas > 0 ? _opcionesFfrm.TotalJornadas : 30;

        // Sin jornada en la URL se muestra la actual; siempre dentro de 1..total.
        var pedida = Jornada ?? Datos?.JornadaActual ?? 1;
        JornadaSeleccionada = Math.Clamp(pedida, 1, TotalJornadas);

        if (Datos is not null)
        {
            PartidosJornada = Segura(Datos.Partidos)
                .Where(partido => partido.Jornada == JornadaSeleccionada)
                .OrderBy(partido => partido.FechaHora ?? DateTime.MaxValue)
                .ToList();
        }
    }
}
