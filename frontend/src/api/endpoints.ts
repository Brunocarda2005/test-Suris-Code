import { http } from './client';
import type {
  Articulo,
  Cliente,
  CrearPresupuesto,
  Factura,
  Presupuesto,
  TopArticulo,
} from './types';

/** Un endpoint por funcion, tipado con los DTOs del backend. */

export const clientes = {
  listar: () => http.get<Cliente[]>('/api/clientes'),
};

export const articulos = {
  buscar: (busqueda: string) =>
    http.get<Articulo[]>(`/api/articulos?busqueda=${encodeURIComponent(busqueda)}`),
};

export const presupuestos = {
  listar: () => http.get<Presupuesto[]>('/api/presupuestos'),
  obtener: (id: number) => http.get<Presupuesto>(`/api/presupuestos/${id}`),
  crear: (datos: CrearPresupuesto) => http.post<Presupuesto>('/api/presupuestos', datos),
  duplicar: (id: number) => http.post<Presupuesto>(`/api/presupuestos/${id}/duplicar`),
  eliminar: (id: number) => http.delete(`/api/presupuestos/${id}`),
};

export const facturas = {
  listar: () => http.get<Factura[]>('/api/facturas'),
  facturar: (presupuestoId: number) =>
    http.post<Factura>(`/api/facturas/facturar/${presupuestoId}`),
};

export const reportes = {
  topArticulos: (desde: string, hasta: string, top: number) =>
    http.get<TopArticulo[]>(
      `/api/reportes/top-articulos?desde=${desde}&hasta=${hasta}&top=${top}`,
    ),
};
