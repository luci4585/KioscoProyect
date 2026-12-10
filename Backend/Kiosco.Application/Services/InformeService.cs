using Kiosco.Application.DTOs;
using Kiosco.Application.Interfaces;
using Kiosco.Application.Mappings;
using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Domain.Fechas;
using Kiosco.Domain.Interfaces;

namespace Kiosco.Application.Services;

/// <summary>
/// Informes y dashboard — Etapa 11 (RoadMap §14; RF-059 a RF-072).
///
/// Nota de costo (RF-065): el esquema no guarda el costo histórico por
/// detalle de venta, por lo que el costo de lo vendido se calcula con el
/// costo vigente del producto (cantidad × costo actual).
///
/// Zona horaria de negocio (decisión del responsable): los "días" de los
/// informes son días en America/Argentina/Buenos_Aires; el almacenamiento
/// sigue siendo UTC (ver <see cref="FechaNegocio"/>).
/// </summary>
public class InformeService : IInformeService
{
    /// <summary>
    /// Límite de días para las exportaciones que generan una fila por día
    /// (N+1: una consulta por día). Fuera de ese rango se pide un período
    /// menor en lugar de dejar la exportación colgada.
    /// </summary>
    private const int MaximoDiasExportacionDiaria = 90;

    private readonly IVentaRepository _ventaRepository;
    private readonly ICajaRepository _cajaRepository;
    private readonly IIngresoMercaderiaRepository _ingresoRepository;
    private readonly IStockRepository _stockRepository;
    private readonly IProductoRepository _productoRepository;
    private readonly IExcelExportService _excel;

    public InformeService(
        IVentaRepository ventaRepository,
        ICajaRepository cajaRepository,
        IIngresoMercaderiaRepository ingresoRepository,
        IStockRepository stockRepository,
        IProductoRepository productoRepository,
        IExcelExportService excel)
    {
        _ventaRepository = ventaRepository;
        _cajaRepository = cajaRepository;
        _ingresoRepository = ingresoRepository;
        _stockRepository = stockRepository;
        _productoRepository = productoRepository;
        _excel = excel;
    }

    private static (DateTime Desde, DateTime HastaExclusiva) Rango(DateTime desde, DateTime hasta)
    {
        if (hasta.Date < desde.Date)
            throw new BusinessRuleException("El período es inválido: la fecha final es anterior a la inicial.");

        // Días de negocio en hora argentina: el período comienza a las 00:00
        // local del día 'desde' y termina en exclusivo a las 00:00 local del
        // día siguiente a 'hasta'. Kind=Utc para Npgsql; el storage no cambia.
        var d = FechaNegocio.InicioDiaUtc(desde);
        var h = FechaNegocio.FinDiaUtcExclusivo(hasta);
        return (d, h);
    }

    // RF-065: Ganancia = Total de ventas − Costo de productos vendidos.
    private static (decimal Total, decimal Costo, decimal Ganancia, int Cantidad, int Unidades)
        CalcularVentas(IEnumerable<Venta> ventas)
    {
        decimal total = 0, costo = 0;
        int cantidad = 0, unidades = 0;

        foreach (var venta in ventas.Where(v => !v.Anulada))
        {
            total += venta.Total;
            cantidad++;
            foreach (var detalle in venta.DetallesVenta ?? Enumerable.Empty<DetalleVenta>())
            {
                costo += detalle.Cantidad * (detalle.Producto?.Costo ?? 0);
                unidades += detalle.Cantidad;
            }
        }

        return (total, costo, total - costo, cantidad, unidades);
    }

    // ── RF-064 / RF-067 / RF-068 / RF-071 ──────────────────────────────────

