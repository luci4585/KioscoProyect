using FluentAssertions;
using Kiosco.Application.DTOs;
using Kiosco.Application.Services;
using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Infrastructure.Persistence.Context;
using Kiosco.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Kiosco.Tests.UnitTests;

/// <summary>
/// Tests de servicio de ingreso de mercadería — Etapa 8 (RoadMap §11;
/// RF-036 a RF-039) y Etapa 5 (anulación de compras). Verificación central:
/// el ingreso actualiza el stock (RF-038) y la anulación lo revierte sin
/// reversión parcial. Sobre base de datos en memoria (SDD §30.10).
/// </summary>
public class IngresoMercaderiaServiceTests : IDisposable
{
    private readonly KioscoDbContext _context;
    private readonly IngresoMercaderiaService _service;

    public IngresoMercaderiaServiceTests()
    {
        var options = new DbContextOptionsBuilder<KioscoDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        _context = new KioscoDbContext(options);
        _service = new IngresoMercaderiaService(
            new IngresoMercaderiaRepository(_context),
            new ProveedorRepository(_context),
            new ProductoRepository(_context),
            new StockRepository(_context));
    }

    public void Dispose() => _context.Dispose();

    private async Task<int> SeedProveedorAsync(string razonSocial = "Distribuidora Sur")
    {
        var proveedor = new Proveedor { RazonSocial = razonSocial, Cuit = "30111223344" };
        _context.Proveedores.Add(proveedor);
        await _context.SaveChangesAsync();
        return proveedor.Id;
    }

    private async Task<int> SeedProductoAsync(
        string codigo = "MER-1",
        int stockCantidad = 10,
        bool conFilaStock = true,
        int? proveedorId = null)
    {
        var rubro = new Rubro { Nombre = $"Rubro {Guid.NewGuid():N}"[..14], Descripcion = "t" };
        _context.Rubros.Add(rubro);
        await _context.SaveChangesAsync();

        var producto = new Producto
        {
            Nombre = "Producto Mercadería",
            Codigo = codigo,
            RubroId = rubro.Id,
            PrecioVenta = 150,
            Costo = 90,
            StockMinimo = 2
        };

        // Relación N:M: la compra exige que el producto tenga proveedores y
        // que incluya al proveedor elegido (regla estricta del responsable).
        if (proveedorId.HasValue)
        {
            producto.ProductoProveedores.Add(new ProductoProveedor
            {
                ProveedoresId = proveedorId.Value
            });
        }

        _context.Productos.Add(producto);
        await _context.SaveChangesAsync();

        if (conFilaStock)
        {
            _context.Stocks.Add(new Stock { ProductoId = producto.Id, Cantidad = stockCantidad });
            await _context.SaveChangesAsync();
        }

        return producto.Id;
    }

    [Fact]
    public async Task CreateAsync_ProveedorInactivo_LanzaBusinessRuleYSinCompra()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync(proveedorId: proveedorId);
        var proveedor = await _context.Proveedores.FindAsync(proveedorId);
        proveedor!.Activo = false;
        await _context.SaveChangesAsync();

