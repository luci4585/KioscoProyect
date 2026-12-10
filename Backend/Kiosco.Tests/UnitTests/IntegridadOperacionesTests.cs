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
/// Regresiones del bloque de integridad: operaciones atómicas, doble envío
/// de pagos y aplicaciones, anulaciones/concurrencia y coherencia entre
/// stock, compras, ventas, deuda, pagos y caja.
///
/// Cada operación concurrente usa su PROPIO DbContext (como una petición HTTP
/// real en producción), sobre el mismo almacén InMemory. Las transacciones y
/// FOR UPDATE del proveedor relacional se ejercitan en las pruebas de
/// integración (no incluidas aquí); la compuerta de escritura de caja
/// protege ambos proveedores.
/// </summary>
public class IntegridadOperacionesTests : IDisposable
{
    private readonly DbContextOptions<KioscoDbContext> _opciones;
    private readonly KioscoDbContext _context;

    public IntegridadOperacionesTests()
    {
        _opciones = new DbContextOptionsBuilder<KioscoDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        _context = new KioscoDbContext(_opciones);
    }

    public void Dispose() => _context.Dispose();

    // Contexto nuevo por petición (equivalente al scope de DI por request).
    private KioscoDbContext NuevaConexion() => new(_opciones);

    private static VentaService ServicioVentas(KioscoDbContext db) => new(
        new VentaRepository(db), new ProductoRepository(db), new StockRepository(db),
        new CajaRepository(db), new MovimientoCajaRepository(db));

    private static IngresoMercaderiaService ServicioCompras(KioscoDbContext db) => new(
        new IngresoMercaderiaRepository(db), new ProveedorRepository(db),
        new ProductoRepository(db), new StockRepository(db));

    private static CajaService ServicioCajas(KioscoDbContext db) => new(
        new CajaRepository(db), new MovimientoCajaRepository(db));

    private static PagoProveedorService ServicioPagos(KioscoDbContext db) => new(
        new PagoProveedorRepository(db), new ProveedorRepository(db),
        new IngresoMercaderiaRepository(db), new CajaRepository(db),
        new CuentaCorrienteOptions { FechaInicioSeguimiento = "2020-01-01" });

    /// <summary>Ejecuta la misma operación dos veces en paralelo y devuelve cuántas fallaron.</summary>
    private static async Task<int> EjecutarDosVecesAsync(Func<Task>[] operaciones)
    {
        var tareas = operaciones.Select(f => Task.Run(f)).ToArray();
        var fallos = 0;
        foreach (var tarea in tareas)
        {
            try { await tarea; }
            catch { fallos++; }
        }
        return fallos;
    }

    private async Task<int> SeedUsuarioAsync()
    {
        var rol = new Rol { Nombre = $"Rol {Guid.NewGuid():N}"[..14] };
        _context.Roles.Add(rol);
        await _context.SaveChangesAsync();
        var usuario = new Usuario
        {
            Nombre = "U", Apellido = "I", NombreUsuario = $"ui{Guid.NewGuid():N}"[..12],
            Email = $"ui-{Guid.NewGuid():N}@test.local", FirebaseUid = $"f-{Guid.NewGuid():N}",
            RolId = rol.Id
        };
        _context.Usuarios.Add(usuario);
        await _context.SaveChangesAsync();
        return usuario.Id;
    }

    private async Task<int> SeedProductoAsync(int stock, int? proveedorId = null)
    {
        var rubro = new Rubro { Nombre = $"R {Guid.NewGuid():N}"[..14] };
        _context.Rubros.Add(rubro);
        await _context.SaveChangesAsync();
        var producto = new Producto
        {
            Nombre = "Producto integridad", Codigo = $"IN-{Guid.NewGuid():N}"[..9],
            RubroId = rubro.Id, PrecioVenta = 100, Costo = 60, StockMinimo = 1
        };
        if (proveedorId.HasValue)
            producto.ProductoProveedores.Add(new ProductoProveedor { ProveedoresId = proveedorId.Value });
        _context.Productos.Add(producto);
        await _context.SaveChangesAsync();
        _context.Stocks.Add(new Stock { ProductoId = producto.Id, Cantidad = stock });
        await _context.SaveChangesAsync();
        return producto.Id;
    }

