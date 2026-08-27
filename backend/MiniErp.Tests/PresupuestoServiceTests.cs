using Microsoft.EntityFrameworkCore;
using MiniErp.Core.Data;
using MiniErp.Core.Models;
using MiniErp.Core.Services;
using Xunit;

namespace MiniErp.Tests;

/// <summary>
/// Tests propios sobre las reglas que la suite original no cubria: numeracion,
/// listado, validacion de entrada, congelado de precios, borrado y duplicado.
/// </summary>
public class PresupuestoServiceTests
{
    private static (PresupuestoService service, AppDbContext db) Armar()
    {
        var db = TestDbFactory.Create();
        return (new PresupuestoService(db, new NumeracionService(db)), db);
    }

    private static async Task<(int clienteId, int articuloId)> SeedBasico(
        AppDbContext db, decimal precio = 100m, decimal alicuota = 21m, int stock = 100)
    {
        var cliente = new Cliente
        {
            RazonSocial = "Cliente Test",
            Cuit = "20-00000000-0",
            CondicionIva = CondicionIva.ResponsableInscripto
        };
        var articulo = new Articulo
        {
            Codigo = "A1",
            Descripcion = "Articulo",
            PrecioUnitario = precio,
            StockActual = stock,
            AlicuotaIva = alicuota
        };

        db.Clientes.Add(cliente);
        db.Articulos.Add(articulo);
        await db.SaveChangesAsync();

        return (cliente.Id, articulo.Id);
    }

    private static List<PresupuestoItem> UnItem(int articuloId, int cantidad = 1, decimal descuento = 0m)
        => new() { new PresupuestoItem { ArticuloId = articuloId, Cantidad = cantidad, DescuentoPct = descuento } };

    // ---------- Totales ----------

    [Fact]
    public void CalcularTotales_CasoDelReadme_CierraExacto()
    {
        var (service, _) = Armar();
        var p = new Presupuesto
        {
            Items = new()
            {
                new PresupuestoItem { Cantidad = 1, PrecioUnitario = 35000m, AlicuotaIva = 21m },
                new PresupuestoItem { Cantidad = 1, PrecioUnitario = 4500m, AlicuotaIva = 10.5m }
            }
        };

        var t = service.CalcularTotales(p);

        Assert.Equal(39500m, t.Subtotal);
        Assert.Equal(7822.50m, t.Iva);
        Assert.Equal(47322.50m, t.Total);
    }

    [Fact]
    public void CalcularTotales_RedondeaPorLinea_NoSobreElTotal()
    {
        var (service, _) = Armar();

        // Cada linea: 0,03 x 21% = 0,0063 -> 0,01. Dos lineas suman 0,02.
        // Calculado sobre el total daria 0,06 x 21% = 0,0126 -> 0,01, que es lo que no queremos.
        var p = new Presupuesto
        {
            Items = new()
            {
                new PresupuestoItem { Cantidad = 1, PrecioUnitario = 0.03m, AlicuotaIva = 21m },
                new PresupuestoItem { Cantidad = 1, PrecioUnitario = 0.03m, AlicuotaIva = 21m }
            }
        };

        Assert.Equal(0.02m, service.CalcularTotales(p).Iva);
    }

    // ---------- Numeracion ----------

    [Fact]
    public async Task Crear_AsignaNumerosSecuenciales()
    {
        var (service, db) = Armar();
        var (clienteId, articuloId) = await SeedBasico(db);

        var primero = await service.CrearAsync(clienteId, 15, UnItem(articuloId));
        var segundo = await service.CrearAsync(clienteId, 15, UnItem(articuloId));

        Assert.Equal(1, primero.Numero);
        Assert.Equal(2, segundo.Numero);
    }

