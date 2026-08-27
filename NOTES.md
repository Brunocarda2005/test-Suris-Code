# NOTES

## Cómo levantar todo

```bash
# Backend  -> http://localhost:5080  (Swagger en /swagger)
cd backend/MiniErp.Api && dotnet run

# Cliente  -> http://localhost:5173
cd frontend && npm install && npm run dev

# Tests
cd backend  && dotnet test   # 39 tests
cd frontend && npm test      # 13 tests
```

La base SQLite se crea y se seedea sola. Si venís de una versión anterior del código,
borrá `backend/MiniErp.Api/minierp.db` para que se recreen los índices únicos de
numeración: el esquema se genera con `EnsureCreated()` y no hay migraciones.

---

## Bugs encontrados (backend)

Los seis primeros son los bugs plantados. Tres los marcaba un test rojo; los otros tres
aparecieron ejercitando los flujos del README contra Swagger. Los tres últimos salieron
de leer el código: no rompían ningún test, pero sí datos o el cliente.

### 1. El IVA se calculaba al 21 % fijo sobre el subtotal global

**Qué pasaba.** `CalcularTotales_ConAlicuotasMixtas` esperaba 231 y daba 252. El flujo 2
del README (ART-001 al 21 % + ART-004 al 10,5 %) daba 47.795 en lugar de 47.322,50.

**Por qué.** `PresupuestoService.CalcularTotales` acumulaba el subtotal y después hacía
`subtotal * 0.21m`. El snapshot `PresupuestoItem.AlicuotaIva` se guardaba al crear el
presupuesto y no se leía nunca. Tampoco había redondeo por línea.

**Cómo lo resolví.** El subtotal y el IVA se calculan y redondean por línea a 2 decimales
(`MidpointRounding.AwayFromZero`, que es el redondeo comercial) y recién después se
acumulan. El cálculo de línea quedó expuesto como método reutilizable para que exista una
sola definición de la regla.

### 2. El listado escondía los presupuestos recién creados

**Qué pasaba.** `POST /api/presupuestos` devolvía 200 con el presupuesto y el `GET`
siguiente venía vacío (flujo 1 del README).

**Por qué.** `CrearAsync` crea todo en estado `Borrador` y `ListarAsync` filtraba
`Estado != Borrador`. El endpoint que el README documenta como "lista de presupuestos"
no podía devolver nunca uno nuevo.

**Cómo lo resolví.** Saqué el filtro. El estado viaja en el DTO y es el cliente el que
decide qué mostrar y qué habilitar. Aproveché para agregar `AsNoTracking()`, que es una
consulta de sólo lectura.

### 3. La numeración se calculaba contando filas

**Qué pasaba.** Con los presupuestos 1, 2 y 3, al borrar el 1 el siguiente reclamaba el
número 3, que ya existía.

**Por qué.** `ProximoNumeroPresupuestoAsync` hacía `Count() + 1`. Contar filas sólo
equivale a numerar si nunca se borra nada. El método hermano de facturas ya usaba el
criterio correcto, así que la incoherencia estaba en el mismo archivo.

**Cómo lo resolví.** `MAX(Numero) + 1`, igual que las facturas, más índice único sobre
`Numero` en presupuestos y facturas para que una colisión falle en lugar de duplicar.
La limitación de concurrencia queda documentada más abajo.

### 4. Se descontaba stock sin verificar que alcanzara

**Qué pasaba.** `Facturar_SinStockSuficiente` esperaba una excepción y no llegaba
ninguna: la factura se emitía igual y el stock quedaba negativo.

**Por qué.** `FacturarAsync` recorría los ítems restando `articulo.StockActual -= item.Cantidad`
sin ningún chequeo. Además el orden estaba mal: validar dentro del mismo recorrido que
muta dejaría las primeras líneas ya descontadas.

**Cómo lo resolví.** Reordené el método en validar-primero / mutar-después. El stock se
verifica contra el **total requerido por artículo**, agrupando, porque el mismo artículo
puede aparecer en varias líneas y cada una sola podría entrar aunque la suma no.

### 5. Un presupuesto se podía facturar infinitas veces

**Qué pasaba.** `Facturar_DosVeces` esperaba excepción en la segunda llamada. En cambio
emitía una segunda factura y volvía a descontar el stock.

