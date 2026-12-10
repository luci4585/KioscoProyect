using System.Security.Claims;
using FluentAssertions;
using Kiosco.API.Controllers;
using Kiosco.Application.DTOs;
using Kiosco.Application.Services;
using Kiosco.Application.Validators;
using Kiosco.Domain.Entities;
using Kiosco.Infrastructure.Persistence.Context;
using Kiosco.Infrastructure.Persistence.Repositories;
using Kiosco.Tests.UnitTests;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Kiosco.Tests.ControllerTests;

/// <summary>
/// Tests de controller de productos con base de datos en memoria —
/// Etapa 5 (RF-013 a RF-019, RNF-017 códigos HTTP, RNF-062).
/// </summary>
public class ProductosControllerTests : IDisposable
{
    private readonly KioscoDbContext _context;
    private readonly ProductosController _controller;

    public ProductosControllerTests()
    {
        var options = new DbContextOptionsBuilder<KioscoDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        _context = new KioscoDbContext(options);
        _controller = new ProductosController(
            new ProductoService(
                new ProductoRepository(_context),
                new RubroRepository(_context),
                new StockRepository(_context),
                new ProveedorRepository(_context)),
            new ProductoCreateValidator(),
            new ProductoUpdateValidator(),
            new UsuarioService(new UsuarioRepository(_context), new RolRepository(_context)));
    }

    public void Dispose() => _context.Dispose();

    private async Task<int> SeedRubroAsync()
    {
        var rubro = new Rubro { Nombre = $"Rubro {Guid.NewGuid():N}"[..14], Descripcion = "t" };
        _context.Rubros.Add(rubro);
        await _context.SaveChangesAsync();
        return rubro.Id;
    }

    // ── RF-013 / RNF-017: alta y códigos HTTP ──────────────────────────────

    [Fact]
    public async Task Create_DatosValidos_Return201Created()
    {
        var rubroId = await SeedRubroAsync();

        var result = await _controller.CreateProducto(new ProductoCreateDto
        {
            Nombre = "Alfajor",
            Codigo = "AFJ-1",
            RubroId = rubroId,
            PrecioVenta = 100,
            Costo = 60,
            StockMinimo = 2
        });

        var created = result.Result.Should().BeOfType<CreatedAtActionResult>().Subject;
        created.StatusCode.Should().Be(201);
        ((ProductoDto)created.Value!).Codigo.Should().Be("AFJ-1");
    }

    [Fact]
    public async Task Create_DatosInvalidos_Return400ValidationProblem()
    {
        var result = await _controller.CreateProducto(new ProductoCreateDto
        {
            Nombre = "",
            Codigo = "",
            RubroId = 0,
            PrecioVenta = -1,
            Costo = -1
        });

        var badRequest = result.Result.Should().BeAssignableTo<ObjectResult>().Which;
        badRequest.StatusCode.Should().Be(400);
        badRequest.Value.Should().BeOfType<ValidationProblemDetails>();
    }

    // ── RF-015 / RF-016: consulta y búsqueda ───────────────────────────────

    [Fact]
    public async Task GetProductos_Return200ConLista()
    {
        var rubroId = await SeedRubroAsync();
        await _controller.CreateProducto(new ProductoCreateDto
        {
            Nombre = "Papas",
            Codigo = "PAP-1",
            RubroId = rubroId,
            PrecioVenta = 50,
            Costo = 30
        });

        var result = await _controller.GetProductos();

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        ((IEnumerable<ProductoDto>)ok.Value!).Should().ContainSingle();
    }

    [Fact]
    public async Task Search_ConFiltros_DevuelveSoloCoincidencias()
    {
        var rubroId = await SeedRubroAsync();
        await _controller.CreateProducto(new ProductoCreateDto
        {
            Nombre = "Coca Cola",
            Codigo = "BEB-01",
            RubroId = rubroId,
            PrecioVenta = 100,
            Costo = 60
        });
        await _controller.CreateProducto(new ProductoCreateDto
        {
            Nombre = "Papas",
            Codigo = "SNK-01",
            RubroId = rubroId,
            PrecioVenta = 50,
            Costo = 30
        });

        var result = await _controller.Search(nombre: "Coca", codigo: null,
            rubroId: null, activo: null, conStock: null);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        ((IEnumerable<ProductoDto>)ok.Value!).Should().ContainSingle(p => p.Codigo == "BEB-01");
    }

    [Fact]
    public async Task GetById_Inexistente_Return404NotFound()
    {
        var result = await _controller.GetProducto(9999);
        result.Result.Should().BeOfType<NotFoundResult>();
    }

    // ── RF-017 / RF-018: modificación y baja ───────────────────────────────

