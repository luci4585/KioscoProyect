using System.Globalization;
using Kiosco.Domain.Fechas;

namespace Kiosco.Application.Configuration;

/// <summary>
/// Fecha real de activación del seguimiento de pagos a proveedores
/// (sección "CuentaCorriente" de la configuración).
/// </summary>
public class CuentaCorrienteOptions
{
    /// <summary>
    /// ISO 8601. Si viene <b>sólo la fecha</b> (sin hora), se interpreta como
    /// un día de negocio: 00:00 hora de Argentina. Si trae una hora explícita,
    /// se respeta como instante UTC (compatibilidad con cortes ya definidos
    /// con hora). Vacío, ausente o inválido ⇒ <c>null</c>: modo conservador,
    /// ninguna compra se considera bajo seguimiento.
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

        // Sólo fecha → fecha de negocio en hora argentina (decisión de zona
        // horaria); con hora explícita → instante tal cual.
        return FechaInicioSeguimiento.Contains(':')
            ? fecha
            : FechaNegocio.InicioDiaUtc(fecha);
    }
}
