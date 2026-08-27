import { describe, expect, it } from 'vitest';
import { calcularLinea, calcularTotales, type LineaCalculable } from './totales';

/**
 * Cada caso replica un test o un flujo del backend: si estos pasan, el total en vivo
 * del editor muestra exactamente lo que va a guardar la API.
 */

function linea(
  cantidad: number,
  precioUnitario: number,
  alicuotaIva: number,
  descuentoPct = 0,
): LineaCalculable {
  return { cantidad, precioUnitario, descuentoPct, alicuotaIva };
}

describe('calcularTotales', () => {
  it('vacio da cero', () => {
    expect(calcularTotales([])).toEqual({ subtotal: 0, iva: 0, total: 0 });
  });

  it('todo al 21% sin descuento', () => {
    // CalcularTotales_TodoAl21SinDescuento_DaBien
    expect(calcularTotales([linea(10, 100, 21), linea(2, 50, 21)])).toEqual({
      subtotal: 1100,
      iva: 231,
      total: 1331,
    });
  });

  it('aplica el descuento antes del IVA', () => {
    // CalcularTotales_ConDescuento_AplicaAntesDeIva
    expect(calcularTotales([linea(10, 100, 21, 10)])).toEqual({
      subtotal: 900,
      iva: 189,
      total: 1089,
    });
  });

  it('calcula el IVA por linea con alicuotas mezcladas', () => {
    // CalcularTotales_ConAlicuotasMixtas_CalculaIvaPorLinea
    expect(calcularTotales([linea(10, 100, 21), linea(4, 50, 10.5)])).toEqual({
      subtotal: 1200,
      iva: 231,
      total: 1431,
    });
  });

  it('reproduce el caso del README: ART-001 + ART-004', () => {
    expect(calcularTotales([linea(1, 35000, 21), linea(1, 4500, 10.5)])).toEqual({
      subtotal: 39500,
      iva: 7822.5,
      total: 47322.5,
    });
  });

  it('redondea cada linea antes de sumar, no sobre el total', () => {
    // 0,03 x 21% = 0,0063 -> 0,01 por linea; dos lineas dan 0,02.
    // Sobre el total serian 0,06 x 21% = 0,0126 -> 0,01.
    expect(calcularTotales([linea(1, 0.03, 21), linea(1, 0.03, 21)]).iva).toBe(0.02);
  });

  it('redondea el medio hacia arriba, no con redondeo bancario', () => {
    // 0,50 x 21% = 0,105 exacto: el medio va a 0,11, no a 0,10 como haria
    // el redondeo bancario (que es el que usa Math.Round de C# por defecto).
    expect(calcularLinea(linea(1, 0.5, 21)).iva).toBe(0.11);
  });

  it('no arrastra el error binario de los flotantes', () => {
    // 0.1 + 0.2 !== 0.3 con aritmetica de punto flotante.
    expect(calcularTotales([linea(1, 0.1, 0), linea(1, 0.2, 0)]).subtotal).toBe(0.3);
  });

  it('soporta descuentos con decimales', () => {
    // 1000 - 12,5% = 875; IVA 21% = 183,75.
    expect(calcularTotales([linea(10, 100, 21, 12.5)])).toEqual({
      subtotal: 875,
      iva: 183.75,
      total: 1058.75,
    });
  });

  it('un descuento del 100% deja la linea en cero', () => {
    expect(calcularTotales([linea(5, 1000, 21, 100)])).toEqual({
      subtotal: 0,
      iva: 0,
      total: 0,
    });
  });

  it('sostiene la precision con importes y cantidades grandes', () => {
    // 999 x 1.234.567,89 = 1.233.333.322,11; IVA 21% = 258.999.997,6431 -> 258.999.997,64.
    expect(calcularTotales([linea(999, 1234567.89, 21)])).toEqual({
      subtotal: 1233333322.11,
      iva: 258999997.64,
      total: 1492333319.75,
    });
  });

  it('ignora cantidades no numericas en lugar de propagar NaN', () => {
    // El input del editor puede quedar vacio mientras el usuario escribe.
    expect(calcularTotales([linea(Number.NaN, 100, 21)])).toEqual({
      subtotal: 0,
      iva: 0,
      total: 0,
    });
  });
});

describe('calcularLinea', () => {
  it('devuelve subtotal e IVA ya redondeados', () => {
    expect(calcularLinea(linea(3, 1500, 10.5, 5))).toEqual({
      subtotal: 4275,
      iva: 448.88, // 4275 x 10,5% = 448,875 -> 448,88
    });
  });
});
