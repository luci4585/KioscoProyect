using Kiosco.Application.Configuration;
using Kiosco.Application.DTOs;
using Kiosco.Application.Interfaces;
using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Domain.Interfaces;

namespace Kiosco.Application.Services;

/// <summary>
/// Cuenta corriente de proveedores: pagos, conciliación contra compras y
/// saldos. Reglas de negocio:
/// <list type="bullet">
/// <item>Un pago genera UN egreso de caja (atómico) — nunca dos.</item>
/// <item>Conciliar no genera movimientos de caja (el egreso ya existe).</item>
/// <item>Jamás toca stock: no depende de repositorios de stock.</item>
/// <item>Las compras anteriores al corte sin aplicaciones quedan como
/// "sin información de pago" y NO entran en el saldo confirmado.</item>
/// </list>
/// </summary>
public class PagoProveedorService : IPagoProveedorService
{
    private readonly IPagoProveedorRepository _pagoRepository;
    private readonly IProveedorRepository _proveedorRepository;
    private readonly IIngresoMercaderiaRepository _ingresoRepository;
    private readonly ICajaRepository _cajaRepository;
    private readonly CuentaCorrienteOptions _opciones;

    public PagoProveedorService(
        IPagoProveedorRepository pagoRepository,
        IProveedorRepository proveedorRepository,
        IIngresoMercaderiaRepository ingresoRepository,
        ICajaRepository cajaRepository,
        CuentaCorrienteOptions opciones)
    {
        _pagoRepository = pagoRepository;
        _proveedorRepository = proveedorRepository;
        _ingresoRepository = ingresoRepository;
        _cajaRepository = cajaRepository;
        _opciones = opciones;
    }

    public async Task<CuentaCorrienteDto> GetCuentaCorrienteAsync(int proveedorId)
    {
        var proveedor = await _proveedorRepository.GetByIdAsync(proveedorId)
            ?? throw new EntityNotFoundException(nameof(Proveedor), proveedorId);

        var compras = (await _ingresoRepository.GetByProveedorAsync(proveedorId)).ToList();
        var pagos = (await _pagoRepository.GetByProveedorAsync(proveedorId)).ToList();

        // Compras anuladas: conservan su registro en la lista, pero no
        // participan en la deuda y SUS APLICACIONES liberan el crédito.
        var anuladas = compras.Where(c => c.Anulada).Select(c => c.Id).ToHashSet();
        var pagadoPorCompra = PagadoPorCompra(pagos, anuladas);

        // Null = seguimiento sin activar (modo conservador): todo es histórico.
        var corte = _opciones.GetFechaUtc();

        decimal totalSeguimiento = 0;
        decimal pagadoSeguimiento = 0;
        decimal historicoNoConciliado = 0;
        decimal historicoSaldoRestante = 0;

        var comprasDto = new List<CompraCuentaCorrienteDto>();
        foreach (var compra in compras)
        {
            // Compra anulada: se conserva el registro con su importe original,
            // sin pagado ni saldo, y NO suma en ningún total de deuda.
            if (compra.Anulada)
            {
                comprasDto.Add(new CompraCuentaCorrienteDto
                {
                    Id = compra.Id,
                    Fecha = compra.Fecha,
                    Total = TotalCompra(compra),
                    Pagado = null,
                    Saldo = null,
                    Estado = CuentaCorrienteEstados.Anulada,
                    Historica = EsHistorica(compra, corte)
                });
                continue;
            }

            var total = TotalCompra(compra);
            var pagado = pagadoPorCompra.GetValueOrDefault(compra.Id);
            var saldo = total - pagado;
            var historica = EsHistorica(compra, corte);
            var sinAplicaciones = pagado <= 0;

            string estado;
            decimal? pagadoMostrar;
            decimal? saldoMostrar;

            if (historica && sinAplicaciones)
            {
                // Histórica no conciliada: nunca se muestra como deuda confirmada.
                estado = CuentaCorrienteEstados.SinInformacion;
                pagadoMostrar = null;
                saldoMostrar = null;
                historicoNoConciliado += total;
            }
            else if (historica)
            {
                // Recibió pagos: se muestra su saldo restante, sin mezclarlo
                // con el saldo confirmado del seguimiento.
                estado = pagado >= total
                    ? CuentaCorrienteEstados.HistoricaPagada
                    : CuentaCorrienteEstados.HistoricaParcial;
                pagadoMostrar = pagado;
                saldoMostrar = saldo;
                historicoSaldoRestante += Math.Max(saldo, 0);
            }
            else
            {
                estado = pagado <= 0
                    ? CuentaCorrienteEstados.Pendiente
                    : pagado >= total
                        ? CuentaCorrienteEstados.Pagada
                        : CuentaCorrienteEstados.Parcial;
                pagadoMostrar = pagado;
                saldoMostrar = saldo;
                totalSeguimiento += total;
                pagadoSeguimiento += pagado;
            }

            comprasDto.Add(new CompraCuentaCorrienteDto
            {
                Id = compra.Id,
                Fecha = compra.Fecha,
                Total = total,
                Pagado = pagadoMostrar,
                Saldo = saldoMostrar,
                Estado = estado,
                Historica = historica
            });
        }

        // Pagos revertidos quedan fuera del crédito: su dinero volvió a caja.
        var totalPagos = pagos.Where(p => !p.Revertida).Sum(p => p.Monto);
        // Las aplicaciones hechas contra compras anuladas no computan: ese
        // importe vuelve a estar disponible como crédito sin aplicar. Las de
        // un pago revertido tampoco (el pago entero dejó de computar).
        var totalAplicado = TotalAplicadoVigente(pagos, anuladas);

        return new CuentaCorrienteDto
        {
            ProveedorId = proveedor.Id,
            ProveedorNombre = proveedor.RazonSocial,
            TotalComprasSeguimiento = totalSeguimiento,
            PagadoAplicadoSeguimiento = pagadoSeguimiento,
            SaldoConfirmado = totalSeguimiento - pagadoSeguimiento,
            HistoricoNoConciliado = historicoNoConciliado,
            HistoricoSaldoRestante = historicoSaldoRestante,
            CreditoSinAplicar = totalPagos - totalAplicado,
            FechaInicioSeguimiento = corte,
            Compras = comprasDto,
            Pagos = pagos.Select(p => ADto(p, anuladas)).ToList()
        };
    }

