using System.Globalization;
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
///
/// Límites duros para que nunca se quede colgado ni falle en silencio:
/// timeout por intento (configurable, 30 s por defecto), intentos totales
/// acotados (3 por defecto), espera entre reintentos acotada a 30 s y
/// registro opcional de cada paso —URL, intento, código HTTP, bytes y
/// error— en <see cref="Registro"/>. Sin ese registro, una extracción
/// vacía desde un servidor (p. ej. GitHub Actions, cuyas IP puede
/// bloquear SoloFutSal con 403/429) no dejaba rastro del motivo.
/// </summary>
public class ClienteSoloFutSal
{
    /// <summary>Pausa mínima obligada por el Crawl-delay de SoloFutSal.</summary>
    private const int SegundosMinimosEntrePeticiones = 5;

    /// <summary>Espera máxima entre reintentos, aunque el servidor pida más.</summary>
    private static readonly TimeSpan EsperaMaximaReintento = TimeSpan.FromSeconds(30);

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

    /// <summary>
    /// Cabeceras ya avisadas por contener caracteres no ASCII, para no
    /// repetir el mismo aviso en cada petición y cada reintento.
    /// </summary>
    private readonly HashSet<string> _cabecerasNoAsciiAvisadas =
        new(StringComparer.OrdinalIgnoreCase);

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
    /// Registro diagnóstico opcional: recibe una línea por paso (caché,
    /// intento, código HTTP, bytes, espera de reintento y error). El
    /// generador de GitHub Pages lo conecta a la consola para que el log
    /// de Actions diga exactamente qué respondió SoloFutSal; la web puede
    /// dejarlo a <c>null</c> o conectarlo a su propio registro.
    /// </summary>
    public Action<string>? Registro { get; set; }

    /// <summary>Escribe una línea en el registro diagnóstico, si hay uno.</summary>
    private void Registrar(string mensaje) => Registro?.Invoke(mensaje);

    /// <summary>Intentos totales acotados según la configuración (1–5).</summary>
    private int IntentosMaximos =>
        Math.Clamp(_opciones.IntentosMaximosPeticion, 1, 5);

