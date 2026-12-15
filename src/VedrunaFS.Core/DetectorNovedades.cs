using System.Text.RegularExpressions;

namespace VedrunaFS.Core;

/// <summary>
/// Compara dos extracciones de la competición y produce la lista de
/// novedades: resultados nuevos o corregidos y cambio de posición del
/// equipo objetivo. Es lógica pura, sin red ni disco, para poder
/// probarla fácil.
/// </summary>
public static class DetectorNovedades
{
    /// <summary>
    /// Compara la extracción anterior con la actual.
    /// </summary>
    /// <param name="anterior">Extracción anterior, o <c>null</c> si es la primera vez.</param>
    /// <param name="actual">Extracción recién realizada.</param>
    /// <param name="equipoObjetivo">Nombre del equipo que seguimos (para el cambio de posición).</param>
    /// <param name="ahora">Instante de la detección, que se estampa en cada novedad.</param>
    /// <returns>Novedades detectadas, en orden: resultados y posición.</returns>
    public static List<Novedad> Comparar(
        DatosCompeticion? anterior,
        DatosCompeticion actual,
        string equipoObjetivo,
        DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(actual);

        var novedades = new List<Novedad>();

        if (anterior is null)
        {
            novedades.Add(new Novedad
            {
                Tipo = "PrimeraExtraccion",
                Titulo = "Primera extracción de datos",
                Detalle = $"Se han cargado por primera vez los datos de la competición " +
                          $"(jornada {actual.JornadaActual}, {actual.Partidos.Count(p => p.Jugado)} partidos jugados).",
                DetectadaEl = ahora,
            });
            return novedades;
        }

        DetectarResultados(anterior, actual, ahora, novedades);
        DetectarCambioPosicion(anterior, actual, equipoObjetivo, ahora, novedades);
        return novedades;
    }

    /// <summary>
    /// Limpia un histórico de novedades ya guardado de las entradas que
    /// contradicen los datos actuales, sin tocar las legítimas.
    /// </summary>
    /// <remarks>
    /// <para>
    /// La regeneración errónea que etiquetó todos los partidos como
    /// «Jornada 8» dejó el histórico lleno de «Resultado jornada 8»
    /// detectados de golpe: sanear las jornadas de la copia guardada
    /// no basta, porque el texto de la novedad ya quedó escrito así y
    /// la portada lo sigue enseñando.
    /// </para>
    /// <para>
    /// Se descartan dos cosas, y solo dos: una novedad de resultado
    /// cuyo partido (mismos equipos, en ese orden) consta en los datos
    /// actuales en otra jornada distinta de la del título, y un lote
    /// imposible de una misma detección —más resultados de una misma
    /// jornada, detectados en el mismo instante, que partidos tiene
    /// esa jornada—, que arrastra también a las entradas del lote que
    /// por casualidad llevaban la jornada correcta. Todo lo demás se
    /// conserva tal cual: novedades de posición, la primera
    /// extracción, resultados que encajan con su jornada y entradas
    /// que no se pueden contrastar (partido ausente o ambiguo en los
    /// datos actuales), para no borrar histórico legítimo por una
    /// extracción parcial.
    /// </para>
    /// </remarks>
    /// <param name="historico">Novedades guardadas, en cualquier orden.</param>
    /// <param name="datosActuales">
    /// Datos ya saneados contra los que contrastar (la extracción nueva
    /// o la copia anterior con las jornadas corregidas).
    /// </param>
    /// <returns>El histórico sin las entradas contradictorias, en su orden original.</returns>
    public static List<Novedad> SanearHistorico(
        IEnumerable<Novedad> historico, DatosCompeticion datosActuales)
    {
        ArgumentNullException.ThrowIfNull(historico);
        ArgumentNullException.ThrowIfNull(datosActuales);

        var novedades = historico.ToList();
        var partidos = datosActuales.Partidos
            .Concat(datosActuales.CalendarioEquipo)
            .GroupBy(ClavePartido)
            .Select(grupo => grupo.First())
            .ToList();
        if (partidos.Count == 0)
        {
            // Sin datos contra los que contrastar no se borra nada.
            return novedades;
        }

        var partidosPorJornada = partidos
            .GroupBy(partido => partido.Jornada)
            .ToDictionary(grupo => grupo.Key, grupo => grupo.Count());

        // Lotes imposibles: una detección no puede traer más
        // resultados de una jornada que partidos tiene esa jornada.
        var lotesImposibles = novedades
            .Select(novedad => (Novedad: novedad, Jornada: JornadaDelTitulo(novedad)))
            .Where(x => x.Jornada is not null)
            .GroupBy(x => (x.Novedad.DetectadaEl, Jornada: x.Jornada!.Value))
            .Where(grupo => partidosPorJornada.TryGetValue(grupo.Key.Jornada, out var caben)
                            && grupo.Count() > caben)
            .SelectMany(grupo => grupo.Select(x => x.Novedad))
            .ToHashSet();

        return novedades
            .Where(novedad => !lotesImposibles.Contains(novedad)
                              && !ContradiceDatos(novedad, partidos))
            .ToList();
    }

