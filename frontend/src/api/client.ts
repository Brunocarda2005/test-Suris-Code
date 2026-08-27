/**
 * Cliente HTTP de la API. Un unico lugar donde se arma la request y se normaliza el
 * error, para que los componentes solo tengan que mostrar `error.message`.
 */

const BASE_URL = (import.meta.env.VITE_API_URL as string | undefined) ?? 'http://localhost:5080';

/** Error de la API con el mensaje ya listo para mostrar al usuario. */
export class ApiError extends Error {
  constructor(
    message: string,
    readonly status: number,
    /** Errores por campo cuando la validacion del backend los desglosa. */
    readonly campos?: Record<string, string[]>,
  ) {
    super(message);
    this.name = 'ApiError';
  }

  /** true cuando no se pudo llegar al backend (apagado, CORS, red caida). */
  get esDeConexion(): boolean {
    return this.status === 0;
  }
}

interface CuerpoDeError {
  error?: string;
  errores?: Record<string, string[]>;
}

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  let respuesta: Response;

  try {
    respuesta = await fetch(`${BASE_URL}${path}`, {
      ...init,
      headers: {
        'Content-Type': 'application/json',
        ...init?.headers,
      },
    });
  } catch {
    throw new ApiError(
      `No se pudo conectar con la API en ${BASE_URL}. Verifica que el backend este corriendo.`,
      0,
    );
  }

  const texto = await respuesta.text();

  let cuerpo: unknown = null;
  if (texto) {
    try {
      cuerpo = JSON.parse(texto);
    } catch {
      cuerpo = null;
    }
  }

  if (!respuesta.ok) {
    const detalle = cuerpo as CuerpoDeError | null;
    throw new ApiError(
      detalle?.error ?? `La API respondio ${respuesta.status}.`,
      respuesta.status,
      detalle?.errores,
    );
  }

  // 204 No Content y respuestas vacias.
  return cuerpo as T;
}

export const http = {
  get: <T>(path: string) => request<T>(path),
  post: <T>(path: string, body?: unknown) =>
    request<T>(path, { method: 'POST', body: body === undefined ? undefined : JSON.stringify(body) }),
  delete: <T = void>(path: string) => request<T>(path, { method: 'DELETE' }),
};

export { BASE_URL };
