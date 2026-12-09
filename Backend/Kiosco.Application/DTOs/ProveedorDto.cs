namespace Kiosco.Application.DTOs;

public class ProveedorDto
{
    public int Id { get; set; }
    public string RazonSocial { get; set; } = string.Empty;
    public string? Cuit { get; set; }
    public string? Telefono { get; set; }
    public string? Email { get; set; }
    public string? Direccion { get; set; }
    public bool Activo { get; set; }

    // ── Cuenta corriente (calculados, nunca almacenados) ────────────────────
    /// <summary>Deuda confirmada con el proveedor (compras bajo seguimiento).</summary>
    public decimal SaldoPendiente { get; set; }

    /// <summary>Ver <see cref="CuentaCorrienteEstados"/> (estados de cuenta).</summary>
    public string EstadoCuenta { get; set; } = CuentaCorrienteEstados.SinMovimientos;

    /// <summary>Última compra registrada; null = sin compras.</summary>
    public DateTime? FechaUltimaCompra { get; set; }
}

public class ProveedorCreateDto
{
    public string RazonSocial { get; set; } = string.Empty;
    public string? Cuit { get; set; }
    public string? Telefono { get; set; }
    public string? Email { get; set; }
    public string? Direccion { get; set; }
}

public class ProveedorUpdateDto
{
    public string RazonSocial { get; set; } = string.Empty;
    public string? Cuit { get; set; }
    public string? Telefono { get; set; }
    public string? Email { get; set; }
    public string? Direccion { get; set; }
}
