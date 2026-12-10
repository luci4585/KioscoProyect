using System.Security.Claims;
using FluentAssertions;
using Kiosco.API.Controllers;
using Kiosco.Application.DTOs;
using Kiosco.Application.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;

namespace Kiosco.Tests.ControllerTests;

/// <summary>
/// Tests de AuthController — modelo de ACCESO PRIVADO.
///
/// Verifica que GET /api/auth/me opere en modo deny-by-default:
/// un UID de Firebase que no exista como usuario autorizado en PostgreSQL
/// se rechaza (401) sin crear registros, sin asignar roles y sin invocar
/// el alta de usuarios. Cubre además el caso de usuario deshabilitado (403)
/// y el de un usuario existente (200).
/// </summary>
public class AuthControllerTests
{
    private readonly Mock<IUsuarioService> _usuarioService = new();
    private readonly AuthController _controller;

    public AuthControllerTests()
    {
        _controller = new AuthController(_usuarioService.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
    }

    private void SetFirebaseUid(string? uid)
    {
        var identity = new ClaimsIdentity("TestAuth");
        if (uid != null)
            identity.AddClaim(new Claim("firebase_uid", uid));

        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(identity);
    }

    // ── 401: UID desconocido → denegación sin escritura ──────────────────────

    [Fact]
    public async Task GetMe_UidDesconocido_Return401()
    {
        SetFirebaseUid("uid-no-autorizado");
        _usuarioService
            .Setup(s => s.GetByFirebaseUidAsync("uid-no-autorizado"))
            .ReturnsAsync((UsuarioDto?)null);

        var result = await _controller.GetMe();

        result.Result.Should().BeOfType<UnauthorizedObjectResult>();
    }

    [Fact]
    public async Task GetMe_UidDesconocido_NoInvocaCreateAsync()
    {
        // El alta de usuarios quedó fuera del flujo: CreateAsync no debe ser
        // alcanzable desde este endpoint (acceso privado).
        SetFirebaseUid("uid-no-autorizado");
        _usuarioService
            .Setup(s => s.GetByFirebaseUidAsync("uid-no-autorizado"))
            .ReturnsAsync((UsuarioDto?)null);

        var result = await _controller.GetMe();

        result.Result.Should().BeOfType<UnauthorizedObjectResult>();
        _usuarioService.Verify(
            s => s.CreateAsync(It.IsAny<UsuarioCreateDto>()),
            Times.Never);
    }

    [Fact]
    public async Task GetMe_UidDesconocido_NoDevuelveAuthMeResponse()
    {
        SetFirebaseUid("uid-no-autorizado");
        _usuarioService
            .Setup(s => s.GetByFirebaseUidAsync("uid-no-autorizado"))
            .ReturnsAsync((UsuarioDto?)null);

        var result = await _controller.GetMe();

        result.Result.Should().BeOfType<UnauthorizedObjectResult>();
        result.Value.Should().BeNull(
            "un UID no autorizado no debe recibir datos de sesión");
    }

    // ── 403: usuario deshabilitado (RF-005) ──────────────────────────────────

    [Fact]
    public async Task GetMe_UsuarioDeshabilitado_Return403()
    {
        SetFirebaseUid("uid-deshabilitado");
        _usuarioService
            .Setup(s => s.GetByFirebaseUidAsync("uid-deshabilitado"))
            .ReturnsAsync(new UsuarioDto
            {
                Id = 7,
                Nombre = "Ana",
                Apellido = "Pérez",
                Email = "ana@example.com",
                FirebaseUid = "uid-deshabilitado",
                RolNombre = "Empleado",
                Activo = false
            });

        var result = await _controller.GetMe();

        var status = result.Result.Should().BeOfType<ObjectResult>().Subject;
        status.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        _usuarioService.Verify(
            s => s.CreateAsync(It.IsAny<UsuarioCreateDto>()),
            Times.Never);
    }

    // ── 200: usuario existente y autorizado ──────────────────────────────────

    [Fact]
    public async Task GetMe_UsuarioExistente_Return200ConDatos()
    {
        SetFirebaseUid("uid-autorizado");
        _usuarioService
            .Setup(s => s.GetByFirebaseUidAsync("uid-autorizado"))
            .ReturnsAsync(new UsuarioDto
            {
                Id = 3,
                Nombre = "Luis",
                Apellido = "Gómez",
                Email = "luis@example.com",
                FirebaseUid = "uid-autorizado",
                RolNombre = "Administrador",
                Activo = true
            });
        _usuarioService
            .Setup(s => s.GetPermisosByFirebaseUidAsync("uid-autorizado"))
            .ReturnsAsync(new[] { "caja.abrir", "ventas.crear" });

        var result = await _controller.GetMe();

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        ok.StatusCode.Should().Be(StatusCodes.Status200OK);

        var payload = ok.Value.Should().BeOfType<AuthMeResponse>().Subject;
        payload.Id.Should().Be(3);
        payload.Nombre.Should().Be("Luis");
        payload.Apellido.Should().Be("Gómez");
        payload.Email.Should().Be("luis@example.com");
        payload.RolNombre.Should().Be("Administrador");
        payload.Permisos.Should().Equal(new[] { "caja.abrir", "ventas.crear" },
            "porque /me debe exponer los códigos de permiso para la visibilidad de acciones");
    }

    [Fact]
    public async Task GetMe_SinPermisosDevueltos_DevuelveListaVacia()
    {
        // Un servicio que no devuelve permisos (o sin rol) no debe romper /me:
        // la lista llega vacía y el frontend oculta las acciones (fail-closed).
        SetFirebaseUid("uid-sin-permisos");
        _usuarioService
            .Setup(s => s.GetByFirebaseUidAsync("uid-sin-permisos"))
            .ReturnsAsync(new UsuarioDto
            {
                Id = 9,
                Nombre = "Sin",
                Apellido = "Permisos",
                Email = "sin@example.com",
                FirebaseUid = "uid-sin-permisos",
                RolNombre = "Empleado",
                Activo = true
            });
        _usuarioService
            .Setup(s => s.GetPermisosByFirebaseUidAsync("uid-sin-permisos"))
            .ReturnsAsync((IReadOnlyCollection<string>)null!);

        var result = await _controller.GetMe();

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var payload = ok.Value.Should().BeOfType<AuthMeResponse>().Subject;
        payload.Permisos.Should().BeEmpty();
    }

    // ── Sin claim de Firebase ────────────────────────────────────────────────

    [Fact]
    public async Task GetMe_SinClaimFirebaseUid_ReturnUnauthorized()
    {
        SetFirebaseUid(null);

        var result = await _controller.GetMe();

        result.Result.Should().BeOfType<UnauthorizedObjectResult>();
        _usuarioService.Verify(
            s => s.GetByFirebaseUidAsync(It.IsAny<string>()),
            Times.Never);
    }
}
