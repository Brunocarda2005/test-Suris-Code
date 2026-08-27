using MiniErp.Core.Data;
using MiniErp.Core.Models;
using MiniErp.Core.Services;
using Xunit;

namespace MiniErp.Tests;

/// <summary>Reporte de articulos mas facturados.</summary>
public class ReportesServiceTests
{
    private record Contexto(
        AppDbContext Db,
        PresupuestoService Presupuestos,
        FacturacionService Facturacion,
        ReportesService Reportes,
        int ClienteId);

    private static async Task<Contexto> Armar()
    {
        var db = TestDbFactory.Create();
        var numeracion = new NumeracionService(db);
        var presupuestos = new PresupuestoService(db, numeracion);

        var cliente = new Cliente
        {
            RazonSocial = "Cliente Test",
            Cuit = "20-00000000-0",
            CondicionIva = CondicionIva.ResponsableInscripto
        };
        db.Clientes.Add(cliente);

        db.Articulos.AddRange(
            new Articulo { Codigo = "A1", Descripcion = "Caro", PrecioUnitario = 1000m, StockActual = 100, AlicuotaIva = 21m },
            new Articulo { Codigo = "A2", Descripcion = "Barato", PrecioUnitario = 100m, StockActual = 100, AlicuotaIva = 10.5m },
            new Articulo { Codigo = "A3", Descripcion = "Nunca facturado", PrecioUnitario = 500m, StockActual = 100, AlicuotaIva = 21m });

        await db.SaveChangesAsync();

        return new Contexto(
            db,
            presupuestos,
            new FacturacionService(db, presupuestos, numeracion),
            new ReportesService(db),
            cliente.Id);
    }

    private static async Task Facturar(Contexto c, string codigo, int cantidad)
    {
        var articulo = c.Db.Articulos.First(a => a.Codigo == codigo);

        var presupuesto = await c.Presupuestos.CrearAsync(c.ClienteId, 30, new List<PresupuestoItem>
        {
            new() { ArticuloId = articulo.Id, Cantidad = cantidad, DescuentoPct = 0m }
        });

        await c.Facturacion.FacturarAsync(presupuesto.Id);
    }

    [Fact]
    public async Task TopArticulos_OrdenaPorMontoYExcluyeLoNoFacturado()
    {
        var c = await Armar();
        await Facturar(c, "A2", 5);   // 500 netos
        await Facturar(c, "A1", 2);   // 2000 netos

        var hoy = DateTime.UtcNow.Date;
        var top = await c.Reportes.TopArticulosAsync(hoy, hoy, 10);

        Assert.Equal(2, top.Count);

        Assert.Equal("A1", top[0].Codigo);
        Assert.Equal(2, top[0].CantidadFacturada);
        Assert.Equal(2000m, top[0].MontoNeto);
        Assert.Equal(420m, top[0].MontoIva);
        Assert.Equal(2420m, top[0].MontoTotal);

        Assert.Equal("A2", top[1].Codigo);
        Assert.Equal(500m, top[1].MontoNeto);
        Assert.Equal(52.50m, top[1].MontoIva);

        Assert.DoesNotContain(top, a => a.Codigo == "A3");
    }

    [Fact]
    public async Task TopArticulos_AcumulaVariasFacturasDelMismoArticulo()
    {
        var c = await Armar();
        await Facturar(c, "A1", 2);
        await Facturar(c, "A1", 3);

        var hoy = DateTime.UtcNow.Date;
        var top = await c.Reportes.TopArticulosAsync(hoy, hoy, 10);

        var fila = Assert.Single(top);
        Assert.Equal(5, fila.CantidadFacturada);
        Assert.Equal(5000m, fila.MontoNeto);
    }

    [Fact]
    public async Task TopArticulos_RespetaElLimite()
    {
        var c = await Armar();
        await Facturar(c, "A1", 1);
        await Facturar(c, "A2", 1);

        var hoy = DateTime.UtcNow.Date;
        var top = await c.Reportes.TopArticulosAsync(hoy, hoy, 1);

        Assert.Single(top);
        Assert.Equal("A1", top[0].Codigo);
    }

    [Fact]
    public async Task TopArticulos_FueraDelRango_DevuelveVacio()
    {
        var c = await Armar();
        await Facturar(c, "A1", 1);

        var top = await c.Reportes.TopArticulosAsync(
            DateTime.UtcNow.Date.AddDays(-10), DateTime.UtcNow.Date.AddDays(-5), 10);

        Assert.Empty(top);
    }

    [Fact]
    public async Task TopArticulos_ConRangoInvertido_Lanza()
    {
        var c = await Armar();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => c.Reportes.TopArticulosAsync(DateTime.UtcNow.Date, DateTime.UtcNow.Date.AddDays(-1), 5));
    }

    [Fact]
    public async Task TopArticulos_ConTopInvalido_Lanza()
    {
        var c = await Armar();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => c.Reportes.TopArticulosAsync(DateTime.UtcNow.Date, DateTime.UtcNow.Date, 0));
    }
}