    public async Task<ResumenDiarioDto> GetResumenDiarioAsync(DateTime fecha)
    {
        // Día de negocio en hora argentina (ver FechaNegocio).
        var desde = FechaNegocio.InicioDiaUtc(fecha);
        var hasta = FechaNegocio.FinDiaUtcExclusivo(fecha);

        // TODAS las cajas del día (puede haber más de una sesión si se cerró
        // y reabrió): los ingresos/egresos se suman sobre todas; el monto
        // inicial es el de la PRIMERA apertura del día y el monto final se
        // deriva con RF-067 (inicial + ingresos − egresos).
        var cajasDia = (await _cajaRepository.GetByFechaAsync(desde)).ToList();
        var cajas = new List<Caja>();
        foreach (var caja in cajasDia)
            cajas.Add(await _cajaRepository.GetWithMovimientosAsync(caja.Id) ?? caja);

        var ordenadas = cajas.OrderBy(c => c.FechaApertura).ToList();
        var primera = ordenadas.FirstOrDefault();
        var ultimaCerrada = ordenadas.LastOrDefault(c => !c.Abierta);

        var ingresosCaja = cajas
            .SelectMany(c => c.Movimientos ?? Enumerable.Empty<MovimientoCaja>())
            .Where(m => m.Activo && m.TipoMovimiento == "Ingreso")
            .Sum(m => m.Monto);
        var egresosCaja = cajas
            .SelectMany(c => c.Movimientos ?? Enumerable.Empty<MovimientoCaja>())
            .Where(m => m.Activo && m.TipoMovimiento == "Egreso")
            .Sum(m => m.Monto);

        var ventas = (await _ventaRepository.GetByRangoFechasConDetallesAsync(desde, hasta))
            .Where(v => v.Fecha >= desde && v.Fecha < hasta)
            .ToList();
        var calc = CalcularVentas(ventas);

        var resumen = new ResumenDiarioDto
        {
            Fecha = desde,
            MontoInicialCaja = primera?.MontoInicial ?? 0,
            TotalIngresos = ingresosCaja,
            TotalEgresos = egresosCaja,
            // RF-067: Monto final = Monto inicial + Ingresos − Egresos.
            MontoFinalCaja = (primera?.MontoInicial ?? 0) + ingresosCaja - egresosCaja,
            TotalVentas = calc.Total,
            CostoVendido = calc.Costo,
            Ganancia = calc.Ganancia,
            CantidadVentas = calc.Cantidad,
            ProductosVendidos = calc.Unidades,
            CajaAbierta = cajas.Any(c => c.Abierta),
            UsuarioApertura = primera != null
                ? $"{primera.UsuarioApertura.Nombre} {primera.UsuarioApertura.Apellido}"
                : null,
            UsuarioCierre = ultimaCerrada?.UsuarioCierre != null
                ? $"{ultimaCerrada.UsuarioCierre.Nombre} {ultimaCerrada.UsuarioCierre.Apellido}"
                : null
        };

        resumen.VentasPorMetodoPago = ventas
            .Where(v => !v.Anulada)
            .GroupBy(v => v.MetodoPago)
            .Select(g => new VentaPorMetodoDto
            {
                MetodoPago = g.Key,
                Cantidad = g.Count(),
                Total = g.Sum(v => v.Total)
            })
            .OrderBy(v => v.MetodoPago)
            .ToList();

        return resumen;
    }

    // ── RF-059 / RF-060 ────────────────────────────────────────────────────

    public async Task<InformeVentasDto> GetVentasPeriodoAsync(
        DateTime desde, DateTime hasta, int? usuarioId, string? metodoPago)
    {
        var (d, h) = Rango(desde, hasta);

        var ventas = (await _ventaRepository.GetByRangoFechasConDetallesAsync(d, h))
            .Where(v => !v.Anulada && v.Fecha >= d && v.Fecha < h)
            .AsEnumerable();

        if (usuarioId.HasValue)
            ventas = ventas.Where(v => v.UsuarioId == usuarioId.Value);
        if (!string.IsNullOrWhiteSpace(metodoPago))
            ventas = ventas.Where(v => v.MetodoPago == metodoPago);

        var lista = ventas.ToList();
        var calc = CalcularVentas(lista);

        return new InformeVentasDto
        {
            Desde = d,
            Hasta = h.AddDays(-1),
            Cantidad = calc.Cantidad,
            TotalVendido = calc.Total,
            CostoVendido = calc.Costo,
            Ganancia = calc.Ganancia,
            Ventas = lista.Select(v => v.ToDto()).ToList()
        };
    }

    // ── RF-066 ─────────────────────────────────────────────────────────────

    public async Task<InformeGananciaDto> GetGananciaPeriodoAsync(DateTime desde, DateTime hasta)
    {
        var (d, h) = Rango(desde, hasta);

        var ventas = (await _ventaRepository.GetByRangoFechasConDetallesAsync(d, h))
            .Where(v => !v.Anulada && v.Fecha >= d && v.Fecha < h)
            .ToList();
        var calc = CalcularVentas(ventas);

        return new InformeGananciaDto
        {
            Desde = d,
            Hasta = h.AddDays(-1),
            TotalVendido = calc.Total,
            CostoVendido = calc.Costo,
            Ganancia = calc.Ganancia
        };
    }

    // ── RF-063 ─────────────────────────────────────────────────────────────

