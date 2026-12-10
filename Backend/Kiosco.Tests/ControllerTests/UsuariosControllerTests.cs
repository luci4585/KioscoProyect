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
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Kiosco.Tests.ControllerTests;

/// <summary>Alta administrativa de usuarios internos con UID verificado contra Firebase.</summary>
public class UsuariosControllerTests : IDisposable
{
    private sealed class FakeVerifier : IFirebaseUserVerifier
    {
        public FirebaseIdentityInfo? Info { get; set; }
        public Task<FirebaseIdentityInfo?> GetAsync(string firebaseUid) => Task.FromResult(Info);
    }

    private readonly KioscoDbContext _context;
    private readonly FakeVerifier _verifier = new();
    private readonly UsuarioService _service;
    private readonly UsuariosController _controller;

    public UsuariosControllerTests()
    {
        var options = new DbContextOptionsBuilder<KioscoDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        _context = new KioscoDbContext(options);
        _service = new UsuarioService(
            new UsuarioRepository(_context), new RolRepository(_context), _verifier);
        _controller = new UsuariosController(
            _service,
            new UsuarioUpdateValidator(),
            new UsuarioRolUpdateValidator(),
            new UsuarioFirebaseCreateValidator(),
            _verifier);
        _context.Roles.Add(new Rol { Nombre = "Empleado", Descripcion = "t" });
        _context.SaveChanges();
    }

    public void Dispose() => _context.Dispose();

    private static UsuarioFirebaseCreateDto Dto(string uid = "uid-nuevo", string email = "lucialencina614@gmail.com") =>
        new() { Email = email, FirebaseUid = uid };

    [Fact]
    public async Task CreateFromFirebase_DatosValidos_CreaUsuarioConRolEmpleado()
    {
        _verifier.Info = new FirebaseIdentityInfo("lucialencina614@gmail.com", "Lucia", "Kiosco");

        var result = await _controller.CreateFromFirebase(Dto());

        var created = result.Result.Should().BeOfType<CreatedAtActionResult>().Subject;
        var dto = created.Value.Should().BeOfType<UsuarioDto>().Subject;
        dto.RolNombre.Should().Be("Empleado");
        dto.Email.Should().Be("lucialencina614@gmail.com");
        dto.FirebaseUid.Should().Be("uid-nuevo");

        var guardado = await _context.Usuarios.SingleAsync(u => u.FirebaseUid == "uid-nuevo");
        guardado.Nombre.Should().Be("Lucia");
        guardado.Apellido.Should().Be("Kiosco");
        guardado.NombreUsuario.Should().Be("lucialencina614");
    }

    [Fact]
    public async Task CreateFromFirebase_UIDNoCorrespondeAlCorreo_Return400()
    {
        _verifier.Info = new FirebaseIdentityInfo("otra@gmail.com", "Otra", null);

        var result = await _controller.CreateFromFirebase(Dto());

        result.Result.Should().BeOfType<BadRequestObjectResult>();
        (await _context.Usuarios.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task CreateFromFirebase_UIDInexistenteEnFirebase_Return400()
    {
        _verifier.Info = null;
        var act = () => _service.CreateFromFirebaseAsync(Dto());
        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    [Fact]
    public async Task CreateFromFirebase_UIDDuplicado_LanzaBusinessRule()
    {
        _verifier.Info = new FirebaseIdentityInfo("lucialencina614@gmail.com", null, null);
        var rol = await _context.Roles.FirstAsync(r => r.Nombre == "Empleado");
        _context.Usuarios.Add(new Usuario
        {
            Nombre = "Existente", Apellido = "U", NombreUsuario = "otro", Email = "otro@gmail.com",
            FirebaseUid = "uid-nuevo", RolId = rol.Id
        });
        await _context.SaveChangesAsync();

        var act = () => _service.CreateFromFirebaseAsync(Dto());
        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("*UID ya está vinculado*");
    }

    [Fact]
    public async Task CreateFromFirebase_CorreoDuplicado_LanzaBusinessRule()
    {
        _verifier.Info = new FirebaseIdentityInfo("lucialencina614@gmail.com", null, null);
        var rol = await _context.Roles.FirstAsync(r => r.Nombre == "Empleado");
        _context.Usuarios.Add(new Usuario
        {
            Nombre = "Existente", Apellido = "U", NombreUsuario = "otro",
            Email = "lucialencina614@gmail.com", FirebaseUid = "otro-uid", RolId = rol.Id
        });
        await _context.SaveChangesAsync();

        var act = () => _service.CreateFromFirebaseAsync(Dto());
        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("*correo*");
    }

    [Fact]
    public async Task CreateFromFirebase_NombreUsuarioDuplicado_LanzaBusinessRule()
    {
        _verifier.Info = new FirebaseIdentityInfo("lucialencina614@gmail.com", null, null);
        var rol = await _context.Roles.FirstAsync(r => r.Nombre == "Empleado");
        _context.Usuarios.Add(new Usuario
        {
            Nombre = "Existente", Apellido = "U", NombreUsuario = "lucialencina614",
            Email = "otro@gmail.com", FirebaseUid = "otro-uid", RolId = rol.Id
        });
        await _context.SaveChangesAsync();

        var act = () => _service.CreateFromFirebaseAsync(Dto());
        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("*nombre de usuario*");
    }
}