    public async Task<PagoProveedorDto> RegistrarPagoAsync(int proveedorId, PagoProveedorCreateDto dto, int usuarioId)
    {
        var proveedor = await _proveedorRepository.GetByIdAsync(proveedorId)
            ?? throw new EntityNotFoundException(nameof(Proveedor), proveedorId);

        var clave = string.IsNullOrWhiteSpace(dto.IdempotenciaClave)
            ? null
            : dto.IdempotenciaClave.Trim();

        // Idempotencia: si esta misma solicitud ya se registró (reintento tras
        // un timeout o doble clic), se devuelve el pago existente sin crear
        // otro pago ni otro egreso de caja.
        if (clave != null)
        {
            var existente = await _pagoRepository.GetByClaveIdempotenciaAsync(clave);
            if (existente != null)
            {
                if (existente.ProveedorId != proveedorId)
                    throw new BusinessRuleException(
                        "La clave de idempotencia ya fue usada en otro pago.");
                return ADto(existente, SinComprasAnuladas);
            }
        }

        var referencia = string.IsNullOrWhiteSpace(dto.Referencia) ? null : dto.Referencia.Trim();

        // Duplicado: mismo proveedor + monto + referencia (sólo si hay referencia).
        if (referencia != null &&
            await _pagoRepository.ExistePagoConReferenciaAsync(proveedorId, dto.Monto, referencia))
            throw new BusinessRuleException(
                $"Ya existe un pago al proveedor '{proveedor.RazonSocial}' por {dto.Monto:0.##} con la referencia '{referencia}'.");

        var pago = new PagoProveedor
        {
            Fecha = DateTime.UtcNow,
            ProveedorId = proveedorId,
            Monto = dto.Monto,
            UsuarioId = usuarioId,
            Origen = dto.Origen,
            Referencia = referencia,
            Observaciones = string.IsNullOrWhiteSpace(dto.Observaciones) ? null : dto.Observaciones.Trim(),
            IdempotenciaClave = clave
        };

        PagoProveedor creado;

        if (dto.Origen == OrigenPago.Historico)
        {
            // Pago anterior al sistema: se registra SIN movimiento de caja
            // (no se inventan egresos por dinero que ya salió antes).
            creado = await _pagoRepository.CreatePagoHistoricoAsync(pago);
        }
        else
        {
            // Todo pago del sistema sale de caja: sin caja abierta no se
            // registra. Pago + egreso en la misma operación (atómico).
            var cajaAbierta = await _cajaRepository.GetCajaAbiertaAsync()
                ?? throw new BusinessRuleException("No hay una caja abierta para registrar el pago.");

            var movimiento = new MovimientoCaja
            {
                CajaId = cajaAbierta.Id,
                Fecha = DateTime.UtcNow,
                TipoMovimiento = "Egreso",
                Monto = dto.Monto,
                Descripcion = referencia == null
                    ? $"Pago a proveedor {proveedor.RazonSocial}"
                    : $"Pago a proveedor {proveedor.RazonSocial} (ref. {referencia})",
                UsuarioId = usuarioId
            };

            creado = await _pagoRepository.CreatePagoConMovimientoAsync(movimiento, pago);
        }

        var completo = await _pagoRepository.GetWithAplicacionesAsync(creado.Id) ?? creado;
        return ADto(completo, SinComprasAnuladas);
    }

