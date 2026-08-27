import { useState } from 'react';
import { moneda } from './domain/formato';
import { PresupuestoEditor } from './components/PresupuestoEditor';
import { PresupuestosGrid } from './components/PresupuestosGrid';
import { ReporteTopArticulos } from './components/ReporteTopArticulos';

type Vista = 'presupuestos' | 'nuevo' | 'reporte';

export default function App() {
  const [vista, setVista] = useState<Vista>('presupuestos');

  // Mensaje que sobrevive al cambio de vista, para confirmar el alta en la grilla.
  const [aviso, setAviso] = useState<string | null>(null);

  function irA(destino: Vista) {
    setAviso(null);
    setVista(destino);
  }

  return (
    <div className="app">
      <header className="encabezado">
        <div className="encabezado__marca">
          <span className="encabezado__logo">ERP</span>
          <h1>Presupuestos y facturacion</h1>
        </div>

        <nav className="pestanas">
          <button
            type="button"
            className={`pestana ${vista !== 'reporte' ? 'pestana--activa' : ''}`}
            onClick={() => irA('presupuestos')}
          >
            Presupuestos
          </button>
          <button
            type="button"
            className={`pestana ${vista === 'reporte' ? 'pestana--activa' : ''}`}
            onClick={() => irA('reporte')}
          >
            Reporte
          </button>
        </nav>
      </header>

      <main className="contenido">
        {vista === 'presupuestos' && (
          <PresupuestosGrid onNuevo={() => irA('nuevo')} avisoInicial={aviso} />
        )}

        {vista === 'nuevo' && (
          <PresupuestoEditor
            onCancelar={() => irA('presupuestos')}
            onCreado={(presupuesto) => {
              setAviso(`Presupuesto #${presupuesto.numero} creado por un total de ${moneda(presupuesto.total)}.`);
              setVista('presupuestos');
            }}
          />
        )}

        {vista === 'reporte' && <ReporteTopArticulos />}
      </main>
    </div>
  );
}
