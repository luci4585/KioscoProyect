namespace Kiosco.Domain.Entities;

public class Proveedor : BaseEntity
{
    public string RazonSocial { get; set; } = string.Empty;
    public string? Cuit { get; set; }
    public string? Telefono { get; set; }
    public string? Email { get; set; }
    public string? Direccion { get; set; }
    public ICollection<IngresoMercaderia> IngresosMercaderia { get; set; } = new List<IngresoMercaderia>();

    // Pagos registrados contra este proveedor (cuenta corriente).
    public ICollection<PagoProveedor> Pagos { get; set; } = new List<PagoProveedor>();

    // Relación N:M producto ↔ proveedor: la unión lleva el precio de compra
    // pactado con cada producto (tabla "ProductoProveedor").
    public ICollection<ProductoProveedor> ProductoProveedores { get; set; } = new List<ProductoProveedor>();
}
