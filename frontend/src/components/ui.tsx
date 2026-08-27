import type { ReactNode } from 'react';
import type { EstadoPresupuesto } from '../api/types';

/** Piezas de UI compartidas. Sin librerias: el proyecto es chico y se lee entero. */

export function Alerta({
  tipo,
  children,
  onCerrar,
}: {
  tipo: 'error' | 'exito' | 'info';
  children: ReactNode;
  onCerrar?: () => void;
}) {
  return (
    <div className={`alerta alerta--${tipo}`} role={tipo === 'error' ? 'alert' : 'status'}>
      <span>{children}</span>
      {onCerrar && (
        <button type="button" className="alerta__cerrar" onClick={onCerrar} aria-label="Cerrar aviso">
          &times;
        </button>
      )}
    </div>
  );
}

export function Cargando({ children = 'Cargando...' }: { children?: ReactNode }) {
  return <p className="cargando">{children}</p>;
}

export function Vacio({ children }: { children: ReactNode }) {
  return <p className="vacio">{children}</p>;
}

const ESTILO_ESTADO: Record<EstadoPresupuesto, string> = {
  Borrador: 'chip--borrador',
  Aprobado: 'chip--aprobado',
  Rechazado: 'chip--rechazado',
  Facturado: 'chip--facturado',
};

export function ChipEstado({ estado }: { estado: EstadoPresupuesto }) {
  return <span className={`chip ${ESTILO_ESTADO[estado]}`}>{estado}</span>;
}

export function ChipVencido() {
  return <span className="chip chip--vencido">Vencido</span>;
}

export function Campo({
  etiqueta,
  error,
  children,
}: {
  etiqueta: string;
  error?: string | undefined;
  children: ReactNode;
}) {
  return (
    <label className="campo">
      <span className="campo__etiqueta">{etiqueta}</span>
      {children}
      {error && <span className="campo__error">{error}</span>}
    </label>
  );
}
