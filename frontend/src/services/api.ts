import { getIdToken } from "@/lib/auth";

export const API_BASE_URL = process.env.NEXT_PUBLIC_API_URL || "http://localhost:5009";

/**
 * Error de API con código HTTP adjunto.
 *
 * Permite a los consumidores distinguir una denegación del backend
 * (401 = usuario no autorizado, 403 = usuario deshabilitado) de un fallo
 * transitorio de red o un error interno (500), que NO deben provocar el
 * cierre automático de la sesión.
 */
export class ApiError extends Error {
  readonly status: number;

  constructor(message: string, status: number) {
    super(message);
    this.name = "ApiError";
    this.status = status;
    // Garantiza que `err instanceof ApiError` siga siendo verdadero aunque el
    // bundler transpilde a ES5 (si no, nunca se cerraría la sesión).
    Object.setPrototypeOf(this, ApiError.prototype);
  }
}

async function request<T>(endpoint: string, options: RequestInit = {}): Promise<T> {
  const token = await getIdToken();

  const headers: Record<string, string> = {
    "Content-Type": "application/json",
    ...(options.headers as Record<string, string>),
  };

  if (token) {
    headers["Authorization"] = `Bearer ${token}`;
  }

  let response: Response;
  try {
    response = await fetch(`${API_BASE_URL}${endpoint}`, {
      ...options,
      headers,
    });
  } catch {
    // Sin conexión o el servidor no responde: mensaje en español y con
    // status 0 (no confunde con 401/403 del backend ni cierra sesión).
    throw new ApiError(
      "No se pudo conectar con el servidor. Verifique su conexión e intente nuevamente.",
      0
    );
  }

  if (!response.ok) {
    throw new ApiError(await extractErrorMessage(response), response.status);
  }

  // PUT/DELETE responden 204 No Content (sin cuerpo). response.json() en una
  // respuesta vacía lanza "Unexpected end of JSON input" y hace parecer que el
  // guardado falló aunque el backend ya lo aplicó. Se parsea sólo si hay cuerpo.
  const text = await response.text();
  if (!text) return undefined as T;

  return JSON.parse(text) as T;
}

/**
 * Extrae un mensaje legible de una respuesta de error del backend:
 * - ValidationProblemDetails (RFC 7807): { errors: { Campo: [msg] } }
 * - Middleware de excepciones: { error: "..." }
 * - Fallback: mensaje genérico con el código HTTP.
 */
async function extractErrorMessage(response: Response): Promise<string> {
  const fallback = `HTTP error ${response.status}`;
  const data = await response.json().catch(() => null);

  if (!data || typeof data !== "object") return fallback;

  if (typeof data.message === "string" && data.message) return data.message;
  if (typeof data.error === "string" && data.error) return data.error;

  if (data.errors && typeof data.errors === "object") {
    const messages = Object.values(data.errors)
      .flat()
      .filter((m): m is string => typeof m === "string" && m.length > 0);
    if (messages.length > 0) return messages.join(" ");
  }

  // Sin cuerpo (ForbidResult del backend): el mensaje debe ser claro.
  if (response.status === 403) return "No tenés permiso para esta acción.";

  return fallback;
}

export const api = {
  get: <T>(endpoint: string) => request<T>(endpoint),

  post: <T>(endpoint: string, body: unknown) =>
    request<T>(endpoint, { method: "POST", body: JSON.stringify(body) }),

  put: <T>(endpoint: string, body: unknown) =>
    request<T>(endpoint, { method: "PUT", body: JSON.stringify(body) }),

  delete: <T>(endpoint: string) =>
    request<T>(endpoint, { method: "DELETE" }),
};