        var act = () => _service.CreateAsync(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 2, CostoUnitario = 10m }
            }
        });

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("*dado de baja*");
        (await _context.IngresosMercaderia.CountAsync()).Should().Be(0);
        (await _context.Stocks.SingleAsync(s => s.ProductoId == productoId)).Cantidad.Should().Be(10);
    }

    [Fact]
    public async Task CreateAsync_ProductoInactivo_LanzaBusinessRuleYSinCompra()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync(proveedorId: proveedorId);
        var producto = await _context.Productos.FindAsync(productoId);
        producto!.Activo = false;
        await _context.SaveChangesAsync();

        var act = () => _service.CreateAsync(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 2, CostoUnitario = 10m }
            }
        });

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("*dado de baja*");
        (await _context.IngresosMercaderia.CountAsync()).Should().Be(0);
        (await _context.Stocks.SingleAsync(s => s.ProductoId == productoId)).Cantidad.Should().Be(10);
    }

    // ── RF-036 / RF-037 / RF-039: registro, proveedor y costos ──────────────

    [Fact]
    public async Task CreateAsync_CreaElIngresoConDetallesYCostos()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync(proveedorId: proveedorId);

        var resultado = await _service.CreateAsync(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Observaciones = "Pedido semanal",
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 5, CostoUnitario = 80.50m }
            }
        });

        resultado.Id.Should().BeGreaterThan(0);
        resultado.Observaciones.Should().Be("Pedido semanal");
        resultado.Detalles.Should().ContainSingle();
        resultado.Detalles[0].Cantidad.Should().Be(5);
        resultado.Detalles[0].CostoUnitario.Should().Be(80.50m, "RF-039: costo de adquisición");
    }

    [Fact]
    public async Task CreateAsync_AsociaElProveedorCorrespondiente()
    {
        var proveedorId = await SeedProveedorAsync("Alimentos del Norte");
        var productoId = await SeedProductoAsync(proveedorId: proveedorId);

        var resultado = await _service.CreateAsync(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 1, CostoUnitario = 10 }
            }
        });

        resultado.ProveedorId.Should().Be(proveedorId, "RF-037");
        resultado.ProveedorNombre.Should().Be("Alimentos del Norte", "RF-037");
    }

    // ── RF-038: actualización automática de stock (test central §11) ────────

    [Fact]
    public async Task CreateAsync_IncrementaElStockDeLosProductosIngresados()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoA = await SeedProductoAsync(codigo: "A", stockCantidad: 10, proveedorId: proveedorId);
        var productoB = await SeedProductoAsync(codigo: "B", stockCantidad: 3, proveedorId: proveedorId);

        await _service.CreateAsync(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoA, Cantidad = 5, CostoUnitario = 80 },
                new() { ProductoId = productoB, Cantidad = 7, CostoUnitario = 60 }
            }
        });

        var stockA = await _context.Stocks.FirstAsync(s => s.ProductoId == productoA);
        var stockB = await _context.Stocks.FirstAsync(s => s.ProductoId == productoB);

        stockA.Cantidad.Should().Be(15, "RF-038: 10 + 5");
        stockB.Cantidad.Should().Be(10, "RF-038: 3 + 7");
    }

    [Fact]
    public async Task CreateAsync_CreaLaFilaDeStockSiNoExiste()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync(conFilaStock: false, proveedorId: proveedorId);

        await _service.CreateAsync(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 4, CostoUnitario = 50 }
            }
        });

        var stock = await _context.Stocks.FirstAsync(s => s.ProductoId == productoId);
        stock.Cantidad.Should().Be(4, "RF-038: la fila de stock debe nacer con la cantidad ingresada");
    }

    // ── Validaciones de negocio (RF-077) ────────────────────────────────────

    [Fact]
    public async Task CreateAsync_ProveedorInexistente_LanzaEntityNotFound()
    {
        var productoId = await SeedProductoAsync();

        var act = () => _service.CreateAsync(new IngresoMercaderiaCreateDto
        {
            ProveedorId = 9999,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 1, CostoUnitario = 1 }
            }
        });

        await act.Should().ThrowAsync<EntityNotFoundException>();
        (await _context.IngresosMercaderia.CountAsync()).Should().Be(0, "no debe crearse nada");
    }

    [Fact]
    public async Task CreateAsync_ProductoInexistente_LanzaEntityNotFound_SinTocarStock()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync(stockCantidad: 10, proveedorId: proveedorId);

        var act = () => _service.CreateAsync(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 1, CostoUnitario = 1 },
                new() { ProductoId = 9999, Cantidad = 5, CostoUnitario = 2 }
            }
        });

        await act.Should().ThrowAsync<EntityNotFoundException>();

        var stock = await _context.Stocks.FirstAsync(s => s.ProductoId == productoId);
        stock.Cantidad.Should().Be(10, "el stock no debe modificarse si el ingreso falla");
        (await _context.IngresosMercaderia.CountAsync()).Should().Be(0);
    }

    // ── Consulta ────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetAllAsync_DevuelveLosIngresos()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync(proveedorId: proveedorId);
        await _service.CreateAsync(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 1, CostoUnitario = 10 }
            }
        });

        var resultados = (await _service.GetAllAsync()).ToList();

        resultados.Should().ContainSingle();
        resultados[0].ProveedorNombre.Should().Be("Distribuidora Sur");
    }

    [Fact]
    public async Task GetByIdAsync_ConDetallesDevuelveLosProductos()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync(proveedorId: proveedorId);
        var creado = await _service.CreateAsync(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 6, CostoUnitario = 75 }
            }
        });

        var resultado = await _service.GetByIdAsync(creado.Id);

        resultado.Should().NotBeNull();
        resultado!.Detalles.Should().ContainSingle();
        resultado.Detalles[0].ProductoNombre.Should().Be("Producto Mercadería");
        resultado.Detalles[0].CostoUnitario.Should().Be(75);
    }

    [Fact]
    public async Task GetByIdAsync_Inexistente_DevuelveNull()
    {
        (await _service.GetByIdAsync(9999)).Should().BeNull();
    }

    // ── Relación N:M producto ↔ proveedor (decisión del responsable) ────────

    [Fact]
    public async Task CreateAsync_ProductoSinProveedoresAsignados_LanzaBusinessRule()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync(proveedorId: null);

        var act = () => _service.CreateAsync(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 1, CostoUnitario = 10 }
            }
        });

        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("*no tiene proveedores asignados*");
        (await _context.IngresosMercaderia.CountAsync()).Should().Be(0, "no debe crearse nada");
    }

    [Fact]
    public async Task CreateAsync_ProductoDeOtroProveedor_LanzaBusinessRule_SinTocarStock()
    {
        var proveedorCompra = await SeedProveedorAsync("Distribuidora Sur");
        var proveedorDueño = await SeedProveedorAsync("Otro Proveedor");
        var productoId = await SeedProductoAsync(stockCantidad: 10, proveedorId: proveedorDueño);

        var act = () => _service.CreateAsync(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorCompra,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 2, CostoUnitario = 5 }
            }
        });

        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("*no corresponde al proveedor*");

        var stock = await _context.Stocks.FirstAsync(s => s.ProductoId == productoId);
        stock.Cantidad.Should().Be(10, "el stock no debe modificarse si el ingreso falla");
        (await _context.IngresosMercaderia.CountAsync()).Should().Be(0, "no debe crearse nada");
    }

    // ── Etapa 5: anulación de compras ───────────────────────────────────────

    /// <summary>Compra a través del servicio real (también incorpora stock).</summary>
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
        var creado = await _service.CreateAsync(dto);
        return creado.Id;
    }

    private async Task<int> StockAsync(int productoId) =>
        (await _context.Stocks.SingleAsync(s => s.ProductoId == productoId)).Cantidad;

    [Fact]
    public async Task AnularAsync_CompraSinPagos_RevierteElStock()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync("ANU-1", stockCantidad: 0, proveedorId: proveedorId);
        var compraId = await CrearCompraAsync(proveedorId, (productoId, 10, 60m));

        (await StockAsync(productoId)).Should().Be(10, "la compra incorporó 10 unidades");

        var dto = await _service.AnularAsync(compraId, "carga errónea");

        dto.Anulada.Should().BeTrue();
        dto.FechaAnulacion.Should().NotBeNull();
        dto.MotivoAnulacion.Should().Be("carga errónea");
        dto.Detalles.Should().HaveCount(1, "se conserva el detalle original");
        dto.Detalles[0].Cantidad.Should().Be(10, "y también sus cantidades");

        (await StockAsync(productoId)).Should().Be(0, "stock revertido");
        (await _context.MovimientosCaja.CountAsync()).Should().Be(0,
            "la anulación no toca caja");
    }

    [Fact]
    public async Task AnularAsync_SinStockSuficiente_BloqueaSinModificarNada()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync("ANU-2", stockCantidad: 0, proveedorId: proveedorId);
        var compraId = await CrearCompraAsync(proveedorId, (productoId, 10, 60m));

        // Se vendieron 7 unidades: quedan 3 y faltan 7 para revertir.
        var stock = await _context.Stocks.SingleAsync(s => s.ProductoId == productoId);
        stock.Cantidad = 3;
        await _context.SaveChangesAsync();

        var act = () => _service.AnularAsync(compraId, null);
        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("*No hay stock suficiente*");

        (await StockAsync(productoId)).Should().Be(3, "el stock no se modificó");

        var compra = await _context.IngresosMercaderia.SingleAsync(i => i.Id == compraId);
        compra.Anulada.Should().BeFalse(
            "no puede quedar anulada si la reversión no se completó");
        compra.FechaAnulacion.Should().BeNull();
    }

    [Fact]
    public async Task AnularAsync_SinStockEnUnProducto_NoModificaLosDemas()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoA = await SeedProductoAsync("ANU-A", stockCantidad: 0, proveedorId: proveedorId);
        var productoB = await SeedProductoAsync("ANU-B", stockCantidad: 0, proveedorId: proveedorId);
        var compraId = await CrearCompraAsync(
            proveedorId, (productoA, 10, 60m), (productoB, 10, 40m));

        // Sólo el producto B se quedó sin stock (se vendieron sus unidades).
        var stockB = await _context.Stocks.SingleAsync(s => s.ProductoId == productoB);
        stockB.Cantidad = 3;
        await _context.SaveChangesAsync();

        var act = () => _service.AnularAsync(compraId, null);
        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("*No hay stock suficiente*");

        (await StockAsync(productoA)).Should().Be(10,
            "sin reversión parcial: el producto con stock no se toca");
        (await StockAsync(productoB)).Should().Be(3, "y el que falta tampoco cambia");

        var compra = await _context.IngresosMercaderia.SingleAsync(i => i.Id == compraId);
        compra.Anulada.Should().BeFalse();
        (await _context.DetallesIngresoMercaderia
            .CountAsync(d => d.IngresoMercaderiaId == compraId)).Should().Be(2,
            "los detalles se conservan íntegros");
    }

    [Fact]
    public async Task AnularAsync_DosVeces_LanzaBusinessRule()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync("ANU-3", stockCantidad: 0, proveedorId: proveedorId);
        var compraId = await CrearCompraAsync(proveedorId, (productoId, 5, 60m));

        var primera = await _service.AnularAsync(compraId, null);
        primera.Anulada.Should().BeTrue();
        primera.MotivoAnulacion.Should().BeNull("el motivo es opcional");
        (await StockAsync(productoId)).Should().Be(0);

        var act = () => _service.AnularAsync(compraId, null);
        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("*ya está anulada*");

        // La segunda tentativa no revierte el stock dos veces.
        (await StockAsync(productoId)).Should().Be(0);
    }

    [Fact]
    public async Task AnularAsync_CompraInexistente_LanzaEntityNotFound()
    {
        var act = () => _service.AnularAsync(9999, null);
        await act.Should().ThrowAsync<EntityNotFoundException>();
    }
}
