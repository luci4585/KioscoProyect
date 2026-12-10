using FirebaseAdmin.Auth;
using Kiosco.Application.Interfaces;

namespace Kiosco.API.Services;

/// <summary>Adaptador real del puerto de verificación con Firebase Admin SDK.</summary>
public class FirebaseUserVerifier : IFirebaseUserVerifier
{
    public async Task<FirebaseIdentityInfo?> GetAsync(string firebaseUid)
    {
        try
        {
            var usuario = await FirebaseAuth.DefaultInstance.GetUserAsync(firebaseUid);
            return new FirebaseIdentityInfo(usuario.Email ?? string.Empty, usuario.DisplayName, null);
        }
        catch (FirebaseAuthException)
        {
            return null;
        }
    }
}