    public async Task<CuentaCorrienteDto> AplicarAsync(int pagoId, AplicarPagoCreateDto dto)
        => await AplicarInternoAsync(pagoId, dto.Aplicaciones);

    /// <summary>
    /// Aplicación automática: distribuye el resto sin aplicar del pago entre
    /// las compras pendientes del proveedor, de la más antigua a la más
    /// reciente. El sobrante queda como crédito sin aplicar. No crea
    /// movimientos de caja ni modifica pagos anteriores.
    /// </summary>
    public async Task<CuentaCorrienteDto> AplicarAutomaticaAsync(int pagoId)
    {
        var pago = await _pagoRepository.GetWithAplicacionesAsync(pagoId)
            ?? throw new EntityNotFoundException(nameof(PagoProveedor), pagoId);

        if (pago.Revertida)
            throw new BusinessRuleException(
                "El pago fue revertido y no puede aplicarse a compras.");

        var todas = (await _ingresoRepository.GetByProveedorAsync(pago.ProveedorId)).ToList();
        var anuladas = todas.Where(c => c.Anulada).Select(c => c.Id).ToHashSet();

        // El resto se calcula sobre aplicaciones VIGENTES: las hechas contra
        // compras anuladas liberan crédito para este pago.
        var resto = pago.Monto - AplicadoVigente(pago, anuladas);
        if (resto <= 0)
            throw new BusinessRuleException("El pago ya está aplicado en su totalidad.");

        var compras = ComprasElegibles(todas, pago.Origen, _opciones.GetFechaUtc()).ToList();
        var pagadoPorCompra = PagadoPorCompra(
            await _pagoRepository.GetByProveedorAsync(pago.ProveedorId), anuladas);

        var plan = DistribuirAplicacion(compras, pagadoPorCompra, resto);

        // Sin compras pendientes: el pago queda íntegro como crédito. No se
        // escribe nada (tampoco aplicaciones de importe cero).
        if (plan.Count == 0)
            return await GetCuentaCorrienteAsync(pago.ProveedorId);

        // Mismas validaciones y misma escritura atómica que la aplicación
        // manual: una sola transacción, cero movimientos de caja nuevos.
        return await AplicarInternoAsync(pagoId, plan);
    }

    /// <summary>
    /// Reparto de un importe entre compras pendientes, de la más antigua a la
    /// más reciente. Reglas: sólo compras con saldo, monto ≤ saldo de la
    /// compra, última compra parcial si no alcanza y sobrante que no se toca.
    /// </summary>
    private static List<AplicacionPagoDto> DistribuirAplicacion(
        IEnumerable<IngresoMercaderia> compras,
        Dictionary<int, decimal> pagadoPorCompra,
        decimal montoDisponible)
    {
        var restante = montoDisponible;
        var plan = new List<AplicacionPagoDto>();

        foreach (var compra in compras.OrderBy(c => c.Fecha).ThenBy(c => c.Id))
        {
            if (restante <= 0)
                break;

            var pendiente = TotalCompra(compra) - pagadoPorCompra.GetValueOrDefault(compra.Id);
            if (pendiente <= 0)
                continue;

            var monto = Math.Min(pendiente, restante);
            plan.Add(new AplicacionPagoDto
            {
                IngresoMercaderiaId = compra.Id,
                Monto = monto
            });
            restante -= monto;
        }

        return plan;
    }

