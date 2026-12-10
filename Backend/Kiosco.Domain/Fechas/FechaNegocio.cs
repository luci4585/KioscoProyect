namespace Kiosco.Domain.Fechas;

/// <summary>
/// Fechas de negocio del kiosco en la zona horaria Argentina
/// (America/Argentina/Buenos_Aires, UTC−3 sin horario de verano).
///
/// Regla: el ALMACENAMIENTO sigue siendo UTC (instantes) y no cambia; lo que
/// cambia es la interpretación de un "día de negocio": un día comienza a las
/// 00:00 hora local de Argentina y se convierte a UTC para las consultas.
/// </summary>
public static class FechaNegocio
{
    /// <summary>Zona horaria de negocio. IANA: .NET 9 la resuelve en todas las plataformas.</summary>
    public static readonly TimeZoneInfo Argentina =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    /// <summary>
    /// Inicio en UTC (Kind=Utc, requerido por Npgsql) del día de negocio que
    /// comienza en <paramref name="diaLocal"/> a medianoche hora argentina.
    /// </summary>
    public static DateTime InicioDiaUtc(DateTime diaLocal)
    {
        var local = DateTime.SpecifyKind(diaLocal.Date, DateTimeKind.Unspecified);
        return DateTime.SpecifyKind(
            TimeZoneInfo.ConvertTimeToUtc(local, Argentina), DateTimeKind.Utc);
    }

    /// <summary>
    /// Límite superior exclusivo en UTC del día de negocio indicado:
    /// medianoche local del día siguiente convertida a UTC.
    /// </summary>
    public static DateTime FinDiaUtcExclusivo(DateTime diaLocal)
        => InicioDiaUtc(diaLocal.Date.AddDays(1));

    /// <summary>Suma días de negocio a un inicio de día (saltos exactos de 24 h sin DST).</summary>
    public static DateTime SumarDias(DateTime inicioDiaUtc, int dias)
        => inicioDiaUtc.AddDays(dias);
}
