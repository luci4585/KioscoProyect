namespace Kiosco.Domain.Entities;

public class Producto : BaseEntity
{
    public string Nombre { get; set; } = string.Empty;
    public string? Descripcion { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public int RubroId { get; set; }
    public Rubro Rubro { get; set; } = null!;
    public decimal PrecioVenta { get; set; }

    /// <summary>
    /// Costo de REFERENCIA VIGENTE (se edita a mano en el formulario del
    /// producto) y alimenta el informe de ganancia (RF-065: costo de lo
    /// vendido = cantidad × costo actual). NO es el último costo de
    /// adquisición: el costo real de cada compra se guarda en
    /// <see cref="DetalleIngresoMercaderia.CostoUnitario"/> y el precio
    /// pactado con cada proveedor en <see cref="ProductoProveedor.PrecioCompra"/>.
    /// Definición documentada en scripts/INVENTARIO_INICIAL.md.
    /// </summary>
    public decimal Costo { get; set; }
    public int StockMinimo { get; set; }
    public string? ImagenUrl { get; set; }
    public Stock Stock { get; set; } = null!;
    public ICollection<DetalleVenta> DetallesVenta { get; set; } = new List<DetalleVenta>();
    public ICollection<DetalleIngresoMercaderia> DetallesIngreso { get; set; } = new List<DetalleIngresoMercaderia>();

    // Relación N:M producto ↔ proveedor: la unión lleva el precio de compra
    // pactado con cada proveedor (tabla "ProductoProveedor").
    public ICollection<ProductoProveedor> ProductoProveedores { get; set; } = new List<ProductoProveedor>();
}
