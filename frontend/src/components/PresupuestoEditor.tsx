import { useMemo, useState } from 'react';
import { clientes as apiClientes, presupuestos as apiPresupuestos } from '../api/endpoints';
import type { Articulo, Presupuesto } from '../api/types';
import { calcularLinea, calcularTotales, type LineaCalculable } from '../domain/totales';
import { moneda, porcentaje } from '../domain/formato';
import { mensajeDeError, useRecurso } from '../hooks/useRecurso';
import { Alerta, Campo, Cargando, Vacio } from './ui';
import { BuscadorArticulos } from './BuscadorArticulos';

interface Linea {
  articulo: Articulo;
  cantidad: number;
  descuentoPct: number;
}

const VALIDEZ_POR_DEFECTO = 15;

/** Errores de la linea, para marcar el input exacto que esta mal. */
function erroresDeLinea(linea: Linea): { cantidad?: string; descuento?: string } {
  const errores: { cantidad?: string; descuento?: string } = {};

  if (!Number.isFinite(linea.cantidad) || linea.cantidad < 1) {
    errores.cantidad = 'Minimo 1';
  }
  if (!Number.isFinite(linea.descuentoPct) || linea.descuentoPct < 0 || linea.descuentoPct > 100) {
    errores.descuento = 'Entre 0 y 100';
  }

  return errores;
}

