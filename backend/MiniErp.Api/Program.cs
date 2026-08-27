using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniErp.Core.Data;
using MiniErp.Core.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Default") ?? "Data Source=minierp.db"));

builder.Services.AddScoped<NumeracionService>();
builder.Services.AddScoped<PresupuestoService>();
builder.Services.AddScoped<FacturacionService>();
builder.Services.AddScoped<ReportesService>();

builder.Services.AddControllers();

// Los errores de validacion automatica salen con la misma forma que los de negocio
// ({ error }), para que el cliente tenga un unico camino de manejo de errores.
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var conError = context.ModelState
            .Where(e => e.Value is { Errors.Count: > 0 })
            .ToList();

        // Fallos a nivel del cuerpo: JSON malformado, cuerpo vacio, o valores que no se
        // pueden convertir al tipo del DTO. System.Text.Json los reporta con la clave
        // vacia o con una ruta JSON ("$.items[0].cantidad"), y su texto crudo expone
        // nombres de tipos internos y posiciones de byte. Se responde nombrando el campo
        // y nada mas; los errores que MVC agrega despues son consecuencia del mismo fallo.
        if (conError.Any(e => e.Key.Length == 0 || e.Key.StartsWith('$')))
        {
            var campos = conError
                .Where(e => e.Key.StartsWith("$.", StringComparison.Ordinal))
                .Select(e => e.Key[2..])
                .ToArray();

            var detalle = campos.Length > 0
                ? $"tiene valores con formato invalido: {string.Join(", ", campos)}."
                : "no es un JSON valido o esta vacio.";

            return new BadRequestObjectResult(new
            {
                error = $"El cuerpo de la solicitud {detalle}",
                errores = campos.ToDictionary(campo => campo, _ => new[] { "Formato invalido." })
            });
        }

        var errores = conError.ToDictionary(
            e => e.Key,
            e => e.Value!.Errors.Select(x => x.ErrorMessage).ToArray());

        var mensaje = string.Join(" ", errores.SelectMany(e => e.Value));

        return new BadRequestObjectResult(new { error = mensaje, errores });
    };
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins("http://localhost:5173")
              .AllowAnyHeader()
              .AllowAnyMethod());
});

var app = builder.Build();

// Crear y seedear la base al arrancar.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    DbSeeder.Seed(db);
}

app.UseSwagger();
app.UseSwaggerUI();
app.UseCors();
app.MapControllers();

app.Run();