**Por qué.** El método escribía `presupuesto.Estado = Facturado` al final pero nunca lo
leía al principio. El estado se guardaba y no se usaba como guarda.

**Cómo lo resolví.** Rechazo temprano si el estado ya es `Facturado`, y también si está
`Rechazado`, que tampoco debería facturarse. Todo antes de la primera mutación.

### 6. La API aceptaba cantidades y descuentos imposibles

**Qué pasaba.** `cantidad: 0` devolvía 200 y guardaba un presupuesto por $0. Con cantidad
negativa el total era negativo y al facturar el stock **subía**. Descuento 150 % generaba
importes negativos. Se podía crear un presupuesto con un `clienteId` inexistente.

**Por qué.** No había validación en ninguna capa. `CrearAsync` sólo verificaba que el
artículo existiera.

**Cómo lo resolví.** Dos niveles. `DataAnnotations` en el DTO para lo estructural
(cantidad ≥ 1, descuento 0–100, al menos un ítem, validez ≥ 1) y reglas en el servicio
para lo que depende de la base (cliente y artículo existentes), porque el servicio
también se usa desde los tests y desde el duplicado sin pasar por el controller.
Los errores de validación automática se normalizaron a `{ error }` para que el cliente
tenga un único camino de manejo de errores.

### 7. El subtotal de línea se recalculaba en el controller

**Qué pasaba.** La suma de los `subtotalLinea` del DTO no coincidía con el `subtotal` del
mismo DTO cuando había decimales: uno redondeaba y el otro no.

**Por qué.** `PresupuestosController.MapToDto` tenía la fórmula copiada del servicio. Dos
copias de la misma regla divergen apenas una de las dos cambia, y el bug 1 obligaba a
cambiar la del servicio.

**Cómo lo resolví.** El controller consume el cálculo del servicio. Agregué `ivaLinea` al
DTO, que el cliente necesita para mostrar el detalle por línea.

### 8. Borrar un presupuesto facturado se llevaba la factura

**Qué pasaba.** `DELETE` devolvía 204 sobre cualquier presupuesto, incluso facturado.

**Por qué.** `Factura.PresupuestoId` es una FK requerida, así que EF genera la relación
con `ON DELETE CASCADE`. `EliminarAsync` borraba sin mirar el estado: desaparecía el
comprobante, el stock descontado no volvía y el número de factura quedaba quemado.

**Cómo lo resolví.** Rechazo explícito del borrado de un presupuesto facturado, y 404 en
vez de 204 silencioso cuando el id no existe.

### 9. Las fechas volvían de SQLite sin marca de UTC

**Qué pasaba.** Se guardan con `DateTime.UtcNow` pero salían serializadas sin `Z`.

**Por qué.** SQLite no tiene tipo fecha nativo: EF guarda texto y al leer devuelve
`Kind = Unspecified`. El navegador las interpreta como hora local, así que en Argentina
un presupuesto de hoy se mostraba corrido 3 horas y un vencimiento al filo caía del lado
equivocado.

**Cómo lo resolví.** Un `ValueConverter` aplicado a todas las propiedades `DateTime` del
modelo, en un solo lugar.

### Limitación conocida que dejé documentada, no arreglada

`MAX(Numero) + 1` no es atómico: dos altas concurrentes pueden leer el mismo máximo. Con
SQLite y un único proceso no se manifiesta, y el índice único hace que la segunda alta
falle en lugar de duplicar el número. La solución real es una tabla de contadores con
bloqueo o una secuencia del motor, y está anotada en el propio `NumeracionService`.

---

## Decisiones del cliente React

**Estructura.** `frontend/src` separado por responsabilidad, no por tipo de archivo:

```
api/       cliente HTTP, tipos espejo de los DTOs, un endpoint por función
domain/    cálculo de totales y formateo — lógica pura, testeable sin React
hooks/     useRecurso: carga, estado de error y descarte de respuestas viejas
components/ grilla, editor, buscador, reporte y primitivas de UI
```

**Librerías: ninguna más que React.** Sin router, sin librería de estado, sin UI kit. La
app tiene tres vistas y un solo formulario; agregar Redux o MUI sería más código para
leer, no menos. El estado del servidor lo maneja `useRecurso`, que es lo mínimo que hace
falta: `datos / cargando / error / recargar`, descartando respuestas que llegan tarde
para que una request lenta no pise a una más nueva. Si la app creciera a media docena de
pantallas, el primer paquete que agregaría es TanStack Query, y después un router.

