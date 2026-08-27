using Microsoft.EntityFrameworkCore;
using MiniErp.Core.Data;

namespace MiniErp.Core.Services;

/// <summary>
/// Numeracion de comprobantes.
///
/// Limitacion conocida: leer el maximo y sumar uno no es atomico, asi que dos altas
/// concurrentes podrian tomar el mismo numero. Con SQLite y un unico proceso no se
/// manifiesta; el indice unico sobre Numero (ver AppDbContext) hace que, de ocurrir,
/// la segunda alta falle en lugar de duplicar. La solucion definitiva es una tabla de
/// contadores con bloqueo o una secuencia del motor.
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
}
