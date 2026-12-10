namespace Kiosco.Domain.Entities;

/// <summary>
/// Pago a un proveedor (cuenta corriente).
///
/// Un pago de origen <see cref="OrigenPago.Sistema"/> genera UN movimiento de
/// caja (egreso) — <see cref="MovimientoCajaId"/> es único — y puede aplicarse
/// a cualquier compra del proveedor. Un pago de origen
/// <see cref="OrigenPago.Historico"/> (realizado antes de usar el sistema) NO
/// genera caja y sólo puede aplicarse a compras históricas.
///
/// Un pago puede aplicarse a una o varias compras a través de
/// <see cref="PagoProveedorAplicacion"/>.
/// </summary>
/// <remarks>
/// El pago nunca toca stock: sólo registra dinero que sale de caja (o que ya
/// salió antes de usar el sistema).
/// </remarks>
public class PagoProveedor : BaseEntity
{
    public DateTime Fecha { get; set; }
    public int ProveedorId { get; set; }
    public Proveedor Proveedor { get; set; } = null!;

    public decimal Monto { get; set; }

    /// <summary>
    /// Egreso de caja que representa este pago (1 a 1, índice único).
    /// Null cuando el pago es de origen histórico: no hay caja que referenciar.
    /// </summary>
    public int? MovimientoCajaId { get; set; }
    public MovimientoCaja? MovimientoCaja { get; set; }

    /// <summary>Ver <see cref="OrigenPago"/>: 0 = Sistema, 1 = Histórico.</summary>
    public int Origen { get; set; } = OrigenPago.Sistema;

    public int UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;

    public string? Referencia { get; set; }
    public string? Observaciones { get; set; }

    /// <summary>
    /// Clave de idempotencia generada por el cliente: se mantiene igual en
    /// los reintentos de la misma operación y es distinta en operaciones
    /// nuevas. El índice único parcial persistido impide que un reintento
    /// cree un segundo pago ni un segundo egreso de caja.
    /// </summary>
    public string? IdempotenciaClave { get; set; }

    // ── Reversión controlada (no borra el pago: lo marca) ─────────────────────

    /// <summary>
    /// Pago revertido: se conserva íntegro (importe, referencia, aplicaciones)
    /// pero deja de computar en saldos y crédito; su egreso de caja se
    /// compensa con un ingreso identificado como "Reversión pago #Id".
    /// </summary>
    public bool Revertida { get; set; }

    /// <summary>Instante (UTC) de la reversión; null mientras esté vigente.</summary>
    public DateTime? FechaReversion { get; set; }

    /// <summary>Motivo opcional informado al revertir.</summary>
    public string? MotivoReversion { get; set; }

    public ICollection<PagoProveedorAplicacion> Aplicaciones { get; set; } = new List<PagoProveedorAplicacion>();
}

/// <summary>
/// Origen de un pago a proveedor (persistido como smallint). No se guarda
/// como enum para mantener el modelo simple y compatible con los datos
/// existentes, que quedan todos en <see cref="Sistema"/>.
/// </summary>
public static class OrigenPago
{
    /// <summary>Pago registrado desde el sistema: genera un egreso de caja.</summary>
    public const int Sistema = 0;

    /// <summary>
    /// Pago realizado antes de usar el sistema: no genera movimientos de caja
    /// y sólo puede aplicarse a compras históricas.
    /// </summary>
    public const int Historico = 1;
}