**Los totales en vivo.** Es la parte que más cuidado tuvo. El backend es la fuente de
verdad y el editor tiene que mostrar exactamente lo que va a quedar guardado, y eso no
sale de traducir la fórmula:

- C# calcula con `decimal`; JavaScript sólo tiene `number` (IEEE-754), donde
  `0.1 + 0.2 !== 0.3`.
- El backend redondea **por línea** antes de acumular, no sobre el total.
- El backend usa `MidpointRounding.AwayFromZero`, no el redondeo bancario que `Math.Round`
  de C# aplica por defecto ni el que uno asumiría al traducir a mano.

Por eso `domain/totales.ts` no trabaja con decimales: convierte importes a centavos y
porcentajes a centésimas de punto, multiplica en `bigint` para que ningún producto
intermedio pierda precisión, y divide redondeando el medio hacia afuera del cero. Sólo
vuelve a `number` al final, cuando el valor ya es un entero de centavos representable sin
error. Los 13 tests replican los casos del backend, incluido el del README
(39.500 / 7.822,50 / 47.322,50) y un caso que falla si se redondea sobre el total en vez
de por línea.

**Manejo de errores.** Un único `ApiError` con el mensaje ya listo para mostrar, incluido
el caso de backend apagado ("No se pudo conectar con la API en …"). En la grilla, los
rechazos de facturación se muestran con el número de presupuesto adelante, porque el
mensaje del backend solo no dice a cuál fila corresponde.

**Qué se bloquea y qué no.** "Facturar" y "Eliminar" quedan deshabilitados sobre un
presupuesto ya facturado, que es un caso sin ambigüedad. El resto de los rechazos
—vencido, sin stock— se disparan contra la API y se muestra el mensaje que devuelve: el
stock puede haber cambiado desde que se cargó la grilla, así que adivinar en el cliente
daría falsos negativos. El vencimiento sí se muestra como chip para que se vea antes de
intentar.

---

## Qué hice y qué dejé afuera

**Hecho.**

| | |
|---|---|
| Parte A — bugs | 9 corregidos y documentados. Los 6 tests originales pasan, sin tocarlos. |
| Parte B — cliente | Grilla, alta con búsqueda de artículos y totales en vivo, facturar con manejo de error. |
| Parte C.4 — duplicar | `POST /api/presupuestos/{id}/duplicar` + botón en la grilla. |
| Parte C.5 — reporte | `GET /api/reportes/top-articulos` + vista con rango de fechas y top N. |
| Parte C.6 — tests | 33 tests propios de backend (39 en total) y 13 del cliente. |

**Cómo prioricé.** Primero los bugs, de mayor a menor riesgo: el IVA porque es la regla
que todo lo demás usa (la factura congela esos totales y el cliente los replica), después
las guardas de facturación porque son las que corrompen datos, y al final la higiene. El
cliente después, empezando por la capa de API y el cálculo de totales, que son lo que
todas las vistas necesitan. Parte C al final porque es opcional, y dentro de ella
duplicar y reporte antes que los tests propios porque son entregables visibles — aunque
terminé haciendo los tres.

**Dejado afuera, a propósito.**

- **Migraciones de EF.** El proyecto usa `EnsureCreated()`. Para producción hace falta
  `dotnet ef migrations`, si no cualquier cambio de esquema obliga a borrar la base.
- **La condición de IVA del cliente no afecta el cálculo.** El modelo la tiene
  (`ResponsableInscripto`, `Monotributo`, `ConsumidorFinal`, `Exento`) pero nadie la usa.
  En un ERP real cambia si el IVA se discrimina o va incluido, y el tipo de comprobante
  (A/B/C). No lo implementé porque el README no lo pide y hubiera sido inventar reglas.
- **Edición de presupuestos.** Sólo alta, duplicado y borrado. La API no expone un `PUT`
  y agregarlo abría la pregunta de qué pasa con los precios congelados.
- **Estados `Aprobado` y `Rechazado`.** No hay forma de setearlos: no hay endpoint. Todo
  nace en `Borrador` y pasa a `Facturado`. El flujo de aprobación queda pendiente.
- **Tests de integración de la API** (`WebApplicationFactory`) y **tests de componentes
  React**. Los tests del cliente cubren el dominio, que es donde está la lógica que puede
  romperse en silencio; los flujos de la API los verifiqué a mano contra Swagger y curl.
