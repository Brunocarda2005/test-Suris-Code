/**
 * Calculo de totales en vivo.
 *
 * El backend es la fuente de verdad, asi que esto tiene que dar exactamente lo mismo
 * que `PresupuestoService` en C#. Dos detalles hacen que no sea trivial:
 *
 * 1. C# calcula con `decimal` y redondea cada linea a 2 decimales antes de acumular;
 *    JavaScript solo tiene `number` (IEEE-754), donde 0.1 + 0.2 !== 0.3.
 * 2. C# usa `MidpointRounding.AwayFromZero`, no el redondeo bancario por defecto.
 *
 * Por eso todo el calculo se hace con enteros exactos: importes en centavos y
 * porcentajes en centesimas de punto, sobre `bigint` para que ningun producto
 * intermedio pierda precision. Solo se vuelve a `number` al final, cuando el valor
 * ya es un entero de centavos chico y representable sin error.
 */

/** Denominador comun: 2 decimales de importe x 2 decimales de porcentaje. */
const ESCALA = 10_000n;

/** Una linea del editor, con los mismos campos que usa el backend. */
export interface LineaCalculable {
  cantidad: number;
  precioUnitario: number;
  descuentoPct: number;
  alicuotaIva: number;
}

export interface TotalesLinea {
  subtotal: number;
  iva: number;
}

export interface Totales {
  subtotal: number;
  iva: number;
  total: number;
}

/** Convierte un importe o porcentaje con hasta 2 decimales a su entero en centesimas. */
function aCentesimas(valor: number): bigint {
  if (!Number.isFinite(valor)) return 0n;
  return BigInt(Math.round(valor * 100));
}

/**
 * Division entera redondeando el medio hacia afuera del cero, que es lo que hace
 * `Math.Round(x, 2, MidpointRounding.AwayFromZero)` en el backend.
 */
function dividirRedondeando(numerador: bigint, denominador: bigint): bigint {
  const cociente = numerador / denominador; // bigint trunca hacia cero
  const resto = numerador % denominador;

  const restoAbs = resto < 0n ? -resto : resto;
  if (restoAbs * 2n < denominador) return cociente;

  return numerador < 0n ? cociente - 1n : cociente + 1n;
}

/** Subtotal de la linea en centavos: cantidad x precio con el descuento ya aplicado. */
function subtotalLineaCentavos(linea: LineaCalculable): bigint {
  const cantidad = BigInt(Math.trunc(linea.cantidad) || 0);
  const precio = aCentesimas(linea.precioUnitario);
  const descuento = aCentesimas(linea.descuentoPct);

  // cantidad * precio * (1 - descuento/100), todo entero hasta el redondeo final.
  return dividirRedondeando(cantidad * precio * (ESCALA - descuento), ESCALA);
}

/** IVA de la linea en centavos, con la alicuota propia del articulo. */
function ivaLineaCentavos(linea: LineaCalculable): bigint {
  return dividirRedondeando(subtotalLineaCentavos(linea) * aCentesimas(linea.alicuotaIva), ESCALA);
}

function aPesos(centavos: bigint): number {
  return Number(centavos) / 100;
}

/** Subtotal e IVA de una sola linea, ya redondeados a 2 decimales. */
export function calcularLinea(linea: LineaCalculable): TotalesLinea {
  return {
    subtotal: aPesos(subtotalLineaCentavos(linea)),
    iva: aPesos(ivaLineaCentavos(linea)),
  };
}

/**
 * Totales del presupuesto. Redondea por linea y despues suma, igual que el backend:
 * calcular el IVA sobre el subtotal global daria distinto cuando hay varias lineas
 * o alicuotas mezcladas.
 */
export function calcularTotales(lineas: readonly LineaCalculable[]): Totales {
  let subtotal = 0n;
  let iva = 0n;

  for (const linea of lineas) {
    subtotal += subtotalLineaCentavos(linea);
    iva += ivaLineaCentavos(linea);
  }

  return {
    subtotal: aPesos(subtotal),
    iva: aPesos(iva),
    total: aPesos(subtotal + iva),
  };
}