export function PresupuestoEditor({
  onCancelar,
  onCreado,
}: {
  onCancelar: () => void;
  onCreado: (presupuesto: Presupuesto) => void;
}) {
  const listaClientes = useRecurso(() => apiClientes.listar(), []);

  const [clienteId, setClienteId] = useState<number | ''>('');
  const [validezDias, setValidezDias] = useState(VALIDEZ_POR_DEFECTO);
  const [lineas, setLineas] = useState<Linea[]>([]);
  const [guardando, setGuardando] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [intentoGuardar, setIntentoGuardar] = useState(false);

  // Los totales en vivo usan el mismo calculo que el backend (ver domain/totales.ts),
  // asi que lo que se muestra aca es lo que va a quedar guardado.
  const calculables: LineaCalculable[] = useMemo(
    () =>
      lineas.map((l) => ({
        cantidad: l.cantidad,
        precioUnitario: l.articulo.precioUnitario,
        descuentoPct: l.descuentoPct,
        alicuotaIva: l.articulo.alicuotaIva,
      })),
    [lineas],
  );

  const totales = useMemo(() => calcularTotales(calculables), [calculables]);

  const problemas = useMemo(() => {
    const lista: string[] = [];

    if (clienteId === '') lista.push('Elegi un cliente.');
    if (lineas.length === 0) lista.push('Agrega al menos un articulo.');
    if (!Number.isFinite(validezDias) || validezDias < 1) lista.push('La validez debe ser de al menos un dia.');
    if (lineas.some((l) => Object.keys(erroresDeLinea(l)).length > 0)) {
      lista.push('Revisa las cantidades y los descuentos marcados en rojo.');
    }

    return lista;
  }, [clienteId, lineas, validezDias]);

  // El boton queda habilitado aunque falten datos: al pulsarlo se muestran los
  // problemas. Deshabilitarlo dejaria al usuario sin ninguna pista de que falta,
  // porque los mensajes solo aparecen despues del primer intento.
  const puedeGuardar = !guardando;

  function agregarArticulo(articulo: Articulo) {
    setLineas((actuales) => {
      const yaEsta = actuales.some((l) => l.articulo.id === articulo.id);

      // Si el articulo ya esta en el presupuesto sumamos una unidad en vez de
      // abrir una linea nueva, que es lo que espera el usuario.
      if (yaEsta) {
        return actuales.map((l) =>
          l.articulo.id === articulo.id ? { ...l, cantidad: l.cantidad + 1 } : l,
        );
      }

      return [...actuales, { articulo, cantidad: 1, descuentoPct: 0 }];
    });
  }

  function actualizarLinea(articuloId: number, cambios: Partial<Omit<Linea, 'articulo'>>) {
    setLineas((actuales) =>
      actuales.map((l) => (l.articulo.id === articuloId ? { ...l, ...cambios } : l)),
    );
  }

  function quitarLinea(articuloId: number) {
    setLineas((actuales) => actuales.filter((l) => l.articulo.id !== articuloId));
  }

  async function guardar() {
    setIntentoGuardar(true);
    if (problemas.length > 0 || clienteId === '') return;

    setGuardando(true);
    setError(null);

    try {
      const creado = await apiPresupuestos.crear({
        clienteId,
        validezDias,
        items: lineas.map((l) => ({
          articuloId: l.articulo.id,
          cantidad: l.cantidad,
          descuentoPct: l.descuentoPct,
        })),
      });

      onCreado(creado);
    } catch (e: unknown) {
      setError(mensajeDeError(e));
      setGuardando(false);
    }
  }

  return (
    <section className="editor">
      <div className="barra">
        <h2>Nuevo presupuesto</h2>
        <button type="button" className="boton boton--fantasma" onClick={onCancelar}>
          Volver
        </button>
      </div>

      {error && (
        <Alerta tipo="error" onCerrar={() => setError(null)}>
          {error}
        </Alerta>
      )}

      <div className="panel">
        <div className="cabecera">
          <Campo etiqueta="Cliente" error={intentoGuardar && clienteId === '' ? 'Elegi un cliente' : undefined}>
            {listaClientes.cargando ? (
              <Cargando>Cargando clientes...</Cargando>
            ) : (
              <select
                value={clienteId}
                onChange={(e) => setClienteId(e.target.value === '' ? '' : Number(e.target.value))}
              >
                <option value="">Seleccionar...</option>
                {(listaClientes.datos ?? []).map((c) => (
                  <option key={c.id} value={c.id}>
                    {c.razonSocial} ({c.cuit})
                  </option>
                ))}
              </select>
            )}
          </Campo>

          <Campo
            etiqueta="Validez (dias)"
            error={intentoGuardar && validezDias < 1 ? 'Minimo 1 dia' : undefined}
          >
            <input
              type="number"
              min={1}
              max={3650}
              value={Number.isFinite(validezDias) ? validezDias : ''}
              onChange={(e) => setValidezDias(e.target.value === '' ? Number.NaN : Number(e.target.value))}
            />
          </Campo>
        </div>

        {listaClientes.error && <Alerta tipo="error">{listaClientes.error}</Alerta>}
      </div>

      <div className="panel">
        <h3>Articulos</h3>
        <BuscadorArticulos onAgregar={agregarArticulo} />

        {lineas.length === 0 ? (
          <Vacio>Todavia no agregaste articulos.</Vacio>
        ) : (
          <div className="tabla-scroll">
            <table className="tabla">
              <thead>
                <tr>
                  <th>Articulo</th>
                  <th className="num">Precio</th>
                  <th className="num">Cantidad</th>
                  <th className="num">Desc. %</th>
                  <th className="num">IVA</th>
                  <th className="num">Subtotal</th>
                  <th className="num">IVA $</th>
                  <th />
                </tr>
              </thead>
              <tbody>
                {lineas.map((l) => {
                  const errores = erroresDeLinea(l);
                  const linea = calcularLinea({
                    cantidad: l.cantidad,
                    precioUnitario: l.articulo.precioUnitario,
                    descuentoPct: l.descuentoPct,
                    alicuotaIva: l.articulo.alicuotaIva,
                  });
                  const sinStock = Number.isFinite(l.cantidad) && l.cantidad > l.articulo.stockActual;

                  return (
                    <tr key={l.articulo.id}>
                      <td>
                        <strong>{l.articulo.codigo}</strong>
                        <div className="celda__sub">{l.articulo.descripcion}</div>
                        {sinStock && (
                          <div className="celda__aviso">
                            Stock actual: {l.articulo.stockActual}. No vas a poder facturarlo.
                          </div>
                        )}
                      </td>
                      <td className="num">{moneda(l.articulo.precioUnitario)}</td>
                      <td className="num">
                        <input
                          type="number"
                          min={1}
                          className={`input-num ${errores.cantidad ? 'input-num--error' : ''}`}
                          value={Number.isFinite(l.cantidad) ? l.cantidad : ''}
                          onChange={(e) =>
                            actualizarLinea(l.articulo.id, {
                              cantidad: e.target.value === '' ? Number.NaN : Number(e.target.value),
                            })
                          }
                          aria-label={`Cantidad de ${l.articulo.codigo}`}
                        />
                        {errores.cantidad && <div className="celda__error">{errores.cantidad}</div>}
                      </td>
                      <td className="num">
                        <input
                          type="number"
                          min={0}
                          max={100}
                          step={0.01}
                          className={`input-num ${errores.descuento ? 'input-num--error' : ''}`}
                          value={Number.isFinite(l.descuentoPct) ? l.descuentoPct : ''}
                          onChange={(e) =>
                            actualizarLinea(l.articulo.id, {
                              descuentoPct: e.target.value === '' ? Number.NaN : Number(e.target.value),
                            })
                          }
                          aria-label={`Descuento de ${l.articulo.codigo}`}
                        />
                        {errores.descuento && <div className="celda__error">{errores.descuento}</div>}
                      </td>
                      <td className="num">{porcentaje(l.articulo.alicuotaIva)}</td>
                      <td className="num">{moneda(linea.subtotal)}</td>
                      <td className="num">{moneda(linea.iva)}</td>
                      <td className="num">
                        <button
                          type="button"
                          className="boton boton--fantasma boton--chico"
                          onClick={() => quitarLinea(l.articulo.id)}
                          aria-label={`Quitar ${l.articulo.codigo}`}
                        >
                          Quitar
                        </button>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <div className="panel panel--totales">
        <dl className="totales">
          <div>
            <dt>Subtotal</dt>
            <dd>{moneda(totales.subtotal)}</dd>
          </div>
          <div>
            <dt>IVA</dt>
            <dd>{moneda(totales.iva)}</dd>
          </div>
          <div className="totales__total">
            <dt>Total</dt>
            <dd>{moneda(totales.total)}</dd>
          </div>
        </dl>

        {intentoGuardar && problemas.length > 0 && (
          <Alerta tipo="error">
            <ul className="problemas">
              {problemas.map((p) => (
                <li key={p}>{p}</li>
              ))}
            </ul>
          </Alerta>
        )}

        <div className="acciones">
          <button type="button" className="boton boton--fantasma" onClick={onCancelar} disabled={guardando}>
            Cancelar
          </button>
          <button type="button" className="boton" onClick={guardar} disabled={!puedeGuardar}>
            {guardando ? 'Guardando...' : 'Guardar presupuesto'}
          </button>
        </div>
      </div>
    </section>
  );
}
