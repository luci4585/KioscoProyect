namespace Kiosco.Domain.Entities;

/// <summary>
/// Historial de movimientos de stock (trazabilidad).
///
/// Cada fila registra UN cambio de cantidad de un producto: quién/cuándó
/// (si el sistema dispone de usuario), de qué tipo, y la operación de origen
/// que lo provocó. Es HISTORIAL: nunca se modifica ni se elimina desde la
/// aplicación; las anulaciones generan una fila compensadora, no borran la
/// original.
///
/// Reconstrucción: cantidad de stock = Σ(Ingresos) − Σ(Egresos) de las filas
/// del producto (el inventario de apertura se registra como origen
/// "Apertura").
/// </summary>
public class MovimientoStock : BaseEntity
{
    public int ProductoId { get; set; }
    public Producto Producto { get; set; } = null!;

    /// <summary>"Ingreso" suma unidades; "Egreso" las resta.</summary>
    public string TipoMovimiento { get; set; } = string.Empty;

    /// <summary>Cantidad en unidades positivas (el signo lo da el tipo).</summary>
    public int Cantidad { get; set; }

    /// <summary>Instante (UTC) en que la cantidad cambió.</summary>
    public DateTime Fecha { get; set; }

    /// <summary>
    /// Operación de origen: "Apertura", "Compra", "Venta", "AnulacionCompra",
    /// "AnulacionVenta" o "Ajuste" (movimiento manual desde la pantalla stock).
    /// </summary>
    public string Origen { get; set; } = string.Empty;

    /// <summary>
    /// Id del registro que originó el movimiento (venta, compra…). Null en
    /// aperturas y ajustes sin referencia.
    /// </summary>
    public int? OrigenId { get; set; }

    /// <summary>Usuario responsable cuando el flujo lo conoce (ventas, ajustes).</summary>
    public int? UsuarioId { get; set; }
    public Usuario? Usuario { get; set; }
}
