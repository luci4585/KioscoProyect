using FluentAssertions;
using Kiosco.Application.Configuration;
using Kiosco.Application.DTOs;
using Kiosco.Application.Services;
using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Infrastructure.Persistence.Context;
using Kiosco.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Kiosco.Tests.UnitTests;

/// <summary>
/// Tests de la cuenta corriente de proveedores: pagos, conciliación,
/// histórico vs saldo confirmado, anulación de compras y garantías de
/// caja/stock. Sobre base de datos en memoria (SDD §30.10).
/// </summary>
public class PagoProveedorServiceTests : IDisposable
{
    // Corte de activación usado por los tests (UTC).
    private const string CorteUtc = "2026-12-01T18:00:00Z";

    private readonly KioscoDbContext _context;
    private readonly PagoProveedorService _service;
    private readonly IngresoMercaderiaService _ingresoService;

    public PagoProveedorServiceTests()
    {
        var options = new DbContextOptionsBuilder<KioscoDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        _context = new KioscoDbContext(options);
        _service = new PagoProveedorService(
            new PagoProveedorRepository(_context),
            new ProveedorRepository(_context),
            new IngresoMercaderiaRepository(_context),
            new CajaRepository(_context),
            new CuentaCorrienteOptions { FechaInicioSeguimiento = CorteUtc });

        // Para anular compras dentro de los escenarios de cuenta corriente.
        _ingresoService = new IngresoMercaderiaService(
            new IngresoMercaderiaRepository(_context),
            new ProveedorRepository(_context),
            new ProductoRepository(_context),
            new StockRepository(_context));
    }

    public void Dispose() => _context.Dispose();

    private async Task<int> SeedUsuarioAsync()
    {
        var rol = new Rol { Nombre = $"Rol {Guid.NewGuid():N}"[..14], Descripcion = "t" };
        _context.Roles.Add(rol);
        await _context.SaveChangesAsync();

        var usuario = new Usuario
        {
            Nombre = "Pagos",
            Apellido = "Test",
            NombreUsuario = $"pag{Guid.NewGuid():N}"[..12],
            Email = $"pagos-{Guid.NewGuid():N}@test.local",
            FirebaseUid = $"uid-{Guid.NewGuid():N}",
            RolId = rol.Id
        };
        _context.Usuarios.Add(usuario);
        await _context.SaveChangesAsync();
        return usuario.Id;
    }

    private async Task<int> SeedProveedorAsync(string razonSocial = "Proveedor Cuenta")
    {
        var proveedor = new Proveedor { RazonSocial = razonSocial, Cuit = "30999888776" };
        _context.Proveedores.Add(proveedor);
        await _context.SaveChangesAsync();
        return proveedor.Id;
    }

    private async Task<int> SeedCajaAbiertaAsync(int usuarioId)
    {
        var caja = new Caja
        {
            FechaApertura = DateTime.UtcNow,
            MontoInicial = 1000,
            Abierta = true,
            UsuarioAperturaId = usuarioId
        };
        _context.Cajas.Add(caja);
        await _context.SaveChangesAsync();
        return caja.Id;
    }

    /// <summary>Compra con un detalle: total = cantidad × costoUnitario.</summary>
    private async Task<int> SeedCompraAsync(int proveedorId, DateTime fecha, int cantidad, decimal costo)
    {
        var rubro = new Rubro { Nombre = $"Rubro {Guid.NewGuid():N}"[..14], Descripcion = "t" };
        _context.Rubros.Add(rubro);
        await _context.SaveChangesAsync();

        var producto = new Producto
        {
            Nombre = "Producto Cuenta",
            Codigo = $"CC-{Guid.NewGuid():N}"[..9],
            RubroId = rubro.Id,
            PrecioVenta = costo + 10,
            Costo = costo,
            StockMinimo = 1
        };
        _context.Productos.Add(producto);
        await _context.SaveChangesAsync();

        _context.Stocks.Add(new Stock { ProductoId = producto.Id, Cantidad = 100 });
        await _context.SaveChangesAsync();

        var compra = new IngresoMercaderia
        {
            Fecha = fecha,
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderia>
            {
                new() { ProductoId = producto.Id, Cantidad = cantidad, CostoUnitario = costo }
            }
        };
        _context.IngresosMercaderia.Add(compra);
        await _context.SaveChangesAsync();
        return compra.Id;
    }

    // ── Registro de pagos ───────────────────────────────────────────────────

    [Fact]
    public async Task RegistrarPago_CreaPagoYUnEgresoDeCaja_SinAplicar()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync();
        await SeedCajaAbiertaAsync(usuarioId);

