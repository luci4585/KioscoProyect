/**
 * Parsea un número tipeado por el usuario aceptando coma o punto decimal
 * (hábito es-AR: "12,50" y "12.50" significan lo mismo).
 *
 * Devuelve `NaN` para valores vacíos o no numéricos, igual que `Number()`,
 * para que las validaciones existentes ("debe ser mayor a cero") sigan
 * funcionando igual. No cambia fórmulas: sólo normaliza la entrada.
 */
export const parseNumero = (valor: string): number => {
  const normalizado = String(valor).trim().replace(/\s/g, "").replace(",", ".");
  if (normalizado === "") return NaN;
  return Number(normalizado);
};
