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
/// Tests de servicio de productos — Etapa 5 (RoadMap §8; RF-013 a RF-019,
/// RF-076/RF-077). Sobre base de datos en memoria (SDD §30.10).
/// </summary>
public class ProductoServiceTests : IDisposable
{
    private readonly KioscoDbContext _context;
    private readonly ProductoService _service;

    public ProductoServiceTests()
    {
        var options = new DbContextOptionsBuilder<KioscoDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        _context = new KioscoDbContext(options);
        _service = new ProductoService(
            new ProductoRepository(_context),
            new RubroRepository(_context),
            new StockRepository(_context),
            new ProveedorRepository(_context));
    }

    public void Dispose() => _context.Dispose();

    private async Task<int> SeedRubroAsync(string nombre = "Rubro Test")
    {
        var rubro = new Rubro { Nombre = nombre, Descripcion = "Para tests" };
        _context.Rubros.Add(rubro);
        await _context.SaveChangesAsync();
        return rubro.Id;
    }

    private async Task<Producto> SeedProductoAsync(
        string codigo = "COD-001",
        string nombre = "Producto Test",
        bool activo = true,
        int stockCantidad = 10,
        int stockMinimo = 2)
    {
        var rubroId = await SeedRubroAsync();
        var producto = new Producto
        {
            Nombre = nombre,
            Codigo = codigo,
            RubroId = rubroId,
            PrecioVenta = 100,
            Costo = 60,
            StockMinimo = stockMinimo,
            Activo = activo
        };
        _context.Productos.Add(producto);
        await _context.SaveChangesAsync();

        _context.Stocks.Add(new Stock { ProductoId = producto.Id, Cantidad = stockCantidad });
        await _context.SaveChangesAsync();

        return producto;
    }

    // ── RF-013: alta ────────────────────────────────────────────────────────

    [Fact]
    public async Task CreateAsync_CreaProductoConStockInicialEnCero()
    {
        var rubroId = await SeedRubroAsync();
        var dto = new ProductoCreateDto
        {
            Nombre = "Alfajor",
            Codigo = "ALF-100",
            RubroId = rubroId,
            PrecioVenta = 150,
            Costo = 90,
            StockMinimo = 5
        };

        var resultado = await _service.CreateAsync(dto);

        resultado.Id.Should().BeGreaterThan(0);
        resultado.Codigo.Should().Be("ALF-100");
        resultado.StockActual.Should().Be(0, "el stock arranca en 0 (RF-021)");

        var stock = await _context.Stocks.FirstOrDefaultAsync(s => s.ProductoId == resultado.Id);
        stock.Should().NotBeNull("RF-013: el producto debe nacer con su registro de stock");
        stock!.Cantidad.Should().Be(0);
    }

    [Fact]
    public async Task CreateAsync_CodigoDuplicado_LanzaBusinessRule()
    {
        await SeedProductoAsync(codigo: "DU-1");
        var dto = new ProductoCreateDto { Nombre = "Otro", Codigo = "DU-1", RubroId = 1, PrecioVenta = 1, Costo = 1 };

        var act = () => _service.CreateAsync(dto);

        await act.Should().ThrowAsync<BusinessRuleException>(
            "RF-077: no deben existir dos productos con el mismo código (índice único)");
    }

    [Fact]
    public async Task CreateAsync_RubroInexistente_LanzaEntityNotFound()
    {
        var dto = new ProductoCreateDto { Nombre = "X", Codigo = "X-1", RubroId = 9999, PrecioVenta = 1, Costo = 1 };

        var act = () => _service.CreateAsync(dto);
        await act.Should().ThrowAsync<EntityNotFoundException>();
    }

    // ── RF-014: asociación con rubros ───────────────────────────────────────

    [Fact]
    public async Task GetByIdAsync_DevuelveElRubroAsociado()
    {
        var producto = await SeedProductoAsync();

        var resultado = await _service.GetByIdAsync(producto.Id);

        resultado.Should().NotBeNull();
        resultado!.RubroNombre.Should().Be("Rubro Test", "RF-014: el producto identifica su rubro");
    }

