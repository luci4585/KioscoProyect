/**
 * Fechas y horas del sistema, siempre en la zona de negocio argentina.
 *
 * El storage sigue en UTC; estas funciones sólo controlan CÓMO se muestran
 * (y cómo se deriva el día de negocio en los filtros), de modo que una
 * venta de las 23:30 ART no se muestre ni se filtre como el día siguiente
 * aunque el equipo no esté configurado en America/Argentina/Buenos_Aires.
 */
export const ZONA_AR = "America/Argentina/Buenos_Aires";

/** Fecha y hora completas en 24 h, en la hora de negocio argentina. */
export const fmtFecha = (iso: string): string =>
  new Date(iso).toLocaleString("es-AR", { timeZone: ZONA_AR, hour12: false });

/** Sólo la fecha (día de negocio argentina). */
export const fmtFechaCorta = (iso: string): string =>
  new Date(iso).toLocaleDateString("es-AR", { timeZone: ZONA_AR });

/** Día de negocio en formato ISO `yyyy-mm-dd` (para filtros por fecha). */
export const fechaIsoAr = (iso: string): string =>
  new Intl.DateTimeFormat("sv-SE", { timeZone: ZONA_AR }).format(new Date(iso));

/**
 * Fecha sin hora (valores de negocio tipo `2026-12-10` o `2026-12-10T00:00:00`
 * sin zona): se formatea desde el texto para que el día NO se corra con la
 * conversión de zona (en un equipo UTC, pasarla por timeZone la mostraría
 * como el día anterior). Si no es una fecha pura, cae al día AR normal.
 */
export const fmtFechaSolo = (iso: string): string => {
  const m = /^(\d{4})-(\d{2})-(\d{2})/.exec(iso);
  if (!m) return fmtFechaCorta(iso);
  return `${Number(m[3])}/${Number(m[2])}/${m[1]}`;
};
