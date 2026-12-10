using FluentValidation;
using Kiosco.API.Authorization;
using Kiosco.Application.DTOs;
using Kiosco.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Kiosco.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class UsuariosController : ControllerBase
{
    private readonly IUsuarioService _usuarioService;
    private readonly IValidator<UsuarioUpdateDto> _updateValidator;
    private readonly IValidator<UsuarioRolUpdateDto> _rolValidator;
    private readonly IValidator<UsuarioFirebaseCreateDto> _firebaseCreateValidator;
    private readonly IFirebaseUserVerifier _firebaseVerifier;

    public UsuariosController(
        IUsuarioService usuarioService,
        IValidator<UsuarioUpdateDto> updateValidator,
        IValidator<UsuarioRolUpdateDto> rolValidator,
        IValidator<UsuarioFirebaseCreateDto> firebaseCreateValidator,
        IFirebaseUserVerifier firebaseVerifier)
    {
        _usuarioService = usuarioService;
        _updateValidator = updateValidator;
        _rolValidator = rolValidator;
        _firebaseCreateValidator = firebaseCreateValidator;
        _firebaseVerifier = firebaseVerifier;
    }

    [HttpGet]
    [RequirePermission("usuarios.gestionar")]
    public async Task<ActionResult<IEnumerable<UsuarioDto>>> GetUsuarios(
        [FromQuery] bool incluirInactivos = false)
    {
        return Ok(await _usuarioService.GetAllAsync(incluirInactivos));
    }

    /// <summary>Roles activos para asignar en la pantalla de usuarios.</summary>
    [HttpGet("roles")]
    [RequirePermission("usuarios.gestionar")]
    public async Task<ActionResult<IEnumerable<RolDto>>> GetRoles()
    {
        return Ok(await _usuarioService.GetRolesAsync());
    }

    [HttpGet("{id:int}")]
    [RequirePermission("usuarios.gestionar")]
    public async Task<ActionResult<UsuarioDto>> GetUsuario(int id)
    {
        var usuario = await _usuarioService.GetByIdAsync(id);
        if (usuario == null)
            return NotFound();

        return Ok(usuario);
    }

    [HttpPut("{id:int}")]
    [RequirePermission("usuarios.gestionar")]
    public async Task<ActionResult<UsuarioDto>> UpdateUsuario(int id, UsuarioUpdateDto dto)
    {
        var validation = await _updateValidator.ValidateAsync(dto);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(ToErrorDictionary(validation)));

        var actualizado = await _usuarioService.UpdateAsync(id, dto);
        return Ok(actualizado);
    }

    [HttpPut("{id:int}/rol")]
    [RequirePermission("roles.gestionar")]
    public async Task<ActionResult<UsuarioDto>> UpdateRolUsuario(int id, UsuarioRolUpdateDto dto)
    {
        var validation = await _rolValidator.ValidateAsync(dto);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(ToErrorDictionary(validation)));

        var actualizado = await _usuarioService.UpdateRolAsync(id, dto);
        return Ok(actualizado);
    }

    /// <summary>
    /// Alta administrativa de usuario interno a partir de una identidad de
    /// Firebase ya existente. Verifica el UID contra el correo antes de crear
    /// y asigna siempre el rol Empleado.
    /// </summary>
    [HttpPost("desde-firebase")]
    [RequirePermission("usuarios.gestionar")]
    public async Task<ActionResult<UsuarioDto>> CreateFromFirebase(UsuarioFirebaseCreateDto dto)
    {
        var validation = await _firebaseCreateValidator.ValidateAsync(dto);
        if (!validation.IsValid)
            return ValidationProblem(new ValidationProblemDetails(ToErrorDictionary(validation)));

        var identidad = await _firebaseVerifier.GetAsync(dto.FirebaseUid);
        if (identidad == null ||
            !string.Equals(identidad.Email, dto.Email, StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = "El UID de Firebase no pertenece al correo indicado." });

        var creado = await _usuarioService.CreateFromFirebaseAsync(dto);
        return CreatedAtAction(nameof(GetUsuario), new { id = creado.Id }, creado);
    }

    [HttpDelete("{id:int}")]
    [RequirePermission("usuarios.gestionar")]
    public async Task<IActionResult> DeleteUsuario(int id)
    {
        await _usuarioService.DeleteAsync(id);
        return NoContent();
    }

    /// <summary>
    /// Reactiva un usuario dado de baja: mismo registro, id, datos y rol;
    /// sólo vuelve a estar activo. Sólo Administrador (usuarios.gestionar).
    /// </summary>
    [HttpPut("{id:int}/activar")]
    [RequirePermission("usuarios.gestionar")]
    public async Task<ActionResult<UsuarioDto>> ActivarUsuario(int id)
    {
        return Ok(await _usuarioService.ActivarAsync(id));
    }

    private static Dictionary<string, string[]> ToErrorDictionary(FluentValidation.Results.ValidationResult validation)
    {
        return validation.Errors
            .GroupBy(e => e.PropertyName)
            .ToDictionary(
                g => g.Key,
                g => g.Select(e => e.ErrorMessage).ToArray());
    }
}
