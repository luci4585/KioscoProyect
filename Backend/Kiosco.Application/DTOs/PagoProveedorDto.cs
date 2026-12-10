using Kiosco.Domain.Entities;

namespace Kiosco.Application.DTOs;

/// <summary>Estados derivados de la cuenta corriente (nunca se guardan).</summary>
public static class CuentaCorrienteEstados
{
    // Compras
    public const string SinInformacion = "sin información de pago";
    public const string Pendiente = "pendiente";
    public const string Parcial = "parcial";
    public const string Pagada = "pagada";
    public const string HistoricaParcial = "histórica — parcial";
    public const string HistoricaPagada = "histórica — pagada";

    /// <summary>
    /// Compra anulada: se conserva en el historial pero no computa en la
    /// deuda ni es elegible para recibir aplicaciones de pago.
    /// </summary>
    public const string Anulada = "anulada";

    // Pagos
    public const string PagoNoAplicado = "No aplicado (a cuenta)";
    public const string PagoParcial = "Parcialmente aplicado";
    public const string PagoAplicado = "Aplicado";
    public const string Revertido = "revertido";

    // Cuenta del proveedor (resumen del listado). Se derivan, no se guardan.
    public const string SinMovimientos = "Sin movimientos";
    public const string AlDia = "Al día";
    public const string ConDeuda = "Con deuda";
    public const string PendienteConciliar = "Pendiente de conciliar";
    public const string ConDeudaYPendienteConciliar = "Con deuda y sin conciliar";
}

public class PagoProveedorDto
{
    public int Id { get; set; }
    public DateTime Fecha { get; set; }
    public int ProveedorId { get; set; }
    public decimal Monto { get; set; }
    public decimal MontoAplicado { get; set; }

    /// <summary>Parte del pago todavía no aplicada a ninguna compra (crédito).</summary>
    public decimal MontoSinAplicar { get; set; }
    public string Estado { get; set; } = string.Empty;

    /// <summary>Ver <see cref="OrigenPago"/>: 0 = Sistema, 1 = Histórico.</summary>
    public int Origen { get; set; }

    public string? Referencia { get; set; }
    public string? Observaciones { get; set; }

    /// <summary>Clave de idempotencia persistida de esta solicitud de pago.</summary>
    public string? IdempotenciaClave { get; set; }

    /// <summary>Pago revertido: conservado como historial, fuera de los saldos.</summary>
    public bool Revertida { get; set; }

    /// <summary>Instante de la reversión; null mientras esté vigente.</summary>
    public DateTime? FechaReversion { get; set; }

    /// <summary>Motivo opcional informado al revertir.</summary>
    public string? MotivoReversion { get; set; }

    public string UsuarioNombre { get; set; } = string.Empty;
    public List<PagoAplicacionDto> Aplicaciones { get; set; } = new();
}

public class PagoAplicacionDto
{
    public int IngresoMercaderiaId { get; set; }
    public decimal Monto { get; set; }
    public DateTime Fecha { get; set; }

    /// <summary>
    /// La compra destino fue anulada: la aplicación se conserva en el
    /// historial pero ya no computa en el saldo ni en el crédito.
    /// </summary>
    public bool CompraAnulada { get; set; }
}

public class PagoProveedorCreateDto
{
    public decimal Monto { get; set; }
    public string? Referencia { get; set; }
    public string? Observaciones { get; set; }

    /// <summary>Ver <see cref="OrigenPago"/>: 0 = Sistema, 1 = Histórico.</summary>
    public int Origen { get; set; } = OrigenPago.Sistema;

    /// <summary>
    /// Clave de idempotencia del cliente: igual en los reintentos de una
    /// misma operación, distinta en operaciones nuevas. Persistida con índice
    /// único para que un reintento no registre un segundo pago.
    /// </summary>
    public string? IdempotenciaClave { get; set; }
}

public class AplicarPagoCreateDto
{
    public List<AplicacionPagoDto> Aplicaciones { get; set; } = new();
}

/// <summary>Cuerpo de la reversión controlada de un pago (motivo opcional).</summary>
public class RevertirPagoCreateDto
{
    public string? Motivo { get; set; }
}

public class AplicacionPagoDto
{
    public int IngresoMercaderiaId { get; set; }
    public decimal Monto { get; set; }

    /// <summary>Clave de idempotencia de esta aplicación (ver <see cref="PagoProveedorCreateDto.IdempotenciaClave"/>).</summary>
    public string? IdempotenciaClave { get; set; }
}

/// <summary>
/// Resumen de la cuenta de un proveedor para el listado. Los importes se
/// calculan con los mismos criterios que <see cref="CuentaCorrienteDto"/>;
/// no se almacenan en la base de datos.
/// </summary>
public class ProveedorResumenCuentaDto
{
    public int ProveedorId { get; set; }

    /// <summary>Deuda confirmada: compras bajo seguimiento menos lo aplicado.</summary>
    public decimal SaldoPendiente { get; set; }

    /// <summary>Ver <see cref="CuentaCorrienteEstados"/> (estados de cuenta).</summary>
    public string EstadoCuenta { get; set; } = CuentaCorrienteEstados.SinMovimientos;

    /// <summary>Fecha de la última compra; null = todavía no compró.</summary>
    public DateTime? FechaUltimaCompra { get; set; }
}

public class CuentaCorrienteDto
{
    public int ProveedorId { get; set; }
    public string ProveedorNombre { get; set; } = string.Empty;

    // ── Bloque de seguimiento (compras con Fecha >= corte) ──────────────────
    public decimal TotalComprasSeguimiento { get; set; }
    public decimal PagadoAplicadoSeguimiento { get; set; }

    /// <summary>Deuda confirmada: sólo compras bajo seguimiento menos lo aplicado.</summary>
    public decimal SaldoConfirmado { get; set; }

    // ── Bloque histórico (Fecha &lt; corte) ─────────────────────────────────
    /// <summary>Σ de compras antiguas sin ninguna aplicación (no es deuda confirmada).</summary>
    public decimal HistoricoNoConciliado { get; set; }

    /// <summary>Σ de (total − aplicado) de las históricas que ya recibieron pagos.</summary>
    public decimal HistoricoSaldoRestante { get; set; }

    // ── Crédito ─────────────────────────────────────────────────────────────
    /// <summary>Pagos registrados que todavía no se aplicaron a ninguna compra.</summary>
    public decimal CreditoSinAplicar { get; set; }

    /// <summary>
    /// Corte configurado (UTC). Null = el seguimiento todavía no se activó y
    /// todo se trata como histórico (modo conservador).
    /// </summary>
    public DateTime? FechaInicioSeguimiento { get; set; }

    public List<CompraCuentaCorrienteDto> Compras { get; set; } = new();
    public List<PagoProveedorDto> Pagos { get; set; } = new();
}

public class CompraCuentaCorrienteDto
{
    public int Id { get; set; }
    public DateTime Fecha { get; set; }
    public decimal Total { get; set; }

    /// <summary>null = sin información de pago (histórica no conciliada) → la UI muestra "—".</summary>
    public decimal? Pagado { get; set; }

    /// <summary>null = sin información de pago → la UI muestra "—".</summary>
    public decimal? Saldo { get; set; }

    public string Estado { get; set; } = string.Empty;
    public bool Historica { get; set; }
}
