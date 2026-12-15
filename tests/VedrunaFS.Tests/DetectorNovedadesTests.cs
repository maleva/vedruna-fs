using VedrunaFS.Core;
using Xunit;
using static VedrunaFS.Tests.Ayudantes;

namespace VedrunaFS.Tests;

/// <summary>
/// Pruebas del detector de novedades centradas en el equipo objetivo:
/// solo debe avisar de lo que cambia entre dos extracciones.
/// </summary>
public class DetectorNovedadesTests
{
    private static readonly DateTimeOffset Ahora =
        new(2026, 12, 15, 18, 0, 0, TimeSpan.FromHours(1));

    private static DatosCompeticion Datos(
        List<Partido>? partidos = null,
        List<ClasificacionEquipo>? clasificacion = null) => new()
        {
            Partidos = partidos ?? [],
            Clasificacion = clasificacion ?? [],
        };

    private static Partido PartidoVedruna(int? golesLocal, int? golesVisitante) => new()
    {
        Jornada = 13,
        Local = EquipoObjetivo,
        Visitante = "C.D. Ejemplo F.S.",
        GolesLocal = golesLocal,
        GolesVisitante = golesVisitante,
    };

    private static ClasificacionEquipo FilaVedruna(int posicion) => new()
    {
        Posicion = posicion,
        Equipo = EquipoObjetivo,
        Puntos = 31,
        Jugados = 13,
        Ganados = 10,
        Empatados = 1,
        Perdidos = 2,
        GolesFavor = 52,
        GolesContra = 28,
    };

    [Fact]
    public void PrimeraExtraccion_GeneraUnaNovedadResumenYSinInundar()
    {
        var actual = Datos(
            partidos: [PartidoVedruna(4, 2)],
            clasificacion: [FilaVedruna(1)]);

        var novedades = DetectorNovedades.Comparar(null, actual, EquipoObjetivo, Ahora);

        var novedad = Assert.Single(novedades);
        var texto = Volcado(novedad);
        Assert.True(
            texto.Contains("primera", StringComparison.OrdinalIgnoreCase)
            || texto.Contains("Vedruna", StringComparison.OrdinalIgnoreCase),
            $"La novedad inicial debería resumir la primera extracción: {texto}");
    }

    [Fact]
    public void ResultadoNuevo_AvisaDelMarcadorDelEquipoObjetivo()
    {
        var anterior = Datos(partidos: [PartidoVedruna(null, null)]);
        var actual = Datos(partidos: [PartidoVedruna(4, 2)]);

        var novedades = DetectorNovedades.Comparar(anterior, actual, EquipoObjetivo, Ahora);

        Assert.NotEmpty(novedades);
        Assert.Contains(novedades, n =>
        {
            var texto = Volcado(n);
            return texto.Contains("Vedruna", StringComparison.OrdinalIgnoreCase)
                && texto.Contains('4')
                && texto.Contains('2');
        });
    }

