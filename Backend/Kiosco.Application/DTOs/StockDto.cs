namespace Kiosco.Application.DTOs;

public class StockDto
{
    public int Id { get; set; }
    public int ProductoId { get; set; }
    public string ProductoNombre { get; set; } = string.Empty;
    public string ProductoCodigo { get; set; } = string.Empty;
    public int Cantidad { get; set; }
    public int StockMinimo { get; set; }
    public bool StockBajo { get; set; }
}

/// <summary>Movimiento manual de stock: ingreso (RF-022) o egreso (RF-023).</summary>
public class StockMovimientoDto
{
    public int ProductoId { get; set; }
    public int Cantidad { get; set; }
}

/// <summary>
/// Fila del historial de movimientos de stock: producto, tipo (suma o resta),
/// cantidad, fecha, operación de origen y referencia al registro relacionado.
/// </summary>
public class MovimientoStockDto
{
    public int Id { get; set; }
    public int ProductoId { get; set; }
    public string ProductoNombre { get; set; } = string.Empty;
    /// <summary>"Ingreso" suma; "Egreso" resta.</summary>
    public string TipoMovimiento { get; set; } = string.Empty;
    public int Cantidad { get; set; }
    public DateTime Fecha { get; set; }
    /// <summary>"Apertura", "Compra", "Venta", "AnulacionCompra", "AnulacionVenta", "Ajuste".</summary>
    public string Origen { get; set; } = string.Empty;
    /// <summary>Id del registro de origen (venta, compra…); null si no aplica.</summary>
    public int? OrigenId { get; set; }
    public string? UsuarioNombre { get; set; }
}
