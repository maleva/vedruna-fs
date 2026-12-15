using Microsoft.AspNetCore.Mvc.RazorPages;
using VedrunaFS.Core;
using VedrunaFS.Web.Servicios;

namespace VedrunaFS.Web.Pages;

/// <summary>
/// Base de las páginas que muestran datos de la competición: expone los
/// últimos datos conocidos (<see cref="Datos"/>, <see langword="null"/> si aún
/// no se ha extraído nada) cargados a través del coordinador.
/// </summary>
public abstract class PaginaBase : PageModel
{
    protected PaginaBase(CoordinadorActualizacion coordinador)
    {
        Coordinador = coordinador;
    }

    /// <summary>Coordinador de datos y actualizaciones.</summary>
    protected CoordinadorActualizacion Coordinador { get; }

    /// <summary>Últimos datos conocidos; nulo si aún no hay extracción.</summary>
    public DatosCompeticion? Datos { get; protected set; }

    /// <summary>Si ya hay datos extraídos que mostrar.</summary>
    public bool HayDatos => Datos is not null;

    /// <summary>Carga <see cref="Datos"/> desde el coordinador.</summary>
    protected async Task CargarDatosAsync(CancellationToken cancelacion = default)
    {
        Datos = await Coordinador.ObtenerDatosAsync(cancelacion);
    }

    /// <summary>
    /// Lista segura: devuelve la lista o una vacía si viniera nula (datos
    /// guardados por versiones anteriores, extracción parcial, etc.).
    /// </summary>
    protected static List<T> Segura<T>(List<T>? lista) => lista ?? new List<T>();
}
