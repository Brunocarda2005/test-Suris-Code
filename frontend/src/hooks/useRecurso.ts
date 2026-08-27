import { useCallback, useEffect, useState, type DependencyList } from 'react';
import { ApiError } from '../api/client';

/** Traduce cualquier excepcion a un mensaje mostrable. */
export function mensajeDeError(e: unknown): string {
  if (e instanceof ApiError) return e.message;
  if (e instanceof Error) return e.message;
  return 'Ocurrio un error inesperado.';
}

export interface Recurso<T> {
  datos: T | null;
  cargando: boolean;
  error: string | null;
  recargar: () => void;
}

/**
 * Carga un recurso de la API y expone estado de carga y error. Descarta la respuesta
 * si el componente se desmonto o si las dependencias cambiaron antes de que llegara,
 * para que una request lenta no pise a una mas nueva.
 */
export function useRecurso<T>(cargar: () => Promise<T>, deps: DependencyList): Recurso<T> {
  const [datos, setDatos] = useState<T | null>(null);
  const [cargando, setCargando] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [version, setVersion] = useState(0);

  const ejecutar = useCallback(cargar, deps);

  useEffect(() => {
    let vigente = true;

    setCargando(true);
    setError(null);

    ejecutar()
      .then((resultado) => {
        if (vigente) setDatos(resultado);
      })
      .catch((e: unknown) => {
        if (vigente) setError(mensajeDeError(e));
      })
      .finally(() => {
        if (vigente) setCargando(false);
      });

    return () => {
      vigente = false;
    };
  }, [ejecutar, version]);

  const recargar = useCallback(() => setVersion((v) => v + 1), []);

  return { datos, cargando, error, recargar };
}
