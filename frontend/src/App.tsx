import { PresupuestosGrid } from './components/PresupuestosGrid';

export default function App() {
  return (
    <div className="app">
      <header className="encabezado">
        <div className="encabezado__marca">
          <span className="encabezado__logo">ERP</span>
          <h1>Presupuestos y facturacion</h1>
        </div>
      </header>

      <main className="contenido">
        <PresupuestosGrid onNuevo={() => undefined} avisoInicial={null} />
      </main>
    </div>
  );
}
