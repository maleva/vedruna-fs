using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using VedrunaFS.Web.Servicios;

namespace VedrunaFS.Web.Pages;

/// <summary>
/// Actualización manual: fuerza una extracción inmediata mixta (SoloFutSal y ffrm.es) si se
/// introduce la clave configurada en «Actualizacion:ClaveActualizacionManual».
///
/// Si la clave configurada está vacía, la actualización manual está
/// desactivada: la página lo explica y no se extrae nada, para que nadie
/// pueda forzar extracciones contra SoloFutSal o ffrm.es sin permiso.
/// </summary>
public sealed class ActualizarModel : PaginaBase
{
    private readonly OpcionesActualizacion _opciones;

    public ActualizarModel(CoordinadorActualizacion coordinador, OpcionesActualizacion opciones)
        : base(coordinador)
    {
        _opciones = opciones;
    }

    /// <summary>Clave introducida en el formulario.</summary>
    [BindProperty]
    public string? Clave { get; set; }

    /// <summary>Si hay clave configurada (si no, no se puede actualizar).</summary>
    public bool ClaveConfigurada =>
        !string.IsNullOrWhiteSpace(_opciones.ClaveActualizacionManual);

    /// <summary>Mensaje con el resultado del intento, si lo hubo.</summary>
    public string? Mensaje { get; private set; }

    /// <summary>Si el último intento salió bien; nulo si aún no se intentó.</summary>
    public bool? Correcto { get; private set; }

    public async Task OnGetAsync(CancellationToken cancelacion)
    {
        await CargarDatosAsync(cancelacion);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancelacion)
    {
        await CargarDatosAsync(cancelacion);

        if (!ClaveConfigurada)
        {
            Correcto = false;
            Mensaje = "La actualización manual está desactivada porque no hay clave " +
                      "configurada. No se ha extraído nada.";
            return Page();
        }

        if (!ClaveCorrecta(Clave))
        {
            Correcto = false;
            Mensaje = "Clave incorrecta. No se ha extraído nada.";
            return Page();
        }

        // Clave correcta: extracción forzada (ignora cachés).
        var resultado = await Coordinador.ActualizarAsync(forzar: true, cancelacion);
        Correcto = resultado.Correcto;
        Mensaje = resultado.Mensaje;

        // Refrescar los datos mostrados (fecha de actualización del pie, etc.).
        await CargarDatosAsync(cancelacion);
        return Page();
    }

    /// <summary>
    /// Compara la clave introducida con la configurada en tiempo constante,
    /// para no filtrar información por el tiempo de respuesta.
    /// </summary>
    private bool ClaveCorrecta(string? claveIntroducida)
    {
        if (string.IsNullOrEmpty(claveIntroducida))
        {
            return false;
        }

        var esperada = Encoding.UTF8.GetBytes(_opciones.ClaveActualizacionManual);
        var introducida = Encoding.UTF8.GetBytes(claveIntroducida);
        return CryptographicOperations.FixedTimeEquals(esperada, introducida);
    }
}
