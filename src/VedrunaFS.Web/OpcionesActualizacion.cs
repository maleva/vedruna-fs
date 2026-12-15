namespace VedrunaFS.Web;

/// <summary>
/// Opciones propias de la web para la actualización de datos.
/// Se enlazan desde la sección «Actualizacion» de appsettings.json
/// (o de variables de entorno, p. ej. Actualizacion__ClaveActualizacionManual).
/// </summary>
public sealed class OpcionesActualizacion
{
    /// <summary>
    /// Horas entre extracciones automáticas. También es la antigüedad máxima
    /// que pueden tener los datos guardados al arrancar sin volver a extraer.
    /// </summary>
    public double IntervaloHoras { get; set; } = 6;

    /// <summary>
    /// Si es <see langword="true"/>, la web extrae datos al arrancar cuando no
    /// hay datos o están caducados, y después cada <see cref="IntervaloHoras"/>.
    /// </summary>
    public bool ExtraccionAutomatica { get; set; } = true;

    /// <summary>
    /// Clave que hay que introducir en la página «Actualizar» para forzar una
    /// extracción manual. Si está vacía (valor por defecto), la actualización
    /// manual queda desactivada: así nadie puede forzar extracciones hasta que
    /// el responsable configure una clave.
    /// </summary>
    public string ClaveActualizacionManual { get; set; } = "";
}