    [Fact]
    public async Task Update_Existente_Return204NoContent()
    {
        var rubroId = await SeedRubroAsync();
        var created = await _controller.CreateProducto(new ProductoCreateDto
        {
            Nombre = "Viejo",
            Codigo = "V-1",
            RubroId = rubroId,
            PrecioVenta = 10,
            Costo = 5
        });
        var id = ((ProductoDto)((CreatedAtActionResult)created.Result!).Value!).Id;

        var result = await _controller.UpdateProducto(id, new ProductoUpdateDto
        {
            Nombre = "Nuevo",
            Codigo = "V-1",
            RubroId = rubroId,
            PrecioVenta = 20,
            Costo = 8
        });

        result.Should().BeOfType<NoContentResult>();
        (await _context.Productos.FindAsync(id))!.Nombre.Should().Be("Nuevo");
    }

    [Fact]
    public async Task Delete_Existente_Return204NoContent()
    {
        var rubroId = await SeedRubroAsync();
        var created = await _controller.CreateProducto(new ProductoCreateDto
        {
            Nombre = "Temporal",
            Codigo = "T-1",
            RubroId = rubroId,
            PrecioVenta = 1,
            Costo = 1
        });
        var id = ((ProductoDto)((CreatedAtActionResult)created.Result!).Value!).Id;

        var result = await _controller.DeleteProducto(id);

        result.Should().BeOfType<NoContentResult>();
        (await _context.Productos.IgnoreQueryFilters().FirstAsync(p => p.Id == id))
            .Activo.Should().BeFalse("RF-018: baja lógica");
    }

    private async Task<string> SeedUsuarioConRolAsync(string rolNombre, string uid)
    {
        var rol = new Rol { Nombre = rolNombre, Descripcion = "t" };
        _context.Roles.Add(rol);
        await _context.SaveChangesAsync();
        _context.Usuarios.Add(new Usuario
        {
            Nombre = "U", Apellido = "T", NombreUsuario = uid,
            Email = $"{uid}@test.local", FirebaseUid = uid, RolId = rol.Id
        });
        await _context.SaveChangesAsync();
        return uid;
    }

