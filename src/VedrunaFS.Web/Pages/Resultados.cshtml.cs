using Microsoft.AspNetCore.Mvc;
using VedrunaFS.Core;
using VedrunaFS.Web.Servicios;

namespace VedrunaFS.Web.Pages;

/// <summary>
/// Resultados y partidos de una jornada, elegida con el parámetro
/// «jornada» de la URL (por defecto, la jornada actual). Datos de
/// SoloFutSal, la única fuente de la web.
/// </summary>
public sealed class ResultadosModel : PaginaBase
{
    public ResultadosModel(CoordinadorActualizacion coordinador)
        : base(coordinador)
    {
    }

    /// <summary>Jornada pedida en la URL (?jornada=N).</summary>
    [BindProperty(SupportsGet = true)]
    public int? Jornada { get; set; }

    /// <summary>Jornada que se está mostrando (ya validada).</summary>
    public int JornadaSeleccionada { get; private set; } = 1;

    /// <summary>Total de jornadas conocidas (para el selector).</summary>
    public int TotalJornadas { get; private set; } = 30;

    /// <summary>Partidos de la jornada seleccionada, por fecha.</summary>
    public List<Partido> PartidosJornada { get; private set; } = new();

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        await CargarDatosAsync(cancelacion);

        // El total de jornadas sale del calendario extraído de SoloFutSal
        // (trae la liga completa); sin datos se asumen 30, las de una liga
        // de 16 equipos a doble vuelta.
        var partidos = Datos is null ? new List<Partido>() : Segura(Datos.Partidos);
        TotalJornadas = Math.Max(
            Datos?.JornadaActual ?? 1,
            partidos.Select(partido => partido.Jornada).DefaultIfEmpty(30).Max());

        // Sin jornada en la URL se muestra la actual; siempre dentro de 1..total.
        var pedida = Jornada ?? Datos?.JornadaActual ?? 1;
        JornadaSeleccionada = Math.Clamp(pedida, 1, TotalJornadas);

        PartidosJornada = partidos
            .Where(partido => partido.Jornada == JornadaSeleccionada)
            .OrderBy(partido => partido.FechaHora ?? DateTime.MaxValue)
            .ToList();
    }
}
