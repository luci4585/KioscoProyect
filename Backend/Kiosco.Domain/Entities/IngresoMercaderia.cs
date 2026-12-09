namespace Kiosco.Domain.Entities;

public class IngresoMercaderia : BaseEntity
{
    public DateTime Fecha { get; set; }
    public int ProveedorId { get; set; }
    public Proveedor Proveedor { get; set; } = null!;
    public string? Observaciones { get; set; }
    public ICollection<DetalleIngresoMercaderia> Detalles { get; set; } = new List<DetalleIngresoMercaderia>();

    // Aplicaciones de pagos de proveedor contra esta compra (cuenta corriente).
    public ICollection<PagoProveedorAplicacion> Aplicaciones { get; set; } = new List<PagoProveedorAplicacion>();

    // ── Anulación (Etapa 5) ─────────────────────────────────────────────
    // No se reutiliza `Activo`: es el flag genérico de baja lógica que los
    // repositorios no filtran y que no representa una compra anulada.

    /// <summary>
    /// Compra anulada. Se conserva íntegra (datos, detalles y aplicaciones);
    /// sólo deja de computar en la deuda y se revierte su stock.
    /// </summary>
    public bool Anulada { get; set; }

    /// <summary>Fecha (UTC) de la anulación; null mientras esté vigente.</summary>
    public DateTime? FechaAnulacion { get; set; }

    /// <summary>Motivo opcional informado al anular.</summary>
    public string? MotivoAnulacion { get; set; }
}
