namespace Kiosco.Application.Helpers;

/// <summary>
/// Normalización de textos tipeados a mano, idéntica en todos los servicios
/// de alta/edición: los datos quedan equivalentes vengan del formulario o de
/// una llamada directa a la API (misma regla para todos los consumidores).
/// </summary>
public static class Texto
{
    /// <summary>
    /// Recorta los extremos y colapsa espacios internos repetidos:
    /// <c>"  Coca   Cola "</c> → <c>"Coca Cola"</c>. Evita duplicados
    /// equivalentes que después no colisionan en la búsqueda.
    /// </summary>
    public static string Normalizar(string valor) =>
        string.Join(" ", valor.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// Igual que <see cref="Normalizar"/> para códigos cortos (sin cambiar
    /// mayúsculas/minúsculas: el índice y las búsquedas existentes son
    /// case-sensitive y no se modifica esa política).
    /// </summary>
    public static string NormalizarCodigo(string valor) => Normalizar(valor);
}
