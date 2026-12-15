namespace VedrunaFS.Extractor;

/// <summary>
/// Configuración del extractor de SoloFutSal (salacanario.es), única
/// fuente de la web: resultados, calendario, clasificación y ficha del
/// club. Es un POCO pensado para enlazarse desde configuración
/// (appsettings o variables de entorno).
/// </summary>
/// <remarks>
/// SoloFutSal permite en sus condiciones que clubes y jugadores usen su
/// contenido en su página web citando siempre la fuente —la web cita
/// «Datos de SoloFutSal (salacanario.es)» en cada sección—, y su
/// <c>robots.txt</c> permite el rastreo general con
/// <c>Crawl-delay: 5</c>. Por eso el cliente se identifica con un
/// User-Agent propio (nunca como uno de los rastreadores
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
    /// Nombre del equipo objetivo tal como aparece en SoloFutSal. Es el
    /// equipo que centran la portada, el calendario y las novedades de
    /// cambio de posición.
    /// </summary>
    public string NombreEquipoObjetivo { get; set; } = "C.D. Vedruna F.S.";

    /// <summary>
    /// Segundos mínimos entre dos peticiones reales a SoloFutSal. El valor
    /// por defecto es el <c>Crawl-delay: 5</c> de su <c>robots.txt</c> y el
    /// cliente nunca baja de cinco segundos aunque se configure menos.
    /// </summary>
    public int SegundosEntrePeticiones { get; set; } = 5;

    /// <summary>Horas que se considera fresca una página guardada en la caché HTML.</summary>
    public int HorasCacheHtml { get; set; } = 6;

    /// <summary>
    /// Segundos máximos de cada intento de petición (conexión, cabeceras y
    /// lectura completa del HTML). Límite duro: si SoloFutSal no responde
    /// en ese tiempo —p. ej. si descarta en silencio las IP de un centro de
    /// datos—, el intento se cancela y se registra, en vez de esperar al
    /// timeout genérico del <see cref="HttpClient"/>. El cliente lo acota
    /// entre 1 y 120 segundos.
    /// </summary>
    public int SegundosTimeoutPeticion { get; set; } = 30;

    /// <summary>
    /// Intentos totales por página (el primero más los reintentos ante
    /// 408/429/5xx, errores de red o timeout). El cliente lo acota entre
    /// 1 y 5; con el valor por defecto son 2 reintentos como máximo.
    /// </summary>
    public int IntentosMaximosPeticion { get; set; } = 3;

    /// <summary>
    /// Directorio de la caché HTML de SoloFutSal y del JSON de datos
    /// (relativo o absoluto). Al publicar debe ser un directorio
    /// persistente y escribible por la aplicación.
    /// </summary>
    public string DirectorioCache { get; set; } = "datos-cache";

    /// <summary>
    /// User-Agent identificable que se envía en cada petición. Debe
    /// seguir siendo propio: SoloFutSal bloquea por nombre a varios
    /// rastreadores de IA y no hay que disfrazarse de ninguno. Solo puede
    /// contener caracteres ASCII: las cabeceras HTTP no admiten tildes y
    /// un solo carácter no ASCII (p. ej. la «é» de «caché») hace que
    /// <see cref="HttpClient"/> rechace la petición antes de enviarla
    /// («Request headers must contain only ASCII characters»), que fue lo
    /// que dejó la extracción vacía en GitHub Actions. El cliente sanea
    /// igualmente cualquier valor configurado, por si acaso.
    /// </summary>
    public string UserAgent { get; set; } =
        "VedrunaFS/1.0 (web de seguimiento del C.D. Vedruna F.S.; " +
        "fuente SoloFutSal citada; peticiones espaciadas 5s y con cache)";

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
