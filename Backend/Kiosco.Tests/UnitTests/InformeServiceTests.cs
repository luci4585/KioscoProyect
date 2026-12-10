using FluentAssertions;
using ClosedXML.Excel;
using Kiosco.Application.DTOs;
using Kiosco.Application.Services;
using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Domain.Fechas;
using Kiosco.Infrastructure.Excel;
using Kiosco.Infrastructure.Persistence.Context;
using Kiosco.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Kiosco.Tests.UnitTests;

/// <summary>
/// Tests de informes y dashboard — Etapa 11 (RoadMap §14; RF-059 a RF-072).
/// Fórmulas: RF-065 (ganancia) y RF-067 (monto final de caja).
/// Usa el adaptador real de Excel con ClosedXML (RNF-057).
/// </summary>
public class InformeServiceTests : IDisposable
{
    private readonly KioscoDbContext _context;
    private readonly InformeService _service;

    public InformeServiceTests()
    {
        var options = new DbContextOptionsBuilder<KioscoDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        _context = new KioscoDbContext(options);
        _service = new InformeService(
            new VentaRepository(_context),
            new CajaRepository(_context),
            new IngresoMercaderiaRepository(_context),
            new StockRepository(_context),
            new ProductoRepository(_context),
            new ExcelExportAdapter());
    }

    public void Dispose() => _context.Dispose();

    private async Task<int> SeedUsuarioAsync(string nombre = "Vendedor", string apellido = "Uno")
    {
        var rol = new Rol { Nombre = $"Rol {Guid.NewGuid():N}"[..14], Descripcion = "t" };
        _context.Roles.Add(rol);
        await _context.SaveChangesAsync();

        var usuario = new Usuario
        {
            Nombre = nombre,
            Apellido = apellido,
            NombreUsuario = $"u{Guid.NewGuid():N}"[..12],
            Email = $"u-{Guid.NewGuid():N}@test.local",
            FirebaseUid = $"uid-{Guid.NewGuid():N}",
            RolId = rol.Id
        };
        _context.Usuarios.Add(usuario);
        await _context.SaveChangesAsync();
        return usuario.Id;
    }

    private async Task<int> SeedProductoAsync(decimal costo = 60, string codigo = "INF-1")
    {
        var rubro = new Rubro { Nombre = $"Rubro {Guid.NewGuid():N}"[..14], Descripcion = "t" };
        _context.Rubros.Add(rubro);
        await _context.SaveChangesAsync();

        var producto = new Producto
        {
            Nombre = "Producto Informe",
            Codigo = codigo,
            RubroId = rubro.Id,
            PrecioVenta = 150,
            Costo = costo,
            StockMinimo = 1
        };
        _context.Productos.Add(producto);
        await _context.SaveChangesAsync();

        _context.Stocks.Add(new Stock { ProductoId = producto.Id, Cantidad = 100 });
        await _context.SaveChangesAsync();

        return producto.Id;
    }

    private async Task<int> SeedVentaAsync(
        int usuarioId, int productoId, int cantidad, decimal precio,
        DateTime fecha, string metodo = "Efectivo", bool anulada = false)
    {
        var producto = await _context.Productos.FindAsync(productoId);
        var venta = new Venta
        {
            Fecha = fecha,
            UsuarioId = usuarioId,
            Total = precio * cantidad,
            MetodoPago = metodo,
            Anulada = anulada,
            DetallesVenta = new List<DetalleVenta>
            {
                new()
                {
                    ProductoId = productoId,
                    Cantidad = cantidad,
                    PrecioUnitario = precio,
                    Subtotal = precio * cantidad,
                    Producto = producto!
                }
            }
        };
        _context.Ventas.Add(venta);
        await _context.SaveChangesAsync();
        return venta.Id;
    }

