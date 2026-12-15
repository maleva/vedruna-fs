using System.Text.Json;
using VedrunaFS.Core;

namespace VedrunaFS.Extractor;

/// <summary>
/// Persistencia de los datos extraídos en un JSON dentro del directorio de
/// caché (<c>datos.json</c>). La escritura es atómica (archivo temporal +
/// renombrado) para que un corte a mitad no deje un JSON corrupto.
/// </summary>
public class AlmacenDatos
{
    private readonly OpcionesSoloFutSal _opciones;

    /// <summary>Opciones de serialización: legible y tolerante a mayúsculas al leer.</summary>
    private static readonly JsonSerializerOptions OpcionesJson = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>Crea el almacén con las opciones del extractor.</summary>
    /// <param name="opciones">Configuración (de ella se usa el directorio de caché).</param>
    public AlmacenDatos(OpcionesSoloFutSal opciones)
    {
        _opciones = opciones ?? throw new ArgumentNullException(nameof(opciones));
    }

    /// <summary>Ruta del archivo JSON de datos.</summary>
    public string RutaDatos => Path.Combine(_opciones.DirectorioCache, "datos.json");

    /// <summary>
    /// Carga los datos guardados, o <c>null</c> si aún no hay archivo o el
    /// contenido no se puede leer como JSON válido.
    /// </summary>
    /// <param name="cancellationToken">Token de cancelación.</param>
    public async Task<DatosCompeticion?> CargarAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(RutaDatos))
        {
            return null;
        }

        try
        {
            await using var flujo = File.OpenRead(RutaDatos);
            return await JsonSerializer.DeserializeAsync<DatosCompeticion>(
                flujo, OpcionesJson, cancellationToken);
        }
        catch (JsonException)
        {
            // JSON corrupto (p. ej. de una versión anterior): se trata como
            // si no hubiera datos y la próxima extracción lo regenera.
            return null;
        }
    }

    /// <summary>Guarda los datos de forma atómica en <c>datos.json</c>.</summary>
    /// <param name="datos">Datos a guardar.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    public async Task GuardarAsync(DatosCompeticion datos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        Directory.CreateDirectory(_opciones.DirectorioCache);
        var temporal = RutaDatos + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var flujo = File.Create(temporal))
            {
                await JsonSerializer.SerializeAsync(flujo, datos, OpcionesJson, cancellationToken);
                await flujo.FlushAsync(cancellationToken);
            }

            File.Move(temporal, RutaDatos, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporal))
            {
                File.Delete(temporal);
            }
        }
    }
}