    // ── RF-016: búsqueda y filtros ──────────────────────────────────────────

    [Fact]
    public async Task SearchAsync_FiltraPorNombre()
    {
        await SeedProductoAsync(codigo: "A-1", nombre: "Coca Cola");
        await SeedProductoAsync(codigo: "A-2", nombre: "Papas Fritas");

        var resultados = (await _service.SearchAsync("Coca", null, null, null, null)).ToList();

        resultados.Should().ContainSingle();
        resultados[0].Nombre.Should().Be("Coca Cola");
    }

    [Fact]
    public async Task SearchAsync_FiltraPorCodigo()
    {
        await SeedProductoAsync(codigo: "BEB-01");
        await SeedProductoAsync(codigo: "GOL-99");

        var resultados = (await _service.SearchAsync(null, "BEB", null, null, null)).ToList();

        resultados.Should().ContainSingle(p => p.Codigo == "BEB-01");
    }

    [Fact]
    public async Task SearchAsync_FiltraPorRubro()
    {
        var rubroA = await SeedRubroAsync("Rubro A");
        var rubroB = await SeedRubroAsync("Rubro B");
        var p1 = await SeedProductoAsync(codigo: "R-A");
        p1.RubroId = rubroA;
        var p2 = await SeedProductoAsync(codigo: "R-B");
        p2.RubroId = rubroB;
        await _context.SaveChangesAsync();

        var resultados = (await _service.SearchAsync(null, null, rubroA, null, null)).ToList();

        resultados.Should().ContainSingle(p => p.Codigo == "R-A");
    }

    [Fact]
    public async Task SearchAsync_FiltraPorEstado()
    {
        await SeedProductoAsync(codigo: "ACT-1", activo: true);
        await SeedProductoAsync(codigo: "BAJ-1", activo: false);

        // Por defecto solo activos (RF-015).
        var porDefecto = (await _service.SearchAsync(null, null, null, null, null)).ToList();
        porDefecto.Should().ContainSingle(p => p.Codigo == "ACT-1");

        // Estado explícito: dados de baja (RF-016 permite filtrar por estado).
        var dadosDeBaja = (await _service.SearchAsync(null, null, null, activo: false, null)).ToList();
        dadosDeBaja.Should().ContainSingle(p => p.Codigo == "BAJ-1");
    }

    [Fact]
    public async Task SearchAsync_FiltraPorDisponibilidadDeStock()
    {
        await SeedProductoAsync(codigo: "CON-1", stockCantidad: 5);
        await SeedProductoAsync(codigo: "SIN-1", stockCantidad: 0);

        var conStock = (await _service.SearchAsync(null, null, null, null, conStock: true)).ToList();
        conStock.Should().ContainSingle(p => p.Codigo == "CON-1");

        var sinStock = (await _service.SearchAsync(null, null, null, null, conStock: false)).ToList();
        sinStock.Should().ContainSingle(p => p.Codigo == "SIN-1");
    }

    // ── RF-017: modificación ────────────────────────────────────────────────

    [Fact]
    public async Task UpdateAsync_ModificaCamposYPrecios()
    {
        var producto = await SeedProductoAsync();

        await _service.UpdateAsync(producto.Id, new ProductoUpdateDto
        {
            Nombre = "Actualizado",
            Codigo = producto.Codigo,
            RubroId = producto.RubroId,
            PrecioVenta = 250,
            Costo = 150,
            StockMinimo = 8
        });

        var enDb = await _context.Productos.FindAsync(producto.Id);
        enDb!.Nombre.Should().Be("Actualizado");
        enDb.PrecioVenta.Should().Be(250);
        enDb.Costo.Should().Be(150);
        enDb.StockMinimo.Should().Be(8);
    }

