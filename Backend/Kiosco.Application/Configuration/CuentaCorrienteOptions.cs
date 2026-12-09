using System.Globalization;

namespace Kiosco.Application.Configuration;

/// <summary>
/// Fecha real de activación del seguimiento de pagos a proveedores
/// (sección "CuentaCorriente" de la configuración).
/// </summary>
public class CuentaCorrienteOptions
{
    /// <summary>
    /// ISO 8601 (acepta fecha solamente, que se toma como medianoche UTC).
    /// Vacío, ausente o inválido ⇒ <c>null</c>: modo conservador, ninguna
    /// compra se considera bajo seguimiento.
    /// </summary>
    public string? FechaInicioSeguimiento { get; set; }

    /// <summary>Corte en UTC, o null si no está definido/validado.</summary>
    public DateTime? GetFechaUtc()
    {
        if (string.IsNullOrWhiteSpace(FechaInicioSeguimiento))
            return null;

        if (!DateTime.TryParse(
                FechaInicioSeguimiento,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var fecha))
            return null;

        return fecha;
    }
}
