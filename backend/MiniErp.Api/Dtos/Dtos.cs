using System.ComponentModel.DataAnnotations;

namespace MiniErp.Api.Dtos;

// ---- Requests ----
// Las anotaciones las valida [ApiController] antes de entrar al metodo. Las reglas
// que dependen de la base (que el cliente o el articulo existan) viven en el servicio.

public record CrearPresupuestoItemDto(
    [property: Range(1, int.MaxValue, ErrorMessage = "El articulo es obligatorio.")]
    int ArticuloId,

    [property: Range(1, int.MaxValue, ErrorMessage = "La cantidad debe ser mayor a cero.")]
    int Cantidad,

    [property: Range(0, 100, ErrorMessage = "El descuento debe estar entre 0 y 100.")]
    decimal DescuentoPct);

public record CrearPresupuestoRequest(
    [property: Range(1, int.MaxValue, ErrorMessage = "El cliente es obligatorio.")]
    int ClienteId,

    [property: Range(1, 3650, ErrorMessage = "La validez debe ser de al menos un dia.")]
    int ValidezDias,

    [property: Required(ErrorMessage = "El presupuesto debe tener al menos un item.")]
    [property: MinLength(1, ErrorMessage = "El presupuesto debe tener al menos un item.")]
    List<CrearPresupuestoItemDto> Items);

// ---- Responses ----
public record ArticuloDto(
    int Id,
    string Codigo,
    string Descripcion,
    decimal PrecioUnitario,
    int StockActual,
    decimal AlicuotaIva);

public record PresupuestoItemDto(
    int ArticuloId,
    string ArticuloCodigo,
    string ArticuloDescripcion,
    int Cantidad,
    decimal PrecioUnitario,
    decimal DescuentoPct,
    decimal AlicuotaIva,
    decimal SubtotalLinea,
    decimal IvaLinea);

public record PresupuestoDto(
    int Id,
    int Numero,
    DateTime Fecha,
    int ClienteId,
    string ClienteRazonSocial,
    string Estado,
    int ValidezDias,
    List<PresupuestoItemDto> Items,
    decimal Subtotal,
    decimal Iva,
    decimal Total);

public record FacturaDto(
    int Id,
    int Numero,
    DateTime Fecha,
    int PresupuestoId,
    decimal Subtotal,
    decimal Iva,
    decimal Total);

public record ClienteDto(
    int Id,
    string RazonSocial,
    string Cuit,
    string CondicionIva);
