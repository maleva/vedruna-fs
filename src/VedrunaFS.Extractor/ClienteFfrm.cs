using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace VedrunaFS.Extractor;

/// <summary>
/// Cliente HTTP educado para ffrm.es: espacia las peticiones reales según
/// <see cref="OpcionesFfrm.SegundosEntrePeticiones"/>, reintenta con espera
/// creciente ante errores transitorios (408/429/5xx y fallos de red) y
/// guarda el HTML en una caché en disco por hash de URL. Las actas, que ya
/// no cambian, se cachean mucho más tiempo. Si la red falla y existe una
/// copia caducada en caché, se devuelve esa copia antes que fallar.
/// </summary>
public class ClienteFfrm
{
    /// <summary>Días que se considera fresca el acta de un partido ya jugado.</summary>
    private const int DiasCacheActas = 30;

    /// <summary>Número total de intentos por petición (el primero más los reintentos).</summary>
    private const int MaxIntentos = 4;

    private readonly HttpClient _http;
    private readonly OpcionesFfrm _opciones;

    /// <summary>Serializa las peticiones reales para poder espaciarlas.</summary>
    private readonly SemaphoreSlim _semaforo = new(1, 1);

    /// <summary>Instante de la última petición real enviada.</summary>
    private DateTimeOffset _ultimaPeticion = DateTimeOffset.MinValue;