    public async Task<IEnumerable<ProductoVendidoDto>> GetMasVendidosAsync(
        DateTime desde, DateTime hasta, int? top)
    {
        var (d, h) = Rango(desde, hasta);

        var ventas = (await _ventaRepository.GetByRangoFechasConDetallesAsync(d, h))
            .Where(v => !v.Anulada && v.Fecha >= d && v.Fecha < h);

        var ranking = ventas
            .SelectMany(v => v.DetallesVenta)
            .GroupBy(det => det.Producto)
            .Select(g => new ProductoVendidoDto
            {
                ProductoId = g.Key?.Id ?? 0,
                ProductoNombre = g.Key?.Nombre ?? string.Empty,
                ProductoCodigo = g.Key?.Codigo ?? string.Empty,
                UnidadesVendidas = g.Sum(det => det.Cantidad),
                TotalVendido = g.Sum(det => det.Subtotal)
            })
            .OrderByDescending(p => p.UnidadesVendidas)
            .ThenByDescending(p => p.TotalVendido)
            .AsEnumerable();

        if (top.HasValue && top.Value > 0)
            ranking = ranking.Take(top.Value);

        return ranking;
    }

    // ── RF-062 ─────────────────────────────────────────────────────────────

    public async Task<IEnumerable<CajaDto>> GetCajaPeriodoAsync(DateTime desde, DateTime hasta)
    {
        var (d, h) = Rango(desde, hasta);
        var cajas = await _cajaRepository.GetByRangoFechasAsync(d, h.AddDays(-1));
        return cajas.Select(c => c.ToDto());
    }

    // ── RF-072 / RNF-059: exportación ──────────────────────────────────────

    public async Task<byte[]> ExportarAsync(string tipo, DateTime desde, DateTime hasta)
    {
        var (d, h) = Rango(desde, hasta);
        var titulo = $"{tipo} ({d:dd/MM/yyyy} - {h.AddDays(-1):dd/MM/yyyy})";

        switch (tipo.ToLowerInvariant())
        {
            case "ventas":
            {
                // RF-072: a diferencia de los informes y cálculos (que excluyen
                // anuladas), el archivo exportado incluye TODAS las ventas del
                // período para que la columna "Anulada" (Sí/No) sea real. Esto
                // no modifica ningún otro informe ni cálculo.
                var ventas = (await _ventaRepository.GetByRangoFechasConDetallesAsync(d, h))
                    .Where(v => v.Fecha >= d && v.Fecha < h)
                    .Select(v => v.ToDto());
                return _excel.ExportVentas(titulo, ventas);
            }
            case "productos":
                return _excel.ExportProductos(
                    titulo, (await _productoRepository.GetAllIncludingInactiveAsync())
                        .Select(p => p.ToDto()));
            case "stock":
                return _excel.ExportStock(titulo, (await _stockRepository.GetAllAsync()).Select(s => s.ToDto()));
            case "movimientos-caja":
            {
                var movimientos = (await _cajaRepository.GetByRangoFechasAsync(d, h.AddDays(-1)))
                    .SelectMany(c => c.Movimientos ?? Enumerable.Empty<MovimientoCaja>())
                    .OrderByDescending(m => m.Fecha)
                    .Select(m => m.ToDto());
                return _excel.ExportMovimientosCaja(titulo, movimientos);
            }
            case "ingresos-mercaderia":
                // Las compras anuladas quedan fuera de la exportación
                // operativa; siguen consultables en /ingresos.
                return _excel.ExportIngresosMercaderia(
                    titulo, (await _ingresoRepository.GetByRangoFechasAsync(d, h))
                        .Where(i => i.Fecha >= d && i.Fecha < h && !i.Anulada)
                        .Select(i => i.ToDto()));
            case "informes-diarios":
            case "ganancias":
            {
                // Estas exportaciones generan UNA FILA POR DÍA con consultas
                // individuales (N+1): se acota el rango para no dejar la
                // petición colgada con períodos de meses.
                if ((h - d).Days > MaximoDiasExportacionDiaria)
                    throw new BusinessRuleException(
                        $"La exportación diaria admite hasta {MaximoDiasExportacionDiaria} días; " +
                        $"el período pedido tiene {(h - d).Days}. Reduzca el rango e intente de nuevo.");

                if (tipo == "informes-diarios")
                {
                    // RF-068: una fila de resumen por día del período (RF-070).
                    var resumenes = new List<ResumenDiarioDto>();
                    for (var dia = d.Date; dia < h.Date; dia = dia.AddDays(1))
                        resumenes.Add(await GetResumenDiarioAsync(dia));
                    return _excel.ExportResumenDiarios(titulo, resumenes);
                }

                // RF-066: una fila de ganancia por día del período.
                var ganancias = new List<InformeGananciaDto>();
                for (var dia = d.Date; dia < h.Date; dia = dia.AddDays(1))
                    ganancias.Add(await GetGananciaPeriodoAsync(dia, dia));
                return _excel.ExportGanancias(titulo, ganancias);
            }
            default:
                throw new BusinessRuleException(
                    $"Tipo de informe no soportado: '{tipo}'. " +
                    "Tipos válidos: ventas, productos, stock, movimientos-caja, ingresos-mercaderia, informes-diarios, ganancias.");
        }
    }
}