    [Fact]
    public async Task Crear_DespuesDeBorrarUnoDelMedio_NoColisiona()
    {
        var (service, db) = Armar();
        var (clienteId, articuloId) = await SeedBasico(db);

        // Numerar contando filas se rompe al borrar cualquier presupuesto que no sea
        // el ultimo: con 1, 2, 3 y el 1 borrado, la cuenta da 2 y el siguiente
        // reclamaria el numero 3, que ya existe.
        var primero = await service.CrearAsync(clienteId, 15, UnItem(articuloId));
        await service.CrearAsync(clienteId, 15, UnItem(articuloId));
        await service.CrearAsync(clienteId, 15, UnItem(articuloId));

        await service.EliminarAsync(primero.Id);
        var cuarto = await service.CrearAsync(clienteId, 15, UnItem(articuloId));

        Assert.Equal(4, cuarto.Numero);

        var numeros = await db.Presupuestos.Select(p => p.Numero).ToListAsync();
        Assert.Equal(numeros.Count, numeros.Distinct().Count());
    }

    [Fact]
    public async Task Crear_DespuesDeBorrarElUltimo_NoRepiteNingunNumeroVivo()
    {
        var (service, db) = Armar();
        var (clienteId, articuloId) = await SeedBasico(db);

        await service.CrearAsync(clienteId, 15, UnItem(articuloId));
        var segundo = await service.CrearAsync(clienteId, 15, UnItem(articuloId));

        await service.EliminarAsync(segundo.Id);
        var tercero = await service.CrearAsync(clienteId, 15, UnItem(articuloId));

        var numeros = await db.Presupuestos.Select(p => p.Numero).ToListAsync();
        Assert.Equal(numeros.Count, numeros.Distinct().Count());
        Assert.Equal(numeros.Max(), tercero.Numero);
    }

    // ---------- Listado ----------

    [Fact]
    public async Task Listar_IncluyeLosPresupuestosEnBorrador()
    {
        var (service, db) = Armar();
        var (clienteId, articuloId) = await SeedBasico(db);

        var creado = await service.CrearAsync(clienteId, 15, UnItem(articuloId));
        Assert.Equal(EstadoPresupuesto.Borrador, creado.Estado);

        var lista = await service.ListarAsync();

        Assert.Single(lista);
        Assert.Equal(creado.Numero, lista[0].Numero);
    }

