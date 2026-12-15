using VedrunaFS.Extractor;
using Xunit;
using static VedrunaFS.Tests.Ayudantes;

namespace VedrunaFS.Tests;

/// <summary>
/// Pruebas de los parsers de SoloFutSal sobre fixtures HTML mínimos
/// propios. No se hace ninguna petición real a salacanario.es.
/// </summary>
public class ParsersSoloFutSalTests
{
    private const string UrlCalendario =
        "https://salacanario.es/murcia-primera-preferente-autonomica/calendario";
    private const string UrlClub =
        "https://salacanario.es/murcia-primera-preferente-autonomica/clubs/4673-cd-vedruna-fs";

    [Fact]
    public void ParsearClasificacion_LeeAbreviaturasGolesYRacha()
    {
        var clasificacion = ParsersSoloFutSal.ParsearClasificacion(
            LeerFixture("solofutsal-clasificacion.html"));

        Assert.Equal(3, clasificacion.Count);

        var vedruna = clasificacion[0];
        Assert.Equal(1, vedruna.Posicion);
        Contiene(vedruna.Equipo, "Vedruna");
        Assert.Equal(34, vedruna.Puntos);
        Assert.Equal(13, vedruna.Jugados);
        Assert.Equal(11, vedruna.Ganados);
        Assert.Equal(1, vedruna.Empatados);
        Assert.Equal(1, vedruna.Perdidos);
        Assert.Equal<int?>(106, vedruna.GolesFavor);
        Assert.Equal<int?>(38, vedruna.GolesContra);
        // La racha V/E/D de SoloFutSal se normaliza a G/E/P, el formato
        // que ya usan el modelo y las vistas (V→G, E→E, D→P).
        Assert.Equal("GGGEP", vedruna.Racha);
        Assert.Equal("GEGPG", clasificacion[1].Racha);
        // Si la fuente ya trae G/E/P, esas letras se conservan.
        Assert.Equal("PEGPE", clasificacion[2].Racha);
    }

    [Fact]
    public void ParsearCalendario_LeeJornadasResultadosYPendientes()
    {
        var partidos = ParsersSoloFutSal.ParsearCalendario(
            LeerFixture("solofutsal-calendario.html"), UrlCalendario);

        Assert.Equal(4, partidos.Count);

        var vedruna = partidos[0];
        // La jornada sale del encabezado «Jornada 13», no del id interno.
        Assert.Equal(13, vedruna.Jornada);
        Contiene(vedruna.Local, "Abanilla");
        Contiene(vedruna.Visitante, "Vedruna");
        Assert.Equal<int?>(7, vedruna.GolesLocal);
        Assert.Equal<int?>(6, vedruna.GolesVisitante);
        Assert.Equal<DateTime?>(new DateTime(2026, 12, 11, 21, 30, 0), vedruna.FechaHora);
        Contiene(vedruna.Pabellon ?? string.Empty, "Abanilla");
        Assert.Equal(UrlCalendario, vedruna.UrlFuente);
        // El acta oficial es de la FFRM: SoloFutSal no rellena estos campos.
        Assert.Null(vedruna.CodActa);
        Assert.Null(vedruna.UrlActa);

        // Fecha escrita con mes abreviado y hora con «h».
        Assert.Equal<DateTime?>(new DateTime(2026, 12, 12, 18, 0, 0), partidos[1].FechaHora);

        var pendiente = partidos[2];
        Assert.Equal(14, pendiente.Jornada);
        Contiene(pendiente.Local, "Vedruna");
        Contiene(pendiente.Visitante, "Roldán");
        Assert.Null(pendiente.GolesLocal);
        Assert.Null(pendiente.GolesVisitante);
        Assert.Equal<DateTime?>(new DateTime(2026, 12, 20, 0, 0, 0), pendiente.FechaHora);

        // Un partido a las 12:00 con «vs» no es un marcador 12-0.
        var mediodia = partidos[3];
        Assert.Null(mediodia.GolesLocal);
        Assert.Null(mediodia.GolesVisitante);
        Assert.Equal<DateTime?>(new DateTime(2026, 12, 20, 12, 0, 0), mediodia.FechaHora);
    }

    [Fact]
    public void ParsearClub_LeeResumenYSoloSusPartidos()
    {
        var club = ParsersSoloFutSal.ParsearClub(
            LeerFixture("solofutsal-club.html"), UrlClub);

        Contiene(club.Nombre, "Vedruna");
        Contiene(club.Localidad ?? string.Empty, "La Unión");
        Assert.Equal<int?>(1, club.Posicion);
        Assert.Equal<int?>(34, club.Puntos);
        Assert.Equal(UrlClub, club.UrlFuente);

        // Solo los partidos del Vedruna, no el Rival-Ejemplo de la misma tabla.
        Assert.Equal(2, club.Calendario.Count);
        Assert.Equal(13, club.Calendario[0].Jornada);
        Assert.Equal<int?>(7, club.Calendario[0].GolesLocal);
        Assert.Equal(14, club.Calendario[1].Jornada);
        Assert.Null(club.Calendario[1].GolesLocal);
    }

    [Fact]
    public void OpcionesSoloFutSal_UrlsYRespetoAlCrawlDelay()
    {
        var opciones = new OpcionesSoloFutSal();

        Assert.Equal(
            "https://salacanario.es/murcia-primera-preferente-autonomica/clasificacion",
            opciones.UrlClasificacion());
        Assert.Equal(
            "https://salacanario.es/murcia-primera-preferente-autonomica/calendario",
            opciones.UrlCalendario());
        Assert.Equal(UrlClub, opciones.UrlClub());
        // Crawl-delay de su robots.txt: nunca menos de 5 segundos.
        Assert.True(opciones.SegundosEntrePeticiones >= 5);
        Assert.DoesNotContain("GPTBot", opciones.UserAgent);
        Assert.DoesNotContain("ClaudeBot", opciones.UserAgent);
    }
}
