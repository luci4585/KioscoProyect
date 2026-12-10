namespace Kiosco.Application.Interfaces;

/// <summary>Identidad verificada en Firebase para un UID (puerto, sin dependencia de SDK).</summary>
public record FirebaseIdentityInfo(string Email, string? Nombre, string? Apellido);

/// <summary>Puerto para verificar un UID contra Firebase Admin SDK.</summary>
public interface IFirebaseUserVerifier
{
    /// <summary>Devuelve los datos de Firebase para el UID, o null si no existe.</summary>
    Task<FirebaseIdentityInfo?> GetAsync(string firebaseUid);
}