    /// <summary>
    /// Jornada que anuncia el título de una novedad de resultado
    /// («Resultado jornada 8», «Resultado corregido jornada 8»), o
    /// <c>null</c> si la novedad no es de resultado.
    /// </summary>
    private static int? JornadaDelTitulo(Novedad novedad)
    {
        if (novedad.Tipo is not ("ResultadoNuevo" or "ResultadoModificado"))
        {
            return null;
        }

        var m = Regex.Match(
            novedad.Titulo ?? string.Empty,
            @"^Resultado(?:\s+corregido)?\s+jornada\s+(\d{1,2})$",
            RegexOptions.IgnoreCase);
        return m.Success ? int.Parse(m.Groups[1].Value) : null;
    }

    /// <summary>
    /// Indica si una novedad de resultado contradice los datos: el
    /// partido de su detalle (mismos equipos en ese orden, marcador
    /// incluido si se puede) consta en otra jornada. Si el partido no
    /// consta o hay varios candidatos, no contradice nada.
    /// </summary>
    private static bool ContradiceDatos(Novedad novedad, List<Partido> partidos)
    {
        if (JornadaDelTitulo(novedad) is not { } jornadaTitulo)
        {
            return false;
        }

        var m = Regex.Match(
            novedad.Detalle ?? string.Empty,
            @"^(?<local>.+?)\s+(?<gl>\d{1,2})-(?<gv>\d{1,2})\s+(?<visitante>.+?)" +
            @"(?:\s+\(antes\s+\d{1,2}-\d{1,2}\))?$");
        if (!m.Success)
        {
            return false;
        }

        var local = NormalizadorNombres.Normalizar(m.Groups["local"].Value);
        var visitante = NormalizadorNombres.Normalizar(m.Groups["visitante"].Value);
        var golesLocal = int.Parse(m.Groups["gl"].Value);
        var golesVisitante = int.Parse(m.Groups["gv"].Value);

        var mismosEquipos = partidos
            .Where(partido =>
                NormalizadorNombres.Normalizar(partido.Local) == local
                && NormalizadorNombres.Normalizar(partido.Visitante) == visitante)
            .ToList();
        // Con el marcador exacto el emparejamiento es seguro; sin él
        // (marcador corregido después) solo si el cruce es único.
        var candidatos = mismosEquipos
            .Where(partido => partido.GolesLocal == golesLocal
                              && partido.GolesVisitante == golesVisitante)
            .ToList();
        if (candidatos.Count == 0 && mismosEquipos.Count == 1)
        {
            candidatos = mismosEquipos;
        }

        return candidatos.Count > 0
               && candidatos.All(partido => partido.Jornada != jornadaTitulo);
    }

    /// <summary>Clave estable de un partido: jornada y equipos con nombres normalizados.</summary>
    private static string ClavePartido(Partido partido) =>
        $"j{partido.Jornada}:{NormalizadorNombres.Normalizar(partido.Local)}|{NormalizadorNombres.Normalizar(partido.Visitante)}";

    private static void DetectarResultados(
        DatosCompeticion anterior, DatosCompeticion actual, DateTimeOffset ahora, List<Novedad> novedades)
    {
        var anteriores = new Dictionary<string, Partido>();
        foreach (var partido in anterior.Partidos)
        {
            anteriores[ClavePartido(partido)] = partido;
        }

        foreach (var partido in actual.Partidos.Where(p => p.Jugado).OrderBy(p => p.Jornada))
        {
            var marcador = $"{partido.Local} {partido.GolesLocal}-{partido.GolesVisitante} {partido.Visitante}";
            if (!anteriores.TryGetValue(ClavePartido(partido), out var previo) || !previo.Jugado)
            {
                novedades.Add(new Novedad
                {
                    Tipo = "ResultadoNuevo",
                    Titulo = $"Resultado jornada {partido.Jornada}",
                    Detalle = marcador,
                    DetectadaEl = ahora,
                });
            }
            else if (previo.GolesLocal != partido.GolesLocal || previo.GolesVisitante != partido.GolesVisitante)
            {
                novedades.Add(new Novedad
                {
                    Tipo = "ResultadoModificado",
                    Titulo = $"Resultado corregido jornada {partido.Jornada}",
                    Detalle = $"{marcador} (antes {previo.GolesLocal}-{previo.GolesVisitante})",
                    DetectadaEl = ahora,
                });
            }
        }
    }

    private static void DetectarCambioPosicion(
        DatosCompeticion anterior, DatosCompeticion actual, string equipoObjetivo,
        DateTimeOffset ahora, List<Novedad> novedades)
    {
        var filaAnterior = anterior.Clasificacion
            .FirstOrDefault(f => NormalizadorNombres.Coinciden(f.Equipo, equipoObjetivo));
        var filaActual = actual.Clasificacion
            .FirstOrDefault(f => NormalizadorNombres.Coinciden(f.Equipo, equipoObjetivo));

        if (filaAnterior is null || filaActual is null || filaAnterior.Posicion == filaActual.Posicion)
        {
            return;
        }

        var direccion = filaActual.Posicion < filaAnterior.Posicion ? "sube" : "baja";
        novedades.Add(new Novedad
        {
            Tipo = "CambioPosicion",
            Titulo = $"{equipoObjetivo} {direccion} al puesto {filaActual.Posicion}",
            Detalle = $"Pasa del puesto {filaAnterior.Posicion} al {filaActual.Posicion} " +
                      $"con {filaActual.Puntos} puntos.",
            DetectadaEl = ahora,
        });
    }
}
