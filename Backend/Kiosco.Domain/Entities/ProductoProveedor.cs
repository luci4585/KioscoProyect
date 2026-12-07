namespace Kiosco.Domain.Entities;

/// <summary>
/// Entidad de unión producto ↔ proveedor (tabla <c>kiosco_schema."ProductoProveedor"</c>).
/// Conserva los nombres de columna originales (<c>ProductosId</c>,
/// <c>ProveedoresId</c>) para no requerir cambios sobre la tabla ya creada.
/// </summary>
/// <remarks>
/// <c>PrecioCompra</c> es el precio de compra pactado con ese proveedor:
/// nullable → vacío = sin precio cargado (el consumidor cae al
/// <see cref="Producto.Costo"/>). Un 0 <b>no</b> es un precio válido.
/// </remarks>
public class ProductoProveedor
{
    public int ProductosId { get; set; }
    public Producto Producto { get; set; } = null!;

    public int ProveedoresId { get; set; }
    public Proveedor Proveedor { get; set; } = null!;

    public decimal? PrecioCompra { get; set; }
}
