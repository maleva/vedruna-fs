using VedrunaFS.Extractor;
using Xunit;
using static VedrunaFS.Tests.Ayudantes;

namespace VedrunaFS.Tests;

/// <summary>
/// Pruebas de los parsers de la FFRM sobre fixtures HTML mínimos propios,
/// con tablas y cabeceras en español. No se hace ninguna petición real.
/// </summary>
public class ParsersFfrmTests
{
    private const string UrlJornada = "https://example.invalid/jornada-13";
    private const string UrlEquipo = "https://example.invalid/equipo-vedruna";
    private const string UrlActa = "https://example.invalid/acta-98765";

    [Fact]
    public void ParsearJornada_LeePartidosResultadoActaYPartidoSinJugar()
    {
        var partidos = ParsersFfrm.ParsearJornada(LeerFixture("jornada.html"), 13, UrlJornada);

        Assert.Equal(3, partidos.Count);

        var vedruna = partidos[0];
        Contiene(vedruna.Local, "Vedruna");
        Contiene(vedruna.Visitante, "Ejemplo");
        Assert.Equal<int?>(4, vedruna.GolesLocal);
        Assert.Equal<int?>(2, vedruna.GolesVisitante);
        Assert.Equal(13, vedruna.Jornada);
        Contiene(Texto(vedruna.FechaHora), "2026");
        Contiene(vedruna.Pabellon ?? string.Empty, "Pabellón Vedruna");
        Contiene(vedruna.Arbitro ?? string.Empty, "García López");
        Contiene(Texto(vedruna.CodActa), "98765");

        var sinJugar = partidos[2];
        Contiene(sinJugar.Local, "Muestra");
        Assert.Null(sinJugar.GolesLocal);
        Assert.Null(sinJugar.GolesVisitante);
        Assert.True(string.IsNullOrWhiteSpace(Texto(sinJugar.CodActa)));
    }

    [Fact]
    public void ParsearClasificacion_LeePosicionPuntosGolesSancionYRacha()
    {
        var clasificacion = ParsersFfrm.ParsearClasificacion(LeerFixture("clasificacion.html"));

        Assert.Equal(3, clasificacion.Count);

        var vedruna = clasificacion[0];
        Assert.Equal(1, vedruna.Posicion);
        Contiene(vedruna.Equipo, "Vedruna");
        Assert.Equal(31, vedruna.Puntos);
        Assert.Equal(13, vedruna.Jugados);
        Assert.Equal(10, vedruna.Ganados);
        Assert.Equal(1, vedruna.Empatados);
        Assert.Equal(2, vedruna.Perdidos);
        Assert.Equal<int?>(52, vedruna.GolesFavor);
        Assert.Equal<int?>(28, vedruna.GolesContra);
        Assert.Equal(0, vedruna.PuntosSancion);
        Contiene(Volcado(vedruna.Racha), "G");
        Contiene(Volcado(vedruna.Racha), "E");
        Contiene(Volcado(vedruna.Racha), "P");

        // La sanción se representa con signo en la tabla (-3).
        Assert.Equal(3, Math.Abs(clasificacion[2].PuntosSancion));
    }

    [Fact]
    public void ParsearGoleadores_LeeJugadorEquipoYGoles()
    {
        var goleadores = ParsersFfrm.ParsearGoleadores(LeerFixture("goleadores.html"));

        Assert.Equal(3, goleadores.Count);
        Contiene(goleadores[0].Nombre, "Pérez García");
        Contiene(goleadores[0].Equipo, "Vedruna");
        Assert.Equal(18, goleadores[0].Goles);
        Assert.Equal(15, goleadores[1].Goles);
        Contiene(goleadores[2].Equipo, "Vedruna");
    }

    [Fact]
    public void ParsearSanciones_LeeFechaComiteArticuloDescripcionYJornada()
    {
        var sanciones = ParsersFfrm.ParsearSanciones(LeerFixture("sanciones.html"));

        Assert.Equal(2, sanciones.Count);

        var primera = sanciones[0];
        Contiene(Texto(primera.FechaComite), "2026");
        Contiene(primera.Jugador, "López Martínez");
        Contiene(primera.Equipo, "Rival");
        Contiene(Texto(primera.Articulo), "90");
        Contiene(primera.Descripcion, "suspensión");
        Contiene(Texto(primera.Jornada), "13");

        Contiene(sanciones[1].Jugador, "Ruiz Sánchez");
        Contiene(sanciones[1].Equipo, "Vedruna");
    }

    [Fact]
    public void ParsearEquipo_LeeNombreYPlantilla()
    {
        var equipo = ParsersFfrm.ParsearEquipo(LeerFixture("equipo.html"), UrlEquipo);

        Contiene(equipo.Nombre, "Vedruna");
        Contiene(Volcado(equipo), "Pabellón Vedruna");
        Assert.Equal(3, equipo.Plantilla.Count);

        var ala = equipo.Plantilla.Single(j => j.Nombre.Contains("Pérez García", StringComparison.OrdinalIgnoreCase));
        Contiene(Texto(ala.Dorsal), "7");
        Contiene(ala.Posicion ?? string.Empty, "Ala");
        Assert.Contains(equipo.Plantilla, j => j.Nombre.Contains("Sánchez Ortiz", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ParsearCalendarioEquipo_LeeJornadasResultadosYPendiente()
    {
        var partidos = ParsersFfrm.ParsearCalendarioEquipo(LeerFixture("calendario-equipo.html"), UrlEquipo);

        Assert.Equal(3, partidos.Count);
        Assert.Equal(12, partidos[0].Jornada);
        Assert.Equal<int?>(3, partidos[0].GolesLocal);
        Assert.Equal<int?>(1, partidos[0].GolesVisitante);

        Assert.Equal(13, partidos[1].Jornada);
        Contiene(Texto(partidos[1].CodActa), "98765");

        var pendiente = partidos[2];
        Assert.Equal(14, pendiente.Jornada);
        Contiene(pendiente.Visitante, "Vedruna");
        Assert.Null(pendiente.GolesLocal);
        Assert.Null(pendiente.GolesVisitante);
    }

    [Fact]
    public void ParsearActa_LeeMarcadorGolesYTarjetasPorImagen()
    {
        var acta = ParsersFfrm.ParsearActa(LeerFixture("acta.html"), 98765, UrlActa);

        Contiene(Texto(acta.CodActa), "98765");
        Contiene(acta.Local ?? string.Empty, "Vedruna");
        Contiene(acta.Visitante ?? string.Empty, "Ejemplo");
        Assert.Equal<int?>(4, acta.GolesLocal);
        Assert.Equal<int?>(2, acta.GolesVisitante);

        Assert.Equal(6, acta.Goles.Count);
        Contiene(acta.Goles[0].Jugador, "Pérez García");
        Contiene(acta.Goles[0].Equipo ?? string.Empty, "Vedruna");
        Contiene(Texto(acta.Goles[0].Minuto), "5");
        Assert.Equal(4, acta.Goles.Count(g => (g.Equipo ?? string.Empty).Contains("Vedruna", StringComparison.OrdinalIgnoreCase)));

        // El color de cada tarjeta solo viene en la imagen (src/alt/title).
        Assert.Equal(2, acta.Tarjetas.Count);
        Contiene(Volcado(acta.Tarjetas[0]), "amarilla");
        Contiene(acta.Tarjetas[0].Jugador, "Ruiz Sánchez");
        Contiene(Volcado(acta.Tarjetas[1]), "roja");
        Contiene(acta.Tarjetas[1].Jugador, "Torres Vidal");
    }
}