    /// <summary>Crea el cliente con el <see cref="HttpClient"/> y las opciones dados.</summary>
    /// <param name="http">Cliente HTTP a usar (lo gestiona el llamador, p. ej. IHttpClientFactory).</param>
    /// <param name="opciones">Configuración del extractor.</param>
    public ClienteFfrm(HttpClient http, OpcionesFfrm opciones)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _opciones = opciones ?? throw new ArgumentNullException(nameof(opciones));
    }

    /// <summary>
    /// Obtiene el HTML de una URL: primero mira la caché en disco y solo
    /// pide a la red si no hay copia fresca o si se fuerza la actualización.
    /// </summary>
    /// <param name="url">URL a obtener.</param>
    /// <param name="forzarActualizacion">
    /// Si es <c>true</c> se salta la caché y se pide a la red (respetando
    /// igualmente el espaciado entre peticiones).
    /// </param>
    /// Las URL de acta (con CodActa) se cachean mucho más tiempo, porque
    /// el acta de un partido jugado ya no cambia.
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <returns>El HTML de la página.</returns>
    public async Task<string> ObtenerHtmlAsync(
        string url,
        bool forzarActualizacion = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        var rutaCache = RutaCachePara(url);
        var esActa = url.Contains("CodActa", StringComparison.OrdinalIgnoreCase);
        var vigencia = esActa
            ? TimeSpan.FromDays(DiasCacheActas)
            : TimeSpan.FromHours(Math.Max(0, _opciones.HorasCacheHtml));

        if (!forzarActualizacion && EsFresca(rutaCache, vigencia))
        {
            return await File.ReadAllTextAsync(rutaCache, Encoding.UTF8, cancellationToken);
        }

        try
        {
            var html = await EnviarConReintentosAsync(
                () => CrearPeticion(HttpMethod.Get, url, contenido: null), cancellationToken);
            await GuardarEnCacheAsync(rutaCache, html, cancellationToken);
            return html;
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException)
                                   && !cancellationToken.IsCancellationRequested)
        {
            // Sin red o con la federación caída: mejor una copia caducada
            // que ningún dato.
            if (File.Exists(rutaCache))
            {
                return await File.ReadAllTextAsync(rutaCache, Encoding.UTF8, cancellationToken);
            }

            throw;
        }
    }

    /// <summary>
    /// Envía el formulario POST de consulta de sanciones de una jornada,
    /// sustituyendo los marcadores {temporada}, {competicion}, {grupo},
    /// {jornada} y {equipo} en los valores configurados. Si no hay campos
    /// configurados no se envía nada y se devuelve <c>null</c>: no se
    /// inventan campos que la federación no haya pedido.
    /// </summary>
    /// <param name="jornada">Jornada a consultar.</param>
    /// <param name="forzarActualizacion">Reservado por simetría con el GET; el POST no usa caché.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <returns>El HTML de respuesta, o <c>null</c> si el formulario no está configurado.</returns>
    public async Task<string?> EnviarFormularioSancionesAsync(
        int jornada,
        bool forzarActualizacion = false,
        CancellationToken cancellationToken = default)
    {
        _ = forzarActualizacion; // El POST de sanciones no se cachea.
        if (_opciones.CamposFormularioSanciones.Count == 0)
        {
            return null;
        }

        var campos = _opciones.CamposFormularioSanciones.ToDictionary(
            par => par.Key,
            par => SustituirMarcadores(par.Value, jornada));

        return await EnviarConReintentosAsync(
            () => CrearPeticion(
                HttpMethod.Post,
                _opciones.UrlConsultaSanciones(),
                new FormUrlEncodedContent(campos)),
            cancellationToken);
    }

    /// <summary>Sustituye los marcadores conocidos en un valor del formulario de sanciones.</summary>
    private string SustituirMarcadores(string valor, int jornada) => valor
        .Replace("{temporada}", _opciones.CodTemporada.ToString())
        .Replace("{competicion}", _opciones.CodCompeticion.ToString())
        .Replace("{grupo}", _opciones.CodGrupo.ToString())
        .Replace("{jornada}", jornada.ToString())
        .Replace("{equipo}", _opciones.CodigoEquipo.ToString());

    /// <summary>Crea una petición nueva (las peticiones no se pueden reenviar) con el User-Agent configurado.</summary>
    private HttpRequestMessage CrearPeticion(HttpMethod metodo, string url, HttpContent? contenido)
    {
        var peticion = new HttpRequestMessage(metodo, url) { Content = contenido };
        if (!string.IsNullOrWhiteSpace(_opciones.UserAgent))
        {
            peticion.Headers.TryAddWithoutValidation("User-Agent", _opciones.UserAgent);
        }

        peticion.Headers.TryAddWithoutValidation("Accept", "text/html");
        return peticion;
    }

    /// <summary>
    /// Envía la petición respetando el espaciado entre peticiones y
    /// reintentando con espera creciente ante 408/429/5xx y errores de red.
    /// </summary>
    private async Task<string> EnviarConReintentosAsync(
        Func<HttpRequestMessage> crearPeticion, CancellationToken cancellationToken)
    {
        Exception? ultimoError = null;

        for (var intento = 1; intento <= MaxIntentos; intento++)
        {
            TimeSpan? esperaReintento = null;
            try
            {
                using var respuesta = await EnviarEspaciadoAsync(crearPeticion, cancellationToken);
                if (respuesta.IsSuccessStatusCode)
                {
                    return await respuesta.Content.ReadAsStringAsync(cancellationToken);
                }

                var codigo = (int)respuesta.StatusCode;
                var reintentable = codigo == 408 || codigo == 429 || codigo >= 500;
                ultimoError = new HttpRequestException(
                    $"La federación respondió {codigo} ({respuesta.StatusCode}).",
                    inner: null,
                    respuesta.StatusCode);
                if (!reintentable)
                {
                    throw ultimoError;
                }

                esperaReintento = respuesta.Headers.RetryAfter?.Delta
                                 ?? TimeSpan.FromSeconds(Math.Pow(2, intento) * 2);
            }
            catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException)
                                       && !cancellationToken.IsCancellationRequested)
            {
                // Error de red o tiempo de espera agotado: reintentable,
                // salvo que ya sea el error HTTP no reintentable de arriba.
                if (ex is HttpRequestException { StatusCode: not null } httpEx
                    && (int)httpEx.StatusCode.Value is not (408 or 429) and < 500)
                {
                    throw;
                }

                ultimoError = ex;
                esperaReintento = TimeSpan.FromSeconds(Math.Pow(2, intento) * 2);
            }

            if (intento < MaxIntentos && esperaReintento.HasValue)
            {
                // Espera acotada: ni ridículamente corta ni eterna si el
                // servidor pide un Retry-After desorbitado.
                var espera = esperaReintento.Value;
                if (espera < TimeSpan.FromSeconds(1)) espera = TimeSpan.FromSeconds(1);
                if (espera > TimeSpan.FromMinutes(2)) espera = TimeSpan.FromMinutes(2);
                await Task.Delay(espera, cancellationToken);
            }
        }

        throw ultimoError ?? new HttpRequestException("No se pudo completar la petición a la federación.");
    }

    /// <summary>
    /// Envía una petición asegurando que ha pasado el tiempo mínimo desde
    /// la anterior petición real. El semáforo evita peticiones en paralelo.
    /// </summary>
    private async Task<HttpResponseMessage> EnviarEspaciadoAsync(
        Func<HttpRequestMessage> crearPeticion, CancellationToken cancellationToken)
    {
        await _semaforo.WaitAsync(cancellationToken);
        try
        {
            var minimo = TimeSpan.FromSeconds(Math.Max(0, _opciones.SegundosEntrePeticiones));
            var transcurrido = DateTimeOffset.UtcNow - _ultimaPeticion;
            if (transcurrido < minimo)
            {
                await Task.Delay(minimo - transcurrido, cancellationToken);
            }

            _ultimaPeticion = DateTimeOffset.UtcNow;
            using var peticion = crearPeticion();
            return await _http.SendAsync(peticion, cancellationToken);
        }
        finally
        {
            _semaforo.Release();
        }
    }

    /// <summary>Ruta del archivo de caché para una URL: hash SHA-256 de la URL en DirectorioCache/html.</summary>
    private string RutaCachePara(string url)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url))).ToLowerInvariant();
        return Path.Combine(_opciones.DirectorioCache, "html", hash + ".html");
    }

    /// <summary>Indica si existe copia en caché y aún está dentro de su vigencia.</summary>
    private static bool EsFresca(string rutaCache, TimeSpan vigencia)
    {
        if (!File.Exists(rutaCache))
        {
            return false;
        }

        var edad = DateTime.UtcNow - File.GetLastWriteTimeUtc(rutaCache);
        return edad >= TimeSpan.Zero && edad <= vigencia;
    }

    /// <summary>Guarda el HTML en caché de forma atómica (temporal + renombrado).</summary>
    private static async Task GuardarEnCacheAsync(string rutaCache, string html, CancellationToken cancellationToken)
    {
        try
        {
            var directorio = Path.GetDirectoryName(rutaCache);
            if (!string.IsNullOrEmpty(directorio))
            {
                Directory.CreateDirectory(directorio);
            }

            var temporal = rutaCache + "." + Guid.NewGuid().ToString("N") + ".tmp";
            await File.WriteAllTextAsync(temporal, html, Encoding.UTF8, cancellationToken);
            File.Move(temporal, rutaCache, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // La caché es una ayuda, no un requisito: si no se puede
            // escribir, la extracción sigue con el HTML ya obtenido.
        }
    }
}
