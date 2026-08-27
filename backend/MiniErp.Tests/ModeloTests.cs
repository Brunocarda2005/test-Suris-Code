using Microsoft.EntityFrameworkCore;
using MiniErp.Core.Models;
using Xunit;

namespace MiniErp.Tests;

/// <summary>
/// El mapeo de EF sostiene tres garantias que no se ven en el codigo de los servicios:
/// la unicidad de los numeros de comprobante, los tokens de concurrencia que impiden
/// perder actualizaciones, y que las fechas vuelvan marcadas como UTC.
/// </summary>
public class ModeloTests
{
    [Theory]
    [InlineData(typeof(Presupuesto))]
    [InlineData(typeof(Factura))]
    public void Numero_TieneIndiceUnico(Type entidad)
    {
        var db = TestDbFactory.Create();

        var indice = db.Model
            .FindEntityType(entidad)!
            .GetIndexes()
            .SingleOrDefault(i => i.Properties.Count == 1 && i.Properties[0].Name == "Numero");

        Assert.NotNull(indice);
        Assert.True(indice!.IsUnique, $"El indice sobre {entidad.Name}.Numero deberia ser unico.");
    }

    [Fact]
    public void EstadoDelPresupuesto_EsTokenDeConcurrencia()
    {
        var db = TestDbFactory.Create();

        var propiedad = db.Model
            .FindEntityType(typeof(Presupuesto))!
            .FindProperty(nameof(Presupuesto.Estado))!;

        Assert.True(propiedad.IsConcurrencyToken,
            "Sin esto, dos facturaciones simultaneas del mismo presupuesto emiten dos facturas.");
    }

    [Fact]
    public void StockDelArticulo_EsTokenDeConcurrencia()
    {
        var db = TestDbFactory.Create();

        var propiedad = db.Model
            .FindEntityType(typeof(Articulo))!
            .FindProperty(nameof(Articulo.StockActual))!;

        Assert.True(propiedad.IsConcurrencyToken,
            "Sin esto, dos facturaciones simultaneas pierden uno de los dos descuentos de stock.");
    }

    [Fact]
    public async Task LasFechas_VuelvenMarcadasComoUtc()
    {
        var db = TestDbFactory.Create();

        var cliente = new Cliente { RazonSocial = "Cliente Test", Cuit = "20-00000000-0" };
        db.Clientes.Add(cliente);
        await db.SaveChangesAsync();

        db.Presupuestos.Add(new Presupuesto
        {
            Numero = 1,
            Fecha = DateTime.UtcNow,
            ClienteId = cliente.Id,
            ValidezDias = 15,
            Estado = EstadoPresupuesto.Borrador
        });
        await db.SaveChangesAsync();

        // Sin el converter, SQLite devuelve Kind = Unspecified y el JSON sale sin la Z.
        var leido = await db.Presupuestos.AsNoTracking().SingleAsync();
        Assert.Equal(DateTimeKind.Utc, leido.Fecha.Kind);
    }
}
