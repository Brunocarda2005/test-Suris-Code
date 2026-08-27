import { useState } from 'react';
import { facturas as apiFacturas, presupuestos as apiPresupuestos } from '../api/endpoints';
import type { Presupuesto } from '../api/types';
import { estaVencido, fecha, moneda, vencimiento } from '../domain/formato';
import { mensajeDeError, useRecurso } from '../hooks/useRecurso';
import { Alerta, Cargando, ChipEstado, ChipVencido, Vacio } from './ui';

type Accion = 'facturar' | 'duplicar' | 'eliminar';

export function PresupuestosGrid({
  onNuevo,
  avisoInicial,
}: {
  onNuevo: () => void;
  avisoInicial: string | null;
}) {
  const lista = useRecurso(() => apiPresupuestos.listar(), []);

  const [aviso, setAviso] = useState<string | null>(avisoInicial);
  const [error, setError] = useState<string | null>(null);
  const [enCurso, setEnCurso] = useState<{ id: number; accion: Accion } | null>(null);

  /** Corre una accion sobre una fila y refresca la grilla, mostrando el error si falla. */
  async function ejecutar(
    presupuesto: Presupuesto,
    accion: Accion,
    operacion: () => Promise<string>,
  ) {
    setEnCurso({ id: presupuesto.id, accion });
    setError(null);
    setAviso(null);

    try {
      setAviso(await operacion());
      lista.recargar();
    } catch (e: unknown) {
      setError(`Presupuesto #${presupuesto.numero}: ${mensajeDeError(e)}`);
    } finally {
      setEnCurso(null);
    }
  }

  function facturar(p: Presupuesto) {
    return ejecutar(p, 'facturar', async () => {
      const factura = await apiFacturas.facturar(p.id);
      return `Factura #${factura.numero} emitida por ${moneda(factura.total)}.`;
    });
  }

  function duplicar(p: Presupuesto) {
    return ejecutar(p, 'duplicar', async () => {
      const copia = await apiPresupuestos.duplicar(p.id);
      return `Presupuesto #${copia.numero} creado a partir del #${p.numero}, con precios de hoy.`;
    });
  }

  function eliminar(p: Presupuesto) {
    if (!window.confirm(`Eliminar el presupuesto #${p.numero}?`)) return Promise.resolve();

    return ejecutar(p, 'eliminar', async () => {
      await apiPresupuestos.eliminar(p.id);
      return `Presupuesto #${p.numero} eliminado.`;
    });
  }

  function textoBoton(p: Presupuesto, accion: Accion, normal: string, cargando: string) {
    return enCurso?.id === p.id && enCurso.accion === accion ? cargando : normal;
  }

  const presupuestos = lista.datos ?? [];

  return (
    <section>
      <div className="barra">
        <h2>Presupuestos</h2>
        <div className="barra__acciones">
          <button type="button" className="boton boton--fantasma" onClick={lista.recargar}>
            Actualizar
          </button>
          <button type="button" className="boton" onClick={onNuevo}>
            Nuevo presupuesto
          </button>
        </div>
      </div>

      {aviso && (
        <Alerta tipo="exito" onCerrar={() => setAviso(null)}>
          {aviso}
        </Alerta>
      )}
      {error && (
        <Alerta tipo="error" onCerrar={() => setError(null)}>
          {error}
        </Alerta>
      )}
      {lista.error && <Alerta tipo="error">{lista.error}</Alerta>}

      {lista.cargando && <Cargando />}

      {!lista.cargando && !lista.error && presupuestos.length === 0 && (
        <Vacio>Todavia no hay presupuestos. Crea el primero con "Nuevo presupuesto".</Vacio>
      )}

      {presupuestos.length > 0 && (
        <div className="tabla-scroll">
          <table className="tabla">
            <thead>
              <tr>
                <th className="num">N&deg;</th>
                <th>Fecha</th>
                <th>Cliente</th>
                <th>Estado</th>
                <th>Vence</th>
                <th className="num">Items</th>
                <th className="num">Subtotal</th>
                <th className="num">IVA</th>
                <th className="num">Total</th>
                <th>Acciones</th>
              </tr>
            </thead>
            <tbody>
              {presupuestos.map((p) => {
                const facturado = p.estado === 'Facturado';
                const vencido = !facturado && estaVencido(p.fecha, p.validezDias);
                const ocupado = enCurso?.id === p.id;

                return (
                  <tr key={p.id}>
                    <td className="num">{p.numero}</td>
                    <td>{fecha(p.fecha)}</td>
                    <td>{p.clienteRazonSocial}</td>
                    <td>
                      <ChipEstado estado={p.estado} />
                      {vencido && <ChipVencido />}
                    </td>
                    <td>{vencimiento(p.fecha, p.validezDias)}</td>
                    <td className="num">{p.items.length}</td>
                    <td className="num">{moneda(p.subtotal)}</td>
                    <td className="num">{moneda(p.iva)}</td>
                    <td className="num celda__fuerte">{moneda(p.total)}</td>
                    <td>
                      <div className="fila-acciones">
                        <button
                          type="button"
                          className="boton boton--chico"
                          onClick={() => facturar(p)}
                          disabled={ocupado || facturado}
                          title={facturado ? 'Este presupuesto ya fue facturado' : 'Facturar'}
                        >
                          {textoBoton(p, 'facturar', 'Facturar', 'Facturando...')}
                        </button>
                        <button
                          type="button"
                          className="boton boton--fantasma boton--chico"
                          onClick={() => duplicar(p)}
                          disabled={ocupado}
                          title="Clonar con numero nuevo y precios de hoy"
                        >
                          {textoBoton(p, 'duplicar', 'Duplicar', 'Duplicando...')}
                        </button>
                        <button
                          type="button"
                          className="boton boton--fantasma boton--chico boton--peligro"
                          onClick={() => eliminar(p)}
                          disabled={ocupado || facturado}
                          title={facturado ? 'Un presupuesto facturado no se puede eliminar' : 'Eliminar'}
                        >
                          {textoBoton(p, 'eliminar', 'Eliminar', 'Eliminando...')}
                        </button>
                      </div>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
