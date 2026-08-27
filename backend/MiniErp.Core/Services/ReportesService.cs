using Microsoft.EntityFrameworkCore;
using MiniErp.Core.Data;

namespace MiniErp.Core.Services;

/// <summary>Una fila del reporte de articulos mas facturados.</summary>
public record TopArticulo(
    int ArticuloId,
    string Codigo,
    string Descripcion,
    int CantidadFacturada,
    decimal MontoNeto,
    decimal MontoIva,
    decimal MontoTotal);

public class ReportesService
{
    private readonly AppDbContext _db;

    public ReportesService(AppDbContext db) => _db = db;

    /// <summary>
    /// Top N articulos por monto facturado en un rango de fechas. Ambos extremos son
    /// inclusivos y se interpretan como dias completos en UTC.
    ///
    /// La agregacion se resuelve en memoria a proposito: reusa el mismo calculo por
    /// linea que el resto del sistema, en vez de reescribir la regla en SQL y arriesgar
    /// que el reporte no cierre contra las facturas. El volumen esperado lo permite; si
    /// creciera, habria que persistir los importes por linea al facturar.
    /// </summary>
    /// <exception cref="InvalidOperationException">Si el rango o el top son invalidos.</exception>
    public async Task<List<TopArticulo>> TopArticulosAsync(DateTime desde, DateTime hasta, int top)
    {
        if (top < 1)
            throw new InvalidOperationException("El top debe ser de al menos 1 articulo.");

        if (hasta.Date < desde.Date)
            throw new InvalidOperationException("La fecha hasta no puede ser anterior a la fecha desde.");

        var desdeUtc = DateTime.SpecifyKind(desde.Date, DateTimeKind.Utc);
        var hastaUtc = DateTime.SpecifyKind(hasta.Date.AddDays(1), DateTimeKind.Utc); // limite exclusivo

        var facturas = await _db.Facturas
            .AsNoTracking()
            .Where(f => f.Fecha >= desdeUtc && f.Fecha < hastaUtc)
            .Include(f => f.Presupuesto!)
                .ThenInclude(p => p.Items)
                    .ThenInclude(i => i.Articulo)
            .ToListAsync();

        return facturas
            .SelectMany(f => f.Presupuesto!.Items)
            .GroupBy(i => i.ArticuloId)
            .Select(g =>
            {
                var articulo = g.First().Articulo;
                var neto = g.Sum(PresupuestoService.SubtotalLinea);
                var iva = g.Sum(PresupuestoService.IvaLinea);

                return new TopArticulo(
                    g.Key,
                    articulo?.Codigo ?? "",
                    articulo?.Descripcion ?? "",
                    g.Sum(i => i.Cantidad),
                    neto,
                    iva,
                    neto + iva);
            })
            .OrderByDescending(a => a.MontoNeto)
            .ThenBy(a => a.Codigo)
            .Take(top)
            .ToList();
    }
}
