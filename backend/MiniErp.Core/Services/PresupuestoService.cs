using Microsoft.EntityFrameworkCore;
using MiniErp.Core.Data;
using MiniErp.Core.Models;

namespace MiniErp.Core.Services;

public record Totales(decimal Subtotal, decimal Iva, decimal Total);

public class PresupuestoService
{
    private readonly AppDbContext _db;
    private readonly NumeracionService _numeracion;

    public PresupuestoService(AppDbContext db, NumeracionService numeracion)
    {
        _db = db;
        _numeracion = numeracion;
    }

    /// <summary>
    /// Redondeo monetario: 2 decimales, medio hacia arriba. Es el redondeo comercial
    /// habitual y el unico punto del calculo donde se pierde precision, para que el
    /// cliente pueda replicarlo exactamente.
    /// </summary>
    public static decimal Redondear(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Subtotal de una linea: cantidad x precio unitario con el descuento ya aplicado.
    /// El descuento se aplica antes del IVA.
    /// </summary>
    public static decimal SubtotalLinea(PresupuestoItem item)
        => Redondear(item.Cantidad * item.PrecioUnitario * (1 - item.DescuentoPct / 100m));

    /// <summary>
    /// IVA de una linea segun la alicuota congelada en el item al crear el presupuesto.
    /// Cada linea puede tener una alicuota distinta (21% o 10,5%).
    /// </summary>
    public static decimal IvaLinea(PresupuestoItem item)
        => Redondear(SubtotalLinea(item) * item.AlicuotaIva / 100m);

    /// <summary>
    /// Calcula subtotal, IVA y total de un presupuesto. El IVA se resuelve por linea
    /// con la alicuota de cada articulo, redondeando cada linea a 2 decimales antes
    /// de acumular.
    /// </summary>
    public Totales CalcularTotales(Presupuesto presupuesto)
    {
        decimal subtotal = 0m;
        decimal iva = 0m;

        foreach (var item in presupuesto.Items)
        {
            subtotal += SubtotalLinea(item);
            iva += IvaLinea(item);
        }

        return new Totales(subtotal, iva, subtotal + iva);
    }

    public async Task<Presupuesto> CrearAsync(int clienteId, int validezDias, List<PresupuestoItem> items)
    {
        foreach (var item in items)
        {
            var articulo = await _db.Articulos.FirstOrDefaultAsync(a => a.Id == item.ArticuloId)
                ?? throw new InvalidOperationException($"El articulo {item.ArticuloId} no existe.");

            // Tomamos precio y alicuota actuales del articulo como snapshot.
            item.PrecioUnitario = articulo.PrecioUnitario;
            item.AlicuotaIva = articulo.AlicuotaIva;
        }

        var presupuesto = new Presupuesto
        {
            Numero = await _numeracion.ProximoNumeroPresupuestoAsync(),
            Fecha = DateTime.UtcNow,
            ClienteId = clienteId,
            Estado = EstadoPresupuesto.Borrador,
            ValidezDias = validezDias,
            Items = items
        };

        _db.Presupuestos.Add(presupuesto);
        await _db.SaveChangesAsync();
        return presupuesto;
    }

    public async Task<Presupuesto?> ObtenerAsync(int id)
    {
        return await _db.Presupuestos
            .Include(p => p.Cliente)
            .Include(p => p.Items)
                .ThenInclude(i => i.Articulo)
            .FirstOrDefaultAsync(p => p.Id == id);
    }

    /// <summary>
    /// Lista todos los presupuestos, del mas nuevo al mas viejo. No filtra por estado:
    /// el estado viaja en el DTO para que el cliente decida que puede hacer con cada uno.
    /// </summary>
    public async Task<List<Presupuesto>> ListarAsync()
    {
        return await _db.Presupuestos
            .AsNoTracking()
            .Include(p => p.Cliente)
            .Include(p => p.Items)
                .ThenInclude(i => i.Articulo)
            .OrderByDescending(p => p.Numero)
            .ToListAsync();
    }

    public async Task EliminarAsync(int id)
    {
        var presupuesto = await _db.Presupuestos.FindAsync(id);
        if (presupuesto is not null)
        {
            _db.Presupuestos.Remove(presupuesto);
            await _db.SaveChangesAsync();
        }
    }
}