    private async Task<int> SeedCajaAsync(
        int usuarioId, decimal montoInicial, DateTime fechaApertura,
        decimal ingreso = 0, decimal egreso = 0, bool abierta = false)
    {
        var caja = new Caja
        {
            FechaApertura = fechaApertura,
            MontoInicial = montoInicial,
            Abierta = abierta,
            UsuarioAperturaId = usuarioId
        };
        _context.Cajas.Add(caja);
        await _context.SaveChangesAsync();

        if (ingreso > 0)
            _context.MovimientosCaja.Add(new MovimientoCaja
            {
                CajaId = caja.Id, Fecha = fechaApertura, TipoMovimiento = "Ingreso",
                Monto = ingreso, Descripcion = "test", UsuarioId = usuarioId
            });
        if (egreso > 0)
            _context.MovimientosCaja.Add(new MovimientoCaja
            {
                CajaId = caja.Id, Fecha = fechaApertura, TipoMovimiento = "Egreso",
                Monto = egreso, Descripcion = "test", UsuarioId = usuarioId
            });
        await _context.SaveChangesAsync();
        return caja.Id;
    }

    // ── RF-064 / RF-065 / RF-067 / RF-071: resumen del día ─────────────────

    [Fact]
    public async Task GetResumenDiario_CalculaTodosLosCamposDelDia()
    {
        var hoy = DateTime.Today;
        var usuarioId = await SeedUsuarioAsync("Cajero", "Díaz");
        var productoId = await SeedProductoAsync(costo: 60);
        await SeedCajaAsync(usuarioId, montoInicial: 1000, fechaApertura: hoy.AddHours(9),
            ingreso: 500, egreso: 200, abierta: true);
        await SeedVentaAsync(usuarioId, productoId, cantidad: 2, precio: 150, fecha: hoy.AddHours(10));
        await SeedVentaAsync(usuarioId, productoId, cantidad: 1, precio: 150, fecha: hoy.AddHours(11),
            metodo: "Crédito");
        await SeedVentaAsync(usuarioId, productoId, cantidad: 5, precio: 150, fecha: hoy.AddHours(12),
            anulada: true); // no debe contar

        var resumen = await _service.GetResumenDiarioAsync(hoy);

        // RF-064
        resumen.Fecha.Should().Be(FechaNegocio.InicioDiaUtc(hoy),
            "la fecha del resumen es el inicio del día de negocio en hora AR");
        resumen.MontoInicialCaja.Should().Be(1000m);
        resumen.TotalIngresos.Should().Be(500m);
        resumen.TotalEgresos.Should().Be(200m);
        resumen.TotalVentas.Should().Be(450m, "2×150 + 1×150; la anulada no cuenta");
        resumen.CantidadVentas.Should().Be(2);
        resumen.ProductosVendidos.Should().Be(3, "2 + 1 unidades");
        // RF-065: ganancia = total de ventas − costo de lo vendido (3 × 60).
        resumen.CostoVendido.Should().Be(180m);
        resumen.Ganancia.Should().Be(270m, "450 − 180 (RF-065)");
        // RF-067: monto final = inicial + ingresos − egresos.
        resumen.MontoFinalCaja.Should().Be(1300m, "1000 + 500 − 200 (RF-067)");
        // RF-071
        resumen.CajaAbierta.Should().BeTrue();
        // RF-068
        resumen.UsuarioApertura.Should().Be("Cajero Díaz");
        resumen.VentasPorMetodoPago.Should().HaveCount(2);
        resumen.VentasPorMetodoPago.Single(m => m.MetodoPago == "Efectivo").Total.Should().Be(300m);
        resumen.VentasPorMetodoPago.Single(m => m.MetodoPago == "Crédito").Total.Should().Be(150m);
    }

    [Fact]
    public async Task GetResumenDiario_SinCaja_YSinVentas_DevuelveCeros()
    {
        var resumen = await _service.GetResumenDiarioAsync(DateTime.Today);

        resumen.MontoInicialCaja.Should().Be(0);
        resumen.MontoFinalCaja.Should().Be(0);
        resumen.TotalVentas.Should().Be(0);
        resumen.Ganancia.Should().Be(0);
        resumen.CajaAbierta.Should().BeFalse();
        resumen.UsuarioApertura.Should().BeNull();
        resumen.VentasPorMetodoPago.Should().BeEmpty();
    }

