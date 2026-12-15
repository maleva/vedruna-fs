using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace VedrunaFS.Extractor;

/// <summary>
/// HTML obtenido de SoloFutSal y su procedencia dentro de la caché local.
/// </summary>
/// <param name="Html">Contenido HTML de la página.</param>
/// <param name="DesdeCache">
/// <c>true</c> si el HTML salió de la caché en disco sin pedirlo a la red.
/// </param>
/// <param name="EsCopiaCaducada">
/// <c>true</c> si SoloFutSal no respondió y se ha usado una copia en caché
/// ya caducada; quien llama debe anotar un aviso para que se sepa que los
/// datos pueden no ser los últimos publicados.
/// </param>
public sealed record HtmlSoloFutSal(string Html, bool DesdeCache, bool EsCopiaCaducada);

/// <summary>
/// Cliente HTTP educado para SoloFutSal (salacanario.es): respeta el
/// <c>Crawl-delay: 5</c> de su <c>robots.txt</c> como mínimo, se identifica
/// con un User-Agent propio e identificable, reintenta con espera creciente
/// ante errores transitorios (408/429/5xx y fallos de red) y guarda el HTML
/// en una caché en disco por hash de URL. Si la red falla y existe una
/// copia caducada en caché, la devuelve marcada como caducada antes que
/// dejar la extracción sin resultados, calendario ni clasificación.
/// </summary>
public class ClienteSoloFutSal
{
    /// <summary>Pausa mínima obligada por el Crawl-delay de SoloFutSal.</summary>
    private const int SegundosMinimosEntrePeticiones = 5;

    /// <summary>Número total de intentos por petición (el primero más los reintentos).</summary>
    private const int MaxIntentos = 4;

    /// <summary>
    /// Nombres de rastreadores que SoloFutSal bloquea expresamente. Si la
    /// configuración trajera uno por error, se sustituye por el User-Agent
    /// propio por defecto: nada de disfrazarse de un agente bloqueado.
    /// </summary>
    private static readonly string[] AgentesBloqueados =
    {
        "GPTBot", "ChatGPT-User", "ClaudeBot", "anthropic-ai", "CCBot",
        "Bytespider", "PerplexityBot",
    };

    private readonly HttpClient _http;
    private readonly OpcionesSoloFutSal _opciones;

    /// <summary>Serializa las peticiones reales para poder espaciarlas.</summary>
    private readonly SemaphoreSlim _semaforo = new(1, 1);

    /// <summary>Instante de la última petición real enviada.</summary>
    private DateTimeOffset _ultimaPeticion = DateTimeOffset.MinValue;

