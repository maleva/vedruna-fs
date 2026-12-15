namespace VedrunaFS.Core;

/// <summary>
/// Cálculos derivados de la clasificación. La tabla que publica la
/// federación no siempre trae goles a favor/en contra; en ese caso se
/// pueden reconstruir sumando los resultados de los partidos jugados.
/// </summary>
public static class CalculadoraClasificacion
{
    /// <summary>
    /// Rellena <see cref="ClasificacionEquipo.GolesFavor"/> y
    /// <see cref="ClasificacionEquipo.GolesContra"/> de las filas que los
    /// tengan a <c>null</c>, sumando los goles de los partidos jugados.
    /// Los equipos se emparejan por nombre normalizado (sin acentos ni
    /// mayúsculas). Los valores ya presentes no se tocan.
    /// </summary>
    /// <param name="clasificacion">Filas de la clasificación a completar (se modifican en el sitio).</param>
    /// <param name="partidos">Partidos conocidos; solo cuentan los jugados.</param>
    public static void CompletarGoles(IList<ClasificacionEquipo> clasificacion, IEnumerable<Partido> partidos)
    {
        ArgumentNullException.ThrowIfNull(clasificacion);
        ArgumentNullException.ThrowIfNull(partidos);

        var jugados = partidos.Where(p => p.Jugado).ToList();
        if (jugados.Count == 0)
        {
            return;
        }

        foreach (var fila in clasificacion)
        {
            if (fila.GolesFavor.HasValue && fila.GolesContra.HasValue)
            {
                continue;
            }

            var favor = 0;
            var contra = 0;
            var encontrado = false;
            foreach (var partido in jugados)
            {
                if (NormalizadorNombres.Coinciden(fila.Equipo, partido.Local))
                {
                    favor += partido.GolesLocal!.Value;
                    contra += partido.GolesVisitante!.Value;
                    encontrado = true;
                }
                else if (NormalizadorNombres.Coinciden(fila.Equipo, partido.Visitante))
                {
                    favor += partido.GolesVisitante!.Value;
                    contra += partido.GolesLocal!.Value;
                    encontrado = true;
                }
            }

            if (!encontrado)
            {
                continue;
            }

            fila.GolesFavor ??= favor;
            fila.GolesContra ??= contra;
        }
    }
}