    [Fact]
    public async Task GetResumenDiario_NoAfectaLasVentasDeOtroDia()
    {
        var hoy = DateTime.Today;
        var usuarioId = await SeedUsuarioAsync();
        var productoId = await SeedProductoAsync();
        await SeedVentaAsync(usuarioId, productoId, 1, 150, hoy.AddDays(-1));

        var resumen = await _service.GetResumenDiarioAsync(hoy);

        resumen.TotalVentas.Should().Be(0, "RF-070: los informes son por fecha");
        resumen.CantidadVentas.Should().Be(0);
    }

    // ── RF-059 / RF-060: ventas del período con filtros ────────────────────

    [Fact]
    public async Task GetVentasPeriodo_FiltraPorFechaMetodoYUsuario()
    {
        var hoy = DateTime.Today;
        var usuarioA = await SeedUsuarioAsync("Vendedor", "A");
        var usuarioB = await SeedUsuarioAsync("Vendedor", "B");
        var productoId = await SeedProductoAsync();

        await SeedVentaAsync(usuarioA, productoId, 1, 100, hoy.AddHours(9), "Efectivo");
        await SeedVentaAsync(usuarioB, productoId, 2, 100, hoy.AddHours(10), "Crédito");
        await SeedVentaAsync(usuarioA, productoId, 3, 100, hoy.AddDays(-1), "Efectivo"); // fuera de fecha

        // Sin filtros (solo el día): 2 ventas, 300 total.
        var general = await _service.GetVentasPeriodoAsync(hoy, hoy, null, null);
        general.Cantidad.Should().Be(2, "RF-059: ventas del período");
        general.TotalVendido.Should().Be(300m);

        // RF-060: método de pago.
        var porMetodo = await _service.GetVentasPeriodoAsync(hoy, hoy, null, "Crédito");
        porMetodo.Cantidad.Should().Be(1);
        porMetodo.TotalVendido.Should().Be(200m);

        // RF-060: usuario.
        var porUsuario = await _service.GetVentasPeriodoAsync(hoy, hoy, usuarioA, null);
        porUsuario.Cantidad.Should().Be(1);
        porUsuario.Ventas.Single().UsuarioNombre.Should().Be("Vendedor A");

        // RF-066: ganancia del informe de ventas (100 + 200 = 300;
        // costo 3 unidades × 60 = 180 → 300 − 180 = 120).
        general.Ganancia.Should().Be(120m, "300 − 180 (RF-065)");
    }

    [Fact]
    public async Task GetVentasPeriodo_PeriodoInvalido_LanzaBusinessRule()
    {
        var act = () => _service.GetVentasPeriodoAsync(DateTime.Today, DateTime.Today.AddDays(-2), null, null);
        await act.Should().ThrowAsync<BusinessRuleException>("el período no puede estar invertido");
    }

    // ── RF-066: ganancia por período ───────────────────────────────────────

    [Fact]
    public async Task GetGananciaPeriodo_AplicaLaFormulaRF065()
    {
        var hoy = DateTime.Today;
        var usuarioId = await SeedUsuarioAsync();
        var productoId = await SeedProductoAsync(costo: 70);
        await SeedVentaAsync(usuarioId, productoId, 4, 150, hoy.AddHours(9)); // total 600, costo 280

        var ganancia = await _service.GetGananciaPeriodoAsync(hoy, hoy);

        ganancia.TotalVendido.Should().Be(600m);
        ganancia.CostoVendido.Should().Be(280m, "4 × costo vigente 70");
        ganancia.Ganancia.Should().Be(320m, "RF-065: 600 − 280");
    }

    // ── RF-063: productos más vendidos ─────────────────────────────────────