    private async Task<int> SeedProveedorAsync()
    {
        var proveedor = new Proveedor { RazonSocial = "Proveedor integridad" };
        _context.Proveedores.Add(proveedor);
        await _context.SaveChangesAsync();
        return proveedor.Id;
    }

    private async Task<int> SeedCajaAbiertaAsync(int usuarioId)
    {
        _context.Cajas.Add(new Caja
        {
            FechaApertura = DateTime.UtcNow, MontoInicial = 1000, Abierta = true,
            UsuarioAperturaId = usuarioId
        });
        await _context.SaveChangesAsync();
        return (await _context.Cajas.SingleAsync(c => c.Abierta)).Id;
    }

    // ── Rollback: ninguna operación queda a medias ─────────────────────────

    [Fact]
    public async Task CrearVenta_StockInsuficienteAlReleer_NoPersisteNada()
    {
        var usuarioId = await SeedUsuarioAsync();
        var productoId = await SeedProductoAsync(stock: 10);
        var cajaId = await SeedCajaAbiertaAsync(usuarioId);
        var venta = new Venta
        {
            Fecha = DateTime.UtcNow, UsuarioId = usuarioId, Total = 500, MetodoPago = "Efectivo",
            DetallesVenta = new List<DetalleVenta>
            {
                new() { ProductoId = productoId, Cantidad = 5, PrecioUnitario = 100, Subtotal = 500 }
            }
        };
        var movimiento = new MovimientoCaja
        {
            CajaId = cajaId, Fecha = DateTime.UtcNow, TipoMovimiento = "Ingreso",
            Monto = 500, UsuarioId = usuarioId
        };

        var act = () => new VentaRepository(NuevaConexion()).CrearConEfectosAsync(
            venta, new Dictionary<int, int> { [productoId] = 20 }, movimiento);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("*Stock insuficiente*");
        (await _context.Ventas.CountAsync()).Should().Be(0, "no debe quedar la venta sin stock");
        (await _context.MovimientosCaja.CountAsync()).Should().Be(0, "no debe quedar el egreso/ingreso de caja");
        (await _context.Stocks.SingleAsync(s => s.ProductoId == productoId)).Cantidad.Should().Be(10);
    }

    [Fact]
    public async Task CrearCompra_CompraYStockSeEscribenJuntos()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync(stock: 10, proveedorId);
        var repo = new IngresoMercaderiaRepository(_context);

        var ingreso = new IngresoMercaderia
        {
            Fecha = DateTime.UtcNow, ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderia>
            {
                new() { ProductoId = productoId, Cantidad = 3, CostoUnitario = 10m }
            }
        };
        var creado = await repo.CrearConStockAsync(ingreso,
            new Dictionary<int, int> { [productoId] = 3 });

        (await _context.IngresosMercaderia.CountAsync()).Should().Be(1);
        creado.Id.Should().BeGreaterThan(0);
        (await _context.Stocks.SingleAsync(s => s.ProductoId == productoId)).Cantidad.Should().Be(13,
            "el stock se incrementa junto con la compra");