    [Fact]
    public async Task UpdateAsync_CodigoDuplicadoOTroProducto_LanzaBusinessRule()
    {
        await SeedProductoAsync(codigo: "UNO");
        var otro = await SeedProductoAsync(codigo: "DOS");

        var act = () => _service.UpdateAsync(otro.Id, new ProductoUpdateDto
        {
            Nombre = "X",
            Codigo = "UNO",
            RubroId = otro.RubroId,
            PrecioVenta = 1,
            Costo = 1
        });

        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    // ── RF-018: baja lógica ─────────────────────────────────────────────────

    [Fact]
    public async Task DeleteAsync_DeshabilitaSinEliminarFisicamente()
    {
        var producto = await SeedProductoAsync();

        await _service.DeleteAsync(producto.Id);

        var enDb = await _context.Productos.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == producto.Id);
        enDb.Should().NotBeNull("RF-073: baja lógica, nunca eliminación física");
        enDb!.Activo.Should().BeFalse();
        enDb.Nombre.Should().Be("Producto Test", "RF-074: conservar información histórica");
    }

    // ── RF-019: precios y costos ────────────────────────────────────────────

    [Fact]
    public async Task CreateAsync_PersistePreciosYCostos()
    {
        var rubroId = await SeedRubroAsync();

        var resultado = await _service.CreateAsync(new ProductoCreateDto
        {
            Nombre = "Pilcha",
            Codigo = "PIL-1",
            RubroId = rubroId,
            PrecioVenta = 999.99m,
            Costo = 450.50m,
            StockMinimo = 3
        });

        resultado.PrecioVenta.Should().Be(999.99m);
        resultado.Costo.Should().Be(450.50m);
    }

    // ── Relación N:M producto ↔ proveedor ──────────────────────────────────

    private async Task<int> SeedProveedorAsync(string razonSocial)
    {
        var proveedor = new Proveedor { RazonSocial = razonSocial, Cuit = $"30{Guid.NewGuid():N}"[..11] };
        _context.Proveedores.Add(proveedor);
        await _context.SaveChangesAsync();
        return proveedor.Id;
    }

    [Fact]
    public async Task CreateAsync_AsignaVariosProveedores()
    {
        var rubroId = await SeedRubroAsync();
        var proveedorA = await SeedProveedorAsync("Distribuidora A");
        var proveedorB = await SeedProveedorAsync("Distribuidora B");

        var resultado = await _service.CreateAsync(new ProductoCreateDto
        {
            Nombre = "Golosina",
            Codigo = "GOL-NM",
            RubroId = rubroId,
            PrecioVenta = 100,
            Costo = 60,
            ProveedorPrecios = new List<ProveedorPrecioDto>
            {
                new() { ProveedorId = proveedorA },
                new() { ProveedorId = proveedorB, PrecioCompra = 950.50m }
            }
        });

        resultado.ProveedorPrecios.Should().HaveCount(2);
        resultado.ProveedorPrecios.Select(x => x.ProveedorId)
            .Should().BeEquivalentTo(new[] { proveedorA, proveedorB });

        var enDb = await _context.Productos
            .Include(p => p.ProductoProveedores)
            .FirstAsync(p => p.Id == resultado.Id);
        enDb.ProductoProveedores.Should().HaveCount(2, "la tabla join debe registrar los dos proveedores");
        enDb.ProductoProveedores.Single(x => x.ProveedoresId == proveedorB).PrecioCompra
            .Should().Be(950.50m, "el precio de compra se guarda por proveedor");
    }

    [Fact]
    public async Task CreateAsync_ProveedorInexistente_LanzaEntityNotFound()
    {
        var rubroId = await SeedRubroAsync();
        var dto = new ProductoCreateDto
        {
            Nombre = "X",
            Codigo = "X-NM",
            RubroId = rubroId,
            PrecioVenta = 1,
            Costo = 1,
            ProveedorPrecios = new List<ProveedorPrecioDto> { new() { ProveedorId = 9999 } }
        };

        var act = () => _service.CreateAsync(dto);
        await act.Should().ThrowAsync<EntityNotFoundException>();
    }

