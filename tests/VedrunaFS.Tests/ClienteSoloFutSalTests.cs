using System.Net;
using System.Text;
using VedrunaFS.Extractor;
using Xunit;

namespace VedrunaFS.Tests;

/// <summary>
/// Pruebas del cliente de SoloFutSal con un manejador HTTP falso: sin red
/// real. Cubren lo que dejó la primera publicación en GitHub Pages sin
/// diagnóstico —un 403/429 por bloqueo de IP debe verse en el registro y
/// no reintentarse, un timeout debe cortarse pronto y registrarse, y si
/// la red falla con copia en caché se devuelve la copia caducada, y las
/// cabeceras van siempre en ASCII: el User-Agent llevaba «caché» y
/// HttpClient rechazaba las peticiones antes de enviarlas («Request
/// headers must contain only ASCII characters»), dejando la extracción
/// vacía en GitHub Actions—.
///
/// Ojo: la pausa mínima de 5 s entre peticiones se respeta también aquí,
/// así que las pruebas con reintento o segunda petición tardan unos
/// segundos. Es intencionado: es el Crawl-delay de SoloFutSal.
/// </summary>
public class ClienteSoloFutSalTests : IDisposable
{
    private const string Url =
        "https://salacanario.es/murcia-primera-preferente-autonomica/calendario";

    private readonly string _directorioCache =
        Path.Combine(Path.GetTempPath(), "vedrunafs-tests-" + Guid.NewGuid().ToString("N"));

    private readonly List<string> _registro = new();

    public void Dispose()
    {
        if (Directory.Exists(_directorioCache))
        {
            Directory.Delete(_directorioCache, recursive: true);
        }
    }

    private ClienteSoloFutSal CrearCliente(
        ManejadorFalso manejador, Action<OpcionesSoloFutSal>? ajustar = null)
    {
        var opciones = new OpcionesSoloFutSal { DirectorioCache = _directorioCache };
        ajustar?.Invoke(opciones);
        return new ClienteSoloFutSal(new HttpClient(manejador), opciones)
        {
            Registro = _registro.Add,
        };
    }

    [Fact]
    public async Task ObtenerHtml_403NoSeReintentaYQuedaEnElRegistro()
    {
        var manejador = new ManejadorFalso(
            (_, _) => Task.FromResult(Respuesta(
                HttpStatusCode.Forbidden, "<html><title>403 Forbidden</title></html>")));
        var cliente = CrearCliente(manejador);

        var error = await Assert.ThrowsAsync<HttpRequestException>(
            () => cliente.ObtenerHtmlAsync(Url));

        Assert.Equal(HttpStatusCode.Forbidden, error.StatusCode);
        Assert.Equal(1, manejador.Peticiones);
        Assert.Contains(_registro, linea => linea.Contains("HTTP 403"));
        Assert.Contains(_registro, linea => linea.Contains("403 Forbidden"));
    }

    [Fact]
    public async Task ObtenerHtml_500SeReintentaYLaSegundaVale()
    {
        var manejador = new ManejadorFalso(
            (_, _) => Task.FromResult(Respuesta(
                HttpStatusCode.InternalServerError, "error")),
            (_, _) => Task.FromResult(Respuesta(
                HttpStatusCode.OK, "<html>calendario</html>")));
        var cliente = CrearCliente(manejador);

        var descarga = await cliente.ObtenerHtmlAsync(Url);

        Assert.Contains("calendario", descarga.Html);
        Assert.False(descarga.DesdeCache);
        Assert.Equal(2, manejador.Peticiones);
        Assert.Contains(_registro, linea => linea.Contains("HTTP 500"));
        Assert.Contains(_registro, linea => linea.Contains("HTTP 200"));
    }

