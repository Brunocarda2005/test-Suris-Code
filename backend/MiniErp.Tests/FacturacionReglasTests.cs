using Microsoft.EntityFrameworkCore;
using MiniErp.Core.Data;
using MiniErp.Core.Models;
using MiniErp.Core.Services;
using Xunit;

namespace MiniErp.Tests;

/// <summary>
/// Reglas de facturacion que la suite original no cubria: vigencia, estados que no
/// se pueden facturar, articulos repetidos en varias lineas y congelado de totales.
/// </summary>
public class FacturacionReglasTests
{
    private static (FacturacionService facturacion, PresupuestoService presupuestos, AppDbContext db) Armar()
    {
        var db = TestDbFactory.Create();
        var numeracion = new NumeracionService(db);
        var presupuestos = new PresupuestoService(db, numeracion);
        return (new FacturacionService(db, presupuestos, numeracion), presupuestos, db);
    }

    /// <summary>
    /// Inserta el presupuesto directamente para poder fijar fecha y estado, que
    /// CrearAsync no permite elegir.
    /// </summary>
    private static async Task<Presupuesto> SeedPresupuesto(
        AppDbContext db,
        int stock = 100,
        int cantidad = 2,
        decimal precio = 100m,
        decimal alicuota = 21m,
        int validezDias = 30,
        DateTime? fecha = null,
        EstadoPresupuesto estado = EstadoPresupuesto.Aprobado,
        int lineas = 1)
    {
        var articulo = new Articulo
        {
            Codigo = "A1",
            Descripcion = "Articulo",
            PrecioUnitario = precio,
            StockActual = stock,
            AlicuotaIva = alicuota
        };
        var cliente = new Cliente
        {
            RazonSocial = "Cliente Test",
            Cuit = "20-00000000-0",
            CondicionIva = CondicionIva.ResponsableInscripto
        };

        db.Articulos.Add(articulo);
        db.Clientes.Add(cliente);
        await db.SaveChangesAsync();

        var presupuesto = new Presupuesto
        {
            Numero = 1,
            Fecha = fecha ?? DateTime.UtcNow,
            ClienteId = cliente.Id,
            ValidezDias = validezDias,
            Estado = estado,
            Items = Enumerable.Range(0, lineas)
                .Select(_ => new PresupuestoItem
                {
                    ArticuloId = articulo.Id,
                    Cantidad = cantidad,
                    PrecioUnitario = precio,
                    AlicuotaIva = alicuota
                })
                .ToList()
        };

        db.Presupuestos.Add(presupuesto);
        await db.SaveChangesAsync();

        return presupuesto;
    }

    [Fact]
    public async Task Facturar_PresupuestoVencido_LanzaYNoMueveStock()
    {
        var (facturacion, _, db) = Armar();
        var presupuesto = await SeedPresupuesto(
            db, stock: 50, cantidad: 2, validezDias: 15, fecha: DateTime.UtcNow.AddDays(-20));

        await Assert.ThrowsAsync<InvalidOperationException>(() => facturacion.FacturarAsync(presupuesto.Id));

        Assert.Equal(50, (await db.Articulos.FirstAsync()).StockActual);
        Assert.Empty(db.Facturas);
    }

    [Fact]
    public async Task Facturar_EnElUltimoDiaDeVigencia_Funciona()
    {
        var (facturacion, _, db) = Armar();
        var presupuesto = await SeedPresupuesto(
            db, stock: 50, cantidad: 2, validezDias: 15, fecha: DateTime.UtcNow.AddDays(-14));

        var factura = await facturacion.FacturarAsync(presupuesto.Id);

        Assert.True(factura.Total > 0);
        Assert.Equal(48, (await db.Articulos.FirstAsync()).StockActual);
    }

    [Fact]
    public async Task Facturar_PresupuestoRechazado_Lanza()
    {
        var (facturacion, _, db) = Armar();
        var presupuesto = await SeedPresupuesto(db, estado: EstadoPresupuesto.Rechazado);

        await Assert.ThrowsAsync<InvalidOperationException>(() => facturacion.FacturarAsync(presupuesto.Id));
    }

    [Fact]
    public async Task Facturar_PresupuestoInexistente_Lanza()
    {
        var (facturacion, _, _) = Armar();

        await Assert.ThrowsAsync<InvalidOperationException>(() => facturacion.FacturarAsync(999));
    }

    [Fact]
    public async Task Facturar_MismoArticuloEnDosLineas_ValidaElStockTotal()
    {
        var (facturacion, _, db) = Armar();
        // Dos lineas de 2 unidades contra un stock de 3: cada linea sola entraria,
        // pero el total requerido (4) no.
        var presupuesto = await SeedPresupuesto(db, stock: 3, cantidad: 2, lineas: 2);

        await Assert.ThrowsAsync<InvalidOperationException>(() => facturacion.FacturarAsync(presupuesto.Id));

        Assert.Equal(3, (await db.Articulos.FirstAsync()).StockActual);
    }

    [Fact]
    public async Task Facturar_MismoArticuloEnDosLineas_DescuentaLaSuma()
    {
        var (facturacion, _, db) = Armar();
        var presupuesto = await SeedPresupuesto(db, stock: 10, cantidad: 2, lineas: 2);

        await facturacion.FacturarAsync(presupuesto.Id);

        Assert.Equal(6, (await db.Articulos.FirstAsync()).StockActual);
    }

    [Fact]
    public async Task Facturar_CongelaLosTotalesDelPresupuesto()
    {
        var (facturacion, presupuestos, db) = Armar();
        var presupuesto = await SeedPresupuesto(db, stock: 50, cantidad: 2, precio: 100m, alicuota: 21m);

        var esperados = presupuestos.CalcularTotales(presupuesto);
        var factura = await facturacion.FacturarAsync(presupuesto.Id);

        Assert.Equal(esperados.Subtotal, factura.Subtotal);
        Assert.Equal(esperados.Iva, factura.Iva);
        Assert.Equal(esperados.Total, factura.Total);
        Assert.Equal(200m, factura.Subtotal);
        Assert.Equal(42m, factura.Iva);
        Assert.Equal(242m, factura.Total);
    }

    [Fact]
    public async Task Facturar_NumeraLasFacturasSecuencialmente()
    {
        var (facturacion, _, db) = Armar();
        var primero = await SeedPresupuesto(db, stock: 50, cantidad: 1);

        var segundo = new Presupuesto
        {
            Numero = 2,
            Fecha = DateTime.UtcNow,
            ClienteId = primero.ClienteId,
            ValidezDias = 30,
            Estado = EstadoPresupuesto.Aprobado,
            Items = new()
            {
                new PresupuestoItem
                {
                    ArticuloId = primero.Items[0].ArticuloId,
                    Cantidad = 1,
                    PrecioUnitario = 100m,
                    AlicuotaIva = 21m
                }
            }
        };
        db.Presupuestos.Add(segundo);
        await db.SaveChangesAsync();

        Assert.Equal(1, (await facturacion.FacturarAsync(primero.Id)).Numero);
        Assert.Equal(2, (await facturacion.FacturarAsync(segundo.Id)).Numero);
    }
}
