using System.Security.Claims;
using FluentAssertions;
using Kiosco.API.Controllers;
using Kiosco.Application.DTOs;
using Kiosco.Application.Interfaces;
using Kiosco.Application.Services;
using Kiosco.Application.Validators;
using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Infrastructure.Persistence.Context;
using Kiosco.Infrastructure.Persistence.Repositories;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace Kiosco.Tests.ControllerTests;

/// <summary>
/// Tests de controller de ingresos de mercadería con base de datos en memoria —
/// Etapa 8 (RF-036 a RF-039, RNF-017 códigos HTTP, RNF-062).
/// </summary>
public class IngresosMercaderiaControllerTests : IDisposable
{
    private readonly KioscoDbContext _context;
    private readonly IngresosMercaderiaController _controller;
    private readonly Mock<IUsuarioService> _usuarios = new();

    public IngresosMercaderiaControllerTests()
    {
        var options = new DbContextOptionsBuilder<KioscoDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        _context = new KioscoDbContext(options);
        _controller = new IngresosMercaderiaController(
            new IngresoMercaderiaService(
                new IngresoMercaderiaRepository(_context),
                new ProveedorRepository(_context),
                new ProductoRepository(_context),
                new StockRepository(_context)),
            new IngresoMercaderiaCreateValidator(),
            new AnularIngresoValidator(),
            _usuarios.Object);

        _usuarios.Setup(s => s.GetByFirebaseUidAsync(It.IsAny<string>()))
            .ReturnsAsync(new UsuarioDto { Id = 1, Activo = true, RolNombre = "Administrador" });
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim("firebase_uid", "uid-admin-ingresos") }))
            }
        };
    }

    public void Dispose() => _context.Dispose();

    private async Task<int> SeedProveedorAsync()
    {
        var proveedor = new Proveedor { RazonSocial = "Distribuidora Sur", Cuit = "30111223344" };
        _context.Proveedores.Add(proveedor);
        await _context.SaveChangesAsync();
        return proveedor.Id;
    }

    private async Task<int> SeedProductoAsync(int stockCantidad = 10, int? proveedorId = null)
    {
        var rubro = new Rubro { Nombre = $"Rubro {Guid.NewGuid():N}"[..14], Descripcion = "t" };
        _context.Rubros.Add(rubro);
        await _context.SaveChangesAsync();

        var producto = new Producto
        {
            Nombre = "Producto Mercadería",
            Codigo = $"MER-{Guid.NewGuid():N}"[..9],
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

        _context.Stocks.Add(new Stock { ProductoId = producto.Id, Cantidad = stockCantidad });
        await _context.SaveChangesAsync();

        return producto.Id;
    }

    // ── RF-036 / RF-038: alta con actualización de stock ────────────────────

    [Fact]
    public async Task Create_DatosValidos_Return201Created_YActualizaStock()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync(stockCantidad: 10, proveedorId: proveedorId);

        var result = await _controller.CreateIngreso(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Observaciones = "Pedido",
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 5, CostoUnitario = 80 }
            }
        });

        var created = result.Result.Should().BeOfType<CreatedAtActionResult>().Subject;
        created.StatusCode.Should().Be(201);
        ((IngresoMercaderiaDto)created.Value!).ProveedorNombre.Should().Be("Distribuidora Sur");

        // RF-038: el ingreso debe haber incrementado el stock.
        var stock = await _context.Stocks.FirstAsync(s => s.ProductoId == productoId);
        stock.Cantidad.Should().Be(15, "10 + 5 (RF-038)");
    }

    [Fact]
    public async Task Create_SinDetalles_Return400ValidationProblem()
    {
        var proveedorId = await SeedProveedorAsync();

        var result = await _controller.CreateIngreso(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>()
        });

        var badRequest = result.Result.Should().BeAssignableTo<ObjectResult>().Which;
        badRequest.StatusCode.Should().Be(400);
        badRequest.Value.Should().BeOfType<ValidationProblemDetails>();
    }

    [Fact]
    public async Task Create_CantidadInvalida_Return400ValidationProblem()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync(proveedorId: proveedorId);

        var result = await _controller.CreateIngreso(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 0, CostoUnitario = 10 }
            }
        });

        var badRequest = result.Result.Should().BeAssignableTo<ObjectResult>().Which;
        badRequest.StatusCode.Should().Be(400);
    }

    [Fact]
    public async Task Create_ProveedorInexistente_LanzaEntityNotFound()
    {
        var productoId = await SeedProductoAsync();

        var act = () => _controller.CreateIngreso(new IngresoMercaderiaCreateDto
        {
            ProveedorId = 9999,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 1, CostoUnitario = 1 }
            }
        });

        await act.Should().ThrowAsync<EntityNotFoundException>();
    }

    // ── Consulta ────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetIngresos_Return200ConLista()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync(proveedorId: proveedorId);
        await _controller.CreateIngreso(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 1, CostoUnitario = 10 }
            }
        });

        var result = await _controller.GetIngresos();

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        ((IEnumerable<IngresoMercaderiaDto>)ok.Value!).Should().ContainSingle();
    }

    [Fact]
    public async Task GetIngresos_ConservaYExponeLasComprasAnuladas()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync(stockCantidad: 0, proveedorId: proveedorId);
        var creado = await _controller.CreateIngreso(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 2, CostoUnitario = 10m }
            }
        });
        var id = ((IngresoMercaderiaDto)((CreatedAtActionResult)creado.Result!).Value!).Id;
        await _controller.AnularIngreso(id, new AnularIngresoDto { Motivo = "Error" });

        var result = await _controller.GetIngresos();

        var lista = (IEnumerable<IngresoMercaderiaDto>)
            result.Result.Should().BeOfType<OkObjectResult>().Subject.Value!;
        var compra = lista.Should().ContainSingle().Subject;
        compra.Id.Should().Be(id);
        compra.Anulada.Should().BeTrue();
        compra.FechaAnulacion.Should().NotBeNull();
        compra.MotivoAnulacion.Should().Be("Error");
        compra.Detalles.Should().ContainSingle("el historial no se borra al anular");
    }

    [Fact]
    public async Task GetIngreso_Existente_Return200ConDetalles()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync(proveedorId: proveedorId);
        var creado = await _controller.CreateIngreso(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 3, CostoUnitario = 70 }
            }
        });
        var id = ((IngresoMercaderiaDto)((CreatedAtActionResult)creado.Result!).Value!).Id;

        var result = await _controller.GetIngreso(id);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var dto = (IngresoMercaderiaDto)ok.Value!;
        dto.Detalles.Should().ContainSingle();
        dto.Detalles[0].CostoUnitario.Should().Be(70, "RF-039");
    }

    [Fact]
    public async Task GetIngreso_Inexistente_Return404()
    {
        var result = await _controller.GetIngreso(9999);
        result.Result.Should().BeOfType<NotFoundResult>();
    }

    // ── Etapa 5: anulación de compras ─────────────────────────────────────

    [Fact]
    public async Task AnularIngreso_DatosValidos_Return200YRevierteStock()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync(stockCantidad: 0, proveedorId: proveedorId);
        var creado = await _controller.CreateIngreso(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Observaciones = "Compra original",
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 5, CostoUnitario = 10m }
            }
        });
        var id = ((IngresoMercaderiaDto)((CreatedAtActionResult)creado.Result!).Value!).Id;
        (await _context.Stocks.SingleAsync(s => s.ProductoId == productoId)).Cantidad.Should().Be(5);

        var result = await _controller.AnularIngreso(id, new AnularIngresoDto
        {
            Motivo = "Error de carga"
        });

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var dto = (IngresoMercaderiaDto)ok.Value!;
        dto.Anulada.Should().BeTrue();
        dto.FechaAnulacion.Should().NotBeNull();
        dto.MotivoAnulacion.Should().Be("Error de carga");
        dto.Detalles.Should().ContainSingle("el historial de compra se conserva");
        (await _context.Stocks.SingleAsync(s => s.ProductoId == productoId)).Cantidad.Should().Be(0);
    }

    [Fact]
    public async Task AnularIngreso_MotivoOpcional_EsValido()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync(stockCantidad: 0, proveedorId: proveedorId);
        var creado = await _controller.CreateIngreso(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 2, CostoUnitario = 10m }
            }
        });
        var id = ((IngresoMercaderiaDto)((CreatedAtActionResult)creado.Result!).Value!).Id;

        var result = await _controller.AnularIngreso(id, new AnularIngresoDto());

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var dto = (IngresoMercaderiaDto)ok.Value!;
        dto.Anulada.Should().BeTrue();
        dto.MotivoAnulacion.Should().BeNull();
    }

    [Fact]
    public async Task AnularIngreso_MotivoMayorA200_Return400ValidationProblem()
    {
        var result = await _controller.AnularIngreso(1, new AnularIngresoDto
        {
            Motivo = new string('x', 201)
        });

        result.Result.Should().BeOfType<BadRequestObjectResult>();
        (await _context.IngresosMercaderia.CountAsync()).Should().Be(0,
            "la validación ocurre antes de tocar compras o stock");
    }

    [Fact]
    public async Task AnularIngreso_SinStockSuficiente_BloqueaOperacionCompleta()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoA = await SeedProductoAsync(stockCantidad: 0, proveedorId: proveedorId);
        var productoB = await SeedProductoAsync(stockCantidad: 0, proveedorId: proveedorId);
        var creado = await _controller.CreateIngreso(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoA, Cantidad = 5, CostoUnitario = 10m },
                new() { ProductoId = productoB, Cantidad = 5, CostoUnitario = 20m }
            }
        });
        var id = ((IngresoMercaderiaDto)((CreatedAtActionResult)creado.Result!).Value!).Id;

        // Sólo hay 2 de B; la operación debe bloquear todo, no devolver A.
        var stockB = await _context.Stocks.SingleAsync(s => s.ProductoId == productoB);
        stockB.Cantidad = 2;
        await _context.SaveChangesAsync();

        var act = () => _controller.AnularIngreso(id, new AnularIngresoDto());
        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("*No hay stock suficiente*");

        (await _context.Stocks.SingleAsync(s => s.ProductoId == productoA)).Cantidad.Should().Be(5);
        (await _context.Stocks.SingleAsync(s => s.ProductoId == productoB)).Cantidad.Should().Be(2);
        var compra = await _context.IngresosMercaderia.SingleAsync(i => i.Id == id);
        compra.Anulada.Should().BeFalse();
    }

    [Fact]
    public async Task AnularIngreso_SegundaAnulacion_LanzaBusinessRule()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync(stockCantidad: 0, proveedorId: proveedorId);
        var creado = await _controller.CreateIngreso(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 3, CostoUnitario = 10m }
            }
        });
        var id = ((IngresoMercaderiaDto)((CreatedAtActionResult)creado.Result!).Value!).Id;

        (await _controller.AnularIngreso(id, new AnularIngresoDto())).Result
            .Should().BeOfType<OkObjectResult>();
        var act = () => _controller.AnularIngreso(id, new AnularIngresoDto());
        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("*ya está anulada*");
        (await _context.Stocks.SingleAsync(s => s.ProductoId == productoId)).Cantidad.Should().Be(0,
            "la segunda anulación no revierte dos veces");
    }

    [Fact]
    public async Task AnularIngreso_Inexistente_LanzaEntityNotFound()
    {
        var act = () => _controller.AnularIngreso(9999, new AnularIngresoDto());
        await act.Should().ThrowAsync<EntityNotFoundException>();
    }

    [Fact]
    public async Task AnularIngreso_Empleado_DenegadoEnBackend()
    {
        var proveedorId = await SeedProveedorAsync();
        var productoId = await SeedProductoAsync(stockCantidad: 0, proveedorId: proveedorId);
        var creado = await _controller.CreateIngreso(new IngresoMercaderiaCreateDto
        {
            ProveedorId = proveedorId,
            Detalles = new List<DetalleIngresoMercaderiaCreateDto>
            {
                new() { ProductoId = productoId, Cantidad = 5, CostoUnitario = 10m }
            }
        });
        var id = ((IngresoMercaderiaDto)((CreatedAtActionResult)creado.Result!).Value!).Id;

        _usuarios.Setup(s => s.GetByFirebaseUidAsync(It.IsAny<string>()))
            .ReturnsAsync(new UsuarioDto { Id = 2, Activo = true, RolNombre = "Empleado" });

        var result = await _controller.AnularIngreso(id, new AnularIngresoDto { Motivo = "Prueba" });

        result.Result.Should().BeOfType<ForbidResult>("sólo Administrador puede anular compras");
        (await _context.IngresosMercaderia.SingleAsync(i => i.Id == id)).Anulada.Should().BeFalse();
        (await _context.Stocks.SingleAsync(s => s.ProductoId == productoId)).Cantidad.Should().Be(5);
    }
}