    /// <summary>
    /// Núcleo común de la aplicación manual y automática: valida y persiste
    /// las aplicaciones en una sola operación. Sólo agrega filas; nunca
    /// modifica pagos ni aplicaciones existentes.
    /// </summary>
    private async Task<CuentaCorrienteDto> AplicarInternoAsync(
        int pagoId, IReadOnlyCollection<AplicacionPagoDto> aplicaciones)
    {
        var pago = await _pagoRepository.GetWithAplicacionesAsync(pagoId)
            ?? throw new EntityNotFoundException(nameof(PagoProveedor), pagoId);

        if (pago.Revertida)
            throw new BusinessRuleException(
                "El pago fue revertido y no puede aplicarse a compras.");

        var proveedor = await _proveedorRepository.GetByIdAsync(pago.ProveedorId)
            ?? throw new EntityNotFoundException(nameof(Proveedor), pago.ProveedorId);

        var compras = (await _ingresoRepository.GetByProveedorAsync(pago.ProveedorId)).ToList();
        var anuladas = compras.Where(c => c.Anulada).Select(c => c.Id).ToHashSet();

        // El "ya aplicado" sólo cuenta aplicaciones VIGENTES: si el pago
        // estaba aplicado a una compra anulada, ese importe vuelve a estar
        // disponible como crédito.
        var yaAplicado = AplicadoVigente(pago, anuladas);
        var resto = pago.Monto - yaAplicado;

        var conMontoPositivo = aplicaciones.Where(a => a.Monto > 0).ToList();
        if (conMontoPositivo.Count == 0)
            throw new BusinessRuleException("El monto a aplicar debe ser mayor a cero.");

        // Idempotencia: descartar las aplicaciones cuya clave ya está
        // persistida (reintento tras timeout o doble clic). Si no queda nada
        // nuevo, se devuelve la cuenta actual sin tocar nada.
        var claves = conMontoPositivo
            .Where(a => !string.IsNullOrWhiteSpace(a.IdempotenciaClave))
            .Select(a => a.IdempotenciaClave!.Trim())
            .Distinct()
            .ToList();
        var clavesExistentes = claves.Count > 0
            ? (await _pagoRepository.GetClavesAplicacionesExistentesAsync(claves)).ToHashSet()
            : new HashSet<string>();
        var pendientes = conMontoPositivo
            .Where(a => string.IsNullOrWhiteSpace(a.IdempotenciaClave) ||
                        !clavesExistentes.Contains(a.IdempotenciaClave.Trim()))
            .ToList();

        if (pendientes.Count == 0)
            return await GetCuentaCorrienteAsync(pago.ProveedorId);

        var aAplicar = pendientes.Sum(a => a.Monto);

        if (aAplicar > resto)
            throw new BusinessRuleException(
                $"El pago tiene {resto:0.##} sin aplicar; no puede aplicar {aAplicar:0.##}.");

        // Elegibilidad centralizada: la comparten la aplicación manual y la
        // automática. Excluye compras anuladas y, según el origen del pago,
        // las compras que no le corresponden.
        var elegibles = ComprasElegibles(compras, pago.Origen, _opciones.GetFechaUtc())
            .Select(c => c.Id)
            .ToHashSet();

        // Pagado actual de cada compra (incluye aplicaciones de otros pagos).
        var pagosProveedor = (await _pagoRepository.GetByProveedorAsync(pago.ProveedorId)).ToList();
        var pagadoPorCompra = PagadoPorCompra(pagosProveedor, anuladas);

        var acumulado = new Dictionary<int, decimal>();
        var nuevas = new List<PagoProveedorAplicacion>();

        foreach (var item in pendientes)
        {
            var compra = compras.FirstOrDefault(c => c.Id == item.IngresoMercaderiaId)
                ?? throw new BusinessRuleException(
                    $"La compra #{item.IngresoMercaderiaId} no pertenece al proveedor {proveedor.RazonSocial}.");

            // Regla de origen: un pago histórico sólo puede aplicarse a
            // compras históricas (nunca reduce la deuda confirmada). Y una
            // compra anulada jamás recibe aplicaciones.
            if (!elegibles.Contains(compra.Id))
                throw new BusinessRuleException(compra.Anulada
                    ? $"La compra #{compra.Id} está anulada y no puede recibir aplicaciones de pago."
                    : $"La compra #{compra.Id} no es elegible para este pago: " +
                      "un pago histórico sólo puede aplicarse a compras históricas.");

            var total = TotalCompra(compra);
            var pagadoActual = pagadoPorCompra.GetValueOrDefault(compra.Id)
                             + acumulado.GetValueOrDefault(compra.Id);

            if (pagadoActual + item.Monto > total)
                throw new BusinessRuleException(
                    $"La aplicación excede el total de la compra #{compra.Id}: total {total:0.##}, ya aplicado {pagadoActual:0.##}.");

            acumulado[compra.Id] = pagadoActual + item.Monto;

            nuevas.Add(new PagoProveedorAplicacion
            {
                IngresoMercaderiaId = compra.Id,
                Monto = item.Monto,
                Fecha = DateTime.UtcNow,
                IdempotenciaClave = string.IsNullOrWhiteSpace(item.IdempotenciaClave)
                    ? null
                    : item.IdempotenciaClave.Trim()
            });
        }

        if (nuevas.Count == 0)
            return await GetCuentaCorrienteAsync(pago.ProveedorId);

        // Una sola transacción para todo el reparto. NO se crea movimiento de
        // caja: el egreso ya se registró al crear el pago.
        await _pagoRepository.AddAplicacionesAsync(pago.Id, nuevas);

        return await GetCuentaCorrienteAsync(pago.ProveedorId);
    }