    [Fact]
    public async Task GetProductos_Empleado_NoRecibeEstadoDelProducto()
    {
        var rubroId = await SeedRubroAsync();
        _context.Productos.Add(new Producto
        {
            Nombre = "Producto Empleado", Codigo = "PE-1", RubroId = rubroId,
            PrecioVenta = 50, Costo = 20, StockMinimo = 1, Activo = true
        });
        await _context.SaveChangesAsync();
        var uid = await SeedUsuarioConRolAsync("Empleado", "uid-emp-productos");
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim("firebase_uid", uid) }))
            }
        };

        var result = await _controller.GetProductos();

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var productos = ok.Value.Should().BeAssignableTo<IEnumerable<ProductoDto>>().Subject.ToList();
        productos.Should().ContainSingle();
        productos[0].Activo.Should().BeNull(
            "el Empleado no debe recibir el estado activo/inactivo del producto");
        productos[0].Nombre.Should().Be("Producto Empleado");
        productos[0].PrecioVenta.Should().Be(50m, "sí recibe lo necesario para vender");
        productos[0].StockActual.Should().Be(0, "sí recibe el stock para validar");
    }

    [Fact]
    public async Task GetProductos_Administrador_ConservaEstadoDelProducto()
    {
        var rubroId = await SeedRubroAsync();
        _context.Productos.Add(new Producto
        {
            Nombre = "Producto Admin", Codigo = "PA-1", RubroId = rubroId,
            PrecioVenta = 50, Costo = 20, StockMinimo = 1, Activo = true
        });
        await _context.SaveChangesAsync();
        var uid = await SeedUsuarioConRolAsync("Administrador", "uid-admin-productos");
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim("firebase_uid", uid) }))
            }
        };

        var result = await _controller.GetProductos();

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var productos = ok.Value.Should().BeAssignableTo<IEnumerable<ProductoDto>>().Subject.ToList();
        productos.Should().ContainSingle();
        productos[0].Activo.Should().BeTrue("el Administrador conserva el estado del producto");
    }

    // ── Listado del módulo: activos y bajas para el Administrador ───────────

    [Fact]
    public async Task Search_SinFiltroDeEstado_Administrador_DevuelveActivosYBajas()
    {
        var rubroId = await SeedRubroAsync();
        _context.Productos.Add(new Producto
        {
            Nombre = "Activo Admin", Codigo = "AA-1", RubroId = rubroId,
            PrecioVenta = 50, Costo = 20, StockMinimo = 1, Activo = true
        });
        _context.Productos.Add(new Producto
        {
            Nombre = "Baja Admin", Codigo = "BA-1", RubroId = rubroId,
            PrecioVenta = 50, Costo = 20, StockMinimo = 1, Activo = false
        });
        await _context.SaveChangesAsync();
        var uid = await SeedUsuarioConRolAsync("Administrador", "uid-admin-buscar-bajas");
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim("firebase_uid", uid) }))
            }
        };

        var result = await _controller.Search(
            nombre: null, codigo: null, rubroId: null, activo: null, conStock: null);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var productos = ok.Value.Should().BeAssignableTo<IEnumerable<ProductoDto>>().Subject.ToList();
        productos.Should().HaveCount(2,
            "sin filtro de estado el Administrador ve activos y bajas");
        productos.Single(p => p.Codigo == "AA-1").Activo.Should().BeTrue();
        productos.Single(p => p.Codigo == "BA-1").Activo.Should().BeFalse(
            "la baja queda identificada con su estado para poder reactivarla");
    }

    [Fact]
    public async Task Search_SinFiltroDeEstado_Empleado_SigueSoloViendoActivos()
    {
        var rubroId = await SeedRubroAsync();
        _context.Productos.Add(new Producto
        {
            Nombre = "Activo Emp", Codigo = "AE-1", RubroId = rubroId,
            PrecioVenta = 50, Costo = 20, StockMinimo = 1, Activo = true
        });
        _context.Productos.Add(new Producto
        {
            Nombre = "Baja Emp", Codigo = "BE-1", RubroId = rubroId,
            PrecioVenta = 50, Costo = 20, StockMinimo = 1, Activo = false
        });
        await _context.SaveChangesAsync();
        var uid = await SeedUsuarioConRolAsync("Empleado", "uid-emp-buscar-bajas");
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim("firebase_uid", uid) }))
            }
        };

        var result = await _controller.Search(
            nombre: null, codigo: null, rubroId: null, activo: null, conStock: null);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var productos = ok.Value.Should().BeAssignableTo<IEnumerable<ProductoDto>>().Subject.ToList();
        productos.Should().ContainSingle(p => p.Codigo == "AE-1",
            "el Empleado no ve las bajas (comportamiento anterior)");
        productos.Should().NotContain(p => p.Codigo == "BE-1");
        productos[0].Activo.Should().BeNull(
            "el Empleado sigue sin recibir el estado del producto");
    }

    // ── Reactivación (sólo Administrador, mismo registro) ────────────────────

    [Fact]
    public async Task Reactivar_Administrador_ConservaIdCodigoStockYRelaciones()
    {
        var rubroId = await SeedRubroAsync();
        var proveedor = new Proveedor { RazonSocial = "Prov reactivar productos" };
        _context.Proveedores.Add(proveedor);
        await _context.SaveChangesAsync();

        var creado = await _controller.CreateProducto(new ProductoCreateDto
        {
            Nombre = "Producto reactivar",
            Codigo = "REA-1",
            RubroId = rubroId,
            PrecioVenta = 100,
            Costo = 60,
            StockMinimo = 1,
            ProveedorPrecios = new List<ProveedorPrecioDto>
            {
                new() { ProveedorId = proveedor.Id, PrecioCompra = 55m }
            }
        });
        var id = ((ProductoDto)((CreatedAtActionResult)creado.Result!).Value!).Id;
        var stock = await _context.Stocks.SingleAsync(s => s.ProductoId == id);
        stock.Cantidad = 7;
        await _context.SaveChangesAsync();

        var uid = await SeedUsuarioConRolAsync("Administrador", "uid-admin-reactivar");
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim("firebase_uid", uid) }))
            }
        };
        await _controller.DeleteProducto(id);

        var resultado = await _controller.ReactivarProducto(id);

        var dto = (ProductoDto)resultado.Result.Should().BeOfType<OkObjectResult>().Subject.Value!;
        dto.Id.Should().Be(id);
        dto.Codigo.Should().Be("REA-1");
        dto.Activo.Should().BeTrue();
        dto.PrecioVenta.Should().Be(100m, "la reactivación no toca el precio de venta");
        dto.Costo.Should().Be(60m, "la reactivación no toca el costo");
        dto.StockActual.Should().Be(7, "se conserva el stock existente");
        dto.ProveedorPrecios.Should().ContainSingle(p => p.ProveedorId == proveedor.Id && p.PrecioCompra == 55m,
            "se conservan las relaciones y sus precios");
        (await _context.Productos.CountAsync(p => p.Codigo == "REA-1")).Should().Be(1,
            "se reactiva el mismo registro");
    }

    [Fact]
    public async Task Reactivar_Empleado_DenegadoEnBackend()
    {
        var uid = await SeedUsuarioConRolAsync("Empleado", "uid-emp-reactivar");
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim("firebase_uid", uid) }))
            }
        };

        var resultado = await _controller.ReactivarProducto(9999);

        resultado.Result.Should().BeOfType<ForbidResult>("sólo Administrador puede reactivar");
    }
}
