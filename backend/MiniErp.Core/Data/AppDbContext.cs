using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using MiniErp.Core.Models;

namespace MiniErp.Core.Data;

/// <summary>
/// SQLite no tiene tipo fecha nativo: EF guarda texto y al leer devuelve DateTime con
/// Kind = Unspecified. Sin esto, el JSON de la API sale sin offset y el navegador lo
/// interpreta como hora local, corriendo fechas y vencimientos.
/// </summary>
public class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
{
    public UtcDateTimeConverter()
        : base(
            v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
    { }
}

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Articulo> Articulos => Set<Articulo>();
    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<Presupuesto> Presupuestos => Set<Presupuesto>();
    public DbSet<PresupuestoItem> PresupuestoItems => Set<PresupuestoItem>();
    public DbSet<Factura> Facturas => Set<Factura>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Todas las fechas del dominio se guardan y se leen en UTC.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Los numeros de comprobante son secuenciales y no se repiten: el indice unico
        // es la red de contencion frente a dos altas concurrentes.
        modelBuilder.Entity<Presupuesto>().HasIndex(p => p.Numero).IsUnique();
        modelBuilder.Entity<Factura>().HasIndex(f => f.Numero).IsUnique();

        // Concurrencia optimista. EF incluye el valor original de estas columnas en el
        // WHERE del UPDATE: si otro proceso las cambio mientras tanto, el UPDATE afecta
        // cero filas y EF lanza DbUpdateConcurrencyException en vez de pisar el dato.
        //
        // Estado frena que un presupuesto se facture dos veces en paralelo; StockActual
        // frena que dos facturaciones simultaneas pierdan uno de los dos descuentos.
        modelBuilder.Entity<Presupuesto>().Property(p => p.Estado).IsConcurrencyToken();
        modelBuilder.Entity<Articulo>().Property(a => a.StockActual).IsConcurrencyToken();

        modelBuilder.Entity<Articulo>().Property(a => a.PrecioUnitario).HasColumnType("decimal(18,2)");
        modelBuilder.Entity<Articulo>().Property(a => a.AlicuotaIva).HasColumnType("decimal(5,2)");

        modelBuilder.Entity<PresupuestoItem>().Property(i => i.PrecioUnitario).HasColumnType("decimal(18,2)");
        modelBuilder.Entity<PresupuestoItem>().Property(i => i.DescuentoPct).HasColumnType("decimal(5,2)");
        modelBuilder.Entity<PresupuestoItem>().Property(i => i.AlicuotaIva).HasColumnType("decimal(5,2)");

        modelBuilder.Entity<Factura>().Property(f => f.Subtotal).HasColumnType("decimal(18,2)");
        modelBuilder.Entity<Factura>().Property(f => f.Iva).HasColumnType("decimal(18,2)");
        modelBuilder.Entity<Factura>().Property(f => f.Total).HasColumnType("decimal(18,2)");
    }
}
