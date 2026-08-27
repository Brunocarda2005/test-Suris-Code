using Microsoft.AspNetCore.Mvc;
using MiniErp.Core.Services;

namespace MiniErp.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ReportesController : ControllerBase
{
    private readonly ReportesService _reportes;

    public ReportesController(ReportesService reportes) => _reportes = reportes;

    /// <summary>
    /// GET /api/reportes/top-articulos?desde=2026-01-01&amp;hasta=2026-12-31&amp;top=5
    /// Sin parametros toma los ultimos 30 dias y los 5 primeros articulos.
    /// </summary>
    [HttpGet("top-articulos")]
    public async Task<ActionResult<List<TopArticulo>>> TopArticulos(
        [FromQuery] DateTime? desde,
        [FromQuery] DateTime? hasta,
        [FromQuery] int top = 5)
    {
        var hastaFinal = hasta ?? DateTime.UtcNow.Date;
        var desdeFinal = desde ?? hastaFinal.AddDays(-30);

        try
        {
            return Ok(await _reportes.TopArticulosAsync(desdeFinal, hastaFinal, top));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }
}
