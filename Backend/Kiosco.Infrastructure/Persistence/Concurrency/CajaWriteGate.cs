namespace Kiosco.Infrastructure.Persistence.Concurrency;

/// <summary>
/// Serializa en el proceso las escrituras que pueden afectar la caja abierta
/// (apertura, cierre, movimientos, ventas y pagos). Se complementa con la
/// transacción y el re-chequeo bajo bloqueo en cada repositorio.
///
/// Una restricción UNIQUE parcial en BD ("una sola caja abierta") exigiría
/// una migración y no está incluida en este bloque.
/// </summary>
internal static class CajaWriteGate
{
    internal static readonly SemaphoreSlim Gate = new(1, 1);
}