    /// <summary>Timeout por intento acotado según la configuración (1–120 s).</summary>
    private TimeSpan TimeoutPeticion =>
        TimeSpan.FromSeconds(Math.Clamp(_opciones.SegundosTimeoutPeticion, 1, 120));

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
            Registrar(
                $"[SoloFutSal] Caché fresca para {url} ({htmlCache.Length} caracteres); no se pide a la red.");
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
                Registrar(
                    $"[SoloFutSal] Falló la red para {url} ({ex.Message}); " +
                    $"se usa la copia caducada de caché ({htmlCaducado.Length} caracteres).");
                return new HtmlSoloFutSal(htmlCaducado, DesdeCache: true, EsCopiaCaducada: true);
            }

            Registrar(
                $"[SoloFutSal] Falló la red para {url} y no hay copia en caché: {ex.Message}");
            throw;
        }
    }

    /// <summary>
    /// User-Agent a enviar: el configurado salvo que nombre a un agente
    /// bloqueado, y siempre saneado a ASCII (ver
    /// <see cref="SanearValorCabecera"/>). Si al sanearlo no quedara nada
    /// aprovechable, se usa el propio por defecto.
    /// </summary>
    private string UserAgentSeguro()
    {
        var configurado = _opciones.UserAgent;
        if (string.IsNullOrWhiteSpace(configurado)
            || AgentesBloqueados.Any(agente =>
                configurado.Contains(agente, StringComparison.OrdinalIgnoreCase)))
        {
            return new OpcionesSoloFutSal().UserAgent;
        }

        var saneado = SanearValorCabecera("User-Agent", configurado);
        return string.IsNullOrWhiteSpace(saneado)
            ? new OpcionesSoloFutSal().UserAgent
            : saneado;
    }

    /// <summary>Crea una petición nueva (las peticiones no se pueden reenviar) ya identificada.</summary>
    private HttpRequestMessage CrearPeticion(string url)
    {
        var peticion = new HttpRequestMessage(HttpMethod.Get, url);
        AnadirCabeceraAscii(peticion, "User-Agent", UserAgentSeguro());
        AnadirCabeceraAscii(peticion, "Accept", "text/html");
        return peticion;
    }

    /// <summary>
    /// Añade una cabecera saneando antes su valor a ASCII. Es la guarda
    /// contra el fallo que dejó la extracción vacía en GitHub Actions:
    /// el User-Agent llevaba «caché» y <see cref="HttpClient"/> rechazaba
    /// las tres peticiones antes de enviarlas con «Request headers must
    /// contain only ASCII characters». Ninguna cabecera que ponga este
    /// cliente debe poder tumbar así la extracción entera.
    /// </summary>
    private void AnadirCabeceraAscii(
        HttpRequestMessage peticion, string nombre, string valor)
    {
        var saneado = SanearValorCabecera(nombre, valor);
        if (string.IsNullOrWhiteSpace(saneado))
        {
            Registrar(
                $"[SoloFutSal] Aviso: la cabecera {nombre} quedó vacía al " +
                "sanearla a ASCII y no se envía.");
            return;
        }

        peticion.Headers.TryAddWithoutValidation(nombre, saneado);
    }

    /// <summary>
    /// Deja un valor de cabecera en ASCII imprimible: quita las tildes y
    /// demás marcas diacríticas (é → e, ñ → n) y descarta cualquier otro
    /// carácter no ASCII o de control (incluidos CR/LF). Si ha tenido que
    /// tocar algo, lo avisa una sola vez por cabecera en
    /// <see cref="Registro"/> en vez de fallar todas las peticiones.
    /// </summary>
    private string SanearValorCabecera(string nombre, string valor)
    {
        if (valor.All(c => c is >= ' ' and <= '~'))
        {
            return valor;
        }

        var constructor = new StringBuilder(valor.Length);
        foreach (var c in valor.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c)
                == UnicodeCategory.NonSpacingMark)
            {
                // La tilde o diéresis separada de su letra: fuera, la
                // letra base (ASCII) ya se ha quedado.
                continue;
            }

            if (c is >= ' ' and <= '~')
            {
                constructor.Append(c);
            }
        }

        var saneado = constructor.ToString().Trim();
        if (_cabecerasNoAsciiAvisadas.Add(nombre))
        {
            Registrar(
                $"[SoloFutSal] Aviso: la cabecera {nombre} contenía " +
                "caracteres no ASCII y se ha saneado a " +
                $"«{saneado}»; las cabeceras HTTP solo admiten ASCII. " +
                "Conviene corregir el valor en la configuración.");
        }

        return saneado;
    }

    /// <summary>
    /// Envía la petición respetando el espaciado entre peticiones y
    /// reintentando con espera creciente y acotada ante 408/429/5xx,
    /// errores de red y timeouts. Cada intento tiene su propio timeout
    /// duro (<see cref="OpcionesSoloFutSal.SegundosTimeoutPeticion"/>) que
    /// cubre conexión, cabeceras y lectura completa del HTML, y cada paso
    /// queda en <see cref="Registro"/>: sin eso, un 403 por bloqueo de IP
    /// o una página de consentimiento se traducían en «extracción vacía»
    /// sin motivo visible.
    /// </summary>
    private async Task<string> EnviarConReintentosAsync(
        string url, CancellationToken cancellationToken)
    {
        Exception? ultimoError = null;
        var intentosMaximos = IntentosMaximos;

        for (var intento = 1; intento <= intentosMaximos; intento++)
        {
            TimeSpan? esperaReintento = null;
            // Timeout duro por intento, enlazado con la cancelación de
            // quien llama para distinguir «se acabó el tiempo» de
            // «nos han cancelado».
            using var limiteIntento = CancellationTokenSource
                .CreateLinkedTokenSource(cancellationToken);
            limiteIntento.CancelAfter(TimeoutPeticion);
            var reloj = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                Registrar(
                    $"[SoloFutSal] Pidiendo {url} (intento {intento}/{intentosMaximos}, " +
                    $"timeout {TimeoutPeticion.TotalSeconds:0} s)…");
                using var respuesta = await EnviarEspaciadoAsync(url, limiteIntento.Token);
                var cuerpo = await respuesta.Content.ReadAsStringAsync(limiteIntento.Token);
                reloj.Stop();

                var codigo = (int)respuesta.StatusCode;
                Registrar(
                    $"[SoloFutSal] {url} → HTTP {codigo} ({respuesta.StatusCode}), " +
                    $"{Encoding.UTF8.GetByteCount(cuerpo)} bytes en {reloj.ElapsedMilliseconds} ms.");
                if (respuesta.IsSuccessStatusCode)
                {
                    return cuerpo;
                }

                // El principio del cuerpo delata la causa: página de
                // bloqueo (403 de un WAF), consentimiento, mantenimiento…
                Registrar(
                    $"[SoloFutSal] Principio de la respuesta {codigo}: {Resumen(cuerpo)}");
                var reintentable = codigo == 408 || codigo == 429 || codigo >= 500;
                ultimoError = new HttpRequestException(
                    $"SoloFutSal respondió {codigo} ({respuesta.StatusCode}) al pedir {url}.",
                    inner: null,
                    respuesta.StatusCode);
                if (!reintentable)
                {
                    throw ultimoError;
                }

                esperaReintento = respuesta.Headers.RetryAfter?.Delta
                                 ?? TimeSpan.FromSeconds(Math.Pow(2, intento) * 2);
            }
            catch (OperationCanceledException ex)
                when (!cancellationToken.IsCancellationRequested)
            {
                // No nos cancelaron: se agotó el timeout del intento (o el
                // del HttpClient). Reintentable, pero registrado como tal.
                reloj.Stop();
                ultimoError = new HttpRequestException(
                    $"SoloFutSal no respondió en {TimeoutPeticion.TotalSeconds:0} s al pedir {url} " +
                    $"(intento {intento}/{intentosMaximos}).",
                    ex);
                Registrar($"[SoloFutSal] Timeout en {url}: {ultimoError.Message}");
                esperaReintento = TimeSpan.FromSeconds(Math.Pow(2, intento) * 2);
            }
            catch (HttpRequestException ex)
                when (!cancellationToken.IsCancellationRequested)
            {
                reloj.Stop();
                // Error HTTP no reintentable (403, 404…): fuera sin
                // reintentar, que reintentar un bloqueo solo lo agrava.
                if (ex.StatusCode is not null
                    && (int)ex.StatusCode.Value is not (408 or 429) and < 500)
                {
                    Registrar(
                        $"[SoloFutSal] Error no reintentable en {url}: {ex.Message}");
                    throw;
                }

                ultimoError = ex;
                Registrar(
                    $"[SoloFutSal] Error de red en {url} " +
                    $"(intento {intento}/{intentosMaximos}): {ex.Message}");
                esperaReintento = TimeSpan.FromSeconds(Math.Pow(2, intento) * 2);
            }

            if (intento < intentosMaximos && esperaReintento.HasValue)
            {
                // Espera acotada: ni ridículamente corta ni eterna si el
                // servidor pide un Retry-After desorbitado.
                var espera = esperaReintento.Value;
                if (espera < TimeSpan.FromSeconds(1)) espera = TimeSpan.FromSeconds(1);
                if (espera > EsperaMaximaReintento) espera = EsperaMaximaReintento;
                Registrar(
                    $"[SoloFutSal] Reintentando {url} en {espera.TotalSeconds:0} s…");
                await Task.Delay(espera, cancellationToken);
            }
        }

        throw ultimoError ?? new HttpRequestException(
            $"No se pudo completar la petición a SoloFutSal: {url}.");
    }

    /// <summary>
    /// Primeros caracteres de un cuerpo en una sola línea, para registrar
    /// qué devolvió el servidor sin volcar la página entera en el log.
    /// </summary>
    private static string Resumen(string cuerpo)
    {
        var unaLinea = string.Join(
            " ", cuerpo.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return unaLinea.Length <= 200 ? unaLinea : unaLinea[..200] + "…";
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
