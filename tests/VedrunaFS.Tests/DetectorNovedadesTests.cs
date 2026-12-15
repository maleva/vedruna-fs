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
        List<ClasificacionEquipo>? clasificacion = null,
        List<Goleador>? goleadores = null,
        List<Sancion>? sanciones = null) => new()
        {
            Partidos = partidos ?? [],
            Clasificacion = clasificacion ?? [],
            Goleadores = goleadores ?? [],
            Sanciones = sanciones ?? [],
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
            clasificacion: [FilaVedruna(1)],
            goleadores: [new Goleador { Nombre = "Pérez García, Juan", Equipo = EquipoObjetivo, Goles = 18 }]);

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
    public void GoleadorQueAumenta_AvisaDelNuevoTotal()
    {
        var anterior = Datos(goleadores:
            [new Goleador { Nombre = "Pérez García, Juan", Equipo = EquipoObjetivo, Goles = 17 }]);
        var actual = Datos(goleadores:
            [new Goleador { Nombre = "Pérez García, Juan", Equipo = EquipoObjetivo, Goles = 18 }]);

        var novedades = DetectorNovedades.Comparar(anterior, actual, EquipoObjetivo, Ahora);

        Assert.NotEmpty(novedades);
        Assert.Contains(novedades, n =>
        {
            var texto = Volcado(n);
            return texto.Contains("Pérez García", StringComparison.OrdinalIgnoreCase)
                && texto.Contains("18", StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void SancionNuevaDelEquipoObjetivo_Avisa()
    {
        var anterior = Datos();
        var actual = Datos(sanciones:
        [
            new Sancion
            {
                Jugador = "Ruiz Sánchez, Mario",
                Equipo = EquipoObjetivo,
                Articulo = "92",
                Descripcion = "Amonestación por formular observaciones al árbitro",
                Jornada = 13,
            },
        ]);

        var novedades = DetectorNovedades.Comparar(anterior, actual, EquipoObjetivo, Ahora);

        Assert.NotEmpty(novedades);
        Assert.Contains(novedades, n =>
        {
            var texto = Volcado(n);
            return texto.Contains("Ruiz Sánchez", StringComparison.OrdinalIgnoreCase)
                || texto.Contains("sanción", StringComparison.OrdinalIgnoreCase)
                || texto.Contains("sancion", StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void SinCambios_NoGeneraNovedades()
    {
        var anterior = Datos(
            partidos: [PartidoVedruna(4, 2)],
            clasificacion: [FilaVedruna(1)],
            goleadores: [new Goleador { Nombre = "Pérez García, Juan", Equipo = EquipoObjetivo, Goles = 18 }]);
        var actual = Datos(
            partidos: [PartidoVedruna(4, 2)],
            clasificacion: [FilaVedruna(1)],
            goleadores: [new Goleador { Nombre = "Pérez García, Juan", Equipo = EquipoObjetivo, Goles = 18 }]);

        var novedades = DetectorNovedades.Comparar(anterior, actual, EquipoObjetivo, Ahora);

        Assert.Empty(novedades);
    }
}
