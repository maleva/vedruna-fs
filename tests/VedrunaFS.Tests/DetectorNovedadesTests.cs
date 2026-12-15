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