        var pago = await _service.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 500, Referencia = "TR-001" }, usuarioId);

        pago.Monto.Should().Be(500);
        pago.MontoAplicado.Should().Be(0);
        pago.MontoSinAplicar.Should().Be(500, "el pago entero queda como crédito");
        pago.Estado.Should().Be(CuentaCorrienteEstados.PagoNoAplicado);

        // 1 pago = 1 egreso de caja (nunca dos).
        (await _context.MovimientosCaja.CountAsync()).Should().Be(1);
        var movimiento = await _context.MovimientosCaja.SingleAsync();
        movimiento.TipoMovimiento.Should().Be("Egreso");
        movimiento.Monto.Should().Be(500);

        // El pago quedó persistido (no sólo el movimiento) y referencia su egreso.
        var filaPago = await _context.PagoProveedores.SingleAsync();
        (await _context.PagoProveedores.CountAsync()).Should().Be(1, "el pago debe guardarse junto al egreso");
        filaPago.ProveedorId.Should().Be(proveedorId, "el pago queda asociado al proveedor");
        filaPago.MovimientoCajaId.Should().Be(movimiento.Id,
            "el pago debe referenciar su egreso de caja (regresión: MovimientoCajaId no puede quedar en 0)");

        var cuenta = await _service.GetCuentaCorrienteAsync(proveedorId);
        cuenta.CreditoSinAplicar.Should().Be(500);
        cuenta.SaldoConfirmado.Should().Be(0, "sin compras bajo seguimiento no hay deuda confirmada");
    }

    [Fact]
    public async Task RegistrarPago_SinCajaAbierta_LanzaBusinessRule_NoCreaNada()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync();

        var act = () => _service.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 100 }, usuarioId);

        await act.Should().ThrowAsync<BusinessRuleException>();
        (await _context.PagoProveedores.CountAsync()).Should().Be(0);
        (await _context.MovimientosCaja.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task RegistrarPago_ReferenciaDuplicada_LanzaBusinessRule()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync();
        await SeedCajaAbiertaAsync(usuarioId);

        await _service.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 300, Referencia = "TR-DUP" }, usuarioId);

        var act = () => _service.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 300, Referencia = "TR-DUP" }, usuarioId);

        await act.Should().ThrowAsync<BusinessRuleException>();
        (await _context.PagoProveedores.CountAsync()).Should().Be(1, "no debe duplicarse");
        (await _context.MovimientosCaja.CountAsync()).Should().Be(1, "no debe duplicarse el egreso");
    }

    [Fact]
    public async Task RegistrarPago_ProveedorInactivo_DeudaHistoricaSigueSiendoPagable()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync();
        await SeedCajaAbiertaAsync(usuarioId);
        var compraId = await SeedCompraAsync(
            proveedorId, new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc), 10, 10m);

        // Proveedor dado de baja con deuda pendiente: el pago NO debe bloquearse.
        var proveedor = await _context.Proveedores.FindAsync(proveedorId);
        proveedor!.Activo = false;
        await _context.SaveChangesAsync();

        var antes = await _service.GetCuentaCorrienteAsync(proveedorId);
        antes.SaldoConfirmado.Should().Be(100m);

        var pago = await _service.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 40 }, usuarioId);
        var cuenta = await _service.AplicarAsync(pago.Id, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 40 }
            }
        });

        cuenta.Compras.Single(c => c.Id == compraId).Pagado.Should().Be(40m);
        cuenta.SaldoConfirmado.Should().Be(60m, "se paga la deuda anterior sin reactivar");
        (await _context.Proveedores.FindAsync(proveedorId))!.Activo.Should().BeFalse();
    }

    // ── Conciliación ────────────────────────────────────────────────────────

    [Fact]
    public async Task Aplicar_ACompraBajoSeguimiento_EstadosYPagos()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync();
        await SeedCajaAbiertaAsync(usuarioId);
        // Después del corte (2026-12-01T18:00Z) ⇒ bajo seguimiento.
        var compraId = await SeedCompraAsync(proveedorId, new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc), 10, 10m);

        var pago = await _service.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 40 }, usuarioId);

        var cuenta = await _service.AplicarAsync(pago.Id, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 40 }
            }
        });

        var compra = cuenta.Compras.Single(c => c.Id == compraId);
        compra.Estado.Should().Be(CuentaCorrienteEstados.Parcial);
        compra.Pagado.Should().Be(40);
        compra.Saldo.Should().Be(60);
        cuenta.SaldoConfirmado.Should().Be(60, "100 − 40");
        cuenta.CreditoSinAplicar.Should().Be(0);

        var pagoDto = cuenta.Pagos.Single();
        pagoDto.Estado.Should().Be(CuentaCorrienteEstados.PagoAplicado);
        pagoDto.MontoSinAplicar.Should().Be(0);

        // Conciliar NO genera movimientos de caja nuevos (el egreso ya existe).
        (await _context.MovimientosCaja.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Aplicar_RepartoEnVariasCompras_UnSoloEgresoDeCaja()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync();
        await SeedCajaAbiertaAsync(usuarioId);
        var compraA = await SeedCompraAsync(proveedorId, new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc), 10, 10m); // 100
        var compraB = await SeedCompraAsync(proveedorId, new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc), 5, 10m);  // 50

        var pago = await _service.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 150 }, usuarioId);

        var cuenta = await _service.AplicarAsync(pago.Id, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraA, Monto = 100 },
                new() { IngresoMercaderiaId = compraB, Monto = 50 }
            }
        });

        cuenta.Compras.Single(c => c.Id == compraA).Estado.Should().Be(CuentaCorrienteEstados.Pagada);
        cuenta.Compras.Single(c => c.Id == compraB).Estado.Should().Be(CuentaCorrienteEstados.Pagada);
        cuenta.SaldoConfirmado.Should().Be(0);
        cuenta.CreditoSinAplicar.Should().Be(0);

        // Un solo movimiento de caja para todo el reparto.
        (await _context.MovimientosCaja.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Aplicar_QueExcedeElRestoDelPago_LanzaBusinessRule_SinFilas()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync();
        await SeedCajaAbiertaAsync(usuarioId);
        var compraId = await SeedCompraAsync(proveedorId, new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc), 10, 10m);

        var pago = await _service.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 100 }, usuarioId);

        var act = () => _service.AplicarAsync(pago.Id, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 150 }
            }
        });

        await act.Should().ThrowAsync<BusinessRuleException>();
        (await _context.PagoProveedorAplicaciones.CountAsync()).Should().Be(0, "no debe quedar aplicación parcial");
    }

    [Fact]
    public async Task Aplicar_QueExcedeElTotalDeLaCompra_LanzaBusinessRule()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync();
        await SeedCajaAbiertaAsync(usuarioId);
        var compraId = await SeedCompraAsync(proveedorId, new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc), 10, 10m); // total 100

        var pago = await _service.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 200 }, usuarioId);

        var act = () => _service.AplicarAsync(pago.Id, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 150 }
            }
        });

        await act.Should().ThrowAsync<BusinessRuleException>();
        (await _context.PagoProveedorAplicaciones.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Aplicar_ACompraDeOtroProveedor_LanzaBusinessRule()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorUno = await SeedProveedorAsync("Proveedor Uno");
        var proveedorDos = await SeedProveedorAsync("Proveedor Dos");
        await SeedCajaAbiertaAsync(usuarioId);
        var compraAjena = await SeedCompraAsync(proveedorDos, new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc), 10, 10m);

        var pago = await _service.RegistrarPagoAsync(proveedorUno,
            new PagoProveedorCreateDto { Monto = 100 }, usuarioId);

        var act = () => _service.AplicarAsync(pago.Id, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraAjena, Monto = 10 }
            }
        });

        await act.Should().ThrowAsync<BusinessRuleException>();
        (await _context.PagoProveedorAplicaciones.CountAsync()).Should().Be(0);
    }

    // ── Histórico vs saldo confirmado ───────────────────────────────────────

    [Fact]
    public async Task Historica_SinAplicaciones_NoEsDeudaConfirmada()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync();
        await SeedCajaAbiertaAsync(usuarioId);
        // Antes del corte (2026-12-01T18:00Z) ⇒ histórica.
        var compraId = await SeedCompraAsync(proveedorId, new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc), 10, 10m); // 100

        var cuenta = await _service.GetCuentaCorrienteAsync(proveedorId);

        var compra = cuenta.Compras.Single(c => c.Id == compraId);
        compra.Estado.Should().Be(CuentaCorrienteEstados.SinInformacion);
        compra.Pagado.Should().BeNull("no se muestra pagado en una histórica sin datos");
        compra.Saldo.Should().BeNull("no se muestra como deuda confirmada");
        compra.Historica.Should().BeTrue();

        cuenta.HistoricoNoConciliado.Should().Be(100, "va al bloque histórico, no al confirmado");
        cuenta.TotalComprasSeguimiento.Should().Be(0);
        cuenta.SaldoConfirmado.Should().Be(0, "una histórica nunca entra en el saldo confirmado");
    }

    [Fact]
    public async Task Historica_ConAplicacionParcial_MuestraSaldoRestante_SinTocarSaldoConfirmado()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync();
        await SeedCajaAbiertaAsync(usuarioId);
        var compraId = await SeedCompraAsync(proveedorId, new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc), 10, 10m); // 100

        var pago = await _service.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 40 }, usuarioId);

        var cuenta = await _service.AplicarAsync(pago.Id, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 40 }
            }
        });

        var compra = cuenta.Compras.Single(c => c.Id == compraId);
        compra.Estado.Should().Be(CuentaCorrienteEstados.HistoricaParcial);
        compra.Pagado.Should().Be(40);
        compra.Saldo.Should().Be(60, "el saldo restante se muestra con claridad");

        // No desaparece: sale del bloque "no conciliado" y aparece como saldo
        // restante histórico; y NO se mezcla con el saldo confirmado.
        cuenta.HistoricoNoConciliado.Should().Be(0);
        cuenta.HistoricoSaldoRestante.Should().Be(60);
        cuenta.TotalComprasSeguimiento.Should().Be(0);
        cuenta.SaldoConfirmado.Should().Be(0, "no se asume deuda confirmada");

        // Conciliar no creó movimientos nuevos y el stock quedó intacto.
        (await _context.MovimientosCaja.CountAsync()).Should().Be(1);
        var stock = await _context.Stocks.SingleAsync();
        stock.Cantidad.Should().Be(100, "el pago jamás modifica stock");
    }

    [Fact]
    public async Task Historica_ConAplicacionTotal_EstadoHistoricaPagada()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync();
        await SeedCajaAbiertaAsync(usuarioId);
        var compraId = await SeedCompraAsync(proveedorId, new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc), 10, 10m);

        var pago = await _service.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 100 }, usuarioId);

        var cuenta = await _service.AplicarAsync(pago.Id, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 100 }
            }
        });

        var compra = cuenta.Compras.Single(c => c.Id == compraId);
        compra.Estado.Should().Be(CuentaCorrienteEstados.HistoricaPagada);
        compra.Saldo.Should().Be(0);
        cuenta.HistoricoSaldoRestante.Should().Be(0);
        cuenta.HistoricoNoConciliado.Should().Be(0);
        cuenta.SaldoConfirmado.Should().Be(0);
    }

    // ── Fecha de corte ──────────────────────────────────────────────────────

    [Fact]
    public async Task Corte_NoDefinido_TodoEsHistorico_ModoConservador()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync();
        await SeedCajaAbiertaAsync(usuarioId);
        var compraId = await SeedCompraAsync(proveedorId, DateTime.UtcNow, 10, 10m);

        var service = new PagoProveedorService(
            new PagoProveedorRepository(_context),
            new ProveedorRepository(_context),
            new IngresoMercaderiaRepository(_context),
            new CajaRepository(_context),
            new CuentaCorrienteOptions { FechaInicioSeguimiento = "" });

        var cuenta = await service.GetCuentaCorrienteAsync(proveedorId);

        cuenta.FechaInicioSeguimiento.Should().BeNull("sin corte válido no hay seguimiento");
        var compra = cuenta.Compras.Single(c => c.Id == compraId);
        compra.Estado.Should().Be(CuentaCorrienteEstados.SinInformacion,
            "ninguna compra se considera bajo seguimiento hasta definir el corte");
        cuenta.SaldoConfirmado.Should().Be(0);
        cuenta.HistoricoNoConciliado.Should().Be(100);
    }

    [Fact]
    public async Task Corte_FechaYHora_AntesEsHistorica_DespuesEsSeguimiento()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync();
        await SeedCajaAbiertaAsync(usuarioId);

        // Corte = 2026-12-01T18:00:00Z (medianoche en algunos husos).
        var justoAntes = new DateTime(2026, 12, 1, 17, 59, 59, DateTimeKind.Utc);
        var justoDespues = new DateTime(2026, 12, 1, 18, 0, 0, DateTimeKind.Utc);
        var alDiaSiguiente = new DateTime(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc);

        var compraAntes = await SeedCompraAsync(proveedorId, justoAntes, 10, 10m);
        var compraEnCorte = await SeedCompraAsync(proveedorId, justoDespues, 10, 10m);
        var compraDespues = await SeedCompraAsync(proveedorId, alDiaSiguiente, 10, 10m);

        var cuenta = await _service.GetCuentaCorrienteAsync(proveedorId);

        cuenta.Compras.Single(c => c.Id == compraAntes).Estado
            .Should().Be(CuentaCorrienteEstados.SinInformacion, "un segundo antes del corte es histórico");
        cuenta.Compras.Single(c => c.Id == compraEnCorte).Estado
            .Should().Be(CuentaCorrienteEstados.Pendiente, "el corte es inclusivo (>=) y queda bajo seguimiento");
        cuenta.Compras.Single(c => c.Id == compraDespues).Estado
            .Should().Be(CuentaCorrienteEstados.Pendiente, "del día siguiente va al seguimiento");
        cuenta.SaldoConfirmado.Should().Be(200, "las dos bajo seguimiento (200) menos pagos aplicados (0)");
        cuenta.HistoricoNoConciliado.Should().Be(100, "sólo la anterior al corte");
    }

    // ── Resumen para el listado de proveedores (Etapa 2) ────────────────────

    [Fact]
    public async Task GetResumenSaldosAsync_SinCompras_EstaSinMovimientos()
    {
        var proveedorId = await SeedProveedorAsync("Proveedor Sin Movimientos");

        var resumen = (await _service.GetResumenSaldosAsync())
            .Single(r => r.ProveedorId == proveedorId);

        resumen.SaldoPendiente.Should().Be(0m);
        resumen.EstadoCuenta.Should().Be(CuentaCorrienteEstados.SinMovimientos);
        resumen.FechaUltimaCompra.Should().BeNull("todavía no registró compras");
    }

    [Fact]
    public async Task GetResumenSaldosAsync_CompraHistoricaSinPagos_PendienteDeConciliar()
    {
        var proveedorId = await SeedProveedorAsync("Proveedor Histórico");
        var fecha = new DateTime(2026, 11, 15, 0, 0, 0, DateTimeKind.Utc);
        await SeedCompraAsync(proveedorId, fecha, cantidad: 2, costo: 50m);

        var resumen = (await _service.GetResumenSaldosAsync())
            .Single(r => r.ProveedorId == proveedorId);

        resumen.SaldoPendiente.Should().Be(0m,
            "las compras anteriores al corte no son deuda confirmada hasta conciliarlas");
        resumen.EstadoCuenta.Should().Be(CuentaCorrienteEstados.PendienteConciliar,
            "hay compras pendientes de reconciliar y no se ocultan");
        resumen.FechaUltimaCompra.Should().Be(fecha);
    }

    [Fact]
    public async Task GetResumenSaldosAsync_CompraBajoSeguimiento_DebeElTotal()
    {
        var proveedorId = await SeedProveedorAsync("Proveedor Seguimiento");
        await SeedCompraAsync(
            proveedorId, new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc),
            cantidad: 4, costo: 25m);

        var resumen = (await _service.GetResumenSaldosAsync())
            .Single(r => r.ProveedorId == proveedorId);

        resumen.SaldoPendiente.Should().Be(100m, "4 unidades × 25 y sin pagos aplicados");
        resumen.EstadoCuenta.Should().Be(CuentaCorrienteEstados.ConDeuda);
        resumen.FechaUltimaCompra.Should().NotBeNull();
    }

    // ── Compras históricas parcialmente pagadas (corrección) ────────────────

    /// <summary>
    /// Aplica un pago a una compra y devuelve el pago creado. Requiere caja
    /// abierta (misma vía que usa la aplicación real de pagos).
    /// </summary>
    private async Task<int> PagarYAplicarAsync(
        int usuarioId, int proveedorId, int compraId, decimal monto)
    {
        var pago = await _service.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = monto }, usuarioId);

        await _service.AplicarAsync(pago.Id, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = monto }
            }
        });

        return pago.Id;
    }

    [Fact]
    public async Task GetResumenSaldosAsync_CompraHistoricaParcialmentePagada_PendienteDeConciliar()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Proveedor Histórico Parcial");
        await SeedCajaAbiertaAsync(usuarioId);

        // Antes del corte ⇒ histórica. Total = 10 × 10 = 100.
        var compraId = await SeedCompraAsync(
            proveedorId, new DateTime(2026, 11, 15, 0, 0, 0, DateTimeKind.Utc),
            cantidad: 10, costo: 10m);
        await PagarYAplicarAsync(usuarioId, proveedorId, compraId, 40m);

        var resumen = (await _service.GetResumenSaldosAsync())
            .Single(r => r.ProveedorId == proveedorId);

        resumen.EstadoCuenta.Should().Be(CuentaCorrienteEstados.PendienteConciliar,
            "quedan 60 sin pagar: también necesita reconciliación");
        resumen.SaldoPendiente.Should().Be(0m,
            "las históricas no forman deuda confirmada y lo ya pagado no se vuelve a contar");
        resumen.FechaUltimaCompra.Should().NotBeNull();
    }

    [Fact]
    public async Task GetResumenSaldosAsync_CompraHistoricaTotalmentePagada_EstaAlDia()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Proveedor Histórico Pagado");
        await SeedCajaAbiertaAsync(usuarioId);

        // Histórica de 100 pagada en su totalidad.
        var compraId = await SeedCompraAsync(
            proveedorId, new DateTime(2026, 11, 15, 0, 0, 0, DateTimeKind.Utc),
            cantidad: 10, costo: 10m);
        await PagarYAplicarAsync(usuarioId, proveedorId, compraId, 100m);

        var resumen = (await _service.GetResumenSaldosAsync())
            .Single(r => r.ProveedorId == proveedorId);

        resumen.EstadoCuenta.Should().Be(CuentaCorrienteEstados.AlDia,
            "una histórica totalmente pagada no queda pendiente de conciliar");
        resumen.SaldoPendiente.Should().Be(0m);
    }

    [Fact]
    public async Task GetResumenSaldosAsync_HistoricaParcialYCompraDeSeguimiento_NoMezclaImportes()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Proveedor Mixto");
        await SeedCajaAbiertaAsync(usuarioId);

        // Histórica de 100 con 40 pagados (antes del corte) …
        var compraHistorica = await SeedCompraAsync(
            proveedorId, new DateTime(2026, 11, 15, 0, 0, 0, DateTimeKind.Utc),
            cantidad: 10, costo: 10m);
        await PagarYAplicarAsync(usuarioId, proveedorId, compraHistorica, 40m);

        // … y una de seguimiento de 200 sin pagar (después del corte).
        await SeedCompraAsync(
            proveedorId, new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc),
            cantidad: 20, costo: 10m);

        var resumen = (await _service.GetResumenSaldosAsync())
            .Single(r => r.ProveedorId == proveedorId);

        resumen.SaldoPendiente.Should().Be(200m,
            "sólo la deuda del período de seguimiento; la histórica no se suma");
        resumen.EstadoCuenta.Should().Be(CuentaCorrienteEstados.ConDeudaYPendienteConciliar,
            "hay deuda confirmada y además histórico por conciliar");
    }

    [Fact]
    public async Task GetResumenSaldosAsync_SaldoPendiente_CoincideConSaldoConfirmadoDelDetalle()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Proveedor Consistente");
        await SeedCajaAbiertaAsync(usuarioId);

        var compraHistorica = await SeedCompraAsync(
            proveedorId, new DateTime(2026, 11, 15, 0, 0, 0, DateTimeKind.Utc),
            cantidad: 10, costo: 10m);                       // histórica: 100
        var compraSeguimiento = await SeedCompraAsync(
            proveedorId, new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc),
            cantidad: 20, costo: 10m);                       // seguimiento: 200

        // Un solo pago de 90: 40 a la histórica y 50 a la de seguimiento.
        var pago = await _service.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 90m }, usuarioId);
        await _service.AplicarAsync(pago.Id, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraHistorica, Monto = 40m },
                new() { IngresoMercaderiaId = compraSeguimiento, Monto = 50m }
            }
        });

        var resumen = (await _service.GetResumenSaldosAsync())
            .Single(r => r.ProveedorId == proveedorId);
        var cuenta = await _service.GetCuentaCorrienteAsync(proveedorId);

        resumen.SaldoPendiente.Should().Be(cuenta.SaldoConfirmado,
            "el listado y el detalle deben calcular la deuda confirmada igual");
        resumen.SaldoPendiente.Should().Be(150m, "200 de seguimiento − 50 aplicados");
        resumen.EstadoCuenta.Should().Be(CuentaCorrienteEstados.ConDeudaYPendienteConciliar);
        cuenta.CreditoSinAplicar.Should().Be(0m, "el crédito no se descuenta de la deuda");
    }

    // ── Aplicación automática (Etapa 3) ─────────────────────────────────────

    /// <summary>Fecha del período de seguimiento (después del corte).</summary>
    private static DateTime DespuesDelCorte(int dia) =>
        new DateTime(2026, 12, dia, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Fecha histórica (antes del corte 2026-12-01T18:00Z).</summary>
    private static DateTime AntesDelCorte(int dia) =>
        new DateTime(2026, 11, dia, 0, 0, 0, DateTimeKind.Utc);

    private async Task<int> PagarAsync(int usuarioId, int proveedorId, decimal monto) =>
        (await _service.RegistrarPagoAsync(
            proveedorId, new PagoProveedorCreateDto { Monto = monto }, usuarioId)).Id;

    [Fact]
    public async Task AplicarAutomatica_UnaSolaCompra_AplicaElImporteCompleto()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Auto Una Compra");
        await SeedCajaAbiertaAsync(usuarioId);
        var compraId = await SeedCompraAsync(proveedorId, DespuesDelCorte(2), 10, 10m); // 100

        var pagoId = await PagarAsync(usuarioId, proveedorId, 60m);
        var cuenta = await _service.AplicarAutomaticaAsync(pagoId);

        var compra = cuenta.Compras.Single(c => c.Id == compraId);
        compra.Pagado.Should().Be(60m);
        compra.Saldo.Should().Be(40m);
        compra.Estado.Should().Be(CuentaCorrienteEstados.Parcial);

        var pago = cuenta.Pagos.Single(p => p.Id == pagoId);
        pago.MontoAplicado.Should().Be(60m);
        pago.MontoSinAplicar.Should().Be(0m);
        cuenta.CreditoSinAplicar.Should().Be(0m);
    }

    [Fact]
    public async Task AplicarAutomatica_DistribuyeEntreVariasCompras()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Auto Varias Compras");
        await SeedCajaAbiertaAsync(usuarioId);
        var compraA = await SeedCompraAsync(proveedorId, DespuesDelCorte(2), 10, 10m); // 100
        var compraB = await SeedCompraAsync(proveedorId, DespuesDelCorte(3), 5, 10m);  // 50
        var compraC = await SeedCompraAsync(proveedorId, DespuesDelCorte(4), 3, 10m);  // 30

        var pagoId = await PagarAsync(usuarioId, proveedorId, 120m);
        var cuenta = await _service.AplicarAutomaticaAsync(pagoId);

        cuenta.Compras.Single(c => c.Id == compraA).Estado
            .Should().Be(CuentaCorrienteEstados.Pagada, "la más antigua se cubre primero");
        cuenta.Compras.Single(c => c.Id == compraA).Pagado.Should().Be(100m);

        var parcial = cuenta.Compras.Single(c => c.Id == compraB);
        parcial.Pagado.Should().Be(20m);
        parcial.Saldo.Should().Be(30m);
        parcial.Estado.Should().Be(CuentaCorrienteEstados.Parcial);

        var sinAlcanzar = cuenta.Compras.Single(c => c.Id == compraC);
        sinAlcanzar.Pagado.Should().Be(0m, "el pago se agotó en la segunda compra");
        sinAlcanzar.Estado.Should().Be(CuentaCorrienteEstados.Pendiente);

        cuenta.CreditoSinAplicar.Should().Be(0m, "120 aplicados íntegros");
    }

    [Fact]
    public async Task AplicarAutomatica_UltimaCompraAlcanzadaQuedaParcial()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Auto Ultima Parcial");
        await SeedCajaAbiertaAsync(usuarioId);
        var compraA = await SeedCompraAsync(proveedorId, DespuesDelCorte(2), 4, 10m);  // 40
        var compraB = await SeedCompraAsync(proveedorId, DespuesDelCorte(3), 10, 10m); // 100

        var pagoId = await PagarAsync(usuarioId, proveedorId, 60m);
        var cuenta = await _service.AplicarAutomaticaAsync(pagoId);

        cuenta.Compras.Single(c => c.Id == compraA).Estado
            .Should().Be(CuentaCorrienteEstados.Pagada);
        cuenta.Compras.Single(c => c.Id == compraA).Pagado.Should().Be(40m);

        // Sólo alcanza para 20 de los 100 que adeuda la última.
        var ultima = cuenta.Compras.Single(c => c.Id == compraB);
        ultima.Pagado.Should().Be(20m);
        ultima.Saldo.Should().Be(80m);
        ultima.Estado.Should().Be(CuentaCorrienteEstados.Parcial);
        cuenta.CreditoSinAplicar.Should().Be(0m);
    }

    [Fact]
    public async Task AplicarAutomatica_SobranteQuedaComoCreditoSinAplicar()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Auto Sobrante");
        await SeedCajaAbiertaAsync(usuarioId);
        await SeedCompraAsync(proveedorId, DespuesDelCorte(2), 5, 10m); // 50

        var pagoId = await PagarAsync(usuarioId, proveedorId, 80m);
        var cuenta = await _service.AplicarAutomaticaAsync(pagoId);

        var pago = cuenta.Pagos.Single(p => p.Id == pagoId);
        pago.MontoAplicado.Should().Be(50m);
        pago.MontoSinAplicar.Should().Be(30m, "el sobrante se conserva");
        pago.Estado.Should().Be(CuentaCorrienteEstados.PagoParcial);
        cuenta.CreditoSinAplicar.Should().Be(30m);
    }

    [Fact]
    public async Task AplicarAutomatica_AplicaDeLaCompraMasAntiguaALaMasReciente()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Auto Orden");
        await SeedCajaAbiertaAsync(usuarioId);

        // Creadas fuera de orden: el ordenamiento debe ser por fecha.
        var masReciente = await SeedCompraAsync(proveedorId, DespuesDelCorte(5), 10, 10m); // 100
        var masAntigua = await SeedCompraAsync(proveedorId, DespuesDelCorte(2), 10, 10m);  // 100
        var intermedia = await SeedCompraAsync(proveedorId, DespuesDelCorte(4), 10, 10m);  // 100

        var pagoId = await PagarAsync(usuarioId, proveedorId, 150m);
        var cuenta = await _service.AplicarAutomaticaAsync(pagoId);

        cuenta.Compras.Single(c => c.Id == masAntigua).Estado
            .Should().Be(CuentaCorrienteEstados.Pagada, "2 de diciembre se paga primero");
        cuenta.Compras.Single(c => c.Id == masAntigua).Pagado.Should().Be(100m);

        cuenta.Compras.Single(c => c.Id == intermedia).Pagado.Should().Be(50m, "50 restantes");
        cuenta.Compras.Single(c => c.Id == intermedia).Saldo.Should().Be(50m);

        cuenta.Compras.Single(c => c.Id == masReciente).Pagado.Should().Be(0m,
            "quinta de diciembre recibe sólo si queda dinero");
    }

    [Fact]
    public async Task AplicarAutomatica_PagoInsuficiente_AplicaLoDisponibleEnLaPrimera()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Auto Insuficiente");
        await SeedCajaAbiertaAsync(usuarioId);
        var primera = await SeedCompraAsync(proveedorId, DespuesDelCorte(2), 10, 10m); // 100
        var segunda = await SeedCompraAsync(proveedorId, DespuesDelCorte(3), 10, 10m); // 100

        var pagoId = await PagarAsync(usuarioId, proveedorId, 30m);
        var cuenta = await _service.AplicarAutomaticaAsync(pagoId);

        var parcial = cuenta.Compras.Single(c => c.Id == primera);
        parcial.Pagado.Should().Be(30m);
        parcial.Saldo.Should().Be(70m);

        cuenta.Compras.Single(c => c.Id == segunda).Pagado.Should().Be(0m);
        cuenta.CreditoSinAplicar.Should().Be(0m, "todo el pago se aplicó");
    }

    [Fact]
    public async Task AplicarAutomatica_SinComprasPendientes_TodoQuedaSinAplicar()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Auto Sin Pendientes");
        await SeedCajaAbiertaAsync(usuarioId);
        var compraId = await SeedCompraAsync(proveedorId, DespuesDelCorte(2), 10, 10m); // 100

        // Primera compra saldada por completo.
        var primerPago = await PagarAsync(usuarioId, proveedorId, 100m);
        await _service.AplicarAutomaticaAsync(primerPago);

        // Segundo pago: no queda nada por donde aplicar.
        var segundoPago = await PagarAsync(usuarioId, proveedorId, 40m);
        var cuenta = await _service.AplicarAutomaticaAsync(segundoPago);

        var compra = cuenta.Compras.Single(c => c.Id == compraId);
        compra.Pagado.Should().Be(100m, "no se puede exceder lo adeudado");
        compra.Estado.Should().Be(CuentaCorrienteEstados.Pagada);

        var pago = cuenta.Pagos.Single(p => p.Id == segundoPago);
        pago.MontoAplicado.Should().Be(0m);
        pago.MontoSinAplicar.Should().Be(40m);
        cuenta.CreditoSinAplicar.Should().Be(40m);
    }

    [Fact]
    public async Task AplicarAutomatica_ComprasHistoricas_AplicaConLasMismasReglas()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Auto Histórica");
        await SeedCajaAbiertaAsync(usuarioId);
        // Antes del corte ⇒ histórica, igual que haría la aplicación manual.
        var compraId = await SeedCompraAsync(proveedorId, AntesDelCorte(15), 10, 10m); // 100

        var pagoId = await PagarAsync(usuarioId, proveedorId, 60m);
        var cuenta = await _service.AplicarAutomaticaAsync(pagoId);

        var compra = cuenta.Compras.Single(c => c.Id == compraId);
        compra.Estado.Should().Be(CuentaCorrienteEstados.HistoricaParcial);
        compra.Pagado.Should().Be(60m);
        compra.Saldo.Should().Be(40m);
        cuenta.HistoricoNoConciliado.Should().Be(0m, "deja de estar sin información");
        cuenta.HistoricoSaldoRestante.Should().Be(40m);
        (await _context.MovimientosCaja.CountAsync()).Should().Be(1, "sólo el egreso del pago");
    }

    [Fact]
    public async Task AplicarAutomatica_NoModificaPagosNiCreditosAnteriores()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Auto No Toca Anteriores");
        await SeedCajaAbiertaAsync(usuarioId);
        var compraA = await SeedCompraAsync(proveedorId, DespuesDelCorte(2), 10, 10m); // 100
        var compraB = await SeedCompraAsync(proveedorId, DespuesDelCorte(3), 10, 10m); // 100

        // Pago 1 aplicado manualmente a la compra B.
        var pago1 = await PagarAsync(usuarioId, proveedorId, 40m);
        await _service.AplicarAsync(pago1, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraB, Monto = 40m }
            }
        });

        // Pago 2 automático: sólo puede tocar lo que adeuda la compra A.
        var pago2 = await PagarAsync(usuarioId, proveedorId, 100m);
        var cuenta = await _service.AplicarAutomaticaAsync(pago2);

        cuenta.Compras.Single(c => c.Id == compraA).Pagado.Should().Be(100m);
        cuenta.Compras.Single(c => c.Id == compraB).Pagado.Should().Be(40m,
            "la aplicación manual anterior queda intacta");

        var anterior = cuenta.Pagos.Single(p => p.Id == pago1);
        anterior.MontoAplicado.Should().Be(40m);
        anterior.MontoSinAplicar.Should().Be(0m);

        cuenta.CreditoSinAplicar.Should().Be(0m, "cada pago cubre su propio importe");
    }

    [Fact]
    public async Task AplicarAutomatica_DespuesDeAutomatica_LaAplicacionManualSigueFuncionando()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Auto Y Manual");
        await SeedCajaAbiertaAsync(usuarioId);
        var compraA = await SeedCompraAsync(proveedorId, DespuesDelCorte(2), 10, 10m); // 100
        var compraB = await SeedCompraAsync(proveedorId, DespuesDelCorte(3), 10, 10m); // 100

        var automatico = await PagarAsync(usuarioId, proveedorId, 60m);
        await _service.AplicarAutomaticaAsync(automatico);

        // La manual sigue eligiendo montos y compras libremente.
        var manual = await PagarAsync(usuarioId, proveedorId, 100m);
        var cuenta = await _service.AplicarAsync(manual, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraA, Monto = 40m },
                new() { IngresoMercaderiaId = compraB, Monto = 60m }
            }
        });

        cuenta.Compras.Single(c => c.Id == compraA).Pagado.Should().Be(100m);
        cuenta.Compras.Single(c => c.Id == compraA).Estado
            .Should().Be(CuentaCorrienteEstados.Pagada);
        cuenta.Compras.Single(c => c.Id == compraB).Pagado.Should().Be(60m);
        cuenta.Pagos.Single(p => p.Id == manual).MontoAplicado.Should().Be(100m);
        cuenta.CreditoSinAplicar.Should().Be(0m);
    }

    [Fact]
    public async Task AplicarAutomatica_PagoYaAplicado_LanzaExcepcionSinEscribirNada()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Auto Sin Escrituras");
        await SeedCajaAbiertaAsync(usuarioId);
        await SeedCompraAsync(proveedorId, DespuesDelCorte(2), 5, 10m); // 50

        var pagoId = await PagarAsync(usuarioId, proveedorId, 50m);
        await _service.AplicarAutomaticaAsync(pagoId);

        var aplicacionesAntes = await _context.PagoProveedorAplicaciones.CountAsync();
        var movimientosAntes = await _context.MovimientosCaja.CountAsync();

        var act = () => _service.AplicarAutomaticaAsync(pagoId);
        await act.Should().ThrowAsync<BusinessRuleException>(
            "el pago ya está aplicado en su totalidad: no hay nada que repartir");

        // La falla no deja aplicaciones parciales ni movimientos nuevos.
        (await _context.PagoProveedorAplicaciones.CountAsync()).Should().Be(aplicacionesAntes);
        (await _context.MovimientosCaja.CountAsync()).Should().Be(movimientosAntes);
    }

    // ── Pagos históricos y conciliación (Etapa 4) ────────────────────────────

    /// <summary>Pago anterior al sistema: sin caja abierta y sin egreso.</summary>
    private async Task<int> PagarHistoricoAsync(int usuarioId, int proveedorId, decimal monto) =>
        (await _service.RegistrarPagoAsync(
            proveedorId,
            new PagoProveedorCreateDto { Monto = monto, Origen = OrigenPago.Historico },
            usuarioId)).Id;

    [Fact]
    public async Task RegistrarPago_Historico_NoCreaMovimientoDeCaja()
    {
        var usuarioId = await SeedUsuarioAsync(); // deliberadamente SIN caja abierta
        var proveedorId = await SeedProveedorAsync("Histórico Sin Caja");

        var pagoId = await PagarHistoricoAsync(usuarioId, proveedorId, 100m);

        var pago = await _context.PagoProveedores.SingleAsync(p => p.Id == pagoId);
        pago.Origen.Should().Be(OrigenPago.Historico);
        pago.MovimientoCajaId.Should().BeNull("un pago anterior al sistema no tiene egreso");
        (await _context.MovimientosCaja.CountAsync()).Should().Be(0,
            "no se debe inventar ningún movimiento de caja");
    }

    [Fact]
    public async Task RegistrarPago_Sistema_SigueCreandoUnEgreso()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Sistema Con Caja");
        await SeedCajaAbiertaAsync(usuarioId);

        var pagoId = await PagarAsync(usuarioId, proveedorId, 80m);

        var pago = await _context.PagoProveedores.SingleAsync(p => p.Id == pagoId);
        pago.Origen.Should().Be(OrigenPago.Sistema);
        pago.MovimientoCajaId.Should().NotBeNull("el pago del sistema conserva su egreso");

        var movimientos = await _context.MovimientosCaja.ToListAsync();
        movimientos.Should().HaveCount(1, "exactamente un egreso por pago del sistema");
        movimientos[0].TipoMovimiento.Should().Be("Egreso");
        movimientos[0].Monto.Should().Be(80m);
    }

    [Fact]
    public async Task Aplicar_PagoHistorico_ACompraHistorica()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Hist Aplica");
        var compraId = await SeedCompraAsync(proveedorId, AntesDelCorte(10), 10, 10m); // 100

        var pagoId = await PagarHistoricoAsync(usuarioId, proveedorId, 60m);
        var cuenta = await _service.AplicarAsync(pagoId, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 60m }
            }
        });

        var compra = cuenta.Compras.Single(c => c.Id == compraId);
        compra.Pagado.Should().Be(60m);
        compra.Saldo.Should().Be(40m);
        cuenta.CreditoSinAplicar.Should().Be(0m);
        (await _context.MovimientosCaja.CountAsync()).Should().Be(0,
            "conciliar con un pago histórico no genera caja");
    }

    [Fact]
    public async Task Aplicar_PagoHistorico_Parcial_MantieneElCreditoDelPago()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Hist Parcial");
        var compraId = await SeedCompraAsync(proveedorId, AntesDelCorte(10), 10, 10m); // 100

        var pagoId = await PagarHistoricoAsync(usuarioId, proveedorId, 100m);
        await _service.AplicarAsync(pagoId, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 40m }
            }
        });

        var cuenta = await _service.GetCuentaCorrienteAsync(proveedorId);
        var pago = cuenta.Pagos.Single(p => p.Id == pagoId);
        pago.MontoAplicado.Should().Be(40m);
        pago.MontoSinAplicar.Should().Be(60m, "la parte no aplicada sigue siendo crédito");
        cuenta.Compras.Single(c => c.Id == compraId).Saldo.Should().Be(60m);
    }

    [Fact]
    public async Task Aplicar_PagoHistorico_RepartidoEnVariasCompras()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Hist Varias Compras");
        var compraA = await SeedCompraAsync(proveedorId, AntesDelCorte(5), 10, 10m);  // 100
        var compraB = await SeedCompraAsync(proveedorId, AntesDelCorte(20), 5, 10m);  // 50

        var pagoId = await PagarHistoricoAsync(usuarioId, proveedorId, 120m);
        var cuenta = await _service.AplicarAsync(pagoId, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraA, Monto = 100m },
                new() { IngresoMercaderiaId = compraB, Monto = 20m }
            }
        });

        cuenta.Compras.Single(c => c.Id == compraA).Estado
            .Should().Be(CuentaCorrienteEstados.HistoricaPagada);
        var parcial = cuenta.Compras.Single(c => c.Id == compraB);
        parcial.Pagado.Should().Be(20m);
        parcial.Saldo.Should().Be(30m);
        parcial.Estado.Should().Be(CuentaCorrienteEstados.HistoricaParcial);
        cuenta.CreditoSinAplicar.Should().Be(0m, "120 aplicados íntegros");
        (await _context.MovimientosCaja.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task PagoHistorico_SinAplicar_ApareceEnElCredito()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Hist Sin Aplicar");

        var pagoId = await PagarHistoricoAsync(usuarioId, proveedorId, 70m);
        var cuenta = await _service.GetCuentaCorrienteAsync(proveedorId);

        var pago = cuenta.Pagos.Single(p => p.Id == pagoId);
        pago.MontoAplicado.Should().Be(0m);
        pago.MontoSinAplicar.Should().Be(70m);
        pago.Estado.Should().Be(CuentaCorrienteEstados.PagoNoAplicado);
        cuenta.CreditoSinAplicar.Should().Be(70m,
            "el crédito se calcula con todos los pagos, también los históricos");
        (await _context.MovimientosCaja.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task CompraHistorica_TotalmentePagada_EstaPagada()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Hist Pagada");
        var compraId = await SeedCompraAsync(proveedorId, AntesDelCorte(10), 10, 10m); // 100

        var pagoId = await PagarHistoricoAsync(usuarioId, proveedorId, 100m);
        await _service.AplicarAsync(pagoId, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 100m }
            }
        });

        var cuenta = await _service.GetCuentaCorrienteAsync(proveedorId);
        var compra = cuenta.Compras.Single(c => c.Id == compraId);
        compra.Estado.Should().Be(CuentaCorrienteEstados.HistoricaPagada);
        compra.Pagado.Should().Be(100m);
        compra.Saldo.Should().Be(0m);
        cuenta.HistoricoNoConciliado.Should().Be(0m, "ya no queda sin información");
        cuenta.HistoricoSaldoRestante.Should().Be(0m, "no debe nada");
        cuenta.SaldoConfirmado.Should().Be(0m, "una histórica nunca genera deuda confirmada");
    }

    [Fact]
    public async Task CompraHistorica_ParcialmentePagada_MuestraElResto()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Hist Parcial Resto");
        var compraId = await SeedCompraAsync(proveedorId, AntesDelCorte(10), 10, 10m); // 100

        var pagoId = await PagarHistoricoAsync(usuarioId, proveedorId, 40m);
        await _service.AplicarAsync(pagoId, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 40m }
            }
        });

        var cuenta = await _service.GetCuentaCorrienteAsync(proveedorId);
        cuenta.Compras.Single(c => c.Id == compraId).Estado
            .Should().Be(CuentaCorrienteEstados.HistoricaParcial);
        cuenta.HistoricoNoConciliado.Should().Be(0m);
        cuenta.HistoricoSaldoRestante.Should().Be(60m, "sólo lo que falta conciliar");
        cuenta.SaldoConfirmado.Should().Be(0m, "no se mezcla con la deuda confirmada");
    }

    [Fact]
    public async Task Aplicar_NoExcedeElSaldoDeLaCompraNiElDelPago()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Hist Límites");
        var compraId = await SeedCompraAsync(proveedorId, AntesDelCorte(10), 10, 10m); // 100
        var pagoId = await PagarHistoricoAsync(usuarioId, proveedorId, 150m);

        // No puede aplicar más de lo que el pago tiene sin aplicar.
        var excedePago = () => _service.AplicarAsync(pagoId, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 200m }
            }
        });
        await excedePago.Should().ThrowAsync<BusinessRuleException>("el pago sólo tiene 150");

        // No puede aplicar más de lo que la compra adeuda.
        var excedeCompra = () => _service.AplicarAsync(pagoId, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 150m }
            }
        });
        await excedeCompra.Should().ThrowAsync<BusinessRuleException>("la compra sólo debe 100");

        (await _context.PagoProveedorAplicaciones.CountAsync())
            .Should().Be(0, "ningún intento fallido debe escribir aplicaciones");
    }

    [Fact]
    public async Task PagosHistoricos_NoGeneranMovimientosDeCaja()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Hist Varias Cajas");
        var compraId = await SeedCompraAsync(proveedorId, AntesDelCorte(10), 10, 10m); // 100

        // El primer pago salda la compra; el segundo no tendrá dónde aplicarse.
        var aplicado = await PagarHistoricoAsync(usuarioId, proveedorId, 100m);
        var sinAplicar = await PagarHistoricoAsync(usuarioId, proveedorId, 30m);

        await _service.AplicarAsync(aplicado, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 100m }
            }
        });
        await _service.AplicarAutomaticaAsync(sinAplicar);

        var cuenta = await _service.GetCuentaCorrienteAsync(proveedorId);
        cuenta.Compras.Single(c => c.Id == compraId).Estado
            .Should().Be(CuentaCorrienteEstados.HistoricaPagada);
        cuenta.CreditoSinAplicar.Should().Be(30m, "el segundo queda sin aplicar");
        (await _context.MovimientosCaja.CountAsync()).Should().Be(0,
            "los pagos históricos jamás crean caja");
    }

    [Fact]
    public async Task AplicarAutomatica_ConPagoHistorico_NoModificaPagosAnteriores()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Hist No Toca Anteriores");
        var compraA = await SeedCompraAsync(proveedorId, AntesDelCorte(5), 10, 10m);  // 100
        var compraB = await SeedCompraAsync(proveedorId, AntesDelCorte(20), 10, 10m); // 100

        var pago1 = await PagarHistoricoAsync(usuarioId, proveedorId, 40m);
        await _service.AplicarAsync(pago1, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraA, Monto = 40m }
            }
        });

        var pago2 = await PagarHistoricoAsync(usuarioId, proveedorId, 100m);
        var cuenta = await _service.AplicarAutomaticaAsync(pago2);

        // Comprobar el estado persistido, sin depender de relaciones
        // previamente rastreadas por el mismo DbContext de pruebas.
        var aplicacionesPersistidas = await _context.PagoProveedorAplicaciones
            .AsNoTracking()
            .OrderBy(a => a.Id)
            .Select(a => new { a.PagoProveedorId, a.IngresoMercaderiaId, a.Monto })
            .ToListAsync();
        aplicacionesPersistidas.Should().HaveCount(3,
            "el pago histórico automático cubre 60 restantes de A y 40 de B");
        aplicacionesPersistidas.Single(a => a.PagoProveedorId == pago1).Monto.Should().Be(40m);
        aplicacionesPersistidas.Where(a => a.PagoProveedorId == pago2)
            .Sum(a => a.Monto).Should().Be(100m);

        var anterior = cuenta.Pagos.Single(p => p.Id == pago1);
        anterior.MontoAplicado.Should().Be(40m, "el pago anterior queda intacto");
        anterior.MontoSinAplicar.Should().Be(0m);

        cuenta.Compras.Single(c => c.Id == compraA).Pagado.Should().Be(100m);
        cuenta.Compras.Single(c => c.Id == compraB).Pagado.Should().Be(40m);
        (await _context.MovimientosCaja.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Aplicar_PagoHistorico_ACompraNoHistorica_LanzaBusinessRule()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Hist No Toca Seguimiento");
        var compraId = await SeedCompraAsync(proveedorId, DespuesDelCorte(5), 10, 10m); // 100
        var pagoId = await PagarHistoricoAsync(usuarioId, proveedorId, 50m);

        var act = () => _service.AplicarAsync(pagoId, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 50m }
            }
        });

        await act.Should().ThrowAsync<BusinessRuleException>(
            "un pago histórico no puede reducir la deuda confirmada");
        (await _context.PagoProveedorAplicaciones.CountAsync()).Should().Be(0,
            "el rechazo ocurre antes de escribir cualquier registro");

        var cuenta = await _service.GetCuentaCorrienteAsync(proveedorId);
        cuenta.SaldoConfirmado.Should().Be(100m, "la deuda confirmada queda intacta");
        cuenta.CreditoSinAplicar.Should().Be(50m, "el pago sigue como crédito");
        (await _context.MovimientosCaja.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Aplicar_PagoHistorico_ACompraHistorica_SiPermite()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Hist Mixto");
        var compraHistorica = await SeedCompraAsync(proveedorId, AntesDelCorte(10), 10, 10m);  // 100
        var compraSeguimiento = await SeedCompraAsync(proveedorId, DespuesDelCorte(5), 20, 10m); // 200

        var pagoId = await PagarHistoricoAsync(usuarioId, proveedorId, 60m);
        await _service.AplicarAsync(pagoId, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraHistorica, Monto = 60m }
            }
        });

        var cuenta = await _service.GetCuentaCorrienteAsync(proveedorId);
        cuenta.Compras.Single(c => c.Id == compraHistorica).Pagado.Should().Be(60m);
        cuenta.Compras.Single(c => c.Id == compraSeguimiento).Pagado
            .Should().Be(0m, "la compra de seguimiento no recibe pagos históricos");
        cuenta.SaldoConfirmado.Should().Be(200m, "sólo la deuda del período de seguimiento");
        (await _context.MovimientosCaja.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task AplicarAutomatica_PagoHistorico_IgnoraNoHistoricas_YUsaFifoEntreLasHistoricas()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Hist FIFO");

        // Creadas fuera de orden: la más reciente primero.
        var seguimiento = await SeedCompraAsync(proveedorId, DespuesDelCorte(5), 10, 10m); // dic 5 → 100
        var histNueva = await SeedCompraAsync(proveedorId, AntesDelCorte(20), 10, 10m);     // nov 20 → 100
        var histVieja = await SeedCompraAsync(proveedorId, AntesDelCorte(5), 10, 10m);      // nov 5  → 100

        var pagoId = await PagarHistoricoAsync(usuarioId, proveedorId, 150m);
        var cuenta = await _service.AplicarAutomaticaAsync(pagoId);

        cuenta.Compras.Single(c => c.Id == histVieja).Estado
            .Should().Be(CuentaCorrienteEstados.HistoricaPagada, "noviembre 5 se paga primero");
        cuenta.Compras.Single(c => c.Id == histVieja).Pagado.Should().Be(100m);

        cuenta.Compras.Single(c => c.Id == histNueva).Pagado.Should().Be(50m,
            "los 50 restantes van a la segunda histórica");
        cuenta.Compras.Single(c => c.Id == histNueva).Saldo.Should().Be(50m);

        cuenta.Compras.Single(c => c.Id == seguimiento).Pagado.Should().Be(0m,
            "una compra bajo seguimiento nunca recibe pagos históricos");
        cuenta.SaldoConfirmado.Should().Be(100m);
        (await _context.MovimientosCaja.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task AplicarManualYAutomatica_CompartenLaMismaValidacion()
    {
        var comprasAntes = await _context.PagoProveedorAplicaciones.CountAsync();
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Validación Compartida");
        var compraId = await SeedCompraAsync(proveedorId, DespuesDelCorte(5), 10, 10m); // sólo seguimiento
        var pagoId = await PagarHistoricoAsync(usuarioId, proveedorId, 50m);

        // Manual → rechazada por la misma regla de elegibilidad.
        var manual = () => _service.AplicarAsync(pagoId, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 50m }
            }
        });
        await manual.Should().ThrowAsync<BusinessRuleException>();
        (await _context.PagoProveedorAplicaciones.CountAsync()).Should().Be(comprasAntes,
            "la aplicación manual no escribe nada cuando la compra no es elegible");

        // Automática → misma regla: no escribe y conserva el crédito.
        var cuenta = await _service.AplicarAutomaticaAsync(pagoId);
        (await _context.PagoProveedorAplicaciones.CountAsync()).Should().Be(comprasAntes);

        var pago = cuenta.Pagos.Single(p => p.Id == pagoId);
        pago.MontoAplicado.Should().Be(0m);
        pago.MontoSinAplicar.Should().Be(50m, "el pago histórico queda como crédito sin aplicar");
        cuenta.CreditoSinAplicar.Should().Be(50m);
    }

    // ── Anulación de compras (Etapa 5) ─────────────────────────────────────

    /// <summary>Compra vía el servicio real (crea y también incorpora stock).</summary>
    private async Task<int> CrearCompraAsync(
        int proveedorId, params (int ProductoId, int Cantidad, decimal Costo)[] lineas)
    {
        var dto = new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = lineas
                .Select(l => new DetalleIngresoMercaderiaCreateDto
                {
                    ProductoId = l.ProductoId,
                    Cantidad = l.Cantidad,
                    CostoUnitario = l.Costo
                })
                .ToList()
        };
        var creado = await _ingresoService.CreateAsync(dto);
        return creado.Id;
    }

    [Fact]
    public async Task AnularCompra_ConPagoParcial_LiberaElImporteComoCredito()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Anulación Parcial");
        await SeedCajaAbiertaAsync(usuarioId);
        var compraId = await SeedCompraAsync(proveedorId, DespuesDelCorte(5), 10, 10m); // 100

        var pagoId = await PagarAsync(usuarioId, proveedorId, 40m);
        await _service.AplicarAsync(pagoId, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 40m }
            }
        });

        var antes = await _service.GetCuentaCorrienteAsync(proveedorId);
        antes.SaldoConfirmado.Should().Be(60m, "100 − 40");
        antes.CreditoSinAplicar.Should().Be(0m, "el pago está íntegramente aplicado");

        await _ingresoService.AnularAsync(compraId, "error de carga");

        var cuenta = await _service.GetCuentaCorrienteAsync(proveedorId);
        cuenta.SaldoConfirmado.Should().Be(0m, "la compra anulada no genera deuda");
        cuenta.CreditoSinAplicar.Should().Be(40m, "los 40 aplicados vuelven a crédito");

        var compra = cuenta.Compras.Single(c => c.Id == compraId);
        compra.Estado.Should().Be(CuentaCorrienteEstados.Anulada);
        compra.Pagado.Should().BeNull("sin importes: no computa");
        compra.Saldo.Should().BeNull();
        cuenta.TotalComprasSeguimiento.Should().Be(0m);

        var resumen = (await _service.GetResumenSaldosAsync())
            .Single(r => r.ProveedorId == proveedorId);
        resumen.SaldoPendiente.Should().Be(0m,
            "el resumen del proveedor excluye la compra anulada");
        resumen.FechaUltimaCompra.Should().BeNull(
            "una compra anulada no se considera última compra vigente");
    }

    [Fact]
    public async Task AnularCompra_CompraTotalmentePagada_NoDeudaNiPerdidaDeCredito()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Anulación Pagada");
        await SeedCajaAbiertaAsync(usuarioId);
        var compraId = await SeedCompraAsync(proveedorId, DespuesDelCorte(5), 10, 10m); // 100

        var pagoId = await PagarAsync(usuarioId, proveedorId, 100m);
        await _service.AplicarAsync(pagoId, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 100m }
            }
        });

        await _ingresoService.AnularAsync(compraId, null);

        var cuenta = await _service.GetCuentaCorrienteAsync(proveedorId);
        cuenta.SaldoConfirmado.Should().Be(0m);
        cuenta.CreditoSinAplicar.Should().Be(100m, "todo el pago queda disponible");
        cuenta.Pagos.Single().Estado
            .Should().Be(CuentaCorrienteEstados.PagoNoAplicado,
                "con la compra anulada, el pago no tiene nada aplicado");
    }

    [Fact]
    public async Task AnularCompra_ConservaPagosYAplicaciones_SinMovimientosNuevos()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Anulación Conserva");
        await SeedCajaAbiertaAsync(usuarioId);
        var compraId = await SeedCompraAsync(proveedorId, DespuesDelCorte(5), 10, 10m);

        var pagoId = await PagarAsync(usuarioId, proveedorId, 50m);
        await _service.AplicarAsync(pagoId, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 50m }
            }
        });

        var pagosAntes = await _context.PagoProveedores.CountAsync();
        var aplicacionesAntes = await _context.PagoProveedorAplicaciones.CountAsync();
        var cajaAntes = await _context.MovimientosCaja.CountAsync();

        await _ingresoService.AnularAsync(compraId, null);

        (await _context.PagoProveedores.CountAsync())
            .Should().Be(pagosAntes, "el pago original se conserva");
        (await _context.PagoProveedorAplicaciones.CountAsync())
            .Should().Be(aplicacionesAntes, "las aplicaciones se conservan (no se borran)");
        (await _context.MovimientosCaja.CountAsync())
            .Should().Be(cajaAntes, "la anulación no genera movimientos de caja");
    }

    [Fact]
    public async Task AnularCompra_NoEsElegibleParaLaAplicacionManual()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Anulación No Elegible");
        await SeedCajaAbiertaAsync(usuarioId);
        var compraId = await SeedCompraAsync(proveedorId, DespuesDelCorte(5), 10, 10m);

        await _ingresoService.AnularAsync(compraId, null);

        var aplicacionesAntes = await _context.PagoProveedorAplicaciones.CountAsync();
        var pagoId = await PagarAsync(usuarioId, proveedorId, 30m);

        var act = () => _service.AplicarAsync(pagoId, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 30m }
            }
        });

        await act.Should().ThrowAsync<BusinessRuleException>(
            "una compra anulada no puede recibir aplicaciones");
        (await _context.PagoProveedorAplicaciones.CountAsync())
            .Should().Be(aplicacionesAntes, "no se escribió nada");

        var cuenta = await _service.GetCuentaCorrienteAsync(proveedorId);
        cuenta.CreditoSinAplicar.Should().Be(30m, "el pago queda como crédito");
    }

    [Fact]
    public async Task AnularCompra_NoParticipaEnLaAplicacionAutomaticaFIFO()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Anulación FIFO");
        await SeedCajaAbiertaAsync(usuarioId);

        // La más antigua se anula: la automática debe saltársela.
        var vieja = await SeedCompraAsync(proveedorId, DespuesDelCorte(2), 10, 10m); // 100
        var nueva = await SeedCompraAsync(proveedorId, DespuesDelCorte(5), 10, 10m); // 100
        await _ingresoService.AnularAsync(vieja, null);

        var pagoId = await PagarAsync(usuarioId, proveedorId, 150m);
        var cuenta = await _service.AplicarAutomaticaAsync(pagoId);

        cuenta.Compras.Single(c => c.Id == nueva).Pagado
            .Should().Be(100m, "el dinero va a la compra vigente");
        cuenta.Compras.Single(c => c.Id == nueva).Estado
            .Should().Be(CuentaCorrienteEstados.Pagada);
        cuenta.Compras.Single(c => c.Id == vieja).Estado
            .Should().Be(CuentaCorrienteEstados.Anulada);
        cuenta.CreditoSinAplicar.Should().Be(50m, "el sobrante queda como crédito");
        (await _context.MovimientosCaja.CountAsync()).Should().Be(1, "sólo el egreso del pago");
    }

    [Fact]
    public async Task AnularCompra_ConservaLosPagosHistoricos()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync("Anulación Histórica");
        var compraId = await SeedCompraAsync(proveedorId, AntesDelCorte(15), 10, 10m); // 100

        var pagoId = await PagarHistoricoAsync(usuarioId, proveedorId, 60m);
        await _service.AplicarAsync(pagoId, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 60m }
            }
        });

        await _ingresoService.AnularAsync(compraId, null);

        var cuenta = await _service.GetCuentaCorrienteAsync(proveedorId);
        var pago = cuenta.Pagos.Single(p => p.Id == pagoId);
        pago.Origen.Should().Be(OrigenPago.Historico, "el origen no cambia");
        pago.Monto.Should().Be(60m, "el importe original no cambia");
        pago.MontoAplicado.Should().Be(0m, "la aplicación ya no computa");
        pago.MontoSinAplicar.Should().Be(60m, "vuelve a estar disponible");

        // El registro de la aplicación se conserva en la base.
        (await _context.PagoProveedorAplicaciones.CountAsync()).Should().Be(1);
        cuenta.Compras.Single(c => c.Id == compraId).Estado
            .Should().Be(CuentaCorrienteEstados.Anulada);
        (await _context.MovimientosCaja.CountAsync()).Should().Be(0);
    }

    // ── Reversión controlada de pagos ────────────────────────────────────────

    /// <summary>Pago de 50 aplicado a una compra de 100 (seguimiento).</summary>
    private async Task<(int ProveedorId, int PagoId, int CompraId)> SeedPagoAplicadoAsync(
        int usuarioId, bool conCaja = true)
    {
        var proveedorId = await SeedProveedorAsync();
        var compraId = await SeedCompraAsync(
            proveedorId, new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc), 1, 100m);
        if (conCaja)
            await SeedCajaAbiertaAsync(usuarioId);

        var pago = await _service.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 50m, Referencia = "TR-REV" }, usuarioId);
        await _service.AplicarAsync(pago.Id, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 50m }
            }
        });

        return (proveedorId, pago.Id, compraId);
    }

    [Fact]
    public async Task RevertirAsync_PagoDeCaja_CompensaCajaYRestauraLaCuenta()
    {
        var usuarioId = await SeedUsuarioAsync();
        var (proveedorId, pagoId, compraId) = await SeedPagoAplicadoAsync(usuarioId);

        var revertido = await _service.RevertirAsync(pagoId, "error de carga", usuarioId);

        // Pago conservado como historial, marcado como revertido.
        revertido.Revertida.Should().BeTrue();
        revertido.Estado.Should().Be(CuentaCorrienteEstados.Revertido);
        revertido.Monto.Should().Be(50m, "el importe original no cambia");
        revertido.FechaReversion.Should().NotBeNull();
        revertido.MotivoReversion.Should().Be("error de carga");
        var enDb = await _context.PagoProveedores.FindAsync(pagoId);
        enDb!.Revertida.Should().BeTrue();

        // Caja: el egreso original se conserva y el compensador lo neutraliza.
        var movimientos = await _context.MovimientosCaja.ToListAsync();
        movimientos.Should().HaveCount(2, "egreso original + ingreso compensador");
        movimientos.Single(m => m.TipoMovimiento == "Egreso").Monto.Should().Be(50m);
        var compensador = movimientos.Single(m => m.TipoMovimiento == "Ingreso");
        compensador.Monto.Should().Be(50m);
        compensador.Descripcion.Should().Be($"Reversión pago #{pagoId}");

        // Cuenta: la compra vuelve a deber y el crédito desaparece.
        var cuenta = await _service.GetCuentaCorrienteAsync(proveedorId);
        cuenta.SaldoConfirmado.Should().Be(100m, "la aplicación dejó de computar");
        cuenta.CreditoSinAplicar.Should().Be(0m, "el dinero volvió a caja");
        cuenta.Compras.Single(c => c.Id == compraId).Pagado.Should().Be(0m);

        // Historial de aplicaciones intacto (no se borra nada).
        (await _context.PagoProveedorAplicaciones.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task RevertirAsync_DosVeces_LanzaBusinessRule()
    {
        var usuarioId = await SeedUsuarioAsync();
        var (_, pagoId, _) = await SeedPagoAplicadoAsync(usuarioId);

        await _service.RevertirAsync(pagoId, null, usuarioId);

        var act = () => _service.RevertirAsync(pagoId, null, usuarioId);

        await act.Should().ThrowAsync<BusinessRuleException>(
            "nunca se puede revertir dos veces el mismo pago");
        (await _context.MovimientosCaja.CountAsync(m =>
            m.Descripcion == $"Reversión pago #{pagoId}"))
            .Should().Be(1, "un solo compensador");
    }

    [Fact]
    public async Task RevertirAsync_PagoDeCajaSinCajaAbierta_NoDejaCambiosParciales()
    {
        var usuarioId = await SeedUsuarioAsync();
        var (proveedorId, pagoId, _) = await SeedPagoAplicadoAsync(usuarioId);

        // Se cierra la única caja: no hay dónde devolver el dinero.
        var caja = await _context.Cajas.SingleAsync(c => c.Abierta);
        caja.Abierta = false;
        await _context.SaveChangesAsync();

        var act = () => _service.RevertirAsync(pagoId, null, usuarioId);

        await act.Should().ThrowAsync<BusinessRuleException>(
            "sin caja abierta la reversión se impide con mensaje claro");
        (await _context.PagoProveedores.FindAsync(pagoId))!.Revertida.Should().BeFalse(
            "no puede quedar el pago revertido sin su compensación");
        (await _context.MovimientosCaja.CountAsync(
            m => m.Descripcion == $"Reversión pago #{pagoId}")).Should().Be(0);

        var cuenta = await _service.GetCuentaCorrienteAsync(proveedorId);
        cuenta.SaldoConfirmado.Should().Be(50m, "la cuenta sigue como estaba");
    }

    [Fact]
    public async Task RevertirAsync_PagoHistorico_NoRequiereCajaNiCreaMovimientos()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync();
        var compraId = await SeedCompraAsync(
            proveedorId, new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc), 1, 60m);

        var pago = await _service.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 60m, Origen = OrigenPago.Historico }, usuarioId);
        await _service.AplicarAsync(pago.Id, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 60m }
            }
        });

        // Sin ninguna caja abierta: un pago histórico se revierte igual.
        var revertido = await _service.RevertirAsync(pago.Id, "duplicado", usuarioId);

        revertido.Revertida.Should().BeTrue();
        (await _context.MovimientosCaja.CountAsync()).Should().Be(0,
            "un pago histórico nunca tuvo caja que compensar");

        var cuenta = await _service.GetCuentaCorrienteAsync(proveedorId);
        cuenta.CreditoSinAplicar.Should().Be(0m);
        // Histórica sin pagos tras la reversión → vuelve a "sin información
        // de pago" (pagado/saldo se muestran en null, por diseño).
        var compra = cuenta.Compras.Single(c => c.Id == compraId);
        compra.Pagado.Should().BeNull("la aplicación dejó de computar");
        compra.Estado.Should().Be(CuentaCorrienteEstados.SinInformacion);
    }
}