    [Fact]
    public async Task GetMasVendidos_OrdenaPorUnidadesYRespetaElTop()
    {
        var hoy = DateTime.Today;
        var usuarioId = await SeedUsuarioAsync();
        var productoA = await SeedProductoAsync(codigo: "MAS-A");
        var productoB = await SeedProductoAsync(codigo: "MAS-B");
        var productoC = await SeedProductoAsync(codigo: "MAS-C");

        await SeedVentaAsync(usuarioId, productoA, 5, 100, hoy.AddHours(9));
        await SeedVentaAsync(usuarioId, productoA, 2, 100, hoy.AddHours(10));
        await SeedVentaAsync(usuarioId, productoB, 3, 100, hoy.AddHours(11));
        await SeedVentaAsync(usuarioId, productoC, 1, 100, hoy.AddHours(12));

        var ranking = (await _service.GetMasVendidosAsync(hoy, hoy, null)).ToList();

        ranking.Should().HaveCount(3);
        ranking[0].ProductoCodigo.Should().Be("MAS-A", "RF-063: mayor cantidad de unidades");
        ranking[0].UnidadesVendidas.Should().Be(7);
        ranking[1].ProductoCodigo.Should().Be("MAS-B");
        ranking[1].UnidadesVendidas.Should().Be(3);

        var top2 = (await _service.GetMasVendidosAsync(hoy, hoy, 2)).ToList();
        top2.Should().HaveCount(2, "respeta el top solicitado");
    }

    // ── RF-062: caja por período ───────────────────────────────────────────

    [Fact]
    public async Task GetCajaPeriodo_DevuelveCajasDelPeríodoConTotales()
    {
        var hoy = DateTime.Today;
        var usuarioId = await SeedUsuarioAsync();
        await SeedCajaAsync(usuarioId, 1000, hoy.AddHours(9), ingreso: 400, egreso: 100);
        await SeedCajaAsync(usuarioId, 500, hoy.AddDays(-5), ingreso: 50);

        var cajas = (await _service.GetCajaPeriodoAsync(hoy, hoy)).ToList();

        cajas.Should().HaveCount(1, "RF-062: solo las cajas del período");
        cajas[0].TotalIngresos.Should().Be(400m);
        cajas[0].TotalEgresos.Should().Be(100m);
        cajas[0].SaldoCalculado.Should().Be(1300m, "1000 + 400 − 100");
    }

    // ── RF-072 / RNF-057: exportación Excel ────────────────────────────────

    [Theory]
    [InlineData("ventas")]
    [InlineData("productos")]
    [InlineData("stock")]
    [InlineData("movimientos-caja")]
    [InlineData("ingresos-mercaderia")]
    [InlineData("informes-diarios")]
    [InlineData("ganancias")]
    public async Task ExportarAsync_LosSieteTipos_GeneranUnXlsxValido(string tipo)
    {
        var hoy = DateTime.Today;
        var usuarioId = await SeedUsuarioAsync();
        var productoId = await SeedProductoAsync();
        await SeedVentaAsync(usuarioId, productoId, 1, 150, hoy.AddHours(9));
        await SeedCajaAsync(usuarioId, 1000, hoy.AddHours(8), ingreso: 150);

        var bytes = await _service.ExportarAsync(tipo, hoy, hoy);

        bytes.Should().NotBeEmpty($"RF-072: debe generar el Excel '{tipo}'");
        // Firma ZIP/OOXML: "PK" (RNF-057: archivo Excel real, no vacío).
        bytes[0].Should().Be((byte)0x50);
        bytes[1].Should().Be((byte)0x4B);
    }

    [Fact]
    public async Task ExportarAsync_TipoNoSoportado_LanzaBusinessRule()
    {
        var act = () => _service.ExportarAsync("pdf", DateTime.Today, DateTime.Today);
        await act.Should().ThrowAsync<BusinessRuleException>(
            "RF-072: solo formatos soportados; el listado indica los tipos válidos");
    }

