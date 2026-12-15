using Microsoft.AspNetCore.HttpOverrides;
using VedrunaFS.Extractor;
using VedrunaFS.Web;
using VedrunaFS.Web.Servicios;

// Punto de entrada de VedrunaFS.Web (ASP.NET Core Razor Pages, .NET 10).
// La web solo presenta datos: la extracción la hace VedrunaFS.Extractor
// desde la única fuente, SoloFutSal (salacanario.es), citada en cada
// sección según sus condiciones para clubes; el modelo y la detección de
// novedades están en VedrunaFS.Core. No se extrae nada de ffrm.es.

var builder = WebApplication.CreateBuilder(args);

// --- Configuración -----------------------------------------------------------
// Sección «SoloFutSal»: URL de la competición, club y equipo objetivo, y
// ritmo de extracción (pausa mínima de 5 s por su Crawl-delay). Se enlaza
// sobre una instancia nueva para conservar los valores por defecto del
// POCO en los campos que no vengan en la configuración. Todo puede venir
// también de variables de entorno (p. ej. SoloFutSal__DirectorioCache).
var opcionesSoloFutSal = new OpcionesSoloFutSal();
builder.Configuration.GetSection("SoloFutSal").Bind(opcionesSoloFutSal);

// Sección «Actualizacion»: intervalo automático y clave de actualización manual.
var opcionesActualizacion = new OpcionesActualizacion();
builder.Configuration.GetSection("Actualizacion").Bind(opcionesActualizacion);

builder.Services.AddSingleton(opcionesSoloFutSal);
builder.Services.AddSingleton(opcionesActualizacion);

// --- Servicios de extracción y datos ----------------------------------------
// Cliente tipado de SoloFutSal: el contenedor le pasa el HttpClient
// gestionado y resuelve OpcionesSoloFutSal como segundo parámetro del
// constructor de ClienteSoloFutSal. No se fija el User-Agent aquí porque
// ClienteSoloFutSal lo valida en cada petición (nunca un rastreador de IA
// bloqueado por SoloFutSal).
builder.Services.AddHttpClient<ClienteSoloFutSal>((servicios, cliente) =>
{
    var opciones = servicios.GetRequiredService<OpcionesSoloFutSal>();
    cliente.Timeout = TimeSpan.FromSeconds(60);
    if (Uri.TryCreate(opciones.UrlBaseCompeticion, UriKind.Absolute, out var urlBase))
    {
        cliente.BaseAddress = urlBase;
    }
});

// AlmacenDatos y ServicioExtraccion son únicos para toda la aplicación:
// el primero guarda/carga los datos en disco y el segundo coordina la
// extracción completa de SoloFutSal capturando el cliente tipado.
builder.Services.AddSingleton<AlmacenDatos>();
builder.Services.AddSingleton<ServicioExtraccion>(servicios => new ServicioExtraccion(
    servicios.GetRequiredService<ClienteSoloFutSal>(),
    servicios.GetRequiredService<OpcionesSoloFutSal>()));

// Coordinador: serializa las actualizaciones (automáticas y manuales),
// detecta novedades y mantiene en memoria los últimos datos conocidos.
builder.Services.AddSingleton<CoordinadorActualizacion>();

// Extracción automática al arrancar (si no hay datos o están caducados)
// y después cada intervalo configurado.
builder.Services.AddHostedService<ServicioActualizacionAutomatica>();

builder.Services.AddRazorPages();

var app = builder.Build();

// --- Canalización HTTP -------------------------------------------------------
// Detrás de un proxy inverso en el mismo equipo (lo habitual al publicar),
// respetar X-Forwarded-For/Proto para que la redirección a HTTPS y los
// registros vean el esquema y la IP reales. Con los valores por defecto
// solo se confía en proxies locales, así que exponer la app directamente
// no permite falsificar esas cabeceras desde fuera.
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
});

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // Publicada: HSTS y redirección a HTTPS. En desarrollo (perfil
    // http://localhost:5100) no se fuerzan, para poder trabajar en local
    // sin certificado.
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseStaticFiles();
app.UseRouting();
app.MapRazorPages();

// Sonda de salud para el servidor o el contenedor que aloje la web:
// responde «ok» sin tocar datos ni forzar extracciones.
app.MapGet("/salud", () => Results.Text("ok"));

app.Run();
