namespace VedrunaFS.Extractor;

/// <summary>
/// Configuración del extractor de la Federación de Fútbol de la Región de
/// Murcia (ffrm.es): códigos de temporada/competición/grupo/equipo, ritmo
/// de peticiones, caché en disco y campos del formulario de sanciones.
/// Es un POCO pensado para enlazarse desde configuración (appsettings).
/// </summary>
/// <remarks>
/// Las URL y los códigos son los verificados el 15-12-2026 para la
/// Preferente Autonómica F.S. 2026-27 y el C.D. Vedruna F.S. Los códigos
/// cambian cada temporada: si la federación cambia rutas o códigos, basta
/// ajustar la configuración y los métodos <c>Url*</c> de esta clase.
/// </remarks>
public class OpcionesFfrm
{
    /// <summary>URL base de la federación, sin barra final.</summary>
    public string UrlBase { get; set; } = "https://www.ffrm.es";

    /// <summary>Código de temporada en la plataforma de la federación.</summary>
    public int CodTemporada { get; set; } = 22;

    /// <summary>Código de la competición.</summary>
    public int CodCompeticion { get; set; } = 24032662;

    /// <summary>Código del grupo dentro de la competición.</summary>
    public int CodGrupo { get; set; } = 24032663;

    /// <summary>Código del equipo objetivo dentro de la competición.</summary>
    public int CodigoEquipo { get; set; } = 24091938;

    /// <summary>Nombre del equipo objetivo tal como aparece en las páginas.</summary>
    public string NombreEquipoObjetivo { get; set; } = "C.D. Vedruna F.S.";

    /// <summary>
    /// Jornada desde la que se empieza a buscar la jornada actual: se avanza
    /// mientras la siguiente tenga resultados y se retrocede si esta no
    /// tiene ninguno. Conviene actualizarla de vez en cuando para no
    /// recorrer siempre desde el principio.
    /// </summary>
    public int JornadaInicial { get; set; } = 13;

    /// <summary>Número total de jornadas de la liga.</summary>
    public int TotalJornadas { get; set; } = 30;

    /// <summary>Segundos mínimos entre dos peticiones reales a la federación (uso educado).</summary>
    public int SegundosEntrePeticiones { get; set; } = 3;

    /// <summary>Horas que se considera fresca una página guardada en la caché HTML.</summary>
    public int HorasCacheHtml { get; set; } = 6;

    /// <summary>Directorio de la caché HTML y del JSON de datos (relativo o absoluto).</summary>
    public string DirectorioCache { get; set; } = "datos-cache";

    /// <summary>Si es <c>true</c>, se descargan y parsean las actas de los partidos jugados del equipo objetivo.</summary>
    public bool ExtraerActasEquipoObjetivo { get; set; } = true;

    /// <summary>
    /// User-Agent identificable de uso privado que se envía en cada petición,
    /// para que la federación sepa quién consulta y con qué fin.
    /// </summary>
    public string UserAgent { get; set; } =
        "VedrunaFS/1.0 (uso privado y familiar; seguimiento del C.D. Vedruna F.S.; peticiones espaciadas y con caché)";

    /// <summary>
    /// Campos del formulario POST de consulta de sanciones, tal como los
    /// espera la federación. En los valores se pueden usar los marcadores
    /// {temporada}, {competicion}, {grupo}, {jornada} y {equipo}, que se
    /// sustituyen por los códigos configurados. Si está vacío, las
    /// sanciones NO se consultan (no se inventan campos) y la extracción
    /// deja un aviso explicándolo.
    /// </summary>
    public Dictionary<string, string> CamposFormularioSanciones { get; set; } = new();

    /// <summary>URL base sin barra final, para componer rutas.</summary>
    private string Base => UrlBase.TrimEnd('/');

    /// <summary>URL de los partidos y resultados de una jornada.</summary>
    /// <param name="jornada">Número de jornada.</param>
    public string UrlJornada(int jornada) =>
        $"{Base}/pnfg/NPcd/NFG_CmpJornada?cod_primaria=1000120&CodCompeticion={CodCompeticion}&CodGrupo={CodGrupo}&CodTemporada={CodTemporada}&cod_agrupacion=&CodJornada={jornada}&Sch_Codigo_Delegacion=&Sch_Tipo_Juego=";

    /// <summary>URL de la clasificación tras una jornada.</summary>
    /// <param name="jornada">Número de jornada.</param>
    public string UrlClasificacion(int jornada) =>
        $"{Base}/pnfg/NPcd/NFG_VisClasificacion?cod_primaria=1000120&codjornada={jornada}&codcompeticion={CodCompeticion}&codgrupo={CodGrupo}&codjornada={jornada}";

    /// <summary>URL de la tabla de goleadores tras una jornada.</summary>
    /// <param name="jornada">Número de jornada.</param>
    public string UrlGoleadores(int jornada) =>
        $"{Base}/pnfg/NPcd/NFG_CMP_Goleadores?cod_primaria=1000120&CodJornada={jornada}&codcompeticion={CodCompeticion}&codtemporada={CodTemporada}&codgrupo={CodGrupo}";

    /// <summary>URL del acta de un partido por su código de acta.</summary>
    /// <param name="codActa">Código del acta en la federación.</param>
    public string UrlActa(int codActa) =>
        $"{Base}/pnfg/NPcd/NFG_CmpPartido?cod_primaria=1000120&CodActa={codActa}&cod_acta={codActa}";

    /// <summary>URL de la ficha del equipo objetivo (pabellón, técnico, plantilla…).</summary>
    public string UrlEquipo() =>
        $"{Base}/pnfg/NPcd/NFG_VisEquipos?cod_primaria=3001860&Codigo_Equipo={CodigoEquipo}";

    /// <summary>URL del calendario completo del equipo objetivo en su grupo.</summary>
    public string UrlCalendarioEquipo() =>
        $"{Base}/pnfg/NPcd/NFG_VisCompeticiones_Grupo?&cod_primaria=1000123&codequipo={CodigoEquipo}&codgrupo={CodGrupo}";

    /// <summary>URL de la página con el formulario de consulta de sanciones.</summary>
    public string UrlFormularioSanciones() =>
        $"{Base}/pnfg/NPcd/NFG_ConsultaSanciones?cod_primaria=1000152";

    /// <summary>URL a la que se envía (POST) el formulario de consulta de sanciones.</summary>
    public string UrlConsultaSanciones() =>
        $"{Base}/pnfg/NPcd/NFG_ConsultaSanciones";
}
