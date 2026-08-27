using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniErp.Core.Data;

namespace MiniErp.Core.Services;

/// <summary>
/// Numeracion de comprobantes.
///
/// Leer el maximo y sumar uno no es atomico: dos altas concurrentes pueden tomar el
/// mismo numero. El indice unico sobre Numero (ver AppDbContext) impide que se dupliquen,
/// y quien pierde la carrera reintenta con un numero nuevo (ver ReintentarPorNumeroAsync).
///
/// La solucion definitiva sigue siendo una tabla de contadores con bloqueo o una secuencia
/// del motor, que evitaria la carrera en vez de resolverla despues.
/// </summary>
public class NumeracionService
{
    private readonly AppDbContext _db;

    public NumeracionService(AppDbContext db) => _db = db;

    public async Task<int> ProximoNumeroPresupuestoAsync()
    {
        // Sobre el maximo, no sobre la cantidad: contar filas repite numeros apenas
        // se borra un presupuesto.
        var max = await _db.Presupuestos.MaxAsync(p => (int?)p.Numero) ?? 0;
        return max + 1;
    }

    public async Task<int> ProximoNumeroFacturaAsync()
    {
        var max = await _db.Facturas.MaxAsync(f => (int?)f.Numero) ?? 0;
        return max + 1;
    }

    /// <summary>Cuantas veces se reintenta antes de rendirse ante la concurrencia.</summary>
    public const int MaxIntentos = 5;

    /// <summary>
    /// SQLite Error 19 es la violacion de una restriccion; con el indice unico sobre
    /// Numero, es la forma en que la base frena a dos altas que tomaron el mismo maximo.
    /// </summary>
    public static bool EsColisionDeNumero(DbUpdateException ex)
        => ex.InnerException is SqliteException { SqliteErrorCode: 19 };

    /// <summary>
    /// Guarda reasignando el numero de comprobante mientras otro proceso gane la carrera.
    /// Un SaveChanges fallido no confirma nada, asi que reintentar con un numero nuevo es
    /// seguro: los cambios pendientes siguen en el contexto.
    /// </summary>
    /// <param name="asignarNumero">Toma el proximo numero y lo escribe en la entidad.</param>
    /// <param name="guardar">Persiste los cambios pendientes.</param>
    /// <exception cref="InvalidOperationException">Si se agotan los reintentos.</exception>
    public static async Task ReintentarPorNumeroAsync(Func<Task> asignarNumero, Func<Task> guardar)
    {
        for (var intento = 1; ; intento++)
        {
            await asignarNumero();

            try
            {
                await guardar();
                return;
            }
            catch (DbUpdateException ex) when (EsColisionDeNumero(ex) && intento < MaxIntentos)
            {
                // Otro proceso tomo el mismo numero primero: se recalcula y se reintenta.
            }
            catch (DbUpdateException ex) when (EsColisionDeNumero(ex))
            {
                throw new InvalidOperationException(
                    "No se pudo asignar un numero de comprobante por concurrencia. Volve a intentar.", ex);
            }
        }
    }
}