    /// <summary>Crea el cliente con el <see cref="HttpClient"/> y las opciones dados.</summary>
    /// <param name="http">Cliente HTTP a usar (lo gestiona el llamador, p. ej. IHttpClientFactory).</param>
    /// <param name="opciones">Configuración del extractor de SoloFutSal.</param>
    public ClienteSoloFutSal(HttpClient http, OpcionesSoloFutSal opciones)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _opciones = opciones ?? throw new ArgumentNullException(nameof(opciones));
    }

    /// <summary>
    /// Obtiene el HTML de una URL de SoloFutSal: primero mira la caché en
    /// disco y solo pide a la red si no hay copia fresca o si se fuerza la
    /// actualización. Si la red falla, devuelve la copia caducada marcada
    /// como tal; si ni siquiera hay copia, relanza el error.
    /// </summary>
    /// <param name="url">URL a obtener.</param>
    /// <param name="forzarActualizacion">
    /// Si es <c>true</c> se salta la caché fresca y se pide a la red,
    /// respetando igualmente la pausa de cinco segundos entre peticiones.
    /// </param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <returns>El HTML y si procede de caché fresca o caducada.</returns>
    public async Task<HtmlSoloFutSal> ObtenerHtmlAsync(
        string url,
        bool forzarActualizacion = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        var rutaCache = RutaCachePara(url);
        var vigencia = TimeSpan.FromHours(Math.Max(0, _opciones.HorasCacheHtml));

        if (!forzarActualizacion && EsFresca(rutaCache, vigencia))
        {
            var htmlCache = await File.ReadAllTextAsync(rutaCache, Encoding.UTF8, cancellationToken);
            return new HtmlSoloFutSal(htmlCache, DesdeCache: true, EsCopiaCaducada: false);
        }

        try
        {
            var html = await EnviarConReintentosAsync(url, cancellationToken);
            await GuardarEnCacheAsync(rutaCache, html, cancellationToken);
            return new HtmlSoloFutSal(html, DesdeCache: false, EsCopiaCaducada: false);
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException)
                                   && !cancellationToken.IsCancellationRequested)
        {
            // SoloFutSal caído o sin red: mejor la última copia conocida,
            // avisando de que está caducada, que quedarse sin datos.
            if (File.Exists(rutaCache))
            {
                var htmlCaducado = await File.ReadAllTextAsync(
                    rutaCache, Encoding.UTF8, cancellationToken);
                return new HtmlSoloFutSal(htmlCaducado, DesdeCache: true, EsCopiaCaducada: true);
            }

            throw;
        }
    }

    /// <summary>User-Agent a enviar: el configurado salvo que nombre a un agente bloqueado.</summary>
    private string UserAgentSeguro()
    {
        var configurado = _opciones.UserAgent;
        if (string.IsNullOrWhiteSpace(configurado)
            || AgentesBloqueados.Any(agente =>
                configurado.Contains(agente, StringComparison.OrdinalIgnoreCase)))
        {
            return new OpcionesSoloFutSal().UserAgent;
        }

        return configurado;
    }

    /// <summary>Crea una petición nueva (las peticiones no se pueden reenviar) ya identificada.</summary>
    private HttpRequestMessage CrearPeticion(string url)
    {
        var peticion = new HttpRequestMessage(HttpMethod.Get, url);
        peticion.Headers.TryAddWithoutValidation("User-Agent", UserAgentSeguro());
        peticion.Headers.TryAddWithoutValidation("Accept", "text/html");
        return peticion;
    }

    /// <summary>
    /// Envía la petición respetando el espaciado entre peticiones y
    /// reintentando con espera creciente ante 408/429/5xx y errores de red.
    /// </summary>
    private async Task<string> EnviarConReintentosAsync(
        string url, CancellationToken cancellationToken)
    {
        Exception? ultimoError = null;

        for (var intento = 1; intento <= MaxIntentos; intento++)
        {
            TimeSpan? esperaReintento = null;
            try
            {
                using var respuesta = await EnviarEspaciadoAsync(url, cancellationToken);
                if (respuesta.IsSuccessStatusCode)
                {
                    return await respuesta.Content.ReadAsStringAsync(cancellationToken);
                }

                var codigo = (int)respuesta.StatusCode;
                var reintentable = codigo == 408 || codigo == 429 || codigo >= 500;
                ultimoError = new HttpRequestException(
                    $"SoloFutSal respondió {codigo} ({respuesta.StatusCode}).",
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

        throw ultimoError ?? new HttpRequestException("No se pudo completar la petición a SoloFutSal.");
    }

    /// <summary>
    /// Envía una petición asegurando que ha pasado la pausa mínima (cinco
    /// segundos o la configurada si es mayor) desde la anterior petición
    /// real. El semáforo evita peticiones en paralelo.
    /// </summary>
    private async Task<HttpResponseMessage> EnviarEspaciadoAsync(
        string url, CancellationToken cancellationToken)
    {
        await _semaforo.WaitAsync(cancellationToken);
        try
        {
            var segundos = Math.Max(
                SegundosMinimosEntrePeticiones, _opciones.SegundosEntrePeticiones);
            var minimo = TimeSpan.FromSeconds(segundos);
            var transcurrido = DateTimeOffset.UtcNow - _ultimaPeticion;
            if (transcurrido < minimo)
            {
                await Task.Delay(minimo - transcurrido, cancellationToken);
            }

            _ultimaPeticion = DateTimeOffset.UtcNow;
            using var peticion = CrearPeticion(url);
            return await _http.SendAsync(peticion, cancellationToken);
        }
        finally
        {
            _semaforo.Release();
        }
    }

    /// <summary>
    /// Ruta del archivo de caché para una URL: hash SHA-256 de la URL en
    /// DirectorioCache/html-solofutsal, separado de la caché de la FFRM.
    /// </summary>
    private string RutaCachePara(string url)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url))).ToLowerInvariant();
        return Path.Combine(_opciones.DirectorioCache, "html-solofutsal", hash + ".html");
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
    private static async Task GuardarEnCacheAsync(
        string rutaCache, string html, CancellationToken cancellationToken)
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
