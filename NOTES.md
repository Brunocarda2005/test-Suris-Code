# NOTES

## Cómo levantar todo

```bash
# Backend  -> http://localhost:5080  (Swagger en /swagger)
cd backend/MiniErp.Api && dotnet run

# Cliente  -> http://localhost:5173
cd frontend && npm install && npm run dev

# Tests
cd backend  && dotnet test   # 45 tests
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

### Concurrencia

`MAX(Numero) + 1` no es atómico: dos altas simultáneas pueden leer el mismo máximo. El
índice único impide que se dupliquen y quien pierde la carrera reintenta con un número
nuevo, hasta cinco veces. La solución de fondo sigue siendo una secuencia del motor, que
evitaría la carrera en vez de resolverla después.

La facturación va más allá del reintento: `Presupuesto.Estado` y `Articulo.StockActual`
son tokens de concurrencia, así que EF incluye su valor original en el `WHERE` del
`UPDATE` y el segundo escritor afecta cero filas en lugar de pisar el dato. Sin eso, ocho
facturaciones simultáneas del mismo presupuesto emitían ocho facturas y descontaban el
stock una sola vez. El detalle está en la sección de revisión final, más abajo.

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

|                      |                                                                                         |
| -------------------- | --------------------------------------------------------------------------------------- |
| Parte A — bugs       | 9 corregidos y documentados. Los 6 tests originales pasan, sin tocarlos.                |
| Parte B — cliente    | Grilla, alta con búsqueda de artículos y totales en vivo, facturar con manejo de error. |
| Parte C.4 — duplicar | `POST /api/presupuestos/{id}/duplicar` + botón en la grilla.                            |
| Parte C.5 — reporte  | `GET /api/reportes/top-articulos` + vista con rango de fechas y top N.                  |
| Parte C.6 — tests    | 39 tests propios de backend (45 en total) y 13 del cliente.                             |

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

## Revisión final: pruebas de extremo a extremo

Antes de entregar levanté backend y cliente y recorrí la aplicación en un Chromium real
con Playwright: **53 comprobaciones automatizadas** (37 funcionales sobre la UI y 16
adversarias) más los 45 tests de backend y 13 del cliente. La suite E2E no está en el
repo porque exige descargar un navegador; se armó aparte para esta verificación.

Se probaron los 9 endpoints con sus casos de error, el recorrido completo de la UI, y la
paridad del total en vivo contra el backend en 8 combinaciones con descuentos decimales.

### Defectos que encontré y arreglé

1. **El editor mostraba un botón muerto.** «Guardar presupuesto» se deshabilitaba mientras
   hubiera datos faltantes, pero los mensajes que explican qué falta sólo aparecen
   _después_ del primer intento de guardar. Como el botón estaba deshabilitado, el clic
   nunca ocurría: el usuario quedaba frente a un botón inerte sin ninguna pista. Ahora el
   botón queda habilitado y el clic muestra la lista de problemas y marca los campos.

2. **Divergencia de centavos con descuentos de más de 2 decimales.** Un `descuentoPct`
   de `33.333` enviado por API se guardaba con precisión completa (subtotal 70.000,35)
   mientras el editor calculaba con 33,33 (70.003,50): **$3,15 de diferencia**, que es
   exactamente el fallo contra el que advierte el README. El backend ahora normaliza el
   descuento a 2 decimales al crear, que es lo que declara la columna y lo único que el
   cliente puede replicar.

3. **Una colisión de numeración devolvía 500.** Los índices únicos que agregué al
   arreglar el bug 3 hacen fallar la segunda alta concurrente, pero la
   `DbUpdateException` resultante no la capturaba nadie: el cliente recibía un 500 y el
   log una excepción no manejada. Ahora la asignación del número vive dentro de un
   reintento acotado (5 intentos); si se agotan, sale un error de negocio legible.

4. **Facturación concurrente: facturas duplicadas y stock perdido.** Con el reintento
   anterior salió a la luz lo que el índice único venía tapando por accidente: 8
   facturaciones simultáneas del mismo presupuesto emitían **8 facturas** y descontaban el
   stock **una sola vez**. La guarda de idempotencia no alcanza porque las 8 leen el
   estado antes de que ninguna guarde. Lo resolví con concurrencia optimista:
   `Presupuesto.Estado` y `Articulo.StockActual` son ahora tokens de concurrencia, así que
   EF incluye el valor original en el `WHERE` del `UPDATE` y el segundo escritor afecta
   cero filas. Verificado: de 10 facturaciones simultáneas, 1 devuelve 200 y 9 devuelven
   400 con mensaje de negocio, se emite una sola factura y el stock queda consistente.

5. **El mensaje de validez mentía.** Con `validezDias: 5000` respondía «La validez debe
   ser de al menos un día», cuando el problema era el límite superior. Ahora dice «entre
   1 y 3650 días».

6. **Los errores de formato filtraban internos.** Una cantidad que desborda `int32`
   devolvía el mensaje crudo de System.Text.Json, con el nombre completo del DTO y
   posiciones de byte. Ahora se responde nombrando el campo y nada más.

### Lo que quedó verificado y no falló

Inyección SQL en la búsqueda (EF parametriza; los comodines de `LIKE` se tratan como
texto literal), XSS en el eco de la búsqueda (React escapa), presupuestos de 60 líneas,
importes de 11 dígitos sin pérdida de precisión, presupuestos vencidos y rechazados,
backend caído y respuestas 500 inesperadas, y que el reporte cuadre al centavo con la
suma de las facturas emitidas. Cero excepciones de JavaScript en la página y cero
excepciones no manejadas en el backend durante toda la corrida.

### Hallazgos que son del planteo, no de la implementación

No los toqué porque cambiarlos sería redefinir el alcance del challenge, pero conviene
tenerlos a la vista:

- **SQLite no aplica la precisión declarada.** `decimal(18,2)` y `decimal(5,2)` son
  documentación del modelo: SQLite tiene afinidad de tipos, no tipos estrictos, y guardó
  sin chistar el `33.333` del defecto 2. Sobre SQL Server el motor lo habría redondeado y
  el síntoma habría sido otro. La precisión la sostiene `decimal` en C#, no la base.
- **Un descuento del 100 % emite una factura de $0.** La regla 7 sólo acota el descuento a
  0–100, así que es legal según la consigna. Es un caso que un ERP real bloquearía o
  pediría autorizar.
- **El seeder corre una sola vez** (`if (db.Articulos.Any()) return;`), así que no hay
  forma de volver al estado inicial sin borrar el archivo `.db`.
- **La factura no guarda el detalle por línea**, sólo los tres totales y la FK al
  presupuesto. Por eso el reporte tiene que reconstruirlo desde el presupuesto, y por eso
  la agregación no puede hacerse en SQL.

---

## Qué haría con más tiempo / qué falta para producción

**Correctitud y datos**

1. **Numeración transaccional.** Reemplazar `MAX + 1` por una tabla de contadores con
   bloqueo o una secuencia del motor. El reintento resuelve la carrera después de que
   ocurre; una secuencia la evita.
2. **Migraciones de EF** en lugar de `EnsureCreated()`. Con los índices únicos y los
   tokens de concurrencia que agregué, quien tenga una base vieja tiene que borrarla.
3. **Reintento con contexto fresco en la facturación.** Los tokens de concurrencia ya
   garantizan que no se pierdan datos, pero el usuario que pierde la carrera recibe un
   error y tiene que reintentar a mano. Reintentar del lado del servidor con un
   `DbContext` nuevo lo haría transparente.
4. **Persistir los importes por línea al facturar.** Hoy la factura guarda los totales
   pero el detalle se recalcula desde el presupuesto. Si mañana cambia la regla de
   redondeo, las facturas viejas cambian de número.
5. **Mejorar los estilos.** Hice unos estilos muy basicos unicamente para centrarme en la logica
   suponiendo que se valoriaria mas la logica que el estilo ya que no es un puesto incial, pero evidentemente
   poner estilos mucho mas completos y mejores para el usuario no habria significado ningun problema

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
