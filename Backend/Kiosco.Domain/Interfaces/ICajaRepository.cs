using Kiosco.Domain.Entities;

namespace Kiosco.Domain.Interfaces;

public interface ICajaRepository : IGenericRepository<Caja>
{
    Task<Caja?> GetCajaAbiertaAsync();
    Task<Caja?> GetWithMovimientosAsync(int id);
    Task<IEnumerable<Caja>> GetByFechaAsync(DateTime fecha);

    /// <summary>Cajas del período con movimientos y usuarios (RF-062).</summary>
    Task<IEnumerable<Caja>> GetByRangoFechasAsync(DateTime desde, DateTime hasta);

    /// <summary>Apertura atómica: re-chequea que no haya otra caja abierta.</summary>
    Task<Caja> AbrirConBloqueoAsync(Caja caja);

    /// <summary>Cierre atómico: re-chequea Abierta y calcula la diferencia en BD.</summary>
    Task<Caja> CerrarConBloqueoAsync(
        int cajaId, DateTime fechaCierre, decimal montoFinalInformado, int usuarioId);

    /// <summary>Movimiento en caja abierta verificado bajo la misma compuerta que el cierre.</summary>
    Task<MovimientoCaja> CrearMovimientoConBloqueoAsync(MovimientoCaja movimiento);
}