- **Paginación** en el listado de presupuestos, y autenticación. Fuera de alcance.

---

## Cómo usé IA

**Para qué la usé.** Como par de lectura sobre el código heredado y para acelerar código
repetitivo: el andamiaje del cliente (configs, tipos espejo de los DTOs, CSS), la
redacción de los tests propios y una primera pasada de diagnóstico sobre los servicios.

**Qué acepté.** El diagnóstico de los bugs 1 a 5 fue directo y coincidió con lo que
mostraban los tests rojos y los flujos del README; ahí la usé para ir más rápido, no para
decidir. También acepté casi tal cual la estructura de carpetas del cliente y el
andamiaje de Vite.

**Qué descarté.**

- La primera propuesta para replicar los totales en JavaScript era
  `Math.round(x * 100) / 100` con el truco de `Number.EPSILON`. Funciona para los casos
  del README y falla justo en los puntos medios, que es donde el redondeo importa. Lo
  reemplacé por aritmética entera en `bigint`, que es demostrablemente exacta y además
  documenta por qué existe.
- Propuso resolver el reporte con una agregación en SQL (`GroupBy` traducido por EF).
  Habría reescrito la regla de cálculo por línea en el motor y el reporte podía no cerrar
  contra las facturas. Preferí traer las facturas del rango y agregar en memoria reusando
  el mismo cálculo, dejando anotado el límite de volumen.

**Dónde se equivocó.**

- **El error más caro:** puso las `DataAnnotations` como `[property: Range(...)]` en los
  records posicionales. Compila sin una advertencia, pero MVC lee la metadata de
  validación del **parámetro del constructor primario**, no de la propiedad, y lanza al
  validar: **todo** `POST /api/presupuestos` devolvía 500. No lo detectó ningún test
  —porque los tests no pasan por el controller— sino ejercitar la API con curl. Es el
  recordatorio de que "compila y los tests pasan" no es lo mismo que "funciona".
- Un test propio de numeración asumía que un número borrado no se puede reutilizar nunca.
  Eso es más estricto que la regla del README ("sin repetir ninguno existente") y encima
  no era el caso que distingue el bug: con `Count + 1` el problema aparece al borrar uno
  **del medio**, no el último. Reescribí el test sobre ese caso.
- Dos valores esperados mal calculados en los tests del cliente: el de importes grandes
  (un error de aritmética) y uno que decía probar el redondeo bancario con un número que
  no era punto medio. Los recalculé a mano.

---

## Qué haría con más tiempo / qué falta para producción

**Correctitud y datos**

1. **Numeración transaccional.** Reemplazar `MAX + 1` por una tabla de contadores con
   bloqueo o una secuencia del motor. Hoy el índice único evita el duplicado, pero
   convierte una carrera en un error para el usuario.
2. **Migraciones de EF** en lugar de `EnsureCreated()`.
3. **Concurrencia optimista sobre el stock.** Un `rowversion` en `Articulo` para que dos
   facturaciones simultáneas del mismo artículo no puedan pasar las dos la validación.
4. **Persistir los importes por línea al facturar.** Hoy la factura guarda los totales
   pero el detalle se recalcula desde el presupuesto. Si mañana cambia la regla de
   redondeo, las facturas viejas cambian de número.

**API**

5. **Middleware de excepciones** en vez de `try/catch` repetido en cada controller, con
   `ProblemDetails` y códigos diferenciados (404 / 409 / 422) en lugar de 400 para todo.
6. **Paginación y filtros** en el listado de presupuestos, que hoy trae todo con sus
   ítems.
7. **Autenticación y autorización.** No hay nada.

**Cliente**

8. **Tests de componentes** con Testing Library sobre el editor y la grilla, y un par de
   end-to-end del flujo crear → facturar.
9. **Router** para que las vistas tengan URL propia y el estado sobreviva a un refresh.
10. **Accesibilidad:** revisar foco al cambiar de vista y anunciar los avisos con
    `aria-live` de forma más consistente.

**Operación**

11. **Logging estructurado y health check**, y un `docker-compose` para levantar backend y
    cliente juntos.
12. **CI** que corra `dotnet test` y `npm test` en cada push, que es lo que evita que se
    repita un bug ya arreglado.