        // Coherencia deuda: la cuenta corriente deriva de esta compra.
        var pagos = ServicioPagos(NuevaConexion());
        var cuenta = await pagos.GetCuentaCorrienteAsync(proveedorId);
        cuenta.SaldoConfirmado.Should().Be(30m, "3 × 10 = deuda derivada de la compra");
        cuenta.CreditoSinAplicar.Should().Be(0m);
    }

    // ── Caja: aperturas y cierres concurrentes ─────────────────────────────

    [Fact]
    public async Task AbrirCaja_DosSolicitudesSimultaneas_SoloUnaAbre()
    {
        var usuarioId = await SeedUsuarioAsync();

        var fallos = await EjecutarDosVecesAsync(new Func<Task>[]
        {
            async () => await ServicioCajas(NuevaConexion())
                .AbrirAsync(new CajaAperturaDto { MontoInicial = 100 }, usuarioId),
            async () => await ServicioCajas(NuevaConexion())
                .AbrirAsync(new CajaAperturaDto { MontoInicial = 200 }, usuarioId)
        });

        fallos.Should().Be(1, "la segunda apertura debe rechazarse");
        (await _context.Cajas.CountAsync(c => c.Abierta)).Should().Be(1);
    }

    [Fact]
    public async Task CerrarCaja_DosSolicitudesSimultaneas_SoloUnaCierra()
    {
        var usuarioId = await SeedUsuarioAsync();
        var cajaId = await SeedCajaAbiertaAsync(usuarioId);

        var fallos = await EjecutarDosVecesAsync(new Func<Task>[]
        {
            async () => await ServicioCajas(NuevaConexion())
                .CerrarAsync(cajaId, new CajaCierreDto { MontoFinalInformado = 1001 }, usuarioId),
            async () => await ServicioCajas(NuevaConexion())
                .CerrarAsync(cajaId, new CajaCierreDto { MontoFinalInformado = 1002 }, usuarioId)
        });

        fallos.Should().Be(1, "el segundo cierre debe rechazarse");
        using (var verificacion = NuevaConexion())
        {
            (await verificacion.Cajas.SingleAsync(c => c.Id == cajaId)).Abierta.Should().BeFalse();
        }
    }

    // ── Anulación de venta: idempotente y sin duplicar efectos ──────────────

    [Fact]
    public async Task AnularVenta_DosSolicitudesSimultaneas_StockYEgresoNoSeDuplican()
    {
        var usuarioId = await SeedUsuarioAsync();
        var productoId = await SeedProductoAsync(stock: 10);
        await SeedCajaAbiertaAsync(usuarioId);
        var venta = await ServicioVentas(_context).CreateAsync(new VentaCreateDto
        {
            MetodoPago = "Efectivo",
            Detalles = new List<DetalleVentaCreateDto> { new() { ProductoId = productoId, Cantidad = 3 } }
        }, usuarioId);
        (await _context.Stocks.SingleAsync(s => s.ProductoId == productoId)).Cantidad.Should().Be(7);

        var fallos = await EjecutarDosVecesAsync(new Func<Task>[]
        {
            async () => await ServicioVentas(NuevaConexion()).AnularAsync(venta.Id, usuarioId),
            async () => await ServicioVentas(NuevaConexion()).AnularAsync(venta.Id, usuarioId)
        });

        fallos.Should().Be(1, "la segunda anulación debe rechazarse");
        // Se consulta con un contexto nuevo: el del test tiene la entidad
        // rastreada con el valor previo (identity map de EF).
        using (var verificacion = NuevaConexion())
        {
            (await verificacion.Stocks.SingleAsync(s => s.ProductoId == productoId)).Cantidad
                .Should().Be(10, "el stock se revierte UNA sola vez");
            (await verificacion.MovimientosCaja.CountAsync(m =>
                m.Descripcion == $"Anulación venta #{venta.Id}")).Should().Be(1,
                "el egreso compensador no se duplica");
            (await verificacion.Ventas.SingleAsync(v => v.Id == venta.Id)).Anulada
                .Should().BeTrue("el registro original se conserva");
        }
    }

    // ── Pagos: doble envío y doble aplicación ───────────────────────────────

    [Fact]
    public async Task RegistrarPago_MismaClave_RetornoCoherenteSinDuplicar()
    {
        var proveedorId = await SeedProveedorAsync();
        var usuarioId = await SeedUsuarioAsync();
        await SeedCajaAbiertaAsync(usuarioId);

        // Reintento de la MISMA operación: misma clave → el backend devuelve
        // el pago existente sin crear otro pago ni otro egreso (400 no aplica:
        // el resultado debe ser coherente, no un error).
        var solicitudes = new PagoProveedorCreateDto
        {
            Monto = 100, Referencia = "REF-DUP", IdempotenciaClave = "CLAVE-PAGO-001"
        };
        var resultados = await EjecutarDosVecesAsync(new Func<Task>[]
        {
            async () => await ServicioPagos(NuevaConexion())
                .RegistrarPagoAsync(proveedorId, solicitudes, usuarioId),
            async () => await ServicioPagos(NuevaConexion())
                .RegistrarPagoAsync(proveedorId, solicitudes, usuarioId)
        });

        resultados.Should().Be(0, "el reintento no debe fallar: devuelve el resultado coherente");
        (await _context.PagoProveedores.CountAsync()).Should().Be(1, "sólo un pago");
        (await _context.MovimientosCaja.CountAsync()).Should().Be(1, "sólo un egreso");
        var cuenta = await ServicioPagos(NuevaConexion()).GetCuentaCorrienteAsync(proveedorId);
        cuenta.CreditoSinAplicar.Should().Be(100m, "el importe pagado es coherente");
        cuenta.Pagos.Should().HaveCount(1);
        cuenta.Pagos.Single().IdempotenciaClave.Should().Be("CLAVE-PAGO-001",
            "la clave persistida identifica la solicitud");
    }

    [Fact]
    public async Task RegistrarPago_ClavesDistintasMismoMonto_SiSeRegistranAmbos()
    {
        // Dos pagos legítimos distintos con el MISMO importe: claves distintas
        // → ambos se registran (la unicidad nunca es proveedor+importe).
        var proveedorId = await SeedProveedorAsync();
        var usuarioId = await SeedUsuarioAsync();
        await SeedCajaAbiertaAsync(usuarioId);
        var pagos = ServicioPagos(NuevaConexion());

        var primero = await pagos.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 100, IdempotenciaClave = "CLAVE-A" }, usuarioId);
        var segundo = await pagos.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 100, IdempotenciaClave = "CLAVE-B" }, usuarioId);

        segundo.Id.Should().NotBe(primero.Id);
        (await _context.PagoProveedores.CountAsync()).Should().Be(2);
        (await _context.MovimientosCaja.CountAsync()).Should().Be(2);
        var cuenta = await ServicioPagos(NuevaConexion()).GetCuentaCorrienteAsync(proveedorId);
        cuenta.CreditoSinAplicar.Should().Be(200m);
    }

    [Fact]
    public async Task RegistrarPago_DosPagosLegitimosMismoMonto_SinReferencia_SiSeRegistran()
    {
        // Los pagos legítimos con el mismo importe NO se bloquean: sólo el
        // reintento de la MISMA referencia se considera duplicado.
        var proveedorId = await SeedProveedorAsync();
        var usuarioId = await SeedUsuarioAsync();
        await SeedCajaAbiertaAsync(usuarioId);
        var pagos = ServicioPagos(NuevaConexion());

        var primero = await pagos.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 100, Referencia = "TR-1" }, usuarioId);
        var segundo = await pagos.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 100, Referencia = "TR-2" }, usuarioId);

        segundo.Id.Should().NotBe(primero.Id);
        (await _context.PagoProveedores.CountAsync()).Should().Be(2);
        (await _context.MovimientosCaja.CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task AplicarPago_MismaClave_RetornoCoherenteSinDuplicar()
    {
        var proveedorId = await SeedProveedorAsync();
        var usuarioId = await SeedUsuarioAsync();
        await SeedCajaAbiertaAsync(usuarioId);
        var productoId = await SeedProductoAsync(stock: 10, proveedorId);
        _context.IngresosMercaderia.Add(new IngresoMercaderia
        {
            Fecha = new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc), ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderia>
            {
                new() { ProductoId = productoId, Cantidad = 10, CostoUnitario = 10m }
            }
        });
        await _context.SaveChangesAsync();
        var compraId = (await _context.IngresosMercaderia.SingleAsync(i => i.ProveedorId == proveedorId)).Id;
        var pago = await ServicioPagos(NuevaConexion()).RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 50 }, usuarioId);

        // Reintento de la MISMA solicitud de aplicación: misma clave por fila.
        var aplicaciones = new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new()
                {
                    IngresoMercaderiaId = compraId, Monto = 50,
                    IdempotenciaClave = "CLAVE-APP-001"
                }
            }
        };
        var resultados = await EjecutarDosVecesAsync(new Func<Task>[]
        {
            async () => await ServicioPagos(NuevaConexion()).AplicarAsync(pago.Id, aplicaciones),
            async () => await ServicioPagos(NuevaConexion()).AplicarAsync(pago.Id, aplicaciones)
        });

        resultados.Should().Be(0, "el reintento devuelve la cuenta coherente, sin error");
        (await _context.PagoProveedorAplicaciones.CountAsync()).Should().Be(1, "sin aplicación duplicada");

        var cuenta = await ServicioPagos(NuevaConexion()).GetCuentaCorrienteAsync(proveedorId);
        cuenta.SaldoConfirmado.Should().Be(50m, "100 de deuda − 50 aplicados");
        cuenta.CreditoSinAplicar.Should().Be(0m, "el pago de 50 quedó totalmente aplicado");
        cuenta.Compras.Single(c => c.Id == compraId).Pagado.Should().Be(50m);
        (await _context.MovimientosCaja.CountAsync()).Should().Be(1, "un solo egreso para un solo pago");
    }

    [Fact]
    public async Task AplicarPago_AplicacionesParcialesIgualesConClavesDistintas_SiPermitidas()
    {
        // Regla de negocio actual: una compra de 100 puede recibir DOS
        // aplicaciones de 50 desde el mismo pago. Un índice único sobre
        // (PagoProveedorId, IngresoMercaderiaId, Monto) la BLOQUEARÍA, por
        // eso no se agregó: la protección es por clave de idempotencia.
        var proveedorId = await SeedProveedorAsync();
        var usuarioId = await SeedUsuarioAsync();
        await SeedCajaAbiertaAsync(usuarioId);
        var productoId = await SeedProductoAsync(stock: 10, proveedorId);
        _context.IngresosMercaderia.Add(new IngresoMercaderia
        {
            Fecha = new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc), ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderia>
            {
                new() { ProductoId = productoId, Cantidad = 10, CostoUnitario = 10m }
            }
        });
        await _context.SaveChangesAsync();
        var compraId = (await _context.IngresosMercaderia.SingleAsync(i => i.ProveedorId == proveedorId)).Id;
        var pagos = ServicioPagos(NuevaConexion());
        var pago = await pagos.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 100 }, usuarioId);

        await pagos.AplicarAsync(pago.Id, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 50, IdempotenciaClave = "PARCIAL-1" }
            }
        });
        await pagos.AplicarAsync(pago.Id, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = compraId, Monto = 50, IdempotenciaClave = "PARCIAL-2" }
            }
        });

        (await _context.PagoProveedorAplicaciones.CountAsync(a => a.IngresoMercaderiaId == compraId))
            .Should().Be(2, "dos aplicaciones de 50 al mismo importe son legítimas");
        var cuenta = await ServicioPagos(NuevaConexion()).GetCuentaCorrienteAsync(proveedorId);
        cuenta.Compras.Single(c => c.Id == compraId).Pagado.Should().Be(100m);
        cuenta.SaldoConfirmado.Should().Be(0m);
        cuenta.CreditoSinAplicar.Should().Be(0m);
    }

    // ── Coherencia general ─────────────────────────────────────────────────

    [Fact]
    public async Task FlujoCompleto_StockComprasVentasDeudaPagosYCaja_Coherentes()
    {
        var usuarioId = await SeedUsuarioAsync();
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync(stock: 20, proveedorId);
        var cajaId = await SeedCajaAbiertaAsync(usuarioId);
        var pagos = ServicioPagos(NuevaConexion());

        // Compra: +3 stock y +30 deuda.
        await ServicioCompras(_context).CreateAsync(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 3, CostoUnitario = 10m }
            }
        });
        (await _context.Stocks.SingleAsync(s => s.ProductoId == productoId)).Cantidad.Should().Be(23);

        // Venta: −2 stock y +200 de caja.
        var venta = await ServicioVentas(_context).CreateAsync(new VentaCreateDto
        {
            MetodoPago = "Efectivo",
            Detalles = new List<DetalleVentaCreateDto> { new() { ProductoId = productoId, Cantidad = 2 } }
        }, usuarioId);
        (await _context.Stocks.SingleAsync(s => s.ProductoId == productoId)).Cantidad.Should().Be(21);
        (await _context.MovimientosCaja.SingleAsync(m => m.VentaId == venta.Id)).Monto.Should().Be(200m);

        // Pago de 30 con egreso de caja.
        var pago = await pagos.RegistrarPagoAsync(proveedorId,
            new PagoProveedorCreateDto { Monto = 30 }, usuarioId);
        (await _context.MovimientosCaja.CountAsync()).Should().Be(2, "venta + pago");

        // Aplicación total del pago a la compra.
        await pagos.AplicarAsync(pago.Id, new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = (await _context.IngresosMercaderia.SingleAsync()).Id, Monto = 30 }
            }
        });
        var cuenta = await pagos.GetCuentaCorrienteAsync(proveedorId);
        cuenta.SaldoConfirmado.Should().Be(0m, "deuda 30 − pagado 30");
        cuenta.CreditoSinAplicar.Should().Be(0m);

        // Cierre de caja: saldo = 1000 + 200 − 30.
        var caja = await ServicioCajas(_context).CerrarAsync(cajaId,
            new CajaCierreDto { MontoFinalInformado = 1170 }, usuarioId);
        caja.Diferencia.Should().Be(0m);
        caja.SaldoCalculado.Should().Be(1170m);
    }
}