    [Fact]
    public async Task CreateAsync_PrecioCompraCero_LanzaBusinessRule()
    {
        var rubroId = await SeedRubroAsync();
        var proveedorId = await SeedProveedorAsync("Distribuidora C");
        var dto = new ProductoCreateDto
        {
            Nombre = "Y",
            Codigo = "Y-NM",
            RubroId = rubroId,
            PrecioVenta = 1,
            Costo = 1,
            ProveedorPrecios = new List<ProveedorPrecioDto>
            {
                new() { ProveedorId = proveedorId, PrecioCompra = 0 }
            }
        };

        var act = () => _service.CreateAsync(dto);

        // Un 0 no es un precio de compra válido (sólo vacío o mayor a cero).
        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("*mayor a cero*");
    }

    [Fact]
    public async Task UpdateAsync_ReemplazaLaColeccionDeProveedores()
    {
        var producto = await SeedProductoAsync(codigo: "UP-NM");
        var proveedorA = await SeedProveedorAsync("Distribuidora A");
        var proveedorB = await SeedProveedorAsync("Distribuidora B");

        var entidad = await _context.Productos
            .Include(p => p.ProductoProveedores)
            .FirstAsync(p => p.Id == producto.Id);
        entidad.ProductoProveedores.Add(new ProductoProveedor { ProveedoresId = proveedorA });
        await _context.SaveChangesAsync();

        await _service.UpdateAsync(producto.Id, new ProductoUpdateDto
        {
            Nombre = producto.Nombre,
            Codigo = producto.Codigo,
            RubroId = producto.RubroId,
            PrecioVenta = producto.PrecioVenta,
            Costo = producto.Costo,
            StockMinimo = producto.StockMinimo,
            ProveedorPrecios = new List<ProveedorPrecioDto>
            {
                new() { ProveedorId = proveedorB, PrecioCompra = 123m }
            }
        });

        var enDb = await _context.Productos
            .Include(p => p.ProductoProveedores)
            .FirstAsync(p => p.Id == producto.Id);
        enDb.ProductoProveedores.Select(x => x.ProveedoresId)
            .Should().BeEquivalentTo(new[] { proveedorB },
                "al actualizar se reemplaza la colección completa (se quita A y se pone B)");
        enDb.ProductoProveedores.Single().PrecioCompra.Should().Be(123m);
    }

    [Fact]
    public async Task UpdateAsync_SinColeccionDeProveedores_ConservaRelaciones()
    {
        var producto = await SeedProductoAsync(codigo: "UP-CONS");
        var proveedor = await SeedProveedorAsync("Distribuidora Conservada");

        var entidad = await _context.Productos
            .Include(p => p.ProductoProveedores)
            .FirstAsync(p => p.Id == producto.Id);
        entidad.ProductoProveedores.Add(new ProductoProveedor
        {
            ProveedoresId = proveedor,
            PrecioCompra = 456m
        });
        await _context.SaveChangesAsync();

        // La petición NO envía la colección: no es una orden de borrar.
        await _service.UpdateAsync(producto.Id, new ProductoUpdateDto
        {
            Nombre = producto.Nombre,
            Codigo = producto.Codigo,
            RubroId = producto.RubroId,
            PrecioVenta = producto.PrecioVenta,
            Costo = producto.Costo,
            StockMinimo = producto.StockMinimo
        });

        var enDb = await _context.Productos
            .Include(p => p.ProductoProveedores)
            .FirstAsync(p => p.Id == producto.Id);
        enDb.ProductoProveedores.Should().ContainSingle();
        enDb.ProductoProveedores.Single().ProveedoresId.Should().Be(proveedor);
        enDb.ProductoProveedores.Single().PrecioCompra.Should().Be(456m);
    }
}