    // ── Reversión controlada de un pago ──────────────────────────────────────

    public async Task<PagoProveedorDto> RevertirAsync(int pagoId, string? motivo, int usuarioId)
    {
        var pago = await _pagoRepository.GetWithAplicacionesAsync(pagoId)
            ?? throw new EntityNotFoundException(nameof(PagoProveedor), pagoId);

        if (pago.Revertida)
            throw new BusinessRuleException("El pago ya fue revertido.");

        MovimientoCaja? compensacion = null;
        if (pago.MovimientoCajaId != null)
        {
            // El pago salió de caja: la reversión devuelve el dinero con un
            // ingreso identificado ("Reversión pago #Id") en la caja
            // actualmente abierta. Los cierres históricos no se tocan.
            var cajaAbierta = await _cajaRepository.GetCajaAbiertaAsync()
                ?? throw new BusinessRuleException(
                    "No hay una caja abierta para registrar el ingreso compensador " +
                    "de la reversión. Abra una caja e intente nuevamente: " +
                    "no se modificó nada.");

            compensacion = new MovimientoCaja
            {
                CajaId = cajaAbierta.Id,
                Fecha = DateTime.UtcNow,
                TipoMovimiento = "Ingreso",
                Monto = pago.Monto,
                Descripcion = $"Reversión pago #{pago.Id}",
                UsuarioId = usuarioId
            };
        }

        // Pago marcado + compensación en una sola operación (atómica).
        var revertido = await _pagoRepository.RevertirPagoAsync(pagoId, motivo, compensacion);

        // Devuelve el pago con su historial de aplicaciones y el estado
        // "revertido" (los saldos de la cuenta no lo computan).
        var completo = await _pagoRepository.GetWithAplicacionesAsync(revertido.Id) ?? revertido;
        var compras = (await _ingresoRepository.GetByProveedorAsync(completo.ProveedorId)).ToList();
        var anuladas = compras.Where(c => c.Anulada).Select(c => c.Id).ToHashSet();
        return ADto(completo, anuladas);
    }

    // ── Fórmulas compartidas: UNA sola definición para toda la cuenta ───────
    // Las usa el detalle (GetCuentaCorrienteAsync), el alta/aplicación de
    // pagos y el resumen del listado (GetResumenSaldosAsync).

    /// <summary>Total de una compra: Σ(cantidad × costo unitario).</summary>
    private static decimal TotalCompra(IngresoMercaderia compra) =>
        compra.Detalles.Sum(d => d.Cantidad * d.CostoUnitario);