    [Fact]
    public async Task ExportarAsync_IngresosMercaderia_ExcluyeComprasAnuladas()
    {
        var rubro = new Rubro { Nombre = $"Rubro {Guid.NewGuid():N}"[..14], Descripcion = "t" };
        var proveedor = new Proveedor { RazonSocial = "Proveedor exportación" };
        _context.AddRange(rubro, proveedor);
        await _context.SaveChangesAsync();

        var producto = new Producto
        {
            Nombre = "Producto exportación",
            Codigo = $"EXP-{Guid.NewGuid():N}"[..9],
            RubroId = rubro.Id,
            PrecioVenta = 20m,
            Costo = 10m,
            StockMinimo = 1
        };
        _context.Productos.Add(producto);
        await _context.SaveChangesAsync();

        var hoy = DateTime.SpecifyKind(DateTime.Today, DateTimeKind.Utc);
        _context.IngresosMercaderia.AddRange(
            new IngresoMercaderia
            {
                Fecha = hoy.AddHours(9),
                ProveedorId = proveedor.Id,
                Detalles = new List<DetalleIngresoMercaderia>
                {
                    new() { ProductoId = producto.Id, Cantidad = 2, CostoUnitario = 10m }
                }
            },
            new IngresoMercaderia
            {
                Fecha = hoy.AddHours(10),
                ProveedorId = proveedor.Id,
                Anulada = true,
                FechaAnulacion = hoy.AddHours(11),
                MotivoAnulacion = "Carga errónea",
                Detalles = new List<DetalleIngresoMercaderia>
                {
                    new() { ProductoId = producto.Id, Cantidad = 3, CostoUnitario = 10m }
                }
            });
        await _context.SaveChangesAsync();

        var bytes = await _service.ExportarAsync("ingresos-mercaderia", hoy, hoy);

        using var stream = new MemoryStream(bytes);
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheet(1);
        // La hoja contiene título, encabezados y una única fila activa.
        sheet.RangeUsed()!.RowCount().Should().Be(3,
            "título + encabezados + 1 compra vigente; la anulada se excluye");
        sheet.Cell(3, 1).GetValue<int>().Should().BeGreaterThan(0);
        sheet.Cell(4, 1).IsEmpty().Should().BeTrue("la compra anulada no se exporta");
    }

    [Fact]
    public async Task ExportarAsync_Ventas_IncluyeAnuladasYLasIdentifica()
    {
        var hoy = DateTime.SpecifyKind(DateTime.Today, DateTimeKind.Utc);
        var usuarioId = await SeedUsuarioAsync();
        var productoId = await SeedProductoAsync();

        var activaId = await SeedVentaAsync(usuarioId, productoId, 1, 150, hoy.AddHours(9));
        var anuladaId = await SeedVentaAsync(
            usuarioId, productoId, 2, 150, hoy.AddHours(10), anulada: true);

        var bytes = await _service.ExportarAsync("ventas", hoy, hoy);

        using var stream = new MemoryStream(bytes);
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheet(1);
        sheet.RangeUsed()!.RowCount().Should().Be(4,
            "título + encabezados + venta vigente + venta anulada");
        sheet.Cell(2, 6).GetValue<string>().Should().Be("Anulada");

        var filas = Enumerable.Range(3, 2).Select(r => new
        {
            Id = sheet.Cell(r, 1).GetValue<int>(),
            Estado = sheet.Cell(r, 6).GetValue<string>()
        });
        filas.Should().Contain(f => f.Id == activaId && f.Estado == "No",
            "la venta vigente se identifica como No");
        filas.Should().Contain(f => f.Id == anuladaId && f.Estado == "Sí",
            "la venta anulada se incluye y se identifica como Sí");
    }

    // ── Regresión: Rango() debe respetar 'desde' y 'hasta' (múltiples días) ──

    /// <summary>
    /// Semilla común para los tests de rango. Perímetro: 18/11 a 20/11.
    /// Se siembran operaciones en el PRIMER y ÚLTIMO día de negocio (y en el
    /// borde exacto de inicio, que en hora argentina es 03:00Z) e
    /// inmediatamente fuera del período (un segundo antes del primer día y
    /// exactamente en el límite exclusivo del último).
    /// </summary>
    private async Task<(int UsuarioId, int ProductoId, DateTime Desde, DateTime Hasta,
        int AntesId, int PrimeroId, int MedioId, int UltimoId, int DespuesId)> SeedRangoAsync()
    {
        var desde = new DateTime(2026, 11, 18);
        var hasta = desde.AddDays(2); // 20/11
        var usuarioId = await SeedUsuarioAsync();
        var productoId = await SeedProductoAsync(codigo: "RANGO-1");

        // Un segundo ANTES de que empiece el primer día de negocio
        // (17/11 23:59:59 AR = 18/11 02:59:59Z): queda fuera del rango.
        var antesId = await SeedVentaAsync(usuarioId, productoId, 1, 100,
            FechaNegocio.InicioDiaUtc(desde).AddSeconds(-1));
        // Borde exacto de inicio del primer día (18/11 00:00 AR = 03:00Z).
        var primeroId = await SeedVentaAsync(usuarioId, productoId, 1, 100,
            FechaNegocio.InicioDiaUtc(desde));
        var medioId = await SeedVentaAsync(usuarioId, productoId, 1, 100,
            desde.AddDays(1).AddHours(12));
        var ultimoId = await SeedVentaAsync(usuarioId, productoId, 1, 100,
            hasta.AddHours(23).AddMinutes(59).AddSeconds(59));   // 20/11 23:59:59
        // Exactamente en el límite exclusivo: ya pertenece al día 21/11.
        var despuesId = await SeedVentaAsync(usuarioId, productoId, 1, 100,
            FechaNegocio.FinDiaUtcExclusivo(hasta));

        return (usuarioId, productoId, desde, hasta,
            antesId, primeroId, medioId, ultimoId, despuesId);
    }

