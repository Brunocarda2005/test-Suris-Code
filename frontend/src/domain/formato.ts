/** Formateo para mostrar. Nada de esto entra en el calculo. */

const MONEDA = new Intl.NumberFormat('es-AR', {
  style: 'currency',
  currency: 'ARS',
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
});

const FECHA = new Intl.DateTimeFormat('es-AR', {
  day: '2-digit',
  month: '2-digit',
  year: 'numeric',
});

export function moneda(valor: number): string {
  return MONEDA.format(valor);
}

export function porcentaje(valor: number): string {
  // 21 -> "21%", 10.5 -> "10,5%"
  return `${valor.toLocaleString('es-AR', { maximumFractionDigits: 2 })}%`;
}

export function fecha(iso: string): string {
  const d = new Date(iso);
  return Number.isNaN(d.getTime()) ? '-' : FECHA.format(d);
}

/** Fecha de vencimiento de un presupuesto, en formato local. */
export function vencimiento(iso: string, validezDias: number): string {
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return '-';

  d.setDate(d.getDate() + validezDias);
  return FECHA.format(d);
}

/** true si el presupuesto paso su fecha de validez. */
export function estaVencido(iso: string, validezDias: number): boolean {
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return false;

  d.setDate(d.getDate() + validezDias);
  return Date.now() > d.getTime();
}

/** yyyy-MM-dd, que es lo que esperan los inputs de tipo date y el endpoint de reportes. */
export function aInputDate(d: Date): string {
  const mes = String(d.getMonth() + 1).padStart(2, '0');
  const dia = String(d.getDate()).padStart(2, '0');
  return `${d.getFullYear()}-${mes}-${dia}`;
}
