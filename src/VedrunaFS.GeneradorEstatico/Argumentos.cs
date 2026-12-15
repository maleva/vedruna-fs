namespace VedrunaFS.GeneradorEstatico;

/// <summary>
/// Argumentos ya interpretados de la línea de comandos del generador.
/// Vive en su propio archivo porque en un programa de nivel superior
/// (<c>Program.cs</c>) las declaraciones de tipos deben ir tras todas las
/// sentencias, y así queda más claro.
/// </summary>
/// <param name="Salida">Carpeta donde escribir el sitio generado.</param>
/// <param name="Cache">Carpeta de caché HTML y del <c>datos.json</c> anterior.</param>
/// <param name="Forzar">Si se ignora la caché HTML y se pide todo de nuevo.</param>
/// <param name="Fixtures">
/// Carpeta con los HTML de ejemplo para generar sin red, o <c>null</c>.
/// </param>
/// <param name="DatosJson">
/// Ruta de un <c>datos.json</c> ya guardado para regenerar sin red, o <c>null</c>.
/// </param>
public sealed record Argumentos(
    string Salida, string Cache, bool Forzar, string? Fixtures, string? DatosJson);
