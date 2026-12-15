using Microsoft.AspNetCore.Mvc.RazorPages;

namespace VedrunaFS.Web.Pages;

/// <summary>
/// Página «Sobre esta web»: qué es, de dónde salen los datos (solo
/// SoloFutSal, citado como piden sus condiciones para clubes) y qué no
/// muestra (goleadores, sanciones, plantilla y actas, que no están en esa
/// fuente), con enlace informativo a la web oficial de la federación.
/// No necesita datos extraídos, así que no hereda de
/// <see cref="PaginaBase"/>.
/// </summary>
public sealed class SobreModel : PageModel
{
    public void OnGet()
    {
    }
}
