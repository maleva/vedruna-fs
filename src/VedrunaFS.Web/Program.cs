using VedrunaFS.Extractor;
using VedrunaFS.Web;
using VedrunaFS.Web.Servicios;

// Punto de entrada de VedrunaFS.Web (ASP.NET Core Razor Pages, .NET 10).
// La web solo presenta datos: la extracción de ffrm.es la hace
// VedrunaFS.Extractor y el modelo/detección de novedades, VedrunaFS.Core.

var builder = WebApplication.CreateBuilder(args);

// --- Configuración -----------------------------------------------------------
// Sección «Ffrm»: códigos de la competición/equipo en ffrm.es y ritmo de
// extracción. Se enlaza sobre una instancia nueva para conservar los valores
// por defecto del POCO en los campos que no vengan en la configuración.
var opcionesFfrm = new OpcionesFfrm();
builder.Configuration.GetSection("Ffrm").Bind(opcionesFfrm);

// Sección «Actualizacion»: intervalo automático y clave de actualización manual.
var opcionesActualizacion = new OpcionesActualizacion();
builder.Configuration.GetSection("Actualizacion").Bind(opcionesActualizacion);

builder.Services.AddSingleton(opcionesFfrm);
builder.Services.AddSingleton(opcionesActualizacion);

// --- Servicios de extracción y datos ----------------------------------------
// Cliente tipado: el contenedor le pasa el HttpClient gestionado y resuelve
// OpcionesFfrm como segundo parámetro del constructor de ClienteFfrm.
builder.Services.AddHttpClient<ClienteFfrm>((servicios, cliente) =>
{
    var opciones = servicios.GetRequiredService<OpcionesFfrm>();
    cliente.Timeout = TimeSpan.FromSeconds(60);
    if (Uri.TryCreate(opciones.UrlBase, UriKind.Absolute, out var urlBase))
    {
        cliente.BaseAddress = urlBase;
    }

    if (!string.IsNullOrWhiteSpace(opciones.UserAgent))
    {
        cliente.DefaultRequestHeaders.UserAgent.ParseAdd(opciones.UserAgent);
    }
});

// AlmacenDatos y ServicioExtraccion son únicos para toda la aplicación:
// el primero guarda/carga los datos en disco y el segundo coordina la
// extracción completa. ServicioExtraccion captura el ClienteFfrm tipado.
builder.Services.AddSingleton<AlmacenDatos>();
builder.Services.AddSingleton<ServicioExtraccion>(servicios => new ServicioExtraccion(
    servicios.GetRequiredService<ClienteFfrm>(),
    servicios.GetRequiredService<OpcionesFfrm>()));

// Coordinador: serializa las actualizaciones (automáticas y manuales),
// detecta novedades y mantiene en memoria los últimos datos conocidos.
builder.Services.AddSingleton<CoordinadorActualizacion>();

// Extracción automática al arrancar (si no hay datos o están caducados)
// y después cada intervalo configurado.
builder.Services.AddHostedService<ServicioActualizacionAutomatica>();

builder.Services.AddRazorPages();

var app = builder.Build();

// --- Canalización HTTP -------------------------------------------------------
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}

// Sin redirección a HTTPS: el perfil de lanzamiento es http://localhost:5100
// y, si se publica tras un proxy, este ya termina TLS.
app.UseStaticFiles();
app.UseRouting();
app.MapRazorPages();

app.Run();
