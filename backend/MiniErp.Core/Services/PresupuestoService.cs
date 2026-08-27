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

    /// <summary>
    /// Da de alta un presupuesto congelando precio y alicuota de cada articulo.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Si el presupuesto no tiene items, la validez o alguna cantidad o descuento
    /// estan fuera de rango, o el cliente o algun articulo no existen.
    /// </exception>
    public async Task<Presupuesto> CrearAsync(int clienteId, int validezDias, List<PresupuestoItem> items)
    {
        // Estas validaciones duplican a proposito las anotaciones del DTO: el servicio
        // tambien se invoca desde los tests y desde Duplicar, sin pasar por el controller.
        if (items is null || items.Count == 0)
            throw new InvalidOperationException("El presupuesto debe tener al menos un item.");

        if (validezDias < 1)
            throw new InvalidOperationException("La validez debe ser de al menos un dia.");

        foreach (var item in items)
        {
            if (item.Cantidad < 1)
                throw new InvalidOperationException("La cantidad de cada item debe ser mayor a cero.");

            if (item.DescuentoPct < 0m || item.DescuentoPct > 100m)
                throw new InvalidOperationException("El descuento de cada item debe estar entre 0 y 100.");
        }

        if (!await _db.Clientes.AnyAsync(c => c.Id == clienteId))
            throw new InvalidOperationException($"El cliente {clienteId} no existe.");

        var articuloIds = items.Select(i => i.ArticuloId).Distinct().ToList();
        var articulos = await _db.Articulos
            .Where(a => articuloIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id);

        foreach (var item in items)
        {
            if (!articulos.TryGetValue(item.ArticuloId, out var articulo))
                throw new InvalidOperationException($"El articulo {item.ArticuloId} no existe.");

            // Snapshot: si manana cambia el precio o la alicuota, este presupuesto no se mueve.
            item.PrecioUnitario = articulo.PrecioUnitario;
            item.AlicuotaIva = articulo.AlicuotaIva;

            // El descuento se normaliza a 2 decimales, que es lo que declara la columna
            // y lo unico que el cliente puede replicar en su calculo en vivo. Sin esto,
            // un 33,333 enviado por API daria un total distinto al que muestra el editor.
            item.DescuentoPct = Redondear(item.DescuentoPct);
        }

        var presupuesto = new Presupuesto
        {
            Fecha = DateTime.UtcNow,
            ClienteId = clienteId,
            Estado = EstadoPresupuesto.Borrador,
            ValidezDias = validezDias,
            Items = items
        };

        _db.Presupuestos.Add(presupuesto);

        // El numero se asigna dentro del reintento: si otra alta concurrente se quedo con
        // el mismo, el indice unico rechaza el guardado y se recalcula.
        await NumeracionService.ReintentarPorNumeroAsync(
            async () => presupuesto.Numero = await _numeracion.ProximoNumeroPresupuestoAsync(),
            () => _db.SaveChangesAsync());

        return presupuesto;
    }

    /// <summary>
    /// Clona un presupuesto con numero nuevo, fecha de hoy y en estado Borrador.
    /// Conserva cliente, validez, cantidades y descuentos, pero vuelve a tomar precio
    /// y alicuota del articulo: el duplicado se cotiza a valores de hoy.
    /// </summary>
    /// <returns><c>null</c> si el presupuesto original no existe.</returns>
    public async Task<Presupuesto?> DuplicarAsync(int id)
    {
        var original = await _db.Presupuestos
            .AsNoTracking()
            .Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (original is null) return null;

        var items = original.Items
            .Select(i => new PresupuestoItem
            {
                ArticuloId = i.ArticuloId,
                Cantidad = i.Cantidad,
                DescuentoPct = i.DescuentoPct
            })
            .ToList();

        // CrearAsync ya toma precio y alicuota actuales del articulo, que es justamente
        // el refresco de precios que pide el duplicado.
        return await CrearAsync(original.ClienteId, original.ValidezDias, items);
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

    /// <summary>
    /// Elimina un presupuesto. Sus items se borran en cascada.
    /// </summary>
    /// <returns><c>false</c> si el presupuesto no existe.</returns>
    /// <exception cref="InvalidOperationException">Si el presupuesto ya fue facturado.</exception>
    public async Task<bool> EliminarAsync(int id)
    {
        var presupuesto = await _db.Presupuestos.FindAsync(id);
        if (presupuesto is null) return false;

        // La FK de Factura es requerida, con lo que EF borra en cascada: eliminar un
        // presupuesto facturado se llevaria puesto el comprobante, sin devolver el
        // stock ya descontado y quemando el numero de factura.
        if (presupuesto.Estado == EstadoPresupuesto.Facturado)
            throw new InvalidOperationException("El presupuesto ya fue facturado y no se puede eliminar.");

        _db.Presupuestos.Remove(presupuesto);
        await _db.SaveChangesAsync();
        return true;
    }
}