    // ---------- Validaciones ----------

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task Crear_ConCantidadInvalida_Lanza(int cantidad)
    {
        var (service, db) = Armar();
        var (clienteId, articuloId) = await SeedBasico(db);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CrearAsync(clienteId, 15, UnItem(articuloId, cantidad)));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public async Task Crear_ConDescuentoFueraDeRango_Lanza(int descuento)
    {
        var (service, db) = Armar();
        var (clienteId, articuloId) = await SeedBasico(db);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CrearAsync(clienteId, 15, UnItem(articuloId, 1, descuento)));
    }

    [Fact]
    public async Task Crear_SinItems_Lanza()
    {
        var (service, db) = Armar();
        var (clienteId, _) = await SeedBasico(db);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CrearAsync(clienteId, 15, new List<PresupuestoItem>()));
    }

    [Fact]
    public async Task Crear_ConValidezInvalida_Lanza()
    {
        var (service, db) = Armar();
        var (clienteId, articuloId) = await SeedBasico(db);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CrearAsync(clienteId, 0, UnItem(articuloId)));
    }

    [Fact]
    public async Task Crear_ConClienteInexistente_Lanza()
    {
        var (service, db) = Armar();
        var (_, articuloId) = await SeedBasico(db);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CrearAsync(999, 15, UnItem(articuloId)));
    }

    [Fact]
    public async Task Crear_ConArticuloInexistente_Lanza()
    {
        var (service, db) = Armar();
        var (clienteId, _) = await SeedBasico(db);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CrearAsync(clienteId, 15, UnItem(999)));
    }

    [Fact]
    public async Task Crear_NormalizaElDescuentoADosDecimales()
    {
        var (service, db) = Armar();
        var (clienteId, articuloId) = await SeedBasico(db, precio: 100m);

        // La columna declara decimal(5,2) y el cliente calcula su total en vivo con dos
        // decimales. Si el backend guardara 33,333 los dos totales no coincidirian.
        var presupuesto = await service.CrearAsync(clienteId, 15, UnItem(articuloId, 3, descuento: 33.333m));

        var item = Assert.Single(presupuesto.Items);
        Assert.Equal(33.33m, item.DescuentoPct);
        Assert.Equal(200.01m, PresupuestoService.SubtotalLinea(item)); // 300 - 33,33%
    }

    // ---------- Snapshot de precio ----------

    [Fact]
    public async Task Crear_CongelaPrecioYAlicuota_AunqueDespuesCambieElArticulo()
    {
        var (service, db) = Armar();
        var (clienteId, articuloId) = await SeedBasico(db, precio: 100m, alicuota: 21m);

        var presupuesto = await service.CrearAsync(clienteId, 15, UnItem(articuloId, 2));

        var articulo = await db.Articulos.FirstAsync(a => a.Id == articuloId);
        articulo.PrecioUnitario = 500m;
        articulo.AlicuotaIva = 10.5m;
        await db.SaveChangesAsync();

        var releido = await service.ObtenerAsync(presupuesto.Id);

        Assert.Equal(100m, releido!.Items[0].PrecioUnitario);
        Assert.Equal(21m, releido.Items[0].AlicuotaIva);
        Assert.Equal(200m, service.CalcularTotales(releido).Subtotal);
    }

    // ---------- Borrado ----------

    [Fact]
    public async Task Eliminar_Inexistente_DevuelveFalse()
    {
        var (service, _) = Armar();

        Assert.False(await service.EliminarAsync(999));
    }

    [Fact]
    public async Task Eliminar_PresupuestoFacturado_LanzaYConservaLaFactura()
    {
        var db = TestDbFactory.Create();
        var numeracion = new NumeracionService(db);
        var service = new PresupuestoService(db, numeracion);
        var facturacion = new FacturacionService(db, service, numeracion);

        var (clienteId, articuloId) = await SeedBasico(db);
        var presupuesto = await service.CrearAsync(clienteId, 15, UnItem(articuloId, 2));
        await facturacion.FacturarAsync(presupuesto.Id);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.EliminarAsync(presupuesto.Id));

        Assert.Equal(1, await db.Facturas.CountAsync());
        Assert.Equal(1, await db.Presupuestos.CountAsync());
    }

    // ---------- Duplicado ----------

    [Fact]
    public async Task Duplicar_TomaNumeroNuevoFechaDeHoyYPrecioActual()
    {
        var (service, db) = Armar();
        var (clienteId, articuloId) = await SeedBasico(db, precio: 100m);

        var original = await service.CrearAsync(clienteId, 15, UnItem(articuloId, 3, descuento: 10m));

        var articulo = await db.Articulos.FirstAsync(a => a.Id == articuloId);
        articulo.PrecioUnitario = 150m;
        await db.SaveChangesAsync();

        var copia = await service.DuplicarAsync(original.Id);

        Assert.NotNull(copia);
        Assert.NotEqual(original.Numero, copia!.Numero);
        Assert.Equal(EstadoPresupuesto.Borrador, copia.Estado);
        Assert.Equal(DateTime.UtcNow.Date, copia.Fecha.Date);
        Assert.Equal(original.ClienteId, copia.ClienteId);
        Assert.Equal(original.ValidezDias, copia.ValidezDias);

        var item = Assert.Single(copia.Items);
        Assert.Equal(150m, item.PrecioUnitario);   // precio refrescado
        Assert.Equal(3, item.Cantidad);            // cantidad conservada
        Assert.Equal(10m, item.DescuentoPct);      // descuento conservado
    }

    [Fact]
    public async Task Duplicar_Inexistente_DevuelveNull()
    {
        var (service, _) = Armar();

        Assert.Null(await service.DuplicarAsync(999));
    }
}