    [Fact]
    public async Task ObtenerHtml_TimeoutSeCortaYQuedaEnElRegistro()
    {
        var manejador = new ManejadorFalso(async (_, token) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), token);
            return Respuesta(HttpStatusCode.OK, "<html>tarde</html>");
        });
        var cliente = CrearCliente(manejador, opciones =>
        {
            opciones.SegundosTimeoutPeticion = 1;
            opciones.IntentosMaximosPeticion = 1;
        });

        var error = await Assert.ThrowsAsync<HttpRequestException>(
            () => cliente.ObtenerHtmlAsync(Url));

        Assert.Contains("no respondió en 1 s", error.Message);
        Assert.Contains(_registro, linea => linea.Contains("Timeout"));
    }

    [Fact]
    public async Task ObtenerHtml_SiLaRedFallaDevuelveLaCopiaCaducada()
    {
        var manejador = new ManejadorFalso(
            (_, _) => Task.FromResult(Respuesta(
                HttpStatusCode.OK, "<html>copia buena</html>")),
            (_, _) => Task.FromResult(Respuesta(
                HttpStatusCode.Forbidden, "bloqueado")));
        var cliente = CrearCliente(manejador);

        var primera = await cliente.ObtenerHtmlAsync(Url);
        var segunda = await cliente.ObtenerHtmlAsync(Url, forzarActualizacion: true);

        Assert.False(primera.EsCopiaCaducada);
        Assert.True(segunda.DesdeCache);
        Assert.True(segunda.EsCopiaCaducada);
        Assert.Contains("copia buena", segunda.Html);
        Assert.Contains(_registro, linea => linea.Contains("copia caducada"));
    }

    [Fact]
    public async Task ObtenerHtml_CabecerasPorDefectoSonAscii()
    {
        // La causa raíz del fallo en GitHub Actions: el User-Agent por
        // defecto contenía «caché» y ninguna petición salía.
        Assert.All(
            new OpcionesSoloFutSal().UserAgent,
            c => Assert.True(c <= 127, $"Carácter no ASCII en el User-Agent: «{c}»"));

        var manejador = new ManejadorFalso(
            (_, _) => Task.FromResult(Respuesta(
                HttpStatusCode.OK, "<html>calendario</html>")));
        var cliente = CrearCliente(manejador);

        await cliente.ObtenerHtmlAsync(Url);

        var userAgent = Assert.Single(manejador.UserAgentsRecibidos);
        Assert.All(userAgent, c => Assert.True(c <= 127));
        Assert.Contains("VedrunaFS/1.0", userAgent);
        Assert.Equal("text/html", Assert.Single(manejador.AcceptsRecibidos));
    }

    [Fact]
    public async Task ObtenerHtml_UserAgentConTildesSeSaneaYNoRompeLaPeticion()
    {
        var manejador = new ManejadorFalso(
            (_, _) => Task.FromResult(Respuesta(
                HttpStatusCode.OK, "<html>calendario</html>")));
        var cliente = CrearCliente(manejador, opciones =>
            opciones.UserAgent =
                "VedrunaFS/1.0 (extracción del C.D. Vedruna F.S.; " +
                "caché y clasificación)");

        var descarga = await cliente.ObtenerHtmlAsync(Url);

        Assert.Contains("calendario", descarga.Html);
        var userAgent = Assert.Single(manejador.UserAgentsRecibidos);
        Assert.All(userAgent, c => Assert.True(c <= 127));
        Assert.Contains("extraccion", userAgent);
        Assert.Contains("cache", userAgent);
        Assert.Contains("clasificacion", userAgent);
        Assert.Contains(
            _registro, linea => linea.Contains("no ASCII"));
    }

    private static HttpResponseMessage Respuesta(HttpStatusCode codigo, string cuerpo) =>
        new(codigo)
        {
            Content = new StringContent(cuerpo, Encoding.UTF8, "text/html"),
        };

    /// <summary>Manejador HTTP falso que responde según una cola de guiones.</summary>
    private sealed class ManejadorFalso : HttpMessageHandler
    {
        private readonly Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>>
            _guiones;

        public ManejadorFalso(
            params Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>[] guiones) =>
            _guiones = new Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>>(
                guiones);

        public int Peticiones { get; private set; }

        /// <summary>Valores de User-Agent recibidos, copiados al enviar.</summary>
        public List<string> UserAgentsRecibidos { get; } = new();

        /// <summary>Valores de Accept recibidos, copiados al enviar.</summary>
        public List<string> AcceptsRecibidos { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage peticion, CancellationToken cancellationToken)
        {
            Peticiones++;
            // Se copian las cabeceras aquí porque la petición se libera
            // en cuanto el cliente recibe la respuesta.
            UserAgentsRecibidos.Add(ValorCabecera(peticion, "User-Agent"));
            AcceptsRecibidos.Add(ValorCabecera(peticion, "Accept"));
            return _guiones.Dequeue()(peticion, cancellationToken);
        }

        private static string ValorCabecera(HttpRequestMessage peticion, string nombre) =>
            peticion.Headers.TryGetValues(nombre, out var valores)
                ? string.Join(", ", valores)
                : string.Empty;
    }
}
