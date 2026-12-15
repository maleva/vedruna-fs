namespace VedrunaFS.Extractor;

/// <summary>
/// Configuración del extractor de SoloFutSal (salacanario.es), fuente de
/// resultados, calendario y clasificación en el reparto mixto de fuentes.
/// Es un POCO pensado para enlazarse desde configuración (appsettings).
/// </summary>
/// <remarks>
/// SoloFutSal permite en sus condiciones que clubes y jugadores usen su
/// contenido en su página web citando siempre la fuente, y su
/// <c>robots.txt</c> permite el rastreo general con
/// <c>Crawl-delay: 5</c>. Por eso el cliente se identifica con un
/// User-Agent propio de uso privado (nunca como uno de los rastreadores
/// de IA que SoloFutSal bloquea por nombre), respeta como mínimo cinco
/// segundos entre peticiones reales y cachea el HTML en disco.
///
/// Las URL y el identificador del club son los verificados el 15-12-2026
/// para la 1ª Preferente Autonómica de Murcia y el C.D. Vedruna F.S.
/// Pueden cambiar en otra temporada o si SoloFutSal reorganiza sus rutas.
/// </remarks>
public class OpcionesSoloFutSal
{
    /// <summary>
    /// URL de la competición en SoloFutSal, sin barra final. De ella cuelgan
    /// la clasificación (<c>/clasificacion</c>), el calendario
    /// (<c>/calendario</c>) y las fichas de club (<c>/clubs/…</c>).
    /// </summary>
    public string UrlBaseCompeticion { get; set; } =
        "https://salacanario.es/murcia-primera-preferente-autonomica";

    /// <summary>Identificador numérico del club objetivo en SoloFutSal.</summary>
    public int IdClub { get; set; } = 4673;

    /// <summary>Parte legible de la URL del club, tras el identificador.</summary>
    public string SlugClub { get; set; } = "cd-vedruna-fs";

    /// <summary>
    /// Segundos mínimos entre dos peticiones reales a SoloFutSal. El valor
    /// por defecto es el <c>Crawl-delay: 5</c> de su <c>robots.txt</c> y el
    /// cliente nunca baja de cinco segundos aunque se configure menos.
    /// </summary>
    public int SegundosEntrePeticiones { get; set; } = 5;

    /// <summary>Horas que se considera fresca una página guardada en la caché HTML.</summary>
    public int HorasCacheHtml { get; set; } = 6;

    /// <summary>Directorio de la caché HTML de SoloFutSal (relativo o absoluto).</summary>
    public string DirectorioCache { get; set; } = "datos-cache";

    /// <summary>
    /// User-Agent identificable de uso privado que se envía en cada
    /// petición. Debe seguir siendo propio: SoloFutSal bloquea por nombre
    /// a varios rastreadores de IA y no hay que disfrazarse de ninguno.
    /// </summary>
    public string UserAgent { get; set; } =
        "VedrunaFS/1.0 (uso privado; seguimiento del C.D. Vedruna F.S.; " +
        "fuente SoloFutSal citada; peticiones espaciadas 5s y con caché)";

    /// <summary>URL de la competición sin barra final, para componer rutas.</summary>
    private string Base => UrlBaseCompeticion.TrimEnd('/');

    /// <summary>URL principal de la competición (jornada actual y clasificación embebida).</summary>
    public string UrlCompeticion() => Base;

    /// <summary>URL de la clasificación completa de la competición.</summary>
    public string UrlClasificacion() => $"{Base}/clasificacion";

    /// <summary>URL del calendario completo, con las 30 jornadas en una página.</summary>
    public string UrlCalendario() => $"{Base}/calendario";

    /// <summary>URL de la ficha del club objetivo, con su calendario.</summary>
    public string UrlClub() => $"{Base}/clubs/{IdClub}-{SlugClub.Trim().Trim('/')}";
}
