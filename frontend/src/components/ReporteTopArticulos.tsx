import { useState } from 'react';
import { reportes as apiReportes } from '../api/endpoints';
import { aInputDate, moneda } from '../domain/formato';
import { useRecurso } from '../hooks/useRecurso';
import { Alerta, Campo, Cargando, Vacio } from './ui';

function haceDias(dias: number): string {
  const d = new Date();
  d.setDate(d.getDate() - dias);
  return aInputDate(d);
}

/** Top N articulos por monto facturado en un rango de fechas. */
export function ReporteTopArticulos() {
  // Filtros aplicados: se separan de los inputs para no consultar en cada tecla.
  const [filtros, setFiltros] = useState({ desde: haceDias(30), hasta: aInputDate(new Date()), top: 5 });
  const [borrador, setBorrador] = useState(filtros);

  const reporte = useRecurso(
    () => apiReportes.topArticulos(filtros.desde, filtros.hasta, filtros.top),
    [filtros],
  );

  const filas = reporte.datos ?? [];
  const rangoInvertido = borrador.hasta < borrador.desde;

  return (
    <section>
      <div className="barra">
        <h2>Articulos mas facturados</h2>
      </div>

      <div className="panel">
        <div className="cabecera">
          <Campo etiqueta="Desde">
            <input
              type="date"
              value={borrador.desde}
              onChange={(e) => setBorrador({ ...borrador, desde: e.target.value })}
            />
          </Campo>

          <Campo etiqueta="Hasta" error={rangoInvertido ? 'No puede ser anterior a "Desde"' : undefined}>
            <input
              type="date"
              value={borrador.hasta}
              onChange={(e) => setBorrador({ ...borrador, hasta: e.target.value })}
            />
          </Campo>

          <Campo etiqueta="Top">
            <select
              value={borrador.top}
              onChange={(e) => setBorrador({ ...borrador, top: Number(e.target.value) })}
            >
              {[3, 5, 10, 20].map((n) => (
                <option key={n} value={n}>
                  {n}
                </option>
              ))}
            </select>
          </Campo>

          <button
            type="button"
            className="boton"
            onClick={() => setFiltros(borrador)}
            disabled={rangoInvertido}
          >
            Aplicar
          </button>
        </div>
      </div>

      {reporte.error && <Alerta tipo="error">{reporte.error}</Alerta>}
      {reporte.cargando && <Cargando />}

      {!reporte.cargando && !reporte.error && filas.length === 0 && (
        <Vacio>No hay facturas emitidas en el rango elegido.</Vacio>
      )}

      {filas.length > 0 && (
        <div className="tabla-scroll">
          <table className="tabla">
            <thead>
              <tr>
                <th className="num">#</th>
                <th>Codigo</th>
                <th>Descripcion</th>
                <th className="num">Cantidad</th>
                <th className="num">Neto</th>
                <th className="num">IVA</th>
                <th className="num">Total</th>
              </tr>
            </thead>
            <tbody>
              {filas.map((a, i) => (
                <tr key={a.articuloId}>
                  <td className="num">{i + 1}</td>
                  <td>
                    <strong>{a.codigo}</strong>
                  </td>
                  <td>{a.descripcion}</td>
                  <td className="num">{a.cantidadFacturada}</td>
                  <td className="num">{moneda(a.montoNeto)}</td>
                  <td className="num">{moneda(a.montoIva)}</td>
                  <td className="num celda__fuerte">{moneda(a.montoTotal)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