    /// <summary>
    /// Compra anterior al corte de seguimiento. Sin corte definido todo es
    /// histórico (modo conservador).
    /// </summary>
    private static bool EsHistorica(IngresoMercaderia compra, DateTime? corte) =>
        !corte.HasValue || compra.Fecha < corte.Value;

    /// <summary>
    /// Compras que pueden recibir aplicaciones de un pago según su origen:
    /// un pago de origen Sistema va a cualquier compra; uno Histórico sólo a
    /// compras históricas. Una compra ANULADA nunca es elegible. Es la única
    /// definición de la regla y la comparten la aplicación manual y la
    /// automática.
    /// </summary>
    private static IEnumerable<IngresoMercaderia> ComprasElegibles(
        IEnumerable<IngresoMercaderia> compras, int origen, DateTime? corte)
    {
        var vigentes = compras.Where(c => !c.Anulada);

        return origen == OrigenPago.Historico
            ? vigentes.Where(c => EsHistorica(c, corte))
            : vigentes;
    }

    /// <summary>
    /// Monto aplicado a cada compra por todos los pagos recibidos. Las
    /// aplicaciones contra compras ANULADAS quedan excluidas: ese importe ya
    /// no le corresponde a la compra y libera crédito del proveedor. Las de
    /// pagos REVERTIDOS tampoco cuentan: la reversión devolvió el dinero.
    /// </summary>
    private static Dictionary<int, decimal> PagadoPorCompra(
        IEnumerable<PagoProveedor> pagos, IReadOnlySet<int> comprasAnuladas) =>
        pagos
            .Where(p => !p.Revertida)
            .SelectMany(p => p.Aplicaciones)
            .Where(a => !comprasAnuladas.Contains(a.IngresoMercaderiaId))
            .GroupBy(a => a.IngresoMercaderiaId)
            .ToDictionary(g => g.Key, g => g.Sum(a => a.Monto));

    /// <summary>Aplicaciones vigentes de un pago (excluye compras anuladas).</summary>
    private static decimal AplicadoVigente(
        PagoProveedor pago, IReadOnlySet<int> comprasAnuladas) =>
        pago.Aplicaciones
            .Where(a => !comprasAnuladas.Contains(a.IngresoMercaderiaId))
            .Sum(a => a.Monto);

    /// <summary>Total aplicado por todos los pagos, sólo a compras vigentes y pagos no revertidos.</summary>
    private static decimal TotalAplicadoVigente(
        IEnumerable<PagoProveedor> pagos, IReadOnlySet<int> comprasAnuladas) =>
        pagos.Where(p => !p.Revertida).Sum(p => AplicadoVigente(p, comprasAnuladas));

    /// <summary>
    /// Estado de la cuenta de un proveedor para el listado. Derivado, no se
    /// guarda: distingue deuda confirmada de compras todavía sin conciliar.
    /// </summary>
    private static string CalcularEstadoCuenta(
        bool sinMovimientos, decimal saldoPendiente, bool pendienteConciliar)
    {
        if (sinMovimientos)
            return CuentaCorrienteEstados.SinMovimientos;
        if (saldoPendiente > 0 && pendienteConciliar)
            return CuentaCorrienteEstados.ConDeudaYPendienteConciliar;
        if (saldoPendiente > 0)
            return CuentaCorrienteEstados.ConDeuda;
        if (pendienteConciliar)
            return CuentaCorrienteEstados.PendienteConciliar;
        return CuentaCorrienteEstados.AlDia;
    }