    [Fact]
    public async Task GetVentasPeriodo_VariosDias_IncluyePrimerYUltimoDiaYExcluyeFuera()
    {
        var s = await SeedRangoAsync();

        var informe = await _service.GetVentasPeriodoAsync(s.Desde, s.Hasta, null, null);

        informe.Cantidad.Should().Be(3,
            "deben entrar las ventas de los tres días del período");
        informe.TotalVendido.Should().Be(300m);
        informe.Ventas.Should().Contain(v => v.Id == s.PrimeroId, "venta del primer día a las 00:00:00");
        informe.Ventas.Should().Contain(v => v.Id == s.MedioId, "venta del día intermedio");
        informe.Ventas.Should().Contain(v => v.Id == s.UltimoId, "venta del último día a las 23:59:59");
        informe.Ventas.Should().NotContain(v => v.Id == s.AntesId, "fecha inmediatamente anterior");
        informe.Ventas.Should().NotContain(v => v.Id == s.DespuesId, "límite exclusivo del día siguiente");
        informe.Desde.Should().Be(FechaNegocio.InicioDiaUtc(s.Desde),
            "inicio del primer día de negocio (00:00 AR)");
        informe.Hasta.Should().Be(FechaNegocio.InicioDiaUtc(s.Hasta),
            "el DTO informa el último día de negocio incluido");
    }

    [Fact]
    public async Task GetVentasPeriodo_UnSoloDia_RespetaLimitesDelDia()
    {
        var s = await SeedRangoAsync();

        var informe = await _service.GetVentasPeriodoAsync(s.Hasta, s.Hasta, null, null);

        informe.Cantidad.Should().Be(1, "sólo la venta del último día");
        informe.Ventas.Single().Id.Should().Be(s.UltimoId);
        informe.Desde.Should().Be(FechaNegocio.InicioDiaUtc(s.Hasta));
        informe.Hasta.Should().Be(FechaNegocio.InicioDiaUtc(s.Hasta),
            "en un solo día desde y hasta coinciden (inicio del día de negocio)");
    }

    [Fact]
    public async Task GetGananciaPeriodo_VariosDias_IncluyePrimerYUltimoDia()
    {
        var s = await SeedRangoAsync();

        var informe = await _service.GetGananciaPeriodoAsync(s.Desde, s.Hasta);

        informe.TotalVendido.Should().Be(300m, "3 ventas × 100; ninguna del día anterior o posterior");
        informe.Desde.Should().Be(FechaNegocio.InicioDiaUtc(s.Desde));
        informe.Hasta.Should().Be(FechaNegocio.InicioDiaUtc(s.Hasta));
    }

    [Fact]
    public async Task GetMasVendidos_VariosDias_IncluyePrimerYUltimoDia()
    {
        var s = await SeedRangoAsync();

        var ranking = (await _service.GetMasVendidosAsync(s.Desde, s.Hasta, null)).ToList();

        ranking.Should().HaveCount(1);
        ranking[0].UnidadesVendidas.Should().Be(3, "una unidad por cada día del período");
        ranking[0].TotalVendido.Should().Be(300m);
    }

