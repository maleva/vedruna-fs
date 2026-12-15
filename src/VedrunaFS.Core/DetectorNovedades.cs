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
