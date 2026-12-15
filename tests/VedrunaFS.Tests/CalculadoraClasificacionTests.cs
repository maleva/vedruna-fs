using VedrunaFS.Core;
using Xunit;
using static VedrunaFS.Tests.Ayudantes;

namespace VedrunaFS.Tests;

/// <summary>
/// Pruebas de <see cref="CalculadoraClasificacion.CompletarGoles"/>: cuando
/// la clasificación no trae goles a favor/en contra, se calculan desde los
/// partidos jugados.
/// </summary>
public class CalculadoraClasificacionTests
{
    private static List<ClasificacionEquipo> Completar(
        List<ClasificacionEquipo> clasificacion, List<Partido> partidos)
    {
        // Completa las filas en el sitio; se devuelve la misma lista
        // para encadenar las comprobaciones.
        CalculadoraClasificacion.CompletarGoles(clasificacion, partidos);
        return clasificacion;
    }

    private static ClasificacionEquipo Fila(string equipo, int posicion) => new()
    {
        Posicion = posicion,
        Equipo = equipo,
        Puntos = 0,
        Jugados = 2,
        // Sin goles publicados: es el hueco que CompletarGoles rellena.
        GolesFavor = null,
        GolesContra = null,
    };

    private static Partido Partido(string local, string visitante, int? golesLocal, int? golesVisitante) => new()
    {
        Local = local,
        Visitante = visitante,
        GolesLocal = golesLocal,
        GolesVisitante = golesVisitante,
    };

    [Fact]
    public void CompletarGoles_SumaFavorYContraDesdeLosPartidosJugados()
    {
        var clasificacion = new List<ClasificacionEquipo>
        {
            Fila(EquipoObjetivo, 1),
            Fila("C.D. Rival F.S.", 2),
        };
        var partidos = new List<Partido>
        {
            Partido(EquipoObjetivo, "C.D. Rival F.S.", 4, 2),
            Partido("C.D. Rival F.S.", EquipoObjetivo, 1, 1),
            // Sin jugar: no debe sumar nada.
            Partido(EquipoObjetivo, "C.D. Rival F.S.", null, null),
            // Equipos que no están en la clasificación: se ignoran sin fallar.
            Partido("A.D. Muestra F.S.", "C.D. Ejemplo F.S.", 5, 0),
        };

        var resultado = Completar(clasificacion, partidos);

        var vedruna = resultado.Single(f => f.Equipo == EquipoObjetivo);
        Assert.Equal<int?>(5, vedruna.GolesFavor);
        Assert.Equal<int?>(3, vedruna.GolesContra);

        var rival = resultado.Single(f => f.Equipo == "C.D. Rival F.S.");
        Assert.Equal<int?>(3, rival.GolesFavor);
        Assert.Equal<int?>(5, rival.GolesContra);
    }

    [Fact]
    public void CompletarGoles_NoSobrescribeGolesYaPublicados()
    {
        var fila = Fila(EquipoObjetivo, 1);
        fila.GolesFavor = 52;
        fila.GolesContra = 28;
        var clasificacion = new List<ClasificacionEquipo> { fila };
        var partidos = new List<Partido>
        {
            Partido(EquipoObjetivo, "C.D. Rival F.S.", 4, 2),
        };

        var resultado = Completar(clasificacion, partidos);

        Assert.Equal<int?>(52, resultado[0].GolesFavor);
        Assert.Equal<int?>(28, resultado[0].GolesContra);
    }

    [Fact]
    public void CompletarGoles_SinPartidosJugados_DejaLosGolesSinCompletar()
    {
        var clasificacion = new List<ClasificacionEquipo> { Fila(EquipoObjetivo, 1) };
        var partidos = new List<Partido>
        {
            Partido(EquipoObjetivo, "C.D. Rival F.S.", null, null),
        };

        var resultado = Completar(clasificacion, partidos);

        Assert.Null(resultado[0].GolesFavor);
        Assert.Null(resultado[0].GolesContra);
    }
}
