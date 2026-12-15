namespace VedrunaFS.Core;

/// <summary>
/// Conjunto completo de datos de la competición en un momento dado:
/// resultados, clasificación, goleadores, sanciones, ficha del equipo
/// objetivo, sus actas y las novedades detectadas respecto a la
/// extracción anterior.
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

    /// <summary>Tabla de goleadores de la jornada actual.</summary>
    public List<Goleador> Goleadores { get; set; } = new();

    /// <summary>Sanciones publicadas por el comité, si se han podido extraer.</summary>
    public List<Sancion> Sanciones { get; set; } = new();

    /// <summary>Ficha del equipo objetivo (pabellón, técnico, plantilla…), si se ha podido extraer.</summary>
    public EquipoDetalle? Equipo { get; set; }

    /// <summary>Calendario completo del equipo objetivo.</summary>
    public List<Partido> CalendarioEquipo { get; set; } = new();

    /// <summary>Actas de los partidos ya jugados por el equipo objetivo.</summary>
    public List<ActaPartido> ActasVedruna { get; set; } = new();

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

    /// <summary>Código del acta en la federación, si la página lo enlaza.</summary>
    public int? CodActa { get; set; }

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

    /// <summary>Árbitro designado, si consta.</summary>
    public string? Arbitro { get; set; }

    /// <summary>URL del acta del partido, si consta.</summary>
    public string? UrlActa { get; set; }

    /// <summary>URL de la página de la que se extrajo el partido.</summary>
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

    /// <summary>Puntos restados por sanción, si los hay.</summary>
    public int PuntosSancion { get; set; }

    /// <summary>Racha reciente tal como la publica la federación (p. ej. «GGEPG»), si consta.</summary>
    public string? Racha { get; set; }
}

/// <summary>Un jugador en la tabla de goleadores.</summary>
public class Goleador
{
    /// <summary>Posición en la tabla de goleadores, si la página la numera.</summary>
    public int? Posicion { get; set; }

    /// <summary>Nombre del jugador.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Equipo del jugador.</summary>
    public string Equipo { get; set; } = string.Empty;

    /// <summary>Goles marcados en la competición.</summary>
    public int Goles { get; set; }
}

/// <summary>Una sanción acordada por el comité de competición.</summary>
public class Sancion
{
    /// <summary>Fecha del comité tal como se publica (texto), si consta.</summary>
    public string? FechaComite { get; set; }

    /// <summary>Jugador (o persona) sancionado.</summary>
    public string Jugador { get; set; } = string.Empty;

    /// <summary>Equipo al que pertenece el sancionado.</summary>
    public string Equipo { get; set; } = string.Empty;

    /// <summary>Artículo del reglamento aplicado, si consta.</summary>
    public string? Articulo { get; set; }

    /// <summary>Descripción de la sanción (partidos de suspensión, multa…).</summary>
    public string Descripcion { get; set; } = string.Empty;

    /// <summary>Jornada a la que se refiere la sanción, si consta.</summary>
    public int? Jornada { get; set; }
}

/// <summary>Un jugador de la plantilla de un equipo.</summary>
public class Jugador
{
    /// <summary>Nombre del jugador.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Dorsal, si consta.</summary>
    public int? Dorsal { get; set; }

    /// <summary>Posición o demarcación (portero, cierre, ala, pívot…), si consta.</summary>
    public string? Posicion { get; set; }
}

/// <summary>Ficha de un equipo: pabellón, equipación, cuerpo técnico y plantilla.</summary>
public class EquipoDetalle
{
    /// <summary>Nombre del equipo.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Pabellón donde juega como local, si consta.</summary>
    public string? Pabellon { get; set; }

    /// <summary>Descripción de la equipación (colores), si consta.</summary>
    public string? Equipacion { get; set; }

    /// <summary>Entrenador o técnico, si consta.</summary>
    public string? Tecnico { get; set; }

    /// <summary>Delegados del equipo.</summary>
    public List<string> Delegados { get; set; } = new();

    /// <summary>Plantilla de jugadores.</summary>
    public List<Jugador> Plantilla { get; set; } = new();

    /// <summary>URL de la ficha de la que se extrajeron los datos.</summary>
    public string? UrlFuente { get; set; }
}

/// <summary>Un gol recogido en el acta de un partido.</summary>
public class GolActa
{
    /// <summary>Minuto del gol tal como consta en el acta, si consta.</summary>
    public string? Minuto { get; set; }

    /// <summary>Jugador que marcó el gol.</summary>
    public string Jugador { get; set; } = string.Empty;

    /// <summary>Equipo del goleador, si consta.</summary>
    public string? Equipo { get; set; }

    /// <summary>Tipo de gol (penalti, propia puerta…), si consta.</summary>
    public string? Tipo { get; set; }
}

/// <summary>Una tarjeta recogida en el acta de un partido.</summary>
public class TarjetaActa
{
    /// <summary>Jugador amonestado o expulsado.</summary>
    public string Jugador { get; set; } = string.Empty;

    /// <summary>Equipo del jugador, si consta.</summary>
    public string? Equipo { get; set; }

    /// <summary>Tipo de tarjeta: «Amarilla» o «Roja».</summary>
    public string Tipo { get; set; } = string.Empty;
}

/// <summary>Acta de un partido: marcador, goles, tarjetas y alineaciones.</summary>
public class ActaPartido
{
    /// <summary>Código del acta en la federación, si consta.</summary>
    public int? CodActa { get; set; }

    /// <summary>Equipo local, si consta en el acta.</summary>
    public string? Local { get; set; }

    /// <summary>Equipo visitante, si consta en el acta.</summary>
    public string? Visitante { get; set; }

    /// <summary>Goles del equipo local, si constan.</summary>
    public int? GolesLocal { get; set; }

    /// <summary>Goles del equipo visitante, si constan.</summary>
    public int? GolesVisitante { get; set; }

    /// <summary>Goles del partido en el orden del acta.</summary>
    public List<GolActa> Goles { get; set; } = new();

    /// <summary>Tarjetas mostradas en el partido.</summary>
    public List<TarjetaActa> Tarjetas { get; set; } = new();

    /// <summary>Jugadores alineados por el equipo local.</summary>
    public List<string> AlineacionLocal { get; set; } = new();

    /// <summary>Jugadores alineados por el equipo visitante.</summary>
    public List<string> AlineacionVisitante { get; set; } = new();

    /// <summary>URL del acta de la que se extrajeron los datos.</summary>
    public string? UrlFuente { get; set; }
}

/// <summary>
/// Una novedad detectada al comparar dos extracciones (resultado nuevo,
/// cambio de posición, sanción nueva…), lista para mostrar al usuario.
/// </summary>
public class Novedad
{
    /// <summary>Tipo de novedad: PrimeraExtraccion, ResultadoNuevo, ResultadoModificado, CambioPosicion, GoleadorNuevo, GoleadorAumenta o SancionNueva.</summary>
    public string Tipo { get; set; } = string.Empty;

    /// <summary>Título corto de la novedad.</summary>
    public string Titulo { get; set; } = string.Empty;

    /// <summary>Detalle de la novedad en una frase.</summary>
    public string Detalle { get; set; } = string.Empty;

    /// <summary>Instante en que se detectó la novedad.</summary>
    public DateTimeOffset DetectadaEl { get; set; }
}
