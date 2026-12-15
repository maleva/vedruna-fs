namespace VedrunaFS.Core;

/// <summary>
/// Conjunto completo de datos de la competición en un momento dado:
/// resultados y calendario, clasificación, calendario del equipo objetivo
/// y las novedades detectadas respecto a la extracción anterior.
/// La única fuente es SoloFutSal (salacanario.es), citada en la web.
/// </summary>
public class DatosCompeticion
{
    /// <summary>Instante (UTC) en que se realizó la extracción, o <c>null</c> si aún no se ha extraído nada.</summary>
    public DateTimeOffset? ActualizadoEl { get; set; }

    /// <summary>Última jornada con resultados (jornada en curso o recién terminada).</summary>
    public int JornadaActual { get; set; }

    /// <summary>Todos los partidos de todas las jornadas extraídas, ordenados por jornada.</summary>
    public List<Partido> Partidos { get; set; } = new();

    /// <summary>Clasificación de la jornada actual.</summary>
    public List<ClasificacionEquipo> Clasificacion { get; set; } = new();

    /// <summary>Calendario completo del equipo objetivo.</summary>
    public List<Partido> CalendarioEquipo { get; set; } = new();

    /// <summary>Novedades detectadas frente a la extracción anterior.</summary>
    public List<Novedad> Novedades { get; set; } = new();

    /// <summary>Avisos de problemas parciales durante la extracción (una parte falló, el resto sigue válido).</summary>
    public List<string> AvisosExtraccion { get; set; } = new();
}

/// <summary>Un partido de una jornada, jugado o por jugar.</summary>
public class Partido
{
    /// <summary>Número de jornada a la que pertenece el partido.</summary>
    public int Jornada { get; set; }

    /// <summary>Nombre del equipo local.</summary>
    public string Local { get; set; } = string.Empty;

    /// <summary>Nombre del equipo visitante.</summary>
    public string Visitante { get; set; } = string.Empty;

    /// <summary>Goles del equipo local, o <c>null</c> si aún no se ha jugado.</summary>
    public int? GolesLocal { get; set; }

    /// <summary>Goles del equipo visitante, o <c>null</c> si aún no se ha jugado.</summary>
    public int? GolesVisitante { get; set; }

    /// <summary>Fecha y hora del partido, si constan.</summary>
    public DateTime? FechaHora { get; set; }

    /// <summary>Pabellón o instalación donde se juega, si consta.</summary>
    public string? Pabellon { get; set; }

    /// <summary>URL de la página de SoloFutSal de la que se extrajo el partido.</summary>
    public string? UrlFuente { get; set; }

    /// <summary><c>true</c> si el partido ya se ha jugado (ambos marcadores son conocidos).</summary>
    public bool Jugado => GolesLocal.HasValue && GolesVisitante.HasValue;
}

/// <summary>Una fila de la clasificación: posición y números de un equipo.</summary>
public class ClasificacionEquipo
{
    /// <summary>Posición en la tabla (1 = líder).</summary>
    public int Posicion { get; set; }

    /// <summary>Nombre del equipo.</summary>
    public string Equipo { get; set; } = string.Empty;

    /// <summary>Puntos totales.</summary>
    public int Puntos { get; set; }

    /// <summary>Partidos jugados.</summary>
    public int Jugados { get; set; }

    /// <summary>Partidos ganados.</summary>
    public int Ganados { get; set; }

    /// <summary>Partidos empatados.</summary>
    public int Empatados { get; set; }

    /// <summary>Partidos perdidos.</summary>
    public int Perdidos { get; set; }

    /// <summary>Goles a favor, si la tabla los publica o se han podido completar desde los resultados.</summary>
    public int? GolesFavor { get; set; }

    /// <summary>Goles en contra, si la tabla los publica o se han podido completar desde los resultados.</summary>
    public int? GolesContra { get; set; }

    /// <summary>Racha reciente en formato G/E/P (p. ej. «GGEPG»), si consta.</summary>
    public string? Racha { get; set; }
}

/// <summary>
/// Una novedad detectada al comparar dos extracciones (resultado nuevo o
/// corregido, cambio de posición…), lista para mostrar al usuario.
/// </summary>
public class Novedad
{
    /// <summary>Tipo de novedad: PrimeraExtraccion, ResultadoNuevo, ResultadoModificado o CambioPosicion.</summary>
    public string Tipo { get; set; } = string.Empty;

    /// <summary>Título corto de la novedad.</summary>
    public string Titulo { get; set; } = string.Empty;

    /// <summary>Detalle de la novedad en una frase.</summary>
    public string Detalle { get; set; } = string.Empty;

    /// <summary>Instante en que se detectó la novedad.</summary>
    public DateTimeOffset DetectadaEl { get; set; }
}