    public async Task<IEnumerable<ProveedorResumenCuentaDto>> GetResumenSaldosAsync()
    {
        var corte = _opciones.GetFechaUtc();

        // Dos consultas agrupadas: nada de una consulta por proveedor.
        // Incluye proveedores dados de baja: si no, el listado con filtro
        // "Baja" mostraba saldo 0 / "Sin movimientos" aunque hubiera deuda.
        var proveedores = (await _proveedorRepository.GetAllIncludingInactiveAsync()).ToList();
        var compras = (await _ingresoRepository.GetAllAsync()).ToList();
        var pagos = (await _pagoRepository.GetAllWithAplicacionesAsync()).ToList();
        var anuladas = compras.Where(c => c.Anulada).Select(c => c.Id).ToHashSet();
        var pagadoPorCompra = PagadoPorCompra(pagos, anuladas);

        var resumenes = new List<ProveedorResumenCuentaDto>(proveedores.Count);

        foreach (var proveedor in proveedores)
        {
            var comprasProveedor = compras.Where(c => c.ProveedorId == proveedor.Id).ToList();
            var tienePagos = pagos.Any(p => p.ProveedorId == proveedor.Id);

            // Mismos criterios que GetCuentaCorrienteAsync: sólo las compras
            // bajo seguimiento forman la deuda confirmada; las históricas sin
            // pagos quedan como pendientes de conciliar (no son deuda aún).
            decimal totalSeguimiento = 0;
            decimal pagadoSeguimiento = 0;
            var pendienteConciliar = false;

            foreach (var compra in comprasProveedor)
            {
                // Las compras anuladas no participan en la deuda ni en el
                // indicador de conciliación pendiente.
                if (compra.Anulada)
                    continue;

                var pagado = pagadoPorCompra.GetValueOrDefault(compra.Id);

                if (EsHistorica(compra, corte))
                {
                    // Histórica con saldo todavía adeudado: también necesita
                    // reconciliación (no sólo las que no recibieron ningún pago).
                    if (TotalCompra(compra) > pagado)
                        pendienteConciliar = true;
                }
                else
                {
                    totalSeguimiento += TotalCompra(compra);
                    pagadoSeguimiento += pagado;
                }
            }

            var saldoPendiente = totalSeguimiento - pagadoSeguimiento;
            var sinMovimientos = comprasProveedor.Count == 0 && !tienePagos;

            resumenes.Add(new ProveedorResumenCuentaDto
            {
                ProveedorId = proveedor.Id,
                SaldoPendiente = saldoPendiente,
                EstadoCuenta = CalcularEstadoCuenta(sinMovimientos, saldoPendiente, pendienteConciliar),
                // Última compra NO anulada: una compra anulada ya no cuenta
                // como operación vigente del proveedor.
                FechaUltimaCompra = comprasProveedor.Any(c => !c.Anulada)
                    ? comprasProveedor.Where(c => !c.Anulada).Max(c => c.Fecha)
                    : null
            });
        }

        return resumenes;
    }

    /// <summary>Conjunto vacío: para pagos que todavía no tienen aplicaciones.</summary>
    private static readonly IReadOnlySet<int> SinComprasAnuladas = new HashSet<int>();

    private static PagoProveedorDto ADto(PagoProveedor pago, IReadOnlySet<int> comprasAnuladas)
    {
        // Sólo las aplicaciones a compras vigentes cuentan como aplicado:
        // las de compras anuladas liberan el crédito del pago. Un pago
        // REVERTIDO no tiene ni aplicado ni sin aplicar: el dinero volvió.
        var aplicado = pago.Revertida ? 0 : AplicadoVigente(pago, comprasAnuladas);
        var sinAplicar = pago.Revertida ? 0 : pago.Monto - aplicado;

        return new PagoProveedorDto
        {
            Id = pago.Id,
            Fecha = pago.Fecha,
            ProveedorId = pago.ProveedorId,
            Monto = pago.Monto,
            MontoAplicado = aplicado,
            MontoSinAplicar = sinAplicar,
            Origen = pago.Origen,
            Estado = pago.Revertida
                ? CuentaCorrienteEstados.Revertido
                : aplicado <= 0
                    ? CuentaCorrienteEstados.PagoNoAplicado
                    : aplicado >= pago.Monto
                        ? CuentaCorrienteEstados.PagoAplicado
                        : CuentaCorrienteEstados.PagoParcial,
            Referencia = pago.Referencia,
            Observaciones = pago.Observaciones,
            IdempotenciaClave = pago.IdempotenciaClave,
            Revertida = pago.Revertida,
            FechaReversion = pago.FechaReversion,
            MotivoReversion = pago.MotivoReversion,
            UsuarioNombre = pago.Usuario?.Nombre ?? string.Empty,
            Aplicaciones = pago.Aplicaciones
                .Select(a => new PagoAplicacionDto
                {
                    IngresoMercaderiaId = a.IngresoMercaderiaId,
                    Monto = a.Monto,
                    Fecha = a.Fecha,
                    // Se conserva el registro, pero no computa en los saldos.
                    CompraAnulada = comprasAnuladas.Contains(a.IngresoMercaderiaId)
                })
                .ToList()
        };
    }
}
