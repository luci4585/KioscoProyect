using System.Text.Json.Serialization;

namespace Kiosco.Application.DTOs;

public class ProductoDto
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? Descripcion { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public int RubroId { get; set; }
    public string RubroNombre { get; set; } = string.Empty;
    public decimal PrecioVenta { get; set; }
    public decimal Costo { get; set; }
    public int StockActual { get; set; }
    public int StockMinimo { get; set; }

    /// <summary>
    /// Estado activo/inactivo. Se omite de la respuesta cuando el consultor
    /// no debe verlo (Empleado), sin alterar los datos de los demás roles.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Activo { get; set; }

    // Relación N:M producto ↔ proveedor (tabla "ProductoProveedor") con el
    // precio de compra pactado por proveedor. PrecioCompra null = vacío.
    public List<ProveedorPrecioDto> ProveedorPrecios { get; set; } = new();
}

/// <summary>
/// Asociación producto ↔ proveedor con su precio de compra.
/// <c>PrecioCompra</c> nullable: vacío = sin precio cargado (se usa el costo
/// del producto). Un 0 no es un precio válido.
/// </summary>
public class ProveedorPrecioDto
{
    public int ProveedorId { get; set; }
    public decimal? PrecioCompra { get; set; }
}

public class ProductoCreateDto
{
    public string Nombre { get; set; } = string.Empty;
    public string? Descripcion { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public int RubroId { get; set; }
    public decimal PrecioVenta { get; set; }
    public decimal Costo { get; set; }
    public int StockMinimo { get; set; }

    // Proveedores que ofrecen el producto y su precio de compra. Opcional:
    // vacío = sin asociar todavía.
    public List<ProveedorPrecioDto> ProveedorPrecios { get; set; } = new();
}

public class ProductoUpdateDto
{
    public string Nombre { get; set; } = string.Empty;
    public string? Descripcion { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public int RubroId { get; set; }
    public decimal PrecioVenta { get; set; }
    public decimal Costo { get; set; }
    public int StockMinimo { get; set; }

    // Relación N:M. null = la colección NO vino en la petición: se conservan
    // las relaciones existentes (no es una orden de borrar). Una lista, aunque
    // esté vacía, sí reemplaza la colección completa.
    public List<ProveedorPrecioDto>? ProveedorPrecios { get; set; }
}