    [Fact]
    public async Task GetCajaPeriodo_VariosDias_IncluyeCajasDeTodosLosDias()
    {
        var desde = new DateTime(2026, 11, 18);
        var hasta = desde.AddDays(2);
        var usuarioId = await SeedUsuarioAsync();
        var antes = await SeedCajaAsync(usuarioId, 100,
            FechaNegocio.InicioDiaUtc(desde).AddSeconds(-1));
        var primero = await SeedCajaAsync(usuarioId, 200, FechaNegocio.InicioDiaUtc(desde));
        var ultimo = await SeedCajaAsync(usuarioId, 300, hasta.AddHours(20));
        var despues = await SeedCajaAsync(usuarioId, 400,
            FechaNegocio.FinDiaUtcExclusivo(hasta));

        var cajas = (await _service.GetCajaPeriodoAsync(desde, hasta)).ToList();

        cajas.Select(c => c.Id).Should().BeEquivalentTo(new[] { primero, ultimo });
        cajas.Select(c => c.Id).Should().NotContain(antes);
        cajas.Select(c => c.Id).Should().NotContain(despues);
    }

    [Fact]
    public async Task ExportarAsync_Ventas_VariosDias_IncluyePrimerYUltimoDia()
    {
        var s = await SeedRangoAsync();

        var bytes = await _service.ExportarAsync("ventas", s.Desde, s.Hasta);

        using var stream = new MemoryStream(bytes);
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheet(1);
        sheet.RangeUsed()!.RowCount().Should().Be(5, "título + encabezados + 3 ventas del período");
        var ids = Enumerable.Range(3, 3).Select(r => sheet.Cell(r, 1).GetValue<int>()).ToList();
        ids.Should().BeEquivalentTo(new[] { s.PrimeroId, s.MedioId, s.UltimoId });
        ids.Should().NotContain(s.AntesId).And.NotContain(s.DespuesId);
    }

    [Fact]
    public async Task ExportarAsync_InformesDiarios_VariosDias_GeneraUnaFilaPorDia()
    {
        var s = await SeedRangoAsync();

        var bytes = await _service.ExportarAsync("informes-diarios", s.Desde, s.Hasta);

        using var stream = new MemoryStream(bytes);
        using var workbook = new XLWorkbook(stream);
        workbook.Worksheet(1).RangeUsed()!.RowCount().Should().Be(5,
            "título + encabezados + un resumen por cada uno de los 3 días");
    }

    [Fact]
    public async Task ExportarAsync_Ganancias_VariosDias_GeneraUnaFilaPorDia()
    {
        var s = await SeedRangoAsync();

        var bytes = await _service.ExportarAsync("ganancias", s.Desde, s.Hasta);

        using var stream = new MemoryStream(bytes);
        using var workbook = new XLWorkbook(stream);
        workbook.Worksheet(1).RangeUsed()!.RowCount().Should().Be(5,
            "título + encabezados + una ganancia por cada uno de los 3 días");
    }

    [Fact]
    public async Task ExportarAsync_IngresosMercaderia_VariosDias_ExcluyeLimiteSuperiorDelDiaSiguiente()
    {
        var rubro = new Rubro { Nombre = $"Rubro {Guid.NewGuid():N}"[..14], Descripcion = "t" };
        var proveedor = new Proveedor { RazonSocial = "Proveedor rango" };
        _context.AddRange(rubro, proveedor);
        await _context.SaveChangesAsync();
        var producto = new Producto
        {
            Nombre = "Producto rango",
            Codigo = $"RNG-{Guid.NewGuid():N}"[..9],
            RubroId = rubro.Id,
            PrecioVenta = 20m,
            Costo = 10m,
            StockMinimo = 1
        };
        _context.Productos.Add(producto);
        await _context.SaveChangesAsync();

        var desde = new DateTime(2026, 11, 18, 0, 0, 0, DateTimeKind.Utc);
        var hasta = desde.AddDays(2); // 20/11

        IngresoMercaderia Compra(DateTime fecha) => new()
        {
            Fecha = fecha,
            ProveedorId = proveedor.Id,
            Detalles = new List<DetalleIngresoMercaderia>
            {
                new() { ProductoId = producto.Id, Cantidad = 1, CostoUnitario = 10m }
            }
        };

        _context.IngresosMercaderia.AddRange(
            Compra(FechaNegocio.InicioDiaUtc(desde).AddSeconds(-1)),       // fuera (antes)
            Compra(FechaNegocio.InicioDiaUtc(desde)),                      // borde de inicio: dentro
            Compra(hasta.AddHours(23)),                                    // último día
            Compra(FechaNegocio.FinDiaUtcExclusivo(hasta)));               // límite exclusivo: fuera
        await _context.SaveChangesAsync();

        var bytes = await _service.ExportarAsync("ingresos-mercaderia", desde, hasta);

        using var stream = new MemoryStream(bytes);
        using var workbook = new XLWorkbook(stream);
        workbook.Worksheet(1).RangeUsed()!.RowCount().Should().Be(4,
            "título + encabezados + 2 compras dentro del rango; la del día siguiente se excluye");
    }