    [Fact]
    public void CambioDePosicion_AvisaDeLaNuevaPosicion()
    {
        var anterior = Datos(clasificacion: [FilaVedruna(2)]);
        var actual = Datos(clasificacion: [FilaVedruna(1)]);

        var novedades = DetectorNovedades.Comparar(anterior, actual, EquipoObjetivo, Ahora);

        Assert.NotEmpty(novedades);
        Assert.Contains(novedades, n =>
        {
            var texto = Volcado(n);
            return texto.Contains("posici", StringComparison.OrdinalIgnoreCase)
                || texto.Contains("1º", StringComparison.OrdinalIgnoreCase)
                || texto.Contains("primero", StringComparison.OrdinalIgnoreCase)
                || texto.Contains("líder", StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void ResultadoCorregido_AvisaDelNuevoMarcador()
    {
        var anterior = Datos(partidos: [PartidoVedruna(4, 2)]);
        var actual = Datos(partidos: [PartidoVedruna(4, 3)]);

        var novedades = DetectorNovedades.Comparar(anterior, actual, EquipoObjetivo, Ahora);

        Assert.Contains(novedades, n => n.Tipo == "ResultadoModificado");
    }

    [Fact]
    public void SanearHistorico_DescartaLoteJornada8YConservaLegitimas()
    {
        // La regeneración errónea etiquetó todo como «Jornada 8» y
        // dejó ese lote en el histórico guardado, detectado de golpe.
        var datos = Datos(partidos:
        [
            new Partido
            {
                Jornada = 1, Local = EquipoObjetivo,
                Visitante = "Nawter Blanca F.S. B",
                GolesLocal = 12, GolesVisitante = 3,
            },
            new Partido
            {
                Jornada = 8, Local = "C.D. Rival F.S.",
                Visitante = "C.D. Ejemplo F.S.",
                GolesLocal = 1, GolesVisitante = 0,
            },
            new Partido
            {
                Jornada = 8, Local = "C.D. Otro F.S.",
                Visitante = "C.D. Tercero F.S.",
                GolesLocal = 2, GolesVisitante = 2,
            },
            new Partido
            {
                Jornada = 13, Local = "E.D. Abanilla",
                Visitante = EquipoObjetivo,
                GolesLocal = 7, GolesVisitante = 6,
            },
        ]);
        var loteErroneo = new DateTimeOffset(2026, 12, 15, 22, 33, 0, TimeSpan.FromHours(1));
        Novedad Resultado(int jornada, string detalle, DateTimeOffset cuando) => new()
        {
            Tipo = "ResultadoNuevo",
            Titulo = $"Resultado jornada {jornada}",
            Detalle = detalle,
            DetectadaEl = cuando,
        };
        var historico = new List<Novedad>
        {
            // Lote imposible: 3 resultados «jornada 8» en el mismo
            // instante y la jornada 8 solo tiene 2 partidos. Caen los
            // tres, también el que por casualidad era de la jornada 8.
            Resultado(8, $"{EquipoObjetivo} 12-3 Nawter Blanca F.S. B", loteErroneo),
            Resultado(8, "C.D. Rival F.S. 1-0 C.D. Ejemplo F.S.", loteErroneo),
            Resultado(8, $"E.D. Abanilla 7-6 {EquipoObjetivo}", loteErroneo),
            // Legítimas: el mismo resultado de la jornada 8 detectado
            // en su momento, el de la 13 con su jornada y un cambio de
            // posición. Se conservan.
            Resultado(8, "C.D. Rival F.S. 1-0 C.D. Ejemplo F.S.", Ahora),
            Resultado(13, $"E.D. Abanilla 7-6 {EquipoObjetivo}", Ahora),
            new()
            {
                Tipo = "CambioPosicion",
                Titulo = $"{EquipoObjetivo} sube al puesto 1",
                Detalle = "Pasa del puesto 2 al 1 con 34 puntos.",
                DetectadaEl = Ahora,
            },
        };

        var saneado = DetectorNovedades.SanearHistorico(historico, datos);

        Assert.Equal(3, saneado.Count);
        Assert.DoesNotContain(saneado, n => n.DetectadaEl == loteErroneo);
        Assert.Contains(saneado, n => n.Titulo == "Resultado jornada 8");
        Assert.Contains(saneado, n => n.Titulo == "Resultado jornada 13");
        Assert.Contains(saneado, n => n.Tipo == "CambioPosicion");
    }

    [Fact]
    public void SanearHistorico_ContradiccionSueltaSinBorrarLoNoContrastable()
    {
        var datos = Datos(partidos: [PartidoVedruna(7, 6)]);
        var historico = new List<Novedad>
        {
            // El partido consta en la jornada 13, no en la 8: fuera,
            // aunque no forme parte de un lote imposible.
            new()
            {
                Tipo = "ResultadoNuevo",
                Titulo = "Resultado jornada 8",
                Detalle = $"{EquipoObjetivo} 7-6 C.D. Ejemplo F.S.",
                DetectadaEl = Ahora,
            },
            // Partido ausente de los datos actuales: no se puede
            // contrastar y se conserva, por si la extracción es parcial.
            new()
            {
                Tipo = "ResultadoNuevo",
                Titulo = "Resultado jornada 5",
                Detalle = "C.D. Ausente F.S. 2-1 C.D. Otro F.S.",
                DetectadaEl = Ahora,
            },
        };

        var saneado = DetectorNovedades.SanearHistorico(historico, datos);

        var conservada = Assert.Single(saneado);
        Assert.Equal("Resultado jornada 5", conservada.Titulo);
        // Sin datos contra los que contrastar no se borra nada.
        Assert.Equal(2, DetectorNovedades.SanearHistorico(historico, Datos()).Count);
    }

    [Fact]
    public void SinCambios_NoGeneraNovedades()
    {
        var anterior = Datos(
            partidos: [PartidoVedruna(4, 2)],
            clasificacion: [FilaVedruna(1)]);
        var actual = Datos(
            partidos: [PartidoVedruna(4, 2)],
            clasificacion: [FilaVedruna(1)]);

        var novedades = DetectorNovedades.Comparar(anterior, actual, EquipoObjetivo, Ahora);

        Assert.Empty(novedades);
    }
}
