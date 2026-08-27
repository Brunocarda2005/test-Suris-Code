using Microsoft.EntityFrameworkCore;
using MiniErp.Core.Data;
using MiniErp.Core.Models;

namespace MiniErp.Core.Services;

public class FacturacionService
{
    private readonly AppDbContext _db;
    private readonly PresupuestoService _presupuestos;
    private readonly NumeracionService _numeracion;

    public FacturacionService(AppDbContext db, PresupuestoService presupuestos, NumeracionService numeracion)
    {
        _db = db;
        _presupuestos = presupuestos;
        _numeracion = numeracion;
    }

    /// <summary>
    /// Convierte un presupuesto en factura: congela los totales y descuenta el stock.
    ///
    /// Todas las validaciones corren antes de la primera mutacion, de modo que un
    /// rechazo deja el stock exactamente como estaba.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Si el presupuesto no existe, ya fue facturado, esta rechazado, esta vencido,
    /// no tiene items o algun articulo no tiene stock suficiente.
    /// </exception>
    public async Task<Factura> FacturarAsync(int presupuestoId)
    {
        var presupuesto = await _db.Presupuestos
            .Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Id == presupuestoId)
            ?? throw new InvalidOperationException("El presupuesto no existe.");

        // --- Validaciones (nada se modifica todavia) ---

        if (presupuesto.Estado == EstadoPresupuesto.Facturado)
            throw new InvalidOperationException("El presupuesto ya fue facturado.");

        if (presupuesto.Estado == EstadoPresupuesto.Rechazado)
            throw new InvalidOperationException("El presupuesto esta rechazado y no se puede facturar.");

        if (presupuesto.Items.Count == 0)
            throw new InvalidOperationException("El presupuesto no tiene items para facturar.");

        var vencimiento = presupuesto.Fecha.AddDays(presupuesto.ValidezDias);
        if (DateTime.UtcNow > vencimiento)
            throw new InvalidOperationException("El presupuesto esta vencido y no se puede facturar.");

        // Un mismo articulo puede aparecer en varias lineas: se valida contra el total
        // requerido, no linea por linea.
        var requerido = presupuesto.Items
            .GroupBy(i => i.ArticuloId)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Cantidad));

        var articuloIds = requerido.Keys.ToList();
        var articulos = await _db.Articulos
            .Where(a => articuloIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id);

        foreach (var (articuloId, cantidad) in requerido)
        {
            if (!articulos.TryGetValue(articuloId, out var articulo))
                throw new InvalidOperationException($"El articulo {articuloId} no existe.");

            if (articulo.StockActual < cantidad)
                throw new InvalidOperationException(
                    $"Stock insuficiente para {articulo.Codigo}: hay {articulo.StockActual} y se necesitan {cantidad}.");
        }

        // --- Mutacion: a partir de aca ya no puede fallar por reglas de negocio ---

        foreach (var (articuloId, cantidad) in requerido)
            articulos[articuloId].StockActual -= cantidad;

        var totales = _presupuestos.CalcularTotales(presupuesto);

        var factura = new Factura
        {
            Fecha = DateTime.UtcNow,
            PresupuestoId = presupuesto.Id,
            Subtotal = totales.Subtotal,
            Iva = totales.Iva,
            Total = totales.Total
        };

        presupuesto.Estado = EstadoPresupuesto.Facturado;
        _db.Facturas.Add(factura);

        // Un unico SaveChanges: descuento de stock, alta de factura y cambio de estado se
        // confirman o se descartan juntos. El numero se asigna dentro del reintento, por si
        // otra facturacion concurrente se quedo con el mismo.
        try
        {
            await NumeracionService.ReintentarPorNumeroAsync(
                async () => factura.Numero = await _numeracion.ProximoNumeroFacturaAsync(),
                () => _db.SaveChangesAsync());
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // Otra facturacion toco el mismo presupuesto o el mismo stock entre la
            // validacion y el guardado. Nada se confirmo: el usuario reintenta y en el
            // segundo intento vera el motivo real (ya facturado, o sin stock).
            throw new InvalidOperationException(
                "El presupuesto o el stock cambiaron mientras se facturaba. Volve a intentar.", ex);
        }

        return factura;
    }
}
