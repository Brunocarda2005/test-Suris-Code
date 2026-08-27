import { useEffect, useState } from 'react';
import { articulos as apiArticulos } from '../api/endpoints';
import type { Articulo } from '../api/types';
import { mensajeDeError } from '../hooks/useRecurso';
import { moneda, porcentaje } from '../domain/formato';
import { Alerta, Cargando, Vacio } from './ui';

const ESPERA_MS = 300;

/**
 * Busca articulos por codigo o descripcion y los agrega al presupuesto.
 * Espera a que el usuario deje de tipear antes de consultar, y descarta respuestas
 * viejas para que no pisen a una busqueda mas nueva.
 */
export function BuscadorArticulos({ onAgregar }: { onAgregar: (articulo: Articulo) => void }) {
  const [busqueda, setBusqueda] = useState('');
  const [resultados, setResultados] = useState<Articulo[]>([]);
  const [cargando, setCargando] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    const termino = busqueda.trim();

    if (termino.length === 0) {
      setResultados([]);
      setError(null);
      setCargando(false);
      return;
    }

    let vigente = true;
    setCargando(true);

    const temporizador = window.setTimeout(() => {
      apiArticulos
        .buscar(termino)
        .then((r) => {
          if (vigente) {
            setResultados(r);
            setError(null);
          }
        })
        .catch((e: unknown) => {
          if (vigente) {
            setResultados([]);
            setError(mensajeDeError(e));
          }
        })
        .finally(() => {
          if (vigente) setCargando(false);
        });
    }, ESPERA_MS);

    return () => {
      vigente = false;
      window.clearTimeout(temporizador);
    };
  }, [busqueda]);

  return (
    <div className="buscador">
      <input
        type="search"
        className="buscador__input"
        placeholder="Buscar articulo por codigo o descripcion..."
        value={busqueda}
        onChange={(e) => setBusqueda(e.target.value)}
        aria-label="Buscar articulo"
      />

      {error && <Alerta tipo="error">{error}</Alerta>}

      {busqueda.trim().length > 0 && (
        <div className="buscador__resultados">
          {cargando && <Cargando>Buscando...</Cargando>}

          {!cargando && resultados.length === 0 && !error && (
            <Vacio>No hay articulos que coincidan con "{busqueda.trim()}".</Vacio>
          )}

          {!cargando &&
            resultados.map((articulo) => (
              <div key={articulo.id} className="resultado">
                <div className="resultado__datos">
                  <span className="resultado__codigo">{articulo.codigo}</span>
                  <span className="resultado__descripcion">{articulo.descripcion}</span>
                  <span className="resultado__meta">
                    {moneda(articulo.precioUnitario)} &middot; IVA {porcentaje(articulo.alicuotaIva)}{' '}
                    &middot; stock {articulo.stockActual}
                  </span>
                </div>
                <button type="button" className="boton boton--chico" onClick={() => onAgregar(articulo)}>
                  Agregar
                </button>
              </div>
            ))}
        </div>
      )}
    </div>
  );
}
