using System.Security.Claims;
using System.Text.Encodings.Web;
using Kiosco.Application.Interfaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Kiosco.API.Middleware;

public class FirebaseAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    private readonly IFirebaseTokenValidator _tokenValidator;
    private readonly IUsuarioService _usuarioService;

    public FirebaseAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IFirebaseTokenValidator tokenValidator,
        IUsuarioService usuarioService)
        : base(options, logger, encoder)
    {
        _tokenValidator = tokenValidator;
        _usuarioService = usuarioService;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.ContainsKey("Authorization"))
            return AuthenticateResult.NoResult();

        var authHeader = Request.Headers.Authorization.ToString();
        if (!authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return AuthenticateResult.NoResult();

        var token = authHeader["Bearer ".Length..].Trim();
        if (string.IsNullOrEmpty(token))
            return AuthenticateResult.NoResult();

        var claims = await _tokenValidator.ValidateAsync(token);
        if (claims == null)
            return AuthenticateResult.Fail("Token inválido o expirado");

        // Un token válido de Firebase NO basta: debe existir el usuario interno
        // autorizado y estar activo (RF-005 / RNF-026). Así se cierran los
        // endpoints que sólo tenían [Authorize] y aceptaban cualquier UID.
        var usuario = await _usuarioService.GetByFirebaseUidAsync(claims.Uid);
        if (usuario == null)
            return AuthenticateResult.Fail("Usuario no autorizado.");
        if (!usuario.Activo)
            return AuthenticateResult.Fail("El usuario se encuentra deshabilitado.");

        var identity = new ClaimsIdentity(new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, claims.Uid),
            new("firebase_uid", claims.Uid),
            new(ClaimTypes.Email, claims.Email),
            new(ClaimTypes.Name, claims.Name)
        }, Scheme.Name);

        var principal = new ClaimsPrincipal(identity);
        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }
}