    // ── Zona horaria de negocio (America/Argentina/Buenos_Aires) ────────────

    [Fact]
    public async Task GetVentasPeriodo_Frontera2330Argentina_IncluyeElDiaLocal()
    {
        var dia = new DateTime(2026, 11, 20);
        var usuarioId = await SeedUsuarioAsync();
        var productoId = await SeedProductoAsync(codigo: "FRON-1");

        // 20/11 23:30 AR = 21/11 02:30 UTC → pertenece al día 20.
        var ultimaHora = await SeedVentaAsync(usuarioId, productoId, 1, 100,
            new DateTime(2026, 11, 21, 2, 30, 0, DateTimeKind.Utc));
        // 21/11 00:30 AR = 21/11 03:30 UTC → pertenece al día 21 (fuera).
        var madrugada = await SeedVentaAsync(usuarioId, productoId, 1, 100,
            new DateTime(2026, 11, 21, 3, 30, 0, DateTimeKind.Utc));

        var informe = await _service.GetVentasPeriodoAsync(dia, dia, null, null);

        informe.Cantidad.Should().Be(1,
            "la venta de las 23:30 AR entra en su día; la de las 00:30 AR del día siguiente no");
        informe.Ventas.Should().Contain(v => v.Id == ultimaHora);
        informe.Ventas.Should().NotContain(v => v.Id == madrugada);
    }

    [Fact]
    public async Task GetResumenDiario_DiaDeNegocioArgentina_NoSeSolapaConElSiguiente()
    {
        var dia = new DateTime(2026, 11, 20);
        var usuarioId = await SeedUsuarioAsync();
        var productoId = await SeedProductoAsync(codigo: "FRON-2");

        // 20/11 23:30 AR → cuenta en el resumen del 20.
        await SeedVentaAsync(usuarioId, productoId, 2, 100,
            new DateTime(2026, 11, 21, 2, 30, 0, DateTimeKind.Utc));
        // 21/11 00:30 AR → NO cuenta en el resumen del 20.
        await SeedVentaAsync(usuarioId, productoId, 5, 100,
            new DateTime(2026, 11, 21, 3, 30, 0, DateTimeKind.Utc));

        var resumen = await _service.GetResumenDiarioAsync(dia);

        resumen.TotalVentas.Should().Be(200m, "sólo la venta de las 23:30 AR");
        resumen.CantidadVentas.Should().Be(1);
        resumen.Fecha.Should().Be(FechaNegocio.InicioDiaUtc(dia));
    }

    [Fact]
    public async Task ExportarAsync_DiarioMasDe90Dias_LanzaBusinessRule()
    {
        // Evita el N+1 de una consulta por día en rangos de meses.
        var act = () => _service.ExportarAsync("informes-diarios",
            new DateTime(2026, 1, 1), new DateTime(2026, 6, 30));
        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("*90*");

        var act2 = () => _service.ExportarAsync("ganancias",
            new DateTime(2026, 1, 1), new DateTime(2026, 6, 30));
        await act2.Should().ThrowAsync<BusinessRuleException>().WithMessage("*90*");
    }
}
