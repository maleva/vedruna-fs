using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace VedrunaFS.Web.Pages;

/// <summary>
/// Página de error genérica. No muestra detalles internos; solo el
/// identificador de la petición para poder localizarla en los registros.
/// </summary>
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
[IgnoreAntiforgeryToken]
public sealed class ErrorModel : PageModel
{
    /// <summary>Identificador de la petición que falló, si lo hay.</summary>
    public string? IdPeticion { get; private set; }

    /// <summary>Si merece la pena mostrar el identificador.</summary>
    public bool MostrarId => !string.IsNullOrEmpty(IdPeticion);

    public void OnGet()
    {
        IdPeticion = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
    }
}
