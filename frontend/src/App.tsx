import { useState } from 'react';
import { moneda } from './domain/formato';
import { PresupuestoEditor } from './components/PresupuestoEditor';
import { PresupuestosGrid } from './components/PresupuestosGrid';

type Vista = 'presupuestos' | 'nuevo';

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
      </main>
    </div>
  );
}
